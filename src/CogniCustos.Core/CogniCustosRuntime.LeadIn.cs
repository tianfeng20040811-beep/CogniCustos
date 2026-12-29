using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: words that only lead into a sentence. 「我明天忙不忙」, then 「那下午五点半约小明在食堂吃饭」 was asked for its day, and 「那就周日上午十点去图书馆吧」 put down an entry called 「那就去图书馆」. The lead is
/// left out, and an hour that goes on from the day just spoken of is on that day. 「加个任务：复习线代，12月30日截止」 is read by what stands behind the colon.
/// Also here: 「我先复习什么好」, which the small models answered with advice of their own; the days in the calendar and the tasks say it.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        ThenZh = new(@"^\s*(?:(?:好[的吧啊]?|行|可以|嗯+|ok(?:ay)?)[，,。！!\s]+)?那(?:么(?![多大长久快晚早]))?(?![天个边些次时里本家份件场节门位周会种条位]|晚(?!上))(?:[，,]\s*)?(?:就)?(?:我们?|咱们?)?(?:就)?(?:再|还|也)?\s*", Loose),
        ThenEn = new(@"^\s*(?:(?:ok(?:ay)?|cool|great|good|alright|all\s+right|fine|perfect|sure|nice|well|and|so)[,!.\s]+)*then[,\s]+(?=\S)", Loose),
        ThenTail = new(@"[,\s]+then\s*[.!]*\s*$", Loose),
        FineLead = new(@"^\s*(?:(?:ok(?:ay)?|cool|great|good|alright|all\s+right|fine|perfect|sure|nice|well|so)[,!.\s]+)+", Loose),
        // 「吃完饭一点去图书馆」, 「然后四点打羽毛球」, "after that badminton at 4": it goes on after the entry just put down
        AfterZhLead = new(@"^\s*(?:(?:(?:吃完|喝完|开完|上完|考完|打完|看完|忙完|弄完|做完)(?:早饭|午饭|晚饭|饭|会|课|试|球|电影)?|结束|完事)(?:以后|之后|了|后)?|然后|之后|接着|随后|完了(?:以后|之后)?)[，,\s]*(?:我们?|咱们?)?(?:再|就|还|要|得)*\s*", Loose),
        AfterEnLead = new(@"^\s*(?:(?:and|ok(?:ay)?|so)[,\s]+)*(?:after\s+(?:that|it|lunch|dinner|breakfast|class|the\s+(?:meeting|class|lecture|exam|movie|game|test|quiz))|afterwards?|then)[,\s]+(?=\S)", Loose),
        AgainThen = new("(?<=[点分半钟时刻0-9])\\s*(?:再|就)(?=去|来|一起|约|跟|和)", Loose),
        TaskLeadZh = new(@"^\s*(?:请|帮我|麻烦你?|给我|[，,\s])*(?:记|加|添加|新增|新建|创建|建|放|列)(?:上|下|一下|入)?\s*(?:一?[个条项])?\s*新?的?(?:任务|待办)(?:事项)?\s*[：:，,]\s*", Loose),
        TaskOnlyKind = new(@"^\s*(?:the\s+|my\s+)?(?:assignments?|homework|tasks?|reports?|deadlines?|work|essays?|projects?)\s*,?\s*due\b", Loose),
        ListLeadEn = new(@"^\s*(?:(?:ok(?:ay)?|please|pls|so|can\s+you|could\s+you|help\s+me)[,\s]+)*(?:add|put|note|schedule|create|set\s+up|book|i\s+have|i['’]ve\s+got|there\s+are)\s+(?:(?:these|the\s+following|\d|two|three|four|five|a\s+few|some|several)\s*)+(?:new\s+)?(?:things?|entries|events?|items?|plans?|stuff|appointments?|classes|tasks?)?\s*(?:(?:to|in|into|on)\s+(?:my|the)\s+calendar)?\s*(?:(?:on\s+|for\s+)?(?<d>" + LiDayEn + @"))?\s*(?:[:：]|\s-\s)\s*", Loose),
        // "on Sunday: gym at 9am, laundry at 11am", 「周日有两件事：上午九点健身，晚上七点吃饭」: the day in front is the day of each of them
        DayHeadEn = new(@"^\s*(?:(?:ok(?:ay)?|so|please|and|also)[,\s]+)*(?:on\s+|for\s+)?(?<d>" + LiDayEn + @")\s*(?:[:,：]|\s-)\s+(?=\S)", Loose),
        DayHeadZh = new(@"^(?:那么?|还有|另外|帮我记?|我|[，,\s])*(?<d>(?:这|本|下下?)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|大?后天|\d{1,2}\s*月\s*\d{1,2}\s*[日号]|\d{1,2}[日号])(?:我)?(?:(?:有|要做|要办|安排|加)?(?:[两三四五六几\d]|一些)?(?:个|件|条|项)(?:事情?|日程|安排|活动)(?:要做|要办)?|有(?:这些|以下|下面这些)(?:事情?|安排))?\s*[：:，,]\s*(?=\S)", RegexOptions.CultureInvariant),
        ListLeadZh = new(@"^\s*(?:请|帮我|麻烦你?|给我|那|[，,\s])*(?:加|记|添加|安排|写|放|有)(?:上|下|一下|入)?(?:以下|下面|这)?(?:[两三四五六几\d]|一些)?(?:个|件|条|项)?(?:新的?)?(?:事情?|日程|安排|活动|东西)?\s*[：:]\s*", Loose),
        TaskLeadEn = new(@"^\s*(?:please\s+)?(?:add|create|make|note|new)\s+(?:an?\s+)?(?:new\s+)?(?:task|to-?do)(?:\s+item)?\s*[:,]\s*", Loose),
        FirstZh = new(@"^\s*(?:那么?|所以|你说|你觉得|帮我看看|[，,\s])*(?:我们?|咱们?)?(?:现在|今天|今晚|明天|这?周末|接下来|这周|考前)?(?:到底|究竟)?(?:应该|该|要|得|可以)?(?:最|优)?先(?:复习|看|准备|学|搞|弄|做)(?:什么|啥|哪一?[门科个](?:课|考试|科目|功课)?|哪些)(?:比较|更)?(?:好|合适|重要)?(?:一点|些|点)?[呢啊呀吗]?\s*[？?。]*\s*$", Loose),
        FirstEn = new(@"^\s*(?:(?:so|and|then|ok(?:ay)?|hey|hm+)[,\s]+)*(?:what|which\s+(?:one|course|subject|exam|class|module|thing))\s+(?:should|do|shall|must|would|can)\s+(?:i|we)\s+(?:(?:revise|study|prepare(?:\s+for)?|review|do|start(?:\s+with)?|begin(?:\s+with)?|work\s+on|tackle|learn|read)\s+first|(?:start|begin)\s+(?:with|revising|studying))\s*[?.!]*\s*$", Loose);

    /// <summary>The day the turn before was about: the one asked about, the one of the line that was told, or the one of what was put down.</summary>
    private DateTime? DayGoingOn() =>
        (_turnNo - _listedTurn <= 1 ? _listedDay ?? DayListed() : null) is { } listed ? listed
        : _lastMade is var (items, turn) && _turnNo - turn <= 1 && items.Select(i => i.Day).Distinct().ToList() is [var made] ? made.ToDateTime(TimeOnly.MinValue) : null;

    private async Task<string> WithoutLeadAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? TaskLeadEn : TaskLeadZh).Match(message) is { Success: true } task && message[task.Length..] is { Length: > 3 } due && (DueOnDay(due) || DueAtHour(due)))
        {
            if (english && TaskOnlyKind.IsMatch(due)) _taskLead = _turnNo;   // "add a task: assignment, due 5 March" without its lead asks what is due then
            return due;
        }

        // "add 3 things: gym Sunday 9am, laundry Sunday 11am, …", 「帮我加三个日程：…」
        if ((english ? ListLeadEn : ListLeadZh).Match(message) is { Success: true, Length: > 0 } listLead && Regex.Matches(message[listLead.Length..], @"[,，;；、]|\band\b").Count > 0 && SaysWhen(message[listLead.Length..]))
            message = (listLead.Groups["d"].Value is { Length: > 0 } forAll ? $"on {forAll}, " : string.Empty) + message[listLead.Length..];
        if ((english ? DayHeadEn : DayHeadZh).Match(message) is { Success: true } head && message[head.Length..] is { Length: > 3 } things && !SaysDay(things) && HourSaid.Matches(things).Count > 1 && !AsksByForm(message) && !ChangeAsked.IsMatch(message)
            && !IsMoved.IsMatch(message) && !AsksToDelete(message) && !FxTurns.IsMatch(message)) return english ? $"{(Regex.IsMatch(head.Groups["d"].Value, "^(?:today|tomorrow|tmr|tonight)$", Loose) ? string.Empty : "on ")}{head.Groups["d"].Value} {things}" : head.Groups["d"].Value + things;

        // 「我后天忙不忙」 between the two (12-25): then it goes on from the day asked about, not from the card put down before
        var asked = _turnNo - _listedTurn <= 1 && _listedDay is not null;
        var after = !asked && LastPut() is { Kind: "block" } put && (english ? AfterEnLead : AfterZhLead).Match(message) is { Success: true, Length: > 0 } behind ? ((WaitingItem Put, Match Lead)?)(put, behind) : null;
        // "and dinner at 8" right after badminton on Saturday evening
        if (after is null && !asked && english && !FxTurns.IsMatch(message) && !LeadRequest.IsMatch(message) && !RemindsToDo.IsMatch(message) && LastPut() is { Kind: "block" } before && MtAndEn.Match(message) is { Success: true, Length: > 0 } and) after = (before, and);
        var behindIt = after?.Lead ?? (english ? ThenEn : ThenZh).Match(message);
        if (!behindIt.Success && asked) behindIt = (english ? AfterEnLead : AfterZhLead).Match(message);
        // "ok badminton at 8pm then"
        if (!behindIt.Success && english && (ThenTail.IsMatch(message) || asked)) behindIt = FineLead.Match(message);
        // "study for the final from 2 to 5", 「两点到五点复习期末」 right after the question about that day
        var goesOn = asked && !behindIt.Success && PlansThen(message);
        // "put gym at 5 then" after a question about that day
        if (behindIt is not { Success: true, Length: > 0 } lead && !(asked && english && ThenTail.IsMatch(message)) && !goesOn) return message;
        if (asked && english && behindIt.Success && FineLead.IsMatch(message) && !ThenEn.IsMatch(message) && !AfterEnLead.IsMatch(message) && !ThenTail.IsMatch(message) && !PlansThen(message[behindIt.Length..])) return message;
        lead = behindIt;
        var rest = message[(lead.Success ? lead.Length : 0)..];
        if (english) rest = ThenTail.Replace(rest, string.Empty);
        else rest = AgainThen.Replace(rest, string.Empty);
        // a question, a change or a deletion goes on from something that is there, and has its own rules
        if (AsksByForm(message) || WorkNow.AsksForIt(message) || ChangeAsked.IsMatch(message) || IsMoved.IsMatch(message) || ShiftSaid(message) is not null || AsksToDelete(message) || !SaysWhen(rest) && BareHourIn(rest) is null && !HourSaid.IsMatch(rest) && !SpanBareEn.IsMatch(rest)
            || ContentOf(IntentFrame.WithoutDatesAndTimes(rest)).Length < 2 || SaidWhole(rest, await NamesThereAsync(ct).ConfigureAwait(false)) is { Count: > 0 }) return message;
        // it goes on from the question about that day, not from the card put down before the question; the card itself goes on waiting
        if (asked) _frame = null;
        if (SaysDay(rest)) return rest;
        if ((after is { } a ? a.Put.Day.ToDateTime(TimeOnly.MinValue) : DayGoingOn() ?? (ThatDayToo.IsMatch(message) ? DaySpokenOf() : null)) is not { } day || day < FrameClock().Date) return rest;
        // "and brunch next day at 11" after a dinner (12-26): the day after it, and its hour is not one after the dinner
        if (LeanNextDay.Match(rest) is { Success: true } nextDay && (LastPut()?.Day.ToDateTime(TimeOnly.MinValue) ?? day) is var from0)
        {
            var bare = Regex.Replace(rest.Remove(nextDay.Index, nextDay.Length), @"\s+", " ").Trim(' ', '.', '!', ',', '，');
            return english ? $"{bare} on {from0.AddDays(1).ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"{from0.AddDays(1).Month}月{from0.AddDays(1).Day}日{bare}";
        }

        rest = after is { Put: { Start: { } from } last } ? WithHalfAfter(rest, last.End ?? from, english) : AfterMeal(lead.Value) is { } meal ? WithHalfAfter(rest, meal, english)
            : _freeFrom is var (free, told) && _turnNo - told <= 1 ? WithHalfAfter(rest, free, english) : WithHalfBefore(rest, english);
        return english ? $"{rest.TrimEnd(' ', '.', '!')} on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"{day.Month}月{day.Day}日{rest}";
    }

    /// <summary>「吃完饭一点去图书馆」 with no entry before it: one o'clock after a meal is 13:00.</summary>
    private static TimeOnly? AfterMeal(string lead) => !Regex.IsMatch(lead, "饭|lunch|dinner|breakfast", Loose) ? null : new TimeOnly(Regex.IsMatch(lead, "早饭|breakfast", Loose) ? 7 : Regex.IsMatch(lead, "晚饭|dinner", Loose) ? 17 : 11, 30);

    /// <summary>The first such hour that comes after the entry just put down: 11:30–12:30, then 「一点」 is 13:00.</summary>
    private static string WithHalfAfter(string rest, TimeOnly end, bool english)
    {
        if (IntentFrame.SaysHalfOfDay(rest)) return rest;
        string? Half(int h) => h is < 1 or > 11 ? null : new TimeOnly(h, 59) >= end ? "am" : new TimeOnly(h + 12, 59) >= end ? "pm" : null;
        if (english && SpanBareEn.Match(rest) is { Success: true } span && Half(int.Parse(span.Groups["h"].Value, CultureInfo.InvariantCulture)) is { } both) return SpanBareEn.Replace(rest, m => $"{m.Groups["a"].Value} {both}{m.Groups["mid"].Value}{m.Groups["b"].Value} {EndHalf(m, both)}", 1);
        if (english) return BareAtEn.Replace(rest, m => Half(int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture)) is { } half ? $"{m.Value} {half}" : m.Value, 1);
        // 「吃完饭一点去图书馆」: right behind such words 一点 is an hour, not "a little"
        if ((Regex.Match(rest, @"^(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|钟)?(?=[去到来在和跟约打看学做回\s，,])") is { Success: true } first ? first.Value : BareHourIn(rest)) is not { Length: > 0 } bare) return rest;
        var said = Regex.Match(bare, @"[一二两三四五六七八九十\d]+").Value;
        var hour = int.TryParse(said, out var digits) ? digits : SpokenTimes.NumberIn(said) ?? 0;
        return Half(hour) is { } part && rest.IndexOf(bare, StringComparison.Ordinal) is >= 0 and var at ? rest.Insert(at, part == "am" ? "上午" : hour >= 6 ? "晚上" : "下午") : rest;
    }

    /// <summary>"from 2 to 5", "2-4": neither hour says which half of the day.</summary>
    private static readonly Regex SpanBareEn = new(@"\b(?<a>(?:(?:from|at|between)\s+)?(?<h>1[0-2]|[1-9])(?::[0-5]\d)?)(?<mid>\s*(?:to|till|until|and|-|–)\s*)(?<b>(?<i>1[0-2]|[1-9])(?::[0-5]\d)?)(?!\s*[ap]\.?m\b)(?![\d:]|\s*(?:days?|weeks?|hours?|minutes?|mins?|pages?|chapters?|questions?|people|things?|times?)\b)", Loose);

    /// <summary>"from 10 to 1" in the morning ends in the afternoon.</summary>
    private static string EndHalf(Match span, string half) => half == "am" && (span.Groups["i"].Value == "12" || int.Parse(span.Groups["i"].Value, CultureInfo.InvariantCulture) < int.Parse(span.Groups["h"].Value, CultureInfo.InvariantCulture)) ? "pm" : half;

    private const string LiDayEn = @"(?:(?:this|next|coming)\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|today|tomorrow|tmr|tonight|the\s+\d{1,2}(?:st|nd|rd|th)|\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}(?:st|nd|rd|th)?";

    /// <summary>"the library closes at 5", "from 2 to 5 is the hottest time", 「两点到五点最热」: a fact, nothing to put down.</summary>
    private static readonly Regex TellsFact = new(@"\b(?:is|are|was|were|has|had|closes|opens|leaves|lands|reaches|flies|starts|begins|ends|finishes|runs|goes|comes|arrives|departs|said|says|does|did|looks|feels|gets|works|wants|needs|takes|sleeps|eats|called|came|went|left|started|ended|closed|opened|works?\s+for\s+(?:me|him|her|them|us)|too)\b|['’]s\s+(?:at|the|a|too|so|not|free|busy)\b"
        + @"|最|很|太(?!极)|挺|比较|有点|特别|更(?!新|换|改)|没(?!收)|关门|开门|打烊|下课|放学|下班|才|已经|都(?!市)|不|(?:了|的|吗|呢)[。！!\s]*$", Loose);

    private static readonly Regex StatesOnly = new(@"^\s*(?:(?:ok(?:ay)?|so|but|and|well)[,\s]+)*(?:i|we|he|she|it|they|you|that|this|there|(?:my|the)\s+(?:class(?:es)?|lectures?|shift|work)|classes|lectures?)\b(?!\s*(?:['’]ll|will|want|need|would|['’]d|['’]m\s+going|am\s+going|plan|have\s+to|should|must|can)\b)|^(?:那|不过|但是?)?(?:我(?!要|想|得|去|们|打算|准备|来|约)|他|她|它|老师|平时|一般)", Loose);

    /// <summary>Something to do with an hour and no day, said right after the question about a day: 「两点到五点复习期末」.</summary>
    private bool PlansThen(string message) => message.Length is > 4 and <= 60 && !SaysDay(message) && !ThatDayToo.IsMatch(message) && !AsksByForm(message) && !OnlyPast(message) && !MtUsual.IsMatch(message) && !LeadRequest.IsMatch(message) && !StatesOnly.IsMatch(message) && !TellsFact.IsMatch(message) && !FxTurns.IsMatch(message)
        && (HourSaid.IsMatch(message) || BareHourIn(message) is not null || SpanBareEn.IsMatch(message));

    private static readonly Regex BareAtEn = new(@"\b(?<at>at|around|about)\s+(?<h>1[0-2]|[1-9])(?<m>:[0-5]\d)?(?!\s*[ap]\.?m\b)(?![\d:])", Loose);

    /// <summary>「我明天下午有没有空」, then 「那约他五点半在食堂见」: the half of the day asked about, when that hour is in it.</summary>
    private string WithHalfBefore(string rest, bool english)
    {
        string asked;
        lock (_turns) asked = Told() is { Count: > 0 } turns ? turns[^1].Question : string.Empty;
        if (IntentFrame.SaysHalfOfDay(rest) || DayParts.Match(asked) is not { Success: true } part) return rest;
        var (late, night) = (Regex.IsMatch(part.Value, "下午|傍晚|晚|afternoon|evening|tonight", Loose), Regex.IsMatch(part.Value, "晚|evening|tonight", Loose));
        if (!late && !Regex.IsMatch(part.Value, "早上|上午|morning", Loose)) return rest;
        bool Fits(int h) => night ? h is >= 5 and <= 11 : late ? h is 12 or <= 7 : h is >= 6 and <= 12;
        if (english && SpanBareEn.Match(rest) is { Success: true } span && Fits(int.Parse(span.Groups["h"].Value, CultureInfo.InvariantCulture))) return SpanBareEn.Replace(rest, m => $"{m.Groups["a"].Value} {(late ? "pm" : "am")}{m.Groups["mid"].Value}{m.Groups["b"].Value} {EndHalf(m, late ? "pm" : "am")}", 1);
        if (english) return BareAtEn.Replace(rest, m => Fits(int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture)) ? $"{m.Value} {(late ? "pm" : "am")}" : m.Value, 1);
        if (BareHourIn(rest) is not { Length: > 0 } bare) return rest;
        var said = Regex.Match(bare, @"[一二两三四五六七八九十\d]+").Value;
        if (!Fits(int.TryParse(said, out var digits) ? digits : SpokenTimes.NumberIn(said) ?? 0)) return rest;
        return rest.IndexOf(bare, StringComparison.Ordinal) is >= 0 and var at ? rest.Insert(at, night ? "晚上" : late ? "下午" : "上午") : rest;
    }

    private static readonly Regex
        WhichFirstZh = new(@"^\s*(?:那么?|所以|[，,\s])*(?:这[几两些]个?(?:里面?|中|当中)?的?)?\s*(?:哪一?[个件项门场条](?:作业|任务|考试|课)?(?:是|要|得|该)?(?:最(?:早|先|近|急|快|紧急)|先)的?(?:交|到期|截止|考|开始|到|做|来)?|先(?:交|到|考)(?:的是)?哪一?[个件项门场条]|最(?:早|先|近|急|紧急)的?(?:是)?(?:哪一?[个件项门场条]|什么))(?:作业|任务|考试|课)?的?[呢啊呀]?\s*[？?。]*\s*$", Loose),
        WhichFirstEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?)[,\s]+)*(?:which|what)(?:\s+one|\s+of\s+(?:them|these|those|the\s+two))?(?:['’]?s|\s+is|\s+are|\s+comes?|\s+will\s+be)\s+(?:due\s+|up\s+)?(?:the\s+)?(?:very\s+)?(?:first|earliest|soonest|nearest|most\s+urgent)(?:\s+one)?(?:\s+due)?\s*[?.]*\s*$", Loose);

    /// <summary>"which one is first", 「哪个最急」 right after a list of hand-ins or entries (12-25: the built-in model named the later one). Null when the last answer named fewer than two of them.</summary>
    private async Task<ChatReply?> FirstOfThemAsync(string message, CancellationToken ct)
    {
        // the student's own words as well: the reader wrote 「这周最先到期的是什么？」 for 「哪个最急」, and the first entry of the calendar was told in place of the nearest hand-in (12-29)
        static bool Asks(string said) => said.Length is > 0 and <= 50 && (said.Any(SearchTerms.IsCjk) ? WhichFirstZh : WhichFirstEn).IsMatch(said);
        if (CurrentFrame is { Waiting: not "none" } || !Asks(message) && !Asks(_meant?.Typed ?? _rawSaid ?? string.Empty)) return null;
        string told;
        lock (_turns) told = Told() is { Count: > 0 } turns ? turns[^1].Answer : string.Empty;
        var there = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => told.Contains(FrameMessages.Shown(a.Title), StringComparison.OrdinalIgnoreCase)).ToList();
        if (there.Count < 2) return null;
        var that = there.TakeWhile(a => a.Day.Date == there[0].Day.Date).ToList();
        // a hand-in has no hour of its own: with one of them on that day all of the day are named
        var lines = (that.Any(a => a.Task) ? that.Take(3) : that.Take(1)).Select(a => a.Line).ToList();
        var many = _manyListed;
        var first = Listed(message, FrameMessages.T234(lines), lines);
        if (many is { } before && _turnNo - before.Turn <= 3) _manyListed = many;   // "and the other one to 4" is the other one of the list before
        return first;
    }

    private static bool AsksWhatFirst(string message) => message.Length <= 60 && ((message.Any(SearchTerms.IsCjk) ? FirstZh : FirstEn).IsMatch(message) || (message.Any(SearchTerms.IsCjk) ? FdFirstZh : FdFirstEn).IsMatch(message));

    /// <summary>「我先复习什么好」, "what should I revise first?": the exams and the hand-ins ahead, the nearest first. Null with none of them, so that the model may answer.</summary>
    private async Task<ChatReply?> WhatFirstAsync(string message, CancellationToken ct)
    {
        if (!AsksWhatFirst(message) || CurrentFrame is { Waiting: not "none" }) return null;
        var coming = await AheadAsync(ct).ConfigureAwait(false);
        // 「我今天该做什么」, "what should I do today": what today holds is told by the day's own list; with nothing on today the nearest comes first (12-28)
        if (Regex.IsMatch(message, @"今天|今晚|\btoday\b|\btonight\b|\bthis\s+(?:morning|afternoon|evening)\b", Loose) && !Regex.IsMatch(message, @"先|\bfirst\b", Loose) && coming.Any(a => a.Day.Date == FrameClock().Date)) return null;
        var ahead = coming.Where(a => a.Task || StudyPlanner.KindOf(a.Title) == PlanKind.Exam).OrderBy(a => a.Day).Take(5).ToList();
        // a task past its day comes before all of them (12-28)
        var today = DateOnly.FromDateTime(FrameClock().Date);
        var late = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && TaskDue.TryParse(t.Due, out var on, out _) && on < today && on >= today.AddDays(-60)).OrderBy(t => t.Due, StringComparer.Ordinal).Take(3).Select(t => DayMessages.DueLine(t) + FrameMessages.T320Past()).ToList();
        if (ahead.Count == 0 && late.Count == 0) return await FdNothingAsync(message, ct).ConfigureAwait(false);   // FirstDay.cs
        List<string> lines = [.. late, .. ahead.Select(a => a.Line).Take(5 - late.Count)];
        return Listed(message, FrameMessages.T230(lines), lines);
    }

    /// <summary>"lunch at 1 and movie at 7 on Sunday": the day at the end holds for both.</summary>
    private string DayForBoth(string message) =>
        message.Length > 120 ? message
        // "… , both on friday", 「九点看房然后下午两点上课，都是明天」
        : DayOfAllZh.Match(message) is { Success: true } allZh && SaysDay(allZh.Groups["day"].Value) && !SaysDay(message[..allZh.Index]) ? allZh.Groups["day"].Value + message[..allZh.Index]
        : DayLastEn.Match(DayOfAllEn.Replace(message, " ${day}")) is { Success: true } m && !SaysDay(m.Groups["a"].Value) && !SaysDay(m.Groups["b"].Value) ? $"{m.Groups["a"].Value} {m.Groups["day"].Value}{(m.Groups["j"].Value.Contains("then", StringComparison.OrdinalIgnoreCase) ? ", then " : " and ")}{m.Groups["b"].Value}" : message;

    private static readonly Regex
        DayOfAllZh = new(@"[，,]\s*(?:都|全|全都)(?:是|在|算)?(?<day>(?:下?下?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|大?后天|\d{1,2}月\d{1,2}[号日]|\d{1,2}[号日]))(?:的)?$", RegexOptions.CultureInvariant),
        DayOfAllEn = new(@"\s*,?\s*(?:both|all|they['’]?re\s+(?:both|all)|they\s+are\s+(?:both|all))\s+(?:are\s+)?(?=(?:on\s+)?(?:(?:this|next)\s+)?(?:mon|tue|wed|thu|fri|sat|sun|tomorrow|today|the\s+\d))(?<day>[^,.;!?]{3,24})\W*$", Loose);

    private static readonly Regex DayLastEn = new(@"^(?<a>[^,;.!?\n]{2,60}?\s(?:at|from)\s+\d[\d:.]*(?:\s*[ap]\.?m\.?)?(?:\s*(?:to|until|till|-)\s*\d[\d:.]*(?:\s*[ap]\.?m\.?)?)?)(?<j>\s*,?\s+(?:and\s+then|then|and)\s+)(?<b>[^,;.!?\n]{2,60}?\s(?:at|from)\s+\d[\d:.]*(?:\s*[ap]\.?m\.?)?(?:\s*(?:to|until|till|-)\s*\d[\d:.]*(?:\s*[ap]\.?m\.?)?)?)\s+(?<day>tomorrow|today|(?:on\s+)?(?:(?:this|next|coming)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|on\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?[a-z]{3,9})?)[\s.!]*$", Loose);
}
