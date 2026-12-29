using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: the plain sentences a small model may write for the student's words, answered by the program: <see cref="PlainRead"/> reads the sentence, and the calendar, the tasks, the waiting cards
/// and the course plans are looked up here. No model is asked. What is not understood gives null, and the older rules go on.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The one way in, for a plain sentence. Null: it is none of these.</summary>
    private async Task<ChatReply?> PlainAskedAsync(string plain, CancellationToken ct)
    {
        if (plain.Length > 300 || plain.Contains('\n')) return null;
        if (PlainRead.Of(plain) is { } said)
        {
            return said.What switch
            {
                "start" => await PaStartAsync(plain, said, ct).ConfigureAwait(false),
                "drop" => await PaDropAsync(plain, said, ct).ConfigureAwait(false),
                "place" => await PaPlaceAsync(plain, said, ct).ConfigureAwait(false),
                "clash" => await PaClashAsync(plain, said, ct).ConfigureAwait(false),
                "todo" => await PaToDoAsync(plain, ct).ConfigureAwait(false),
                "after" => await PaAfterAsync(plain, said, ct).ConfigureAwait(false),
                "next" => await PaNextAsync(plain, ct).ConfigureAwait(false),
                "lead" => await PaLeadAsync(plain, said, ct).ConfigureAwait(false),
                _ => null,
            };
        }

        return PlainRead.Adds(plain) is { } made ? await PaAddAsync(plain, made, ct).ConfigureAwait(false) : await PaPlanAsync(plain, ct).ConfigureAwait(false);
    }

    // ---------- the things there are ----------

    /// <summary>An entry, a waiting card or an open task, with the line the other answers have for it.</summary>
    private sealed record PaThing(ChangeTarget At, string Line, bool Own = true)
    {
        public string Name => RkName(At.Title);
        public bool Task => At.Task is not null || At.Due;
        public bool Waits => At.ProposalId is not null;
        public DateTime From => At.Date.Date + (At.Start.Length > 0 && TimeOnly.TryParse(At.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s) ? s.ToTimeSpan() : TimeSpan.Zero);
    }

    /// <summary>All of them from today on, by day and hour; tasks without a day, or past it, stand at the end.</summary>
    private async Task<List<PaThing>> PaAllAsync(CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static string? Some(string? s) => string.IsNullOrEmpty(s) ? null : s;
        var today = FrameClock().Date;
        var all = new List<PaThing>();
        foreach (var b in await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(366)), ct).ConfigureAwait(false))
            if (DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                all.Add(new PaThing(new ChangeTarget(null, PlannerTools.Told(b), day, b.Start ?? string.Empty, b.End ?? string.Empty, Block: b), FrameMessages.DayLine(day, Some(b.Start), Some(b.End), PlannerTools.Told(b)) + MoveNote(b)));
        var waiting = Gate.Pending();
        foreach (var w in CalendarWaiting.Items(waiting, DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(366))).Where(w => SeSees(w.ProposalId, reader: false)))   // Series.cs
            all.Add(new PaThing(new ChangeTarget(w.ProposalId, w.Title, w.Day.ToDateTime(TimeOnly.MinValue), Clock(w.Start) ?? string.Empty, Clock(w.End) ?? string.Empty, Due: w.Kind == "task"), WaitingLine(w), waiting.FirstOrDefault(p => p.Id == w.ProposalId)?.Changes.Count == 1));
        foreach (var t in (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done))
        {
            var dated = TaskDue.TryParse(t.Due, out var on, out var at);
            all.Add(new PaThing(new ChangeTarget(null, t.Title, dated ? on.ToDateTime(TimeOnly.MinValue) : DateTime.MaxValue.Date, dated ? Clock(at) ?? string.Empty : string.Empty, string.Empty, Task: t), dated ? DayMessages.DueLine(t) + MoveNote(t) : FrameMessages.Shown(t.Title)));
        }

        return all.OrderBy(a => a.From).ThenBy(a => a.Task).ToList();
    }

    private static string PaBare(string name) => Regex.Replace(name, @"[\s\p{P}\p{S}]+", string.Empty).ToLowerInvariant();

    /// <summary>Those of the name: the very same first; then "Team lunch on Wed 10 Mar", 「周三的组会」 with its day; then a name said more freely.</summary>
    private List<PaThing> PaNamed(string said, IReadOnlyList<PaThing> all)
    {
        List<PaThing> Same(string name) => all.Where(a => PaBare(a.Name).Length > 0 && (PaBare(a.Name) == PaBare(name) || PaBare(a.At.Title) == PaBare(name))).ToList();
        List<PaThing> Freely(string name)
        {
            name = Regex.Replace(name.Trim(), @"^(?:the|my|our)\s+|^(?:我的|那个|这个)", string.Empty, Loose).Trim();
            if (name.Length < 2) return [];
            if (Same(name) is { Count: > 0 } same) return same;
            var names = all.Select(a => a.Name).Distinct(StringComparer.Ordinal).ToList();
            var called = OneCalled(name, names) ?? LooselyCalled(name, names);
            return called is not null ? all.Where(a => a.Name == called).ToList() : all.Where(a => OtherTongue.Alike(name, a.Name)).ToList();
        }

        if (Same(said) is { Count: > 0 } exact) return exact;
        if (PaDayOff(said) is var (rest, day) && Freely(rest).Where(a => a.At.Date.Date == day).ToList() is { Count: > 0 } ofDay) return ofDay;
        return Freely(said);
    }

    private (string Name, DateTime Day)? PaDayOff(string said)
    {
        var today = FrameClock().Date;
        foreach (var form in new[] { @"^(?<n>.{2,}?),?\s+on\s+(?<d>.{3,30})$", @"^(?<d>[^的]{2,16}?)的(?<n>.{2,})$", @"^(?<d>(?:(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号]|今天|明天|后天))(?<n>.{2,})$" })
            if (Regex.Match(said, form, Loose) is { Success: true } m && PaDay(m.Groups["d"].Value, today) is { } day) return (m.Groups["n"].Value.Trim(), day);
        return null;
    }

    private static DateTime? PaDay(string words, DateTime today) =>
        ImageEvents.DatesIn(RelativeDates.SpelledOut(words, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var one] ? one : IntentFrame.DayOnly(words, today)?.Date.Date;

    /// <summary>A word for something with an hour of its own. "What comes after Q?" asks nothing of the calendar.</summary>
    private static readonly Regex PaEvent = new(@"课|会议?$|讲座|考试|小测|期[中末]|聚餐|吃饭|[早午晚]饭|见面|面试|训练|练习|培训|比赛|活动|作业|报告|展示|汇报|约|牙医|医生|球$|健身|瑜伽|生日|理发|剪头|\b(?:class|lesson|lecture|meeting|exam|quiz|test|midterm|final|lab|tutorial|seminar|workshop|appointment|dentist|doctor|haircut|practice|training|talk|breakfast|lunch|dinner|party|interview|presentation|match|game|session|rehearsal|call|trip|birthday|report|assignment|briefing)s?\b", Loose);

    /// <summary>Not in the calendar: said so, unless the words may as well be about a course ("what comes after the midterm" stands in a plan) or about anything at all.</summary>
    private ChatReply? PaNotThere(string message, string name, string? tail = null, bool sure = false)
    {
        if (!sure && (!PaEvent.IsMatch(name) || KnowledgeStore is { } kb && Plans(PaDocuments(kb), kb).SelectMany(p => p.Pages).Any(h => PlanTable.Has(h.Text ?? h.Snippet, PlanTable.Even(name))))) return null;
        return Program(message, FrameReply(FrameMessages.T318(name, tail)), "plain-asked");
    }

    // ---------- what is asked of the calendar ----------

    private async Task<ChatReply?> PaClashAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        var its = PaNamed(said.Thing, await PaAllAsync(ct).ConfigureAwait(false));
        if (its.Count == 0) return PaNotThere(message, said.Thing, sure: true);
        if (its.All(i => i.Task)) return Program(message, Listed(message, FrameMessages.T319Task(its[0].Line), [its[0].Line]), "plain-asked");
        // "does that clash w anything", right after a change of it was put to wait: its new hours
        var changing = new HashSet<string>(StringComparer.Ordinal);
        its = its.Where(i => !i.Task).Select(i =>
        {
            var (d9, s9, e9) = NowOf(i);
            if (d9 == i.At.Date.Date && s9 == i.At.Start && e9 == i.At.End) return i;
            var moved = i with { At = i.At with { Date = d9, Start = s9, End = e9 } };
            changing.Add(PaWhen(moved));
            return moved;
        }).ToList();
        string When9(PaThing i) => PaWhen(i) + (changing.Contains(PaWhen(i)) ? PromptLanguage.A("（改动确认以后）", " (once the change is confirmed)", " (selepas perubahan disahkan)") : string.Empty);
        var (hits, days) = (new List<(PaThing Its, List<string> Others)>(), new List<string>());
        foreach (var it in its.Take(20))
        {
            var day = DateOnly.FromDateTime(it.At.Date);
            var blocks = await Schedule.ListRangeAsync(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
            var mine = it.At.Block is { } b ? "entry:" + b.Id.ToString(CultureInfo.InvariantCulture) : "waiting:" + it.At.ProposalId;
            var found = ScheduleClash.Find(day, TimeOnly.TryParse(it.At.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var s) ? s : null, TimeOnly.TryParse(it.At.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e) ? e : null,
                CalendarItems.Build([], blocks, day, day), CalendarWaiting.Items(Gate.Pending().Where(p => !(p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c9] && it.At.Block is { } own9 && IdOf(c9.Payload) == own9.Id)), day, day), mine);
            if (found.Count > 0) hits.Add((it, found.Select(h => FrameMessages.DayLine(it.At.Date, Clock(h.Start), Clock(h.End), h.Title) + (h.Waiting ? DayMessages.T177() : string.Empty)).ToList()));
            // what has no hour takes no time, and may still matter that day; to one that is all day everything of that day is told
            days.AddRange(blocks.Where(o => o.Id != it.At.Block?.Id && (it.At.Start.Length == 0 || string.IsNullOrEmpty(o.Start))).Select(o => FrameMessages.DayLine(it.At.Date, string.IsNullOrEmpty(o.Start) ? null : o.Start, string.IsNullOrEmpty(o.End) ? null : o.End, PlannerTools.Told(o))));
        }

        var name = FrameMessages.Shown(its[0].Name);
        string answer;
        if (hits.Count > 0) answer = FrameMessages.T319Yes(name, hits.Select(h => When9(h.Its)).ToList()) + string.Concat(hits.SelectMany(h => h.Others).Distinct().Select(l => "\n- " + l));
        else if (its.All(i => i.At.Start.Length == 0)) return Program(message, Listed(message, FrameMessages.T319AllDay(name, FrameMessages.Day(its[0].At.Date), days), [its[0].Line]), "plain-asked");
        else answer = FrameMessages.T319No(name, its.Select(When9).ToList());
        if (days.Count > 0) answer += "\n" + FrameMessages.T319Beside(days.Distinct().ToList());
        return Program(message, Listed(message, answer, hits.Count > 0 ? [hits[0].Its.Line, .. hits.SelectMany(h => h.Others)] : its.Select(i => i.Line).ToList()), "plain-asked");
    }

    private static string PaWhen(PaThing it) => FrameMessages.When(it.At.Date, it.At.Start.Length == 0 ? null : it.At.Start, it.At.End.Length == 0 ? null : it.At.End, it.At.Start.Length == 0);

    private async Task<ChatReply?> PaToDoAsync(string message, CancellationToken ct)
    {
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.Task).ToList();
        var (open, waiting) = (all.Where(a => !a.Waits).ToList(), all.Where(a => a.Waits).ToList());
        var today = FrameClock().Date;
        var lines = open.Select(a => a.Line + (a.At.Task is { } its && DoneWaits(its) ? FrameMessages.T274DoneWaits() : string.Empty) + (a.At.Date.Date < today ? FrameMessages.T320Past() : a.At.Date.Date == DateTime.MaxValue.Date ? FrameMessages.T320NoDay() : string.Empty)).ToList();
        // "what else i need to do this week": what is due by then stands first, and the rest behind it (12-28)
        if (open.Count > 0 && FtDueBy(_meant?.Typed ?? _rawSaid ?? message, today) is var (until9, zhBy, enBy) && open.Count(a => a.At.Date.Date <= until9) is var by9 && by9 < open.Count)
        {
            var (now9, later9) = (lines.Take(by9).ToList(), lines.Skip(by9).Take(MostFound).ToList());
            var told9 = (by9 == 0 ? FrameMessages.T458(zhBy, enBy) : FrameMessages.T459(zhBy, enBy) + string.Concat(now9.Select(l => "\n- " + l))) + "\n" + FrameMessages.T460() + string.Concat(later9.Select(l => "\n- " + l));
            return Program(message, Listed(message, told9, [.. open.Take(MostFound).Select(a => a.Line)]), "plain-asked");
        }

        var answer = lines.Count == 0 ? FrameMessages.T320None() : FrameMessages.T320(lines.Count) + string.Concat(lines.Take(MostFound).Select(l => "\n- " + l)) + (lines.Count > MostFound ? "\n" + FrameMessages.T320More(lines.Count - MostFound) : string.Empty);
        if (waiting.Count > 0) answer += "\n" + FrameMessages.T320Waiting() + string.Concat(waiting.Take(MostFound).Select(a => "\n- " + a.Line));
        return Program(message, Listed(message, answer, open.Concat(waiting).Take(MostFound).Select(a => a.Line).ToList()), "plain-asked");
    }

    private async Task<ChatReply?> PaAfterAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var its = PaNamed(said.Thing, all);
        if (its.Count == 0) return PaNotThere(message, said.Thing);
        var it = its.FirstOrDefault(i => !i.Task) ?? its[0];
        if (it.Task && it.At.Date.Date == DateTime.MaxValue.Date) return null;
        // a task stands for its whole day
        var from = it.Task ? it.At.Date.Date.AddDays(1).AddMinutes(-1) : it.From;
        var next = all.FirstOrDefault(a => !a.Task && a != it && (a.From > from || a.From == from && all.IndexOf(a) > all.IndexOf(it)));
        var name = FrameMessages.Shown(it.Name);
        var when = it.Task ? FrameMessages.Day(it.At.Date) : PaWhen(it);
        if (next is not null) _twoTold = (it.Line, next.Line, _turnNo);   // 「中间隔多久」 is asked of the two
        return Program(message, next is null ? Listed(message, FrameMessages.T321None(name, when), [it.Line]) : Listed(message, FrameMessages.T321(name, when, next.Line), [next.Line]), "plain-asked");
    }

    private async Task<ChatReply?> PaNextAsync(string message, CancellationToken ct)
    {
        var now = FrameClock();
        var ahead = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.From > now).ToList();
        if (ahead.Count == 0) return Program(message, Listed(message, FrameMessages.T322None(), []), "plain-asked");
        // the next one of the calendar; a card that would come before it is told as well, for it is not in the calendar yet
        var next = ahead.FirstOrDefault(a => !a.Waits);
        var sooner = ahead[0].Waits ? ahead[0] : null;
        var answer = next is null ? FrameMessages.T322None() : FrameMessages.T322(next.Line);
        if (sooner is not null) answer += "\n" + FrameMessages.T322Waiting(sooner.Line);
        // a task that is due by then comes before it as well (12-28)
        if (next is not null && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.Task && !a.Waits && a.At.Date.Date <= next.From.Date).ToList() is { Count: > 0 } dues) answer += "\n" + FrameMessages.T461() + string.Concat(dues.Take(3).Select(d => "\n- " + d.Line));
        return Program(message, Listed(message, answer, next is null ? [sooner!.Line] : [next.Line]), "plain-asked");
    }

    /// <summary>How early a reminder comes is one setting (T32): said for the thing that is named, whatever stands in its name ("Talk at 5").</summary>
    private async Task<ChatReply?> PaLeadAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        if (CurrentFrame is { Waiting: not "none" }) return null;
        var its = PaNamed(said.Thing, await PaAllAsync(ct).ConfigureAwait(false));
        if (its.Count == 0) return PaNotThere(message, said.Thing);
        var it = its.FirstOrDefault(i => !i.Task) ?? its[0];
        var (now, asked) = (LeadNow(), PlainRead.Minutes(said.Words, LeadMinutes));
        var how = it.Task ? FrameMessages.T217() : it.At.Start.Length == 0 ? FrameMessages.T13() : asked == now ? FrameMessages.T32Same(now) : FrameMessages.T32(FrameMessages.T323Span(said.Words), now);
        var reply = Listed(message, FrameMessages.T88Line(it.Line) + "\n" + how, [it.Line]);
        return Program(message, it.Task || it.At.Start.Length == 0 || asked == now ? reply : WithSettingsButton(reply, ReminderSettingsAction), "plain-asked");
    }

    // ---------- what is changed ----------

    /// <summary>"Start the meeting 30 minutes earlier": only the start moves; the end stays as it is.</summary>
    private async Task<ChatReply?> PaStartAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        var its = PaNamed(said.Thing, await PaAllAsync(ct).ConfigureAwait(false));
        if (its.Count == 0) return PaNotThere(message, said.Thing, FrameMessages.T318Unchanged(), sure: true);
        if (its.All(i => i.Task)) return Program(message, FrameReply(FrameMessages.T324Task(its[0].Line)), "plain-asked");
        its = its.Where(i => !i.Task).ToList();
        // one name on several days at the same hours: the day is asked, and the change is the same for each
        var several = its.Count > 1 && its.All(i => i.Own && i.At.Start == its[0].At.Start && i.At.End == its[0].At.End && i.At.Start.Length > 0);
        if (!several && PaWhichOne(message, its) is { } which) return which;
        var it = its[0].At;
        // a change of it that waits is what the student said last: its hours count
        var moved = it.Block is { } b ? Gate.Pending().FirstOrDefault(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c] && IdOf(c.Payload) == b.Id)?.Changes[0].Payload : null;
        var (start, end) = moved is null ? (it.Start, it.End) : (Field(moved, "start"), Field(moved, "end"));
        var name = FrameMessages.Shown(its[0].Name);
        if (start.Length == 0 || !TimeOnly.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)) return Program(message, Listed(message, FrameMessages.T324AllDay(name, FrameMessages.Day(it.Date)), [its[0].Line]), "plain-asked");
        if (PlainRead.Minutes(said.Words, LeadMinutes) is not (> 0 and var by)) return null;
        var to = from.ToTimeSpan() + TimeSpan.FromMinutes(said.Later ? by : -by);
        if (to < TimeSpan.Zero || to >= TimeSpan.FromDays(1) || end.Length > 0 && TimeOnly.TryParse(end, CultureInfo.InvariantCulture, DateTimeStyles.None, out var until) && until > from && to >= until.ToTimeSpan())
            return Program(message, Listed(message, FrameMessages.T324Cannot(name, PaWhen(its[0]), to < TimeSpan.Zero), [its[0].Line]), "plain-asked");
        var at = TimeOnly.FromTimeSpan(to).ToString("HH:mm", CultureInfo.InvariantCulture);
        var order = PromptLanguage.L($"把它改到{at}到{end}。", $"Move it to {at}-{end}.");
        var change = new PendingRevision(end.Length == 0 ? PromptLanguage.L($"把它改到{at}。", $"Move it to {at}.") : order, null, null, at, end.Length == 0 ? null : end, end.Length == 0, null);
        return several ? PaPick(message, its, change) : Program(message, await ChangeTargetAsync(it, change, its[0].Name, message, ct).ConfigureAwait(false), "plain-asked");
    }

    /// <summary>The same change of one of several: the buttons and the words after them are those of every other change (T41).</summary>
    private ChatReply PaPick(string message, IReadOnlyList<PaThing> its, PendingRevision change)
    {
        var open = CurrentFrame;
        var f = open ?? NewFrame("typed", message);
        if (open is null) f.Waiting = "which";
        var targets = its.Take(MostPicks).Select(i => i.At).ToList();
        _lastChange = new LastChange(message, its[0].Name, null, _turnNo);
        _changeAsk = new ChangeAsk(its[0].Name, change, targets, open is null, change) { Turn = _turnNo, FrameId = f.Id };
        return Program(message, FrameReply(FrameMessages.T41(its.Count, its[0].Name), targets.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, WhenShown(t)), Act(f, "c1:pick:" + i))).Append(new ChatAction(FrameMessages.NoNeed(), Act(f, "no"))).ToList()), "plain-asked");
    }

    /// <summary>「羽毛球的地点写体育馆」, "Set the place of badminton to the sports hall.": of a card or an entry; a place is no part of the name, and a full stop no part of the place.</summary>
    private async Task<ChatReply?> PaPlaceAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).ToList();
        var cuts = said.Thing.Length > 0 ? [(said.Thing, said.Words)] : PlainRead.Cuts(said.Words).ToList();
        if (cuts.Count == 0) return null;
        // "Trip to Penang to the bus station": the cut whose name is there
        var (name, place) = cuts.FirstOrDefault(c => all.Any(a => PaBare(a.Name) == PaBare(c.Item1))) is { Item1: not null } known ? known : cuts[0];
        var its = PaNamed(name, all);
        if (its.Count == 0) return PaNotThere(message, name, FrameMessages.T318Unchanged(), sure: said.Thing.Length == 0);
        if (its.All(i => i.Task)) return Program(message, FrameReply(FrameMessages.T325Task(its[0].Line)), "plain-asked");
        its = its.Where(i => !i.Task).ToList();
        if (its.Any(i => !i.Own) && PaWhichOne(message, its) is { } which) return which;
        var change = new PendingRevision(PromptLanguage.L("改地点。", "Change the place of it."), null, null, null, null, false, null, Place: place);
        return its.Count > 1 ? PaPick(message, its, change) : Program(message, await ChangeTargetAsync(its[0].At, change, its[0].Name, message, ct).ConfigureAwait(false), "plain-asked");
    }

    /// <summary>Several of one name, or one that is part of a bigger card: nothing is changed, they are listed, and one more word says which.</summary>
    private ChatReply? PaWhichOne(string message, IReadOnlyList<PaThing> its)
    {
        if (its is [{ Own: true }]) return null;
        return Program(message, Listed(message, its.Count == 1 ? FrameMessages.T326Part(its[0].Line) : FrameMessages.T326(FrameMessages.Shown(its[0].Name), its.Count) + string.Concat(its.Take(MostFound).Select(i => "\n- " + i.Line)), its.Take(MostFound).Select(i => i.Line).ToList()), "plain-asked");
    }

    /// <summary>"Drop the card badminton.": the waiting card goes, the calendar stays as it is.</summary>
    private async Task<ChatReply?> PaDropAsync(string message, PlainRead.Said said, CancellationToken ct)
    {
        static string Called(Proposal p) => p.Changes[0].Target == BuiltinTools.TargetTasksComplete && Regex.Match(p.Title, @"#\d+\s*[：:]\s*(?<n>.+)$") is { Success: true } done ? done.Groups["n"].Value.Trim() : Field(p.Changes[0].Payload, "title");
        var cards = Gate.Pending().Where(p => p.Changes.Count is 1 or 2 && p.Changes.Select(c => RkName(Field(c.Payload, "title"))).Distinct().Count() == 1 && Called(p).Length > 0)
            .Select(p => (p.Id, Change: p.Changes[0], Title: Called(p))).ToList();
        var things = cards.Select(c =>
        {
            var due = c.Change.Target == BuiltinTools.TargetTasksAdd;
            var day = DateTime.TryParse(Field(c.Change.Payload, due ? "due" : "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : DateTime.MaxValue.Date;
            var (start, end) = (Field(c.Change.Payload, "start"), Field(c.Change.Payload, "end"));
            var line = day == DateTime.MaxValue.Date ? FrameMessages.Shown(c.Title) : due ? DayMessages.DueLine(DateOnly.FromDateTime(day), null, c.Title) : FrameMessages.DayLine(day, start.Length == 0 ? null : start, end.Length == 0 ? null : end, c.Title);
            return new PaThing(new ChangeTarget(c.Id, c.Title, day, start, end, Due: due), line);
        }).ToList();
        var its = PaNamed(said.Thing, things);
        // "drop the card squash tonight", with one tonight and one tomorrow (12-27)
        if (its.Count == 0 || its.Count > 1)
        {
            var today = FrameClock().Date;
            var when = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said.Thing, today), today), today).Select(d => d.Date.Date).ToList();
            var bareName = Regex.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(said.Thing, today)), @"\b(?:on|at|for|tonight|today|tomorrow|this|next|morning|afternoon|evening|night)\b|今晚|明晚|今天|明天|后天|早上|上午|中午|下午|晚上|的$", " ", RegexOptions.IgnoreCase).Trim(' ', ',', '，', '的');
            if (when.Count == 1 && bareName.Length > 1 && PaNamed(bareName, things).Where(t => t.At.Date.Date == when[0]).ToList() is [var ofDay]) its = [ofDay];
        }

        if (its.Count == 0)
        {
            var there = PaNamed(said.Thing, (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Waits).ToList());
            var none = there.Count > 0 ? FrameMessages.T327There(FrameMessages.Shown(there[0].Name), there[0].Line, there[0].Task) : FrameMessages.T327None(said.Thing);
            if (there.Count == 0 && things.Count > 0) none += "\n" + FrameMessages.T327Waiting() + string.Concat(things.Take(MostFound).Select(t => "\n- " + t.Line));
            return Program(message, there.FirstOrDefault(t => !t.Task) is { } entry ? FrameReply(none, [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + entry.At.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]) : FrameReply(none), "plain-asked");
        }

        if (its.Count > 1)
        {
            // the buttons of "which of them": each drops its own card
            var ids = its.Select(i => i.At.ProposalId!).ToList();
            var f = CurrentFrame is { Waiting: "none" } open && ids.All(open.StagedIds.Contains) ? open : NewFrame("typed", message);
            foreach (var id in ids.Where(id => !f.StagedIds.Contains(id))) f.StagedIds.Add(id);
            if (f.Title.Length == 0) f.Title = its[0].Name;
            return Program(message, FrameReply(FrameMessages.T326(FrameMessages.Shown(its[0].Name), its.Count, card: true) + string.Concat(its.Take(MostFound).Select(i => "\n- " + i.Line)),
                its.Take(5).Select(i => new ChatAction($"{InterfaceNames.IgnoreOne} {FrameMessages.Day(i.At.Date)}{(i.At.Start.Length > 0 ? " " + i.At.Start : string.Empty)}", Act(f, "dropone:" + f.StagedIds.IndexOf(i.At.ProposalId!)))).ToList()), "plain-asked");
        }

        var (it, gone) = (its[0], Gate.Reject(its[0].At.ProposalId!));
        return Program(message, FrameReply(!gone.Ok ? FrameMessages.NotWritten(it.At.Title, gone.Content) : it.At.Due ? FrameMessages.TaskDropped(it.At.Title) : FrameMessages.Dropped(things.Count(t => t.Name.Equals(it.Name, StringComparison.OrdinalIgnoreCase)) > 1 ? FrameMessages.CardLabel(it.At.Title, FrameMessages.When(it.At.Date, it.At.Start.Length == 0 ? null : it.At.Start, it.At.End.Length == 0 ? null : it.At.End, it.At.Start.Length == 0)) : it.At.Title)), "plain-asked");
    }

    /// <summary>A new entry whose name, day, hours and place each stand by themselves: it waits under To confirm like every new one. Anything that is not sure is left to the older rules.</summary>
    private async Task<ChatReply?> PaAddAsync(string message, PlainRead.NewEntry made, CancellationToken ct)
    {
        if (CurrentFrame is { Waiting: not "none" }) return null;
        var today = FrameClock().Date;
        var clash = MismatchOf(made.Day, today);   // "Wed 31 Dec", and the 31st is a Thursday: T10 asks
        var day = PaDay(made.Day, today);
        if (day is null && clash is null) return null;
        var time = made.Hours is { } hours ? ImageEvents.TimeOf(hours) : null;
        if (!made.AllDay && (time is not { AmPmUnclear: false } sure || IntentFrame.TypedUnclear(sure.Text, sure.Start, sure.End, sure.EndAssumed))) return null;   // "at 8:30" is asked, as in every other wording (12-27)
        if (time is { EndAssumed: false } t && string.CompareOrdinal(t.End, t.Start) <= 0) return null;   // over midnight, or no end at all
        if (time is { EndAssumed: true } && Regex.IsMatch(made.Hours!, @"\d\s*(?:[ap]\.?m\.?\s*)?(?:to|till?|until|-|–|—|~|到|至)\s*\d|点.{0,3}(?:到|至)", Loose)) return null;   // "from 11 to 12:30": only the end was read (12-27)
        (_where, _brought, _workNow, _toTell) = (default, default, null, null);
        var f = NewFrame("typed", message);
        (f.Title, f.Date, f.DateWords, f.Clash, f.Place, f.AllDay) = (made.Name, clash is null ? day : null, made.Day, clash, made.Place, made.AllDay);
        if (time is { } at) (f.Start, f.End, f.EndAssumed, f.TimeWords) = (at.Start, at.End, at.EndAssumed, at.Text);
        return Program(message, await NextStepAsync(f, message, ct).ConfigureAwait(false), "plain-asked");
    }

    // ---------- what is asked of a course plan ----------

    private List<KnowledgeDocument> PaDocuments(SqliteKnowledgeBase kb) => Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList();

    private sealed record PaPlanOf(string Name, long Id, IReadOnlyList<KnowledgeHit> Pages);

    /// <summary>What one plan says to it. <c>Good</c>: 2 the answer, 1 part of it, 0 nothing.</summary>
    private sealed record PaSaid(int Good, string Text, IReadOnlyList<KnowledgeHit> Hits);

    /// <summary>
    /// The course that is named, and only that one; with none named the one talked of, or the only one there is; else every plan is asked. A course that is nowhere is said to be (T264): an answer out
    /// of another course's plan is worse than none.
    /// </summary>
    private async Task<ChatReply?> PaPlanAsync(string message, CancellationToken ct)
    {
        if (message.Length > 300 || !Regex.IsMatch(message.Trim(), "[?？]$")) return null;
        var (code, typed) = (CodeOf(message), CodeAsTyped(message));
        var plain = message;
        if (code.Length > 0)
        {
            var c = Regex.Escape(typed);
            plain = Regex.Replace(message, $@"\s+(?:of|in|for|from)\s+(?:the\s+)?{c}(?:\s+(?:course|class|module))?(?=\s*(?:[,，?？]|$|(?:to|for|with|and|when|if|is|are|say|between)\b))|{c}\s*(?:这?门?课(?:程)?)?(?:里面?|中)?的?", " ", Loose);
            plain = Regex.Replace(Regex.Replace(plain, @"\s+([,，?？])", "$1"), @"\s{2,}", " ").Trim();
        }

        var says = PlainRead.OfPlan(message) is { What: "says" } own ? own : null;
        if ((says ?? PlainRead.OfPlan(plain)) is not { } asked || KnowledgeStore is not { } kb) return null;
        if (says is not null && says.Of.Length == 0 && code.Length > 0) return null;   // the code stands in what is looked for
        var documents = PaDocuments(kb);
        var plans = Plans(documents, kb);
        List<PaPlanOf> From(IEnumerable<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)> of) => of.Select(p => new PaPlanOf(p.Document.Name, p.Document.Id, p.Pages)).ToList();
        static string Top((KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages) p) => p.Pages.FirstOrDefault() is { } first ? (first.Text ?? first.Snippet) is { Length: > 300 } text ? text[..300] : first.Text ?? first.Snippet : string.Empty;
        // T264 says that the course is in no calendar either, so that is looked up first
        var inCalendar = code.Length > 0 && (await PaAllAsync(ct).ConfigureAwait(false)).Any(a => CodeInName.Matches(a.At.Title).Any(m => CodeOf(m.Value) == code));
        ChatReply Missing(string course)
        {
            var there = plans.Select(p => p.Document.Name).ToList();
            // "and what is it worth?" after it is of that course as well (PlanAsked.cs)
            if (there.Count > 0 && !inCalendar) _noCourse = (_turnNo, course, there, PlanTable.Read(message));
            return Program(message, ChatReply.Of(there.Count > 0 && !inCalendar ? FrameMessages.T264(course, there) : FrameMessages.T328(course)), "plain-plan");
        }

        var which = new List<PaPlanOf>();
        var sure = true;
        var course = says is null ? message : says.Of;
        if (code.Length > 0)
        {
            which = From(plans.Where(p => CodeOf(p.Document.Name) == code || CodeInName.Matches(Top(p)).Any(m => CodeOf(m.Value) == code)));
            // the course has files, and none of them is a plan: they may still have the word
            if (which.Count == 0) which = documents.Where(d => CodeOf(d.Name) == code).Take(8).Select(d => new PaPlanOf(d.Name, d.Id, PagesOf(d, kb))).ToList();
            if (which.Count == 0) return documents.Any(d => CodeOf(d.Name) == code || kb.PageTexts(d.Id).Values.Any(t => CodeInName.Matches(t).Any(m => CodeOf(m.Value) == code))) ? null : Missing(typed);
        }
        else if (course.Length > 0)
        {
            var titled = plans.Select(p => (Plan: p, Name: PlanTitles(p.Document.Name, Top(p)).Where(t => course.Contains(t, StringComparison.OrdinalIgnoreCase) || says is not null && course.Length > 2 && t.Contains(course, StringComparison.OrdinalIgnoreCase)).MaxBy(t => t.Length))).Where(p => p.Name is not null).ToList();
            var courses = titled.Count > 0 ? [] : StudyGlossary.CoursesIn(course);
            which = titled.Count > 0 ? From(titled.Select(t => t.Plan)) : courses.Count > 0 ? From(plans.Where(p => StudyGlossary.NamesOne(courses, p.Document.Name + "\n" + Top(p)))) : [];
            // its file may be no plan that is known as one, or hold only a part of it
            if (which.Count == 0 && courses.Count == 0)
                which = documents.Where(d => d.Pages <= 30 && plans.All(p => p.Document.Id != d.Id)).Take(30).Select(d => (Document: d, Pages: PagesOf(d, kb)))
                    .Where(d => PlanTitles(d.Document.Name, Top(d)).Any(t => course.Contains(t, StringComparison.OrdinalIgnoreCase))).Select(d => new PaPlanOf(d.Document.Name, d.Document.Id, d.Pages)).Take(4).ToList();
            if (says is not null && which.Count == 0) return Missing(says.Of);
            if (says is null && titled.Count + courses.Count > 0 && which.Count > 0)
            {
                // the name of the course is no part of what is asked: 「大学物理的期中考试和期末考试隔几周」
                var less = StudyGlossary.WithoutCourses(PlanTable.Without(plain, titled.Select(t => t.Name!)), courses).TrimStart('的', ' ', ',', '，');
                less = Regex.Replace(less, @"\s+(?:of|in|for|from)\s*(?=[,，?？]|$)", string.Empty, Loose);
                if (PlainRead.OfPlan(less) is { } again) asked = again;
                else which = [];   // it was part of a name
            }
        }

        var open = which.Count == 0;
        if (open)
        {
            sure = plans.Count == 1;
            which = From(plans);
            if (!sure && _planTalk is { } talk && _turnNo - talk.Turn <= 2 && which.Where(p => talk.Documents.Contains(p.Id)).ToList() is { Count: > 0 } lately) (which, sure) = (lately, true);
        }

        PaSaid Ask(PaPlanOf p) => asked.What switch
        {
            "weeks" => PaWeeks(asked, p), "says" => PaTopic(asked, p), "missed" => PaMissed(asked, p), "late" => PaLate(asked, p), "loss" => PaLoss(asked, p), "without" => PaWithout(asked, p),
            "scope" => documents.FirstOrDefault(d => d.Id == p.Id) is { } itsFile && PlanTable.CoveredBy(asked.Thing, p.Pages) is not null && PlanRow(new PlanTable.Asked(PlanTable.Want.Covers, asked.Thing), message, [(itsFile, p.Pages)], true) is var (covers, on) ? new PaSaid(2, covers, on) : new PaSaid(0, string.Empty, []),
            _ => PaNeed(PaAsTold(asked, p), p),
        };
        var said = which.Select(p => (Plan: p, Says: Ask(p))).ToList();
        // a short plan with days and no weeks is not known as one: it is read as well, and believed only when it has the whole answer
        if (open && asked.What != "says" && said.All(s => s.Says.Good < 2)
            && documents.Where(d => d.Pages <= 30 && plans.All(p => p.Document.Id != d.Id)).Take(12).Select(d => new PaPlanOf(d.Name, d.Id, PagesOf(d, kb))).Select(p => (Plan: p, Says: Ask(p))).Where(s => s.Says.Good == 2 || s.Says.Good == 1 && which.Count == 0).ToList() is { Count: > 0 } others)
            (said, sure) = (others, others.Count == 1 && which.Count == 0);
        if (said.Count == 0) return null;
        var best = said.Where(s => s.Says.Good == said.Max(x => x.Says.Good)).ToList();
        if (best[0].Says.Good == 0 && asked.What is "loss" or "without" or "scope" && best[0].Says.Good == 0) return null;   // the older ways may still know it
        string answer;
        if (best.Count == 1) answer = (sure || asked.What is "says" or "missed" || said.Count == 1 && which.Count == 1 ? string.Empty : FrameMessages.T329(best[0].Plan.Name)) + best[0].Says.Text;
        else if (best[0].Says.Good == 0 && asked.What is "says" or "missed") answer = FrameMessages.T330None(asked.What == "missed" ? PaMissing(asked.Thing) : asked.Thing, best.Select(b => b.Plan.Name).Distinct().ToList());
        else if (best[0].Says.Good == 0) answer = WhichFile(documents.Where(d => best.Any(b => b.Plan.Id == d.Id)).ToList());
        else answer = FrameMessages.T329Many(best.Count) + string.Concat(best.Take(5).Select(b => $"\n- {b.Plan.Name}{PromptLanguage.A("：", ": ", ": ")}{b.Says.Text.Replace("\n- ", "\n  - ")}"));
        var hits = best.SelectMany(b => b.Says.Hits).DistinctBy(h => (h.DocumentId, h.Page)).Take(6).ToList();
        if (asked.What is "weeks" or "late" or "loss") _planTalk = (_turnNo, new PlanTable.Asked(asked.What == "weeks" ? PlanTable.Want.Week : PlanTable.Want.Late, asked.What == "weeks" ? asked.Other : asked.Thing), best.Select(b => b.Plan.Id).ToHashSet());
        else if (asked.What is "without" or "scope" or "need") _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Share, asked.Thing), best.Select(b => b.Plan.Id).ToHashSet());
        Remember(message, answer, false);
        RecordRequest(message, new Trace { Model = "program:kb" }, answer, null);
        Log?.Invoke($"plain sentence of a course plan ({asked.What}): {best.Count} of {which.Count} plan(s)");
        return ChatReply.Of(answer) with { ByProgram = true, Sources = hits.Count == 0 ? [] : SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
    }

    private static string PaLine(string line) => (line.Length > 220 ? line[..220] + "…" : line).TrimEnd('.', '。', ' ');

    /// <summary>A row without the lines under it that were read into it: "Week 10 Assignment 2 due", then "Assignments 30%". With a share asked for, only the line that has it.</summary>
    private static string PaRow(string row, string thing, IReadOnlyList<KnowledgeHit> pages, bool share)
    {
        bool Its(string l) => PlanTable.NamesOf(thing).Any(g => g.Any(n => PlanTable.Has(l, n)));
        var inside = pages.SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 3 && l.Length < row.Length && row.Contains(l.TrimEnd('.', '。'), StringComparison.Ordinal)).Distinct().ToList();
        if (share) return inside.FirstOrDefault(l => Regex.IsMatch(l, @"\d\s*(?:[%％]|分|marks?|points?)", Loose) && Its(l)) ?? row;
        var cut = inside.Where(l => row.IndexOf(l.TrimEnd('.', '。'), StringComparison.Ordinal) > 0 && Regex.IsMatch(l, @"\d\s*[%％]|\w[.。]$")).Select(l => row.IndexOf(l.TrimEnd('.', '。'), StringComparison.Ordinal)).DefaultIfEmpty(row.Length).Min();
        return Its(row[..cut]) ? row[..cut].TrimEnd() : row;
    }

    private static string PaNumber(double n) => Math.Round(n, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>The weeks of two parts of a plan and what lies between them; days when the plan has only dates.</summary>
    private PaSaid PaWeeks(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var (a, b) = (At(asked.Thing), At(asked.Other));
        var hits = a.Hits.Concat(b.Hits).ToList();
        string Quoted() => FrameMessages.T331Said(a.Lines.Concat(b.Lines).Distinct().Select(PaLine).ToList());
        if (a.Week is { } wa && b.Week is { } wb)
            return new PaSaid(2, FrameMessages.T331(asked.Thing, asked.Other, Math.Abs(wa.Week - wb.Week), (wa.Week, wa.Until), (wb.Week, wb.Until)) + Quoted(), hits);
        if (a.Date is { } da && b.Date is { } db)
        {
            // days without a year are of one year: the plan goes from its first line to its last
            var days = Math.Abs((da.Day - db.Day).Days);
            if (days > 200) days = Math.Abs(365 - days);
            return new PaSaid(2, FrameMessages.T331Days(asked.Thing, asked.Other, days, da.Text, db.Text) + Quoted(), hits);
        }

        var (saysA, saysB) = (Known(asked.Thing, a), Known(asked.Other, b));
        return new PaSaid(a.Lines.Count + b.Lines.Count == 0 ? 0 : 1, FrameMessages.T331Open([saysA, saysB]) + (hits.Count > 0 ? Quoted() : string.Empty), hits);

        (WeekAsked.Line? Week, (DateTime Day, string Text)? Date, IReadOnlyList<string> Lines, IReadOnlyList<KnowledgeHit> Hits) At(string thing)
        {
            var rows = PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing) { Due = true }, plan.Pages);
            // the last row of a schedule may have taken in a sentence that stands under it: "Week 13 Essay due", then "The final exam is open book."
            var lines = plan.Pages.SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty).Split('\n')).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            rows = rows.Where(r => lines.Where(l => r.Text.Contains(l.Length > 24 ? l[..24] : l.TrimEnd('.', '。', ' '), StringComparison.Ordinal) && PlanTable.NamesOf(thing).Any(g => g.Any(n => PlanTable.Has(l, n)))).ToList() is not { Count: > 0 } own
                || own.Any(l => WeekAsked.OpensWithWeek(l) || PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing), [r.Hit with { Text = l }]).Count > 0 || !(l.EndsWith('.') || l.EndsWith('。') || l.Length > 60))).ToList();
            var weeks = rows.DistinctBy(r => (r.Week, r.Until)).ToList();
            if (weeks.Count == 0 && PlainRead.CellWeek(lines, l => PlanTable.NamesOf(thing).Any(g => g.Any(n => PlanTable.Has(l, n))), WeekAsked.OpensWithWeek) is { } cells && PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing), [plan.Pages[0] with { Text = cells }]) is [var cell])
                return (cell with { Hit = plan.Pages.FirstOrDefault(p => (p.Text ?? p.Snippet).Contains(cells.Split(' ')[^1], StringComparison.Ordinal)) ?? plan.Pages[0] }, null, [cells], [plan.Pages[0]]);
            if (weeks.Count > 0) return (weeks.Count == 1 ? weeks[0] : null, null, weeks.Take(4).Select(r => PaRow(r.Text, thing, plan.Pages, share: false)).ToList(), weeks.Take(4).Select(r => r.Hit).ToList());
            if (PlanTable.DateOf(new PlanTable.Asked(PlanTable.Want.Week, thing), plan.Pages) is var (date, line, hit) && ImageEvents.DatesIn(date, FrameClock().Date).Select(d => d.Date.Date).Distinct().ToList() is [var on]) return (null, (on, date), [line], [hit]);
            var named = PlanTable.LinesOf(thing, plan.Pages).Take(2).ToList();
            return (null, null, named.Select(n => n.Text).ToList(), named.Select(n => n.Hit).ToList());
        }

        string Known(string thing, (WeekAsked.Line? Week, (DateTime Day, string Text)? Date, IReadOnlyList<string> Lines, IReadOnlyList<KnowledgeHit> Hits) at) =>
            at.Week is { } week ? FrameMessages.T331At(thing, week.Week, week.Until) : at.Date is { } date ? FrameMessages.T331On(thing, date.Text)
            : at.Lines.Count > 1 && PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing), plan.Pages).Count > 1 ? FrameMessages.T331More(thing) : FrameMessages.T331Unknown(thing);
    }

    private static readonly Regex PaPartOf = new(@"^(?<x>.{2,40}?)\s+(?:in|for|during|at|on)\s+(?:the\s+|my\s+)?(?<p>[^\s].{1,40})$|^(?<p>.{2,12}?)(?:里|中|时|上|的)(?:的)?(?<x>[^的]{1,12})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What a plan says of a word: the one or two lines as they stand. That it is not there is said of what was looked for, never of the plan: a plan may write it in words nobody thought of.</summary>
    private static readonly Regex PaKindOf = new(@"^(?:an?\s+|the\s+|any\s+)?(?<q>(?:lab|oral|practical|practice|online|surprise|pop|open[\s-]book|closed[\s-]book|listening|speaking|reading|coding|programming|mock|make-?up|re-?sit|placement|skills?|clinical|field|research|design|final|capstone|video|poster|essay)s?)\s+(?:tests?|exams?|quiz(?:zes)?|projects?|assignments?|presentations?|assessments?)$|^(?<q>实验|口语|口试|上机|机考|实操|听力|随堂|模拟|补考|开卷|闭卷|编程|期末|毕业|实践|调研|设计)(?:测试|测验|项目|作业|展示|考核|大作业)$", Loose);

    private static PaSaid PaTopic(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var lines = plan.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet).Select(l => (Text: l, Hit: h))).ToList();
        var (own, ways) = (PlainRead.OwnWords(asked.Thing), PlainRead.WaysToSay(asked.Thing));
        // "a lab test" is no mid-term test: what it is called by has to stand in the plan (12-28)
        var other9 = PaKindOf.Match(asked.Thing) is { Success: true } kind9 && !lines.Any(l => l.Text.Contains(kind9.Groups["q"].Value, StringComparison.OrdinalIgnoreCase));
        foreach (var (way, itself) in new[] { (own, true), (ways, false) })
            if (!itself && other9) return new PaSaid(0, FrameMessages.T330None(asked.Thing, [plan.Name]), []);
            else if (lines.Where(l => way.Any(w => PlainRead.Speaks(l.Text, w))).DistinctBy(l => l.Text).ToList() is { Count: > 0 } found) return Told(found, itself);
        // broken in the middle of the word itself
        var pairs = lines.Zip(lines.Skip(1), (x, y) => (Text: x.Text + (SearchTerms.IsCjk(x.Text[^1]) ? string.Empty : " ") + y.Text, x.Hit)).ToList();
        if (pairs.Where(l => PlainRead.WaysToSay(asked.Thing).Any(w => PlainRead.Speaks(l.Text, w))).Take(1).ToList() is { Count: > 0 } broken) return Told(broken, false);
        if (lines.Where(l => PlainRead.SpeaksNearly(l.Text, asked.Thing)).DistinctBy(l => l.Text).ToList() is { Count: > 0 } near) return Told(near, false);
        // "notes in the final exam": the line says "Final is closed book, one page of notes allowed" (12-27)
        if (PaPartOf.Match(asked.Thing) is { Success: true } part && part.Groups["x"].Value.Trim() is { Length: > 1 } only
            && lines.Where(l => PlainRead.OwnWords(only).Concat(PlainRead.WaysToSay(only)).Any(w => PlainRead.Speaks(l.Text, w))).DistinctBy(l => l.Text).ToList() is { Count: > 0 } its)
        {
            if (PlanTable.KindIn(part.Groups["p"].Value) is { } kind && its.Where(l => PlanTable.KindIn(l.Text) == kind).ToList() is { Count: > 0 } ofIt) its = ofIt;
            return Told(its, true);
        }

        return new PaSaid(0, FrameMessages.T330None(asked.Thing, [plan.Name]), []);

        PaSaid Told(List<(string Text, KnowledgeHit Hit)> found, bool itself) => new(2, FrameMessages.T330(plan.Name, itself, found.Take(2).Select(f => PaLine(f.Text)).ToList(), found.Count - 2), found.Take(2).Select(f => f.Hit).ToList());
    }

    // "a sentence about missing missing Quiz 2" (12-28)
    private static string PaMissing(string thing) => Regex.IsMatch(thing, @"^(?:missing|missed|缺席|缺考)", RegexOptions.IgnoreCase) ? thing : PromptLanguage.A("缺席" + thing, "missing " + (Regex.IsMatch(thing, @"^(?:mid-?term|final)s?(?:\s+(?:exam|test))?$", RegexOptions.IgnoreCase) ? "the " : string.Empty) + thing, "ketidakhadiran untuk " + thing);

    /// <summary>What a plan says of not being there: the line that names the thing, else the lines about missing anything (12-27).</summary>
    private static PaSaid PaMissed(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var gone = plan.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet).Select(l => (Text: l, Hit: h))).Where(l => PlainRead.SaysMissed.IsMatch(l.Text)).DistinctBy(l => l.Text).ToList();
        if (gone.Where(l => PlanTable.Mentions(l.Text, asked.Thing) || PlanTable.KindIn(asked.Thing) is { } kind && PlanTable.KindIn(l.Text) == kind).ToList() is { Count: > 0 } its) gone = its;
        // the rule for a missed quiz is told when the final is asked about, and that it is no rule of the final
        else if (gone.Count > 0 && gone.All(l => PlanTable.KindIn(l.Text) is not null)) return new PaSaid(2, FrameMessages.T416(PaMissing(asked.Thing), plan.Name, gone.Take(2).Select(f => PaLine(f.Text)).ToList()), gone.Take(2).Select(f => f.Hit).ToList());
        return gone.Count == 0 ? new PaSaid(0, FrameMessages.T330None(PaMissing(asked.Thing), [plan.Name]), [])
            : new PaSaid(2, FrameMessages.T330(plan.Name, false, gone.Take(2).Select(f => PaLine(f.Text)).ToList(), gone.Count - 2), gone.Take(2).Select(f => f.Hit).ToList());
    }

    /// <summary>What is left of a mark after some days, by the rule of the plan. A rule that does not say of which mark its per cent is gives two sums, and none is chosen.</summary>
    private static PaSaid PaLate(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var lines = plan.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet).Select(l => (Text: l, Hit: h))).ToList();
        var rules = PlanTable.LateRules(plan.Pages).Concat(lines.Where(l => Regex.IsMatch(l.Text, @"迟交|晚交|逾期|\blate\b|\boverdue\b", Loose) && PlainRead.LateIn(l.Text, string.Empty) is not null))
            .GroupBy(r => PaBare(r.Text)).Select(g => g.First()).ToList();
        rules = rules.Where(r => !rules.Any(o => o != r && PaBare(o.Text).Contains(PaBare(r.Text), StringComparison.Ordinal))).ToList();   // a line and its own first sentence
        if (rules.Count == 0) return new PaSaid(0, FrameMessages.T332None(plan.Name), []);
        var its = rules.Where(r => PlanTable.RuleFor(r.Text, asked.Thing) || PlainRead.RuleOfAll(r.Text, asked.Thing)).ToList();
        var hits = (its.Count > 0 ? its : rules).Select(r => r.Hit).ToList();
        if (its.Count == 0) return new PaSaid(1, FrameMessages.T332Other(asked.Thing, rules.Select(r => PaLine(r.Text)).ToList()), hits);
        // the rule that names the thing itself comes before one for all late work
        if (its.Count > 1 && its.Where(r => PlanTable.Mentions(r.Text, asked.Thing)).ToList() is { Count: 1 } exact) its = exact;
        var read = its.Select(r => (r.Text, r.Hit, Rule: PlainRead.LateIn(r.Text, string.Join("\n", rules.Select(x => x.Text).Concat(Behind(r.Text)))))).Where(r => r.Rule is not null).ToList();
        if (read.Select(r => (r.Rule!.PerDay, r.Rule.Of)).Distinct().Count() != 1) return new PaSaid(1, FrameMessages.T332Unread(its.Select(r => PaLine(r.Text)).ToList()), hits);
        var (text, _, rule) = read[0];
        var quoted = rules.Where(r => r.Text != text && PlainRead.LateIn(r.Text, string.Empty) is null).Select(r => r.Text).Concat(Behind(text)).Prepend(text).Select(PaLine).Distinct().Take(3).ToList();
        if (rule!.Most is { } most && asked.Days > most) return new PaSaid(2, rule.Shut ? FrameMessages.T332Shut(quoted, most) : FrameMessages.T308(PaLine(text), most.ToString(CultureInfo.InvariantCulture)), hits);
        var (s, n, p) = (asked.Score, asked.Days, rule.PerDay);
        var (full, own) = (Math.Max(0, s - n * p), Math.Max(0, s * (1 - n * p / 100)));
        var sum = rule.Of switch
        {
            "marks" => FrameMessages.T332Marks(PaNumber(full), PaNumber(s), n, PaNumber(p)),
            "full" => FrameMessages.T332Full(PaNumber(full), PaNumber(s), n, PaNumber(p)),
            "own" => FrameMessages.T332Own(PaNumber(own), PaNumber(s), n, PaNumber(p)),
            _ => FrameMessages.T332Both(PaNumber(full), PaNumber(own), PaNumber(s), n, PaNumber(p)),
        };
        return new PaSaid(2, sum + FrameMessages.T332Rule(quoted), hits);

        // "No work is accepted after 5 days." may be a sentence of its own right behind the rule
        IEnumerable<string> Behind(string line) => lines.Select(l => l.Text).ToList() is var texts && texts.FindIndex(t => t.Contains(line, StringComparison.Ordinal) || line.Contains(t, StringComparison.Ordinal)) is >= 0 and var i && i + 1 < texts.Count
            && Regex.IsMatch(texts[i + 1], @"超过|\b(?:after|beyond|more\s+than)\b", Loose) && Regex.IsMatch(texts[i + 1], @"\d\s*[天日]|[一二三四五六七]\s*[天日]|\bdays?\b", Loose) ? [texts[i + 1]] : [];
    }

    /// <summary>What late work costs, with no mark given: by the day or by the hour, as the rule has it; without a number the rule itself (12-27).</summary>
    private static PaSaid PaLoss(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var rules = PlanTable.LateRules(plan.Pages);
        if (rules.Count == 0) return new PaSaid(0, FrameMessages.T332None(plan.Name), []);
        var its = asked.Thing.Length < 2 ? rules.ToList() : rules.Where(r => PlanTable.RuleFor(r.Text, asked.Thing) || PlainRead.RuleOfAll(r.Text, asked.Thing)).ToList();
        if (its.Count == 0) return new PaSaid(1, FrameMessages.T332Other(asked.Thing, rules.Select(r => PaLine(r.Text)).ToList()), rules.Select(r => r.Hit).ToList());
        if (its.Count > 1 && asked.Thing.Length > 1 && its.Where(r => PlanTable.Mentions(r.Text, asked.Thing)).ToList() is { Count: 1 } exact) its = exact;
        var (hits, quoted) = (its.Select(r => r.Hit).ToList(), its.Count == 1 ? PaQuoted(its[0].Text) : FrameMessages.T331Said(its.Select(r => PaLine(r.Text)).ToList()));
        if (asked.Days == 0) return new PaSaid(2, quoted, hits);
        if (its.Select(r => PlainRead.PerHourIn(r.Text)).FirstOrDefault(h => h is not null) is var (perHour, marks))
            return new PaSaid(2, FrameMessages.T411(asked.Days, asked.Hours, PaNumber(perHour), marks, PaNumber(Math.Min(100, perHour * asked.Days * (asked.Hours ? 1 : 24)))) + (its.Count == 1 ? PromptLanguage.A(string.Empty, " ") : "\n") + quoted, hits);
        var around = string.Join("\n", rules.Select(r => r.Text));
        var read = its.Select(r => (r.Text, Rule: PlainRead.LateIn(r.Text, around))).Where(r => r.Rule is not null).ToList();
        if (read.Select(r => (r.Rule!.PerDay, r.Rule.Of)).Distinct().Count() != 1) return new PaSaid(2, FrameMessages.T332Unread(its.Select(r => PaLine(r.Text)).ToList()), hits);
        if (asked.Hours) return new PaSaid(2, FrameMessages.T393(PaLine(read[0].Text), "hour", null), hits);
        var rule = read[0].Rule!;
        if (rule.Most is { } most && asked.Days > most) return new PaSaid(2, rule.Shut ? FrameMessages.T332Shut([PaLine(read[0].Text)], most) : FrameMessages.T308(PaLine(read[0].Text), most.ToString(CultureInfo.InvariantCulture)), hits);
        var sum = rule.PerDay == Math.Floor(rule.PerDay) ? LateSum(asked.Days, (int)rule.PerDay, rule.Of == "marks" ? PromptLanguage.A("分", "marks", "markah") : "%", null) : string.Empty;
        return new PaSaid(2, (sum.Length > 0 ? sum + (its.Count == 1 ? PromptLanguage.A(string.Empty, " ") : "\n") : string.Empty) + quoted, hits);
    }

    /// <summary>"Can I still pass without the case note?": what is gone, what can still be reached, and the pass mark when the plan has one.</summary>
    private static PaSaid PaWithout(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var (parts, whole) = PlanTable.SharesIn(plan.Pages);
        if (parts.Count < 2 || whole is < 95 or > 105 || PlanTable.PartOf(asked.Thing, parts.Select(p => p.Name).ToList()) is not (>= 0 and var at)) return new PaSaid(0, string.Empty, []);
        var (name, share) = (parts[at].Name, parts[at].Share);
        var pass = plan.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet).Select(l => (Text: l, Hit: h))).Select(l => (l.Text, l.Hit, Mark: PassMarkLine.Match(l.Text))).FirstOrDefault(l => l.Mark.Success);
        var text = FrameMessages.T348Without(name, share).TrimEnd();
        if (pass.Text is null) return new PaSaid(2, text + PromptLanguage.A("", " ") + FrameMessages.T357(), [parts[at].Hit]);
        var mark = double.Parse(pass.Mark.Groups["n"].Value, CultureInfo.InvariantCulture);
        return new PaSaid(2, text + PromptLanguage.A("", " ") + FrameMessages.T412(PaNumber(mark), PaNumber(100 - share), PaNumber(mark * 100 / (100 - share)), mark > 100 - share + 0.05) + "\n" + FrameMessages.T331Said([PaLine(parts[at].Line), PaLine(pass.Text)]), [parts[at].Hit, pass.Hit]);
    }

    private static string PaQuoted(string text) => PromptLanguage.A($"资料里写的是「{text.TrimEnd('.', '。')}」。", $"The material says: \"{text.TrimEnd('.', '。')}\".", $"Bahan menyatakan: \"{text.TrimEnd('.', '。')}\".");

    private static readonly Regex PassMarkLine = new(@"\bpass(?:ing)?\s*(?:mark|grade|score)?\s*(?:is|:|=)?\s*(?<n>\d{2}(?:\.\d+)?)\s*(?:%|marks?|/\s*100)?|(?:及格|合格)(?:线|分数?|标准)?\s*(?:是|为|：|:)?\s*(?<n>\d{2}(?:\.\d+)?)\s*(?:分|[%％])?", Loose),
        RestOfIt = new(@"^(?:the\s+)?(?:rest(?:\s+of\s+(?:it|them|the\s+\w+))?|others?|other\s+parts|remaining(?:\s+\w+)?|everything\s+else)$|^(?:剩下|其他|其余|别的|后面)(?:的|部分|几项|几门)*$", Loose);

    /// <summary>The mark a part needs for a total: the shares of the plan and the marks that are there. A part without a mark is named, and counts nothing yet.</summary>
    /// <summary>"with 15 in the midterm", written by the reader where the student had told 15 out of 20: the marks worked out from what was told count, and not fifteen out of a hundred (12-28).</summary>
    private PlainRead.PlanSaid PaAsTold(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        if (asked.Given.Count == 0 || _marksTold is not { } told || _turnNo - told.Turn > 8) return asked;
        var typed = _meant?.Typed ?? _rawSaid ?? string.Empty;
        var (parts, _) = PlanTable.SharesIn(plan.Pages);
        var names = parts.Select(p => p.Name).ToList();
        return asked with
        {
            Given = asked.Given.Select(g => !typed.Contains(PaNumber(g.Score), StringComparison.Ordinal) && PlanTable.PartOf(g.Thing, names) is >= 0 and var at && parts[at].Share > 0
                && told.Marks.LastOrDefault(m => PlanTable.PartOf(m.Name, names) == at) is { Name: not null } mine ? (g.Thing, mine.Marks * 100 / parts[at].Share) : g).ToList(),
        };
    }

    private static PaSaid PaNeed(PlainRead.PlanSaid asked, PaPlanOf plan)
    {
        var (parts, whole) = PlanTable.SharesIn(plan.Pages);
        var names = parts.Select(p => p.Name).ToList();
        var used = new HashSet<int>();
        (double Share, string Line, KnowledgeHit Hit)? Share(string thing)
        {
            // "100 in the quizzes", and the plan has two of them, each with its share (12-27)
            if (Regex.IsMatch(thing, @"^(?:the\s+|both\s+|two\s+)*(?:quizzes|tests|assignments|labs|reports)$|^(?:两次|两个|所有)?(?:的)?(?:小测|测验|作业)$", Loose) && Enumerable.Range(0, names.Count).Where(i => !used.Contains(i) && CaIs(names[i], thing)).ToList() is { Count: > 1 } several)
            {
                foreach (var i in several) used.Add(i);
                return (several.Sum(i => parts[i].Share), string.Join(PromptLanguage.A("，", ", "), several.Select(i => parts[i].Line)), parts[several[0]].Hit);
            }

            if (PlanTable.PartOf(thing, names) is >= 0 and var at && used.Add(at)) return (parts[at].Share, parts[at].Line, parts[at].Hit);
            return PlanTable.ShareOf(thing, plan.Pages) is var (share, line, hit) && Regex.Match(share, @"\d{1,3}(?:\.\d+)?") is { Success: true } n ? (double.Parse(n.Value, CultureInfo.InvariantCulture), line, hit) : null;
        }

        var ofRest = RestOfIt.IsMatch(asked.Thing);
        (double Share, string Line, KnowledgeHit Hit)? goal = ofRest ? null : Share(asked.Thing);
        var given = asked.Given.Where(g => g.Thing != "*").Select(g => (g.Thing, g.Score, Share: Share(g.Thing))).ToList();
        // "with full marks in everything else": every part that has no mark yet
        if (asked.Given.FirstOrDefault(g => g.Thing == "*") is { Thing: { } } others && goal is not null && whole is > 95 and < 105)
            foreach (var i in Enumerable.Range(0, parts.Count).Where(i => !used.Contains(i)).ToList())
            {
                used.Add(i);
                given.Add((parts[i].Name, others.Score, (parts[i].Share, parts[i].Line, parts[i].Hit)));
            }

        // "what do I need in the rest": the average in all that has no mark yet (12-27)
        if (ofRest && parts.Count > used.Count && whole is > 95 and < 105 && Enumerable.Range(0, parts.Count).Where(i => !used.Contains(i)).ToList() is var left)
        {
            goal = (left.Sum(i => parts[i].Share), string.Join(PromptLanguage.A("，", ", "), left.Select(i => parts[i].Line)), parts[left[0]].Hit);
            asked = asked with { Thing = string.Join(PromptLanguage.A("和", " and ", " dan "), left.Select(i => parts[i].Name)) + (left.Count > 1 ? PromptLanguage.A("平均", " on average", " secara purata") : string.Empty) };
            foreach (var i in left) used.Add(i);
        }
        var unknown = given.Where(g => g.Share is null).Select(g => g.Thing).Concat(goal is null ? [asked.Thing] : []).ToList();
        var lines = given.Select(g => (g.Thing, g.Share)).Append((asked.Thing, goal)).Where(x => x.Item2 is not null).Select(x => (Line: PaRow(x.Item2!.Value.Line, x.Item1, plan.Pages, share: true), x.Item2.Value.Hit)).DistinctBy(x => x.Line).ToList();
        // "Assignment 1", and the plan has one share for all the assignments: that line is shown with the others
        var ofKind = unknown.Select(u => Regex.Replace(u, @"\s*(?:\d{1,2}|(?<=\p{IsCJKUnifiedIdeographs})[一二三四五六七八九十])$", string.Empty)).Where(k => k.Length > 1).Select(k => PlanTable.ShareOf(k, plan.Pages) is var (_, line, _) ? PaRow(line, k, plan.Pages, share: true) : string.Empty).Where(l => l.Length > 0).ToList();
        if (unknown.Count > 0) return new PaSaid(lines.Count == 0 ? 0 : 1, FrameMessages.T333Unknown(unknown, plan.Name) + (parts.Count > 0 ? FrameMessages.T331Said(ofKind.Concat(parts.Select(p => p.Line)).Select(PaLine).Distinct().Take(8).ToList()) : string.Empty), parts.Select(p => p.Hit).Take(3).ToList());
        var open = Enumerable.Range(0, parts.Count).Where(i => !used.Contains(i)).Select(i => $"{parts[i].Name}{PromptLanguage.A("（", " (", " (")}{PaNumber(parts[i].Share)}%{PromptLanguage.A("）", ")", ")")}").ToList();
        // the shares of a plan may be marks out of another whole
        var unit = 100 / whole;
        var have = given.Sum(g => g.Score * g.Share!.Value.Share * unit / 100);
        var weight = goal!.Value.Share * unit;
        var need = (asked.Goal - have) * 100 / weight;
        var sum = $"({PaNumber(asked.Goal)}{string.Concat(given.Select(g => $" − {PaNumber(g.Score)} × {PaNumber(g.Share!.Value.Share * unit)}%"))}) ÷ {PaNumber(weight)}% = {PaNumber(need)}";
        // some parts have no mark yet: what is needed hangs on them, and "116, so it can't be reached by it alone" helped nobody (12-28)
        if (open.Count > 0 && whole is > 95 and < 105)
        {
            List<(string Name, double Share, double? Marks)> besides9 = [.. given.Select(g => (g.Thing, g.Share!.Value.Share * unit, (double?)Math.Round(g.Score * g.Share!.Value.Share * unit / 100, 2))), .. Enumerable.Range(0, parts.Count).Where(i => !used.Contains(i)).Select(i => (parts[i].Name, parts[i].Share * unit, (double?)null))];
            return new PaSaid(2, FrameMessages.T349(asked.Goal, (asked.Thing, weight), besides9) + FrameMessages.T331Said(lines.Select(l => PaLine(l.Line)).ToList()), lines.Select(l => l.Hit).ToList());
        }

        return new PaSaid(2, FrameMessages.T333(asked.Thing, PaNumber(asked.Goal), PaNumber(need), PaNumber(have), sum, need > 100.05, need <= 0, open) + FrameMessages.T331Said(lines.Select(l => PaLine(l.Line)).ToList()), lines.Select(l => l.Hit).ToList());
    }
}

