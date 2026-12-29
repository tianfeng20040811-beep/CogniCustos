using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24: how long a thing takes, said about one that is there or was just put down: "the group meeting is 2 hours long", 「小组会延长半小时」, "make it 2 hours" after "the end time is a guess".
/// Each is a change of its end, so the sentence is read with the start and the new end in it and goes the way of every change. In a new sentence that says no hour ("2 hours of revision on
/// Saturday") the length is kept until the hour is known. The lengths themselves are found in <see cref="RelativeDates"/>.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The change 「小组会可能会开到五点」 would be, for the answer that only works it out.</summary>
    private string? _perhapsTo;

    /// <summary>The minutes this turn's sentence says the new thing takes, when it says no hour.</summary>
    private int? _takes;

    private const string LongLeadEn = @"^\s*(?:(?:please|can\s+you|could\s+you|actually|ok(?:ay)?|so|and|oh|also|sorry|no|hmm|well|then)[,\s]+)*", LongTailEn = @"(?:\s+(?:long|instead|please|now|in\s+total|or\s+so|then))*\s*[.!]*\s*$",
        LongTailZh = @"(?:左右|的样子|就行|就好|就够了?|吧|了|啊|呢|哈)*\s*[。.!！]*\s*$", SomeHourZh = @"(?:(?:凌晨|早上|上午|中午|下午|傍晚|晚上)\s*)?(?:" + BareHourZh + @"|\d{1,2}[:：]\d{2})", ThingZh = @"(?<x>[^，,。；;？?\n]{0,24}?)", ThingEn = @"(?:the\s+|my\s+|our\s+)?(?<x>[^,.;:?!\n]{2,40}?)";

    private static readonly Regex
        // 「小组会改成两个小时」, 「小组会要开两个小时」
        TakesZh = new(@"^\s*(?:(?:对了|哦|嗯|那|然后|其实|不对)[，,\s]*)*(?:把|将)?" + ThingZh + @"(?:的?(?:时长|时间|长度))?(?<aux>(?:也|都|其实|应该|大概|得|要|会|需要|一共|总共|全程)*)(?:改成|改为|改到|变成|变为|延长到|延长成|缩短到|缩短成|缩到|加到|开|上|是|有|持续|设成|设为|定为|定成|考|打|学)?(?:大概|大约|差不多|要|是)*(?<!提前|提早|推迟|推后|延后|延迟|晚|早|迟|往后|往前|后移|前移|赶|靠|压|砍|减|增|多给|再给|挪|移|拖|延|每|隔|过|再|还有|剩|花|走|车|后|前|多|少)"
            + RelativeDates.LongZh + LongTailZh, Loose),
        // 「小组会延长半小时」, 「小组会晚半小时结束」, 「多开半小时」
        LongerZh = new(@"^\s*(?:把|将)?" + ThingZh + @"(?:的?(?:时长|时间))?(?:也|都|要|得|会|再|可能要)*(?:(?<less>缩短|减少|少开|少上|提前结束|提早结束|早结束)|延长|加长|多开|多上|多留|多给|再给|增加|再开|再加|晚结束|推迟结束|延后结束)(?:了|个)?" + RelativeDates.LongZh + LongTailZh
            + @"|^\s*(?:把|将)?" + ThingZh + @"(?:也|都|要|得|会|可能要)*(?:(?<less>提前|提早|早)|晚|推迟|延后)" + RelativeDates.LongZh + @"(?:左右)?(?:才)?(?:结束|散会|下课|完|散场)" + LongTailZh, Loose),
        TakesEn = new(LongLeadEn + @"(?:(?:make|set|change|keep|extend|shorten|cut|lengthen|stretch|reduce)\s+" + ThingEn + @"\s+(?:to\s+(?:be\s+|last\s+)?|last\s+|be\s+|for\s+)?|" + ThingEn
            + @"(?:\s+(?:is|will|should|would|might)(?:\s+(?:going\s+to\s+)?(?:be|take|last|run))?|['’](?:s|ll\s+(?:be|take|last))|\s+(?:takes?|lasts?|runs?(?:\s+for)?))\s+)(?:(?:now|only|actually|probably|just|about|around|roughly|for)\s+)*" + RelativeDates.LongEn + LongTailEn, Loose),
        LongerEn = new(LongLeadEn + @"(?:(?:(?<less>shorten|cut|reduce)|extend|lengthen|stretch|prolong)\s+" + ThingEn + @"\s+(?:by|for)\s+(?:another\s+|an\s+extra\s+|about\s+)*" + RelativeDates.LongEn + @"|add\s+(?:another\s+|an\s+extra\s+)?" + RelativeDates.LongEn + @"\s+to\s+" + ThingEn
            + "|" + ThingEn + @"\s+(?:runs?|takes?|lasts?|will\s+(?:run|take|last|be)|is)\s+" + RelativeDates.LongEn + @"\s+(?:(?<less>shorter)|longer)|" + ThingEn + @"\s+(?:ends?|finish(?:es)?|will\s+(?:end|finish))\s+" + RelativeDates.LongEn + @"\s+(?:(?<less>earlier)|later))" + LongTailEn, Loose),
        // "2 hours", "it's 2 hours", 「要两个小时」, 「开两个小时吧」: about the last one
        OnlyLongZh = new(@"^\s*(?:(?:对了|哦|嗯|不对|其实|大概|大约|差不多|应该|估计|要|得|会|需要|就|改成|改为|开|上|打|学|时长|持续|一共|总共|全程|是|它|这个|那个|时间|也|都)[，,\s]*)*" + RelativeDates.LongZh + LongTailZh, Loose),
        OnlyLongEn = new(LongLeadEn + @"(?:(?:make|it|it['’]?s|it['’]ll|that|that['’]?s|this|be|is|will|should|would|takes?|lasts?|for|about|around|roughly|probably|going\s+to|only|just|maybe|more\s+like)\s+)*" + RelativeDates.LongEn + LongTailEn, Loose),
        // 「开到六点」, 「小组会六点结束」, "until 5", "the group meeting runs until 6": the start stays, the end is said
        EndsThenZh = new(@"^\s*(?:(?:对了|哦|嗯|那|不对|其实|大概|大约|差不多|应该|估计)[，,\s]*)*" + ThingZh + @"(?<aux>(?:也|都|应该|大概|得|要|会|一直|是|预计|估计)*)(?:(?:开|上|打|学|考|看|玩|待|弄|做|练|持续|延|延长|延续|排练|复习)?(?<![改挪换调推移提])(?:到|至)\s*(?<t>" + SomeHourZh + @")\s*(?:左右|为止|结束|散会|下课|散场|就行|就好|吧|了)*|(?<t>"
            + SomeHourZh + @")\s*(?:左右|就|才|会|能)*(?:结束|散会|下课|散场|完事)(?:了|吧)?)\s*[。.！!]*\s*$", Loose),
        EndsThenEn = new(LongLeadEn + @"(?:the\s+|my\s+|our\s+)?(?!(?:move|push|shift|change|reschedule|postpone|delay|put|bring|remind)\b)(?<x>[^,.;:?!\n]{0,40}?)\s*(?<=^|[\s,])(?:(?:will|should|would|might)\s+)?(?:(?:ends?|finish(?:es)?|is\s+over|be\s+over|wraps?\s+up)\s+(?:at|by|around|about)|(?:(?:runs?|lasts?|goes|go|stays?|is|be|make\s+it|it['’]?s)\s+(?:on\s+)?)?(?:until|till))\s+(?:about\s+|around\s+)?"
            + @"(?<t>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?)(?:\s+(?:now|instead|please|actually))*\s*[.!]*\s*$", Loose),
        ItSelf = new(@"^(?:it|that|this|that\s+one|this\s+one|它|这个?|那个?|时间|时长)?$", Loose);

    /// <summary>The sentence with the start and the new end in it, when it says how long a thing that is there takes; as it is when it does not.</summary>
    private async Task<string> LengthenAsync(string message, CancellationToken ct)
    {
        if (message.Length > 100 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        // 「小组会四点前能结束吗」, "can the group meeting end by 4?": when it ends is in the calendar
        // 「小组会六点结束」 sets the end; 「小组会六点能结束吗」 asks for it
        if ((english ? EndAskedEn : EndAskedZh).Match(message) is { Success: true } ending && (english || LnAsks.IsMatch(message)) && await NamedWholeAsync(ending, ct).ConfigureAwait(false) is [var endsAt, ..])
            return PlannerTools.TitleAndPlace(endsAt.Title ?? string.Empty, endsAt.Place).Title is var called && english ? $"what time does {called} end?" : called + "几点结束";
        if (AsksByForm(message) || HowItWas.IsMatch(message)) return message;
        var maybe = LnMayBe.IsMatch(message);
        if ((english ? OnlyLongEn : OnlyLongZh).Match(message) is { Success: true } only && RelativeDates.LongIn(only.Groups["l"].Value) is > 0 and var just)
            return LastSpan() is { } its && RelativeDates.SpanWords(its.Start, its.Start + just, english) is { } span ? (english ? "make it " : "改成") + span : message;
        if ((english ? EndsThenEn : EndsThenZh).Match(message) is { Success: true } until)
        {
            var said = until.Groups["x"].Value.Trim();
            if (ImageEvents.TimeOf(said) is not null || BareHourIn(said) is not null || MovesIt.IsMatch(said)) return message;   // 「小组会改到周二九点到十一点」
            // of a card that waits, or of a thing whose change waits: from the hour it would have there (12-27: "the group meeting ends at 6pm" took the old start, and was written)
            if (!ItSelf.IsMatch(said) && WaitingNamed(said) is { } waits)
                return IntentFrame.EndAfter(until.Groups["t"].Value.Trim(), $"{waits.From / 60:00}:{waits.From % 60:00}", english) is { } endsThen && RelativeDates.SpanWords(waits.From, MinutesOf(endsThen), english) is { } whole ? english ? $"move {waits.Name}{await OnDay().ConfigureAwait(false)} to {whole}" : $"把{await OnDay().ConfigureAwait(false)}{waits.Name}改到{whole}" : message;
            // two of that name are in the calendar, and the change of one of them waits: that one (12-27)
            async Task<string> OnDay() => (await Schedule.ListRangeAsync(FrameClock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), FrameClock().AddDays(200).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false)).Count(b => PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title.Trim().Equals(WaitingNamed(said)?.Name, StringComparison.OrdinalIgnoreCase)) > 1 && DateTime.TryParse(WaitingNamed(said)?.Date, CultureInfo.InvariantCulture, out var its7) ? english ? " on " + DayText(its7, true) : DayText(its7, false) + "的" : string.Empty;
            var one = ItSelf.IsMatch(said) ? null : await NamedWholeAsync(until, ct).ConfigureAwait(false) is [var its, ..] ? its : null;
            if (one is null && !ItSelf.IsMatch(said) && !(LastPut() is { } put && SaidWhole(put.Title, said))) return message;
            if (one is null && LastSpan() is not { }) return message;
            var from = one is null ? LastSpan()!.Value.Start : MinutesOf(one.Start!);
            return IntentFrame.EndAfter(until.Groups["t"].Value.Trim(), $"{from / 60:00}:{from % 60:00}", english) is { } clock && RelativeDates.SpanWords(from, MinutesOf(clock), english) is { } upTo
                ? one is null ? (english ? "make it " : "改成") + upTo : Perhaps(MovedTo(one, upTo, english)) : message;
        }

        var by = (english ? LongerEn : LongerZh).Match(message);
        // 「讲座往后推一个小时」, 「往前提半个小时」 say where it goes, not how long it is
        var m = by.Success ? by : ShiftSaid(message) is not null ? Match.Empty : (english ? TakesEn : TakesZh).Match(message);
        if (!m.Success || RelativeDates.LongIn(m.Groups["l"].Value) is not (> 0 and var minutes)) return message;
        var x = m.Groups["x"].Value.Trim();
        if (ItSelf.IsMatch(x))
            return LastSpan() is { } last && RelativeDates.SpanWords(last.Start, Until(last.Start, last.End), english) is { } itsSpan ? (english ? "make it " : "改成") + itsSpan : message;
        if (EndSaid(message) is not null) return message;   // read as it stands
        var there = await NamedWholeAsync(m, ct).ConfigureAwait(false);
        if (there.Count == 0) there = await OnItsDayAsync(x, ct).ConfigureAwait(false);
        // 「把攀岩改成九十分钟」 of a card that waits (12-27)
        if (there.Count == 0 && Gate.Pending().Where(p => p.Target == PlannerTools.TargetScheduleAdd && Field(p.Payload, "start") is { Length: 5 } && PlannerTools.SplitPlace(Field(p.Payload, "title")).Title.Trim() is { Length: > 1 } t && SaidWhole(x, t)).ToList() is [var waitingOne])
        {
            var (cardFrom, cardName) = (MinutesOf(Field(waitingOne.Payload, "start")), PlannerTools.SplitPlace(Field(waitingOne.Payload, "title")).Title.Trim());
            return RelativeDates.SpanWords(cardFrom, Until(cardFrom, Field(waitingOne.Payload, "end") is { Length: 5 } cardEnd ? MinutesOf(cardEnd) : cardFrom + 60), english) is { } cardSpan ? english ? $"move {cardName} to {cardSpan}" : $"把{cardName}改到{cardSpan}" : message;
        }

        // several of that name: the next one, as a change of its hour takes (the answer names the day, and 「撤销」 stands beside it)
        if (there.Count == 0 || there.Select(b => PlannerTools.Shown(b)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) return message;
        var entry = there[0];
        // 「看牙医坐车要四十分钟」, 「英语演讲我准备了两个小时」 (12-25): how long something beside it takes
        if (!by.Success && !OnlyTheThing(x + m.Groups["aux"].Value, PlannerTools.Shown(entry), minutes)) return message;
        var start = MinutesOf(entry.Start!);
        if (RelativeDates.SpanWords(start, Until(start, entry.End is { Length: 5 } end ? MinutesOf(end) : start + 60), english) is not { } to) return message;
        return Perhaps(MovedTo(entry, to, english));

        // 「小组会可能会开到五点」, "it might run until 5" (12-25): how it would be, and a button
        string Perhaps(string moved)
        {
            if (!maybe) return moved;
            _perhapsTo = moved;
            return message;
        }

        int Until(int from, int until) => !by.Success ? from + minutes : m.Groups["less"].Success ? until - minutes : until + minutes;
    }

    /// <summary>Beside the name nothing but a day, small words and the doing of the thing itself.</summary>
    private static bool OnlyTheThing(string words, string name, int minutes)
    {
        var rest = IntentFrame.WithoutDatesAndTimes(words);
        if (words.Any(SearchTerms.IsCjk)) foreach (var c in name) { if (rest.IndexOf(c, StringComparison.OrdinalIgnoreCase) is >= 0 and var at) rest = rest.Remove(at, 1); }
        else foreach (var w in Regex.Split(name, @"\W+").Where(w => w.Length > 0)) rest = new Regex($@"\b{Regex.Escape(w)}\b", Loose).Replace(rest, " ", 1);
        return Regex.Replace(rest, @"[\s\p{P}\p{S}]|我们?|咱们?|想|打算|[要得会能是有也都只才就这那次场节堂个的开上打学考玩看待聊吃练跑游唱睡做弄]|可以|可能|也许|或许|说不定|没准|应该|大概|估计|预计|其实|一直|持续|自习|排练|每组" + (minutes >= 30 ? "|讲|说" : string.Empty)
            + @"|\b(?:the|my|our|this|that|next|on|at|in|for|it|will|should|is|be|going|to|actually|probably|only|just|about|around|coming|one)\b", string.Empty, Loose).Length == 0;
    }

    /// <summary>「上次小组会开了三个小时」, "the group meeting always runs 3 hours" (design 63): how it was or always is, not how long the next one is to be.</summary>
    private static readonly Regex HowItWas = new(@"上次|上回|上一[次回]|上周|上个?(?:星期|礼拜|月)|昨[天晚]|前天|每次|每回|每周|总是|老是|经常|常常|通常|一般|平时|往往|以前|从来|(?:开|上|打|考|学|讲|等|持续|进行)了(?=\s*(?:大概|大约|差不多|整整|足足|快|将近)*\s*[\d一二两三四五六七八九十半])"
        + @"|\b(?:always|usually|normally|often|typically|generally|sometimes|(?:every|each)\s+(?:time|week)|last\s+(?:time|week|month|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|yesterday|took|lasted|ran|was|were|used\s+to|tends?\s+to)\b", Loose);

    private static readonly Regex LnMayBe = new(@"可能|也许|或许|说不定|没准|搞不好|不一定|\b(?:may|might|could|maybe|perhaps|possibly)\b", Loose),
        LnAsks = new(@"能不能|会不会|[吗么嘛]\s*[？?。]*\s*$|[？?]\s*$", Loose),
        EndAskedZh = new(@"^\s*(?:(?:那|请问|所以|对了)[，,\s]*)*" + ThingZh + @"(?<aux>(?:能不能|会不会|能|会|可以|要)?)(?:在)?\s*" + SomeHourZh + @"\s*(?:之?前|以前|左右)?\s*(?:能不能|会不会|能|会|可以)?\s*(?:开完|结束|完事?|散会|散场|散|下课)(?:得了|了)?(?:吗|么|嘛|呢)?\s*[？?]*\s*$", Loose),
        EndAskedEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:can|could|will|would|does|is)\s+" + ThingEn + @"(?<aux>)\s+(?:(?:be\s+)?(?:end|finish|over|done|finished|wrap\s+up)(?:ing)?)\s+(?:by|before|at|around)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b\.?)?\s*\?*\s*$", Loose);

    private static readonly Regex MovesIt = new(@"[改挪换调推移延]|提前|提早|[早晚]到|\b(?:move|push|shift|change|reschedule|postpone|delay|put|bring|remind)", Loose);

    /// <summary>The entries with an hour whose whole name the words have: 「小组会开到六点」 names 小组会, with the 会 that reads like 会开 as well.</summary>
    private async Task<List<ScheduleBlock>> NamedWholeAsync(Match m, CancellationToken ct)
    {
        foreach (var words in new[] { m.Groups["x"].Value, m.Groups["x"].Value + m.Groups["aux"].Value }.Select(w => w.Trim()).Where(w => w.Length > 1).Distinct())
            if ((await OnItsDayAsync(words, ct).ConfigureAwait(false)).Where(b => SaidWhole(words, PlannerTools.Shown(b))).ToList() is { Count: > 0 } whole) return whole;
        return [];
    }

    private async Task<List<ScheduleBlock>> OnItsDayAsync(string words, CancellationToken ct)
    {
        var days = ImageEvents.DatesIn(words, FrameClock().Date).Select(d => d.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        return (await EntriesNamedAsync(IntentFrame.WithoutDatesAndTimes(words).Trim(' ', '的'), ct).ConfigureAwait(false)).Where(b => b.Start is { Length: 5 } && (days.Count == 0 || days.Contains(b.Date))).ToList();
    }

    private static readonly Regex
        HourAnewZh = new(@"^\W*(?<lead>(?:不对|不是|错了|等等|哦|嗯|那|还是|要不|改|换|挪|调|把|将|它|这个|那个|时间|到|成|为|至|就|是|[，,\s])*)(?<t>" + BareHourZh + @"(?:\s*(?:到|至|-|–|~|～)\s*" + BareHourZh + @")?)(?:开始)?(?<tail>(?:吧|好了|行吗|可以吗|好吗|了|\s)*)\W*$", Loose),
        HourAnewEn = new(@"^\W*(?<lead>(?:(?:actually|sorry|no|ok(?:ay)?|oh|wait|please|can\s+you|could\s+you|make|change|move|set|push|put|switch|it|that|the\s+time|to|at|from|be)\b[\s,]*)*)(?<t>(?:1[0-2]|[1-9])(?::[0-5]\d)?(?:\s*(?:to|till|until|-|–)\s*(?:1[0-2]|[1-9]))?)(?:\s*o['’]?clock)?(?<tail>(?:\s+(?:instead|please|then))*)\W*$", Loose);

    /// <summary>
    /// "make it 9", 「改到九点」 of a card at three in the afternoon: T222 asks which nine it is, as for an entry. "make it 4 to 6": both hours, in the half of the day the card is in.
    /// Null for anything else; an hour that is clear goes the way it always did.
    /// </summary>
    private async Task<ChatReply?> HourOfCardAsync(string message, CancellationToken ct)
    {
        if (message.Length > 60 || CurrentFrame is not { IsTask: false, StagedIds.Count: > 0, Waiting: "none" } open || PendingStaged(open) is not [var alone] || alone.Proposal.Target == BuiltinTools.TargetTasksAdd) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        // 「把开会改到九点」, "move the group meeting to 9": its own name is as good as "it"
        var its = PlannerTools.TitleAndPlace(Field(alone.Proposal.Payload, "title"), Field(alone.Proposal.Payload, "place") is { Length: > 0 } at ? at : null).Title;
        var said = its.Length > 1 ? Regex.Replace(message, (english ? @"(?:\b(?:the|my|our)\s+)?" : string.Empty) + Regex.Escape(its), english ? "it" : "它", Loose) : message;
        if ((english ? HourAnewEn : HourAnewZh).Match(said) is not { Success: true } m || m.Groups["lead"].Value.Trim().Length + m.Groups["tail"].Value.Trim().Length == 0) return null;
        var (day, start, end) = (Field(alone.Proposal.Payload, "date"), Field(alone.Proposal.Payload, "start"), Field(alone.Proposal.Payload, "end"));
        if (start.Length != 5 || !DateTime.TryParse(day, CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)) return null;
        var change = new PendingRevision(message, null, null, null, null, false, m.Groups["t"].Value.Trim());
        if (HalfUnsure(change, start) is null && !(english && Regex.IsMatch(change.TimeWords!, @"to|till|until|-|–", Loose))) return null;
        var title = PlannerTools.TitleAndPlace(Field(alone.Proposal.Payload, "title"), Field(alone.Proposal.Payload, "place") is { Length: > 0 } room ? room : null).Title;
        return await ChangeTargetAsync(new ChangeTarget(alone.Id, title, on, start, end), change, title, message, ct).ConfigureAwait(false);
    }

    /// <summary>The change as a sentence of its own, with the day the entry stands on: another entry of that name stays.</summary>
    private static string MovedTo(ScheduleBlock entry, string span, bool english)
    {
        var (day, title) = (DateTime.Parse(entry.Date, CultureInfo.InvariantCulture), PlannerTools.TitleAndPlace(entry.Title ?? string.Empty, entry.Place).Title);
        return english ? $"move {title} on {day.ToString("d MMMM", CultureInfo.InvariantCulture)} to {span}" : $"把{day.Month}月{day.Day}日的{title}改到{span}";
    }

    /// <summary>
    /// 12-24: since a change said in the chat is written at once, "to 9" of something at three in the afternoon is asked about: nine in the morning and nine in the evening are about as near.
    /// Null when the half is said, when one of the two is an hour nobody means, or when one is much nearer (14:00 to 十点 is 10:00). A morning class moved to six or seven is asked as well:
    /// it is seldom at seven in the morning (design 63); to five it is the afternoon.
    /// </summary>
    private static (PendingRevision Early, PendingRevision Late)? HalfUnsure(PendingRevision change, string wasStart)
    {
        if (change.TimeWords is not { Length: > 0 } words || wasStart.Length != 5 || IntentFrame.SaysHalfOfDay(words) || LeadingZero.IsMatch(words) || MinutesOf(wasStart) is not (>= 8 * 60 and < 18 * 60 and var was)) return null;
        var english = !words.Any(SearchTerms.IsCjk);
        if (IntentFrame.WithPeriod(words, false, english) is not { } am || IntentFrame.WithPeriod(words, true, english) is not { } pm) return null;
        var (early, late) = (MinutesOf(am.Start), MinutesOf(pm.Start));
        if (early == late) return null;   // 「十二点半」 is half past twelve at noon, whichever half is tried
        // "walk biscuit … saturday at ten" of a walk in the afternoon: ten and eleven are the morning, as for something new (12-27)
        if (early is >= 10 * 60 and < 12 * 60 && Math.Abs(was - early) <= Math.Abs(late - was) && !Regex.IsMatch(change.Said, @"晚|夜|\b(?:night|evening|late)\b", Loose)) return null;
        // eight in the morning moved to half past seven (work, a walk up the hill): the hour beside it, and not the evening
        if (was < 12 * 60 && early >= 6 * 60 && Math.Abs(was - early) <= 60) return null;
        if (was < 12 * 60 ? early is < 6 * 60 or >= 8 * 60 : early < 8 * 60 || late > 22 * 60 || Math.Abs(Math.Abs(was - early) - Math.Abs(late - was)) > 3 * 60) return null;
        var bare = Regex.Replace(words, @"^\s*(?:to|at|from)\s+", string.Empty, Loose).Trim();
        return (change with { Start = am.Start, End = am.End, EndAssumed = am.EndAssumed, TimeWords = english ? bare + " am" : "上午" + bare }, change with { Start = pm.Start, End = pm.End, EndAssumed = pm.EndAssumed, TimeWords = english ? bare + " pm" : "晚上" + bare });
    }

    /// <summary>The answer typed to that question: "morning", 「晚上吧」, "pm"; null when the sentence is something else.</summary>
    private string? HalfPicked(string message) =>
        _changeAsk is { Halves: true, Options.Count: 2 } ask && ask.Turn == _turnNo - 1 && HalfOnly.Match(message) is { Success: true } m
            ? m.Groups["ap"].Value is "a" or "A" || m.Groups["ap"].Value.Length == 0 && Regex.IsMatch(message, @"凌晨|早|上午|morning", Loose) ? "c1:opt:0" : "c1:opt:1" : null;

    /// <summary>The start and the end, in minutes, of the one thing the last turns put down or changed.</summary>
    /// <summary>The one thing of that name under "To confirm", new or changed, and the start it has there.</summary>
    private (string Name, int From, string? Date)? WaitingNamed(string words) =>
        Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate }] && Field(p.Payload, "start") is { Length: 5 } && PlannerTools.SplitPlace(Field(p.Payload, "title")).Title.Trim() is { Length: > 1 } t && SaidWhole(words, t)).ToList() is [var one]
            ? (PlannerTools.SplitPlace(Field(one.Payload, "title")).Title.Trim(), MinutesOf(Field(one.Payload, "start")), Field(one.Payload, "date")) : null;

    private (int Start, int End)? LastSpan()
    {
        if (_lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 && (_lastMade is not { } made || made.Turn < moved.Turn) && Gate.Get(moved.Id)?.Changes is [var c, ..] && Field(c.Payload, "start") is { Length: 5 } from)
            return (MinutesOf(from), Field(c.Payload, "end") is { Length: 5 } to ? MinutesOf(to) : MinutesOf(from) + 60);
        return LastPut() is { Start: { } at } last ? (at.Hour * 60 + at.Minute, last.End is { } until ? until.Hour * 60 + until.Minute : at.Hour * 60 + at.Minute + 60) : null;
    }

    private static int MinutesOf(string clock) => int.Parse(clock[..2], CultureInfo.InvariantCulture) * 60 + int.Parse(clock[3..], CultureInfo.InvariantCulture);

    /// <summary>"2 hours of revision on Saturday": the sentence without the length, which is kept for the hour that is asked next.</summary>
    private static readonly Regex PutDownLead = new(@"^\s*(?:(?:please|pls|can\s+you|could\s+you|help\s+me(?:\s+to)?|and|also)\s+)*(?:add|put|schedule|book|note)\s+|^\s*(?:请|帮我|麻烦你?|给我|再)*(?:加|记|添加?|安排|排)(?:一?[个条场]|上|一下)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);   // "add revision on Wednesday for 2 hours"

    private string WithoutTheLength(string message)
    {
        if (CurrentFrame is { Waiting: not "none" } || message.Length > 160 || AsksByForm(message) || !SaysDay(message) || ChangesSomething(PutDownLead.Replace(message, string.Empty)) || DueOnDay(message) || DueAtHour(message) || RelativeDates.LengthAlone(message) is not { } alone
            || alone.Without.Length < 4) return message;
        _takes = alone.Minutes;
        return alone.Without;
    }
}
