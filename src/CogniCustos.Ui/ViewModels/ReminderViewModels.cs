using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One row of the Today list (design 12, R10; plan B5, proposal case T9); rows with <see cref="Reminding"/>
/// are the reminder cards.
/// </summary>
/// <param name="Key">The same key for the same item, time and phase, so one reminder is shown once (3.3).</param>
/// <param name="Kind"><see cref="ReminderCard.BlockKind"/> or <see cref="ReminderCard.TaskKind"/>.</param>
/// <param name="At">When the block starts (an all-day one: its day), or when the task is due (local time).</param>
/// <param name="End">When the block ends; null for a task or a block without an end.</param>
/// <param name="Phase">One of the phases of 6.2; empty: a block counts as starting soon, a task as due today.</param>
/// <param name="ItemRef">The calendar item it comes from ("entry:12", "deadline:7").</param>
/// <param name="Reminding">In its window now and not dismissed: a card.</param>
/// <param name="Timed">Null: a clock time other than 00:00 means it has one.</param>
/// <param name="Priority">Card order, smaller first.</param>
/// <param name="OverdueDays">Today minus the due day; 0 when not overdue.</param>
/// <param name="Link">Design 26: a calendar entry's class link; null for a task, a waiting item or an entry without one.</param>
public sealed record ReminderNotice(
    string Key, string Kind, string Title, DateTime At, DateTime? End,
    string Phase = "", string ItemRef = "", bool Reminding = true, bool? Timed = null,
    int Priority = 0, int OverdueDays = 0, string? ProposalId = null, LinkView? Link = null)
{
    public const string Later = "later", Soon = "soon", Started = "started", AllDayToday = "allday-today", Before = "before",
        DueTomorrow = "due-tomorrow", DueToday = "due-today", Overdue = "overdue";

    public bool IsOverdue => Phase == Overdue;
}

/// <summary>
/// One reminder on screen. It stays until the student dismisses it or opens it, or its window passes: a
/// reminder that went away by itself after a few seconds, like a toast, could be missed. Each check
/// updates it in place (R7): a renamed item keeps its card.
/// </summary>
public sealed class ReminderCard : ObservableObject
{
    public const string BlockKind = "block";
    public const string TaskKind = "task";

    /// <summary>Design 12, O7: something still waiting in To confirm.</summary>
    public const string WaitingKind = "waiting";

    private readonly Func<DateTime> _today;

    private readonly bool _canComplete;

    public ReminderCard(ReminderNotice notice, Action<ReminderCard> dismiss, Action<ReminderCard> open, Func<DateTime>? today = null,
        Action<ReminderCard>? complete = null, Action<ReminderCard>? join = null)
    {
        _canJoin = join is not null;
        JoinCommand = new RelayCommand(() => join?.Invoke(this));
        Notice = notice;
        _today = today ?? (() => DateTime.Today);
        DismissCommand = new RelayCommand(() => dismiss(this));
        OpenCommand = new RelayCommand(() => open(this));
        _canComplete = complete is not null;
        DoneCommand = new RelayCommand(() => complete?.Invoke(this));
        RefreshText();
    }

    /// <summary>Design 12, F14: a deadline's card can tick the task off ("deadline:7" is task 7).</summary>
    public bool HasDone => _canComplete && !IsBlock && !IsWaiting && TaskId is not null;

    public string? TaskId => Notice.ItemRef.StartsWith("deadline:", StringComparison.Ordinal) ? Notice.ItemRef["deadline:".Length..] : null;

    public RelayCommand DoneCommand { get; }

    private readonly bool _canJoin;

    /// <summary>Design 26, section 4: an entry's card with a class link has 进入课堂 and the link's host beside it.</summary>
    public bool HasLink => _canJoin && IsBlock && Notice.Link is not null;

    public string LinkHost => Notice.Link?.Host ?? string.Empty;

    public string JoinText => Localizer.Get("Link.Join");

    public RelayCommand JoinCommand { get; }

    public ReminderNotice Notice { get; private set; }

    private bool _isOut = true;

    /// <summary>12-10 walk-through ruling: false while the card is folded into the "N 条提醒" button (off the today page).</summary>
    public bool IsOut
    {
        get => _isOut;
        set => Set(ref _isOut, value);
    }

    public string Key => Notice.Key;

    public string Title => Notice.Title;

    public bool IsBlock => Notice.Kind == BlockKind;

    public bool IsWaiting => Notice.Kind == WaitingKind;

    /// <summary>The heading line of 5.1: "日程马上开始", "任务已逾期", …</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>The time line, word for word the reminder list's (WhenText.Standalone).</summary>
    public string When { get; private set; } = string.Empty;

    /// <summary>Every card leads to its day on the calendar (R8).</summary>
    public string OpenLabel { get; private set; } = string.Empty;

    public RelayCommand DismissCommand { get; }

    public RelayCommand OpenCommand { get; }

    /// <summary>The newest version of the same reminder: name, time and heading follow.</summary>
    public void Update(ReminderNotice notice)
    {
        Notice = notice;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(IsBlock));
        OnPropertyChanged(nameof(HasDone));
        OnPropertyChanged(nameof(HasLink));
        OnPropertyChanged(nameof(LinkHost));
        RefreshText();
    }

    /// <summary>Worded in the current language; called again after a language switch and each check.</summary>
    public void RefreshText()
    {
        Heading = Localizer.Get(HeadingKey(Notice));
        When = WhenText.Standalone(Notice, _today());
        OpenLabel = Localizer.Get(IsWaiting ? "Reminder.OpenInbox" : "Reminder.OpenCalendar");
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(When));
        OnPropertyChanged(nameof(OpenLabel));
        OnPropertyChanged(nameof(JoinText));
    }

    public static string HeadingKey(ReminderNotice notice) => notice.Kind == WaitingKind ? "Reminder.Waiting" : notice.Phase switch
    {
        ReminderNotice.Started => "Reminder.Block.Started",
        ReminderNotice.AllDayToday => "Reminder.Block.AllDay",
        ReminderNotice.Before => "Reminder.Block.Tomorrow",
        ReminderNotice.Overdue => "Reminder.Task.Overdue",
        _ => notice.Kind == BlockKind ? "Reminder.Block" : "Reminder.Task",
    };

    /// <summary>The time line as the cards and the list write it (kept for older callers).</summary>
    public static string Describe(ReminderNotice notice, DateTime today) => WhenText.Standalone(notice, today);
}
