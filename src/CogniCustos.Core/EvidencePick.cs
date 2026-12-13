using CogniCustos.Contracts;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-11 ruling (coordinator, 10:14) on design 27: a point the first look-up left empty that says a sentence of the page in
/// other words is asked once more on its own. The model sees the page's sentences numbered and answers one number or 「无」;
/// the program takes that sentence as it stands on the page, word for word.
/// </summary>
public static partial class EvidencePick
{
    public const int MaxPoints = 4;
    public const int MaxSentences = 40;
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(8);

    /// <summary>
    /// The page's sentences in order: cut after . ! ? 。！？；; and at line ends, but a line that goes on in lower case joins
    /// the line before it (a sentence wrapped across lines). Pieces under 6 or over 300 characters are left out, so every
    /// sentence offered can be verified as a quote.
    /// </summary>
    public static IReadOnlyList<string> Sentences(string? source)
    {
        var lines = new List<string>();
        foreach (var raw in (source ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (lines.Count > 0 && ContinuesLine().IsMatch(line) && !EndsSentence(lines[^1]))
                lines[^1] = lines[^1] + "\n" + line; // kept as on the page, so the quote is the page's own text
            else lines.Add(line);
        }

        // the box and the page both go in (SourceText), so the same sentence can come twice with other line breaks: once is enough
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
            foreach (var piece in SentenceEnd().Split(line))
            {
                var s = piece.Trim();
                if (s.Length >= ReaderEvidence.MinQuote && s.Length <= ReaderEvidence.MaxQuote && seen.Add(ReaderEvidence.Normalize(s))) result.Add(s);
                if (result.Count >= MaxSentences) return result;
            }

        return result;
    }

    private static bool EndsSentence(string line) => line.Length > 0 && ".!?。！？；;:：".Contains(line[^1]);

    /// <summary>
    /// The model's reply: the number after an S label ([S3], S3) from 1 to <paramref name="count"/>; with no label, a reply
    /// holding exactly one bare number; 「无」 or "none" before the number, 0, or nothing usable: null (independent review m4).
    /// </summary>
    public static int? ParsePick(string? raw, int count)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0) return null;
        var label = SLabel().Match(text);
        if (label.Success)
        {
            var before = NoneWord().Match(text);
            if (before.Success && before.Index < label.Index) return null;
            return int.TryParse(label.Groups[1].Value, out var s) && s >= 1 && s <= count ? s : null;
        }

