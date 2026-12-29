using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One task as the UI sees it. <paramref name="Level"/> is long, mid or short.</summary>
public sealed record TaskEntry(string Id, string Title, DateTime? Due, bool Done, string Level);

/// <summary>Where the keyboard should go (or what should scroll into view) after an action rebuilt the rows.</summary>
public enum TaskFocusTarget { NewBox, EditTitle, EditButton, CancelDelete, Tick, Reveal }

public sealed record TaskFocus(TaskFocusTarget Target, string Id = "");

/// <summary>
/// The tasks page (proposal UC06: the student adds, edits and completes tasks and deadlines).
/// These are the student's own entries, written directly like a calendar entry added by hand
/// (docs/PARTITION-MODEL.md); only AI changes go through the approval gate.
/// </summary>
public sealed class TasksViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Func<DateTime> _today;
    private readonly List<string> _recentlyDone = [];
    private string _newTitle = string.Empty;
    private DateTime? _newDue;
    private string _error = string.Empty;
    private string? _badDate; // what the date box could not read; worded when it is said
    private bool _showDone;
    private string _editingId = string.Empty;
    private string _armedId = string.Empty;
    // what was typed into the open editor survives a refresh (another tick, a language switch)
    private (string Title, DateTime? Due, int Level)? _draft;

    public TasksViewModel(IShellDataSource source, Func<DateTime>? today = null)
    {
        _source = source;
        _today = today ?? (() => DateTime.Today);
        AddCommand = new RelayCommand(Add);
        ToggleDoneSectionCommand = new RelayCommand(() => ShowDone = !ShowDone);
    }

    /// <summary>Raised after something was written, so the pages that show tasks read again.</summary>
    public event Action? Changed;

    /// <summary>The view moves the keyboard or scrolls; without a view nothing happens.</summary>
    public event Action<TaskFocus>? FocusRequested;

    public ObservableCollection<TaskGroup> Groups { get; } = [];

    public ObservableCollection<TaskRow> DoneRows { get; } = [];

    public RelayCommand AddCommand { get; }

    public RelayCommand ToggleDoneSectionCommand { get; }

    public string NewTitle
    {
        get => _newTitle;
        set
        {
            if (Set(ref _newTitle, value ?? string.Empty)) Error = string.Empty;
        }
    }

    public DateTime? NewDue
    {
        get => _newDue;
        set
        {
            if (Set(ref _newDue, value)) _badDate = null;
        }
    }

    public string Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _error.Length > 0;

    public bool ShowDone
    {
        get => _showDone;
        private set
        {
            if (Set(ref _showDone, value)) OnPropertyChanged(nameof(DoneChevron));
        }
    }

    public string DoneChevron => ShowDone ? "\uE70E" : "\uE70D";

    public int OpenCount { get; private set; }

    public int OverdueCount { get; private set; }

    public int DueTodayCount { get; private set; }

    public bool IsEmpty => OpenCount == 0 && DoneRows.Count == 0;

    public bool HasGroups => Groups.Count > 0;

    public bool HasDone => DoneRows.Count > 0;

    public string DoneHeader => string.Format(Localizer.Get("Tasks.Done"), DoneRows.Count);

    public string Summary => OverdueCount > 0
        ? string.Format(Localizer.Get("Tasks.Summary.Overdue"), OpenCount, OverdueCount)
        : string.Format(Localizer.Get("Tasks.Summary"), OpenCount);

    /// <summary>The page was opened: nothing armed or complained about from last time.</summary>
    public void Arrive()
    {
        _armedId = string.Empty;
        _badDate = null;
        Error = string.Empty;
        Refresh();
    }

    /// <summary>Esc: give up a pending delete or close the editor. False when there was neither.</summary>
    public bool CancelPending()
    {
        if (_armedId.Length > 0)
        {
            CancelDelete(_armedId);
            return true;
        }

        if (_editingId.Length > 0)
        {
            StopEdit();
            return true;
        }

        return false;
    }

    /// <summary>The date box held text that is not a date: say so, and do not add without it unasked.</summary>
    public void ReportBadNewDate(string? text)
    {
        _badDate = text ?? string.Empty;
        Error = DateProblem;
    }

    private string DateProblem => string.Format(Localizer.Get("Tasks.Error.Date"), _badDate);

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Error = _badDate is null ? string.Empty : DateProblem;

    public void Refresh()
    {
        var today = _today().Date;
        IReadOnlyList<TaskEntry> all;
        try
        {
            all = _source.Tasks();
        }
        catch (Exception ex)
        {
            // the rows already on screen stay; the reason is shown where adding happens
            Error = string.Format(Localizer.Get("Tasks.Error.Read"), Localizer.Reason(ex));
            return;
        }

        var open = all.Where(t => !t.Done).OrderBy(t => t.Due ?? DateTime.MaxValue).ThenBy(t => t.Title, StringComparer.CurrentCulture).ToList();

        OpenCount = open.Count;
        OverdueCount = open.Count(t => t.Due is { } d && d.Date < today);
        DueTodayCount = open.Count(t => t.Due is { } d && d.Date == today);

        Groups.Clear();
        AddGroup("Tasks.Group.Overdue", open.Where(t => t.Due is { } d && d.Date < today), overdue: true);
        AddGroup("Tasks.Group.Today", open.Where(t => t.Due is { } d && d.Date == today));
        AddGroup("Tasks.Group.Week", open.Where(t => t.Due is { } d && d.Date > today && d.Date <= today.AddDays(7)));
        AddGroup("Tasks.Group.Later", open.Where(t => t.Due is { } d && d.Date > today.AddDays(7)));
        AddGroup("Tasks.Group.NoDate", open.Where(t => t.Due is null));

        // what was ticked a moment ago comes first, so a mistake is quick to undo
        DoneRows.Clear();
        foreach (var entry in all.Where(t => t.Done).OrderByDescending(t => _recentlyDone.LastIndexOf(t.Id)))
            DoneRows.Add(Row(entry, today));

        foreach (var name in new[] { nameof(OpenCount), nameof(OverdueCount), nameof(DueTodayCount), nameof(IsEmpty), nameof(HasGroups), nameof(HasDone), nameof(DoneHeader), nameof(Summary) })
            OnPropertyChanged(name);
    }

    private void AddGroup(string key, IEnumerable<TaskEntry> entries, bool overdue = false)
    {
        var rows = entries.Select(e => Row(e, _today().Date)).ToList();
        if (rows.Count > 0) Groups.Add(new TaskGroup(Localizer.Get(key), overdue, rows));
    }

    private TaskRow Row(TaskEntry entry, DateTime today)
    {
        var row = new TaskRow(entry, DueText(entry.Due, today), !entry.Done && entry.Due is { } d && d.Date < today)
        {
            IsEditing = entry.Id == _editingId,
            DeleteArmed = entry.Id == _armedId,
        };
        if (row.IsEditing)
        {
            if (_draft is { } typed) (row.EditTitle, row.EditDue, row.EditLevelIndex) = typed;
            row.PropertyChanged += KeepDraft;
        }

        row.DoneRequested += done => SetDone(entry.Id, done);
        row.EditRequested += () => StartEdit(entry.Id);
        row.CancelRequested += StopEdit;
        row.SaveRequested += () => Save(row);
        row.DeleteRequested += () => Delete(row);
        row.CancelDeleteRequested += () => CancelDelete(row.Id);
        return row;
    }

    private void KeepDraft(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is TaskRow row && row.Id == _editingId) _draft = (row.EditTitle, row.EditDue, row.EditLevelIndex);
    }

    /// <summary>"12/04 周五 · 5 天后", "今天", "昨天" ... empty when there is no deadline.</summary>
    private static string DueText(DateTime? due, DateTime today)
    {
        if (due is not { } date) return string.Empty;
        var days = (date.Date - today).Days;
        var when = date.ToString(Localizer.Get("Tasks.DateFormat"), CultureInfo.GetCultureInfo(Localizer.Current));
        // a deadline with its clock time shows it (design 03, TM-7): 23:59 and 09:00 are a whole day apart
        if (date.TimeOfDay != TimeSpan.Zero) when += " " + date.ToString("HH:mm", CultureInfo.InvariantCulture);
        var relative = days switch
        {
            0 => Localizer.Get("Tasks.Today"),
            1 => Localizer.Get("Tasks.Tomorrow"),
            -1 => Localizer.Get("Tasks.Yesterday"),
            > 1 => string.Format(Localizer.Get("Tasks.InDays"), days),
            _ => string.Format(Localizer.Get("Tasks.DaysAgo"), -days),
        };
        return $"{when} · {relative}";
    }

    /// <summary>When a task was last added.</summary>
    private long? _addedAt;

    private void Add()
    {
        var title = NewTitle.Trim();
        if (title.Length == 0)
        {
            if (_addedAt is { } at && Environment.TickCount64 - at < CalendarViewModel.DoubleClickMs) return; // 12-24: the rest of a double click, as in the calendar
            Error = Localizer.Get("Tasks.Error.NoTitle");
            return;
        }

        if (_badDate is not null)
        {
            // blocked once with the reason; pressing again adds with what the date box shows now
            Error = DateProblem;
            _badDate = null;
            return;
        }

        var before = Ids();
        _armedId = string.Empty;
        if (!Write(_source.AddTask(title, NewDue))) return;
        _addedAt = Environment.TickCount64;
        NewTitle = string.Empty;
        NewDue = null;
        Focus(TaskFocusTarget.NewBox);
        // the new row may be below the fold (no date sorts last): bring it into view
        if (Ids().Except(before).FirstOrDefault() is { } added) Focus(TaskFocusTarget.Reveal, added);
    }

    private void SetDone(string id, bool done)
    {
        var order = Ids();
        var at = order.IndexOf(id);
        _armedId = string.Empty;
        if (_source.SetTaskDone(id, done) is { } failure)
        {
            Write(failure);
            return;
        }

        _recentlyDone.Remove(id);
        if (done) _recentlyDone.Add(id);
        Write(null);
        // the keyboard moves on to the next row, like ticking down a list
        if (at >= 0 && order.Count > 1) Focus(TaskFocusTarget.Tick, order[at + 1 < order.Count ? at + 1 : at - 1]);
    }

    private void StartEdit(string id)
    {
        _editingId = id;
        _draft = null;
        _armedId = string.Empty;
        Error = string.Empty;
        Refresh();
        Focus(TaskFocusTarget.EditTitle, id);
    }

    private void StopEdit()
    {
        var id = _editingId;
        _editingId = string.Empty;
        _draft = null;
        Error = string.Empty;
        Refresh();
        if (id.Length > 0) Focus(TaskFocusTarget.EditButton, id);
    }

    private void Save(TaskRow row)
    {
        var title = row.EditTitle.Trim();
        if (title.Length == 0)
        {
            row.EditError = Localizer.Get("Tasks.Error.NoTitle");
            return;
        }

        if (row.TakeDateProblem() is { } badDate)
        {
            row.EditError = badDate;
            return;
        }

        // a refused write keeps the editor open with what was typed
        if (_source.UpdateTask(row.Id, title, row.EditDue, row.EditLevel) is { } failure)
        {
            row.EditError = failure;
            return;
        }

        _editingId = string.Empty;
        _draft = null;
        Write(null);
        Focus(TaskFocusTarget.EditButton, row.Id);
        Focus(TaskFocusTarget.Reveal, row.Id);
    }

    private void Delete(TaskRow row)
    {
        if (_armedId != row.Id)
        {
            _armedId = row.Id;
            Refresh();
            Focus(TaskFocusTarget.CancelDelete, row.Id); // the safe choice gets the keyboard
            return;
        }

        _armedId = string.Empty;
        Write(_source.DeleteTask(row.Id));
    }

    private void CancelDelete(string id)
    {
        _armedId = string.Empty;
        Refresh();
        Focus(TaskFocusTarget.EditButton, id);
    }

    /// <summary>The ids of the rows as shown: open groups first, then the finished ones.</summary>
    private List<string> Ids() => Groups.SelectMany(g => g.Rows).Concat(DoneRows).Select(r => r.Id).ToList();

    private void Focus(TaskFocusTarget target, string id = "") => FocusRequested?.Invoke(new TaskFocus(target, id));

    /// <summary>Design 46, 2-2 (R1): the page asks its view to scroll to this row and outline it.</summary>
    public event Action<TaskRow>? RevealRequested;

    /// <summary>
    /// Design 46, 2-2 (R1, R4, R5): one task scrolled into view and outlined (a search result; 去任务页 on a calendar
    /// deadline row, design 12, 5.3). A finished task opens the folded 已完成 section, whose chevron then shows it
    /// open. The list is read again once when the task is not on it; false when it is gone.
    /// </summary>
    public bool Reveal(string id)
    {
        TaskRow? Find() => Groups.SelectMany(g => g.Rows).Concat(DoneRows).FirstOrDefault(r => r.Id == id);
        var row = Find();
        if (row is null)
        {
            Refresh();
            row = Find();
        }

        if (row is null) return false;
        if (DoneRows.Contains(row)) ShowDone = true;
        RevealRequested?.Invoke(row);
        return true;
    }

    /// <summary>Show the reason when a write was refused; otherwise read again and tell the shell.</summary>
    private bool Write(string? failure)
    {
        if (failure is not null)
        {
            Error = failure;
            Refresh();
            return false;
        }

        Error = string.Empty;
        Refresh();
        Changed?.Invoke();
        return true;
    }
}

