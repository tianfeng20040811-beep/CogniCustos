using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What a sentence that names a file from mail asks for (design 61, R2).</summary>
public enum MailFileWant
{
    /// <summary>The file itself: where it is, whether it came; to find, open, download or see it. The program lists it (R3).</summary>
    File,

    /// <summary>What is written in the file: the usual answer, with a note when the file is not in the knowledge base (R4).</summary>
    Inside,

    /// <summary>Something else, such as writing, making or passing something on: the usual path.</summary>
    Other,
}

/// <summary>
/// Design 61 (the second half of design 55's step 7): a question about a file that came with mail, such as "老师发的座位表在哪" or
/// "did the seating plan come". R1: the sentence names a file of a mail read (<see cref="Named"/>), or speaks of an attachment
/// without its name (<see cref="SaysAttachment"/>). R2: the local model, or the words when there is none, says whether the
/// student wants the file, what it says, or something else (<see cref="Read"/>, <see cref="ByWords"/>). Only the sentence and the
/// file's name go to the model (<see cref="User"/>), never the mail.
/// </summary>
public static partial class MailFileQuestion
{
    /// <summary>The model's answer, held to one of three words (R2).</summary>
    public const string Schema =
        """{"type":"object","properties":{"wants":{"type":"string","enum":["file","inside","other"]}},"required":["wants"],"additionalProperties":false}""";

