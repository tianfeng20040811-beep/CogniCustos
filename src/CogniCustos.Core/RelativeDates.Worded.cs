using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, own tries after "the Monday after next" had been read as the next Monday: a day said by its place in a week or a month, or beside another day. What was
/// read was the plain name of a day in it ("Friday next week" as tomorrow, "the first Monday in January" as 28 December) or today ("下周的今天"). In a typed sentence
/// each is written as the date it is before anything else reads it (<see cref="Worded"/>); in a mail, a notice or a picture the line stays as it is and the whole
/// saying is read as one day (<see cref="FindWorded"/>).
/// </summary>
public static partial class RelativeDates
{
    private const string EnMonth = "january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec";
    private const string Days = EnDayName + @"\s*(?:,|/|&|\band\b|\bor\b)\s*(?:on\s+)?";

    /// <summary>"the weekend after new year", 「元旦后的那个周末」: its Saturday and its Sunday. It had been read as the week that begins after the holiday (12-27).</summary>
    private static readonly Regex WhatIsOn = new(@"\b(?:what(?:['’]?s|\s+is)|anything|something|nothing|much)\s*$", Loose);

    private static readonly Regex WeekendBeside = new(@"\b(?:(?:on|over|at|in)\s+)?(?:the\s+)?weekend\s+(?:just\s+|right\s+)?(?<way>before|after)\s+(?:the\s+)?(?<h>new\s+year(?:['’]?s)?(?:\s+(?:day|eve))?|christmas(?:\s+(?:day|eve))?|xmas|boxing\s+day|valentine(?:['’]?s)?(?:\s+day)?|labou?r\s+day|\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?(?:" + EnMonth + @")\b)|(?<zh>元旦节?|圣诞节?|平安夜|情人节|劳动节|五一节?|\d{1,2}月\d{1,2}[日号])(?:过)?(?:之|以)?(?<way>前|后)的?(?:那个?|第一个)?周末", Loose);

    /// <summary>Lines with none of these words are not looked at any further.</summary>
    private static readonly Regex MaybeWorded = new(@"\bweekend\s+(?:just\s+|right\s+)?(?:before|after)\b|[后前]的?(?:那个?|第一个)?周末|\bnext\b|\bweeks?\b|fortnight|\bdays?\s+(?:before|after)\b|\b(?:the|every)\s+(?:first|second|third|fourth|last|[1-4](?:st|nd|rd|th))\s|下个?(?:周|星期|礼拜)[一二三四五六日天]\s*(?:和|跟|与|、|，|,|以及|还有|或者?|到|至)|minggu\s+depan|[大再]下|下个?月|这个?月|本月|的?今天|的?[前后](?:一|两|1|2)天|前(?:头)?一?晚|头一天|第二天|次日|(?:第[一二三四]|最后一?)个?(?:周|星期|礼拜)", Loose);

