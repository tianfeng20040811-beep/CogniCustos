using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// One sentence and several cards (12-28): "three nights in a row from monday", 「从周一起连着三天」, "every day from 29 dec to 2 jan", "every saturday for the next three weeks", "on each of
/// the two days before it", 「下周一、三、五」. The trained reader hears the name and the hours; the days are counted here from the student's own words. In the third round of unseen packs nine of the
/// fourteen everyday sentences that the bigger model got wrong were of this kind: the reading was often right, and the day check wrote every day back to the only one that was spelt out.
/// Then what is said about one of them ("skip the tuesday one", 「第二次挪到晚上七点」, "the last one") or about all of them ("all of them an hour later").
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The most cards one sentence puts down by itself.</summary>
    private const int SeMost = 10;

    private const string SeWd = @"(?:mon|tues?|wed(?:nes|s)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?(?:s|['’]s)?\b",
        SeMonth = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\b",
        SeNoHour = @"(?!\s*(?:[ap]\.?m\b|[:.]\d|(?:-|–|—|to|till?|until)\s*\d|o['’]?clock|(?:and\s+(?:a\s+half|half\s+an?)\s+)?(?:hours?|hrs?|h|minutes?|mins?|more|times?|people|pages?|chapters?)\b))",
        SeDayEn = @"(?>(?:the\s+)?(?:(?:this|next|coming|following)\s+)?" + SeWd + @"(?:,?\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\b" + SeNoHour + @"(?:\s+(?:of\s+)?" + SeMonth + @")?)?|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?" + SeMonth + "|" + SeMonth
            + @"\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\b(?!\s*(?:[ap]\.?m\b|[:.]\d))|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)\b|\b(?:today|tomorrow|tonight)\b|new\s+year['’]?s(?:\s+(?:day|eve))?\b)",
        SeDayZh = @"(?>(?:\d{1,2}|[一二三四五六七八九十]{1,3})月(?:\d{1,2}|[一二三四五六七八九十]{1,3})[号日]|(?:\d{1,2}|[一二三四五六七八九十]{1,3})[号日]|(?:(?:这|本|下下?)[个一]?)?(?:周|星期|礼拜)[一二三四五六日天]|大后天|今天|今晚|明天|明晚|后天|元旦)",
        SeNumEn = @"(?:two|three|four|five|six|seven|couple\s+of|[2-7])", SeNumZh = "[两二三四五六七2-7]",
        SeUnitEn = @"(?:days|nights|evenings|mornings|afternoons|lunchtimes)", SeRowEn = @"(?:in\s+a\s+row|running|straight|on\s+the\s+trot|back\s+to\s+back|one\s+after\s+(?:the\s+other|another))",
        SeAlone = @"(?=[、，,和跟及与\s\d早晚上中下凌傍每各都的去要]|[一二三四五六日天]|$)(?!天)";

    private static readonly Regex SeListEn = new(@"(?<d>" + SeDayEn + @")(?:(?:\s*(?:,\s*(?:and\s+)?|\band\s+|&\s*|\+\s*|/\s*)|\s+)(?:on\s+)?(?<d>" + SeDayEn + "))+", Loose),
        SeListZh = new("(?<d>" + SeDayZh + @")(?:\s*(?:、|，|,|和|跟|及|以及|还有|与|/)?\s*(?<d>" + SeDayZh + "|(?:[二三四五六日]|一(?!早|晚))" + SeAlone + "))+", Loose),
        SeRangeEn = new(@"(?:\bfrom\s+(?:the\s+)?|\bbetween\s+(?:the\s+)?)?(?<![\d:.])(?<a>" + SeDayEn + @"|\d{1,2})\s*(?:\bto\b|\btill?\b|\buntil\b|\bthrough\b|\bthru\b|-|–|—)\s*(?<b>" + SeDayEn + ")|\\bbetween\\s+(?:the\\s+)?(?<a>" + SeDayEn + @"|\d{1,2})\s+and\s+(?<b>" + SeDayEn + ")", Loose),
        SeRangeZh = new("(?<a>" + SeDayZh + @"|(?<![\d:：])(?:\d{1,2}月)?\d{1,2})\s*(?:到|至|-|–|—|~|～)\s*(?<b>" + SeDayZh + "|[一二三四五六日天](?=[每，,、\\s早晚上中下都的天]|$))", Loose),
        SeEvery = new(@"\b(?:every|each)\s+(?:single\s+)?(?:day|night|evening|morning|afternoon|lunchtime|weekday|one)\b|\bdaily\b|\bnightly\b|\b(?:all|these|those)\s+(?:(?:two|three|four|five|six|seven|\d)\s+)?days\b|\bboth\s+days\b|每(?:天|日|晚|早)|每个?(?:早上|晚上|上午|下午|中午)|天天|各(?!种|位|自)|这(?:[两二三四五六七几]|\d)天", Loose),
        SeAllDay = new(@"\ball[\s-]+day\b|\b(?:whole|entire|full)\s+days?\b|\bblock\s+(?:out\s+|off\s+)?(?:those|these|the|all|them)\b(?!.*\d\s*(?:[ap]m|to|-)\b)|\bdays?\s+off\b|\b(?:im|i['’]?m|i\s+am|i['’]?ll\s+be|we['’]?re)\s+(?:away|off|gone)\b|整天|全天|整日", Loose),
        SeWeekday = new(@"\bweekdays?\b|工作日", Loose),
        SeInWeek = new(@"\b(?<w>this|next)\s+week\b|(?<w>这|本|下)个?(?:周|星期|礼拜)(?![一二三四五六日天末])", Loose),
        SeUntil = new(@"\b(?:until|till?|through|up\s+to)\s+(?<b>" + SeDayEn + ")|(?:直到|一直到|到)(?<b>" + SeDayZh + ")", Loose),
        SeFrom = new(@"\b(?:from|start(?:ing|s)?|beginning|as\s+of)\s+(?:with\s+|on\s+|from\s+)?(?<d>" + SeDayEn + @")|从?(?<d>" + SeDayZh + ")(?:起|开始|开头|算起)|从(?<d>" + SeDayZh + ")", Loose),
        SePastRun = new(@"\b(?:have|has|had|was|were|been|did|['’]ve|slept|worked|studied|ate|skipped|missed|spent|went)\b[^.,;!?]{0,60}?\b(?:for\s+)?(?:the\s+(?:last|past)\s+)?" + SeNumEn + @"\s+(?:(?:consecutive|straight|whole|full)\s+)?" + SeUnitEn + @"(?:\s+(?:straight|in\s+a\s+row|running|on\s+end|now|already))?\b|(?:已经|都|我)?(?:连着|连续|一连)(?:" + SeNumZh + @")(?:天|晚|个晚上|个早上)(?:都)?(?:没|吃|熬|睡|加班|写|赶|在)[^，,。]{0,12}(?:了|过)", Loose),
        SeCount = new(@"\b(?<n>" + SeNumEn + @")\s+(?:(?:consecutive|straight)\s+)?(?<u>" + SeUnitEn + @")\s+" + SeRowEn + @"\b|\b(?<n>" + SeNumEn + @")\s+(?:consecutive|straight)\s+(?<u>" + SeUnitEn + @")\b|\b(?<x>next|coming|following)\s+(?<n>" + SeNumEn + @")\s+(?<u>" + SeUnitEn + @")\b"
            + @"|(?:连着|连续|一连|接连|连)\s*(?<n>" + SeNumZh + @")\s*个?(?<u>天|晚上?|早上?|上午|下午|中午|夜)|(?<n>" + SeNumZh + @")天(?:连着|连续)|(?<x>接下来|之后|往后|未来|后面|以后)的?(?:这)?(?<n>" + SeNumZh + @")个?(?<u>天|晚上?|早上?|上午|下午)", Loose),
        SeForDays = new(@"\bfor\s+(?<n>" + SeNumEn + @")\s+(?<u>" + SeUnitEn + @")\b", Loose),
        SeWeeklyEn = new(@"\b(?:every|each)\s+(?:single\s+)?(?<w>" + SeWd + @"(?:\s*(?:,|\band\b|&)\s*(?:and\s+)?" + SeWd + ")*)", Loose),
        SeWeeksEn = new(@"\b(?<n>" + SeNumEn + @")\s+(?:weeks|wks|times|sessions)\b", Loose),
        SeWeekdaysEn = new(@"\b(?:(?:next|coming|following)\s+(?<n>" + SeNumEn + @")\s+(?<w>" + SeWd + @")|(?<n>" + SeNumEn + @")\s+(?<w>" + SeWd + @")\s+" + SeRowEn + ")", Loose),
        SeWeeklyZh = new("每个?(?:周|星期|礼拜)(?<w>[一二三四五六日天](?:[、,，和跟及]?(?:周|星期|礼拜)?[一二三四五六日天](?!点|个|号|月|十|分))*)", Loose),
        SeWeeksZh = new("(?<n>" + SeNumZh + ")个?(?:周|星期|礼拜)(?![一二三四五六日天末])|(?<n>" + SeNumZh + ")次", Loose),
        SeWeekdaysZh = new("(?:接下来|之后|往后|未来|连续|连着|一连|后面|以后)的?(?<n>" + SeNumZh + ")个?(?:周|星期|礼拜)(?<w>[一二三四五六日天])", Loose),
        SeBesideEn = new(@"\b(?<e>(?:each|every\s+one|all|both)\s+(?:of\s+)?)?(?<the>the\s+)?(?:(?:last|final)\s+)?(?<n>" + SeNumEn + @")\s+(?<u>" + SeUnitEn + @")\s+(?:right\s+|just\s+|leading\s+up\s+)?(?<r>before|after|to|following)\s+(?<x>[^,.;!?]{2,40})", Loose),
        SeBesideZh = new("(?<x>[^，,。；！？!?\\s]{0,20}?)(?:的|之)?(?<r>前|后)面?的?这?(?<n>" + SeNumZh + ")个?(?:天|晚|早上|晚上)", Loose),
        SeOneOrOther = new(@"\bor\b|\bnot\b|或|还是|不是|要么", Loose);

    private static int SeN(string n) => Regex.Replace(n.Trim(), @"\s+", " ").ToLowerInvariant() switch { "couple of" or "two" or "两" or "二" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, "six" or "六" => 6, "seven" or "七" => 7, var d => int.TryParse(d, NumberStyles.None, CultureInfo.InvariantCulture, out var k) ? k : 0 };

    /// <summary>One day as it is said; behind another one ("monday, wednesday and thursday", 「下周一、三、五」) the next of that name.</summary>
    private static DateTime? SeDayOf(string token, DateTime today, DateTime? after)
    {
        var t = Regex.Replace(token.Trim(), @"^(?:the|on)\s+|['’]s$", string.Empty, Loose).Trim();
        if (Regex.IsMatch(t, @"^元旦$|^new\s+year['’]?s?(?:\s+day)?$", Loose)) return new DateTime(today.DayOfYear == 1 ? today.Year : today.Year + 1, 1, 1);
        if (Regex.IsMatch(t, @"^new\s+year['’]?s\s+eve$", Loose)) return new DateTime(today.Year, 12, 31);
        // "tue 29, thu 31 and sat 2"
        if (Regex.Match(t, @"^(?:" + SeWd + @",?\s+(?:the\s+)?)?(?<n>\d{1,2})(?:st|nd|rd|th|[号日])?$", Loose) is { Success: true } bare)
        {
            var (n, from) = (int.Parse(bare.Groups["n"].Value, CultureInfo.InvariantCulture), after ?? today);
            if (n is < 1 or > 31) return null;
            var month = new DateTime(from.Year, from.Month, 1);
            if (n < from.Day || after is not null && n == from.Day) month = month.AddMonths(1);
            while (n > DateTime.DaysInMonth(month.Year, month.Month)) month = month.AddMonths(1);
            // "monday 5 and friday 6": hours, when the fifth is no Monday
            return Regex.Match(t, "^" + SeWd, Loose) is { Success: true } called && RelativeDates.WeekdayNamed(called.Value) is { } itsName && month.AddDays(n - 1).DayOfWeek != itsName ? null : month.AddDays(n - 1);
        }

        var letter = t.Length == 1 ? "日一二三四五六".IndexOf(t == "天" ? '日' : t[0]) : -1;
        var weekday = letter >= 0 ? (DayOfWeek)letter : RelativeDates.WeekdayNamed(Regex.Replace(t, @"(?<=day)s$", string.Empty, Loose));
        if (weekday is { } wd && after is { } behind)
        {
            var d = behind.AddDays(1);
            while (d.DayOfWeek != wd) d = d.AddDays(1);
            return d;
        }

        if (letter >= 0) return null;
        var days = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(t, today), today), today).Select(d => d.Date.Date).Distinct().ToList();
        return days is not [var one] ? null : weekday is not null && one == today ? today.AddDays(7) : one;
    }

    /// <summary>The days that one sentence asks the same thing for, two to seven of them, counted from its own words; null when it says no such thing.</summary>
    /// <param name="first">The first day the reader heard, <see cref="DateTime.MinValue"/> when it heard none: "the next three nights" may begin tonight.</param>
    /// <param name="thing">The day of the thing that "the two days before it" leans on.</param>
    internal static List<DateTime>? SeDaysOf(string words, DateTime today, DateTime first, DateTime thing)
    {
        var zh = words.Any(SearchTerms.IsCjk);
        words = SeNotEvery.Replace(SeEachMonth(words), " ");
        // "every evening next week except wednesday"
        var but = (zh ? SeButZh : SeButEn).Matches(words).Select(m => (m.Index, m.Length, Day: SeDayOf(m.Groups["d"].Value, today, null))).Where(b => b.Day is not null).ToList();
        foreach (var b in but.OrderByDescending(b => b.Index)) words = words.Remove(b.Index, b.Length);
        static List<DateTime> Run(DateTime from, int n) => [.. Enumerable.Range(0, Math.Clamp(n, 0, 40)).Select(i => from.AddDays(i))];
        List<DateTime>? Good(IEnumerable<DateTime> days) => days.Select(d => d.Date).Where(d => d >= today && but.All(b => b.Day != d && !(b.Day!.Value.DayOfWeek == d.DayOfWeek && !Regex.IsMatch(words, @"\d+\s*[号日]") && but.Count == 1 && (d - b.Day.Value).Days % 7 == 0))).Distinct().Order().ToList() is { Count: >= 2 and <= SeMost } kept ? kept : null;
        DateTime? From() => SeFrom.Match(words) is { Success: true } f ? SeDayOf(f.Groups["d"].Value, today, null) : null;
        var every = SeEvery.IsMatch(words);

        // "the two days before it", 「考试前三天，每天晚上」
        if (thing != DateTime.MinValue && SeBesideEn.Match(words) is { Success: true } be && (be.Groups["e"].Success || be.Groups["the"].Success || every) && SeN(be.Groups["n"].Value) is var nb and > 1)
            return Good(be.Groups["r"].Value.ToLowerInvariant() is "after" or "following" ? Run(thing.AddDays(1), nb) : Run(thing.AddDays(-nb), nb));
        if (thing != DateTime.MinValue && zh && SeBesideZh.Match(words) is { Success: true } bz && (every || words.Contains('连') || words.Contains('都')) && SeN(bz.Groups["n"].Value) is var nz and > 1)
            return Good(bz.Groups["r"].Value == "后" ? Run(thing.AddDays(1), nz) : Run(thing.AddDays(-nz), nz));

        // "tues and thurs for the next two weeks", "every tuesday in january"
        if (EvRowDays(words, today) is { Count: > 1 } row9) return Good(row9);
        // "every saturday for the next three weeks", 「接下来三个周日」
        var weekly = zh ? SeWeeklyZh.Match(words) : SeWeeklyEn.Match(words);
        var ofThem = zh ? SeWeekdaysZh.Match(words) : SeWeekdaysEn.Match(words);
        var weeks = ofThem.Success ? SeN(ofThem.Groups["n"].Value) : weekly.Success && (zh ? SeWeeksZh : SeWeeksEn).Match(words) is { Success: true } wk ? SeN(wk.Groups["n"].Value) : 0;
        if (weeks > 1)
        {
            var named = (zh ? Regex.Matches((ofThem.Success ? ofThem : weekly).Groups["w"].Value, "[一二三四五六日天]") : Regex.Matches((ofThem.Success ? ofThem : weekly).Groups["w"].Value, SeWd, Loose))
                .Select(m => SeDayOf(m.Value, today, today)?.DayOfWeek).OfType<DayOfWeek>().Distinct().ToList();
            var from = From() ?? (first > today ? first : today.AddDays(1));
            // "for three times", of one weekday
            return Good(named.SelectMany(w => { var d = from; while (d.DayOfWeek != w) d = d.AddDays(1); return Enumerable.Range(0, weeks).Select(i => d.AddDays(7 * i)); }));
        }

        // "three nights in a row from monday", 「从周一起连着三天」, "the next three days"
        // "i have been eating toast for three days straight" tells what was
        var count = SePastRun.Replace(words, " ") is var ahead9 && ahead9.Length < words.Length ? SeCount.Match(ahead9) : SeCount.Match(words);
        if (!count.Success && From() is not null) count = SeForDays.Match(words);
        if (count.Success && SeN(count.Groups["n"].Value) is var n and > 1)
        {
            var rest = words.Remove(count.Index, count.Length);
            var single = (zh ? Regex.Matches(rest, SeDayZh) : Regex.Matches(rest, SeDayEn, Loose)).Select(m => SeDayOf(m.Value, today, null)).OfType<DateTime>().Distinct().ToList();
            var from = From() ?? (single is [var one] ? one : first == today || first == today.AddDays(1) ? first : first > today && !count.Groups["x"].Success ? first : today.AddDays(1));
            return Good(Run(from, n));
        }

        // "every day from 29 dec to 2 jan", 「29号到1月1号整天」
        foreach (Match r in (zh ? SeRangeZh : SeRangeEn).Matches(words))
        {
            // 「周一到周三晚上七点到八点练琴」, "mon to wed 7 to 8 pm piano": the hours of each of those days (12-28)
            if (!every && !SeAllDay.IsMatch(words) && !SeHasHour.IsMatch(words) && !HourSaid.IsMatch(words)) break;
            var (a, b) = (r.Groups["a"].Value.Trim(), r.Groups["b"].Value.Trim());
            // 「8号到12号下午两点开会」, said on the tenth: it has begun, and no such stretch of next month was meant. The rules ask about the days that have passed (five cards in January, 12-29)
            if (Regex.Match(a, @"^(\d{1,2})\s*[号日]?$") is { Success: true } begun && Regex.Match(b, @"^(\d{1,2})\s*[号日]$") is { Success: true } ends && SeN(begun.Groups[1].Value) is var d1 && SeN(ends.Groups[1].Value) is var d2 && d1 < today.Day && d2 >= today.Day) return null;
            var plain = Regex.IsMatch(a, @"^(?:\d{1,2}月)?\d{1,2}$");
            // "2 to 4 january": the month stands behind the second; "7 to 9" are no days
            if (plain && !Regex.IsMatch(b, @"\d")) continue;
            var until = SeDayOf(b, today, null);
            var since = plain && until is { } u && int.TryParse(Regex.Match(a, @"\d{1,2}$").Value, NumberStyles.None, CultureInfo.InvariantCulture, out var da) ? a.Contains('月') ? SeDayOf(a + "日", today, null) : da < u.Day ? u.AddDays(da - u.Day) : SeDayOf(da + "号", today, null) : SeDayOf(a, today, null);
            if (since is not { } s) continue;
            until = SeDayOf(b, today, s);
            if (until is not { } e || e <= s) continue;
            var days = Run(s, (e - s).Days + 1);
            return Good(SeWeekday.IsMatch(words) ? days.Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) : days);
        }

        // "every evening next week", "every morning until friday"
        if (every && !weekly.Success)
        {
            if (SeUntil.Match(words) is { Success: true } till && SeDayOf(till.Groups["b"].Value, today, null) is { } last)
            {
                var from = From() ?? (first == today ? today : today.AddDays(1));
                return last > from ? Good(Run(from, (last - from).Days + 1)) : null;
            }

            if (SeInWeek.Match(words) is { Success: true } week)
            {
                var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + (week.Groups["w"].Value.ToLowerInvariant() is "next" or "下" ? 7 : 0));
                return Good(Run(monday, 7).Where(d => d > today && !(SeWeekday.IsMatch(words) && d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)));
            }
        }

        // "monday, wednesday and thursday next week", 「下周二三四」
        if (weekly.Success) return null;
        foreach (Match l in (zh ? SeListZh : SeListEn).Matches(words))
        {
            if (SeOneOrOther.IsMatch(words)) break;
            var days = new List<DateTime>();
            var tokens9 = l.Groups["d"].Captures.Select(c => c.Value.Trim()).ToList();
            for (var i9 = 0; i9 < tokens9.Count; i9++)
            {
                var token = tokens9[i9];
                // 「8月19号周三」, "wednesday, 30 december": a date and its weekday are one day (12-28)
                if (i9 > 0 && days.Count > 0 && RelativeDates.WeekdayNamed(token) is { } called9 && !Regex.IsMatch(token, @"\d|下|next", Loose) && Regex.IsMatch(tokens9[i9 - 1], @"\d|[一二三四五六七八九十]\s*[号日]|元旦|new\s+year|今|明|后天|today|tomorrow", Loose) && days[^1].DayOfWeek == called9) continue;
                if (i9 > 0 && days.Count > 0 && Regex.IsMatch(token, @"\d", Loose) && !Regex.IsMatch(tokens9[i9 - 1], @"\d", Loose) && RelativeDates.WeekdayNamed(tokens9[i9 - 1]) is { } before9 && SeDayOf(token, today, null) is { } dated9 && dated9.DayOfWeek == before9) { days[^1] = dated9; continue; }
                var day = SeDayOf(token, today, days.Count > 0 ? days[^1] : null);
                // 「周六、周日、下周一」, "tuesday and thursday next week"
                if (day is null) { days.Clear(); break; }
                if (days.Count == 0 && !zh && Regex.IsMatch(words[(l.Index + l.Length)..], @"^\s*(?:of\s+)?next\s+week\b", Loose) && RelativeDates.WeekdayNamed(token) is not null) day = SeDayOf("next " + token, today, null) ?? day;
                days.Add(day.Value);
            }

            if (days.Count > 1) return Good(days);
        }

        return null;
    }

    private static readonly Regex SeCutEn = new(@"\s*,?\s*(?:\b(?:on|for|from|starting|beginning|over|across)\s+)?(?:" + SeRangeWord + @"|\b(?:every|each)\s+(?:single\s+)?(?:day|night|evening|morning|afternoon|lunchtime|weekday|week|" + SeWd + @")(?:\s*(?:,|\band\b|&)\s*(?:and\s+)?" + SeWd + @")*|\bdaily\b|\bnightly\b|\bweekly\b"
            + @"|\b(?:each\s+of\s+|all\s+)?the\s+(?:(?:last|final|next|coming|following)\s+)?" + SeNumEn + @"\s+(?:" + SeUnitEn + @"|weeks|" + SeWd + @")(?:\s+(?:before|after)\s+[^,.]{2,30}?(?=\s+(?:from|at)\b|,|\.|$))?|\b(?:next\s+)?" + SeNumEn + @"\s+(?:(?:consecutive|straight)\s+)?(?:" + SeUnitEn + @"|weeks)(?:\s+" + SeRowEn + @")?\b|" + SeDayEn + @"(?:\s*(?:,|\band\b|&)\s*(?:and\s+)?" + SeDayEn + ")*)", Loose),
        SeCutZh = new("[，,]?\\s*(?:从|自|在)?(?:" + SeDayZh + "(?:\\s*(?:到|至|-|–|—|~|～)\\s*(?:" + SeDayZh + "|[一二三四五六日天](?![点个])))?(?:起|开始)?|(?:接下来|之后|往后|未来|连着|连续|一连|后面|以后|共|一共|持续)的?" + SeNumZh + "个?(?:天|晚上?|周|星期|礼拜)[一二三四五六日天]?|" + SeNumZh + "天(?:连着|连续)?|每个?(?:周|星期|礼拜)[一二三四五六日天]?|每(?:天|日)|每个?(?=早|晚|上午|下午|中午)|天天|[^，,。]{0,8}前" + SeNumZh + "天|都(?=要|去|有|在)|各(?=.一次))的?[，,]?", Loose),
        SeHasHour = new(@"\d\s*(?:[ap]\.?m\b|[:.]\d\d)|\b(?:at|from|to|till|until)\s+\d|\b(?:noon|midnight|midday)\b|[\d一二两三四五六七八九十]\s*点|\d[:：]\d\d|中午|半夜", Loose),
        SeBesideLead = new(@"^(?:it|that|this|then|them)\b|^(?:那个?|它|这个?)?$", Loose);

    private static readonly Regex SeNicely = new(@"^\W*(?:(?:hey|hi|ok(?:ay)?|so|and|pls|please)[,\s]+)*(?:could|can|would|will)\s+(?:you|u|we)\b(?!.*\b(?:free|clash|fit)\b)|^\W*(?:能不能|可不可以|可以|能|麻烦|请)(?:帮|给|替)我", Loose),
        SeOneMoreOf = new(@"\b(?:too|also|as\s+well|again|another|one\s+more|same)\b|也|再|还(?:有|要|来)|一样|同样", Loose),
        SeBareWeekday = new(@"(?<![这本下上周])(?:周|星期|礼拜)[一二三四五六日天]|(?<!\b(?:this|next|last)\s)\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b", Loose),
        SeNoEnd = new(@"^(?!.*(?:\b(?:to|till?|until|long)\b|-|–|到|至|小时|分钟|钟头|刻钟)).*$", Loose);

    /// <summary>The turn whose reading was worked out here, by the student's own words: no later check asks who said it. The second is of what stands as the program wrote it.</summary>
    private int _seSure, _seOwn;

    private static readonly Regex SePlainAdd = new(@"^\s*(?:Add\s+(?!a\s+note\b)[^,.]{2,60}\s(?:on|at|from|today|tomorrow|tonight)\b|加[^，,。]{1,30}[，,])");

    private const string SeRangeWord = "(?:" + SeDayEn + @"|\d{1,2})\s*(?:\bto\b|\btill?\b|\buntil\b|\bthrough\b|\bthru\b|-|–|—)\s*" + SeDayEn;

    /// <summary>The day of the thing that "the two days before it" leans on: the one named in the sentence, else the one that was just spoken of.</summary>
    private DateTime SeBesideDay(string words, List<MeaningLine> known)
    {
        var m = words.Any(SearchTerms.IsCjk) ? SeBesideZh.Match(words) : SeBesideEn.Match(words);
        if (!m.Success) return DateTime.MinValue;
        var x = Regex.Replace(m.Groups["x"].Value.Trim(), @"\s+(?:for|from|at|to)\s.*$", string.Empty, Loose);
        var dated = known.Where(l => l.Day is not null).ToList();
        List<DateTime> In(string text) => [.. dated.Where(l => GwNames(text, l.Name)).Select(l => l.Day!.Value.Date).Distinct()];
        if (!SeBesideLead.IsMatch(x) && In(x) is [var named]) return named;
        // 「考前三天每天晚上」
        if (Regex.IsMatch(x, @"考$|\b(?:exam|final|test)s?\b", Loose) && dated.Where(l => TitleExam.IsMatch(l.Name)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var exam]) return exam;
        if (In(words) is [var inIt]) return inIt;
        foreach (var told in Enumerable.Reverse(_talkSoFar).Take(2))
            if (dated.Where(l => told.Answer.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var spoken]) return spoken;
        return DateTime.MinValue;
    }

    /// <summary>The sentence asks the same thing for several days: the reader is asked for its name and hours before any rule takes the first of the days.</summary>
    private bool SeSeveral(string said) => NwReader && ArListed(said) || NwReader && said.Length is > 6 and <= 260 && !said.Contains('\n') && (SeNicely.IsMatch(said) || !AsksByForm(said) && !Regex.IsMatch(said, "[？?]|吗|哪天", Loose)) && OneSpelling.Of(said) is var words
        && (SeDaysOf(words, FrameClock().Date, DateTime.MinValue, DateTime.MinValue) is not null || (words.Any(SearchTerms.IsCjk) ? SeBesideZh : SeBesideEn).IsMatch(words) && SeDaysOf(words, FrameClock().Date, DateTime.MinValue, FrameClock().Date.AddDays(30)) is not null);

    /// <summary>"Add gym every morning from monday to wednesday from 7 am to 8" without its days: the name, and what stands behind it.</summary>
    private static (string Name, string Tail) SeParts(string one, bool zh)
    {
        var bare = (zh ? SeCutZh.Replace(one[1..], m => m.Index == 0 ? m.Value : "，") : SeCutEn.Replace(one, " ")).Trim();
        bare = zh ? "加" + Regex.Replace(bare, "[，,]{2,}", "，").Trim() : Regex.Replace(Regex.Replace(bare, @"\s+", " "), @"\s+(?=[,.])", string.Empty);
        var name = NewName(bare.TrimEnd('.', '。'), zh);
        var at = name.Length > 0 ? bare.IndexOf(name, StringComparison.OrdinalIgnoreCase) : -1;
        return at < 0 ? (string.Empty, string.Empty) : (name, bare[(at + name.Length)..].Trim(' ', '，', ',', '.', '。'));
    }

    /// <summary>"oh and saturday the 2nd too", "one more on the 9th, as usual", 「周五也来一次」: one more of a thing that is there, at its hours when none are said.</summary>
    private Meaning? SeAnother(Meaning read, string add, string words, List<MeaningLine> known, bool zh)
    {
        if (!SeOneMoreOf.IsMatch(words) && !ArLikeIt.IsMatch(words) || words.Length > 120 || SeParts(add, zh) is not ({ Length: > 1 } name, var tail)) return null;
        // 「那就改成礼拜三晚上 同样几点到几点」 with two of them on other days: the one whose hours the reader took from the talk (12-28)
        var same9 = known.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && l is { Due: false, Start: not null, End: not null }).ToList();
        var heard9 = IntentFrame.AllTimes(tail) is [{ AmPmUnclear: false, Start: { Length: > 0 } h0, End: { Length: > 0 } h1 }] ? same9.LastOrDefault(l => l.Start == ArTime(h0) && l.End == ArTime(h1)) : null;
        if ((heard9 ?? same9.LastOrDefault()) is not { Start: { } from, End: { } till } like) return null;
        // "the anatomy lab on monday, stick one just like it on this friday"
        var said9 = AkDaysOf(words).Select(d => d.Date).Distinct().ToList();
        if (said9.Count == 2 && like.Day is { } itsDay9) said9.RemoveAll(d => d == itsDay9.Date);
        if (said9 is not [var day]) return null;
        var today = FrameClock().Date;
        // said on a Friday, "friday" is the coming one
        if (day == today && (SeBareWeekday.IsMatch(words) || WeekdaysIn(words).Any() && from <= TimeOnly.FromDateTime(FrameClock()))) day = day.AddDays(7);
        if (day < today || known.Any(l => l.Day?.Date == day && l.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return null;
        var timed = HourSaid.IsMatch(words) || BareHourIn(words) is not null || MinutesSaid(words) is not null;
        if (timed && !SeHasHour.IsMatch(tail)) return null;
        // 「周五也来一次 不过只练半小时，还是八点开始」, heard as half past eight: the one hour that was typed, and the length
        if (timed && HourSaid.Matches(words).Count == 1 && MinutesSaid(words) is { TotalMinutes: >= 5 and <= 600 } takes9 && FbHourIn(HourSaid.Match(words).Value, from) is { } at9 && at9.ToTimeSpan() + takes9 < TimeSpan.FromHours(24))
        {
            FwHour(at9, at9.Add(takes9));
            tail = zh ? $"{at9:HH\\:mm}到{at9.Add(takes9):HH\\:mm}" : $"from {at9:HH\\:mm} to {at9.Add(takes9):HH\\:mm}";
            _seOwn = _sentenceFrom;
        }

        if (!timed)
        {
            FwHour(from, till);
            tail = zh ? $"{from:HH\\:mm}到{till:HH\\:mm}" : $"from {from:HH\\:mm} to {till:HH\\:mm}";
            _seOwn = _sentenceFrom;
        }

        FtCounted(day);
        _seDays.Add(day);
        _seSure = _sentenceFrom;
        NoteMeant("by the words themselves: one more of it on " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return new Meaning(MeaningReader.Order, read.Lean, [zh ? $"加{name}，{FtDate(day, true)}{tail}。" : $"Add {name} on {FtDate(day, false)} {tail}."]);
    }

    /// <summary>One new thing on several days: the name and the hours as the reader heard them, the days as they are counted from the words.</summary>
    private Meaning? SeRead(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        _seDays.Clear();
        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return null;
        if (SeLonger(read, words, zh) is { } longer) return longer;
        if (_seTyped is { } asTyped && asTyped.Length > words.Length) words = OneSpelling.Of(asTyped);   // "for the next three weeks" is cut off for the older rules, that put down one week only
        var today = FrameClock().Date;
        var adds = read.Say.Select(s => s.Trim()).Where(s => !FbNewTask.IsMatch(s) && VerbOf(s.TrimEnd('.', '。'), zh) == "add").ToList();
        if (adds.Count == 0 || SeOneOrOther.IsMatch(words) && adds.Count > 1) return null;
        // 「12月25日周四下午两点小组讨论」, and the 25th is a Friday: one day, written wrongly, and no two days. The program asks which is meant (22a D4; two cards with both built-in models, 12-29)
        if (OqDayWrong(words) || adds.Count == 1 && OqOneDay.IsMatch(words)) { NoteMeant("a date and the weekday beside it: one day"); return null; }
        if (adds is [{ } more9] && read.Say.Count == 1 && SeAnother(read, more9, words, known, zh) is { } another) return another;
        var firsts = adds.SelectMany(AkDaysOf).Select(d => d.Date).ToList();
        var days = SeDaysOf(words, today, firsts.Count > 0 ? firsts[0] : DateTime.MinValue, SeBesideDay(words, known));
        // 「周四到周五」, said on a Friday: the Friday behind that Thursday, and not today
        // 「元旦到1月3号我都回家」: a holiday at the end of the stretch was said as well (12-28)
        var ends9 = (zh ? SeRangeZh : SeRangeEn).Match(words) is { Success: true } r9 ? new[] { SeDayOf(r9.Groups["a"].Value, today, null)?.Date, SeDayOf(r9.Groups["b"].Value, today, null)?.Date } : [];
        bool Typed9(DateTime d) => AkDaysOf(words).Any(x => x.Date == d.Date) || WeekdaysIn(words).Contains(d.DayOfWeek) || ends9.Contains(d.Date);
        // "yuki is visiting from sunday until monday", read as "from sunday to monday, all day": a stretch whose two ends were typed (12-28)
        if (days is null && adds is [{ } stretched] && SeAllDay.IsMatch(stretched) && !NtHasHour(words, today) && SeDaysOf(OneSpelling.Of(stretched), today, DateTime.MinValue, DateTime.MinValue) is { Count: > 1 } heard9
            && AkDaysOf(words).Select(d => d.Date).ToList() is { Count: > 0 } saidDays9 && (Typed9(heard9[0]) || heard9[0] == today) && Typed9(heard9[^1])) days = heard9;
        // 「化学小测改9月4日，9月9号4点还有个给我妈打电话」: the fourth is where the test goes, and no day of the call (12-28)
        if (days is not null && read.Say.Count > adds.Count)
        {
            var elsewhere = read.Say.Where(s => !adds.Contains(s.Trim())).SelectMany(AkDaysOf).Select(d => d.Date).Where(d => !firsts.Contains(d)).ToHashSet();
            if (elsewhere.Count > 0 && days.Any(elsewhere.Contains) && (days = [.. days.Where(d => !elsewhere.Contains(d))]).Count < 2) days = null;
        }

        var ofMonth9 = days is not null && (zh ? EvWeeklyMonthZh : EvWeeklyMonthEn).IsMatch(words);
        var parts = adds.Select(a => SeParts(ofMonth9 ? zh ? Regex.Replace(EvWeeksTail.Replace(a, string.Empty), "(?:1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])月份?(?:的|里)?(?=每)", string.Empty) : EvWeeklyMonthEn.Replace(EvWeeksTail.Replace(a, string.Empty), string.Empty) : EvWeeksTail.Replace(a, string.Empty), zh)).ToList();
        // "leila is visiting from monday until tuesday, also call me out of bed next friday": two things, and the one is a stretch of days whose ends were typed (12-28)
        if (adds.Count > 1 && parts.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            var spread9 = adds.Select(a => SeAllDay.IsMatch(a) && SeDaysOf(OneSpelling.Of(a), today, DateTime.MinValue, DateTime.MinValue) is { Count: > 1 } its9 && (Typed9(its9[0]) || its9[0] == today) && Typed9(its9[^1]) ? its9 : null).ToList();
            if (spread9.Any(d => d is not null) && parts.All(p => p.Name.Length > 1))
            {
                _seSure = _sentenceFrom;
                foreach (var d in spread9.OfType<List<DateTime>>().SelectMany(d => d)) { FtCounted(d); _seDays.Add(d); }
                NoteMeant("by the words themselves: a stretch of days beside another thing");
                return new Meaning(MeaningReader.Order, read.Lean, [.. read.Say.SelectMany(s => adds.IndexOf(s.Trim()) is >= 0 and var at && spread9[at] is { } on9 ? on9.Select(d => zh ? $"加{parts[at].Name}，{FtDate(d, true)}全天。" : $"Add {parts[at].Name} on {FtDate(d, false)}, all day.") : new[] { s })]);
            }
        }

        if (days is null) return null;
        if (parts.Any(p => p.Name.Length < 2) || parts.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1) return null;
        // the reading has them all, each on its day: only the days are vouched for
        var stretch = IntentFrame.AllTimes(words) is [{ AmPmUnclear: false, EndAssumed: false, Start: { Length: > 0 } from, End: { Length: > 0 } to }] ? (From: from, To: to) : ((string From, string To)?)null;
        var same = parts.Select(p => p.Tail).Distinct().Count() == 1;
        _seSure = _sentenceFrom;
        if (firsts.Count == adds.Count && adds.Count >= days.Count && days.All(firsts.Contains) && firsts.Distinct().Count() == firsts.Count && (same || HourSaid.Matches(words).Count + IntentFrame.AllTimes(words).Count > 1) && !(stretch is not null && SeNoEnd.IsMatch(parts[0].Tail)))
        {
            foreach (var d in firsts) { FtCounted(d); _seDays.Add(d); }
            return null;
        }

        var name = parts[0].Name;
        // "run every morning next week", heard as "run next week", or without its name at all (12-28)
        if (!zh && EvDayTail.Replace(name, string.Empty) is { Length: > 1 } bare9) name = bare9;
        if (!zh && EvOnlyDayWords.IsMatch(name) && EvBeforeEvery.Match(words) is { Success: true } typedName) name = typedName.Groups["x"].Value.Trim();
        if (zh) name = Regex.Replace(name, "^各?(?<v>.)一次(?<o>.{1,3})$", "${v}${o}");   // 「各游一次泳」
        var tail = Regex.Replace(parts[0].Tail, @"^\s*(?:next|this)\s+week\b\s*,?\s*|^(?:下|这)周(?:的)?", string.Empty, Loose);   // "run next week at 7", of each day of it
        // 「28到30号每晚六点到七点」: what is left of the days is no part of the hours, nor of the name (12-28: a card called 「28到」)
        if (zh) tail = Regex.Replace(tail, @"^\s*\d{1,2}\s*(?:号|日)?\s*(?:到|至|-|~)\s*(?=[，,]|每)[，,\s]*", string.Empty);
        // 「周一三五早上七点」, heard as three hours: one was said
        if (stretch is null && HourSaid.Matches(words).Count == 1 && HourSaid.Matches(tail).Count > 1 && IntentFrame.AllTimes(words) is [{ AmPmUnclear: false, Start: { Length: > 0 } single8 }] && ArTime(single8) is { } once8)
        {
            FwHour(once8);
            tail = zh ? $"{once8:HH\\:mm}" : $"at {once8:HH\\:mm}";
        }

        // "each 4-4.45pm", heard as two hours: the one stretch that was said
        if ((!SeHasHour.IsMatch(tail) || !same || SeNoEnd.IsMatch(tail)) && stretch is { } hours9)
        {
            if (TimeOnly.TryParse(hours9.From, CultureInfo.InvariantCulture, out var h0) && TimeOnly.TryParse(hours9.To, CultureInfo.InvariantCulture, out var h1)) FwHour(h0, h1);
            tail = zh ? $"{hours9.From}到{hours9.To}" : $"from {hours9.From} to {hours9.To}";
        }

        // 「每天早上七点跑步半小时」, heard as until eight: as long as was said (12-28)
        if (stretch is null && HourSaid.Matches(words).Count == 1 && MinutesSaid(words) is { TotalMinutes: >= 5 and <= 720 } long9 && IntentFrame.AllTimes(tail) is [{ AmPmUnclear: false, Start: { Length: > 0 } s9 }] && ArTime(s9) is { } from9 && from9.ToTimeSpan() + long9 < TimeSpan.FromHours(24))
        {
            FwHour(from9, from9.Add(long9));
            tail = zh ? $"{from9:HH\\:mm}到{from9.Add(long9):HH\\:mm}" : $"from {from9:HH\\:mm} to {from9.Add(long9):HH\\:mm}";
        }

        // "2 to 4 january, all day", heard as from two to four
        if (SeAllDay.IsMatch(words) && !HourSaid.IsMatch(words) && !Regex.IsMatch(words, @"\d\s*[ap]\.?m\b|\d[:.]\d{2}", Loose)) tail = zh ? "全天" : ", all day";
        else if (!SeHasHour.IsMatch(tail))
        {
            if (!SeAllDay.IsMatch(words) && !SeAllDay.IsMatch(tail)) { _seSure = 0; return null; }
            tail = zh ? "全天" : ", all day";
        }
        else if (Regex.IsMatch(tail, @"^all\s+day$|^全天$", Loose)) tail = zh ? "全天" : ", all day";
        foreach (var d in days) { FtCounted(d); _seDays.Add(d); }
        NoteMeant($"by the words themselves: {days.Count} days, counted: {string.Join(' ', days.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))}");
        // 「周一周三早上七点到八点健身，周五六点到七点」: what is said of another day stays as it was read (12-28)
        var apart = adds.Where(a => adds.Count > 1 && HourSaid.Matches(words).Count > 1 && AkDaysOf(a).Select(d => d.Date).ToList() is [var its9] && !days.Contains(its9) && !(its9 == today && days.Contains(today.AddDays(7))) && (WeekdaysIn(words).Contains(its9.DayOfWeek) || AkDaysOf(words).Any(d => d.Date == its9))).ToList();
        foreach (var d in apart.SelectMany(AkDaysOf)) { FtCounted(d.Date); _seDays.Add(d.Date); }
        var others = read.Say.Where(s => !adds.Contains(s.Trim()) || apart.Contains(s.Trim())).ToList();
        return new Meaning(MeaningReader.Order, read.Lean, [.. days.Select(d => zh ? $"加{name}，{FtDate(d, true)}{tail}。" : $"Add {name} on {FtDate(d, false)}{(tail.StartsWith(',') ? tail : " " + tail)}."), .. others]);
    }

    /// <summary>A card, or an entry that came of one, as it stands now.</summary>
    private sealed record SeItem(string Id, string Title, DateTime Day, TimeOnly? Start, TimeOnly? End, bool Waits, int Turn);

    /// <param name="Of">Those of them that the sentence speaks of.</param>
    /// <param name="Set">All of that name that this talk has put down.</param>
    /// <param name="Said">The words themselves say which ("the tuesday one", 「全部」); otherwise the sentence only comes right behind the one that put them there.</param>
    private sealed record SeChoice(IReadOnlyList<SeItem> Of, IReadOnlyList<SeItem> Set, bool Said);

    private static readonly Regex SeStartAt = new(@"^\s*(?:start|begin)\s+(?:at|from)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)\s*\.?$|^的?(?:开始时间)(?:改|挪|调|定|换)?(?:到|成|为|在)(?<h>[^。]{2,12})。?$", Loose);

    private SeChoice? _seOf;

    /// <summary>"oh and friday", 「周五也是」: one more of what was put down just now.</summary>
    private static readonly Regex SeAndDay = new(@"^\W*(?:(?:oh|ok(?:ay)?|yeah|yes|btw|actually|so|pls|please)[,\s]+)*(?:(?:and|also|plus|\+|&|add)\s+)+(?:on\s+|for\s+)?(?<d>" + SeDayEn + @")(?:\s+(?:too|as\s+well|also|please|pls))*\W*$|^\W*(?:(?:oh|ok(?:ay)?|yeah|yes|and|actually)[,\s]+)*(?:on\s+)?(?<d>" + SeDayEn + @")\s+(?:too|as\s+well|also)(?:\s+(?:please|pls))?\W*$"
        + "|^\\W*(?:(?:哦|噢|对|嗯|然后|还有|那|再|对了)[，,\\s]*)*(?<d>" + SeDayZh + ")(?:那天|那次)?(?:也是|也一样|也要|也算|也有|也得|也去|也在|也加上?|也来一[个次]|同样|一样)(?:的|哈|吧|啊|哦)*\\W*$|^\\W*(?:还有|再加(?:上|个)?|加上)(?<d>" + SeDayZh + ")(?:的|吧|哈)*\\W*$", Loose);

    private string? SeAlsoOn(string s, bool zh)
    {
        if (s.Length > 40 || SeAndDay.Match(s) is not { Success: true } too || CwCards(0) is not [{ Name.Length: > 1, Item.Kind: "block" } made, ..] || SeDayOf(too.Groups["d"].Value, FrameClock().Date, null) is not { } on || on < FrameClock().Date) return null;
        if (CwCards(0).Any(c => c.Name == made.Name && c.Item.Day == DateOnly.FromDateTime(on))) return null;
        return made.Item is { Start: { } from, End: { } till } ? zh ? $"加{made.Name}，{FtDate(on, true)}{from:HH\\:mm}到{till:HH\\:mm}" : $"Add {made.Name} on {FtDate(on, false)} from {from:HH\\:mm} to {till:HH\\:mm}"
            : zh ? $"加{made.Name}，{FtDate(on, true)}全天" : $"Add {made.Name} on {FtDate(on, false)}, all day";
    }

    /// <summary>The days counted for the cards of one sentence: no check writes them back to the one that was spelt out.</summary>
    private readonly HashSet<DateTime> _seDays = [];

    /// <summary>The sentence as it was typed, before anything was cut off for the older rules.</summary>
    private string? _seTyped;

    /// <summary>Those of the set that the last sentences spoke of by themselves: "the others" are not they.</summary>
    private IReadOnlyList<string> _seTouched = [];

    /// <summary>Which card each plain sentence is about, when several of one name are changed one after the other.</summary>
    private IReadOnlyDictionary<string, string> _seIds = new Dictionary<string, string>();

    private static readonly Regex SeOneOnEn = new(@"(?:\b(?:the|that|my)\s+)?(?<d>" + SeDayEn + @")(?:['’]?s)?\s+(?:one|session|slot|class|card|bit|half|part|lesson|practice|entry)\b|\b(?:the|that)\s+(?<d>" + SeWd + @")\s+(?:evening|night|morning|afternoon|shift|run|time)\b|\bthe\s+one\s+(?:on|for|from)\s+(?<d>" + SeDayEn
            + @")|\b(?<d>" + SeWd + @")(?<=s)\s+(?:should|is|was|got|gets|needs?|has|can|will|at|to|now|off|cancelled|moved|ends?|starts?|finishes)\b", Loose),
        SeOneOnZh = new("(?<d>" + SeDayZh + "(?:早上|上午|中午|下午|晚上|晚)?)(?:的那|那|的)(?:一)?(?:个|次|天|晚|场|节|段|张|条|班|趟)?", Loose),
        SeNthEn = new(@"\b(?:the\s+)?(?:very\s+)?(?<o>first|second|third|fourth|fifth|sixth|last|final|middle|1st|2nd|3rd|4th)\s+(?:one|session|slot|class|shift|day|evening|night|morning|afternoon|bit|half|part|time|run|card|lesson|entry|(?:out\s+)?of\s+(?:those|these|them|the))\b|\bday\s+(?<o>one|two|three|four|five|[1-5])\b", Loose),
        SeNthZh = new("第(?<o>[一二三四五六七1-7])(?:个|次|晚|场|节|段|张|条|回|趟|天(?!早|晚|上午|下午|中午|凌晨|再|后|前|就?要|有))|(?<o>最后)(?:一|那)?(?:个|次|天|晚|场|节|段|张|条|回|趟)|(?<o>中间)(?:的|那)?(?:一|那)?(?:个|次|天|晚|场)|(?<o>头)一?(?:个|次|天|晚|场)", Loose),
        SeBareDate = new(@"\b(?:the\s+)?(?<n>\d{1,2})(?:st|nd|rd|th)\b|(?<![\d月])(?<n>\d{1,2})[号日]", Loose),
        SeEve = new(@"\b(?:the\s+)?(?:one|day|night|evening)\s+(?:right\s+)?before\b|前一(?:天|晚)(?:那|的)", Loose),
        SeAllOf = new(@"\ball\s+(?:of\s+)?(?:them|those|these|two|three|four|five|six|seven|\d)\b|\b(?:them|they|those|these)\s+(?:are\s+)?all\b|\b(?:each|every)\s+(?:one|time|of\s+(?:them|those|these))\b|\bboth(?:\s+of\s+(?:them|those))?\b|\bthe\s+(?:whole\s+)?(?:lot|series)\b|全部|[两二三四五六七]个都|都(?=往|改|推|提|挪|换|移|延|变|是|在|不|取消|去掉|放|算|记)|每(?:次|个|回|场|节|晚|天)|一起(?=改|往|推|提|挪|取消)", Loose),
        SeOthers = new(@"\bthe\s+(?:others?|rest|remaining|other\s+(?:one|two|three|four|days|ones))\b|(?:其他|其它|剩下|余下|另外|别的)的?(?:几|[两二三四五六])?(?:个|次|天|晚|场|节|都|也|$)", Loose),
        SeDropWord = new(@"\b(?:skip|drop|cancel|remove|scrap|delete|ditch|bin|lose|forget|take\s+(?:off|out|away)|get\s+rid\s+of|leave\s+out|no\s+need\s+for|cross\s+(?:off|out))\b|\btake\s+.{2,30}?\s+(?:off|out|away)\b|\b(?:can['’]?t|cannot|won['’]?t|wont|cant|not\s+gonna|isn['’]?t\s+gonna)\s+(?:happen|work|make|do|go)\b|\b(?:isn['’]?t|is\s+not|not)\s+(?:happening|needed)\b|\bis\s+off\b|\bcalled\s+off\b|\b(?:is|was|got|been|gets?)\s+(?:just\s+|now\s+|been\s+)*cancell?ed\b|\bdon['’]?t\s+(?:need|want)\b"
            + "|不要了?|去掉|删|取消|不去|去不了|跑不了|来不了|不用(?!改|动|换)|拿掉|撤掉|划掉|省掉|作罢|免了|砍掉|不上了|不练了|不排了", Loose),
        SeKeeps = new(@"\b(?:don['’]?t|do\s+not|never|not)\s+(?:skip|drop|cancel|remove|scrap|delete|forget)\b|\b(?:keep|leave|stay)s?\b|\?|？|别(?:删|取消|去掉)|留着|保留|吗|么$", Loose),
        SeChanges = new(@"\b(?:make|move|push|shift|change|start|end|finish|extend|shorten|cut|put|bring|set|rename|call)\b|\b(?:later|earlier|longer|shorter|instead|actually)\b|改|挪|换|推|提前|延|缩|晚|早|移|写|放|记|叫", Loose);

    /// <summary>What this talk has put down under one name for several days or hours, in their order; the newest such name.</summary>
    /// <summary>A change of an entry of the calendar, and no thing of its own.</summary>
    private bool SeOfEntry(string id) => Gate.Get(id)?.Changes is [{ Target: PlannerTools.TargetScheduleUpdate }];

    private List<SeItem> SeSet()
    {
        var made = _madeAll.Where(m => _turnNo - m.Turn <= 14).Select(m => (m.Turn, Card: Gate.Get(m.Id))).Where(x => x.Card is { Status: ProposalStatus.Pending } or { Status: ProposalStatus.Approved, UndoneAt: null })
            .Select(x => (x.Turn, Card: x.Card!, Item: Planned([x.Card!]).FirstOrDefault())).Where(x => x.Item is { Kind: "block" })
            .Select(x => new SeItem(x.Card.Id, BareName(x.Item!.Title), x.Item.Day.ToDateTime(TimeOnly.MinValue), x.Item.Start, x.Item.End, x.Card.Status == ProposalStatus.Pending, x.Turn)).DistinctBy(i => i.Id).ToList();
        // of the two halves of a thing the first is the entry itself, and what was written to it is not a third one (12-28: "second bit ends at 11.15" changed the first)
        if (_arSplit is { } cut9 && _turnNo - cut9.Turn <= 8 && made.Any(i => i.Title.Equals(cut9.Name, StringComparison.OrdinalIgnoreCase) && !SeOfEntry(i.Id))) made.RemoveAll(i => i.Title.Equals(cut9.Name, StringComparison.OrdinalIgnoreCase) && SeOfEntry(i.Id));
        if (_arSplit is { } cut && _turnNo - cut.Turn <= 8 && made.Any(i => i.Title.Equals(cut.Name, StringComparison.OrdinalIgnoreCase))) made.Add(new SeItem("entry", made.First(i => i.Title.Equals(cut.Name, StringComparison.OrdinalIgnoreCase)).Title, cut.Day, cut.From, cut.Till, false, cut.Turn));   // Around.cs
        return made.GroupBy(i => i.Title, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 && g.Key.Length > 1).OrderByDescending(g => g.Max(i => i.Turn)).Select(g => g.OrderBy(i => i.Day).ThenBy(i => i.Start).ToList()).FirstOrDefault() ?? [];
    }

    /// <summary>"skip the tuesday one", 「第二次挪到晚上七点」, "all of them in room 5": which of the cards of one name are spoken of; null when the sentence is about something else.</summary>
    private const string SeMonthName = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)";
    private static readonly Regex SeMonthLast = new(@"(?<![\d:.])(?<n>\d{1,2}(?:st|nd|rd|th)?(?:\s*(?:,\s*(?:and\s+)?|\band\s+|&\s*)(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?)+)\s+(?:of\s+)?(?<m>" + SeMonthName + @")\b", Loose),
        SeMonthFirst = new(@"\b(?<m>" + SeMonthName + @")\s+(?<n>\d{1,2}(?:st|nd|rd|th)?(?:\s*(?:,\s*(?:and\s+)?|\band\s+|&\s*)(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?)+)(?![\d:.]|\s*(?:[ap]m\b|to\b|-|till?\b|until\b|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose);

    /// <summary>"on 4, 5 and 6 january": the month stands once, and is that of each of them.</summary>
    internal static string SeEachMonth(string words)
    {
        if (words.Any(SearchTerms.IsCjk)) return words;
        words = SeMonthLast.Replace(words, m => Regex.Replace(m.Groups["n"].Value, @"\d{1,2}(?:st|nd|rd|th)?", d => d.Value + " " + m.Groups["m"].Value, Loose));
        return SeMonthFirst.Replace(words, m => Regex.Replace(m.Groups["n"].Value, @"\d{1,2}(?:st|nd|rd|th)?", d => m.Groups["m"].Value + " " + d.Value, Loose));
    }

    // "swimming every morning is too much so just mon and wed next week"
    private static readonly Regex SeNotEvery = new(@"\b(?:every|each)\s+(?:single\s+)?(?:day|morning|evening|night|afternoon)\s+(?:is|was|would\s+be|feels?)\s+(?:(?:way|just|a\s+bit|a\s+little|really|kinda)\s+)*(?:too\s+\w+|overkill|unrealistic|impossible)\b|每天(?:早上|晚上|早晨|下午)?(?:都)?[^，,。]{0,6}太(?:多|累|频繁|勉强|密|赶)了?", Loose);
    private static readonly Regex SeButEn = new(@"\b(?:except(?:ing)?(?:\s+for)?|excluding|but\s+not|just\s+not|apart\s+from|other\s+than|not)\s+(?:on\s+|for\s+)?(?<d>" + SeDayEn + @")(?:\s+(?:one|though|tho|pls|please))?", Loose),
        SeButZh = new("除了?(?<d>" + SeDayZh + ")(?:那[天次个])?(?:以外|之外|外)|除了(?<d>" + SeDayZh + ")|(?<d>" + SeDayZh + ")(?:那[天次个])?(?:除外|不算|不要|不用)", Loose);

    private SeChoice? SeWhich(string said)
    {
        if (!NwReader || said.Trim().Length is < 3 or > 200 || said.Contains('\n') || Pressed(said) is not null || CurrentFrame is { Waiting: not "none" }) return null;
        var set = SeSet();
        if (set.Count < 2) return null;
        var title = set[0].Title;
        var made = set.Max(i => i.Turn);
        if (made < _sentenceBefore && !_talkSoFar.TakeLast(2).Any(t => t.Answer.Contains(title, StringComparison.OrdinalIgnoreCase))) return null;
        var words = Regex.Replace(OneSpelling.Of(said), @"\b(tomorrow|today|tonight)s\b", "$1's", Loose);   // "drop tomorrows" (12-28)
        var (today, zh) = (FrameClock().Date, words.Any(SearchTerms.IsCjk));
        SeChoice? One(IEnumerable<SeItem> its) => its.ToList() is [var one] ? new SeChoice([one], set, true) : null;
        SeChoice? OnDay(string token)
        {
            var bare = Regex.Replace(token.Trim(), @"^(?:the|that|this)\s+|(?<=day)['’]?s$|(?:早上|上午|中午|下午|晚上|晚)$", string.Empty, Loose).Trim();
            // 「周三那次」 of a set: the Wednesday it has, whichever week that is in
            if (RelativeDates.WeekdayNamed(bare) is { } wd && !Regex.IsMatch(bare, "下|next", Loose)) return One(set.Where(i => i.Day.DayOfWeek == wd));
            return SeDayOf(bare, today, null) is { } day ? One(set.Where(i => i.Day == day)) : null;
        }

        // 「7号除外」, "move them all to nine, except the 7th": that one, or all the others
        if ((zh ? SeButZh : SeButEn).Match(words) is { Success: true } but && OnDay(but.Groups["d"].Value) is { } left)
        {
            var rest = words.Remove(but.Index, but.Length);
            if (!(SeAllOf.IsMatch(rest) || SeOthers.IsMatch(rest) || SeDropWord.IsMatch(rest) || SeChanges.IsMatch(rest) || HourSaid.IsMatch(rest))) return left;
            return set.Where(i => i.Id != left.Of[0].Id).ToList() is { Count: > 0 } besides ? new SeChoice(besides, set, true) : null;
        }

        // the which-words may be those of another thing: "the tuesday meeting"
        foreach (Match on in (zh ? SeOneOnZh : SeOneOnEn).Matches(words))
        {
            // 「改到周三的晚上」, "to the friday slot": the new day
            if (Regex.IsMatch(words[..on.Index], @"(?:\bto|\bon|\buntil|\btill|改到|挪到|换到|推到|移到|放到|改成|到)\s*$", Loose)) continue;
            if (OnDay(on.Groups["d"].Value) is { } dayOne) return dayOne;
        }

        // "yoga on 31 December is only half an hour": by its name and its day (12-28)
        if (Regex.Match(words, zh ? $@"(?<d>\d{{1,2}}月\d{{1,2}}[日号])的?{Regex.Escape(title)}" : $@"{Regex.Escape(title)}\s+on\s+(?<d>\d{{1,2}}\s+[A-Z][a-z]+)\b", Loose) is { Success: true } byDay && OnDay(byDay.Groups["d"].Value) is { } dated9) return dated9;
        if (SeEve.IsMatch(words)) return new SeChoice([set[^1]], set, true);
        if ((zh ? SeNthZh : SeNthEn).Match(words) is { Success: true } nth)
        {
            var at = nth.Groups["o"].Value.ToLowerInvariant() switch
            {
                "last" or "final" or "最后" => set.Count - 1, "middle" or "中间" => set.Count == 3 ? 1 : -1, "头" or "first" or "1st" or "one" => 0, "second" or "2nd" => 1, "third" or "3rd" => 2, "fourth" or "4th" => 3, "fifth" => 4, "sixth" => 5,
                var o => SeN(o) is > 1 and var k ? k - 1 : o is "一" or "1" ? 0 : -1,
            };
            if (at >= 0 && at < set.Count) return new SeChoice([set[at]], set, true);
        }

        if (SeOthers.IsMatch(words)) return set.Where(i => !_seTouched.Contains(i.Id)).ToList() is { Count: > 0 } others ? new SeChoice(others, set, true) : null;
        if (SeAllOf.IsMatch(words)) return new SeChoice(set, set, true);
        // right behind them: "skip tuesday", 「1号那天我不在家」, "make it 8 to 10"
        if (made < _sentenceBefore || set.Any(i => i.Turn < _sentenceBefore) && !GwNames(words, title)) return null;
        var days = AkDaysOf(words).Select(d => d.Date).ToList();
        if (days is [var single] && SeDropWord.IsMatch(words) && set.Any(i => i.Day == single)) return One(set.Where(i => i.Day == single));
        // "the 19th is off": the one of that date, and never all of them (12-28)
        if (days.Count == 0 && SeBareDate.Match(words) is { Success: true } bare && int.TryParse(bare.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var ofMonth)) return One(set.Where(i => i.Day.Day == ofMonth));
        return days.Count == 0 && set.All(i => i.Turn >= _sentenceBefore) && (SeChanges.IsMatch(words) || SeDropWord.IsMatch(words) || HourSaid.IsMatch(words)) && !SeOneOrOther.IsMatch(words) ? new SeChoice(set, set, false) : null;
    }

    /// <summary>"skip the tuesday one", "first one cant happen": those cards go, the others wait on.</summary>
    private string? SeDrop(string said)
    {
        if (!NwReader || SeWhich(said) is not { } which || !which.Of.All(i => i.Waits)) return null;
        var words = OneSpelling.Of(said);
        if (!SeDropWord.IsMatch(words) && !(zh9(words) ? SeButZh : SeButEn).IsMatch(words) || SeKeeps.IsMatch(words) || HourSaid.IsMatch(words) || BareHourIn(words) is not null || MinutesSaid(words) is not null) return null;
        if (!which.Said && words.Length > 60) return null;
        var gone = which.Of.Where(i => Gate.Reject(i.Id).Ok).ToList();
        if (gone.Count == 0) return null;
        NoteMeant($"{gone.Count} of {which.Set.Count} cards of one name go");
        return gone is [var one] ? FrameMessages.Dropped(FrameMessages.CardLabel(one.Title, FrameMessages.When(one.Day, Clock(one.Start), Clock(one.End), one.Start is null))) : FrameMessages.T469(one0(gone), gone.Count);
        static string one0(List<SeItem> of) => of[0].Title;
        static bool zh9(string s) => s.Any(SearchTerms.IsCjk);
    }

    private bool SeDropsAsked(string said) => NwReader && (SeDropWord.IsMatch(said) || (said.Any(SearchTerms.IsCjk) ? SeButZh : SeButEn).IsMatch(said)) && SeWhich(said) is { } which && which.Of.All(i => i.Waits) && OneSpelling.Of(said) is var words && !SeKeeps.IsMatch(words) && !HourSaid.IsMatch(words) && BareHourIn(words) is null && MinutesSaid(words) is null && (which.Said || words.Length <= 60);

    /// <summary>Whether a card is among what this sentence is about: of several of one name only those that are meant; the reader is shown one of them.</summary>
    private bool SeSees(string? id, bool reader) => _seOf is not { } se || id is null || se.Set.All(i => i.Id != id) || (reader ? se.Of[0].Id == id : se.Of.Any(i => i.Id == id));

    private static readonly Regex SeMoves = new(@"^(?:move|push|shift|postpone|delay|put|bring)\b|^make\b.*\bstart\b|改到|推迟|延后|推后|提前|挪|往后|往前|推", Loose),
        SeNoMove = new(@"\bnote\b|\bplace\b|^rename|\bend\b|\blong(?:er)?\b|\bshorter\b|备注|地点|改名|名字|结束时间|时长|缩短|延长", Loose);

    private static bool SeIsOn(string token, DateTime day, DateTime today)
    {
        var bare = Regex.Replace(token.Trim(), @"^(?:the|on|this|next)\s+|['’]?s$(?<!days)", string.Empty, Loose).Trim();
        return SeDayOf(token, today, null) == day || RelativeDates.WeekdayNamed(Regex.Replace(bare, "^(?:这|本|下)个?", string.Empty)) == day.DayOfWeek;
    }

    /// <summary>What was read of "the last one" or of "all of them", written for each card that is meant, with its day beside the name.</summary>
    private MeantTurn? SeSpread(MeantTurn? turn)
    {
        if (turn is not { Read: { Kind: MeaningReader.Order, Say.Count: > 0 } read } || _seOf is not { } choice) return turn;
        var (title, today, typed) = (choice.Set[0].Title, FrameClock().Date, OneSpelling.Of(turn.Typed));
        // "all of them an hour later": each from its own hours
        var by = HourSaid.IsMatch(typed) || BareHourIn(typed) is not null || IntentFrame.AllTimes(typed).Count > 0 ? null : ShiftSaid(typed);
        var ids = new Dictionary<string, string>();
        var say = new List<string>();
        // "make the second of those two 5 to 6", 「其他几天改成七点半到八点」: the one stretch that was typed, whatever was heard of it
        if (choice.Said && choice.Of.All(i => i.Start is not null) && read.Say.All(s => s.Contains(title, StringComparison.OrdinalIgnoreCase) && VerbOf(s.Trim().TrimEnd('.', '。'), s.Any(SearchTerms.IsCjk)) is not ("add" or "task" or "delete" or "drop"))
            && AkDaysOf(typed).All(d => choice.Set.Any(i => i.Day == d.Date || i.Day.DayOfWeek == d.DayOfWeek && WeekdaysIn(typed).Contains(d.DayOfWeek))) && ArStretch(typed, choice.Of[0].Start!.Value) is var (from9, till9))
        {
            var cjk = turn.Typed.Any(SearchTerms.IsCjk);
            foreach (var item in choice.Of)
            {
                var one = ArMove(title, item.Day, item.Day, from9, till9, cjk);
                if (ids.TryAdd(SeKey(one), item.Id)) say.Add(one.TrimEnd('.', '。', ' '));
            }

            (_seSure, _seOwn) = (_sentenceFrom, _sentenceFrom);
            NoteMeant($"{choice.Of.Count} of {choice.Set.Count} cards of one name, at the hours that were typed: {string.Join(" // ", say)}");
            (_seIds, _seTouched) = (ids, choice.Of.Count < choice.Set.Count ? [.. _seTouched, .. choice.Of.Select(i => i.Id)] : []);
            return turn with { Read = read with { Say = say } };
        }

        foreach (var s in read.Say.Select(x => x.Trim()))
        {
            var zh = s.Any(SearchTerms.IsCjk) && !Regex.IsMatch(s, "^(?:add|move|make|set|delete|mark|drop|rename)", Loose);
            var at = s.IndexOf(title, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || !Regex.IsMatch(s, @"^add\s+a\s+note", Loose) && VerbOf(s.TrimEnd('.', '。'), zh) is "add" or "task") { say.Add(s); continue; }
            var (front, back) = (s[..at], s[(at + title.Length)..]);
            // "Make the second part of Football end at 11.15", 「把其他几天遛狗的…」: which of them was settled by the words
            front = SeWhichFront.Replace(front, string.Empty);
            back = SeWhichBack.Replace(back, string.Empty);
            // the day that stands beside the name already, "gym on Thursday", 「周四的兼职班」
            string? on = null;
            if ((zh ? Regex.Match(front, "(?<d>" + SeDayZh + ")(?:\\s*(?:、|，|,|和|跟|及|以及|还有)\\s*" + SeDayZh + ")+的?$") : Regex.Match(front, "\u0001")) is { Success: true } listed) front = front[..listed.Index];
            else if (!zh && Regex.Match(back, @"^\s+on\s+(?:" + SeDayEn + @"|\d{1,2})(?:\s*(?:,\s*(?:and\s+)?|\band\s+)(?:" + SeDayEn + @"|\d{1,2}))+(?=\s|[.,:]|$)", Loose) is { Success: true } listed1) back = back[listed1.Length..];
            else if ((zh ? Regex.Match(front, "(?<d>" + SeDayZh + ")的?$") : Regex.Match(front, "(?<d>" + SeDayEn + @")(?:['’]s)?\s+$", Loose)) is { Success: true } ahead) (on, front) = (ahead.Groups["d"].Value, front[..ahead.Index]);
            else if (!zh && Regex.Match(back, @"^\s+(?:on\s+)?(?<d>" + SeDayEn + @")(?=\s|[.,:]|$)", Loose) is { Success: true } behind) (on, back) = (behind.Groups["d"].Value, back[behind.Length..]);
            var its = choice.Of;
            if (on is not null && its.Count > 1 && (SeAllOf.IsMatch(typed) || SeOthers.IsMatch(typed)) && AkDaysOf(typed).Count == 0 && WeekdaysIn(typed).Count == 0) on = null;   // 「都改成六点四十五」, heard as the one of Friday
            if (on is not null && choice.Of.Where(i => SeIsOn(on, i.Day, today)).ToList() is var onIt && (onIt.Count == 1 || choice.Of.Count > 1))
            {
                if (onIt.Count == 0) { say.Add(s); continue; }
                its = onIt;
            }

            if (zh) back = Regex.Replace(back, "^(?:也|全部|全都|每次|都)+", string.Empty);
            // 「他们第一天中午十二点二十到」: that is said of the first day alone (12-28)
            if (its.Count > 1 && EvNthDayAny.Match(typed) is { Success: true } nth1 && (nth1.Groups["l"].Success ? its.Count : EvNo(nth1.Groups["n"].Value)) is > 0 and var no1 && no1 <= its.Count) its = [its.OrderBy(i => i.Day).ThenBy(i => i.Start).ElementAt(no1 - 1)];
            foreach (var item in its)
            {
                string one;
                if (by is { } shift && item is { Start: { } from0, End: { } till0 } && SeMoves.IsMatch(s) && !SeNoMove.IsMatch(s) && (item.Day + from0.ToTimeSpan() + shift.Time).AddDays(shift.Days) is var from1 && (item.Day + till0.ToTimeSpan() + shift.Time).AddDays(shift.Days) is var till1 && from1.Date == till1.Date)
                {
                    FwHour(TimeOnly.FromDateTime(from1), TimeOnly.FromDateTime(till1));
                    if (from1.Date != item.Day) { FtCounted(from1.Date); _seDays.Add(from1.Date); }
                    var hours = zh ? $"{from1:HH:mm}到{till1:HH:mm}" : $"{from1:HH:mm} to {till1:HH:mm}";
                    var toDay = from1.Date == item.Day ? string.Empty : FtDate(from1.Date, zh) + (zh ? string.Empty : ", ");
                    one = zh ? $"把{FtDate(item.Day, true)}的{title}改到{toDay}{hours}。" : $"Move {title} on {FtDate(item.Day, false)} to {toDay}{hours}.";
                }
                // "last one starts at 8 instead", of one from 7 to 7.30: from eight, and as long as it was; an end that comes later stays (12-28)
                else if (item is { Start: { } from2, End: { } till2 } && SeStartAt.Match(back) is { Success: true } begins && Regex.IsMatch(front, zh ? "把" : @"^(?:make|let|have)\s+", Loose) && FbHourIn(zh ? begins.Groups["h"].Value : "at " + begins.Groups["h"].Value, from2) is { } start2)
                    one = till2 > start2 ? ArMove(title, item.Day, item.Day, start2, till2, zh) : start2.ToTimeSpan() + (till2 - from2) is var ends2 && ends2 < TimeSpan.FromHours(24) ? ArMove(title, item.Day, item.Day, start2, TimeOnly.FromTimeSpan(ends2), zh) : front + title + back;
                else
                {
                    var rest = its.Count > 1 && AkDaysOf(back).Any(d => d.Date == its[0].Day) ? FtSwapDay(back, its[0].Day, item.Day, zh) ?? back : back;
                    one = zh ? front + FtDate(item.Day, true) + "的" + title + rest : front + title + " on " + FtDate(item.Day, false) + rest;
                }

                FtCounted(item.Day);
                _seDays.Add(item.Day);
                if (!ids.TryAdd(SeKey(one), item.Id)) continue;
                say.Add(one);
            }
        }

        if (ids.Count == 0) return turn;
        NoteMeant($"{choice.Of.Count} of {choice.Set.Count} cards of one name are meant: {string.Join(" // ", say)}");
        (_seIds, _seTouched) = (ids, choice.Of.Count < choice.Set.Count ? [.. _seTouched, .. choice.Of.Select(i => i.Id)] : []);
        return turn with { Read = read with { Say = say } };
    }

    private static string SeKey(string plain) => Regex.Replace(plain.Trim().TrimEnd('.', '。', ' '), @"(?<=\d)\.(?=\d{2}(?!\d))", ":").ToLowerInvariant();

    private static readonly Regex SeWhichFront = new(@"(?:\bthe\s+)?\b(?:first|second|third|fourth|last|other|others|1st|2nd|3rd)\s+(?:(?:part|half|bit|one|session|slot|card|day|days|time)\s+)?(?:of\s+)?(?:the\s+)?$|(?:第[一二三四五六七1-7](?:个|段|次|场|部分|节|天|晚)|其(?:他|它|余)(?:的)?(?:几)?(?:天|次|个|晚|场)|剩下(?:的)?(?:几)?(?:天|次|个|晚|场)|[前后]半(?:段|场|部分))的?$", Loose),
        SeWhichBack = new(@"^\s*\(?(?:the\s+)?(?:first|second|third|last)\s+(?:part|half|bit|one)\)?(?=\s)|^的?(?:第[一二三四五六七1-7](?:个|段|次|场|部分|节)|[前后]半(?:段|场|部分))", Loose);

    private static readonly Regex ArStretchZh = new("(?<a>(?:早上|上午|中午|下午|晚上)?(?:\\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\\d{2}|点(?:半|一刻|三刻|\\d{1,2}分?|[一二三四五六七八九十]{1,3}分?)?)?)(?:到|至|-|~|—)(?<b>(?:早上|上午|中午|下午|晚上)?(?:\\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\\d{2}|点(?:半|一刻|三刻|\\d{1,2}分?|[一二三四五六七八九十]{1,3}分?)?))", Loose);

    /// <summary>The one stretch of time in these words, from one hour to another; bare hours lie in the half of the day that is nearest to the hour it was.</summary>
    private static (TimeOnly From, TimeOnly Till)? ArStretch(string words, TimeOnly near)
    {
        if (IntentFrame.AllTimes(words) is [{ AmPmUnclear: false, EndAssumed: false } said] && IntentFrame.SaysHalfOfDay(words) && ArTime(said.Start) is { } s && ArTime(said.End) is { } e && e > s) return (s, e);
        if (IntentFrame.SaysHalfOfDay(words)) return null;
        var all = words.Any(SearchTerms.IsCjk) ? ArStretchZh.Matches(words) : ArRange.Matches(words);
        return all.Count == 1 ? ArHalves(all[0].Groups["a"].Value, all[0].Groups["b"].Value, near) : null;
    }

    private static readonly Regex SeMoreDay = new(@"\b(?:one\s+more|another|an?\s+extra|an\s+additional)\s+(?:day|night|evening|morning)\b|多(?:住|待|呆|玩|加|请|去|练|来|留|放)?(?:上)?(?:一|1)(?:天|晚)|(?:再|又)(?:加|多|住|待|来|练|玩)?(?:一|1)(?:天|晚)|延长?(?:一|1)天", Loose),
        SeRunsTo = new(@"\b(?:runs?|goes|going|lasts?|stay(?:s|ing)?|extend(?:s|ed)?)\b[^.,;]{0,24}?\b(?:through|until|till?|to)\s+(?<b>" + SeDayEn + ")|(?:延长?|延续|一直|住|待|玩|排|练|持续)(?:到|至)(?<b>" + SeDayZh + ")", Loose),
        SeLessDay = new(@"\b(?:one|a)\s+(?:day|night)\s+(?:less|fewer|shorter|early|earlier|short)\b|\b(?:cut|shorten)\b.*\bby\s+(?:a|one)\s+(?:day|night)\b|少(?:住|待|呆|玩|练|去|请|放)?(?:一|1)(?:天|晚)|(?:缩短|提前|提早)(?:一|1)天|早(?:一|1)天(?:回|走|结束)", Loose),
        SeEndsOn = new(@"\b(?:end(?:s|ing)?|finish(?:es)?|last\s+day(?:\s+is)?|back|only|stop(?:s|ping)?)\b[^.,;]{0,12}?\b(?:on|until|till?|is|by)\s+(?<b>" + SeDayEn + ")|(?<b>" + SeDayZh + ")(?:就|得|要)*(?:结束|回来|回|为止|走)|(?:只|就)(?:到|住到|待到|玩到|排到)(?<b>" + SeDayZh + ")", Loose);

    /// <summary>"we're staying one more night, so it runs through the 5th", 「缩短一天，31号结束」, of days in a row: a card more, or the last ones less.</summary>
    private Meaning? SeLonger(Meaning read, string words, bool zh)
    {
        if (words.Length > 160 || HourSaid.IsMatch(words) || BareHourIn(words) is not null) return null;
        var (more, less) = (SeMoreDay.IsMatch(words), SeLessDay.IsMatch(words));
        var ends = SeRunsTo.Match(words) is { Success: true } runs ? runs : SeEndsOn.Match(words);
        if (!more && !less && !ends.Success) return null;
        var (set, today) = (SeSet(), FrameClock().Date);
        if (set.Count < 2 || set.Max(i => i.Turn) < _turnNo - 4 || set.Zip(set.Skip(1)).Any(p => p.Second.Day != p.First.Day.AddDays(1)) || set.Any(i => i.Start != set[0].Start || i.End != set[0].End) || !more && !less && set[0].Start is not null) return null;
        var last = set[^1].Day;
        var until = (ends.Success ? SeDayOf(ends.Groups["b"].Value, today, set[0].Day.AddDays(-1)) : null) ?? (more ? last.AddDays(1) : less ? last.AddDays(-1) : last);
        if (until == last && ends.Success && (more || less)) until = more ? last.AddDays(1) : last.AddDays(-1);
        if (until == last || until < set[0].Day || until > last.AddDays(5)) return null;
        var title = set[0].Title;
        List<string> say = [];
        if (until > last)
            for (var d = last.AddDays(1); d <= until; d = d.AddDays(1))
            {
                FtCounted(d);
                _seDays.Add(d);
                var hours = set[0] is { Start: { } from, End: { } till } ? zh ? $"{from:HH\\:mm}到{till:HH\\:mm}" : $" from {from:HH\\:mm} to {till:HH\\:mm}" : zh ? "全天" : ", all day";
                say.Add(zh ? $"加{title}，{FtDate(d, true)}{hours}。" : $"Add {title} on {FtDate(d, false)}{hours}.");
            }
        else
            foreach (var item in set.Where(i => i.Day > until && i.Waits))
            {
                FtCounted(item.Day);
                say.Add(zh ? $"不要{FtDate(item.Day, true)}的{title}这张卡片了。" : $"Drop the card {title} on {FtDate(item.Day, false)}.");
            }

        if (say.Count == 0) return null;
        (_seSure, _seOwn) = (_sentenceFrom, _sentenceFrom);
        NoteMeant($"by the words themselves: it goes on until {until:yyyy-MM-dd}");
        return new Meaning(MeaningReader.Order, title, say);
    }
}

public static partial class FrameMessages
{
    /// <summary>Several cards of one name were let go.</summary>
    public static string T469(string title, int n) => PromptLanguage.A($"已忽略「{Shown(title)}」的 {n} 张卡片，日历没有变。", $"The {n} cards of \"{Shown(title)}\" were ignored; your calendar is unchanged.", $"{n} kad \"{Shown(title)}\" telah diabaikan; kalendar anda tidak berubah.");
}
