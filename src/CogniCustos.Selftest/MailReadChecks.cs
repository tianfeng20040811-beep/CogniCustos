using System.Reflection;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 11, 8.1 (P04): one mail read at a time, and what a folder that cannot be read says. Made-up mail only.</summary>
internal static partial class Program
{
    private static async Task MailReadChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string own)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(own, true); } catch (Exception) { /* a leftover scratch folder is no failure */ }
        }

        static string Mail(string id, string subject) =>
            $"Message-ID: <{id}@abc-uni.example>\r\nFrom: Office <office@abc-uni.example>\r\nTo: Student <student@abc-uni.example>\r\n"
            + $"Date: {DateTimeOffset.Now:ddd, dd MMM yyyy HH:mm:ss} +0800\r\nSubject: {subject}\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nThe office is open as usual.\r\n";

        await Check("mail: only one read runs at a time", async () =>
        {
            var own = Own("mailgate");
            using var release = new ManualResetEventSlim(false);
            Task<MailReadOutcome>? first = null;
            try
            {
                var runtime = CogniCustosRuntime.Create(Path.Combine(own, "data"));
                var folder = Path.Combine(own, "mail");
                Directory.CreateDirectory(folder);
                await File.WriteAllTextAsync(Path.Combine(folder, "a.eml"), Mail("p04-a", "Opening hours"));
                if (runtime.SetMailFolder(folder) != MailTrouble.None) return false;

                // a Thunderbird source that waits in its own switch: the first read stops there, any other passes; it says "off", so no
                // real profile is looked at
                var inside = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var asked = 0;
                var held = new ThunderbirdMailSource(20, () =>
                {
                    if (Interlocked.Increment(ref asked) != 1) return false;
                    inside.TrySetResult();
                    release.Wait();
                    return false;
                });
                typeof(CogniCustosRuntime).GetProperty(nameof(CogniCustosRuntime.MailSource), BindingFlags.Public | BindingFlags.Instance)!.SetValue(runtime, held);
                SettingsStore.Save(runtime.SettingsPath, SettingsStore.Load(runtime.SettingsPath) with { UseThunderbird = true });

                long Reads()
                {
                    using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(runtime.Root, "state", "cognicustos.db")}");
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT COUNT(*) FROM mail_reads;";
                    return (long)cmd.ExecuteScalar()!;
                }

                var log = runtime.Portal.Log!;
                first = Task.Run(() => runtime.RunMailReadAsync());
                await inside.Task.WaitAsync(TimeSpan.FromSeconds(30));
                var (rowsBefore, readsBefore, busy) = (log.Recent(200).Count, Reads(), runtime.MailBusy);
                var second = await Task.Run(() => runtime.RunMailReadAsync()).WaitAsync(TimeSpan.FromSeconds(30));
                var rows = log.Recent(200);
                var (readsDuring, stillHeld) = (Reads(), !first.IsCompleted);
                release.Set();
                var done = await first.WaitAsync(TimeSpan.FromSeconds(30));
                var after = Reads();
                var ok = busy && stillHeld && second is { Trouble: MailTrouble.Busy, NewMails: 0 }
                         && rows.Count == rowsBefore + 1 && rows[0] is { Action: "mail-read", Result: "refused-busy" }
                         && readsDuring == readsBefore && after == 1 && done is { Trouble: MailTrouble.None, NewMails: 1 } && !runtime.MailBusy;
                if (!ok)
                    Console.WriteLine($"      busy={busy} held={stillHeld} second={second.Trouble}/{second.NewMails} rows {rowsBefore}->{rows.Count} {(rows.Count > 0 ? rows[0].Action + "/" + rows[0].Result : "-")}"
                                      + $" reads {readsBefore}/{readsDuring}/{after} first={done.Trouble}/{done.NewMails} busyAfter={runtime.MailBusy}");
                return ok;
            }
            finally
            {
                release.Set();
                if (first is not null) await Task.WhenAny(first, Task.Delay(TimeSpan.FromSeconds(10)));
                Drop(own);
            }
        });

        await Check("mail: a missing folder, an empty folder and an unreadable file are reported", async () =>
        {
            var own = Own("mailunread");
            try
            {
                var runtime = CogniCustosRuntime.Create(Path.Combine(own, "data"));
                var folder = Path.Combine(own, "mail");
                Directory.CreateDirectory(folder);
                if (runtime.SetMailFolder(folder) != MailTrouble.None) return false;
                var empty = await runtime.RunMailReadAsync();
                Directory.Delete(folder);
                var missing = await runtime.RunMailReadAsync();

                Directory.CreateDirectory(folder);
                await File.WriteAllTextAsync(Path.Combine(folder, "good.eml"), Mail("p04-good", "Opening hours"));
                var locked = Path.Combine(folder, "locked.eml");
                await File.WriteAllTextAsync(locked, Mail("p04-locked", "Library hours"));
                MailReadOutcome mixed;
                using (File.Open(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    mixed = await runtime.RunMailReadAsync();
                // once the other program lets go, the same file is read as a new mail
                var later = await runtime.RunMailReadAsync();
                var ok = empty.Trouble == MailTrouble.FolderEmpty && missing.Trouble == MailTrouble.FolderMissing
                         && mixed is { Trouble: MailTrouble.None, Unreadable: 1, NewMails: 1 } && later is { Unreadable: 0, NewMails: 1, AlreadyRead: 1 };
                if (!ok)
                    Console.WriteLine($"      empty={empty.Trouble} missing={missing.Trouble} mixed={mixed.Trouble} unreadable={mixed.Unreadable} new={mixed.NewMails}"
                                      + $" later unreadable={later.Unreadable} new={later.NewMails} already={later.AlreadyRead}");
                return ok;
            }
            finally { Drop(own); }
        });
    }
}
