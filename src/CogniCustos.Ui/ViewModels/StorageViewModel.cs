using System.IO;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Where the big files live, and what version is running. Kept apart from the model settings: the
/// data folder is a storage decision, and the update check is a maintenance action.
/// </summary>
public sealed partial class StorageViewModel : ObservableObject
{
    private string _dataRoot = string.Empty;
    private string _current = string.Empty;
    private string _version = string.Empty;
    private string _status = string.Empty;
    private bool _copying;
    private bool _checking;
    private bool _downloading;
    private double _fraction;
    private UpdateOutcome? _outcome;

    public StorageViewModel()
    {
        ApplyDataRootCommand = new RelayCommand(() => DataRootRequested?.Invoke(DataRootText.Trim()), () => !_copying);
        CheckUpdateCommand = new RelayCommand(() => UpdateRequested?.Invoke(), () => !IsChecking && !IsDownloading);
        DownloadUpdateCommand = new RelayCommand(() => DownloadRequested?.Invoke(), () => CanDownload);
        StopDownloadCommand = new RelayCommand(() => StopDownloadRequested?.Invoke(), () => IsDownloading);
        OpenUpdatesCommand = new RelayCommand(() =>
        {
            if (_outcome?.Program is { Length: > 0 } program) OpenUpdatesRequested?.Invoke(program);
        });
    }

    public RelayCommand ApplyDataRootCommand { get; }
    public RelayCommand CheckUpdateCommand { get; }

    /// <summary>Downloads the version the check found; the button names it and its size.</summary>
    public RelayCommand DownloadUpdateCommand { get; }

    public RelayCommand StopDownloadCommand { get; }

    /// <summary>Opens the folder the new version is in, with its program selected.</summary>
    public RelayCommand OpenUpdatesCommand { get; }

    /// <summary>Raised with the folder the person typed (it is created and the data copied there).</summary>
    public event Action<string>? DataRootRequested;

    /// <summary>Raised when "check for updates" is pressed; the host does the network work.</summary>
    public event Action? UpdateRequested;

    public event Action? DownloadRequested;

    public event Action? StopDownloadRequested;

    /// <summary>Raised with the new version's program file, to be shown in its folder.</summary>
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

    public bool IsChecking
    {
        get => _checking;
        private set
        {
            if (Set(ref _checking, value)) RefreshUpdate();
        }
    }

    public bool IsDownloading
    {
        get => _downloading;
        private set
        {
            if (Set(ref _downloading, value)) RefreshUpdate();
        }
    }

    /// <summary>0..100 for the bar.</summary>
    public double DownloadPercent => Math.Round(_fraction * 100);

