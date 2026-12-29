using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// The second check on the real portal (12-29): the student chooses the courses to read, a read goes on to the last page, and three
/// faults the made-up pages had hidden: a name with its own type word swallowed the next activity, a card without its course, and a
/// group assignment's "nothing has been submitted".
/// </summary>
internal static partial class Program
{
    private static async Task PortalCourseChecksAsync()
    {
        const string Open = "No submissions have been made yet";
        // a fixed day in the middle of a month, so the pages read (next month's calendar near its end) are the same on every day
        string Day(int ahead) => FixedToday.AddDays(ahead).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string Long(int ahead) => FixedToday.AddDays(ahead).ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture);

        // an activity row as the real site prints it: the hidden type word is left out when the name has that word already
        static string Row(string kind, int id, string title, string? typeWord) =>
            $"<li><a href=\"/mod/{kind}/view.php?id={id}\" class=\" aalink stretched-link\" onclick=\"\"><img src=\"/theme/icon\" alt=\"\" /><span class=\"instancename\">{title}"
            + (typeWord is null ? "" : $" <span class=\"accesshide \" > {typeWord}</span>") + "</span></a><span class=\"badge\"> new </span></li>";
        static string Course(string code, params string[] rows) =>
            $"<html><head><title>Course: {code} MADE-UP COURSE | elearn</title></head><body><ul>{string.Concat(rows)}</ul></body></html>";
        string Work(string course, string title, int ahead, string status) =>
            $"<html><head><title>{course}-261-000: {title} | elearn</title></head><body><table class=\"generaltable\"><tr><th>Due date</th><td>{Long(ahead)}, 5:00 PM</td></tr>"
            + $"<tr><th>Submission status</th><td>{status}</td></tr></table></body></html>";
        static string Home(params int[] courses) =>
            "<html><body>" + string.Concat(courses.Select(c => $"<a href=\"/course/view.php?id={c}\">course {c}</a>")) + "<a href=\"/calendar/view.php?view=month\">Calendar</a></body></html>";
        static (int, string, string, string?) Page(string body) => (200, "text/html; charset=utf-8", body, null);
        static PortalFolderSettings Choose(params string[] only) =>
            new(null, new Dictionary<string, string>(), new Dictionary<string, string>()) { Only = only };

        await Check("portal courses (12-29): codes are taken as they are typed", async () =>
        {
            await Task.CompletedTask;
            string S(string? typed) => string.Join("|", PortalCourses.Split(typed));
            var seen = new Dictionary<string, string> { ["CPT316W"] = "CPT316W THEORY AND PRACTICE", ["CAT304W"] = "CAT304W GROUP PROJECT", ["CPC351W"] = "CPC351W MADE-UP" };
            var split = S("CPT316, CAT304") == "CPT316|CAT304" && S("cpt 316，cat304w；CPT316-261-000") == "CPT316|CAT304W"
                        && S("CPT316 CAT304") == "CPT316|CAT304" && S("Group Project") == "Group Project" && S("  ") == "" && S(null) == "";
            var wants = PortalCourses.Wants(["CPT316"], "CPT316W", null) && PortalCourses.Wants(["cat304w"], "CAT304", null)
                        && !PortalCourses.Wants(["CPT316"], "CPT315W", "CPT315W THEORY") && PortalCourses.Wants(["group project"], "CAT304W", seen["CAT304W"])
                        && PortalCourses.Wants([], "ANY1", null) && !PortalCourses.Wants(["CPC35"], "CPC351W", "CPC351W MADE-UP");
            var missing = string.Join("|", PortalCourses.NotFound(["CPT316", "XYZ999", "group project"], seen));
            var same = PortalCourses.Same("CPT316W", "CPT316-261-000") && !PortalCourses.Same("CPT316W", "CPC351W") && !PortalCourses.Same("", "");
            Console.WriteLine($"      split {split} wants {wants} missing {missing} same {same}");
            return split && wants && missing == "XYZ999" && same;
        });

        await Check("portal courses (12-29): a name with its own type word keeps to itself; the next activity keeps its name and its course", async () =>
        {
            await Task.CompletedTask;
            var page = Course("ABC101", Row("assign", 1, "Assignment 1 - due soon", null), Row("resource", 2, "Notes", "File"), Row("assign", 3, "Quiz and Assignment 2", null),
                Row("assign", 4, "Essay &amp; Report", "Assignment"), Row("url", 5, "Course Planner", "URL"));
            var found = Moodle.Activities(page, "https://portal.invalid/course/view.php?id=7");
            var list = string.Join("|", found.Select(a => a.Id + ":" + a.Title));
            Console.WriteLine("      " + list);
            return list == "1:Assignment 1 - due soon|2:Notes File|3:Quiz and Assignment 2|4:Essay & Report Assignment|5:Course Planner URL";
        });

