using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Development command: run the Moodle extractors over HTML that was saved earlier, without a
/// browser or the network. This is how the extractors are checked against the real pages (the
/// confirmation-card flow is not involved yet).
///
///   CogniCustos.Sample.exe --portal-events &lt;directory-with-captured-html&gt;
/// </summary>
internal static class PortalEvents
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch { /* redirected console */ }

        var index = Array.IndexOf(args, "--portal-events");
        var dir = index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal)
            ? Path.GetFullPath(args[index + 1])
            : Path.GetFullPath("portal-fixtures");

        if (!Directory.Exists(dir))
        {
            Console.WriteLine("目录不存在：" + dir);
            return 2;
        }

        var events = new List<PortalEvent>();
        var upcomingEvents = new List<PortalEvent>();
        var courses = new List<PortalCourse>();
        var documents = new List<(string Course, PortalActivity Activity)>();
        var assignmentPages = new Dictionary<string, (string? Date, string? Time, string? Status)>();

        foreach (var file in Directory.GetFiles(dir, "*.html").OrderBy(f => f, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(file);
            var html = File.ReadAllText(file);

            var assignPage = Regex.Match(name, @"-x-assign-(?<id>\d+)\.html$");
            if (assignPage.Success)
            {
                assignmentPages[assignPage.Groups["id"].Value] = Moodle.AssignmentStatus(html);
                continue;
            }

            if (name.Contains("calendar", StringComparison.OrdinalIgnoreCase))
            {
                if (name.Contains("upcoming", StringComparison.OrdinalIgnoreCase))
                {
                    var upcoming = Moodle.CalendarUpcoming(html, name);
                    Console.WriteLine($"{name}: upcoming {upcoming.Count} 条（时间来源）");
                    upcomingEvents.AddRange(upcoming);
                }
                else
                {
                    var month = Moodle.CalendarMonth(html, name);
                    var dated = month.Count(e => e.Due is not null);
                    Console.WriteLine($"{name}: 月视图 {month.Count} 条（带日期 {dated} 条）");
                    events.AddRange(month);
                }

                continue;
            }

            if (!name.Contains("course", StringComparison.OrdinalIgnoreCase)) continue;

            var course = Moodle.Course(html, name);
            if (course is null)
            {
                Console.WriteLine($"{name}: 不是课程页（标题不像 \"Course: …\"）");
                continue;
            }

            var planner = Moodle.PlannerDocuments(course);
            Console.WriteLine($"{name}: {course.ShortName} · 活动 {course.Activities.Count} · 计划/大纲文件 {planner.Count}");
            courses.Add(course);
            foreach (var document in planner) documents.Add((course.ShortName, document));
        }

        // the calendar event points at an activity id; the course pages say which course that is,
        // and the assignment page adds the exact due time and the submission status
        var courseByActivity = courses
            .SelectMany(c => c.Activities.Select(a => (Id: a.Id, Course: c.ShortName)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.First().Course);

        var enriched = new List<PortalEvent>(events.Count);
        foreach (var e in events)
        {
            var id = ActivityId(e.Url);
            var updated = e;

            if (string.IsNullOrEmpty(updated.Course) && id is not null && courseByActivity.TryGetValue(id, out var course))
                updated = updated with { Course = course };

            if (id is not null && assignmentPages.TryGetValue(id, out var page))
            {
                updated = updated with
                {
                    Due = page.Date ?? updated.Due,
                    DueTime = page.Time ?? updated.DueTime,
                    Status = page.Status ?? updated.Status
                };
            }

            if (id is not null)
            {
                var timed = upcomingEvents.FirstOrDefault(u => ActivityId(u.Url) == id && u.Start is not null);
                if (timed is not null)
                    updated = updated with { Start = timed.Start, End = timed.End, DueTime = timed.Start ?? updated.DueTime };
            }

            enriched.Add(updated);
        }

        events = enriched;

        Console.WriteLine();
        Console.WriteLine("== 事件（按日期） ==");
        foreach (var group in events
                     .OrderBy(e => e.Due ?? "9999")
                     .ThenBy(e => e.Course)
                     .ThenBy(e => e.Title)
                     .GroupBy(e => e.Due ?? "（无日期）"))
        {
            Console.WriteLine(group.Key);
            foreach (var e in group)
            {
                var time = string.IsNullOrWhiteSpace(e.DueTime) ? "" : " " + e.DueTime;
                var course = string.IsNullOrWhiteSpace(e.Course) ? "" : "  · " + e.Course;
                var status = string.IsNullOrWhiteSpace(e.Status) ? "" : "  （" + e.Status + "）";
                Console.WriteLine($"   [{e.Kind}]{time} {e.Title}{course}{status}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("== 计划/大纲文件（Course Planner 等） ==");
        foreach (var (course, activity) in documents.OrderBy(d => d.Course).ThenBy(d => d.Activity.Title))
            Console.WriteLine($"   {course,-10} {activity.Title}  →  {activity.Url}");

        Console.WriteLine();
        Console.WriteLine($"合计：课程 {courses.Count}，事件 {events.Count}（其中作业页带上时间的 {events.Count(e => e.DueTime is not null)}），计划文件 {documents.Count}");

        if (args.Contains("--stage"))
        {
            var rootIndex = Array.IndexOf(args, "--root");
            var root = rootIndex >= 0 && rootIndex + 1 < args.Length
                ? Path.GetFullPath(args[rootIndex + 1])
                : Path.Combine(Path.GetTempPath(), "cc-portal-plan-" + Guid.NewGuid().ToString("N")[..6]);

            var runtime = CogniCustosRuntime.Create(root);
            var plan = PortalProposals.StageAsync(events, runtime.Tasks, runtime.Schedule, runtime.Gate, "elearning.usm.my")
                .GetAwaiter().GetResult();

            Console.WriteLine();
            Console.WriteLine("== 待确认卡片 ==");
            foreach (var card in plan.Cards)
            {
                Console.WriteLine($"   {card.Id}");
                Console.WriteLine($"     {card.Title}");
                Console.WriteLine($"     {card.Summary}");
            }

            Console.WriteLine(plan.Summary);
            Console.WriteLine($"   数据目录：{root}");
            Console.WriteLine($"   现在待确认共 {runtime.Gate.Pending().Count} 张");
        }

        return events.Count > 0 || documents.Count > 0 ? 0 : 1;
    }

    /// <summary>The activity id in a Moodle URL ("…/mod/assign/view.php?id=37787" → "37787").</summary>
    private static string? ActivityId(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var match = Regex.Match(url, @"[?&]id=(?<id>\d+)");
        return match.Success ? match.Groups["id"].Value : null;
    }
}
