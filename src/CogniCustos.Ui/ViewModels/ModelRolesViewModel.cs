using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One choice in a row's drop-down; a grey one says why.</summary>
public sealed class ModelChoiceItem
{
    public ModelChoiceItem(ModelChoice choice, string text)
    {
        Choice = choice;
        Text = text;
    }

    public ModelChoice Choice { get; }

    public string Key => Choice.Key;

    public string Text { get; }

    public bool IsEnabled => Choice.Enabled;

    public override string ToString() => Text;
}

/// <summary>
/// "Which model each role uses" (design 04, 5.1-5.5): four rows that stay the same objects (a language switch or a re-check
/// only rewords them); states come from the data source, never from the settings file.
/// </summary>
public sealed class ModelRolesViewModel : ObservableObject
{
    private bool _checking;
    private bool _empty = true;

    public ModelRolesViewModel()
    {
        Rows = new ObservableCollection<ModelRoleRowViewModel>(
            new[] { "reasoning", "embedding", "speech", "vision" }.Select(role => new ModelRoleRowViewModel(role, this)));
        RecheckCommand = new RelayCommand(() => { if (!_checking) RefreshRequested?.Invoke(true); });
    }

    public ObservableCollection<ModelRoleRowViewModel> Rows { get; }

    public RelayCommand RecheckCommand { get; }

    public bool IsChecking
    {
        get => _checking;
        private set
        {
            if (!Set(ref _checking, value)) return;
            OnPropertyChanged(nameof(CanRecheck));
            foreach (var row in Rows) row.Notify();
        }
    }

    public bool CanRecheck => !_checking;

    public bool IsEmpty
    {
        get => _empty;
        private set
        {
            if (!Set(ref _empty, value)) return;
            OnPropertyChanged(nameof(HasRows));
        }
    }

    public bool HasRows => !_empty;

    /// <summary>One download at a time across the rows (I3).</summary>
    public bool Installing => Rows.Any(r => r.IsInstalling);

    public string Header => Localizer.Get("Settings.Roles.Header");

    public string Caption => Localizer.Get("Settings.Roles.Caption");

    public string RecheckText => Localizer.Get("Settings.Roles.Recheck");

    public string EmptyText => Localizer.Get("Settings.Roles.Empty");

    /// <summary>true: probe again on this computer; false: recompute from the last probe.</summary>
    public event Action<bool>? RefreshRequested;
    public event Action<string, string>? ChoiceRequested;

    /// <summary>Design 29, section 4: the speech language dropdown under the speech row ("auto", "zh", "en").</summary>
    public event Action<string>? SpeechLanguageRequested;

    private string _speechLanguage = "auto";

    /// <summary>The saved speech language, set from the data source (not a choice).</summary>
    public string SpeechLanguage
    {
        get => _speechLanguage;
        set
        {
            _speechLanguage = value is "zh" or "en" ? value : "auto";
            Row("speech")?.Notify();
        }
    }

    internal void ChooseSpeechLanguage(string key)
    {
        if (key == _speechLanguage) return;
        _speechLanguage = key;
        SpeechLanguageRequested?.Invoke(key);
    }
    public event Action<string, bool>? TestRequested;
    public event Action<string, string>? InstallRequested;
    public event Action? InstallCancelRequested;
    public event Action<bool>? CloudEnabledRequested;
    public event Action? CloudConfigureRequested;
    public event Action? OtherSizesRequested;

    private bool _noAccountChosen;

    /// <summary>Design 45, 1-4: cloud accounts are kept but none is in use; the cloud line then says to choose one.</summary>
    public bool NoAccountChosen
    {
        get => _noAccountChosen;
        set
        {
            if (Set(ref _noAccountChosen, value)) Row("reasoning")?.Notify();
        }
    }

    public void RequestRefresh(bool probe = true) => RefreshRequested?.Invoke(probe);

    public void BeginChecking() => IsChecking = true;

    public void Apply(IReadOnlyList<ModelRoleRow> rows)
    {
        IsChecking = false;
        IsEmpty = rows.Count == 0;
        foreach (var row in Rows) row.Apply(rows.FirstOrDefault(r => r.Role == row.Role));
    }

    /// <summary>The table could not be read: one sentence, no rows.</summary>
    public void ShowUnreadable()
    {
        IsChecking = false;
        IsEmpty = true;
    }

