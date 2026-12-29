using System.Globalization;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-7: the portal says an assignment is handed in while its task is still open. Made-up pages only.</summary>
internal static partial class Program
{
    private static async Task PortalSubmittedChecksAsync()
    {
        const string Waiting = "No submissions have been made yet", HandedIn = "Submitted for grading";

        // the status row of an assignment page, as Moodle prints it; the lecturer's own text says "submitted" too and must not count
        static string StatusPage(string due, string status) => $"""
            <html><body>
            <div><strong>Due:</strong> {due}</div>
            <div class="activity-description" id="intro"><p>Your essay is submitted as one PDF.</p></div>
            <table class="submissionsummarytable"><tr><th>Submission status</th><td>{status}</td></tr><tr><th>Grading status</th><td>Not graded</td></tr></table>
            </body></html>
            """;

        async Task<bool> WithPortal(string name, Func<PortalRig, Func<string, int, Task<PortalScanOutcome>>, Task<bool>> body)
        {
            using var rig = new PortalRig(name);
            using var server = new RoutedStubServer(new()
            {
                ["/p/my/"] = (200, "text/html; charset=utf-8", """<html><body><a href="/p/course/view.php?id=7">ABC101</a></body></html>""", null),
                ["/p/course/view.php"] = (200, "text/html; charset=utf-8", """
                    <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
                    <a href="/p/mod/assign/view.php?id=501" class="aalink"><span class="instancename">Essay 1 <span class="accesshide">Assignment</span></span></a>
                    </body></html>
                    """, null),
            });
            return await body(rig, (status, days) =>
            {
                var due = DateTime.Today.AddDays(days).ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture) + ", 11:59 PM";
                server.Routes["/p/mod/assign/view.php?id=501"] = (200, "text/html; charset=utf-8", StatusPage(due, status), null);
                return rig.Portal.ScanAsync(server.BaseIp + "/p/my/");
            });
        }

        PortalStagedCard? Card(PortalScanOutcome read) => read.Plan.Staged.FirstOrDefault(s => s.Kind == PortalStagedKind.Submitted && !s.AlreadyPending);

        await Check("portal submitted (design 48, 4-7): one card asks whether the task is done, once; yes ticks the task and nothing asks again", () => WithPortal("sub-yes", async (rig, read) =>
        {
            var (rt, portal) = (rig.Runtime, rig.Portal);
            var first = await read(Waiting, 9);
            var added = first.Plan.Staged.Single();
            var ok = portal.Confirm(added.Card.Id).Ok;
            var task = (await rt.Tasks.ListAsync()).Single();
            var quiet = await read(Waiting, 9);
            var handed = await read(HandedIn, 9);
            var card = Card(handed);
            var line = card is null ? "" : rig.Gate.Preview(card.Card.Id).Changes.FirstOrDefault()?.Line ?? "";
            var before = (await rt.Tasks.ListAsync()).Single().Done;
            var again = await read(HandedIn, 9);
            var yes = card is not null && portal.Confirm(card.Card.Id).Ok;
            var after = (await rt.Tasks.ListAsync()).Single();
            var last = await read(HandedIn, 9);
            Console.WriteLine($"      added {ok}, quiet {quiet.Counts.Cards}, handed in {handed.Counts.Submitted} '{card?.Card.Title}' '{line}', again {again.Counts.Submitted}+{again.Counts.AlreadyPending} waiting, done {before} -> {after.Done}, last {last.Counts.Cards}");
            return ok && quiet.Counts.Cards == 0 && handed.Counts is { Submitted: 1, Cards: 1 } && card!.Card.Title.Contains("Essay 1") && line.Contains(task.Title) && !before
                   && again.Counts is { Submitted: 0, AlreadyPending: 1 } && yes && after.Done && after.Due == task.Due && last.Counts.Cards == 0 && rt.Gate.Pending().Count == 0;
        }));

        await Check("portal submitted (4-7): no is remembered; returned and handed in again asks once more; a deadline that only passed asks nothing", () => WithPortal("sub-no", async (rig, read) =>
        {
            var (rt, portal) = (rig.Runtime, rig.Portal);
            portal.Confirm((await read(Waiting, 2)).Plan.Staged.Single().Card.Id);
            var card = Card(await read(HandedIn, 2))!;
            var no = portal.Decline(card.Card.Id).Ok;
            var aside = portal.SetAside().Count;
            var again = await read(HandedIn, 2);
            var returned = await read("Reopened", 2);
            var second = await read(HandedIn, 2);
            var retracted = await read(Waiting, 2); // taken back by the portal while the card waits: the card goes
            var pending = rt.Gate.Pending().Count;
            var late = await read(Waiting, -3);
            var due = late.Plan.Staged.Count(s => s.Kind == PortalStagedKind.Submitted);
            var open = !(await rt.Tasks.ListAsync()).Single().Done;
            Console.WriteLine($"      no {no}, set aside {aside}, again {again.Counts.Submitted}, returned {returned.Counts.Submitted}, second {second.Counts.Submitted}, waiting after it was taken back {pending}, past the deadline {due}, still open {open}");
            return no && aside == 0 && again.Counts.Submitted == 0 && returned.Counts.Submitted == 0 && second.Counts.Submitted == 1 && pending == 0 && due == 0 && open;
        }));

        await Check("portal submitted (4-7): a task the student ticked or deleted while the card waited: the hourly check takes the card away, and it is not asked again", () => WithPortal("sub-tick", async (rig, read) =>
        {
            var (rt, portal) = (rig.Runtime, rig.Portal);
            // the student's own task of that name, never confirmed from a card: linked and asked about in the same read
            var due = DateTime.Today.AddDays(5);
            var id = await rt.Tasks.AddAsync("ABC101 · Essay 1 Assignment", due.ToString("yyyy-MM-dd"));
            var first = await read(HandedIn, 5);
            var none = portal.Sweep(DateTimeOffset.Now).Answered;
            await rt.Tasks.SetDoneAsync(id, true);
            var swept = portal.Sweep(DateTimeOffset.Now).Answered;
            var pending = rt.Gate.Pending().Count;
            await rt.Tasks.SetDoneAsync(id, false);
            var again = await read(HandedIn, 5);
            await read("Reopened", 5);
            var second = await read(HandedIn, 5);
            var deleted = await rt.Tasks.DeleteAsync(id);
            var gone = portal.Sweep(DateTimeOffset.Now).Answered;
            Console.WriteLine($"      own task: {first.Counts.Submitted} card, checks {none} then {swept}, waiting {pending}, unticked and read again {again.Counts.Submitted}; handed in again {second.Counts.Submitted}, deleted {deleted}, check {gone}");
            return first.Counts is { Submitted: 1, NewDeadlines: 0 } && none == 0 && swept == 1 && pending == 0 && again.Counts.Submitted == 0
                   && second.Counts.Submitted == 1 && deleted && gone == 1 && rt.Gate.Pending().Count == 0;
        }));
    }
}
