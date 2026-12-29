using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: a small model writes the student's words as one plain sentence, and the program looks the answer up. The plain sentences that had no rule of their own are read here, each by one
/// strict form: anything else is no such sentence and goes on to the older rules. Pure functions; what is looked up is in <c>CogniCustosRuntime.PlainAsked.cs</c>.
/// </summary>
public static class PlainRead
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string SpanEn = @"(?:(?:an?|one)\s+hour\s+and\s+a\s+half|a\s+quarter\s+of\s+an\s+hour|(?:\d{1,3}|an?|half\s+an|one|two|three|five|ten|fifteen|twenty|thirty|forty|forty-five)\s+(?:minutes?|mins?|hours?)(?:\s+and\s+a\s+half)?)";
    private const string SpanZh = @"(?:\d{1,3}|半|[一两二三四五六七八九十]{1,3})\s*个?\s*半?\s*(?:分钟?|小时|钟头|刻钟)";
    private const string EndStaysZh = @"[，,]\s*(?:结束(?:的)?(?:时间)?|几点结束)(?:还是|都)?不[变动]";

    private static readonly Regex
        StartEn = new($@"^Start\s+(?<x>.{{2,80}}?)\s+(?<a>{SpanEn})\s+(?<w>earlier|later)(?:,?\s+(?:and\s+)?(?:keep\s+the\s+end(?:\s+time)?|the\s+end\s+stays(?:\s+the\s+same)?))?$", Loose),
        StartZh = new($@"^(?:把|让)?(?<x>.{{2,40}}?)(?<w>提前|提早|早|推迟|延后|晚)(?<a>{SpanZh})开始{EndStaysZh}$", Loose),
        DropEn = new(@"^Drop\s+the\s+(?:card|proposal)\s+(?:(?:for|of|about)\s+)?(?<x>.{2,80})$", Loose),
        DropZh = new(@"^(?:不要|去掉|撤掉|丢掉)(?<x>.{1,40}?)[这那](?:一)?(?:张|个)?(?:卡片|提议)了?$", Loose),
        PlaceEn = new(@"^Set\s+the\s+(?:place|location|venue)\s+of\s+(?<r>.{2,80}?\s+to\s+.{1,80})$", Loose),
        PlaceZh = new(@"^(?:把|将)?(?<x>.{1,40}?)的地点(?:写成?|写上|填上?|填成|设为|设成)(?<p>.{1,40})$", Loose),
        ClashEn = new(@"^Does\s+(?<x>.{2,80}?)\s+(?:clash|overlap|conflict)\s+with\s+anything(?:\s+else)?$", Loose),
        ClashZh = new(@"^(?<x>.{1,40}?)(?:跟|和|与)(?:别的|其他的?|其它的?)(?:事情?|安排|日程|东西)?(?:时间上?)?(?:有没有|有|会不会|会)?(?:撞|冲突|重叠)(?:上|到)?(?:吗|么|不)?$", Loose),
        ToDoEn = new(@"^What\s+is\s+still\s+to\s+do$", Loose),
        ToDoZh = new(@"^(?:我)?还有(?:什么|啥|哪些)(?:事|任务|作业)?(?:没做完?|没完成)$", Loose),
        AfterEn = new(@"^What\s+comes\s+(?:right\s+|next\s+)?after\s+(?<x>.{2,80})$", Loose),
        AfterZh = new(@"^(?<x>.{1,40}?)的?(?:后面|之后)(?:是|有)(?:什么|啥)(?:事|安排|日程)?$", Loose),
        NextEn = new(@"^What\s+is\s+(?:the\s+)?next\s+(?:thing|entry|event|item)\s+(?:in|on)\s+my\s+calendar$", Loose),
        NextZh = new(@"^(?:我的?)?日历(?:里面?|上)?的?下一(?:件事|个安排|个日程|个事|条|项)是(?:什么|啥)$", Loose),
        LeadEn = new($@"^Set\s+(?:a|the|my)\s+reminder\s+(?<a>{SpanEn})\s+before\s+(?<x>.{{2,80}})$", Loose),
        LeadZh = new($@"^(?<x>[^，,]{{2,40}}?)提前(?<a>{SpanZh})(?:提醒|通知|叫)我(?:一下)?$", Loose);

    /// <summary>What a sentence asks for, with the words in it. <c>Later</c>: the start moves later. <c>Rest</c>: "badminton to the hall", cut where the name ends.</summary>
    public sealed record Said(string What, string Thing = "", string Words = "", bool Later = false);

    /// <summary>The minutes in a span; <paramref name="read"/> knows the plain ones. 0: not read.</summary>
    public static int Minutes(string span, Func<string, int> read)
    {
        if (Regex.Match(span, @"(?<n>[一三13])\s*刻钟") is { Success: true } quarter) return quarter.Groups["n"].Value is "一" or "1" ? 15 : 45;
        if (Regex.IsMatch(span, "quarter", Loose)) return 15;
        if (Regex.IsMatch(span, "^forty-five", Loose)) return 45;
        if (Regex.IsMatch(span, "^forty", Loose)) return 40;
        return Regex.IsMatch(span, @"\bhours?\s+and\s+a\s+half", Loose) ? read(Regex.Replace(span, @"\s+and\s+a\s+half", string.Empty, Loose)) + 30 : read(span);
    }

    /// <summary>The sentence without the mark at its end, which is no part of a name or a place.</summary>
    public static string Unmarked(string plain) => Regex.Replace(plain.Trim(), @"\s*[.。?？!！]+$", string.Empty);

    /// <summary>One of the sentences about the calendar and the tasks; null when it is none of them.</summary>
    public static Said? Of(string plain)
    {
        var asks = Regex.IsMatch(plain.Trim(), "[?？]$");
        var said = Unmarked(plain);
        if (said.Length is < 4 or > 200 || said.Contains('\n')) return null;
        Said? Read(Regex form, string what, string words = "a") => form.Match(said) is { Success: true } m ? new Said(what, m.Groups["x"].Value.Trim(), m.Groups[words].Value.Trim(), Regex.IsMatch(m.Groups["w"].Value, "later|推迟|延后|晚", Loose)) : null;
        if (asks)
            return Read(ClashEn, "clash") ?? Read(ClashZh, "clash") ?? Read(ToDoEn, "todo") ?? Read(ToDoZh, "todo") ?? Read(NextEn, "next") ?? Read(NextZh, "next") ?? Read(AfterEn, "after") ?? Read(AfterZh, "after");
        var told = Read(StartEn, "start") ?? Read(StartZh, "start") ?? Read(DropEn, "drop") ?? Read(DropZh, "drop") ?? Read(PlaceEn, "place", "r") ?? Read(PlaceZh, "place", "p") ?? Read(LeadEn, "lead") ?? Read(LeadZh, "lead");
        // 「作文的地点写什么好」 asks, whatever mark stands behind it
        return told is { What: "place" } && Regex.IsMatch(told.Words, "什么|哪|啥|哪里|吗$") ? null : told;
    }

    /// <summary>"badminton to the sports hall", cut at every "to": which one ends the name is known by the names there are.</summary>
    public static IEnumerable<(string Name, string Place)> Cuts(string words) =>
        Regex.Matches(words, @"\s+to\s+", Loose).Select(m => (words[..m.Index].Trim(), words[(m.Index + m.Length)..].Trim())).Where(c => c.Item1.Length > 0 && c.Item2.Length > 0);

    private const string MonthEn = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";
    private const string WeekdayEn = @"(?:mon|tue|tues|wed|wednes|thu|thur|thurs|fri|sat|satur|sun)(?:day)?";
    private const string DateEn = $@"(?:\d{{1,2}}(?:st|nd|rd|th)?\s+{MonthEn}(?:,?\s+20\d\d)?|{MonthEn}\s+\d{{1,2}}(?:st|nd|rd|th)?(?:,?\s+20\d\d)?)";
    private const string DayEn = $@"(?:(?:(?:this|next)\s+)?{WeekdayEn}(?:,?\s+{DateEn})?|{DateEn})";
    private const string ClockEn = @"(?:\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|noon)(?![\w:])";
    private const string HoursEn = $@"(?:(?:at|from)\s+{ClockEn}(?:\s*(?:to|until|till|-|–)\s*{ClockEn})?)";
    private const string DayZh = @"(?:(?:今|明|后|大后)天|(?:这|本|下下|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|(?:20\d\d\s*年\s*)?\d{1,2}\s*月\s*\d{1,2}\s*[日号]?(?:\s*[（(]?(?:周|星期|礼拜)[一二三四五六日天][）)]?)?|\d{1,2}\s*[号日](?:\s*[（(]?(?:周|星期|礼拜)[一二三四五六日天][）)]?)?)";
    private const string ClockZh = @"(?:凌晨|清晨|早上|上午|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}\s*[:：]\s*\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:钟|半|[一三]刻|\d{1,2}分?|[一二三四五]?十[一二三四五六七八九]?分?)?)";

    private static readonly Regex
        AddEn = new($@"^Add\s+(?:(?:an?|my|another|(?-i:the))\s+)?(?<x>.{{2,80}}?)(?:\s+(?<t>{HoursEn}))?,?\s+(?:on\s+(?<d>{DayEn})|(?<d>today|tomorrow))(?:,?\s+(?<t>{HoursEn}))?(?:,?\s+(?:at|in)\s+(?<p>(?!\d)[^?!]{{2,60}}?))?(?<all>,?\s+all\s+day)?$", Loose),
        AddZh = new($@"^(?:加|添加|新增)(?:一?[个条场次]|上(?!课|班|网|机|台|学|医院|海|街|坟|香)|一下)?(?<x>[^，,。？?！!：:]{{1,40}})[，,]\s*(?<d>{DayZh})\s*(?<t>{ClockZh}(?:\s*(?:到|至|-|–|—|~)\s*{ClockZh})?)?(?:[，,]?\s*(?<all>全天))?(?:[，,]\s*(?:地点(?:是|在|为|[:：])?|在)\s*(?<p>[^，,？?！!]{{1,40}}))?$", Loose),
        NoName = new(@"^(?:task|to-?do|reminder|deadline|note|entry|event|it|this|that|them|one)\b|^(?:任务|待办|提醒|日程|安排|事|事情|活动|东西|进日历|到日历)$|^(?:一点|点|些)|^(?:任务|待办)", Loose),
        ExtraWork = new("^(?:班|餐|练|赛)$", RegexOptions.CultureInvariant);

    /// <summary>One new entry with its name, its day, its hours and its place, each by itself.</summary>
    public sealed record NewEntry(string Name, string Day, string? Hours, string? Place, bool AllDay);

    /// <summary>"add meet every week on Friday at 3pm", "add a 2-hour meeting tomorrow at 3pm": the older rules know what comes again and again, and how long a thing takes.</summary>
    private static readonly Regex Repeats = new(@"\b(?:\d+(?:\.\d+)?|an?|one|two|three|four|half|and)[\s-]*(?:an?[\s-]+)?(?:hours?|hrs?|h|minutes?|mins?)\b|[\d一二两三四五六七八九十半几]\s*个?半?(?:小时|钟头|分钟|刻钟)|\b(?:every|each|weekly|daily|fortnightly|biweekly|monthly)\b|每(?:隔|天|日|晚|早|周|个|星期|礼拜|月|年)|隔周|隔天", Loose);

    /// <summary>"… at the library plus a call with my mum at 9pm", "the dentist to my calendar": more than a name or a place.</summary>
    private static readonly Regex MoreIn = new(@"\b(?:plus|then|also|remind(?:er)?|and\s+(?:an?|add|my|put|move|delete|cancel))\b|\b(?:to|in|on|into)\s+(?:my|the|our)\s+(?:calendar|schedule|diary|to-?do|tasks?)\b|\bat\s+\d{1,2}(?::\d\d|\s*[ap]\.?m|$)|\d\s*[ap]\.?m\b|\d:\d\d|然后|还有|再加|另外|提醒|日历|[\d一二三四五六七八九十]\s*点(?!心)|[;；]", Loose);

    /// <summary>"Add haircut on Thu 31 Dec at 15:00.", 「加羽毛球，周六下午四点，地点体育馆。」: null when anything in it is not plain.</summary>
    public static NewEntry? Adds(string plain)
    {
        if (Regex.IsMatch(plain.Trim(), "[?？!！]$")) return null;
        var said = Unmarked(plain);
        if (said.Length > 200 || said.Contains('\n') || (said.Any(SearchTerms.IsCjk) ? AddZh : AddEn).Match(said) is not { Success: true } m || m.Groups["t"].Captures.Count > 1) return null;
        var name = m.Groups["x"].Value.Trim();
        // 「加班，周六…」: the word is the whole name
        if (ExtraWork.IsMatch(name)) name = "加" + name;
        if (NoName.IsMatch(name) || Repeats.IsMatch(name) || MoreIn.IsMatch(name) || m.Groups["p"].Success && MoreIn.IsMatch(m.Groups["p"].Value)) return null;
        var (hours, all) = (m.Groups["t"].Success ? m.Groups["t"].Value : null, m.Groups["all"].Success);
        return hours is null == !all ? null : new NewEntry(name, m.Groups["d"].Value, hours, m.Groups["p"].Success ? m.Groups["p"].Value.Trim() : null, all);
    }

    // ---------- the course plan ----------

    private const string Num = @"\d{1,3}(?:\.\d{1,2})?";
    private const string FewEn = "(?:\\d{1,2}|one|two|three|four|five|six|seven|ten|a)";
    private const string FewZh = "(?:\\d{1,2}|[一二两三四五六七八九十])";

    private static readonly Regex
        WeeksEn = new(@"^How\s+many\s+weeks\s+are\s+(?:there\s+)?between\s+(?:the\s+)?(?<a>.{2,60}?)\s+and\s+(?:the\s+)?(?<b>.{2,60}?)$", Loose),
        WeeksZh = new(@"^(?<a>.{2,24}?)(?:和|跟|与|到)(?<b>.{2,24}?)(?:之间|中间)?(?:一共)?(?:相?隔|差)了?(?:几|多少)个?(?:周|星期|礼拜)$", Loose),
        // "What happens if I miss a quiz?", 「缺席quiz会怎样？」 (12-27)
        MissedEn = new(@"^(?:what\s+(?:happens|will\s+happen|would\s+happen|do\s+i\s+do|should\s+i\s+do|if)|can\s+i\s+still\s+pass|(?:is|are)\s+there\s+(?:an?\s+|any\s+)?(?:rules?|penalt(?:y|ies)))\b[^?.!]*?\b(?:miss(?:ed|ing)?|skip(?:ped|ping)?|(?:am|was|be|being)\s+absent\s+(?:from|for)|(?:don['’]?t|do\s+not|didn['’]?t|cannot|can['’]?t)\s+(?:go|turn\s+up|show\s+up|attend|make\s+it|sit|take)(?:\s+(?:to|for))?)\s+(?:(?:a|an|the|my|one|any|of\s+the)\s+)?(?:missed\s+)?(?<x>[^?.!,]{2,40}?)\s*[?.!]*$", Loose),
        AgainEn = new(@"^(?:(?:can|could|may)\s+i\s+(?:retake|resit|re-sit|make\s+up|redo)|(?:is|are)\s+there\s+(?:an?\s+|any\s+)?(?:make-?\s?ups?|resits?|retakes?|replacements?))\s+(?:for\s+)?(?:(?:a|an|the|my|one|any)\s+)?(?:missed\s+)?(?<x>[^?.!,]{2,40}?)\s*[?.!]*$", Loose),
        MissedZh = new(@"^(?:要是|如果|万一)?我?(?:缺席|缺考|错过|没去考?|没参加|没考|不去考?|旷掉?|翘掉?)了?(?<x>[^，,。？?]{1,16}?)(?:的话)?(?:会怎(?:么)?样|怎么办|会怎么处理|有什么后果|会有什么后果|怎么算|能补考?吗|可以补考?吗|还能及格吗)$|^(?:要是|如果|万一)?我?(?<x>[^，,。？?]{1,16}?)(?:缺席|缺考|没去考?|没考|不去考?|没参加|错过)了?(?:的话)?(?:会怎(?:么)?样|怎么办|会怎么处理|有什么后果|会有什么后果|怎么算|能补考?吗|可以补考?吗)$", RegexOptions.CultureInvariant),
        MissedThing = new(@"\b(?:quiz(?:zes)?|tests?|mid-?terms?|finals?|exams?|labs?|tutorials?|class(?:es)?|lectures?|presentations?|practicals?|workshops?)\b|小测|测验|考试|期中|期末|实验|课|讲座|展示|答辩|quiz", Loose),
        PlanSaysEn = new(@"^Does\s+(?:the|my)\s+(?:course\s+)?(?:plan|outline|syllabus)(?:\s+(?:of|for)\s+(?<c>.{2,60}?))?\s+say\s+anything\s+about\s+(?<x>.{2,60})$", Loose),
        PlanSaysZh = new(@"^(?<c>.{0,24}?)的?(?:课程|教学)?(?:计划|大纲)(?:里面?|中|上)?(?:有没有|有无|是否)(?:写|提|说|讲)(?:到|过|了|明)?(?<x>.{1,24})$", Loose),
        LateEn = new($@"^With\s+(?<s>{Num})(?:\s*(?:%|marks?|points?))?\s+(?:for|in|on)\s+(?:the\s+)?(?<x>.{{2,60}}?),?\s+(?:and\s+)?(?<n>{FewEn})\s+days?\s+late,?\s+(?:how\s+much|what)\s+(?:is|do\s+I\s+(?:get|have))(?:\s+left)?$", Loose),
        LateZh = new($@"^(?<x>.{{2,24}}?)(?:拿|得|考)了?\s*(?<s>{Num})\s*分[，,]\s*(?:迟交|晚交|迟|晚)了?\s*(?<n>{FewZh})\s*天[，,]\s*(?:最后|还)?(?:能)?(?:算|剩|拿|有|得)(?:多少|几)分?$", Loose),
        NeedEn = new($@"^What\s+do\s+I\s+need\s+in\s+(?:the\s+)?(?<x>.{{2,60}}?)\s+(?:for|to\s+get)\s+(?<g>{Num})\s*%?\s+overall(?:,?\s+with\s+(?<l>.{{3,160}}))?$", Loose),
        NeedZh = new($@"^(?:(?<l>.{{3,120}})[，,])?\s*(?<x>[^，,、]{{2,24}}?)(?:要|得|需要)(?:考|拿)?(?:到)?(?:多少|几)分?[，,]?\s*(?:总分|总评|总成绩)才?(?:能|会)?(?:有|到|拿到?|上)\s*(?<g>{Num})\s*分?$", Loose),
        GivenEn = new($@"^(?:and\s+)?(?:(?<s>{Num})\s*(?:/|out\s+of)\s*(?<o>{Num})|(?<s>{Num})\s*(?:%|marks?|points?)?|(?<full>full\s+marks?))\s+(?:in|for|on)\s+(?:the\s+)?(?<x>.{{2,60}})$", Loose),
        GivenZh = new($@"^(?<x>.{{2,24}}?)(?:考|拿|得)?了?\s*(?:(?<s>{Num})\s*(?:/|／)\s*(?<o>{Num})|(?<s>{Num})\s*分|(?<full>满分|全对))$", Loose),
        // what is lost, with no mark given: "How much do I lose for 2 days late with the case note?", 「Final report迟交1天扣多少？」, 「FLM220迟交5个小时扣多少？」
        LossEn = new($@"^How\s+(?:much|many\s+(?:marks?|points?))\s+(?:do|would|will|can)\s+I\s+lose\s+(?:for\s+(?:being\s+|handing\s+\w+\s+in\s+)?|if\s+(?:it|the\s+(?<x>.{{2,50}}?)|(?<x>.{{2,50}}?))\s+is\s+)?(?<n>{FewEn})\s+(?<u>days?|hours?)\s+late(?:\s+(?:with|on|for|in)\s+(?:the\s+)?(?<x>.{{2,60}}))?$", Loose),
        LossZh = new($@"^(?<x>.{{0,24}}?)(?:迟交|晚交|迟|晚)了?\s*(?<n>{FewZh})\s*个?(?<u>天|日|小时|钟头|钟)(?:交)?[，,]?\s*(?:会|要|得)?(?:扣|少|罚)(?:多少|几)(?:分|个百分点)?$", Loose),
        LateHowEn = new(@"^(?:What\s+happens|How\s+many\s+marks\s+(?:are\s+)?(?:lost|taken\s+off)|What\s+is\s+(?:taken\s+off|lost)|What\s+is\s+the\s+(?:late\s+)?(?:rule|penalty|policy))\s+(?:if|when|for)\s+(?:the\s+|a\s+)?(?:late\s+work(?:\s+(?:in|for)\s+(?<x>.{2,60}))?|(?<x>.{2,60}?)\s+(?:is|are|comes?\s+in)\s+late)$|^How\s+(?:is|are)\s+late\s+(?:work|submissions?)(?:\s+(?:in|for)\s+(?<x>.{2,60}?))?\s+(?:marked|counted|handled|penali[sz]ed)$", Loose),
        LateHowZh = new(@"^(?<x>.{0,24}?)(?:迟交|晚交)(?:了|的话)?(?:会|要|是)?(?:怎么|如何|怎样)?(?:扣|算|罚|处理)(?:分|多少(?:分)?|的)?$", Loose),
        WithoutEn = new(@"^Can\s+I\s+still\s+pass(?:\s+(?!without|with\b)(?<c>.{2,60}?))?\s+(?:without|with\s+(?:a\s+)?(?:zero|0|nothing)\s+(?:for|in|on))\s+(?:the\s+)?(?<x>.{2,60})$", Loose),
        WithoutZh = new(@"^(?:(?:没有?|不交|不做|不考|没交|没做|缺了?|少了)(?<x>.{2,24}?)|(?<x>.{2,24}?)(?:拿|得|考)?了?(?:零分|0分|零蛋|不交|没交|不做|没做|不考))[，,]?\s*(?:我)?(?:还)?(?:能|会)(?:及格|过|通过|合格)$", Loose),
        ScopeEn = new(@"^What\s+(?:does|will|do)\s+(?:the\s+)?(?<x>.{2,60}?)\s+cover$|^What\s+is\s+(?:covered\s+)?(?:in|on)\s+the\s+(?<x>[^?]{0,40}?(?:exam|test|quiz(?:\s*\d)?|mid-?\s?term|final))$", Loose),
        ScopeZh = new(@"^(?<x>.{0,30}?(?:期中|期末|小测|测验|考试|测试)[^，,？?]{0,6}?)(?:的?(?:考试)?(?:范围|内容)(?:是什么|是哪些|有哪些|包括什么|到哪里?|是哪几周)|考(?:到)?(?:哪里?|哪儿|哪些|什么|哪几周)(?:内容|章节)?)$", Loose);

    private static readonly Regex AllElse = new(@"^(?:(?:everything|all|anything)(?:\s+(?:else|other|the\s+rest))?|(?:all\s+)?(?:of\s+)?(?:the\s+)?(?:rest|others?(?:\s+(?:parts?|ones|tests?|things|marks))?|remaining\s+(?:parts?|ones)))$|^(?:其他|其它|其余|别的|剩下|另外)(?:的)?(?:部分|几项|几次|各项|项目)?(?:全部|都|全)?$", Loose);

    /// <summary>A sentence about a course plan. <c>Of</c>: the course as it was said, only where the form has a place for it.</summary>
    public sealed record PlanSaid(string What, string Thing, string Other = "", string Of = "", double Score = 0, int Days = 0, double Goal = 0)
    {
        public IReadOnlyList<(string Thing, double Score)> Given { get; init; } = [];

        public bool Hours { get; init; }
    }

    private static double Read(string number) => double.Parse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    /// <summary>One of the four; null when it is none. <paramref name="plain"/> has no code of a course in it any more, but for the form that names its course itself.</summary>
    public static PlanSaid? OfPlan(string plain)
    {
        var said = Unmarked(plain);
        // typed without its mark as well: "what do i need in the final for 70 overall with full marks in everything else"
        if (said.Length is < 6 or > 300 || said.Contains('\n') || !Regex.IsMatch(plain.Trim(), @"[?？]$|^(?:what|how|can|which)\b[^.!]*$|(?:多少分?|几分|怎么扣|吗)$", Loose)) return null;
        var zh = said.Any(SearchTerms.IsCjk);
        foreach (var form in new[] { PlanSaysEn, PlanSaysZh })
            if (form.Match(said) is { Success: true } says) return new PlanSaid("says", says.Groups["x"].Value.Trim(), Of: Regex.Replace(says.Groups["c"].Value.Trim(), @"^(?:这|那|该|本)(?:门|个)?(?:课程?)?$|^(?:the|this|that|my)\s+(?:course|class|module)$", string.Empty, Loose));
        foreach (var form in new[] { MissedEn, AgainEn, MissedZh })
            if (form.Match(said) is { Success: true } gone0 && MissedThing.IsMatch(gone0.Groups["x"].Value)) return new PlanSaid("missed", gone0.Groups["x"].Value.Trim());
        foreach (var form in new[] { WeeksEn, WeeksZh })
            if (form.Match(said) is { Success: true } weeks) return new PlanSaid("weeks", weeks.Groups["a"].Value.Trim(), weeks.Groups["b"].Value.Trim());
        foreach (var form in new[] { LateEn, LateZh })
            if (form.Match(said) is { Success: true } late && StudyTurn.LateDays(zh ? $"迟交{late.Groups["n"].Value}天" : $"{late.Groups["n"].Value} days late") is var (days, _, _))
                return new PlanSaid("late", late.Groups["x"].Value.Trim(), Score: Read(late.Groups["s"].Value), Days: days);
        foreach (var form in new[] { NeedEn, NeedZh })
        {
            if (form.Match(said) is not { Success: true } need) continue;
            var given = new List<(string, double)>();
            foreach (var part in Regex.Split(need.Groups["l"].Value, zh ? "[，,、；;]" : @"\s*[,;]\s*(?:and\s+)?|\s+and\s+(?=\d|full\b)").Select(p => p.Trim()).Where(p => p.Length > 0))
            {
                if ((zh ? GivenZh : GivenEn).Match(part) is not { Success: true } g) return null;
                var score = g.Groups["full"].Success ? 100 : Read(g.Groups["s"].Value);
                if (g.Groups["o"].Success) score = Read(g.Groups["o"].Value) is > 0 and var of ? score * 100 / of : score;
                // "full marks in everything else", 「别的都满分」: every part that is not named (12-27)
                given.Add((AllElse.IsMatch(g.Groups["x"].Value.Trim()) ? "*" : g.Groups["x"].Value.Trim(), score));
            }

            return new PlanSaid("need", need.Groups["x"].Value.Trim(), Goal: Read(need.Groups["g"].Value)) { Given = given };
        }

        foreach (var form in new[] { LossEn, LossZh })
            if (form.Match(said) is { Success: true } loss && StudyTurn.NumberOf(loss.Groups["n"].Value.ToLowerInvariant()) is > 0 and var many)
                return new PlanSaid("loss", loss.Groups["x"].Value.Trim(), Days: many) { Hours = Regex.IsMatch(loss.Groups["u"].Value, "hour|时|钟", Loose) };
        foreach (var form in new[] { LateHowEn, LateHowZh })
            if (form.Match(said) is { Success: true } how) return new PlanSaid("loss", how.Groups["x"].Value.Trim());
        foreach (var form in new[] { WithoutEn, WithoutZh })
            if (form.Match(said) is { Success: true } gone) return new PlanSaid("without", gone.Groups["x"].Value.Trim());
        foreach (var form in new[] { ScopeEn, ScopeZh })
            if (form.Match(said) is { Success: true } scope) return new PlanSaid("scope", scope.Groups["x"].Value.Trim());

        return null;
    }

    /// <summary>Something one sits or goes to, and does not hand in.</summary>
    internal static bool IsSat(string thing) => MissedThing.IsMatch(thing) && !Regex.IsMatch(thing, @"\breports?\b|\bassignments?\b|\bessays?\b|报告|作业", Loose);

    /// <summary>A line of a plan about not being there: missed, absent, a make-up test, a medical certificate.</summary>
    internal static readonly Regex SaysMissed = new(@"\bmiss(?:ed|es|ing)?\b|\babsen(?:t|ce|ces|tees?)\b|\bmake-?ups?\b|\bresits?\b|\bretakes?\b|\breplacement\s+(?:test|quiz|exam)\b|\bmedical\s+(?:cert\w*|leave)|(?-i:\bMC\b)|\bsick\s+leave\b|缺考|缺席|缺课|补考|补测|病假|请假|医生证明|医疗证明|旷课|旷考|不到场", Loose);

    // ---------- the rule for late work ----------

    /// <summary>What a late rule takes off. <see cref="Of"/>: "full", "own" or empty when the rule does not say of which mark its per cent is; "marks" when it takes marks.</summary>
    /// <param name="Most">The last day the rule speaks of. <paramref name="Shut"/>: nothing is taken after it.</param>
    public sealed record LateRule(double PerDay, string Of, int? Most, bool Shut);

    private static readonly Regex
        PerDayForms = new(
            @"(?:每\s*(?:迟交?|晚交?|逾期|拖延?)?\s*(?:一|1)?\s*[天日]|(?:迟交?|晚交?|逾期)\s*(?:一|1)\s*[天日])[^。；;\n\d]{0,16}?(?:扣|减)[^。；;\n\d]{0,10}?(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>分|[%％])"
            + @"|(?:扣|减)[^。；;\n\d]{0,10}?(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>分|[%％])\s*[/／]\s*[天日]"
            + @"|(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>marks?|points?|%|percent)(?:\s+(?!(?:up|after|within)\b)[a-z'’]+){0,12}?\s*(?:/|\b(?:per|an?|each|every)\s+)(?:(?:late|calendar|working|school|extra)\s+)?day\b"
            + @"|\b(?:each|every|per)\s+(?:(?:late|calendar|working|school|extra)\s+)?day\b(?:[\s,]+[a-z'’]+){0,10}?[\s,]+(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>marks?|points?|%|percent)", Loose),
        OfFull = new(@"\bof\s+(?:the\s+|its\s+)?(?:total|full|max(?:imum)?|whole|possible|available)\b|\bof\s+the\s+(?:marks?|points?)\s+(?:available|possible)\b|总分|满分|总成绩|卷面", Loose),
        OfOwn = new(@"\bof\s+(?:the\s+|your\s+)?(?:earned|obtained|awarded|achieved|actual|received)\b|\bof\s+(?:the|your)\s+(?:marks?|score|grade|points?)\s+(?:you\s+)?(?:earned?|obtained?|awarded|achieved?|received?|got|get|given)\b|得分|所得|实得|应得|原得", Loose),
        MostDays = new(@"(?:最多|至多|不超过|不得超过|不可超过|限)(?:可以?|能)?(?:迟|晚|拖)?(?:交)?\s*(?<m>\d{1,2}|[一二两三四五六七八九十])\s*[天日]|\b(?:up\s+to|at\s+most|max(?:imum)?\.?(?:\s+of)?|no\s+more\s+than|within|limited\s+to)\s+(?:a\s+(?:total|maximum)\s+of\s+)?(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+(?:\w+\s+)?days?\b", Loose),
        ShutAfter = new(@"超过?\s*(?<m>\d{1,2}|[一二两三四五六七八九十])\s*[天日][^。；;\n]{0,10}?(?:不(?:再|予)?(?:接)?(?:收|受|批改)|零分|0\s*分|没有分|作废)|\b(?:not?|nothing|never)\b[^.;\n]{0,50}?\b(?:after|beyond|later\s+than|more\s+than)\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+(?:\w+\s+)?days?\b"
            + @"|\b(?:after|beyond|more\s+than|over)\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+(?:\w+\s+)?days?\b[^.;\n]{0,50}?\b(?:not|no|zero|nothing|0|refused|rejected)\b", Loose);

    /// <summary>The rule in these words, with the end that may stand in the sentence behind it (<paramref name="around"/>). Null when it takes nothing by the day, or not the same every day.</summary>
    public static LateRule? LateIn(string rule, string around)
    {
        (rule, around) = (InDays(rule), InDays(around));
        var found = PerDayForms.Matches(rule).ToList();
        if (found.Select(m => m.Groups["p"].Value + m.Groups["u"].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is not [_]) return null;
        var (per, unit) = (Read(found[0].Groups["p"].Value), found[0].Groups["u"].Value);
        var (full, own) = (OfFull.IsMatch(rule), OfOwn.IsMatch(rule));
        var of = unit is "%" or "％" || unit.StartsWith("per", StringComparison.OrdinalIgnoreCase) ? full == own ? string.Empty : full ? "full" : "own" : "marks";
        var shut = ShutAfter.Match(rule) is { Success: true } here ? here : ShutAfter.Match(around);
        var most = shut.Success ? shut : MostDays.Match(rule);
        return new LateRule(per, of, most.Success ? StudyTurn.NumberOf(most.Groups["m"].Value) : null, shut.Success);
    }

    private static readonly Regex PerHourForms = new(@"(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>marks?|points?|%|percent)[^.;\n\d]{0,24}?(?:/|\b(?:per|an?|each|every)\s+)(?:late\s+)?hour\b|每\s*(?:迟交?|晚交?)?\s*(?:一|1)?\s*个?(?:小时|钟头)[^。；;\n\d]{0,12}?(?:扣|减)[^。；;\n\d]{0,6}?(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>分|[%％])", Loose);

    /// <summary>"2% per hour": what the rule takes for an hour.</summary>
    public static (double PerHour, bool Marks)? PerHourIn(string rule) => PerHourForms.Matches(rule) is [var only] ? (Read(only.Groups["p"].Value), only.Groups["u"].Value is not ("%" or "％") && !only.Groups["u"].Value.StartsWith("per", StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>"more than one week late", 「超过两周」: the same in days.</summary>
    private static string InDays(string text) => Regex.Replace(Regex.Replace(text, @"\b(?<n>\d|one|two|three|a)\s+weeks?\b", m => $"{(m.Groups["n"].Value.ToLowerInvariant() is "a" ? 1 : StudyTurn.NumberOf(m.Groups["n"].Value.ToLowerInvariant())) * 7} days", Loose),
        @"(?<!第)(?<n>[1-4一两二三四])\s*个?(?:周|星期|礼拜)(?![一二三四五六日天])", m => $"{StudyTurn.NumberOf(m.Groups["n"].Value) * 7}天");

    /// <summary>A rule for "reports" is one for a lab report as well: the last word of the thing, with no other word of a kind in front of it ("project reports").</summary>
    public static bool RuleOfAll(string rule, string thing)
    {
        var bare = Regex.Replace(thing.Trim(), @"\s*(?:\d{1,2}|(?<=[\p{IsCJKUnifiedIdeographs}])[一二三四五六七八九十])$", string.Empty);
        if (bare.Any(SearchTerms.IsCjk)) return bare.Length > 2 && Regex.IsMatch(rule, $@"(?<![\p{{IsCJKUnifiedIdeographs}}])(?:所有的?|各个?|全部|每[份篇个次])?{Regex.Escape(bare[^2..])}");
        var head = Regex.Replace(bare.Split(' ')[^1], "(?<=[a-z]{3})s$", string.Empty, Loose);
        return head.Length > 3 && bare.Contains(' ') && Regex.Matches(rule, $@"(?:(?<m>[A-Za-z]+)\s+)?\b{Regex.Escape(head)}s?\b", Loose).Any(m => !m.Groups["m"].Success || Regex.IsMatch(m.Groups["m"].Value, "^(?:the|a|an|all|any|every|each|your|our|late|written|submitted|of|for|if|when)$", Loose));
    }

    /// <summary>A table read cell by cell: "Week 11", "Kinetics", "Lab report 2", each on a line of its own. The row as one line, up to the cell that is asked for; null when the lines are no such row.</summary>
    public static string? CellWeek(IReadOnlyList<string> lines, Func<string, bool> itself, Func<string, bool> week)
    {
        string? found = null;
        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].Length > 40 || Regex.IsMatch(lines[i], @"[%％.。]") || !itself(lines[i])) continue;
            for (var at = i - 1; at >= 0 && at >= i - 4 && lines[at].Length <= 60 && !Regex.IsMatch(lines[at], @"[%％.。]$"); at--)
            {
                if (!week(lines[at])) continue;
                if (found is not null) return null;
                found = string.Join(' ', lines.Skip(at).Take(i - at + 1));
                break;
            }
        }

        return found;
    }

    // ---------- a word looked for in a plan ----------

    /// <summary>Words a plan may have for one thing. "Open book" and "closed book" are one row: asked about the one, the line about the other is the answer.</summary>
    private static readonly string[][] SameThing =
    [
        ["calculator", "calculating device", "计算器"], ["open book", "open-book", "closed book", "closed-book", "close book", "开卷", "闭卷", "开闭卷"],
        ["phone", "mobile", "smartphone", "cellphone", "handphone", "electronic device", "手机", "电子设备", "电子产品"], ["dictionary", "dictionaries", "字典", "词典"],
        ["attendance", "attend", "absence", "absent", "出勤", "考勤", "点名", "签到", "缺席", "缺课", "旷课", "到课"], ["leave", "请假"],
        ["plagiarism", "plagiarise", "plagiarize", "copying", "copy", "cheating", "cheat", "similarity", "academic integrity", "academic honesty", "academic misconduct", "抄袭", "剽窃", "查重", "作弊", "学术诚信", "雷同"],
        ["late", "late submission", "late work", "penalty", "迟交", "晚交", "逾期"], ["extension", "extend", "延期", "宽限"], ["resit", "retake", "make-up", "makeup", "supplementary", "补考", "重考"],
        ["textbook", "reference book", "required reading", "教材", "课本", "参考书"], ["chatgpt", "generative ai", "ai tool", "ai tools", "artificial intelligence tool", "人工智能工具", "AI工具", "AI 工具", "生成式"],
        ["laptop", "notebook computer", "笔记本电脑", "电脑"], ["holiday", "break", "假期", "放假", "停课"], ["office hour", "consultation", "答疑", "办公时间"], ["formula sheet", "formulae sheet", "公式表", "公式纸"],
        ["cheat sheet", "a4 sheet", "one page of notes", "小抄", "A4"], ["bonus", "extra credit", "extra mark", "加分", "附加分"], ["pass", "passing mark", "pass mark", "及格"], ["participation", "课堂参与", "课堂表现"],
        ["online", "zoom", "webex", "网课", "线上", "在线"], ["group", "groups", "team", "teams", "小组", "分组", "组队"], ["multiple choice", "mcq", "选择题"], ["word limit", "word count", "字数"], ["uniform", "lab coat", "dress code", "实验服", "着装"],
    ];

    private static readonly Regex NoTopic = new(@"\b(?:the|an?|any|our|my|about|of|for|in|on|to|with|using|use|used|bring(?:ing)?|being|having|allowed|permitted|rules?|polic(?:y|ies)|topics?|things?|requirements?|is|are|can|we|i|and|or)\b|(?:的)?(?:规定|要求|规则|政策|安排|情况|问题|事情|内容)$|^(?:能不能|可不可以|可以|能|允许|要不要|需要|使用|用|带|关于)+", Loose);

    /// <summary>The topic as it was said, and without the words that only stand around it: "using a calculator", 「带计算器的规定」.</summary>
    public static IReadOnlyList<string> OwnWords(string topic)
    {
        var own = topic.Trim().Trim('"', '“', '”', '「', '」');
        var less = Regex.Replace(NoTopic.Replace(own, " "), @"\s+", " ").Trim();
        return less.Length > 1 && less != own ? [own, less] : [own];
    }

    /// <summary>Every way a plan may write it, the student's own words first.</summary>
    public static IReadOnlyList<string> WaysToSay(string topic)
    {
        var ways = OwnWords(topic).ToList();
        foreach (var said in ways.ToList())
        {
            ways.AddRange(SameThing.Where(g => g.Any(w => StudyTurn.Holds(said, w) && (w.Any(SearchTerms.IsCjk) || said.Count(char.IsLetter) <= w.Count(char.IsLetter) + 6))).SelectMany(g => g));
            ways.AddRange(StudyGlossary.SayingsOf(said));
        }

        return ways.Where(w => w.Trim().Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The line has it: as it stands, or every word of it in another form (dictionary, dictionaries).</summary>
    public static bool Speaks(string line, string way)
    {
        if (StudyTurn.Holds(line, way)) return true;
        if (way.Any(SearchTerms.IsCjk)) return false;
        var words = SearchTerms.ForIndex(way).ToList();
        return words.Count > 0 && string.Concat(words).Length > 2 && SearchTerms.ForIndex(line).ToHashSet(StringComparer.Ordinal) is var there && words.All(there.Contains);
    }

    /// <summary>Its words by their beginnings only ("genetic topics", "Genetics"): looked at when nothing else was found.</summary>
    public static bool SpeaksNearly(string line, string topic)
    {
        var less = NoTopic.Replace(topic, " ");
        var words = Regex.Matches(less, "[A-Za-z]{4,}").Select(m => m.Value).ToList();
        if (words.Count == 0 || less.Any(SearchTerms.IsCjk)) return false;
        return words.All(w => Regex.IsMatch(line, $@"\b{Regex.Escape(w[..Math.Max(4, w.Length - (w.Length > 6 ? 2 : 1))])}", Loose))
            || words.All(w => Regex.IsMatch(line, $@"\b{Regex.Escape(Root(w))}", Loose));   // "dropping homework scores", "Lowest homework score is dropped"
    }

    /// <summary>A word without the endings of its forms: dropping, dropped, drops are "drop"; never shorter than four letters.</summary>
    private static string Root(string word)
    {
        var root = Regex.Replace(word, "(?:ings?|ed|es|s)$", string.Empty, Loose);
        if (root.Length < 4) return word.Length > 4 && root.Length == 3 ? word[..4] : word;
        return root.Length > 4 && root[^1] == root[^2] && root[^1] is not ('l' or 's' or 'e' or 'o') ? root[..^1] : root;
    }

    /// <summary>The lines of a page as they stand; one that a PDF broke in the middle of its sentence is put together again.</summary>
    public static IReadOnlyList<string> LinesOf(string text)
    {
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
        {
            var open = lines.Count > 0 && !Regex.IsMatch(lines[^1], "[.。!！?？;；:：]$");
            var goesOn = open && lines[^1].Length < 400 && (char.IsAsciiLetterLower(raw[0]) || (lines[^1].Length >= 30 || lines[^1].Length >= 18 && lines[^1].Contains('，')) && SearchTerms.IsCjk(lines[^1][^1]) && SearchTerms.IsCjk(raw[0]) && !Regex.IsMatch(raw, @"^第|^[一二三四五六七八九十]+[、.]"));
            if (goesOn) lines[^1] += (SearchTerms.IsCjk(raw[0]) ? string.Empty : " ") + raw;
            else lines.Add(raw);
        }

        // a paragraph is several sentences
        return lines.SelectMany(l => l.Length <= 200 ? [l] : Regex.Split(l, @"(?<=[。！？；])|(?<=[.!?;])\s+(?=[A-Z])").Select(s => s.Trim()).Where(s => s.Length > 1)).ToList();
    }
}

public static partial class PlanTable
{
    /// <summary>Every part of the mark with its share as a number; <c>Whole</c>: what they should come to.</summary>
    internal static (IReadOnlyList<(string Name, double Share, string Line, KnowledgeHit Hit)> Parts, double Whole) SharesIn(IReadOnlyList<KnowledgeHit> pages)
    {
        var (parts, _, whole) = RowsOfMarks(pages);
        return (parts.Select(p => (p.Name, AmountOf(p.Share), p.Line, p.Hit)).Where(p => p.Item2 > 0).ToList(), whole);
    }

    /// <summary>Which of these parts a thing is; -1 when none is, or when more than one may be meant.</summary>
    internal static int PartOf(string thing, IReadOnlyList<string> names)
    {
        var whole = Even(thing);
        for (var i = 0; i < names.Count; i++) if (Even(names[i]).Equals(whole, StringComparison.OrdinalIgnoreCase)) return i;
        foreach (var said in NamesOf(thing))
        {
            var fits = Enumerable.Range(0, names.Count).Where(i => said.Any(n => Has(names[i], n))).ToList();
            if (fits.Count > 0) return fits.Count == 1 ? fits[0] : -1;
        }

        return -1;
    }
}
