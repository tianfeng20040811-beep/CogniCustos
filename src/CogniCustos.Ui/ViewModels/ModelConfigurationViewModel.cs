using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The content of the settings page's Model Configuration section. UI state only for
/// now: the values live in memory, and the actions raise events the shell answers with
/// a dialog, until they are wired to the runtime's settings store.
/// </summary>
public sealed class ModelConfigurationViewModel : ObservableObject
{
    private bool _advancedOpen;
    private string _localModelName;

    public ModelConfigurationViewModel()
    {
        // empty until the data source says what is saved: made-up values used to look like saved ones
        ModelName = new ModelField("Settings.Model.Name", string.Empty);
        Url = new ModelField("Settings.Model.Url", string.Empty);
        ApiKey = new ModelField("Settings.Model.Api", string.Empty, secret: true);
        Fields = [ModelName, Url, ApiKey];

        _localModelName = Localizer.Get("Settings.Model.LocalModelName");
        OpenOllamaCommand = new RelayCommand(() =>
        {
            OllamaModelText = Localizer.Get("Settings.Model.LocalModelName");
            IsOllamaWindowOpen = true;
        });
        CloseOllamaCommand = new RelayCommand(() => IsOllamaWindowOpen = false);
        EnableOllamaCommand = new RelayCommand(() => OllamaEnableRequested?.Invoke(OllamaModelText.Trim()));
        ToggleGpuCommand = new RelayCommand(() => GpuToggleRequested?.Invoke(!GpuOn));

        // Editing a field only changes the value on screen. Saving is the explicit button below
        // the three fields: committing one field used to fire a save with the other two still
        // empty, so the row showed the new value while nothing had been written.
        foreach (var field in new[] { ModelName, Url, ApiKey })
            field.Committed += MarkDirty;

        ToggleAdvancedCommand = new RelayCommand(() =>
        {
            AdvancedOpen = !AdvancedOpen;
            AdvancedRequested?.Invoke();
        });
        CheckCommand = new RelayCommand(() => CheckRequested?.Invoke());

        // choosing a model comes before any download: the picker lists the sizes and a recommendation
        // design 39, Z13c: a download is asked first; the row in use only closes the list; a file already here only switches
        PickModelCommand = new RelayCommand(parameter =>
        {
            if (parameter is LocalModelOption choice) Choose(choice);
        });

        UseRecommendedCommand = new RelayCommand(() =>
        {
            if (ModelChoices.FirstOrDefault(choice => choice.Recommended) is { } recommended)
            {
                Choose(recommended);
                return;
            }

            var id = RecommendedModelId;
            if (id.Length == 0) return;
            IsModelPickerOpen = false;
            ModelInstallRequested?.Invoke(id);
        });
        ConfirmDownloadCommand = new RelayCommand(() =>
        {
            if (PendingDownload is not { } choice) return;
            PendingDownload = null;
            IsModelPickerOpen = false;
            ModelInstallRequested?.Invoke(choice.Id);
        });
        CancelDownloadCommand = new RelayCommand(() => PendingDownload = null);
        CancelInstallCommand = new RelayCommand(() =>
        {
            if (!IsDownloading) return;
            IsDownloading = false;
            InstallNote = Localizer.Get("Settings.Model.Cancelling");
            InstallCancelRequested?.Invoke();
        });
        CloseModelPickerCommand = new RelayCommand(CloseModelPicker);
        DeleteCommand = new RelayCommand(() => DeleteRequested?.Invoke());
        AddCommand = new RelayCommand(() => AddRequested?.Invoke());
        InstallOcrCommand = new RelayCommand(() =>
        {
            if (CanInstallOcr) OcrInstallRequested?.Invoke();
        });
        CancelOcrInstallCommand = new RelayCommand(() => OcrInstallCancelRequested?.Invoke());

        // connection test: what is in the fields right now, not what was last saved
        TestCommand = new RelayCommand(
            () => CloudTestRequested?.Invoke(ModelName.Value, Url.Value, ApiKey.Value),
            () => !IsTesting);

        // removing the saved model takes two presses, like the other removals
        RemoveCloudCommand = new RelayCommand(() =>
        {
            if (!RemoveArmed)
            {
                RemoveArmed = true;
                return;
            }

            RemoveArmed = false;
            CloudRemoveRequested?.Invoke();
        });

        // explicit save: the three fields are written together or not at all
        SaveCommand = new RelayCommand(
            () => CloudSaveRequested?.Invoke(ModelName.Value, Url.Value, ApiKey.Value),
            () => HasUnsavedChanges);
    }