    private static readonly Regex AfterNextEn = new(@"\b(?:on\s+)?(?:the\s+)?(?<w>" + EnDayName + @")\s+after\s+next\b(?!\s+(?:week|month))|\b(?:on\s+)?(?<w>" + EnDayName + @")\s*,?\s+(?:(?:in|of)\s+)?(?:the\s+)?week\s+after\s+next\b"
            + @"|\b(?:(?:in|on)\s+)?(?:the\s+)?week\s+after\s+next\s*,?\s*(?:on\s+)?(?:(?:the|that)\s+)?(?<w>" + EnDayName + @")\b"
            // as it is said here: "next next Monday"
            + @"|\b(?:on\s+)?next\s+next\s+(?:week\s*,?\s*(?:on\s+)?)?(?<w>" + EnDayName + @")\b|\b(?:on\s+)?(?<w>" + EnDayName + @")\s+next\s+next\s+week\b", Loose),
        // "Monday and Friday next week", "next week Monday and Friday": each of them
        NextWeekEn = new(@"\b(?:on\s+)?next\s+week\s*,?\s*(?:on\s+)?(?:(?:the|that)\s+)?(?<w>" + EnDayName + @")\b|\b(?:on\s+)?(?<w>" + EnDayName + @")\s+(?:(?:of|in)\s+)?next\s+week\b"
            // … but "this Friday and Monday next week" and "Friday and Monday next week" are two weeks
            + @"|(?<!\b(?:this|last|past|coming|following|every|each)\s+)\b(?<w>" + EnDayName + @")(?=\s*(?:,|/|&|\band\b|\bor\b)\s*(?:on\s+)?(?:" + Days + ")*(?<last>" + EnDayName + @")\s+(?:(?:of|in)\s+)?next\s+week\b)|(?<=\bnext\s+week\s*,?\s*(?:on\s+)?(?:" + Days + @")+)(?<w>" + EnDayName + @")\b", Loose),
        WeekOnEn = new(@"\b(?:(?<two>(?:two|2)\s+weeks|(?:a\s+)?fortnight)|(?:a|one|1)\s+week)\s+(?:on|from)\s+(?:this\s+)?(?<w>" + EnDayName + @")\b|\b(?:on\s+)?(?<w>" + EnDayName + @")\s+(?:(?<two>fortnight)|week)(?=\s*(?:$|[,.;!?]|at\b|\d{1,2}(?::\d\d)?\s*[ap]\.?m))", Loose),
        InWeeksEn = new(@"\b(?:on\s+)?(?<w>" + EnDayName + @")\s+in\s+(?<n>two|three|four|five|six|[2-6])\s+weeks\b(?:['’]?\s+time)?", Loose),
        NthEn = new(@"\b(?:on\s+)?(?:the|every)\s+(?<nth>first|second|third|fourth|last|1st|2nd|3rd|4th)\s+(?<w>" + EnDayName + @")\s+(?:of|in)\s+(?:(?<m>" + EnMonth + @")\b(?:\s+(?<y>20\d\d)\b)?|(?<the>the|this)\s+month\b|(?<next>next)\s+month\b|(?<year>the\s+new\s+year)\b)", Loose),
        BesideEn = new(@"\b(?:on\s+)?(?:(?:the|a|one)\s+day|(?<n>two|three|2|3)\s+days)\s+(?<way>before|after)\s+(?<d>(?:the\s+)?[A-Za-z0-9][^,.;:?!\n]{2,24}?)(?=\s*(?:$|[,.;:?!])|\s+(?:at|from|in\s+the|I|we|there|is|are|for|with|around|about)\b|\s+\d{1,2}(?::\d\d)?\s*[ap]\.?m)", Loose);

    private static readonly Regex NthZh = new(@"(?:(?<m>\d{1,2}|十[一二]?|[一二三四五六七八九])月|(?<this>这个?月|本月)|(?<next>下个?月))份?的?(?<nth>第[一二三四]|最后一?)个?(?:周|星期|礼拜)(?<w>[一二三四五六日天])", RegexOptions.CultureInvariant),
        WeekAfterNextZh = new(@"(?:(?:大|再)下个?|下一?个?再下个?)(?:周|星期|礼拜)(?<w>[一二三四五六日天])", RegexOptions.CultureInvariant),
        // 「下周三和周五」: the Friday of the same week, not tomorrow
        WithNextWeekZh = new(@"(?<=(?<pre>下{1,2})个?(?:周|星期|礼拜)(?<first>[一二三四五六日天])(?:\s*(?:和|跟|与|、|，|,|以及|还有|或者?|到|至)\s*(?:周|星期|礼拜)[一二三四五六日天])*\s*(?:和|跟|与|、|，|,|以及|还有|或者?|(?<to>到|至))\s*)(?:周|星期|礼拜)(?<w>[一二三四五六日天])", RegexOptions.CultureInvariant),
        // "minggu depan hari Jumaat", as the school's mails have it; "Jumaat minggu depan" is read below
        NextWeekMs = new(@"\bminggu\s+(?:depan|hadapan)\s*,?\s*(?:pada\s+)?(?:hari\s+)?(?<w>isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\b", Loose),
        SameDayZh = new(@"(?:(?<month>下个?月)|下个?(?:周|星期|礼拜)|(?:一|1)个?(?:周|星期|礼拜)(?:之|以)?后)的?今天", RegexOptions.CultureInvariant),
        MonthZh = new(@"(?<!\d年)(?:(?<next>下个?月)|这个?月|本月)的?(?<d>\d{1,2}|[一二三四五六七八九十]{1,3})(?:日|号" + NoRoomBehind + ")", RegexOptions.CultureInvariant),
        BesideZh = new(@"(?<date>(?:\d{4}年)?\d{1,2}月\d{1,2}[日号])的?(?:(?<way>前|后)(?:的)?(?<n>一|两|1|2)天(?![内里之中都])|(?<way>前)(?:头)?一?(?<eve>晚)(?!饭|上课)|(?<first>头一天|第二天|次日))", RegexOptions.CultureInvariant),
        BesideHolidayZh = new(@"(?<h>元旦节?|圣诞节?|平安夜|跨年夜?|情人节|劳动节|五一节?)的?(?:(?<way>前|后)(?:的)?(?<n>一|两|1|2)天(?![内里之中都])|(?<way>前)(?:头)?一?(?<eve>晚)(?!饭|上课)|后?(?<first>第二天|次日)|(?<first>头一天))", RegexOptions.CultureInvariant);

