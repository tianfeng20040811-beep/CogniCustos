using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// A task's due text as the program reads it: a day, and a clock time when one was given. Shared by the
/// study plan (design 02) and the portal (design 03); 03 adds Format and WithDate here, not a second copy.
/// </summary>
public static class TaskDue
{
    /// <summary>
    /// "2026-12-14" is a day; "2026-12-14 23:59" is a day with a time. A time of 00:00 counts as no
    /// time (the way the planner always read it): a date-only deadline ends when that day ends.
    /// </summary>
    public static bool TryParse(string? due, out DateOnly day, out TimeOnly? time)
    {
        day = default;
        time = null;
        if (string.IsNullOrWhiteSpace(due)) return false;
        if (!DateTime.TryParse(due, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return false;

        day = DateOnly.FromDateTime(at);
        if (due.Trim().Length > 10 && at.TimeOfDay != TimeSpan.Zero) time = TimeOnly.FromTimeSpan(at.TimeOfDay);
        return true;
    }
}
