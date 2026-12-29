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

    /// <summary>Design 43, R8: points in another language than the page; both kinds share <see cref="Budget"/>.</summary>
    public const int MaxCrossPoints = 6;
    public const int MaxSentences = 40;
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(8);

    /// <summary>Design 43, R17: a sentence up to this long is not cut at its semicolons ("A is …; B is …" is one comparison).</summary>
    public const int WholeEnglish = 160, WholeChinese = 60;

    /// <summary>
    /// The page's sentences in order: cut after . ! ? 。！？ and at line ends, but a line that goes on in lower case joins
    /// the line before it (a sentence wrapped across lines), and so does the rest of a sentence a slide breaks anywhere (<see cref="GoesOn"/>).
    /// "vs.", "e.g." and an initial end no sentence. A long sentence is cut after ; ；as well (design 43, R17). A page number is no sentence.
    /// Pieces under 6 or over 300 characters are left out, so every sentence offered can be verified as a quote.
    /// </summary>
    public static IReadOnlyList<string> Sentences(string? source, int max = MaxSentences, int least = ReaderEvidence.MinQuote)
    {
        var lines = new List<string>();
        var raw = (source ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var widest = raw.Count == 0 ? 0 : raw.Max(Width);
        for (var i = 0; i < raw.Count; i++)
        {
            if (PageNumber().IsMatch(raw[i]) && !(i > 0 && OpenEnd().IsMatch(raw[i - 1]))) continue; // "written in ⏎ 1991" is a year
            if (lines.Count > 0 && !EndsSentence(lines[^1]) && (ContinuesLine().IsMatch(raw[i]) || InBrackets(lines[^1], raw[i]) || GoesOn(raw[i - 1], raw[i], widest, raw)))
                lines[^1] = lines[^1] + "\n" + raw[i]; // kept as on the page, so the quote is the page's own text
            else lines.Add(raw[i]);
        }

        // the box and the page both go in (SourceText), so the same sentence can come twice with other line breaks: once is enough
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
            foreach (var piece in SentenceEnd().Split(line).SelectMany(Parts))
            {
                var s = piece.Trim();
                if (s.Length >= least && s.Length <= ReaderEvidence.MaxQuote && s.Count(char.IsLetter) >= 2 && // a row of numbers in a drawing is none
                     seen.Add(ReaderEvidence.Normalize(s))) result.Add(s);
                if (result.Count >= max) return result;
            }

        return result;
    }

    /// <summary>Design 43, R17: one sentence, or its parts at the semicolons when it is long.</summary>
    private static IEnumerable<string> Parts(string sentence)
    {
        var s = sentence.Trim();
        return s.Length <= (IsChinese(s) ? WholeChinese : WholeEnglish) ? [s] : Semicolon().Split(s);
    }

    /// <summary>
    /// Whether <paramref name="line"/> carries on the one before it although it does not start in lower case (real slides, 12-24): the one
    /// before stops at a comma or at a word nothing can end with, or this one starts with a word nothing starts with; or the break falls inside a Chinese word the page has elsewhere (「临界⏎区」),
    /// or a wide line with a comma in it is followed by the line with the full stop. Width alone would run the points of a list together.
    /// </summary>
    private static bool GoesOn(string before, string line, int widest, IReadOnlyList<string> page)
    {
        if (Bullet().IsMatch(line)) return false;
        if (OpenEnd().IsMatch(before) || OpenStart().IsMatch(line) || NoEnd().IsMatch(before)) return true;
        if (!SearchTerms.IsCjk(before[^1]) || !SearchTerms.IsCjk(line[0]) || Width(before) < 16) return false;
        var across = $"{before[^1]}{line[0]}";
        if (!"的了是有".Contains(before[^1]) && page.Any(l => l.Contains(across, StringComparison.Ordinal))) return true;
        return Width(before) >= widest * 0.85 && before.Contains('，') && "。！？；".Contains(line[^1]);
    }

    private static int Width(string line) => line.Sum(c => c > 0xFF ? 2 : 1);

    /// <summary>A bracket opened before is closed on this line: "(Classification and Regression ⏎ Trees)".</summary>
    private static bool InBrackets(string before, string line)
    {
        var close = line.IndexOfAny([')', '）']);
        return close >= 0 && line.IndexOfAny(['(', '（']) is var open && (open < 0 || open > close) && before.Count(c => c is '(' or '（') > before.Count(c => c is ')' or '）');
    }

    private static bool EndsSentence(string line) => line.Length > 0 && ".!?。！？:：".Contains(line[^1]) && !NoEnd().IsMatch(line);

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

    /// <summary>
    /// The point and the page (or one sentence of it) are in the same language, so their words can be compared; the others
    /// go by design 43 (<see cref="Judge"/>).
    /// </summary>
    public static bool SameLanguage(string? point, string? source) => IsChinese(point) == IsChinese(source);

    /// <summary>
    /// Design 43, R9: a point in another language than the page, with the sentence the model chose (<paramref name="chosen"/>,
    /// null when it chose none or was not asked) and the one the program counts to (<see cref="EvidenceAnchors.Best"/>).
    /// Found only when the program can compare something and all of it agrees; otherwise the sentence is only a possible one.
    /// </summary>
    public static EvidencePoint Judge(EvidencePoint point, string? chosen, IReadOnlyList<string> sentences)
    {
        EvidencePoint As(EvidenceState state, string quote) => point with { State = state, Quote = quote };
        if (chosen is null)
            return EvidenceAnchors.Best(point.Text, sentences) is { } own ? As(EvidenceState.Possible, own) : point;
        // a page in two languages: the sentence chosen is in the point's own language, so this is the usual look-up
        if (SameLanguage(point.Text, chosen)) return As(EvidenceState.Found, chosen);
        // decision 6: a Chinese sentence shares too few words with an English point to be sure
        if (IsChinese(chosen)) return As(EvidenceState.Possible, chosen);
        if (EvidenceAnchors.Holds(point.Text, chosen)) return As(EvidenceState.Found, chosen);
        return EvidenceAnchors.Count(point.Text, chosen) == 0 && EvidenceAnchors.Best(point.Text, sentences) is { } best
            ? As(EvidenceState.Possible, best)
            : As(EvidenceState.Possible, chosen);
    }

    /// <summary>The page's sentence a copied quote is (a part of), or the quote itself when it is more than one sentence.</summary>
    public static string Whole(string quote, IReadOnlyList<string> sentences)
    {
        var q = ReaderEvidence.Normalize(quote).TrimEnd('.', '。', ';', '；', ',', '，', ' ');
        return sentences.FirstOrDefault(s => ReaderEvidence.Normalize(s).Contains(q, StringComparison.Ordinal)) ?? quote;
    }

    /// <summary>
    /// The user message, in the page's language: the sentences labelled [S1], [S2]… (each cut to 200 characters for the
    /// model only), then the point and the question. Tried on qwen2.5:3b (12-11): plain "1." numbers with the point first
    /// got the same number for every point; the labels after the list got all four reworded points right.
    /// <paramref name="cross"/>: the point is in another language than the page (design 43, 4.3).
    /// </summary>
    public static string Prompt(int page, IReadOnlyList<string> sentences, string point, string lang, bool cross = false)
    {
        string Seg(string id) => PromptCatalog.Segment(PromptKeys.LectureEvidencePick, id + "-" + lang);
        var user = new StringBuilder().AppendLine(string.Format(Seg("ask"), page));
        for (var k = 0; k < sentences.Count; k++)
        {
            var s = Regex.Replace(sentences[k], @"\s+", " ");
            user.AppendLine($"[S{k + 1}] " + (s.Length > 200 ? s[..200] + "…" : s));
        }

        return user.AppendLine()
            .Append(Seg(cross ? "point-cross" : "point")).AppendLine(Regex.Replace(point, @"\s+", " ").Trim())
            .AppendLine()
            .Append(Seg(cross ? "question-cross" : "question"))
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

    /// <summary>
    /// Design 43, ruling of 12-24: whether a model is asked which sentence a point in another language is from. On an English page from
    /// 3 billion parameters; on a Chinese page the 3B found two of the four sentences where three were the line, so there it takes
    /// 7 billion. A name that shows no size is asked. Whoever is not asked still gets the sentence the program counts to.
    /// </summary>
    public static bool AsksAcross(string? modelId, bool chinesePage) =>
        chinesePage ? Large(modelId) : AppliesTo(modelId);

    /// <summary>From 7 billion parameters on, or a name that shows no size (a cloud model); never the built-in one.</summary>
    public static bool Large(string? modelId) => AppliesTo(modelId) && (SizeOf(modelId) is not { } size || size >= 7.0);

    /// <summary>The parameter count in billions a model name shows ("qwen2.5:1.5b" 1.5, "llama3:8b-instruct" 8), or null.</summary>
    /// <remarks>Also the effective size "e2b" (gemma3n) and sizes in millions ("smollm2:360m" is 0.36); review m7.
    /// Design 50, C3: a number in millions under 100 is not a parameter count ("-1m" is a context of one million
    /// tokens), so the next size in the name counts ("qwen2.5-7b-instruct-1m" is 7); with none left the size is not known.</remarks>
    public static double? SizeOf(string? modelName)
    {
        foreach (Match m in ParamSize().Matches(modelName ?? string.Empty))
        {
            if (!double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var n)) continue;
            if (!m.Groups[2].Value.Equals("m", StringComparison.OrdinalIgnoreCase)) return n;
            if (n >= 100) return n / 1000;
        }
        return null;
    }

    [GeneratedRegex(@"(?<![\w.])e?(\d+(?:\.\d+)?)([bm])(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex ParamSize();

    /// <summary>The system line in the page's language.</summary>
    public static string SystemLine(string lang) =>
        PromptCatalog.Segment(PromptKeys.LectureEvidencePick, lang == "en" ? "system-en" : "system");

    [GeneratedRegex(@"^[a-z(（]")]
    private static partial Regex ContinuesLine();

    // not after an abbreviation, an initial ("Keith D. Smith") or a factorial ("n! orders")
    [GeneratedRegex(@"(?<=[.!?])(?<!\b(?i:vs|e\.g|i\.e|cf|et|pg|figs?|eqs?|secs?|pp|al|dr|mr|mrs|ms|prof|approx|dept|vol)\.)(?<!\bNo\.(?=\s+\d))"
        + @"(?<!(?<=\b(?:\p{Lu}[\p{L}.]*|by))(?<!\b(?i:Plan|Type|Part|Step|Case|Class|Group|Option|Figure|Table|Appendix|Section|Process|Node|User|Module))\s\p{Lu}\.(?=\s+\p{Lu}))(?<!(?:\b[a-zA-Z]|\))!)\s+|(?<=[。！？])")]
    private static partial Regex SentenceEnd();

    [GeneratedRegex(@"[,，、(（]$|\b(?:the|an?|of|to|and|or|for|with|in|on|by|from|as|at|is|are|that|which|than|into|between|its|their|this|these|be|can|will|not)$|['’]s$|[和与或及在将把被对从为是一]$|(?<!是[^，。]*)的$")]
    private static partial Regex OpenEnd();

    // 「是」「的」 and so on; not 以、与、并、就、过, which start points of a list as well (以程序为单位、并发、就绪、过程)
    [GeneratedRegex(@"^(?:[=+,;:，、；)）]|[的和或及而但则都也才是](?!是))")]
    private static partial Regex OpenStart();

    /// <summary>A line that stops at an abbreviation or an initial goes on: "by Windsor W. ⏎ Hsu".</summary>
    [GeneratedRegex(@"\b(?i:vs|e\.g|i\.e|cf|et|et\s+al|figs?|eqs?|dr|mr|mrs|ms|prof|approx|dept|vol)\.$|\b(?:\p{Lu}[\p{L}.]*|by)(?<!\b(?i:Plan|Type|Part|Step|Case|Class|Group|Option|Figure|Table|Appendix|Section|Process|Node|User|Module))\s\p{Lu}\.$")]
    private static partial Regex NoEnd();

    [GeneratedRegex(@"^(?:[•·●○◦▪■□◆◇▶►➢✓*\uFFFD\uF000-\uF0FF]|[-–—]\s|\(?\d{1,2}[.)、)）]|[一二三四五六七八九十]{1,2}、|[(（][一二三四五六七八九十\d]{1,2}[)）])")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^(?:(?:lecture\s+\d+\s*[-–—|]*\s*)?(?:page|slide|p\.)\s*\d+(?:\s*(?:of|/)\s*\d+)?|第\s*\d+\s*页(?:\s*[/,，]?\s*共\s*\d+\s*页)?|[-–—\s]*\d{1,4}\s*(?:/\s*\d{1,4})?[-–—\s]*)$", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumber();

    [GeneratedRegex(@"(?<=;)\s+|(?<=；)")]
    private static partial Regex Semicolon();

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
    /// <summary>
    /// The points still empty are asked one by one, first those in the page's language, then the others (design 43, R8), within
    /// one budget. A sentence chosen for a point in another language is weighed by <see cref="EvidencePick.Judge"/>.
    /// </summary>
    private async Task<List<EvidencePoint>> PickEmptyAsync(int page, List<EvidencePoint> list, string source, string pageText,
        string selection, IReadOnlyList<string> whole, IModelProvider provider, CancellationToken ct)
    {
        if (!EvidencePick.AppliesTo(provider.Id))
        {
            _log?.Invoke($"evidence pick: off for {provider.Id} (built-in or under 3b)");
            return list;
        }

        var missing = list.Where(p => p.State == EvidenceState.NotFound).ToLookup(p => EvidencePick.SameLanguage(p.Text, source));
        var across = EvidencePick.AsksAcross(provider.Id, EvidencePick.IsChinese(source));
        var empty = missing[true].Take(EvidencePick.MaxPoints).Select(p => (Point: p, Cross: false))
            .Concat(missing[false].Take(across ? EvidencePick.MaxCrossPoints : 0).Select(p => (Point: p, Cross: true))).ToList();
        if (empty.Count == 0) return list;
        // the page's own sentences (the box is a part of the page; both together repeat sentences with other line breaks);
        // a page with no text of its own (a picture page read into the box) uses the box
        var sentences = EvidencePick.Sentences(string.IsNullOrWhiteSpace(pageText) ? source : pageText);
        if (sentences.Count == 0) return list;

        var lang = EvidencePick.IsChinese(source) ? "zh" : "en"; // the page's language, so the sentences and the ask agree
        _log?.Invoke($"evidence pick: {empty.Count} point(s), {empty.Count(e => e.Cross)} in another language, {sentences.Count} sentences: "
                     + Clip(string.Join(" | ", sentences.Select((x, i) => $"[S{i + 1}] " + Collapse(x))), 900));
        var system = EvidencePick.SystemLine(lang);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(EvidencePick.Budget);
        foreach (var (point, cross) in empty)
        {
            string raw;
            try
            {
                var user = EvidencePick.Prompt(page, sentences, point.Text, lang, cross);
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
            list[at] = cross ? EvidencePick.Judge(point, quote, whole) : point with { State = EvidenceState.Found, Quote = quote };
        }

        return list;
    }
}
