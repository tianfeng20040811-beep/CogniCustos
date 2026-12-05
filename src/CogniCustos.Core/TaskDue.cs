using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// A task's due text as the program reads it: a day, and a clock time when one was given. Shared by the
/// study plan (design 02) and the portal (design 03); 03 adds Format and WithDate here, not a second copy.
/// </summary>
public static partial class TaskDue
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

/// <summary>Writing a due text back (design 03, TM-1, TM-7).</summary>
public static partial class TaskDue
{
    /// <summary>"2026-12-09" or "2026-12-09 23:59"; null without a date.</summary>
    public static string? Format(string? date, string? time)
    {
        if (string.IsNullOrWhiteSpace(date)) return null;
        var day = date.Trim();
        return string.IsNullOrWhiteSpace(time) ? day : $"{day} {time.Trim()}";
    }

    /// <summary>A new day with the old clock time kept (the tasks page has a date picker only); null clears it.</summary>
    public static string? WithDate(string? oldDue, DateOnly? newDay)
    {
        if (newDay is not { } day) return null;
        var date = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return TaskDue.TryParse(oldDue, out _, out var time) && time is { } at
            ? $"{date} {at.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}"
            : date;
    }
}
