using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// W19 (real window, 12-24): the net under <see cref="Read"/>. Read takes a question whose every word it knows; of twenty-two new ways to ask, half
/// went past it to the model, which looked nothing up and made the answer up ("周三晚上有电影，没有冲突"). Here it is enough that a question is about
/// the student's own days or work: the program then tells more than was asked, and nothing that is not there. What asks for something else (how to
/// do a thing, what a lecture is about, a change to be made, somebody else's day) goes on as before.
/// </summary>
public sealed partial record DayAsked
{
    /// <summary>The days and the work the question is about, read loosely; null when it is not about the student's own.</summary>
    /// <param name="loose">Nothing in the sentence says what is asked of the day (no "free", "exam", "due"): it is enough that the student asks something
    /// of a day of their own. The answer then stands beside the model's, never in its place.</param>
    /// <param name="before">What the turn before asked: "忙不忙" right after "周六有什么安排" is about that Saturday.</param>
    /// <summary>"not on a weekend", "weekdays only", 「周末不算」.</summary>
    public static readonly Regex NoWeekend = new(@"[,\s]*(?:\b(?:that|which)\s+)?\b(?:is\s+not|isn['’]?t|are\s+not|aren['’]?t|not|except|but\s+not|besides|other\s+than|no)\s+(?:(?:on|in|at|during|for|a|the|this)\s+)*weekends?\b|[,\s]*\b(?:(?:only\s+)?(?:on\s+)?(?:a\s+)?weekdays?(?:\s+only)?|during\s+the\s+week)\b|[，,\s]*(?:周末(?:不算|除外|不行|不要)|不算周末|不要周末|除了周末|不是周末(?:的)?|(?:只要|要)?(?:工作日|平日)(?:的)?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static DayAsked? Net(string? message, DateTime today, bool loose = false, DayAsked? before = null)
    {
        if (message is { Length: < 100 } && NoWeekend.IsMatch(message) && NoWeekend.Replace(message, " ").Trim() is { Length: > 3 } without && NetOf(without, today, loose, before) is { Days.Count: > 0 } rest)
            return rest.Days.Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList() is { Count: > 0 } week ? rest with { Days = week } : rest;
        return NetOf(message, today, loose, before);
    }

    private static readonly Regex WhereGoes = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*where\s+(?:do|does|did)\s+.{3,40}\s+(?:go|end\s+up)(?:\s+(?:to|when\b.*|after\b.*|once\b.*))?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static DayAsked? NetOf(string? message, DateTime today, bool loose = false, DayAsked? before = null)
    {
        var typed = (message ?? string.Empty).Trim();
        if (typed.Length is 0 or > 90 || typed.Contains('\n') || WhereGoes.IsMatch(typed)) return null;
        var plain = FirstUp.Replace(AskFirst.Replace(typed, string.Empty), m => $"which {(m.Groups["what"].Success ? m.Groups["what"].Value : "task")} do I hand in first");
        var told = plain.Length < typed.Length && Regex.IsMatch(typed, @"\b(?:if|whether)\b", RegexOptions.IgnoreCase);   // "tell me if I'm booked on Sunday"
        if (Opinion.Replace(plain, string.Empty) is var asked && asked.Length < plain.Length && Busy(asked)) (plain, told) = (asked, told || asked.All(c => !SearchTerms.IsCjk(c)));   // "你觉得我最近忙不忙", "do you think I'm busy"
        if (NetNot.IsMatch(plain) || AboutYou.IsMatch(plain) || Says.IsMatch(typed) || Others.IsMatch(plain) && !OwnToo.IsMatch(plain)) return null;
        var zh = plain.Any(SearchTerms.IsCjk);
        // what is asked stands in one clause; the others may say why ("周三晚上我能不能去看电影，有冲突吗")
        var clauses = Regex.Split(plain, @"(?<=[，,；;。?？!！])").Where(c => c.Trim().Length > 0).ToList();
        // "周末有空的话我想回趟家，行吗": what they would like to do, and whether it can be; what somebody else allows ("请假，可以吗") is none of it
        var ok = SaysOwn(plain) && OkTail.IsMatch(plain) && !Allowed.IsMatch(plain);
        if (!ok && OkTail.IsMatch(plain) && Allowed.IsMatch(plain)) return null;
        if (loose ? !SaysOwn(plain) || Allowed.IsMatch(plain) || !clauses.Any(c => (told || Asks(c)) && (SaysOwn(c) || ImageEvents.DatesIn(Shorten(c), today).Count > 0))
            : !ok && !clauses.Any(c => (told || Asks(c)) && (About(c) || Busy(Shorten(c))))) return null;

        var (said, between) = Plain(Shorten(plain), today);
        var open = said.EndsWith(NoEnd, StringComparison.Ordinal);
        if (open) said = said[..^NoEnd.Length];
        var days = DaysOf(said, today, between);
        // "after Tuesday", "周五以后": the week that begins the day after, which the answer names
        if (open && days.Count > 0) days = Seven(days[^1].AddDays(1));
        // a day that has gone by ("这周三" on a Thursday) is told as well, and never today in its place
        if (days.Count == 0) days = ImageEvents.DatesIn(said, today).Select(d => d.Date.Date).Distinct().Order().ToList();
        var due = NetDue.IsMatch(said);
        var assumed = days.Count == 0;
        if (assumed)
            days = PartOfDay.IsMatch(said) || Shortly.IsMatch(said) || ImageEvents.TimeOf(said) is not null ? [today]
                : due || Coming.IsMatch(said) ? Seven(today) : days;
        // 12-24 (line A, the final build): 「最近忙不忙啊」 names neither a day nor whose, nothing was looked up, and the 1.5B said "最近比较忙". Whether one is
        // busy or free, with no day said, is told of the seven days from today; "now" is today
        var busy = assumed && !loose && clauses.Any(c => (told || Asks(c)) && Busy(Shorten(c)));
        if (busy && Now.IsMatch(said)) days = [today];
        var same = busy && days.Count == 0 && Follows(said, before);
        if (busy && days.Count == 0) days = same ? before!.Days.ToList() : Seven(today);
        // with no day said, only what the student says is theirs, or what is still to be done: "几点开始", "有没有截止日期" are about what was spoken of
        if (days.Count == 0 || loose && assumed || assumed && !busy && !(SaysOwn(said) && (Topic.IsMatch(said) || CanGo.IsMatch(said) || ok) || StillToDo.IsMatch(said)) || assumed && Numbered.IsMatch(said)) return null;
        if (!busy && !SaysOwn(said) && !clauses.Any(c => (told || Asks(c)) && About(c) && Alone(Shorten(c), zh))) return null;
        days = days.Take(MostListed).ToList();
        var free = !due && (busy || AsksFree.IsMatch(said) || NetFree.IsMatch(said) || Able.IsMatch(said) || CanGo.IsMatch(said) || ok);
        return new DayAsked(days, PartIn(said, days) ?? (same ? before!.Part : null), free, due ? "due" : Exam.IsMatch(said) ? "exam" : Class.IsMatch(said) ? "class" : string.Empty) { Assumed = assumed && !same };

        static List<DateTime> Seven(DateTime from) => Enumerable.Range(0, 7).Select(i => from.AddDays(i)).ToList();
        static bool Asks(string clause) => AsksZh.IsMatch(clause) || AsksEn.IsMatch(clause);
        static bool About(string clause) => Topic.IsMatch(clause) || Able.IsMatch(clause) || CanGo.IsMatch(clause) || Heavy.IsMatch(clause);
    }

    /// <summary>"忙不忙", "am I busy" right after a day was asked about, with no word for another time: it is about that day.</summary>
    private static bool Follows(string said, DayAsked? before) => before is not null && !AnyDay.IsMatch(said) && !Spans.IsMatch(said) && !Lately.IsMatch(said) && !Now.IsMatch(said);

    private static readonly Regex AnyDay = Words(@"什么时候|哪|几|\b(?:when|which|what)\b");

    /// <summary>
    /// The clause asks whether the student is busy or free, and nothing more ("最近忙不忙", "busy lately?"); or it says that it is they, whatever it is for
    /// ("我有没有时间学吉他", "am I too busy for a part-time job"). "图书馆忙吗", "is it free" and "在忙吗" (said to the assistant) are about something else.
    /// </summary>
    private static bool Busy(string clause)
    {
        if (BusyNot.IsMatch(clause)) return false;
        if (OwnBusy.IsMatch(clause)) return true;
        if (!BusyWord.IsMatch(clause)) return false;
        // "free?" and "课多吗" alone may be about anything: whose, or that it is about these days, must stand there
        if (BusyLoose.IsMatch(clause) && !SaysOwn(clause) && !Lately.IsMatch(clause) && !Spans.IsMatch(clause) && !Now.IsMatch(clause)) return false;
        var left = clause;
        foreach (var cut in new[] { BusyWord, AsksFree, Lately, Now, Spans, BusyFill, Glue }) left = cut.Replace(left, " ");
        return Regex.Replace(left, @"[\s\p{P}\p{S}]", string.Empty).Length == 0;
    }

    /// <summary>Read by <see cref="Net"/>, not word by word.</summary>
    public bool FromNet { get; init; }

    /// <summary>The materials gave no answer about this class or exam: the calendar is told all the same, and that they may still say.</summary>
    public bool NotInMaterials { get; init; }

    internal static bool SaysOwn(string said) => OwnWord.IsMatch(said);

    internal static bool IsOther(string said) => Others.IsMatch(said) && !OwnToo.IsMatch(said) || NetNot.IsMatch(said);

    /// <summary>
    /// Nobody is named, so the student is the one asked about: nobody stands before what is asked ("周三下午有冲突吗", "is there anything on Friday").
    /// "图书馆周六开吗" and "小明周五有空吗" name somebody.
    /// </summary>
    private static bool Alone(string said, bool zh)
    {
        if (Regex.IsMatch(said, "来不?得?及|赶不?赶?得上|抽得出")) return true;
        if (!zh) return NobodyEn.IsMatch(said);
        var first = new[] { Topic.Match(said), Able.Match(said), Regex.Match(said, "有|还|没|是不是|哪|什么|要") }.Where(m => m.Success).Min(m => (int?)m.Index) ?? said.Length;
        var before = IntentFrame.WithoutDatesAndTimes(said[..first]);
        foreach (var cut in new[] { Spans, DayAsked.Week, PartOfDay, Shortly, NextDay, HourAlone, Glue }) before = cut.Replace(before, " ");
        return Regex.Replace(before, @"[\s\p{P}\p{S}]|从|到|至|整个?|以前|以后|之前|之后|前|后|一?[个件]|的话|如果|假如|要是", string.Empty).Length == 0;
    }

    /// <summary>The part of the day a word names: "morning", 「晚上」.</summary>
    internal static (string, string, string, string)? PartNamed(string word) => Parts.Where(p => p.Words.IsMatch(word)).ToList() is [var named] ? (named.From, named.To, named.Zh, named.En) : null;

    /// <summary>The part of the day a question names: a clock time on a single day, else the one part it says.</summary>
    private static (string, string, string, string)? PartIn(string said, IReadOnlyList<DateTime> days)
    {
        // dinner at 5 is in the afternoon
        if (ImageEvents.TimeOf(said) is null or { AmPmUnclear: true } && Dinner.IsMatch(said))
            said = Regex.Replace(Regex.Replace(said, @"\bat\s+(\d{1,2}(?::\d{2})?)\b(?!\s*[ap]m)", "at $1 pm", RegexOptions.IgnoreCase), @"(?<![上下]午|晚上?)(?=[一二两三四五六七八九十\d]+[点:：])", "晚上");
        if (ImageEvents.TimeOf(said) is { AmPmUnclear: false, Start.Length: > 0 } at && days.Count == 1)
            return Around.Match(said) is { Success: true } side && at.EndAssumed
                ? side.Groups["to"].Success ? ("00:00", at.Start, $" {at.Start} 以前", " before " + at.Start) : (at.Start, "24:00", $" {at.Start} 以后", " after " + at.Start)
                : (at.Start, at.End, at.EndAssumed ? " " + at.Start : $" {at.Start}–{at.End}", at.EndAssumed ? " at " + at.Start : $", {at.Start}–{at.End}");
        // two parts named ("明天上午和晚上"): the whole day is told, which has both
        return Parts.Where(p => p.Words.IsMatch(said)).ToList() is [var named] ? (named.From, named.To, named.Zh, named.En) : null;
    }

    // "can you tell me if I'm free", "帮我看看": asked of the assistant, about the student
    private static readonly Regex AskFirst = Words(
        @"^\s*(?:(?:hey|hi|so|and|ok(?:ay)?|um+|well|btw|also|please|quick\s+question|just\s+checking)\b[\s,.:!]*)*(?:(?:can|could|would|will)\s+you\s+(?:please\s+|quickly\s+)?(?:tell|show|check|see|look|let|remind)\s*(?:me|up)?(?:\s+know)?|do\s+you\s+know|(?:please\s+)?(?:tell|show)\s+me|let\s+me\s+know|remind\s+me(?=\s+(?:what|when|where|if)))\s*,?\s*(?:if|whether)?\s*"
        + @"|^\s*(?:(?:请问|那么?|所以|对了|诶|欸|嗯|话说|顺便问?一?下?|麻烦)[，,\s]*)*(?:你?(?:能不能|可以|能)?帮我?(?:看一?看|看一?下|看|查一?查|查一?下|查|瞧瞧?|瞅一?[瞅眼]|算一?算|算一?下|数一?数)(?:一下|一眼)?|你看一?[看下]?|告诉我)[，,\s]*");

    private static readonly Regex AsksZh = Words(@"[?？]|吗|嘛(?=\W|$)|么(?=\W|$)|呢(?=\W|$)|没(?:有)?(?=\W|$)|什么|啥|几|哪|多少|多久|有没有|是不是|能不能|可不可以|会不会|要不要|用不用|有无|还是|来不来得及|赶不赶得上|(?<v>[忙闲空满多紧撞够走去来赶抽脱行成好])不\k<v>|(?:空|闲|忙|满|紧|多|适|便|行|成|以|好)不(?=[\s?？。]*$)|抽不抽|得过来|起得来|抽得出|来得及|赶得上"),
        AsksEn = Words(@"\?|^\W*who\s+(?:do|am)\s+i\b|^\W*(?:am|is|are|do|does|did|will|would|can|could|have|has|what|when|which|how|any|anything|got(?=\s+(?:any\w*|something|nothing|plans?|stuff|much|a\s+lot|lots|room|time|space|free|loads?|class(?:es)?|lectures?|work|school|uni|exams?|tests?|meetings?)\b)|got\s+(?:an?|some)\s+(?:free|spare|open|empty|gap|slot|time|minute|moment|chance)|free|busy|if|whether|show|tell)\b|^\W*where\s*(?:['’]s|is|are|do|am)\b|\bor\s+(?:do|am|is|are)\b|\b(?:what|when|which|if|whether)\s+(?:i|my|do|am|is|are)\b");

    // what is asked about: hours that are free or taken, what is on, what is to be done or handed in
    private static readonly Regex Topic = Words(
        @"空(?![气调白格间姐军位座教])|闲|满(?![足意分])|歇|休息|早起|有约|约(?=我|了|人)|[功工]夫|用不用(?:去|上)|要不要(?:去(?!问)|早|提前)|[要得该]赶|是不是要|急着|要(?:做|干|办|弄|搞|忙)|忙(?!帮)|冲突|撞(?!见|击)|重叠|耽误|轻松|(?<![故同董理往领时本军从])事(?![实故业务件物])|安排|日程|行程|课(?![本件文题])|(?:开|组|班|例|小组|个|的|有)会(?!计|员|话|不|议室|场)|讨论|讲座|面试|考(?![虑勤古研察])|测验|小测|(?:要|得|该|没|还没|能|快|有|必须)交(?![流通换友谈互])|交(?=的?(?:作业|报告|任务)|吗|没)|截止|到期|作业|任务|没(?:做|干|完|弄|搞|写)|剩|来不?得?及|赶不?赶?得上|时间(?![片复戳轴表序])|几点|睡懒觉|抽得出|起得来|起床|下课|上课|第一件|最[早晚后]|ddl|deadline"
        + @"|\bwhat(?:['’]s|\s+is)\s+(?:on|happening)\b|\bgoing\s+on\b|\b(?:free|busy|available|clash\w*|conflict\w*|overlap\w*|double[\s-]?booked|booked|packed|full|empty|open|clear|schedule|calendar|timetable|agenda|diary|to-?do|due|deadlines?|left|plans?|planned|" + ThingEn + @"|appointments?|interviews?|sessions?|discussions?|presentations?|anything|something|time\s+(?:for|to)|room\s+for|slot|gap|break|finish|start|end|done|first|last|next|earliest|latest|doing|supposed|forgetting|hand\s+in|meet(?:ing)?|missing|tasks?|homework|assignments?|on\s+my|need\s+to|have\s+to|wake|look(?:s|ing)?|go|busy|have|got|good\s+to|work\s+for\s+me)\b");

    // "我能去看电影吗", "can I meet a friend": whether there is time for it. A verb that asks what is allowed or how the program works is none
    private static readonly Regex Able = Words(
        @"(?:能不能|可不可以|可以|会不会|能|方便|适合)(?!\s*[吗么不呢?？]|不去|不用去|不?够|力|量|源|不?能)(?!\s*(?:再|还|够)?\s*(?:带|用|迟交|晚交|补交|晚点交|延|请假|退|改|换|查|看到|看见|抄|作弊|开卷|翻|问|交|不交|不去|缺|旷|逃|报名|选|申请|打印|借|导|登|装|删|连|联网|支持|识别|告诉|讲|说|解释|给|帮))"
        + @"|\b(?:i|we)\s+can\b|\b(?:can|could|may|might|would)\s+(?:(?:i|we)|(?:a|an|the)\s+[\w\s]{2,24}?\bwork\s+for\s+me)\b(?!\s+(?:still\s+|also\s+|just\s+)?(?:use|bring|submit|hand|get|ask|retake|change|drop|print|borrow|enter|download|know|trust|add|delete|rename|install|import|export|turn|open|find|copy|paste|say|call\s+it|write|read|upload|see\s+(?:my|the)\s+(?:grade|mark|result)\w*|have\s+an?\s+(?:extension|example)|miss|skip|resit|pay|share|send|edit|set|book|cancel|move)\b)");

    // whether one gets away: "走得开吗", "去得了吗", "will I make it"
    private static readonly Regex CanGo = Words(@"(?:走|脱|抽|去|来|赶|忙|顾|腾|挤|溜|跑|到|回|出)(?:得|不)(?:开|了|成|上|出|过来|过去|回来|掉|着|及)|(?:走|脱|离|抽)得?开"
            + @"|\bmake\s+it\b(?!\s+(?:to\s+the\s+(?:next|final)|shorter|longer|clear|sound|look|work))|\bget\s+away\b|\bbe\s+able\s+to\b(?!\s+(?:use|see|submit|hand|get|download|print|retake|bring))|\bwould\s+[\w\s]{2,24}?\bwork\b(?=\s+(?:for|if|to)\b|\W*$)"),
        // how full a day or a week is
        Heavy = Words(@"紧不紧|紧张(?=吗|么|不|嘛)|(?:排|过|安排|行程|日程|时间)得?(?:很|挺|比较|太|蛮|有点)?紧|累不累|累死|喘(?:口|一?口)?气"
            + @"|\b(?:swamped|slammed|crammed|snowed\s+under|spoken\s+for|breather|day\s+off|workload)\b|\b(?:heavy|hectic|light|quiet|crazy|rough|stressful|intense|chill)\s+(?:day|week|weekend|morning|afternoon|evening|night|schedule)\b"
            + @"|\b(?:tomorrow|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day|week(?:end)?|morning|afternoon|evening|night)\s+(?:(?:is|be|look(?:s|ing)?|going\s+to\s+be|really|very|so|too|pretty|that)\s+)*(?:heavy|hectic|light|quiet|crazy|rough|stressful|intense|chill)\b(?!\s+(?:on|with|in)\b)|\bhow\s+(?:heavy|hectic|light|quiet|crazy|rough|stressful|intense)\s+(?:is|does|will)\b"),
        OkTail = Words(@"(?:(?:行|成|可以|好|方便|合适|没问题)(?:吗|么|不|嘛|吧)|行不行|成不成|好不好|可不可以|合不合适|方不方便)[\s?？。!！]*$|\b(?:is|would|will)\s+(?:that|it|this)\s+(?:be\s+)?(?:ok(?:ay)?|fine|alright|all\s+right|possible|doable|good|work)\W*$|,\s*(?:is\s+(?:that|it)\s+)?(?:ok(?:ay)?|alright)\W*$"),
        // what a teacher or a rule allows, not the student's time
        Allowed = Words(@"带|用|迟|早退|交(?!朋友)|延|请假|退|改|抄|作弊|开卷|翻|缺|旷|逃|报名|选课|申请|打印|写(?!作业|报告|论文|完)|不[去来上]|\b(?:use|bring|submit|hand|skip|miss|retake|print|borrow|late|leave\s+early|write|extension|share|quit|drop|change|cancel|move|absent|remind|add|put)\b"),
        Dinner = Words(@"晚饭|晚餐|夜宵|\b(?:dinner|supper)\b"),
        // "which assignment should I start first": it is one of theirs
        FirstUp = Words(@"\b(?:which|what)(?:\s+(?<what>(?:assignment|task|homework|report|project|coursework|deadline)s?)|\s+(?:thing|one|work)s?)?(?:\s+of\s+(?:them|these|those|mine|my\s+\w+))?\s+(?:should|shall|must|do|would)\s+i\s+(?:start|do|finish|tackle|work|begin|handle|complete|focus|prioriti[sz]e|deal|worry|care|concentrate|think|look)(?:\s+(?:with|on|in|about|at))?(?(what)(?:\s+(?:first|next|now))?|\s+first)(?=\W*$|\s+(?:on|this|next|today|tomorrow|tonight|over|before|by)\b)");

    // whether one is busy or free, with no day said
    private static readonly Regex BusyWord = Words(@"(?<!(?<!现)在|帮)忙(?:不忙(?:得过来)?|不过来|得过来)?(?![帮着完活])|(?:有没有|有|没有?|得)(?:什么|啥|点|些)?(?:空(?:闲|余|档)?(?:的?时间)?(?![气调白格间姐军位座教])|闲(?:工夫|功夫|空)?|时间|工夫|功夫)|空不空|空着?(?=[吗么嘛不没])|闲不闲|闲着?(?=[吗么嘛不])|轻不轻松|轻松(?=[吗么嘛不])|还是(?:很|比较)?(?:闲|空|轻松)|(?<=(?:哪几?天|什么时候).{0,6})(?:空|闲)(?:一?[点些])?(?=\W|$)"
            + @"|(?:能不能|可不可以|能|可以)?(?:抽|腾|挤|匀)(?:得|不)?出来?(?:点|些)?(?:时间|空闲?|工夫|功夫)来?|时间(?:还)?(?:够不够|够)用?(?=\W|$|[吗么嘛不])"
            + @"|(?:日程|行程|安排|时间)?(?:排|安排|塞)?得?(?:满不满|紧不紧|(?:很|太|挺|比较|特别)?[满紧](?=[吗么嘛不]))|(?:日程|行程|安排|事(?:情|儿)?|课|会|考试|作业|任务)(?:多不多|(?:很|太|挺|比较|特别)?多(?=[吗么嘛不]))"
            + @"|\b(?:it\s+(?:(?:going\s+to|gonna)\s+be\s+)?(?:an?\s+)?(?:really\s+|very\s+)?busy\s+(?:time|day|week|month|period)|busy|free|available|swamped|slammed|overloaded|overbooked|booked(?:\s+up|\s+solid)?|packed|tied\s+up|snowed\s+under|hectic|workload|(?:free|spare)\s+time|(?:any|enough|got|have)\s+time|(?:a\s+lot|lots|much|too\s+much)\s+(?:going\s+on|on(?:\s+my\s+plate)?|to\s+do)|full|tight|light|heavy|empty|clear|open|(?:gaps?|room)(?=\s+in\s+my\s))\b"),
        BusyNot = Words(@"(?<!现)在忙|题|卷|\b(?:questions?|papers?|free\s+(?:to|of|from)|open\s+to)\b"),
        BusyLoose = Words(@"^(?!.*(?:忙|空|闲|时间|工夫|功夫|日程|行程|安排|事)).*多|^(?!.*(?:日程|行程|安排)).*[满紧]|轻松|时间(?:还)?够|\b(?:free(?!\s+time)|available|packed|hectic|workload|full|tight|light|heavy|empty|clear|open)\b"),
        OwnBusy = Words(@"[我咱](?!(?:们)?的?(?:妈|爸|哥|姐|弟|妹|室友|舍友|同学|朋友|老师|导师|教授|组员|队友|男朋友|女朋友|对象|家|爷爷|奶奶|电脑|手机)).{0,8}(?:忙不忙|忙(?=[吗么嘛])|忙不?得?过来|(?:有没有|有|没有?)(?:什么|啥|点|些)?(?:空(?![气调白格间姐军位座教])|时间(?![限表戳轴])|工夫|功夫)|[抽腾挤]得?出)"
            + @"|\b(?:am\s+i|i['’]?m|i\s+am)\s+(?:(?:too|really|that|so|very|already|getting|going\s+to\s+be|just|not)\s+)*(?:busy|swamped|overloaded|overbooked|tied\s+up)\b|\b(?:do|will|would)\s+i\s+(?:really\s+|even\s+|still\s+)?have\s+(?:any\s+|enough\s+|some\s+|the\s+)?(?:free\s+|spare\s+)?time\s+(?:for|to)\b|\bhow\s+busy\s+(?:am|will)\s+i\b"),
        BusyFill = Words(@"很|太|挺|蛮|比较|特别|非常|这么|那么|有点儿?|真的?|算|觉得|会不会|是不是|用不用|接下|日子|什么时候|几点|时候|目前|哪?几?天|\b(?:what|really|very|that|too|pretty|super|so|quite|kind\s+of|a\s+bit|going|gonna|been|much|how|when['’]?s?|which|days?|still|not|soon|anytime|some|spare|lots?|enough|get|getting|feeling|right|week|days|agenda|workload|like|look(?:s|ing)?)\b"),
        Lately = Words(@"最近|近期|近来|这阵子?|这段(?:时间|日子)|这些(?:天|日子)|这几天|接下来|眼下|手头|\b(?:lately|recently|these\s+days|coming\s+up|soon|anytime\s+soon|nowadays|currently)\b"),
        Now = Words(@"现在|这会儿|此刻|\b(?:right\s+now|now|at\s+the\s+moment)\b"),
        Opinion = Words(@"^\s*(?:那么?)?你(?:觉得|说|认为|感觉|猜)[，,\s]*(?=[我咱])|^\W*(?:so\s+)?(?:do|would)\s+you\s+(?:think|say)\s+(?=i\b|my\b)");

    private static readonly Regex NetFree = Words(@"没事|空|闲|轻松|冲突|撞|重叠|耽误|有(?:没有)?时间|抽|插|睡懒觉|休息|\b(?:free|clash\w*|conflict\w*|overlap\w*|time\s+(?:for|to)|room\s+for|slot|gap|squeeze|fit|open|empty|booked|good\s+to)\b"),
        NetDue = Words(@"(?:要|得|该|没|还没|快|有|必须)交(?![流通换友谈互])|交(?=的?(?:作业|报告|任务)|吗|没)|截止|到期|(?:没|未)(?:做|干|完|弄|搞|写|交)|作业|任务|\bddl|\b(?:due|deadlines?|left\s+to|still\s+have\s+to|hand\s+in|homework|assignments?|tasks?)\b"),
        // no day said: the seven days from today, when the words mean the time ahead or ask when
        Coming = Words(@"最近|近期|接下来|手头|目前|现在|下一?[个次场节]|还有|还剩|什么时候|几号|哪一?[天日]|几点|\b(?:when|next|left|coming|upcoming|soon|still|lately|these\s+days|now|ahead|first|what\s+day|which\s+day|any\s+deadlines?)\b"),
        OwnWord = Words(@"我|咱|自己|\b(?:i|i'm|i’m|i've|i’ve|i'll|i’ll|im|my|me|we|our|us)\b"),
        NobodyEn = Words(@"^\W*(?:is|are)\s+there\b|^\W*(?:free|busy)(?=\s*(?:\?|$|on|at|after|before|this|next|tom|tonight|mon|tue|wed|thu|fri|sat|sun))|^\W*which\s+(?:days?|afternoons?|mornings?|evenings?)\s+(?:has|have|is|are)\b|^\W*(?:any|anything|got(?=\s+(?:any\w*|something|nothing|plans?|stuff|much|a\s+lot|room|time|space|free|loads?)\b)|does\s+anything|do\s+any|is\s+anything|what(?:['’]?s|\s+is)\s+(?:on|next|due|left|planned|happening))\b|^\W*is\s+(?:mon|tues|wednes|thurs|fri|satur|sun)day\b"),
        StillToDo = Words(@"还(?:有|剩|差|要)[^，,。?？]{0,10}(?:没|要交|要做)|\bwhat(?:['’]?s|\s+is)\s+(?:next|left)\b|\bstill\s+(?:due|to\s+do)\b|\bdue\s+next\b"),
        Numbered = Words(@"\b(?:assignment|quiz|lab|test|exam|project|homework|tutorial)\s*\d|(?:作业|实验|测验|项目)\s*[一二三四五六七八九十\d]|第.{1,2}次"),
        // somebody else's day
        Others = Words(@"(?:我(?:们)?的?)?(?:妈妈?|爸爸?|哥哥?|姐姐?|弟弟?|妹妹?|室友|舍友|同学|朋友|老师|导师|教授|组员|队友|男朋友|女朋友|对象|家人|爷爷|奶奶|他们?|她们?|图书馆|食堂|学校|老板|教务处?)(?:今天|明天|后天|这|下|周|星期|礼拜|最近|\d|有|忙|几点|什么时候|上午|下午|晚上)"
            + @"|\b(?:is|are|does|do|did|will|would|can|could|has|have)\s+(?:my\s+|the\s+|our\s+)?(?:mum|mom|dad|mother|father|brother|sister|friends?|roommate|room-?mate|classmates?|lecturer|professor|prof|teacher|supervisor|tutor|boss|girlfriend|boyfriend|teammates?|he|she|they|library|canteen|cafeteria|campus|office|school|shop|gym|bank)\b"),
        OwnToo = Words(@"我(?!(?:们)?的?(?:妈|爸|哥|姐|弟|妹|室友|舍友|同学|朋友|老师|导师|教授|组员|队友|男朋友|女朋友|对象|家人|爷爷|奶奶))|\b(?:i|i'm|i’m|me)\b"),
        NetNot = Words(
            // how, why, what it means, what it is about
            @"怎么(?!样|这么)|如何|咋(?!样)|建议|推荐|为什么|为啥|什么意思|什么是|是什么(?=[?？。\s]*$)(?<!件事是什么|安排是什么|日程是什么)|区别|(?:讲|说|写|穿|吃|看|听|学|带|复习|预习|准备)(?:些|点)?(?:什么|啥|哪)|该说|讲(?:讲|一下|解|了)|考(?:什么|啥|哪|多少|的是|得|几章)|多少分|占|比例|第.{1,3}[章页题课讲]|[几哪]章|范围|重点|内容|要求|主题|题|格式|天气|下雨|下雪|气温|几度|新闻|放假|节是哪|翻译|总结|解释|模拟|软件|程序|手机|登录|是真的|天亮|天黑|(?<![周期生])日出(?![去门发])|日落|什么好(?!像)|比较好|最好|合适(?!(?:吗|么|不)[\s?？。]*$)|哪里?好玩|(?:能|可以|适合)(?:做|玩|干)(?:点|些)?(?:什么|啥)|写成|整理成|做成|列成|不去(?=吗|么|[?？])|^(?:老师|教授|您好|你好)[，,\s]|毕业|(?:要|用|得)(?:不要|不用)?带|(?:能|可以)[^，,。]{0,8}(?:写|抄)(?=吗|么|[?？]|$)|(?:考试|上课|开会)(?:时|的时候|期间)|多少字|谁(?!约)|邮件|邮箱|门户|笔记|在?哪里?(?:能|可以)?(?:看|找|查|设|改|点)"
            // what is allowed
            + @"|(?:能不能|可不可以|可以|能)(?:不能)?\s*(?:带|用|迟交|晚交|补交|(?:晚|迟)一?点?交|延|请假|退|改|换|查成绩|抄|作弊|开卷|翻书|缺|旷|逃|报名|选课|申请|打印|借|导|登|装|删)|\b(?:can|could|may)\s+(?:i|we)\s+(?:still\s+|also\s+|just\s+)?(?:use|bring|submit|hand\s+in|retake|resit|print|borrow|download|import|export|install|have\s+an?\s+extension|see\s+my\s+(?:grade|mark|result)\w*)\b"
            // a thing to be done now
            + @"|帮我(?!看|查|瞧|瞅|算|数)|给我|替我|你(?:能|可以|会|觉得|帮|说)|提醒我|记(?:一下|下来|住|得)|(?:加|放)(?:一?[个条场]|进|到|上)(?!.*(?:吗|么|不|[?？])\s*[?？]?$)|取消(?!了吗|了没|没)|删|改(?:到|成|一下)|推迟|挪|往后推"
            // what is past
            + @"|昨|前天|上个?(?:周|星期|礼拜|月|学期)|去年"
            + @"|\bhow\s+(?:do|does(?!\s+(?:my|\w+day|tomorrow|next|this))|should|can|to|come)\b|\bwhy\b|\bshould\s+(?:i|we|it)\b|\bsuggest|\brecommend|\bbest\b|\bgood\s+time\b|\bexplain|\btranslat|\bsummari[sz]|\bmeans?\b|\bmeaning\b|\bwhat\s+is\s+an?\b|\bwhat['’]s\s+an?\b|\bdifference|\bdefinitions?\b|\bchapter|\bpage\b|\bquestion\s+\d|\btopics?\b|\bcover(?:s|ed)?\b|\bformat\b|\bmarks?\b|\bweather\b|\brain|\bsnow|\bnews\b|\bholiday\b|\bhelp\s+me\b|\bdraft\b|\bemail\b|\bsaying\b|\bwear\b|\bopen\s+book|\bcalculator\b|\bapp\b|\bif\s+i\s+miss\b|\bbring\b|\bprepare\b|\bpack\b|\bsunset|\bsunrise|\bparking\b|\bdue\s+process|\bduring\s+(?:the|my|an?)\s+(?:exam|test|class|lecture|meeting)|\bneed\s+(?:an?|any)\s|\bwhat(?:['’]?s|\s+is)\s+on\s+(?:the|my)\s+(?:exam|test|quiz|midterm|final|syllabus|page|slides?)|\b(?:e?-?mails?|inbox|portal|notes?)\b|\bon\s+(?:tv|netflix)\b|\bhappening\s+(?:on\s+campus|in\s+the)\b|\bcredits?\b|^\W*dear\b|\bhelp\s*\?*$"
            + @"|\bremind\s+me\s+(?:to|about)\b|^\W*(?:add|put|set|book|cancel|delete|move|postpone|reschedule|plan|write|make|create|schedule)\b|\byesterday\b|\blast\s+(?:week|month|year|night|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b|\bago\b|\bdid\s+i\b|\byou\b|\bwas\b|\bwere\b");

    // "还能再安排一个会吗", "can I fit one more meeting in": asks whether there is room. The words of adding in it add nothing
    private static readonly Regex Fits = Words(
        @"(?:还能|能不能再|能再|还可以|可以再|能|可以)(?:不能|不可以)?再?(?:安排|排|加|塞|放|插|约|挤|接)(?:得?进去?|下|上)?(?:一?[个场节件次]|点)?\S{0,8}?(?=吗|么|不|[?？]|$)|\b(?:fit|squeeze|slot|cram)\s+(?:in\s+)?(?:another|one\s+more|an?|in)\b|\b(?:can|could)\s+i\s+(?:still\s+)?(?:fit|squeeze|take\s+on|have|do)\s+(?:another|one\s+more)\b");

    /// <summary>A question whether something more fits, with its adding words taken out: it is no request to add.</summary>
    public static string WithoutFit(string said) => Regex.IsMatch(said, "帮我|给我|请你?|你", RegexOptions.CultureInvariant) || !AsksZh.IsMatch(said) && !AsksEn.IsMatch(said) ? said
        : Fits.Replace(said, said.Any(SearchTerms.IsCjk) ? "有空" : "be free for");
}
