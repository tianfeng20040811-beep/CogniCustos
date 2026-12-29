using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// What a pending item would write, as far as the student may correct it before confirming
/// (proposal UC10: confirm, edit or reject). <paramref name="HasEvent"/>: it writes a calendar
/// entry; <paramref name="HasTask"/>: it writes a task. Times are "HH:mm". <paramref name="Link"/> (design 26, R15): the
/// entry's class link, empty for none; <paramref name="LinkChoices"/> (R16): the meeting links of a notice that had several.
/// <paramref name="Category"/>: the stored type of an entry in the calendar, empty for none; null: the form does not ask for it.
/// </summary>
public sealed record PendingDraft(
    string Title, DateTime? Date, string Start, string End, string Place, DateTime? Due,
    bool HasEvent, bool HasTask, string Link = "", IReadOnlyList<string>? LinkChoices = null, string? Category = null);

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
    private readonly Func<DateTime, TimeSpan, TimeSpan, IReadOnlyList<ClashInfo>>? _clashes;
    private (DateTime Day, TimeSpan Start, TimeSpan End)? _clashKey;
    private readonly Func<DateTime, TimeSpan, TimeSpan, DayLoad?>? _load;
    private IReadOnlyList<ClashInfo> _clashFound = [];
    private DayLoad? _loadFound;
    private readonly string _loadSentence;
    private IReadOnlyList<string>? _categoryOptions;
    private int _category;
    private string _dateProblem = string.Empty;
    private IReadOnlyList<string> _clashLines = [];

    /// <param name="draft">What the item would write now.</param>
    /// <param name="clashes">
    /// Design 31, R11: what a day and two times overlap, with this item itself left out (the data source's <c>Clashes</c> with
    /// <c>waiting:{id}</c>); null shows no overlap hint.
    /// </param>
    /// <param name="load">Design 58: how full that day is with this item and everything else waiting for it; null says nothing.</param>
    /// <param name="loadSentence">The sentence that says so.</param>
    public PendingEditViewModel(PendingDraft draft, Func<DateTime, TimeSpan, TimeSpan, IReadOnlyList<ClashInfo>>? clashes = null,
        Func<DateTime, TimeSpan, TimeSpan, DayLoad?>? load = null, string loadSentence = "Day.Full.Waiting")
    {
        _original = draft;
        _loadSentence = loadSentence;
        _category = Math.Max(0, Array.IndexOf(CalendarViewModel.Categories, draft.Category ?? string.Empty));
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
        _clashes = clashes;
        _load = load;
        CheckClashes();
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

    /// <summary>Design 48, 4-4 R9: 考试, 上课, 截止, 学习; for an entry of the calendar only.</summary>
    public bool ShowCategory => ShowEvent && _original.Category is not null;

    public string CategoryLabel => Localizer.Get("Calendar.Form.Category");

    public IReadOnlyList<string> CategoryOptions => _categoryOptions ??= CalendarViewModel.CategoryNames;

    public int CategoryIndex
    {
        get => _category;
        set
        {
            if (value >= 0 && value < CalendarViewModel.Categories.Length) Set(ref _category, value);   // the list drawn again in another language says -1
        }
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
            if (!Set(ref _date, value)) return;
            Error = _dateProblem = string.Empty;
            CheckClashes();
        }
    }

    public string Start
    {
        get => _start;
        set
        {
            Change(ref _start, value ?? string.Empty);
            CheckClashes();
        }
    }

    public string End
    {
        get => _end;
        set
        {
            Change(ref _end, value ?? string.Empty);
            CheckClashes();
        }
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
            if (Set(ref _due, value)) Error = _dateProblem = string.Empty;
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

    /// <summary>What was typed in the date box is no date: the box goes back to the day before, and the next press of Save would take that one unasked.</summary>
    public void ReportBadDate(string? text) => Error = _dateProblem = string.Format(Localizer.Get("Tasks.Error.Date"), text ?? string.Empty);

    /// <summary>The unread date, once: the press on Save that made the box give up its text says it, the next one saves the day the box shows.</summary>
    public bool StopsAtBadDate()
    {
        if (_dateProblem.Length == 0) return false;
        (Error, _dateProblem) = (_dateProblem, string.Empty);
        return true;
    }

    /// <summary>Design 31, R11: what the date and times overlap, in the cards' words (two named, then how many more).</summary>
    public IReadOnlyList<string> ClashLines => _clashLines;

    /// <summary>R11: shown under the times only when there is an overlap; it never stops the form from being saved.</summary>
    public bool HasClash => ShowEvent && _clashLines.Count > 0;

    /// <summary>
    /// R11: worked out when there is a date and both times can be read with the end after the start; again when one of them
    /// changes (the same values are not asked twice), and with <paramref name="again"/> after the calendar or To confirm is read
    /// again. A data source that fails reads as no overlap.
    /// </summary>
    public void CheckClashes(bool again = false)
    {
        (DateTime Day, TimeSpan Start, TimeSpan End)? key = ShowEvent && _clashes is not null && _date is { } day
            && Clock(_start) is { } start && Clock(_end) is { } end && end > start
                ? (day.Date, start, end)
                : null;
        if (!again && key == _clashKey) return;
        _clashKey = key;

        IReadOnlyList<ClashInfo> found;
        try
        {
            found = key is { } at ? _clashes!(at.Day, at.Start, at.End) : [];
            _loadFound = key is { } on ? _load?.Invoke(on.Day, on.Start, on.End) : null;
        }
        catch (Exception)
        {
            found = [];
            _loadFound = null;
        }

        _clashFound = found;
        SayClashes();
    }

    private void SayClashes()
    {
        _clashLines = _loadFound?.Sentence(_loadSentence) is { } full ? [.. ClashText.Lines(_clashFound), full] : ClashText.Lines(_clashFound);
        OnPropertyChanged(nameof(ClashLines));
        OnPropertyChanged(nameof(HasClash));
    }

    /// <summary>The times the form saves, read like those of the calendar's form: "9:00", "1500", "3pm", "下午3点" (<see cref="ClockWords"/>).</summary>
    private static TimeSpan? Clock(string text) => ClockWords.Read(text);

    /// <summary>"15:00" for what the box says; words that are no time stay as typed, and the check of the draft says so.</summary>
    private static string Written(string text) => Clock(text) is { } time ? $"{time.Hours:00}:{time.Minutes:00}" : text.Trim();

    /// <summary>The corrected values; fields the form does not show stay as they were.</summary>
    /// <summary>Nothing was changed: a press on Save has nothing to write.</summary>
    public bool IsUnchanged => ToDraft() == _original;

    /// <summary>The hour of a deadline ("23:59"), beside its date: it is shown, and stays as it is; empty when there is none.</summary>
    public string DueClock { get; init; } = string.Empty;

    public PendingDraft ToDraft() => _original with
    {
        Title = Title.Trim(),
        Date = ShowEvent ? Date : _original.Date,
        Start = ShowEvent ? Written(Start) : _original.Start,
        End = ShowEvent ? Written(End) : _original.End,
        Place = ShowEvent ? Place.Trim() : _original.Place,
        Due = SharesDate ? Date : ShowDue ? Due : _original.Due,
        Link = ShowEvent ? Link.Trim() : _original.Link,
        Category = ShowCategory ? CalendarViewModel.Categories[_category] : _original.Category,
    };

    public void RefreshText()
    {
        OnPropertyChanged(nameof(DateLabel));
        OnPropertyChanged(nameof(LinkLabel));
        OnPropertyChanged(nameof(LinkHint));
        OnPropertyChanged(nameof(ChoicesLabel));
        var category = _category;
        _category = -1;   // as in the calendar's form: a new list empties the box, and a number that did not change is not read again
        OnPropertyChanged(nameof(CategoryIndex));
        _categoryOptions = null;
        OnPropertyChanged(nameof(CategoryLabel));
        OnPropertyChanged(nameof(CategoryOptions));
        _category = category;
        OnPropertyChanged(nameof(CategoryIndex));
        SayClashes(); // R11: the same overlaps in the new language; nothing is asked again (the shell reads the calendar after this)
    }

    private void Change(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (Set(ref field, value, name)) Error = string.Empty;
    }
}