/// <summary>One group of open tasks ("overdue", "today", ...).</summary>
public sealed record TaskGroup(string Title, bool IsOverdue, IReadOnlyList<TaskRow> Rows);

/// <summary>One task row, with its inline editor.</summary>
public sealed class TaskRow : ObservableObject
{
    private static readonly string[] Levels = ["short", "mid", "long"];
    private readonly bool _done;
    private string _editTitle;
    private DateTime? _editDue;
    private int _editLevelIndex;
    private string _editError = string.Empty;
    private string _dateProblem = string.Empty;

    public TaskRow(TaskEntry entry, string dueText, bool isOverdue)
    {
        Id = entry.Id;
        Title = entry.Title;
        DueText = dueText;
        IsOverdue = isOverdue;
        _done = entry.Done;
        _editTitle = entry.Title;
        _editDue = entry.Due;
        _editLevelIndex = Math.Max(0, Array.IndexOf(Levels, entry.Level));
        LevelText = Localizer.Get("Tasks.Level." + Levels[_editLevelIndex]);
        LevelOptions = Levels.Select(l => Localizer.Get("Tasks.Level." + l)).ToList();
        EditCommand = new RelayCommand(() => EditRequested?.Invoke());
        CancelCommand = new RelayCommand(() => CancelRequested?.Invoke());
        SaveCommand = new RelayCommand(() => SaveRequested?.Invoke());
        DeleteCommand = new RelayCommand(() => DeleteRequested?.Invoke());
        CancelDeleteCommand = new RelayCommand(() => CancelDeleteRequested?.Invoke());
        ToggleDoneCommand = new RelayCommand(() => DoneRequested?.Invoke(!_done));
    }

