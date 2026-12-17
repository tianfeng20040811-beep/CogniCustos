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

    public KnowledgeRow(KnowledgeDocumentInfo info, KnowledgeViewModel owner)
    {
        Info = info;
        _owner = owner;
        OpenCommand = new RelayCommand(() => _owner.Open(this));
        RemoveCommand = new RelayCommand(() => _owner.Remove(this));
        SelectCommand = new RelayCommand(() => _owner.Select(this));
        ReviewCommand = new RelayCommand(() => _owner.GoReview());
    }

    public KnowledgeDocumentInfo Info { get; }

    public string Name => Info.Name;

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
            return Info.Pages > 0 && Info.Origin is KnowledgeOrigin.Local or KnowledgeOrigin.Portal
                ? string.Format(Localizer.Get("Knowledge.Row.Detail"), Info.Pages, Info.Passages, added)
                : string.Format(Localizer.Get("Knowledge.Row.DetailNoPages"), Info.Passages, added);
        }
    }

    /// <summary>A reminder after the detail: the file is gone, or some pages had no text.</summary>
    public string Warning => Info.FileMissing ? Localizer.Get("Knowledge.Row.FileMissing")
        : Info.EmptyPages.Count > 0 ? string.Format(Localizer.Get("Knowledge.Row.EmptyPages"), Info.EmptyPages.Count)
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
    private string _notice = string.Empty;
    private string _error = string.Empty;
    private bool _loadFailed;

    /// <param name="open">Opens a material in the reader at a page; null on success, else why not.</param>
    public KnowledgeViewModel(IShellDataSource source, Func<KnowledgeDocumentInfo, int, Task<string?>> open, Action goReview)
    {
        _source = source;
        _open = open;
        _goReview = goReview;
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
            Error = Localizer.Get("Knowledge.LoadFailed") + " " + ex.Message;
        }

        Rows.Clear();
        foreach (var info in documents.OrderByDescending(d => d.AddedAt)) Rows.Add(new KnowledgeRow(info, this));
        var chosen = Rows.FirstOrDefault(r => r.Info.Id == keep) ?? Rows.FirstOrDefault();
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
    public void Show(string documentId, string? message)
    {
        Refresh(documentId);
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
        catch (Exception ex) { failure = ex.Message; }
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

    public void RefreshText()
    {
        var keep = Selected?.Info.Id;
        Refresh(keep);
    }
}
