using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>What the real portal check of 12-06 found: Moodle 4's due line, deadlines seen only on the assignment page.</summary>
internal static partial class Program
{
    private static PortalResponse Page(string url, string html) =>
        new(url, "portal.invalid", 200, "text/html; charset=utf-8", null, Encoding.UTF8.GetBytes(html), WebVerdict.Read, "");

    private static PortalScan Scan(params PortalResponse[] pages) => new("https://portal.invalid/my/", pages, [], [], []);

    private const string Course = """
        <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
        <a href="https://portal.invalid/mod/assign/view.php?id=501" class="aalink"><span class="instancename">Essay 1 <span class="accesshide">Assignment</span></span></a>
        </body></html>
        """;

    private static string Assignment(string due, string status) => $"""
        <html><body>
        <div data-region="activity-dates"><div><strong>Opened:</strong> Monday, 1 December 2026, 12:00 AM</div>
        <div><strong>Due:</strong> {due}</div></div>
        <div>{status}</div>
        </body></html>
        """;

    private static async Task PortalFixChecksAsync()
    {
        await Check("portal: course files go to \"code name\" folders under a root the student may change, tried before it is kept", () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "portalfolders-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var defaultRoot = rt.Portal.FilesRoot;
                rt.Portal.CoursesSeen!(new Dictionary<string, string> { ["ABC101"] = "ABC101 MADE-UP: COURSE?" });
                var named = rt.Portal.FolderFor("ABC101");
                var unknown = rt.Portal.FolderFor("XYZ202");
                var file = Path.Combine(folder, "a-file.txt");
                File.WriteAllText(file, "x");
                var refused = rt.SetPortalFilesRoot(file);
                var chosen = Path.Combine(folder, "my courses");
                var kept = rt.SetPortalFilesRoot(chosen);
                var moved = rt.Portal.FolderFor("ABC101");
                var own = Path.Combine(folder, "abc only");
                rt.SetPortalCourseFolder("ABC101", own);
                var overridden = rt.Portal.FolderFor("ABC101");
                rt.SetPortalCourseFolder("ABC101", null);
                var (root, isDefault, courses) = rt.PortalFolders();
                Console.WriteLine($"      named '{Path.GetFileName(named)}', unknown '{Path.GetFileName(unknown)}', file refused {refused is not null}, kept {kept is null}, moved under '{Path.GetFileName(Path.GetDirectoryName(moved))}', own {overridden == Path.GetFullPath(own)}, courses {courses.Count}");
                return Task.FromResult(Path.GetDirectoryName(named) == defaultRoot && Path.GetFileName(named) == "ABC101 MADE-UP_ COURSE_"
                                       && Path.GetFileName(unknown) == "XYZ202" && refused is not null && kept is null
                                       && Path.GetDirectoryName(moved) == Path.GetFullPath(chosen) && overridden == Path.GetFullPath(own)
                                       && root == Path.GetFullPath(chosen) && !isDefault && courses.Count == 1 && !courses[0].Chosen);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("portal: Moodle 4's due line (weekday first, a tag after the label) is read", () =>
        {
            var (date, time, status) = Moodle.AssignmentStatus(Assignment("Friday, 12 December 2026, 11:59 PM", "No submissions have been made yet"));
            var (plainDate, _, _) = Moodle.AssignmentStatus("<p>Due: 3 January 2027</p>");
            Console.WriteLine($"      {date} {time} '{status}'; plain {plainDate}");
            return Task.FromResult(date == "2026-12-12" && time == "23:59" && status == "No submissions have been made yet" && plainDate == "2027-01-03");
        });

        await Check("portal: a deadline only on its assignment page is one card; with the calendar event too it is still one", () =>
        {
            var course = Page("https://portal.invalid/course/view.php?id=7", Course);
            var assignment = Page("https://portal.invalid/mod/assign/view.php?id=501", Assignment("Saturday, 10 January 2027, 11:59 PM", "No submissions have been made yet"));
            var only = PortalService.ExtractRead(Scan(course, assignment)).Events;
            var calendar = Page("https://portal.invalid/calendar/view.php?view=month", """
                <html><body>
                <a data-action="view-day-link" data-year="2027" data-month="1" data-day="10" data-timestamp="1"></a>
                <div data-region="day-content"><ul>
                  <li data-region="event-item" data-event-component="mod_assign" data-event-eventtype="due"><a href="https://portal.invalid/mod/assign/view.php?id=501"><span class="eventname">Essay 1 is due</span></a></li>
                </ul></div>
                </body></html>
                """);
            var both = PortalService.ExtractRead(Scan(course, calendar, assignment)).Events;
            Console.WriteLine($"      page only: {only.Count} ({only.FirstOrDefault()?.Due} {only.FirstOrDefault()?.DueTime}, page-only {only.FirstOrDefault()?.PageOnly}); with the calendar: {both.Count}");
            return Task.FromResult(only is [{ Due: "2027-01-10", DueTime: "23:59", PageOnly: true }] && both.Count == 1 && both[0].Due == "2027-01-10");
        });

        await Check("portal: an assignment page alone stages a deadline card; overdue or submitted ones are skipped", async () =>
        {
            var late = DateTime.Today.AddDays(-30).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 11:59 PM";
            var ahead = DateTime.Today.AddDays(20).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 11:59 PM";

            async Task<PortalScanOutcome> Read(string due, string status)
            {
                var root = Path.Combine(AppContext.BaseDirectory, "portalfix-" + Guid.NewGuid().ToString("N")[..6]);
                var rt = CogniCustosRuntime.Create(root);
                rt.WebSources.Allow("localhost");
                rt.Portal.Session.Replace([new PortalCookie("sid", "check", "localhost", "/", Secure: false)]);
                var routes = new Dictionary<string, (int Status, string ContentType, string Body, string? Location)>
                {
                    ["/p/my/"] = (200, "text/html; charset=utf-8", """<html><body><a href="/p/course/view.php?id=7">ABC101</a></body></html>""", null),
                    ["/p/course/view.php"] = (200, "text/html; charset=utf-8", """
                        <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
                        <a href="/p/mod/assign/view.php?id=501" class="aalink"><span class="instancename">Essay 1 <span class="accesshide">Assignment</span></span></a>
                        </body></html>
                        """, null),
                    ["/p/mod/assign/view.php?id=501"] = (200, "text/html; charset=utf-8", Assignment(due, status), null),
                };
                using var server = new RoutedStubServer(routes);
                try { return await rt.Portal.ScanAsync(server.Base + "/p/my/"); }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(root, true); } catch { }
                }
            }

            var open = await Read(ahead, "No submissions have been made yet");
            var overdue = await Read(late, "No submissions have been made yet");
            var submitted = await Read(ahead, "Submitted for grading");
            Console.WriteLine($"      open: cards {open.Cards} new {open.Counts.NewDeadlines}; overdue: cards {overdue.Cards} skipped {overdue.Counts.SkippedOverdue}; submitted: cards {submitted.Cards} skipped {submitted.Counts.SkippedSubmitted}");
            return open.Counts.NewDeadlines == 1 && overdue.Counts.NewDeadlines == 0 && overdue.Counts.SkippedOverdue == 1
                   && submitted.Counts.NewDeadlines == 0 && submitted.Counts.SkippedSubmitted == 1;
        });
    }
}
