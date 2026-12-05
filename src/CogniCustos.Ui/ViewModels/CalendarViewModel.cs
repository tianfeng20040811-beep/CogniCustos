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

    /// <summary>The first titles of the day, in time order (the calendar page shows them in the cell).</summary>
    public IReadOnlyList<string> Chips { get; init; } = [];

    public bool HasMore => _entryCount > Chips.Count && Chips.Count > 0;

    public string MoreText => "+" + (_entryCount - Chips.Count).ToString(CultureInfo.InvariantCulture);

    public bool IsOtherDay => !_isToday;
}

/// <summary>One entry in the selected day's list, with its own edit and two-step delete.</summary>
public sealed class CalendarEntryRow : ObservableObject
{
    private bool _deleteArmed;

    public CalendarEntryRow(CalendarEntry entry, Action<CalendarEntryRow> edit, Action<CalendarEntryRow> delete)
    {
        Entry = entry;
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

    // a portal event may carry a date but no clock time; it is a real calendar entry that
    // happens to fill the day, not an entry with a broken "– –" time range
    public string TimeText => string.IsNullOrWhiteSpace(Entry.Start) && string.IsNullOrWhiteSpace(Entry.End)
        ? Localizer.Get("Calendar.AllDay")
        : $"{Entry.Start}–{Entry.End}";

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
        }
    }

    public string DeleteText => Localizer.Get(_deleteArmed ? "Calendar.Row.ConfirmDelete" : "Calendar.Row.Delete");

    public string EditText => Localizer.Get("Calendar.Row.Edit");
}

/// <summary>One week row (always seven cells, so the grid never reflows).</summary>
public sealed class CalendarWeek
{
    public CalendarWeek(IReadOnlyList<CalendarDay> days) => Days = days;

    public IReadOnlyList<CalendarDay> Days { get; }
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

    public CalendarViewModel()
    {
        var today = DateTime.Today;
        _year = today.Year;
        _month = today.Month;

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
    private DateTime _selectedDate = DateTime.Today;
    private string? _editingId;
    private string _formTitle = string.Empty;
    private string _formStart = "09:00";
    private string _formEnd = "10:00";
    private string _message = string.Empty;
    private bool _messageIsError;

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

    public ObservableCollection<CalendarEntryRow> DayEntries { get; } = [];

    public bool DayIsEmpty => DayEntries.Count == 0;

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
        var today = DateTime.Today;
        _year = today.Year;
        _month = today.Month;
        NotifyMonth();
        _selectedDate = today;
        ResetForm();
        BuildGrid();
        LoadSelectedDay();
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

    public string SelectedDayTitle
    {
        get
        {
            var headers = WeekdayHeaders;
            var weekday = headers[((int)_selectedDate.DayOfWeek + 6) % 7];
            return $"{_selectedDate:yyyy-MM-dd} {weekday}";
        }
    }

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
        set => Set(ref _formTitle, value ?? string.Empty);
    }

    public string FormStart
    {
        get => _formStart;
        set => Set(ref _formStart, value ?? string.Empty);
    }

    public string FormEnd
    {
        get => _formEnd;
        set => Set(ref _formEnd, value ?? string.Empty);
    }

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

    public void SelectDay(DateTime date)
    {
        _selectedDate = date.Date;
        ResetForm();
        foreach (var week in Weeks)
            foreach (var day in week.Days)
                day.IsSelected = day.Date.Date == _selectedDate;
        LoadSelectedDay();
    }

    private void LoadSelectedDay()
    {
        DayEntries.Clear();
        if (_source is not null)
        {
            foreach (var entry in _source.CalendarEntries(_selectedDate, _selectedDate))
                DayEntries.Add(new CalendarEntryRow(entry, BeginEdit, Delete));
        }

        OnPropertyChanged(nameof(DayIsEmpty));
        OnPropertyChanged(nameof(SelectedDayTitle));
        OnPropertyChanged(nameof(SelectedDayLong));
        OnPropertyChanged(nameof(SelectedDate));
    }

    private void BeginEdit(CalendarEntryRow row)
    {
        _editingId = row.Entry.Id;
        FormTitle = row.Entry.Title;
        FormStart = row.Entry.Start;
        FormEnd = row.Entry.End;
        Message = string.Empty;
        NotifyFormMode();
    }

    private void ResetForm()
    {
        _editingId = null;
        FormTitle = string.Empty;
        FormStart = "09:00";
        FormEnd = "10:00";
        Message = string.Empty;
        NotifyFormMode();
    }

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
            ShowError("Calendar.Error.Title");
            return;
        }

        if (!TryParseTime(_formStart, out var start) || !TryParseTime(_formEnd, out var end))
        {
            ShowError("Calendar.Error.Time");
            return;
        }

        if (end <= start)
        {
            ShowError("Calendar.Error.Order");
            return;
        }

        var startText = start.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        var endText = end.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        var wasEditing = IsEditing;
        var refused = wasEditing
            ? _source.UpdateCalendarEntry(_editingId!, _selectedDate, startText, endText, title)
            : _source.AddCalendarEntry(_selectedDate, startText, endText, title);

        if (refused is not null)
        {
            Message = refused;
            MessageIsError = true;
            return;
        }

        ResetForm();
        ShowDone(wasEditing ? "Calendar.Done.Edit" : "Calendar.Done.Add");
        AfterWrite();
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
        ShowDone("Calendar.Done.Delete");
        AfterWrite();
    }

    private void AfterWrite()
    {
        BuildGrid();
        LoadSelectedDay();
        _changed?.Invoke();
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

    /// <summary>Accepts "9:00" and "09:00"; anything else is refused rather than guessed.</summary>
    private static bool TryParseTime(string text, out TimeSpan time)
    {
        var ok = TimeSpan.TryParseExact((text ?? string.Empty).Trim(), [@"h\:mm", @"hh\:mm"],
            CultureInfo.InvariantCulture, out time);
        return ok && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);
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
        X = Math.Clamp(x, 0, 1280 - WidthValue);
        Y = Math.Clamp(y, 0, 720 - WindowHeight);
    }

    /// <summary>Language switch: the grid headers and titles are localised.</summary>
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
        OnPropertyChanged(nameof(CancelText));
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
        var today = DateTime.Today;

        // one query for the whole visible grid, then per day: the count and the first titles
        var byDay = _source is null
            ? new Dictionary<DateTime, List<CalendarEntry>>()
            : _source.CalendarEntries(start, start.AddDays(WeeksShown * 7 - 1))
                .GroupBy(e => e.Date.Date)
                .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Start, StringComparer.Ordinal).ToList());

        Weeks.Clear();
        for (var week = 0; week < WeeksShown; week++)
        {
            var days = new List<CalendarDay>(7);
            for (var day = 0; day < 7; day++)
            {
                var date = start.AddDays(week * 7 + day);
                var entries = byDay.TryGetValue(date.Date, out var found) ? found : [];
                var cell = new CalendarDay
                {
                    Date = date,
                    Number = date.Day.ToString(CultureInfo.InvariantCulture),
                    InMonth = date.Month == _month,
                    IsToday = date.Date == today,
                    IsSelected = date.Date == _selectedDate,
                    Chips = entries.Take(CalendarDay.MaxChips).Select(e => e.Title).ToList(),
                    EntryCount = entries.Count,
                };
                cell.SelectCommand = new RelayCommand(() => SelectDay(cell.Date));
                days.Add(cell);
            }

            Weeks.Add(new CalendarWeek(days));
        }

        OnPropertyChanged(nameof(Weeks));
    }
}
