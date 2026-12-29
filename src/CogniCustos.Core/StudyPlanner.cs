using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>A study block the plan suggests. Nothing is written until the student confirms it.</summary>
public sealed record PlannedBlock(DateOnly Date, TimeSpan Start, TimeSpan End, int TaskId, string Title, DateOnly Due);

/// <summary>Work the plan could not place, and why.</summary>
public sealed record UnplacedWork(int TaskId, string Title, DateOnly Due, int MinutesLeft)
{
    /// <summary>Design 02, R23 (F2-4): "no-time", "guidance" (held back by <see cref="Line"/>), "guidances" (several together); null when not worked out.</summary>
    public string? Reason { get; init; }

    public string? Line { get; init; }
}

/// <summary>An open task's deadline inside the planned days (not passed yet: the page flags only those).</summary>
public sealed record PlanDeadline(int TaskId, string Title, DateOnly Due);

/// <summary>A stretch of one weekday the student does not want used, and the guidance line that says so.</summary>
public sealed record ExcludedTime(DayOfWeek Day, TimeSpan From, TimeSpan To, string Reason = "");

/// <summary>
/// The student's guidance as the planner reads it. What it could not read is kept, so the draft can say
/// so instead of silently ignoring it.
/// </summary>
public sealed record PlanPreferences(TimeSpan Earliest, TimeSpan Latest, int MaxMinutesPerDay,
    IReadOnlyList<ExcludedTime> Excluded, IReadOnlyList<string> Unread, IReadOnlyList<string>? Applied = null)
{
    /// <summary>The guidance lines the planner understood and follows (the plan page shows them).</summary>
    public IReadOnlyList<string> AppliedLines => Applied ?? [];

    /// <summary>Design 02, R26: a daily limit said of some days only ("周末最多 5 小时"); it wins over the plain daily limit.</summary>
    public IReadOnlyDictionary<DayOfWeek, int>? DayCaps { get; init; }

    /// <summary>R26: the longest one session may be ("每次最多 1 小时").</summary>
    public int? MaxMinutesPerSession { get; init; }

    /// <summary>R26: the most for the seven days together ("每周最多 10 小时").</summary>
    public int? MaxMinutesPerWeek { get; init; }

    /// <summary>Design 02, R30: sentences about one day only ("明天下午不排"); not read as weekly rules.</summary>
    public IReadOnlyList<string> OneDay { get; init; } = [];

    /// <summary>Design 02, R32: the guidance sentence that set the earliest / latest hour; null while it is the default.</summary>
    public string? EarliestLine { get; init; }

    public string? LatestLine { get; init; }

    /// <summary>The daily limit on this day of the week.</summary>
    public int CapOn(DayOfWeek day) => DayCaps is not null && DayCaps.TryGetValue(day, out var cap) ? cap : MaxMinutesPerDay;
}

/// <summary>How much time a task is given by default, read from its name only (R12).</summary>
public enum PlanKind { Exam, Work, Other }

/// <summary>What a request for a plan ended in (R5, R6, R10): each has its one sentence (<see cref="PlanSentences"/>).</summary>
public enum PlanOutcome { Drafted, Reopened, ToppedUp, Kept, Covered, NothingFits, NoTasks, Status }

/// <summary>
/// One task the plan makes time for: its deadline, kind and default effort, how late it is (null: not past
/// its deadline), the study time the calendar already holds for it (P1: plan blocks × block length) and
/// which of those entries are still to come.
/// </summary>
public sealed record PlanWork(TaskItem Task, DateOnly Day, TimeOnly? Time, PlanKind Kind, int Blocks, int BlockMinutes,
    int? DaysLate, int HaveMinutes, IReadOnlyList<ScheduleBlock> Coming)
{
    public int NeedMinutes => Blocks * BlockMinutes;
}

/// <summary>A drafted week: what to study when, what is already booked, the deadlines, and what did not fit.</summary>
public sealed record StudyPlanDraft(DateOnly From, int Days, IReadOnlyList<PlannedBlock> Blocks, IReadOnlyList<ScheduleBlock> Busy,
    IReadOnlyList<PlanDeadline> Deadlines, IReadOnlyList<UnplacedWork> Unplaced, PlanPreferences Preferences)
{
    /// <summary>The tasks chosen for this plan (R13, R14), on time first, late work after.</summary>
    public IReadOnlyList<PlanWork> Work { get; init; } = [];

    /// <summary>Exams past their deadline by at most <see cref="Deadlines.LateDays"/> days: not planned, named on the page.</summary>
    public IReadOnlyList<TaskItem> PastExams { get; init; } = [];

    /// <summary>Unfinished tasks more than <see cref="Deadlines.LateDays"/> days past their deadline: not planned, counted.</summary>
    public int TooLate { get; init; }

    /// <summary>
    /// Design 02, R25 (F2-5): a task whose last workable day is after this plan gets one share now; task id → the
    /// blocks left for next week. Not "could not be placed".
    /// </summary>
    public IReadOnlyDictionary<int, int> Later { get; init; } = new Dictionary<int, int>();

    /// <summary>Design 02, R36: the fragments the plan was limited to; null when every task was planned.</summary>
    public IReadOnlyList<string>? Scope { get; init; }
}

/// <summary>
/// A plan block as the proposal holds it: the block, whether the student left it out or it was moved away
/// (moved-away blocks are not shown and are not written), and the draft day written on it.
/// </summary>
public sealed record ProposedBlock(PlannedBlock Block, bool LeftOut, bool MovedAway, DateOnly? Drafted)
{
    /// <summary>Design 47, 3-4 R3: how many days the draft covers; a draft from before the choice existed says nothing: 7.</summary>
    public int Days { get; init; } = StudyPlanner.PlanDays;
}

/// <summary>What stands in a block's way now. P1 checks the calendar only; P2 adds guidance and deadlines.</summary>
public enum BlockIssue { None, Calendar, Guidance, AfterDue, Off }

/// <summary>One block of a waiting draft read against today: its change number, whether it is over, what is in its way.</summary>
public sealed record ReviewedBlock(int Change, PlannedBlock Block, bool LeftOut, bool Over, BlockIssue Issue, string? IssueText);

/// <summary>
/// A waiting draft read against the tasks, the calendar and the guidance as they are now (R7): every
/// number the student sees is counted from this once.
/// </summary>
public sealed record PlanReview(string ProposalId, DateOnly From, int Days, DateTime Now, DateOnly Drafted, int Passed,
    IReadOnlyList<ReviewedBlock> Blocks, IReadOnlyList<PlanWork> Work, IReadOnlyList<UnplacedWork> Unplaced,
    IReadOnlyList<TaskItem> PastExams, int TooLate, PlanPreferences Preferences, IReadOnlyList<ScheduleBlock> Busy)
{
    /// <summary>Design 02, R20 (F2-4): blocks a top-up would add now, shown only when nothing was left out; 0 otherwise.</summary>
    public int MoreFits { get; init; }

    /// <summary>The blocks that would be written: not left out, not over, not off.</summary>
    public IReadOnlyList<ReviewedBlock> Live => Blocks.Where(b => !b.LeftOut && !b.Over && b.Issue != BlockIssue.Off).ToList();

    /// <summary>Something to write, and nothing in its way.</summary>
    public bool CanConfirm => Live.Count > 0 && Live.All(b => b.Issue is BlockIssue.None);
}

/// <summary>
/// Drafts a study plan from the open tasks with deadlines (proposal UC09). The times are worked out in
/// code, not by the model: the 1.5B–3B local models book over existing entries and outside the times the
/// student asked for. Free time is found around the calendar, before each deadline, spread over the days,
/// inside the student's preferences. Pure: it reads what it is given and writes nothing.
/// </summary>
public static partial class StudyPlanner
{
    /// <summary>Before a name in the scope: the whole name, as it stands in the calendar.</summary>
    public const char Exactly = '=';

