using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The language an answer should be in, and whether it was (design 23, 3.3). The answer follows the question, not the
/// interface: "zh" when the question is Chinese, "en" when it is not ("not Chinese, follow the question": a Malay
/// question counts as "en" and a Malay or English answer is right).
/// </summary>
public static class AnswerLanguage
{
    private static readonly Regex LatinWord = new(@"[A-Za-z]+", RegexOptions.CultureInvariant);

    /// <summary>
    /// R15: only the first line with words, its first 200 characters (the whole message when no line has letters). Two
    /// Chinese characters or more, and no fewer than the Latin words, is "zh"; else any Latin letter is "en"; else the
    /// interface language ("好", "？").
    /// </summary>
    public static string Of(string? message)
    {
        var text = message ?? string.Empty;
        var line = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
        if (line.Length > 200) line = line[..200];
        if (!line.Any(char.IsLetter)) line = text;
        var cjk = line.Count(SearchTerms.IsCjk);
        var words = LatinWord.Matches(line).Count;
        if (cjk >= 2 && cjk >= words) return "zh";
        return words > 0 ? "en" : PromptLanguage.Code;
    }

    /// <summary>The message names a language itself ("翻成英文", "in Malay"): no last line, no check.</summary>
    public static bool Named(string? message) => ReaderPromptRules.NamesLanguage(message ?? string.Empty);

    /// <summary>R16: the last line of the chat turn's user message.</summary>
    public static string ChatLine(string code) => code == "en"
        ? "(Write the final answer in the language of the question above.)"
        : "（最终回答请用简体中文写。）";

    /// <summary>R16: the last line of a how-to question.</summary>
    public static string GuideLine(string code) => code == "en"
        ? "(Answer in the language of the question above.)"
        : "（请用简体中文回答。）";

    /// <summary>R18: the last line of the one try again.</summary>
    public static string StrongLine(string code) => code == "en"
        ? "(Important: the last answer was in Chinese. This time answer in the language of the question above, not in Chinese; course names, terms and file names may stay as written.)"
        : "（重要：上一次回答的语言不对。这一次整段用简体中文回答；课程名、术语、文件名可以保留原文。）";

    private static readonly Regex OwnLine = new(@"^\s*[（(]?\s*(?:回答语言|answer language)\s*[:：][^\n]*(?:\n|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-10 ruling: the reply without a first line that only repeats the answer-language rule ("回答语言：简体中文").</summary>
    public static string WithoutOwnLine(string? text) => OwnLine.Replace((text ?? string.Empty).Replace("\r", "").Trim(), "", 1).Trim();

    private static readonly Regex CodeBlock = new(@"```.*?```|`[^`\n]*`", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex Quoted = new(@"“[^”]*”|""[^""\n]*""|「[^」]*」|『[^』]*』|《[^》]*》|‘[^’]*’", RegexOptions.CultureInvariant);
    private static readonly Regex LatinInBrackets = new(@"[(（][A-Za-z0-9\s.,:;'&/+\-]*[)）]", RegexOptions.CultureInvariant);
    private static readonly Regex Address = new(@"(?:https?://|www\.)\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex FileName = new(@"[\w.\-]+\.(?:pdf|docx?|pptx?|xlsx?|txt|md|png|jpe?g|csv|zip)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CjkRun = new(@"[一-鿿]+", RegexOptions.CultureInvariant);

    /// <summary>
    /// R17: whether the answer is in the wrong language. Not counted: code, quoted text, brackets of Latin letters and
    /// numbers only, addresses, file names, and Latin words and runs of Chinese characters that stand as they are in
    /// <paramref name="context"/> (the student's words and the passages given to the model). Fewer than 8 letters left
    /// is not judged; else wrong when "zh" is expected and Chinese is under 30%, or "en" is expected and it is over.
    /// Before the context words go: no Chinese at all with 8 Latin letters or more (for "zh"), or no Latin letter with 8
    /// Chinese characters or more (for "en"), is wrong at once (the 12-10 ruling on R17).
    /// </summary>
    public static bool Wrong(string? answer, string expected, string? context)
    {
        var text = answer ?? string.Empty;
        var seen = context ?? string.Empty;
        foreach (var pattern in new[] { CodeBlock, Quoted, LatinInBrackets, Address, FileName }) text = pattern.Replace(text, " ");
        // design 23, R17 (a), 12-10 ruling: an answer with no word of the expected script at all is wrong even when it copies
        // the material word for word (the context words below would hide that); checked after quotes, addresses and file
        // names are gone, so a bare link or a quoted English sentence is not judged by it
        var allCjk = text.Count(SearchTerms.IsCjk);
        var allLatin = text.Count(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        // and for "en": no Latin letter with 4 Chinese characters or more is already wrong ("期末考试占60%。", 12-10 ruling)
        if (expected == "en" ? allLatin == 0 && allCjk >= 4 : allCjk == 0 && allLatin >= 8) return true;
        var known = new HashSet<string>(LatinWord.Matches(seen).Select(m => m.Value), StringComparer.OrdinalIgnoreCase);
        text = LatinWord.Replace(text, m => known.Contains(m.Value) ? " " : m.Value);
        text = CjkRun.Replace(text, m => seen.Contains(m.Value, StringComparison.Ordinal) ? " " : m.Value);

        var cjk = text.Count(SearchTerms.IsCjk);
        var latin = text.Count(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        if (cjk + latin < 8) return false;
        var share = (double)cjk / (cjk + latin);
        return expected == "en" ? share > 0.3 : share < 0.3;
    }
}
