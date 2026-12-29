using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What a course plan says in a row of its own tables (12-25, the rehearsal of the demonstration): "When is Test 1 of ABC123?" was answered "Week 11", and the plan has "Test 1 in
/// Week 9, covers Weeks 1-7"; "What does Test 1 cover?" and "What is the late penalty?" went to a model, which made something up. Pure functions over the pages of a plan; a question
/// that is not plain gives null and goes the ways that were there before.
/// </summary>
public static partial class PlanTable
{
    public enum Want { Week, InWeek, Covers, CoversIt, Late, Share, Contents, All, Together, Credits }

    /// <summary>One thing asked of a plan. <paramref name="Thing"/> as it was said; <see cref="OnlyWhen"/>: "when", so a day in the calendar answers it better than a week.</summary>
    public sealed record Asked(Want What, string Thing)
    {
        public int? Week { get; init; }
        public string Of { get; init; } = string.Empty;
        public bool Sum { get; init; }

        /// <summary>"how many quizzes are there?"; <see cref="Mine"/>: "do I have", which may be about the tasks, so a course has to be spoken of.</summary>
        public bool Count { get; init; }
        public bool Mine { get; init; }
        public string Claim { get; init; } = string.Empty;
        public bool Due { get; init; }
        public bool OnlyWhen { get; init; }
    }

    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static Regex Words(string pattern) => new(pattern, Plain);

    private const string Number = @"(?:\d{1,2}|[一二三四五六七八九十]{1,3})";
    private const string TestsEn = @"(?:mid-?\s?terms?|finals?|exams?|examinations?|tests?|quiz(?:zes)?)";
    private const string TestsZh = "(?:考试|测验|小测|测试|期中|期末|大考|考)";

