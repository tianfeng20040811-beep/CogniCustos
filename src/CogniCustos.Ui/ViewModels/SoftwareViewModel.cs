using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-7 B: Settings › 程序详情. Four facts of this copy of the app (version, commit, the day it was packaged, the data
/// format), one press that copies them for a message, the third-party licences and the source code beside the program, and a
/// link to 检查这台电脑, which lives in 通用. The shell reads the facts from the data source when the section opens; nothing is kept.
/// </summary>
public sealed class SoftwareViewModel : ObservableObject
{
    /// <summary>A second press on the same Open within this long is the same press (design 53, row 11).</summary>
    public const long RepeatMilliseconds = 1500;

    private readonly Dictionary<string, long> _openedAt = new(StringComparer.OrdinalIgnoreCase);
    private SoftwareFacts? _facts;
    private string _statusKey = string.Empty;

    public SoftwareViewModel()
    {
        CopyCommand = new RelayCommand(() => CopyRequested?.Invoke(CopyText), () => _facts is not null);
        OpenNoticesCommand = new RelayCommand(() => Open(_facts?.NoticesFile), () => _facts?.NoticesFile is not null);
        OpenSourceCommand = new RelayCommand(() => Open(_facts?.SourceFolder), () => _facts?.SourceFolder is not null);
        ComputerCheckCommand = new RelayCommand(() => ComputerCheckRequested?.Invoke());
    }

    public RelayCommand CopyCommand { get; }

    public RelayCommand OpenNoticesCommand { get; }

    public RelayCommand OpenSourceCommand { get; }

    public RelayCommand ComputerCheckCommand { get; }

    /// <summary>The shell reads the facts again.</summary>
    public event Action? RefreshRequested;

    /// <summary>The page puts the text on the clipboard.</summary>
    public event Action<string>? CopyRequested;

    /// <summary>The shell opens the file or folder and answers with <see cref="ShowOpenResult"/>.</summary>
    public event Action<string>? OpenRequested;

    /// <summary>The shell selects 通用; the page brings 检查这台电脑 into view.</summary>
    public event Action? ComputerCheckRequested;

    /// <summary>The clock the repeat guard reads, in milliseconds; tests move it.</summary>
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    public SoftwareFacts? Facts => _facts;

    public string VersionText => _facts is { Version.Length: > 0 } facts ? facts.Version : Localizer.Get("Software.Unknown");

    public string CommitText => _facts?.Commit ?? Localizer.Get("Software.Unknown");

    /// <summary>The one way of writing a day (design 25, R11): the year only when it is not this year.</summary>
    public string PackDateText => _facts?.PackDate is { } day
        ? WhenText.StampDay(day.ToDateTime(TimeOnly.MinValue), DateTime.Today)
        : Localizer.Get("Software.NotPackaged");

    public string DataVersionText => _facts?.DataVersion is { } number ? number.ToString(CultureInfo.InvariantCulture) : Localizer.Get("Software.Unknown");

    public bool HasNotices => _facts?.NoticesFile is not null;

    public bool HasSource => _facts?.SourceFolder is not null;

    /// <summary>What the last Open press came to, when it did not open; in the language shown now.</summary>
    public string Status => _statusKey.Length == 0 ? string.Empty : Localizer.Get(_statusKey);

    public bool HasStatus => _statusKey.Length > 0;

    /// <summary>The app's name and the four facts as they are shown, one per line, for pasting into a message.</summary>
    public string CopyText => string.Join("\r\n",
        "CogniCustos",
        Line("Software.Version", VersionText),
        Line("Software.Commit", CommitText),
        Line("Software.PackDate", PackDateText),
        Line("Software.DataVersion", DataVersionText));

    /// <summary>The section was opened: what an earlier press said is gone, and the facts are read again.</summary>
    public void Opened()
    {
        SetStatus(string.Empty);
        RefreshRequested?.Invoke();
    }

    public void Set(SoftwareFacts facts)
    {
        _facts = facts;
        Changed();
    }

    /// <summary>Opened says nothing; the other two say what happened and that nothing was changed.</summary>
    public void ShowOpenResult(SoftwareOpenResult result) => SetStatus(result switch
    {
        SoftwareOpenResult.Gone => "Software.Gone",
        SoftwareOpenResult.Failed => "Software.OpenFailed",
        _ => string.Empty,
    });

    /// <summary>The words that are not names or numbers follow the language.</summary>
    public void RefreshText()
    {
        Changed();
        OnPropertyChanged(nameof(Status));
    }

    private void Open(string? path)
    {
        if (path is null) return;
        var now = Clock();
        if (_openedAt.TryGetValue(path, out var at) && now - at < RepeatMilliseconds) return;
        _openedAt[path] = now;
        OpenRequested?.Invoke(path);
    }

    private static string Line(string key, string value) => string.Format(CultureInfo.InvariantCulture, Localizer.Get("Software.CopyLine"), Localizer.Get(key), value);

    private void SetStatus(string key)
    {
        if (_statusKey == key) return;
        _statusKey = key;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(HasStatus));
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Facts));
        OnPropertyChanged(nameof(VersionText));
        OnPropertyChanged(nameof(CommitText));
        OnPropertyChanged(nameof(PackDateText));
        OnPropertyChanged(nameof(DataVersionText));
        OnPropertyChanged(nameof(HasNotices));
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(CopyText));
        CopyCommand.RaiseCanExecuteChanged();
        OpenNoticesCommand.RaiseCanExecuteChanged();
        OpenSourceCommand.RaiseCanExecuteChanged();
    }
}
