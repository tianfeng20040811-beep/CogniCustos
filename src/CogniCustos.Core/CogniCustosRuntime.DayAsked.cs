using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 22a, Q1 (12-17): what the sentence asks about the student's own days: what is on them, or whether the student is free. Only when nothing else
/// is in it: "图书馆明天有什么活动" and "what do I have to bring on Friday" are about something else and go on as before.
/// </summary>
/// <param name="Part">The part of the day asked about, from and to as "HH:mm"; the whole day when it says none.</param>
/// <param name="Free">Asked whether they are free, not what is on.</param>
/// <param name="Of">"class" or "exam" when asked about those: with none of them in the calendar, the timetable may be among the student's materials.</param>
/// <param name="Thing">The thing asked about, in the student's own word ("课", "会", "class"), for the add button's name; empty when none was (Fable 12-19 11:17).</param>
public sealed partial record DayAsked(IReadOnlyList<DateTime> Days, (string From, string To, string Zh, string En)? Part, bool Free, string Of, string Thing = "")
{
    public const int MostDays = 14, MostListed = 31;

    /// <summary>No day was said; the days are the program's reading. After a notice was pasted such a question is more likely about the notice.</summary>
    public bool Assumed { get; init; }

    /// <param name="before">What the turn before asked: "那后天呢", "and on Sunday?", "晚上呢" ask the same about another day or another part of it.</param>
    public static DayAsked? Read(string? message, DateTime today, DayAsked? before = null)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is 0 or > 60 || said.Contains('\n')) return null;
        if (AboutYou.IsMatch(said) || Says.IsMatch(said)) return null;
        said = Regex.Replace(Shorten(said), @"(周|星期|礼拜)六日", "$1六和$1日");
        // "明后两天", "今明两天", "明后天", "下周的周三", "this week and next": the short forms of two days, a weekday or two weeks (real window, 12-23)
        said = Regex.Replace(said, @"今明后三?天", "今天明天和后天");
        said = Regex.Replace(said, @"(?<![说声证表清])([今明])([明后])[两二]?天", m => m.Groups[1].Value == m.Groups[2].Value ? m.Value : $"{m.Groups[1].Value}天和{m.Groups[2].Value}天");
        said = Regex.Replace(said, @"(下下?个?)(周|星期|礼拜)的?(?:周|星期|礼拜)([一二三四五六日天])", "$1$2$3");
        said = Regex.Replace(said, @"\b(this\s+week(?:end)?\s+and\s+(?:the\s+)?next)(?=\s*(?:[?.!,]|$))", "$1 week", RegexOptions.IgnoreCase);
        said = Regex.Replace(said, @"\b((?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+(?:of\s+)?next\s+week\b|\bnext\s+week\s+(?:on\s+)?((?:mon|tues|wednes|thurs|fri|satur|sun)day)\b", "next $1$2", RegexOptions.IgnoreCase);
        said = Regex.Replace(said, @"\bbetween\s+(\d{1,2}(?:[:.]\d{2})?)\s*([ap]m)?\s+and\s+(\d{1,2}(?:[:.]\d{2})?)\s*([ap]m)\b", "$1$2 - $3$4", RegexOptions.IgnoreCase);
        said = WithoutReason(said);
        (said, var between) = Plain(said, today);
        if (said.EndsWith(NoEnd, StringComparison.Ordinal)) return null; // "周五以后有什么安排": no last day to list
        var free = AsksFree.IsMatch(said);
        var due = AsksDue.IsMatch(said);
        var again = before is not null && !free && !due && !AsksWhat.IsMatch(said) && !said.Contains('吧');
        if (!free && !again && !due && !AsksWhat.IsMatch(said)) return null;
        if (again) said = Regex.Replace(said, @"\b(?:what|how)\s+about\b", " ", RegexOptions.IgnoreCase);
        var days = DaysOf(said, today, between);
        if (days.Count == 0 && again && NextDay.IsMatch(said)) days = [before!.Days[^1].AddDays(1)];
        if (days.Count == 0 && before is { Days.Count: 1 } && !WhichDay.IsMatch(said) && (PartOfDay.IsMatch(said) || ImageEvents.TimeOf(said) is not null || SameDay.IsMatch(said))) days = before.Days.ToList();
        var same = days.Count == 0 && free && Follows(said, before);
        if (same) days = before!.Days.ToList();
        // no day said ("下午有课吗", "我什么时候有空", "what's due"): today for a part of it, else the seven days from today (ruling 2 of 12-23)
        var assumed = days.Count == 0;
        if (days.Count == 0 && !again && !Gone.IsMatch(said))
            days = PartOfDay.IsMatch(said) && !WhichDay.IsMatch(said) || Shortly.IsMatch(said) ? [today]
                : due ? DueWord.IsMatch(said) ? Week7() : days
                : Mine.IsMatch(said) && (free || OwnThing.IsMatch(said)) ? Week7() : days;
        if (days.Count is 0 or > MostListed || free && days.Count > MostDays) return null;
        List<DateTime> Week7() => Enumerable.Range(0, 7).Select(i => today.AddDays(i)).ToList();

        var left = IntentFrame.WithoutDatesAndTimes(Around.Replace(said, " "));
        foreach (var cut in new[] { AsksFree, AsksDue, due ? DueLeft : AsksDue, AsksWhat, Spans, Week, PartOfDay, Shortly, NextDay, HourAlone, Glue }) left = cut.Replace(left, " ");
        if (Regex.Replace(left, @"[\s\p{P}\p{S}]", string.Empty).Length > 0) return null;

        var part = PartIn(said, days) ?? (same ? before!.Part : null);
        return new DayAsked(days, part, again ? before!.Free : free, again ? before!.Of : due ? "due" : Exam.IsMatch(said) ? "exam" : Class.IsMatch(said) ? "class" : string.Empty,
            again ? before!.Thing : ThingIn(said)) { Assumed = assumed };
    }

    /// <summary>
    /// Fable 12-19 11:17 (22a 9.4): the thing a question asks about, in the student's own word and one of a short list, taken from the asking words alone
    /// ("有课吗", "几点开会", "do I have a class"), never from the rest of the sentence: in "明天下午三点会有空吗" the 会 is no thing. English plurals go singular.
    /// </summary>
    private static string ThingIn(string said)
    {
        if (AsksWhat.Match(said) is not { Success: true } asking || ThingWord.Match(asking.Value) is not { Success: true } thing) return string.Empty;
        var word = thing.Value;
        return word.ToLowerInvariant() switch { "classes" => word[..^2], "quizzes" => word[..^3], "lectures" or "meetings" or "exams" or "tests" => word[..^1], _ => word };
    }

    /// <summary>The entry is one of those asked about.</summary>
    public bool Has(string title) => Of.Length == 0 || (Of == "exam" ? Exam : Of == "due" ? DueTitle : ClassTitle).IsMatch(title);

    /// <param name="between">The days of a stretch between two days (<see cref="Plain"/>).</param>
    private static List<DateTime> DaysOf(string said, DateTime today, IReadOnlyList<DateTime> between)
    {
        var days = ImageEvents.DatesIn(said, today).Select(d => d.Date.Date).Concat(between).ToList();
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        void Add(Regex words, DateTime from, int count)
        {
            if (words.IsMatch(said)) days.AddRange(Enumerable.Range(0, count).Select(i => from.AddDays(i)));
        }

        // every span the sentence names, not the first one found: "这周和下周" told only of next week (real window, 12-23)
        if (days.Count == 0 || AndWeek.IsMatch(said))
        {
            Add(Weekend, monday.AddDays(5), 2);
            Add(NextWeekend, monday.AddDays(12), 2);
            Add(ThisWeek, monday, 7);
            var month = new DateTime(today.Year, today.Month, 1);
            Add(ThisMonth, month, DateTime.DaysInMonth(month.Year, month.Month));
            Add(NextMonth, month.AddMonths(1), DateTime.DaysInMonth(month.AddMonths(1).Year, month.AddMonths(1).Month));
            if (NamedMonth.Match(said) is { Success: true } named && (named.Groups["n"].Success ? SpokenTimes.NumberIn(named.Groups["n"].Value) ?? 0
                    : Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.MonthNames, m => m.Equals(named.Groups["en"].Value, StringComparison.OrdinalIgnoreCase)) + 1) is >= 1 and <= 12 and var which)
            {
                var first = new DateTime(today.Year + (which < today.Month || named.Groups["next"].Success ? 1 : 0), which, 1);
                days.AddRange(Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month)).Select(i => first.AddDays(i)));
            }

            Add(MonthEnd, month.AddMonths(1).AddDays(-7), 7);
            Add(NextWeek, monday.AddDays(7), 7);
            Add(AfterNextWeek, monday.AddDays(14), 7);
            Add(TwoWeeks, today, MostDays);
            Add(OneWeek, today, 7);
            if (FewDays.Match(said) is { Success: true } few) days.AddRange(Enumerable.Range(0, HowMany(few.Groups["n"].Value)).Select(i => today.AddDays(i)));
        }

        if (days.Count == 0) Add(Soon, today, 7);
        return days.Where(d => d >= today).Distinct().Order().ToList();
    }

    /// <summary>"这两天" and "next two days" are today and the two after it; "这几天" and "the next few days" a week, and the answer names its first and last day.</summary>
    private static int HowMany(string said)
    {
        var n = "零一二三四五六七八九十".IndexOf(said.Replace('两', '二'), StringComparison.Ordinal) is var at and > 0 && said.Length == 1 ? at
            : int.TryParse(said, out var digits) ? digits
            : said.ToLowerInvariant() switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "ten" => 10, var some => some.StartsWith("couple", StringComparison.Ordinal) ? 2 : 6 };
        return n >= MostListed ? MostListed + 1 : Math.Clamp(n + 1, 2, MostListed);
    }

    /// <summary>
    /// The question is about the student's own days, though more stands in it than <see cref="Read"/> takes: an answer with an hour or a day that is in
    /// none of their plans is then made up (real window, 12-23: 「这几天我都有啥事儿」 got three entries nobody has). Not when they ask how to do something.
    /// </summary>
    public static (IReadOnlyList<DateTime> Days, bool Free)? OwnDays(string? message, DateTime today)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is 0 or > 60 || said.Contains('\n') || !Mine.IsMatch(said) || HowTo.IsMatch(said) || Says.IsMatch(said)) return null;
        (said, var between) = Plain(Shorten(said), today);
        if (said.EndsWith(NoEnd, StringComparison.Ordinal)) return null;
        var free = AsksFree.IsMatch(said);
        if (!free && !AsksWhat.IsMatch(said)) return null;
        var days = DaysOf(said, today, between);
        return (days.Count is > 0 and <= MostDays ? days : Enumerable.Range(0, 7).Select(i => today.AddDays(i)).ToList(), free);
    }

    private static readonly Regex Mine = Words(@"我|咱|\b(?:i|i'm|my|we|our)\b"),
        HowTo = Words(@"怎么(?!样)|如何|建议|合适|复习|备考|计划|规划|推荐|带|交|准备|\b(?:how\s+(?:do|should|can|to)|should|suggest\w*|recommend\w*|best|revis\w*|study|plan(?!s|ned)|have\s+to|need\s+to|bring|submit|prepare)\b");

    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AsksFree = Words(
        @"(?:哪[天几]天?|什么时候|几点)?(?:有没有|有|没有?|得)(?:空(?:闲|档)?|时间)(?:吗|嘛|没有?|不|么|呢)?|忙不忙|忙[吗么]|忙不(?=[?？\s]*$)|空不空|空着?[吗么]|空着没|忙得过来(?:吗|么|不)|(?:能|可以)?(?:抽|腾)得?出?(?:点|些)?(?:时间|空)来?(?:吗|么|不)|(?:哪几?天|什么时候)(?:比较|最|更)?(?:闲|空|忙|不忙|轻松)|最(?:忙|闲|空|轻松)的?是?(?:哪几?天)|方便[吗么]|方不方便|没(?:有)?(?:什么)?(?:事(?:情|儿)?|课|安排)吧(?=[?？\s]*$)|(?:可以|能)约(?:人|同学|朋友)?[吗么]|\bi'm\s+(?:free|busy|available)\b(?=[^?]*\?\s*$)"
        + @"|(?:是不是)?(?:被|都|全)*(?:(?<!安)排|占|塞)?满(?:了|不满)?(?:吗|么|没有?)|是不是(?:被|都|全)*(?:排|占)满了?|有没有被占|(?<=哪天)没(?:有)?(?:课|事|安排)"
        + @"|\bis\b(?=.*\b(?:free|busy|available|full|packed|clear)\b)|(?<!\bi\s+am\s+|\bi'm\s+)\b(?:free|busy|available)\b(?=[^?]*\?\s*$)|\bdo\s+(?:i|we)\s+(?:have|get)\s+(?:any\s+|some\s+|a\s+)?(?:(?:free|spare)\s+)?(?:time|break)(?:\s+off)?\b"
        + @"|\b(?:am|are)\s+(?:i|we)\s+(?:booked|tied\s+up|occupied)(?:\s+up)?\b|\bhow\s+(?:packed|full)\b"
        + @"|\b(?:am|will|are|when|which\s+days?|what\s+days?)\s+(?:am\s+)?(?:i|we)\s+(?:be\s+)?(?:free|busy|available)\b|\bhow\s+busy\b|\b(?:lapang|sibuk)\b");

    // what the student has on: 安排, 事, 事儿, 课, 要做的, 要忙的事, with 什么 or 啥 in front or 吗 behind
    private const string Meet = "(?:讲座|实验课?|辅导课?|习题课|小组会|组会|会议|例会|班会)",
        Own = "(?:活动安排|活动|安排|日程|行程|事(?:情|儿|项)?|东西|课程?|" + Meet + "|会)", ToDo = "(?:需?要|得|该)(?:做|干|办|忙活?|处理|弄|搞)",
        ToAsk = "(?:" + Own + "(?:" + ToDo + "的?)?(?:(?:和|跟|与|及|或者?|还有|、)" + Own + ")?|" + ToDo + "(?:的(?:事(?:情|儿)?)?)?)",
        Ask = "(?:吗|嘛|没有?|么|不)", Asked = "(?:吗|嘛|没有?|么|不|(?=\\s*[?？]))", Timed = "(?:" + Meet + "|课|会|考试|测验|小测|安排)", AtEnd = @"(?=[啊呀呢吧哈\s]*[?？。！!]*\s*$)";

    private static readonly Regex AsksWhat = Words(
        // 12-24: the rest of the common ways: 干嘛, a bare 日程 at the end, 上课吗, 第一节课几点, 课多不多, 有个会吗, 还有啥没干
        "(?:都|还)?(?:有|剩)下?(?:什么|啥|哪些)" + ToAsk + "?(?=没(?:过|干|做|完|弄|结束))|(?:需?要|得|该)?干(?:嘛|吗|啥子?)|(?:需要|得|该)(?:做|干|忙)些?(?:什么|啥)"
        + "|(?<!帮我|给我|帮忙|[你来去想要能再先])(?:的)?(?:安排|日程|行程|课表|日历)" + AtEnd + "|(?:的)?" + Timed + "(?:多不多|多[吗么]|满不满|满[吗么]|紧不紧|紧[吗么])|事(?:情|儿)?(?:多不多|多[吗么])|紧不紧"
        + "|(?:要|用|需要)?(?:上课|开会|考试|上学|去学校)(?:吗|么|嘛|不)" + AtEnd + "|上不上课|开不开会|考不考试|(?:是不是)(?:还)?(?:要|有)?(?:一?[个场节堂])?" + Timed + "(?![\\w])"
        + "|(?:是不是)(?:要|得)去?(?:上课|开会|考试|上学)|都?(?:安?排|记|放|加)了(?:些|点)?(?:什么|啥|哪些)" + AtEnd + "|(?:的)?" + Timed + "还(?:开|上|有|在|考)(?:吗|么|不)" + AtEnd + "|(?:需?要|得)去(?:哪些地方|哪儿|哪里|哪)" + AtEnd
        + "|(?:都|还)?(?:有|剩)下?几[个件节场门]" + Timed + "|(?:有没有|有)约(?:吗|没有?|么)?" + AtEnd + "|哪几?天都?有(?:课|会|事|考试|安排)" + AtEnd + "|要不要去?(?:上课|上学|学校|开会)|怎么安排的" + AtEnd + "|有(?:课|会|事|考试|安排)不" + AtEnd + "|(?:的)?(?:安排|日程|行程)(?=(?:给我|帮我)?(?:念|说|讲|列|报|发)(?:一?下|一遍|出来|给我听?)?[吧呗\\s]*[?？。]?\\s*$)"
        + "|有(?:没有)?(?:一?[个场节堂])" + Timed + Ask + "|(?:有没有" + Meet + "|有" + Meet + Asked + ")" + AtEnd
        + "|(?:的)?(?:第[一二三四]|(?:最早|最晚|最后)的?那?一?|头一?)?(?:件|个|节|堂|场)?(?:" + Timed + "|事(?:情|儿)?)都?(?:是)?在?(?:几点|哪几?天|什么时候|啥时候|哪里?|哪儿|什么地方|哪个(?:教室|地方|楼)|什么|啥)(?:开始|结束|上|开|考)?" + AtEnd
        + "|几点(?:的课|下课|有会|有事|开始上课|结束)|(?:的)(?:课|会|考试)(?:是(?:什么|啥)|有哪些)|第[一二三]节是什么课"
        + "|(?:都|还)?有(?:[些点]?(?:什么|啥子?)|哪些|几[个件节门])" + ToAsk + "|(?:有没有|没有)(?:什么|啥子?)?" + ToAsk + "|有" + ToAsk + "(?:吗|嘛|没有?|么)"
        + @"|(?:都|还)?有(?:什么|哪些|啥)(?:活动安排|[呢呀啊]?(?=[？?。\s]*$))|(?:有没有(?:考试|测验|小测)|(?:没有|有)(?:考试|测验|小测)(?:吗|嘛|没有?|么|(?=\s*[?？])))|(?:都|还)?(?:有|要考)(?:什么|哪些|啥|几[场个门])(?:考试|测验|小测)?|几点(?:开会|上课|考试|有课)"
        + @"|(?:的)?(?:安排|日程|课表)(?:是什么|是啥|有哪些|怎么样|呢)|(?:什么|哪些|啥)(?:安排|日程|课)|要(?:做|干|忙)些?(?:什么|啥)|干什么|(?:的)(?:安排|日程)$"
        + @"|\bwhat(?:'?s|\s+is)\s+(?:on|planned|happening|coming\s+up|up)\b|\bwhat\s+(?:do|have)\s+i\s+(?:have|got)(?:\s+(?:on|planned))?\b|\b(?:do|have)\s+i\s+(?:have|got)\s+(?:anything|something|any\s+(?:classes|plans|meetings)|(?:a\s+)?class(?:es)?|plans)(?:\s+(?:on|planned))?\b"
        + @"|\b(?:do|have)\s+i\s+(?:have|got)\s+(?:an?\s+|any\s+)?(?:exams?|tests?|quiz(?:zes)?)\b|\bwhat\s+time\s+is\s+my\s+(?:class|lecture|meeting|exam|test|quiz)\b"
        + @"|\bwhat\s+do\s+i\s+(?:have|got)\s+(?:coming\s+up|to\s+do)\b|\bwhat\s+do\s+i\s+need\s+to\s+do\b|\bwhat\s+am\s+i\s+doing\b|\b(?:what(?:'?s|\s+is|\s+are)\s+)?(?:my|the)\s+(?:schedule|calendar|timetable|agenda|diary|plans?)\b"
        + @"|'s\s+(?:schedule|calendar|timetable|agenda|plans?)\b|(?<=\b(?:show|see|check|open|view)\b.*)\b(?:schedule|calendar|timetable|agenda|plans)\b|^(?:schedule|agenda|timetable|plans)\s+(?=for\b)"
        + @"|\b(?:any|got\s+any|is\s+there|are\s+there|do\s+i\s+have|have\s+i\s+got)\s+(?:any\s+|an?\s+)?(?:plans|" + ThingEn + @")\b|\b(?:when|where|what\s+time)(?:'?s|\s+is|\s+are)\s+(?:my|the|our)\s+(?:next\s+|first\s+|last\s+)?(?:" + ThingEn + @")\b"
        + @"|\bdo\s+i\s+(?:have|need)\s+to\s+(?:be|go)\s+(?:anywhere|somewhere|(?:to\s+)?(?:class|school|campus))\b|\bwhat(?:'?s|\s+is)\s+left\b|\b(?:show|see|check)\s+(?:me\s+)?my\s+(?:day|week|weekend)\b|\banything\s+(?:important|special|big|else)\b|\b(?:how\s+many|what|which)\s+(?:" + ThingEn + @")\s+(?:do|have)\s+i\s+(?:have|got)\b|\bwhen\s+do\s+i\s+have\s+(?:" + ThingEn + @")\b|\bwhat\s+i(?:'ve|\s+have)(?:\s+got)?(?:\s+on)?\b|\bwhat\s+time\s+do\s+i\s+(?:start|finish)\b|\bam\s+i\s+doing\s+(?:anything|something)\b"
        + @"|\bwhat(?:'?s|\s+is|\s+does)\b(?=.*\blike\b)|\b(?:look(?:ing)?\s+)?like\b|\bhow(?:'?s|\s+is|\s+does)\b(?=.*\b(?:my|look)\b)|\bwhat(?:'?s|\s+is)\s+going\s+on\b|^(?:got\s+)?anything(?:\s+(?:on|planned|going\s+on|happening|coming\s+up))?\b"
        + @"|\b(?:is\s+there\s+)?(?:anything|something)\s+(?:on|planned|going\s+on|happening|coming\s+up)\b|\b(?:what|how)\s+(?:does|is)\s+my\b|\blook(?:ing)?(?:\s+like)?\b|\bada\s+(?:apa|kelas|kuliah|ujian)\b");

    private const string ThingEn = "class(?:es)?|lectures?|tutorials?|labs?|seminars?|(?:group\\s+)?meetings?|exams?|tests?|quiz(?:zes)?|midterms?";

    // what is due (ruling 1898, 5: "周五要交什么" is the student's own day as well). Not "do I have to submit on Friday": that asks whether
    private static readonly Regex AsksDue = Words(
        "(?:都|还)?有?(?:什么|哪些|啥|多少|几[个份项件])(?:作业|任务|报告|功课|东西|事)?(?:是)?(?:快|需?要|得|该)*(?:交|到期|截止)(?:的)?(?:作业|任务|报告|东西)?" + "|(?:需?要|得|该)交(?:些?(?:什么|啥)|哪些)(?:作业|东西)?"
        + "|(?:有没有|(?:没有|有)(?=.*(?:吗|嘛|没|么|不|[?？])\\s*[?？]?\\s*$))(?:什么|啥)?(?:作业|任务|报告|功课|东西)?(?:快|需?要|得|该)*(?:交|到期|截止)的?(?:作业|任务|报告|东西)?(?:吗|嘛|没有?|么|不)?" + "|(?:都|还)?(?:有没有|有)(?:什么|哪些|啥|几个)?(?:作业|任务|功课|截止日期?|ddl|deadlines?)" + Ask + "?(?=[?？\\s]*$)"
        + "|交(?:些?(?:什么|啥)|哪些)(?:作业|东西)?(?=[啊呀呢]*[?？\\s]*$)|(?:都|还)?有?(?:什么|哪些|啥)(?:作业|任务|报告|功课)(?=.*(?:交|到期|截止)的?[?？\\s]*$)|(?<=(?:什么|哪些|啥)(?:作业|任务|报告|功课).*)(?:需?要|得|该)*(?:交|到期|截止)的?(?=[?？\\s]*$)|(?:需?要|得|该|用)交(?:作业|东西|报告|功课)(?:吗|么|不)"
        + "|(?:什么|哪些|啥)(?:作业|任务|功课|ddl)(?=[?？\\s]*$)|(?:的)?(?:作业|任务|ddl|截止日期?)(?:有哪些|是哪些|是什么)|(?:需?要|得|该)交几[份个项](?:作业|报告|任务)?"
        + @"|\b(?:what(?:'?s|\s+is|\s+are|\s+do\s+i\s+have)?|which|anything|something|any|is|are)\b(?=.*\b(?:due|deadlines?)\b)|\b(?:what|which|any)\s+(?:assignments?|homework|tasks?)\b|\b(?:assignments?|homework|tasks?)\b(?=.*\bdue\b)|\bdo\s+i\s+have\s+any\s+(?:assignments?|homework|tasks?)\b|\bwhat\s+do\s+i\s+(?:need|have)\s+to\s+(?:hand\s+in|submit|turn\s+in)\b|\bhow\s+many\s+(?:things|tasks|assignments)\b(?=.*\bdue\b)"),
        DueTitle = Words(@"交(?!流|通|换|友|谈|接|往|易|叉|互)|截止|作业|\b(?:due|deadline|submit|submission|hand\s+in|assignment|homework)\b");

    private static readonly Regex ThingWord = Words(@"讲座|实验课?|辅导课?|习题课|小组会|组会|会议|课|会|考试|测验|小测|\b(?:class(?:es)?|lectures?|tutorials?|labs?|seminars?|meetings?|exams?|tests?|quiz(?:zes)?|kelas|kuliah|ujian)\b");

    // "你今天忙吗", "are you free tomorrow": about the assistant
    private static readonly Regex AboutYou = Words(@"^[^我咱]*(?<!帮|给|问)你(?:们)?(?=今|明|后|昨|这|下|周|星期|礼拜|最近|有|忙|要|得|都|晚|早|在|呢|\d)[^我咱]*$|\b(?:are|do|have|will|did|can|could)\s+you\s+(?:be\s+)?(?:have|free|busy|available|doing)\b|\bwhat\s+are\s+you\b");

    // an hour with no half of the day ("周五3点有空吗"): the whole day is told, which has both
    private const string OneDayZh = @"(?:\d{1,2}\s*月\s*\d{1,2}\s*[日号]?|\d{1,2}\s*[日号]|(?:这|本|下下|下|上)?个?(?:周|星期|礼拜)[一二三四五六日天]|大后天|今天|明天|后天|昨天)",
        MonthEn = @"(?:jan|feb|mar|apr|may|jun|jul|aug|sept?|oct|nov|dec|mac|mei|julai|ogos|okt|dis)[a-z]*",
        OneDayEn = @"(?:\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + MonthEn + @"|" + MonthEn + @"\s+\d{1,2}(?:st|nd|rd|th)?|(?:next\s+|this\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|esok|lusa|hari\s+ini|(?:isnin|selasa|rabu|khamis|jumaat|sabtu|ahad))";

    /// <summary>「考试是12月20日吗」, "is the final on 20 December?": whether a thing is on a day. No page of the guide says that, whatever words they share (12-25).</summary>
    private static readonly Regex Whether = Words(@"^(?:请问|那么?|所以|[\s，,])*[^，,。！？?\n]{1,20}?(?:是不是|是|在|定在|安排在|放在|改到了?|改成了?)\s*在?\s*" + OneDayZh + @"[^，,。！？?\n]{0,8}?(?:吗|么|嘛|吧|对吗|对吧)[？?]?$|^[^，,。！？?\n]{1,20}?是不是\s*在?\s*" + OneDayZh + @"[^，,。！？?\n]{0,8}[？?]?$"
        + @"|^(?:(?:so|and|then|adakah)\s+)*(?:(?:is|are|was|will)\s+)?(?:the\s+|my\s+|our\s+)?[^,?\n]{2,40}?\s+(?:be\s+)?(?:due\s+)?(?:(?:on|pada)\s+)?" + OneDayEn + @"(?:\s+(?:right|correct|kan))?\s*[?？]$");

    public static bool WhetherOn(string? message) => (message ?? string.Empty).Trim() is { Length: > 4 and < 70 } t && Whether.IsMatch(t) && !AskedHow.IsMatch(t);

    private static readonly Regex AskedHow = Words(@"怎么|如何|能不能|可不可以|可以|\b(?:how|can|could|bagaimana|boleh)\b");

    private static readonly Regex HourAlone = Words(@"(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|钟|整|多|" + SpokenTimes.MinuteWords + @")?(?:(?:到|至|-)(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*点(?:半|钟|" + SpokenTimes.MinuteWords + @")?)?(?:左右|以后|之后|后|以前|之前|前)?|\b(?:at|around|about|by|after|before)\s+\d{1,2}(?!\s*(?:am|pm|[:.\d]))\b"),
        // what stands behind a full question is only why it is asked: "周五下午有空吗，想约同学打球"
        Reason = Words(@"(?<=[吗么没呢呀啊?？，,])\s*[?？，,。]?\s*(?:我)?(?:(?:想|打算|准备|计划|要)(?:约|去|跟|和|找|出去|回家|睡|休息|见|请)|能不能(?:睡|休息|出去|回家)|好(?:去|约)|\b(?:i\s+want|i'd\s+like|i\s+would\s+like|thinking\s+of|so\s+i\s+can|because)\b)[^?？]*[?？。]?\s*$"),
        Around = Words(@"(?<=[点\d半钟时分])\s*(?:(?:以|之)?后|(?<to>(?:以|之)?前))|\b(?:after|from)\s+(?=\d)|(?<to>\b(?:before|by|until|till)\s+(?=\d))"),
        DueLeft = Words(@"\b(?:due|deadlines?|assignments?|homework|tasks?)\b"), DueWord = Words(@"交|到期|截止|\b(?:ddl|due|deadlines?)\b"),
        // with no day said, these are the student's own days and not the talk of something else
        OwnThing = Words(@"安排|日程|行程|课|会|考试|测验|小测|事|\b(?:schedule|calendar|timetable|agenda|plans|" + ThingEn + @")\b"),
        // "我周五有空", "周五没空", "what is a deadline": said, or about the word itself
        Says = Words(@"^(?!.*(?:有没有|哪|什么|几点|几天|多少|看看|查|是不是|能不能))[^?？]*(?<!有)(?:有|没有?)空(?:闲|档)?\s*[。.！!~]*$|^(?!.*(?:有没有|哪|什么|几|多少|看看|查|是不是|能不能|[吗么嘛]))[^?？]*(?:没有?|无)(?:任何|别的|其他)?(?:安排|课|事|考试|会|作业|截止(?:日期|时间)?|ddl)\s*[了的]?\s*[。.！!~]*$|^(?:the|my|our|this|that|it|[a-z]{3}\d{3})\b[^?？]*\b(?:is|are|was)\s+due\b[^?？]*$|\bwhat\s+(?:is|are)\s+(?:an?\s+deadline|deadlines)\s*\??$"),
        Shortly = Words(@"现在(?=.*(?:安排|课|会|事))|等一?下|等会儿?|待会儿?|一会儿?|过会儿?|\blater(?:\s+today)?\b"), NextDay = Words(@"第二天|后一天|再后一?天|\bthe\s+(?:next\s+day|day\s+after)\b(?!\s+tomorrow)");

    private static readonly Regex SameDay = Words(@"那天|当天|\b(?:that|same)\s+day\b");

    private static readonly Regex Class = Words(@"课|讲座|\b(?:class|classes|lectures?|tutorials?|labs?|seminars?|kelas|kuliah)\b"), Exam = Words(@"考|测|\b(?:exams?|tests?|quiz(?:zes)?|midterms?|finals?|ujian|peperiksaan)\b"),
        ClassTitle = Words(@"课|讲座|实验|辅导|\b(?:class|lecture|tutorial|lab|kelas|kuliah|[a-z]{3}\d{3}[a-z]?)\b");

    private const string Wk = "(?:周|星期|礼拜)", NotDay = "(?![一二三四五六日天末])", Next = "(?:最近|接下来的?|未来的?|往后|后面|今后)";

    private static readonly Regex NextWeekend = Words(@"(?<!下)下个?周末|\bnext\s+weekend\b"), Weekend = Words(@"(?<!下个?)周末|(?<!\bnext\s+)\bweekend\b"),
        NextWeek = Words("(?<!下)下个?" + Wk + NotDay + @"|(?<!\bafter\s+)\bnext\s+week\b|\bminggu\s+depan\b"),
        NamedMonth = Words(@"(?<![\d个.第每一二三四五六七八九十])(?:(?<next>明年|来年|\bnext\s+year['’]?s?)的?\s*|今年的?\s*|(?<!年))(?<n>1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])\s*月(?:份)?(?!\s*[\d一二三四五六七八九十]|底|末|初|中)"
            + @"|\b(?:in|for|during|this|next|of)\s+(?<en>january|february|march|april|may|june|july|august|september|october|november|december)\b(?!\s+\d)(?:\s+(?<next>next\s+year)\b)?"),
        ThisMonth = Words(@"(?:这|本)个?月(?!底|末|初|中|亮|饼)|\bthis\s+month\b"), NextMonth = Words(@"下个?月(?!底|末|初|中)|\bnext\s+month\b"), MonthEnd = Words(@"(?<!下个?|上个?)月(?:底|末)|\bend\s+of\s+(?:the|this)\s+month\b"),
        AfterNextWeek = Words("下下个?" + Wk + NotDay + @"|\bweek\s+after\s+next\b"),
        ThisWeek = Words("[这本][一个]?" + Wk + NotDay + @"|\b(?:this|my)\s+week\b|\bminggu\s+ini\b"),
        FewDays = Words("(?:这|" + Next + @")(?<n>[几两二三四五六七十]|\d{1,2})天|\b(?:the\s+)?(?:next|coming|these|following)\s+(?:(?<n>few|couple\s+of|two|three|four|five|six|seven|ten|\d{1,2})\s+)?days\b"),
        OneWeek = Words(Next + "这?一(?:周|个?星期|个?礼拜)" + NotDay + @"|\b(?:the\s+)?(?:next|coming)\s+(?:seven|7)\s+days\b|\bcoming\s+week\b"),
        TwoWeeks = Words("(?:这|" + Next + ")[两二2]个?" + Wk + @"|\b(?:the\s+)?(?:next|coming)\s+(?:two|2|couple\s+of)\s+weeks\b|\bthese\s+two\s+weeks\b"),
        // no span at all: a week, when what is asked is what they have on ("最近忙吗" may be small talk with the assistant)
        Soon = Words(@"(?<!你)(?:最近|近期|这阵子|这段时间|这段日子)(?=.*(?:有|安排|日程))|(?<=[我咱]们?)(?:最近|近期|这阵子|这段时间|这段日子)(?=.*(?:忙|空))|接下来(?=.*(?:安排|日程|课|考试))|\b(?:soon|coming\s+up|upcoming)\b"),
        AndWeek = Words("(?:[和跟与及、，,]|\\band\\b)\\s*(?:[这本下]下?[一个]?" + Wk + "末?(?![一二三四五六日天])|周末|(?:(?:this|next)\\s+week|(?:the\\s+)?weekend))|(?:[这本下]下?[一个]?" + Wk + "末?(?![一二三四五六日天])|周末|\\b(?:(?:this|next)\\s+week(?:end)?|weekend))\\s*(?:[和跟与及、，,]|\\band\\b)"),
        Spans = Words(string.Join("|", new[] { AfterNextWeek, TwoWeeks, OneWeek, FewDays, NamedMonth, ThisMonth, NextMonth, MonthEnd }.Select(r => r.ToString())) + @"|最近|近期|这阵子|这段时间|这段日子|接下来|\b(?:soon|upcoming)\b"),
        Week = Words(@"(?:(?:这|本|下)[一个]?)?(?:周末|周|星期|礼拜)|\b(?:(?:this|next|the|my)\s+)?(?:weekend|week)\b|\bminggu\s+(?:ini|depan)\b");

    private static readonly (Regex Words, string From, string To, string Zh, string En)[] Parts =
    [
        (Words(@"凌晨|半夜"), "00:00", "06:00", "凌晨", " before dawn"),
        (Words(@"早上|上午|早晨|清早|[今明]早|\bmorning\b|\bpagi\b"), "00:00", "12:00", "上午", " morning"),
        (Words(@"中午|午饭|\bnoon\b|\blunch(?:time)?\b"), "11:00", "14:00", "中午", " around noon"),
        (Words(@"下午|\bafternoon\b|\bpetang\b"), "12:00", "18:00", "下午", " afternoon"),
        (Words(@"晚上|今晚|明晚|夜里|傍晚|(?<=[一二三四五六日天])晚|\bevening\b|\btonight\b|\bnight\b|\bmalam\b"), "18:00", "24:00", "晚上", " evening"),
    ];

    /// <summary>「我哪天晚上有空」 (12-25): one of the days ahead, not this evening.</summary>
    private static readonly Regex WhichDay = Words(@"哪[一几些]*天|哪个|\bwhich\b");

    private static readonly Regex PartOfDay = Words(@"早上|上午|早晨|清早|[今明]早|早(?=[?？有]|$)|中午|下午|傍晚|晚上|夜里|今晚|明晚|晚|凌晨|半夜|从早到晚|全天|整天|\b(?:morning|noon|lunch(?:time)?|afternoon|evening|tonight|night|pagi|petang|malam|all\s+day)\b");

    private static readonly Regex Glue = Words(
        @"帮我?|请问?|问一?下|麻烦|看看|看一?下|查一?下|查查|说说|告诉我?|我们?|你|自己|知道|想|一下|一共|总共|加起来|具体|到底|究竟|今天|明天|后天|那天|当天|那|这|天|日程|的|是|在|和|跟|与|及|还|都|会|要|能|可以|吗|嘛|么|呢|吧|啊|呀|哈|没过去?|没干完?|没做完?|没完成?|没弄完?|没结束|没有|没|不|了|上|里|日历|日程表?|哪|得|该|还是|念|列|报|说|讲|听|瞅瞅?|瞄|一眼|[两二三]天|一遍|出来|给|从|那个|这个|剩下|整个?|一整?"
        + @"|\b(?:can|could|you|please|tell|show|let|me|us|know|check|see|look|if|whether|i|i'm|am|is|are|my|we|a|an|the|on|at|in|for|of|to|do|does|have|got|will|be|calendar|schedule|timetable|diary|today|tomorrow|there|any|anything|free|busy|so|then|and|or|between|from|until|that|same|day|coming|up|got|clear|pm|hey|hi|just|quickly|actually|again|time|saya|tak|tidak|ke|pada|hari|ni|ini|esok|lusa|adakah)\b|'s\b");
}

