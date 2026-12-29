using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-27: an order to put something down that the model wrote in its own words ("Add keep free on 3 Jan.", 「加接我表姐来，30号下午两点。」, "Add prep slides on Tue 28 Dec at 8pm"), in the words the program carries out as they are meant.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex AdFreeEn = new(@"^add\s+(?:a\s+|to\s+)?(?:keep\s+(?:it\s+)?(?:free|clear|open)|free(?:\s+(?:day|time))?|day\s+off|rest\s+day)\s+(?:on\s+|for\s+)?(?<d>.{2,40})$", Loose),
        AdFreeZh = new(@"^加(?:个|一个)?(?:留空|空出来|空着|不安排|休息日?|空闲)[，,]\s*(?<d>[^，,]{2,20})$", Loose),
        // 「接我表姐来」, 「送我爸」: whose it is belongs to no name
        AdFetchZh = new(@"^(?<v>加(?:个日程[，,：:]?)?)(?<w>接|送|陪|见|去看|看望)我(?:的)?(?<p>[\p{IsCJKUnifiedIdeographs}A-Za-z]{1,8}?)(?:来|过来|回来|去)?(?=[，,])", Loose),
        AdTask = new(@"^(?:add\s+(?:a\s+)?task\s*:\s*(?:to\s+)?|加(?:个|一个)?任务\s*[：:]\s*)(?<x>[^,，]{2,60})$", Loose),
        AdTaskAt = new(@"^(?:add\s+(?:a\s+)?task\s*:\s*(?:to\s+)?(?<x>[^,]{2,60}),\s*due\s+(?:on\s+)?(?<d>[^,]{3,40})|加(?:个|一个)?任务\s*[：:]\s*(?<x>[^,，]{2,40})[，,]\s*(?<d>[^，,]{2,20}?)(?:之前|前)?(?:截止|到期|交))$", Loose),
        AdLater = new(@"\b(?:by|before|due|deadline|until|till)\b|截止|之前|以前|前(?:要|得)|到期", Loose),
        AdToArrange = new(@"^(?:book|call|phone|ring|e?-?mail|text|message|ask|arrange|make\s+an?|find|buy|pay|预约|约|订|打电话|问|联系|找|买|交|付)", Loose),
        AdByOthers = new(@"\b(?:get|have|getting|having)\s+(?:my|the|it|our|a|an|this|that|his|her)\b.{0,40}?\b(?:checked|fixed|repaired|cleaned|serviced|cut|trimmed|looked\s+at|replaced|installed|tested|vaccinated|done)\b|叫人|找人来|请人|师傅|上门|(?:来|去|送|拿去)(?:修|装|检查|量|换)", Loose),
        AdVisit = new(@"\b(?:service|servicing|repair|haircut|appointment|fitting|massage|jab|vaccination|viewing|consultation|inspection|check-?up)\b|理发|剪头发?|洗牙|复诊|打针|疫苗|体检|按摩|看房|面诊", Loose),
        AdDated = new(@"\b(?<w>mon|tue|tues|wed|weds|thu|thur|thurs|fri|sat|sun)(?:day|nesday|sday|rsday|urday)?,?\s+(?<d>\d{1,2}(?:st|nd|rd|th)?\s+(?:" + AkMonth + @")(?:\s+\d{4})?)\b", Loose),
        AdDatedZh = new(@"(?<d>(?:\d{1,2}月)?\d{1,2}[号日])\s*[（(]?(?:周|星期|礼拜)(?<w>[一二三四五六日天])[）)]?", Loose);

    /// <summary>The orders of a reading so; everything else as it was.</summary>
    private Meaning OrdersInUsualForm(Meaning read, string said, IReadOnlyList<MeaningLine> lines)
    {
        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return read;
        var say = MovedAndEnded(read.Say.Select(s => OrderInUsualForm(s, said)).ToList(), said, lines);
        // "prep slides the night before", worked out from the group meeting, with another thing named beside it: the day that stands in the sentence tells which one was meant
        if (AdEve.IsMatch(said) && say is [{ } eve] && AkDaysOf(eve) is [var on] && lines.FirstOrDefault(l => l.Name.Equals(read.Lean, StringComparison.OrdinalIgnoreCase)) is { Day: { } its } && its.Date.AddDays(-1) != on
            && lines.Where(l => l.Day?.Date.AddDays(-1) == on && l.Name.Length > 1).Select(l => l.Name).Distinct().ToList() is [var meant]) read = read with { Lean = meant };
        return say.SequenceEqual(read.Say) ? read : read with { Say = say };
    }

    /// <summary>"Move Babysitting to 3. // Make Babysitting end at 7.": one change, with one thing to take back.</summary>
    private List<string> MovedAndEnded(List<string> say, string said, IReadOnlyList<MeaningLine> lines)
    {
        for (var i = 0; i + 1 < say.Count; i++)
        {
            var chinese = say[i].Any(SearchTerms.IsCjk);
            // "Flight to Kuching": a name may hold the "to" of the sentence
            var one = lines.Select(l => l.Name).Where(n => n.Length > 1 && say[i].Contains(n, StringComparison.OrdinalIgnoreCase) && say[i + 1].Contains(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length).FirstOrDefault() ?? "\u0001";
            string Bare(string x) => x.Replace(one, "\u0001", StringComparison.OrdinalIgnoreCase);
            if ((chinese ? AdMovedZh : AdMovedEn).Match(Bare(say[i])) is not { Success: true } moved || (chinese ? AdEndedZh : AdEndedEn).Match(Bare(say[i + 1])) is not { Success: true } ended || !moved.Groups["x"].Value.Equals(ended.Groups["x"].Value, StringComparison.OrdinalIgnoreCase)) continue;
            // "is moving to 3, B12 is taken till then", read as a start at 3 and an end at 3: it does not end at the hour it begins (12-27: from three at night to three in the afternoon was written)
            if (Regex.Replace(moved.Groups["all"].Value, @"\s+", string.Empty).EndsWith(Regex.Replace(ended.Groups["h"].Value, @"\s+", string.Empty), StringComparison.OrdinalIgnoreCase)) { NoteMeant("an end at the hour it begins is left out"); say.RemoveAt(i + 1); continue; }
            // the end was said, or it is the one the thing has
            var its = lines.Where(l => l.Name.Equals(moved.Groups["x"].Value.Replace("\u0001", one).Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Text);
            if (NumbersIn(ended.Groups["h"].Value) is not { Count: > 0 } hour || !hour.Any(h => NumbersIn(said + "\n" + string.Join("\n", its) + "\n" + string.Join("\n", _talkSoFar.TakeLast(2).Select(x => x.Said))).Any(n => n % 12 == h % 12))) continue;
            say[i] = chinese ? $"{moved.Groups["all"].Value.TrimEnd()}到{ended.Groups["h"].Value.Trim()}。" : $"{moved.Groups["all"].Value.TrimEnd()}-{ended.Groups["h"].Value.Trim()}.";
            say[i] = say[i].Replace("\u0001", one);
            say.RemoveAt(i + 1);
        }

        return say;
    }

    private static readonly Regex
        AdMovedEn = new(@"^(?<all>move\s+(?<x>.+?)\s+to\s+(?:(?:on\s+)?[A-Za-z][\w ]*?\s+(?:at\s+)?)?(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?\s*(?:am|pm)?)\s*[.!]*$", Loose),
        AdMovedZh = new(@"^(?<all>把(?<x>.+?)改到[^，,到]*?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：点][0-5\d]{0,2}(?:半|一刻|三刻|[一二三四五]?十[一二三四五六七八九]?分?)?))\s*[。！!]*$", Loose),
        AdEndedEn = new(@"^make\s+(?<x>.+?)\s+end\s+at\s+(?<h>(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?\s*(?:am|pm)?)\s*[.!]*$", Loose),
        AdEndedZh = new(@"^把(?<x>.+?)的?结束时间改(?:到|成)(?<h>[^，,]{1,8}?)\s*[。！!]*$", Loose);

    private static readonly Regex AdMonthEnd = new(@"(?:(?<next>下个?)月|这个?月|本月|(?<![\d一二三四五六七八九十])月)底(?:之?前)?", RegexOptions.CultureInvariant);

    private static readonly Regex AdEve = new(@"\b(?:night|day|evening)\s+before\b(?!\s+(?:yesterday|the\s+\w))|前一[天晚]|头[天一]晚?|前晚", Loose);

    private string OrderInUsualForm(string one, string said)
    {
        one = one.Trim();
        // 「月底截止」 is a day
        if (AdMonthEnd.Match(one) is { Success: true } monthEnd && !ImageEvents.DatesIn(one, FrameClock().Date).Any())
        {
            var inMonth = FrameClock().Date.AddMonths(monthEnd.Groups["next"].Success ? 1 : 0);
            one = one.Remove(monthEnd.Index, monthEnd.Length).Insert(monthEnd.Index, $"{inMonth.Month}月{DateTime.DaysInMonth(inMonth.Year, inMonth.Month)}日");
        }

        var bare = one.TrimEnd('.', '。', '!', '！', ' ');
        // a whole day that is kept free has no hour to be asked
        if (AdFreeEn.Match(bare) is { Success: true } free && !HourSaid.IsMatch(free.Groups["d"].Value) && BareHourIn(free.Groups["d"].Value) is null && !Regex.IsMatch(free.Groups["d"].Value, @"\ball\s+day\b|\b(?:morning|afternoon|evening|night)\b", Loose)) return $"Add keep free on {free.Groups["d"].Value.Trim()}, all day.";
        if (AdFreeZh.Match(bare) is { Success: true } freeZh && !HourSaid.IsMatch(freeZh.Groups["d"].Value) && !Regex.IsMatch(freeZh.Groups["d"].Value, "全天|早上|上午|中午|下午|傍晚|晚上")) return $"加留空，{freeZh.Groups["d"].Value.Trim()}全天。";
        // "i should get my resume checked", 「空调不制冷了，叫人来修，得定个日子」, written as a task: somebody else does it at a time that is agreed on, so its day and its hour are asked
        if (AdTask.Match(bare) is { Success: true } task && !AdLater.IsMatch(bare) && !AdLater.IsMatch(said) && !HandIn.IsMatch(said) && !AdToArrange.IsMatch(task.Groups["x"].Value)
            && (AdByOthers.IsMatch(said) || AdVisit.IsMatch(task.Groups["x"].Value) && !SaysWhen(said))) return bare.Any(SearchTerms.IsCjk) ? $"加{task.Groups["x"].Value.Trim()}。" : $"Add {task.Groups["x"].Value.Trim()}.";
        // "i'm getting my resume checked on monday at 2": the hour is agreed on, so it is no last day of a task
        if (AdTaskAt.Match(bare) is { Success: true } agreed && AdByOthers.IsMatch(said) && !AdLater.IsMatch(said) && !HandIn.IsMatch(said) && (IntentFrame.AllTimes(agreed.Groups["d"].Value).Any() || BareHourIn(agreed.Groups["d"].Value) is not null))
            return bare.Any(SearchTerms.IsCjk) ? $"加{agreed.Groups["x"].Value.Trim()}，{agreed.Groups["d"].Value.Trim()}。" : $"Add {agreed.Groups["x"].Value.Trim()} on {agreed.Groups["d"].Value.Trim()}.";
        one = AdFetchZh.Replace(one, m => m.Groups["v"].Value + m.Groups["w"].Value + (m.Groups["p"].Value is { Length: 1 } kin && "爸妈哥弟姐妹爷奶叔舅".Contains(kin, StringComparison.Ordinal) ? kin + kin : m.Groups["p"].Value));
        // a date and a weekday that do not go together: the one the student said counts, and of what the model worked out itself the date
        var today = FrameClock().Date;
        one = AdDated.Replace(one, m => Agreeing(m, false));
        one = AdDatedZh.Replace(one, m => Agreeing(m, true));
        return one;

        string Agreeing(Match m, bool chinese)
        {
            var date = m.Groups["d"].Value;
            if (ImageEvents.DatesIn(IntentFrame.WithMonth(date, today), today) is not [var on]) return m.Value;
            var weekday = chinese ? "日一二三四五六".IndexOf(m.Groups["w"].Value.Replace('天', '日'), StringComparison.Ordinal) : Array.FindIndex(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], d => m.Groups["w"].Value.StartsWith(d, StringComparison.OrdinalIgnoreCase));
            if (weekday < 0 || (int)on.Date.DayOfWeek == weekday) return m.Value;
            var saysWeekday = AkDaysOf(said).Any(d => (int)d.DayOfWeek == weekday);
            return !saysWeekday ? date : chinese ? m.Value[(m.Value.IndexOf(date, StringComparison.Ordinal) + date.Length)..].Trim('（', '(', '）', ')', ' ') : m.Value[..m.Value.IndexOf(date, StringComparison.Ordinal)].Trim(' ', ',');
        }
    }
}
