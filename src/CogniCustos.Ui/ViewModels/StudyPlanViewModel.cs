using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The study plan page (proposal UC09; plan section 十.1): a week of suggested study time drawn on
/// a time grid, a calendar sub-state ("plan mode") with the navigation still on the calendar.
/// The draft is one pending proposal; this page is its editor. Clicking a block leaves it out
/// (the data source keeps that choice with the draft), "plan again" replaces the draft, and only
/// "confirm" writes into the calendar (through the data source and its approval gate).
/// </summary>
public sealed partial class StudyPlanViewModel : ObservableObject
{
    /// <summary>Below this column width the blocks drop the tick and the time line (assistant open).</summary>
    public const double CompactColumnBelow = 120;

    /// <summary>An hour is never drawn smaller than this; the grid scrolls instead.</summary>
    public const double MinHourHeight = 26;

    public const double ColumnGap = 6;

    /// <summary>The grid always shows at least these hours.</summary>
    public const int ShownFrom = 9;
    public const int ShownTo = 21;

    /// <summary>A guidance gap this long gets the word "no study" written in it.</summary>
    public static readonly TimeSpan LabelledWash = TimeSpan.FromHours(2);

    /// <summary>The tightest legend: see <see cref="LegendLevel"/>.</summary>
    public const int TightestLegend = 3;

    private readonly IShellDataSource _source;
    private StudyPlanSnapshot? _plan;
    private bool _isOpen;
    private bool _discardArmed;
    private bool _compact;
    private int _legendLevel;
    private double _hourHeight = 32;
    private double _gridHeight;
    private double _viewportHeight;
    private int _firstHour = ShownFrom;
    private int _lastHour = ShownTo;
    private string _message = string.Empty;
    private bool _messageIsNotice;

    public StudyPlanViewModel(IShellDataSource source)
    {
        _source = source;
        BackCommand = new RelayCommand(Close);
        DiscardCommand = new RelayCommand(Discard);
        ReplanCommand = new RelayCommand(Replan);
        ConfirmCommand = new RelayCommand(() => Confirm(), () => CanConfirm);
        GuidanceCommand = new RelayCommand(() => GuidanceRequested?.Invoke());
        GoTasksCommand = new RelayCommand(() => TasksRequested?.Invoke());
        GoCalendarCommand = new RelayCommand(() =>
        {
            var next = _plan?.Covered?.Next;
            Close();
            CalendarRequested?.Invoke(next);
        });
        Colors = new PlanColorEditor(ApplyColor);
        Looks = new PlanLookPicker(ApplyLook);
        Days7 = new PlanDaysOption(WeekDays, PickDays);
        Days14 = new PlanDaysOption(2 * WeekDays, PickDays);
        Week1 = new PlanWeekTab(0, ShowWeek);
        Week2 = new PlanWeekTab(1, ShowWeek);
        OpenLooksCommand = new RelayCommand(() =>
        {
            if (Looks.IsOpen)
            {
                Looks.Close();
                return;
            }

            Colors.Close();
            MaterialsOpen = false;
            Looks.Open(BusyLook.Key);
        });
    }

    /// <summary>A draft was staged, replaced, written or dropped: the inbox and the calendar re-read.</summary>
    public event Action? Changed;

    /// <summary>A block was left out or taken back, or a colour changed: the inbox card re-reads.</summary>
    public event Action? ChoiceChanged;

    /// <summary>The chosen blocks are in the calendar now: the first day and how many.</summary>
    public event Action<DateTime, int>? Written;

    /// <summary>The draft that was written last: what 「撤销」 beside it takes back (design 48, 4-3).</summary>
    public string? WrittenReference { get; private set; }

    /// <summary>"Edit guidance": the AI notes page with its guidance box open.</summary>
    public event Action? GuidanceRequested;

    /// <summary>The empty state's "go to tasks".</summary>
    public event Action? TasksRequested;

    /// <summary>"去日历" on the already-planned card: the month, on the day of the next study entry (null: today).</summary>
    public event Action<DateTime?>? CalendarRequested;

    /// <summary>A new draft is on screen: the view scrolls the hours to <see cref="ScrollTargetY"/>.</summary>
    public event Action? ScrollToPlannedHours;

    public RelayCommand BackCommand { get; }
    public RelayCommand DiscardCommand { get; }
    public RelayCommand ReplanCommand { get; }
    public RelayCommand ConfirmCommand { get; }
    public RelayCommand GuidanceCommand { get; }
    public RelayCommand GoTasksCommand { get; }
    public RelayCommand GoCalendarCommand { get; }

    /// <summary>The colour panel a legend chip opens (a subject's colour is kept for later plans).</summary>
    public PlanColorEditor Colors { get; }

    /// <summary>The panel that picks how calendar entries are drawn here (grey, navy).</summary>
    public PlanLookPicker Looks { get; }

    /// <summary>The legend's first chip: open (or close) the look panel.</summary>
    public RelayCommand OpenLooksCommand { get; }

    // ---------- opening and closing ----------

    /// <summary>Plan mode is on: the calendar page shows this page instead of the month.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>The draft on screen (null before the first open).</summary>
    public StudyPlanSnapshot? Plan => _plan;

    /// <summary>
    /// An entry point asked for a plan: the source drafts one and stages it, or hands back the one
    /// already waiting. Null when the page opened, else the reason it could not.
    /// </summary>
    public string? Start()
    {
        (StudyPlanSnapshot? Plan, string? Failure) result;
        try
        {
            result = _source.PlanStudy();
        }
        catch (Exception ex)
        {
            result = (null, Localizer.Reason(ex));
        }

        if (result.Plan is null) return result.Failure ?? Localizer.Get("Plan.Error.Unsupported");
        Show(result.Plan);
        IsOpen = true;
        if (result.Plan.IsStaged) Changed?.Invoke();
        return null;
    }

    /// <summary>Open the waiting draft (banner, inbox card, assistant). False when there is none any more.</summary>
    public bool Open()
    {
        if (ReadDraft() is not { } draft) return false;
        Show(draft);
        IsOpen = true;
        return true;
    }

    /// <summary>Back to the month; the draft stays where it is (in the inbox).</summary>
    public void Close()
    {
        Disarm();
        Message = string.Empty;
        Colors.Close();
        Looks.Close();
        MaterialsOpen = false;
        IsOpen = false;
    }

    /// <summary>The draft was decided elsewhere (ignored in the inbox): nothing of it stays here.</summary>
    public void Forget()
    {
        Close();
        _plan = null;
        Rebuild();
    }

    /// <summary>
    /// The inbox card's "confirm": written straight away unless a chosen block now overlaps the
    /// calendar (or none is chosen). Then nothing is written and Written is false with no failure:
    /// the caller opens the page on the problem.
    /// </summary>
    public (bool Written, string? Failure) ConfirmFromInbox()
    {
        StudyPlanSnapshot? draft;
        try
        {
            draft = _source.StudyPlanDraft();
        }
        catch (Exception ex)
        {
            return (false, Localizer.Reason(ex));
        }

        if (draft is null) return (false, Localizer.Get("Plan.Gone"));
        Show(draft);
        if (ChosenBlocking > 0 || Chosen.Count == 0) return (false, null);

        var failure = Confirm();
        return (failure is null, failure);
    }

    private StudyPlanSnapshot? ReadDraft()
    {
        try
        {
            return _source.StudyPlanDraft();
        }
        catch (Exception ex)
        {
            Message = Localizer.Reason(ex);
            return null;
        }
    }

    /// <summary>Over already (before now): never written, whatever the snapshot says.</summary>
    private bool IsOver(PlanBlock block) => _plan is { } plan && block.Date.Date + block.End <= plan.Now;

    /// <summary>The blocks a confirmation writes: chosen and not over.</summary>
    private List<PlanBlock> Chosen => _plan is null ? [] : _plan.Blocks.Where(b => b.Chosen && !IsOver(b)).ToList();

    private int ChosenConflicts => Chosen.Count(b => b.ConflictWith is not null);

    // design 02, F2-1: the other two kinds that stop a confirm
    private int ChosenGuidance => Chosen.Count(b => b.ConflictWith is null && b.Issue == PlanIssues.Guidance);
    private int ChosenAfterDue => Chosen.Count(b => b.ConflictWith is null && b.Issue == PlanIssues.AfterDue);
    private int ChosenBlocking => ChosenConflicts + ChosenGuidance + ChosenAfterDue;

    /// <summary>F2-1, 5.3: "还不能确认：有 2 段和日历重叠；有 1 段和指导不符。"</summary>
    public string CannotText
    {
        get
        {
            if (_plan is not { IsStaged: true } || CanConfirm) return string.Empty;
            var parts = new List<string>();
            if (Chosen.Count == 0) parts.Add(Localizer.Get("Plan.Cannot.None"));
            if (ChosenConflicts > 0) parts.Add(StudyPlanText.Counted("Plan.Cannot.Conflicts", ChosenConflicts, ChosenConflicts));
            if (ChosenGuidance > 0) parts.Add(StudyPlanText.Counted("Plan.Cannot.Guidance", ChosenGuidance, ChosenGuidance));
            if (ChosenAfterDue > 0) parts.Add(StudyPlanText.Counted("Plan.Cannot.AfterDue", ChosenAfterDue, ChosenAfterDue));
            return Localizer.Get("Plan.Cannot.Lead") + string.Join(Localizer.Get("Plan.Cannot.Join"), parts) + Localizer.Get("Plan.Cannot.End");
        }
    }

