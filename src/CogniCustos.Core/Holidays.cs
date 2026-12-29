using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Evaluation of 1.0.23 with unseen sentences (C14, 12-24): "元旦那天上午十点去爬山" was asked which day it is. A holiday that is the same date every year is that
/// day, where it stands as a day and the sentence says no other ("元旦晚会彩排明天晚上七点" and "Christmas party on Saturday" have it in the name). One that is on
/// different dates in different countries ("国庆节") reads two ways, and the student picks, as with "next Friday". One that moves with the moon (春节, Hari Raya)
/// is asked about, as before. 12-26: those of the Chinese calendar are worked out (春节, 中秋节, "Chinese New Year"); Hari Raya is still asked about, its day is set by sighting the moon.
/// </summary>
public static class Holidays
{
    // behind it: nothing more, a time, or what is done that day; never a name it opens ("元旦晚会", "圣诞派对", "Christmas dinner")
    private const string ZhBehind = @"(?=\s*(?:$|[，,。.；;！!、]|\d|[一二两三四五六七八九十]{1,3}\s*点|早上|上午|中午|下午|傍晚|晚上|凌晨|半夜|全天|一整天|之前|以前|前(?![天面后])|我|要|想|得|去|回|和|跟|与|约|陪|带|在|有|出门|考|交|看|吃|开始|了|吧|再|才|就|[?？)）]))";
    private const string EnBehind = @"(?=\s*(?:$|[,.;!]|\d|(?:at|from|by|with|before|after|until|till|morning|afternoon|evening|night|around|about|in\s+the|(?<=\b(?:eve|day)\s+)(?:lunch|dinner|brunch|breakfast|party|drinks|fireworks|walk|tea)(?<!\b(?:till|until|when['’]?s|when\s+is)\s[^,.]{4,30}))\b))";
    private const string ZhBefore = @"(?<![每过迎贺聊]|庆祝|关于|去年|去年的)";
    private const string EnBefore = @"(?<=(?:^|,|\b(?:on|by|before|until|till|from|this|is|to))\s*)";

    private static readonly (Regex Said, int Month, int Day)[] Same =
    [
        (In("元旦节?|新年第一天", @"new\s+year['’]?s?\s+day"), 1, 1), (In("情人节", @"valentine['’]?s?(?:\s+day)?"), 2, 14),
        (In("妇女节|三八节", @"(?:international\s+)?women['’]?s\s+day"), 3, 8), (In("愚人节", @"april\s+fools?['’]?s?(?:\s+day)?"), 4, 1),
        (In("(?:五一)?劳动节|五一节", @"labour\s+day|may\s+day"), 5, 1), (In("马来西亚国庆[节日]?", @"(?:hari\s+)?merdeka(?:\s+day)?"), 8, 31),
        (In("马来西亚日", @"malaysia\s+day"), 9, 16), (In("中国国庆[节日]?", null), 10, 1), (In(null, "halloween"), 10, 31),
        (In("平安夜|圣诞夜", @"christmas\s+eve"), 12, 24), (In("圣诞节?", @"(?:christmas|xmas)(?:\s+day)?"), 12, 25), (In("节礼日", @"boxing\s+day"), 12, 26),
        (In("跨年夜?", @"new\s+year['’]?s?\s+eve"), 12, 31),
    ];

    /// <summary>The month and the day in the Chinese calendar, and how many days before it ("除夕" is the last day of the year, however long its month is).</summary>
    private static readonly (Regex Said, int Month, int Day, int Before)[] Lunar =
    [
        (In("(?:农历|大年)?除夕|(?:大年|年)三十", @"(?:chinese|lunar)\s+new\s+year['’]?s?\s+eve|cny\s+eve"), 1, 1, 1),
        (In("春节|(?:大)?年初一|农历新年", @"(?:chinese|lunar)\s+new\s+year(?:['’]?s\s+day)?|cny"), 1, 1, 0),
        (In("元宵节?", @"lantern\s+festival"), 1, 15, 0), (In("端午节?", @"dragon\s+boat\s+festival"), 5, 5, 0), (In("七夕节?", null), 7, 7, 0),
        (In("中秋节?", @"mid[-\s]?autumn(?:\s+festival)?|mooncake\s+festival"), 8, 15, 0), (In("重阳节?", null), 9, 9, 0),
    ];

    private static DateTime NextLunar((int Month, int Day, int Before) of, DateTime today, string year)
    {
        var moon = new ChineseLunisolarCalendar();
        for (var y = today.Year - 1; ; y++)
        {
            var leap = moon.GetLeapMonth(y);   // the place of the leap month in the count of that year's months; 0 for none
            var on = moon.ToDateTime(y, leap > 0 && of.Month >= leap ? of.Month + 1 : of.Month, of.Day, 0, 0, 0, 0).AddDays(-of.Before);
            if (year == "今年" ? on.Year == today.Year : year == "明年" ? on.Year == today.Year + 1 : on >= today.Date) return on;
        }
    }

