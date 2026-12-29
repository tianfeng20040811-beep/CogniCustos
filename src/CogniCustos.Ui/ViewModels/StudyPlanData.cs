using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

// The study plan (proposal UC09) as the interface sees it. A data source turns its own plan into
// these records; the plan page, the inbox card and the assistant's answer are all drawn from them.

/// <summary>
/// One task the plan makes time for. The order of the list is the colour order (by deadline).
/// <paramref name="Kind"/> is "exam", "work" or "other" (the default estimate, R12); <paramref name="DaysLate"/>
/// is null before the deadline, 0 when it passed today, N when N days ago.
/// </summary>
public sealed record PlanTask(string Key, string Title, DateTime Due,
    string Kind = "other",
    int Blocks = 0, int BlockMinutes = 0,
    int? DaysLate = null)
{
    /// <summary>Design 02, F2-4 (legend tip): study time for it already in the calendar and already past, in minutes.</summary>
    public int PastMinutes { get; init; }

    /// <summary>F2-4: study time for it already in the calendar and still to come, in minutes.</summary>
    public int ComingMinutes { get; init; }

    /// <summary>The time it needs in all (R12), in minutes.</summary>
    public int NeedMinutes => Blocks * BlockMinutes;

    /// <summary>Design 31: materials from the knowledge base that go with it by course code, two at most; worked out, never stored.</summary>
    public IReadOnlyList<PlanMaterial> Materials { get; init; } = [];
}

/// <summary>
/// Design 31, R21: one material suggested for a task. <paramref name="DocumentId"/> is the knowledge base id as a decimal
/// string; <paramref name="Page"/> is the page asked about most in Close reading and <paramref name="Asked"/> how often
/// (null and 0 when no question was asked on it: it opens at page 1).
/// </summary>
public sealed record PlanMaterial(string DocumentId, string Name, int? Page, int Asked)
{
    /// <summary>Names longer than this are cut with "…" on a link; the whole name shows on hover.</summary>
    public const int NameChars = 40;

    public string ShortName => Name.Length > NameChars ? Name[..NameChars] + "…" : Name;

    /// <summary>"建议看：{name} 第 3 页（这一页你问过 2 次）", or "相关资料：{name}" with no question on it.</summary>
    public string Text => Line(ShortName);

    /// <summary>The same with the whole name (a block's tip, a screen reader).</summary>
    public string FullText => Line(Name);

    private string Line(string name) =>
        Page is { } page && Asked > 0
            ? StudyPlanText.Counted("Plan.Material.Asked", Asked, name, page, Asked)
            : string.Format(Localizer.Get("Plan.Material.Plain"), name);
}

/// <summary>"Already planned" (R6 Covered): the tasks that have their time, how many entries are still to come, the next one.</summary>
public sealed record PlanCovered(IReadOnlyList<string> Tasks, int Coming, DateTime? Next);

/// <summary>
/// One suggested study block. <paramref name="ConflictWith"/> names the calendar entry the block
/// now overlaps (the calendar changed after the draft was made); null while it is clear.
/// <paramref name="Chosen"/> is false when the student left it out: the data source keeps that
/// choice with the draft, so a restart or a confirmation from the inbox respects it too.
/// </summary>
public sealed record PlanBlock(string Key, string TaskKey, DateTime Date, TimeSpan Start, TimeSpan End,
    string? ConflictWith = null, bool Chosen = true, string? Issue = null)
{
    public int Minutes => (int)Math.Round((End - Start).TotalMinutes);

    /// <summary>
    /// Design 47, 3-4 R7: its task is done, deleted or has no deadline now. Drawn as left out (the source sets
    /// <see cref="Chosen"/> to false), never written, never counted, and it cannot be taken back.
    /// </summary>
    public bool Off { get; init; }

    /// <summary>The task's name for a block that is <see cref="Off"/>: the task is no longer in the plan's list.</summary>
    public string? Title { get; init; }
}

/// <summary>Something already in the calendar on one of the plan's days.</summary>
public sealed record PlanBusy(DateTime Date, TimeSpan Start, TimeSpan End, string Title)
{
    /// <summary>Design 02, R35 (F3-4): another proposal's entry still waiting in To confirm: drawn dashed, "待确认：…".</summary>
    public bool Waiting { get; init; }
}