    private static readonly Regex
        May = Words(@"期[中末]|作业|报告|项目|\b(?:assignments?|projects?|reports?|labs?|homework|presentations?)\b|[有交做写考](?:几|多少)[次个份篇场]|\bhow\s+many\b|学分|分数?|成绩|总评|考核|评分|\b(?:how\s+(?:much|many\s+(?:marks|points|percent|credits?))|percent(?:age)?|credits?|coursework|attendance|participation|essays?|papers?)\b|\b(?:counts?|weigh(?:s|t\w*)?|carry|grad(?:e[sd]?|ing)|assess\w*|calculated|breakdown|markah|pecahan|gred|penilaian|kursus)\b|周|什么时候|啥时候|何时|哪一?天|几[号日]|范围|考|测|晚交|迟交|逾期|占|\b(?:weeks?|when|cover(?:s|ed)?|scope|late|worth|percent(?:age)?|marks?|include[sd]?|tests?|exams?|quiz|midterm|finals?)\b"),
        Lead = Words(@"^\s*(?:(?:请问|想问一?下|问一?下|我?想知道|告诉我|帮我(?:看看|查一?下)|那么?|所以|老师说?|and|so|hi|hey|please|tell\s+me|(?:can|could)\s+you\s+tell\s+me|do\s+you\s+know|i\s+want\s+to\s+know)[\s，,：:]*)+(?=.{3})"),
        // "how late", "late at night": not handed in late
        LateSaid = Words(@"(?:(?<![昨今明当])晚|迟|逾期|拖)(?:了?交|\s*(?:" + Number + @"|两)\s*天)|逾期|\b(?:late(?!\s+(?:night|evening|at\s+night|in\s+the))|overdue)\b"),
        PersonLate = Words(@"\b(?:come|coming|came|arriv\w+|am|i['’]?m|are|be|being|been|was|were|runn?\w*|get(?:ting)?(?:\s+there)?|got|show(?:ing|ed)?\s+up|join(?:ing|ed)?|start(?:s|ing|ed)?|end(?:s|ing|ed)?|finish\w*|stay\w*|sleep\w*|up|open\w*|too|class|lecture)\s+(?:\w+\s+){0,3}?late\b|\blate\s+(?:binding|semester|for\s+(?:the\s+|my\s+)?(?:class|lecture|exam|test|meeting))\b"),
        WorkLate = Words(@"\b(?:assignments?|homework|reports?|essays?|projects?|works?|hand\w*\s+(?:it|this|that|them)?\s*in|submi\w+|turn\w*\s+(?:it\s+)?in|penalt\w+|marks?)\b|交"),
        LateAsks = Words(@"怎么|多少|几分|扣|算|会怎|后果|规定|怎么说|怎么写|写了|收不收|还收|还能|可以|能不能|吗|\b(?:penalt(?:y|ies)|says?|about|lose|losing|deduct\w*|marks?|happens?|what\s+if|how\s+much|how\s+many|policy|rules?|accept(?:ed)?|cost|can\s+i|may\s+i|is\s+it)\b"),
        CoversEn = Words(@"^what\s+(?:(?:weeks?|chapters?|topics?|lectures?|parts?|material)\s+)?(?:does|do|will|did|is|are)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)\s+(?:going\s+to\s+)?(?:cover(?:ing)?|include|examine|be\s+(?:about|on))$"
            + @"|^what(?:['’]?s|\s+is|\s+are|\s+will\s+be)?\s+(?:(?:covered|tested|examined|included)\s+)?(?:in|on|by)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)$|^(?:what(?:['’]?s|\s+is)\s+)?(?:the\s+)?scope\s+(?:of|for)\s+(?:the\s+)?(?<t>[^?]{3,40}?)$"
            // "what's the final about?", "what is quiz 1 on" (12-25): no answer at all
            + @"|^what(?:['’]?s|\s+is|\s+are|\s+will)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)\s+(?:going\s+to\s+)?(?:be\s+)?(?:about|on|testing|covering)$"
            + @"|^(?:which|what)\s+(?:weeks?|chapters?|topics?|lectures?|parts?|material|content)\s+(?:(?:is|are|will\s+be)\s+(?:covered\s+|tested\s+)?(?:in|on|by)|does|do|will)\s+(?:the\s+)?(?<t>[^?]{3,40}?)(?:\s+(?:cover|include))?$"),
        CoversZh = Words(@"^(?<t>.{2,16}?)\s*的?(?:会|要|都|到底|主要)*(?:(?<!期中|期末|大|补|高|月)考|(?<=期中|期末)考(?=什么|啥|哪些|哪几|到哪)|(?<!小|检)测|覆盖|包括|涉及|涵盖|包含)(?:的是|到)?(?:(?:什么|啥)(?!时候)|哪些|哪几|第几|几(?![点号日月分时天]))(?:.{0,6})$|^(?<t>.{2,16}?)\s*的?(?:考试|考核|复习)?范围(?:是|有|到)?(?:什么|哪些|啥|多少|哪里?|哪儿)?$"),
        CoversItEn = Words(@"^(?:does|do|will|is|are)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,30}?)\s+(?:going\s+to\s+)?(?:cover|include|test(?!\s+(?:cover|include|examine|have|be|is|about)\b)|examine|have|about)\s+(?:the\s+|any\s+)?(?<x>[^?]{3,40}?)$"
            + @"|^(?:is|are|will)\s+(?:the\s+)?(?<x>[^?]{3,40}?)\s+(?:be\s+)?(?:(?:covered|tested|examined|included|asked)\s+)?(?:in|on|by|part\s+of)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,30}?)$"),
        CoversItZh = Words(@"^(?<t>.{2,16}?)\s*(?:会|要)?\s*(?:考不考|会不会考|要不要考|有没有考|包不包括|包括不包括)\s*(?<x>[^，,]{2,14}?)$|^(?<t>.{2,16}?)\s*(?:会|要|也)*(?:考(?!试|场|卷|生|勤|完|前|后)|包括|包含|涉及)(?:到)?\s*(?<x>[^，,]{2,14}?)(?:吗|么|嘛)$"
            + @"|^(?<x>[^，,]{2,14}?)\s*(?:在不在|是不是在|在|属于|算)\s*(?<t>[^，,]{2,16}?)\s*的?(?:考试)?(?:范围)(?:里面?|内|之内|中)?(?:吗|么)?$"),
        AnyTestIn = Words(@"^(?:(?:do|did|will)\s+(?:we|i|you)\s+(?:have|get|sit)|(?:is|are|was|will)\s+there(?:\s+be)?|have\s+we\s+got|any)\s+(?:an?\s+|any\s+|the\s+)?(?:tests?|exams?|quiz(?:zes)?|assessments?)\s+(?:in|on|during)\s+week\s*(?<n>\d{1,2})$"),
        InWeekEn = Words(@"^(?:is|are|will)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{2,40}?)\s+(?:be\s+)?(?:due\s+|held\s+|taught\s+|covered\s+)?(?:in|on|during)\s+week\s*(?<n>\d{1,2})(?:[,\s]+(?:right|correct))?$"
            + @"|^(?:the\s+|my\s+|our\s+)?(?<t>[^?]{2,40}?)\s+(?:is|are)\s+(?:due\s+|held\s+)?(?:in|on|during)\s+week\s*(?<n>\d{1,2})[,\s]+(?:right|correct|yes|is(?:n['’]?t)?\s+it)$"),
        InWeekZh = Words(@"^(?<t>.{2,24}?)\s*(?:是不是|是|就|安排|定|放|会|要)*\s*在?\s*第\s*(?<n>" + Number + @")\s*(?:教学)?周(?:考|交|讲|上|开始|截止|进行)?(?:的)?(?:吗|么|吧|(?:[，,]\s*)?(?:对吗|对吧|是吗|是吧|没错吧))$"
            + @"|^(?<t>.{2,24}?)\s*是不是\s*在?\s*第\s*(?<n>" + Number + @")\s*(?:教学)?周(?:考|交|讲|上|开始|截止|进行)?(?:的)?$"),
        WhenEn = Words(@"^when\s*(?:['’]?s|\s+is|\s+are|\s+was|\s+will|\s+does|\s+do|\s+must|\s+should|\s+can|\s+shall)?\s+(?:(?:we|i)\s+(?:have\s+(?:to\s+)?|need\s+to\s+|must\s+)?(?:do|cover|learn|study|take|sit|hand\s+in|submit|turn\s+in)?\s*|(?:they\s+|the\s+(?:course|class|lecturer)\s+)?(?:cover|teach|discuss|do)\s+)?(?:the\s+|my\s+|our\s+|that\s+)?(?<t>[^?]{2,40}?)(?:\s+(?:due|held|on|starts?|begins?|be|take\s+place|happen(?:ing)?|scheduled|taught|covered|out))*$"),
        WeekSaid = Words(@"^(?:which|what)\s+week\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{2,40}?)\s+(?:is|are|was|will\s+be|takes\s+place|falls)(?:\s+(?:in|on|held|due))*$|^第\s*几\s*(?:教学)?周(?:讲|上|学|教|考|交|有|做|开始讲)(?:的是)?(?<t>.{2,20}?)(?:的)?$|^哪一?周(?:讲|上|学|教|考|交|有|做|开始讲)(?<t>.{2,20}?)(?:的)?$"),
        WhenZh = Words(@"^(?<t>.{2,20}?)\s*(?:是|在|要|得|会|定在?|安排在?|需要)*\s*(?:什么时候|啥时候|何时|哪一?天|几[号日]|周几|星期几|礼拜几|几点)(?:要|得)?(?:考|交|讲|上|开始|截止|进行|举行|到期)*(?:的)?$|^(?:什么时候|啥时候|何时|哪一?天)(?:要|得|会)?(?:考|交|讲|上|开始|做)(?<t>.{2,20}?)$"),
        ShareAsks = Words(@"^(?:how\s+much|what\s+percent(?:age)?|how\s+many\s+(?:marks|points|percent))\s+(?:is|are|does|do|of\s+the\s+(?:grade|mark|total)\s+is)\s+(?!(?:i|we|you|they|he|she|people)\b)(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)(?:\s+(?:worth|count(?:\s+for)?|carry|weigh))?$|^(?!(?:how|what|when|which|is|are|does|do|if)\b)(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)\s+(?:is\s+|are\s+)?(?:worth\s+|counts?\s+(?:for\s+)?|carr(?:y|ies)\s+)?(?:how\s+much|how\s+many\s+(?:marks|points|percent)|what\s+percent(?:age)?)(?:\s+(?:worth|marks))?$|^what(?:['’]?s|\s+is|\s+are|\s+does|\s+do)\s+(?:the\s+|my\s+|our\s+)?(?<t>it|that|[^?]{3,40}?)\s+(?:worth|count\s+for|weigh)$|^how\s+(?:much|many\s+marks)\s+(?:is|does)\s+(?<t>it|that)\s+(?:worth|count(?:\s+for)?|carry)$|^what(?:['’]?s|\s+is)\s+the\s+(?:weight(?:age|ing)?|share|percent(?:age)?)\s+(?:of|for)\s+(?:the\s+|my\s+|our\s+)?(?<t>[^?]{3,40}?)$|^how\s+many\s+(?:marks|points)\s+(?:for|in)\s+(?:the\s+)?(?<t>[^?]{3,40}?)$|^(?!.*(?:我|考了|得了|拿了|扣|占))(?<t>.{2,12}?)\s*的?(?:满分|值|算|有|是)?(?:是|有)?(?:多少|几)分$|^(?<t>[A-Za-z][A-Za-z0-9 \-]{1,38}?|.{2,16}?)\s*的?(?:各自?|分别|都)*(?:占比|比重|分值|占)(?:是|了|总(?:评|分)的?)?(?:多少|几分|百分之几|多大|几成)?(?:分|%)?$"),
        SaysDue = Words(@"交|截止|到期|ddl|\b(?:due|hand(?:ed)?\s+in|submit(?:ted)?|submission|turn\s+in|deadline)\b"),
        Tail = Words(@"(?:来着|的?(?:呀|啊|呢|哦))+$|\s+(?:again|please|exactly)$"),
        Pronoun = Words(@"^(?:it|that|this|they|them|one|它|这个|那个|这|那|他|她)$");

