using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 22, R19: a button under an answer; pressing it sends <see cref="Id"/> back, the bubble shows <see cref="Label"/>.</summary>
public sealed record ChatAction(string Label, string Id);

/// <summary>Design 22, R8: the request being put together across turns (memory only, one per conversation).</summary>
public sealed class OpenFrame
{
    public required int Id { get; init; }
    public required string Source { get; init; }   // typed / image / text
    public List<ImageEventCandidate> Candidates { get; init; } = [];
    public string Title { get; set; } = string.Empty;
    public DateTime? Date { get; set; }
    public string? DateWords { get; set; }
    public string? Start { get; set; }
    public string? End { get; set; }
    public bool EndAssumed { get; set; }
    public string? TimeWords { get; set; }
    public string? Place { get; set; }
    public bool AllDay { get; set; }
    public bool PastAccepted { get; set; }
    public bool YearAsked { get; set; }   // 22a D3 (C02): T30 was answered for this date
    public DateClash? Clash { get; set; }
    public string? EndWords { get; set; }   // 22a K4 (C03): only an end was said ("到五点"), waiting for the start (T25)
    public bool Backwards { get; set; }   // 22a K5 (C03): the end is not after the start and says no next day, waiting for T26
    public string? KeptOver { get; set; }   // 待定 607 (C05): a kept or said length that runs past midnight: where it would end ("00:30")
    public string? Overnight { get; set; }   // 22a K5 (C03): the said end on the next day ("02:00"); the card ends at 23:59   // 22a D4 (C02): the written date and its weekday disagree, waiting for T10
    public string Waiting { get; set; } = "none";  // none / title / date / time / which / conflict / past / passed / mismatch / ampm / backwards / due
    public List<string> StagedIds { get; } = [];
    public HashSet<int> StagedPicks { get; } = [];   // design 22a, M11: the candidates (0-based) already put under To confirm
    public int Idle { get; set; }
    public DateTime LastUsed { get; set; }
    public string Language { get; init; } = "zh";
    public string Said { get; set; } = string.Empty;
    public List<(string Text, DateTime Date)> DateOptions { get; set; } = [];
    public List<(string Text, string Start, string End, bool EndAssumed)> TimeOptions { get; set; } = [];
    public PendingRevision? PendingChange { get; set; }   // 22a (a') (line F 12-10 17:20): a change waiting for "which card"
    public bool Either { get; set; }   // 22a N1 (C04): the options are one or the other; no 都加（N）
    public List<(string Text, DateTime Date)> ManyDates { get; set; } = [];   // 22a N3 (C04): 都加 was pressed on these days
    public List<(string Text, string Start, string End, bool EndAssumed)> ManyTimes { get; set; } = [];   // ... or at these times
    public List<string> Queue { get; } = [];   // 22a N2 (C04): the things of the sentence still to do, one at a time (I2)
    public bool Queued { get; set; }   // 22a N2 (C04): the thing being filled came from the queue and has no card yet
    public ImageEventCandidate? Item { get; set; }   // 22a P5, P6, K2 (C06): the picture's item the frame is asking about; staged as it is
    public bool IsTask { get; set; }   // C17 (design 22, step 17): a task typed in the chat; asks for its due date and stages tasks.add
    public bool NoDue { get; set; }   // C17: 「不设截止」 was pressed or said
    public int? Guess { get; set; }   // FB-08 follow-up (Fable 12-16): the item T8 or T35 asked about (0-based); "是的" next adds it; T7 clears it
}

/// <summary>22a (a'): what a sentence changes on a card, kept while the student picks which card it is for.</summary>
public sealed record PendingRevision(string Said, DateTime? Date, string? DateWords, string? Start, string? End, bool EndAssumed, string? TimeWords,
    string? Overnight = null);

/// <summary>Design 22, 4.2: the program's sentences, in the language of the student's sentence (PromptLanguage.A).</summary>
public static class FrameMessages
{
    // design 25, S4: the dates of these sentences are AnswerDates' (R10, R11)
    public static string Day(DateTime d) => AnswerDates.Day(d);

    public static string When(DateTime d, string? start, string? end, bool allDay) => AnswerDates.When(d, start, end, allDay);

    public static string T1(string title) => PromptLanguage.A($"「{title}」是哪一天？", $"Which day is \"{title}\"?");
    public static string T2(string title, DateTime d) => PromptLanguage.A($"「{title}」，{Day(d)}。几点？没定可以先记成全天。", $"\"{title}\", {Day(d)}. What time? It can be all day for now.");
    public static string T3() => PromptLanguage.A("这件事叫什么？", "What should I call it?");
    public static string T4() => PromptLanguage.A("放进待确认了。点下面的「确认」就写进日历。", "Put under To confirm. Click Confirm below to write it.");
    public static string T31() => PromptLanguage.A("这句话里的安排有点多，请一次说一到三件。什么都没加。",
        "That is a lot at once. Give one to three items at a time. Nothing was added.");

    public static string AddAll(int n) => PromptLanguage.A($"都加（{n}）", $"Add all ({n})");

