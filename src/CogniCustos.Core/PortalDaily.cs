using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>What the daily read should do now (design 03, 3.12).</summary>
public enum PortalDailyStep { None, Read, RemindSignIn }

/// <summary>Everything <see cref="PortalDaily.Decide"/> needs, gathered by the service and the bridge.</summary>
public sealed record PortalDailyFacts(bool Ticked, bool HasSeed, PortalSessionState Session, bool JustSignedIn, bool ReadDoneToday,
    DateTimeOffset? ReadDoneAt, bool CancelledAutoToday, int FailedAutoToday, DateTimeOffset? LastFailedAutoAt,
    string? RemindedDay, int RemindCount, bool Busy);

/// <summary>
/// Design 03, F15: read once a day while the app is open, after 8:00, with the sign-in kept from last time; never sign in for the
/// student. A pure function, so every rule is a test (DR-3 to DR-6).
/// </summary>
public static class PortalDaily
{
    public const int Hour = 8, MaxAttempts = 3, MaxReminders = 3;
    public static readonly TimeSpan RetryGap = TimeSpan.FromMinutes(30);

    public static string DayText(DateTimeOffset at) => at.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static PortalDailyStep Decide(PortalDailyFacts f, DateTimeOffset now)
    {
        if (!f.Ticked || !f.HasSeed || f.Busy) return PortalDailyStep.None;
        if (f.ReadDoneToday || f.CancelledAutoToday) return PortalDailyStep.None;   // DR-3, DR-5 (a cancel stops today's)

        var afterHour = now.LocalDateTime.Hour >= Hour;
        if (f.Session != PortalSessionState.SignedIn)
        {
            // DR-6: once a day after 8:00, three times at most until a sign-in works
            return afterHour && f.RemindedDay != DayText(now) && f.RemindCount < MaxReminders
                ? PortalDailyStep.RemindSignIn
                : PortalDailyStep.None;
        }

        if (f.FailedAutoToday >= MaxAttempts) return PortalDailyStep.None;   // DR-5
        if (f.FailedAutoToday > 0 && f.LastFailedAutoAt is { } last && now - last < RetryGap) return PortalDailyStep.None;
        return afterHour || f.JustSignedIn ? PortalDailyStep.Read : PortalDailyStep.None;   // DR-4
    }
}

public sealed partial class PortalService
{
    private const string RemindDayKey = "auto.remind.day", RemindCountKey = "auto.remind.count";

    /// <summary>The read log's facts about today, plus the reminder count; the caller adds what only it knows.</summary>
    public PortalDailyFacts DailyFacts(bool ticked, bool hasSeed, string? seedHost, bool justSignedIn, DateTimeOffset now)
    {
        var today = PortalDaily.DayText(now);
        bool done = false, cancelled = false;
        DateTimeOffset? doneAt = null, lastFailed = null;
        var failed = 0;
        foreach (var (at, problem, trigger) in Log?.ReadsSince(now.LocalDateTime.Date) ?? [])
        {
            if (PortalDaily.DayText(at) != today) continue;
            if (problem is "none" or "partial" or "nothing-recognised")
            {
                done = true;
                doneAt = doneAt is { } d && d > at ? d : at;
            }
            else if (trigger == "auto" && problem == "cancelled") cancelled = true;
            else if (trigger == "auto" && problem is not ("expired" or "not-signed-in" or "busy"))
            {
                failed++;
                lastFailed = lastFailed is { } l && l > at ? l : at;
            }
        }

        var remindedDay = _ledger?.Value(RemindDayKey);
        var count = int.TryParse(_ledger?.Value(RemindCountKey), out var c) ? c : 0;
        return new PortalDailyFacts(ticked, hasSeed, LoginStatus(seedHost).State, justSignedIn, done, doneAt, cancelled, failed, lastFailed,
            remindedDay, count, IsBusy);
    }

    /// <summary>The sign-in card was shown today.</summary>
    public void DailyReminded(DateTimeOffset now)
    {
        if (_ledger is null) return;
        var count = int.TryParse(_ledger.Value(RemindCountKey), out var c) ? c : 0;
        _ledger.PutValue(RemindDayKey, PortalDaily.DayText(now), now);
        _ledger.PutValue(RemindCountKey, (count + 1).ToString(CultureInfo.InvariantCulture), now);
    }

    /// <summary>A sign-in worked: the reminders start again from none (DR-6).</summary>
    public void DailySignedIn(DateTimeOffset now) => _ledger?.PutValue(RemindCountKey, "0", now);
}

public sealed partial class PortalReadLog
{
    /// <summary>Each read started since the given local day: when, how it ended, and whether it was automatic.</summary>
    public IReadOnlyList<(DateTimeOffset At, string Problem, string Trigger)> ReadsSince(DateTime day)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT started_at, problem, trigger FROM portal_reads WHERE finished_at IS NOT NULL;";
            using var r = cmd.ExecuteReader();
            var list = new List<(DateTimeOffset, string, string)>();
            while (r.Read())
            {
                if (!DateTimeOffset.TryParse(r.GetString(0), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)) continue;
                if (at.LocalDateTime < day) continue;
                list.Add((at, r.GetString(1), r.IsDBNull(2) ? "manual" : r.GetString(2)));
            }

            return list;
        }
    }
}