    public static bool MayAsk(string? message) => (message ?? string.Empty).Length is > 3 and < 140 && !message!.Contains('\n') && May.IsMatch(message);

    // "in the ABC123 test": the words in front belong to the test, not to the course
    private const string AfterCourse = @"(?!\s+(?:(?:class\s+)?tests?|exams?|examinations?|quiz(?:zes)?|mid\S*|finals?|assignments?|homework|reports?|labs?|projects?|presentations?|lectures?|timetable|schedule)\b)";

    /// <summary>The question without the names of its course: "When is Test 1 of ABC123?", 「数据库原理的范式是第几周讲的」.</summary>
    public static string Without(string question, IEnumerable<string> courses)
    {
        // "how are ABC131 and ABC333 graded?": two names with "and" between them stand for one
        var all = string.Join('|', courses.Where(c => c.Trim().Length > 1).OrderByDescending(c => c.Length).Select(c => Regex.Escape(c.Trim())));
        if (all.Contains('|')) question = Regex.Replace(question, $@"(?<a>{all})(?:\s*(?:,|，|、|和|跟|与|&|\band\b|\bor\b)\s*(?:{all})(?![A-Za-z0-9]))+", "${a}", Plain);
        foreach (var name in courses.Where(c => c.Trim().Length > 1).OrderByDescending(c => c.Length))
        {
            var form = Regex.Escape(name.Trim()).Replace(@"\ ", @"\s+");
            question = name.Any(SearchTerms.IsCjk) ? Regex.Replace(question, form + @"\s*(?:这门)?(?:课程?)?\s*(?:里|中)?的?", " ", Plain)
                : Regex.Replace(question, $@"\s*(?:\b(?:of|in|for|from|on)\s+(?:the\s+|my\s+|our\s+)?(?={form}(?![A-Za-z0-9]){AfterCourse}))?(?<![A-Za-z0-9]){form}(?![A-Za-z0-9])(?:\s+(?:course|class|module|subject)\b)?(?:['’]s)?\s*(?:这门)?(?:课程?)?\s*(?:里|中)?的?\s*", " ", Plain);
        }

        return Regex.Replace(question, @"\s+", " ").Trim(' ', '，', ',', '、', '：', ':');
    }

    /// <summary>What the question asks of a plan; null when it asks nothing plain. The names of the course are out of it already.</summary>
    public static Asked? Read(string question)
    {
        var said = Tail.Replace(Lead.Replace(question.Trim().TrimEnd('?', '？', '。', '.', '!', '！', '~', ' '), string.Empty), string.Empty).Trim();
        if (said.Length < 3) return null;
        if (LateSaid.IsMatch(said) && !Regex.IsMatch(said, "^[把将]") && (!PersonLate.IsMatch(said) || WorkLate.IsMatch(said)) && (LateAsks.IsMatch(said) || said.Length < 14)) return new Asked(Want.Late, WorkNamed.Match(said).Value.Trim());
        if (AsksAll(said)) return new Asked(Want.All, string.Empty);
        if (AsksCredits(said)) return new Asked(Want.Credits, string.Empty);
        if (ReadClaim(said) is { } claimed) return claimed;
        if (ReadTogether(said) is { } several) return several;
        // "when is it and how much is it worth": two things, read by the clauses
        if (PlanClause.Pieces(said).Count != 1) return null;
        if (CoversEn.Match(said) is { Success: true } en && IsTest(en.Groups["t"].Value)) return new Asked(Want.Covers, Tidy(en.Groups["t"].Value));
        if (CoversZh.Match(said) is { Success: true } zh && IsTest(zh.Groups["t"].Value)) return new Asked(Want.Covers, Tidy(zh.Groups["t"].Value));
        foreach (var form in new[] { CoversItEn, CoversItZh })
            if (form.Match(said) is { Success: true } of && IsTest(of.Groups["t"].Value) && !IsTest(of.Groups["x"].Value) && Tidy(of.Groups["x"].Value) is { Length: > 1 } what && !Regex.IsMatch(what, @"^week|第.{1,3}周|什么|哪|开卷|闭卷|线上|线下|机考|笔试|口试|难|open[\s-]*book|closed?[\s-]*book|\b(?:online|hard|difficult|easy|long|cumulative|compulsory)\b", Plain)) return new Asked(Want.CoversIt, Tidy(of.Groups["t"].Value)) { Of = what };
        // "do we have a test in week 8", "is there a quiz in week 14": the line of that week says it (12-28)
        if (AnyTestIn.Match(said) is { Success: true } anyTest && NumberOf(anyTest.Groups["n"].Value) is { } ofWeek) return new Asked(Want.Contents, string.Empty) { Week = ofWeek };
        foreach (var form in new[] { InWeekEn, InWeekZh })
            if (form.Match(said) is { Success: true } yes && NumberOf(yes.Groups["n"].Value) is { } n) return new Asked(Want.InWeek, Tidy(yes.Groups["t"].Value)) { Week = n, Due = SaysDue.IsMatch(said) };
        if (WeekAsked.WeekOf(said) is { } week) return new Asked(Want.Contents, string.Empty) { Week = week };
        if (WeekSaid.Match(said) is { Success: true } indirect && Tidy(indirect.Groups["t"].Value) is { Length: > 1 } named && !Pronoun.IsMatch(named)) return new Asked(Want.Week, named) { Due = SaysDue.IsMatch(said) };
        if (WeekAsked.Topic(said) is { } topic) return new Asked(Want.Week, Tidy(topic)) { Due = SaysDue.IsMatch(said) };
        if (ShareAsks.Match(said) is { Success: true } share && Tidy(share.Groups["t"].Value) is { Length: > 1 } part) return new Asked(Want.Share, part);
        foreach (var form in new[] { WhenEn, WhenZh })
            if (form.Match(said) is { Success: true } when && Tidy(when.Groups["t"].Value) is { Length: > 1 } thing && !NoThing.IsMatch(thing)) return new Asked(Want.Week, thing) { Due = SaysDue.IsMatch(said), OnlyWhen = true };
        return null;
    }

