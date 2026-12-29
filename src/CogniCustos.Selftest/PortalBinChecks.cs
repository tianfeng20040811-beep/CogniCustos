using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 03 (8.1, rows 15, 17, 18): not taken, the recycle bin, the 30-day question, deletion with consent.</summary>
internal static partial class Program
{
    private const string BinTitle = "Essay Qzv7";

    private static Dictionary<string, (int Status, string ContentType, string Body, string? Location)> BinPortal(string due) => new()
    {
        ["/p/my/"] = (200, "text/html; charset=utf-8", """<html><body><a href="/p/course/view.php?id=7">ABC101</a></body></html>""", null),
        ["/p/course/view.php"] = (200, "text/html; charset=utf-8", $"""
            <html><head><title>Course: ABC101 MADE-UP COURSE | elearn</title></head><body>
            <a href="/p/mod/assign/view.php?id=501" class="aalink"><span class="instancename">{BinTitle} <span class="accesshide">Assignment</span></span></a>
            </body></html>
            """, null),
        ["/p/mod/assign/view.php?id=501"] = (200, "text/html; charset=utf-8", $"""
            <html><body><h2>{BinTitle}</h2>
            <div class="activity-dates"><div><strong>Due:</strong> {due}</div></div>
            <table class="generaltable"><tr><th>Submission status</th><td>No submissions have been made yet</td></tr></table>
            </body></html>
            """, null),
    };

