using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The study plan (proposal UC09; design 02) on the real runtime. The draft is the one pending proposal tagged
/// <see cref="StudyPlanner.Tag"/>, and its state (blocks left out or moved away) is on that proposal. Core counts
/// everything once (<see cref="StudyPlanner.Review"/>); this bridge only turns it into the interface's records. A
/// block's key is its day, time and task, so it stays the same however often the proposal is read. Subject colours
/// and how calendar entries look are kept in the settings on this computer.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private readonly object _planSettingsLock = new();

    /// <summary>The time a plan is made, read and confirmed at; a check sets it (--check-en-cards makes plans at fixed times of the day).</summary>
    internal Func<DateTime> PlanClock { get; set; } = () => DateTime.Now;

    // ---------- the draft ----------

    public StudyPlanSnapshot? StudyPlanDraft()
    {
        var review = _rt.ReviewStudyPlanAsync(PlanClock()).GetAwaiter().GetResult();
        return review is null ? null : SnapshotOf(review);
    }

    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudy()
    {
        try
        {
            var answer = _rt.PlanStudyAsync(PlanClock()).GetAwaiter().GetResult();
            var plan = SnapshotOf(answer);
            if (plan is null) return (null, Localizer.Get("Plan.Gone"));
            // the entry button says a top-up or a kept draft in the page's notice line; a withdrawn draft first
            var notice = answer.Outcome is PlanOutcome.ToppedUp or PlanOutcome.Kept ? answer.Sentence
                : answer.ExpiredNote;
            return (notice is null ? plan : plan with { Notice = notice }, null);
        }
        catch (Exception ex)
        {
            Note("plan", ex.GetType().Name);
            return (null, Localizer.Get("Plan.Error.Unsupported"));
        }
    }

    /// <summary>「重新排」 (keep null) or 「给取消的换个时间」: which blocks were left out is read from the proposal itself.</summary>
    public (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep)
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return (null, Localizer.Get("Plan.Gone"));
        try
        {
            var answer = _rt.ReplanStudyAsync(proposal.Id, PlanClock(), moveRemoved: keep is not null).GetAwaiter().GetResult();
            var plan = SnapshotOf(answer);
            if (plan is null) return (null, Localizer.Get("Plan.Gone"));
            return (answer.Outcome == PlanOutcome.Kept ? plan with { Notice = answer.Sentence } : plan, null);
        }
        catch (Exception ex)
        {
            Note("plan", ex.GetType().Name);
            return (null, Localizer.Get("Plan.Error.Unsupported"));
        }
    }

    /// <summary>Design 47, 3-4 R1: 7 or 14 days. A waiting draft is planned again in full; what came out is remembered for later plans.</summary>
    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudyFor(int days)
    {
        try
        {
            var answer = _rt.PendingStudyPlan() is { } proposal
                ? _rt.ReplanStudyAsync(proposal.Id, DateTime.Now, moveRemoved: false, days: days).GetAwaiter().GetResult()
                : _rt.PlanStudyAsync(DateTime.Now, days: days).GetAwaiter().GetResult();
            var plan = SnapshotOf(answer);
            if (plan is null) return (null, Localizer.Get("Plan.Gone"));
            if (answer.Outcome == PlanOutcome.Kept) return (plan with { Notice = answer.Sentence }, null);
            if (SaveSettings(s => s with { StudyPlanDays = days }) is { } unsaved) Note("plan", unsaved);
            return (answer.ExpiredNote is { } note ? plan with { Notice = note } : plan, null);
        }
        catch (Exception ex)
        {
            Note("plan", ex.GetType().Name);
            return (null, Localizer.Get("Plan.Error.Unsupported"));
        }
    }

    /// <summary>A click on a block: left out or taken back on the proposal itself (R8); the change number is looked up by the key each time.</summary>
    public string? SetStudyPlanChoice(string reference, string blockKey, bool chosen)
    {
        if (_rt.PendingStudyPlan() is not { } proposal || proposal.Id != reference) return Localizer.Get("Plan.Gone");
        var change = Changes(proposal, [blockKey]).FirstOrDefault(-1);
        if (change < 0) return Localizer.Get("Plan.Gone");
        var result = _rt.SetStudyPlanBlock(proposal.Id, change, leftOut: !chosen);
        return result.Ok ? null : result.Content;
    }

    public string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen) => ConfirmStudyPlanBlocks(chosen).Failure;

    /// <summary>Writes the live blocks among <paramref name="chosen"/> and says which were written (R7).</summary>
    public (IReadOnlyList<string> Written, string? Failure) ConfirmStudyPlanBlocks(IReadOnlyCollection<string> chosen)
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return ([], Localizer.Get("Plan.Gone"));
        var keys = KeysOf(proposal);
        var only = Changes(proposal, chosen);
        var (result, written) = _rt.ConfirmStudyPlanAsync(proposal.Id, PlanClock(), only).GetAwaiter().GetResult();
        if (!result.Ok) return ([], result.Content);
        return (written.Where(keys.ContainsKey).Select(i => keys[i]).ToList(), null);
    }

    public string? DiscardStudyPlan()
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return Localizer.Get("Plan.Gone");
        var result = _rt.DiscardStudyPlan(proposal.Id);
        return result.Ok ? null : result.Content;
    }

    public string? TakeStudyPlanNotice() => _rt.TakeStudyPlanNotice();

    // ---------- what the student chose, kept on this computer ----------

    public string StudyPlanBusyLook() => PlanBusyLook.Of(Settings().StudyPlanLook).Key;

    public string? SetStudyPlanBusyLook(string look) =>
        PlanBusyLook.All.All(l => l.Key != look)
            ? Localizer.Get("Plan.Error.Unsupported")
            : SaveSettings(s => s with { StudyPlanLook = look });

    // line 1294: a subject kept as the guess for a title like 「考试：Quiz 2」 holds the program's fixed words; it is shown like
    // the titles it is matched against, or the colour would be lost when the language is switched
    public IReadOnlyList<SubjectColor> SubjectColors() =>
        (Settings().StudyPlanColors ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Subject) && c.Hue is >= 1 and <= PlanColors.Count)
            .Select(c => new SubjectColor(StoredTitles.Show(c.Subject.Trim()), c.Hue))
            .ToList();

    public string? SetSubjectColor(string subject, int? hue, string? previous = null)
    {
        var name = subject.Trim();
        if (name.Length == 0 || hue is < 1 or > PlanColors.Count) return Localizer.Get("Plan.Color.NoSubject");
        // compared as shown (line 1294): 「考试：Quiz 2」 saved in Chinese is the same subject as "Exam: Quiz 2" in English
        bool Same(string a, string? b) =>
            b is not null && string.Equals(StoredTitles.Show(a.Trim()), StoredTitles.Show(b.Trim()), StringComparison.OrdinalIgnoreCase);

        return SaveSettings(s =>
        {
            // a renamed subject replaces its old choice instead of standing beside it
            var colors = (s.StudyPlanColors ?? []).Where(c => !Same(c.Subject, name) && !Same(c.Subject, previous)).ToList();
            if (hue is { } chosen) colors.Add(new PlanSubjectColor(name, chosen));
            return s with { StudyPlanColors = colors };
        });
    }

    // ---------- the inbox and the assistant ----------

    /// <summary>The inbox row for the waiting draft: one row for the whole week, drawn from the plan.</summary>
    private CardItem? PlanRow()
    {
        if (StudyPlanDraft() is not { } plan) return null;
        return new CardItem(StudyPlanText.InboxTitle(plan), StudyPlanText.InboxFacts(plan), tag: Localizer.Get("Plan.Inbox.Tag"))
        {
            Ref = plan.Reference,
            Plan = plan,
        };
    }

    private bool IsStudyPlan(CardItem item) => item.Ref is { } id && id == _rt.PendingStudyPlan()?.Id;

    // ---------- the picture of a draft: a translation of what Core counted, nothing worked out here ----------

    /// <summary>The picture behind a runtime answer: the waiting draft as reviewed, or the week that was not staged.</summary>
    private StudyPlanSnapshot? SnapshotOf(StudyPlanAnswer answer)
    {
        if (answer.ProposalId is { } id && _rt.Gate.Get(id) is { Status: ProposalStatus.Pending })
            return answer.Review is { } review && review.ProposalId == id ? SnapshotOf(review) : StudyPlanDraft();
        return answer.Draft is { } draft ? SnapshotOf(draft, answer.Outcome) : null;
    }

    /// <summary>A waiting draft (Core's review): its blocks (moved-away ones are not shown, left-out ones are not chosen), the tasks, the calendar.</summary>
    private StudyPlanSnapshot SnapshotOf(PlanReview review)
    {
        var tasks = review.Work.Select(TaskOf).ToList();
        var known = tasks.Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
        var blocks = review.Blocks
            .Where(b => b.Issue == BlockIssue.Off || known.Contains(TaskKey(b.Block.TaskId)))
            .Select(b => new PlanBlock(KeyOf(b.Block), TaskKey(b.Block.TaskId), ToDate(b.Block.Date), b.Block.Start, b.Block.End,
                b.Issue == BlockIssue.Calendar ? b.IssueText ?? string.Empty : null, !b.LeftOut && b.Issue != BlockIssue.Off,
                // design 02, F2-1: against the guidance or after the deadline, as the review found now
                b.Issue == BlockIssue.Guidance ? PlanIssues.Guidance : b.Issue == BlockIssue.AfterDue ? PlanIssues.AfterDue : null)
            {
                Off = b.Issue == BlockIssue.Off, // design 47, 3-4 R7
                Title = StudyPlanner.TaskNameIn(b.Block.Title),
            })
            .ToList();
        return WithMaterials(Picture(review.Now, review.Days, review.Preferences, tasks, blocks, review.Busy, review.Unplaced, review.ProposalId) with
        {
            DraftedOn = ToDate(review.Drafted),
            Passed = review.Passed,
            PastExams = review.PastExams.Select(t => t.Title).ToList(),
            TooLate = review.TooLate,
            MoreFits = review.MoreFits,
        });
    }

    /// <summary>A week that was not staged (no task, already planned, not one block fitted).</summary>
    private StudyPlanSnapshot SnapshotOf(StudyPlanDraft draft, PlanOutcome outcome)
    {
        var now = PlanClock();
        var picture = Picture(now, draft.Days, draft.Preferences, draft.Work.Select(TaskOf).ToList(), [], draft.Busy, draft.Unplaced, null) with
        {
            PastExams = draft.PastExams.Select(t => t.Title).ToList(),
            TooLate = draft.TooLate,
        };
        if (outcome != PlanOutcome.Covered) return WithMaterials(picture);
        var coming = draft.Work.SelectMany(w => w.Coming).Select(StartOf).Where(s => s is not null).Select(s => s!.Value).ToList();
        return WithMaterials(picture with
        {
            Covered = new PlanCovered(draft.Work.Select(w => w.Task.Title).ToList(), coming.Count, coming.Count == 0 ? null : coming.Min()),
        });
    }

    // ---------- design 31, part B: the materials that go with the plan's tasks, worked out each time (R22) ----------

    /// <summary>R17 and R22: the materials that can be suggested and the questions by page, each read once; none when they cannot be read.</summary>
    private (IReadOnlyList<MaterialFile> Materials, IReadOnlyList<AskedPage> Asked) MaterialsNow()
    {
        try
        {
            var materials = _rt.SuggestableMaterials();
            return materials.Count == 0 ? ([], []) : (materials, _rt.Study.AskedPages());
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[materials] not read: {ex.Message}");
            return ([], []);
        }
    }

    private static PlanMaterial PlanMaterialOf(MaterialSuggestion suggestion) =>
        new(suggestion.DocumentId.ToString(CultureInfo.InvariantCulture), suggestion.Name, suggestion.Page, suggestion.Asked);

    /// <summary>Every picture of a plan passes here (TaskOf and Picture are static): each task gets its suggestions (R18–R21).</summary>
    private StudyPlanSnapshot WithMaterials(StudyPlanSnapshot plan)
    {
        if (plan.Tasks.Count == 0) return Shown(plan);
        var (materials, asked) = MaterialsNow();
        if (materials.Count == 0) return Shown(plan);
        // the suggestions are found from the stored titles; Shown changes only what the page shows
        return Shown(plan with
        {
            Tasks = plan.Tasks.Select(t => t with { Materials = StudyMaterials.For(t.Title, materials, asked).Select(PlanMaterialOf).ToList() }).ToList(),
        });
    }

    /// <summary>
    /// Fable 12-19 (pending list line 1294): the titles on the plan page as the window shows them now (the tasks, the calendar
    /// behind the week and the entry a block overlaps, what did not fit, past exams, what is already covered); the stored titles
    /// are not changed.
    /// </summary>
    private static StudyPlanSnapshot Shown(StudyPlanSnapshot plan) => plan with
    {
        Tasks = plan.Tasks.Select(t => t with { Title = StoredTitles.Show(t.Title) }).ToList(),
        Blocks = plan.Blocks.Select(b => b.ConflictWith is { } crossed ? b with { ConflictWith = StoredTitles.Show(crossed) } : b).ToList(),
        Busy = plan.Busy.Select(b => b with { Title = StoredTitles.Show(b.Title) }).ToList(),
        Unplaced = plan.Unplaced.Select(u => u with { Title = StoredTitles.Show(u.Title) }).ToList(),
        PastExams = plan.PastExams?.Select(StoredTitles.Show).ToList(),
        Covered = plan.Covered is { } covered ? covered with { Tasks = covered.Tasks.Select(StoredTitles.Show).ToList() } : null,
    };

    /// <summary>R23: that day's study-plan blocks in the calendar and their suggestions, keyed entry:{id}; no plan block, no read.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<PlanMaterial>> StudyMaterialsFor(DateTime day)
    {
        var found = new Dictionary<string, IReadOnlyList<PlanMaterial>>(StringComparer.Ordinal);
        try
        {
            var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var blocks = _rt.Schedule.ListRangeAsync(date, date).GetAwaiter().GetResult().Where(b => StudyPlanner.IsStudyTitle(b.Title)).ToList();
            if (blocks.Count == 0) return found;
            var (materials, asked) = MaterialsNow();
            if (materials.Count == 0) return found;
            foreach (var block in blocks)
            {
                var suggestions = StudyMaterials.For(block.Title, materials, asked);
                if (suggestions.Count > 0) found[$"{CalendarItemView.Entry}:{block.Id}"] = suggestions.Select(PlanMaterialOf).ToList();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[materials] not shown for the day: {ex.Message}");
        }

        return found;
    }

    private static StudyPlanSnapshot Picture(DateTime now, int days, PlanPreferences preferences, IReadOnlyList<PlanTask> tasks,
        IReadOnlyList<PlanBlock> blocks, IReadOnlyList<ScheduleBlock> calendar, IReadOnlyList<UnplacedWork> unplaced, string? reference)
    {
        var today = now.Date;
        var first = DateOnly.FromDateTime(today);
        var busy = new List<PlanBusy>();
        foreach (var entry in calendar)
        {
            if (!DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                || day < first || day > first.AddDays(days - 1)) continue;
            // an entry with no clock time (the portal's all-day deadline) takes no time and is not drawn
            if (ParseClock(entry.Start) is not { } start || ParseClock(entry.End) is not { } end || end <= start) continue;
            busy.Add(new PlanBusy(ToDate(day), start, end, entry.Title) { Waiting = entry.Id == 0 }); // R35: id 0 = still waiting
        }

        var excluded = new List<PlanExcluded>();
        for (var i = 0; i < days; i++)
        {
            var date = today.AddDays(i);
            excluded.AddRange(preferences.Excluded.Where(x => x.Day == date.DayOfWeek)
                .Select(x => new PlanExcluded(date, x.From, x.To, x.Reason)));
        }

        var shortfalls = unplaced.Select(u => new PlanShortfall(TaskKey(u.TaskId), u.Title, ToDate(u.Due), u.MinutesLeft) { Reason = u.Reason, Line = u.Line }).ToList();
        return new StudyPlanSnapshot(today, days, now, preferences.Earliest, preferences.Latest, tasks,
            blocks.OrderBy(b => b.Date).ThenBy(b => b.Start).ToList(), busy, excluded, shortfalls,
            preferences.AppliedLines, preferences.Unread, reference, null)
        {
            OneDay = preferences.OneDay,
            DailyMinutes = preferences.MaxMinutesPerDay,
            EarliestLine = preferences.EarliestLine,
            LatestLine = preferences.LatestLine,
        };
    }

    private static PlanTask TaskOf(PlanWork work)
    {
        // design 02, F2-4: what the calendar already holds for it, split into past and still to come
        var coming = work.Coming.Sum(b => TimeSpan.TryParse(b.End, CultureInfo.InvariantCulture, out var e) && TimeSpan.TryParse(b.Start, CultureInfo.InvariantCulture, out var s) && e > s
            ? (int)(e - s).TotalMinutes : 0);
        return new(TaskKey(work.Task.Id), work.Task.Title, ToDate(work.Day),
            work.Kind switch { PlanKind.Exam => "exam", PlanKind.Work => "work", _ => "other" },
            work.Blocks, work.BlockMinutes, work.DaysLate)
        {
            ComingMinutes = Math.Min(coming, work.HaveMinutes),
            PastMinutes = Math.Max(0, work.HaveMinutes - coming),
        };
    }

    private static DateTime? StartOf(ScheduleBlock entry) =>
        DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
        && ParseClock(entry.Start) is { } start
            ? ToDate(day) + start
            : null;

    /// <summary>A block's key: its day, time and task (the same however often the proposal is read).</summary>
    private static string KeyOf(PlannedBlock block) =>
        string.Create(CultureInfo.InvariantCulture, $"{block.Date:yyyyMMdd}-{block.Start:hhmm}-{block.End:hhmm}-{block.TaskId}");

    /// <summary>The change number of each shown block (moved-away ones are not shown), by key.</summary>
    private static Dictionary<int, string> KeysOf(Proposal proposal)
    {
        var map = new Dictionary<int, string>();
        var blocks = StudyPlanner.BlocksOf(proposal);
        for (var i = 0; i < blocks.Count; i++)
            if (blocks[i] is { MovedAway: false } b) map[i] = KeyOf(b.Block);
        return map;
    }

    /// <summary>The change numbers of the blocks with these keys.</summary>
    private static List<int> Changes(Proposal proposal, IReadOnlyCollection<string> keys) =>
        KeysOf(proposal).Where(x => keys.Contains(x.Value)).Select(x => x.Key).ToList();

    private static string TaskKey(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static DateTime ToDate(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    private static TimeSpan? ParseClock(string text) =>
        TimeSpan.TryParseExact(text.Trim(), [@"h\:mm", @"hh\:mm"], CultureInfo.InvariantCulture, out var time) ? time : null;

    // ---------- settings ----------

    private AppSettings Settings() => SettingsStore.Load(_rt.SettingsPath);

    /// <summary>Read, change and write the settings file in one step (other parts of the app write it too).</summary>
    private string? SaveSettings(Func<AppSettings, AppSettings> change)
    {
        try
        {
            lock (_planSettingsLock)
                SettingsStore.Save(_rt.SettingsPath, change(SettingsStore.Load(_rt.SettingsPath)));
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }
}
