using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One change still waiting in To confirm that has a day: shown on the calendar with a "to confirm" label.</summary>
public sealed record WaitingItem(string ProposalId, string Kind, DateOnly Day, TimeOnly? Start, TimeOnly? End, string Title);

/// <summary>
/// Design 12, R11 (P2, F13) and O7: what is waiting in To confirm may show on the calendar, always labelled, and a
/// "not confirmed yet" reminder from the day before. Only single-change proposals that add one entry or one task; a
/// study-plan draft (many blocks) keeps its own banner. Nothing here writes anything.
/// </summary>
public static class CalendarWaiting
{
    public const string Kind = "waiting";

    public static IReadOnlyList<WaitingItem> Items(IEnumerable<Proposal> pending, DateOnly from, DateOnly to)
    {
        var list = new List<WaitingItem>();
        foreach (var p in pending)
        {
            if (p.Status != ProposalStatus.Pending || p.Changes.Count == 0 || p.Changes.Count > 2) continue;
            // a mail or a page card may carry the task and its entry together: the entry is the one shown
            var change = p.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd)
                         ?? p.Changes.FirstOrDefault(c => c.Target == BuiltinTools.TargetTasksAdd);
            if (change is null || p.Changes.Any(c => c.Target is not (PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd))) continue;
            if (Read(p.Id, change) is { } item && item.Day >= from && item.Day <= to) list.Add(item);
        }

        return list.OrderBy(i => i.Day).ThenBy(i => i.Start ?? TimeOnly.MaxValue).ToList();
    }

    /// <summary>
    /// User, 12-24: an entry or a deadline that waits to be moved, on the day it would move to, with the ref of what is moved ("block:12", "deadline:7"). The design marked new entries only,
    /// and a Saturday looked free on which a meeting was about to land.
    /// </summary>
    public static IReadOnlyList<(WaitingItem Item, string Ref)> Moves(IEnumerable<Proposal> pending, DateOnly from, DateOnly to)
    {
        var list = new List<(WaitingItem Item, string Ref)>();
        foreach (var p in pending.Where(p => p.Status == ProposalStatus.Pending))
        {
            if (p.Changes is not [{ Target: PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate } change]) continue;
            var block = change.Target == PlannerTools.TargetScheduleUpdate;
            var add = change with { Target = block ? PlannerTools.TargetScheduleAdd : BuiltinTools.TargetTasksAdd }; // the same fields as a new one
            if (Id(change.Payload) is { } id && Read(p.Id, add) is { Title.Length: > 0 } item && item.Day >= from && item.Day <= to)
                list.Add((item, (block ? CalendarItem.Entry : CalendarItem.Deadline) + ":" + id));
        }

        return list;

        static string? Id(string payload)
        {
            try
            {
                using var doc = JsonDocument.Parse(payload);
                return !doc.RootElement.TryGetProperty("id", out var v) ? null : v.ValueKind == JsonValueKind.Number ? v.GetRawText() : v.GetString();
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private static WaitingItem? Read(string proposalId, Change change)
    {
        try
        {
            using var doc = JsonDocument.Parse(change.Payload);
            var root = doc.RootElement;
            string? S(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var title = S("title") ?? string.Empty;
            if (change.Target == PlannerTools.TargetScheduleAdd)
            {
                if (!DateOnly.TryParseExact(S("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
                return new WaitingItem(proposalId, "block", day, Clock(S("start")), Clock(S("end")), title);
            }

            if (!TaskDue.TryParse(S("due"), out var dueDay, out var time)) return null;
            return new WaitingItem(proposalId, "task", dueDay, time, null, title);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static TimeOnly? Clock(string? text) =>
        TimeOnly.TryParseExact(text ?? string.Empty, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    /// <summary>W22: how long an item waits under To confirm before it reminds.</summary>
    public static readonly TimeSpan JustPut = TimeSpan.FromMinutes(10);

    /// <summary>W22: an item that starts sooner than this reminds at once.</summary>
    public static readonly TimeSpan StartsSoon = TimeSpan.FromMinutes(30);

    /// <summary>
    /// O7: from the day before at 00:00 until its time (no clock time: until the next day at 00:00); the key is
    /// "waiting:{proposalId}:{yyyy-MM-dd}", so a dismissed one stays dismissed. What was put there a moment ago does not remind
    /// yet (W22, real window 12-24: its card was still on screen), unless it starts within <see cref="StartsSoon"/>.
    /// </summary>
    public static IReadOnlyList<AttentionItem> Attention(IEnumerable<Proposal> pending, DateTime now, IReadOnlySet<string>? dismissed = null)
    {
        var today = DateOnly.FromDateTime(now);
        var list = new List<AttentionItem>();
        var all = pending.ToList();
        var since = all.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => now - g.First().CreatedAt.LocalDateTime);
        foreach (var item in Items(all, today, today.AddDays(1)))
        {
            var at = item.Day.ToDateTime(item.Start ?? TimeOnly.MinValue);
            var until = item.Start is null ? item.Day.AddDays(1).ToDateTime(TimeOnly.MinValue) : at;
            var opens = item.Day.AddDays(-1).ToDateTime(TimeOnly.MinValue);
            if (now < opens || now >= until) continue;
            var key = $"{Kind}:{item.ProposalId}:{item.Day:yyyy-MM-dd}";
            var justPut = since[item.ProposalId] is var age && age >= TimeSpan.Zero && age < JustPut && (item.Start is null || at - now >= StartsSoon);
            var reminding = !justPut && dismissed?.Contains(key) != true;
            list.Add(new AttentionItem(key, Kind, Kind, $"{Kind}:{item.ProposalId}", item.Title, at,
                item.End is { } end ? item.Day.ToDateTime(end) : null, item.Start is not null, reminding, 30, 0));
        }

        return list;
    }
}
