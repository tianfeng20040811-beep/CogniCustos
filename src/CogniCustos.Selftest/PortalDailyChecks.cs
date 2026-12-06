using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 03 (8.1, F15): when the daily read runs, when it reminds, and that the record marks it automatic.</summary>
internal static partial class Program
{
    private static async Task PortalDailyChecksAsync()
    {
        await Check("portal-daily: reads after 8:00 once a day, retries twice 30 minutes apart, reminds once a day three times at most", () =>
        {
            var day = DateTime.Today;
            var at9 = new DateTimeOffset(day.AddHours(9));
            var at7 = new DateTimeOffset(day.AddHours(7));
            var ready = new PortalDailyFacts(true, true, PortalSessionState.SignedIn, false, false, null, false, 0, null, null, 0, false);
            var cases = new (string Name, PortalDailyFacts Facts, DateTimeOffset Now, PortalDailyStep Want)[]
            {
                ("ready after 8", ready, at9, PortalDailyStep.Read),
                ("before 8", ready, at7, PortalDailyStep.None),
                ("before 8 just signed in", ready with { JustSignedIn = true }, at7, PortalDailyStep.Read),
                ("not ticked", ready with { Ticked = false }, at9, PortalDailyStep.None),
                ("no address", ready with { HasSeed = false }, at9, PortalDailyStep.None),
                ("busy", ready with { Busy = true }, at9, PortalDailyStep.None),
                ("read today", ready with { ReadDoneToday = true }, at9, PortalDailyStep.None),
                ("cancelled today", ready with { CancelledAutoToday = true }, at9, PortalDailyStep.None),
                ("failed 10 min ago", ready with { FailedAutoToday = 1, LastFailedAutoAt = at9.AddMinutes(-10) }, at9, PortalDailyStep.None),
                ("failed 40 min ago", ready with { FailedAutoToday = 1, LastFailedAutoAt = at9.AddMinutes(-40) }, at9, PortalDailyStep.Read),
                ("failed three times", ready with { FailedAutoToday = 3, LastFailedAutoAt = at9.AddHours(-2) }, at9, PortalDailyStep.None),
                ("expired", ready with { Session = PortalSessionState.Expired }, at9, PortalDailyStep.RemindSignIn),
                ("expired before 8", ready with { Session = PortalSessionState.Expired }, at7, PortalDailyStep.None),
                ("reminded today", ready with { Session = PortalSessionState.Expired, RemindedDay = PortalDaily.DayText(at9) }, at9, PortalDailyStep.None),
                ("reminded three times", ready with { Session = PortalSessionState.SignedOut, RemindCount = 3 }, at9, PortalDailyStep.None),
            };
            var wrong = cases.Where(c => PortalDaily.Decide(c.Facts, c.Now) != c.Want).Select(c => c.Name).ToList();
            Console.WriteLine($"      {cases.Length - wrong.Count}/{cases.Length} right" + (wrong.Count > 0 ? ": wrong " + string.Join(", ", wrong) : ""));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("portal-daily: the record marks an automatic read and today's facts count it", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "portaldaily-" + Guid.NewGuid().ToString("N")[..6]);
            var rt = CogniCustosRuntime.Create(root);
            try
            {
                var log = rt.Portal.Log!;
                // 12-07: noon today, not the wall clock; "now - 50 minutes" was yesterday from 00:00 to 00:50, so the
                // failed automatic read did not count as today's and the check failed every night in that hour
                var now = new DateTimeOffset(DateTime.Today.AddHours(12));
                var failed = log.BeginRead("portal.invalid", now.AddMinutes(-50), null, "auto");
                log.FinishRead(failed, now.AddMinutes(-50), 0, 1, 0, PortalReadCounts.Zero, PortalReadProblem.Unreachable);
                var before = rt.Portal.DailyFacts(true, true, "portal.invalid", false, now);
                var done = log.BeginRead("portal.invalid", now.AddMinutes(-5), null, "manual");
                log.FinishRead(done, now.AddMinutes(-5), 3, 4, 2, PortalReadCounts.Zero, PortalReadProblem.None);
                var after = rt.Portal.DailyFacts(true, true, "portal.invalid", false, now);
                var triggers = log.ReadsSince(now.LocalDateTime.Date).Select(r => r.Trigger).ToList();
                rt.Portal.DailyReminded(now);
                var reminded = rt.Portal.DailyFacts(true, true, "portal.invalid", false, now);
                rt.Portal.DailySignedIn(now);
                var reset = rt.Portal.DailyFacts(true, true, "portal.invalid", false, now);
                Console.WriteLine($"      failed {before.FailedAutoToday}, done before {before.ReadDoneToday} after {after.ReadDoneToday}, triggers {string.Join(",", triggers)}, reminded {reminded.RemindCount} on {reminded.RemindedDay}, after sign-in {reset.RemindCount}");
                return Task.FromResult(before.FailedAutoToday == 1 && !before.ReadDoneToday && after.ReadDoneToday && triggers.Contains("auto") && triggers.Contains("manual")
                                       && reminded.RemindCount == 1 && reminded.RemindedDay == PortalDaily.DayText(now) && reset.RemindCount == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });
    }
}
