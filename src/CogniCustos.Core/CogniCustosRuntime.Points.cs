using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 64, 5.1: questions that lean on the day, the week or the thing talked of ("is there anything else that week", 「那下午我就空了吧」, "ok and after that?", "will it remind me before that",
/// "where is that" after a deletion was asked for). Each is put into the full words the rules read, or answered by the program.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string PoLeadEn = @"^\W*(?:(?:and|so|ok(?:ay)?|then|but|oh|hm+|alright|right|cool|great|good|thanks|thx|got\s+it|wait|also|btw|fine|well|sure|yeah|yes)\b\W*)*";
    private const string PoLeadZh = @"^\W*(?:(?:那么?|所以|然后|好的?|嗯|哦|噢|对了|不过|行|诶|欸|还有|懂了|知道了|明白了)[，,\s]*)*";

    private static readonly Regex
        PoWeek = new(@"\b(?:that|the\s+same)\s+week\b|(?:那|同)(?:一|个)?(?:周|星期|礼拜)(?![一二三四五六日天末\d])(?:里|内)?", Loose),
        PoElse = new(@"\b(?:anything|something|what)\b.*\b(?:else|more|other|on|happening|planned|due)\b|\bwhat\s+(?:else\s+)?(?:do|have)\s+i\b|\bdo\s+i\s+have\b|别的|其他|其它|还有|有(?:什么|啥|没有)|安排", Loose),
        PoFree = new(@"\bfree\b|\bbusy\b|\b(?:nothing|anything|something)\s+(?:on|else|planned|then|left)\b|空了|有空|没空|没事|有事|没(?:有)?(?:别的)?安排|有(?:什么|啥|别的)?安排|没课|有课|忙吗|忙不忙", Loose),
        PoHalf = new(@"\b(?:in\s+)?(?:the\s+)?(?<en>morning|afternoon|evening|night)\b|(?<zh>早上|上午|中午|下午|傍晚|晚上)", Loose),
        PoOnThatDay = new(PoLeadZh + @"(?:有(?:什么|啥|没有)[^，,。？?\n]{0,6}那(?:一)?天[^，,。？?\n]{0,8}|那(?:一)?天[^，,。？?\n]{0,4}有(?:什么|啥|没有)[^，,。？?\n]{0,8})\W*$", Loose),
        PoCatch = new(@"(?:能|会|还)?(?:赶|来得及|有时间|抽(?:得出)?空)", Loose),
        PoOthers = new(@"\b(?:you|he|she|they|we|everyone|anybody|anyone)\b|[你您他她]|大家|我们|咱|[\p{Lu}][a-z]+\s+(?:is|was)\b", RegexOptions.CultureInvariant),
        // "sunday?", 「周日呢」 after a question about another day
        PoDayAlone = new(@"^\W*(?:(?:and|or|what\s+about|how\s+about|so)\s+)*(?:on\s+)?(?<d>[^,;?!\n]{3,24}?)\s*(?:then)?\s*\?+\s*$|^\W*(?:那么?|还有)?(?<d>[^，,。；？?\n]{2,8}?)(?:呢|啊|呀)?\s*[？?]+\s*$", Loose),
        // "when does it end", "what time is it on thursday then"
        PoItAsked = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|but|oh|hm+)\W+)*(?:what\s+time|when|where|how\s+long|until\s+when|which\s+day|what\s+day)(?:['’]?s|\s+(?:is|does|will|did|was))\s+(?<it>(?:it|that)(?:\s+(?:one|thing))?)\b(?!\s+(?:raining|dark|sunny|hot|cold|now|okay|ok|possible|best|better|easier|today))", Loose),
        // which of what is due comes first
        PoFirstEn = new(PoLeadEn + @"(?:what|which(?:\s+one)?)(?:['’]?s|\s+is|\s+are)?\s+(?:(?:the\s+)?(?:most\s+urgent|due\s+(?:first|next|soonest)|(?:next|nearest|closest)\s+(?:one\s+)?due)|(?:do|should)\s+i\s+(?:hand\s+in|submit)\s+first)(?:\s+(?:one|thing|task))?(?:\s+(?:now|then|again|right\s+now|for\s+me))*\s*\?*\s*$", Loose),
        PoFirstZh = new(PoLeadZh + @"(?:现在|目前|这会儿)?(?:(?:最急|最要紧|最紧急|最赶|最先(?:要|得)?交|最早(?:要|得)?交|先(?:要|得)?交)的?(?:是)?(?:哪一?个|哪一?件|哪一?项|什么|啥)|(?:哪一?个|哪一?件|哪一?项|什么|啥)(?:事|任务)?(?:是)?(?:最急|最要紧|最紧急|最赶|最先(?:要|得)?交|最早(?:要|得)?交|先(?:要|得)?交))(?:的)?(?:啊|呢|呀)?\W*$", Loose),
        PoNextEn = new(PoLeadEn + @"(?:what(?:['’]?s|\s+is|\s+comes)?\s+)?(?:(?:the\s+)?next\s+one|(?:the\s+one\s+)?after\s+(?:that|it|this)(?:\s+one)?|the\s+one\s+after)\s*\?*\s*$", Loose),
        PoNextZh = new(PoLeadZh + @"(?:(?:再)?(?:下一?个|下一?件|下一?项|后面一?个|后一?个)|之后|后面|再之后|再往后)(?:的)?(?:呢|是什么|是啥|是哪一?个|是哪天)\W*$", Loose),
        PoRemindsEn = new(@"\b(?:will|does|do|would|is|are)\s+(?:it|you|this|i|they|the\s+(?:app|program|assistant|computer))\s+(?:(?:going\s+to|be|get|still)\s+)*(?:remind(?:ed)?|notif(?:y|ied)|alert(?:ed)?|ping(?:ed)?)\b|\bdo\s+i\s+(?:still\s+)?get\s+(?:a\s+)?(?:reminder|notification|alert)\b", Loose),
        PoRemindsZh = new(@"(?:会|能|还会|会不会|能不能|有没有)(?:自动|按时|准时|再)?(?:提醒|通知|叫)(?:我|一下|我一下)?(?:一声)?(?:吗|么|嘛|不|吧|呢)?\W*$|提醒(?:我)?(?:吗|么|不)\W*$", Loose),
        // after "deleting is done on the Calendar page"
        PoWhereEn = new(PoLeadEn + @"(?:where(?:['’]?s|\s+is|\s+do\s+i\s+(?:do|find|see))?\s*(?:that|it|this)?(?:\s+page)?|how(?:\s+do\s+i(?:\s+(?:do|delete|remove)\s+(?:it|that|this))?)?|(?:on\s+)?which\s+(?:page|button)(?:\s+(?:was|is)\s+(?:that|it))?(?:\s+on)?(?:\s+again)?|(?:(?:can|could|will)(?:['’]?t|\s*not)?\s+you\s+)?(?:just\s+|please\s+)?(?:do|delete|remove|take)\s+(?:it|that|this)(?:\s+(?:off|out|down))?(?:\s+(?:for\s+me|then|from\s+(?:my|the)\s+calendar|please|pls|yourself))*)\s*[?!.]*\s*$", Loose),
        PoWhereZh = new(PoLeadZh + @"(?:(?:是)?(?:在|去|到)?哪一?个?页(?:面)?(?:上|里)?(?:来着|啊|呀|呢)?|(?:去|在|从)?哪(?:里|儿)?(?:去)?(?:删|弄|点|找|看|取消)?|怎么(?:删|弄|点|取消|操作)|哪一?页|(?:你|帮我|就|来|给我|直接|自己|不能|能不能|可以|把(?:它|这个|那个|这条|那条)|从日历(?:里|上)?)*(?:删|拿|去|取消|划|移)(?:掉|走|了|除)?(?:它)?(?:不行|不就行了)?)(?:一下)?(?:啊|呀|吧|嘛|吗|呢|不行吗|好吗)*\W*$", Loose);

    /// <summary>The Monday and the Sunday of the week a day is in.</summary>
    private static (DateTime From, DateTime To) PoWeekOf(DateTime day)
    {
        var monday = day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return (monday, monday.AddDays(6));
    }

    /// <summary>The sentence in full words, or as it was.</summary>
    private string LeansOnDay(string message, bool english)
    {
        if (message.Length > 80 || ChangeAsked.IsMatch(message) || CurrentFrame is { Waiting: not "none" }) return message;
        var today = FrameClock().Date;
        var asks = AsksByForm(message) || LeanAsks.IsMatch(message) || message.TrimEnd().EndsWith('?') || message.TrimEnd().EndsWith('？');
        if ((english ? PoFirstEn : PoFirstZh).IsMatch(message)) return english ? "what's my nearest deadline?" : "最近的截止是哪个";
        if (!asks) return message;
        // "sunday?" after "do i have class on saturday": the same of that day
        if (_talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && PoDayAlone.Match(message) is { Success: true } other && other.Groups["d"].Value.Trim() is var otherDay && ContentOf(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(otherDay, today))).Length == 0
            && ImageEvents.DatesIn(RelativeDates.SpelledOut(otherDay, today), today).Count == 1 && _talkSoFar[^1].Said is var earlier && SaysDay(earlier) && AsksByForm(earlier) && DayAsked.SaysOwn(earlier) && !PoOthers.IsMatch(earlier))
            return english ? $"what do I have on {otherDay}?" : $"{otherDay}有什么安排";
        var spoken = DaySpokenOf() ?? TalkDay() ?? PoSaidDay();
        // B15: "is there anything else that week", 「那周还有别的吗」
        if (spoken is { } inIt && PoWeek.Match(message) is { Success: true } week && ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Count == 0)
        {
            var (from, to) = PoWeekOf(inIt);
            var ahead = (int)Math.Round((from - PoWeekOf(today).From).TotalDays / 7);
            var words = english ? ahead == 0 ? "this week" : ahead == 1 ? "next week" : $"from {DayText(from, true)} to {DayText(to, true)}" : ahead == 0 ? "这周" : ahead == 1 ? "下周" : $"{DayText(from, false)}到{DayText(to, false)}";
            if (PoElse.IsMatch(message)) return english ? $"what do I have {words}?" : $"{words}有什么安排";
            return message.Remove(week.Index, week.Length).Insert(week.Index, words);
        }

        if (SaysDay(message)) return message;
        // 「有什么非得那天干的吗」
        if (!english && spoken is { } that && PoOnThatDay.IsMatch(message)) return $"{DayText(that, false)}有什么安排";
        var on = _turnNo > 1 && spoken is { } told ? told : today;
        if (HourSaid.IsMatch(message) || BareHourIn(message) is not null)
        {
            // 「那十一点能赶去图书馆还书吧」 after the dentist until half past ten: whether that hour is free
            // 「七点他赶不上，八点吧」 gives the card another hour, and asks nothing
            if (english || spoken is null || !PoCatch.IsMatch(message) || HourSaid.Matches(message).Count > 1 || BareHourIn(message) is not { } bare && HourSaid.Match(message) is not { Success: true, Value: var said }) return message;
            var hour = BareHourIn(message) is not null ? HourSaid.Match(message).Success ? HourSaid.Match(message).Value : message : HourSaid.Match(message).Value;
            var clock = IntentFrame.SaysHalfOfDay(message) ? ImageEvents.TimeOf(message)?.Start : IntentFrame.LikeBefore(hour, "10:00", false)?.Start;
            return clock is null ? message : $"{DayText(on, false)}{Plainly(TimeOnly.Parse(clock, CultureInfo.InvariantCulture), false)}有空吗";
        }

        // 「那下午我就空了吧」, 「晚上没事了吧」, "so the evening is free right"
        // "which is my free afternoon next week" is about a week and not about that day
        if (PoFree.IsMatch(message) && !PoOthers.IsMatch(message) && !Regex.IsMatch(message, @"\b(?:which|what\s+(?:day|time)|week(?:end)?s?|month|every|any\s+day|next|days)\b|哪|周|星期|礼拜|月|每|平时", Loose) && PoHalf.Match(message) is { Success: true } half && message.Length <= 40)
        {
            if (english) return on == today && half.Groups["en"].Value is "night" or "evening" && on == today ? "am I free tonight?" : $"am I free on {DayText(on, true)} in the {half.Groups["en"].Value}?";
            return $"{(on == today ? "今天" : DayText(on, false))}{half.Groups["zh"].Value}有空吗";
        }

        return message;
    }

    /// <summary>"what's the group meeting about?", then "when does it end": what "it" is was said by its name.</summary>
    private async Task<string> ItAskedAsync(string message, bool english, CancellationToken ct)
    {
        if (!english || message.Length > 60 || PoItAsked.Match(message) is not { Success: true } m || CurrentFrame is { Waiting: not "none" }) return message;
        // "where is that" behind "deleting is done on the Calendar page" asks for the page, and not for a room
        if (_talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn == 1 && (FrameMessages.LedToDelete(_talkSoFar[^1].Answer) || FrameMessages.LedToTasks(_talkSoFar[^1].Answer) is not null) && PoWhereEn.IsMatch(message)) return message;
        var it = await FocusAsync(3, ct).ConfigureAwait(false) ?? (_lastNamed is var (called, at) && _turnNo - at is >= 1 and <= 2 ? await StandsNowAsync(called, null, _turnNo, ct).ConfigureAwait(false) : null);
        if (it is null || LeanThe(it.Name) is not { Length: > 1 } name) return message;
        // a row of the course plan was told since: "it" is that one ("how much is quiz 2 worth?", "when is that?")
        if (_planTalk is { } plan && _turnNo - plan.Turn <= 2 && plan.Turn > Math.Max(Math.Max(_listedTurn, _lastNamed?.Turn ?? -99), Math.Max(_lastMade?.Turn ?? -99, _lastAtOnce?.Turn ?? -99))) return message;
        // "what time was that again?" of a thing in hand is answered with its whole line (InFocusAsync, LastMadeAsync)
        if (FxWhenItEn.IsMatch(message) && await FocusAsync(3, ct).ConfigureAwait(false) is not null) return message;
        return message.Remove(m.Groups["it"].Index, m.Groups["it"].Length).Insert(m.Groups["it"].Index, name);
    }

    /// <summary>The name with its article: "the Group meeting", "ABC221 final exam".</summary>
    private static string LeanThe(string name) => Regex.IsMatch(name, @"^(?:the|my|our)\s|^[A-Z]{2,4}\s?\d", RegexOptions.CultureInvariant) ? name : "the " + name;

    /// <summary>The one day the student named in the turn before, when nothing was told of it: 「元旦那天我只想在家躺着」.</summary>
    private DateTime? PoSaidDay()
    {
        if (_talkSoFar.Count == 0 || _turnNo - _talkSoFar[^1].Turn > 2) return null;
        var today = FrameClock().Date;
        return ImageEvents.DatesIn(RelativeDates.SpelledOut(_talkSoFar[^1].Said, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var one] && one >= today ? one : null;
    }

    /// <summary>What was told last in the order of the days: the day and the hour after which "the next one" is looked for.</summary>
    private async Task<ChatReply?> PoNextAsync(string message, bool english, CancellationToken ct)
    {
        if (!(english ? PoNextEn : PoNextZh).IsMatch(message) || _turnNo - _listedTurn > 1 || _dayListed is not { Count: > 0 } told || CurrentFrame is { Waiting: not "none" }) return null;
        var waits = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && DoneWaits(t)).Select(t => t.Title).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task || !waits.Contains(a.Title)).Select(a => (a.Line, a.Task, a.Day, At: FxClock(FxHours.Match(a.Line).Groups["a"]))).OrderBy(a => a.Day).ThenBy(a => a.At ?? TimeOnly.MinValue).ToList();
        var there = ahead.Where(a => told.Any(l => l == a.Line || l.Contains(a.Line, StringComparison.Ordinal) || a.Line.Contains(l, StringComparison.Ordinal))).ToList();
        if (there.Count == 0) return null;
        // only the tasks were told ("the nearest deadline"): the next task
        var tasks = there.All(t => t.Task) && _turnNo - _deadlineTold <= 2;
        var last = there[^1];
        var next = ahead.Where(a => (!tasks || a.Task) && !there.Contains(a) && (a.Day > last.Day || a.Day == last.Day && (a.At ?? TimeOnly.MinValue) >= (last.At ?? TimeOnly.MinValue))).ToList();
        if (next.Count == 0) return FrameReply(FrameMessages.T248(last.Line.TrimStart('-', ' ')));
        if (tasks) _deadlineTold = _turnNo;
        return Listed(message, FrameMessages.T88Line(next[0].Line), [next[0].Line]);
    }

    /// <summary>B13: whether there will be a reminder, told of the thing meant: how long before, and that it is one setting.</summary>
    private ChatReply? PoReminds(string message, FocusThing? it)
    {
        if (it is null || message.Length > 80 || !(message.Any(SearchTerms.IsCjk) ? PoRemindsZh : PoRemindsEn).IsMatch(message)) return null;
        var how = it.Task ? FrameMessages.T217() : it.Start is null ? FrameMessages.T13() : it.Card is not null ? FrameMessages.T12(LeadNow()) : FrameMessages.T12Written(LeadNow());
        return WithSettingsButton(Listed(message, FrameMessages.T88Line(it.Line) + "\n" + how, [it.Line]), ReminderSettingsAction);
    }

    /// <summary>The answers of the program to such questions, before a page of the guide or the materials is looked for.</summary>
    private async Task<ChatReply?> PointedAsync(string message, CancellationToken ct)
    {
        if (!ClassifyByModel || message.Length > 80 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        // "yes" to the offer that stood behind a few friendly words (design 64, 4.4)
        if (_talkOffer > 0 && _talkOffer == _turnNo - 1 && AgreesOnly.IsMatch(message) && !(CurrentFrame is { } waits && PendingStaged(waits).Count > 0)) return Program(message, FrameReply(FrameMessages.T312()), "small-talk");
        // B17: the deletion was led to the Calendar page, and this asks where, how, or that the assistant do it
        if (_talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn == 1 && (FrameMessages.LedToDelete(_talkSoFar[^1].Answer) || FrameMessages.LedToTasks(_talkSoFar[^1].Answer) is not null) && (english ? PoWhereEn : PoWhereZh).IsMatch(message) && !SaysWhen(message))
        {
            // 12-26: a task is deleted on the page of the tasks
            if (FrameMessages.LedToTasks(_talkSoFar[^1].Answer) is { Length: > 0 } its) return Program(message, FrameReply(FrameMessages.T307Task(its)), "frame-c13");
            var line = _dayListed is [var only] ? only : null;
            var one = line is null ? null : await OfLineAsync(line, _listedDay, _turnNo, ct).ConfigureAwait(false);
            var reply = FrameReply(FrameMessages.T307(one is null ? null : (one.Day, one.Name)), one is null ? null : [new ChatAction(FrameMessages.OpenDay(one.Day), CalendarDayAction + one.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]);
            if (one is not null) (_dayListed, _listedTurn) = ([line!], _turnNo);
            return Program(message, reply, "frame-c13");
        }

        if (await PoNextAsync(message, english, ct).ConfigureAwait(false) is { } next) return Program(message, next, "own-days");
        if (BeyondLate(message, english) is { } beyond)
        {
            Remember(message, beyond.Answer, withOwnNotes: false);
            RecordRequest(message, new Trace { Model = "program:plan" }, beyond.Answer, null);
            return beyond;
        }

        if ((english ? PoRemindsEn : PoRemindsZh).IsMatch(message) && Manual.AskedFor(message) is null)
        {
            var named = await SlNamedAsync(message, ct).ConfigureAwait(false) is { } name ? await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) : null;
            // 「那周一看牙会提醒我吗」: a part of the name, or one letter of it on its own day
            if (named is null && await TouchedAsync(message, ct).ConfigureAwait(false) is { } touched) named = await StandsNowAsync(RkName(touched.Title), touched.Day.Date, _turnNo, ct).ConfigureAwait(false);
            named ??= (english ? LeanPointEn : LeanPointZh).IsMatch(message) || OwnTitle(message, english).Length < 8 ? await FocusAsync(3, ct).ConfigureAwait(false) ?? (await LeanReadAsync(message, null, ct).ConfigureAwait(false))?.Thing : null;
            if (PoReminds(message, named) is { } reminded) return Program(message, reminded, "own-days");
        }

        return await BesideToldAsync(message, english, ct).ConfigureAwait(false);   // Remarks.cs
    }
}

