using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One day cell in the calendar grid.</summary>
public sealed class CalendarDay : ObservableObject
{
    private string _number = string.Empty;
    private bool _inMonth;
    private bool _isToday;

    public string Number
    {
        get => _number;
        set => Set(ref _number, value);
    }

    public bool InMonth
    {
        get => _inMonth;
        set
        {
            if (!Set(ref _inMonth, value)) return;
            OnPropertyChanged(nameof(TextOpacity));
        }
    }

    /// <summary>Days outside the shown month are dimmed, like the mock.</summary>
    public double TextOpacity => _inMonth ? 1 : 0.45;

    public bool IsToday
    {
        get => _isToday;
        set => Set(ref _isToday, value);
    }

    public DateTime Date { get; set; }

    private int _entryCount;
    private bool _isSelected;

    /// <summary>How many entries fall on this day (shown as a small count under the number).</summary>
    public int EntryCount
    {
        get => _entryCount;
        set
        {
            if (!Set(ref _entryCount, value)) return;
            OnPropertyChanged(nameof(HasEntries));
            OnPropertyChanged(nameof(EntryCountText));
        }
    }

    public bool HasEntries => _entryCount > 0;

    /// <summary>
    /// What waits under To confirm on this day. Real window, 12-24 (W5): beside the open assistant the month draws no chips, and a day with nothing but a
    /// waiting item looked empty. An open circle and a number stand beside the calendar's own "● 1", on one line whatever the language (W25: "待确认 2" took two
    /// lines, and "重叠" under it was cut); the hover says it in words and names what waits, as the chip does in a wide month.
    /// </summary>
    public int WaitingCount { get; init; }

    public bool HasWaiting => WaitingCount > 0;

    public string WaitingText => HasWaiting ? "○ " + WaitingCount.ToString(CultureInfo.InvariantCulture) : string.Empty;

    public string? WaitingTip { get; init; }

    public string EntryCountText => _entryCount > 0 ? "● " + _entryCount.ToString(CultureInfo.InvariantCulture) : string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    /// <summary>Clicking the cell selects the day (set by the owning calendar).</summary>
    public RelayCommand? SelectCommand { get; set; }

    /// <summary>How many entry titles a month cell shows before it says "+N".</summary>
    public const int MaxChips = 2;

    /// <summary>The first items of the day in the order of R4 (deadlines first); the calendar page shows them in the cell.</summary>
    public IReadOnlyList<DayChip> Chips { get; init; } = [];

    /// <summary>Everything on the day, what waits under To confirm too (real window 12-23, item 35: the third one, waiting, was neither shown nor counted).</summary>
    public int AllCount { get; init; }

    public bool HasMore => AllCount > Chips.Count && Chips.Count > 0;

    public string MoreText => "+" + (AllCount - Chips.Count).ToString(CultureInfo.InvariantCulture);

    public bool IsOtherDay => !_isToday;

    /// <summary>Design 58: an overlap on this day: the count (all a narrow month shows) turns amber and bold.</summary>
    public bool HasClash { get; init; }

    /// <summary>Design 58: one word at most beside the number: 重叠 when no chip shows the overlap, or else 较满.</summary>
    public string Mark { get; init; } = string.Empty;

    public bool HasMark => Mark.Length > 0;

    public bool MarkIsClash { get; init; }

    /// <summary>The word in a narrow month, under the count: no chip is drawn there, so any overlap says it.</summary>
    public string NarrowMark { get; init; } = string.Empty;

    public bool HasNarrowMark => NarrowMark.Length > 0;

    /// <summary>Design 58: the hover on the day, away from its chips; null when the day has nothing to say.</summary>
    public string? Tip { get; init; }

    /// <summary>What a screen reader says for the cell: its date; the hover text follows as the help text.</summary>
    public string SaidName => WhenText.Date(Date);
}

/// <summary>One entry in the selected day's list, with its own edit and two-step delete.</summary>
public sealed class CalendarEntryRow : ObservableObject
{
    private bool _deleteArmed;

    public CalendarEntryRow(CalendarEntry entry, Action<CalendarEntryRow> edit, Action<CalendarEntryRow> delete,
        Action<CalendarEntryRow>? join = null)
    {
        Entry = entry;
        _canJoin = join is not null;
        JoinCommand = new RelayCommand(() => join?.Invoke(this));
        EditCommand = new RelayCommand(() => edit(this));
        DeleteCommand = new RelayCommand(() =>
        {
            // first press arms, second press deletes: there is no undo yet
            if (!_deleteArmed)
            {
                DeleteArmed = true;
                return;
            }

            delete(this);
        });
        CancelDeleteCommand = new RelayCommand(() => DeleteArmed = false);
    }

    public CalendarEntry Entry { get; }

    public string Title => Entry.Title;

    /// <summary>Design 48, 4-10 R3: the place, on its own line under the title; an entry without one takes no room for it.</summary>
    public bool HasPlace => !string.IsNullOrWhiteSpace(Entry.Place);

    public string PlaceText => HasPlace ? string.Format(Localizer.Get("Calendar.Entry.Place"), Entry.Place!.Trim()) : string.Empty;

    // a portal event may carry a date but no clock time; it is a real calendar entry that
    // happens to fill the day, not an entry with a broken "– –" time range
    public string TimeText => WhenText.InDay(CalendarItemView.FromEntry(Entry));

    public RelayCommand EditCommand { get; }

    public RelayCommand DeleteCommand { get; }

    public RelayCommand CancelDeleteCommand { get; }

    public string CancelText => Localizer.Get("Dialog.Cancel");

    public bool DeleteArmed
    {
        get => _deleteArmed;
        private set
        {
            if (!Set(ref _deleteArmed, value)) return;
            OnPropertyChanged(nameof(DeleteText));
            OnPropertyChanged(nameof(DeleteLabel));
        }
    }

    public string DeleteText => Localizer.Get(_deleteArmed ? "Calendar.Row.ConfirmDelete" : "Calendar.Row.Delete");

    public string EditText => Localizer.Get("Calendar.Row.Edit");

    /// <summary>What a screen reader says for the pencil and the bin: which entry (12-24), as on the tasks page.</summary>
    public string EditLabel => EditText + ": " + Title;
    public string DeleteLabel => DeleteText + ": " + Title;

    private readonly bool _canJoin;

    /// <summary>Design 26, section 4: an entry with a class link has 进入课堂 and the link's host beside it.</summary>
    public bool HasLink => _canJoin && Entry.Link is not null;

    public string LinkHost => Entry.Link?.Host ?? string.Empty;

    public string JoinText => Localizer.Get("Link.Join");

    public RelayCommand JoinCommand { get; }

