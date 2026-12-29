using System.Collections.ObjectModel;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 55, R20: where the window shows a file of a mail. The shell is the one that knows its pages and layers.</summary>
public interface IMailFileHost
{
    /// <summary>PDF, Word, PowerPoint: the reader. It is a page, so the layers over it go first.</summary>
    void OpenMailFileInReader(MailFileInfo file);

    /// <summary>A picture, large, over everything. False when it cannot be shown.</summary>
    bool OpenMailPicture(string path);

    /// <summary>The words of a text, calendar or mail file, in the layer that shows a mail's text.</summary>
    void OpenMailFileText(MailFileInfo file, MailFileText text);

    /// <summary>
    /// R22: 「收进知识库」 — the import dialog with this file, over whatever is open; nothing changes page. <paramref name="added"/>
    /// gets what was added, when it was.
    /// </summary>
    void AddMailFileToKnowledge(MailFileInfo file, Action<KnowledgeImportResult> added);

    /// <summary>
    /// R17: 「认日程」 — the chat gets these files' dated items, as if their words were pasted there with "add what is in it"; the
    /// layers over the chat close.
    /// </summary>
    void FindDatesInMailFiles(IReadOnlyList<MailFileInfo> files);

    /// <summary>The knowledge base with this material chosen; the layers over it close.</summary>
    void ShowInKnowledge(string documentId);
}

/// <summary>
/// Design 55: the files of one mail, one row each — in the dialog of a pending mail, in the mail's text, under a row of the
/// mails one read found and, from step 5, in the list of files from mail. A row says what the file is; what the student can do with it depends on whether it is on
/// this computer (打开, 另存为…, 在文件夹里看), still in the mail (取出) or was not taken (why, and no button: R6).
/// </summary>
public sealed class MailFilesViewModel : ObservableObject
{
    private string? _mailKey;
    private Func<string>? _notice;
    private string? _noticeFile;
    private string? _noticeDocument;

    public MailFilesViewModel(IShellDataSource source, IMailFileHost host, bool isList = false)
    {
        Source = source;
        Host = host;
        IsList = isList;
        OpenNoticeFolderCommand = new RelayCommand(OpenNoticeFolder, () => _noticeFile is not null);
        GoToKnowledgeCommand = new RelayCommand(() => { if (_noticeDocument is { } id) Host.ShowInKnowledge(id); }, () => _noticeDocument is not null);
    }

    /// <summary>The rows of the "Files from mail" list (step 5): each says which mail it came in, and 「删掉」 is under the three dots.</summary>
    public bool IsList { get; }

    /// <summary>In the list, reading the rows again goes through the list (its filters and order); the row and its line to keep.</summary>
    internal Action<long?, Func<string>?>? Reloading { get; set; }

    internal IShellDataSource Source { get; }

    internal IMailFileHost Host { get; }

    /// <summary>The mail these rows belong to; null when none is loaded.</summary>
    public string? MailKey => _mailKey;

    /// <summary>Design 61: under an answer, only these files of the mail, until the student asks for the rest; null for all.</summary>
    internal IReadOnlySet<long>? Only { get; set; }

    /// <summary>Design 61, R4: under an answer about what the file says, 「收进知识库」 is on the row itself.</summary>
    internal bool AddShown { get; set; }

    public ObservableCollection<MailFileRowViewModel> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    /// <summary>R26: the mail's cloud-drive links, after its files; never in the list of files from mail (ruling ㊲).</summary>
    public ObservableCollection<MailCloudLinkRowViewModel> Links { get; } = [];

    public bool HasLinks => Links.Count > 0;

    /// <summary>The section shows when the mail has files, cloud-drive links or both.</summary>
    public bool HasAny => HasRows || HasLinks;

    /// <summary>M1: 「附件（2）」; with links 「附件（2）· 网盘链接（1）」, links alone 「网盘链接（1）」 (ruling ㊲).</summary>
    public string Heading => (Rows.Count, Links.Count) switch
    {
        (_, 0) => string.Format(Localizer.Get("MailFiles.Heading"), Rows.Count),
        (0, var links) => string.Format(Localizer.Get("MailFiles.Cloud.Heading"), links),
        var (files, links) => string.Format(Localizer.Get("MailFiles.Heading.Both"), files, links),
    };

