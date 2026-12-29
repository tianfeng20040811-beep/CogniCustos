using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Times the way a student says them ("下午两点到四点", "晚上八点半", "14点", "2-4pm"), worked out in
/// code as HH:mm. F2, 2026-11-28: asked for "下周三下午两点到四点", qwen2.5:3b proposed 13:00–15:00 in
/// two of three runs. Only a time that says which half of the day it is in is converted ("下午",
/// "pm", or an hour from 13 up): "两点" alone could be 02:00 or 14:00, so it stays as the student said it.
/// </summary>
public static partial class SpokenTimes
{
    /// <summary>
    /// The half of the day in Chinese. 12-17: 今晚, 明晚, 明早 and a bare 晚 or 早 right before the hour ("今晚八点", "周五晚七点", "12月22日晚8点") are how
    /// students say it; not "晚一点" (a little later), "最晚9点", "提早10点".
    /// </summary>
    internal const string Period = "凌晨|早上|早晨|上午|中午|下午|傍晚|晚上|[今明昨当]晚上?|[今明]早上?|(?<![最不])晚(?=\\s*(?:1[0-2]|[5-9]|[五六七八九十]))|(?<![最提趁尽])早(?=\\s*(?:1[01]|[5-9]|[五六七八九十]))";

    /// <summary>"今晚", "晚" as 晚上, "明早", "早" as 早上; the rest as it is.</summary>
    internal static string? PlainPeriod(string? period) =>
        period is null or "" ? null : period.Contains('晚') && period != "傍晚" ? "晚上" : period.Contains('早') && period != "早晨" ? "早上" : period;
    /// <summary>12-24: the 一时 of 同一时间 is not one o'clock ("把周二的测验改到周三同一时间" went to 13:00).</summary>
    internal const string HourMark = "(?:点|时(?![间刻候段期差区]))";
    // 12-24: 「周二十点」 is ten o'clock on Tuesday: the day's own numeral is no part of the hour (it was read as Tuesday, and as 20:00 as well)
    private const string Hour = @"\d{1,2}|(?:(?<=(?:周|星期|礼拜)[一二三四五六])|(?<!周|星期|礼拜))[零一二两三四五六七八九十]{1,3}";
    private const string Minute = @"半(?!导体|程马|成品|自动)|一刻|三刻|\d{1,2}(?!\d|\s*月)(?:\s*分)?|[零一二三四五六七八九十]{1,3}\s*分|" + MinuteWords;

    /// <summary>
    /// Real window, 12-24: the minutes in Chinese numerals without 分 ("七点四十的火车", "十一点五十九", "八点零五"), which were dropped, so that 07:40 became 07:00.
    /// Not a number of something else ("三点十个人", "三点二十号楼") and not the next hour ("九点十点都行").
    /// </summary>
    internal const string MinuteWords = @"(?>(?:[二三四五]?十[一二三四五六七八九]?|[零〇][一二三四五六七八九])(?:分(?![钟之数米重有满必需想清明困感高好难开的享享组成类]))?)(?!\s*(?:[个名位元块份页题次岁楼层号月点分米圈篇遍条]|公[里斤]|组(?![会织])|人(?![文工机体])|日(?![语文本])|时(?!间)|佳|大[歌杰优佳]|字绣))";   // 「七点十佳歌手大赛」, 「十点半导体物理」 (12-25)

    private static readonly Regex Zh = new(
        $@"(?<!同)(?<p1>{Period})?\s*(?<h1>{Hour})\s*{HourMark}(?<m1>{Minute})?"
        + $@"(?:\s*(?:到|至|-|~|～|—|－)\s*(?<p2>{Period})?\s*(?<h2>{Hour})\s*{HourMark}(?<m2>{Minute})?)?",
        RegexOptions.CultureInvariant);

