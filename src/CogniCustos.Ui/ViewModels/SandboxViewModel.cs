using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One section of the AI's sandbox document, as it stands now.</summary>
/// <param name="Key">brief | notes | proposals | output.</param>
/// <param name="UpdatedAt">When it was last written; null when it never was.</param>
/// <param name="EditedByUser">The latest text is the user's edit, not the AI's.</param>
/// <param name="Unchecked">The AI wrote it and the user has not marked it checked.</param>
public sealed record SandboxSection(string Key, string Text, DateTime? UpdatedAt, bool EditedByUser,
    bool Unchecked = false, int EntryId = 0);

/// <summary>What one request did: asked, looked up, proposed, answered.</summary>
public sealed record SandboxRequest(DateTime At, string Question, string Model, IReadOnlyList<string> Retrieved,
    IReadOnlyList<string> Proposals, string Answer, int AnswerId, bool Checked)
{
    /// <summary>Who answered and how the request was sorted (design 05, L9); null on older records.</summary>
    public AnswerStamp? Stamp { get; init; }
    public AnswerRoute? Route { get; init; }

    /// <summary>Design 21, X12: marked "not right" by the student.</summary>
    public bool Wrong { get; init; }

    /// <summary>Design 46, 2-2: the record's group, which a search result names ("requests:" + group).</summary>
    public string Group { get; init; } = string.Empty;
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
            OpenedFrom = (Section.EntryId, Section.Text);
            EditText = Section.Text;
            IsEditing = true;
        });
        SaveCommand = new RelayCommand(() => _owner.Save(this, EditText));
        CancelCommand = new RelayCommand(() => IsEditing = false);
        CheckCommand = new RelayCommand(() => _owner.MarkChecked(Section.EntryId));
        HistoryCommand = new RelayCommand(() => _owner.History.Open(Key));
    }

    /// <summary>Design 47, 3-5 R1: the section has saved versions to look back at (the proposals never: a running list).</summary>
    public bool HasHistory { get; init; }

    public RelayCommand HistoryCommand { get; }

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

    /// <summary>The AI's words, not yet checked by the user: shown with a mark and a button.</summary>
    public bool Unchecked => Section.Unchecked && HasText;

    public RelayCommand CheckCommand { get; }

    /// <summary>The entry and text the open editor started from.</summary>
    internal (int EntryId, string Text) OpenedFrom { get; set; }

    /// <summary>The section got new text while it was being edited: it is shown above the editor.</summary>
    public bool ChangedMeanwhile { get; internal set; }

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

    public bool ShowText => (!_isEditing || ChangedMeanwhile) && HasText;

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

/// <summary>One request on the page: what was asked, looked up, proposed and answered.</summary>
public sealed class SandboxRequestRow
{
    /// <summary>How many looked-up lines a card shows before saying how many more there are.</summary>
    private const int LinesShown = 3;

    public SandboxRequestRow(SandboxRequest request, SandboxViewModel owner)
    {
        Request = request;
        CheckCommand = new RelayCommand(() => owner.MarkChecked(request.AnswerId));
        WrongCommand = new RelayCommand(() => owner.MarkWrong(request.AnswerId, true));
        UndoWrongCommand = new RelayCommand(() => owner.MarkWrong(request.AnswerId, false));
    }

    public SandboxRequest Request { get; }

    public string Time => SandboxViewModel.When(Request.At);

    public string Question => Request.Question;

    // a request the program answered itself (a study plan) names no model
    public string ModelLine => Request.Model.StartsWith("program", StringComparison.Ordinal)
        ? Localizer.Get("Sandbox.Program")
        : string.Format(Localizer.Get("Sandbox.Model"), Request.Model);

    /// <summary>The same line as under the answer; older records without a route keep <see cref="ModelLine"/>.</summary>
    public bool HasRoute => Request.Route is not null && RouteLine.Length > 0;

    public bool NoRoute => !HasRoute;

    public string RouteLine => Request.Route is null ? string.Empty : RouteText.Line(Request.Route, Request.Stamp);

    public string BasisLine => Request.Route is null ? string.Empty : RouteText.Basis(Request.Route);

    public bool HasRetrieved => Request.Retrieved.Count > 0;

    public string RetrievedText => Lines("Sandbox.Retrieved", Request.Retrieved);

    public bool HasProposals => Request.Proposals.Count > 0;

    public string ProposalText => Lines("Sandbox.Proposed", Request.Proposals);

    public string Answer => MarkdownText.Plain(Request.Answer);

    public bool Checked => Request.Checked;