    public string Id { get; }
    public string Title { get; }
    public string DueText { get; }
    public bool HasDue => DueText.Length > 0;
    public bool IsOverdue { get; }
    public bool IsDone => _done;
    public string LevelText { get; }
    public IReadOnlyList<string> LevelOptions { get; }

    public bool IsEditing { get; init; }
    public bool DeleteArmed { get; init; }

    public string EditTitle
    {
        get => _editTitle;
        set
        {
            if (Set(ref _editTitle, value ?? string.Empty)) EditError = string.Empty;
        }
    }

    public DateTime? EditDue
    {
        get => _editDue;
        set
        {
            if (Set(ref _editDue, value)) _dateProblem = string.Empty;
        }
    }

    public int EditLevelIndex
    {
        get => _editLevelIndex;
        set => Set(ref _editLevelIndex, value);
    }

    public string EditLevel => Levels[Math.Clamp(_editLevelIndex, 0, Levels.Length - 1)];

    public string EditError
    {
        get => _editError;
        set
        {
            if (Set(ref _editError, value)) OnPropertyChanged(nameof(HasEditError));
        }
    }

    public bool HasEditError => _editError.Length > 0;

    public void ReportBadDate(string? text)
    {
        _dateProblem = string.Format(Localizer.Get("Tasks.Error.Date"), text ?? string.Empty);
        EditError = _dateProblem;
    }