    public void ShowTest(string role, bool cloudLine, ModelTestResult? result) => Row(role)?.ShowTest(cloudLine, result);

    public void ShowInstall(string role, double? fraction, string? message, bool failed) => Row(role)?.ShowInstall(fraction, message, failed);

    public void ShowRefusal(string role, string reason) => Row(role)?.ShowRefusal(reason);

    internal void ForgetSaid()
    {
        foreach (var row in Rows) row.ForgetSaid();
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Header), nameof(Caption), nameof(RecheckText), nameof(EmptyText) }) OnPropertyChanged(name);
        foreach (var row in Rows) row.Reword();
    }

    private ModelRoleRowViewModel? Row(string role) => Rows.FirstOrDefault(r => r.Role == role);

    internal void Choose(string role, string key) => ChoiceRequested?.Invoke(role, key);
    internal void Test(string role, bool cloud) => TestRequested?.Invoke(role, cloud);
    internal void Install(string role, string key) => InstallRequested?.Invoke(role, key);
    internal void CancelInstall() => InstallCancelRequested?.Invoke();
    internal void SetCloud(bool enabled) => CloudEnabledRequested?.Invoke(enabled);
    internal void ConfigureCloud() => CloudConfigureRequested?.Invoke();
    internal void OtherSizes() => OtherSizesRequested?.Invoke();
    internal void InstallChanged() => OnPropertyChanged(nameof(Installing));
}

/// <summary>One row of the roles table.</summary>
public sealed class ModelRoleRowViewModel : ObservableObject
{
    private readonly ModelRolesViewModel _owner;
    private ModelRoleRow? _row;
    private ModelChoiceItem? _selected;
    private bool _applying;
    private string? _testLine;
    private bool _testing;
    private bool _cloudTesting;
    private string? _cloudTestLine;
    private string? _refusal;
    private double? _progress;
    private string? _installLine;
    private bool _installFailed;

    public ModelRoleRowViewModel(string role, ModelRolesViewModel owner)
    {
        Role = role;
        _owner = owner;
        // 12-28, a student's remark: right after an installation "Installed, …" stood where the result of the test belongs, and nobody could see whether it had passed
        TestCommand = new RelayCommand(() => { if (CanTest) { _testing = true; (_testLine, _installLine, _installFailed) = (null, null, false); Notify(); _owner.Test(Role, false); } });
        CloudTestCommand = new RelayCommand(() => { if (CanCloudTest) { _cloudTesting = true; _cloudTestLine = null; Notify(); _owner.Test(Role, true); } });
        InstallCommand = new RelayCommand(() =>
        {
            if (_row?.Install is not { } offer || !CanInstall) return;
            _progress = 0;
            _installLine = null;
            _installFailed = false;
            Notify();
            _owner.InstallChanged();
            _owner.Install(Role, offer.Key);
        });
        CancelInstallCommand = new RelayCommand(() => _owner.CancelInstall());
        OtherSizesCommand = new RelayCommand(() => _owner.OtherSizes());
        ConfigureCloudCommand = new RelayCommand(() => _owner.ConfigureCloud());
    }

    public string Role { get; }

    public string RoleName => Localizer.Get("Settings.Roles.Role." + Role);

    public string Purpose => Localizer.Get("Settings.Roles.Purpose." + Role);

    public string State => _row?.State ?? string.Empty;

    public bool HasState => _row is not null && !_owner.IsChecking;

    public string StateText => _row is null ? string.Empty : Localizer.Get("Settings.Roles.State." + _row.State);

    public bool StateOk => State == "ready";

    public bool StateWarn => State is "not-running" or "not-found" or "failed" or "not-local";

    public bool StateOff => State is "not-installed" or "not-configured" or "untested";

    public ObservableCollection<ModelChoiceItem> Choices { get; } = [];

    /// <summary>Choosing saves and takes effect at once (M4); setting it from the data source does not count as a choice.</summary>
    public ModelChoiceItem? SelectedChoice
    {
        get => _selected;
        set
        {
            if (!Set(ref _selected, value) || _applying || value is null || _row is null || value.Key == _row.SelectedKey) return;
            if (!value.IsEnabled)
            {
                Restore();
                return;
            }

            _refusal = null;
            _owner.Choose(Role, value.Key);
        }
    }

