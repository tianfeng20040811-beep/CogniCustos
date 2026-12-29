using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Everyday sentences of the real window (W20, 12-24): which words of a sentence are the thing's name and which are its hour, its place, how often it is,
/// or what became of its due day.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const RegexOptions AnyCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// Work to hand in whose day was put later ("作业延到周日晚上十一点五十九", "the essay is extended to Sunday 11:59 pm"): it says when the work is due. "论文答辩延到…"
    /// is an event. 改到, 推迟, moved to are asked about as every change is (22a C1); these words say nothing of a change to the other readers.
    /// </summary>
    private const string WorkMovedWords =
        @"(?<=(?:作业|习题|论文|[初终]稿|终版|报告|课程设计)[^，。；,.;\n答会讲课考展赛]{0,8}?)(?:延长?|延期|延后|顺延|宽限)(?:到|至)"
        + @"|(?<=\b(?:assignment|homework|coursework|essay|reports?|submission|project|draft|proposal|thesis)\b(?:\s+(?!presentation|meeting|defen[cs]e|discussion|viva|session|talk|briefing)[\w']+){0,4}?\s+)(?:extended|pushed(?:\s+back)?)\s+(?:to|till|until)\b"
        + @"|\bextended\s+(?:the|our|my|this)\s+(?:[\w']+\s+){0,3}?(?:assignment|homework|coursework|essay|report|submission|project|draft|proposal|thesis)\s+(?:to|till|until)\b";

    private static readonly Regex WorkMoved = new(WorkMovedWords, AnyCase);

    /// <summary>"明天下午五点前把校园卡还给室友", "give the form to my advisor by 5pm": something to have done by then is due at that hour, it does not start there.</summary>
    private const string DoneByWords =
        @"(?:点半?|分|刻|\d|中午|晚上|下班|放学|(?:周|星期|礼拜)[一二三四五六日天末]|[号日末底])\s*(?:之|以)?前[^，。,.\n]{0,12}?(?:还[给掉了清]|还书|[寄填写做看读背弄办买洗修][了掉]|归还|交还|拿给|送到|送给|带给|寄出|缴|付款|付清|填好|填完|写完|写好|做完|做好|看完|读完|背完|弄完|弄好|搞定|完成|(?:弄|做|写|赶|画|整理|准备|剪|憋)出来|(?:准备|整理|改|练|剪|画|打印|复习|排练)[好完])"
        // 12-24: 「今晚十点之前得把打卡截图发群里」, "I need to email my CV to the lab by 5pm today": both were put down as an hour of an event
        + @"|(?:点半?|分|刻|\d|中午|晚上|下班|放学|(?:周|星期|礼拜)[一二三四五六日天末]|[号日末底])\s*(?:之|以)?前\s*(?:一定|务必|必须|需要|应该|记得|都|就|还)?\s*(?:要|得|该)?\s*(?:把|将)[^，。,.\n]{1,16}?(?:发(?:到|给|群|去|出|进|送|回|过去|上去|一下|布)|上传|传到|传给|报名|报上|打卡|登记|提交|递交|寄|转给|转发|打印|复印|拿回|取回|领回|订好|约好|买好|准备好|整理好)"
        + @"|(?<=\b(?:need|have|got|gotta|must|should|remember|forget|supposed)\s+(?:to\s+)?)(?:e-?mail|send|mail|post|upload|text|message|register|sign\s+up|apply|enrol+|renew|reply|print|fill\s+(?:in|out)|collect|pick\s+up|deliver|buy|book|call|share|scan|sign)(?!\s+(?:me|us)\b)\b[^.?!\n]{1,60}?\b(?:by|before)\s+(?:\d|noon|midnight)"
        // "a first draft of the speech has to be done before Sunday"
        + @"|\b(?:(?:has|have|needs?|got)\s+to|must|should)\s+be\s+(?:all\s+)?(?:done|finished|ready|written|complete(?:d)?|printed|sent(?:\s+off)?|uploaded|handed\s+in|submitted|in)\s+(?:by|before)\s+(?:\d|noon|midnight|tomorrow|tonight|(?:this|next|the)\s|(?:mon|tues|wednes|thurs|fri|satur|sun)day)"
        + @"|\b(?:give(?!\s+(?:me|us)\b)|return|pay|finish|complete|drop\s+off)\b[^.?!\n]{1,60}?\b(?:by|before)\s+(?:\d|noon|midnight|tomorrow|tonight|(?:this|next)\s|(?:mon|tues|wednes|thurs|fri|satur|sun)day)"
        // "remind me to fill in the housing form by Monday", 「周五前要签实习合同」: the last day for it, and no hour is to be asked about
        + @"|(?<!\byou\s+(?:please\s+)?)\b(?:e-?mail|send|mail|post|upload|text|message|register|sign(?:\s+up)?|apply|enrol+|renew|reply|respond|print|fill\s+(?:in|out)|collect|pick\s+up|deliver|buy|book|order|call|share|scan|fix|choose|read|revise|prepare|pack|update|(?<=\b(?:need|have|got|must|should|remember|forget|supposed|me|gotta)\s+(?:to\s+)?)write)(?!\s+(?:me|us)\b)\b[^.?!\n]{1,60}?\b(?:by|before)\s+(?:tomorrow|tonight|(?:this|next)\s+(?:week|month|mon|tues|wednes|thurs|fri|satur|sun)|(?:mon|tues|wednes|thurs|fri|satur|sun)day)"
        + @"|(?:(?:周|星期|礼拜)[一二三四五六日天末]|[号日末底]|[今明后]天|[今明]晚)\s*(?:之|以)?前\s*(?:我们?|咱们?)?\s*(?:还|也|就|都|一定|务必|最好)?\s*(?:要|得|必须|需要|应该|记得|该)?\s*(?:(?:去|来|到)[^，。,.\n]{0,6}?)?\s*(?:签(?!到|名会|售)|回复|答复|订|预[订约]|买|寄|报名|选课|选好|注册|登记|续[费借签]|打印|复印|领|退(?!休)|联系|通知|告诉|申请|办(?!公)|收拾|打扫|还(?=书|钱|款|给|掉|清|了))";

    /// <summary>What <see cref="WorkMovedWords"/> leaves in a task's name, and who said it ("老师说作业延到").</summary>
    private static readonly Regex MovedInName = new(
        @"\s*(?:(?<![问请办求量])(?<!申请)(?:时间|日期)?(?:又|已经?|可以)?(?:延长?|延期|延后|顺延|宽限)(?:到|至)?|\b(?:(?:is|are|was|has|have|been|got|now)\s+)*(?:extended|pushed(?:\s+back)?)(?:\s+(?:to|till|until))?)\s*(?=\u0001|$)"
        + @"|^\s*(?:老师|教授|导师|讲师|助教|班长|课代表|学校|群里)(?:刚刚?|今天|又)?(?:说|讲|通知|宣布)了?\s*[，,：:]?\s*(?=\S{2})", AnyCase);

    /// <summary>"早上七点四十的火车", "the train leaves at 7:40 am": a clause whose own words only say what the hour is of, for the thing of the clause beside it.</summary>
    private static readonly Regex HourOfIt = new(
        @"^(?:坐|乘|搭|赶|是|那天|当天|就|准时|统一|大家|的|\s)*(?:火车|高铁|动车|飞机|航班|大巴|巴士|班车|校车|汽车|客车|车|船|渡轮|轮渡|车票|机票|票|场次?|那[场班]|开始|开场|出发|集合|起飞|发车|开车|见面?|到达?|入场|检票|登机)(?:票|出发|开|走)?$"
        + @"|^(?:(?:the|my|our|a|an|it|its|it's|we|i|by|on|with|taking|take)\s+)*(?:train|bus|coach|flight|plane|ferry|ride|ticket|leaves?|leaving|departs?|starts?|begins?|take-?off|meet(?:ing)?\s+up)(?:\s+(?:is|leaves?|departs?|starts?|goes))?$"
        + @"|^(?:大概|大约|差不多|左右|应该|around|about|roughly|approximately|probably|maybe|say)(?:是|在|左右)?$", AnyCase);   // "Haircut the day after tomorrow, around 3 pm"

    /// <summary>
    /// "1月3号回家，早上七点四十的火车": a day with no hour, and beside it an hour with no day that is only of that thing (<see cref="HourOfIt"/>), are one thing with
    /// both. They were taken for two things, and the first was asked for its hour.
    /// </summary>
    private List<string> WithItsHour(List<string> things, out string? dayClause)
    {
        _whereOf.Clear();
        var today = FrameClock().Date;
        dayClause = null;
        for (var i = 0; i + 1 < things.Count; i++)
        {
            var (a, b) = (Parts(things[i]), Parts(things[i + 1]));
            var (thing, hour) = a is { Dated: true, Hours: null } && b is { Dated: false, Hours: not null } ? (things[i], b.Hours)
                : b is { Dated: true, Hours: null } && a is { Dated: false, Hours: not null } ? (things[i + 1], a.Hours) : (null, null);
            var beside = thing == things[i] ? things[i + 1] : things[i];
            if (thing is null) continue;
            // "mum lands on Saturday, picking her up from the airport at 10am", 「老妈周六到，上午十点去接她」: the day is hers, and what is to be done stands beside it
            if (SomebodyComes.IsMatch(TitleFromSentence(thing)) && !HourOfIt.IsMatch(TitleFromSentence(beside)) && TitleFromSentence(beside).Length > 1 && ImageEvents.DatesIn(thing, today) is [var then])
            {
                things[i] = then.Text + (beside.Any(SearchTerms.IsCjk) ? string.Empty : " ") + beside;
                things.RemoveAt(i + 1);
                continue;
            }

            // "group meeting on Friday, 3pm at the library", 「期中考试12月29日，上午九点在讲堂B」: the hour and where it is, of the thing beside it
            var where = JustWhere(beside);
            if (where is null && !HourOfIt.IsMatch(TitleFromSentence(beside))) continue;
            // "我明天得早起，早上七点半的火车": the day clause says nothing of the thing, so the train is it
            if (UpEarly.IsMatch(TitleFromSentence(thing)) && ImageEvents.DatesIn(thing, today) is [var on])
            {
                things[i] = on.Text + (beside.Any(SearchTerms.IsCjk) ? string.Empty : " ") + beside;
                things.RemoveAt(i + 1);
                continue;
            }

            dayClause = thing;
            things[i] = thing + " " + hour;
            if (where is not null) _whereOf[things[i]] = where;
            things.RemoveAt(i + 1);
        }

        return things;

        (bool Dated, string? Hours) Parts(string clause) => (SaysDay(clause), IntentFrame.AllTimes(clause) is [var only] ? only.Text : null);
    }

    private static readonly Regex SomebodyComes = new(@"^(?:(?!我|咱)[^\s，,]{1,6}?)(?:要|会|就|才)?(?:到|来|回来|抵达|过来|落地|回国|到校|到家|到站)了?$|^(?!I\b|we\b)(?:[A-Za-z'’]+\s+){1,3}(?:is\s+|are\s+|will\s+be\s+|will\s+)?(?:lands?|landing|arrives?|arrive|arriving|com(?:e|es|ing)(?:\s+over|\s+back|\s+down|\s+up)?|gets?\s+(?:here|in|back)|fl(?:y|ies|ying)\s+in|visit(?:s|ing)?|in\s+town)$", AnyCase);

    /// <summary>
    /// 「周六早上有课，八点看电影」 with 有课 taken for the name (a small model does): eight o'clock is the film's. The name in the clause of the only hour, when the
    /// one taken stands in another clause that says a day or a half of it.
    /// </summary>
    private string? NameOfHour(string message, string title)
    {
        if (message.Contains('\n') || title.Length == 0) return null;
        var clauses = Clause.Split(message).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (clauses.Where(c => BareHourIn(c) is not null || IntentFrame.AllTimes(c).Count > 0).ToList() is not [var its] || its.Contains(title, StringComparison.OrdinalIgnoreCase) || SaysDay(its)
            || !clauses.Any(c => c != its && c.Contains(title, StringComparison.OrdinalIgnoreCase) && (SaysDay(c) || IntentFrame.SaysHalfOfDay(c)))) return null;
        return TitleFromSentence(its) is { Length: >= 2 } name && !HourOfIt.IsMatch(name) && !WhenItEnds.IsMatch(its) && JustWhere(its) is null && !PlaceInName.IsPlace(name) && !OnlyAsksToAdd(name) ? name : null;
    }

    private static readonly Regex UpEarly = new(@"^(?:得|要|需要|必须|还得|又要|会|就)*(?:早起|起(?:个)?(?:大)?早|早点起床?|起床|出门|有事(?:情)?|很?忙|没空)了?$|^(?:(?:I|we|have|need|got|must|to|be|get|will|am|are|up|out)\s+)*(?:up\s+early|early|out|busy|wake\s+up(?:\s+early)?|get\s+up(?:\s+early)?)$", AnyCase);

    // where a thing of the sentence is, said in the clause of its hour
    private readonly Dictionary<string, string> _whereOf = new(StringComparer.Ordinal);

    /// <summary>The place, when nothing else is left of the clause once the hour is out: "3pm at the library", 「下午三点在图书馆」.</summary>
    private static string? JustWhere(string clause) => BareClock.Replace(IntentFrame.WithoutDatesAndTimes(clause), " ").Trim(' ', '，', ',', '。', '.', '、') is { Length: > 2 } rest
        && (rest.Any(SearchTerms.IsCjk) ? rest[0] == '在' && OnlyAPlace(rest) : InSomePlace.IsMatch(rest)) && LeadsToPlace.Replace(rest, string.Empty).Trim() is { Length: > 1 } place ? place : null;

    private static readonly Regex LeadsToPlace = new(@"^(?:在|(?:at|in|@)\s+(?:the\s+)?)\s*", AnyCase);

    private static readonly Regex InSomePlace = new(@"^(?:at|in|@)\s+(?!(?:my|your|the|all|least|most|first|last)$)(?:the\s+|our\s+|my\s+)?(?!.*(?<!build|park)ing\b)(?!.*\b(?:with|to|and|then|for|about|before|after|until|till)\b)[\w'’.&/ -]{2,40}$", AnyCase);

    private bool SaysDay(string clause) => ImageEvents.DatesIn(clause, FrameClock().Date).Count > 0 || IntentFrame.DayOnly(clause, FrameClock().Date) is not null
        // 12-26: "coming back on the 4th": read as no day at all, and the day of the thing before was put behind it
        || OrdinalDay.IsMatch(clause) && ImageEvents.DatesIn(RelativeDates.SpelledOut(clause, FrameClock().Date), FrameClock().Date).Count > 0;

    private static readonly System.Text.RegularExpressions.Regex OrdinalDay = new(@"\b\d{1,2}(?:st|nd|rd|th)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The hour of a thing whose clause says a day and no hour stands in a clause beside it with no half of the day ("周六晚上看电影，八点开始").</summary>
    private bool HourBeside(string day, string message)
    {
        if (!SaysDay(day) || IntentFrame.AllTimes(day).Count > 0 || BareHourIn(day) is not null) return false;
        return Clause.Split(message).Select(c => c.Trim()).Where(c => c.Length > 0 && !day.Contains(c, StringComparison.Ordinal) && !SaysDay(c) && BareHourIn(c) is not null).ToList() is [var one]
            && BareClock.Replace(IntentFrame.WithoutDatesAndTimes(one), " ").Trim() is var rest && (rest.Length == 0 || HourOfIt.IsMatch(rest));
    }

    /// <summary>
    /// The name the model copied, set right by the sentence: with what is done with it ("要把表交给辅导员" was 表), without a clause of its own that is the
    /// place, and without "每天".
    /// </summary>
    private static (string Name, string? Place) NameApart(string title, string place, string message)
    {
        if (title.Length == 0) return (title, null);
        string? found = null;
        var parts = NameClause.Split(title).Where(p => p.Trim().Length > 0).ToList();
        if (parts.Count > 1)
        {
            var rest = parts.Where(p => !IsPlace(p)).ToList();
            if (rest.Count > 0 && rest.Count < parts.Count)
            {
                found = place.Length > 0 ? null : WhereLead.Replace(parts.First(IsPlace), string.Empty).Trim();
                title = string.Join(title.Any(SearchTerms.IsCjk) ? "，" : ", ", rest.Select(p => p.Trim()));
                // a copied name ends at 40 characters, the place among them
                if (Clause.Split(message).Select(c => NameFromSentence(c)).FirstOrDefault(n => n.Length > title.Length && n.StartsWith(title, StringComparison.OrdinalIgnoreCase)) is { } whole) title = whole;
            }
        }
        // "图书馆讨论室2 和小组对PPT": a space in Chinese parts the two as a comma does
        else if (place.Length > 1 && title.StartsWith(place + " ", StringComparison.Ordinal) && title[(place.Length + 1)..].TrimStart() is [var first, _, ..] behind && SearchTerms.IsCjk(first)) title = behind;

        title = AsksReminder.Replace(HasThing.Replace(title, string.Empty), string.Empty);   // "我周五下午三点有个面试" copied as "有个面试"
        if (IntentFrame.RepeatsDaily(message) && DailyInName.Replace(title, " ").Trim() is { Length: >= 2 } once)
        {
            // "每天晚上十点吃药" copied whole: the hour goes with 每天
            title = WithoutWhen(once, TurnClock.Today).Trim('\u0001', ' ', '，', ',') is { } bare && !bare.Contains('\u0001') && ContentOf(bare).Length >= 2 ? bare : once;
        }

        // "call my mum at 8 tonight" copied as "call my mum at 8": when it is has its own field
        if (WhenAtEnd.Match(WithoutWhen(title, TurnClock.Today)) is { Success: true } when && when.Groups["n"].Value is { } name && !name.Contains('\u0001') && ContentOf(name).Length >= 2 && !NamedDay.IsMatch(title)) title = name;
        if (IntentFrame.RepeatsDaily(message)) title = Regex.Replace(title, @"(?<=\S)\s+(?:every|each)$", string.Empty, AnyCase);   // "take my pills every [night at 10]"
        title = Regex.Replace(title, @"(?<=\S)\s+the$", string.Empty, AnyCase);   // "Haircut the [day after tomorrow]"
        title = Going.Replace(title, string.Empty);
        if (IntentFrame.AllTimes(message).Count > 0)
        {
            title = FromTo.Replace(title, string.Empty);   // "I've got a shift from 6 to 10 [tonight]"
            title = HalfApart.Replace(title, string.Empty);   // "[后天]下午 [3pm] 开会"
            title = Regex.Replace(title, @"(?<=\S{2})(?:\s+(?:today|tomorrow))?\s+(?:at\s+)?(?:noon|midday)$", string.Empty, AnyCase);   // "lunch with Amy [tomorrow] noon"
        }

        title = CutFromWhen(title, message);
        if (place.Length == 0 && found is null && PlaceAtEnd.Match(title) is { Success: true } at && (NamesEvent(at.Groups["n"].Value) || Meal.IsMatch(at.Groups["n"].Value))) (title, found) = (at.Groups["n"].Value, at.Groups["p"].Value);
        title = Having.Replace(title, string.Empty);
        if (IntentFrame.AllTimes(message).Count > 0) title = Regex.Replace(title, @"(?<=\w{3})\s+(?:starts|begins|kicks\s+off)$", string.Empty, AnyCase);   // "the night shift starts at 10pm"
        if (title.Length > 0) title = OnlineAtEnd.Replace(title, string.Empty);   // "开会 online": where it is has its own field
        return (WithItsVerb(title, message), found);

        bool IsPlace(string part) => WhereLead.Replace(part, string.Empty).Trim() is { Length: > 1 } p && (p.Equals(place, StringComparison.OrdinalIgnoreCase) || place.Length == 0 && ImageEvents.OnlySaysWhere(p));
    }

    /// <summary>
    /// Calendar cases on real models (12-24): a name copied from the middle of a day or an hour. "[明天]开会到[五点]" was called 开会到, "29 [Dis 2pm tutorial]" and
    /// "9pm [to 12 revision]" kept what stood before the name, "[Meeting Dec 28 to 30]" the days behind it. A course code left out in front of it comes back.
    /// </summary>
    private static string CutFromWhen(string title, string message)
    {
        var at = title.Length < 2 ? -1 : message.IndexOf(title, StringComparison.Ordinal);
        if (at < 0) return title;
        var (before, behind) = (message[..at], message[(at + title.Length)..]);
        var name = title;
        if (UntilEnd.IsMatch(name) && HourFirst.IsMatch(behind)) name = Regex.Replace(UntilEnd.Replace(name, string.Empty), @"^(\p{IsCJKUnifiedIdeographs})(\S+)\1$", "$1$2");   // "写作业写到[十点]"
        if (Regex.IsMatch(before, @"\d(?:st|nd|rd|th)?\s*$", AnyCase)) name = MonthFirst.Replace(name, string.Empty);
        if (Regex.IsMatch(before, @"(?:\d|[ap]\.?m\.?)\s*$", AnyCase)) name = ToHour.Replace(name, string.Empty);
        if (name.Length < title.Length && name != title && ImageEvents.TimeOf(name) is { Text.Length: > 0 } hour && name.StartsWith(hour.Text, StringComparison.Ordinal)) name = name[hour.Text.Length..].TrimStart();
        if (DaysAtEnd.Match(WithoutWhen(name, TurnClock.Today)) is { Success: true } days && days.Groups["n"].Value is { } left && !left.Contains('\u0001')) name = left;
        if (CodeBefore.Match(before) is { Success: true } code && !CourseCode.IsMatch(name)) name = code.Groups["c"].Value + " " + name.TrimStart();
        return ContentOf(name).Length < 2 ? title : name.Trim();
    }

    private static readonly Regex UntilEnd = new(@"(?<=\S)(?:(?<![签报迟直])[到至]|\s+(?:until|till?))$", AnyCase);
    private static readonly Regex HourFirst = new(@"^\s*(?:(?:早上|上午|中午|下午|傍晚|晚上|半夜|凌晨)\s*)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*(?:[点點时:：]|[ap]\.?m\b|$)|^\s*(?:noon|midnight|\d{1,2}(?=\s*(?:$|[,.;]|on\b|today|tomorrow|tonight)))", AnyCase);
    private static readonly Regex MonthFirst = new(@"^(?:jan|feb|mac|mar|apr|mei|may|jun|jul|ogos|aug|sept?|okt|oct|nov|dis|dec)[a-z]*\.?,?\s+(?=\S)", AnyCase);
    private static readonly Regex ToHour = new(@"^(?:to|till?|until|-|–)\s*\d{1,2}(?::\d{2})?\s*(?:[ap]\.?m\b\.?)?\s+(?=\S{2})", AnyCase);
    private static readonly Regex DaysAtEnd = new(@"^(?<n>.*?\S)\s*(?:\b(?:on|from)\s+)?\u0001(?:\s*(?:\b(?:to|and|or|till?|until)\b|[-–,&、和到至跟])\s*(?:\u0001|\d{1,2}(?:st|nd|rd|th)?\b))+\s*$", AnyCase);
    private static readonly Regex CodeBefore = new(@"(?:^|\s)(?<c>[A-Z]{2,4}\s?\d{3}[A-Z]?)\s+$", RegexOptions.CultureInvariant);
    private static readonly Regex Meal = new(@"\b(?:breakfast|brunch|lunch|dinner|supper|coffee|drinks|tea|party)\b", AnyCase);

    /// <summary>"lunch tomorrow 12:30 at Cafe 5": the day stood between, and the name was called "lunch at Cafe 5".</summary>
    private static readonly Regex PlaceAtEnd = new(@"^(?<n>\S.{2,}?)\s+(?i:at|in)\s+(?<p>(?:the\s+)?(?:[A-Z][\w'’-]*(?:\s+[A-Z\d][\w'’-]*){0,3}|(?:\w+\s+)?(?:library|cafeteria|canteen|gym|room\s+\w+)))$", RegexOptions.CultureInvariant);

    /// <summary>"I'm going home": the name is what is done.</summary>
    private static readonly Regex Going = new(@"^\s*(?:I['’]?m|I\s+am|we['’]?re|we\s+are)\s+(?=\w+ing\b)", AnyCase);

    /// <summary>"I've got a shift", "we have a group meeting", "there's a talk": the name is the thing.</summary>
    private static readonly Regex Having = new(@"^\s*(?:(?:I|we)(?:\s*['’]ve\s+got|\s+have\s+got|\s*['’]ve|\s+have|\s+got)|there(?:\s*['’]s|\s+is|\s+will\s+be))\s+(?:an?|my|our|the|another)\s+(?=\S{2})", AnyCase);

    private static readonly Regex FromTo = new(@"(?<=\S{2})(?:\s+(?:is|are|runs?|goes))?\s+(?:from|between)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:to|till|until|and|-|–)\s*\d{1,2}(?:[:.]\d{2})?(?:\s+(?:(?:on|in|at)\s+)?(?:the\s+)?(?:morning|afternoon|evening|night|tonight)?)?\s*$", AnyCase);

    private static readonly Regex OnlineAtEnd = new(@"(?<=\S{2})\s+(?:online|线上|网上)$", AnyCase);

    private static readonly Regex HalfApart = new($@"^\s*(?:{SpokenTimes.Period})\s+(?=\S{{2}})", RegexOptions.CultureInvariant);

    /// <summary>"晚上看电影" of a clause whose 晚上 was of the hour in the next one; 下午茶 is a thing.</summary>
    private static readonly Regex HalfLead = new($@"^\s*(?:{SpokenTimes.Period})(?![好茶])\s*(?=\S{{2}})", RegexOptions.CultureInvariant);

    /// <summary>"Remind me to call my mum" copied with what asks for it.</summary>
    private static readonly Regex AsksReminder = new(@"^\s*(?:(?:请|到时候?|记得)?\s*提醒(?:我们?|一下)*\s*(?=\S{2})|记得(?:要)?\s*(?=[^\s的]\S)|(?:please\s+)?(?:remind\s+(?:me|us)\s+(?:to|about|of)|remember\s+to|don['’]?t\s+(?:let\s+me\s+)?forget\s+(?:to|about))\s+(?=\S{2}))", AnyCase);

    private static readonly Regex HasThing = new(@"^\s*(?:我们?)?\s*(?:还)?有(?:一|两)?(?:个|场|节|次|门|堂)\s*(?=\S{2})(?!.*的)|^\s*(?:我们?)?\s*(?:还)?有(?![机限效氧关没空])(?=[^，,。的]{0,10}(?:考试|小测|测验|测试|随堂测|面试|答辩|讲座|会议|例会|组会|班会|彩排|比赛|球赛|演出|补课)$)", AnyCase);

    private static readonly Regex WhenAtEnd = new(@"^(?<n>.*?\S)\s*[,，]?\s*(?:(?:\b(?:at|on|by|from|in\s+the|this)\s*)?(?:\u0001|(?<=\bat\s+)\d{1,2}(?:[:.]\d{2})?(?![\d:])|(?<=[\u0001\d]\s*)\b(?:morning|afternoon|evening|night)\b)[\s,]*)+$", AnyCase);

    private static readonly Regex NamedDay = new(@"\b(?:good|black|ash|palm|cyber|super|easter)\s+\w+day$", AnyCase);

    private static readonly Regex NameClause = new(@"[，,；;]+", RegexOptions.CultureInvariant);

    private static readonly Regex WhereLead = new(@"^\s*(?:(?:地点|地址|教室|venue|location|place)\s*[:：]\s*|在\s*|于\s*|@\s*|(?:at|in)\s+(?:the\s+)?)", AnyCase);

    /// <summary>Not 每日一题 or a daily stand-up, which are names.</summary>
    private static readonly Regex DailyInName = new(@"每天(?:都|要)?|每[晚早](?:上|都|要)*|天天|每日(?=\s)|\b(?:every\s*(?:day|morning|afternoon|evening|night)|each\s+day)\b|\bdaily$", AnyCase);

    private static string WithItsVerb(string title, string message)
    {
        if (title.Length is 0 or > 24) return title;
        var its = Regex.Escape(title);
        foreach (var clause in Clause.Split(message).Where(c => c.Contains(title, StringComparison.OrdinalIgnoreCase)))
        {
            var whole = HalfLead.Replace(NameFromSentence(clause), string.Empty);   // "晚上复习高数" with no hour
            if (whole.Length <= title.Length) continue;
            // with whom: "和小李讨论PPT" copied as "讨论PPT"
            if (Regex.IsMatch(whole, @"^(?:和|跟|与|同|陪)[^，,。的]{1,8}" + its + @"$|^" + its + @"\s+with\s+\w.{0,24}$", AnyCase)) return whole;
            // an exam or its revision is no class: "后天考线性代数" copied as "线性代数" (1.5B, 12-24)
            if (Regex.IsMatch(whole, "^(?:补考|重考|监考|考|复习|预习)" + its + "$", RegexOptions.CultureInvariant)
                || Regex.IsMatch(whole, @"^(?:revise|revision|review|study|resit|retake)\s+(?:for\s+)?(?:(?:the|my|our)\s+)?" + its + "$", AnyCase)) return whole;
            if (Regex.IsMatch(whole, @"^(?:把|将)\s*(?:我的|我们的|[这那][份张个本些]?)?\s*" + its + @"\s*(?!的)\S{2,}", RegexOptions.CultureInvariant)
                || Regex.IsMatch(whole, @"^(?:hand|give|send|return|bring|take|pass|deliver|submit|e-?mail|mail|post|drop)\s+(?:in\s+|off\s+|back\s+)?(?:(?:the|my|our|a|an|this|that)\s+)?" + its + @"\s+(?:back\s+|in\s+)?(?:to|with|at)\s+\w", AnyCase)
                || Regex.IsMatch(whole, @"^(?:return|pay|renew|collect|pick\s+up|drop\s+off|print|finish|complete)\s+(?:(?:the|my|our|a|an|this|that)\s+)?" + its + "$", AnyCase)) return whole;
        }

        return title;
    }

    /// <summary>
    /// "提醒我每天晚上十点吃药": the calendar has no entries that repeat, so the next one is put down, today while the hour is still to come, and the answer says it is
    /// only that one (T107). It asked "是哪一天？".
    /// </summary>
    private void NextOfDaily(OpenFrame f)
    {
        if (f.Item is not null || f.Date is not null || f.DateOptions.Count > 0 || f.Clash is not null || f.Start is not { } start || !IntentFrame.RepeatsDaily(f.Said)) return;
        var now = FrameClock();
        var ahead = SpokenTimes.NightTwelve(f.TimeWords) is not null || string.CompareOrdinal(start, now.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)) > 0;
        (f.Date, f.DateWords, f.Daily) = (ahead ? now.Date : now.Date.AddDays(1), null, true);
    }

    public static bool WorkMovedForTests(string message) => WorkMoved.IsMatch(message);

    public static string NameApartForTests(string title, string place, string message) => NameApart(title, place, message).Name;
}