    public bool Unchecked => !Request.Checked && !Request.Wrong;

    public bool Wrong => Request.Wrong;

    public RelayCommand CheckCommand { get; }

    public RelayCommand WrongCommand { get; }

    public RelayCommand UndoWrongCommand { get; }

    private static string Lines(string headingKey, IReadOnlyList<string> lines)
    {
        var shown = lines.Take(LinesShown).Select(line => "• " + line).ToList();
        if (lines.Count > LinesShown) shown.Add(string.Format(Localizer.Get("Sandbox.More"), lines.Count - LinesShown));
        return Localizer.Get(headingKey) + "\n" + string.Join("\n", shown);
    }
}

/// <summary>
/// The "AI notes" page: the sandbox made visible (proposal UC11; positioning "看得见的 AI"). On the
/// left, the user's guidance to the assistant and what the AI wrote in its own sandbox document,
/// section by section — any of it can be rewritten. On the right, a record of each request: what
/// was looked up, proposed and answered. The AI's words stay marked as unchecked until the user
/// says otherwise. Nothing here is written to the calendar or the tasks: the sandbox is drafts only.
/// </summary>
public sealed class SandboxViewModel : ObservableObject
{
    /// <summary>The sections, in the order they are shown.</summary>
    public static readonly string[] SectionKeys = ["brief", "notes", "output", "proposals"];

    /// <summary>How many request records are read.</summary>
    public const int RequestLimit = 30;

    /// <summary>
    /// How many are read now: <see cref="RequestLimit"/>, or more while a search result older than those is shown
    /// (design 46, 2-2 R1, R5: the count line then says how many are shown); back to the limit when the page is left.
    /// </summary>
    private int _shown = RequestLimit;

    private readonly IShellDataSource _source;
    private readonly Action<string> _changed;
    private string _message = string.Empty;
    private string _guidance = string.Empty;
    private string _guidanceDraft = string.Empty;
    private bool _isEditingGuidance;

    /// <param name="changed">Called with the section key after an edit was saved (notes also show on the today page).</param>
    public SandboxViewModel(IShellDataSource source, Action<string> changed)
    {
        _source = source;
        _changed = changed;
        EditGuidanceCommand = new RelayCommand(() =>
        {
            GuidanceDraft = Guidance;
            IsEditingGuidance = true;
        });
        SaveGuidanceCommand = new RelayCommand(SaveGuidance);
        CancelGuidanceCommand = new RelayCommand(() => IsEditingGuidance = false);
        ClearCommand = new RelayCommand(Clear);
        CancelClearCommand = new RelayCommand(DisarmClear);
        History = new SandboxHistoryViewModel(source, key =>
        {
            Refresh();
            _changed(key);
        });
        GuidanceHistoryCommand = new RelayCommand(() => History.Open("guidance"));
    }

    /// <summary>Design 47, 3-5: the history of one section or of the guidance, shown over this page.</summary>
    public SandboxHistoryViewModel History { get; }

    private bool _hasGuidanceHistory;

    /// <summary>Design 47, 3-5 R1: the guidance was saved at least once (also when it is empty now).</summary>
    public bool HasGuidanceHistory
    {
        get => _hasGuidanceHistory;
        private set => Set(ref _hasGuidanceHistory, value);
    }

    public RelayCommand GuidanceHistoryCommand { get; }

    private int _count;
    private bool _clearArmed;
    private string? _cleared;
    private Avalonia.Threading.DispatcherTimer? _disarm;

    /// <summary>"显示最近 30 条，共 N 条。只保留 90 天内的最近 500 条。", or what the last clearing removed.</summary>
    public string CountText => _cleared ?? string.Format(Localizer.Get("Sandbox.Requests.Count"), Requests.Count, _count);

    public bool CanClear => _count > 0 || Requests.Count > 0;

    public bool ClearArmed
    {
        get => _clearArmed;
        private set
        {
            if (!Set(ref _clearArmed, value)) return;
            OnPropertyChanged(nameof(ClearLabel));
            OnPropertyChanged(nameof(ClearWarn));
        }
    }

    public string ClearLabel => Localizer.Get(_clearArmed ? "Sandbox.Clear.Armed" : "Sandbox.Clear");

    public string ClearWarn => _clearArmed ? string.Format(Localizer.Get("Sandbox.Clear.Warn"), Math.Max(_count, Requests.Count)) : string.Empty;

    public RelayCommand ClearCommand { get; }
    public RelayCommand CancelClearCommand { get; }

