using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

// The study plan (proposal UC09) as the interface sees it. A data source turns its own plan into
// these records; the plan page, the inbox card and the assistant's answer are all drawn from them.

/// <summary>One task the plan makes time for. The order of the list is the colour order (by deadline).</summary>
public sealed record PlanTask(string Key, string Title, DateTime Due);

/// <summary>
/// One suggested study block. <paramref name="ConflictWith"/> names the calendar entry the block
/// now overlaps (the calendar changed after the draft was made); null while it is clear.
/// <paramref name="Chosen"/> is false when the student left it out: the data source keeps that
/// choice with the draft, so a restart or a confirmation from the inbox respects it too.
/// </summary>
public sealed record PlanBlock(string Key, string TaskKey, DateTime Date, TimeSpan Start, TimeSpan End,
    string? ConflictWith = null, bool Chosen = true)
{
    public int Minutes => (int)Math.Round((End - Start).TotalMinutes);
}

/// <summary>Something already in the calendar on one of the plan's days.</summary>
public sealed record PlanBusy(DateTime Date, TimeSpan Start, TimeSpan End, string Title);

/// <summary>Time the student's guidance keeps free, with the guidance line that says so.</summary>
public sealed record PlanExcluded(DateTime Date, TimeSpan From, TimeSpan To, string Reason);

/// <summary>A task whose time did not all fit before its deadline.</summary>
public sealed record PlanShortfall(string TaskKey, string Title, DateTime Due, int MinutesLeft);

/// <summary>
/// A study plan with everything needed to draw it: the days it covers, what is already in the
/// calendar, the suggested blocks, the time that is not used and why, and what did not fit.
/// <paramref name="Reference"/> is the pending proposal the draft is (the inbox row's reference);
/// null when nothing was staged (no task to plan, or not one block fitted).
/// <para>What a data source must keep to (the page relies on it):</para>
/// <list type="bullet">
/// <item><paramref name="From"/> is the day of <paramref name="Now"/> and <paramref name="Days"/> is 7;
/// a block that is already over is never written (the page also guards this).</item>
/// <item><paramref name="Busy"/> holds the calendar only, never this draft's own blocks (a planner
/// that treats waiting proposals as busy time must leave this one out here).</item>
/// <item>Block keys are not reused within one reference: a new draft gets new keys.</item>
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
    IReadOnlyList<SubjectColor>? Colors = null)
{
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

    /// <summary>"11/30".</summary>
    public static string ShortDate(DateTime date) => date.ToString("M/d", CultureInfo.InvariantCulture);

    /// <summary>
    /// When something is due, said the way a student says it: today, tomorrow, the weekday within
    /// this week, "next Mon" within the week after, else the date.
    /// </summary>
    public static string Due(DateTime due, DateTime today)
    {
        var days = (due.Date - today.Date).Days;
        if (days == 0) return Localizer.Get("Plan.Due.Today");
        if (days == 1) return Localizer.Get("Plan.Due.Tomorrow");
        if (days > 1 && days < 7) return Weekday(due);
        if (days >= 7 && days < 14) return string.Format(Localizer.Get("Plan.Due.NextWeek"), Weekday(due));
        return ShortDate(due);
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

    /// <summary>"8 个时间段 · 共 11.5 小时": the title of the inbox card (the blocks still chosen).</summary>
    public static string InboxTitle(StudyPlanSnapshot plan)
    {
        var chosen = plan.ChosenBlocks;
        return Counted("Plan.Inbox.Title", chosen.Count, chosen.Count, Hours(Minutes(chosen)));
    }

    /// <summary>"11/30 – 12/5 · 都排在截止日期之前", or how many tasks did not fit.</summary>
    public static string InboxFacts(StudyPlanSnapshot plan)
    {
        if (plan.Unplaced.Count > 0) return Counted("Plan.Inbox.Short", plan.Unplaced.Count, plan.Unplaced.Count);
        var chosen = plan.ChosenBlocks;
        if (chosen.Count == 0) return string.Empty;
        var first = chosen.Min(b => b.Date);
        var last = chosen.Max(b => b.Date);
        var span = first == last ? ShortDate(first) : $"{ShortDate(first)} – {ShortDate(last)}";
        return string.Format(Localizer.Get("Plan.Inbox.Facts"), span);
    }

    /// <summary>
    /// The assistant's answer when it was asked for a plan (written by the program, no model).
    /// <paramref name="reopened"/>: a draft was already waiting, so this is that one, not a new one.
    /// </summary>
    public static string Reply(StudyPlanSnapshot plan, bool reopened = false)
    {
        if (!plan.HasTasks) return Localizer.Get("Plan.Reply.NoTasks");
        if (plan.Blocks.Count == 0) return Localizer.Get("Plan.Reply.NoneFit");

        var chosen = plan.ChosenBlocks;
        var parts = new List<string>
        {
            Counted(reopened ? "Plan.Reply.Waiting" : "Plan.Reply", chosen.Count, chosen.Count, Hours(Minutes(chosen))),
        };
        if (plan.Unplaced.Count > 0) parts.Add(Counted("Plan.Reply.Short", plan.Unplaced.Count, plan.Unplaced.Count));
        if (plan.Unread.Count > 0) parts.Add(Localizer.Get("Plan.Reply.Unread"));
        return Sentences(parts);
    }

    /// <summary>The note above that answer: nothing is written until the student confirms.</summary>
    public static string? ReplyNote(StudyPlanSnapshot plan) =>
        plan.IsStaged ? Localizer.Get("Plan.Reply.Note") : null;

    /// <summary>"期末考试（明天截止）还差 3 小时排不下。…"</summary>
    public static string Shortfall(PlanShortfall miss, DateTime today) =>
        string.Format(Localizer.Get("Plan.Unplaced"), miss.Title, Due(miss.Due, today), Hours(miss.MinutesLeft));
}

/// <summary>One day of the small week picture: weekday, today's outline, a bar per block, a deadline dot.</summary>
public sealed record PlanThumbDay(string Weekday, bool IsToday, IReadOnlyList<string> Bars, bool HasDeadline)
{
    public bool IsOtherDay => !IsToday;
}

/// <summary>
/// The small week picture the inbox card and the assistant's answer share: seven cells, a coloured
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

    public bool OnGrey { get; }

    public bool OnWhite => !OnGrey;

    public static PlanThumb From(StudyPlanSnapshot plan, bool onGrey)
    {
        var days = new List<PlanThumbDay>(plan.Days);
        for (var i = 0; i < plan.Days; i++)
        {
            var date = plan.From.Date.AddDays(i);
            var bars = plan.Blocks
                .Where(b => b.Date.Date == date && b.Chosen)
                .OrderBy(b => b.Start)
                .Take(MaxBars)
                .Select(b => "PlanHue" + plan.HueOf(b.TaskKey).ToString(CultureInfo.InvariantCulture))
                .ToList();
            var deadline = plan.Tasks.Any(t => t.Due.Date == date);
            days.Add(new PlanThumbDay(StudyPlanText.WeekdayShort(date), date == plan.Now.Date, bars, deadline));
        }

        return new PlanThumb(days, onGrey, plan.ChosenBlocks.Count);
    }

    /// <summary>Screen-reader name: "7 days, 8 blocks".</summary>
    public string AccessibleName => StudyPlanText.Counted("Plan.Thumb.Name", _blocks, Days.Count, _blocks);
}
