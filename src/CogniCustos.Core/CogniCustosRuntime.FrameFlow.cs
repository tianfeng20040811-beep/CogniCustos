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
    public string Waiting { get; set; } = "none";  // none / title / date / time / which / conflict / past / mismatch / ampm
    public List<string> StagedIds { get; } = [];
    public HashSet<int> StagedPicks { get; } = [];   // design 22a, M11: the candidates (0-based) already put under To confirm
    public int Idle { get; set; }
    public DateTime LastUsed { get; set; }
    public string Language { get; init; } = "zh";
    public string Said { get; set; } = string.Empty;
    public List<(string Text, DateTime Date)> DateOptions { get; set; } = [];
    public List<(string Text, string Start, string End, bool EndAssumed)> TimeOptions { get; set; } = [];
    public PendingRevision? PendingChange { get; set; }   // 22a (a') (line F 12-10 17:20): a change waiting for "which card"
}

/// <summary>22a (a'): what a sentence changes on a card, kept while the student picks which card it is for.</summary>
public sealed record PendingRevision(string Said, DateTime? Date, string? DateWords, string? Start, string? End, bool EndAssumed, string? TimeWords);

/// <summary>Design 22, 4.2: the program's sentences, in the language of the student's sentence (PromptLanguage.A).</summary>
public static class FrameMessages
{
    public static string Day(DateTime d) => PromptLanguage.A(
        $"{d.Month}月{d.Day}日 {RelativeDates.WeekdayName(d)}",
        d.ToString("ddd d MMM", CultureInfo.GetCultureInfo("en-GB")));

    public static string When(DateTime d, string? start, string? end, bool allDay) =>
        Day(d) + (allDay || start is null ? PromptLanguage.A(" 全天", " all day") : $" {start}–{end}");