public static partial class FrameMessages
{
    /// <summary>12-27: a rule that counts by the hour.</summary>
    public static string T411(int n, bool hours, string per, bool marks, string loss)
    {
        var (zh, en, ms) = marks ? (" 分", " marks", " markah") : ("%", "%", "%");
        return hours ? PromptLanguage.A($"晚交 {n} 个小时扣 {loss}{zh}（每小时 {per}{zh}）。", $"{n} {(n == 1 ? "hour" : "hours")} late costs {loss}{en} ({per}{en} an hour).", $"Lewat {n} jam: ditolak {loss}{ms} ({per}{ms} sejam).")
            : PromptLanguage.A($"晚交 {n} 天就是 {n * 24} 个小时，按每小时 {per}{zh} 算，扣 {loss}{zh}。", $"{n} {(n == 1 ? "day" : "days")} late is {n * 24} hours: at {per}{en} an hour that costs {loss}{en}.", $"Lewat {n} hari ialah {n * 24} jam: pada {per}{ms} sejam, ditolak {loss}{ms}.");
    }

    /// <summary>12-27: the pass mark of the plan against what can still be reached without one part.</summary>
    public static string T412(string pass, string left, string need, bool gone) => gone
        ? PromptLanguage.A($"及格线是 {pass} 分，所以没有它就过不了。", $"The pass mark is {pass}, so without it you can't pass.", $"Markah lulus ialah {pass}, jadi tanpanya anda tidak boleh lulus.")
        : PromptLanguage.A($"及格线是 {pass} 分：还能过，别的部分平均要拿到 {need} 分（满分 100）。", $"The pass mark is {pass}: you can still pass, with {need} out of 100 on average in the other parts.", $"Markah lulus ialah {pass}: anda masih boleh lulus, dengan purata {need} daripada 100 dalam bahagian lain.");

