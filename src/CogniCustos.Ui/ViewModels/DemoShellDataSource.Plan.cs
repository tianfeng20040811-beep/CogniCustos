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

    // design 47, 3-4: 7 or 14 days, what was chosen last (and the draft's own); deadlines are looked for a week further
    private int _planDays = 7;
    private int PlanLookAhead => _planDays + 7;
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
        // further off than a 7-day plan looks: they fill the second week of a 14-day one
        new("w1", "Demo.PlanTask.5", 17, 3, 90),
        new("w2", "Demo.PlanTask.6", 19, 2, 90),
    ];

    private List<PlanBlock>? _planBlocks;
    private List<PlanShortfall> _planShort = [];

    // kept with the draft, like the real source keeps them with its proposal
    private readonly HashSet<string> _planLeftOut = new(StringComparer.Ordinal);

    // blocks moved away by "move the ones I removed": their time is not used again until a full replan (R9)
    private readonly List<PlanBlock> _planMovedAway = [];

    // blocks written into the calendar: a later plan counts them for their task (R6 Covered)
    private readonly List<PlanBlock> _planWritten = [];

    // the student's subject colours (the real source keeps them in the settings on this computer)
    private readonly List<SubjectColor> _subjectColors = [];

    // ---------- design 31: material suggestions (the real source matches them by course code; the demo names them) ----------

    // the study-plan entries this demo wrote into the calendar, and their task
    private readonly Dictionary<string, string> _planEntryTasks = new(StringComparer.Ordinal);

    /// <summary>The first task gets two of the demo's materials, one asked about in Close reading and one not; the others none.</summary>
    private IReadOnlyList<PlanMaterial> DemoMaterials(string taskKey) =>
        taskKey != "p1"
            ? []
            :
            [
                new PlanMaterial("1", KnowledgeDocument("1")?.Name ?? "1", 3, 2),
                new PlanMaterial("2", KnowledgeDocument("2")?.Name ?? "2", null, 0),
            ];

    /// <summary>R23: a study-plan entry written from the plan shows its task's suggestions; other entries none.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<PlanMaterial>> StudyMaterialsFor(DateTime day) =>
        CalendarEntriesKept(day, day)
            .Where(e => _planEntryTasks.ContainsKey(e.Id))
            .Select(e => (Key: CalendarItemView.Entry + ":" + e.Id, Materials: DemoMaterials(_planEntryTasks[e.Id])))
            .Where(x => x.Materials.Count > 0)
            .ToDictionary(x => x.Key, x => x.Materials, StringComparer.Ordinal);

    // ---------- hooks for the screenshot states and the tests ----------

    /// <summary>No task with a deadline: the plan page's empty state.</summary>
    internal void ClearPlanTasks() => _planTasks.Clear();

    /// <summary>The waiting draft was made some days ago and some of its blocks have passed (the stale note).</summary>
    internal void AgePlanDraft(int days, int passed)
    {
        _planDraftedOn = PlanNow.Date.AddDays(-days);
        _planPassed = passed;
    }

    private DateTime? _planDraftedOn;
    private int _planPassed;

    /// <summary>Design 47, 3-4 R7: the task is done or deleted while its draft waits.</summary>
    internal void DropPlanTask(string key)
    {
        if (_planTasks.FirstOrDefault(t => t.Key == key) is not { } task) return;
        _planTasks.Remove(task);
        _planDropped[key] = task.TitleKey;
    }

    private readonly Dictionary<string, string> _planDropped = new(StringComparer.Ordinal);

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
        _planMovedAway.Clear();
        return (Snapshot(blocks, missing, staged: true), null);
    }

    /// <summary>
    /// "Plan again" (<paramref name="keep"/> null) or "move the ones I removed": drafted first, and the draft is
    /// changed only when that placed something new; otherwise it stays as it was and the snapshot says so (R9).
    /// </summary>
    public (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep)
    {
        if (_planBlocks is null) return (null, Localizer.Get("Plan.Gone"));

        var move = keep is not null;
        var kept = move ? _planBlocks.Where(b => keep!.Contains(b.Key)).ToList() : [];
        var removed = move ? _planBlocks.Where(b => !keep!.Contains(b.Key)).ToList() : [];
        var avoid = move ? removed.Concat(_planMovedAway).ToList() : [];
        var (blocks, missing) = Draft(kept, avoid);
        var worked = move ? blocks.Count > kept.Count : blocks.Count > 0;
        if (!worked)
            return (Snapshot(_planBlocks, _planShort, staged: true) with
            {
                Notice = Localizer.Get(move ? "Plan.Kept.Move" : "Plan.Kept.Replan"),
            }, null);

        if (move) _planMovedAway.AddRange(removed);
        else _planMovedAway.Clear();
        _planLeftOut.Clear(); // the removed ones moved: everything shown is chosen again
        _planBlocks = blocks;
        _planShort = missing;
        return (Snapshot(blocks, missing, staged: true), null);
    }

    /// <summary>Design 47, 3-4 R1: a waiting draft is planned again and stays as it was when nothing fits.</summary>
    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudyFor(int days)
    {
        var was = _planDays;
        _planDays = days;
        if (_planBlocks is null) return PlanStudy();
        var result = ReplanStudy(null);
        if (result.Plan?.Notice is not { } kept) return result;
        _planDays = was;
        return (Snapshot(_planBlocks, _planShort, staged: true) with { Notice = kept }, null);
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

    public string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen) => ConfirmStudyPlanBlocks(chosen).Failure;

    /// <summary>Writes the live blocks among <paramref name="chosen"/> and says which keys were written (R7).</summary>
    public (IReadOnlyList<string> Written, string? Failure) ConfirmStudyPlanBlocks(IReadOnlyCollection<string> chosen)
    {
        if (_planBlocks is null) return ([], Localizer.Get("Plan.Gone"));
        var plan = Snapshot(_planBlocks, _planShort, staged: true);
        var now = PlanNow;
        // only what is asked for, still chosen with the draft, and not over yet
        var writing = plan.Blocks
            .Where(b => chosen.Contains(b.Key) && b.Chosen && b.Date.Date + b.End > now)
            .ToList();
        if (writing.Count == 0 || writing.Any(b => b.ConflictWith is not null)) return ([], Localizer.Get("Plan.CannotConfirm"));

        var before = _entries.Count;
        foreach (var block in writing)
        {
            var title = string.Format(Localizer.Get("Demo.Plan.EntryTitle"), plan.TaskOf(block.TaskKey)?.Title ?? block.TaskKey);
            if (AddCalendarEntry(block.Date, StudyPlanText.Clock(block.Start), StudyPlanText.Clock(block.End), title) is null)
                _planEntryTasks[_entries[^1].Id] = block.TaskKey; // design 31, R23: its row shows the task's suggestions
        }

        DemoWrote(plan.Reference ?? PlanReference, _entries.Skip(before).ToList(), isPlan: true); // design 48, 4-3
        _planWritten.AddRange(writing);
        _planBlocks = null;
        _planShort = [];
        _planLeftOut.Clear();
        _planMovedAway.Clear();
        return (writing.Select(b => b.Key).ToList(), null);
    }

    public string? DiscardStudyPlan()
    {
        if (_planBlocks is null) return Localizer.Get("Plan.Gone");
        _planBlocks = null;
        _planShort = [];
        _planLeftOut.Clear();
        _planMovedAway.Clear();
        return null;
    }

    /// <summary>The assistant: a request for a plan drafts one (no model); everything else as before.</summary>
    public Task<AssistantReply?> AskReplyAsync(string instruction) => KeptAsync(instruction, null, () => AnswerAsync(instruction));

    private async Task<AssistantReply?> AnswerAsync(string instruction)
    {
        if (LooksLikePlanRequest(instruction))
        {
            var (plan, failure) = PlanStudy();
            var route = new AnswerRoute("study-plan", "", Basis: "plan-request");
            return plan is null ? new AssistantReply(failure ?? string.Empty, []) { Route = route }
                : new AssistantReply(string.Empty, [], plan) { Route = route };
        }

        if (DemoMailFileAnswer(instruction) is { } mailFile) return mailFile; // design 61, R3
        var text = await AskAsync(instruction).ConfigureAwait(false);
        // design 06, F6: a question about the group meeting mentions the sample mail that was never confirmed
        var unconfirmed = _demoRawDone.Contains("demo-raw-1") || !instruction.Contains("组会", StringComparison.Ordinal)
            ? []
            : new[] { new UnconfirmedMaterialInfo("demo-raw-1", Localizer.Get("Demo.Raw.Title"), Localizer.Get("Demo.Raw.Kind")) };
        if (unconfirmed.Length > 0) text ??= Localizer.Get("Demo.Raw.Answer");
        // [C09] design 22, R20: the demo shows the chip under its scripted question (the runtime reads any sentence with one future date and time)
        var chip = instruction.Contains("明天下午三点", StringComparison.Ordinal) && instruction.TrimEnd().EndsWith('吗')
            ? new ReplyChip(Localizer.Current == Localizer.English
                ? $"Add to calendar: {WhenText.Date(DateTime.Today.AddDays(1))}, 15:00"   // design 40, 10.1-2: the runtime's wording
                : $"加进日历：{WhenText.Date(DateTime.Today.AddDays(1))} 15:00", "chip:demo")
            : null;
        // the demo has no answer of its own (AskAsync gives none): with a chip the panel shows its own line and the chip under it
        return text is null && chip is null ? null
            : new AssistantReply(text ?? string.Empty, []) { Route = new AnswerRoute("chat", "", Basis: "question"), Unconfirmed = unconfirmed, Chip = chip };
    }

    /// <summary>
    /// [C09] Design 22, R20: the demo has no checked title for its chip, so a press asks for one (T3), as the runtime does; it stages nothing.
    /// </summary>
    public Task<AssistantReply?> PressChipAsync(string actionId, string label) =>
        KeptAsync(label, null, () => Task.FromResult<AssistantReply?>(actionId == "chip:demo"
            ? new AssistantReply("这件事叫什么？", []) { Route = new AnswerRoute("planner", "", Basis: "chip") }
            : null));

    private readonly HashSet<string> _demoRawDone = [];

    public RawMaterialInfo? RawMaterial(string id) => id == "demo-raw-1" && !_demoRawDone.Contains(id)
        ? new RawMaterialInfo(id, Localizer.Get("Demo.Raw.Title"), Localizer.Get("Demo.Raw.Kind"), "demo-mail", DateTime.Today.AddHours(9),
            Localizer.Get("Demo.Raw.Text").Length, Localizer.Get("Demo.Raw.Text"), false)
        : null;

    public Task<string?> RawAccept(string id) => Task.FromResult<string?>(_demoRawDone.Add(id) ? null : Localizer.Get("Raw.Gone"));

    public bool RawDismiss(string id) => _demoRawDone.Add(id);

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
        // a stated day or time ("周三晚上", "tomorrow at 3") is a request for one entry, not a plan; a number on its own
        // ("3 门课", "CAT304") is not a time (R3)
        if (StatedTime.IsMatch(text) || Regex.IsMatch(text, @"\d\s*(?:点|:\d{2}|am|pm)|\d{1,2}\s*月\s*\d{1,2}\s*[日号]|\b\d{1,2}/\d{1,2}\b", RegexOptions.IgnoreCase)) return false;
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
        var today = PlanNow.Date;
        var rules = ReadRules(today);
        var busy = Busy(today);
        var placed = new List<PlanBlock>(keep);
        var missing = new List<PlanShortfall>();

        foreach (var task in PlannedTasks())
        {
            var due = today.AddDays(task.DueInDays);
            // late work may go on any day of the week; other work up to the day before its deadline
            var lastDay = task.DueInDays < 0 ? today.AddDays(_planDays - 1) : due.AddDays(-1);
            if (lastDay < today) lastDay = today;
            if (lastDay > today.AddDays(_planDays - 1)) lastDay = today.AddDays(_planDays - 1);

            var shortMinutes = 0;
            // blocks already written into the calendar count for their task (R6)
            var need = task.Blocks - placed.Count(b => b.TaskKey == task.Key) - _planWritten.Count(b => b.TaskKey == task.Key);
            for (var k = 0; k < need; k++)
            {
                var spot = FindSpot(task, today, lastDay, placed, busy, avoid, rules);
                if (spot is not { } found)
                {
                    shortMinutes += task.Minutes;
                    continue;
                }

                var end = found.Start + TimeSpan.FromMinutes(task.Minutes);
                // a block's key is its day, time and task: the same block keeps its key after a replan
                var key = string.Create(CultureInfo.InvariantCulture, $"{found.Date:yyyyMMdd}-{found.Start:hhmm}-{end:hhmm}-{task.Key}");
                placed.Add(new PlanBlock(key, task.Key, found.Date, found.Start, end));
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

    // R13, R14: due within two weeks; late work up to 7 days (after the work on time); exams not once they are past
    private IEnumerable<DemoPlanTask> PlannedTasks() =>
        _planTasks.Where(t => t.DueInDays <= PlanLookAhead && t.DueInDays >= -7 && !(t.DueInDays < 0 && IsExam(t)))
            .OrderBy(t => t.DueInDays < 0 ? 1 : 0).ThenBy(t => t.DueInDays);

    private static bool IsExam(DemoPlanTask task) => (task.Blocks, task.Minutes) == (3, 90);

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
                Chosen = (!staged || !_planLeftOut.Contains(b.Key)) && !_planDropped.ContainsKey(b.TaskKey),
                Off = _planDropped.ContainsKey(b.TaskKey),
                Title = _planDropped.TryGetValue(b.TaskKey, out var gone) ? Localizer.Get(gone) : null,
            })
            .ToList();
        var tasks = PlannedTasks()
            .Select(t => new PlanTask(t.Key, Localizer.Get(t.TitleKey), today.AddDays(t.DueInDays),
                (t.Blocks, t.Minutes) switch { (3, 90) => "exam", (2, 90) => "work", _ => "other" }, t.Blocks, t.Minutes,
                t.DueInDays < 0 ? -t.DueInDays : null) { Materials = DemoMaterials(t.Key) })
            .ToList();
        var shortfalls = missing.Select(m => m with { Title = Localizer.Get(_planTasks.FirstOrDefault(t => t.Key == m.TaskKey)?.TitleKey ?? m.Title) }).ToList();

        // nothing to place and nothing missing, because the calendar already holds every task's time: "already planned"
        PlanCovered? covered = null;
        if (!staged && blocks.Count == 0 && shortfalls.Count == 0 && tasks.Count > 0)
        {
            var coming = _planWritten.Where(b => b.Date.Date + b.Start > PlanNow).OrderBy(b => b.Date).ThenBy(b => b.Start).ToList();
            covered = new PlanCovered(tasks.Select(t => t.Title).ToList(), coming.Count,
                coming.Count == 0 ? null : coming[0].Date.Date + coming[0].Start);
        }

        return new StudyPlanSnapshot(today, _planDays, PlanNow, PlanEarliest, PlanLatest, tasks, checkedBlocks, busy,
            rules.Excluded, shortfalls, rules.Applied, rules.Unread, staged ? PlanReference : null, _subjectColors.ToList())
        {
            DraftedOn = staged ? _planDraftedOn ?? today : null,
            Passed = staged ? _planPassed : 0,
            Covered = covered,
            PastExams = _planTasks.Where(t => t.DueInDays is < 0 and >= -7 && IsExam(t)).Select(t => Localizer.Get(t.TitleKey)).ToList(),
            TooLate = _planTasks.Count(t => t.DueInDays < -7),
        };
    }

    private List<PlanBusy> Busy(DateTime today)
    {
        var busy = new List<PlanBusy>();
        foreach (var entry in CalendarEntries(today, today.AddDays(_planDays - 1)))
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
                for (var i = 0; i < _planDays; i++)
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