/// <summary>Time the student's guidance keeps free, with the guidance line that says so.</summary>
public sealed record PlanExcluded(DateTime Date, TimeSpan From, TimeSpan To, string Reason);

/// <summary>A task whose time did not all fit before its deadline.</summary>
/// <summary>Design 02, R20: how many more blocks a top-up would add to a waiting draft (set by the source; 0 when not known).</summary>
public static class PlanMoreFits
{
    public static string Text(int count) => count <= 0 ? string.Empty
        : StudyPlanText.Counted("Plan.MoreFits", count, count, CogniCustos.Ui.Localization.Localizer.Get("Plan.Replan"));
}

public sealed record PlanShortfall(string TaskKey, string Title, DateTime Due, int MinutesLeft)
{
    /// <summary>Design 02, R23: "no-time", "guidance" (with <see cref="Line"/>), "guidances"; null: not worked out.</summary>
    public string? Reason { get; init; }

    public string? Line { get; init; }
}

/// <summary>
/// A study plan with everything needed to draw it: the days it covers, what is already in the
/// calendar, the suggested blocks, the time that is not used and why, and what did not fit.
/// <paramref name="Reference"/> is the pending proposal the draft is (the inbox row's reference);
/// null when nothing was staged (no task to plan, or not one block fitted).
/// <para>What a data source must keep to (the page relies on it):</para>
/// <list type="bullet">
/// <item><paramref name="From"/> is the day of <paramref name="Now"/> and <paramref name="Days"/> is 7 or 14 (design 47, 3-4);
/// a block that is already over is never written (the page also guards this).</item>
/// <item><paramref name="Busy"/> holds the calendar only, never this draft's own blocks (a planner
/// that treats waiting proposals as busy time must leave this one out here).</item>
/// <item>A block's key is its day, time and task: the same block keeps its key when the draft is planned again
/// (the reference does not change), so a key may come back after a replan.</item>
/// <item><paramref name="Notice"/> is one sentence this one operation has to tell the student (shown once).</item>
/// <item><paramref name="Guidance"/> are the guidance lines the plan followed, and each
/// <see cref="PlanExcluded.Reason"/> is the line that keeps that time free; lines about time that
/// were not understood go to <paramref name="Unread"/>.</item>
/// <item><paramref name="Colors"/> are the student's subject colours in force.</item>
/// </list>
/// </summary>
public sealed record StudyPlanSnapshot(
    DateTime From,
    int Days,
    DateTime Now,
    TimeSpan Earliest,
    TimeSpan Latest,
    IReadOnlyList<PlanTask> Tasks,
    IReadOnlyList<PlanBlock> Blocks,
    IReadOnlyList<PlanBusy> Busy,
    IReadOnlyList<PlanExcluded> Excluded,
    IReadOnlyList<PlanShortfall> Unplaced,
    IReadOnlyList<string> Guidance,
    IReadOnlyList<string> Unread,
    string? Reference,
    IReadOnlyList<SubjectColor>? Colors = null,
    DateTime? DraftedOn = null,
    int Passed = 0,
    IReadOnlyList<string>? PastExams = null,
    int TooLate = 0,
    PlanCovered? Covered = null,
    string? Notice = null)
{
    /// <summary>Design 02, R30: guidance sentences about one day only; they are not weekly rules.</summary>
    public IReadOnlyList<string> OneDay { get; init; } = [];

    /// <summary>R32: the daily limit in force (the default 3 hours when no sentence changed it).</summary>
    public int DailyMinutes { get; init; } = 180;

    /// <summary>R32: the sentence that moved the earliest / latest hour; null while it is the default.</summary>
    public string? EarliestLine { get; init; }

    public string? LatestLine { get; init; }

    /// <summary>Design 02, R20 (F2-4): blocks a top-up would add to a waiting draft; 0 when none or not known.</summary>
    public int MoreFits { get; init; }

    /// <summary>
    /// The blocks that count (R7): chosen and not over. Every number the student sees (card, facts, answer,
    /// small week, total, confirmation) is counted from these.
    /// </summary>
    public IReadOnlyList<PlanBlock> LiveBlocks => Blocks.Where(b => b.Chosen && b.Date.Date + b.End > Now).ToList();

    /// <summary>The tasks that have a live block, by deadline.</summary>
    public IReadOnlyList<PlanTask> LiveTasks
    {
        get
        {
            var keys = LiveBlocks.Select(b => b.TaskKey).ToHashSet(StringComparer.Ordinal);
            return Tasks.Where(t => keys.Contains(t.Key)).ToList();
        }
    }

    public IReadOnlyList<string> PastExamList => PastExams ?? [];

    /// <summary>A proposal waits in the inbox for this draft.</summary>
    public bool IsStaged => Reference is not null;

    public bool HasTasks => Tasks.Count > 0;

    public DateTime Last => From.Date.AddDays(Days - 1);

    /// <summary>
    /// Colour slot of a task, 1 to <see cref="PlanColors.Count"/>: the student's colour for its
    /// subject, else an automatic one (see <see cref="PlanColors.Assign"/>).
    /// </summary>
    public int HueOf(string taskKey) =>
        PlanColors.Assign(Tasks, Colors).TryGetValue(taskKey, out var hue) ? hue : 1;

    /// <summary>The blocks the student kept (the ones a confirmation writes, unless already over).</summary>
    public IReadOnlyList<PlanBlock> ChosenBlocks => Blocks.Where(b => b.Chosen).ToList();

    public PlanTask? TaskOf(string taskKey) => Tasks.FirstOrDefault(t => t.Key == taskKey);
}