    public static string T1(string title) => PromptLanguage.A($"「{title}」是哪一天？", $"Which day is \"{title}\"?");
    public static string T2(string title, DateTime d) => PromptLanguage.A($"「{title}」，{Day(d)}。几点？没定可以先记成全天。", $"\"{title}\", {Day(d)}. What time? It can be all day for now.");
    public static string T3() => PromptLanguage.A("这件事叫什么？", "What should I call it?");
    public static string T4() => PromptLanguage.A("放进待确认了。点下面的「确认」就写进日历。", "Put under To confirm. Click Confirm below to write it.");
    public static string T5(int n) => PromptLanguage.A($"放进待确认 {n} 条，每条确认后才写进日历。", $"{n} items put under To confirm; each is written once confirmed.");
    public static string T6(string when) => PromptLanguage.A($"已改成 {when}，还在待确认里。", $"Changed to {when}; still waiting to be confirmed.");
    public static string T9(DateTime d) => PromptLanguage.A($"{Day(d)}已经过去了。还要加吗？", $"{Day(d)} has passed. Add it anyway?");
    public static string T10(string written, string isDay, string saidDay) => PromptLanguage.A($"你写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"{written} is a {isDay}, not a {saidDay}. Which one?");
    public static string T11() => PromptLanguage.A("你说了几个时间，按哪个加？", "You gave several times. Which one?");
    public static string T12() => PromptLanguage.A("确认写进日历后，开始前 15 分钟会提醒你，不用再加别的。", "Once confirmed, you are reminded 15 minutes before it starts.");
    public static string T13() => PromptLanguage.A("全天的日程没有到点提醒。要提醒请告诉我几点。", "An all-day entry has no timed reminder. Tell me a time if you want one.");
    public static string T14() => PromptLanguage.A("这句话我没看懂，什么都没写入。要加日程，请说哪天、几点、什么事。", "I could not follow that; nothing was written. To add something, say the day, the time and what it is.");
    public static string T15() => PromptLanguage.A("这条已经写进日历了，要改请到日历页。", "This is already in your calendar. Change it on the Calendar page.");
    public static string T16() => PromptLanguage.A("好，没有加。", "OK, nothing was added.");
    public static string T19() => PromptLanguage.A("这条还在等你确认：点卡片上的「确认」才写进日历。", "Still waiting: click Confirm on the card to write it.");
    public static string T20(string span) => PromptLanguage.A($"「{span}」是上午还是下午？", $"Is \"{span}\" in the morning or the afternoon?");
    public static string T21() => PromptLanguage.A("要撤掉，点卡片上的「忽略」。", "To drop it, click Ignore on the card.");
    public static string T22() => PromptLanguage.A("没改成，待确认里那条没变。", "That could not be changed; the waiting item is as it was.");
    public static string T23(string span, DateTime d) => PromptLanguage.A($"日期按你说的「{span}」记成 {Day(d)}。", $"The date follows your words \"{span}\": {Day(d)}.");
    public static string T24(DateTime today, string span, DateTime d) => PromptLanguage.A($"按今天（{Day(today)}）算，「{span}」是 {Day(d)}。", $"Counting from today ({Day(today)}), \"{span}\" is {Day(d)}.");
    public static string Expired() => PromptLanguage.A("这个问题已经过期了，请重新说一遍要加什么。", "That question has expired. Say again what to add.");

    // design 22a
    public static string T7(int n) => PromptLanguage.A($"认出 {n} 条安排，要加哪条？", $"{n} items found. Which should I add?");
    public static string T28(string old, string now) => PromptLanguage.A($"这里写的是改期：原来 {old}，改到 {now}。加哪个？", $"This moves it: from {old} to {now}. Which one?");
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

    private OpenFrame NewFrame(string source, string message)
    {
        _frame = new OpenFrame
        {
            Id = ++_frameSeq, Source = source, LastUsed = FrameClock(), Said = message,
            Language = AnswerLanguage.Of(message) == "en" ? "en" : "zh",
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
            if (open.StagedIds.Count > 0 && open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending)) return FrameReply(FrameMessages.T21());
            _frame = null;
            return FrameReply(FrameMessages.T16());
        }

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
        var f = supply ? open! : NewFrame("typed", message);
        f.LastUsed = FrameClock();
        f.Idle = 0;

        // 22a (a'): several cards waiting and the sentence changes one of them: the one it names, else the student picks; no guess
        if (supply && (read.Date is not null || read.Start is not null) && !read.AmPmUnclear && PendingStaged(f) is { Count: > 1 } cards)
            return ReviseOneOf(f, cards, message, read);

        if (another) f.Title = TitleFromSentence(message);
        else if (frame.TitleText.Length > 0 && (!supply || f.Title.Length == 0)) f.Title = frame.TitleText;
        else if (f.Waiting == "title" && f.Title.Length == 0)
        {
            var rest = IntentFrame.WithoutDatesAndTimes(message);
            if (rest.Length > IntentFrame.MaxSpan) rest = rest[..IntentFrame.MaxSpan];
            if (rest.Length > 0 && !OnlyAsksToAdd(rest)) f.Title = rest;
        }

        if (frame.PlaceText.Length > 0) f.Place = frame.PlaceText;
        if (read.SeveralDates && f.Date is null) f.DateOptions = read.Dates.Take(3).ToList();
        if (read.SeveralTimes && f.Start is null) f.TimeOptions = read.Times.Take(3).ToList();
        var dateChanged = read.Date is not null && read.Date != f.Date;
        if (read.Date is { } d) (f.Date, f.DateWords, f.PastAccepted) = (d, read.DateWords, f.PastAccepted && !dateChanged);
        if (read.Start is not null && !read.AmPmUnclear)
            (f.Start, f.End, f.EndAssumed, f.TimeWords, f.AllDay) = (read.Start, read.End, read.EndAssumed, read.TimeWords, false);
        else if (read.TimeUnread || read.AmPmUnclear)
        {
            f.TimeWords = frame.TimeText.Length > 0 ? frame.TimeText : read.TimeWords;
            f.Start = null;
            f.Waiting = "ampm";
        }

        // R14: a staged frame is changed in place
        if (supply && f.StagedIds.Count > 0 && (read.Date is not null || read.Start is not null))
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
        var ruled = RequestClassifier.ByRules(message, q => Manual.SearchGuide(q));
        if (ruled?.Route is RequestRoute.Command or RequestRoute.StudyPlan or RequestRoute.HowTo || !NeedsFrame(message, ruled))
        {
            if (CurrentFrame is { } idle) idle.Idle++;
            return (null, null);
        }

        // R26: on a slow computer only the sentences that really need it are read
        if (FrameLight && CurrentFrame is null && SplitAttached(message) is null && !IsChangeRequest(message) && !MayChange(message))
            return (null, ruled ?? new RouteDecision(RequestRoute.Chat, "frame-light", false, true, false));

        var open = CurrentFrame;
        var staged = open is { StagedIds.Count: > 0 } && open.Date is { } sd
            ? $"{open.Title}｜{FrameMessages.Day(sd)}｜{(open.AllDay ? "全天" : open.Start + "–" + open.End)}" : null;
        var waiting = open?.Waiting switch { "title" => "标题", "date" => "哪一天", "time" or "ampm" => "几点", "which" => "选哪条", _ => null };
        var call = await FrameAsync(message, waiting, [], false, staged, FrameClock().Date, ct).ConfigureAwait(false);
        if (call.Frame is null)
        {
            // R5: a failure never writes; a move goes the old way, a change request or an open question gets T14, the rest is chat
            if (MoveWords.IsMatch(message)) return (null, ruled ?? new RouteDecision(RequestRoute.Planner, "frame-failed", false, false, false));
            if (open is { Waiting: not "none" } || IsChangeRequest(message)) return (Program(message, FrameReply(FrameMessages.T14()), "frame-failed"), null);
            return (null, new RouteDecision(RequestRoute.Chat, "frame-failed", false, true, false) { ClassifierModel = call.Model });
        }

        var frame = IntentFrame.Check(call.Frame, message, 0);
        // design 22a, section 9 (S01, line F 12-10): a clock time the program reads in the sentence makes it an event, whatever kind
        // the model gave ("明天晚上8点提醒我交作业"); a task is a date with no time and a hand-in or deadline word
        if (frame is { Act: "add", Kind: "task" } && ImageEvents.TimeOf(message) is not null) frame = frame with { Kind = "event" };
        // design 22a, 9.1 (M8, line F 12-10): with a card staged and nothing asked, the program decides whether the sentence changes that
        // card or is a new thing, whatever act the model gave. A change the model read always goes through M8 (all three tiers read
        // "改成下午四点" as change, which reached the planner's tool loop and staged other cards); a question or a chat goes there only
        // when it changes the card by (a), (b) or (c) and says a date or time ("周六吧", read as ask by the 1.5B). A task the model read
        // with no clock time in the sentence keeps its route (S01). TypedFlowAsync then changes the card (R14) or opens a new frame
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && frame.Act is "change" or "ask" or "chat"
            && !(frame.Kind == "task" && ImageEvents.TimeOf(message) is null)
            && !ChangeForOther(message, StagedTitles(open))   // 22a (a'): a change for another thing goes on as with nothing staged
            && (frame.Act == "change" || ChangesStaged(message, StagedTitles(open)) && SaysWhen(message)))
            frame = frame with { Act = "supply", Kind = "event" };
        // 22a C1 (line F 12-10 18:20): a change of a thing that is not a card of this frame is looked for in the calendar and under
        // To confirm first; found nowhere or in several places, the program answers (no tool loop, no card)
        if (frame.Act != "cancel" && await ChangeMissingAsync(message, open, ct).ConfigureAwait(false) is { } missing)
            return (Program(message, missing, "frame-c1", call.Model), null);
        if (TurnWords.AddsRefusedFor is not null) return (null, new RouteDecision(RequestRoute.Planner, "frame-c1-one", false, false, false) { ClassifierModel = call.Model });
        if (frame.Act is "add" && frame.Kind == "event" || frame.Act is "supply" or "pick" || frame.Act == "cancel" && open is not null)
        {
            var reply = LeadNote(message, await TypedFlowAsync(frame, message, ct).ConfigureAwait(false));
            return (Program(message, reply, "frame-" + (frame.Act == "cancel" ? "cancel" : frame.Act), call.Model), null);
        }

