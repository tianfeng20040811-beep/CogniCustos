using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, from a fourth set of unseen conversations: 「小组会改到几点好呢」, then 「那就五点吧」 got 「好的，小组会改到五点吧。」 from the built-in model, and nothing was changed; 「我刚才改了什么」 got made-up words;
/// 「英语作文是31号前」 did not reach the card of that task.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private (string Title, int Turn)? _askedMove;

    private static readonly Regex
        ToWhatZh = new(@"^\s*(?:那么?|所以|你说|你觉得|帮我看看|[，,\s])*(?:把)?(?<x>[^，,。？?\n]{2,24}?)(?:应该|该|要|得|最好|可以|能)?(?:改|挪|移|换|推|调|推迟|提前|放)(?:到|在|成)?(?:几点|哪一?天|什么时候|啥时候|周几|星期几|几[号日]|哪个时间)(?:比较|会|更|才)?(?:好|合适|方便|行|可以)?(?:一?点|一?些)?[呢啊呀]?\s*[？?。]*\s*$", Loose),
        ToWhatEn = new(@"^\s*(?:(?:so|and|then|ok(?:ay)?|hey|hm+)[,\s]+)*(?:what\s+(?:time|day|date)|when|which\s+day)\s+(?:should|can|could|would|shall)\s+(?:i|we|you)\s+(?:move|push|shift|change|reschedule|postpone|put|make)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?\n]{2,40}?)(?:\s+(?:to|for|until))?\s*[?.]*\s*$", Loose),
        ItOrThat = new(@"^(?:它|这个|那个|it|that(?:\s+one)?|this(?:\s+one)?)$", Loose),
        JustThatZh = new(@"^\s*(?:(?:好[的吧啊]?|行|可以|嗯+)[，,。！!\s]+)?(?:那么?|就|改到|改成|挪到|定在|放在|还是|[，,\s])*(?<w>[^，,。；;？?\n]{1,16}?)(?:吧|好了|就行|就好|可以|行|了|啊|呀)*[。.！!\s]*$", Loose),
        JustThatEn = new(@"^\s*(?:(?:ok(?:ay)?|so|then|well|alright|fine|great)[,\s]+)*(?:let['’]?s\s+(?:make\s+it|say|do|go\s+(?:with|for))|make\s+it|how\s+about|say|maybe|to|at|on)?\s*(?:(?:to|at|on)\s+)?(?<w>[^,;?\n]{1,30}?)(?:\s+(?:then|please|is\s+(?:fine|good|ok(?:ay)?)|works))*\s*[.!?]*\s*$", Loose),
        JustDoneZh = new(@"^\s*(?:那么?|对了|等等|请问|诶|[，,\s])*(?:我|你)?(?:刚才|刚刚|方才|刚)(?:都|到底|究竟|帮我|给我|让你|叫你)*(?<v>改|挪|动|加|记|放|写|做|安排|说要)(?:动|进去|进|上|下)?(?:了|的是?|过)?(?:什么|啥|哪些|哪一?[个条件])(?:东西|事情?|安排|日程|内容)?(?:来着|了|呢|啊|呀)?\s*[？?。]*\s*$", Loose),
        JustDoneEn = new(@"^\s*(?:(?:wait|so|and|ok(?:ay)?|sorry|hey)[,\s]+)*what\s+(?:(?:did|have)\s+(?:i|you|we)\s+just|did\s+(?:i|you|we))\s+(?<v>changed?|moved?|add(?:ed)?|put|saved?|set|do(?:ne)?)(?:\s+(?:in|down|again|just\s+now|there))*\s*[?.]*\s*$", Loose),
        DueIsZh = new(@"^\s*(?:不对|不是|等等|哦|错了|[，,\s])*(?<x>[^，,。？?\n]{2,20}?)(?:的?(?:截止日期|截止时间|截止|ddl))?(?:应该|其实)?是(?<d>[^，,。？?\n]{2,12}?)(?:之前|以前|前)?(?:交|截止|到期)?(?:的|才对|哦|啊|了)*[。.！!\s]*$", Loose),
        DueIsEn = new(@"^\s*(?:(?:no|wait|actually|oh|sorry)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?<x>[^,?\n]{3,40}?)\s+is\s+(?:actually\s+|now\s+)?due\s+(?:on\s+|by\s+)?(?<d>[^,?\n]{3,24}?)(?:\s+(?:actually|instead|now))?[.!\s]*$", Loose);

    /// <summary>「小组会改到几点好呢」, "what time should I move the lab to?": how it stands, what else is on that day, and that the hour alone is enough now.</summary>
    private async Task<ChatReply?> ToWhatAsync(string message, CancellationToken ct)
    {
        if (message.Length > 80 || CurrentFrame is { Waiting: not "none" } || (message.Any(SearchTerms.IsCjk) ? ToWhatZh : ToWhatEn).Match(message) is not { Success: true } m) return null;
        var thing = m.Groups["x"].Value.Trim();
        var there = await NamesThereAsync(ct).ConfigureAwait(false);
        var names = ItOrThat.IsMatch(thing) ? _dayListed is [var only] && _turnNo - _listedTurn <= 2 ? SaidWhole(only, there) : _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 ? [moved.Title] : [] : SaidWhole(thing, there);
        if (names.Count != 1 || await EntriesNamedAsync(names.First(), ct).ConfigureAwait(false) is not { Count: > 0 } its) return null;
        var block = its[0];
        var day = DateTime.Parse(block.Date, CultureInfo.InvariantCulture);
        var beside = (await Schedule.ListRangeAsync(block.Date, block.Date, ct).ConfigureAwait(false)).Where(b => b.Id != block.Id).OrderBy(b => b.Start, StringComparer.Ordinal)
            .Select(b => FrameMessages.DayLine(null, b.Start, b.End, PlannerTools.Told(b))).Take(MostFound).ToList();
        var line = FrameMessages.DayLine(day, block.Start, block.End, PlannerTools.Told(block));
        var reply = Listed(message, FrameMessages.T236(line, beside), [line]);
        _toWhatAt = _turnNo;
        _askedMove = (names.First(), _turnNo);
        return reply;
    }

    /// <summary>「那就五点吧」, "let's make it 5pm" right after that: the entry goes there.</summary>
    private string AfterToWhat(string message)
    {
        if (_askedMove is not var (title, turn) || _turnNo - turn is < 1 or > 2 || message.Length > 50 || AsksByForm(message)) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? JustThatEn : JustThatZh).Match(message) is not { Success: true } m || m.Groups["w"].Value.Trim() is not { Length: > 0 } when) return message;
        if (!SaysWhen(when) && BareHourIn(when) is null && BareHourIn((english ? "to " : "到") + when) is null || ContentOf(Regex.Replace(IntentFrame.WithoutDatesAndTimes(when), HourWords, " ", Loose)).Length > 0) return message;
        _askedMove = null;
        return english ? $"move the {title} to {when}" : $"把{title}改到{when}";
    }

    // "can you add things to my calendar?", 「你能帮我加日程吗」 (12-25): both small models asked back what to add, and nothing more
    private static readonly Regex
        AbleZh = new(@"^\s*(?:(?:请问|那么?|所以|对了|你好)[，,\s]*)*(?:你|助手|它|这个(?:软件|程序|助手)?)?(?:现在)?(?:能不能|可不可以|会不会|能|可以|会)(?:帮我|帮忙|替我|直接|自己)*(?=[^，,。？?\n]*(?:日程|日历|行程))(?:(?:往|在|给)?我?的?(?:日历|日程表?)(?:里面?|上|中)?)?(?:直接)?"
            + @"(?:加|添加|新增|记|写|放|建|安排|管理|改)(?:个|一?些|点|下)?(?:日程|东西|事情?|安排|活动|行程)?(?:进|到|在)?(?:我?的?(?:日历|日程表?)(?:里面?|上|中)?)?(?:去|来)?(?:吗|么|嘛|不)?\s*[？?。]*\s*$", Loose),
        AbleEn = new(@"^\s*(?:(?:hi|hello|hey|so|and|ok(?:ay)?|btw)[,!\s]+)*(?:can|could|are|will|do|does|is)\s+(?:you|it|this(?:\s+(?:app|program|assistant))?|the\s+(?:app|program|assistant))\s+(?:also\s+|really\s+|actually\s+|able\s+to\s+|directly\s+|help\s+me\s+(?:to\s+)?)*(?:add|put|create|make|write|save|set\s+up|schedule|manage|edit|change)\s+"
            + @"(?:(?:new\s+)?(?:things?|stuff|events?|entries|appointments?)|something|an\s+(?:event|entry|appointment))\s+(?:to|in|into|on|for)\s+(?:my|the)\s+(?:calendar|schedule|timetable|planner|diary)(?:\s+for\s+me)?\s*\??\s*$"
            + @"|^\s*boleh(?:kah)?\s+(?:(?:awak|anda|kamu|tolong)\s+)*(?:tambah|masuk|letak|catat|simpan)(?:kan)?\s+(?:sesuatu|acara|perkara|jadual|entri)\s+(?:ke\s+dalam\s+|dalam\s+|ke\s+|di\s+)?kalendar(?:\s+saya)?\s*\??\s*$", Loose);

    /// <summary>Whether the assistant can put something into the calendar: yes, and how to say it.</summary>
    /// <summary>"last week I had yoga Monday 7pm and Thursday 6pm" (12-25): the 3B put both down for next week. Only told, nothing is asked for.</summary>
    internal static bool TellsOfPast(string message) => (message.Any(SearchTerms.IsCjk) ? PastZh : PastEn).IsMatch(message) && !WorkNow.SaysPutDown(message);

    private static readonly Regex
        PastZh = new(@"(?:昨[天晚]|前[天晚]|大前天|上周|上个?(?:星期|礼拜|月|学期)|去年)(?!的?[^，,。]{0,8}(?:一样|同样|照旧|再来|那样))", RegexOptions.CultureInvariant),
        PastEn = new(@"\b(?:yesterday|last\s+(?:week|month|night|year|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|\w+\s+(?:days?|weeks?|months?)\s+ago)\b.*\b(?:had|was|were|did|went|took|missed|got|came|finished)\b|\b(?:had|was|were|did|went|took|missed|got|came|finished)\b.*\b(?:yesterday|last\s+(?:week|month|night|year|semester|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|\w+\s+(?:days?|weeks?|months?)\s+ago)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private ChatReply? AbleAsked(string message)
    {
        // also while a question stands open, which stays (12-25: 「你能帮我加日程吗」 was taken for the day of the climb)
        // 「会不会自己往日历里乱加」 was told "yes, say what and when" (12-28)
        var itself = message.Length <= 60 && GuideLine.AsksItself.IsMatch(message.Trim())
            && (_meant is not { } heard9 || Regex.IsMatch(heard9.Typed, @"日历|任务|日程|自动|自己|乱|错|问|\b(?:calendar|schedule|tasks?|ask|itself|own|automatic\w*|auto)\b", Loose));   // 「那照片要放吗」, read as "are the pictures put into the calendar?" (2B, 12-28)
        if (message.Length > 80 || !itself && !(message.Any(SearchTerms.IsCjk) ? AbleZh : AbleEn).IsMatch(message)) return null;
        if (CurrentFrame is { } idle) idle.Idle++;
        var answer = itself ? FrameMessages.T443() : FrameMessages.T241();
        Remember(message, answer, true, unsent: true);
        return FrameReply(answer);
    }

    private const string HourWords = @"[零一二两三四五六七八九十\d]+\s*[点时](?:半|钟|整|[一二三四五六七八九十\d]+分?|[一三]刻)?|上午|下午|早上|晚上|中午|\b\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?\b";

    /// <summary>「我刚才改了什么」, "what did I just change?": the last change, or what was put down last; when there was none in this conversation, that is said.</summary>
    private async Task<ChatReply?> JustDoneAsync(string message, CancellationToken ct)
    {
        if (message.Length > 60 || CurrentFrame is { Waiting: not "none" } || (message.Any(SearchTerms.IsCjk) ? JustDoneZh : JustDoneEn).Match(message) is not { Success: true } m) return null;
        var verb = m.Groups["v"].Value.ToLowerInvariant();
        var (changing, any) = (verb is "改" or "挪" or "动" || verb.StartsWith("chang", StringComparison.Ordinal) || verb.StartsWith("mov", StringComparison.Ordinal), verb is "做" or "do" or "done");
        var made = _lastMade is var (items, turn) && items.Count > 0 ? turn : -1;
        if ((changing || any) && _lastAtOnce is { } last && (!any || last.Turn >= made)) return Listed(message, FrameMessages.T237(last.Title, last.Was, last.Now), [$"{last.Now} {last.Title}"]);
        if (changing || made < 0) return Listed(message, FrameMessages.T238(changing), []);
        return await LastMadeAsync(message.Any(SearchTerms.IsCjk) ? "刚才加的那个是什么时候" : "when is the one I just added", null, ct).ConfigureAwait(false);
    }

    /// <summary>「英语作文是31号前」, "the lab report is due on 31 December" of a task that is there with another last day: that day is changed, no second task is made.</summary>
    private async Task<string> DueIsAsync(string message, CancellationToken ct)
    {
        if (message.Length > 80) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        // design 63, A3: a question about the last day changes nothing; the day stands alone (「实验报告是下周一发成绩」 is about something else), and the task is named in full
        if (DueQuestion.IsMatch(message) || AsksByForm(message) || (english ? DueIsEn : DueIsZh).Match(message) is not { Success: true } m || !DayAlone(m.Groups["d"].Value)) return message;
        var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && NamedWhole(m.Groups["x"].Value, a.Title)).ToList();
        // with a question open about something else ("几点？"), the sentence that names a task in full is about the task (12-25, both small models)
        if (tasks.Select(t => t.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1 || CurrentFrame is { Waiting: not "none" } asked && NamedWhole(m.Groups["x"].Value, asked.Title)) return message;
        return english ? $"change {tasks[0].Title} to {m.Groups["d"].Value}" : $"把{tasks[0].Title}改到{m.Groups["d"].Value}";
    }

    private static readonly Regex DueQuestion = new(@"[?？]\s*$|(?:吗|么|呢|吧|对吧|是吧|对不对|是不是)\s*[?？。.!！]*\s*$|\b(?:right|correct|is\s+it|isn['’]?t\s+it|izzit|ah|ar|arh|meh|hor|huh|or\s+not|anot|kan)\s*[?!.]*\s*$", Loose),
        DueFirstEn = new(@"^\s*(?:(?:so|and|wait|hey|but)[,\s]+)*(?:is|are)\s+(?!it\b|that\b|there\b|what)", Loose),   // "is the report due on Wednesday" without a question mark
        DueDayZh = new(@"(?:(?:这|本|下下?)个?)?(?:周|星期|礼拜)[一二三四五六日天]|大?后天|[今明]天|\d{1,2}\s*月\s*\d{1,2}\s*[日号]?|\d{1,2}\s*[日号]", RegexOptions.CultureInvariant),
        DueBeforeZh = new(@"^\s*(?:那|所以|请问|我想问一?下|[，,\s])*(?<x>[^，,。？?\n]{2,20}?)(?:的?(?:截止日期|截止时间|截止|ddl))?(?<is>(?:应该|其实|是不是|是|在|要|得|就)*)$", Loose),
        DueAfterZh = new(@"^\s*(?:之前|以前|前)?(?:就|要|得)*(?<due>交|截止|到期)?(?:的|了)?\s*[，,]?\s*(?:吗|么|吧|对吧|是吧|对不对|对吗|是吗|是不是)?\s*[?？。.]*\s*$", Loose),
        DueAskEn = new(@"^\s*(?:(?:so|and|wait|hey)[,\s]+)*(?:is\s+)?(?:(?:the|my|our)\s+)?(?<x>[^,?\n]{3,40}?)\s+(?:is\s+)?due\s+(?:on\s+|by\s+)?(?<d>[^,?\n]{3,24}?)[\s,]*(?:right|correct|yes|is\s+it|isn['’]?t\s+it|izzit|ah|ar|arh|meh|hor|huh|or\s+not|anot|kan)?\s*[?!.]*\s*$", Loose);

    /// <summary>Only a day (with an hour), and nothing else in it.</summary>
    private bool DayAlone(string said) => (ImageEvents.DatesIn(said, FrameClock().Date) is { Count: 1 } || NamedDayIn(said) is not null)
        && ContentOf(DueDayZh.Replace(Regex.Replace(IntentFrame.WithoutDatesAndTimes(said), HourWords, " ", Loose), " ")).Length == 0;

    /// <summary>The whole name of it, or the whole name without its course code.</summary>
    private static bool NamedWhole(string said, string title)
    {
        // 「交英语作文」, "submit the lab report": handing it in is no part of the name
        static string Bare(string t) => Regex.Replace(Regex.Replace(Regex.Replace(t, @"(?<![A-Za-z])[A-Za-z]{2,4}\s?\d{3}[A-Za-z]?(?![A-Za-z0-9])", " ").Trim(),
            @"^(?:(?:提交|上交|交|完成|写|做|准备|赶)(?=\S{2})|(?:submit|hand\s+in|turn\s+in|finish|complete|do|write|prepare)\s+)?(?:(?:the|my|our|an?)\s+)?", string.Empty, Loose), @"[\s\p{P}\p{S}]+", string.Empty).ToLowerInvariant();
        return Bare(said) is { Length: > 1 } x && x == Bare(title);
    }

    /// <summary>「演讲稿是周五交吗」, "the lab report is due on Friday right": yes or no by the program, with the last day the task has (design 63, A3).</summary>
    private async Task<ChatReply?> DueAskedAsync(string message, CancellationToken ct)
    {
        // 「实验报告改到明天交吧」 is an order, 「改到周五了吧」 asks
        if (message.Length > 80 || !DueQuestion.IsMatch(message) && !DueFirstEn.IsMatch(message) || Regex.IsMatch(message, @"(?:改|挪|推|延|移|换|提前)(?:到|成|至)[^，,。？?\n]{1,16}(?<!了)吧[。！!\s]*$")) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        var (x, d) = (string.Empty, string.Empty);
        if (english && DueAskEn.Match(message) is { Success: true } en) (x, d) = (en.Groups["x"].Value, en.Groups["d"].Value);
        else if (!english && DueDayZh.Matches(message) is [var day] && DueBeforeZh.Match(message[..day.Index]) is { Success: true } before && DueAfterZh.Match(message[(day.Index + day.Length)..]) is { Success: true } after
            && (before.Groups["is"].Value.Contains('是') || after.Groups["due"].Success)) (x, d) = (before.Groups["x"].Value, day.Value);
        if (x.Length == 0 || !DayAlone(d) || CurrentFrame is { Waiting: not "none" } asked && NamedWhole(x, asked.Title)) return null;
        var today = FrameClock().Date;
        var on = ImageEvents.DatesIn(d, today) is [var said, ..] ? said.Date.Date : NamedDayIn(d)!.Value;
        var fits = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => (a.Title, a.Task, a.Line, a.Day, Fit: NamedIn(x, a.Title, strict: false))).Where(a => a.Fit > 0).ToList();
        // 「小组会是不是周三」 (window, 12-25): the entry is called just that, and the task 写小组项目大纲 only shares a word with it
        var entry = fits.Where(a => !a.Task).Select(a => a.Fit).DefaultIfEmpty(0).Max();
        var tasks = fits.Where(a => a.Task && a.Fit >= entry).ToList();
        if (tasks.Select(t => t.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1) return null;
        // 「演讲稿是周五交吗」 asked on a Friday, and it is due on the next one: yes, that Friday (12-25)
        return Listed(message, FrameMessages.T210Due(tasks[0].Day.Date == on || RelativeDates.IsWeekday(d.Trim()) && tasks[0].Day.DayOfWeek == on.DayOfWeek, tasks[0].Line), [tasks[0].Line]);
    }

    private DateTime? NamedDayIn(string said) => IntentFrame.DayOnly(said, FrameClock().Date) is { } day ? day.Date : null;
}
