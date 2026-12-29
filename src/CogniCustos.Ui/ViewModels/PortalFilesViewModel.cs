using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Where course files go, and each known course's folder (real portal check, 12-06).</summary>
public sealed record PortalFilesInfo(string Root, bool IsDefault, IReadOnlyList<PortalCourseFolder> Courses)
{
    /// <summary>The courses to read as the student gave them ("CPT316, CAT304"; 12-29); empty is every course.</summary>
    public string Only { get; init; } = string.Empty;

    /// <summary>The ones among them that no course seen so far answers to.</summary>
    public IReadOnlyList<string> OnlyUnknown { get; init; } = [];

    public static PortalFilesInfo NotAvailable { get; } = new(string.Empty, true, []);
}

public sealed record PortalCourseFolder(string Code, string Name, string Folder, bool Chosen)
{
    /// <summary>The portal reading takes this course (12-29).</summary>
    public bool Read { get; init; } = true;

    /// <summary>The portal has this course now; one it had before is listed only for the folder chosen for it.</summary>
    public bool Here { get; init; } = true;
}

/// <summary>One course the portal showed before, to be read or not (12-29).</summary>
public sealed class PortalCourseTick(PortalCourseFolder course, PortalFilesViewModel owner) : ObservableObject
{
    private PortalCourseFolder _course = course;

    public string Code => _course.Code;
    public string Name => _course.Name;

    public bool Read
    {
        get => _course.Read;
        set
        {
            if (value != _course.Read) owner.SetRead(Code, value);
        }
    }

    /// <summary>The same course as it is stored now; the box stays the same control, so a click on it ends as it began.</summary>
    internal void Show(PortalCourseFolder course)
    {
        _course = course;
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Read));
    }
}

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
        SaveOnlyCommand = new RelayCommand(() => SaveOnly(OnlyDraft));
        AllCoursesCommand = new RelayCommand(() => SaveOnly(string.Empty));
    }

    // ---------- the courses to read (the student's own request at the second check on the real portal, 12-29) ----------

    private string _onlyDraft = string.Empty;
    private string? _onlyFailure;
    private bool _onlySaid;

    /// <summary>What stands in the box: codes with commas between them. Empty is every course.</summary>
    public string OnlyDraft
    {
        get => _onlyDraft;
        set
        {
            if (Set(ref _onlyDraft, value ?? string.Empty)) SayOnly(false);
        }
    }

    public ObservableCollection<PortalCourseTick> Ticks { get; } = [];

    public bool HasTicks => Ticks.Count > 0;

    /// <summary>Some courses are chosen, so "every course" has something to do.</summary>
    public bool HasOnly => _info.Only.Length > 0;

    public RelayCommand SaveOnlyCommand { get; }
    public RelayCommand AllCoursesCommand { get; }

    private string? _foundKey;
    private IReadOnlyList<string> _found = [];

    /// <summary>Right after a sign-in: the courses are being looked up, then which there are (12-29).</summary>
    internal void SayFinding() => SayFound("Portal.Only.Finding", []);

    internal void SayFound(IReadOnlyList<string>? courses) => SayFound(courses is { Count: > 0 } ? "Portal.Only.Found" : null, courses ?? []);

    private void SayFound(string? key, IReadOnlyList<string> courses)
    {
        (_foundKey, _found) = (key, courses);
        SayOnly(false);
    }

    public string OnlyMessage => !_onlySaid ? _foundKey is { } key ? string.Format(Localizer.Get(key), string.Join(", ", _found)) : string.Empty
        : _onlyFailure ?? (HasOnly ? string.Format(Localizer.Get("Portal.Only.Saved"), _info.Only) : Localizer.Get("Portal.Only.SavedAll"));

    public bool HasOnlyMessage => OnlyMessage.Length > 0;

    private void SayOnly(bool said)
    {
        _onlySaid = said;
        OnPropertyChanged(nameof(OnlyMessage));
        OnPropertyChanged(nameof(HasOnlyMessage));
    }

    private void SaveOnly(string typed)
    {
        if (_source is null) return;
        _onlyFailure = _source.SetPortalCoursesRead(typed);
        if (_onlyFailure is null)
        {
            _onlyDraft = _info.Only; // so Refresh shows what was stored
            Refresh();
        }

        SayOnly(true);
    }

    /// <summary>A read starts: what was typed and not saved yet counts.</summary>
    internal void TakeOnly()
    {
        if (_onlyDraft.Trim() != _info.Only) SaveOnly(_onlyDraft);
        SayFound(null); // the read shows the courses itself
    }

    /// <summary>A tick set or taken away. Every course ticked is no choice at all, so a course new on the portal is read too; none ticked would read nothing.</summary>
    internal void SetRead(string code, bool read)
    {
        var here = Here;
        var wanted = here.Where(c => c.Code == code ? read : c.Read).Select(c => c.Code).Concat(_info.OnlyUnknown).ToList();
        SaveOnly(_info.OnlyUnknown.Count == 0 && wanted.Count == here.Count ? string.Empty : string.Join(", ", wanted));
    }

    private List<PortalCourseFolder> Here => _info.Courses.Where(c => c.Here).ToList();

    private void ShowOnly(string before)
    {
        var here = Here;
        if (_onlyDraft == before) _onlyDraft = _info.Only; // typed and not saved yet: it stays
        if (Ticks.Select(t => t.Code).SequenceEqual(here.Select(c => c.Code)))
            foreach (var (tick, course) in Ticks.Zip(here)) tick.Show(course);
        else
        {
            Ticks.Clear();
            foreach (var course in here) Ticks.Add(new PortalCourseTick(course, this));
        }

        OnPropertyChanged(nameof(OnlyDraft));
        OnPropertyChanged(nameof(HasOnly));
        OnPropertyChanged(nameof(HasTicks));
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
        var before = _info.Only;
        try { _info = _source?.PortalFiles() ?? PortalFilesInfo.NotAvailable; }
        catch (Exception) { _info = PortalFilesInfo.NotAvailable; }
        Draft = _info.Root;
        Courses.Clear();
        foreach (var course in _info.Courses) Courses.Add(new PortalCourseRow(course, this));
        ShowOnly(before);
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

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        if (Failed) Message = string.Empty; // "saved" is said again below
        if (_onlyFailure is null) return;
        _onlyFailure = null;
        SayOnly(false);
    }

    public void RefreshText()
    {
        OnPropertyChanged(nameof(RootLine));
        if (HasMessage && !Failed) Message = Localizer.Get("Portal.Files.Saved");
        SayOnly(_onlySaid && _onlyFailure is null);
    }
}
