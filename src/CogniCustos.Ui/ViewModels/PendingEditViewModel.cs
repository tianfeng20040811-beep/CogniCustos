using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// What a pending item would write, as far as the student may correct it before confirming
/// (proposal UC10: confirm, edit or reject). <paramref name="HasEvent"/>: it writes a calendar
/// entry; <paramref name="HasTask"/>: it writes a task. Times are "HH:mm".
/// </summary>
public sealed record PendingDraft(
    string Title, DateTime? Date, string Start, string End, string Place, DateTime? Due,
    bool HasEvent, bool HasTask);

/// <summary>The edit form of a pending item. Saving keeps it pending; only Confirm writes it.</summary>
public sealed class PendingEditViewModel : ObservableObject
{
    private readonly PendingDraft _original;
    private string _title;
    private DateTime? _date;
    private string _start;
    private string _end;
    private string _place;
    private DateTime? _due;
    private string _error = string.Empty;

    public PendingEditViewModel(PendingDraft draft)
    {
        _original = draft;
        // a mail deadline is both the calendar day and the task's due date: one field then
        SharesDate = draft.HasEvent && draft.HasTask && draft.Due == draft.Date;
        _title = draft.Title;
        _date = draft.Date;
        _start = draft.Start;
        _end = draft.End;
        _place = draft.Place;
        _due = draft.Due;
    }

    public bool SharesDate { get; }

    public bool ShowEvent => _original.HasEvent;

    public bool ShowDue => _original.HasTask && !SharesDate;

    public string DateLabel => Localizer.Get(SharesDate ? "Revise.DateAndDue" : "Revise.Date");

    public string Title
    {
        get => _title;
        set => Change(ref _title, value ?? string.Empty);
    }

    public DateTime? Date
    {
        get => _date;
        set
        {
            if (Set(ref _date, value)) Error = string.Empty;
        }
    }

    public string Start
    {
        get => _start;
        set => Change(ref _start, value ?? string.Empty);
    }

    public string End
    {
        get => _end;
        set => Change(ref _end, value ?? string.Empty);
    }

    public string Place
    {
        get => _place;
        set => Change(ref _place, value ?? string.Empty);
    }

    public DateTime? Due
    {
        get => _due;
        set
        {
            if (Set(ref _due, value)) Error = string.Empty;
        }
    }

    public string Error
    {
        get => _error;
        set
        {
            if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _error.Length > 0;

    /// <summary>The corrected values; fields the form does not show stay as they were.</summary>
    public PendingDraft ToDraft() => _original with
    {
        Title = Title.Trim(),
        Date = ShowEvent ? Date : _original.Date,
        Start = ShowEvent ? Start.Trim() : _original.Start,
        End = ShowEvent ? End.Trim() : _original.End,
        Place = ShowEvent ? Place.Trim() : _original.Place,
        Due = SharesDate ? Date : ShowDue ? Due : _original.Due,
    };

    public void RefreshText() => OnPropertyChanged(nameof(DateLabel));

    private void Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name)) Error = string.Empty;
    }
}
