using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, a batch of everyday talks: what is said right after something was changed, looked up, or told from a course plan. "badminton too" and 「羽毛球也改到那天」 (the dentist was moved once
/// more), "same for badminton"; 「下周哪天最空」 and then 「那就周五下午两点到四点复习」 (it was the Friday of this week, which had passed); "when is assignment 2 due?" and then "put it on 8 January as
/// the deadline" (a task called "it as the deadline"). The sentence is given back in full, and the other rules read it.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What was typed for the last change that was written at once: "push it back an hour", for "same for badminton".</summary>
    private string? _lastOrder;

    private const string FoLeadEn = @"^\s*(?:(?:and|also|then|so|ok(?:ay)?|now|plus|oh|yes|yeah|great|thanks|please|can\s+you|could\s+you)[,\s]+)*";
    private const string FoLeadZh = @"^(?:还有|那么?|就|然后|另外|对了|再|顺便|嗯|好的?|所以|帮我|请|麻烦你?|给我|[，,\s])*";

    private static readonly Regex
        FoOnlyAsksEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|but|then|wait|oh|hmm+)\W+)*(?:is|are|does|do|did|will|was|were|has|have|should|what|when|where|why|how|which|who)\b", Loose),
        FoOnlyAsksZh = new(@"^(?![^？?]*[改挪移推换调]).*(?:吗|么|行不行|可不可以|好不好|会不会|要不要)[？?。\s]*$", RegexOptions.CultureInvariant),
        FoSameEn = new(FoLeadEn + @"(?:(?:do\s+|make\s+)?(?:the\s+)?same\s+(?:thing\s+)?(?:for|with|goes\s+for|to)\s+(?<x>[^,.?!\n]{2,40}?)|(?<x>[^,.?!\n]{2,40}?)\s+(?:too|as\s+well|also|likewise|the\s+same(?:\s+(?:thing|way))?|ditto))(?:\s+(?:please|too|as\s+well))*[.!\s]*$", Loose),
        FoThereEn = new(FoLeadEn + @"(?:(?:move|push|shift|put|change|bring|do)\s+)?(?<x>[^,.?!\n]{2,40}?)\s+(?:to|on|for)\s+(?:that|the\s+same)\s+(?:same\s+)?(?:day|date)(?:\s+(?:too|as\s+well|also|please))*[.!\s]*$", Loose),
        FoToEn = new(FoLeadEn + @"(?<x>[^,.?!\n]{2,40}?)\s+(?<to>(?:to|by|back|forward|(?:an?|half\s+an|\d{1,2})\s+(?:hours?|minutes?|mins?|days?)\s+(?:later|earlier))\b[^,.?!\n]{0,30}?)\s+(?:too|as\s+well|also)(?:\s+please)?[.!\s]*$", Loose),
        FoSameZh = new(FoLeadZh + @"(?<x>[^，,。？?！!\n]{2,14}?)(?:也|同样)(?:是|一样|这样|照办|照改|这么改|同样|如此)(?:处理|改|办|弄)?(?:一下)?(?:吧|啊|哦|了|的)*[。.！!\s]*$", Loose),
        FoThereZh = new(FoLeadZh + @"(?:把|将)?(?<x>[^，,。？?！!\n]{2,14}?)(?:也|同样)?(?:给我|帮我)?(?:改|挪|移|推|换|调|放|安排)(?:到|在|去|成)?(?:那|同|当|这)(?:一)?天(?:去)?(?:吧|啊|哦|了)*[。.！!\s]*$", Loose),
        FoOkPut = new(@"^\s*(?:(?:ok(?:ay)?|great|cool|nice|good|perfect|alright|right|sure|yes|yeah|yep|fine|thanks|so|then|now)[,!.\s]+)+(?=(?:please\s+)?(?:put|add|schedule|set|book|note|mark|remind|move|push|shift|change|cancel|delete|remove)\s+\S)", Loose),
        FoByFirst = new(@"^\s*(?:(?:so|and|ok(?:ay)?|hey|hi|also)[,\s]+)*(?<when>(?:by|before|until|no\s+later\s+than)\s+[^,.?!\n]{3,36}?),?\s+(?<who>I|we)\s*(?<rest>(?:['’]?ve\s+got\s+to|have\s+(?:got\s+)?to|need\s+to|must|should|gotta|got\s+to|want\s+to|(?:['’]?m|am|are)\s+supposed\s+to)\s+[^?\n]{4,80}?)[.!\s]*$", Loose);

    /// <summary>"by 3 January I have to finish the slides", "badminton too", 「截止日期记成1月8号」, 「那就周五下午两点复习」: with what it leans on put in.</summary>
    private async Task<string> FollowsAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 3 or > 120 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || WorkNow.WantsText(message) || WorkNow.BringsText(message)) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if (english && FoOkPut.Match(message) is { Success: true } ok) message = (Regex.IsMatch(ok.Value, @"\bthen\b", Loose) ? "then " : string.Empty) + message[ok.Length..];   // "ok then put badminton at 7pm": then, on the day just asked about
        if (english && FoByFirst.Match(message) is { Success: true } by && SaysDay(by.Groups["when"].Value)) return $"{by.Groups["who"].Value} {by.Groups["rest"].Value.Trim()} {by.Groups["when"].Value}";
        return ThatTimeThen(message, english) ?? await SameWayAsync(message, english, ct).ConfigureAwait(false) ?? OfThePlan(message, english) ?? InWeekSpoken(message);
    }

    // the second thing the same way ------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>What was changed within the last two turns: where it stands now, and where it stood.</summary>
    private (string Title, DateTime Day, TimeOnly? Start, DateTime? WasDay, TimeOnly? WasStart, string? Said)? ChangedLast()
    {
        var (id, title, was, said) = _lastAtOnce is { } done && _turnNo - done.Turn <= 2 && (_lastRevised is not { } newer || newer.Turn <= done.Turn) ? (done.Id, done.Title, done.Was, _lastOrder)
            : _lastRevised is { } card && _turnNo - card.Turn <= 2 ? (card.Id, card.Title, card.Was, null) : (string.Empty, string.Empty, string.Empty, (string?)null);
        if (id.Length == 0 || Gate.Get(id)?.Changes is not [var c, ..]) return null;
        // the last day of a task
        if (TaskDue.TryParse(Field(c.Payload, "due"), out var due, out var until)) return (title, due.ToDateTime(TimeOnly.MinValue), until, ImageEvents.DatesIn(was, FrameClock().Date) is [var old, ..] ? old.Date.Date : null, FxClock(FxHours.Match(was).Groups["a"]), said);
        if (!DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        return (title, day.Date, TimeOnly.TryParse(Field(c.Payload, "start"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : null,
            ImageEvents.DatesIn(was, FrameClock().Date) is [var before, ..] ? before.Date.Date : null, FxClock(FxHours.Match(was).Groups["a"]), said);
    }

    /// <summary>"badminton too", "and the badminton to 5 January as well", 「羽毛球也改到那天」, 「羽毛球也一样」 right after another thing was changed: the plain order for the thing that is named.</summary>
    private async Task<string?> SameWayAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 70 || ChangedLast() is not { } last) return null;
        // "is that ok for the dentist too", 「看牙也行吗」: asked, and nothing is moved by it (it moved the dentist at once, 12-27)
        if ((english ? FoOnlyAsksEn : FoOnlyAsksZh).IsMatch(message)) return null;
        var same = (english ? FoSameEn : FoSameZh).Match(message);
        var there = (english ? FoThereEn : FoThereZh).Match(message);
        var to = english ? FoToEn.Match(message) : Match.Empty;
        var m = there.Success ? there : to.Success ? to : same;
        if (!m.Success) return null;
        var words = m.Groups["x"].Value.Trim();
        var names = (await NamesThereAsync(ct).ConfigureAwait(false)).Select(BareName).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => !n.Equals(last.Title, StringComparison.OrdinalIgnoreCase)).ToList();
        var name = OneCalled(words, names) ?? (names.Where(n => NamesTitle(words, n)).ToList() is [var one] ? one : null) ?? LooselyCalled(words, names);
        if (name is null || NamedIn(words, last.Title, strict: false) > NamedIn(words, name, strict: false)) return null;
        string Order(string when) => english ? $"move the {name} to {when}" : $"把{name}改到{when}";
        if (m == there) return Order(DayText(last.Day, english));
        if (m == to) return SaysWhen(to.Groups["to"].Value) || ShiftSaid(to.Groups["to"].Value) is not null ? $"move the {name} {to.Groups["to"].Value.Trim()}" : null;
        if (last.Said is { } said && ShiftSaid(said) is { } shift)
        {
            var (later, amount) = (shift.Days != 0 ? shift.Days > 0 : shift.Time > TimeSpan.Zero, shift.Days != 0 ? Math.Abs(shift.Days) : (int)Math.Abs(shift.Time.TotalMinutes));
            var unit = shift.Days != 0 ? (english ? " days" : "天") : english ? " minutes" : "分钟";
            return english ? $"{(later ? "push" : "bring")} the {name} {(later ? "back" : "forward")} by {amount}{unit}" : $"把{name}{(later ? "往后推" : "提前")}{amount}{unit}";
        }

        var hour = last.Start is { } now && last.WasStart is { } then && now != then ? Plainly(now, english) : string.Empty;
        if (last.WasDay is { } was && was == last.Day) return hour.Length > 0 ? Order(hour) : null;
        return Order(DayText(last.Day, english) + (hour.Length > 0 ? (english ? " at " : string.Empty) + hour : string.Empty));
    }

    // how long it takes --------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex FoHowLong = new(FoLeadZh + @"(?:它|这个|那个)?(?:一共|总共|大概)?(?:要|是|得|有|开|上|打|需要|持续|弄|搞|花|用|看|做|考|待|呆|去)*(?:多久|多长时间|多长|几个(?:小时|钟头)|多少分钟)(?:来着|呢|啊|呀)?\s*[?？。]*$"
        + @"|^\s*(?:(?:so|and|ok(?:ay)?)[,\s]+)*how\s+long\s+(?:is|does|will)\s+(?:it|that|this)(?:\s+(?:be|take|last|run|going\s+to\s+(?:be|take|last)))?(?:\s+(?:in\s+total|altogether|in\s+all|for))?\s*[?.]*$", Loose);

    private static readonly Regex FoLongOf = new(@"^(?:那么?|请问|[，,\s])*(?<x>[^，,。？?！!\n]{2,30}?)(?:一共|总共|大概)?(?:要|得|会|是)?(?:开|上|打|考|讲|聊|持续|进行)?(?:多久|多长时间|多长|几个(?:小时|钟头))(?:来着|呢|啊|呀)?\s*[?？。]*$"
        + @"|^\s*(?:(?:so|and|ok(?:ay)?)[,\s]+)*how\s+long\s+(?:is|does|will)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?!\n]{2,40}?)(?:\s+(?:be|take|last|run|going\s+to\s+(?:be|take|last)))?\s*[?.]*$", Loose);

    /// <summary>"how long is the final": the one entry it asks about.</summary>
    private async Task<(string Title, bool Task, string Line, DateTime Day)?> LongOfAsync(string message, CancellationToken ct) =>
        message.Length <= 60 && FoLongOf.Match(message) is { Success: true } of && await SaidThingAsync(Regex.Replace(of.Groups["x"].Value.Trim(), @"^(?<e>final|mid-?term)s?$", "${e} exam", Loose), ct).ConfigureAwait(false) is [{ Task: false } one] ? one : null;

    /// <summary>「一共多久」, "how long is it?" of the thing told of, put down or changed last: "how long is it?" was answered with the days left (12-25).</summary>
    private async Task<ChatReply?> HowLongAsync(string message, CancellationToken ct)
    {
        if (message.Length > 60 || CurrentFrame is { Waiting: not "none" }) return null;
        var asked = FoHowLong.IsMatch(message) ? await FocusAsync(2, ct).ConfigureAwait(false) : null;
        // 「小组会要开多久」, "how long is badminton?"
        if (asked is null && FoLongOf.Match(message) is { Success: true } of && of.Groups["x"].Value.Trim() is { Length: > 1 } named && (await NamesThereAsync(ct).ConfigureAwait(false)).Where(n => NamedWhole(named, SampleMark.Replace(n, string.Empty))).ToList() is [var only])
            asked = await StandsNowAsync(only, null, _turnNo, ct).ConfigureAwait(false);
        // 「期末考多久」 of "ABC221 期末考试"
        if (asked is null && await LongOfAsync(message, ct).ConfigureAwait(false) is { } like)
            asked = await StandsNowAsync(PlannerTools.SplitPlace(like.Title).Title.Trim(), null, _turnNo, ct).ConfigureAwait(false);
        if (asked is not { Start: { } from } it) return null;
        if (it.End is not { } to || to <= from) return Listed(message, FrameMessages.T88Line(it.Line) + FrameMessages.T267None(), [it.Line]);
        return Listed(message, FrameMessages.T267((int)(to - from).TotalMinutes, it.Line), [it.Line]);
    }

    // the week that was looked at ----------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex FoWeekday = new(@"(?<![上下这本那每各个几周])(?:周|星期|礼拜)(?<d>[一二三四五六日天])(?![至到和、—–~～-]|[一二三四五六日天])"
        + @"|(?<!\b(?:next|this|last|coming|every|each|following)\s+)(?<!\b(?:next|this)\s+week\s+)\b(?<e>mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)day\b(?!s\b)(?!['’]s\b)(?!\s+(?:next|this|week|after))", Loose);

    /// <summary>「下周哪天最空」, then 「那就周五下午两点到四点复习数据库」, or 「周五呢」: the Friday of the days that were looked at, and not the one of this week.</summary>
    private string InWeekSpoken(string message)
    {
        var today = FrameClock().Date;
        if (message.Length > 100 || message.Contains('\n') || _dayBefore is not var (asked, turn) || _turnNo - turn > 2 || asked.Days.Count is < 2 or > 14 || asked.Days[0].Date <= today) return message;
        if (FoWeekday.Matches(message) is not [var said] || ChangeAsked.IsMatch(message) || AsksToDelete(message) || ImageEvents.DatesIn(message, today).Count > 1 || Regex.IsMatch(message, @"\d\s*[月号/]|[今明后]天|\b(?:today|tonight|tomorrow)\b", Loose)) return message;
        var day = said.Groups["d"].Success ? (DayOfWeek)("日一二三四五六".IndexOf(said.Groups["d"].Value is "天" ? "日" : said.Groups["d"].Value, StringComparison.Ordinal))
            : (DayOfWeek)Array.FindIndex(["sun", "mon", "tue", "wed", "thu", "fri", "sat"], d => said.Groups["e"].Value.StartsWith(d, StringComparison.OrdinalIgnoreCase));
        var on = asked.Days.Where(d => d.DayOfWeek == day).ToList();
        if (on.Count != 1) return message;
        // "ok wednesday 2 to 4 then" must not become "30 December 2 to 4": those are hours (12-25)
        var hours = said.Groups["e"].Success && Regex.IsMatch(message[(said.Index + said.Length)..], @"^\s*\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]m\b|to|-|–|until|till)", Loose) ? " at" : string.Empty;
        return message.Remove(said.Index, said.Length).Insert(said.Index, DayText(on[0], said.Groups["e"].Success) + hours);
    }

    // the thing a course plan told of ------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        FoDeadlineEn = new(FoLeadEn + @"(?:put|add|note|mark|save|set|write|record)\s+(?:it|that|this|(?:the|its)\s+(?:deadline|due\s+date))(?:\s+down)?\s+(?:(?:as|to|for|on|at|due|by)\s+)*(?<when>[^?\n]{3,40}?)(?:\s+as\s+(?:the|a|its|my)\s+(?:deadline|due\s+date))?(?:\s+please)?[.!\s]*$", Loose),
        FoDueEn = new(FoLeadEn + @"(?:(?:actually|well|but)[,\s]+)*(?:it|that|(?:the|its)\s+(?:deadline|due\s+date))(?:\s+is|['’]s)\s+(?:due\s+)?(?:(?:on|by|at)\s+)?(?<when>[^?\n]{3,40}?)[.!\s]*$", Loose),
        FoOfItEn = new(@"\b(?<v>remind\s+me\s+(?:of|about))\s+(?:it|that|this)\b", Loose),
        FoDeadlineZh = new(FoLeadZh + @"(?:把)?(?:它的?|这个的?|那个的?)?(?:截止|到期|交|提交)的?(?:日期|时间|日子|日)?(?:给我|帮我|先)*(?:记(?:成|到|在|为|上|一下)?|设(?:成|定?为|到|在)?|定(?:成|在|为|到)?|写(?:成|在|上)?|标(?:成|在|为)?|放(?:在|到)?|就?是|为|[:：])\s*(?<when>[^，,。？?\n]{2,20}?)(?:吧|啊|了|哦|呢)*[。.！!\s]*$", Loose),
        FoTaskZh = new(FoLeadZh + @"(?:把)?(?:它|这个|那个)?(?:加|建|记|添|新建|弄|开|设|放)(?:一?[个条下]|上|到|进|入)?(?:我的)?(?:任务|待办)(?:列表|清单|里面?|中)?[，,：:\s]*(?<when>[^，,。？?\n]{2,20}?)(?:截止|到期|(?:之前?|以前|前)?要?交)?(?:吧|啊|了|哦|呢)*[。.！!\s]*$", Loose),
        FoDueZh = new(FoLeadZh + @"(?:它|这个|那个)?(?:是|要|得)?(?<when>[^，,。？?\n]{2,16}?)(?:截止|到期|(?:之前?|以前|前)?要?交)(?:的|了|哦|吧)*[。.！!\s]*$", Loose),
        FoRemindZh = new(FoLeadZh + @"(?<when>[^，,。？?\n]{2,20}?)提醒(?:一下)?我(?:一下|一声|吧|啊|哦)*[。.！!\s]*$", Loose);

    /// <summary>"When is assignment 2 due?" told the week alone, and now the day is given: "put it on 8 January 11pm as the deadline", 「截止日期记成1月8号」, "remind me of it on the 7th at 8pm".</summary>
    private string? OfThePlan(string message, bool english)
    {
        if (ThingOfPlan(english) is not { } thing) return null;
        bool OnlyWhen(string words) => SaysDay(words) && SmWhenLeft.Replace(HalfWords.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(words), " "), " "), string.Empty).Length == 0;
        if (english)
        {
            if (FoOfItEn.IsMatch(message)) return FoOfItEn.Replace(message, m => m.Groups["v"].Value + " " + thing, 1);
            var day = Regex.IsMatch(message, @"\b(?:deadline|due)\b", Loose) ? (FoDeadlineEn.Match(message) is { Success: true } note ? note : FoDueEn.Match(message)) : Match.Empty;
            return day.Success && OnlyWhen(day.Groups["when"].Value) ? $"add a task: {thing}, due {day.Groups["when"].Value.Trim()}" : null;
        }

        var due = new[] { FoDeadlineZh, FoTaskZh, FoDueZh }.Select(f => f.Match(message)).FirstOrDefault(m => m.Success && OnlyWhen(m.Groups["when"].Value));
        if (due is not null) return $"加个任务：{thing}，{due.Groups["when"].Value.Trim()}截止";
        return FoRemindZh.Match(message) is { Success: true } remind && OnlyWhen(remind.Groups["when"].Value) ? $"{remind.Groups["when"].Value.Trim()}提醒我{thing}" : null;
    }

    /// <summary>The thing a course plan told of, when nothing else was spoken of since.</summary>
    private string? ThingOfPlan(bool english)
    {
        if (_planTalk is not { Asked.Thing: { Length: > 1 } asked } talk || _turnNo - talk.Turn > 2 || _listedTurn > talk.Turn || _lastMade is var (_, put) && put > talk.Turn || _lastAtOnce is { } moved && moved.Turn > talk.Turn) return null;
        var thing = english ? char.ToUpperInvariant(asked[0]) + asked[1..] : asked;
        // with files of several courses the name says which one
        if (talk.Documents.Count == 1 && Knowledge.Documents() is var files && files.Select(d => CodeOf(d.Name)).Where(c => c.Length > 0).Distinct().Count() > 1 && files.FirstOrDefault(d => talk.Documents.Contains(d.Id)) is { } file && CodeOf(file.Name) is { Length: > 0 } code) thing = code + " " + thing;
        return thing;
    }
}

public static partial class FrameMessages
{
    /// <summary>Asked how long the thing takes that was told of last.</summary>
    public static string T267(int minutes, string line)
    {
        var (h, m) = (minutes / 60, minutes % 60);
        var zh = (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty);
        var en = (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minutes" : string.Empty);
        var ms = (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty);
        return PromptLanguage.A($"{zh}：{line}。", $"{en}: {line}.", $"{ms}: {line}.");
    }

    public static string T267None() => PromptLanguage.A("没有记结束时间。", " No end time is noted for it.", " Masa tamatnya tidak dicatat.");
}