    public bool HasCannot => CannotText.Length > 0;

    /// <summary>
    /// Draw a snapshot as it is: its busy time is the calendar only (the source never hands back the draft's own
    /// blocks there), so an entry at exactly the same time as a block is a real conflict (R16). Its notice, if
    /// any, is the one sentence this operation has to say (shown in the message line, in the notice colour).
    /// </summary>
    private void Show(StudyPlanSnapshot plan, bool keepWeek = false)
    {
        _plan = plan;
        Disarm();
        _week = keepWeek && _week * WeekDays < plan.Days ? _week : FirstWeekToShow(plan);
        SetMessage(plan.Notice ?? string.Empty, notice: plan.Notice is not null);
        Rebuild();
        ScrollToPlannedHours?.Invoke();
    }

    // ---------- the decisions ----------

    public bool DiscardArmed
    {
        get => _discardArmed;
        private set
        {
            if (!Set(ref _discardArmed, value)) return;
            OnPropertyChanged(nameof(DiscardText));
        }
    }

    public string DiscardText => Localizer.Get(_discardArmed ? "Plan.DiscardArmed" : "Plan.Discard");

    /// <summary>Discarding cannot be undone, so the first press only arms it (like deleting).</summary>
    private void Discard()
    {
        if (_plan is not { IsStaged: true }) return;
        if (!DiscardArmed)
        {
            Disarm();
            DiscardArmed = true;
            return;
        }

        string? failure;
        try
        {
            failure = _source.DiscardStudyPlan();
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        Disarm();
        if (failure is not null)
        {
            Message = failure;
            return;
        }

        _plan = null;
        Colors.Close();
        MaterialsOpen = false;
        IsOpen = false;
        Changed?.Invoke();
    }

    /// <summary>"Plan again", or with blocks left out, "move the ones I removed".</summary>
    private void Replan()
    {
        Disarm();
        if (_plan is not { IsStaged: true })
        {
            // nothing was staged (nothing fitted): a fresh try with the calendar as it is now
            if (Start() is { } refused) Message = refused;
            return;
        }

        var keep = HasRemoved ? _plan.Blocks.Where(b => b.Chosen).Select(b => b.Key).ToList() : null;
        (StudyPlanSnapshot? Plan, string? Failure) result;
        try
        {
            result = _source.ReplanStudy(keep);
        }
        catch (Exception ex)
        {
            result = (null, Localizer.Reason(ex));
        }

        if (result.Plan is null)
        {
            Message = result.Failure ?? Localizer.Get("Plan.Error.Unsupported");
            return;
        }

        Show(result.Plan, keepWeek: true);
        Changed?.Invoke();
    }

    public bool CanConfirm => _plan is { IsStaged: true } && Chosen.Count > 0 && ChosenBlocking == 0;

    /// <summary>Write the chosen blocks. Null on success, else the reason (also shown on the page).</summary>
    private string? Confirm()
    {
        Disarm();
        if (_plan is not { IsStaged: true }) return Localizer.Get("Plan.Gone");
        var chosen = Chosen;
        if (chosen.Count == 0 || ChosenBlocking > 0) return CannotText.Length > 0 ? CannotText : Localizer.Get("Plan.CannotConfirm");

        IReadOnlyList<string> written;
        string? failure;
        try
        {
            (written, failure) = _source.ConfirmStudyPlanBlocks(chosen.Select(b => b.Key).ToList());
        }
        catch (Exception ex)
        {
            (written, failure) = ([], Localizer.Reason(ex));
        }

        if (failure is not null)
        {
            // the page reads the draft again, so what stood in the way is marked on it
            if (ReadDraft() is { } again) Show(again);
            Message = failure;
            return failure;
        }

        // the toast counts what the source really wrote (R7), and goes to its first day
        var keys = written.ToHashSet(StringComparer.Ordinal);
        var wrote = chosen.Where(b => keys.Contains(b.Key)).ToList();
        var first = (wrote.Count > 0 ? wrote : chosen).Min(b => b.Date).Date;
        WrittenReference = _plan.Reference;
        _plan = null;
        Colors.Close();
        MaterialsOpen = false;
        IsOpen = false;
        Changed?.Invoke();
        Written?.Invoke(first, written.Count);
        return null;
    }

    /// <summary>Click on a block (or Space on it): leave it out, or take it back. The source keeps the choice.</summary>
    private void Toggle(PlanBlockItem block)
    {
        if (_plan is not { Reference: { } reference } plan || block.IsOver) return;
        // the snapshot is the normalised one; only the choice changes below
        var chosen = !block.Chosen;
        string? failure;
        try
        {
            failure = _source.SetStudyPlanChoice(reference, block.Key, chosen);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        Disarm();
        if (failure is not null)
        {
            Message = failure;
            return;
        }

        _plan = plan with { Blocks = plan.Blocks.Select(b => b.Key == block.Key ? b with { Chosen = chosen } : b).ToList() };
        block.Chosen = chosen;
        Message = string.Empty;
        LegendLevel = 0; // the total's width changed: the legend fits itself again from the start
        NotifyChoice();
        ChoiceChanged?.Invoke();
    }

    /// <summary>The colour panel gave a subject a colour (or took it back): every place re-draws.</summary>
    private string? ApplyColor(string subject, int? hue, string? previous)
    {
        string? failure;
        try
        {
            failure = _source.SetSubjectColor(subject, hue, previous);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null || _plan is null) return failure;

        // the waiting draft is read again (its colours come with it); an unstaged one takes the new set
        var again = _plan.IsStaged ? ReadDraft() : null;
        _plan = again ?? _plan with { Colors = SafeColors() };
        Rebuild();
        ChoiceChanged?.Invoke();
        return null;
    }

    /// <summary>The look panel picked how calendar entries are drawn: kept by the source, drawn at once.</summary>
    private string? ApplyLook(string key)
    {
        string? failure;
        try
        {
            failure = _source.SetStudyPlanBusyLook(key);
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        if (failure is not null) return failure;
        BusyLook = PlanBusyLook.Of(key);
        if (_plan is not null) Rebuild();
        return null;
    }

    private IReadOnlyList<SubjectColor> SafeColors()
    {
        try
        {
            return _source.SubjectColors();
        }
        catch (Exception)
        {
            return _plan?.Colors ?? [];
        }
    }

    // ---------- what the page shows ----------

    /// <summary>An error (red) or, when <see cref="MessageIsNotice"/>, a notice from the source (grey).</summary>
    public string Message
    {
        get => _message;
        private set => SetMessage(value, notice: false);
    }

    private void SetMessage(string text, bool notice)
    {
        var changed = Set(ref _message, text, nameof(Message));
        if (_messageIsNotice != notice)
        {
            _messageIsNotice = notice;
            OnPropertyChanged(nameof(MessageIsNotice));
            OnPropertyChanged(nameof(MessageIsError));
        }

        if (changed) OnPropertyChanged(nameof(HasMessage));
    }

    public bool HasMessage => _message.Length > 0;

    /// <summary>The message is the source's notice (a draft kept as it was, a top-up), not an error.</summary>
    public bool MessageIsNotice => _messageIsNotice;

    public bool MessageIsError => !_messageIsNotice;

    /// <summary>A proposal waits for this draft: the "to confirm" tag and the three decisions show.</summary>
    public bool IsStaged => _plan is { IsStaged: true };

    /// <summary>Nothing staged because every task already has its study time (R6 Covered): the card with 「去日历」.</summary>
    public bool IsCovered => _plan is { IsStaged: false, Covered: not null };

    public string CoveredText => _plan?.Covered is { } covered ? StudyPlanText.Covered(covered) : string.Empty;

    /// <summary>No task with a deadline in the weeks a plan looks at: the empty state instead of the grid (a draft whose tasks are all gone keeps its grid).</summary>
    public bool IsEmpty => _plan is { HasTasks: false, Blocks.Count: 0 } && !IsCovered;

    public bool ShowGrid => _plan is not null && !IsEmpty && !IsCovered;

    /// <summary>Nothing was staged although there are tasks: only "plan again" makes sense.</summary>
    public bool ShowRetry => _plan is { HasTasks: true, IsStaged: false } && !IsCovered;

    /// <summary>"12/5–12/11 · 4 项任务" beside the tag (R7: the window, the tasks with a live block).</summary>
    public string RangeText => _plan is null ? string.Empty : StudyPlanText.RangeLine(_plan);

    /// <summary>"这份草稿是 11/27 排的，其中 3 段已经过去。": a draft from an earlier day (R11).</summary>
    public string StaleText
    {
        get
        {
            if (_plan is not { IsStaged: true, DraftedOn: { } drafted } plan || drafted.Date >= plan.Now.Date) return string.Empty;
            var day = StudyPlanText.ShortDate(drafted);
            return plan.Passed > 0
                ? StudyPlanText.Counted("Plan.Stale", plan.Passed, day, plan.Passed)
                : string.Format(Localizer.Get("Plan.Stale.None"), day);
        }
    }

    public bool HasStale => StaleText.Length > 0;

    public string PastExamsText => _plan is { PastExamList.Count: > 0 } plan
        ? string.Format(Localizer.Get("Plan.PastExams"), StudyPlanText.Names(plan.PastExamList))
        : string.Empty;

    public string TooLateText => _plan is { TooLate: > 0 } plan
        ? StudyPlanText.Counted("Plan.TooLate", plan.TooLate, plan.TooLate, 7)
        : string.Empty;

    // the D row (5.2): conflicts, did not fit, guidance not read, too late, past exams; three at most, the rest folded
    private IReadOnlyList<(string Key, string Text)> Strips
    {
        get
        {
            var list = new List<(string, string)>();
            if (ChosenConflicts > 0) list.Add(("conflicts", ConflictText));
            if (ChosenGuidance > 0)
                list.Add(("guidance", StudyPlanText.Counted("Plan.Issues.Guidance", ChosenGuidance, ChosenGuidance, Localizer.Get("Plan.Replan"))));
            if (ChosenAfterDue > 0)
                list.Add(("afterdue", StudyPlanText.Counted("Plan.Issues.AfterDue", ChosenAfterDue, ChosenAfterDue, Localizer.Get("Plan.Replan"))));
            if (_plan is { Unplaced.Count: > 0 }) list.Add(("unplaced", UnplacedText));
            if (_plan is not null && _plan.Unread.Count + _plan.OneDay.Count > 0) list.Add(("unread", UnreadText));
            if (TooLateText.Length > 0) list.Add(("toolate", TooLateText));
            if (PastExamsText.Length > 0) list.Add(("pastexams", PastExamsText));
            if (_plan is { MoreFits: > 0 } more) list.Add(("morefits", PlanMoreFits.Text(more.MoreFits))); // design 02, R20
            return list;
        }
    }

    private bool StripShown(string key)
    {
        var strips = Strips;
        var at = strips.Select(s => s.Key).ToList().IndexOf(key);
        return at >= 0 && at < MaxStrips;
    }

    /// <summary>The D row shows this many strips; the others fold into "还有 N 条提示".</summary>
    public const int MaxStrips = 3;

    public bool HasPastExams => StripShown("pastexams");

    public bool HasTooLate => StripShown("toolate");

    public bool HasMoreStrips => Strips.Count > MaxStrips;

    public string MoreStripsText => HasMoreStrips ? StudyPlanText.Counted("Plan.Strips.More", Strips.Count - MaxStrips, Strips.Count - MaxStrips) : string.Empty;

    public string MoreStripsTip => string.Join(Environment.NewLine, Strips.Skip(MaxStrips).Select(s => s.Text));

    /// <summary>How many day columns the grid has: a week at a time (14 days are two tabs: StudyPlanViewModel.Weeks.cs).</summary>
    public int DayCount => Math.Clamp(_plan?.Days ?? WeekDays, 1, WeekDays);

    private PlanBusyLook _busyLook = PlanBusyLook.Grey;

    /// <summary>How what is already in the calendar is drawn (the student's pick, kept by the source).</summary>
    public PlanBusyLook BusyLook
    {
        get => _busyLook;
        private set
        {
            if (!Set(ref _busyLook, value)) return;
            OnPropertyChanged(nameof(BusyLookHasBar));
        }
    }

    public bool BusyLookHasBar => _busyLook.Bar is not null;

    /// <summary>The calendar-entries chip keeps its words until the legend has to make room.</summary>
    public bool ShowBusyChipText => _legendLevel < 2;

    public string TotalText
    {
        get
        {
            if (_plan is null) return string.Empty;
            var chosen = Chosen;
            var all = _plan.Blocks.Count(b => !IsOver(b) && !b.Off);
            var hours = StudyPlanText.Hours(StudyPlanText.Minutes(chosen));
            return chosen.Count == all
                ? StudyPlanText.Counted("Plan.Total", chosen.Count, chosen.Count, hours)
                : string.Format(Localizer.Get("Plan.TotalChosen"), chosen.Count, all, hours);
        }
    }

    public bool HasRemoved => _plan is { } plan && plan.Blocks.Any(b => !b.Chosen && !IsOver(b) && !b.Off);

    public string ReplanText => Localizer.Get(HasRemoved ? "Plan.MoveRemoved" : "Plan.Replan");

    public ObservableCollection<PlanLegendChip> Legend { get; } = [];

    public string GuidanceText
    {
        get
        {
            var lines = _plan?.Guidance ?? [];
            // R32: with no time guidance the label still says what is in force
            if (lines.Count == 0)
                return _plan is null ? Localizer.Get("Plan.Guidance.None") : string.Format(Localizer.Get("Plan.Guidance.Default"),
                    StudyPlanText.Clock(_plan.Earliest), StudyPlanText.Clock(_plan.Latest), StudyPlanText.Hours(_plan.DailyMinutes));
            if (_legendLevel >= 1) return string.Format(Localizer.Get("Plan.Guidance.Count"), lines.Count);
            var shown = string.Format(Localizer.Get("Plan.Guidance"), string.Join(" · ", lines.Take(2)));
            // Chinese counts all of them ("等 3 条"), English the rest ("and 1 more")
            return lines.Count > 2
                ? shown + " " + string.Format(Localizer.Get("Plan.Guidance.More"), lines.Count - 2, lines.Count)
                : shown;
        }
    }

    public string GuidanceTip
    {
        get
        {
            var lines = _plan?.Guidance ?? [];
            if (lines.Count == 0 || _plan is null) return Localizer.Get("Plan.Guidance.Tip");
            // R32: the first line is what is in force now
            var now = string.Format(Localizer.Get("Plan.Guidance.InForce"),
                StudyPlanText.Clock(_plan.Earliest), StudyPlanText.Clock(_plan.Latest), StudyPlanText.Hours(_plan.DailyMinutes));
            return now + Environment.NewLine + string.Join(Environment.NewLine, lines);
        }
    }

    public string UnplacedText
    {
        get
        {
            if (_plan is null || _plan.Unplaced.Count == 0) return string.Empty;
            var today = _plan.Now.Date;
            // design 02, R23: with a reason worked out, the item says it (no free time / held back by a guidance line)
            if (_plan.Unplaced.Count == 1)
                return _plan.Unplaced[0].Reason is null ? StudyPlanText.Shortfall(_plan.Unplaced[0], _plan) : StudyPlanText.UnplacedItem(_plan.Unplaced[0]);
            var list = string.Join(Localizer.Get("Plan.ListSeparator"), _plan.Unplaced.Select(StudyPlanText.UnplacedItem));
            return string.Format(Localizer.Get("Plan.UnplacedMany"), _plan.Unplaced.Count, list);
        }
    }

    public bool HasUnplaced => StripShown("unplaced");

    public string UnreadText
    {
        get
        {
            if (_plan is null || _plan.Unread.Count + _plan.OneDay.Count == 0) return string.Empty;
            var parts = new List<string>();
            if (_plan.Unread.Count > 0)
            {
                var quoted = string.Join(Localizer.Get("Plan.ListSeparator"), _plan.Unread.Select(u => string.Format(Localizer.Get("Plan.Quote"), u)));
                parts.Add(string.Format(Localizer.Get(_plan.Unread.Count == 1 ? "Plan.Unread" : "Plan.Unread.Many"), quoted));
            }

            // R30: a sentence about one day is not a weekly rule; the student frees that day on the grid
            if (_plan.OneDay.Count > 0)
            {
                var quoted = string.Join(Localizer.Get("Plan.ListSeparator"), _plan.OneDay.Select(u => string.Format(Localizer.Get("Plan.Quote"), u)));
                parts.Add(string.Format(Localizer.Get("Plan.OneDay"), quoted));
            }

            return string.Join(" ", parts);
        }
    }

    public bool HasUnread => StripShown("unread");

    public string ConflictText => StudyPlanText.Counted("Plan.Conflicts", ChosenConflicts, ChosenConflicts);

    public bool HasConflicts => ChosenConflicts > 0 && StripShown("conflicts");

    /// <summary>At least one strip shows in the D row.</summary>
    public bool HasProblems => Strips.Count > 0;

    /// <summary>The seven days on screen, one column each: from today, or the second week of a 14-day plan.</summary>
    public ObservableCollection<PlanDayColumn> Days { get; } = [];

    /// <summary>The hour lines across the grid and the labels beside the even ones.</summary>
    public ObservableCollection<PlanHourMark> HourMarks { get; } = [];

    /// <summary>Counted over the whole plan, so the grid does not jump between the two weeks.</summary>
    public bool HasDeadlines => _plan is { } plan && plan.Tasks.Any(t => t.DaysLate is null && t.Due.Date >= plan.From.Date && t.Due.Date <= plan.Last);

    public int FirstHour => _firstHour;

    public int LastHour => _lastHour;

    public double HourHeight
    {
        get => _hourHeight;
        private set => Set(ref _hourHeight, value);
    }

    /// <summary>The height of the hours area; taller than the view when an hour would be under 26.</summary>
    public double GridHeight
    {
        get => _gridHeight;
        private set => Set(ref _gridHeight, value);
    }

    /// <summary>
    /// Where the hours should start on screen when a draft opens: the first planned hour, so an
    /// entry at 00:00 that stretches the grid does not push the day out of sight.
    /// </summary>
    public double ScrollTargetY
    {
        get
        {
            if (_plan is null) return 0;
            var planned = Math.Max(_firstHour, (int)Math.Floor(_plan.Earliest.TotalHours));
            return Math.Max(0, (planned - _firstHour) * _hourHeight);
        }
    }

    /// <summary>The columns are under 120 wide (assistant open): no tick, no time line, names on two lines.</summary>
    public bool IsCompact
    {
        get => _compact;
        private set
        {
            if (!Set(ref _compact, value)) return;
            foreach (var day in Days)
                foreach (var block in day.Blocks) block.Compact = value;
        }
    }

    /// <summary>
    /// How much the legend leaves out to fit its row (the view measures it): 0 = everything,
    /// 1 = the guidance as a count, 2 = also no due dates, 3 = also the names cut short; past that
    /// the view folds the last chips into "+N".
    /// </summary>
    public int LegendLevel
    {
        get => _legendLevel;
        set
        {
            var level = Math.Clamp(value, 0, TightestLegend);
            if (!Set(ref _legendLevel, level)) return;
            foreach (var chip in Legend) chip.Level = level;
            if (level < TightestLegend) ShowAllChips();
            OnPropertyChanged(nameof(GuidanceText));
            OnPropertyChanged(nameof(ShowBusyChipText));
        }
    }

    /// <summary>
    /// At the tightest level the view folds the last chip still shown into "+N", one at a time,
    /// until the row fits. False when every chip is folded already.
    /// </summary>
    public bool FoldOneChip()
    {
        var last = Legend.LastOrDefault(c => c.IsShown);
        if (last is null) return false;
        last.IsShown = false;
        NotifyFolded();
        return true;
    }

    /// <summary>"+2": how many tasks the legend has no room for.</summary>
    public string FoldedText => "+" + Legend.Count(c => !c.IsShown).ToString(CultureInfo.InvariantCulture);

    public bool HasFolded => Legend.Any(c => !c.IsShown);

    /// <summary>The folded tasks, one per line, for the pointer-rest note on "+N".</summary>
    public string FoldedTip => string.Join(Environment.NewLine, Legend.Where(c => !c.IsShown).Select(c => c.Tip));

    private void ShowAllChips()
    {
        if (!HasFolded) return;
        foreach (var chip in Legend) chip.IsShown = true;
        NotifyFolded();
    }

    private void NotifyFolded()
    {
        OnPropertyChanged(nameof(FoldedText));
        OnPropertyChanged(nameof(HasFolded));
        OnPropertyChanged(nameof(FoldedTip));
    }

    /// <summary>
    /// The view reports the space the days have (<paramref name="daysWidth"/>: the columns with
    /// their gaps) and the height of the hours area; hour height and compact mode follow.
    /// </summary>
    public void SetViewport(double daysWidth, double viewportHeight)
    {
        if (daysWidth > 0)
        {
            var column = (daysWidth + ColumnGap) / DayCount - ColumnGap;
            IsCompact = column < CompactColumnBelow;
        }

        if (viewportHeight > 0 && Math.Abs(viewportHeight - _viewportHeight) > 0.5)
        {
            _viewportHeight = viewportHeight;
            Relayout();
        }
    }

    /// <summary>The language changed: the draft is read again (its sample titles follow the language) and redrawn.</summary>
    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Message = string.Empty;
        Colors.ForgetSaid();
        Looks.ForgetSaid();
    }

    public void RefreshText()
    {
        if (_plan is { IsStaged: false } && IsOpen)
        {
            // an unstaged picture carries the old language's sentences: plan mode closes instead
            Close();
            _plan = null;
        }

        if (_plan is { IsStaged: true } && ReadDraft() is { } again) _plan = again;
        if (_plan is not null) Rebuild();
        Colors.RefreshText();
        Looks.RefreshText();
        OnPropertyChanged(nameof(DiscardText));
    }

    private void NotifyChoice()
    {
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(HasRemoved));
        OnPropertyChanged(nameof(ReplanText));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(ConflictText));
        OnPropertyChanged(nameof(HasConflicts));
        OnPropertyChanged(nameof(CannotText));
        OnPropertyChanged(nameof(HasCannot));
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasUnplaced));
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(HasPastExams));
        OnPropertyChanged(nameof(HasTooLate));
        OnPropertyChanged(nameof(HasMoreStrips));
        OnPropertyChanged(nameof(MoreStripsText));
        OnPropertyChanged(nameof(MoreStripsTip));
        OnPropertyChanged(nameof(RangeText));
        NotifyWeeks();
        ConfirmCommand.RaiseCanExecuteChanged();
    }

    private void Rebuild()
    {
        Days.Clear();
        HourMarks.Clear();
        Legend.Clear();

        // a new legend starts complete; the view takes things out again if it does not fit
        _legendLevel = 0;
        OnPropertyChanged(nameof(LegendLevel));
        OnPropertyChanged(nameof(ShowBusyChipText));
        NotifyFolded();
        BusyLook = ReadLook();

        if (_plan is { } plan)
        {
            ComputeHours(plan);
            BuildLegend(plan);
            FillDays(plan);
            for (var hour = _firstHour; hour <= _lastHour; hour++)
                HourMarks.Add(new PlanHourMark(hour, hour % 2 == 0, hour % 2 == 0 && hour < _lastHour));
            Relayout();
        }

        Colors.Refresh(_plan);
        BuildMaterials(_plan);
        OnPropertyChanged(nameof(Plan));
        OnPropertyChanged(nameof(DayCount));
        OnPropertyChanged(nameof(IsStaged));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsCovered));
        OnPropertyChanged(nameof(CoveredText));
        OnPropertyChanged(nameof(ShowGrid));
        OnPropertyChanged(nameof(ShowRetry));
        OnPropertyChanged(nameof(StaleText));
        OnPropertyChanged(nameof(HasStale));
        OnPropertyChanged(nameof(PastExamsText));
        OnPropertyChanged(nameof(TooLateText));
        OnPropertyChanged(nameof(GuidanceText));
        OnPropertyChanged(nameof(GuidanceTip));
        OnPropertyChanged(nameof(UnplacedText));
        OnPropertyChanged(nameof(HasUnplaced));
        OnPropertyChanged(nameof(UnreadText));
        OnPropertyChanged(nameof(HasUnread));
        OnPropertyChanged(nameof(HasDeadlines));
        OnPropertyChanged(nameof(FirstHour));
        OnPropertyChanged(nameof(LastHour));
        NotifyChoice();
    }

    /// <summary>From the earliest thing to the latest, whole hours, never less than 09–21.</summary>
    private void ComputeHours(StudyPlanSnapshot plan)
    {
        var starts = plan.Busy.Select(b => b.Start).Concat(plan.Blocks.Select(b => b.Start)).Append(plan.Earliest);
        var ends = plan.Busy.Select(b => b.End).Concat(plan.Blocks.Select(b => b.End)).Append(plan.Latest);
        _firstHour = Math.Max(0, Math.Min(ShownFrom, (int)Math.Floor(starts.Min().TotalHours)));
        _lastHour = Math.Min(24, Math.Max(ShownTo, (int)Math.Ceiling(ends.Max().TotalHours)));
    }

    private void BuildLegend(StudyPlanSnapshot plan)
    {
        var today = plan.Now.Date;
        foreach (var task in plan.Tasks)
        {
            var miss = plan.Unplaced.FirstOrDefault(m => m.TaskKey == task.Key);
            var chosenColour = PlanColors.Match(task.Title, plan.Colors) is not null;
            // design 02, F2-4: in the draft, already in the calendar (past, to come); none in the draft but still needed: "not planned yet"
            var drafted = plan.Blocks.Where(b => b.TaskKey == task.Key).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            var notYet = drafted == 0 && miss is null && plan.Reference is not null && task.PastMinutes + task.ComingMinutes < task.NeedMinutes;
            Legend.Add(new PlanLegendChip(task.Key, task.Title, plan.HueOf(task.Key), chosenColour,
                StudyPlanText.Due(task.Due, today, task.DaysLate), task.DaysLate is not null || (task.Due.Date - today).Days <= 1,
                miss?.MinutesLeft ?? 0, OpenColors)
            {
                DuePhrase = StudyPlanText.DuePhrase(task, today),
                EffortText = StudyPlanText.Effort(task),
                HeldText = string.Join(Environment.NewLine,
                    string.Format(Localizer.Get("Plan.Legend.HeldPast"), StudyPlanText.Hours(task.PastMinutes)),
                    string.Format(Localizer.Get("Plan.Legend.HeldComing"), StudyPlanText.Hours(task.ComingMinutes)),
                    string.Format(Localizer.Get("Plan.Legend.HeldDraft"), StudyPlanText.Hours(drafted))),
                NotYet = notYet,
            });
        }
    }

    private PlanBusyLook ReadLook()
    {
        try
        {
            return PlanBusyLook.Of(_source.StudyPlanBusyLook());
        }
        catch (Exception)
        {
            return _busyLook;
        }
    }

    private void OpenColors(PlanLegendChip chip)
    {
        if (_plan is null) return;
        Looks.Close();
        MaterialsOpen = false;
        if (Colors.IsOpen && Colors.TaskKey == chip.TaskKey)
        {
            Colors.Close(); // a second click on the same chip closes the panel
            return;
        }

        Colors.OpenFor(chip.TaskKey, chip.FullTitle, _plan);
    }

    private PlanDayColumn BuildDay(StudyPlanSnapshot plan, DateTime date)
    {
        var isToday = date == plan.Now.Date;
        var day = new PlanDayColumn(date, isToday);

        // deadlines: the first task due that day, and "+N" for the others
        var due = plan.Tasks.Where(t => t.Due.Date == date && t.DaysLate is null).ToList();
        if (due.Count > 0)
            day.SetDeadlines(due[0].Title, "PlanHue" + plan.HueOf(due[0].Key).ToString(CultureInfo.InvariantCulture),
                due.Count - 1, string.Join(Environment.NewLine, due.Select(t =>
                    string.Format(Localizer.Get("Plan.Deadline.Tip"), t.Title))));

        // time that is not used: what is past (a day before today entirely), outside the planned
        // hours, and the guidance's gaps
        var first = TimeSpan.FromHours(_firstHour);
        var last = TimeSpan.FromHours(_lastHour);
        var pastEnd = first;
        if (date < plan.Now.Date)
        {
            pastEnd = last;
            day.Washes.Add(new PlanWashBox(first, last, string.Empty, Localizer.Get("Plan.Wash.Past")));
        }
        else if (isToday && plan.Now.TimeOfDay > first)
        {
            pastEnd = plan.Now.TimeOfDay < last ? plan.Now.TimeOfDay : last;
            day.Washes.Add(new PlanWashBox(first, pastEnd, string.Empty, Localizer.Get("Plan.Wash.Past")));
        }

        // R32: the stripes outside the hours say whether that is the default or which sentence of the student's
        var outside = string.Format(Localizer.Get("Plan.Wash.Outside"), StudyPlanText.Clock(plan.Earliest), StudyPlanText.Clock(plan.Latest));
        AddWash(day, first, plan.Earliest, pastEnd, string.Empty,
            plan.EarliestLine is { } early ? string.Format(Localizer.Get("Plan.Wash.Guidance"), early) : outside);
        AddWash(day, plan.Latest, last, pastEnd, string.Empty,
            plan.LatestLine is { } late ? string.Format(Localizer.Get("Plan.Wash.Guidance"), late) : outside);
        foreach (var gap in plan.Excluded.Where(x => x.Date.Date == date))
        {
            var from = gap.From < first ? first : gap.From;
            var to = gap.To > last ? last : gap.To;
            var label = to - from >= LabelledWash ? Localizer.Get("Plan.Wash.Label") : string.Empty;
            AddWash(day, from, to, pastEnd, label, string.Format(Localizer.Get("Plan.Wash.Guidance"), gap.Reason));
        }

        // the now line, under the blocks
        if (isToday && plan.Now.TimeOfDay >= first && plan.Now.TimeOfDay <= last) day.NowAt = plan.Now.TimeOfDay;

        var blocks = plan.Blocks.Where(b => b.Date.Date == date).OrderBy(b => b.Start).ToList();

        // what is already in the calendar: two side by side at most, a third folds into the lane that
        // reaches furthest (which then covers both). The source's busy time is the calendar only: an
        // entry at exactly a block's time is a real one and the block shows the conflict (R16)
        var busy = plan.Busy
            .Where(b => b.Date.Date == date)
            .OrderBy(b => b.Start).ThenBy(b => b.End).ToList();
        var lanes = new PlanBusyBox?[2];
        var placed = new List<PlanBusyBox>();
        foreach (var entry in busy)
        {
            var lane = Array.FindIndex(lanes, box => box is null || box.End <= entry.Start);
            if (lane < 0)
            {
                var widest = lanes[0]!.End >= lanes[1]!.End ? lanes[0]! : lanes[1]!;
                widest.Absorb(entry);
                continue;
            }

            // design 58: an entry that shares its time with another one of the calendar; a day that is over is not marked
            var over = date < plan.Now.Date ? []
                : ClashText.Lines(busy.Where(o => !ReferenceEquals(o, entry) && o.Start < entry.End && entry.Start < o.End)
                    .Select(o => new ClashInfo(o.Title, StudyPlanText.TimeRange(o.Start, o.End), o.Waiting)).ToList());
            var placedBox = entry.Waiting
                ? new PlanBusyBox(entry.Start, entry.End, string.Format(Localizer.Get("Plan.Busy.Waiting"), entry.Title), lane, PlanBusyLook.Waiting) { IsWaiting = true, ClashLines = over }
                : new PlanBusyBox(entry.Start, entry.End, entry.Title, lane, BusyLook) { ClashLines = over };
            lanes[lane] = placedBox;
            placed.Add(placedBox);
        }

        foreach (var box in placed)
        {
            var shared = placed.Any(other => !ReferenceEquals(other, box) && other.Start < box.End && box.Start < other.End);
            // a block that now overlaps this entry takes the right half, so the entry stays in sight
            var overlapped = blocks.Any(b => b.ConflictWith is not null && b.Start < box.End && box.Start < b.End);
            box.Span = shared || overlapped ? 1 : 2;
            day.Busy.Add(box);
        }

        // the suggested blocks
        foreach (var block in blocks)
        {
            var task = plan.TaskOf(block.TaskKey);
            var title = task?.Title ?? block.Title ?? block.TaskKey;
            var ofTask = plan.Blocks.Where(b => b.TaskKey == block.TaskKey).OrderBy(b => b.Date).ThenBy(b => b.Start).ToList();
            var hue = plan.HueOf(block.TaskKey).ToString(CultureInfo.InvariantCulture);
            var item = new PlanBlockItem(block, title, "PlanHue" + hue, "PlanTint" + hue,
                task is null ? string.Empty : StudyPlanText.DuePhrase(task, plan.Now.Date),
                ofTask.IndexOf(block) + 1, ofTask.Count, IsOver(block), Toggle)
            {
                Chosen = block.Chosen && !IsOver(block) && !block.Off,
                Compact = _compact,
                MaterialLines = TipMaterials(task),
            };
            day.Blocks.Add(item);
        }

        return day;
    }

    /// <summary>A grey stretch, trimmed so it never lies over what is already greyed as past.</summary>
    private static void AddWash(PlanDayColumn day, TimeSpan from, TimeSpan to, TimeSpan pastEnd, string label, string tip)
    {
        if (from < pastEnd) from = pastEnd;
        if (to <= from) return;
        day.Washes.Add(new PlanWashBox(from, to, label, tip));
    }

    private void Relayout()
    {
        var hours = Math.Max(1, _lastHour - _firstHour);
        // rounded down a little, so hours that exactly fill the card never make it scroll
        var height = _viewportHeight > 0 ? Math.Floor(_viewportHeight / hours * 100) / 100 : 32;
        HourHeight = Math.Max(MinHourHeight, height);
        GridHeight = HourHeight * hours;
        foreach (var mark in HourMarks) mark.Place(_firstHour, HourHeight, GridHeight);
        foreach (var day in Days) day.Place(_firstHour, HourHeight);
        OnPropertyChanged(nameof(ScrollTargetY));
    }
}

