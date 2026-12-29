using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-4 in the conversation: a picture or a pasted notice that something is at another time, called off or on another link.
/// The program finds the entry (<see cref="NoticeChanges"/>): one settled on gets a card for the change, some that come close are asked
/// about (R5), and with none the notice is something new, as before. A sentence the student types is design 50 B's.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The entries a notice may be about (R1, R3).</summary>
    public NoticeChanges Notices => new(Schedule, Tasks, Gate);

    /// <summary>
    /// The answer when <paramref name="notice"/> changes something the calendar has; null when it changes nothing the program can tell, gives
    /// a day that has gone or an hour with no half of the day (asked about as before), or when no entry comes close: then
    /// <paramref name="missed"/> is told, so the answer about the new entry can say so (R5).
    /// </summary>
    private async Task<ChatReply?> NoticeChangeAsync(string notice, string source, Action<ChangeNotice>? missed, CancellationToken ct)
    {
        var today = FrameClock().Date;
        if (ChangeNotice.Read(null, notice, today) is not { HourUnsure: false } change || change.Date is { } day && day < today) return null;
        var found = await Notices.FindAsync(change, today, ct).ConfigureAwait(false);
        if (found.Fit == NoticeChanges.Fit.None)
        {
            missed?.Invoke(change);
            return null;
        }

        if (found.Fit == NoticeChanges.Fit.One) return await StageNoticeAsync(change, found.Targets[0], source, ct).ConfigureAwait(false);

        var f = NewFrame("typed", change.Said);
        f.Waiting = "which";
        var shown = found.Targets.Select(t => new ChangeTarget(t.WaitingId, t.Title, t.Date ?? DateTime.MinValue, t.Start, t.End, t.Block, t.Task)).ToList();
        _changeAsk = new ChangeAsk(change.Name, new PendingRevision(change.Said, change.Date, change.Date is { } d ? FrameMessages.Day(d) : null, change.Start, change.End, change.EndAssumed,
                change.Start, Place: change.Place), shown, true,
            new PendingRevision(change.Said, change.Clue.OldDate, change.Clue.OldDate is { } was ? FrameMessages.Day(was) : null, change.Clue.OldStart, null, true, change.Clue.OldStart))
            { Notice = new NoticeAsk(change, found.Targets, source), Turn = _turnNo, FrameId = f.Id };
        var buttons = shown.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, WhenShown(t)), Act(f, "c1:pick:" + i))).ToList();
        // something called off has no new time, so there is nothing to add
        buttons.Add(change.Kind == ChangeNoticeKind.Moved ? new ChatAction(NoticeMessages.NoneAddNew(), Act(f, "c1:new")) : new ChatAction(NoticeMessages.NoneOfThem(), Act(f, "no")));
        return FrameReply(NoticeMessages.T103(change), buttons);
    }

    /// <summary>
    /// F19 (real window, 12-24): "The tutorial … is cancelled. The replacement is on … Please also hand in Exercise 4 by 5 Jan" with the tutorial in the
    /// calendar made the change and said nothing of the exercise. What else the notice has is put down as the student asked (<paramref name="typed"/>),
    /// offered with buttons when nothing was asked (null), and named when neither can be done.
    /// </summary>
    private async Task<ChatReply> WithTheRestAsync(OpenFrame f, string? typed, bool all, ChatReply changed, DateTime today, CancellationToken ct)
    {
        if (ChangeNotice.Read(null, f.Notice, today) is not { } change || change.Kind == ChangeNoticeKind.Link && change.Clue.OldDate is null) return changed;
        bool Changed(ImageEventCandidate c) => c.Role is not null || ImageEvents.CalledOff(c.SourceLine)
            || (change.Date is not null || change.Start is not null) && (change.Date is not { } day || c.Date.Date == day.Date) && (change.Start is not { } hour || c.Start == hour)
            || change.Clue.OldDate is { } was && c.Date.Date == was.Date && (change.Clue.OldStart is { } at ? c.Start == at : change.Said.Contains(c.SourceLine.Trim(), StringComparison.Ordinal));
        var ahead = f.Candidates.Where(c => !MessageDays.Passed(c, today)).ToList();
        var rest = ahead.Where(c => !Changed(c)).ToList();
        if (rest.Count == 0) return changed;

        var every = typed is not null && (all || SaysAll(typed, f.Candidates.Count, ahead.Count) || SaysBelow(typed));
        f.Candidates.Clear();
        f.Candidates.AddRange(rest);
        ChatReply? more = null;
        // the notice's own question (R5) stays the one that is open
        var asks = changed.Actions is { Count: > 0 };
        if (typed is not null && (every || rest.Count == 1) && (rest.Count > 1 || !asks || rest[0] is { Start.Length: > 0, Sent: null } one && !ClockUnclear(one) && IntentFrame.PictureClash(one.SourceLine, one.Words, one.Date) is null))
            more = await StageCandidatesAsync(f, rest, false, ct).ConfigureAwait(false);
        else if (!asks && typed is not null) more = await PictureNewAsync(f, typed, null, today, ct).ConfigureAwait(false);
        else if (!asks)
        {
            f.Waiting = "which";
            more = FrameReply(NoticeMessages.MoreInIt(rest.Count), CandidateActions(f));
        }

        var said = more?.Answer ?? NoticeMessages.NotAdded(rest.Select(c => $"{FrameMessages.When(c.Date, c.Start, null, c.Start.Length == 0)} {c.Title}").ToList());
        return FrameReply(asks ? said + "\n" + changed.Answer : changed.Answer + "\n" + said, asks ? changed.Actions : more?.Actions)
            with { ClashLine = changed.ClashLine ?? more?.ClashLine };
    }

    /// <summary>The same for a notice pasted with no word of the student's.</summary>
    private async Task<ChatReply> RestOfPasteAsync(string notice, ChatReply changed, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var items = ImageEvents.Find(notice, today, "text").All.Take(9).Select(c => c with { Title = NoticeTitle(c.Title) }).ToList();
        if (items.Count == 0) return changed;
        // an R5 question has the frame that is open; without one the offer gets its own
        var f = changed.Actions is { Count: > 0 } ? new OpenFrame { Id = -1, Source = "text", LastUsed = FrameClock(), Said = notice, Notice = notice, Language = _frame?.Language ?? "zh" } : NewFrame("text", notice, notice: notice);
        f.Candidates.AddRange(items);
        return await WithTheRestAsync(f, null, false, changed, today, ct).ConfigureAwait(false);
    }

    /// <summary>What the R5 buttons stand for: the notice and the entries, in the order they are shown.</summary>
    private sealed record NoticeAsk(ChangeNotice Change, IReadOnlyList<NoticeChanges.Target> Entries, string Source);

    /// <summary>R4, R6, R7: the change goes on a card; the one that waits for the same entry is changed instead, and a thing only on a card so far gets the new time there.</summary>
    private async Task<ChatReply> StageNoticeAsync(ChangeNotice change, NoticeChanges.Target target, string source, CancellationToken ct)
    {
        var plan = Notices.PlanFor(change, target);
        var off = change.Kind is ChangeNoticeKind.Cancelled or ChangeNoticeKind.PutOff;
        // it is not in the calendar yet: the student ignores the card that waits, the program takes nothing away
        if (off && target.OnlyWaiting) return FrameReply(NoticeMessages.T105(target.Title, change.Kind));
        if (plan.Same) return FrameReply(FrameMessages.T54(target.Title, change.Kind == ChangeNoticeKind.Link ? plan.Was : plan.Now));

        var (title, summary) = NoticeCard(change, target, plan, source);
        var gate = (ApprovalGate)Gate;
        string id;
        // a card that only holds a change of this entry is changed; one with other writes in it keeps them, so a new card is made
        if (target.WaitingId is { } waiting && !off)
        {
            if (!gate.Revise(waiting, plan.Changes, target.OnlyWaiting ? null : title, summary).Ok) return FrameReply(FrameMessages.T22());
            id = waiting;
        }
        else id = gate.ProposeSet(title, summary, plan.Changes).Id;
        await Sandbox.AppendThoughtAsync($"staged a change (notice, {source}) -> {id}", ct).ConfigureAwait(false);
        // design 22a, S1: said only once the proposal reads back as waiting
        if (Gate.Get(id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.NotStaged(target.Title));
        if (off) return FrameReply(NoticeMessages.T104(target.Title, plan.Was, change.Kind));
        if (change.Kind == ChangeNoticeKind.Link) return FrameReply(NoticeMessages.T106(target.Title));
        if (change.OnlyPlace && !target.OnlyWaiting) return FrameReply(FrameMessages.T52Place(target.Title, plan.Was, change.Place!));
        var now = plan.Now + (change.Place is { } place && place != target.Block?.Place ? FrameMessages.AtPlace(place) : string.Empty);
        var reply = FrameReply((target.OnlyWaiting ? FrameMessages.T39(target.Title, now) : FrameMessages.T52(target.Title, plan.Was, now))
                               + (plan.Over is { } over ? "\n" + FrameMessages.KeptOvernight(over) : string.Empty));
        // design 31: an overlap is said under the answer
        return target.Block is { } block && plan.Date is { } on && plan.Start.Length > 0
            ? reply with { ClashLine = await ChangeClashAsync(block.Id, on, plan.Start, plan.End, ct).ConfigureAwait(false) }
            : reply;
    }

    /// <summary>The card's title and its lines: where it comes from, the notice's own sentence, and what it was and will be.</summary>
    internal static (string Title, string Summary) NoticeCard(ChangeNotice change, NoticeChanges.Target target, NoticeChanges.Plan plan, string source)
    {
        var code = PromptLanguage.Code;
        var from = source == "image" ? PromptLanguage.L("来自图片", "From a picture") : PromptLanguage.L("来自贴的通知", "From the notice you pasted");
        var summary = $"{from}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n" + PromptLanguage.L("原文：", "Text: ") + MeetingLinks.MaskForDisplay(change.Said, code == "en" ? "en" : "zh")
                      + "\n" + NoticeMessages.CardLine(change, target, plan);
        return (NoticeMessages.CardTitle(change, target.Title), summary);
    }
}

