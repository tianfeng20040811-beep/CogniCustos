using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Real window 12-23: the date boxes read "2026-12-25" but not "12月25日", which is how the program itself writes a date. This reads the
/// program's own two ways ("12月25日 周五", "Fri 25 Dec"), with or without the weekday and the year. A weekday that does not fit the date
/// is not read: one of the two is wrong, and only the student knows which.
/// 12-24: and what a student types in a hurry: "28/12", "12/28", "28.12.2026", "28号", "明天", "tomorrow". "5/6" is two dates and is not read.
/// </summary>
public static partial class DateWords
{
    private static readonly string[] WithYear = ["yyyy年M月d日", "d MMM yyyy", "d MMMM yyyy", "MMM d yyyy", "MMMM d yyyy"];

    [GeneratedRegex(@"(?:周|星期)\s*([一二三四五六日天])|\b(mon|tue|wed|thu|fri|sat|sun)[a-z]*\b", RegexOptions.IgnoreCase)]
    private static partial Regex WeekdayWord();

    [GeneratedRegex(@"\b\d{4}\b|\d{4}年")]
    private static partial Regex YearWord();

    [GeneratedRegex(@"^(?<a>\d{1,2})[/.\-](?<b>\d{1,2})(?:[/.\-](?<y>\d{4}|\d{2}))?$")]
    private static partial Regex TwoNumbers();

    [GeneratedRegex(@"^(?<y>\d{4})[/.\-](?<b>\d{1,2})[/.\-](?<a>\d{1,2})$")]
    private static partial Regex YearFirst();

    [GeneratedRegex(@"^(?<d>\d{1,2})(?:日|st|nd|rd|th)$")]
    private static partial Regex DayOnly();

    /// <summary>Null when it is not one whole date. Without a year: this year's, or next year's when this year's is more than 60 days ago.</summary>
    public static DateTime? Read(string? text, DateTime today)
    {
        var words = (text ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim();
        DayOfWeek? weekday = null;
        if (WeekdayWord().Match(words) is { Success: true } named)
        {
            weekday = named.Groups[1].Success
                ? (DayOfWeek)("日一二三四五六".IndexOf(named.Groups[1].Value == "天" ? "日" : named.Groups[1].Value, StringComparison.Ordinal))
                : (DayOfWeek)Array.IndexOf(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], named.Groups[2].Value.ToLowerInvariant());
            words = words.Remove(named.Index, named.Length);
        }

        words = words.Replace("号", "日", StringComparison.Ordinal).Replace(",", " ", StringComparison.Ordinal).Replace("()", " ", StringComparison.Ordinal);
        var chinese = words.Contains('月');
        words = chinese ? string.Concat(words.Where(c => !char.IsWhiteSpace(c))) : string.Join(' ', words.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (words.Length == 0) return null;

        DateTime? day;
        if (Typed(string.Concat(words.Where(c => !char.IsWhiteSpace(c))).ToLowerInvariant(), today.Date) is { } typed) day = typed;
        else if (YearWord().IsMatch(words)) day = Parse(words);
        else
        {
            day = Parse(chinese ? $"{today.Year}年{words}" : $"{words} {today.Year}");
            // 29 February in a year without one is not a date; the next year is not tried for it
            if (day is { } d && d < today.Date.AddDays(-60)) day = Parse(chinese ? $"{today.Year + 1}年{words}" : $"{words} {today.Year + 1}");
        }

        return day is { } found && (weekday is null || found.DayOfWeek == weekday) ? found : null;
    }

    private static DateTime? Typed(string words, DateTime today)
    {
        switch (words)
        {
            case "今天" or "today": return today;
            case "明天" or "tomorrow" or "tmr": return today.AddDays(1);
            case "后天": return today.AddDays(2);
            case "大后天": return today.AddDays(3);
        }

        if (DayOnly().Match(words) is { Success: true } only)
        {
            var wanted = int.Parse(only.Groups["d"].Value, CultureInfo.InvariantCulture);
            var month = wanted >= today.Day ? today : today.AddDays(1 - today.Day).AddMonths(1);
            return Day(month.Year, month.Month, wanted);
        }

        if (YearFirst().Match(words) is { Success: true } first)
            return Day(int.Parse(first.Groups["y"].Value, CultureInfo.InvariantCulture), int.Parse(first.Groups["b"].Value, CultureInfo.InvariantCulture),
                int.Parse(first.Groups["a"].Value, CultureInfo.InvariantCulture));
        if (TwoNumbers().Match(words) is not { Success: true } two) return null;
        var (a, b) = (int.Parse(two.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(two.Groups["b"].Value, CultureInfo.InvariantCulture));
        if (a <= 12 && b <= 12 && a != b) return null; // the day first or the month first: only the student knows
        if (b > 12) (a, b) = (b, a);
        if (two.Groups["y"].Success)
        {
            var year = int.Parse(two.Groups["y"].Value, CultureInfo.InvariantCulture);
            return Day(year < 100 ? 2000 + year : year, b, a);
        }

        // without a year like the other ways: this year's, or next year's when this year's is more than 60 days ago
        return Day(today.Year, b, a) is { } near && near < today.AddDays(-60) ? Day(today.Year + 1, b, a) : Day(today.Year, b, a);
    }

    private static DateTime? Day(int year, int month, int day) =>
        year is >= 1900 and <= 2200 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day) : null;

    private static DateTime? Parse(string words) =>
        DateTime.TryParseExact(words, WithYear, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day.Date : null;
}
