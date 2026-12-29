using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-5 R2: one line of a version, marked when the version in use does not have it.</summary>
public sealed record SandboxVersionLine(string Text, bool Differs)
{
    /// <summary>What a screen reader says: the mark is not only a colour (53 #26).</summary>
    public string SpokenText => Differs ? Localizer.Get("Sandbox.History.Marked") + Text : Text;
}

/// <summary>Design 47, 3-5: one version in the history list (R2), and what can be done with it (R3, R4).</summary>
public sealed class SandboxVersionRow
{
    /// <summary>How much of a version the list shows (R2).</summary>
    public const int PreviewLength = 40;

    private readonly string _inUse;

    public SandboxVersionRow(SandboxVersionInfo version, string inUse)
    {
        Version = version;
        _inUse = inUse;
        var kept = Split(inUse).Select(l => l.Trim()).ToHashSet(StringComparer.Ordinal);
        Lines = Split(version.Text)
            .Select(l => new SandboxVersionLine(l, !version.Current && l.Trim().Length > 0 && !kept.Contains(l.Trim())))
            .ToList();
    }

    public SandboxVersionInfo Version { get; }

    public int Id => Version.Id;

    public bool Current => Version.Current;

    /// <summary>"today 15:20 · written by the AI" / "saved by you".</summary>
    public string Stamp => SandboxViewModel.When(Version.At) + " · "
                           + Localizer.Get(Version.ByStudent ? "Sandbox.History.ByYou" : "Sandbox.ByAi");

    /// <summary>The first 40 characters, on one line.</summary>
    public string Preview
    {
        get
        {
            var flat = string.Join(" ", Split(Version.Text).Select(l => l.Trim()).Where(l => l.Length > 0));
            if (flat.Length == 0) return Localizer.Get("Sandbox.History.Blank");
            return flat.Length <= PreviewLength ? flat : flat[..PreviewLength] + "…";
        }
    }

    public IReadOnlyList<SandboxVersionLine> Lines { get; }

    public bool IsBlank => Version.Text.Trim().Length == 0;

    public bool HasText => !IsBlank;

    /// <summary>R2: how many lines the version in use does not have; nothing for the version in use itself.</summary>
    public string DiffText
    {
        get
        {
            if (Current) return string.Empty;
            var count = Lines.Count(l => l.Differs);
            return count switch
            {
                0 => Localizer.Get("Sandbox.History.NoDiffer"),
                1 => Localizer.Get("Sandbox.History.Differs.One"),
                _ => string.Format(Localizer.Get("Sandbox.History.Differs"), count),
            };
        }
    }

    public bool HasDiffText => !Current;

    /// <summary>R3: not the version in use, and not word for word the same as it.</summary>
    public bool CanRestore => !Current && Version.Text != _inUse;

    /// <summary>R4: never the version in use, never the student's last own save.</summary>
    public bool CanDelete => !Current && !Version.LastOwn;

    /// <summary>R4: why a button is grey, written out.</summary>
    public string Reason => Current ? Localizer.Get("Sandbox.History.Reason.Current")
        : Version.LastOwn ? Localizer.Get("Sandbox.History.Reason.LastOwn")
        : !CanRestore ? Localizer.Get("Sandbox.History.Reason.Same")
        : string.Empty;

    public bool HasReason => Reason.Length > 0;

    private static string[] Split(string text) => (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
}

/// <summary>
/// Design 47, 3-5: the history of one section of the AI notes (brief, notes, output) or of the guidance, opened from the
/// section's 「历史版本」 over the AI notes page, with a way back. Every save left a version behind; here the student reads
/// them, uses one again (saved once more as their own change, R3) or deletes one in two presses (R4). Each section keeps
/// its last 20 (R5).
/// </summary>
public sealed class SandboxHistoryViewModel : ObservableObject
{
    /// <summary>R5, as the page says it (the store keeps the same number).</summary>
    public const int VersionsKept = 20;

    private readonly IShellDataSource _source;
    private readonly Action<string> _used;
    private string _key = string.Empty;
    private bool _isOpen;
    private SandboxVersionRow? _selected;
    private string _message = string.Empty;
    private bool _deleteArmed;
    private Avalonia.Threading.DispatcherTimer? _disarm;

    /// <param name="used">Called with the section key after a version was used again, so the page and the today card show it.</param>
    public SandboxHistoryViewModel(IShellDataSource source, Action<string> used)
    {
        _source = source;
        _used = used;
        CloseCommand = new RelayCommand(Close);
        UseCommand = new RelayCommand(Use, () => _selected?.CanRestore == true);
        DeleteCommand = new RelayCommand(Delete, () => _selected?.CanDelete == true);
        CancelDeleteCommand = new RelayCommand(DisarmDelete);
    }

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>brief, notes, output or guidance.</summary>
    public string Key => _key;