/// <summary>Design 48, 4-4: the program's sentences. T102 to T106 are line I's numbers.</summary>
public static class NoticeMessages
{
    /// <summary>R5: nothing comes close, so the notice is something new.</summary>
    public static string T102() => PromptLanguage.A("日历里没有找到原来那一条。", "The original entry was not found in your calendar.");

    /// <summary>The same on the card, in the interface language.</summary>
    public static string T102Card() => PromptLanguage.L("日历里没有找到原来那一条。", "The original entry was not found in your calendar.");

    /// <summary>R5: several come close.</summary>
    public static string T103(ChangeNotice change)
    {
        var what = change.Kind switch
        {
            ChangeNoticeKind.Cancelled => PromptLanguage.A("这里写的是取消", "This calls something off"),
            ChangeNoticeKind.PutOff => PromptLanguage.A("这里写的是推迟，新时间还没说", "This puts something off, with no new time yet"),
            ChangeNoticeKind.Link => PromptLanguage.A("这里写的是换了上课链接", "This gives a new class link"),
            _ when change.OnlyPlace => PromptLanguage.A($"这里写的是换地点，换到 {change.Place}", $"This moves something to another place, {change.Place}", $"Ini menukar tempat sesuatu kepada {change.Place}"),
            _ => When(change) is { Length: > 0 } now ? PromptLanguage.A($"这里写的是改期，改到 {now}", $"This moves something to {now}", $"Ini mengubah masa sesuatu kepada {now}") : PromptLanguage.A("这里写的是改期", "This moves something"),
        };
        return PromptLanguage.A($"{what}。是下面哪一条？", $"{what}. Which of these is it about?", $"{what}. Yang mana satu daripada yang berikut?");
    }

