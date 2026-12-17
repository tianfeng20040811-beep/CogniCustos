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
        var line = QuestionLine(message);
        var cjk = line.Count(SearchTerms.IsCjk);
        var words = LatinWord.Matches(line).Count;
        if (cjk >= 2 && cjk >= words) return "zh";
        return words > 0 ? "en" : PromptLanguage.Code;
    }

    /// <summary>
    /// The part of a message its language is read from (R15): the first line with words, its first 200 characters; the
    /// whole message when no line has letters. 12-14 ruling: <see cref="Of"/> and the English test of a question both
    /// read this, so a Malay question with an English paragraph pasted under it stays a Malay question.
    /// </summary>
    private static string QuestionLine(string? message)
    {
        var text = message ?? string.Empty;
        // C06 ruling 3 (22a P11) follow-up, line A 12-17: a notice pasted first and the request after it ("<notice>\n帮我加进日历"):
        // the request is the student's own line, so it sets the language, as R15 keeps a pasted paragraph from setting it
        if (text.Contains('\n') && CogniCustosRuntime.SplitAttached(text) is { } parts
            && !text.TrimStart().StartsWith(parts.Words.Split('\n')[0].Trim(), StringComparison.Ordinal))
            text = parts.Words;
        var line = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
        if (line.Length > 200) line = line[..200];
        return line.Any(char.IsLetter) ? line : text;
    }

    /// <summary>12-14 ruling: the question is English, read from the same line as <see cref="Of"/>.</summary>
    public static bool IsEnglishQuestion(string? question) => IsEnglish(QuestionLine(question));

    /// <summary>
    /// The message names a language itself ("翻成英文", "in Malay"): no last line, no check. FB-19 (3) (12-16 Fable): only
    /// asking for the answer's language counts, so a message that names the language the student asks, types or searches in
    /// does not ("用中文问英文资料行吗", "Can I ask in Chinese about English materials?"; Q10 of the how-to set was answered in
    /// Chinese by 3B and 7B). <see cref="ReaderPromptRules.NamesLanguage"/> stays as it is.
    /// </summary>
    public static bool Named(string? message)
    {
        var text = message ?? string.Empty;
        return ReaderPromptRules.NamesLanguage(text) && !AsksInLanguage.IsMatch(text);
    }

    /// <summary>FB-19 (3): a language followed by 问、提问、输入、搜、查; "in {language}" within 20 characters after ask, type,
    /// search or speak.</summary>
    private static readonly Regex AsksInLanguage = new(
        @"(?:中文|汉语|华语|简体|繁体|英文|英语|马来文|马来语|日文|日语|韩文|韩语|法文|法语|德文|德语|(?:西班牙|阿拉伯|泰米尔|淡米尔)[文语]?)\s*(?:提问|问(?!题)|输入|搜|查)"
        + @"|\b(?:ask(?:s|ed|ing)?|typ(?:e|es|ed|ing)|search(?:es|ed|ing)?|speak(?:s|ing)?|spoke)\b.{0,20}?\bin\s+"
        + @"(?:english|chinese|mandarin|malay|melayu|bahasa|japanese|korean|french|german|spanish|arabic|tamil)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R16: the last line of the chat turn's user message.</summary>
    public static string ChatLine(string code) => code == "en"
        ? "(Write the final answer in the language of the question above.)"
        : "（最终回答请用简体中文写。）";

    /// <summary>R16: the last line of a how-to question.</summary>
    public static string GuideLine(string code) => code == "en"
        ? "(Answer in the language of the question above.)"
        : "（请用简体中文回答。）";

    /// <summary>
    /// R18: the last line of the one try again. 12-14 ruling: it names the language. An English question (see
    /// <see cref="IsEnglish"/>), or a reader action with no question (its "en" comes from the interface), gets "in English";
    /// a question in another Latin-script language (Malay) keeps "the language of the question above", so it is not pushed
    /// into English. (Saying only "not in Chinese" let qwen2.5:3b answer in German, 12-14.)
    /// </summary>
    public static string StrongLine(string code, string? question = null) => code != "en"
        ? "（重要：上一次回答的语言不对。这一次整段用简体中文回答；课程名、术语、文件名可以保留原文。）"
        : question is null || IsEnglishQuestion(question)
            ? "(Important: the last answer was in Chinese. This time answer in English; course names, terms and file names may stay as written.)"
            : "(Important: the last answer was in Chinese. This time answer in the language of the question above, not in Chinese; course names, terms and file names may stay as written.)";

    private static readonly HashSet<string> EnglishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "is", "are", "was", "were", "be", "of", "to", "in", "on", "at", "for", "with", "from", "by", "and", "or",
        "not", "it", "this", "that", "these", "my", "me", "i", "you", "your", "can", "could", "will", "would", "should", "do", "does",
        "did", "has", "have", "what", "when", "where", "which", "who", "why", "how", "there", "about", "after", "before", "then",
    };

    // the small words of other languages written in Latin letters (German, French, Spanish, Italian, Malay and Indonesian);
    // none is an English word
    private static readonly HashSet<string> OtherLatinWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "der", "die", "das", "und", "ist", "nicht", "von", "für", "ein", "eine", "einer", "dem", "den", "des", "im", "zu", "wann", "wie",
        "le", "la", "les", "est", "une", "du", "sont", "quand", "pour", "avec",
        "el", "los", "las", "es", "y", "una", "del", "cuándo", "cuando", "está", "para",
        "il", "di", "che", "sono", "quando",
        "yang", "dan", "ini", "itu", "adalah", "untuk", "bila", "bilakah", "apakah", "berapa", "akan", "pada", "dengan", "saya", "ke", "dari",
    };

    private static readonly Regex AnyWord = new(@"[^\W\d_]+", RegexOptions.CultureInvariant);

    private static readonly Regex SentenceStart = new(@"(?:^|[.!?:;]\s*|\n\s*)$", RegexOptions.CultureInvariant);

    /// <param name="seen">12-14 ruling: when given, a word of another language that stands in the question or the
    /// material, or that starts with a capital away from the start of a sentence (a name: "Yang Qiu", "Ooi Dan Mei"), is not
    /// counted as that language.</param>
    private static (int English, int Other) SmallWords(string text, string? seen = null)
    {
        var english = 0;
        var other = 0;
        HashSet<string>? known = seen is null ? null : new(AnyWord.Matches(seen).Select(m => m.Value), StringComparer.OrdinalIgnoreCase);
        foreach (Match m in AnyWord.Matches(text))
        {
            if (EnglishWords.Contains(m.Value)) english++;
            else if (OtherLatinWords.Contains(m.Value))
            {
                if (known is not null && (known.Contains(m.Value)
                    || (char.IsUpper(m.Value[0]) && !SentenceStart.IsMatch(text[..m.Index])))) continue;
                other++;
            }
        }
        return (english, other);
    }

    /// <summary>
    /// 12-14 ruling: the text is English, not only Latin letters: at least one common English word and more of them than
    /// small words of other Latin-script languages. Letters such as ä ö ü do not count (a name like Müller stays English).
    /// </summary>
    public static bool IsEnglish(string? text)
    {
        var (english, other) = SmallWords(text ?? string.Empty);
        return english >= 1 && english > other;
    }

    /// <summary>12-14 ruling: an answer to an English question that is written in another Latin-script language (German).</summary>
    private static bool OtherLatinLanguage(string text, string seen)
    {
        var (english, other) = SmallWords(text, seen);
        return other >= 2 && other > english;
    }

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
    /// <remarks>
    /// 12-14 ruling: when <paramref name="question"/> is given and is English (<see cref="IsEnglish"/>), an answer written in
    /// another Latin-script language is wrong too. A Malay question keeps the old check: a Malay or English answer is right.
    /// </remarks>
    public static bool Wrong(string? answer, string expected, string? context, string? question = null)
    {
        var text = answer ?? string.Empty;
        var seen = context ?? string.Empty;
        foreach (var pattern in new[] { CodeBlock, Quoted, LatinInBrackets, Address, FileName }) text = pattern.Replace(text, " ");
        if (expected == "en" && question is not null && IsEnglishQuestion(question) && OtherLatinLanguage(text, seen + "\n" + question)) return true;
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
