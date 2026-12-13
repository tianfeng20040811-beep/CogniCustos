using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// What a pending item would write, as far as the student may correct it before confirming
/// (proposal UC10: confirm, edit or reject). <paramref name="HasEvent"/>: it writes a calendar
/// entry; <paramref name="HasTask"/>: it writes a task. Times are "HH:mm". <paramref name="Link"/> (design 26, R15): the
/// entry's class link, empty for none; <paramref name="LinkChoices"/> (R16): the meeting links of a notice that had several.
/// </summary>
public sealed record PendingDraft(
    string Title, DateTime? Date, string Start, string End, string Place, DateTime? Due,
    bool HasEvent, bool HasTask, string Link = "", IReadOnlyList<string>? LinkChoices = null);

/// <summary>R16: one of a notice's meeting links as a button in the edit form; a press puts it in the link box.</summary>
public sealed record LinkChoiceView(string Url, string Text, RelayCommand Pick);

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
    private string _link;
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
        _link = draft.Link;
        Choices = (draft.LinkChoices ?? []).Select(url => new LinkChoiceView(url, LinkView.Short(url), new RelayCommand(() => Link = url))).ToList();
    }

    /// <summary>Design 26, R15: the class link, shown in full so the student can check it; empty removes it.</summary>
    public string Link
    {
        get => _link;
        set => Change(ref _link, value ?? string.Empty);
    }

    public string LinkLabel => Localizer.Get("Link.Label");

    public string LinkHint => Localizer.Get("Link.Hint");

    /// <summary>R16: the notice's meeting links, one button each.</summary>
    public IReadOnlyList<LinkChoiceView> Choices { get; }

    public bool HasChoices => ShowEvent && Choices.Count > 0;

    public string ChoicesLabel => Localizer.Get("Link.Choices");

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
        Link = ShowEvent ? Link.Trim() : _original.Link,
    };

    public void RefreshText()
    {
        OnPropertyChanged(nameof(DateLabel));
        OnPropertyChanged(nameof(LinkLabel));
        OnPropertyChanged(nameof(LinkHint));
        OnPropertyChanged(nameof(ChoicesLabel));
    }

    private void Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name)) Error = string.Empty;
    }
}
