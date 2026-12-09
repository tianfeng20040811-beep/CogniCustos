using System.Text;

namespace CogniCustos.Core;

/// <summary>What a discovered link looks like, judged from its URL only (the page may not be read).</summary>
public enum PortalPageKind
{
    /// <summary>The site's own landing page for the signed-in person ("/my/").</summary>
    Dashboard,

    /// <summary>A calendar view — the source of most dated events.</summary>
    Calendar,

    /// <summary>The assignment list or one assignment.</summary>
    Assignments,

    /// <summary>A quiz/assessment activity.</summary>
    Quiz,

    /// <summary>A course page (contains the material links).</summary>
    Course,

    /// <summary>A document worth downloading (planner, slides, timetable).</summary>
    Document,

    /// <summary>Anything else; reported but not followed.</summary>
    Other
}

/// <summary>One link the crawler decided to keep, with the rule that classified it.</summary>
public sealed record PortalTarget(Uri Url, string Text, PortalPageKind Kind, string Why);

/// <summary>What one scan did: the pages it read, the documents it found, and why something was skipped.</summary>
public sealed record PortalScan(
    string Seed,
    IReadOnlyList<PortalResponse> Pages,
    IReadOnlyList<PortalTarget> Documents,
    IReadOnlyList<PortalTarget> Skipped,
    IReadOnlyList<string> Notes)
{
    /// <summary>The pages that were not read, as values (the app counts them; <see cref="Notes"/> stays for the command line).</summary>
    public IReadOnlyList<PortalPageNote> PageNotes { get; init; } = [];

    /// <summary>A page answered with the sign-in page: the read stopped there (GN-2), and nothing may be called gone.</summary>
    public bool MetLogin { get; init; }

    public string? PageOf(PortalPageKind kind) =>
        Pages.FirstOrDefault(p => PortalCrawler.KindOf(p.Url) == kind)?.Url;

    public string Summary
    {
        get
        {
            var sb = new StringBuilder();
            sb.Append(PromptLanguage.L($"读了 {Pages.Count} 个页面", $"read {Pages.Count} page(s)"));
            sb.Append(PromptLanguage.L($"，发现 {Documents.Count} 个文件", $", found {Documents.Count} file(s)"));
            if (Skipped.Count > 0)
                sb.Append(PromptLanguage.L($"，{Skipped.Count} 个链接没有跟进", $", {Skipped.Count} link(s) not followed"));
            foreach (var note in Notes) sb.Append(" · ").Append(note);
            return sb.ToString();
        }
    }
}

/// <summary>
/// Walks a signed-in portal from one seed page: it reads the dashboard, follows the calendar and
/// assignment pages it finds, and reports the documents (planner/slides) without downloading them.
/// Depth is deliberately one level below the seed: a course site has hundreds of links, and the
/// pages that carry dates are all reachable from the dashboard.
/// </summary>
public sealed class PortalCrawler
{
    /// <summary>Enough for a dashboard plus every course's calendar/assignment page; a guard, not a target.</summary>
    public const int DefaultMaxPages = 24;

    /// <summary>
    /// A ceiling on requests in one read, failures and redirect hops included (checked against
    /// <see cref="PortalReader.RequestsSent"/>), so a read of at most 24 pages never sends more than 60.
    /// </summary>
    public const int MaxRequests = 60;

    private readonly PortalReader _reader;
    private readonly int _maxPages;
    private readonly DateOnly _today;

    /// <param name="progress">Pages read and requests sent, reported after each page.</param>
    /// <param name="today">The local day (the next month's calendar is read near the end of a month).</param>
    public PortalCrawler(PortalReader reader, int maxPages = DefaultMaxPages, IProgress<PortalCrawlProgress>? progress = null,
        DateOnly? today = null)
    {
        _reader = reader;
        _maxPages = Math.Max(1, maxPages);
        Progress = progress;
        _today = today ?? DateOnly.FromDateTime(DateTime.Now);
    }

    private IProgress<PortalCrawlProgress>? Progress { get; }

