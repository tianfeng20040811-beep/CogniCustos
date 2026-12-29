using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 47, 3-4: the plan for 7 or 14 days. Two choices beside the title (a waiting draft is replaced only on the second
/// press), and with 14 days a tab for each week over the same seven columns. Every count on the page and the confirmation are
/// for the whole plan; only the grid shows one week.
/// </summary>
public sealed partial class StudyPlanViewModel
{
    private const int WeekDays = 7;

    private int _week;
    private PlanDaysOption? _armedDays;

    /// <summary>「7 天」 and 「14 天」: the one the plan on screen has is marked.</summary>
    public PlanDaysOption Days7 { get; }

    public PlanDaysOption Days14 { get; }

    /// <summary>「第 1 周 · 12/23–12/29 · 6 段」 and the week after it.</summary>
    public PlanWeekTab Week1 { get; }

    public PlanWeekTab Week2 { get; }

    /// <summary>The plan on screen has two weeks: the tabs show.</summary>
    public bool HasWeeks => ShowGrid && _plan is { Days: > WeekDays };

    /// <summary>How far the plan reaches (design 21, Y8).</summary>
    public string ReachText => Localizer.Get(_plan is { Days: > WeekDays } ? "Plan.FourteenDays" : "Plan.SevenDays");

    /// <summary>No task with a deadline in the two weeks a 7-day plan looks at, or the three of a 14-day one.</summary>
    public string EmptyTitle => Localizer.Get(_plan is { Days: > WeekDays } ? "Plan.Empty.Title.Long" : "Plan.Empty.Title");

    /// <summary>R5: one press writes both weeks, so the button says how many blocks that is.</summary>
    public string ConfirmText => _plan is { Days: > WeekDays }
        ? StudyPlanText.Counted("Plan.ConfirmWeeks", Chosen.Count, Chosen.Count)
        : Localizer.Get("Plan.Confirm");

    /// <summary>Nothing waits for a second press any more (discarding, or another number of days).</summary>
    private void Disarm()
    {
        DiscardArmed = false;
        if (_armedDays is not { } armed) return;
        _armedDays = null;
        armed.IsArmed = false;
        if (Message == ReplaceText(armed)) Message = string.Empty; // that sentence asked for the second press
    }

    private static string ReplaceText(PlanDaysOption option) => string.Format(Localizer.Get("Plan.Days.Replace"), option.Days);

    /// <summary>R1: plan again for that many days; with a draft waiting the first press only says that it will be replaced.</summary>
    private void PickDays(PlanDaysOption option)
    {
        if (_plan is not { } plan || option.Days == plan.Days)
        {
            Disarm();
            return;
        }

        if (plan.IsStaged && !option.IsArmed)
        {
            Disarm();
            _armedDays = option;
            option.IsArmed = true;
            SetMessage(ReplaceText(option), notice: true);
            return;
        }

        Disarm();
        (StudyPlanSnapshot? Plan, string? Failure) result;
        try
        {
            result = _source.PlanStudyFor(option.Days);
        }
        catch (Exception ex)
        {
            result = (null, ex.Message);
        }

        if (result.Plan is null)
        {
            Message = result.Failure ?? Localizer.Get("Plan.Error.Unsupported");
            return;
        }

        Show(result.Plan);
        if (result.Plan.IsStaged) Changed?.Invoke();
    }

    private void ShowWeek(int week)
    {
        if (_plan is not { } plan || week == _week || week * WeekDays >= plan.Days) return;
        Disarm();
        _week = week;
        FillDays(plan);
        Relayout();
        NotifyWeeks();
    }

    /// <summary>The columns of the week on screen.</summary>
    private void FillDays(StudyPlanSnapshot plan)
    {
        if (_week * WeekDays >= plan.Days) _week = 0;
        Days.Clear();
        for (var i = _week * WeekDays; i < Math.Min(plan.Days, (_week + 1) * WeekDays); i++) Days.Add(BuildDay(plan, plan.From.Date.AddDays(i)));
    }

    /// <summary>A block a confirmation would write but cannot: over the calendar, against the guidance, after the deadline.</summary>
    private bool StopsConfirm(PlanBlock block) => block.Chosen && !block.Off && !IsOver(block) && (block.ConflictWith ?? block.Issue) is not null;

    private static int WeekOf(StudyPlanSnapshot plan, PlanBlock block) => (block.Date.Date - plan.From.Date).Days / WeekDays;

    /// <summary>A plan opens on the first week that has something to put right, else on this week.</summary>
    private int FirstWeekToShow(StudyPlanSnapshot plan) =>
        plan.Blocks.Where(StopsConfirm).Select(b => WeekOf(plan, b)).Where(w => w * WeekDays < plan.Days).DefaultIfEmpty(0).Min();

    private void NotifyWeeks()
    {
        foreach (var option in new[] { Days7, Days14 }) option.Show(_plan?.Days == option.Days);
        foreach (var tab in new[] { Week1, Week2 })
        {
            if (_plan is not { } plan || tab.Index * WeekDays >= plan.Days) continue;
            var from = plan.From.Date.AddDays(tab.Index * WeekDays);
            var blocks = Chosen.Where(b => WeekOf(plan, b) == tab.Index).ToList();
            tab.Show(from, from.AddDays(WeekDays - 1), blocks.Count, blocks.Count(StopsConfirm), tab.Index == _week);
        }

        OnPropertyChanged(nameof(HasWeeks));
        OnPropertyChanged(nameof(ReachText));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(ConfirmText));
    }
}