    /// <summary>R6: the entry called off is on a card.</summary>
    public static string T104(string title, string when, ChangeNoticeKind kind) => kind == ChangeNoticeKind.PutOff
        ? PromptLanguage.A($"已放进待确认：「{title}」（{when}）推迟了，新时间还没说，先从日历拿掉，归档，不删除。确认后才会改日历。",
            $"To confirm: \"{title}\" ({when}) is put off with no new time yet, so it comes off your calendar for now and goes to the archive. Your calendar changes only after you confirm.", $"Untuk disahkan: \"{title}\" ({when}) ditangguhkan dan masa baharunya belum ditetapkan, jadi entri ini dikeluarkan daripada kalendar buat masa ini dan diarkibkan. Kalendar anda hanya berubah selepas anda mengesahkannya.")
        : PromptLanguage.A($"已放进待确认：「{title}」（{when}）取消了，从日历拿掉，归档，不删除。确认后才会改日历。",
            $"To confirm: \"{title}\" ({when}) is called off, so it comes off your calendar and goes to the archive. Your calendar changes only after you confirm.", $"Untuk disahkan: \"{title}\" ({when}) dibatalkan, jadi entri ini dikeluarkan daripada kalendar dan diarkibkan. Kalendar anda hanya berubah selepas anda mengesahkannya.");