    private static readonly Regex
        MoreCovers = Words(@"^(?:那么?|and\s+|so\s+)*(?:它|这个|这次)?(?:要|会|都|主要)*(?:考|测)(?:的是)?(?:什么|啥|哪些|哪几?周|哪几[讲章课])(?:的?内容)?(?:的)?$|^(?:那么?)?(?:它的?|考试的?)?范围(?:是|有)?(?:什么|啥|哪些|哪里)?$|^(?:and\s+|so\s+)*what(?:['’]?s|\s+is)\s+(?:the\s+scope|(?:covered|tested)(?:\s+in\s+it)?|(?:in|on)\s+it)$|^(?:and\s+|so\s+)*what\s+(?:does|will)\s+(?:it|that)\s+(?:cover|include)$"),
        MoreShare = Words(@"^(?:那么?)?(?:它|这个)?(?:要|会)?(?:占|值)(?:总评|总分)?(?:多少|几)(?:分|%|％)?$|^(?:and\s+|so\s+)*how\s+(?:much|many\s+marks)(?:\s+(?:is|does|are)\s+(?:it|that)(?:\s+(?:worth|count(?:\s+for)?|carry))?)?$|^(?:and\s+|so\s+)*what(?:['’]?s|\s+is|\s+does)\s+(?:it|that)\s+(?:worth|count\s+for|weigh)$|^(?:and\s+|so\s+)*what(?:['’]?s|\s+is)\s+(?:the|its)\s+(?:weight(?:age|ing)?|share)(?:\s+of\s+(?:it|that))?$|^(?:and\s+|so\s+)*what\s+percent(?:age)?(?:\s+is\s+(?:it|that)(?:\s+worth)?)?$"),
        MoreWeek = Words(@"^(?:那么?|又|还有)?(?:到底|究竟|具体)?(?:它|这个|考试)?(?:到底|究竟|具体)?(?:是|在|安排在|定在)*(?:第几周|哪一?周|什么时候|啥时候|何时|哪一?天|几[号日]|周几|星期几|几点)(?:考|交|讲|截止|开始)?(?:的)?$|^(?:and\s+|so\s+)*(?:when|(?:in\s+|on\s+)?(?:which|what)\s+(?:week|day|date))(?:(?:['’]?s|\s+is)\s+(?:it|that))?(?:\s+due)?$"),
        MoreThatWeek = Words(@"^(?:那么?|所以)?(?:那|这|同)一?个?周(?:我们)?(?:还|都|主要|要)*(?:讲|有|上|学|教|交|考)(?:的是)?(?:别的)?(?:什么|啥|哪些)(?:别的)?(?:内容|课)?$|^(?:and\s+|so\s+)*what\s*(?:else\s*)?(?:['’]s|\s+is|\s+do\s+we\s+(?:cover|do|have|learn))?\s*(?:due\s+|covered\s+|on\s+)?(?:in\s+)?(?:that|the\s+same)\s+week$"),
        MoreOf = Words(@"^(?:那么?|and|then|so|what\s+about|how\s+about|还有)[\s，,]*(?:the\s+|my\s+)?(?<t>[^，,?]{2,24}?)(?:呢|的呢)?$|^(?<t>[^，,?]{2,12}?)(?:的)?呢$");

    /// <summary>A short question right after an answer from a plan: 「考什么」, 「占多少」, 「那作业二呢」, "what else is in that week"; null for anything else.</summary>
    public static Asked? Next(string message, Asked before)
    {
        var said = message.Trim().TrimEnd('?', '？', '。', '.', '!', '！', '~', ' ');
        if (said.Length is < 2 or > 48) return null;
        if (MoreThatWeek.IsMatch(said)) return before.Week is { } week ? new Asked(Want.Contents, before.Thing) { Week = week } : null;
        // "and the project?" after two days late: put together with what was asked before (StudyTurn.After), not "when is the project"
        if (before.What == Want.Late && MoreOf.IsMatch(said) && !MoreWeek.IsMatch(said) && !MoreShare.IsMatch(said) && !MoreCovers.IsMatch(said)) return null;
        if (MoreOf.Match(said) is { Success: true } of && WholeKind(Tidy(of.Groups["t"].Value))) return before with { Thing = Tidy(of.Groups["t"].Value), Week = null, Of = string.Empty, What = before.What is Want.Week or Want.Covers or Want.Share ? before.What : Want.Week };
        said = said.TrimEnd('呢');
        if (before.Thing.Length < 2) return null;
        return MoreCovers.IsMatch(said) && IsTest(before.Thing) ? new Asked(Want.Covers, before.Thing) : MoreShare.IsMatch(said) ? new Asked(Want.Share, before.Thing) : MoreWeek.IsMatch(said) ? new Asked(Want.Week, before.Thing) { OnlyWhen = !Regex.IsMatch(said, "周(?!几)|week", Plain) } : null;
    }

    /// <summary>"quiz 2", 作业二, 期末考试: a piece of work or a test, and no other word.</summary>
    private static bool WholeKind(string thing)
    {
        var even = Regex.Replace(Even(thing), @"\d+$", string.Empty).Trim();
        return Kinds.Any(k => k.En.Contains(even) || k.Zh.Contains(even));
    }

    public static bool IsKind(string thing) => WholeKind(thing);

    /// <summary>The one test or piece of work a sentence speaks of ("is the final open book?", 「小测二可以带计算器吗」); null for none or several.</summary>
    public static string? KindIn(string sentence)
    {
        var said = Even(sentence);
        var names = Kinds.SelectMany(k => k.En.Concat(k.Zh)).Distinct().OrderByDescending(n => n.Length).ToList();
        var found = new List<string>();
        foreach (var name in names)
        {
            var form = name.Any(SearchTerms.IsCjk) ? Regex.Escape(name) + @"\d{0,2}" : @"\b" + Regex.Escape(name) + @"\d{0,2}\b";
            foreach (Match m in Regex.Matches(said, form, Plain)) found.Add(m.Value);
            said = Regex.Replace(said, form, " ", Plain);
        }

        return found.Distinct().ToList() is [var one] ? Regex.Replace(one, @"(?<=[a-z])(?=\d)", " ") : null;
    }

