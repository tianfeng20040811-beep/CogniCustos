using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Post-course stage 3 (design 47). One group, one line in <c>Program.cs</c>.</summary>
internal static partial class Program
{
    private static async Task Stage3ChecksAsync()
    {
        await NoteVersionChecksAsync();
    }

    private static string Stage3Folder(string name) => Path.Combine(AppContext.BaseDirectory, "s3-" + name + "-" + Guid.NewGuid().ToString("N")[..6]);

    private static void Stage3Drop(string folder)
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
    }

    /// <summary>Design 47, 3-5: the versions of the AI notes and of the guidance.</summary>
    private static async Task NoteVersionChecksAsync()
    {
        await Check("notes 3-5 R5, R3: 21 saves keep 20 versions; using an old one again adds one with its words, the others stay", async () =>
        {
            var folder = Stage3Folder("keep");
            try
            {
                var store = new SandboxStore(folder, Path.Combine(folder, "cc.db"));
                for (var i = 1; i <= 21; i++) await store.WriteSectionAsync("brief", $"brief version {i}");
                var kept = store.Versions("brief");
                var third = kept[^3]; // the third oldest kept: version 4
                var used = await store.RestoreAsync("brief", third.Id);
                var after = store.Versions("brief");
                var again = await store.RestoreAsync("brief", after[0].Id); // the version in use: nothing to do
                var same = await store.RestoreAsync("brief", third.Id); // the same words as the version in use: nothing to do
                Console.WriteLine($"      kept {kept.Count} ({kept[0].Text} … {kept[^1].Text}); used {third.Text}: {used}, now {after.Count}, "
                                  + $"newest {after[0].Text} by the student {after[0].ByStudent}, twice {after.Count(v => v.Text == third.Text)}; "
                                  + $"in use again {again}, same words {same}");
                return kept.Count == 20 && kept[0].Text == "brief version 21" && kept[^1].Text == "brief version 2" && kept[0].Current
                       && used && after.Count == 20 && after[0].Text == third.Text && after[0].ByStudent && after[0].Current && after[0].LastOwn
                       && after.Count(v => v.Text == third.Text) == 2 && after.All(v => v.Text != "brief version 2")
                       && store.Latest("brief")!.Text == third.Text && !again && !same && store.Versions("brief").Count == 20;
            }
            finally { Stage3Drop(folder); }
        });

        await Check("notes 3-5 R4, R6, R7: the version in use and the student's last own save stay; a deleted AI version leaves digests only, "
                    + "its words are gone from the file, and the student's lines are still told from the AI's", async () =>
        {
            var folder = Stage3Folder("delete");
            try
            {
                var db = Path.Combine(folder, "cc.db");
                var store = new SandboxStore(folder, db);
                await store.WriteSectionAsync("notes", "AI line one\nZEBRA-17 only in the first AI version");
                await store.EditSectionAsync("notes", "AI line one\nmy own line");
                await store.WriteSectionAsync("notes", "AI line three");
                var mineBefore = store.StudentLines("notes");
                var versions = store.Versions("notes"); // newest first: AI three, the student's, AI one
                var current = store.DeleteVersion("notes", versions[0].Id);
                var lastOwn = store.DeleteVersion("notes", versions[1].Id);
                var deleted = store.DeleteVersion("notes", versions[2].Id);
                var gone = store.DeleteVersion("notes", versions[2].Id);
                var mineAfter = store.StudentLines("notes");

                // the AI's words in the student's next save are still the AI's: the save stays unchecked, like before
                await store.EditSectionAsync("notes", "AI line one\nmy newer line");
                var mineNewer = store.StudentLines("notes");
                var stillUnchecked = store.Latest("notes")!.Status == "unverified";

                string kept;
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT group_concat(text, '|') FROM sandbox_entries WHERE section = 'ai-lines' AND source_ref = 'notes';";
                    kept = cmd.ExecuteScalar() as string ?? string.Empty;
                }

                SqliteConnection.ClearAllPools();
                var bytes = await File.ReadAllBytesAsync(db);
                var inFile = System.Text.Encoding.UTF8.GetString(bytes).Contains("ZEBRA-17", StringComparison.Ordinal);
                var digestsOnly = kept.Length > 0 && !kept.Contains("AI line", StringComparison.Ordinal) && !kept.Contains("ZEBRA", StringComparison.Ordinal)
                                  && kept.Split('\n', '|').All(row => row.Split(' ') is [var id, var digest] && int.TryParse(id, out _) && digest.Length == 16);
                Console.WriteLine($"      mine {string.Join("/", mineBefore)} → {string.Join("/", mineAfter)} → {string.Join("/", mineNewer)} (unchecked {stillUnchecked}); "
                                  + $"delete: in use {current}, last own {lastOwn}, AI {deleted}, again {gone}; digests only {digestsOnly}; words left in the file {inFile}");
                return mineBefore.SequenceEqual(["my own line"]) && mineAfter.SequenceEqual(["my own line"]) && mineNewer.SequenceEqual(["my newer line"])
                       && stillUnchecked && current == SandboxVersionDelete.Current && lastOwn == SandboxVersionDelete.LastOwn
                       && deleted == SandboxVersionDelete.Deleted && gone == SandboxVersionDelete.Missing && digestsOnly && !inFile
                       && store.Versions("notes").Count == 3;
            }
            finally { Stage3Drop(folder); }
        });

        await Check("notes 3-5 R5: at start-up a section with more than 20 versions keeps 20, and an old own save still counts as the student's", async () =>
        {
            var folder = Stage3Folder("start");
            try
            {
                var db = Path.Combine(folder, "cc.db");
                var store = new SandboxStore(folder, db);
                await store.EditSectionAsync("output", "my outline\nAI heading");
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString()))
                {
                    // as an older program left them: every AI write kept, never pruned
                    conn.Open();
                    for (var i = 1; i <= 29; i++)
                    {
                        using var cmd = conn.CreateCommand();
                        cmd.CommandText = """
                            INSERT INTO sandbox_entries(section, kind, text, created_at, source_ref, status, visibility)
                            VALUES ('output', 'section', $t, $c, NULL, 'unverified', 'S');
                            """;
                        cmd.Parameters.AddWithValue("$t", $"AI heading\nAI draft {i}");
                        cmd.Parameters.AddWithValue("$c", DateTimeOffset.Now.AddMinutes(i).ToString("O"));
                        cmd.ExecuteNonQuery();
                    }
                }

                var before = store.Versions("output").Count;
                var removed = store.PruneVersions();
                var after = store.Versions("output");
                var counts = store.VersionCounts();
                var again = store.PruneVersions();
                Console.WriteLine($"      {before} versions, {removed} removed, {after.Count} left (in use {after[0].Text.Split('\n')[^1]}, "
                                  + $"own kept {after.Any(v => v.LastOwn && v.ByStudent)}), mine {string.Join("/", store.StudentLines("output"))}; second run {again}");
                return before == 30 && removed == 10 && after.Count == 20 && after[0].Text.EndsWith("AI draft 29", StringComparison.Ordinal)
                       && after[^1].LastOwn && after[^1].ByStudent && store.StudentLines("output").SequenceEqual(["my outline", "AI heading"])
                       && counts.TryGetValue("output", out var n) && n == 20 && !counts.ContainsKey("brief") && again == 0;
            }
            finally { Stage3Drop(folder); }
        });

        await Check("notes 3-5 R1, R3, R4: the guidance has versions too; an old one used again is saved as new, the one in use cannot go", async () =>
        {
            var folder = Stage3Folder("guidance");
            try
            {
                var store = new SandboxStore(folder, Path.Combine(folder, "cc.db"));
                await store.SetGuidanceAsync("no revision on Friday afternoons");
                await store.SetGuidanceAsync("short answers");
                await store.SetGuidanceAsync("");
                var versions = store.Versions(SandboxStore.GuidanceSection);
                var inUse = store.DeleteVersion(SandboxStore.GuidanceSection, versions[0].Id);
                var used = await store.RestoreAsync(SandboxStore.GuidanceSection, versions[2].Id);
                var middle = store.DeleteVersion(SandboxStore.GuidanceSection, versions[1].Id);
                var after = store.Versions(SandboxStore.GuidanceSection);
                var proposals = false;
                try { store.Versions("proposals"); }
                catch (ArgumentException) { proposals = true; }
                Console.WriteLine($"      {versions.Count} versions; delete in use {inUse}; used the first {used} → \"{store.Latest(SandboxStore.GuidanceSection)?.Text}\"; "
                                  + $"middle {middle}; now {after.Count}; the proposals have no history {proposals}");
                return versions.Count == 3 && versions[0].Text == "" && inUse == SandboxVersionDelete.Current && used
                       && store.Latest(SandboxStore.GuidanceSection)?.Text == "no revision on Friday afternoons"
                       && middle == SandboxVersionDelete.Deleted && after.Count == 3 && after[0].Current && after[0].ByStudent && proposals;
            }
            finally { Stage3Drop(folder); }
        });

        await Check("notes 3-5 R6: the kept digests are not search results, and the AI notes still are", async () =>
        {
            var folder = Stage3Folder("search");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var store = (SandboxStore)rt.Sandbox;
                await store.WriteSectionAsync("brief", "Kangaroo week plan");
                await store.WriteSectionAsync("brief", "Kangaroo exam week");
                var old = store.Versions("brief")[1];
                var deleted = store.DeleteVersion("brief", old.Id);
                var digest = SandboxStore.Digest("Kangaroo week plan");
                var byDigest = await rt.Search.SearchAsync(digest);
                var byWord = await rt.Search.SearchAsync("kangaroo");
                Console.WriteLine($"      deleted {deleted}; search for a kept digest {byDigest.Count}, for the brief's word {byWord.Count}");
                return deleted == SandboxVersionDelete.Deleted && byDigest.Count == 0 && byWord.Count == 1 && byWord[0].Title.Contains("exam week");
            }
            finally { Stage3Drop(folder); }
        });

        await Check("notes 3-5 guide (53 #2): history questions not copied from its asks find the history topic first; the AI notes topic keeps its own questions", async () =>
        {
            if (RepoRoot() is not { } repo) return true; // outside a repository: nothing to read
            var docs = new SelfDocs(repo);
            await docs.IndexAsync();
            string? First(string ask) => docs.NearestTopics(ask, 3).FirstOrDefault()?.Topic.Id;
            var history = new[] { "我把笔记改坏了，能退回昨天那一版吗", "给助手的指导以前写的那版还能找到吗", "can I go back to yesterday's version of my notes",
                                  "I changed my guidance by mistake, how do I get the old one back" };
            var notes = new[] { "AI 笔记在哪里看", "where do I see what the AI wrote" };
            // evaluation C25 (12-24): the 笔记本 one buys is a computer
            var moving = new[] { "换了新笔记本，之前的东西怎么弄过去", "买了台新笔记本电脑，以前的数据怎么搬过去", "I got a new laptop, how do I move my data to it" };
            var wrong = moving.Where(a => First(a) != "move-computer").Select(a => $"{a} -> {First(a)}").Concat(history.Where(a => First(a) != "ai-notes-history").Select(a => $"{a} -> {First(a)}"))
                .Concat(notes.Where(a => First(a) != "ai-notes").Select(a => $"{a} -> {First(a)}")).ToList();
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0;
        });
    }
}