    /// <summary>R6: what is called off is only on a card so far.</summary>
    public static string T105(string title, ChangeNoticeKind kind) => kind == ChangeNoticeKind.PutOff
        ? PromptLanguage.A($"「{title}」还在待确认里，没有写进日历。通知说它推迟了，新时间还没说；不要的话，在那张卡上点「忽略」。",
            $"\"{title}\" is still waiting to be confirmed and is not in your calendar. The notice puts it off with no new time yet; click Ignore on that card if you do not want it.", $"\"{title}\" masih menunggu untuk disahkan dan tiada dalam kalendar anda. Notis itu menangguhkannya dan masa baharunya belum ditetapkan; klik Abaikan pada kad itu jika anda tidak mahukannya.")
        : PromptLanguage.A($"「{title}」还在待确认里，没有写进日历。通知说它取消了；不要的话，在那张卡上点「忽略」。",
            $"\"{title}\" is still waiting to be confirmed and is not in your calendar. The notice calls it off; click Ignore on that card if you do not want it.", $"\"{title}\" masih menunggu untuk disahkan dan tiada dalam kalendar anda. Notis itu membatalkannya; klik Abaikan pada kad itu jika anda tidak mahukannya.");

    /// <summary>R7: only the link changes.</summary>
    public static string T106(string title) => PromptLanguage.A($"已放进待确认：给「{title}」换上新的上课链接，时间不变。确认后才会改日历。",
        $"To confirm: a new class link for \"{title}\"; the time stays. Your calendar changes only after you confirm.", $"Untuk disahkan: pautan kelas baharu untuk \"{title}\"; masanya kekal. Kalendar anda hanya berubah selepas anda mengesahkannya.");

    /// <summary>F19: what else a pasted notice has, beside the change it was taken for.</summary>
    public static string MoreInIt(int n) => n == 1
        ? PromptLanguage.A("通知里还有一条安排，要加吗？", "The notice has one more item. Add it?", "Notis itu mempunyai satu item lagi. Tambah?")
        : PromptLanguage.A($"通知里还有 {n} 条安排，要加哪条？", $"The notice has {n} more items. Which should I add?", $"Notis itu mempunyai {n} item lagi. Yang mana satu perlu saya tambah?");

    /// <summary>F19: the same while the question which entry it is stays open.</summary>
    public static string NotAdded(IReadOnlyList<string> items) => PromptLanguage.A($"通知里还有 {string.Join("；", items)}，这次没有加。",
        $"The notice also has {string.Join("; ", items)}. {(items.Count == 1 ? "It was" : "They were")} not added this time.",
        $"Notis itu juga mengandungi {string.Join("; ", items)}. Tidak ditambah kali ini.");

