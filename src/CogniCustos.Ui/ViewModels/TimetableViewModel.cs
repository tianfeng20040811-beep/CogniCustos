using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One class of the week: every box can be changed, the line can be taken out; under it stands how often it will be written.</summary>
public sealed class TimetableRow : ObservableObject
{
    private static readonly DayOfWeek[] Order = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private readonly Action _changed;
    private int _day;
    private string _start;
    private string _end;
    private string _title;
    private string _place;
    private string _weeks;
    private bool _unsure;
    private TimetableCount? _count;

    public TimetableRow(TimetableLine line, Action changed, Action<TimetableRow> remove)
    {
        (_changed, _day, _start, _end, _title, _place, _weeks, _unsure) = (changed, Array.IndexOf(Order, line.Day), line.Start, line.End, line.Title, line.Place, line.Weeks, line.Unsure);
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public IReadOnlyList<string> Days => [.. Order.Select(d => Localizer.Get("Timetable.Day." + (int)d))];

    public int DayIndex { get => _day; set { if (value >= 0 && Set(ref _day, value)) Touched(); } }
    public string Start { get => _start; set { if (Set(ref _start, value ?? string.Empty)) Touched(); } }
    public string End { get => _end; set { if (Set(ref _end, value ?? string.Empty)) Touched(); } }
    public string Title { get => _title; set { if (Set(ref _title, value ?? string.Empty)) { OnPropertyChanged(nameof(RemoveName)); Touched(); } } }
    public string Place { get => _place; set { if (Set(ref _place, value ?? string.Empty)) Touched(); } }
    public string Weeks { get => _weeks; set { if (Set(ref _weeks, value ?? string.Empty)) Touched(); } }

    public RelayCommand RemoveCommand { get; }

    public string RemoveName => Localizer.Get("Timetable.Remove") + " · " + Title;

    /// <summary>What the calendar's own time boxes read ("9:00", "0900", "3 pm", "下午3点") as "09:00"; null: no hour of the day, or it could be two.</summary>
    private static string? Clock(string text) => ClockWords.Read(text) is { } t ? t.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : null;

    /// <summary>The class as it will be written; null while something is missing or cannot be read (<see cref="NoteText"/> says what).</summary>
    public TimetableLine? Line(Func<string, bool> weeksReadable) => Problem(weeksReadable) is null
        ? new TimetableLine(Order[_day], Clock(_start)!, _end.Trim().Length == 0 ? string.Empty : Clock(_end)!, _title.Trim(), _place.Trim(), _weeks.Trim()) : null;

    private string? Problem(Func<string, bool> weeksReadable) =>
        _title.Trim().Length == 0 ? "Timetable.Need.Title"
        : Clock(_start) is not { } start || _end.Trim().Length > 0 && Clock(_end) is null ? "Timetable.Need.Clock"
        : _end.Trim().Length > 0 && string.CompareOrdinal(Clock(_end), start) <= 0 ? "Timetable.Need.Order"
        : !weeksReadable(_weeks.Trim()) ? "Timetable.Need.Weeks" : null;

    internal void Show(TimetableCount? count, Func<string, bool> weeksReadable)
    {
        _count = count;
        _problem = Problem(weeksReadable);
        foreach (var name in new[] { nameof(NoteText), nameof(HasNote), nameof(NoteIsProblem) }) OnPropertyChanged(name);
    }

    private string? _problem;

    public bool NoteIsProblem => _problem is not null || _unsure;

    /// <summary>What is wrong with it, else what to look at, else "共 14 次" with what is there already and what it overlaps.</summary>
    public string NoteText
    {
        get
        {
            var said = new List<string>();
            if (_problem is { } key) said.Add(Localizer.Get(key));
            else if (_unsure) said.Add(Localizer.Get("Timetable.Unsure"));
            if (_problem is null && _count is { } c)
            {
                said.Add(string.Format(Localizer.Get("Timetable.Times"), c.Times));
                if (c.Already > 0) said.Add(string.Format(Localizer.Get("Timetable.Already"), c.Already));
                if (c is { Clashes: > 0, FirstClash: { } day }) said.Add(string.Format(Localizer.Get("Timetable.Clash"), c.Clashes, c.ClashTitle, WhenText.Date(day)));
            }

            // a sentence that goes on ends without its stop
            return string.Join(Localizer.Get("Timetable.Between"), said.Select((s, i) => i < said.Count - 1 ? s.TrimEnd('。', '.') : s));
        }
    }

    public bool HasNote => NoteText.Length > 0;

    private void Touched()
    {
        _unsure = false;   // looked at
        _changed();
    }

    public void RefreshText()
    {
        var day = _day;
        _day = -1; // the box is emptied by a new list and does not read a number again that did not change (as the calendar's type)
        OnPropertyChanged(nameof(DayIndex));
        OnPropertyChanged(nameof(Days));
        _day = day;
        foreach (var name in new[] { nameof(DayIndex), nameof(RemoveName), nameof(NoteText) }) OnPropertyChanged(name);
    }
}

/// <summary>Days with no class: a mid-semester break, a public holiday.</summary>
public sealed class TimetableOff : ObservableObject
{
    private readonly Action _changed;
    private DateTime? _from;
    private DateTime? _to;

