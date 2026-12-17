using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Times the way a student says them ("下午两点到四点", "晚上八点半", "14点", "2-4pm"), worked out in
/// code as HH:mm. F2, 2026-11-28: asked for "下周三下午两点到四点", qwen2.5:3b proposed 13:00–15:00 in
/// two of three runs. Only a time that says which half of the day it is in is converted ("下午",
/// "pm", or an hour from 13 up): "两点" alone could be 02:00 or 14:00, so it stays as the student said it.
/// </summary>
public static class SpokenTimes
{
    private const string Period = "凌晨|早上|早晨|上午|中午|下午|傍晚|晚上";
    private const string Hour = @"\d{1,2}|[零一二两三四五六七八九十]{1,3}";
    private const string Minute = @"半|一刻|三刻|\d{1,2}(?:\s*分)?|[零一二三四五六七八九十]{1,3}\s*分";

    private static readonly Regex Zh = new(
        $@"(?<p1>{Period})?\s*(?<h1>{Hour})\s*[点时](?<m1>{Minute})?"
        + $@"(?:\s*(?:到|至|-|~|～|—|－)\s*(?<p2>{Period})?\s*(?<h2>{Hour})\s*[点时](?<m2>{Minute})?)?",
        RegexOptions.CultureInvariant);

    private static readonly Regex En = new(
        @"(?<![\d:])(?:(?<h1>\d{1,2})(?::(?<m1>\d{2}))?\s*(?<a1>[ap]\.?m\.?)?\s*(?:-|–|~|to)\s*(?<h2>\d{1,2})(?::(?<m2>\d{2}))?\s*(?<a2>[ap]\.?m\.?)"
        + @"|(?<h3>\d{1,2})(?::(?<m3>\d{2}))?\s*(?<a3>[ap]\.?m\.?))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Every time, or time span, in the text that can be converted, in order.</summary>
    public static IReadOnlyList<(string Text, string Start, string? End)> FindAll(string? text)
    {
        var found = new List<(int Index, string Text, string Start, string? End)>();
        if (string.IsNullOrWhiteSpace(text)) return [];
        foreach (Match m in Zh.Matches(text))
        {
            if (TryReadZh(m, out var start, out var end)) found.Add((m.Index, m.Value.Trim(), start, end));
        }

        foreach (Match m in En.Matches(text))
        {
            if (TryReadEn(m, out var start, out var end)) found.Add((m.Index, m.Value.Trim(), start, end));
        }

        return found.OrderBy(f => f.Index).Select(f => (f.Text, f.Start, f.End)).ToList();
    }

    /// <summary>One spoken time as the whole value ("下午两点", "2:30 pm") becomes HH:mm; anything else stays as it was.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var v = value.Trim();
        var all = FindAll(v);
        return all.Count == 1 && all[0].End is null && all[0].Text.Length == v.Length ? all[0].Start : value;
    }

    /// <summary>
    /// The line the runtime adds after the student's message, next to the dates (see
    /// <see cref="RelativeDates.Hint"/>): each time or span with its HH:mm. Empty when there is none.
    /// </summary>
    public static string Hint(string? message)
    {
        var found = FindAll(message).Distinct().ToList();
        if (found.Count == 0) return string.Empty;
        var parts = found.Select(f => f.End is null ? $"{f.Text} → {f.Start}" : $"{f.Text} → {f.Start}–{f.End}");
        return "（时间换算：" + string.Join("；", parts) + "）";
    }

    private static bool TryReadZh(Match m, out string start, out string? end)
    {
        start = string.Empty;
        end = null;
        var p1 = m.Groups["p1"].Success ? m.Groups["p1"].Value : null;
        if (Number(m.Groups["h1"].Value) is not { } h1 || Minutes(m.Groups["m1"]) is not { } m1) return false;
        if (Hour24(p1, h1) is not { } s) return false;
        start = Clock(s, m1);
        if (!m.Groups["h2"].Success) return true;

        var p2 = m.Groups["p2"].Success ? m.Groups["p2"].Value : p1; // "下午两点到四点": the end is in the afternoon too
        if (Number(m.Groups["h2"].Value) is not { } h2 || Minutes(m.Groups["m2"]) is not { } m2) return false;
        if (Hour24(p2, h2) is not { } e) return false;
        if (!m.Groups["p2"].Success && e * 60 + m2 <= s * 60 + m1 && e + 12 < 24) e += 12; // "上午十一点到一点"
        if (e * 60 + m2 <= s * 60 + m1) return false;
        end = Clock(e, m2);
        return true;
    }