public static partial class FrameMessages
{
    /// <summary>The answer before this one led the student to the Calendar page to delete something there.</summary>
    internal static bool LedToDelete(string answer) => answer.Contains("删除要在日历页做", StringComparison.Ordinal) || answer.Contains("Deleting is done on the Calendar page", StringComparison.Ordinal) || answer.Contains("Pemadaman dilakukan di halaman Kalendar", StringComparison.Ordinal);

    /// <summary>The task whose deletion was led to the Tasks page in the answer before; null when it was not.</summary>
    internal static string? LedToTasks(string answer) =>
        System.Text.RegularExpressions.Regex.Match(answer, "^任务里有「(?<t>[^」\n]+)」。要删|^\"(?<t>[^\"\n]+)\" is in your tasks\\. Delete it there", System.Text.RegularExpressions.RegexOptions.CultureInvariant) is { Success: true } m ? m.Groups["t"].Value : null;

    /// <summary>The way to delete a task, told in full.</summary>
    public static string T307Task(string title) => PromptLanguage.A(
        $"点左边的「{InterfaceNames.TasksPage}」，找到「{title}」，点它后面的「{InterfaceNames.DeleteTask}」。",
        $"On the left, click \"{InterfaceNames.TasksPage}\", find \"{title}\", and click \"{InterfaceNames.DeleteTask}\" beside it.",
        $"Di sebelah kiri, klik \"{InterfaceNames.TasksPage}\", cari \"{title}\", dan klik \"{InterfaceNames.DeleteTask}\" di sebelahnya.");