    public string Title => string.Format(Localizer.Get("Sandbox.History.Title"),
        Localizer.Get(_key == "guidance" ? "Sandbox.Guidance" : "Sandbox.Section." + _key));

    public string KeptText => string.Format(Localizer.Get("Sandbox.History.Kept"), VersionsKept);

    public ObservableCollection<SandboxVersionRow> Versions { get; } = [];

    /// <summary>Only the version in use: the page says what will come here.</summary>
    public bool OnlyOne => Versions.Count == 1;

    public SandboxVersionRow? Selected
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value)) return;
            DisarmDelete();
            OnPropertyChanged(nameof(HasSelected));
            UseCommand.RaiseCanExecuteChanged();
            DeleteCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasSelected => _selected is not null;

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    public bool DeleteArmed
    {
        get => _deleteArmed;
        private set
        {
            if (!Set(ref _deleteArmed, value)) return;
            OnPropertyChanged(nameof(DeleteLabel));
            OnPropertyChanged(nameof(DeleteWarn));
        }
    }

    public string DeleteLabel => Localizer.Get(_deleteArmed ? "Sandbox.History.Delete.Armed" : "Sandbox.History.Delete");

    public string DeleteWarn => _deleteArmed ? Localizer.Get("Sandbox.History.Delete.Warn") : string.Empty;

    public RelayCommand CloseCommand { get; }
    public RelayCommand UseCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand CancelDeleteCommand { get; }

    /// <summary>Opens one section's history on its newest version.</summary>
    public void Open(string key)
    {
        _key = key;
        Message = string.Empty;
        Load(null, 0);
        OnPropertyChanged(nameof(Key));
        OnPropertyChanged(nameof(Title));
        IsOpen = true;
    }

    public void Close()
    {
        DisarmDelete();
        Message = string.Empty;
        IsOpen = false;
    }

    /// <summary>What the last press said is in the language before.</summary>
    internal void ForgetSaid()
    {
        DisarmDelete();
        Message = string.Empty;
    }

    /// <summary>The language changed: the same version stays selected, its words are read again.</summary>
    public void RefreshText()
    {
        if (!IsOpen) return;
        Load(_selected?.Id, 0);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(KeptText));
        OnPropertyChanged(nameof(DeleteLabel));
        OnPropertyChanged(nameof(DeleteWarn));
    }

    /// <summary>Reads the versions again; selects <paramref name="keep"/>, or the row now at <paramref name="index"/>.</summary>
    private void Load(int? keep, int index)
    {
        IReadOnlyList<SandboxVersionInfo> versions;
        try { versions = _source.SandboxVersions(_key); }
        catch (Exception)
        {
            versions = [];
            Message = Localizer.Get("Sandbox.History.Failed");
        }

        var inUse = versions.FirstOrDefault(v => v.Current)?.Text ?? string.Empty;
        _selected = null;
        Versions.Clear();
        foreach (var version in versions) Versions.Add(new SandboxVersionRow(version, inUse));
        Selected = Versions.FirstOrDefault(r => r.Id == keep)
                   ?? (Versions.Count == 0 ? null : Versions[Math.Clamp(index, 0, Versions.Count - 1)]);
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(OnlyOne));
        UseCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
    }

    /// <summary>R3: the selected version saved again as the newest; the page and the today card show it.</summary>
    private void Use()
    {
        if (_selected is not { CanRestore: true } row) return;
        var failure = Try(() => _source.SandboxRestoreVersion(_key, row.Id));
        if (failure is not null)
        {
            Load(row.Id, 0);
            Message = failure;
            return;
        }

        _used(_key);
        Load(null, 0);
        Message = Localizer.Get("Sandbox.History.Used");
    }

    /// <summary>R4: two presses; the first arms the button for 8 seconds and says what goes.</summary>
    private void Delete()
    {
        if (_selected is not { CanDelete: true } row) return;
        if (!DeleteArmed)
        {
            DeleteArmed = true;
            try
            {
                _disarm?.Stop();
                _disarm = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                _disarm.Tick += (_, _) => DisarmDelete();
                _disarm.Start();
            }
            catch (InvalidOperationException) { /* no dispatcher (tests): the arming simply stays */ }
            return;
        }

        DisarmDelete();
        var index = Versions.IndexOf(row);
        var failure = Try(() => _source.SandboxDeleteVersion(_key, row.Id));
        Load(failure is null ? null : row.Id, index);
        Message = failure ?? Localizer.Get("Sandbox.History.Deleted");
    }

    public void DisarmDelete()
    {
        _disarm?.Stop();
        DeleteArmed = false;
    }

    private static string? Try(Func<string?> action)
    {
        try { return action(); }
        catch (Exception) { return Localizer.Get("Sandbox.History.Failed"); }
    }
}