/// <summary>
/// Something placed on the time grid by its start and end: the view puts it at
/// <see cref="Margin"/> (from the top of the hours) with <see cref="Height"/>.
/// </summary>
public abstract class PlanBox : ObservableObject
{
    private Thickness _margin;
    private double _height;
    private int _firstHour;
    private double _hourHeight;

    protected PlanBox(TimeSpan start, TimeSpan end)
    {
        Start = start;
        End = end;
    }

    public TimeSpan Start { get; }

    public TimeSpan End { get; protected set; }

    public string TimeText => StudyPlanText.TimeRange(Start, End);

    /// <summary>Space kept above and below, so two things back to back do not touch.</summary>
    protected virtual double Inset => 1;

    public Thickness Margin
    {
        get => _margin;
        private set => Set(ref _margin, value);
    }

    public double Height
    {
        get => _height;
        private set
        {
            if (Set(ref _height, value)) HeightChanged();
        }
    }

    internal void Place(int firstHour, double hourHeight)
    {
        _firstHour = firstHour;
        _hourHeight = hourHeight;
        var top = (Start.TotalHours - firstHour) * hourHeight;
        var bottom = (End.TotalHours - firstHour) * hourHeight;
        Margin = new Thickness(0, top + Inset, 0, 0);
        Height = Math.Max(0, bottom - top - 2 * Inset);
    }

