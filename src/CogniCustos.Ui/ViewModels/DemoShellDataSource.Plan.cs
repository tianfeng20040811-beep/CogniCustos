using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The demo's study plan: an in-memory draft made by a small stand-in planner. Real plans come
/// from StudyPlanner in Core through the sample's data source; this one only has to give the
/// screenshots and the interface tests a believable week that behaves like the real thing
/// (free time only, before each deadline, the guidance's gaps kept, a daily cap, nothing written
/// before the confirmation).
/// </summary>
public sealed partial class DemoShellDataSource
{
    internal const string PlanReference = "demo-plan";

    private static readonly TimeSpan PlanEarliest = TimeSpan.FromHours(9);
    private static readonly TimeSpan PlanLatest = TimeSpan.FromHours(22);
    private const int PlanStep = 30;
    private const int PlanGap = 30;
    private const int PlanDays = 7;
    private const int PlanLookAhead = 14;
    private const int PlanDailyCap = 180;

    /// <summary>The demo's clock for the plan: 10:30 today, so the screenshots do not move with the hour.</summary>
    internal static DateTime PlanNow => DateTime.Today.AddHours(10.5);

    private sealed record DemoPlanTask(string Key, string TitleKey, int DueInDays, int Blocks, int Minutes);

    // the four tasks of the approved mockup: a reading, a report, a quiz, a project
    private readonly List<DemoPlanTask> _planTasks =
    [
        new("p1", "Demo.PlanTask.1", 2, 1, 60),
        new("p2", "Demo.PlanTask.2", 3, 2, 90),
        new("p3", "Demo.PlanTask.3", 4, 3, 90),
        new("p4", "Demo.PlanTask.4", 7, 2, 90),
    ];

    private List<PlanBlock>? _planBlocks;
    private List<PlanShortfall> _planShort = [];
    private int _planRound;

    // kept with the draft, like the real source keeps them with its proposal
    private readonly HashSet<string> _planLeftOut = new(StringComparer.Ordinal);

    // the student's subject colours (the real source keeps them in the settings on this computer)
    private readonly List<SubjectColor> _subjectColors = [];

    // ---------- hooks for the screenshot states and the tests ----------

    /// <summary>No task with a deadline: the plan page's empty state.</summary>
    internal void ClearPlanTasks() => _planTasks.Clear();

    /// <summary>One more task to plan (e.g. an exam tomorrow that cannot all fit).</summary>
    internal void AddPlanTask(string key, string titleKey, int dueInDays, int blocks, int minutes) =>
        _planTasks.Add(new DemoPlanTask(key, titleKey, dueInDays, blocks, minutes));

    // ---------- the plan as IShellDataSource sees it ----------

    public StudyPlanSnapshot? StudyPlanDraft() =>
        _planBlocks is null ? null : Snapshot(_planBlocks, _planShort, staged: true);

    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudy()
    {
        // one draft at a time: asking again opens the one that waits
        if (_planBlocks is not null) return (Snapshot(_planBlocks, _planShort, staged: true), null);

        var (blocks, missing) = Draft([], []);
        if (blocks.Count == 0) return (Snapshot(blocks, missing, staged: false), null);
        _planBlocks = blocks;
        _planShort = missing;
        _planLeftOut.Clear();
        return (Snapshot(blocks, missing, staged: true), null);
    }

    public (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep)
    {
        if (_planBlocks is null) return (null, Localizer.Get("Plan.Gone"));

        var kept = keep is null ? [] : _planBlocks.Where(b => keep.Contains(b.Key)).ToList();
        var avoid = keep is null ? [] : _planBlocks.Where(b => !keep.Contains(b.Key)).ToList();
        var (blocks, missing) = Draft(kept, avoid);
        _planLeftOut.Clear(); // a new draft: everything in it starts chosen
        if (blocks.Count == 0)
        {
            _planBlocks = null;
            _planShort = [];
            return (Snapshot(blocks, missing, staged: false), null);
        }

        _planBlocks = blocks;
        _planShort = missing;
        return (Snapshot(blocks, missing, staged: true), null);
    }

    public string? SetStudyPlanChoice(string reference, string blockKey, bool chosen)
    {
        if (_planBlocks is null || reference != PlanReference) return Localizer.Get("Plan.Gone");
        if (_planBlocks.All(b => b.Key != blockKey)) return Localizer.Get("Plan.Gone");
        if (chosen) _planLeftOut.Remove(blockKey);
        else _planLeftOut.Add(blockKey);
        return null;
    }