    private static string PaList(IReadOnlyList<string> names) => string.Join(PromptLanguage.A("、", ", ", ", "), names);

    /// <summary>12-26: a thing that stands nowhere.</summary>
    public static string T318(string name, string? tail = null) => PromptLanguage.A($"日历、任务和「待确认」里都没有找到「{Shown(name)}」", $"\"{Shown(name)}\" is not in your calendar, your tasks or under To confirm", $"\"{Shown(name)}\" tiada dalam kalendar, tugas atau senarai pengesahan anda")
        + (tail ?? PromptLanguage.A("。", ".", "."));

    public static string T318Unchanged() => PromptLanguage.A("，所以没有改。", ", so nothing was changed.", ", jadi tiada apa-apa yang diubah.");

    /// <summary>12-26: whether one thing shares its time with another.</summary>
    public static string T319Yes(string name, IReadOnlyList<string> when) => PromptLanguage.A($"撞。「{name}」是 {PaList(when)}，和这些时间重叠：", $"Yes. \"{name}\" is on {PaList(when)}, and this is at the same time:", $"Ya. \"{name}\" pada {PaList(when)}, dan ini pada masa yang sama:");
    public static string T319No(string name, IReadOnlyList<string> when) => PromptLanguage.A($"不撞。「{name}」是 {PaList(when)}，{(when.Count > 1 ? "这几次" : "那段时间")}没有别的安排。", $"No. \"{name}\" is on {PaList(when)}, and nothing else is at {(when.Count > 1 ? "these times" : "that time")}.", $"Tidak. \"{name}\" pada {PaList(when)}, dan tiada yang lain pada masa itu.");
    public static string T319Beside(IReadOnlyList<string> lines) => PromptLanguage.A($"那天另外有一件没有钟点的：{PaList(lines)}。", $"That day also has something without a time: {PaList(lines)}.", $"Hari itu juga ada perkara tanpa masa: {PaList(lines)}.");
    public static string T319AllDay(string name, string day, IReadOnlyList<string> others) => PromptLanguage.A($"「{name}」是 {day} 全天，没有钟点，所以不算和谁撞。", $"\"{name}\" is all day on {day}, without a time, so it is not counted as a clash.", $"\"{name}\" ialah entri sepanjang hari pada {day}, tanpa masa, jadi tidak dikira bertindih.")
        + (others.Count == 0 ? PromptLanguage.A("那天也没有别的安排。", " Nothing else is on that day.", " Tiada yang lain pada hari itu.") : PromptLanguage.A("那天还有：", " That day also has:", " Hari itu juga ada:") + string.Concat(others.Distinct().Select(o => "\n- " + o)));
    public static string T319Task(string line) => PromptLanguage.A($"这是一个任务：{line}。任务只有截止时间，不占时间段，所以不会撞。", $"That is a task: {line}. A task has only a deadline and takes up no hours, so it clashes with nothing.", $"Itu ialah tugas: {line}. Tugas hanya ada tarikh akhir, jadi tidak bertindih dengan apa-apa.");