/// <summary>
/// Design 22a, Q1 (12-17): asked what is on a day, or whether the student is free on it, the program reads the calendar, the tasks and what waits under
/// To confirm, and says so. The 3B looked them up, found nothing, and answered "周五下午没有空。" No model is asked, so every size answers the same.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private async Task<ChatReply?> DayAskedAsync(string message, CancellationToken ct)
    {
        if (_taskLead == _turnNo) return null;   // "add a task: assignment, due 5 March"
        // the question before this one, when the program waits for no answer of its own ("周五" after "是哪一天？" is that answer)
        var (before, _) = (CurrentFrame is { Waiting: not "none" } ? null : _dayAsked, _dayAsked = null);
        if (await ClashAskedAsync(message, ct).ConfigureAwait(false) is { } clash) return clash;
        if (await OverlapsAsync(message, ct).ConfigureAwait(false) is { } overlaps) return overlaps;
        before ??= SameOfThatDay(message);
        var typed = message;
        message = RoomAsked(message) ?? message;
        message = InWeekSpoken(message);   // 「下周有什么安排」, then 「周五呢」
        message = Reasked(await AlsoThatAsync(message, ct).ConfigureAwait(false), before is not null);   // "wait, when's …", "那天还有别的事吗", "what's still open": in the words read below
        var (listed, _listed0) = (_dayListed, _dayListed = null);
        if (OneOfThem(message, listed) is { } one) return one;
        if (await LastMadeAsync(message, listed, ct).ConfigureAwait(false) is { } made) return made;
        if (await FirstOfThemAsync(message, ct).ConfigureAwait(false) is { } earliest) return earliest;
        if (await CheckedAsync(message, listed, ct).ConfigureAwait(false) is { } sure) return sure;
        if ((await BothAskedAsync(message, ct).ConfigureAwait(false) ?? await InTimeAsync(message, ct).ConfigureAwait(false) ?? await WhensAsync(message, ct).ConfigureAwait(false)) is { } both) return both;
        // 「我明年一月有没有考试」: only the calendar has days; a course plan has weeks, and the 3B took its week 13 for January
        var noPages = Knowledge.Documents().Count == 0 || CodeIn(message).Length == 0 && DayAsked.Read(message, FrameClock().Date) is { Days.Count: > 14 };
        if (await WhenIsAsync(message, noPages, ct).ConfigureAwait(false) is { } when) return when;
        if (await ThingAskedAsync(message, ct).ConfigureAwait(false) is { } thing) return thing;
        // 「我有什么课」, "what classes do I have on Monday": the calendar has them or nobody does. A model listed the weeks of the course plan as classes (3B, 12-26)
        if (CodeIn(message).Length == 0 && OwnClasses.IsMatch(message))
        {
            var behind = _afterModel;
            _afterModel = false;   // it is asked outright, also right behind a word from a model
            var lessons = OwnAsked(message, before);
            _afterModel = behind;
            if (lessons is not null) return await DayReplyAsync(typed, lessons with { NotInMaterials = true }, ct).ConfigureAwait(false);   // also with a course plan imported; the answer says which of the two was read
        }

        // asked by its name, and nowhere in the three: the materials may know it, and OwnDaysTruthAsync says so when they do not
        if (NamedAsked(message) is { }) return null;
        var asked = OwnAsked(message, before) ?? DayOfThing(message);
        // a card is open: "周五可以吗" may be about that
        if (asked is { FromNet: true } && CurrentFrame is { } open && (open.Waiting != "none" || open.StagedIds.Count > 0) && !DayAsked.SaysOwn(message)) return null;
        if (asked is null || asked.Assumed && JustPasted()) return null;
        // "any tests next week", 「下周有考试吗」, with a course plan imported: only the calendar has days, and it says so when there is none
        if (asked is { Of: "exam" } && ExamsThen.IsMatch(typed) && (SaysDay(typed) || StretchSaid.IsMatch(typed))) asked = asked with { NotInMaterials = true };
        return await ExamsAheadAsync(typed, asked, ct).ConfigureAwait(false) ?? await DayReplyAsync(typed, asked, ct).ConfigureAwait(false);
    }

    private static readonly Regex OwnClasses = new(@"^[^，,。？?\n]{0,14}?有(?:什么|哪些|啥|几节|多少节)课(?!程)(?:要上|吗|呢|啊|呀|嘛)*\W*$|^\W*(?:(?:so|and|ok(?:ay)?|hey|hi|btw|well|then|now|wait)\W+)*(?:what|which|how\s+many)\s+(?:class(?:es)?|lectures?|lessons?)\s+(?:do|have)\s+(?:i|we)\b(?![^?\n]*\b(?:need|teach|take\s+notes)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What the sentence asks about the student's own days: word by word (<see cref="DayAsked.Read"/>), else by the net (W19).</summary>
    private DayAsked? OwnAsked(string message, DayAsked? before)
    {
        if (PortalTools.IsPortalQuestion(message) || RequestClassifier.OwnTopic(message) is not null) return null;   // "can I copy my calendar and tasks to another laptop"
        var today = FrameClock().Date;
        message = DayAsked.Asking(message);
        if (!IsChangeRequest(message) && DayAsked.Read(message, today, before) is { } read) return read;
        // F21: "what should I do today", "接下来做什么". With no day in it, not right after a model's answer: "what's next" may ask on about that
        if (!IsChangeRequest(message) && DayAsked.WhatToDo(message, today) is { } toDo)
        {
            if (!toDo.Assumed || !_afterModel) return toDo;
            if (!DayAsked.SaysOwn(message)) return null;
        }

        var room = DayAsked.WithoutFit(message);
        return IsChangeRequest(room) || DayAsked.Net(room, today, before: before) is not { } net ? null : net with { FromNet = true };
    }

    /// <summary>
    /// Real window, 12-23: a chat answer to a question about the student's own days that names an hour or a day none of their plans has. The model made it up,
    /// so the program's own reading of those days is given in its place, in the conversation as well.
    /// </summary>
    private async Task<ChatReply> OwnDaysTruthAsync(string message, ChatReply reply, Ledger read, int rememberedBefore, CancellationToken ct)
    {
        // T306 says that no answer came: what the program knows of those days is told instead, as it is in place of a made-up one (12-26: "any tests next week")
        var failed = reply.ByProgram && reply.Answer == FrameMessages.T306();
        if (reply.ByProgram && !failed || reply.Sources.Count > 0 || reply.Route is not ({ Kind: "chat" or "other" or "materials" } or { Kind: "planner", Did: "no-proposal" }) || PortalTools.IsPortalQuestion(message)) return reply;
        // W19: the question is about their days and nothing was looked up for it: the answer rests on nothing, whether it names an hour or not
        // ("下周三下午没事", "你最近没有考试"). One asked by its name first: "when is my dentist appointment" got a day and an hour
        if (!_plansRead && !IsChangeRequest(message) && await WhenIsAsync(message, true, ct).ConfigureAwait(false) is { } notFound)
        {
            Log?.Invoke("asked when something is, and nothing was looked up; the program says where it looked");
            return Instead(notFound);
        }

        // "keep tmr", "she's around 5 and 6 jan": told in the talk, and nothing is asked about these days (12-27)
        if (!failed && MeantIs(MeaningReader.Chat) && !AsksByForm(message) && !message.TrimEnd().EndsWith('?') && !message.TrimEnd().EndsWith('？') && !MadeUpWhen(reply.Answer, message, read)) return reply;
        var own = OwnAsked(message, null);
        var asked = own is { Assumed: true } && JustPasted() ? null : own;
        if (asked is null || _plansRead)
        {
            // it was looked up, or is less surely about them: only an hour or a day that is in none of their plans is put right
            var (days, free) = own is not null ? (own.Days, own.Free) : DayAsked.OwnDays(message, FrameClock().Date) ?? ([], false);
            if (days.Count == 0 || !MadeUpWhen(reply.Answer, message, read)) return own is null && !_plansRead ? await BesideAsync().ConfigureAwait(false) : reply;
            asked = own ?? new DayAsked(days, null, free, string.Empty);
        }

        Log?.Invoke("an answer about the student's own days rests on none of their plans; the program read them instead");
        return await DayReplyAsync(message, asked with { NotInMaterials = true }, ct).ConfigureAwait(false) is { } told ? Instead(told) : reply;

        // real window, 12-24 03:57: "我 29 号脱得开身吗" got advice on undressing. A question about a day of their own that no rule names what it asks of:
        // the model's answer may be right, so it stays, and what is really there stands under it (T170)
        async Task<ChatReply> BesideAsync()
        {
            var asking = DayAsked.WithoutFit(DayAsked.Asking(message));
            if (IsChangeRequest(asking) || JustPasted() || DayAsked.Net(asking, FrameClock().Date, loose: true) is not { } loose
                || await DayReplyAsync(message, loose with { FromNet = true, NotInMaterials = true }, ct).ConfigureAwait(false) is not { } told) return reply;
            Log?.Invoke("a question about a day of the student's own was answered with nothing looked up; what is on then is told under it");
            if (failed) return Instead(told);
            return reply with { Answer = reply.Answer.TrimEnd() + "\n\n" + DayMessages.T170() + "\n" + told.Answer, Actions = reply.Actions ?? told.Actions };
        }

        // the made-up answer goes out of the conversation; the program's own stands there already
        ChatReply Instead(ChatReply said)
        {
            lock (_turns)
                if (_remembered > rememberedBefore + 1 && _turns.Count > 1) _turns.RemoveAt(_turns.Count - 2);
            return said;
        }
    }

    /// <summary>The entries the last answer listed, each as its line stood there; any other turn ends it.</summary>
    /// <summary>
    /// Real window, 12-23: 「那第二件是在哪儿」. Right after a list of the days it is that line of the list (its hour and its place stand in it); with nothing said
    /// before, there is no second one, and the 1.5B made one up: it is asked which is meant (T88). In between, the conversation knows.
    /// </summary>
    private ChatReply? OneOfThem(string message, IReadOnlyList<string>? listed)
    {
        // "move it to 8 January", and then "how many days left?", 「几点」: of the entry as it stands now, not of the line told before the change (12-25)
        if (_lastAtOnce is { } moved && moved.Turn >= _listedTurn && _turnNo - moved.Turn <= 2 && (LeftAlone.IsMatch(message.Trim()) || DetailAlone.IsMatch(message.Trim())) && Gate.Get(moved.Id)?.Changes is [var c, ..]
            && DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var nowOn))
            listed = [FrameMessages.DayLine(nowOn, Field(c.Payload, "start"), Field(c.Payload, "end"), PlannerTools.TitleWithPlace(PlannerTools.SplitPlace(Field(c.Payload, "title")).Title, Field(c.Payload, "place") is { Length: > 0 } room ? room : PlannerTools.SplitPlace(Field(c.Payload, "title")).Place))];

        if (listed is { Count: > 0 } && DetailAlone.IsMatch(message.Trim()))
        {
            // "what's the last thing tomorrow", then "where is it" (the walk, 12-25)
            if (listed.Count > 1 && _edgeAsked is var (asked, end) && asked == _listedTurn && listed.Where(l => FxHours.IsMatch(l)).ToList() is { Count: > 0 } timed) listed = [end ? timed[^1] : timed[0]];
            _dayListed = listed;
            if (listed.Count > 1) return FrameReply(FrameMessages.T88());
            var its = FrameMessages.T88Line(listed[0]) + NoPlaceNoted(message, listed);
            Remember(message, its, true, unsent: true);
            return FrameReply(its);
        }

        if (listed is [var line] && LeftAlone.IsMatch(message.Trim()) && ImageEvents.DatesIn(line, FrameClock().Date) is [var on, ..] && (on.Date - FrameClock().Date).Days is >= 0 and var days)
        {
            _dayListed = listed;
            var left = DayMessages.T172(days, line);
            Remember(message, left, true, unsent: true);
            return FrameReply(left);
        }

        if (Pointed.Match(message.Trim()) is not { Success: true } m) return null;
        bool nothingBefore;
        lock (_turns) nothingBefore = Told().Count == 0;
        if (listed is not { Count: > 0 }) return nothingBefore && CurrentFrame is null && _lastImage is null ? FrameReply(FrameMessages.T88()) : null;
        var said = m.Groups["n"].Value.ToLowerInvariant();
        var at = said.Length == 0 ? listed.Count == 1 ? 1 : 0 : said is "最后" or "last" ? listed.Count
            : "一二三四五六七八九十".IndexOf(said, StringComparison.Ordinal) is var zh and >= 0 && said.Length == 1 ? zh + 1
            : int.TryParse(said, out var number) ? number : Array.IndexOf(["first", "second", "third", "fourth", "fifth"], said) + 1;
        _dayListed = listed;
        if (at == 0) return FrameReply(FrameMessages.T88());
        var answer = at > listed.Count ? FrameMessages.T88Fewer(listed.Count) : FrameMessages.T88Line(listed[at - 1]);
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private static readonly Regex Pointed = new(
        @"^(?:那么?|请问)?\s*(?:(?:第\s*(?<n>[一二三四五六七八九十]|\d{1,2})|(?<n>最后)一?)\s*(?:件|个|条|场|节|项)(?:事(?:情|儿)?|安排|课|会)?|(?:那|这)(?:一?个|一?件事?|一?条)|它)\s*(?:是|要)?\s*在?\s*(?:哪里|哪儿|哪|什么地方|几点(?:开始|结束)?|什么时候|哪一?天|什么事?|啥事?)\s*[呢啊呀吗的]*\s*[?？。]?$"
        + @"|^(?:and\s+)?(?:where|when|what(?:\s+time)?)(?:['’]s|\s+is)\s+(?:the\s+(?<n>first|second|third|fourth|fifth|last)(?:\s+(?:one|thing|item|class|meeting))?|it|that(?:\s+one)?)\s*(?:on|at|again)?\s*[?.]?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task<ChatReply?> DayReplyAsync(string message, DayAsked asked, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (await DayLinesAsync(asked, null, ct).ConfigureAwait(false) is not var (lines, entries)) return null;
        var one = asked.Days.Count == 1;
        IReadOnlyList<ChatAction>? go = one && entries.Count > 0 ? [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + Iso(asked.Days[0]))] : null;
        if (CurrentFrame is { } idle) idle.Idle++;
        (_dayAsked, _dayBefore) = (asked, (asked, _turnNo));
        var dues = _manyListed is { } first && first.Turn == _turnNo ? first : ((IReadOnlyList<string> Lines, DateTime? Day, int Turn)?)null;
        _dayListed = entries.Select(b => FrameMessages.DayLine(one ? null : DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b))).ToList();
        if (one) _listedDay = asked.Days[0];
        if (dues is not null) _manyListed = dues;   // "what is due next week?" tells the tasks first: "the first one is done"
        Remember(message, string.Join("\n", lines), true, unsent: true);   // the next question may be about it ("那要准备什么"); it never goes to a cloud model
        var reply = FrameReply(string.Join("\n", lines), go);
        if (entries.Count > 0) return reply;
        // an hour was named and nothing is on then: R20's button to put something there. Its name is the thing asked about, or none (T3 asks when
        // pressed); the words of the question are never the name (Fable 12-19 11:17)
        _frameTitle = asked.Thing;
        return WithChip(message, reply, asked: true);
    }

    /// <summary>What is on these days, line by line, and the calendar's entries among it; null when the materials may know it better.</summary>
    /// <param name="except">Cards under To confirm the student has just been told of.</param>
    private async Task<(List<string> Lines, List<ScheduleBlock> Entries)?> DayLinesAsync(DayAsked asked, IReadOnlySet<string>? except, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        bool In(string? start, string? end) => asked.Part is not { } part || string.IsNullOrEmpty(start)
            || string.CompareOrdinal(start, part.To) < 0 && string.CompareOrdinal(string.IsNullOrEmpty(end) || string.CompareOrdinal(end, start) <= 0 ? "24:00" : end, part.From) > 0;

        var days = asked.Days.Select(Iso).ToHashSet(StringComparer.Ordinal);
        var entries = (await Schedule.ListRangeAsync(Iso(asked.Days[0]), Iso(asked.Days[^1]), ct).ConfigureAwait(false))
            .Where(b => days.Contains(b.Date) && In(b.Start, b.End)).OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal).ToList();
        // a class or an exam that is not in the calendar may be in a timetable among the materials: with any there, the question goes on to them
        var elsewhere = asked.Of is "class" or "exam" && !entries.Any(b => asked.Has(b.Title)) && Knowledge.Documents().Count > 0;
        if (elsewhere && !asked.NotInMaterials) return null;
        var tasks = await Tasks.ListAsync(ct).ConfigureAwait(false);
        var due = tasks.Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && days.Contains(Iso(on.ToDateTime(TimeOnly.MinValue)))).OrderBy(t => t.Due, StringComparer.Ordinal).ToList();   // what is due first stands first
        // what waits to be moved to one of these days is marked there on the calendar (12-24), so it is told here; one whose own line is above has it beside that line
        var moves = WaitingMoves();
        foreach (var listed in entries.Select(RefOf).Concat(due.Select(RefOf))) moves.Remove(listed);
        // 「我现在有几个作业」 says no day: a task that waits is told whatever its day is, as those are that stand there (T180)
        var anyDay = asked.Of == "due" && asked.Assumed;
        var waiting = CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(asked.Days[0]), DateOnly.FromDateTime(anyDay ? asked.Days[^1].AddYears(1) : asked.Days[^1])).Select(w => (Item: w, Move: false))
            .Concat(moves.Values.Select(w => (Item: w, Move: true)))
            .Where(x => x.Item is var w && except?.Contains(w.ProposalId) != true && (w.Kind == "block" || w.Kind == "task" && asked.Of == "due") && (days.Contains(Iso(w.Day.ToDateTime(TimeOnly.MinValue))) || anyDay && w.Kind == "task") && In(Clock(w.Start), Clock(w.End)))
            .OrderBy(x => x.Item.Day).ThenBy(x => x.Item.Start ?? TimeOnly.MaxValue).ToList();

        var one = asked.Days.Count == 1;
        static DateTime On(string date) => DateTime.Parse(date, CultureInfo.InvariantCulture);
        // what is due comes first when that is the question; with nothing due, it is said where was looked (ruling 1893, 5)
        var dueFirst = asked.Of == "due";
        if (!dueFirst) (entries, due) = ToldOnce(entries, due, asked.Days[0]);
        // 「我还有哪些作业要交」 with no day in it is about the hand-ins alone, not about the whole week
        else if (asked.Assumed) entries = entries.Where(b => asked.Has(b.Title)).ToList();
        // 「我明年一月有没有考试」: over more than a week the exams alone are told, not everything else that stands there
        var exams = asked.Of == "exam" && asked.Days.Count > 7;
        if (exams) (entries, due) = (entries.Where(b => asked.Has(b.Title)).ToList(), []);
        var lines = new List<string>();
        if (dueFirst && due.Count == 0) lines.Add(DayMessages.T173(asked, Knowledge.Documents().Count > 0));
        if (dueFirst && due.Count > 0) lines.Add(DueLine());
        // past its day and not ticked off is still to be handed in, when the question starts from today ("这周还有哪些作业没交" on a Wednesday)
        var today = FrameClock().Date;
        var late = dueFirst && asked.Days[0] == today
            ? tasks.Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && on.ToDateTime(TimeOnly.MinValue) < today).OrderByDescending(t => t.Due, StringComparer.Ordinal).ToList() : [];
        if (late.Count > 0) lines.Add(DayMessages.T175(late.Count, late.Take(5).Select(t => $"{FrameMessages.Shown(t.Title)} ({FrameMessages.Day(On(t.Due!))})")));
        // "我有哪些任务" says no day: seven days alone would leave out what is due after them, and every task without a day, as if they were not there
        var told = due.Concat(late).ToList();
        if (dueFirst && asked.Assumed)
        {
            var later = tasks.Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && on.ToDateTime(TimeOnly.MinValue) > asked.Days[^1]).OrderBy(t => t.Due, StringComparer.Ordinal).ToList();
            var noDay = tasks.Where(t => !t.Done && !TaskDue.TryParse(t.Due, out _, out _)).ToList();
            told.AddRange(later.Take(5));
            if (later.Count > 0) lines.Add(DayMessages.T180(later.Count, later.Take(5).Select(t => $"{FrameMessages.Shown(t.Title)} ({FrameMessages.Day(On(t.Due!))})")));
            if (noDay.Count > 0) lines.Add(DayMessages.T181(noDay.Count, noDay.Take(5).Select(t => FrameMessages.Shown(t.Title))));
        }

        if (dueFirst && told.Count > 1) _manyListed = (told.Select(DayMessages.DueLine).ToList(), null, _turnNo);   // 「第一个帮我往后延两天」 right after it (12-25)
        if (dueFirst) _tasksSpoken = _turnNo;
        if (dueFirst) _duesListed = due.Concat(late).ToList() is [var single] ? (single.Title, _turnNo) : null;
        // "any tests next week?": first that there is none, then what does stand there
        if (asked is { Of: "exam" or "class", Free: false } && !exams && entries.Count > 0 && !entries.Any(b => asked.Has(b.Title))) lines.Add(FrameMessages.T274None(asked.Of == "exam"));
        if (!dueFirst || entries.Count > 0) lines.Add(FrameMessages.T66(asked, entries.Count, exams));
        string DueLine() => FrameMessages.T66Due(due.Select(t => (one ? FrameMessages.Shown(t.Title) : $"{FrameMessages.Shown(t.Title)} ({FrameMessages.Day(On(t.Due!))})")
            + (TaskDue.TryParse(t.Due, out _, out var hour) && hour is { } at ? " " + at.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty) + MoveNote(t) + (DoneWaits(t) ? FrameMessages.T274DoneWaits() : string.Empty)));
        lines.AddRange(entries.Select(b => "- " + FrameMessages.DayLine(one ? null : On(b.Date), b.Start, b.End, PlannerTools.Told(b)) + MoveNote(b)));
        if (asked.Free && !one && entries.Count > 0 && asked.Days.Where(d => entries.All(b => b.Date != Iso(d))).ToList() is { Count: > 0 } open) lines.Add(FrameMessages.T66Open(open));
        if (!dueFirst && due.Count > 0) lines.Add(DueLine());
        Func<IEnumerable<string>, string> still = dueFirst ? DayMessages.T174 : FrameMessages.T66Waiting;
        if (waiting.Count > 0) lines.Add(still(waiting.Select(w => w.Move ? DayMessages.T206(FrameMessages.Shown(w.Item.Title), WhenTo(w.Item))
            : w.Item is { Kind: "task", Start: null } ? $"{FrameMessages.Shown(w.Item.Title)} ({FrameMessages.Day(w.Item.Day.ToDateTime(TimeOnly.MinValue))})"   // due that day, not "all day"
            : FrameMessages.Shown(w.Item.Title) + " " + FrameMessages.When(w.Item.Day.ToDateTime(TimeOnly.MinValue), Clock(w.Item.Start), Clock(w.Item.End), w.Item.Start is null))));
        if (elsewhere) lines.Add(DayMessages.T178());
        return (lines, entries);
    }

    /// <summary>"mark it as done" was asked for, and its card waits: "what's left?" says so beside the task.</summary>
    private bool DoneWaits(TaskItem task) => Gate.Pending().Any(p => p.Changes is [{ Target: BuiltinTools.TargetTasksComplete } c] && c.Payload == System.Text.Json.JsonSerializer.Serialize(new { id = task.Id }));

    private DayAsked? _dayAsked;
}
