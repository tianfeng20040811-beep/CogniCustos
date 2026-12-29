using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-3: a confirmed group taken back as one. Made-up data only.</summary>
internal static partial class Program
{
    private static Change AddBlock(string date, string start, string end, string title) =>
        new(PlannerTools.TargetScheduleAdd, JsonSerializer.Serialize(new { date, start, end, title }));

    private static Change AddTask(string title, string? due) =>
        new(BuiltinTools.TargetTasksAdd, JsonSerializer.Serialize(new { title, due, level = "short" }));

    private static async Task UndoChecksAsync()
    {
        await Check("undo 4-3 (R1, R4, R5): eight things confirmed, one moved and one marked done since: six go back, the two stay; nothing is deleted; a second undo does nothing", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "undo-eight-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var db = Path.Combine(root, "state", "cognicustos.db");
                var own = await rt.Schedule.AddAsync("2027-03-01", "08:00", "09:00", "My own entry", null);
                var set = rt.Gate.ProposeSet("Eight", "made up", [
                    AddBlock("2027-03-01", "10:00", "11:00", "ABC123 Lecture 1"), AddBlock("2027-03-02", "10:00", "11:00", "ABC123 Lecture 2"),
                    AddBlock("2027-03-03", "10:00", "11:00", "ABC123 Lecture 3"), AddBlock("2027-03-04", "10:00", "11:00", "ABC123 Lecture 4"),
                    AddTask("Report 1", "2027-03-05"), AddTask("Report 2", "2027-03-06"), AddTask("Report 3", null), AddTask("Report 4", "2027-03-08 12:00")]);
                if (rt.Gate.PreviewUndo(set.Id).CanUndo) problems.Add("a waiting card can be undone");
                if (!rt.Gate.Approve(set.Id).Ok) problems.Add("not approved");
                if (rt.Gate.PreviewUndo(set.Id) is not { CanUndo: true, Undoes: 8, ChangedLater.Count: 0 } || rt.Gate.PreviewUndo(set.Id).Items.Any(i => i.Restores)) problems.Add("right after confirming: " + string.Join("; ", rt.Gate.PreviewUndo(set.Id).Items));

                var blocks = await rt.Schedule.ListRangeAsync("2027-03-01", "2027-03-31");
                var moved = blocks.Single(b => b.Title == "ABC123 Lecture 2");
                await rt.Schedule.UpdateAsync(moved.Id, "2027-03-02", "15:00", "16:00", moved.Title);
                var done = (await rt.Tasks.ListAsync()).Single(t => t.Title == "Report 2");
                await rt.Tasks.CompleteAsync(done.Id);

                var preview = rt.Gate.PreviewUndo(set.Id);
                if (preview is not { CanUndo: true, Undoes: 6, ChangedLater: [{ Title: "ABC123 Lecture 2", Date: "2027-03-02", Start: "15:00", State: UndoItemState.Changed },
                        { Title: "Report 2", Date: "2027-03-06", State: UndoItemState.Done }] })
                    problems.Add("after the two changes: " + string.Join("; ", preview.Items));
                var rows = Scalar(db, "SELECT (SELECT COUNT(*) FROM tasks) + (SELECT COUNT(*) FROM schedule_blocks);");
                var outcome = rt.Gate.Undo(set.Id);
                if (outcome is not { Ok: true, Undone: 6, Left: 2 }) problems.Add("the undo: " + outcome);
                var after = await rt.Schedule.ListRangeAsync("2027-03-01", "2027-03-31");
                var tasks = await rt.Tasks.ListAsync();
                if (!after.Select(b => b.Id).Order().SequenceEqual(new[] { own, moved.Id }.Order()) || after.Single(b => b.Id == moved.Id).Start != "15:00")
                    problems.Add("the calendar after: " + string.Join("; ", after.Select(b => b.Title + " " + b.Start)));
                if (tasks is not [{ Title: "Report 2", Done: true }]) problems.Add("the tasks after: " + string.Join("; ", tasks.Select(t => t.Title)));
                if (Scalar(db, "SELECT (SELECT COUNT(*) FROM tasks) + (SELECT COUNT(*) FROM schedule_blocks);") != rows) problems.Add("rows were deleted or added");
                if (Scalar(db, "SELECT (SELECT COUNT(*) FROM tasks WHERE archived_reason = 'undone') + (SELECT COUNT(*) FROM schedule_blocks WHERE archived_reason = 'undone');") != 6) problems.Add("not six archived as undone");

                var again = rt.Gate.Undo(set.Id);
                if (again.Ok || rt.Gate.PreviewUndo(set.Id) is not { CanUndo: false, UndoneAt: not null } || (await rt.Schedule.ListRangeAsync("2027-03-01", "2027-03-31")).Count != 2)
                    problems.Add("a second undo: " + again);
                if (rt.Gate.Get(set.Id) is not { Status: ProposalStatus.Approved, UndoneAt: not null }) problems.Add("two were left, so it stays confirmed: " + rt.Gate.Get(set.Id)?.Status);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("undo 4-3 (R5): a failure half way leaves every row as it was and the group can still be undone; afterwards all of it goes and the card stands like an ignored one", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "undo-half-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var db = Path.Combine(root, "state", "cognicustos.db");
                var set = rt.Gate.ProposeSet("Three", "made up", [
                    AddBlock("2027-03-01", "10:00", "11:00", "First"), AddTask("Second", "2027-03-05"), AddBlock("2027-03-03", "10:00", "11:00", "Third")]);
                rt.Gate.Approve(set.Id);
                string Rows() => Text(db, "SELECT (SELECT group_concat(id || title || IFNULL(archived_at, '-')) FROM schedule_blocks) || (SELECT group_concat(id || title || IFNULL(archived_at, '-')) FROM tasks);") ?? "";
                var before = Rows();
                ExecSql(db, "CREATE TRIGGER stop BEFORE UPDATE ON schedule_blocks WHEN OLD.title = 'Third' BEGIN SELECT RAISE(ABORT, 'made up'); END;");
                var failed = rt.Gate.Undo(set.Id);
                if (failed is not { Ok: false, Undone: 0 }) problems.Add("the failing undo: " + failed);
                if (Rows() != before) problems.Add("rows changed: " + Rows());
                if (rt.Gate.Get(set.Id) is not { Status: ProposalStatus.Approved, UndoneAt: null } || !rt.Gate.PreviewUndo(set.Id).CanUndo) problems.Add("the group lost its undo");
                ExecSql(db, "DROP TRIGGER stop;");
                var worked = rt.Gate.Undo(set.Id);
                if (worked is not { Ok: true, Undone: 3, Left: 0 }) problems.Add("the second try: " + worked);
                if (rt.Gate.Get(set.Id) is not { Status: ProposalStatus.Rejected, UndoneAt: not null }) problems.Add("all taken back, yet it is " + rt.Gate.Get(set.Id)?.Status);
                if ((await rt.Tasks.ListAsync()).Count != 0 || (await rt.Schedule.ListRangeAsync("2027-03-01", "2027-03-31")).Count != 0) problems.Add("something is left");
                if (rt.Gate.Confirmed(20) is not [{ UndoneAt: not null } listed] || listed.Id != set.Id) problems.Add("the handled list does not have it");
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("undo 4-3 (R3, R4): a changed entry, a changed task and a done mark get their old values back; ticked, what the student set on the same row since stays; both layers undone one after the other", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "undo-update-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var db = Path.Combine(root, "state", "cognicustos.db");
                var block = await rt.Schedule.AddAsync("2027-03-01", "10:00", "11:00", "Group meeting", null, place: "DK B");
                var task = await rt.Tasks.AddPlannedAsync("Essay", "2027-03-05", "mid", null);
                var chore = await rt.Tasks.AddAsync("Chore", null);
                Change Move(string date, string start, string end) => new(PlannerTools.TargetScheduleUpdate, JsonSerializer.Serialize(new { id = block, date, start, end, title = "Group meeting" }));
                async Task<ScheduleBlock> Entry() => (await rt.Schedule.ListRangeAsync("2027-01-01", "2027-12-31")).Single(b => b.Id == block);
                async Task<TaskItem> One(int id) => (await rt.Tasks.ListAsync()).Single(t => t.Id == id);

                var first = rt.Gate.ProposeSet("First", "made up", [Move("2027-03-02", "14:00", "15:00"),
                    new Change(BuiltinTools.TargetTasksUpdate, JsonSerializer.Serialize(new { id = task, title = "Essay", due = "2027-03-09", level = "mid" })),
                    new Change(BuiltinTools.TargetTasksComplete, JsonSerializer.Serialize(new { id = chore }))]);
                rt.Gate.Approve(first.Id);
                var second = rt.Gate.ProposeSet("Second", "made up", [Move("2027-03-03", "16:00", "17:00")]);
                rt.Gate.Approve(second.Id);

                // the first group's entry was moved again by the second: it is one of those changed later
                if (rt.Gate.PreviewUndo(first.Id) is not { Undoes: 2, ChangedLater: [{ Title: "Group meeting", HasBlock: true, HasTask: false }] } || !rt.Gate.PreviewUndo(first.Id).Items.All(i => i.Restores)) problems.Add("with a later move: " + string.Join("; ", rt.Gate.PreviewUndo(first.Id).Items));
                if (rt.Gate.Undo(second.Id) is not { Ok: true, Undone: 1 } || await Entry() is not { Date: "2027-03-02", Start: "14:00", Place: "DK B" }) problems.Add("the second undone: " + await Entry());

                // now the entry is as the first wrote it; the student marks the essay done and gives the entry a link
                await rt.Tasks.CompleteAsync(task);
                await rt.Schedule.SetLinkAsync(block, "https://meet.example.com/room");
                var preview = rt.Gate.PreviewUndo(first.Id);
                if (preview is not { Undoes: 1, ChangedLater: [{ State: UndoItemState.Changed } entry, { State: UndoItemState.Done } essay] }) return Failed("with the student's marks: " + string.Join("; ", preview.Items));
                if (rt.Gate.Undo(first.Id, [entry.Key, essay.Key, 99]) is not { Ok: true, Undone: 3, Left: 0 }) problems.Add("ticked, not all taken back");
                if (await Entry() is not { Date: "2027-03-01", Start: "10:00", End: "11:00", Place: "DK B", Link: "https://meet.example.com/room" }) problems.Add("the entry: " + await Entry());
                if (await One(task) is not { Due: "2027-03-05", Done: true, Level: "mid" }) problems.Add("the essay: " + await One(task));
                if (await One(chore) is not { Done: false }) problems.Add("the chore is still done");
                if (Scalar(db, "SELECT COUNT(*) FROM schedule_blocks WHERE archived_reason = 'undone' AND start = '14:00' AND link IS NOT NULL;") != 1) problems.Add("what the entry held was not kept");

                bool Failed(string why)
                {
                    Console.WriteLine("      " + why);
                    return false;
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("undo 4-3 (R2, R6, R8): a task and its own entry are one thing; deleted things are not counted; a write that names no rows, or a card confirmed before, has no undo", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "undo-pair-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var db = Path.Combine(root, "state", "cognicustos.db");
                var pair = rt.Gate.ProposeSet("Pair", "made up", [AddTask("ABC101 final exam", "2027-03-05 09:00"), AddBlock("2027-03-05", "09:00", "11:00", "ABC101 final exam"), AddBlock("2027-03-06", "09:00", "11:00", "Another day")]);
                rt.Gate.Approve(pair.Id);
                if (rt.Gate.PreviewUndo(pair.Id) is not { Undoes: 2, Items: [{ HasTask: true, HasBlock: true, Start: "09:00" }, { HasTask: false }] }) problems.Add("the pair: " + string.Join("; ", rt.Gate.PreviewUndo(pair.Id).Items));

                // half of the pair deleted by the student: the pair is a changed thing; the other entry deleted: nothing to take back there
                var blocks = await rt.Schedule.ListRangeAsync("2027-03-01", "2027-03-31");
                await rt.Schedule.DeleteAsync(blocks.Single(b => b.Title == "ABC101 final exam").Id);
                await rt.Schedule.DeleteAsync(blocks.Single(b => b.Title == "Another day").Id);
                var half = rt.Gate.PreviewUndo(pair.Id);
                if (half is not { CanUndo: true, Undoes: 0, ChangedLater: [{ State: UndoItemState.Changed } changed] }) { Console.WriteLine("      half deleted: " + string.Join("; ", half.Items)); return false; }
                if (rt.Gate.Undo(pair.Id) is not { Ok: false, Undone: 0, Left: 1 } || rt.Gate.Get(pair.Id)?.UndoneAt is not null) problems.Add("with nothing ticked it did something");
                if (rt.Gate.Undo(pair.Id, [changed.Key]) is not { Ok: true, Undone: 1, Left: 0 } || (await rt.Tasks.ListAsync()).Count != 0) problems.Add("ticked, the task stayed");

                var gone = rt.Gate.ProposeSet("Gone", "made up", [AddBlock("2027-03-07", "09:00", "11:00", "Deleted by hand")]);
                rt.Gate.Approve(gone.Id);
                await rt.Schedule.DeleteAsync((await rt.Schedule.ListDayAsync("2027-03-07")).Single().Id);
                if (rt.Gate.PreviewUndo(gone.Id).CanUndo) problems.Add("nothing is left of it, yet it can be undone");

                var mixed = rt.Gate.ProposeSet("Mixed", "made up", [AddTask("With a summary", null),
                    new Change(BuiltinTools.TargetKbIndex, JsonSerializer.Serialize(new { source = "made up", text = "A made-up summary." }))]);
                if (!rt.Gate.Approve(mixed.Id).Ok || rt.Gate.PreviewUndo(mixed.Id).CanUndo || rt.Gate.Undo(mixed.Id).Ok) problems.Add("a set with a write that names no rows can be undone");

                var older = rt.Gate.ProposeSet("Older", "made up", [AddTask("From before", null)]);
                rt.Gate.Approve(older.Id);
                ExecSql(db, $"DELETE FROM proposal_writes WHERE proposal_id = '{older.Id}';");
                if (rt.Gate.PreviewUndo(older.Id).CanUndo || rt.Gate.Undo(older.Id).Ok || !(await rt.Tasks.ListAsync()).Any(t => t.Title == "From before")) problems.Add("a card confirmed before this version");

                // an edit form's dry run and a preview write nothing down
                var waiting = rt.Gate.ProposeSet("Waiting", "made up", [AddTask("Waiting", null)]);
                rt.Gate.Preview(waiting.Id);
                rt.Gate.Revise(waiting.Id, [AddTask("Waiting, corrected", null)]);
                if (Scalar(db, $"SELECT COUNT(*) FROM proposal_writes WHERE proposal_id = '{waiting.Id}';") != 0) problems.Add("a waiting card has written rows");
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("undo 4-3 (R7): reading the last twenty groups with eighty entries each, as the page does at every refresh, takes less than a second", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "undo-many-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                for (var g = 0; g < 21; g++)
                {
                    var day = new DateTime(2027, 1, 1).AddDays(g);
                    var set = rt.Gate.ProposeSet("Term " + g, "made up", Enumerable.Range(0, 80).Select(i => AddBlock(day.AddDays(i).ToString("yyyy-MM-dd"), "10:00", "11:00", $"ABC{g} week {i}")).ToList());
                    if (!rt.Gate.Approve(set.Id).Ok) return false;
                }

                rt.Gate.Confirmed(20).ToList().ForEach(p => rt.Gate.PreviewUndo(p.Id)); // once to warm up
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var read = rt.Gate.Confirmed(20).Select(p => rt.Gate.PreviewUndo(p.Id)).ToList();
                watch.Stop();
                Console.WriteLine($"      {read.Count} groups, {read.Sum(r => r.Items.Count)} entries: {watch.ElapsedMilliseconds} ms");
                return await Task.FromResult(read.Count == 20 && read.All(r => r is { CanUndo: true, Undoes: 80 }) && watch.ElapsedMilliseconds < 1000);
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("undo 4-3 (T100): a mail whose card was ignored, or confirmed and then undone, is said to be that when asked to add it again, in both languages; not that it holds no time, and not that it is on the calendar", async () =>
        {
            var problems = new List<string>();
            var clock = new DateTime(2026, 12, 16, 10, 0, 0);
            var model = new MailModel(new Dictionary<string, string> { ["最近的邮件说了什么"] = "summary", ["What do my recent emails say"] = "summary" });
            foreach (var (language, list, add, undoneWords, undoneAnswer, ignoredWords, ignoredAnswer) in new[]
                     {
                         ("zh-CN", "最近的邮件说了什么", "把第一封加进日历", "写进日历后又撤销了", "这封邮件里的安排加过，后来撤销了。", "已忽略", "这封邮件里的安排你忽略过。"),
                         ("en-US", "What do my recent emails say", "Add the first one to my calendar", "added to the calendar, then undone", "What this mail says was added once and then undone.", "ignored", "You ignored what this mail says before."),
                     })
            foreach (var undo in new[] { true, false })
            {
                var root = Path.Combine(AppContext.BaseDirectory, "undo-mail-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    PromptCatalog.ConfigureLanguage(language);
                    var rt = CogniCustosRuntime.Create(root);
                    rt.FrameClock = () => clock;
                    rt.AddModel(model);
                    var card = FillLedger(rt, new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.FromHours(8)));
                    if (undo) { rt.Gate.Approve(card.Id); if (!rt.Gate.Undo(card.Id).Ok) problems.Add("not undone"); }
                    else rt.Gate.Reject(card.Id);
                    var listed = (await rt.ChatReplyAsync(list)).Answer;
                    var added = (await rt.ChatReplyAsync(add)).Answer;
                    if (!listed.Contains(undo ? undoneWords : ignoredWords, StringComparison.Ordinal)) problems.Add($"{language}, undone {undo}: the list says {listed.Replace("\n", " / ")}");
                    if (!added.StartsWith(undo ? undoneAnswer : ignoredAnswer, StringComparison.Ordinal) || rt.Gate.Pending().Count != 0) problems.Add($"{language}, undone {undo}: {added}");
                }
                finally
                {
                    PromptCatalog.ConfigureLanguage("zh-CN");
                    SqliteConnection.ClearAllPools();
                    try { Directory.Delete(root, true); } catch { }
                }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("undo 4-3 (R6): portal cards. An added deadline undone: task and entry go, it is not asked again until the portal moves it, then the same card is back and can be undone again; a moved time and an archived one undone keep the old and are not asked again", async () =>
        {
            const string Html = "text/html; charset=utf-8";
            var problems = new List<string>();
            var now = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(8));
            using var server = new RoutedStubServer(new());
            void Portal(params (string Day, int Id, string Name)[] items)
            {
                server.Routes["/calendar/view.php?view=month"] = (200, Html, MonthPage(items.Select(i => (i.Day, "mod_assign", "due", $"/mod/assign/view.php?id={i.Id}", i.Name + " is due")).ToArray()), null);
                server.Routes["/course/view.php"] = (200, Html, CoursePage("ABC101", items.Select(i => ("assign", i.Id, i.Name, "Assignment")).ToArray()), null);
            }

            server.Routes["/my/"] = (200, Html, """<html><body><a href="/calendar/view.php?view=month">Calendar</a><a href="/course/view.php?id=5">ABC101</a></body></html>""", null);
            server.Routes["/calendar/view.php?view=upcoming"] = (200, Html, "<html><body><p>Nothing upcoming here.</p></body></html>", null);
            server.Routes["/mod/assign/view.php"] = (200, Html, "<html><body><table><tr><td>Submission status</td><td>No submissions have been made yet</td></tr></table></body></html>", null);
            Portal(("2026-12-09", 51, "Essay"), ("2026-12-10", 52, "Poster"));
            using var rig = new PortalRig("undo-portal");
            var portal = new PortalService(rig.Session, () => ["127.0.0.1"], rig.Runtime.Tasks, rig.Runtime.Schedule, rig.Gate,
                rig.Runtime.Knowledge, rig.FilesDir, rig.DbPath, rig.Runtime.Raw, throttle: PortalThrottle.None, clock: () => now);
            var seed = server.BaseIp + "/my/";
            async Task<string> Has(string name) => string.Join(",", (await rig.Runtime.Tasks.ListAsync()).Where(t => t.Title.Contains(name, StringComparison.Ordinal)).Select(t => t.Due))
                                                   + "|" + string.Join(",", (await rig.Runtime.Schedule.ListRangeAsync("2026-12-01", "2026-12-31")).Where(b => b.Title.Contains(name, StringComparison.Ordinal)).Select(b => b.Date));

            await portal.ScanAsync(seed);
            var cards = rig.Gate.Pending().Where(p => p.Tag == PortalProposals.Tag).ToList();
            var essay = cards.Single(c => c.Title.Contains("Essay", StringComparison.Ordinal));
            var poster = cards.Single(c => c.Title.Contains("Poster", StringComparison.Ordinal));
            portal.Confirm(essay.Id);
            portal.Confirm(poster.Id);
            if (rig.Gate.PreviewUndo(essay.Id) is not { Undoes: 1, Items: [{ HasTask: true, HasBlock: true }] }) problems.Add("the task and its all-day entry are not one thing: " + string.Join("; ", rig.Gate.PreviewUndo(essay.Id).Items));

            // added, then undone
            if (portal.Undo(essay.Id) is not { Ok: true, Undone: 1, Left: 0 } || await Has("Essay") != "|") problems.Add("the added one undone: " + await Has("Essay"));
            var again = await portal.ScanAsync(seed);
            if (again.Counts.Cards != 0 || again.Counts.Declined != 1) problems.Add($"read again: {again.Counts.Cards} cards, {again.Counts.Declined} declined");
            if (portal.SetAside() is not [{ CanPutBack: true } aside] || aside.ProposalId != essay.Id) problems.Add("it is not under what was not taken: " + portal.SetAside().Count);

            // the portal moves both: the undone one is the same card again; the other asks about its time
            Portal(("2026-12-11", 51, "Essay"), ("2026-12-12", 52, "Poster"));
            var moved = await portal.ScanAsync(seed);
            if (moved.Counts.NewDeadlines != 1 || rig.Gate.Get(essay.Id) is not { Status: ProposalStatus.Pending, UndoneAt: null }) problems.Add($"moved: {moved.Counts.NewDeadlines} new, the card is {rig.Gate.Get(essay.Id)?.Status}");
            if (!portal.Confirm(essay.Id).Ok || await Has("Essay") != "2026-12-11|2026-12-11" || !rig.Gate.PreviewUndo(essay.Id).CanUndo) problems.Add("confirmed again: " + await Has("Essay"));
            var retime = rig.Gate.Pending().Single(p => p.Tag == PortalProposals.Tag);
            portal.Confirm(retime.Id);
            if (await Has("Poster") != "2026-12-12|2026-12-12") problems.Add("the new time was not taken: " + await Has("Poster"));
            if (portal.Undo(retime.Id) is not { Ok: true, Undone: 1 } || await Has("Poster") != "2026-12-10|2026-12-10") problems.Add("the moved time undone: " + await Has("Poster"));
            var kept = await portal.ScanAsync(seed);
            if (kept.Counts.Cards != 0) problems.Add($"after the time was put back it asks again: {kept.Counts.Cards}");

            // the poster is gone from the portal: archived, then undone
            Portal(("2026-12-11", 51, "Essay"));
            var missing = await portal.ScanAsync(seed);
            var goneCard = rig.Gate.Pending().SingleOrDefault(p => p.Target == PortalProposals.TargetArchive);
            if (goneCard is null) problems.Add($"no card for the one that is gone ({missing.Counts.Gone})");
            else
            {
                portal.Confirm(goneCard.Id);
                if (await Has("Poster") != "|") problems.Add("not archived: " + await Has("Poster"));
                if (portal.Undo(goneCard.Id) is not { Ok: true, Undone: 1 } || await Has("Poster") != "2026-12-10|2026-12-10") problems.Add("the archived one undone: " + await Has("Poster"));
                var after = await portal.ScanAsync(seed);
                if (after.Counts.Cards != 0) problems.Add($"after it was put back it asks again: {after.Counts.Cards}");
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }
}