    private static readonly (Regex Said, Func<Match, DateTime, DateTime?> Day)[] Sayings =
    [
        (WeekAfterNextZh, (m, today) => Counted(today, 2, 'w', ZhWeekday(m.Groups["w"].Value[0]))),
        (WithNextWeekZh, (m, today) => Counted(today, m.Groups["pre"].Length, 'w', ZhWeekday(m.Groups["w"].Value[0])).AddDays(OverSunday(m) ? 7 : 0)),
        (NextWeekMs, (m, today) => Counted(today, 1, 'w', Array.IndexOf(["isnin", "selasa", "rabu", "khamis", "jumaat", "sabtu", "ahad"], m.Groups["w"].Value.ToLowerInvariant()) + 1)),
        (AfterNextEn, (m, today) => Counted(today, 2, 'w', EnWeekday(m.Groups["w"].Value))),
        (NextWeekEn, (m, today) => m.Groups["last"].Success && EnWeekday(m.Groups["last"].Value) < EnWeekday(m.Groups["w"].Value) ? null : Counted(today, 1, 'w', EnWeekday(m.Groups["w"].Value))),
        (WeekOnEn, (m, today) => Weekday(EnWeekday(m.Groups["w"].Value), string.Empty, today).AddDays(m.Groups["two"].Success ? 14 : 7)),
        (InWeeksEn, (m, today) => Counted(today, Count(m.Groups["n"].Value), 'w', EnWeekday(m.Groups["w"].Value))),
        (NthEn, NthOf), (NthZh, NthOf),
        (BesideEn, (m, today) =>
        {
            var named = Holidays.Dated("on " + Regex.Replace(m.Groups["d"].Value, @"^the\s+(?=[A-Za-z])|['’]s\s+(?!(?:day|eve)\b).*$", string.Empty, Loose), today);
            if (Regex.IsMatch(named, @"\b(?:to|tomor)(?:day|row)\b", Loose) || ImageEvents.DatesIn(named, today) is not [var one] || Regex.IsMatch(IntentFrame.WithoutDatesAndTimes(named[2..]), "[A-Za-z]")) return null;
            return one.Date.AddDays((m.Groups["n"].Success ? Count(m.Groups["n"].Value) : 1) * (m.Groups["way"].Value[0] is 'b' or 'B' ? -1 : 1));
        }),
        (SameDayZh, (m, today) => m.Groups["month"].Success ? today.AddMonths(1) : today.AddDays(7)),
        (MonthZh, (m, today) => new DateTime(today.Year, today.Month, 1).AddMonths(m.Groups["next"].Success ? 1 : 0) is var month
            && SpokenTimes.NumberIn(m.Groups["d"].Value) is { } d && d >= 1 && d <= DateTime.DaysInMonth(month.Year, month.Month) ? month.AddDays(d - 1) : null),
        (BesideHolidayZh, (m, today) => ImageEvents.DatesIn(Holidays.Dated(m.Groups["h"].Value, today), today) is [var one] ? Shifted(m, one.Date) : null),
        (BesideZh, (m, today) => ImageEvents.DatesIn(m.Groups["date"].Value, today) is [var one] ? Shifted(m, one.Date) : null),
    ];

    /// <summary>「下周五到周一」 ends in the week after.</summary>
    private static bool OverSunday(Match m) => m.Groups["to"].Success && m.Groups["pre"].Length == 1 && ZhWeekday(m.Groups["w"].Value[0]) < ZhWeekday(m.Groups["first"].Value[0]);