    /// <summary>The end moved (a folded entry reaches further): placed again where it was laid out.</summary>
    protected void Replace()
    {
        OnPropertyChanged(nameof(End));
        OnPropertyChanged(nameof(TimeText));
        if (_hourHeight > 0) Place(_firstHour, _hourHeight);
    }

    protected virtual void HeightChanged()
    {
    }
}

/// <summary>Grey ground: time the plan does not use, with why (tooltip) and, when long, "no study".</summary>
public sealed class PlanWashBox : PlanBox
{
    public PlanWashBox(TimeSpan start, TimeSpan end, string label, string tip) : base(start, end)
    {
        Label = label;
        Tip = tip;
    }

    protected override double Inset => 0;

    public string Label { get; }

    public bool HasLabel => Label.Length > 0;

    public string Tip { get; }
}

/// <summary>
/// How what is already in the calendar is drawn on the plan: resource names of its fill, outline,
/// side bar (null: none) and text. The student can pick among a few looks.
/// </summary>
public sealed record PlanBusyLook(string Key, string Fill, string Line, string? Bar, string Ink, string TimeInk)
{
    /// <summary>Design 02, R35: still waiting in To confirm: white, no bar, quiet text; the page draws a dashed outline.</summary>
    public static readonly PlanBusyLook Waiting = new("waiting", "Card", "Card", null, "Text3", "Text3");

