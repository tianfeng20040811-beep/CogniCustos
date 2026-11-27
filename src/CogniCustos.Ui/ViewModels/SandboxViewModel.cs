using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One section of the AI's sandbox document, as it stands now.</summary>
/// <param name="Key">brief | notes | proposals | output.</param>
/// <param name="UpdatedAt">When it was last written; null when it never was.</param>
/// <param name="EditedByUser">The latest text is the user's edit, not the AI's.</param>
public sealed record SandboxSection(string Key, string Text, DateTime? UpdatedAt, bool EditedByUser);

/// <summary>One line of the AI's activity record ("user: …", "proposed block …").</summary>
public sealed record SandboxEvent(DateTime At, string Text);

/// <summary>
/// The activity record is written by the core in a fixed, mostly English form. This turns the
/// known forms into a sentence in the user's language; anything else is shown as it is.
/// </summary>
public static class SandboxText
{
    private static readonly (Regex Pattern, Func<Match, string> Say)[] Forms =
    [
        (new Regex(@"^user:\s*(?<q>.*)$", RegexOptions.Singleline),
            m => string.Format(Localizer.Get("Sandbox.Did.Asked"), m.Groups["q"].Value.Trim())),
        (new Regex(@"^proposed task '(?<t>.*)' -> \S+$"),
            m => string.Format(Localizer.Get("Sandbox.Did.ProposedTask"), m.Groups["t"].Value)),
        (new Regex(@"^proposed completing #(?<n>\d+) -> \S+$"),
            m => string.Format(Localizer.Get("Sandbox.Did.ProposedComplete"), m.Groups["n"].Value)),
        (new Regex(@"^proposed indexing '(?<t>.*)' -> \S+$"),
            m => string.Format(Localizer.Get("Sandbox.Did.ProposedIndex"), m.Groups["t"].Value)),
        (new Regex(@"^proposed plan item '(?<t>.*)' \((?<l>\w+)\) -> \S+$"),
            m => string.Format(Localizer.Get("Sandbox.Did.ProposedPlan"), m.Groups["t"].Value)),
        (new Regex(@"^proposed block (?<d>\S+) (?<s>\d{1,2}:\d{2})-(?<e>\d{1,2}:\d{2}) '(?<t>.*)' -> \S+$"),
            m => string.Format(Localizer.Get("Sandbox.Did.ProposedBlock"),
                $"{m.Groups["d"].Value} {m.Groups["s"].Value}–{m.Groups["e"].Value}", m.Groups["t"].Value)),
        (new Regex(@"^accepted raw #(?<n>\w+) into the knowledge base$"),
            m => string.Format(Localizer.Get("Sandbox.Did.Accepted"), m.Groups["n"].Value)),
    ];

    public static string Describe(string raw)
    {
        var text = (raw ?? string.Empty).Trim();
        foreach (var (pattern, say) in Forms)
        {
            var match = pattern.Match(text);
            if (match.Success) return say(match);
        }

        return text;
    }
}

/// <summary>One section on the page: what the AI (or the user) wrote there, editable in place.</summary>
public sealed class SandboxSectionRow : ObservableObject
{
    private readonly SandboxViewModel _owner;
    private bool _isEditing;
    private string _editText = string.Empty;

    public SandboxSectionRow(SandboxSection section, SandboxViewModel owner)
    {
        Section = section;
        _owner = owner;
        EditCommand = new RelayCommand(() =>
        {
            EditText = Section.Text;
            IsEditing = true;
        });
        SaveCommand = new RelayCommand(() => _owner.Save(this, EditText));
        CancelCommand = new RelayCommand(() => IsEditing = false);
    }

    public SandboxSection Section { get; }

    public string Key => Section.Key;

    public string Title => Localizer.Get("Sandbox.Section." + Section.Key);

    /// <summary>What the section is for, in one line.</summary>
    public string Hint => Localizer.Get("Sandbox.Hint." + Section.Key);

    public string Text => Section.Text;

    public bool HasText => !string.IsNullOrWhiteSpace(Section.Text);

    public bool IsEmpty => !HasText;

    /// <summary>"today 15:20 · written by the AI" / "edited by you".</summary>
    public string Stamp => Section.UpdatedAt is { } at
        ? string.Format(Localizer.Get("Sandbox.Updated"), SandboxViewModel.When(at),
            Localizer.Get(Section.EditedByUser ? "Sandbox.ByUser" : "Sandbox.ByAi"))
        : string.Empty;

    public bool HasStamp => Section.UpdatedAt is not null;

    public bool EditedByUser => Section.EditedByUser;

    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (!Set(ref _isEditing, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(ShowText));
            OnPropertyChanged(nameof(ShowEmpty));
        }
    }

    public bool IsIdle => !_isEditing;

    public bool ShowText => !_isEditing && HasText;

    public bool ShowEmpty => !_isEditing && IsEmpty;

    public string EditText
    {
        get => _editText;
        set => Set(ref _editText, value);
    }

    public RelayCommand EditCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
}