    public TimetableOff(Action changed, Action<TimetableOff> remove) => (_changed, RemoveCommand) = (changed, new RelayCommand(() => remove(this)));

    public DateTime? From { get => _from; set { if (Set(ref _from, value)) _changed(); } }
    public DateTime? To { get => _to; set { if (Set(ref _to, value)) _changed(); } }
    public RelayCommand RemoveCommand { get; }

    /// <summary>One day off needs only its first day.</summary>
    internal (DateTime From, DateTime To)? Days => _from is { } from && (_to ?? from) is var to && to >= from ? (from, to) : null;

    internal bool Lacks => (_from is not null || _to is not null) && Days is null;
}

/// <summary>
/// Design 48, 4-2: 日历 › 更多 › 从课表图片加每周的课. The picture is read by the built-in reader and laid out by where the words stand; the student sees the
/// week as a list, puts right what is wrong, gives the first and the last day, and presses one button. Nothing is written before that.
/// </summary>
public sealed class TimetableViewModel : ObservableObject, ILocalizedViewModel
{
    private readonly Func<IShellDataSource?> _source;
    private readonly Func<DateTime> _clock;
    private CancellationTokenSource? _reading;
    private string _state = "closed";
    private DateTime? _from;
    private DateTime? _to;
    private bool _cut;
    private Func<string>? _message;
    private bool _messageIsError;

    public TimetableViewModel(Func<IShellDataSource?> source, Func<DateTime> clock)
    {
        (_source, _clock) = (source, clock);
        CloseCommand = new RelayCommand(() => { if (ReadyToClose()) Close(); });
        AddRowCommand = new RelayCommand(() => { Rows.Add(new TimetableRow(new TimetableLine(DayOfWeek.Monday, "", "", "", "", ""), Edited, Remove)); Edited(); });
        AddOffCommand = new RelayCommand(() => { Off.Add(new TimetableOff(Edited, RemoveOff)); Edited(); });
        WriteCommand = new RelayCommand(Write, () => CanWrite);
        CalendarCommand = new RelayCommand(() => { var day = _firstDay; Close(); CalendarRequested?.Invoke(day); });
        PictureCommand = new RelayCommand(() => ShowPicture(!_showsPicture));
    }

    public event Action? Written;

    /// <summary>「看日历」 after writing, with the first day of the classes.</summary>
    public event Action<DateTime>? CalendarRequested;

    public ObservableCollection<TimetableRow> Rows { get; } = [];
    public ObservableCollection<TimetableOff> Off { get; } = [];

    public RelayCommand CloseCommand { get; }
    public RelayCommand AddRowCommand { get; }
    public RelayCommand AddOffCommand { get; }
    public RelayCommand WriteCommand { get; }
    public RelayCommand CalendarCommand { get; }

    public RelayCommand PictureCommand { get; }

    private Avalonia.Media.Imaging.Bitmap? _picture;
    private bool _showsPicture;

