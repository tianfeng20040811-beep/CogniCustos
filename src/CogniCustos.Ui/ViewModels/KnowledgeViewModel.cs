using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One material in the list: name, origin, size, when it was added, open and remove (design 06, 5.1).</summary>
public sealed class KnowledgeRow : ObservableObject
{
    private readonly KnowledgeViewModel _owner;
    private bool _armed;
    private bool _selected;
    private bool _changed;

    public KnowledgeRow(KnowledgeDocumentInfo info, KnowledgeViewModel owner)
    {
        Info = info;
        _owner = owner;
        _changed = info.FileChanged;
        OpenCommand = new RelayCommand(() => _owner.Open(this));
        RemoveCommand = new RelayCommand(() => _owner.Remove(this));
        SelectCommand = new RelayCommand(() => _owner.Select(this));
        ReviewCommand = new RelayCommand(() => _owner.GoReview());
        ReimportCommand = new RelayCommand(() => _owner.Reimport(this));
    }

    public KnowledgeDocumentInfo Info { get; }

    public string Name => Info.Name;

    /// <summary>Design 46, 2-3 R6: the row's course for the filter; empty: no course code.</summary>
    public string CourseKey => Info.Course ?? string.Empty;

    /// <summary>2-3 R6: material, textbook, review, ai or originals (a mail's, a web page's or a portal page's own text).</summary>
    public string TypeKey => Info.Textbook ? "textbook" : Info.Origin switch
    {
        KnowledgeOrigin.ReviewSheet => "review",
        KnowledgeOrigin.AiSummary => "ai",
        KnowledgeOrigin.Recording => "recording",
        KnowledgeOrigin.Mail or KnowledgeOrigin.Web or KnowledgeOrigin.PortalPage => "originals",
        _ => "material",
    };

    /// <summary>2-3 R6: own, portal, mail (a mail's text or a file that came with one) or web; null: made in the program. Design 55 split mail from web.</summary>
    public string? SourceKey => Info.Origin switch
    {
        KnowledgeOrigin.Local or KnowledgeOrigin.Legacy or KnowledgeOrigin.Recording => "own",
        KnowledgeOrigin.Portal or KnowledgeOrigin.PortalPage => "portal",   // a portal file, or a portal page's text (12-17)
        KnowledgeOrigin.Mail or KnowledgeOrigin.MailFile => "mail",
        KnowledgeOrigin.Web => "web",
        _ => null,
    };

    private bool _isShown = true;

    /// <summary>2-3 R6: the filters above the list let it through.</summary>
    public bool IsShown
    {
        get => _isShown;
        set => Set(ref _isShown, value);
    }

    public string OriginText => Localizer.Get("Knowledge.Origin." + Info.Origin switch
    {
        KnowledgeOrigin.ReviewSheet => "Review",
        var other => other.ToString(),
    });

    public string Detail
    {
        get
        {
            var added = WhenText.StampDay(Info.AddedAt, DateTime.Today);   // design 25, R11 (C11)
            var detail = Info.Origin == KnowledgeOrigin.Recording ? string.Format(Localizer.Get("Knowledge.Row.DetailMinutes"), Info.Pages, Info.Passages, added)
                : Info.Pages > 0 && Info.Origin is KnowledgeOrigin.Local or KnowledgeOrigin.Portal or KnowledgeOrigin.MailFile
                ? string.Format(Localizer.Get("Knowledge.Row.Detail"), Info.Pages, Info.Passages, added)
                : string.Format(Localizer.Get("Knowledge.Row.DetailNoPages"), Info.Passages, added);
            // design 55, R22: a file from mail kept for the models on this computer says so, since a cloud model will not use it
            return Info.Cloud ? detail : detail + " · " + Localizer.Get("Knowledge.Row.LocalOnly");
        }
    }

    /// <summary>Design 46, 2-3 R2: a look in the background found that the file holds something else now.</summary>
    public bool Changed
    {
        get => _changed;
        set
        {
            if (!Set(ref _changed, value)) return;
            OnPropertyChanged(nameof(Warning));
            OnPropertyChanged(nameof(HasWarning));
            OnPropertyChanged(nameof(CanReimport));
        }
    }

    /// <summary>Design 46, 2-3 R2, R3: 「重新导入」 on a row whose file changed, through the same read, preview and confirm.</summary>
    public bool CanReimport => Changed && !Info.FileMissing && Info.Path is { Length: > 0 };