    /// <summary>12-26: what is not done yet, by the day it is due.</summary>
    public static string T320(int count) => PromptLanguage.A($"还没做完的任务有 {count} 个，按截止日期排：", count == 1 ? "1 task is not done yet:" : $"{count} tasks are not done yet, by the day they are due:", $"{count} tugas belum siap, mengikut tarikh akhir:");
    public static string T320None() => PromptLanguage.A("任务都做完了，现在没有没做的。", "There is nothing left to do: no task is open.", "Tiada tugas yang belum siap.");
    public static string T320Past() => PromptLanguage.A("，已经过了截止日期", ", past its date", ", sudah lepas tarikh akhir");
    public static string T320NoDay() => PromptLanguage.A("（没有截止日期）", " (no date)", " (tiada tarikh akhir)");
    public static string T320More(int more) => PromptLanguage.A($"另外还有 {more} 个，在「任务」页。", $"{more} more are on the Tasks page.", $"{more} lagi ada di halaman Tugas.");
    public static string T320Waiting() => PromptLanguage.A("还等你确认、没进任务的：", "Still waiting for you to confirm, and not in your tasks yet:", "Masih menunggu pengesahan anda, belum menjadi tugas:");

    /// <summary>12-26: what comes after a thing.</summary>
    public static string T321(string name, string when, string line) => PromptLanguage.A($"「{name}」（{when}）之后是：{line}。", $"After \"{name}\" ({when}) comes: {line}.", $"Selepas \"{name}\" ({when}): {line}.");
    public static string T321None(string name, string when) => PromptLanguage.A($"「{name}」（{when}）之后，日历里没有别的安排了。", $"There is nothing in your calendar after \"{name}\" ({when}).", $"Tiada apa-apa dalam kalendar anda selepas \"{name}\" ({when}).");

