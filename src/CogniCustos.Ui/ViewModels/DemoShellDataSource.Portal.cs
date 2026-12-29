using System.Globalization;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The demo's school portal (plan section 十.3): a made-up Moodle at elearning.example.edu with made-up courses
/// and titles, so the settings card, the portal cards and the reading record can be looked at and tested without
/// a network. It behaves like the real one where the interface can tell: a read reports its pages as it goes,
/// stages the five cards of the approved mockup (a second read finds them still waiting), stops before staging
/// anything when cancelled, and writes one record row per request; a download goes through its stages and the
/// card then leaves To confirm. Every host, course and title here is ASCII and invented.
/// </summary>
public sealed partial class DemoShellDataSource
{
    internal const string PortalDemoHost = "elearning.example.edu";
    internal const string PortalDemoSeed = "https://elearning.example.edu/my/";

    /// <summary>How the next demo read ends; the screenshot states pick one.</summary>
    internal enum PortalDemoRead { News, NoChange, Offline, NotRecognised, Expired, Partial }

    private sealed record DemoPortalCard(string Ref, PortalCardKind Kind, string Title, string Course, string? Activity,
        int? DueInDays, string? DueTime, int? OldDueInDays, PortalSubmission Submission);

    private sealed record DemoPortalStaged(DemoPortalCard Card, string ReadId, DateTime ReadAt);

    // the five cards of the approved mockup (frame 2), dated from today so the demo never goes stale
    private static readonly DemoPortalCard[] PortalDemoCards =
    [
        new("demo-portal-1", PortalCardKind.NewDeadline, "Essay 1", "ABC101", "assignment", 4, "23:59", null, PortalSubmission.NotSubmitted),
        new("demo-portal-2", PortalCardKind.TimeChanged, "Lab Report 3", "DEF204", "assignment", 7, "17:00", 3, PortalSubmission.NotSubmitted),
        new("demo-portal-3", PortalCardKind.NewDeadline, "Quiz 2", "ABC101", "test", 10, null, null, PortalSubmission.Unknown),
        new("demo-portal-4", PortalCardKind.File, "Course Planner.pdf", "ABC101", null, null, null, null, PortalSubmission.Unknown),
        new("demo-portal-5", PortalCardKind.Gone, "Reading Log 1", "DEF204", null, null, null, null, PortalSubmission.Unknown),
    ];

    // what one read goes through (query values masked, as the real record keeps them)
    private static readonly string[] PortalDemoPages =
    [
        "/my/", "/calendar/view.php?view=month", "/calendar/view.php?view=upcoming", "/course/view.php?id=…",
        "/mod/assign/view.php?id=…", "/mod/quiz/view.php?id=…", "/mod/resource/view.php?id=…",
    ];

    private string _portalSeed = PortalDemoSeed;
    private PortalLoginState _portalLogin = PortalLoginState.SignedOut;
    private DateTime? _portalSignedInAt;
    private bool _portalBrowserData = true;
    private DateTime? _portalLastReadAt = DateTime.Today.AddDays(-1).AddHours(14).AddMinutes(5);
    private int _portalLastPages = 7;
    private bool _portalBusy;
    private int _portalReads;
    private int _portalGeneration;
    private readonly List<DemoPortalStaged> _portalPending = [];
    private readonly HashSet<string> _portalDecided = new(StringComparer.Ordinal);
    private readonly List<PortalAccessRow> _portalLog = YesterdaysPortalLog();

    /// <summary>The pause between two pages (and two download steps), so the progress can be watched; zero runs at once.</summary>
    public TimeSpan PortalPageDelay { get; set; } = TimeSpan.FromMilliseconds(120);

    /// <summary>How the next read ends (screenshot states).</summary>
    internal PortalDemoRead PortalNextRead { get; set; } = PortalDemoRead.News;

    /// <summary>A read waits after this page until it is cancelled (the "reading" screenshot); 0: never.</summary>
    internal int PortalHoldAtPage { get; set; }

    /// <summary>A download waits on its fourth page until it is cancelled (the download screenshot).</summary>
    internal bool PortalHoldDownload { get; set; }

    /// <summary>45's 1-2: the screenshots of a computer without the WebView2 Runtime.</summary>
    internal bool PortalNoWebView2 { get; set; }

    public bool WebView2Installed() => !PortalNoWebView2;

    // ---------- hooks for the screenshot states and the tests ----------

