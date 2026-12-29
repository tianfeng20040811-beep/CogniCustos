using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, conversations that go to and fro between the calendar and a course: "What is on Monday?" "And what does lecture 5 say about aging?" "And Wednesday?"; a course question and a change
/// in one sentence; "what is due before the group meeting?"; "how much is it worth?" of the exam that was just put down. Each half was answered when it was asked alone.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The last question about the student's own days, kept while they ask about a course in between.</summary>
    private (DayAsked Asked, int Turn)? _dayBefore;

    /// <summary>The part of this sentence only a model can answer; it is asked by itself once the other parts are done.</summary>
    private string? _restAsked;

    private static readonly Regex
        ItsWhen = new(@"几点|什么时候|啥时候|何时|哪一?天|几号|多久|多长时间|开始|结束|\b(?:when|what\s+(?:time|day|date)|which\s+day|how\s+long|starts?|begins?|ends?|finish(?:es)?)\b", Loose),
        // 「那下周三呢」, "and Friday?": a day and nothing else
        DayThen = new(@"^\s*(?:那么?|然后|还有|对了|哦|(?:ok(?:ay)?|so|then)[,\s]+)?[，,\s]*(?:(?:and|what\s+about|how\s+about)\s+(?:on\s+|for\s+)?)?(?<d>[^，,。？?\n]{2,24}?)\s*(?:呢|怎么样|如何|又怎么样)?\s*[？?]*\s*$", Loose),
        AsksOn = new(@"呢|怎么样|如何|[？?]\s*$|^\s*(?:那|and\b|what\s+about|how\s+about)", Loose),
        // 「小组会之前要交什么」, "do I have anything before the group meeting that day?"
        BeforeZh = new(@"^\s*(?<lead>(?:那么?|请问|对了|我|在|[，,\s])*)(?<x>[^，,。？?\n]{2,18}?)(?:开始)?(?:之前|以前|前)(?<rest>[^，,。\n]{1,30}?)[？?]*\s*$", Loose),
        BeforeEn = new(@"^\s*(?<head>[^,?\n]{4,60}?)\s+before\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?\n]{3,40}?)(?<same>\s+(?:on\s+)?that\s+(?:same\s+)?day)?\s*\??\s*$", Loose),
        HandsIn = new(@"交|到期|截止|做完|完成|写完|弄完|搞定|\b(?:due|hand(?:ed)?\s+in|submit(?:ted)?|finish(?:ed)?|deadlines?|done|complete[d]?)\b", Loose),
        // "how much is it worth?", 「占多少」 right after the exam was put down
        AsksOfIt = new(@"^\s*(?:(?:and|so|also|btw|by\s+the\s+way|oh|ok(?:ay)?)[,\s]+)*(?:how\s+much|how\s+many|what|which|how|where|does|is|will)\b[^?\n]{0,50}?\b(?<it>it|that)\b[^?\n]{0,40}\?*\s*$", Loose),
        AsksOfItZh = new(@"^\s*(?:那么?|对了|哦|话说)?[，,\s]*(?:它|这个|那个|这场|这次)?\s*(?<q>(?:在?(?:成绩|总分|总评)(?:里|中)?|总共|一共)?\s*(?:占(?:多少|几|比)|考(?:什么|哪些|哪几章|几章)|几分|多少分|怎么(?:考|评分|算分)|算多少分|范围是?什么)[^，,。\n]{0,10}?)[？?]*\s*$", Loose),
        AddsIt = new(@"^(?<lead>\s*(?:(?:ok(?:ay)?|so|then|and|well|please|great|right)[,\s]+)*add)\s+(?:it|that)\b(?=\s)", Loose),
        ForItZh = new(@"给(?:它|这个|那个)|(?<v>弄|做|写|搞|忙)(?:它|这个|那个)", Loose);

    /// <summary>"how many days until the final", 「我有什么课」, "any tests next week": counted and listed from the calendar. A model had made up a day for the exam (7B), and a list of classes from the course plan (3B, 12-26).</summary>
    private static readonly Regex OwnCount = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|hi|btw|well|then|um+|also|now)\W+)*(?:how\s+(?:many\s+(?:more\s+)?days\b(?!\s+late)[^?\n]{0,24}?|long\s+(?:(?:is\s+(?:it|there)|do\s+(?:i|we)\s+have|left|have\s+(?:i|we)\s+got)\s+)*)\b(?:until|till|til|before|to)\b|days\s+(?:left\s+)?(?:until|till|to)\b|(?:what|which)\s+(?:class(?:es)?|lectures?|lessons?)\s+(?:do|have)\s+(?:i|we)\b|(?:(?:do|have)\s+(?:i|we)\s+(?:have\s+|got\s+)?|are\s+there\s+)?any\s+(?:tests?|exams?|quiz(?:zes)?|class(?:es)?|lectures?)\s+(?:on|this|next|tomorrow|today|tonight)\b)"
        + @"|^(?:那么?|请问|所以|对了|[，,\s])*(?:我们?)?(?:离|距离?|到)[^，,。？?\n]{1,16}?(?:还)?(?:有|剩)(?:多少|几)天|还(?:有|剩)(?:下)?(?:多少|几)天|^(?:那么?|请问|[，,\s])*我们?(?:这学期|今天|明天|后天|这周|下周)?(?:都)?有(?:什么|哪些|啥)课(?!程)", Loose);

    /// <summary>
    /// The sentence is about something in the student's own calendar or tasks, though a course plan is there as well: its whole name with when it is ("The group meeting starts at 5, right?"), what
    /// somebody said of its date (「助教说实验报告可以晚交两天」), or 「那小组会呢」 after a question about the course.
    /// </summary>
    private async Task<bool> AboutOwnAsync(string message, CancellationToken ct)
    {
        if (message.Length > 120 || message.Contains('\n')) return false;
        if (DayAfterThat.IsMatch(message) && _dayBefore is (_, var told) && _turnNo - told <= 4) return true;
        if (CodeIn(message).Length == 0 && OwnCount.IsMatch(message)) return true;
        if (!AsksByForm(message) && Teller.IsMatch(message) && (ShiftSaid(message) is not null || SaysWhen(message) || StudyTurn.LateDays(message) is not null)) return true;
        // 「我明年一月有没有考试」: only the calendar has days; the plan's weeks made the 3B say yes to it
        if (CodeIn(message).Length == 0 && DayAsked.Read(message, FrameClock().Date) is { Days.Count: > 14 }) return true;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        if (names.Count == 0) return false;
        // a question about the course beside something of the calendar: taken apart, and each half answered (Several.cs)
        if (await PartsAsync(SelfCorrected(RelativeDates.SpelledOut(RelativeDates.FromNow(message, FrameClock()), FrameClock().Date), FrameClock().Date), ct).ConfigureAwait(false) is { } parts && parts.Any(p => p.Kind == Part.Question)) return true;
        if (ItsWhen.IsMatch(message) && (SaidWhole(message, names).Count > 0 || OtherTongue.Names(message, names))) return true;
        return _study is { } study && _turnNo - study.Turn <= 1 && AlsoThat.Match(message) is { Success: true } also && SaidWhole(also.Groups["n"].Value, names).Count > 0;
    }

    /// <summary>A question the course materials may answer, and none about the student's own days: nothing of their calendar is named in it, and no day.</summary>
    private async Task<bool> AsksCourseAsync(string text, CancellationToken ct) =>
        KnowledgeStore is not null && !IfItFits.IsMatch(text) && !(text.Any(SearchTerms.IsCjk) ? ClashZh : ClashEn).IsMatch(text) && !SaysWhen(text) && !SaysDay(text) && !DayAsked.SaysOwn(text) && DayAsked.Read(text, FrameClock().Date) is null && SaidWhole(text, await NamesThereAsync(ct).ConfigureAwait(false)).Count == 0;

    /// <summary>「那下周三呢」 with a question about a course in between: what had been asked of the day before. Null after a model's own talk, which it may go on about.</summary>
    private DayAsked? SameOfThatDay(string message)
    {
        if (CurrentFrame is { Waiting: not "none" } || !AsksOn.IsMatch(message) || DayThen.Match(message) is not { Success: true } m || !SaysDay(m.Groups["d"].Value)
            || ContentOf(IntentFrame.WithoutDatesAndTimes(m.Groups["d"].Value)).Length > 0) return null;
        var study = _study is { } s && _turnNo - s.Turn <= 1 ? s : null;
        if (study is null && _afterModel || study is not null && SaysWhen(study.Question)) return null;
        return _dayBefore is var (asked, turn) && _turnNo - turn <= 6 ? asked : new DayAsked([], null, false, string.Empty);
    }

    private static readonly Regex DayAfterThat = new(@"^\s*(?:那么?)?\s*(?:第二天|后一天|再后一天)\s*(?:呢|怎么样|有(?:什么|啥)(?:事|安排)?)?\s*[？?]*\s*$|^\s*(?:and\s+|what\s+about\s+|how\s+about\s+)*(?:the\s+)?(?:next\s+day|day\s+after(?:\s+that)?)\s*\??\s*$", Loose);

    /// <summary>「那第二天呢」 with a question about the course since the day was told.</summary>
    private string DayAfter(string message) =>
        _dayAsked is null && _study is { } study && _turnNo - study.Turn <= 1 && DayAfterThat.IsMatch(message) && _dayBefore is ({ Days: [.., var last] }, var turn) && _turnNo - turn <= 4 && last.AddDays(1) is var day
            ? message.Any(SearchTerms.IsCjk) ? $"{day.Month}月{day.Day}日有什么安排？" : $"what is on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}?" : message;

    /// <summary>"what is due before the group meeting?": before the day it is on; "that day": before its hour.</summary>
    private async Task<string> BeforeThatAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || !AsksByForm(message) && !message.TrimEnd().EndsWith('?') && !message.TrimEnd().EndsWith('？')) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? BeforeEn : BeforeZh).Match(message) is not { Success: true } m || m.Groups["x"].Value.Trim() is var x && (SaysWhen(x) || SaysDay(x))) return message;
        if ((await EntriesNamedAsync(x, ct).ConfigureAwait(false)).FirstOrDefault(b => SaidWhole(x, PlannerTools.Shown(b))) is not { } entry) return message;
        var day = DateTime.Parse(entry.Date, CultureInfo.InvariantCulture);
        var same = m.Groups["same"].Success || Regex.IsMatch(m.Groups["rest"].Value + m.Groups["lead"].Value, "那天|当天");
        var hands = HandsIn.IsMatch(message);
        var start = entry.Start is { Length: 5 } at ? at : null;
        if (english)
        {
            var on = day.ToString("d MMMM", CultureInfo.InvariantCulture);
            return !hands && start is not null ? $"{m.Groups["head"].Value} on {on} before {TimeOnly.Parse(start, CultureInfo.InvariantCulture).ToString("h:mmtt", CultureInfo.InvariantCulture).ToLowerInvariant()}?" : $"{m.Groups["head"].Value} by {on}?";
        }

        var rest = Regex.Replace(m.Groups["rest"].Value, "那天|当天", string.Empty);
        return !hands && (same || start is not null) ? $"{day.Month}月{day.Day}日{start}之前{rest}？" : $"{day.Month}月{day.Day}日前{rest}？";
    }

    /// <summary>"how much is it worth?" right after "the final is on 5 January at 9am": the same question with the name of that exam; null when nothing was put down just before.</summary>
    private string? OfTheLast(string message)
    {
        if (message.Length > 70 || message.Contains('\n') || SaysWhen(message)) return null;
        var (title, turn) = _lastAtOnce is { } moved && (_lastMade is not { } made || made.Turn < moved.Turn) ? (moved.Title, moved.Turn) : LastPut() is { } put ? (put.Title, _lastMade!.Value.Turn) : (string.Empty, 0);
        if (title.Length < 2 || _turnNo - turn > 2 || _study is { } study && study.Turn > turn) return null;
        if (message.Any(SearchTerms.IsCjk)) return AsksOfItZh.Match(message) is { Success: true } zh ? title + zh.Groups["q"].Value.Trim() + "？" : null;
        return AsksOfIt.Match(message) is { Success: true } en && en.Groups["it"] is var it ? string.Concat(message.AsSpan(0, it.Index), "the ", title, message.AsSpan(it.Index + it.Length)) : null;
    }

    /// <summary>"What is due this week?" (one thing), "put 2 hours for it on Saturday from 10am": time for that one thing.</summary>
    private string TimeForIt(string message, bool english)
    {
        if (RelativeDates.LongSaid(_typed ?? string.Empty) == 0 || !(english ? AddsIt : ForItZh).IsMatch(message)) return message;
        // "what is lecture 3 about?", then "put 2 hours for it on Saturday": to revise that lecture; "how much is it worth" had made "revise it worth" of it (12-25)
        var name = PlanSpoken() is { } planned && _listedTurn < _turnNo - 1 ? (english ? "revise for the " : "复习") + planned : _study is { } study && study.Turn == _turnNo - 1 && _listedTurn < study.Turn && (LectureSaid.Match(study.Question) is { Success: true } lecture ? lecture.Value : study.Subject) is { Length: > 1 } topic ? (english ? "revise " : "复习") + topic
            : _dayListed is [var line] && _turnNo - _listedTurn <= 2 ? NameInLine(line) : _duesListed is var (only, turn) && _turnNo - turn <= 2 ? only : LastPut()?.Title;
        if (name is not { Length: > 1 }) return english ? message : ForItZh.Replace(message, m => m.Groups["v"].Value, 1);   // 「给它」 is no name
        return english ? AddsIt.Replace(message, m => "add " + name) : ForItZh.Replace(message, m => m.Groups["v"].Value + name, 1);
    }

    private static readonly Regex
        ClashZh = new(@"^\s*(?:(?:那么?|现在|这下|呢|这样|这个|它|改了|改完|改成这样|新?时间|会不会|是不是|应该|还|也|就)\s*)*[，,\s]*(?:(?:跟|和|与|同)\s*(?<x>[^，,。？?\n]{2,20}?)\s*(?:的?时间)?)?(?:应该|还|就|也|都|不会|会不会|会|有没有|没有?|有|是不是|不)*\s*(?:冲突|撞(?:上|车|到)?|重叠|打架)\s*(?:了|的)?(?:吗|吧|么|不|没有?|呢)?\s*[？?]*\s*$", Loose),
        ClashEn = new(@"^\s*(?:(?:and|so|then|ok(?:ay)?|but|wait|oh|hey|hm+|um+|btw)[,\s]+)*(?:(?:does|will|would|did|do)\s+(?:it|that|this|they|those|the\s+new\s+(?:time|one))\s+(?:still\s+)?(?:clash|conflict|overlap|collide)|(?:is|are)\s+there\s+(?:an?\s+|any\s+)?(?:clash(?:es)?|conflicts?|overlaps?)|(?:it|that)\s+(?:does\s?n['’]?t|won['’]?t|will\s+not|does\s+not)\s+(?:clash|conflict|overlap)|(?:no|any)\s+(?:clash(?:es)?|conflicts?|overlaps?))"
            + @"(?:\s+with\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?\n]{3,40}?))?(?:\s*,?\s*(?:right|does\s+it|will\s+it|then|now|is\s+there))*\s*\??\s*$", Loose),
        IfItFits = new(@"^\s*(?:那|这样|到时候|我|时间|还)*\s*(?:来得及|来不来得及|来不及|赶得[上及]|赶不赶得[上及]|赶不上)\s*(?:了)?(?:吗|吧|么|嘛|不)?\s*[？?]*\s*$|^\s*(?:and\s+|so\s+)?(?:(?:will|can|could|would|do)\s+I\s+(?:still\s+)?(?:make\s+it|have\s+(?:enough\s+)?time(?:\s+for\s+(?:it|that))?)|is\s+there\s+(?:enough\s+)?time(?:\s+for\s+(?:it|that))?)(?:\s+(?:then|in\s+time))?\s*\??\s*$", Loose),
        AnyThing = new(@"^(?:别的|其他的?|其它的?|什么|啥|任何|别的(?:安排|事|日程)|其他(?:安排|事|日程)|anything(?:\s+else)?|something(?:\s+else)?|(?:any(?:thing)?\s+)?other\s+things?|other\s+(?:entries|plans|stuff))$", Loose);

    /// <summary>The question names what it may overlap with ("doesn't clash with badminton"), and does not ask about anything at all.</summary>
    private static bool ClashOf(string asks) => (asks.Any(SearchTerms.IsCjk) ? ClashZh : ClashEn).Match(asks) is { Success: true } m && m.Groups["x"].Value.Trim() is { Length: > 0 } name && !AnyThing.IsMatch(name);

    /// <summary>「小组会改到周五上午十点，跟羽毛球不冲突吧？」, "does it clash with badminton?" of what was just moved or put down. The question half was left out of the answer.</summary>
    private async Task<ChatReply?> ClashAskedAsync(string message, CancellationToken ct)
    {
        // 「明天下午四点我想去剪头发，来得及吗」 (12-25): whether there is time for it is whether something stands there then
        if (message.Length > 90 || (IfItFits.IsMatch(message) ? IfItFits : message.Any(SearchTerms.IsCjk) ? ClashZh : ClashEn).Match(message) is not { Success: true } m) return null;
        var put = LastPut();
        var (id, title, day, start, end) = _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 && (put is null || _lastMade!.Value.Turn < moved.Turn || moved.Turn == _turnNo) && Gate.Get(moved.Id)?.Changes is [var c, ..]
            ? (moved.Id, Field(c.Payload, "title"), Field(c.Payload, "date"), Field(c.Payload, "start"), Field(c.Payload, "end"))
            : put is { Start: { } from } ? (put.ProposalId, put.Title, put.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Clock(from) ?? string.Empty, Clock(put.End) ?? string.Empty) : (string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        if (start.Length != 5 || day.Length != 10) return null;
        var over = (string? s, string? e) => s is { Length: 5 } && string.CompareOrdinal(s, end.Length == 5 ? end : start) < 0 && string.CompareOrdinal(e is { Length: 5 } ? e : s, start) > 0;
        var said = m.Groups["x"].Value.Trim();
        var that = (await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).Where(b => over(b.Start, b.End) && !(b.Start == start && NamesTitle(title, b.Title))).ToList();
        _dayAsked = new DayAsked([DateTime.Parse(day, CultureInfo.InvariantCulture)], null, true, string.Empty);   // "what about 8pm?" behind it
        _dayBefore = (_dayAsked, _turnNo);
        string Line(ScheduleBlock b) => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b));
        if (said.Length > 0 && !AnyThing.IsMatch(said))
        {
            if (await EntriesNamedAsync(said, ct).ConfigureAwait(false) is not { Count: > 0 } named) return null;
            that = that.Where(b => named.Any(n => n.Id == b.Id)).ToList();
            if (that.Count == 0) return FrameReply(FrameMessages.T223(false, Line(named.FirstOrDefault(n => n.Date == day) ?? named[0])));
        }

        return FrameReply(that.Count > 0 ? FrameMessages.T223(true, string.Join(PromptLanguage.A("；", "; "), that.Select(Line)))
            : FrameMessages.T223(false, null, FrameMessages.When(DateTime.Parse(day, CultureInfo.InvariantCulture), start, end.Length == 5 ? end : null, false)));
    }

    /// <summary>A question that says nothing of the cards just put down: no name of one, no day, no hour, no word of adding, confirming or reminding.</summary>
    private static bool AsksOfElse(string message, IReadOnlyCollection<string> titles) =>
        message.Trim().Length > 4 && IsQuestionForm(message) && !IsChangeRequest(message) && !OfTheCard.IsMatch(message) && ImageEvents.TimeOf(message) is null && BareHourIn(message) is null
        && ShiftSaid(message) is null && ImageEvents.DatesIn(message, TurnClock.Today).Count == 0 && !titles.Any(t => NamesTitle(message, t));

    private static readonly Regex OfTheCard = new(@"确认|卡片|日历|日程|待办|任务|提醒|通知|[加放记写存排定改删消][了过进上到好]|好了|行了|可以了|弄好|搞定|撤销|刚才|刚刚|这[条个样次]|那[条个次]|冲突|撞"
        + @"|\b(?:it|that|this|them|those|added|saved|confirm\w*|calendar|card|task|entry|entries|done|set|undo|remind\w*|clash\w*)\b", Loose);

    private static readonly Regex LectureSaid = new(@"第\s*(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*(?:讲|章|课|单元)|\b(?:lecture|chapter|unit|topic|tutorial|lab)\s*\d{1,2}\b", Loose);

    /// <summary>The one thing that was due in the last list of tasks.</summary>
    private (string Name, int Turn)? _duesListed;

    /// <summary>The day in front of a line of several days ("Mon 28 Dec, 10:00–10:30 Dentist"): "Mon ," was left of it (12-28).</summary>
    private static readonly Regex DayOfLine = new(@"^\W*(?:(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun)\s+\d{1,2}\s+[A-Z][a-z]{2},?\s*|\d{1,2}月\d{1,2}[日号]\s*(?:周[一二三四五六日])?\s*)", RegexOptions.CultureInvariant);

    private static string NameInLine(string line) => Regex.Replace(IntentFrame.WithoutDatesAndTimes(DayOfLine.Replace(line, string.Empty)), @"^[\s\-–—•·:：]+|[\s\-–—•·:：]+$", string.Empty);

    /// <summary>「看牙衣」 for 看牙医: a name that is there, of three characters or more, typed with others of the same sound.</summary>
    private static string SameSoundNames(string message, IReadOnlyList<string> names)
    {
        if (message.Length > 80 || SaidWhole(message, names).Count > 0) return message;
        var words = names.Where(n => n.Length is >= 3 and <= 10 && n.All(SearchTerms.IsCjk)).Distinct().ToList();
        if (words.Count == 0) return message;
        var heard = new HomophoneFix(words, []).Fix(message);
        // 「小组回复我了吗」 is no 小组会: behind a name stands what is done with it, or nothing
        return heard.Changes is [var one] && Regex.IsMatch(message[(message.IndexOf(one.From, StringComparison.Ordinal) + one.From.Length)..], @"^(?:$|[\s的改挪换调推移延取删几什在是呢吗提要会能变？?，,。！!])") ? heard.Text : message;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-24: asked whether what was just moved or put down clashes with something.</summary>
    public static string T223(bool clash, string? lines, string? when = null) => clash ? PromptLanguage.A($"会撞上：{lines}。", $"It overlaps with {lines}.", $"Bertindih dengan {lines}.")
        : lines is null ? PromptLanguage.A($"不冲突，{when}没有别的安排。", $"No clash: nothing else is on {when}.", $"Tidak bertindih: tiada entri lain pada {when}.") : PromptLanguage.A($"不冲突：{lines}。", $"No clash: {lines}.", $"Tidak bertindih: {lines}.");
}
