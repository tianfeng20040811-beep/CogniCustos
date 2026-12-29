using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What the program does with a move that is only spoken of (<see cref="MoveSpoken"/>): nothing in the calendar changes.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The change is worked out and not made: 「小组会改到四点的话…」.</summary>
    private bool _onlyIf;

    /// <summary>It was worked out in this turn.</summary>
    private bool _wouldBe;

    /// <summary>The turn whose words only speak of a move by the program's own rules: they ask whether it would do, or hope for it. Whatever a model reads in them, nothing is written at once.</summary>
    private int _onlySpokenAt = -9;

    /// <summary>
    /// 「小组会别改到四点」: it stays, and the program says when it is; 「小组会改到四点的话，羽毛球还来得及吗」: when it would be and what it would overlap with, with a button that
    /// makes the change; "the group meeting always starts late": talk. Null when the sentence orders a change, or names nothing that is there.
    /// </summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> OnlySpokenAsync(string message, bool alone, CancellationToken ct)
    {
        if (message.Length > 120 || message.Contains('\n') || WorkNow.WantsText(message) || WorkNow.BringsText(message)) return null;
        var (kind, move) = _perhapsTo is { } perhaps ? (MoveSpoken.Kind.OnlyIf, perhaps) : MoveSpoken.Read(message, alone);
        // with a question of the program's open only a question is read: "is the group meeting still on?"
        if (kind == MoveSpoken.Kind.None || CurrentFrame is { Waiting: not "none" } && kind != MoveSpoken.Kind.Asks) return null;
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var whole = SaidWhole(message, ahead.Select(a => a.Title).ToList());
        var named = (whole.Count > 0 ? ahead.Where(a => whole.Contains(a.Title)) : ahead.Where(a => NamedIn(message, a.Title, strict: false) > 0)).ToList();
        // "so the quiz will be moved to next week ah?", and there is one quiz: Quiz 2
        if (named.Count == 0 && kind == MoveSpoken.Kind.Asks && !message.Any(SearchTerms.IsCjk))
            named = [.. ahead.Where(a => KindWord.Matches(a.Title).Any(k => Regex.IsMatch(message, $@"(?<![A-Za-z]){Regex.Escape(k.Value)}(?![A-Za-z])", Loose)))];
        if (kind == MoveSpoken.Kind.Late)
        {
            var due = named.Where(a => a.Task).ToList();
            if (due.Count == 0 && named.Count > 0 && move.Length > 0) kind = MoveSpoken.Kind.OnlyIf;   // 「小组会能晚一个小时吗」
            else return due.Count == 1 ? (Program(message, Listed(message, FrameMessages.T255(due[0].Line, FrameMessages.Bare(due[0].Title)), [due[0].Line]), "frame-day"), null) : null;
        }

        if (named.Count == 0) return null;
        Log?.Invoke($"only spoken of: {kind}");
        if (kind is not (MoveSpoken.Kind.Told or MoveSpoken.Kind.Again or MoveSpoken.Kind.Instead)) _onlySpokenAt = _turnNo;
        if (CurrentFrame is { } idle) idle.Idle++;
        var talk = ((ChatReply?)null, (RouteDecision?)new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true));   // no page of the guide is picked for it
        if (kind == MoveSpoken.Kind.Told) return talk;
        if (kind == MoveSpoken.Kind.Again) return await OneAsync(move, ct).ConfigureAwait(false);
        if (kind == MoveSpoken.Kind.Instead)
            return named.Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var only]
                ? await OneAsync(message.Any(SearchTerms.IsCjk) ? $"把{FrameMessages.Bare(only)}改到{move}" : $"move {FrameMessages.Bare(only)} to {move}", ct).ConfigureAwait(false) : null;
        if (kind is MoveSpoken.Kind.Asks or MoveSpoken.Kind.IfOff)
        {
            var now = named.Take(4).Select(a => a.Line).ToList();
            return (Program(message, Listed(message, kind == MoveSpoken.Kind.Asks ? FrameMessages.T227(now) : FrameMessages.T228(now), now), "frame-day"), null);
        }

        if (kind == MoveSpoken.Kind.Stays)
        {
            // it was moved just now, and that is what is not wanted
            // 「小组会别再改了」 leaves it as it now is (design 63, B1)
            if (!NoMore.IsMatch(message) && _lastAtOnce is { } last && _turnNo - last.Turn <= 3 && named.Any(a => a.Title == last.Title) && !RefusesAnother(message, last.Now) && TakesBackLast(PromptLanguage.A("撤销", "undo")) is { } back) return (Program(message, back, "frame-cancel"), null);
            var lines = named.Take(4).Select(a => a.Line).ToList();
            return (Program(message, Listed(message, FrameMessages.T224(lines), lines), "frame-day"), null);
        }

        var kept = (_frame, _changeAsk, _changeWhen, _lastChange);
        (_onlyIf, _wouldBe) = (true, false);
        ChatReply? would;
        try
        {
            would = await ChangeMissingAsync(move, CurrentFrame, ct).ConfigureAwait(false);
        }
        finally
        {
            _onlyIf = false;
            (_frame, _changeAsk, _changeWhen, _lastChange) = kept;
        }

        // 「我周五下午的小组会能不能往后挪一小时」 with the meeting on Wednesday: it is said as an order, and the program asks which one is meant
        if (would is not null && !_wouldBe && MoveSpoken.CanIt(message)) return await OneAsync(move, ct).ConfigureAwait(false);
        // "is it possible to move the group meeting to 3pm", and there it is (12-25)
        if (would is not null && !_wouldBe && named.Select(a => a.Line).Distinct().ToList() is [var same]) return (Program(message, Listed(message, FrameMessages.T88Line(same), [same]), "frame-day"), null);
        if ((would is null || !_wouldBe) && await WouldCardBeAsync(message, move, named.Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), ct).ConfigureAwait(false) is { } waiting) return (Program(message, waiting, "frame-day"), null);
        if (would is null || !_wouldBe) return talk;
        _heldBack = (move, _offeredTurn = _turnNo);
        return (Program(message, would with { Actions = null, Choices = [FrameMessages.LikeThat()] }, "frame-day"), null);
    }

    private static readonly Regex NoMore = new(@"再|\bagain\b|\bany\s?more\b", Loose);

    /// <summary>「小组会别改到四点」 after it was moved to another day at three: four o'clock was never done, so nothing is taken back.</summary>
    private bool RefusesAnother(string message, string now)
    {
        var start = Regex.Match(now, @"(?<h>\d{1,2}):(?<m>\d{2})");
        var hours = IntentFrame.AllTimes(message).Concat(BareHourIn(message) is { } bare ? IntentFrame.AllTimes((bare.Any(SearchTerms.IsCjk) ? "下午" : string.Empty) + bare + (bare.Any(SearchTerms.IsCjk) ? string.Empty : "pm")) : [])
            .Select(t => t.Start).Where(t => t.Length == 5).ToList();
        if (hours.Count > 0 && start.Success && !hours.Any(h => int.Parse(h[..2], CultureInfo.InvariantCulture) % 12 == int.Parse(start.Groups["h"].Value, CultureInfo.InvariantCulture) % 12 && h[3..] == start.Groups["m"].Value)) return true;
        var days = ImageEvents.DatesIn(message, FrameClock().Date);
        return days.Count > 0 && !days.Any(d => Regex.IsMatch(now, $@"(?<![\d:]){d.Date.Day}(?:日|\s\p{{L}})"));
    }

    /// <summary>The same for a card that still waits: "if it moves to 5pm, will I still make lunch with Mia?" of the haircut under To confirm.</summary>
    private async Task<ChatReply?> WouldCardBeAsync(string message, string move, List<string> names, CancellationToken ct)
    {
        if (names is not [var one] || await StandsNowAsync(one, null, _turnNo, ct).ConfigureAwait(false) is not { Card: not null, Task: false, Start: { } start, End: { } end } thing) return null;
        var today = FrameClock().Date;
        var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(move, today), today);
        var day = ImageEvents.DatesIn(spelled, today) is [var said0] ? said0.Date.Date : thing.Day.Date;
        TimeOnly at;
        if (IntentFrame.AllTimes(spelled) is [var typed, ..] && !typed.AmPmUnclear && TimeOnly.TryParse(typed.Start, CultureInfo.InvariantCulture, out var hour)) at = hour;
        else if (BareHourIn(move) is { } bare && SaidClock(bare) is var (h, m) && h is >= 0 and < 24) at = new TimeOnly(h < 12 && start.Hour >= 12 ? h + 12 : h, m);
        else if (ShiftSaid(move) is { } by) at = start.Add(by.Time);
        else if (day != thing.Day.Date) at = start;
        else return null;
        var until = at.Add(end.ToTimeSpan() - start.ToTimeSpan());
        var rows = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.Day.Date == day && !string.Equals(PlannerTools.SplitPlace(a.Title).Title.Trim(), PlannerTools.SplitPlace(one).Title.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var over = rows.Where(a => FxClock(FxHours.Match(a.Line).Groups["a"]) is { } from && from < until && (FxClock(FxHours.Match(a.Line).Groups["b"]) ?? from) > at).ToList();
        var told = over.Count > 0 ? over : rows.Where(a => NamedIn(_typed ?? message, a.Title, strict: false) > 0).ToList();
        return FrameReply(FrameMessages.T225(one, FrameMessages.When(day, at.ToString("HH:mm", CultureInfo.InvariantCulture), until.ToString("HH:mm", CultureInfo.InvariantCulture), false), over.Count > 0,
            told.Count == 0 ? null : string.Join(PromptLanguage.A("；", "; "), told.Take(4).Select(a => a.Line)), false));
    }

    /// <summary>When the entry would be, what it would overlap with, or how it goes with the other things the sentence names.</summary>
    private async Task<ChatReply> WouldBeAsync(ChangeTarget t, ScheduleBlock block, DateTime date, string start, string end, string? place, CancellationToken ct)
    {
        _dayListed = [FrameMessages.DayLine(t.Date, t.Start, t.End, t.Title)];   // "that day", "it" behind it
        _wouldBe = date.Date != t.Date.Date || start != t.Start || end != t.End || place is not null;
        _wouldBeAt = (t.Title, date.Date, start, end, false, _turnNo);
        var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string Line(ScheduleBlock b) => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b));
        var others = (await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).Where(b => b.Id != block.Id && b.Start is { Length: 5 }).ToList();
        var over = start.Length != 5 ? [] : others.Where(b => string.CompareOrdinal(b.Start, end.Length == 5 ? end : start) < 0 && string.CompareOrdinal(b.End is { Length: 5 } ? b.End : b.Start, start) > 0).ToList();
        var said = over.Count > 0 ? over : others.Where(b => NamedIn(_typed ?? string.Empty, b.Title, strict: false) > 0).ToList();
        return FrameReply(FrameMessages.T225(t.Title, FrameMessages.When(date, start.Length == 0 ? null : start, end.Length == 0 ? null : end, start.Length == 0) + FrameMessages.AtPlace(place), over.Count > 0,
            said.Count == 0 ? null : string.Join(PromptLanguage.A("；", "; "), said.Take(4).Select(Line)), start.Length == 0));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-24: 「小组会别改到四点」, "the group meeting is not pushed back": nothing changes, and when it is.</summary>
    public static string T224(IReadOnlyList<string> lines) => lines is [var one]
        ? PromptLanguage.A($"没有改，还是：{one}。", $"Nothing was changed. It is still: {one}.", $"Tiada apa-apa diubah. Masih: {one}.")
        : PromptLanguage.A("没有改，还是：", "Nothing was changed. It is still:", "Tiada apa-apa diubah. Masih:") + "\n" + string.Join("\n", lines.Select(l => "- " + l));

    /// <summary>12-24: a move that may come, worked out and not made.</summary>
    public static string T225(string title, string when, bool clash, string? lines, bool allDay) =>
        PromptLanguage.A($"要是这样改，「{Bare(title)}」就是 {when}。", $"If so, \"{Bare(title)}\" would be on {when}. ", $"Jika diubah begitu, \"{Bare(title)}\" akan jatuh pada {when}. ")
        + (lines is null ? allDay ? string.Empty : PromptLanguage.A("那个时间没有别的安排。", "Nothing else is on at that time. ", "Tiada entri lain pada masa itu. ")
            : clash ? PromptLanguage.A($"会撞上：{lines}。", $"It would overlap with {lines}. ", $"Entri itu akan bertindih dengan {lines}. ") : PromptLanguage.A($"不冲突：{lines}。", $"No clash: {lines}. ", $"Tidak bertindih: {lines}. "))
        + PromptLanguage.A("日历现在没有改。", "The calendar is not changed.", "Kalendar tidak diubah.");

    /// <summary>The same for a task: its deadline.</summary>
    public static string T226(string title, string due) => PromptLanguage.A($"要是这样改，「{Bare(title)}」的截止就是 {due}。现在没有改。", $"If so, \"{Bare(title)}\" would be due {due}. It is not changed.", $"Jika diubah begitu, tarikh akhir \"{Bare(title)}\" ialah {due}. Buat masa ini tarikhnya tidak diubah.");

    /// <summary>12-24: whether it will be moved: what the calendar has, and that it does not say so.</summary>
    public static string T227(IReadOnlyList<string> lines) => (lines is [var one] ? PromptLanguage.A($"日历里还是：{one}。", $"The calendar still has: {one}. ", $"Dalam kalendar masih: {one}. ")
            : PromptLanguage.A("日历里还是：", "The calendar still has:", "Dalam kalendar masih:") + "\n" + string.Join("\n", lines.Select(l => "- " + l)) + "\n")
        + PromptLanguage.A("会不会变，日历里看不出来，要看通知。", "It can't tell whether that will change. Check the notice.", "Kalendar tidak dapat menunjukkan sama ada perkara ini akan berubah. Semak notis.");

    /// <summary>12-25: whether something may be handed in late: the lecturer says so, not the program.</summary>
    public static string T255(string line, string title) => System.Text.RegularExpressions.Regex.IsMatch(title, @"还.{0,6}(?:书|图书)|图书馆|\b(?:return|library)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)
        // 12-26: a book of the library is no work for the lecturer
        ? PromptLanguage.A($"能不能晚点还，要问图书馆，我这里看不出来。现在还是：{line}。可以晚还，就说「把{title}改到」哪一天，我就改。",
            $"Whether you can keep it longer is up to the library; I can't see that here. It is still: {line}. If they agree, say \"move {title} to\" the new day and I'll change it.",
            $"Sama ada anda boleh memulangkannya lewat perlu ditanya kepada perpustakaan; saya tidak dapat mengetahuinya di sini. Buat masa ini masih: {line}. Jika dibenarkan, taip \"alihkan {title} ke\" dan tarikh baharunya, dan saya akan mengubahnya.")
        : PromptLanguage.A($"能不能晚交，要问老师，我这里看不出来。现在还是：{line}。老师同意了，就说「把{title}改到」哪一天，我就改。",
        $"Whether you can hand it in late is up to your lecturer; I can't see that here. It is still: {line}. If they agree, say \"move {title} to\" the new day and I'll change it.",
        $"Hal penghantaran lewat perlu ditanya kepada pensyarah; saya tidak dapat mengetahuinya di sini. Buat masa ini masih: {line}. Jika dibenarkan, taip \"alihkan {title} ke\" dan tarikh baharunya, dan saya akan mengubahnya.");

    /// <summary>12-24: 「小组会取消的话，我就去打球」: it is still there, and how it is taken out once it is called off.</summary>
    /// <summary>A model spoke of an hour the entry does not have.</summary>
    public static string T231(string line, bool asked = true) => asked
        ? PromptLanguage.A($"这一轮没有改动。日历里现在是：{line}。要改的话，说改到哪天、几点。", $"Nothing was changed just now. The calendar has: {line}. To change it, say the new day or time.", $"Tiada apa-apa diubah kali ini. Dalam kalendar: {line}. Untuk mengubahnya, nyatakan hari atau masa baharu.")
        : PromptLanguage.A($"日历里是：{line}。", $"The calendar has: {line}.", $"Dalam kalendar: {line}.");

    /// <summary>The time between two entries of one day.</summary>
    public static string T233(int minutes, IReadOnlyList<string> lines)
    {
        var (h, m) = (Math.Abs(minutes) / 60, Math.Abs(minutes) % 60);
        var zh = (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty);
        var en = (h > 0 ? $"{h} hour{(h == 1 ? string.Empty : "s")}" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minute{(m == 1 ? string.Empty : "s")}" : string.Empty);
        var ms = (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty);
        return (minutes > 0 ? PromptLanguage.A($"中间有 {zh}：", $"{en} between them:", $"Ada {ms} di antaranya:")
            : minutes == 0 ? PromptLanguage.A("中间没有空，一个结束另一个就开始：", "There is no time between them; one starts when the other ends:", "Tiada masa di antaranya; satu bermula sebaik sahaja yang satu lagi tamat:")
            : PromptLanguage.A($"这两件有 {zh} 是重叠的：", $"They overlap by {en}:", $"Kedua-duanya bertindih selama {ms}:")) + "\n- " + string.Join("\n- ", lines);
    }

    /// <summary>The nearest of those just listed.</summary>
    public static string T234(IReadOnlyList<string> lines) => PromptLanguage.A($"最先的是：{string.Join("；", lines)}。", $"The first is: {string.Join("; ", lines)}.", $"Yang pertama: {string.Join("; ", lines)}.");

    /// <summary>To what hour an entry should go: how it stands and what else is on that day.</summary>
    public static string T236(string line, IReadOnlyList<string> beside) => PromptLanguage.A($"现在是：{line}。", $"Right now: {line}.", $"Sekarang: {line}.")
        + (beside.Count == 0 ? PromptLanguage.A("那天没有别的安排。", " Nothing else is on that day.", " Tiada entri lain pada hari itu.")
            : PromptLanguage.A($"那天还有：{string.Join("；", beside)}。", $" Also on that day: {string.Join("; ", beside)}.", $" Pada hari itu juga ada: {string.Join("; ", beside)}."))
        + "\n" + PromptLanguage.A("说改到几点或哪天，就改。", "Tell me the new time or day and I'll change it.", "Beritahu saya masa atau hari baharu, dan saya akan mengubahnya.");

    /// <summary>What was changed last.</summary>
    public static string T237(string title, string was, string now) => PromptLanguage.A($"刚才把「{Shown(title)}」从 {was} 改到了 {now}。", $"The last change: \"{Shown(title)}\" went from {was} to {now}.", $"Perubahan terakhir: \"{Shown(title)}\" diubah daripada {was} kepada {now}.");

    public static string T238(bool changed) => changed ? PromptLanguage.A("这次对话里还没有改过日历或任务。", "Nothing in the calendar or the tasks was changed in this conversation yet.", "Belum ada apa-apa dalam kalendar atau tugas yang diubah dalam perbualan ini.")
        : PromptLanguage.A("这次对话里还没有加过东西。", "Nothing was added in this conversation yet.", "Belum ada apa-apa yang ditambah dalam perbualan ini.");

    public static string T241() => PromptLanguage.A(
        $"能。说清楚什么事、哪天、几点就行，比如「明天下午三点小组会」：我放一张卡片，你点「{InterfaceNames.Confirm}」才写进日历。改时间就说「把小组会改到周五」，当场改好，可以撤销。",
        $"Yes. Say what, which day and what time, for example \"group meeting tomorrow at 3pm\". You get a card, and it goes into your calendar when you press \"{InterfaceNames.Confirm}\". To move something, say \"move the group meeting to Friday\": it is changed at once, and you can undo it.",
        $"Boleh. Sebut perkaranya, hari dan masanya, contohnya \"mesyuarat kumpulan esok pukul 3 petang\". Anda akan mendapat satu kad, dan entri itu ditulis ke dalam kalendar apabila anda menekan \"{InterfaceNames.Confirm}\". Untuk mengubah masa, taip \"alihkan mesyuarat kumpulan ke hari Jumaat\": masanya diubah serta-merta dan boleh dibuat asal.");

    public static string T235() => PromptLanguage.A("那个时间没有别的安排。", "Nothing else is at that time.", "Tiada entri lain pada masa itu.");

    /// <summary>"Thanks", with the cards of the answer before it still waiting (design 63, A2).</summary>
    public static string T232(int waiting = 0, bool task = false) => PromptLanguage.A("不客气。", "You're welcome.", "Sama-sama.") + waiting switch
    {
        0 => string.Empty,
        1 => PromptLanguage.A($"这条还在等你确认：点卡片上的「{InterfaceNames.Confirm}」才写进{(task ? "任务" : "日历")}。", $" One thing is still waiting: click \"{InterfaceNames.Confirm}\" on the card to write it.",
            $" Satu perkara masih menunggu: klik \"{InterfaceNames.Confirm}\" pada kad itu untuk menulisnya."),
        _ => PromptLanguage.A($"还有 {waiting} 条在等你确认：点各自卡片上的「{InterfaceNames.Confirm}」才写进去。", $" {waiting} cards are still waiting: click \"{InterfaceNames.Confirm}\" on each one to write it.",
            $" {waiting} kad masih menunggu: klik \"{InterfaceNames.Confirm}\" pada setiap satu untuk menulisnya.")
    };

    /// <summary>What to revise first: by the days.</summary>
    public static string T230(IReadOnlyList<string> lines) => lines is [var one]
        ? PromptLanguage.A($"按日子，先准备这一件：{one}。", $"Going by the dates, this one first: {one}.", $"Mengikut tarikh, dahulukan yang ini: {one}.")
        : PromptLanguage.A("按日子，最近的先来：", "Going by the dates, the nearest first:", "Mengikut tarikh, yang paling dekat dahulu:") + "\n- " + string.Join("\n- ", lines);

    /// <summary>Everything of a day is to be moved or taken out at once.</summary>
    public static string T229(string? one) => PromptLanguage.A($"一次只能改一条，这次什么都没有改。说清是哪一条、改到什么时候，比如「把{one ?? "小组会"}改到后天」；要删的，在日历里点开它删。",
        $"Entries are changed one at a time, so nothing was changed. Say which one and when, for example \"move {one ?? "the group meeting"} to Sunday\"; to delete one, click it in the calendar.",
        $"Entri diubah satu demi satu, jadi tiada apa-apa diubah. Nyatakan entri yang mana dan bila, contohnya \"alihkan {one ?? "mesyuarat kumpulan"} ke hari Ahad\"; untuk memadam, klik entri itu dalam kalendar.");

    public static string T228(IReadOnlyList<string> lines) => (lines is [var one] ? PromptLanguage.A($"日历里现在还有：{one}。", $"It is still in the calendar: {one}. ", $"Entri ini masih ada dalam kalendar: {one}. ")
            : PromptLanguage.A("日历里现在还有：", "Still in the calendar:", "Masih ada dalam kalendar:") + "\n" + string.Join("\n", lines.Select(l => "- " + l)) + "\n")
        + PromptLanguage.A("真取消了，就到日历页把它删掉。", "Once it is cancelled, delete it on the Calendar page.", "Selepas dibatalkan, padam entri itu di halaman Kalendar.");

    /// <summary>12-25: 「好的」 behind a change that was only worked out.</summary>
    public static string T257() => PromptLanguage.A($"日历还没有改。要这样改，就点「{LikeThat()}」。", $"The calendar is not changed yet. To change it, press \"{LikeThat()}\".", $"Kalendar belum diubah. Untuk mengubahnya, klik \"{LikeThat()}\".");

    public static string LikeThat() => PromptLanguage.A("就这样改", "Change it like that", "Ubah seperti itu");
}