    /// <summary>The demo's own start: the address saved, signed out after a restart (the browser folder is still there), read yesterday.</summary>
    internal void PortalDemoReturning()
    {
        PortalDemoQuiet();
        _portalSeed = PortalDemoSeed;
        _portalLogin = PortalLoginState.SignedOut;
        _portalSignedInAt = null;
        _portalBrowserData = true;
        _portalLastReadAt = DateTime.Today.AddDays(-1).AddHours(14).AddMinutes(5);
        _portalLastPages = 7;
        _portalPending.Clear();
        _portalDecided.Clear();
        _portalLog.Clear();
        _portalLog.AddRange(YesterdaysPortalLog());
    }

    /// <summary>A first start: no address, never signed in or read, nothing in the record.</summary>
    internal void PortalDemoFresh()
    {
        PortalDemoReturning();
        _portalSeed = string.Empty;
        _portalBrowserData = false;
        _portalLastReadAt = null;
        _portalLastPages = 0;
        _portalLog.Clear();
    }

    /// <summary>Signed in today at 14:02, the screenshots' clock.</summary>
    internal void PortalDemoSignedIn()
    {
        PortalDemoReturning();
        var at = DateTime.Today.AddHours(14).AddMinutes(2);
        _portalLogin = PortalLoginState.SignedIn;
        _portalSignedInAt = at;
        Log(at, "sign-in", "/login/index.php", null, "ok");
    }

    /// <summary>Drops a held read or download (their results are ignored) and runs the next ones at once.</summary>
    internal void PortalDemoQuiet()
    {
        _portalGeneration++;
        _portalBusy = false;
        PortalHoldAtPage = 0;
        PortalHoldDownload = false;
        PortalNoWebView2 = false;
        PortalNextRead = PortalDemoRead.News;
        PortalPageDelay = TimeSpan.Zero;
    }

    // ---------- the portal as IShellDataSource sees it ----------

    public string PortalSeedUrl() => _portalSeed.Length > 0 ? _portalSeed : PortalDemoSeed;

