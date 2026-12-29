using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 47, 3-4 R6: how far a period the student named ("下周", "两周内", "next Friday") reaches from today, so that a
/// request the usual 7 days cannot hold and 14 can is planned for 14.
/// </summary>
public static partial class StudyPlanner
{
    private const string ZhCount = "一二两三四五六七八九十";

    /// <summary>
    /// "两周内", "接下来三个星期", "10 天内", "two weeks", "the next 10 days": two weeks or more, or eight days or more. Not a point
    /// in time ("两周后", "in 10 days' time" reads as the days before it, which is what to plan) and not a repeat ("每两周").
    /// </summary>
    private const string LongPeriod =
        @"(?<![每第\d.])(?:接下来的?|未来的?|往后|今后|这)?\s*(?:(?:[2-9]|1\d|[二两三四五六七八九十])\s*(?:个)?\s*(?:周|星期|礼拜)|(?:[89]|[1-9]\d|[八九十]|十[" + ZhCount + @"]|[二三]十)\s*天)"
        + @"(?:之内|以内|内|里)?(?![" + "一二三四五六日天" + @"\d]|\s*(?:以?后|以?前|之后|之前|一次))"
        + @"|(?<!\bevery\s)\b(?:(?:the\s+)?(?:next|coming)\s+)?(?:(?:[2-9]|two|three|four)\s+weeks|(?:[89]|[1-9]\d|eight|nine|ten|eleven|twelve|thirteen|fourteen)\s+days)\b(?!\s+(?:ago|later|after))"
        + @"|\bfortnight\b|\b(?:2|dua)\s+minggu\b";

    private static readonly Regex LongPeriodParts = R(
        @"(?<n>\d+|[一二两三四五六七八九十]+|two|three|four|eight|nine|ten|eleven|twelve|thirteen|fourteen|dua)\s*(?:个)?\s*(?<u>周|星期|礼拜|天|weeks|days|minggu)");

    /// <summary>
    /// The days from today, today counted, up to the end of <paramref name="period"/>; null when it cannot be told
    /// ("假期", "考试周") or is over. Weeks start on Monday; "next Friday" is next week's.
    /// </summary>
    public static int? DaysTo(string? period, DateOnly today)
    {
        var said = (period ?? string.Empty).Trim().ToLowerInvariant();
        if (said.Length == 0) return null;
        int? Until(DateOnly day) => day < today ? null : day.DayNumber - today.DayNumber + 1;
        var sunday = today.AddDays((7 - (int)today.DayOfWeek) % 7); // this week's
        var month = new DateOnly(today.Year, today.Month, 1);

        // "30 December to 7 January", 「12月30日到1月7日」 (12-25): up to its last day
        var from = today.ToDateTime(TimeOnly.MinValue);
        if ((ImageEvents.MonthDayRange(said, from) ?? ImageEvents.MonthToMonth(said, from)) is [_, var (_, last)]) return Until(DateOnly.FromDateTime(last));

        if (LongPeriodParts.Match(said) is { Success: true } long_ && Count(long_.Groups["n"].Value) is { } n)
            return long_.Groups["u"].Value is "天" or "days" ? n : n * 7;
        if (said.Contains("fortnight", StringComparison.Ordinal)) return 14;

        // a day: "下周三", "12月30日", "明天", "next Friday"
        if (RelativeDates.TryResolve(said, today.ToDateTime(TimeOnly.MinValue), out var date)) return Until(DateOnly.FromDateTime(date));

        if (said.StartsWith("下下", StringComparison.Ordinal)) return Until(sunday.AddDays(14));
        if (Regex.IsMatch(said, @"^下个?(?:周|星期|礼拜)|^next week|^minggu depan")) return Until(sunday.AddDays(7));
        if (said.Contains("周末", StringComparison.Ordinal) || said.Contains("weekend", StringComparison.Ordinal) || said == "hujung minggu")
            return Until(said.StartsWith("next", StringComparison.Ordinal) ? sunday.AddDays(7) : sunday);
        if (said is "这个月" or "这月" or "本月" or "月底" or "this month") return Until(month.AddMonths(1).AddDays(-1));
        if (said is "下个月" or "下月" or "next month") return Until(month.AddMonths(2).AddDays(-1));
        if (Regex.Match(said, @"^(\d{1,2})\s*月$") is { Success: true } named
            && int.TryParse(named.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12)
            return Until(new DateOnly(m < today.Month ? today.Year + 1 : today.Year, m, 1).AddMonths(1).AddDays(-1));
        return null;
    }

    /// <summary>The days a request needs: 14 when 7 cannot hold the period it names and 14 can; null: as usual.</summary>
    public static int? DaysAsked(string? period, DateOnly today) =>
        DaysTo(period, today) is > PlanDays and <= LongPlanDays ? LongPlanDays : null;

    private static int? Count(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : text switch
    {
        "two" or "dua" or "二" or "两" => 2,
        "three" => 3,
        "four" => 4,
        "eight" => 8,
        "nine" => 9,
        "ten" => 10,
        "eleven" => 11,
        "twelve" => 12,
        "thirteen" => 13,
        "fourteen" => 14,
        _ => ZhNumber(text),
    };

    /// <summary>"八" 8, "十" 10, "十四" 14, "二十" 20.</summary>
    private static int? ZhNumber(string text)
    {
        int Digit(char c) => c == '两' ? 2 : "零一二三四五六七八九".IndexOf(c);
        var ten = text.IndexOf('十');
        if (ten < 0) return text.Length == 1 && Digit(text[0]) > 0 ? Digit(text[0]) : null;
        var tens = ten == 0 ? 1 : Digit(text[0]);
        var ones = ten == text.Length - 1 ? 0 : Digit(text[^1]);
        return tens > 0 && ones >= 0 ? tens * 10 + ones : null;
    }
}