    /// <summary>Solid grey with a grey side bar: clearly there, never mistaken for a coloured study block.</summary>
    public static readonly PlanBusyLook Grey = new("grey", "PlanBusyGreyFill", "PlanBusyGreyLine", "PlanBusyGreyBar",
        "PlanBusyGreyInk", "PlanBusyGreyTime");

    /// <summary>Navy blocks with white text: told apart from the light study blocks by darkness.</summary>
    public static readonly PlanBusyLook Navy = new("navy", "PlanBusyNavyFill", "PlanBusyNavyFill", null,
        "PlanBusyNavyInk", "PlanBusyNavyTime");

    public static IReadOnlyList<PlanBusyLook> All { get; } = [Grey, Navy];

    public bool HasBar => Bar is not null;

    /// <summary>The text clears the side bar when there is one.</summary>
    public Thickness TextMargin => HasBar ? new Thickness(11, 2, 6, 2) : new Thickness(7, 2, 6, 2);

    public static PlanBusyLook Of(string? key) => All.FirstOrDefault(l => l.Key == key) ?? Grey;
}

/// <summary>Something already in the calendar: its title, and its time when there is room.</summary>
public sealed class PlanBusyBox : PlanBox
{
    private readonly List<string> _folded = [];
    private readonly PlanBusyLook _look;
    private int _span = 2;