    // design 60, R3: the speech row's dropdown switches between the local model and Windows
    /// <summary>Design 53, section 4: a role this version has no use for: one grey line (its detail), with nothing to choose or test.</summary>
    public bool IsLineOnly => Role == "embedding" && !Choices.Any(c => c.IsEnabled);

    public bool CanChoose => _row is not null && !_owner.IsChecking && !_testing && !IsInstalling && Choices.Count(c => c.IsEnabled) > 0
                             && Role is "reasoning" or "vision" or "speech";

    public RelayCommand TestCommand { get; }

    public string TestText => Localizer.Get(_testing ? "Settings.Roles.Testing" : "Settings.Roles.Test");

    public bool CanTest => _row is not null && !_owner.IsChecking && !_testing && !IsInstalling
                           && Role != "embedding" && State is not ("not-installed" or "not-configured" or "not-local");

    /// <summary>The basis and the next step (5.5), or the last test's result, or a refusal.</summary>
    public string Detail
    {
        get
        {
            if (_owner.IsChecking) return Localizer.Get("Settings.Roles.Checking");
            if (_refusal is not null) return _refusal;
            if (_installLine is not null && !IsInstalling) return _installLine;
            if (_testLine is not null) return _testLine;
            return _row is null ? string.Empty : DetailOf(_row);
        }
    }

    public bool DetailIsWarn => _refusal is not null || _installFailed;

    /// <summary>"If it cannot answer, these are tried in order: …", or who answers instead.</summary>
    public string Chain
    {
        get
        {
            if (_row is null || Role != "reasoning" || _owner.IsChecking) return string.Empty;
            if (_row.AnsweringInstead is { } instead)
                return string.Format(Localizer.Get("Settings.Roles.Chain.Instead"), EngineText(_row.Engine, _row.Name, _row.Detail), instead);
            if (_row.State != "ready" && _row.NextInLine.Count == 0) return Localizer.Get("Settings.Roles.Chain.Nothing");
            if (_row.Borrowed && _row.NextInLine.Count > 0) return string.Format(Localizer.Get("Settings.Roles.Chain.Borrowed"), _row.NextInLine[0]);
            return _row.NextInLine.Count == 0 ? string.Empty : string.Format(Localizer.Get("Settings.Roles.Chain.Next"), string.Join(", ", _row.NextInLine));
        }
    }

    public bool HasChain => Chain.Length > 0;

    // ---------- installing (I1, I3) ----------

    public bool HasInstall => _row?.Install is not null && !IsInstalling;

    public bool CanInstall => HasInstall && !_owner.Installing && !_owner.IsChecking;

    // design 60: the speech downloads say what they are, V2 for Whisper small and V5 for large-v3-turbo
    public string InstallText => _row?.Install is { } o
        ? o.Key switch
        {
            "speech:whisper-small" => Localizer.Get("Settings.Speech.Small.Download"),
            "speech:whisper-turbo" => Localizer.Get("Settings.Speech.Turbo.Download"),
            _ => string.Format(Localizer.Get("Settings.Roles.Install"), o.Name, o.SizeGb.ToString("0.#", CultureInfo.InvariantCulture)),
        }
        : string.Empty;

    public string InstallFrom => _row?.Install is { } o
        ? (o.Reason == "thinking" ? Localizer.Get("Settings.Roles.Install.Thinking") + " " : string.Empty)
          + (o.Key == "speech:whisper-small" ? Localizer.Get("Settings.Speech.Small.Note") + " " : string.Empty) // design 60, V3
          + (o.Via == "ollama"
              ? Localizer.Get("Settings.Roles.Install.ViaOllama")
              : string.Format(Localizer.Get("Settings.Roles.Install.From"), o.SourceHost))
        : string.Empty;

    public string OtherSizesText => Localizer.Get("Settings.Roles.Install.Other");

    public bool HasOtherSizes => HasInstall && Role == "reasoning";

    public RelayCommand InstallCommand { get; }

    public RelayCommand CancelInstallCommand { get; }

    public RelayCommand OtherSizesCommand { get; }

    public string CancelInstallText => Localizer.Get("Settings.Roles.Install.Cancel");

    public bool IsInstalling => _progress is not null;