    /// <summary>12-26: the next entry of the calendar.</summary>
    public static string T322(string line) => PromptLanguage.A($"下一件是：{line}。", $"Next is: {line}.", $"Yang seterusnya: {line}.");
    public static string T322None() => PromptLanguage.A("日历里后面没有安排了。", "There is nothing ahead in your calendar.", "Tiada apa-apa lagi dalam kalendar anda.");
    public static string T322Waiting(string line) => PromptLanguage.A($"更早的还有一件，等你确认才进日历：{line}。", $"Something earlier is waiting for you to confirm it: {line}.", $"Ada yang lebih awal, menunggu pengesahan anda: {line}.");

    /// <summary>12-26: how early, as it was said, for T32.</summary>
    public static string T323Span(string span) => PromptLanguage.A($"提前{span}", $"{span} before", $"{span} lebih awal");

    /// <summary>12-26: a start that cannot be moved by itself.</summary>
    public static string T324Task(string line) => PromptLanguage.A($"这是一个任务：{line}。任务只有截止时间，没有开始时间，所以没有改。", $"That is a task: {line}. A task has a deadline and no start, so nothing was changed.", $"Itu ialah tugas: {line}. Tugas tiada masa mula, jadi tiada apa-apa yang diubah.");
    public static string T324AllDay(string name, string day) => PromptLanguage.A($"「{name}」是 {day} 全天，没有开始的钟点，所以没有改。要定时间，告诉我几点到几点。", $"\"{name}\" is all day on {day} and has no start time, so nothing was changed. Tell me from when to when if you want to set one.", $"\"{name}\" ialah entri sepanjang hari pada {day} tanpa masa mula, jadi tiada apa-apa yang diubah. Beritahu saya masanya jika mahu menetapkannya.");
    public static string T324Cannot(string name, string when, bool before) => PromptLanguage.A($"「{name}」是 {when}，这样改{(before ? "就到前一天去了" : "开始就不在结束之前了")}，所以没有改。告诉我几点到几点就行。", $"\"{name}\" is on {when}. {(before ? "That would start on the day before" : "It would no longer start before it ends")}, so nothing was changed. Tell me from when to when.", $"\"{name}\" pada {when}. Perubahan itu tidak sesuai dengan masanya, jadi tiada apa-apa yang diubah. Beritahu saya masa mula dan tamatnya.");

