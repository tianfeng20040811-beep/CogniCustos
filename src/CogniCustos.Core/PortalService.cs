using System.Collections.Concurrent;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Documents;

namespace CogniCustos.Core;

/// <summary>One scan as the interface reports it: what was read, what came out, what needs a decision.</summary>
public sealed record PortalScanOutcome(
    string SeedUrl,
    int PagesRead,
    int EventsFound,
    PortalPlanResult Plan,
    int FileCards,
    int GoneCards,
    IReadOnlyList<string> Notes)
{
    /// <summary>The read's row in portal_reads; 0 when no row was written (no database, or refused before reading).</summary>
    public long ReadId { get; init; }

    /// <summary>Why the read did not end normally; None when it read and staged.</summary>
    public PortalReadProblem Problem { get; init; }

    /// <summary>The read in numbers: the app writes its sentences from these, never from <see cref="Summary"/>.</summary>
    public PortalReadCounts Counts { get; init; } = PortalReadCounts.Zero;

    /// <summary>Requests sent, failures and redirect hops included (at most <see cref="PortalCrawler.MaxRequests"/>).</summary>
    public int Requests { get; init; }

    /// <summary>The pages that were not read, as values.</summary>
    public IReadOnlyList<PortalPageNote> PageNotes { get; init; } = [];

    /// <summary>When the read started.</summary>
    public DateTimeOffset At { get; init; }

    /// <summary>The earliest and latest date among the events this read recognised; null when it recognised none.</summary>
    public DateOnly? DatesFrom { get; init; }

    public DateOnly? DatesTo { get; init; }

    public int Cards => Plan.Cards.Count + FileCards + GoneCards;

    /// <summary>
    /// For the command line: rebuilt from the counts and the problem, each sentence once. It carries no
    /// proposal id and no address (those stay in <see cref="Notes"/>); the app writes its own sentences.
    /// </summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (PagesRead > 0)
                parts.Add(PromptLanguage.L(
                    $"读了 {PagesRead} 个页面，认出 {EventsFound} 个带日期的事件。",
                    $"Read {PagesRead} page(s) and recognised {EventsFound} dated event(s)."));

            if (ProblemSentence() is { } problem) parts.Add(problem);

            if (PagesRead > 0 && Problem != PortalReadProblem.Cancelled)
            {
                var c = Counts;
                parts.Add(c.Cards == 0
                    ? PromptLanguage.L("没有新的待确认。", "Nothing new to confirm.")
                    : PromptLanguage.L(
                        $"新的截止 {c.NewDeadlines} 条、新的日程 {c.NewEvents} 条、时间变了 {c.TimeChanged} 条、课件 {c.Files} 份、门户上不见了 {c.Gone} 条，都在待确认里。",
                        $"{c.NewDeadlines} new deadline(s), {c.NewEvents} new calendar entr(ies), {c.TimeChanged} time change(s), {c.Files} course file(s) and {c.Gone} gone from the portal wait in To confirm."));
                parts.Add(PromptLanguage.L(
                    $"没变 {c.Unchanged} 条，已在待确认 {c.AlreadyPending} 条，没有日期 {c.Undated} 条。",
                    $"{c.Unchanged} unchanged, {c.AlreadyPending} already waiting, {c.Undated} without a date."));
            }

            if (parts.Count == 0) parts.Add(PromptLanguage.L("这次没有读取。", "Nothing was read."));
            return string.Join(" ", parts);
        }
    }

    /// <summary>The problem in one sentence, command line only (the app has its own wording per problem).</summary>
    private string? ProblemSentence() => Problem switch
    {
        PortalReadProblem.NoSeed => PromptLanguage.L("还没有填写门户地址。", "No portal address has been saved."),
        PortalReadProblem.BadSeed => PromptLanguage.L("门户地址不是 http(s) 网址。", "The portal address is not an http(s) address."),
        PortalReadProblem.NotSignedIn => PromptLanguage.L("还没有登录：先点「登录门户」。", "Not signed in yet: use \"Sign in\" first."),
        PortalReadProblem.Expired => PromptLanguage.L("登录已经过期：重新登录后再读取。", "The sign-in has expired: sign in again, then read."),
        PortalReadProblem.Unreachable => PromptLanguage.L("连不上门户。", "The portal could not be reached."),
        PortalReadProblem.NotAllowed => PromptLanguage.L("门户地址还没有被允许读取。", "The portal address is not allowed yet."),
        PortalReadProblem.NothingRecognised => PromptLanguage.L(
            "读到了页面，但一条带日期的事件都没认出来：门户的页面可能改版了。",
            "Pages were read, but no dated event was recognised: the portal's pages may have changed."),
        PortalReadProblem.Partial => PromptLanguage.L(
            $"有 {PageNotes.Count} 个页面没读到，结果可能不全。",
            $"{PageNotes.Count} page(s) could not be read; the result may be incomplete."),
        PortalReadProblem.Busy => PromptLanguage.L("已经在读取了，等这一次读完。", "A read is already running; wait for it to finish."),
        PortalReadProblem.Cancelled => PromptLanguage.L("已取消，这次没有加入新的待确认。", "Cancelled; nothing new was added to To confirm."),
        PortalReadProblem.Failed => PromptLanguage.L("这次读取没有成功。", "The read did not succeed."),
        _ => null,
    };
}

/// <summary>
/// The portal as the app uses it: hold the sign-in session, read the site, extract dated events and
/// course documents, and stage one confirmation card per thing that needs a decision. The sign-in
/// window lives in the Windows-only project; this type only needs the cookies it produced.
///
/// Nothing is written to the calendar, the task list or the knowledge base here: the cards the scan
/// stages are applied by the gate's appliers, which means the same transaction and archive rules as
/// every other write in the app.
///
/// What the reader did is kept apart from what it found (<see cref="PortalReadLog"/>): one row per read,
/// one row per request (never page content), and the facts each card is drawn from.
/// </summary>
public sealed class PortalService
{
    /// <summary>128 MiB (TW, ad7a9ef): large slide decks fit; anything larger is refused with a sentence.</summary>
    public const long DefaultDownloadMaxBytes = 128L * 1024 * 1024;