/// <summary>
/// The plan's wording in both languages, in one place: the page, the inbox card and the assistant's
/// answer say the same thing the same way. Data sources hand over records, not sentences.
/// </summary>
public static class StudyPlanText
{
    /// <summary>"11.5" or "10": hours with at most one decimal.</summary>
    public static string Hours(int minutes) =>
        Math.Round(minutes / 60.0, 1).ToString("0.#", CultureInfo.InvariantCulture);

    public static string Clock(TimeSpan time) =>
        time.TotalHours >= 24 ? "24:00" : time.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

    public static string TimeRange(TimeSpan start, TimeSpan end) => $"{Clock(start)}–{Clock(end)}";

    /// <summary>"周三" / "Wed".</summary>
    public static string Weekday(DateTime date) =>
        string.Format(Localizer.Get("Plan.WeekdayFormat"), WeekdayShort(date));

    /// <summary>"三" / "Wed": the column headers' form.</summary>
    public static string WeekdayShort(DateTime date) => Localizer.Get(date.DayOfWeek switch
    {
        DayOfWeek.Monday => "Weekday.Mon",
        DayOfWeek.Tuesday => "Weekday.Tue",
        DayOfWeek.Wednesday => "Weekday.Wed",
        DayOfWeek.Thursday => "Weekday.Thu",
        DayOfWeek.Friday => "Weekday.Fri",
        DayOfWeek.Saturday => "Weekday.Sat",
        _ => "Weekday.Sun",
    });

    /// <summary>"11/30" in Chinese; "30 Nov" in English and Malay, as every other date there (12-29: "12/29–1/4" stood beside "Tue 29 Dec").</summary>
    public static string ShortDate(DateTime date) => Localizer.Current == Localizer.Chinese ? date.ToString("M/d", CultureInfo.InvariantCulture) : WhenText.MonthDay(date);

    /// <summary>
    /// When something is due (R17): today, tomorrow, the weekday within 6 days, else the date (12/14); never
    /// "next Mon" (said on a Saturday it reads as the day after tomorrow). Past it: "已过 N 天" or "今天已过".
    /// </summary>
    public static string Due(DateTime due, DateTime today, int? daysLate = null)
    {
        if (daysLate is { } late)
            return late == 0 ? Localizer.Get("Plan.Due.LateToday") : string.Format(Localizer.Get("Plan.Due.Late"), late);
        var days = (due.Date - today.Date).Days;
        if (days == 0) return Localizer.Get("Plan.Due.Today");
        if (days == 1) return Localizer.Get("Plan.Due.Tomorrow");
        if (days > 1 && days < 7) return Weekday(due);
        return WhenText.Date(due); // design 12, F16: the one date format
    }