    /// <summary>"the weekend after new year" as its two days.</summary>
    internal static string WeekendsSaid(string said, DateTime today) =>
        WeekendBeside.Replace(said, m =>
        {
            var chinese = m.Groups["zh"].Success;
            if (ImageEvents.DatesIn(Holidays.Dated(chinese ? m.Groups["zh"].Value : "on " + Regex.Replace(m.Groups["h"].Value, """^new\s+year(?:['’]?s)?$""", "new year's day", Loose), today), today) is not [var one]) return m.Value;
            var way = m.Groups["way"].Value.ToLowerInvariant() is "before" or "前" ? -1 : 1;
            DateTime Beside(DateTime day) { do { day = day.AddDays(way); } while (day.DayOfWeek != DayOfWeek.Saturday); return day; }
            var day = Beside(one.Date.Date);
            // said on that weekend itself the holiday has just gone by, and the one that was found is next year's: the weekend it is now is meant (01-02)
            if (way > 0 && Beside(one.Date.Date.AddYears(-1)) is var its && its.AddDays(1) >= today.Date) day = its;
            // a day of next year that this year has as well is written with its year: "the weekend after new year" on 4 January had been 8 and 9 January, a Friday and a Saturday
            var far = (day - today.Date).TotalDays > 300;
            return chinese ? $"{(far ? $"{day.Year}年" : string.Empty)}{day.Month}月{day.Day}日到{(far ? $"{day.AddDays(1).Year}年" : string.Empty)}{day.AddDays(1).Month}月{day.AddDays(1).Day}日"
                : $"{(WhatIsOn.IsMatch(said[..m.Index]) && m.Value.StartsWith("on ", StringComparison.OrdinalIgnoreCase) ? "on " : string.Empty)}from {day.ToString(far ? "d MMMM yyyy" : "d MMMM", CultureInfo.InvariantCulture)} to {day.AddDays(1).ToString(far ? "d MMMM yyyy" : "d MMMM", CultureInfo.InvariantCulture)}";
        });

    /// <summary>The sentence with each of these sayings written as the date it is.</summary>
    private static string Worded(string said, DateTime today)
    {
        if (!MaybeWorded.IsMatch(said)) return said;
        var typed = said;
        said = WeekendsSaid(said, today);
        said = WithNextWeekZh.Replace(said, m => (OverSunday(m) ? "下" : string.Empty) + m.Groups["pre"].Value + m.Value);   // both stay names of days: beside a date the name of a day is not read
        foreach (var (regex, day) in Sayings)
        {
            var whole = said;
            said = regex.Replace(said, m => day(m, today) is not { } on ? m.Value
                : m.Value.Any(SearchTerms.IsCjk) ? (on.Year != today.Year ? $"{on.Year}年" : string.Empty) + $"{on.Month}月{on.Day}日" + (m.Groups["eve"].Success ? "晚上" : string.Empty)
                : (m.Value.StartsWith("on ", StringComparison.OrdinalIgnoreCase) || regex == WeekOnEn && !Before.IsMatch(whole[..m.Index]) ? "on " : string.Empty) + on.ToString("d MMMM", CultureInfo.InvariantCulture));
        }

        // "from Wednesday to Friday next week": beside a date the plain name of a day is not read, so it is written as its date too
        return said == typed || said.Any(SearchTerms.IsCjk) ? said
            : PlainDayEn.Replace(said, m => Weekday(EnWeekday(m.Groups["w"].Value), string.Empty, today).ToString("d MMMM", CultureInfo.InvariantCulture));
    }

    private static readonly Regex Before = new(@"\b(?:on|by|to|until|till|from|before|after|since|for|and|or|is|was)\s+$", Loose);

    private static readonly Regex PlainDayEn = new(@"(?<!\b(?:next|last|this|past|every|each|following|coming)\s+)\b(?<w>" + EnDayName + @")\b(?!['’]?s?\s*,?\s*(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\b(?!\s*(?:[ap]\.?m|:\d))|['’])", Loose);

    internal static bool IsWeekday(string words) => OnlyWeekday.IsMatch(words);

    private static readonly Regex OnlyWeekday = new(@"^\s*(?:(?:周|星期|礼拜)[一二三四五六日天]|" + EnDayName + @")\s*$", Loose);

