using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Global search (三层规划 十.2): the student's own things, local database only.</summary>
internal static partial class Program
{
    private static async Task SearchChecksAsync()
    {
        await Check("search: every kind is found, words all must appear, case does not matter, % _ ' are literal, raw text is not searched", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "search-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                await rt.Tasks.AddAsync("SDLC report draft", "2026-12-20");
                await rt.Tasks.AddAsync("100% done_check it's fine", null);
                var tasks = await rt.Tasks.ListAsync();
                await rt.Schedule.AddAsync("2026-12-10", "14:00", "16:00", "SDLC group meeting", null);
                rt.Gate.ProposeSet("SDLC quiz moved", "portal · quiz 2", [new Change(PlannerTools.TargetScheduleAdd,
                    "{\"date\":\"2026-12-11\",\"start\":\"10:00\",\"end\":\"11:00\",\"title\":\"x\"}")]);
                await rt.Sandbox.WriteSectionAsync("notes", "Remember the SDLC waterfall diagram");
                rt.Raw.Put("email", "inbox", "SDLC raw body words", "SDLC secret mail only");

                var hits = await rt.Search.SearchAsync("sdlc");
                var kinds = hits.Select(h => h.Kind).Distinct().ToList();
                var both = await rt.Search.SearchAsync("SDLC report");
                var neither = await rt.Search.SearchAsync("SDLC zebra");
                var percent = await rt.Search.SearchAsync("100%");
                var under = await rt.Search.SearchAsync("e_c");
                var quote = await rt.Search.SearchAsync("it's");
                var wild = await rt.Search.SearchAsync("%%");
                var raw = hits.Any(h => h.Title.Contains("secret") || h.Detail.Contains("raw words"));
                Console.WriteLine($"      kinds: {string.Join(",", kinds)}; both words {both.Count}; zebra {neither.Count}; 100% {percent.Count}; e_c {under.Count}; it's {quote.Count}; %% {wild.Count}; raw shown {raw}");
                return kinds.Contains(SearchKind.Task) && kinds.Contains(SearchKind.Calendar) && kinds.Contains(SearchKind.Pending) && kinds.Contains(SearchKind.Notes)
                    && both.Count == 1 && neither.Count == 0 && percent.Count == 1 && under.Count == 1 && quote.Count == 1 && wild.Count == 0 && !raw
                    && tasks.Count == 2;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("search: AI notes offer what the page shows (a section's newest version, not older ones); a request names its group (design 46, 2-2)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "search-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var store = (SandboxStore)rt.Sandbox;
                await rt.Sandbox.WriteSectionAsync("notes", "Kanban alpha board");
                await rt.Sandbox.WriteSectionAsync("notes", "Kanban beta board");
                store.RecordRequest(new RequestTrace("What is a kanban gamma card?", "local:test", [], [], "A gamma card is one piece of work."));
                var old = (await rt.Search.SearchAsync("alpha")).Where(h => h.Kind == SearchKind.Notes).ToList();
                var now = (await rt.Search.SearchAsync("beta")).Where(h => h.Kind == SearchKind.Notes).ToList();
                var asked = (await rt.Search.SearchAsync("gamma")).Where(h => h.Kind == SearchKind.Notes).ToList();
                var group = store.Requests().Single().Group;
                Console.WriteLine($"      old version {old.Count}; newest {now.Count} ref {now.FirstOrDefault()?.Ref}; request {asked.Count} refs {string.Join(",", asked.Select(h => h.Ref).Distinct())} group {group}");
                return old.Count == 0 && now.Count == 1 && now[0].Ref == "notes" && now[0].Detail == "notes"
                    && group.Length > 0 && asked.Count == 2 && asked.All(h => h.Ref == "requests:" + group && h.Detail == "requests");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("search: recent terms are kept on open, repeats move up, at most 8, flagged terms are not kept, one or all can be removed", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "search-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var t0 = new DateTime(2026, 12, 6, 10, 0, 0);
                for (var i = 0; i < 10; i++) rt.Search.Remember("term" + i, t0.AddMinutes(i));
                rt.Search.Remember("term3", t0.AddMinutes(20));
                var kept = rt.Search.Recent();
                var flagged = rt.Search.Remember("password: hunter2abc", t0.AddMinutes(30));
                var tooShort = rt.Search.Remember("a", t0.AddMinutes(31));
                rt.Search.Forget("term9");
                var afterOne = rt.Search.Recent();
                rt.Search.Forget(null);
                var afterAll = rt.Search.Recent();
                Console.WriteLine($"      kept {kept.Count}: {string.Join(",", kept)}; flagged kept {flagged}; 'a' kept {tooShort}; after one {afterOne.Count}; after all {afterAll.Count}");
                return Task.FromResult(kept.Count == 8 && kept[0] == "term3" && !kept.Contains("term0") && !flagged && !tooShort
                    && afterOne.Count == 7 && !afterOne.Contains("term9") && afterAll.Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
