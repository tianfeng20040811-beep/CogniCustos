using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 33, N1: how a node-points run ended.</summary>
public enum NodePointsStatus
{
    /// <summary>Points came back (some may lack a source sentence).</summary>
    Ok,

    /// <summary>K4: the model found nothing about the node, or there is no text to look in (no call then).</summary>
    Empty,

    /// <summary>K5: not finished within the time; the points that had come by then are given (R17), maybe none.</summary>
    TimedOut,

    /// <summary>K6: no model, or the call failed or was refused.</summary>
    Failed,

    /// <summary>12-24, F25: the model wrote names only, or not in the form asked for, twice; and the page has no sentence with the node's words.</summary>
    NoSentence,
}

/// <summary>Design 33, R14–R15: one point of a node, its source sentence, and whether that sentence is on the page.</summary>
/// <param name="Possible">Design 43, R9: the quote is on the page, in another language than the point, and their numbers and names do not settle it.</param>
/// <param name="FromPage">12-24, F25: not a point the model wrote but the page's own sentence about the node (the model wrote names only).</param>
public sealed record NodePoint(string Text, string Quote, bool Found, bool Possible = false, bool FromPage = false);

/// <summary>Design 33, 5.2: what <see cref="DocLecture.NodePointsAsync"/> gives back.</summary>
public sealed record NodePointsRun(NodePointsStatus Status, IReadOnlyList<NodePoint> Points, string Message, bool LanguageOff, int Calls);

/// <summary>Design 33, N1: the key points of one mind-map node, each with a sentence copied from the page.</summary>
public sealed partial class DocLecture
{
    /// <summary>
    /// R14: at most 4 points. 12-24, F25: one longer than 160 width units ends where a part of it ends (<see cref="NodePointText.Short"/>);
    /// cut at 80, an English sentence of the 20 words the prompt asks for stopped inside a word.
    /// </summary>
    public const int MaxNodePoints = 4;

    public const int MaxNodePointUnits = 160;