    /// <summary>The unread-date problem, once: the next Save goes through with what the box shows.</summary>
    public string? TakeDateProblem()
    {
        if (_dateProblem.Length == 0) return null;
        var problem = _dateProblem;
        _dateProblem = string.Empty;
        return problem;
    }

    public string DoneName => Localizer.Get(_done ? "Tasks.MarkOpen" : "Tasks.MarkDone");
    public string EditName => Localizer.Get("Tasks.Edit");
    public string DeleteName => Localizer.Get(DeleteArmed ? "Tasks.DeleteConfirm" : "Tasks.Delete");
    public string SaveName => Localizer.Get("Tasks.Save");
    public string CancelName => Localizer.Get("Dialog.Cancel");

    // what a screen reader says: the action and which task it is about
    public string DoneLabel => $"{DoneName}: {Title}";
    public string EditLabel => $"{EditName}: {Title}";
    public string DeleteLabel => $"{DeleteName}: {Title}";
    public string CancelDeleteLabel => $"{CancelName}: {Title}";

    public RelayCommand ToggleDoneCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand CancelDeleteCommand { get; }

    public event Action<bool>? DoneRequested;
    public event Action? EditRequested;
    public event Action? CancelRequested;
    public event Action? SaveRequested;
    public event Action? DeleteRequested;
    public event Action? CancelDeleteRequested;
}
