using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 ruling (walk-through, 22:25): off the today page a reminder card no longer stays over the page. A card that
/// was already shown folds into the "N 条提醒" button above the cards; a new card still pops up and folds after the time chosen in
/// 提醒设置 (10 seconds at first) or when the student clicks somewhere else. On the today page every card stays,
/// unless the assistant panel is open (W23, real window 12-24): then the next 7 days needs the width, and the page's own
/// "N 条提醒" button stands for the folded cards.
/// User, 12-24: an important card (<see cref="ReminderNotice.IsImportant"/>) has a time of its own, at first none: it does not go by
/// itself, by a click elsewhere or by another page, but waits for 知道了, or for what the student does about it. So that it never stands in the way, the arrow on a card folds the
/// cards at once; that answers nothing, and what was folded by hand stays folded on the next page.
/// User, 12-24 (「蹦出三种不同的东西，我却收不起来」): the today page's button folds every card or brings every card out, and nothing else, while there are cards. There the cards
/// lie over nothing, so what the student brought out stays out until it is answered or folded.
/// </summary>
public sealed partial class ShellViewModel
{
    private int SecondsOf(bool important) => important ? NotifyPrefs.ImportantSeconds : NotifyPrefs.CardSeconds;

    /// <summary>This card waits for the student: its kind does not fold by itself.</summary>
    private bool Stays(ReminderCard card) => SecondsOf(card.Notice.IsImportant) == 0;

    // one for the plain cards and one for the important ones: each kind has its own time
    private DispatcherTimer? _foldTimer;
    private DispatcherTimer? _importantTimer;

    /// <summary>The today page itself, not under settings or the reader.</summary>
    private bool OnTodayPage => _page == NavPage.Today && !SettingsOpen && Reader is not { IsOpen: true };

    /// <summary>The today page with its whole width: the cards stay there.</summary>
    public bool RemindersAtHome => OnTodayPage && !_assistantOpen;

    /// <summary>How many reminders the folded button stands for (the cards and the ones that did not fit).</summary>
    public int FoldedReminderCount => RemindersAtHome ? 0 : DueReminders.Count(c => !c.IsOut) + (DueReminders.Any(c => !c.IsOut) ? ReminderOverflow : 0);

    public bool HasFoldedReminders => FoldedReminderCount > 0;

    /// <summary>The button over a page's header. The today page has one of its own there; in the compact layout the open panel lies over it.</summary>
    public bool ShowFoldedReminders => HasFoldedReminders && (!OnTodayPage || _isCompact && _assistantOpen);

    public string FoldedRemindersText => FoldedReminderCount == 1
        ? Localizer.Get("Today.Reminders.One")
        : string.Format(Localizer.Get("Today.Reminders"), FoldedReminderCount);

    /// <summary>At least one card is on screen.</summary>
    public bool AnyReminderOut => DueReminders.Any(c => c.IsOut);

    /// <summary>
    /// One rule for the layer over the page column (the sign-in card, the prompt card, the reminder cards and 还有 N 条): while a
    /// list drops down where the layer stands, the whole layer makes way, and it comes back as it was when the list closes;
    /// nothing in it is dismissed or marked seen. The lists: the search list (line E, 2-2; the final package's walk, 12-24) and the
    /// reminder list of the today page (line D, 1-3), with the assistant panel open too (line C, 12-19).
    /// </summary>
    public bool ReminderLayerShown => !Search.ShowPanel && !Today.IsListOpen;

    /// <summary>The "还有 N 条" link only shows while cards are out.</summary>
    public bool ShowReminderMore => HasReminderOverflow && DueReminders.Any(c => c.IsOut);

    private RelayCommand? _unfoldReminders;

    /// <summary>The folded button: the cards come out again and fold back the same way.</summary>
    public RelayCommand UnfoldRemindersCommand => _unfoldReminders ??= new RelayCommand(() => PopReminders(DueReminders.ToList(), byStudent: true));

    /// <summary>The arrow on a card, or the today page's button: every card that is out goes into the button, which brings them all out again.</summary>
    private void FoldByHand()
    {
        StopFold();
        foreach (var card in DueReminders.Where(c => c.IsOut))
        {
            card.IsOut = false;
            card.FoldedByHand = true;
        }

        RaiseFold();
    }

    private RelayCommand? _reminderPill;

    /// <summary>The today page's own button: the cards fold, or all come out. With every card answered it opens and closes the list of today's reminders.</summary>
    public RelayCommand ReminderPillCommand => _reminderPill ??= new RelayCommand(() =>
    {
        if (Today.IsListOpen || DueReminders.Count == 0) Today.ToggleListCommand.Execute(null);
        else if (AnyReminderOut) FoldByHand();
        else UnfoldRemindersCommand.Execute(null);
    });

    /// <summary>What the next click on that button does: up folds or closes, down brings out or opens.</summary>
    public string ReminderPillGlyph => Today.IsListOpen || AnyReminderOut ? "\uE70E" : "\uE70D";

    public string ReminderPillTip => Localizer.Get(Today.IsListOpen ? "Tip.Close" : AnyReminderOut ? "Reminder.Fold" : DueReminders.Count > 0 ? "Reminder.Unfold" : "Reminder.ShowList");