    public PlanBusyBox(TimeSpan start, TimeSpan end, string title, int lane, PlanBusyLook? look = null) : base(start, end)
    {
        Title = title;
        Lane = lane;
        _look = look ?? PlanBusyLook.Grey;
    }

    public string Fill => _look.Fill;

    public string Line => IsClash ? "ClashEdge" : _look.Line;

    /// <summary>Design 58: what else of the calendar is at this time; the box then has an amber edge and bar, and bold text.</summary>
    public IReadOnlyList<string> ClashLines { get; init; } = [];

    public bool IsClash => ClashLines.Count > 0;

    /// <summary>Design 02, R35 (F3-4): another proposal's entry still waiting: dashed outline, "待确认：…".</summary>
    public bool IsWaiting { get; init; }

    public string? Bar => IsClash ? "ClashEdge" : _look.Bar;

    public bool HasBar => IsClash || _look.HasBar;

    public string Ink => _look.Ink;

    public string TimeInk => _look.TimeInk;

    public Thickness TextMargin => IsClash ? PlanBusyLook.Grey.TextMargin : _look.TextMargin;

    public string Title { get; }

    /// <summary>"SAD 讲座 +1" when another entry at the same time is folded into this box.</summary>
    public string Text => _folded.Count == 0 ? Title : $"{Title} +{_folded.Count.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>0 = left half, 1 = right half (only when two things share the time).</summary>
    public int Lane { get; }

    /// <summary>2 = the whole column, 1 = half of it.</summary>
    public int Span
    {
        get => _span;
        set => Set(ref _span, value);
    }

    public bool ShowTime => Height > 36;

    /// <summary>The whole entry (and any folded into it) when the pointer rests on it.</summary>
    public string Tip => string.Join(Environment.NewLine, _folded.Prepend($"{Title} · {StudyPlanText.TimeRange(Start, _ownEnd ?? End)}").Concat(ClashLines));

    public string AccessibleName => Tip.Replace(Environment.NewLine, Localizer.Get("Plan.Separator"));

    private TimeSpan? _ownEnd;

    /// <summary>A third entry at the same time: counted here, and the box reaches as far as it does.</summary>
    internal void Absorb(PlanBusy entry)
    {
        _ownEnd ??= End;
        _folded.Add($"{entry.Title} · {StudyPlanText.TimeRange(entry.Start, entry.End)}");
        if (entry.End > End) End = entry.End;
        Replace();
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Tip));
        OnPropertyChanged(nameof(AccessibleName));
    }

    protected override void HeightChanged() => OnPropertyChanged(nameof(ShowTime));
}

/// <summary>
/// One suggested study block, a button: a click leaves it out (white, dashed) or takes it back.
/// A chosen block that now overlaps the calendar turns red, takes the right half of its column so
/// the entry stays in sight, and blocks the confirmation.
/// </summary>
public sealed class PlanBlockItem : PlanBox
{
    private bool _chosen = true;
    private bool _compact;
    private readonly string _tipDue;

    public PlanBlockItem(PlanBlock block, string title, string hue, string tint, string dueText, int ordinal, int of,
        bool isOver, Action<PlanBlockItem> toggle) : base(block.Start, block.End)
    {
        Key = block.Key;
        Date = block.Date.Date;
        Title = title;
        Hue = hue;
        Tint = tint;
        Conflict = block.ConflictWith;
        Issue = block.ConflictWith is null ? block.Issue : null;
        IsOver = isOver;
        TipTitle = $"{title} · {StudyPlanText.Weekday(Date)} {TimeText}";
        _tipDue = string.Format(Localizer.Get("Plan.Tip.Due"), dueText, of, ordinal);
        IsOff = block.Off;
        ToggleCommand = new RelayCommand(() => toggle(this), () => !IsOver && !IsOff);
    }

    public string Key { get; }

    public DateTime Date { get; }

    public string Title { get; }

    /// <summary>Resource names of the task's colour and its light tint.</summary>
    public string Hue { get; }

    public string Tint { get; }

    /// <summary>The calendar entry this block overlaps now, or null.</summary>
    public string? Conflict { get; }

    /// <summary>Over already: shown left out, and it cannot be chosen.</summary>
    public bool IsOver { get; }

    /// <summary>Design 47, 3-4 R7: its task is done, deleted or has no deadline now: drawn as left out, it cannot be taken back.</summary>
    public bool IsOff { get; }

    public RelayCommand ToggleCommand { get; }

    /// <summary>Grid column and span inside the day: the right half when it overlaps an entry.</summary>
    public int Column => Conflict is null ? 0 : 1;

    public int ColumnSpan => Conflict is null ? 2 : 1;

    public bool Chosen
    {
        get => _chosen;
        set
        {
            if (!Set(ref _chosen, value)) return;
            NotifyLook();
        }
    }

    public bool Compact
    {
        get => _compact;
        set
        {
            if (!Set(ref _compact, value)) return;
            NotifyLook();
        }
    }

    public bool IsRemoved => !_chosen;

    /// <summary>Only a chosen block's overlap matters: a removed one is not written.</summary>
    public bool IsConflict => _chosen && Conflict is not null;

    /// <summary>Design 02, F2-1: against the guidance, or after the deadline (<see cref="PlanIssues"/>).</summary>
    public string? Issue { get; }

    public bool IsIssue => _chosen && Issue is not null;

    /// <summary>Anything that stops a confirm looks the same: light red, the reason on the second line.</summary>
    public bool IsProblem => IsConflict || IsIssue;

    private string IssueStateKey => Issue == PlanIssues.AfterDue ? "Plan.State.AfterDue" : "Plan.State.Guidance";

    /// <summary>Resource name of the fill: the task tint, white when removed, light red on a conflict.</summary>
    public string Fill => IsRemoved ? "Card" : IsProblem ? "PlanClash" : Tint;

    public bool ShowBar => !IsRemoved;

    public bool ShowCheck => !_compact && _chosen && !IsProblem;

