using System.IO;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Where the big files live, and what version is running. Kept apart from the model settings: the
/// data folder is a storage decision, and the update check is a maintenance action.
/// </summary>
public sealed class StorageViewModel : ObservableObject
{
    private string _dataRoot = string.Empty;
    private string _current = string.Empty;
    private string _version = string.Empty;
    private string _status = string.Empty;
    private bool _busy;
    private bool _copying;
    private string _available = string.Empty;
    private string _updatesFolder = string.Empty;

    public StorageViewModel()
    {
        ApplyDataRootCommand = new RelayCommand(() => DataRootRequested?.Invoke(DataRootText.Trim()), () => !_copying);
        CheckUpdateCommand = new RelayCommand(() => UpdateRequested?.Invoke(), () => !Busy);
        OpenUpdatesCommand = new RelayCommand(() =>
        {
            if (UpdatesFolder.Length > 0) OpenUpdatesRequested?.Invoke(UpdatesFolder);
        });
    }

    public RelayCommand ApplyDataRootCommand { get; }
    public RelayCommand CheckUpdateCommand { get; }

    /// <summary>Opens the folder the newest build was unpacked into.</summary>
    public RelayCommand OpenUpdatesCommand { get; }

    /// <summary>Raised with the folder the person typed (it is created and the data copied there).</summary>
    public event Action<string>? DataRootRequested;

    /// <summary>Raised when "check for updates" is pressed; the host does the network work.</summary>
    public event Action? UpdateRequested;

    /// <summary>Raised with the folder to open (the updates folder that holds the new build).</summary>
    public event Action<string>? OpenUpdatesRequested;

    public string DataRootText
    {
        get => _dataRoot;
        set => Set(ref _dataRoot, value);
    }

    /// <summary>The folder in use right now (the typed one takes effect after a restart).</summary>
    public string DataRootCurrent
    {
        get => _current;
        private set => Set(ref _current, value);
    }

    public string VersionText
    {
        get => _version;
        private set => Set(ref _version, value);
    }

    public string Status
    {
        get => _status;
        private set
        {
            if (!Set(ref _status, value)) return;
            OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => _status.Length > 0;

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(CheckUpdateLabel));
            CheckUpdateCommand.RaiseCanExecuteChanged();
        }
    }

    public bool IsIdle => !_busy;

    /// <summary>"应用并复制" runs: its button is off and the status line shows how far the copy is.</summary>
    public bool IsCopying
    {
        get => _copying;
        private set
        {
            if (!Set(ref _copying, value)) return;
            ApplyDataRootCommand.RaiseCanExecuteChanged();
        }
    }

    public void BeginCopy()
    {
        IsCopying = true;
        ReportCopy(0);
    }

    /// <summary>"正在复制…（45%）".</summary>
    public void ReportCopy(double fraction)
    {
        if (!_copying) return;
        var percent = (int)Math.Round(Math.Clamp(fraction, 0, 1) * 100);
        ShowStatus(string.Format(Localizer.Get("Settings.Storage.Copying"), percent));
    }

    public void EndCopy(string message)
    {
        IsCopying = false;
        ShowStatus(message);
    }

    public string Header => Localizer.Get("Settings.Storage.Header");
    public string Note => Localizer.Get("Settings.Storage.Note");
    public string DataLabel => Localizer.Get("Settings.Storage.DataLabel");
    public string ApplyLabel => Localizer.Get("Settings.Storage.Apply");
    public string UpdateNote => Localizer.Get("Settings.Storage.UpdateNote");

    public string CheckUpdateLabel => Localizer.Get(Busy
        ? "Settings.Storage.Checking"
        : "Settings.Storage.CheckUpdate");

    /// <summary>Design 08, F-A5: "v1.0.14" under the settings sections; empty when the version is not known.</summary>
    public string ProductVersion => VersionText.Length > 0 ? "v" + VersionText : string.Empty;

    public bool HasProductVersion => ProductVersion.Length > 0;

    public string VersionLine => string.Format(Localizer.Get("Settings.Storage.Version"), VersionText);

    /// <summary>The version the last check found, empty when the check found nothing newer.</summary>
    public string AvailableVersion
    {
        get => _available;
        private set
        {
            if (!Set(ref _available, value)) return;
            OnPropertyChanged(nameof(HasAvailableVersion));
            OnPropertyChanged(nameof(AvailableLine));
        }
    }

    public bool HasAvailableVersion => _available.Length > 0;

    public string AvailableLine => string.Format(Localizer.Get("Settings.Storage.Available"), AvailableVersion);

    /// <summary>The updates folder holding the downloaded build (empty until a check succeeds).</summary>
    public string UpdatesFolder
    {
        get => _updatesFolder;
        private set
        {
            if (!Set(ref _updatesFolder, value)) return;
            OnPropertyChanged(nameof(HasUpdatesFolder));
        }
    }

    public bool HasUpdatesFolder => _updatesFolder.Length > 0;

    public string OpenUpdatesLabel => Localizer.Get("Settings.Storage.OpenUpdates");

    /// <summary>Called once at startup with what is actually in use.</summary>
    public void SetCurrent(string dataRoot, string version)
    {
        DataRootCurrent = dataRoot;
        DataRootText = dataRoot;
        VersionText = version;
        OnPropertyChanged(nameof(VersionLine));
        OnPropertyChanged(nameof(ProductVersion));
        OnPropertyChanged(nameof(HasProductVersion));
    }

    public void BeginUpdate()
    {
        Busy = true;
        ShowStatus(Localizer.Get("Settings.Storage.Checking"));
    }

    public void EndUpdate(string message)
    {
        Busy = false;
        // a failed check says nothing about a newer build: do not keep showing the last one
        AvailableVersion = string.Empty;
        UpdatesFolder = string.Empty;
        ShowStatus(message);
    }

    /// <summary>Shows what the check found: the available version, the folder, and the message.</summary>
    public void EndUpdate(UpdateOutcome outcome)
    {
        Busy = false;
        AvailableVersion = outcome.HasUpdate ? outcome.Latest : string.Empty;
        UpdatesFolder = outcome.Folder is { Length: > 0 } folder
            ? Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar)) ?? string.Empty
            : string.Empty;
        ShowStatus(outcome.Message);
    }

    public void ShowStatus(string text) => Status = text ?? string.Empty;

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(DataLabel));
        OnPropertyChanged(nameof(ApplyLabel));
        OnPropertyChanged(nameof(UpdateNote));
        OnPropertyChanged(nameof(CheckUpdateLabel));
        OnPropertyChanged(nameof(VersionLine));
        OnPropertyChanged(nameof(AvailableLine));
        OnPropertyChanged(nameof(OpenUpdatesLabel));
    }
}