    /// <summary>Whether <paramref name="a"/> is at least as near to <paramref name="day"/> as <paramref name="b"/>.</summary>
    internal static bool Nearer(DateTime day, DateTime a, DateTime b) => (a.Date - day.Date).Duration() <= (b.Date - day.Date).Duration();

    /// <summary>That day of the week <paramref name="day"/> is in; weeks begin on Monday.</summary>
    internal static DateTime InWeekOf(DateTime day, DayOfWeek weekday) => day.Date.AddDays(((int)weekday + 6) % 7 - ((int)day.DayOfWeek + 6) % 7);

    /// <summary>The same in a line that must stay as it is: the words of each saying and its day, and the line with those words blanked out.</summary>
    internal static (List<(string Text, DateTime Date)> Found, string Line) FindWorded(string line, DateTime today)
    {
        var found = new List<(string Text, DateTime Date)>();
        if (string.IsNullOrEmpty(line) || line.Length > 2000 || !MaybeWorded.IsMatch(line)) return (found, line);
        foreach (var (regex, day) in Sayings)
            line = regex.Replace(line, m =>
            {
                if (day(m, today) is not { } on) return m.Value;
                found.Add((Regex.Replace(m.Value, @"^on\s+", string.Empty, Loose), on));
                return new string('\u0001', m.Length);   // no white space, so that nothing reads across it
            });
        return (found, line);
    }

    private static DateTime Shifted(Match m, DateTime day) =>
        day.AddDays(m.Groups["first"].Success ? m.Groups["first"].Value == "头一天" ? -1 : 1 : (m.Groups["n"].Value is "两" or "2" ? 2 : 1) * (m.Groups["way"].Value == "前" ? -1 : 1));

    /// <summary>"the first Monday in January", 「这个月最后一个周五」.</summary>
    private static DateTime? NthOf(Match m, DateTime today)
    {
        var month = new DateTime(today.Year, today.Month, 1);
        var (word, nth) = (m.Groups["m"].Value, m.Groups["nth"].Value.ToLowerInvariant());
        var named = word.Length == 0 ? 0 : word.Any(char.IsAsciiLetter)
            ? Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, a => a.Length > 0 && word.StartsWith(a, StringComparison.OrdinalIgnoreCase)) + 1 : SpokenTimes.NumberIn(word) ?? 0;
        if (word.Length > 0 && named is < 1 or > 12) return null;
        if (m.Groups["y"].Success) month = new DateTime(int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture), named, 1);
        else if (named > 0) month = new DateTime(today.Year + (named < today.Month ? 1 : 0), named, 1);
        else if (m.Groups["next"].Success) month = month.AddMonths(1);
        else if (m.Groups["year"].Success) month = new DateTime(today.Year + 1, 1, 1);
        var n = nth[0] switch { 'l' or '最' => 5, '第' => "一二三四".IndexOf(nth[1], StringComparison.Ordinal) + 1, 'f' => nth.StartsWith("fo", StringComparison.Ordinal) ? 4 : 1, 's' => 2, 't' => 3, var c => c - '0' };
        var weekday = m.Groups["w"].Value.Any(SearchTerms.IsCjk) ? ZhWeekday(m.Groups["w"].Value[0]) : EnWeekday(m.Groups["w"].Value);
        var day = Nth(month, n, weekday);
        // further back than two months is next year's, as with a date that has no year; "the first Monday of the month" that has passed is the next month's
        if (m.Groups["y"].Success || day >= today || named > 0 && day >= today.AddDays(-60)) return day;
        return named > 0 ? Nth(month.AddYears(1), n, weekday) : m.Groups["the"].Value.Equals("the", StringComparison.OrdinalIgnoreCase) ? Nth(month.AddMonths(1), n, weekday) : day;
    }

    private static DateTime Nth(DateTime month, int nth, int weekday)
    {
        static int Of(DateTime day) => ((int)day.DayOfWeek + 6) % 7 + 1;
        if (nth == 5) return month.AddMonths(1).AddDays(-1) is var last ? last.AddDays(-((Of(last) - weekday + 7) % 7)) : last;
        return month.AddDays((weekday - Of(month) + 7) % 7 + 7 * (nth - 1));
    }
}