    public string SecondLine => IsConflict ? string.Format(Localizer.Get("Plan.Overlap"), Conflict)
        : IsIssue ? Localizer.Get(IssueStateKey) : TimeText;

    public bool ShowSecondLine => Height >= 36 && !_compact;

    /// <summary>Narrow columns let the name take a second line, when the block is tall enough for one.</summary>
    public int TitleLines => _compact && Height >= 38 ? 2 : 1;

    /// <summary>A one-line name is cut at its end, not at the last space before it.</summary>
    public bool TitleWraps => TitleLines > 1;

    public string TipTitle { get; }

    /// <summary>Design 31: the task's material suggestions, one line each, shown in the tip after the due line.</summary>
    public IReadOnlyList<string> MaterialLines { get; init; } = [];

    public string TipBody
    {
        get
        {
            if (IsOff) return Localizer.Get("Plan.Tip.Off");
            var lines = new List<string> { _tipDue };
            lines.AddRange(MaterialLines); // design 31: after the due line, one line each
            if (IsProblem) lines.Add(SecondLine);
            if (IsOver) lines.Add(Localizer.Get("Plan.Tip.Over"));
            else if (IsRemoved) lines.Add(Localizer.Get("Plan.Tip.Removed"));
            return string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>Screen-reader name: what, when, due, which block of how many, and the state.</summary>
    public string AccessibleName =>
        string.Join(Localizer.Get("Plan.Separator"), new[]
        {
            TipTitle,
            TipBody.Replace(Environment.NewLine, Localizer.Get("Plan.Separator")),
            Localizer.Get(IsOff ? "Plan.State.Off" : IsOver ? "Plan.State.Over" : IsRemoved ? "Plan.State.Removed" : IsConflict ? "Plan.State.Conflict"
                : IsIssue ? IssueStateKey : "Plan.State.Chosen"),
        });

    protected override void HeightChanged()
    {
        OnPropertyChanged(nameof(ShowSecondLine));
        OnPropertyChanged(nameof(TitleLines));
        OnPropertyChanged(nameof(TitleWraps));
    }

    private void NotifyLook()
    {
        OnPropertyChanged(nameof(IsRemoved));
        OnPropertyChanged(nameof(IsConflict));
        OnPropertyChanged(nameof(Fill));
        OnPropertyChanged(nameof(ShowBar));
        OnPropertyChanged(nameof(ShowCheck));
        OnPropertyChanged(nameof(SecondLine));
        OnPropertyChanged(nameof(ShowSecondLine));
        OnPropertyChanged(nameof(TitleLines));
        OnPropertyChanged(nameof(TitleWraps));
        OnPropertyChanged(nameof(TipBody));
        OnPropertyChanged(nameof(AccessibleName));
    }
}

/// <summary>One column of the grid: its header, its deadline chip and what lies on it.</summary>
public sealed class PlanDayColumn : ObservableObject
{
    private TimeSpan? _nowAt;
    private Thickness _nowMargin;

    public PlanDayColumn(DateTime date, bool isToday)
    {
        Date = date;
        IsToday = isToday;
        NumberText = date.Day == 1
            ? WhenText.MonthDay(date)   // design 25, S9 (C11): "1月1日" / "1 Jan" where a month begins
            : date.Day.ToString(CultureInfo.InvariantCulture);
        WeekdayText = StudyPlanText.WeekdayShort(date);
    }

    public DateTime Date { get; }

    public bool IsToday { get; }

    public bool IsOtherDay => !IsToday;

    /// <summary>"30", or "12/1" on the first of a month.</summary>
    public string NumberText { get; }

    public string WeekdayText { get; }

    public string HeaderName => $"{StudyPlanText.Weekday(Date)} {StudyPlanText.ShortDate(Date)}";

    public string DeadlineTitle { get; private set; } = string.Empty;

    public string DeadlineBar { get; private set; } = string.Empty;

    public bool HasDeadline => DeadlineTitle.Length > 0;

    public string DeadlineMore { get; private set; } = string.Empty;

    public bool HasDeadlineMore => DeadlineMore.Length > 0;

    public string DeadlineTip { get; private set; } = string.Empty;

    public string DeadlineName => DeadlineTip.Replace(Environment.NewLine, Localizer.Get("Plan.Separator"));

    public ObservableCollection<PlanWashBox> Washes { get; } = [];

    public ObservableCollection<PlanBusyBox> Busy { get; } = [];

    public ObservableCollection<PlanBlockItem> Blocks { get; } = [];

    /// <summary>Where the now line goes (today only), or null.</summary>
    public TimeSpan? NowAt
    {
        get => _nowAt;
        set
        {
            _nowAt = value;
            OnPropertyChanged(nameof(HasNow));
        }
    }

    public bool HasNow => _nowAt is not null;

    /// <summary>Top of the now line's 8-high strip (the line runs through its middle).</summary>
    public Thickness NowMargin
    {
        get => _nowMargin;
        private set => Set(ref _nowMargin, value);
    }

    internal void SetDeadlines(string title, string bar, int more, string tip)
    {
        DeadlineTitle = title;
        DeadlineBar = bar;
        DeadlineMore = more > 0 ? "+" + more.ToString(CultureInfo.InvariantCulture) : string.Empty;
        DeadlineTip = tip;
    }

    internal void Place(int firstHour, double hourHeight)
    {
        foreach (var wash in Washes) wash.Place(firstHour, hourHeight);
        foreach (var busy in Busy) busy.Place(firstHour, hourHeight);
        foreach (var block in Blocks) block.Place(firstHour, hourHeight);
        if (_nowAt is { } now) NowMargin = new Thickness(0, (now.TotalHours - firstHour) * hourHeight - 4, 0, 0);
    }
}

/// <summary>One hour line across the grid; the even hours are a little darker and labelled.</summary>
public sealed class PlanHourMark : ObservableObject
{
    private Thickness _lineMargin;
    private Thickness _labelMargin;

    public PlanHourMark(int hour, bool isMajor, bool showLabel)
    {
        Hour = hour;
        IsMajor = isMajor;
        ShowLabel = showLabel;
        Label = hour.ToString("00", CultureInfo.InvariantCulture) + ":00";
    }

    public int Hour { get; }

    public bool IsMajor { get; }

    public bool ShowLabel { get; }

    public string Label { get; }

    /// <summary>Resource name of the line colour.</summary>
    public string Line => IsMajor ? "PlanLineMajor" : "PlanLine";

    public Thickness LineMargin
    {
        get => _lineMargin;
        private set => Set(ref _lineMargin, value);
    }

    public Thickness LabelMargin
    {
        get => _labelMargin;
        private set => Set(ref _labelMargin, value);
    }

    internal void Place(int firstHour, double hourHeight, double total)
    {
        var y = (Hour - firstHour) * hourHeight;
        // the last line sits inside the grid, not one pixel below it
        LineMargin = new Thickness(0, Math.Min(y, Math.Max(0, total - 1)), 0, 0);
        LabelMargin = new Thickness(0, Math.Max(0, y - 6), 0, 0);
    }
}

/// <summary>
/// One task in the legend: its colour dot, its name and when it is due (or how much did not fit).
/// A click opens the colour panel for its subject.
/// </summary>
public sealed class PlanLegendChip : ObservableObject
{
    private int _level;
    private bool _isShown = true;

    public PlanLegendChip(string taskKey, string title, int hue, bool colourChosen, string dueText, bool isSoon,
        int minutesShort, Action<PlanLegendChip> pick)
    {
        TaskKey = taskKey;
        FullTitle = title;
        HueNumber = hue;
        Hue = "PlanHue" + hue.ToString(CultureInfo.InvariantCulture);
        ColourChosen = colourChosen;
        DueText = dueText;
        IsSoon = isSoon;
        IsShort = minutesShort > 0;
        ShortText = IsShort ? string.Format(Localizer.Get("Plan.Legend.Short"), dueText, StudyPlanText.Hours(minutesShort)) : string.Empty;
        PickColorCommand = new RelayCommand(() => pick(this));
    }

    public string TaskKey { get; }

    public string FullTitle { get; }

    public string Name => FullTitle;

    public int HueNumber { get; }

    /// <summary>Resource name of the task's colour.</summary>
    public string Hue { get; }

    /// <summary>The colour is the student's choice for this subject (not an automatic one).</summary>
    public bool ColourChosen { get; }

    public string DueText { get; }

    /// <summary>Due today or tomorrow: the due text is red.</summary>
    public bool IsSoon { get; }

    /// <summary>Part of this task did not fit: the chip is red and says how much is missing.</summary>
    public bool IsShort { get; }

    public string ShortText { get; }

    public RelayCommand PickColorCommand { get; }

    /// <summary>False when the row has no room for it: it is counted in the legend's "+N".</summary>
    public bool IsShown
    {
        get => _isShown;
        set => Set(ref _isShown, value);
    }

    /// <summary>See <see cref="StudyPlanViewModel.LegendLevel"/>.</summary>
    public int Level
    {
        get => _level;
        set
        {
            if (!Set(ref _level, value)) return;
            OnPropertyChanged(nameof(NameMaxWidth));
            OnPropertyChanged(nameof(ShowDue));
            OnPropertyChanged(nameof(ShowShort));
        }
    }

    /// <summary>
    /// How wide the name may get before it is cut: about 12 characters of Chinese (the same width of
    /// English), about 6 in the tightest legend. Cutting by width treats both languages alike.
    /// </summary>
    public double NameMaxWidth => _level >= StudyPlanViewModel.TightestLegend ? 84 : 160;

    public bool ShowDue => _level < 2 && !IsShort;

    public bool ShowShort => _level < StudyPlanViewModel.TightestLegend && IsShort;

    /// <summary>"明天截止", "已过截止 2 天": the first line of the tip.</summary>
    public string DuePhrase { get; init; } = string.Empty;

    /// <summary>"按考试类估计：共 4.5 小时（3 段 × 1.5 小时）": the tip's second line (R12).</summary>
    public string EffortText { get; init; } = string.Empty;

    /// <summary>Design 02, F2-4: the three lines of what is already held: past in the calendar, to come, in this draft.</summary>
    public string HeldText { get; init; } = string.Empty;

    /// <summary>F2-4: none of it in the draft, but it still needs time: "· 还没排" (not red).</summary>
    public bool NotYet { get; init; }

    public string NotYetText => NotYet ? Localizer.Get("Plan.Legend.NotYet") : string.Empty;

    public string Tip
    {
        get
        {
            var what = IsShort ? $"{FullTitle} {ShortText}" : string.Format(Localizer.Get("Plan.Legend.Tip"), FullTitle, DuePhrase.Length > 0 ? DuePhrase : DueText);
            var lines = new List<string> { what };
            if (EffortText.Length > 0) lines.Add(EffortText);
            if (HeldText.Length > 0) lines.Add(HeldText);
            lines.Add(Localizer.Get("Plan.Color.Hint"));
            return string.Join(Environment.NewLine, lines);
        }
    }

    public string AccessibleName => Tip.Replace(Environment.NewLine, Localizer.Get("Plan.Separator"));
}

/// <summary>
/// The colour panel under the legend. It names the subject a task belongs to (guessed from the
/// name, the student can change it) and gives that subject one of the colours, or "automatic".
/// The choice is kept: every task whose name contains the subject takes that colour, now and in
/// later plans, on the page, on the inbox card and in the assistant's small week.
/// </summary>
public sealed class PlanColorEditor : ObservableObject
{
    private readonly Func<string, int?, string?, string?> _apply;
    private bool _isOpen;
    private string _subject = string.Empty;
    private string? _kept;
    private string _taskTitle = string.Empty;
    private string _message = string.Empty;

    public PlanColorEditor(Func<string, int?, string?, string?> apply)
    {
        _apply = apply;
        AutoCommand = new RelayCommand(Auto);
        CloseCommand = new RelayCommand(Close);
        for (var hue = 1; hue <= PlanColors.Count; hue++) Swatches.Add(new PlanSwatch(hue, Pick));
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>The task whose chip opened the panel.</summary>
    public string TaskKey { get; private set; } = string.Empty;

    public string Heading => string.Format(Localizer.Get("Plan.Color.Title"), _taskTitle);

    /// <summary>The subject the colour goes to (a word the task names share: "SAD", "组织行为学").</summary>
    public string Subject
    {
        get => _subject;
        set
        {
            if (!Set(ref _subject, value ?? string.Empty)) return;
            Message = string.Empty;
        }
    }

    public ObservableCollection<PlanSwatch> Swatches { get; } = [];

    /// <summary>The task's colour is automatic (no choice covers it).</summary>
    public bool IsAuto { get; private set; } = true;

    public RelayCommand AutoCommand { get; }

    public RelayCommand CloseCommand { get; }

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    internal void ForgetSaid() => Message = string.Empty;

    public void OpenFor(string taskKey, string taskTitle, StudyPlanSnapshot plan)
    {
        TaskKey = taskKey;
        _taskTitle = taskTitle;
        var choice = PlanColors.Match(taskTitle, plan.Colors);
        _kept = choice?.Subject;
        Subject = choice?.Subject ?? PlanColors.GuessSubject(taskTitle);
        Message = string.Empty;
        Show(plan);
        OnPropertyChanged(nameof(Heading));
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        Message = string.Empty;
    }

    /// <summary>The plan was drawn again (new colours, another language): the panel follows it.</summary>
    internal void Refresh(StudyPlanSnapshot? plan)
    {
        if (!IsOpen) return;
        if (plan is null || plan.TaskOf(TaskKey) is null)
        {
            Close();
            return;
        }

        Show(plan);
    }

    internal void RefreshText()
    {
        OnPropertyChanged(nameof(Heading));
        foreach (var swatch in Swatches) swatch.RefreshText();
    }

    private void Show(StudyPlanSnapshot plan)
    {
        var hue = plan.HueOf(TaskKey);
        var chosen = PlanColors.Match(_taskTitle, plan.Colors) is not null;
        IsAuto = !chosen;
        foreach (var swatch in Swatches) swatch.IsSelected = chosen && swatch.Hue == hue;
        OnPropertyChanged(nameof(IsAuto));
    }

    private void Pick(int hue)
    {
        var subject = Subject.Trim();
        if (subject.Length == 0)
        {
            Message = Localizer.Get("Plan.Color.NoSubject");
            return;
        }

        // the colour goes to every task whose name contains the subject, so it must be in this one
        if (!_taskTitle.Contains(subject, StringComparison.OrdinalIgnoreCase))
        {
            Message = Localizer.Get("Plan.Color.NotInName");
            return;
        }

        if (_apply(subject, hue, _kept) is { } failure)
        {
            Message = failure;
            return;
        }

        _kept = subject;
    }

    private void Auto()
    {
        var subject = (_kept ?? Subject).Trim();
        if (subject.Length == 0) return;
        if (_apply(subject, null, _kept) is { } failure)
        {
            Message = failure;
            return;
        }

        _kept = null;
    }
}

/// <summary>One colour in the panel: a round button, ringed when it is the subject's colour.</summary>
public sealed class PlanSwatch : ObservableObject
{
    private bool _isSelected;

    public PlanSwatch(int hue, Action<int> pick)
    {
        Hue = hue;
        HueKey = "PlanHue" + hue.ToString(CultureInfo.InvariantCulture);
        PickCommand = new RelayCommand(() => pick(Hue));
    }

    public int Hue { get; }

    public string HueKey { get; }

    public RelayCommand PickCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>"蓝色" / "Blue": the screen-reader name of the colour.</summary>
    public string Name => Localizer.Get("Plan.Color.Hue" + Hue.ToString(CultureInfo.InvariantCulture));

    internal void RefreshText() => OnPropertyChanged(nameof(Name));
}

/// <summary>
/// The look panel: a choice of how calendar entries are drawn on the plan (grey or navy). Only the
/// plan page changes; the calendar itself stays as it is.
/// </summary>
public sealed class PlanLookPicker : ObservableObject
{
    private readonly Func<string, string?> _apply;
    private bool _isOpen;
    private string _message = string.Empty;

    public PlanLookPicker(Func<string, string?> apply)
    {
        _apply = apply;
        CloseCommand = new RelayCommand(Close);
        foreach (var look in PlanBusyLook.All) Options.Add(new PlanLookOption(look, Pick));
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    public ObservableCollection<PlanLookOption> Options { get; } = [];

    public RelayCommand CloseCommand { get; }

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    internal void ForgetSaid() => Message = string.Empty;

    public void Open(string current)
    {
        Mark(current);
        Message = string.Empty;
        IsOpen = true;
    }

    public void Close()
    {
        IsOpen = false;
        Message = string.Empty;
    }

    internal void RefreshText()
    {
        foreach (var option in Options) option.RefreshText();
    }

    private void Pick(string key)
    {
        if (_apply(key) is { } failure)
        {
            Message = failure;
            return;
        }

        Mark(key);
    }

    private void Mark(string key)
    {
        foreach (var option in Options) option.IsSelected = option.Key == key;
    }
}

/// <summary>One look in the panel: a sample entry drawn that way, and its name.</summary>
public sealed class PlanLookOption : ObservableObject
{
    private readonly PlanBusyLook _look;
    private bool _isSelected;

    public PlanLookOption(PlanBusyLook look, Action<string> pick)
    {
        _look = look;
        PickCommand = new RelayCommand(() => pick(look.Key));
    }

    public string Key => _look.Key;

    public string Fill => _look.Fill;

    public string Line => _look.Line;

    public string? Bar => _look.Bar;

    public bool HasBar => _look.HasBar;

    public string Ink => _look.Ink;

    public string TimeInk => _look.TimeInk;

    public Thickness TextMargin => _look.TextMargin;

    public string Name => Localizer.Get("Plan.Look." + _look.Key);

    public RelayCommand PickCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    internal void RefreshText() => OnPropertyChanged(nameof(Name));
}
