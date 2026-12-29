using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55, step 4: the files of a mail in the dialog of a pending mail, in the mail's text and under a row of the mails one
/// read found, and where each kind opens
/// (R20): PDF, Word and PowerPoint in the reader, a picture large over everything, the words of a text, calendar or mail
/// file in the layer of the mail's text.
/// </summary>
public sealed partial class ShellViewModel : IMailFileHost
{
    /// <summary>A picture file larger than this is decoded at a smaller width: a phone photo need not fill the memory.</summary>
    private const long LargePictureBytes = 8L * 1024 * 1024;

    private MailFilesViewModel? _dialogFiles, _viewerFiles;

    /// <summary>The files of the mail whose pending item the dialog shows.</summary>
    public MailFilesViewModel DialogFiles => _dialogFiles ??= new MailFilesViewModel(_source, this);

    /// <summary>The files of the mail whose text is open.</summary>
    public MailFilesViewModel ViewerFiles => _viewerFiles ??= new MailFilesViewModel(_source, this);

    /// <summary>A row of the mails one read found: its files and cloud-drive links (R26) when it has any, else nothing to show.</summary>
    private MailFilesViewModel? ReportFilesOf(string mailKey)
    {
        var files = new MailFilesViewModel(_source, this);
        files.Load(mailKey);
        return files.HasAny ? files : null;
    }

    /// <summary>The dialog of a pending item opens: a mail's files come with it; anything else has none.</summary>
    private void LoadDialogFiles(InboxEntry? entry)
    {
        DialogFiles.Load(entry?.Mail?.Key);
        if (entry is not null) entry.FilesListed = DialogFiles.HasRows;
    }

    void IMailFileHost.OpenMailFileInReader(MailFileInfo file) => _ = OpenMailFileInReaderAsync(file);

    private async Task OpenMailFileInReaderAsync(MailFileInfo file)
    {
        // the reader is a page under these layers; the pending item stays where it was
        MailViewer.CloseAll();
        MailReport.Close();
        if (Dialog.IsOpen) Dialog.CancelCommand.Execute(null);
        if (MailFilesList.IsOpen) MailFilesList.Close();
        string? problem;
        try
        {
            problem = await OpenStudyDocumentAsync(file.Path!, 1).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            problem = Localizer.Reason(ex);
        }

        if (problem is not null) SetToast(problem);
    }

    bool IMailFileHost.OpenMailPicture(string path)
    {
        try
        {
            // review 12-23: a small file may hold a very large picture; one that would take the memory of the PC is offered to another program
            if (MailPictureLoad.TooLarge(path, out var pixels)) return false;
            using var stream = File.OpenRead(path);
            ViewedPicture = stream.Length > LargePictureBytes || pixels > MailPictureLoad.ShrunkFrom
                ? Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 3000)
                : new Avalonia.Media.Imaging.Bitmap(stream);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    void IMailFileHost.OpenMailFileText(MailFileInfo file, MailFileText text) =>
        MailViewer.OpenFile(file, text, MailViewer.Mail is { } shown && shown.Key == file.MailKey ? shown.Subject
            : Dialog.Entry?.Mail is { } pending && pending.Key == file.MailKey ? pending.Subject
            : MailReport.IsOpen ? MailReport.Rows.FirstOrDefault(r => r.Item.Key == file.MailKey)?.Subject
            : MailFilesList.IsOpen ? MailFilesList.SubjectOf(file.Id)
            : null);

    // ---------- step 5: the list of files from mail, adding one to the knowledge base, the limit ----------

    private MailFilesListViewModel? _mailFilesList;
    private MailFileTotals _mailFileTotals = MailFileTotals.None;
    private RelayCommand? _openMailFiles, _cleanMailFiles;

    /// <summary>Section 2: 「邮件里的文件（5）」, over the page it was opened from.</summary>
    public MailFilesListViewModel MailFilesList => _mailFilesList ??= NewMailFilesList();

    private MailFilesListViewModel NewMailFilesList()
    {
        var list = new MailFilesListViewModel(_source, this);
        list.Changed += RefreshMailFileTotals;
        return list;
    }

    /// <summary>The knowledge page's 「邮件里的文件（5）」 shows once a file was taken out of mail.</summary>
    public bool HasMailFiles => _mailFileTotals.Files > 0;

    public bool ShowMailFilesButton => HasMailFiles && Study.ShowKnowledge;

    public string MailFilesButtonText => string.Format(Localizer.Get("MailFiles.List.Title"), _mailFileTotals.Files);

    /// <summary>R4, M7: the files from mail hold 500 MB; new attachments are only listed until the student cleans up.</summary>
    public bool MailFilesFull => _mailFileTotals.Full;

    public string MailFilesFullText => Localizer.Get("MailFiles.Full");

    public string MailFilesCleanText => Localizer.Get("MailFiles.Clean");

    public RelayCommand OpenMailFilesCommand => _openMailFiles ??= new RelayCommand(() => OpenMailFiles());

    /// <summary>R4: 「清理…」 opens the list largest first; the program never deletes by itself.</summary>
    public RelayCommand CleanMailFilesCommand => _cleanMailFiles ??= new RelayCommand(() => OpenMailFiles(bySize: true));

    /// <summary>Opens the list; false when <paramref name="highlight"/> is not in it any more (deleted outside, R28).</summary>
    public bool OpenMailFiles(bool bySize = false, long? highlight = null)
    {
        CloseFloating();
        return MailFilesList.Open(bySize, highlight);
    }

    /// <summary>The count on the knowledge page and the line in the mail settings, read again.</summary>
    internal void RefreshMailFileTotals()
    {
        try
        {
            _mailFileTotals = _source.MailFilesTotal();
        }
        catch (Exception)
        {
            // a store that cannot be read leaves the count as it was
        }

        foreach (var name in new[]
                 {
                     nameof(HasMailFiles), nameof(ShowMailFilesButton), nameof(MailFilesButtonText), nameof(MailFilesFull), nameof(MailFilesFullText),
                     nameof(MailFilesCleanText),
                 })
            OnPropertyChanged(name);
    }

    /// <summary>R22: the import dialog with this file, over what is open; nothing changes page, the rows say where it went.</summary>
    void IMailFileHost.AddMailFileToKnowledge(MailFileInfo file, Action<KnowledgeImportResult> added) => _ = AddMailFileToKnowledgeAsync(file, added);

    private async Task AddMailFileToKnowledgeAsync(MailFileInfo file, Action<KnowledgeImportResult> added)
    {
        if (file.Path is not { Length: > 0 } path) return;
        if (Import is not null)
        {
            SetImportAside(false); // one put aside comes back first
            return;
        }

        var import = new KnowledgeImportViewModel(_source, (result, cancelled) =>
        {
            Import = null;
            if (cancelled || result is null) return; // nothing was written; the row stays as it was
            Study.Knowledge.Refresh();
            Study.Review.Refresh();
            added(result);
        });
        Import = import;
        await import.StartAsync([path]).ConfigureAwait(true);
    }

    /// <summary>「去知识库」 under the rows: the layers over the page close and the material is chosen.</summary>
    void IMailFileHost.ShowInKnowledge(string documentId)
    {
        MailViewer.CloseAll();
        MailReport.Close();
        if (Dialog.IsOpen) Dialog.CancelCommand.Execute(null);
        MailFilesList.Close();
        CloseOverlays();
        Navigate(NavPage.Study);
        Study.OpenKnowledge(documentId, null);
    }
}
