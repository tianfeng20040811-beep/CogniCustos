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

    /// <summary>Pages the guard of one read left out (12-29).</summary>
    public int PagesLeft { get; init; }

    /// <summary>Courses the student asked for that the portal does not show, and the courses it does show (12-29).</summary>
    public IReadOnlyList<string> CoursesNotFound { get; init; } = [];

    public IReadOnlyList<string> CoursesSeen { get; init; } = [];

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
                    $"Read {PagesRead} page(s) and recognised {EventsFound} dated event(s).",
                    $"{PagesRead} halaman dibaca dan {EventsFound} item bertarikh ditemui."));

            if (ProblemSentence() is { } problem) parts.Add(problem);
            if (PagesLeft > 0)
                parts.Add(PromptLanguage.L($"还有 {PagesLeft} 页没读，到了一次读取的上限。", $"{PagesLeft} more page(s) were not read: one read stops there.",
                    $"{PagesLeft} halaman lagi tidak dibaca kerana had satu bacaan telah dicapai."));
            if (CoursesNotFound.Count > 0)
                parts.Add(PromptLanguage.L($"门户上没有找到：{string.Join("、", CoursesNotFound)}。", $"Not found on the portal: {string.Join(", ", CoursesNotFound)}.",
                    $"Tidak ditemui di portal: {string.Join(", ", CoursesNotFound)}."));

            if (PagesRead > 0 && Problem != PortalReadProblem.Cancelled)
            {
                var c = Counts;
                parts.Add(c.Cards == 0
                    ? PromptLanguage.L("没有新的待确认。", "Nothing new to confirm.")
                    : PromptLanguage.L(
                        $"新的截止 {c.NewDeadlines} 条、新的日程 {c.NewEvents} 条、时间变了 {c.TimeChanged} 条、课件 {c.Files} 份、门户上不见了 {c.Gone} 条，都在待确认里。",
                        $"{c.NewDeadlines} new deadline(s), {c.NewEvents} new calendar entr(ies), {c.TimeChanged} time change(s), {c.Files} course file(s) and {c.Gone} gone from the portal wait in To confirm.",
                        $"{c.NewDeadlines} tarikh akhir baharu, {c.NewEvents} entri kalendar baharu, {c.TimeChanged} perubahan masa, {c.Files} fail kursus dan {c.Gone} item yang tiada lagi di portal sedang menunggu di Pengesahan."));
                if (c.Submitted > 0)
                    parts.Add(PromptLanguage.L($"另有 {c.Submitted} 条门户上已经提交，问要不要标成做完。",
                        $"{c.Submitted} already submitted on the portal: the card asks whether to mark the task as done.",
                    $"{c.Submitted} item sudah dihantar di portal: kadnya bertanya sama ada tugas itu hendak ditandakan selesai."));
                parts.Add(PromptLanguage.L(
                    $"没变 {c.Unchanged} 条，已在待确认 {c.AlreadyPending} 条，没有日期 {c.Undated} 条。",
                    $"{c.Unchanged} unchanged, {c.AlreadyPending} already waiting, {c.Undated} without a date.",
                    $"{c.Unchanged} item tidak berubah, {c.AlreadyPending} item sudah menunggu, {c.Undated} item tanpa tarikh."));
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
            $"{PageNotes.Count} page(s) could not be read; the result may be incomplete.",
            $"{PageNotes.Count} halaman tidak dapat dibaca; hasilnya mungkin tidak lengkap."),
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
public sealed partial class PortalService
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
    private readonly PortalLedger? _ledger;

    // one at a time: a read's flow and a decision on a card never interleave
    private readonly SemaphoreSlim _flowLock = new(1, 1);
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
        _ledger = databasePath is null ? null : new PortalLedger(databasePath);
        _raw = raw;
        _clock = clock ?? (() => DateTimeOffset.Now);
        _handler = handler;
        Log = log ?? (databasePath is null ? null : new PortalReadLog(databasePath));
        Throttle = throttle ?? new PortalThrottle();

        gate.RegisterApplier(PortalProposals.TargetFile, ApplyDownload);

        // archiving is a main-database write, so it joins the change set's own connection and
        // transaction; opening a second connection there would make SQLite report "database is locked"
        gate.RegisterTransactionalApplier(PortalProposals.TargetArchive, ApplyArchive);

        // a "gone" card from before this version names a title, not an event: archiving by title could hit another task of
        // that name, so it is withdrawn once (GN-6); the next read asks again properly
        if (_ledger is not null)
        {
            try
            {
                foreach (var old in gate.Pending().Where(p => p.Tag == PortalProposals.Tag && p.Changes.Count == 1
                                                              && p.Changes[0].Target == PortalProposals.TargetArchive
                                                              && !p.Changes[0].Payload.Contains("\"event\"", StringComparison.Ordinal)).ToList())
                {
                    if (!gate.Reject(old.Id).Ok) continue;
                    _ledger.EnsureCard(old.Id, null, PortalStagedKind.Gone, old.Title, DateTimeOffset.Now);
                    _ledger.SetState(old.Id, "dropped", null, DateTimeOffset.Now);
                }
            }
            catch
            {
                // starting must not fail on an old card
            }
        }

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

    private async Task<PortalFlowResult> RunFlowAsync(Uri seed, long readId, DateTimeOffset at, PortalExtraction read, bool metLogin,
        IReadOnlyList<(string Course, PortalActivity Document)> documents, Func<string?, bool>? elsewhere)
    {
        if (_store is null || _ledger is null) return new PortalFlowResult([], PortalReadCounts.Zero);
        var siteId = _store.EnsureSite(seed.ToString());
        var tasks = await _tasks.ListAsync(CancellationToken.None).ConfigureAwait(false);
        var blocks = await _schedule.ListRangeAsync("0000-01-01", "9999-12-31", CancellationToken.None).ConfigureAwait(false);
        await _flowLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return new PortalFlow(_gate, _ledger, _knowledge).Run(new PortalFlowInput(siteId, readId, at, read, metLogin, documents,
                seed.Host, tasks, blocks) { Elsewhere = elsewhere });
        }
        finally
        {
            _flowLock.Release();
        }
    }

    // ---------- the student's decision on a card (design 03, 3.3, 3.7) ----------

    /// <summary>
    /// The card's main button through the gate: 加入, 改成新时间, 改成门户的, 归档 (a course file goes through
    /// <see cref="DownloadAndApproveAsync"/>). A "gone" card confirmed leaves its event unlinked.
    /// </summary>
    public PortalDecisionOutcome Confirm(string proposalId)
    {
        _flowLock.Wait();
        try
        {
            if (_gate.Get(proposalId) is not { Status: ProposalStatus.Pending }) return new(false, PortalDecisionProblem.NotWaiting, "not waiting");
            var card = _ledger?.Card(proposalId);
            var result = _gate.Approve(proposalId);
            if (!result.Ok) return new(false, PortalDecisionProblem.Failed, result.Content);
            if (card is not null && _ledger is not null)
            {
                _ledger.SetState(proposalId, "confirmed", null, _clock());
                if (card is { Kind: PortalStagedKind.Gone, EventId: { } gone }) _ledger.SetLink(gone, null, null);
            }

            return new(true, PortalDecisionProblem.None, result.Content);
        }
        finally
        {
            _flowLock.Release();
        }
    }

    /// <summary>
    /// The card's second button, remembered on its event (DM-2): 不加入 and 不下载 as declined, 保持原时间 as kept-time,
    /// 保持我的 links the task and keeps its time, 保留 marks the item kept. A card from before this version is only dropped.
    /// </summary>
    public PortalDecisionOutcome Decline(string proposalId)
    {
        _flowLock.Wait();
        try
        {
            if (_gate.Get(proposalId) is not { Status: ProposalStatus.Pending } proposal)
                return new(false, PortalDecisionProblem.NotWaiting, "not waiting");
            var card = _ledger?.Card(proposalId);
            var result = _gate.Reject(proposalId);
            if (!result.Ok) return new(false, PortalDecisionProblem.Failed, result.Content);
            if (_ledger is null || card is null) return new(true, PortalDecisionProblem.None, result.Content);

            var now = _clock();
            if (card.EventId is not { } eventId)
            {
                _ledger.SetState(proposalId, "dropped", null, now);
                return new(true, PortalDecisionProblem.None, result.Content);
            }

            var (due, time, task) = PayloadValue(proposal);
            switch (card.Kind)
            {
                case PortalStagedKind.NewDeadline or PortalStagedKind.NewEvent:
                    _ledger.Decide(eventId, "declined", due, time, now);
                    _ledger.SetState(proposalId, "declined", "student", now);
                    break;
                case PortalStagedKind.TimeChanged:
                    _ledger.Decide(eventId, "kept-time", due, time, now);
                    _ledger.SetState(proposalId, "declined", "student", now);
                    break;
                case PortalStagedKind.Mismatch:
                    // "keep mine": the task is linked, its own time stays, and the card has nothing left to offer
                    if (task is { } linked) _ledger.SetLink(eventId, linked, null);
                    _ledger.Decide(eventId, "kept-time", due, time, now);
                    _ledger.SetState(proposalId, "dropped", null, now);
                    break;
                case PortalStagedKind.Gone:
                    _ledger.Decide(eventId, "kept", null, null, now);
                    _ledger.SetState(proposalId, "kept", null, now);
                    break;
                case PortalStagedKind.Submitted:
                    // design 48, 4-7: "not yet" is about this card only; the event was asked about, so it is not asked again
                    _ledger.SetState(proposalId, "kept", null, now);
                    break;
                case PortalStagedKind.File:
                    _ledger.Decide(eventId, "declined", null, null, now);
                    _ledger.SetState(proposalId, "declined", "student", now);
                    break;
            }

            return new(true, PortalDecisionProblem.None, result.Content);
        }
        finally
        {
            _flowLock.Release();
        }
    }

    /// <summary>
    /// Design 48, 4-3: a confirmed portal card taken back, never while a read is comparing (the gate notes the decision on the event in
    /// the same transaction, <see cref="PortalWrites.Undone"/>).
    /// </summary>
    public UndoOutcome Undo(string proposalId, IReadOnlyCollection<int>? alsoThese = null)
    {
        _flowLock.Wait();
        try
        {
            return _gate.Undo(proposalId, alsoThese);
        }
        finally
        {
            _flowLock.Release();
        }
    }

    private static (string? Due, string? Time, int? Task) PayloadValue(Proposal proposal)
    {
        try
        {
            using var doc = JsonDocument.Parse(proposal.Changes.FirstOrDefault()?.Payload ?? "{}");
            var root = doc.RootElement;
            string? T(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int? task = root.TryGetProperty("task", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : null;
            return (T("due"), T("time"), task);
        }
        catch (JsonException)
        {
            return (null, null, null);
        }
    }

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
    /// the crawl (at most 96 pages and 240 requests). A cancel returns Cancelled before anything is extracted,
    /// written or staged. Staging runs without the token, so a late cancel never leaves half a batch.
    /// </summary>
    public async Task<PortalScanOutcome> ScanAsync(string seedUrl, PortalScanOptions options, CancellationToken ct = default)
    {
        options ??= new PortalScanOptions();
        var at = _clock();
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            PortalReadLog.Refusal(Log, "read", seedUrl, "refused-busy", at);
            return Refused(seedUrl, PortalReadProblem.Busy, at);
        }

        try
        {
            return await ReadOnceAsync(seedUrl, options, at, ct).ConfigureAwait(false);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    /// <summary>The courses a read showed: their names for the folders (real portal check, 12-06), and which of them the portal has now.</summary>
    private Dictionary<string, string> TakeCourses(PortalScan crawl)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            names = crawl.Pages.Where(p => PortalCrawler.KindOf(p.Url) == PortalPageKind.Course)
                .Select(p => Moodle.Course(p.Html, p.Url)).Where(c => c is not null)
                .GroupBy(c => c!.ShortName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First()!.Title, StringComparer.OrdinalIgnoreCase);
            if (names.Count > 0) CoursesSeen?.Invoke(names);
            if (names.Count > 0 && crawl.EveryCourse) CoursesNow?.Invoke(names.Keys.ToList());
        }
        catch (Exception) { /* folder names are a convenience; the read goes on */ }

        return names;
    }

    /// <summary>
    /// Which courses the portal has now (the student's own wish, 12-29: at every sign-in, not only when something is read): the start page
    /// and each course page, no calendar, no card. The codes, or null when another read runs, nobody is signed in or a page did not open.
    /// </summary>
    public async Task<IReadOnlyList<string>?> FindCoursesAsync(string seedUrl, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(seedUrl?.Trim(), UriKind.Absolute, out var seed) || (seed.Scheme != Uri.UriSchemeHttp && seed.Scheme != Uri.UriSchemeHttps)
            || LoginStatus(seed.Host).State == PortalSessionState.SignedOut) return null;
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return null;
        try
        {
            var crawl = await new PortalCrawler(ScanReader(seed.Host, 0), PortalCrawler.DefaultMaxPages, coursesOnly: true)
                .ScanAsync(seed.ToString(), ct).ConfigureAwait(false);
            if (crawl.MetLogin || crawl.PageNotes.Any(n => n.Problem == PortalFetchProblem.NeedsLogin)) MarkExpired();
            var names = TakeCourses(crawl);
            return crawl.EveryCourse && names.Count > 0 ? names.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList() : null;
        }
        catch (Exception)
        {
            return null; // the next read finds them as well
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
        {
            PortalReadLog.Refusal(Log, "read", null, "refused-no-address", at);
            return Refused(seedUrl, PortalReadProblem.NoSeed, at);
        }

        if (!Uri.TryCreate(seedUrl.Trim(), UriKind.Absolute, out var seed) ||
            (seed.Scheme != Uri.UriSchemeHttp && seed.Scheme != Uri.UriSchemeHttps))
        {
            PortalReadLog.Refusal(Log, "read", null, "refused-bad-address", at);
            return Refused(seedUrl, PortalReadProblem.BadSeed, at);
        }

        if (LoginStatus(seed.Host).State == PortalSessionState.SignedOut)
        {
            PortalReadLog.Refusal(Log, "read", seed.ToString(), "refused-signed-out", at);
            return Refused(seed.ToString(), PortalReadProblem.NotSignedIn, at);
        }

        long readId = 0;
        PortalReader? reader = null;
        try
        {
            readId = Log?.BeginRead(seed.Host, at, seed.ToString(), options.Trigger) ?? 0;
            reader = ScanReader(seed.Host, readId);
            var maxPages = Math.Clamp(options.MaxPages, 1, PortalCrawler.DefaultMaxPages);
            // the courses the student chose (12-29); none chosen: every course
            var only = Folders?.Invoke().Only ?? [];

            PortalScan crawl;
            try
            {
                crawl = await new PortalCrawler(reader, maxPages, options.Progress,
                        follow: only.Count == 0 ? null : c => PortalCourses.Wants(only, c.ShortName, c.Title))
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

            var read = ExtractRead(crawl);
            var names = TakeCourses(crawl);
            var events = read.Events.ToList();
            var documents = ExtractDocuments(crawl);
            KeepRaw(crawl, readId, at);

            // design 03: each event by its identity, the student's decisions remembered, "gone" only when it is gone
            var flow = await RunFlowAsync(seed, readId, at, read, crawl.MetLogin || neededLogin, documents,
                only.Count == 0 ? null : c => !string.IsNullOrWhiteSpace(c) && !PortalCourses.Wants(only, c, names.GetValueOrDefault(c))).ConfigureAwait(false);
            var staged = flow.Staged.ToList();
            var counts = flow.Counts;
            if (readId > 0) Log?.SaveCards(staged.Select(s => PortalDisplay.Facts(s, readId, at)));
            var plan = new PortalPlanResult(staged.Where(s => !s.AlreadyPending && s.Kind != PortalStagedKind.File && s.Kind != PortalStagedKind.Gone)
                .Select(s => s.Card).ToList(), [], counts.Unchanged, counts.Undated) { Staged = staged, AlreadyPending = counts.AlreadyPending };

            // "the page may have changed" only when no calendar page showed its day grid (GN-10)
            var gridSeen = read.Grids.Any(g => g.Found);
            var readProblem = neededLogin || crawl.MetLogin ? PortalReadProblem.Expired
                : events.Count == 0 && !gridSeen ? PortalReadProblem.NothingRecognised
                : crawl.PageNotes.Count > 0 ? PortalReadProblem.Partial
                : PortalReadProblem.None;
            if (crawl.MetLogin) MarkExpired();

            var dates = events
                .Select(e => DateOnly.TryParseExact(e.Due ?? e.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
                .Where(d => d is not null).Select(d => d!.Value).ToList();
            LastScanAt = _clock();
            var outcome = Finished(new PortalScanOutcome(seed.ToString(), crawl.Pages.Count, events.Count,
                plan, counts.Files, counts.Gone, crawl.Notes)
            {
                ReadId = readId, Problem = readProblem, Counts = counts, Requests = reader.RequestsSent,
                PageNotes = crawl.PageNotes, At = at, PagesLeft = crawl.Left,
                CoursesNotFound = names.Count == 0 ? [] : PortalCourses.NotFound(only, names),
                CoursesSeen = names.Keys.Order(StringComparer.OrdinalIgnoreCase).ToList(),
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
    private void KeepRaw(PortalScan crawl, long readId, DateTimeOffset at)
    {
        if (_raw is null) return;
        foreach (var page in crawl.Pages)
        {
            var text = HttpWebFetcher.ReadableText(page.Html);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var kept = _raw.Put("portal", page.Url, text, HttpWebFetcher.TitleOf(page.Html));
            // design 03, RT-2: each page a read kept, counted from the last time it was read; read again, it leaves the bin
            if (_ledger is not null && long.TryParse(kept.Id, out var rawId) && Uri.TryCreate(page.Url, UriKind.Absolute, out var url))
                try { _ledger.Page(rawId, null, PortalDisplay.MaskedPath(url), readId, at); }
                catch (Exception) { /* the page is kept; only its clock is missing */ }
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
                document?.Pages ?? material.Pages.Count, document?.Passages ?? 0, PortalFileProblem.None, approved.Content)
                { SavedPath = path };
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

    /// <summary>Where course files go, read from the settings each time (null: the data folder's portal-files).</summary>
    public Func<PortalFolderSettings>? Folders { get; set; }

    /// <summary>Told the courses a read showed (code → "code name"), so their folders can carry the name.</summary>
    public Action<IReadOnlyDictionary<string, string>>? CoursesSeen { get; set; }

    /// <summary>The codes of the courses the portal has now, after a read that saw every one of them (12-29): the list follows the portal.</summary>
    public Action<IReadOnlyCollection<string>>? CoursesNow { get; set; }

    /// <summary>The folder course files are saved under now.</summary>
    public string FilesRoot => Folders?.Invoke().Root is { Length: > 0 } root ? root : _filesDir ?? string.Empty;

    /// <summary>
    /// The folder of one course: the one chosen for it, else &lt;root&gt;/&lt;code name&gt; (only the code when the portal
    /// gave no name). Invalid characters are taken out and long names cut (real portal check, 12-06).
    /// </summary>
    public string FolderFor(string course)
    {
        var settings = Folders?.Invoke();
        if (settings?.CourseFolders.GetValueOrDefault(course) is { Length: > 0 } chosen) return chosen;
        var named = settings?.CourseNames.GetValueOrDefault(course) is { Length: > 0 } title ? title : course;
        var folder = SafeName(named);
        if (folder.Length == 0) folder = SafeName(course);
        return folder.Length == 0 ? FilesRoot : Path.Combine(FilesRoot, folder);
    }

    private string CourseFolder(string course) => FolderFor(course);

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
    public static IReadOnlyList<PortalEvent> Extract(PortalScan crawl) => ExtractRead(crawl).Events;

    /// <summary>
    /// Everything one read understood (design 03, 7.2): the events (month calendar, then upcoming items the month
    /// did not show, then known assignments seen only on their own page), the course pages read with their activity
    /// numbers, and the month calendar pages with their spans. Portal events are deadlines: no start or end.
    /// </summary>
    public static PortalExtraction ExtractRead(PortalScan crawl)
    {
        var courses = new List<(PortalCourse Course, string? Ref)>();
        var events = new List<PortalEvent>();
        var upcoming = new List<PortalEvent>();
        var grids = new List<PortalMonthGrid>();
        var statuses = new Dictionary<string, (string? Date, string? Time, string? Status)>(StringComparer.Ordinal);
        var quizzes = new HashSet<string>(StringComparer.Ordinal); // user test 12-06 (#21)
        var pageNames = new Dictionary<string, (string Course, string Title)>(StringComparer.Ordinal); // what an activity's own page says (12-29)

        foreach (var page in crawl.Pages)
        {
            switch (PortalCrawler.KindOf(page.Url))
            {
                case PortalPageKind.Course:
                    var course = Moodle.Course(page.Html, page.Url);
                    if (course is not null) courses.Add((course, ActivityId(page.Url)));
                    break;

                case PortalPageKind.Calendar:
                    var month = Moodle.CalendarMonth(page.Html, page.Url);
                    // two month pages are read now (this month and the next): an event on both counts once
                    foreach (var e in month)
                        if (events.All(x => x.Key != e.Key)) events.Add(e);
                    upcoming.AddRange(Moodle.CalendarUpcoming(page.Html, page.Url));
                    if (!page.Url.Contains("view=upcoming", StringComparison.OrdinalIgnoreCase))
                        grids.Add(Moodle.MonthGrid(page.Html, page.Url, month.Count));
                    break;

                case PortalPageKind.Assignments when page.Url.Contains("/mod/assign/view.php", StringComparison.OrdinalIgnoreCase):
                    // an assignment page carries the exact due time and the submission status
                    var assignmentId = ActivityId(page.Url);
                    if (assignmentId is not null)
                    {
                        statuses[assignmentId] = Moodle.AssignmentStatus(page.Html);
                        if (Moodle.ActivityPage(page.Html) is { } named) pageNames[assignmentId] = named;
                    }

                    break;

                case PortalPageKind.Quiz when page.Url.Contains("/mod/quiz/view.php", StringComparison.OrdinalIgnoreCase):
                    // user test 12-06 (#21): a quiz page carries when it closes and whether an attempt is finished
                    var quizId = ActivityId(page.Url);
                    if (quizId is not null)
                    {
                        statuses[quizId] = Moodle.QuizStatus(page.Html);
                        if (Moodle.ActivityPage(page.Html) is { } named) pageNames[quizId] = named;
                        quizzes.Add(quizId);
                    }

                    break;
            }
        }

        var courseByActivity = courses
            .SelectMany(c => c.Course.Activities.Select(a => (a.Id, Course: c.Course.ShortName, c.Ref, a.Title)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.First());

        // whose activity it is: the course page that lists it, else the activity's own page (12-29). The second has no course number, so
        // nothing found that way is ever called gone from its course page
        (string Course, string? Ref, string Title)? Owner(string id)
        {
            if (courseByActivity.TryGetValue(id, out var listed)) return (listed.Course, listed.Ref, listed.Title);
            if (!pageNames.TryGetValue(id, out var own)) return null;
            return (courses.Select(c => c.Course.ShortName).FirstOrDefault(s => PortalCourses.Same(s, own.Course)) ?? PortalCourses.Short(own.Course),
                null, own.Title);
        }

        // upcoming items the month calendar did not show are events too (GN-1)
        var keys = events.Select(e => e.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var u in upcoming)
            if (u.Due is not null && keys.Add(u.Key)) events.Add(u);

        var enriched = new List<PortalEvent>(events.Count);
        foreach (var e in events)
        {
            var id = PortalIdentity.ActivityIdOf(e.Url);
            var updated = e;

            if (id is not null && Owner(id) is { } owner)
            {
                if (string.IsNullOrWhiteSpace(updated.Course)) updated = updated with { Course = owner.Course };
                updated = updated with { CourseRef = owner.Ref };
            }

            if (id is not null)
            {
                var timed = upcoming.FirstOrDefault(u => PortalIdentity.ActivityIdOf(u.Url) == id && u.Start is not null);
                if (timed is not null) updated = updated with { DueTime = timed.Start ?? updated.DueTime };

                if (statuses.TryGetValue(id, out var status))
                {
                    updated = updated with
                    {
                        Due = status.Date ?? updated.Due,
                        DueTime = status.Time ?? updated.DueTime,
                        Status = status.Status ?? updated.Status,
                    };
                }
            }
            else if (updated.Start is not null)
            {
                updated = updated with { DueTime = updated.DueTime ?? updated.Start };
            }

            // a portal event is a deadline: no start or end (an all-day entry goes with the task)
            enriched.Add(updated with { Start = null, End = null, Due = updated.Due ?? updated.Date });
        }

        // a known assignment seen on its own page but in neither calendar: moved to a month not read (GN-5b)
        var seenIds = enriched.Select(e => PortalIdentity.ActivityIdOf(e.Url)).Where(x => x is not null).ToHashSet(StringComparer.Ordinal);
        foreach (var (assignment, status) in statuses)
        {
            if (seenIds.Contains(assignment) || status.Date is null || Owner(assignment) is not { } owner) continue;
            var url = crawl.Pages.Select(p => p.Url).FirstOrDefault(u => PortalIdentity.ActivityIdOf(u) == assignment);
            var isQuiz = quizzes.Contains(assignment);
            enriched.Add(new PortalEvent(owner.Course, isQuiz ? PortalEventKind.Test : PortalEventKind.Assignment, Moodle.CleanTitle(owner.Title), status.Date, status.Date,
                Status: status.Status, Url: url, DueTime: status.Time)
            {
                EventType = isQuiz ? "close" : "due",
                CourseRef = owner.Ref,
                PageOnly = true,
            });
        }

        var seen = courses.Where(c => c.Ref is not null)
            .Select(c => new PortalCourseSeen(c.Ref!, c.Course.ShortName, c.Course.Activities.Select(a => a.Id).ToHashSet(StringComparer.Ordinal)))
            .ToList();
        return new PortalExtraction(enriched, seen, grids);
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
                "下载课件时出错：" + PlainErrors.Say(ex), "The material could not be downloaded: " + PlainErrors.Say(ex), "Bahan tidak dapat dimuat turun: " + PlainErrors.Say(ex)));
        }
    }

    private async Task<ToolResult> ApplyDownloadAsync(string payload)
    {
        if (_knowledge is null || _filesDir is null)
            return ToolResult.Fail(PromptLanguage.L("知识库没有接上，下载不了课件。", "The knowledge base is not attached, so the course file cannot be downloaded."));

        if (_prepared.TryGetValue(payload, out var prepared)) return Import(prepared);

        if (ReadFilePayload(payload, null) is not { } file)
            return ToolResult.Fail(PromptLanguage.L("卡片里没有文件地址。", "The card has no file address."));

        // through the same throttled, logged reader as "download and add"; a stuck download gives up
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var fetched = await FetchFileAsync(file, null, timeout.Token).ConfigureAwait(false);
        if (fetched.Path is null)
            return ToolResult.Fail(PromptLanguage.L("下载失败：" + fetched.Detail, "Download failed: " + fetched.Detail, "Muat turun gagal: " + fetched.Detail));

        var material = MaterialReader.Read(fetched.Path, _filesDir);
        if (!material.Ok)
        {
            TryDelete(fetched.Path);
            return ToolResult.Fail(PromptLanguage.L(
                "读不了这个文件：" + Unread(material.Problem), "The file could not be read: " + Unread(material.Problem), "Fail tidak dapat dibaca: " + Unread(material.Problem)));
        }

        string moved;
        try
        {
            moved = MoveIntoCourse(fetched.Path, file.Course);
        }
        catch (Exception ex)
        {
            TryDelete(fetched.Path);
            return ToolResult.Fail(PromptLanguage.L("保存课件时出错：" + PlainErrors.Say(ex), "The material could not be saved: " + PlainErrors.Say(ex), "Bahan tidak dapat disimpan: " + PlainErrors.Say(ex)));
        }

        var direct = new PreparedFile(moved, file.Title, file.Url, material);
        var result = Import(direct);
        if (!result.Ok) TryDelete(moved);
        return result;
    }

    private static string Unread(MaterialProblem problem) => problem switch
    {
        MaterialProblem.NoText => PromptLanguage.L("里面没有能读的字，可能是扫描件。", "it has no text to read; it may be a scan."),
        MaterialProblem.Unsupported => PromptLanguage.L("这种文件程序还不认识。", "this kind of file is not supported."),
        MaterialProblem.TooLarge => PromptLanguage.L("文件太大了。", "the file is too large."),
        MaterialProblem.NotFound => PromptLanguage.L("文件不在了。", "the file is not there any more."),
        _ => PromptLanguage.L("文件可能坏了，或者加了密码。", "it may be damaged or protected by a password."),
    };

    private ToolResult Import(PreparedFile prepared)
    {
        try
        {
            // design 46, 2-3 R1: the downloaded file's size and SHA-256, so a later look can tell when it changed
            var stamp = KnowledgeFiles.Stamp(prepared.Path);
            var imported = _knowledge!.Import(new MaterialImport(
                PortalDisplay.CleanDocumentTitle(prepared.Title), "material", prepared.Path, prepared.Material.Pages, SourceRef: prepared.Url,
                Representation: "original") { Bytes = stamp?.Bytes, Sha256 = stamp?.Sha256 });
            prepared.Imported = imported;
            return ToolResult.Ok0(PromptLanguage.L(
                $"已收进知识库：{imported.Name}（{imported.Pages} 页，{imported.Passages} 段）",
                $"Added to the knowledge base: {imported.Name} ({imported.Pages} page(s), {imported.Passages} passage(s))",
                $"Ditambah ke pangkalan pengetahuan: {imported.Name} ({imported.Pages} halaman, {imported.Passages} petikan)"));
        }
        catch (Exception ex)
        {
            return ToolResult.Fail(PromptLanguage.L("知识库写入失败：" + PlainErrors.Say(ex), "The knowledge base write failed: " + PlainErrors.Say(ex), "Penulisan ke pangkalan pengetahuan gagal: " + PlainErrors.Say(ex)));
        }
    }

    /// <summary>Archive the task or block an event became; the row stays, it is only hidden.</summary>
    private static ToolResult ApplyArchive(Microsoft.Data.Sqlite.SqliteConnection conn,
        Microsoft.Data.Sqlite.SqliteTransaction tx, string payload) => PortalWrites.Archive(conn, tx, payload);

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