/// <summary>Design 47, 3-4 R1: "7 天" or "14 天" beside the plan's title.</summary>
public sealed class PlanDaysOption : ObservableObject
{
    private bool _active;
    private bool _armed;

    public PlanDaysOption(int days, Action<PlanDaysOption> pick)
    {
        Days = days;
        PickCommand = new RelayCommand(() => pick(this));
    }

    public int Days { get; }

    public RelayCommand PickCommand { get; }

    /// <summary>The plan on screen has this many days.</summary>
    public bool IsActive => _active;

    /// <summary>Pressed once over a waiting draft: the next press replaces it.</summary>
    public bool IsArmed
    {
        get => _armed;
        internal set
        {
            if (!Set(ref _armed, value)) return;
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(SpokenText));
        }
    }

    public string Text => string.Format(Localizer.Get(_armed ? "Plan.Days.Armed" : "Plan.Days"), Days);

    /// <summary>For a screen reader: the marked one says so in words.</summary>
    public string SpokenText => _active ? string.Format(Localizer.Get("Plan.Days.Now"), Text) : Text;

    internal void Show(bool active)
    {
        _active = active;
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(SpokenText));
    }
}

/// <summary>Design 47, 3-4 R4: one week of a 14-day plan: its dates, its blocks, and how many of them stop the confirmation.</summary>
public sealed class PlanWeekTab : ObservableObject
{
    public PlanWeekTab(int index, Action<int> show)
    {
        Index = index;
        PickCommand = new RelayCommand(() => show(index));
    }

    public int Index { get; }

    public RelayCommand PickCommand { get; }

    public bool IsActive { get; private set; }

    /// <summary>「第 2 周 · 12/30–1/5 · 5 段 · 1 段要处理」.</summary>
    public string Text { get; private set; } = string.Empty;

    public string SpokenText => IsActive ? string.Format(Localizer.Get("Plan.Week.Now"), Text) : Text;

    internal void Show(DateTime from, DateTime to, int blocks, int problems, bool active)
    {
        Text = string.Join(" · ", new[]
        {
            string.Format(Localizer.Get("Plan.Week"), Index + 1),
            $"{StudyPlanText.ShortDate(from)}–{StudyPlanText.ShortDate(to)}",
            StudyPlanText.Counted("Plan.Week.Blocks", blocks, blocks),
            problems > 0 ? StudyPlanText.Counted("Plan.Week.Problems", problems, problems) : string.Empty,
        }.Where(p => p.Length > 0));
        IsActive = active;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(IsActive));
        OnPropertyChanged(nameof(SpokenText));
    }
}
