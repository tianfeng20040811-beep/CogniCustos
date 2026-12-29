using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// The school portal through the bridge (plan section 十.3). Core does the work and answers in values
/// (<see cref="PortalScanOutcome"/>, <see cref="PortalFileOutcome"/>, <see cref="PortalLoginStatus"/>); this
/// part maps them onto the shell's own records, and the shell writes every sentence from its Lang keys.
///
/// Threads: reads and downloads run on the thread pool (<see cref="Task.Run(Func{Task})"/>), and their progress
/// is handed to the shell's <see cref="IProgress{T}"/> as it comes (the shell's Progress posts it to the UI
/// thread). <see cref="Localizer"/> is only asked on the UI thread: in synchronous members, and in the
/// synchronous start of <see cref="PortalSignInAsync"/>. Settings are written only after an await that
/// resumes on the UI thread, never from the pool.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>Pre-fills the address box while nothing is saved: the course site the portal reader was written against.</summary>
    private const string DefaultPortalSeed = "https://elearning.usm.my/sidang2627/my/";

    private int _portalSigningIn;
    private int _portalSigningOut;

    /// <summary>
    /// The sign-in window's browser folder: %LOCALAPPDATA%\CogniCustos\portal-profile, or the folder a check
    /// passes to the constructor. It is always named portal-profile, the only name that is ever deleted.
    /// </summary>
    public string PortalProfileDirectory { get; }

    /// <summary>Opens the sign-in window. The sample check puts a made-up window here (no WebView2, loopback only).</summary>
    internal Func<PortalLoginOptions, CancellationToken, Task<PortalLoginResult>> PortalLoginWindow { get; set; } =
        WebView2PortalLogin.RunAsync;

    // ---------- address and state ----------

    /// <summary>The saved portal address, or the suggested one while none is saved (it pre-fills the box).</summary>
    public string PortalSeedUrl()
    {
        var saved = SavedPortalSeed();
        return saved.Length > 0 ? saved : DefaultPortalSeed;
    }

    /// <summary>
    /// Saves the portal address: https, or http on this computer only (the made-up portal of the check and of
    /// --portal-fake). Null on success, else the one sentence the settings card shows.
    /// </summary>
    public string? SetPortalSeedUrl(string url)
    {
        if (!TryPortalAddress(url, out var uri)) return Localizer.Get("Portal.Error.BadAddress");

        var settings = SettingsStore.Load(_rt.SettingsPath);
        SettingsStore.Save(_rt.SettingsPath, settings with { PortalSeedUrl = uri.ToString() });
        return null;
    }

    /// <summary>What the settings card shows: the address, the sign-in state for the address's site, the last read.</summary>
    public PortalStatusInfo PortalStatus()
    {
        var saved = SavedPortalSeed();
        var login = TryPortalAddress(saved, out var seed)
            ? _rt.Portal.LoginStatus(seed.Host)
            : new PortalLoginStatus(PortalSessionState.SignedOut, null, null);

        PortalReadRow? last = null;
        try
        {
            last = _rt.Portal.Log?.LastWithPages();
        }
        catch (Exception ex)
        {
            Note("status", ex.GetType().Name);   // the card then says "not read yet"; the read itself is unaffected
        }

        return new PortalStatusInfo(
            Available: true,
            SavedSeed: saved,
            SuggestedSeed: DefaultPortalSeed,
            Login: login.State switch
            {
                PortalSessionState.SignedIn => PortalLoginState.SignedIn,
                PortalSessionState.Expired => PortalLoginState.Expired,
                _ => PortalLoginState.SignedOut,
            },
            SignedInAt: login.State == PortalSessionState.SignedOut ? null : login.SignedInAt?.LocalDateTime,
            HasBrowserData: Directory.Exists(PortalProfileDirectory) || KeptSignInFiles().Any(File.Exists),
            LastReadAt: last?.StartedAt.LocalDateTime,
            LastReadPages: last?.PagesRead ?? 0,
            Busy: _rt.Portal.IsBusy || Volatile.Read(ref _portalSigningIn) != 0 || Volatile.Read(ref _portalSigningOut) != 0);
    }

    // ---------- signing in and out ----------

    /// <summary>
    /// Where the kept sign-in lives (TW ccb1e40): the data folder, sealed with DPAPI for this Windows user. Written
    /// at 完成登录; deleted by 退出并清除 and when a read or a download meets the portal's sign-in page.
    /// </summary>
    // the settings folder, not the data folder: a data-folder move copies the data folder, and a copy of
    // the sign-in there would survive a sign-out (the data folder's old file is still read and cleared)
    private string PortalCookiePath => PortalCookieStore.PathFor(_rt.ConfigRoot);

    private string OldPortalCookiePath => PortalCookieStore.PathFor(_rt.Root);

    /// <summary>
    /// Puts the kept sign-in back into memory when the jar is empty (at start-up and before a read), so signing
    /// in is needed only when the site rejects it. It is not a sign-in: no row in the record, and the time the
    /// card shows is when those cookies were saved.
    /// </summary>
    private void RestorePortalSession()
    {
        if (!_rt.Portal.Session.IsEmpty) return;

        var saved = PortalCookieStore.Load(PortalCookiePath);
        if (saved.Count == 0 && File.Exists(OldPortalCookiePath))
        {
            // kept by an earlier build in the data folder: move it to the settings folder once
            saved = PortalCookieStore.Load(OldPortalCookiePath);
            if (saved.Count > 0) PortalCookieStore.Save(PortalCookiePath, saved);
            PortalCookieStore.Clear(OldPortalCookiePath);
            if (saved.Count == 0) return;
        }
        else if (saved.Count == 0)
        {
            return;
        }

        DateTimeOffset savedAt;
        try
        {
            savedAt = new DateTimeOffset(File.GetLastWriteTime(PortalCookiePath));
        }
        catch (Exception)
        {
            savedAt = DateTimeOffset.Now;
        }

        _rt.Portal.Session.Replace(saved, savedAt);
    }

    /// <summary>
    /// Every place a kept sign-in can be: the data folder it is written to, and the settings folder, where a copy
    /// stays when the data folder is moved away from its default place (DataHome.MoveData leaves the old folder).
    /// </summary>
    private IEnumerable<string> KeptSignInFiles() =>
        new[] { PortalCookiePath, OldPortalCookiePath }.Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Deletes the kept sign-in: at 退出并清除, and when the site answered with its sign-in page (the cookies are dead).</summary>
    private void ForgetKeptSignIn()
    {
        foreach (var path in KeptSignInFiles()) PortalCookieStore.Clear(path);
    }

    /// <summary>
    /// Opens the sign-in window on the saved address, in the interface language. On 完成登录 the cookies go into
    /// the session (one "sign-in" row in the record) and are kept between runs, and the portal's site is allowed
    /// for reading; a window that ends any other way changes nothing. Cancelling <paramref name="ct"/> closes the
    /// window.
    /// </summary>
    /// <summary>Design 21, Y3: the waiting line in the portal card brings the sign-in window back.</summary>
    public void BringPortalLoginToFront() => WebView2PortalLogin.BringToFront();

    public async Task<PortalSignInResult> PortalSignInAsync(CancellationToken ct)
    {
        if (!TryPortalAddress(SavedPortalSeed(), out var seed)) return new PortalSignInResult(PortalSignInOutcome.NoSeed);
        if (_rt.Portal.IsBusy || Volatile.Read(ref _portalSigningOut) != 0)
            return new PortalSignInResult(PortalSignInOutcome.Busy);
        if (Interlocked.CompareExchange(ref _portalSigningIn, 1, 0) != 0)
            return new PortalSignInResult(PortalSignInOutcome.Busy);

        try
        {
            // worded here, on the UI thread: the window gets plain strings in the interface language
            var texts = new PortalLoginTexts(
                Localizer.Get("Portal.Login.Title"), Localizer.Get("Portal.Login.Hint"), Localizer.Get("Portal.Login.Starting"),
                Localizer.Get("Portal.Login.Done"), Localizer.Get("Portal.Login.Cancel"));

            PortalLoginResult login;
            try
            {
                login = await PortalLoginWindow(new PortalLoginOptions(seed.ToString(), PortalProfileDirectory, texts), ct);
            }
            catch (OperationCanceledException)
            {
                return new PortalSignInResult(PortalSignInOutcome.Cancelled);
            }

            // cookie names and paths, or why the window failed: the developer trace only, never the app
            if (login.Diagnostics.Length > 0) Note("sign-in", login.End + " " + login.Diagnostics);

            switch (login.End)
            {
                case PortalLoginEnd.SignedIn:
                    break;
                case PortalLoginEnd.Cancelled:
                    return new PortalSignInResult(PortalSignInOutcome.Cancelled);
                case PortalLoginEnd.Closed:
                    return new PortalSignInResult(PortalSignInOutcome.Closed);
                case PortalLoginEnd.Unsupported:
                    return new PortalSignInResult(PortalSignInOutcome.Unsupported);
                case PortalLoginEnd.WindowFailed:
                    return new PortalSignInResult(PortalSignInOutcome.WindowFailed);
                default:
                    return new PortalSignInResult(PortalSignInOutcome.NoCookies);
            }

            // cookies that do not cover the portal's site cannot read it: the session it has stays as it was
            var probe = new PortalSession();
            probe.Replace(login.Cookies);
            if (!probe.Covers(seed.Host)) return new PortalSignInResult(PortalSignInOutcome.NoCookies);

            // 完成登录 only counts once the portal's own page opens with these cookies (01 section 5)
            PortalSignInCheck check;
            try
            {
                check = await Task.Run(() => _rt.Portal.CheckSignInAsync(seed.ToString(), login.Cookies, ct), CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return new PortalSignInResult(PortalSignInOutcome.Cancelled);
            }

            if (check != PortalSignInCheck.Valid)
            {
                Note("sign-in", "check " + check);
                return new PortalSignInResult(check switch
                {
                    PortalSignInCheck.NeedsLogin => PortalSignInOutcome.Rejected,
                    PortalSignInCheck.Unreachable => PortalSignInOutcome.Offline,
                    _ => PortalSignInOutcome.NotConfirmed,
                });
            }

            _rt.Portal.SignedIn(login.Cookies);
            // kept between runs (TW ccb1e40): DPAPI, this Windows user only; 退出并清除 deletes it again
            PortalCookieStore.Save(PortalCookiePath, login.Cookies);
            // signing in is this site's approval: the reader never requests a site that is not allowed
            _rt.WebSources.Allow(seed.Host);

            var at = _rt.Portal.LoginStatus(seed.Host).SignedInAt?.LocalDateTime ?? DateTime.Now;
            // design 03, DR-4 and DR-6: a sign-in that worked starts the reminders over and lets today's daily read run now
            _portalJustSignedIn = true;
            _rt.Portal.DailySignedIn(DateTimeOffset.Now);
            return new PortalSignInResult(PortalSignInOutcome.SignedIn, at);
        }
        finally
        {
            Volatile.Write(ref _portalSigningIn, 0);
        }
    }

    /// <summary>
    /// Forgets the session (one "sign-out" row), deletes the kept sign-in and the sign-in window's browser folder. Refused while
    /// the window is open. A folder the browser still holds is deleted at the next start
    /// (<see cref="AppSettings.PortalProfilePendingDelete"/>). The allow-list keeps the site: web reading
    /// shares it.
    /// </summary>
    public async Task<PortalSignOutResult> PortalSignOutAsync()
    {
        if (Volatile.Read(ref _portalSigningIn) != 0 || WebView2PortalLogin.IsOpen)
            return new PortalSignOutResult(PortalSignOutOutcome.WindowOpen);

        Interlocked.Increment(ref _portalSigningOut);
        try
        {
            var clear = await WebView2PortalLogin.ClearProfileAsync(PortalProfileDirectory);

            // only a folder that is not the sign-in window's own comes back Refused: nothing is changed then
            if (clear == PortalProfileClear.Refused)
                throw new InvalidOperationException("the browser folder is not one this app may delete");

            _rt.Portal.SignOut();
            // the kept sign-in goes too, at once: it is a plain file, never held by the browser
            ForgetKeptSignIn();

            // DR-2: signing out and clearing turns the daily read off too
            var settings = SettingsStore.Load(_rt.SettingsPath) with { PortalDailyRead = false };
            SettingsStore.Save(_rt.SettingsPath, settings);
            if (clear == PortalProfileClear.InUse)
            {
                SettingsStore.Save(_rt.SettingsPath, settings with { PortalProfilePendingDelete = true });
                return new PortalSignOutResult(PortalSignOutOutcome.ClearedAfterRestart);
            }

            if (settings.PortalProfilePendingDelete)
                SettingsStore.Save(_rt.SettingsPath, settings with { PortalProfilePendingDelete = false });
            return new PortalSignOutResult(PortalSignOutOutcome.Cleared);
        }
        finally
        {
            Interlocked.Decrement(ref _portalSigningOut);
        }
    }

    /// <summary>
    /// At start-up: a browser folder that was in use at the last sign-out is deleted now. One quick try; when
    /// it is still in use the flag stays for the next start.
    /// </summary>
    private void ClearPendingPortalProfile()
    {
        try
        {
            if (!SettingsStore.Load(_rt.SettingsPath).PortalProfilePendingDelete) return;

            var clear = WebView2PortalLogin.ClearProfileAsync(PortalProfileDirectory, attempts: 1).GetAwaiter().GetResult();
            if (clear == PortalProfileClear.InUse) return;

            var settings = SettingsStore.Load(_rt.SettingsPath);
            SettingsStore.Save(_rt.SettingsPath, settings with { PortalProfilePendingDelete = false });
        }
        catch (Exception ex)
        {
            Note("start", ex.GetType().Name);   // starting must not fail on a leftover folder
        }
    }

    // ---------- reading ----------

    /// <summary>
    /// One read of the saved address on the thread pool: the portal's own site only, at most 96 pages and 240
    /// requests, 300-500 ms between requests. Pages read are reported as they come. Every problem comes back
    /// in the result; a cancelled read stages nothing.
    /// </summary>
    public Task<PortalReadResult> PortalReadAsync(IProgress<PortalReadProgress>? progress = null,
        CancellationToken ct = default) => ReadPortalAsync(progress, ct, PortalTrigger.Manual);

    /// <summary>The daily read (design 03, F15): the same read, marked automatic in the record (DR-8).</summary>
    public Task<PortalReadResult> PortalAutoReadAsync(IProgress<PortalReadProgress>? progress = null,
        CancellationToken ct = default) => ReadPortalAsync(progress, ct, PortalTrigger.Auto);

    private async Task<PortalReadResult> ReadPortalAsync(IProgress<PortalReadProgress>? progress, CancellationToken ct, string trigger)
    {
        var started = DateTime.Now;
        var seed = SavedPortalSeed();
        if (seed.Length == 0)
        {
            PortalReadLog.Refusal(_rt.Portal.Log, "read", null, "refused-no-address", DateTimeOffset.Now); // design 39, Z1
            return ReadEnded(started, PortalProblem.NoSeed, PortalNextStep.SaveSeed);
        }

        if (Volatile.Read(ref _portalSigningIn) != 0 || Volatile.Read(ref _portalSigningOut) != 0)
        {
            PortalReadLog.Refusal(_rt.Portal.Log, "read", seed, "refused-signing", DateTimeOffset.Now);
            return ReadEnded(started, PortalProblem.Busy, PortalNextStep.None);
        }

        RestorePortalSession();

        var pages = progress is null
            ? null
            : new PortalRelay<PortalCrawlProgress>(p => progress.Report(new PortalReadProgress(p.PagesRead, p.MaxPages) { Known = p.Known }));

        PortalScanOutcome outcome;
        try
        {
            outcome = await Task.Run(() => _rt.Portal.ScanAsync(seed, new PortalScanOptions(pages, Trigger: trigger), ct), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return ReadEnded(started, PortalProblem.Cancelled, PortalNextStep.None);
        }
        catch (Exception ex)
        {
            // Core answers in values; a throw is a fault, said in the app as "that did not work"
            Note("read", ex.GetType().Name);
            return ReadEnded(started, PortalProblem.Failed, PortalNextStep.Retry);
        }

        if (outcome.Problem == PortalReadProblem.Expired) ForgetKeptSignIn();

        var (problem, next) = Mapped(outcome.Problem);
        var counts = outcome.Counts;
        return new PortalReadResult(
            outcome.ReadId > 0 ? outcome.ReadId.ToString(CultureInfo.InvariantCulture) : string.Empty,
            outcome.At == default ? started : outcome.At.LocalDateTime,
            outcome.PagesRead, PortalCrawler.DefaultMaxPages, outcome.PageNotes.Count, outcome.EventsFound,
            counts.NewDeadlines + counts.NewEvents, counts.TimeChanged, counts.Files, counts.Gone,
            counts.Unchanged, counts.AlreadyPending,
            problem, next)
        {
            DatesFrom = outcome.DatesFrom?.ToDateTime(TimeOnly.MinValue),
            DatesTo = outcome.DatesTo?.ToDateTime(TimeOnly.MinValue),
            Declined = counts.Declined,
            SkippedOverdue = counts.SkippedOverdue,
            SkippedSubmitted = counts.SkippedSubmitted,
            GoneHeld = counts.GoneHeld,
            Submitted = counts.Submitted,
            OtherCourses = counts.OtherCourses,
            PagesLeft = outcome.PagesLeft,
            CoursesNotFound = outcome.CoursesNotFound,
            CoursesSeen = outcome.CoursesSeen,
        };
    }

    /// <summary>Core's reason → the shell's problem and its one button (work order §2.9).</summary>
    private static (PortalProblem Problem, PortalNextStep Next) Mapped(PortalReadProblem problem) => problem switch
    {
        PortalReadProblem.None => (PortalProblem.None, PortalNextStep.None),
        PortalReadProblem.NoSeed or PortalReadProblem.BadSeed => (PortalProblem.NoSeed, PortalNextStep.SaveSeed),
        PortalReadProblem.NotSignedIn => (PortalProblem.NotSignedIn, PortalNextStep.SignIn),
        PortalReadProblem.Expired => (PortalProblem.Expired, PortalNextStep.SignIn),
        PortalReadProblem.Unreachable => (PortalProblem.Offline, PortalNextStep.Retry),
        // signing in allows the portal's site again
        PortalReadProblem.NotAllowed => (PortalProblem.NotAllowed, PortalNextStep.SignIn),
        PortalReadProblem.NothingRecognised => (PortalProblem.PageNotRecognised, PortalNextStep.None),
        PortalReadProblem.Partial => (PortalProblem.Partial, PortalNextStep.None),
        PortalReadProblem.Busy => (PortalProblem.Busy, PortalNextStep.None),
        PortalReadProblem.Cancelled => (PortalProblem.Cancelled, PortalNextStep.None),
        _ => (PortalProblem.Failed, PortalNextStep.Retry),
    };

    private static PortalReadResult ReadEnded(DateTime at, PortalProblem problem, PortalNextStep next) =>
        new(string.Empty, at, 0, PortalCrawler.DefaultMaxPages, 0, 0, 0, 0, 0, 0, 0, 0, problem, next);

    // ---------- "下载并收录" on a file card ----------

    /// <summary>
    /// Downloads the card's course file, reads it and adds it to the knowledge base on the thread pool, then
    /// approves the card. A failure leaves the card waiting and nothing in the knowledge base.
    /// </summary>
    public async Task<PortalDownloadResult> PortalDownloadAsync(CardItem item, IProgress<PortalDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (item is null || string.IsNullOrEmpty(item.Ref)) return new PortalDownloadResult(false, null, 0, PortalProblem.Failed);
        if (Volatile.Read(ref _portalSigningIn) != 0 || Volatile.Read(ref _portalSigningOut) != 0)
            return new PortalDownloadResult(false, null, 0, PortalProblem.Busy);

        var reference = item.Ref;
        var relay = progress is null
            ? null
            : new PortalRelay<PortalFileProgress>(p => progress.Report(new PortalDownloadProgress(p.Stage switch
            {
                "read" => PortalDownloadStage.Reading,
                "import" => PortalDownloadStage.Adding,
                _ => PortalDownloadStage.Downloading,
            }, p.Bytes, p.TotalBytes, p.Page, p.Pages)));

        PortalFileOutcome outcome;
        try
        {
            outcome = await Task.Run(() => _rt.Portal.DownloadAndApproveAsync(reference, relay, ct), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return new PortalDownloadResult(false, null, 0, PortalProblem.Cancelled);
        }
        catch (Exception ex)
        {
            Note("download", ex.GetType().Name);
            return new PortalDownloadResult(false, null, 0, PortalProblem.Failed);
        }

        if (outcome.Ok) return new PortalDownloadResult(true, outcome.Name, outcome.Pages, PortalProblem.None) { SavedPath = outcome.SavedPath };

        Note("download", outcome.Problem + " " + outcome.Detail);
        if (outcome.Problem == PortalFileProblem.Expired) ForgetKeptSignIn();
        return new PortalDownloadResult(false, null, 0, outcome.Problem switch
        {
            PortalFileProblem.Expired => PortalProblem.Expired,
            PortalFileProblem.Unreachable => PortalProblem.Offline,
            PortalFileProblem.NotAllowed => PortalProblem.NotAllowed,
            PortalFileProblem.TooLarge => PortalProblem.TooLarge,
            PortalFileProblem.NotAFile => PortalProblem.NotAFile,
            // an empty file has no text either; "try again" would only fail the same way
            PortalFileProblem.NoText or PortalFileProblem.Empty or PortalFileProblem.Unreadable => PortalProblem.NoText,
            PortalFileProblem.Cancelled => PortalProblem.Cancelled,
            PortalFileProblem.Busy => PortalProblem.Busy,
            _ => PortalProblem.Failed,
        }) { Extension = outcome.Extension };
    }

    // ---------- the reading record ----------

    /// <summary>
    /// The newest rows of the portal's request record (newest first): never page content. A record that
    /// cannot be read throws, so the privacy section says it could not load instead of "nothing yet".
    /// </summary>
    public IReadOnlyList<PortalAccessRow> PortalAccessLog(int count)
    {
        if (count <= 0 || _rt.Portal.Log is not { } log) return [];
        return log.Recent(count)
            .Select(r => new PortalAccessRow(r.At.LocalDateTime, r.Action, r.Host, r.Path, r.FileName, r.Result, r.Auto, r.Chat))
            .ToList();
    }

    public bool HasUpgradeBackup => _rt.HasUpgradeBackup;

    /// <summary>Design 39, Z3 (R1).</summary>
    public ReadTextInfo ReadTextStored()
    {
        var counts = _rt.ReadTextStored();
        return new ReadTextInfo(counts.Mails, counts.Pages, counts.Files, counts.FileBytes, counts.FilesKept, counts.Copies); // design 55, R29
    }

    /// <summary>Design 39, Z3 (R2, R5).</summary>
    public ReadTextClearResult ClearReadText(string marker)
    {
        var outcome = _rt.ClearReadText(marker);
        var c = outcome.Cleared;
        return new ReadTextClearResult(outcome.Ok, outcome.Busy, c.Mails, c.Pages, c.Files, c.FileBytes, c.FilesKept, outcome.Left, c.Copies, c.CopiesLeft); // design 55, R29
    }

    /// <summary>清空记录: every request row goes; the last read and the waiting cards' facts stay.</summary>
    public bool ClearPortalAccessLog()
    {
        if (_rt.Portal.Log is not { } log) return false;
        try
        {
            log.ClearRequests();
            return true;
        }
        catch (Exception ex)
        {
            Note("clear-record", ex.GetType().Name);
            return false;
        }
    }

    // ---------- portal cards in To confirm ----------

    private static bool IsPortalProposal(Proposal proposal) =>
        string.Equals(proposal.Tag, PortalProposals.Tag, StringComparison.Ordinal);

    /// <summary>A row of a portal card (its facts are on it), or a row whose proposal carries the portal's tag.</summary>
    private bool IsPortalItem(CardItem item) =>
        item.Portal is not null
        || (!string.IsNullOrEmpty(item.Ref) && _rt.Gate.Get(item.Ref) is { } proposal && IsPortalProposal(proposal));

    /// <summary>
    /// What each waiting portal card draws, read once per call: the facts Core kept when the read staged it,
    /// else (a card staged before schema 13, or by the command line) what its one change says.
    /// </summary>
    private Dictionary<string, PortalCardInfo> PortalCardInfos(IReadOnlyList<Proposal> pending)
    {
        var result = new Dictionary<string, PortalCardInfo>(StringComparer.Ordinal);
        var portal = pending.Where(IsPortalProposal).ToList();
        if (portal.Count == 0) return result;

        IReadOnlyDictionary<string, PortalCardFacts> facts;
        try
        {
            facts = _rt.Portal.CardFacts(portal.Select(p => p.Id));
        }
        catch (Exception ex)
        {
            Note("cards", ex.GetType().Name);   // the cards still show, from their own payloads
            facts = new Dictionary<string, PortalCardFacts>(StringComparer.Ordinal);
        }

        foreach (var proposal in portal)
            result[proposal.Id] = facts.TryGetValue(proposal.Id, out var known) ? CardInfoOf(known) : FallbackCardInfo(proposal);
        return result;
    }

    /// <summary>
    /// The order To confirm shows: as the gate lists them (newest first), except that the cards of one read
    /// stay together, at the place of that read's newest card, in the order the read staged them.
    /// </summary>
    private static List<Proposal> InboxOrder(IReadOnlyList<Proposal> pending, IReadOnlyDictionary<string, PortalCardInfo> portal,
        IReadOnlyDictionary<string, MailFacts>? mail = null)
    {
        // a portal read's cards and a mail read's cards each stay together ("m" keeps the two numberings apart)
        string? ReadOf(Proposal p) =>
            portal.TryGetValue(p.Id, out var info) && info.ReadId.Length > 0 ? info.ReadId
            : mail is not null && mail.TryGetValue(p.Id, out var facts) ? "m" + facts.ReadId.ToString(CultureInfo.InvariantCulture)
            : null;

        var byRead = pending
            .Where(p => ReadOf(p) is not null)
            .GroupBy(p => ReadOf(p)!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Reverse().OrderBy(p => p.CreatedAt).ToList(), StringComparer.Ordinal);

        var ordered = new List<Proposal>(pending.Count);
        var placed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var proposal in pending)
        {
            if (placed.Contains(proposal.Id)) continue;
            if (ReadOf(proposal) is { } read)
            {
                foreach (var member in byRead[read])
                {
                    if (placed.Add(member.Id)) ordered.Add(member);
                }

                continue;
            }

            placed.Add(proposal.Id);
            ordered.Add(proposal);
        }

        return ordered;
    }

    /// <summary>
    /// One portal card's rows: the line that confirming would write (the details dialog lists it), the
    /// tag in the interface language, the cleaned title as the heading, and the facts. The dry run decides
    /// whether it can be confirmed; its own words (and the file note) are not shown.
    /// </summary>
    private static IEnumerable<CardItem> PortalRows(Proposal proposal, ProposalPreview preview, PortalCardInfo info)
    {
        var tag = Localizer.Get("Portal.Tag");
        var card = info with { CanConfirm = preview.Ok };
        for (var i = 0; i < preview.Changes.Count; i++)
        {
            var change = preview.Changes[i];
            yield return new CardItem(change.Line, string.Empty, change.Label, null, tag)
            {
                Ref = proposal.Id,
                Heading = i == 0 ? card.Title : null,
                Portal = card,
            };
        }
    }

    private static PortalCardInfo CardInfoOf(PortalCardFacts facts) => new(
        facts.Kind switch
        {
            PortalStagedKind.NewEvent => PortalCardKind.NewEvent,
            PortalStagedKind.TimeChanged => PortalCardKind.TimeChanged,
            PortalStagedKind.File => PortalCardKind.File,
            PortalStagedKind.Gone => PortalCardKind.Gone,
            PortalStagedKind.Mismatch => PortalCardKind.Mismatch,
            PortalStagedKind.Submitted => PortalCardKind.Submitted,
            _ => PortalCardKind.NewDeadline,
        },
        facts.Title,
        string.IsNullOrWhiteSpace(facts.Course) ? null : facts.Course.Trim(),
        facts.Activity switch
        {
            PortalEventKind.Assignment => "assignment",
            PortalEventKind.Test => "test",
            PortalEventKind.Class => "class",
            _ => null,
        },
        ParseDue(facts.Due), ClockText(facts.DueTime), ClockText(facts.EndTime),
        ParseDue(facts.OldDue), ClockText(facts.OldTime),
        facts.Status switch
        {
            "submitted" => PortalSubmission.Submitted,
            "not-submitted" => PortalSubmission.NotSubmitted,
            _ => PortalSubmission.Unknown,
        },
        facts.ReadId > 0 ? facts.ReadId.ToString(CultureInfo.InvariantCulture) : string.Empty,
        facts.ReadId > 0 && facts.UpdatedAt != DateTimeOffset.MinValue ? facts.UpdatedAt.LocalDateTime : null)
    {
        Note = (PortalCardNote)(int)facts.Note,
        MineDue = ParseDue(facts.MineDue),
        MineTime = ClockText(facts.MineTime),
    };

    /// <summary>A card with no facts row: the kind from its target, the title and dates from its payload; no course, no read.</summary>
    private static PortalCardInfo FallbackCardInfo(Proposal proposal)
    {
        // a deadline card carries its calendar entry first and its task second (TW 886f9fc): the task says
        // what the card is, so a card staged without facts is still drawn as a deadline, not as a class
        var change = proposal.Changes.FirstOrDefault(c =>
                         string.Equals(c.Target, BuiltinTools.TargetTasksAdd, StringComparison.OrdinalIgnoreCase))
                     ?? proposal.Changes.FirstOrDefault();
        var target = (change?.Target ?? string.Empty).ToLowerInvariant();
        var kind = target switch
        {
            PlannerTools.TargetScheduleAdd => PortalCardKind.NewEvent,
            BuiltinTools.TargetTasksUpdate or PlannerTools.TargetScheduleUpdate => PortalCardKind.TimeChanged,
            PortalProposals.TargetFile => PortalCardKind.File,
            PortalProposals.TargetArchive => PortalCardKind.Gone,
            BuiltinTools.TargetTasksComplete => PortalCardKind.Submitted,
            _ => PortalCardKind.NewDeadline,
        };
        var calendar = target is PlannerTools.TargetScheduleAdd or PlannerTools.TargetScheduleUpdate;

        string? title = null, due = null, start = null, end = null;
        try
        {
            using var doc = JsonDocument.Parse(change?.Payload ?? "{}");
            string? Text(string name) =>
                doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;

            title = Text("title");
            due = calendar ? Text("date") : Text("due");
            start = calendar ? Text("start") : null;
            end = calendar ? Text("end") : null;
        }
        catch (JsonException)
        {
            // a payload that cannot be read still gets a card: the proposal's own title stands in
        }

        title = string.IsNullOrWhiteSpace(title) ? StoredTitles.ShowCard(proposal.Title) : title;
        title = kind == PortalCardKind.File ? PortalDisplay.CleanDocumentTitle(title) : PortalDisplay.CleanTitle(title, null);
        return new PortalCardInfo(kind, title, null, null,
            kind is PortalCardKind.File or PortalCardKind.Gone ? null : ParseDue(due), ClockText(start), ClockText(end),
            null, null, PortalSubmission.Unknown, string.Empty, null);
    }

    private static string? ClockText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    // ---------- helpers ----------

    private string SavedPortalSeed() => (SettingsStore.Load(_rt.SettingsPath).PortalSeedUrl ?? string.Empty).Trim();

    /// <summary>https; http only on this computer (the made-up portal); never an address with a user name in it.</summary>
    private static bool TryPortalAddress(string? text, out Uri uri)
    {
        uri = null!;
        if (!Uri.TryCreate((text ?? string.Empty).Trim(), UriKind.Absolute, out var parsed) || parsed.Host.Length == 0)
            return false;
        if (parsed.UserInfo.Length > 0) return false;
        if (parsed.Scheme != Uri.UriSchemeHttps && !(parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback)) return false;

        uri = parsed;
        return true;
    }

    /// <summary>The bridge's own notes (exception types, window diagnostics): the developer trace, never the app's screens.</summary>
    private static void Note(string what, string detail) => Trace.WriteLine($"[portal] {what}: {detail}");

    /// <summary>Hands a report on at once, on the thread that made it (the shell's own Progress posts it to the UI).</summary>
    private sealed class PortalRelay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
