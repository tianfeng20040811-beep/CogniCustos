namespace CogniCustos.Core;

/// <summary>When a deadline is, whether it has passed, and by how many days (design 02, 3.0).</summary>
public static class Deadlines
{
    /// <summary>
    /// Work past its deadline by at most this many days is still planned (after the work on time); from
    /// the next day on it is not. The only place this number is written: the portal's rules refer to it.
    /// </summary>
    public const int LateDays = 7;

    /// <summary>A deadline with a time: that moment. A day only: the end of that day (the next midnight).</summary>
    public static DateTime Moment(DateOnly day, TimeOnly? time) =>
        time is { } at ? day.ToDateTime(at) : day.AddDays(1).ToDateTime(TimeOnly.MinValue);

    public static bool IsPast(DateOnly day, TimeOnly? time, DateTime now) => now >= Moment(day, time);

    /// <summary>Days between the due day and today; 0 for a deadline that passed earlier today. Check <see cref="IsPast"/> first.</summary>
    public static int DaysLate(DateOnly day, TimeOnly? time, DateTime now) =>
        IsPast(day, time, now) ? Math.Max(0, DateOnly.FromDateTime(now).DayNumber - day.DayNumber) : 0;
}
