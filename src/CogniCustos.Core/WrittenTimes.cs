using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The times of a mail or a notice whose half of the day is a word ("晚上7:00", "下午2点到4点", "8.30 malam", "7:00 in the evening",
/// "12 noon"), written on the 24-hour clock before <see cref="InfoKeywords.FindTime(string)"/> reads them. That reader takes the digits
/// at their face: "晚上7:00" went into the calendar at 07:00 and "下午2点15分" at 14:00.
/// </summary>
internal static class WrittenTimes
{
    private const string Half = "凌晨|早上|早晨|清晨|上午|中午|下午|傍晚|今晚|明晚|晚上|晚间|夜里|夜间|半夜|深夜|午夜";
    private const string To = @"\s*(?:-|–|—|~|～|到|至)+\s*";

    private const string Past = @"半|一刻|三刻|\d{1,2}\s*分|\d{2}(?!\d|\s*[人个名位元块张份页题分])|[零一二三四五六七八九十]{1,3}\s*分|" + SpokenTimes.MinuteWords;
    private const string Hour = @"\d{1,2}|[一二两三四五六七八九十]{1,3}";

    /// <summary>
    /// "晚上7:00", "下午2:30-4:30", "下午两点半", "下午2点15分", "9点到11点", "上午9时30分"; a time with no half of the day is taken only when it
    /// is written with 点 and has minutes or an end.
    /// </summary>
    private static readonly Regex Chinese = new(
        $@"(?<![\d第])(?<p1>{Half})?\s*(?<!\d)(?<h1>{Hour})\s*(?:(?<c1>[:：])\s*(?<m1>\d{{2}})(?!\d)|[点點时時](?<m1>{Past})?(?:整|钟)?)"
        + $@"(?:{To}(?<p2>{Half})?\s*(?<h2>{Hour})\s*(?:[:：]\s*(?<m2>\d{{2}})(?!\d)|[点點时時](?<m2>{Past})?(?:整|钟)?))?", RegexOptions.Compiled);

    /// <summary>"7:00 in the evening", "2:00 - 4:00 in the afternoon", "8 at night" (with "at" before it the time is read below).</summary>
    private static readonly Regex EnglishHalf = new(
        @"(?<![\d:.])(?:(?<h1>\d{1,2})(?:[:.](?<m1>\d{2}))?\s*(?:-|–|—|to|until|till)\s*)?(?<h2>\d{1,2})(?:[:.](?<m2>\d{2}))?\s*(?:o'?clock\s*)?(?:in\s+the\s+(?<p>morning|afternoon|evening)|at\s+(?<p>night))\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string MalayHalf = @"pagi|tengah\s?hari|petang|malam";

    /// <summary>"pukul 14.00", "jam 9.00 - 11.00": the word says it is a time, so the dot is a colon.</summary>
    private static readonly Regex MalayDotted = new(
        @"\b(?<w>jam|pukul)\s*(?<h1>\d{1,2})\.(?<m1>\d{2})(?!\d)(?:\s*(?:-|–|—|hingga|sehingga|sampai)\s*(?<h2>\d{1,2})\.(?<m2>\d{2})(?!\d))?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>"1500 hrs", "0900 - 1100 hrs".</summary>
    private static readonly Regex Hrs = new(
        @"(?<!\d)(?:(?<h1>[01]\d|2[0-3])(?<m1>[0-5]\d)\s*(?:hrs?\b\.?)?\s*(?:-|–|—|to)\s*)?(?<h2>[01]\d|2[0-3])(?<m2>[0-5]\d)\s*hrs?\b(?!\s+of\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Midnight = new(@"(?<![\d:.])12(?:[:.]00)?\s*(?:mid-?night)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MalayMidnight = new(@"(?<![\d:.])12(?:[:.]\d{2})?\s*(?:tengah\s+)?malam\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BareNoon = new(@"(?<!\d\s*)\bnoon\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex InWords = new(@"(?:pagi|tengah\s?hari|petang|malam|noon|nn|morning|afternoon|evening|night|tonight)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Counted = new(@"(?:以下|如下|下列|以上|上述|这|那|第|共|其中|每|几)(?:\s|个|条|项)*$", RegexOptions.Compiled);

    /// <summary>The text with those times as HH:mm or HH:mm-HH:mm; a time that cannot be told is taken out, the rest is as it was.</summary>
    public static string OnTheClock(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var t = Chinese.Replace(text, m =>
        {
            var half = m.Groups["p1"].Success;
            var minutes = m.Groups["m1"].Success;
            var span = m.Groups["h2"].Success;
            var colon = m.Groups["c1"].Success;
            // 「9点」 on its own, 「以下3点要求」, 「晚上12点」 and 「中午1点」 have their rules in FindTime
            if (!half && (colon || (!minutes && !span) || Counted.IsMatch(text[..m.Index]))) return m.Value;
            if (!half && !char.IsAsciiDigit(m.Groups["h1"].Value[0]) && !span) return m.Value;
            // a word that does not fit its time ("凌晨12:30") leaves none: the digits alone would be read as another time
            return Span(m) is { } clock ? $" {Said(clock)} " : colon ? " " : m.Value;
        });
        t = EnglishHalf.Replace(t, m =>
        {
            var am = m.Groups["p"].Value.StartsWith("m", StringComparison.OrdinalIgnoreCase) ? " am" : " pm";
            string One(string n) => $"{m.Groups["h" + n].Value}:{(m.Groups["m" + n].Success ? m.Groups["m" + n].Value : "00")}";
            return (m.Groups["h1"].Success ? One("1") + " - " : "") + One("2") + am;
        });
        t = Midnight.Replace(t, "23:59");   // like 「晚上12点」: the end of the day it is written with
        t = MalayMidnight.Replace(t, " ");  // "12 malam" may be either end of a day
        t = MalayDotted.Replace(t, m =>
        {
            // a half of the day after it is read below; without one, 1 to 6 o'clock is not told
            if (InWords.Match(t, m.Index + m.Length) is { Success: true } word && t[(m.Index + m.Length)..word.Index].Trim().Length == 0) return m.Value;
            return $"{m.Groups["w"].Value} {m.Groups["h1"].Value}:{m.Groups["m1"].Value}" + (m.Groups["h2"].Success ? $"-{m.Groups["h2"].Value}:{m.Groups["m2"].Value}" : "");
        });
        t = Hrs.Replace(t, m => (m.Groups["h1"].Success ? $"{m.Groups["h1"].Value}:{m.Groups["m1"].Value}-" : "") + $"{m.Groups["h2"].Value}:{m.Groups["m2"].Value}");
        var from = 0;
        foreach (var (said, start, end) in SpokenTimes.FindAll(t))
        {
            if (!InWords.IsMatch(said)) continue;
            var at = t.IndexOf(said, from, StringComparison.Ordinal);
            if (at < 0) continue;
            var clock = Said(end is null ? start : start + "-" + end);
            // "12 noon - 2pm": the 12 keeps its half, or the range would take it from the other end only
            if (end is null && start == "12:00") clock = "12:00 pm";
            t = t[..at] + clock + t[(at + said.Length)..];
            from = at + clock.Length;
        }

        return BareNoon.Replace(t, "12:00 pm");
    }

    /// <summary>1 to 6 o'clock in the morning keeps an "am": the digits alone would be read as a time with no half of the day.</summary>
    private static string Said(string clock) => string.Join("-", clock.Split('-').Select(c => c[0] == '0' && c[1] is >= '1' and <= '6' ? c + " am" : c));

    private static string? Span(Match m)
    {
        var (m1, m2) = (Minutes(m.Groups["m1"]), Minutes(m.Groups["m2"]));
        var p1 = m.Groups["p1"].Value;
        if (Number(m.Groups["h1"].Value) is not { } h1 || On24(p1, h1, m1) is not { } start) return null;
        if (!m.Groups["h2"].Success) return start;
        var own = m.Groups["p2"].Success;
        if (Number(m.Groups["h2"].Value) is not { } h2 || On24(own ? m.Groups["p2"].Value : p1, h2, m2, own ? null : start) is not { } end) return null;
        // 「上午11点到1点」, 「11点到1点」
        if (!own && string.CompareOrdinal(end, start) <= 0 && h2 < 12) end = $"{h2 + 12:00}:{m2}";
        return string.CompareOrdinal(start, end) < 0 ? start + "-" + end : null;
    }

    /// <summary>The hour on the 24-hour clock; null when the word and the hour do not fit, and for 1 to 6 o'clock with no word.</summary>
    private static string? On24(string half, int hour, string minute, string? after = null)
    {
        if (!int.TryParse(minute, NumberStyles.None, CultureInfo.InvariantCulture, out var min) || min > 59 || hour > 24) return null;
        if (hour == 24) return min == 0 ? "23:59" : null;
        int? read = half switch
        {
            "" => after is null && hour is >= 1 and <= 6 ? null : hour,
            "凌晨" => hour < 12 ? hour : null,
            "早上" or "早晨" or "清晨" or "上午" => hour <= 12 ? hour : null,
            "中午" => hour is 11 or 12 ? hour : hour is 1 or 2 && after is not null ? hour + 12 : null,
            "下午" or "傍晚" => hour < 12 ? hour + 12 : hour,
            "夜里" or "夜间" or "半夜" or "深夜" or "午夜" when hour is >= 1 and <= 6 => hour,
            _ => hour switch { 12 => min == 0 ? 24 : null, < 12 and > 0 => hour + 12, > 12 => hour, _ => null },
        };
        return read is not { } h ? null : h == 24 ? "23:59" : $"{h:00}:{min:00}";
    }

    private static string Minutes(Group g)
    {
        if (!g.Success) return "00";
        var v = g.Value.Replace("分", string.Empty).Trim();
        return v switch { "半" => "30", "一刻" => "15", "三刻" => "45", _ => Number(v.Length == 2 ? v.TrimStart('零', '〇') : v)?.ToString("00", CultureInfo.InvariantCulture) ?? "99" };
    }

    private static int? Number(string text)
    {
        var s = text.Trim();
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
        static int Digit(char c) => c == '两' ? 2 : "零一二三四五六七八九".IndexOf(c);
        var ten = s.IndexOf('十');
        if (ten < 0) return s.Length == 1 && Digit(s[0]) >= 0 ? Digit(s[0]) : null;
        var tens = ten == 0 ? 1 : ten == 1 ? Digit(s[0]) : -1;
        var ones = s.Length == ten + 1 ? 0 : s.Length == ten + 2 ? Digit(s[^1]) : -1;
        return tens < 1 || ones < 0 ? null : tens * 10 + ones;
    }
}
