namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 24, R2f2: on a very wide window, today, tasks, the knowledge base, AI notes and to-confirm stop at 1440
/// logical pixels and sit in the middle; the search box, the reminder drawer and the reminder cards follow the page's
/// right edge. The other pages are not capped.
/// </summary>
public sealed partial class ShellViewModel
{
    public const double MaxContentWidth = 1440;

    private double _pageAreaWidth;

    /// <summary>The view's measurement of the page area (the column between the navigation and the assistant).</summary>
    public void SetPageAreaWidth(double width)
    {
        if (Math.Abs(width - _pageAreaWidth) < 0.01) return;
        _pageAreaWidth = width;
        RaiseWide();
    }

    /// <summary>What each side gives up so the content is at most 1440 wide (the 40 margins are outside it).</summary>
    public double WideInset => Math.Max(0, Math.Floor((_pageAreaWidth - 80 - MaxContentWidth) / 2));

    /// <summary>A capped page is the one shown: not settings, not the reader over it.</summary>
    private bool CappedPageShown => !SettingsOpen && Reader is not { IsOpen: true }
                                     && _page is NavPage.Today or NavPage.Tasks or NavPage.Knowledge or NavPage.Sandbox or NavPage.Inbox;

    private double RightShift => CappedPageShown ? WideInset : 0;

    /// <summary>The margin of a capped page: the usual one, wider on both sides past 1440.</summary>
    public Avalonia.Thickness CappedPageMargin
    {
        get
        {
            var m = PageMargin;
            return new(m.Left + WideInset, m.Top, m.Right + WideInset, m.Bottom);
        }
    }

    /// <summary>Study and the knowledge base share a grid: only the knowledge base is capped.</summary>
    public Avalonia.Thickness StudyPageMargin => IsKnowledgePage ? CappedPageMargin : PageMargin;

    /// <summary>12-10 ruling: on the today page the reminder cards take a column of their own (360 + 20) instead of
    /// covering the next 7 days and its buttons; the column goes when the cards do. Other pages keep the cards on top.</summary>
    public const double ReminderColumn = 380;

    /// <summary>12-10 ruling: below this content width the notes go under to-confirm.</summary>
    public const double TodayStackBelow = 700;

    /// <summary>12-10 ruling: a to-confirm card narrower than this puts its buttons on a line of their own.</summary>
    public const double PendingButtonsBelowWidth = 640;

    public bool TodayMakesRoom => HasDueReminders && _page == NavPage.Today && !SettingsOpen && Reader is not { IsOpen: true };

    /// <summary>12-10 ruling (second): only the next 7 days gives up the reminder column; the row under it is full width.</summary>
    private double TodayContentWidth => Math.Max(0, _pageAreaWidth - PageMargin.Left - PageMargin.Right - 2 * WideInset);

    private double _todayScrollY;
    private double _askPillHeight;

    /// <summary>The today page's scroll offset; the reminder cards beside the 7 days move with it.</summary>
    public void SetTodayScroll(double y)
    {
        if (Math.Abs(y - _todayScrollY) < 0.01) return;
        _todayScrollY = y;
        OnPropertyChanged(nameof(ReminderLayerMargin));
    }

    /// <summary>The ask pill grows with its text; the pages keep that much free at the bottom.</summary>
    public void SetAskPillHeight(double height)
    {
        if (Math.Abs(height - _askPillHeight) < 0.5) return;
        _askPillHeight = height;
        OnPropertyChanged(nameof(PageMargin));
        RaiseWide();
    }

    /// <summary>The next 7 days gives up the reminder column.</summary>
    public Avalonia.Thickness TodayRowMargin => new(0, 28, TodayMakesRoom ? ReminderColumn : 0, 0);

    public bool TodayStacked => _pageAreaWidth > 0 && TodayContentWidth < TodayStackBelow;
    public int TodayNotesColumn => TodayStacked ? 0 : 2;
    public int TodayNotesRow => TodayStacked ? 1 : 0;
    public int TodayPendingSpan => TodayStacked ? 3 : 1;
    public Avalonia.Thickness TodayNotesMargin => new(0, TodayStacked ? 28 : 0, 0, 0);

    private double PendingCardWidth => TodayStacked ? TodayContentWidth : (TodayContentWidth - 28) * 1.6 / 2.6;

    /// <summary>The to-confirm row puts its buttons under the facts so the two never overlap.</summary>
    public bool PendingButtonsBelow => _pageAreaWidth > 0 && PendingCardWidth < PendingButtonsBelowWidth;

    /// <summary>The reminder drawer (was a fixed 0,84,40,0).</summary>
    public Avalonia.Thickness ReminderDrawerMargin => new(0, 84, 40 + RightShift, 0);

    private void WireWide()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CurrentPage) or nameof(SettingsOpen) or nameof(IsKnowledgePage) or nameof(AssistantOpen) or nameof(HasDueReminders))
                RaiseWide();
            if (e.PropertyName is nameof(CurrentPage) or nameof(SettingsOpen)) SyncReminderFold();
        };
        Reader.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ReaderViewModel.IsOpen)) return;
            RaiseWide();
            SyncReminderFold();
        };
    }

    private void RaiseWide()
    {
        OnPropertyChanged(nameof(WideInset));
        OnPropertyChanged(nameof(CappedPageMargin));
        OnPropertyChanged(nameof(StudyPageMargin));
        OnPropertyChanged(nameof(SearchMargin));
        OnPropertyChanged(nameof(ReminderDrawerMargin));
        OnPropertyChanged(nameof(ReminderLayerMargin));
        foreach (var name in new[] { nameof(TodayMakesRoom), nameof(TodayRowMargin), nameof(TodayStacked), nameof(TodayNotesColumn), nameof(TodayNotesRow),
                     nameof(TodayPendingSpan), nameof(TodayNotesMargin), nameof(PendingButtonsBelow) })
            OnPropertyChanged(name);
    }
}