    /// <summary>12-26: a task has no place.</summary>
    public static string T325Task(string line) => PromptLanguage.A($"这是一个任务：{line}。任务没有地点这一项，所以没有改。", $"That is a task: {line}. A task has no place, so nothing was changed.", $"Itu ialah tugas: {line}. Tugas tiada tempat, jadi tiada apa-apa yang diubah.");

    /// <summary>12-26: several of one name, and the sentence says none of their days.</summary>
    public static string T326(string name, int count, bool card = false) => PromptLanguage.A($"叫「{name}」的{(card ? "卡片" : string.Empty)}有 {count} 个，先没有动。{(card ? "你说的是哪一天的？" : "带上是哪一天，再说一次就行。")}", $"There are {count} {(card ? "cards " : string.Empty)}called \"{name}\", so nothing was changed. {(card ? "Which day do you mean?" : "Please say it again with the day.")}", $"Ada {count} yang bernama \"{name}\", jadi tiada apa-apa yang diubah. Hari yang mana satu?");
    public static string T326Part(string line) => PromptLanguage.A($"这一条和别的一起在一张卡片里等确认：{line}。请在「待确认」页上改。", $"This one waits on a card together with something else: {line}. Change it on the To confirm page.", $"Yang ini menunggu bersama perkara lain pada satu kad: {line}. Sila ubah di halaman pengesahan.");