    public string ProgressText => _progress is { } p && _row?.Install is { } o
        ? string.Format(Localizer.Get("Settings.Roles.Install.Progress"), o.Name, (int)(p * 100),
            Math.Round(p * o.SizeGb * 1024), Math.Round(o.SizeGb * 1024))
        : string.Empty;

    // ---------- the cloud line (reasoning only, M2) ----------

    public bool HasCloud => _row?.Cloud is not null && !_owner.IsChecking;

    public string CloudLabel => Localizer.Get("Settings.Roles.Cloud.Label");

    public string CloudToggleText => Localizer.Get("Settings.Roles.Cloud.Toggle");

    public string CloudConfigureText => Localizer.Get("Settings.Roles.Cloud.Configure");

    public string CloudHint => Localizer.Get("Settings.Roles.Cloud.TestHint");

    public bool CloudConfigured => _row?.Cloud?.Configured == true;

    /// <summary>"先问云端": ticking saves at once (G9).</summary>
    public bool CloudEnabled
    {
        get => _row?.Cloud is { Configured: true, Enabled: true }; // with no account there is nothing to be on (design 45, 1-4)
        set
        {
            if (_applying || _row?.Cloud is not { Configured: true } cloud || cloud.Enabled == value) return;
            _row = _row with { Cloud = cloud with { Enabled = value } };
            Notify();
            _owner.SetCloud(value);
        }
    }

    public bool CloudHasState => _row?.Cloud is { Configured: true, Enabled: true } || _row?.Cloud is { Configured: false };

    public string CloudStateText => _row?.Cloud is { } c ? Localizer.Get("Settings.Roles.State." + c.State) : string.Empty;

    public bool CloudStateOk => _row?.Cloud?.State == "ready";

    public bool CloudStateWarn => _row?.Cloud?.State == "failed";

    public bool CloudStateOff => _row?.Cloud?.State is "not-configured" or "untested";

    public string CloudDetail
    {
        get
        {
            if (_cloudTestLine is not null) return _cloudTestLine;
            if (_row?.Cloud is not { } c) return string.Empty;
            if (!c.Configured) return Localizer.Get(_owner.NoAccountChosen ? "CloudAccounts.NoneChosen" : "Settings.Roles.Cloud.None");
            if (!c.Enabled) return string.Format(Localizer.Get("Settings.Roles.Cloud.Off"), c.Model, c.Host);
            var line = c.State switch
            {
                "ready" when c.Basis == "tested" && c.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Ev.Tested"), Clock(at), c.Detail),
                "ready" when c.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Ev.Answered"), Clock(at)),
                "failed" when c.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Next.Failed"), Clock(at), c.Detail),
                _ => string.Format(Localizer.Get("Settings.Roles.Cloud.Untested"), c.Model, c.Host),
            };
            return c.RestSeconds > 0 ? line + " " + string.Format(Localizer.Get("Settings.Roles.Cloud.Resting"), c.RestSeconds) : line;
        }
    }

    public RelayCommand CloudTestCommand { get; }

    public string CloudTestText => Localizer.Get(_cloudTesting ? "Settings.Roles.Testing" : "Settings.Roles.Test");

    public bool CanCloudTest => CloudConfigured && !_cloudTesting && !_owner.IsChecking;

    public RelayCommand ConfigureCloudCommand { get; }

    // ---------- updates ----------

    internal void Apply(ModelRoleRow? row)
    {
        _row = row;
        _testing = false;
        _cloudTesting = false;
        // design 45, 1-4: an account not asked yet has no test of its own; the line was about the one before
        if (row?.Cloud?.State is null or "untested" or "not-configured") _cloudTestLine = null;
        _refusal = null;
        Reword();
    }

    internal void ShowTest(bool cloudLine, ModelTestResult? result)
    {
        if (cloudLine)
        {
            _cloudTesting = result is null;
            _cloudTestLine = result is null ? null : TestLine(result);
        }
        else
        {
            _testing = result is null;
            _testLine = result is null ? null : Role == "speech"
                ? string.Format(Localizer.Get("Settings.Roles.Test.Speech"), result.Message)
                : TestLine(result);
        }

        Notify();
    }

    private static string TestLine(ModelTestResult result) => result.Ok
        ? string.Format(Localizer.Get("Settings.Roles.Test.Ok"), (result.ElapsedMs / 1000.0).ToString("0.#", CultureInfo.InvariantCulture))
        : string.Format(Localizer.Get("Settings.Roles.Test.Fail"), result.Message);