    /// <summary>"明天截止" / "due tomorrow", or how late it is (R17).</summary>
    public static string DuePhrase(PlanTask task, DateTime today)
    {
        if (task.DaysLate is { } late)
            return late == 0 ? Localizer.Get("Plan.DuePhrase.LateToday") : Counted("Plan.DuePhrase.Late", late, late);
        return string.Format(Localizer.Get("Plan.DuePhrase"), Due(task.Due, today));
    }

    /// <summary>"按考试类估计：共 4.5 小时（3 段 × 1.5 小时）": the default estimate, said as one (R12).</summary>
    public static string Effort(PlanTask task) =>
        task.Blocks <= 0 || task.BlockMinutes <= 0
            ? string.Empty
            : string.Format(Localizer.Get("Plan.Effort." + (task.Kind is "exam" or "work" ? task.Kind : "other")),
                Hours(task.Blocks * task.BlockMinutes), task.Blocks, Hours(task.BlockMinutes));

    /// <summary>"12/5–12/11": the plan window (R7), never the first and last block.</summary>
    public static string Range(StudyPlanSnapshot plan) => $"{ShortDate(plan.From)}–{ShortDate(plan.Last)}";

    /// <summary>"12/5–12/11 · 4 项任务" (the page's range line); only the dates while no block is live.</summary>
    public static string RangeLine(StudyPlanSnapshot plan)
    {
        var tasks = plan.LiveTasks.Count;
        return tasks == 0 ? Range(plan) : $"{Range(plan)} · {Counted("Plan.TaskCount", tasks, tasks)}";
    }

    /// <summary>"A、B、C、D 等 6 项" / "A; B; C; D and 2 more": at most four names.</summary>
    public static string Names(IReadOnlyList<string> names)
    {
        var sep = Localizer.Get("Plan.ListSeparator");
        if (names.Count <= 4) return string.Join(sep, names);
        return string.Format(Localizer.Get("Plan.Names.More"), string.Join(sep, names.Take(4)), names.Count - 4, names.Count);
    }

    /// <summary>"12/2 周三 19:00" / "Wed 12/2 19:00".</summary>
    /// <summary>Design 25, S4 (C11): written as WhenText.Standalone is: "明天 19:00", "12月18日 周五 19:00" / "Fri 18 Dec, 19:00".</summary>
    public static string When(DateTime at) =>
        string.Format(Localizer.Get("Reminder.When.Block"), WhenText.Day(at.Date, DateTime.Today), at.ToString("HH:mm", CultureInfo.InvariantCulture));

    /// <summary>The "already planned" sentence (5.5 Covered): who has their time, how many still to come, the next one.</summary>
    public static string Covered(PlanCovered covered) =>
        Sentences(new[]
        {
            string.Format(Localizer.Get("Plan.Covered"), Names(covered.Tasks)),
            covered.Coming > 0 && covered.Next is { } next ? Counted("Plan.Covered.Coming", covered.Coming, covered.Coming, When(next)) : string.Empty,
            Localizer.Get("Plan.Covered.End"),
        });

    /// <summary>The blocks of tasks past their deadline among the live ones.</summary>
    public static int LateBlocks(StudyPlanSnapshot plan)
    {
        var late = plan.Tasks.Where(t => t.DaysLate is not null).Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        return plan.LiveBlocks.Count(b => late.Contains(b.TaskKey));
    }

    public static int Minutes(IEnumerable<PlanBlock> blocks) => blocks.Sum(b => b.Minutes);

    /// <summary>
    /// A sentence with a count: the ".One" form of the key when there is exactly one (English needs
    /// it; the Chinese texts of both keys are the same).
    /// </summary>
    public static string Counted(string key, int count, params object[] args) =>
        string.Format(Localizer.Get(count == 1 ? key + ".One" : key), args);

    /// <summary>Sentences one after another: a space between them in English, none in Chinese.</summary>
    public static string Sentences(IEnumerable<string> parts) =>
        string.Join(Localizer.Current.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? string.Empty : " ",
            parts.Where(p => p.Length > 0));

