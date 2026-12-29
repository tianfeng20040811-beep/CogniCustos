using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24 (ruling 2 of the calendar questions, step 1): the ways a student names a day, before <see cref="Read"/> looks for them: short forms
/// ("tmr", "Fri", 拜五), a day with only its number (25号), a written day with its weekday beside it, and a stretch between two days. Only what was
/// typed is read another way; what is asked is not decided here.
/// </summary>
public sealed partial record DayAsked
{
    private static readonly (Regex From, string To)[] Shorter =
    [
        (Words(@"神马"), "什么"), (Words(@"(?:吃完)?[午中]饭(?:以|之)?后|\bafter\s+lunch\b"), "下午"), (Words(@"([今明后])儿个?(?!子|童|科)"), "$1天"), (Words(@"别的(?=安排|日程|事|课|会)|其[他它]的?(?=安排|日程|事|课|会)"), ""),
        // days that are the same date every year
        (Words(@"元旦(?:节|当天|那天)?|\bnew\s+year'?s?\s+day\b"), "1月1日"), (Words(@"平安夜|\bchristmas\s+eve\b"), "12月24日"), (Words(@"圣诞节?(?:当天|那天)?|\bchristmas(?:\s+day)?\b"), "12月25日"), (Words(@"跨年(?:夜|那天)?|\bnew\s+year'?s?\s+eve\b"), "12月31日"), (Words(@"\b(?:the\s+)?new\s+year\b(?!'?s)|(?<=\b(?:by|before|until|till)\s+)new\s+year'?s\b"), "1月1日"),
        // "on the 30th", "on the 30th of December" is read by its month
        (Words(@"\b(?:the\s+)?(\d{1,2})(?:st|nd|rd|th)\b(?!\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|century|chapter|page|week|question|time))(?<!\b(?:jan\w*|feb\w*|mar\w*|apr\w*|may|june?|july?|aug\w*|sept?\w*|oct\w*|nov\w*|dec\w*)\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th))"), "$1号"),
        (Words(@"劳动节(?:当天|那天)?"), "5月1日"), (Words(@"国庆(?:节|当天|那天)"), "10月1日"), (Words(@"按排"), "安排"), (Words(@"啥子"), "啥"), (Words(@"来着"), ""), (Words(@"早(?=[七八九十](?:有|没|$))"), "早上"), (Words(@"(?<=早上[七八九十])(?=有|没|$)"), "点"), (Words(@"(?<!礼)拜(?=[一二三四五六日天])"), "礼拜"), 
        (Words(@"\b(?:tmrw?|tmw|tomoz|tomorow|tommorow|tommorrow|2moro)\b"), "tomorrow"), (Words(@"\btonite\b"), "tonight"),
        (Words(@"\bmon\b\.?"), "Monday"), (Words(@"\btues?\b\.?"), "Tuesday"), (Words(@"\bweds?\b\.?"), "Wednesday"), (Words(@"\bthu(?:rs?)?\b\.?"), "Thursday"),
        (Words(@"\bfri\b\.?"), "Friday"), (Words(@"\bsat\b\.?"), "Saturday"), (Words(@"\bsun\b\.?"), "Sunday"),
        (Words(@"\bwhats\b"), "what's"), (Words(@"\bwht\b"), "what"), (Words(@"\bhows\b"), "how's"), (Words(@"\bim\b"), "I'm"), (Words(@"\b(do|have|are|did)\s+we\b"), "$1 i"),
        (Words(@"\besok\b"), "tomorrow"), (Words(@"\blusa\b"), "day after tomorrow"), (Words(@"\bhari\s+ini\b"), "today"), (Words(@"\bmalam\s+ini\b"), "tonight"),
        // "tomorrow at 3 am I free": the am is the verb
        (Words(@"\b(at\s+)?(\d{1,2}(?::\d{2})?)\s+am\s+(?=i\b)"), "$1$2, am "),
        (Words(@"\b(?:the\s+)?(?:week\s*end)\b"), "weekend"),
    ];

    private static readonly Regex DotDay = Words(@"(?<![\d.:])(?<m>1[0-2]|[1-9])\.(?<d>[12]\d|3[01]|0?[1-9])(?![\d.:]|\s*(?:am|pm|点))");

    /// <summary>"my schedule", "remind me what I have on": the noun and the asking, where the words alone read as a thing to be done.</summary>
    public static string Asking(string said) => Regex.Replace(Regex.Replace(Regex.Replace(NotAtEnd.Replace(said, "吗"), "安排(?=得?(?:满不满|紧不紧|[满紧][吗么嘛]))", "日程排"), @"\bremind\s+me\s+(?=what|when|where)", "tell me ", RegexOptions.IgnoreCase), @"(?<=\bmy\s+|'s\s+|\ba\s+(?:busy|full|packed|tight|hectic)\s+)schedule\b", "calendar", RegexOptions.IgnoreCase);