    private static bool TryReadEn(Match m, out string start, out string? end)
    {
        start = string.Empty;
        end = null;
        if (m.Groups["h3"].Success)
        {
            if (!Half(m.Groups["h3"].Value, m.Groups["m3"], m.Groups["a3"].Value, out var h, out var min)) return false;
            start = Clock(h, min);
            return true;
        }

        var endHalf = m.Groups["a2"].Value;
        var startHalf = m.Groups["a1"].Success ? m.Groups["a1"].Value : endHalf; // "2-4pm"
        if (!Half(m.Groups["h1"].Value, m.Groups["m1"], startHalf, out var sh, out var sm)) return false;
        if (!Half(m.Groups["h2"].Value, m.Groups["m2"], endHalf, out var eh, out var em)) return false;
        if (!m.Groups["a1"].Success && sh * 60 + sm >= eh * 60 + em) sh -= 12; // "11-1pm" starts at 11:00
        if (sh < 0 || sh * 60 + sm >= eh * 60 + em) return false;
        start = Clock(sh, sm);
        end = Clock(eh, em);
        return true;
    }

    /// <summary>12-hour time with am / pm to 24-hour; false for "13pm" or a minute past 59.</summary>
    private static bool Half(string hourText, Group minuteGroup, string half, out int hour, out int minute)
    {
        hour = 0;
        minute = minuteGroup.Success ? int.Parse(minuteGroup.Value, CultureInfo.InvariantCulture) : 0;
        if (!int.TryParse(hourText, NumberStyles.None, CultureInfo.InvariantCulture, out var h) || h is < 1 or > 12 || minute > 59) return false;
        var pm = half.StartsWith('p') || half.StartsWith('P');
        hour = pm ? (h == 12 ? 12 : h + 12) : (h == 12 ? 0 : h);
        return true;
    }

    /// <summary>
    /// The hour on a 24-hour clock, or null when it cannot be told: no period word and an hour below
    /// 13 ("两点"), or an hour that does not fit the period ("晚上十二点", "上午十五点").
    /// </summary>
    private static int? Hour24(string? period, int h)
    {
        if (h > 23) return null;
        return period switch
        {
            null => h >= 13 ? h : null,
            "下午" or "傍晚" or "晚上" => h is >= 1 and <= 11 ? h + 12 : (h >= 13 ? h : null),
            "中午" => h == 12 ? 12 : (h is >= 1 and <= 2 ? h + 12 : null),
            _ => h <= 12 ? h : null, // 凌晨 / 早上 / 早晨 / 上午
        };
    }

    private static int? Minutes(Group g)
    {
        if (!g.Success) return 0;
        var v = g.Value.Replace("分", string.Empty).Trim();
        int? minutes = v switch { "半" => 30, "一刻" => 15, "三刻" => 45, _ => Number(v) };
        return minutes is >= 0 and <= 59 ? minutes : null;
    }

    /// <summary>"14", "两", "十一", "二十三" as a number; null when it is not one.</summary>
    private static int? Number(string text)
    {
        var s = text.Trim();
        if (s.Length == 0) return null;
        if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return n;
        static int Digit(char c) => c == '两' ? 2 : "零一二三四五六七八九".IndexOf(c);
        var ten = s.IndexOf('十');
        if (ten < 0) return s.Length == 1 && Digit(s[0]) >= 0 ? Digit(s[0]) : null;
        var tens = ten == 0 ? 1 : ten == 1 && Digit(s[0]) > 0 ? Digit(s[0]) : -1;
        var rest = s[(ten + 1)..];
        var ones = rest.Length == 0 ? 0 : rest.Length == 1 && Digit(rest[0]) >= 0 ? Digit(rest[0]) : -1;
        return tens < 0 || ones < 0 ? null : tens * 10 + ones;
    }

    private static string Clock(int hour, int minute) =>
        hour.ToString("00", CultureInfo.InvariantCulture) + ":" + minute.ToString("00", CultureInfo.InvariantCulture);

    // 22a K5 (C03): spans whose end is not after the start. Their own patterns, so the readers above (pictures, mail) are unchanged
    private static readonly Regex CrossZh = new(
        $@"(?<p1>{Period})?\s*(?<h1>{Hour})\s*[点时](?<m1>{Minute})?\s*(?:到|至|-|~|～|—|－)\s*(?<nd>第二天|次日)?\s*(?<p2>{Period})?\s*(?<h2>{Hour})\s*[点时](?<m2>{Minute})?",
        RegexOptions.CultureInvariant);