    /// <summary>12-26: a card to drop that is not there.</summary>
    public static string T327There(string name, string line, bool task) => PromptLanguage.A($"「待确认」里没有「{name}」的卡片，它已经在{(task ? "任务" : "日历")}里了：{line}。我没有动它；要删，在{(task ? "「任务」" : "「日历」")}页上删。", $"There is no card for \"{name}\" under To confirm; it is in your {(task ? "tasks" : "calendar")} already: {line}. I did not touch it. You can delete it on the {(task ? "Tasks" : "Calendar")} page.", $"Tiada kad untuk \"{name}\" yang menunggu; ia sudah ada dalam {(task ? "tugas" : "kalendar")} anda: {line}. Saya tidak mengubahnya. Anda boleh memadamnya di halaman {(task ? "Tugas" : "Kalendar")}.");
    public static string T327None(string name) => PromptLanguage.A($"「待确认」里没有「{Shown(name)}」的卡片，所以没有动什么。", $"There is no card for \"{Shown(name)}\" under To confirm, so nothing was changed.", $"Tiada kad untuk \"{Shown(name)}\" yang menunggu, jadi tiada apa-apa yang diubah.");
    public static string T327Waiting() => PromptLanguage.A("现在等确认的是：", "Waiting now:", "Yang menunggu sekarang:");

    /// <summary>12-26: a course that is nowhere, and no plan of another one either.</summary>
    public static string T328(string course) => PromptLanguage.A($"知识库里没有 {course} 的课程计划，这个我答不出来。把它导入「知识库」以后再问我。", $"There is no course plan of {course} in Knowledge, so I can't answer that. Import it in Knowledge and ask me again.", $"Tiada pelan kursus {course} di halaman Rujukan, jadi saya tidak dapat menjawabnya. Import pelan itu di halaman Rujukan dan tanya sekali lagi.");

    /// <summary>12-26: no course was named, and there are several plans.</summary>
    public static string T329(string file) => PromptLanguage.A($"按《{file}》：", $"By {file}: ", $"Mengikut {file}: ");
    public static string T329Many(int count) => PromptLanguage.A($"没说是哪门课，有 {count} 份课程计划对得上：", $"You did not say which course; {count} course plans fit:", $"Anda tidak menyatakan kursus yang mana; {count} pelan kursus sepadan:");

    /// <summary>12-26: a word looked for in a course plan.</summary>
    public static string T330(string file, bool itself, IReadOnlyList<string> lines, int more) => PromptLanguage.A($"{(itself ? "有，" : string.Empty)}《{file}》里写的是：", $"{(itself ? "Yes. " : string.Empty)}{file} says:", $"{(itself ? "Ya. " : string.Empty)}{file} menyatakan:") + string.Concat(lines.Select(l => PromptLanguage.A($"\n- 「{l}」", $"\n- \"{l}\"", $"\n- \"{l}\"")))
        + (more > 0 ? "\n" + PromptLanguage.A($"另外还有 {more} 处写到它。", $"It comes up in {more} more place{(more == 1 ? string.Empty : "s")} there.", $"Ada {more} lagi tempat yang menyebutnya.") : string.Empty);
    /// <summary>The plan has a rule for another part only.</summary>
    public static string T416(string thing, string file, IReadOnlyList<string> lines) => PromptLanguage.A($"《{file}》里没有单独写{Spaced(thing)}，相关的只有：", $"{file} says nothing about {thing} itself. What comes near:", $"{file} tidak menyebut apa-apa tentang {thing} secara khusus. Yang berkaitan:")
        + string.Concat(lines.Select(l => PromptLanguage.A($"\n- 「{l}」", $"\n- \"{l}\"", $"\n- \"{l}\""))) + PromptLanguage.A("\n问老师最稳。", "\nIt is safest to ask your lecturer.", "\nLebih selamat bertanya kepada pensyarah anda.");