    /// <summary>「周一早上我能睡懒觉不」 (12-24): 不 at the end of a question is 吗.</summary>
    private static readonly Regex NotAtEnd = new(@"(?<=(?:能|会|可以|有|要|用|得|行|方便|来得及|忙|空)[^，,。！!？?不]{0,12})(?<![要好从还对差可是])不(?=\s*(?:呀|啊|呢)?\s*[？?。]*\s*$)", RegexOptions.CultureInvariant);

    /// <summary>The question alone when what follows it only says why it is asked, and asks for nothing.</summary>
    internal static string WithoutReason(string said) =>
        Reason.Match(said) is { Success: true, Index: > 0 } why && !Regex.IsMatch(why.Value, "帮我|提醒|安排|加|记|写|讲|\\b(?:remind|add|write|plan|help)\\b", RegexOptions.IgnoreCase) ? said[..why.Index] : said;

    private const string OneDay = "[一二三四五六日天]", Link = @"\s*(?:到|至|直到|[-–—~～－]|\b(?:to|until|till|til|through|thru|and)\b)\s*";

    /// <summary>Put behind a sentence that asks about everything after a day: such a one is not taken.</summary>
    private const string NoEnd = " ※";

    private static readonly Regex BeforeWeekend = Words(@"(?:这个?|本)?周末(?:之|以)?前|\b(?:by|before)\s+(?:the\s+|this\s+)?weekend\b");

    private static readonly Regex UpTo = Words(@"^\s*(?:(?:之|以)前|前|为止)(?!两|几|后|\d)"), Past = Words(@"^\s*(?:之|以)后"), UpToEn = Words(@"\b(?:(?:from\s+|between\s+)?(?:now|today)\s+(?:to|till|until|through|and)|by|before|until|till|up\s+to)\s+(?:the\s+)?$|(?:^|[我\s])(?:从)?(?:现在|今天|即日)?(?:开始|起)?(?:一直)?(?:到|截至)\s*$"), PastEn = Words(@"\bafter\s+(?:the\s+)?$");

    private static readonly Regex DayNumber = Words(@"(?<!月\s*)(?<![\d/.:\-])(?<d>\d{1,2})\s*[号日](?![楼线院店])"),
        MonthSpan = Words(@"(?<m>\d{1,2})\s*月\s*(?<a>\d{1,2})\s*[号日]?" + @"\s*(?:到|至|[-–—~～－])\s*" + @"(?<b>\d{1,2})\s*[号日]"),
        BesideDay = Words(@"\s*[（(]?\s*(?:周|星期|礼拜)" + OneDay + @"\s*[）)]?"),
        BesideDayEn = Words(@"\s*,?\s*[（(]?\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b[）)]?\s*,?\s*"),
        ToWeekend = Words(@"\s*(?:到|至|\b(?:to|until|till|through)\b)\s*(?:the\s+)?(?:这个?|本)?(?:周末|\bweekend\b)"),
        Gone = Words(@"昨|前天|上个?(?:周|星期|礼拜|月)|\b(?:yesterday|last|ago)\b");

    /// <summary>Short forms and slips of the day words, each written out.</summary>
    internal static string Shorten(string said)
    {
        foreach (var (from, to) in Shorter) said = from.Replace(said, to);
        // "二十九号": the readers know a day of the month in digits
        said = Regex.Replace(said, @"(?<![周期拜第\d月一二三四五六七八九十])(?<t>[二三]?十)?(?<u>[一二三四五六七八九])?(?=号(?![楼线院店]))", m => (m.Groups["t"].Value switch { "十" => 10, "二十" => 20, "三十" => 30, _ => 0 })
            + ("一二三四五六七八九".IndexOf(m.Groups["u"].Value, StringComparison.Ordinal) + (m.Groups["u"].Success ? 1 : 0)) is > 0 and <= 31 and var day ? day.ToString(CultureInfo.InvariantCulture) : m.Value);
        return Regex.Replace(said, @"(周|星期|礼拜)([1-6])(?!\d|\s*[天周个月节号日点:：])", m => m.Groups[1].Value + "一二三四五六"[m.Groups[2].Value[0] - '1']);
    }