    /// <summary>fraction: progress (null: finished); message: the outcome sentence.</summary>
    internal void ShowInstall(double? fraction, string? message, bool failed)
    {
        _progress = fraction;
        _installLine = message;
        _installFailed = failed;
        Notify();
        _owner.InstallChanged();
    }

    internal void ShowRefusal(string reason)
    {
        _refusal = reason;
        Restore();
        Notify();
    }

    /// <summary>Back to the saved choice after a refusal (M4).</summary>
    private void Restore()
    {
        _applying = true;
        try
        {
            SelectedChoice = Choices.FirstOrDefault(c => c.Key == _row?.SelectedKey);
        }
        finally
        {
            _applying = false;
        }
    }

    /// <summary>The choices and their words in the current language; the same row object stays.</summary>
    /// <summary>The last test, a refusal and how a download ended are in the language before (12-24): they go when the language changes.</summary>
    internal void ForgetSaid()
    {
        _refusal = null;
        _testLine = null;
        _cloudTestLine = null;
        if (!IsInstalling) _installLine = null;
        Notify();
    }

    internal void Reword()
    {
        _applying = true;
        try
        {
            Choices.Clear();
            if (_row is not null)
                foreach (var choice in _row.Choices) Choices.Add(new ModelChoiceItem(choice, ChoiceText(choice)));
            SpeechLanguages.Clear();
            if (Role == "speech")
                foreach (var key in new[] { "auto", "zh", "en", "ms" }) SpeechLanguages.Add(new SpeechLanguageItem(key, Localizer.Get("Settings.Speech.Language." + key)));
            OnPropertyChanged(nameof(SelectedSpeechLanguage));
            _selected = Choices.FirstOrDefault(c => c.Key == _row?.SelectedKey);
            OnPropertyChanged(nameof(SelectedChoice));
        }
        finally
        {
            _applying = false;
        }

        Notify();
    }

    internal void Notify()
    {
        foreach (var name in new[]
                 {
                     nameof(RoleName), nameof(Purpose), nameof(State), nameof(HasState), nameof(StateText), nameof(StateOk), nameof(StateWarn), nameof(StateOff),
                     nameof(CanChoose), nameof(IsLineOnly), nameof(TestText), nameof(CanTest), nameof(Detail), nameof(DetailIsWarn), nameof(Chain), nameof(HasChain),
                     nameof(HasInstall), nameof(CanInstall), nameof(InstallText), nameof(InstallFrom), nameof(OtherSizesText), nameof(HasOtherSizes),
                     nameof(CancelInstallText), nameof(IsInstalling), nameof(ProgressText), nameof(HasCloud), nameof(CloudLabel), nameof(CloudToggleText),
                     nameof(CloudConfigureText), nameof(CloudHint), nameof(CloudConfigured), nameof(CloudEnabled), nameof(CloudHasState), nameof(CloudStateText),
                     nameof(CloudStateOk), nameof(CloudStateWarn), nameof(CloudStateOff), nameof(CloudDetail), nameof(CloudTestText), nameof(CanCloudTest),
                     nameof(ShowsSpeechLanguage), nameof(SelectedSpeechLanguage), nameof(SpeechLanguageLabel), nameof(SpeechLanguageNote),
                 })
            OnPropertyChanged(name);
    }

    // ---------- design 29: the speech language, only while the local model is chosen ----------

    public bool ShowsSpeechLanguage => Role == "speech" && _row?.SelectedKey == "speech-model";

    public string SpeechLanguageLabel => Localizer.Get("Settings.Speech.Language");

    public string SpeechLanguageNote => Localizer.Get("Settings.Speech.Language.Note");

    public ObservableCollection<SpeechLanguageItem> SpeechLanguages { get; } = [];

    public SpeechLanguageItem? SelectedSpeechLanguage
    {
        get => SpeechLanguages.FirstOrDefault(l => l.Key == _owner.SpeechLanguage);
        set
        {
            if (value is null || _applying) return;
            _owner.ChooseSpeechLanguage(value.Key);
            OnPropertyChanged();
        }
    }