    /// <summary>"8 个时间段 · 共 11.5 小时": the title of the inbox card (the live blocks, R7).</summary>
    public static string InboxTitle(StudyPlanSnapshot plan)
    {
        var live = plan.LiveBlocks;
        return Counted("Plan.Inbox.Title", live.Count, live.Count, Hours(Minutes(live)));
    }

    /// <summary>
    /// The card's facts (5.2): "12/5–12/11 · 4 项任务 · 都排在截止之前"; "其中 N 段是给已过截止的任务" when some are
    /// late; "有 N 项排不下" when some did not fit.
    /// </summary>
    public static string InboxFacts(StudyPlanSnapshot plan)
    {
        var parts = new List<string> { RangeLine(plan) };
        var late = LateBlocks(plan);
        if (late > 0) parts.Add(Counted("Plan.Facts.Late", late, late));
        else if (plan.LiveBlocks.Count > 0) parts.Add(Localizer.Get("Plan.Facts.Before"));
        if (plan.Unplaced.Count > 0) parts.Add(Counted("Plan.Inbox.Short", plan.Unplaced.Count, plan.Unplaced.Count));
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// The assistant's answer for a source without a runtime (the demo): the same words as the program's (5.5).
    /// <paramref name="reopened"/>: a draft was already waiting, so this is that one, not a new one.
    /// </summary>
    public static string Reply(StudyPlanSnapshot plan, bool reopened = false)
    {
        if (plan.Covered is { } covered) return Covered(covered);
        if (!plan.HasTasks)
            return Sentences(new[]
            {
                Localizer.Get(plan.Days > 7 ? "Plan.Reply.NoTasks.Long" : "Plan.Reply.NoTasks"),
                plan.PastExamList.Count > 0 ? string.Format(Localizer.Get("Plan.PastExams"), Names(plan.PastExamList)) : string.Empty,
                plan.TooLate > 0 ? Counted("Plan.TooLate", plan.TooLate, plan.TooLate, 7) : string.Empty,
            });
        var live = plan.LiveBlocks;
        if (live.Count == 0)
        {
            var items = string.Join(Localizer.Get("Plan.ListSeparator"), plan.Unplaced.Select(UnplacedItem));
            return string.Format(Localizer.Get("Plan.Reply.NoneFit"), items);
        }

        var tasks = plan.LiveTasks;
        var parts = new List<string>
        {
            reopened
                ? Counted("Plan.Reply.Waiting", live.Count, Range(plan), live.Count, Hours(Minutes(live)))
                : Counted("Plan.Reply", live.Count, Range(plan), Counted("Plan.TaskCount", tasks.Count, tasks.Count),
                    Names(tasks.Select(t => t.Title).ToList()), live.Count, Hours(Minutes(live))),
        };
        // design 31, step 12: the suggestions on the plan page, right after the first sentence (as the program says it)
        var materials = plan.Tasks.Sum(t => t.Materials.Count);
        if (materials > 0) parts.Add(Counted("Plan.Material.Reply", materials, materials));
        var late = LateBlocks(plan);
        if (late > 0) parts.Add(Counted("Plan.Facts.Late", late, late) + Localizer.Get("Plan.Stop"));
        if (plan.Unplaced.Count > 0) parts.Add(Counted("Plan.Reply.Short", plan.Unplaced.Count, plan.Unplaced.Count));
        if (plan.Unread.Count > 0) parts.Add(Localizer.Get("Plan.Reply.Unread"));
        return Sentences(parts);
    }

    /// <summary>Design 02, R23 (F2-4): "期末考试还差 3 小时（被指导“每天最多 1 小时”挡住）".</summary>
    public static string UnplacedItem(PlanShortfall m) => m.Reason switch
    {
        "no-time" => string.Format(Localizer.Get("Plan.UnplacedItem.NoTime"), m.Title, Hours(m.MinutesLeft)),
        "guidance" when m.Line is not null => string.Format(Localizer.Get("Plan.UnplacedItem.Guidance"), m.Title, Hours(m.MinutesLeft), m.Line),
        "guidances" => string.Format(Localizer.Get("Plan.UnplacedItem.Guidances"), m.Title, Hours(m.MinutesLeft)),
        _ => string.Format(Localizer.Get("Plan.UnplacedItem"), m.Title, Hours(m.MinutesLeft)),
    };

    /// <summary>The note above that answer: nothing is written until the student confirms.</summary>
    public static string? ReplyNote(StudyPlanSnapshot plan) =>
        plan.IsStaged ? Localizer.Get("Plan.Reply.Note") : null;

    /// <summary>"期末考试（明天截止）按默认 4.5 小时算，还差 3 小时排不下。…"</summary>
    public static string Shortfall(PlanShortfall miss, StudyPlanSnapshot plan)
    {
        var task = plan.TaskOf(miss.TaskKey);
        var phrase = task is null ? string.Format(Localizer.Get("Plan.DuePhrase"), Due(miss.Due, plan.Now.Date)) : DuePhrase(task, plan.Now.Date);
        var need = task is null ? miss.MinutesLeft : task.Blocks * task.BlockMinutes;
        return string.Format(Localizer.Get("Plan.Unplaced"), miss.Title, phrase, Hours(miss.MinutesLeft), Hours(need));
    }
}

/// <summary>One day of the small week picture: weekday, today's outline, a bar per block, a deadline dot.</summary>
public sealed record PlanThumbDay(string Weekday, bool IsToday, IReadOnlyList<string> Bars, bool HasDeadline)
{
    public bool IsOtherDay => !IsToday;

