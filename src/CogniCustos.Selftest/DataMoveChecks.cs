using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Design 49, 5-4: the data copied for another computer, a folder with data looked at there, and the mark of an open folder.</summary>
internal static partial class Program
{
    private static async Task DataMoveChecksAsync()
    {
        static string Own() => Path.Combine(AppContext.BaseDirectory, "datamove5-" + Guid.NewGuid().ToString("N")[..6]);
        static void Clean(string own)
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(own, true); } catch { /* temp */ }
        }

        static void Put(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        await Check("data move (49 5-4 R1-R4): everything of the student goes along, this computer's own files stay, two files of one name are both there, a missing one is named", async () =>
        {
            var own = Own();
            try
            {
                var (from, elsewhere) = (Path.Combine(own, "a", "data"), Path.Combine(own, "a", "courses"));
                var rt = CogniCustosRuntime.Create(from);
                await rt.Tasks.AddPlannedAsync("Made-up essay", "2027-01-10", "short", null);
                await rt.Schedule.AddAsync("2027-01-12", "09:00", "10:00", "Made-up lab", null);
                await rt.Schedule.AddAsync("2027-01-13", "09:00", "10:00", "Made-up talk", null);
                var (one, two, gone) = (Path.Combine(elsewhere, "CST334", "Lecture 1.txt"), Path.Combine(elsewhere, "CMT221", "Lecture 1.txt"), Path.Combine(elsewhere, "gone.txt"));
                Put(one, "Round robin gives each process a time slice.");
                Put(two, "A stack is last in, first out.");
                File.SetLastWriteTimeUtc(one, new DateTime(2026, 11, 2, 3, 4, 5, DateTimeKind.Utc));
                var portal = Path.Combine(from, "portal-files", "CAT304", "Guide.txt");
                Put(portal, "Portal guide text.");
                var kb = rt.KnowledgeStore!;
                kb.Import(new MaterialImport("Lecture 1", "material", one, ["Round robin gives each process a time slice."]));
                kb.Import(new MaterialImport("Lecture 1 (CMT221)", "material", two, ["A stack is last in, first out."]));
                kb.Import(new MaterialImport("Guide", "material", portal, ["Portal guide text."]));
                rt.Study.Opened(gone, "gone.txt", 3);
                rt.Study.Asked(one, 1, "What is a time slice?");
                foreach (var stays in new[] { @"state\settings.json", @"state\secrets.json", @"state\settings.broken-1.json", @"state\network-last.json", @"state\outbound-audit.jsonl",
                             @"state\computer-id.txt", @"state\backup\cognicustos-v9-2026-12-23.db", @"state\settings.last-good.json", @"portal-profile\cookies", "portal-cookies.bin", @"models\builtin\m.gguf", @"updates\x\package.zip", @"in-use\abc.txt", "demo-data.log", "moved.txt" })
                    Put(Path.Combine(from, stays), "made-up: belongs to this computer");
                Put(Path.Combine(from, "state", "reader-marks.json"), "{\"version\":1,\"files\":{}}");
                Put(Path.Combine(from, "state", "calendar-export-id.txt"), "made-up-id");
                var used = File.GetLastWriteTimeUtc(Path.Combine(from, "state", "cognicustos.db"));

                var plan = DataMove.Plan(from);
                var stick = Path.Combine(own, "stick");
                Put(Path.Combine(stick, "holiday.txt"), "the student's own file on the stick");
                var target = DataMove.TargetFor(stick, new DateOnly(2026, 12, 23));
                var fractions = new List<double>();
                var done = DataMove.Export(plan, target, withMaterials: true, new DateOnly(2026, 12, 23), new SyncProgress<double>(fractions.Add));
                string[] All(string root) => [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f)).Order(StringComparer.OrdinalIgnoreCase)];
                var there = All(target);
                var stayed = there.Where(f => DataMove.Stays(f) && f is not ("README.txt" or "materials.json")).ToList();
                var names = there.Where(f => f.StartsWith("materials\\", StringComparison.Ordinal)).ToList();
                var listed = MovedMaterials.Load(target);
                var readMe = File.ReadAllText(Path.Combine(target, "README.txt"));

                // on another computer: the original files are not there
                SqliteConnection.ClearAllPools();
                // a virus scanner or the indexer may hold a file for a moment while twenty tests run side by side
                for (var tries = 0; ; tries++)
                    try { Directory.Move(Path.Combine(own, "a"), Path.Combine(own, "a-gone")); break; }
                    catch (IOException) when (tries < 200) { await Task.Delay(200); }
                var foundOne = MovedMaterials.Resolve(one, target);
                var foundTwo = MovedMaterials.Resolve(two, target);
                var foundPortal = MovedMaterials.Resolve(portal, target);
                var b = CogniCustosRuntime.Create(Path.Combine(own, "b"), target);
                var asked = b.Study.Questions(one).Count;
                var texts = foundOne is not null && foundTwo is not null
                            && File.ReadAllText(foundOne).StartsWith("Round robin", StringComparison.Ordinal) && File.ReadAllText(foundTwo).StartsWith("A stack", StringComparison.Ordinal);
                var time = foundOne is not null && File.GetLastWriteTimeUtc(foundOne) == new DateTime(2026, 11, 2, 3, 4, 5, DateTimeKind.Utc);

                // moved on once more from there: the list keeps the first computer's paths, and nothing is copied twice
                var again = DataMove.Plan(target);
                var third = Path.Combine(own, "third");
                var onward = DataMove.Export(again, third, withMaterials: true, new DateOnly(2026, 12, 24));
                SqliteConnection.ClearAllPools();
                Directory.Move(target, target + "-gone");
                var stillFound = MovedMaterials.Resolve(one, third) is { } f3 && File.ReadAllText(f3).StartsWith("Round robin", StringComparison.Ordinal)
                                 && MovedMaterials.Resolve(portal, third) is not null;

                Console.WriteLine($"      target {Path.GetFileName(target)}; {done.Problem}; {done.Copied?.Events} events, {done.Copied?.Tasks} tasks, {done.Copied?.Materials} materials; " +
                                  $"stayed there: {string.Join(", ", stayed)}; materials: {string.Join(", ", names)}; missing {string.Join(", ", plan.Missing.Select(Path.GetFileName))}; " +
                                  $"asked {asked}; texts {texts}; time {time}; again {again.Materials.Count}+{again.Listed.Count}, {onward.Problem}, found {stillFound}; progress {fractions.Count}, last {fractions.LastOrDefault():0.##}");
                return Path.GetFileName(target) == "CogniCustos-2026-12-23" && done.Problem == DataMoveProblem.None && done.NotCopied.Count == 0
                       && done.Copied is { Events: 2, Tasks: 1, Materials: 3, State: DataFolderState.Ready } && done.Copied.LastUsed?.UtcDateTime == used
                       && stayed.Count == 0 && there.Contains(@"state\reader-marks.json") && there.Contains(@"state\calendar-export-id.txt")
                       && names.SequenceEqual([@"materials\Lecture 1 (2).txt", @"materials\Lecture 1.txt"]) && listed.Count == 2 && listed.All(m => m.Sha256.Length == 64)
                       && plan.Missing.SequenceEqual([gone]) && plan.Materials.Count == 2 && texts && time
                       && foundPortal == Path.Combine(target, "portal-files", "CAT304", "Guide.txt")
                       && asked == 1 && again.Materials.Count == 0 && again.Listed.Count == 2 && onward.Problem == DataMoveProblem.None && stillFound
                       && File.Exists(Path.Combine(stick, "holiday.txt")) && readMe.Contains(PromptLanguage.L("不要发给别人", "Do not pass it on"), StringComparison.Ordinal)
                       && fractions.Count > 1 && fractions[^1] == 1 && fractions.Zip(fractions.Skip(1)).All(p => p.Second >= p.First);
            }
            finally
            {
                Clean(own);
            }
        });

        await Check("data move (49 5-4): a cancel, a folder inside the data, a damaged database and an unreadable material leave nothing half done; unticked materials stay", () =>
        {
            var own = Own();
            try
            {
                var from = Path.Combine(own, "data");
                var rt = CogniCustosRuntime.Create(from);
                var file = Path.Combine(own, "courses", "Notes.txt");
                Put(file, new string('n', 5000));
                rt.KnowledgeStore!.Import(new MaterialImport("Notes", "material", file, ["made-up notes"]));
                var today = new DateOnly(2026, 12, 23);
                var plan = DataMove.Plan(from);

                using var stop = new CancellationTokenSource();
                var to = Path.Combine(own, "to");
                var cancelled = DataMove.Export(plan, to, true, today, new SyncProgress<double>(f => { if (f > 0.3) stop.Cancel(); }), stop.Token);
                var leftAfterCancel = Directory.Exists(to);
                var inside = DataMove.Export(plan, Path.Combine(from, "copy"), true, today);
                var leftInside = Directory.Exists(Path.Combine(from, "copy"));

                DataMoveOutcome locked;
                using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) locked = DataMove.Export(plan, Path.Combine(own, "locked"), true, today);
                var without = DataMove.Export(plan, Path.Combine(own, "without"), false, today);
                var noMaterials = !Directory.Exists(Path.Combine(own, "without", "materials")) && !File.Exists(Path.Combine(own, "without", "materials.json"));

                // a damaged database: the copy does not open, so it is not handed over
                SqliteConnection.ClearAllPools();
                var bad = Path.Combine(own, "bad");
                Put(Path.Combine(bad, "state", "cognicustos.db"), "this is no database at all, only made-up text that is long enough to be read as a header");
                DataMoveProblem damaged;
                try { damaged = DataMove.Export(new DataMovePlan(bad, 100, [], [], []), Path.Combine(own, "bad-to"), true, today).Problem; }
                catch (SqliteException) { damaged = DataMoveProblem.None; }
                var leftBad = Directory.Exists(Path.Combine(own, "bad-to"));

                Console.WriteLine($"      cancel {cancelled.Problem}, left {leftAfterCancel}; inside {inside.Problem}, left {leftInside}; locked {locked.Problem}, not copied {locked.NotCopied.Count}; " +
                                  $"without {without.Problem}, none there {noMaterials}; damaged {damaged}, left {leftBad}");
                return Task.FromResult(cancelled.Problem == DataMoveProblem.Cancelled && !leftAfterCancel && inside.Problem == DataMoveProblem.Inside && !leftInside
                                       && locked.Problem == DataMoveProblem.None && locked.NotCopied.SequenceEqual([file]) && locked.Copied?.Materials == 1
                                       && without.Problem == DataMoveProblem.None && noMaterials
                                       && damaged is DataMoveProblem.Failed or DataMoveProblem.Mismatch && !leftBad);
            }
            finally
            {
                Clean(own);
            }
        });

        await Check("data move (49 5-4 R5, R6): a chosen folder is read without changing it; a newer one, a broken one and an empty one are told apart; an older one is kept once before the upgrade", () =>
        {
            var own = Own();
            try
            {
                int VersionOf(string folder)
                {
                    using var conn = new SqliteConnection($"Data Source={Path.Combine(folder, "state", "cognicustos.db")};Mode=ReadOnly;Pooling=False");
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "PRAGMA user_version;";
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }

                string Made(string name, int version)
                {
                    var folder = Path.Combine(own, name);
                    CogniCustosRuntime.Create(folder).Tasks.AddPlannedAsync("Made-up", "2027-01-10", "short", null).GetAwaiter().GetResult();
                    SqliteConnection.ClearAllPools();
                    using var conn = new SqliteConnection($"Data Source={Path.Combine(folder, "state", "cognicustos.db")};Pooling=False");
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = $"PRAGMA user_version = {version};";
                    cmd.ExecuteNonQuery();
                    return folder;
                }

                var now = DataMove.Look(Made("now", SqliteSchema.Version));
                var newer = DataMove.Look(Made("newer", SqliteSchema.Version + 1));
                var olderFolder = Made("older", SqliteSchema.Version - 1);
                var older = DataMove.Look(olderFolder);
                var untouched = VersionOf(olderFolder) == SqliteSchema.Version - 1;
                var kept = DataMove.KeepBeforeUpgrade(olderFolder);
                var copies = Directory.GetFiles(Path.Combine(olderFolder, "state", "backup"), "cognicustos-v*.db");
                var broken = Path.Combine(own, "broken");
                Put(Path.Combine(broken, "state", "cognicustos.db"), "half a file, copied by hand and cut off; made-up text long enough for a header");
                Directory.CreateDirectory(Path.Combine(own, "empty"));

                var (look, none) = (DataMove.Look(broken), DataMove.Look(Path.Combine(own, "empty")));
                Console.WriteLine($"      now {now}; newer {newer.State}; older {older.State} v{older.Version}, still that version {untouched}, kept {kept} {copies.Length}; broken {look.State}; empty {none.State}");
                return Task.FromResult(now is { State: DataFolderState.Ready, Tasks: 1 } && now.LastUsed is not null && newer.State == DataFolderState.TooNew
                                       && older is { State: DataFolderState.Ready, Tasks: 1 } && untouched && kept && copies.Length == 1
                                       && look.State == DataFolderState.Unreadable && none.State == DataFolderState.None);
            }
            finally
            {
                Clean(own);
            }
        });

        await Check("data move (49 5-4 R7): the file at its own path wins, then the list, then portal-files; a name in the list cannot lead out of materials", () =>
        {
            var own = Own();
            try
            {
                var root = Path.Combine(own, "data");
                var recorded = Path.Combine(own, "old", "portal-files", "CAT304", "Guide.txt");
                Put(Path.Combine(root, "materials", "Guide.txt"), "from the list");
                Put(Path.Combine(root, "portal-files", "CAT304", "Guide.txt"), "from portal-files");
                Put(Path.Combine(own, "outside.txt"), "outside");
                var before = MovedMaterials.Resolve(recorded, root);
                MovedMaterials.Save(root, [new(recorded, "Guide.txt", new string('0', 64)), new(@"D:\made-up\x.txt", @"..\..\outside.txt", new string('0', 64)), new(@"D:\made-up\y.txt", "not-there.txt", new string('0', 64))]);
                var list = MovedMaterials.Resolve(recorded, root);
                var out1 = MovedMaterials.Resolve(@"D:\made-up\x.txt", root);
                var out2 = MovedMaterials.Resolve(@"D:\made-up\y.txt", root);
                Put(recorded, "at its own path");
                var itself = MovedMaterials.Resolve(recorded, root);
                File.WriteAllText(Path.Combine(root, "materials.json"), "{ cut off");
                File.Delete(recorded);
                var brokenList = MovedMaterials.Resolve(recorded, root);
                Console.WriteLine($"      without a list {before is not null}; list {list is not null && File.ReadAllText(list) == "from the list"}; outside {out1 is null}; gone {out2 is null}; itself {itself == recorded}; broken list {brokenList == before}");
                return Task.FromResult(before is not null && File.ReadAllText(before) == "from portal-files" && list is not null && File.ReadAllText(list) == "from the list"
                                       && out1 is null && out2 is null && itself == recorded && brokenList == before && MovedMaterials.Resolve(null, root) is null);
            }
            finally
            {
                Clean(own);
            }
        });

        await Check("data move (49 5-4 R8): another computer in the folder within ten minutes is noticed, this one is not, and an old mark goes", () =>
        {
            var own = Own();
            try
            {
                var (data, a, b) = (Path.Combine(own, "data"), Path.Combine(own, "a"), Path.Combine(own, "b"));
                var at = new DateTimeOffset(2026, 12, 23, 14, 0, 0, TimeSpan.Zero);
                var first = DataFolderUse.Open(data, a, () => at, "PC-A");
                var both = DataFolderUse.Open(data, b, () => at.AddMinutes(9), "PC-B");
                first!.Dispose();
                both!.Dispose();
                var closed = Directory.GetFiles(Path.Combine(data, "in-use")).Length;
                var alone = DataFolderUse.Open(data, b, () => at.AddMinutes(9), "PC-B");
                // PC-B went off without closing: its own mark does not warn it, and warns PC-A only for ten minutes
                var self = DataFolderUse.Open(data, b, () => at.AddMinutes(10), "PC-B");
                var late = DataFolderUse.Open(data, a, () => at.AddMinutes(21), "PC-A");
                late!.Dispose();
                self!.Dispose();
                File.WriteAllText(Path.Combine(data, "in-use", "left.txt"), at.AddDays(-3).ToString("O"));
                using var next = DataFolderUse.Open(data, a, () => at, "PC-A");
                var oldGone = !File.Exists(Path.Combine(data, "in-use", "left.txt"));
                // the whole settings folder copied to another computer gets a number of its own there
                using var copied = DataFolderUse.Open(data, a, () => at.AddMinutes(1), "PC-C");
                Console.WriteLine($"      first {first.OpenElsewhere}; both {both.OpenElsewhere}; marks after closing {closed}; alone {alone!.OpenElsewhere}; self {self.OpenElsewhere}; late {late.OpenElsewhere}; old gone {oldGone}; copied settings {copied!.OpenElsewhere}");
                alone.Dispose();
                return Task.FromResult(!first.OpenElsewhere && both.OpenElsewhere && closed == 0 && !alone.OpenElsewhere && !self.OpenElsewhere && !late.OpenElsewhere && oldGone && copied.OpenElsewhere);
            }
            finally
            {
                Clean(own);
            }
        });
    }
}