    /// <summary>The names, for the head of the part while it is folded (design 54): the files', then the links'.</summary>
    public string Summary => string.Join(Localizer.Current.StartsWith("zh", StringComparison.Ordinal) ? "、" : ", ",
        Rows.Select(r => r.Name).Concat(Links.Select(l => l.Name)));

    /// <summary>The last thing a save said (M4), under the rows; it follows a language switch.</summary>
    public string Notice => _notice?.Invoke() ?? string.Empty;

    public bool HasNotice => _notice is not null;

    /// <summary>M4 comes with 「打开文件夹」.</summary>
    public bool HasNoticeFolder => _noticeFile is not null;

    public string OpenFolderText => Localizer.Get("MailFiles.OpenFolder");

    public RelayCommand OpenNoticeFolderCommand { get; }

    /// <summary>R22: after 「收进知识库」 the line under the rows leads there.</summary>
    public bool HasNoticeKnowledge => _noticeDocument is not null;

    public string GoToKnowledgeText => Localizer.Get("MailFiles.GoToKnowledge");

    public RelayCommand GoToKnowledgeCommand { get; }

    /// <summary>Something new appeared at the end of the part or under a row (M4, M17): the view scrolls it into sight. Null: the notice.</summary>
    public event Action<MailFileRowViewModel?>? Reveal;

    internal void RevealRow(MailFileRowViewModel? row) => Reveal?.Invoke(row);

    /// <summary>A link's question opened under its row (R26): the view scrolls it into sight and gives the focus to 「先不开」.</summary>
    public event Action<MailCloudLinkRowViewModel>? RevealedLink;

    internal void RevealLink(MailCloudLinkRowViewModel row) => RevealedLink?.Invoke(row);

    /// <summary>The student trusted a site in one row's question: the section's other links to it open at once too (design 26, R18).</summary>
    internal void Trusted(string host)
    {
        foreach (var link in Links.Where(l => string.Equals(l.Link.Host, host, StringComparison.OrdinalIgnoreCase)))
            link.Trust();
    }

    /// <summary>Shows the files of this mail; null empties the section.</summary>
    public void Load(string? mailKey)
    {
        _mailKey = mailKey;
        Say(null);
        Reload();
    }

    /// <summary>Reads the rows again (a file the student deleted is listed again, R28); a row's own line stays with it.</summary>
    internal void Reload(long? keepNoteOf = null, Func<string>? note = null)
    {
        if (Reloading is { } list)
        {
            list(keepNoteOf, note);
            return;
        }

        IReadOnlyList<MailFileInfo> files;
        try
        {
            files = _mailKey is { Length: > 0 } key ? Source.MailFilesOf(key) : [];
        }
        catch
        {
            files = []; // a store that cannot be read shows no section, never a broken dialog
        }

        // design 55, R26: the mail's cloud-drive links, after its files (the list of files from mail has none: it returned above)
        IReadOnlyList<MailCloudLinkInfo> links;
        try
        {
            links = _mailKey is { Length: > 0 } mail ? Source.MailCloudLinksOf(mail) : [];
        }
        catch
        {
            links = [];
        }

        // design 61: under an answer, only the files the sentence named (no links) until the student asks for the rest
        if (Only is { } only)
        {
            files = files.Where(f => only.Contains(f.Id)).ToList();
            links = [];
        }

        // design 61, R4: a row with 「收进知识库」 on it says so once the file is in the knowledge base
        IReadOnlySet<long>? added = null;
        try
        {
            added = AddShown && _mailKey is { Length: > 0 } of ? Source.MailFilesInKnowledge(of) : null;
        }
        catch
        {
            // not known: the row keeps its button
        }

        ShowLinks(links);
        ShowRows(files.Select(f => (f, (string?)null, (string?)null)), keepNoteOf, note, inKnowledge: added);
    }

    /// <summary>
    /// The links in their order. The same addresses as shown keep their rows, so a reload after a file was taken or saved does not
    /// close a link's question or lose its line.
    /// </summary>
    private void ShowLinks(IReadOnlyList<MailCloudLinkInfo> links)
    {
        if (links.Select(l => l.Url).SequenceEqual(Links.Select(r => r.Link.Url), StringComparer.Ordinal))
        {
            for (var i = 0; i < links.Count; i++) Links[i].Update(links[i]);
            return;
        }

        Links.Clear();
        foreach (var link in links) Links.Add(new MailCloudLinkRowViewModel(this, link));
    }