    /// <summary>A reminder after the detail: the file is gone, the file changed (2-3 R2), or some pages had no text.</summary>
    public string Warning => Info.FileMissing ? Localizer.Get("Knowledge.Row.FileMissing")
        : Changed ? Localizer.Get("Knowledge.Row.FileChanged")
        : Info.EmptyPages.Count > 0 && Info.Origin != KnowledgeOrigin.Recording ? // minutes without speech are nothing missing
          string.Format(Localizer.Get("Knowledge.Row.EmptyPages"), Info.EmptyPages.Count)
        : string.Empty;

    public bool HasWarning => Warning.Length > 0;

    public bool CanOpen => Info.CanOpen;

    public bool CanRemove => Info.CanDelete && !_armed;

    public bool IsReview => !Info.CanDelete;

    public string RemoveTip => ReadTextClear(Info) is { } clear
        ? string.Format(Localizer.Get("Knowledge.Delete.TipRead"), clear.Section, clear.Button)
        : Localizer.Get(Info.DeletesFile ? "Knowledge.Delete.TipPortal" : Info.Path is null ? "Knowledge.Delete.TipNoFile" : "Knowledge.Delete.Tip");

    /// <summary>
    /// 12-17: removing a mail, web page or portal page that was put into the knowledge base gives its text back to what was read,
    /// which stays on this computer until it is cleared in Settings: the section and the button, by their own keys so the names match
    /// the screen. Null for every other material, and for one whose text is gone (it names no source).
    /// </summary>
    internal static (string Section, string Button)? ReadTextClear(KnowledgeDocumentInfo info) =>
        info.From is not { Length: > 0 } ? null
        : info.Origin is KnowledgeOrigin.Mail or KnowledgeOrigin.Web ? (Localizer.Get("Section.Privacy"), Localizer.Get("Privacy.ClearRead.Link"))
        : info.Origin is KnowledgeOrigin.PortalPage ? (Localizer.Get("Section.Portal"), Localizer.Get("Portal.Clear.Link"))
        : null;

    /// <summary>The first press arms; the red 「确认移除」 shows instead of the icon.</summary>
    public bool Armed
    {
        get => _armed;
        set
        {
            if (!Set(ref _armed, value)) return;
            OnPropertyChanged(nameof(CanRemove));
        }
    }

    public bool IsSelected
    {
        get => _selected;
        set => Set(ref _selected, value);
    }

    public RelayCommand OpenCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand SelectCommand { get; }
    public RelayCommand ReviewCommand { get; }
    public RelayCommand ReimportCommand { get; }
}

/// <summary>
/// The knowledge-base tab on the study page, smallest version (design 06, F2): the list newest first, open,
/// remove in two presses, the empty state and the notices. Import goes through <see cref="KnowledgeImportViewModel"/>.
/// </summary>
public sealed partial class KnowledgeViewModel : ObservableObject
{
    private readonly IShellDataSource _source;
    private readonly Func<KnowledgeDocumentInfo, int, Task<string?>> _open;
    private readonly Action _goReview;
    private readonly Action<string>? _reimport;
    private string _notice = string.Empty;
    private string _error = string.Empty;
    private bool _loadFailed;

    /// <param name="open">Opens a material in the reader at a page; null on success, else why not.</param>
    /// <param name="reimport">Design 46, 2-3 R3: opens the import dialog with this file (the shell's import, as for a new file).</param>
    public KnowledgeViewModel(IShellDataSource source, Func<KnowledgeDocumentInfo, int, Task<string?>> open, Action goReview,
        Action<string>? reimport = null)
    {
        _source = source;
        _open = open;
        _goReview = goReview;
        _reimport = reimport;
    }

    public ObservableCollection<KnowledgeRow> Rows { get; } = [];

    public int Count => Rows.Count;

    public bool HasRows => Rows.Count > 0;

    /// <summary>The empty card: nothing stored and nothing went wrong reading the list.</summary>
    public bool IsEmpty => Rows.Count == 0 && !_loadFailed;

    public string Summary => string.Format(Localizer.Get("Knowledge.Summary"), Rows.Count, Rows.Sum(r => r.Info.Passages));

