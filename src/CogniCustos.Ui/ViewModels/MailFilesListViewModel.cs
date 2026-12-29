using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55, section 2 and R4: 「邮件里的文件（5）」 — every file taken out of mail, one row per content, newest first (largest
/// first when it was opened to clean up), filtered by course and found by name. 「全部另存为…」 copies the files shown into one
/// folder (R21: a name already there gets "(2)"). The rows are the same as under a mail, with the mail they came in and
/// 「删掉」 under the three dots.
/// </summary>
public sealed class MailFilesListViewModel : ObservableObject
{
    private const string All = "";
    private const string NoCourse = "\u0000none";
    private const string Newest = "newest";
    private const string Largest = "largest";

    private readonly IShellDataSource _source;
    private IReadOnlyList<MailFileListedInfo> _all = [];
    private bool _isOpen;
    private bool _rebuilding;
    private string _query = string.Empty;
    private string _course = All;
    private string _sort = Newest;
    private bool _unreadable;
    private long? _highlight;

    public MailFilesListViewModel(IShellDataSource source, IMailFileHost host)
    {
        _source = source;
        Files = new MailFilesViewModel(source, host, isList: true) { Reloading = (keep, note) => Reload(keep, note) };
        CloseCommand = new RelayCommand(Close);
        ClearFiltersCommand = new RelayCommand(ClearFilters);
    }

    /// <summary>The rows, as under a mail.</summary>
    public MailFilesViewModel Files { get; }

    /// <summary>The files were read again (one removed, one taken, the list closed): the counts elsewhere follow.</summary>
    public event Action? Changed;

    public bool IsOpen
    {
        get => _isOpen;
        private set => Set(ref _isOpen, value);
    }

    /// <summary>M18: 「邮件里的文件（5）」, all of them whatever the filters show.</summary>
    public string Title => string.Format(Localizer.Get("MailFiles.List.Title"), _all.Count);

    /// <summary>
    /// How many there are and what they hold, so the student sees what cleaning up would free (R4). "Files: 1 · 2 MB" reads right
    /// for one too (doc 25, R9), so there is no separate key for it.
    /// </summary>
    public string SizeLine => string.Format(Localizer.Get("MailFiles.List.Size"), _all.Count, MailFileWords.Size(_all.Sum(f => f.File.Bytes)));

    /// <summary>Found by name: the words typed, each somewhere in the name, case ignored.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (!Set(ref _query, value ?? string.Empty)) return;
            Apply();
        }
    }

    public string QueryHint => Localizer.Get("MailFiles.List.Find");

    public ObservableCollection<KnowledgeFilterOption> CourseOptions { get; } = [];

    public KnowledgeFilterOption? CourseFilter
    {
        get => CourseOptions.FirstOrDefault(o => o.Key == _course);
        set
        {
            // a list being rebuilt sets the box to nothing for a moment: that is not the student choosing "all"
            if (_rebuilding || value is null || value.Key == _course) return;
            _course = value.Key;
            Apply();
        }
    }

    /// <summary>The course filter shows when the files come from more than one course (or some from none).</summary>
    public bool ShowsCourses => CourseOptions.Count > 2;

    public ObservableCollection<KnowledgeFilterOption> SortOptions { get; } = [];

    public KnowledgeFilterOption? Sort
    {
        get => SortOptions.FirstOrDefault(o => o.Key == _sort);
        set
        {
            if (_rebuilding || value is null || value.Key == _sort) return;
            _sort = value.Key;
            Apply();
        }
    }

    public bool IsFiltered => _query.Trim().Length > 0 || _course != All;

    public int ShownCount => Files.Rows.Count;

    public string FilterCountText => string.Format(Localizer.Get("MailFiles.List.Shown"), ShownCount, _all.Count);

    public bool NoneMatch => IsFiltered && ShownCount == 0;

    public string NoneMatchText => Localizer.Get("MailFiles.List.NoneMatch");

    public string ClearFiltersText => Localizer.Get("Knowledge.Filter.Clear");

    /// <summary>Nothing taken out of mail any more (all removed, or cleared).</summary>
    public bool IsEmpty => _all.Count == 0;

    public string EmptyText => Localizer.Get(_unreadable ? "MailFiles.List.Unreadable" : "MailFiles.List.Empty");

    /// <summary>R21: 「全部另存为…」 copies the files shown that are on this computer.</summary>
    public int SaveAllCount => Files.Rows.Count(r => r.IsTaken);

    public bool CanSaveAll => SaveAllCount > 0;

    /// <summary>Fable 12-17 ③: the number is on the button, like 「都加（2）」 — 「全部另存为…（24）」; it counts what the filters show, so
    /// saving asks nothing more.</summary>
    public string SaveAllText => string.Format(Localizer.Get("MailFiles.SaveAll.Count"), SaveAllCount);

    /// <summary>The folder picker's title, without the number.</summary>
    public string SaveAllTitle => Localizer.Get("MailFiles.SaveAll");

    public string CloseText => Localizer.Get("MailFiles.List.Close");

    public RelayCommand CloseCommand { get; }

    public RelayCommand ClearFiltersCommand { get; }

    /// <summary>
    /// Opens the list read afresh. <paramref name="bySize"/>: largest first, to clean up (R4, from the mail settings);
    /// <paramref name="highlight"/>: the file a search led to (R24), marked and scrolled to, the filters cleared so it shows.
    /// </summary>
    /// <returns>False when <paramref name="highlight"/> is not among the files any more.</returns>
    public bool Open(bool bySize = false, long? highlight = null)
    {
        // checklist 53, row 17 (review 12-23): the list opens as it was left; to clean up, or to show one file, it starts afresh
        if (bySize || highlight is not null)
        {
            _query = string.Empty;
            _course = All;
            _sort = bySize ? Largest : Newest;
        }

        _highlight = highlight;
        Files.Say(null);
        IsOpen = true;
        OnPropertyChanged(nameof(Query));
        Reload();
        return highlight is null || Files.Rows.Any(r => r.File.Id == highlight);
    }

    public void Close()
    {
        if (!_isOpen) return;
        IsOpen = false;
        _highlight = null;
        Files.Say(null);
        Files.ShowRows([]);
        Changed?.Invoke();
    }

    /// <summary>The subject of the mail a row came in, for the layer that shows a text file.</summary>
    internal string? SubjectOf(long fileId) => _all.FirstOrDefault(f => f.File.Id == fileId)?.Subject is { Length: > 0 } subject ? subject : null;

    /// <summary>Reads the files again (a row was removed, a file went missing, R28); a row's own line stays with it.</summary>
    internal void Reload(long? keepNoteOf = null, Func<string>? note = null)
    {
        try
        {
            _all = _source.MailFilesListed();
            _unreadable = false;
        }
        catch (Exception)
        {
            _all = []; // a store that cannot be read shows an empty list, never a broken one, and says so instead of "none kept"
            _unreadable = true;
        }

        Rebuild();
        Apply(keepNoteOf, note);
        Changed?.Invoke();
    }

    public void ClearFilters()
    {
        _query = string.Empty;
        _course = All;
        OnPropertyChanged(nameof(Query));
        Apply();
    }

    /// <summary>R21: copies every file shown into <paramref name="folder"/>; a name already there, or twice in the batch, gets "(2)".</summary>
    public void SaveAllTo(string folder)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var saved = 0;
        var failed = new List<string>();
        string? first = null;
        foreach (var row in Files.Rows.Where(r => r.IsTaken).ToList())
        {
            var destination = MailFileWords.FreeName(folder, row.Name, used);
            string? problem;
            try
            {
                problem = _source.SaveMailFile(row.File.Id, destination);
            }
            catch (Exception)
            {
                problem = Localizer.Get("MailFiles.SaveFailed");
            }

            if (problem is null)
            {
                saved++;
                first ??= destination;
            }
            else
            {
                failed.Add(row.Name);
                row.SetNote(MailFileWords.Follow(problem));
            }
        }

        if (saved == 0 && failed.Count == 0) return;
        // the line follows the language; with nothing saved it says only that, and why is on each row; Fable 12-17 ③: the files
        // not saved are named
        Files.Say(saved == 0
            ? () => Localizer.Get("MailFiles.SavedAll.None")
            : () => string.Format(Localizer.Get("MailFiles.SavedAll"), saved, folder)
                    + (failed.Count > 0
                        ? (Localizer.Current == Localizer.Chinese ? string.Empty : " ") + string.Format(Localizer.Get("MailFiles.SavedAll.Failed"), NamesOf(failed))
                        : string.Empty),
            first);
    }

    /// <summary>The names, five at most and how many more, so the line stays short.</summary>
    private static string NamesOf(IReadOnlyList<string> names)
    {
        var shown = string.Join(Localizer.Current == Localizer.Chinese ? "、" : ", ", names.Take(5));
        return names.Count <= 5 ? shown : string.Format(Localizer.Get("MailFiles.SavedAll.More"), shown, names.Count - 5);
    }

    /// <summary>The choices the files have now; a chosen course no longer there falls back to all.</summary>
    private void Rebuild()
    {
        _rebuilding = true;
        try
        {
            CourseOptions.Clear();
            CourseOptions.Add(new KnowledgeFilterOption(All, Localizer.Get("Knowledge.Filter.Course.All")));
            foreach (var key in _all.Select(f => f.Course is { Length: > 0 } c ? c : NoCourse).Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(k => k == NoCourse ? 1 : 0).ThenBy(k => k, StringComparer.OrdinalIgnoreCase))
                CourseOptions.Add(new KnowledgeFilterOption(key, key == NoCourse ? Localizer.Get("Knowledge.Filter.Course.None") : key));
            if (CourseOptions.All(o => o.Key != _course)) _course = All;

            SortOptions.Clear();
            SortOptions.Add(new KnowledgeFilterOption(Newest, Localizer.Get("MailFiles.List.Sort.Newest")));
            SortOptions.Add(new KnowledgeFilterOption(Largest, Localizer.Get("MailFiles.List.Sort.Largest")));
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private bool Passes(MailFileListedInfo f)
    {
        if (_course != All && !(_course == NoCourse ? f.Course is not { Length: > 0 } : string.Equals(f.Course, _course, StringComparison.OrdinalIgnoreCase)))
            return false;
        var words = _query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.All(w => f.File.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    private void Apply(long? keepNoteOf = null, Func<string>? note = null)
    {
        // newest: by the day the mail was sent (a mail no longer kept goes last), the mail taken out last first when that ties, and
        // the files of one mail in their order in the mail (ids follow it; 12-17 window pass: they showed backwards)
        var lastOfMail = _all.GroupBy(f => f.File.MailKey, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Max(f => f.File.Id), StringComparer.Ordinal);
        var shown = _sort == Largest
            ? _all.Where(Passes).OrderByDescending(f => f.File.Bytes).ThenByDescending(f => f.Sent ?? DateTime.MinValue)
                .ThenByDescending(f => lastOfMail[f.File.MailKey]).ThenBy(f => f.File.Id)
            : _all.Where(Passes).OrderByDescending(f => f.Sent ?? DateTime.MinValue).ThenByDescending(f => lastOfMail[f.File.MailKey])
                .ThenBy(f => f.File.Id);
        Files.ShowRows(shown.Select(f => (f.File, (string?)MailLineOf(f), OthersLineOf(f))).ToList(), keepNoteOf, note, _highlight,
            _all.Where(f => f.InKnowledge).Select(f => f.File.Id).ToHashSet());
        foreach (var name in new[]
                 {
                     nameof(Title), nameof(SizeLine), nameof(CourseFilter), nameof(ShowsCourses), nameof(Sort), nameof(IsFiltered),
                     nameof(ShownCount), nameof(FilterCountText), nameof(NoneMatch), nameof(IsEmpty), nameof(EmptyText), nameof(CanSaveAll), nameof(SaveAllCount),
                     nameof(SaveAllText),
                 })
            OnPropertyChanged(name);
    }

    /// <summary>"ABC101 Midterm Exam · ABC101 Lecturer · 12月16日": the mail it came in.</summary>
    private static string MailLineOf(MailFileListedInfo f)
    {
        var parts = new List<string>();
        if (f.Subject.Trim() is { Length: > 0 } subject) parts.Add(subject);
        if (f.Sender.Trim() is { Length: > 0 } sender) parts.Add(sender);
        if (f.Sent is { } sent) parts.Add(WhenText.Date(sent));
        return string.Join(" · ", parts);
    }

    /// <summary>
    /// How many other mails carry the same file (R10), said on a line of its own: at the end of the mail line it was the first thing
    /// the ellipsis took, and wrapped it left 「它」 alone on a line (12-17 window passes).
    /// </summary>
    private static string? OthersLineOf(MailFileListedInfo f) => f.Mails > 1
        ? string.Format(Localizer.Get(f.Mails == 2 ? "MailFiles.List.OtherMails.One" : "MailFiles.List.OtherMails"), f.Mails - 1)
        : null;

    public void RefreshText()
    {
        // the fixed words follow the language while the list is closed too: opening it again rebuilds the rows and the choices,
        // not these (12-17 window pass: 「按名字找」 and 「全部另存为…」 stayed Chinese in the English list)
        foreach (var name in new[] { nameof(QueryHint), nameof(NoneMatchText), nameof(ClearFiltersText), nameof(EmptyText), nameof(SaveAllText), nameof(CloseText) })
            OnPropertyChanged(name);
        if (!_isOpen)
        {
            // so do the words under the rows: switched to Chinese while the list was closed, the notice's 「打开文件夹」 stayed English
            // (12-17 window pass of the 55-5 follow-ups)
            Files.RefreshText();
            return;
        }

        Rebuild();
        Apply();
        Files.RefreshText();
    }
}