    /// <summary>
    /// Fetches the seed, then the calendar/assignment/course pages it links to. Stops at the page cap and at
    /// <see cref="MaxRequests"/> requests (failures and redirect hops count), checks the token before every
    /// read, and reports its progress after every read. A cancel ends the scan with
    /// <see cref="OperationCanceledException"/>; nothing more is requested after it.
    /// </summary>
    public async Task<PortalScan> ScanAsync(string seedUrl, CancellationToken ct = default)
    {
        var pages = new List<PortalResponse>();
        var documents = new List<PortalTarget>();
        var skipped = new List<PortalTarget>();
        var notes = new List<string>();
        var pageNotes = new List<PortalPageNote>();
        var seenDocs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // the ceiling holds for this scan whatever the reader sent before; the reader itself refuses the
        // hop that would pass it, so a redirect chain cannot carry the scan over
        var first = _reader.RequestsSent;
        var previousLimit = _reader.RequestLimit;
        _reader.RequestLimit = Math.Min(previousLimit ?? int.MaxValue, first + MaxRequests);
        var ceilingNoted = false;

        void Report() => Progress?.Report(new PortalCrawlProgress(pages.Count, _reader.RequestsSent - first, _maxPages));

        bool OutOfRequests()
        {
            if (_reader.RequestsSent - first < MaxRequests) return false;
            if (!ceilingNoted)
            {
                ceilingNoted = true;
                notes.Add(PromptLanguage.L($"已经发了 {MaxRequests} 个请求，到了上限，后面的页面没有读。",
                    $"{MaxRequests} requests sent, the ceiling; the remaining pages were not read."));
            }

            return true;
        }

        void Missed(string url, PortalResponse page)
        {
            notes.Add(url + " → " + page.Detail);
            pageNotes.Add(new PortalPageNote(url, KindOf(url), page.Verdict, page.Problem, page.Detail));
        }

        try
        {
            Report();
            ct.ThrowIfCancellationRequested();
            var seed = await _reader.ReadAsync(seedUrl, ct: ct).ConfigureAwait(false);
            if (!seed.Ok)
            {
                notes.Add(seed.Detail);
                pageNotes.Add(new PortalPageNote(seedUrl, KindOf(seedUrl), seed.Verdict, seed.Problem, seed.Detail));
                Report();
                return new PortalScan(seedUrl, pages, documents, skipped, notes) { PageNotes = pageNotes };
            }

            pages.Add(seed);
            Report();

            // the calendar/assignments may live on the seed page or one hop from it (course pages)
            var queue = new List<PortalTarget>();
            foreach (var link in PortalLinks.Extract(seed.Html, seed.Url))
            {
                var kind = KindOf(link.Url.ToString());
                if (kind == PortalPageKind.Document && PortalLinks.LooksLikeDocument(link.Url.ToString(), link.Text, out var why))
                {
                    if (seenDocs.Add(link.Url.ToString())) documents.Add(new PortalTarget(link.Url, link.Text, kind, why));
                    continue;
                }

                if (kind is PortalPageKind.Calendar or PortalPageKind.Assignments or PortalPageKind.Quiz or PortalPageKind.Course)
                    queue.Add(new PortalTarget(link.Url, link.Text, kind, "page"));
                else
                    skipped.Add(new PortalTarget(link.Url, link.Text, kind, "not-followed"));
            }

            // course pages first: their calendar/assignment links are the ones that carry dates
            foreach (var target in queue.OrderBy(t => t.Kind == PortalPageKind.Course ? 0 : 1))
            {
                if (pages.Count >= _maxPages) break;
                if (!_reader.IsAllowed(target.Url.ToString()))
                {
                    skipped.Add(target with { Why = "not-allowed" });
                    continue;
                }

                if (OutOfRequests()) break;
                ct.ThrowIfCancellationRequested();

                var page = await _reader.ReadAsync(target.Url.ToString(), ct: ct).ConfigureAwait(false);
                if (!page.Ok)
                {
                    Missed(target.Url.ToString(), page);
                    Report();
                    // the session ended half way: no further request (GN-2)
                    if (page.Problem == PortalFetchProblem.NeedsLogin)
                        return new PortalScan(seedUrl, pages, documents, skipped, notes) { PageNotes = pageNotes, MetLogin = true };
                    continue;
                }

                pages.Add(page);
                Report();
                foreach (var link in PortalLinks.Extract(page.Html, page.Url))
                {
                    var kind = KindOf(link.Url.ToString());
                    if (kind == PortalPageKind.Document && PortalLinks.LooksLikeDocument(link.Url.ToString(), link.Text, out var why))
                    {
                        if (seenDocs.Add(link.Url.ToString())) documents.Add(new PortalTarget(link.Url, link.Text, kind, why));
                    }
                }
            }

            // Two more page kinds carry what a card needs and the seed page does not link to directly:
            // the upcoming calendar (it has times) and each assignment page (due time + submission status).
            foreach (var url in FollowUps(pages, _today))
            {
                if (pages.Count >= _maxPages) break;
                if (!_reader.IsAllowed(url)) continue;
                if (pages.Any(p => p.Url.Equals(url, StringComparison.OrdinalIgnoreCase))) continue;
                if (OutOfRequests()) break;
                ct.ThrowIfCancellationRequested();

                var page = await _reader.ReadAsync(url, ct: ct).ConfigureAwait(false);
                if (!page.Ok)
                {
                    Missed(url, page);
                    Report();
                    if (page.Problem == PortalFetchProblem.NeedsLogin)
                        return new PortalScan(seedUrl, pages, documents, skipped, notes) { PageNotes = pageNotes, MetLogin = true };
                    continue;
                }

                pages.Add(page);
                Report();
            }

            return new PortalScan(seedUrl, pages, documents, skipped, notes) { PageNotes = pageNotes };
        }
        finally
        {
            _reader.RequestLimit = previousLimit;
        }
    }

