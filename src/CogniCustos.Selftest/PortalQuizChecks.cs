using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#21): a quiz page's closing time stages a deadline card, like an assignment page.</summary>
internal static partial class Program
{
    private static Task PortalQuizChecksAsync() =>
        Check("portal (#21): a quiz page's 'Closes:' stages a test deadline; 'Opens:' is not a deadline; a finished attempt is skipped", async () =>
        {
            var ahead = DateTime.Today.AddDays(12).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 4:00 PM";
            var opened = DateTime.Today.AddDays(-2).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 9:00 AM";
            string Quiz(string attempts) => $"""
                <html><head><title>ABC101: Test 1 | elearn</title></head><body>
                <div data-region="activity-dates"><div><strong>Opened:</strong> {opened}</div><div><strong>Closes:</strong> {ahead}</div></div>
                <p>{attempts}</p></body></html>
                """;
            var (date, time, status) = Moodle.QuizStatus(Quiz("No attempts have been made yet"));

            async Task<PortalScanOutcome> Read(string attempts)
            {
                var root = Path.Combine(AppContext.BaseDirectory, "portalquiz-" + Guid.NewGuid().ToString("N")[..6]);
                var rt = CogniCustosRuntime.Create(root);
                rt.WebSources.Allow("localhost");
                rt.Portal.Session.Replace([new PortalCookie("sid", "check", "localhost", "/", Secure: false)]);
                var routes = new Dictionary<string, (int Status, string ContentType, string Body, string? Location)>
                {
                    ["/p/my/"] = (200, "text/html; charset=utf-8", """<html><body><a href="/p/course/view.php?id=7">ABC101</a></body></html>""", null),
                    ["/p/course/view.php"] = (200, "text/html; charset=utf-8", """
                        <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
                        <a href="/p/mod/quiz/view.php?id=601" class="aalink"><span class="instancename">Test 1 <span class="accesshide">Quiz</span></span></a>
                        </body></html>
                        """, null),
                    ["/p/mod/quiz/view.php?id=601"] = (200, "text/html; charset=utf-8", Quiz(attempts), null),
                };
                using var server = new RoutedStubServer(routes);
                try { return await rt.Portal.ScanAsync(server.Base + "/p/my/"); }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(root, true); } catch { }
                }
            }

            var open = await Read("No attempts have been made yet");
            var done = await Read("Summary of your previous attempts State Finished Submitted Monday, 8 December 2026");
            Console.WriteLine($"      parsed {date} {time} '{status}'; open: new {open.Counts.NewDeadlines}; finished: new {done.Counts.NewDeadlines} skipped {done.Counts.SkippedSubmitted}");
            return date == DateTime.Today.AddDays(12).ToString("yyyy-MM-dd") && time == "16:00"
                   && open.Counts.NewDeadlines == 1 && done.Counts.NewDeadlines == 0 && done.Counts.SkippedSubmitted == 1;
        });
}