    /// <summary>The day of a holiday asked about by its name alone; null for a name that is none, or one with two days.</summary>
    public static DateTime? DayOf(string name, DateTime today)
    {
        var said = name.Trim();
        var dated = Dated(said.Length > 0 && said[0] < '\u3000' ? "on " + said : said, today);
        return dated == said || dated == "on " + said ? null : ImageEvents.DatesIn(dated, today) is [var (_, on), ..] ? on.Date : null;
    }

    private static readonly (string En, string Zh)[] Names =
    [
        ("New Year's Day", "元旦"), ("Valentine's Day", "情人节"), ("Women's Day", "妇女节"), ("April Fools' Day", "愚人节"), ("Labour Day", "劳动节"), ("Merdeka Day", "马来西亚国庆日"), ("Malaysia Day", "马来西亚日"),
        ("Halloween", "万圣夜"), ("Christmas Eve", "平安夜"), ("Christmas Day", "圣诞节"), ("Boxing Day", "节礼日"), ("New Year's Eve", "跨年夜"), ("Chinese New Year's Eve", "除夕"), ("Chinese New Year", "春节"),
        ("Lantern Festival", "元宵节"), ("Dragon Boat Festival", "端午节"), ("Mid-Autumn Festival", "中秋节"),
    ];

    /// <summary>The holiday that falls on a day; null for an ordinary one.</summary>
    public static string? On(DateTime day, bool english) => Names.Where(n => DayOf(n.En, day.Date) == day.Date).Select(n => english ? n.En : n.Zh).FirstOrDefault();

    /// <summary>31 August is Malaysia's, 1 October China's; the two countries differ on the others in the same way.</summary>
    private static readonly (Regex Said, (int Month, int Day) First, (int Month, int Day) Second)[] Two =
    [
        (In("国庆[节日]?", @"national\s+day"), (8, 31), (10, 1)), (In("教师节", @"teachers?['’]?s?\s+day"), (5, 16), (9, 10)), (In("万圣节", null), (10, 31), (11, 1)),
    ];

    // "跨年夜十点半", "平安夜九点": the evening of it
    private static readonly Regex HourNext = new(@"^\s*(?:\d|[一二两三四五六七八九十]{1,3}\s*点)", RegexOptions.CultureInvariant);

    private static Regex In(string? chinese, string? english)
    {
        List<string> ways = [];
        if (chinese is not null) ways.Add(ZhBefore + "(?:(?<year>今年|明年)的?)?(?<h>" + chinese + ")的?(?:那一?天的?(?<eve>晚上?)?|当天|当日|(?<eve>那晚|当晚))?" + ZhBehind);
        if (english is not null) ways.Add(EnBefore + @"(?<![A-Za-z])(?<h>" + english + ")" + EnBehind);
        return new Regex(string.Join('|', ways), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>The sentence with the holiday it falls on written as its date.</summary>
    public static string Dated(string said, DateTime today)
    {
        if (said.Length is 0 or > 300 || said.Contains('\n')) return said;
        foreach (var (regex, nextOf) in Same.Select(s => (s.Said, (Func<string, DateTime>)(y => Next((s.Month, s.Day), today, y)))).Concat(Lunar.Select(l => (l.Said, (Func<string, DateTime>)(y => NextLunar((l.Month, l.Day, l.Before), today, y))))))
        {
            if (regex.Match(said) is not { Success: true } m) continue;
            if (SaysAnotherDay(said, today)) return said;
            var (name, year, rest) = (m.Groups["h"].Value, m.Groups["year"].Value, said[(m.Index + m.Length)..]);
            var on = nextOf(year);
            var (month, day) = (on.Month, on.Day);
            // the next one is meant, and nobody has to be asked whether "16 September" is next year's
            if (name[0] < '\u3000') return said[..m.Index] + on.ToString(on.Year == today.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture) + rest;
            var evening = m.Groups["eve"].Success || name[^1] == '夜' && HourNext.IsMatch(rest) ? "晚上" : string.Empty;
            return said[..m.Index] + (on.Year != today.Year ? $"{on.Year}年" : string.Empty) + $"{month}月{day}日{evening}" + rest;
        }

        return said;
    }

    /// <summary>A holiday that is not the same day everywhere, in the words it was said in, with its two next dates.</summary>
    public static (string Said, DateTime First, DateTime Second)? TwoWays(string said, DateTime today)
    {
        if (said.Length is 0 or > 300 || said.Contains('\n')) return null;
        foreach (var (regex, first, second) in Two)
            if (regex.Match(said) is { Success: true } m && !SaysAnotherDay(said, today))
            {
                var (a, b) = (Next(first, today, m.Groups["year"].Value), Next(second, today, m.Groups["year"].Value));
                return a < b ? (m.Groups["h"].Value, a, b) : (m.Groups["h"].Value, b, a);
            }

        return null;
    }

    private static DateTime Next((int Month, int Day) of, DateTime today, string year)
    {
        var on = new DateTime(today.Year + (year == "明年" ? 1 : 0), of.Month, of.Day);
        return year.Length == 0 && on < today.Date ? on.AddYears(1) : on;
    }

    private static bool SaysAnotherDay(string said, DateTime today) => ImageEvents.DatesIn(said, today).Count > 0 || IntentFrame.DayOnly(said, today) is not null;
}
