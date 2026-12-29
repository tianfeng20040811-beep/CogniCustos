using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// Design 25, S4 (R10, R11): the one way the program's sentences write a date and a time. Chinese "12月18日 周五 19:00–20:00",
/// English "Fri 18 Dec, 19:00–20:00": 24-hour clock, an en dash with no spaces between start and end, never "12/18" (a student who
/// copies it back would have the slash read as day/month), never am/pm or 上午下午. A day that is not this year and not within the
/// next 180 days carries its year ("2027年1月5日" / "5 Jan 2027"). The language is the answer's (<see cref="PromptLanguage.AnswerCode"/>)
/// unless a caller that writes card or button text passes the interface language.
/// </summary>
public static class AnswerDates
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>R11: a day of another year within this many days ahead is written without its year (design 40 R2 uses the same line).</summary>
    public const int NoYearDays = 180;

    /// <summary>R11: the year is written for a day not this year and not within the next 180 days.</summary>
    public static bool NeedsYear(DateTime day, DateTime today) =>
        day.Year != today.Year && !(day.Date > today.Date && day.Date <= today.Date.AddDays(NoYearDays));

    /// <summary>R10: "12月18日 周五" / "Fri 18 Dec", counted from the turn's today.</summary>
    public static string Day(DateTime day) => Day(day, TurnClock.Today);

    public static string Day(DateTime day, DateTime today, string? code = null) => Ms(code)
        ? MalayDates.Day(day, NeedsYear(day, today))
        : En(code)
        ? $"{day.ToString("ddd", Invariant)} {Date(day, today, "en")}"
        : $"{Date(day, today, "zh")} {RelativeDates.ZhWeekdays[(int)day.DayOfWeek]}";

    /// <summary>R11: the day without its weekday, "12月18日" / "18 Dec" (with the year when R11 asks for it).</summary>
    public static string Date(DateTime day, DateTime today, string? code = null) => Date(day, today, code, false);

    /// <summary>C02, T30: <paramref name="withYear"/> writes the year whatever R11 says, when the year is the question.</summary>
    public static string Date(DateTime day, DateTime today, string? code, bool withYear) => Ms(code)
        ? MalayDates.Date(day, withYear || NeedsYear(day, today))
        : En(code)
        ? day.ToString(withYear || NeedsYear(day, today) ? "d MMM yyyy" : "d MMM", Invariant)
        : (withYear || NeedsYear(day, today) ? $"{day.Year}年" : "") + $"{day.Month}月{day.Day}日";

    /// <summary>A clock time as "19:00" (24-hour).</summary>
    public static string Clock(DateTime at) => at.ToString("HH:mm", Invariant);

    public static string Clock(TimeSpan at) => $"{(int)at.TotalHours % 24:00}:{at.Minutes:00}";

    /// <summary>"19:00–20:00" with U+2013 and no spaces; only the start when there is no end.</summary>
    public static string Range(string start, string? end) => string.IsNullOrEmpty(end) ? start : $"{start}–{end}";

    /// <summary>R10: a day with its time or "全天" / "all day": "12月18日 周五 19:00–20:00", "Fri 18 Dec, 19:00–20:00".</summary>
    public static string When(DateTime day, string? start, string? end, bool allDay, DateTime? today = null, string? code = null)
    {
        var en = En(code);
        var time = allDay || string.IsNullOrEmpty(start) ? (Ms(code) ? "sepanjang hari" : en ? "all day" : "全天") : Range(start, end);
        return Day(day, today ?? TurnClock.Today, code) + (en ? ", " : " ") + time;
    }

    /// <summary>R11: when something happened, without a weekday: "12月18日 14:05" / "18 Dec, 14:05".</summary>
    public static string Stamp(DateTime at, DateTime? today = null, string? code = null) =>
        Date(at, today ?? TurnClock.Today, code) + (En(code) ? ", " : " ") + Clock(at);

    // design 49, 5-2 R5: "en" is also what a Malay turn counts as (PromptLanguage.Code), so an "en" passed along is Malay in one
    private static bool Ms(string? code) => En(code) && PromptLanguage.AnswerMalay;

    private static bool En(string? code) => (code ?? PromptLanguage.AnswerCode) == "en";
}