    public string Notice
    {
        get => _notice;
        set
        {
            if (!Set(ref _notice, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => _notice.Length > 0;

    public string Error
    {
        get => _error;
        set
        {
            if (!Set(ref _error, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _error.Length > 0;

    public KnowledgeRow? Selected => Rows.FirstOrDefault(r => r.IsSelected);

    /// <summary>Reads the list again; keeps the selection when that material is still there, else the first.</summary>
    public void Refresh(string? select = null)
    {
        var keep = select ?? Selected?.Info.Id;
        IReadOnlyList<KnowledgeDocumentInfo> documents;
        try
        {
            documents = _source.KnowledgeDocuments();
            _loadFailed = false;
        }
        catch (Exception ex)
        {
            documents = [];
            _loadFailed = true;
            Error = Localizer.Get("Knowledge.LoadFailed") + " " + Localizer.Reason(ex);
        }

        Rows.Clear();
        foreach (var info in documents.OrderByDescending(d => d.AddedAt)) Rows.Add(new KnowledgeRow(info, this));
        RebuildFilters(); // design 46, 2-3 R6
        var chosen = Rows.FirstOrDefault(r => r.Info.Id == keep && r.IsShown) ?? Rows.FirstOrDefault(r => r.IsShown);
        if (chosen is not null) chosen.IsSelected = true;
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Selected));
        if (Selected is { } shown) ShowPreview(shown.Info.Id, null, null);
        else
        {
            _previewFor = null;
            Preview.Clear();
            OnPropertyChanged(nameof(HasPreview));
        }
    }

    internal void Select(KnowledgeRow row)
    {
        var changed = !ReferenceEquals(Selected, row);
        foreach (var other in Rows)
        {
            other.IsSelected = ReferenceEquals(other, row);
            if (!ReferenceEquals(other, row)) other.Armed = false;
        }
        OnPropertyChanged(nameof(Selected));
        // design 06, F7: the right card shows the chosen material
        if (changed || _previewFor != row.Info.Id) ShowPreview(row.Info.Id, null, null);
    }

    /// <summary>Selects a material by its id (an answer's source that has no file to open).</summary>
    /// <param name="passageId">The passage an answer cites: only its page is shown, with it marked (R29, R37).</param>
    public void Show(string documentId, string? message, int? page = null, string? passageId = null)
    {
        Refresh(documentId);
        if (Selected?.Info.Id == documentId && (page is not null || passageId is not null)) ShowPassage(documentId, page, passageId);
        if (message is not null) Notice = message;
    }

    internal async void Open(KnowledgeRow row)
    {
        Select(row);
        if (await _open(row.Info, 1) is { } failure) Error = failure;
    }

    /// <summary>Two presses (R34): the first arms the row, the second removes it in one transaction.</summary>
    internal void Remove(KnowledgeRow row)
    {
        if (!row.Info.CanDelete) return;
        if (!row.Armed)
        {
            foreach (var other in Rows) other.Armed = ReferenceEquals(other, row);
            Select(row);
            row.Armed = true;
            return;
        }

        Notice = string.Empty;
        Error = string.Empty;
        string? failure;
        try { failure = _source.KnowledgeDelete(row.Info.Id); }
        catch (Exception ex) { failure = Localizer.Reason(ex); }
        if (failure is not null)
        {
            row.Armed = false;
            Error = Localizer.Get("Knowledge.Delete.Failed") + " " + failure;
            return;
        }

        var index = Rows.IndexOf(row);
        var next = Rows.Where(r => !ReferenceEquals(r, row)).Skip(Math.Max(0, index - 0)).FirstOrDefault()?.Info.Id
                   ?? Rows.Where(r => !ReferenceEquals(r, row)).LastOrDefault()?.Info.Id;
        Refresh(next);
        Notice = KnowledgeRow.ReadTextClear(row.Info) is { } clear
            ? string.Format(Localizer.Get("Knowledge.DeletedRead"), row.Info.Name, clear.Section, clear.Button)
            : string.Format(Localizer.Get("Knowledge.Deleted"), row.Info.Name);
    }

    internal void GoReview() => _goReview();

    /// <summary>Design 46, 2-3 R3: the file is read again with a preview; the old passages stay until the student confirms.</summary>
    internal void Reimport(KnowledgeRow row)
    {
        Select(row);
        if (row.CanReimport && row.Info.Path is { } path) _reimport?.Invoke(path);
    }

    private int _looking;

    /// <summary>
    /// Design 46, 2-3 R2: when the page opens, the files are looked at in the background and a row whose file changed says so.
    /// One look at a time; a look that fails changes nothing on screen.
    /// </summary>
    public async Task LookAtFilesAsync()
    {
        if (Interlocked.Exchange(ref _looking, 1) == 1) return;
        try
        {
            IReadOnlyList<string> changed;
            try { changed = await _source.KnowledgeChangedFilesAsync(); }
            catch (Exception) { return; }
            var ids = changed.ToHashSet(StringComparer.Ordinal);
            foreach (var row in Rows) row.Changed = ids.Contains(row.Info.Id);
        }
        finally { Interlocked.Exchange(ref _looking, 0); }
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid()
    {
        Notice = string.Empty;
        Error = string.Empty;
    }

    public void RefreshText()
    {
        var keep = Selected?.Info.Id;
        Refresh(keep);
    }
}
