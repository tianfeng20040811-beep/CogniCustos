using System.Collections.ObjectModel;
using System.Windows.Input;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>[C12] Design 40, 3-3: where a proposal shown as a card in the conversation stands now, asked by its id.</summary>
public enum ChatCardState
{
    /// <summary>Still under To confirm: the card shows 确认, 修改 and 忽略.</summary>
    Waiting,

    /// <summary>Written, whichever way it was confirmed: 「已写进日历」 and 「去日历」; for a task 「已记进任务」 and 「去任务」.</summary>
    Written,

    /// <summary>Ignored, whichever way: 「已忽略」.</summary>
    Ignored,

    /// <summary>Not found any more: 「已在待确认页处理」.</summary>
    Gone,

    /// <summary>Written, then taken back (design 48, 4-3): 「已撤销」.</summary>
    Undone,
}

/// <summary>[C12] Design 22, 4.1: an entry typed in the conversation: the student's words for its date and time, and whether its end was set by rule.</summary>
public sealed record CardSaid(string Words, bool EndAssumed);

/// <summary>
/// [C12] Design 22, 4.1: one card under an answer for a proposal the turn put under To confirm: the title, when, where (only when
/// there is a place), the basis and hint lines, then 确认 / 修改 / 忽略. The card keeps no decision of its own (design 40, 3-3): the shell
/// asks the source by the proposal's id each time it draws the conversation and each time To confirm is read again, and every card
/// with that id, in older answers too, changes with it. What it last showed stays when the proposal is decided.
/// </summary>
public sealed class ChatCardViewModel : ObservableObject
{
    private string _title = string.Empty;
    private string _when = string.Empty;
    private string? _place;
    private DateTime? _day;
    private ChatCardState _state = ChatCardState.Waiting;
    private bool _canRevise;
    private bool _busy;
    private string? _failure;

    public ChatCardViewModel(string reference, Action<ChatCardViewModel> confirm, Action<ChatCardViewModel> revise,
        Action<ChatCardViewModel> ignore, Action<ChatCardViewModel> goCalendar, Action<ChatCardViewModel>? goTasks = null)
    {
        Reference = reference;
        ConfirmCommand = new RelayCommand(() => confirm(this));
        ReviseCommand = new RelayCommand(() => revise(this));
        IgnoreCommand = new RelayCommand(() => ignore(this));
        GoCalendarCommand = new RelayCommand(() => goCalendar(this));
        GoTasksCommand = new RelayCommand(() => goTasks?.Invoke(this));
    }

    /// <summary>The proposal's id: what the card asks about.</summary>
    public string Reference { get; }

    public string Title => _title;

    /// <summary>The date and the times as the calendar writes them (<see cref="WhenText"/>), 「全天」 for a whole day.</summary>
    public string When => _when;

    public string? Place => _place;

    public bool HasPlace => !string.IsNullOrWhiteSpace(_place);

    /// <summary>The basis line, then the hints: what the date rests on and what to check (13 px, amber, as on To confirm).</summary>
    public ObservableCollection<string> Lines { get; } = [];

    public bool HasLines => Lines.Count > 0;

    /// <summary>The day the entry is on, for 「去日历」.</summary>
    public DateTime? Day => _day;

    public ChatCardState State => _state;

    public bool IsWaiting => _state == ChatCardState.Waiting;

    /// <summary>The proposal writes a task, not a calendar entry (12-17 ruling): its own words once written.</summary>
    public bool IsTask { get; private set; }

    public bool IsWritten => _state == ChatCardState.Written && !IsTask;

    public bool IsTaskWritten => _state == ChatCardState.Written && IsTask;

    public bool IsIgnored => _state == ChatCardState.Ignored;

    public bool IsGone => _state == ChatCardState.Gone;

    public bool IsUndone => _state == ChatCardState.Undone;

    private UndoGroupViewModel? _undo;

