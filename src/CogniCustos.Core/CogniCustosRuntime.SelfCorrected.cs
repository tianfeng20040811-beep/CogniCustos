using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, from 72 harder conversations on real models: what a student says in one breath and takes back in the same sentence ("明天下午三点，不对，四点，和导师见面",
/// "Interview on Saturday, sorry, Sunday, at ten"). The day or the hour said behind the words that take it back stands in the place of the one before them. Both used to be
/// offered as a choice, or the first one was taken.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex TakenBack = new(
        @"[\s，,。.…;；:：!！—–-]*(?:(?:啊|哦|噢|呃|额|嗯|诶|哎呀?|唉)[\s，,。.…]*)?"
        + @"(?:(?<sure>不对不对|不对|不是不是|我?(?:说|打|记|写|搞)错了?|口误|我是说|我的意思是|我(?:想|要)说的是|更正(?:一下)?|算了(?=[\s，,]*(?:还是)?(?:改成|改到|换成|换到))|(?<=(?:吧|嗯|呃|额)[\s，,。.…]*)还是(?=\s*(?:\d|[一二两三四五六七八九十]|周|星期|礼拜|今|明|后|上午|下午|早上|中午|晚))|(?<=[啊哦噢呃额诶哎呀唉][\s，,。.…]*)(?:不是|不))|(?<=[\s，,。.…—–-])不(?=[\s，,。.…—–-]))"
        + @"(?:了|啊|呀|哈|哦|嘛)?[\s，,。.…:：!！—–-]*(?:(?:应该|其实|我|还是)?(?:是|说的是|要的是|想说的是|想说|改成|改到|换成|换到))?\s*"
        + @"|[\s,.;:!…—–-]*(?:\b(?:oh|er|erm|um|uh|ah|ok|okay|oops|whoops|hmm?|hang\s+on)\b[\s,.!…—–-]*)*"
        + @"\b(?:(?<sure>no\s*,?\s*wait|wait(?:\s*,?\s*no)?|sorry|scratch\s+that|strike\s+that|correction|my\s+(?:mistake|bad)|I\s+mean(?:t)?|make\s+that|or\s+rather|or\s+no|actually\s*,?\s*no|no\s*,?\s*(?:sorry|I\s+mean|make\s+(?:that|it)))|no|nope|actually|rather)\b"
        + @"(?:[\s,.!…—–-]*\b(?:no|wait|sorry|I\s+mean(?:t)?|actually|make\s+(?:that|it)|it['’]?s|it\s+is|it\s+was|(?:it\s+)?should\s+be)\b)*[\s,.;:!…—–-]*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "move it to 8 January" (12-25: the exam went to 8 January and to eight o'clock), "to 8/1", "by 2 hours", "to 3 pages"
    private const string NoHour = @"(?!\s*(?:of\s+)?(?:jan(?:uary|uari)?|feb(?:ruary|ruari)?|mar(?:ch)?|mac|apr(?:il)?|may|mei|june?|july?|julai|aug(?:ust)?|ogos|sept?(?:ember)?|o[ck]t(?:ober)?|nov(?:ember)?|dec(?:ember)?|dis(?:ember)?)\b|\s*/\s*\d|\s*[-–]?\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?|months?|years?|people|persons?|pages?|chapters?|questions?|marks?|points?|percent|km|kg)\b|\s*[%％])";

    private const string HourToken = "(?:(?:" + SpokenTimes.Period + @")?\s*(?:\d{1,2}|(?<!周|星期|礼拜)[零一二两三四五六七八九十]{1,3})\s*[点點时時](?:半|一刻|三刻|钟|整|\d{1,2}\s*分?|" + SpokenTimes.MinuteWords + @")?"
        + @"|\d{1,2}[:：.][0-5]\d(?:\s*[ap]\.?m\b\.?)?|\d{1,2}\s*[ap]\.?m\b\.?|(?<=\b(?:at|to|by|from|around|about|till|until)\s)\d{1,2}(?:\s+o['’]?clock)?\b" + NoHour + @"|\b(?:noon|midday|midnight)\b)";

    /// <summary>Not behind 「往后挪」, 「拉长」, 「改早」: 「一点」 is a bit there. 「差不多一点」 and 「今晚一点」 are one o'clock.</summary>
    private const string ABitZh = @"(?<!(?:[挪推移拖延靠迟快慢少短长]|(?<!差不)多|往[后前]|靠[后前]|[推延押压]后|提前)(?=\s*一[点點](?![钟半零〇一二三四五六七八九十\d])))(?<!(?<![今明昨当那天日号午一二三四五六])[早晚](?=\s*一[点點](?![钟半零〇一二三四五六七八九十\d到至])))";

    // 「能不能往后挪一点」 is a bit later, and not one o'clock: the meeting was moved to 13:00 for it (12-28)
    private static readonly Regex HourSaid = new(@"(?<![\d:：.])" + ABitZh + HourToken, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        HourInFront = new(@"^(?:" + HourToken + @"|\d{1,2}(?=\s*(?:$|[,.;!?，。]|(?:on|in|for|with|instead|please)\b)))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        BeforeValue = new(@"^\s*(?:(?:on|at|the|in|by|为|在|到)\s*)*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        HalfInHour = new("^(?:" + SpokenTimes.Period + @")|[ap]\.?m\b\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        NotSo = new(@"不|别|没|\b(?:not|never)\b|n['’]t\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The sentence as it was meant: a day or an hour taken back in it is replaced by the one said after.</summary>
    internal static string SelfCorrected(string message, DateTime today)
    {
        if (message.Length > 200 || message.Contains('\n')) return message;
        for (var i = 0; i < 3; i++)
        {
            var better = TakenBack.Matches(message).Where(m => m.Index > 0)
                .Select(m => Corrected(message[..m.Index], message[(m.Index + m.Length)..], m.Groups["sure"].Success, today)).FirstOrDefault(c => c is not null);
            if (better is null) return message;
            message = better;
        }

        return message;
    }

    // 「30号，我是说31号」: a day of the month with no month is one here as well
    private static readonly Regex MonthlessDay = new(@"(?<![\d月])(?:3[01]|[12]\d|0?[1-9])[号日](?![楼线院店机码])", RegexOptions.CultureInvariant);

    private static IEnumerable<string> DayWordsIn(string said, DateTime today) => ImageEvents.DatesIn(said, today).Select(d => d.Text).Concat(MonthlessDay.Matches(said).Select(m => m.Value));

    private static string? Corrected(string head, string tail, bool sure, DateTime today)
    {
        var (day, hour, at) = ((string?)null, (string?)null, 0);
        while (at < tail.Length)
        {
            var skip = at + BeforeValue.Match(tail[at..]).Length;
            var rest = tail[skip..];
            if (day is null && DayWordsIn(rest, today).Where(t => rest.StartsWith(t, StringComparison.Ordinal)).MaxBy(t => t.Length) is { Length: > 0 } d) (day, at) = (d, skip + d.Length);
            else if (hour is null && HourInFront.Match(rest) is { Success: true, Length: > 0 } h) (hour, at) = (h.Value.Trim(), skip + h.Length);
            else break;
        }

        // "改到三点，不对，周六的会": the other thing, not the other day
        if (day is null && hour is null || tail[at..].TrimStart().StartsWith('的')) return null;
        var oldDay = day is null ? default : DayWordsIn(head, today).Select(d => (At: head.LastIndexOf(d, StringComparison.Ordinal), Text: d)).Where(d => d.At >= 0).OrderBy(d => d.At + d.Text.Length).LastOrDefault();
        var oldHour = hour is null ? null : HourSaid.Matches(head).LastOrDefault();
        if (oldDay.Text is null && oldHour is null) return null;
        // "no", "actually" and 不 are so many things: only right behind the value, and with no "not" in front of it
        var end = Math.Max(oldDay.Text is null ? 0 : oldDay.At + oldDay.Text.Length, oldHour is null ? 0 : oldHour.Index + oldHour.Length);
        foreach (var said in HourSaid.Matches(head).Select(m => (m.Index, m.Value)).Concat(ImageEvents.DatesIn(head, today).Select(d => (head.LastIndexOf(d.Text, StringComparison.Ordinal), d.Text)))) end = Math.Max(end, said.Item1 + said.Item2.Length);
        if (!sure && (head[end..].Trim().Length > 0 || NotSo.IsMatch(head[(head.LastIndexOfAny(['，', ',', '。', '；', ';']) + 1)..]) || tail[at..].TrimStart() is { Length: > 0 } then && char.IsLetter(then[0]) && !SearchTerms.IsCjk(then[0]))) return null;

        var english = !head.Any(SearchTerms.IsCjk);
        if (hour is not null && oldHour is not null && !IntentFrame.SaysHalfOfDay(hour) && HalfInHour.Match(oldHour.Value.Trim()) is { Success: true } half)
        {
            // "下午三点，不对，四点" is still in the afternoon
            if (!half.Value.Any(SearchTerms.IsCjk)) hour += half.Value;
            else if (SpokenTimes.PlainPeriod(half.Value) is { } plain && IntentFrame.WithHalf(hour, plain, false, false) is not null) hour = half.Value + hour;
        }

        // "三点开会，不对，明天三点开会", "周日前要交作业，不对，是周六前": what is said again is said once
        var behind = Regex.Replace(tail[at..], @"^(?:(?:之前|以前|前|之后|以后|后)?(?:吧|好了)?)(?=\W*$)", string.Empty);
        if (head[end..].Trim() is { Length: > 1 } twice && behind.TrimStart().StartsWith(twice, StringComparison.OrdinalIgnoreCase)) behind = behind.TrimStart()[twice.Length..];
        var (space, on) = (english ? " " : string.Empty, english ? " at " : string.Empty);
        var newDay = oldDay.Text is null ? null : oldHour is null && hour is not null ? day + on + hour : day;
        var newHour = oldHour is null ? null : oldDay.Text is null && day is not null ? hour + (english ? Regex.IsMatch(day, @"^(?:today|to|tonight|next|this)", RegexOptions.IgnoreCase) ? " " : " on " : string.Empty) + (english ? day : null) : hour;
        if (newHour is not null && !english && oldDay.Text is null && day is not null) newHour = day + hour;
        // from the back, so that the places in front stay where they are
        var changes = new List<(int At, int Length, string Text)>();
        if (newDay is not null) changes.Add((oldDay.At, oldDay.Text!.Length, newDay));
        if (newHour is not null) changes.Add((oldHour!.Index, oldHour.Length, (oldHour.Value.StartsWith(' ') ? space : string.Empty) + newHour));
        foreach (var (from, length, text) in changes.OrderByDescending(c => c.At)) head = head[..from] + text + head[(from + length)..];
        return head + behind;
    }

    public static string SelfCorrectedForTests(string message, DateTime today) => SelfCorrected(RelativeDates.SpelledOut(message, today), today);
}
