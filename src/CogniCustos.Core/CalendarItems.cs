using System.Globalization;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One thing the calendar shows on a day, whichever table it lives in (design 12, R1).</summary>
/// <param name="Kind"><see cref="Entry"/> (a schedule block) or <see cref="Deadline"/> (an open task's due day).</param>
/// <param name="Clock"><see cref="Timed"/>, <see cref="AllDay"/> or <see cref="Unclear"/>.</param>
/// <param name="Start">The block's start, or the deadline's clock time; null without one.</param>
/// <param name="End">The block's end when it reads and is later than the start.</param>
/// <param name="RawTime">For an unclear block, its stored "start–end"; otherwise empty.</param>
/// <param name="PairedTaskId">A timed block that is one thing with a task of the same name (R3): that task.</param>
/// <param name="Link">Design 26: a block's class link; deadlines have none.</param>
/// <param name="Place">Design 48, 4-10: a block's place, in its own field; deadlines have none.</param>
/// <param name="Category">Design 48, 4-4 R9: a block's <see cref="ScheduleCategory"/>; a deadline has the one of the all-day block it speaks for.</param>
public sealed record CalendarItem(
    string Kind, int Id, DateOnly Day, string Clock, TimeOnly? Start, TimeOnly? End, string Title, string RawTime, int? PairedTaskId,
    string? Link = null, string? Place = null, string? Category = null)
{
    public const string Entry = "entry", Deadline = "deadline";
    public const string Timed = "timed", AllDay = "allday", Unclear = "unclear";

    /// <summary>"entry:12", "deadline:7".</summary>
    public string Ref => $"{Kind}:{Id}";
}

/// <summary>
/// The one list the calendar, the 7-day strip and the reminders are drawn from (design 12, R1–R4, R14):
/// schedule blocks plus the due days of open tasks, a block and a task that are one thing shown once.
/// </summary>
public static class CalendarItems
{
    /// <summary>What the calendar shows from <paramref name="from"/> to <paramref name="to"/> (both inclusive), in the order of R4.</summary>
    /// <summary>Design 12, F17: open tasks whose deadline cannot be read, so they are not on the calendar.</summary>
    public static int Unreadable(IEnumerable<TaskItem> tasks) =>
        tasks.Count(t => !t.Done && !string.IsNullOrWhiteSpace(t.Due) && !TaskDue.TryParse(t.Due, out _, out _));

    public static IReadOnlyList<CalendarItem> Build(IEnumerable<TaskItem> tasks, IEnumerable<ScheduleBlock> blocks, DateOnly from, DateOnly to)
    {
        var allTasks = tasks.ToList();
        var taskIds = allTasks.Select(t => t.Id).ToHashSet();

        // tasks with a readable due day, done or not (pairing looks at both)
        var dated = new List<(TaskItem Task, DateOnly Day, TimeOnly? Time)>();
        foreach (var task in allTasks)
            if (TaskDue.TryParse(task.Due, out var day, out var time)) dated.Add((task, day, time));

        var items = new List<CalendarItem>();
        var hiddenDeadlines = new HashSet<int>();
        var spokenFor = new Dictionary<int, string>();   // design 48, 4-4: an all-day test the page also gave as a task is still a test

        foreach (var block in blocks)
        {
            if (!DateOnly.TryParseExact(block.Date?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            if (day < from || day > to) continue;

            var start = ReadClock(block.Start);
            var end = ReadClock(block.End);
            string clock;
            if (string.IsNullOrWhiteSpace(block.Start) && string.IsNullOrWhiteSpace(block.End)) clock = CalendarItem.AllDay;
            else if (start is not null) clock = CalendarItem.Timed;
            else clock = CalendarItem.Unclear;
            TimeOnly? usableEnd = clock == CalendarItem.Timed && end is { } e && e > start!.Value ? e : null;

            // (a) an all-day block linked to a task that is still there
            if (clock == CalendarItem.AllDay && block.TaskId is { } linked && taskIds.Contains(linked))
            {
                if (block.Category is { } of) spokenFor[linked] = of;
                continue;
            }

            int? paired = null;
            if (!StudyPlanner.IsStudyTitle(block.Title ?? ""))
            {
                var name = Key(block.Title);
                if (name.Length > 0)
                {
                    var sameDay = dated.Where(d => d.Day == day && Key(d.Task.Title) == name).OrderBy(d => d.Task.Id).ToList();
                    if (clock == CalendarItem.AllDay && sameDay.Count > 0)   // (b), all day: the deadline speaks
                    {
                        if (block.Category is { } of)
                            foreach (var d in sameDay) spokenFor[d.Task.Id] = of;
                        continue;
                    }

                    if (clock == CalendarItem.Timed && sameDay.FirstOrDefault(d => !d.Task.Done) is { Task: { } open })
                    {
                        paired = open.Id;
                        hiddenDeadlines.Add(open.Id); // (b), timed: the block speaks
                    }
                }
            }

            items.Add(new CalendarItem(CalendarItem.Entry, block.Id, day, clock,
                clock == CalendarItem.Timed ? start : null, usableEnd, block.Title ?? "",
                clock == CalendarItem.Unclear ? $"{block.Start}–{block.End}" : "", paired, block.Link, block.Place, block.Category));
        }

        foreach (var (task, day, time) in dated)
        {
            if (task.Done || day < from || day > to || hiddenDeadlines.Contains(task.Id)) continue;
            items.Add(new CalendarItem(CalendarItem.Deadline, task.Id, day, time is null ? CalendarItem.AllDay : CalendarItem.Timed,
                time, null, task.Title, "", null, Category: spokenFor.GetValueOrDefault(task.Id)));
        }

        return items.OrderBy(i => i.Day).ThenBy(Rank).ThenBy(i => i.Start ?? TimeOnly.MinValue)
            .ThenBy(i => i.Title, StringComparer.Ordinal).ThenBy(i => i.Id).ToList();
    }

    /// <summary>R4: deadlines (date only first, then by time), all-day blocks, timed blocks, unclear blocks.</summary>
    private static int Rank(CalendarItem item) => (item.Kind, item.Clock) switch
    {
        (CalendarItem.Deadline, CalendarItem.AllDay) => 0,
        (CalendarItem.Deadline, _) => 1,
        (_, CalendarItem.AllDay) => 2,
        (_, CalendarItem.Timed) => 3,
        _ => 4,
    };

    /// <summary>The name two records are compared by: place suffix removed, then <see cref="PortalDiff.Normalize"/>.</summary>
    internal static string Key(string? title) => PortalDiff.Normalize(PlannerTools.SplitPlace(title ?? "").Title);

    /// <summary>"9:00" or "09:00", below 24:00; anything else is no clock time.</summary>
    public static TimeOnly? ReadClock(string? text) =>
        TimeOnly.TryParseExact(text?.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
}