        await Check("portal courses (12-29): every deadline has its course, one seen only on its own page too; a group's unhanded work is offered as not handed in", async () =>
        {
            using var server = new RoutedStubServer(new()
            {
                ["/my/"] = Page(Home(3)),
                ["/course/view.php"] = Page(Course("ABC101W", Row("assign", 41, "Assignment 1 - due soon", null), Row("assign", 42, "Lab", "Assignment"))
                    .Replace("</body>", "<p><a href=\"/mod/assign/view.php?id=43\">see also the project page</a></p></body>")),
                ["/calendar/view.php?view=month"] = Page(MonthPage((Day(9), "mod_assign", "due", "/mod/assign/view.php?id=41", "Assignment 1 - due soon is due"))),
                ["/mod/assign/view.php?id=41"] = Page(Work("ABC101", "Assignment 1 - due soon", 9, Open)),
                ["/mod/assign/view.php?id=42"] = Page(Work("ABC101", "Lab", 40, "Submitted for grading")),
                ["/mod/assign/view.php?id=43"] = Page(Work("ABC101", "Project", 50, "Nothing has been submitted for this assignment")),
            });
            using var rig = new PortalRig("portal-own-page", clock: PortalFixedNow);
            var read = await rig.Portal.ScanAsync(server.BaseIp + "/my/");
            var cards = read.Plan.Staged.Select(s => $"{s.Course}/{s.Title}/{s.Due}/{PortalDisplay.StatusCode(s.Status)}").Order(StringComparer.Ordinal).ToList();
            Console.WriteLine($"      {string.Join(" | ", cards)}; submitted {read.Counts.SkippedSubmitted}");
            return cards.SequenceEqual([$"ABC101W/Assignment 1 - due soon/{Day(9)}/not-submitted", $"ABC101W/Project/{Day(50)}/not-submitted"])
                   && read.Counts.SkippedSubmitted == 1;
        });

        // two courses with twenty assignments each: 43 pages and the calendars
        Dictionary<string, (int Status, string ContentType, string Body, string? Location)> Full()
        {
            var routes = new Dictionary<string, (int Status, string ContentType, string Body, string? Location)>
            {
                ["/my/"] = Page(Home(3, 4)),
                ["/course/view.php?id=3"] = Page(Course("ABC101W", Enumerable.Range(1, 20).Select(i => Row("assign", 100 + i, "Task " + i, "Assignment")).ToArray())),
                ["/course/view.php?id=4"] = Page(Course("XYZ202W", Enumerable.Range(1, 20).Select(i => Row("assign", 200 + i, "Work " + i, "Assignment")).ToArray())),
                ["/calendar/view.php?view=month"] = Page(MonthPage((Day(5), "mod_assign", "due", "/mod/assign/view.php?id=101", "Task 1 is due"),
                    (Day(6), "mod_assign", "due", "/mod/assign/view.php?id=201", "Work 1 is due"))),
            };
            for (var i = 1; i <= 20; i++)
            {
                routes[$"/mod/assign/view.php?id={100 + i}"] = Page(Work("ABC101", "Task " + i, i == 1 ? 5 : 40 + i, Open));
                routes[$"/mod/assign/view.php?id={200 + i}"] = Page(Work("XYZ202", "Work " + i, i == 1 ? 6 : 70 + i, Open));
            }

            return routes;
        }

        await Check("portal courses (12-29): a read goes on past the 24th page to the last one, and says how many there are", async () =>
        {
            using var server = new RoutedStubServer(Full());
            using var rig = new PortalRig("portal-all-pages", clock: PortalFixedNow);
            var reports = new List<PortalCrawlProgress>();
            var read = await rig.Portal.ScanAsync(server.BaseIp + "/my/", new PortalScanOptions(new SyncProgress<PortalCrawlProgress>(reports.Add)));
            var last = reports[^1];
            Console.WriteLine($"      pages {read.PagesRead} left {read.PagesLeft} new {read.Counts.NewDeadlines} last {last.PagesRead}/{last.MaxPages} {last.Known}");
            // the start page, two courses, the month and forty assignments; the "upcoming" view answers like the month on this site
            return read.PagesRead > 43 && read.PagesLeft == 0 && read.Counts.NewDeadlines == 40 && last.Known && last.PagesRead == read.PagesRead && last.MaxPages < 47;
        });