    /// <summary>Requests one download may send: the wrapper page, the file, and their redirects.</summary>
    private const int DownloadRequestLimit = 12;

    private readonly PortalSession _session;
    private readonly Func<IReadOnlyList<string>> _allowedDomains;
    private readonly ITaskStore _tasks;
    private readonly IScheduleStore _schedule;
    private readonly ApprovalGate _gate;
    private readonly IKnowledgeBase? _knowledge;
    private readonly string? _filesDir;
    private readonly PortalEventStore? _store;
    private readonly IRawStore? _raw;
    private readonly Func<DateTimeOffset> _clock;
    private readonly HttpMessageHandler? _handler;

    /// <summary>Downloaded and read course files waiting for their card's approval, by payload.</summary>
    private readonly ConcurrentDictionary<string, PreparedFile> _prepared = new(StringComparer.Ordinal);

    private readonly object _loginSync = new();
    private DateTimeOffset? _expiredAt;
    private int _busy;

    /// <param name="log">Defaults to a <see cref="PortalReadLog"/> on <paramref name="databasePath"/> when that is set.</param>
    /// <param name="throttle">Defaults to a new <see cref="PortalThrottle"/> (300-500 ms, one request at a time).</param>
    /// <param name="clock">Defaults to <see cref="DateTimeOffset.Now"/>.</param>
    /// <param name="handler">Null means the real network; tests pass an in-memory portal.</param>
    public PortalService(PortalSession session, Func<IReadOnlyList<string>> allowedDomains,
        ITaskStore tasks, IScheduleStore schedule, ApprovalGate gate,
        IKnowledgeBase? knowledge = null, string? filesDirectory = null, string? databasePath = null,
        IRawStore? raw = null, PortalReadLog? log = null, PortalThrottle? throttle = null,
        Func<DateTimeOffset>? clock = null, HttpMessageHandler? handler = null)
    {
        _session = session;
        _allowedDomains = allowedDomains;
        _tasks = tasks;
        _schedule = schedule;
        _gate = gate;
        _knowledge = knowledge;
        _filesDir = filesDirectory;
        _store = databasePath is null ? null : new PortalEventStore(databasePath);
        _raw = raw;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _handler = handler;
        Log = log ?? (databasePath is null ? null : new PortalReadLog(databasePath));
        Throttle = throttle ?? new PortalThrottle();

        gate.RegisterApplier(PortalProposals.TargetFile, ApplyDownload);

        // archiving is a main-database write, so it joins the change set's own connection and
        // transaction; opening a second connection there would make SQLite report "database is locked"
        gate.RegisterTransactionalApplier(PortalProposals.TargetArchive, ApplyArchive);

        // the record keeps one semester; older rows go at start-up, without asking (they are the
        // record's own rows, not the student's content)
        try { Log?.Prune(_clock()); }
        catch { /* keeping old rows a little longer is harmless; starting must not fail on it */ }

        // a download the app did not live to finish (a crash, a power cut) leaves its file here; it was
        // never added, so it goes at start-up
        if (_filesDir is not null)
        {
            try
            {
                var incoming = Path.Combine(_filesDir, IncomingFolder);
                if (Directory.Exists(incoming)) Directory.Delete(incoming, recursive: true);
            }
            catch
            {
                // a file still open elsewhere stays until the next start; starting must not fail on it
            }
        }
    }

    /// <summary>
    /// portal-files/.incoming: a downloaded course file waits here until it is read; only then does it move
    /// into its course folder. A failed, cancelled or interrupted download leaves nothing beside the
    /// student's files.
    /// </summary>
    public const string IncomingFolder = ".incoming";

    /// <summary>The in-memory cookie jar the scan reads with (never written to disk).</summary>
    public PortalSession Session => _session;

    public DateTimeOffset? LastScanAt { get; private set; }

    public string? LastSummary { get; private set; }

    /// <summary>The portal's own record (reads, requests, card facts); null without a database.</summary>
    public PortalReadLog? Log { get; }

    /// <summary>The one throttle every portal request goes through, reads and downloads alike.</summary>
    public PortalThrottle Throttle { get; }

    /// <summary>The largest course file a download accepts.</summary>
    public long DownloadMaxBytes { get; init; } = DefaultDownloadMaxBytes;

    /// <summary>A read or a download is running; a second one gets Busy.</summary>
    public bool IsBusy => Volatile.Read(ref _busy) != 0;

    // ---------- sign-in state ----------

    /// <summary>
    /// SignedOut when the jar is empty or does not cover <paramref name="seedHost"/>; Expired once a read or a
    /// download met a sign-in page, until <see cref="SignedIn"/> or <see cref="SignOut"/> (or a read that met
    /// none); else SignedIn.
    /// </summary>
    public PortalLoginStatus LoginStatus(string? seedHost = null)
    {
        var host = HostOf(seedHost);
        var covered = host is null ? !_session.IsEmpty : _session.Covers(host, _clock());
        if (!covered) return new PortalLoginStatus(PortalSessionState.SignedOut, null, null);

        DateTimeOffset? signedInAt = _session.UpdatedAt == DateTimeOffset.MinValue ? null : _session.UpdatedAt;
        lock (_loginSync)
        {
            return _expiredAt is { } expired
                ? new PortalLoginStatus(PortalSessionState.Expired, signedInAt, expired)
                : new PortalLoginStatus(PortalSessionState.SignedIn, signedInAt, null);
        }
    }

    /// <summary>The sign-in window's cookies: replaces the session, clears Expired, writes one "sign-in" row.</summary>
    public void SignedIn(IEnumerable<PortalCookie> cookies)
    {
        var at = _clock();
        _session.Replace(cookies ?? [], at);
        lock (_loginSync) _expiredAt = null;
        WriteSessionRow("sign-in", string.Join(", ", _session.Hosts), _session.IsEmpty ? "failed" : "ok", at);
    }