    /// <summary>Off the today page: these cards come out, for the chosen time or until they are answered.</summary>
    private void PopReminders(IReadOnlyCollection<ReminderCard> cards, bool byStudent = false)
    {
        foreach (var card in cards)
        {
            card.IsOut = true;
            card.FoldedByHand = false;
        }

        // brought out by the student where they lie over nothing: they stay
        if (byStudent && OnTodayPage) StopFold();
        // a card that comes gives its own kind the whole time again; the other kind's time runs on
        else foreach (var important in cards.Select(c => c.Notice.IsImportant).Distinct().ToList()) TimeFold(important);
        RaiseFold();
    }

    /// <summary>The time of one kind starts again while a card of it is out and folds by itself; with none there is nothing to wait for.</summary>
    private void TimeFold(bool important)
    {
        var timer = important ? _importantTimer : _foldTimer;
        timer?.Stop();
        if (RemindersAtHome || SecondsOf(important) == 0 || !DueReminders.Any(c => c.IsOut && c.Notice.IsImportant == important)) return;
        timer ??= CreateFoldTimer(important);
        if (important) _importantTimer = timer;
        else _foldTimer = timer;
        if (timer is null) return;
        timer.Interval = TimeSpan.FromSeconds(SecondsOf(important));
        timer.Start();
    }

    private void StopFold()
    {
        _foldTimer?.Stop();
        _importantTimer?.Stop();
    }

    private DispatcherTimer? CreateFoldTimer(bool important)
    {
        try
        {
            var timer = new DispatcherTimer();
            timer.Tick += (_, _) => FoldTimeUp(important);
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

    /// <summary>The same for the important cards.</summary>
    public TimeSpan? ImportantFoldPending => _importantTimer is { IsEnabled: true } t ? t.Interval : null;

    /// <summary>The time of one kind is up: its cards fold, the others stay for theirs.</summary>
    public void FoldTimeUp(bool important)
    {
        (important ? _importantTimer : _foldTimer)?.Stop();
        if (RemindersAtHome || SecondsOf(important) == 0) return;
        foreach (var card in DueReminders.Where(c => c.Notice.IsImportant == important)) card.IsOut = false;
        RaiseFold();
    }

    /// <summary>The student clicked elsewhere: off the today page every card folds that does not wait for an answer.</summary>
    public void FoldReminders()
    {
        if (OnTodayPage) return; // there they lie over nothing
        StopFold();
        foreach (var card in DueReminders.Where(c => !Stays(c))) card.IsOut = false;
        RaiseFold();
    }

    /// <summary>A new card (from <see cref="CheckReminders"/>): it pops up wherever the student is.</summary>
    private void NewReminderCard(ReminderCard card) => PopReminders([card]);

    /// <summary>Back on the today page every card is out; leaving it, the cards already seen fold.</summary>
    private void SyncReminderFold()
    {
        if (RemindersAtHome)
        {
            StopFold();
            foreach (var card in DueReminders) card.IsOut = !card.FoldedByHand;
            RaiseFold();
        }
        else if (_wasAtHome)
        {
            StopFold();
            foreach (var card in DueReminders) card.IsOut = Stays(card) && !card.FoldedByHand;
            RaiseFold();
        }

        _wasAtHome = RemindersAtHome;
        OnPropertyChanged(nameof(ShowFoldedReminders)); // from the today page beside the assistant to another page nothing folds, only the button and the count under the cards change
        RaiseRest();
    }

    private void RaiseRest()
    {
        OnPropertyChanged(nameof(HasReminderOverflow));
        OnPropertyChanged(nameof(ReminderOverflowText));
        OnPropertyChanged(nameof(ShowReminderMore));
    }

    private bool _wasAtHome = true;

    // the height the folded button takes under a page's header row; 0 while it fits in that row (Fable, 12-19)
    private double _foldRow;

    /// <summary>The space under the reader's and the calendar's header, with the folded button's own row when it has one.</summary>
    public Avalonia.Thickness HeadGap16 => new(0, 0, 0, 16 + _foldRow);
    public Avalonia.Thickness HeadGap20 => new(0, 0, 0, 20 + _foldRow);

    /// <summary>
    /// Set by the view, which measures the header: above 0 the folded button lies in a row of its own under the header,
    /// and what the page shows moves down by this much, so the button covers nothing.
    /// </summary>
    public double FoldRow
    {
        get => _foldRow;
        set
        {
            if (Math.Abs(_foldRow - value) < 0.5) return;
            _foldRow = value;
            OnPropertyChanged(nameof(FoldRow));
            OnPropertyChanged(nameof(ReminderLayerMargin));
            RaiseHeadMargins();
        }
    }

    private void RaiseFold()
    {
        if (!TodayCardsAbove) _cardRow = 0; // measured afresh the next time
        OnPropertyChanged(nameof(TodayRowMargin));
        RaiseCards(); // the view measures the cards again, and the count under them follows
        OnPropertyChanged(nameof(FoldedReminderCount));
        OnPropertyChanged(nameof(HasFoldedReminders));
        OnPropertyChanged(nameof(ShowFoldedReminders));
        OnPropertyChanged(nameof(FoldedRemindersText));
        OnPropertyChanged(nameof(AnyReminderOut));
        OnPropertyChanged(nameof(TodayMakesRoom));
        OnPropertyChanged(nameof(ReminderPillGlyph));
        OnPropertyChanged(nameof(ReminderPillTip));
        OnPropertyChanged(nameof(ReminderLayerShown));
    }
}