    private static readonly Regex En = new(
        // 12-24 (line Q): "9.10 am" was read as 10 am: the minutes may stand behind a dot too, and what follows "9." is no hour of its own
        @"(?<![\d:])(?<!\d\.)(?:(?<h1>\d{1,2})(?:[.:](?<m1>\d{2}))?\s*(?<a1>[ap]\.?m\.?)?\s*(?:-|–|~|to)\s*(?<h2>\d{1,2})(?:[.:](?<m2>\d{2}))?\s*(?<a2>[ap]\.?m\.?)"
        + @"|(?<h3>\d{1,2})(?:[.:](?<m3>\d{2}))?\s*(?<a3>[ap]\.?m\.?))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Malay notices ("10 pagi", "2.30 petang", "8.00 - 10.00 malam", "9 pagi hingga 12 tengah hari"); design 21 gave the Malay days and months.
    /// Design 49, 5-2 R4: "pukul 3 petang", the word before the hour goes with it.</summary>
    private const string MalayHalf = "pagi|tengah\\s?hari|petang|malam";

    private static readonly Regex Ms = new(
        $@"(?<![\d:.])(?:\b(?:pukul|jam)\s+)?(?<![\d:.])(?<h1>\d{{1,2}})(?:[.:](?<m1>\d{{2}}))?\s*(?<a1>{MalayHalf})?\s*(?:-|–|—|~|hingga|sehingga|sampai)\s*(?<h2>\d{{1,2}})(?:[.:](?<m2>\d{{2}}))?\s*(?<a2>{MalayHalf})\b"
        + $@"|(?<![\d:.])(?:\b(?:pukul|jam)\s+)?(?<![\d:.])(?<h3>\d{{1,2}})(?:[.:](?<m3>\d{{2}}))?\s*(?<a3>{MalayHalf})\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"12 noon", and what it ends ("11 am to 12 noon").</summary>
    private static readonly Regex Noon = new(
        @"(?<![\d:.])(?:(?<h1>\d{1,2})(?:[.:](?<m1>\d{2}))?\s*(?:a\.?m\.?)?\s*(?:-|–|~|to)\s*)?12(?:[.:]00)?\s*(?:noon|nn)\b"
        // 12-24: "hotpot at noon tomorrow", "by midday"
        + @"|(?<=\b(?:at|by|before|from|around|tomorrow|today|\w+day)\s+)(?:noon|midday)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>12-17: the half of the day said in words: "tonight at 8", "tomorrow morning at 9:30", "Friday evening from 7 to 9", "at 8 in the evening".</summary>
    private static readonly Regex EnWords = new(
        @"\b(?:(?<p>tonight)|(?<p>morning|afternoon|evening|night))\s*,?\s*(?:(?:at|by|from|around|about)\s+(?<h1>\d{1,2})(?:[:.](?<m1>\d{2}))?|(?<h1>\d{1,2})[:.](?<m1>\d{2}))(?:\s*(?:-|–|to|until)\s*(?<h2>\d{1,2})(?:[:.](?<m2>\d{2}))?)?(?![\d:/]|\s*(?:[ap]\.?m\b|st\b|nd\b|rd\b|th\b))"
        + @"|\b(?:at|by|from|around|about)\s+(?<h1>\d{1,2})(?:[:.](?<m1>\d{2}))?(?:\s*(?:-|–|to|until)\s*(?<h2>\d{1,2})(?:[:.](?<m2>\d{2}))?)?\s*(?:o'?clock\s*)?(?:(?:in\s+the|this|tomorrow|on\s+\w+day)\s+(?<p>morning|afternoon|evening|night)|at\s+(?<p>night)|(?<p>tonight))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool TryReadWords(Match m, out string start, out string? end)
    {
        (start, end) = (string.Empty, null);
        var half = m.Groups["p"].Value.ToLowerInvariant();
        int? On24(string hour) => int.Parse(hour, CultureInfo.InvariantCulture) is var h && half switch
        {
            "morning" => h is >= 1 and <= 11 ? h : (int?)null,
            "afternoon" => h == 12 ? 12 : h is >= 1 and <= 6 ? h + 12 : null,
            _ => h is >= 5 and <= 11 ? h + 12 : null,
        } is { } read ? read : null;
        var m1 = m.Groups["m1"].Success ? int.Parse(m.Groups["m1"].Value, CultureInfo.InvariantCulture) : 0;
        if (m1 > 59 || On24(m.Groups["h1"].Value) is not { } s) return false;
        start = Clock(s, m1);
        if (!m.Groups["h2"].Success) return true;
        var m2 = m.Groups["m2"].Success ? int.Parse(m.Groups["m2"].Value, CultureInfo.InvariantCulture) : 0;
        if (m2 > 59 || On24(m.Groups["h2"].Value) is not { } e || e * 60 + m2 <= s * 60 + m1) return false;
        end = Clock(e, m2);
        return true;
    }

    /// <summary>Every time, or time span, in the text that can be converted, in order.</summary>
    public static IReadOnlyList<(string Text, string Start, string? End)> FindAll(string? text)
    {
        var found = new List<(int Index, string Text, string Start, string? End)>();
        if (string.IsNullOrWhiteSpace(text)) return [];
        text = NameNumber.Hidden(text);
        foreach (Match m in Zh.Matches(text))
        {
            if (TryReadZh(m, out var start, out var end)) found.Add((m.Index, m.Value.Trim(), start, end));
        }

        foreach (Match m in Ms.Matches(text))
        {
            if (TryReadMs(m, out var start, out var end)) found.Add((m.Index, m.Value.Trim(), start, end));
        }

        foreach (Match m in Noon.Matches(text))
        {
            if (!m.Groups["h1"].Success) found.Add((m.Index, m.Value.Trim(), "12:00", null));
            else if (Half(m.Groups["h1"].Value, m.Groups["m1"], "am", out var h, out var min)) found.Add((m.Index, m.Value.Trim(), Clock(h, min), "12:00"));
        }

        foreach (Match m in En.Matches(text))
        {
            // "11 am to 12 noon" is one span, read above
            if (TryReadEn(m, out var start, out var end) && !found.Any(f => m.Index >= f.Index && m.Index < f.Index + f.Text.Length)) found.Add((m.Index, m.Value.Trim(), start, end));
        }

        foreach (Match m in EnWords.Matches(text))
        {
            if (TryReadWords(m, out var start, out var end)) found.Add((m.Index, m.Value.Trim(), start, end));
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

    private static bool TryReadMs(Match m, out string start, out string? end)
    {
        start = string.Empty;
        end = null;
        if (m.Groups["h3"].Success)
        {
            if (Malay(m.Groups["h3"].Value, m.Groups["m3"], m.Groups["a3"].Value) is not { } one) return false;
            start = Clock(one.Hour, one.Minute);
            return true;
        }

        var endHalf = m.Groups["a2"].Value;
        if (Malay(m.Groups["h2"].Value, m.Groups["m2"], endHalf) is not { } e) return false;
        if (Malay(m.Groups["h1"].Value, m.Groups["m1"], m.Groups["a1"].Success ? m.Groups["a1"].Value : endHalf) is not { } s)
        {
            // "11 - 1 petang", "10 - 12 tengah hari": a start with no word of its own that does not fit the end's is in the morning
            if (m.Groups["a1"].Success || Malay(m.Groups["h1"].Value, m.Groups["m1"], "pagi") is not { } early) return false;
            s = early;
        }

        if (!m.Groups["a1"].Success && s.Hour * 60 + s.Minute >= e.Hour * 60 + e.Minute) s = s with { Hour = s.Hour - 12 };
        if (s.Hour < 0 || s.Hour * 60 + s.Minute >= e.Hour * 60 + e.Minute) return false;
        (start, end) = (Clock(s.Hour, s.Minute), Clock(e.Hour, e.Minute));
        return true;
    }

    /// <summary>The hour a Malay word puts on the 24-hour clock; null when it does not fit, and for "12 malam", which may be either end of a day.</summary>
    private static (int Hour, int Minute)? Malay(string hourText, Group minuteGroup, string half)
    {
        var minute = minuteGroup.Success ? int.Parse(minuteGroup.Value, CultureInfo.InvariantCulture) : 0;
        if (!int.TryParse(hourText, NumberStyles.None, CultureInfo.InvariantCulture, out var h) || h is < 1 or > 12 || minute > 59) return null;
        int? hour = char.ToLowerInvariant(half[0]) switch
        {
            'p' when half.StartsWith("pa", StringComparison.OrdinalIgnoreCase) => h == 12 ? 0 : h,
            'p' => h <= 7 ? h + 12 : null,          // petang
            't' => h is 12 ? 12 : h <= 2 ? h + 12 : null,   // tengah hari
            _ => h is >= 6 and <= 11 ? h + 12 : null,       // malam
        };
        return hour is { } v ? (v, minute) : null;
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
    /// 13 ("两点"), or an hour that does not fit the period ("晚上十二点", "上午十五点"). 12-24: "凌晨十二点" is 0:00 and
    /// "下午十二点半" 12:30, as the readers of "凌晨12:30" and "下午12:30" have them.
    /// </summary>
    private static int? Hour24(string? period, int h)
    {
        if (h > 23) return null;
        return PlainPeriod(period) switch
        {
            null => h >= 13 ? h : null,
            "凌晨" => h == 12 ? 0 : h < 12 ? h : null,
            "下午" when h == 12 => 12,
            "下午" or "傍晚" or "晚上" => h is >= 1 and <= 11 ? h + 12 : (h >= 13 ? h : null),
            "中午" => h is 11 or 12 ? h : (h is >= 1 and <= 2 ? h + 12 : null), // 「中午十一点半」 (12-25)
            _ => h <= 12 ? h : null, // 早上 / 早晨 / 上午
        };
    }

    private static int? Minutes(Group g)
    {
        if (!g.Success) return 0;
        var v = g.Value.Replace("分", string.Empty).Trim();
        int? minutes = v switch { "半" => 30, "一刻" => 15, "三刻" => 45, _ => Number(v.Length == 2 ? v.TrimStart('零', '〇') : v) };
        return minutes is >= 0 and <= 59 ? minutes : null;
    }

    /// <summary>"14", "两", "十一", "二十三" as a number; null when it is not one.</summary>
    internal static int? NumberIn(string text) => Number(text);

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
        @"(?<![\d:])(?<!\d\.)(?<h1>\d{1,2})(?:[.:](?<m1>\d{2}))?\s*(?<a1>[ap]\.?m\.?)\s*(?:-|–|~|to|until)\s*(?<nd>the next day\s*)?(?<h2>\d{1,2})(?:[.:](?<m2>\d{2}))?\s*(?<a2>[ap]\.?m\.?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 40 R10: "9pm to 12", "10pm-2"; not an end with am or pm (CrossEn reads those) and not a length ("10pm to 2 hours")
    private static readonly Regex CrossEnBare = new(
        @"(?<![\d:])(?<!\d\.)(?<h1>\d{1,2})(?:[.:](?<m1>\d{2}))?\s*p\.?m\.?\s*(?:-|–|~|to|until|till)\s*(?<h2>\d{1,2})(?:[.:](?<m2>\d{2}))?(?!\d|:|\.\d)"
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
            if (h2 == 12 && s >= 12 && PlainPeriod(p2) is "晚上" or "夜里" or "半夜" or "深夜" or "午夜") return (m.Value.Trim(), Clock(s, m1), Clock(0, m2), true);   // 「晚上八点到晚上十二点」 (12-25: the end was lost)
            int? e = p2 is not null ? Hour24(p2, h2) : nd ? (h2 <= 23 ? h2 : null) : Hour24(p1, h2);
            if (e is not { } end) continue;
            if (p2 is null && !nd && end * 60 + m2 <= s * 60 + m1 && end + 12 < 24) end += 12;   // "上午十一点到一点"
            if (end * 60 + m2 > s * 60 + m1) continue;
            return (m.Value.Trim(), Clock(s, m1), Clock(end, m2), nd || p2 is "凌晨" or "明早" or "明早上");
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
