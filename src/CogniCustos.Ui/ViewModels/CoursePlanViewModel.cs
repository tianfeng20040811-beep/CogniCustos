using System.Collections.ObjectModel;
using System.IO;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One line of the list: ticked or not, its day and its title as they will be written, and the page it stands on.</summary>
public sealed class CoursePlanRow : ObservableObject
{
    private readonly CoursePlanLine _line;
    private readonly Action _changed;
    private bool _ticked;
    private bool _editing;
    private string _title;
    private DateTime? _day;

    public CoursePlanRow(CoursePlanLine line, Action changed, Action<int> showPage)
    {
        (_line, _changed, _ticked, _title, _day) = (line, changed, line.Ticked, line.Title, line.Day);
        PageCommand = new RelayCommand(() => showPage(line.Page));
        EditCommand = new RelayCommand(() => IsEditing = !IsEditing);
    }

    public int Id => _line.Id;
    public string Group => _line.Group;

    public bool Ticked
    {
        get => _ticked;
        set { if (Set(ref _ticked, value)) _changed(); }
    }

    /// <summary>The title as the student leaves it; empty is not written (the button says so).</summary>
    public string Title
    {
        get => _title;
        set { if (Set(ref _title, value ?? string.Empty)) { OnPropertyChanged(nameof(TickName)); _changed(); } }
    }

    public DateTime? Day
    {
        get => _day;
        set { if (Set(ref _day, value)) { OnPropertyChanged(nameof(DayText)); OnPropertyChanged(nameof(NoteText)); OnPropertyChanged(nameof(HasNote)); _changed(); } }
    }

    public bool IsEditing
    {
        get => _editing;
        private set { if (Set(ref _editing, value)) { OnPropertyChanged(nameof(EditText)); OnPropertyChanged(nameof(EditName)); } }
    }

    public string DayText => _day is { } day ? WhenText.Date(day) + (_line.Time.Length > 0 ? " " + _line.Time : string.Empty) : Localizer.Get("CoursePlan.NoDay");

    public string KindText => Localizer.Get("CoursePlan.Kind." + _line.Kind);

    public string PageText => string.Format(Localizer.Get("CoursePlan.Page"), _line.Page);

    public string EditText => Localizer.Get(_editing ? "CoursePlan.EditDone" : "CoursePlan.Edit");

    public string EditName => EditText + " · " + Title;

    public string TickName => Title;

    /// <summary>"已经有了", or the day the thing stands on now, which this line changes.</summary>
    public string NoteText => _line.Already && _day == _line.Day ? Localizer.Get("CoursePlan.Already")
        : _line.Was is { } was ? string.Format(Localizer.Get("CoursePlan.Moves"), WhenText.Date(was)) : string.Empty;

    public bool HasNote => NoteText.Length > 0;

    public bool CanWrite => _ticked && _day is not null && !string.IsNullOrWhiteSpace(_title);

    public bool Lacks => _ticked && !CanWrite;

    public RelayCommand PageCommand { get; }
    public RelayCommand EditCommand { get; }

    internal void SetTicked(bool value) => Set(ref _ticked, value, nameof(Ticked));

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(DayText), nameof(KindText), nameof(PageText), nameof(EditText), nameof(EditName), nameof(NoteText) }) OnPropertyChanged(name);
    }
}

/// <summary>「要交和要考」, 「放假」 or 「每周内容」 with its lines.</summary>
public sealed class CoursePlanGroup(string key, IReadOnlyList<CoursePlanRow> rows, Action changed) : ObservableObject
{
    public string Key => key;
    public IReadOnlyList<CoursePlanRow> Rows => rows;
    public string Header => string.Format(Localizer.Get("CoursePlan.Group." + key), rows.Count);
    public string AllText => Localizer.Get(rows.All(r => r.Ticked) ? "CoursePlan.None" : "CoursePlan.All");
    public string AllName => AllText + " · " + Header;

