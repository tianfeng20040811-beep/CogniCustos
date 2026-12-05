using System.Text;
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
    public int Cards => Plan.Cards.Count + FileCards + GoneCards;

    public string Summary
    {
        get
        {
            var sb = new StringBuilder();

            if (PagesRead > 0)
            {
                sb.Append(PromptLanguage.L(
                    $"读了 {PagesRead} 个页面，抽出 {EventsFound} 个带日期的事件。",
                    $"Read {PagesRead} page(s) and {EventsFound} dated event(s). "));

                if (EventsFound == 0)
                    sb.Append(PromptLanguage.L("没有识别到带日期的事件：页面结构可能变了。", "No dated event was recognised: the page shape may have changed. "));

                sb.Append(PromptLanguage.L(
                    $"生成 {Plan.Cards.Count} 张事件卡、{FileCards} 张课件卡、{GoneCards} 张「门户上消失」卡。",
                    $"{Plan.Cards.Count} event card(s), {FileCards} material card(s), {GoneCards} \"gone\" card(s). "));
                sb.Append(Plan.Summary);
            }

            foreach (var note in Notes) sb.Append(' ').Append(note);
            return sb.ToString().Trim();
        }
    }
}

/// <summary>
/// The portal as the app uses it: hold the sign-in session, read the site, extract dated events and
/// course documents, and stage one confirmation card per thing that needs a decision. The sign-in
/// window lives in the Windows-only project; this type only needs the cookies it produced.
///
/// Nothing is written to the calendar, the task list or the knowledge base here: the cards the scan
/// stages are applied by the gate's appliers, which means the same transaction and archive rules as
/// every other write in the app.
/// </summary>
public sealed class PortalService
{
    /// <summary>32 MiB: a planner PDF fits; a mislabelled recording does not.</summary>
    private const long DownloadCap = 128L * 1024 * 1024;

    // a file fetched just before the confirmation, so the approval transaction only imports it:
    // downloading inside the transaction holds the database lock for the whole transfer
    private readonly Dictionary<string, string> _prefetched = new(StringComparer.Ordinal);