    /// <summary>The picture itself, to check the list against; shown over it when the student asks.</summary>
    public Avalonia.Media.Imaging.Bitmap? Picture => _picture;
    public bool HasPicture => _picture is not null && ShowsList;
    public bool ShowsPicture => HasPicture && _showsPicture;
    public string PictureText => Localizer.Get(_showsPicture ? "Timetable.Picture.Hide" : "Timetable.Picture.Show");

    private void ShowPicture(bool on)
    {
        _showsPicture = on;
        foreach (var name in new[] { nameof(Picture), nameof(HasPicture), nameof(ShowsPicture), nameof(PictureText) }) OnPropertyChanged(name);
    }

    private void TakePicture(byte[]? bytes)
    {
        var old = _picture;
        try { _picture = bytes is null ? null : new Avalonia.Media.Imaging.Bitmap(new MemoryStream(bytes)); }
        catch (Exception) { _picture = null; }
        ShowPicture(false);
        old?.Dispose();
    }

    public bool IsOpen => _state != "closed";
    public bool IsReading => _state == "reading";
    public bool ShowsList => _state == "list";
    public bool IsDone => _state == "done";
    public bool ShowsPick => _state == "failed";

    public DateTime? From { get => _from; set { if (Set(ref _from, value)) Edited(); } }
    public DateTime? To { get => _to; set { if (Set(ref _to, value)) Edited(); } }

    private (int Done, int Total) _progress;

    /// <summary>A dense timetable on a slow computer takes longer than ten seconds: how many of its lines are read (design 53, row 8).</summary>
    public string ReadingText => _progress.Total > 0 ? string.Format(Localizer.Get("Timetable.ReadingOf"), _progress.Done, _progress.Total) : Localizer.Get("Timetable.Reading");

    public string FoundText => string.Format(Localizer.Get("Timetable.Found"), Rows.Count);

    public string Message => _message?.Invoke() ?? string.Empty;
    public bool HasMessage => _message is not null;
    public bool MessageIsError => _messageIsError;

    private int _times;
    private int _already;
    private DateTime _firstDay;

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

    /// <summary>Why the button is off: a line is not finished, the days are missing or the wrong way round, nothing to write.</summary>
    public string WhyNot => !ShowsList ? string.Empty
        : Rows.Count == 0 ? Localizer.Get("Timetable.NoRows")
        : Lines() is null ? Localizer.Get("Timetable.Lacks")
        : _from is null || _to is null ? Localizer.Get("Timetable.NeedDays")
        : _to < _from ? Localizer.Get("Timetable.DaysOrder")
        : Off.Any(o => o.Lacks) ? Localizer.Get("Timetable.OffLacks")
        : _cut ? Localizer.Get("Timetable.Cut")
        : _times == 0 ? Localizer.Get("Timetable.NoTimes")
        : _times == _already ? Localizer.Get("Timetable.AllThere") : string.Empty;

    public bool HasWhyNot => WhyNot.Length > 0;
    public bool CanWrite => ShowsList && WhyNot.Length == 0;
    public string WriteText => string.Format(Localizer.Get("Timetable.Write"), Math.Max(0, _times - _already));

    private bool WeeksReadable(string weeks) => _source()?.WeeksReadable(weeks) ?? weeks.Length == 0;

    /// <summary>The page picked a picture: its bytes, or why it could not be used.</summary>
    public async Task OpenAsync(byte[]? picture, string? problem = null)
    {
        _reading?.Cancel();
        var turn = _reading = new CancellationTokenSource();
        Rows.Clear();
        Off.Clear();
        (_from, _to, _times, _already, _cut) = (null, null, 0, 0, false);
        Say(null, false);
        TakePicture(picture);
        if (picture is null)
        {
            Say(() => problem is { } said ? Localizer.Get(said) : Localizer.Get("Timetable.Problem.none"), true);
            State("failed");
            return;
        }

        _progress = default;
        State("reading");
        TimetableRead? read;
        try
        {
            var progress = new Progress<(int Done, int Total)>(p => { if (ReferenceEquals(turn, _reading) && IsReading) { _progress = p; OnPropertyChanged(nameof(ReadingText)); } });
            read = _source() is { } source ? await source.ReadTimetableAsync(picture, progress, turn.Token) : null;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception) { read = new TimetableRead([], "failed"); }
        if (!ReferenceEquals(turn, _reading) || turn.IsCancellationRequested) return;
        if (read is null || read.Lines.Count == 0)
        {
            var key = read is null ? "Calendar.Error.Unsupported" : "Timetable.Problem." + (read.Problem.Length > 0 ? read.Problem : "none");
            Say(() => Localizer.Get(key), true);
            State("failed");
            return;
        }

        foreach (var line in read.Lines) Rows.Add(new TimetableRow(line, Edited, Remove));
        State("list");
        Recount();
    }