    /// <summary>Whether a thing has its number: "Test 1", 第一次测验.</summary>
    public static bool Numbered(string thing) => Regex.IsMatch(Even(thing), @"[a-z\u4e00-\u9fff]\d{1,2}$") && WholeKind(thing);

    private static readonly Regex NoThing = Words(@"^(?:i|we|you|he|she|they|people|someone|.*\b(?:free|busy|available|open|close[sd]?|arrive|leave)\b.*|我.*|你.*|他.*|她.*|.*(?:有空|有时间|放假|开门|关门))$"),
        WorkNamed = Words(@"实验报告|作业|报告|论文|项目|\b(?:lab\s+reports?|assignments?(?:\s+\d(?!\s*days?\b))?|homework|reports?|essays?|projects?)\b");

    private static bool IsTest(string thing) => Regex.IsMatch(thing, thing.Any(SearchTerms.IsCjk) ? TestsZh + @"|(?<![A-Za-z])" + TestsEn : @"\b" + TestsEn + @"\b", Plain) || Pronoun.IsMatch(thing.Trim());

    public static bool IsPronoun(string thing) => Pronoun.IsMatch(thing.Trim());

    private static string Tidy(string thing) => Regex.Replace(thing.Trim(), @"^(?:(?:the|my|our|a|an|this|that)\s+|那个|这个|我们的?|我的)|\s*的$|\s+(?:due|held)$", string.Empty, Plain).Trim(' ', '，', ',', '"', '“', '”', '「', '」');

    // names ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly (string[] En, string[] Zh)[] Kinds =
    [
        (["test", "class test"], ["测验", "测试", "小测"]), (["quiz"], ["小测", "小测验", "测验", "小考", "随堂测", "随堂测验", "随堂小测"]), (["midterm", "midterm test", "midterm exam", "mid-semester test"], ["期中", "期中考试", "期中小测", "期中测验"]),
        (["final exam", "final examination", "final"], ["期末考试", "期末"]), (["assignment", "homework", "hw"], ["作业", "大作业", "功课"]), (["lab report", "lab", "practical", "lab work", "laboratory", "laboratory work"], ["实验报告", "实验"]),
        (["group project", "project"], ["小组项目", "课程项目", "项目", "小组作业"]), (["group presentation", "presentation"], ["小组汇报", "汇报", "展示", "小组展示", "课堂展示", "演讲", "小组演讲", "课堂演讲", "口头报告", "口头汇报"]), (["exam", "examination"], ["考试"]),
        (["attendance"], ["考勤", "出勤", "到课", "出席", "出席率", "出勤率"]), (["coursework", "course work", "continuous assessment"], ["平时成绩", "平时", "平时分"]), (["participation", "class participation"], ["课堂表现", "课堂参与"]), (["essay", "paper", "term paper"], ["论文", "小论文"]),
    ];

    private static readonly string[] Ordinals = ["", "first", "second", "third", "fourth", "fifth", "sixth"];

    /// <summary>One way of writing it: small letters, "test 1" and "first test" as test1, 第一次测验 and 测验一 as 测验1, "mid-term" as midterm.</summary>
    internal static string Even(string text)
    {
        var t = Regex.Replace(LocalMalay.InEnglish(text.ToLowerInvariant()), @"\bmid[\s-]*(?:terms?\b|sem(?:ester)?\b(?=\s+(?:class\s+)?(?:tests?|exams?|examinations?|quiz|assessments?)\b))", "midterm");
        for (var i = 1; i < Ordinals.Length; i++) t = Regex.Replace(t, $@"\b(?:{Ordinals[i]}|{i}(?:st|nd|rd|th))\s+(class\s+test|test|quiz|assignment|homework|lab\s+report|lab|project|presentation|midterm|exam)\b", $"$1 {i}");
        t = Regex.Replace(t, @"第\s*(?<n>" + Number + @")\s*[次个份回]\s*的?\s*(?<k>小测验|小测|测验|测试|考试|作业|实验报告|实验|报告|项目|汇报)", m => m.Groups["k"].Value + NumberOf(m.Groups["n"].Value)?.ToString(CultureInfo.InvariantCulture));
        t = Regex.Replace(t, @"(?<k>小测验|小测|测验|测试|考试|作业|实验报告|实验|报告|项目|汇报)\s*(?<n>\d{1,2}|[一二三四五六七八九十]{1,2})(?![\d%％分周月日号天年次个.])", m => m.Groups["k"].Value + NumberOf(m.Groups["n"].Value)?.ToString(CultureInfo.InvariantCulture));
        t = Regex.Replace(t, "(?<=[\u4e00-\u9fff])与(?=[\u4e00-\u9fff])", "和");   // 「计划和决策」 of 「第5周 计划与决策」
        return Regex.Replace(Regex.Replace(t, @"\b(test|quiz|assignment|homework|hw|report|lab|project|presentation|midterm|exam)\s*(?:no\.?\s*|#\s*)?(\d{1,2})\b(?!\s*(?:%|％|marks|points))", "$1$2"), @"\s+", " ").Trim();
    }

    /// <summary>The names a thing may have in a plan, nearest first: as it was said, then the same in other words and in the other language, always with its number.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> NamesOf(string thing)
    {
        var own = Even(thing);
        var number = Regex.Match(own, @"(?<=[a-z\u4e00-\u9fff])\d{1,2}$").Value;
        var bare = own[..(own.Length - number.Length)].Trim();
        var groups = new List<IReadOnlyList<string>> { new[] { own } };
        var one = Regex.Replace(bare, @"(?<=[a-z]{3})(?:zes|s)$", string.Empty);
        foreach (var (en, zh) in Kinds)
        {
            if (!en.Contains(one) && !en.Contains(bare) && !zh.Contains(bare)) continue;
            var (first, second) = bare.Any(SearchTerms.IsCjk) ? (zh, en) : (en, zh);
            groups.Add(first.Select(k => k + number).ToList());
            groups.Add(second.Select(k => k + number).ToList());
        }

        // "test 2" is no other thing of that kind; "class diagrams", 「死锁」 are what a week is about
        if (number.Length == 0 && groups.Count == 1)
        {
            groups.Add(StudyGlossary.SayingsOf(thing).Select(Even).ToList());
            if (bare.Any(SearchTerms.IsCjk) && Regex.Replace(bare, "(?:的(?:内容|部分)|算法|模型|技术|概念|考试|测验|小测)$", string.Empty) is { Length: > 1 } less && less != bare) groups.Add([less]);
        }

        return groups;
    }