    /// <summary>R16: a retry for the language only while this much time is left.</summary>
    public static readonly TimeSpan NodeLanguageRetryNeeds = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Design 33, R13–R17: one <c>lecture.node-points</c> call for the node at <paramref name="path"/> ("root › branch ›
    /// node"), within <paramref name="limit"/>. The source is the box, and the page when the box is short (R13, 1500
    /// characters); with neither there is no call. Points are checked against the page (R15): found ones first. The
    /// caller picks the model (R18, as for evidence); null means none. A cancel from the caller is thrown.
    /// <paramref name="language"/> (zh, en or ms) is the map's; without it the interface's (12-24: an English map got Chinese cards).
    /// </summary>
    public async Task<NodePointsRun> NodePointsAsync(string title, int page, string path, string pageText, string selection,
        IModelProvider? provider, TimeSpan limit, CancellationToken ct = default, string? language = null)
    {
        var source = ReaderEvidence.SourceText(selection, pageText);
        if (source.Length == 0) return new NodePointsRun(NodePointsStatus.Empty, [], string.Empty, false, 0);
        if (provider is null || provider is StandbyModelProvider)
            return new NodePointsRun(NodePointsStatus.Failed, [], PromptLanguage.L("没有可用的模型。", "No model is available."), false, 0);

        var lang = (string.IsNullOrEmpty(language) ? PromptLanguage.Code : language) == "zh" ? "zh" : "en";
        var malay = string.IsNullOrEmpty(language) ? PromptLanguage.Malay : language == "ms";
        var system = PromptCatalog.Segment(PromptKeys.LectureNodePoints, "role");
        var node = path.Split('›')[^1].Trim();
        string Prompt(string text, bool again) => new StringBuilder()
            .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "source-" + lang), title, page))
            .AppendLine(text)
            .AppendLine()
            .AppendLine(string.Format(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "path-" + lang), path))
            .AppendLine(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "format-" + lang).Replace("{0}", node, StringComparison.Ordinal))
            .Append(again ? PromptCatalog.Segment(PromptKeys.LectureNodePoints, "again-" + lang) + "\n" : string.Empty)
            .Append(malay ? AnswerLanguage.InMalay(PromptCatalog.Segment(PromptKeys.LectureNodePoints, "language-en"))
                : PromptCatalog.Segment(PromptKeys.LectureNodePoints, "language-" + lang))
            .ToString();

        var started = DateTimeOffset.UtcNow;
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(limit);
        var calls = 0;
        async Task<(string Text, bool Cut)> Ask(bool again = false)
        {
            calls++;
            var user = Prompt(source, again);
            try
            {
                PromptTrace?.Invoke(system, user);
                return await ModelCalls.CompleteWithinAsync(provider, system, user, timer.Token, ct).ConfigureAwait(false);
            }
            catch (PromptTooLongException)
            {
                // a model with a small context gets 800 characters of the source (design 33, section 10)
                user = Prompt(source.Length > 800 ? source[..800] : source, again);
                PromptTrace?.Invoke(system, user);
                return await ModelCalls.CompleteWithinAsync(provider, system, user, timer.Token, ct).ConfigureAwait(false);
            }
        }

        try
        {
            // points in German are not English either (12-16 ruling, FB-22)
            bool LanguageOff(IReadOnlyList<NodePoint> read)
            {
                var text = string.Join("\n", read.Select(p => p.Text));
                return read.Count > 0 && (ReaderPromptRules.MostlyChinese(text) != (lang == "zh")
                                          || lang != "zh" && !(malay && AnswerLanguage.IsMalayText(text)) && AnswerLanguage.OtherLatinLanguage(text, pageText + "\n" + selection));
            }

            var (raw, cut) = await Ask().ConfigureAwait(false);
            var (points, names) = ReadNodePointsAndNames(raw, pageText, selection, node);
            var languageOff = LanguageOff(points);
            if (cut)
            {
                // R17: the time ran out; what the model had finished writing is used
                _log?.Invoke($"node points: time ran out after {limit.TotalSeconds:0} s with {points.Count} finished");
                return new NodePointsRun(NodePointsStatus.TimedOut, points, string.Empty, languageOff, calls);
            }

            if (points.Count == 0) _log?.Invoke("node points: none read from " + Clip(Collapse(raw), 300));
            // 12-24, F25: names only ("节点入队") are no points, and neither is text in another form: once more, and said why. An empty list
            // is an answer (K4) and is not asked again.
            var namesOnly = points.Count == 0 && !EmptyList().IsMatch(raw);
            // R16: once more when the language is wrong and 8 seconds are left; otherwise keep it and say so (K7)
            if ((languageOff || namesOnly) && limit - (DateTimeOffset.UtcNow - started) >= NodeLanguageRetryNeeds)
            {
                // a second try the time cut short replaces the first only when it is in the right language: the first is whole
                var (second, secondCut) = await Ask(namesOnly).ConfigureAwait(false);
                var (again, more) = ReadNodePointsAndNames(second, pageText, selection, node);
                names = [.. names, .. more];
                if (again.Count > 0 && (!secondCut || !LanguageOff(again) && again.Count >= points.Count)) points = again;
                languageOff = LanguageOff(points);
            }

            if (points.Count == 0)
            {
                if (names.Count > 0) _log?.Invoke("node points: names only: " + Clip(string.Join(" | ", names.Select(p => p.Text)), 300));
                points = SentencesFor(node, names, pageText, selection);
            }

            return points.Count == 0
                ? new NodePointsRun(namesOnly ? NodePointsStatus.NoSentence : NodePointsStatus.Empty, [], string.Empty, false, calls)
                : new NodePointsRun(NodePointsStatus.Ok, points, string.Empty, languageOff, calls);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("node points failed: " + ex.Message);
            return new NodePointsRun(NodePointsStatus.Failed, [], ex.Message, false, calls);
        }
    }

    /// <summary>The answer "nothing about it on this page": the list, with nothing in it.</summary>
    [GeneratedRegex(@"\[\s*\]")]
    private static partial Regex EmptyList();

    /// <summary>
    /// 12-24, F25: the page's own sentences about the node, when the model wrote no point: those with the node's words in them (so a page that
    /// has them is never said to have nothing), else the ones the model named as the source of its names. They are shown as the page's words.
    /// </summary>
    internal static IReadOnlyList<NodePoint> SentencesFor(string node, IReadOnlyList<NodePoint> names, string? pageText, string? selection)
    {
        var sentences = EvidencePick.Sentences(string.IsNullOrWhiteSpace(pageText) ? selection : pageText, int.MaxValue).SelectMany(NodePointText.ByScript).ToList();
        var about = NodePointText.About(node, sentences, MaxNodePoints);
        if (about.Count == 0)
            about = names.Where(p => p.Found || p.Possible).Select(p => EvidencePick.Whole(p.Quote, sentences))
                .Where(NodePointText.IsSentence).Distinct(StringComparer.Ordinal).Take(MaxNodePoints).ToList();
        return about.Select(s => new NodePoint(NodePointText.OneLine(s), s, true, FromPage: true)).ToList();
    }

    /// <summary>
    /// R14–R15: the objects with "text" (the lenient scan of design 27, R24), long ones shortened, empty and repeated ones
    /// dropped, at most 4; each checked against the page (its quote, else the point itself); found ones first.
    /// </summary>
    public static IReadOnlyList<NodePoint> ReadNodePoints(string? raw, string? pageText, string? selection, string node = "") => ReadNodePointsAndNames(raw, pageText, selection, node).Points;

    /// <summary>12-24, F25: the points, and apart from them the ones that only name something (<see cref="NodePointText.IsSentence"/>).</summary>
    private static (IReadOnlyList<NodePoint> Points, IReadOnlyList<NodePoint> Names) ReadNodePointsAndNames(string? raw, string? pageText, string? selection, string node)
    {
        var points = new List<NodePoint>();
        var names = new List<NodePoint>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sentences = EvidencePick.Sentences(string.IsNullOrWhiteSpace(pageText) ? selection : pageText, int.MaxValue).SelectMany(NodePointText.ByScript).ToList();
        foreach (var (written, given) in NodeItems(raw))
        {
            var text = NodePointText.FirstSentence(written);
            // 12-24, F25: 「第二范式」 with the page's line on 1NF, by the number written with it or by the heading it stands under
            if (text.Length == 0 || !seen.Add(text) || NodePointText.IsOfAnother(given, node) || NodePointText.IsOfAnother(text, node)) continue;
            var (quote, found, possible) = NodeSource(text, given, node, pageText, selection, sentences);
            if ((found || possible) && NodePointText.IsUnderAnother(quote, node, string.IsNullOrWhiteSpace(pageText) ? selection : pageText)) continue;
            if (quote.Length > 0 && points.Any(p => p.Quote == quote && NodePointText.Repeats(text, p.Text))) continue;
            (NodePointText.IsSentence(text) ? points : names).Add(new NodePoint(NodePointText.Short(text, MaxNodePointUnits), quote, found, possible));
            if (points.Count == MaxNodePoints) break;
        }

        return (points.OrderByDescending(p => p.Found).ThenByDescending(p => p.Possible).ToList(), names);
    }

    /// <summary>
    /// R15 as of 12-24: the page's sentence a point goes back to. The program's own look-up goes first, it reads the words; the model's quote
    /// may be the sentence beside the right one. A quote that only names something is read with its whole line; a question bears nothing out.
    /// Design 43, R9: that the sentence is on the page does not say that a point in another language is what it says.
    /// </summary>
    private static (string Quote, bool Found, bool Possible) NodeSource(string text, string quote, string node, string? pageText, string? selection, IReadOnlyList<string> sentences)
    {
        if (ReaderEvidence.SelfFound(text, pageText, selection)) return (text, true, false);
        if (EvidenceWords.Find(text, sentences) is { } own && ReaderEvidence.Verify(own, pageText, selection)) return (own, true, false);
        var part = quote.Length > 0 ? NodePointText.PartOnPage(quote, text, pageText, selection, sentences) : string.Empty;
        if (part.Length == 0 || NodePointText.IsQuestion(part)) return (quote, false, false);
        if (!NodePointText.States(part) && NodePointText.LineOf(part, string.IsNullOrWhiteSpace(pageText) ? selection : pageText) is var line && ReaderEvidence.Verify(line, pageText, selection)) part = line;
        if (EvidencePick.SameLanguage(text, part)) return NodePointText.BearsOut(part, text, node) ? (part, true, false) : (quote, false, false);

        // nothing the two have in common: a sentence of an English page may still be the one, a name or a line of code on a Chinese page is not
        var states = NodePointText.States(part);
        if (EvidenceAnchors.Count(text, part) == 0 && (!states || EvidencePick.SameLanguage(text, string.IsNullOrWhiteSpace(pageText) ? selection : pageText))) return (quote, false, false);
        var found = states && EvidencePick.Judge(new EvidencePoint(1, text, EvidenceState.NotFound), part, [part]).State == EvidenceState.Found;
        return (part, found, !found);
    }

    /// <summary>
    /// The points as the model wrote them: the objects with a "text", else a plain list of strings ("…", "原文：…"), which small models
    /// write now and then; a string that says it is the source goes to the one before it.
    /// </summary>
    private static List<(string Text, string Quote)> NodeItems(string? raw)
    {
        var items = new List<(string Text, string Quote)>();
        foreach (var json in ReaderEvidence.InnerObjects(raw))
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String) continue;
                items.Add(((t.GetString() ?? string.Empty).Trim(), root.TryGetProperty("quote", out var q) && q.ValueKind == JsonValueKind.String ? (q.GetString() ?? string.Empty).Trim() : string.Empty));
            }
            catch (JsonException)
            {
                // half a point: the others count
            }

        var from = raw?.IndexOf('[') ?? -1;
        if (items.Count > 0 || from < 0) return items;
        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(raw![from..])); // the first list only; what comes after it does not matter
            using var list = JsonDocument.ParseValue(ref reader);
            foreach (var one in list.RootElement.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => (e.GetString() ?? string.Empty).Trim()))
                if (SourceLabel().Match(one) is not { Success: true } label) items.Add((one, string.Empty));
                else if (items.Count > 0) items[^1] = (items[^1].Text, one[label.Length..].Trim());
        }
        catch (JsonException)
        {
            // not a list either
        }

        return items;
    }

    [GeneratedRegex(@"^(?:原文|引文|出处|source|quote|original)\s*[:：]\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SourceLabel();
}