    public static string T5(int n) => PromptLanguage.A($"放进待确认 {n} 条，每条确认后才写进日历。", $"{n} items put under To confirm; each is written once confirmed.");
    public static string T6(string when) => PromptLanguage.A($"已改成 {when}，还在待确认里。", $"Changed to {when}; still waiting to be confirmed.");
    public static string T9(DateTime d) => PromptLanguage.A($"{Day(d)}已经过去了。还要加吗？", $"{Day(d)} has passed. Add it anyway?");
    // 12-16 Fable on C04 item 2: after 都加, every day that has passed in one question
    public static string T9(IReadOnlyList<DateTime> days) => days.Count == 1 ? T9(days[0]) : PromptLanguage.A(
        $"{string.Join("、", days.Select(Day))}已经过去了。还要加吗？", $"{AndList(days.Select(Day))} have passed. Add them anyway?");
    // 22a P5 (C06): the picture's own date. C06 ruling 5 (Fable 12-17): a pasted notice asks the same way and says 原文 / "The
    // text's", as its card does (review T9: pasted text is not a picture)
    public static string T10(string written, string isDay, string saidDay, string from = "typed") => from switch
    {
        "image" => PromptLanguage.A($"图里写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"The picture's {written} is a {isDay}, not a {saidDay}. Which one?"),
        "text" => PromptLanguage.A($"原文写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"The text's {written} is a {isDay}, not a {saidDay}. Which one?"),
        _ => PromptLanguage.A($"你写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"{written} is a {isDay}, not a {saidDay}. Which one?"),
    };
    // 12-17 line A (line B's 1.5B run of C04): with days to choose from, "several times" read as clock times in English; the
    // English names what the buttons are (days or times). The Chinese 几个时间 already covers both.
    public static string T11(bool days = false) => PromptLanguage.A("你说了几个时间，按哪个加？",
        days ? "You gave more than one day. Which one?" : "You gave more than one time. Which one?");
    public static string T12() => PromptLanguage.A("确认写进日历后，开始前 15 分钟会提醒你，不用再加别的。", "Once confirmed, you are reminded 15 minutes before it starts.");
    public static string T13() => PromptLanguage.A("全天的日程没有到点提醒。要提醒请告诉我几点。", "An all-day entry has no timed reminder. Tell me a time if you want one.");
    public static string T14() => PromptLanguage.A("这句话我没看懂，什么都没写入。要加日程，请说哪天、几点、什么事。", "I could not follow that; nothing was written. To add something, say the day, the time and what it is.");
    public static string T15() => PromptLanguage.A("这条已经写进日历了，要改请到日历页。", "This is already in your calendar. Change it on the Calendar page.");
    public static string T16() => PromptLanguage.A("好，没有加。", "OK, nothing was added.");
    // 12-17 Fable on V14 (b): the intent frame was not read in time; nothing was written. English without "Please" (as T31)
    public static string T60() => PromptLanguage.A("这次电脑太慢，没来得及读懂你这句话，什么都没有写入。再发一次就行。",
        "The computer was too slow to read that sentence this time, so nothing was written. Sending it again should work.");

    // C06 ruling 4 (Fable 12-17, 22a 9.3): after 都加, one line each for what was not taken as it stood, under T5
    public static string T57(int n) => PromptLanguage.A($"没写几点的 {n} 条记成全天。", $"{n} without a time: added as all-day.");

    public static string T58(IReadOnlyList<(string Title, string Start)> items)
    {
        var shown = items.Take(3).Select(i => $"{i.Title} {i.Start}").ToList();
        return PromptLanguage.A(
            $"没写上午还是下午的 {items.Count} 条，按下午记：{string.Join("，", shown)}{(items.Count > 3 ? "等" : "")}。",
            $"{items.Count} with no am or pm, taken as afternoon: {string.Join(", ", shown)}{(items.Count > 3 ? " and more" : "")}.");
    }

    public static string T59(IReadOnlyList<string> titles) => titles.Count == 1
        ? PromptLanguage.A($"「{titles[0]}」的日期和星期对不上，没有加。按它的按钮选哪一天。",
            $"The date and the weekday of \"{titles[0]}\" do not match, so it was not added. Press its button to choose the day.")
        : PromptLanguage.A($"这 {titles.Count} 条的日期和星期对不上，没有加。按各自的按钮选哪一天。",
            $"The dates and the weekdays of these {titles.Count} do not match, so they were not added. Press each one's button to choose the day.");
    // 12-16 Fable on C04 (FB-01 ②): 「不加」 or a cancel while one thing of the sentence is asked about drops that thing only (T55);
    // with 都 / 剩下 / all / the rest, all that was still to come (T56). T16 stays for when nothing went under To confirm
    public static string T55(string title) => PromptLanguage.A($"「{title}」没有加。", $"\"{title}\" was not added.");
    public static string T56(int n) => PromptLanguage.A($"剩下的没有加。待确认里还有 {n} 条。", $"The rest was not added. Still under To confirm: {n}.");
    public static string T19() => PromptLanguage.A("这条还在等你确认：点卡片上的「确认」才写进日历。", "Still waiting: click Confirm on the card to write it.");
    public static string T20(string span) => PromptLanguage.A($"「{span}」是上午还是下午？", $"Is \"{span}\" in the morning or the afternoon?");
    // 40 R29 (C05): one card waiting has its own 「忽略这一条」 below; two or more have two buttons (DropLast, DropAll)
    public static string T21(int waiting = 1) => waiting > 1
        ? PromptLanguage.A("要撤掉，点下面的按钮。", "To drop them, use the buttons below.")
        : PromptLanguage.A("要撤掉，点下面的「忽略这一条」。", "To drop it, press \"Ignore this one\" below.");
    // action buttons follow the interface language (40 Q5, 25 4.4)
    public static string DropLast(string title) => PromptLanguage.L($"忽略「{title}」", $"Ignore \"{title}\"");
    public static string DropAll(int n) => PromptLanguage.L($"全部忽略（{n}）", $"Ignore all ({n})");
    public static string T22() => PromptLanguage.A("没改成，待确认里那条没变。", "That could not be changed; the waiting item is as it was.");
    public static string T23(string span, DateTime d) => PromptLanguage.A($"日期按你说的「{span}」记成 {Day(d)}。", $"The date follows your words \"{span}\": {Day(d)}.");
    public static string T24(DateTime today, string span, DateTime d) => PromptLanguage.A($"按今天（{Day(today)}）算，「{span}」是 {Day(d)}。", $"Counting from today ({Day(today)}), \"{span}\" is {Day(d)}.");
    public static string Expired() => PromptLanguage.A("这个问题已经过期了，请重新说一遍要加什么。", "That question has expired. Say again what to add.");

    // design 22a
    public static string T7(int n) => PromptLanguage.A($"认出 {n} 条安排，要加哪条？", $"{n} items found. Which should I add?");
    // FB-08 follow-up (Fable 12-16): design 22's T8, word for word; the one item, and the student named another kind of thing
    public static string T8(string line, string span) => PromptLanguage.A($"只认出一条：{line}。你说的是「{span}」。加这一条吗？",
        $"Only one item was found: {line}. You said \"{span}\". Add it?");
    public static string T28(string old, string now) => PromptLanguage.A($"这里写的是改期：原来 {old}，改到 {now}。加哪个？", $"This moves it: from {old} to {now}. Which one?");
    // 22a D3, D4 (C02)
    public static string T30(string span, DateTime d) => PromptLanguage.A(
        $"「{span}」今年已经过去了。是说 {AnswerDates.Date(d, TurnClock.Today, "zh", true)} 吗？",
        $"\"{span}\" has passed this year. Do you mean {AnswerDates.Date(d, TurnClock.Today, "en", true)}?");
    public static string Yes() => PromptLanguage.A("是", "Yes");   // 40 R4 (C02): T30 already says the date
    public static string UseDay(DateTime d) => PromptLanguage.A($"按 {Day(d)}", $"Use {Day(d)}");
    public static string WeekdayOf(DateTime d) => PromptLanguage.A(RelativeDates.ZhWeekdays[(int)d.DayOfWeek], d.DayOfWeek.ToString());
    // 22a K4, K5, K6 (C03)
    public static string T25(string title) => PromptLanguage.A($"「{title}」几点开始？", $"What time does \"{title}\" start?");
    public static string T26(string span) => PromptLanguage.A($"「{span}」的结束比开始早。只记开始吗？", $"\"{span}\" ends before it starts. Keep only the start?");
    public static string KeepStart() => PromptLanguage.A("只记开始", "Only the start");
    // 40 R11: T44, word for word
    public static string Overnight(string end, bool interfaceLanguage = false) => (interfaceLanguage ? (Func<string, string, string>)PromptLanguage.L : PromptLanguage.A)(
        $"原话到第二天 {end}；日历一天一条，先记到 23:59。",
        $"You said until {end} the next day; one entry covers one day, so it ends at 23:59.");
    /// <summary>待定 607 (C05): a new start whose kept (or said) length runs past midnight; the card ends at 23:59 (22a K5).</summary>
    public static string KeptOvernight(string end, bool interfaceLanguage = false) => (interfaceLanguage ? (Func<string, string, string>)PromptLanguage.L : PromptLanguage.A)(
        $"算下来到第二天 {end}；日历一天一条，先记到 23:59。",
        $"That runs until {end} the next day; one entry covers one day, so it ends at 23:59.");
    /// <summary>40 R12 (C03): a start and the end said before it, as one span for T20 and T26 ("三点到五点", "3 to 5").</summary>
    public static string Span(string start, string end) => PromptLanguage.A($"{start}到{end}",
        $"{System.Text.RegularExpressions.Regex.Replace(start, @"^\s*(?:at|from)\s+", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase)} to {end}");
    public static string T9At(DateTime d, string start) => PromptLanguage.A(
        $"{AnswerDates.When(d, start, null, false)} 已经过去了。还要加吗？", $"{AnswerDates.When(d, start, null, false)} has passed. Add it anyway?");
    public static string T32(string span) => PromptLanguage.A($"提醒时间现在固定是开始前 15 分钟，改不了，所以没有按「{span}」设。", $"Reminders always come 15 minutes before the start; \"{span}\" was not set.");
    // design 22a, section 9 (line F, 12-10): only the model named an item → ask, no card; the tool loop's time notes; M11
    public static string T35(string title, string day) => PromptLanguage.A($"没完全对上。你说的是「{title} {day}」吗？", $"That did not quite match. Did you mean \"{title} {day}\"?");
    public static string T36(string span, string start, string end) => PromptLanguage.A($"时间按你说的「{span}」记成 {start}–{end}。", $"The time follows your words \"{span}\": {start}–{end}.");
    public static string T37() => PromptLanguage.A("结束时间没说，先按 1 小时。", "No end time was given, so it is one hour for now.");
    public static string T38(int n) => PromptLanguage.A($"待确认里有 {n} 张卡，要改哪一张？", $"{n} cards are waiting. Which one should change?");
    public static string T39(string title, string when) => PromptLanguage.A($"「{title}」已改成 {when}，还在待确认里。", $"\"{title}\" changed to {when}; still waiting to be confirmed.");
    public static string CardLabel(string title, string when) => $"{title} {when}";
    // 22a C1 (line F 12-10 18:20); numbered T40–T42 here because T38 and T39 were already (a')'s "which card" and "changed to"
    public static string T40(string thing) => PromptLanguage.A($"日历和待确认里都没有找到「{thing}」，所以没有改。要新加一条吗？",
        $"\"{thing}\" is not in your calendar or under To confirm, so nothing was changed. Add it as a new entry?");
    public static string T41(int n, string thing) => PromptLanguage.A($"找到 {n} 条「{thing}」，要改哪一条？", $"{n} entries match \"{thing}\". Which of them should change?");
    public static string T42(string title) => PromptLanguage.A($"「{title}」没有改成，日历没有变。要改请到日历页。",
        $"\"{title}\" was not changed; your calendar is as it was. Change it on the Calendar page.");
    // 22a S6-3 (line F 12-10 19:10)
    public static string T43() => PromptLanguage.A("这一轮没有改动日历和待确认。", "Nothing in your calendar or To confirm changed this time.");

    // C13 (design 22, 10.3): a delete is listed and led to the Calendar page; nothing is deleted
    public static string DeleteFound(int total, int shown, string what, bool named) => (named, total > shown) switch
    {
        (true, true) => PromptLanguage.A($"日历里找到 {total} 条「{what}」，先列出 {shown} 条：", $"{total} calendar entries match \"{what}\"; here are {shown} of them:"),
        (true, false) => PromptLanguage.A($"日历里找到 {total} 条「{what}」：", total == 1 ? $"1 calendar entry matches \"{what}\":" : $"{total} calendar entries match \"{what}\":"),
        (false, true) => PromptLanguage.A($"{what} 的日历里有 {total} 条，先列出 {shown} 条：", $"{what} has {total} calendar entries; here are {shown} of them:"),
        _ => PromptLanguage.A($"{what} 的日历里有 {total} 条：", total == 1 ? $"{what} has 1 calendar entry:" : $"{what} has {total} calendar entries:"),
    };

    public static string DeleteOnCalendar() => PromptLanguage.A("删除要在日历页做，我没有删任何东西。", "Deleting is done on the Calendar page. I have not deleted anything.");
    public static string DeleteNone(string what, bool named) => named
        ? PromptLanguage.A($"日历里没有找到「{what}」。删除要在日历页做，我没有删任何东西。", $"No calendar entry matches \"{what}\". Deleting is done on the Calendar page. I have not deleted anything.")
        : PromptLanguage.A($"{what} 的日历里没有日程。我没有删任何东西。", $"{what} has nothing in the calendar. I have not deleted anything.");
    public static string DeleteWaiting(string title) => PromptLanguage.A($"「{title}」还在待确认里，没有进日历。要撤掉，点卡片上的「忽略」。",
        $"\"{title}\" is still under To confirm, not in your calendar. To drop it, click Ignore on the card.");
    public static string OpenThisDay() => PromptLanguage.A("去日历页看这一天", "Open this day in the calendar");
    public static string OpenDay(DateTime d) => PromptLanguage.A($"去日历页看 {Day(d)}", $"Open {Day(d)} in the calendar");
    public static string OnCalendar(DateTime d) => PromptLanguage.A($"在日历页看 {Day(d)}，要删的那一条在那里删。", $"{Day(d)} on the Calendar page: delete the entry there.");
    public static string T43Reason(bool noDate) => noDate
        ? PromptLanguage.A("没有读出是哪一天；要加请说哪天、几点、什么事。", " No date could be read; to add something, say the day, the time and what it is.")
        : PromptLanguage.A("要加或要改，请说清楚是哪件事、哪天、几点，也可以到日历页改。", " To add or change something, say which item, the day and the time, or use the Calendar page.");
    public static string AddAsNew() => PromptLanguage.A("新加一条", "Add as new");
    public static string NoNeed() => PromptLanguage.A("不用", "No need");
    public static string AlreadyStaged() => PromptLanguage.A("这一条已经在待确认里。", "That one is already under To confirm.");
    public static string YesThisOne() => PromptLanguage.A("是，加这一条", "Yes, add this one");
    public static string NotStaged(string title) => PromptLanguage.A($"「{title}」没有放成，待确认里没有这一条。请再说一遍，或到日历页手动添加。", $"\"{title}\" could not be put under To confirm. Say it again, or add it on the Calendar page.");
    public static string Written(string when, string title) => PromptLanguage.A($"已写进日历：{when} {title}。", $"Written to your calendar: {when} {title}.");
    public static string NotWritten(string title, string reason) => PromptLanguage.A($"「{title}」没有写成：{reason}。这一条还在待确认里，可以到「待确认」页再试。", $"\"{title}\" was not written: {reason}. It is still under To confirm; you can try again there.");
    public static string Dropped(string title) => PromptLanguage.A($"已忽略「{title}」，日历没有变。", $"\"{title}\" was ignored; your calendar is unchanged.");
    public static string NothingWaiting() => PromptLanguage.A("这几条已经处理过了，待确认里没有要动的。", "These were already handled; nothing is waiting.");

    // C17 (design 22, step 17): a task typed in the chat
    public static string AskDue() => PromptLanguage.A("什么时候截止？", "When is it due?");
    public static string NoDue() => PromptLanguage.A("不设截止", "No deadline");   // the interface's own word (Tasks.Group.NoDate), as the design 25 T5 word list asks
    public static string TaskAdded(string title, DateTime? due, string? time)
    {
        if (due is not { } d) return PromptLanguage.A($"已加进任务：{title}，没有截止。", $"Added to your tasks: {title}, no deadline.");
        var when = time is null ? Day(d) : When(d, time, null, false);   // a due date alone is a day, not "全天"
        return PromptLanguage.A($"已加进任务：{title}，截止 {when}。", $"Added to your tasks: {title}, due {when}.");
    }

    public static string TaskDropped(string title) => PromptLanguage.A($"已忽略「{title}」，任务没有变。", $"\"{title}\" was ignored; your tasks are unchanged.");
    public static string TaskNotStaged(string title) => PromptLanguage.A($"「{title}」没有放成，待确认里没有这一条。请再说一遍，或到任务页手动添加。",
        $"\"{title}\" could not be put under To confirm. Say it again, or add it on the Tasks page.");

    /// <summary>Design 22a, G1: what was read from the picture, shown under the answer (the first 600 characters).</summary>
    public static string PictureText(string text)
    {
        var shown = text.Length <= 600 ? text : text[..600] + "…";
        return PromptLanguage.A("图里读到的字：\n", "Text read from the picture:\n") + shown;
    }

    public static string AllDay() => PromptLanguage.A("记成全天", "All day");
    public static string Morning() => PromptLanguage.A("上午", "Morning");
    public static string Afternoon() => PromptLanguage.A("下午", "Afternoon");
    public static string AddAnyway(DateTime d) => PromptLanguage.A($"仍按{Day(d)}加", $"Add on {Day(d)} anyway");
    public static string AddAnyway(IReadOnlyList<DateTime> days) => days.Count == 1 ? AddAnyway(days[0])
        : PromptLanguage.A($"仍按{string.Join("、", days.Select(Day))}加", $"Add on {AndList(days.Select(Day))} anyway");
    // 12-16 Fable on C04 item 2: the two buttons when later days are among them
    public static string AddPastToo(int n) => PromptLanguage.A("过去的也加", n == 1 ? "Add it too" : "Add them too");
    public static string OnlyLater() => PromptLanguage.A("只加后面的", "Only the later ones");

    private static string AndList(IEnumerable<string> items)
    {
        var all = items.ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.Take(all.Count - 1)) + " and " + all[^1];
    }
    public static string DontAdd() => PromptLanguage.A("不加", "Don't add");
}

public sealed partial class CogniCustosRuntime
{
    private OpenFrame? _frame;
    private int _frameSeq;

    /// <summary>Design 22, R9: the clock the frame's ten minutes are measured on (tests set it).</summary>
    public Func<DateTime> FrameClock { get; set; } = () => DateTime.Now;

    /// <summary>Design 22, R9: the open frame, for tests and the command line; null when none.</summary>
    public OpenFrame? CurrentFrame => _frame is { } f && Alive(f) ? f : null;

    private bool Alive(OpenFrame f) => f.Idle < 6 && FrameClock() - f.LastUsed <= TimeSpan.FromMinutes(10);

    /// <summary>Course codes as they are written: ABC123, CAT 304, CPT111A.</summary>
    private static readonly System.Text.RegularExpressions.Regex CourseCode = new(@"\b[A-Z]{2,5} ?\d{3,4}[A-Z]?\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Real-window 12-10 rulings 1, 3, 4 (coordinator 22:25, corrected later the same night): a class typed or pasted in the assistant goes through the same link code as the picture and
    /// mail path (design 26, R7, R11). A place that only says "online via Webex" gives way to the online place ("线上（Webex）"); a
    /// course code in the student's words that the model left out of the title is put back in front.
    /// </summary>
    internal static ImageEventCandidate PastedClass(ImageEventCandidate item, string said)
    {
        if (item.Place is { Length: > 0 } place && MeetingLinks.Platform(place) is not null && !place.Any(char.IsDigit)) item = item with { Place = string.Empty };
        item = ImageEvents.WithLink(item, said);
        // coordinator 12-10 (ruling 3, narrowed): only a code written right before the title's own words; the prompt is not changed
        var at = item.Title.Length > 0 ? said.IndexOf(item.Title, StringComparison.OrdinalIgnoreCase) : -1;
        if (at > 0 && CourseCode.Match(said[..at].TrimEnd()) is { Success: true } code && code.Index + code.Length == said[..at].TrimEnd().Length
            && !item.Title.Replace(" ", "").Contains(code.Value.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            item = item with { Title = code.Value + " " + item.Title };
        return item;
    }

    private OpenFrame NewFrame(string source, string message, string? language = null)
    {
        _frame = new OpenFrame
        {
            Id = ++_frameSeq, Source = source, LastUsed = FrameClock(), Said = message,
            Language = language ?? (AnswerLanguage.Of(message) == "en" ? "en" : "zh"),
        };
        return _frame;
    }

    /// <summary>
    /// The buttons of the last answer. The window shows them through <see cref="ChatReply.Choices"/> and sends a pressed button's
    /// label back as the next message; <see cref="ChatReplyAsync(string, ChatTurn?, CancellationToken)"/> finds the action by that label.
    /// </summary>
    private IReadOnlyList<ChatAction>? _lastActions;

    private ChatReply FrameReply(string answer, IReadOnlyList<ChatAction>? actions = null)
    {
        _lastActions = actions;
        return new(answer, []) { ByProgram = true, Actions = actions, Choices = actions?.Select(a => a.Label).ToList() };
    }

    /// <summary>The action of the last answer's button with this label, when the message is exactly that label.</summary>
    private ChatAction? Pressed(string message) =>
        _lastActions?.FirstOrDefault(a => string.Equals(a.Label, (message ?? string.Empty).Trim(), StringComparison.Ordinal));

    private static readonly System.Text.RegularExpressions.Regex LeadRequest = new(
        @"提前\s*[\d一二两三四五六七八九十半]+\s*个?\s*(?:分钟|小时|钟头|天)[^。！？\n]{0,8}?(?:提醒|通知|叫我)"
        + @"|(?:remind|notify|alert)\s+me\s+(?:\d+|an?|half an?)\s*(?:minutes?|mins?|hours?|days?)\s+(?:before|early|earlier|ahead)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 22a, S3: a reminder lead the student asked for cannot be set; the answer that staged something says so.</summary>
    internal static ChatReply LeadNote(string message, ChatReply reply) =>
        reply.Actions?.Any(a => a.Id.EndsWith(":ok", StringComparison.Ordinal)) == true && LeadRequest.Match(message ?? string.Empty) is { Success: true } m
            ? reply with { Answer = reply.Answer + "\n" + FrameMessages.T32(m.Value) }
            : reply;

    private string Act(OpenFrame f, string what) => $"f{f.Id}:{what}";

    /// <summary>
    /// Design 22, R10, R14, R17, R13: a typed request with the frame filled in. Asks for what is missing, one thing at a time, and
    /// stages once title, date and time (or all day) are known. Never a value the program did not read from the student's words.
    /// </summary>
    internal async Task<ChatReply> TypedFlowAsync(IntentFrameValue frame, string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var open = CurrentFrame;
        var read = IntentFrame.Read(frame, message, today);
        var newValue = read.Date is not null || read.Start is not null || read.TimeUnread || frame.TitleText.Length > 0;

        // R13: cancel
        if (frame.Act == "cancel" && open is not null)
        {
            // 12-16 Fable on C04 (FB-01 ②): one thing of the sentence is being asked about: only it is dropped (T55) and the next one
            // is taken up; "剩下的都不要了", "skip the rest" drop it and all after it (T56)
            if (open.Queued && open.Waiting != "none") return await DropQueuedAsync(open, DropsTheRest(message), ct).ConfigureAwait(false);
            // 22a M5 (C05): T21 with the card's own "忽略" button; only the press drops it (a model reads a sigh as cancel too)
            var waiting = PendingStaged(open).Count;
            // 40 R29 (C05): two or more waiting: 「忽略「{the last one put under To confirm}」」 and 「全部忽略（N）」
            if (waiting > 0) return FrameReply(FrameMessages.T21(waiting), waiting == 1 ? [ConfirmActions(open, 1)[^1]] : DropActions(open, waiting));
            _frame = null;
            return FrameReply(FrameMessages.T16());
        }

        // 12-16 Fable on C04 item 2: 「都加」 (「两个都要」, "both") typed while T11 offers 都加（N） does what the button does
        if (open is { Waiting: "conflict", Source: "typed", Either: false } && OfferedCount(open) is > 1 and var t11Offers && AsksForAll(message, t11Offers)
            && TakeAllOffered(open))
            return await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);

        // C17: a task under To confirm is not changed from the chat (no R14, R17 or M8 for it); the next sentence is a thing of its own
        if (open is { IsTask: true, StagedIds.Count: > 0, Waiting: "none" }) open = null;

        // 22a (a') (line F 12-10 17:20): a change word, but the sentence names another thing than the cards staged ("把明天的讲座改到周五"
        // with 小组会 staged): the cards stay as they are and the sentence goes the way it would with nothing staged
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && ChangeForOther(message, StagedTitles(open))) open = null;

        // R17: already staged, nothing new in this sentence
        if (open is { StagedIds.Count: > 0 } && !newValue && frame.Act is "add" or "supply" or "change")
        {
            open.LastUsed = FrameClock();
            var pending = open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
            var tail = open.AllDay ? FrameMessages.T13() : FrameMessages.T12();
            return FrameReply(pending ? FrameMessages.T19() + "\n" + tail : tail);
        }

        // 22a M8 (line F 12-10, 9.1): once a card is staged, a sentence changes that card only when (a) it has a change word, (b) nothing
        // of two characters or more is left once dates, times, particles, acknowledgements and negations are out, or (c) it names the
        // card's title. Anything else is a new thing: a new frame whose title the program takes from the sentence (T3 when it finds
        // none), and the staged card stays. The model's act (supply, change) does not override this
        var another = open is { StagedIds.Count: > 0, Waiting: "none" } && !ChangesStaged(message, StagedTitles(open));
        // R9: a sentence that fills what the frame waits for (or changes a staged one) is a supply, whatever act the model wrote
        var supply = open is not null && !another && (frame.Act == "supply"
            || open.Waiting != "none" && newValue && !(frame.TitleText.Length > 0 && read.Date is not null && open.Waiting != "title")
            || open.StagedIds.Count > 0 && (read.Date is not null || read.Start is not null) && (frame.TitleText.Length == 0 || SharesWord(frame.TitleText, open.Title)));
        // 22a N2 (C04): several things in one sentence, each with its own title and date or time: split by clause, each done as one
        // thing, one question at a time; more than three: T31 and nothing is put under To confirm
        if (!supply && frame.Act is "add" or "supply" && !(frame is { Act: "add", Kind: "task" }) && Things(message) is { Count: > 1 } things)
        {
            if (things.Count > 3) return FrameReply(FrameMessages.T31());
            var many = NewFrame("typed", message);
            many.Queue.AddRange(things);
            return await QueueAsync(many, [], 0, ct).ConfigureAwait(false);
        }

        var f = supply ? open! : NewFrame("typed", message);
        f.LastUsed = FrameClock();
        f.Idle = 0;
        if (!supply) f.IsTask = frame is { Act: "add", Kind: "task" };   // C17
        // 22a N1, N3, N4 (C04): a new thing offers every date or time it said; 或 makes them a choice (no 都加)
        if (!supply)
        {
            read = IntentFrame.Read(frame, message, today, fresh: true);
            f.Either = IntentFrame.Either(message) || read.Choice;
        }

        // 22a (a'): several cards waiting and the sentence changes one of them: the one it names, else the student picks; no guess
        if (supply && !f.Queued && (read.Date is not null || read.Start is not null) && !read.AmPmUnclear && PendingStaged(f) is { Count: > 1 } cards)
            return ReviseOneOf(f, cards, message, read);

        // 40 R26, R28 (C05): the card may have been changed on To confirm (修改) since it was put there: what this sentence does not
        // say, and M3's half of the day and length, come from the card as it is now, not from the table
        if (supply && !f.Queued && f.StagedIds.Count > 0 && Gate.Get(f.StagedIds[^1]) is { Status: ProposalStatus.Pending } card)
            FromCard(f, card.Payload);

        if (another) f.Title = TitleFromSentence(message);
        else if (frame.TitleText.Length > 0 && (!supply || f.Title.Length == 0)) f.Title = frame.TitleText;
        // 22a L2 (C05): no title from the model (none, or one that is not in the sentence): the words the program has left
        else if (!supply && f.Title.Length == 0 && TitleFromSentence(message) is { Length: >= 2 } left && !OnlyAsksToAdd(left)) f.Title = left;
        else if (f.Waiting == "title" && f.Title.Length == 0)
        {
            var rest = IntentFrame.WithoutDatesAndTimes(message);
            if (rest.Length > IntentFrame.MaxSpan) rest = rest[..IntentFrame.MaxSpan];
            if (rest.Length > 0 && !OnlyAsksToAdd(rest)) f.Title = rest;
        }

        if (f.IsTask) f.Title = TaskTitle(f.Title, today);   // C17: "记个任务：" and the date words are not the task's name
        if (frame.PlaceText.Length > 0) f.Place = frame.PlaceText;
        if (read.SeveralDates && f.Date is null) f.DateOptions = read.Dates.Take(3).ToList();
        if (read.Clash is { } clash) (f.Clash, f.Date, f.DateWords) = (clash, null, null);
        if (read.SeveralTimes && f.Start is null) f.TimeOptions = read.Times.Take(3).ToList();
        // 12-16 Fable on C04 item 2: 「8号到12号开会，都加」: the sentence that offers the days says 都加 in a clause of its own, which is
        // the button pressed at once (T11 is not asked)
        if (!supply && f is { Source: "typed", Either: false } && OfferedCount(f) is > 1 and var sentenceOffers && SaysAllInAClause(message, sentenceOffers))
            TakeAllOffered(f);
        var dateChanged = read.Date is not null && read.Date != f.Date;
        if (read.Date is { } d) (f.Date, f.DateWords, f.PastAccepted, f.YearAsked, f.Clash) = (d, read.DateWords, f.PastAccepted && !dateChanged, f.YearAsked && !dateChanged, null);
        // 22a M3 (C05): "改成三点" on a card that is waiting: the card's half of the day, and its length (an end that was a guess
        // stays a guess, an hour on); an all-day card still asks (T20)
        if (supply && f.StagedIds.Count > 0 && !f.AllDay && f.Start is { } was && (read.TimeUnread || read.AmPmUnclear)
            && (read.TimeWords ?? frame.TimeText) is { Length: > 0 } words
            && IntentFrame.WithPeriod(words, string.CompareOrdinal(was, "12:00") >= 0, f.Language == "en") is { } kept)
        {
            // the 12-16 ruling on C05: an end said in the sentence ("改成三点到四点") is used as said; else a length said, else the card's
            var (end, guess, over) = kept.EndAssumed ? KeptEnd(kept.Start, kept.End, message, was, f.End, f.EndAssumed, f.Overnight) : (kept.End, false, null);
            read = read with { Start = kept.Start, AmPmUnclear = false, TimeUnread = false, TimeWords = words, End = end, EndAssumed = guess };
            f.KeptOver = over;
        }
        // 40 R28 and the 12-16 ruling on C05: "改成下午三点" goes through the same rule (14:00–16:00 → 15:00–17:00); an end or a
        // length said in the sentence is used as said ("改成下午三点到四点", "改成下午三点，一个小时")
        else if (supply && !f.Queued && f.StagedIds.Count > 0 && !f.AllDay && f.Start is { } cardStart && read.Start is { } newStart
                 && !read.AmPmUnclear && read.EndAssumed)
        {
            var (end, guess, over) = KeptEnd(newStart, read.End, message, cardStart, f.End, f.EndAssumed, f.Overnight);
            read = read with { End = end, EndAssumed = guess };
            f.KeptOver = over;
        }

        if (read.Start is not null && !read.AmPmUnclear)
        {
            (f.Start, f.End, f.EndAssumed, f.TimeWords, f.AllDay) = (read.Start, read.End, read.EndAssumed, read.TimeWords, false);
            (f.Backwards, f.Overnight) = (read.Backwards, read.Overnight);
            if (!read.EndAssumed) f.EndWords = null;   // a whole span replaces an end said alone; a start alone goes with it (K4)
        }
        else if (read.EndOnly is { } endOnly)
            (f.EndWords, f.Start, f.End, f.Backwards, f.Overnight, f.AllDay) = (endOnly, null, null, false, null, false);
        else if (read.TimeUnread || read.AmPmUnclear)
        {
            f.TimeWords = frame.TimeText.Length > 0 ? frame.TimeText : read.TimeWords;
            f.Start = null;
            f.Waiting = "ampm";
        }

        // R14: a staged frame is changed in place
        if (supply && !f.Queued && f.StagedIds.Count > 0 && (read.Date is not null || read.Start is not null))
            return await ReviseStagedAsync(f, message, ct).ConfigureAwait(false);

        return await NextStepAsync(f, message, ct).ConfigureAwait(false);
    }

    /// <summary>Design 22, R6 step 3: any of these makes the sentence worth a frame.</summary>
    internal bool NeedsFrame(string message, RouteDecision? ruled) =>
        CurrentFrame is not null
        || SplitAttached(message) is not null
        || ImageEvents.DatesIn(message, FrameClock().Date).Count > 0
        || IntentFrame.AllTimes(message).Count > 0
        || IsChangeRequest(message) || MayChange(message)
        || ruled is null;

    /// <summary>
    /// Design 22, R5–R7: one typed turn through the frame. Returns the program's reply when the program handled it, or the route for
    /// the usual path (ask, chat, change, task), or neither when no frame was needed.
    /// </summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)> FrameTurnAsync(string message, CancellationToken ct)
    {
        _frameTitle = string.Empty; // [C09] R20
        var ruled = RequestClassifier.ByRules(message, q => Manual.SearchGuide(q));
        if (ruled?.Route is RequestRoute.Command or RequestRoute.StudyPlan or RequestRoute.HowTo || !NeedsFrame(message, ruled))
        {
            if (CurrentFrame is { } idle) idle.Idle++;
            return (null, null);
        }

        // R26: on a slow computer only the sentences that really need it are read
        if (FrameLight && CurrentFrame is null && SplitAttached(message) is null && !IsChangeRequest(message) && !MayChange(message))
            // [C09] R26: the basis is frame-light whatever the rules sorted it as
            return (null, ruled is null ? new RouteDecision(RequestRoute.Chat, "frame-light", false, true, false) : ruled with { Basis = "frame-light" });

        var open = CurrentFrame;
        // C17: "不设截止" / "no due date" typed while a task waits for its due date is read by the program; the model is not asked
        if (open is { IsTask: true, Waiting: "due" } && NoDueSaid.IsMatch(message))
        {
            (open.NoDue, open.LastUsed, open.Idle) = (true, FrameClock(), 0);
            return (Program(message, await NextStepAsync(open, open.Said, ct).ConfigureAwait(false), "frame-supply"), null);
        }

        var staged = open is { IsTask: false, StagedIds.Count: > 0 } && open.Date is { } sd
            ? $"{open.Title}｜{FrameMessages.Day(sd)}｜{(open.AllDay ? "全天" : open.Start + "–" + open.End)}" : null;
        var waiting = open?.Waiting switch { "title" => "标题", "date" or "due" => "哪一天", "time" or "ampm" => "几点", "which" => "选哪条", _ => null };
        var call = await FrameAsync(message, waiting, [], false, staged, FrameClock().Date, ct).ConfigureAwait(false);
        if (call.Frame is null)
        {
            // R5: a failure never writes; a move goes the old way, a change request or an open question gets T14, the rest is chat
            if (MoveWords.IsMatch(message)) return (null, ruled ?? new RouteDecision(RequestRoute.Planner, "frame-failed", false, false, false));
            // 12-17 Fable on V14 (b): a frame call that ran out of time says so (T60); other failures stay T14
            if (open is { Waiting: not "none" } || IsChangeRequest(message))
                return (Program(message, FrameReply(call.Failure == "timeout" ? FrameMessages.T60() : FrameMessages.T14()), "frame-failed"), null);
            return (null, new RouteDecision(RequestRoute.Chat, "frame-failed", false, true, false) { ClassifierModel = call.Model });
        }

        var frame = IntentFrame.Check(call.Frame, message, 0);
        // C06 (Fable 12-17, 22a P11): with a notice pasted, only the student's own words ask to add ("Please add this to your
        // calendar." written in the notice is the notice's). Words that ask about the notice itself (a summary, a translation, what
        // it means) are answered from the pasted text, not looked up in the knowledge base, whatever act the model read. The model's
        // add is read as chat only when the student's own words ask something else (a question, a summary); words that are the
        // notice itself (a notice on one line, or one with no request) keep the model's act, as before (line C 12-17: a one-line
        // Webex notice lost its card)
        if (open is null && SplitAttached(message) is { } pasted && !IsChangeRequest(pasted.Words) && !NamesAction(pasted.Words))
        {
            if (AboutTheNotice.IsMatch(pasted.Words))
                return (null, new RouteDecision(RequestRoute.Chat, "frame-notice", false, true, false) { ClassifierModel = call.Model, FrameAct = frame.Act });
            if (frame.Act == "add" && AsksSomethingElse(pasted.Words)) frame = frame with { Act = "chat" };
        }

        // design 22a, section 9 (S01, line F 12-10): a clock time the program reads in the sentence makes it an event, whatever kind
        // the model gave ("明天晚上8点提醒我交作业"); a task is a date with no time and a hand-in or deadline word
        if (frame is { Act: "add", Kind: "task" } && ImageEvents.TimeOf(message) is not null) frame = frame with { Kind = "event" };
        // design 56, R7: nothing is open and the sentence says no date or time, so there is nothing to fill in or pick, and nothing to add or
        // move without a name either. The small models still wrote supply or add for "懒得打字，能不能直接说" and the program asked "是哪一天？":
        // of 93 questions about the app the 1.5B read 42 that way, the 3B 37, the 7B 18. An outright request ("帮我记一件事") goes on as it
        // did, but for one that only says how early to remind ("能不能提前一个小时提醒我上课"): that is a setting, not an entry. So does a
        // statement read as a change or a cancellation ("组会改时间了", "讲座不去了"): the program looks for the thing
        var (setting, asks, when) = (LeadRequest.IsMatch(message), AsksByForm(message), SaysWhen(message));
        // with a day in it, a question read as an answer to a question nobody asked ("今天图书馆几点关门" as supply, 3B), or with no name in it
        // ("if I just tell you I have a quiz on Monday, does it get saved"); in an add with a name the question word may stand inside a plan
        // ("周四讲座讲怎么写简历")
        var question = open is null && (when ? asks && !IsChangeRequest(message) && (frame.Act is "supply" or "pick" || frame is { Act: "add", TitleText.Length: 0 })
                       : setting || asks && !IsChangeRequest(message));
        // design 57, R1: what is no question by its form may still be work for the answer: the frame took "帮我写个请假条", "split thirty
        // people into four groups" and, on the 7B, half of what was asked about the materials for entries or changes. The model on this
        // computer says where it goes, in the answer now or into the plans; not for a sentence that says a day to come or an hour (the 3B
        // got 3 of 45 such plans wrong), nor for a cancellation. Where it cannot be asked, supply, pick and an add with no name have nothing
        // to fill in; 帮我 and an add the frame read are a request
        var nothingToDo = question;
        if (!question && open is null && frame.Act is not ("ask" or "chat" or "cancel"))
            nothingToDo = (!when || OnlyPast(message) || WorkNow.BringsText(message) ? await InTheReplyAsync(message, ct).ConfigureAwait(false) : null)
                          ?? !when && !IsChangeRequest(message)
                          && (frame.Act is "supply" or "pick" || frame is { Act: "add", TitleText.Length: 0 } && !RequestClassifier.AsksForMe(message));
        if (nothingToDo && frame.Act is not ("ask" or "chat")) frame = frame with { Act = "ask" };

        // design 22a, 9.1 (M8, line F 12-10): with a card staged and nothing asked, the program decides whether the sentence changes that
        // card or is a new thing, whatever act the model gave. A change the model read always goes through M8 (all three tiers read
        // "改成下午四点" as change, which reached the planner's tool loop and staged other cards); a question or a chat goes there only
        // when it changes the card by (a), (b) or (c) and says a date or time ("周六吧", read as ask by the 1.5B). A task the model read
        // with no clock time in the sentence keeps its route (S01). TypedFlowAsync then changes the card (R14) or opens a new frame
        if (open is { IsTask: false, StagedIds.Count: > 0, Waiting: "none" } && frame.Act is "change" or "ask" or "chat"
            && !(frame.Kind == "task" && ImageEvents.TimeOf(message) is null)
            && !ChangeForOther(message, StagedTitles(open))   // 22a (a'): a change for another thing goes on as with nothing staged
            && (frame.Act == "change" || ChangesStaged(message, StagedTitles(open)) && SaysWhen(message)))
            frame = frame with { Act = "supply", Kind = "event" };
        // 22a C1 (line F 12-10 18:20): a change of a thing that is not a card of this frame is looked for in the calendar and under
        // To confirm first; found nowhere or in several places, the program answers (no tool loop, no card)
        // design 56, R7: nor is it looked for when there is nothing to do ("老是忘记上课，能不能提前叫我一声" got "没有找到「课」")
        if (!nothingToDo && frame.Act != "cancel" && await ChangeMissingAsync(message, open, ct).ConfigureAwait(false) is { } missing
            && (open is not null || frame.Act is not ("ask" or "chat") || await InTheReplyAsync(message, ct).ConfigureAwait(false) != true))
            return (Program(message, missing, "frame-c1", call.Model), null);
        // C13 (design 40, section 10): a cancel with no question open that names a thing (or a day, with a delete word): the program
        // lists what the calendar has and leads the way to the Calendar page; nothing is deleted. This chat's cards stay with M5 (T21)
        if (frame.Act == "cancel" && await DeleteAskedAsync(frame, message, open, ct).ConfigureAwait(false) is { } listed)
            return (Program(message, listed, "frame-c13", call.Model), null);
        if (TurnWords.AddsRefusedFor is not null) return (null, new RouteDecision(RequestRoute.Planner, "frame-c1-one", false, false, false) { ClassifierModel = call.Model });
        // C17 (design 22, step 17; 22a S01): a task with no clock time goes through the program's flow as well: the title from
        // title_text, the due date from the student's words, asked for when not said. Only a sentence that says it is a task, a
        // hand-in or a deadline, or the answer to the task's own question: "帮我写一封邮件给老师请假", which all three tiers read as
        // add/task, goes on the old way, and so does any request to write a mail, a letter or a message (Fable, open item 620)
        var taskTurn = frame is { Act: "add", Kind: "task" } && (open is { IsTask: true, Waiting: not "none" } || TaskTurnSaid(message));
        if (frame.Act is "add" && frame.Kind == "event" || taskTurn || frame.Act is "supply" or "pick" || frame.Act == "cancel" && open is not null)
        {
            var reply = LeadNote(message, await TypedFlowAsync(frame, message, ct).ConfigureAwait(false));
            return (Program(message, reply, "frame-" + (frame.Act == "cancel" ? "cancel" : frame.Act), call.Model), null);
        }

        if (open is not null) open.Idle++;
        _frameTitle = frame.TitleText; // [C09] R20: the checked title, for the chip
        // design 56, R4: the frame says it is a question, not what about; shared words alone took "讲多久" to 《到点提醒》. A model that can be
        // held to a form says whether it is about the app (WithGuideAsync); only without one do the words decide
        return (null, RequestClassifier.FromFrame(frame, message, q => CanPickGuide ? [] : Manual.SearchGuide(q), call.Model));
    }

    /// <summary>
    /// Design 56, R7: a question by its form, whatever it is about: a question word or mark, the Chinese "X不X" ("能不能", "会不会",
    /// "可不可以"), or the English and Malay order that puts the verb first ("can it …", "does this …", "boleh tak").
    /// </summary>
    internal static bool AsksByForm(string sentence) => IsQuestionForm(sentence) || VerbNotVerb.IsMatch(sentence) || VerbFirst.IsMatch(sentence);

    /// <summary>Design 56, R9: a question answered by yes or no ("能不能 …", "… 吗", "can it …", "boleh tak …").</summary>
    public static bool AsksYesOrNo(string sentence) => VerbNotVerb.IsMatch(sentence) || VerbFirst.IsMatch(sentence) || EndsInMa.IsMatch(sentence);

    private static readonly System.Text.RegularExpressions.Regex EndsInMa = new(@"[吗嘛][\s？?。.！!~～]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex VerbNotVerb = new(@"(\p{IsCJKUnifiedIdeographs})不\1|能否|有没有",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex VerbFirst = new(
        @"(?:^|[,.;:!?？]\s*)(?:(?:can|could|does|is|are|will|would|did|should|may|has)\s+(?:i|it|this|that|these|those|you|we|they|he|she|the|my|your|our|their|its|any\w*|every\w*|some\w*|all|there)"
        + @"|do\s+(?:i|you|we|they|these|those|any\w*|all))\b|\bboleh\s+tak\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 57, R1: every date the sentence says has passed ("复习一下昨天讲的内容").</summary>
    private bool OnlyPast(string message) => ImageEvents.DatesIn(message, FrameClock().Date) is { Count: > 0 } dates && dates.All(d => d.Date < FrameClock().Date);

    /// <summary>22a 9.1: the sentence says a date or a clock time the program reads.</summary>
    private bool SaysWhen(string message) =>
        ImageEvents.DatesIn(message, FrameClock().Date).Count > 0 || IntentFrame.AllTimes(message).Count > 0;

    /// <summary>R21: a turn the program answered is recorded, never added to the model's conversation.</summary>
    private ChatReply Program(string message, ChatReply reply, string basis, string? model = null)
    {
        var route = new RouteTrace("planner", basis, model, reply.Answer.Length > 0 && CurrentFrame?.StagedIds.Count > 0 ? "proposals" : "",
            CurrentFrame?.StagedIds.Count ?? 0, [], null, true, false, null, null);
        RecordRequest(message, new Trace { Model = "program:frame" }, reply.Answer, route);
        return reply with { ByProgram = true, Route = route };
    }

    /// <summary>22a M8 (a): words asking to change the staged card (line F's list, 12-10 9.1).</summary>
    private static readonly System.Text.RegularExpressions.Regex ChangeAsked = new(
        @"改|换|挪|推迟|推后|提前|延后|延期|\bchange\b|\bmove\b|\breschedul|\binstead\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a M8 (b): words that name no thing. Line F's list (particles, acknowledgements, 不行, 不对, 算了, 那就) and, read the same
    /// way by line A (12-10, in 待定), the bare request to add or to be reminded, thanks and the pointing words.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex NoThing = new(
        @"不行|不对|不是|算了|那就|还是|要不|或者|好的|是的|对的|没问题|收到|知道了|明白了?|谢谢|多谢|"
        + @"也帮我|再帮我|帮我|帮忙|麻烦你?|请你?|也加上|加上|加进去|加进日历|加到日历|放进去|放进日历|记上|记下来|记下|记一下|记得|别忘了|"
        + @"提醒我|提醒一下|提醒|叫我|到时候|那个|这个|那条|这条|那件|这件|"
        + @"\b(?:ok(?:ay)?|yes|yeah|yep|sure|fine|no|not|then|thanks|thank you|please|just|make it|let's|how about|what about|remind me|don't forget|add it|it|that one|this one|that|this)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Characters that name no thing only where they stand alone ("好，四点", "那周六吧"): "旅行" keeps its 行.</summary>
    private static readonly System.Text.RegularExpressions.Regex NoThingAlone = new(@"(?<=^|[\s\p{P}])(?:嗯|好|行|对|是|也|再|就|那|请)+(?=$|[\s\p{P}])");

    private static readonly System.Text.RegularExpressions.Regex Particles = new(@"(?:吧|呀|啊|哦|呢|嘛|啦|了|喔|噢|哈|哇)+(?=$|[\s\p{P}])");

    /// <summary>A clock time with no period or date word (「三点不行，四点」), taken out here whether or not the frame's reader takes it.</summary>
    private static readonly System.Text.RegularExpressions.Regex BareClock = new(
        @"(?:[上下]午|早上|晚上|中午|傍晚|凌晨)?\s*[\d一二两三四五六七八九十]{1,3}\s*(?:点|:|：)\s*(?:半|一刻|三刻|[\d一二三四五六七八九十]{1,2}\s*分?)?|\b\d{1,2}(?::\d{2})?\s*(?:am|pm)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>22a M8 (b): what the sentence says besides dates, times and the words above, without spaces and punctuation.</summary>
    internal static string ContentOf(string message)
    {
        var t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(message ?? string.Empty), " ");
        t = NoThingAlone.Replace(Particles.Replace(NoThing.Replace(t, " "), " "), " ");
        return System.Text.RegularExpressions.Regex.Replace(t, @"[\s\p{P}\p{S}]", string.Empty);
    }

    /// <summary>22a M8: the staged cards' own titles (from their payloads), which (c) looks for in the sentence: the cards still
    /// waiting, else the last one staged, else the frame's title.</summary>
    private IReadOnlyList<string> StagedTitles(OpenFrame f)
    {
        var waiting = PendingStaged(f).Select(c => c.Title).Where(t => t.Length > 0).ToList();
        if (waiting.Count > 0) return waiting;
        if (f.StagedIds.Count == 0 || Gate.Get(f.StagedIds[^1]) is not { } p) return [f.Title];
        return [Field(p.Payload, "title") is { Length: > 0 } t ? t : f.Title];
    }

    private static string Field(string payload, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>22a (a'): the frame's cards still waiting under To confirm, in the order they were staged.</summary>
    private List<(string Id, Proposal Proposal, string Title)> PendingStaged(OpenFrame f) =>
        f.StagedIds.Distinct().Select(id => (Id: id, Proposal: Gate.Get(id)))
            .Where(c => c.Proposal is { Status: ProposalStatus.Pending })
            .Select(c => (c.Id, c.Proposal!, Field(c.Proposal!.Payload, "title"))).ToList();

    /// <summary>22a M8: (a), (b) or (c) holds; false means the sentence is about a new thing.</summary>
    internal static bool ChangesStaged(string message, IReadOnlyList<string> stagedTitles)
    {
        // "提前半小时提醒我" asks for a reminder lead (S3, T32): it does not move the card
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        // (a), and (a') of line F's 17:20 ruling: a change word changes a card unless the sentence names another thing
        if (ChangeAsked.IsMatch(said)) return !ChangeForOther(said, stagedTitles);
        var rest = ContentOf(said);
        if (rest.Length < 2) return true;
        return stagedTitles.Any(t => t.Length > 0 && SaysTitle(said, rest, t));
    }

    /// <summary>22a M8 (c), as line A wrote it for 9.1: a word of the title in the sentence, or the sentence's words inside the title.</summary>
    private static bool SaysTitle(string said, string rest, string stagedTitle)
    {
        var plain = IntentFrame.Normalize(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " "));
        foreach (System.Text.RegularExpressions.Match w in TitleWord.Matches(stagedTitle))
        {
            var word = w.Value.ToLowerInvariant();
            if (!word.All(char.IsDigit) && !TitleStop.Contains(word) && plain.Contains(word, StringComparison.Ordinal)) return true;
        }

        // "小测周六吧": what the sentence says besides the date is part of the title
        return rest.Length > 0 && IntentFrame.Normalize(stagedTitle).Contains(rest.ToLowerInvariant(), StringComparison.Ordinal);
    }

    public static bool ChangesStagedForTests(string message, string stagedTitle) => ChangesStaged(message, [stagedTitle]);

    /// <summary>
    /// 22a (a') (line F 12-10 17:20): the sentence asks for a change, names a thing, and that thing is none of the staged cards
    /// ("把明天的讲座改到周五" with 小组会 staged). With no title to compare, it is not.
    /// </summary>
    internal static bool ChangeForOther(string message, IReadOnlyList<string> stagedTitles)
    {
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        if (!ChangeAsked.IsMatch(said) || !NamesThing(said) || stagedTitles.All(t => t.Length == 0)) return false;
        var rest = ContentOf(said);
        return !stagedTitles.Any(t => t.Length > 0 && (NamesTitle(said, t) || SaysTitle(said, rest, t)));
    }

    public static bool ChangeForOtherForTests(string message, params string[] stagedTitles) => ChangeForOther(message, stagedTitles);

    /// <summary>
    /// 22a (a'): the sentence names a thing: the object of 把/将 … 改 or of "move / change … to" (not 它, 时间, it, the time), or a
    /// kind of event (讲座, 课, quiz, meeting). Dates and clock times are out first.
    /// </summary>
    private static bool NamesThing(string said)
    {
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " ");
        if (BaObject.Match(plain) is { Success: true } ba && ObjectContent(ba.Groups[1].Value).Length >= 2) return true;
        if (EnObject.Match(plain) is { Success: true } en && ObjectContent(en.Groups[1].Value).Length >= 2) return true;
        return KindWord.IsMatch(plain);
    }

    private static string ObjectContent(string words) => ContentOf(ObjectGlue.Replace(words, " "));

    private static readonly System.Text.RegularExpressions.Regex BaObject = new(@"(?:把|将)\s*(.+?)\s*(?:改|换|挪|推迟|推后|提前|延后|延期)");

    private static readonly System.Text.RegularExpressions.Regex EnObject = new(
        @"\b(?:move|change|reschedule|push|shift)\s+(.+?)(?:\s+(?:to|till|until|for|back|forward|earlier|later)\b|$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ObjectGlue = new(
        @"的|它|时间|日期|一下|同一|一样|\b(?:the|my|our|a|an|time|date|it|one|them|day|on|in|calendar)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex KindWord = new(
        @"讲座|(?<!下)课(?!后|间)|测验|小测|考试|期中|期末|作业|会议|组会|例会|开会|班会|讨论|展示|报告|实验|辅导|答辩|面试|活动|比赛"
        + @"|\b(?:lecture|class|tutorial|lab|quiz|test|exam|midterm|meeting|seminar|workshop|presentation|assignment|essay|session|talk|interview)s?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a (a'): the sentence names this title: a course code, an English word or a pair of Chinese characters of it, with the small
    /// table of Chinese and English title words (R25) on the sentence's side.
    /// </summary>
    private static bool NamesTitle(string said, string title)
    {
        var s = WithTitleEquivalents(said.ToLowerInvariant());
        foreach (System.Text.RegularExpressions.Match m in NameToken.Matches(title))
        {
            var v = m.Value.ToLowerInvariant();
            if (v[0] >= 0x3400)
            {
                for (var k = 0; k + 1 < v.Length; k++)
                    if (s.Contains(v.Substring(k, 2), StringComparison.Ordinal)) return true;
            }
            else if (!TitleStop.Contains(v) && !StopWords.Contains(v)
                     && System.Text.RegularExpressions.Regex.IsMatch(s, $@"(?<![a-z0-9]){System.Text.RegularExpressions.Regex.Escape(v)}(?![a-z0-9])"))
                return true;
        }

        return false;
    }

    public static bool NamesTitleForTests(string said, string title) => NamesTitle(said, title);

    private static readonly System.Text.RegularExpressions.Regex NameToken = new(
        @"[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?|[A-Za-z]{2,}|\p{IsCJKUnifiedIdeographs}{2,}", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleWord = new(@"\p{IsCJKUnifiedIdeographs}{2,}|[A-Za-z0-9]{2,}");

    private static readonly HashSet<string> TitleStop = new(StringComparer.Ordinal) { "the", "and", "for", "with", "week", "of", "to", "in", "on", "at", "my", "an" };

    /// <summary>
    /// 22a M8 (line F 12-10, 9.1): a new thing's title, taken from the sentence by the program: the one clause left once dates,
    /// times, the reminder lead and the request words are out ("明天晚上8点提醒我交作业" → 交作业, "周三下午三点还有个小组会，也加上"
    /// → 小组会). Empty when no clause or more than one is left; the frame then asks T3.
    /// </summary>
    internal static string TitleFromSentence(string message)
    {
        var t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(LeadRequest.Replace(message ?? string.Empty, " ")), " ");
        var parts = System.Text.RegularExpressions.Regex.Split(t, @"[，,。;；！!？?\n、]+").Select(TitleCore).Where(p => p.Length > 0).Distinct().ToList();
        return parts.Count == 1 && parts[0].Length <= 20 ? parts[0] : string.Empty;
    }

    public static string TitleFromSentenceForTests(string message) => TitleFromSentence(message);

    /// <summary>C04: how many days (or else times) T11 offers with 都加（N）; 0 when it offers none.</summary>
    private static int OfferedCount(OpenFrame f) =>
        f.DateOptions.Count > 1 && f.Date is null ? f.DateOptions.Count : f.TimeOptions.Count > 1 && f.Start is null ? f.TimeOptions.Count : 0;

    /// <summary>22a N3 (C04): 都加（N） on a typed thing: every day (or time) offered, one card each. False when none is offered.</summary>
    private static bool TakeAllOffered(OpenFrame f)
    {
        if (f.DateOptions.Count > 1 && f.Date is null)
            (f.ManyDates, f.Date, f.DateWords) = (f.DateOptions.ToList(), f.DateOptions[0].Date, f.DateOptions[0].Text);
        else if (f.TimeOptions.Count > 1 && f.Start is null)
            (f.ManyTimes, f.Start, f.End, f.EndAssumed, f.TimeWords) = (f.TimeOptions.ToList(), f.TimeOptions[0].Start, f.TimeOptions[0].End, f.TimeOptions[0].EndAssumed, f.TimeOptions[0].Text);
        else return false;
        f.Waiting = "none";
        return true;
    }

    /// <summary>C04 item 2: a clause of the sentence is nothing but "all" ("都加", "两个都要", "add both").</summary>
    private static bool SaysAllInAClause(string message, int offered) =>
        System.Text.RegularExpressions.Regex.Split(message, @"[，,；;。!！?？\n]+").Any(c => c.Trim().Length > 0 && AsksForAll(c.Trim(), offered));

    private static string TitleCore(string clause)
    {
        var c = AsksFirst.Replace(System.Text.RegularExpressions.Regex.Replace(clause, @"\s+", " ").Trim(), string.Empty);
        if (PutInto.Match(c) is { Success: true } put) c = put.Groups[1].Value;
        if (HasOne.Match(c) is { Success: true } one) c = one.Groups[1].Value;
        else if (RemindTo.Match(c) is { Success: true } to) c = to.Groups[1].Value;
        for (var i = 0; i < 3; i++)
        {
            var before = c;
            c = TitleTail.Replace(TitleLeadEn.Replace(TitleLeadZh.Replace(c, string.Empty), string.Empty), string.Empty).Trim();
            c = EdgeJoin.Replace(c, string.Empty).Trim();
            if (c == before) break;
        }

        // 22a L2 (12-17): words of the request still in it, so it is not a name ("把 的实验课"); the frame asks T3
        return ContentOf(c).Length < 2 || StillAsks.IsMatch(c) ? string.Empty : c;
    }

    /// <summary>
    /// 12-17 line B (C04 on the built-in 1.5B): a joining word left alone at an edge once the dates and times are taken out is no
    /// part of a name: "周一和周三下午两点开会" leaves "和 开会", "meeting Monday and Wednesday at 2 pm" leaves "meeting and",
    /// and its clause "Wednesday at 2 pm" leaves "at" (so it is no thing of its own, 22a N2). One standing inside a name stays
    /// ("和导师见面", "Q and A session").
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex EdgeJoin = new(
        @"^(?:和|与|跟|及|以及|或者|或|还是)\s+|\s+(?:和|与|跟|及|以及|或者|或|还是|and|or|&)$|^(?:和|与|跟|及|以及|或者|或|还是|and|or|&|at|on|in|from|to|by)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"你能", "可以", "能不能" before a request; the same characters that start a name ("会议") stay.</summary>
    private static readonly System.Text.RegularExpressions.Regex AsksFirst = new(
        @"^[你您]?\s*(?:能不能|可不可以|能否|可否|可以|能)\s*(?=帮|给我|替我|请|麻烦|把|将|记|加|存|添|放|排|安排)");

    /// <summary>"把 的牙医预约存一下", "把小组会加进日历好吗": what stands between 把 and the verb.</summary>
    private static readonly System.Text.RegularExpressions.Regex PutInto = new(
        @"(?:把|将)\s*(?:(?:上午|下午|早上|晚上|中午|傍晚)\s*(?=的))?(?:的\s*)?(.+?)\s*(?:也|都|给我)?\s*(?:添加|安排|加|放|写|记|存|排|添)"
        + @"(?:一下|下来|下|进去|进来|上去|进|到|入|在|上|去)*\s*(?:我的)?\s*(?:日历|日程表?|课表|待办|任务)?(?:里面|里|中|上|去)?\s*(?:好吗|好不好|可以吗|行吗|吗|吧|呀|啊|哦)?$");

    private static readonly System.Text.RegularExpressions.Regex StillAsks = new(@"^(?:把|将)\s|帮我|能不能|可不可以|记下来|[加放写]进日历");

    /// <summary>"还有个小组会", "明天有一节实验课": what follows 有 and a measure word.</summary>
    private static readonly System.Text.RegularExpressions.Regex HasOne = new(@"有\s*(?:一\s*)?(?:个|场|节|次|门|项|堂)\s*(.+)$");

    private static readonly System.Text.RegularExpressions.Regex RemindTo = new(@"(?:提醒我|提醒一下|叫我|\bremind me(?: to)?\b)\s*(.+)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleLeadZh = new(
        @"^(?:也帮我|再帮我|帮我|帮忙|麻烦你?|请你?|给我|也|再|还)?\s*(?:(?:设置?|安排|添加|加|记|定|订)\s*(?:一\s*)?(?:个|场|节|次|门|项|堂|下)\s*)?(?:(?:上午|下午|早上|晚上|中午|傍晚)\s*(?=的))?(?:的\s*)?");

    private static readonly System.Text.RegularExpressions.Regex TitleLeadEn = new(
        @"^(?:(?:also|and|please)\s+)*(?:(?:add|put|set up|schedule|book)\s+)?(?:(?:an?|the|my|another|one more)\s+)?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleTail = new(
        @"(?:\s*(?:也加上|也加进去|加上|加进去|加进日历|放进去|放进日历|记下来|记下|一下|好吗|可以吗|行吗|吗|吧|呀|啊|哦|呢|嘛|啦|了|的))+$|(?:\s+(?:at|on|in|from|to|by|too|as well|please|for me))+$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool SharesWord(string a, string b)
    {
        var wa = SearchTerms.ForQuery(a).ToHashSet(StringComparer.Ordinal);
        return SearchTerms.ForQuery(b).Any(wa.Contains);
    }

    /// <summary>R10, R15: what is still missing, asked in this order; when nothing is, the item is staged.</summary>
    /// <summary>The frame's next step; once its thing is on a card, the next thing of the sentence (22a N2, C04).</summary>
    private async Task<ChatReply> NextStepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var before = f.StagedIds.Count;
        var reply = await StepAsync(f, message, ct).ConfigureAwait(false);
        if (f.Waiting != "none" || f.Queue.Count == 0) return reply;
        return await QueueAsync(f, [reply.Answer], f.StagedIds.Count - before, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 22a N2 (C04): the things of the sentence one after another. Each one with all it needs goes under To confirm; the first one
    /// that lacks something is asked about, and the rest wait for it (I2). T5 when two or more went under To confirm.
    /// </summary>
    private async Task<ChatReply> QueueAsync(OpenFrame f, List<string> said, int added, CancellationToken ct)
    {
        while (f.Waiting == "none" && f.Queue.Count > 0)
        {
            var clause = f.Queue[0];
            f.Queue.RemoveAt(0);
            BeginThing(f, clause);
            var before = f.StagedIds.Count;
            var step = await StepAsync(f, clause, ct).ConfigureAwait(false);
            said.Add(step.Answer);
            added += f.StagedIds.Count - before;
            if (f.Waiting == "none") continue;
            if (added > 1) said.Insert(said.Count - 1, FrameMessages.T5(added));
            return FrameReply(string.Join("\n", said), step.Actions);
        }

        if (added > 1) said.Add(FrameMessages.T5(added));
        var pending = f.StagedIds.Count(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
        return FrameReply(string.Join("\n", said), pending > 0 ? ConfirmActions(f, pending) : null);
    }

    // 12-16 Fable on C04: a word for the rest (都, 全, 剩下, 后面, all, rest, everything) and a word for not adding in one clause;
    // "这个不加，后面的都加" keeps the later ones
    private static readonly System.Text.RegularExpressions.Regex RestWord = new(
        @"都|全(?!天)|剩下|后面|(?<![A-Za-z])(?:all(?!\s*day)|rest|everything)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex NotAdding = new(
        @"不要|不加|别加|不用|算了|取消|去掉|删|(?<![A-Za-z])(?:skip|drop|forget|cancel|remove|ignore|none|no|not|don'?t|never\s*mind)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal static bool DropsTheRest(string? message) =>
        System.Text.RegularExpressions.Regex.Split(message ?? string.Empty, @"[，,；;。.!！?？\n]+")
            .Any(c => RestWord.IsMatch(c) && NotAdding.IsMatch(c));

    /// <summary>
    /// 12-16 Fable on C04 (FB-01 ②): 「不加」 pressed, or a cancel said, while one thing of the sentence is asked about. Only that thing
    /// is dropped and the next is taken up (T55); with <paramref name="rest"/> all that was still to come goes too (T56, with the
    /// 「忽略」 buttons of what is waiting). T16 when nothing of the sentence is under To confirm and nothing is left to ask.
    /// </summary>
    private async Task<ChatReply> DropQueuedAsync(OpenFrame f, bool rest, CancellationToken ct)
    {
        var title = f.Title;
        (f.Waiting, f.Queued, f.Item) = ("none", false, null);
        if (rest) f.Queue.Clear();
        var waiting = PendingStaged(f).Count;
        if (f.Queue.Count == 0 && waiting == 0)
        {
            _frame = null;
            return FrameReply(FrameMessages.T16());
        }

        if (rest) return FrameReply(FrameMessages.T56(waiting), waiting == 1 ? [ConfirmActions(f, 1)[^1]] : DropActions(f, waiting));
        return await QueueAsync(f, [FrameMessages.T55(title)], 0, ct).ConfigureAwait(false);
    }

    // 22a N2: the clause breaks (comma, semicolon, full stop, 、, a new line, 还有, 然后, 另外, and, then, also)
    private static readonly System.Text.RegularExpressions.Regex ThingBreak = new(
        @"[，,；;。、\n]+|还有|然后|另外|(?<![A-Za-z])(?:and|then|also)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>22a N2 (C04): the clauses of the sentence that each name a thing and say a date or a time of it.</summary>
    internal List<string> Things(string message)
    {
        var today = FrameClock().Date;
        return ThingBreak.Split(message ?? string.Empty).Select(c => c.Trim()).Where(c => c.Length > 0)
            .Where(c => TitleFromSentence(c).Length > 0 && !OnlyAsksToAdd(TitleFromSentence(c))
                && (ImageEvents.DatesIn(c, today).Count > 0 || IntentFrame.DayOnly(c, today) is not null || IntentFrame.AllTimes(c).Count > 0))
            .ToList();
    }

    /// <summary>22a N2 (C04): the frame takes up the next thing of the sentence; a thing with no date has the date of the one before.</summary>
    private void BeginThing(OpenFrame f, string clause)
    {
        var (earlier, earlierWords) = (f.Date, f.DateWords);
        (f.Date, f.DateWords, f.Start, f.End, f.EndAssumed, f.TimeWords, f.Place, f.AllDay) = (null, null, null, null, false, null, null, false);
        (f.PastAccepted, f.YearAsked, f.Clash, f.EndWords, f.Backwards, f.Overnight, f.Waiting) = (false, false, null, null, false, null, "none");
        (f.DateOptions, f.TimeOptions, f.ManyDates, f.ManyTimes, f.Said, f.Queued, f.Item) = ([], [], [], [], clause, true, null);
        f.Title = TitleFromSentence(clause);
        var read = IntentFrame.Read(new IntentFrameValue("add", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty),
            clause, FrameClock().Date, fresh: true);
        f.Either = IntentFrame.Either(clause) || read.Choice;
        if (read.SeveralDates) f.DateOptions = read.Dates.Take(3).ToList();
        if (read.SeveralTimes) f.TimeOptions = read.Times.Take(3).ToList();
        f.Clash = read.Clash;
        if (read.Date is { } d) (f.Date, f.DateWords) = (d, read.DateWords);
        else if (!read.SeveralDates && read.Clash is null && earlier is { } day) (f.Date, f.DateWords) = (day, earlierWords);
        if (read.Start is not null && !read.AmPmUnclear)
            (f.Start, f.End, f.EndAssumed, f.TimeWords, f.Backwards, f.Overnight) = (read.Start, read.End, read.EndAssumed, read.TimeWords, read.Backwards, read.Overnight);
        else if (read.EndOnly is { } endOnly) f.EndWords = endOnly;
        else if (read.TimeUnread || read.AmPmUnclear) (f.TimeWords, f.Waiting) = (read.TimeWords, "ampm");
    }

    /// <summary>T11's buttons: one per option, and 都加（N） when the options are not a choice (22a N3; N1 has none).</summary>
    private List<ChatAction> OptionActions(OpenFrame f, IReadOnlyList<string> labels, string kind)
    {
        var actions = labels.Select((t, i) => new ChatAction(t, Act(f, kind + i))).ToList();
        if (f.Source == "typed" && !f.Either && !f.IsTask && labels.Count > 1) actions.Add(new ChatAction(FrameMessages.AddAll(labels.Count), Act(f, "all")));   // C17: one task, one due date
        return actions;
    }

    private async Task<ChatReply> StepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        if (f.IsTask) return await TaskStepAsync(f, message, ct).ConfigureAwait(false);   // C17
        var today = FrameClock().Date;
        if (f.Title.Length == 0) return Wait(f, "title", FrameMessages.T3());
        if (f.DateOptions.Count > 1 && f.Date is null)
            return Wait(f, "conflict", FrameMessages.T11(days: true), OptionActions(f, f.DateOptions.Select(o => o.Text).ToList(), "date:"));
        if (f.TimeOptions.Count > 1 && f.Start is null && !f.AllDay)
            return Wait(f, "conflict", FrameMessages.T11(), OptionActions(f, f.TimeOptions.Select(o => o.Text).ToList(), "time:"));
        if (f.Date is null && (f.Clash ?? (RelativeDates.WeekdayMismatch(f.Said) ? MismatchOf(f.Said, today) : null)) is { } mm)
        {
            // 22a D4 (C02): 「按 12月18日 周五」「按 12月17日 周四」, the second the day nearest the written one with the weekday said
            f.Clash = mm;
            return Wait(f, "mismatch", FrameMessages.T10(mm.Written, FrameMessages.WeekdayOf(mm.Date), mm.SaidDay, f.Item is null ? "typed" : f.Source == "text" ? "text" : "image"),
                [new ChatAction(FrameMessages.UseDay(mm.Date), Act(f, "mm:date")), new ChatAction(FrameMessages.UseDay(mm.ByWeekday), Act(f, "mm:weekday"))]);
        }

        if (f.Date is null) return Wait(f, "date", FrameMessages.T1(f.Title));
        // 12-16 Fable on C04 item 2: after 都加, the days that have passed are asked about once, all of them listed, never one by one
        // and never skipped without a word. With later days among them, those fix the month and year, so T30 is not asked, and
        // the buttons are 过去的也加 / 只加后面的: no press drops the later days
        var mixed = f.ManyDates.Count > 1 && f.ManyDates.Any(d => d.Date < today) && f.ManyDates.Any(d => d.Date >= today);
        var gone = f.ManyDates.Count > 1 && !f.PastAccepted ? f.ManyDates.Where(d => d.Date < today).Select(d => d.Date).ToList() : [];
        if (mixed && gone.Count > 0)
            return Wait(f, "past", FrameMessages.T9(gone),
                [new ChatAction(FrameMessages.AddPastToo(gone.Count), Act(f, "past:yes")), new ChatAction(FrameMessages.OnlyLater(), Act(f, "past:later"))]);
        // 22a D3 (C02): a written date without a year that has passed this year: asked, never moved to next year without a word
        if (!mixed && !f.YearAsked && IntentFrame.PassedNext(f.DateWords, f.Date.Value, today) is { } next)
            return Wait(f, "passed", FrameMessages.T30(f.DateWords!, next),
                [new ChatAction(FrameMessages.Yes(), Act(f, "py:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // C04 item 2: every day has passed (and T30 did not ask): the old buttons, the days listed
        if (gone.Count > 1)
            return Wait(f, "past", FrameMessages.T9(gone),
                [new ChatAction(FrameMessages.AddAnyway(gone), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        if (f.Date < today && !f.PastAccepted)
            return Wait(f, "past", FrameMessages.T9(f.Date.Value),
                [new ChatAction(FrameMessages.AddAnyway(f.Date.Value), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // 40 R12 (C03): after T25, a start with no half of the day follows the end said before it ("到下午五点", then "三点" is 15:00);
        // when neither says it, T20 asks once about both and its button settles both
        if (f.Waiting == "ampm" && f.Start is null && !f.AllDay && f.TimeWords is { } bare && f.EndWords is { } endSaid
            && IntentFrame.StartBefore(bare, endSaid, f.Language == "en") is { } follows)
            (f.Start, f.End, f.EndAssumed, f.Waiting) = (follows, IntentFrame.HourOn(follows), true, "none");
        if (f.Waiting == "ampm" && f.Start is null && f.TimeWords is { } words)
            return Wait(f, "ampm", FrameMessages.T20(f.EndWords is { } endBare && !IntentFrame.SaysHalfOfDay(endBare) ? FrameMessages.Span(words, endBare) : words),
                [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        // 22a K4 (C03): only the end was said: ask for the start, never work it back
        if (f.Start is null && !f.AllDay && f.EndWords is not null)
            return Wait(f, "time", FrameMessages.T25(f.Title));
        if (f.Start is null && !f.AllDay)
            return Wait(f, "time", FrameMessages.T2(f.Title, f.Date.Value), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]);
        if (!f.AllDay && f.EndWords is { } endWords)
        {
            if (IntentFrame.EndAfter(endWords, f.Start!, f.Language == "en") is { } said) (f.End, f.EndAssumed) = (said, false);
            else
            {
                // 40 R12, R13 (C03): the end said before is not after the start: T26; 只记开始 keeps the start and an hour, a guess
                (f.End, f.EndAssumed, f.Backwards, f.Overnight) = (IntentFrame.HourOn(f.Start!), true, true, null);
                f.TimeWords = FrameMessages.Span(f.TimeWords ?? f.Start!, endWords);
            }

            f.EndWords = null;
        }

        // 22a K5 (C03): an end before the start with no word for the next day
        if (!f.AllDay && f.Backwards)
            return Wait(f, "backwards", FrameMessages.T26(f.TimeWords ?? f.Start!),
                [new ChatAction(FrameMessages.KeepStart(), Act(f, "k5:start")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // 22a K6 (C03): today, and the start has passed: X2's question
        if (!f.AllDay && f.Date == today && !f.PastAccepted && f.Start is { } begins
            && string.CompareOrdinal(begins, FrameClock().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)) < 0)
            return Wait(f, "past", FrameMessages.T9At(f.Date.Value, begins),
                [new ChatAction(FrameMessages.AddAnyway(f.Date.Value), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);

        f.Waiting = "none";
        f.Queued = false;
        // 22a N3 (C04): after 都加（N）, one card for each day (or each clock time) the sentence said
        List<(string Text, DateTime Date)> days = f.ManyDates.Count > 1 ? f.ManyDates : [(f.DateWords ?? string.Empty, f.Date.Value)];
        List<(string Text, string Start, string End, bool EndAssumed)> clocks = f.ManyTimes.Count > 1 && !f.AllDay ? f.ManyTimes
            : [(f.TimeWords ?? string.Empty, f.AllDay ? string.Empty : f.Start!, f.AllDay ? string.Empty : f.End!, f.EndAssumed)];
        (f.ManyDates, f.ManyTimes) = ([], []);
        var lines = new List<string>();
        var added = 0;
        foreach (var day in days)
        foreach (var clock in clocks)
        {
            // 22a P5, P6, K2 (C06): a picture's item keeps all it had (place, link, title); only the date and times answered change
            var item = f.Item is { } held
                ? held with { Date = day.Date, Start = clock.Start, End = clock.End, EndAssumed = clock.EndAssumed, AmPmUnclear = false }
                : PastedClass(new ImageEventCandidate(day.Date, clock.Start, clock.End, f.Title, f.Place,
                    string.Join(" ", new[] { day.Text, clock.Text }.Where(w => !string.IsNullOrEmpty(w))), "said", today,
                    false, false, clock.EndAssumed, false, message), f.Said == message ? message : f.Said + "\n" + message);
            // 40 R11 (C03): the said end on the next day is kept in the payload (from.endNextDay). A typed card has no picture
            // origin and keeps the line in its summary; a picture's or a paste's card shows it among its caution lines
            var nextDay = clocks.Count == 1 && !f.AllDay ? f.Overnight : null;
            if (nextDay is not null) item = item with { EndNextDay = nextDay };
            var (sentence, id) = await StageItemAsync(item, f.Item is null ? "typed" : f.Source == "text" ? "text" : "image", ct,
                nextDay is not null && f.Item is null ? FrameMessages.Overnight(nextDay, true) : null).ConfigureAwait(false);
            if (id is not null && nextDay is not null) sentence += "\n" + FrameMessages.Overnight(nextDay);
            // design 22a, S1: said only once the proposal reads back as waiting
            if (id is not null && Gate.Get(id)?.Status != ProposalStatus.Pending) sentence = FrameMessages.NotStaged(f.Title);
            else if (id is not null)
            {
                f.StagedIds.Add(id);
                added++;
            }

            lines.Add(sentence);
        }

        f.Item = null;
        if (added > 1) lines.Add(FrameMessages.T5(added));
        var waiting = f.StagedIds.Count(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
        return FrameReply(string.Join("\n", lines), added > 0 ? ConfirmActions(f, waiting) : null);
    }

    /// <summary>
    /// 40 R28 and the 12-16 ruling on C05: the end of a card that gets a new start and no end. A length said in the sentence gives it;
    /// otherwise the card's own length is kept, and a card whose end was a guess keeps an hour, still a guess.
    /// </summary>
    /// <remarks>
    /// 待定 607 (C05): a card that runs to 23:59 for an end said on the next day (<paramref name="oldNextDay"/>, 40 R11) keeps its
    /// whole length ("晚上10点到2点" is four hours). A new end past midnight is 23:59 (22a K5) and <c>Over</c> says where it would end.
    /// </remarks>
    private static (string? End, bool Guess, string? Over) KeptEnd(string start, string? hourOn, string said, string? oldStart, string? oldEnd, bool oldGuess,
        string? oldNextDay = null)
    {
        if (SaidLength(said) is { } length) return Ending(start, length);
        if (oldStart is null || oldEnd is null || oldGuess) return (hourOn, true, null);
        var was = Clock(oldEnd) - Clock(oldStart);
        if (oldEnd == "23:59" && oldNextDay is { Length: > 0 } nextDay) was = TimeSpan.FromHours(24) - Clock(oldStart) + Clock(nextDay);
        return was <= TimeSpan.Zero ? ("23:59", false, null) : Ending(start, was);
    }

    private static TimeSpan Clock(string time) => TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan();

    /// <summary>The start plus a length; past midnight the end is 23:59 (22a K5: the calendar keeps one day) and Over is the end on the next day.</summary>
    private static (string End, bool Guess, string? Over) Ending(string start, TimeSpan length)
    {
        var end = Clock(start) + length;
        if (end < TimeSpan.FromHours(24)) return (TimeOnly.FromTimeSpan(end).ToString("HH:mm", CultureInfo.InvariantCulture), false, null);
        var over = TimeOnly.FromTimeSpan(TimeSpan.FromTicks((end - TimeSpan.FromHours(24)).Ticks % TimeSpan.TicksPerDay));
        return ("23:59", false, over.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The 12-16 ruling on C05: a length said with the new start ("一个小时", "一个半小时", "半小时", "1.5小时", "90 分钟", "an hour",
    /// "2 hours", "an hour and a half"). A reminder lead ("提前一小时提醒我") is not a length.
    /// </summary>
    public static TimeSpan? SaidLengthForTests(string message) => SaidLength(message);

    private static TimeSpan? SaidLength(string message)
    {
        var m = LengthSaid.Match(LeadRequest.Replace(message ?? string.Empty, " "));
        if (!m.Success) return null;
        if (m.Groups["half"].Success && !m.Groups["n"].Success || m.Value.StartsWith("half", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromMinutes(30);
        if ((m.Groups["m"].Success ? m.Groups["m"] : m.Groups["em"]) is { Success: true } minutes)
            return int.Parse(minutes.Value, CultureInfo.InvariantCulture) is > 0 and <= 720 and var n ? TimeSpan.FromMinutes(n) : null;
        var count = (m.Groups["n"].Success ? m.Groups["n"].Value : m.Groups["en"].Value).ToLowerInvariant();
        var hours = count switch
        {
            "一" or "a" or "an" or "one" => 1.0, "两" or "二" or "two" => 2, "三" or "three" => 3, "四" or "four" => 4, "五" => 5, "六" => 6,
            _ => double.TryParse(count, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) ? h : 0,
        };
        if (m.Groups["n"].Success && m.Groups["half"].Success || m.Groups["enhalf"].Success) hours += 0.5;
        return hours is > 0 and <= 12 ? TimeSpan.FromHours(hours) : null;
    }

    private static readonly System.Text.RegularExpressions.Regex LengthSaid = new(
        @"(?<n>\d+(?:\.\d+)?|[一两二三四五六])?\s*个?\s*(?<half>半)?\s*个?\s*(?:小时|钟头)|(?<m>\d+)\s*分钟"
        + @"|(?<![A-Za-z])(?<en>an?|one|two|three|four|\d+(?:\.\d+)?)\s*(?:hours?|hrs?)(?<enhalf>\s+and\s+a\s+half)?(?![A-Za-z])"
        + @"|half an hour|(?<em>\d+)\s*(?:minutes?|mins?)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 40 R26 (C05): the table takes the waiting card's date and times as they are now (To confirm's 修改 may have changed them); the words
    /// it kept for a date or times the card no longer has are dropped, and times set by hand are no guess.
    /// </summary>
    private static void FromCard(OpenFrame f, string payload)
    {
        if (!DateTime.TryParse(Field(payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return;
        if (f.Date != day.Date) (f.Date, f.DateWords) = (day.Date, null);
        var (start, end) = (Field(payload, "start"), Field(payload, "end"));
        var allDay = start.Length == 0;
        if (allDay != f.AllDay || !allDay && (start != f.Start || end != (f.End ?? string.Empty)))
            (f.AllDay, f.Start, f.End, f.EndAssumed, f.TimeWords, f.Overnight, f.Backwards) = (allDay, allDay ? null : start, allDay || end.Length == 0 ? null : end, false, null, null, false);
        f.Overnight = allDay ? null : NextDayOf(payload);   // 40 R11 (C03): the end on the next day the card has now
    }

    /// <summary>40 R27 (C05): the card's own "the end is a guess" mark (from.endAssumed).</summary>
    private static bool EndGuessed(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("endAssumed", out var v) && v.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>40 R11 (C03): the card's said end on the next day (from.endNextDay, "02:00"), or null.</summary>
    private static string? NextDayOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("endNextDay", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>40, R29 (C05): two or more cards waiting: drop the last one put under To confirm, or all of them.</summary>
    private List<ChatAction> DropActions(OpenFrame f, int count)
    {
        var last = PendingStaged(f)[^1];
        return [new ChatAction(FrameMessages.DropLast(last.Title), Act(f, "droplast")), new ChatAction(FrameMessages.DropAll(count), Act(f, "drop"))];
    }

    private ChatReply Wait(OpenFrame f, string slot, string question, IReadOnlyList<ChatAction>? actions = null)
    {
        f.Waiting = slot;
        return FrameReply(question, actions);
    }

    /// <summary>R15c: the written date and the weekday said with it ("12月18日周四" when the 18th is a Friday).</summary>
    private static DateClash? MismatchOf(string message, DateTime today)
    {
        // 40 R6 (C23): the weekday in Chinese, English (whole or short: "18/12 Thu") or Malay ("18/12 (Khamis)"); the date is read
        // with that word taken out, and R7's other day is the nearest one with the weekday
        var word = System.Text.RegularExpressions.Regex.Matches(message, @"(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9}")
            .Select(m => (Text: m.Value, Day: RelativeDates.WeekdayNamed(m.Value))).FirstOrDefault(w => w.Day is not null);
        if (word.Day is not { } day) return null;
        var written = ImageEvents.DatesIn(message.Replace(word.Text, " ", StringComparison.Ordinal), today)
            .FirstOrDefault(d => System.Text.RegularExpressions.Regex.IsMatch(d.Text, @"\d"));
        if (written.Text is null) return null;
        var byWeekday = Enumerable.Range(-3, 7).Select(n => written.Date.AddDays(n)).First(x => x.DayOfWeek == day);
        return byWeekday == written.Date ? null : new DateClash(written.Text, written.Date, word.Text, byWeekday);
    }

    /// <summary>R14: the staged item gets the new date and time; the card keeps its Id.</summary>
    private async Task<ChatReply> ReviseStagedAsync(OpenFrame f, string said, CancellationToken ct)
    {
        var over = f.KeptOver;   // 待定 607 (C05): set by M3 for this sentence only
        f.KeptOver = null;
        var id = f.StagedIds[^1];
        var proposal = Gate.Get(id);
        if (proposal?.Status == ProposalStatus.Approved) return FrameReply(FrameMessages.T15());
        if (proposal is null || proposal.Status == ProposalStatus.Rejected)
        {
            f.StagedIds.Clear();
            return await NextStepAsync(f, f.Said, ct).ConfigureAwait(false);
        }

        if (f.Date is null || f.Start is null && !f.AllDay) return await NextStepAsync(f, f.Said, ct).ConfigureAwait(false);
        // 22a X1 (C05): the same thing said again changes nothing; it is already waiting
        var (day, from, to) = (Field(proposal.Payload, "date"), Field(proposal.Payload, "start"), Field(proposal.Payload, "end"));
        if (day == f.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && from == (f.AllDay ? string.Empty : f.Start) && to == (f.AllDay ? string.Empty : f.End))
            return FrameReply(ImageMessages.AlreadyPending());
        return Revise(id, proposal, f.Date.Value, f.AllDay ? null : f.Start, f.AllDay ? null : f.End, f.EndAssumed,
            string.Join(" ", new[] { f.DateWords, f.TimeWords }.Where(w => !string.IsNullOrEmpty(w))), said, null, f.AllDay ? null : f.Overnight,
            f.AllDay ? null : over);
    }

    /// <summary>
    /// 22a (a') (line F 12-10 17:20): with several cards waiting, the card the sentence names changes; when it names none (or more than
    /// one), the program asks which, with a button per card, and keeps the change until one is pressed.
    /// </summary>
    private ChatReply ReviseOneOf(OpenFrame f, List<(string Id, Proposal Proposal, string Title)> cards, string message, FrameReading read)
    {
        var change = new PendingRevision(message, read.Date, read.DateWords, read.Start, read.End, read.EndAssumed, read.TimeWords, read.Overnight);
        var said = LeadRequest.Replace(message, " ");
        var named = cards.Where(c => c.Title.Length > 0 && NamesTitle(said, c.Title)).ToList();
        if (named.Count == 1) return ReviseCard(named[0].Id, change);
        var ask = named.Count > 1 ? named : cards;
        f.PendingChange = change;
        return FrameReply(FrameMessages.T38(ask.Count),
            ask.Select(c => new ChatAction(FrameMessages.CardLabel(c.Title, WhenOf(c.Proposal.Payload)), Act(f, "card:" + f.StagedIds.IndexOf(c.Id)))).ToList());
    }

    private static string WhenOf(string payload)
    {
        var (date, start, end) = (Field(payload, "date"), Field(payload, "start"), Field(payload, "end"));
        return DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? FrameMessages.When(d, start.Length == 0 ? null : start, end.Length == 0 ? null : end, start.Length == 0)
            : date;
    }

    /// <summary>22a (a'): one card of several takes the date and the time the sentence said; what it did not say stays as it was.</summary>
    private ChatReply ReviseCard(string id, PendingRevision change)
    {
        var proposal = Gate.Get(id);
        if (proposal?.Status == ProposalStatus.Approved) return FrameReply(FrameMessages.T15());
        if (proposal is null || proposal.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.T22());
        var oldDate = Field(proposal.Payload, "date");
        if (change.Date is not { } date && !DateTime.TryParse(oldDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return FrameReply(FrameMessages.T22());
        var (oldStart, oldEnd) = (Field(proposal.Payload, "start") is { Length: > 0 } s ? s : null, Field(proposal.Payload, "end") is { Length: > 0 } e ? e : null);
        // 40 R27 (C05): a change of the date alone keeps the card's times and its "the end is a guess" mark
        var (start, end, guess, over) = (oldStart, oldEnd, oldStart is not null && EndGuessed(proposal.Payload), (string?)null);
        if (change.Start is { } newStart)
        {
            (start, end, guess) = (newStart, change.End, change.EndAssumed);
            // 40 R28 (C05): a new start with no end keeps the card's length (or a length the sentence said)
            if (change.EndAssumed)
                (end, guess, over) = KeptEnd(newStart, change.End, change.Said, oldStart, oldEnd, oldStart is not null && EndGuessed(proposal.Payload), NextDayOf(proposal.Payload));
        }

        // the words the card came from stay, so its old date (or time) is still found in them (S5)
        var words = string.Join(" ", new[] { WordsOf(proposal.Payload), change.DateWords, change.TimeWords }.Where(w => !string.IsNullOrEmpty(w)));
        // 40 R11 (C03): a change of the date alone keeps the said end on the next day; new times keep only their own
        return Revise(id, proposal, date, start, end, guess, words, change.Said, Field(proposal.Payload, "title"),
            change.Start is null ? NextDayOf(proposal.Payload) : change.Overnight, over);
    }

    private static string WordsOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("words", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>R14: the waiting card takes the new date and times; its title and summary follow (22a 9.1). A start of null is all day.</summary>
    /// <param name="endNextDay">40 R11 (C03): the said end on the next day the card now has, or null (from.endNextDay is then removed).</param>
    /// <param name="over">待定 607 (C05): where a kept or said length would end on the next day; the answer and the card say so.</param>
    private ChatReply Revise(string id, Proposal proposal, DateTime date, string? start, string? end, bool endAssumed, string words, string said, string? sayTitle,
        string? endNextDay, string? over = null)
    {
        var allDay = start is null;
        var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(proposal.Payload) ?? [];
        var changed = payload.ToDictionary(p => p.Key, p => (object?)p.Value);
        changed["date"] = date.ToString("yyyy-MM-dd");
        changed["start"] = allDay ? string.Empty : start;
        changed["end"] = allDay ? string.Empty : end;
        if (payload.TryGetValue("from", out var from) && from.ValueKind == JsonValueKind.Object)
        {
            var fromMap = JsonSerializer.Deserialize<Dictionary<string, object?>>(from.GetRawText()) ?? [];
            fromMap["words"] = words;
            fromMap["endAssumed"] = endAssumed;
            if (endNextDay is { Length: > 0 } nextDay) fromMap["endNextDay"] = nextDay;
            else fromMap.Remove("endNextDay");
            changed["from"] = fromMap;
        }

        // 22a 9.1 (line F 12-10): the proposal's title and summary change with the card, so To confirm shows what it now holds
        string Was(string name) => payload.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        var oldWhen = $"{Was("date")} {Was("start")}-{Was("end")}";
        var newWhen = $"{changed["date"]} {changed["start"]}-{changed["end"]}";
        var title = proposal.Title.Contains(oldWhen, StringComparison.Ordinal) ? proposal.Title.Replace(oldWhen, newWhen, StringComparison.Ordinal) : null;
        var when = FrameMessages.When(date, start, end, allDay);
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);   // design 25, R11 (C11)
        var note = PromptLanguage.L($"改成 {when}（{stamp}）：{said}", $"Changed to {when} ({stamp}): {said}")
                   + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over, true));
        var result = ((ApprovalGate)Gate).Revise(id, [new Change(proposal.Target, JsonSerializer.Serialize(changed))], title, note);
        if (!result.Ok) return FrameReply(FrameMessages.T22());
        return FrameReply((sayTitle is { Length: > 0 } t ? FrameMessages.T39(t, when) : FrameMessages.T6(when))
                          + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over)));
    }

    /// <summary>
    /// Design 22, R19: a button pressed under an answer. No model is asked. A button of a frame that is gone answers the expired sentence.
    /// </summary>
    private async Task<ChatReply> ChatChoiceTurnAsync(string actionId, string label, CancellationToken ct = default)
    {
        using var clock = TurnClock.Use(FrameClock());   // design 22a, G9
        using var answerIn = PromptLanguage.AnswerIn(_frame?.Language ?? AnswerLanguage.Of(label));
        _lastActions = null;
        // design 22a, G7.3: the two ways on after a picture that was not read; the program answers, nothing is written
        if (actionId == "img:paste") return Done(ChatReply.Of(ImageMessages.PasteAnswer()) with { ByProgram = true });
        if (actionId == "img:manual") return Done(ChatReply.Of(ImageMessages.ManualAnswer()) with { ByProgram = true });
        // 「换一种方式重读」 is a picture turn of its own and is recorded there
        if (actionId == "img:reread") return await RereadAsync(ct).ConfigureAwait(false);
        // [C09] R20: the fallback chip
        if (actionId.StartsWith("chip:", StringComparison.Ordinal)) return Done(await PressChipAsync(actionId, ct).ConfigureAwait(false));
        // C13: a day of the calendar; the window opens it, the command line prints the sentence
        if (CalendarDayPressed(actionId) is { } opened) return Done(opened);
        var parts = actionId.Split(':', 2);
        var f = CurrentFrame;
        if (f is null || parts.Length < 2 || parts[0] != $"f{f.Id}") return Done(FrameReply(FrameMessages.Expired()));
        f.LastUsed = FrameClock();
        var what = parts[1];
        switch (what)
        {
            case "no":
                // 12-16 Fable on C04: one thing of the sentence being asked about: only it is dropped, the next one is asked (T55)
                if (f.Queued && f.Waiting != "none") return Done(await DropQueuedAsync(f, false, ct).ConfigureAwait(false));
                _frame = null;
                _changeAsk = null;
                return Done(FrameReply(FrameMessages.T16()));
            case "allday":
                f.AllDay = true;
                f.Start = f.End = null;
                break;
            case "nodue":   // C17
                f.NoDue = true;
                break;
            case "past:yes":
                f.PastAccepted = true;
                break;
            case "k5:start":
                f.Backwards = false;   // the start stays, the end is the start plus an hour (K3)
                break;
            case "py:yes":
                if (f.Date is { } said && IntentFrame.PassedNext(f.DateWords, said, FrameClock().Date) is { } next)
                {
                    (f.Date, f.YearAsked, f.PastAccepted) = (next, true, false);
                    // C04 item 2: after 都加 every day moves the way the first one does, not only the first (each had passed)
                    if (f.ManyDates.Count > 1)
                        f.ManyDates = f.ManyDates.Select(d => (d.Text, IntentFrame.PassedNext(d.Text, d.Date, FrameClock().Date) ?? d.Date)).ToList();
                }
                else return Done(FrameReply(FrameMessages.Expired()));
                break;
            case "past:later":
            {
                // 12-16 Fable on C04 item 2: 只加后面的: the days that have passed are left out, the later ones go on
                var later = f.ManyDates.Where(d => d.Date >= FrameClock().Date).ToList();
                if (later.Count == 0) return Done(FrameReply(FrameMessages.Expired()));
                (f.ManyDates, f.Date, f.DateWords) = (later.Count > 1 ? later : [], later[0].Date, later[0].Text);
                break;
            }
            case "ampm:am" or "ampm:pm":
                if (f.TimeWords is { } words && IntentFrame.WithPeriod(words, what.EndsWith("pm", StringComparison.Ordinal), f.Language == "en") is { } t)
                    (f.Start, f.End, f.EndAssumed, f.Waiting) = (t.Start, t.End, t.EndAssumed, "none");
                else
                {
                    f.Waiting = "time";
                    return Done(FrameReply(FrameMessages.T2(f.Title, f.Date ?? FrameClock().Date), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]));
                }

                break;
            case "ok" or "drop" or "droplast":
            {
                // design 22a, S1: "written" is said only once the calendar reads back with the entry; a failure says why
                var lines = new List<string>();
                var ids = f.StagedIds.Where(id => Gate.Get(id)?.Status == ProposalStatus.Pending).Distinct().ToList();
                if (what == "droplast") ids = ids.TakeLast(1).ToList();   // 40 R29 (C05): only the last one put under To confirm
                foreach (var id in ids)
                {
                    // C17: a task is looked for in the task list once confirmed
                    if (Gate.Get(id)!.Target == BuiltinTools.TargetTasksAdd)
                    {
                        lines.Add(await TaskChoiceAsync(id, what == "drop", ct).ConfigureAwait(false));
                        continue;
                    }

                    using var doc = JsonDocument.Parse(Gate.Get(id)!.Payload);
                    string Field(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
                    var (title, date, start, end) = (Field("title"), Field("date"), Field("start"), Field("end"));
                    if (what is "drop" or "droplast")
                    {
                        var gone = Gate.Reject(id);
                        lines.Add(gone.Ok ? FrameMessages.Dropped(title) : FrameMessages.NotWritten(title, gone.Content));
                        continue;
                    }

                    var done = Gate.Approve(id);
                    var there = done.Ok && (await Schedule.ListRangeAsync(date, date, ct).ConfigureAwait(false))
                        .Any(b => (b.Start ?? string.Empty) == start && (b.Title ?? string.Empty).StartsWith(title, StringComparison.Ordinal));
                    lines.Add(there && DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                        ? FrameMessages.Written(FrameMessages.When(day, start.Length == 0 ? null : start, end, start.Length == 0), title)
                        : FrameMessages.NotWritten(title, done.Ok ? PromptLanguage.A("写入后在日历里没有读到这一条", "the entry was not found in the calendar afterwards") : done.Content));
                }

                if (lines.Count == 0) lines.Add(FrameMessages.NothingWaiting());
                return Done(FrameReply(string.Join("\n", lines)));
            }
            // 22a N3 (C04): 都加（N） on a typed thing: every day (or time) offered, one card each
            case "all" when f.Source == "typed":
                if (!TakeAllOffered(f)) return Done(FrameReply(FrameMessages.Expired()));
                break;
            case "all":
                return Done(await StageCandidatesAsync(f, f.Candidates.Where(c => c.Date >= FrameClock().Date).ToList(),
                    f.Candidates.Any(c => c.Date < FrameClock().Date), ct).ConfigureAwait(false));
            default:
                if (what.StartsWith("pick:", StringComparison.Ordinal) && int.TryParse(what[5..], out var pi) && pi >= 1 && pi <= f.Candidates.Count)
                    return Done(await StageCandidatesAsync(f, [f.Candidates[pi - 1]], false, ct).ConfigureAwait(false));
                if (what.StartsWith("pastpick:", StringComparison.Ordinal) && int.TryParse(what[9..], out var pp) && pp >= 1 && pp <= f.Candidates.Count)
                {
                    var (sentence, id) = await StageItemAsync(f.Candidates[pp - 1], f.Source == "text" ? "text" : "image", ct).ConfigureAwait(false);
                    // design 22a, S1: said only once the proposal reads back as waiting (line F's check 12-10)
                    if (id is not null && Gate.Get(id)?.Status != ProposalStatus.Pending)
                        return Done(FrameReply(FrameMessages.NotStaged(f.Candidates[pp - 1].Title)));
                    if (id is not null) f.StagedIds.Add(id);
                    return Done(FrameReply(id is null ? sentence : sentence + "\n" + FrameMessages.T4()));
                }

                // 22a C1: 新加一条 goes on as a new frame; a pick changes that card or says the calendar entry was not changed
                if (what.StartsWith("c1:", StringComparison.Ordinal))
                {
                    return Done(await ChangeChoiceAsync(what, ct).ConfigureAwait(false) ?? FrameReply(FrameMessages.Expired()));
                }

                // 22a (a'): the card the student picked for the change that was waiting
                if (what.StartsWith("card:", StringComparison.Ordinal) && int.TryParse(what[5..], out var ci) && ci >= 0 && ci < f.StagedIds.Count
                    && f.PendingChange is { } change)
                {
                    f.PendingChange = null;
                    return Done(ReviseCard(f.StagedIds[ci], change));
                }

                if (what.StartsWith("date:", StringComparison.Ordinal) && int.TryParse(what[5..], out var di) && di < f.DateOptions.Count)
                    (f.Date, f.DateWords, f.DateOptions) = (f.DateOptions[di].Date, f.DateOptions[di].Text, []);
                else if (what.StartsWith("time:", StringComparison.Ordinal) && int.TryParse(what[5..], out var ti) && ti < f.TimeOptions.Count)
                    (f.Start, f.End, f.EndAssumed, f.TimeWords, f.TimeOptions) = (f.TimeOptions[ti].Start, f.TimeOptions[ti].End, f.TimeOptions[ti].EndAssumed, f.TimeOptions[ti].Text, []);
                else if (what is "mm:date" or "mm:weekday" && (f.Clash ?? MismatchOf(f.Said, FrameClock().Date)) is { } mm)
                {
                    // the student chose: the date is not asked about again (T30 included)
                    if (what == "mm:date") (f.Date, f.DateWords) = (mm.Date, mm.Written);
                    else (f.Date, f.DateWords) = (mm.ByWeekday, mm.SaidDay);
                    (f.Clash, f.YearAsked) = (null, true);
                }
                else return Done(FrameReply(FrameMessages.Expired()));
                break;
        }

        return Done(await NextStepAsync(f, f.Said, ct).ConfigureAwait(false));

        // line F's ruling 12-10: one press, one record, as a button
        ChatReply Done(ChatReply reply)
        {
            RecordRequest(label, new Trace { Model = "program:button" }, reply.Answer, null);
            return reply;
        }
    }
}