    /// <summary>
    /// These rows, in this order; the row <paramref name="keepNoteOf"/> keeps its line, the row <paramref name="highlight"/> is marked;
    /// the rows in <paramref name="inKnowledge"/> are copies a material in the knowledge base was read from.
    /// </summary>
    internal void ShowRows(IEnumerable<(MailFileInfo File, string? MailLine, string? OthersLine)> files, long? keepNoteOf = null, Func<string>? note = null,
        long? highlight = null, IReadOnlySet<long>? inKnowledge = null)
    {
        Rows.Clear();
        foreach (var (file, mailLine, othersLine) in files)
        {
            var row = new MailFileRowViewModel(this, file, mailLine, othersLine)
            {
                IsHighlighted = file.Id == highlight, InKnowledge = inKnowledge?.Contains(file.Id) == true,
            };
            if (file.Id == keepNoteOf && note is not null) row.SetNote(note);
            Rows.Add(row);
        }

        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HasLinks));
        OnPropertyChanged(nameof(HasAny));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(Summary));
        if (Rows.FirstOrDefault(r => r.IsHighlighted) is { } marked) RevealRow(marked);
    }

    /// <summary>A line under the rows; with a file, 「打开文件夹」 shows it in its folder; with a material, 「去知识库」 goes there.</summary>
    internal void Say(Func<string>? text, string? file = null, string? document = null)
    {
        _notice = text;
        _noticeFile = text is null ? null : file;
        _noticeDocument = text is null ? null : document;
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(HasNotice));
        OnPropertyChanged(nameof(HasNoticeFolder));
        OnPropertyChanged(nameof(HasNoticeKnowledge));
        OpenNoticeFolderCommand.RaiseCanExecuteChanged();
        GoToKnowledgeCommand.RaiseCanExecuteChanged();
        if (text is not null) RevealRow(null);
    }

    private void OpenNoticeFolder()
    {
        if (_noticeFile is not { } file) return;
        Source.OpenFolder(Path.GetDirectoryName(file) ?? file, file);
    }

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Heading), nameof(Summary), nameof(Notice), nameof(OpenFolderText), nameof(GoToKnowledgeText) })
            OnPropertyChanged(name);
        foreach (var row in Rows) row.RefreshText();
        foreach (var link in Links) link.RefreshText();
    }
}

/// <summary>One file of a mail in the files section.</summary>
public sealed class MailFileRowViewModel : ObservableObject
{
    // the glyphs of Styles/Tokens.axaml (Segoe Fluent Icons), by kind
    private const string GlyphDoc = "\uE8A5", GlyphPicture = "\uE91B", GlyphCalendar = "\uE787", GlyphMail = "\uE715", GlyphFile = "\uE723";

    /// <summary>What the reader opens (DocumentOpener); a Word file of another kind (.odt, .rtf) asks first and opens outside (M17).</summary>
    private static readonly string[] ReaderKinds = [".pdf", ".doc", ".docx", ".ppt", ".pptx"];

    /// <summary>What the knowledge base reads (MaterialReader): 「收进知识库」 is offered for these only.</summary>
    private static readonly string[] KnowledgeKinds = [".pdf", ".ppt", ".pptx", ".doc", ".docx", ".txt", ".md"];

    private readonly MailFilesViewModel _owner;
    private MailFileInfo _file;
    private bool _busy, _asking, _askingRemove, _highlighted;
    private Func<string>? _note;

    internal MailFileRowViewModel(MailFilesViewModel owner, MailFileInfo file, string? mailLine = null, string? othersLine = null)
    {
        _owner = owner;
        _file = file;
        MailLine = mailLine ?? string.Empty;
        OthersLine = othersLine ?? string.Empty;
        OpenCommand = new RelayCommand(Open, () => IsTaken && !_busy);
        TakeCommand = new RelayCommand(Take, () => IsListed && !_busy);
        ShowInFolderCommand = new RelayCommand(ShowInFolder, () => IsTaken);
        OpenOutsideCommand = new RelayCommand(OpenOutside, () => _asking);
        CancelOutsideCommand = new RelayCommand(() => Asking = false);
        AddToKnowledgeCommand = new RelayCommand(AddToKnowledge, () => CanAddToKnowledge);
        FindDatesCommand = new RelayCommand(FindDates, () => CanFindDates);
        RemoveCommand = new RelayCommand(() => { Asking = false; AskingRemove = true; }, () => ShowsRemove);
        ConfirmRemoveCommand = new RelayCommand(Remove, () => _askingRemove);
        CancelRemoveCommand = new RelayCommand(() => AskingRemove = false);
    }