    /// <summary>
    /// The sign-in window's cookies tried on the portal's own page once, before they count: one logged request
    /// ("sign-in-check") to the seed, through a session of their own (the current one is not touched).
    /// <see cref="PortalSignInCheck.Valid"/> only when the page reads as a page and not as a sign-in form.
    /// </summary>
    public async Task<PortalSignInCheck> CheckSignInAsync(string seedUrl, IEnumerable<PortalCookie> cookies,
        CancellationToken ct = default)
    {
        if (!Uri.TryCreate(seedUrl?.Trim(), UriKind.Absolute, out var seed) ||
            (seed.Scheme != Uri.UriSchemeHttp && seed.Scheme != Uri.UriSchemeHttps))
            return PortalSignInCheck.Failed;

        var probe = new PortalSession();
        probe.Replace(cookies ?? [], _clock());
        var host = seed.Host.ToLowerInvariant();
        // the student typed this address and signed in on it: that is the approval for this one request
        var reader = new PortalReader(new PortalFetcher(_handler), () => [host], probe, Throttle,
            record => Log?.Write(null, record), "sign-in-check")
        {
            Clock = _clock,
            RequestLimit = 6,
        };

        PortalResponse response;
        try
        {
            response = await reader.ReadAsync(seed.ToString(), PortalFetcher.DefaultMaxBytes, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return PortalSignInCheck.Failed;
        }

        if (response.Ok) return PortalSignInCheck.Valid;
        return response.Problem switch
        {
            PortalFetchProblem.NeedsLogin => PortalSignInCheck.NeedsLogin,
            PortalFetchProblem.Unreachable or PortalFetchProblem.Timeout => PortalSignInCheck.Unreachable,
            _ => response.Verdict == WebVerdict.NeedsLogin ? PortalSignInCheck.NeedsLogin : PortalSignInCheck.Failed,
        };
    }

    /// <summary>Empties the session, clears Expired, writes one "sign-out" row; the next read says not signed in.</summary>
    public void SignOut()
    {
        var at = _clock();
        var hosts = string.Join(", ", _session.Hosts);
        _session.Clear();
        lock (_loginSync) _expiredAt = null;
        WriteSessionRow("sign-out", hosts, "ok", at);
    }

    // ---------- reading ----------

    /// <summary>Read the portal and stage the cards (default options). Returns the reason instead of throwing.</summary>
    public Task<PortalScanOutcome> ScanAsync(string seedUrl, CancellationToken ct = default) =>
        ScanAsync(seedUrl, new PortalScanOptions(), ct);

    /// <summary>
    /// One read with a structured outcome; never throws. Order: busy guard, seed check, sign-in state, read
    /// row, a reader scoped to the seed host sharing <see cref="Throttle"/> and writing <see cref="Log"/>,
    /// the crawl (at most 24 pages and 60 requests). A cancel returns Cancelled before anything is extracted,
    /// written or staged. Staging runs without the token, so a late cancel never leaves half a batch.
    /// </summary>
    public async Task<PortalScanOutcome> ScanAsync(string seedUrl, PortalScanOptions options, CancellationToken ct = default)
    {
        options ??= new PortalScanOptions();
        var at = _clock();
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return Refused(seedUrl, PortalReadProblem.Busy, at);

        try
        {
            return await ReadOnceAsync(seedUrl, options, at, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private async Task<PortalScanOutcome> ReadOnceAsync(string seedUrl, PortalScanOptions options, DateTimeOffset at,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(seedUrl))
            return Refused(seedUrl, PortalReadProblem.NoSeed, at);

        if (!Uri.TryCreate(seedUrl.Trim(), UriKind.Absolute, out var seed) ||
            (seed.Scheme != Uri.UriSchemeHttp && seed.Scheme != Uri.UriSchemeHttps))
            return Refused(seedUrl, PortalReadProblem.BadSeed, at);

        if (LoginStatus(seed.Host).State == PortalSessionState.SignedOut)
            return Refused(seed.ToString(), PortalReadProblem.NotSignedIn, at);

        long readId = 0;
        PortalReader? reader = null;
        try
        {
            readId = Log?.BeginRead(seed.Host, at, seed.ToString()) ?? 0;
            reader = ScanReader(seed.Host, readId);
            var maxPages = Math.Clamp(options.MaxPages, 1, PortalCrawler.DefaultMaxPages);

            PortalScan crawl;
            try
            {
                crawl = await new PortalCrawler(reader, maxPages, options.Progress)
                    .ScanAsync(seed.ToString(), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Finished(Cancelled(seed, at, readId, reader.RequestsSent));
            }

            // a cancel that came after the last page still keeps everything out
            if (ct.IsCancellationRequested)
                return Finished(Cancelled(seed, at, readId, reader.RequestsSent) with { PageNotes = crawl.PageNotes });

            var neededLogin = crawl.PageNotes.Any(n => n.Problem == PortalFetchProblem.NeedsLogin);
            if (neededLogin) MarkExpired();

            if (crawl.Pages.Count == 0)
            {
                var first = crawl.PageNotes.FirstOrDefault()?.Problem ?? PortalFetchProblem.None;
                var problem = first switch
                {
                    PortalFetchProblem.NeedsLogin => PortalReadProblem.Expired,
                    PortalFetchProblem.Unreachable or PortalFetchProblem.Timeout => PortalReadProblem.Unreachable,
                    PortalFetchProblem.NotAllowed or PortalFetchProblem.InsecureRedirect => PortalReadProblem.NotAllowed,
                    _ => PortalReadProblem.Failed,
                };

                return Finished(new PortalScanOutcome(seed.ToString(), 0, 0, new PortalPlanResult([], [], 0, 0), 0, 0, crawl.Notes)
                {
                    ReadId = readId, Problem = problem, Requests = reader.RequestsSent, PageNotes = crawl.PageNotes, At = at,
                });
            }

            // the session worked for every page it was asked for
            if (!neededLogin) ClearExpired();

            var events = Extract(crawl);
            var documents = ExtractDocuments(crawl);
            KeepRaw(crawl);

            var staged = new List<PortalStagedCard>();
            var plan = await PortalProposals.StageAsync(events, _tasks, _schedule, _gate, seed.Host, CancellationToken.None)
                .ConfigureAwait(false);
            staged.AddRange(plan.Staged);

            IReadOnlyList<Proposal> fileCards = _knowledge is null
                ? []
                : PortalProposals.StageDocuments(documents, _knowledge, _gate, seed.Host, staged);

            IReadOnlyList<StoredPortalEvent> missing = _store is null
                ? []
                : _store.Record(_store.EnsureSite(seed.ToString()), events, _clock());
            var goneCards = PortalProposals.StageGone(missing, _gate, staged);

            var counts = CountsOf(staged, plan);
            if (readId > 0) Log?.SaveCards(staged.Select(s => PortalDisplay.Facts(s, readId, at)));

            // "the page may have changed" only when no calendar page showed its day grid: a month with no
            // deadlines in it is an ordinary read with nothing new (01 section 5)
            var gridSeen = crawl.Pages.Any(p => PortalCrawler.KindOf(p.Url) == PortalPageKind.Calendar && Moodle.HasDayGrid(p.Html));
            var readProblem = neededLogin ? PortalReadProblem.Expired
                : events.Count == 0 && !gridSeen ? PortalReadProblem.NothingRecognised
                : crawl.PageNotes.Count > 0 ? PortalReadProblem.Partial
                : PortalReadProblem.None;

            var dates = events
                .Select(e => DateOnly.TryParseExact(e.Due ?? e.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
                .Where(d => d is not null).Select(d => d!.Value).ToList();

            LastScanAt = _clock();
            var outcome = Finished(new PortalScanOutcome(seed.ToString(), crawl.Pages.Count, events.Count,
                plan, fileCards.Count, goneCards.Count, crawl.Notes)
            {
                ReadId = readId, Problem = readProblem, Counts = counts, Requests = reader.RequestsSent,
                PageNotes = crawl.PageNotes, At = at,
                DatesFrom = dates.Count == 0 ? null : dates.Min(), DatesTo = dates.Count == 0 ? null : dates.Max(),
            });
            LastSummary = outcome.Summary;
            return outcome;
        }
        catch (Exception ex)
        {
            // never thrown at the caller: the type name goes on the read row, the message nowhere the app shows
            return Finished(new PortalScanOutcome(seed.ToString(), 0, 0, new PortalPlanResult([], [], 0, 0), 0, 0, [])
            {
                ReadId = readId, Problem = PortalReadProblem.Failed, Requests = reader?.RequestsSent ?? 0, At = at,
            }, ex.GetType().Name);
        }
    }

    /// <summary>The facts the Inbox draws for these portal cards, by proposal id; cards without a row are left out.</summary>
    public IReadOnlyDictionary<string, PortalCardFacts> CardFacts(IEnumerable<string> proposalIds) =>
        Log?.Cards(proposalIds) ?? new Dictionary<string, PortalCardFacts>(StringComparer.Ordinal);

    /// <summary>
    /// A reader that stays on the seed's site: whatever else the allow-list holds (it is shared with web
    /// reading), a read requests only the seed host, and only while the allow-list covers it.
    /// </summary>
    private PortalReader ScanReader(string seedHost, long readId) =>
        new(new PortalFetcher(_handler), () => OnlyHost(seedHost), _session, Throttle,
            record => Log?.Write(readId > 0 ? readId : null, record), "read")
        {
            Clock = _clock,
            RequestLimit = PortalCrawler.MaxRequests,
        };

    private IReadOnlyList<string> OnlyHost(string host) =>
        _allowedDomains().Any(d => WebReader.DomainAllows(d, host)) ? [host] : [];

    /// <summary>Raw zone first (docs/PARTITION-MODEL.md §1.3): a page with no readable text has nothing to keep.</summary>
    private void KeepRaw(PortalScan crawl)
    {
        if (_raw is null) return;
        foreach (var page in crawl.Pages)
        {
            var text = HttpWebFetcher.ReadableText(page.Html);
            if (string.IsNullOrWhiteSpace(text)) continue;
            _raw.Put("portal", page.Url, text, HttpWebFetcher.TitleOf(page.Html));
        }
    }

    private static PortalReadCounts CountsOf(IReadOnlyCollection<PortalStagedCard> staged, PortalPlanResult plan)
    {
        int Made(PortalStagedKind kind) => staged.Count(s => !s.AlreadyPending && s.Kind == kind);
        return new PortalReadCounts(
            Made(PortalStagedKind.NewDeadline), Made(PortalStagedKind.NewEvent), Made(PortalStagedKind.TimeChanged),
            Made(PortalStagedKind.File), Made(PortalStagedKind.Gone),
            plan.Unchanged, staged.Count(s => s.AlreadyPending), plan.Undated);
    }

    private static PortalScanOutcome Refused(string? seedUrl, PortalReadProblem problem, DateTimeOffset at) =>
        new(seedUrl ?? string.Empty, 0, 0, new PortalPlanResult([], [], 0, 0), 0, 0, []) { Problem = problem, At = at };

    private static PortalScanOutcome Cancelled(Uri seed, DateTimeOffset at, long readId, int requests) =>
        new(seed.ToString(), 0, 0, new PortalPlanResult([], [], 0, 0), 0, 0, [])
        {
            ReadId = readId, Problem = PortalReadProblem.Cancelled, Requests = requests, At = at,
        };

    /// <summary>Closes the read row; a cancelled read records no pages, so it never counts as the last read.</summary>
    private PortalScanOutcome Finished(PortalScanOutcome outcome, string? failure = null)
    {
        if (Log is null || outcome.ReadId <= 0) return outcome;
        try
        {
            Log.FinishRead(outcome.ReadId, _clock(), outcome.PagesRead, outcome.Requests, outcome.EventsFound,
                outcome.Counts, outcome.Problem, failure);
        }
        catch
        {
            // the read's own result matters more than its row
        }

        return outcome;
    }

    private void MarkExpired()
    {
        lock (_loginSync) _expiredAt ??= _clock();
    }

    private void ClearExpired()
    {
        lock (_loginSync) _expiredAt = null;
    }

    private void WriteSessionRow(string action, string hosts, string result, DateTimeOffset at)
    {
        try
        {
            Log?.Write(null, new PortalRequestRecord(at, action, hosts, string.Empty, null, 0, result, 0));
        }
        catch
        {
            // signing in or out must not fail because the record could not be written
        }
    }

    private static string? HostOf(string? seedHost)
    {
        if (string.IsNullOrWhiteSpace(seedHost)) return null;
        var text = seedHost.Trim();
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Host.Length > 0
            ? uri.Host.ToLowerInvariant()
            : text.TrimEnd('.').ToLowerInvariant();
    }

    // ---------- downloading a course file (F6) ----------

    /// <summary>
    /// "Download and add" on a file card, off the caller's thread: download through the throttled, logged
    /// reader into portal-files/&lt;course&gt;/ (never overwriting), read it, then approve the card, whose
    /// applier imports the prepared material. On failure nothing reaches the knowledge base, the partial
    /// file is deleted and the card stays pending.
    /// </summary>
    public async Task<PortalFileOutcome> DownloadAndApproveAsync(string proposalId,
        IProgress<PortalFileProgress>? progress = null, CancellationToken ct = default)
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
            return FileFailed(PortalFileProblem.Busy, "a read or a download is running");

        try
        {
            return await DownloadOnceAsync(proposalId, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private async Task<PortalFileOutcome> DownloadOnceAsync(string proposalId, IProgress<PortalFileProgress>? progress,
        CancellationToken ct)
    {
        var proposal = _gate.Get(proposalId ?? string.Empty);
        if (proposal is null || proposal.Status != ProposalStatus.Pending)
            return FileFailed(PortalFileProblem.NotPending, "the card is not waiting");

        if (proposal.Changes.Count != 1 ||
            !string.Equals(proposal.Changes[0].Target, PortalProposals.TargetFile, StringComparison.OrdinalIgnoreCase))
            return FileFailed(PortalFileProblem.NotAFileCard, "not a course-file card");

        if (_knowledge is null || _filesDir is null)
            return FileFailed(PortalFileProblem.NoKnowledgeBase, "no knowledge base");

        var payload = proposal.Changes[0].Payload;
        if (ReadFilePayload(payload, proposal.Id) is not { } file)
            return FileFailed(PortalFileProblem.NotAFileCard, "the card has no file address");

        string? path = null;
        PreparedFile? prepared = null;
        try
        {
            progress?.Report(new PortalFileProgress("download", 0, null, 0, 0));
            var received = new Relay<long>(b => progress?.Report(new PortalFileProgress("download", b, null, 0, 0)));
            var fetched = await FetchFileAsync(file, received, ct).ConfigureAwait(false);
            if (fetched.Path is null) return FileFailed(fetched.Problem, fetched.Detail);
            path = fetched.Path;

            var size = fetched.Bytes;
            progress?.Report(new PortalFileProgress("read", size, size, 0, 0));
            var pages = new Relay<(int Done, int Total)>(p =>
                progress?.Report(new PortalFileProgress("read", size, size, p.Done, p.Total)));
            var readPath = path;
            var cache = _filesDir;
            var material = await Task.Run(() => MaterialReader.Read(readPath, cache, pages, ct), ct).ConfigureAwait(false);
            if (!material.Ok)
            {
                TryDelete(path);
                return FileFailed(ProblemOf(material.Problem), material.Problem + " " + material.Detail)
                    with { Extension = ExtensionOf(path) };
            }

            // the last point a cancel stops it: once the approval starts, it finishes
            ct.ThrowIfCancellationRequested();

            // read: out of .incoming and into its course folder, under a name nothing else has
            path = MoveIntoCourse(path, file.Course);

            progress?.Report(new PortalFileProgress("import", size, size, material.Pages.Count, material.Pages.Count));
            prepared = new PreparedFile(path, file.Title, file.Url, material);
            _prepared[payload] = prepared;
            var approved = await Task.Run(() => _gate.Approve(proposal.Id), CancellationToken.None).ConfigureAwait(false);
            _prepared.TryRemove(payload, out _);

            if (!approved.Ok)
            {
                if (prepared.Imported is null) TryDelete(path);
                return FileFailed(PortalFileProblem.Failed, approved.Content);
            }

            var document = prepared.Imported;
            return new PortalFileOutcome(true, PortalDisplay.CleanDocumentTitle(file.Title),
                document?.Pages ?? material.Pages.Count, document?.Passages ?? 0, PortalFileProblem.None, approved.Content);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (path is not null && prepared?.Imported is null) TryDelete(path);
            return FileFailed(PortalFileProblem.Cancelled, "cancelled");
        }
        catch (Exception ex)
        {
            if (path is not null && prepared?.Imported is null) TryDelete(path);
            return FileFailed(PortalFileProblem.Failed, ex.GetType().Name);
        }
        finally
        {
            _prepared.TryRemove(payload, out _);
        }
    }

    /// <summary>
    /// One course file onto disk: through a reader that stays on the portal's site (the host of the read
    /// that staged the card, else the file's own host), following Moodle's wrapper page when needed, saved
    /// as portal-files/&lt;course&gt;/&lt;name&gt; with " (2)" instead of overwriting.
    /// </summary>
    private async Task<FetchedFile> FetchFileAsync(FilePayload file, IProgress<long>? received, CancellationToken ct)
    {
        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return new FetchedFile(null, 0, PortalFileProblem.Failed, "not an http(s) address");

        var host = SiteOf(file.ProposalId, uri);
        var label = PortalDisplay.CleanDocumentTitle(file.Title);
        var reader = new PortalReader(new PortalFetcher(_handler), () => OnlyHost(host), _session, Throttle,
            record => Log?.Write(null, record with { FileName = record.FileName ?? label }), "download")
        {
            Clock = _clock,
            RequestLimit = DownloadRequestLimit,
        };

        var response = await reader.ReadAsync(uri.ToString(), DownloadMaxBytes, ct, received).ConfigureAwait(false);
        if (!response.Ok) return Failed(response);

        if (response.IsHtml)
        {
            // mod/resource/view.php answers with a wrapper page; the file itself is the link inside
            var link = PortalLinks.Extract(response.Html, response.Url)
                .FirstOrDefault(l => l.Url.ToString().Contains("pluginfile.php", StringComparison.OrdinalIgnoreCase)
                                     || PortalLinks.LooksLikeDocument(l.Url.ToString(), l.Text, out _));
            if (link is null)
                return new FetchedFile(null, 0, PortalFileProblem.NotAFile, "a page with no file link");

            response = await reader.ReadAsync(link.Url.ToString(), DownloadMaxBytes, ct, received).ConfigureAwait(false);
            if (!response.Ok) return Failed(response);
            if (response.IsHtml)
                return new FetchedFile(null, 0, PortalFileProblem.NotAFile, "the link leads to another page");
        }

        if (response.Bytes.Length == 0)
            return new FetchedFile(null, 0, PortalFileProblem.Empty, "the file is empty");

        ct.ThrowIfCancellationRequested();

        var name = PortalLinks.FileNameFor(response, "portal-file");
        if (Path.GetExtension(name).Length == 0) name += ExtensionFor(response.ContentType);
        var path = await SaveNewAsync(Path.Combine(_filesDir!, IncomingFolder), name, response.Bytes).ConfigureAwait(false);
        return new FetchedFile(path, response.Bytes.Length, PortalFileProblem.None, string.Empty);

        FetchedFile Failed(PortalResponse failed)
        {
            var problem = failed.Problem switch
            {
                PortalFetchProblem.NeedsLogin => PortalFileProblem.Expired,
                PortalFetchProblem.Unreachable or PortalFetchProblem.Timeout => PortalFileProblem.Unreachable,
                PortalFetchProblem.NotAllowed or PortalFetchProblem.InsecureRedirect => PortalFileProblem.NotAllowed,
                PortalFetchProblem.TooLarge => PortalFileProblem.TooLarge,
                PortalFetchProblem.Cancelled => PortalFileProblem.Cancelled,
                _ => failed.Verdict == WebVerdict.NeedsLogin ? PortalFileProblem.Expired : PortalFileProblem.Failed,
            };
            if (problem == PortalFileProblem.Expired) MarkExpired();
            return new FetchedFile(null, 0, problem, failed.Detail);
        }
    }

    /// <summary>The portal's site for a card: the seed host of the read that staged it, else the file's own host.</summary>
    private string SiteOf(string? proposalId, Uri url)
    {
        if (Log is not null && !string.IsNullOrEmpty(proposalId))
        {
            try
            {
                if (Log.Cards([proposalId]).TryGetValue(proposalId, out var facts) &&
                    Log.Read(facts.ReadId) is { SeedHost.Length: > 0 } read)
                    return read.SeedHost;
            }
            catch
            {
                // no record to go by: the file's own host
            }
        }

        return url.Host.ToLowerInvariant();
    }

    /// <summary>portal-files/&lt;course&gt;: one folder per course, so two courses' same-named files never meet.</summary>
    private string CourseFolder(string course)
    {
        var folder = SafeName(course);
        return folder.Length == 0 ? _filesDir! : Path.Combine(_filesDir!, folder);
    }

    /// <summary>A folder name from a course code: invalid characters replaced, never "." or "..", never a device name.</summary>
    private static string SafeName(string? text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = (text ?? string.Empty).Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var name = new string(chars).Trim().TrimEnd('.', ' ');
        if (name.Length > 60) name = name[..60].TrimEnd('.', ' ');
        if (name.All(c => c == '.')) return string.Empty;

        var stem = name.Split('.')[0].ToUpperInvariant();
        string[] devices = ["CON", "PRN", "AUX", "NUL"];
        if (devices.Contains(stem) || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(stem[3])))
            name = "_" + name;
        return name;
    }

    /// <summary>
    /// A read file from .incoming into portal-files/&lt;course&gt;/ as "name", else "name (2)"… An existing file is
    /// never replaced. Returns the new path.
    /// </summary>
    private string MoveIntoCourse(string incomingPath, string course)
    {
        var directory = CourseFolder(course);
        Directory.CreateDirectory(directory);
        var root = Path.GetFullPath(directory);
        var name = Path.GetFileName(incomingPath);
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);

        for (var i = 1; i < 1000; i++)
        {
            var candidate = Path.GetFullPath(Path.Combine(root, i == 1 ? name : $"{stem} ({i}){extension}"));
            if (!string.Equals(Path.GetDirectoryName(candidate), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new IOException("the file name leaves its folder");
            if (File.Exists(candidate)) continue;

            try
            {
                File.Move(incomingPath, candidate, overwrite: false);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // taken a moment ago
            }
        }

        throw new IOException("no free file name");
    }

    /// <summary>".pptx" for the sentence about a file with no text; null when the name has none.</summary>
    private static string? ExtensionOf(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Length is > 1 and <= 10 ? extension.ToLowerInvariant() : null;
    }

    /// <summary>Writes a new file: "name", else "name (2)", "name (3)"… An existing file is never replaced.</summary>
    private static async Task<string> SaveNewAsync(string directory, string name, byte[] bytes)
    {
        Directory.CreateDirectory(directory);
        var root = Path.GetFullPath(directory);
        var safe = Path.GetFileName(name);
        if (safe.Length == 0 || safe.All(c => c == '.')) safe = "portal-file.bin";
        var stem = Path.GetFileNameWithoutExtension(safe);
        var extension = Path.GetExtension(safe);

        for (var i = 1; i < 1000; i++)
        {
            var candidate = Path.GetFullPath(Path.Combine(root, i == 1 ? safe : $"{stem} ({i}){extension}"));
            if (!string.Equals(Path.GetDirectoryName(candidate), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new IOException("the file name leaves its folder");
            if (File.Exists(candidate)) continue;

            FileStream stream;
            try
            {
                stream = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(candidate))
            {
                continue;   // taken a moment ago
            }

            try
            {
                await using (stream) await stream.WriteAsync(bytes).ConfigureAwait(false);
                return candidate;
            }
            catch
            {
                TryDelete(candidate);
                throw;
            }
        }

        throw new IOException("no free file name");
    }

    private static PortalFileProblem ProblemOf(MaterialProblem problem) => problem switch
    {
        MaterialProblem.NoText => PortalFileProblem.NoText,
        // a text file over the reader's own limit: downloaded fine, so not "over 128 MB", only unreadable
        MaterialProblem.TooLarge => PortalFileProblem.Unreadable,
        MaterialProblem.Unsupported or MaterialProblem.Unreadable => PortalFileProblem.Unreadable,
        _ => PortalFileProblem.Failed,
    };

    private static PortalFileOutcome FileFailed(PortalFileProblem problem, string detail) =>
        new(false, null, 0, 0, problem, detail);

    private static FilePayload? ReadFilePayload(string payload, string? proposalId)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            string? Text(string name) =>
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

            var url = Text("url");
            if (string.IsNullOrWhiteSpace(url)) return null;
            return new FilePayload(url, Text("title") is { Length: > 0 } title ? title : url, Text("course") ?? string.Empty, proposalId);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* a file that cannot be deleted now is only a leftover download */ }
    }

    /// <summary>
    /// The crawled pages → the dated events. Course pages name the course and list its activities;
    /// the calendar carries the dates; an activity id links the two.
    /// </summary>
    public static IReadOnlyList<PortalEvent> Extract(PortalScan crawl)
    {
        var courses = new List<PortalCourse>();
        var events = new List<PortalEvent>();
        var upcoming = new List<PortalEvent>();
        var statuses = new Dictionary<string, (string? Date, string? Time, string? Status)>(StringComparer.Ordinal);

        foreach (var page in crawl.Pages)
        {
            switch (PortalCrawler.KindOf(page.Url))
            {
                case PortalPageKind.Course:
                    var course = Moodle.Course(page.Html, page.Url);
                    if (course is not null) courses.Add(course);
                    break;

                case PortalPageKind.Calendar:
                    events.AddRange(Moodle.CalendarMonth(page.Html, page.Url));
                    upcoming.AddRange(Moodle.CalendarUpcoming(page.Html, page.Url));
                    break;

                case PortalPageKind.Assignments when page.Url.Contains("/mod/assign/view.php", StringComparison.OrdinalIgnoreCase):
                    // an assignment page carries the exact due time and the submission status
                    var assignmentId = ActivityId(page.Url);
                    if (assignmentId is not null) statuses[assignmentId] = Moodle.AssignmentStatus(page.Html);
                    break;
            }
        }

        var courseByActivity = courses
            .SelectMany(c => c.Activities.Select(a => (a.Id, Course: c.ShortName)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.First().Course);

        var enriched = new List<PortalEvent>(events.Count);
        foreach (var e in events)
        {
            var id = ActivityId(e.Url);
            var updated = e;

            if (string.IsNullOrWhiteSpace(updated.Course) && id is not null &&
                courseByActivity.TryGetValue(id, out var name))
                updated = updated with { Course = name };

            if (id is not null)
            {
                var timed = upcoming.FirstOrDefault(u => ActivityId(u.Url) == id && u.Start is not null);
                if (timed is not null)
                    updated = updated with { Start = timed.Start, End = timed.End, DueTime = timed.Start ?? updated.DueTime };

                if (statuses.TryGetValue(id, out var status))
                {
                    updated = updated with
                    {
                        Due = status.Date ?? updated.Due,
                        DueTime = status.Time ?? updated.DueTime,
                        Status = status.Status ?? updated.Status
                    };
                }
            }

            enriched.Add(updated);
        }

        return enriched;
    }

    /// <summary>The course documents worth offering (Course Planner, schedule, teaching plan).</summary>
    public static IReadOnlyList<(string Course, PortalActivity Document)> ExtractDocuments(PortalScan crawl)
    {
        var list = new List<(string, PortalActivity)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in crawl.Pages.Where(p => PortalCrawler.KindOf(p.Url) == PortalPageKind.Course))
        {
            var course = Moodle.Course(page.Html, page.Url);
            if (course is null) continue;
            foreach (var document in Moodle.PlannerDocuments(course))
            {
                if (seen.Add(document.Url.ToString()))
                    list.Add((course.ShortName, document));
            }
        }

        return list;
    }

    /// <summary>The activity id in a Moodle URL ("…/mod/assign/view.php?id=37787" → "37787").</summary>
    public static string? ActivityId(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(url, @"[?&]id=(?<id>\d+)");
        return match.Success ? match.Groups["id"].Value : null;
    }

    // ---------- appliers: the only places a confirmed card turns into a write ----------

    /// <summary>
    /// Imports one course document into the knowledge base (citable). The app downloads and reads the file
    /// first (<see cref="DownloadAndApproveAsync"/>), so this only imports what was prepared; the gate runs it
    /// with no transaction open. A caller that approves the card directly (the ordinary confirm, the command
    /// line) gets the download here: on the thread pool, 90 seconds at most (TW 3afe9fc).
    /// </summary>
    private ToolResult ApplyDownload(string payload)
    {
        // the applier can run on the UI thread (a confirm click): the download and the PDF parse must
        // not run there, or the whole window freezes until the file is in
        try
        {
            return Task.Run(() => ApplyDownloadAsync(payload)).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            return ToolResult.Fail(PromptLanguage.L(
                "下载课件时出错：" + ex.Message, "The material could not be downloaded: " + ex.Message));
        }
    }

    private async Task<ToolResult> ApplyDownloadAsync(string payload)
    {
        if (_knowledge is null || _filesDir is null)
            return ToolResult.Fail(PromptLanguage.L("知识库没有接上，无法下载课件。", "The knowledge base is not attached; the file cannot be imported."));

        if (_prepared.TryGetValue(payload, out var prepared)) return Import(prepared);

        if (ReadFilePayload(payload, null) is not { } file)
            return ToolResult.Fail(PromptLanguage.L("卡片里没有文件地址。", "The card has no file address."));

        // through the same throttled, logged reader as "download and add"; a stuck download gives up
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var fetched = await FetchFileAsync(file, null, timeout.Token).ConfigureAwait(false);
        if (fetched.Path is null)
            return ToolResult.Fail(PromptLanguage.L("下载失败：" + fetched.Detail, "Download failed: " + fetched.Detail));

        var material = MaterialReader.Read(fetched.Path, _filesDir);
        if (!material.Ok)
        {
            TryDelete(fetched.Path);
            return ToolResult.Fail(PromptLanguage.L(
                $"读不了这个文件（{material.Problem}）：{material.Detail}",
                $"The file could not be read ({material.Problem}): {material.Detail}"));
        }

        string moved;
        try
        {
            moved = MoveIntoCourse(fetched.Path, file.Course);
        }
        catch (Exception ex)
        {
            TryDelete(fetched.Path);
            return ToolResult.Fail(PromptLanguage.L("保存课件时出错：" + ex.Message, "The material could not be saved: " + ex.Message));
        }

        var direct = new PreparedFile(moved, file.Title, file.Url, material);
        var result = Import(direct);
        if (!result.Ok) TryDelete(moved);
        return result;
    }

    private ToolResult Import(PreparedFile prepared)
    {
        try
        {
            var imported = _knowledge!.Import(new MaterialImport(
                prepared.Title, "material", prepared.Path, prepared.Material.Pages, SourceRef: prepared.Url,
                Representation: "original"));
            prepared.Imported = imported;
            return ToolResult.Ok0(PromptLanguage.L(
                $"已收进知识库：{imported.Name}（{imported.Pages} 页，{imported.Passages} 段）",
                $"Added to the knowledge base: {imported.Name} ({imported.Pages} page(s), {imported.Passages} passage(s))"));
        }
        catch (Exception ex)
        {
            return ToolResult.Fail(PromptLanguage.L("知识库写入失败：" + ex.Message, "The knowledge base write failed: " + ex.Message));
        }
    }

    /// <summary>Archive the task or block an event became; the row stays, it is only hidden.</summary>
    private static ToolResult ApplyArchive(Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var title = doc.RootElement.GetProperty("title").GetString() ?? string.Empty;
        if (title.Length == 0) return ToolResult.Fail("title is required");

        var taskId = IdOf(conn, tx, "tasks", title);
        if (taskId is not null)
            return SqliteTaskStore.Archive(conn, tx, taskId.Value, "gone from the portal", null)
                ? ToolResult.Ok0(PromptLanguage.L($"已归档任务 #{taskId}：{title}", $"Task #{taskId} archived: {title}"))
                : ToolResult.Fail(PromptLanguage.L($"任务 #{taskId} 归档失败", $"Task #{taskId} could not be archived"));

        var blockId = IdOf(conn, tx, "schedule_blocks", title);
        if (blockId is not null)
            return SqliteScheduleStore.Archive(conn, tx, blockId.Value, "gone from the portal", null)
                ? ToolResult.Ok0(PromptLanguage.L($"已归档日程 #{blockId}：{title}", $"Block #{blockId} archived: {title}"))
                : ToolResult.Fail(PromptLanguage.L($"日程 #{blockId} 归档失败", $"Block #{blockId} could not be archived"));

        return ToolResult.Ok0(PromptLanguage.L("没有找到这条记录，可能已经处理过。", "No matching row was found; it may already be handled."));
    }

    /// <summary>The id of the live row with this title in <paramref name="table"/> (tasks or schedule_blocks).</summary>
    private static int? IdOf(Microsoft.Data.Sqlite.SqliteConnection conn, Microsoft.Data.Sqlite.SqliteTransaction tx,
        string table, string title)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT id FROM {table} WHERE title = $t AND archived_at IS NULL LIMIT 1;";
        cmd.Parameters.AddWithValue("$t", title);
        return cmd.ExecuteScalar() is { } found ? Convert.ToInt32(found) : null;
    }

    private static string ExtensionFor(string contentType)
    {
        var type = (contentType ?? string.Empty).ToLowerInvariant();
        if (type.Contains("pdf")) return ".pdf";
        if (type.Contains("wordprocessingml")) return ".docx";
        if (type.Contains("presentationml")) return ".pptx";
        if (type.Contains("spreadsheetml")) return ".xlsx";
        if (type.Contains("zip")) return ".zip";
        if (type.Contains("text/plain")) return ".txt";
        return ".bin";
    }

    /// <summary>What a file card's payload says: where the file is, what it is called, which course it belongs to.</summary>
    private sealed record FilePayload(string Url, string Title, string Course, string? ProposalId);

    /// <summary>A file on disk (or why there is none); <see cref="Detail"/> is for the command line and the log.</summary>
    private sealed record FetchedFile(string? Path, long Bytes, PortalFileProblem Problem, string Detail);

    /// <summary>A downloaded, read course file waiting for its card's approval; <see cref="Imported"/> is set by the applier.</summary>
    private sealed class PreparedFile(string path, string title, string url, MaterialText material)
    {
        public string Path { get; } = path;

        public string Title { get; } = title;

        public string Url { get; } = url;

        public MaterialText Material { get; } = material;

        public KnowledgeDocument? Imported { get; set; }
    }

    /// <summary>Reports on the caller's own thread, at once (a <see cref="Progress{T}"/> would post it later).</summary>
    private sealed class Relay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