    // ---------- explicit save ----------

    private bool _dirty;
    private string _saveStatus = string.Empty;
    private bool _saveFailed;

    public RelayCommand SaveCommand { get; }

    public string SaveLabel => Localizer.Get("Settings.Model.Save");

    public string SaveHint => Localizer.Get("Settings.Model.SaveHint");

    /// <summary>True when the form holds something that has not been written to settings yet.</summary>
    public bool HasUnsavedChanges => _dirty;

    public string UnsavedLabel => Localizer.Get("Settings.Model.Unsaved");

    /// <summary>Inline result of the last save attempt (never only a toast).</summary>
    public string SaveStatus => _saveStatus;

    public bool HasSaveStatus => _saveStatus.Length > 0;

    public string SaveStatusBrush => _saveFailed ? "UrgentInk" : "DoneInk";

    // ---------- removing the saved model ----------

    private bool _hasSavedCloud;
    private bool _removeArmed;

    public RelayCommand RemoveCloudCommand { get; }

    /// <summary>Raised on the second press; the shell removes it through the data source.</summary>
    public event Action? CloudRemoveRequested;

    public bool HasSavedCloud
    {
        get => _hasSavedCloud;
        private set => Set(ref _hasSavedCloud, value);
    }

    public bool RemoveArmed
    {
        get => _removeArmed;
        private set
        {
            if (Set(ref _removeArmed, value)) OnPropertyChanged(nameof(RemoveLabel));
        }
    }

    public string RemoveLabel => Localizer.Get(RemoveArmed ? "Settings.Model.RemoveConfirm" : "Settings.Model.Remove");

    /// <summary>The saved model is gone: the form is empty again.</summary>
    public void MarkRemoved()
    {
        foreach (var field in Fields) field.Clear();
        HasSavedCloud = false;
        RemoveArmed = false;
        _dirty = false;
        _saveFailed = false;
        _saveStatus = Localizer.Get("Settings.Model.Removed");
        NotifySave();
    }

    private void MarkDirty()
    {
        RemoveArmed = false;
        _dirty = true;
        _saveStatus = string.Empty;
        NotifySave();
    }

    public void MarkSaved(string model)
    {
        _dirty = false;
        _saveFailed = false;
        _saveStatus = Localizer.Get("Settings.Model.Saved") + " " + model;
        NotifySave();
    }

    public void ShowSaveFailure(string reason)
    {
        _saveFailed = true;
        _saveStatus = reason;
        NotifySave();
    }

    private void NotifySave()
    {
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(SaveStatus));
        OnPropertyChanged(nameof(HasSaveStatus));
        OnPropertyChanged(nameof(SaveStatusBrush));
        SaveCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Seed the form from settings without marking it dirty.</summary>
    public void ClearDirty()
    {
        _dirty = false;
        _saveFailed = false;
        NotifySave();
    }

    // ---------- connection test ----------

    private bool _isTesting;
    private CloudTestResult? _testResult;

    /// <summary>Raised with the three field values; the shell answers with a real round trip.</summary>
    public event Action<string, string, string>? CloudTestRequested;

    public RelayCommand TestCommand { get; }

