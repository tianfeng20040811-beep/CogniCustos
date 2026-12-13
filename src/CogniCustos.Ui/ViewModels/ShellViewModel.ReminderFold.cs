using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 ruling (walk-through, 22:25): off the today page a reminder card no longer stays over the page. A card that
/// was already shown folds into the "N 条提醒" button above the cards; a new card still pops up and folds after
/// <see cref="ReminderPopSeconds"/> seconds or when the student clicks somewhere else. On the today page every card stays.
/// </summary>
public sealed partial class ShellViewModel
{
    public const int ReminderPopSeconds = 10;

    private DispatcherTimer? _foldTimer;

    /// <summary>The today page itself (not under settings or the reader): the cards stay there.</summary>
    public bool RemindersAtHome => _page == NavPage.Today && !SettingsOpen && Reader is not { IsOpen: true };

    /// <summary>How many reminders the folded button stands for (the cards and the ones that did not fit).</summary>
    public int FoldedReminderCount => RemindersAtHome ? 0 : DueReminders.Count(c => !c.IsOut) + (DueReminders.Any(c => !c.IsOut) ? ReminderOverflow : 0);

    public bool HasFoldedReminders => FoldedReminderCount > 0;

    public string FoldedRemindersText => FoldedReminderCount == 1
        ? Localizer.Get("Today.Reminders.One")
        : string.Format(Localizer.Get("Today.Reminders"), FoldedReminderCount);

    /// <summary>At least one card is on screen.</summary>
    public bool AnyReminderOut => DueReminders.Any(c => c.IsOut);

    /// <summary>The "还有 N 条" link only shows while cards are out.</summary>
    public bool ShowReminderMore => HasReminderOverflow && DueReminders.Any(c => c.IsOut);

    private RelayCommand? _unfoldReminders;

    /// <summary>The folded button: the cards come out again and fold back the same way.</summary>
    public RelayCommand UnfoldRemindersCommand => _unfoldReminders ??= new RelayCommand(() => PopReminders(DueReminders.ToList()));

    /// <summary>Off the today page: these cards come out for <see cref="ReminderPopSeconds"/> seconds.</summary>
    private void PopReminders(IReadOnlyCollection<ReminderCard> cards)
    {
        foreach (var card in cards) card.IsOut = true;
        if (!RemindersAtHome && cards.Count > 0)
        {
            _foldTimer ??= CreateFoldTimer();
            _foldTimer?.Stop();
            _foldTimer?.Start();
        }

        RaiseFold();
    }

    private DispatcherTimer? CreateFoldTimer()
    {
        try
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(ReminderPopSeconds) };
            timer.Tick += (_, _) => FoldReminders();
            return timer;
        }
        catch (InvalidOperationException)
        {
            return null; // no UI thread (the command-line runs): nothing is on screen to fold
        }
    }

    /// <summary>The fold is waiting: cards popped up off the today page and the timer runs (for the interface tests,
    /// whose headless dispatcher does not run timers).</summary>
    public TimeSpan? ReminderFoldPending => _foldTimer is { IsEnabled: true } t ? t.Interval : null;

    /// <summary>The time is up, or the student clicked elsewhere: off the today page every card folds.</summary>
    public void FoldReminders()
    {
        _foldTimer?.Stop();
        if (RemindersAtHome) return;
        foreach (var card in DueReminders) card.IsOut = false;
        RaiseFold();
    }

    /// <summary>A new card (from <see cref="CheckReminders"/>): it pops up wherever the student is.</summary>
    private void NewReminderCard(ReminderCard card) => PopReminders([card]);

    /// <summary>Back on the today page every card is out; leaving it, the cards already seen fold.</summary>
    private void SyncReminderFold()
    {
        if (RemindersAtHome)
        {
            _foldTimer?.Stop();
            foreach (var card in DueReminders) card.IsOut = true;
            RaiseFold();
        }
        else if (_wasAtHome)
        {
            FoldReminders();
        }

        _wasAtHome = RemindersAtHome;
    }

    private bool _wasAtHome = true;

    private void RaiseFold()
    {
        OnPropertyChanged(nameof(FoldedReminderCount));
        OnPropertyChanged(nameof(HasFoldedReminders));
        OnPropertyChanged(nameof(FoldedRemindersText));
        OnPropertyChanged(nameof(ShowReminderMore));
        OnPropertyChanged(nameof(AnyReminderOut));
    }
}