        if (Number().Matches(text).Count != 1) return null;
        var number = Number().Match(text);
        if (NoneWord().IsMatch(text)) return null; // a bare number next to 「无」 or "none" anywhere is not a pick
        if (!number.Success || !int.TryParse(number.Value, out var n)) return null;
        return n >= 1 && n <= count ? n : null;
    }

    /// <summary>More Chinese characters than English words: the language the point or the page is written in.</summary>
    public static bool IsChinese(string? text)
    {
        var t = text ?? string.Empty;
        return t.Count(c => c is >= '一' and <= '鿿') > EnglishWord().Matches(t).Count;
    }

    /// <summary>Only points in the page's language are asked again (the others say they are restatements, e41cdf9).</summary>
    public static bool SameLanguage(string? point, string? source) => IsChinese(point) == IsChinese(source);

    /// <summary>
    /// The user message, in the page's language: the sentences labelled [S1], [S2]… (each cut to 200 characters for the
    /// model only), then the point and the question. Tried on qwen2.5:3b (12-11): plain "1." numbers with the point first
    /// got the same number for every point; the labels after the list got all four reworded points right.
    /// </summary>
    public static string Prompt(int page, IReadOnlyList<string> sentences, string point, string lang)
    {
        string Seg(string id) => PromptCatalog.Segment(PromptKeys.LectureEvidencePick, id + "-" + lang);
        var user = new StringBuilder().AppendLine(string.Format(Seg("ask"), page));
        for (var k = 0; k < sentences.Count; k++)
        {
            var s = Regex.Replace(sentences[k], @"\s+", " ");
            user.AppendLine($"[S{k + 1}] " + (s.Length > 200 ? s[..200] + "…" : s));
        }

        return user.AppendLine()
            .Append(Seg("point")).AppendLine(Regex.Replace(point, @"\s+", " ").Trim())
            .AppendLine()
            .Append(Seg("question"))
            .ToString();
    }

    /// <summary>
    /// 12-11 ruling (10:42, coordinator): the second look-up runs only for a model that is not the built-in one and whose
    /// name does not show fewer than 3 billion parameters (no size in the name: it runs). On the acceptance page the
    /// built-in 1.5B picked wrong sentences and filled points not on the page; 3B and 7B did not.
    /// </summary>
    public static bool AppliesTo(string? modelId)
    {
        var id = (modelId ?? string.Empty).Trim();
        if (id.Length == 0 || id.StartsWith("builtin", StringComparison.OrdinalIgnoreCase)) return false;
        return SizeOf(id) is not { } size || size >= 3.0;
    }

    /// <summary>The parameter count in billions a model name shows ("qwen2.5:1.5b" 1.5, "llama3:8b-instruct" 8), or null.</summary>
    /// <remarks>Also the effective size "e2b" (gemma3n) and sizes in millions ("smollm2:360m" is 0.36); review m7.</remarks>
    public static double? SizeOf(string? modelName)
    {
        var m = ParamSize().Match(modelName ?? string.Empty);
        if (!m.Success || !double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
        return m.Groups[2].Value.Equals("m", StringComparison.OrdinalIgnoreCase) ? n / 1000 : n;
    }

    [GeneratedRegex(@"(?<![\w.])e?(\d+(?:\.\d+)?)([bm])(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex ParamSize();

    /// <summary>The system line in the page's language.</summary>
    public static string SystemLine(string lang) =>
        PromptCatalog.Segment(PromptKeys.LectureEvidencePick, lang == "en" ? "system-en" : "system");

    [GeneratedRegex(@"^[a-z(（]")]
    private static partial Regex ContinuesLine();

    [GeneratedRegex(@"(?<=[.!?;])\s+|(?<=[。！？；])")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();

    // 12-14 ruling: not after ' or ’ either, so the "s" of "There's 1" or "page's 2nd" is not read as a label
    [GeneratedRegex(@"(?<![A-Za-z'’])S\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex SLabel();

    [GeneratedRegex(@"无|没有|\bnone\b", RegexOptions.IgnoreCase)]
    private static partial Regex NoneWord();

    [GeneratedRegex("[A-Za-z]{2,}")]
    private static partial Regex EnglishWord();
}

/// <summary>The second look-up of 12-11 (<see cref="EvidencePick"/>), after the first one in <c>EvidenceAsync</c>.</summary>
public sealed partial class DocLecture
{
    private async Task<List<EvidencePoint>> PickEmptyAsync(int page, List<EvidencePoint> list, string source, string pageText,
        string selection, IModelProvider provider, CancellationToken ct)
    {
        if (!EvidencePick.AppliesTo(provider.Id))
        {
            _log?.Invoke($"evidence pick: off for {provider.Id} (built-in or under 3b)");
            return list;
        }

        var empty = list.Where(p => p.State == EvidenceState.NotFound && EvidencePick.SameLanguage(p.Text, source))
            .Take(EvidencePick.MaxPoints).ToList();
        if (empty.Count == 0) return list;
        // the page's own sentences (the box is a part of the page; both together repeat sentences with other line breaks);
        // a page with no text of its own (a picture page read into the box) uses the box
        var sentences = EvidencePick.Sentences(string.IsNullOrWhiteSpace(pageText) ? source : pageText);
        if (sentences.Count == 0) return list;

        var lang = EvidencePick.IsChinese(source) ? "zh" : "en"; // the page's language, so the sentences and the ask agree
        _log?.Invoke($"evidence pick: {empty.Count} point(s), {sentences.Count} sentences: "
                     + Clip(string.Join(" | ", sentences.Select((x, i) => $"[S{i + 1}] " + Collapse(x))), 900));
        var system = EvidencePick.SystemLine(lang);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(EvidencePick.Budget);
        foreach (var point in empty)
        {
            string raw;
            try
            {
                var user = EvidencePick.Prompt(page, sentences, point.Text, lang);
                PromptTrace?.Invoke(system, user);
                raw = (await ModelCalls.CompleteAsync(provider, system, user, budget.Token).ConfigureAwait(false)).Text;
            }
            catch (OperationCanceledException)
            {
                // the budget ran out, or the student skipped / a new result came in: the first look-up's verified quotes stay (review m5)
                _log?.Invoke(ct.IsCancellationRequested
                    ? "evidence pick: cancelled; the first look-up's results are kept"
                    : $"evidence pick: time ran out after {EvidencePick.Budget.TotalSeconds:0} s; the rest stay empty");
                break;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log?.Invoke("evidence pick failed: " + ex.Message);
                break;
            }

            var pick = EvidencePick.ParsePick(raw, sentences.Count);
            _log?.Invoke($"evidence pick: point {point.Index} answered \"{Clip(Collapse(raw), 40)}\" -> {pick?.ToString() ?? "none"}");
            if (pick is not { } n) continue;
            var quote = sentences[n - 1];
            if (!ReaderEvidence.Verify(quote, pageText, selection)) continue;
            var at = list.FindIndex(p => p.Index == point.Index);
            list[at] = point with { State = EvidenceState.Found, Quote = quote };
        }

        return list;
    }
}