    /// <summary>In the list: which mail it came in (subject · sender · date).</summary>
    public string MailLine { get; }

    public bool HasMailLine => MailLine.Length > 0;

    /// <summary>In the list, on a line of its own so the ellipsis never takes it: how many other mails carry the same file (R10).</summary>
    public string OthersLine { get; }

    public bool HasOthersLine => OthersLine.Length > 0;

    public bool HasListLines => HasMailLine || HasOthersLine;

    /// <summary>A material in the knowledge base was read from this copy: deleting it leaves the text there, but not the original.</summary>
    internal bool InKnowledge { get; init; }

    /// <summary>The row a search led to (R24), marked until the list is read again.</summary>
    public bool IsHighlighted
    {
        get => _highlighted;
        set => Set(ref _highlighted, value);
    }

    /// <summary>R22: a file the knowledge base can read, on this computer.</summary>
    public bool CanAddToKnowledge => IsTaken && KnowledgeKinds.Contains(Path.GetExtension(_file.Name).ToLowerInvariant());

    /// <summary>Design 61, R4: 「收进知识库」 on the row, not under the three dots.</summary>
    public bool ShowsAddOnRow => _owner.AddShown && CanAddToKnowledge && !InKnowledge;

    /// <summary>R4: in place of that button once the knowledge base has the file.</summary>
    public bool ShowsAddedOnRow => _owner.AddShown && InKnowledge;

    public string AddedText => Localizer.Get("MailFiles.InKnowledge");

    public bool ShowsAddInMenu => CanAddToKnowledge && !_owner.AddShown;

    /// <summary>R17: a file on this computer whose words (or picture) the program reads for dates.</summary>
    public bool CanFindDates => IsTaken && FindsDates(_file);

    /// <summary>R17: what 「认日程」 reads: R16's kinds (PDF, docx, txt, md), an invitation, a mail and a picture.</summary>
    internal static bool FindsDates(MailFileInfo file) =>
        file.Kind is MailFileRowKind.Pdf or MailFileRowKind.Text or MailFileRowKind.Calendar or MailFileRowKind.Mail or MailFileRowKind.Picture
        || Path.GetExtension(file.Name).Equals(".docx", StringComparison.OrdinalIgnoreCase);

    /// <summary>R4: in the list only, where the student cleans up.</summary>
    public bool ShowsRemove => _owner.IsList && IsTaken;

    /// <summary>「删掉」 asks once in the row: the copy here goes, the mail keeps the file.</summary>
    public bool AskingRemove
    {
        get => _askingRemove;
        private set
        {
            if (!Set(ref _askingRemove, value)) return;
            ConfirmRemoveCommand.RaiseCanExecuteChanged();
            if (value) _owner.RevealRow(this);
        }
    }

    public string AddToKnowledgeText => Localizer.Get("MailFiles.AddToKnowledge");

    public string FindDatesText => Localizer.Get("MailFiles.FindDates");

    public string RemoveText => Localizer.Get("MailFiles.Remove");

    public string RemoveAskText => Localizer.Get(InKnowledge ? "MailFiles.Remove.Ask.Knowledge" : "MailFiles.Remove.Ask");

    public RelayCommand AddToKnowledgeCommand { get; }

    public RelayCommand FindDatesCommand { get; }

    public RelayCommand RemoveCommand { get; }

    public RelayCommand ConfirmRemoveCommand { get; }

    public RelayCommand CancelRemoveCommand { get; }

    public MailFileInfo File => _file;

    public string Name => _file.Name;

    public string Glyph => _file.Kind switch
    {
        MailFileRowKind.Pdf or MailFileRowKind.Word or MailFileRowKind.Slides or MailFileRowKind.Sheet or MailFileRowKind.Text => GlyphDoc,
        MailFileRowKind.Picture => GlyphPicture,
        MailFileRowKind.Calendar => GlyphCalendar,
        MailFileRowKind.Mail => GlyphMail,
        _ => GlyphFile,
    };

