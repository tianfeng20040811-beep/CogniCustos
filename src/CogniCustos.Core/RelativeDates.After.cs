using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>12-25, from unseen sentences: a day counted from another one that is said: 「元旦过后第一个周一」, "the first Monday after New Year's Day", 「下周一再过两天」.</summary>
public static partial class RelativeDates
{
    private static readonly Regex
        FirstAfterZh = new(@"(?<d>[^，,。；;、\s的是]{2,8}?)(?:过后|之后|以后|后)的?第(?<n>[一二三])个(?:周|星期|礼拜)(?<w>[一二三四五六日天])", Loose),
        FirstAfterEn = new(@"\b(?:on\s+)?(?:the\s+)?(?<n>first|second)\s+(?<w>" + EnDayName + @")\s+after\s+(?<d>(?:new\s+year['’]?s?(?:\s+day)?|christmas(?:\s+day)?|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?[a-z]{3,9})?|[a-z]{3,9}\s+\d{1,2}(?:st|nd|rd|th)?))\b", Loose),
        ThenDaysZh = new(@"(?<d>(?:下个?|这个?|本)?(?:周|星期|礼拜)[一二三四五六日天]|(?:\d{1,2}月)?\d{1,2}[号日])\s*再过\s*(?<n>\d{1,2}|[一两二三四五六七八九十])\s*天", Loose);

    internal static string AfterDay(string said, DateTime today)
    {
        said = FirstAfterZh.Replace(said, m => OneDay(m.Groups["d"].Value, today) is { } from
            ? Written(WeekdayAfter(from, ZhWeekday(m.Groups["w"].Value[0]), "一二三".IndexOf(m.Groups["n"].Value, StringComparison.Ordinal)), today) : m.Value);
        said = FirstAfterEn.Replace(said, m => OneDay(m.Groups["d"].Value, today) is { } from
            ? (m.Value.StartsWith("on ", StringComparison.OrdinalIgnoreCase) ? "on " : string.Empty)
              + WeekdayAfter(from, EnWeekday(m.Groups["w"].Value), m.Groups["n"].Value.StartsWith("s", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToString("d MMMM", CultureInfo.InvariantCulture) : m.Value);
        return ThenDaysZh.Replace(said, m => OneDay(m.Groups["d"].Value, today) is { } from && SpokenTimes.NumberIn(m.Groups["n"].Value) is > 0 and <= 60 and var n ? Written(from.AddDays(n), today) : m.Value);

        static string Written(DateTime day, DateTime today) => (day.Year == today.Year ? string.Empty : day.Year + "年") + $"{day.Month}月{day.Day}号";
    }

    private static DateTime? OneDay(string words, DateTime today) =>
        ImageEvents.DatesIn(Holidays.Dated(words, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var day] ? day : null;

    private static DateTime WeekdayAfter(DateTime from, int isoDay, int more)
    {
        var next = from.AddDays(1);
        while ((int)next.DayOfWeek != isoDay % 7) next = next.AddDays(1);
        return next.AddDays(7 * Math.Max(0, more));
    }
}