    public RelayCommand AllCommand => _all ??= new RelayCommand(() =>
    {
        var tick = !rows.All(r => r.Ticked);
        foreach (var r in rows) r.SetTicked(tick);
        changed();
    });

    private RelayCommand? _all;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Header), nameof(AllText), nameof(AllName) }) OnPropertyChanged(name);
    }
}

/// <summary>
/// Design 48, 4-1: 资料精读 › 更多 › 把这份计划写进日历. The program reads the open course plan, asks for the year or the first week when the plan does not say,
/// and lists what it found; the student looks it over, changes what is wrong, and presses one button. Nothing is written before that.
/// </summary>
public sealed class CoursePlanViewModel : ObservableObject, ILocalizedViewModel
{
    private readonly Func<IShellDataSource?> _source;
    private readonly Func<string> _path;
    private readonly Action<int> _showPage;
    private readonly Func<DateTime> _clock;
    private CancellationTokenSource? _reading;
    private string _state = "closed";
    private string _file = string.Empty;
    private CoursePlanRead? _read;
    private int? _year;
    private DateTime? _weekOne;
    private string _yearText = string.Empty;
    private DateTime? _weekPick;
    private (int Done, int Total) _progress;
    private Func<string>? _message;
    private bool _messageIsError;

    public CoursePlanViewModel(Func<IShellDataSource?> source, Func<string> path, Action<int> showPage, Func<DateTime> clock)
    {
        (_source, _path, _showPage, _clock) = (source, path, showPage, clock);
        OpenCommand = new RelayCommand(() => _ = OpenAsync());
        CloseCommand = new RelayCommand(() => { if (ReadyToClose()) Close(); });
        AnswerCommand = new RelayCommand(() => _ = AnswerAsync(), () => CanAnswer);
        WriteCommand = new RelayCommand(Write, () => CanWrite);
        CalendarCommand = new RelayCommand(() => { var day = _firstWritten; Close(); CalendarRequested?.Invoke(day); });
        AgainCommand = new RelayCommand(() => _ = ReadAsync());
    }

    /// <summary>Entries and tasks were written: the calendar and the task list are read again.</summary>
    public event Action? Written;

    /// <summary>「看日历」 after writing, with the first day written.</summary>
    public event Action<DateTime>? CalendarRequested;

    public ObservableCollection<CoursePlanGroup> Groups { get; } = [];

    public RelayCommand OpenCommand { get; }
    public RelayCommand CloseCommand { get; }
    public RelayCommand AnswerCommand { get; }
    public RelayCommand WriteCommand { get; }
    public RelayCommand CalendarCommand { get; }
    public RelayCommand AgainCommand { get; }

    public bool IsOpen => _state != "closed";
    public bool IsReading => _state == "reading";
    public bool AsksYear => _state == "ask" && _read?.Ask == "year";
    public bool AsksWeek => _state == "ask" && _read?.Ask == "week";
    public bool Asks => _state == "ask";
    public bool ShowsList => _state == "list";
    public bool IsDone => _state == "done";
    public bool ShowsAgain => _state == "failed";

    public string ReadingText => _progress.Total > 0 ? string.Format(Localizer.Get("CoursePlan.ReadingOf"), _progress.Done, _progress.Total) : Localizer.Get("CoursePlan.Reading");

    /// <summary>What was found and what was not read, over the list.</summary>
    public string FoundText
    {
        get
        {
            if (_read is not { } read) return string.Empty;
            var lines = new List<string> { string.Format(Localizer.Get("CoursePlan.Found"), Groups.Sum(g => g.Rows.Count)) };
            if (read.WeekOne is { } week) lines.Add(string.Format(Localizer.Get("CoursePlan.Counted"), WhenText.Date(week)));
            if (read.Cut) lines.Add(string.Format(Localizer.Get("CoursePlan.Cut"), Groups.Sum(g => g.Rows.Count)));
            if (read.Pages > read.Read) lines.Add(string.Format(Localizer.Get("CoursePlan.PagesLeft"), read.Read, read.Pages));
            if (read.Unread > 0) lines.Add(string.Format(Localizer.Get("CoursePlan.Unread"), read.Unread));
            if (read.ByProgram) lines.Add(Localizer.Get("CoursePlan.ByProgram"));
            return string.Join('\n', lines);
        }
    }