    /// <summary>"应用并复制" runs: its button is off and the status line shows how far the copy is.</summary>
    public bool IsCopying
    {
        get => _copying;
        private set
        {
            if (!Set(ref _copying, value)) return;
            ApplyDataRootCommand.RaiseCanExecuteChanged();
            PickDataRootCommand.RaiseCanExecuteChanged();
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

    /// <param name="message">How it ended.</param>
    /// <param name="again">The same sentence in the language of the moment, when it still counts after a change of language ("close the app now").</param>
    public void EndCopy(string message, Func<string>? again = null)
    {
        IsCopying = false;
        ShowStatus(message);
        _again = again;
    }

    private Func<string>? _again;

    /// <summary>One sentence under the folder box that is not about a copy.</summary>
    public void Say(string message, Func<string>? again = null)
    {
        ShowStatus(message);
        _again = again;
    }

    public string Header => Localizer.Get("Settings.Storage.Header");
    public string Note => Localizer.Get("Settings.Storage.Note");
    public string DataLabel => Localizer.Get("Settings.Storage.DataLabel");
    public string ApplyLabel => Localizer.Get("Settings.Storage.Apply");
    public string UpdateNote => Localizer.Get("Settings.Storage.UpdateNote");

    public string CheckUpdateLabel => Localizer.Get(IsChecking
        ? "Settings.Storage.Checking"
        : "Settings.Storage.CheckUpdate");

    /// <summary>Design 08, F-A5: "v1.0.14" under the settings sections; empty when the version is not known.</summary>
    public string ProductVersion => VersionText.Length > 0 ? "v" + VersionText : string.Empty;

    public bool HasProductVersion => ProductVersion.Length > 0;

    public string VersionLine => string.Format(Localizer.Get("Settings.Storage.Version"), VersionText);

    /// <summary>A newer version was found, or its download did not end well and can be tried again.</summary>
    public bool CanDownload => !IsChecking && !IsDownloading && _outcome is { Latest.Length: > 0 } found
        && found.Step is not (UpdateStep.Ready or UpdateStep.NoPackage or UpdateStep.UpToDate);

    public string DownloadUpdateLabel => _outcome is { } found && found.Mb > 0
        ? string.Format(Localizer.Get("Settings.Update.Download"), found.Latest, found.Mb)
        : string.Format(Localizer.Get("Settings.Update.Download.NoSize"), _outcome?.Latest);

    public string StopDownloadLabel => Localizer.Get("Settings.Update.Stop");

    public bool HasNewProgram => !IsChecking && !IsDownloading && _outcome is { Step: UpdateStep.Ready, Program.Length: > 0 };

    public string OpenUpdatesLabel => Localizer.Get("Settings.Storage.OpenUpdates");

    /// <summary>What the check or the download is doing or how it ended, in the interface language.</summary>
    public string UpdateLine
    {
        get
        {
            if (IsChecking) return Localizer.Get("Settings.Storage.Checking");
            if (IsDownloading)
            {
                if (_fraction >= 1) return Localizer.Get("Settings.Update.Unpacking");
                return _outcome is { Mb: > 0 } size
                    ? string.Format(Localizer.Get("Settings.Update.Downloading"), size.Latest, (int)DownloadPercent, (long)(_fraction * size.Mb), size.Mb)
                    : string.Format(Localizer.Get("Settings.Update.Downloading.NoSize"), _outcome?.Latest);
            }

            if (_outcome is not { } end) return string.Empty;
            // the same trouble reads differently before and during a download: only a download can leave the student wondering
            // about a half file or about the version in use
            var key = "Settings.Update." + end.Step
                + (end.Latest.Length > 0 && end.Step is (UpdateStep.Offline or UpdateStep.NoAnswer) ? ".Download" : string.Empty);
            return end.Step switch
            {
                UpdateStep.UpToDate => string.Format(Localizer.Get(key), VersionText),
                UpdateStep.NoSpace => string.Format(Localizer.Get(key), end.NeedMb, end.FreeMb),
                _ => string.Format(Localizer.Get(key), end.Latest),
            };
        }
    }

    public bool HasUpdateLine => UpdateLine.Length > 0;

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

    /// <summary>False when a check or a download runs already.</summary>
    public bool BeginCheck()
    {
        if (IsChecking || IsDownloading) return false;
        _outcome = null; // what the last check said does not stand beside a new one
        IsChecking = true;
        return true;
    }

    public void EndCheck(UpdateOutcome outcome)
    {
        _outcome = outcome;
        IsChecking = false;
    }

    public bool BeginDownload()
    {
        if (!CanDownload) return false;
        _fraction = 0;
        IsDownloading = true;
        return true;
    }

    public void ReportDownload(double fraction)
    {
        if (!IsDownloading) return; // a late report after the end
        var before = UpdateLine;
        _fraction = Math.Clamp(fraction, 0, 1);
        if (UpdateLine == before) return; // hundreds of reports a second while it runs fast
        OnPropertyChanged(nameof(DownloadPercent));
        OnPropertyChanged(nameof(UpdateLine));
    }

    public void EndDownload(UpdateOutcome outcome)
    {
        // the version stays known, so the button can be pressed again
        _outcome = outcome.Latest.Length > 0 ? outcome : outcome with { Latest = _outcome?.Latest ?? string.Empty, Mb = _outcome?.Mb ?? 0 };
        IsDownloading = false;
    }

    private void RefreshUpdate()
    {
        OnPropertyChanged(nameof(CheckUpdateLabel));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(DownloadUpdateLabel));
        OnPropertyChanged(nameof(StopDownloadLabel));
        OnPropertyChanged(nameof(HasNewProgram));
        OnPropertyChanged(nameof(OpenUpdatesLabel));
        OnPropertyChanged(nameof(DownloadPercent));
        OnPropertyChanged(nameof(UpdateLine));
        OnPropertyChanged(nameof(HasUpdateLine));
        CheckUpdateCommand.RaiseCanExecuteChanged();
        DownloadUpdateCommand.RaiseCanExecuteChanged();
        StopDownloadCommand.RaiseCanExecuteChanged();
    }

    public void ShowStatus(string text)
    {
        _again = null;
        Status = text ?? string.Empty;
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        if (_copying) return; // the next step of the copy says it in the new language
        Status = _again?.Invoke() ?? string.Empty;
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(DataLabel));
        OnPropertyChanged(nameof(ApplyLabel));
        OnPropertyChanged(nameof(UpdateNote));
        OnPropertyChanged(nameof(VersionLine));
        RefreshUpdate();
        RefreshKindsText();
        RefreshDataFolderText(); // design 49, 5-4
    }
}