    /// <summary>Design 31, R23: a study-plan block's material suggestions (two at most); empty for any other entry.</summary>
    public IReadOnlyList<PlanMaterialLink> Materials { get; init; } = [];

    public bool HasMaterials => Materials.Count > 0;

    /// <summary>
    /// Design 31, R13: what the source says this entry overlaps on its day; the row then shows <see cref="ClashMark"/> after its
    /// time, and the card's sentences when the mark is hovered.
    /// </summary>
    public IReadOnlyList<ClashInfo> Clashes { get; init; } = [];

    public bool HasClash => Clashes.Count > 0;

    public string ClashMark => Localizer.Get("Clash.Mark");

    public string ClashTip => string.Join("\n", ClashText.Lines(Clashes));

    /// <summary>Design 58: the hover on the row and on its title: the whole name; with an overlap, the time and with what too.</summary>
    public string Tip { get => _tip ?? Title; init => _tip = value; }

    private readonly string? _tip;
}

/// <summary>
/// One row of the selected day's list (design 12, 5.3): a calendar entry (its own row inside, unchanged) or an
/// open task's deadline with 完成 and 去任务页. A reminder brings the student here and marks its row.
/// </summary>
public sealed class CalendarDayRow : ObservableObject
{
    private bool _highlighted;

    public CalendarDayRow(CalendarItemView item, CalendarEntryRow? entry, RelayCommand? done, RelayCommand? openTasks)
    {
        Item = item;
        Entry = entry;
        DoneCommand = done;
        OpenTasksCommand = openTasks;
    }

    public CalendarItemView Item { get; }

    public string Ref => Item.Ref;

    public bool IsEntry => !Item.IsDeadline && !Item.Waiting;

    public bool IsDeadline => Item.IsDeadline && !Item.Waiting;

    public bool IsWaiting => Item.Waiting;

    public bool IsNotWaiting => !Item.Waiting;

    /// <summary>Design 12, F13: "待确认" in front of a waiting row.</summary>
    public string WaitingTag => Localizer.Get("Inbox.Title");

    /// <summary>A waiting row's only button: open To confirm.</summary>
    public RelayCommand? InboxCommand { get; init; }

    public string InboxLabel => Localizer.Get("Reminder.OpenInbox");

    /// <summary>The entry's own row (edit, two-step delete); null for a deadline.</summary>
    public CalendarEntryRow? Entry { get; }

    public string Title => Item.Title;

    public string When => WhenText.InDay(Item);

    public bool IsHighlighted
    {
        get => _highlighted;
        set => Set(ref _highlighted, value);
    }

    public RelayCommand? DoneCommand { get; }

    public RelayCommand? OpenTasksCommand { get; }

    public string DoneName => Localizer.Get("Tasks.MarkDone");

    public string OpenTasksName => Localizer.Get("Reminder.OpenTasks");

    /// <summary>Design 31, R23: the entry's study-plan suggestions (from its own row); empty for every other row.</summary>
    public IReadOnlyList<PlanMaterialLink> Materials => Entry?.Materials ?? [];

    /// <summary>
    /// Design 31, R13: a waiting row that overlaps something shows <see cref="ClashMark"/> after its time (an entry's mark is on the
    /// entry's own row); a deadline row never does, nor one on a day that is over (design 58, R9).
    /// </summary>
    public bool HasClash { get; init; }

    public string ClashMark => Localizer.Get("Clash.Mark");

    public string ClashTip => string.Join("\n", ClashText.Lines(Item.Clashes));

    /// <summary>Design 58: the hover on the row and on its title, as on an entry's own row.</summary>
    public string Tip => HasClash ? DayMarks.TipOf(Item) : Title;
}

/// <summary>One week row (always seven cells, so the grid never reflows).</summary>
public sealed class CalendarWeek
{
    public CalendarWeek(IReadOnlyList<CalendarDay> days) => Days = days;

    public IReadOnlyList<CalendarDay> Days { get; }
}

/// <summary>
/// Design 48, 4-4 R10: what a week holds. Tasks due and exams; an exam that is also a task is one thing, so it counts as an exam
/// only. What waits under To confirm is not counted. <see cref="Tip"/> names them.
/// </summary>
public sealed record WeekLoad(string Text, string Tip, int Due = 0, int Exams = 0)
{
    public static WeekLoad None { get; } = new(string.Empty, string.Empty);

    public bool Any => Text.Length > 0;

    public static WeekLoad Of(DateTime monday, IReadOnlyList<CalendarItemView> items)
    {
        var there = items.Where(i => !i.Waiting).ToList();
        static bool IsExam(CalendarItemView i) => i.Category == "exam" || i.IsExam;   // one from a mail has no kind: "3 due, 0 exams" stood above "Exam: ABC123 Quiz 2" (01-01)
        var exams = there.Where(IsExam).ToList();
        var due = there.Where(i => !IsExam(i) && (i.IsDeadline || i.PairedRef is not null)).ToList();
        if (exams.Count + due.Count == 0) return None;
        string Named(string key, List<CalendarItemView> which) => string.Join("\n", which.Select(i => string.Format(Localizer.Get(key), $"{WhenText.Date(i.Day)} {i.Title}")));
        return new WeekLoad(
            string.Format(Localizer.Get(exams.Count == 1 ? "Calendar.Week.Load.One" : "Calendar.Week.Load"), WhenText.MonthDay(monday), WhenText.MonthDay(monday.AddDays(6)), due.Count, exams.Count),
            string.Join("\n", new[] { Named("Calendar.Week.Due", due), Named("Calendar.Week.Exam", exams) }.Where(t => t.Length > 0)), due.Count, exams.Count);
    }
}

/// <summary>
/// The calendar window: a floating, draggable, minimisable child window of the shell.
/// It is an in-app window (not an OS window) so it scales with the 1280x720 canvas
/// and can be dragged anywhere inside it.
/// </summary>
public sealed class CalendarViewModel : ObservableObject
{
    private const double WidthValue = 1040;
    public const double ExpandedHeight = 620;
    public const double MinimizedHeight = 46;

    private const int WeeksShown = 6;

    private bool _open;
    private bool _minimized;
    private int _year;
    private int _month;
    private double _x = 120;
    private double _y = 52;

    private readonly Func<DateTime> _today;

    /// <param name="today">The clock's day (design 12, R15); tests fix it.</param>
    public CalendarViewModel(Func<DateTime>? today = null)
    {
        _today = today ?? (() => DateTime.Today);
        Export = new CalendarExportViewModel(() => _source, _today); // design 49, 6.4
        var now = _today().Date;
        _selectedDate = now;
        _year = now.Year;
        _month = now.Month;

        CloseCommand = new RelayCommand(Close);
        ToggleMinimizeCommand = new RelayCommand(() => IsMinimized = !_minimized);
        PreviousMonthCommand = new RelayCommand(() => ShiftMonth(-1));
        NextMonthCommand = new RelayCommand(() => ShiftMonth(1));
        PreviousYearCommand = new RelayCommand(() => ShiftYear(-1));
        NextYearCommand = new RelayCommand(() => ShiftYear(1));
        SaveCommand = new RelayCommand(Save);
        CancelEditCommand = new RelayCommand(ResetForm);

        BuildGrid();
    }