    public bool IsTesting
    {
        get => _isTesting;
        private set
        {
            if (!Set(ref _isTesting, value)) return;
            TestCommand.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(TestLabel));
        }
    }

    public string TestLabel => Localizer.Get(IsTesting ? "Settings.Model.Testing" : "Settings.Model.Test");

    public string TestHint => Localizer.Get("Settings.Model.TestHint");

    public void BeginTest()
    {
        IsTesting = true;
        _testResult = null;
        OnPropertyChanged(nameof(TestStatus));
        OnPropertyChanged(nameof(HasTestStatus));
    }

    public void ShowTestResult(CloudTestResult result)
    {
        _testResult = result;
        IsTesting = false;
        OnPropertyChanged(nameof(TestStatus));
        OnPropertyChanged(nameof(HasTestStatus));
        OnPropertyChanged(nameof(TestStatusBrush));
    }

    /// <summary>One line: what happened, how long it took, and the endpoint's own words on failure.</summary>
    public string TestStatus => _testResult is null
        ? string.Empty
        : (_testResult.Ok ? Localizer.Get("Settings.Model.TestOk") + " · " : Localizer.Get("Settings.Model.TestFail") + " · ")
          + _testResult.ElapsedMs + " ms · " + _testResult.Message;

    public bool HasTestStatus => _testResult is not null || IsTesting;

    /// <summary>Green when the round trip worked, red when it did not.</summary>
    public string TestStatusBrush => _testResult is { Ok: true } ? "DoneInk" : "UrgentInk";

    public ModelField ModelName { get; }
    public ModelField Url { get; }
    public ModelField ApiKey { get; }

    public ObservableCollection<ModelField> Fields { get; }

    /// <summary>The "using Ollama" row opens a small window with a fixed address.</summary>
    public RelayCommand OpenOllamaCommand { get; }
    public RelayCommand CloseOllamaCommand { get; }
    public RelayCommand EnableOllamaCommand { get; }

    /// <summary>Raised when the user asks to switch; the shell answers via the data source.</summary>
    public event Action<string>? OllamaEnableRequested;

    /// <summary>Raised when the hardware-acceleration switch is flipped.</summary>
    public event Action<bool>? GpuToggleRequested;

    /// <summary>Raised when one of the primary-model fields is committed.</summary>
    public event Action<string, string, string>? CloudSaveRequested;

    private string _cloudStatus = string.Empty;

    /// <summary>Under the three fields: what is saved and in effect.</summary>
    public string CloudStatus
    {
        get => _cloudStatus;
        private set => Set(ref _cloudStatus, value);
    }

    public bool HasCloudStatus => _cloudStatus.Length > 0;

    public void SetCloudStatus(string status) => CloudStatus = status;

    /// <summary>Seed the fields from what is saved. Typed values not saved yet are left alone.</summary>
    public void SetCloudValues(string model, string url, bool configured)
    {
        HasSavedCloud = configured;
        RemoveArmed = false;
        if (HasUnsavedChanges) return;

        if (!string.IsNullOrWhiteSpace(model)) ModelName.SetValue(model);
        else if (!configured) ModelName.Clear();
        if (!string.IsNullOrWhiteSpace(url)) Url.SetValue(url);
        else if (!configured) Url.Clear();
        if (configured) ApiKey.SetValue("\u2022\u2022\u2022\u2022\u2022\u2022");
        else ApiKey.Clear();
    }

    public RelayCommand ToggleGpuCommand { get; }

    private bool _gpuOn;
    private string _gpuNote = string.Empty;

    public bool GpuOn
    {
        get => _gpuOn;
        private set
        {
            if (!Set(ref _gpuOn, value)) return;
            OnPropertyChanged(nameof(GpuStateLabel));
            OnPropertyChanged(nameof(GpuName));
        OnPropertyChanged(nameof(GpuNoteText));
            OnPropertyChanged(nameof(GpuNoteText));
        }
    }

    public string GpuLabel => Localizer.Get("Settings.Model.GpuLabel");

    /// <summary>What a screen reader says for the switch: what it is, then on or off.</summary>
    public string GpuName => GpuLabel + ": " + GpuStateLabel;

    public string GpuStateLabel => GpuOn
        ? Localizer.Get("Settings.Model.GpuOn")
        : Localizer.Get("Settings.Model.GpuOff");

    public string GpuNoteText => Localizer.Get(GpuOn
        ? "Settings.Model.GpuNoteOn"
        : "Settings.Model.GpuNoteOff");

    /// <summary>Shown under the row: why it may be off, or what it costs.</summary>
    public string GpuNote
    {
        get => _gpuNote;
        private set => Set(ref _gpuNote, value);
    }

    public void SetGpuState(bool enabled, string note)
    {
        GpuOn = enabled;
        GpuNote = note;
    }

    public RelayCommand ToggleAdvancedCommand { get; }
    public RelayCommand CheckCommand { get; }

    /// <summary>Downloads one chosen model; the parameter is a <see cref="LocalModelOption"/>.</summary>
    public RelayCommand PickModelCommand { get; }

    /// <summary>Downloads whatever this machine's memory says is the right size.</summary>
    public RelayCommand UseRecommendedCommand { get; }

    /// <summary>Raised with the chosen model id when the person picks one (or the recommendation).</summary>
    public event Action<string>? ModelInstallRequested;

    private bool _isModelPickerOpen;
    private IReadOnlyList<LocalModelOption> _modelChoices = [];
    private string _recommendedModelId = string.Empty;

    /// <summary>The picker under "Small local model": a list to choose from, not an instant download.</summary>
    public bool IsModelPickerOpen
    {
        get => _isModelPickerOpen;
        private set => Set(ref _isModelPickerOpen, value);
    }

    public IReadOnlyList<LocalModelOption> ModelChoices
    {
        get => _modelChoices;
        private set => Set(ref _modelChoices, value);
    }

    public string RecommendedModelId
    {
        get => _recommendedModelId;
        private set
        {
            if (Set(ref _recommendedModelId, value)) OnPropertyChanged(nameof(RecommendLabel));
        }
    }

    public string PickerHeader => Localizer.Get("Settings.Model.PickHeader");

    public string RecommendLabel => string.Format(
        Localizer.Get("Settings.Model.Recommend"),
        ModelChoices.FirstOrDefault(choice => choice.Recommended)?.Title ?? RecommendedModelId);

    /// <summary>Fills the picker from what the host offers and what its hardware suggests.</summary>
    public void RefreshModelChoices(IReadOnlyList<LocalModelOption> options, string? recommendedId)
    {
        ModelChoices = options;
        RecommendedModelId = recommendedId ?? options.FirstOrDefault(option => option.Recommended)?.Id ?? string.Empty;
        OnPropertyChanged(nameof(RecommendLabel));
    }

    public void OpenModelPicker() => IsModelPickerOpen = true;
    public void CloseModelPicker()
    {
        PendingDownload = null;
        IsModelPickerOpen = false;
    }

    private LocalModelOption? _pendingDownload;

    private void Choose(LocalModelOption choice)
    {
        if (choice.Installed)
        {
            IsModelPickerOpen = false;
            return;
        }

        if (choice.OnDisk)
        {
            IsModelPickerOpen = false;
            ModelInstallRequested?.Invoke(choice.Id);
            return;
        }

        PendingDownload = choice;
    }

    /// <summary>Z13c R1: the model waiting for "Download" or "Cancel" in the confirmation window.</summary>
    public LocalModelOption? PendingDownload
    {
        get => _pendingDownload;
        private set
        {
            if (!Set(ref _pendingDownload, value)) return;
            OnPropertyChanged(nameof(IsDownloadAskOpen));
            OnPropertyChanged(nameof(DownloadAskText));
            OnPropertyChanged(nameof(DownloadAskNote));
        }
    }

    public bool IsDownloadAskOpen => PendingDownload is not null;

    public string DownloadAskText => PendingDownload is { } choice
        ? string.Format(Localizer.Get("Settings.Model.DownloadAsk"), choice.Title,
            choice.SizeGb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))
        : string.Empty;

    /// <summary>Z7 R6 in the confirmation too, when the model has one.</summary>
    public string DownloadAskNote => PendingDownload?.LicenceNote ?? string.Empty;

    public string DownloadLabel => Localizer.Get("Settings.Model.Download");
    public string ClosePickerLabel => Localizer.Get("Settings.Model.ClosePicker");
    public RelayCommand ConfirmDownloadCommand { get; }
    public RelayCommand CancelDownloadCommand { get; }
    public RelayCommand CloseModelPickerCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand AddCommand { get; }

    public event Action? AdvancedRequested;
    public event Action? CheckRequested;
    public event Action? DeleteRequested;
    public event Action? AddRequested;

    public string PrimaryHeader => Localizer.Get("Settings.Model.Primary");
    public string DocsNote => Localizer.Get("Settings.Model.DocsNote");
    public string AdvancedLabel => Localizer.Get("Settings.Model.Advanced");
    public string AdvancedNote => Localizer.Get("Settings.Model.AdvancedNote");
    public string LocalModelHeader => Localizer.Get("Settings.Model.LocalModel");
    public string LocalModelNote => Localizer.Get("Settings.Model.LocalModelNote");
    public string OllamaLabel => Localizer.Get("Settings.Model.Ollama");
    public string OllamaNote => Localizer.Get("Settings.Model.OllamaNote");
    public string CheckLabel => Localizer.Get("Settings.Model.Check");
    public string DeleteLabel => Localizer.Get("Settings.Model.Delete");
    public string AddLabel => Localizer.Get("Settings.Model.Add");

    private bool AdvancedOpen
    {
        get => _advancedOpen;
        set
        {
            if (!Set(ref _advancedOpen, value)) return;
            OnPropertyChanged(nameof(AdvancedChevron));
        }
    }

    public string AdvancedChevron => _advancedOpen ? "\uE70E" : "\uE70D";

    /// <summary>
    /// The chevron tracks "the advanced panel was opened from here". Closing the panel puts it
    /// back, so the arrow does not keep pointing at a window that is gone.
    /// </summary>
    public void ResetAdvancedChevron() => AdvancedOpen = false;

    public string LocalModelName
    {
        get => _localModelName;
        private set => Set(ref _localModelName, value);
    }

    private bool _ollamaOpen;
    private string _ollamaModelText = string.Empty;
    private string _localStatus = string.Empty;

    /// <summary>The configuration window for the Ollama path.</summary>
    public bool IsOllamaWindowOpen
    {
        get => _ollamaOpen;
        private set => Set(ref _ollamaOpen, value);
    }

    /// <summary>Only the model name is typed; the address is fixed below it.</summary>
    public string OllamaModelText
    {
        get => _ollamaModelText;
        set => Set(ref _ollamaModelText, value);
    }

    private string _ollamaAddress = "http://127.0.0.1:11434";

    /// <summary>The address Core really uses (design 04, T8: it used to say "fixed").</summary>
    public string OllamaAddress => _ollamaAddress;

    public void SetOllamaAddress(string address)
    {
        if (string.IsNullOrWhiteSpace(address) || address == _ollamaAddress) return;
        _ollamaAddress = address;
        OnPropertyChanged(nameof(OllamaAddress));
    }

    /// <summary>Which model each role uses (design 04, G8): the table at the top of this section.</summary>
    public ModelRolesViewModel Roles { get; } = new();

    /// <summary>The view brings the roles table, or the cloud form, into view.</summary>
    public event Action<string>? ScrollRequested;

    public void RequestScrollToRoles() => ScrollRequested?.Invoke("roles");

    public void RequestScrollToCloud() => ScrollRequested?.Invoke("cloud");

    public string OllamaTitleLabel => Localizer.Get("Settings.Model.OllamaTitle");
    public string OllamaAddressLabel => Localizer.Get("Settings.Model.OllamaAddress");
    public string OllamaModelLabel => Localizer.Get("Settings.Model.OllamaModelLabel");
    public string OllamaWindowNote => Localizer.Get("Settings.Model.OllamaWindowNote");
    public string OllamaEnableLabel => Localizer.Get("Settings.Model.OllamaEnable");
    public string CancelLabel => Localizer.Get("Dialog.Cancel");

    /// <summary>What the "Small local model" row shows (bundled name, Ollama model, or none).</summary>
    public string LocalStatus
    {
        get => _localStatus;
        private set => Set(ref _localStatus, value);
    }

    private string _installNote = string.Empty;
    private bool _busy;

    /// <summary>"下载中 42%" while the bundled model installs; empty otherwise.</summary>
    public string InstallNote
    {
        get => _installNote;
        private set
        {
            if (!Set(ref _installNote, value)) return;
            OnPropertyChanged(nameof(HasInstallNote));
        }
    }

    public bool HasInstallNote => _installNote.Length > 0;

    /// <summary>Disables Check/Delete while a download is running.</summary>
    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(IsIdle));
        }
    }

    public bool IsIdle => !_busy;

    /// <summary>Design 50, C6: 「取消下载」 by the progress, as in the roles table; pressed once, it goes and the line says it is stopping.</summary>
    public RelayCommand CancelInstallCommand { get; }

    public string CancelInstallText => Localizer.Get("Settings.Roles.Install.Cancel");

    public event Action? InstallCancelRequested;

    private bool _downloading;
    private double _fraction;
    private LocalModelOption? _installing;

    /// <summary>A file is being fetched and can still be cancelled (switching to a file already here cannot).</summary>
    public bool IsDownloading
    {
        get => _downloading;
        private set => Set(ref _downloading, value);
    }

    public void BeginInstall(string? id = null)
    {
        IsBusy = true;
        _installing = ModelChoices.FirstOrDefault(choice => choice.Id == id);
        _fraction = 0;
        IsDownloading = _installing is not { OnDisk: true };
        InstallNote = Localizer.Get("Settings.Model.Installing");
    }

    /// <summary>"正在下载 Qwen2.5 3B：40%（819 / 2048 MB）", the roles table's words; without a known size the percentage alone.</summary>
    private string DownloadLine() => _installing is { SizeGb: > 0 } model
        ? string.Format(Localizer.Get("Settings.Roles.Install.Progress"), model.Title, (int)(_fraction * 100),
            Math.Round(_fraction * model.SizeGb * 1024), Math.Round(model.SizeGb * 1024))
        : $"{Localizer.Get("Settings.Model.Downloading")} {_fraction * 100:0}%";

    public void ReportInstallProgress(double fraction)
    {
        // progress callbacks can arrive after the install finished (they are posted);
        // do not resurrect the note once the row is idle again
        if (!IsBusy || !IsDownloading) return;
        _fraction = Math.Clamp(fraction, 0, 1);
        InstallNote = DownloadLine();
    }

    public void EndInstall()
    {
        IsDownloading = false;
        InstallNote = string.Empty;
    }

    /// <summary>
    /// The download did not finish. The reason stays under the row: a download takes minutes, and by then the student may be
    /// on another page, where a passing message is missed.
    /// </summary>
    public void FailInstall(string why)
    {
        IsBusy = false;
        InstallNote = why;
    }

    public void EndInstallBusy() => IsBusy = false;

    public void SetLocalStatus(string status) => LocalStatus = status;

    // ---------- the picture-text reader (PP-OCRv3): not bundled, downloaded here on demand ----------

    private bool _ocrInstalled;
    private bool _ocrAvailable;
    private bool _ocrBusy;
    private string _ocrProgress = string.Empty;

    /// <summary>Raised when the person presses "download the reader".</summary>
    public event Action? OcrInstallRequested;

    public RelayCommand InstallOcrCommand { get; }

    /// <summary>Design 60, section 7 item 6: the reader's download can be cancelled, like the other models'.</summary>
    public event Action? OcrInstallCancelRequested;

    public RelayCommand CancelOcrInstallCommand { get; }

    public bool OcrInstalling => _ocrBusy;

    public string CancelOcrInstallText => Localizer.Get("Settings.Roles.Install.Cancel");

    /// <summary>Whether the two model files are on this computer.</summary>
    public bool OcrInstalled
    {
        get => _ocrInstalled;
        private set
        {
            if (!Set(ref _ocrInstalled, value)) return;
            OnPropertyChanged(nameof(OcrStatusText));
            OnPropertyChanged(nameof(CanInstallOcr));
        }
    }

    private bool OcrAvailable
    {
        get => _ocrAvailable;
        set
        {
            if (!Set(ref _ocrAvailable, value)) return;
            OnPropertyChanged(nameof(ShowOcrBlock));
            OnPropertyChanged(nameof(CanInstallOcr));
        }
    }

    /// <summary>The block shows when the reader can be installed or already is.</summary>
    public bool ShowOcrBlock => _ocrInstalled || _ocrAvailable;

    public string OcrHeader => Localizer.Get("Settings.Model.OcrHeader");
    public string OcrStatusText => Localizer.Get(OcrInstalled ? "Settings.Model.OcrInstalled" : "Settings.Model.OcrMissing");
    public string OcrNote => Localizer.Get("Settings.Model.OcrNote");
    public string OcrInstallLabel => Localizer.Get("Settings.Model.OcrInstall");
    public string OcrProgressText => _ocrProgress;
    public bool CanInstallOcr => _ocrAvailable && !_ocrInstalled && !_ocrBusy;

    public void SetOcrState(bool installed, bool available)
    {
        OcrAvailable = available;
        OcrInstalled = installed;
        OnPropertyChanged(nameof(ShowOcrBlock));
        OnPropertyChanged(nameof(OcrStatusText));
        OnPropertyChanged(nameof(CanInstallOcr));
    }

    public void BeginOcrInstall()
    {
        _ocrBusy = true;
        OcrProgress = Localizer.Get("Settings.Model.OcrDownloading");
        OnPropertyChanged(nameof(CanInstallOcr));
        OnPropertyChanged(nameof(OcrInstalling));
    }

    public void ReportOcrProgress(double fraction)
    {
        if (!_ocrBusy) return;
        OcrProgress = $"{Localizer.Get("Settings.Model.OcrDownloading")} {fraction * 100:0}%";
    }

    public void EndOcrInstall(bool ok, string message)
    {
        _ocrBusy = false;
        OcrProgress = message;
        OnPropertyChanged(nameof(CanInstallOcr));
        OnPropertyChanged(nameof(OcrInstalling));
    }

    private string OcrProgress
    {
        get => _ocrProgress;
        set
        {
            if (!Set(ref _ocrProgress, value)) return;
            OnPropertyChanged(nameof(OcrProgressText));
        }
    }

    /// <summary>The shell reports back after trying to switch.</summary>
    public void CompleteOllamaSwitch(bool ok, string status)
    {
        if (ok)
        {
            IsOllamaWindowOpen = false;
            LocalStatus = status;
        }
    }

    public void RemoveLocalModel() => LocalModelName = Localizer.Get("Settings.Model.LocalModelNone");

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        _saveFailed = false;
        _saveStatus = string.Empty;
        NotifySave();
        Roles.ForgetSaid();
        if (!IsBusy) InstallNote = string.Empty; // while it installs, the text below says so again
        OcrProgress = _ocrBusy ? Localizer.Get("Settings.Model.OcrDownloading") : string.Empty;
    }

    public void RefreshText()
    {
        foreach (var field in Fields) field.RefreshLabel();

        OnPropertyChanged(nameof(PrimaryHeader));
        OnPropertyChanged(nameof(DocsNote));
        OnPropertyChanged(nameof(AdvancedLabel));
        OnPropertyChanged(nameof(AdvancedNote));
        OnPropertyChanged(nameof(TestLabel));
        OnPropertyChanged(nameof(SaveLabel));
        OnPropertyChanged(nameof(SaveHint));
        OnPropertyChanged(nameof(UnsavedLabel));
        OnPropertyChanged(nameof(SaveStatus));
        OnPropertyChanged(nameof(TestHint));
        OnPropertyChanged(nameof(TestStatus));
        OnPropertyChanged(nameof(LocalModelHeader));
        OnPropertyChanged(nameof(LocalModelNote));
        OnPropertyChanged(nameof(OcrHeader));
        OnPropertyChanged(nameof(OcrStatusText));
        OnPropertyChanged(nameof(OcrNote));
        OnPropertyChanged(nameof(OcrInstallLabel));
        OnPropertyChanged(nameof(CancelOcrInstallText));
        OnPropertyChanged(nameof(OcrProgressText));
        OnPropertyChanged(nameof(GpuLabel));
        OnPropertyChanged(nameof(GpuStateLabel));
        OnPropertyChanged(nameof(GpuName));
        OnPropertyChanged(nameof(GpuNoteText));
        OnPropertyChanged(nameof(OllamaLabel));
        OnPropertyChanged(nameof(OllamaNote));
        OnPropertyChanged(nameof(CheckLabel));
        OnPropertyChanged(nameof(DeleteLabel));
        OnPropertyChanged(nameof(AddLabel));
        OnPropertyChanged(nameof(RemoveLabel));
        OnPropertyChanged(nameof(OllamaTitleLabel));
        OnPropertyChanged(nameof(OllamaAddressLabel));
        Roles.RefreshText();
        OnPropertyChanged(nameof(OllamaModelLabel));
        OnPropertyChanged(nameof(OllamaWindowNote));
        OnPropertyChanged(nameof(OllamaEnableLabel));
        OnPropertyChanged(nameof(CancelLabel));
        OnPropertyChanged(nameof(DownloadLabel));
        OnPropertyChanged(nameof(ClosePickerLabel));
        OnPropertyChanged(nameof(DownloadAskText));
        OnPropertyChanged(nameof(InstallNote));
        OnPropertyChanged(nameof(GpuLabel));
        OnPropertyChanged(nameof(GpuStateLabel));
        OnPropertyChanged(nameof(CancelInstallText));
        if (IsBusy && HasInstallNote)
            InstallNote = !IsDownloading && _installing is not { OnDisk: true } ? Localizer.Get("Settings.Model.Cancelling")
                : IsDownloading && _fraction > 0 ? DownloadLine() : Localizer.Get("Settings.Model.Installing");
    }
}
