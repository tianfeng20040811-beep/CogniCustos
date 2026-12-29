using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-27, after the sixth pack of sentences nobody had seen: 13 of the 15 wrong answers had been heard rightly, and the program had no form for them ("the second biggest part", 「小测二的前一周讲什么」,
/// 「考试和小测一共占多少」). What a course plan says, and what follows from it by counting, is written here as whole sentences, each of them true by itself; a model only names the one that answers
/// the question. No number and no week comes from a model.
/// </summary>
internal static class PlanFacts
{
    /// <summary>What was read from the plan: the parts of the grade, the rows with a week, the rule for late work, who teaches it, and the whole text (to see what is not said).</summary>
    internal sealed record Plan(IReadOnlyList<(string Name, double Share)> Parts, double Whole, IReadOnlyList<(int Week, int? Until, string Text)> Weeks, (int PerDay, string Unit, int? Most, string Line)? Late, string? LateLine, string? Teacher, string Text);

    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex
        OfLate = new(@"\blate\b|\bpenalt|\bextension|\bdeduct|\boverdue\b|迟|晚交|晚一|扣|延期|缓交|宽限|拖", Loose),
        OfWeeks = new(@"\bweeks?\b|\bwhen\b|\btopics?\b|\bcover|\bafter\b|\bbefore\b|\bfirst\b|\blast\b|\bnext\b|\bbetween\b|\bapart\b|\bteach|\blecture|周|星期|礼拜|什么时候|内容|讲|教|之前|之后|以前|以后|后面|前面|先|最后|隔|中间", Loose),
        Exam = new(@"exam|final(?!.*(?:report|project|paper|essay))|mid-?\s?term|\btest|quiz|考试|期中|期末(?!.*(?:论文|报告|作业|项目|展示))|小测|测验|闭卷|开卷|笔试", Loose),
        Quiz = new(@"quiz|小测|测验", Loose),
        Dates = new(@"\d{1,2}\s*月\s*\d{1,2}\s*[日号]|\d{4}-\d{2}-\d{2}|\b\d{1,2}[/.]\d{1,2}[/.]\d{2,4}\b|\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+\d{1,2}\b|\b\d{1,2}\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)", Loose),
        Extension = new(@"extension|excuse|medical|延期|缓交|病假|请假", Loose),
        Counted = new(@"\bhow\s+many\b|\bnumber\s+of\b|\btests?\b|\bexams\b|\bquizzes\b|\bassessments?\b|\bhand(?:ed)?\s+in\b|几(?:次|个|门|项|场|样)|多少(?:次|个|项)|考试|小测|要交", Loose),
        MissedOne = new(@"make-?\s?up|resit|re-?sit|supplementary|missed|absen|补考|缺考|缺席", Loose);

    internal static bool SpeaksOfLate(string s) => OfLate.IsMatch(s);

    // What the words of a question ask for: the first that fits and has sentences decides, and only those sentences are shown. A small model takes the first sentence that shares its words, so what does not answer is left out here
    private static readonly (Regex Word, string[] Kinds)[] Wanted =
    [
        (new(@"\bnothings?\b|\bempty\b|\bblank\b|\bbreak\s+week\b|\bweek\s+off\b|\bnot\s+(?:written|filled|in\s+the\s+plan)\b|没(?:有)?(?:写|排|安排)?内容|(?:哪|几)[^，,。？?]{0,4}(?:没写|没有?[课写排安]|空)", Loose), ["none"]),
        (new(@"\bbusiest\b|\bmost\s+(?:packed|crowded|busy)\b|最(?:忙|挤|满)", Loose), ["busy"]),
        (new(@"\b(?:percent\w*|how\s+much|worth|marks?)\b[^?]{0,40}\bbefore\b|\bbefore\b[^?]{0,40}\b(?:percent\w*|how\s+much|worth|marks?)\b|之?前[^，,。？?]{0,10}(?:占|多少分|几分|百分)", Loose), ["before-share"]),
        (new(@"\bsplit\s+up\b|\bbroken\s+down\b|\bbreak\s*-?down\b|\bmade\s+up\b|\bhow\s+(?:am|are|is)\s+(?:i|we|it|the\s+course)\s+(?:graded|marked|assessed)\b|(?:成绩|总分|分数|一百分|100\s*分|总评)[^，,。？?]{0,6}(?:怎么|咋)(?:分|算|构成|组成|来)|由(?:什么|哪些|哪几)[^，,。？?]{0,8}(?:组成|构成)|怎么构成|各(?:自)?占(?:多少|几)|几[项个部][^，,。？?]{0,4}(?:组成|构成)|\bhow\s+much\s+(?:is|does)\s+each\b|\bworth\s+each\b", Loose), ["parts"]),
        (new(@"\bsecond\s*-?\s*(?:big|most|high|larg|heav)|\b2nd\s+(?:big|most|high|larg|heav)|\brunner|\bnext\s+(?:big|high|larg|heav)|\bnumber\s+two\b|第二\s*[大多高重]|其次|排第二|仅次", Loose), ["rank2"]),
        (new(@"\bthird\s*-?\s*(?:big|most|high|larg|heav)|\b3rd\s+(?:big|most|high|larg|heav)|第三\s*[大多高重]|排第三", Loose), ["rank3"]),
        (new(@"\bsecond\s*-?\s*(?:small|least|low|light)|第二\s*[小少低轻]|倒数第二", Loose), ["rank-2"]),
        (new(@"\b(?:in|by)\s+(?:order\s+of\s+)?(?:weight|share|percent\w*|marks|size)\b|\brank|\bfrom\s+(?:big|high|larg|heav|most|small|low)\w*|从[高大多]到[低小少]|从[低小少]到[高大多]|(?:占分|比重|分值|分数)[^，,。？?]{0,4}(?:排|顺序)|排(?:个)?序", Loose), ["order-weight"]),
        (new(@"\bdifference\b|\bby\s+how\s+much\b|\bhow\s+much\s+(?:more|less|bigger|smaller|heavier)\b|\b(?:worth|counts?|weighs?)\s+(?:more|less)\b", Loose), ["group|diff"]),
        (new(@"\b(?:which|what)\s+weeks\b[^?]{0,24}\b(?:have|has|with|are|is|for|do)\b|哪几(?:个)?(?:周|星期|礼拜)[^，,。？?]{0,4}[有讲上是考做]", Loose), ["where"]),
        (new(@"\bbetween\b(?![^?]{0,60}\b(?:weeks?|long|far)\b)(?<!\bhow\b[^?]{0,40})|之间(?![^，,。？?]{0,6}(?:几|多久|多少))|中间(?![^，,。？?]{0,6}(?:几|多久|多少|隔))", Loose), ["between"]),
        (new(@"\bbetween\b|\bapart\b|\brelative\s+to\b|\bhow\s+(?:long|many\s+weeks|far)\b[^?]{0,60}\b(?:after|from|until|till|before|to)\b|隔|(?:相差|差)\s*(?:了)?\s*(?:几|多少)\s*(?:周|个?星期|个?礼拜)|(?:几|多少)\s*(?:周|个?星期|个?礼拜)(?:之?后|以后|才|到)", Loose), ["gap"]),
        (new(@"\bbefore\s+or\s+after\b|\bearlier\s+or\s+later\b|(?:之?前|早)[^，,。？?]{0,6}还是[^，,。？?]{0,10}?(?:后|晚)|(?:谁|哪个)(?:先|早|在前)", Loose), ["gap"]),
        (new(@"\b(?:week|topic|lecture|class|one)\s+(?:right\s+)?before\b|\b(?:right|just|immediately)\s+before\b|\bprevious\b|[前上]面?(?:那|的)?一?(?:周|次|节|讲|个)(?!月)", Loose), ["beside-before"]),
        (new(@"\b(?:week|topic|lecture|class|one)\s+(?:right\s+)?after\b|\b(?:right|just|immediately)\s+after\b|\bfollowing\s+(?:week|topic|lecture)\b|(?<!之)[后下]面?(?:那|的)?一?(?:周|次|节|讲|个)(?!月)", Loose), ["beside-after"]),
        (new(@"\bsame\s+week\b|\bthat\s+week\b|[那同]一?(?:周|个星期|个礼拜)", Loose), ["week"]),
        (new(@"(?:\b(?:cover|learn|stud(?:y|ied)|revise|taught|topics?|chapters?|content|material|know)\w*\b[^?]{0,40}\b(?:before|until|by|for)\b)|(?:\bbefore\b[^?]{0,40}\b(?:cover|learn|stud(?:y|ied)|revise|taught|topics?|chapters?|content|know)\w*\b)|之?前[^，,。？?]{0,8}(?:学|讲|上|复习|内容|看完|教)|(?:学|讲|上|复习)(?:完|到)?[^，,。？?]{0,6}(?:哪些|哪几)", Loose), ["taught"]),
        (new(@"\bbefore\b|之前|以前|前面|前(?=要|得|还)", Loose), ["before", "beside-before"]),
        (new(@"\bafter\b|\bstill\s+to\s+come\b|\bcoming\s+up\b|之后|以后|后面|接下来", Loose), ["after", "beside-after"]),
        (new(@"\bmore\b(?!\s+(?:tests?|quizzes|exams|work)\b)|\bless\b|\b(?:bigger|smaller|heavier|lighter|higher|lower)\b|\bdifference\b|\bcompared\b|\bversus\b|\bvs\b|比|差(?:了)?(?:多少|几分|多大)|相差|哪[个项]?(?:占)?[得的]?[多少大小高]|哪[个项](?:的)?占比|[多高重少低轻大小]还是[^，,。？?]{1,12}[多高重少低轻大小]|\bcompare\b|有[^，,。？?]{1,8}(?:多|高|重)(?:吗|么|没)", Loose), ["group|diff"]),
        (new(@"\bsame\b|\bequal|\bas\s+much\s+as\b|一样|相同|相等", Loose), ["group|diff|same|equal"]),
        (new(@"\bexcept|\bbesides\b|\bwithout\b|\bapart\s+from\b|\bother\b|\bnot\b|\bleft\b|\brest\b|\bremain|\bothers\b|\belse\b|\beverything\b|\bhalf\b|\bskip|剩|除|其[他余它]|别的|另外|不算|不含|不是|一半", Loose), ["rest"]),
        (new(@"\btogether\b|\bin\s+(?:total|all)\b|\baltogether\b|\bcombined\b|\badd\s+up\b|\bsum\b|\bboth\b|加起来|加在一起|一共占|总共占|合计|合起来|一共(?:是|有)?多少分", Loose), ["sum"]),
        (new(@"\bhand(?:ed|ing)?\s+in\b|\bsubmi|\bturn\s+in\b|要交|交(?:几|多少|哪|什么)", Loose), ["work"]),
        // people, words, classes and hours are no parts of the grade (12-28)
        // 「一共几项，各占多少」: the parts with their shares, and not the number of tests
        (new(@"(?:一共|总共|共|有|分)[^，,。？?]{0,2}几(?:项|部分)|\bhow\s+many\s+(?:parts|components|pieces)\b", Loose), ["parts"]),
        (new(@"\bhow\s+many\b(?!\s+(?:parts|components|pieces)\b)(?!\s+(?:more\s+|other\s+)?(?:class|lecture|lesson|session|absen|people|person|member|student|word|page|day|time|hour|credit|chapter|question|minute)\w*)|\bnumber\s+of\b(?!\s+(?:people|members|words|pages|students|absences))|几[次个门场项样](?!月|人|字|小时|钟|同学|受访|词|问题|题|页|学分|组|星期|礼拜)|多少[次个项门](?!人|字|小时|同学|学分|题)", Loose), ["count", "parts"]),
        (new(@"\blast\s+week\b|\bfinal\s+week\b|\bfirst\s+week\b|\bhow\s+many\s+weeks\b|最后一?(?:周|个星期|个礼拜)|第一(?:周|个星期|个礼拜)|(?<!第)几周|多少周", Loose), ["ends"]),
        (new(@"\bfirst\b|\blast\b|\bearliest\b|\blatest\b|\bin\s+(?:what\s+)?order\b|最先|最早|最后|最晚|哪[个次项]?先|先[考交是]|顺序|先后", Loose), ["order"]),
        (new(@"\bbig\w*est\b|\bmost\b|\bhigh\w*est\b|\blarg\w*est\b|\bheav\w*est\b|最[多大高重]", Loose), ["rank1"]),
        (new(@"\bsmall\w*est\b|\bleast\b|\blow\w*est\b|\blight\w*est\b|最[少小低轻]", Loose), ["rank-1"]),
    ];

    // Where one sentence is left of these, it answers what was asked by its kind: no model has to agree, and a cautious one said no to 「计划里没写内容」
    private static readonly Regex AsksWhether = new(@"(?:^|\n)\W*(?:(?:so|and|but|ok|then)\s+)*(?:is|are|does|do|isn['’]?t|doesn['’]?t)\b|吗|么[？?]?\s*(?:\n|$)|是不是|对吧|对不对", Loose),
        AsksMore = new(@"\b(?:more|bigger|higher|heavier|larger)\b|(?:占|分|比)[^，,。？?]{0,8}(?:多|高|重|大)", Loose), AsksLess = new(@"\b(?:less|smaller|lower|lighter)\b|(?:占|分|比)[^，,。？?]{0,8}(?:少|低|轻|小)", Loose), AsksSame = new(@"\bsame\b|\bequal|\bas\s+much\b|一样|相同", Loose);
    // what a test is about, and not how much it counts: "is the final all topics or just the second half", "does it cover viruses", 「小测会挑这个考吗」 (12-28)
    // "what do we need to know before the midterm", where the plan gives the weeks it is about (12-28)
    internal static readonly Regex OfNeeds = new(@"\b(?:need|have|got|supposed|expected)\s+to\s+(?:know|learn|study|revise|read|cover)\b|\b(?:should|must|do)\s+(?:i|we)\s+(?:know|learn|study|revise)\b|(?:要|得|该|需要)(?:先)?(?:会|懂|知道|掌握|复习|学|看)(?:些)?(?:什么|哪些|啥|到哪)", Loose),
        // "so quiz 2 is after that": of the two, the one spoken of just before and the one that is named
        AfterThat = new(@"\b(?:after|before)\s+(?:that|it|this)(?:\s+(?:one|test|exam))?(?:[,\s]+(?:right|yeah|yes|no|ya|yea|then|isn['’]?t\s+it|is\s+it))*\W*$|在?(?:它|那个?|这个?)(?:的)?(?:之)?(?:前|后)面?(?:吧|吗|么|对吧|对吗|了|的)?\W*$", Loose),
        AgainstRest = new(@"\b(?:all|everything|the)\s+(?:the\s+)?(?:other|rest|else|others)\b|\brest\b|其[他余它]|剩下|别的(?:全部|所有|加)", Loose), Weighs = new(@"\bmore\b|\bagainst\b|\bversus\b|\bvs\b|\bless\b|\bbigger\b|\bheavier\b|\bsame\b|多|少|高|重|大|一样", Loose);
    internal static readonly Regex OfRange = new(@"\bcover(?:s|ed|ing)?\b(?!\s+letter)|\b(?:all|every)\s+(?:the\s+)?(?:topics?|chapters?)\b|\b(?:first|second)\s+half\b|\bweeks?\b[^?]{0,20}\bskip\b|\bskip\b[^?]{0,20}\bweeks?\b|\b(?:come|be|comes|is|are)\s+(?:up\s+)?(?:in|on)\s+(?:the\s+)?(?:final|mid-?\s?term|exam|test|quiz)\b"
            // "will they ask about stocks in the quiz", "is polymers in the quiz", 「股票会出现在小测里吗」 (12-28)
            + @"|\bask(?:ed|s)?\s+(?:us\s+|me\s+)?(?:about|on)\b|^\W*(?:is|are|will|would)\s+(?!there\b|it\b|the\s+same\b)[^?]{2,50}\s(?:in|on)\s+(?:the\s+)?(?:final|mid-?\s?term|exam|test|quiz)(?:\s+(?:exam|test|review))?\W*$|出现在[^，,。？?]{0,4}(?:小测|测验|考试|期中|期末|卷)|范围|(?:会|要|有没有|会不会|考不)[^，,。？?]{0,6}考(?!试|勤|完|多少|几)|考(?:到|不考|哪些(?:内容|章|周)?|(?:什么|啥)(?!时候))|考(?![核试勤完过虑]|(?:什么|啥)时候)[^，,。？?0-9考]{2,12}(?:吗|么|嘛)[？?]?$", Loose),
        // "but midterm was 1 to 7 ya"
        OfSpan = new(@"\b(?:was|is|only|just|weeks?|wk)\s+\d{1,2}\s*(?:-|–|to)\s*\d{1,2}\b(?!\s*(?:am|pm|o['’]?clock|%|percent|marks?))|\d{1,2}\s*(?:到|至|-)\s*\d{1,2}\s*周", Loose),
        RangeIn = new(@"weeks?\s*(\d{1,2})\s*(?:-|–|—|to|until|through)\s*(?:week\s*)?(\d{1,2})|第?\s*(\d{1,2})\s*(?:周\s*)?(?:-|–|—|~|至|到)\s*(?:第\s*)?(\d{1,2})\s*周", Loose),
        // how it is done: alone or in a group, with the book or without, how hard. A plan seldom says so, and then that is what is told
        // "how many classes can i miss before it hurts my grade", 「能缺几次课」
        OfAbsence = new(@"\bhow\s+many\b[^?]{0,30}\b(?:class(?:es)?|lectures?|lessons?|tutorials?|sessions?)\b[^?]{0,24}\b(?:miss|skip|absent)\b|\bhow\s+many\s+(?:absences|times\s+(?:can|may)\s+(?:i|we)\s+(?:miss|skip|be\s+absent))\b|\b(?:can|may)\s+(?:i|we)\s+(?:miss|skip)\s+(?:a\s+|one\s+|any\s+|some\s+)?(?:class(?:es)?|lectures?|lessons?|tutorials?)\b|能(?:缺|翘|逃|旷|请)几(?:次|节)|最多(?:能)?(?:缺|旷|翘|逃)|(?:缺|旷|翘|逃)(?:了)?(?:几|多少)(?:次|节)课?[^，,。？?]{0,8}(?:扣|挂|影响)", Loose),
        WhichWeek = new(@"\b(?:which|what)\s+week\b|哪(?:一)?周|第几周|哪(?:个|一个)?(?:星期|礼拜)", Loose),
        BeforeOrAfter = new(@"\bbefore\s+or\s+after\b|\bearlier\s+or\s+later\b|(?:之?前|早)[^，,。？?]{0,6}还是[^，,。？?]{0,10}?(?:后|晚)", Loose);
    // How a thing is done: alone or in a group, with the book or without, in what form, how long, and how many classes may be missed. What the plan says of it is told in its own words, and where it says
    // nothing that is what is told (12-28). Each has its own words: that there are groups of four says nothing about open books
    private static readonly (Regex Asks, Regex Says)[] Manners =
    [
        (new(@"\bgroup\s+(?:work|or|size)\b|\bin\s+(?:groups?|pairs?|teams?)\b|\balone\b|\bsolo\b|\b(?:on|by)\s+(?:my|our|your)\s*(?:own|sel(?:f|ves))\b|\bwith\s+(?:others?|(?:(?:my|a)\s+)?(?:friends?|partner|classmates?|team\s*mates?))\b|\bteam\s+up\b|(?:跟|和)(?:别人|同学|朋友)(?:一起)?做|一起做|合作|\bindividual(?:ly)?\b|\bhow\s+many\s+(?:people|members?|persons?|students?)\b|小组(?:做|还是|完成)|(?:一个人|个人|自己|单独)(?:做|还是|完成)|组队|几个?人|多少(?:个)?人", Loose),
         new(@"\bgroups?\b|\bindividual|\bpairs?\b|\bteams?\b|\bmembers?\b|\bpeople\b|\bpersons?\b|小组|个人|组队|分组|独立|(?:\d|[一二两三四五六七八])\s*[个位名]?人", Loose)),
        (new(@"\b(?:open|closed?)[\s-]+book\b|\bcheat\s*sheet\b|开卷|闭卷|带计算器|用计算器", Loose), new(@"open[\s-]*book|closed?[\s-]*book|cheat\s*sheet|calculator|开卷|闭卷|计算器|携带", Loose)),
        (new(@"\bmultiple\s+choice\b|\bmcqs?\b|\bformat\b|题型|选择题|大题", Loose), new(@"multiple\s+choice|\bmcqs?\b|\bformat\b|short\s+answers?|essay\s+questions?|题型|选择题|简答|大题|填空", Loose)),
        (new(@"\bword\s+(?:count|limit)\b|\bhow\s+many\s+(?:words|pages)\b|多少字|几千字|几页|多少页", Loose), new(@"\bwords?\b|\bpages?\b|\d\s*字|千字|\d\s*页", Loose)),
        (OfAbsence, new(@"\babsen|\battendance\b|缺课|旷课|缺勤|出勤|缺席|逃课", Loose)),
    ];
    internal static bool AsksManner(string s) => Manners.Any(m => m.Asks.IsMatch(s));

    /// <summary>"Is the essay group work": the words of the manner name no part, though there is a "Group project".</summary>
    internal static string WithoutManner(string s) => Manners.Aggregate(s, (x, m) => m.Asks.Replace(x, " "));
    private static readonly HashSet<string> LeadsAway = new(StringComparer.Ordinal) { "where", "between", "gap", "beside-before", "beside-after", "week", "taught", "before", "after" };
    private static readonly Regex SumJoins = new(@"加(?!起来|在一起|一起)|和|跟|与|同|\+|\band\b|\bplus\b|\bboth\b|\btwo\b|两|俩", Loose), HowManyOf = new(@"\bhow\s+many\b(?!\s+(?:percent|marks?|points?)\b)|几[次个份篇项]|多少[次个份篇项]", Loose);
    private static readonly Regex AsksOfWeek = new(@"\bwhat|\bcover|\btopics?\b|\bteach|\btaught|\bdo\s+we\b|讲|上什么|学什么|内容|什么|啥|[那哪]一?周(?:呢|讲|有|是)|[前后]一周", Loose);
    /// <summary>The first or the last week of the course is asked for, and not the week before this one.</summary>
    internal static readonly Regex EndWeek = new(@"\bis\s+week\s*\d{1,2}\s+the\s+(?:(?<first>first)|(?:very\s+)?last|final)\b|\b(?:(?<first>first)|(?:very\s+)?last|final)\s+(?:teaching\s+)?week\s+(?:of|in)\s+(?:class(?:es)?|lectures?|teaching|the\s+(?:course|semester|term|plan|outline|syllabus|module|class))\b"
        + @"|\bhow\s+many\s+weeks\s+(?:does\s+the\s+(?:course|class|module|plan)|is\s+the\s+(?:course|class|module)|are\s+(?:there\s+)?in\s+the\s+(?:course|plan|class|module)|of\s+(?:class(?:es)?|lectures?))\b"
        + @"|(?:计划|课程|这门课|大纲|学期)(?:的|里|上|中)*(?:(?<first>第一)|最后一?)(?:周|个星期)|第\s*[\d一二三四五六七八九十]{1,3}\s*周(?:是|就是|算)(?:不是)?(?:(?<first>第一)|最后一?)周|最后一?周是第几周|(?:这门)?课(?:程)?(?:一共|总共|共)?(?:有|上|要上)?(?:几|多少)(?:个)?周", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Sure = new(StringComparer.Ordinal) { "sum", "rank2", "rank3", "rank-2", "rank1", "rank-1", "order-weight", "gap", "against", "beside-before", "beside-after", "between", "group", "diff", "same", "number", "taught", "where", "before-share", "parts", "late-diff", "late-days", "late-until", "late-most" };

    /// <summary>The sentences for one question. <paramref name="typed"/>: the student's own words, which decide before those of the reading; <paramref name="named"/>: the parts it speaks of; <paramref name="before"/>: those the sentence before spoke of; <paramref name="weeks"/>: the weeks it names; <paramref name="topics"/>: the weeks whose topic it names. Clear: one sentence is left, and it is of the kind that was asked for.</summary>
    internal static (IReadOnlyList<string> Facts, bool Clear) Of(Plan plan, string question, string? typed, IReadOnlyList<int> named, IReadOnlyList<int> before, IReadOnlyList<int> weeks, bool zh, IReadOnlyList<(int Week, string Topic)> topics, int apart = -1)
    {
        // 「那排序呢」, and 排序 is what week 14 is about: the word ranks nothing (12-28)
        string Masked(string s) => topics.Aggregate(s, (x, t) => x.Replace(t.Topic, " ", StringComparison.OrdinalIgnoreCase));
        var said = new List<(string Kind, string Text)>();
        void Add(string kind, string? s) { if (s is { Length: > 0 } && said.All(x => x.Text != s)) said.Add((kind, s)); }
        // "a|b": the first of them that has a sentence
        IReadOnlyList<(string Kind, string Text)> Only(params string[] kinds)
        {
            var these = kinds.Select(k => k.Split('|').FirstOrDefault(x => said.Any(s => s.Kind == x))).ToHashSet(StringComparer.Ordinal);
            return said.Where(s => these.Contains(s.Kind)).ToList();
        }

        var words9 = typed ?? question;
        (IReadOnlyList<string>, bool) Told(IReadOnlyList<(string Kind, string Text)> its) => (its.Select(s => s.Text.Trim()).ToList(), its is [var one] && (Sure.Contains(one.Kind) || one.Kind == "week" && AsksOfWeek.IsMatch(words9)));
        var words = typed ?? question;
        if (OfLate.IsMatch(words) || OfLate.IsMatch(question))
        {
            if (plan.LateLine is null) return ([zh ? "计划里没写迟交怎么算。" : "The plan does not say what happens with late work."], false);
            Late(plan, question, zh, Add);
            var ask = Regex.IsMatch(question, @"\bextension\b|\bextend|\bexcuse|\bwithout\s+(?:a\s+)?penalty|\bno\s+penalty|延期|缓交|宽限|不扣", Loose) ? Only("late-open")
                // "i missed the late limit, how many days is that": what is asked is the limit, and no number of days was said (12-28)
                : Regex.IsMatch(words, @"\bhow\s+many\s+days\b|\blimit\b|\bcut-?\s?off\b|几天|多久|最迟|最晚|\blatest\b", Loose) && !Regex.IsMatch(words, @"\d\s*(?:days?|天)|[一二两三四五六七]天|\b(?:one|two|three|four|five)\s+days?\b", Loose) ? Only("late-until")
                : said.Any(s => s.Kind is "late-days" or "late-diff") ? Only("late-diff|late-days")
                : Regex.IsMatch(question, @"\bhow\s+many\s+days\b|\bhow\s+long\b|几天|多久|最迟|最晚|\blatest\b", Loose) ? Only("late-until")
                : Regex.IsMatch(question, @"\bmax(?:imum)?\b|\bat\s+most\b|\bmost\b|最多", Loose) ? Only("late-most|late-until")
                : Only("late-table", "late-rule");
            return Told(ask.Count > 0 ? ask : Only("late-rule"));
        }

        // "is week 14 the final week of the course", 「计划里最后一周讲什么」 (12-28)
        if (plan.Weeks.Count > 0 && EndWeek.Match(words) is { Success: true } end9)
        {
            var early9 = end9.Groups["first"].Success;
            var at9 = early9 ? plan.Weeks.Min(w => w.Week) : plan.Weeks.Max(w => w.Until ?? w.Week);
            var its9 = string.Join(zh ? "；" : "; ", plan.Weeks.Where(x => x.Week <= at9 && (x.Until ?? x.Week) >= at9).Select(x => Bare(x.Text)).Distinct());
            var yes9 = weeks is not [var asked9] ? string.Empty : asked9 == at9 ? zh ? "是。" : "Yes. " : zh ? "不是。" : "No. ";
            return ([zh ? $"{yes9}计划写到的{(early9 ? "第一周" : "最后一周")}是第 {at9} 周：{its9}。" : $"{yes9}The {(early9 ? "first" : "last")} week in the plan is week {at9}: {its9}."], true);
        }

        Shares(plan, question, named, before, zh, Add, apart);
        Weeks(plan, words, named, before, weeks, topics, zh, Add);
        if (plan.Teacher is { } who && Regex.IsMatch(words, @"\bwho\b[^?]{0,20}\b(?:teach|run|lead|give|lecturer|prof)|\blecturer\b|\bprof(?:essor)?\b|(?<![跟和与同])谁(?:教|上|带|讲|是)|老师|教授|讲师", Loose)) return ([zh ? $"任课老师是{who}。" : $"The lecturer is {who}."], false);
        if (!MissedOne.IsMatch(plan.Text) && Regex.IsMatch(words, @"\bmiss|\bmake-?\s?up|\bresit|\bre-?take|\babsent|\bsick\b|缺|补考|重考|没去|没考|错过|请假|病", Loose)) return ([zh ? "缺考了怎么办、能不能补考，计划里没写。" : "The plan does not say what happens after a missed test, or whether it can be taken again."], false);
        // 「剩下那20是啥」, right behind a sum of the others: what is left, and not every part with a 20 (12-28)
        if (before.Count > 1 && (named.Count == 0 || named.SequenceEqual(before)) && Regex.IsMatch(words, @"剩|其[他余它]|\bleft\b|\brest\b|\bremain|\bother\b", Loose) && Only("rest") is [var left9]) return ([left9.Text.Trim()], true);
        if (named.Count == 2 && AfterThat.IsMatch(words) && Only("gap") is { Count: > 0 } gap9) return Told(gap9);
        if (AgainstRest.IsMatch(words) && Weighs.IsMatch(words) && Only("against") is { Count: > 0 } against9) return Told(against9);
        if (said.Any(s => s.Kind == "number")) return Told(Only("number"));
        // "and in which week do we reach oral history": the week of what is taught, in the words of the plan (12-28)
        if (topics is [var only9] && named.Count == 0 && weeks.Count == 0 && WhichWeek.IsMatch(question) && !Wanted.Any(w => w.Word.IsMatch(Masked(words))) && plan.Weeks.FirstOrDefault(w => w.Week == only9.Week && w.Text.Contains(only9.Topic, StringComparison.OrdinalIgnoreCase)) is { Text: { Length: > 0 } row9 })
            return ([zh ? $"第 {only9.Week} 周。资料里写的是「{row9.Trim()}」。" : $"Week {only9.Week}. The material says: \"{row9.Trim()}\"."], true);
        foreach (var by in new[] { typed, question }.OfType<string>())
        {
            // a week that is named, and no word that leads away from it: 「第14周除了小测还有啥」
            if (weeks.Count > 0 && !Wanted.Any(w => LeadsAway.Contains(w.Kinds[0]) && w.Word.IsMatch(by))) return Told(Only("week"));
            foreach (var (word, kinds) in Wanted)
                if (word.IsMatch(Masked(by)) && Only(kinds) is { Count: > 0 } fits) return Told(fits.Take(6).ToList());
        }

        if (!Dates.IsMatch(plan.Text) && plan.Weeks.Count > 0 && Regex.IsMatch(words, @"\bwhen\b|\bdate\b|\bwhere\b|\broom\b|\bo['’]?clock\b|几号|几点|哪天|什么时候|日期|在哪|哪里|教室", Loose)) Add("no-date", zh ? "计划里只写第几周，没写几月几日、几点和地点。" : "The plan gives weeks only: no dates, hours or places.");
        return Told(Only(OfWeeks.IsMatch(question) ? ["week", "topic", "no-date", "none", "ends"] : ["sum", "diff", "parts", "rank1", "rank-1", "count", "work", "no-date"]).Take(16).ToList());
    }

    private static string Percent(double x) => x.ToString("0.##", CultureInfo.InvariantCulture) + "%";

    private static string List(IReadOnlyList<string> of, bool zh) =>
        of.Count == 1 ? of[0] : zh ? string.Join("、", of.Take(of.Count - 1)) + "和" + of[^1] : string.Join(", ", of.Take(of.Count - 1)) + " and " + of[^1];

    /// <summary>
    /// The rows that speak of a part: those with its whole name, else those with a word it may be called by. 「访谈作业」 is no row of the 「大作业」, though both are 作业 (12-28).
    /// </summary>
    private static List<T> OfPart<T>(Plan plan, string part, IEnumerable<T> rows, Func<T, string> text)
    {
        var all = rows.ToList();
        var others = plan.Parts.Select(p => p.Name).Where(n => n.Length > 1 && !n.Equals(part, StringComparison.OrdinalIgnoreCase)).ToList();
        string Without(string s) => others.Where(n => n.Contains(part, StringComparison.OrdinalIgnoreCase)).Aggregate(s, (x, n) => x.Replace(n, " ", StringComparison.OrdinalIgnoreCase));
        var whole = all.Where(r => Without(text(r)).Contains(part, StringComparison.OrdinalIgnoreCase)).ToList();
        return whole.Count > 0 ? whole : all.Where(r => PlanTable.NamesOf(part).Take(3).Any(g => g.Any(n => PlanTable.Has(text(r), n))) && !others.Any(n => text(r).Contains(n, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    /// <summary>The week a part is in: the row that names it, and the one that says it is due when there are several.</summary>
    internal static (int Week, int? Until, string Text)? WeekOf(Plan plan, string part)
    {
        var rows = OfPart(plan, part, plan.Weeks, w => w.Text);
        if (rows.Count > 1 && rows.Where(r => Regex.IsMatch(r.Text, @"\bdue\b|\bhand(?:ed)?\s+in\b|\bsubmi|截止|交", Loose)).ToList() is { Count: > 0 } due) rows = due;
        return rows.Count == 0 ? null : rows[0];
    }

    private static List<string> LinesOf(Plan plan, string part) => OfPart(plan, part, plan.Weeks.Select(w => w.Text).Concat(plan.Text.Split('\n')), l => l).Select(Bare).Distinct().ToList();

    /// <summary>The plan gives weeks for what the test is about: "Mid-term test (Weeks 1-7)".</summary>
    internal static bool HasRange(Plan plan, int part) => LinesOf(plan, plan.Parts[part].Name).Any(l => RangeIn.IsMatch(l));

    /// <summary>What a test is about: the weeks the plan gives for it, or that it gives none (12-28).</summary>
    internal static string Range(Plan plan, string words, int part, IReadOnlyList<(int Week, string Topic)> topics, bool zh)
    {
        var name = plan.Parts[part].Name;
        var at = WeekOf(plan, name)?.Week;
        var lines = LinesOf(plan, name);
        var range = lines.Select(l => RangeIn.Match(l)).FirstOrDefault(m => m.Success);
        int At(params int[] of) => of.Select(g => range!.Groups[g]).Where(g => g.Success).Select(g => int.Parse(g.Value, CultureInfo.InvariantCulture)).FirstOrDefault();
        var topic = topics.Count == 1 ? topics[0] : ((int Week, string Topic)?)null;
        if (range is not null && (At(1, 3), At(2, 4)) is var (from, to) && from > 0 && to >= from)
        {
            if (topic is { } of) return of.Week >= from && of.Week <= to
                ? zh ? $"在范围里：{of.Topic}是第 {of.Week} 周讲的，{name}考第 {from} 到 {to} 周的内容。" : $"Yes: {of.Topic} is in week {of.Week}, and the {name} is about weeks {from} to {to}."
                : zh ? $"不在范围里：{of.Topic}是第 {of.Week} 周讲的，{name}只考第 {from} 到 {to} 周的内容。" : $"No: {of.Topic} is in week {of.Week}, and the {name} is about weeks {from} to {to} only.";
            var taught = plan.Weeks.Where(w => w.Week >= from && w.Week <= to).OrderBy(w => w.Week).Select(w => zh ? $"第 {w.Week} 周 {Bare(w.Text)}" : $"week {w.Week} {Bare(w.Text)}").ToList();
            return zh ? $"计划里写着，{name}考第 {from} 到 {to} 周的内容{(taught.Count > 0 ? "：" + string.Join("；", taught) : string.Empty)}。第 {to} 周以后的不在里面。"
                : $"The plan says the {name} is about weeks {from} to {to}{(taught.Count > 0 ? ": " + string.Join("; ", taught) : string.Empty)}. What comes after week {to} is not in it.";
        }

        // a report or a set of exercises has no 「考」: it uses what was taught
        var exam = Exam.IsMatch(name);
        var none = zh ? $"计划里没写{name}{(exam ? "考" : "要用到")}哪些内容。" : $"The plan does not say what the {name} {(Counts(name) == "count" ? "cover" : "covers")}.";
        if (topic is { } its) none += at is null ? zh ? $"{its.Topic}在第 {its.Week} 周讲。" : $" {Upper(its.Topic)} is taught in week {its.Week}."
            : at == its.Week ? zh ? $"{its.Topic}和{name}在同一周（第 {at} 周）。" : $" {Upper(its.Topic)} is taught in the same week, week {at}."
            : zh ? $"{its.Topic}在第 {its.Week} 周讲，{name}在第 {at} 周{(exam ? its.Week < at ? "，讲完才考" : "，考完才讲" : string.Empty)}。" : $" {Upper(its.Topic)} is taught in week {its.Week}, {(its.Week < at ? "before" : "after")} the {name} in week {at}.";
        else if (at is { } week) none += zh ? $"{name}在第 {week} 周。" : $" It is in week {week}.";
        return none;
    }

    private static string Upper(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>"Is it group work", 「案例分析几个人一组」, "how many classes can i miss": the lines of the plan that have a word on it, or that it does not say so, with what it does say of the part (12-28).</summary>
    internal static string Manner(Plan plan, string words, int? part, bool zh)
    {
        var asked = Manners.Where(m => m.Asks.IsMatch(words)).ToList();
        // "Group project": the word in its name says nothing of how big a group is, where another line does
        var texts = plan.Text.Split('\n').Select(l => l.Trim().TrimEnd('。', '.')).Where(l => l.Length > 1).Distinct().ToList();
        List<string> Say(bool named) => texts.Where(l => asked.Any(m => m.Says.IsMatch(named ? l : plan.Parts.Aggregate(l, (s, p) => s.Replace(p.Name, " ", StringComparison.OrdinalIgnoreCase))))).ToList();
        // of the part that was named, else of the course as a whole: what stands beside another part is no answer
        List<string> Its(List<string> says) => part is not { } p9 ? says : OfPart(plan, plan.Parts[p9].Name, says, l => l) is { Count: > 0 } ofIt ? ofIt : says.Where(l => !plan.Parts.Any(p => OfPart(plan, p.Name, new[] { l }, x => x).Count > 0)).ToList();
        var its = Its(Say(false)) is { Count: > 0 } plain9 ? plain9 : Its(Say(true));
        if (its.Count is > 0 and <= 3) return zh ? $"计划里写的是{string.Concat(its.Select(l => $"「{l}」"))}。" : $"The plan says: {string.Join(", ", its.Select(l => $"\"{l}\""))}.";
        if (OfAbsence.IsMatch(words)) return zh ? "计划里没写能缺几次课，也没写缺了怎么算。" : "The plan does not say how many classes can be missed, or what happens then.";
        if (part is not { } i) return zh ? "计划里没写这一点。" : "The plan does not say that.";
        var name = plan.Parts[i].Name;
        var lines = OfPart(plan, name, texts, l => l).Take(3).ToList();
        return lines.Count == 0 ? zh ? "计划里没写这一点。" : "The plan does not say that."
            : zh ? $"计划里没写这一点。关于{name}只写了：{string.Concat(lines.Select(l => $"「{l}」"))}。" : $"The plan does not say that. About the {name} it has only: {string.Join(", ", lines.Select(l => $"\"{l}\""))}.";
    }

    private static string Counts(string name) => name.EndsWith('s') && !name.EndsWith("ss", StringComparison.Ordinal) ? "count" : "counts";

    private static void Shares(Plan plan, string question, IReadOnlyList<int> named, IReadOnlyList<int> before, bool zh, Action<string, string?> add, int apart = -1)
    {
        var parts = plan.Parts;
        if (parts.Count == 0) { add("sum", zh ? "计划里没写各部分占多少分。" : "The plan does not say how much each part counts."); return; }
        var all = parts.Sum(p => p.Share);
        // shares that do not make up the whole mark: a part was not read, and what is counted over all of them would be wrong. Only what stands between two that are named is told (12-28)
        if (Math.Abs(all - (plan.Whole > 0 ? plan.Whole : 100)) > 0.6) { var tell = add; add = (kind, s) => { if (kind is "diff" or "group") tell(kind, s); }; }
        string Names(IEnumerable<int> of) => List([.. of.Select(i => parts[i].Name)], zh);
        string At(int i) => parts[i].Name + (WeekOf(plan, parts[i].Name) is { } w ? zh ? $"（第 {w.Week} 周）" : $" (week {w.Week})" : string.Empty);
        void Sum(IReadOnlyList<int> of)
        {
            var (sum, rest) = (of.Sum(i => parts[i].Share), Enumerable.Range(0, parts.Count).Where(i => !of.Contains(i)).ToList());
            if (of.Count == 0 || of.Count < 2 && rest.Count == 0) return;
            // 「上机加大作业加起来呢」, and only one of the two is known by its name: no sum of one (12-28)
            if (of.Count == 1 && SumJoins.IsMatch(question)) return;
            // "how many are there all together": a number of them, and no share
            if (HowManyOf.IsMatch(question)) return;
            var others = rest.Count == 0 ? string.Empty : zh ? $"剩下的 {Percent(all - sum)} 是{Names(rest)}" : $"the other {Percent(all - sum)} is {Names(rest)}";
            add("sum", of.Count == 1
                ? zh ? $"{Names(of)}占 {Percent(sum)}，{others}。" : $"{Names(of)} {(parts[of[0]].Name.EndsWith('s') && !parts[of[0]].Name.EndsWith("ss", StringComparison.Ordinal) ? "count" : "counts")} {Percent(sum)}; {others}."
                : zh ? $"{Names(of)}加起来占 {Percent(sum)}（{string.Join(" + ", of.Select(i => Percent(parts[i].Share)))}）{(others.Length > 0 ? "，" + others : string.Empty)}。" : $"{Names(of)} count {Percent(sum)} together ({string.Join(" + ", of.Select(i => Percent(parts[i].Share)))}){(others.Length > 0 ? "; " + others : string.Empty)}.");
        }

        // "is the final worth more than the midterm?", 「期中比作业二占得多吗」: yes or no stands in front (12-28)
        int IndexOf(string name) => Enumerable.Range(0, parts.Count).First(k => parts[k].Name == name);
        string YesNo(int i, int j, double si, double sj) => YesNoOf([i], [j], si, sj);
        string YesNoOf(IReadOnlyList<int> i, IReadOnlyList<int> j, double si, double sj)
        {
            if (!AsksWhether.IsMatch(question) || (AsksMore.IsMatch(question) ? 1 : AsksLess.IsMatch(question) ? -1 : AsksSame.IsMatch(question) ? 0 : (int?)null) is not { } way) return string.Empty;
            // 「作业二」 and "Assignment 2" are one name
            static string Plainly(string s) => Regex.Replace(Regex.Replace(s.ToLowerInvariant(), @"\s+", string.Empty), "[一二三四五六七八九]", m => ("一二三四五六七八九".IndexOf(m.Value, StringComparison.Ordinal) + 1).ToString(CultureInfo.InvariantCulture));
            var said = Plainly(question);
            int At(int p) => p == apart ? That.Match(said) is { Success: true } it ? it.Index : int.MaxValue : PlanTable.NamesOf(parts[p].Name).SelectMany(g => g).Select(n => said.IndexOf(Plainly(n), StringComparison.Ordinal)).Where(k => k >= 0).DefaultIfEmpty(int.MaxValue).Min();
            var (pi, pj) = (i.Min(At), j.Min(At));
            if (pi == int.MaxValue || pj == int.MaxValue || pi == pj) return string.Empty;
            var real = Math.Abs(si - sj) < 0.001 ? 0 : si > sj == pi < pj ? 1 : -1;
            return real == way ? zh ? "是的，" : "Yes: " : zh ? "不是，" : "No: ";
        }

        // the two that are named, side by side; each kind added up when there are several of one ("do the two quizzes count more than the assignment", 「两次作业加起来有期中多吗」)
        // "is that more than presentation and summary together": what was spoken of before is one side, and what is named now the other (12-28)
        var groups = apart >= 0 && named.Contains(apart) && named.Count > 2 ? [[apart], named.Where(i => i != apart).ToList()] : named.GroupBy(i => OfKind(parts[i].Name)).Select(g => g.ToList()).ToList();
        if (groups.Count == 2 && groups.Any(g => g.Count > 1))
        {
            var (x, y) = (groups[0], groups[1]);
            var (a, b) = (x.Sum(i => parts[i].Share), y.Sum(i => parts[i].Share));
            var (more, by) = (a > b ? x : y, Math.Abs(a - b));
            string Part(List<int> g, double s) => zh ? $"{Names(g)}{(g.Count > 1 ? "加起来" : string.Empty)}占 {Percent(s)}" : $"{Names(g)} count{(g.Count > 1 ? string.Empty : "s")} {Percent(s)}{(g.Count > 1 ? " together" : string.Empty)}";
            add("group", YesNoOf(x, y, a, b) + (zh ? $"{Part(x, a)}，{Part(y, b)}：{(by < 0.001 ? "一样多" : $"{Names(more)}多 {Percent(by)}")}。" : $"{Part(x, a)}, {Part(y, b)}: {(by < 0.001 ? "the same" : $"{Names(more)} count{(more.Count > 1 ? string.Empty : "s")} {Percent(by)} more")}."));
        }
        else for (var i = 0; i < named.Count && named.Count <= 3; i++)
            for (var j = i + 1; j < named.Count; j++)
            {
                var (a, b) = parts[named[i]].Share >= parts[named[j]].Share ? (parts[named[i]], parts[named[j]]) : (parts[named[j]], parts[named[i]]);
                add("diff", YesNo(IndexOf(a.Name), IndexOf(b.Name), a.Share, b.Share) + (Math.Abs(a.Share - b.Share) < 0.001 ? zh ? $"{a.Name}和{b.Name}占得一样多，各 {Percent(a.Share)}。" : $"{a.Name} and {b.Name} count the same, {Percent(a.Share)} each."
                    : zh ? $"{a.Name}比{b.Name}多占 {Percent(a.Share - b.Share)}（{Percent(a.Share)} 和 {Percent(b.Share)}）。" : $"{a.Name} {(a.Name.EndsWith('s') && !a.Name.EndsWith("ss", StringComparison.Ordinal) ? "count" : "counts")} {Percent(a.Share - b.Share)} more than {b.Name} ({Percent(a.Share)} and {Percent(b.Share)})."));
            }

        var ranks = parts.GroupBy(p => p.Share).OrderByDescending(g => g.Key).ToList();
        foreach (var g in ranks.Where(g => g.Key.ToString("0.##", CultureInfo.InvariantCulture) is var n && Regex.IsMatch(question, $@"(?<![\d:.]){n}\s*(?:%|％|percent|marks?\b|points?\b|分|each\b)|(?:\bworth\b|\bcounts?\b|占)[^\d]{{0,8}}{n}(?![\d:.])", Loose)))
            add("number", g.Count() > 1 ? zh ? $"占 {Percent(g.Key)} 的有{List([.. g.Select(p => p.Name)], true)}。" : $"{List([.. g.Select(p => p.Name)], false)} are worth {Percent(g.Key)} each." : zh ? $"占 {Percent(g.Key)} 的只有{g.First().Name}。" : $"Only {g.First().Name} is worth {Percent(g.Key)}.");
        // "what percentage is stuff before the final": the parts that come before it, added up
        if (named is [var last9])
        {
            var when9 = WeekOf(plan, parts[last9].Name)?.Week;
            var ahead9 = Enumerable.Range(0, parts.Count).Where(i => i != last9 && (when9 is null ? Regex.IsMatch(parts[last9].Name, "final|期末", Loose) : WeekOf(plan, parts[i].Name) is { } o && o.Week < when9)).ToList();
            if (ahead9.Count > 0) add("before-share", zh ? $"{parts[last9].Name}之前的部分一共占 {Percent(ahead9.Sum(i => parts[i].Share))}：{string.Join("、", ahead9.Select(i => $"{parts[i].Name} {Percent(parts[i].Share)}"))}。"
                : $"What comes before {parts[last9].Name} counts {Percent(ahead9.Sum(i => parts[i].Share))} together: {string.Join(", ", ahead9.Select(i => $"{parts[i].Name} {Percent(parts[i].Share)}"))}.");
        }

        if (named.Count > 0) Sum(named);
        else if (before.Count > 0 && before.Count < parts.Count) Sum(before);
        var of9 = named.Count > 0 ? named : before;
        // "which counts more, final or all the other stuff combined"
        if (of9.Count > 0 && Enumerable.Range(0, parts.Count).Except(of9).ToList() is { Count: > 1 } others9)
        {
            var (a, b) = (of9.Sum(i => parts[i].Share), others9.Sum(i => parts[i].Share));
            var by = Math.Abs(a - b);
            add("against", zh ? $"{Names(of9)}{(of9.Count > 1 ? "加起来" : string.Empty)}占 {Percent(a)}，其他部分加起来占 {Percent(b)}：{(by < 0.001 ? "一样多" : a > b ? $"{Names(of9)}多 {Percent(by)}" : $"其他部分多 {Percent(by)}")}。"
                : $"{Names(of9)} count{(of9.Count > 1 || parts[of9[0]].Name.EndsWith('s') && !parts[of9[0]].Name.EndsWith("ss", StringComparison.Ordinal) ? string.Empty : "s")} {Percent(a)}, and all the other parts together {Percent(b)}: {(by < 0.001 ? "the same" : a > b ? $"{Names(of9)} {Percent(by)} more" : $"the others {Percent(by)} more")}.");
        }

        if (of9.Count > 0 && Enumerable.Range(0, parts.Count).Except(of9).ToList() is { Count: > 0 } without)
            add("rest", zh ? $"除了{Names(of9)}，其他部分一共占 {Percent(without.Sum(i => parts[i].Share))}：{string.Join("、", without.Select(i => $"{parts[i].Name} {Percent(parts[i].Share)}"))}。" : $"Without {Names(of9)}, the other parts count {Percent(without.Sum(i => parts[i].Share))} together: {string.Join(", ", without.Select(i => $"{parts[i].Name} {Percent(parts[i].Share)}"))}.");
        string[] orderZh = ["最多", "第二多", "第三多", "第四多", "第五多", "第六多"], orderEn = ["biggest", "second biggest", "third biggest", "fourth biggest", "fifth biggest", "sixth biggest"];
        for (var k = 0; k < ranks.Count && k < 6; k++)
        {
            var (its, least) = (ranks[k].Select(p => p.Name).ToList(), k == ranks.Count - 1 && k > 0);
            var text = zh ? $"占得{(least ? "最少" : orderZh[k])}的是{List(its, true)}，{(its.Count > 1 ? "各" : string.Empty)}占 {Percent(ranks[k].Key)}。"
                : $"The {(least ? "smallest" : orderEn[k])} part{(its.Count > 1 ? "s" : string.Empty)} of the grade {(its.Count > 1 ? "are" : "is")} {List(its, false)}, {Percent(ranks[k].Key)}{(its.Count > 1 ? " each" : string.Empty)}.";
            add($"rank{k + 1}", text);
            if (least) add("rank-1", text + " ");
            if (k > 0 && k == ranks.Count - 2) add("rank-2", (zh ? $"占得第二少的是{List(its, true)}，{(its.Count > 1 ? "各" : string.Empty)}占 {Percent(ranks[k].Key)}。" : $"The second smallest part{(its.Count > 1 ? "s" : string.Empty)} of the grade {(its.Count > 1 ? "are" : "is")} {List(its, false)}, {Percent(ranks[k].Key)}{(its.Count > 1 ? " each" : string.Empty)}."));
        }

        add("order-weight", zh ? $"按占分从多到少：{string.Join("、", parts.OrderByDescending(p => p.Share).Select(p => $"{p.Name} {Percent(p.Share)}"))}。" : $"From the biggest to the smallest: {string.Join(", ", parts.OrderByDescending(p => p.Share).Select(p => $"{p.Name} {Percent(p.Share)}"))}.");
        foreach (var i in named.Take(3))
            if (parts.Where((p, k) => k != i && Math.Abs(p.Share - parts[i].Share) < 0.001).Select(p => p.Name).ToList() is { Count: > 0 } alike) add("same", zh ? $"{parts[i].Name}占 {Percent(parts[i].Share)}，和{List(alike, true)}一样多。" : $"{parts[i].Name} {Counts(parts[i].Name)} {Percent(parts[i].Share)}, the same as {List(alike, false)}.");
            else add("same", zh ? $"没有别的部分和{parts[i].Name}占得一样多（{Percent(parts[i].Share)}）。" : $"No other part counts as much as {parts[i].Name} ({Percent(parts[i].Share)}).");
        foreach (var g in ranks.Where(g => g.Count() > 1)) add("equal", zh ? $"{List([.. g.Select(p => p.Name)], true)}占得一样多，各 {Percent(g.Key)}。" : $"{List([.. g.Select(p => p.Name)], false)} count the same, {Percent(g.Key)} each.");
        add("parts", zh ? $"总成绩一共 {parts.Count} 项：{string.Join("、", parts.Select(p => $"{p.Name} {Percent(p.Share)}"))}。" : $"The grade has {parts.Count} parts: {string.Join(", ", parts.Select(p => $"{p.Name} {Percent(p.Share)}"))}.");
        var tests = Enumerable.Range(0, parts.Count).Where(i => Exam.IsMatch(parts[i].Name)).ToList();
        var quizzes = tests.Where(i => Quiz.IsMatch(parts[i].Name)).ToList();
        var exams = tests.Except(quizzes).ToList();
        var work = Enumerable.Range(0, parts.Count).Except(tests).ToList();
        var kinds = Counted.IsMatch(question);
        if (named.Count == 0 && tests.Count > 0 && work.Count > 0) Sum(tests);
        if (kinds && tests.Count > 0)
        {
            add("count", zh ? $"计划里一共有 {tests.Count} 次考试和小测：{string.Join("、", tests.Select(At))}。" : $"There {(tests.Count == 1 ? "is 1 test" : $"are {tests.Count} tests, exams and quizzes")} in the plan: {string.Join(", ", tests.Select(At))}.");
            if (quizzes.Count > 0 && exams.Count > 0)
            {
                add("count", zh ? $"小测有 {quizzes.Count} 次：{string.Join("、", quizzes.Select(At))}。" : $"There {(quizzes.Count == 1 ? "is 1 quiz" : $"are {quizzes.Count} quizzes")}: {string.Join(", ", quizzes.Select(At))}.");
                add("count", zh ? $"除了小测，考试有 {exams.Count} 次：{string.Join("、", exams.Select(At))}。" : $"Without the quizzes there {(exams.Count == 1 ? "is 1 exam" : $"are {exams.Count} exams")}: {string.Join(", ", exams.Select(At))}.");
            }
        }

        if (work.Count > 0) add("work", zh ? $"考试和小测以外要交、要做的有 {work.Count} 项：{string.Join("、", work.Select(At))}。" : $"Besides the tests and exams there {(work.Count == 1 ? "is 1 part" : $"are {work.Count} parts")}: {string.Join(", ", work.Select(At))}.");
    }

    private static readonly Regex That = new(@"\b(?:that|it|this)\b|that|那个|它|这个", Loose);

    private static string OfKind(string name) => Regex.Match(name, @"quiz|小测|测验|assignment|homework|作业|lab|实验|report|报告|essay|论文|project|项目|test|exam|考试", Loose).Value is { Length: > 0 } k ? k.ToLowerInvariant() : name;

    private static void Weeks(Plan plan, string question, IReadOnlyList<int> named, IReadOnlyList<int> before, IReadOnlyList<int> weeks, IReadOnlyList<(int Week, string Topic)> topics, bool zh, Action<string, string?> add)
    {
        if (plan.Weeks.Count == 0) { add("week", zh ? "计划里没写每周讲什么。" : "The plan does not say what is taught in which week."); return; }
        string? In(int w) => plan.Weeks.Where(x => x.Week <= w && (x.Until ?? x.Week) >= w).Select(x => Bare(x.Text)).Distinct().ToList() is { Count: > 0 } its ? string.Join(zh ? "；" : "; ", its) : null;
        var (first, last) = (plan.Weeks.Min(w => w.Week), plan.Weeks.Max(w => w.Until ?? w.Week));
        void One(int w, string? of) => add("week", In(w) is { } its ? of is null ? zh ? $"第 {w} 周：{its}。" : $"Week {w}: {its}." : zh ? $"{of}在第 {w} 周，那一周：{its}。" : $"{of} is in week {w}; that week: {its}." : zh ? $"第 {w} 周，计划里没写内容。" : $"The plan has nothing for week {w}.");

        void Beside(int w, string? of, int by)
        {
            var at = w + by;
            var name = of ?? (zh ? $"第 {w} 周" : $"week {w}");
            var it = at < 1 ? null : In(at);
            // the week beside one is often empty: what was written last before it, or what comes next, stands in the same sentence
            var far = it is not null ? null : by < 0 ? plan.Weeks.Where(x => (x.Until ?? x.Week) < w).OrderByDescending(x => x.Week).Select(x => ((int, string)?)(x.Week, x.Text)).FirstOrDefault() : plan.Weeks.Where(x => x.Week > w).OrderBy(x => x.Week).Select(x => ((int, string)?)(x.Week, x.Text)).FirstOrDefault();
            var more = far is var (n, text) ? zh ? $"；{(by < 0 ? "再往前" : "再往后")}写了内容的是第 {n} 周：{Bare(text)}" : $"; the {(by < 0 ? "last week with a topic before it" : "next week with a topic")} is week {n}: {Bare(text)}" : string.Empty;
            if (at >= 1) add(by < 0 ? "beside-before" : "beside-after", zh ? $"{name}的{(by < 0 ? "前" : "后")}一周（第 {at} 周）{(it is null ? "，计划里没写内容" + more : "：" + it)}。" : $"The week {(by < 0 ? "before" : "after")} {name} (week {at}){(it is null ? ": the plan has nothing for it" + more : ": " + it)}.");
        }

        var order = plan.Parts.Select(p => (p.Name, At: WeekOf(plan, p.Name))).Where(p => p.At is not null).Select(p => (p.Name, p.At!.Value.Week)).OrderBy(p => p.Week).ToList();
        var unplaced = plan.Parts.Where(p => WeekOf(plan, p.Name) is null).Select(p => p.Name).ToList();
        string Told(IEnumerable<(string Name, int Week)> of) => string.Join(zh ? "、" : ", ", of.Select(o => zh ? $"{o.Name}（第 {o.Week} 周）" : $"{o.Name} (week {o.Week})"));
        void Sides(int week, string name)
        {
            if (plan.Parts.Count == 0) { }
            else if (order.Where(o => o.Week > week).ToList() is { Count: > 0 } behind) add("after", zh ? $"{name}之后还要考、要交的：{Told(behind)}{(unplaced.Count > 0 ? "，还有" + List(unplaced, true) : string.Empty)}。" : $"Still to come after {name}: {Told(behind)}{(unplaced.Count > 0 ? ", and " + List(unplaced, false) : string.Empty)}.");
            else if (unplaced.Count > 0) add("after", zh ? $"{name}之后还有{List(unplaced, true)}，在第几周没写。" : $"After {name} there is still {List(unplaced, false)}, for which the plan gives no week.");
            if (order.Where(o => o.Week < week).ToList() is { Count: > 0 } ahead) add("before", zh ? $"{name}之前要考、要交的：{Told(ahead)}。" : $"Tests and work before {name}: {Told(ahead)}.");
            if (plan.Weeks.Where(w => w.Week < week).OrderBy(w => w.Week).ToList() is { Count: > 1 } taught) add("taught", zh ? $"{name}之前每周的内容：{string.Join("；", taught.Select(w => $"第 {w.Week} 周 {Bare(w.Text)}"))}。" : $"What is taught before {name}: {string.Join("; ", taught.Select(w => $"week {w.Week} {Bare(w.Text)}"))}.");
        }

        foreach (var w in weeks.Take(3)) { One(w, null); Beside(w, null, -1); Beside(w, null, 1); }
        if (weeks.Count == 1) Sides(weeks[0], zh ? $"第 {weeks[0]} 周" : $"week {weeks[0]}");
        // topics that are named stand for their weeks: 「特征值和二次型差几周」
        foreach (var (w, topic) in topics.Take(3)) { One(w, topic); Beside(w, topic, -1); Beside(w, topic, 1); if (topics.Count == 1) Sides(w, topic); }
        var its9 = named.Count > 0 ? named : before;
        var placed = its9.Select(i => (plan.Parts[i].Name, At: WeekOf(plan, plan.Parts[i].Name))).ToList();
        foreach (var (name, at) in placed.Take(3))
            if (at is { } a) { One(a.Week, name); Beside(a.Week, name, -1); Beside(a.Until ?? a.Week, name, 1); }
            else add("week", zh ? $"{name}在第几周，计划里没写。" : $"The plan does not say which week {name} is in.");
        var set = placed.Where(p => p.At is not null).Select(p => (Name: p.Name, Week: p.At!.Value.Week)).Concat(topics.Select(x => (Name: x.Topic, x.Week))).DistinctBy(x => (x.Name, x.Week)).OrderBy(x => x.Week).ToList();
        string Pair((string Name, int Week) a, (string Name, int Week) b) => a.Week == b.Week ? zh ? $"{a.Name}和{b.Name}在同一周（第 {a.Week} 周）。" : $"{a.Name} and {b.Name} are in the same week (week {a.Week})."
            : zh ? $"{a.Name}（第 {a.Week} 周）和{b.Name}（第 {b.Week} 周）隔 {b.Week - a.Week} 周，先是{a.Name}。" : $"{a.Name} (week {a.Week}) and {b.Name} (week {b.Week}) are {b.Week - a.Week} week{(b.Week - a.Week == 1 ? string.Empty : "s")} apart; {a.Name} comes first.";
        // 「作业交完之后隔多久又有小测」: one thing and several of a kind behind it: the next one counts
        var single = set.Where(x => set.Count(y => OfKind(y.Name) == OfKind(x.Name)) == 1).ToList();
        if (set.Count > 2 && single is [var from9] && Regex.IsMatch(question, @"\bafter\b|\bnext\b|之?后|完|下(?:一)?[次个]", Loose) && set.Where(x => x.Week > from9.Week).ToList() is [var next9, ..]) add("gap", Pair(from9, next9));
        else for (var i = 0; i < set.Count && set.Count <= 4; i++)
            for (var j = i + 1; j < set.Count; j++) add("gap", Pair(set[i], set[j]));
        // "is the midterm before or after week ten"
        if (set is [var one9] && weeks is [var week9] && BeforeOrAfter.IsMatch(question))
            add("gap", one9.Week == week9 ? zh ? $"{one9.Name}就在第 {week9} 周。" : $"{one9.Name} is in week {week9} itself."
                : zh ? $"{one9.Name}在第 {one9.Week} 周，比第 {week9} 周{(one9.Week < week9 ? "早" : "晚")} {Math.Abs(one9.Week - week9)} 周。" : $"{(one9.Week < week9 ? "Before" : "After")}: {one9.Name} is in week {one9.Week}.");
        if (set.Count == 2 && set[0].Week < set[1].Week)
        {
            var mid = plan.Weeks.Where(w => w.Week > set[0].Week && w.Week < set[1].Week).OrderBy(w => w.Week).ToList();
            var span = zh ? $"{set[0].Name}（第 {set[0].Week} 周）和{set[1].Name}（第 {set[1].Week} 周）之间" : $"Between {set[0].Name} (week {set[0].Week}) and {set[1].Name} (week {set[1].Week})";
            add("between", mid.Count == 0 ? zh ? span + "，计划里没写内容。" : span + " the plan has nothing." : zh ? $"{span}：{string.Join("；", mid.Select(w => $"第 {w.Week} 周 {Bare(w.Text)}"))}。" : $"{span}: {string.Join("; ", mid.Select(w => $"week {w.Week} {Bare(w.Text)}"))}.");
        }

        // "which weeks have labs": every row that has the word
        foreach (Match m in Regex.Matches(question, @"[A-Za-z]{3,}|小测|考试|作业|实验|报告|测验|复习", Loose))
        {
            var word = m.Value.Length > 3 && m.Value.EndsWith("zzes", StringComparison.OrdinalIgnoreCase) ? m.Value[..^3] : m.Value.Length > 3 ? m.Value.TrimEnd('s', 'S') : m.Value;
            if (word.Length < 2 || Regex.IsMatch(word, @"^(?:week|which|what|have|has|with|are|the|and|for|plan|course|does|there|when|that|this|any|our|you|all|test)$", Loose)) continue;
            if (plan.Weeks.Where(w => Bare(w.Text).Contains(word, StringComparison.OrdinalIgnoreCase)).OrderBy(w => w.Week).ToList() is { Count: > 0 and <= 8 } rows9)
                add("where", zh ? $"写到「{word}」的有：{string.Join("；", rows9.Select(w => $"第 {w.Week} 周 {Bare(w.Text)}"))}。" : $"The weeks with \"{word.ToLowerInvariant()}\": {string.Join("; ", rows9.Select(w => $"week {w.Week} ({Bare(w.Text)})"))}.");
        }

        foreach (var (name, at) in placed.Take(2)) if (at is { } a) Sides(a.Week, name);
        if (order.Count > 1)
        {
            var open = unplaced.Count > 0 ? zh ? $"；{List(unplaced, true)}在第几周没写" : $"; the plan gives no week for {List(unplaced, false)}" : string.Empty;
            if (Regex.IsMatch(question, @"\blast\b|\blatest\b|最后|最晚", Loose)) add("order", zh ? $"考试和作业里最后的是{order[^1].Name}（第 {order[^1].Week} 周）；按先后：{Told(order)}{open}。" : $"The last of the tests and the work is {order[^1].Name} (week {order[^1].Week}); in order: {Told(order)}{open}.");
            else add("order", zh ? $"考试和作业里最早的是{order[0].Name}（第 {order[0].Week} 周）；按先后：{Told(order)}{open}。" : $"The first of the tests and the work is {order[0].Name} (week {order[0].Week}); in order: {Told(order)}{open}.");
        }

        // the topics, each with its week: "when do we do joins"
        if (plan.Weeks.GroupBy(w => w.Week).Select(g => (Week: g.Key, Its: order.Where(o => o.Week == g.Key).Select(o => o.Name).ToList(), Text: string.Join(zh ? "；" : "; ", g.Select(x => Bare(x.Text))))).ToList() is var each9 && each9.Max(e => e.Its.Count) is > 0 and var most9)
            add("busy", zh ? $"考试、作业最多的一周是{string.Join("和", each9.Where(e => e.Its.Count == most9).Take(4).Select(e => $"第 {e.Week} 周（{e.Text}）"))}。" : $"The week{(each9.Count(e => e.Its.Count == most9) > 1 ? "s" : string.Empty)} with the most tests and work: {string.Join("; ", each9.Where(e => e.Its.Count == most9).Take(4).Select(e => $"week {e.Week} ({e.Text})"))}.");
        if (weeks.Count == 0 && topics.Count == 0 && placed.All(p => p.At is null)) foreach (var row in plan.Weeks.OrderBy(w => w.Week).Take(14)) add("topic", zh ? $"第 {row.Week}{(row.Until is { } u ? $"–{u}" : string.Empty)} 周：{Bare(row.Text)}。" : $"Week {row.Week}{(row.Until is { } v ? $"–{v}" : string.Empty)}: {Bare(row.Text)}.");
        var none = Enumerable.Range(1, Math.Max(0, last - 1)).Where(w => In(w) is null).ToList();
        if (none.Count > 0) add("none", zh ? $"计划里没写内容的周：第 {string.Join("、", none)} 周。" : $"The plan has nothing for week{(none.Count > 1 ? "s" : string.Empty)} {string.Join(", ", none)}.");
        add("ends", zh ? $"计划写到的最早一周是第 {first} 周：{In(first)}；最后一周是第 {last} 周：{In(last)}。" : $"The first week in the plan is week {first}: {In(first)}; the last one is week {last}: {In(last)}.");
    }

    private static readonly Regex LateBeyond = new(@"(?:超过|多于|不止|过了)\s*(?:\d{1,2}|[一二两三四五六七])\s*天|(?:\d{1,2}|[一二两三四五六七])\s*天(?:以上|之后|以后|多(?!扣|少|占|罚|算))|\b(?:more\s+than|over|after|beyond|past|longer\s+than)\s+(?:\d{1,2}|one|two|three|four|five|six|seven)\s+days?\b", Loose);

    private static void Late(Plan plan, string question, bool zh, Action<string, string?> add)
    {
        if (plan.Late is var (rate, unit, most, line))
        {
            var u = unit is "%" or "％" or "percent" ? "%" : zh ? " 分" : " marks";
            // a negative number stands for "up to so many days", which leaves open what comes after them
            var until = most is { } m ? Math.Abs(m) : 0;
            var asked = Regex.Matches(question, @"\b(\d{1,2}|one|two|three|four|five|six|seven)\s+(?:days?|(?=instead|or\b|late))|\b(?:instead\s+of|than|or)\s+(\d{1,2}|one|two|three|four|five|six|seven)\b|(\d{1,2}|[一二两三四五六七])\s*天", Loose).Select(x => Number(x.Groups.Values.Skip(1).First(g => g.Success).Value)).Where(n => n > 0).Distinct().OrderBy(n => n).ToList();
            // 「迟交超过三天呢」, "does late work after 3 days get zero": the day behind them (12-28: the price of three days was told)
            if (asked.Count == 1 && LateBeyond.IsMatch(question)) asked = [asked[0] + 1];
            var shown = asked.Count > 0 ? Math.Max(asked[^1], Math.Min(until == 0 ? 3 : until, 5)) : until == 0 ? 3 : Math.Min(until, 7);
            string Costs(int d) => zh ? $"{d} 天扣 {rate * d}{u}" : $"{d} day{(d > 1 ? "s" : string.Empty)} cost{(d > 1 ? string.Empty : "s")} {rate * d}{u}";
            string Over(int d) => zh ? most < 0 ? $"计划里最多写到迟交 {until} 天，{d} 天怎么算没写。" : $"超过 {until} 天就不收了，{d} 天交不了。" : most < 0 ? $"The plan speaks of up to {until} days; it does not say what {d} days cost." : $"Nothing is accepted after {until} day{(until > 1 ? "s" : string.Empty)}, so {d} days is too late.";
            if (asked.Count > 1 && asked.All(d => until == 0 || d <= until)) add("late-diff", zh ? $"{string.Join("，", asked.Select(Costs))}；迟交 {asked[^1]} 天比 {asked[0]} 天多扣 {rate * (asked[^1] - asked[0])}{u}。" : $"{string.Join(", ", asked.Select(Costs))}: {asked[^1]} days late cost {rate * (asked[^1] - asked[0])}{u} more than {asked[0]}.");
            else foreach (var d in asked) add("late-days", (until == 0 || d <= until ? zh ? $"晚交 {d} 天扣 {rate * d}{u}（每天 {rate}{u}）。" : $"{d} day{(d > 1 ? "s" : string.Empty)} late costs {rate * d}{u} ({rate}{u} a day)." : Over(d)) + (zh ? $"资料里写的是「{line}」。" : $" The material says: \"{line}\"."));
            if (until > 0) add("late-most", zh ? $"迟交最多扣到 {rate * until}{u}（{until} 天）。" : $"The most that late work can cost is {rate * until}{u} ({until} days).");
            add("late-table", zh ? $"迟交：{string.Join("，", Enumerable.Range(1, Math.Min(shown, 7)).Where(d => until == 0 || d <= until).Select(Costs))}。" : $"Late work: {string.Join(", ", Enumerable.Range(1, Math.Min(shown, 7)).Where(d => until == 0 || d <= until).Select(Costs))}.");
            add("late-until", until > 0 ? most < 0 ? zh ? $"最多 {until} 天：计划里写的是「{line}」。超过 {until} 天还收不收没写。" : $"Up to {until} days: the plan says \"{line}\". It does not say what happens after them." : zh ? $"最多 {until} 天，超过就不收了。计划里写的是「{line}」。" : $"At most {until} day{(until > 1 ? "s" : string.Empty)}: the plan says \"{line}\"." : zh ? "计划里没写最多能迟交几天。" : "The plan does not say how many days late are allowed at most.");
            add("late-rule", zh ? $"计划里写的迟交规定是：「{line}」。" : $"The rule in the plan: \"{line}\".");
        }
        else foreach (var k in new[] { "late-rule", "late-table" }) add(k, zh ? $"计划里写的迟交规定是：「{plan.LateLine}」。" : $"The rule in the plan: \"{plan.LateLine}\".");
        if (!Extension.IsMatch(plan.Text)) add("late-open", zh ? "计划里没写什么情况可以不扣分，也没写能不能延期。" : "The plan does not say when nothing is taken off, or whether there can be an extension.");
    }

    private static int Number(string s) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : s.ToLowerInvariant() switch { "one" or "一" => 1, "two" or "二" or "两" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, "six" or "六" => 6, "seven" or "七" => 7, _ => 0 };

    /// <summary>A row without its own week: "Week 5 SQL joins; Quiz 1" is "SQL joins; Quiz 1".</summary>
    internal static string Bare(string row) => Regex.Replace(row, @"^\s*(?:weeks?\s*\d{1,2}(?:\s*[-–]\s*\d{1,2})?|第\s*[\d一二三四五六七八九十]{1,3}(?:\s*[-–至到]\s*[\d一二三四五六七八九十]{1,3})?\s*周)\s*[:：.、-]?\s*", string.Empty, Loose).Trim().TrimEnd('。', '.', ';', '；');

    // ---------- the question to the model ----------

    internal const string AskEn = "You match a student's question with the one sentence that answers it. All the sentences are true. Write the number of the sentence that answers exactly what is asked. If none of them answers it, write 0.",
        AskZh = "你把学生的问题和能回答它的那一句对上。每一句都是对的。写出正好回答这个问题的那一句的编号。没有一句能回答，就写 0。";

    internal static string User(IReadOnlyList<string> facts, string question, bool zh) => string.Join("\n", facts.Select((f, i) => $"{i + 1}. {f}")) + (zh ? "\n\n问题：" : "\n\nQuestion: ") + question.Trim();

    internal static ConstrainedOutput Form(int count) => new(
        "root ::= \"{\\\"n\\\": \" n \"}\"\nn ::= " + string.Join(" | ", Enumerable.Range(0, count + 1).Select(i => $"\"{i}\"")),
        $"{{\"type\":\"object\",\"properties\":{{\"n\":{{\"type\":\"integer\",\"enum\":[{string.Join(",", Enumerable.Range(0, count + 1))}]}}}},\"required\":[\"n\"]}}", 12);

    internal static int Picked(string? raw, int count) => Regex.Match(raw ?? string.Empty, @"\d+") is { Success: true } m && int.TryParse(m.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= count ? n : 0;
}