    private static async Task PortalBinChecksAsync()
    {
        var ahead = DateTime.Today.AddDays(20).ToString("dddd, d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 11:59 PM";

        async Task<bool> WithPortal(Func<CogniCustosRuntime, Func<Task<PortalScanOutcome>>, string, Task<bool>> body)
        {
            var root = Path.Combine(AppContext.BaseDirectory, "portalbin-" + Guid.NewGuid().ToString("N")[..6]);
            var rt = CogniCustosRuntime.Create(root);
            rt.WebSources.Allow("localhost");
            rt.Portal.Session.Replace([new PortalCookie("sid", "check", "localhost", "/", Secure: false)]);
            using var server = new RoutedStubServer(BinPortal(ahead));
            try
            {
                return await body(rt, () => rt.Portal.ScanAsync(server.Base + "/p/my/"), root);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        }

        string? CardId(CogniCustosRuntime rt) => rt.Gate.Pending().FirstOrDefault(p => p.Title.Contains(BinTitle, StringComparison.Ordinal))?.Id;

        await Check("portal-bin: not taken waits 7 days, then the bin; pages leave after 7 days unread and are not found; the question at 30 days", () => WithPortal(async (rt, read, _) =>
        {
            var first = await read();
            var id = CardId(rt);
            if (id is null) { Console.WriteLine($"      no card staged ({first.Problem})"); return false; }
            var declined = rt.Portal.Decline(id).Ok;
            var now = DateTimeOffset.Now;
            var setAside = rt.Portal.SetAside().Count;
            var day6 = rt.Portal.Sweep(now.AddDays(6));
            var stillSetAside = rt.Portal.SetAside().Count;
            var portalRaw = rt.Raw.List(100).Count(a => a.Kind == "portal");
            var day7 = rt.Portal.Sweep(now.AddDays(7));
            var bin = rt.Portal.Bin();
            var hiddenRaw = rt.Raw.List(100).Count(a => a.Kind == "portal");
            var found = rt.Raw.SearchSummaries(BinTitle).Count;
            var day30 = rt.Portal.Sweep(now.AddDays(37));
            rt.Portal.BinAnswered(now.AddDays(37));
            var answered = rt.Portal.Sweep(now.AddDays(37).AddHours(2));
            var again = rt.Portal.Sweep(now.AddDays(67));
            Console.WriteLine($"      declined {declined}, set aside {setAside}→{stillSetAside} (day 6), bin {bin.Count} (cards {bin.Count(b => !b.IsPages)}, page groups {bin.Count(b => b.IsPages)}), portal raw {portalRaw}→{hiddenRaw}, search {found}, ask day 37 {day30.AskDue}, after answer {answered.AskDue}, day 67 {again.AskDue}");
            return declined && setAside == 1 && stillSetAside == 1 && !day6.AskDue && rt.Portal.SetAside().Count == 0
                   && bin.Count(b => !b.IsPages) == 1 && bin.Count(b => b.IsPages) == 1 && portalRaw > 0 && hiddenRaw == 0 && found == 0
                   && !day7.AskDue && day30.AskDue && !answered.AskDue && again.AskDue;
        }));

        await Check("portal-bin: put back makes the same card wait again; a read finds the page again and takes it out of the bin", () => WithPortal(async (rt, read, _) =>
        {
            await read();
            var id = CardId(rt);
            if (id is null) return false;
            rt.Portal.Decline(id);
            var back = rt.Portal.PutBack(id);
            var waiting = CardId(rt) == id && rt.Portal.SetAside().Count == 0;
            rt.Portal.Decline(id);
            rt.Portal.Sweep(DateTimeOffset.Now.AddDays(7));
            var fromBin = rt.Portal.PutBack(id).Ok && CardId(rt) == id;
            var pagesBinned = rt.Portal.Bin().Count(b => b.IsPages);
            var second = await read();   // the same content again: the pages leave the bin
            var pagesAfter = rt.Portal.Bin().Count(b => b.IsPages);
            Console.WriteLine($"      put back {back.Ok}, waiting {waiting}, from the bin {fromBin}, page groups {pagesBinned}→{pagesAfter}, second read cards {second.Cards}");
            return back.Ok && waiting && fromBin && pagesBinned == 1 && pagesAfter == 0;
        }));

        await Check("4-4 notice: a portal card put back after the portal gave another time shows that time, writes it and says so; one with the same time says nothing", () => WithPortal(async (rt, read, _) =>
        {
            await read();
            var id = CardId(rt);
            if (id is null) return false;
            rt.Portal.Decline(id);
            rt.Portal.PutBack(id);
            var same = rt.Portal.Log!.Cards([id]).GetValueOrDefault(id);
            rt.Portal.Decline(id);
            // the page has the same day with an hour now: no new card, but the row knows it
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={((SqliteTaskStore)rt.Tasks).DbPath}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE portal_events SET due_time = '17:00' WHERE id = (SELECT event_id FROM portal_cards WHERE proposal_id = $p);";
                cmd.Parameters.AddWithValue("$p", id);
                if (cmd.ExecuteNonQuery() != 1) return false;
            }

            var back = rt.Portal.PutBack(id);
            var facts = rt.Portal.Log.Cards([id]).GetValueOrDefault(id);
            var card = rt.Gate.Get(id)!;
            var ok = rt.Gate.Approve(id).Ok;
            var due = (await rt.Tasks.ListAsync()).FirstOrDefault()?.Due;
            Console.WriteLine($"      the same: {same?.Note}, moved: {facts?.Note} {facts?.Due} {facts?.DueTime}, stored {due}");
            return back.Ok && ok && same is { Note: PortalFlowNote.None } && facts is { Note: PortalFlowNote.NewWhenPutBack, DueTime: "17:00" } && due == facts.Due + " 17:00";
        }));

        await Check("portal-bin: purge deletes the chosen entries for good: database, proposals.json and raw text no longer hold the title; one record line", () => WithPortal(async (rt, read, root) =>
        {
            await read();
            var id = CardId(rt);
            if (id is null) return false;
            rt.Portal.Decline(id);
            rt.Portal.Sweep(DateTimeOffset.Now.AddDays(7));
            var ids = rt.Portal.Bin().Select(b => b.Id).ToList();
            var purged = rt.Portal.Purge(ids);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            var hits = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith("-journal", StringComparison.Ordinal))
                .Count(f => Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains(BinTitle, StringComparison.Ordinal));
            var clearRows = rt.Portal.Log?.Recent(20).Count(r => r.Action == "clear") ?? 0;
            var again = await read();   // the decision is kept: the same item is not asked again
            Console.WriteLine($"      purged {purged.Ok} ({purged.Items}), files holding the title {hits}, clear rows {clearRows}, bin {rt.Portal.Bin().Count}, next read new deadlines {again.Counts.NewDeadlines}");
            return purged.Ok && purged.Items == ids.Count && hits == 0 && clearRows == 1 && rt.Portal.Bin().Count == 0 && again.Counts.NewDeadlines == 0;
        }));

        await Check("portal-bin: clearing what was read removes waiting, not taken, the bin and pages; the next read asks again", () => WithPortal(async (rt, read, _) =>
        {
            await read();
            var before = rt.Portal.Stored();
            var cleared = rt.Portal.ClearContent();
            var after = rt.Portal.Stored();
            var gone = CardId(rt) is null;
            var again = await read();
            Console.WriteLine($"      before {before}, cleared {cleared.Ok} ({cleared.Items}), after {after}, waiting gone {gone}, next read new deadlines {again.Counts.NewDeadlines}");
            return before.Waiting == 1 && before.Pages > 0 && cleared.Ok && after == new PortalStoredCounts(0, 0, 0, 0) && gone && again.Counts.NewDeadlines == 1;
        }));
    }
}
