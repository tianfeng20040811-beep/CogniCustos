using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, from forty conversations written by somebody who knows none of the rules here: sentences that are only understood by what was said before. 「第二个挪到周三」, "change the later one to 10am",
/// 「再晚一点，晚上八点吧」, "she can only do 1pm", 「下周二再约一场，和上次一样的时间」, "the evening before, block 8 to 9 to fill it in", 「结束后再过一个小时我要去银行」. What is meant is the last list, or the one
/// thing told of, put down or changed last. The sentence is given back with its name, its day or its hour in it, and the other rules read it as if it had been said in full.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The one thing the conversation is about, as it stands now.</summary>
    /// <param name="Card">Its card, while that waits under To confirm.</param>
    private sealed record FocusThing(string Name, DateTime Day, TimeOnly? Start, TimeOnly? End, bool Task, string? Card, int Turn, string Line);

    /// <summary>The last list with more than one line, with its day when it was about one: 「第二个」 and "the first one" may come some turns later.</summary>
    private (IReadOnlyList<string> Lines, DateTime? Day, int Turn)? _manyListed;

    /// <summary>An entry of the past that was asked about, for "same time as last time".</summary>
    private FocusThing? _lastTime;

    private static readonly Regex FxHours = new(@"(?<!\d)(?<a>\d{1,2}:\d{2})(?:\s*[–-]\s*(?<b>\d{1,2}:\d{2}))?", RegexOptions.CultureInvariant);

    private static TimeOnly? FxClock(Group g) => g.Success && TimeOnly.TryParse(g.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    /// <summary>How a thing with this name stands now; null when it is not there, or when there are several and none on that day.</summary>
    private async Task<FocusThing?> StandsNowAsync(string name, DateTime? day, int turn, CancellationToken ct)
    {
        static string Core(string t) => PlannerTools.SplitPlace(t).Title.Trim();
        var rows = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => string.Equals(Core(a.Title), Core(name), StringComparison.OrdinalIgnoreCase)).ToList();
        var at = day is { } d ? rows.FindIndex(r => r.Day.Date == d.Date) : -1;
        if (at < 0) at = rows.Count == 1 ? 0 : -1;
        if (at < 0) return null;
        var row = rows[at];
        var hours = FxHours.Match(row.Line);
        var card = Gate.Pending().LastOrDefault(p => p.Changes is [var c] && c.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd && Core(Field(p.Payload, "title")) == Core(row.Title)
            && (row.Task || Field(p.Payload, "date") == row.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))?.Id;
        // a change of it waits: "it" stands where the change would have it, and what is said now goes on from there (12-27: 「它开到下午六点」 was written on the old day)
        if (!row.Task && card is null && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate }] && string.Equals(Core(Field(p.Payload, "title") ?? string.Empty), Core(row.Title), StringComparison.OrdinalIgnoreCase)) is { } moved
            && rows.Count == 1 && DateTime.TryParseExact(Field(moved.Payload, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var movedTo) && FxHours.Match($"{Field(moved.Payload, "start")}–{Field(moved.Payload, "end")}") is { Success: true } at9)
            return new FocusThing(Core(row.Title), movedTo.Date, FxClock(at9.Groups["a"]), FxClock(at9.Groups["b"]), false, null, turn, row.Line);
        return new FocusThing(Core(row.Title), row.Day.Date, FxClock(hours.Groups["a"]), FxClock(hours.Groups["b"]), row.Task, card, turn, row.Line);
    }

    /// <summary>The thing a line of a list tells of.</summary>
    private async Task<FocusThing?> OfLineAsync(string line, DateTime? day, int turn, CancellationToken ct)
    {
        var on = day ?? (ImageEvents.DatesIn(line, FrameClock().Date) is [var d, ..] ? d.Date.Date : (DateTime?)null);
        var names = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct().Where(n => line.Contains(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length).ToList();
        return names.Count == 0 ? null : await StandsNowAsync(names[0], on, turn, ct).ConfigureAwait(false);
    }

    /// <summary>What "it" means now: the later of the one thing told of and the one thing put down or changed.</summary>
    /// <param name="turns">How many turns back it may be.</param>
    /// <param name="ct">Stops the work.</param>
    /// <param name="kept">Also when something else was asked in between: "when is the dentist?", "what should I bring?", "move it to the 29th" (12-25).</param>
    private async Task<FocusThing?> FocusAsync(int turns, CancellationToken ct, bool kept = false)
    {
        var (told, toldAt) = _dayListed is [var line] ? (line, _listedTurn) : (null, -99);
        var toldDay = _listedDay;
        if (kept && _dayListed is null && _toldOne is { } before && !(_planTalk is { } plan && plan.Turn > before.Turn)) (told, toldAt, toldDay) = (before.Line, before.Turn, before.Day);
        // "what's the first thing on Monday": of the lines told, the first one with an hour is meant from now on (12-25)
        if (told is null && _edgeAsked is var (asked, end) && asked == _listedTurn && _dayListed?.Where(l => FxHours.IsMatch(l)).ToList() is { Count: > 1 } timed) (told, toldAt) = (end ? timed[^1] : timed[0], _listedTurn);
        var (made, madeAt) = _lastMade is var (items, turn) && items is [var one] ? (one, turn) : (null, -99);
        if (told is null && OfSeveral()) return null;
        // a last day that was changed at once: 「那它现在哪天截止」
        if (_lastAtOnce is { } done && done.Turn > toldAt && done.Turn > madeAt) return _turnNo - done.Turn <= turns ? await StandsNowAsync(done.Title, null, done.Turn, ct).ConfigureAwait(false) : null;
        if (_lastTime is { } past && past.Turn >= toldAt && past.Turn >= madeAt) return _turnNo - past.Turn <= turns ? past : null;
        if (Math.Max(toldAt, madeAt) is var last && _turnNo - last > turns) return null;
        return toldAt > madeAt ? await OfLineAsync(told!, toldDay, toldAt, ct).ConfigureAwait(false) : await StandsNowAsync(made!.Title, made.Day.ToDateTime(TimeOnly.MinValue), madeAt, ct).ConfigureAwait(false);
    }

    /// <summary>The turn that asked for the first thing of a day, or for the last one.</summary>
    private (int Turn, bool Last)? _edgeAsked;

    private static readonly Regex
        FxEdge = new(@"(?:第|头)一[件个条场节项门]|最早|\b(?:first|earliest)\b|(?<last>最后一?[件个条场节项门]|最晚|\b(?:last|latest)\b)", Loose),
        FxElse = new(@"还有|别的|其他|其它|另外|除了|\b(?:else|other|others|besides|apart\s+from|anything\s+more)\b", Loose);

    /// <summary>
    /// 12-25 (the walk): "what do I have on Monday?" named lunch and yoga, and "can you push it back by an hour?" moved the book that had been put down before that. The last list has several lines, it is
    /// newer than what was put down or changed last, and that is none of them: "it" may be any of the lines. 「那天还有什么」 is still about the thing put down before.
    /// </summary>
    private bool OfSeveral()
    {
        if (_dayListed is not { Count: > 1 } many || _turnNo - _listedTurn > 3) return false;
        var before = _lastAtOnce is { } done && (_lastMade is not var (_, put) || done.Turn > put) ? (done.Title, done.Turn) : _lastMade is var (items, turn) && items is [var one] ? (one.Title, turn) : (string.Empty, -99);
        if (before.Item2 >= _listedTurn || _askedElse == _listedTurn) return false;
        return before.Item1.Length == 0 || !many.Any(l => l.Contains(PlannerTools.SplitPlace(before.Item1).Title.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private int _askedElse = -1;

    /// <summary>"can you push it back by an hour?", 「改到周日吧」 after a list of several: which of them is asked, and the change waits for the answer.</summary>
    private async Task<ChatReply?> WhichOfListAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 80 || !OfSeveral() || _dayListed is not { } lines || AsksForOldTime(message)) return null;
        if (english && MayItGo.Match(message) is { Success: true } may) message = $"move it {may.Groups["rest"].Value}";
        if (english && AskedNicely.Match(message) is { Success: true } nice) message = nice.Groups["do"].Value;
        if ((english ? ThatEn : ThatZh).Match(message) is not { Success: true } m || m.Groups["n"].Success || m.Groups["off"].Success || SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)).Count > 0) return null;
        var among = new List<ChangeTarget>();
        foreach (var line in lines.Take(MostPicks))
            if (await OfLineAsync(line, _listedDay, _turnNo, ct).ConfigureAwait(false) is { } it && await TargetOfAsync(it, ct).ConfigureAwait(false) is { } target && !among.Contains(target)) among.Add(target);
        if (among.Count < 2) return null;
        // 「推到十一点」 after "the first are: the book that is due, the dentist at 10": what has an hour of its own is meant
        if (!SaysDay(message) && (HourSaid.IsMatch(message) || BareHourIn(message) is not null) && among.Where(a => a.Task is null && !a.Due && a.Start.Length == 5).ToList() is { Count: > 0 } timed) among = timed;
        return await ChangeMissingAsync(message, CurrentFrame, ct, among: among).ConfigureAwait(false);
    }

    /// <summary>The entry, the card or the task that a thing told of is.</summary>
    private async Task<ChangeTarget?> TargetOfAsync(FocusThing it, CancellationToken ct)
    {
        static string Core(string t) => PlannerTools.SplitPlace(t).Title.Trim();
        var (iso, start) = (it.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), it.Start?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty);
        if (it.Card is { } id && Gate.Get(id) is { Status: ProposalStatus.Pending } card) return new ChangeTarget(id, Field(card.Payload, "title"), it.Day, start, it.End?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, Due: it.Task);
        if (it.Task) return (await Tasks.ListAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => !t.Done && t.Title == it.Name) is { } task ? new ChangeTarget(null, task.Title, it.Day, start, string.Empty, Task: task) : null;
        return (await Schedule.ListRangeAsync(iso, iso, ct).ConfigureAwait(false)).FirstOrDefault(b => Core(PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title).Equals(it.Name, StringComparison.OrdinalIgnoreCase) && (b.Start ?? string.Empty) == start) is { } block
            ? new ChangeTarget(null, PlannerTools.Told(block), it.Day, block.Start ?? string.Empty, block.End ?? string.Empty, Block: block) : null;
    }

    /// <summary>
    /// What may be said while a question of the program stands open and is no answer to it (12-25, a long conversation): which day a date is, and when there is time on another day than the thing's.
    /// The question stays. 「我周五下午两点以后有空」 had moved the meeting of Monday that was asked about, or became an entry.
    /// </summary>
    private async Task<ChatReply?> BesideQuestionAsync(string message, OpenFrame open, bool english, CancellationToken ct)
    {
        if (DateAsked(message, english) is { } date) return date;
        var today = FrameClock().Date;
        // 「那天还有什么」 while the hour is asked: what stands on that day
        if (open.Date is { } day && message.Length <= 40 && AsksByForm(message) && FxThatDayAsked.IsMatch(message) && !ChangesSomething(message)) return await DayReplyAsync(message, new DayAsked([day.Date], null, false, string.Empty), ct).ConfigureAwait(false);
        if (open.Date is not { } its || !(english ? FxFreeEn : FxFreeZh).IsMatch(message) || ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).Distinct().ToList() is not [var other] || other == its.Date) return null;
        return (await OnlyFreeAsync(message, english, ct).ConfigureAwait(false)).Reply;
    }

    private static readonly Regex FxThatDayAsked = new(@"^(?:(?:那|所以|不过|对了)[，,\s]*)?(?:我)?[那当这](?:一)?天(?:我)?(?:还|都|本来|已经)?(?:有|是)?(?:别的|其他)?(?:什么|啥|哪些|没有|几[件个])?(?:别的|其他)?(?:事情?|安排|日程|活动|课)?[呢啊吗么]?\s*[?？]?$|^(?:(?:so|and|but)\s+)?(?:what|anything)(?:['’]s)?(?:\s+(?:else|is|do|have|i|there|on|happening|already|for|me))*\s+(?:that|the\s+same)\s+day\s*\??$", Loose);

    private static readonly Regex FxAsLast = new(@"上一?次|上回|老时间|\blast\s+(?:time|one)\b", Loose);

    private static readonly Regex FxAgainNamedEn = new(@"\b(?:(?:book|add|put|schedule|do|have|plan)\s+)?(?:another|one\s+more)\b|\bagain\b", Loose);

    /// <summary>
    /// 「羽毛球下周一再约一场，和上次一样的时间」, "book badminton again for next Monday, same time as last time": the thing the sentence names and not the one spoken of last, at the hours of the last
    /// one before the new day (12-25: the hour was asked for, or it was the supper's).
    /// </summary>
    private async Task<string?> AgainNamedAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || AsksByForm(message) || FxSameHour.Match(message) is not { Success: true } same || !(english ? FxAgainNamedEn : FxAgainZh).IsMatch(message) && !FxAsLast.IsMatch(same.Value) || ChangeAsked.IsMatch(message)) return null;
        var today = FrameClock().Date;
        var plain = RelativeDates.SpelledOut((english ? FxAgainNamedEn : FxAgainZh).Replace(message.Remove(same.Index, same.Length), " "), today);
        // 「羽毛球下下周同一时间再来一次」: the week alone, so on the day of the week it was on
        var weeks = FxInTwoWeeks.Match(plain) is { Success: true } two ? (Match: two, Add: 14) : FxNextWeek.Match(plain) is { Success: true } next ? (Match: next, Add: 7) : default;
        var onlyWeek = weeks.Match is not null && ImageEvents.DatesIn(plain, today).Count == 0;
        if (onlyWeek) plain = plain.Remove(weeks.Match!.Index, weeks.Match.Length);
        var on = today;
        if (HourSaid.IsMatch((english ? " at " : string.Empty) + plain) || !onlyWeek && (ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().ToList() is not [var said] || (on = said) < today)) return null;
        var x = Regex.Replace(IntentFrame.WithoutDatesAndTimes(plain), @"[\p{P}]|我们?|咱们?|帮我|请|也|再|吧|一下|约|安排|[来加][一两]?[次场节个回]?|\b(?:and|also|please|pls|on|at|for|me|the|a|an|then|too|my|our|session|round|time|one|it|that|book|put|add|schedule|do|have|plan|more)\b", " ", Loose).Trim();
        if (x.Count(char.IsLetterOrDigit) < 2) return null;
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var rows = (await Schedule.ListRangeAsync(Iso(today.AddDays(-366)), Iso(today.AddDays(120)), ct).ConfigureAwait(false)).Select(b => (Title: PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title, b.Date, b.Start, b.End))
            .Concat(Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd }]).Select(p => (Title: PlannerTools.SplitPlace(Field(p.Payload, "title")).Title, Date: Field(p.Payload, "date"), Start: (string?)Field(p.Payload, "start"), End: (string?)Field(p.Payload, "end"))))
            .Where(r => !string.IsNullOrEmpty(r.Start) && NamedIn(x, r.Title, strict: false) > 0).OrderBy(r => r.Date, StringComparer.Ordinal).ThenBy(r => r.Start, StringComparer.Ordinal).ToList();
        // 「游泳下周三再约一场，和上次一样的时间」 with no swimming ever put down: the hour is asked for, and not taken from another thing (7B)
        if (rows.Count == 0) return onlyWeek || !FxAsLast.IsMatch(same.Value) ? null : message.Remove(same.Index, same.Length).Trim(' ', '，', ',', '。', '.', ';', '；');
        if (onlyWeek) on = today.AddDays(weeks.Add - ((int)today.DayOfWeek + 6) % 7 + ((int)DateTime.Parse(rows[^1].Date, CultureInfo.InvariantCulture).DayOfWeek + 6) % 7);
        while (onlyWeek && rows.Any(r => r.Date == Iso(on))) on = on.AddDays(7);   // the one of next week stands there already: "again next week" is a week after it (12-25)
        var last = rows.LastOrDefault(r => string.CompareOrdinal(r.Date, Iso(on)) < 0) is { Title: not null } earlier ? earlier : rows[0];
        if (!TimeOnly.TryParse(last.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)) return null;
        var hours = Plainly(from, english) + (TimeOnly.TryParse(last.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) && to > from ? (english ? " to " : "到") + Plainly(to, english) : string.Empty);
        _frame = null;
        return english ? $"{last.Title.Trim()} on {DayText(on, true)} at {hours}" : DayText(on, false) + hours + last.Title.Trim();
    }

    /// <summary>The sentence with what it only points at put in, or an answer when that is all it asks.</summary>
    private async Task<(ChatReply? Reply, string Message)> InFocusAsync(string message, CancellationToken ct)
    {
        if (message.Length > 160 || message.Contains('\n') || WorkNow.WantsText(message) || WorkNow.BringsText(message) || PartOfText.IsMatch(message)) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        if (english && FxFirstOfDay.Match(message) is { Success: true } ofDay) message = $"what do I have {(FxThatDay.IsMatch(ofDay.Groups["w"].Value.Trim(' ', '?', '.')) && DaySpokenOf() is { } its0 ? "on " + DayText(its0, true) : ofDay.Groups["w"].Value.Trim(' ', '?', '.'))}?";   // "what's the first thing on Tuesday"
        if (CurrentFrame is { Waiting: not "none" } open)
        {
            if (await BesideQuestionAsync(message, open, english, ct).ConfigureAwait(false) is { } beside) return (beside, message);
            if (await SinceThenAsync(message, open, english, ct).ConfigureAwait(false) is not { } since) return (null, message);
            (_frame, _changeAsk) = (null, null);
            return (null, since);
        }

        if (FxEdge.Match(_typed ?? message) is { Success: true } edge && (AsksByForm(message) || Regex.IsMatch(message, "什么|啥|几点|哪", Loose))) _edgeAsked = (_turnNo, edge.Groups["last"].Success);
        if (FxElse.IsMatch(message)) _askedElse = _turnNo;
        if (!english && FxOnceMeant.IsMatch(message) && Regex.IsMatch(message, "[吗么啥呢?？]|什么|几", Loose)) message = FxOnceMeant.Replace(message, string.Empty);   // 「那天上午我本来有啥」
        if (!english && FxFullDay.IsMatch(message)) message = (message.Contains('我') ? string.Empty : "我") + FxFullDay.Replace(message, "哪天最忙");   // 「哪天有两件事」
        if (!english && FxNoThing.IsMatch(message)) message = FxNothing.Replace(message, "有空");   // 「我哪天晚上没事」
        message = NthCard(FxYesBut.Replace(message, string.Empty), english);
        message = NthMade(message, english);
        if (await OnlyCanAsync(message, english, ct).ConfigureAwait(false) is { } canOnly) return (null, canOnly);
        if (english && FxElseThatDay.Match(message) is { Success: true } besides && await EntriesNamedAsync(besides.Groups["t"].Value.Trim(' ', '?', '.'), ct).ConfigureAwait(false) is [var thatOne, ..]
            && await DayReplyAsync(message, new DayAsked([DateTime.Parse(thatOne.Date, CultureInfo.InvariantCulture)], null, false, string.Empty), ct).ConfigureAwait(false) is { } itsDay) return (itsDay, message);
        if (!english && FxTwiceAsked.Match(message) is { Success: true, Index: > 3 } again && Regex.IsMatch(message[..again.Index], "[几多]少?[次场节]|几回")) message = message[..again.Index];   // 「下周有几次瑜伽，都是哪天」
        if (FxWhichFirst.IsMatch(message) && await ThingAskedAsync(message, ct).ConfigureAwait(false) is { } inOrder) return (inOrder, message);
        if (DateAsked(message, english) is { } date) return (date, message);
        if (await LastTimeAskedAsync(message, english, ct).ConfigureAwait(false) is { } lastTime) return (lastTime, message);
        if (await IfThenNotAsync(message, ct).ConfigureAwait(false) is { } perhaps) return (perhaps, message);
        if (await OfTheListAsync(message, english, ct).ConfigureAwait(false) is var (told, named) && (told is not null || named != message)) return (told, named);
        (var free, message) = await OnlyFreeAsync(message, english, ct).ConfigureAwait(false);
        if (free is not null) return (free, message);
        if (await AgainNamedAsync(message, english, ct).ConfigureAwait(false) is { } onceMore) return (null, onceMore);
        message = DayInFront(message, english);
        (var one, message) = await ThatNamedAsync(message, ct).ConfigureAwait(false);
        if (one is null && (english ? FmOtherTimeEn : FmOtherTimeZh).IsMatch(message) && AsksByForm(message) && SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)).ToList() is [var cannot] && await StandsNowAsync(cannot, null, _turnNo, ct).ConfigureAwait(false) is { Card: null, Task: false } its0f) _otherTime = (its0f, _turnNo);
        one ??= await FocusAsync(3, ct).ConfigureAwait(false) ?? (OrdersIt(message) ? await FocusAsync(4, ct, kept: true).ConfigureAwait(false)
            ?? (_lastNamed is var (called, at) && _turnNo - at is >= 1 and <= 2 ? await StandsNowAsync(called, null, _turnNo, ct).ConfigureAwait(false) : null) : null);
        var leant = false;
        if (one is not { } it)
        {
            if (await WhichOfListAsync(message, english, ct).ConfigureAwait(false) is { } whichOne) return (whichOne, message);
            // design 64, F1: the program knows of nothing the talk is about; the model says which thing is meant
            if (await LeanThingAsync(message, ct).ConfigureAwait(false) is not var (read, _)) return (null, message);
            (it, leant) = (read, true);
        }
        else _leanFocus = (it.Name, _turnNo);

        if (it.Task) (_taskSpoken, _tasksSpoken) = (it, _turnNo);
        if ((english ? FmOtherTimeEn : FmOtherTimeZh).IsMatch(message) && it.Card is null) _otherTime = (it, _turnNo);
        if (ItsPlace(message, it, english) is { } placed)
        {
            // "where is the haircut", "the place is the campus salon" with two cards waiting (window, 12-25): the place went to the other card, the last one put down
            if (it.Card is null || Gate.Get(it.Card)?.Status != ProposalStatus.Pending) return (null, placed);
            if (CurrentFrame is { } holds) holds.LastUsed = FrameClock();
            return (ReviseCard(it.Card, new PendingRevision(message, null, null, null, null, false, null, Place: placed)), message);
        }

        // 「演讲稿是周五交吗」, then 「能晚两天交吗」
        if (it.Task && MoveSpoken.Read(message).Kind == MoveSpoken.Kind.Late && NamedIn(message, it.Name, strict: false) == 0) return (null, !english ? it.Name + message : FxHandIn.IsMatch(message) ? FxHandIn.Replace(message, m => m.Value + " " + it.Name, 1) : $"can I hand in {it.Name} later?");
        // "is the group meeting still on?", then "if it moves to 7pm, will I still make badminton?"
        if ((english ? FxIfItEn : FxIfItZh).Match(message) is { Success: true } ifIt)
            return (null, english ? message.Remove(ifIt.Groups["it"].Index, ifIt.Groups["it"].Length).Insert(ifIt.Groups["it"].Index, "the " + it.Name) : $"如果{it.Name}{message[(ifIt.Index + ifIt.Length)..]}");
        // 「在哪办还没说」 right after a card: a model asked for "a key word to look it up"
        if (!it.Task && (english ? FxNoPlaceEn : FxNoPlaceZh).IsMatch(message)) return (FrameReply(FrameMessages.T250()), message);
        if (FxSelfDone.IsMatch(message)) return (FrameReply(FrameMessages.T245()), message);
        // "so what time is it now, the visa thing"
        if (english && FxThingBehind.Match(message) is { Success: true } tail && NamedIn(tail.Groups["x"].Value, it.Name, strict: false) > 0) return (Listed(message, FrameMessages.T88Line(it.Line), [it.Line]), message);
        if ((english ? FxWhenItEn : FxWhenItZh).IsMatch(message) && !FxClockAsked.IsMatch(message)) return (Listed(message, FrameMessages.T88Line(it.Line), [it.Line]), message);
        Log?.Invoke($"spoken of: {it.Name}, {it.Day:yyyy-MM-dd} {it.Start}-{it.End}{(it.Card is null ? string.Empty : ", waiting")}");
        // two of one name: its day goes with it, as the list has it
        var its = await WithItsDayAsync(it, english, ct).ConfigureAwait(false);
        if (DropsIt(message, its, english) is { } drops) return (null, drops);
        if (OtherThingInstead(message, it, english) is { } instead) return (null, instead);
        if (!AsksByForm(message) && NamedIn(message, it.Name, strict: false) == 0 && MoreDays(message, it, english) is { } longer && !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => !n.Equals(it.Name, StringComparison.OrdinalIgnoreCase) && SaidIn(message, n))) return (null, longer);   // "we got 2 more days, change it"
        if (AlsoThen(message, it, english) is { } also) return (null, also);
        if (SpanOfIt(message, its, english) is { } both && it.Card is null) return (null, both);   // "make it 3pm to 6pm"
        if (TaskOfIt(message, it, english) is { } due) return (null, due);   // "push it to 2 January"
        if (OrderOfIt(message, its, english) is { } order) return (order.Reply, order.Message ?? message);
        if (leant && (AsksByForm(message) || LeanAsks.IsMatch(message)) && NamedIn(message, it.Name, strict: false) == 0) return (null, WithNamed(message, it.Name, english));   // "will it remind me before that"
        if (AsksByForm(message) || ChangeAsked.IsMatch(FxStays.Replace(message, " ")) || ShiftSaid(message) is not null || AsksToDelete(message)) return (null, message);
        return (null, NamedAsIt(await BesideItAsync(BehindIt(AgainLikeIt(message, it, english), it, english), it, english, ct).ConfigureAwait(false), it, english));
    }

    private static readonly Regex
        FxHandIn = new(@"\b(?:hand|turn|submit|send|give)(?:\s+(?:it|that|this))?(?:\s+in)?(?:\s+(?:it|that|this)\b)?", Loose),
        FxIfItEn = new(@"^\s*(?:(?:so|and|but|ok(?:ay)?|what)[,\s]+)*if\s+(?<it>it|that|they)\s+(?=(?:moves?|is\s+moved|gets?\s+(?:moved|pushed)|was|were|goes|changes?|shifts?|starts?)\b)", Loose),
        FxIfItZh = new(@"^\s*(?:(?:那|所以|但是?|不过)[，,\s]*)?(?:(?:如果|要是|假如|万一)\s*(?:它|那个|这个)?(?=(?:再)?(?:改|挪|移|推|提前|延|换)[^，,。]{1,16}(?:的话|[，,]))|(?:它|那个|这个)?(?=(?:再)?(?:改|挪|移|推|提前|延|换)[^，,。]{1,16}的话))", RegexOptions.CultureInvariant),
        FxPlaceIsZh = new(@"^(?:(?:那|哦|嗯|对了|应该是?|好像)[，,\s]*)*(?:地点|地方|教室|场地)\s*(?:就|先)?(?:(?:写|记|填|设|选|定|改|换)(?:在|成|为|到|上|一下)?|定?在|是|定了在?|用|[：:])\s*(?!备注|笔记)(?<p>[^，,。；;！!？?\n哪]{1,14}?)(?:那里|那边|见|打|开|(?<![线网楼街路])上)?(?:吧|啊|哦|呢|了)?[。.！!\s]*$", RegexOptions.CultureInvariant),
        FxJustInZh = new(@"^(?:(?:哦|嗯|对了|应该是?|好像|就)[，,\s]*)*在(?<p>[^，,。；;！!？?\n哪什想看写做学说\d]{1,12}?)(?:那里|那边|见|打|开|(?<![线网楼街路])上)?(?:吧|啊|哦|呢|了)?[。.！!\s]*$", RegexOptions.CultureInvariant),
        FxPlaceIsEn = new(@"^\s*(?:(?:oh|ok(?:ay)?|so|btw)[,\s]+)*(?:the\s+)?(?:place|venue|room|location)(?:\s+is|['’]s|\s*:)\s*(?:at\s+|in\s+)?(?<p>[^,;?!\n]{2,40}?)\s*[.!]*\s*$", Loose),
        FxJustInEn = new(@"^\s*(?:(?:oh|ok(?:ay)?|so)[,\s]+)*(?:(?:it['’]?s|it\s+is|they['’]?re)\s+)?(?:at|in)\s+(?<p>(?:the\s+)?[A-Za-z][^,;?!\n]{2,40}?(?:,\s*(?:room|level|floor|block|hall|lab)\s*[\w-]{1,8})?)\s*[.!]*\s*$", Loose),
        FxItIsIn = new(@"^\s*(?:(?:oh|ok(?:ay)?|so)[,\s]+)*it(?:['’]?s|\s+is)\s+(?:at|in)\s", Loose),
        FxNotPlace = new(@"^weeks?\s*\d|^(?:not|un|t\.?b\.?[ac]|still|the\s+(?:morning|afternoon|evening|same)|(?:noon|night|midnight|last|time|January|February|March|April|May|June|July|August|September|October|November|December)\b)|还?没|未|待定|不知道|不清楚|同一个|一样|线上还是|^[那这](?:里|边|儿)?$|^a\s+(?:week|month|day|while|bit|minute|hour|few|couple)\b|^(?:English|Malay|Chinese|Mandarin)$", Loose),
        // 「地方太远了」, "the room is too small" name no place
        FxPlaceWord = new(@"[楼馆室厅堂店校院园场家区层站路街厦座栋城村寨庙]|号|地方|中心|食堂|咖啡|操场|公司|宿舍|门口|球场|线上|网上|腾讯会议|\d|(?<![A-Za-z])(?-i:[A-Z])|\b(?:library|hall|room|lab|laboratory|cent(?:re|er)|caf(?:e|é)|campus|building|office|gym|court|field|studio|theat(?:re|er)|block|floor|canteen|cafeteria|mall|park|house|home|place|hostel|dorm|clinic|hospital|school|faculty|stadium|pool|church|mosque|temple|airport|station|shop|store|restaurant|lobby|lounge|garden|auditorium|online|zoom|teams)\b", Loose),
        // "the place is too small": how it is, not where
        FxHowItIs = new(@"^(?:太|很|挺|有点|特别|非常|真|不|[远近小大满](?=了|得|$)|关|没)|\b(?:too|very|really|so|quite|pretty|closed|full|open|booked|nice|small|big|far|near|close|ok(?:ay)?|fine|good|bad|great|best|worst|wrong|right|terrible|noisy|quiet)\b", Loose),
        FxOnlyCanEn = new(@"^\s*(?:(?:actually|oh|hmm+|well|sorry|wait|no|but|ah|eh)[,\s]+)*(?:(?:the|my|our)\s+)?(?<x>[A-Za-z][A-Za-z' ]{0,30}?)\s+(?:can|could)\s+only\s+(?:do|make|manage|come|take\s+me)\s+(?:it\s+)?(?:(?:at|on)\s+)?(?<h>[^,;?!\n]{1,24}?)\s*[.!]*\s*$", Loose),
        FxOnlyCanZh = new(@"^\s*(?:(?:不过|其实|哦|诶|欸|对了|但是?)[，,\s]*)*(?<x>[^，,。；;！!？?\n]{1,8}?)(?:那边|那里|说|今天)?只(?:有|能|剩)(?:改到|改)?(?<h>[^，,。；;！!？?\n]{2,14}?)(?:有空|可以|能来|行|才行|方便|有位|有号)?(?:了|呢|哦)?[。.！!\s]*$", RegexOptions.CultureInvariant),
        FxWho = new(@"^(?:he|she|they|it|we|他|她|它|他们|她们|对方|大家)$", Loose);

    /// <summary>「羽毛球在哪打」, 「没有记地点。」, 「在体育馆」; "the place is the sports hall": the place of the thing spoken of. The program itself says to tell it so (T250).</summary>
    private string? ItsPlace(string message, FocusThing it, bool english)
    {
        if (it.Task || message.Length > 60 || SaysWhen(message)) return null;
        var asked = false;
        lock (_turns) asked = _turns.Count > 0 && _turns[^1].Answer.Contains(DayMessages.T179(1), StringComparison.Ordinal);
        var told = (english ? FxPlaceIsEn : FxPlaceIsZh).Match(message);
        // "the place is the campus salon" right after "No place is noted for it": whatever it is called
        if (told is not { Success: true } m && (!asked && !(english && FxItIsIn.IsMatch(message)) || (m = (english ? FxJustInEn : FxJustInZh).Match(message)) is not { Success: true }) || FxNotPlace.IsMatch(m.Groups["p"].Value)
            || !FxPlaceWord.IsMatch(m.Groups["p"].Value) && !(told.Success && (asked || !english || m.Groups["p"].Value.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) && !FxHowItIs.IsMatch(m.Groups["p"].Value))) return null;
        var place = m.Groups["p"].Value.Trim();
        return it.Card is not null ? place : english ? $"{it.Name} is moved to {place}" : $"{it.Name}地点在{place}";
    }

    /// <summary>"actually the dentist can only do 3", 「牙医那边只有四点有空」 (12-25): what would be if it moved there, with the button that does it; a card that waits is changed.</summary>
    private async Task<string?> OnlyCanAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 60 || (english ? FxOnlyCanEn : FxOnlyCanZh).Match(message) is not { Success: true } m) return null;
        var (x, h) = (m.Groups["x"].Value.Trim(), m.Groups["h"].Value.Trim());
        if (english && Regex.IsMatch(h, @"^\d{1,2}(?:[:.]\d{2})?$") is var bare && !bare && !SaysWhen(h) || !english && !SaysWhen(h) && BareHourIn(h) is null) return null;
        // more than a day and an hour in it: something else
        if (!(english && Regex.IsMatch(h, @"^\d{1,2}(?:[:.]\d{2})?$")) && ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(h, FrameClock().Date)), " ")).Length > 0) return null;
        var name = FxWho.IsMatch(x) ? (await FocusAsync(3, ct).ConfigureAwait(false)) is { Task: false } it ? it.Name : null
            : (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && NamedIn(x, a.Title, strict: false) > 0).Select(a => BareName(a.Title)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var only] ? only : null;
        if (name is null) return null;
        if (CurrentFrame is { } f && PendingStaged(f).Any(c => BareName(c.Title) == name)) return english ? $"move {name} to {h}" : $"把{name}改到{h}";
        return english ? $"what if {name} moves to {h}?" : $"如果{name}改到{h}呢";
    }

    private static readonly Regex FxThatNamed = new(@"^(?:(?:那|对了|还有|所以|诶|哎)[，,\s]*)?(?<x>[^，,。？?\s]{2,10}?)的?那[个条场次节]会?(?=[^，,。]*[，,\s])[，,\s]*", Loose);

    /// <summary>「电影那个晚点没关系，八点吧」: the one that has the word in its name, and the sentence without it.</summary>
    private async Task<(FocusThing? One, string Message)> ThatNamedAsync(string message, CancellationToken ct)
    {
        if (FxThatNamed.Match(message) is not { Success: true } m || ChangeAsked.IsMatch(message) || AsksToDelete(message)) return (null, message);
        // 「复习ABC123那个任务做完了，划掉吧」 keeps its name: only an hour, a day or a refusal is said of it here
        var behind = message[m.Length..];
        if (!SaysWhen(behind) && BareHourIn(behind) is null && !HourSaid.IsMatch(behind) && !Regex.Split(behind, "[，,。！!]+").Any(p => FxDropZh.IsMatch(p.Trim()))) return (null, message);
        var x = m.Groups["x"].Value;
        return (await AheadAsync(ct).ConfigureAwait(false)).Where(a => NamedIn(x, a.Title, strict: false) > 0).Select(a => (a.Title, a.Day)).Distinct().ToList() is [var only]
            && await StandsNowAsync(PlannerTools.SplitPlace(only.Title).Title, only.Day, _turnNo, ct).ConfigureAwait(false) is { } it ? (it, message[m.Length..]) : (null, message);
    }

    // dates by the calendar ------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        FxDateZh = new(@"^(?:那么?|请问|问一?下|帮我看看|[，,\s])*(?<d>[^，,。？?]{2,20}?)(?:是|在)?(?:星期几|周几|礼拜几|几月几[号日]|几[号日]|哪一?天)(?:呢|啊|呀|来着)?[？?。\s]*$", Loose),
        FxDateEn = new(@"^(?:(?:so|and|hey|ok(?:ay)?|btw)[,\s]+)*(?:(?:what|which)\s+day(?:\s+of\s+the\s+week)?\s+(?:is|was|will)\s+(?<d>[^?]{2,40}?)(?:\s+be)?(?:\s+on)?|(?:what(?:['’]?s|\s+is)\s+the\s+date|what\s+date\s+is)\s+(?:it\s+)?(?:on\s+)?(?<d>[^?]{2,40}?)|(?:on\s+)?(?:what|which)\s+day\s+(?:does|do)\s+(?<d>[^?]{2,40}?)\s+fall(?:\s+on)?|what(?:['’]?s|\s+is)\s+(?<d>today))\s*\??\s*$", Loose);

    private static readonly Regex FxThatDay = new(@"^(?:那一?天|当天|that\s+day|it)$", Loose);

    /// <summary>"yes but make it 5pm", 「可以，不过改到五点吧」: the order behind it.</summary>
    private static readonly Regex FxYesBut = new(@"^\W*(?:(?:yes|yeah|yep|sure|ok(?:ay)?|no|great|good|fine|well)[,.\s]+)*(?:but|only|just|actually|though)[,\s]+(?=(?:(?:can|could)\s+(?:you|we)\s+|please\s+|let['’]?s\s+)*(?:make|move|change|push|put|shift|bring)\s+(?:it|that|this)\b)"
        + @"|^(?:(?:可以|可|行|好(?:的|啊)?|嗯+)[，,。\s]*)+(?:但是?|不过|只是|就是)[，,\s]*(?=.{0,8}(?:改|挪|推|延|提前|换|晚|早))", Loose);

    /// <summary>「第二个挪到周三」, "move the first one to 4pm" right after several cards were put down: said by its name.</summary>
    private string NthCard(string message, bool english)
    {
        if (message.Length > 60 || CurrentFrame is not { } f || PendingStaged(f) is not { Count: > 1 } cards || _lastMade is not { } made || _turnNo - made.Turn > 3 || _listedTurn > made.Turn
            || NthOne.Match(message) is not { Success: true } m || english && !m.Value.EndsWith("one", StringComparison.OrdinalIgnoreCase) || AsksByForm(message) && !AskedNicely.IsMatch(message)) return message;
        var at = NthOf(m) is var n && n < 0 ? cards.Count + n : n;
        if (at < 0 || at >= cards.Count) return message;
        var name = BareName(cards[at].Title);
        var named = message.Remove(m.Index, m.Length).Insert(m.Index, english ? m.Value.StartsWith("the", StringComparison.OrdinalIgnoreCase) ? "the " + name : name : name);
        // "and the last one to Wednesday"
        return english ? FxJustTo.Replace(named, "move ${x} to ") : named;
    }

    private static readonly Regex FxItIs = new(@"^it(?:\s+(?<r>.+))?$", Loose);

    private static readonly Regex FxJustTo = new(@"^\s*(?:(?:and|then|ok(?:ay)?)[,\s]+)*(?<x>the\s+[^,;]{2,40}?)\s+to\s+(?=\S)", Loose);

    /// <summary>「元旦过后第一个周一是几号」, "what day of the week is 5 Jan": counted by the program. The 3B said 28 December to the first and Saturday to the second.</summary>
    private ChatReply? DateAsked(string message, bool english)
    {
        if (WeekdayClaimed(message, english) is { } claimed) return claimed;
        if (message.Length > 60 || (english ? FxDateEn : FxDateZh).Match(message) is not { Success: true } m) return null;
        var (today, said) = (FrameClock().Date, m.Groups["d"].Value.Trim());
        // "what day is it today?" was answered with "it today is Friday" (12-25)
        if (english && FxItIs.Match(said) is { Success: true } itIs && (itIs.Groups["r"].Success || DaySpokenOf() is null)) said = itIs.Groups["r"].Value is { Length: > 0 } rest ? rest : "today";
        var plain = RelativeDates.SpelledOut(said, today);
        if (FxThatDay.IsMatch(said) && DaySpokenOf() is { } spoken) plain = DayText(spoken, english);   // 「那天几号」
        if (ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().ToList() is not [var day] || ContentOf(IntentFrame.WithoutDatesAndTimes(plain)).Length > 0 || HourSaid.IsMatch(plain)) return null;
        if (english) said = char.ToUpperInvariant(said[0]) + said[1..];
        var answer = FrameMessages.T246(PromptLanguage.AnswerMalay && day == today ? "Hari ini" : said, day, day.Year != today.Year);
        if (CurrentFrame is { } idle) idle.Idle++;
        (_dayListed, _listedDay, _listedTurn) = (null, day, _turnNo);
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private static readonly Regex
        FxIsDayEn = new(@"^\W*(?:(?:so|and|hey|btw|ok(?:ay)?|wait)[,\s]+)*(?:is|was|does|will)\s+(?:the\s+)?(?<d>[^?]{3,40}?)\s+(?:(?:be|fall|falls|land|lands)\s+)?(?:on\s+)?(?:an?\s+|the\s+)?(?<w>week-?ends?|week-?days?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\W*$", Loose),
        FxIsDayZh = new(@"^\W*(?:(?:那么?|请问|哎|话说|对了)[，,\s]*)*(?<d>[^，,。？?]{2,20}?)(?:是不是|是|算不算|算)(?:在)?(?<w>周末|工作日|(?:周|星期|礼拜)[一二三四五六日天])(?:吗|么|嘛|呀|啊|不)?\W*$", Loose);

    /// <summary>12-26: "is 3 jan a weekend", 「1月8号是周五吗」: yes or no, and which day it is.</summary>
    private ChatReply? WeekdayClaimed(string message, bool english)
    {
        if (message.Length > 60 || (english ? FxIsDayEn : FxIsDayZh).Match(message) is not { Success: true } m || !english && !Regex.IsMatch(message, "[吗么嘛不？?]|是不是|算不算")) return null;
        var (today, said, claim) = (FrameClock().Date, m.Groups["d"].Value.Trim(), m.Groups["w"].Value.ToLowerInvariant());
        var plain = RelativeDates.SpelledOut(said, today);
        if (FxThatDay.IsMatch(said) && DaySpokenOf() is { } spoken) plain = DayText(spoken, english);
        if (ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().ToList() is not [var day] || ContentOf(IntentFrame.WithoutDatesAndTimes(plain)).Length > 0 || HourSaid.IsMatch(plain)) return null;
        var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        var holds = claim.StartsWith("week", StringComparison.Ordinal) && claim.Contains("end", StringComparison.Ordinal) || claim == "周末" ? weekend
            : claim.StartsWith("week", StringComparison.Ordinal) || claim == "工作日" ? !weekend
            : english ? day.DayOfWeek.ToString().Equals(claim, StringComparison.OrdinalIgnoreCase) : "日一二三四五六"[(int)day.DayOfWeek] == (claim[^1] == '天' ? '日' : claim[^1]);
        if (english) said = char.ToUpperInvariant(said[0]) + said[1..];
        var answer = FrameMessages.T341(holds) + FrameMessages.T246(PromptLanguage.AnswerMalay && day == today ? "Hari ini" : said, day, day.Year != today.Year);
        if (CurrentFrame is { } idle) idle.Idle++;
        (_dayListed, _listedDay, _listedTurn) = (null, day, _turnNo);
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private static readonly Regex
        FxLastZh = new(@"^(?:那么?|请问|[，,\s])*(?:我|咱)?(?:们)?(?:(?:上一?次|上回|最近一次|最后一次)(?:去|的)?(?<x>[^，,。？?]{1,16}?)|(?<x>[^，,。？?]{1,16}?)(?:上一?次|上回|最近一次))(?:是|在)?(?:什么时候|啥时候|哪一?天|几月几[号日]|几[号日]|多久(?:以|之)?前)(?:来着|了|的|呢|去的)?[？?。\s]*$", Loose),
        FxLastEn = new(@"^(?:(?:so|and|hey|btw)[,\s]+)*when\s+(?:did\s+(?:I|we)\s+last\s+(?<x>[^?]{2,40}?)|was\s+(?:my|our|the)\s+last\s+(?!time\b)(?<x>[^?]{2,40}?)|was\s+the\s+last\s+time\s+(?:I|we)\s+(?<x>[^?]{2,40}?)|was\s+(?:(?:my|our|the)\s+)?(?<x>(?!last\b)[^?]{2,40}?)\s+last(?:\s+time)?)\s*\?*\s*$", Loose);

    /// <summary>「我上次打羽毛球是哪天」, "when did I last play futsal": the latest one that is over.</summary>
    private async Task<ChatReply?> LastTimeAskedAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 60 || (english ? FxLastEn : FxLastZh).Match(message) is not { Success: true } m) return null;
        var (now, x) = (FrameClock(), m.Groups["x"].Value.Trim());
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var over = (await Schedule.ListRangeAsync(Iso(now.AddDays(-366)), Iso(now), ct).ConfigureAwait(false))
            .Where(b => b.Date != Iso(now) || !string.IsNullOrEmpty(b.Start) && string.CompareOrdinal(b.Start, now.ToString("HH:mm", CultureInfo.InvariantCulture)) < 0)
            .Select(b => (Block: b, Title: PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title)).Select(b => (b.Block, b.Title, Fit: NamedIn(x, b.Title, strict: false))).Where(b => b.Fit > 0).ToList();
        if (over.Count == 0) return null;
        var (its, title, _) = over.Where(o => o.Fit == over.Max(f => f.Fit)).OrderBy(o => o.Block.Date, StringComparer.Ordinal).ThenBy(o => o.Block.Start, StringComparer.Ordinal).Last();
        var day = DateTime.Parse(its.Date, CultureInfo.InvariantCulture);
        var line = FrameMessages.DayLine(day, its.Start, its.End, PlannerTools.Told(its));
        var hours = FxHours.Match($"{its.Start}-{its.End}");
        var reply = Listed(message, FrameMessages.T88Line(line), [line]);
        _lastTime = new FocusThing(title, day, FxClock(hours.Groups["a"]), FxClock(hours.Groups["b"]), false, null, _turnNo, line);
        return reply;
    }

    private static readonly Regex FxIfNot = new(@"^(?<d>[^，,。]{0,10}?)(?:要是|如果|万一|假如|若是)[^，,。]{1,14}?(?:的话)?[，,\s]*(?:那)?(?:我|我们|咱们)?(?:就|那就|也就)?(?:不(?!对|是|行)|别|没法|懒得)[^，,。？?]{1,14}[。！!\s]*$"
        + @"|^if\s+it\s+(?:rains?|snows?|storms?|is\s+raining|gets\s+too\s+hot)(?<d>[^,.?!]{0,24}?)[,\s]+(?:then\s+)?(?:I|we)(?:['’]m|['’]re|['’]ll|\s+am|\s+are|\s+will|\s+won['’]?t|\s+do\s?n['’]?t)?\s+(?:just\s+)?(?:not\s+|stay\s+|won['’]?t\s+|skip\s+)?[^,.?!]{2,30}[.!\s]*$", Loose);

    /// <summary>「周日要是下雨我就不出门了」: no plan and no order (an entry was offered). What stands on that day is told, and that nothing was changed.</summary>
    private async Task<ChatReply?> IfThenNotAsync(string message, CancellationToken ct)
    {
        if (message.Length > 60 || FxIfNot.Match(message) is not { Success: true } || HourSaid.IsMatch(message) || IsChangeRequest(message)) return null;
        var today = FrameClock().Date;
        if (ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).Distinct().ToList() is not [var day] || day < today
            || SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)) is { Count: > 0 }) return null;
        if (await DayReplyAsync(message, new DayAsked([day], null, false, string.Empty), ct).ConfigureAwait(false) is not { } told) return null;
        return told with { Answer = FrameMessages.T247() + told.Answer };
    }

    private static readonly Regex
        FxFreeZh = new("没有?空|有空|没有?时间|有时间|空闲|走不开|抽不开身|很?忙(?!着|完|[帮于碌里乱什啥])", Loose),
        FxFreeGlueZh = new("我们?|咱们?|整天|全天|一整天|一天|半天|白天|都|也|很|挺|比较|特别|非常|超级?|好|可能|大概|应该|基本上?|一直|之前|以前|之后|以后|过后|[前后]|[从到至起]|开始|为止|才|就|只|所以|因为|而且|然后|但是?|不过|那天|这天|时候|上午|下午|晚上|中午|早上|傍晚|凌晨|[的了吧啊呀呢哦啦会要是在和跟与周这下本个]|星期|礼拜", Loose),
        FxDoNumber = new(@"^(?:(?:so|then|ok(?:ay)?|maybe|please)[,\s]+)*(?:let['’]?s\s+(?:do|say|make\s+it|go\s+(?:with|for))|how\s+about|what\s+about|make\s+it|can\s+(?:we|you)\s+(?:do|make\s+it)|do|say)\s+(?<h>(?:1[0-2]|[1-9])(?::[0-5]\d)?)(?:\s*o['’]?clock)?(?:\s+(?:instead|then|please|pls|better))*\s*[.!?]*$"
            + @"|^(?<h>(?:1[0-2]|[1-9])(?::[0-5]\d)?)(?:\s*o['’]?clock)?(?:\s+(?:instead|then|better|is\s+better|works?))+\s*[.!?]*$", Loose),
        FxFullDay = new("哪[一几些]*天(?:会|是|都)?有(?:两|2|三|3|好几|几|很多|好多|不止一)[件个条场](?:以上的?)?(?:事情?|安排|日程|活动)", Loose),
        FxTwiceAsked = new(@"[，,]\s*(?:都|分别|各|各自)*(?:是|在)?(?:哪[一几些]*天|哪几?次|什么时候|啥时候|周几|星期几|几[号日]|几点)[呢啊呀]?[？?。\s]*$", Loose),
        FxWhichFirst = new(@"(?:之前|之后|以前|以后|前面?|后面?|先|早|晚)还是|\b(?:before|after|earlier|later)\s+or\s+(?:after|before|later|earlier)\b", Loose),
        FxNoThing = new("(?:哪[一几]?天|什么时候|啥时候|几点)[^，,。]{0,8}没(?:有|什么|啥)?事(?![的情儿])", Loose),
        FxNothing = new("没(?:有|什么|啥)?事(?![的情儿])", Loose),
        FxFirstOfDay = new(@"^\s*(?:(?:so|and|hey|ok)[,\s]+)*(?:what(?:['’]s|\s+is|\s+are)\s+(?:the\s+|my\s+)?(?:very\s+)?(?:first|last|earliest|latest)\s+(?:things?|events?|entry|one)\s+(?:(?:that\s+)?i\s+have\s+)?(?<w>(?:on|for|tomorrow|today|next|this|that\s+day)\b[^,;]{0,40}?)"
            + @"|which\s+day\s+(?:of\s+)?(?<w>(?:next|this)\s+(?:week|month))\s+is\s+(?:the\s+|my\s+)?(?:busiest|fullest|quietest|emptiest|least\s+busy|most\s+free|freest)|what(?:['’]s|\s+is)\s+(?:on\s+)?(?<w>between\s+[^,;]{3,40}?))\s*[?.]*\s*$", Loose),
        FxElseThatDay = new(@"^\s*(?:(?:so|and|hey|ok)[,\s]+)*(?:what|anything)(?:['’]s)?\s+else\s+(?:is\s+)?(?:(?:on|there|happening)\s+)?(?:do\s+i\s+have\s+)?(?:on\s+)?the\s+(?:same\s+)?day\s+(?:of\s+(?:the\s+|my\s+)?|(?:when\s+|that\s+)?i\s+(?:meet|see|have|go\s+to|visit)\s+(?:the\s+|my\s+)?)(?<t>[^,;?.]{2,40})[?.]*\s*$", Loose),
        FxAsksFree = new(@"(?:^|[,;.]\s*|\b(?:and|so|then|but)\s+)(?:am|are|is|was|were|will|do|does|did|have|has|can|could|when|what|which|how|who)\s", Loose),
        FxFreeEn = new(@"\b(?:busy|free|(?:un)?available|occupied|packed)\b", Loose),
        FxFreeGlueEn = new(@"\b(?:I['’]?m|we['’]?re|I|we|am|are|is|was|will|be|not|isn['’]?t|aren['’]?t|won['’]?t|so|really|quite|very|pretty|super|all|whole|the|day|until|till|from|to|after|before|between|and|but|on|at|in|morning|afternoon|evening|night|noon|also|only|just|then|have|got|time|no|this|next|week|weekend|today|tomorrow|tmr|by|lah|btw|actually|probably|usually)\b", Loose);

    /// <summary>The clause only tells when there is time: 「下午三点之前都没空」, "I'm free after 5 on Friday". 「明天下午三点有课」 is a class.</summary>
    private bool TellsFree(string clause, bool english)
    {
        if (!(english ? FxFreeEn : FxFreeZh).IsMatch(clause)) return false;
        var left = HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut((english ? FxFreeEn : FxFreeZh).Replace(clause, " "), FrameClock().Date)), " ");
        return !(english ? FxFreeGlueEn : FxFreeGlueZh).Replace(left, " ").Any(char.IsLetter);
    }

    /// <summary>
    /// 「我周五下午两点以后有空」 (12-25) was put down as an entry called 「以后有空」, 「明天很忙，下午三点之前都没空」 as one called 「都没空」: nothing is put down for it, and what stands on that day is told.
    /// In front of a plan the clause only gives its day: 「明天下午三点之前都没空，四点去打球」.
    /// </summary>
    private async Task<(ChatReply? Reply, string Message)> OnlyFreeAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 100 || AsksByForm(message) || !(english ? FxFreeEn : FxFreeZh).IsMatch(message) || Regex.IsMatch(message, "[吗么呢?？]\\s*$")
            || english && FxAsksFree.IsMatch(message)) return (null, message);
        var parts = Regex.Split(message, english ? @"(?<!\d)[,;.!]+(?!\d)|\s+(?:but|so)\s+" : @"[，,。；;！!]+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var tells = parts.TakeWhile(p => TellsFree(p, english)).ToList();
        if (tells.Count == 0) return (null, message);
        var today = FrameClock().Date;
        var days = ImageEvents.DatesIn(RelativeDates.SpelledOut(string.Join("，", tells), today), today).Select(d => d.Date.Date).Distinct().ToList();
        if (tells.Count == parts.Count)
        {
            // 「我好忙啊」 says no day and no hour: that is for the talk
            if (days.Count == 0 && !tells.Any(t => HourSaid.IsMatch(t))) return (null, message);
            if (days is [var day] && day >= today && await DayReplyAsync(message, new DayAsked([day], null, false, string.Empty), ct).ConfigureAwait(false) is { } told) return (told with { Answer = FrameMessages.T251() + told.Answer }, message);
            var plain = FrameMessages.T251().Trim();
            Remember(message, plain, true, unsent: true);
            return (FrameReply(plain), message);
        }

        var rest = string.Join(english ? ", " : "，", parts.Skip(tells.Count));
        if (days is not [var on] || SaysDay(rest) || !HourSaid.IsMatch((english ? "at " : string.Empty) + rest) || ChangeAsked.IsMatch(rest) || AsksToDelete(rest)) return (null, message);
        // 「下午三点之前都没空，四点…」: the four that comes after it
        if (ImageEvents.TimeOf(english ? "at " + tells[^1] : tells[^1])?.Start is { Length: > 0 } last && TimeOnly.TryParse(last, CultureInfo.InvariantCulture, DateTimeStyles.None, out var hour)) rest = WithHalfAfter(rest, hour, english);
        return (null, english ? $"{rest.TrimEnd(' ', '.', '!')} on {DayText(on, true)}" : DayText(on, false) + FxAgainThen.Replace(rest, string.Empty));
    }

    // one of the list ----------------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string FxUnit = "(?:个|条|件|场|节|次|项|门|份)";

    private static readonly Regex
        FxNthZh = new(@"第\s*(?<n>[一二三四五六]|[1-6])\s*" + FxUnit + @"(?!问题|要点|例|公式|步|方法|原因|概念|词|选项|区别|条件|图|定义|意思|星期|月)|(?<last>最后)(?:那)?一?" + FxUnit + "|(?<first>最?(?:前面|早(?:一?点儿?|一?些)?)的?)那?一?" + FxUnit
            + "|(?<last>最?(?:后面|晚(?:一?点儿?|一?些)?)的?)那?一?" + FxUnit + "|(?<other>另外?那?|剩下那?)一?" + FxUnit, Loose),
        FxNthEn = new(@"(?<!\bas\s)(?<!\blike\s)\b(?:the\s+)?(?:(?<n>first|second|third|fourth|fifth)|(?<last>last|later|latter)|(?<first>earlier|former)|(?<other>other))\s+(?:one|entry|task|class|session|slot)\b", Loose),
        FxAsksWhen = new(@"几点|什么时候|啥时候|哪一?天|几[号日]|截止|在哪|哪里|\b(?:what\s+(?:time|day|date)|which\s+day|when|where)\b", Loose),
        FxNoMove = new(@"没(?:有)?(?:动|改|变)|不(?:动|变)|还是(?:原来|一样)|\b(?:still\s+(?:the\s+)?same|unchanged|not\s+(?:moved|changed)|did\s?n['’]?t\s+(?:move|change))\b", Loose),
        FxOnlyAlso = new(@"^(?:那么?|还有|所以|呢|的|是|吗|怎么样|[\s\p{P}]|\b(?:and|so|what|how|about|then|the|is|ok(?:ay)?)\b)*$", Loose);

    /// <summary>「第二个挪到周三」, "push the first one back by three days", 「第二个呢」, "and the first one, what time was it".</summary>
    private async Task<(ChatReply? Reply, string Message)> OfTheListAsync(string message, bool english, CancellationToken ct)
    {
        if (_manyListed is not var (lines, day, turn) || _turnNo - turn > 4 || (english ? FxNthEn : FxNthZh).Match(message) is not { Success: true } m) return (null, message);
        var at = m.Groups["last"].Success ? lines.Count - 1 : m.Groups["first"].Success ? 0
            : m.Groups["other"].Success ? await OtherOfTwoAsync(lines, day, turn, ct).ConfigureAwait(false)
            : m.Groups["n"].Value is var n && english ? Array.IndexOf(["first", "second", "third", "fourth", "fifth"], n.ToLowerInvariant()) : "一二三四五六".IndexOf(n, StringComparison.Ordinal) is >= 0 and var z ? z : int.Parse(n, CultureInfo.InvariantCulture) - 1;
        if (at < 0 || at >= lines.Count || await OfLineAsync(lines[at], day, turn, ct).ConfigureAwait(false) is not { } its) return (null, message);
        var rest = message.Remove(m.Index, m.Length);
        var moves = ShiftSaid(message) is not null || ChangeAsked.IsMatch(FxNoMove.Replace(rest, " ")) || AsksToDelete(message) || its.Task && (TellsDone(message) || AsksToTick(message));   // 「第一个做完了」
        if (!moves && (FxAsksWhen.IsMatch(rest) || FxOnlyAlso.IsMatch(rest))) return (Listed(message, FrameMessages.T88Line(its.Line), [its.Line]), message);
        if (!moves) return (null, message);
        // two of one name: its day goes with it
        var twice = !its.Task && (await EntriesNamedAsync(its.Name, ct).ConfigureAwait(false)).Count > 1;
        var called = english ? $"the {its.Name}{(twice ? " on " + DayText(its.Day, true) : string.Empty)}" : (twice ? DayText(its.Day, false) + "的" : string.Empty) + its.Name;
        return (null, message[..m.Index] + called + message[(m.Index + m.Length)..]);
    }

    /// <summary>"the other one": of a list of two, the one that is not being spoken of.</summary>
    private async Task<int> OtherOfTwoAsync(IReadOnlyList<string> lines, DateTime? day, int turn, CancellationToken ct) =>
        lines.Count == 2 && _doneSpoken is var (done, when) && when >= turn && lines.Select((l, i) => (l, i)).Where(x => x.l.Contains(done, StringComparison.OrdinalIgnoreCase)).ToList() is [var over] ? 1 - over.i   // 「第一个做完了，另一个改到周五」
        : lines.Count == 2 && await FocusAsync(3, ct).ConfigureAwait(false) is { } it && await OfLineAsync(lines[0], day, turn, ct).ConfigureAwait(false) is { } first ? first.Name == it.Name && first.Day == it.Day ? 1 : 0 : -1;

    // it ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string FxItZh = @"(?:它|这个|那个|那次|那场|那节|那条|这次|这条|这场|这节|那会儿?)", FxOpenZh = @"^(?:(?:所以|那么?|好[的吧啊]?|行|嗯+|哦|对了|等等|话说|(?:再)?确认一?下|我看看|[，,。\s])*)";

    private static readonly Regex
        FxWhenItZh = new(FxOpenZh + "(?:" + FxItZh + @"(?:的?时间|日子)?|(?:告诉我|跟我说|说一下|报一下|给我看)?(?:一下)?(?:新的?|改(?:了|完|好)?(?:以)?后的?|现在的?)(?:时间|日期|日子))(?:现在|目前|最后|到底|后来)?(?:是|在|要|改到|定在|排在|变成)?(?:哪一?天|几[号日]|几点钟?(?:到几点钟?)?|什么时候|啥时候|周几|星期几)(?:开始|结束|截止|到期|交|见|散场?)?(?:来着|呢|了|啊|呀|的)?[？?。\s]*$"
            + "|" + FxOpenZh + @"(?:(?:现在|目前|最后|到底|后来)(?:是|要|改到|定在)?)?(?:几点钟?(?:到几点钟?|开始|结束|见面?|散场?|集合|截止)|什么时候(?:开始|结束|截止|交)|哪一?天(?:开始|结束|截止|到期|交|见))(?:来着|呢|了|啊|呀|的)?[？?。\s]*$"
            + @"|^(?:所以|那么?)[，,\s]*(?:现在|最后|到底)?(?:是|改到|定在|在)(?:哪一?天|几[号日]|周几|星期几)(?:来着|呢|了|啊|呀)?[？?。\s]*$", Loose),
        FxWhenItEn = new(@"^(?:(?:so|and|ok(?:ay)?|hm+|wait|sorry|btw|oh|now|then|alright)[,\s]+)*(?:(?:on\s+)?(?:which|what)\s+(?:day|time|date)|when)\s*(?:['’]?s|is|does|did|will|was)?\s*(?:it|that|this)(?:\s+(?:one|thing))?\s*(?:(?:now|again|start(?:ing|s)?|begin(?:ning|s)?|end(?:ing|s)?|finish(?:ing|es)?|over|due|on|at|be|set|for|still|is|exactly|going\s+to\s+be|happening)\s*)*\??\s*$"
            + @"|^(?:(?:so|and|ok(?:ay)?|hm+|wait|oh)[,\s]+)*(?:it|its|it['’]s|that|thats|that['’]s)\s+(?:is\s+)?(?:now\s+)?(?:on|at|starts?|ends?|begins?|due)?\s*(?:which|what)\s+(?:day|time|date)\s*(?:now|again|ah|eh|liao)?\s*\??\s*$"
            + @"|^(?:(?:so|and|ok(?:ay)?|wait|oh)[,\s]+)*what(?:['’]?s|\s+is)\s+(?:the|its)\s+new\s+(?:time|date|day)(?:\s+(?:now|again))?\s*\??\s*$"
            + @"|^(?:(?:so|and|ok(?:ay)?|please)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:tell|let|show|give|remind)\s+me\s+(?:know\s+)?(?:of\s+)?(?:the|its)\s+new\s+(?:time|date|day)(?:\s+(?:now|again|please))?\s*[.?]*\s*$", Loose),
        AkClockZh = new(@"^\W*(?:那|对了|诶|欸|哎|请问)?(?:现在|这会儿)?(?:是)?几点(?:钟)?(?:了|啦)[呀啊呢]?\W*$|^\W*现在(?:是)?(?:几点|什么时间)(?:钟)?(?:了|啦)?\W*$", Loose),
        // "what time is it now" asks for the clock
        FxClockAsked = new(@"^(?:(?:so|and|ok(?:ay)?|hm+|btw|oh)[,\s]+)*what(?:['’]?s|\s+is)?\s+(?:the\s+)?time\s*(?:is\s+it)?(?:\s+(?:right\s+)?now)?\s*\??\s*$", Loose),
        FxSelfDone = new(@"^(?:(?:行|好[的吧]?|嗯+|知道了|明白)[，,\s]*)*(?:那)?我(?:等会儿?|待会儿?|一会儿?)?自己(?:去|来)?(?:删|改|弄|处理|搞|加|点|做)(?:掉|一下)?(?:吧|了|就行|好了)*[，,\s]*(?:谢谢|多谢)?[。！!\s]*$"
            + @"|^(?:(?:ok(?:ay)?|sure|alright|fine|cool)[,\s]+)*I(?:['’]?ll|\s+will|\s+can)\s+(?:do|delete|change|handle|sort|remove|fix)\s+(?:it|that)(?:\s+out)?\s+(?:myself|on\s+my\s+own)(?:\s+later)?[,\s]*(?:thanks?|thank\s+you|thx|tq)?[.!\s]*$", Loose),
        FxStays = new(@"(?:时间|钟点|几点|地点)?(?:不变|一样|照旧|同样)|(?:还是)?同一?个?时间|\bsame\s+(?:time|hour|place)\b", Loose);

    private static readonly Regex
        FxNoPlaceZh = new(@"^(?:不过|但是?|就是|对了|只是)?[，,\s]*(?:具体)?(?:在(?:哪里?|哪儿|什么地方|哪个(?:教室|地方|房间))|地点|地方|教室|哪个(?:教室|地方|房间))(?:办|开|上课|上|集合|见面?|碰头|举行|吃)?(?:他|她|他们|老师|组长)?(?:还|也|都|暂时)?(?:没(?:有)?(?:说|定|通知|公布|告诉我|讲)|不知道|不清楚|待定|未定)(?:呢|啊|哦|好)?[。！!\s]*$", Loose),
        FxNoPlaceEn = new(@"^(?:but\s+|btw[,\s]+|oh[,\s]+)?(?:(?:the\s+)?(?:place|venue|room|location)\s+(?:is\s+)?(?:not\s+(?:decided|fixed|confirmed|out|known)|(?:is\s+)?(?:still\s+)?(?:tba|tbc|unknown|undecided))(?:\s+yet)?|(?:I\s+)?(?:do\s?n['’]?t|not\s+sure|dunno|no\s+idea)(?:\s+know)?\s+where(?:\s+(?:it\s+is|yet|it['’]?s\s+at))?(?:\s+yet)?|(?:she|he|they)\s+(?:did\s?n['’]?t|have\s?n['’]?t|has\s?n['’]?t)\s+(?:say|said)\s+where(?:\s+yet)?)[.!\s]*$", Loose),
        FxOnceMeant = new("(?:本来|原本|原先|其实)(?=(?:是|有|要|还|得|在))|(?<=(?:周|星期|礼拜)[一二三四五六日天]|[今明后]天|[号日])现在(?=(?:还|都)?有)", Loose),
        FxThingBehind = new(@"^(?<q>(?:(?:so|and|ok(?:ay)?|wait)[,\s]+)*(?:what\s+time|which\s+day|what\s+day|when)\s+is)\s+(?:it|that)(?:\s+now)?\s*,\s*(?:the|my|our)\s+(?<x>[\w ]{2,30}?)(?:\s+(?:thing|one))?\s*\??\s*$", Loose),
        FxDropZh = new(@"^(?:我)?(?:就)?(?:不想?去了?|去不了了?|不参加了?|不约了?|取消(?:掉)?|不要了?|算了|不弄了?|不搞了?|(?:帮我)?(?:把(?:它|这个|那个))?(?:删|取消)(?:掉|了|一下)?)(?:吧|啦|了|好了)*$", Loose),
        FxDropEn = new(@"^(?:please\s+)?(?:(?<x>delete|remove|cancel|drop|scrap)\s+(?:it|that|this)(?:\s+one)?|not\s+going(?:\s+any\s?more)?|(?:I['’]?m\s+)?not\s+going|forget\s+(?:it|that)|never\s*mind|nvm|skip\s+it)(?:\s+(?:please|then|pls|lah))*$", Loose);

    /// <summary>「算了，太累，不去了」, "dont feel like going, delete it": a refusal with its reason. A card that waits is dropped with its button, an entry in the calendar by the student; both answers are there for the plain sentence.</summary>
    private string? DropsIt(string message, FocusThing it, bool english)
    {
        if (message.Length > 60 || AsksByForm(message) || SaysDay(message) || HourSaid.IsMatch(message)) return null;
        var parts = Regex.Split(message, @"[，,。.!！;；]+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var drop = english ? FxDropEn : FxDropZh;
        // 「看电影，不去了」 is about the film
        if (parts.Count < 2 || !parts.Any(p => drop.IsMatch(p)) || parts.Any(p => !drop.IsMatch(p) && !OnlyWhy(p, english))) return null;
        return it.Card is not null ? english ? "never mind" : "算了" : english ? $"cancel the {it.Name}" : $"把{it.Name}删了";
    }

    private static readonly Regex
        FxInsteadZh = new(@"^(?:(?:那|还是|不如|要不|干脆|就)[，,\s]*)*(?:改成|换成|改为|改做)(?<rest>.{4,60})$", Loose),
        FxInsteadEn = new(@"^(?:(?:ok(?:ay)?|so|then|let['’]?s\s+(?:do|have)|actually|maybe)[,\s]+)*(?<x>[^,.;?!]{4,50}?)\s+instead[,.\s]+(?<when>[^?!;]{3,40}?)[.!\s]*$", Loose);

    /// <summary>「改成周日晚上七点在家写作业」, "board games at my place instead, Sunday 6pm" while a card waits: another thing, put down by itself; only its hour went into the old card.</summary>
    private string? OtherThingInstead(string message, FocusThing it, bool english)
    {
        if (it.Card is null || AsksByForm(message)) return null;
        if (english)
        {
            if (FxInsteadEn.Match(message) is not { Success: true } e || !SaysWhen(e.Groups["when"].Value) || SaysDay(e.Groups["x"].Value) || HourSaid.IsMatch(e.Groups["x"].Value) || NamedIn(e.Groups["x"].Value, it.Name, strict: false) > 0
                || Regex.IsMatch(e.Groups["x"].Value, @"^(?:it|that|this|make|move|change|put|push|do\s+it|at|on|in)\b", Loose)) return null;
            _frame = null;
            return $"{e.Groups["x"].Value.Trim()}, {e.Groups["when"].Value.Trim()}";
        }

        if (FxInsteadZh.Match(message) is not { Success: true } z || z.Groups["rest"].Value is var rest && (!SaysWhen(rest) || NamedIn(rest, it.Name, strict: false) > 0)) return null;
        var thing = ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(z.Groups["rest"].Value), " "));
        if (thing.Length < 2 || !Regex.IsMatch(thing, "写|做|去|看|打|吃|开|上|复习|练|跑|玩|聊|买|见|约|学|读|听|唱|逛|练|睡|休息|讨论|会|课", Loose)) return null;
        _frame = null;
        return z.Groups["rest"].Value.Trim();
    }

    // words beside a new day or hour that say nothing else: who asked for it, that it suits better
    private static readonly Regex
        FxBesideZh = new(@"老师|教授|学校|助教|组长|导师|对方|他们|她们|他|她|人家|那边|我们?|咱们?|刚刚?|刚才|临时|又|已经|被|通知|说|让|叫|要求|希望|建议|想要|后来|只能|只有|只|要|想|得|可以|行|还是|干脆|不如|要不|就|那|再|稍微|稍|先|更|比较|才|有空|没空|方便|合适|好像|时间|把|将|它|这个|那个|改|换|挪|推|调|移|延|定|到|成|为|在|至|了|吧|啦|呀|啊|哦|嗯|哎|诶|哈|好|点|晚(?!上)|早(?!上)|一?点儿?|一些|些|对了|不对|抱歉|不好意思|算了|请|麻烦|帮我|回|的", Loose),
        FxBesideEn = new(@"\b(?:eh|hm+|oh|ok(?:ay)?|actually|sorry|wait|so|and|but|then|she|he|they|we|i|the\s+(?:tutor|lecturer|teacher|leader|group|others?|clinic|dentist|advisor)|says?|said|asked|wants?|needs?|can|could|only|do|make|come|moved?|changed?|pushed?|shift(?:ed)?|to|it|that|now|just|already|bit|la|a\s+little|little|later|earlier|is|was|be|better|prefers?|preferred|lah|leh|lor|ah|would|rather|instead|for|me|her|him|them|works?|best|good|on|at|a|(?:mon|tues|wednes|thurs|fri|satur|sun)day|please|pls|thanks|let['’]?s|put|set|again|not\s+free\s+then|the|day|back)\b|['’](?:s|d|ll|re)\b", Loose),
        FxTurns = new(@"改|换|挪|推|调|移|延|定[到在]|更好|比较好|还是|干脆|不如|晚一?点|早一?点|再晚|再早|\b(?:make|move[ds]?|changed?|push(?:ed)?|shift(?:ed)?|better|instead|rather|actually|later|earlier|prefers?|put|set)\b", Loose),
        FxGoBack = new(@"(?:改|换|挪|调|变)回(?:到|成|去)?|\b(?:back\s+to)\b", Loose);

    /// <summary>
    /// The sentence only gives another day or hour, with words around it that say who asked for it or why: 「再晚一点，晚上八点吧」, "bit later lah, 8.30pm", "eh actually Saturday better, same time", "she can only do 1pm",
    /// 「他晚点才到，往后推半小时」, 「算了，还是改回下午三点」. A card that waits takes it at once; an entry in the calendar gets the plain order with its name.
    /// </summary>
    private (ChatReply? Reply, string? Message)? OrderOfIt(string message, FocusThing it, bool english)
    {
        var asks = AsksByForm(message);
        if (message.Length > 80 || it.Task || ReferenceEquals(it, _lastTime) || FxNoMove.IsMatch(message) || !english && NotAChange.IsMatch(message)) return null;
        // "move the dentist to 4 January" after the badminton: the dentist is what moves, and not who asked for it (12-25: the badminton went there)
        if (english && FxMovesOne.IsMatch(message)) return null;
        var today = FrameClock().Date;
        // the reason in front: a short clause with no day, no hour and nothing to do in it; 「再晚一点」 names no one o'clock
        var parts = Regex.Split(FxNotThenApart.Replace(FxBitLater.Replace(message, " "), "${not}，"), @"(?:[，。!！;；]|,(?!\d)|(?<!\d),)+|(?<=[^\d\s])\.(?=\s|$)").Select(p => p.Trim()).ToList();
        var alone = parts.Count == 1;
        parts.RemoveAll(p => p.Length == 0);
        var notThen = false;
        bool Why(string part) => OnlyWhy(part, english) || NotOnItsDay(part, it, english) && (notThen = true);
        while (parts.Count > 1 && Why(parts[0])) parts.RemoveAt(0);
        while (parts.Count > 1 && Why(parts[^1])) parts.RemoveAt(parts.Count - 1);   // "can we do Saturday instead, she's busy on Friday"
        // "can we do Saturday instead, she's busy on Friday", 「能不能改周六，他周五没空」, "Ben has an exam on Wednesday, can we do Thursday": asked for, as the plain order is
        if (parts.Count > 0 && FxMayWe.Match(parts[0]) is { Success: true } may && (notThen || Regex.IsMatch(parts[0], @"\binstead\b|改|换|挪", Loose))) (asks, parts[0]) = (false, parts[0][may.Length..].TrimEnd(' ', '?', '？'));
        // "can you push it back by an hour?", 「能往后推一个小时吗」 of an entry: the same with its name, and the rules for a named thing decide
        if (asks && it.Card is null && TtNicely.Match(message) is { Success: true } nicely && TtAskTail.Replace(message[nicely.Length..], string.Empty) is { Length: > 2 } wanted && ShiftSaid(wanted) is not null && !SaysDay(wanted)
            && !FxBesideEn.Replace(FxBesideZh.Replace(ShiftWords.Replace(wanted, " "), " "), " ").Any(char.IsLetterOrDigit))
            return (null, english ? $"can you move the {it.Name} {ShiftOnly(wanted)}?" : $"能把{it.Name}{ShiftOnly(wanted)}吗");
        if (asks) return null;
        var core = string.Join(english ? ", " : "，", parts);
        DateTime? beside = null;
        // 「推到第二天，还是上午九点」: the day after the one it stands on, and an hour
        if (HourSaid.IsMatch(core) && OwnDays.Match(core) is { Success: true } own) (beside, core) = (it.Day.AddDays(own.Groups["week"].Success ? 7 : own.Groups["back"].Success ? -1 : 1), core.Remove(own.Index, own.Length));
        if (beside is null && ShiftSaid(core) is not null && !SaysDay(core) && !FxBesideEn.Replace(FxBesideZh.Replace(ShiftWords.Replace(core, " "), " "), " ").Any(char.IsLetterOrDigit))
        {
            // said alone about a card: read below as before. Of an entry the name goes in: after "what's the first thing on Monday" the book put down before was moved (the window, 12-25)
            if (alone && core == message.Trim() && it.Card is not null) return null;
            if (it.Card is { } waiting) return (ReviseCard(waiting, new PendingRevision(core, null, null, null, null, false, null)), null);
            return (null, english ? $"move the {it.Name} {ShiftOnly(core)}" : $"把{it.Name}{ShiftOnly(core)}");
        }

        core = IntentFrame.WithMonth(RelativeDates.SpelledOut(core, today), today);
        // "周六" is the Saturday of the week it is in
        var days = beside is { } next ? [next] : ImageEvents.DatesIn(core, today).Select(d => WithDay(new PendingRevision(message, d.Date.Date, d.Text, null, null, false, null), it.Day).Date!.Value.Date).Distinct().ToList();
        if (english && !alone && days.Count == 0 && FxDoNumber.Match(core) is { Success: true } number) core = "at " + number.Groups["h"].Value;   // "she's busy, let's do 9"
        // 「周日同一时间」: 一时 in it is no one o'clock (12-25)
        var hours = HourSaid.Matches((english ? " at " : string.Empty) + FxStays.Replace(core, " ")).Select(h => h.Value.Trim()).Distinct().ToList();
        if (days.Count > 1 || hours.Count > 1 || days.Count + hours.Count == 0 || days is [var gone] && gone < today) return null;
        var left = HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(FxStays.Replace(core, " ")), " ");
        var glue = english ? FxBesideEn : FxBesideZh;
        if (glue.Replace(HalfWords.Replace(left, " "), " ").Any(char.IsLetterOrDigit)) return null;
        // 「改到九点」, "make it 4", an hour or a day said alone have their own rules below (they ask which half of the day it is)
        if (alone && beside is null && it.Card is not null && ChangeAsked.IsMatch(message)) return null;
        if (alone && !glue.IsMatch(HalfWords.Replace(left, " "))) return null;
        var clock = hours.Count == 0 ? null : IntentFrame.SaysHalfOfDay(core) ? ImageEvents.TimeOf(english ? "at " + core : core)?.Start : null;
        if (hours.Count == 1 && clock is null)
        {
            var bare = english ? Regex.Replace(hours[0], @"^at\s+", string.Empty, Loose) : hours[0];
            clock = it.Start is { } was ? IntentFrame.LikeBefore(english ? "at " + bare : bare, was.ToString("HH:mm", CultureInfo.InvariantCulture), english)?.Start : null;
            if (clock is null) return null;
            // 「算了，九点吧」 for three in the afternoon: as near in the morning as in the evening, so the rule for changes asks (T222)
            if (HalfUnsure(new PendingRevision(message, days.Count == 1 ? days[0] : null, null, clock, null, true, bare), it.Start?.ToString("HH:mm", CultureInfo.InvariantCulture)) is not null)
                return (null, it.Card is not null && days.Count == 0 ? english ? $"make it {bare}" : $"改到{bare}" : english ? $"move the {it.Name} to {(days.Count == 1 ? DayText(days[0], true) + " at " : string.Empty)}{bare}" : $"把{it.Name}改到{(days.Count == 1 ? DayText(days[0], false) : string.Empty)}{bare}");
        }

        if (it.Card is { } card)
        {
            if (clock is null && days[0] == it.Day) return null;
            var end = clock is null ? null : Ending(clock, TimeSpan.FromHours(1)).End;
            return (ReviseCard(card, new PendingRevision(message, days.Count == 1 ? days[0] : null, days.Count == 1 ? DayText(days[0], english) : null, clock, end, true, hours.FirstOrDefault())), null);
        }

        // an entry of the calendar changes at once, so the sentence must say that it is to be another time
        if (!notThen && !FxTurns.IsMatch(message)) return null;
        var at = clock is null ? string.Empty : Plainly(TimeOnly.Parse(clock, CultureInfo.InvariantCulture), english);
        return (null, english ? $"move the {it.Name} to {(days.Count == 1 ? DayText(days[0], true) + (at.Length > 0 ? " at " : string.Empty) : string.Empty)}{at}" : $"把{it.Name}改到{(days.Count == 1 ? DayText(days[0], false) : string.Empty)}{at}");
    }

    private static readonly Regex FxMovesOne = new(@"\b(?:move|push|shift|change|reschedule|put|bring|make|postpone|delay|switch)\s+(?:the|my|our)\s+(?:tutor|lecturer|teacher|leader|group|others?|clinic|dentist|advisor)\b", Loose);

    private static readonly Regex
        FxAlso = new(@"^\s*(?:(?:oh|ok(?:ay)?|right|嗯|对了|哦|啊)[,，\s]+)*(?:and(?:\s+(?:then|also|again))?\b|also\b|plus\b|还有|以及|另外|再加上?|加上)[,，\s]*", Loose),
        FxTooBehind = new(@"[,，\s]*(?:\b(?:too|as\s+well|also|again|please|pls)\b|也是?|[吧啊哦呢的])[\s.。!！]*$", Loose);

    /// <summary>"gym on Monday at 6pm", then "and on Wednesday at 7pm", 「还有下周三晚上七点」 (12-25): once more the thing put down just now; the first card had been changed to the second day.</summary>
    private string? AlsoThen(string message, FocusThing it, bool english)
    {
        if (it.Task || message.Length > 70 || _lastMade is not var (_, putAt) || _turnNo - putAt > 2 || _listedTurn > putAt || AsksByForm(message) || message.TrimEnd().EndsWith('?') || message.TrimEnd().EndsWith('？')
            || ChangeAsked.IsMatch(message) || OmNot.IsMatch(message) || FxAlso.Match(message) is not { Success: true } also) return null;
        var rest = FxTooBehind.Replace(message[also.Length..], string.Empty).Trim();
        if (!OmWhole(rest) || !OmNameless(rest)) return null;
        _frame = null;
        return english ? $"{it.Name} {rest}" : rest + it.Name;
    }

    private static readonly Regex FxMayWe = new(@"^\s*(?:(?:so|ok(?:ay)?|then|hey|hm+)[,\s]+)*(?:(?:can|could|shall|may)\s+(?:we|you|I)\s+(?:(?:please|maybe|just)\s+)*(?:do|make\s+it|have\s+it|say|go\s+(?:for|with))\s+|(?:what|how)\s+about\s+)|^\s*(?:那|要不)?(?:能不能|可不可以|可以|能|要不要)(?:帮我)?(?=改|换|挪)", Loose);

    private static readonly Regex
        FxNotThenZh = new(@"^(?:他们?|她们?|对方|老师|助教|组长|导师|人家|那边|大家|小[\u4e00-\u9fff]|阿[\u4e00-\u9fff]|我们?|咱们?)?(?:这|那)?(?:天|时候)?(?:又|也|都|刚好|正好|好像|突然|临时)*(?:不行|不方便|不可以|不合适|没空|没时间|有事|有课|有安排|有约|要?(?:上课|上班|加班|考试|开会)|来不了|去不了|到不了|不在|很?忙|满了|约满了?|订满了?|走不开|抽不开身|赶不上|来不及|(?:有点|太|实在太?|也?太)?(?:早|晚|赶|急|挤|仓促)|(?:时间)?(?:冲突|撞|撞课|撞上|重)(?:了|的)?)(?:了|啊|呀|哦|的)*$", Loose),
        FxNotThenEn = new(@"^(?:(?:(?:but|oh|sorry|actually|because|cos|cuz|since)\s+)*(?:(?:she|he|they|we|I|the\s+\w+|my\s+\w+|[A-Z][a-z]+)(?:['’]?(?:s|re|m))?\s+)?(?:(?:is|are|am|was|will\s+be|has|have|got|just)\s+)*(?:can['’]?t|cannot|can\s+not|not\s+(?:able\s+to|free|available|around|in)|busy|unavailable|away|out|off|working|(?:has|have|had|got)?\s*(?:class|work|something(?:\s+on)?|an?\s+\w+)|(?:fully\s+)?booked)(?:\s+(?:make\s+it|come|do\s+it|do|go|then|that\s+day))?"
            + @"|(?:(?:that|it|this)\s+)?(?:(?:does\s?n['’]?t|does\s+not|do\s+not|do\s?n['’]?t|won['’]?t|will\s+not|not)\s+(?:really\s+)?(?:work(?:ing)?|suit|fit|good|possible|ok(?:ay)?|great|ideal)|is\s*(?:n['’]?t|\s+not)?\s*(?:no\s+good|bad|full|not\s+good|too\s+\w+|good|possible|ok(?:ay)?)|no\s+good|cannot|can['’]?t)(?:\s+(?:work|do))?(?:\s+(?:for|with)\s+(?:me|us|him|her|them|everyone|(?:the\s+|my\s+)?\w+))?)(?:\s+(?:lah|la|anymore|sorry|though))*$", Loose),
        FxNotThenApart = new("(?<not>不行|没空|没时间|有事|不方便|来不了|去不了|有课)(?=(?:那就?|就|还是|要不|不如)?(?:改|换|挪))", Loose);

    /// <summary>「他周五没空」, "she's busy on Friday", "Friday doesn't work for her" of a dinner on a Friday (12-25): the clause names the day or the hour it stands on, and says that it cannot be then.</summary>
    private bool NotOnItsDay(string clause, FocusThing it, bool english)
    {
        if (clause.Length > (english ? 60 : 18)) return false;
        var today = FrameClock().Date;
        var said = ImageEvents.DatesIn(RelativeDates.SpelledOut(clause, today), today).ToList();
        if (said.Any(d => d.Date.Date != it.Day.Date && !(WeekdayAlone.IsMatch(d.Text.Trim()) && d.Date.DayOfWeek == it.Day.DayOfWeek))) return false;
        if (english && Regex.IsMatch(clause, @"^\s*\d")) clause = "at " + clause.TrimStart();   // "7 doesn't work for him"
        var hours = HourSaid.Matches(said.Count == 0 ? clause : IntentFrame.WithoutDatesAndTimes(clause)).Select(h => h.Value.Trim()).Concat(IntentFrame.AllTimes(clause).Select(t => t.Text)).ToList();
        var its = it.Start?.ToString("HH:mm", CultureInfo.InvariantCulture);
        bool ThatHour(string h) => IntentFrame.AllTimes(h).Any(t => t.Start == its) || IntentFrame.LikeBefore(english ? "at " + Regex.Replace(h, @"^at\s+", string.Empty, Loose) : h, its!, english)?.Start == its;
        if (said.Count == 0 && hours.Count == 0 || hours.Count > 0 && (its is null || !hours.Any(ThatHour))) return false;
        var rest = Regex.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(clause, today)), " "), @"\b(?:on|at|this|next|the)\s*(?=$|\s)|(?:上午|下午|早上|晚上|中午)|下个?(?=$|\s)", " ", Loose);
        rest = Regex.Replace(rest, english ? @"\s{2,}" : @"\s+", english ? " " : string.Empty).Trim(' ', '，', ',', '.', '!');
        return (english ? FxNotThenEn : FxNotThenZh).IsMatch(rest);
    }

    /// <summary>The clause only says why or who asked: 「他晚点才到」, "she can only do 1pm" has more. 「去看电影，下午两点」 begins with a thing of its own.</summary>
    private bool OnlyWhy(string clause, bool english) => clause.Length <= (english ? 50 : 14) && !SaysDay(clause) && !HourSaid.IsMatch(clause) && ShiftSaid(clause) is null && !FxStays.IsMatch(clause) && !PutDown.IsMatch(clause)
        && ((english ? FxWhyEn : FxWhyZh).IsMatch(clause) || !(english ? FxBesideEn : FxBesideZh).Replace(clause, " ").Any(char.IsLetterOrDigit));

    private static readonly Regex
        FxWhyZh = new(@"^(?:(?:他们?|她们?|对方|老师|助教|组长|导师|人家|那边|大家|小[\u4e00-\u9fff]|阿[\u4e00-\u9fff]|我们?|咱们?)[^，,]{0,6}?(?:才到|才来|来不了|到不了|去不了|没空|有事|有课|不方便|不在|赶不上|来不及|赶不到|堵车|堵在路上|晚到|迟到|要晚|会晚|不行|起不来|不舒服|累了?|忙|加班)[^，,]{0,3}|算了|不行|不好|哎呀?|(?:有点|太|好|真)?(?:早|晚|赶|挤|累|远|热|困|冷|忙|烦)了?|来不及了?|赶不上了?|起不来|临时有事|有事|没空|时间不够|没时间|(?:早|晚)点(?:也)?(?:没关系|没事|可以|都行)|没关系|没事|都行|也行|无所谓|不舒服|没心情|懒得去|感冒了?|(?:要|会|好像要)?下(?:大)?雨了?|堵车了?|刚(?:刚|才)?(?:收到)?(?:通知|说)(?:的|了)?)$", Loose),
        FxWhyEn = new(@"^(?:(?:she|he|they|we|I|the\s+\w+|my\s+\w+)(?:['’]?(?:s|re|m|ll|d))?\s+(?:(?:is|are|am|was|will|can|can['’]?t|cannot|can\s+not|won['’]?t|has|have|had|got|need|needs|gets?|comes?|coming|running|stuck|only|just|not|really)\s+)*(?:be\s+)?(?:late|early|busy|free|tired|sick|stuck|there|here|coming|make\s+it|in\s+(?:class|a\s+meeting|traffic)|class|something\s+on|work|lazy|not\s+free)(?:\s+(?:today|now|then|already|lah))?"
            + @"|(?:it['’]?s\s+)?(?:going\s+to\s+|gonna\s+)?(?:rain|raining|snowing|storm)|(?:it['’]?s\s+)?(?:too|so|very|quite|a\s+bit)\s+(?:early|late|tired|far|rushed|hot|cold|lazy|sick)|(?:I\s+)?(?:do\s?n['’]?t|not|dun)\s+(?:really\s+)?(?:feel\s+like|in\s+the\s+mood)(?:\s+(?:it|going|for\s+it))?|(?:I['’]?m\s+)?(?:tired|sick|lazy|not\s+feeling\s+well|no\s+mood|running\s+late|stuck\s+in\s+traffic)|no\s+time|change\s+of\s+plans?)$", Loose);

    private static readonly Regex FxBitLater = new(@"(?:再|稍微?|稍|更)?(?:早|晚)(?:一点儿?|点儿?)(?![钟半整\d一二三四五六七八九十])(?=\s*(?:$|[，,。!！吧呢才到来再行好]))|\b(?:a\s+)?(?:(?:little|bit)\s+)+(?:later|earlier)\b(?!\s+(?:than|at|on))", Loose);

    private static readonly Regex ShiftWords = new(@"(?:往|向)?(?:后|前)?(?:推迟|推|挪|移|延后|延|调|顺延|提前|提早|晚|早)(?:个)?\s*(?:了)?\s*(?:\d{1,3}|[一二两三四五六七八九十半]+)\s*(?:个)?(?:半)?\s*(?:小时|钟头|分钟|刻钟|天|周|星期|礼拜)(?:半)?"
        + @"|\b(?:(?:push|move|shift|bring|make|put)\s+(?:it|that|this)?\s*)?(?:back|forward|up)?\s*(?:by\s+)?(?:an?|half\s+an|one|two|three|four|five|\d{1,3})\s*(?:and\s+a\s+half\s+)?(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\s*(?:later|earlier|back|forward)?\b", Loose);

    /// <summary>The words of the shift alone: 「往后推半小时」, "back by half an hour", "two hours earlier".</summary>
    private static string ShiftOnly(string core)
    {
        var said = Regex.Replace(core, @"^\W*(?:(?:把|将)?(?:它|这个|那个|时间)?|(?:(?:please|can\s+you|just)\s+)*(?:push|move|shift|bring|make|put)\s+(?:it|that|this)\s+)", string.Empty, Loose);
        return Regex.Replace(said, @"(?:[吧了啦呀啊]|\s+(?:please|lah|pls))+[。.!！\s]*$", string.Empty, Loose).Trim(' ', '，', ',', '。', '.');
    }

    // a new thing beside it ---------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        FxDoneFirstZh = new(@"^(?<lead>[^，,。；;？?]{2,16}?(?:完|完了|结束|散场|下课|没空|有空|有课|没课|有事|没事|很忙|忙|不忙|休息|放假|在家|(?:看|上|开|考|打|吃|做|写|忙|跑|练|见|办|买|取|送|接|喝|弄|交|洗|剪|量|领|拿)完[^，,。；;？?]{1,8}?)(?:以后|之后|后|了|呢)?)[，,\s]+(?:然后|再|就|我)*(?<rest>.{4,60})$", Loose),
        // ("free yoga class on Sunday at 8am" is a class: only a comma ends "free on Sunday")
        FxDoneFirstEn = new(@"^(?<lead>(?:I['’]?m\s+|I\s+am\s+)?(?:busy|free|not\s+free|off|out|in\s+class)\s+[^,.;?!]{3,30}(?=,|\s+(?:but|so|then)\b)|after\s+(?:the\s+|my\s+|seeing\s+the\s+)?[^,.;?!]{3,30}?)[,\s]+(?:but\s+|then\s+|so\s+)?(?<rest>.{4,80})$", Loose);

    /// <summary>「明天看完牙医，下午两点陪小安去取快递」, 「明天上午没空，下午三点一刻去打印店」: the day in front holds for what comes behind it; the clause in front is no thing to put down.</summary>
    private string DayInFront(string message, bool english)
    {
        if (message.Length > 100 || AsksByForm(message) || (english ? FxDoneFirstEn : FxDoneFirstZh).Match(message) is not { Success: true } m) return message;
        var (today, lead, rest) = (FrameClock().Date, m.Groups["lead"].Value, m.Groups["rest"].Value);
        // 「明天很忙，下午三点之前都没空」 only tells when there is time
        if (FxTimeOnly.IsMatch(rest) || ImageEvents.DatesIn(RelativeDates.SpelledOut(lead, today), today).Select(d => d.Date.Date).Distinct().ToList() is not [var day] || HourSaid.IsMatch(lead) || SaysDay(rest) || !HourSaid.IsMatch((english ? "at " : string.Empty) + rest)
            || ChangeAsked.IsMatch(message) || AsksToDelete(message) || ContentOf(Regex.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(rest), " "), @"\b(?:at|on|in|to|the)\b", " ", Loose)).Length < 2) return message;
        rest = FxAgainThen.Replace(rest, string.Empty);
        return english ? $"{rest.TrimEnd(' ', '.', '!')} on {DayText(day, true)}" : DayText(day, false) + rest;
    }

    private static readonly Regex FxTimeOnly = new(@"(?:没空|有空|没时间|有时间|没课|有课|没事|有事|[都很]忙|不在(?:家|学校)?|休息|方便|可以|不?行)[了吧的啊哦。！!\s]*$|\b(?:busy|free|off|out|available|not\s+free)[.!\s]*$", Loose);

    private static readonly Regex FxAgainThen = new("(?<=[点分半钟刻整0-9])\\s*(?:再|就)(?=[去来到约跟和做写买取拿看打吃开])", Loose);

    private const string FxLong = @"(?:(?<n>半|[一两二三四五]|\d{1,3})\s*个?(?<half>半)?\s*(?<u>小时|钟头|分钟|刻钟))";

    private static readonly Regex
        FxBehindZh = new(@"^(?:(?:然后|那)[，,\s]*)?(?:等)?(?<x>[^，,。；;？?]{0,10}?)(?:(?<![没不])(?:办完|弄完|忙完|搞完|做完|写完|看完|吃完|喝完|开完|上完|考完|打完|逛完|聊完|练完|买完|取完|拿完|跑完|完了|完事|结束|散场?|散会|下课|(?:开|上|考|看|吃|打|见|忙)完(?:会|课|试|饭|早饭|午饭|晚饭|电影|球|面))(?:了)?(?:以后|之后|后(?!天)|(?=[，,\s])|(?=再?(?:过|隔)[半一两二三四五\d]))|(?<=^|那|在)(?:之后|以后)(?=[，,\s]))(?:[，,\s]*(?:再)?(?:过|隔|等)" + FxLong
            + @"(?:以后|之后|后)?|[，,\s]*" + FxLong + @"(?=\s*(?:以后|之后|后|去|到|再|就|我)))?[，,\s]*(?<rest>.{3,60})$|^(?:然后|那)?(?:会|课|饭|考|赛)后[，,\s]*(?<rest>.{3,60})$", Loose),
        FxBehindEn = new(@"^(?:(?:and|ok(?:ay)?|so|then)[,\s]+)*(?:(?<off>half\s+an\s+hour|an\s+hour(?:\s+and\s+a\s+half)?|(?:\d{1,3}|one|two|three|ten|fifteen|thirty)\s*(?:minutes?|mins?|hours?|hrs?))\s+(?:after(?:wards)?(?:\s+(?:that|it|this))?|later)|(?:right\s+|straight\s+)?after\s+(?:that|it|this)|once\s+(?:that|it)(?:['’]?s|\s+is)\s+(?:over|done|finished))[,\s]+(?<rest>.{3,80})$", Loose),
        FxTailAdd = new(@"[，,\s]+(?:帮我)?(?:记一?下|加上|加一?下|记上|加进(?:日历|去)|放进日历|安排上)[吧啊呀。！!\s]*$|[,\s]+(?:(?:and\s+)?(?:please\s+)?(?:add|put|note)\s+(?:it|that|this)(?:\s+(?:in(?:to)?|to|down|on)(?:\s+(?:the|my)\s+calendar)?)?(?:\s+(?:please|pls))?|pls\s+add|please\s+add)[.!\s]*$", Loose),
        FxSameDay = new(@"(?:^|(?<=[，,\s]))(?:(?<back>前一天|头一天|前一晚(?:上)?)|(?:交|截止|到期|考试?|开会|上课|要交)的?那一?天|当天|同一天|同日)(?!同一?个?时间)|\b(?:on\s+)?(?:the\s+)?(?:(?<back>(?<half>day|evening|night|morning|afternoon)\s+before)(?!\s+(?:the|my|our|that|this|a|an|tomorrow|yesterday|christmas|new|\w+day|\d))|same\s+day|day\s+(?:it['’]?s|it\s+is)\s+due)\b", Loose);

    private static readonly Regex FxDueDay = new(@"(?:交|截止|到期|要交)的?那一?天|\bday\s+(?:it['’]?s|it\s+is)\s+due\b", Loose);

    /// <summary>The task the conversation was about last: 「交的那天」 is its last day, also when an entry was put down in between.</summary>
    private FocusThing? _taskSpoken;

    private static TimeSpan? FxSpan(Match m, bool english)
    {
        if (english)
        {
            if (m.Groups["off"] is not { Success: true } off) return null;
            var said = off.Value.ToLowerInvariant();
            if (said.StartsWith("half", StringComparison.Ordinal)) return TimeSpan.FromMinutes(30);
            if (said.StartsWith("an hour", StringComparison.Ordinal)) return TimeSpan.FromMinutes(said.Contains("half", StringComparison.Ordinal) ? 90 : 60);
            var word = Regex.Match(said, @"^\w+?(?=\s|\d*\s*(?:m|h))|^\d+").Value;
            var n = int.TryParse(Regex.Match(said, @"^\d+").Value, out var digits) ? digits : word is "ten" ? 10 : word is "fifteen" ? 15 : word is "thirty" ? 30 : (int)EnglishNumber(word);
            return n <= 0 ? null : said.Contains('h', StringComparison.Ordinal) && Regex.IsMatch(said, @"h(?:ou)?rs?\b") ? TimeSpan.FromHours(n) : TimeSpan.FromMinutes(n);
        }

        if (m.Groups["n"] is not { Success: true } many) return null;
        var count = many.Value == "半" ? 0.5 : int.TryParse(many.Value, out var d) ? d : SpokenTimes.NumberIn(many.Value) ?? 0;
        if (m.Groups["half"].Success) count += 0.5;
        return count <= 0 ? null : m.Groups["u"].Value switch { "分钟" => TimeSpan.FromMinutes(count), "刻钟" => TimeSpan.FromMinutes(15 * count), _ => TimeSpan.FromHours(count) };
    }

    /// <summary>「散了以后，晚上九点半去接小林」, 「结束后再过一个小时我要去银行」, "half an hour after that I'm meeting Tess"; 「前一天晚上八点…」, "same day at 5pm …": the day, and with a length the hour, of the thing spoken of.</summary>
    private async Task<string> BesideItAsync(string message, FocusThing it, bool english, CancellationToken ct)
    {
        var today = FrameClock().Date;
        if (SaysDay(message) || it.Day < today) return message;
        if ((english ? FxBehindEn : FxBehindZh).Match(message) is { Success: true } m && m.Groups["rest"].Value.Trim() is var rest && (it.Start is not null || m.Groups["x"].Length > 0))
        {
            // 「羽毛球打完以后…」: the one that is named
            var from = m.Groups["x"].Value.Trim() is { Length: > 1 } x && NamedIn(x, it.Name, strict: false) == 0
                ? (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && NamedIn(x, a.Title, strict: false) > 0).ToList() is [var other, ..] ? await StandsNowAsync(other.Title, other.Day, _turnNo, ct).ConfigureAwait(false) ?? it : it : it;
            var asked = FxTailAdd.Replace(rest, string.Empty);
            var hour = HourSaid.IsMatch((english ? "at " : string.Empty) + asked) || BareHourIn(asked) is not null;
            if (from.Task || ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(asked), " ")).Length < 2) return message;
            if (hour)
            {
                if ((from.End ?? from.Start) is { } end) asked = WithHalfAfter(asked, end, english);
                _frame = null;
                return english ? $"{asked.TrimEnd(' ', '.', '!')} on {DayText(from.Day, true)}" : DayText(from.Day, false) + FxAgainThen.Replace(asked, string.Empty);
            }

            if (FxSpan(m, english) is { } gap && (from.End ?? from.Start?.AddHours(1)) is { } over && over.ToTimeSpan() + gap is var then && then < TimeSpan.FromHours(24))
            {
                _frame = null;
                var at = Plainly(TimeOnly.FromTimeSpan(then), english);
                asked = Regex.Replace(asked, @"^(?:我们?|咱们?)?(?:再|就|还)?(?:要|得|想)?(?=[去来到约跟和做写买取拿看打吃开])", string.Empty, Loose);
                return english ? $"{asked.TrimEnd(' ', '.', '!')} on {DayText(from.Day, true)} at {at}" : DayText(from.Day, false) + at + asked;
            }
        }

        if (!it.Task && FxDueDay.IsMatch(message) && _taskSpoken is { } due && _turnNo - due.Turn <= 5) it = due;
        if (FxSameDay.Match(message) is { Success: true } beside && (HourSaid.IsMatch(message) || BareHourIn(message) is not null))
        {
            var day = it.Day.AddDays(beside.Groups["back"].Success ? -1 : 0);
            if (day < today) return message;
            var (half, says) = (beside.Groups["half"].Value.ToLowerInvariant(), IntentFrame.SaysHalfOfDay(message.Remove(beside.Index, beside.Length)));
            var part = says ? string.Empty : half is "evening" or "morning" or "afternoon" ? $" in the {half}" : half == "night" ? " at night" : beside.Value.StartsWith("前一晚", StringComparison.Ordinal) ? "晚上" : string.Empty;
            _frame = null;
            return FxTailAdd.Replace(message[..beside.Index] + (english ? "on " : string.Empty) + DayText(day, english) + part + message[(beside.Index + beside.Length)..], string.Empty);
        }

        return message;
    }

    private static readonly Regex
        FxItsNameZh = new(@"(?<v>写|做|复习|准备|弄|改|看|练|背|预习|赶|搞|完成|填|读)(?:完)?(?:它|这个|那个)(?=$|[，,。！!\s])", Loose),
        FxItsNameEn = new(@"(?:\bto\s+|(?<=^|[,;]\s*|\b(?:and|[ap]m)\s+))(?<v>work\s+on|print|submit|hand\s+in|check|fill|do|finish|write|prepare(?:\s+for)?|revise(?:\s+for)?|study(?:\s+for)?|read|practi[sc]e|complete|start|edit)\s+(?:it|that|this)(?<p>\s+(?:in|up|out|off))?\b", Loose),
        FxSameThing = new(@"[，,\s]*\bfor\s+(?:the\s+same(?:\s+thing)?|it|that)\b", Loose),
        FxLeave = new(@"(?:再|也|给我|帮我)*(?:留|空|腾|留出|空出|腾出)(?:出)?(?<len>(?:半|[一两二三四五]|\d{1,3})\s*个?半?\s*(?:小时|钟头|分钟|刻钟))(?:的?时间)?(?:来|去|给)?", Loose),
        FxTakesVerb = new(@"^(?:要)?(?:交|写|做|复习|准备|完成|提交)(?=.{2,})|^(?:hand\s+in|submit|do|finish|write)\s+(?:the\s+)?", Loose);

    /// <summary>"…to fill it in", 「…留一个小时写它」, "…for the same thing": its name stands for "it"; time that is kept for nothing named is kept for it.</summary>
    private string NamedAsIt(string message, FocusThing it, bool english)
    {
        if (!SaysWhen(message) && BareHourIn(message) is null) return message;
        var name = FxTakesVerb.Replace(it.Name, string.Empty);
        if (!english)
        {
            var kept = FxLeave.Match(message);
            var named = FxItsNameZh.Match(message);
            if (!kept.Success && !named.Success) return message;
            var length = kept.Success ? kept.Groups["len"].Value : null;
            var said = kept.Success ? message.Remove(kept.Index, kept.Length) : message;
            if (FxItsNameZh.Match(said) is { Success: true } itself) said = said[..itself.Index] + itself.Groups["v"].Value + name + said[(itself.Index + itself.Length)..];
            // 「怕写不完，交的那天早上八点再留一个小时」: the reason in front is left out, and nothing else is named
            var clauses = said.Split('，', ',').Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
            if (clauses.Count > 1 && !SaysWhen(clauses[0]) && clauses.Skip(1).Any(SaysWhen)) clauses.RemoveAt(0);
            said = string.Join("，", clauses).TrimEnd('。', '！', '!', ' ');
            if (ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(said), " ")).Length < 2) said += it.Name;
            return length is null ? said : $"{said}，{length}";
        }

        if (FxSameThing.Match(message) is { Success: true } same)
        {
            var rest = Regex.Replace(message.Remove(same.Index, same.Length), @"^\s*(?:(?:and|also|then)[,\s]+)+", string.Empty, Loose).Trim(' ', ',', '.', '!');
            return ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(rest), " ")).Length > 2 ? message : $"{it.Name}, {rest}";
        }

        if (FxItsNameEn.Match(message) is not { Success: true } to) return message;
        var verb = to.Groups["v"].Value + to.Groups["p"].Value;
        var when = Regex.Replace(message.Remove(to.Index, to.Length), @"\b(?:block|keep|reserve|set\s+aside|leave|book)\b(?:\s+(?:off|out))?", string.Empty, Loose);
        when = Regex.Replace(when, @"^\s*(?:(?:and|also|then)[,\s]+)+", string.Empty, Loose).Trim(' ', ',', '.', '!');
        return ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(when), " ")).Length > 2 ? message : $"{verb} the {name} {when}";
    }

    private static readonly Regex
        FxAgainZh = new(@"再(?:约|来|打|开|上|去|练|踢|跑|加|排|订|安排)一?[场次个节回]?|(?:也|又)(?:约|来|打|开|上|去|练|踢|跑|加|排|订|安排)一?[场次个节回]|(?:也|同样)(?:是|一样|同样|照旧|这样)(?:安排)?(?=[吧。！!\s]*$)", Loose),
        FxAgainEn = new(@"\b(?:(?:book|add|put|schedule|do|have|plan)\s+)?(?:another(?:\s+(?:one|session|round))?|one\s+more(?:\s+(?:time|session|round))?)\b|^\s*(?:and\s+|then\s+)?(?:again|(?:the\s+)?same(?!\s+(?:time|hour|day|date|place|room|for|with|as)\b)(?:\s+(?:thing|again))?)\b", Loose),
        FxSameHour = new(@"[，,\s]*(?:(?:和|跟|像)?(?:上一?次|上回|这次|刚才|之前|原来)(?:的)?(?:时间)?(?:是)?(?:一样|同样|相同|同一?个?)的?(?:时间|钟点)?|(?:时间|钟点)(?:也)?(?:一样|相同|不变|照旧)|(?:还是|也是|也|在|就)?(?:同一?个?时间|一样的时间|老时间|[那这]个(?:时间|钟点|点)))|[,\s]*\b(?:at\s+)?(?:the\s+)?same\s+(?:time|hour)(?:\s+(?:as\s+(?:the\s+)?(?:last\s+(?:time|one)|before|that|then)|again))?\b", Loose),
        FxNextWeek = new(@"(?<!下)下(?:个)?(?:周|星期|礼拜)(?:的?同一天)?(?![一二三四五六日天\d])|\bnext\s+week\b", Loose),
        FxInTwoWeeks = new(@"下下(?:个)?(?:周|星期|礼拜)(?:的?同一天)?(?![一二三四五六日天\d])|\b(?:in\s+)?the\s+week\s+after\s+next\b", Loose),
        FxFromIt = new(@"\b(?:on\s+)?(?:the\s+)?(?:(?<wd>(?:mon|tues|wednes|thurs|fri|satur|sun)day)|(?<w>week)|(?:one|a)\s+(?<w>week)|(?<d>day))\s+after(?:\s+that)?\b|\b(?:one|a)\s+week\s+(?:later|on)\b|(?:再)?(?:下一?周|过一周|过一?个?(?:星期|礼拜))(?:的?同一天)?(?![一二三四五六日天\d])", Loose);

    /// <summary>「下周二再约一场，和上次一样的时间」, "book another one next Monday, same time as last time", "and again one week after that, same time": the same thing on another day.</summary>
    private string AgainLikeIt(string message, FocusThing it, bool english)
    {
        if (message.Length > 90 || it.Task) return message;
        var today = FrameClock().Date;
        if ((english ? FxAgainEn : FxAgainZh).Match(message) is not { Success: true } again)
        {
            // 「周二同一时间去游泳」, "swimming on Tuesday same time": another thing at the hours of this one
            // (「同一时间」 itself reads as one o'clock: 一时)
            if (FxSameHour.Match(message) is not { Success: true } hours || it.Start is not { } starts || message.Remove(hours.Index, hours.Length) is var other && HourSaid.IsMatch(other)) return message;
            var thing = ContentOf(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(other, today)));
            if (!SaysDay(other) || ChangeAsked.IsMatch(other) || MovedSaid.IsMatch(other) || (english ? FxBesideEn : FxBesideZh).Replace(thing, " ").Count(char.IsLetterOrDigit) < 2 || NamedIn(thing, it.Name, strict: false) > 0) return message;
            var until = it.End is { } over && over > starts ? (english ? " to " : "到") + Plainly(over, english) : string.Empty;
            _frame = null;
            return english ? $"{other.Trim(' ', ',', '.', '!')} at {Plainly(starts, true)}{until}" : message[..hours.Index] + Plainly(starts, false) + until + message[(hours.Index + hours.Length)..];
        }

        var rest = message.Remove(again.Index, again.Length).Insert(again.Index, " ");
        var same = FxSameHour.IsMatch(rest);
        rest = FxSameHour.Replace(rest, " ");
        DateTime? day = null;
        // 「下下周同一时间再来一次」: that week, on the same day of the week
        if (FxInTwoWeeks.Match(rest) is { Success: true } two)
        {
            (day, rest) = (today.AddDays(14 - ((int)today.DayOfWeek + 6) % 7 + ((int)it.Day.DayOfWeek + 6) % 7), rest.Remove(two.Index, two.Length));
        }
        else if (FxFromIt.Match(rest) is { Success: true } from && !(from.Groups["wd"].Success && !from.Value.Contains("after", StringComparison.OrdinalIgnoreCase)))
        {
            var next = it.Day.AddDays(from.Groups["d"].Success ? 1 : 7);
            if (from.Groups["wd"] is { Success: true } wd && Enum.TryParse<DayOfWeek>(wd.Value, true, out var dow)) for (next = it.Day.AddDays(1); next.DayOfWeek != dow; next = next.AddDays(1)) { }
            (day, rest) = (next, rest.Remove(from.Index, from.Length));
        }

        var plain = RelativeDates.SpelledOut(rest, today);
        if (day is null && ImageEvents.DatesIn(plain, today).Select(d => d.Date.Date).Distinct().ToList() is [var on]) day = on;
        if (day is not { } then || then < today) return message;
        var hour = HourSaid.Match((english ? " at " : string.Empty) + plain) is { Success: true } said ? said.Value.Trim() : null;
        if (hour is null && it.Start is null) return message;
        // more in it than the day and the hour: a thing of its own
        var left = ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(plain), " "));
        left = Regex.Replace(left, @"我们?|咱们?|帮我|请|也|再|吧|一下|了|的|\b(?:and|also|please|pls|on|at|for|me|the|then|too)\b|[\s\p{P}]", string.Empty, Loose);
        if (left.Length > 0 && (NamedIn(left, it.Name, strict: false) == 0 || hour is null && !same)) return message;
        _frame = null;
        var length = it is { Start: { } a, End: { } b } && b > a ? b - a : TimeSpan.FromHours(1);
        var words = hour is not null && !same ? hour : Plainly(it.Start!.Value, english) + (length == TimeSpan.FromHours(1) ? string.Empty : (english ? " to " : "到") + Plainly(it.Start!.Value.Add(length), english));
        return english ? $"{it.Name} on {DayText(then, true)} {(words.StartsWith("at", StringComparison.OrdinalIgnoreCase) ? words : "at " + words)}" : $"{DayText(then, false)}{words}{it.Name}";
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: the student does it by hand.</summary>
    public static string T245() => PromptLanguage.A("好。", "OK.", "Baik.");

    /// <summary>12-25: which day a date is, counted by the program.</summary>
    public static string T246(string said, DateTime day, bool year) => PromptLanguage.A(
        $"{said}是 {(year ? day.Year + "年" : string.Empty)}{Day(day)}。",
        $"{said} is {day.ToString(year ? "dddd, d MMMM yyyy" : "dddd, d MMMM", CultureInfo.InvariantCulture)} ({Day(day)}).",
        $"{said} ialah {Day(day)}{(year ? " " + day.Year : string.Empty)}.");

    /// <summary>12-26: whether a date is a weekend, or the day of the week that was asked; T246 stands behind it.</summary>
    public static string T341(bool holds) => holds ? PromptLanguage.A("是，", "Yes. ", "Ya. ") : PromptLanguage.A("不是，", "No. ", "Tidak. ");

    /// <summary>12-25: 「我周五下午两点以后有空」: no entry; what stands on that day comes behind.</summary>
    public static string T251() => PromptLanguage.A("知道了，这句没有记成安排。", "OK, nothing was put down for this. ", "Baik, tiada apa-apa dicatat untuk ini. ");

    /// <summary>12-25: 「把它往后推一个小时」 after a list of several: which of them "it" is.</summary>
    public static string T253(int n) => PromptLanguage.A($"刚才说到的有 {n} 条，是哪一条？", $"I just named {n} of them. Which one do you mean?", $"Saya baru menyebut {n} perkara. Yang mana satu?");

    /// <summary>12-25: 「把周一那个往后推一个小时」 with several on that day: 「找到 2 条「周一」」 was said.</summary>
    public static string T254(DateTime day, int n) => PromptLanguage.A($"{Day(day)}有 {n} 条，要改哪一条？", $"There are {n} on {Day(day)}. Which of them should change?", $"Ada {n} entri pada {Day(day)}. Yang mana satu perlu diubah?");

    /// <summary>12-25: 「周日要是下雨我就不出门了」: nothing follows from it yet; what stands on that day comes behind.</summary>
    public static string T247() => PromptLanguage.A("先不改。", "Nothing was changed. ", "Tiada apa-apa diubah. ");
}