        if (open is not null) open.Idle++;
        return (null, RequestClassifier.FromFrame(frame, message, q => Manual.SearchGuide(q), call.Model));
    }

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
        @"的|它|时间|日期|一下|同一|一样|\b(?:the|my|our|a|an|time|date|it|one|them|day)\b",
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

    private static string TitleCore(string clause)
    {
        var c = System.Text.RegularExpressions.Regex.Replace(clause, @"\s+", " ").Trim();
        if (HasOne.Match(c) is { Success: true } one) c = one.Groups[1].Value;
        else if (RemindTo.Match(c) is { Success: true } to) c = to.Groups[1].Value;
        for (var i = 0; i < 3; i++)
        {
            var before = c;
            c = TitleTail.Replace(TitleLeadEn.Replace(TitleLeadZh.Replace(c, string.Empty), string.Empty), string.Empty).Trim();
            if (c == before) break;
        }

        return ContentOf(c).Length < 2 ? string.Empty : c;
    }

    /// <summary>"还有个小组会", "明天有一节实验课": what follows 有 and a measure word.</summary>
    private static readonly System.Text.RegularExpressions.Regex HasOne = new(@"有\s*(?:一\s*)?(?:个|场|节|次|门|项|堂)\s*(.+)$");

    private static readonly System.Text.RegularExpressions.Regex RemindTo = new(@"(?:提醒我|提醒一下|叫我|\bremind me(?: to)?\b)\s*(.+)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleLeadZh = new(
        @"^(?:也帮我|再帮我|帮我|帮忙|麻烦你?|请你?|给我|也|再|还)?\s*(?:(?:设置?|安排|添加|加|记|定|订)\s*(?:一\s*)?(?:个|场|节|次|门|项|堂)\s*)?(?:的\s*)?");

    private static readonly System.Text.RegularExpressions.Regex TitleLeadEn = new(
        @"^(?:(?:also|and|please)\s+)*(?:(?:add|put|set up|schedule|book)\s+)?(?:(?:an?|the|my|another|one more)\s+)?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleTail = new(
        @"(?:\s*(?:也加上|也加进去|加上|加进去|加进日历|放进去|放进日历|记下来|记下|一下|吧|呀|啊|哦|呢|嘛|啦|了|的))+$|(?:\s+(?:at|on|in|from|to|by|too|as well|please|for me))+$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool SharesWord(string a, string b)
    {
        var wa = SearchTerms.ForQuery(a).ToHashSet(StringComparer.Ordinal);
        return SearchTerms.ForQuery(b).Any(wa.Contains);
    }

    /// <summary>R10, R15: what is still missing, asked in this order; when nothing is, the item is staged.</summary>
    private async Task<ChatReply> NextStepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        if (f.Title.Length == 0) return Wait(f, "title", FrameMessages.T3());
        if (f.DateOptions.Count > 1 && f.Date is null)
            return Wait(f, "conflict", FrameMessages.T11(), f.DateOptions.Select((o, i) => new ChatAction(o.Text, Act(f, "date:" + i))).ToList());
        if (f.TimeOptions.Count > 1 && f.Start is null && !f.AllDay)
            return Wait(f, "conflict", FrameMessages.T11(), f.TimeOptions.Select((o, i) => new ChatAction(o.Text, Act(f, "time:" + i))).ToList());
        if (f.Date is null && RelativeDates.WeekdayMismatch(f.Said) && MismatchOf(f.Said, today) is { } mm)
            return Wait(f, "mismatch", FrameMessages.T10(mm.Written, RelativeDates.WeekdayName(mm.Date), mm.SaidDay),
                [new ChatAction(FrameMessages.Day(mm.Date), Act(f, "mm:date")), new ChatAction(mm.SaidDay, Act(f, "mm:weekday"))]);
        if (f.Date is null) return Wait(f, "date", FrameMessages.T1(f.Title));
        if (f.Date < today && !f.PastAccepted)
            return Wait(f, "past", FrameMessages.T9(f.Date.Value),
                [new ChatAction(FrameMessages.AddAnyway(f.Date.Value), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        if (f.Waiting == "ampm" && f.Start is null && f.TimeWords is { } words)
            return Wait(f, "ampm", FrameMessages.T20(words),
                [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        if (f.Start is null && !f.AllDay)
            return Wait(f, "time", FrameMessages.T2(f.Title, f.Date.Value), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]);

        f.Waiting = "none";
        var item = new ImageEventCandidate(f.Date.Value, f.AllDay ? string.Empty : f.Start!, f.AllDay ? string.Empty : f.End!, f.Title, f.Place,
            string.Join(" ", new[] { f.DateWords, f.TimeWords }.Where(w => !string.IsNullOrEmpty(w))), "said", today,
            false, false, f.EndAssumed, false, message);
        item = PastedClass(item, f.Said == message ? message : f.Said + "\n" + message);
        var (sentence, id) = await StageItemAsync(item, "typed", ct).ConfigureAwait(false);
        if (id is null) return FrameReply(sentence);
        // design 22a, S1: said only once the proposal reads back as waiting
        if (Gate.Get(id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.NotStaged(f.Title));
        f.StagedIds.Add(id);
        return FrameReply(sentence, ConfirmActions(f, 1));
    }

    private ChatReply Wait(OpenFrame f, string slot, string question, IReadOnlyList<ChatAction>? actions = null)
    {
        f.Waiting = slot;
        return FrameReply(question, actions);
    }

    /// <summary>R15c: the written date and the weekday said with it ("12月18日周四" when the 18th is a Friday).</summary>
    private static (string Written, DateTime Date, string SaidDay)? MismatchOf(string message, DateTime today)
    {
        var written = ImageEvents.DatesIn(message.Replace("周", " ").Replace("星期", " "), today).FirstOrDefault(d => System.Text.RegularExpressions.Regex.IsMatch(d.Text, @"\d"));
        var weekday = System.Text.RegularExpressions.Regex.Match(message, @"(?:周|星期|礼拜)[一二三四五六日天]|(?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)day", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return written.Text is null || !weekday.Success ? null : (written.Text, written.Date, weekday.Value);
    }

    /// <summary>R14: the staged item gets the new date and time; the card keeps its Id.</summary>
    private async Task<ChatReply> ReviseStagedAsync(OpenFrame f, string said, CancellationToken ct)
    {
        var id = f.StagedIds[^1];
        var proposal = Gate.Get(id);
        if (proposal?.Status == ProposalStatus.Approved) return FrameReply(FrameMessages.T15());
        if (proposal is null || proposal.Status == ProposalStatus.Rejected)
        {
            f.StagedIds.Clear();
            return await NextStepAsync(f, f.Said, ct).ConfigureAwait(false);
        }

        if (f.Date is null || f.Start is null && !f.AllDay) return await NextStepAsync(f, f.Said, ct).ConfigureAwait(false);
        return Revise(id, proposal, f.Date.Value, f.AllDay ? null : f.Start, f.AllDay ? null : f.End, f.EndAssumed,
            string.Join(" ", new[] { f.DateWords, f.TimeWords }.Where(w => !string.IsNullOrEmpty(w))), said, null);
    }

    /// <summary>
    /// 22a (a') (line F 12-10 17:20): with several cards waiting, the card the sentence names changes; when it names none (or more than
    /// one), the program asks which, with a button per card, and keeps the change until one is pressed.
    /// </summary>
    private ChatReply ReviseOneOf(OpenFrame f, List<(string Id, Proposal Proposal, string Title)> cards, string message, FrameReading read)
    {
        var change = new PendingRevision(message, read.Date, read.DateWords, read.Start, read.End, read.EndAssumed, read.TimeWords);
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
        var (start, end) = change.Start is not null
            ? (change.Start, change.End)
            : (Field(proposal.Payload, "start") is { Length: > 0 } s ? s : null, Field(proposal.Payload, "end") is { Length: > 0 } e ? e : null);
        // the words the card came from stay, so its old date (or time) is still found in them (S5)
        var words = string.Join(" ", new[] { WordsOf(proposal.Payload), change.DateWords, change.TimeWords }.Where(w => !string.IsNullOrEmpty(w)));
        return Revise(id, proposal, date, start, end, change.Start is not null ? change.EndAssumed : false, words, change.Said,
            Field(proposal.Payload, "title"));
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
    private ChatReply Revise(string id, Proposal proposal, DateTime date, string? start, string? end, bool endAssumed, string words, string said, string? sayTitle)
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
            changed["from"] = fromMap;
        }

        // 22a 9.1 (line F 12-10): the proposal's title and summary change with the card, so To confirm shows what it now holds
        string Was(string name) => payload.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        var oldWhen = $"{Was("date")} {Was("start")}-{Was("end")}";
        var newWhen = $"{changed["date"]} {changed["start"]}-{changed["end"]}";
        var title = proposal.Title.Contains(oldWhen, StringComparison.Ordinal) ? proposal.Title.Replace(oldWhen, newWhen, StringComparison.Ordinal) : null;
        var when = FrameMessages.When(date, start, end, allDay);
        var note = PromptLanguage.L($"改成 {when}（{DateTime.Now:MM/dd HH:mm}）：{said}", $"Changed to {when} ({DateTime.Now:MM/dd HH:mm}): {said}");
        var result = ((ApprovalGate)Gate).Revise(id, [new Change(proposal.Target, JsonSerializer.Serialize(changed))], title, note);
        if (!result.Ok) return FrameReply(FrameMessages.T22());
        return FrameReply(sayTitle is { Length: > 0 } t ? FrameMessages.T39(t, when) : FrameMessages.T6(when));
    }

    /// <summary>
    /// Design 22, R19: a button pressed under an answer. No model is asked. A button of a frame that is gone answers the expired sentence.
    /// </summary>
    public async Task<ChatReply> ChatChoiceAsync(string actionId, string label, CancellationToken ct = default)
    {
        using var clock = TurnClock.Use(FrameClock());   // design 22a, G9
        using var answerIn = PromptLanguage.AnswerIn(_frame?.Language ?? AnswerLanguage.Of(label));
        _lastActions = null;
        // design 22a, G7.3: the two ways on after a picture that was not read; the program answers, nothing is written
        if (actionId == "img:paste") return Done(ChatReply.Of(ImageMessages.PasteAnswer()) with { ByProgram = true });
        if (actionId == "img:manual") return Done(ChatReply.Of(ImageMessages.ManualAnswer()) with { ByProgram = true });
        // 「换一种方式重读」 is a picture turn of its own and is recorded there
        if (actionId == "img:reread") return await RereadAsync(ct).ConfigureAwait(false);
        var parts = actionId.Split(':', 2);
        var f = CurrentFrame;
        if (f is null || parts.Length < 2 || parts[0] != $"f{f.Id}") return Done(FrameReply(FrameMessages.Expired()));
        f.LastUsed = FrameClock();
        var what = parts[1];
        switch (what)
        {
            case "no":
                _frame = null;
                _changeAsk = null;
                return Done(FrameReply(FrameMessages.T16()));
            case "allday":
                f.AllDay = true;
                f.Start = f.End = null;
                break;
            case "past:yes":
                f.PastAccepted = true;
                break;
            case "ampm:am" or "ampm:pm":
                if (f.TimeWords is { } words && IntentFrame.WithPeriod(words, what.EndsWith("pm", StringComparison.Ordinal), f.Language == "en") is { } t)
                    (f.Start, f.End, f.EndAssumed, f.Waiting) = (t.Start, t.End, t.EndAssumed, "none");
                else
                {
                    f.Waiting = "time";
                    return Done(FrameReply(FrameMessages.T2(f.Title, f.Date ?? FrameClock().Date), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]));
                }

                break;
            case "ok" or "drop":
            {
                // design 22a, S1: "written" is said only once the calendar reads back with the entry; a failure says why
                var lines = new List<string>();
                foreach (var id in f.StagedIds.Where(id => Gate.Get(id)?.Status == ProposalStatus.Pending).ToList())
                {
                    using var doc = JsonDocument.Parse(Gate.Get(id)!.Payload);
                    string Field(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
                    var (title, date, start, end) = (Field("title"), Field("date"), Field("start"), Field("end"));
                    if (what == "drop")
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
                else if (what is "mm:date" or "mm:weekday" && MismatchOf(f.Said, FrameClock().Date) is { } mm)
                {
                    if (what == "mm:date") (f.Date, f.DateWords) = (mm.Date, mm.Written);
                    else if (ImageEvents.DatesIn(mm.SaidDay, FrameClock().Date) is { Count: > 0 } wd) (f.Date, f.DateWords) = (wd[0].Date, mm.SaidDay);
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
