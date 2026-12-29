using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-4 R1, R3 to R7: the entry a notice is about, and the change it makes to it. <see cref="ChangeMatch"/> scores; one entry
/// settled on gets the change, one to four that come close are asked about, and with none the notice is something new. Nothing here writes:
/// the changes go on a card, and the calendar changes once the student confirms it.
/// </summary>
public sealed class NoticeChanges(IScheduleStore schedule, ITaskStore tasks, IApprovalGate gate)
{
    /// <summary>R5: the points an entry needs to be asked about.</summary>
    public const int Close = 3;

    /// <summary>R5: how many are asked about at most.</summary>
    public const int Most = 4;

    /// <summary>Why the old values were archived, for the archived copy.</summary>
    public const string Reason = "changed by a notice";

    public enum Fit { One, Which, None }

    /// <summary>
    /// An entry a notice may be about: a calendar entry, an unfinished task, or both when they are one thing (a mail's deadline is a task
    /// and an entry of the same name on its day). <paramref name="WaitingId"/>: the card under To confirm that already changes it, or that
    /// it is still on (then there is no row yet).
    /// </summary>
    public sealed record Target(string Key, string Title, DateTime? Date, string Start, string End, ScheduleBlock? Block, TaskItem? Task, string? WaitingId)
    {
        /// <summary>It is only on a card so far.</summary>
        public bool OnlyWaiting => Block is null && Task is null;
    }

    public sealed record Found(Fit Fit, IReadOnlyList<Target> Targets);

    /// <summary>R3, R5 and ruling 14 (待定 1128): one settled on whose name the notice gives and whose hour it does not contradict; else those that come close.</summary>
    public async Task<Found> FindAsync(ChangeNotice notice, DateTime today, CancellationToken ct = default)
    {
        var (targets, candidates) = await GatherAsync(today, ct).ConfigureAwait(false);
        var pick = ChangeMatch.Pick(notice.Clue, candidates);
        var byKey = targets.ToDictionary(t => t.Key, StringComparer.Ordinal);
        if (pick.Match is { } one && one.Firm && !OtherHour(notice, one.Candidate)) return new Found(Fit.One, [byKey[one.Candidate.Key]]);
        // an entry that only stands on the old day is not what the notice is about; at the old hour as well it may be
        var close = pick.Ranked.Where(s => s.Points >= Close && (s.Named || s.Points > Close)).Take(Most).Select(s => byKey[s.Candidate.Key]).ToList();
        return new Found(close.Count > 0 ? Fit.Which : Fit.None, close);
    }

    /// <summary>The entry an R5 answer names; null when it has gone since.</summary>
    public async Task<Target?> ByKeyAsync(string key, DateTime today, CancellationToken ct = default) =>
        (await GatherAsync(today, ct).ConfigureAwait(false)).Targets.FirstOrDefault(t => t.Key == key);

    private static bool OtherHour(ChangeNotice notice, ChangeMatch.Candidate candidate) =>
        !string.IsNullOrEmpty(notice.Clue.OldStart) && !string.IsNullOrEmpty(candidate.Start) && candidate.Start != notice.Clue.OldStart;

