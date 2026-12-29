using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, one long talk about everything (calendar, tasks, course plan, texts for others, the guide): "wait who teaches the database course", 「算了，不删了」, "the book is returned", "what about after the meeting?",
/// "can we move everything on Monday to Wednesday" and then "only the dentist", "put slides on my list for Sunday", "make it 3pm to 6pm", "push it to 2 January" of a task after a question about late work.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string MtWeekday = @"(?:mon|tues|wednes|thurs|fri|satur|sun)day";
    private const string MtDayZh = @"(?:今天|明天|后天|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|那天)";

    private static readonly Regex
        MtOneTogether = new("(?<=(?:下|这|本|上)个?(?:周|星期|礼拜))一共(?=有|是|多少|几)", RegexOptions.CultureInvariant),
        MtLookZh = new(@"^(?:(?:请|麻烦|劳驾|你|能不能|可不可以|可以|能)\s*(?:你|帮我|给我)?\s*)*(?:帮我|给我|替我)?(?:再)?(?:看|查|瞧|翻)(?:一下|一?看|一?查|下(?=下[周个星礼]))?(?:我的?)?(?=(?:今|明|后天|昨|这|本|下|上|周|星期|礼拜|\d|接下来|最近)[^，,。？?！!]{0,16}(?:(?:日程|安排|课表|行程|考试|任务|作业|截止|活动)|(?:有什么|有啥|有没有|几件|几节)[^，,。？?！!]{0,6}?)(?:吗|呢|吧|啊|多不多|满不满|表)?[。！!？?\s]*$)", RegexOptions.CultureInvariant),
        MtOnlyKindZh = new(@"^(?<d>(?:今天|明天|后天|这周|本周|下下?周|下?个?(?:星期|礼拜)|(?:这|本|下)个月|接下来|最近)[一二三四五六日天]?)的?(?<k>考试|任务|作业)[。！!\s]*$", RegexOptions.CultureInvariant),
        MtDropWord = new(@"^(?:取消|删(?:掉|除|了)?|撤掉|去掉)(?:那个|这个|我的)?", RegexOptions.CultureInvariant),
        MtDropZh = new(@"^(?:(?:请|麻烦|劳驾|你|能不能|可不可以|可以|能)\s*(?:你)?\s*)*(?:帮我|给我|替我)\s*(?=(?:取消|删(?:掉|除|了)?|撤掉|去掉)[^，,。；;：:！!？?\n]{2,20}[。！!\s]*$)", RegexOptions.CultureInvariant),
        MtTeacherEn = new(@"^\s*(?:(?:and|so|ok(?:ay)?|then|wait|hey)[,\s]+)*(?:what(?:['’]s|\s+is|\s+was)\s+)?(?:(?:the|my|our)\s+)?(?:name\s+of\s+(?:the|my|our)\s+(?:course\s+)?(?:lecturer|teacher|instructor|professor|prof)|(?:course\s+)?(?:lecturer|teacher|instructor|professor|prof)(?:['’]?s)?\s+name|(?:lecturer|teacher|instructor|professor|prof)\s+called)(?:\s+again)?(?:\s+(?<c>(?:of|for|in)\s+[^?.,!\n]{2,40}?))?(?:\s+again)?\s*\?*\s*$", Loose),
        MtTeacherZh = new(@"^(?:那么?|还有|请问|对了|[，,\s])*(?<c>[^，,。？?！!\n]{0,20}?)的?(?:任课|授课|主讲)?(?:老师|讲师)(?:的?(?:名字|姓名)(?:是|叫)?(?:什么|啥|谁)?|叫(?:什么|啥)(?:名字)?)(?:来着|呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "ok so what's left on Monday"
        MtOkSo = new(@"^\s*(?:ok(?:ay)?|alright|all\s+right|right|cool|great|got\s+it|fine)[,\s]+(?:so|then|and|but)[,\s]+(?=(?:who|what|when|where|which|how|why|is|are|do|does|did|can|could|will|would|should|am|was|were|any|anything)(?:['’]s)?\b)", Loose),
        // words that only call, in front of a question
        MtCallEn = new(@"^\s*(?:(?:wait|hang\s+on|hold\s+on|one\s+(?:sec|second|moment|more\s+thing|more\s+question)|btw|by\s+the\s+way|(?:quick|another|one|last)\s+question|also|sorry|oh|hmm+|umm+|uh+|er+m?)(?:\s+(?:a\s+)?(?:sec|second|minute|moment))?[,:.!…\s]+)+(?:(?:and|but|so)[,\s]+)*"
            + @"(?=(?:who(?:['’]?s|m|se)?|what(?:['’]?s)?|when(?:['’]?s)?|where(?:['’]?s)?|how(?:['’]?s)?|which|why|is|are|do|does|did|can|could|will|would|should|am|was|were)\b)", Loose),
        MtCallZh = new(@"^\s*(?:(?:等等|等一?下|等下|慢着|稍等(?:一下)?|对了|话说|说起来|哦对?|噢|诶|欸|还有个问题|顺便(?:再)?(?:问)?(?:一?下|一句|个问题)?|(?:我)?(?:再|还)?(?:想)?问(?:你)?(?:一?下|一句|个问题)(?=[，,：:\s]))[，,：:。！!\s]*)+"
            + @"(?!(?:我的?)?(?:老师|教授|导师|助教|组长|班长|同学|组员|大家|他|她|小[\u4e00-\u9fff]|[\u4e00-\u9fff]{1,2}(?:老师|教授|博士|同学)|(?:dr|prof|mr|ms|mrs|miss)\b))", Loose),
        MtKeeps = new(@"^\s*(?:(?:算了|那?|还是|先|嗯|好的?|不了|哦|ok(?:ay)?|no|nah|oh|actually|sorry|well|hmm+|then|just)[，,。.!\s]*)*(?:我)?(?:(?:先)?(?:不|别|不用)(?:删|取消|改|挪|换|动)(?:除|掉)?(?:它|了)*(?:吧|好了|就行)?(?:[，,]?(?:就这样|留着)(?:吧)?)?|(?:还是)?(?:留着|保留)(?:它|着)?(?:吧|好了|就行)?"
            + @"|(?:keep\s+(?:it|them|that)|don['’]?t\s+(?:delete|remove|cancel|change|move|touch)(?:\s+(?:it|them|that|anything))?|never\s*mind\s+(?:the\s+)?(?:delete|deletion|deleting(?:\s+it)?|change|changing(?:\s+it)?|that)|leave\s+(?:it|them|that)(?:\s+(?:as\s+(?:it|they)\s+(?:is|are)|there|alone|be|in))?|let['’]?s\s+(?:keep|leave)\s+(?:it|them|that))(?:\s+(?:then|for\s+now|please|as\s+is|after\s+all))*)\s*[。.！!\s]*$", Loose),
        MtDoneZh = new(@"^(?:(?:好的?|那|嗯|对了|哦|ok)[，,\s]*)*(?:我)?(?:把)?(?<x>[^，,。！？?\s]{1,8}?)(?:已经|都|也|刚(?:刚|才)?|今天|昨天)*(?<v>还|交|买|寄|拿|取|领|洗|签|填|付|缴|办|订|约|读|看|背|练|写|做|打印|报名|注册|预约|打扫|整理|复习)(?:完|好|掉|过)?(?:了|啦|咯)[。！!\s]*$", RegexOptions.CultureInvariant),
        MtForgotEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:(?:is|was)\s+there\s+)?(?:(?:anything|something|what)\s+(?:(?:that\s+)?(?:i|we)(?:['’]?ve|\s+have|\s+might\s+have|\s+may\s+have)?\s+)?|(?:did|have|am|do)\s+(?:i|we)\s+)(?:been\s+)?(?:forgot(?:ten)?|forget(?:ting)?|miss(?:ed|ing)?|overlook(?:ed|ing)?)(?:\s+(?:anything|something))?(?:\s+to\s+do)?"
            + @"(?<d>\s+(?:(?:for|on|in)\s+)?(?:today|tomorrow|(?:this|next)\s+(?:week(?:end)?|month)|" + MtWeekday + @"))?\s*[?.]*\s*$", Loose),
        MtForgotZh = new(@"^(?:那么?|帮我看看|看看|请问|[，,\s])*(?:我)?(?<d>(?:这|本|下)个?(?:周|星期|礼拜|月)末?|今天|明天|最近)?(?:我)?(?:有没有|是不是|是否|会不会|有什么|有啥|还有什么|还有啥)(?:还)?(?:有)?(?:什么|啥)?(?:事情?|东西|作业|任务)?(?:是)?(?:我)?(?:忘|漏|落下|忽略)(?:记|掉|了)*(?:做|交|写|看|弄)?的?了?(?:什么|啥|哪些)?(?:事情?|东西|作业|任务)?(?:没(?:有)?(?:做|交|写))?(?:吗|么|呢)?\s*[?？。]*$", RegexOptions.CultureInvariant),
        MtListEn = new(@"^\s*(?:(?:now|also|and|ok(?:ay)?|then|please|pls|can\s+you|could\s+you)[,\s]+)*(?:put|add|stick|write|note|jot)\s+(?<x>[^\n]{2,70}?)\s+(?:down\s+)?(?:on|to|onto|in|into)\s+(?:(?:my|the)\s+(?:to-?\s?dos?(?:\s+list)?|tasks?\s+list)|my\s+(?:tasks?|list(?:\s+of\s+tasks)?))(?:\s*,?\s*(?<lead>for|by|due(?:\s+(?:on|by))?|before|on|until)\s+(?<d>[^\n]{2,40}?))?\s*[.!?]*\s*$", Loose),
        MtListZh = new(@"^(?<x>[^\n]{3,40}?)[，,、；;\s]+(?:帮我|请)?(?:把(?:它|这个))?(?:记|加|放|写|列)(?:到|进|在|入)?(?:我的)?(?:任务|待办)(?:列表|清单|事项)?(?:里面?|中|上)?去?(?:吧|一下)?[。！!\s]*$", RegexOptions.CultureInvariant),
        MtNoThing = new(@"^(?:an?|the|one|this|that|it)?\s*(?:new\s+)?(?:task|reminder|entry|item|to-?do|it|this|that)?$|^(?:一?[个条项])?新?(?:任务|待办)(?:事项)?$", Loose),
        MtForgetsEn = new(@"^\s*(?:(?:oh|sorry|wait|ok(?:ay)?|hey|and|but|so)[,\s]+)*i\s+(?:(?:just|totally|completely|always|kind\s+of)\s+)?(?:forgot|forget|can['’]?t\s+remember|cannot\s+remember|do\s?n['’]?t\s+remember|can['’]?t\s+recall|(?:am|['’]m)\s+not\s+sure)\s+(?=(?:what\s+(?:time|day|date|room|week|place)|when|where|which\s+(?:day|room|week)|how\s+(?:long|much))\b)", Loose),
        MtTellAgainEn = new(@"^\s*(?:(?:oh|sorry|wait|ok(?:ay)?|hey|and|but|so|please|pls|(?:can|could|would)\s+you)[,\s]+)*remind\s+me\s+(?:once\s+)?(?:again\s+)?(?=(?:what|which|who|where|how)\b|when\s+(?:is|are|was)\b|when\s+(?:the|my|our)\b[^,.;]{2,40}\b(?:is|are|was)\s*[?.]*\s*$)", Loose),
        MtTellAgainZh = new(@"^(?:(?:那么?|请|帮我|麻烦你?|再|能不能|可以|你能|好的?)[，,\s]*)*提醒(?:一下)?我(?:一下)?[，,\s]*(?=(?![^，,。]*(?:问|查|确认|打听|告诉|看看|想想|记得|别忘|决定|选|挑|定下来|想清楚|想好|弄清|搞清|搞懂|弄懂|讨论|商量|研究|比较|记下|写下|列出))[^，,。]{0,20}?(?:什么|啥|几[点号天周月门个次节页章]|第几|哪|怎么|多少|是谁|多久)[^，,。]{0,8}[？?]?\s*$)", RegexOptions.CultureInvariant),
        // 「改成三点到五点就太长了」, "moving it to 5 is too late for me": what would be, and no order
        MtTooZh = new(@"^[^，,。；;！!？?\n]*(?:改|挪|换|推|调|移|放|定)(?:到|成|在|去)?[^，,。；;！!？?\n]{1,16}?(?:(?:太|有点|有些)(?:早|晚|久|长|短|赶|急|挤|累|紧)|来不及|赶不上|不行|不合适|不方便|会?撞上?|冲突)(?:了|吧|啊|的)*[。！!\s]*$", RegexOptions.CultureInvariant),
        MtTooEn = new(@"^(?:(?:but|no|hmm+|well|actually|nah|i\s+think)[,\s]+)*(?:(?:moving|making|pushing|changing|shifting|putting)\s+(?:it|(?:the|my|our)\s+[^,.;]{2,30}?)\s+(?:to|at|on)\s+)?[^,.;!?\n]{1,30}?\s*(?:\bis|\bwould\s+be|\bwill\s+be|['’]d\s+be|\bsounds|\bseems|\bfeels)\s+(?:(?:way|much|a\s+bit|a\s+little|just|probably)\s+)*too\s+(?:long|late|early|short|tight|soon|much)(?:\s+(?:for\s+(?:me|us)|though|i\s+think|lah|leh))*\s*[.!]*\s*$", Loose),
        MtMore = new(@"\b(?:another\s+)?(?<n>an?|one|two|three|four|five|six|seven|\d{1,2})\s+more\s+(?=(?:days?|weeks?|hours?|minutes?|mins?)\b)|\banother\s+(?<n>two|three|four|five|six|\d{1,2})\s+(?=(?:days|weeks|hours|minutes|mins)\b)|\banother\s+(?=(?:day|week|hour|half)\b)", Loose);

    private static readonly Regex MtSaidOrder = new(@"^\s*(?<q>(?:what|which)\s+(?:week|room|day|date|time)|what(?!\s+(?:week|room|day|date|time|kind|sort|topics?|pages?|chapters?)\b)|when|where|how\s+(?:much|long|many\s+\w+))\s+(?<x>(?:(?:the|my|our)\s+)?(?!(?:it|that|this|these|those|there|he|she|they|i|you|we|to|will|does|do)\b)[^,.?!\n]{2,40}?)\s+(?<v>is|are|covers?|starts?|ends?)(?<z>\s+(?:worth|due|on|about|again|for|in))*\s*[?.!]*\s*$", Loose);

    /// <summary>"what the final covers", "how much the final is worth": in the order of a question.</summary>
    private static string AsAsked(string said) => MtSaidOrder.Match(said) is not { Success: true } m ? said
        : m.Groups["v"].Value.ToLowerInvariant() is "is" or "are" ? $"{m.Groups["q"].Value} {m.Groups["v"].Value} {m.Groups["x"].Value}{string.Concat(m.Groups["z"].Captures.Select(c => c.Value))}?"
        : $"{m.Groups["q"].Value} does {m.Groups["x"].Value} {m.Groups["v"].Value.TrimEnd('s', 'S')}{string.Concat(m.Groups["z"].Captures.Select(c => c.Value))}?";

    /// <summary>The question behind a word that only calls ("wait", "hang on", 「等一下」, 「对了」); a correction ("wait, no, five") keeps it.</summary>
    private static string WithoutCall(string message)
    {
        if (message.Length > 160 || message.Contains('\n')) return message;
        if (MtForgetsEn.Match(message) is { Success: true } forgets) return AsAsked(message[forgets.Length..]);   // "I forgot what time the group meeting is"
        // "remind me what the final covers", 「提醒我期末考什么」: told once more, and nothing to put down; 「提醒我问老师考什么」 is a thing to do
        if ((message.Any(SearchTerms.IsCjk) ? MtTellAgainZh : MtTellAgainEn).Match(message) is { Success: true } again) return AsAsked(message[again.Length..]);
        // "ok later. what week is the midterm", 「好的，以后再说。期中是第几周」
        if ((message.Any(SearchTerms.IsCjk) ? MtFineZh : MtFineEn).Match(message) is { Success: true, Length: > 0 } fine && AsksByForm(message[fine.Length..])) message = message[fine.Length..];
        if (MtAgainEn.IsMatch(message)) message = MtAgainEn.Replace(message, "${q}");   // "how much is it worth again?" is asked once more
        if (MtTeacherEn.Match(message) is { Success: true } who) return $"who is the lecturer {who.Groups["c"].Value}".TrimEnd() + "?";   // "what is the name of the lecturer"
        if (!message.Any(SearchTerms.IsCjk)) return MtCallEn.Match(message) is { Success: true } en ? message[en.Length..] : MtOkSo.Match(message) is { Success: true } so ? message[so.Length..] : message;
        if (MtTeacherZh.Match(message) is { Success: true } whose) return $"{whose.Groups["c"].Value}老师是谁";
        message = MtOneTogether.Replace(message, "总共");   // 「下周一共有几件事」 is no question about 下周一
        // 「帮我看一下下周的日程」, 「帮我取消小组会」: what is asked for stands behind the polite words (12-25: no answer without a model)
        if (MtLookZh.Match(message) is { Success: true, Length: > 0 } polite) message = MtOnlyKindZh.Replace(message[polite.Length..], "${d}有什么${k}");
        return MtCallZh.Match(message) is { Success: true, Length: > 0 } zh && message[zh.Length..] is { Length: > 3 } rest && (AsksByForm(rest) || Regex.IsMatch(rest, "[谁几哪]|多少|什么|啥|怎么")) ? rest : message;
    }

    /// <summary>Said in the middle of a talk about something else; read before the older rules.</summary>
    private async Task<(ChatReply? Reply, string Message)> MixedAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 2 or > 120 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        var called0 = await NamesThereAsync(ct).ConfigureAwait(false);
        // "tukar mesyuarat kumpulan ke hari Rabu" with a "Group meeting" there. A new thing keeps the words it was given: "Tambah mesyuarat kumpulan hari Rabu depan" was put down as "group meeting" (12-29)
        if (_typedMalay is not null && !Regex.IsMatch(message, @"^\W*(?:please\s+|tolong\s+)?(?:add|schedule|note|book|tambah(?:kan)?|jadualkan|catat(?:kan)?|masukkan)\b", Loose)) message = LocalMalay.AsNamed(message, called0);
        if (SaidWhole(message, called0).ToList() is [var its0]) _lastNamed = (its0, _turnNo);
        message = StraightOrder(message, english);
        if (await TalkMoreAsync(message, english, called0, ct).ConfigureAwait(false) is { } next)   // 「哪件事最久」, "no, a day later", "and again on Monday"
        {
            if (next.Reply is not null) return next;
            message = next.Message;
        }

        if (await LongTalkAsync(message, english, called0, ct).ConfigureAwait(false) is { } further) return further;   // "ok 4pm" after "do I have time for a haircut on Monday?"
        message = SaidOfCard(message, english);   // "sorry 7 not 6", 「不是明天，是周日」, "don't add it"
        if (await RenameAsync(message, english, ct).ConfigureAwait(false) is { } renamed) return (renamed, message);   // "call it project meeting instead"
        if (await MixedMoreAsync(message, english, ct).ConfigureAwait(false) is { } more) return more;
        if (await MixedAsksAsync(message, english, ct).ConfigureAwait(false) is { } plainAsk) return plainAsk;
        if (await PlainlyAskedAsync(message, english, ct).ConfigureAwait(false) is { } plainly) return plainly;

        if ((english ? MtTooEn : MtTooZh).IsMatch(message) && !AsksByForm(message) && (SaysWhen(message) || BareHourIn(message) is not null || HourSaid.IsMatch((english ? "at " : string.Empty) + message))
            && (_lastNamed is var (spoken, now) && now == _turnNo ? await StandsNowAsync(spoken, null, _turnNo, ct).ConfigureAwait(false) : await FocusAsync(3, ct).ConfigureAwait(false)) is { } stays)
            return (Listed(message, FrameMessages.T258(stays.Line), [stays.Line]), message);

        // 「算了还是原来那天」, "the original day was fine": the change is taken back; a card that waits is put as it was
        if ((english ? MtOriginalEn : MtOriginalZh).IsMatch(message))
        {
            if (_lastRevised is { } card && _turnNo - card.Turn <= 3 && !(_lastAtOnce is { } done0 && done0.Turn > card.Turn))
            {
                if (AsksForOldTime(message)) return (null, message);   // 「改回去」 is known: the card is put as it was, and stays so
                if (ChangedLast() is { WasDay: { } was } old) return (null, english ? $"change it to {DayText(was, true)}{(old.WasStart is { } h ? " at " + Plainly(h, true) : string.Empty)}" : $"改到{DayText(was, false)}{(old.WasStart is { } z ? Plainly(z, false) : string.Empty)}");
            }
            else if (_changeAsk is { } asks && _turnNo - asks.Turn == 1) return (null, english ? "never mind" : "算了");   // "this is the closest one. Change it?" is open
            // "put it back to how it was" after two moves is where it stood at first
            else if (_lastAtOnce is { } once && _turnNo - once.Turn <= 3 && !AsksForOldTime(message)) return (null, AtFirst.IsMatch(message) ? english ? "put it back to how it was" : "改回原来的" : english ? "undo that last change" : "撤销刚才那次改动");
        }

        // "I have 3 things on Tuesday right?": what stands there is told; "so only one?" asks for the same day again
        if ((english ? MtCountEn : MtCountZh).Match(message) is { Success: true } count) return (null, english ? $"what do I have {(Regex.IsMatch(count.Groups["d"].Value, "day$", Loose) && !Regex.IsMatch(count.Groups["d"].Value, "^to", Loose) ? "on " : string.Empty)}{count.Groups["d"].Value}?" : count.Groups["d"].Value + "有什么安排");
        if (_listedDay is { } day0 && _turnNo - _listedTurn <= 1 && MtOnlyOne.IsMatch(message)) return (null, english ? $"what do I have on {DayText(day0, true)}?" : DayText(day0, false) + "有什么安排");

        // "is the final open book?", "how much is it worth?", and then "ok so how many days left": until that final
        if (LeftAlone.IsMatch(message.Trim()) && (_planExam is var (forIt, askedAt) && _turnNo - askedAt <= 3 && _listedTurn <= askedAt ? forIt : await FocusAsync(2, ct).ConfigureAwait(false) is null ? PlanSpoken() : null) is { } exam) return (null, english ? $"how many days until the {exam}?" : $"离{exam}还有几天");

        // "i cant make it to yoga", with yoga on two days: both stand as they were
        if ((english ? MtCannotEn : MtCannotZh).Match(message) is { Success: true } neither && _lastNamed is var (both, at2) && at2 == _turnNo && ContentOf(Regex.Replace(neither.Groups["x"].Value, Regex.Escape(both), " ", Loose)).Length < 2
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && string.Equals(PlannerTools.SplitPlace(a.Title).Title.Trim(), PlannerTools.SplitPlace(both).Title.Trim(), StringComparison.OrdinalIgnoreCase)).Select(a => a.Line).ToList() is { Count: > 1 and < 9 } stand)
            return (Listed(message, FrameMessages.T224(stand), stand), message);

        // "I can't make the group meeting", 「小组会我去不了」: it stands as it was, and what can be done with it is said
        if ((english ? MtCannotEn : MtCannotZh).Match(message) is { Success: true } cannot && _lastNamed is var (those, at0) && at0 == _turnNo
            && Regex.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(cannot.Groups["x"].Value, FrameClock().Date)), @"的|\bon\b|\bat\b", " ", Loose) is var cannotDo && ContentOf(Regex.Replace(cannotDo, Regex.Escape(those), " ", Loose)).Length < 2
            && await StandsNowAsync(those, ImageEvents.DatesIn(RelativeDates.SpelledOut(cannot.Groups["x"].Value, FrameClock().Date), FrameClock().Date) is [var itsDay] ? itsDay.Date : null, _turnNo, ct).ConfigureAwait(false) is { Card: null, Task: false } still)
        {
            _otherTime = (still, _turnNo);
            return (Listed(message, FrameMessages.T258(still.Line), [still.Line]), message);
        }

        if (english && _lastAtOnce is { } moved && _turnNo - moved.Turn <= 2 && MtAndToEn.Match(message) is { Success: true } andTo && (SaysWhen(message) || BareHourIn("at " + andTo.Groups["to"].Value[3..]) is not null || ShiftSaid("move it " + andTo.Groups["to"].Value) is not null))
            return (null, $"move {andTo.Groups["x"].Value.Trim()} {andTo.Groups["to"].Value.Trim()}");

        // 「算了，不删了」, "keep it": nothing was done, and nothing is. With a card waiting, or right after a change that was written, it means something else
        if (MtKeeps.IsMatch(message) && !(CurrentFrame is { } holds && PendingStaged(holds).Count > 0) && !(_lastAtOnce is { } done && _turnNo - done.Turn <= 1)) return (FrameReply(FrameMessages.T68()), message);

        if (!english && MtDoneZh.Match(message) is { Success: true } over && !NotDoneYet.IsMatch(message.Replace("交", string.Empty, StringComparison.Ordinal)))
        {
            // 「书还了」 of 「还图书馆的书」
            var (x, v) = (over.Groups["x"].Value.Where(char.IsLetterOrDigit).ToList(), over.Groups["v"].Value);
            var open = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
            if (open.Where(t => t.Title.Contains(v, StringComparison.Ordinal) && x.All(c => t.Title.Contains(c, StringComparison.OrdinalIgnoreCase))).ToList() is [var its]) return (StageDone([its]), message);
        }

        if ((english ? MtForgotEn : MtForgotZh).Match(message) is { Success: true } forgot)
            return (null, forgot.Groups["d"].Value.Trim() is { Length: > 0 } d && d != "最近" ? english ? $"what do I have {d}?" : d + "有什么安排" : english ? "what do I still have to do?" : "还有什么没做");

        if (english && MtListEn.Match(message) is { Success: true } onto && onto.Groups["x"].Value.Trim(' ', '"', '“', '”', '\'') is { Length: > 1 } what)
        {
            // "ok add it to my tasks for 5 March": the assignment the plan told of, or the thing told last
            if (MtNoThing.IsMatch(what)) what = Regex.IsMatch(what, "^(?:it|this|that)$", Loose) ? ThingOfPlan(true) ?? (await FocusAsync(2, ct).ConfigureAwait(false))?.Name ?? string.Empty : string.Empty;
            var (by, how) = (onto.Groups["d"].Value.Trim(), onto.Groups["lead"].Value.ToLowerInvariant());
            return (null, "add a task" + (what.Length > 0 ? ": " + what : string.Empty) + (by.Length == 0 ? string.Empty : how is "by" or "before" or "until" ? $", {how} {by}" : ", due " + by));
        }

        if (!english && MtListZh.Match(message) is { Success: true } into && !AsksByForm(message)) return (null, "加个任务：" + into.Groups["x"].Value.Trim());

        // "push it back by two more days"
        if (english && (ShiftWords.IsMatch(message) || ChangeAsked.IsMatch(message))) message = MtMore.Replace(message, m => m.Groups["n"].Success ? m.Groups["n"].Value + " " : "a ");
        if (await AndThatAsync(message, english, ct).ConfigureAwait(false) is { } that) return (that, message);
        return await OnlyThatAsync(message, english, ct).ConfigureAwait(false);
    }

    /// <summary>The entry that was named last by the student, also in a sentence a model answered ("can I skip the group meeting?"), and the task that was said to be done last.</summary>
    private (string Name, int Turn)? _lastNamed, _doneSpoken;

    /// <summary>The turn in which "add a task:" stood in front of a day, and the test or work a question named that no plan answers.</summary>
    private int _taskLead = -1;
    private (int Turn, PlanTable.Asked Asked, HashSet<long> Documents)? _planSoft;

    private static readonly Regex
        MtFineEn = new(@"^\s*(?:(?:ok(?:ay)?|k|fine|sure|alright|all\s+right|cool|great|nice|good|got\s+it|i\s+see|noted|perfect|yay|lol|haha|hmm+|oh|ah|right|(?:ok(?:ay)?\s+)?(?:maybe\s+)?later|(?:i(?:['’]ll|\s+will)\s+)?do\s+(?:it|that)\s+later|thanks?|thank\s+you|thx|ty|tq)(?:\s+(?:then|lah|ok(?:ay)?|so\s+much|a\s+lot))?\s*[.!…]+\s*)+", Loose),
        MtFineZh = new(@"^\s*(?:(?:好的?吧?|行吧?|可以|嗯+|哦+|知道了|明白了?|收到|(?:那)?(?:以后|等会儿?|待会儿?|回头|晚点)再(?:说|弄|搞)吧?|先不管(?:它|了)*|谢谢|多谢|不错|原来如此|哈+)(?:啦|啊|呀|哈)?\s*[，,。！!…~]+\s*)+", RegexOptions.CultureInvariant),
        MtOriginalEn = new(@"^\s*(?:(?:hmm+|no|nah|actually|oh|wait|sorry|well|ok(?:ay)?|never\s*mind|nvm|on\s+second\s+thoughts?)[,.\s]+)*(?:(?:the\s+|its\s+)?(?:original|old|first|previous|earlier)\s+(?:day|date|time|one|plan|slot|timing|deadline)\s+(?:was|is)\s+(?:(?:just|actually|still|probably)\s+)*(?:fine|ok(?:ay)?|good|better|best|right|correct|great)|(?:(?:let['’]?s\s+)?(?:go|switch|change|move|put|set|keep|stick|leave)\s+)(?:it\s+|that\s+)?(?:back\s+)?(?:to|with|at|on)\s+(?:the\s+|its\s+)?(?:original|old|first|previous)(?:\s+(?:day|date|time|one|plan|slot))?"
            + @"|(?:(?:put|change|move|set|switch)\s+(?:it|that)\s+back|back)(?:\s+(?:to\s+)?(?:how|where|what|the\s+way)\s+it\s+was)?|keep\s+the\s+(?:original|old)(?:\s+(?:day|date|time|one))?)(?:\s+(?:then|please|after\s+all|instead))*\s*[.!]*\s*$", Loose),
        MtOriginalZh = new(@"^(?:(?:算了|不对|嗯+|哦|那|唉|诶|不|不了|好像|等等)[，,\s]*)*(?:(?:还是|就|不如)?(?:用|按|照|改回|回到|恢复|换回|是)?(?:原来|原先|原本|之前|本来|以前)的?(?:那(?:一)?[天个]|那个时间|时间|日期|日子|安排|样子)?(?:比较)?(?:吧|好了?|就行|就好|合适|好一点|更好)*|(?:还是)?(?:改|换|挪|移)回(?:去|来|原来的?(?:时间|日期)?)(?:吧|好了)?|(?:还原|恢复原样)(?:吧|一下)?)[。！!\s]*$", RegexOptions.CultureInvariant),
        // "I have 3 things on Tuesday right", and "so only one?"
        MtCountEn = new(@"^\s*(?:(?:so|and|wait|ok(?:ay)?|but)[,\s]+)*(?:i|we)(?:\s+(?:have|got)|['’]?ve(?:\s+got)?)\s+(?:(?:only|just)\s+)?(?:\d+|an?|one|two|three|four|five|no|nothing|something|a\s+few|some|several)(?:\s+(?:things?|entries|events?|meetings?|classes|stuff|plans?|appointments?))?\s+(?:on\s+|for\s+)?(?<d>today|tomorrow|(?:(?:this|next)\s+)?" + MtWeekday + @"|(?:this|next)\s+week)[,\s]*(?:right|correct|yeah|yes|or\s+not|is\s+it|isn['’]?t\s+it|no)\s*\?*\s*$", Loose),
        MtCountZh = new(@"^(?:那么?|所以|等等|[，,\s])*(?:我)?(?<d>" + MtDayZh + @"|(?:这|本|下)个?(?:周|星期|礼拜))(?:我)?(?:是|只|一共|总共)*有(?:[一两三四五六七八九\d]+|几)(?:个|件|场|节|条|项)?(?:事情?|安排|日程|课|会|活动)?[，,\s]*(?:对吧|对不对|是吧|是不是|没错吧|吗|吧)[？?。\s]*$", RegexOptions.CultureInvariant),
        MtOnlyOne = new(@"^\s*(?:(?:so|oh|ok(?:ay)?|wait|and)[,\s]+)*(?:only|just)\s+(?:one|two|three|1|2|3|that|this|those|the\s+one)(?:\s+(?:thing|entry|event|one))?s?\s*\?+\s*$|^(?:那么?|所以|就|才|只有?|[，,\s])*(?:一|两|三|1|2|3)(?:个|件|场|条)(?:事|安排)?(?:吗|啊|吧|而已)*[？?\s]*$", Loose),
        MtAgainEn = new(@"^(?<q>\s*(?:(?:wait|sorry|oh|so|and|ok(?:ay)?|hey|hmm+)[,\s]+)*(?:how|what|when|where|which|who)(?:['’]?s)?\b[^?!.\n]{4,80}?)\s+again\s*[?.!]*\s*$", Loose),
        MtCannotEn = new(@"^\s*(?:(?:oh|sorry|ok(?:ay)?|hmm+|btw|so|and|but|actually|well)[,\s]+)*(?:i|we)\s+(?:(?:think|guess)\s+(?:i|we)\s+)?(?:can(?:['’]?t|not|\s+not)|(?:wo\s?n['’]?t|will\s+not|might\s+not|may\s+not)\s+be\s+able\s+to|(?:(?:am|are|['’]m|['’]re)\s+)?(?:not\s+able|unable)\s+to)\s+(?:(?:come|go|make\s+it|get)\s+(?:to|for)|make|attend|join|do)\s+(?:(?:the|my|our|this|that)\s+)?(?<x>[^,.;?!\n]{2,40}?)(?:\s+(?:today|tomorrow|any\s?more|after\s+all|sorry|though|lah|leh))*\s*[.!]*\s*$", Loose),
        MtCannotZh = new(@"^(?:(?:那|不过|但是?|哎|唉|对了|哦|呃)[，,\s]*)*(?:(?<x>[^，,。？?！!\s]{2,12}?)[，,\s]*我?(?:可能|应该|恐怕|估计|大概)?(?:去|来|参加)不(?:了|成)|我(?:可能|应该|恐怕|估计|大概)?(?:(?:去|来|参加)不(?:了|成)|赶不(?:上|到)|来不及(?:去|参加))(?<x>[^，,。？?！!\s]{2,16}?))(?:了|啦|啊|哦)*[。！!\s]*$", RegexOptions.CultureInvariant),
        // "and the other one to 4", right after a change
        MtAndToEn = new(@"^\s*(?:and|then|also)\s+(?:then\s+|also\s+)?(?<x>(?:the|my|our)\s+[^,.;?!\n]{3,40}?)\s+(?<to>(?:to|by)\s+[^,.;?!\n]{1,30}?)\s*[.!]*\s*$", Loose);

    /// <summary>The test or the work that was spoken of last with a course plan, answered or not.</summary>
    private string? PlanSpoken()
    {
        var spoken = _planSoft is { } soft && !(_planTalk is { } talk && talk.Turn >= soft.Turn) ? soft : _planTalk;
        return spoken is { Asked.Thing: { Length: > 1 } thing } last && _turnNo - last.Turn <= 2 && PlanTable.IsKind(thing) ? thing : null;
    }

    private void ForgetMixed() => (_lastNamed, _doneSpoken, _allOf, _freeFrom, _renamed, _planExam, _deadlineTold, _longAsked, _lastSpoken) = (null, null, null, null, null, null, -9, null, null);

    private void ForgetTalk()
    {
        ForgetMixed();
        ForgetLongTalk();
        ForgetTalkMore();
        ForgetTalkRead();
    }

    private static readonly Regex
        MtAndEn = new(@"^\s*(?:(?:oh|ok(?:ay)?|so)[,\s]+)*(?:and(?:\s+also)?|also|plus)[,\s]+(?=\S)", Loose),
        MtAfterThatEn = new(@"^\s*(?:(?:and|oh|then|also|so|ok(?:ay)?)[,\s]+)*(?<x>(?!(?:what|how|when|where|who|which|is|are|do|does|did|can|could|will|would|am|remind)\b)[^,.?!\n]{3,50}?)\s+(?:(?<just>right|straight|immediately)\s+after(?:wards|\s+(?:that|it|this))?|after(?:wards|\s+(?:that|it|this)))\s*(?<h>(?:at|around|about|from)\s+[^,?!\n]{1,24}?)?\s*[.!]*\s*$", Loose),
        MtHourFirstEn = new(@"^\s*(?:(?:and|oh|then|also|so|ok(?:ay)?)[,\s]+)*(?<x>[^,.?!\n]{3,50}?)\s+(?<h>(?:at|around|about)\s+\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\b\.?)?)\s+after(?:wards|\s+(?:that|it|this))\s*[.!]*\s*$", Loose),
        MtAfterItZh = new(@"^(?:然后|那|就)?\s*(?:(?<v>打|上|开|吃|看|考|见|做)完(?<o>球|课|会|饭|电影|试)?|完了|结束|散会|下课|散场)(?:了)?(?:之后|以后|后)?[，,\s]*(?:我们?|咱们?|就|直接|马上|再|一起|还|要|想|得)*(?<rest>(?:去|来|吃|喝|看|打|写|做|复习|回|开|逛|买|取|跑|练|见|聚)[^，,。？?！!\n]{1,20}?)(?:吧|啊|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        MtDoesZh = new(@"[点半](?:钟)?(?:要|得|我|我们|就)*(?:去|打|上|开|吃|看|见|复习|写|交|练|跑|和|跟|游|做)[^，,。？?！!\n]{1,14}$", RegexOptions.CultureInvariant),
        MtUsual = new(@"每|平时|一般|通常|经常|总是|太|[了过]$|\b(?:usually|always|every|often|too|was|were)\b", Loose);

    /// <summary>"and dinner after that at 8", "dinner right after", 「打完去吃饭」: it begins when the thing told last is over, or at the hour said after it.</summary>
    private string BehindIt(string message, FocusThing it, bool english)
    {
        if (it.Task || it.Start is not { } start || it.Day < FrameClock().Date || message.Length > 80 || SaysDay(message) || LeadRequest.IsMatch(message)) return message;
        var over = it.End ?? start.AddHours(1);
        if (english)
        {
            if (MtHourFirstEn.Match(message) is { Success: true } hour) return $"after that, {hour.Groups["x"].Value.Trim()} {hour.Groups["h"].Value.Trim()}";
            if (MtAfterThatEn.Match(message) is not { Success: true } m) return message;
            if (m.Groups["h"].Success) return $"after that, {m.Groups["x"].Value.Trim()} {m.Groups["h"].Value.Trim()}";
            if (!m.Groups["just"].Success && !MtAndEn.IsMatch(message) && !ThenEn.IsMatch(message) || StatesOnly.IsMatch(m.Groups["x"].Value)) return message;
            _frame = null;
            return $"{m.Groups["x"].Value.Trim()} on {DayText(it.Day, true)} at {Plainly(over, true)}";
        }

        if (MtAfterItZh.Match(message) is not { Success: true } z || HourSaid.IsMatch(z.Groups["rest"].Value) || BareHourIn(z.Groups["rest"].Value) is not null) return message;
        var (v, o) = (z.Groups["v"].Value, z.Groups["o"].Value);
        if (v.Length > 0 && !it.Name.Contains(v, StringComparison.Ordinal) && !(o.Length > 0 && it.Name.Contains(o, StringComparison.Ordinal))
            && !Regex.IsMatch(it.Name, v switch { "打" => "球|游戏|牌|工", "上" => "课|班|实验|讲座|lab|class|lecture", "开" => "会|meeting", "吃" => "饭|餐|聚", "看" => "电影|展|医|病|剧", "考" => "考|试|测|期中|期末|exam|test|quiz", "见" => "导师|老师|面", _ => "实验" }, Loose)) return message;
        _frame = null;
        return DayText(it.Day, false) + Plainly(over, false) + z.Groups["rest"].Value;
    }

    /// <summary>"put gym at 5", 「五点去健身」: something to do and an hour, and the day is asked for. Read so without a model only.</summary>
    private bool PlansAnHour(string message) => message.Length <= 40 && !message.Contains('\n') && !SaysDay(message) && !AsksByForm(message) && !OnlyPast(message) && !MtUsual.IsMatch(message) && !LeadRequest.IsMatch(message)
        && (BareHourIn(message) is not null || HourSaid.IsMatch(message)) && (WorkNow.SaysPutDown(message) || MtDoesZh.IsMatch(message));

    /// <summary>The hour from which there was time, told in the turn before: "put gym at 5 then" is after it.</summary>
    private (TimeOnly From, int Turn)? _freeFrom;

    private static readonly Regex
        MtThenEn = new(@"^\s*(?:(?:and|so|ok(?:ay)?|then)[,\s]+)*(?:(?:what|how)\s+about\s+)?(?:the\s+|my\s+|that\s+)(?<x>[^?.!,\n]{3,40}?)(?:\s+then)?\s*\?*\s*$", Loose),
        MtThenZh = new(@"^(?:那么?|还有)?(?:我的)?(?<x>[^，,。？?！!\s]{2,12}?)呢\s*[？?]*$", RegexOptions.CultureInvariant),
        MtAsksWhat = new(@"怎么|如何|为什么|什么(?!时候)|谁|哪[里儿个些]|多少|^\s*(?:(?:and|so|ok(?:ay)?|but)[,\s]+)*(?:how|what|why|who|where|which)\b", Loose);

    /// <summary>A question about something else while the program waits for a day, an hour or a name: no answer to it (without a model it was asked the same again, 12-25).</summary>
    private bool AsksElse(string message) => message.Length > 6 && AsksByForm(message) && MtAsksWhat.IsMatch(message) && !SaysWhen(message) && !HourSaid.IsMatch(message) && BareHourIn(message) is null;

    /// <summary>「实验报告呢」, "and the lab report?" after the calendar or the tasks were told: the one thing that is called something like it.</summary>
    private async Task<ChatReply?> AndThatAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 50 || (english ? MtThenEn : MtThenZh).Match(message) is not { Success: true } m || m.Groups["x"].Value.Trim() is var x && (SaysDay(x) || SaysWhen(x))) return null;
        var told = Math.Max(Math.Max(_listedTurn, _tasksSpoken), Math.Max(_lastMade is var (_, put) ? put : -99, _lastAtOnce?.Turn ?? -99));
        if (_turnNo - told is < 1 or > 3 || _planTalk is { } plan && plan.Turn > told || LooselyCalled(x, await NamesThereAsync(ct).ConfigureAwait(false)) is not { } name) return null;
        return await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) is { } its ? Listed(message, FrameMessages.T88Line(its.Line), [its.Line]) : null;
    }

    // everything on a day ------------------------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>A whole day that was to be moved: from where, to where or how far.</summary>
    private (DateTime From, DateTime? To, string Far, int Turn)? _allOf;

    private static readonly Regex
        MtMayEn = new(@"^\s*(?:(?:please|can\s+(?:you|we|i)|could\s+(?:you|we|i)|shall\s+(?:we|i)|let['’]?s|i\s+(?:want|need|would\s+like|have)\s+to|i['’]?d\s+like\s+to|help\s+me(?:\s+to)?|just|maybe|ok(?:ay)?|so|then|and)[,\s]+)+", Loose),
        MtMayZh = new(@"^\s*(?:(?:能不能|可不可以|可以|能|请|麻烦你?|帮我|给我|我想|我要|那么?|就|干脆|要不)[，,\s]*)+", Loose),
        MtAllEn = new(@"^(?:move|push|shift|postpone|reschedule|bring|put)\s+(?:back\s+|forward\s+)?(?:everything|all(?:\s+of)?(?:\s+(?:my|the|our))?(?:\s+(?<d>(?:next\s+|this\s+)?" + MtWeekday + @")(?:['’]s)?)?(?:\s+(?:stuff|things?|events?|entries|plans?|appointments?|meetings?|classes|lessons))?|(?:my|the)\s+whole\s+(?:of\s+)?(?<d>" + MtWeekday + @"))"
            + @"(?:\s+(?:i\s+have|that(?:['’]?s|\s+is)|from|on|for|planned))*(?:\s+(?<d>(?:next\s+|this\s+)?" + MtWeekday + @"|today|tomorrow))?\s+(?<to>(?:to|till|until|by|back|forward|(?:a|one)\s+(?:day|week)|(?:an?|half\s+an|one|two|three|\d{1,3})\s+(?:hours?|minutes?|mins?|days?)\s+(?:later|earlier))\b.{0,40})$", Loose),
        MtAllZh = new(@"^(?:把|将)?\s*(?<d>[^，,。的]{1,8}?)\s*的?\s*(?:(?:所有|全部|一切)?的?(?:事情?|安排|日程|活动|行程|东西)\s*(?:能不能|可不可以|可以|能)?\s*(?:都|全部?|统统|通通|全都)?|(?:都|全部?|统统|通通|全都|所有的?))\s*(?:给我|帮我)?(?<to>(?:往[后前]|推|延后|顺延|改|挪|移|提前|换)[^，,。？?]{0,14}?)$", RegexOptions.CultureInvariant),
        MtOnlyEn = new(@"^\s*(?:(?:ok(?:ay)?|then|so|and|no|well|alright|fine|let['’]?s|maybe|please)[,\s]+)*(?:(?:only|just)\s+(?:(?:do|move|take|shift|push)\s+)?|(?:do|move|take|shift|push)\s+(?:only|just)\s+)(?:the\s+|my\s+)?(?<x>[^,.?!]{2,40}?)(?:\s+(?:then|please|first|only))*\s*[.!]*\s*$", Loose),
        MtOnlyZh = new(@"^(?:(?:那么?|就|好的?|行|嗯|算了|不|这样)[，,\s]*)*(?:只|就|先|单|光)(?:把)?(?:挪|改|移|推|换|动|弄)?(?<x>[^，,。？?！!]{2,14}?)(?:挪|改|移|推|换)?(?:过去)?(?:就(?:好|行|可以)了?|吧|好了|这一?个|先)*[。！!\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"can we just move everything on Monday to Wednesday", 「能不能把周一的都挪到周三」: with one entry on that day it is that one; of several the day is told, and entries are changed one at a time.</summary>
    private async Task<(ChatReply? Reply, string Message)> EverythingOfAsync(string message, CancellationToken ct)
    {
        if (message.Length > 90 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return (null, message);
        var (english, today) = (!message.Any(SearchTerms.IsCjk), FrameClock().Date);
        var said = TtAskTail.Replace((english ? MtMayEn : MtMayZh).Replace(message, string.Empty), string.Empty);
        if ((english ? MtAllEn : MtAllZh).Match(said) is not { Success: true } m || m.Groups["d"].Value.Trim() is not { Length: > 1 } d || !SaysDay(d) || ContentOf(IntentFrame.WithoutDatesAndTimes(d)).Length > 0
            || OneDay(d) is not { } from) return (null, message);
        var (to, far) = (m.Groups["to"].Value.Trim(), string.Empty);
        var day = OneDay(to);
        if (day is null && (ShiftSaid(to) ?? ShiftSaid("move it " + to)) is not null) far = to;
        if (day is null && far.Length == 0) return (null, message);   // "bring everything on Friday to the lab"
        _allOf = (from, day, far, _turnNo);
        var there = await OfDayAsync(from, ct).ConfigureAwait(false);
        if (there.Count == 1 && ToThere(there[0].Title, english) is { } order) return (null, order);
        if (await DayAskedAsync(english ? $"what do I have on {DayText(from, true)}?" : DayText(from, false) + "有什么安排", ct).ConfigureAwait(false) is not { } told) return (null, message);
        return (_dayListed is { Count: > 0 } lines ? told with { Answer = told.Answer + "\n" + FrameMessages.T229(NameInLine(lines[0])) } : told, message);

        DateTime? OneDay(string words) => ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, today), today), today).Select(x => x.Date.Date).Distinct().ToList() is [var one] ? one : null;
    }

    private async Task<List<(string Title, ScheduleBlock Block)>> OfDayAsync(DateTime day, CancellationToken ct)
    {
        var iso = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return [.. (await Schedule.ListRangeAsync(iso, iso, ct).ConfigureAwait(false)).OrderBy(b => b.Start, StringComparer.Ordinal).Select(b => (PlannerTools.SplitPlace(PlannerTools.Shown(b)).Title.Trim(), b))];
    }

    private string? ToThere(string title, bool english) => _allOf is not var (_, to, far, _) ? null
        : to is { } day ? english ? $"move the {title} to {DayText(day, true)}" : $"把{title}改到{DayText(day, false)}" : far.Length > 0 ? english ? $"move the {title} {far}" : $"把{title}{far}" : null;

    /// <summary>"only the dentist", 「那就只挪看牙医」 after a whole day was to be moved.</summary>
    private async Task<(ChatReply? Reply, string Message)> OnlyThatAsync(string message, bool english, CancellationToken ct)
    {
        if (_allOf is not var (from, _, _, turn) || _turnNo - turn is < 1 or > 3 || (english ? MtOnlyEn : MtOnlyZh).Match(message) is not { Success: true } m || m.Groups["x"].Value.Trim() is var x && SaysDay(x)) return (null, message);
        if ((await OfDayAsync(from, ct).ConfigureAwait(false)).Where(t => NamedIn(x, t.Title, strict: false) > 0).ToList() is [var its]) return (null, ToThere(its.Title, english) ?? message);
        // the one entry of that day went there already
        return _lastAtOnce is { } done && done.Turn >= turn && NamedIn(x, done.Title, strict: false) > 0 && await StandsNowAsync(done.Title, null, _turnNo, ct).ConfigureAwait(false) is { } stands
            ? (Listed(message, FrameMessages.T88Line(stands.Line), [stands.Line]), message) : (null, message);
    }

    // before and after an entry -------------------------------------------------------------------------------------------------------------------------------------------------------------

    private static readonly Regex
        MtAfterEn = new(@"^\s*(?:(?:so|and|ok(?:ay)?|hey|then|but)[,\s]+)*(?:(?:what|how)\s+about|(?:am|are|will)\s+(?:i|we)\s+(?:(?:be|still|also)\s+)*(?:free|available|busy)|(?:do|will)\s+(?:i|we)\s+(?:(?:still|also)\s+)*have\s+(?:(?:any|some)\s+)?(?:(?:free\s+)?time|anything(?:\s+else)?|something(?:\s+else)?|plans)(?:\s+(?:on|planned|free|left))?|(?:is|are)\s+there\s+(?:anything|something)(?:\s+else)?(?:\s+on)?)"
            + @"\s+(?:right\s+|straight\s+|just\s+)?(?<w>after|before)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^?!.,\n]{3,40}?)(?:\s+(?:on\s+)?(?<d>today|tomorrow|(?:this\s+|next\s+)?" + MtWeekday + @"|that\s+day|\d{1,2}(?:st|nd|rd|th)?\s+[a-z]{3,9}))?\s*[?.]*\s*$", Loose),
        MtAfterZh = new(@"^(?:那么?|所以|然后|请问|[，,\s])*(?:我)?(?:(?<d>" + MtDayZh + @")(?:我)?)?(?:(?:开完|上完|打完|看完|考完|见完|做完|吃完|结束)(?:了)?(?<x>[^，,。？?！!\s]{1,12}?)(?:了)?(?<w>之后|以后|过后|后)?|(?<x>[^，,。？?！!\s]{2,12}?)(?:开完|上完|打完|看完|考完|结束)?(?:了)?的?(?<w>之后|以后|过后|后|之前|以前|前))"
            + @"[，,\s]*(?:我)?(?:那天)?(?:还|就)?(?:(?:有没有|有|是不是|会不会)?(?:还)?(?:有)?(?:空|时间|别的(?:事情?|安排)?|其他的?(?:事情?|安排)?|事情?|安排|活动)(?:要做)?(?:吗|么|没有?|不|呢)?|有空没空|忙不忙|忙吗|呢|怎么样)\s*[？?。]*$", RegexOptions.CultureInvariant),
        MtAnyMeeting = new(@"^(?:会议?|课|活动|约会|考试|meeting|class|lecture|appointment|exam|event|session)$", Loose);

    /// <summary>"am I free after the group meeting?", 「开完会以后呢」: from the end of that entry to the next one of the same day. The program had looked at the one hour it ends (12-25).</summary>
    private async Task<ChatReply?> AroundItAsync(string message, CancellationToken ct)
    {
        if (message.Length > 80 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var (english, today) = (!message.Any(SearchTerms.IsCjk), FrameClock().Date);
        if ((english ? MtAfterEn : MtAfterZh).Match(message) is not { Success: true } m || m.Groups["x"].Value.Trim() is not { Length: > 0 } x || SaysDay(x) && ContentOf(IntentFrame.WithoutDatesAndTimes(x)).Length == 0 || HourSaid.IsMatch((english ? "at " : string.Empty) + x)) return null;
        var before = m.Groups["w"].Value.StartsWith("before", StringComparison.OrdinalIgnoreCase) || m.Groups["w"].Value.Contains('前');
        var spoken = _turnNo - _listedTurn <= 2 ? _listedDay ?? DaySpokenOf() : DaySpokenOf();
        var on = m.Groups["d"].Value is not { Length: > 0 } said ? (DateTime?)null : said is "那天" || said.StartsWith("that", StringComparison.OrdinalIgnoreCase) ? spoken : ImageEvents.DatesIn(RelativeDates.SpelledOut(said, today), today) is [var read] ? read.Date.Date : null;
        if (m.Groups["d"].Success && on is null) return null;
        var found = (await EntriesNamedAsync(x, ct).ConfigureAwait(false)).Where(b => on is null || b.Date == Iso(on.Value)).ToList();
        // 「开完会」, "after the meeting": the one of the day that is spoken of
        if (found.Count != 1 && (on ?? spoken) is { } day && (found.Count > 1 || MtAnyMeeting.IsMatch(x)))
            found = [.. (await OfDayAsync(day, ct).ConfigureAwait(false)).Where(t => t.Title.Contains(x, StringComparison.OrdinalIgnoreCase)).Select(t => t.Block)];
        // the only one there is that is called so
        if (found.Count == 0 && on is null && spoken is null && MtAnyMeeting.IsMatch(x) && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.Title.Contains(x, StringComparison.OrdinalIgnoreCase)).ToList() is [var alone])
            found = [.. (await OfDayAsync(alone.Day.Date, ct).ConfigureAwait(false)).Where(t => t.Title.Contains(x, StringComparison.OrdinalIgnoreCase)).Select(t => t.Block)];
        if (found is not [var it] || !TimeOnly.TryParse(it.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) return null;
        var its = DateTime.Parse(it.Date, CultureInfo.InvariantCulture);
        var end = TimeOnly.TryParse(it.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var till) && till > start ? till : start.Add(TimeSpan.FromHours(1));
        var others = (await OfDayAsync(its, ct).ConfigureAwait(false)).Where(t => t.Block.Id != it.Id && TimeOnly.TryParse(t.Block.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .Select(t => (t.Block, From: TimeOnly.Parse(t.Block.Start!, CultureInfo.InvariantCulture), To: TimeOnly.TryParse(t.Block.End, CultureInfo.InvariantCulture, DateTimeStyles.None, out var e) ? e : TimeOnly.Parse(t.Block.Start!, CultureInfo.InvariantCulture))).ToList();
        var there = before ? others.Where(o => o.From < start).ToList() : others.Where(o => o.To > end || o.From >= end).ToList();
        var lines = there.Select(o => $"{o.Block.Start}{(o.Block.End is { Length: > 0 } to ? "–" + to : string.Empty)} {PlannerTools.Told(o.Block)}").ToList();
        TimeOnly? edge = there.Count == 0 ? null : before ? there.Max(o => o.To) : there.Min(o => o.From);
        var answer = FrameMessages.T269(before, its, before ? start : end, edge, lines);
        if (CurrentFrame is { } idle) idle.Idle++;
        (_dayListed, _listedDay, _listedTurn) = ([.. there.Select(o => FrameMessages.DayLine(its, o.Block.Start, o.Block.End, PlannerTools.Told(o.Block)))], its, _turnNo);
        Remember(message, answer, true, unsent: true);
        if (!before) _freeFrom = (end, _turnNo);
        Log?.Invoke($"{(before ? "before" : "after")} {PlannerTools.Shown(it)}, read from the calendar");
        return FrameReply(answer);

        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    // orders about the thing told last ------------------------------------------------------------------------------------------------------------------------------------------------------

    private const string MtHourEn = @"(?:\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\b\.?)?|noon|midnight)";
    private const string MtHourZh = @"(?:(?:早上|上午|中午|下午|傍晚|晚上)\s*)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点:：](?:半|[一三]刻|钟|整|\d{1,2}分?)?";

    private static readonly Regex
        MtVerbs = new(@"\b(?:push|bring|postpone|delay|reschedule|extend|switch|take|forward)\b|推迟|提前|延后|延期|宽限", Loose),
        MtSpanEn = new(@"(?<![\d/])(?<a>" + MtHourEn + @")\s*(?:to|till|until|-|–|—)\s*(?<b>" + MtHourEn + @")(?![\d/])(?!\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?|people|pages?|percent|%|" + MtWeekday + @"|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose),
        MtSpanZh = new("(?<a>" + MtHourZh + @")\s*(?:到|至|[-–—~～])\s*(?<b>" + MtHourZh + ")", RegexOptions.CultureInvariant);

    /// <summary>"make it 3pm to 6pm", "actually 2 to 4", 「改成三点到五点」 of an entry: both hours go with its name. "make it 2 to 4pm" had set the start only, and the old length made it five (12-25).</summary>
    private string? SpanOfIt(string message, FocusThing it, bool english)
    {
        if (it.Task || it.Start is null || message.Length > 70 || AsksByForm(message) && !TtNicely.IsMatch(message) || FxNoMove.IsMatch(message)) return null;
        var core = TtAskTail.Replace(TtNicely.Replace(message, string.Empty), string.Empty);
        if ((english ? MtSpanEn : MtSpanZh).Match(core) is not { Success: true } span || !FxTurns.IsMatch(core)) return null;
        var today = FrameClock().Date;
        var rest = IntentFrame.WithMonth(RelativeDates.SpelledOut(core.Remove(span.Index, span.Length), today), today);
        var days = ImageEvents.DatesIn(rest, today).Select(d => WithDay(new PendingRevision(message, d.Date.Date, d.Text, null, null, false, null), it.Day).Date!.Value.Date).Distinct().ToList();
        if (days.Count > 1 || days is [var gone] && gone < today || HourSaid.IsMatch((english ? " at " : string.Empty) + rest)) return null;
        if ((english ? FxBesideEn : FxBesideZh).Replace(MtVerbs.Replace(HalfWords.Replace(IntentFrame.WithoutDatesAndTimes(FxStays.Replace(rest, " ")), " "), " "), " ").Any(char.IsLetterOrDigit)) return null;
        var hours = span.Value.Trim();
        // neither says which half of the day: the half the entry is in ("actually 2 to 4" of a meeting at one in the afternoon)
        if (!IntentFrame.SaysHalfOfDay(hours) && it.Start is { Hour: >= 12 } && FirstHour(span.Groups["a"].Value) is >= 1 and <= 7 && !Regex.IsMatch(hours, "noon|midnight", Loose)) hours = english ? hours + "pm" : "下午" + hours;
        var day = days.Count == 1 ? DayText(days[0], english) : string.Empty;
        return english ? $"move the {it.Name} to {(day.Length > 0 ? day + " at " : string.Empty)}{hours}" : $"把{it.Name}改到{day}{hours}";
    }

    private static int FirstHour(string hour) => Regex.Match(hour, @"\d{1,2}|[一二两三四五六七八九十]{1,3}") is { Success: true } m ? int.TryParse(m.Value, out var n) ? n : SpokenTimes.NumberIn(m.Value) ?? 0 : 0;

    /// <summary>"push it to 2 January", 「那改到1月2号」, "bring it forward by a day" of a task (12-25: after a question about late work nothing was changed).</summary>
    private string? TaskOfIt(string message, FocusThing it, bool english)
    {
        if (!it.Task || it.Card is not null || message.Length > 70 || FxNoMove.IsMatch(message) || !english && NotAChange.IsMatch(message) || MoveSpoken.Read(message).Kind != MoveSpoken.Kind.None) return null;
        var asks = AsksByForm(message);
        if (asks && !TtNicely.IsMatch(message)) return null;
        var core = Regex.Replace(TtAskTail.Replace(TtNicely.Replace(message, string.Empty), string.Empty), @"^(?:(?:那么?|就|再|好的?|行|嗯|ok(?:ay)?|then|so|and|please|pls|now|also)[，,\s]*)+(?=\S)", string.Empty, Loose);
        var (glue, today) = (english ? FxBesideEn : FxBesideZh, FrameClock().Date);
        string Whole(string order) => !asks ? english ? $"move the {it.Name} {order}" : $"把{it.Name}{order}" : english ? $"can you move the {it.Name} {order}?" : $"能把{it.Name}{order}吗";
        if (ShiftSaid(core) is not null && !SaysDay(core)) return glue.Replace(MtVerbs.Replace(ShiftWords.Replace(core, " "), " "), " ").Any(char.IsLetterOrDigit) ? null : Whole(ShiftOnly(core));
        if (!ChangeAsked.IsMatch(core) && !FxTurns.IsMatch(core)) return null;
        var plain = IntentFrame.WithMonth(RelativeDates.SpelledOut(core, today), today);
        // "push it to friday" of a task due on the Wednesday of next week: the Friday after it, and not today (12-25)
        if (ImageEvents.DatesIn(plain, today).Select(d => WithDay(new PendingRevision(message, d.Date.Date, d.Text, null, null, false, null), it.Day).Date!.Value.Date).Distinct().ToList() is not [var day] || day < today) return null;
        var hours = HourSaid.Matches(plain).Select(h => h.Value.Trim()).Distinct().ToList();
        if (hours.Count > 1 || glue.Replace(MtVerbs.Replace(HalfWords.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(plain), " "), " "), " "), " ").Any(char.IsLetterOrDigit)) return null;
        return Whole((english ? "to " : "改到") + DayText(day, english) + (hours.Count == 0 ? string.Empty : english ? " at " + hours[0] : hours[0]));
    }
}

public static partial class FrameMessages
{
    /// <summary>12-25: the time after an entry (or before it) on its day, up to the next one.</summary>
    public static string T269(bool before, DateTime day, TimeOnly at, TimeOnly? edge, IReadOnlyList<string> lines)
    {
        var list = string.Concat(lines.Select(l => "\n- " + l));
        string C(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (edge is not { } to)
            return before ? PromptLanguage.A($"{Day(day)} {C(at)} 之前，日历里没有别的安排，有空。", $"{Day(day)}: nothing else in your calendar before {C(at)}, so you are free.", $"{Day(day)}: tiada apa-apa lagi dalam kalendar anda sebelum {C(at)}, jadi anda lapang.")
                : PromptLanguage.A($"{Day(day)} {C(at)} 以后，日历里没有别的安排，有空。", $"{Day(day)}: nothing else in your calendar after {C(at)}, so you are free.", $"{Day(day)}: tiada apa-apa lagi dalam kalendar anda selepas {C(at)}, jadi anda lapang.");
        if (before)
            return to >= at ? PromptLanguage.A($"{Day(day)}，它之前紧挨着：{list}", $"{Day(day)}: right before it comes:{list}", $"{Day(day)}: sejurus sebelum itu:{list}")
                : PromptLanguage.A($"{Day(day)} {C(to)} 到 {C(at)} 有空，再往前是：{list}", $"{Day(day)}: you are free from {C(to)} to {C(at)}. Before that:{list}", $"{Day(day)}: anda lapang dari {C(to)} hingga {C(at)}. Sebelum itu:{list}");
        return to <= at ? PromptLanguage.A($"{Day(day)}，它之后紧接着：{list}", $"{Day(day)}: right after it comes:{list}", $"{Day(day)}: sejurus selepas itu:{list}")
            : PromptLanguage.A($"{Day(day)} {C(at)} 到 {C(to)} 有空，再往后是：{list}", $"{Day(day)}: you are free from {C(at)} to {C(to)}. After that:{list}", $"{Day(day)}: anda lapang dari {C(at)} hingga {C(to)}. Selepas itu:{list}");
    }
}