        await Check("portal courses (12-29): what one read's guard leaves out is counted and said", async () =>
        {
            using var server = new RoutedStubServer(Full());
            using var rig = new PortalRig("portal-left", clock: PortalFixedNow);
            var read = await rig.Portal.ScanAsync(server.BaseIp + "/my/", new PortalScanOptions(MaxPages: 10));
            Console.WriteLine($"      pages {read.PagesRead} left {read.PagesLeft}: {read.Summary}");
            return read is { PagesRead: 10, PagesLeft: 35 } && read.Summary.Contains("35", StringComparison.Ordinal);
        });

        await Check("portal courses (12-29): only the chosen course is read and offered; a task of another course is still followed", async () =>
        {
            var routes = Full();
            using var server = new RoutedStubServer(routes);
            using var rig = new PortalRig("portal-chosen", clock: PortalFixedNow);
            // the student took one deadline of the other course before
            var first = await rig.Portal.ScanAsync(server.BaseIp + "/my/", new PortalScanOptions(MaxPages: 4));
            var other = first.Plan.Staged.Single(s => s.Course == "XYZ202W");
            var taken = rig.Portal.Confirm(other.Card.Id).Ok;
            foreach (var s in first.Plan.Staged.Where(s => s.Course == "ABC101W")) rig.Gate.Reject(s.Card.Id);

            rig.Portal.Folders = () => Choose("abc 101", "QQQ777");
            var before = server.Requests.Count;
            var read = await rig.Portal.ScanAsync(server.BaseIp + "/my/");
            var asked = server.Requests.Skip(before).Select(r => r.Path).ToList();
            var foreign = asked.Count(p => p.Contains("/mod/assign/view.php?id=2", StringComparison.Ordinal));
            var courses = read.Plan.Staged.Select(s => s.Course).Distinct().ToList();
            Console.WriteLine($"      taken {taken}; pages {read.PagesRead} foreign {foreign} courses {string.Join(",", courses)} new {read.Counts.NewDeadlines} " +
                              $"elsewhere {read.Counts.OtherCourses} gone {read.Counts.Gone} not found {string.Join(",", read.CoursesNotFound)} seen {string.Join(",", read.CoursesSeen)}");

            // the deadline taken before moves: its card comes although its course is not chosen
            routes["/calendar/view.php?view=month"] = Page(MonthPage((Day(5), "mod_assign", "due", "/mod/assign/view.php?id=101", "Task 1 is due"),
                (Day(8), "mod_assign", "due", "/mod/assign/view.php?id=201", "Work 1 is due"), (Day(9), "mod_assign", "due", "/mod/assign/view.php?id=202", "Work 2 is due")));
            var moved = await rig.Portal.ScanAsync(server.BaseIp + "/my/");
            var change = moved.Plan.Staged.Where(s => s.Kind == PortalStagedKind.TimeChanged).Select(s => $"{s.Course}/{s.Title}/{s.Due}").ToList();
            Console.WriteLine($"      then: changed {string.Join(",", change)} elsewhere {moved.Counts.OtherCourses} gone {moved.Counts.Gone}");
            return taken && read.PagesRead == 25 && foreign == 0 && courses.SequenceEqual(["ABC101W"]) && read.Counts.Gone == 0
                   && read.CoursesNotFound.SequenceEqual(["QQQ777"]) && read.CoursesSeen.SequenceEqual(["ABC101W", "XYZ202W"])
                   && change.SequenceEqual([$"XYZ202W/Work 1/{Day(8)}"]) && moved.Counts.OtherCourses == 1 && moved.Counts.Gone == 0;
        });

        await Check("portal courses (12-29): a course file taken once is not offered again, its name kept with the portal's own word or without it", async () =>
        {
            var routes = new Dictionary<string, (int, string, string, string?)>
            {
                ["/my/"] = Page(Home(1)),
                ["/course/view.php?id=1"] = Page(Course("ABC101W", Row("resource", 301, "Course Planner", "File"), Row("resource", 302, "Lab schedule", "File"))),
                ["/calendar/view.php?view=month"] = Page(MonthPage()),
            };
            using var server = new RoutedStubServer(routes);
            var said = new List<string>();
            foreach (var word in new[] { "", " File" })
            {
                using var rig = new PortalRig("portal-taken", clock: PortalFixedNow);
                var first = await rig.Portal.ScanAsync(server.BaseIp + "/my/");
                foreach (var s in first.Plan.Staged) rig.Gate.Reject(s.Card.Id);
                // as the download keeps it ("Course Planner"), and as a version before kept it ("Course Planner File")
                rig.Runtime.Knowledge.Import(new MaterialImport("ABC101W · Course Planner" + word, "material", null, ["one page of planner text"]));
                var second = await rig.Portal.ScanAsync(server.BaseIp + "/my/");
                said.Add($"{first.Plan.Staged.Count(s => s.Kind == PortalStagedKind.File)}>{string.Join(",", second.Plan.Staged.Where(s => s.Kind == PortalStagedKind.File).Select(s => s.Title))}");
            }

            Console.WriteLine($"      {string.Join(" / ", said)}");
            return said.All(s => s.StartsWith("2>", StringComparison.Ordinal) && !s.Contains("Planner", StringComparison.Ordinal));
        });