    /// <summary>Design 48, 4-3 R7: 「撤销」 beside 「已写进日历」; null when the entry cannot be taken back.</summary>
    public UndoGroupViewModel? Undo
    {
        get => _undo;
        set
        {
            if (Set(ref _undo, value)) OnPropertyChanged(nameof(HasUndo));
        }
    }

    public bool HasUndo => _undo is not null;

    /// <summary>修改 is offered only when the source has a form for the entry (as on To confirm).</summary>
    public bool CanRevise => IsWaiting && _canRevise;

    /// <summary>The write is running: the buttons go grey and the card says so.</summary>
    public bool Busy
    {
        get => _busy;
        set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(CanPress));
        }
    }

    public bool CanPress => IsWaiting && !_busy;

    /// <summary>The sentence the source gave when the write or the decision was refused; the buttons stay.</summary>
    public string? Failure
    {
        get => _failure;
        set
        {
            if (!Set(ref _failure, string.IsNullOrWhiteSpace(value) ? null : value.Trim())) return;
            OnPropertyChanged(nameof(HasFailure));
        }
    }

    public bool HasFailure => _failure is not null;

    public ICommand ConfirmCommand { get; }

    public ICommand ReviseCommand { get; }

    public ICommand IgnoreCommand { get; }

    public ICommand GoCalendarCommand { get; }

    public ICommand GoTasksCommand { get; }

    /// <summary>Still waiting: drawn again from the To confirm row with this id.</summary>
    public void ShowWaiting(string title, string when, string? place, IReadOnlyList<string> lines, DateTime? day, bool canRevise,
        bool isTask = false)
    {
        IsTask = isTask;
        _title = title;
        _when = when;
        _place = string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        _day = day;
        _canRevise = canRevise;
        Lines.Clear();
        foreach (var line in lines) Lines.Add(line);
        SetState(ChatCardState.Waiting);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(When));
        OnPropertyChanged(nameof(Place));
        OnPropertyChanged(nameof(HasPlace));
        OnPropertyChanged(nameof(HasLines));
        OnPropertyChanged(nameof(Day));
    }

    /// <summary>Decided, or gone: the lines it showed last stay; the buttons give way to what happened.</summary>
    public void ShowDecided(ChatCardState state)
    {
        Failure = null;
        SetState(state);
    }

    private void SetState(ChatCardState state)
    {
        _state = state;
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(IsWritten));
        OnPropertyChanged(nameof(IsTaskWritten));
        OnPropertyChanged(nameof(IsIgnored));
        OnPropertyChanged(nameof(IsGone));
        OnPropertyChanged(nameof(IsUndone));
        OnPropertyChanged(nameof(CanRevise));
        OnPropertyChanged(nameof(CanPress));
    }
}

/// <summary>[C12] Design 22, 4.1: the basis and hint lines of a card in the conversation.</summary>
public static class ChatCardText
{
    /// <summary>
    /// A picture's or pasted text's entry: the same lines as its row on To confirm (design 31, section 4: the basis lines first).
    /// A typed one: the student's words, then that the end was set to one hour. Any entry on a day already over says so. Last, what
    /// the entry overlaps, as its row on To confirm says it ([C19] design 31, step 5, R10), worked out again at every read (R9).
    /// </summary>
    public static IReadOnlyList<string> Lines(CardItem row, DateTime? day, DateTime today)
    {
        var lines = new List<string>();
        if (row.Origin is { } origin) lines.AddRange(ImageCautions.Of(origin));
        else if (row.Said is { } said)
        {
            lines.Add(string.Format(Localizer.Get("Chat.Card.Said"), said.Words));
            if (said.EndAssumed) lines.Add(Localizer.Get("Chat.Card.EndAssumed"));
        }

        if (row.Was is { } was) lines.Add(string.Format(Localizer.Get("Chat.Card.Was"), was));   // design 50, B5
        if (day is { } d && d.Date < today.Date) lines.Add(Localizer.Get("Chat.Card.Past"));
        lines.AddRange(row.TimeHints);
        return lines;
    }
}