    // ---------- the user's own entries ----------

    private IShellDataSource? _source;
    private Action? _changed;
    private DateTime _selectedDate;

    /// <summary>Review U10 (12-06): the day whose rows the panel shows; null before the first read.</summary>
    private DateTime? _shownDate;
    private string? _highlightRef;
    private string? _editingId;
    private DateTime _editingFrom;
    private DateTime? _formDate;
    private string? _badDate;
    private string _formTitle = string.Empty;
    private string _formStart = "09:00";
    private string _formEnd = "10:00";
    private string _formLink = string.Empty;
    private string _formPlace = string.Empty;
    private string _message = string.Empty;
    private bool _messageIsError;
    private (DateTime Day, TimeSpan Start, TimeSpan End, string? Except)? _formClashKey;
    private IReadOnlyList<string> _formClashLines = [];
    private bool _fillingForm;

    /// <summary>
    /// Connect the window to where entries live. <paramref name="changed"/> runs after every
    /// successful write so the home card can re-read its rows.
    /// </summary>
    public void Attach(IShellDataSource source, Action changed)
    {
        _source = source;
        _changed = changed;
        BuildGrid();
        LoadSelectedDay();
    }

    public RelayCommand SaveCommand { get; }

    public RelayCommand CancelEditCommand { get; }

    /// <summary>Design 49, 6.4: 更多 › 导出到手机日历（.ics）.</summary>
    public CalendarExportViewModel Export { get; }

    /// <summary>The selected day's entries alone (the floating window and older tests read it).</summary>
    public ObservableCollection<CalendarEntryRow> DayEntries { get; } = [];

    /// <summary>The selected day's calendar items in the order of R4: deadlines, then entries.</summary>
    public ObservableCollection<CalendarDayRow> DayRows { get; } = [];

    public bool DayIsEmpty => DayRows.Count == 0;

    /// <summary>The tasks page should open on this task (去任务页 on a deadline row).</summary>
    public event Action<string>? TasksRequested;

    /// <summary>Design 12, F13: a waiting row's button.</summary>
    public event Action? InboxRequested;

    /// <summary>Design 31, R24: a suggestion under a study-plan block was clicked: open that material at this page (null: page 1).</summary>
    public event Action<string, int?>? MaterialRequested;

    public DateTime SelectedDate => _selectedDate;

    /// <summary>"November 2026" / "2026年11月": the heading of the calendar page.</summary>
    public string HeaderTitle =>
        new DateTime(_year, _month, 1).ToString(Localizer.Get("Calendar.HeaderFormat"),
            CultureInfo.GetCultureInfo(Localizer.Current));

    /// <summary>"Friday, 27 Nov" / "11月27日 星期五": the heading of the day panel.</summary>
    public string SelectedDayLong =>
        _selectedDate.ToString(Localizer.Get("Today.DateFormat"), CultureInfo.GetCultureInfo(Localizer.Current));

    /// <summary>Back to the current month with today selected.</summary>
    public RelayCommand GoTodayCommand => _goToday ??= new RelayCommand(() =>
    {
        var today = _today().Date;
        _year = today.Year;
        _month = today.Month;
        NotifyMonth();
        BuildGrid();
        // while an entry is being changed, 今天 only shows this month: it is a way to look, not a choice of the entry's new day
        if (!IsEditing) PickDay(today);
    });

    private RelayCommand? _goToday;

    private void NotifyMonth()
    {
        OnPropertyChanged(nameof(Year));
        OnPropertyChanged(nameof(Month));
        OnPropertyChanged(nameof(YearTitle));
        OnPropertyChanged(nameof(MonthTitle));
        OnPropertyChanged(nameof(HeaderTitle));
    }

    /// <summary>Design 25, R10 (C11): the selected day the tasks page's way, "12月17日 周四" / "Thu 17 Dec".</summary>
    public string SelectedDayTitle => WhenText.Date(_selectedDate);

    public string DayEmptyText => Localizer.Get("Calendar.Day.Empty");

    public bool IsEditing => _editingId is not null;

    public string FormHeading => Localizer.Get(IsEditing ? "Calendar.Form.Edit" : "Calendar.Form.Add");

    public string SaveText => Localizer.Get(IsEditing ? "Calendar.Form.Save.Edit" : "Calendar.Form.Save.Add");

    public string FormTitleLabel => Localizer.Get("Calendar.Form.Title");

    public string FormStartLabel => Localizer.Get("Calendar.Form.Start");

    public string FormEndLabel => Localizer.Get("Calendar.Form.End");

    public string CancelText => Localizer.Get("Calendar.Form.Cancel");

    public string FormTitle
    {
        get => _formTitle;
        set
        {
            if (Set(ref _formTitle, value ?? string.Empty)) FormChanged();
        }
    }

    public string FormStart
    {
        get => _formStart;
        set
        {
            if (Set(ref _formStart, value ?? string.Empty)) FormChanged();
        }
    }

    public string FormEnd
    {
        get => _formEnd;
        set
        {
            if (Set(ref _formEnd, value ?? string.Empty)) FormChanged();
        }
    }

    /// <summary>12-23: the day of the entry being changed, so it can be moved; a new entry goes on the selected day.</summary>
    public DateTime? FormDate
    {
        get => _formDate;
        set
        {
            if (!Set(ref _formDate, value?.Date)) return;
            _badDate = null;
            FormChanged();
        }
    }

    public string FormDateLabel => Localizer.Get("Revise.Date");

    /// <summary>The picker could not read what was typed and put the old date back: said once, the next save goes through with the date shown (as on the tasks page).</summary>
    public void ReportBadDate(string? text)
    {
        _badDate = text ?? string.Empty;
        Message = DateProblem;
        MessageIsError = true;
    }

    /// <summary>Something in the form changed: what was wrong with it before is no longer on screen (12-23), and the overlap is worked out again.</summary>
    private void FormChanged()
    {
        if (!_fillingForm && _messageIsError)
        {
            Message = string.Empty;
            MessageIsError = false;
        }

        CheckFormClashes();
    }

    /// <summary>Design 31, R11: what the form's day and times overlap, in the cards' words (two named, then how many more).</summary>
    public IReadOnlyList<string> FormClashLines => _formClashLines;

    /// <summary>R11: shown under the two times only when there is an overlap; saving is never held back by it.</summary>
    public bool HasFormClash => _formClashLines.Count > 0;