    /// <summary>The year as typed.</summary>
    public string YearText
    {
        get => _yearText;
        set { if (Set(ref _yearText, value ?? string.Empty)) RaiseAnswer(); }
    }

    public DateTime? WeekPick
    {
        get => _weekPick;
        set { if (Set(ref _weekPick, value)) RaiseAnswer(); }
    }

    public bool CanAnswer => AsksYear ? int.TryParse(_yearText.Trim(), out var y) && Math.Abs(y - _clock().Year) <= 5 : AsksWeek && _weekPick is not null;

    private IEnumerable<CoursePlanRow> Rows => Groups.SelectMany(g => g.Rows);

    public bool CanWrite => ShowsList && Rows.Any(r => r.Ticked) && !Rows.Any(r => r.Lacks);

    public string WriteText => Localizer.Get("CoursePlan.Write") is var text && Rows.Count(r => r.Ticked) is var n and > 0 ? string.Format(text, n) : string.Format(text, 0);

    /// <summary>Why the button cannot be pressed: nothing ticked, or a ticked line without a name or a day.</summary>
    public string WhyNot => !ShowsList ? string.Empty : Rows.Any(r => r.Lacks) ? Localizer.Get("CoursePlan.Lacks") : Rows.Any(r => r.Ticked) ? string.Empty : Localizer.Get("CoursePlan.NoneTicked");

    public bool HasWhyNot => WhyNot.Length > 0;

    public string Message => _message?.Invoke() ?? string.Empty;
    public bool HasMessage => _message is not null;
    public bool MessageIsError => _messageIsError;

    private DateTime _firstWritten;

    private bool _edited;
    private bool _leaving;

    /// <summary>What the student put right is not written yet: 取消 or Esc says so the first time and closes the second.</summary>
    public string LeaveText => _leaving ? Localizer.Get("CoursePlan.Leave") : string.Empty;
    public bool HasLeaveText => _leaving;

    /// <summary>True when closing loses nothing the student changed, or when it was asked for a second time.</summary>
    public bool ReadyToClose()
    {
        if (!ShowsList || !_edited || _leaving) return true;
        Leaving(true);
        return false;
    }

    private void Leaving(bool on)
    {
        _leaving = on;
        OnPropertyChanged(nameof(LeaveText));
        OnPropertyChanged(nameof(HasLeaveText));
    }

    /// <summary>The menu item: a second press while it is open does nothing new.</summary>
    public async Task OpenAsync()
    {
        if (IsOpen || _path() is not { Length: > 0 } path) return;
        (_file, _year, _weekOne, _yearText, _weekPick) = (path, null, null, string.Empty, null);
        await ReadAsync();
    }

