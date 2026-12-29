using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Mail reading in the shell (design 11, F4–F8): 「检查邮件」 reads mail only and once at a time; a status line that
/// stays says how the last read went; each read's cards share a header; the kept text opens as plain text.
/// </summary>
public sealed partial class ShellViewModel
{
    private bool _mailReading;
    private MailStatusInfo _mailStatus = MailStatusInfo.NotWired;

    /// <summary>The read-only overlay with a mail's kept text (R26).</summary>
    public MailViewerViewModel MailViewer { get; } = new();

    /// <summary>Design 11, F10: "这次读到的邮件".</summary>
    public MailReportViewModel MailReport { get; } = new();

    /// <summary>S4 and S5: the last read found new mail and had no problem of its own.</summary>
    public bool HasMailReportLink => !_mailReading && _mailStatus.LastRead is { Problem: MailProblem.None } last
                                     && (last.NewMails > 0 || last.Rechecked > 0); // design 28, R25

    public string MailReportLinkText => Localizer.Get("Mail.Status.SeeRead");

    private RelayCommand? _openMailReport;

    public RelayCommand OpenMailReportCommand => _openMailReport ??= new RelayCommand(OpenMailReport);

    private void OpenMailReport()
    {
        if (_mailStatus.LastRead is not { } read) return;
        IReadOnlyList<MailReadItem> items;
        try
        {
            items = _source.MailReadItems(read.ReadId, 500);
        }
        catch
        {
            items = [];
        }

        IReadOnlyList<string> list;
        try
        {
            list = _source.ImportantSenders();
        }
        catch
        {
            list = [];
        }

        MailReport.UseGroups(() => _source.MailBySender(), list.Count > 0);
        MailReport.Open(read, items, key => OpenMailOriginalCommand.Execute(key), ReportFilesOf);
    }

    public bool MailReading
    {
        get => _mailReading;
        private set
        {
            if (!Set(ref _mailReading, value)) return;
            OnPropertyChanged(nameof(CanCheckMail));
            RefreshMailStatusText();
        }
    }

    public bool CanCheckMail => !_mailReading && !_mailStatus.Busy;

    public string MailCheckTip => Localizer.Get(_mailStatus.Available && !_mailStatus.IsSetUp ? "Mail.Check.TipSetUp" : "Mail.Check.Tip");

    /// <summary>The status line (5.2): hidden while nothing is set up; otherwise the last read, or reading.</summary>
    public string MailStatusText
    {
        get
        {
            if (!_mailStatus.Available || !_mailStatus.IsSetUp) return string.Empty;
            if (_mailReading && _mailAt is { Total: > 0 } at) return string.Format(Localizer.Get("Mail.Status.ReadingAt"), at.Done, at.Total); // design 48, 4-6 e
            if (_mailReading || _mailStatus.Busy) return Localizer.Get("Mail.Status.Reading");
            return _mailStatus.LastRead is { } read ? MailText.LastRead(read, DateTime.Now) : Localizer.Get("Mail.Status.Never");
        }
    }

    public bool HasMailStatus => MailStatusText.Length > 0;

    public bool MailStatusIsWarn => !_mailReading && _mailStatus.LastRead is { } read
                                    && (read.Problem != MailProblem.None || read.OtherProblem != MailProblem.None);

    public string MailStatusActionText => HasMailStatusAction ? Localizer.Get("Mail.Status.OpenSettings") : string.Empty;

    public bool HasMailStatusAction => !_mailReading && _mailStatus.LastRead is { Next: MailNextStep.OpenSettings };

    private RelayCommand? _mailStatusAction, _openMailOriginal;

    public RelayCommand MailStatusActionCommand => _mailStatusAction ??= new RelayCommand(() => OpenSettingsSection("Section.EmailRetrieval"));