/// <summary>One line of the activity record: the time and what happened, in words.</summary>
public sealed class SandboxEventRow
{
    public SandboxEventRow(SandboxEvent e)
    {
        Event = e;
        Time = e.At.ToString("HH:mm", CultureInfo.InvariantCulture);
        Text = SandboxText.Describe(e.Text);
    }

    public SandboxEvent Event { get; }

    public string Time { get; }

    public string Text { get; }

    /// <summary>The line as the core recorded it (tooltip), so nothing is hidden by the wording.</summary>
    public string Raw => Event.Text;
}

/// <summary>The activity of one day.</summary>
public sealed class SandboxDay
{
    public SandboxDay(string header, IReadOnlyList<SandboxEventRow> events)
    {
        Header = header;
        Events = events;
    }

    public string Header { get; }

    public IReadOnlyList<SandboxEventRow> Events { get; }
}

/// <summary>
/// The "AI notes" page: the sandbox made visible (plan C1; positioning "看得见的 AI"). On the
/// left, what the AI wrote in its own sandbox document, section by section — the user can edit
/// any of it, and an edit is marked as theirs. On the right, what the AI did, newest first.
/// Nothing here is written to the calendar or the tasks: the sandbox is drafts only.
/// It replaces the reasoning panels, which only ever showed fixed demo text.
/// </summary>
public sealed class SandboxViewModel : ObservableObject
{
    /// <summary>The sections, in the order they are shown.</summary>
    public static readonly string[] SectionKeys = ["brief", "notes", "output", "proposals"];

    /// <summary>How much of the activity record is read.</summary>
    public const int ActivityLimit = 100;

    private readonly IShellDataSource _source;
    private readonly Action<string> _changed;
    private string _message = string.Empty;
    private int _eventCount;

    /// <param name="changed">Called with the section key after an edit was saved (notes also show on the today page).</param>
    public SandboxViewModel(IShellDataSource source, Action<string> changed)
    {
        _source = source;
        _changed = changed;
    }

    public ObservableCollection<SandboxSectionRow> Sections { get; } = [];

    public ObservableCollection<SandboxDay> Days { get; } = [];

    public bool HasActivity => _eventCount > 0;

    public bool NoActivity => _eventCount == 0;

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrWhiteSpace(_message);

    public void Refresh()
    {
        IReadOnlyList<SandboxSection> sections;
        IReadOnlyList<SandboxEvent> events;
        try
        {
            sections = _source.SandboxSections();
            events = _source.SandboxActivity(ActivityLimit);
        }
        catch (Exception ex)
        {
            sections = [];
            events = [];
            Message = Localizer.Get("Sandbox.LoadFailed") + " " + ex.Message;
        }

        Sections.Clear();
        foreach (var key in SectionKeys)
        {
            var section = sections.FirstOrDefault(s => s.Key == key) ?? new SandboxSection(key, string.Empty, null, false);
            Sections.Add(new SandboxSectionRow(section, this));
        }

        Days.Clear();
        foreach (var day in events.OrderByDescending(e => e.At).GroupBy(e => e.At.Date))
            Days.Add(new SandboxDay(DayHeader(day.Key), day.Select(e => new SandboxEventRow(e)).ToList()));

        _eventCount = events.Count;
        OnPropertyChanged(nameof(HasActivity));
        OnPropertyChanged(nameof(NoActivity));
    }

    public void RefreshText() => Refresh();

    internal void Save(SandboxSectionRow row, string text)
    {
        string? failure;
        try
        {
            failure = _source.SandboxEdit(row.Key, (text ?? string.Empty).Trim());
        }
        catch (Exception ex)
        {
            failure = ex.Message;
        }

        if (failure is not null)
        {
            Message = Localizer.Get("Sandbox.SaveFailed") + " " + failure;
            return;
        }

        Message = string.Empty;
        Refresh();
        _changed(row.Key);
    }

    /// <summary>"today 15:20", "yesterday 09:05", or the date.</summary>
    internal static string When(DateTime at)
    {
        var time = at.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (at.Date == DateTime.Today) return Localizer.Get("Sandbox.Today") + " " + time;
        if (at.Date == DateTime.Today.AddDays(-1)) return Localizer.Get("Sandbox.Yesterday") + " " + time;
        return at.ToString("MM/dd", CultureInfo.InvariantCulture) + " " + time;
    }

    private static string DayHeader(DateTime day)
    {
        if (day == DateTime.Today) return Localizer.Get("Sandbox.Today");
        if (day == DateTime.Today.AddDays(-1)) return Localizer.Get("Sandbox.Yesterday");
        return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
