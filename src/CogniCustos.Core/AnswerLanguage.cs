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
        // 12-24: "FIFO 呢", "ACID 的 C 呢": one or two names and a Chinese particle at the end
        if (cjk >= 1 && words <= 3 && ChineseEnd.IsMatch(line) || cjk == 1 && words == 1 && line.Trim().Length <= 6 && SearchTerms.IsCjk(line.Trim()[^1])) return "zh";   // 「ok的」 (12-28)
        return words > 0 ? "en" : PromptLanguage.Code;
    }

    private static readonly Regex ChineseEnd = new(@"[呢吗嘛吧呀啊]\W*$", RegexOptions.CultureInvariant);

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

    // design 49, 5-2 R3: the small words of Malay; none is an English word ("bila", "apa"), so they tell the language and
    // nothing about what is meant
    private static readonly HashSet<string> MalayWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "yang", "untuk", "dengan", "tidak", "tak", "saya", "awak", "kami", "kita", "bila", "bilakah", "apa", "apakah", "mana", "siapa",
        "berapa", "kenapa", "mengapa", "bagaimana", "macam", "dan", "atau", "ini", "itu", "ada", "adakah", "ialah", "adalah", "akan",
        "sudah", "belum", "boleh", "bolehkah", "nak", "hendak", "perlu", "tolong", "dalam", "pada", "dari", "daripada", "kepada", "ke",
        "di", "oleh", "tentang", "sebelum", "selepas", "hari", "esok", "lusa", "minggu", "pukul", "tarikh", "tambah", "tambahkan",
    };

    /// <summary>
    /// Design 49, 5-2 R3: the question is Malay: more of its small words are Malay than English. As many of both (a sentence
    /// that mixes them) or none of either ("quiz 2?") goes by the interface.
    /// </summary>
    public static bool IsMalayQuestion(string? question)
    {
        var malay = 0;
        var english = 0;
        if (AnyWord.Matches(QuestionLine(question)).Select(m => m.Value).ToList() is { Count: > 2 } all && all.Count(MalayWords.Contains) == 1 && all.Any(w => w.Equals("dan", StringComparison.OrdinalIgnoreCase)) && !all.Any(MalayDoing.Contains) && !LocalMalay.NamesThing(QuestionLine(question))) return false;   // Dan is somebody
        foreach (Match m in AnyWord.Matches(QuestionLine(question)))
        {
            if (MalayWords.Contains(m.Value)) malay++;
            else if (EnglishWords.Contains(m.Value)) english++;
        }

        // 12-25: "tugasan 2 kena hantar 5 Januari", "batalkan mesyuarat kumpulan": no small word of either; what is done and when are Malay
        if (malay == english) malay += DoingIn(AnyWord.Matches(QuestionLine(question)).Select(m => m.Value).ToList());
        return malay == english ? PromptLanguage.Malay : malay > english;
    }

    /// <summary>12-25: the words of the sentence are Malay, whatever the interface: more small words, verbs and days of Malay than small words of English.</summary>
    public static bool IsMalaySaid(string? said)
    {
        var words = AnyWord.Matches(QuestionLine(said)).Select(m => m.Value).ToList();
        if (words.Count(MalayWords.Contains) == 1 && words.Any(w => w.Equals("dan", StringComparison.OrdinalIgnoreCase)) && !words.Any(MalayDoing.Contains) && words.Count > 2 && !LocalMalay.NamesThing(QuestionLine(said))) return false;   // "shopping w dan tmrw 11": Dan is somebody
        return words.Count(MalayWords.Contains) + DoingIn([.. words.Where(w => !MalayWords.Contains(w))], words.Any(MalayWords.Contains)) is > 0 and var malay && malay > words.Count(EnglishWords.Contains);
    }

    /// <summary>"18 Disember (Khamis) 2pm tutorial": the names of a month and a day are written so in English as well; they count only beside another word of Malay.</summary>
    private static int DoingIn(List<string> words, bool others = false) => words.Where(MalayDoing.Contains).ToList() is var found && (others || found.Any(w => !MalayDates.Contains(w))) ? found.Count : 0;

    private static readonly HashSet<string> MalayDates = new(StringComparer.OrdinalIgnoreCase) { "isnin", "selasa", "rabu", "khamis", "jumaat", "sabtu", "ahad", "januari", "februari", "mei", "julai", "ogos", "oktober", "disember" };

    // verbs, days and hours of Malay: they decide where the small words do not. The names of things are not here: "cancel mesyuarat kumpulan" is an English sentence
    private static readonly HashSet<string> MalayDoing = new(StringComparer.OrdinalIgnoreCase)
    {
        "kena", "hantar", "dihantar", "tukar", "tukarkan", "ubah", "ubahkan", "alih", "alihkan", "anjak", "anjakkan", "pindah", "pindahkan", "tangguh", "tangguhkan", "tunda", "tundakan", "sejam", "sehari", "seminggu", "awalkan", "lewatkan", "batal", "batalkan", "padam", "padamkan",
        "buang", "buangkan", "jadikan", "panjangkan", "pendekkan", "ringkaskan", "ringkasan", "catat", "catatkan", "letak", "letakkan", "masukkan", "ingatkan", "jumpa", "beritahu", "bagitahu", "maklumkan", "siap", "siapkan", "dah", "belajar", "makan", "balik", "pergi", "cuaca", "hujan", "sekarang", "terima",
        "isnin", "selasa", "rabu", "khamis", "jumaat", "sabtu", "ahad", "januari", "februari", "mei", "julai", "ogos", "oktober", "disember", "pagi", "petang", "malam", "hingga", "sehingga", "sampai", "depan", "lapang", "pula", "pulak", "dgn", "utk", "pkl", "mlm", "ptg", "kul", "kol", "esk", "sy", "ni", "harini", "arini", "mggu", "dpn", "mcm", "camne", "bile", "dh",
        "aku", "kau", "hujung", "berapakah", "lagi", "mula", "tamat", "ingat", "cuti", "setiap", "asal", "undur", "kembalikan", "dibatalkan", "ditukar", "diubah", "dialihkan", "dianjakkan", "dipindahkan", "ditangguhkan", "diawalkan", "kosong", "sibuk", "semalam", "tadi", "tandakan",
    };

    /// <summary>5-2: a passage is Malay: at least three of its small words are, and more than are English. Not by the interface.</summary>
    public static bool IsMalayText(string? text)
    {
        var words = AnyWord.Matches(text ?? string.Empty).Select(m => m.Value).ToList();
        var malay = words.Count(MalayWords.Contains);
        return malay >= 3 && malay > words.Count(EnglishWords.Contains);
    }

    /// <summary>
    /// 5-2: the prompts stay English, and only the line that names the language of the answer changes ("(Answer in English.)");
    /// where a line of a prompt is for a Malay answer, it goes through here.
    /// </summary>
    public static string InMalay(string line) => line.Replace("English", "Malay (Bahasa Melayu, as used in Malaysia)", StringComparison.Ordinal);

    /// <summary>
    /// 5-2: stands for the question where the student pressed a button and the answer is to be Malay: <see cref="Wrong"/> then
    /// lets a Malay (or English) answer pass, and <see cref="StrongLine"/> names Malay.
    /// </summary>
    public const string MalayRequest = "Tolong jelaskan petikan ini untuk saya.";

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

    private const string LanguageName = @"中文|汉语|华语|简体中文|繁体中文|简体|繁体|英文|英语|马来文|马来语|日文|日语|韩文|韩语|法文|法语|德文|德语|西班牙[文语]|阿拉伯[文语]|泰米尔[文语]|淡米尔[文语]";

    // 「翻成英文」「译成中文」「用英文回答」; not 「用英文怎么说」 (that one is answered in the question's language), not 「用英文写的这段」
    private static readonly Regex TargetZh = new(
        @"(?:(?:(?:翻译?|译)[^，。？！,?!\n]{0,12}?|写|改|换|转)\s*(?:成|为|作|到)|(?:翻译?|译)(?=\s*(?:" + LanguageName + @")\s*(?:$|[，。？！,.?!吧呢给])))\s*(?<name>" + LanguageName + @")"
        + @"|用\s*(?<name>" + LanguageName + @")(?!\s*(?:里|中)?\s*(?:怎么|怎样|如何|叫|是什么|的)|\s*(?:写|说|讲)\s*的|\s*(?:提问|问(?!题)|输入|搜|查))",
        RegexOptions.CultureInvariant);

    private static readonly Regex TargetLatin = new(
        @"(?:(?<!\b(?:written|is|are|was|were)\s)\bin|\binto|\bto)\s+(?:simple\s+|plain\s+|simplified\s+|traditional\s+)?(?<name>english|chinese|mandarin|malay|japanese|korean|french|german|spanish|arabic|tamil)\b"
        + @"|\b(?:dalam|ke|kepada)\s+(?:bahasa\s+)?(?<name>inggeris|melayu|cina|mandarin)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex JustTranslate = new(@"(?:翻译|译)(?:一下|下|这|此|整|全|以下|下面|出来|\s*$|[。！!吧])|\btranslate\b|\bterjemahkan\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AboutTranslation = new(@"怎么|如何|怎样|对吗|对不对|是什么", RegexOptions.CultureInvariant);

    private static readonly Regex HowToSay = new(@"\bhow\s+(?:do|does|would|can|could|to)\b.{0,20}?\b(?:say|write|spell|call)\b|\b(?:is|are)\b.{0,60}?\bcalled\b|\bword\s+for\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24, typed questions of the reader: the language the student asks the answer to be written in (「把这段翻译成英文」,
    /// "explain it in Chinese"), in the student's own word for it, and its code when the program can check it ("zh", "en").
    /// Null when none is asked for; a question about a language (「这段英文在讲什么」, 「栈用英文怎么说」) is not one.
    /// 「翻译一下」 alone goes by <paramref name="material"/>, as the translate action does: Chinese into English, anything
    /// else into the language of the question, English asked about in English into Chinese.
    /// </summary>
    public static (string Name, string? Code)? Target(string? question, string? material = null)
    {
        var line = QuestionLine(question);
        if (AsksInLanguage.IsMatch(line)) return null;
        var m = TargetZh.Match(line);
        if (!m.Success && !HowToSay.IsMatch(line)) m = TargetLatin.Match(line);
        if (!m.Success)
        {
            if (string.IsNullOrWhiteSpace(material) || !JustTranslate.IsMatch(line) || AboutTranslation.IsMatch(line)) return null;
            var zh = Of(line) == "zh";
            // 5-2: "Terjemahkan" over anything but Malay is wanted in Malay, and over Malay in English
            if (!zh && (IsMalayQuestion(line) || PromptLanguage.Malay && IsEnglish(material))) return IsMalayText(material) ? ("English", "en") : ("Malay (Bahasa Melayu)", null);
            var intoEnglish = ReaderPromptRules.MostlyChinese(material) || (!zh && !IsEnglish(material));
            return intoEnglish ? (zh ? "英文" : "English", "en") : (zh ? "中文" : "Chinese", "zh");
        }

        var name = m.Groups["name"].Value;
        if (char.IsAsciiLetter(name[0])) name = char.ToUpperInvariant(name[0]) + name[1..].ToLowerInvariant();
        return (name, name switch
        {
            "中文" or "汉语" or "华语" or "简体" or "简体中文" or "Chinese" or "Mandarin" or "Cina" => "zh",
            "英文" or "英语" or "English" or "Inggeris" => "en",
            _ => null,
        });
    }

    // 「这段英文在讲什么」 names the language of the material; 「把这段英文改短一点」 wants the result in it
    private static readonly Regex OfMaterial = new(
        @"(?:这|那|此|上面|下面|以上|以下|选中|框)[^，。？！,?!\n]{0,6}?(?:" + LanguageName + @")"
        + @"|\b(?:this|that|these|those|the)\s+(?:english|chinese|mandarin|malay|japanese|korean|french|german|spanish|arabic|tamil)\s+(?:text|passage|paragraph|sentence|word|phrase|page|part|line|version)s?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Rework = new(@"改|润色|缩|扩|续写|仿写|重写|\b(?:rewrite|rephrase|shorten|polish|correct|improve|fix|continue)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A typed question of the reader names a language and may want something written in it (「列三个英文例句」): R15, no last
    /// line and no check. A question about a passage that happens to be in that language is an ordinary one.
    /// </summary>
    public static bool NamedInReader(string? question) =>
        Named(question) && (!OfMaterial.IsMatch(QuestionLine(question)) || Rework.IsMatch(QuestionLine(question)));

    /// <summary>R16: the last line of the chat turn's user message.</summary>
    public static string ChatLine(string code) => code == "en"
        ? "(Write the final answer in the language of the question above.)"
        : "（最终回答请用简体中文写。）";

    /// <summary>A Chinese sentence in the usual characters and words (Simplified.cs).</summary>
    public static string PlainChinese(string message) => Simplified.Of(message);

    /// <summary>A sentence in Malay whose whole form is known, in English; null for any other (LocalMalay.Everyday.cs).</summary>
    public static string? MalayForm(string message) => LocalMalay.KnownForm(message);

    /// <summary>R16, for a question in Malay: a small model takes the language of the material unless it is named.</summary>
    public const string MalayLine = "(Write the final answer in Malay (Bahasa Melayu, as used in Malaysia). Course names and technical terms stay in English.)";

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
        : question == MalayRequest
            ? "(Important: the last answer was in the wrong language. This time answer in Malay (Bahasa Melayu, as used in Malaysia); course names, terms and file names may stay as written.)"
        : question is null || IsEnglishQuestion(question)
            ? "(Important: the last answer was in Chinese. This time answer in English; course names, terms and file names may stay as written.)"
            : "(Important: the last answer was in Chinese. This time answer in the language of the question above, not in Chinese; course names, terms and file names may stay as written.)";

    /// <summary>Every line above, for the check that an answer does not say one of them (<see cref="PromptEcho.StripReworded"/>).</summary>
    internal static IReadOnlyList<string> OwnLines =>
        [ChatLine("en"), ChatLine("zh"), MalayLine, GuideLine("en"), GuideLine("zh"), StrongLine("en"), StrongLine("zh"), StrongLine("en", "bila tutorial")];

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

    /// <summary>
    /// 12-14 ruling: an answer to an English question that is written in another Latin-script language (German). Words that
    /// stand in <paramref name="seen"/> (the question and the material) and names do not count.
    /// </summary>
    public static bool OtherLatinLanguage(string text, string seen)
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
        // 12-25: 「共享锁（S 锁）用于读，…」 to "im confused about shared vs exclusive locks": two letters in a whole Chinese paragraph are no English
        // 12-26: 「不对。」 to "so if I mess up quiz 1 it's only 5%, right": two letters and not one Latin one
        if (expected == "en" ? allCjk >= 4 && allLatin * 5 < allCjk || allCjk >= 2 && allLatin == 0 : allCjk == 0 && allLatin >= 8) return true;
        var known = new HashSet<string>(LatinWord.Matches(seen).Select(m => m.Value), StringComparer.OrdinalIgnoreCase);
        text = LatinWord.Replace(text, m => known.Contains(m.Value) ? " " : m.Value);
        text = CjkRun.Replace(text, m => seen.Contains(m.Value, StringComparison.Ordinal) ? " " : m.Value);

        var cjk = text.Count(SearchTerms.IsCjk);
        var latin = text.Count(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        if (cjk + latin < 8) return false;
        var share = (double)cjk / (cjk + latin);
        return expected == "en" ? share > 0.3 : share < 0.3;
    }

    private static readonly Regex Unsure = new(@"^\s*(?:(?:我)?(?:不确定|不清楚|不知道|无法(?:确定|翻译))|(?:I'm |I am )?not sure|I (?:do not|don't) know)\s*[。.!！]?\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    // a line of a program, an address or a command stays as it is in every language
    private static readonly Regex CodeSign = new(@"[{}=<>\\;_]|\(\)|(?:^|\s)--?[A-Za-z]|\w[./@]\w|://", RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24, seen in the window: asked to translate a few boxed words, the built-in model went on with them in English ("the rules had" came back as "the
    /// rules had to do with the following tasks:") and that stood there as the translation. Design 23 (R21) leaves translations out of <see cref="Wrong"/>,
    /// where a name kept as it is would count as a fault; so only this is asked: does the answer hold a translation at all.
    /// </summary>
    /// <param name="into">"zh" or "en" ("en" for a Malay translation too: only Chinese left standing is a fault there).</param>
    public static bool NotTranslated(string? answer, string passage, string into)
    {
        var text = answer ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text)) return true;
        // "不确定。" to the single word "Elicitation" (1.5B, 12-24)
        if (Unsure.IsMatch(text) && !Unsure.IsMatch(passage)) return true;
        var words = LatinWord.Matches(text).Select(m => m.Value).ToList();
        // a name or a word may stand as it was ("average周转time"); more Chinese than English is the passage copied ("The passage the student boxed: ABC123 第5讲：…").
        // What stands in brackets counts: "小组讨论 (group discussion)" has its translation there
        if (into == "en") return text.Count(SearchTerms.IsCjk) is > 0 and var left && left > words.Count * 2;
        if (text.Any(SearchTerms.IsCjk)) return Wrong(text, "zh", passage);
        if (words.Count == 0) return false;                                   // a number, a formula
        var boxed = LatinWord.Matches(passage).Select(m => m.Value).ToList();
        if (words.Except(boxed, StringComparer.OrdinalIgnoreCase).Count() >= 2) return true;   // it went on in English
        // nothing new in it: the passage came back as it was. A name or a line of code may; ordinary words may not
        var plain = boxed.Where(w => w.Length >= 3 && w.All(char.IsAsciiLetterLower)).ToList();
        // one "15.564" on a slide of sixty words does not make it code
        var code = CodeSign.Matches(passage).Count is > 0 and var signs && signs * 4 >= plain.Count;
        return !words.Except(boxed, StringComparer.OrdinalIgnoreCase).Any() && !code && (plain.Count >= 2 || boxed is [{ Length: >= 4 }] && plain.Count == 1);
    }
}