    /// <summary>How many assignment pages one scan reads; a course list has ten or twenty, not hundreds.</summary>
    public const int MaxAssignmentPages = 20;

    /// <summary>
    /// The pages worth reading after the crawl: "same calendar, upcoming view" and the assignment
    /// pages linked from the course pages. They are plain GETs on pages already allowed.
    /// </summary>
    public static IReadOnlyList<string> FollowUps(IReadOnlyList<PortalResponse> pages) =>
        FollowUps(pages, DateOnly.FromDateTime(DateTime.Now));

    /// <summary>
    /// The month calendar of the next month, near the end of this one (GN-1): the same address with <c>time=</c> set to
    /// the next month's first day at local midnight. Null while <see cref="PortalRules.NextMonthDays"/> or more days are left.
    /// </summary>
    public static string? NextMonthUrl(string monthUrl, DateOnly today)
    {
        // always one month ahead (real portal check, 12-06): a deadline early next month is in neither this month
        // nor the upcoming view
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(1).ToDateTime(TimeOnly.MinValue);
        var seconds = new DateTimeOffset(first, TimeZoneInfo.Local.GetUtcOffset(first)).ToUnixTimeSeconds()
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (System.Text.RegularExpressions.Regex.IsMatch(monthUrl, @"[?&]time=\d+"))
            return System.Text.RegularExpressions.Regex.Replace(monthUrl, @"([?&]time=)\d+", "${1}" + seconds);
        return monthUrl + (monthUrl.Contains('?') ? "&" : "?") + "time=" + seconds;
    }

    /// <summary>Upcoming view, then the next month's calendar (near month end), then the assignment pages.</summary>
    public static IReadOnlyList<string> FollowUps(IReadOnlyList<PortalResponse> pages, DateOnly today)
    {
        var urls = new List<string>();

        var month = pages.FirstOrDefault(p =>
            KindOf(p.Url) == PortalPageKind.Calendar &&
            p.Url.Contains("view=month", StringComparison.OrdinalIgnoreCase));
        if (month is not null)
        {
            var upcoming = month.Url.Replace("view=month", "view=upcoming", StringComparison.OrdinalIgnoreCase);
            if (!upcoming.Equals(month.Url, StringComparison.OrdinalIgnoreCase)) urls.Add(upcoming);
            if (NextMonthUrl(month.Url, today) is { } next) urls.Add(next);
        }

        var assignments = pages
            .Where(p => KindOf(p.Url) == PortalPageKind.Course)
            .SelectMany(p => PortalLinks.Extract(p.Html, p.Url))
            // user test 12-06 (#21): a quiz page carries its closing time too ("Test 1"), read like an assignment page
            .Where(l => l.Url.AbsolutePath.Contains("/mod/assign/view.php", StringComparison.OrdinalIgnoreCase)
                        || l.Url.AbsolutePath.Contains("/mod/quiz/view.php", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Url.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxAssignmentPages);

        urls.AddRange(assignments);
        return urls;
    }

    /// <summary>
    /// The classification rule, from the URL alone. Moodle's paths are stable ("/calendar/view.php",
    /// "/mod/assign/index.php", "/course/view.php", "pluginfile.php"), so this works before any page
    /// has been read — which is what lets the crawler decide what is worth reading.
    /// </summary>
    public static PortalPageKind KindOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return PortalPageKind.Other;
        var path = uri.AbsolutePath.ToLowerInvariant();

        if (path.Contains("/calendar/", StringComparison.Ordinal) || path.EndsWith("/calendar", StringComparison.Ordinal))
            return PortalPageKind.Calendar;
        if (path.Contains("/mod/assign/", StringComparison.Ordinal))
            return PortalPageKind.Assignments;
        if (path.Contains("/mod/quiz/", StringComparison.Ordinal))
            return PortalPageKind.Quiz;
        if (path.Contains("/course/view.php", StringComparison.Ordinal))
            return PortalPageKind.Course;
        if (path.Contains("/my/", StringComparison.Ordinal) || path.EndsWith("/my", StringComparison.Ordinal))
            return PortalPageKind.Dashboard;
        if (path.Contains("pluginfile.php", StringComparison.Ordinal)
            || path.Contains("/mod/resource/", StringComparison.Ordinal)
            || path.Contains("/mod/folder/", StringComparison.Ordinal))
            return PortalPageKind.Document;

        foreach (var extension in PortalLinks.DocumentExtensions)
            if (path.EndsWith(extension, StringComparison.Ordinal)) return PortalPageKind.Document;

        return PortalPageKind.Other;
    }
}
