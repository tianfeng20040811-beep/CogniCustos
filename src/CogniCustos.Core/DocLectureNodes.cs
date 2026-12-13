using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 33, N1: how a node-points run ended.</summary>
public enum NodePointsStatus
{
    /// <summary>Points came back (some may lack a source sentence).</summary>
    Ok,

    /// <summary>K4: the model found nothing about the node, or there is no text to look in (no call then).</summary>
    Empty,

    /// <summary>K5: not finished within the time.</summary>
    TimedOut,

    /// <summary>K6: no model, or the call failed or was refused.</summary>
    Failed,
}

/// <summary>Design 33, R14–R15: one point of a node, its source sentence, and whether that sentence is on the page.</summary>
public sealed record NodePoint(string Text, string Quote, bool Found);

/// <summary>Design 33, 5.2: what <see cref="DocLecture.NodePointsAsync"/> gives back.</summary>
public sealed record NodePointsRun(NodePointsStatus Status, IReadOnlyList<NodePoint> Points, string Message, bool LanguageOff, int Calls);

/// <summary>Design 33, N1: the key points of one mind-map node, each with a sentence copied from the page.</summary>
public sealed partial class DocLecture
{
    /// <summary>R14: at most 4 points, each cut to 80 width units.</summary>
    public const int MaxNodePoints = 4;

    public const int MaxNodePointUnits = 80;

    /// <summary>R16: a retry for the language only while this much time is left.</summary>
    public static readonly TimeSpan NodeLanguageRetryNeeds = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Design 33, R13–R17: one <c>lecture.node-points</c> call for the node at <paramref name="path"/> ("root › branch ›
    /// node"), within <paramref name="limit"/>. The source is the box, and the page when the box is short (R13, 1500
    /// characters); with neither there is no call. Points are checked against the page (R15): found ones first. The
    /// caller picks the model (R18, as for evidence); null means none. A cancel from the caller is thrown.
    /// </summary>
    public async Task<NodePointsRun> NodePointsAsync(string title, int page, string path, string pageText, string selection,
        IModelProvider? provider, TimeSpan limit, CancellationToken ct = default)
    {
        var source = ReaderEvidence.SourceText(selection, pageText);
        if (source.Length == 0) return new NodePointsRun(NodePointsStatus.Empty, [], string.Empty, false, 0);
        if (provider is null || provider is StandbyModelProvider)
            return new NodePointsRun(NodePointsStatus.Failed, [], PromptLanguage.L("没有可用的模型。", "No model is available."), false, 0);

        var lang = PromptLanguage.Code == "en" ? "en" : "zh";
        var system = PromptCatalog.Segment(PromptKeys.LectureNodePoints, "role");
        string Prompt(string text) => new StringBuilder()
            .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "source-" + lang), title, page))
            .AppendLine(text)
            .AppendLine()
            .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "path-" + lang), path))
            .AppendLine(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "format-" + lang))
            .Append(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "language-" + lang))
            .ToString();

        var started = DateTimeOffset.UtcNow;
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(limit);
        var calls = 0;
        async Task<string> Ask()
        {
            calls++;
            var user = Prompt(source);
            try
            {
                PromptTrace?.Invoke(system, user);
                return (await ModelCalls.CompleteAsync(provider, system, user, timer.Token).ConfigureAwait(false)).Text;
            }
            catch (PromptTooLongException)
            {
                // a model with a small context gets 800 characters of the source (design 33, section 10)
                user = Prompt(source.Length > 800 ? source[..800] : source);
                PromptTrace?.Invoke(system, user);
                return (await ModelCalls.CompleteAsync(provider, system, user, timer.Token).ConfigureAwait(false)).Text;
            }
        }

        try
        {
            var raw = await Ask().ConfigureAwait(false);
            var points = ReadNodePoints(raw, pageText, selection);
            if (points.Count == 0) _log?.Invoke("node points: none read from " + Clip(Collapse(raw), 300));
            var languageOff = points.Count > 0 && ReaderPromptRules.MostlyChinese(string.Concat(points.Select(p => p.Text))) != (lang == "zh");
            // R16: once more when the language is wrong and 8 seconds are left; otherwise keep it and say so (K7)
            if (languageOff && limit - (DateTimeOffset.UtcNow - started) >= NodeLanguageRetryNeeds)
            {
                var again = ReadNodePoints(await Ask().ConfigureAwait(false), pageText, selection);
                if (again.Count > 0) points = again;
                languageOff = ReaderPromptRules.MostlyChinese(string.Concat(points.Select(p => p.Text))) != (lang == "zh");
            }

            return points.Count == 0
                ? new NodePointsRun(NodePointsStatus.Empty, [], string.Empty, false, calls)
                : new NodePointsRun(NodePointsStatus.Ok, points, string.Empty, languageOff, calls);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log?.Invoke($"node points: time ran out after {limit.TotalSeconds:0} s");
            return new NodePointsRun(NodePointsStatus.TimedOut, [], string.Empty, false, calls);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("node points failed: " + ex.Message);
            return new NodePointsRun(NodePointsStatus.Failed, [], ex.Message, false, calls);
        }
    }

    /// <summary>
    /// R14–R15: the objects with "text" (the lenient scan of design 27, R24), cut to 80 units, empty and repeated ones
    /// dropped, at most 4; each checked against the page (its quote, else the point itself); found ones first.
    /// </summary>
    public static IReadOnlyList<NodePoint> ReadNodePoints(string? raw, string? pageText, string? selection)
    {
        var points = new List<NodePoint>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var json in ReaderEvidence.InnerObjects(raw))
        {
            string text, quote;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String) continue;
                text = (t.GetString() ?? string.Empty).Trim();
                quote = root.TryGetProperty("quote", out var q) && q.ValueKind == JsonValueKind.String ? (q.GetString() ?? string.Empty).Trim() : string.Empty;
            }
            catch (JsonException)
            {
                continue;
            }

            while (text.Length > 0 && ReaderActionRules.NameUnits(text) > MaxNodePointUnits) text = text[..^1].TrimEnd();
            if (text.Length == 0 || !seen.Add(text)) continue;
            var found = quote.Length > 0 && ReaderEvidence.Verify(quote, pageText, selection);
            if (!found && ReaderEvidence.SelfFound(text, pageText, selection))
            {
                found = true;
                quote = text;
            }

            points.Add(new NodePoint(text, quote, found));
            if (points.Count == MaxNodePoints) break;
        }

        return points.OrderByDescending(p => p.Found).ToList();
    }
}