    public string? SetPortalSeedUrl(string url)
    {
        if (!Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return Localizer.Get("Portal.Error.BadAddress");
        _portalSeed = uri.ToString();
        return null;
    }

    public PortalStatusInfo PortalStatus() => new(true, _portalSeed, PortalDemoSeed, _portalLogin, _portalSignedInAt,
        _portalBrowserData, _portalLastReadAt, _portalLastPages, _portalBusy);

    /// <summary>The demo has no sign-in window: it signs in at once, the way the real one ends after "完成登录".</summary>
    public Task<PortalSignInResult> PortalSignInAsync(CancellationToken ct)
    {
        if (_portalSeed.Length == 0) return Task.FromResult(new PortalSignInResult(PortalSignInOutcome.NoSeed));
        if (_portalBusy) return Task.FromResult(new PortalSignInResult(PortalSignInOutcome.Busy));
        if (ct.IsCancellationRequested) return Task.FromResult(new PortalSignInResult(PortalSignInOutcome.Cancelled));

        var at = DateTime.Now;
        _portalLogin = PortalLoginState.SignedIn;
        _portalSignedInAt = at;
        _portalBrowserData = true;
        Log(at, "sign-in", "/login/index.php", null, "ok");
        return Task.FromResult(new PortalSignInResult(PortalSignInOutcome.SignedIn, at));
    }

    public Task<PortalSignOutResult> PortalSignOutAsync()
    {
        _portalLogin = PortalLoginState.SignedOut;
        _portalSignedInAt = null;
        _portalBrowserData = false;
        Log(DateTime.Now, "sign-out", string.Empty, null, "ok");
        return Task.FromResult(new PortalSignOutResult(PortalSignOutOutcome.Cleared));
    }

    public async Task<PortalReadResult> PortalReadAsync(IProgress<PortalReadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var started = DateTime.Now;
        if (_portalSeed.Length == 0) return Ended(started, 0, PortalProblem.NoSeed, PortalNextStep.SaveSeed);
        if (_portalLogin == PortalLoginState.SignedOut) return Ended(started, 0, PortalProblem.NotSignedIn, PortalNextStep.SignIn);
        if (_portalLogin == PortalLoginState.Expired) return Ended(started, 0, PortalProblem.Expired, PortalNextStep.SignIn);
        if (_portalBusy) return Ended(started, 0, PortalProblem.Busy, PortalNextStep.None);

        _portalBusy = true;
        var generation = _portalGeneration;
        var readId = (++_portalReads).ToString(CultureInfo.InvariantCulture);
        var outcome = PortalNextRead;
        var pages = 0;
        try
        {
            if (outcome == PortalDemoRead.Offline)
            {
                Log(DateTime.Now, "read", PortalDemoPages[0], null, "unreachable");
                return Ended(started, 0, PortalProblem.Offline, PortalNextStep.Retry, readId);
            }

            var planned = outcome switch
            {
                PortalDemoRead.NotRecognised => 3,
                PortalDemoRead.Expired => 2,
                PortalDemoRead.Partial => 5,
                _ => PortalDemoPages.Length,
            };
            for (var page = 1; page <= planned; page++)
            {
                await Pause(ct).ConfigureAwait(true);
                if (generation != _portalGeneration) return Ended(started, pages, PortalProblem.Cancelled, PortalNextStep.None, readId);
                Log(DateTime.Now, "read", PortalDemoPages[page - 1], null, "ok");
                pages = page;
                progress?.Report(new PortalReadProgress(page, ShellViewModel.PortalMaxPages));
                if (PortalHoldAtPage == page) await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(true);
            }

            if (generation != _portalGeneration) return Ended(started, pages, PortalProblem.Cancelled, PortalNextStep.None, readId);
            _portalLastReadAt = DateTime.Now;
            _portalLastPages = pages;

            switch (outcome)
            {
                case PortalDemoRead.Expired:
                    Log(DateTime.Now, "read", PortalDemoPages[2], null, "needs-login");
                    _portalLogin = PortalLoginState.Expired;
                    return Ended(started, pages, PortalProblem.Expired, PortalNextStep.SignIn, readId);
                case PortalDemoRead.NotRecognised:
                    return Ended(started, pages, PortalProblem.PageNotRecognised, PortalNextStep.None, readId);
                case PortalDemoRead.NoChange:
                    return new PortalReadResult(readId, DateTime.Now, pages, ShellViewModel.PortalMaxPages, 0, 6,
                        0, 0, 0, 0, 6, 0, PortalProblem.None, PortalNextStep.None);
            }

            var missed = 0;
            if (outcome == PortalDemoRead.Partial)
            {
                Log(DateTime.Now, "read", PortalDemoPages[5], null, "http-error");
                Log(DateTime.Now, "read", PortalDemoPages[6], null, "http-error");
                missed = 2;
            }

            var (fresh, changed, files, gone, already) = Stage(readId, DateTime.Now);
            return new PortalReadResult(readId, DateTime.Now, pages, ShellViewModel.PortalMaxPages, missed, 9,
                fresh, changed, files, gone, 9 - fresh - changed - files - gone - already, already,
                missed > 0 ? PortalProblem.Partial : PortalProblem.None, PortalNextStep.None);
        }
        catch (OperationCanceledException)
        {
            // cancelled before the cards were made: nothing is staged (a read dropped by a reset leaves no row)
            if (generation == _portalGeneration)
                Log(DateTime.Now, "read", PortalDemoPages[Math.Min(pages, PortalDemoPages.Length - 1)], null, "cancelled");
            return Ended(started, pages, PortalProblem.Cancelled, PortalNextStep.None, readId);
        }
        finally
        {
            if (generation == _portalGeneration) _portalBusy = false;
        }
    }

    public async Task<PortalDownloadResult> PortalDownloadAsync(CardItem item, IProgress<PortalDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var staged = _portalPending.FirstOrDefault(p => p.Card.Ref == item.Ref);
        if (staged is not { Card.Kind: PortalCardKind.File }) return new PortalDownloadResult(false, null, 0, PortalProblem.Failed);
        if (_portalLogin != PortalLoginState.SignedIn) return new PortalDownloadResult(false, null, 0, PortalProblem.Expired);
        if (_portalBusy) return new PortalDownloadResult(false, null, 0, PortalProblem.Busy);

        _portalBusy = true;
        var generation = _portalGeneration;
        try
        {
            const long size = 846_000;
            const int pages = 12;
            for (var step = 1; step <= 4; step++)
            {
                await Pause(ct).ConfigureAwait(true);
                progress?.Report(new PortalDownloadProgress(PortalDownloadStage.Downloading, size * step / 4, size, 0, 0));
            }

            for (var page = 1; page <= pages; page++)
            {
                if (PortalHoldDownload && page == 4) await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(true);
                await Pause(ct).ConfigureAwait(true);
                progress?.Report(new PortalDownloadProgress(PortalDownloadStage.Reading, size, size, page, pages));
            }

            progress?.Report(new PortalDownloadProgress(PortalDownloadStage.Adding, size, size, pages, pages));
            await Pause(ct).ConfigureAwait(true);
            if (generation != _portalGeneration) return new PortalDownloadResult(false, null, 0, PortalProblem.Cancelled);

            _portalPending.Remove(staged);
            _portalDecided.Add(staged.Card.Ref);
            Log(DateTime.Now, "download", "/pluginfile.php/…", staged.Card.Title, "ok");
            return new PortalDownloadResult(true, staged.Card.Title, pages, PortalProblem.None)
            {
                SavedPath = System.IO.Path.Combine(PortalFiles().Courses[0].Folder, staged.Card.Title + ".pdf"),
            };
        }
        catch (OperationCanceledException)
        {
            return new PortalDownloadResult(false, null, 0, PortalProblem.Cancelled);
        }
        finally
        {
            if (generation == _portalGeneration) _portalBusy = false;
        }
    }

    public IReadOnlyList<PortalAccessRow> PortalAccessLog(int count) =>
        _portalLog.OrderByDescending(r => r.At).Take(Math.Max(0, count)).ToList();

    public bool ClearPortalAccessLog()
    {
        _portalLog.Clear();
        return true;
    }

    // design 39, Z3: made-up stored texts (3 mails, 1 web page) for the two steps; design 55 tests add files (R29)
    private ReadTextInfo _readText = new(3, 1);

    /// <summary>What the stored texts come to; a test may set files from mail too.</summary>
    public ReadTextInfo StoredReadText
    {
        get => _readText;
        set => _readText = value;
    }

    public ReadTextInfo ReadTextStored() => _readText with { Copies = UpgradeCopy is null ? 0 : 1 };

    public ReadTextClearResult ClearReadText(string marker)
    {
        var cleared = _readText;
        _readText = new ReadTextInfo(0, 0, FilesKept: cleared.FilesKept);
        _portalLog.Add(new PortalAccessRow(DateTime.Now, "clear-read", "", "", cleared.Total.ToString(System.Globalization.CultureInfo.InvariantCulture), "ok"));
        var copies = UpgradeCopy is null ? 0 : 1;
        var left = copies == 1 && DeleteUpgradeCopy() is not null ? 1 : 0;
        return new ReadTextClearResult(true, false, cleared.Mails, cleared.Pages, cleared.Files, cleared.FileBytes, cleared.FilesKept, Copies: copies - left, CopiesLeft: left);
    }

    // ---------- the cards ----------

    /// <summary>The waiting portal cards, newest read first, as the bridge groups them (one read's cards together).</summary>
    private IEnumerable<CardItem> PortalRows() =>
        _portalPending.OrderByDescending(p => p.ReadAt).Select(PortalRow);

    private static CardItem PortalRow(DemoPortalStaged staged)
    {
        var card = staged.Card;
        var today = DateTime.Today;
        var info = new PortalCardInfo(card.Kind, card.Title, card.Course, card.Activity,
            card.DueInDays is { } due ? today.AddDays(due) : null, card.DueTime, null,
            card.OldDueInDays is { } old ? today.AddDays(old) : null, null, card.Submission,
            staged.ReadId, staged.ReadAt);
        // the row's own text is what confirming would write, as the details dialog lists it
        return new CardItem(RenderLine(card), string.Empty, tag: Localizer.Get("Portal.Tag"))
        {
            Ref = card.Ref,
            Heading = card.Title,
            Portal = info,
        };
    }

    private static string StoredTitle(DemoPortalCard card) => $"{card.Course} · {card.Title}";

    private static string RenderLine(DemoPortalCard card)
    {
        var due = card.DueInDays is { } days ? RenderDate(DateTime.Today.AddDays(days)) : string.Empty;
        return card.Kind switch
        {
            PortalCardKind.TimeChanged => string.Format(Localizer.Get("Demo.Portal.Render.Move"), StoredTitle(card), due),
            PortalCardKind.File => string.Format(Localizer.Get("Demo.Portal.Render.File"), card.Title),
            PortalCardKind.Gone => string.Format(Localizer.Get("Demo.Portal.Render.Archive"), StoredTitle(card)),
            _ => string.Format(Localizer.Get("Demo.Portal.Render.Task"), StoredTitle(card), due),
        };
    }

    private static string RenderDate(DateTime date) => string.Format(Localizer.Get("Demo.Portal.Render.Date"),
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StudyPlanText.Weekday(date));

    /// <summary>
    /// Confirming or ignoring a portal card: it leaves the demo's list, so reading the boards again does not bring
    /// it back. A confirmed deadline becomes a task, as the real gate writes one; null for any other row.
    /// </summary>
    private string? PortalDecided(CardItem item, bool confirmed)
    {
        var staged = _portalPending.FirstOrDefault(p => p.Card.Ref == item.Ref);
        if (staged is null) return null;
        _portalPending.Remove(staged);
        _portalDecided.Add(staged.Card.Ref);
        if (!confirmed || staged.Card.DueInDays is not { } days) return null;

        var title = StoredTitle(staged.Card);
        var due = DateTime.Today.AddDays(days);
        var existing = DemoTasks.FindIndex(t => t.Title == title);
        if (existing >= 0) DemoTasks[existing] = DemoTasks[existing] with { Due = due };
        else AddTask(title, due);
        return null;
    }

    /// <summary>Stage the mockup's cards: new ones join To confirm, ones still waiting are counted, decided ones stay decided.</summary>
    private (int Fresh, int Changed, int Files, int Gone, int Already) Stage(string readId, DateTime at)
    {
        int fresh = 0, changed = 0, files = 0, gone = 0, already = 0;
        foreach (var card in PortalDemoCards)
        {
            if (_portalDecided.Contains(card.Ref)) continue;
            if (_portalPending.Any(p => p.Card.Ref == card.Ref))
            {
                already++;
                continue;
            }

            _portalPending.Add(new DemoPortalStaged(card, readId, at));
            switch (card.Kind)
            {
                case PortalCardKind.TimeChanged: changed++; break;
                case PortalCardKind.File: files++; break;
                case PortalCardKind.Gone: gone++; break;
                default: fresh++; break;
            }
        }

        return (fresh, changed, files, gone, already);
    }

    private static PortalReadResult Ended(DateTime at, int pages, PortalProblem problem, PortalNextStep next, string readId = "") =>
        new(readId, at, pages, ShellViewModel.PortalMaxPages, 0, 0, 0, 0, 0, 0, 0, 0, problem, next);

    private async Task Pause(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (PortalPageDelay > TimeSpan.Zero) await Task.Delay(PortalPageDelay, ct).ConfigureAwait(true);
    }

    private void Log(DateTime at, string action, string path, string? file, string result) =>
        _portalLog.Add(new PortalAccessRow(at, action, PortalDemoHost, path, file, result));

    /// <summary>Yesterday's read in the record: the sign-in, a redirect, the pages, and a link to another site that was not followed.</summary>
    private static List<PortalAccessRow> YesterdaysPortalLog()
    {
        var day = DateTime.Today.AddDays(-1);
        PortalAccessRow Row(int hour, int minute, int second, string action, string path, string result, string host = PortalDemoHost) =>
            new(day.AddHours(hour).AddMinutes(minute).AddSeconds(second), action, host, path, null, result);

        return
        [
            Row(13, 58, 0, "read", "", "refused-signed-out"), // design 39, Z1: a refused read leaves one row
            Row(14, 2, 0, "sign-in", "/login/index.php", "ok"),
            Row(14, 5, 1, "read", "/my/", "redirect"),
            Row(14, 5, 2, "read", "/my/courses.php", "ok"),
            Row(14, 5, 3, "read", "/calendar/view.php?view=month", "ok"),
            Row(14, 5, 4, "read", "/calendar/view.php?view=upcoming", "ok"),
            Row(14, 5, 5, "read", "/course/view.php?id=…", "ok"),
            Row(14, 5, 6, "read", "/mod/assign/view.php?id=…", "ok"),
            Row(14, 5, 7, "read", "/o/oauth2/auth?client_id=…", "not-allowed", "accounts.example.com"),
            Row(14, 5, 8, "read", "/mod/quiz/view.php?id=…", "ok"),
            Row(14, 5, 9, "read", "/mod/resource/view.php?id=…", "ok"),
        ];
    }
}
