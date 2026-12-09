using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 03, 5.8: the access record knows which rows came from the daily automatic read.</summary>
internal static partial class Program
{
    private static Task PortalAutoTagChecksAsync() =>
        Check("portal (5.8): rows of the daily automatic read are marked, a manual read's are not", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "portalauto-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                Directory.CreateDirectory(own);
                var log = new PortalReadLog(Path.Combine(own, "cc.db"));
                var at = new DateTimeOffset(2026, 12, 6, 8, 5, 0, TimeSpan.FromHours(8));
                var auto = log.BeginRead("elearning.example.edu", at, trigger: "auto");
                log.Write(auto, new PortalRequestRecord(at, "read", "elearning.example.edu", "/my/", null, 200, "ok", 10));
                var manual = log.BeginRead("elearning.example.edu", at.AddMinutes(30));
                log.Write(manual, new PortalRequestRecord(at.AddMinutes(30), "read", "elearning.example.edu", "/my/", null, 200, "ok", 10));
                log.Write(null, new PortalRequestRecord(at.AddMinutes(31), "sign-in", "elearning.example.edu", "/login/", null, 200, "ok", 0));
                var rows = log.Recent(10);
                Console.WriteLine($"      {string.Join("; ", rows.Select(r => $"{r.Action}@{r.At:HH:mm} auto={r.Auto}"))}");
                return Task.FromResult(rows.Count == 3 && rows[2].Auto && !rows[1].Auto && !rows[0].Auto);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
}
