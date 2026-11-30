using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>A study block the plan suggests. Nothing is written until the student confirms it.</summary>
public sealed record PlannedBlock(DateOnly Date, TimeSpan Start, TimeSpan End, int TaskId, string Title, DateOnly Due);

/// <summary>Work the plan could not place, and why.</summary>
public sealed record UnplacedWork(int TaskId, string Title, DateOnly Due, int MinutesLeft);

/// <summary>An open task's deadline inside the planned days.</summary>
public sealed record PlanDeadline(int TaskId, string Title, DateOnly Due);

/// <summary>A stretch of one weekday the student does not want used.</summary>
public sealed record ExcludedTime(DayOfWeek Day, TimeSpan From, TimeSpan To);

/// <summary>
/// The student's guidance as the planner reads it. What it could not read is kept, so the draft can say
/// so instead of silently ignoring it.
/// </summary>
public sealed record PlanPreferences(TimeSpan Earliest, TimeSpan Latest, int MaxMinutesPerDay,
    IReadOnlyList<ExcludedTime> Excluded, IReadOnlyList<string> Unread);

/// <summary>A drafted week: what to study when, what is already booked, the deadlines, and what did not fit.</summary>
public sealed record StudyPlanDraft(DateOnly From, int Days, IReadOnlyList<PlannedBlock> Blocks, IReadOnlyList<ScheduleBlock> Busy,
    IReadOnlyList<PlanDeadline> Deadlines, IReadOnlyList<UnplacedWork> Unplaced, PlanPreferences Preferences);

/// <summary>
/// Drafts a study plan from the open tasks with deadlines (proposal UC09). The times are worked out in
/// code, not by the model: the 1.5B–3B local models book over existing entries and outside the times the
/// student asked for. Free time is found around the calendar, before each deadline, spread over the days,
/// inside the student's preferences. Pure: it reads what it is given and writes nothing.
/// </summary>
public static class StudyPlanner
{
    public static readonly TimeSpan DefaultEarliest = new(9, 0, 0);
    public static readonly TimeSpan DefaultLatest = new(22, 0, 0);
    public const int DefaultMaxMinutesPerDay = 180;

    /// <summary>Deadlines this far ahead are planned for, though blocks go into the planned days only.</summary>
    public const int LookAheadDays = 14;

    private static readonly TimeSpan Step = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

