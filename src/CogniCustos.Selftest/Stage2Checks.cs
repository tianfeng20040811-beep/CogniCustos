using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Post-course stage 2 (design 46: 2-1, 2-3, 2-4; design 43; design 55). One group, one line in <c>Program.cs</c>.</summary>
internal static partial class Program
{
    private static async Task Stage2ChecksAsync()
    {
        await Stage2ReimportChecksAsync();
    }

    private static string Stage2Folder(string name) => Path.Combine(AppContext.BaseDirectory, "s2-" + name + "-" + Guid.NewGuid().ToString("N")[..6]);

    private static void Stage2Drop(string folder)
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
    }

    /// <summary>Design 46, 2-3: materials whose file changed after import.</summary>
    private static async Task Stage2ReimportChecksAsync()
    {
        await Check("kb 2-3 R1: a material keeps its file's size and SHA-256; an older row learns them once; v20 files upgrade", () =>
        {
            var folder = Stage2Folder("stamp");
            try
            {
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, "Lecture 2.txt");
                File.WriteAllText(file, "Page one about use cases.\fPage two about actors.");
                var rt = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
                var kb = rt.KnowledgeStore!;
                var problems = new List<string>();

                var stamp = KnowledgeFiles.Stamp(file);
                if (stamp is not { } s || s.Bytes != new FileInfo(file).Length || s.Sha256 != ReaderMarksStore.Hash(file) || s.Sha256.Length != 64)
                    problems.Add($"stamp {stamp}");
                var stamped = kb.Import(new MaterialImport("Lecture 2.txt", "material", file, ["Page one about use cases.", "Page two about actors."])
                    { Bytes = stamp?.Bytes, Sha256 = stamp?.Sha256 });
                var read = kb.Document(stamped.Id);
                if (read?.Bytes != stamp?.Bytes || read?.Sha256 != stamp?.Sha256) problems.Add($"stored {read?.Bytes} {read?.Sha256}");
                if (kb.SetFileStamp(stamped.Id, 1, new string('0', 64))) problems.Add("a stamp taken at import was replaced");

                var old = kb.Import(new MaterialImport("Old notes.txt", "material", Path.Combine(folder, "Old notes.txt"), ["Older text."]));
                if (kb.Document(old.Id) is not { Bytes: null, Sha256: null }) problems.Add("a row without a file stamp got one");
                if (!kb.SetFileStamp(old.Id, 11, new string('a', 64))) problems.Add("the first stamp of an older row was refused");
                if (kb.SetFileStamp(old.Id, 12, new string('b', 64)) || kb.Document(old.Id) is not { Bytes: 11 }) problems.Add("an older row was stamped twice");
                if (KnowledgeFiles.Stamp(Path.Combine(folder, "missing.pdf")) is not null) problems.Add("a missing file has a stamp");

                // a file from before stage 2: the columns come back empty, the rows stay
                var db = Path.Combine(rt.Root, "state", "cognicustos.db");
                SqliteConnection.ClearAllPools();
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = """
                        INSERT INTO review_items(path, doc_title, page, question, key_point, key_point_kind, created_at)
                        VALUES ('C:\made-up\old.pdf', 'old', 3, 'q', 'kp', 'model', '2026-12-01T00:00:00Z');
                        ALTER TABLE kb_documents DROP COLUMN bytes; ALTER TABLE kb_documents DROP COLUMN sha256;
                        ALTER TABLE review_items DROP COLUMN was_page; ALTER TABLE review_items DROP COLUMN not_found;
                        PRAGMA user_version = 20;
                        """;
                    cmd.ExecuteNonQuery();
                }
                SqliteConnection.ClearAllPools();
                var again = CogniCustosRuntime.Create(Path.Combine(folder, "home")).KnowledgeStore!;
                // the older review point is copied into the knowledge base when the store opens: count the materials
                var docs = again.Documents().Where(d => d.Kind != "review").ToList();
                if (docs.Count != 2 || docs.Any(d => d.Bytes is not null || d.Sha256 is not null)) problems.Add($"after the upgrade: {docs.Count} rows, stamps {string.Join(",", docs.Select(d => d.Bytes))}");
                if (!again.SetFileStamp(stamped.Id, 5, new string('c', 64))) problems.Add("an upgraded row could not learn its stamp");
                var oldPoint = CogniCustosRuntime.Create(Path.Combine(folder, "home")).Study.ReviewItems().SingleOrDefault();
                if (oldPoint is not { Page: 3, WasPage: null, NotFound: false }) problems.Add($"an older review point after the upgrade: {oldPoint}");

                Console.WriteLine("      " + (problems.Count == 0 ? $"stamp {stamp?.Bytes} B, {stamp?.Sha256[..8]}…; older row stamped once; v20 upgraded (review points too)" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R2: a file is read only when its time or size moved; only another SHA-256 is a change; older rows learn it once", () =>
        {
            var folder = Stage2Folder("look");
            try
            {
                Directory.CreateDirectory(folder);
                var kb = CogniCustosRuntime.Create(Path.Combine(folder, "home")).KnowledgeStore!;
                var before = DateTime.UtcNow.AddMinutes(-5);
                string Write(string name, string text)
                {
                    var path = Path.Combine(folder, name);
                    File.WriteAllText(path, text);
                    File.SetLastWriteTimeUtc(path, before);
                    return path;
                }

                KnowledgeDocument Stamped(string path)
                {
                    var stamp = KnowledgeFiles.Stamp(path);
                    return kb.Import(new MaterialImport(Path.GetFileName(path), "material", path, [File.ReadAllText(path)])
                        { Bytes = stamp?.Bytes, Sha256 = stamp?.Sha256 });
                }

                var results = new List<string>();
                void Expect(string what, bool actual, bool expected)
                {
                    if (actual != expected) results.Add($"{what}: {(actual ? "changed" : "same")}");
                }

                // same time, same size: not read, so different bytes of the same length are not noticed (the design's trade)
                var a = Write("a.txt", "Use cases describe goals.");
                var docA = Stamped(a);
                File.WriteAllText(a, "Use cases describe GOALS.");
                File.SetLastWriteTimeUtc(a, before);
                Expect("same time and size", KnowledgeFiles.Changed(docA, a, kb), false);

                // saved again later with the same bytes: read, same SHA-256, not a change
                var b = Write("b.txt", "Actors are outside the system.");
                var docB = Stamped(b);
                File.WriteAllText(b, "Actors are outside the system.");
                File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddMinutes(1));
                Expect("saved again, same bytes", KnowledgeFiles.Changed(docB, b, kb), false);

                // later and different: a change
                File.WriteAllText(b, "Actors are inside the system.");
                File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddMinutes(2));
                Expect("later and different", KnowledgeFiles.Changed(docB, b, kb), true);

                // an older time but another size (an older copy put back): read, a change
                var c = Write("c.txt", "Include always runs.");
                var docC = Stamped(c);
                File.WriteAllText(c, "Include always runs; extend only sometimes.");
                File.SetLastWriteTimeUtc(c, before.AddMinutes(-10));
                Expect("older time, other size", KnowledgeFiles.Changed(docC, c, kb), true);

                // an older row whose file is not later: learns the stamp, not a change; then a real change is seen
                var d = Write("d.txt", "Old notes.");
                var docD = kb.Import(new MaterialImport("d.txt", "material", d, ["Old notes."]));
                Expect("older row, file untouched", KnowledgeFiles.Changed(docD, d, kb), false);
                var learnt = kb.Document(docD.Id);
                if (learnt?.Sha256 != ReaderMarksStore.Hash(d)) results.Add("the older row did not learn its stamp");
                File.WriteAllText(d, "Old notes, edited.");
                File.SetLastWriteTimeUtc(d, DateTime.UtcNow.AddMinutes(3));
                Expect("older row after its stamp, edited", KnowledgeFiles.Changed(learnt!, d, kb), true);

                // an older row whose file was saved after the import: nothing to compare with, so a change, and no stamp learnt
                var e = Write("e.txt", "Notes.");
                var docE = kb.Import(new MaterialImport("e.txt", "material", e, ["Notes."]));
                File.SetLastWriteTimeUtc(e, DateTime.UtcNow.AddMinutes(4));
                Expect("older row saved after import", KnowledgeFiles.Changed(docE, e, kb), true);
                if (kb.Document(docE.Id)?.Sha256 is not null) results.Add("a stamp was learnt from a file saved after the import");

                Console.WriteLine("      " + (results.Count == 0 ? "7 cases as R1, R2 say" : string.Join("; ", results)));
                return Task.FromResult(results.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R3: importing the same file again swaps everything in one transaction; a failure halfway keeps the old one", async () =>
        {
            var folder = Stage2Folder("swap");
            try
            {
                Directory.CreateDirectory(folder);
                var rt = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
                var kb = rt.KnowledgeStore!;
                var file = Path.Combine(folder, "Week 4.pdf");
                var problems = new List<string>();
                void Sql(string text)
                {
                    using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(rt.Root, "state", "cognicustos.db") }.ToString());
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = text;
                    cmd.ExecuteNonQuery();
                }

                long Count(string sql)
                {
                    using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(rt.Root, "state", "cognicustos.db") }.ToString());
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = sql;
                    return Convert.ToInt64(cmd.ExecuteScalar());
                }

                async Task<bool> Finds(string word) => (await kb.SearchAsync(word, 3)).Any(h => h.Text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true);

                var first = kb.Import(new MaterialImport("Week 4.pdf", "textbook", file, ["Actors stand outside the system.", "Use cases give goals."],
                    SourceRef: "https://portal.example/week4.pdf"));
                Sql($"INSERT INTO kb_vectors(passage_id, model, dim, vector, created_at) SELECT id, 'test', 1, x'00', '2026-12-17' FROM kb_passages WHERE doc_id = {first.Id};");

                // a failure after the old rows are gone, inside the transaction: everything old stays
                Sql("CREATE TRIGGER s2_fail BEFORE INSERT ON kb_passages WHEN NEW.text LIKE '%BOOM%' BEGIN SELECT RAISE(ABORT, 'boom'); END;");
                try
                {
                    kb.Import(new MaterialImport("Week 4.pdf", "material", file, ["Classes group objects.", "BOOM"]));
                    problems.Add("the failing import did not fail");
                }
                catch (SqliteException) { }
                Sql("DROP TRIGGER s2_fail;");
                var kept = kb.Documents();
                if (kept.Count != 1 || kept[0].Id != first.Id || kept[0].Passages != 2) problems.Add($"after the failure: {kept.Count} rows, id {kept.FirstOrDefault()?.Id}");
                if (!await Finds("Actors") || await Finds("Classes")) problems.Add("after the failure the old text is not what search finds");
                if (Count($"SELECT COUNT(*) FROM kb_vectors WHERE passage_id IN (SELECT id FROM kb_passages WHERE doc_id = {first.Id});") != 2)
                    problems.Add("the old vectors did not stay");

                // the import that works: new text in, old text, search rows and vectors out; where it came from and the kind stay
                var again = kb.Import(new MaterialImport("Week 4.pdf", "material", file, ["Classes group objects.", "Objects hold state."]));
                var now = kb.Documents();
                if (now.Count != 1 || now[0].Id != again.Id) problems.Add($"after the import: {now.Count} rows");
                if (!await Finds("Classes") || await Finds("Actors")) problems.Add("after the import search still finds the old text or not the new one");
                if (Count("SELECT COUNT(*) FROM kb_vectors;") != 0) problems.Add("old vectors are left");
                if (Count("SELECT COUNT(*) FROM kb_search;") != 2) problems.Add($"search rows: {Count("SELECT COUNT(*) FROM kb_search;")}");
                if (now[0] is not { Kind: "textbook", SourceRef: "https://portal.example/week4.pdf" }) problems.Add($"kind {now[0].Kind}, source {now[0].SourceRef}");

                Console.WriteLine("      " + (problems.Count == 0 ? "failure halfway kept the old rows; the swap left 2 new passages, 0 vectors, kind and source kept" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R4: review points follow the new version: same page stays, another page moves and keeps the old one, gone is marked", async () =>
        {
            var folder = Stage2Folder("review");
            try
            {
                Directory.CreateDirectory(folder);
                var rt = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
                var kb = rt.KnowledgeStore!;
                var file = Path.Combine(folder, "Lecture 5.pdf");
                string[] v1 =
                [
                    "Use case diagrams show actors and use cases.", "Actors stand outside the system boundary.",
                    "Include always runs the other use case.", "Extend adds behaviour only under a condition.",
                    "Generalisation lets a child use case share behaviour.", "Summary of the week.",
                ];
                kb.Import(new MaterialImport("Lecture 5.pdf", "material", file, v1));
                ReviewItemRecord Add(int page, string excerpt) =>
                    rt.Study.ReviewAdd(file, "Lecture 5", page, $"question {page}", $"point {page}", KeyPointKinds.Model, excerpt, $"answer {page}");
                var same = Add(2, "Actors stand outside");
                var moves = Add(3, "Include  always runs");          // spaces and case differ: Normalize makes them one
                var gone = Add(4, "Extend adds behaviour");
                var bare = Add(5, "");
                var problems = new List<string>();

                // version 2: a page put in before page 3, page 4 rewritten
                string[] v2 = [v1[0], v1[1], "A new page about system boundaries.", v1[2], "Extension points name where it may happen.", v1[4], v1[5]];
                kb.Import(new MaterialImport("Lecture 5.pdf", "material", file, v2));
                var (moved, missing) = rt.Study.ReviewFollowNewVersion(file, v2);
                ReviewItemRecord Now(ReviewItemRecord r) => rt.Study.ReviewItem(r.Id)!;
                if ((moved, missing) != (1, 1)) problems.Add($"counts {moved}, {missing}");
                if (Now(same) is not { Page: 2, WasPage: null, NotFound: false }) problems.Add($"same page: {Now(same)}");
                if (Now(moves) is not { Page: 4, WasPage: 3, NotFound: false }) problems.Add($"moved: {Now(moves)}");
                if (Now(gone) is not { Page: 4, WasPage: null, NotFound: true }) problems.Add($"gone: {Now(gone)}");
                if (Now(bare) is not { Page: 5, WasPage: null, NotFound: false }) problems.Add($"no excerpt: {Now(bare)}");

                // the knowledge base's copy of the moved point follows it to page 4 (R10)
                using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(rt.Root, "state", "cognicustos.db") }.ToString()))
                {
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT page FROM kb_passages WHERE review_item_id = $r;";
                    cmd.Parameters.AddWithValue("$r", moves.Id);
                    if (Convert.ToInt32(cmd.ExecuteScalar()) != 4) problems.Add("the knowledge base still has the moved point on its old page");
                }

                // its passage is "question 3 / point 3"; search finds it on page 4 now
                var hits = await rt.KnowledgeStore!.SearchAsync("question 3 point 3", 10);
                if (!hits.Any(h => h.Page == 4 && (h.Text ?? h.Snippet).Contains("point 3", StringComparison.Ordinal)))
                    problems.Add("search does not find the moved point on page 4");

                // version 3: the rewritten text comes back on page 4: the mark goes, the moved point keeps where it was
                string[] v3 = [v1[0], v1[1], "A new page about system boundaries.", v1[2] + " " + v1[3], v1[4], v1[5]];
                kb.Import(new MaterialImport("Lecture 5.pdf", "material", file, v3));
                var third = rt.Study.ReviewFollowNewVersion(file, v3);
                if (third != (0, 0)) problems.Add($"third counts {third}");
                if (Now(gone) is not { Page: 4, NotFound: false }) problems.Add($"found again: {Now(gone)}");
                if (Now(moves) is not { Page: 4, WasPage: 3 }) problems.Add($"moved, third: {Now(moves)}");
                if (rt.Study.ReviewItems().Count != 4) problems.Add("a point was removed");

                Console.WriteLine("      " + (problems.Count == 0 ? "same page kept, 3 → 4 with \"was 3\", gone marked then found again, no excerpt left alone" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R5: page names and flags go to the new version only for pages whose text did not change", () =>
        {
            var folder = Stage2Folder("marks");
            try
            {
                var store = new ReaderMarksStore(folder);
                var oldHash = new string('a', 64);
                var newHash = new string('b', 64);
                var oldPages = new Dictionary<int, string>
                {
                    [1] = "Title", [2] = "Actors stand outside.", [3] = "Include always runs.", [4] = "", [5] = "Summary.", [6] = "Repeated.",
                };
                var newPages = new Dictionary<int, string>
                {
                    [1] = "Title", [2] = "Actors stand INSIDE.", [3] = "A new page.", [4] = "Include  always runs.", [5] = "summary.",
                    [6] = "", [7] = "Repeated.", [8] = "Repeated.",
                };
                store.Save(oldHash, new ReaderFileMarks(new Dictionary<int, string> { [2] = "Actors", [3] = "Include", [5] = "Wrap-up", [6] = "Again" },
                    [2, 3, 4, 5]));
                store.Save(newHash, new ReaderFileMarks(new Dictionary<int, string> { [5] = "Mine" }, []));
                var carried = KnowledgeVersions.CarryMarks(store, oldHash, oldPages, 6, newHash, newPages, 8);
                var now = store.Get(newHash, 8);
                var problems = new List<string>();
                if (carried != 2) problems.Add($"carried {carried}");
                if (now.Names.GetValueOrDefault(4) != "Include") problems.Add("page 3 moved to 4 without its name");
                if (now.Names.GetValueOrDefault(5) != "Mine") problems.Add("the new version's own name was overwritten");
                if (now.Names.ContainsKey(2) || now.Flags.Contains(2)) problems.Add("a changed page took the old marks");
                if (now.Names.ContainsKey(7) || now.Names.ContainsKey(8)) problems.Add("a page with two matches took a name");
                if (!now.Flags.SequenceEqual([4, 5])) problems.Add($"flags {string.Join(",", now.Flags)}");
                if (store.Get(oldHash, 6).Names.Count != 4) problems.Add("the old entry changed");
                if (KnowledgeVersions.CarryMarks(store, oldHash, oldPages, 6, oldHash, oldPages, 6) != 0) problems.Add("the same version carried");
                Console.WriteLine("      " + (problems.Count == 0 ? "2 pages: 3 → 4 (name and flag), 5 (flag; its own name kept); changed, picture and two-match pages not" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R5: a page number in a footer does not stop the marks; a footer alone and two loose matches carry nothing", () =>
        {
            var folder = Stage2Folder("footer");
            try
            {
                var store = new ReaderMarksStore(folder);
                var oldHash = new string('c', 64);
                var newHash = new string('d', 64);
                var oldPages = new Dictionary<int, string>
                {
                    [1] = "Use case modelling\nPage 1 of 7",
                    [2] = "Actors stand outside the system boundary.\nPage 2 of 7",
                    [3] = "Page 3 of 7",
                    [4] = "Exercise 1. Draw the diagram for the library.\nPage 4 of 7",
                    [5] = "Exercise 2. Draw the diagram for the library.\nPage 5 of 7",
                    [6] = "Hand in by 12 December.\nPage 6 of 7",
                    [7] = "用例建模的小结\n第 7 页，共 7 页",
                };
                var newPages = new Dictionary<int, string>
                {
                    [1] = "Use case modelling\nPage 1 of 8",
                    [2] = "Recap of week 3: classes and associations.\nPage 2 of 8",
                    [3] = "Actors stand outside the system boundary.\nPage 3 of 8",
                    [4] = "Page 4 of 8",
                    [5] = "Exercise 1. Draw the diagram for the library.\nPage 5 of 8",
                    [6] = "Exercise 2. Draw the diagram for the library.\nPage 6 of 8",
                    [7] = "Hand in by 19 December.\nPage 7 of 8",
                    [8] = "用例建模的小结\n第 8 页，共 8 页",
                };
                store.Save(oldHash, new ReaderFileMarks(new Dictionary<int, string>
                    { [1] = "Title", [2] = "Actors", [3] = "Diagram", [4] = "Ex 1", [6] = "Deadline", [7] = "小结" }, [2, 3]));
                var carried = KnowledgeVersions.CarryMarks(store, oldHash, oldPages, 7, newHash, newPages, 8);
                var now = store.Get(newHash, 8);
                var want = new Dictionary<int, string> { [1] = "Title", [3] = "Actors", [7] = "Deadline", [8] = "小结" };
                var problems = new List<string>();
                if (carried != 4) problems.Add($"carried {carried}");
                if (!now.Names.OrderBy(n => n.Key).SequenceEqual(want.OrderBy(n => n.Key)))
                    problems.Add("names " + string.Join(", ", now.Names.OrderBy(n => n.Key).Select(n => $"{n.Key}={n.Value}")));
                if (!now.Flags.SequenceEqual([3])) problems.Add($"flags {string.Join(",", now.Flags)}");
                Console.WriteLine("      " + (problems.Count == 0
                    ? "page 1 → 1, 2 → 3 (name and flag), 6 → 7 (date changed), 7 → 8 (Chinese footer); the footer-only page and the two exercises with the same words not"
                    : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R5: without digits, the old version too must have that text on that page only (Exercise 4 gone, its flag stays off Exercise 3)", () =>
        {
            var folder = Stage2Folder("digits");
            try
            {
                var store = new ReaderMarksStore(folder);
                var oldHash = new string('e', 64);
                var newHash = new string('f', 64);
                var oldPages = new Dictionary<int, string>
                {
                    [1] = "Week 6: sequence diagrams\nPage 1 of 3",
                    [2] = "Exercise 3. Draw the sequence diagram for returning a book.\nPage 2 of 3",
                    [3] = "Exercise 4. Draw the sequence diagram for returning a book.\nPage 3 of 3",
                };
                // Exercise 4 was taken out: the footers change, so only the comparison without digits is left
                var newPages = new Dictionary<int, string>
                {
                    [1] = "Week 6: sequence diagrams\nPage 1 of 2",
                    [2] = "Exercise 3. Draw the sequence diagram for returning a book.\nPage 2 of 2",
                };
                store.Save(oldHash, new ReaderFileMarks(new Dictionary<int, string> { [1] = "Title", [3] = "Ex 4" }, [3]));
                var carried = KnowledgeVersions.CarryMarks(store, oldHash, oldPages, 3, newHash, newPages, 2);
                var now = store.Get(newHash, 2);
                var problems = new List<string>();
                if (carried != 1) problems.Add($"carried {carried}");
                if (!now.Names.OrderBy(n => n.Key).SequenceEqual(new Dictionary<int, string> { [1] = "Title" }))
                    problems.Add("names " + string.Join(", ", now.Names.OrderBy(n => n.Key).Select(n => $"{n.Key}={n.Value}")));
                if (now.Flags.Count != 0) problems.Add($"flags {string.Join(",", now.Flags)}");

                // the same pages with the exercise kept: the page with one text of its kind still goes where its words went
                var keptHash = new string('a', 64);
                var keptPages = new Dictionary<int, string>
                {
                    [1] = "Week 6: sequence diagrams\nPage 1 of 4",
                    [2] = "Recap of week 5: activity diagrams.\nPage 2 of 4",
                    [3] = "Exercise 3. Draw the sequence diagram for returning a book.\nPage 3 of 4",
                    [4] = "Exercise 4. Draw the sequence diagram for returning a book.\nPage 4 of 4",
                };
                KnowledgeVersions.CarryMarks(store, oldHash, oldPages, 3, keptHash, keptPages, 4);
                var kept = store.Get(keptHash, 4);
                if (!kept.Names.OrderBy(n => n.Key).SequenceEqual(new Dictionary<int, string> { [1] = "Title" }) || kept.Flags.Count != 0)
                    problems.Add("with a page added: names " + string.Join(", ", kept.Names.Select(n => $"{n.Key}={n.Value}")) + $", flags {string.Join(",", kept.Flags)}");
                Console.WriteLine("      " + (problems.Count == 0
                    ? "the title page carried; Exercise 4's name and flag not put on Exercise 3; with a page added, the two exercises (same words but a digit) carry nothing"
                    : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("kb 2-3 R6: a material's course: a portal file's course folder, else the code in its name or file name", () =>
        {
            var cases = new (string Name, string? Path, string? Course)[]
            {
                ("Week 4 slides.pdf", @"D:\home\portal-files\CAT304\Week 4 slides.pdf", "CAT304"),
                ("Handbook.pdf", @"D:\home\portal-files\General\Handbook.pdf", "General"),
                ("CPT113 notes.pdf", @"D:\home\portal-files\.incoming\CPT113 notes.pdf", "CPT113"),
                ("CPT113 Lab 2.pdf", @"C:\made-up\CPT113 Lab 2.pdf", "CPT113"),
                ("notes.pdf", @"C:\made-up\CAT304\notes.pdf", null),
                ("Lecture 4（复习表）", @"C:\made-up\CAT 304 Lecture 4.pdf", "CAT304"),
                ("ABC221的讲义.pdf", null, "ABC221"),
                ("Mail from the lecturer", null, null),
            };
            var wrong = cases.Where(c => KnowledgeFiles.CourseOf(c.Name, c.Path) != c.Course)
                .Select(c => $"{c.Name}: {KnowledgeFiles.CourseOf(c.Name, c.Path) ?? "null"}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} cases" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