    /// <summary>Parameter: an inbox entry, or a mail key.</summary>
    public RelayCommand OpenMailOriginalCommand => _openMailOriginal ??= new RelayCommand(parameter =>
    {
        var key = parameter switch
        {
            InboxEntry { Mail: { } m } => m.Key,
            CardItem { Mail: { } m } => m.Key,
            string k => k,
            _ => _dialogItem?.Mail?.Key,
        };
        if (key is null) return;
        MailOriginal? original;
        try
        {
            original = _source.MailOriginalOf(key);
        }
        catch
        {
            original = null;
        }

        var card = parameter as InboxEntry;
        var facts = card?.Mail ?? _dialogItem?.Mail;
        // the facts stay when the kept text is gone (R26)
        original ??= facts is null ? null : new MailOriginal(key, facts.Subject, facts.SenderName, facts.SenderAddress, facts.SentAt,
            facts.Source, facts.Mailbox, facts.Folder, facts.Attachments, null, false, false)
            { SenderFlagged = facts.SenderFlagged }; // design 55, R19; the highlights (R18) are the text's words and go with it
        if (original is null) return;
        MailViewer.Open(original);
        ViewerFiles.Load(original.Key); // design 55, step 4
    });

    /// <summary>「检查邮件」: nothing set up opens the mail settings; otherwise one read of the mail sources.</summary>
    private void CheckMail()
    {
        RefreshMailStatus();
        if (!_mailStatus.Available)
        {
            SetToast(Localizer.Get("Mail.Error.NotAvailable"));
            return;
        }

        if (!_mailStatus.IsSetUp)
        {
            OpenSettingsSection("Section.EmailRetrieval");
            return;
        }

        _ = ReadMailCoreAsync();
    }

    /// <summary>The one read path for both buttons (R5): a second press while it runs only says so.</summary>
    /// <summary>User test 12-06 (#25): 「重新检查最近两周的邮件」.</summary>
    public RelayCommand RecheckMailCommand => _recheckMail ??= new RelayCommand(() =>
    {
        RefreshMailStatus();
        if (!_mailStatus.Available || !_mailStatus.IsSetUp) { CheckMail(); return; }
        _ = ReadMailCoreAsync(recheck: true);
    });

    private RelayCommand? _recheckMail;

    public string RecheckMailText => Localizer.Get("Mail.Recheck");

    /// <param name="arrived">Design 48, 4-6 a: not a press of a button, so nothing is said when it does not run.</param>
    public async Task<MailReadResult> ReadMailCoreAsync(bool recheck = false, bool arrived = false)
    {
        if (_mailReading)
        {
            if (!arrived) SetToast(Localizer.Get("Mail.Error.Busy"));
            return MailReadResult.NotWired with { Problem = MailProblem.Busy };
        }

        _mailAt = null;
        MailReading = true;
        MailReadResult result;
        try
        {
            var progress = new Progress<(int Done, int Total)>(ShowMailProgress);
            result = arrived ? await _source.MailReadArrivedAsync(progress) : await _source.MailReadAsync(recheck, progress);
        }
        catch (Exception)
        {
            result = MailReadResult.NotWired with { At = DateTime.Now, Problem = MailProblem.Failed, Next = MailNextStep.Retry };
        }
        finally
        {
            MailReading = false;
        }

        // a read that never started leaves no row in the record, so the status line went on telling the read before it (review 12-24)
        _mailFailed = result is { ReadId.Length: 0, Problem: not (MailProblem.None or MailProblem.Busy) } ? result : null;
        if (!arrived && (result.Problem == MailProblem.Busy || _mailFailed is not null)) SetToast(MailText.Problem(result.Problem));
        ReloadBoards();
        RefreshMailStatus();
        Settings.EmailRetrieval.Important.Reload();
        if (result.Problem == MailProblem.None) StartMailDigest(); // design 28, R14
        return result;
    }

    /// <summary>The last press failed before anything was recorded; the status line says so until a read ends.</summary>
    private MailReadResult? _mailFailed;

    /// <summary>Design 48, 4-6 e: the mail the running read is at, and how many it found so far.</summary>
    private (int Done, int Total)? _mailAt;

