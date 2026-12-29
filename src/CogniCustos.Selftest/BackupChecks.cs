using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-23: a copy of the database is kept before an upgrade (line Q).</summary>
internal static partial class Program
{
    private static async Task BackupChecksAsync()
    {
        async Task<bool> InFolder(Func<string, string, Task<bool>> body)
        {
            var state = Path.Combine(AppContext.BaseDirectory, "backup-" + Guid.NewGuid().ToString("N")[..6], "state");
            Directory.CreateDirectory(state);
            try
            {
                return await body(Path.Combine(state, DatabaseBackups.DatabaseName), Path.Combine(state, DatabaseBackups.FolderName));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(Path.GetDirectoryName(state)!, true); } catch { }
            }
        }

        async Task Old(string db, string title, int version)
        {
            await new SqliteTaskStore(db).AddAsync(title, "2026-12-30");
            ExecSql(db, $"PRAGMA user_version = {version};");
        }

        static string Titles(string db)
        {
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db};Mode=ReadOnly;Pooling=False");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT group_concat(title, '|') FROM tasks;";
            return cmd.ExecuteScalar() as string ?? "";
        }

        var last = SqliteSchema.Version - 1;
        await Check("backup: an older database with something in it is copied before its upgrade, the copy opens as it was, a second start copies nothing", () => InFolder(async (db, folder) =>
        {
            await Old(db, "made-up essay", last);
            _ = new SqliteKnowledgeBase(db); // any store may be the first to open the file
            var kept = DatabaseBackups.List(db);
            var file = Path.Combine(folder, $"cognicustos-v{last}-{DateTime.Now:yyyy-MM-dd}.db");
            var asItWas = kept.Count == 1 && kept[0].Path == file && UserVersion(file) == last && Titles(file) == "made-up essay";
            var upgraded = UserVersion(db) == SqliteSchema.Version && Titles(db) == "made-up essay";
            var stamp = File.GetLastWriteTimeUtc(file);
            await new SqliteTaskStore(db).AddAsync("later", "2026-12-31");
            var again = DatabaseBackups.List(db).Count == 1 && File.GetLastWriteTimeUtc(file) == stamp && Titles(file) == "made-up essay";
            Console.WriteLine($"      copy {asItWas}, upgraded {upgraded}, second start {again}, files {Directory.GetFiles(folder).Length}");
            return asItWas && upgraded && again && Directory.GetFiles(folder).Length == 1;
        }));

        await Check("backup: a new database, an empty old one and a database of another name leave no copy", () => InFolder(async (db, folder) =>
        {
            _ = new SqliteTaskStore(db);
            var fresh = Directory.Exists(folder);
            ExecSql(db, $"PRAGMA user_version = {last};");
            _ = new SqliteTaskStore(db);
            var empty = Directory.Exists(folder);
            var other = Path.Combine(Path.GetDirectoryName(db)!, "other.db");
            await Old(other, "x", last);
            _ = new SqliteTaskStore(other);
            Console.WriteLine($"      fresh {fresh}, empty {empty}, other {Directory.Exists(folder)}");
            return !fresh && !empty && !Directory.Exists(folder) && UserVersion(db) == SqliteSchema.Version;
        }));

        await Check("backup: the newest two stay, whatever their file times say, and nothing else in the folder is touched", () => InFolder(async (db, folder) =>
        {
            await Old(db, "made-up", last);
            Directory.CreateDirectory(folder);
            foreach (var name in new[] { "cognicustos-v12-2026-10-01.db", "cognicustos-v18-2026-11-01.db", "my own notes.db", "cognicustos-vX-2026-11-01.db" })
                File.WriteAllText(Path.Combine(folder, name), name);
            File.SetLastWriteTimeUtc(Path.Combine(folder, "cognicustos-v12-2026-10-01.db"), DateTime.UtcNow.AddDays(1));
            _ = new SqliteTaskStore(db);
            var names = Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
            Console.WriteLine($"      {string.Join(", ", names)}");
            return names.Count == 4 && !names.Contains("cognicustos-v12-2026-10-01.db") && names.Contains("cognicustos-v18-2026-11-01.db")
                   && names.Contains($"cognicustos-v{last}-{DateTime.Now:yyyy-MM-dd}.db") && names.Contains("my own notes.db");
        }));

        await Check("backup: no room for a copy does not stop the upgrade", () => InFolder(async (db, folder) =>
        {
            await Old(db, "made-up", last);
            File.WriteAllText(folder, "a file where the folder should be");
            _ = new SqliteTaskStore(db);
            return UserVersion(db) == SqliteSchema.Version && Titles(db) == "made-up" && File.ReadAllText(folder).StartsWith("a file", StringComparison.Ordinal);
        }));

        await Check("backup: a refused newer database names its file, and only a copy this version can open is offered", () => InFolder((db, folder) =>
        {
            ExecSql(db, $"CREATE TABLE tasks (title TEXT); PRAGMA user_version = {SqliteSchema.Version + 2};");
            Directory.CreateDirectory(folder);
            var tooNewCopy = Path.Combine(folder, $"cognicustos-v{SqliteSchema.Version + 1}-2026-12-24.db");
            File.WriteAllText(tooNewCopy, "x");
            DatabaseTooNewException? refused = null;
            try { _ = new SqliteTaskStore(db); } catch (DatabaseTooNewException ex) { refused = ex; }
            var none = DatabaseBackups.For(refused?.DatabaseFile, SqliteSchema.Version);
            var usable = Path.Combine(folder, $"cognicustos-v{SqliteSchema.Version}-2026-12-20.db");
            File.WriteAllText(usable, "x");
            var one = DatabaseBackups.For(refused?.DatabaseFile, SqliteSchema.Version);
            Console.WriteLine($"      file {Path.GetFileName(refused?.DatabaseFile)}, first {none?.Version.ToString() ?? "none"}, then v{one?.Version}");
            return Task.FromResult(refused is not null && none is null && one?.Path == usable && one.Day == new DateOnly(2026, 12, 20) && File.Exists(tooNewCopy));
        }));

        await Check("backup: clearing the read text removes the copies too, and says when one could not be removed", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "backup-clear-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var raw = (SqliteRawStore)rt.Raw;
                raw.Put("email", "made-up", "Copper owls sing softly at dusk.", "Copper owls");
                var folder = DatabaseBackups.Folder(raw.DatabaseFile);
                Directory.CreateDirectory(folder);
                var copy = Path.Combine(folder, $"cognicustos-v{last}-2026-12-01.db");
                File.WriteAllText(copy, "Copper owls sing softly at dusk.");
                var said = rt.HasUpgradeBackup;
                bool refused;
                using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
                    refused = rt.ClearReadText("(cleared)") is { Ok: true, Cleared: { CopiesLeft: 1, Copies: 0 } } && rt.ReadTextStored() is { Total: 0, Copies: 1 };
                var cleared = rt.ClearReadText("(cleared)");
                Console.WriteLine($"      said {said}, held {refused}, then {cleared.Ok}, copy left {File.Exists(copy)}");
                return said && refused && cleared.Ok && rt.ReadTextStored().Total == 0 && !File.Exists(copy) && !rt.HasUpgradeBackup;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });
    }
}