    public static readonly TimeSpan DefaultEarliest = new(9, 0, 0);
    public static readonly TimeSpan DefaultLatest = new(22, 0, 0);
    public const int DefaultMaxMinutesPerDay = 180;

    /// <summary>
    /// Design 47, 3-4 R2: deadlines this far ahead are planned for, though blocks go into the planned days only: a week past
    /// the plan's own days (7 days look 14 ahead, 14 look 21).
    /// </summary>
    public static int LookAhead(int days) => days + 7;

    /// <summary>Study blocks this far back in the calendar still count for their task.</summary>
    public const int HistoryDays = 28;

    /// <summary>The days a plan covers unless the student chose two weeks: today and the six after it.</summary>
    public const int PlanDays = 7;

    /// <summary>Design 47, 3-4 R1: the other choice, two weeks from today.</summary>
    public const int LongPlanDays = 14;

    /// <summary>7 or 14; anything else read from a file or a proposal is 7.</summary>
    public static int DaysOr7(int? days) => days == LongPlanDays ? LongPlanDays : PlanDays;

    private static readonly TimeSpan Step = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(30);

    /// <summary>The tag of a study plan proposal: the one draft that waits is found by it.</summary>
    public const string Tag = "study-plan";

    /// <summary>
    /// Draft the coming days. <paramref name="keep"/>: blocks that stay where they are (they count
    /// for their task); <paramref name="avoid"/>: time not to use again (blocks the student removed).
    /// <paramref name="scope"/> (design 02, R36): fragments the student named; when they name at least one task but not
    /// all, only those are planned.
    /// </summary>
    public static StudyPlanDraft Draft(DateTime now, IReadOnlyList<TaskItem> tasks, IReadOnlyList<ScheduleBlock> calendar,
        string? guidance, int days = PlanDays, IReadOnlyList<PlannedBlock>? keep = null,
        IReadOnlyList<(DateOnly Day, TimeSpan From, TimeSpan To)>? avoid = null, IReadOnlyList<string>? scope = null, bool explain = true)
    {
        var today = DateOnly.FromDateTime(now);
        var last = today.AddDays(days - 1);
        var preferences = ReadPreferences(guidance);
        var (work, pastExams, tooLate) = Choose(now, tasks, calendar, last);
        IReadOnlyList<string>? usedScope = null;
        if (scope is { Count: > 0 })
        {
            var named = work.Where(w => Named(w.Task.Title, scope)).ToList();
            if (named.Count > 0 && named.Count < work.Count)
            {
                work = named;
                usedScope = scope;
            }
        }

        var busy = calendar
            .Where(b => DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", out var day) && day >= today && day <= last)
            .ToList();

        // R24: study entries already in the calendar count for the day's limit and the break, whichever task they are for
        var studyEntries = StudyEntries(calendar, tasks);
        var taken = new Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>>();
        foreach (var block in busy)
        {
            // an entry with no clock time (the portal's all-day deadline) takes no time
            if (Clock(block.Start) is not { } from || Clock(block.End) is not { } to || to <= from) continue;
            Day(taken, DateOnly.ParseExact(block.Date, "yyyy-MM-dd")).Add((from, to, studyEntries.Contains(block)));
        }

        // "move the ones I removed": the removed ones' time is not used again, the kept ones stay
        // while they still can (task still planned, not over, nothing has taken their time since)
        foreach (var (day, from, to) in avoid ?? []) Day(taken, day).Add((from, to, false));
        var planned = new List<PlannedBlock>();
        foreach (var block in keep ?? [])
        {
            var owner = work.FindIndex(w => w.Task.Id == block.TaskId);
            if (owner < 0 || block.Date < today || block.Date > last) continue;
            if (block.Date == today && block.End <= now.TimeOfDay) continue;
            if (taken.TryGetValue(block.Date, out var used) && used.Any(t => t.From < block.End && block.Start < t.To)) continue;
            Day(taken, block.Date).Add((block.Start, block.End, true));
            planned.Add(block with { Due = work[owner].Day });
        }

        var unplaced = new List<UnplacedWork>();
        var later = new Dictionary<int, int>();
        foreach (var w in work)
        {
            var lastDay = LastDay(w, today, last);
            // R22: what is still missing, in minutes; under half an hour is not missing
            var missing = Missing(w, planned.Where(b => b.TaskId == w.Task.Id).Sum(b => (int)(b.End - b.Start).TotalMinutes));
            var longest = LengthOf(w, preferences);
            var budget = ShareNow(w, today, last, days, missing, longest);
            var placed = 0;
            while (missing >= (int)Step.TotalMinutes && placed < budget)
            {
                // the last block may be shorter: the rest rounded up to half an hour (R22)
                var length = TimeSpan.FromMinutes(Math.Min(longest, RoundUpMinutes(Math.Min(missing, budget - placed))));
                var choice = BestSlot(now, today, lastDay, w, length, taken, planned, preferences);
                if (choice is not { } slot) break;
                Day(taken, slot.Day).Add((slot.From, slot.From + length, true));
                planned.Add(new PlannedBlock(slot.Day, slot.From, slot.From + length, w.Task.Id, BlockTitle(w.Task), w.Day));
                missing -= (int)length.TotalMinutes;
                placed += (int)length.TotalMinutes;
            }

            // R25: past this plan's share, what is left is for next week, not "could not be placed"
            var notThisWeek = budget == int.MaxValue ? 0 : Math.Max(0, missing - Math.Max(0, budget - placed));
            var short_ = missing - notThisWeek;
            if (short_ >= (int)Step.TotalMinutes)
                unplaced.Add(new UnplacedWork(w.Task.Id, w.Task.Title, w.Day, short_));
            if (notThisWeek >= (int)Step.TotalMinutes)
                later[w.Task.Id] = (int)Math.Ceiling(notThisWeek / (double)longest);
        }

        var deadlines = work.Where(w => w.DaysLate is null && w.Day >= today && w.Day <= last)
            .Select(w => new PlanDeadline(w.Task.Id, w.Task.Title, w.Day))
            .ToList();

        // R23 (F2-4): why each item could not be placed, by trying again without the guidance, then without one line at a time
        if (explain && unplaced.Count > 0)
        {
            var bare = Draft(now, tasks, calendar, null, days, keep, avoid, scope, explain: false);
            var lines = (guidance ?? string.Empty).Replace("\r", "").Split('\n');
            for (var u = 0; u < unplaced.Count; u++)
            {
                var id = unplaced[u].TaskId;
                if (bare.Unplaced.Any(x => x.TaskId == id)) { unplaced[u] = unplaced[u] with { Reason = "no-time" }; continue; }
                string? line = null;
                foreach (var applied in preferences.AppliedLines)
                {
                    var without = string.Join("\n", lines.Where(l => l.Trim() != applied.Trim()));
                    if (without == string.Join("\n", lines)) continue; // a line read from inside a sentence: not removable alone
                    if (!Draft(now, tasks, calendar, without, days, keep, avoid, scope, explain: false).Unplaced.Any(x => x.TaskId == id)) { line = applied; break; }
                }

                unplaced[u] = unplaced[u] with { Reason = line is null ? "guidances" : "guidance", Line = line };
            }
        }

        return new StudyPlanDraft(today, days, planned.OrderBy(b => b.Date).ThenBy(b => b.Start).ToList(), busy,
            deadlines, unplaced, preferences)
        {
            Work = work,
            PastExams = pastExams,
            TooLate = tooLate,
            Later = later,
            Scope = usedScope,
        };
    }

    /// <summary>
    /// R25: when the task's last workable day is after this plan, the minutes to place now: still missing × the plan's days ÷ the days
    /// from today to that day (both counted), up to half an hour, then up to whole blocks; at least one block, at most
    /// what is missing. Otherwise no limit.
    /// </summary>
    private static int ShareNow(PlanWork w, DateOnly today, DateOnly last, int days, int missing, int longest)
    {
        if (w.DaysLate is not null || missing < (int)Step.TotalMinutes) return int.MaxValue;
        var lastWorkable = w.Time is not null || w.Day <= today ? w.Day : w.Day.AddDays(-1);
        if (lastWorkable <= last) return int.MaxValue;
        var span = lastWorkable.DayNumber - today.DayNumber + 1;
        var share = RoundUpMinutes((int)Math.Ceiling(missing * (double)days / span));
        share = (int)(Math.Ceiling(share / (double)longest) * longest);
        share = Math.Max(share, Math.Min(longest, missing));
        return Math.Min(share, missing);
    }

    /// <summary>
    /// R36: a task is named when a Chinese fragment shares two or more characters in a row with its name, or a Latin
    /// fragment appears in it as a whole word.
    /// </summary>
    public static bool Named(string title, IReadOnlyList<string> scope)
    {
        // "=ABC221 final exam": this one alone (an exam of the calendar), not whatever shares two characters with it
        foreach (var fragment in scope)
        {
            if (fragment.StartsWith(Exactly))
            {
                if (title.Equals(fragment[1..], StringComparison.OrdinalIgnoreCase)) return true;
            }
            else if (fragment.Any(c => c >= '\u4e00' && c <= '\u9fff'))
            {
                for (var i = 0; i + 2 <= fragment.Length; i++)
                    if (title.Contains(fragment.Substring(i, 2), StringComparison.Ordinal)) return true;
            }
            else if (Regex.IsMatch(title, @"(?<![A-Za-z0-9])" + Regex.Escape(fragment) + @"(?![A-Za-z0-9])", RegexOptions.IgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>The scope a staged draft was made with (read back for re-planning and topping up).</summary>
    public static IReadOnlyList<string>? ScopeOf(Proposal proposal)
    {
        foreach (var change in proposal.Changes)
        {
            try
            {
                using var doc = JsonDocument.Parse(change.Payload);
                if (doc.RootElement.TryGetProperty("scope", out var s) && s.ValueKind == JsonValueKind.Array)
                    return s.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList();
            }
            catch (JsonException)
            {
            }
        }

        return null;
    }

    /// <summary>R22: the default effort minus the study time the calendar holds and the live draft blocks; under 30 minutes is 0.</summary>
    private static int Missing(PlanWork w, int draftMinutes)
    {
        var missing = w.NeedMinutes - w.HaveMinutes - draftMinutes;
        return missing < (int)Step.TotalMinutes ? 0 : missing;
    }

    private static int RoundUpMinutes(int minutes) => (int)(Math.Ceiling(minutes / Step.TotalMinutes) * Step.TotalMinutes);

    /// <summary>
    /// R27: one block is the shortest of the kind's length, the longest session and the daily limit, down to half an hour, at
    /// least half an hour; the total stays, so a lower limit gives more blocks.
    /// </summary>
    public static int LengthOf(PlanWork w, PlanPreferences preferences)
    {
        var length = Math.Min(w.BlockMinutes, Math.Min(preferences.MaxMinutesPerSession ?? int.MaxValue, preferences.MaxMinutesPerDay));
        var floored = (int)(Math.Floor(length / Step.TotalMinutes) * Step.TotalMinutes);
        return Math.Max((int)Step.TotalMinutes, floored);
    }

    /// <summary>R6: how a draft made with no draft waiting ends.</summary>
    public static PlanOutcome OutcomeOf(StudyPlanDraft draft) =>
        draft.Work.Count == 0 ? PlanOutcome.NoTasks
        : draft.Blocks.Count > 0 ? PlanOutcome.Drafted
        : draft.Unplaced.Count == 0 ? PlanOutcome.Covered
        : PlanOutcome.NothingFits;

    // ---------- which tasks (R12–R14) ----------

    /// <summary>
    /// The tasks a plan is for, by R13 and R14: not done, a readable deadline no later than
    /// <see cref="LookAhead"/> from today, the lowest level only (a parent gives way to a chosen
    /// subtask), exams not once they are past, other work up to <see cref="Deadlines.LateDays"/> days late
    /// (after the work on time). The level is not read.
    /// </summary>
    private static (List<PlanWork> Work, List<TaskItem> PastExams, int TooLate) Choose(DateTime now,
        IReadOnlyList<TaskItem> tasks, IReadOnlyList<ScheduleBlock> calendar, DateOnly last)
    {
        var today = DateOnly.FromDateTime(now);
        var ahead = today.AddDays(LookAhead(last.DayNumber - today.DayNumber + 1));
        var studied = Studied(calendar, tasks, today, ahead);
        var pastExams = new List<TaskItem>();
        var tooLate = 0;
        var chosen = new List<PlanWork>();

        foreach (var task in tasks.Where(t => !t.Done))
        {
            if (!TaskDue.TryParse(task.Due, out var day, out var time) || day > ahead) continue;
            var kind = KindOf(task.Title);
            int? late = Deadlines.IsPast(day, time, now) ? Deadlines.DaysLate(day, time, now) : null;
            if (late > Deadlines.LateDays)
            {
                tooLate++;
                continue;
            }

            if (late is not null && kind == PlanKind.Exam)
            {
                pastExams.Add(task);
                continue;
            }

            var (blocks, minutes) = EffortOf(kind);
            var entries = studied.GetValueOrDefault(task.Id) ?? [];
            var coming = entries.Where(e => EndOf(e) is { } end && end > now).ToList();
            chosen.Add(new PlanWork(task, day, time, kind, blocks, minutes, late, entries.Sum(MinutesOf), coming));
        }

        // the lowest level only: a task that is an ancestor of another chosen task gives way to it
        var ids = chosen.Select(w => w.Task.Id).ToHashSet();
        var byId = tasks.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var ancestors = new HashSet<int>();
        foreach (var w in chosen)
        {
            var seen = new HashSet<int> { w.Task.Id };
            for (var parent = w.Task.ParentId; parent is { } p && seen.Add(p) && byId.TryGetValue(p, out var up); parent = up.ParentId)
                if (ids.Contains(p)) ancestors.Add(p);
        }

        chosen.RemoveAll(w => ancestors.Contains(w.Task.Id));

        var ordered = chosen
            // work on time first, the fewest days left first (an exam tomorrow before a report next week); late work after
            .OrderBy(w => w.DaysLate is null ? 0 : 1)
            .ThenBy(w => LastDay(w, today, last))
            .ThenBy(w => w.Day)
            .ThenByDescending(w => w.NeedMinutes)
            .ThenBy(w => w.Task.Id)
            .ToList();

        // exams named on the page are the recent ones only (R14): a quiz months ago is not listed again
        pastExams = pastExams.OrderBy(t => t.Due, StringComparer.Ordinal).ToList();
        return (ordered, pastExams, tooLate);
    }

    /// <summary>The open tasks a plan covers now (R13, R14), by deadline: the page's task list for a draft read back.</summary>
    public static IReadOnlyList<PlanWork> Planned(DateTime now, IReadOnlyList<TaskItem> tasks, IReadOnlyList<ScheduleBlock> calendar,
        int days = PlanDays) =>
        Choose(now, tasks, calendar, DateOnly.FromDateTime(now).AddDays(days - 1)).Work;

    /// <summary>A task's due day, if it has one the planner can read.</summary>
    public static DateOnly? DueDay(TaskItem task) => TaskDue.TryParse(task.Due, out var day, out _) ? day : null;

    private static readonly string[] StudyPrefixes = ["复习：", "做：", "Revise: ", "Work on: ", "Ulang kaji: ", "Kerjakan: "];

    /// <summary>A calendar entry named the way a plan names its blocks ("复习：…", "Work on: …").</summary>
    public static bool IsStudyTitle(string title) => StudyPrefixes.Any(p => title.StartsWith(p, StringComparison.Ordinal));

    /// <summary>"复习：操作系统测验" → "操作系统测验": the task a plan block names (all that is left of a deleted task).</summary>
    public static string TaskNameIn(string title) =>
        StudyPrefixes.FirstOrDefault(p => title.StartsWith(p, StringComparison.Ordinal)) is { } prefix ? title[prefix.Length..] : title;

    /// <summary>R21: the words that make a calendar entry about a task its study time (outside the task's own name).</summary>
    private static readonly Regex StudyTimeWord = new(
        @"复习|学习|温习|预习|准备|备考|做|写|背|练|刷|\b(?:revise|revision|review|study|work on|prepare|practi[cs]e|ulang kaji|belajar)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"ABC101 · Essay 1" without its course code: "Essay 1" (null when nothing of at least 2 characters is left).</summary>
    private static string? ShortName(string title)
    {
        var at = title.IndexOf('·');
        if (at < 0) return null;
        var rest = title[(at + 1)..].Trim();
        return rest.Length >= 2 ? rest : null;
    }

    private static int MinutesOf(ScheduleBlock entry) =>
        Clock(entry.Start) is { } from && Clock(entry.End) is { } to && to > from ? (int)(to - from).TotalMinutes : 0;

    /// <summary>
    /// R21: which task a calendar entry is study time for, or null. It needs a clock time. Linked by the task's number, or its title
    /// names the task (the full name first, the longest; then the name without the course code, the longest; then the earliest
    /// deadline) and, outside that name, has a study word. A linked entry still needs a plan title or a study word: a timed
    /// deadline linked to its task is not study time.
    /// </summary>
    private static int? StudyTaskOf(ScheduleBlock entry, IReadOnlyList<TaskItem> tasks)
    {
        if (Clock(entry.Start) is null || Clock(entry.End) is null) return null;
        var title = entry.Title ?? string.Empty;
        bool StudyOutside(string name) =>
            StudyTimeWord.IsMatch(name.Length == 0 ? title : title.Replace(name, " ", StringComparison.OrdinalIgnoreCase));
        if (entry.TaskId is { } id && tasks.FirstOrDefault(t => t.Id == id) is { } linked)
            return IsStudyTitle(title) || StudyOutside(linked.Title) ? id : null;

        var open = tasks.Where(t => !t.Done && !string.IsNullOrWhiteSpace(t.Title)).ToList();
        var full = open.Where(t => title.Contains(t.Title, StringComparison.OrdinalIgnoreCase) && StudyOutside(t.Title))
            .OrderByDescending(t => t.Title.Length).ThenBy(t => t.Due, StringComparer.Ordinal).FirstOrDefault();
        if (full is not null) return full.Id;
        var shorter = open.Select(t => (Task: t, Name: ShortName(t.Title)))
            .Where(x => x.Name is not null && title.Contains(x.Name, StringComparison.OrdinalIgnoreCase) && StudyOutside(x.Name))
            .OrderByDescending(x => x.Name!.Length).ThenBy(x => x.Task.Due, StringComparer.Ordinal).FirstOrDefault();
        return shorter.Task?.Id;
    }

    /// <summary>R24: every calendar entry that is study time (for any task, or named as a plan block).</summary>
    private static HashSet<ScheduleBlock> StudyEntries(IReadOnlyList<ScheduleBlock> calendar, IReadOnlyList<TaskItem> tasks) =>
        calendar.Where(b => Clock(b.Start) is not null && Clock(b.End) is not null && (IsStudyTitle(b.Title) || StudyTaskOf(b, tasks) is not null))
            .ToHashSet();

    /// <summary>
    /// R21: each task's study time in the calendar: entries from <see cref="HistoryDays"/> back to <paramref name="ahead"/> (as far
    /// as the plan looks for deadlines), not after the task's own deadline (a timed one: ended by then).
    /// </summary>
    private static Dictionary<int, List<ScheduleBlock>> Studied(IReadOnlyList<ScheduleBlock> calendar, IReadOnlyList<TaskItem> tasks,
        DateOnly today, DateOnly ahead)
    {
        var byId = tasks.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var result = new Dictionary<int, List<ScheduleBlock>>();
        foreach (var entry in calendar)
        {
            if (!DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", out var day)) continue;
            if (day < today.AddDays(-HistoryDays) || day > ahead) continue;
            if (StudyTaskOf(entry, tasks) is not { } id || !byId.TryGetValue(id, out var task)) continue;
            if (TaskDue.TryParse(task.Due, out var due, out var at))
            {
                if (day > due) continue;
                if (day == due && at is { } time && Clock(entry.End) is { } end && end > time.ToTimeSpan()) continue;
            }

            if (!result.TryGetValue(id, out var list)) result[id] = list = [];
            list.Add(entry);
        }

        return result;
    }

    private static DateTime? EndOf(ScheduleBlock entry) =>
        DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", out var day) && Clock(entry.End) is { } end
            ? day.ToDateTime(TimeOnly.MinValue) + end
            : null;

    /// <summary>
    /// The last day to work on it: a timed deadline's own day (up to the time); the day before a date-only
    /// one (that day itself when it is today); any planned day for late work; never past the window.
    /// </summary>
    private static DateOnly LastDay(PlanWork work, DateOnly today, DateOnly last)
    {
        if (work.DaysLate is not null) return last;
        var day = work.Time is not null || work.Day <= today ? work.Day : work.Day.AddDays(-1);
        if (day < today) day = today;
        return day > last ? last : day;
    }

    // ---------- effort and wording (R12) ----------

    // software-testing phrases are coursework, not exams: taken out of the name before the exam words are looked for
    private static readonly Regex SoftwareTesting = R(
        @"\b(?:unit|system|integration|acceptance|usability|user|regression|smoke|load|stress|performance|beta|alpha|uat)\s+tests?\b"
        + @"|\btests?\s+(?:plan|cases?|report|script|suite|data|run|results?|documentation|strategy|scenarios?)\b");

    private static readonly Regex ExamWord = R(@"考试|测验|小测|笔试|口试|\b(?:exams?|examination|quiz|quizzes|tests?|peperiksaan|ujian|kuiz)\b");

    private static readonly Regex WorkWord = R(
        @"作业|报告|论文|项目|实验|提交|演示|展示|答辩|大纲|提案"
        + @"|\b(?:assignments?|reports?|essays?|projects?|labs?|submissions?|presentations?|demos?|proposals?|fyp|homework|coursework)\b"
        + @"|\b(?:tugasan|laporan|projek|pembentangan)\b");

    private static readonly Regex TermWord = R(@"期中|期末|\b(?:midterms?|mid-terms?|finals?)\b");

    /// <summary>
    /// R12, from the name only: exam words make an exam ("Lab test", "Quiz 2"); a software-testing phrase or a
    /// coursework word makes coursework ("CAT304 Final Report", "Test Plan", "期末报告"); a term word alone is an
    /// exam ("期末"); anything else is a general task ("Revision", "读第 3 章").
    /// </summary>
    public static PlanKind KindOf(string title)
    {
        var name = title ?? string.Empty;
        var hadTesting = SoftwareTesting.IsMatch(name);
        var stripped = SoftwareTesting.Replace(name, " ");
        if (ExamWord.IsMatch(stripped)) return PlanKind.Exam;
        if (hadTesting || WorkWord.IsMatch(stripped)) return PlanKind.Work;
        if (TermWord.IsMatch(stripped)) return PlanKind.Exam;
        return PlanKind.Other;
    }

    /// <summary>The default effort of a kind: an exam 3 × 90 minutes, coursework 2 × 90, anything else 1 × 60.</summary>
    public static (int Blocks, int Minutes) EffortOf(PlanKind kind) => kind switch
    {
        PlanKind.Exam => (3, 90),
        PlanKind.Work => (2, 90),
        _ => (1, 60),
    };

    /// <summary>How much time a task gets (blocks × minutes), by its name.</summary>
    public static (int Blocks, int Minutes) Needed(TaskItem task) => EffortOf(KindOf(task.Title));

    private static string BlockTitle(TaskItem task) => KindOf(task.Title) == PlanKind.Exam
        ? PromptLanguage.L($"复习：{task.Title}", $"Revise: {task.Title}", $"Ulang kaji: {task.Title}")
        : PromptLanguage.L($"做：{task.Title}", $"Work on: {task.Title}", $"Kerjakan: {task.Title}");

    // ---------- the draft on the proposal (R8, 6.3) ----------

    /// <summary>"学习计划：8 个时间段": the proposal's title for that many blocks.</summary>
    public static string TitleFor(int blocks) =>
        PromptLanguage.L($"学习计划：{blocks} 个时间段", $"Study plan: {blocks} block(s)", $"Pelan belajar: {blocks} blok");

    /// <summary>The proposal's summary, written once when it is staged (no dates: they change on every replan).</summary>
    public static string Summary => PromptLanguage.L(
        "学习计划草稿：按截止日期排在空闲时间；在计划页上取消或换时间，确认后才写进日历。",
        "Study plan draft: free time before each deadline; leave out or move blocks on the plan page; nothing is written until you confirm.");

    /// <summary>
    /// The calendar changes of a draft: the blocks, then the moved-away ones (kept so their time is not used
    /// again, never written). The only place a plan block's payload is made.
    /// </summary>
    public static IReadOnlyList<Change> ChangesFor(IReadOnlyList<PlannedBlock> blocks, DateOnly drafted,
        IReadOnlyList<PlannedBlock>? movedAway = null, IReadOnlyList<string>? scope = null, int days = PlanDays) =>
        blocks.Select(b => ChangeOf(b, drafted, leftOut: false, movedAway: false, scope, days))
            .Concat((movedAway ?? []).Select(b => ChangeOf(b, drafted, leftOut: false, movedAway: true, scope, days)))
            .ToList();

    /// <summary>One plan block as a calendar change, with its flags (6.3).</summary>
    public static Change ChangeOf(PlannedBlock b, DateOnly drafted, bool leftOut, bool movedAway, IReadOnlyList<string>? scope = null,
        int days = PlanDays)
    {
        var node = new JsonObject
        {
            ["date"] = b.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["start"] = b.Start.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            ["end"] = b.End.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            ["title"] = b.Title,
            ["place"] = null,
            ["taskId"] = b.TaskId,
            ["plan"] = true,
            ["category"] = ScheduleCategory.Study,
            ["drafted"] = drafted.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["days"] = days, // design 47, 3-4 R3
        };
        if (leftOut && !movedAway) node["leftOut"] = true;
        if (movedAway) node["movedAway"] = true;
        if (scope is { Count: > 0 }) node["scope"] = new JsonArray(scope.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        return new Change(PlannerTools.TargetScheduleAdd, node.ToJsonString());
    }

    /// <summary>
    /// One proposal with every block of the draft (all go in together, or none): the student confirms, edits
    /// or rejects it like any other (proposal UC10). Null when the draft has no block.
    /// </summary>
    public static Proposal? Stage(IApprovalGate gate, StudyPlanDraft draft, DateOnly drafted)
    {
        if (draft.Blocks.Count == 0) return null;
        return gate.ProposeSet(TitleFor(draft.Blocks.Count), Summary, ChangesFor(draft.Blocks, drafted, scope: draft.Scope, days: draft.Days), Tag);
    }

    /// <summary>
    /// The blocks a staged plan holds, in the proposal's order (one per change; null for a change that is not a
    /// readable calendar block). Due dates are not in the proposal: MinValue.
    /// </summary>
    public static IReadOnlyList<ProposedBlock?> BlocksOf(Proposal proposal) =>
        proposal.Changes.Select(change =>
        {
            if (!string.Equals(change.Target, PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase)) return null;
            try
            {
                using var doc = JsonDocument.Parse(change.Payload);
                var root = doc.RootElement;
                string Text(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                bool Flag(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
                var taskId = root.TryGetProperty("taskId", out var id) && id.ValueKind == JsonValueKind.Number ? id.GetInt32() : 0;
                if (!DateOnly.TryParseExact(Text("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    || Clock(Text("start")) is not { } from || Clock(Text("end")) is not { } to || to <= from)
                    return null;
                DateOnly? drafted = DateOnly.TryParseExact(Text("drafted"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d : null;
                var moved = Flag("movedAway");
                int? days = root.TryGetProperty("days", out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var count) ? count : null;
                return new ProposedBlock(new PlannedBlock(day, from, to, taskId, Text("title"), DateOnly.MinValue),
                    Flag("leftOut") && !moved, moved, drafted) { Days = DaysOr7(days) };
            }
            catch (JsonException)
            {
                return null;
            }
        }).ToList();

    /// <summary>The draft day: the latest one written on the blocks; for an older draft without it, the day it was proposed.</summary>
    public static DateOnly DraftedOf(Proposal proposal)
    {
        var days = BlocksOf(proposal).Where(b => b?.Drafted is not null).Select(b => b!.Drafted!.Value).ToList();
        return days.Count > 0 ? days.Max() : DateOnly.FromDateTime(proposal.CreatedAt.LocalDateTime);
    }

    /// <summary>Design 47, 3-4 R3: how many days a draft covers, as written on its blocks; 7 for an older draft.</summary>
    public static int DaysOf(Proposal proposal) =>
        BlocksOf(proposal).OfType<ProposedBlock>().Select(b => b.Days).DefaultIfEmpty(PlanDays).Max();

    /// <summary>Which seven days of the plan a day is in, from today: 0 the first, 1 the second.</summary>
    private static int WeekOf(DateOnly today, DateOnly day) => (day.DayNumber - today.DayNumber) / 7;

    /// <summary>
    /// A waiting draft against today (R7, R11, R16): its blocks (moved-away ones are not shown; one whose task is
    /// done, deleted or without a deadline now is off: design 47, 3-4 R7), which are over, which now overlap a calendar
    /// entry; the tasks, what still has no time, and how many blocks have passed since it was drafted.
    /// </summary>
    public static PlanReview Review(DateTime now, Proposal proposal, IReadOnlyList<TaskItem> tasks,
        IReadOnlyList<ScheduleBlock> calendar, string? guidance)
    {
        var today = DateOnly.FromDateTime(now);
        var days = DaysOf(proposal);
        var last = today.AddDays(days - 1);
        var (work, pastExams, tooLate) = Choose(now, tasks, calendar, last);
        var open = tasks.Where(t => !t.Done && DueDay(t) is not null).Select(t => t.Id).ToHashSet();

        var busy = calendar
            .Where(b => DateOnly.TryParseExact(b.Date, "yyyy-MM-dd", out var day) && day >= today && day <= last
                        && Clock(b.Start) is { } s && Clock(b.End) is { } e && e > s)
            .ToList();

        var reviewed = new List<ReviewedBlock>();
        var proposed = BlocksOf(proposal);
        for (var i = 0; i < proposed.Count; i++)
        {
            if (proposed[i] is not { MovedAway: false } p) continue;
            var b = p.Block;
            var over = b.Date.ToDateTime(TimeOnly.MinValue) + b.End <= now;
            if (!open.Contains(b.TaskId))
            {
                // 3-4 R7: nothing to study for any more: drawn as left out, never written
                reviewed.Add(new ReviewedBlock(i, b, p.LeftOut, over, BlockIssue.Off, null));
                continue;
            }

            // R35: an entry still waiting (id 0) is not a conflict until it is confirmed
            var clash = over ? null : busy.FirstOrDefault(x => x.Id != 0 && x.Date == b.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                                                            && Clock(x.Start) < b.End && b.Start < Clock(x.End));
            reviewed.Add(new ReviewedBlock(i, b, p.LeftOut, over, clash is null ? BlockIssue.None : BlockIssue.Calendar, clash?.Title));
        }

        // design 02, R19 (F2-1): against the guidance as it is now (③), then the task's deadline as it is now (④);
        // limits add up by start time, so the blocks that take the total over are the ones that do not fit
        var preferences = ReadPreferences(guidance);
        var perDay = new Dictionary<DateOnly, int>();
        var perWeek = new Dictionary<int, int>(); // "at most N hours a week" holds for each seven days of the plan
        foreach (var r in reviewed.Where(r => !r.LeftOut && !r.Over && r.Issue != BlockIssue.Off).OrderBy(r => r.Block.Date).ThenBy(r => r.Block.Start).ToList())
        {
            var b = r.Block;
            var minutes = (int)(b.End - b.Start).TotalMinutes;
            perDay[b.Date] = perDay.GetValueOrDefault(b.Date) + minutes;
            var week = perWeek[WeekOf(today, b.Date)] = perWeek.GetValueOrDefault(WeekOf(today, b.Date)) + minutes;
            if (r.Issue != BlockIssue.None) continue;
            string? why = null;
            if (preferences.Excluded.Any(x => x.Day == b.Date.DayOfWeek && x.From < b.End && b.Start < x.To)) why = "excluded";
            else if (b.Start < preferences.Earliest || b.End > preferences.Latest) why = "hours";
            else if (preferences.MaxMinutesPerSession is { } session && minutes > session) why = "session";
            else if (perDay[b.Date] > preferences.CapOn(b.Date.DayOfWeek)) why = "day";
            else if (preferences.MaxMinutesPerWeek is { } cap && week > cap) why = "week";
            var issue = why is null ? BlockIssue.None : BlockIssue.Guidance;
            if (why is null && tasks.FirstOrDefault(t => t.Id == b.TaskId) is { } task && TaskDue.TryParse(task.Due, out var dueDay, out var dueTime)
                && !Deadlines.IsPast(dueDay, dueTime, now) && b.Date.ToDateTime(TimeOnly.FromTimeSpan(b.Start)) >= Deadlines.Moment(dueDay, dueTime))
            {
                issue = BlockIssue.AfterDue;
                why = "after-due";
            }

            if (issue != BlockIssue.None) reviewed[reviewed.IndexOf(r)] = r with { Issue = issue, IssueText = why };
        }

        var live = reviewed.Where(r => !r.LeftOut && !r.Over && r.Issue != BlockIssue.Off).ToList();
        // a plan made for one exam alone does not leave the other tasks out for want of time (12-26)
        var only = ScopeOf(proposal) is { Count: > 0 } scope && scope.All(s => s.StartsWith(Exactly)) ? scope : null;
        var unplaced = work.Where(w => only is null || Named(w.Task.Title, only))
            .Select(w => (w, missing: Missing(w, live.Where(r => r.Block.TaskId == w.Task.Id).Sum(r => (int)(r.Block.End - r.Block.Start).TotalMinutes))))
            .Where(x => x.missing > 0)
            .Select(x => new UnplacedWork(x.w.Task.Id, x.w.Task.Title, x.w.Day, x.missing))
            .ToList();

        var passed = reviewed.Count(r => r.Over && !r.LeftOut && r.Issue != BlockIssue.Off);

        // R20: a trial top-up with the live, sound blocks kept and the left-out ones' time avoided
        var moreFits = 0;
        if (!reviewed.Any(r => r.LeftOut && r.Issue != BlockIssue.Off))
        {
            var keep = reviewed.Where(r => !r.Over && r.Issue == BlockIssue.None).Select(r => r.Block).ToList();
            var trial = Draft(now, tasks, calendar, guidance, days, keep, explain: false);
            moreFits = Math.Max(0, trial.Blocks.Count - keep.Count(k => trial.Blocks.Any(b => b.Date == k.Date && b.Start == k.Start && b.TaskId == k.TaskId)));
        }

        return new PlanReview(proposal.Id, today, days, now, DraftedOf(proposal), passed,
            reviewed.OrderBy(r => r.Block.Date).ThenBy(r => r.Block.Start).ToList(), work, unplaced, pastExams, tooLate,
            ReadPreferences(guidance), busy) { MoreFits = moreFits };
    }

    /// <summary>
    /// R8: a plan block the student left out or that was moved away is never written, nor a plan block that is
    /// already over, whichever way the proposal is approved. Skipping is a success (the gate previews every
    /// change, and a failure there would fail every click). Only blocks marked as plan blocks are skipped for
    /// being over: an entry the model adds for yesterday is the student's own wish.
    /// </summary>
    public static bool SkipsOnApply(JsonElement payload, DateTime now)
    {
        bool Flag(string name) => payload.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        if (Flag("leftOut") || Flag("movedAway")) return true;
        if (!Flag("plan")) return false;
        string Text(string name) => payload.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        return DateOnly.TryParseExact(Text("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
               && Clock(Text("end")) is { } end
               && day.ToDateTime(TimeOnly.MinValue) + end <= now;
    }

    // ---------- finding time ----------

    /// <summary>
    /// The day with the least study already planned (not twice the same task on a day while another day
    /// is free), and in it the first start inside the preferences that overlaps nothing.
    /// </summary>
    private static (DateOnly Day, TimeSpan From)? BestSlot(DateTime now, DateOnly today, DateOnly lastDay, PlanWork work,
        TimeSpan length, Dictionary<DateOnly, List<(TimeSpan From, TimeSpan To, bool Study)>> taken,
        List<PlannedBlock> planned, PlanPreferences preferences)
    {
        var taskId = work.Task.Id;
        (DateOnly Day, TimeSpan From)? best = null;
        var bestScore = int.MaxValue;
        for (var day = today; day <= lastDay; day = day.AddDays(1))
        {
            // R24: the day's study time is the draft's blocks and the calendar's study entries
            var study = planned.Where(b => b.Date == day).Sum(b => (int)(b.End - b.Start).TotalMinutes)
                        + (taken.TryGetValue(day, out var booked) ? booked.Where(x => x.Study).Sum(x => (int)(x.To - x.From).TotalMinutes)
                            - planned.Where(b => b.Date == day).Sum(b => (int)(b.End - b.Start).TotalMinutes) : 0);
            if (study + length.TotalMinutes > preferences.CapOn(day.DayOfWeek)) continue;
            if (preferences.MaxMinutesPerWeek is { } week
                && taken.Where(kv => kv.Key >= today && WeekOf(today, kv.Key) == WeekOf(today, day)).Sum(kv => kv.Value.Where(x => x.Study).Sum(x => (int)(x.To - x.From).TotalMinutes))
                   + length.TotalMinutes > week) continue;

            var from = preferences.Earliest;
            if (day == today)
            {
                var soonest = RoundUp(now.TimeOfDay + Gap);
                if (soonest > from) from = soonest;
            }

            var until = preferences.Latest;
            // a timed deadline not passed yet: that day only up to its time
            if (work.DaysLate is null && work.Time is { } at && day == work.Day && at.ToTimeSpan() < until) until = at.ToTimeSpan();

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

    private static Regex Ci(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R26: "最多" and the words that mean the same.</summary>
    private static readonly Regex LimitWord = Ci(@"最多|不超过|至多|别超过|不要超过|\b(?:max|at most|no more than|up to)\b");

    /// <summary>R26: an amount of time: 一个半小时, 半小时, half an hour, N.5 小时 / hours, N 分钟 / minutes, 两个钟头.</summary>
    private static readonly Regex Amount = Ci(
        @"(?<onehalf>一个半小时|一个半钟头)|(?<half>半小时|半个钟头|half an hour)"
        + @"|(?<n>\d+(?:\.\d+)?|[一二两三四五六七八九十])\s*(?:个)?\s*(?<unit>小时|钟头|分钟|hours?|hrs?|minutes?|mins?)");

    private static readonly Regex PerDay = Ci(@"每天|一天|每日|\b(?:daily|a day|per day)\b");
    private static readonly Regex PerSession = Ci(@"每次|一次|每段|一段|\b(?:at a time|per session|a session)\b");
    private static readonly Regex PerWeek = Ci(@"每周|一周|每星期|\b(?:a week|per week|weekly)\b");

    /// <summary>R26: minutes in an amount, or null.</summary>
    private static int? MinutesIn(string clause)
    {
        if (Amount.Match(clause) is not { Success: true } m) return null;
        if (m.Groups["onehalf"].Success) return 90;
        if (m.Groups["half"].Success) return 30;
        var text = m.Groups["n"].Value;
        double? n = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d
            : text switch { "一" => 1, "二" or "两" => 2, "三" => 3, "四" => 4, "五" => 5, "六" => 6, "七" => 7, "八" => 8, "九" => 9, "十" => 10, _ => null };
        if (n is null) return null;
        var unit = m.Groups["unit"].Value.ToLowerInvariant();
        return unit.StartsWith("分") || unit.StartsWith("min") ? (int)Math.Round(n.Value) : (int)Math.Round(n.Value * 60);
    }

    /// <summary>
    /// R28: only a sentence about scheduling is reported as not used: one with a time word (a day, weekend, part of the day, a clock
    /// time, a length, each day / time / week, today, tomorrow), or one with both a planning verb and a study word.
    /// </summary>
    private static readonly Regex TimeTalk = Ci(
        @"(?:周|星期|礼拜)[一二三四五六日天]|周末|工作日|上午|下午|晚上|早上|中午|凌晨|今晚|\d\s*点|[一二两三四五六七八九十]+点|\d{1,2}:\d{2}|小时|分钟|钟头|每天|每次|每周|今天|明天|后天"
        + @"|\b(?:mondays?|tuesdays?|wednesdays?|thursdays?|fridays?|saturdays?|sundays?|weekends?|weekdays?|morning|afternoon|evening|night|tonight|today|tomorrow|hours?|minutes?|daily|weekly)\b"
        + @"|\d\s*[ap]\.?m");

    private static readonly Regex PlanVerb = Ci(@"排|\b(?:schedule|plan)\b");
    private static readonly Regex StudyTalk = Ci(@"复习|学习|\b(?:study|revision|revise)\b");

    private static bool AboutScheduling(string clause) => TimeTalk.IsMatch(clause) || (PlanVerb.IsMatch(clause) && StudyTalk.IsMatch(clause));

    /// <summary>
    /// Design 02, R33 (F3-3): the guidance box as a cloud model may see it. Split into sentences (。！？.!? and line ends,
    /// never commas, since the reason often follows a comma); a sentence with any clause about scheduling is not sent;
    /// what the planner understood goes out as one rule line without reasons. Other sentences go as they are.
    /// </summary>
    public static string GuidanceForCloud(string? guidance)
    {
        var text = (guidance ?? string.Empty).Trim();
        if (text.Length == 0) return string.Empty;
        var kept = new List<string>();
        var dropped = false;
        foreach (Match m in Regex.Matches(text, @"[^。！？.!?\n]+[。！？.!?]?"))
        {
            var sentence = m.Value.Trim();
            if (sentence.Length == 0) continue;
            var clauses = Regex.Split(sentence, @"[，,；;、]");
            if (clauses.Any(c => AboutScheduling(c))) { dropped = true; continue; }
            kept.Add(sentence);
        }

        if (dropped)
        {
            var p = ReadPreferences(text);
            var zh = PromptLanguage.Code == "zh";
            string Hm(TimeSpan t) => t.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
            string H(int minutes) => (minutes / 60.0).ToString("0.#", CultureInfo.InvariantCulture);
            var rules = new List<string>
            {
                (zh ? "可用时间 " : "Available ") + Hm(p.Earliest) + "–" + Hm(p.Latest),
                zh ? $"每天最多 {H(p.MaxMinutesPerDay)} 小时" : $"at most {H(p.MaxMinutesPerDay)} h a day",
            };
            if (p.MaxMinutesPerSession is { } s) rules.Add(zh ? $"每次最多 {H(s)} 小时" : $"at most {H(s)} h a session");
            if (p.MaxMinutesPerWeek is { } w) rules.Add(zh ? $"每周最多 {H(w)} 小时" : $"at most {H(w)} h a week");
            if (p.Excluded.Count > 0)
                rules.Add((zh ? "不排：" : "Not: ") + string.Join(zh ? "、" : ", ",
                    p.Excluded.Select(x => CultureInfo.GetCultureInfo(zh ? "zh-CN" : "en-GB").DateTimeFormat.GetAbbreviatedDayName(x.Day) + " " + Hm(x.From) + "–" + Hm(x.To))));
            kept.Add(string.Join(zh ? "；" : "; ", rules));
        }

        return string.Join(" ", kept);
    }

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
        int? session = null, weekCap = null;
        var dayCaps = new Dictionary<DayOfWeek, int>();
        var excluded = new List<ExcludedTime>();
        var unread = new List<string>();
        var applied = new List<string>();
        var oneDay = new List<string>();
        string? earliestLine = null, latestLine = null;
        List<DayOfWeek>? carried = null;
        string? carriedRaw = null;

        foreach (var raw in ClauseEnds.Split(guidance ?? string.Empty).Select(c => c.Trim()).Where(c => c.Length > 0))
        {
            // R30: "明天下午不排" is about one day, not every week
            if (RelativeDay.IsMatch(raw))
            {
                oneDay.Add(raw);
                carried = null;
                continue;
            }

            var negated = Negation.IsMatch(raw);
            var only = !negated && Only.IsMatch(raw);
            var days = DayWords.Where(d => d.Pattern.IsMatch(raw)).SelectMany(d => d.Days).Distinct().ToList();

            // R31: a clause that is only days ("周五，", "On Fridays,") gives them to the next clause
            if (days.Count > 0 && DayWords.Aggregate(raw, (s, d) => d.Pattern.Replace(s, " ")).Replace("on", " ", StringComparison.OrdinalIgnoreCase)
                    .Replace("每", " ").Replace("逢", " ").Trim().Length == 0)
            {
                if (carried is not null) unread.Add(carriedRaw!);
                carried = days;
                carriedRaw = raw;
                continue;
            }

            var dayFirst = false;
            if (days.Count == 0 && carried is not null)
            {
                days = carried;
                dayFirst = true; // the days came before this clause, so before any "只"
            }
            else if (days.Count > 0 && only)
            {
                var dayAt = DayWords.Select(d => d.Pattern.Match(raw)).Where(m => m.Success).Min(m => m.Index);
                dayFirst = dayAt < Only.Match(raw).Index;
            }

            carried = null;
            var understood = false;
            var unclear = false;

            // R26: a limit per day (said of some days, or every day), per session or per week
            var label = raw;
            if (LimitWord.IsMatch(raw) && MinutesIn(raw) is { } minutes && minutes > 0)
            {
                if (PerWeek.IsMatch(raw)) weekCap = minutes;
                else if (PerSession.IsMatch(raw)) session = minutes;
                else
                {
                    if (days.Count > 0) foreach (var d in days) dayCaps[d] = minutes;
                    else cap = minutes;
                    // no word for "each day": read as a daily limit, and the label says so
                    if (!PerDay.IsMatch(raw)) label = PromptLanguage.L("按每天算：", "Per day: ") + raw;
                }

                understood = true;
            }

            var parts = PartsOfDay.Where(p => p.Pattern.IsMatch(raw)).ToList();
            var times = ClockTimes(raw, parts, out var ambiguous);
            if (ambiguous) unclear = true; // R29 ②: "2 点到 4 点不排" could be morning or afternoon

            foreach (var (text, time, end) in times)
            {
                if (unclear) break;
                if (end is { } until)
                {
                    // R29 ①: a span is exactly that span, never the whole part of the day around it
                    if (negated)
                    {
                        foreach (var day in days.Count > 0 ? days : Enum.GetValues<DayOfWeek>().ToList())
                            excluded.Add(new ExcludedTime(day, time, until, raw));
                        understood = true;
                    }
                    else if (only || PlanVerb.IsMatch(raw))
                    {
                        if (days.Count == 0)
                        {
                            if ((latestLine is not null && time >= latest) || (earliestLine is not null && until <= earliest)) { unclear = true; break; }
                            earliest = time; latest = until;
                            earliestLine = latestLine = raw;
                        }
                        else
                        {
                            foreach (var day in Enum.GetValues<DayOfWeek>())
                            {
                                if (days.Contains(day)) excluded.AddRange(Outside([(time, until)]).Select(w => new ExcludedTime(day, w.From, w.To, raw)));
                                else if (!dayFirst) excluded.Add(new ExcludedTime(day, TimeSpan.Zero, Midnight, raw));
                            }
                        }

                        understood = true;
                    }

                    continue;
                }

                var at = Regex.Escape(text);
                var after = Regex.IsMatch(raw, at + @"\s*(?:以后|之后|后)") || Regex.IsMatch(raw, @"(?:超过|晚于)\s*" + at)
                    || Regex.IsMatch(raw, @"\b(?:after|later than)\s+" + at, RegexOptions.IgnoreCase);
                var before = Regex.IsMatch(raw, at + @"\s*(?:以前|之前|前)") || Regex.IsMatch(raw, @"早于\s*" + at)
                    || Regex.IsMatch(raw, @"\b(?:before|by|earlier than)\s+" + at, RegexOptions.IgnoreCase);
                if (!after && !before) continue;
                // "只排在 8 点以后" starts there; "8 点以后不排" and "晚上不要超过 11 点" end there
                var startsThere = after != negated;
                if (days.Count == 0)
                {
                    // R29 ④: two sentences of the student's own that contradict: the later one is not used
                    if (startsThere && latestLine is not null && time >= latest) { unclear = true; break; }
                    if (!startsThere && earliestLine is not null && time <= earliest) { unclear = true; break; }
                    if (startsThere) { earliest = time; earliestLine = raw; }
                    else { latest = time; latestLine = raw; }
                }
                else
                {
                    // said of some days only: the rest of the week keeps its hours
                    excluded.AddRange(days.Select(d => startsThere ? new ExcludedTime(d, TimeSpan.Zero, time, raw) : new ExcludedTime(d, time, Midnight, raw)));
                }

                understood = true;
            }

            if (unclear) understood = false;
            else if (!understood && times.Count == 0 && (negated || only) && (days.Count > 0 || parts.Count > 0))
            {
                var windows = parts.Count > 0 ? parts.Select(p => (p.From, p.To)).ToList() : [(TimeSpan.Zero, Midnight)];
                var week = Enum.GetValues<DayOfWeek>().ToList();
                if (negated)
                {
                    foreach (var day in days.Count > 0 ? days : week)
                        excluded.AddRange(windows.Select(w => new ExcludedTime(day, w.From, w.To, raw)));
                }
                else
                {
                    // "只排周末", "晚上才复习": everything else is out; R31: "周五只排晚上" changes Friday only
                    foreach (var day in week)
                    {
                        if (days.Count > 0 && !days.Contains(day))
                        {
                            if (!(dayFirst && parts.Count > 0)) excluded.Add(new ExcludedTime(day, TimeSpan.Zero, Midnight, raw));
                        }
                        else excluded.AddRange(Outside(windows).Select(w => new ExcludedTime(day, w.From, w.To, raw)));
                    }
                }

                understood = true;
            }

            if (understood) applied.Add(label);
            else if (unclear || AboutScheduling(raw)) unread.Add(raw);
        }

        if (carried is not null) unread.Add(carriedRaw!); // days with nothing after them

        // R29 ④: one end moved past the other's default: the default end follows
        if (latestLine is null && earliest >= DefaultLatest) latest = Midnight;
        if (earliestLine is null && latest <= DefaultEarliest) earliest = TimeSpan.FromHours(6);

        return new PlanPreferences(earliest, latest, cap, excluded, unread, applied)
        {
            OneDay = oneDay,
            EarliestLine = earliestLine,
            LatestLine = latestLine,
            DayCaps = dayCaps.Count > 0 ? dayCaps : null,
            MaxMinutesPerSession = session,
            MaxMinutesPerWeek = weekCap,
        };
    }

    private static readonly TimeSpan Midnight = TimeSpan.FromHours(24);

    /// <summary>R30: words that tie a sentence to one day.</summary>
    private static readonly Regex RelativeDay = Ci(
        @"今天|明天|后天|今晚|明晚|(?:这|本|下)(?:个)?(?:周|星期|礼拜)[一二三四五六日天]|\b(?:today|tomorrow|tonight)\b"
        + @"|\b(?:this|next)\s+(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday)\b|\besok\b|\bhari ini\b");

    /// <summary>A clock hour said without saying which half of the day ("11 点", "2点半").</summary>
    private static readonly Regex BareClock = new(@"(?<![\d:])(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点时](?<half>半)?", RegexOptions.CultureInvariant);

    /// <summary>
    /// R29 ②: the clock times of a clause. Times that say their half of the day come from <see cref="SpokenTimes"/>;
    /// an hour from 1 to 11 without one takes the clause's single part-of-day word ("晚上不要超过 11 点" → 23:00).
    /// With no such word, or more than one, the clause is reported as not understood.
    /// </summary>
    private static List<(string Text, TimeSpan Time, TimeSpan? End)> ClockTimes(string raw, IReadOnlyList<(Regex Pattern, TimeSpan From, TimeSpan To)> parts, out bool ambiguous)
    {
        ambiguous = false;
        var found = new List<(string, TimeSpan, TimeSpan?)>();
        var spans = new List<(int From, int To)>();
        foreach (var (text, start, end) in SpokenTimes.FindAll(raw))
        {
            if (!TimeSpan.TryParseExact(start, @"hh\:mm", CultureInfo.InvariantCulture, out var time)) continue;
            TimeSpan? until = end is not null && TimeSpan.TryParseExact(end, @"hh\:mm", CultureInfo.InvariantCulture, out var e) ? e : null;
            if (until == TimeSpan.Zero) until = Midnight;
            found.Add((text, time, until));
            var at = raw.IndexOf(text, StringComparison.Ordinal);
            if (at >= 0) spans.Add((at, at + text.Length));
        }

        foreach (Match m in BareClock.Matches(raw))
        {
            if (spans.Any(s => m.Index >= s.From && m.Index < s.To)) continue;
            var said = m.Groups["h"].Value;
            int hour;
            if (int.TryParse(said, out var n)) hour = n;
            else if (ChineseHour(said) is { } c) hour = c;
            else continue;
            if (hour is 0 or > 24) continue;
            var minutes = m.Groups["half"].Success ? 30 : 0;
            if (hour >= 13 || hour == 24) { found.Add((m.Value, new TimeSpan(hour, minutes, 0), null)); continue; }
            if (parts.Count != 1) { ambiguous = true; continue; }
            var pm = parts[0].From >= TimeSpan.FromHours(12);
            var h = pm && hour < 12 ? hour + 12 : pm && hour == 12 ? 24 : hour;
            found.Add((m.Value, new TimeSpan(h, minutes, 0), null));
        }

        return found;
    }

    private static int? ChineseHour(string s)
    {
        const string digits = "零一二三四五六七八九";
        if (s == "两") return 2;
        if (s.Length == 1) return s == "十" ? 10 : digits.IndexOf(s[0]) is var d and > 0 ? d : null;
        if (s.Length == 2 && s[0] == '十') return digits.IndexOf(s[1]) is var u and > 0 ? 10 + u : null;
        if (s.Length == 2 && s[1] == '十') return digits.IndexOf(s[0]) is var t and > 0 ? t * 10 : null;
        return null;
    }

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
