using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The study plan (proposal UC09) on the real runtime. The draft is the one pending proposal tagged
/// <see cref="StudyPlanner.Tag"/>; the page is drawn from it with the tasks, the calendar and the
/// guidance as they are now. A block's key is its day, time and task, so it stays the same however
/// often the proposal is read. What the student chooses (blocks left out, subject colours, how
/// calendar entries look) is kept in the settings on this computer, not in the database.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private const int PlanDays = 7;
    private readonly object _planSettingsLock = new();

    // ---------- the draft ----------

    public StudyPlanSnapshot? StudyPlanDraft() =>
        _rt.PendingStudyPlan() is { } proposal ? PlanOf(proposal.Id, StudyPlanner.BlocksOf(proposal), DateTime.Now) : null;

    public (StudyPlanSnapshot? Plan, string? Failure) PlanStudy()
    {
        try
        {
            var answer = _rt.PlanStudyAsync(DateTime.Now).GetAwaiter().GetResult();
            return PlanOf(answer) is { } plan ? (plan, null) : (null, Localizer.Get("Plan.Gone"));
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public (StudyPlanSnapshot? Plan, string? Failure) ReplanStudy(IReadOnlyCollection<string>? keep)
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return (null, Localizer.Get("Plan.Gone"));
        var kept = keep is null ? null : Changes(StudyPlanner.BlocksOf(proposal), keep);
        try
        {
            var answer = _rt.ReplanStudyAsync(proposal.Id, DateTime.Now, kept).GetAwaiter().GetResult();
            ForgetLeftOut(); // a new draft: every block in it starts chosen
            return PlanOf(answer) is { } plan ? (plan, null) : (null, Localizer.Get("Plan.Gone"));
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public string? SetStudyPlanChoice(string reference, string blockKey, bool chosen)
    {
        if (_rt.PendingStudyPlan() is not { } proposal || proposal.Id != reference
            || StudyPlanner.BlocksOf(proposal).All(b => b is null || KeyOf(b) != blockKey))
            return Localizer.Get("Plan.Gone");

        return SaveSettings(s =>
        {
            var left = s.StudyPlanLeftOut is { } kept && kept.ProposalId == reference ? kept.Blocks.ToList() : [];
            left.Remove(blockKey);
            if (!chosen) left.Add(blockKey);
            return s with { StudyPlanLeftOut = left.Count == 0 ? null : new PlanLeftOut(reference, left) };
        });
    }

    public string? ConfirmStudyPlan(IReadOnlyCollection<string> chosen)
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return Localizer.Get("Plan.Gone");
        var now = DateTime.Now;
        var blocks = StudyPlanner.BlocksOf(proposal);
        var plan = PlanOf(proposal.Id, blocks, now);

        // only what is asked for, still chosen with the draft and not over yet; nothing on top of a calendar entry
        var writing = plan.Blocks.Where(b => chosen.Contains(b.Key) && b.Chosen && b.Date.Date + b.End > now).ToList();
        if (writing.Count == 0 || writing.Any(b => b.ConflictWith is not null)) return Localizer.Get("Plan.CannotConfirm");

        var result = _rt.ConfirmStudyPlan(proposal.Id, Changes(blocks, writing.Select(b => b.Key).ToList()));
        if (!result.Ok) return result.Content;
        ForgetLeftOut();
        return null;
    }

    public string? DiscardStudyPlan()
    {
        if (_rt.PendingStudyPlan() is not { } proposal) return Localizer.Get("Plan.Gone");
        var result = _rt.DiscardStudyPlan(proposal.Id);
        if (!result.Ok) return result.Content;
        ForgetLeftOut();
        return null;
    }

    // ---------- what the student chose, kept on this computer ----------

    public string StudyPlanBusyLook() => PlanBusyLook.Of(Settings().StudyPlanLook).Key;

    public string? SetStudyPlanBusyLook(string look) =>
        PlanBusyLook.All.All(l => l.Key != look)
            ? Localizer.Get("Plan.Error.Unsupported")
            : SaveSettings(s => s with { StudyPlanLook = look });

    public IReadOnlyList<SubjectColor> SubjectColors() =>
        (Settings().StudyPlanColors ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Subject) && c.Hue is >= 1 and <= PlanColors.Count)
            .Select(c => new SubjectColor(c.Subject.Trim(), c.Hue))
            .ToList();

    public string? SetSubjectColor(string subject, int? hue, string? previous = null)
    {
        var name = subject.Trim();
        if (name.Length == 0 || hue is < 1 or > PlanColors.Count) return Localizer.Get("Plan.Color.NoSubject");
        bool Same(string a, string? b) => b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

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

    /// <summary>The draft behind a runtime answer: the staged one, or the empty week when nothing could be staged.</summary>
    private StudyPlanSnapshot? PlanOf(StudyPlanAnswer answer)
    {
        if (answer.ProposalId is { } id)
            return _rt.Gate.Get(id) is { Status: ProposalStatus.Pending } proposal
                ? PlanOf(proposal.Id, StudyPlanner.BlocksOf(proposal), DateTime.Now)
                : null;
        return answer.Draft is null ? null : PlanOf(null, [], DateTime.Now);
    }

    // ---------- the picture of a draft ----------

    /// <summary>
    /// The plan page's picture of a draft: its blocks (those whose task is still open with a deadline,
    /// from today on), the calendar as it is now, the guidance as it reads now, and what still has no time.
    /// </summary>
    private StudyPlanSnapshot PlanOf(string? reference, IReadOnlyList<PlannedBlock?> proposed, DateTime now)
    {
        var today = now.Date;
        var first = DateOnly.FromDateTime(today);
        var last = first.AddDays(PlanDays - 1);
        var tasks = _rt.Tasks.ListAsync().GetAwaiter().GetResult();
        // from a few weeks back, as the planner reads it: earlier study blocks count for their task
        var calendar = _rt.Schedule.ListRangeAsync(IsoDay(first.AddDays(-StudyPlanner.HistoryDays)), IsoDay(last))
            .GetAwaiter().GetResult();
        var preferences = StudyPlanner.ReadPreferences(_rt.StudyGuidance());
        var leftOut = reference is null ? [] : LeftOut(reference);

        var open = tasks.Where(t => !t.Done && StudyPlanner.DueDay(t) is not null).ToDictionary(t => t.Id);
        var blocks = proposed.OfType<PlannedBlock>()
            .Where(b => open.ContainsKey(b.TaskId) && b.Date >= first && b.Date <= last)
            .ToList();

        var busy = new List<PlanBusy>();
        foreach (var entry in calendar)
        {
            if (!DateOnly.TryParseExact(entry.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                || day < first || day > last) continue;
            if (ParseClock(entry.Start) is not { } start || ParseClock(entry.End) is not { } end || end <= start) continue;
            busy.Add(new PlanBusy(ToDate(day), start, end, entry.Title));
        }

        var planBlocks = blocks
            .Select(b => new PlanBlock(KeyOf(b), TaskKey(b.TaskId), ToDate(b.Date), b.Start, b.End,
                busy.FirstOrDefault(x => x.Date == ToDate(b.Date) && x.Start < b.End && b.Start < x.End)?.Title,
                !leftOut.Contains(KeyOf(b))))
            .OrderBy(b => b.Date).ThenBy(b => b.Start)
            .ToList();

        // the tasks it is for: the ones a plan covers now, and any a block still belongs to; by deadline
        var planTasks = StudyPlanner.Planned(tasks, first)
            .Concat(blocks.Select(b => open[b.TaskId]))
            .DistinctBy(t => t.Id)
            .OrderBy(t => StudyPlanner.DueDay(t)).ThenBy(t => t.Id)
            .Select(t => new PlanTask(TaskKey(t.Id), t.Title, ToDate(StudyPlanner.DueDay(t)!.Value)))
            .ToList();

        var unplaced = StudyPlanner.Shortfall(now, tasks, calendar, blocks, PlanDays)
            .Select(u => new PlanShortfall(TaskKey(u.TaskId), u.Title, ToDate(u.Due), u.MinutesLeft))
            .ToList();

        var excluded = new List<PlanExcluded>();
        for (var i = 0; i < PlanDays; i++)
        {
            var date = today.AddDays(i);
            excluded.AddRange(preferences.Excluded.Where(x => x.Day == date.DayOfWeek)
                .Select(x => new PlanExcluded(date, x.From, x.To, x.Reason)));
        }

        return new StudyPlanSnapshot(today, PlanDays, now, preferences.Earliest, preferences.Latest, planTasks, planBlocks,
            busy, excluded, unplaced, preferences.AppliedLines, preferences.Unread, reference, SubjectColors());
    }

    /// <summary>A block's key: its day, time and task (the same however often the proposal is read).</summary>
    private static string KeyOf(PlannedBlock block) =>
        string.Create(CultureInfo.InvariantCulture, $"{block.Date:yyyyMMdd}-{block.Start:hhmm}-{block.End:hhmm}-{block.TaskId}");

    /// <summary>The change numbers of the blocks with these keys.</summary>
    private static List<int> Changes(IReadOnlyList<PlannedBlock?> blocks, IReadOnlyCollection<string> keys) =>
        blocks.Select((block, index) => (block, index))
            .Where(x => x.block is not null && keys.Contains(KeyOf(x.block)))
            .Select(x => x.index)
            .ToList();

    private static string TaskKey(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static DateTime ToDate(DateOnly day) => day.ToDateTime(TimeOnly.MinValue);

    private static string IsoDay(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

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
            return ex.Message;
        }
    }

    private HashSet<string> LeftOut(string reference) =>
        Settings().StudyPlanLeftOut is { } left && left.ProposalId == reference
            ? left.Blocks.ToHashSet(StringComparer.Ordinal)
            : [];

    private void ForgetLeftOut() => SaveSettings(s => s.StudyPlanLeftOut is null ? s : s with { StudyPlanLeftOut = null });
}