    public static string NoneAddNew() => PromptLanguage.A("都不是，加成新的", "None of these, add as new");

    public static string NoneOfThem() => PromptLanguage.A("都不是", "None of these");

    /// <summary>The new time in a few words; empty when the notice gives none.</summary>
    public static string When(ChangeNotice change) =>
        change.Date is { } day ? FrameMessages.When(day, change.Start, change.EndAssumed ? null : change.End, false)
        : change.Start is { } start ? change.EndAssumed || change.End is null ? start : $"{start}-{change.End}" : string.Empty;

    private static string? HadPlace(NoticeChanges.Target target) => target.Block is { } b ? PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Place : null;

    public static string CardTitle(ChangeNotice change, string title) => change.Kind switch
    {
        ChangeNoticeKind.Cancelled => PromptLanguage.L($"取消了：{title}", $"Called off: {title}", $"Dibatalkan: {title}"),
        ChangeNoticeKind.PutOff => PromptLanguage.L($"推迟了：{title}", $"Put off: {title}", $"Ditangguhkan: {title}"),
        ChangeNoticeKind.Link => PromptLanguage.L($"换了上课链接：{title}", $"New class link: {title}", $"Pautan kelas baharu: {title}"),
        _ when change.OnlyPlace => PromptLanguage.L($"换地点：{title}", $"New place: {title}", $"Tempat baharu: {title}"),
        _ => PromptLanguage.L($"改期：{title}", $"Moved: {title}", $"Dialihkan: {title}"),
    };

    /// <summary>R4: 「{标题}：原来 {0}，改到 {1}」, and what the other kinds do.</summary>
    public static string CardLine(ChangeNotice change, NoticeChanges.Target target, NoticeChanges.Plan plan)
    {
        var place = change.Place is { } at && at != target.Block?.Place ? PromptLanguage.L($"，地点 {at}", $", at {at}", $", tempat {at}") : string.Empty;
        return change.Kind switch
        {
            ChangeNoticeKind.Cancelled => PromptLanguage.L($"{target.Title}：{plan.Was}，取消了", $"{target.Title}: {plan.Was}, called off", $"{target.Title}: {plan.Was}, dibatalkan"),
            ChangeNoticeKind.PutOff => PromptLanguage.L($"{target.Title}：{plan.Was}，推迟了，新时间还没说", $"{target.Title}: {plan.Was}, put off with no new time yet", $"{target.Title}: {plan.Was}, ditangguhkan, masa baharu belum ditetapkan"),
            ChangeNoticeKind.Link => PromptLanguage.L($"{target.Title}：{plan.Was}，换了上课链接", $"{target.Title}: {plan.Was}, a new class link", $"{target.Title}: {plan.Was}, pautan kelas baharu"),
            _ when change.OnlyPlace => PromptLanguage.L($"{target.Title}：{plan.Was}，地点改成 {change.Place}{(HadPlace(target) is { Length: > 0 } old ? $"（原来是 {old}）" : string.Empty)}，时间不变",
                $"{target.Title}: {plan.Was}, now at {change.Place}{(HadPlace(target) is { Length: > 0 } was ? $" (it was {was})" : string.Empty)}; the time stays", $"{target.Title}: {plan.Was}, kini di {change.Place}{(HadPlace(target) is { Length: > 0 } dulu ? $" (asalnya {dulu})" : string.Empty)}; masanya kekal"),
            _ => PromptLanguage.L($"{target.Title}：原来 {plan.Was}，改到 {plan.Now}{place}", $"{target.Title}: was {plan.Was}, now {plan.Now}{place}", $"{target.Title}: asalnya {plan.Was}, kini {plan.Now}{place}")
                 + (plan.Over is { } over ? "\n" + FrameMessages.KeptOvernight(over, true) : string.Empty),
        };
    }
}
