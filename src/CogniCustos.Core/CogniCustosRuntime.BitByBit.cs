using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, on the built-in model: an exam told bit by bit. 「我下周要考线代」 was said back to the student, 「周三上午九点」 got "what is it called", and then 「在主楼201」 and "it's two
/// hours long" became its name. A plan with its week and no day is asked for the day, and the week goes with the answer; a length or a place said where the name was asked for is just that.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string SoonZhWords = "考试?|测验|小测|期中|期末|面试|答辩|汇报|演讲|开会|会议|组会|讲座|比赛|体检|实验课|补课",
        SoonEnWords = @"exams?|tests?|quiz(?:zes)?|midterms?|finals?|presentation|interview|meeting|appointment|viva|defen[cs]e|lab|match|talk|lecture|tutorial";

    private static readonly Regex PlanOfWeekZh = new(@"^\s*(?:(?:对了|哦|嗯|那个)[，,\s]*)?(?:我们?|咱们?)?(?<w>下下?个?(?:周|星期|礼拜)|这个?(?:周|星期|礼拜))(?:我们?|咱们?)?(?:还|又|就)?(?:要|得|会|有|需要)*(?:一?[个场次门节])?(?<x>[^，,。；;？?！!\n]{2,14}?)[了呢啊哦。！!\s]*$", Loose),
        PlanOfWeekEn = new(@"^\s*(?:(?:so|hey|btw|oh|ok(?:ay)?)[,\s]+)*(?:(?:I|we)(?:['’]ve\s+got|\s+have(?:\s+got)?|\s+got|['’]ll\s+have|\s+will\s+have)\s+(?:an?\s+|my\s+|our\s+|the\s+|another\s+)?(?<x>[^,.;?!\n]{2,40}?)\s+|(?:my|our|the)\s+(?<x>[^,.;?!\n]{2,40}?)\s+is\s+)(?<w>next\s+week|this\s+week)[.!\s]*$", Loose),
        SoonZh = new("^(?:去|参加)?(?:补?考.{0,10}|.{0,10}(?:" + SoonZhWords + "))$", Loose),
        SoonEn = new(@"\b(?:" + SoonEnWords + @")\b", Loose),
        BareDayZh = new("(?<![下上这本每])(?<k>周|星期|礼拜)(?=[一二三四五六日天])", Loose),
        BareDayEn = new(@"\b(?<!next\s)(?<!this\s)(?<!last\s)(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b(?!\s+(?:next|this)\b)", Loose),
        LongAloneZh = new(@"^\s*(?:它|这个|那个|考试?|要|得|需要|大概|大约|一共|总共|差不多|会|开|上|持续|时长|是|有)*\s*(?<l>(?:[一二两三四五六七八九十\d.]+个?(?:半)?|半)(?:个)?(?:小时|钟头)(?:半|[一二三四五十\d]+分钟?)?|[一二两三四五六七八九十\d]+分钟|[一两三]刻钟)(?:左右|那么?长|长|吧|的|啊|呢)*[。！!\s]*$", Loose),
        LongAloneEn = new(@"^\s*(?:(?:and|so|oh|ok(?:ay)?|then|say|maybe|also|actually)[,\s]+)*(?:make\s+(?:it|that)\s+|let['’]?s\s+(?:say|make\s+it)\s+|i(?:['’]?ll|\s+will)?\s+need\s+|(?:it|that)(?:['’]?ll|\s+should|\s+might)\s+(?:be|take|last)\s+|(?:it|that)(?:['’]s|\s+is|\s+takes|\s+lasts|\s+goes\s+on|\s+runs|\s+will\s+(?:be|take|last))\s+)?(?:for\s+|about\s+|around\s+|roughly\s+)*(?<l>(?:an?|one|two|three|four|half\s+an|\d+(?:\.\d+)?)\s*(?:and\s+a\s+half\s+)?(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half|\s+(?:and\s+)?\d+\s*(?:minutes?|mins?))?)(?:\s+(?:long|in\s+total|or\s+so))*[.!\s]*$", Loose);

    /// <summary>The week a plan was told for (「下周」), and the open question it belongs to.</summary>
    private (string Week, int Frame)? _weekOfPlan;

    private async Task<(ChatReply? Asked, string Message)> BitByBitAsync(string message, CancellationToken ct)
    {
        if (message.Length > 60 || message.Contains('\n')) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        // 「考两个小时」, 「在主楼201」 where the name was asked for: what it is called is still asked
        if (CurrentFrame is { Waiting: "title", IsTask: false } naming && !AsksByForm(message))
        {
            if (LongAlone(message) is > 0 and < 24 * 60 and var minutes)
            {
                if (naming.Start is { } start && TimeOnly.TryParse(start, CultureInfo.InvariantCulture, out var from) && from.ToTimeSpan().TotalMinutes + minutes < 24 * 60)
                    (naming.End, naming.EndAssumed) = (from.AddMinutes(minutes).ToString("HH:mm", CultureInfo.InvariantCulture), false);
                else naming.Takes = minutes;
                return (Wait(naming, "title", FrameMessages.T3()), message);
            }

            if (PlaceAlone(message) is { } place)
            {
                naming.Place = place;
                return (Wait(naming, "title", FrameMessages.T3()), message);
            }
        }

        // 「周三」 after 「我下周要考线代」 is that week's Wednesday
        if (CurrentFrame is { Waiting: "date" } dated && _weekOfPlan is { } kept && kept.Frame == dated.Id && SaysDay(message))
            return (null, english ? BareDayEn.Replace(message, "${d} " + (kept.Week.StartsWith("this", StringComparison.OrdinalIgnoreCase) ? "this week" : "next week"), 1)
                : BareDayZh.Replace(message, (kept.Week.StartsWith("下下", StringComparison.Ordinal) ? "下下" : kept.Week[..1]) + "${k}", 1));
        if (CurrentFrame is { Waiting: not "none" } || _changeWhen is not null || _changeAsk is not null || AsksByForm(message) || SaysDay(message) || HourSaid.IsMatch(message)
            || (english ? PlanOfWeekEn : PlanOfWeekZh).Match(message) is not { Success: true } m) return (null, message);
        var what = m.Groups["x"].Value.Trim();
        if (!(english ? SoonEn : SoonZh).IsMatch(what)) return (null, message);
        // it is there already: what the calendar says of it is for the rest of the chain
        if ((await AheadAsync(ct).ConfigureAwait(false)).Any(a => NamedIn(what, a.Title, strict: false) > 0)) return (null, message);
        var f = NewFrame("typed", message);
        f.Title = what;
        _weekOfPlan = (m.Groups["w"].Value, f.Id);
        return (Wait(f, "date", FrameMessages.T1(what)), message);
    }

    private static readonly Regex
        ClearDayEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|just|ok(?:ay)?|then|so)[,\s]+)*(?:clear|empty|wipe)\s+(?:out\s+)?(?:my\s+)?(?:(?<that>that\s+(?:whole\s+)?day|the\s+(?:whole\s+)?day|it\s+all)|(?<d>(?:next\s+|this\s+)?[a-z]+day|tomorrow|today|the\s+\d{1,2}(?:st|nd|rd|th)))(?:\s+(?:out|please|pls|for\s+me))*\W*$", Loose),
        ClearDayZh = new(@"^(?:请|帮我|麻烦|那|[，,\s])*(?:把|将)?(?:(?<that>那天|当天|这天|那一天)|(?<d>(?:下?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号])))的?(?:安排|日程|事情?)?(?:都|全部?)?(?:清空|清掉|清了|全删了?|都删了?|全部删掉|都删掉|全删掉)(?:吧|了)?[。！!\s]*$", Loose);

    private static readonly Regex AllOfDayZh = new(@"^\s*(?:请|帮我|麻烦)*(?:把|将)?\s*(?<d>[^，,。]{1,8}?)\s*(?:的?\s*(?:所有|全部|一切)?的?\s*(?:事情?|安排|日程|活动|行程)\s*(?:都|全部?|统统|通通|全都)|的\s*(?:全部|所有|一切)的?\s*(?:事情?|安排|日程|活动|行程)?(?:都)?)\s*(?:给我|帮我)?\s*(?:往[后前]|推|延后|顺延|改|挪|移|取消|删|清|提前)[^，,。？?]{0,14}[。！!\s]*$", Loose),
        AllOfDayEn = new(@"^\s*(?:(?:please|can\s+you|could\s+you|just)\s+)*(?:move|push|shift|postpone|cancel|delete|clear|remove)\s+(?:back\s+)?(?:everything|all\s+(?:(?:of\s+)?(?:my|the)\s+)?(?:events?|entries|plans|appointments|meetings|things|classes))\s+(?:(?:I\s+have|that\s+is|from|on|for)\s+)*(?<d>(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+\d{1,2}\s+[a-z]{3,9}|\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|the\s+\d{1,2}(?:st|nd|rd|th)|(?:next\s+|this\s+)?[a-z]+day|today|tomorrow|(?:this|next)\s+week(?:end)?)\b[^,?!]{0,40}$", Loose);

    /// <summary>「明天的事都往后推一天」, "move everything on Friday to Saturday" (12-25: the built-in model said the sentence back): entries are changed one at a time; what stands there is told, and nothing is changed.</summary>
    private async Task<ChatReply?> AllOfDayAsync(string message, CancellationToken ct)
    {
        if (message.Length > 70 || message.Contains('\n') || AsksByForm(message) || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        // "clear that day", "clear monday", 「把那天清空」: what is there, and where it is deleted
        if ((english ? ClearDayEn : ClearDayZh).Match(message) is { Success: true } clears && (clears.Groups["that"].Success ? (DayGoingOn() ?? DaySpokenOf()) is { } goesOn ? DayText(goesOn, english) : null : SaysDay("on " + clears.Groups["d"].Value) || SaysDay(clears.Groups["d"].Value) ? clears.Groups["d"].Value.Trim() : null) is { } ofDay)
            message = english ? $"delete everything on {ofDay}" : $"把{ofDay}的事都删掉";
        if ((english ? AllOfDayEn : AllOfDayZh).Match(message) is not { Success: true } m || m.Groups["d"].Value.Trim() is var d && !SaysDay(d) && !Regex.IsMatch(d, "^(?:(?:这|本|下)个?(?:周|星期|礼拜)|(?:this|next)\\s+week)$", Loose)
            || await DayAskedAsync(english ? $"what do I have {(Regex.IsMatch(d, "^(?:today|tomorrow|this|next)", Loose) ? string.Empty : "on ")}{d}?" : d + "有什么安排", ct).ConfigureAwait(false) is not { } there) return null;
        return _dayListed is { Count: > 0 } lines ? there with { Answer = there.Answer + "\n" + (Regex.IsMatch(message, @"删|清|取消|\b(?:delete|clear|remove|cancel)\b", Loose) ? FrameMessages.DeleteOnCalendar() : FrameMessages.T229(NameInLine(lines[0]))) } : there;
    }

    /// <summary>The minutes, when a length is all that is said; 0 for anything else.</summary>
    internal static int LongAlone(string message) => (message.Any(SearchTerms.IsCjk) ? LongAloneZh : LongAloneEn).Match(message) is { Success: true } m ? RelativeDates.LongIn(m.Groups["l"].Value) : 0;
}
