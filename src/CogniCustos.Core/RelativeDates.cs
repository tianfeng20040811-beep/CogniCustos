using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Dates the way a student says them ("周五前", "下周三", "明天", "12月27日", "11/27", "next Friday"),
/// worked out in code against today. Small local models copy dates well but get the weekday
/// arithmetic wrong (F2, 2026-11-28, today Saturday 11-28: "周五前" became 11-30, 12-05, 12-08 and
/// 12-13), so the runtime hands the model the dates already worked out and the planner tools
/// resolve the student's words themselves.
/// </summary>
public static partial class RelativeDates
{
    // A weekday right after a count is not a date: "每周三次" (three times a week), "一周五天".
    // "周三次" is a count too. English words stand alone: "Fridays" is not one Friday.
    private static readonly Regex Expression = new(
        @"(?<iso>\d{4}-\d{1,2}-\d{1,2})"
        + @"|(?:(?<y>\d{4})\s*年\s*)?(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*[日号]"
        // 12-24: "下个月3号体检", "the 3rd of next month"
        + @"|(?<!下)下个?月\s*(?<nd>\d{1,2})\s*[日号]|(?<![A-Za-z])(?:the\s+)?(?<nd>\d{1,2})(?:st|nd|rd|th)\s+of\s+next\s+month(?![A-Za-z])"
        // design 21, X1: "18/12", "18/12/2026", "18/12/26" and "18.12.2026" are read day/month first, checked by a weekday
        + @"|(?<![\d/.])(?<sa>\d{1,2})/(?<sb>\d{1,2})(?:/(?<sy>\d{4}|\d{2}))?(?![\d/])"
        + @"|(?<![\d.])(?<sa>\d{1,2})\.(?<sb>\d{1,2})\.(?<sy>\d{4})(?![\d.])"
        // 12-17: 今晚, 明早 and the rest say the day as well ("今晚八点开组会" was asked "是哪一天？"); 今晚上 only before an hour, or 今晚上课 loses its 上课
        + @"|(?<rel>大后天|后天|明天|明日|今天|今日|昨天|昨日|前天|[今明昨]晚(?:上(?=\s*[\d一二两三四五六七八九十]))?|今夜|[今明]早(?:上(?!课))?|明晨|今晨)"
        // design 22, R4: the 下 of 一下 is not next week's ("记一下下周一" is next Monday, "加一下周五" this Friday); the 一 of 周一 is not 一下's
        // 22a D2 (C02): the 上 of 加上 / 记上 / 排上 is the verb's too ("帮我加上周六的聚餐" is this Saturday, "加上上周六" last week's)
        + @"|(?:(?<=(?<![周期拜])一下)(?<zp>下个?)|(?<=[加记排]上)(?<zp>上个?)|(?<!(?<![周期拜])一)(?<![加记排])(?<zp>上上个?|上个?)|(?<!(?<![周期拜])一)(?<zp>下下个?|下个?|本|这个?))?\s*(?<![每一二两三四五六七八九十几数半0-9])(?:周|星期|礼拜)(?<zw>[一二三四五六日天1-7])(?![次遍趟])"   // 「周五回家」 and 「周一回不来」 are days (12-25); of 「一周三回」 the number before says that it is none
        + @"|(?<![A-Za-z])(?:(?:the\s+)?(?<erel>day after tomorrow)|(?<erel>tomorrow|today|yesterday|tonight|this (?:morning|afternoon|evening)))(?![A-Za-z])"
        + @"|(?<![A-Za-z])(?:(?<ep>next|this|last)\s+)?(?<ew>monday|tuesday|wednesday|thursday|friday|saturday|sunday)(?![A-Za-z])"
        // design 49, 5-2 R4: Malay, "esok", "lusa", "malam ini", "Jumaat ini", "Isnin minggu depan"
        + @"|(?<![A-Za-z])(?<mrel>esok|lusa|tulat|semalam|kelmarin|(?:hari|pagi|petang|malam)\s+ini)(?![A-Za-z])"
        + @"|(?<![A-Za-z])(?<!\b(?:setiap|tiap-tiap|tiap)\s+(?:hari\s+)?)(?<mw>isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)(?:\s+(?:minggu\s+)?(?<mp>depan|hadapan|ini|lepas|lalu))?(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Lead = new(@"\A(?:by|before|due|until|sebelum|pada|hari(?=\s+(?!ini))|在|到)\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Tail = new(@"\s*(?:之前|以前|前|截止|为止)\z", RegexOptions.CultureInvariant);
    private static readonly Regex IsoDay = new(@"\A\d{4}-\d{1,2}-\d{1,2}\z", RegexOptions.CultureInvariant);
    internal static readonly string[] ZhWeekdays = ["周日", "周一", "周二", "周三", "周四", "周五", "周六"];

    private const string HourOrDay = @"(?:(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m|[-–]|to\s+\d|(?:st|nd|rd|th)(?![A-Za-z])|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))|at\s+\d|\d{1,2}[:/]\d{2}|(?:morning|afternoon|evening|night|noon|midday)(?![A-Za-z]))";

    // Tue, Thurs, Sat: as days only where they stand as one. "I sat the test", "the SAT", "Dr Sun", "in the sun" are none
    private static readonly Regex ShortDay = new(
        // "thurs", "tues", "weds" are days wherever they stand; "to thurs same time", "to wed instead"
        @"(?<![A-Za-z'’])(?:(?<w>thurs?|tues|weds)|(?<=(?<![A-Za-z])to\s+)(?<w>mon|wed|thu|fri|sat|sun)(?=\s+(?:same|instead|please|pls|then|at|and|or|if)(?![A-Za-z]))|(?<=(?<![A-Za-z])(?:next|this|last|every|each|coming)\s+)(?<w>mon|tues?|wed|thu|thurs?|fri|sat|sun)"
        + @"|(?<=(?<![A-Za-z])(?:on|by|before|until|till|due)\s+)(?<w>mon|tues?|wed|thu|thurs?|fri|(?-i:[Ss]at|Sun)|sun(?=\s*(?:[.;!?,)]|$|" + HourOrDay + @")))"
        + @"|(?<w>mon|tues?|wed|thu|thurs?|fri)(?=\s*(?:[.;!?,)]|$)|\s*,?\s*(?:\d|" + HourOrDay + @"))"
        + @"|(?<=[a-z\d,]\s+)(?<w>(?-i:Mon|Tues?|Wed|Thu|Thurs?|Fri))"
        + @"|(?<!(?<![A-Za-z])(?:the|with|dr|mr|mrs|ms|miss|prof|professor|meet|see|ask|call|tell|and|from|to|for|of)\.?\s+)(?<w>(?-i:Sat|Sun))(?=\s*,?\s*" + HourOrDay + @"|\s*(?:[.;!?,)]|$))"
        + @"|(?<w>sat|sun)(?=\s+\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m))(?![A-Za-z'’])(?:\.(?=\s*\d))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Real window, 12-24: a typed sentence with its short English weekdays written out ("Quiz next Tue 2pm" was asked "Which day is it?"), so that every reader of
    /// the turn sees the day. A text of several lines (a notice, a mail) stays as it is.
    /// </summary>
    public static string SpelledOut(string? sentence) =>
        sentence is null || sentence.Length > 300 || sentence.Contains('\n') ? sentence ?? string.Empty
            : ShortDay.Replace(DaysTogether.Replace(DaysTouching.Replace(sentence, "$0和"), m => ShortAlone.Replace(m.Value, d => ShortEnWeekday(d.Value).ToString())), m => ShortEnWeekday(m.Groups["w"].Value).ToString());

    // F16: "周六周日都去", of which only the first was read (the 六 before 周日 looked like the count of "六周")
    private static readonly Regex DaysTouching = new(@"(?<![每\d]|(?<![周期拜])[一二两三四五六七八九十几数半])(?:周|星期|礼拜)[一二三四五六日天](?=(?:周|星期|礼拜)[一二三四五六日天](?![次遍趟]))", RegexOptions.CultureInvariant);

    // "on Sat and Sun", "Mon, Wed and Fri": short days joined to each other are days
    private const string AnyDay = @"(?:mon(?:day)?|tue(?:s(?:day)?)?|wed(?:nesday)?|thu(?:rs?(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?)";
    private static readonly Regex DaysTogether = new(@"(?<![A-Za-z'’])" + AnyDay + @"(?:\s*(?:,\s*(?:and\s+)?|and\b|&|/|\+)\s*" + AnyDay + @")+(?![A-Za-z'’])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ShortAlone = new(@"(?<![A-Za-z])(?:mon|tues?|weds?|thu|thurs?|fri|sat|sun)(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"周五" or "Friday", in the UI language.</summary>
    public static string WeekdayName(DateTime day) =>
        PromptLanguage.L(ZhWeekdays[(int)day.DayOfWeek], day.DayOfWeek.ToString());

    /// <summary>Every date expression in the text, in order, with the date it means.</summary>
    public static IReadOnlyList<(string Text, DateTime Date)> FindAll(string? text, DateTime today)
    {
        var (worded, rest) = FindWorded(text ?? string.Empty, today);
        return worded.Count == 0 ? FindPlain(text, today) : [.. worded.Concat(FindPlain(rest, today)).OrderBy(d => text!.IndexOf(d.Text, StringComparison.Ordinal))];
    }

    private static IReadOnlyList<(string Text, DateTime Date)> FindPlain(string? text, DateTime today)
    {
        var found = new List<(string, DateTime)>();
        if (string.IsNullOrWhiteSpace(text)) return found;
        foreach (Match m in Expression.Matches(text))
        {
            if (TryRead(m, text, today.Date, out var date)) found.Add((m.Value.Trim(), date));
        }

        return found;
    }

    /// <summary>A value that is one date expression as a whole, give or take "前 / 之前 / by / before".</summary>
    public static bool TryResolve(string? value, DateTime today, out DateTime date)
    {
        date = default;
        var v = Tail.Replace(Lead.Replace((value ?? string.Empty).Trim(), string.Empty), string.Empty).Trim();
        if (v.Length == 0) return false;
        var m = Expression.Match(v);
        return m.Success && m.Index == 0 && m.Length == v.Length && TryRead(m, v, today.Date, out date);
    }

    /// <summary>A yyyy-MM-dd date stays; words the student used become one; anything else stays as it was.</summary>
    public static string? Normalize(string? value, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        var v = value.Trim();
        if (DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return v;
        return TryResolve(v, today, out var date) ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : v;
    }

    /// <summary>
    /// The line the runtime adds after the student's message: each date expression that is not
    /// already a yyyy-MM-dd date, with the date it means. Empty when there is none. The model reads
    /// it, the student does not, so it is worded like the chat prompt that refers to it ("日期换算")
    /// whatever the UI language.
    /// </summary>
    public static string Hint(string? message, DateTime today)
    {
        var spoken = FindAll(message, today)
            .Where(f => !IsoDay.IsMatch(f.Text))
            .Distinct()
            .ToList();
        if (spoken.Count == 0) return string.Empty;

        var parts = spoken.Select(f =>
            $"{f.Text} → {f.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}（{ZhWeekdays[(int)f.Date.DayOfWeek]}）");
        return "（日期换算，已按今天算好：" + string.Join("；", parts) + "）";
    }

    private static bool TryRead(Match m, string text, DateTime today, out DateTime date)
    {
        date = default;
        if (m.Groups["iso"].Success)
        {
            return DateTime.TryParseExact(m.Groups["iso"].Value, ["yyyy-M-d", "yyyy-MM-dd"], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date);
        }

        if (m.Groups["m"].Success)
        {
            int? year = m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture) : null;
            return MonthDay(year, int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture),
                int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture), today, out date);
        }

        if (m.Groups["nd"].Success)
        {
            var (next, day) = (today.AddDays(1 - today.Day).AddMonths(1), int.Parse(m.Groups["nd"].Value, CultureInfo.InvariantCulture));
            if (day < 1 || day > DateTime.DaysInMonth(next.Year, next.Month)) return false;
            date = next.AddDays(day - 1);
            return true;
        }

        if (m.Groups["sa"].Success) return NumericDate(m, text, today, out date, out _);

        var relative = m.Groups["rel"].Success ? m.Groups["rel"].Value
            : m.Groups["erel"].Success ? m.Groups["erel"].Value.ToLowerInvariant()
            : null;
        if (relative is not null)
        {
            date = today.AddDays(relative switch
            {
                "明天" or "明日" or "tomorrow" => 1,
                "后天" or "day after tomorrow" => 2,
                "大后天" => 3,
                "昨天" or "昨日" or "yesterday" => -1,
                "前天" => -2,
                ['明', ..] => 1,
                ['昨', ..] => -1,
                _ => 0,
            });
            return true;
        }

        if (m.Groups["mrel"].Success)
        {
            date = today.AddDays(m.Groups["mrel"].Value.ToLowerInvariant() switch { "esok" => 1, "lusa" => 2, "tulat" => 3, "semalam" => -1, "kelmarin" => -2, _ => 0 });
            return true;
        }

        if (m.Groups["mw"].Success)
        {
            var prefix = m.Groups["mp"].Value.ToLowerInvariant() switch { "depan" or "hadapan" => "下", "lepas" or "lalu" => "上", _ => string.Empty };
            date = Weekday(((int)MsWeekday(m.Groups["mw"].Value) + 6) % 7 + 1, prefix, today);
            return true;
        }

        if (m.Groups["zw"].Success)
        {
            date = Weekday(ZhWeekday(m.Groups["zw"].Value[0]), m.Groups["zp"].Value.Replace("个", string.Empty), today);
            return true;
        }

        if (m.Groups["ew"].Success)
        {
            // "this Friday" said on a Saturday means the coming one; "next" and "last" follow 下 and 上
            var prefix = m.Groups["ep"].Value.ToLowerInvariant() switch { "next" => "下", "last" => "上", _ => string.Empty };
            date = Weekday(EnWeekday(m.Groups["ew"].Value), prefix, today);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Weeks start on Monday. A bare weekday is the next one on or after today; 本 / 这 is this
    /// week's (it may have passed); 下 / next is next week's, 下下 the week after; 上 / last is last
    /// week's, 上上 the week before.
    /// </summary>
    private static DateTime Weekday(int isoDay, string prefix, DateTime today)
    {
        var todayIso = ((int)today.DayOfWeek + 6) % 7 + 1; // Monday 1 … Sunday 7
        var monday = today.AddDays(1 - todayIso);
        return prefix switch
        {
            "上上" => monday.AddDays(-14 + isoDay - 1),
            "上" => monday.AddDays(-7 + isoDay - 1),
            "下下" => monday.AddDays(14 + isoDay - 1),
            "下" => monday.AddDays(7 + isoDay - 1),
            "本" or "这" => monday.AddDays(isoDay - 1),
            _ => today.AddDays((isoDay - todayIso + 7) % 7),
        };
    }

    private static int ZhWeekday(char c) => c switch
    {
        '一' or '1' => 1, '二' or '2' => 2, '三' or '3' => 3, '四' or '4' => 4, '五' or '5' => 5, '六' or '6' => 6, _ => 7,
    };

    private static int EnWeekday(string word) => word.ToLowerInvariant() switch
    {
        "monday" => 1, "tuesday" => 2, "wednesday" => 3, "thursday" => 4, "friday" => 5, "saturday" => 6, _ => 7,
    };

    /// <summary>
    /// Design 21, X1: a numeric date is day/month first. A weekday on the same line decides: the reading it fits wins; when it
    /// fits neither, the date is not read at all (<paramref name="mismatch"/>), so nothing is proposed from it. Without a weekday,
    /// day/month when that is a real date, else month/day ("12/25").
    /// </summary>
    private static bool NumericDate(Match m, string text, DateTime today, out DateTime date, out bool mismatch)
    {
        date = default;
        mismatch = false;
        var a = int.Parse(m.Groups["sa"].Value, CultureInfo.InvariantCulture);
        var b = int.Parse(m.Groups["sb"].Value, CultureInfo.InvariantCulture);
        int? year = null;
        if (m.Groups["sy"].Success)
        {
            var y = int.Parse(m.Groups["sy"].Value, CultureInfo.InvariantCulture);
            year = y < 100 ? 2000 + y : y;
        }

        var dm = MonthDay(year, b, a, today, out var dayMonth);
        var md = MonthDay(year, a, b, today, out var monthDay);
        if (LineWeekday(text, m) is { } weekday)
        {
            if (dm && dayMonth.DayOfWeek == weekday) { date = dayMonth; return true; }
            if (md && monthDay.DayOfWeek == weekday) { date = monthDay; return true; }
            mismatch = dm || md;
            return false;
        }

        if (dm) { date = dayMonth; return true; }
        if (md) { date = monthDay; return true; }
        return false;
    }

    private static readonly Regex AnyWeekday = new(
        @"(?<![A-Za-z])(?<en>mon|tue|tues|wed|thu|thur|thurs|fri|sat|sun|monday|tuesday|wednesday|thursday|friday|saturday|sunday)(?![A-Za-z])"
        + @"|(?:周|星期|礼拜)(?<zh>[一二三四五六日天])"
        + @"|(?<![A-Za-z])(?<ms>isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 40 R6 (C23): the weekday a whole word names, in Chinese ("周四"), English ("Thu", "Thursday") or Malay ("Khamis");
    /// null for any other word. The typed flow and the picture flow check a written date's weekday with it.
    /// </summary>
    public static DayOfWeek? WeekdayNamed(string? word)
    {
        var text = word ?? string.Empty;
        var w = AnyWeekday.Match(text);
        if (!w.Success || w.Length != text.Length) return null;
        return w.Groups["zh"].Success ? (DayOfWeek)(ZhWeekday(w.Groups["zh"].Value[0]) % 7)
            : w.Groups["ms"].Success ? MsWeekday(w.Groups["ms"].Value)
            : ShortEnWeekday(w.Groups["en"].Value);
    }

    /// <summary>
    /// The weekdays a text names, in order. The short English forms are left out: "sat" and "sun" are words of their own. With
    /// <paramref name="joined"/> a row of them counts whole ("周六日", "周二、四").
    /// </summary>
    internal static List<DayOfWeek> WeekdaysIn(string? text, bool joined = false)
    {
        var days = new List<DayOfWeek>();
        foreach (Match w in AnyWeekday.Matches(text ?? string.Empty))
        {
            if (w.Groups["en"].Success && w.Length < 6) continue;
            days.Add(w.Groups["zh"].Success ? (DayOfWeek)(ZhWeekday(w.Groups["zh"].Value[0]) % 7)
                : w.Groups["ms"].Success ? MsWeekday(w.Groups["ms"].Value) : ShortEnWeekday(w.Groups["en"].Value));
            if (joined && w.Groups["zh"].Success)
                days.AddRange(WeekdayRow.Match(text!, w.Index + w.Length).Value.Where(c => "一二三四五六日天".Contains(c)).Select(c => (DayOfWeek)(ZhWeekday(c) % 7)));
        }

        return days.Distinct().ToList();
    }

    /// <summary>Design 50, C16: where each weekday of <see cref="WeekdaysIn"/> stands.</summary>
    internal static List<(int Index, int Length)> WeekdaySpans(string? text) =>
        AnyWeekday.Matches(text ?? string.Empty).Where(w => !(w.Groups["en"].Success && w.Length < 6)).Select(w => (w.Index, w.Length)).ToList();

    /// <remarks>12-24 (K): 「周六，日历里没有安排」, 「周六，一点开会」: what stands behind the comma begins a word of its own.</remarks>
    private static readonly Regex WeekdayRow = new(@"\G(?:[、和至到\-]?[一二三四五六日天](?![点个次历期程])|[,，][一二三四五六日天](?![\u4e00-\u9fff]))+", RegexOptions.CultureInvariant);

    /// <summary>The one weekday written on the same line as the match (none, or two different ones, give null).</summary>
    private static DayOfWeek? LineWeekday(string text, Match m)
    {
        var start = text.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
        var end = text.IndexOf('\n', m.Index);
        var line = text[start..(end < 0 ? text.Length : end)];
        var days = AnyWeekday.Matches(line).Select(w => w.Groups["zh"].Success ? (DayOfWeek)(ZhWeekday(w.Groups["zh"].Value[0]) % 7)
                : w.Groups["ms"].Success ? MsWeekday(w.Groups["ms"].Value)
                : ShortEnWeekday(w.Groups["en"].Value))
            .Distinct().ToList();
        return days.Count == 1 ? days[0] : null;
    }

    private static DayOfWeek ShortEnWeekday(string word) => word.ToLowerInvariant()[..2] switch
    {
        "mo" => DayOfWeek.Monday,
        "tu" => DayOfWeek.Tuesday,
        "we" => DayOfWeek.Wednesday,
        "th" => DayOfWeek.Thursday,
        "fr" => DayOfWeek.Friday,
        "sa" => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday,
    };

    private static DayOfWeek MsWeekday(string word) => word.ToLowerInvariant() switch
    {
        "isnin" => DayOfWeek.Monday,
        "selasa" => DayOfWeek.Tuesday,
        "rabu" => DayOfWeek.Wednesday,
        "khamis" => DayOfWeek.Thursday,
        "jumaat" => DayOfWeek.Friday,
        "sabtu" => DayOfWeek.Saturday,
        _ => DayOfWeek.Sunday,
    };

    /// <summary>Design 21, X1: the line has a numeric date whose weekday fits neither reading ("Fri 18/12/2026", a Friday-less date).</summary>
    public static bool WeekdayMismatch(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        foreach (Match m in Expression.Matches(line))
            if (m.Groups["sa"].Success && !NumericDate(m, line, TurnClock.Today, out _, out var mismatch) && mismatch) return true;
        return false;
    }

    /// <summary>
    /// C06 ruling 5 (Fable 12-17): the line with its weekday names blanked out, the same length, so a numeric date whose weekday fits
    /// neither order (design 21, X1) is read as it is written, day first as with no weekday.
    /// </summary>
    public static string WithoutWeekdays(string line) => AnyWeekday.Replace(line, w => new string(' ', w.Length));

    /// <summary>C06 ruling 5: the one weekday a line names ("Fri"), next to its date or not; null for none, or two different ones.</summary>
    public static (string Text, DayOfWeek Day)? WeekdayOnLine(string? line)
    {
        var named = AnyWeekday.Matches(line ?? string.Empty).Select(w => (Text: w.Value, Day: WeekdayNamed(w.Value))).Where(w => w.Day is not null).ToList();
        return named.Select(w => w.Day).Distinct().Count() == 1 ? (named[0].Text, named[0].Day!.Value) : null;
    }

    /// <summary>A month and day without a year more than this many days past is next year's (design 40 R2 counts from it too).</summary>
    public const int YearRollDays = 7;

    /// <summary>A month and day without a year is this year's, or next year's when it is more than a week past.</summary>
    private static bool MonthDay(int? year, int month, int day, DateTime today, out DateTime date)
    {
        date = default;
        if (month is < 1 or > 12 || day < 1) return false;
        var y = year ?? today.Year;
        if (day > DateTime.DaysInMonth(y, month)) return false;
        date = new DateTime(y, month, day);
        if (year is null && date < today.AddDays(-YearRollDays)) date = date.AddYears(1);
        return true;
    }
}
