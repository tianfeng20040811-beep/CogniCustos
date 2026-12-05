using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Where course files go, and each known course's folder (real portal check, 12-06).</summary>
public sealed record PortalFilesInfo(string Root, bool IsDefault, IReadOnlyList<PortalCourseFolder> Courses)
{
    public static PortalFilesInfo NotAvailable { get; } = new(string.Empty, true, []);
}

public sealed record PortalCourseFolder(string Code, string Name, string Folder, bool Chosen);

/// <summary>One course in the list: its name, its folder, choose another, back to the default, open.</summary>
public sealed class PortalCourseRow
{
    public PortalCourseRow(PortalCourseFolder course, PortalFilesViewModel owner)
    {
        Course = course;
        PickCommand = new RelayCommand(() => _ = owner.PickForCourseAsync(course.Code));
        DefaultCommand = new RelayCommand(() => owner.SetCourse(course.Code, null), () => course.Chosen);
        OpenCommand = new RelayCommand(() => owner.Open(course.Folder));
    }

    public PortalCourseFolder Course { get; }
    public string Name => Course.Name;
    public string Folder => Course.Folder;
    public bool Chosen => Course.Chosen;
    public RelayCommand PickCommand { get; }
    public RelayCommand DefaultCommand { get; }
    public RelayCommand OpenCommand { get; }
}

/// <summary>
/// The "course files are saved in" block of the portal settings: the folder with 「打开文件夹」, a path typed, chosen or
/// dropped in, and a folder per course. Saved only after a test write; files already downloaded are not moved.
/// </summary>
public sealed class PortalFilesViewModel : ObservableObject
{
    private IShellDataSource? _source;
    private PortalFilesInfo _info = PortalFilesInfo.NotAvailable;
    private string _draft = string.Empty;
    private string _message = string.Empty;
    private bool _failed;

    public PortalFilesViewModel()
    {
        OpenCommand = new RelayCommand(() => Open(_info.Root), () => _info.Root.Length > 0);
        ApplyCommand = new RelayCommand(() => SetRoot(Draft));
        DefaultCommand = new RelayCommand(() => SetRoot(null));
        PickCommand = new RelayCommand(() => _ = PickRootAsync());
    }

    /// <summary>Set by the view: the system's folder picker; null when the student cancelled.</summary>
    public Func<Task<string?>>? PickFolder { get; set; }

    public void Attach(IShellDataSource source) => _source = source;

    public bool Available => _info.Root.Length > 0;

    public string RootLine => string.Format(Localizer.Get("Portal.Files.Root"), _info.Root);

    public string Draft
    {
        get => _draft;
        set => Set(ref _draft, value ?? string.Empty);
    }

    public bool IsDefault => _info.IsDefault;

    public ObservableCollection<PortalCourseRow> Courses { get; } = [];

    public bool HasCourses => Courses.Count > 0;

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    /// <summary>The message is a refusal (red), not a confirmation.</summary>
    public bool Failed
    {
        get => _failed;
        private set => Set(ref _failed, value);
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand ApplyCommand { get; }
    public RelayCommand DefaultCommand { get; }
    public RelayCommand PickCommand { get; }

    public void Refresh()
    {
        try { _info = _source?.PortalFiles() ?? PortalFilesInfo.NotAvailable; }
        catch (Exception) { _info = PortalFilesInfo.NotAvailable; }
        Draft = _info.Root;
        Courses.Clear();
        foreach (var course in _info.Courses) Courses.Add(new PortalCourseRow(course, this));
        OnPropertyChanged(nameof(Available));
        OnPropertyChanged(nameof(RootLine));
        OnPropertyChanged(nameof(IsDefault));
        OnPropertyChanged(nameof(HasCourses));
        OpenCommand.RaiseCanExecuteChanged();
    }

    private void Say(string? failure, string okKey)
    {
        Failed = failure is not null;
        Message = failure ?? Localizer.Get(okKey);
    }

    public void SetRoot(string? folder)
    {
        if (_source is null) return;
        var failure = _source.SetPortalFilesRoot(folder is null ? null : folder.Trim().Trim('"'));
        if (failure is null) Refresh();
        Say(failure, "Portal.Files.Saved");
    }

    public void SetCourse(string code, string? folder)
    {
        if (_source is null) return;
        var failure = _source.SetPortalCourseFolder(code, folder);
        if (failure is null) Refresh();
        Say(failure, "Portal.Files.Saved");
    }

    /// <summary>Something was dropped on the folder box: a folder is used (after the test write), a file is refused in a sentence.</summary>
    public void Dropped(string path, bool isFolder, string? course = null)
    {
        if (!isFolder)
        {
            Failed = true;
            Message = Localizer.Get("Portal.Files.NotAFolder");
            return;
        }

        if (course is null)
        {
            Draft = path;
            SetRoot(path);
        }
        else SetCourse(course, path);
    }

    private async Task PickRootAsync()
    {
        if (PickFolder is null) return;
        if (await PickFolder().ConfigureAwait(true) is { } folder) SetRoot(folder);
    }

    internal async Task PickForCourseAsync(string code)
    {
        if (PickFolder is null) return;
        if (await PickFolder().ConfigureAwait(true) is { } folder) SetCourse(code, folder);
    }

    internal void Open(string folder)
    {
        if (folder.Length > 0) _source?.OpenFolder(folder, null);
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(RootLine));
        if (HasMessage && !Failed) Message = Localizer.Get("Portal.Files.Saved");
    }
}