    /// <summary>Something that is marked in a course: 「实验报告」, "the presentation". "how much is the textbook?" is no question about marks.</summary>
    public static bool IsCourseWork(string thing) => IsKind(thing) || Regex.IsMatch(thing.Trim(), @"\b(?:reports?|presentations?|projects?|participation|attendance|quiz(?:zes)?|tests?|exams?|finals?|mid-?terms?|essays?|papers?|assignments?|homework|labs?|practicals?|tutorials?|portfolios?|posters?|thesis|viva|discussions?|coursework|reflections?|journals?|case\s+stud(?:y|ies)|demos?|demonstrations?|proposals?|interviews?|peer\s+reviews?)$|(?:报告|展示|演讲|汇报|参与度?|表现|出勤|考勤|小测|测验|考试|期中|期末|论文|作业|项目|实验|设计|讨论|平时分?|答辩|海报|作品|提案|日志|互评)$", Plain);

    /// <summary>The text has the thing itself, or a word of it: only when neither stands anywhere is it said that the plan has no line for it.</summary>
    public static bool Mentions(string text, string thing)
    {
        if (NamesOf(thing).Any(g => g.Any(n => Has(text, n)))) return true;
        var bare = Regex.Replace(thing, @"\d+|第?[一二三四五六七八九十]+[次份个]?", " ");
        if (Regex.Matches(bare, "[A-Za-z]{3,}").Any(w => w.Value.ToLowerInvariant() is not ("the" or "for" or "and" or "our" or "your" or "his") && Regex.IsMatch(text, $@"\b{Regex.Escape(w.Value.TrimEnd('s'))}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))) return true;
        var own = new string([.. bare.Where(SearchTerms.IsCjk)]);
        return Enumerable.Range(0, Math.Max(0, own.Length - 1)).Any(i => text.Contains(own.Substring(i, 2), StringComparison.Ordinal));
    }

    public static bool Has(string text, string name)
    {
        if (name.Trim().Length == 0) return false;   // "is it still worth 50%?" three turns after the plan was talked of ended the chat with an error (12-25)
        var t = Even(text);
        if (name.Any(SearchTerms.IsCjk))
        {
            // 「作业二 25%」 is 作业2 and its share, not 作业225 (walk of 029887b1, 12-25)
            var (whole, own) = (Regex.Replace(t, @"(?<!\d)\s+|\s+(?!\d)", string.Empty), name.Replace(" ", string.Empty));
            for (var at = whole.IndexOf(own, StringComparison.Ordinal); at >= 0; at = whole.IndexOf(own, at + 1, StringComparison.Ordinal))
                if (!char.IsAsciiDigit(own[^1]) || at + own.Length >= whole.Length || !char.IsAsciiDigit(whole[at + own.Length])) return true;
            return false;
        }


        var ends = char.IsAsciiDigit(name[^1]) ? @"(?!\d)" : @"(?:s|es|zes)?(?![a-z])";
        return Regex.IsMatch(t, @"(?<![a-z0-9])" + Regex.Escape(name.TrimEnd('s')).Replace(@"\ ", @"[\s-]+") + ends, Plain);
    }

    // rows -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The rows of the plan that name the thing and give its week, by the nearest name that has any.</summary>
    public static IReadOnlyList<WeekAsked.Line> WeeksOf(Asked asked, IReadOnlyList<KnowledgeHit> pages)
    {
        var rows = WeekAsked.RowsOf(pages);
        foreach (var names in NamesOf(asked.Thing))
        {
            var found = rows.Where(r => names.Any(n => Has(WeekAsked.OfItself(r.Text), n))).ToList();
            if (found.Count == 0) continue;
            // 「作业一布置」 in week 2 and 「作业一截止」 in week 6; "Design review and group project" and "group project due Week 12"
            // "which weeks have a quiz": the mid-term test is none
            if (found.Count > 1 && Regex.IsMatch(asked.Thing, @"^(?:quiz(?:zes)?|小测验?)$", Plain) && found.Where(r => Regex.IsMatch(r.Text, @"\bquiz|小测", Plain)).ToList() is { Count: > 0 } quizzes) found = quizzes;
            if (asked.Due && found.Count > 1 && found.Where(r => SaysDue.IsMatch(r.Text)).ToList() is { Count: > 0 } due) found = due;
            return found;
        }

        // "when exactly is assignment 1 due", and the plan has one assignment, without a number (12-28)
        return Regex.Match(Even(asked.Thing), @"^(?<k>.*[^\d\s])\s*1$") is { Success: true } first && first.Groups["k"].Value is { Length: > 1 } bare && !rows.Any(r => Regex.IsMatch(Even(r.Text), Regex.Escape(bare) + @"\s*\d"))
            && WeeksOf(asked with { Thing = bare }, pages) is { Count: 1 } only ? only : [];
    }

    /// <summary>The lines of the plan with the thing in them, whether they give a week or not.</summary>
    public static IReadOnlyList<(string Text, KnowledgeHit Hit)> LinesOf(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var lines = pages.SelectMany(h => WeekAsked.Lines(h).Select(l => (Text: l, Hit: h))).ToList();
        foreach (var names in NamesOf(thing))
            if (lines.Where(l => names.Any(n => Has(l.Text, n))).DistinctBy(l => l.Text).ToList() is { Count: > 0 } found) return found;
        return [];
    }

    private static readonly Regex ScopeSaid = Words(@"cover(?:s|ing|ed)?|\bscope\b|\binclud(?:es?|ing)\b|范围|覆盖|涵盖|包括|包含|考(?=\s*第)|\b(?:chapters?|lectures?|topics?)\s+\d"),
        Percent = Words(@"\d{1,3}(?:\.\d)?\s*(?:[%％]|分(?!钟)|marks?\b|points?\b)");

    /// <summary>The line that says what a test is about, the weeks in it, and the rows of the schedule for these weeks. <c>Line</c> without a scope: the plan has the test, and does not say.</summary>
    public static (string Line, KnowledgeHit Hit, bool Scope, string Weeks, IReadOnlyList<string> Rows)? CoveredBy(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var lines = LinesOf(thing, pages);
        if (lines.Count == 0) return null;
        var (text, hit) = lines.FirstOrDefault(l => ScopeSaid.IsMatch(l.Text)) is { Text: not null } said ? said : lines[0];
        if (lines.FirstOrDefault(l => WeekAsked.AboutWeeks(l.Text) is not null) is { Text: not null } withWeeks) (text, hit) = withWeeks;
        if (!ScopeSaid.IsMatch(text) && WeekAsked.AboutWeeks(text) is null) return (text, hit, false, string.Empty, []);
        if (WeekAsked.AboutWeeks(text) is not var (from, to, words)) return (text, hit, true, string.Empty, []);
        var rows = WeekAsked.RowsOf(pages).Where(r => WeekAsked.OpensWithWeek(r.Text) && r.Text != text && r.Week <= to && (r.Until ?? r.Week) >= from).Select(r => r.Text).Distinct().Take(12).ToList();
        return (text, hit, true, words, rows);
    }

    private static readonly Regex SeveralShares = new(@"[%％][^（()）%％]*?[,，、;；/][^（()）%％]*?\d\s*[%％]", RegexOptions.CultureInvariant);

    /// <summary>The one line that gives the share of the thing in the mark.</summary>
    public static (string Share, string Line, KnowledgeHit Hit)? ShareOf(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var lines = LinesOf(thing, pages);
        var with = lines.Where(l => Percent.IsMatch(l.Text) && !LateSaid.IsMatch(l.Text)).ToList();
        // the row of the table, and "Attendance below 80% bars you from the final" beside it
        if (with.Count > 1 && with.Where(l => l.Text.Length < 70 && RowOfShare.IsMatch(l.Text)).ToList() is [var row]) with = [row];
        if (with is [var one])
        {
            if (ShareIn(one.Text, thing) is { } its) return (its, one.Text, one.Hit);
            // 「考核：小测一 5%，小测二 5%，……，期末考试 50%」 on one line: 小测 is two of them, and the last number is another part's (12-28)
            if (SeveralShares.IsMatch(one.Text)) return null;
            return (Percent.Matches(one.Text)[^1].Value.Trim(), one.Text, one.Hit);
        }

        if (with.Count > 0) return null;
        // "Component | Marks" and under it "Test 2 20"
        // "Week 6 Quiz 1" under it is a row of the weeks, and its 1 is no mark (12-25)
        foreach (var line in lines.Where(l => l.Text.Length < 60 && BareNumber.IsMatch(l.Text) && !WeekAsked.OpensWithWeek(l.Text) && !NamesOf(thing).Any(g => g.Any(n => char.IsAsciiDigit(n[^1]) && Even(l.Text).EndsWith(n, StringComparison.Ordinal)))))
            if (WeekAsked.Lines(line.Hit).TakeWhile(l => l != line.Text).LastOrDefault(l => MarksHead.IsMatch(l)) is { } head)
                return (BareNumber.Match(line.Text).Groups["n"].Value + (Regex.IsMatch(head, "[%％]|percent|百分", Plain) ? "%" : Regex.IsMatch(head, @"\bmarks?|\bpoints?|分", Plain) ? PromptLanguage.A(" 分", " marks", " markah") : string.Empty), $"{head}: {line.Text}", line.Hit);
        return null;
    }

    /// <summary>
    /// "Quiz 2", and the plan gives one share for all the quizzes ("Quizzes 10%"). Told it was "The materials do not say the rest", and it stood there (walk of 029887b1 with real course
    /// outlines, 12-25). The number comes first; how many of them the plan names, and what each would be if they counted the same, stands behind it as a sum of the program's own.
    /// </summary>
    public static (string Text, KnowledgeHit Hit)? ShareOfKind(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var whole = thing.Trim();
        if (!Numbered(whole) || Regex.Replace(whole, @"^第[一二三四五六七八九十\d]+次的?|\s*(?:\d{1,2}|[一二三四五六七八九十]{1,2})$", string.Empty, Plain).Trim() is not { Length: > 1 } kind || kind == whole) return null;
        if (ShareOf(kind, pages) is not var (share, line, hit) || OneOfThem.IsMatch(line)) return null;
        var said = line.TrimEnd('.', '。');
        // 「小测（2 次，每次 5%）」, "Quizzes (2 x 5%)": what one counts is said
        if (EachOne.Match(line) is { Success: true } each)
            return (PromptLanguage.A($"{each.Groups["v"].Value.Trim()}。资料里写的是「{said}」。", $"{each.Groups["v"].Value.Trim()}. The material says: \"{said}\".", $"{each.Groups["v"].Value.Trim()}. Bahan menyatakan: \"{said}\"."), hit);
        var named = Enumerable.Range(1, 12).TakeWhile(n => LinesOf(kind + " " + n.ToString(CultureInfo.InvariantCulture), pages).Count > 0).Count();
        var told = HowMany.Match(line) is { Success: true } count && int.TryParse(count.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var many) ? many : 0;
        var parts = told > 0 && named > 0 && told != named ? 0 : Math.Max(told, named);
        var number = Regex.Match(share, @"\d{1,3}(?:\.\d+)?").Value;
        var one = parts > 1 && double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var all) ? Math.Round(all / parts, 1).ToString("0.#", CultureInfo.InvariantCulture) + share[(share.IndexOf(number, StringComparison.Ordinal) + number.Length)..] : string.Empty;
        var kinds = Regex.IsMatch(kind, "z$", Plain) ? kind + "zes" : Regex.IsMatch(kind, "(?:s|work)$", Plain) ? kind : kind + "s";
        return (PromptLanguage.A($"{kind}一共占 {share}，「{whole}」算在里面。资料里没有写每一次各占多少" + (one.Length > 0 ? $"；{parts} 次平均分的话，每次 {one}。这是算出来的，以老师说的为准。" : "。") + $"资料里写的是「{said}」。",
            $"All the {kinds.ToLowerInvariant()} together count {share}, and \"{whole}\" is one of them. The material does not say how much each one counts." + (one.Length > 0 ? $" If all {parts} count the same, each is {one}. That is only a sum: go by what your lecturer says." : string.Empty) + $" The material says: \"{said}\".",
            $"Semua {LocalMalay.Named(kind).ToLowerInvariant()} membawa {share} secara keseluruhan, dan \"{LocalMalay.Named(whole)}\" ialah salah satu daripadanya. Bahan tidak menyatakan peratusan setiap satu." + (one.Length > 0 ? $" Jika {parts} semuanya sama nilainya, setiap satu ialah {one}. Ini kiraan sahaja: ikut apa yang dikatakan pensyarah anda." : string.Empty) + $" Bahan menyatakan: \"{said}\"."), hit);
    }

    // 「每次 5%」, "5% each", "2 x 5%"
    private static readonly Regex EachOne = Words(@"每(?:一)?(?:次|个|份|篇|项)\s*(?:各?占)?\s*(?<v>\d{1,3}(?:\.\d+)?\s*(?:[%％]|分))|\d\s*[x×*]\s*(?<v>\d{1,3}(?:\.\d+)?\s*(?:[%％]|marks?\b|points?\b))|(?<v>\d{1,3}(?:\.\d+)?\s*(?:[%％]|marks?|points?))\s*(?:each|per\s+(?:quiz|test|assignment|report))\b"),
        HowMany = Words(@"[（(]\s*(?<n>\d{1,2})\s*(?:次|个|份|篇|项)?\s*[)）]|共?\s*(?<n>\d{1,2})\s*[次份篇]");

    /// <summary>The share that belongs to the thing in a line that lists several: "Quizzes 10%, assignments 30%, final 60%", "10% quizzes; 30% assignments".</summary>
    private static string? ShareIn(string line, string thing)
    {
        var all = Percent.Matches(line);
        if (all.Count < 2) return null;
        var names = NamesOf(thing);
        string? Of(IEnumerable<string> parts)
        {
            foreach (var group in names)
                if (parts.Where(p => Percent.IsMatch(p) && group.Any(n => Has(p, n))).ToList() is [var its]) return Percent.Matches(its)[^1].Value.Trim();
            return null;
        }

        // 「平时成绩 20%（考勤 5%，作业 15%）」: the share of the whole stands outside the brackets, those in them are of its parts (12-25: 平时成绩 was told as 5%)
        foreach (var group in names)
            if (PartsOf(AfterHead(line)).Where(p => group.Any(n => Has(p.Name, n))).ToList() is [var whole]) return whole.Share;
        if (Of(Regex.Split(line, @"[,，;；、•·|/()（）]", Plain)) is { } inside) return inside;
        if (Of(Regex.Split(line, @"[,，;；、•·|/]|\s+(?:and|plus|dan)\s+|\+|(?<=[%％])\s*和", Plain)) is { } found) return found;
        // no mark between them: each share ends its piece, or opens it
        var opens = Regex.IsMatch(line, @"^(?:[^:：]{1,20}[:：])?\s*\d{1,3}(?:\.\d+)?\s*[%％]", Plain);
        var cuts = opens ? all.Select(m => m.Index).Append(line.Length).ToList() : all.Select(m => m.Index + m.Length).Prepend(0).ToList();
        return Of(cuts.Zip(cuts.Skip(1), (a, b) => line[a..b]));
    }

    // "Assignment 1 15%" is the share of that one
    private static readonly Regex OneOfThem = Words(@"(?:quiz|test|assignment|lab\s+report|report|exam|project|homework|小测|测验|测试|作业|报告|考试|项目)\s*(?:\d{1,2}|[一二三四五六七八九十])(?!\s*(?:[%％次个份分\d]|marks?\b|points?\b))");

    private static readonly Regex RowOfShare = Words(@"(?:[%％]|分|\bmarks?|\bpoints?)\s*$"), BareNumber = Words(@"(?<=\s)(?<n>\d{1,3})\s*$"),
        MarksHead = Words(@"^(?=.{4,60}$)(?!.*\d)(?:.*\b(?:component|assessment|item|task|part|type|activity)s?\b.*\b(?:marks?|points?|weight(?:age|ing)?|percent(?:age)?|share)\b|.*(?:项目|方式|考核|内容|类型).*(?:分值|分数|占比|比重|比例|权重)).*$");

    /// <summary>What the plan says of work handed in late: the sentences with it.</summary>
    public static IReadOnlyList<(string Text, KnowledgeHit Hit)> LateRules(IReadOnlyList<KnowledgeHit> pages)
    {
        var found = new List<(string Text, KnowledgeHit Hit)>();
        foreach (var hit in pages)
        {
            var before = false;
            foreach (var line in WeekAsked.Lines(hit))
            {
                before = LateSaid.IsMatch(line) || Regex.IsMatch(line, "每?(?:晚|迟)交?一?天", Plain) || before && LateLimit.IsMatch(line);   // "Nothing is accepted after 3 days." goes with the sentence before it
                if (before && found.All(f => f.Text != line)) found.Add((line, hit));
            }
        }

        return found.Take(4).ToList();
    }

    private static readonly Regex LateLimit = Words(@"\b(?:accepted|marked)\b|\bafter\s+(?:\d+|\w+)\s+(?:days?|hours?|weeks?)\b|\bzero\b|超过.{1,4}天|不收|零分|不接受");

    /// <summary>Two things about work handed in late in one question: 「实验报告晚交五天还收不收，数据库作业呢」, 「数据库作业占几分啊，晚一天交扣不扣」.</summary>
    public static bool LateAndMore(string question) => PlanClause.Pieces(question) is { Count: > 1 } pieces && (pieces.Any(p => LateSaid.IsMatch(p)) && (pieces.Count(p => WorkNamed.IsMatch(p)) > 1 || AsksMore(question) || pieces.Any(p => !LateSaid.IsMatch(p) && WorkNamed.IsMatch(p) && Regex.IsMatch(p, @"占(?:了)?(?:多少|几)|几分|多少分|\bhow\b.*\bworth\b|\bwhat\s+percent\b", Plain))));

    /// <summary>Something else than late work is asked of the plan in one of the parts.</summary>
    public static bool AsksMore(string question) => PlanClause.Pieces(question).Any(p => !LateSaid.IsMatch(p) && Read(p) is not null);

    /// <summary>The rule speaks of late work in general, or of this kind of work.</summary>
    public static bool RuleFor(string rule, string thing) => thing.Length < 2 || !WorkNamed.IsMatch(Regex.Replace(rule, @"\blate\s+(?:work|submissions?)\b", " ", Plain)) || NamesOf(Regex.Replace(Even(thing), @"\s*\d+$", string.Empty)).Any(g => g.Any(n => Has(rule, n)));

    internal static int? NumberOf(string number)
    {
        if (int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
        const string digits = "一二三四五六七八九";
        var ten = number.IndexOf('十');
        if (ten < 0) return number.Length == 1 && digits.IndexOf(number[0]) is >= 0 and var one ? one + 1 : null;
        var tens = ten == 0 ? 1 : digits.IndexOf(number[0]) + 1;
        return tens * 10 + (ten == number.Length - 1 ? 0 : digits.IndexOf(number[^1]) + 1);
    }
}