    /// <summary>Design 26, R15: the class link as typed; empty is no link (and removes one when editing).</summary>
    public string FormLink
    {
        get => _formLink;
        set
        {
            if (Set(ref _formLink, value ?? string.Empty)) FormChanged();
        }
    }

    /// <summary>Design 48, 4-10 R3: the place as typed; empty is none (and removes one when editing).</summary>
    public string FormPlace
    {
        get => _formPlace;
        set => Set(ref _formPlace, value ?? string.Empty);
    }

    public string FormPlaceLabel => Localizer.Get("Calendar.Form.Place");

    // ---------- design 48, 4-4: what an entry is (R9) and what a week holds (R10) ----------

    internal static readonly string[] Categories = [string.Empty, "exam", "class", "deadline", "study"];

    /// <summary>The names of <see cref="Categories"/> in the language of the interface: 不分类, 考试, 上课, 截止, 学习.</summary>
    internal static IReadOnlyList<string> CategoryNames => [Localizer.Get("Calendar.Category.None"), Localizer.Get("Calendar.Category.Exam"),
        Localizer.Get("Calendar.Category.Class"), Localizer.Get("Calendar.Category.Deadline"), Localizer.Get("Calendar.Category.Study")];

    /// <summary>What a stored type is called ("exam": 考试); null for none, and for one this version does not know.</summary>
    internal static string? CategoryName(string? category) => Array.IndexOf(Categories, category) is > 0 and var at ? CategoryNames[at] : null;

    private IReadOnlyList<string>? _categoryOptions;

    private int _formCategory;

    public string FormCategoryLabel => Localizer.Get("Calendar.Form.Category");

    /// <summary>不分类, 考试, 上课, 截止, 学习, in the order of <see cref="Categories"/>.</summary>
    public IReadOnlyList<string> CategoryOptions => _categoryOptions ??= CategoryNames;

    public int FormCategoryIndex
    {
        get => _formCategory;
        set
        {
            if (value >= 0 && value < Categories.Length) Set(ref _formCategory, value);   // the list drawn again in another language says -1
        }
    }

    /// <summary>R10: the week of the chosen day, with what is due and the exams in it.</summary>
    public WeekLoad WeekLoad { get; private set; } = WeekLoad.None;

    private void ReadWeekLoad()
    {
        var monday = _selectedDate.AddDays(-(((int)_selectedDate.DayOfWeek + 6) % 7));
        try
        {
            WeekLoad = _source is null ? WeekLoad.None : WeekLoad.Of(monday, _source.CalendarItems(monday, monday.AddDays(6)));
        }
        catch (Exception)
        {
            WeekLoad = WeekLoad.None;   // the grid says why it could not be read (F17)
        }

        OnPropertyChanged(nameof(WeekLoad));
    }

    /// <summary>The form's own words: beside the place the box is half as wide, so 可以不填 is in the label and the hint is short.</summary>
    public string FormLinkLabel => Localizer.Get("Calendar.Form.Link");

    /// <summary>The short hint: the box stands beside the place and is half as wide as the one under To confirm.</summary>
    public string FormLinkHint => Localizer.Get("Link.Hint.Short");

    /// <summary>Design 26: 进入课堂 was pressed on a row; the window decides whether to ask first (R18).</summary>
    public event Action<LinkView>? LinkRequested;