    private void Remove(TimetableRow row)
    {
        Rows.Remove(row);
        Edited();
    }

    private void RemoveOff(TimetableOff off)
    {
        Off.Remove(off);
        Edited();
    }

    private List<TimetableLine>? Lines()
    {
        var lines = Rows.Select(r => r.Line(WeeksReadable)).ToList();
        return lines.Any(l => l is null) ? null : lines!;
    }

    /// <summary>A line or a day was changed by hand.</summary>
    private void Edited()
    {
        _edited = true;
        Leaving(false);
        Recount();
    }

    /// <summary>After every change: how often each class would be written, with what is there and what overlaps.</summary>
    private void Recount()
    {
        (_times, _already, _cut) = (0, 0, false);
        (IReadOnlyList<TimetableCount> Counts, bool Cut)? told = null;
        // the lines that are complete are counted while another one is not
        var ready = Rows.Select(r => (Row: r, Line: r.Line(WeeksReadable))).ToList();
        if (_from is { } from && _to is { } to && to >= from && !Off.Any(o => o.Lacks) && ready.Any(r => r.Line is not null))
            try { told = _source()?.CountTimetable(ready.Where(r => r.Line is not null).Select(r => r.Line!).ToList(), from, to, OffDays()); }
            catch (Exception) { told = null; }
        var at = 0;
        foreach (var (row, line) in ready) row.Show(line is not null && told is { } t && at < t.Counts.Count ? t.Counts[at++] : null, WeeksReadable);
        if (told is { } all) (_times, _already, _cut) = (all.Counts.Sum(c => c.Times), all.Counts.Sum(c => c.Already), all.Cut);
        RaiseList();
    }

    private List<(DateTime From, DateTime To)> OffDays() => Off.Select(o => o.Days).OfType<(DateTime, DateTime)>().ToList();

    private void Write()
    {
        if (!CanWrite || Lines() is not { } lines || _source() is not { } source || _from is not { } from || _to is not { } to) return;
        (int Written, int Already, string? Failure) done;
        try { done = source.WriteTimetable(lines, from, to, OffDays()); }
        catch (Exception) { done = (0, 0, "Timetable.WriteFailed"); }
        if (done.Failure is { } why) { Say(() => Localizer.Get(why), true); return; }
        _firstDay = from;
        var (written, already) = (done.Written, done.Already);
        Say(() => string.Format(Localizer.Get(already > 0 ? "Timetable.DoneSome" : "Timetable.Done"), written, already), false);
        State("done");
        Written?.Invoke();
    }

    public void Close()
    {
        _reading?.Cancel();
        _reading = null;
        Rows.Clear();
        Off.Clear();
        TakePicture(null);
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
        foreach (var name in new[] { nameof(IsOpen), nameof(IsReading), nameof(ReadingText), nameof(ShowsList), nameof(IsDone), nameof(ShowsPick), nameof(From), nameof(To), nameof(HasPicture), nameof(ShowsPicture) }) OnPropertyChanged(name);
        RaiseList();
    }

    private void RaiseList()
    {
        foreach (var name in new[] { nameof(FoundText), nameof(WhyNot), nameof(HasWhyNot), nameof(CanWrite), nameof(WriteText) }) OnPropertyChanged(name);
        WriteCommand.RaiseCanExecuteChanged();
    }

    public void RefreshText()
    {
        foreach (var r in Rows) r.RefreshText();
        OnPropertyChanged(nameof(Message));
        OnPropertyChanged(nameof(PictureText));
        OnPropertyChanged(nameof(LeaveText));
        OnPropertyChanged(nameof(ReadingText));
        RaiseList();
    }
}