    private async Task ReadAsync()
    {
        _reading?.Cancel();
        var turn = _reading = new CancellationTokenSource();
        _progress = default;
        Groups.Clear();
        Say(null, false);
        State("reading");
        CoursePlanRead? read;
        try
        {
            var progress = new Progress<(int Done, int Total)>(p => { if (ReferenceEquals(turn, _reading) && IsReading) { _progress = p; OnPropertyChanged(nameof(ReadingText)); } });
            read = _source() is { } source ? await source.ReadCoursePlanAsync(_file, _year, _weekOne, progress, turn.Token) : null;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception) { read = new CoursePlanRead([], Failure: "CoursePlan.Failed"); }
        if (!ReferenceEquals(turn, _reading) || turn.IsCancellationRequested) return;
        _read = read;
        if (read is null) { Say(() => Localizer.Get("Calendar.Error.Unsupported"), true); State("failed"); return; }
        if (read.Failure is { } why) { Say(() => Localizer.Get(why), true); State("failed"); return; }
        if (read.Ask is not null)
        {
            if (read.Ask == "year" && _yearText.Length == 0) _yearText = read.YearGuess > 0 ? read.YearGuess.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            State("ask");
            return;
        }

        foreach (var key in new[] { "due", "holiday", "weekly" })
            if (read.Lines.Where(l => l.Group == key).Select(l => new CoursePlanRow(l, Edited, _showPage)).ToList() is { Count: > 0 } rows) Groups.Add(new CoursePlanGroup(key, rows, Edited));
        if (Groups.Count == 0)
        {
            Say(() => Localizer.Get(read.Unread > 0 && read.Unread == read.Read ? "CoursePlan.AllPictures" : "CoursePlan.Nothing"), false);
            State("failed");
            return;
        }

        State("list");
    }

    private async Task AnswerAsync()
    {
        if (!CanAnswer) return;
        if (AsksYear) _year = int.Parse(_yearText.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        else _weekOne = _weekPick;
        await ReadAsync();
    }

    private void Write()
    {
        if (!CanWrite || _source() is not { } source) return;
        var lines = Rows.Where(r => r.CanWrite).Select(r => (r.Id, r.Title.Trim(), r.Day!.Value)).ToList();
        (int Entries, int Tasks, string? Failure) done;
        try { done = source.WriteCoursePlan(_file, lines); }
        catch (Exception) { done = (0, 0, "CoursePlan.WriteFailed"); }
        if (done.Failure is { } why) { Say(() => Localizer.Get(why), true); return; }
        _firstWritten = lines.Min(l => l.Value);
        var (entries, tasks) = (done.Entries, done.Tasks);
        Say(() => string.Format(Localizer.Get("CoursePlan.Done"), entries, tasks), false);
        State("done");
        Written?.Invoke();
    }

    /// <summary>A tick, a title or a day was changed by hand.</summary>
    private void Edited()
    {
        _edited = true;
        Leaving(false);
        RaiseList();
    }

    /// <summary>取消, Esc, 关闭, or the reader opened another file: a reading that runs is stopped, nothing is written.</summary>
    public void Close()
    {
        _reading?.Cancel();
        _reading = null;
        Groups.Clear();
        _read = null;
        Say(null, false);
        State("closed");
    }

    private void Say(Func<string>? message, bool error)
    {
        (_message, _messageIsError) = (message, error);
        foreach (var name in new[] { nameof(Message), nameof(HasMessage), nameof(MessageIsError) }) OnPropertyChanged(name);
    }

    private void State(string state)
    {
        _state = state;
        _edited = false;
        Leaving(false);
        foreach (var name in new[] { nameof(IsOpen), nameof(IsReading), nameof(Asks), nameof(AsksYear), nameof(AsksWeek), nameof(ShowsList), nameof(IsDone), nameof(ShowsAgain), nameof(ReadingText), nameof(FoundText), nameof(YearText), nameof(WeekPick) })
            OnPropertyChanged(name);
        RaiseAnswer();
        RaiseList();
    }

    private void RaiseAnswer()
    {
        OnPropertyChanged(nameof(CanAnswer));
        AnswerCommand.RaiseCanExecuteChanged();
    }

    private void RaiseList()
    {
        foreach (var g in Groups) g.RefreshText();
        foreach (var name in new[] { nameof(CanWrite), nameof(WriteText), nameof(WhyNot), nameof(HasWhyNot) }) OnPropertyChanged(name);
        WriteCommand.RaiseCanExecuteChanged();
    }

    public void RefreshText()
    {
        foreach (var r in Rows) r.RefreshText();
        foreach (var name in new[] { nameof(ReadingText), nameof(FoundText), nameof(Message), nameof(LeaveText) }) OnPropertyChanged(name);
        RaiseList();
    }
}