    private string ChoiceText(ModelChoice choice)
    {
        if (choice.DisabledWhy == "speech-model" || choice.Engine == "whisper")
            // design 60, R2: without Whisper small the local model says it is not installed, like other roles' models
            return choice.DisabledWhy == "not-installed"
                ? string.Format(Localizer.Get("Settings.Roles.Choice.NotInstalled"), Localizer.Get("Settings.Roles.Choice.SpeechModel"))
                : Localizer.Get("Settings.Roles.Choice.SpeechModel");
        if (choice.Engine == "windows") return Localizer.Get("Settings.Roles.Engine.windows");
        if (choice.Engine == "none") return Localizer.Get("Settings.Roles.Engine.none");
        var text = EngineText(choice.Engine, choice.Name, choice.Host);
        return choice.DisabledWhy == "not-installed" ? string.Format(Localizer.Get("Settings.Roles.Choice.NotInstalled"), text) : text;
    }

    private static string EngineText(string engine, string name, string host) => engine switch
    {
        "builtin" => string.Format(Localizer.Get("Settings.Roles.Engine.builtin"), name),
        "ollama" => string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), name),
        "elsewhere" => string.Format(Localizer.Get("Settings.Roles.Engine.elsewhere"), name, host),
        "cloud" => string.Format(Localizer.Get("Settings.Roles.Engine.cloud"), name),
        "windows" => Localizer.Get("Settings.Roles.Engine.windows"),
        "whisper" => Localizer.Get("Settings.Roles.Choice.SpeechModel"),
        _ => Localizer.Get("Settings.Roles.Engine.none"),
    };

    private static string Clock(DateTime at) => at.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The detail line a row shows (for the interface tests).</summary>
    public static string DetailFor(ModelRoleRow row) => DetailOf(row);

    /// <summary>The basis of the state, or what to do next (5.3, 5.5).</summary>
    private static string DetailOf(ModelRoleRow row)
    {
        if (row.Role == "embedding") return Localizer.Get("Settings.Roles.Embedding.Note");
        var said = StateDetail(row);
        // design 21, X4: a vision model chosen earlier in the cloud was replaced by a local one
        return row.Notice == "vision-cloud-replaced"
            ? (string.Format(Localizer.Get("Settings.Roles.Vision.CloudReplaced"), row.Name) + " " + said).Trim()
            : said;
    }

    private static string StateDetail(ModelRoleRow row)
    {
        return row.State switch
        {
            "ready" => row.Basis switch
            {
                "file" => string.Format(Localizer.Get("Settings.Roles.Ev.File"), row.Detail),
                "bundled" => string.Format(Localizer.Get("Settings.Roles.Ev.Bundled"), row.Detail),
                "tags" => Localizer.Get("Settings.Roles.Ev.Tags"),
                "speech" => string.Format(Localizer.Get("Settings.Roles.Ev.Speech"), row.Detail),
                "tested" when row.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Ev.Tested"), Clock(at), row.Detail),
                "answered" when row.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Ev.Answered"), Clock(at)),
                _ => string.Empty,
            },
            "not-running" => Localizer.Get(row.Role == "vision" ? "Settings.Roles.Next.VisionNeedsOllama" : "Settings.Roles.Next.NotRunning"),
            "not-found" => Localizer.Get("Settings.Roles.Next.NotFound"), // Fable 12-19, line 1166: the same sentence for both rows
            "not-installed" => row.Role switch
            {
                "reasoning" when row.Engine == "builtin" => Localizer.Get("Settings.Roles.Next.NoBuiltIn"),
                "reasoning" => string.Format(Localizer.Get("Settings.Roles.Next.NoTag"), row.Detail),
                "vision" => string.Format(Localizer.Get("Settings.Roles.Next.NoVision"), row.Detail) + " " + string.Format(Localizer.Get("Settings.Roles.Next.VisionCommand"), row.Detail),
                _ => row.Detail,
            },
            "untested" => Localizer.Get("Settings.Roles.Next.Elsewhere"),
            // review 3 #16d: the picture path's own refusal, in the same words; Detail carries the Ollama address
            "not-local" => string.Format(Localizer.Get("Settings.Roles.Next.VisionNotLocal"), row.Detail),
            "failed" when row.BasisAt is { } at => string.Format(Localizer.Get("Settings.Roles.Next.Failed"), Clock(at), row.Detail),
            _ => row.Detail,
        };
    }
}