    public static string T330None(string thing, IReadOnlyList<string> files) => PromptLanguage.A($"我在{string.Join("、", files.Select(f => $"《{f}》"))}里没找到写{Spaced(thing)}的句子，问老师最稳。", $"I did not find a sentence about {(System.Text.RegularExpressions.Regex.IsMatch(thing, @"^(?:text\s*book|lab|group\s+project|resit|re-?take|make-?up\s+\w+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "a " : string.Empty)}{thing} in {PaList(files)}. It is safest to ask your lecturer.", $"Saya tidak menemui ayat tentang {thing} dalam {PaList(files)}. Lebih selamat bertanya kepada pensyarah anda.");

    private static string Spaced(string thing) => Regex.IsMatch(thing, "^[A-Za-z0-9]") ? $" {thing} " : thing;

    /// <summary>12-26: how many weeks lie between two parts of a plan.</summary>
    public static string T331(string a, string b, int weeks, (int From, int? Until) wa, (int From, int? Until) wb) => PromptLanguage.A(weeks == 0 ? "在同一周：" : $"隔 {weeks} 周：", weeks == 0 ? "They are in the same week: " : weeks == 1 ? "1 week: " : $"{weeks} weeks: ", $"{weeks} minggu: ")
        + PaList([T331At(a, wa.From, wa.Until), T331At(b, wb.From, wb.Until)]) + PromptLanguage.A("。", ". ", ". ") + (wa.Until is null && wb.Until is null ? string.Empty : PromptLanguage.A("按各自的第一周算。", "Counted from the first week of each. ", "Dikira dari minggu pertama setiap satu. "));
    public static string T331At(string thing, int week, int? until) => PromptLanguage.A($"{thing}在第 {week}{(until is { } u ? $"–{u}" : string.Empty)} 周", $"{thing} is in week {week}{(until is { } v ? $"–{v}" : string.Empty)}", $"{thing} pada minggu {week}{(until is { } w ? $"–{w}" : string.Empty)}");
    public static string T331On(string thing, string date) => PromptLanguage.A($"{thing}在 {date}", $"{thing} is on {date}", $"{thing} pada {date}");
    public static string T331More(string thing) => PromptLanguage.A($"{thing}写在不止一周里", $"{thing} stands in more than one week", $"{thing} ada pada lebih daripada satu minggu");
    public static string T331Unknown(string thing) => PromptLanguage.A($"我没找到{thing}在哪一周", $"I did not find the week of {thing}", $"saya tidak menemui minggu untuk {thing}");
    public static string T331Days(string a, string b, int days, string da, string db) => PromptLanguage.A(
            days % 7 == 0 ? $"隔 {days / 7} 周：" : $"隔 {days} 天，也就是 {days / 7} 周多 {days % 7} 天：",
            days % 7 == 0 ? $"{days / 7} week{(days == 7 ? string.Empty : "s")}: " : $"{days} days, which is {days / 7} week{(days / 7 == 1 ? string.Empty : "s")} and {days % 7} day{(days % 7 == 1 ? string.Empty : "s")}: ", $"{days} hari: ")
        + PaList([T331On(a, da), T331On(b, db)]) + PromptLanguage.A("。", ". ", ". ");
    public static string T331Open(IReadOnlyList<string> known) => PromptLanguage.A($"{string.Join("；", known)}。所以算不出隔几周。", $"{char.ToUpperInvariant(known[0][0])}{known[0][1..]}; {known[1]}. So the weeks between them can't be worked out. ", $"{string.Join("; ", known)}. Jadi jarak minggunya tidak dapat dikira. ");
    public static string T331Said(IReadOnlyList<string> lines) => PromptLanguage.A("资料里写的是：", "The material says:", "Bahan menyatakan:") + string.Concat(lines.Select(l => PromptLanguage.A($"\n- 「{l}」", $"\n- \"{l}\"", $"\n- \"{l}\"")));

    /// <summary>12-26: what is left of a mark for late work.</summary>
    public static string T332Marks(string left, string score, int days, string per) => PromptLanguage.A($"{left} 分：{score} − {days} 天 × {per} 分 = {left}。", $"{left}: {score} − {days} × {per} = {left}. ", $"{left}: {score} − {days} × {per} = {left}. ");
    public static string T332Full(string left, string score, int days, string per) => PromptLanguage.A($"{left} 分：每天扣总分（按 100 分算）的 {per}%，{score} − {days} × {per} = {left}。", $"{left}: {per}% of the full mark (taken as 100) goes for each day, so {score} − {days} × {per} = {left}. ", $"{left}: {per}% daripada markah penuh (diambil sebagai 100) ditolak setiap hari, jadi {score} − {days} × {per} = {left}. ");
    public static string T332Own(string left, string score, int days, string per) => PromptLanguage.A($"{left} 分：每天扣你得分的 {per}%，{score} × (100% − {days} × {per}%) = {left}。", $"{left}: {per}% of the mark you got goes for each day, so {score} × (100% − {days} × {per}%) = {left}. ", $"{left}: {per}% daripada markah anda ditolak setiap hari, jadi {score} × (100% − {days} × {per}%) = {left}. ");
    public static string T332Both(string full, string own, string score, int days, string per) => PromptLanguage.A($"规定没说 {per}% 是按总分还是按你的得分算，两种都写出来：\n- 按总分（100 分）：{score} − {days} × {per} = {full} 分\n- 按你的得分：{score} × (100% − {days} × {per}%) = {own} 分\n", $"The rule does not say whether the {per}% is of the full mark or of the mark you got, so here are both:\n- of the full mark (100): {score} − {days} × {per} = {full}\n- of the mark you got: {score} × (100% − {days} × {per}%) = {own}\n", $"Peraturan itu tidak menyatakan sama ada {per}% dikira daripada markah penuh atau markah anda, jadi inilah kedua-duanya:\n- markah penuh (100): {score} − {days} × {per} = {full}\n- markah anda: {score} × (100% − {days} × {per}%) = {own}\n");
    public static string T332Rule(IReadOnlyList<string> rule) => PromptLanguage.A($"资料里写的是{string.Concat(rule.Select(r => $"「{r}」"))}。这是按这条规定算出来的，最后以老师说的为准。", $"The material says: {string.Join(" ", rule.Select(r => $"\"{r}\""))}. This is only worked out by that rule; your lecturer decides.", $"Bahan menyatakan: {string.Join(" ", rule.Select(r => $"\"{r}\""))}. Ini hanya kiraan mengikut peraturan itu; pensyarah anda yang menentukan.");
    public static string T332Shut(IReadOnlyList<string> rule, int most) => PromptLanguage.A($"迟交超过 {most} 天，按规定就没有分了，所以不用往下算。资料里写的是{string.Concat(rule.Select(r => $"「{r}」"))}。有特殊情况，直接问老师。", $"By the rule, work more than {most} days late gets no mark, so there is nothing to work out. The material says: {string.Join(" ", rule.Select(r => $"\"{r}\""))}. If you have a special reason, ask your lecturer.", $"Mengikut peraturan, kerja yang lewat lebih daripada {most} hari tidak mendapat markah, jadi tiada apa-apa untuk dikira. Bahan menyatakan: {string.Join(" ", rule.Select(r => $"\"{r}\""))}. Jika ada sebab khas, tanya pensyarah anda.");
    public static string T332None(string file) => PromptLanguage.A($"我在《{file}》里没找到迟交怎么扣分，所以算不出来，问老师最稳。", $"I did not find a rule for late work in {file}, so I can't work it out. It is safest to ask your lecturer.", $"Saya tidak menemui peraturan kerja lewat dalam {file}, jadi saya tidak dapat mengiranya. Lebih selamat bertanya kepada pensyarah anda.");
    public static string T332Other(string thing, IReadOnlyList<string> rules) => PromptLanguage.A($"我没找到「{thing}」迟交怎么扣分，所以没有算。写到迟交的是：", $"I did not find what happens when \"{thing}\" is late, so I did not work it out. What is said about late work:", $"Saya tidak menemui peraturan jika \"{thing}\" lewat, jadi saya tidak mengiranya. Yang dinyatakan tentang kerja lewat:") + string.Concat(rules.Select(r => PromptLanguage.A($"\n- 「{r}」", $"\n- \"{r}\"", $"\n- \"{r}\"")));
    public static string T332Unread(IReadOnlyList<string> rules) => PromptLanguage.A("这条规定没法直接按天算，原文是：", "This rule can't simply be counted by the day. It says:", "Peraturan ini tidak dapat dikira mengikut hari sahaja. Bunyinya:") + string.Concat(rules.Select(r => PromptLanguage.A($"\n- 「{r}」", $"\n- \"{r}\"", $"\n- \"{r}\""))) + "\n" + PromptLanguage.A("最后以老师说的为准。", "Your lecturer decides.", "Pensyarah anda yang menentukan.");

    /// <summary>12-26: the mark one part needs for a total.</summary>
    public static string T333(string thing, string goal, string need, string have, string sum, bool over, bool enough, IReadOnlyList<string> open) => (enough
            ? PromptLanguage.A($"已经够了：现有的分数加起来是 {have} 分，不到 {thing} 就有 {goal} 分了。", $"You already have enough: the marks so far come to {have}, which reaches {goal} without {thing}. ", $"Sudah mencukupi: markah setakat ini ialah {have}, mencapai {goal} tanpa {thing}. ")
            : over ? PromptLanguage.A($"{thing}要 {need} 分，超过了满分 100，{(open.Count > 0 ? "只靠它" : "所以")}到不了 {goal} 分。", $"{thing} would have to be {need}, which is more than 100, so {goal} can't be reached{(open.Count > 0 ? " by it alone" : string.Empty)}. ", $"{thing} perlu {need}, melebihi 100, jadi {goal} tidak dapat dicapai{(open.Count > 0 ? " dengannya sahaja" : string.Empty)}. ")
            : PromptLanguage.A($"{thing}要考 {need} 分。", $"You need {need} in {thing}. ", $"Anda perlukan {need} dalam {thing}. "))
        + PromptLanguage.A($"算法：{sum}。", $"The sum: {sum}. ", $"Kiraannya: {sum}. ")
        + (open.Count > 0 ? PromptLanguage.A($"还没有分数的是 {PaList(open)}，先没算进去；它有分了，{thing}要的会少一些。", $"Not counted in yet, for there is no mark: {PaList(open)}. Any mark there lowers what you need. ", $"Belum dikira kerana belum ada markah: {PaList(open)}. Sebarang markah di situ mengurangkan apa yang anda perlukan. ") : string.Empty);
    public static string T333Unknown(IReadOnlyList<string> things, string file) => PromptLanguage.A($"我在《{file}》里没找到{PaList(things.Select(t => $"「{t}」").ToList())}占多少，所以算不出来。", $"I did not find how much {PaList(things.Select(t => $"\"{t}\"").ToList())} counts in {file}, so I can't work it out. ", $"Saya tidak menemui peratusan {PaList(things.Select(t => $"\"{t}\"").ToList())} dalam {file}, jadi saya tidak dapat mengiranya. ");
}
