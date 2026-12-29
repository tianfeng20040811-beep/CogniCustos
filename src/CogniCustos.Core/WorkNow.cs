using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 57: two small questions the model on this computer answers before a sentence is taken for an entry. Does what the student wants
/// come in the answer, or go into their calendar or tasks? And, when the sentence brings a text along, do they want that text back in
/// another form? The intent frame read "翻译成英文：老师，我明天要去医院" as an event called "去医院" on all tiers (12-17).
/// </summary>
public static class WorkNow
{
    /// <summary>What a small question is shown of a long message: its beginning and its end, where the request stands.</summary>
    private const int Head = 140, Tail = 60;

    /// <summary>A longer text is not worked on in one go: the local models have room for about this much and its answer.</summary>
    public const int MaxText = 1500;

    private static string Part(string key, string name, bool chinese, string? sentence = null) =>
        PromptCatalog.Segment(key, chinese ? name : name + "-en", sentence is null ? null : new Dictionary<string, string> { ["sentence"] = Short(sentence) })
            .Replace("\r\n", "\n");

    internal static string Short(string sentence)
    {
        var one = Regex.Replace(sentence.Trim(), @"\s*\n\s*", " ");
        return one.Length <= Head + Tail + 10 ? one : one[..Head] + "……" + one[^Tail..];
    }

    public static string WhereSystem(bool chinese) => Part(PromptKeys.WorkWhere, "instruction", chinese);

    public static string WhereUser(string sentence, bool chinese) => Part(PromptKeys.WorkWhere, "examples", chinese, sentence);

    public static readonly ConstrainedOutput WhereOutput = new(
        "root ::= \"{\\\"where\\\": \\\"\" (\"reply\" | \"plan\") \"\\\"}\"",
        """{"type":"object","properties":{"where":{"type":"string","enum":["reply","plan"]}},"required":["where"]}""", 14);

    public static string WhoSystem(bool chinese) => Part(PromptKeys.WorkWho, "instruction", chinese);

    public static string WhoUser(string sentence, bool chinese) => Part(PromptKeys.WorkWho, "examples", chinese, sentence);

    public static readonly ConstrainedOutput WhoOutput = new(
        "root ::= \"{\\\"who\\\": \\\"\" (\"assistant\" | \"student\") \"\\\"}\"",
        """{"type":"object","properties":{"who":{"type":"string","enum":["assistant","student"]}},"required":["who"]}""", 14);

    /// <summary>True: the assistant does it, now; false: the student does it on that day, or it happens then; null: not an answer of that shape.</summary>
    public static bool? AssistantDoes(string? raw) => Word(raw, "who") switch { "assistant" => true, "student" => false, _ => null };

    /// <summary>
    /// R12: what is said right after a text was made for the student. Longer than this it is no change to a text in a few words. An English sentence takes
    /// more letters for the same: "Change Saturday to Sunday and make it more formal, I'm posting it in the group" was over the 60 and was read as a
    /// change of the calendar (built-in 1.5B, 12-24).
    /// </summary>
    public static bool FewWords(string message) => message.Trim().Length <= (InChinese(message) ? 60 : 140);

    public static string NextSystem(bool chinese) => Part(PromptKeys.WorkNext, "instruction", chinese);

    public static string NextUser(string sentence, bool chinese) => Part(PromptKeys.WorkNext, "examples", chinese, sentence);

    public static readonly ConstrainedOutput NextOutput = new(
        "root ::= \"{\\\"next\\\": \\\"\" (\"edit\" | \"ask\" | \"plan\" | \"new\" | \"talk\") \"\\\"}\"",
        """{"type":"object","properties":{"next":{"type":"string","enum":["edit","ask","plan","new","talk"]}},"required":["next"]}""", 14);

    /// <summary>
    /// True: the sentence changes the text just made. Named so, the 7B found all of 36 such sentences and the 3B 32; asked with the text under the
    /// sentence whether to reword it or to answer, the 3B said reword to nearly everything (12-17).
    /// </summary>
    public static bool ChangesText(string? raw) => Word(raw, "next") == "edit";