    private void ShowMailProgress((int Done, int Total) at)
    {
        if (!_mailReading) return; // one posted late, after the read ended
        _mailAt = at;
        OnPropertyChanged(nameof(MailStatusText));
        Settings.EmailRetrieval.ShowProgress(at);
    }

    /// <summary>Reads how mail is set up and how the last read went; the inbox line and the settings card follow.</summary>
    public void RefreshMailStatus()
    {
        try
        {
            _mailStatus = _source.MailStatus();
        }
        catch
        {
            // a status that cannot be read leaves the line as it was
        }

        if (_mailFailed is { } failed && (_mailStatus.LastRead is not { } last || last.At <= failed.At))
            _mailStatus = _mailStatus with { LastRead = failed };

        Settings.EmailRetrieval.ShowMail(_mailStatus, _mailReading);
        RefreshEmailAccounts(); // design 44: a read may have found that an account cannot sign in
        RefreshMailStatusText();
        RefreshMailFileTotals(); // design 55, R4: a read may have taken files out
    }

    private void RefreshMailStatusText()
    {
        foreach (var name in new[] { nameof(MailStatusText), nameof(HasMailStatus), nameof(MailStatusIsWarn), nameof(MailStatusActionText),
                     nameof(HasMailStatusAction), nameof(CanCheckMail), nameof(MailCheckTip), nameof(HasMailReportLink), nameof(MailReportLinkText) })
            OnPropertyChanged(name);
        Settings.EmailRetrieval.ShowMail(_mailStatus, _mailReading);
    }

    /// <summary>R27: the first card of each mail read carries "邮件 · 今天 14:05 读取 · 等你决定 N 条".</summary>
    private static void DecorateMailEntries(IReadOnlyList<InboxEntry> entries)
    {
        var perRead = entries.Where(e => e.Mail is { ReadId.Length: > 0 })
            .GroupBy(e => e.Mail!.ReadId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        string? previous = null;
        foreach (var entry in entries)
        {
            if (entry.Mail is not { } mail)
            {
                if (!entry.IsPortal) previous = null;
                continue;
            }

            if (mail is { ReadId.Length: > 0, ReadAt: { } readAt } && mail.ReadId != previous)
                entry.BatchHeader = MailText.Batch(readAt, mail.AutoRead, perRead[mail.ReadId], DateTime.Now);
            previous = mail.ReadId.Length > 0 ? mail.ReadId : null;
        }
    }

    /// <summary>无视 on a mail card asks with its own sentence (R25).</summary>
    private bool AskMailIgnore()
    {
        if (_dialogItem?.Mail is null) return false;
        OpenDialog(DialogKind.IgnoreConfirm, Localizer.Get("Dialog.IgnoreTitle"), Localizer.Get("Mail.Ignore.Body"), bodyWithEntry: true);
        return true;
    }

    /// <summary>The settings page's mail card: save or clear the folder (no read), read now, see the cards.</summary>
    private void WireMailSettings()
    {
        Settings.EmailRetrieval.SaveFolderRequested += path =>
        {
            var problem = _source.SetMailFolder(path);
            RefreshMailStatus();
            Settings.EmailRetrieval.ShowFolderNote(problem == MailProblem.None ? Localizer.Get("Mail.Folder.Saved") : MailText.Problem(problem),
                problem != MailProblem.None);
        };
        Settings.EmailRetrieval.ClearFolderRequested += () =>
        {
            _source.SetMailFolder(null);
            RefreshMailStatus();
            Settings.EmailRetrieval.ShowFolderNote(Localizer.Get("Mail.Folder.Cleared"), false);
        };
        Settings.EmailRetrieval.ReadNowRequested += () => _ = ReadMailCoreAsync();
        WireImportantSenders();
        WireMailWatch(); // design 48, 4-6 a
        Settings.EmailRetrieval.SeeInboxRequested += () => Navigate(NavPage.Inbox);
    }
}