    /// <summary>R1: the entries from today on, the unfinished tasks and the cards under To confirm.</summary>
    private async Task<(List<Target> Targets, List<ChangeMatch.Candidate> Candidates)> GatherAsync(DateTime today, CancellationToken ct)
    {
        var blocks = await schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(200)), ct).ConfigureAwait(false);
        var open = (await tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
        var pending = gate.Pending();
        var targets = new List<Target>();
        var candidates = new List<ChangeMatch.Candidate>();
        var paired = new HashSet<int>();

        void Add(Target t)
        {
            targets.Add(t);
            candidates.Add(new ChangeMatch.Candidate(t.Key, t.Title, t.Date ?? DateTime.MinValue, t.Start));
        }

        foreach (var b in blocks)
        {
            if (!DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            var title = PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place).Title;
            // one thing in two rows: linked, or the same name on the same day (a mail's card writes both)
            var task = open.FirstOrDefault(t => !paired.Contains(t.Id)
                && (t.Id == b.TaskId || string.Equals(t.Title.Trim(), title.Trim(), StringComparison.Ordinal) && TaskDue.TryParse(t.Due, out var due, out _) && Iso(due.ToDateTime(TimeOnly.MinValue)) == b.Date));
            if (task is not null) paired.Add(task.Id);
            var start = b.Start is { Length: > 0 } s ? s : task is not null && TaskDue.TryParse(task.Due, out _, out var at) && at is { } clock ? clock.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;
            Add(new Target((task is null ? string.Empty : $"task:{task.Id}+") + $"block:{b.Id}", title, day, start, b.End ?? string.Empty, b, task,
                WaitingFor(pending, PlannerTools.TargetScheduleUpdate, b.Id) ?? (task is null ? null : WaitingFor(pending, BuiltinTools.TargetTasksUpdate, task.Id))));
        }

        foreach (var t in open.Where(t => !paired.Contains(t.Id)))
        {
            var dated = TaskDue.TryParse(t.Due, out var day, out var at);
            Add(new Target($"task:{t.Id}", t.Title, dated ? day.ToDateTime(TimeOnly.MinValue) : null, dated && at is { } clock ? clock.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty,
                string.Empty, null, t, WaitingFor(pending, BuiltinTools.TargetTasksUpdate, t.Id)));
        }

        // an entry whose change waits is known by the new time as well: "moved again, from Monday to Tuesday"
        foreach (var t in targets.Where(t => t.WaitingId is not null).ToList())
            if (gate.Get(t.WaitingId!) is { } card && NewTimeOf(card) is { } now)
                candidates.Add(new ChangeMatch.Candidate(t.Key, t.Title, now.Date, now.Start));

        foreach (var p in pending)
        {
            // one new thing on a card: an entry, a task, or the two of a mail; a plan's many entries and the portal's own cards are not
            var entries = p.Changes.Where(c => c.Target == PlannerTools.TargetScheduleAdd).ToList();
            var todo = p.Changes.Where(c => c.Target == BuiltinTools.TargetTasksAdd).ToList();
            if (entries.Count > 1 || todo.Count > 1 || entries.Count + todo.Count != p.Changes.Count || p.Changes.Count == 0) continue;
            var payload = (entries.FirstOrDefault() ?? todo[0]).Payload;
            var when = Text(payload, "date") ?? Text(payload, "due");
            if (!TaskDue.TryParse(when, out var day, out var at)) continue;
            Add(new Target("card:" + p.Id, Text(payload, "title") ?? string.Empty, day.ToDateTime(TimeOnly.MinValue),
                Text(payload, "start") ?? (at is { } clock ? clock.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty), Text(payload, "end") ?? string.Empty, null, null, p.Id));
        }

        return (targets, candidates);
    }

    private static string? WaitingFor(IReadOnlyList<Proposal> pending, string target, int id) =>
        pending.FirstOrDefault(p => p.Changes.Any(c => c.Target == target && IdOf(c.Payload) == id))?.Id;

    private static (DateTime Date, string Start)? NewTimeOf(Proposal card)
    {
        foreach (var c in card.Changes.OrderBy(c => c.Target == PlannerTools.TargetScheduleUpdate ? 0 : 1))
            if (c.Target is PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate && TaskDue.TryParse(Text(c.Payload, "date") ?? Text(c.Payload, "due"), out var day, out var at))
                return (day.ToDateTime(TimeOnly.MinValue), Text(c.Payload, "start") is { Length: > 0 } s ? s : at?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty);
        return null;
    }

    // ---------- the change ----------

    /// <summary>What a notice does to an entry: the writes, when it was and will be (for the card and the answer), and whether anything changes at all.</summary>
    /// <param name="Changes">Empty for an entry only on a card that the notice calls off: there is nothing to take away yet.</param>
    /// <param name="Same">The entry is like that already (the student changed it, or the notice came twice).</param>
    /// <param name="Over">The end on the next day when the kept length runs past midnight; the entry ends at 23:59 then (22a K5).</param>
    public sealed record Plan(IReadOnlyList<Change> Changes, string Was, string Now, DateTime? Date, string Start, string End, bool Same, string? Over);

    /// <summary>
    /// R4, R6, R7. What the notice does not say stays: the hours when only the day changes, the length when it gives no end, the place, the
    /// link. A change of the same entry that waits already is worked on from what it holds.
    /// </summary>
    public Plan PlanFor(ChangeNotice notice, Target target)
    {
        var held = target.WaitingId is { } id ? gate.Get(id) : null;
        if (target.OnlyWaiting) return OnCard(notice, target, held);

        string When(DateTime? d, string s, string e) => d is { } day
            ? FrameMessages.When(day, s.Length == 0 ? null : s, e.Length == 0 ? null : e, s.Length == 0)
            : PromptLanguage.A("没有截止日期", "no deadline");
        var was = When(target.Date, target.Start, target.End);
        var changes = new List<Change>();
        if (notice.Kind is ChangeNoticeKind.Cancelled or ChangeNoticeKind.PutOff)
        {
            if (target.Task is { } gone)
                changes.Add(new Change(PlannerTools.TargetTasksArchive, JsonSerializer.Serialize(new Dictionary<string, object?>
                    { ["id"] = gone.Id, ["title"] = gone.Title, ["due"] = gone.Due, ["reason"] = Reason })));
            if (target.Block is { } off)
                changes.Add(new Change(PlannerTools.TargetScheduleArchive, JsonSerializer.Serialize(new Dictionary<string, object?>
                    { ["id"] = off.Id, ["date"] = off.Date, ["start"] = off.Start, ["end"] = off.End, ["title"] = target.Title, ["place"] = off.Place, ["reason"] = Reason })));
            return new Plan(changes, was, string.Empty, target.Date, target.Start, target.End, false, null);
        }

        // a change that waits already holds the time to work from
        string Held(string name, string or) => held?.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleUpdate) is { } c ? Text(c.Payload, name) ?? or : or;
        var heldTask = held?.Changes.FirstOrDefault(c => c.Target == BuiltinTools.TargetTasksUpdate);
        var (date, start, end) = (target.Date, target.Start, target.End);
        if (held is not null)
        {
            if (target.Block is not null) (date, start, end) = (Day(Held("date", string.Empty)) ?? date, Held("start", start), Held("end", end));
            else if (heldTask is not null && TaskDue.TryParse(Text(heldTask.Payload, "due"), out var d, out var a))
                (date, start) = (d.ToDateTime(TimeOnly.MinValue), a?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty);
        }

        var (day, from, to, over) = Moved(notice, date, start, end);
        var now = When(day, from, to);
        var link = notice.Link is { } l && l != (target.Block?.Link ?? string.Empty) ? l : null;
        var hadPlace = target.Block is { } at ? PlannerTools.TitleAndPlace(at.Title ?? string.Empty, at.Place).Place : null;
        var place = notice.Place is { } p && !string.Equals(p, hadPlace, StringComparison.OrdinalIgnoreCase) ? p : null;

        if (target.Task is { } task && day is { } dueDay && notice.Kind != ChangeNoticeKind.Link)
        {
            // the task keeps its hour only when it had one, or when it stands alone and the notice gives one
            var hour = TaskDue.TryParse(task.Due, out _, out var clock) && clock is not null || target.Block is null ? from : string.Empty;
            var due = TaskDue.Format(Iso(dueDay), hour.Length == 0 ? null : hour);
            if (due != task.Due)
                changes.Add(new Change(BuiltinTools.TargetTasksUpdate, JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["id"] = task.Id, ["title"] = task.Title, ["due"] = due, ["level"] = task.Level, ["reason"] = Reason,
                    ["was"] = new Dictionary<string, string?> { ["due"] = task.Due },
                })));
        }

        if (target.Block is { } block && day is { } blockDay)
        {
            // an all-day entry beside a task with an hour stays all-day: the hour is the task's
            var allDay = block.Start is null or "" && (target.Task is not null || notice.Start is null);
            var (blockStart, blockEnd) = allDay ? (string.Empty, string.Empty) : (from, to);
            if (Iso(blockDay) != block.Date || blockStart != (block.Start ?? string.Empty) || blockEnd != (block.End ?? string.Empty) || link is not null || place is not null)
            {
                var payload = new Dictionary<string, object?>
                {
                    ["id"] = block.Id, ["date"] = Iso(blockDay), ["start"] = blockStart, ["end"] = blockEnd, ["title"] = target.Title, ["reason"] = Reason,
                    ["was"] = new Dictionary<string, string?> { ["date"] = block.Date, ["start"] = block.Start, ["end"] = block.End, ["title"] = target.Title, ["place"] = hadPlace },
                };
                if ((place ?? hadPlace) is { } where) payload["place"] = where;
                if (link is not null) payload["link"] = link;
                changes.Add(new Change(PlannerTools.TargetScheduleUpdate, JsonSerializer.Serialize(payload)));
            }
        }

        // the card that waits says so already
        var same = changes.Count == 0 || held is not null && changes.Count == held.Changes.Count
            && changes.All(c => held.Changes.Any(h => h.Target == c.Target && new[] { "date", "due", "start", "end", "place", "link" }.All(f => Text(h.Payload, f) == Text(c.Payload, f))));
        return new Plan(changes, was, now, day, from, to, same, over);
    }

    // ---------- a mail's card ----------

    /// <summary>What a mail's card holds beside its writes, in the first of them: what the notice does, the entries asked about (R5) and what the student picked.</summary>
    public const string About = "about";

    /// <summary>R5, picked: none of them, it is something new.</summary>
    public const string New = "new";

    /// <param name="Kind">What the notice does.</param>
    /// <param name="Notice">Kept while there is a question, so the change can be made once an entry is picked.</param>
    /// <param name="Maybe">The entries asked about, by key; empty when one was settled on or none came close.</param>
    /// <param name="Picked">The entry the card changes, <see cref="New"/>, or null while the student has not said.</param>
    /// <param name="AsNew">The card as something new, for 「都不是」.</param>
    public sealed record Told(ChangeNoticeKind Kind, ChangeNotice? Notice, IReadOnlyList<string> Maybe, string? Picked, IReadOnlyList<Change>? AsNew)
    {
        /// <summary>The entry the card changes, when it was and when it will be, for the card.</summary>
        public Shift? Entry { get; init; }

        /// <summary>R5: none came close.</summary>
        public bool NotFound => Maybe.Count == 0 && Picked is null or New;

        public bool Asks => Maybe.Count > 0 && Picked is null;
    }

    /// <param name="Date">When it will be; the same as before for one called off or another link.</param>
    public sealed record Shift(string Title, DateTime? WasDate, string WasStart, string WasEnd, DateTime? Date, string Start, string End);

    private static Shift ShiftOf(Target t, Plan p) => new(t.Title, t.Date, t.Start, t.End, p.Date, p.Start, p.End);

    /// <param name="WaitingId">The card under To confirm that gets this instead of a new one.</param>
    /// <param name="Same">The calendar is like that already, so no card is made.</param>
    public sealed record Card(IReadOnlyList<Change> Changes, string? Title, string? Line, string? WaitingId, bool Same);

    /// <summary>
    /// R4 to R7 for a mail, where nobody can be asked at once: the change of the one entry; with several, the card as something new that asks
    /// which one; with none, the card as something new that says so.
    /// </summary>
    public Card CardFor(ChangeNotice notice, Found found, IReadOnlyList<Change> asNew)
    {
        if (found.Fit == Fit.One)
        {
            var target = found.Targets[0];
            var plan = PlanFor(notice, target);
            // called off before it was in the calendar: the card that waits says so, and the student ignores it
            if (plan.Changes.Count == 0 && target.OnlyWaiting && gate.Get(target.WaitingId!) is { } waiting)
                return new Card(waiting.Changes, null, NoticeMessages.CardLine(notice, target, plan), waiting.Id, false);
            // a new thing on a card stays a new thing, at the new time; its line says what it was
            if (target.OnlyWaiting) return new Card(plan.Changes, null, NoticeMessages.CardLine(notice, target, plan), target.WaitingId, plan.Same);
            return new Card(plan.Same ? [] : With(plan.Changes, new Told(notice.Kind, null, [], target.Key, null) { Entry = ShiftOf(target, plan) }), NoticeMessages.CardTitle(notice, target.Title),
                NoticeMessages.CardLine(notice, target, plan), notice.Kind is ChangeNoticeKind.Cancelled or ChangeNoticeKind.PutOff ? null : target.WaitingId, plan.Same);
        }

        // another link for a class the calendar does not have: the mail is read as before
        if (found.Fit == Fit.None && (notice.Kind == ChangeNoticeKind.Link || notice.OnlyPlace)) return new Card(asNew, null, null, null, false);
        // one that is only on a card has no row to change; its own card can be edited
        var maybe = found.Targets.Where(t => !t.OnlyWaiting).Select(t => t.Key).ToList();
        return new Card(With(asNew, new Told(notice.Kind, maybe.Count == 0 ? null : notice, maybe, null, maybe.Count == 0 ? null : asNew)), null,
            maybe.Count == 0 ? NoticeMessages.T102Card() : null, null, false);
    }

    /// <summary>What a card's notice says; null for a card of something else.</summary>
    public static Told? ToldBy(Proposal card)
    {
        if (card.Changes.Count == 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(card.Changes[0].Payload);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(About, out var about) && about.ValueKind == JsonValueKind.Object
                ? about.Deserialize<Told>() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The entries a card asks about that are still there, in the order they came.</summary>
    public async Task<IReadOnlyList<Target>> AskedAsync(Told told, DateTime today, CancellationToken ct = default)
    {
        if (told.Maybe.Count == 0) return [];
        var targets = (await GatherAsync(today, ct).ConfigureAwait(false)).Targets;
        return told.Maybe.Select(k => targets.FirstOrDefault(t => t.Key == k)).OfType<Target>().ToList();
    }

    /// <summary>R5: the student says which entry it is, or <see cref="New"/>. The card holds that change; it can still be said otherwise until it is confirmed. False when the entry has gone since.</summary>
    public async Task<bool> PickAsync(string cardId, string key, DateTime today, CancellationToken ct = default)
    {
        if (gate.Get(cardId) is not { Status: ProposalStatus.Pending } card || ToldBy(card) is not { Notice: { } notice, AsNew: { } asNew } told) return false;
        // what the student corrected on the card as something new is kept while they look at the other entries
        if (told.Picked is null or New) asNew = Without(card.Changes);
        if (key == New) return gate.Revise(cardId, With(asNew, told with { Picked = New, AsNew = asNew, Entry = null })).Ok;
        if (!told.Maybe.Contains(key) || await ByKeyAsync(key, today, ct).ConfigureAwait(false) is not { } target) return false;
        var plan = PlanFor(notice, target with { WaitingId = null });
        return plan.Changes.Count > 0
               && gate.Revise(cardId, With(plan.Changes, told with { Picked = key, AsNew = asNew, Entry = ShiftOf(target, plan) }), NoticeMessages.CardTitle(notice, target.Title), NoticeMessages.CardLine(notice, target, plan)).Ok;
    }

    private static IReadOnlyList<Change> Without(IReadOnlyList<Change> changes) => changes.Select((c, i) =>
    {
        if (i > 0) return c;
        var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(c.Payload) ?? [];
        payload.Remove(About);
        return new Change(c.Target, JsonSerializer.Serialize(payload));
    }).ToList();

    private static IReadOnlyList<Change> With(IReadOnlyList<Change> changes, Told told) => changes.Select((c, i) =>
    {
        if (i > 0) return c;
        var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(c.Payload)?.ToDictionary(p => p.Key, p => (object?)p.Value) ?? [];
        payload[About] = told;
        return new Change(c.Target, JsonSerializer.Serialize(payload));
    }).ToList();

    /// <summary>The thing is only on a card so far: the card gets the new time (R4: no second card).</summary>
    private static Plan OnCard(ChangeNotice notice, Target target, Proposal? card)
    {
        var was = target.Date is { } had ? FrameMessages.When(had, target.Start.Length == 0 ? null : target.Start, target.End.Length == 0 ? null : target.End, target.Start.Length == 0) : string.Empty;
        if (card is null || notice.Kind is ChangeNoticeKind.Cancelled or ChangeNoticeKind.PutOff) return new Plan([], was, string.Empty, target.Date, target.Start, target.End, false, null);
        var (day, start, end, over) = Moved(notice, target.Date, target.Start, target.End);
        var changes = card.Changes.Select(c =>
        {
            var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(c.Payload)?.ToDictionary(p => p.Key, p => (object?)p.Value) ?? [];
            if (c.Target == BuiltinTools.TargetTasksAdd)
            {
                var hour = TaskDue.TryParse(Text(c.Payload, "due"), out _, out var at) && at is not null ? start : string.Empty;
                payload["due"] = day is { } d ? TaskDue.Format(Iso(d), hour.Length == 0 ? null : hour) : Text(c.Payload, "due");
            }
            else
            {
                payload["date"] = Iso(day ?? DateTime.MinValue);
                (payload["start"], payload["end"]) = (start, end);
                if (notice.Place is { } place) payload["place"] = place;
                if (notice.Link is { } link) payload["link"] = link;
            }

            return new Change(c.Target, JsonSerializer.Serialize(payload));
        }).ToList();
        var now = day is { } to ? FrameMessages.When(to, start.Length == 0 ? null : start, end.Length == 0 ? null : end, start.Length == 0) : string.Empty;
        return new Plan(changes, was, now, day, start, end, changes.Select(c => c.Payload).SequenceEqual(card.Changes.Select(c => c.Payload)), over);
    }

    /// <summary>The new day and hours; the length is kept when the notice gives no end of its own.</summary>
    private static (DateTime? Date, string Start, string End, string? Over) Moved(ChangeNotice notice, DateTime? date, string start, string end)
    {
        var day = notice.Date ?? date;
        if (notice.Start is not { } from) return (day, start, end, null);
        if (!notice.EndAssumed && notice.End is { } said && said != from) return (day, from, said, null);
        var length = start.Length > 0 && end.Length > 0 && Clock(end) > Clock(start) ? Clock(end) - Clock(start) : TimeSpan.FromHours(1);
        var until = Clock(from) + length;
        return until < TimeSpan.FromHours(24)
            ? (day, from, Hour(until), null)
            : (day, from, "23:59", Hour(until - TimeSpan.FromHours(24)));

        static string Hour(TimeSpan t) => TimeOnly.FromTimeSpan(t).ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private static TimeSpan Clock(string time) => TimeSpan.TryParse(time, CultureInfo.InvariantCulture, out var t) ? t : TimeSpan.Zero;

    private static string Iso(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTime? Day(string text) => DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static int? IdOf(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
    }

    internal static string? Text(string payload, string name)
    {
        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