    /// <summary>
    /// The sentence with its day words in the forms the readers know, and the days of every stretch it names ("周一到周三", "from 24 Dec to 28 Dec",
    /// "Monday to Friday"): both ends and what lies between them. An end that would come before its start is the next one of that weekday. The words
    /// of a stretch are taken out of the sentence.
    /// </summary>
    internal static (string Said, List<DateTime> Between) Plain(string said, DateTime today)
    {
        // "24号到26号", "12月24号到26号", "25号": the next day of that number
        said = MonthSpan.Replace(said, m => $"{m.Groups["m"].Value}月{m.Groups["a"].Value}日到{m.Groups["m"].Value}月{m.Groups["b"].Value}日");
        said = DotDay.Replace(said, m => $"{m.Groups["m"].Value}月{m.Groups["d"].Value}日");
        said = DayNumber.Replace(said, m => int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 31 and var day && NextOf(day, today) is { } next
            ? $"{next.Month}月{next.Day}日" : m.Value);

        // a written day goes by its date; the weekday beside it is taken out, and the answer names the day with its own. A number that fits its weekday
        // in neither order ("Fri 17/12") is not read at all (design 21, X1)
        if (!RelativeDates.WeekdayMismatch(said))
            foreach (var (text, _) in ImageEvents.DatesIn(said, today).Where(d => d.Text.Any(char.IsDigit)).ToList())
            {
                var at = said.IndexOf(text, StringComparison.Ordinal);
                if (at < 0) continue;
                var after = BesideDay.Match(said, at + text.Length) is { Success: true } zh && zh.Index == at + text.Length ? zh : BesideDayEn.Match(said, at + text.Length);
                if (after.Success && after.Index == at + text.Length) said = said.Remove(after.Index, after.Length).Insert(after.Index, " ");
                var before = Regex.Match(said[..at], $@"(?:(?:这|本|下)个?)?(?:{BesideDay})$|(?:{BesideDayEn})$", RegexOptions.IgnoreCase);
                if (before.Success) said = said.Remove(before.Index, before.Length).Insert(before.Index, " ");
            }

        var between = new List<DateTime>();
        for (var pass = 0; pass < 3; pass++)
        {
            var found = false;
            var days = ImageEvents.DatesIn(said, today);
            foreach (var (text, first) in days)
            {
                var at = said.IndexOf(text, StringComparison.Ordinal);
                if (at < 0) continue;
                var end = at + text.Length;
                if (ToWeekend.Match(said, end) is { Success: true } weekend && weekend.Index == end)
                {
                    var sunday = first.AddDays((7 - (int)first.DayOfWeek) % 7);
                    between.AddRange(Days(first, sunday));
                    (said, found) = (said.Remove(at, end + weekend.Length - at).Insert(at, " "), true);
                    break;
                }

                if (Regex.Match(said[end..], "^" + Link, RegexOptions.IgnoreCase) is not { Success: true } link) continue;
                if (link.Value.Trim().Equals("and", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(said[..at], @"\bbetween\s*$", RegexOptions.IgnoreCase)) continue;
                var second = days.FirstOrDefault(d => said.AsSpan(end + link.Length).StartsWith(d.Text, StringComparison.Ordinal));
                if (second.Text is null) continue;
                var last = second.Date;
                if (last < first && !second.Text.Any(char.IsDigit)) last = last.AddDays(7 * (int)Math.Ceiling((first - last).Days / 7.0));
                if (last < first) continue;
                between.AddRange(Days(first, last));
                (said, found) = (said.Remove(at, end + link.Length + second.Text.Length - at).Insert(at, " "), true);
                break;
            }

            if (!found) break;
        }

        said = BeforeWeekend.Replace(said, _ =>
        {
            between.AddRange(Days(today, today.AddDays((7 - (int)today.DayOfWeek) % 7)));
            return " ";
        });

        // "周五之前要交什么", "what's due by Friday": from today to that day; "周五以后" has no end and is not taken
        if (ImageEvents.DatesIn(said, today) is [var (day, on)] && between.Count == 0 && said.IndexOf(day, StringComparison.Ordinal) is var place and >= 0)
        {
            var (ahead, behind) = (said[..place], said[(place + day.Length)..]);
            if (Past.IsMatch(behind) || PastEn.IsMatch(ahead)) return (said + NoEnd, between);
            var (upTo, upToEn) = (UpTo.Match(behind), UpToEn.Match(ahead));
            if (on >= today && (upTo.Success || upToEn.Success))
            {
                between.AddRange(Days(today, on));
                said = (upToEn.Success ? ahead[..upToEn.Index] : ahead) + " " + (upTo.Success ? behind[upTo.Length..] : behind);
            }
        }

        return (said, between);

        static IEnumerable<DateTime> Days(DateTime from, DateTime to) => Enumerable.Range(0, Math.Min((to - from).Days + 1, 60)).Select(i => from.AddDays(i));
    }

    private static DateTime? NextOf(int day, DateTime today)
    {
        for (var i = 0; i < 3; i++)
        {
            var month = new DateTime(today.Year, today.Month, 1).AddMonths(i);
            if (day <= DateTime.DaysInMonth(month.Year, month.Month) && month.AddDays(day - 1) is var on && on >= today) return on;
        }

        return null;
    }
}