    /// <summary>Design 64, B17: the way to delete an entry, told in full.</summary>
    public static string T307((DateTime Day, string Name)? one) => PromptLanguage.A(
        $"我删不了，要你自己点：打开「{InterfaceNames.Calendar}」页，点{(one is { } z ? $" {Day(z.Day)} 那一天，找到「{Shown(z.Name)}」" : "它在的那一天，找到它")}，点「{InterfaceNames.DeleteEntry}」，再点「{InterfaceNames.DeleteEntryConfirm}」。",
        $"I cannot delete it; you do that yourself: open the \"{InterfaceNames.Calendar}\" page, click {(one is { } e ? $"{Day(e.Day)}, find \"{Shown(e.Name)}\"" : "its day, find it")}, click \"{InterfaceNames.DeleteEntry}\", then \"{InterfaceNames.DeleteEntryConfirm}\".",
        $"Saya tidak boleh memadamnya; anda perlu melakukannya sendiri: buka halaman \"{InterfaceNames.Calendar}\", klik {(one is { } m ? $"{Day(m.Day)}, cari \"{Shown(m.Name)}\"" : "hari entri itu, cari entri itu")}, klik \"{InterfaceNames.DeleteEntry}\", kemudian \"{InterfaceNames.DeleteEntryConfirm}\".");
}