    /// <summary>Only the first row names its weekdays; the second week stands under them (design 47, 3-4).</summary>
    public bool ShowWeekday { get; init; } = true;
}

/// <summary>One row of the small picture: seven days.</summary>
public sealed record PlanThumbWeek(IReadOnlyList<PlanThumbDay> Days, bool OnGrey);

/// <summary>
/// The small week picture the inbox card and the assistant's answer share: seven cells (two rows for 14 days), a coloured
/// bar for each block (at most <see cref="MaxBars"/>), a red dot under a day with a deadline.
/// <see cref="OnGrey"/> is set where it sits in a grey bubble, so its cells are white there.
/// </summary>
public sealed class PlanThumb
{
    public const int MaxBars = 4;

    private readonly int _blocks;

    private PlanThumb(IReadOnlyList<PlanThumbDay> days, bool onGrey, int blocks)
    {
        Days = days;
        OnGrey = onGrey;
        _blocks = blocks;
    }

    public IReadOnlyList<PlanThumbDay> Days { get; }

    /// <summary>The days in rows of seven.</summary>
    public IReadOnlyList<PlanThumbWeek> Weeks => Days.Chunk(7).Select(week => new PlanThumbWeek(week, OnGrey)).ToList();

    public bool OnGrey { get; }

    public bool OnWhite => !OnGrey;

    public static PlanThumb From(StudyPlanSnapshot plan, bool onGrey)
    {
        var days = new List<PlanThumbDay>(plan.Days);
        for (var i = 0; i < plan.Days; i++)
        {
            var date = plan.From.Date.AddDays(i);
            var bars = plan.LiveBlocks
                .Where(b => b.Date.Date == date)
                .OrderBy(b => b.Start)
                .Take(MaxBars)
                .Select(b => "PlanHue" + plan.HueOf(b.TaskKey).ToString(CultureInfo.InvariantCulture))
                .ToList();
            var deadline = plan.Tasks.Any(t => t.Due.Date == date && t.DaysLate is null);
            days.Add(new PlanThumbDay(StudyPlanText.WeekdayShort(date), date == plan.Now.Date, bars, deadline) { ShowWeekday = i < 7 });
        }

        return new PlanThumb(days, onGrey, plan.LiveBlocks.Count);
    }

    /// <summary>Screen-reader name: "7 days, 8 blocks".</summary>
    public string AccessibleName => StudyPlanText.Counted(Days.Count > 7 ? "Plan.Thumb.Weeks" : "Plan.Thumb.Name", _blocks, Days.Count, _blocks);
}

/// <summary>Design 02, F2-1: the two block problems besides a calendar overlap.</summary>
public static class PlanIssues
{
    public const string Guidance = "guidance";
    public const string AfterDue = "after-due";
}
