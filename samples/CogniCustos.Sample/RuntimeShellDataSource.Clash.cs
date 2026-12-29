using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 31 part A through the data source the window uses: what a time overlaps for the forms (R11), and what each waiting
/// calendar entry overlaps for its card (R8). Both are worked out from the database each time they are asked (R9) and never kept.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyList<ClashInfo> Clashes(DateTime day, TimeSpan start, TimeSpan end, string? exceptRef = null)
    {
        try
        {
            var date = DateOnly.FromDateTime(day);
            var text = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var blocks = _rt.Schedule.ListRangeAsync(text, text).GetAwaiter().GetResult();
            var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
            var plan = _rt.PendingStudyPlan()?.Id; // R1: the study plan's draft is not asked about
            var waiting = CalendarWaiting.Items(_rt.Gate.Pending().Where(p => p.Id != plan), date, date);
            var items = CogniCustos.Core.CalendarItems.Build(tasks, blocks, date, date);
            return [.. ScheduleClash.Find(date, TimeOnly.FromTimeSpan(start), TimeOnly.FromTimeSpan(end), items, waiting, exceptRef).Select(InfoOf)];
        }
        catch (Exception)
        {
            return []; // R11: a data source that fails reads as no overlap
        }
    }

    /// <summary>
    /// R8–R9: what each waiting calendar entry overlaps, by proposal: the tasks read once and the calendar once, from the first to
    /// the last day waiting. <paramref name="pending"/> is To confirm without the study plan's draft (R1).
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<ClashInfo>> ClashesOf(IReadOnlyList<Proposal> pending)
    {
        try
        {
            var waiting = CalendarWaiting.Items(pending, DateOnly.MinValue, DateOnly.MaxValue);
            if (ScheduleClash.Days(waiting) is not { } days) return new Dictionary<string, IReadOnlyList<ClashInfo>>();
            var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
            var blocks = _rt.Schedule.ListRangeAsync(days.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                days.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).GetAwaiter().GetResult();
            return ScheduleClash.ForWaiting(waiting, waiting, tasks, blocks)
                .ToDictionary(p => p.Key, p => (IReadOnlyList<ClashInfo>)[.. p.Value.Select(InfoOf)], StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return new Dictionary<string, IReadOnlyList<ClashInfo>>(); // the cards show as before, without the overlap lines
        }
    }

    /// <summary>
    /// R13: what each timed entry and each waiting entry of the days read overlaps on its own day, by ref, for the day list's marks.
    /// The study plan's draft neither gets a mark nor counts (R1). A failure here leaves the calendar without marks, never without
    /// its items.
    /// </summary>
    private IReadOnlyDictionary<string, IReadOnlyList<ClashInfo>> DayClashes(IReadOnlyList<CalendarItem> items, IReadOnlyList<WaitingItem> waiting)
    {
        try
        {
            var plan = _rt.PendingStudyPlan()?.Id;
            return ScheduleClash.ForDays(items, [.. waiting.Where(w => w.ProposalId != plan)])
                .ToDictionary(p => p.Key, p => (IReadOnlyList<ClashInfo>)[.. p.Value.Select(InfoOf)], StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return new Dictionary<string, IReadOnlyList<ClashInfo>>();
        }
    }

    /// <summary>R8: the first row of each proposal (the one the inbox draws as the card) gets what its entry overlaps.</summary>
    private void FillClashes(IReadOnlyList<CardItem> rows, IReadOnlyList<Proposal> pending)
    {
        var clashes = ClashesOf(pending);
        var loads = LoadsOf(pending);
        if (clashes.Count == 0 && loads.Count == 0) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row.Ref is not { } id || !seen.Add(id)) continue;
            if (clashes.TryGetValue(id, out var hits)) row.Clashes = hits;
            if (loads.TryGetValue(id, out var load)) row.Day = load;
        }
    }

    /// <summary>Design 58: for each waiting entry with a start, from today on: how full its day is with everything waiting for it.</summary>
    private IReadOnlyDictionary<string, DayLoad> LoadsOf(IReadOnlyList<Proposal> pending)
    {
        var loads = new Dictionary<string, DayLoad>(StringComparer.Ordinal);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var timed = CalendarWaiting.Items(pending, today, DateOnly.MaxValue).Where(w => w.Kind == "block" && w.Start is not null).ToList();
            if (timed.Count == 0) return loads;
            var days = CalendarItems(timed.Min(w => w.Day).ToDateTime(TimeOnly.MinValue), timed.Max(w => w.Day).ToDateTime(TimeOnly.MinValue))
                .ToLookup(i => i.Day.Date);
            foreach (var w in timed) loads[w.ProposalId] = DayLoad.Of(days[w.Day.ToDateTime(TimeOnly.MinValue)]);
        }
        catch (Exception)
        {
            loads.Clear(); // the cards show as before, without this line
        }

        return loads;
    }

    /// <summary>
    /// R8b (section 11, ruling 3): a portal card whose one calendar write is <c>schedule.update</c> says what the entry's new date
    /// and times overlap, the entry itself left out (<c>entry:{id}</c>); what waits in To confirm counts as for any card.
    /// <paramref name="pending"/> is To confirm without the study plan's draft (R1). A start that is empty or not written HH:mm
    /// gives no line (ruling 8: "9:00" neither), nor does a payload that cannot be read. Design 50 B5 asks the same of a change
    /// typed in the chat.
    /// </summary>
    private IReadOnlyList<ClashInfo> MovedClashes(Proposal proposal, IReadOnlyList<Proposal> pending)
    {
        try
        {
            var writes = proposal.Changes.Where(c => c.Target is PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate
                or PortalProposals.TargetAdd or PortalProposals.TargetRetime).ToList();
            if (writes is not [{ Target: PlannerTools.TargetScheduleUpdate } change]) return [];
            using var doc = JsonDocument.Parse(change.Payload);
            var root = doc.RootElement;
            string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
            static TimeOnly? Clock(string text) =>
                TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
            if (!root.TryGetProperty("id", out var number) || number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out var id)
                || !DateOnly.TryParseExact(Text("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                || Clock(Text("start")) is not { } start)
                return [];
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var blocks = _rt.Schedule.ListRangeAsync(day, day).GetAwaiter().GetResult();
            var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
            var items = CogniCustos.Core.CalendarItems.Build(tasks, blocks, date, date);
            var waiting = CalendarWaiting.Items(pending, date, date);
            return [.. ScheduleClash.Find(date, start, Clock(Text("end")), items, waiting, $"{CalendarItem.Entry}:{id}").Select(InfoOf)];
        }
        catch (Exception)
        {
            return []; // the card shows as before, without the line
        }
    }

    // Fable 12-19 (pending list line 1294): what it overlaps is named as the window shows that title
    private static ClashInfo InfoOf(ClashHit hit) => new(StoredTitles.Show(hit.Title), ScheduleClash.Time(hit), hit.Waiting);
}