    private static readonly Regex CrossEn = new(
        @"(?<![\d:])(?<h1>\d{1,2})(?::(?<m1>\d{2}))?\s*(?<a1>[ap]\.?m\.?)\s*(?:-|–|~|to|until)\s*(?<nd>the next day\s*)?(?<h2>\d{1,2})(?::(?<m2>\d{2}))?\s*(?<a2>[ap]\.?m\.?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 40 R10: "9pm to 12", "10pm-2"; not an end with am or pm (CrossEn reads those) and not a length ("10pm to 2 hours")
    private static readonly Regex CrossEnBare = new(
        @"(?<![\d:])(?<h1>\d{1,2})(?::(?<m1>\d{2}))?\s*p\.?m\.?\s*(?:-|–|~|to|until|till)\s*(?<h2>\d{1,2})(?::(?<m2>\d{2}))?(?![\d:])"
        + @"(?!\s*(?:[ap]\.?m(?![A-Za-z])|hours?\b|hrs?\b|h\b|mins?\b|minutes?\b))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>40 R10: a start of 18:00 or later and a bare end hour of 1 to 5 or 12 is an end on the next morning.</summary>
    private static bool EveningToNight(int startHour, int endHour) => startHour >= 18 && endHour is (>= 1 and <= 5) or 12;

    private static readonly Regex Cross24 = new(
        @"(?<![\d:])(?<h1>\d{1,2})[:：](?<m1>\d{2})\s*(?:-|–|~|到|至|to)\s*(?<nd>第二天|次日)?\s*(?<p2>凌晨)?\s*(?<h2>\d{1,2})[:：](?<m2>\d{2})(?!\d)",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a K5 (C03): a span in the student's words whose end is not after its start ("晚上10点到凌晨2点", "10pm-2am", "下午3点到2点").
    /// <c>NextDay</c> when the end says so (凌晨, am, 第二天, 次日, the next day); null when the start cannot be told or the end is later.
    /// Design 40 R10: <c>NextDay</c> too when the start is 18:00 or later and the end is a bare 1 to 5 or 12 ("晚上10点到2点",
    /// "晚上9点到12点", "9pm to 12"), or a 24-hour end from 0:00 to 5:59 ("21:00-2:00").
    /// </summary>
    public static (string Text, string Start, string End, bool NextDay)? Backwards(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (Match m in CrossZh.Matches(text))
        {
            var p1 = m.Groups["p1"].Success ? m.Groups["p1"].Value : null;
            if (Number(m.Groups["h1"].Value) is not { } h1 || Minutes(m.Groups["m1"]) is not { } m1 || Hour24(p1, h1) is not { } s) continue;
            if (Number(m.Groups["h2"].Value) is not { } h2 || Minutes(m.Groups["m2"]) is not { } m2) continue;
            var nd = m.Groups["nd"].Success;
            var p2 = m.Groups["p2"].Success ? m.Groups["p2"].Value : null;
            if (p2 is null && !nd && EveningToNight(s, h2)) return (m.Value.Trim(), Clock(s, m1), Clock(h2 % 12, m2), true);   // 40 R10
            int? e = p2 is not null ? Hour24(p2, h2) : nd ? (h2 <= 23 ? h2 : null) : Hour24(p1, h2);
            if (e is not { } end) continue;
            if (p2 is null && !nd && end * 60 + m2 <= s * 60 + m1 && end + 12 < 24) end += 12;   // "上午十一点到一点"
            if (end * 60 + m2 > s * 60 + m1) continue;
            return (m.Value.Trim(), Clock(s, m1), Clock(end, m2), nd || p2 == "凌晨");
        }

        foreach (Match m in CrossEn.Matches(text))
        {
            if (!Half(m.Groups["h1"].Value, m.Groups["m1"], m.Groups["a1"].Value, out var sh, out var sm)) continue;
            if (!Half(m.Groups["h2"].Value, m.Groups["m2"], m.Groups["a2"].Value, out var eh, out var em)) continue;
            if (eh * 60 + em > sh * 60 + sm) continue;
            return (m.Value.Trim(), Clock(sh, sm), Clock(eh, em), m.Groups["nd"].Success || m.Groups["a2"].Value.StartsWith('a') || m.Groups["a2"].Value.StartsWith('A'));
        }

        // 40 R10: "9pm to 12", "10pm-2": an evening start and a bare end that can only be the next morning
        foreach (Match m in CrossEnBare.Matches(text))
        {
            if (!Half(m.Groups["h1"].Value, m.Groups["m1"], "pm", out var sh, out var sm)) continue;
            if (!int.TryParse(m.Groups["h2"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var h2) || Minutes(m.Groups["m2"]) is not { } m2) continue;
            if (EveningToNight(sh, h2)) return (m.Value.Trim(), Clock(sh, sm), Clock(h2 % 12, m2), true);
        }

        foreach (Match m in Cross24.Matches(text))
        {
            int h1 = int.Parse(m.Groups["h1"].Value, CultureInfo.InvariantCulture), mm1 = int.Parse(m.Groups["m1"].Value, CultureInfo.InvariantCulture);
            int h2 = int.Parse(m.Groups["h2"].Value, CultureInfo.InvariantCulture), mm2 = int.Parse(m.Groups["m2"].Value, CultureInfo.InvariantCulture);
            // only a start that is clear on its own (K1: 13:00 and later, or 0:xx); "9:00-8:00" is left to K2
            if (h1 > 23 || h2 > 23 || mm1 > 59 || mm2 > 59 || h1 is >= 1 and <= 12 || h2 * 60 + mm2 > h1 * 60 + mm1) continue;
            // 40 R10: an evening start and an end from 0:00 to 5:59 ("21:00-2:00") is the next morning, as "晚上9点到2点" is
            return (m.Value.Trim(), Clock(h1, mm1), Clock(h2, mm2), m.Groups["nd"].Success || m.Groups["p2"].Success || h1 >= 18 && h2 <= 5);
        }

        return null;
    }
}
