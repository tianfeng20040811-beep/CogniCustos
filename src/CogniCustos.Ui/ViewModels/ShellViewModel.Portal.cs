using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The school portal in the shell (plan section 十.3): one read path shared by the settings card and the
/// Inbox button; a reload after every read and after every decision on a portal card, so new cards and the
/// badge show without another action (F1); the sign-in and the sign-out; and "下载并收录" off the UI thread
/// with its stage on the card (F6). Every sentence is written here or in the card from Lang keys (F5).
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The most pages one read goes through (the reader's own cap is the same).</summary>
    public const int PortalMaxPages = 96;

    private CancellationTokenSource? _portalReadCts;
    private int _portalReadSeq;
    private bool _portalToast;
    private bool _portalSigningIn;
    private readonly SemaphoreSlim _downloadTurn = new(1, 1);
    private readonly Dictionary<string, PortalDownloadView> _portalDownloads = new(StringComparer.Ordinal);

    /// <summary>「读取门户」 in the Inbox header (UI-9): reads, or opens the portal settings when it is not set up.</summary>
    public RelayCommand ReadPortalCommand { get; }

    /// <summary>「取消」 on a file card while its download runs.</summary>
    public RelayCommand CancelPortalDownloadCommand { get; }

    /// <summary>The button under a download that did not succeed: 重新登录 or 再试一次.</summary>
    public RelayCommand PortalDownloadActionCommand { get; }

    /// <summary>A read runs. There is one at a time: the settings card and the Inbox button share it.</summary>
    public bool PortalReading => _portalReadCts is not null;

    /// <summary>
    /// One read: settings 读取一次 / 再试一次 and the Inbox's 读取门户 all come here. The source reads off the
    /// UI thread and puts a portal problem in the result; a throw becomes <see cref="PortalProblem.Failed"/>.
    /// The boards are reloaded whatever happened (F1).
    /// </summary>
    public Task<PortalReadResult> ReadPortalAsync() => ReadPortalCoreAsync(toast: false);

    /// <summary>Open the settings page on one section (读取门户 when the portal is not set up; tests).</summary>
    public void OpenSettingsSection(string sectionKey)
    {
        if (!SettingsOpen) ToggleSettings();
        var section = Settings.Sections.FirstOrDefault(s => s.Key == sectionKey);
        if (section is null) return;
        if (!ReferenceEquals(Settings.Selected, section))
        {
            Settings.Selected = section; // selecting reads the section's state again
            return;
        }

        if (Settings.ShowPortal) RefreshPortalStatus();
        if (Settings.ShowPrivacy) Settings.Privacy.Refresh();
    }

    /// <summary>The settings card reports intent; the shell answers it here.</summary>
    private void WirePortalSection()
    {
        var portal = Settings.Portal;
        portal.SaveSeedRequested += SavePortalSeed;
        portal.SignInRequested += () => _ = SignInPortalAsync();
        portal.BringLoginToFrontRequested += () => _source.BringPortalLoginToFront();
        portal.SignOutRequested += AskPortalSignOut;
        portal.ReadRequested += () => _ = ReadPortalCoreAsync(toast: false);
        portal.CancelRequested += CancelPortalRead;
        portal.SeeInboxRequested += () => Navigate(NavPage.Inbox);
        portal.ViewLogRequested += OpenPortalLog;
        portal.RefreshRequested += RefreshPortalStatus;
        // 45's 1-2, R2: the address is the program's own, so it opens without the question a link from a material gets
        portal.OpenWebView2PageRequested += OpenLinkNow;
        portal.CheckWebView2Requested += () => Settings.Portal.ShowWebView2Check(WebView2Installed());
        RefreshPortalStatus();
    }

    /// <summary>Design 24, R7: the source looks for the WebView2 Runtime; a source that throws counts as not found.</summary>
    private bool WebView2Installed()
    {
        try
        {
            return _source.WebView2Installed();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>What the source says now; a source that fails to answer keeps the last state on screen.</summary>
    private PortalStatusInfo ReadPortalStatus()
    {
        try
        {
            return _source.PortalStatus();
        }
        catch (Exception)
        {
            return Settings.Portal.Status;
        }
    }

    public void RefreshPortalStatus()
    {
        Settings.Portal.WebView2Missing = !WebView2Installed();
        Settings.Portal.ShowStatus(ReadPortalStatus());
        Settings.Portal.Files.Refresh();
        // user test 12-06, round 2: the daily-read box was only read on the first half-minute tick, so right after a
        // start it showed unticked although the setting was on; it is read with the rest of the portal card now
        RefreshPortalDaily();
    }

    /// <summary>Not set up (no portal, no saved address, signed out or expired): the settings card says what to do.</summary>
    private void ReadPortalFromInbox()
    {
        if (PortalReading)
        {
            SetToast(PortalText.Problem(PortalProblem.Busy));
            return;
        }

        var status = ReadPortalStatus();
        if (!status.Available || !status.SeedSaved || status.Login != PortalLoginState.SignedIn)
        {
            OpenSettingsSection("Section.Portal");
            return;
        }

        _ = ReadPortalCoreAsync(toast: true);
    }

    /// <param name="toast">Started from the Inbox: the status line there says how far it got and how it ended.</param>
    /// <param name="auto">The daily read (design 03, F15): marked automatic; its result may raise the prompt card (F12).</param>
    private async Task<PortalReadResult> ReadPortalCoreAsync(bool toast, bool auto = false)
    {
        if (_portalReadCts is not null)
        {
            if (toast) SetToast(PortalText.Problem(PortalProblem.Busy));
            return Ended(PortalProblem.Busy, PortalNextStep.None);
        }

        var cts = new CancellationTokenSource();
        _portalReadCts = cts;
        var seq = ++_portalReadSeq;
        _portalToast = toast;
        Settings.Portal.BeginRead(PortalMaxPages);
        if (toast) SetToast(string.Format(Localizer.Get("Inbox.ReadingPortal"), 0));

        // created on the UI thread, so each report comes back to it
        var progress = new Progress<PortalReadProgress>(report =>
        {
            if (seq != _portalReadSeq) return;
            Settings.Portal.ReportProgress(report);
            if (_portalToast) SetToast(string.Format(Localizer.Get("Inbox.ReadingPortal"), report.PagesRead));
        });

        PortalReadResult result;
        try
        {
            await _portalFinding.ConfigureAwait(true); // one thing at a time on the portal's site
            result = auto
                ? await _source.PortalAutoReadAsync(progress, cts.Token).ConfigureAwait(true)
                : await _source.PortalReadAsync(progress, cts.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            result = Ended(PortalProblem.Cancelled, PortalNextStep.None);
        }
        catch (Exception)
        {
            // the source returns portal problems as values; a throw is a fault, said in one sentence
            result = Ended(PortalProblem.Failed, PortalNextStep.Retry);
        }
        finally
        {
            if (ReferenceEquals(_portalReadCts, cts)) _portalReadCts = null;
            cts.Dispose();
        }

        // F1: what the read staged shows at once, the badge included, whatever happened
        ReloadBoards();

        // a reset (or a newer read) took the card over meanwhile: this result is not shown
        if (seq != _portalReadSeq) return result;

        Settings.Portal.ShowResult(result, ReadPortalStatus());
        Settings.Portal.Files.Refresh(); // a course seen for the first time can be chosen at once (12-29)
        if (toast)
        {
            _portalToast = false;
            SetToast(PortalText.ReadDone(result));
        }

        PromptAfterRead(result, auto);
        RefreshPortalDaily();
        return result;
    }

    private static PortalReadResult Ended(PortalProblem problem, PortalNextStep next) =>
        PortalReadResult.NotWired with { At = DateTime.Now, MaxPages = PortalMaxPages, Problem = problem, Next = next };

    /// <summary>取消 under the progress bar: the source stops before its next request and stages nothing.</summary>
    private void CancelPortalRead()
    {
        try
        {
            _portalReadCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // the read ended at that moment; nothing to stop
        }
    }

    private void SavePortalSeed(string url)
    {
        string? failure;
        try
        {
            failure = _source.SetPortalSeedUrl(url);
        }
        catch (Exception)
        {
            failure = PortalText.Problem(PortalProblem.Failed);
        }

        Settings.Portal.SeedSaved(failure, ReadPortalStatus());
    }

    /// <summary>登录门户 / 重新登录: the source opens its sign-in window; the card waits and then says how it ended.</summary>
    private async Task SignInPortalAsync()
    {
        if (_portalSigningIn) return;
        _portalSigningIn = true;
        Settings.Portal.BeginSignIn();

        PortalSignInResult? result;
        try
        {
            result = await _source.PortalSignInAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception)
        {
            result = null;
        }
        finally
        {
            _portalSigningIn = false;
        }

        // 45's 1-2, R4: a window that did not open is checked against WebView2, so a missing runtime shows its two buttons
        if (result?.Outcome == PortalSignInOutcome.WindowFailed) Settings.Portal.WebView2Missing = !WebView2Installed();
        Settings.Portal.EndSignIn(result, ReadPortalStatus());
        if (result?.Outcome == PortalSignInOutcome.SignedIn)
        {
            SetSignInCard(false);   // DR-6: a sign-in that worked closes the card
            _portalFinding = FindPortalCoursesAsync();
        }

        RefreshPortalDaily();
    }

    /// <summary>The look for the courses after a sign-in, while it runs; a read waits for it.</summary>
    private Task _portalFinding = Task.CompletedTask;

    /// <summary>At every sign-in the courses are looked up again (the student's own wish, 12-29): a new one can be ticked at once, one that is gone goes.</summary>
    private async Task FindPortalCoursesAsync()
    {
        var files = Settings.Portal.Files;
        files.SayFinding();
        IReadOnlyList<string>? found = null;
        try
        {
            found = await _source.PortalFindCoursesAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
            // the next read finds them as well
        }

        files.Refresh();
        files.SayFound(found);
    }

    /// <summary>清空记录 asks once more: the request rows cannot be brought back.</summary>
    private void AskClearPortalLog()
    {
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.PortalLogClear, Localizer.Get("Privacy.Portal.Clear.Title"), Localizer.Get("Privacy.Portal.Clear.Body"),
            BuildDialogButtons(DialogKind.PortalLogClear));
    }

    private void ClearPortalLog()
    {
        FinishDialog();
        bool cleared;
        try
        {
            cleared = _source.ClearPortalAccessLog();
        }
        catch (Exception)
        {
            cleared = false;
        }

        Settings.Privacy.RefreshPortal();
        SetToast(Localizer.Get(cleared ? "Privacy.Portal.Clear.Done" : "Portal.Error.Failed"));
    }

    /// <summary>Design 39, Z3: the second step says how many texts go; with none there is nothing to ask.</summary>
    private void AskClearReadText()
    {
        Settings.Privacy.RefreshReadText();
        var stored = Settings.Privacy.ReadText;
        if (!stored.Any)
        {
            SetToast(Localizer.Get("Privacy.ClearRead.Empty"));
            return;
        }

        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.ReadTextClear, Localizer.Get("Privacy.ClearRead.Title"),
            string.Format(Localizer.Get("Privacy.ClearRead.Body"), stored.Mails, stored.Pages, ClearReadFilesText(stored.Files, stored.FileBytes, stored.FilesKept) + ClearReadCopyText("Privacy.ClearRead.Copy", stored.Copies)),
            BuildDialogButtons(DialogKind.ReadTextClear));
    }

    /// <summary>
    /// Design 55, R29: the files from mail that go with the text (how many, how big), and those that stay because they are in the
    /// knowledge base (M19); empty when neither. Ends ready for the next sentence.
    /// </summary>
    private static string ClearReadFilesText(int files, long bytes, int kept)
    {
        var gap = Localizer.Current == Localizer.Chinese ? string.Empty : " ";
        var text = files > 0 ? string.Format(Localizer.Get("Privacy.ClearRead.Files"), files, MailFileWords.Size(bytes)) + gap : string.Empty;
        if (kept > 0)
            text += (kept == 1 ? Localizer.Get("Privacy.ClearRead.Kept.One") : string.Format(Localizer.Get("Privacy.ClearRead.Kept"), kept)) + gap;
        return text;
    }

    /// <summary>12-23: the copy kept from before an upgrade holds the same texts and goes with them; said before the student agrees.</summary>
    private string BackupGoesToo() => _source.HasUpgradeBackup ? Localizer.Get("Privacy.Clear.Backup") : string.Empty;

    /// <summary>12-19 (pending line 1565): the copy from before an upgrade goes with the text; empty when there is none. Ends ready for the next sentence.</summary>
    private static string ClearReadCopyText(string key, int copies) =>
        copies == 0 ? string.Empty : Localizer.Get(key) + (Localizer.Current == Localizer.Chinese ? string.Empty : " ");

    private void ClearReadText()
    {
        FinishDialog();
        ReadTextClearResult result;
        try
        {
            result = _source.ClearReadText(Localizer.Get("Proposal.SourceCleared"));
        }
        catch (Exception)
        {
            result = new ReadTextClearResult(false, false, 0, 0);
        }

        Settings.Privacy.RefreshPortal();
        ReloadBoards();
        _sandbox?.Refresh(); // design 50, C1: the answers made from the text went with it
        RefreshMailFileTotals(); // design 55, R29: the files went with the text
        RefreshClearedAnswers(); // design 32, R36
        if (MailFilesList.IsOpen) MailFilesList.Reload();
        // design 45, 1-7 A: started from 存储与数据, its row is counted again
        if (Settings.ShowStorage) _ = CountStorageAsync();
        var done = string.Format(Localizer.Get(result.Left > 0 ? "Privacy.ClearRead.Left" : "Privacy.ClearRead.Done"), result.Mails, result.Pages, result.Left);
        if (result.Ok && (result.Files > 0 || result.FilesKept > 0))
        {
            var gap = Localizer.Current == Localizer.Chinese ? string.Empty : " ";
            if (result.Files > 0) done += gap + string.Format(Localizer.Get("Privacy.ClearRead.Done.Files"), result.Files);
            if (result.FilesKept > 0)
                done += gap + (result.FilesKept == 1 ? Localizer.Get("Privacy.ClearRead.Kept.One") : string.Format(Localizer.Get("Privacy.ClearRead.Kept"), result.FilesKept));
        }

        if (result.Ok)
        {
            // the copy from before an upgrade: gone too, or (a file in use) still there, and then the text in it is as well
            var copy = result.CopiesLeft > 0 ? "Privacy.ClearRead.CopyLeft" : result.Copies > 0 ? "Privacy.ClearRead.Done.Copy" : null;
            if (copy is not null) done += (Localizer.Current == Localizer.Chinese ? string.Empty : " ") + Localizer.Get(copy);
        }

        SetToast(result.Ok ? done
            : result.Busy ? Localizer.Get("Privacy.ClearRead.Busy")
            : Localizer.Get("Portal.Error.Failed"));
    }

    /// <summary>退出并清除登录信息 asks once: it deletes the sign-in window's data on this computer.</summary>
    private void AskPortalSignOut()
    {
        _dialogItem = null;
        _dialogCard = null;
        _dialogOrigin = DialogOrigin.None;
        Dialog.Open(DialogKind.PortalSignOut, Localizer.Get("Portal.SignOut.Title"), Localizer.Get("Portal.SignOut.Body"),
            BuildDialogButtons(DialogKind.PortalSignOut));
    }

    private async Task SignOutPortalAsync()
    {
        FinishDialog();
        Settings.Portal.BeginSignOut();

        PortalSignOutResult? result;
        try
        {
            result = await _source.PortalSignOutAsync().ConfigureAwait(true);
        }
        catch (Exception)
        {
            result = null;
        }

        Settings.Portal.EndSignOut(result, ReadPortalStatus());
        RefreshPortalDaily(); // DR-2: signing out also ends the daily read; its box stayed ticked until the next check
    }

    /// <summary>"查看读取记录 ›": the privacy section, with the portal's record brought into view.</summary>
    private void OpenPortalLog()
    {
        OpenSettingsSection("Section.Privacy");
        Settings.ShowPortalLog();
    }

    /// <summary>Back to a quiet portal card: no read, no download, no message (the screenshot states start here).</summary>
    internal void ResetPortal()
    {
        _portalReadSeq++;
        var running = _portalReadCts;
        _portalReadCts = null;
        _portalToast = false;
        try
        {
            running?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // already over
        }

        foreach (var view in _portalDownloads.Values) view.Stop();
        _portalDownloads.Clear();
        Settings.Portal.Reset(ReadPortalStatus());
    }

    // ---------- decisions on a portal card ----------

    /// <summary>The download running on this card, if any.</summary>
    private PortalDownloadView? DownloadOf(CardItem item) =>
        item.Ref is { Length: > 0 } key && _portalDownloads.TryGetValue(key, out var view) ? view : null;

    /// <summary>The filled button of a portal card: 确认, 下载并收录 or 归档.</summary>
    private void ConfirmPortal(CardItem item)
    {
        if (item.Portal is not { CanConfirm: true } portal || DownloadOf(item) is { IsRunning: true }) return;

        if (portal.Kind == PortalCardKind.File)
        {
            // the details dialog closes; the card itself shows how the download goes
            FinishDialog();
            _ = DownloadPortalFileAsync(item);
            return;
        }

        _dialogItem = item;
        _dialogCard = Cards[1];
        _dialogOrigin = DialogOrigin.Pending;
        ConfirmIncoming();
    }

    /// <summary>The details dialog of a portal card: the card's own two labels, and no 修改 (UI-18).</summary>
    private IEnumerable<DialogButton> PortalIncomingButtons(CardItem item)
    {
        var entry = EntryFor(item) ?? new InboxEntry([item]);
        var running = DownloadOf(item) is { IsRunning: true };
        return
        [
            new(entry.PrimaryLabel, new RelayCommand(() => ConfirmPortal(item), () => entry.CanConfirm && !running), true),
            new(entry.SecondaryLabel, new RelayCommand(() =>
            {
                FinishDialog();
                SetAsidePortal(item);
            }, () => !running)),
        ];
    }

    /// <summary>
    /// 无视 asks with the portal's own note ("it may appear again"); 保留 on a gone card asks with its own
    /// question. False when the item is not from the portal.
    /// </summary>
    private bool AskPortalIgnore()
    {
        if (_dialogItem?.Portal is not { } portal) return false;
        if (portal.Kind == PortalCardKind.Gone)
            OpenDialog(DialogKind.IgnoreConfirm, Localizer.Get("Portal.Keep.Title"), Localizer.Get("Portal.Keep.Body"),
                bodyWithEntry: true);
        else
            OpenDialog(DialogKind.IgnoreConfirm, Localizer.Get("Dialog.IgnoreTitle"),
                Localizer.Get(portal.Kind == PortalCardKind.Submitted ? "Portal.Tip.NotDone" : "Portal.Ignore.Body"),
                bodyWithEntry: true);
        return true;
    }

    /// <summary>The buttons of the ignore question: 保留 for a gone card, the red 确定无视 for everything else.</summary>
    private IEnumerable<DialogButton> IgnoreButtons() =>
        _dialogItem?.Plan is not null
            ?
            [
                new(Localizer.Get("Plan.Discard"), new RelayCommand(ConfirmIgnore), true, Danger: true),
                new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
            ]
        : _dialogItem?.Portal is { Kind: PortalCardKind.Gone }
            ?
            [
                new(Localizer.Get("Portal.Keep.Yes"), new RelayCommand(ConfirmIgnore), true),
                new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
            ]
            :
            [
                new(Localizer.Get("Dialog.IgnoreYes"), new RelayCommand(ConfirmIgnore), true, Danger: true),
                new(Localizer.Get("Dialog.Cancel"), Dialog.CancelCommand),
            ];

    /// <summary>
    /// "下载并收录" (F6): the source downloads, reads and imports off the UI thread, then approves the card.
    /// The card shows the stage meanwhile with its buttons off; a failure is one sentence and the card stays.
    /// </summary>
    /// <remarks>Several cards pressed one after another wait for each other (review 12-24: all but the first failed at once with
    /// "the portal is being read"; the reader takes one file at a time).</remarks>
    private async Task DownloadPortalFileAsync(CardItem item)
    {
        var key = item.Ref ?? string.Empty;
        if (_portalDownloads.TryGetValue(key, out var running) && running.IsRunning) return;

        var view = new PortalDownloadView();
        _portalDownloads[key] = view;
        view.Start();
        if (_downloadTurn.CurrentCount == 0) view.ShowQueued();
        RefreshPendingPreview(); // the card shows its stage and its buttons go grey

        var progress = new Progress<PortalDownloadProgress>(report =>
        {
            if (view.IsRunning) view.Report(report);
        });

        PortalDownloadResult result;
        var hasTurn = false;
        try
        {
            await _downloadTurn.WaitAsync(view.Token).ConfigureAwait(true);
            hasTurn = true;
            view.Report(new PortalDownloadProgress(PortalDownloadStage.Downloading, 0, null, 0, 0));
            result = await _source.PortalDownloadAsync(item, progress, view.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            result = new PortalDownloadResult(false, null, 0, PortalProblem.Cancelled);
        }
        catch (Exception)
        {
            result = new PortalDownloadResult(false, null, 0, PortalProblem.Failed);
        }
        finally
        {
            if (hasTurn) _downloadTurn.Release();
        }

        view.Stop();
        var stillOurs = _portalDownloads.TryGetValue(key, out var current) && ReferenceEquals(current, view);

        if (result.Ok)
        {
            if (stillOurs) _portalDownloads.Remove(key);
            var name = result.Name ?? item.Portal?.Title ?? item.Title;
            SetToast(string.Format(Localizer.Get("Portal.Download.Done"), name, result.Pages));
            // where it went, with 「打开文件夹」 (real portal check, 12-06); several at once share one window
            if (result.SavedPath is { } saved) ShowSaved(name, saved);
            ReloadBoards(); // the approved card leaves; nothing is added by hand
        }
        else
        {
            // the card stays, its buttons come back, and one sentence under it says what happened (01 section 4)
            var (sentence, action) = PortalText.DownloadProblem(result);
            if (stillOurs) view.Fail(sentence, action);
            RefreshPendingPreview();
        }

        RefreshPortalStatus();
    }

    /// <summary>
    /// The button under a failed download: 重新登录 opens the sign-in window (the sentence goes, and
    /// 下载并收录 is the way to try again); 再试一次 downloads again.
    /// </summary>
    private void RunPortalDownloadAction(CardItem item)
    {
        if (DownloadOf(item) is not { IsRunning: false, HasFailure: true } view) return;
        switch (view.Action)
        {
            case PortalDownloadAction.SignIn:
                view.ClearFailure();
                RefreshPendingPreview();
                _ = SignInPortalAsync();
                break;
            case PortalDownloadAction.Retry:
                _ = DownloadPortalFileAsync(item);
                break;
        }
    }

    /// <summary>
    /// Group the portal cards under their read: "学校门户 · 今天 14:05 读取 · 5 条" over the first card of each
    /// run, counting the cards of that read still waiting; and hand a file card its running download.
    /// </summary>
    private void DecoratePortalEntries(IReadOnlyList<InboxEntry> entries)
    {
        var perRead = entries
            .Where(e => e.Portal is { ReadId.Length: > 0, ReadAt: not null })
            .GroupBy(e => e.Portal!.ReadId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        string? previous = null;
        foreach (var entry in entries)
        {
            if (entry.Portal is not { } portal)
            {
                previous = null;
                continue;
            }

            entry.Download = DownloadOf(entry.Head);
            if (portal is { ReadId.Length: > 0, ReadAt: { } readAt } && portal.ReadId != previous)
                entry.BatchHeader = PortalText.Batch(readAt, perRead[portal.ReadId]);
            previous = portal.ReadId.Length > 0 ? portal.ReadId : null;
        }
    }
}
