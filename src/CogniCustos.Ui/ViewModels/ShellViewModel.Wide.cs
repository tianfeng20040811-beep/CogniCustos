using CogniCustos.Ui.Localization;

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

    /// <summary>
    /// Real window 12-23, items 41 and 42: the today page's scroll area ends above the ask pill. The room for the pill used to be inside
    /// what scrolls, so until the page was scrolled to its end the pill lay over the cards and their buttons.
    /// </summary>
    public Avalonia.Thickness TodayScrollMargin => new(0, 0, 0, PageMargin.Bottom);

    public Avalonia.Thickness TodayContentMargin => new(CappedPageMargin.Left, CappedPageMargin.Top, CappedPageMargin.Right, 0);

    /// <summary>Study and the knowledge base share a grid: only the knowledge base is capped.</summary>
    public Avalonia.Thickness StudyPageMargin => IsKnowledgePage ? CappedPageMargin : PageMargin;

    /// <summary>12-10 ruling: on the today page the reminder cards take a column of their own (360 + 20) instead of
    /// covering the next 7 days and its buttons; the column goes when the cards do. Other pages keep the cards on top.</summary>
    public const double ReminderColumn = 380;

    /// <summary>12-10 ruling: below this content width the notes go under to-confirm.</summary>
    public const double TodayStackBelow = 700;

    /// <summary>12-10 ruling: a to-confirm card narrower than this puts its buttons on a line of their own.</summary>
    public const double PendingButtonsBelowWidth = 640;

    public bool TodayMakesRoom => HasDueReminders && RemindersAtHome && AnyReminderOut;

    /// <summary>12-10 ruling (second): only the next 7 days gives up the reminder column; the row under it is full width.</summary>
    private double TodayContentWidth => Math.Max(0, _pageAreaWidth - PageMargin.Left - PageMargin.Right - 2 * WideInset);

    /// <summary>
    /// 12-24: beside the open assistant panel the 7 days needs the whole width (W23), and a card that waits for the student's answer does
    /// not fold: there the cards that are out lie above the 7 days, which begins under them, and never over it.
    /// </summary>
    public bool TodayCardsAbove => OnTodayPage && !RemindersAtHome && AnyReminderOut && !Today.IsListOpen; // the list takes the cards' place: no empty room under it

    /// <summary>
    /// User, 12-24 (「怎么跑上面去了」, and of the small cards 「我挺喜欢那种的」): above the 7 days the cards stay small and lie side by side, as wide together as the 7 days.
    /// Beside the 7 days, and over the other pages, they stand under each other, 360 wide.
    /// </summary>
    public double ReminderLayerWidth => TodayCardsAbove ? Math.Max(360, TodayContentWidth - (_isCompact && _assistantOpen ? 360 : 0)) : 360;

    public const double CardGap = 10;

    /// <summary>A card's three buttons in one line need this much: 去日历 完成 知道了, "Open calendar" "Done" "Got it".</summary>
    private static double NarrowestCard => Localizer.Current switch { Localizer.Chinese => 232, Localizer.English => 276, _ => 292 };

    /// <summary>So many cards lie side by side; the others are behind "还有 N 条提醒". 0: they stand under each other.</summary>
    public int CardsInRow
    {
        get
        {
            var fit = TodayCardsAbove ? (int)((ReminderLayerWidth + CardGap) / (NarrowestCard + CardGap)) : 0;
            return fit < 2 ? 0 : Math.Min(fit, RemindersShown);
        }
    }

    private void RaiseCards()
    {
        var (row, at) = (CardsInRow, 0);
        var beside = Math.Min(row, DueReminders.Count(c => c.IsOut));
        foreach (var card in DueReminders)
        {
            card.IsBehind = row > 0 && card.IsOut && at++ >= row;
            card.IsNarrow = beside > 1 && (ReminderLayerWidth + CardGap) / beside - CardGap < 340;
        }

        OnPropertyChanged(nameof(CardsInRow));
        OnPropertyChanged(nameof(ReminderLayerWidth));
        OnPropertyChanged(nameof(ReminderLayerMargin));
        RaiseRest();
    }

    private double _cardRow;

    /// <summary>Set by the view, which measures the cards: how far the 7 days moves down for them.</summary>
    public double CardRow
    {
        get => _cardRow;
        set
        {
            if (Math.Abs(_cardRow - value) < 0.5) return;
            _cardRow = value;
            OnPropertyChanged(nameof(TodayRowMargin));
        }
    }

    private double _todayScrollY;
    private double _askPillHeight;

    /// <summary>The today page's scroll offset; the reminder cards beside the 7 days move with it.</summary>
    public void SetTodayScroll(double y)
    {
        if (Math.Abs(y - _todayScrollY) < 0.01) return;
        _todayScrollY = y;
        OnPropertyChanged(nameof(ReminderLayerMargin));
        OnPropertyChanged(nameof(SearchMargin));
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
    public Avalonia.Thickness TodayRowMargin => new(0, 28 + _foldRow + (TodayCardsAbove ? _cardRow : 0), TodayMakesRoom ? ReminderColumn : 0, 0);

    public bool TodayStacked => _pageAreaWidth > 0 && TodayContentWidth < TodayStackBelow;
    public int TodayNotesColumn => TodayStacked ? 0 : 2;
    public int TodayNotesRow => TodayStacked ? 1 : 0;
    public int TodayPendingSpan => TodayStacked ? 3 : 1;
    public Avalonia.Thickness TodayNotesMargin => new(0, TodayStacked ? 28 : 0, 0, 0);

    private double PendingCardWidth => TodayStacked ? TodayContentWidth : (TodayContentWidth - 28) * 1.6 / 2.6;

    /// <summary>The to-confirm row puts its buttons under the facts so the two never overlap.</summary>
    public bool PendingButtonsBelow => _pageAreaWidth > 0 && PendingCardWidth < PendingButtonsBelowWidth;

    /// <summary>
    /// The reminder drawer (was a fixed 0,84,40,0). R2d, as the cards: in the compact layout the open assistant panel lies
    /// over the page, so the list moves 360 to the left of it (line C, 12-19).
    /// </summary>
    public Avalonia.Thickness ReminderDrawerMargin => new(0, 84, 40 + (_isCompact && _assistantOpen ? 360 : 0) + RightShift, 0);

    private void WireWide()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CurrentPage) or nameof(SettingsOpen) or nameof(IsKnowledgePage) or nameof(AssistantOpen) or nameof(HasDueReminders))
                RaiseWide();
            if (e.PropertyName is nameof(CurrentPage) or nameof(SettingsOpen) or nameof(AssistantOpen)) SyncReminderFold();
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
        OnPropertyChanged(nameof(TodayScrollMargin));
        OnPropertyChanged(nameof(TodayContentMargin));
        OnPropertyChanged(nameof(StudyPageMargin));
        OnPropertyChanged(nameof(SearchMargin));
        OnPropertyChanged(nameof(ReminderDrawerMargin));
        RaiseCards();
        foreach (var name in new[] { nameof(TodayMakesRoom), nameof(TodayRowMargin), nameof(TodayStacked), nameof(TodayNotesColumn), nameof(TodayNotesRow),
                     nameof(TodayPendingSpan), nameof(TodayNotesMargin), nameof(PendingButtonsBelow) })
            OnPropertyChanged(name);
    }
}