    private static readonly Regex Swap = new(
        @"(?:把|将)\s*[「“""']?(?<a>.+?)[」”""']?\s*(?:改成|改为|换成|换为|写成)|\b(?:change|replace|swap)\s+[""“']?(?<a>.+?)[""”']?\s+(?:to|with|for|by)\b|\binstead\s+of\s+[""“']?(?<a>.+?)[""”']?\s*[.!]?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"把周六改成周日", "say Tuesday instead of Monday": the words to be replaced, when they stand in the text. The 3B took the first one for a plan (12-17).</summary>
    public static string? ReplacedIn(string message, string text) =>
        Swap.Match(message ?? string.Empty) is { Success: true } m && m.Groups["a"].Value.Trim() is { Length: > 0 } old && text.Contains(old, StringComparison.OrdinalIgnoreCase) ? old : null;

    private static readonly Regex Politely = new(@"^\s*(?:(?:请|麻烦你?|帮我|能不能|能否|可不可以|可以|能)\s*)+|^\s*(?:(?:can|could|would|will)\s+you\s+)(?:please\s+)?|\s*(?:好吗|行吗|吗)?\s*[?？]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"能不能再客气一点", "can you make it shorter?": a request in the form of a question, without that form.</summary>
    public static string Plainly(string message) => Politely.Replace(message ?? string.Empty, string.Empty);

    public static string LineSystem(bool chinese) => Part(PromptKeys.WorkLine, "instruction", chinese);

    public static string LineUser(string line, bool chinese) => Part(PromptKeys.WorkLine, "examples", chinese, line);

    public static readonly ConstrainedOutput LineOutput = new(
        "root ::= \"{\\\"line\\\": \\\"\" (\"ask\" | \"text\") \"\\\"}\"",
        """{"type":"object","properties":{"line":{"type":"string","enum":["ask","text"]}},"required":["line"]}""", 14);

    /// <summary>True: the student says this line to the assistant; false: it belongs to the text they pasted; null: not an answer of that shape.</summary>
    public static bool? SaidToAssistant(string? raw) => Word(raw, "line") switch { "ask" => true, "text" => false, _ => null };

    /// <summary>The lines of a message that have something on them.</summary>
    public static IReadOnlyList<string> Lines(string? message) =>
        (message ?? string.Empty).Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>True: in the answer, now; false: into the calendar or the tasks; null: not an answer of that shape.</summary>
    public static bool? InTheReply(string? raw) => Word(raw, "where") switch { "reply" => true, "plan" => false, _ => null };

    public static string JobSystem(bool chinese) => Part(PromptKeys.WorkJob, "instruction", chinese);

    public static string JobUser(string sentence, bool chinese) => Part(PromptKeys.WorkJob, "examples", chinese, sentence);

    public static readonly ConstrainedOutput JobOutput = new(
        "root ::= \"{\\\"job\\\": \\\"\" (\"rewrite\" | \"answer\") \"\\\"}\"",
        """{"type":"object","properties":{"job":{"type":"string","enum":["rewrite","answer"]}},"required":["job"]}""", 14);

    /// <summary>Asked to name the job, the 3B got 3 of 64 sentences wrong; asked "is it the same text, yes or no", 16 (12-17).</summary>
    public static bool IsRewrite(string? raw) => Word(raw, "job") == "rewrite";

    private static string? Word(string? raw, string field)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(field, out var value)
                   && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static readonly Regex Quoted = new(@"「([^」]+)」|『([^』]+)』|“([^”]+)”|""([^""]+)""", RegexOptions.CultureInvariant);

    /// <summary>
    /// The request and the text a sentence brings along: the text stands after a colon (not one inside a clock time) or a line break, whichever
    /// comes first, or between quotation marks, with two letters or more on both sides ("把这段话翻译成英文：今天的课很有意思",
    /// "「作业要按时交」用英文怎么说"). Null when it brings none.
    /// </summary>
    public static (string Request, string Text)? Parts(string? message)
    {
        var all = (message ?? string.Empty).Replace("\r\n", "\n").Trim();
        static bool Says(string part) => part.Count(char.IsLetter) >= 2;
        foreach (var cut in new[] { CogniCustosRuntime.LabelColon(all), all.IndexOf('\n') }.Order())
            if (cut > 0 && Says(all[..cut]) && Says(all[(cut + 1)..])) return (all[..cut].Trim(), all[(cut + 1)..].Trim());
        foreach (Match m in Quoted.Matches(all))
            if (Says(m.Value) && Says(all.Remove(m.Index, m.Length)))
                return (all.Remove(m.Index, m.Length).Trim(' ', '，', ','), m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Trim());
        return null;
    }

    public static bool BringsText(string? message) => Parts(message) is not null;

    /// <summary>
    /// R2, where the model cannot be asked (the built-in 1.5B gets none of these questions right): the request says in as many words that it wants a text
    /// in another form ("翻译成英文", "润色", "fix the grammar", "more formal"). What it does not name goes on as before.
    /// </summary>
    public static bool NamesRewrite(string? request) => Rewriting.IsMatch(request ?? string.Empty);

    private static readonly Regex Rewriting = new(
        @"翻译|[译翻](?:成|为|一下)|润色|改写|重写|缩写|缩短|精简|扩写|[改写]短|语病|病句|错别字|(?:检查|修改|改)(?:一下)?(?:我的?)?(?:这|下面|以下)[一几两]?(?:句|段|篇|封)|语法|通顺|口语|书面语|换个说法|换种说法|(?:正式|客气|礼貌|委婉|自然|简洁)(?:一)?(?:点|些)"
        + @"|[改写说]成(?:英文|英语|中文|汉语|马来文|马来语)|用(?:英文|英语|中文|马来文|马来语)(?:怎么)?(?:说|写|讲)"
        + @"|\b(?:translat\w*|rephrase|reword|rewrite|paraphrase|polish|proofread|shorten|grammar|typos?|spelling|politer|shorter|simpler|terjemah\w*)\b"
        + @"|\b(?:check|correct|fix|improve)\s+(?:my|this|the|these)\s+(?:sentences?|paragraphs?|e-?mail|message|text|wording)\b"
        + @"|\b(?:in|into|to)\s+(?:english|chinese|mandarin|malay)\b|\bmore\s+(?:formal|polite|casual|natural|concise)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The line begins as a letter or a notice begins ("老师好，…", "Dear Dr Tan, …"): the 3B and the 7B took it for a word to the assistant.</summary>
    public static bool Greets(string line) => Greeting.IsMatch(line);

    /// <summary>The sentence opens by greeting a group ("大家好，周五的讨论改到周六", "Hi everyone, the lab is moved"): it is a notice, not said to the assistant. The
    /// 3B called it work for the assistant on both questions and a guide page opened (12-17).</summary>
    public static bool ToAGroup(string message) => Group.IsMatch(message);

    private static readonly Regex Group = new(
        @"^\s*(?:(?:各位|大家好|同学们|老师们|组员们|亲爱的(?:同学|老师|朋友|组员)|(?:尊敬的)?(?:同学|老师|家长)们)"
        + @"|(?:dear|hi|hello|hey|good\s+(?:morning|afternoon|evening)|salam(?:\s+sejahtera)?|assalamualaikum)\s+(?:all|everyone|everybody|teams?|class|students?|guys|friends|folks|semua|sekalian)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Nothing on the line but the greeting ("Hi team,", "Assalamualaikum semua", "各位同学：").</summary>
    public static bool OnlyGreets(string line) => JustGreeting.IsMatch(line);

    private static readonly Regex JustGreeting = new(
        @"^\s*(?:(?:dear|hi|hello|hey|good\s+(?:morning|afternoon|evening)|salam(?:\s+sejahtera)?|assalamualaikum)"
        + @"(?:\s+(?:all|everyone|everybody|teams?|class|students?|guys|friends|folks|there|sir|madam|semua|sekalian|pelajar|rakan\S*|(?:dr|mr|mrs|ms|miss|prof\w*)\.?(?:\s+[A-Z]\w*){0,2}))*"
        + @"|(?:各位|亲爱的|尊敬的)?(?:同学们?|组员们?|老师们?|朋友们|家长们?|大家|\w{1,3}(?:老师|教授|主任))(?:好|您好|你好)?)\s*[,，:：。.!！]*\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The request asks something of the text ("要带什么？", "what do I need to bring", "这个是哪天考"), and names no other form for it: it is answered, not
    /// rewritten. The 3B called five such questions a rewriting (12-17).
    /// </summary>
    public static bool AsksAbout(string request) => Asking.IsMatch(request) && !NamesRewrite(request);

    private static readonly Regex Asking = new(
        @"什么(?!好\s*(?:呢|啊|吗|[?？。.!！]|$))|哪|几点|几号|几个|多少|(?<![没不])多(?:久|长|远|贵)|谁|为什么|\b(?:what|when|where|who|which|why|how\s+(?:many|much|long|far)|apa|bila|mana|berapa|kenapa)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 59, R12: a question ("能帮我加进日历吗") that asks for something to be put down. What has to be paid or handed in is asked about, not put down
    /// ("要交钱吗" staged the talk again, 3B and 7B, 12-17).
    /// </summary>
    public static bool PutsItDown(string question) => CogniCustosRuntime.IsChangeRequest(NoPlanWords.Replace(question, " ")) || KeepsInMind(question);

    /// <summary>
    /// Design 59, R12: a question that may be about the wording of the text ("能不能短一点", "does it sound rude"); only then is the model asked whether the
    /// text is to be changed. Of "is lunch included" and "要自己带午饭吗" the 3B said yes and gave the notice back with the lunch changed (12-17).
    /// </summary>
    public static bool MayReword(string question) => NamesRewrite(question) || Wording.IsMatch(question) && !Obliged.IsMatch(question);

    private static readonly Regex Wording = new(
        @"改(?:得|成|短|写|一|动|掉)|换(?:成|个|种)|删|去掉|加上|写|译|(?<!多)[短长]|字数|简单|复杂|一点|一些|点儿|语气|口气|合适|得体|礼貌|错|对不对|通顺|通不通|[读看听]起来|标点|分段"
        + @"|\b(?:make|change|turn|write|wording|short\w*|long\w*|simpl\w*|formal\w*|polite\w*|rude|tone|sound\w*|read\w*|grammat\w*|correct\w*|mistakes?|wrong|better|improve\w*|fix|trim|cut)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Obliged = new(@"^\s*(?:我们?|还)?(?:要|需要|必须|得|用)(?!不).*(?:吗|么|嘛)|\b(?:have|need|has|needs)\s+to\b|\bmust\s+(?:i|we)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 59, R12: a short question a reader has about the notice above or below it: no word to those who read it, none that draws them in, no title
    /// of a talk. Of 24 such questions the 3B took "我的书怎么还", "自习室开不开", "哪天开馆" and "几点开始" for lines of the notice and put it down again (12-17).
    /// </summary>
    public static bool ReaderAsks(string line) => line.Trim().Length <= MaxQuestion && CogniCustosRuntime.AsksByForm(line) && !ToReaders.IsMatch(line) && !NamesRewrite(line);

    /// <summary>
    /// Design 59, R12: the question a notice opens or ends with to draw its readers in ("想提高口语吗？", "Looking for a part-time job?", "你会来吗？"). The 3B took it for
    /// the student's and gave the notice back reworded (12-17).
    /// </summary>
    public static bool DrawsIn(string line) => Draws.IsMatch(line);

    private static readonly Regex Draws = new(
        @"^\s*(?:你们?|您)?(?:还在|是否|是不是|有没有)?(?:想(?!问|知道|请教|确认|请|看看|要你)|准备好|会来|能来|有空|愿意|为)[^，,的]{0,16}(?:吗|么|嘛|呢)?\s*[?？]\s*$|^[^，,]{0,12}(?:感兴趣|有兴趣|心动)(?:了|的话)?(?:吗|么|嘛)?\s*[?？]?\s*$"
        + @"|^\s*(?:looking\s+for|interested\s+in|want\s+(?:to|a|an|some)|need\s+(?:a|an|some|help)|ready\s+(?:for|to)|tired\s+of|curious\s+about|are\s+you|do\s+you\s+(?:want|like|love|need)|have\s+you\s+ever)\b[^,]*\?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const int MaxQuestion = 60;

    private static readonly Regex ToReaders = new(
        @"你|您|大家|各位|同学|咱|谁(?:想|要|能|会|愿意|有空|可以)|想|愿意|兴趣|心动|准备好|还等|疑问|问题|是什么|什么是|如何|怎样|为什么|为何|何为"
        + @"|\b(?:you|your|anyone|everyone|who\s+(?:wants?|would|can|is|else)|interested|ready|want|looking|curious|questions?|how\s+to|why|what\s+(?:is|are)\s+(?:an?\s+)?[\w-]+(?:\s+[\w-]+)?\s*\??\s*$)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 59, R12: the question turns on which day it is ("还有几天", "is it still on Friday"): the days of the text are told with their weekday.</summary>
    public static bool AsksDay(string question) => OfDays.IsMatch(question);

    /// <summary>
    /// Design 59, R12 (12-19): the question is only whether it is today, tomorrow or the day after ("is it tomorrow", "是明天吗", "是不是今天"):
    /// how many days from today it asks about. Null for any other question.
    /// </summary>
    public static int? DayAsked(string question)
    {
        if (OnlyDay.Match(question ?? string.Empty) is not { Success: true } m) return null;
        return (m.Groups["zh"].Success ? m.Groups["zh"].Value : Regex.Replace(m.Groups["en"].Value.ToLowerInvariant(), @"\s+", " ")) switch
        {
            "今天" or "今晚" or "today" or "tonight" => 0,
            "明天" or "明晚" or "tomorrow" => 1,
            _ => 2,
        };
    }

    private static readonly Regex OnlyDay = new(
        @"^\s*(?:这个?|那个?|它)?\s*(?:是不是|是)\s*(?:在\s*)?(?<zh>今天|今晚|明天|明晚|后天)\s*(?:吗|么|嘛|吧|啊|呀)?\s*[?？]?\s*$"
        + @"|^\s*(?<zh>今天|今晚|明天|明晚|后天)\s*(?:吗|么|嘛)\s*[?？]?\s*$"
        + @"|^\s*(?:is|was|isn'?t)\s+(?:it|this|that)\s+(?:on\s+)?(?<en>today|tonight|tomorrow|the\s+day\s+after\s+tomorrow)\s*\??\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The answer to <see cref="DayAsked"/>, counted by the program: yes or no, the day with its weekday, and how far off it is.</summary>
    public static string DayAnswer(DateTime day, int asked, DateTime today, bool chinese)
    {
        var left = (day.Date - today.Date).Days;
        if (chinese)
        {
            var name = day.ToString("M月d日", CultureInfo.InvariantCulture) + " " + RelativeDates.ZhWeekdays[(int)day.DayOfWeek];
            var near = left switch { 0 => "今天", 1 => "明天", 2 => "后天", _ => string.Empty };
            return left == asked ? $"是，{name}就是{near}。" : left < 0 ? $"不是，{name}已经过了。" : near.Length > 0 ? $"不是，{name}是{near}。" : $"不是，{name}，还有 {left} 天。";
        }

        var on = day.ToString("dddd d MMMM", CultureInfo.InvariantCulture);
        var close = left switch { 0 => "today", 1 => "tomorrow", 2 => "the day after tomorrow", _ => string.Empty };
        return left == asked ? $"Yes. {on} is {close}." : left < 0 ? $"No. {on} has already passed." : close.Length > 0 ? $"No. {on} is {close}." : $"No. {on} is {left} days from now.";
    }

    private static readonly Regex OfDays = new(
        @"几天|多久|几号|哪天|哪一天|什么时候|今天|明天|后天|[这下本上]个?[周星礼月]|周[几一二三四五六日末天]|星期|礼拜|来得及|过了|\d{1,2}\s*[号日]"
        + @"|\b(?:when|days?|today|tomorrow|week\w*|month|left|still|late|passed|over|date|mon|tues?|wed|thu(?:rs)?|fri|sat|sun|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Greeting = new(
        @"^\s*(?:(?:dear|hi|hello|hey|good\s+(?:morning|afternoon|evening)|salam|assalamualaikum)\b|各位|大家好|同学们|亲爱的|尊敬的|您好|你好"
        + @"|\w{0,6}(?:老师|教授|同学|主任|医生|经理|先生|女士)们?(?:好|您好|你好)?\s*[,，:：、])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The last line of many a notice: it tells everyone what to do ("收到请回复", "Sila hadir tepat pada waktunya", "Don't be late"), not the assistant.</summary>
    public static bool ClosesNotice(string line) => !NamesRewrite(line) && Closing.IsMatch(line);

    /// <summary>Words that ask for something to be kept in mind: the opposite of a cancellation, whatever act was read.</summary>
    public static bool KeepsInMind(string? message) => InMind.IsMatch(message ?? string.Empty);

    private static readonly Regex InMind = new(
        @"记得|记住|别忘|不要忘|别让我忘|提醒我|备忘|\b(?:don'?t\s+(?:let\s+me\s+)?forget|remember\s+to|remind\s+me|jangan\s+lupa|ingatkan)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R11 (3B, 12-17): asked for an opening for the class meeting, the model wrote it into its own notes and answered "我已经在沙箱里写好了". The student
    /// cannot read those notes there, so what was written stands in the answer. Asked to note something down, the answer is enough.
    /// </summary>
    public static string WithWritten(string answer, string written, string request)
    {
        if (written.Length < 8 || Notes.IsMatch(LetterNote.Replace(request, " "))) return answer;
        static string Bare(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]", string.Empty);
        var (said, text) = (Bare(answer), Bare(written));
        if (said.Contains(text[..Math.Min(24, text.Length)], StringComparison.OrdinalIgnoreCase)) return answer;
        return answer.Trim().Length == 0 || InNotes.IsMatch(answer) || SaysWritten(answer, request) ? written : answer.TrimEnd() + "\n\n" + written;
    }

    /// <summary>"write a thank you note to my groupmate" (4B, 12-29): a letter, and nothing to be put down.</summary>
    private static readonly Regex LetterNote = new(@"\b(?:thank[\s-]*you|thanks|sorry|apology|farewell|goodbye|welcome|get[\s-]well|leave|sick)\s+notes?\b|\bnotes?\s+(?:to|for)\s+(?:my|our|the|a|an|his|her|their|prof\w*|dr|mr|ms|mrs)\b(?!\s*(?:self|notes|sandbox))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Notes = new(@"笔记|沙箱|记[下录住到]|存[下到进]|保存|\b(?:note|notes|save|jot|sandbox|nota|simpan)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex InNotes = new(@"沙箱|笔记|\b(?:sandbox|notes?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A text on one line for the log, cut to a length.</summary>
    internal static string OneLine(string? text, int most) =>
        Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim() is var t && t.Length > most ? t[..most] + "…" : t;

    /// <summary>
    /// R1, fourth version: the words ask the assistant for something now: for the student ("帮我列个清单", "give me …"), by a question at the end or
    /// behind the comma ("讲稿怎么开头比较好"), or for a text to be written ("写个消息", "draft a short message"). Not words that put something down.
    /// A second opinion beside what the model says, never a reason alone where the model can be asked.
    /// </summary>
    public static bool AsksForIt(string? message)
    {
        var said = message ?? string.Empty;
        return WantsText(said) || (ForTheStudent.IsMatch(said) || QuestionAtEdge.IsMatch(said)) && !PutsDown.IsMatch(said) && !CogniCustosRuntime.SwitchAsked.IsMatch(said) && !OutsideAsk.ArrangesMeeting(said);
    }

    private static readonly Regex ForTheStudent = new(
        @"(?:帮|替)(?:我们?|咱们?|忙)|给我|麻烦|请你|教我|考考我|\b(?:help|give|make|test|quiz|ask|show|tell|write|draft|get|find|send|teach)\s+(?:me|us)\b"
        + @"|\b(?:for|to)\s+(?:me|us)\b(?!\s+to\b)|\btolong\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex QuestionAtEdge = new(
        // 「先复习哪一门好」 asks, 「周一之前把住宿表填好」 does not
        @"(?:[?？]|吗|呢|啥|什么|(?:(?<=(?:怎么|怎样|如何|什么|哪|几|啥)[^，,。]{0,14})|(?<![填写做弄订买约备理排拾修画印习改练定搞放记存加洗贴选报取签算抄背录拍配缴付接学办]))好)\s*[。.!！]?$|[，,][^，,]*(?:怎么|怎样|什么|哪|啥|多少)[^，,]*$"
        + @"|(?:^|[,，]\s*)(?:what|how|which|when|where|why|who|should\s+i|can\s+you|could\s+you|any|apa|bagaimana|macam\s+mana|bila|siapa|kenapa)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WritesOne = new(
        @"(?:写|拟|编|起草)\s*(?:个|一?封|一?条|一?段|一?句|一?份|一?篇|几句|两句|三句)"
        + @"|\b(?:write|draft|compose|word|phrase)\s+(?:me\s+|us\s+)?(?:an?|the|some|two|three|a\s+few)\s+(?:\w+[- ]){0,3}?"
        + @"(?:message|msg|dm|e?-?mail|letter|note|notice|announcement|post|text|reply|speech|toast|wish|poem|lines?|invitation|reminder|captions?|summary|apology|excuse|introduction|opening)\b"
        + @"|\b(?:write|drop|text|shoot)\s+(?:him|her|them|(?:(?:my|the|our)\s+)?(?:(?:dr|prof(?:essor)?|mr|ms|mrs)\.?\s+)?[a-z]+)\s+(?:an?\s+)(?:(?:quick|short|polite|little|nice|friendly)\s+)?(?:line|note|message|msg|text|e?-?mail|word)\b(?=\s*(?:$|[,.:;?!]|asking|saying|that|about|to\b|and\b|please\b|pls\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Real window, 12-23: a text for somebody else and, in the same sentence, what it is to say ("帮我写一条通知，说周五的讨论改到周六", "send a message to my group
    /// saying the quiz is moved to Monday"): the request and what is to be said. The day and the change in it are the text's, whatever stands in the
    /// calendar or waits. Null when somebody else's notice is told of ("老师通知周五的讨论改到周六") or the calendar is named.
    /// </summary>
    public static (string Request, string Text)? TextFor(string? sentence)
    {
        var said = sentence ?? string.Empty;
        if (OfPlans.IsMatch(said)) return null;
        // 「帮我告诉小林：小组会改到周四」: the colon ends the request, 小组 is no part of it (12-25)
        if (ColonFor.Match(said) is { Success: true } colon)
        {
            var (asked, words) = (colon.Groups["r"].Value.Trim(), colon.Groups["t"].Value.Trim());
            // "…，语气客气一点" behind the words is a wish for them, and nothing the others are to read
            return WishBehind.Match(words) is { Success: true } wish && wish.Index > 3 ? (asked + "，" + wish.Value.Trim('，', ',', '。', '.', ' '), words[..wish.Index].TrimEnd()) : (asked, words);
        }

        foreach (var form in (Regex[])[TextForZh, TextForEn, WordedForZh, WordedForEn])
            // what stands in front of the request may itself be something to put down ("加一条明天的组会，再帮我写个通知，说…"): two things, not one
            if (form.Match(said) is { Success: true } m && !OrdersFirst.IsMatch(m.Groups["t"].Value) && !(m.Groups["before"].Success && CogniCustosRuntime.IsChangeRequest(m.Groups["before"].Value)))
            {
                var (request, text) = (m.Groups["r"].Value.Trim(), m.Groups["t"].Value.Trim());
                // C59 (12-24): 「帮我编个短信，跟室友说我今晚不回去吃饭了」: who it goes to is part of what was asked, not of what is written
                if (SaysTo.Match(text) is { Success: true } to && text.Length - to.Length > 3) return (request + "，" + to.Groups["to"].Value.Trim(), text[to.Length..].Trim());
                // 「写封英文邮件，问 Dr Lim 下周二下午有没有空」: the one who is asked reads it, so it says 您 to them ("Do Dr. Lim have free time", built-in, 12-25)
                return AsksTo.Match(text) is { Success: true } asks
                    ? (request + "，给" + asks.Groups["to"].Value.Trim(), (OfThemselves.IsMatch(asks.Groups["t"].Value) ? "您" : string.Empty) + asks.Groups["t"].Value.Trim()) : (request, text);
            }

        return null;
    }

    internal static bool OrderFirst(string said) => OrdersFirst.IsMatch(said);

    /// <summary>
    /// 「帮我告诉大家：明天下午三点开会」, "let Sam know that I will be late": the student has worded it already, so it is handed over as said. The 3B had made 「明天晚上三点开会」 of it and the
    /// built-in model 「羽毛球改到周六，请告诉大家。」 (12-25). To a lecturer, or with a wish for the wording, the model writes as before.
    /// </summary>
    public static bool Worded(string? sentence) => sentence is { Length: <= 160 } said && ColonFor.Match(said) is { Success: true } m && !ToSenior.IsMatch(m.Groups["r"].Value) && !WishForWords.IsMatch(said);

    /// <summary>Who is told, and what: 「跟组里说分工：我写第一部分」, "msg to Mei: dinner at 6". Null when nobody is named before the colon.</summary>
    public static (string To, string Text)? Coloned(string? sentence)
    {
        if (sentence is not { Length: <= 160 } said || OfPlans.IsMatch(said) || ColonFor.Match(said) is not { Success: true } m) return null;
        var to = ColonVerbs.Replace(m.Groups["r"].Value.Trim(), string.Empty).Trim();
        to = ColonSays.Replace(to, string.Empty).Trim();
        return to.Length is > 0 and <= 24 && !Regex.IsMatch(to, @"^(?:我|你|自己|me|you|myself)$", RegexOptions.IgnoreCase) ? (to, m.Groups["t"].Value.Trim()) : null;
    }

    private static readonly Regex ColonVerbs = new(@"^(?:(?:please|can\s+you|could\s+you)\s+)?(?:reply|respond|write(?:\s+back)?|message|msg|text|e-?mail)\s+(?:(?:to|for)\s+)?|^(?:请|帮我|麻烦你?|替我)*(?:告诉|转告|知会|(?:发个?)?通知|回复?|[跟和])(?:一下|一声)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ColonSays = new(@"(?<=.)(?:说|讲)(?:一[下声]|明)?[^：:]{0,8}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WishBehind = new(@"[，,。.]\s*(?:语气|写得?|说得?|用词)?(?:要|更|再)?(?:客气|礼貌|正式|委婉|活泼)(?:一?[点些])?[。.！!]*$|[,.]\s*(?:(?:and\s+)?make\s+it\s+(?:more\s+)?(?:polite|formal|friendly)|politely|in\s+a\s+(?:polite|formal|friendly)\s+tone)[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ToSenior = new(@"老师|导师|教授|讲师|助教|院长|主任|老板|经理|\b(?:lecturer|professor|prof|dr|teacher|supervisor|tutor|dean|boss|manager)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        WishForWords = new(@"语气|客气|礼貌|正式|委婉|活泼|用?(?:英文|英语|中文|马来文|马来语)|翻译|润色|\b(?:polite(?:ly)?|formal(?:ly)?|translate|tone|make\s+it|in\s+(?:english|chinese|malay))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ColonFor = new(@"^\s*(?<r>(?:(?:please|can\s+you|could\s+you)\s+)?(?:reply|respond|write(?:\s+back)?|message|msg|text|e-?mail)\s+(?:(?:to|for)\s+)?(?!me\b|it\b|this\b|that\b|the\s+same\b|in\b)[\w'’ ]{2,24}?)\s*[:：](?!\d\d)\s*(?<t>[^\n]{3,})$|^\s*(?<r>(?:(?:请|帮我|麻烦你?|替我)*(?:告诉|转告|知会)|(?:帮我|麻烦你?|替我)+(?:发个?)?通知|通知(?=(?:一下|一声))|(?:帮我|麻烦你?|替我)*(?:回(?:复)?(?!到|去|来|家|答|国|程|乡|校|收|顾|放|访|头|宿|老家|学校|想|忆|归)(?![^：:\n]{1,14}[：:][\d一二三四五六七八九十零两半:：点号月日时分上中下午早晚傍凌晨今明后天周星期礼拜到至~\-\s]+$)|[跟和](?=[^，,。：:]{1,10}(?:说|讲)(?!好|定|了|过|妥|明|不))))(?:一下|一声)?[^，,。：:！!？?\n]{1,14})[：:](?!\d\d)\s*(?<t>[^\n]{3,})$"
            // 「告诉大家小组会改到周四了」, "let the others know: the group meeting is moved to Thursday": news for them, and no order (3B, 12-25)
            + @"|^\s*(?<r>(?:请|帮我|麻烦你?|替我)*(?:告诉|通知|转告|知会)(?:一下|一声)?(?:大家|各位|组员们?|同学们?|队友们?|全组|所有人|他们|她们)(?:一下|一声)?)[，,\s]*(?<t>(?:[^\n：:？?]|(?<=\d)[：:](?=\d)){2,40}了)[。.！!\s]*$"
            // "can you tell my group i cant come on Tuesday", "tell them im sick": the words for them stand in it already (3B gave the question back, 12-26)
            + @"|^\s*(?:(?:ok(?:ay)?|and|so|then|now|also|just|hey|great|cool)[,\s]+)*(?<r>(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:let|tell|inform|notify)\s+(?:them|him|her|everyone|everybody|(?:my|the|our)\s+(?:group(?:\s?mates?)?|team(?:\s?mates?)?|friends?|class(?:\s?mates?)?|room\s?mates?|house\s?mates?|others|rest|members|mum|mom|dad|parents|family|sister|brother|partner))(?:\s+know)?)\s+(?<t>(?:(?:i|we|it|there|he|she|they|i['’]?m|i['’]?ll|i['’]?ve|we['’]re|we['’]ll|it['’]?s|he['’]?s|she['’]s)\s+[^\n:]{3,}|(?:the|my|our)\s+[^\n:]{2,40}?\s(?:is|are|was|were|has|have|will|won['’]?t|can['’]?t|starts?|begins?|ends?|moved|changed)\b[^\n:]*))$"
            + @"|^\s*(?<r>(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:let|tell|inform|notify)\s+(?!me\b|us\b|you\b|all\b|students\b)[\w'’ ]{2,30}?(?:\s+know)?)\s*(?::\s*|\s+that\s+)(?<t>(?:[^\n:]|(?<=\d):(?=\d)){8,})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        // 「把小组会改到周四，帮我通知一下组员」: an order of its own, not what the others are to be told
        OrdersFirst = new(@"^\s*(?:请|帮我|麻烦你?)*(?:把|将)[^，,。]{1,24}?(?:改|挪|推|移|换|调|延|提前|取消|删)|^\s*(?:(?:please|can\s+you|could\s+you)\s+)*(?:move|push|shift|reschedule|postpone|cancel|delete)\s+(?:the|my|our)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AsksTo = new(@"^(?:问|请教)(?:一下|问)?\s*(?<to>(?:dr|mr|ms|mrs|prof|professor)\.?\s+[a-z]+|[^，,。\s]{0,6}?(?:老师|导师|教授|讲师|助教))\s*[，,]?\s*(?<t>.{3,})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OfThemselves = new(@"^(?:(?:今|明|后|下|这|本|周|星期|礼拜|早上|上午|中午|下午|晚上|\d)[^，,。]{0,12}?)?(?:有没有(?:空|时间)|有空|有时间|方不方便|方便|在不在|是不是在|会不会(?:来|在)|来不来|去不去|愿不愿意)", RegexOptions.CultureInvariant);

    private static readonly Regex SaysTo = new(@"^(?<to>(?:跟|和|对|向|给)[^，,。：:！!？?\s]{1,8}?(?:说一下|说一声|说|讲))\s*[，,：:]?\s*(?!过|了|好|的)", RegexOptions.CultureInvariant);

    /// <summary>
    /// What a small model made of a text message leaves out what it was to say, or asks what nobody asked: 「今晚我不回去了，有空吗？」 for 「我今晚不回去吃饭了」 (3B, 12-24). The
    /// student's own sentence is right as it is, so it takes its place.
    /// </summary>
    public static bool LosesTheSaid((string Request, string Text) parts, string made)
    {
        if (!ShortMessage.IsMatch(parts.Request) || IsLetter(parts.Request) || parts.Text.Length is < 5 or > 90) return false;
        if (made.IndexOfAny(['?', '？']) >= 0 && !AsksSomething.IsMatch(parts.Request + " " + parts.Text)) return true;
        // 「我今晚不回去吃饭了，请帮我关窗户。」 (built-in 1.5B, 12-24): the student only told of themself
        if (OfOneself.IsMatch(parts.Text) && AsksAFavour.IsMatch(made) && !AsksAFavour.IsMatch(parts.Text)) return true;
        // 「好的，已经发短信告诉大家你周一不来。」 (built-in, walk of 029887b1, 12-25): it was asked to write the message, and tells of having sent it
        if (SaysSentOut.IsMatch(made) && !SaysSentOut.IsMatch(parts.Text)) return true;
        if (OfOneself.IsMatch(parts.Text) && Regex.IsMatch(made, "你|您") && !Regex.IsMatch(made, "我|咱|本人|自己")) return true;
        var said = Said(parts.Text);
        if (said.Count < 3 || parts.Text.Any(SearchTerms.IsCjk) != made.Any(SearchTerms.IsCjk)) return false;
        var kept = made.ToLowerInvariant();
        return said.Count(w => kept.Contains(w, StringComparison.Ordinal)) < 0.8 * said.Count;   // 「我今晚可能不回去了，一起吃饭吧。」 has four of the six

        // two characters of Chinese at a time, without the small words between them; of an English word its first five letters
        static IReadOnlyList<string> Said(string text)
        {
            var bare = Regex.Replace(text, @"[\s\p{P}\p{S}我你他她它们的了吧啊呢]", " ");
            var pairs = bare.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(r => r.All(SearchTerms.IsCjk)).SelectMany(r => Enumerable.Range(0, Math.Max(0, r.Length - 1)).Select(i => r.Substring(i, 2)));
            var words = Regex.Matches(text.ToLowerInvariant(), "[a-z]{4,}").Select(m => m.Value).Where(w => !SmallWords.Contains(w)).Select(w => w[..Math.Min(5, w.Length)]);
            return pairs.Concat(words).Distinct(StringComparer.Ordinal).ToList();
        }
    }

    /// <summary>The text tells of having been sent, and nobody has sent it.</summary>
    public static bool ClaimsSent(string made) => SaysSentOut.IsMatch(made);

    private static readonly Regex SaysSentOut = new(@"(?:已经?|已为你|帮你|替你)\s*(?:帮你|替你|给)?[^，。！!？?\n]{0,8}?(?:发(?!烧|现|生|布会|言)|通知|告诉|转告|转达)|(?:发送|通知)(?:成功|完成|完毕)|\b(?:i(?:'ve|’ve|\s+have)?\s+(?:already\s+)?(?:sent|told|informed|notified|texted|messaged|emailed)|(?:message|text|e-?mail)\s+(?:has\s+been\s+|was\s+)?sent)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OfOneself = new(@"^\s*(?:(?:今天|今晚|明天|明晚|后天|这周|下周)\s*)?(?:我|咱)|^\s*(?:I|we|my|our)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AsksAFavour = new(@"请(?!假|教|示|客|见谅|谅解|原谅|放心|知悉|理解)(?:你|您|大家)?[^，。！!？?\s]|麻烦(?:你|您|大家)|拜托(?:你|您|大家)|帮(?:我|忙)|\bplease\s+(?!note\b|forgive\b|excuse\b|don['’]?t\s+worry\b)\w|\b(?:could|can|would)\s+you\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> SmallWords = new(StringComparer.Ordinal) { "that", "this", "with", "from", "will", "have", "them", "they", "there", "then", "than", "about", "because", "would", "could", "just", "going", "their", "your" };

    private static readonly Regex AsksSomething = new(@"问|吗|呢|能不能|可不可以|是不是|有没有|什么|哪|谁|怎么|多少|几点|[?？]|\b(?:ask\w*|if|whether|when|what|where|who|how|which|can|could|would|will\s+you|do\s+you|are\s+you)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// W24 (12-24): a day in a text for people is written the way people write it. "具体时间是2026-12-26 15:00" (7B) becomes "具体时间是12月26日（周六）下午3点", "on
    /// 2026-12-26 15:00" "on Saturday 26 December at 3 pm". What the student's own words have in that form stays.
    /// </summary>
    public static string SaidDates(string text, string source, DateTime today)
    {
        if (!FiledDate.IsMatch(text)) return text;
        var chinese = InChinese(text);
        return FiledDate.Replace(text, m =>
        {
            if (source.Contains(m.Groups["d"].Value, StringComparison.Ordinal)
                || !DateTime.TryParseExact(m.Groups["d"].Value.Replace('/', '-'), "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return m.Value;
            var before = text[Math.Max(0, m.Index - 12)..m.Index];
            var named = Regex.IsMatch(before, chinese ? @"(?:周|星期|礼拜)[一二三四五六日天]\s*[（(,，]?\s*$" : @"(?:sun|mon|tues|wednes|thurs|fri|satur)day\s*[(,]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            var date = AnswerDates.Date(day, today, chinese ? "zh" : "en");
            if (!chinese) date = date.Replace(day.ToString("MMM", CultureInfo.InvariantCulture), day.ToString("MMMM", CultureInfo.InvariantCulture));
            if (!named) date = chinese ? $"{date}（{RelativeDates.ZhWeekdays[(int)day.DayOfWeek]}）" : $"{day.DayOfWeek} {date}";
            if (!m.Groups["h"].Success) return date;
            var from = Hour(m.Groups["h"].Value);
            return date + (chinese ? string.Empty : m.Groups["to"].Success ? ", " : " at ") + from + (m.Groups["to"].Success ? (chinese ? "到" : " to ") + Hour(m.Groups["to"].Value) : string.Empty);
        });

        string Hour(string clock)
        {
            var at = TimeOnly.ParseExact(clock, "H:mm", CultureInfo.InvariantCulture);
            var hour = at.Hour % 12 == 0 ? 12 : at.Hour % 12;
            if (!chinese) return at.Minute == 0 ? $"{hour} {(at.Hour < 12 ? "am" : "pm")}" : $"{hour}:{at.Minute:00} {(at.Hour < 12 ? "am" : "pm")}";
            var half = at.Hour switch { < 6 => "凌晨", < 9 => "早上", < 12 => "上午", 12 => "中午", < 18 => "下午", _ => "晚上" };
            if (at.Hour == 0) hour = 0;
            return half + hour + "点" + (at.Minute == 0 ? "" : at.Minute == 30 ? "半" : $"{at.Minute:00}分");
        }
    }

    private static readonly Regex FiledDate = new(
        @"(?<![\d/-])(?<d>20\d{2}(?:-\d{1,2}-\d{1,2}|/\d{1,2}/\d{1,2}))(?!\d|[-/]\w)(?:(?:\s*T|\s+at\s+|\s*,\s*|\s*)(?<h>(?:[01]?\d|2[0-3]):[0-5]\d)(?!\d)(?::[0-5]\d)?(?:\s*(?:-|–|—|~|至|到|to)\s*(?<to>(?:[01]?\d|2[0-3]):[0-5]\d)(?!\d)(?::[0-5]\d)?)?)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text is to be sent, which the program cannot do: it says so under the text.</summary>
    public static bool Sends(string request) => SendWord.IsMatch(request);

    private static readonly Regex SendWord = new(@"发(?!言|表)|\b(?:send|post|e-?mail\s+(?:him|her|them|my|the|our|dr|prof|mr|ms|mrs)|(?:you|me|please)\s+(?:e-?mail|text|message))\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OfPlans = new(@"日历|日程|待确认|待办|提醒我|\bcalendar\b|\bremind\s+me\b|\bto-?do\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string AskWord = "(?:请|麻烦你?|用(?:[英中]|马来)[文语](?:来)?|你|能不能|能否|可不可以|可以|帮忙|[帮替]我们?|再|顺便|给我们?(?=写|拟|编|起草))", Letter = "(?:通知|公告|消息|短信|信息|微信|邮件|邮箱?|信|留言|话)",
        ToSomeone = "(?:(?:给|向|跟|对)(?!我(?!们))[^，,。：:；;]{1,10}?)?";

    private static readonly Regex TextForZh = new(
        @"^\s*(?<r>(?:(?:" + AskWord + @"\s*)*" + ToSomeone + @"(?:写|拟|编|起草|发)\s*(?:个|[一两二三四几]?[封条段句份篇则])[^，,。：:；;]{0,10}?|(?:" + AskWord + @"\s*)+" + ToSomeone + "(?:写|拟|起草|发)" + ")" + Letter
        + @"(?:(?:给|跟|向|对)[^，,。：:；;]{1,8}?)?)\s*(?:[，,]?\s*(?:就|内容是?|里面)?\s*(?:说明(?![天早晚年日])|说(?:一下)?|告诉(?:大家|他们?|她们?|同学们?|老师)?)|[：:])\s*[，,：:]?\s*(?<t>.{4,})$",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24 (E30): the same request in the words for wording it: 「帮我组织一封给老师的邮件，说我这部分要晚一天」, 「给老师的邮件怎么措辞，我这部分要晚一天」,
    /// 「怎么跟老师发邮件说我这部分要晚一天」. The verb alone is not enough (整理 is asked of a notice that is already there), so it stands with the
    /// one the text is for, or with its measure word.
    /// </summary>
    private static readonly Regex WordedForZh = new(
        @"^\s*(?:请问\s*)?(?<r>(?<before>[^，,。！!？?：:；;]{2,30}[，,。]\s*(?=请|麻烦|能不能|能否|可不可以|可以|[帮替]))?(?:(?:" + AskWord + @"\s*)*" + ToSomeone + @"(?:写|拟|编|起草|发)\s*(?:个|[一两二三四几]?[封条段句份篇则])[^，,。：:；;]{0,10}?" + Letter + @"(?:(?:给|跟|向|对)[^，,。：:；;]{1,8}?)?"
        + @"|(?:" + AskWord + @"\s*)+(?:(?:组织|措辞|斟酌|构思)\s*(?:一?[封条段句份篇则个]|一下)?|(?:想|弄|准备|编|来)\s*一?[封条段句份篇则个])[^，,。：:；;]{0,12}?" + Letter + @"(?:(?:给|跟|向|对)[^，,。：:；;]{1,8}?)?"
        + @"|(?:" + AskWord + @"\s*)*(?:把\s*)?(?:给|跟|向|对)(?!我(?!们的老师))[^，,。：:；;]{1,10}?的" + Letter + @"(?:\s*" + AskWord + @")*\s*(?:(?:应该|该|要)?(?:怎么|怎样|如何)\s*)?(?:措辞|组织|构思|斟酌|写|开口|说|拟)[^，,。：:；;]{0,8}?"
        + @"|(?:" + AskWord + @"\s*)*(?:想想\s*)?(?:我\s*)?(?:应该|该|要)?(?:怎么|怎样|如何)\s*(?:给|跟|向|对)(?!我)[^，,。：:；;]{1,10}?(?:写|发)\s*(?:个|一?[封条段])?" + Letter + "))"
        + @"\s*(?:[，,]?\s*(?:就|内容是?|里面|意思是)?\s*(?:说明(?![天早晚年日])|说(?:一下)?(?!得|法)|告诉(?:大家|他们?|她们?|同学们?|老师)?)|[，,：:])\s*[，,：:]?\s*(?<t>(?!帮我|给我|替我|能|可以|有没有|谢谢|怎么|要|我不会|我不知道|我没写过).{4,})$",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex TextForEn = new(
        @"^\s*(?<r>(?:(?:can|could|would)\s+you\s+|please\s+|help\s+me\s+(?:to\s+)?)*(?:(?:write|draft|compose)\s+(?:(?:me|us)\s+)?|(?:send|post)\s+)(?:an?|the|some)\s+(?:[\w-]+\s+){0,3}?(?:message|notice|note|announcement|(?:e-?)?mail|text|post|letter)\b[^,.:;]{0,40}?)"
        + @"\s*[,:]?\s*(?:saying|that\s+says|to\s+say|telling\s+(?:him|her|them|everyone|people)|(?<=:))\s*(?:that\s+)?(?<t>.{4,})$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-24 (E30): "Help me word an email to Dr Quill saying my part will be a day late" was read as a question about the mail received. The words for
    /// wording a text ("word", "phrase", "put together", "help with the wording of"), asking how to word it, and "email" as what is to be done.
    /// "Tell" as the link to what it says needs the one it is told to; a sentence of somebody else's mail opens with none of these.
    /// </summary>
    private static readonly Regex WordedForEn = new(
        @"^\s*(?<r>(?:(?:hi|hey|ok(?:ay)?|so)[,\s]+)*(?:(?<before>[^.!?:;]{3,80}[,.;:]\s*)(?=(?:can|could|would|will)\s+you\b|please\b|help\s+(?:me|us)\b))?(?:" + PoliteAsk + @")*(?:how\s+(?:do|should|can|could|would|might)\s+i\s+(?:best\s+|politely\s+|nicely\s+)?)?(?:write|draft|compose|word|phrase|put\s+together|type\s+up|prepare)\s+(?:(?:me|us)\s+)?(?:an?|the|some|my)\s+(?:[\w-]+\s+){0,3}?" + LetterEn + @"\b[^,.:;?]{0,40}?"
        + @"|(?:" + PoliteAsk + @")*(?:i(?:\s+(?:need|want|could\s+use)|(?:\s+would|'d|’d)\s+like)\s+(?:some\s+|a\s+)?(?:help|hand)\s+(?:with\s+)?|help\s+(?:me\s+)?(?:with\s+)?)(?:the\s+wording\s+(?:of|for)|(?:word|phras|writ|draft|compos)ing|putting\s+together)\s+(?:an?|the|some|my)\s+(?:[\w-]+\s+){0,3}?" + LetterEn + @"\b[^,.:;?]{0,40}?"
        + @"|(?:" + PoliteAsk + @")+(?:(?:e-?)?mail|text|message)\s+(?!me\b|us\b|from\b|about\b|that\b|this\b|to\b)[^,.:;?]{1,40}?)"
        + @"\s*[,:?]?\s*(?:saying|(?:that\s+|which\s+)?says|to\s+say|to\s+tell\s+(?:him|her|them|everyone|people)|telling\s+(?:him|her|them|everyone|people)|to\s+let\s+(?:him|her|them|everyone|people)\s+know|that(?=\s+(?:i|i'm|i'll|my|we|our|the)\b)|(?<=:))\s*(?:that\s+)?(?<t>.{4,})$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private const string PoliteAsk = @"(?:can|could|would|will)\s+you\s+|please\s+|help\s+(?:me|us)\s+(?:to\s+)?",
        LetterEn = @"(?:message|notice|note|announcement|(?:e-?)?mail|text|post|letter|reply|apology)";

    /// <summary>
    /// 12-24 (E30): the sentence is about a text of the student's own that goes to somebody else: it is to be worded, polished or sent ("help me word an email",
    /// "polish my email to my supervisor", 「给老师的邮件怎么措辞」, 「用邮件告诉老师」). Whatever else it says, it asks nothing about the mail received.
    /// </summary>
    public static bool OwnLetter(string? message) => !string.IsNullOrWhiteSpace(message) && OutgoingText.IsMatch(message);

    private static readonly Regex OutgoingText = new(
        @"\b(?:word|phrase|rephrase|reword|polish|proof-?read|shorten|put\s+together|type\s+up)\s+(?:me\s+|us\s+)?(?:an?|the|my|this|some)\s+(?:[\w-]+\s+){0,3}?" + LetterEn + @"\b"
        + @"|\b(?:(?:re)?wording|(?:re)?phrasing|polishing|proof-?reading|putting\s+together)\s+(?:of\s+|for\s+)?(?:an?|the|my|this|some)\s+(?:[\w-]+\s+){0,3}?" + LetterEn + @"\b"
        + @"|\b(?:an?|my)\s+(?:[\w-]+\s+){0,2}?(?:e-?mail|mail)\s+(?:to|for)\s+(?!(?:me|us|do|read|open|check|see|find|answer|reply)\b|my\s+(?:inbox|account)\b)"
        + @"|(?:^|\b(?:to|please|you|me|i|should|must|can|will|and|then)\s+)(?:e-?)?mail\s+(?:my|the|our|dr|prof|mr|ms|mrs|him|her|them|everyone)\b(?!\s+(?:says?|said|is|was|sent|about|from)\b)"
        + @"|\b(?:tell|inform|notify|ask|let|remind)\s+(?!me\b|us\b)\w+[^.?!]{0,60}?\b(?:by|via|in|through|over)\s+(?:an?\s+)?e-?mail\b"
        + @"|(?:给|跟|向)(?!我|咱|学生|同学|大家|全体|全班|全校|班上)[^，,。？?！!]{1,10}的(?:邮件|电邮|信)(?![息用心])"
        + @"|(?:用|通过|以|发)\s*(?:邮件|电邮)\s*(?:告诉|通知|联系|问|跟|向)(?!我)"
        + @"|(?:邮件|电邮|信)[^，,。？?！!]{0,6}(?:措辞|润色)|(?:措辞|润色|组织)[^，,。？?！!]{0,12}(?:邮件|电邮|封信)"
        // 「英文邮件，跟老师说我的小测成绩好像算错了」: the short way to ask for one (12-25)
        + @"|^\s*(?:(?:请|帮我|给我|再|写|来|发|要)*(?:一?[封份个])?)[中英](?:文|语)的?(?:邮件|电邮|e-?mail|信(?![息用心]))\s*[，,：:]\s*(?:跟|给|告诉|对|向|问|说|写|内容)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-23, for the built-in 1.5B, which cannot be asked what a sentence is about: right after a text was made, these words and nothing else before
    /// the first comma ask to have it another way ("再短一点", "正式一点", "make it shorter"). "会议短一点" names a thing.
    /// </summary>
    public static string? RewordsByForm(string sentence) => Rewords.Match(sentence) is { Success: true } m ? m.Value.Trim() : null;

    private static readonly Regex Rewords = new(
        @"^\s*(?:(?:能不能|可以|请|帮我|再|更|要|得|写|改|弄|说|把|它|这段话?|这条|语气|稍微|尽量)\s*)*(?:简?短|长|简单|简洁|精简|详细|正式|客气|礼貌|委婉|口语|随意|亲切|温和|自然|通顺)(?:一?[点些]儿?|化一?点?)\s*[吧啊吗]?(?=\s*(?:$|[，,。.!！?？]))"
        + @"|^\s*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:(?:make|keep)\s+(?:it|this|that)\s+)?(?:(?:a\s+(?:bit|little)|much|even)\s+)?(?:shorter|longer|simpler|briefer|politer|friendlier|warmer|(?:more|less)\s+(?:formal|polite|casual|natural|concise))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The whole answer tells of having done it, or offers to: the text asked for is not there. "帮我写一条通知，说周五下午三点的讨论改到周六" - "好的，我已将周五下午三点的讨论改到周六。"
    /// (1.5B, 12-17), "请确认后，我将帮助您发布这条通知。" (7B).
    /// </summary>
    public static bool OnlySaysDone(string answer) => answer.Trim() is { Length: <= 90 } one && !one.Contains('\n') && SaysDone.IsMatch(one);

    /// <summary>
    /// The answer tells of a mail or a message that was written or sent, and holds none: "I have written the mail for you in the sandbox. Please review and confirm it
    /// before I send it." (7B, 12-24). Not when the student's own words tell of one ("a message saying I have sent the email").
    /// </summary>
    public static bool SaysWritten(string answer, string message) =>
        answer.Trim() is { Length: <= 170 } one && one.IndexOfAny(['\n', ':', '：', '“', '「']) < 0 && WrittenElsewhere.IsMatch(one) && !WrittenElsewhere.IsMatch(message);

    private static readonly Regex WrittenElsewhere = new(
        @"\bI(?:['’]ve|\s+have)\s+(?:(?:just|already|now)\s+)?(?:written|drafted|composed|prepared|created|saved|sent)\s+(?:the|an?|your|this|that)\s+(?:[\w-]+\s+){0,3}?(?:(?:e-?)?mail|letter|message|reply|(?:you|thank-you|apology|sorry|farewell|welcome|leave|sick)\s+note)\b"
        // "An email has been drafted and is ready for your review." (7B, 12-24)
        + @"|\b(?:the|an?|your|this)\s+(?:[\w-]+\s+){0,3}?(?:(?:e-?)?mail|letter|message|reply|draft|(?:you|thank-you|apology|sorry|farewell|welcome|leave|sick)\s+note)\s+(?:has\s+been\s+(?:written|drafted|composed|prepared|created)|is\s+(?:now\s+)?ready\s+(?:for\s+(?:you|review)|to\s+(?:be\s+)?sen[dt]))\b"
        + @"|\byour\s+(?:[\w-]+\s+){0,2}?(?:(?:e-?)?mail|letter|message|reply)\s+has\s+been\s+sent\b"
        + @"|(?:邮件|短信|消息|(?<!相|可|自|迷|确|坚)信|回复|草稿)(?:已经?|都)(?:[为帮替给](?:你|您)(?:发送?给|发出|存)|(?:[为帮替给](?:你|您))?(?:写好|拟好|起草好?了?|写完|准备好))"
        + @"|我已经?(?:[为帮替给](?:你|您))?(?:把|将)?[^，。！!？?]{0,14}(?:邮件|短信|消息|信|回复)[^，。！!？?]{0,4}(?:写好|拟好|起草好|写完|放[在到进]|存[在到进]|发送?给|发出)"
        + @"|我已经?[为帮替给](?:你|您)(?:写好|写了|拟好|起草|写完)[^，。！!？?]{0,10}(?:邮件|短信|消息|信|回复)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The model would not write it: "I'm sorry, but I cannot complete this request as it is incomplete. Please provide the full text" (built-in 1.5B, 12-24, asked
    /// for a message to the lecturer). "I'm sorry, but I can't come on Friday" is the message itself.
    /// </summary>
    public static bool Declines(string answer) => Declined.IsMatch(answer);

    private static readonly Regex Declined = new(
        @"(?:无法|不能|没法|没办法)(?:完成|处理|满足|协助|帮助|执行|回答|提供)(?:你|您|这个?|该|此)*的?(?:请求|要求|任务|操作)|请(?:您|你)?(?:提供|给出|补充|告诉我)[^。！？\n]{0,24}(?:以便|我(?:才能|好|就?能|将|会|可以))|作为(?:一个)?(?:AI|人工智能|语言模型)"
        + @"|\b(?:can(?:not|['’]t)|unable\s+to|not\s+able\s+to)\s+(?:complete|fulfil+|process|assist|help|do)\s+(?:with\s+)?(?:this|that|your|the)\b(?:\s+request)?|\bplease\s+(?:provide|give|share|tell)\b[^.!?\n]{0,60}\b(?:so\s+(?:that\s+)?I\s+can|for\s+me\s+to|and\s+I(?:['’]ll|\s+will|\s+can))\b|\bas\s+an?\s+(?:AI|language\s+model)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The text tells of a move the wrong way round: of "周五下午三点的见面改到下周一上午十点" the 3B made "下周一上午10点的见面时间改为周五下午3点" (12-24). Seen from the weekday
    /// behind the word that moves it: the one it was on stands there, and not the new one. Where either text names no such day, nothing is said.
    /// </summary>
    public static bool TurnsAround(string source, string made)
    {
        if (Moved.Match(source) is not { Success: true } from || Moved.Match(made) is not { Success: true } to) return false;
        var (was, now, says) = (RelativeDates.WeekdaysIn(from.Groups["a"].Value), RelativeDates.WeekdaysIn(from.Groups["b"].Value), RelativeDates.WeekdaysIn(to.Groups["b"].Value));
        return was.Count == 1 && now.Count == 1 && was[0] != now[0] && says.Count > 0 && says[0] == was[0];
    }

    private static readonly Regex Moved = new(
        @"^(?<a>.*?)(?:(?:改|调整?|挪|移|推迟|延后|提前|换)(?:到|至|为|成|在))(?<b>[^。.!！\n]*)"
        + @"|^(?<a>.*?\b(?:moved|rescheduled|changed|postponed|shifted|brought\s+forward)\b(?:\s+from\s+[^.!\n]*?)?)\s+(?:to|until|for)\s+(?<b>[^.!\n]*)",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>
    /// 「帮我编个短信，跟室友说我今晚不回去吃饭了」 came back in English (built-in 1.5B, 12-24): both what is asked and what it is to say are in one language, no other is
    /// named, and the text is not in it. A reply to an English mail asked for in Chinese stays as the model made it.
    /// </summary>
    public static bool OtherLanguageThanAsked((string Request, string Text) parts, string made) =>
        !Translates.IsMatch(parts.Request) && !AnswerLanguage.Named(parts.Request) && !AnswerLanguage.Named(parts.Text) && made.Count(char.IsLetter) >= 8
        && TextWork.MostlyChinese(parts.Request) is var chinese && (parts.Text.Count(char.IsLetter) < 4 || TextWork.MostlyChinese(parts.Text) == chinese) && TextWork.MostlyChinese(made) != chinese;

    /// <summary>
    /// 「跟室友说今晚我不回去吃饭了，麻烦她帮我准备一下。」 for 「帮我编个短信，跟室友说我今晚不回去吃饭了」 (3B, 12-24): what the student said about the message stood in it. The lead that
    /// is in the request as well goes; a request of somebody else ("ask her to …") that the student did not make is no part of it (<see cref="AsksAThird"/>).
    /// </summary>
    public static string WithoutTelling(string message, string made)
    {
        if (TellsLead.Match(made) is not { Success: true } lead || made.Length - lead.Length < 4) return made;
        static string Tight(string s) => Regex.Replace(s, @"[\s，,：:]", string.Empty).ToLowerInvariant();
        return Tight(message).Contains(Tight(lead.Groups["to"].Value), StringComparison.Ordinal) ? char.ToUpperInvariant(made[lead.Length]) + made[(lead.Length + 1)..] : made;
    }

    private static readonly Regex TellsLead = new(@"^\s*[“""「]?(?:(?:麻烦|请)?(?<to>(?:跟|和|对|向|告诉|通知)[^，,。：:！!？?\s]{1,8}?(?:说|讲|说一下|说一声))\s*[，,：:]?\s*(?!过|了|好)|(?:please\s+)?(?<to>(?:tell|text|message)\s+(?:my\s+)?\w+)\s+(?:that\s+)?(?=(?:i|we|i['’]\w+|we['’]\w+|the|my|our)\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// 「帮我编个短信，跟室友说我今晚不回去吃饭了」 came back as a letter of ninety characters with 亲爱的室友, 「我打算留在学校」 and a place for the name (built-in 1.5B, 12-24). A text
    /// message says what it was asked to say; one that goes on for four times as long, or is signed like a letter, holds what the student did not say.
    /// </summary>
    public static bool TooMuchForAMessage((string Request, string Text) parts, string made)
    {
        if (!ShortMessage.IsMatch(parts.Request) || IsLetter(parts.Request) || Regex.IsMatch(parts.Request, @"长一点|长点|详细|多写|字左右|\b(?:long|longer|detailed|words)\b", RegexOptions.IgnoreCase)) return false;
        var said = Math.Max(12, (parts.Text.Length > 0 ? parts.Text : parts.Request).Count(char.IsLetterOrDigit));
        return made.Count(char.IsLetterOrDigit) > 4 * said + 20 || Regex.IsMatch(made, @"[\[【（(]\s*(?:你的|您的|我的)?(?:名字|姓名|your\s+name|name)\s*[\]】）)]", RegexOptions.IgnoreCase);
    }

    private static readonly Regex ShortMessage = new(@"短信|微信|消息|\b(?:sms|whatsapp|text(?:\s+message)?|message)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text asks for something of a third person the student did not speak of.</summary>
    public static bool AsksAThird(string message, string made) => ThirdAsked.IsMatch(made) && !ThirdAsked.IsMatch(message) && !Regex.IsMatch(message, @"[他她]|\b(?:he|she|him|her|they|them)\b", RegexOptions.IgnoreCase);

    private static readonly Regex ThirdAsked = new(@"(?:麻烦|拜托|请|让|叫)[他她](?:们)?|\b(?:ask|tell|have|let)\s+(?:him|her|them)\s+(?:to\s+)?(?!know\b)\w+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A sentence brought along to be checked came back in another language than its own (3B, 12-24: "我明天要交了作业" as "I need to submit my homework tomorrow.").</summary>
    public static bool OtherLanguage((string Request, string Text) parts, string made) =>
        !Translates.IsMatch(parts.Request) && !AnswerLanguage.Named(parts.Request) && parts.Text.Count(char.IsLetter) >= 4 && made.Count(char.IsLetter) >= 4
        && TextWork.MostlyChinese(parts.Text) != TextWork.MostlyChinese(made);

    /// <summary>A letter or an e-mail is asked for: it takes a greeting and a name under it, not the one sentence it is to say.</summary>
    public static bool IsLetter(string request) => LetterWord.IsMatch(request);

    private static readonly Regex LetterWord = new(@"邮件|邮箱|电邮|(?<![短微])信(?!息)|\b(?:(?:e-?)?mail|letter)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A sentence that opens with a word to the student and then tells what the assistant did ("好的，我已将…", "Sure, I have moved …").</summary>
    public static bool Reports(string piece) => Reported.IsMatch(piece);

    private static readonly Regex Reported = new(
        @"^\s*(?:好的?|行|没问题|可以|明白|收到|当然)[,，。！!\s]*我(?:已经?|这就|马上|来)\s*(?:将|把|帮|为|替|给)"
        + @"|^\s*(?:ok(?:ay)?|sure|certainly|of\s+course|done|got\s+it)\b[,.!\s]*I(?:['’]ve|\s+have|['’]ll|\s+will)\s+(?:moved?|changed?|reschedul\w*|updated?|cancel\w*|add(?:ed)?|scheduled?|set|draft\w*|write|written|prepared?|help)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SaysDone = new(Reported
        + @"|请确认后|我(?:将|会|可以)(?:帮助?|为|替)(?:你|您)(?!们)[^，。]{0,6}(?:写|拟|起草|发布|修改|调整|安排|处理|完成)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The whole sentence is a day and a test, a talk or a hand-in, with nothing asked for: "后天考线性代数", "周五交实验报告", "I have a quiz on Friday".</summary>
    public static bool PlanByForm(string sentence) => !AsksForIt(sentence) && PlansOwn.IsMatch(IntentFrame.WithoutDatesAndTimes(sentence));

    private static readonly Regex PlansOwn = new(
        @"^\s*(?:我们?|咱们?)?\s*(?:还?要|得|有(?:个|一[个场节次])?)?\s*(?:考(?![虑察验究勤核古])|期[中末]考|(?:小|随堂)?测[验试]|小测|答辩|面试|开(?:组|班|例)?会|交(?![流通往换友代给])|上课)[^，,。！!？?；;\n]{0,16}\s*[。.！!]?\s*$"
        // "我明天有线代考试": what kind of exam it is stands between
        + @"|^\s*(?:我们?|咱们?)?\s*(?:还)?有(?:个|一[个场节次])?\s*[^，,。！!？?；;\n的没有]{1,10}(?:考试|小测|测验|测试|随堂测|面试|答辩|讲座|会议|例会|组会|班会|彩排|比赛|球赛|演出|补课)\s*[。.！!]?\s*$"
        // 「下下周一开始实习」, "my internship starts the Monday after next"
        + @"|^\s*(?:我们?|咱们?)?\s*(?:就|要|正式|就要)?开始(?!了)[^，,。！!？?；;\n了吗呢]{2,10}\s*(?:了)?\s*[。.！!]?\s*$|^\s*(?:my|our)\s+(?:[\w-]+\s+){1,4}?(?:starts?|begins?)\s*(?:on\s*)?[.!]?\s*$"
        + @"|^\s*(?:I|we)(?:\s+have|['’]ve\s+got|\s+got)\s+(?:an?\s+|my\s+|our\s+)?(?:[\w-]+\s+){0,3}(?:exam|test|quiz|mid-?term|final|interview|presentation|meeting|viva)s?\b[^,.!?;\n]{0,24}[.!]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The words put something down ("加个小组会", "remind me to …"), whether or not a day is said.</summary>
    public static bool SaysPutDown(string sentence) => PutsDown.IsMatch(sentence);

    private static readonly Regex PutsDown = new(
        @"加|记|存|添|放进|排|安排|设|规划|计划|分配|提醒|定(?:个|一)|订|预约|取消|删|去掉|改到|挪|推迟|日历|日程|别忘|备忘"
        + @"|\b(?:add|put|save|remind|schedule|calendar|book|set|cancel|delete|remove|move|reschedule|note|memo|forget)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Closing = new(
        @"^\s*(?:收到|敬请|务必|名额有限|先到先得|另行通知|空腹|记得带|(?:不要|别|勿|请勿)迟到|欢迎|谢谢|感谢|此致|祝|顺祝|如有|如需|有(?:问题|疑问)|联系|请(?:大家|各位|同学|提前|准时|按时|携带|带好|带上|自备|勿|务必|尽快|于|在|相互|互相|注意|做好|回复|转发|查收|知悉|参加)"
        + @"|(?:see\s+you|don'?t|do\s+not|let\s+(?:me|us)\s+know|thanks?|good\s+luck|best|regards|everyone|all\s+are|rsvp|contact|bring|wear|dress|limited|late\s+(?:work|submissions?)|jangan|sila|harap|mohon|terima\s+kasih|jumpa|bawa|pakai|pastikan|hadir|datang)\b"
        + @"|please\s+(?:be|bring|arrive|come|note\s+that|reply|join|attend|submit|ensure|make\s+sure|rsvp|confirm|wear|do\s+not|don'?t|read)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The request and the text by those words alone: the request stands before the colon, outside the quotation marks, or on the first or the last line.</summary>
    public static (string Request, string Text)? PartsByWords(string? message)
    {
        if (Parts(message) is not { } parts) return null;
        if (NamesRewrite(parts.Request)) return parts;
        var lines = Lines(message);
        return lines.Count > 1 && lines[^1].Length <= 40 && NamesRewrite(lines[^1]) ? (lines[^1], string.Join("\n", lines.Take(lines.Count - 1))) : null;
    }

    /// <summary>
    /// R2, where the model cannot be asked: the sentence says something to be kept: a word that records ("加", "提醒我", "记得", "don't forget"), or a thing
    /// that happens on a day ("我有个讲座要去", "要交实验报告", "my exam moved") that the assistant is not asked to make something about ("帮我写一段小组会的开场白").
    /// </summary>
    public static bool SaysPlan(string sentence)
    {
        // an English noun after "a" or "my" is no verb ("recommend a book on algorithms" books nothing), putting numbers in order is no arranging
        // ("从小到大排一下"), and the slides or the textbook are no class
        var words = NoPlanWords.Replace(sentence, " ");
        if (CogniCustosRuntime.IsChangeRequest(words) || Kept.IsMatch(words)) return true;
        return CogniCustosRuntime.NamesEvent(words) && !Makes.IsMatch(words);
    }

    private static readonly Regex NoPlanWords = new(
        @"课[件本文堂题]|上课讲的|\b(?:from|in)\s+class\b|\bquiz\s+me\b|从[^，,。]{1,6}到[^，,。]{1,6}排|排(?:序|列)|\b(?:an?|the|this|that|my|your|our|some|any|each|no|good)\s+(?:book|plan|schedule|set|mark|move|change)s?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Kept = new(
        @"记得|记住|别忘|不要忘|备忘|预约|航班|生日|见面|典礼|仪式|聚会|聚餐|晚会|运动会|演唱会|体检|复诊|看病|看牙|培训|彩排|复习(?!一下|题|资料)|约(?=[^，,。]{0,8}(?:见|吃|谈|聊))|\b(?:remember\s+to|don'?t\s+(?:let\s+me\s+)?forget|memo|note\s+(?:down|something|that)|appointment|deadline|birthday|flight|office\s+hours?|ceremony|party|dinner|trip|rehearsal|training)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Makes = new(
        @"写|列|想|编|拟|翻译|译|润色|总结|概括|归纳|讲(?!座|堂|师|台|义)|解释|介绍|推荐|算|证明|比较|分析|举|回复|找|查|看看|看一下|[读念]|画|生成|取个|起个"
        + @"|\b(?:write|draft|make|list|translate|explain|summari[sz]e|suggest|recommend|show|tell|give|compare|check|fix|outline|reply|answer|find|solve|calculate)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The language of the request, not of the text: "翻译成英文：…" is Chinese, "into Chinese please: …" is not.</summary>
    public static bool AskedInChinese(string? message) => InChinese(Parts(message)?.Request ?? message);

    public static bool InChinese(string? words) => (words ?? string.Empty).Count(c => c is >= '\u4e00' and <= '\u9fff') >= 2;

    /// <summary>R11: what the model is told when it makes a thing for the student in one call.</summary>
    public static string DoSystem(bool chinese, string today) =>
        PromptCatalog.Segment(PromptKeys.WorkDo, chinese ? "instruction" : "instruction-en", new Dictionary<string, string> { ["today"] = today }).Replace("\r\n", "\n");

    /// <summary>The short English instructions for the second try of an English sentence that is no work to do ("the letters are tiny": under those of work to do
    /// the 3B promised "a message, questions, and advice", 12-17).</summary>
    public static string AgainSystem(string today)
    {
        var said = PromptCatalog.Segment(PromptKeys.WorkDo, "again-en", new Dictionary<string, string> { ["today"] = today }).Replace("\r\n", "\n");
        return PromptLanguage.AnswerMalay ? AnswerLanguage.InMalay(said) : said;
    }

    /// <summary>The request itself come back for an answer ("Could you word a reminder to my group about Friday's deadline? (Group Name)", 3B 12-17).</summary>
    public static bool OnlyRepeats(string answer, string request)
    {
        static string Bare(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]", string.Empty);
        var (said, asked) = (Bare(answer), Bare(request));
        return asked.Length >= 8 && said.StartsWith(asked, StringComparison.OrdinalIgnoreCase) && said.Length <= asked.Length * 14 / 10;
    }

    /// <summary>Asked to look something up in the student's own calendar, tasks or mail ("列一下这周的任务", "check my timetable"): that takes the reading tools.</summary>
    public static bool ReadsOwn(string sentence) => OwnData.IsMatch(sentence);

    /// <summary>An English sentence whose last clause is a question of its own ("…, what should I ask"); "…, how to write a CV" is the name of a talk.</summary>
    public static bool EndsInQuestion(string sentence) => LastAsks.IsMatch(sentence) || WhichZh.IsMatch(sentence) && ImageEvents.TimeOf(sentence) is null;

    /// <summary>「周五前先复习哪一门好」: the 3B put it down as a task (12-24). 「周五讨论选哪个题目」 is a plan.</summary>
    private static readonly Regex WhichZh = new(@"^(?!.*(?:讨论|商量|决定|投票|定一?下|确定|开会|讲座|记一?下|提醒)).*?(?:复习|预习|看|做|写|读|学|练|背|交|去|吃|选|买|开始|准备|弄|搞)(?:完)?哪一?(?:门|个|科|份|章|本|节|部|道|样|些|里|儿|家)[^，,。；;！!？?\n]{0,8}[？?。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex LastAsks = new(
        @"[,;.:]\s*(?:so\s+|and\s+|but\s+)?(?:how|what|why|which|where|who|when)(?:'s\b|(?:\s+(?!(?:to|i|we|you|they|he|she|it)\b)[\w'-]+){0,4}?\s+(?:should|do|does|did|can|could|would|will|is|are|shall)"
        + @"\s+(?:i|we|you|they|he|she|it|the|a|an|my|our|your|his|her|their|this|that|these|those|there)\b)[^,;.]*[?!.]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The words ask for a text to be written ("写个请假条", "draft a short message").</summary>
    public static bool WantsText(string sentence) => WritesOne.IsMatch(sentence) && !ToBeReminded.IsMatch(sentence);

    /// <summary>
    /// 「帮我给Orin写句生日祝福，别太肉麻」, 「给小陈写两句毕业寄语」 (12-25): a few words to somebody, asked for in the words of an order. The built-in took them for something to put down and asked which day
    /// it is. 「我还得写篇论文」 is the student's own work.
    /// </summary>
    public static bool WritesFewWords(string sentence) => FewWordsZh.IsMatch(sentence) && !Regex.IsMatch(sentence, "提醒|记得|别忘|任务|日程|日历|截止|之前|以前") || FewWordsEn.IsMatch(sentence) && !OwnWork.IsMatch(sentence);

    /// <summary>A mail, a wish, a few words for somebody: nothing in it is a claim that could stand in the materials. Titles, names, ideas and quotes may be about a subject.</summary>
    public static bool OnlyWords(string sentence) => WritesTo(sentence) || WritesFewWords(sentence) && !Regex.IsMatch(sentence, @"\b(?:titles?|names?|ideas?|quotes?|paragraphs?)\b|评语|推荐语", RegexOptions.IgnoreCase);

    // "write two birthday lines for Mia" (12-25): the built-in asked which day it is
    private static readonly Regex FewWordsEn = new(@"^\W*(?:(?:please|now|and|then|also|ok(?:ay)?|hey)[,\s]+)*(?:(?:can|could|would)\s+you\s+(?:please\s+)?|help\s+me\s+(?:to\s+)?)?(?:write|draft|compose|make\s+up|come\s+up\s+with|think\s+(?:of|up)|give\s+(?:me|us)|suggest)\s+(?:me\s+|us\s+)?"
            + @"(?:a\s+few|a\s+couple\s+of|another|an?|some|one|two|three|four|five|six|\d{1,2})\s+(?:[\w'’-]+\s+){0,4}?(?:lines?|sentences?|words|messages?|wish(?:es)?|greetings?|captions?|poems?|jokes?|riddles?|slogans?|mottos?|titles?|names?|ideas?|paragraphs?|verses?|rhymes?|quotes?|replies|tongue\s+twisters?|toasts?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        OwnWork = new(@"\b(?:remind\w*|by\s+(?:\w+day|tomorrow|tonight|noon|\d)|before\s+\w+day|due|deadline|calendar|tasks?|to-?do)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex FewWordsZh = new(
        @"^\s*(?:请|麻烦)?你?(?:(?:帮|替)(?:我们?|咱们?|忙)\s*)?(?:(?:给|替|为|跟|对)[^，。,.]{1,12}?)?(?:写|拟|编|想|起草)\s*(?:[一两三几]\s*)?(?:个|封|条|段|句|份|篇|张|首)[^，。,.]{0,14}?"
        + "(?:祝福|祝词|寄语|贺词|贺卡|留言|感谢|谢词|致谢|道歉|开场白|结束语|自我介绍|文案|朋友圈|口号|标语|评语|推荐语|短信|邮件|消息|微信|通知|公告|假条|的话|诗|对联)", RegexOptions.CultureInvariant);

    /// <summary>"remind me to write the speech on the 29th" asks for a reminder, not for a speech.</summary>
    private static readonly Regex ToBeReminded = new(@"\bremind\s+me\s+to\s+(?:write|draft|word|prepare)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// A mail or a message to somebody is asked for, and no lecture is named: what it says comes from the student, never from the materials. "Write an email to Prof Adler asking to
    /// see my exam script" shared the word exam with a course plan, and two models wrote its share of the mark and a day of their own into the mail (12-24).
    /// </summary>
    public static bool WritesTo(string sentence) => ToSomebody.IsMatch(sentence) && !OfAMaterial.IsMatch(sentence);

    private static readonly Regex ToSomebody = new(
        @"(?:写|拟|编|起草|发|回)\s*(?:个|一?封|一?条|一?段|一?句|一?份)?[^，。,.]{0,12}?(?:邮件|电邮|短信|微信|消息|(?<!相|可|自|迷|确|坚)信(?!息|号|任|心|用|仰|念|赖|誉|道|源|度|噪|封)|假条)"
        + @"|\b(?:write|draft|compose|word|phrase|send)\b[^,.;]{0,30}?\b(?:(?:e-?)?mail|message|letter|text\s+(?:message|to)|note\s+to|reply)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OfAMaterial = new(
        @"讲义|课件|资料|教材|课本|笔记|第\s*[一二三四五六七八九十百\d]+\s*[讲章页节]|\b(?:lecture\s*\d+|slides?|(?:lecture|my|the)\s+notes|chapter|page\s*\d+|materials?|handouts?|textbook|pdf)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Built-in 1.5B, 12-24: a summary ended in the same clause five times over, and another gave its five points twice. A clause said three times or more in a
    /// row stands once, a sentence that was said before word for word is left out, and so are points that stand above already, with the heading over them.
    /// </summary>
    public static string WithoutRepeats(string text)
    {
        var once = Regex.Replace(text, @"(?<p>[^\n]{4,80}?)(?:[，,、；;\s]*\k<p>){2,}", "${p}", RegexOptions.CultureInvariant);
        var said = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        once = Regex.Replace(once, @"[^。！？!?\n]{12,}?(?:[。！？]|[.!?](?=\s|$))[ \t]*", m => said.Add(Regex.Replace(m.Value, @"\s+", " ").Trim()) ? m.Value : string.Empty, RegexOptions.CultureInvariant).TrimEnd();
        static string Bare(string line) => Regex.Replace(line, @"^\s*(?:[-*•·]|\d{1,2}[.)、．])\s*|[\s*_#]", string.Empty);
        var (kept, seen, dropped) = (new List<string>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), 0);
        foreach (var line in once.Split('\n'))
            if (Bare(line) is { Length: >= 4 } bare && !Heading(line) && !seen.Add(bare)) dropped++;
            else kept.Add(line);
        if (dropped < 2) return once;
        while (kept.Count > 1 && (string.IsNullOrWhiteSpace(kept[^1]) || Heading(kept[^1]))) kept.RemoveAt(kept.Count - 1);
        return string.Join('\n', kept).TrimEnd();
        static bool Heading(string line) => Regex.IsMatch(line, @"[:：]\s*\**\s*$|^\s*#", RegexOptions.CultureInvariant);
    }

    /// <summary>The words ask for it for the student ("帮我想三个周末可以做的事", "give me …").</summary>
    public static bool ForStudent(string sentence) => ForTheStudent.IsMatch(sentence);

    private static readonly Regex OwnData = new(
        @"查一?[下查]|查找|搜|上网|网上|\bsearch\b|\blook\s+(?:it\s+)?up\b|\bfind\s+out\b|" +
        @"(?:看看|看一?下|查|列|显示|找|翻|数|告诉我|说说)[^，,。]{0,12}(?:日程|日历|课表|课程表|课(?!件|本|题|文|堂|程)|任务|待办|邮件|邮箱|通知|门户|作业|考试|安排|截止)"
        + @"|有(?:什么|啥|哪些|几个|几件|几节|没有)[^，,。]{0,4}(?:事(?!情可以|可以)|安排|课(?!件|本|题|文|堂|程)|会议?|任务|活动)|有没有空|有空吗"
        + @"|\bwhat(?:'s|\s+is)\s+(?:on|planned|due|coming\s+up)\b|\b(?:what|anything)\s+(?:do\s+)?I\s+have\b|\bam\s+I\s+(?:free|busy)\b|\bdo\s+I\s+have\b"
        + @"|\b(?:show|list|check|find|look\s+(?:up|at)|see|count)\b[^,.]{0,24}\b(?:calendar|schedule|timetable|classes|tasks?|to-?dos?|inbox|e?-?mails?|notices?|portal|assignments?|exams?|deadlines?)\b"
        + @"|\b(?:semak|tunjuk|senarai\w*)\b[^,.]{0,24}\b(?:jadual|tugas\w*|kalendar|e-?mel|peperiksaan)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string TextSystem(bool chinese) => Part(PromptKeys.WorkText, "instruction", chinese);

    /// <summary>A translation has a prompt of its own, with the language named and the text alone under it: with the examples of every kind of change above the
    /// text, the 3B left 9 of 36 letters and notices partly or wholly in the old language; like this none of 38 (12-17).</summary>
    public static string TranslateSystem(string language) =>
        PromptCatalog.Segment(PromptKeys.WorkText, "translate", new Dictionary<string, string> { ["language"] = language }).Replace("\r\n", "\n");

    /// <summary>Design 59, R12: a question about a text pasted with it.</summary>
    public static string AskSystem(bool chinese) => Part(PromptKeys.WorkText, "ask", chinese);

    public static string AskUser((string Request, string Text) parts, bool chinese, string days = "") =>
        PromptCatalog.Segment(PromptKeys.WorkText, chinese ? "asked" : "asked-en", new Dictionary<string, string>
        {
            ["request"] = parts.Request, ["text"] = days.Length == 0 ? parts.Text : parts.Text + "\n" + days, ["language"] = AnswerLanguage.IsEnglish(parts.Request) ? "English" : "the language of the question",
        }).Replace("\r\n", "\n");

    /// <summary>User test, 12-24: a summary, the main points or an explanation of a pasted text.</summary>
    public static string TellSystem(bool chinese) => Part(PromptKeys.WorkText, "tell", chinese);

    /// <summary><paramref name="language"/>: the one the request names, null when it is the language of the request.</summary>
    public static string TellUser((string Request, string Text) parts, bool chinese, string? language) =>
        PromptCatalog.Segment(PromptKeys.WorkText, chinese ? "told" : "told-en", new Dictionary<string, string>
        {
            ["request"] = parts.Request, ["text"] = parts.Text,
            ["language"] = language is not null ? chinese ? language : TextWork.InEnglish(language) : chinese ? "中文" : AnswerLanguage.IsEnglish(parts.Request) ? "English" : "the language of the request",
        }).Replace("\r\n", "\n");

    /// <summary>"（今天是12月17日周四；12月23日是周三，还有 6 天）": counted by the program, the small models get both wrong.</summary>
    public static string DaysLine(IEnumerable<DateTime> days, DateTime today, bool chinese, string text = "")
    {
        static string Zh(DateTime d) => d.ToString("M月d日", CultureInfo.InvariantCulture);
        static string En(DateTime d) => d.ToString("d MMMM", CultureInfo.InvariantCulture);
        var said = days.Where(d => d.Date >= today.AddDays(-31)).Select(d => d.Date).Distinct().Take(4).Select(d => (Day: d, Left: (d - today).Days)).ToList();
        if (said.Count == 0) return string.Empty;
        // "Slides must be uploaded by the night before": of the one day the notice is about
        var eve = said.Count == 1 && DayBefore.IsMatch(text) ? said[0].Day.AddDays(-1) : (DateTime?)null;
        // "12月24日到1月2日闭馆", asked when it opens again
        var after = ImageEvents.MonthDayRange(text, today) is [_, var last] ? last.Date.AddDays(1) : (DateTime?)null;
        var more = (eve is { } e ? chinese ? $"；前一天是{Zh(e)}" : $"; the day before is {En(e)}" : string.Empty)
                   + (after is { } a ? chinese ? $"；{Zh(a.AddDays(-1))}的后一天是{Zh(a)}" : $"; the day after {En(a.AddDays(-1))} is {En(a)}" : string.Empty);
        return chinese
            ? $"（今天是{Zh(today)}{RelativeDates.ZhWeekdays[(int)today.DayOfWeek]}；" + string.Join("；", said.Select(s =>
                $"{Zh(s.Day)}是{RelativeDates.ZhWeekdays[(int)s.Day.DayOfWeek]}{(s.Left > 0 ? $"，还有 {s.Left} 天" : s.Left < 0 ? "，已经过了" : "，就是今天")}")) + more + "）"
            : $"(Today is {today.DayOfWeek} {En(today)}; " + string.Join("; ", said.Select(s =>
                $"{En(s.Day)} is a {s.Day.DayOfWeek}{(s.Left > 1 ? $", {s.Left} days from now" : s.Left == 1 ? ", tomorrow" : s.Left < 0 ? ", already past" : ", today")}")) + more + ")";
    }

    private static readonly Regex DayBefore = new(@"前一?[天晚日]|头一天|\b(?:night|day|evening)\s+before\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What is asked takes more than the notice: what a word in it means, how to prepare for it, why. The chat answers that, as before.</summary>
    public static bool AsksBeyond(string request) => Beyond.IsMatch(request);

    private static readonly Regex Beyond = new(
        @"什么是|什么意思|啥意思|解释|讲解|讲一?讲|怎么(?:做|写|复习|准备|学|读)|如何(?:做|写|复习|准备)|为什么|为啥"
        + @"|\b(?:means?|meaning|explain\w*|why|define|definition)\b|\bhow\s+(?:do|should|can|to)\b.{0,12}\b(?:prepare|study|revise|write|solve)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>One answer, without the label in front of it and without a next question the model asks itself.</summary>
    public static string OneAnswer(string text) => AnswerMark.Replace(NextAsked.Split(text.Trim(), 2)[0], string.Empty, 1).Trim();

    private static readonly Regex AnswerMark = new(@"^\s*(?:答|Answer)\s*[:：]\s*", RegexOptions.CultureInvariant);
    private static readonly Regex NextAsked = new(@"\n\s*(?:学生问|文字|The student asks|Text)\s*[:：]", RegexOptions.CultureInvariant);

    /// <summary>"多态是什么", "what is polymorphism": not in the notice, it may still be something the chat can answer.</summary>
    public static bool MayAskWhatItIs(string request) => WhatItIs.IsMatch(request);

    private static readonly Regex WhatItIs = new(@"是什么(?!时|地|日|人)|是啥|\bwhat(?:'s|\s+is|\s+are)\b|\bapa\s+itu\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The answer says the text does not have it, and nothing else.</summary>
    public static bool SaysNotThere(string answer) => answer.Length <= 90 && answer.TrimEnd('。', '.', '！', '!', ' ').IndexOfAny(['。', '\n', '；']) < 0 && NotThere.IsMatch(answer);

    private static readonly Regex NotThere = new(
        @"没有?(?:写|说明|提到|提及|注明|具体写)|未(?:写|说明|提到|提及|注明)|\b(?:does\s+not|doesn't|do\s+not|did\s+not)\s+(?:say|mention|state|specify)\b|\bnot\s+(?:mentioned|stated|specified)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string TextUser((string Request, string Text) parts, bool chinese) =>
        PromptCatalog.Segment(PromptKeys.WorkText, chinese ? "examples" : "examples-en",
                new Dictionary<string, string> { ["request"] = parts.Request + SameLanguage(parts, chinese), ["text"] = parts.Text })
            .Replace("\r\n", "\n");

    /// <summary>The language the text stays in, said outright when the request names none: "make it warmer" got an English note back in French from the 3B, and
    /// "shorter" English titles in Chinese from the 7B (12-17).</summary>
    private static string SameLanguage((string Request, string Text) parts, bool chinese)
    {
        if (Translates.IsMatch(parts.Request) || AnswerLanguage.Named(parts.Request)) return string.Empty;
        if (TextWork.MostlyChinese(parts.Text)) return chinese ? "（用中文写）" : " (write it in Chinese)";
        return AnswerLanguage.IsEnglish(parts.Text) ? chinese ? "（用英文写）" : " (write it in English)" : string.Empty;
    }

    private static readonly Regex Translates = new(@"译|翻成|\btranslat\w*|\bterjemah\w*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MarksOnly = new(@"标点|逗号|句号|引号|空格|换行|分段|段落|大写|小写|\b(?:punctuat\w*|commas?|full\s+stops?|capitals?|case|paragraphs?|lines?|spac\w+)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text came back as it was (the 3B, "delete the last sentence", 12-17).</summary>
    public static bool Unchanged((string Request, string Text) parts, string result)
    {
        static string Bare(string s) => Regex.Replace(s, @"[\s\p{P}\p{S}]", string.Empty);
        return Bare(parts.Text).Equals(Bare(result), StringComparison.OrdinalIgnoreCase) && !MarksOnly.IsMatch(parts.Request);
    }

    /// <summary>
    /// A weekday the result names and the text does not, beside the text's own: the 7B wrote "Khamis" (Thursday) for 星期五 (12-17). Null when
    /// they agree, or when the text names none.
    /// </summary>
    public static (DayOfWeek InText, DayOfWeek Written)? OtherWeekday(string text, string result)
    {
        var own = RelativeDates.WeekdaysIn(text, joined: true);
        if (own.Count == 0) return null;
        foreach (var day in RelativeDates.WeekdaysIn(result))
            if (!own.Contains(day)) return (own[0], day);
        return null;
    }

    // Fable 12-19 (pending list line 1244): what a model's chat template is made of, when it gets into the text. Small letters only,
    // as the template has them: "System" can be a heading of the text.
    private static readonly Regex TemplateMark = new(@"<\|(?:im_start|im_end|endoftext)\|>", RegexOptions.CultureInvariant);
    private static readonly Regex RoleLine = new(@"^[\s\p{P}\p{S}]*(?<role>system|assistant|user)[\s\p{P}\p{S}]*$", RegexOptions.CultureInvariant);
    private static readonly Regex RoleAtEnd = new(@"[\p{IsCJKUnifiedIdeographs}.。．,，;；!！?？…:：)）」』”""](?<role>system|assistant|user)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex RoleNamed = new(@"^\s*(?:系统|用户|使用者|助手|助理|sistem|pengguna|pembantu)\s*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);
    private static readonly Regex LabelLine = new(@"[:：]\s*$", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>
    /// The model wrote its template into the text (3B, 12-19: "…麻烦把门关一下.system / system / I need to remind you that …"): a mark such as
    /// &lt;|im_end|&gt;, a line that is only system, assistant or user, or a line with one of them stuck to its end. What
    /// <paramref name="source"/>, the student's own text, has in the same way is the text's: the same mark or line, a list of words with 系统 or
    /// 用户 on a line of its own, a dialogue whose speakers stand on lines ending in a colon ("用户：" becomes "user:").
    /// </summary>
    public static bool TemplateIn(string text, string source)
    {
        if (TemplateMark.Matches(text).Any(m => !source.Contains(m.Value, StringComparison.Ordinal))) return true;
        var own = source.Replace("\r", string.Empty).Split('\n');
        bool InSource(Regex shape, string role) => own.Any(l => shape.Match(l) is { Success: true } m && m.Groups["role"].Value == role);
        foreach (var line in text.Replace("\r", string.Empty).Split('\n'))
        {
            if (RoleLine.Match(line) is { Success: true } alone)
            {
                if (!InSource(RoleLine, alone.Groups["role"].Value) && !RoleNamed.IsMatch(source) && !(LabelLine.IsMatch(line) && LabelLine.IsMatch(source))) return true;
            }
            else if (RoleAtEnd.Match(line) is { Success: true } stuck && !own.Any(l => l.TrimEnd().EndsWith(stuck.Groups["role"].Value, StringComparison.Ordinal))) return true;
        }

        return false;
    }

    private static readonly Regex Label = new(@"^\s*(?:结果|Result)\s*[:：]\s*", RegexOptions.CultureInvariant | RegexOptions.Multiline);
    private static readonly Regex Script = new(@"^\s*(?:要求|文字|Request|Text)\s*[:：]", RegexOptions.CultureInvariant | RegexOptions.Multiline);

    /// <summary>
    /// The finished text without the quotation marks or the label a model puts before it, and without what stands before that label ("Sure, here it is:
    /// Result: …"); marks inside it stay. Empty when the model wrote the examples of the prompt out again (the 3B did, once in 33). A label that stands in
    /// <paramref name="source"/>, the student's own text, belongs to the text.
    /// </summary>
    public static string Finished(string? answer, string source = "")
    {
        var text = (answer ?? string.Empty).Trim();
        if (Script.IsMatch(text) && !Script.IsMatch(source)) return string.Empty;
        if (!Label.IsMatch(source) && Label.Matches(text) is { Count: > 0 } labels && text[(labels[^1].Index + labels[^1].Length)..].Trim() is { Length: > 0 } after) text = after;
        foreach (var (open, close) in new[] { ('"', '"'), ('“', '”'), ('「', '」') })
            if (text.Length > 2 && text[0] == open && text[^1] == close && text[1..^1].IndexOfAny([open, close]) < 0) return text[1..^1].Trim();
        return text;
    }
}
