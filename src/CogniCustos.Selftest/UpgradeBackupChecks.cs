using CogniCustos.Contracts;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>
/// The copy of the database an upgrade keeps (design 48, 4-10 R1; the ruling of 12-19, pending lines 1565-1572): a failed upgrade
/// leaves the data as it was, the copy goes after thirty days, 清除读到的原文 deletes it, a move takes it along with its date.
/// Made-up data only.
/// </summary>
internal static partial class Program
{
    /// <summary>A whole file as text, read while the app may have it open.</summary>
    private static string FileText(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    private static async Task UpgradeBackupChecksAsync()
    {
        await Check("upgrade copy (12-19, failed upgrade): the app does not open, the database is as it was at its old number, the copy stays; the next start upgrades and copies again; PutBack writes the copy over a changed file", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "upcopy-fail-" + Guid.NewGuid().ToString("N")[..6]);
            var db = Path.Combine(root, "state", "cognicustos.db");
            var copy = Path.Combine(root, "state", DatabaseBackups.FolderName, $"cognicustos-v26-{DateTime.Today:yyyy-MM-dd}.db");
            var problems = new List<string>();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(db)!);
                var store = new SqliteScheduleStore(db);
                await store.AddAsync("2027-02-01", "10:00", "11:00", "ABC123 Lecture（地点：DK B）", null);
                await store.AddAsync("2027-02-02", "10:00", "11:00", "XYZ110 Lab (place: Room 3)", null);
                // the second title cannot be written: the step has already added the column and split the first one by then
                ExecSql(db, "ALTER TABLE schedule_blocks DROP COLUMN place; PRAGMA user_version = 26; " +
                            "CREATE TRIGGER stop BEFORE UPDATE ON schedule_blocks WHEN OLD.title LIKE 'XYZ110%' BEGIN SELECT RAISE(ABORT, 'made up'); END;");
                SqliteConnection.ClearAllPools();

                string? threw = null;
                try { CogniCustosRuntime.Create(root); }
                catch (Exception ex) { threw = ex.GetType().Name; }
                SqliteConnection.ClearAllPools();
                if (threw is null) problems.Add("the app opened on a failed upgrade");
                if (UserVersion(db) != 26) problems.Add($"after the failure the number is {UserVersion(db)}");
                if (Text(db, "SELECT group_concat(title, '|') FROM (SELECT title FROM schedule_blocks ORDER BY id);") is not "ABC123 Lecture（地点：DK B）|XYZ110 Lab (place: Room 3)" and var titles)
                    problems.Add("after the failure the titles are " + titles);
                if (Scalar(db, "SELECT COUNT(*) FROM pragma_table_info('schedule_blocks') WHERE name = 'place';") != 0) problems.Add("the place column stayed");
                if (!File.Exists(copy) || UserVersion(copy) != 26) problems.Add("no copy at the old number");

                // what is written meanwhile (an older program) is in the copy the next upgrade keeps
                ExecSql(db, "DROP TRIGGER stop; INSERT INTO schedule_blocks(date, start, end, title) VALUES ('2027-02-03', '09:00', '10:00', 'Added since（地点：DK C）');");
                SqliteConnection.ClearAllPools();
                var rt = CogniCustosRuntime.Create(root);
                var day = await rt.Schedule.ListRangeAsync("2027-02-01", "2027-02-03");
                if (day.Count != 3 || day.Any(b => b.Place is null) || UserVersion(db) != SqliteSchema.Version) problems.Add("the next start did not upgrade: " + string.Join("; ", day.Select(b => b.Title)));
                if (Text(copy, "SELECT COUNT(*) || '' FROM schedule_blocks WHERE title = 'Added since（地点：DK C）';") != "1") problems.Add("the copy is the older one");
                if (Directory.GetFiles(Path.GetDirectoryName(copy)!, "*.part*").Length > 0) problems.Add("half a copy was left");

                SqliteConnection.ClearAllPools();
                using (var conn = new SqliteConnection("Data Source=" + db + ";Pooling=False"))
                {
                    conn.Open();
                    UpgradeBackup.PutBack(conn, copy);
                }
                if (UserVersion(db) != 26 || Text(db, "SELECT title FROM schedule_blocks WHERE id = 1;") != "ABC123 Lecture（地点：DK B）") problems.Add("PutBack did not bring the old file back");
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("upgrade copy (12-19, thirty days): on day 29 it is there with one day left, from day 30 the start deletes it with a line in the log; a held file is tried again; a move keeps its date", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "upcopy-days-" + Guid.NewGuid().ToString("N")[..6]);
            var moved = root + "-moved";
            var problems = new List<string>();
            try
            {
                CogniCustosRuntime.Create(root);
                SqliteConnection.ClearAllPools();
                var state = Path.Combine(root, "state");
                var db = Path.Combine(state, "cognicustos.db");
                var today = DateTime.Today;
                string Kept(int daysAgo)
                {
                    var file = Path.Combine(root, "state", DatabaseBackups.FolderName, $"cognicustos-v26-{today.AddDays(-daysAgo):yyyy-MM-dd}.db");
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    foreach (var other in Directory.GetFiles(Path.GetDirectoryName(file)!)) File.Delete(other);
                    File.Copy(db, file);
                    return file;
                }

                var copy = Kept(29);
                var log = new List<string>();
                var rt = CogniCustosRuntime.Create(root, log.Add);
                if (rt.UpgradeCopies() is not [{ DaysLeft: 1 } one] || one.Day != today.AddDays(-29) || one.Bytes <= 0) problems.Add("day 29: " + string.Join("; ", rt.UpgradeCopies()));
                if (log.Any(l => l.Contains("cognicustos-v26"))) problems.Add("day 29: something was logged");

                var result = DataHome.MoveData(root, moved);
                var there = Path.Combine(moved, Path.GetRelativePath(root, copy)); // its day is in its name
                if (result.Warning is not null || !File.Exists(there)) problems.Add("the move left the copy behind: " + result.Warning);

                SqliteConnection.ClearAllPools();
                copy = Kept(30);
                if (rt.UpgradeCopies() is not [{ DaysLeft: 0 }]) problems.Add("day 30 before the start: " + string.Join("; ", rt.UpgradeCopies()));
                SqliteConnection.ClearAllPools();
                using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read))
                    CogniCustosRuntime.Create(root, log.Add);
                if (!File.Exists(copy) || log.Count(l => l.Contains("cognicustos-v26") && l.Contains("in use")) != 1) problems.Add("a held copy: " + string.Join("; ", log));
                CogniCustosRuntime.Create(root, log.Add);
                if (File.Exists(copy) || log.Count(l => l.Contains("cognicustos-v26") && l.EndsWith("deleted", StringComparison.Ordinal)) != 1) problems.Add("day 30: " + string.Join("; ", log));
                if (!File.Exists(db)) problems.Add("the database went too");
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                foreach (var dir in new[] { root, moved })
                    try { Directory.Delete(dir, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("upgrade copy (12-19, privacy): 清除读到的原文 deletes the copy, so nothing in the data folder holds the mail any more; with no text left it still goes; a held copy is said to be left", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "upcopy-clear-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            const string phrase = "Purple lanterns glow above the empty stadium";
            try
            {
                var rt = CogniCustosRuntime.Create(root);
                var inbox = Path.Combine(root, "inbox");
                Directory.CreateDirectory(inbox);
                File.WriteAllText(Path.Combine(inbox, "01-exam.eml"), "From: Office <office@example.edu>\nMessage-ID: <u1a@example.edu>\nSubject: ABC101 final exam\nDate: " + DateTime.Now.AddDays(-1).ToString("R") +
                    "\nContent-Type: text/plain; charset=utf-8\n\nThe ABC101 final exam is on " + AheadDay(21) + ", 9:00 AM to 12:00 PM, DK A. " + phrase + ".");
                SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
                rt.SetMailFolder(inbox);
                var read = await rt.RunMailReadAsync();
                await rt.Schedule.AddAsync("2027-02-01", "10:00", "11:00", "ABC123 Lecture（地点：DK B）", null);
                Directory.Delete(inbox, true);   // the made-up mailbox itself is not the app's data

                // the same data folder as an older program left it, opened by this one: the upgrade keeps the copy
                var db = Path.Combine(root, "state", "cognicustos.db");
                SqliteConnection.ClearAllPools();
                ExecSql(db, "ALTER TABLE schedule_blocks DROP COLUMN place; PRAGMA user_version = 26;");
                SqliteConnection.ClearAllPools();
                rt = CogniCustosRuntime.Create(root);
                var copy = Path.Combine(root, "state", DatabaseBackups.FolderName, $"cognicustos-v26-{DateTime.Today:yyyy-MM-dd}.db");
                IReadOnlyList<string> Holding() => Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                    .Where(f => FileText(f).Contains(phrase, StringComparison.Ordinal)).Select(f => Path.GetFileName(f)).ToList();
                var before = Holding();
                var stored = rt.ReadTextStored();
                if (read.NewMails != 1 || !File.Exists(copy) || !before.Contains(Path.GetFileName(copy)) || stored is not { Mails: 1, Copies: 1 })
                    problems.Add($"set up: {read.NewMails} mail, copy {File.Exists(copy)}, the mail's words are in {string.Join(", ", before)}, stored {stored}");

                // held by another program: the text here goes, the copy cannot, and the answer says so
                var kept = FileText(copy);
                ReadTextClearOutcome held;
                using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    held = rt.ClearReadText("（原文已清除）");
                var after = rt.ReadTextStored();
                if (held is not { Ok: true, Cleared: { Mails: 1, Copies: 0, CopiesLeft: 1 } } || after is not { Total: 0, Copies: 1 } || !kept.Contains(phrase, StringComparison.Ordinal))
                    problems.Add($"held: {held}, after {after}");

                // cleared again: there is no text left to count, the copy goes all the same
                var again = rt.ClearReadText("（原文已清除）");
                SqliteConnection.ClearAllPools();
                var holding = Holding();
                Console.WriteLine($"      the mail's words before the clear in: {string.Join(", ", before)}; after: {(holding.Count == 0 ? "none of the files" : string.Join(", ", holding))}");
                if (again is not { Ok: true, Cleared: { Total: 0, Copies: 1, CopiesLeft: 0 } } || File.Exists(copy) || holding.Count > 0)
                    problems.Add($"cleared again: {again}, copy {File.Exists(copy)}, still in {string.Join(", ", holding)}");
                if ((await rt.Schedule.ListDayAsync("2027-02-01")).Count != 1) problems.Add("the calendar entry went");
                if (rt.DeleteUpgradeCopies() != (0, 0)) problems.Add("a second delete did something");
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }
}
