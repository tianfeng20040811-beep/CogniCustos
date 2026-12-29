using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-8: the read record keeps what started a read; a read asked for in the chat is its own word.</summary>
internal static partial class Program
{
    private static Task PortalTriggerChecksAsync() =>
        Check("portal 4-8 (R1, R3): the record keeps manual, auto and chat; another word is manual; only auto counts as the daily read", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "portaltrigger-" + Guid.NewGuid().ToString("N")[..6]);
            var rt = CogniCustosRuntime.Create(root);
            try
            {
                var log = rt.Portal.Log!;
                var now = new DateTimeOffset(DateTime.Today.AddHours(12));
                void Read(int minutes, string trigger)
                {
                    var at = now.AddMinutes(minutes);
                    var id = log.BeginRead("elearning.example.edu", at, null, trigger);
                    log.Write(id, new PortalRequestRecord(at, "read", "elearning.example.edu", "/my/", null, 200, "ok", 10));
                    log.FinishRead(id, at, 1, 1, 0, PortalReadCounts.Zero, PortalReadProblem.Unreachable);
                }

                // every read failed: a failed chat read must not count as a failed daily read (R3)
                Read(-40, PortalTrigger.Chat);
                Read(-30, PortalTrigger.Auto);
                Read(-20, PortalTrigger.Manual);
                Read(-10, "something else");
                var rows = log.Recent(10);   // newest first
                var triggers = log.ReadsSince(now.LocalDateTime.Date).Select(r => r.Trigger).ToList();
                var facts = rt.Portal.DailyFacts(true, true, "elearning.example.edu", false, now);
                Console.WriteLine($"      rows {string.Join(", ", rows.Select(r => $"{r.Trigger} chat={r.Chat} auto={r.Auto}"))}; " +
                                  $"reads {string.Join(",", triggers)}; failed daily reads {facts.FailedAutoToday}");
                return Task.FromResult(rows.Count == 4
                    && rows[3] is { Trigger: "chat", Chat: true, Auto: false } && rows[2] is { Trigger: "auto", Auto: true, Chat: false }
                    && rows[1] is { Trigger: "manual", Auto: false, Chat: false } && rows[0] is { Trigger: "manual", Auto: false, Chat: false }
                    && triggers.Count(t => t == "chat") == 1 && triggers.Count(t => t == "auto") == 1 && triggers.Count(t => t == "manual") == 2
                    && facts.FailedAutoToday == 1);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });
}