    /// <summary>
    /// Words that want the file itself (R2): where it is, finding it, whether it came, opening, downloading or seeing it. "发给小明"
    /// and "send it to Ben" pass a file on and are not here; "发了吗" and "has Dr Lim sent" ask whether it came.
    /// </summary>
    [GeneratedRegex(@"在哪|哪里|哪儿|去哪|放哪|找|有没有|发了吗|发了没|发来|发过来|寄来|收到|下载|打开|给我看|发给我|发我|看看|看一下|看一眼"
                    + @"|(?<![A-Za-z])(?:where|find|locate|is\s+there|do\s+i\s+have|show\s+me|open|download|have\s+a\s+look|let\s+me\s+see"
                    + @"|(?:can|could|may)\s+i\s+(?:see|get|have)|did\s+(?:\S+\s+){0,5}?(?:come|arrive|get\s+sent)"
                    + @"|ha(?:s|ve)\s+(?:\S+\s+){0,4}?(?:sent|come|arrived))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileWord();

    /// <summary>A question of the sentence's own (R2): one that wants no file asks what the file says.</summary>
    [GeneratedRegex(@"[?？]\s*$|吗|什么|啥|哪|几|多少|怎么|怎样|如何|为什么|是否|是不是"
                    + @"|^\s*(?:what|which|how|why|when|who|whose|does|do|did|is|are|was|were|can|could|will|would|should|has|have|am)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuestionWord();

    /// <summary>
    /// Asks for what the file says in other words: summarise or explain it. Line E, 12-19: R2's word reading sends these to the
    /// usual answer as "inside", as the 3B and 7B do, so that R4's note can follow; design 61 lists them under neither.
    /// </summary>
    [GeneratedRegex(@"总结|概括|归纳|解释|讲讲|讲一下|说说|(?<![A-Za-z])(?:summari[sz]e|summary|explain)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SummaryWord();

    /// <summary>
    /// R1's second way in: an attachment, or the file someone sent, without its name. "Attachment" alone is also a word of psychology
    /// ("what is attachment theory", "secure attachment"): it counts with an article or a possessive before it, in the plural, or with a
    /// word that wants a file, and never before theory, style, figure and the like (review 12-23).
    /// </summary>
    [GeneratedRegex(@"附件|发(?:来|过来|给我)?的(?:那个|那份|这个|这份)?(?:文件|资料|文档)"
                    + @"|(?<![A-Za-z])(?:(?:(?:the|an?|that|this|his|her|their|my|any|which|email|mail|e-mail|\S+['’]s)\s+attachment|attachments)"
                    + @"(?!\s+(?:theor|style|figure|bond|type|disorder|pattern|behaviou?r|issue|anxiet|between|to\s+(?:the|a|his|her|their|one)))"
                    + @"|(?:file|document)s?\s+(?:that\s+)?(?:\S+\s+){1,3}?sent"
                    + @"|sent\s+(?:me\s+|us\s+)?(?:the|a|that)\s+(?:file|document))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttachmentWord();

    [GeneratedRegex(@"""wants""\s*:\s*""(\w+)""", RegexOptions.CultureInvariant)]
    private static partial Regex WantsField();

    [GeneratedRegex(@"[一-鿿]+|[A-Za-z]+|\d+", RegexOptions.CultureInvariant)]
    private static partial Regex Piece();

    /// <summary>
    /// Phrases of a Chinese file name that tell when or which exam, not which file: "第九周有什么作业" is not about 第九周课件.pdf, nor
    /// "春季学期什么时候开始" about 2026年春季学期校历.pdf (review 12-23).
    /// </summary>
    [GeneratedRegex(@"第[一二三四五六七八九十百零〇]+(?:周|星期|章|讲|节|次|课|部分|单元|题|组|页)?|[春夏秋冬]季?学期|[上下本新这第一二]?个?学期|学年|年度?|期[中末]|考试|测验|小测|星期[一二三四五六日天]?|周[一二三四五六日天]",
        RegexOptions.CultureInvariant)]
    private static partial Regex GenericHan();

    /// <summary>A kind of document: with one of these, a whole name made of common words still names the file ("第九周课件", "Lecture notes").</summary>
    private static readonly string[] DocumentHan = ["课件", "讲义", "笔记", "报告", "资料", "大纲", "说明", "通知", "安排", "须知", "表", "卷", "作业", "论文", "提纲"];

    private static readonly HashSet<string> DocumentLatin = Plain("notes", "slides", "report", "sheet", "worksheet", "form", "guide", "template", "list", "table",
        "paper", "assignment", "tutorial", "lab", "lecture", "homework", "handout", "timetable", "schedule", "letter", "notice", "summary", "review", "answers", "questions", "reading");

    /// <summary>Chinese words of two characters that name no file in particular ("作业在哪" is not about 作业.pdf).</summary>
    private static readonly HashSet<string> CommonHan = new(StringComparer.Ordinal)
    {
        "通知", "作业", "考试", "课件", "讲义", "笔记", "报告", "资料", "附件", "文件", "课程", "老师", "同学", "时间", "安排", "说明",
        "成绩", "大纲", "邮件", "学生", "小组", "实验", "论文", "图片", "照片", "表格", "日程", "日历", "截止", "提交", "重要", "更新",
    };

    /// <summary>Latin words that name no file in particular on their own ("where are my notes" is not about week9_notes.pdf).</summary>
    private static readonly HashSet<string> CommonLatin = Plain(
        "note", "notes", "slide", "slides", "lecture", "lectures", "chapter", "assignment", "assignments", "homework", "tutorial",
        "tutorials", "report", "reports", "document", "documents", "course", "class", "classes", "exam", "exams", "final", "version",
        "information", "semester", "student", "students", "please", "update", "updated", "email", "emails", "mail", "file", "files",
        "attachment", "attachments", "week", "weeks", "draft", "copy", "scan", "scanned", "image", "photo", "picture", "untitled",
        "question", "questions", "answer", "answers", "lesson", "lessons", "project", "presentation", "meeting", "schedule", "list",
        "table", "group", "important", "guide", "template", "form", "sheet", "worksheet", "reading", "readings", "material", "materials",
        "where", "there", "about", "which", "what", "with", "from", "this", "that", "your", "have", "need", "open", "show", "find",
        "the", "and", "for", "are", "was", "can", "you", "not", "any", "all", "new", "see", "got", "his", "her", "our", "its",
        // review 12-23: days, months and the words of ordinary questions ("do I have class on Friday" is not about Friday lab notes.pdf)
        "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "today", "tomorrow", "yesterday", "morning", "afternoon", "evening", "night",
        "january", "february", "march", "april", "june", "july", "august", "september", "october", "november", "december", "month", "year", "date", "time", "deadline",
        "paper", "notice", "letter", "summary", "review", "sample", "mark", "result", "test", "quiz", "quizzes", "midterm", "submission", "submit", "due", "lab", "handout",
        "room", "venue", "hall", "office", "building", "number", "page", "part", "section", "topic", "unit", "module", "subject", "university", "school", "faculty",
        "department", "lecturer", "teacher", "professor", "doctor", "introduction", "overview", "general", "basic", "example", "solution", "study", "work", "help",
        "how", "why", "who", "when", "does", "did", "has", "had", "will", "would", "could", "should", "been", "just", "into", "some", "more", "than", "they", "them",
        "how", "one", "two", "first", "second", "third", "last", "next", "other", "also", "only", "send", "sent", "come", "came", "look", "give", "tell", "know", "want");

    /// <summary>The words as <see cref="Norm"/> writes them, so "classes" and "class" are the same common word.</summary>
    private static HashSet<string> Plain(params string[] words) => words.Select(Norm).Concat(words).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Words around a name that ask for nothing more ("座位表呢", "my seating plan?", "the marking rubric please").</summary>
    private static readonly string[] HanFillers = ["我的", "那个", "那份", "这个", "这份", "麻烦", "请", "呢", "吗", "啊", "呀", "吧", "嘛"];

    private static readonly HashSet<string> LatinFillers = new(StringComparer.OrdinalIgnoreCase) { "the", "a", "an", "my", "our", "please", "pls", "plz" };

    /// <summary>True when the sentence speaks of an attachment, or of the file someone sent, without its name (R1).</summary>
    public static bool SaysAttachment(string? message) => !string.IsNullOrWhiteSpace(message) && AttachmentWord().IsMatch(message);

    /// <summary>True when the sentence has a Chinese character: the prompt and the question to the model are then Chinese.</summary>
    public static bool Chinese(string message) => message.Any(c => c is >= '一' and <= '鿿');

    /// <summary>The question to the model: the file's name and the student's sentence, nothing of the mail (R2).</summary>
    public static string User(string name, string message) =>
        Chinese(message) ? $"文件：{name}\n学生：{message}" : $"File: {name}\nStudent: {message}";

    /// <summary>
    /// The indexes of the file names the sentence names (R1). Chinese: a whole piece of the name of two characters or more that is
    /// not a common word ("座位表.pdf"), or three characters or more in a row ("座位表" in "期中考试座位表.pdf"). Latin: two words of the
    /// name in a row ("seating plan"), or one word of five letters or more that is not common ("timetable"); a course code alone
    /// ("ABC101 在哪" asks for a room) does not count. Common words and phrases ("final exam", "第九周", "Friday") name a file only as the
    /// whole of its name with a kind of document in it ("第九周课件", "lecture notes"), or when its full name is typed (review 12-23).
    /// </summary>
    /// <param name="senders">Senders the sentence names: their words ("Dr Lim") name no file ("Dr Lim notes.pdf").</param>
    public static IReadOnlyList<int> Named(string? message, IReadOnlyList<string> names, IReadOnlyList<string>? senders = null)
    {
        if (string.IsNullOrWhiteSpace(message)) return [];
        var said = Piece().Matches(message).Select(m => m.Value).ToList();
        var saidHan = said.Where(IsHan).ToList();
        var saidLatin = said.Where(p => !IsHan(p)).Select(Norm).ToList();
        var people = (senders ?? []).SelectMany(s => Piece().Matches(s).Select(m => IsHan(m.Value) ? m.Value : Norm(m.Value))).ToHashSet(StringComparer.Ordinal);
        var found = new List<int>();
        for (var i = 0; i < names.Count; i++)
            if (Stem(names[i]) is var stem && stem.Length < names[i].Length && message.Contains(names[i], StringComparison.OrdinalIgnoreCase)
                || Names(stem, saidHan, saidLatin, people)) found.Add(i);
        return found;
    }

    /// <summary>The sentence without the words of the file's name: "open the seating plan" asks for no plan to be made (review 12-23).</summary>
    public static string WithoutName(string message, string name)
    {
        var rest = message;
        for (var spot = NameSpot(rest, name); spot is { } at; spot = NameSpot(rest, name)) rest = rest[..at.Start] + " \u00B7 " + rest[at.End..];
        return rest;
    }

    /// <summary>The file's name without its last extension (a name that is only an extension keeps it).</summary>
    public static string Stem(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot > 0 && name.Length - dot <= 6 ? name[..dot] : name;
    }

    /// <summary>
    /// What the student wants (R2), from the local model's answer, set right by the words: "other" with a word that wants the file is
    /// the file, and "other" that is a question of its own asks what the file says. No answer, or one that cannot be read, is the
    /// words' reading (<see cref="ByWords"/>).
    /// </summary>
    public static MailFileWant Read(string? reply, string message, string name)
    {
        if (Parse(reply) is not { } said) return ByWords(message, name);
        if (said != MailFileWant.Other) return said;
        if (WantsIt(message, name)) return MailFileWant.File;
        if (OnlyDescribes(message, name)) return MailFileWant.Other;
        return QuestionWord().IsMatch(message) ? MailFileWant.Inside : MailFileWant.Other;
    }

    /// <summary>The word in the model's {"wants": …}; null when there is none of the three.</summary>
    public static MailFileWant? Parse(string? reply) =>
        reply is not null && WantsField().Match(reply) is { Success: true } m
            ? m.Groups[1].Value.ToLowerInvariant() switch
            {
                "file" => MailFileWant.File,
                "inside" => MailFileWant.Inside,
                "other" => MailFileWant.Other,
                _ => null,
            }
            : null;

    /// <summary>
    /// R2 without a model (none on this computer, the built-in 1.5B, or no answer in time): a word that wants the file, or nothing but
    /// the file's name, is the file; a question of its own, or "summarise", asks what it says; anything else is the usual path.
    /// </summary>
    public static MailFileWant ByWords(string message, string name)
    {
        if (WantsIt(message, name) || OnlyTheName(message, name)) return MailFileWant.File;
        if (OnlyDescribes(message, name)) return MailFileWant.Other;
        return QuestionWord().IsMatch(message) || SummaryWord().IsMatch(message) ? MailFileWant.Inside : MailFileWant.Other;
    }

    /// <summary>「看看」 and "have a look": they want the file, unless the sentence asks a question of its own ("帮我看一下作业三第二题怎么做").</summary>
    [GeneratedRegex(@"看看|看一下|看一眼|(?<![A-Za-z])(?:have\s+a\s+look|let\s+me\s+see)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LookWord();

    [GeneratedRegex(@"什么|啥|哪|几|多少|怎么|怎样|如何|(?<![A-Za-z])(?:what|which|how|why|when|who|whose)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnQuestion();

    /// <summary>What may stand between the name and the end, or the word that wants it: nothing that makes the name a part of something else.</summary>
    [GeneratedRegex(@"^(?:[\s·,，、。；;.!！?？]|那个|那份|这个|这份|文件|文档|附件|现在|到底|一般|应该|老师|同学|我|你|他|她|它|们|都|还|已经|呢|吗|啊|呀|吧|嘛|了|的(?=文件|文档|附件|$)|在|是|\.?(?:pdf|docx?|pptx?|xlsx?)"
                    + @"|\S{1,6}?发(?:来|给我|过来)?的(?=\s*(?:文件|文档|附件|[,，。?？]|$))|(?<![A-Za-z])(?:(?:that\s+|which\s+)?(?:\S+\s+){1,3}?(?:sent|shared|e-?mailed|gave)|from\s+(?:(?:Dr|Prof|Mr|Ms|Mrs)\.?\s+)?\S+)(?![A-Za-z])"
                    + @"|(?<![A-Za-z])(?:file|document|attachment|pdf|please|pls|yet|now|again|here|to\s+me|me|it|is|for|from|that|which|in|on|by|with|and|then|today|already|anywhere|somewhere)(?![A-Za-z]))*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Passing();

    /// <summary>Between the word that wants something and the name: the name is what is wanted unless one of these stands there.</summary>
    [GeneratedRegex(@"做|写|画|编|弄|改|人|关于|(?<![A-Za-z])(?:for|about|on|of|with|in|to|between)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Between();

    /// <summary>
    /// R2 (review 12-23): a word that wants a file is there, and it is this file that is wanted, not something the name only describes:
    /// "操作系统的课在哪" and "where is the operating systems class" ask for a class, "can I get an extension for assignment 2" for an
    /// extension. "Where" beside the name of a file is still the file.
    /// </summary>
    public static bool WantsIt(string message, string name)
    {
        var wants = FileWord().Matches(message);
        if (wants.Count == 0) return false;
        if (LookWord().IsMatch(message) && !FileWord().IsMatch(LookWord().Replace(message, " ")) && OwnQuestion().IsMatch(message)) return false;
        if (NameSpot(message, name) is not { } spot) return true;
        // the name inside it: "did the seating plan come", "has Dr Lim sent the marking rubric" up to its verb
        if (wants.Any(w => w.Index < spot.Start && w.Index + w.Length > spot.End)) return true;
        // after the name: up to the next word that wants something, nothing may stand that is wanted itself ("座位表，你找一下" / "操作系统的课在哪")
        var after = message[spot.End..];
        if (FileWord().Match(after) is { Success: true } next) return Passes(after[..next.Index]);
        // before it, in the same sentence: "where is the seating plan", not "extension for assignment 2"
        var start = message.LastIndexOfAny(Ends, Math.Max(0, spot.Start - 1)) + 1;
        var end = after.IndexOfAny(Ends);
        return wants.Where(w => w.Index >= start && w.Index + w.Length <= spot.Start).Select(w => w.Index + w.Length).ToList() is [.., var last]
               && !Between().IsMatch(message[last..spot.Start]) && Passes(end < 0 ? after : after[..end]);
    }

    private static readonly char[] Ends = ['。', '?', '？', '!', '！', ';', '；', '\n'];

    private static bool Passes(string between) => Passing().Match(between).Length >= between.TrimEnd().Length;

    /// <summary>
    /// The name only describes something else that is looked for ("操作系统的课在哪", "where is the operating systems class", "an extension
    /// for assignment 2"): neither the file nor what it says.
    /// </summary>
    private static bool OnlyDescribes(string message, string name)
    {
        if (!FileWord().IsMatch(message) || NameSpot(message, name) is not { } spot || WantsIt(message, name)) return false;
        var after = message[spot.End..];
        return Described().IsMatch(after) && !Passes(after) || FileWord().Match(message[..spot.Start]) is { Success: true } want
            && AboutIt().IsMatch(message[(want.Index + want.Length)..spot.Start]);
    }

    [GeneratedRegex(@"^(?:的(?!文件|文档|附件|内容)|\s*[A-Za-z]+(?:es|s)?\s*(?:[?？.!！]|$))", RegexOptions.CultureInvariant)]
    private static partial Regex Described();

    [GeneratedRegex(@"关于|(?<![A-Za-z])(?:for|about)\s+(?:the\s+|my\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AboutIt();

    /// <summary>Where the sentence says the file's name: the longest run both have, in characters of the sentence; null when it says none of it.</summary>
    private static (int Start, int End)? NameSpot(string message, string name)
    {
        (int Start, int End)? best = null;
        void Take(int start, int end)
        {
            if (best is not { } b || end - start > b.End - b.Start) best = (start, end);
        }

        if (message.IndexOf(name, StringComparison.OrdinalIgnoreCase) is >= 0 and var whole) return (whole, whole + name.Length);
        var stem = Piece().Matches(Stem(name)).Select(m => m.Value).ToList();
        foreach (var han in stem.Where(IsHan))
            if (CommonRun(han, message) is { Length: >= 2 } run && !CommonHan.Contains(run) && message.IndexOf(run, StringComparison.Ordinal) is >= 0 and var at) Take(at, at + run.Length);
        if (best is not null) return best;
        var latin = stem.Where(p => !IsHan(p)).Select(Norm).ToList();
        var said = Piece().Matches(message).Where(m => !IsHan(m.Value)).ToList();
        for (var s = 0; s < latin.Count; s++)
            for (var at = 0; at < said.Count; at++)
            {
                var run = 0;
                while (s + run < latin.Count && at + run < said.Count && latin[s + run] == Norm(said[at + run].Value)) run++;
                if (run > 1 || run == 1 && latin[s].Length >= 5 && !CommonLatin.Contains(latin[s]))
                    Take(said[at].Index, said[at + run - 1].Index + said[at + run - 1].Length);
            }

        return best;
    }

    /// <summary>True when the sentence says nothing but the file's name and words that ask for nothing more (R2).</summary>
    public static bool OnlyTheName(string message, string name)
    {
        var stem = Piece().Matches(Stem(name)).Select(m => m.Value).ToList();
        var stemHan = stem.Where(IsHan).ToList();
        var stemLatin = stem.Where(p => !IsHan(p)).Select(Norm).ToHashSet(StringComparer.Ordinal);
        var any = false;
        foreach (var piece in Piece().Matches(message).Select(m => m.Value))
        {
            if (IsHan(piece))
            {
                var rest = piece;
                foreach (var han in stemHan)
                    for (var run = CommonRun(han, rest); run.Length >= 2; run = CommonRun(han, rest))
                    {
                        rest = rest.Replace(run, string.Empty, StringComparison.Ordinal);
                        any = true;
                    }

                foreach (var filler in HanFillers) rest = rest.Replace(filler, string.Empty, StringComparison.Ordinal);
                if (rest.Length > 0) return false;
            }
            else if (stemLatin.Contains(Norm(piece))) any = true;
            else if (!LatinFillers.Contains(piece)) return false;
        }

        return any;
    }

    private static bool Names(string stem, List<string> saidHan, List<string> saidLatin, IReadOnlySet<string> people)
    {
        var pieces = Piece().Matches(stem).Select(m => m.Value).ToList();
        foreach (var piece in pieces.Where(p => IsHan(p) && !people.Contains(p)))
            foreach (var said in saidHan)
            {
                if (piece.Length >= 2 && !CommonHan.Contains(piece) && said.Contains(piece, StringComparison.Ordinal)
                    && (Left(piece) > 0 || piece.Length >= 3 && DocumentHan.Any(d => piece.Contains(d, StringComparison.Ordinal)))) return true;
                if (CommonRun(piece, said) is { Length: >= 3 } run && Left(run) >= 2) return true;
            }

        var latin = pieces.Where(p => !IsHan(p)).Select(Norm).ToList();
        for (var start = 0; start < latin.Count; start++)
            for (var at = 0; at < saidLatin.Count; at++)
            {
                var run = 0;
                while (start + run < latin.Count && at + run < saidLatin.Count && latin[start + run] == saidLatin[at + run]) run++;
                if (run == 0) continue;
                var words = latin.Skip(start).Take(run).Where((w, k) => !IsCode(latin, start + k)).ToList();
                var telling = words.Where(w => char.IsLetter(w[0]) && w.Length >= 3 && !CommonLatin.Contains(w) && !people.Contains(w)).ToList();
                if (words.Count >= 2 && telling.Count > 0 || telling.Any(w => w.Length >= 5)) return true;
                // a name of common words only: all of it, with a kind of document in it ("lecture notes", "assignment 2")
                if (words.Count >= 2 && words.Count == latin.Where((_, k) => !IsCode(latin, k)).Count() && words.Any(DocumentLatin.Contains)) return true;
            }

        return false;
    }

    /// <summary>How many characters of a Chinese run are left without the phrases and words that name no file.</summary>
    private static int Left(string run)
    {
        var rest = GenericHan().Replace(run, " ");
        foreach (var word in CommonHan) rest = rest.Replace(word, " ", StringComparison.Ordinal);
        return rest.Count(c => c != ' ');
    }

    /// <summary>The longest run of characters both have (short strings: a file name and a sentence).</summary>
    private static string CommonRun(string a, string b)
    {
        var best = string.Empty;
        for (var i = 0; i < a.Length; i++)
            for (var j = i + best.Length + 1; j <= a.Length; j++)
            {
                var part = a[i..j];
                if (!b.Contains(part, StringComparison.Ordinal)) break;
                best = part;
            }

        return best;
    }

    /// <summary>A word of 2–4 letters followed by digits is a course code ("ABC" in "ABC101"), and so are the digits after it.</summary>
    private static bool IsCode(List<string> tokens, int i) =>
        (char.IsLetter(tokens[i][0]) && tokens[i].Length is >= 2 and <= 4 && i + 1 < tokens.Count && char.IsDigit(tokens[i + 1][0]) && tokens[i + 1].Length >= 2)
        || (char.IsDigit(tokens[i][0]) && tokens[i].Length >= 2 && i > 0 && char.IsLetter(tokens[i - 1][0]) && tokens[i - 1].Length is >= 2 and <= 4);

    private static bool IsHan(string piece) => piece[0] is >= '一' and <= '鿿';

    /// <summary>Lower case, and a plural "s" dropped from words of four letters or more ("timetables" names "timetable").</summary>
    private static string Norm(string word)
    {
        var lower = word.ToLowerInvariant();
        return lower.Length >= 4 && lower[^1] == 's' && lower[^2] != 's' ? lower[..^1] : lower;
    }
}