    public static StudyPlanDraft Draft(DateTime now, IReadOnlyList<TaskItem> tasks, IReadOnlyList<ScheduleBlock> calendar,
        string? guidance, int days = 7)
    {
        var today = DateOnly.FromDateTime(now);
        var last = today.AddDays(days - 1);
        var preferences = ReadPreferences(guidance);

        var work = tasks
            .Where(t => !t.Done && !string.Equals(t.Level, "long", StringComparison.OrdinalIgnoreCase))
            .Select(t => (Task: t, Due: DueDate(t.Due)))
            .Where(x => x.Due is { } due && due.Day <= today.AddDays(LookAheadDays))
            .Select(x => (x.Task, Due: x.Due!.Value, Effort: Effort(x.Task)))
            // the work with the fewest days left goes first: an exam tomorrow before overdue homework
            .OrderBy(x => LastDay(x.Due, today, last))
            .ThenBy(x => x.Due.Day)
            .ThenByDescending(x => x.Effort.Blocks * x.Effort.Minutes)
            .ThenBy(x => x.Task.Id)
            .ToList();

        var busy = calendar
            .Where(b => DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", out var day) && day >= today && day <= last)
            .ToList();

        var taken = new Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>>();
        foreach (var block in busy)
        {
            if (Clock(block.Start) is not { } from || Clock(block.End) is not { } to || to <= from) continue;
            Day(taken, DateOnly.ParseExact(block.Date, "yyyy-MM-dd")).Add((from, to, false));
        }

        var planned = new List<PlannedBlock>();
        var unplaced = new List<UnplacedWork>();
        foreach (var (task, due, effort) in work)
        {
            var lastDay = LastDay(due, today, last);

            var placed = 0;
            for (; placed < effort.Blocks; placed++)
            {
                var choice = BestSlot(now, today, lastDay, due, TimeSpan.FromMinutes(effort.Minutes), task.Id, taken, planned, preferences);
                if (choice is not { } slot) break;
                Day(taken, slot.Day).Add((slot.From, slot.From + TimeSpan.FromMinutes(effort.Minutes), true));
                planned.Add(new PlannedBlock(slot.Day, slot.From, slot.From + TimeSpan.FromMinutes(effort.Minutes), task.Id,
                    BlockTitle(task), due.Day));
            }

            if (placed < effort.Blocks)
                unplaced.Add(new UnplacedWork(task.Id, task.Title, due.Day, (effort.Blocks - placed) * effort.Minutes));
        }

        var deadlines = work.Where(x => x.Due.Day >= today && x.Due.Day <= last)
            .Select(x => new PlanDeadline(x.Task.Id, x.Task.Title, x.Due.Day))
            .ToList();

        return new StudyPlanDraft(today, days, planned.OrderBy(b => b.Date).ThenBy(b => b.Start).ToList(), busy,
            deadlines, unplaced, preferences);
    }

    /// <summary>
    /// One proposal with every chosen block (all go in together, or none): the student confirms, edits or
    /// rejects it like any other (proposal UC10). Null when nothing was chosen.
    /// </summary>
    public static Proposal? Stage(IApprovalGate gate, StudyPlanDraft draft, IReadOnlyCollection<int>? chosen = null)
    {
        var blocks = draft.Blocks.Where((_, i) => chosen is null || chosen.Contains(i)).ToList();
        if (blocks.Count == 0) return null;

        var changes = blocks.Select(b => new Change(PlannerTools.TargetScheduleAdd, JsonSerializer.Serialize(new
        {
            date = b.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            start = b.Start.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            end = b.End.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            title = b.Title,
            place = (string?)null,
            taskId = b.TaskId,
        }))).ToList();

        var title = PromptLanguage.L($"学习计划：{blocks.Count} 个时间段", $"Study plan: {blocks.Count} block(s)");
        var summary = PromptLanguage.L(
            $"{blocks[0].Date:MM/dd} 到 {blocks[^1].Date:MM/dd}，按截止日期排在空闲时间",
            $"{blocks[0].Date:MM/dd} to {blocks[^1].Date:MM/dd}, in free time before the deadlines");
        return gate.ProposeSet(title, summary, changes);
    }

    /// <summary>
    /// The last day to work on it: before a date-only deadline (on the day if that is all there is),
    /// any planned day for overdue work.
    /// </summary>
    private static DateOnly LastDay((DateOnly Day, bool Timed, TimeSpan Time) due, DateOnly today, DateOnly last)
    {
        var day = due.Timed ? due.Day : due.Day.AddDays(-1);
        if (day < today) day = due.Day < today ? last : due.Day;
        return day > last ? last : day;
    }

    // ---------- effort and wording ----------

    private static readonly Regex ExamLike = new(@"考试|测验|小测|期中|期末|复习|\b(?:exam|test|quiz|midterm|final|revision|peperiksaan|ujian)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WorkLike = new(@"作业|报告|论文|项目|实验|大作业|\b(?:assignment|report|essay|project|lab|tugasan|laporan|projek)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>How much time a task gets: blocks of minutes.</summary>
    private static (int Blocks, int Minutes) Effort(TaskItem task)
    {
        if (ExamLike.IsMatch(task.Title)) return (3, 90);
        if (WorkLike.IsMatch(task.Title)) return (2, 90);
        return string.Equals(task.Level, "mid", StringComparison.OrdinalIgnoreCase) ? (2, 90) : (1, 60);
    }

    private static string BlockTitle(TaskItem task) => ExamLike.IsMatch(task.Title)
        ? PromptLanguage.L($"复习：{task.Title}", $"Revise: {task.Title}")
        : PromptLanguage.L($"做：{task.Title}", $"Work on: {task.Title}");

    // ---------- finding time ----------

    /// <summary>
    /// The day with the least study already planned (not twice the same task on a day while another day
    /// is free), and in it the first start inside the preferences that overlaps nothing.
    /// </summary>
    private static (DateOnly Day, TimeSpan From)? BestSlot(DateTime now, DateOnly today, DateOnly lastDay, (DateOnly Day, bool Timed, TimeSpan Time) due,
        TimeSpan length, int taskId, Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>> taken,
        List<PlannedBlock> planned, PlanPreferences preferences)
    {
        (DateOnly Day, TimeSpan From)? best = null;
        var bestScore = int.MaxValue;
        for (var day = today; day <= lastDay; day = day.AddDays(1))
        {
            var study = planned.Where(b => b.Date == day).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            if (study + length.TotalMinutes > preferences.MaxMinutesPerDay) continue;

            var from = preferences.Earliest;
            if (day == today)
            {
                var soonest = RoundUp(now.TimeOfDay + Gap);
                if (soonest > from) from = soonest;
            }

            var until = preferences.Latest;
            if (due.Timed && day == due.Day && due.Time < until) until = due.Time;

            for (var start = from; start + length <= until; start += Step)
            {
                if (!Free(day, start, start + length, taken, preferences)) continue;
                var score = study + (planned.Any(b => b.Date == day && b.TaskId == taskId) ? 10_000 : 0);
                if (score < bestScore) (best, bestScore) = ((day, start), score);
                break;
            }
        }

        return best;
    }

    private static bool Free(DateOnly day, TimeSpan from, TimeSpan to,
        Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>> taken, PlanPreferences preferences)
    {
        if (preferences.Excluded.Any(x => x.Day == day.DayOfWeek && from < x.To && to > x.From)) return false;
        return !taken.TryGetValue(day, out var list)
               // a break between two study blocks; other entries only must not overlap
               || list.All(b => b.Study ? to + Gap <= b.From || from >= b.To + Gap : to <= b.From || from >= b.To);
    }

    private static List<(TimeSpan From, TimeSpan To, bool Study)> Day(
        Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>> taken, DateOnly day)
    {
        if (!taken.TryGetValue(day, out var list)) taken[day] = list = [];
        return list;
    }

    private static TimeSpan RoundUp(TimeSpan time) =>
        TimeSpan.FromMinutes(Math.Ceiling(time.TotalMinutes / Step.TotalMinutes) * Step.TotalMinutes);

    private static TimeSpan? Clock(string value) =>
        TimeSpan.TryParseExact(value?.Trim() ?? "", [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out var t) ? t : null;

    private static (DateOnly Day, bool Timed, TimeSpan Time)? DueDate(string? due)
    {
        if (string.IsNullOrWhiteSpace(due)) return null;
        if (!DateTime.TryParse(due, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        var timed = due.Trim().Length > 10 && at.TimeOfDay != TimeSpan.Zero;
        return (DateOnly.FromDateTime(at), timed, at.TimeOfDay);
    }

    // ---------- the student's preferences ----------

    private static readonly Regex Negation = new(@"不排|别排|不要|不学|不复习|不安排|不想|\bno\b|\bnot\b|\bdon'?t\b|\bnever\b|tiada|jangan",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly (Regex Pattern, DayOfWeek[] Days)[] DayWords =
    [
        (Words(@"(?:周|星期|礼拜)一", "mondays?|isnin"), [DayOfWeek.Monday]),
        (Words(@"(?:周|星期|礼拜)二", "tuesdays?|selasa"), [DayOfWeek.Tuesday]),
        (Words(@"(?:周|星期|礼拜)三", "wednesdays?|rabu"), [DayOfWeek.Wednesday]),
        (Words(@"(?:周|星期|礼拜)四", "thursdays?|khamis"), [DayOfWeek.Thursday]),
        (Words(@"(?:周|星期|礼拜)五", "fridays?|jumaat"), [DayOfWeek.Friday]),
        (Words(@"(?:周|星期|礼拜)六", "saturdays?|sabtu"), [DayOfWeek.Saturday]),
        (Words(@"(?:周|星期|礼拜)[日天]", "sundays?|ahad"), [DayOfWeek.Sunday]),
        (Words(@"周末", "weekends?|hujung minggu"), [DayOfWeek.Saturday, DayOfWeek.Sunday]),
    ];

    private static readonly (Regex Pattern, TimeSpan From, TimeSpan To)[] PartsOfDay =
    [
        (Words(@"上午|早上|早晨", "mornings?|pagi"), new(6, 0, 0), new(12, 0, 0)),
        (Words(@"下午", "afternoons?|petang"), new(12, 0, 0), new(18, 0, 0)),
        (Words(@"晚上", "evenings?|nights?|malam"), new(18, 0, 0), new(24, 0, 0)),
    ];

    private static readonly Regex DailyCap = new(@"(?:每天|一天)?最多\s*(?<n>\d{1,2}|[一二两三四五六])\s*(?:个)?小时|\bat most (?<n>\d{1,2}) hours?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AboutTime = new(
        @"排|复习|学习|\d\s*点|[两三四五六七八九十]点|周|星期|每天|小时|上午|下午|晚上|\b(?:schedule|study|revision|morning|afternoon|evening|night|hour|weekend)s?\b|\d\s*[ap]\.?m",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Only = new(@"只|仅|\bonly\b|hanya|sahaja", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Sentence and clause ends; a dot inside "8 p.m" does not end one.</summary>
    private static readonly Regex ClauseEnds = new(@"[。；;，,\n！!？?]|\.(?=\s|$)", RegexOptions.CultureInvariant);

    private static Regex Words(string chinese, string latin) =>
        new($@"{chinese}|\b(?:{latin})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"周五下午不排", "复习只排在晚上 8 点以后", "no revision on weekends", "最多 2 小时", clause by clause.</summary>
    public static PlanPreferences ReadPreferences(string? guidance)
    {
        var earliest = DefaultEarliest;
        var latest = DefaultLatest;
        var cap = DefaultMaxMinutesPerDay;
        var excluded = new List<ExcludedTime>();
        var unread = new List<string>();

        foreach (var raw in ClauseEnds.Split(guidance ?? string.Empty).Select(c => c.Trim()).Where(c => c.Length > 0))
        {
            var negated = Negation.IsMatch(raw);
            var only = !negated && Only.IsMatch(raw);
            var days = DayWords.Where(d => d.Pattern.IsMatch(raw)).SelectMany(d => d.Days).Distinct().ToList();
            var understood = false;

            if (DailyCap.Match(raw) is { Success: true } limit && Number(limit.Groups["n"].Value) is { } hours)
            {
                cap = hours * 60;
                understood = true;
            }

            foreach (var (text, start, _) in SpokenTimes.FindAll(raw))
            {
                if (!TimeSpan.TryParseExact(start, @"hh\:mm", CultureInfo.InvariantCulture, out var time)) continue;
                var at = Regex.Escape(text);
                var after = Regex.IsMatch(raw, at + @"\s*(?:以后|之后|后)") || Regex.IsMatch(raw, @"\bafter\s+" + at, RegexOptions.IgnoreCase);
                var before = Regex.IsMatch(raw, at + @"\s*(?:以前|之前|前)") || Regex.IsMatch(raw, @"\b(?:before|by)\s+" + at, RegexOptions.IgnoreCase);
                if (!after && !before) continue;
                // "只排在 8 点以后" starts there; "8 点以后不排" ends there
                var startsThere = after != negated;
                if (days.Count == 0)
                {
                    if (startsThere) earliest = time;
                    else latest = time;
                }
                else
                {
                    // said of some days only: the rest of the week keeps its hours
                    excluded.AddRange(days.Select(d => startsThere ? new ExcludedTime(d, TimeSpan.Zero, time) : new ExcludedTime(d, time, Midnight)));
                }

                understood = true;
            }

            var parts = PartsOfDay.Where(p => p.Pattern.IsMatch(raw)).ToList();
            if (!understood && (negated || only) && (days.Count > 0 || parts.Count > 0))
            {
                var windows = parts.Count > 0 ? parts.Select(p => (p.From, p.To)).ToList() : [(TimeSpan.Zero, Midnight)];
                var week = Enum.GetValues<DayOfWeek>().ToList();
                if (negated)
                {
                    foreach (var day in days.Count > 0 ? days : week)
                        excluded.AddRange(windows.Select(w => new ExcludedTime(day, w.From, w.To)));
                }
                else
                {
                    // "只排周末", "晚上才复习": everything else is out
                    foreach (var day in week)
                    {
                        if (days.Count > 0 && !days.Contains(day)) excluded.Add(new ExcludedTime(day, TimeSpan.Zero, Midnight));
                        else excluded.AddRange(Outside(windows).Select(w => new ExcludedTime(day, w.From, w.To)));
                    }
                }

                understood = true;
            }

            if (!understood && AboutTime.IsMatch(raw)) unread.Add(raw);
        }

        return new PlanPreferences(earliest, latest, cap, excluded, unread);
    }

    private static readonly TimeSpan Midnight = TimeSpan.FromHours(24);

    /// <summary>The parts of a day outside the given windows.</summary>
    private static IEnumerable<(TimeSpan From, TimeSpan To)> Outside(IEnumerable<(TimeSpan From, TimeSpan To)> windows)
    {
        var at = TimeSpan.Zero;
        foreach (var (from, to) in windows.OrderBy(w => w.From))
        {
            if (from > at) yield return (at, from);
            if (to > at) at = to;
        }

        if (at < Midnight) yield return (at, Midnight);
    }

    private static int? Number(string value) => int.TryParse(value, out var n) ? n : value switch
    {
        "一" => 1, "二" or "两" => 2, "三" => 3, "四" => 4, "五" => 5, "六" => 6, _ => null,
    };
}
