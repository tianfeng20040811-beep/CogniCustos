using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The dates of a mail or a notice written in figures with the day first, as in Malaysia ("18/12/2026", "18.12.2026", "18-12-26",
/// "Fri 18/12", "Date: 18/12"). Day and month are swapped only when day/month is no date, or when the weekday beside it fits only
/// the other order (small fix X1 of the second round). A date with no year needs a weekday or a label: "18/12" may be a mark.
/// </summary>
internal static class WrittenDates
{
    private const string Days = "mon(?:day)?|tue(?:s|sday)?|wed(?:nesday)?|thu(?:r|rs|rsday)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?|isnin|selasa|rabu|khamis|jumaat|sabtu|ahad|(?:星期|周|礼拜)[一二三四五六日天]";

    private static readonly Regex Figures = new(
        $@"(?:(?<label>\b(?:date|tarikh|deadline|due(?:\s+date)?)\s*[:：]|(?:日期|时间|截止(?:日期|时间)?)\s*[:：])\s*)?(?:(?<![\p{{L}}])(?<w1>{Days})(?![A-Za-z])[\s,，(（]*)?"
        + $@"(?<![\d./-])(?<a>\d{{1,2}})(?<s>[/.-])(?<b>\d{{1,2}})(?:\k<s>(?<y>20\d{{2}}|\d{{2}}))?(?![\d/]|[.-]\d)(?:[\s,，]*[(（]?\s*(?<w2>{Days})(?![A-Za-z]))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Each date with the words it was written as and where. <paramref name="noYear"/> gives the date of a month and a day.</summary>
    public static IEnumerable<(DateTime Date, string Matched, int Index)> Read(string text, DateTime reference, Func<int, int, DateTime?> noYear)
    {
        foreach (Match m in Figures.Matches(text))
        {
            var weekday = m.Groups["w1"].Success ? m.Groups["w1"].Value : m.Groups["w2"].Success ? m.Groups["w2"].Value : null;
            var slash = m.Groups["s"].Value == "/";
            int? year = null;
            if (m.Groups["y"].Success)
            {
                var y = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
                if (y < 100)
                {
                    // "1.2.26" may be a version; "18/12/26" is this year's, the last or the next one's
                    if (!slash || Math.Abs(2000 + y - reference.Year) > 1) continue;
                    y += 2000;
                }

                year = y;
            }
            else if (!slash || (weekday is null && !m.Groups["label"].Success)) continue;

            var a = int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture);
            var b = int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture);
            var dayFirst = On(year, b, a);
            var monthFirst = On(year, a, b);
            var date = dayFirst ?? monthFirst;
            if (weekday is not null && dayFirst is { } one && monthFirst is { } two && one.DayOfWeek != DayOf(weekday) && two.DayOfWeek == DayOf(weekday)) date = two;
            if (date is not { } found) continue;
            var end = m.Groups["y"].Success ? m.Groups["y"] : m.Groups["b"];
            yield return (found, text[m.Groups["a"].Index..(end.Index + end.Length)], m.Groups["a"].Index);
        }

        DateTime? On(int? year, int month, int day) =>
            month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year ?? 2024, month) ? null : year is { } y ? new DateTime(y, month, day) : noYear(month, day);
    }

    private static DayOfWeek DayOf(string word)
    {
        var w = word.ToLowerInvariant();
        if (w[0] > 127) return (DayOfWeek)("日一二三四五六".IndexOf(w[^1] == '天' ? '日' : w[^1]));
        return w[..3] switch
        {
            "mon" or "isn" => DayOfWeek.Monday, "tue" or "sel" => DayOfWeek.Tuesday, "wed" or "rab" => DayOfWeek.Wednesday,
            "thu" or "kha" => DayOfWeek.Thursday, "fri" or "jum" => DayOfWeek.Friday, "sat" or "sab" => DayOfWeek.Saturday, _ => DayOfWeek.Sunday,
        };
    }
}