    public IReadOnlyList<SubjectColor> SubjectColors() => _subjectColors.ToList();

    private string _busyLook = "grey";

    public string StudyPlanBusyLook() => _busyLook;

    public string? SetStudyPlanBusyLook(string look)
    {
        if (PlanBusyLook.All.All(l => l.Key != look)) return Localizer.Get("Plan.Error.Unsupported");
        _busyLook = look;
        return null;
    }

    public string? SetSubjectColor(string subject, int? hue, string? previous = null)
    {
        var name = subject.Trim();
        if (name.Length == 0) return Localizer.Get("Plan.Color.NoSubject");
        if (hue is < 1 or > PlanColors.Count) return Localizer.Get("Plan.Color.NoSubject");
        _subjectColors.RemoveAll(c => string.Equals(c.Subject, name, StringComparison.OrdinalIgnoreCase)
                                      || (previous is not null && string.Equals(c.Subject, previous.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (hue is { } chosenHue) _subjectColors.Add(new SubjectColor(name, chosenHue));
        return null;
    }

    public string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen)
    {
        if (_planBlocks is null) return Localizer.Get("Plan.Gone");
        var plan = Snapshot(_planBlocks, _planShort, staged: true);
        var now = PlanNow;
        // only what is asked for, still chosen with the draft, and not over yet
        var writing = plan.Blocks
            .Where(b => chosen.Contains(b.Key) && b.Chosen && b.Date.Date + b.End > now)
            .ToList();
        if (writing.Count == 0 || writing.Any(b => b.ConflictWith is not null)) return Localizer.Get("Plan.CannotConfirm");

        foreach (var block in writing)
        {
            var title = string.Format(Localizer.Get("Demo.Plan.EntryTitle"), plan.TaskOf(block.TaskKey)?.Title ?? block.TaskKey);
            AddCalendarEntry(block.Date, StudyPlanText.Clock(block.Start), StudyPlanText.Clock(block.End), title);
        }

        _planBlocks = null;
        _planShort = [];
        _planLeftOut.Clear();
        return null;
    }

    public string? DiscardStudyPlan()
    {
        if (_planBlocks is null) return Localizer.Get("Plan.Gone");
        _planBlocks = null;
        _planShort = [];
        _planLeftOut.Clear();
        return null;
    }

    /// <summary>The assistant: a request for a plan drafts one (no model); everything else as before.</summary>
    public async Task<AssistantReply?> AskReplyAsync(string instruction)
    {
        if (LooksLikePlanRequest(instruction))
        {
            var (plan, failure) = PlanStudy();
            return plan is null ? new AssistantReply(failure ?? string.Empty, []) : new AssistantReply(string.Empty, [], plan);
        }

        var text = await AskAsync(instruction).ConfigureAwait(false);
        return text is null ? null : new AssistantReply(text, []);
    }

    /// <summary>The inbox row for the waiting draft, or null.</summary>
    private CardItem? PlanRow()
    {
        if (StudyPlanDraft() is not { } plan) return null;
        return new CardItem(StudyPlanText.InboxTitle(plan), StudyPlanText.InboxFacts(plan), tag: Localizer.Get("Plan.Inbox.Tag"))
        {
            Ref = PlanReference,
            Plan = plan,
        };
    }

    /// <summary>
    /// A rough stand-in for the runtime's check: a plan word and no stated day or time
    /// ("帮我安排这周的复习" is one; "12 月 3 日安排两小时复习" goes to the model as before).
    /// </summary>
    private static bool LooksLikePlanRequest(string text)
    {
        // a stated day or time ("周三晚上", "tomorrow at 3") is a request for one entry, not a plan
        if (text.Any(char.IsDigit) || StatedTime.IsMatch(text)) return false;
        var lower = text.ToLowerInvariant();
        return lower.Contains("学习计划") || lower.Contains("复习计划") || (lower.Contains("安排") && lower.Contains("复习"))
               || lower.Contains("study plan") || lower.Contains("plan my study") || lower.Contains("plan my revision")
               || lower.Contains("jadual ulang kaji");
    }

    private static readonly Regex StatedTime = new(
        @"周[一二三四五六日天]|星期[一二三四五六日天]|今天|明天|后天|上午|下午|晚上|早上|中午|[一二三四五六七八九十两]点|\b(?:today|tomorrow|tonight|monday|tuesday|wednesday|thursday|friday|saturday|sunday|morning|afternoon|evening)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // ---------- the stand-in planner ----------

    private sealed record Rules(IReadOnlyList<PlanExcluded> Excluded, int DailyCap, IReadOnlyList<string> Applied,
        IReadOnlyList<string> Unread);

    /// <summary>
    /// Place every task's blocks: tasks by deadline, each block on the least loaded day before the
    /// deadline (a day that already has this task counts as full), at the earliest free time there.
    /// Kept blocks stay; the time of the avoided ones is not used again.
    /// </summary>
    private (List<PlanBlock> Blocks, List<PlanShortfall> Missing) Draft(IReadOnlyList<PlanBlock> keep, IReadOnlyList<PlanBlock> avoid)
    {
        _planRound++;
        var today = PlanNow.Date;
        var rules = ReadRules(today);
        var busy = Busy(today);
        var placed = new List<PlanBlock>(keep);
        var missing = new List<PlanShortfall>();
        var serial = 0;

        foreach (var task in PlannedTasks())
        {
            var due = today.AddDays(task.DueInDays);
            var lastDay = due.AddDays(-1);
            if (lastDay < today) lastDay = today;
            if (lastDay > today.AddDays(PlanDays - 1)) lastDay = today.AddDays(PlanDays - 1);

            var shortMinutes = 0;
            var need = task.Blocks - placed.Count(b => b.TaskKey == task.Key);
            for (var k = 0; k < need; k++)
            {
                var spot = FindSpot(task, today, lastDay, placed, busy, avoid, rules);
                if (spot is not { } found)
                {
                    shortMinutes += task.Minutes;
                    continue;
                }

                placed.Add(new PlanBlock($"b{_planRound}-{++serial}", task.Key, found.Date, found.Start,
                    found.Start + TimeSpan.FromMinutes(task.Minutes)));
            }

            if (shortMinutes > 0) missing.Add(new PlanShortfall(task.Key, Localizer.Get(task.TitleKey), due, shortMinutes));
        }

        return (placed.OrderBy(b => b.Date).ThenBy(b => b.Start).ToList(), missing);
    }

    private (DateTime Date, TimeSpan Start)? FindSpot(DemoPlanTask task, DateTime today, DateTime lastDay,
        List<PlanBlock> placed, IReadOnlyList<PlanBusy> busy, IReadOnlyList<PlanBlock> avoid, Rules rules)
    {
        var length = TimeSpan.FromMinutes(task.Minutes);
        var days = Enumerable.Range(0, (lastDay - today).Days + 1).Select(i => today.AddDays(i))
            .OrderBy(d => placed.Where(b => b.Date == d).Sum(b => b.Minutes) + (placed.Any(b => b.Date == d && b.TaskKey == task.Key) ? 10_000 : 0))
            .ThenBy(d => d);

        foreach (var day in days)
        {
            if (placed.Where(b => b.Date == day).Sum(b => b.Minutes) + task.Minutes > rules.DailyCap) continue;

            var start = PlanEarliest;
            if (day == today)
            {
                var now = PlanNow.TimeOfDay;
                var rounded = TimeSpan.FromMinutes(Math.Ceiling(now.TotalMinutes / PlanStep) * PlanStep);
                if (rounded > start) start = rounded;
            }

            for (var at = start; at + length <= PlanLatest; at += TimeSpan.FromMinutes(PlanStep))
            {
                var end = at + length;
                var gap = TimeSpan.FromMinutes(PlanGap);
                if (busy.Any(b => b.Date == day && at < b.End && b.Start < end)) continue;
                if (rules.Excluded.Any(x => x.Date == day && at < x.To && x.From < end)) continue;
                if (avoid.Any(b => b.Date == day && at < b.End && b.Start < end)) continue;
                if (placed.Any(b => b.Date == day && at < b.End + gap && b.Start - gap < end)) continue;
                return (day, at);
            }
        }

        return null;
    }

    private IEnumerable<DemoPlanTask> PlannedTasks() =>
        _planTasks.Where(t => t.DueInDays >= 0 && t.DueInDays <= PlanLookAhead).OrderBy(t => t.DueInDays);

    private StudyPlanSnapshot Snapshot(IReadOnlyList<PlanBlock> blocks, IReadOnlyList<PlanShortfall> missing, bool staged)
    {
        var today = PlanNow.Date;
        var busy = Busy(today);
        var rules = ReadRules(today);

        // checked against the calendar as it is now: an entry added since the draft shows as a conflict;
        // the choice to leave a block out is kept with the draft
        var checkedBlocks = blocks
            .Select(b => b with
            {
                ConflictWith = busy.FirstOrDefault(x => x.Date == b.Date && x.Start < b.End && b.Start < x.End)?.Title,
                Chosen = !staged || !_planLeftOut.Contains(b.Key),
            })
            .ToList();
        var tasks = PlannedTasks()
            .Select(t => new PlanTask(t.Key, Localizer.Get(t.TitleKey), today.AddDays(t.DueInDays)))
            .ToList();
        var shortfalls = missing.Select(m => m with { Title = Localizer.Get(_planTasks.FirstOrDefault(t => t.Key == m.TaskKey)?.TitleKey ?? m.Title) }).ToList();

        return new StudyPlanSnapshot(today, PlanDays, PlanNow, PlanEarliest, PlanLatest, tasks, checkedBlocks, busy,
            rules.Excluded, shortfalls, rules.Applied, rules.Unread, staged ? PlanReference : null, _subjectColors.ToList());
    }

    private List<PlanBusy> Busy(DateTime today)
    {
        var busy = new List<PlanBusy>();
        foreach (var entry in CalendarEntries(today, today.AddDays(PlanDays - 1)))
        {
            if (!TryClock(entry.Start, out var start) || !TryClock(entry.End, out var end) || end <= start) continue;
            busy.Add(new PlanBusy(entry.Date.Date, start, end, entry.Title));
        }

        return busy;
    }

    private static bool TryClock(string text, out TimeSpan time) =>
        TimeSpan.TryParseExact(text.Trim(), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out time);

    private static readonly Regex DailyCapPattern = new(@"(最多|不超过|at most|no more than)\s*(\d+(?:\.\d+)?)\s*(个)?\s*(小时|hours?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TimeWords = new(
        @"周[一二三四五六日天末]|星期|上午|下午|晚上|早上|中午|凌晨|[0-9一二三四五六七八九十两]\s*点|小时|每天|\b(mon|tue|wed|thu|fri|sat|sun)[a-z]*\b|morning|afternoon|evening|night|hour|weekend",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// The guidance, read the way the demo can: "Friday afternoon free" and "at most N hours a day".
    /// Another line about time is reported as not understood; lines about anything else are not
    /// about the plan and are left out.
    /// </summary>
    private Rules ReadRules(DateTime today)
    {
        var excluded = new List<PlanExcluded>();
        var applied = new List<string>();
        var unread = new List<string>();
        var cap = PlanDailyCap;

        var sentences = Regex.Split(SandboxGuidance(), @"[。！？!?\n]|\.\s")
            .Select(s => s.Trim().TrimEnd('.', '。'))
            .Where(s => s.Length > 0);
        foreach (var sentence in sentences)
        {
            var lower = sentence.ToLowerInvariant();
            var friday = (lower.Contains("周五下午") || lower.Contains("星期五下午") || (lower.Contains("friday") && lower.Contains("afternoon")))
                         && (lower.Contains('不') || lower.Contains("no ") || lower.Contains("not") || lower.Contains("free"));
            if (friday)
            {
                for (var i = 0; i < PlanDays; i++)
                {
                    var day = today.AddDays(i);
                    if (day.DayOfWeek == DayOfWeek.Friday)
                        excluded.Add(new PlanExcluded(day, TimeSpan.FromHours(12), TimeSpan.FromHours(18), sentence));
                }

                applied.Add(sentence);
            }
            else if (DailyCapPattern.Match(sentence) is { Success: true } capMatch
                     && double.TryParse(capMatch.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var hours))
            {
                cap = (int)Math.Round(hours * 60);
                applied.Add(sentence);
            }
            else if (TimeWords.IsMatch(sentence))
            {
                unread.Add(sentence);
            }
        }

        return new Rules(excluded, cap, applied, unread);
    }
}