    public bool IsTaken => _file.State == MailFileRowState.Taken;

    public bool IsListed => _file.State == MailFileRowState.Listed;

    /// <summary>"PDF · 412 KB" for a file on this computer; M3 for one still in the mail; while it is being taken, that.</summary>
    public string KindLine => _busy ? Localizer.Get("MailFiles.Taking")
        : IsTaken ? KindOf(_file) + " · " + MailFileWords.Size(_file.Bytes)
        : IsListed ? string.Format(Localizer.Get("MailFiles.StillInMail"), MailFileWords.Size(_file.Bytes))
        : string.Empty;

    public bool HasKindLine => KindLine.Length > 0;

    /// <summary>Why it was not taken (R6, R7), or what a press came to.</summary>
    public string Note => _note?.Invoke() ?? (_file.State is MailFileRowState.Refused or MailFileRowState.Gone ? MailFileWords.Reason(_file) : string.Empty);

    public bool HasNote => Note.Length > 0;

    public bool ShowsOpen => IsTaken;

    public bool ShowsTake => IsListed;

    public bool IsBusy
    {
        get => _busy;
        private set
        {
            if (!Set(ref _busy, value)) return;
            OnPropertyChanged(nameof(KindLine));
            OnPropertyChanged(nameof(HasKindLine));
            TakeCommand.RaiseCanExecuteChanged();
            OpenCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>R20, M17: a kind this app cannot show asks once, in the row, before it goes to the computer's program.</summary>
    public bool Asking
    {
        get => _asking;
        private set
        {
            if (!Set(ref _asking, value)) return;
            OpenOutsideCommand.RaiseCanExecuteChanged();
            if (value)
            {
                AskingRemove = false;
                _owner.RevealRow(this);
            }
        }
    }

    public string AskText => Localizer.Get("MailFiles.AskOutside");

    public string OpenText => Localizer.Get("MailFiles.Open");

    public string SaveAsText => Localizer.Get("MailFiles.SaveAs");

    public string TakeText => Localizer.Get("MailFiles.Take");

    public string ShowInFolderText => Localizer.Get("MailFiles.ShowInFolder");

    public string MoreText => Localizer.Get("MailFiles.More");

    public string CancelText => Localizer.Get("Dialog.Cancel");

    /// <summary>M17's other answer (Fable 12-17 on step 4): 「打开」 or 「先不开」.</summary>
    public string NotNowText => Localizer.Get("MailFiles.NotNow");

    public RelayCommand OpenCommand { get; }

    public RelayCommand TakeCommand { get; }

    public RelayCommand ShowInFolderCommand { get; }

    public RelayCommand OpenOutsideCommand { get; }

    public RelayCommand CancelOutsideCommand { get; }

    internal void SetNote(Func<string>? note)
    {
        _note = note;
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
    }

    /// <summary>R20: each kind where it can be read; Excel, zip and the like only after M17.</summary>
    private void Open()
    {
        if (!Here()) return;
        SetNote(null);
        switch (_file.Kind)
        {
            case MailFileRowKind.Pdf or MailFileRowKind.Word or MailFileRowKind.Slides
                when ReaderKinds.Contains(Path.GetExtension(_file.Name).ToLowerInvariant()):
                _owner.Host.OpenMailFileInReader(_file);
                break;
            case MailFileRowKind.Picture:
                if (!_owner.Host.OpenMailPicture(_file.Path!)) Asking = true; // a picture this app cannot draw still opens outside, once asked
                break;
            case MailFileRowKind.Text or MailFileRowKind.Calendar or MailFileRowKind.Mail:
                MailFileText? text;
                try
                {
                    text = _owner.Source.MailFileTextOf(_file.Id);
                }
                catch
                {
                    text = null;
                }

                if (text is null) SetNote(() => Localizer.Get("MailFiles.CannotRead"));
                else _owner.Host.OpenMailFileText(_file, text);
                break;
            default:
                Asking = true;
                break;
        }
    }

    private void OpenOutside()
    {
        Asking = false;
        if (!Here()) return;
        string? problem;
        try
        {
            problem = _owner.Source.OpenMailFileOutside(_file.Id);
        }
        catch (Exception ex)
        {
            problem = Localizer.Reason(ex);
        }

        if (problem is not null) SetNote(MailFileWords.Follow(problem));
    }

    /// <summary>R21: copies the file where the student chose (the view asks where); M4 says where it went.</summary>
    public void SaveTo(string destination)
    {
        if (!Here()) return;
        string? problem;
        try
        {
            problem = _owner.Source.SaveMailFile(_file.Id, destination);
        }
        catch
        {
            problem = Localizer.Get("MailFiles.SaveFailed");
        }

        if (problem is not null)
        {
            SetNote(MailFileWords.Follow(problem));
            return;
        }

        SetNote(null);
        _owner.Say(() => string.Format(Localizer.Get("MailFiles.Saved"), destination), destination);
    }

    /// <summary>The save dialog came back with no folder on this computer to copy to.</summary>
    public void SaveFailed() => SetNote(() => Localizer.Get("MailFiles.SaveFailed"));

    private void ShowInFolder()
    {
        if (!Here()) return;
        _owner.Source.OpenFolder(Path.GetDirectoryName(_file.Path!) ?? _file.Path!, _file.Path);
    }

    /// <summary>R22: the import dialog with this file (preview, then the student confirms); the line under the rows says where it went.</summary>
    private void AddToKnowledge()
    {
        if (!Here()) return;
        SetNote(null);
        var name = _file.Name;
        _owner.Host.AddMailFileToKnowledge(_file, result =>
        {
            if (result.Imported.FirstOrDefault() is not { } added) return;
            if (_owner.IsList || _owner.AddShown) _owner.Reload(); // the row now says the knowledge base uses it: at once (61, R4), or if the student deletes it
            _owner.Say(() => string.Format(Localizer.Get(result.KeptHere ? "MailFiles.AddedToKnowledge.Here" : "MailFiles.AddedToKnowledge"), name),
                document: added.DocumentId);
        });
    }

    /// <summary>R17: the chat lists what this file holds for the calendar (or puts its one item under To confirm).</summary>
    private void FindDates()
    {
        if (!Here()) return;
        SetNote(null);
        _owner.Host.FindDatesInMailFiles([_file]);
    }

    /// <summary>R4: the copy on this computer goes; the mails keep the file listed, so it can be taken again (R28).</summary>
    private void Remove()
    {
        AskingRemove = false;
        string? problem;
        try
        {
            problem = _owner.Source.RemoveMailFile(_file.Id);
        }
        catch (Exception ex)
        {
            problem = Localizer.Reason(ex);
        }

        if (problem is not null)
        {
            SetNote(MailFileWords.Follow(problem));
            return;
        }

        var name = _file.Name;
        _owner.Reload();
        _owner.Say(() => string.Format(Localizer.Get("MailFiles.Removed"), name));
    }

    /// <summary>R28: a file the student deleted outside the app is listed again, with a line, so it can be taken again.</summary>
    private bool Here()
    {
        if (IsTaken && _file.Path is { Length: > 0 } path && System.IO.File.Exists(path)) return true;
        _owner.Reload(_file.Id, () => Localizer.Get("MailFiles.NotHere"));
        return false;
    }

    /// <summary>R2, R27: one file out of the mail now; the row becomes what it came to.</summary>
    private async void Take()
    {
        if (_busy || !IsListed) return;
        SetNote(null);
        IsBusy = true;
        MailFileGet got;
        try
        {
            var id = _file.Id;
            var source = _owner.Source;
            got = await Task.Run(() => source.GetMailFile(id)).ConfigureAwait(true);
        }
        catch
        {
            got = new MailFileGet(MailFileGetResult.Failed, null);
        }

        IsBusy = false;
        switch (got.Result)
        {
            case MailFileGetResult.Taken or MailFileGetResult.Refused or MailFileGetResult.Gone when got.File is { } now:
                Become(now);
                break;
            case MailFileGetResult.MailMissing:
                SetNote(() => Localizer.Get("MailFiles.MailMissing"));
                break;
            case MailFileGetResult.Failed:
                SetNote(() => Localizer.Get("MailFiles.TakeFailed"));
                break;
            case MailFileGetResult.Cut:
                SetNote(() => Localizer.Get("MailFiles.MailCut"));
                break;
            case MailFileGetResult.Busy:
                SetNote(() => Localizer.Get("MailFiles.MailBusy"));
                break;
            case MailFileGetResult.AccountTrouble:
                SetNote(() => MailText.Problem(got.Trouble, got.Place));
                break;
            case MailFileGetResult.AccountGone:
                SetNote(() => Localizer.Get("MailFiles.AccountGone"));
                break;
            default:
                _owner.Reload();
                break;
        }
    }

    private void Become(MailFileInfo file)
    {
        _file = file;
        _note = null;
        RefreshText();
        foreach (var command in new[] { OpenCommand, TakeCommand, ShowInFolderCommand, AddToKnowledgeCommand, FindDatesCommand }) command.RaiseCanExecuteChanged();
    }

    private static string KindOf(MailFileInfo file) =>
        file.InText && file.Kind == MailFileRowKind.Picture ? Localizer.Get("MailFiles.InText") : MailFileWords.Kind(file.Kind);

    public void RefreshText()
    {
        foreach (var name in new[]
                 {
                     nameof(Name), nameof(Glyph), nameof(IsTaken), nameof(IsListed), nameof(KindLine), nameof(HasKindLine), nameof(Note), nameof(HasNote),
                     nameof(ShowsOpen), nameof(ShowsTake), nameof(AskText), nameof(OpenText), nameof(SaveAsText), nameof(TakeText),
                     nameof(ShowInFolderText), nameof(MoreText), nameof(CancelText), nameof(CanAddToKnowledge), nameof(ShowsAddOnRow), nameof(ShowsAddedOnRow), nameof(AddedText), nameof(ShowsAddInMenu), nameof(ShowsRemove),
                     nameof(AddToKnowledgeText), nameof(RemoveText), nameof(RemoveAskText), nameof(NotNowText), nameof(CanFindDates), nameof(FindDatesText),
                 })
            OnPropertyChanged(name);
    }
}

/// <summary>The words of the files section, shared by the rows and the mail's text.</summary>
public static class MailFileWords
{
    /// <summary>"820 KB", "1.2 MB".</summary>
    public static string Size(long bytes) =>
        bytes < 1024 * 1024
            ? Math.Max(1, (bytes + 1023) / 1024).ToString(CultureInfo.InvariantCulture) + " KB"
            : (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    public static string Kind(MailFileRowKind kind) => Localizer.Get("MailFiles.Kind." + kind);

    /// <summary>
    /// R21: where a file saved with others goes in <paramref name="folder"/>: its own name, or "name (2).pdf", "name (3).pdf"… when the
    /// folder has one already or the batch took it (<paramref name="used"/> gets the name chosen).
    /// </summary>
    public static string FreeName(string folder, string name, ISet<string> used)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var candidate = name;
        for (var n = 2; used.Contains(candidate) || File.Exists(Path.Combine(folder, candidate)) || Directory.Exists(Path.Combine(folder, candidate)); n++)
            candidate = $"{stem} ({n}){extension}";
        used.Add(candidate);
        return Path.Combine(folder, candidate);
    }

    /// <summary>A line a data source said in the language of the moment: one of the section's own follows a switch, any other stays as said.</summary>
    public static Func<string> Follow(string said)
    {
        foreach (var key in new[] { "MailFiles.SaveFailed", "MailFiles.NotHere", "MailFiles.OutsideFailed", "MailFiles.TakeFailed", "MailFiles.MailMissing",
                     "MailFiles.RemoveFailed" })
            if (said == Localizer.Get(key)) return () => Localizer.Get(key);
        return () => said;
    }

    /// <summary>R6, R7: M8–M13, by the reason kept with the file.</summary>
    public static string Reason(MailFileInfo file) => file.Reason switch
    {
        "program" => Localizer.Get("MailFiles.Reason.Program"),
        "macros" => Localizer.Get("MailFiles.Reason.Macros"),
        "too_large" => string.Format(Localizer.Get("MailFiles.Reason.TooLarge"), Size(file.Bytes)),
        "mismatch" => string.Format(Localizer.Get("MailFiles.Reason.Mismatch"), Kind(file.Kind)),
        "packed" => Localizer.Get("MailFiles.Reason.Gone"),
        _ when file.State == MailFileRowState.Gone => Localizer.Get("MailFiles.Reason.Gone"),
        _ => Localizer.Get("MailFiles.Reason.Unknown"),
    };
}
