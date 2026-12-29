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

    /// <summary>
    /// 12-24: a deadline the portal gives as 00:00 (Moodle's "12 December 2026, 12:00 AM") is over when the day before ends. As a
    /// task it is that day at 23:59, like 「晚上12点」 and 24:00 in a mail: a due text of 00:00 reads as the whole day
    /// (<see cref="TryParse"/>), and the student would think there is one more day. Any other value stays as it is.
    /// </summary>
    public static (string? Day, string? Time) BeforeMidnight(string? day, string? time) =>
        time?.Trim() == "00:00" && DateOnly.TryParseExact(day?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
            && on > DateOnly.MinValue
            ? (on.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "23:59")
            : (day, time);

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