        await Check("portal courses (12-29): at a sign-in only the start page and the course pages are read; the list follows the portal, and a page that did not open changes nothing", async () =>
        {
            var routes = Full();
            using var server = new RoutedStubServer(routes);
            using var rig = new PortalRig("portal-find", clock: PortalFixedNow);
            var now = new List<string>();
            rig.Portal.CoursesNow = codes => now.Add(string.Join("+", codes.Order(StringComparer.Ordinal)));
            var both = await rig.Portal.FindCoursesAsync(server.BaseIp + "/my/");
            var asked = server.Requests.Count;
            var cards = rig.Gate.Pending().Count;
            var kept = routes["/course/view.php?id=4"];
            routes["/course/view.php?id=4"] = (500, "text/plain", "no", null);
            var broken = await rig.Portal.FindCoursesAsync(server.BaseIp + "/my/");
            routes["/course/view.php?id=4"] = kept;
            routes["/my/"] = Page(Home(4));
            var one = await rig.Portal.FindCoursesAsync(server.BaseIp + "/my/");
            Console.WriteLine($"      {string.Join(",", both ?? [])} with {asked} requests, {cards} cards; broken {(broken is null ? "null" : "not null")}; then {string.Join(",", one ?? [])}; told {string.Join(" / ", now)}; busy {rig.Portal.IsBusy}");
            return both?.SequenceEqual(["ABC101W", "XYZ202W"]) == true && asked == 3 && cards == 0 && broken is null && one?.SequenceEqual(["XYZ202W"]) == true
                   && now.SequenceEqual(["ABC101W+XYZ202W", "XYZ202W"]) && !rig.Portal.IsBusy;
        });

        await Check("portal courses (12-29): the choice is kept in the settings, and empty is every course again", async () =>
        {
            await Task.CompletedTask;
            var root = Path.Combine(AppContext.BaseDirectory, "portal-only-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                rt.Portal.CoursesSeen!(new Dictionary<string, string> { ["CPT316W"] = "CPT316W THEORY", ["CAT304W"] = "CAT304W GROUP PROJECT" });
                string Reads() => string.Join(",", rt.PortalFolders().Courses.Where(c => c.Read).Select(c => c.Code));
                var all = Reads();
                rt.SetPortalCoursesRead("cpt316， xyz 999");
                var (text, unknown) = rt.PortalCoursesRead();
                var some = Reads();
                var handed = string.Join(",", rt.Portal.Folders!().Only);
                rt.SetPortalCoursesRead(" ");
                Console.WriteLine($"      all {all}; '{text}' unknown {string.Join(",", unknown)} reads {some} handed {handed}; again {Reads()}");
                // last semester's course is off the portal now: it goes from the list, but stays for a folder chosen for it
                rt.Portal.CoursesNow!(["CPT316W"]);
                var here = string.Join(",", rt.PortalFolders().Courses.Select(c => c.Code));
                rt.SetPortalCourseFolder("CAT304W", Path.Combine(root, "own"));
                var kept = string.Join(",", rt.PortalFolders().Courses.Select(c => (c.Here ? "+" : "-") + c.Code));
                rt.SetPortalCoursesRead("CAT304");
                var gone = string.Join(",", rt.PortalCoursesRead().Unknown);
                rt.SetPortalCoursesRead("");
                rt.Portal.CoursesNow!(["CAT304W", "CPT316W"]);
                Console.WriteLine($"      on the portal now {here}; with a folder of its own {kept}; asked for and gone {gone}");
                return here == "CPT316W" && kept == "-CAT304W,+CPT316W" && gone == "CAT304" && all == "CAT304W,CPT316W" && text == "CPT316, XYZ999" && unknown.SequenceEqual(["XYZ999"]) && some == "CPT316W" && handed == "CPT316,XYZ999"
                       && Reads() == "CAT304W,CPT316W" && rt.PortalCoursesRead().Text.Length == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });
    }
}