    /// <summary>Two presses (L8): the first arms the button for 8 seconds, the second deletes.</summary>
    private void Clear()
    {
        if (!CanClear) return;
        if (!ClearArmed)
        {
            ClearArmed = true;
            try
            {
                _disarm?.Stop();
                _disarm = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                _disarm.Tick += (_, _) => DisarmClear();
                _disarm.Start();
            }
            catch (InvalidOperationException) { /* no dispatcher (tests): the arming simply stays */ }
            return;
        }

        DisarmClear();
        var (removed, failure) = _source.SandboxClearRequests();
        if (failure is not null)
        {
            Message = failure;
            return;
        }

        Refresh();
        _cleared = string.Format(Localizer.Get("Sandbox.Cleared"), removed);
        OnPropertyChanged(nameof(CountText));
        Copy?.Look();
    }

    /// <summary>After 清空记录: what the copy from before an upgrade still has (pending line 2640).</summary>
    public UpgradeCopyNotice? Copy { get; init; }

    public void DisarmClear()
    {
        _disarm?.Stop();
        ClearArmed = false;
    }

    /// <summary>Leaving the page puts the count back in place of "cleared" and disarms the button.</summary>
    public void Left()
    {
        History.Close(); // design 47, 3-5: the page opens on its sections again
        _shown = RequestLimit;
        ForgetCleared();
    }

    private void ForgetCleared()
    {
        DisarmClear();
        Copy?.Hide();
        if (_cleared is null) return;
        _cleared = null;
        OnPropertyChanged(nameof(CountText));
    }

    public ObservableCollection<SandboxSectionRow> Sections { get; } = [];

    /// <summary>
    /// Design 46, 2-2 (R1): the page asks its view to scroll to a row and outline it: a <see cref="SandboxSectionRow"/>,
    /// a <see cref="SandboxRequestRow"/>, or null for the guidance.
    /// </summary>
    public event Action<object?>? RevealRequested;

    /// <summary>
    /// Design 46, 2-2 (R1, R4): the row a search result names, scrolled to and outlined. <paramref name="reference"/>
    /// is a section's key ("guidance" for the guidance) or "requests:" + a record's group. A record older than the
    /// newest <see cref="RequestLimit"/> is brought in by reading more of them. False when it is gone or empty.
    /// </summary>
    public bool Reveal(string reference)
    {
        const string request = "requests:";
        if (reference.StartsWith(request, StringComparison.Ordinal))
        {
            var group = reference[request.Length..];
            if (group.Length == 0) return false;
            var row = Requests.FirstOrDefault(r => r.Request.Group == group);
            if (row is null)
            {
                IReadOnlyList<SandboxRequest> all;
                try { all = _source.SandboxRequests(int.MaxValue); }
                catch (Exception) { return false; }
                var at = all.OrderByDescending(r => r.At).ToList().FindIndex(r => r.Group == group);
                if (at < 0) return false;
                _shown = Math.Max(_shown, at + 1);
                Refresh();
                row = Requests.FirstOrDefault(r => r.Request.Group == group);
            }

            if (row is null) return false;
            RevealRequested?.Invoke(row);
            return true;
        }

        if (reference == "guidance")
        {
            if (string.IsNullOrWhiteSpace(Guidance)) return false;
            RevealRequested?.Invoke(null);
            return true;
        }

        var section = Sections.FirstOrDefault(s => s.Key == reference);
        if (section is not { HasText: true }) return false;
        RevealRequested?.Invoke(section);
        return true;
    }

    public ObservableCollection<SandboxRequestRow> Requests { get; } = [];

    public bool HasRequests => Requests.Count > 0;

    public bool NoRequests => Requests.Count == 0;

    /// <summary>The user's standing guidance; the AI cannot write it.</summary>
    public string Guidance
    {
        get => _guidance;
        private set
        {
            if (!Set(ref _guidance, value)) return;
            OnPropertyChanged(nameof(ShowGuidance));
            OnPropertyChanged(nameof(ShowNoGuidance));
        }
    }

    public string GuidanceDraft
    {
        get => _guidanceDraft;
        set => Set(ref _guidanceDraft, value);
    }

    public bool IsEditingGuidance
    {
        get => _isEditingGuidance;
        private set
        {
            if (!Set(ref _isEditingGuidance, value)) return;
            OnPropertyChanged(nameof(IsGuidanceIdle));
            OnPropertyChanged(nameof(ShowGuidance));
            OnPropertyChanged(nameof(ShowNoGuidance));
        }
    }

    public bool IsGuidanceIdle => !_isEditingGuidance;

    public bool ShowGuidance => !_isEditingGuidance && !string.IsNullOrWhiteSpace(_guidance);