    /// <summary>The line under the form: what just happened, or why it did not.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
            OnPropertyChanged(nameof(ShowErrorMessage));
            OnPropertyChanged(nameof(ShowDoneMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);

    public bool MessageIsError
    {
        get => _messageIsError;
        private set
        {
            if (!Set(ref _messageIsError, value)) return;
            OnPropertyChanged(nameof(ShowErrorMessage));
            OnPropertyChanged(nameof(ShowDoneMessage));
        }
    }

    public bool ShowErrorMessage => HasMessage && _messageIsError;

    public bool ShowDoneMessage => HasMessage && !_messageIsError;

    /// <summary>What <see cref="ShowDay"/> said is not so any more (design 48, 4-3: it was taken back).</summary>
    public void ClearNotice()
    {
        if (!_messageIsError) Message = string.Empty;
    }

    /// <summary>
    /// The month on <paramref name="date"/>, that day selected, and a line about what just happened
    /// (the study plan was written: its first day and how many blocks).
    /// </summary>
    public void ShowDay(DateTime date, string notice)
    {
        if (date.Year != _year || date.Month != _month)
        {
            _year = date.Year;
            _month = date.Month;
            NotifyMonth();
        }

        _selectedDate = date.Date;
        ResetForm();
        BuildGrid();
        LoadSelectedDay();
        Message = notice;
        MessageIsError = false;
    }

    /// <summary>A line in the day panel from outside the form (the study plan could not open).</summary>
    public void Notify(string text, bool error)
    {
        Message = text;
        MessageIsError = error;
    }

    /// <summary>Open on a given day with an empty form (the home card's "+").</summary>
    public void OpenForAdd(DateTime date)
    {
        if (date.Year != _year || date.Month != _month)
        {
            _year = date.Year;
            _month = date.Month;
            NotifyMonth();
        }

        _selectedDate = date.Date;
        ResetForm();
        Open();
    }

    /// <summary>
    /// A press on a day of the month. While an entry is being changed the press picks its new day and what was typed stays (12-23:
    /// it used to throw the changes away); the picker in the form shows that day, and nothing moves until it is saved.
    /// </summary>
    public void PickDay(DateTime date)
    {
        if (IsEditing)
        {
            ShowSelected(date);
            FormDate = _selectedDate;
            return;
        }

        if (_formTitle.Trim().Length == 0 && _formLink.Trim().Length == 0)
        {
            SelectDay(date);
            return;
        }

        // a new entry with something typed: it goes on the day now chosen, and what was typed stays
        ShowSelected(date);
        FormChanged();
    }

    public void SelectDay(DateTime date)
    {
        _editingId = null;
        ShowSelected(date);
        ResetForm();
    }

    private void ShowSelected(DateTime date)
    {
        _highlightRef = null;
        _selectedDate = date.Date;
        foreach (var week in Weeks)
            foreach (var day in week.Days)
                day.IsSelected = day.Date.Date == _selectedDate;
        LoadSelectedDay();
    }

    private void LoadSelectedDay()
    {
        ReadWeekLoad();
        if (_source is null)
        {
            DayEntries.Clear();
            DayRows.Clear();
            DayNote = string.Empty;
        }
        else
        {
            IReadOnlyList<CalendarEntry> entries;
            IReadOnlyList<CalendarItemView> items;
            try
            {
                entries = _source.CalendarEntries(_selectedDate, _selectedDate);
                items = _source.CalendarItems(_selectedDate, _selectedDate);
            }
            catch (Exception ex)
            {
                // R16 and F17: a source that cannot answer leaves the day as it was and says why; the next check tries again
                LoadProblem = string.Format(Localizer.Get("Calendar.LoadProblem"), Localizer.Reason(ex));

                // review U10 (12-06): the rows on screen still belong to the day shown before, so the selection goes
                // back to that day; an edit or a new entry then lands on the day the panel shows
                if (_shownDate is { } shown && shown != _selectedDate)
                {
                    _selectedDate = shown;
                    foreach (var week in Weeks)
                        foreach (var day in week.Days)
                            day.IsSelected = day.Date.Date == _selectedDate;
                    OnPropertyChanged(nameof(SelectedDayTitle));
                    OnPropertyChanged(nameof(SelectedDayLong));
                    OnPropertyChanged(nameof(SelectedDate));
                }

                CheckFormClashes(again: true);
                return;
            }

            _shownDate = _selectedDate;

            // design 31, R23: the day's study-plan suggestions, asked once for the day; a source that cannot answer shows none
            IReadOnlyDictionary<string, IReadOnlyList<PlanMaterial>> materials;
            try
            {
                materials = _source.StudyMaterialsFor(_selectedDate);
            }
            catch (Exception)
            {
                materials = new Dictionary<string, IReadOnlyList<PlanMaterial>>();
            }

            DayEntries.Clear();
            DayRows.Clear();

            // design 58: a day that is over is not marked; the line at the top and the rows' marks come from the same rows
            var today = _today().Date;
            var live = _selectedDate >= today;
            DayNote = new DayMarks(_selectedDate, items, today).Note;
            // design 31, R13: what the source says an entry overlaps on the day goes on the entry's own row
            var marks = items.Where(i => live && !i.Waiting && i.HasClash)
                .GroupBy(i => i.Ref, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var rows = entries.ToDictionary(e => CalendarItemView.Entry + ":" + e.Id, e => new CalendarEntryRow(e, BeginEdit, Delete, Join)
            {
                Materials = materials.TryGetValue(CalendarItemView.Entry + ":" + e.Id, out var found)
                    ? found.Take(StudyMaterialLinks).Select(m => new PlanMaterialLink(m, OpenMaterial)).ToList()
                    : [],
                Clashes = marks.TryGetValue(CalendarItemView.Entry + ":" + e.Id, out var over) ? over.Clashes : [],
                Tip = over is null ? e.Title : DayMarks.TipOf(over),
            });
            foreach (var row in rows.Values) DayEntries.Add(row);
            foreach (var item in items)
            {
                if (item.Waiting)
                {
                    // design 12, F13: labelled, and the one button goes to To confirm
                    DayRows.Add(new CalendarDayRow(item, null, null, null)
                        { InboxCommand = new RelayCommand(() => InboxRequested?.Invoke()), HasClash = live && item.HasClash });
                    continue;
                }

                if (item.IsDeadline)
                {
                    var id = item.Id;
                    DayRows.Add(new CalendarDayRow(item, null, new RelayCommand(() => MarkDone(id)),
                        new RelayCommand(() => TasksRequested?.Invoke(id))) { IsHighlighted = item.Ref == _highlightRef });
                }
                else
                {
                    DayRows.Add(new CalendarDayRow(item, rows.GetValueOrDefault(item.Ref), null, null)
                        { IsHighlighted = item.Ref == _highlightRef });
                }
            }
        }

        OnPropertyChanged(nameof(DayIsEmpty));
        OnPropertyChanged(nameof(SelectedDayTitle));
        OnPropertyChanged(nameof(SelectedDayLong));
        OnPropertyChanged(nameof(SelectedDate));
        CheckFormClashes(again: true); // design 31, R11: the day was read again
    }

    private string _dayNote = string.Empty;

    /// <summary>Design 58: one amber line under the day's date: how many of its entries overlap, and that the day is full.</summary>
    public string DayNote
    {
        get => _dayNote;
        private set
        {
            if (Set(ref _dayNote, value)) OnPropertyChanged(nameof(HasDayNote));
        }
    }

    public bool HasDayNote => _dayNote.Length > 0;

    private void Join(CalendarEntryRow row)
    {
        if (row.Entry.Link is { } link) LinkRequested?.Invoke(link);
    }

    /// <summary>Design 31, section 4: at most this many suggestions under a study-plan block.</summary>
    private const int StudyMaterialLinks = 2;

    private void OpenMaterial(PlanMaterial material) => MaterialRequested?.Invoke(material.DocumentId, material.Page);

    private void BeginEdit(CalendarEntryRow row)
    {
        _fillingForm = true;
        _editingId = row.Entry.Id;
        _editingFrom = row.Entry.Date.Date;
        FormDate = _editingFrom;
        FormTitle = row.Entry.Title;
        FormStart = row.Entry.Start;
        FormEnd = row.Entry.End;
        FormLink = row.Entry.Link?.Url ?? string.Empty;
        FormPlace = row.Entry.Place ?? string.Empty;
        FormCategoryIndex = Math.Max(0, Array.IndexOf(Categories, row.Entry.Category ?? string.Empty));
        Message = string.Empty;
        NotifyFormMode();
        _fillingForm = false;
        CheckFormClashes();
    }

    private void ResetForm()
    {
        _fillingForm = true;
        _editingId = null;
        _badDate = null;
        FormDate = _selectedDate;
        FormTitle = string.Empty;
        FormStart = "09:00";
        FormEnd = "10:00";
        FormLink = string.Empty;
        FormPlace = string.Empty;
        FormCategoryIndex = 0;
        Message = string.Empty;
        NotifyFormMode();
        _fillingForm = false;
        CheckFormClashes();
    }

    /// <summary>
    /// Design 31, R11: the hint under the two times. Worked out when both times can be read and the end is after the start (an
    /// entry being changed leaves itself out, R5); again when the day or a time changes (the same values are not asked twice),
    /// and with <paramref name="again"/> each time the day is read again. A data source that fails reads as no overlap.
    /// The add form starts filled with 09:00–10:00, so it is asked only once the form is in use: a title typed, or an entry
    /// being changed; an untouched form on a day with a nine o'clock class says nothing.
    /// </summary>
    private void CheckFormClashes(bool again = false)
    {
        if (_fillingForm) return;
        var inUse = IsEditing || _formTitle.Trim().Length > 0;
        (DateTime Day, TimeSpan Start, TimeSpan End, string? Except)? key =
            _source is not null && inUse && FormDay is { } day && TryParseTime(_formStart, out var start) && TryParseTime(_formEnd, out var end) && end > start
                ? (day, start, end, _editingId is { } id ? $"{CalendarItemView.Entry}:{id}" : null)
                : null;
        if (!again && key == _formClashKey) return;
        _formClashKey = key;

        IReadOnlyList<ClashInfo> found = [];
        string? full = null;
        try
        {
            if (key is { } at)
            {
                found = _source!.Clashes(at.Day, at.Start, at.End, at.Except);
                // design 58: the day with this entry in it: its calendar rows without the one being changed, and this one
                if (at.Day >= _today().Date)
                    full = DayLoad.Of(_source.CalendarItems(at.Day, at.Day).Where(i => !i.Waiting && i.Ref != at.Except), at.Start, at.End)
                        .Sentence("Day.Full.With");
            }
        }
        catch (Exception)
        {
            found = [];
        }

        _formClashLines = full is null ? ClashText.Lines(found) : [.. ClashText.Lines(found), full];
        OnPropertyChanged(nameof(FormClashLines));
        OnPropertyChanged(nameof(HasFormClash));
    }

    /// <summary>The day the form would write: the picker's while an entry is being changed (null when it is empty), else the selected one.</summary>
    private DateTime? FormDay => IsEditing ? _formDate : _selectedDate;

    private void NotifyFormMode()
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormHeading));
        OnPropertyChanged(nameof(SaveText));
    }

    private void Save()
    {
        if (_source is null) return;

        var title = _formTitle.Trim();
        if (title.Length == 0)
        {
            // real window, 12-24: a double click added the entry and then asked for its title in red, as if nothing had been added
            if (_savedAt is { } at && Environment.TickCount64 - at < DoubleClickMs && ShowDoneMessage) return;
            ShowError("Calendar.Error.Title");
            return;
        }

        if (IsEditing && _badDate is not null)
        {
            Message = DateProblem;
            MessageIsError = true;
            _badDate = null;
            return;
        }

        if (Problem(title, FormDay, _formStart, _formEnd, _formLink, out var startText, out var endText) is { } problem)
        {
            ShowError(problem);
            return;
        }

        var day = FormDay!.Value;
        var link = _formLink.Trim();

        // design 48, 4-10 R3: the place as typed; when editing, an empty box removes it
        var place = _formPlace.Trim();
        var wasEditing = IsEditing;
        var from = _editingFrom;
        var stays = wasEditing && day != from ? SameNameDue(_editingId!, from) : null;
        var refused = wasEditing
            ? _source.UpdateCalendarEntry(_editingId!, day, startText, endText, title, link, place, Categories[_formCategory])
            : _source.AddCalendarEntry(day, startText, endText, title, link.Length == 0 ? null : link, place.Length == 0 ? null : place, Categories[_formCategory]);

        if (refused is not null)
        {
            Message = refused;
            MessageIsError = true;
            return;
        }

        if (wasEditing && day != from)
        {
            // moved: the month and the panel go to its new day, and the line says which
            ShowDay(day, string.Format(Localizer.Get(stays is null ? "Calendar.Done.Moved" : "Calendar.Done.Moved.Task"), WhenText.Date(day), WhenText.Date(from)));
            _changed?.Invoke();
            return;
        }

        ResetForm();
        ShowDone(wasEditing ? "Calendar.Done.Edit" : "Calendar.Done.Add");
        AfterWrite();
        _savedAt = Environment.TickCount64;
    }

    /// <summary>
    /// What stops an entry from being saved, as the key of its sentence; null when nothing does, with the times as they are stored. For this form and for the
    /// one a press on the Today page opens.
    /// </summary>
    internal static string? Problem(string title, DateTime? day, string startTyped, string endTyped, string link, out string start, out string end)
    {
        (start, end) = (string.Empty, string.Empty);
        if (title.Trim().Length == 0) return "Calendar.Error.Title";
        if (day is null) return "Calendar.Error.Date";
        // both times empty is an all-day entry; one of them empty is not saved (design 12, 5.3)
        if (string.IsNullOrWhiteSpace(startTyped) != string.IsNullOrWhiteSpace(endTyped)) return "Calendar.Error.OneTime";
        if (!string.IsNullOrWhiteSpace(startTyped))
        {
            if (!TryParseTime(startTyped, out var from) || !TryParseTime(endTyped, out var until)) return "Calendar.Error.Time";
            if (until <= from) return "Calendar.Error.Order";
            (start, end) = (from.ToString(@"hh\:mm", CultureInfo.InvariantCulture), until.ToString(@"hh\:mm", CultureInfo.InvariantCulture));
        }

        // design 26, R15: a link that is not http(s) is not saved; empty means no link (when editing: the link is removed)
        return link.Trim().Length > 0 && LinkView.Valid(link) is null ? "Link.Invalid" : null;
    }

    /// <summary>When the form was last saved: a second press right after it is the rest of a double click, not a wish for an entry without a name.</summary>
    private long? _savedAt;

    /// <summary>How soon the second press of a double click comes, with room for a slow hand.</summary>
    public const int DoubleClickMs = 700;

    /// <summary>F18: the open task that is one thing with this entry on this day (same name, same day). It keeps its own deadline when the entry moves.</summary>
    private string? SameNameDue(string id, DateTime day)
    {
        try
        {
            return _source!.CalendarItems(day, day).FirstOrDefault(i => i.Ref == $"{CalendarItemView.Entry}:{id}")?.PairedRef;
        }
        catch (Exception)
        {
            return null; // the extra line only; the move itself goes on
        }
    }

    private void Delete(CalendarEntryRow row)
    {
        if (_source is null) return;
        var refused = _source.DeleteCalendarEntry(row.Entry.Id);
        if (refused is not null)
        {
            Message = refused;
            MessageIsError = true;
            return;
        }

        if (_editingId == row.Entry.Id) ResetForm();
        // F18: an entry that was one thing with a task: ask whether the task goes too
        var paired = DayRows.FirstOrDefault(r => r.Ref == CalendarItemView.Entry + ":" + row.Entry.Id)?.Item.PairedRef;
        ShowDone("Calendar.Done.Delete");
        AfterWrite();
        PairedTask = paired is { } p && p.IndexOf(':') is var at and > 0 ? (p[(at + 1)..], row.Entry.Title) : null;
    }

    private (string Id, string Title)? _pairedTask;

    /// <summary>F18: the task that was one thing with the entry just deleted, while the question is open.</summary>
    public (string Id, string Title)? PairedTask
    {
        get => _pairedTask;
        private set
        {
            _pairedTask = value;
            OnPropertyChanged(nameof(HasPairedTask));
            OnPropertyChanged(nameof(PairedTaskText));
        }
    }

    public bool HasPairedTask => _pairedTask is not null;

    public string PairedTaskText => _pairedTask is { } t ? string.Format(Localizer.Get("Calendar.Paired.Ask"), t.Title) : string.Empty;

    public RelayCommand DeletePairedTaskCommand => _deletePaired ??= new RelayCommand(() =>
    {
        if (_source is null || _pairedTask is not { } t) return;
        var refused = _source.DeleteTask(t.Id);
        PairedTask = null;
        if (refused is not null)
        {
            Message = refused;
            MessageIsError = true;
            return;
        }

        ShowDone("Calendar.Paired.Deleted");
        AfterWrite();
    });

    public RelayCommand KeepPairedTaskCommand => _keepPaired ??= new RelayCommand(() => PairedTask = null);

    private RelayCommand? _deletePaired;
    private RelayCommand? _keepPaired;

    private string _loadProblem = string.Empty;
    private int _unreadable;

    /// <summary>F17: why the calendar could not be read this time; empty when it could.</summary>
    public string LoadProblem
    {
        get => _loadProblem;
        private set
        {
            if (!Set(ref _loadProblem, value)) return;
            OnPropertyChanged(nameof(LoadNote));
            OnPropertyChanged(nameof(HasLoadNote));
        }
    }

    /// <summary>F17: open tasks left off because their deadline cannot be read.</summary>
    public int Unreadable
    {
        get => _unreadable;
        private set
        {
            if (!Set(ref _unreadable, value)) return;
            OnPropertyChanged(nameof(LoadNote));
            OnPropertyChanged(nameof(HasLoadNote));
        }
    }

    /// <summary>The line under the month: the reason it could not be read, or how many deadlines were skipped.</summary>
    public string LoadNote => _loadProblem.Length > 0 ? _loadProblem
        : _unreadable > 0 ? string.Format(Localizer.Get("Calendar.Unreadable"), _unreadable) : string.Empty;

    public bool HasLoadNote => LoadNote.Length > 0;

    private void AfterWrite()
    {
        _highlightRef = null;
        BuildGrid();
        LoadSelectedDay();
        _changed?.Invoke();
    }

    /// <summary>完成 on a deadline row: the task is ticked off and the row goes; a refusal is said in red.</summary>
    private void MarkDone(string taskId)
    {
        if (_source is null) return;
        var refused = _source.SetTaskDone(taskId, true);
        if (refused is not null)
        {
            Message = refused;
            MessageIsError = true;
            return;
        }

        ShowDone("Calendar.Done.Task");
        AfterWrite();
    }

    /// <summary>Re-read the grid and the selected day without touching the form (after any write elsewhere, R7).</summary>
    public void Reload()
    {
        BuildGrid();
        LoadSelectedDay();
    }

    /// <summary>
    /// A reminder (or a row of the reminder list) brings the student here (R8): its month, its day selected, its
    /// row marked. An overdue task paired with an entry marks that entry; an item no longer there says so.
    /// </summary>
    public void Reveal(DateTime day, string itemRef)
    {
        _highlightRef = null;
        ShowDay(day, string.Empty);
        var row = DayRows.FirstOrDefault(r => r.Ref == itemRef)
                  ?? DayRows.FirstOrDefault(r => r.Item.PairedRef == itemRef);
        if (row is null)
        {
            Message = Localizer.Get("Calendar.Gone");
            MessageIsError = false;
            return;
        }

        _highlightRef = row.Ref;
        row.IsHighlighted = true;
    }

    /// <summary>Design 46, 2-2 (R1): the page asks its view to scroll to this day row and outline it for two seconds.</summary>
    public event Action<CalendarDayRow>? RevealRequested;

    /// <summary>
    /// Design 46, 2-2 (R3, R4): a search result: its month and day shown and its row outlined for two seconds (a
    /// reminder's mark, <see cref="Reveal"/>, stays on instead). False when the entry is no longer on that day.
    /// </summary>
    public bool RevealFromSearch(DateTime day, string itemRef)
    {
        _highlightRef = null;
        ShowDay(day, string.Empty);
        var row = DayRows.FirstOrDefault(r => r.Ref == itemRef);
        if (row is null) return false;
        RevealRequested?.Invoke(row);
        return true;
    }

    private void ShowError(string key)
    {
        Message = Localizer.Get(key);
        MessageIsError = true;
    }

    private void ShowDone(string key)
    {
        Message = Localizer.Get(key);
        MessageIsError = false;
    }

    /// <summary>"9:00", "1500", "3pm", "下午3点" (12-24, <see cref="ClockWords"/>); what can be two times is refused rather than guessed.</summary>
    private static bool TryParseTime(string text, out TimeSpan time)
    {
        var read = ClockWords.Read(text);
        time = read ?? default;
        return read is not null;
    }

    public RelayCommand CloseCommand { get; }
    public RelayCommand ToggleMinimizeCommand { get; }
    public RelayCommand PreviousMonthCommand { get; }
    public RelayCommand NextMonthCommand { get; }
    public RelayCommand PreviousYearCommand { get; }
    public RelayCommand NextYearCommand { get; }

    public ObservableCollection<CalendarWeek> Weeks { get; } = [];

    public IReadOnlyList<string> WeekdayHeaders =>
    [
        Localizer.Get("Weekday.Mon"),
        Localizer.Get("Weekday.Tue"),
        Localizer.Get("Weekday.Wed"),
        Localizer.Get("Weekday.Thu"),
        Localizer.Get("Weekday.Fri"),
        Localizer.Get("Weekday.Sat"),
        Localizer.Get("Weekday.Sun"),
    ];

    public bool IsOpen
    {
        get => _open;
        private set
        {
            if (!Set(ref _open, value)) return;
            OnPropertyChanged(nameof(IsVisible));
        }
    }

    /// <summary>The floating window is shown only when the calendar is not embedded as a page.</summary>
    public bool IsVisible => _open && !_embedded;

    private bool _embedded;

    /// <summary>Re-layout v2: the calendar lives in the page area instead of a floating window.</summary>
    public bool IsEmbedded => _embedded;

    public bool IsFloating => !_embedded;

    public void SetEmbedded(bool embedded)
    {
        if (_embedded == embedded) return;
        _embedded = embedded;
        OnPropertyChanged(nameof(IsEmbedded));
        OnPropertyChanged(nameof(IsFloating));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(FrameWidth));
        OnPropertyChanged(nameof(FrameHeight));
    }

    /// <summary>What the view sizes itself to: fixed as a window, stretched as a page (NaN = auto).</summary>
    public double FrameWidth => _embedded ? double.NaN : WindowWidth;

    public double FrameHeight => _embedded ? double.NaN : WindowHeight;

    public bool IsMinimized
    {
        get => _minimized;
        private set
        {
            if (!Set(ref _minimized, value)) return;
            OnPropertyChanged(nameof(WindowHeight));
            OnPropertyChanged(nameof(FrameHeight));
            OnPropertyChanged(nameof(BodyVisible));
            OnPropertyChanged(nameof(MinimizeGlyph));
        }
    }

    public bool BodyVisible => !_minimized;

    /// <summary>MDL2: E921 minimise, E923 restore (the same button toggles).</summary>
    public string MinimizeGlyph => _minimized ? "\uE923" : "\uE921";

    public double WindowWidth => WidthValue;

    public double WindowHeight => _minimized ? MinimizedHeight : ExpandedHeight;

    public double X
    {
        get => _x;
        private set => Set(ref _x, value);
    }

    public double Y
    {
        get => _y;
        private set => Set(ref _y, value);
    }

    public int Year => _year;

    public int Month => _month;

    public string YearTitle => $"{Localizer.Get("Calendar.Year")} {_year}";

    public string MonthTitle => $"{Localizer.Get("Calendar.Month")} {_month}";

    public string Title => Localizer.Get("Calendar.Title");

    /// <summary>Opens the window (or brings it forward) and un-minimises it.</summary>
    public void Open()
    {
        IsMinimized = false;
        IsOpen = true;
        BuildGrid();
        LoadSelectedDay();
    }

    public void Close() => IsOpen = false;

    /// <summary>Called by the drag handler in the view; keeps the window inside the canvas.</summary>
    public void MoveTo(double x, double y)
    {
        // design 24, R2b: inside the shell's canvas, which is no longer always 1280x720; never a negative upper bound
        X = Math.Clamp(x, 0, Math.Max(0, CanvasWidth - WidthValue));
        Y = Math.Clamp(y, 0, Math.Max(0, CanvasHeight - WindowHeight));
    }

    /// <summary>The shell's logical canvas (design 24, R2b), set by the shell when the window changes size.</summary>
    public double CanvasWidth { get; set; } = 1280;
    public double CanvasHeight { get; set; } = 720;

    /// <summary>Language switch: the grid headers and titles are localised.</summary>
    private string DateProblem => string.Format(Localizer.Get("Tasks.Error.Date"), _badDate);

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Message = _badDate is null ? string.Empty : DateProblem;
        MessageIsError = _badDate is not null;
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(YearTitle));
        OnPropertyChanged(nameof(MonthTitle));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(WeekdayHeaders));
        OnPropertyChanged(nameof(SelectedDayTitle));
        OnPropertyChanged(nameof(DayEmptyText));
        OnPropertyChanged(nameof(FormTitleLabel));
        OnPropertyChanged(nameof(FormStartLabel));
        OnPropertyChanged(nameof(FormEndLabel));
        OnPropertyChanged(nameof(FormDateLabel));
        OnPropertyChanged(nameof(FormLinkLabel));
        OnPropertyChanged(nameof(FormLinkHint));
        OnPropertyChanged(nameof(FormPlaceLabel));
        OnPropertyChanged(nameof(FormCategoryLabel));
        var category = _formCategory;
        _formCategory = -1; // a new list empties the box, and a number that did not change is not read again: it says none in between
        OnPropertyChanged(nameof(FormCategoryIndex));
        _categoryOptions = null;
        OnPropertyChanged(nameof(CategoryOptions));
        _formCategory = category;
        OnPropertyChanged(nameof(FormCategoryIndex));
        OnPropertyChanged(nameof(CancelText));
        Export.RefreshText();
        NotifyFormMode();
        BuildGrid();
        LoadSelectedDay();
    }

    private void ShiftMonth(int delta)
    {
        var date = new DateTime(_year, _month, 1).AddMonths(delta);
        _year = date.Year;
        _month = date.Month;
        NotifyMonth();
        BuildGrid();
    }

    private void ShiftYear(int delta)
    {
        _year += delta;
        NotifyMonth();
        BuildGrid();
    }

    private void BuildGrid()
    {
        var first = new DateTime(_year, _month, 1);
        // Monday-first grid, like the mock.
        var offset = ((int)first.DayOfWeek + 6) % 7;
        var start = first.AddDays(-offset);
        var today = _today().Date;

        // one query for the whole visible grid, then per day: the count and the first items (R4 order)
        IReadOnlyList<CalendarItemView> all;
        try
        {
            all = _source is null ? [] : _source.CalendarItems(start, start.AddDays(WeeksShown * 7 - 1));
            LoadProblem = string.Empty;
            Unreadable = _source?.CalendarUnreadable() ?? 0;
        }
        catch (Exception ex)
        {
            // F17: the grid stays as it was; the line under it says why
            LoadProblem = string.Format(Localizer.Get("Calendar.LoadProblem"), Localizer.Reason(ex));
            if (Weeks.Count > 0) return;
            all = [];
        }

        var byDay = all
            .GroupBy(i => i.Day.Date)
            .ToDictionary(g => g.Key, g => g.ToList());

        Weeks.Clear();
        for (var week = 0; week < WeeksShown; week++)
        {
            var days = new List<CalendarDay>(7);
            for (var day = 0; day < 7; day++)
            {
                var date = start.AddDays(week * 7 + day);
                var entries = byDay.TryGetValue(date.Date, out var found) ? found : [];
                var marks = new DayMarks(date, entries, today, CalendarDay.MaxChips);
                var cell = new CalendarDay
                {
                    HasClash = marks.HasClash,
                    Mark = marks.Word,
                    MarkIsClash = marks.Hidden,
                    NarrowMark = marks.NarrowWord,
                    Tip = marks.Tip,
                    Date = date,
                    Number = date.Day.ToString(CultureInfo.InvariantCulture),
                    InMonth = date.Month == _month,
                    IsToday = date.Date == today,
                    IsSelected = date.Date == _selectedDate,
                    Chips = entries.Take(CalendarDay.MaxChips).Select(e => new DayChip(e.Title, e.IsDeadline, e.Waiting)
                        { ClashTip = date.Date >= today && e.HasClash ? DayMarks.TipOf(e) : null }).ToList(),
                    EntryCount = entries.Count(e => !e.Waiting), // F13: waiting items are not counted
                    AllCount = entries.Count,
                    WaitingCount = entries.Count(e => e.Waiting),
                    WaitingTip = entries.Any(e => e.Waiting) ? string.Join(Environment.NewLine, entries.Where(e => e.Waiting).OrderBy(e => e.Start)
                        .Select(e => WhenText.InDay(e) + "  " + e.Title)
                        .Prepend(string.Format(CultureInfo.InvariantCulture, Localizer.Get("Calendar.Day.Waiting"), entries.Count(e => e.Waiting)))) : null,
                };
                cell.SelectCommand = new RelayCommand(() => PickDay(cell.Date));
                days.Add(cell);
            }

            Weeks.Add(new CalendarWeek(days));
        }

        OnPropertyChanged(nameof(Weeks));
    }
}
