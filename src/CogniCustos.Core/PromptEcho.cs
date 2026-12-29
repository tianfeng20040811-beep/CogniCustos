using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 57, R8: a small model sometimes answers with sentences of its own instructions. Asked "suggest a title for my report", the 3B wrote out
/// the two lines of the prompt that say which language to answer in (12-17). Those sentences go; what is the model's own stays.
/// </summary>
public static class PromptEcho
{
    /// <summary>Shorter pieces may be the same by chance ("直接回答问题。").</summary>
    private const int Shortest = 14;

    /// <summary>The program's own lines about earlier turns, as the prompt writes them ("• 学生问过「…」，你答过「…」").</summary>
    private static readonly Regex EarlierLine = new(@"^[ \t]*•[ \t]*(?:学生问过「|The student asked "").*$\n?", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>The label the calls already made carry in the prompt ("工具：{…}"), at the start of an answer.</summary>
    private static readonly Regex CallLabel = new(@"\A\s*(?:[-*•]\s*)?(?:调用工具|工具|Call)\s*[:：]\s*(?=\{|\n|\z)", RegexOptions.CultureInvariant);

    /// <summary>Real 3B, 12-25: the whole answer, and under it 「工具：{"action":"answer","text":"…the same once more…"}」. What stands above it is the answer.</summary>
    public static string WithoutCallBelow(string text) => CallBelow.Match(text) is { Success: true, Index: >= 20 } call ? text[..call.Index].TrimEnd() : text;

    /// <summary>Real 3B and 1.5B, 12-25: 「学生资料里对得上的原话是：…照它的意思讲，不要说反。」. The last sentence is what the question told the model.</summary>
    public static string WithoutKeepToIt(string text) => KeepToIt.Replace(text, string.Empty).TrimEnd();

    /// <summary>"I will proceed with only one action per turn. I will also ensure the response is in the language of your question.": two of its own rules, said to the student (4B, 12-27).</summary>
    public static string WithoutOwnRules(string? answer, string question) => answer is null || !OwnRules.IsMatch(answer) || AsksAboutLanguage.IsMatch(question) ? answer ?? string.Empty
        : WholeSentence.Replace(answer, m => OwnRules.IsMatch(m.Value) ? string.Empty : m.Value).Trim();

    private static readonly Regex WholeSentence = new(@"[^.!?。！？\n]+[.!?。！？]*[ \t]*", RegexOptions.CultureInvariant);

    private static readonly Regex OwnRules = new(@"\b(?:one|single)\s+(?:action|tool|call|step)s?\s+(?:per|a|each|in\s+(?:a|each|one)|at\s+a)\s+(?:turn|time|reply|response)\b|\bin\s+the\s+(?:same\s+)?language\s+of\s+(?:your|the|this)\s+(?:question|message|sentence)\b|每[轮次]只(?:做|能|会|进行)?一[个次步](?:动作|操作|工具|调用)|用(?:你|您)?(?:提问|问题)的语言(?:来)?(?:回答|回复)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex KeepToIt = new(@"(?:请?照它的意思讲[，,]\s*不要说反[。.]?|(?<=[.""'”’]\s?)Keep to its meaning\.)", RegexOptions.CultureInvariant);

    private static readonly Regex CallBelow = new(@"\n\s*(?:调用工具|工具|Tool|Call)\s*[:：]\s*\{\s*""(?:action|tool|name)""\s*:[\s\S]*\}\s*\z", RegexOptions.CultureInvariant);

    public static string WithoutCallLabel(string text) => CallLabel.Replace(text, string.Empty);

    /// <summary>What the prompt writes round a question about a pasted text: "学生问：…", "（用中文回答）", "请用中文写。", "答：" and the same in English.</summary>
    private static readonly Regex RoundIt = new(
        @"\A\s*(?:(?:学生问|学生说|答|回答|The student (?:asks|says)|Answer)\s*[:：]|[（(]\s*用[\u4e00-\u9fff]{1,6}(?:回答|写)\s*[）)]|\(\s*Answer in [^()\n]{1,40}\)|请用[\u4e00-\u9fff]{1,6}写\s*[。.]?\s*(?:\n|\z)|Write it in [A-Za-z ]{1,30}\.\s*(?:\n|\z))\s*",
        RegexOptions.CultureInvariant);

    private static readonly Regex InBrackets = new(@"[（(]\s*用[\u4e00-\u9fff]{1,6}回答\s*[）)]|\(\s*Answer in [^()\n]{1,40}\.?\s*\)", RegexOptions.CultureInvariant);

    /// <summary>
    /// User test, 12-24: the 1.5B wrote the student's own words again, then "（用中文回答）" and "答：", and only then the summary. An answer starts after
    /// them. The words of the student go only from the front, and only when something is left.
    /// </summary>
    public static string WithoutAsked(string? answer, string request)
    {
        var text = InBrackets.Replace(answer ?? string.Empty, string.Empty).Trim();
        var asked = request.Trim().TrimEnd(':', '：', '。', '.', '，', ',', ' ');
        while (text.Length > 0)
        {
            var cut = RoundIt.Match(text) is { Success: true } round ? round.Length : 0;
            if (cut == 0 && asked.Length >= 4 && text.TrimStart('「', '"', '“').StartsWith(asked, StringComparison.OrdinalIgnoreCase))
            {
                cut = text.IndexOf(asked, StringComparison.OrdinalIgnoreCase) + asked.Length;
                // "总结一下" is also how a sentence of the answer's own may begin
                if (cut < text.Length && !char.IsWhiteSpace(text[cut]) && !char.IsPunctuation(text[cut])) break;
                while (cut < text.Length && (char.IsWhiteSpace(text[cut]) || "」\"”：:。.，,".Contains(text[cut]))) cut++;
            }

            if (cut == 0) break;
            text = text[cut..].TrimStart();
        }

        return text;
    }

    private static readonly Regex Piece = new(@"[^。！？!?\n]+[。！？!?\n]*", RegexOptions.CultureInvariant);

    public static string Strip(string? answer, string instructions)
    {
        var text = answer ?? string.Empty;
        if (text.Length < Shortest || instructions.Length == 0) return text;
        var own = EarlierLine.Replace(text, string.Empty);
        if (!WithoutCallLabel(own).StartsWith('{')) own = WithoutCallLabel(own);   // before a call the label goes together with the call
        var found = own.Length != text.Length;
        var kept = Piece.Replace(own, piece =>
        {
            var said = piece.Value.Trim();
            if (said.Length < Shortest || !instructions.Contains(said, StringComparison.Ordinal)) return piece.Value;
            found = true;
            return string.Empty;
        });
        return found ? kept.Trim() : text;
    }

    /// <summary>
    /// 12-24, seen in the window: "翻译" on one word of a page came back as "把选中的内容翻译出来。只给译文，不要解释，不要加开场白。". A sentence of the task of a quick action is no
    /// part of its answer, however short it is.
    /// </summary>
    public static string WithoutTask(string? answer, string task)
    {
        var text = answer ?? string.Empty;
        var found = false;
        var kept = Piece.Replace(text, piece =>
        {
            var said = piece.Value.Trim();
            if (said.Length < 6 || !task.Contains(said, StringComparison.Ordinal)) return piece.Value;
            found = true;
            return string.Empty;
        });
        return found ? kept.Trim() : text;
    }

    private static readonly Regex Sentence = new(@"(?<=[。！？!?\n])|(?<=[.;])\s+", RegexOptions.CultureInvariant);

    /// <summary>What the model says of itself or of the student's things may be worded like the prompt ("我不能直接写主数据库…"): it stays.</summary>
    private static readonly Regex OfItself = new(@"^[\s\p{P}]*(?:我|I\b|My\b)", RegexOptions.CultureInvariant);

    private static readonly Regex AsksAboutLanguage = new(@"语言|中文|英文|英语|汉语|华文|翻译|\b(?:languages?|english|chinese|mandarin|malay|translat\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24 (real 1.5B, "dentist on the 5th at 10" - "The final answer is in the language of the question above."): a sentence of the prompt with a few
    /// words changed is the prompt's all the same. The lines about the answer's language are held to six words in ten, both ways round; the other
    /// instructions, which are about more than one thing, to seven in ten. Asked about a language, those lines are left alone; so is what
    /// <paramref name="given"/> says itself (the guide: "The answer follows the language of your question").
    /// </summary>
    public static string StripReworded(string? answer, string instructions, string question, string given = "")
    {
        var text = answer ?? string.Empty;
        var language = AsksAboutLanguage.IsMatch(question) ? [] : AnswerLanguage.OwnLines.SelectMany(l => Sentence.Split(l)).Select(Words).Where(w => w.Count >= 5).ToList();
        var others = Sentence.Split(instructions).Select(Words).Where(w => w.Count >= 6).ToList();
        var theirs = Sentence.Split(given).Select(Words).Where(w => w.Count >= 6).ToList();
        bool Near(HashSet<string> said, HashSet<string> ours, int ten) => said.Count(ours.Contains) is var both && both * 10 >= said.Count * ten && both * 10 >= ours.Count * ten;
        bool Ours(string piece) => !OfItself.IsMatch(piece) && Words(piece) is { Count: >= 6 } said && (language.Any(o => Near(said, o, 6)) || others.Any(o => Near(said, o, 7)))
                                    && !theirs.Any(t => said.Count(t.Contains) * 10 >= said.Count * 8);
        if (text.Trim().Length == 0 || !Sentence.Split(text).Any(Ours)) return text;
        return string.Join('\n', text.Replace("\r", string.Empty).Split('\n').Select(line => string.Join(' ', Sentence.Split(line).Where(p => !Ours(p))))).Trim();
    }

    // Chinese has no spaces: every two characters standing side by side count as a word
    private static readonly Regex Word = new(@"(?<w>[A-Za-z']+)|(?=(?<w>[\u4e00-\u9fff]{2}))", RegexOptions.CultureInvariant);

    private static HashSet<string> Words(string? text) =>
        Word.Matches(text ?? string.Empty).Select(m => m.Groups["w"].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Regex LanguageLine = new(@"(?:^[ \t]*(?:问题|Question)[ \t]*[:：][^\n（(]*\n?)?[ \t]*[（(]\s*(?=(?:the\s+)?(?:学生|用户|学弟(?:/学妹)?|student|user)\s*(?:要求|要的?是|asked\s+for|[^（()）\n]{1,20}[:：]))"
        + @"(?=[^（()）\n]*(?:中文|英文|英语|马来文|chinese|english|malay))(?=[^（()）\n]*(?:写|答|提问|wrote|write|answer|asked))[^（()）\n]*[)）][。.]?[ \t]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>
    /// Real 3B, 12-24: on the reader page "Translate this into Chinese" was answered with the prompt's last line as well, put into Chinese ("问题：翻译成中文（学生要求全部用中文写）。").
    /// A bracket about what language the student asked for is ours, with the "Question:" before it, unless <paramref name="given"/> (the page, the question) has it.
    /// </summary>
    public static string WithoutLanguageLine(string? answer, string given)
    {
        var text = (answer ?? string.Empty).Replace("\r", string.Empty);
        var kept = LanguageLine.Replace(text, m => given.Contains(m.Value.Trim().TrimEnd('。', '.'), StringComparison.Ordinal) ? m.Value : string.Empty);
        return kept.Length == text.Length || kept.Trim().Length == 0 ? text : Regex.Replace(kept, @"\n{3,}", "\n\n").Trim();
    }

    // "What I mean by "what it means" is …": the order "say what it means, why it is so, …" read out in front of the answer (3B, 12-25)
    private static readonly Regex MeansLead = new(@"^\s*what\s+(?:I|we)\s+mean\s+by\s+[""'\u201c\u2018]?(?:what\s+it\s+means|why\s+it\s+is\s+so)[""'\u201d\u2019]?\s*(?:is|:)\s*(?:that\s+)?(?<n>\S)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The answer without the words of our own order that it begins with.</summary>
    public static string WithoutMeansLead(string? answer) => MeansLead.Replace(answer ?? string.Empty, m => m.Groups["n"].Value.ToUpperInvariant());

    private static readonly Regex Clauses = new(@"[^。！？!?；;\n]+[。！？!?；;]*\s*", RegexOptions.CultureInvariant);

    private static readonly Regex OfTheLanguage = new(@"(?:用户|学生|学弟|学妹|提问|回答|作答|解答).{0,14}(?:的语言|语种)|语言(?:优先|作答|回答|来写)|用(?:简体)?中文(?:写|回答|作答)|\b(?:language\s+of\s+the\s+(?:question|explanation|student)|(?:answer|write|reply)\s+(?:\w+\s+){0,3}in\s+(?:simplified\s+)?(?:chinese|english|malay))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-25: the key point of a translated paragraph began 「用户提问的语言优先，使用用户提问的语言作答；」. A part of a sentence about the language of the answer is ours, unless the explanation itself
    /// (<paramref name="given"/>) speaks of that.
    /// </summary>
    public static string? WithoutLanguageTalk(string? point, string given) =>
        string.IsNullOrWhiteSpace(point) || !OfTheLanguage.IsMatch(point) || OfTheLanguage.IsMatch(given) ? point
            : Clauses.Replace(point.Replace("\r", string.Empty), m => OfTheLanguage.IsMatch(m.Value) ? string.Empty : m.Value).Trim();

    /// <summary>The answer says again, in nearly the same words, the line the program added to the prompt: six words in ten or more are that line's.</summary>
    public static bool Restates(string? answer, string line)
    {
        var (said, ours) = (Words(answer), Words(line));
        return said.Count >= 8 && said.Count(ours.Contains) * 10 >= said.Count * 6;
    }

    /// <summary>R6: what a failed tool said is about its own arguments when it names one of them; "no task #5" is about the student's things.</summary>
    public static bool IsComplaint(string said, IEnumerable<string> arguments) =>
        arguments.Any(a => Regex.IsMatch(said, $@"(?<![A-Za-z]){Regex.Escape(a)}(?![A-Za-z])", RegexOptions.CultureInvariant));

    /// <summary>
    /// R6: the answer reads out what a tool said about its own arguments ("section must be one of: brief, notes, proposals, output", the 7B on
    /// 帮我用英文写一句话跟老师请假, 12-17): two in five of those words or more are there (a Chinese answer keeps only
    /// the names), and they are a quarter of the answer or more. A complaint of three words or fewer can never have four in common: it counts when it
    /// stands in the answer as it was said ("错误：section is required\n\n请提供一个合适的沙箱写入内容。", the 3B on 帮我写一段话…, 12-24).
    /// </summary>
    public static bool ReadsOut(string? answer, string complaint)
    {
        var (said, ours) = (Words(answer), Words(complaint));
        if (ours.Count is > 0 and < 4) return (answer ?? string.Empty).Contains(complaint.Trim(), StringComparison.OrdinalIgnoreCase);
        var both = ours.Count(said.Contains);
        return both >= 4 && both * 5 >= ours.Count * 2 && both * 4 >= said.Count;
    }

    /// <summary>
    /// 12-24 (E23): the answer hands on what a tool that failed said, as it said it: under the label the program puts before it for the model ("Error: No cloud
    /// model is configured (enter an OpenAI-compatible endpoint in Settings)…", the 3B on "Can it ping my phone before class?"), or word for word. A few words
    /// are also what anybody would say ("There is no task #5."): those count only when they are all of the answer.
    /// </summary>
    public static bool HandsOnError(string? answer, IReadOnlyCollection<string> failures)
    {
        if (failures.Count == 0 || string.IsNullOrWhiteSpace(answer)) return false;
        static string Bare(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]+", " ", RegexOptions.CultureInvariant).Trim();
        var said = Bare(answer);
        return ErrorLabel.IsMatch(answer) || failures.Select(Bare).Any(f => f.Length > 0
            && (Said(f) ? said.Contains(f, StringComparison.OrdinalIgnoreCase) : said.Equals(f, StringComparison.OrdinalIgnoreCase)));
        static bool Said(string f) => Regex.Count(f, @"[A-Za-z0-9]+") >= 5 || Regex.Count(f, @"[一-鿿]") >= 10;
    }

    private static readonly Regex ErrorLabel = new(@"^[\s>*_`-]*(?:错误|出错|报错|error|ralat)(?:\s+(?:message|信息))?[\s*_`]*[：:]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-24 (E23): a failure that is about the program's own workings, never about the student's things: nothing in it is a finding for the answer.</summary>
    public static bool IsInner(string tool, string said) => tool.Equals("cloud.ask", StringComparison.OrdinalIgnoreCase) || InnerFailure.IsMatch(said);

    private static readonly Regex InnerFailure = new(@"\bthrew:|^unknown tool|^no applier|^change set failed|^no such file|只能读程序里的|\bread-only service\b|只读服务", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