    public bool ShowNoGuidance => !_isEditingGuidance && string.IsNullOrWhiteSpace(_guidance);

    public RelayCommand EditGuidanceCommand { get; }
    public RelayCommand SaveGuidanceCommand { get; }
    public RelayCommand CancelGuidanceCommand { get; }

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
        IReadOnlyList<SandboxRequest> requests;
        try
        {
            sections = _source.SandboxSections();
            requests = _source.SandboxRequests(_shown);
            Guidance = _source.SandboxGuidance();
        }
        catch (Exception ex)
        {
            sections = [];
            requests = [];
            Message = Localizer.Get("Sandbox.LoadFailed") + " " + Localizer.Reason(ex);
        }

        // design 47, 3-5 R1: a 「历史版本」 button where there are versions to look back at
        IReadOnlyDictionary<string, int> versions;
        try { versions = _source.SandboxVersionCounts(); }
        catch (Exception) { versions = new Dictionary<string, int>(); }
        bool Kept(string key) => key != "proposals" && versions.TryGetValue(key, out var n) && n > 0;
        HasGuidanceHistory = Kept("guidance");

        // marking or saving something else must not throw away an edit in progress; an editor nobody
        // typed in just closes, so the newer text shows
        var drafts = Sections.Where(r => r.IsEditing && r.EditText != r.OpenedFrom.Text)
            .ToDictionary(r => r.Key, r => (Draft: r.EditText, r.OpenedFrom, Changed: r.ChangedMeanwhile));
        Sections.Clear();
        foreach (var key in SectionKeys)
        {
            var section = sections.FirstOrDefault(s => s.Key == key) ?? new SandboxSection(key, string.Empty, null, false);
            var row = new SandboxSectionRow(section, this) { HasHistory = Kept(key) };
            if (drafts.TryGetValue(key, out var open))
            {
                row.OpenedFrom = open.OpenedFrom;
                row.ChangedMeanwhile = open.Changed || section.EntryId != open.OpenedFrom.EntryId || section.Text != open.OpenedFrom.Text;
                row.EditText = open.Draft;
                row.IsEditing = true;
            }

            Sections.Add(row);
        }

        Requests.Clear();
        foreach (var request in requests.OrderByDescending(r => r.At))
            Requests.Add(new SandboxRequestRow(request, this));
        try { _count = _source.SandboxRequestCount(); }
        catch (Exception) { _count = Requests.Count; }
        OnPropertyChanged(nameof(HasRequests));
        OnPropertyChanged(nameof(NoRequests));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(CanClear));
        OnPropertyChanged(nameof(ClearLabel));
        OnPropertyChanged(nameof(ClearWarn));
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Message = string.Empty;
        ForgetCleared();
        History.ForgetSaid(); // the student is still on the page: the versions stay open
    }

    public void RefreshText()
    {
        Copy?.Reword();
        Refresh();
        History.RefreshText();
    }

    internal void Save(SandboxSectionRow row, string text)
    {
        if (!Run(() => _source.SandboxEdit(row.Key, (text ?? string.Empty).Trim()))) return;
        row.IsEditing = false;
        Refresh();
        _changed(row.Key);
    }

    internal void MarkChecked(int entryId)
    {
        if (Run(() => _source.SandboxMarkChecked(entryId))) Refresh();
    }

    internal void MarkWrong(int entryId, bool wrong)
    {
        if (Run(() => _source.SandboxMarkWrong(entryId, wrong))) Refresh();
    }

    private void SaveGuidance()
    {
        if (!Run(() => _source.SandboxSetGuidance(GuidanceDraft.Trim()))) return;
        IsEditingGuidance = false;
        Refresh();
    }

    /// <summary>Do one write; show why it failed. True when it worked.</summary>
    private bool Run(Func<string?> write)
    {
        string? failure;
        try
        {
            failure = write();
        }
        catch (Exception ex)
        {
            failure = Localizer.Reason(ex);
        }

        Message = failure is null ? string.Empty : Localizer.Get("Sandbox.SaveFailed") + " " + failure;
        return failure is null;
    }

    /// <summary>"today 15:20", "yesterday 09:05", or the date.</summary>
    internal static string When(DateTime at)
    {
        var time = at.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (at.Date == DateTime.Today) return Localizer.Get("Sandbox.Today") + " " + time;
        if (at.Date == DateTime.Today.AddDays(-1)) return Localizer.Get("Sandbox.Yesterday") + " " + time;
        return WhenText.Stamp(at, DateTime.Today);   // design 25, R11 (C11)
    }
}