    /// <summary>
    /// Download the file a card is about and remember where it went. Called before the gate opens
    /// its transaction; null on success, otherwise the reason the file could not be fetched.
    /// </summary>
    public async Task<string?> PrefetchAsync(string url, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));

        try
        {
            var (path, problem) = await DownloadAsync(url, timeout.Token).ConfigureAwait(false);
            if (path is null)
                return PromptLanguage.L("下载失败：" + problem, "Download failed: " + problem);

            lock (_prefetched) _prefetched[url] = path;
            return null;
        }
        catch (Exception ex)
        {
            return PromptLanguage.L($"下载失败：{ex.Message}", $"Download failed: {ex.Message}");
        }
    }

    private readonly PortalSession _session;
    private readonly Func<IReadOnlyList<string>> _allowedDomains;
    private readonly ITaskStore _tasks;
    private readonly IScheduleStore _schedule;
    private readonly ApprovalGate _gate;
    private readonly IKnowledgeBase? _knowledge;
    private readonly string? _filesDir;
    private readonly PortalEventStore? _store;
    private readonly IRawStore? _raw;

    public PortalService(PortalSession session, Func<IReadOnlyList<string>> allowedDomains,
        ITaskStore tasks, IScheduleStore schedule, ApprovalGate gate,
        IKnowledgeBase? knowledge = null, string? filesDirectory = null, string? databasePath = null,
        IRawStore? raw = null)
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

        gate.RegisterApplier(PortalProposals.TargetFile, ApplyDownload);

        // archiving is a main-database write, so it joins the change set's own connection and
        // transaction; opening a second connection there would make SQLite report "database is locked"
        gate.RegisterTransactionalApplier(PortalProposals.TargetArchive, ApplyArchive);
    }

    /// <summary>The in-memory cookie jar the scan reads with (never written to disk).</summary>
    public PortalSession Session => _session;

    public DateTimeOffset? LastScanAt { get; private set; }

    public string? LastSummary { get; private set; }

    /// <summary>Read the portal and stage the cards. Returns the reason instead of throwing.</summary>
    public async Task<PortalScanOutcome> ScanAsync(string seedUrl, CancellationToken ct = default)
    {
        PortalScanOutcome Refused(string why) => new(seedUrl ?? string.Empty, 0, 0,
            new PortalPlanResult([], [], 0, 0), 0, 0, [why]);

        if (!Uri.TryCreate(seedUrl, UriKind.Absolute, out var seed) ||
            (seed.Scheme != Uri.UriSchemeHttp && seed.Scheme != Uri.UriSchemeHttps))
            return Refused(PromptLanguage.L("种子地址不是 http(s) 网址。", "The seed address is not an http(s) URL."));

        if (_session.IsEmpty)
            return Refused(PromptLanguage.L("还没有登录：先点「登录门户」。", "Not signed in yet: use \"Sign in\" first."));

        var reader = new PortalReader(new PortalFetcher(), _allowedDomains, _session);
        var crawl = await new PortalCrawler(reader).ScanAsync(seed.ToString(), ct).ConfigureAwait(false);

        if (crawl.Pages.Count == 0)
            return Refused(crawl.Notes.FirstOrDefault() ?? PromptLanguage.L("一个页面都没读到。", "No page could be read."));

        var events = Extract(crawl);
        var documents = ExtractDocuments(crawl);

        // raw zone first (docs/PARTITION-MODEL.md §1.3): what was read is kept as R1 material
        // (title + readable text), before anything is turned into a card
        if (_raw is not null)
        {
            foreach (var page in crawl.Pages)
                _raw.Put("portal", page.Url, HttpWebFetcher.ReadableText(page.Html), HttpWebFetcher.TitleOf(page.Html));
        }

        var plan = await PortalProposals.StageAsync(events, _tasks, _schedule, _gate, seed.Host, ct).ConfigureAwait(false);

        IReadOnlyList<Proposal> fileCards = _knowledge is null
            ? []
            : PortalProposals.StageDocuments(documents, _knowledge, _gate, seed.Host);

        IReadOnlyList<StoredPortalEvent> missing = _store is null
            ? []
            : _store.Record(_store.EnsureSite(seed.ToString()), events, DateTimeOffset.Now);
        var goneCards = PortalProposals.StageGone(missing, _gate);

        LastScanAt = DateTimeOffset.Now;
        var outcome = new PortalScanOutcome(seed.ToString(), crawl.Pages.Count, events.Count,
            plan, fileCards.Count, goneCards.Count, crawl.Notes);
        LastSummary = outcome.Summary;
        return outcome;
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

    /// <summary>Download one course document and import it into the knowledge base (citable).</summary>
    private ToolResult ApplyDownload(string payload)
    {
        // the applier runs on the UI thread (a confirm click): the download and the PDF parse must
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

        using var doc = JsonDocument.Parse(payload);
        var url = doc.RootElement.GetProperty("url").GetString() ?? string.Empty;
        var title = doc.RootElement.GetProperty("title").GetString() ?? url;

        // the card fetched the file before the transaction opened; import that copy when it is there
        string? cached = null;
        lock (_prefetched) _prefetched.TryGetValue(url, out cached);

        string? path;
        if (cached is not null && File.Exists(cached))
        {
            path = cached;
        }
        else
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var (downloaded, problem) = await DownloadAsync(url, timeout.Token).ConfigureAwait(false);
            if (downloaded is null)
                return ToolResult.Fail(PromptLanguage.L("下载失败：" + problem, "Download failed: " + problem));
            path = downloaded;
        }

        var material = MaterialReader.Read(path, _filesDir);
        if (!material.Ok)
            return ToolResult.Fail(PromptLanguage.L(
                $"读不了这个文件（{material.Problem}）：{material.Detail}",
                $"The file could not be read ({material.Problem}): {material.Detail}"));

        var imported = ImportWithRetry(title, path, url, material);
        if (imported is null)
            return ToolResult.Fail(PromptLanguage.L("知识库写入失败（数据库被占用）。", "The knowledge base write failed (database busy)."));

        return ToolResult.Ok0(PromptLanguage.L(
            $"已收进知识库：{imported.Name}（{imported.Pages} 页，{imported.Passages} 段）",
            $"Added to the knowledge base: {imported.Name} ({imported.Pages} page(s), {imported.Passages} passage(s))"));
    }

    /// <summary>
    /// The knowledge base lives in the same file as the main database, and the gate is holding a
    /// transaction while this applier runs; a brief "database is locked" is therefore possible. One
    /// short retry covers it without widening the gate's contract.
    /// </summary>
    private KnowledgeDocument? ImportWithRetry(string title, string path, string url, MaterialText material)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                return _knowledge!.Import(new MaterialImport(
                    title, "material", path, material.Pages, SourceRef: url, Representation: "original"));
            }
            catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 && attempt < 2)
            {
                Thread.Sleep(120);
            }
        }

        return null;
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

    /// <summary>Fetch one file (following Moodle's wrapper page when needed) and put it on disk.</summary>
    private async Task<(string? Path, string? Problem)> DownloadAsync(string url, CancellationToken ct)
    {
        var reader = new PortalReader(new PortalFetcher(), _allowedDomains, _session);
        var response = await reader.ReadAsync(url, DownloadCap, ct).ConfigureAwait(false);
        if (!response.Ok) return (null, response.Detail);

        if (response.IsHtml)
        {
            // mod/resource/view.php answers with a wrapper page; the file itself is the link inside
            var link = PortalLinks.Extract(response.Html, response.Url)
                .FirstOrDefault(l => l.Url.ToString().Contains("pluginfile.php", StringComparison.OrdinalIgnoreCase)
                                     || PortalLinks.LooksLikeDocument(l.Url.ToString(), l.Text, out _));
            if (link is null) return (null, PromptLanguage.L("这是网页而不是文件。", "This is a page, not a file."));

            response = await reader.ReadAsync(link.Url.ToString(), DownloadCap, ct).ConfigureAwait(false);
            if (!response.Ok) return (null, response.Detail);

            // a second page means the session was not accepted: say so instead of storing HTML as a PDF
            if (response.IsHtml)
                return (null, PromptLanguage.L(
                    "下载到的仍然是网页，不是文件（门户登录可能已过期，重新登录后再试）。",
                    "What came back is still a page, not a file (the portal session may have expired; sign in and retry)."));
        }

        if (response.Bytes.Length == 0) return (null, PromptLanguage.L("文件是空的。", "The file is empty."));

        var name = PortalLinks.FileNameFor(response, "portal-file");
        if (Path.GetExtension(name).Length == 0) name += ExtensionFor(response.ContentType);

        Directory.CreateDirectory(_filesDir!);
        var path = Path.Combine(_filesDir!, name);
        File.WriteAllBytes(path, response.Bytes);
        return (path, null);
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
}
