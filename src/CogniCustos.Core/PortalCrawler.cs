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

    private readonly PortalReader _reader;
    private readonly int _maxPages;

    public PortalCrawler(PortalReader reader, int maxPages = DefaultMaxPages)
    {
        _reader = reader;
        _maxPages = Math.Max(1, maxPages);
    }

    /// <summary>Fetches the seed, then the calendar/assignment/course pages it links to.</summary>
    public async Task<PortalScan> ScanAsync(string seedUrl, CancellationToken ct = default)
    {
        var pages = new List<PortalResponse>();
        var documents = new List<PortalTarget>();
        var skipped = new List<PortalTarget>();
        var notes = new List<string>();
        var seenDocs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var seed = await _reader.ReadAsync(seedUrl, ct: ct).ConfigureAwait(false);
        if (!seed.Ok)
        {
            notes.Add(seed.Detail);
            return new PortalScan(seedUrl, pages, documents, skipped, notes);
        }

        pages.Add(seed);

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

            var page = await _reader.ReadAsync(target.Url.ToString(), ct: ct).ConfigureAwait(false);
            if (!page.Ok)
            {
                notes.Add(target.Url + " → " + page.Detail);
                continue;
            }

            pages.Add(page);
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
        foreach (var url in FollowUps(pages))
        {
            if (pages.Count >= _maxPages) break;
            if (!_reader.IsAllowed(url)) continue;
            if (pages.Any(p => p.Url.Equals(url, StringComparison.OrdinalIgnoreCase))) continue;

            var page = await _reader.ReadAsync(url, ct: ct).ConfigureAwait(false);
            if (!page.Ok)
            {
                notes.Add(url + " → " + page.Detail);
                continue;
            }

            pages.Add(page);
        }

        return new PortalScan(seedUrl, pages, documents, skipped, notes);
    }

    /// <summary>How many assignment pages one scan reads; a course list has ten or twenty, not hundreds.</summary>
    public const int MaxAssignmentPages = 20;

    /// <summary>
    /// The pages worth reading after the crawl: "same calendar, upcoming view" and the assignment
    /// pages linked from the course pages. They are plain GETs on pages already allowed.
    /// </summary>
    public static IReadOnlyList<string> FollowUps(IReadOnlyList<PortalResponse> pages)
    {
        var urls = new List<string>();

        var month = pages.FirstOrDefault(p =>
            KindOf(p.Url) == PortalPageKind.Calendar &&
            p.Url.Contains("view=month", StringComparison.OrdinalIgnoreCase));
        if (month is not null)
        {
            var upcoming = month.Url.Replace("view=month", "view=upcoming", StringComparison.OrdinalIgnoreCase);
            if (!upcoming.Equals(month.Url, StringComparison.OrdinalIgnoreCase)) urls.Add(upcoming);
        }

        var assignments = pages
            .Where(p => KindOf(p.Url) == PortalPageKind.Course)
            .SelectMany(p => PortalLinks.Extract(p.Html, p.Url))
            .Where(l => l.Url.AbsolutePath.Contains("/mod/assign/view.php", StringComparison.OrdinalIgnoreCase))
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
