using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Everyday sentences whose whole meaning stands in their own words, the last part (28 December, prefix Ev):
/// a gap that was offered and is taken, the way to a thing put down, days off, one hour for several evenings,
/// a week called by what is in it.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string EvLong = @"(?:\d+(?:\.\d+)?|half(?:\s+an?)?|an?|one|two|three|four|fifteen|twenty|thirty|forty(?:[\s-]?five)?|ninety)\s*-?\s*(?:min(?:ute)?s?|hours?|hrs?|h)\b";

    private static readonly Regex
        // "put exam leave from the 6th to the 8th", "im on leave from the 6th to the 8th"
        EvOffEn = new(@"^\W*(?:(?:pls|please|can\s+you|could\s+you|hey|ok|so|also|and)\W+)*(?:(?:put|add|note|mark|block|log|write)\s+(?:down\s+|in\s+)?|(?:i['’]?m|i\s+am|im|we['’]?re)\s+(?:on\s+)?)?(?:my\s+|an?\s+|the\s+)?(?<x>[a-z][\w'’ -]{2,34}?)\s+(?:from|between)\s+(?:the\s+)?(?=\w)", Loose),
        EvOffName = new(@"\b(?:leave|holidays?|break|vacation|hols|trip|camp|retreat|conference|festival|away|days?\s+off)$", Loose),
        EvBeforeForEn = new(@"\bbefore\s+(?:the\s+|my\s+|that\s+)?(?<x>[a-z][\w'’ ]{2,30}?)\s*[,;–-]\s*(?:(?:for|about|around|maybe|like|just|roughly)\s+)*" + EvLong + @"(?!\s+(?:before|ahead|earlier|early|later))|^(?!.*\b(?:remind|early|earlier|ahead)\b).*\b" + EvLong + @"\s+(?!before\b|ahead\b|earlier\b|later\b|early\b)[\w'’ ]{2,34}?\bbefore\s+(?:the\s+|my\s+)?(?<x>[a-z][\w'’ ]{2,30})\W*$", Loose),
        EvBeforeForZh = new("(?<x>[^，,。；;\\s]{1,12}?)(?:之|以)?前(?:面)?(?:我)?(?:还)?(?:想|要|得|先|去|可以|打算|再)[^，,。；;]{1,14}[，,]?\\s*(?:大概|大约|就|差不多)?(?:\\d+|[半一两二三四五六七八九十]+)(?:个)?(?:半)?(?:小时|钟头|分钟|刻钟|钟)(?!前|之前|以前)", Loose),
        EvStudies = new(@"\b(?:revis\w*|study\w*|read\w*|practi[cs]e|homework|past\s+papers?|cram\w*)\b|复习|背|刷题|做题|看书|预习", Loose),
        // "im working sunday 12 to 8": from noon on
        EvTwelveTo = new(@"\b(?:from\s+)?12(?::00)?(?:\s*noon)?\s*(?:to|-|–|till?|until)\s*(?<h>[1-9]|10|11)(?:[:.](?<m>[0-5]\d))?\b(?!\s*(?:[ap]\.?m\b|min|hours?|hrs?|[/:]))", Loose),
        EvNightly = new(@"\b(?:midnight|night|overnight|morning|am|a\.m)\b", Loose),
        EvRangeOf = new(@"\b(?:from\s+)?(?<a>5|10|15|20|25|five|ten|fifteen|twenty)\s+to\s+(?<b>1[0-2]|[1-9])(?::00)?(?<h>\s*[ap]\.?m\.?)?(?!\d|:\d)", Loose),
        EvEndsItEn = new(@"^Make\s+(?<x>.+?)(?:\s+on\s+[\w ,]+?)?\s+end\s+(?:at|by)\s+(?<h>[^.]+?(?:\.\d+)?[^.]*)\.?$", Loose),
        EvEndsItZh = new("^把(?<x>.+?)的?结束(?:时间)?(?:改到|改成|改为|定在|设在|设为)(?<h>.+?)。?$", Loose),
        EvGoesTo = new(@"\bto\s+(?!\d)(?<p>[a-z][a-z' ]{1,20}?)\s*\.?$", Loose),
        EvNoteSet = new(@"^(?:Set|Change|Update)\s+the\s+note\s+(?:of|on|for)\s+(?<x>.+?)\s+to\s+(?<n>[^.].+?)\.?$|^把?(?<x>.+?)的备注(?:改成|改为|换成)(?<n>.+?)。?$", Loose),
        EvNoNewTime = new(@"\b(?:no|not|don['’]?t\s+(?:know|have)\s+(?:the|a|when))\s+(?:a\s+)?(?:new\s+|other\s+)?(?:time|date|day|slot)s?(?:\s+\w+){0,2}?\s+(?:yet|so\s+far|still)\b|\bnew\s+(?:time|date)\s+(?:is\s+)?(?:tbc|tba|tbd|not\s+(?:set|known|decided|fixed|out)\b)|新?(?:时间|日期|日子)(?:还|都)?(?:没有?|未)(?:定|出|说|通知|确定)|(?:还|都)没(?:说|定|通知)(?:什么时候|哪天|几点|新时间|时间)", Loose),
        // a gap that was offered, and taken
        EvGapTold = new(@"(?<d>\b(?:Mon|Tue|Wed|Thu|Fri|Sat|Sun)\s\d{1,2}\s[A-Z][a-z]{2}|\d{1,2}月\d{1,2}日)(?<g>[^\n]*?)(?:for example|比如)\s*(?<a>\d{2}:\d{2})–(?<b>\d{2}:\d{2})", RegexOptions.CultureInvariant),
        EvGapOne = new(@"(?<a>\d{2}:\d{2})–(?<b>\d{2}:\d{2})", RegexOptions.CultureInvariant),
        EvFitsEn = new(@"\b(?:fit|squeeze|get|do|have|put|find|room\s+for|space\s+for|time\s+for)\s+(?:in\s+)?(?:an?\s+|my\s+|some\s+)?(?:" + EvLong + @"\s*(?:long\s+|of\s+)?)?(?<x>[a-z][\w'’ -]{2,30}?)(?:\s+(?:block|session|slot))?(?:\s+in)?(?:\s+(?:on|tomorrow|tmr|tmrw|today|tonight|this|next|before|after)\b|\s*[?.]|$)", Loose),
        EvFitsZh = new("(?:塞|放|安排|排|挤|腾|抽|留)(?:得|不)?(?:下|进|出来?|出|开)?(?:一?个?)?(?:\\d+|[半一两二三四五]+)(?:个)?(?:半)?(?:小时|钟头|分钟|个?钟)(?:的)?(?<x>[^，,。？?吗呢的\\s]{2,10}?)(?:吗|么|呢|不)?[？?]?$", Loose),
        EvTakesGapEn = new(@"^\W*(?:(?:ok(?:ay)?|yeah|yes|yep|sure|great|cool|nice|alright|perfect|good|then|so|let['’]?s|do|make\s+it|i['’]?ll\s+take|take|go\s+(?:for|with)|put\s+it(?:\s+in)?|book|in|for|the|that|that['’]?s)\W+)*(?:(?<p>morning|afternoon|evening)|that\s+(?:one|time|slot|works)|the\s+(?:first|second)\s+(?:one|slot)|put\s+it\s+(?:in|there|down)|book\s+(?:it|that))(?:\W+(?:then|pls|please|works|is\s+(?:good|fine|ok|best)|it\s+is|slot|one))*\W*$", Loose),
        EvTakesGapZh = new("^(?:(?:好的?|行|可以|那|就|嗯|对|放在?|排在?|安排在?|定在?|选|在|是)[，,\\s]*)*(?:(?<p>早上|上午|下午|晚上)|(?:这|那)个?(?:时间|时段|段|点)|第一个|第二个|记上|放上去|放进去|定下来?)(?:吧|好了|可以|就行|就好|的|呗|了)*(?:[，,\\s]*(?:帮我|给我)?(?:记上|放上去|放进去|定下来?|加上|记一下)吧?)?[。！!]?$", Loose),
        EvNotThisEn = new(@"^\W*(?:(?:actually|oh|no|wait|ok)\W+)*not\s+(?:the\s+|any\s+)?(?<a>[a-z][\w' ]{2,20}?)\s*[,;–-]+\s*(?:but\s+|rather\s+|bring\s+)?(?<b>[a-z][\w' ]{2,40}?)(?:\s+instead)?[.!]?$", Loose),
        EvNoteTold = new(@"Written in the notes on the Today page: (?<x>[^:\n]{2,60}): (?<n>[^\n]{2,120})", RegexOptions.CultureInvariant),
        EvWhenElse = new(@"^\W*(?:(?:so|then|ok(?:ay)?|and|hmm+|well|right|but)\W+)*(?:when|what\s+(?:other\s+)?days?|which\s+(?:other\s+)?days?)\s+else\s+(?:can|could|would|should|might)\s+(?:i|we)\s+(?:go|do\s+(?:it|that)|come|make\s+it|meet|have\s+it|fit\s+it\s+in|reschedule(?:\s+it)?)\W*$|^(?:那|那么)?(?:我|我们)?(?:还|另外)(?:能|可以)(?:改|换)?(?:到)?(?:哪天|哪几天|什么时候|几号)(?:去|来|做|弄|约)?(?:呢|啊)?[？?]?$", Loose),
        // "whats on in the exam week", 「考试那一周都有什么」
        EvWeekOf = new(@"^\W*(?:(?:so|and|ok|hey)\W+)*(?:what['’]?s?|anything|what\s+(?:is|do\s+i\s+have|have\s+i\s+got)|do\s+i\s+have\s+anything)\b[\w'’ ]{0,24}?\b(?:in|during|for|on)\s+(?:the\s+|my\s+)?(?:week\s+of\s+(?:the\s+|my\s+)?(?<x>[a-z][\w ]{2,24}?)|(?!same|next|this|last|whole|first|second|other|coming|following)(?<x>[a-z][\w ]{2,24}?)\s+week)\s*\??$|^(?:那|那么)?(?<x>[^，,。？?\d下上这本每]{1,10}?)(?:的)?(?:那|当)(?:一)?(?:周|个?星期|个?礼拜)(?:我)?(?:都|还|里)*(?:有(?:些)?(?:什么|啥|哪些)|还有(?:什么|别的)|忙(?:不忙|吗)|是什么安排)[^，,。]{0,6}[？?]?$", Loose),
        EvToNextEn = new(@"^\W*(?:(?:so|and|ok|hey)\W+)*how\s+(?:long|much\s+time)\b[\w'’ ]{0,24}?\b(?:between|from|after)\s+(?:the\s+|my\s+)?(?<x>[a-z][\w ]{2,30}?)\s+(?:and|to|until|till?|before)\s+(?:the\s+|my\s+)?next\s+(?:thing|one|event|entry|appointment)\W*$", Loose),
        EvToNextZh = new("^(?:那|那么)?(?<v>[看考开上下吃做])?完?(?<x>[^，,。？?\\s]{1,10}?)(?:完|结束|以后|之后|后)?(?:到|和|跟|离)下一?(?:件|个|场|节|项)(?:事|安排|日程)?(?:之间|中间)?(?:还)?(?:隔|有|相隔|差)(?:了)?(?:多久|多长时间|多少时间|几个小时|几天)[？?]?$", Loose),
        EvThingOfDayEn = new(@"^Move\s+(?:the\s+)?(?:entry|event|thing|task|one|item|schedule|everything|all(?:\s+(?:entries|events|things))?)\s+(?:on|of|for)\s+(?<d>[\w ,]+?)(?<r>\s+to\s+.+)$", Loose),
        EvThingOfDayZh = new("^把(?<d>\\d{1,2}月\\d{1,2}[日号](?:\\s*周[一二三四五六日])?|周[一二三四五六日天]|[今明后]天)的?(?:(?:所有|全部)的?)?(?:日程|安排|事情?|任务|那(?:个|件|项|条)(?:事|日程|安排|任务)?)(?<r>(?:改到|挪到|推到|移到|调到|延到).+)$", Loose),
        EvNthDayZh = new("第[一二三四五六七1-7]天(?:的?那(?:个|次|晚|场|节|天)|的(?!时候)|(?!早|晚|上午|下午|中午|凌晨|再|后|前|就?要|有))", Loose),
        EvNthDayEn = new(@"\b(?:the\s+)?(?:first|second|third|fourth|last)\s+(?:day(?:['’]?s)?(?:\s+one)?\b|one(?=\s+(?:starts?|begins?|ends?|finishes)\b))|\bday\s+(?:one|two|three|four|five|[1-5])\b", Loose),
        EvTextsThem = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you)\s+)?(?:text|msg|message|whatsapp|dm|tell)\s+(?!me\b|us\b|it\b)(?<w>(?:my\s+|the\s+)?[\p{L}'’]+(?:\s+(?!i\b|im\b|ive\b|ill\b|we\b|that\b|the\b|my\b|our\b|he\b|she\b|they\b|to\b|at\b|on\b|about\b)[\p{L}'’]+)?)\s+(?:that\s+)?(?<q>(?:i|im|i['’]m|ive|i['’]ve|ill|i['’]ll|we|we['’]re|we['’]ll)\s+.{4,})$", Loose),
        EvOnlyVerb = new(@"^\W*(?:(?:and|ok(?:ay)?|so|then|actually|please|pls|can\s+you|could\s+you)\W+)*(?:move|shift|change|push|put|make|set|switch)?\s*$|^(?:那|然后|再|还有|请|帮我|把|[，,\s])*$", Loose),
        EvOnlyHour = new(@"^\s*(?:to|at|starts?\s+at|begins?\s+at)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?|o['’]?clock)?)(?:\s+(?:instead|please|pls|then))*\W*$|^\s*(?:就|也|还是)?(?:改(?:到|成|为)?|挪(?:到)?|换(?:到|成)?|推(?:到|迟到)|调(?:到|成)?|移到)(?<h>(?:早上|上午|中午|下午|晚上)?[\d一二三四五六七八九十两]{1,3}(?:[:：]\d{2}|点(?:半|[一三]刻|[\d一二三四五]{1,3}分?)?))(?:开始)?(?:吧|好了)?[。！!]*$", Loose),
        EvPutsRight = new("^(?:不是|不对)?[，,\\s]*(?<w>[\\u4e00-\\u9fff]{1,6}?)(?:写|做|负责|带|讲|买|管|拿|来)(?![了过完吗]).{1,16}$", Loose),
        EvOfTeacher = new(@"\b(?:lecturer|professor|prof|teacher|tutor|instructor)\b|老师|讲师|教授", Loose),
        EvHisNameEn = new(@"^\W*(?:(?:ok(?:ay)?|fine|well|then|so|and|hmm|but|at\s+least)\W+)*(?:what(?:['’]?s|\s+is)\s+)?(?:his|her|their|the)\s+name(?:\s+(?:at\s+least|then|again|please|pls|though))*\W*$", Loose),
        EvHisNameZh = new("^(?:那|好吧|嗯|行吧|起码|至少|[，,\\s])*(?:他|她|老师)?(?:的)?(?:名字|叫什么(?:名字)?|姓什么)(?:呢|总有吧|总该有吧|告诉我|是什么|是啥)?[？?。]*$", Loose),
        EvAgreedOn = new("^(?<a>我?(?:已经)?[跟和][^，,。：:]{1,10}(?:说|讲|约|商量|谈)(?:好|定|妥)了?)[：:](?<r>.{3,80})$", Loose),
        EvAsksThem = new("^(?:(?:帮我|你?去|麻烦你?|请|替我)\\s*)*(?:问(?:一?下|问)?)(?<w>(?!我|你|题|他|她|它)[^，,。？?\\s能可是有什几哪]{2,8}?)(?<q>(?:还)?(?:能不能|可不可以|能否|可否|是不是|有没有|什么时候|几点|多少).{2,30}?)(?:吗|呢)?[。？?！!]*$", Loose),
        EvKnowsEn = new(@"^\W*(?:(?:so|and|ok|hey)\W+)*(?:what\s+(?:do|can)\s+you\s+(?:know|tell\s+me)|tell\s+me(?:\s+(?:more|something|everything))?|what\s+(?:does|did)\s+the\s+plan\s+say|what\s+do\s+(?:i|we)\s+know)\s+about\s+(?:the\s+|my\s+|our\s+)?(?<x>final(?:\s+exam)?|mid-?\s?term(?:\s+test)?|quiz\s*\d|quizzes|assignment|project|late\s+work)\W*$", Loose),
        EvKnowsZh = new("^(?:(?:那|你|你们)[，,\\s]*)*(?:关于(?<x>期末(?:考试)?|期中(?:考试)?|小测[一二三\\d]?|作业|大作业|项目|迟交)(?:的事)?(?:你)?(?:都)?知道(?:些)?什么|(?<x>期末(?:考试)?|期中(?:考试)?|小测[一二三\\d]?|作业|大作业|项目)(?:的情况)?你(?:都)?知道(?:些)?什么)[？?]?$", Loose),
        EvTicks = new(@"^Mark\s+(?<x>.+?)\s+as\s+(?:done|finished|complete)\.?$|^(?<x>.+?)(?:做完|完成|交|弄完|搞定)了。?$", Loose),
        EvOnThingDay = new(@"\bon\s+(?:the\s+)?day\s+of\s+(?:the\s+|my\s+)?(?<x>[a-z][\w ]{2,24}?)(?=\s*(?:$|[,.;!]|\bat\b|\bfrom\b))|\bon\s+(?:the\s+|my\s+)?(?!same\b|next\b|last\b|first\b|other\b|second\b|third\b|whole\b|big\b|that\b|this\b|the\b|my\b|an?\b|any\b|every\b|new\s+year|christmas|boxing|valentine|merdeka|national|labou?r|mother|father|wrong|right|bus[yi])(?<x>[a-z][\w ]{2,20}?)\s+day\b", Loose),
        EvSetsUp = new(@"^\W*(?:(?:pls|please|can\s+you|could\s+you|hey|ok|so|also|and)\W+)*(?:wake|remind|add|put|book|call|ring|note|set|make|schedule|block|i\s+(?:need|have|want|wanna|must|gotta)|breakfast|lunch|dinner|alarm)\b", Loose),
        EvWayWalk = new(@"\b(?<w>walk|ride|drive|cycle|journey|commute)\b", Loose);

    /// <summary>One question asked for several days: what it is, on which days, for how long and in which part of the day.</summary>
    private (string Name, List<DateTime> Days, int Minutes, string Part, int Turn)? _evAlso;

    /// <summary>The sentence that was written out as a plain question about the calendar: its answer is the program's, and it is not looked at a second time.</summary>
    private int _evQuestion;

    /// <summary>The turn whose question was "what do you know about …": the plan's own line answers it.</summary>
    private int _evKnew;

    /// <summary>"wake me at 6.30 on the exam day", "a photo on the day of the exam": the day, called by what is on it.</summary>
    private async Task<string?> EvOnThingDayAsync(string s, bool zh, CancellationToken ct)
    {
        if (zh || !NwReader || s.Length > 120 || EvOnThingDay.Match(s) is not { Success: true } on || !EvSetsUp.IsMatch(s) && (AsksByForm(s) || !NtHasHour(s, FrameClock().Date) && BareHourIn(s) is null)) return null;
        var x = on.Groups["x"].Value.Trim();
        var its = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.At.Date.Date >= FrameClock().Date && a.At.Date.Year < 9999 && GwNames(x, a.Name)).Select(a => a.At.Date.Date).Distinct().ToList();
        return its is [var day] ? $"{s[..on.Index]}on {FtDate(day, false)}{s[(on.Index + on.Length)..]}" : null;
    }

    /// <summary>A sentence that takes up what was just asked or offered, written out in full.</summary>
    private string? EvHeadLast(string s, bool zh)
    {
        // "ok his name at least", behind an answer on the lecturer's office
        if (s.Length <= 40 && _talkSoFar is [.., { } last8] && _turnNo - last8.Turn <= 1 && EvOfTeacher.IsMatch(last8.Said + "\n" + last8.Answer) && (zh ? EvHisNameZh : EvHisNameEn).IsMatch(s)) return zh ? "这门课的老师叫什么名字？" : "what is the name of the lecturer?";
        // 「和小林说好了：周六一起吃饭」: it is agreed, and no message to write
        if (zh && EvAgreedOn.Match(s) is { Success: true } agreed9) return agreed9.Groups["a"].Value + "，" + agreed9.Groups["r"].Value.Trim();
        // 「第二天那个挪到九点半开始」, "day two at 9.30": of several cards of one name, the second one; "第二天" alone is the day after (12-28: the third one was moved)
        if (s.Length <= 60 && ((zh ? EvNthDayZh : EvNthDayEn).Match(s) is { Success: true } nth8 ? nth8 : (zh ? SeNthZh : SeNthEn).Match(s)) is { Success: true } nth9 && (zh ? SeNthZh : SeNthEn).Matches(s).Count < 2 && SeWhich(s) is { Said: true, Of: [var one9], Set.Count: > 1 } its9
            && its9.Set.Count(i => i.Day == one9.Day) == 1 && !one9.Title.Contains(nth9.Value.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var behind9 = Regex.Replace(s[(nth9.Index + nth9.Length)..], Regex.IsMatch(nth9.Value, @"\bof\s+(?:those|these|them|the)$", Loose) ? @"^\s+(?:two|three|four|five|[2-5])(?=\s|$)" : "^(?!)", string.Empty, Loose);
            // "move the first one to 8", "the third one at 8 instead": nothing but the hour, and that is the one nearest to what it was
            if (one9.Start is { } was8 && one9.End is { } till8 && till8 > was8 && EvOnlyVerb.IsMatch(s[..nth9.Index]) && EvOnlyHour.Match(behind9) is { Success: true } hour9 && EvHourOf(hour9.Groups["h"].Value, zh, was8) is { } new8 && new8 != was8 && new8.ToTimeSpan() + (till8 - was8) < TimeSpan.FromHours(24))
                return _ownHead = ArMove(one9.Title, one9.Day, one9.Day, new8, new8.Add(till8 - was8), zh);
            // "move the first one to 8", "make the second one 3 to 5": behind a date these are hours
            if (!zh) behind9 = Regex.Replace(Regex.Replace(Regex.Replace(behind9, @"^\s+to\s+(?<h>\d{1,2})(?=\s*(?:$|[,.!?]|instead\b|please\b))", " to ${h} o'clock", Loose), @"^\s+(?=\d{1,2}(?:[:.]\d\d)?\s*(?:am|pm)?\s*(?:to|till|until|-)\s*\d)", " from ", Loose), @"^\s+(?=\d)", " at ", Loose);
            return s[..nth9.Index] + (zh ? $"{FtDate(one9.Day, true)}的{one9.Title}" : $"{one9.Title} on {FtDate(one9.Day, false)}") + behind9;
        }

        // "what do you know about the final": what the plan writes of it
        if (s.Length <= 60 && KnowledgeStore is not null && (zh ? EvKnowsZh : EvKnowsEn).Match(s) is { Success: true } knows) { _evKnew = _turnNo + 1; return zh ? $"计划里有没有写{Regex.Replace(knows.Groups["x"].Value.Trim(), "^(期[末中])$", "$1考试")}？" : $"does the plan say anything about the {knows.Groups["x"].Value.Trim()}?"; }
        if (s.Length > 80 || s.Contains('\n') || _talkSoFar is not [.., { } last] || _turnNo - last.Turn > 1) return null;
        // "yeah the afternoon", 「就放下午吧」, behind "2 hours fit, for example 14:00–16:00"
        if (!s.Contains('?') && !s.Contains('？') && (zh ? EvTakesGapZh : EvTakesGapEn).Match(s) is { Success: true } takes && EvGapTold.Match(last.Answer) is { Success: true } gap && (zh ? EvFitsZh : EvFitsEn).Match(last.Said) is { Success: true } fits
            && AkDaysOf(gap.Groups["d"].Value) is [var onDay] && ArTime(gap.Groups["a"].Value) is { } from && ArTime(gap.Groups["b"].Value) is { } till)
        {
            var name = Regex.Replace(fits.Groups["x"].Value.Trim(), @"^(?:(?:an?|the|my|some)\s+)?(?:(?:hours?|min(?:ute)?s?)\s+of\s+)?|\s+(?:block|session|slot)$", string.Empty, Loose).Trim();
            var minutes = (int)(till.ToTimeSpan() - from.ToTimeSpan()).TotalMinutes;
            if (takes.Groups["p"].Success)
            {
                var (partFrom, partTill) = EvPart(takes.Groups["p"].Value);
                if (from < partFrom || till > partTill)
                {
                    TimeOnly? free = null;
                    foreach (Match g in EvGapOne.Matches(gap.Groups["g"].Value))
                    {
                        if (free is not null || ArTime(g.Groups["a"].Value) is not { } a || ArTime(g.Groups["b"].Value) is not { } b) continue;
                        var begins = a > partFrom ? a : partFrom;
                        var ends = b < partTill ? b : partTill;
                        if (ends > begins && (ends.ToTimeSpan() - begins.ToTimeSpan()).TotalMinutes >= minutes) free = begins;
                    }

                    if (free is not { } at) return null;
                    (from, till) = (at, at.AddMinutes(minutes));
                }
            }

            if (name.Length < 2 || Regex.IsMatch(name, @"^(?:it|that|this|them|everything|anything|something)$", Loose)) return null;
            FwHour(from, till);
            return _ownHead = zh ? $"加{name}，{FtDate(onDay.Date, true)}{from:HH\\:mm}到{till:HH\\:mm}" : $"Add {name} on {FtDate(onDay.Date, false)} from {from:HH\\:mm} to {till:HH\\:mm}";
        }

        // "not drinks, a salad", behind a note that was just written: the note says that instead
        if (!zh && EvNotThisEn.Match(s) is { Success: true } swaps && _talkSoFar.TakeLast(3).Reverse().Select(t => EvNoteTold.Match(t.Answer)).FirstOrDefault(m => m.Success) is { } note && note.Groups["n"].Value.IndexOf(swaps.Groups["a"].Value, StringComparison.OrdinalIgnoreCase) is >= 0 and var spot)
            return _ownHead = $"Add a note to {note.Groups["x"].Value.Trim()}: {note.Groups["n"].Value[..spot]}{swaps.Groups["b"].Value.Trim()}{note.Groups["n"].Value[(spot + swaps.Groups["a"].Length)..]}".TrimEnd();
        // "so when else could i go", 「那我还能哪天去」
        if (s.Length <= 48 && EvWhenElse.IsMatch(s))
        {
            _evQuestion = _turnNo + 1;
            return zh ? "哪几天有空" : "which days am i free";
        }

        return null;
    }

    /// <summary>The hour that is told when one question was asked for several days, or one of those days taken off again.</summary>
    private string? EvForAll(string s, bool zh)
    {
        if (_evAlso is not { } also || _turnNo - also.Turn > 2 || s.Length > 48 || s.Contains('?') || s.Contains('？')) return null;
        string One(DateTime day, string when) => zh ? $"加{also.Name}，{FtDate(day, true)}{when}" : $"Add {also.Name} on {FtDate(day, false)}{when}";
        var days = AkDaysOf(OneSpelling.Of(s)).Select(d => d.Date).Distinct().ToList();
        if (days is [var off] && also.Days.Contains(off) && Regex.IsMatch(s, @"\b(?:not|no|without|skip|drop|except|leave\s+out|cancel)\b|不要|不用|别|去掉|算了|除", Loose))
        {
            var rest = also.Days.Where(d => d != off).ToList();
            if (rest.Count == 0) return null;
            _evAlso = rest.Count > 1 ? also with { Days = rest, Turn = _turnNo + 1 } : null;
            _frame = null;
            return _ownHead = One(rest[0], zh ? $"{also.Part}，{also.Minutes}分钟" : $" in the {also.Part}, {also.Minutes} minutes long");
        }

        if (days.Count > 0) return null;
        var span = (TimeOnly?)null;
        var near = also.Part switch { "morning" or "早上" or "上午" => new TimeOnly(9, 0), "afternoon" or "下午" => new TimeOnly(15, 0), _ => new TimeOnly(20, 0) };
        var plain = OneSpelling.Of(s);
        TimeOnly? at = IntentFrame.AllTimes(plain) is [var one, ..] && TimeOnly.TryParse(one.Start, CultureInfo.InvariantCulture, out var exact) ? exact : EvBareAsked.Match(plain) is { Success: true } bare ? FbHourIn((zh ? string.Empty : "at ") + bare.Groups["h"].Value, near) : FbHourIn(plain, near);
        if (at is not { } from || from.ToTimeSpan() + TimeSpan.FromMinutes(also.Minutes) >= TimeSpan.FromHours(24)) return null;
        // 「都是八点到九点半」
        if (ArStretch(plain, near) is var (spanFrom, spanTill) && spanTill > spanFrom) (from, span) = (spanFrom, spanTill);
        var till = span ?? from.AddMinutes(also.Minutes);
        _evAlso = null;
        _frame = null;   // the question that was open is answered for all of them
        FwHour(from, till);
        return _ownHead = string.Join(" // ", also.Days.Select(d => One(d, zh ? $"{from:HH\\:mm}到{till:HH\\:mm}" : $" from {from:HH\\:mm} to {till:HH\\:mm}")));
    }

    /// <summary>"whats on in the exam week", 「考试那一周都有什么」: the week, called by what is in it.</summary>
    private async Task<string?> EvWeekOfAsync(string s, bool zh, CancellationToken ct)
    {
        // "how long between the dentist and the next thing", 「看完牙到下一件事隔多久」: the thing that comes next is looked up
        if (NwReader && s.Length <= 80 && (zh ? EvToNextZh : EvToNextEn).Match(s) is { Success: true } gap)
        {
            var called = gap.Groups["x"].Value.Trim();
            var entries = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.At.Date.Year < 9999 && a.At.Date.Date >= FrameClock().Date).OrderBy(a => a.At.Date.Date).ThenBy(a => a.At.Start, StringComparer.Ordinal).ToList();
            var first = entries.Where(a => GwNames(called, a.Name) || zh && gap.Groups["v"].Success && GwNames(gap.Groups["v"].Value + called, a.Name)).ToList();
            if (first is not [var from] || entries.SkipWhile(a => a != from).Skip(1).FirstOrDefault(a => !a.Name.Equals(from.Name, StringComparison.OrdinalIgnoreCase)) is not { } then) return null;
            _evQuestion = _turnNo + 1;
            return zh ? $"{from.Name}和{then.Name}中间隔多久？" : $"How long is it between {from.Name} and {then.Name}?";
        }

        if (!NwReader || s.Length > 60 || EvWeekOf.Match(s) is not { Success: true } week) return null;
        var x = week.Groups["x"].Value.Trim();
        var its = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.At.Date.Date >= FrameClock().Date && a.At.Date.Year < 9999 && GwNames(x, a.Name)).Select(a => a.At.Date.Date).Distinct().ToList();
        if (its is not [var day]) return null;
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        _evQuestion = _turnNo + 1;
        return zh ? $"{FtDate(monday, true)}到{FtDate(monday.AddDays(6), true)}有什么安排？" : $"what is on from {FtDate(monday, false)} to {FtDate(monday.AddDays(6), false)}?";
    }

    private Meaning? EvReadLast(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (words.Length > 200 || words.Contains('\n') || read.Kind is MeaningReader.Text) return null;
        // "text mum im staying in the library till 10", heard as a thing for the calendar: it says what the message is to say
        if (!zh && read.Kind is MeaningReader.Order or MeaningReader.Chat or MeaningReader.Know or MeaningReader.Outside && words.Length <= 160 && EvTextsThem.Match(words) is { Success: true } texts8)
        {
            NoteMeant("a message to write, with its words");
            return new Meaning(MeaningReader.Text, string.Empty, [$"Write a message to {texts8.Groups["w"].Value.Trim()}: {Regex.Replace(texts8.Groups["q"].Value.Trim().TrimEnd('.'), @"^im\b", "i'm", Loose)}."]);
        }

        // 「阿凯写三和四」, right behind a message that says 「阿凯写第三部分」: the message is put right, and nobody was told anything new
        if (zh && read.Kind is MeaningReader.Chat or MeaningReader.Know or MeaningReader.Order && words.Length <= 30 && (_wrote ?? _textBefore) is { Length: > 8 } mine8 && EvPutsRight.Match(words) is { Success: true } right8 && right8.Groups["w"].Value.Length > 1
            && mine8.Contains(right8.Groups["w"].Value, StringComparison.Ordinal) && !SaysDay(words) && !HourSaid.IsMatch(words) && !AsksByForm(words))
        {
            NoteMeant("the message of a moment ago is put right");
            return new Meaning(MeaningReader.Text, string.Empty, [$"改一下那条消息：{words.Trim().TrimEnd('。')}。"]);
        }

        // 「跟组里说分工：我写第一二部分，阿凯写第三部分」, heard as a note to the group meeting: who is told stands before the colon, and what they are told behind it
        if (WorkNow.Coloned(words) is { } coloned)
        {
            NoteMeant("somebody is told what stands behind the colon: a message");
            return new Meaning(MeaningReader.Text, string.Empty, [zh ? $"给{coloned.To}写条消息：{coloned.Text.TrimEnd('。')}。" : $"Write a message to {coloned.To}: {coloned.Text.TrimEnd('.')}."]);
        }

        // 「问图书馆能不能把书再续一周」: a message to write, as "ask the library if they can …" is
        if (zh && read.Kind is MeaningReader.Outside or MeaningReader.Ask && words.Length <= 60 && EvAsksThem.Match(words) is { Success: true } them && !known.Any(l => l.Name.EndsWith(them.Groups["w"].Value, StringComparison.OrdinalIgnoreCase)))
        {
            NoteMeant("to ask somebody: a message to write");
            return new Meaning(MeaningReader.Text, string.Empty, [$"给{them.Groups["w"].Value}写条消息：{them.Groups["q"].Value.Trim()}。"]);
        }

        var today = FrameClock().Date;
        var asks = AsksByForm(words);
        // "group meeting got pushed, no new time yet": nothing can be changed yet
        if (!asks && read.Kind is MeaningReader.Order or MeaningReader.Chat && EvNoNewTime.IsMatch(words) && !NtHasHour(words, today) && AkDaysOf(words).Count == 0)
        {
            var of = known.Where(l => l.Day is not null && GwNames(words, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList();
            if (of.Count == 1 && !read.Say.Any(x => VerbOf(x.Trim().TrimEnd(ArDots), zh) == "add")) { NoteMeant("no new time is known yet: nothing to change"); return new Meaning(MeaningReader.Chat, of[0].Name, []); }
        }

        // "put exam leave from the 6th to the 8th": a card for each of these days
        if (!zh && !asks && EvOffEn.Match(words) is { Success: true } off && EvOffName.IsMatch(off.Groups["x"].Value.Trim()) && !NtHasHour(words, today) && SeRangeEn.Match(words) is { Success: true } range && SeDayOf(range.Groups["b"].Value, today, null) is { } lastDay
            && (int.TryParse(range.Groups["a"].Value, out var dayNo) && dayNo >= 1 && dayNo < lastDay.Day ? new DateTime(lastDay.Year, lastDay.Month, dayNo) : SeDayOf(range.Groups["a"].Value, today, null)) is { } firstDay
            && (lastDay.Date - firstDay.Date).Days is >= 1 and < SeMost and var more1 && Enumerable.Range(0, more1 + 1).Select(i => firstDay.Date.AddDays(i)).ToList() is { } days)
        {
            foreach (var d in days) { FtCounted(d.Date); _seDays.Add(d.Date); }
            return ArSay(read, "all day, on each of these days", string.Empty, [.. days.Select(d => $"Add {off.Groups["x"].Value.Trim()} on {FtDate(d.Date, false)}, all day.")]);
        }

        if (read is not { Kind: MeaningReader.Order, Say.Count: > 0 }) return null;
        // "part 1 is handed in", of a task that only waits as a card: no other task is ticked for it
        if (read.Say is [{ } ticks] && EvTicks.Match(ticks.Trim()) is { Success: true } tick && known.Any(l => l.TaskCard && l.Name.Equals(tick.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) && !known.Any(l => l is { Due: true, TaskCard: false } && l.Name.Equals(tick.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) && known.Any(l => l is { Due: true, TaskCard: false } && tick.Groups["x"].Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))
        {
            NoteMeant("only a card of that name waits: nothing to tick");
            return new Meaning(MeaningReader.Chat, tick.Groups["x"].Value.Trim(), []);
        }

        var heard = read;
        // 「把12月30日的日程改到31号」, "Move the entry on 30 December to the 31st": the only thing there is on that day
        if (read.Say is [{ } moves3] && (zh ? EvThingOfDayZh : EvThingOfDayEn).Match(moves3.Trim()) is { Success: true } ofDay3 && AkDaysOf(ofDay3.Groups["d"].Value) is [var on3] && known.Where(l => l.Day?.Date == on3.Date).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } only3])
            read = read with { Lean = only3.Name, Say = [zh ? $"把{only3.Name}{ofDay3.Groups["r"].Value}" : $"Move {only3.Name}{ofDay3.Groups["r"].Value}"] };
        // "Set the note of X to …"
        if (read.Say.Any(x => EvNoteSet.IsMatch(x.Trim()))) read = read with { Say = [.. read.Say.Select(x => EvNoteSet.Replace(x.Trim(), m => zh ? $"{m.Groups["x"].Value.Trim()}的备注写{m.Groups["n"].Value.Trim()}。" : $"Add a note to {m.Groups["x"].Value.Trim()}: {m.Groups["n"].Value.Trim()}."))] };
        // "12 to 8": from noon on
        if (!zh && EvTwelveTo.IsMatch(words) && !EvNightly.IsMatch(words) && read.Say.Any(x => EvTwelveTo.IsMatch(x)))
        {
            read = read with { Say = [.. read.Say.Select(x => EvTwelveTo.Replace(x, m => $"from 12:00 to {int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) + 12}:{(m.Groups["m"].Success ? m.Groups["m"].Value : "00")}"))] };
            foreach (Match m in EvTwelveTo.Matches(words)) FwHour(new TimeOnly(12, 0), new TimeOnly(int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) + 12, m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0));
        }

        // "at ten to eight", heard as "from ten to eight"
        if (!zh && IntentFrame.AllTimes(RelativeDates.SpelledOut(words, today)) is [{ } clock1] && TimeOnly.TryParse(clock1.Start, CultureInfo.InvariantCulture, out var said1) && said1.Minute >= 35 && read.Say.Any(x => EvRangeOf.IsMatch(x)))
        {
            static int N(string w) => w.ToLowerInvariant() switch { "five" => 5, "ten" => 10, "fifteen" => 15, "twenty" => 20, _ => int.TryParse(w, out var n) ? n : 0 };
            read = read with { Say = [.. read.Say.Select(x => EvRangeOf.Replace(x, m => N(m.Groups["a"].Value) == 60 - said1.Minute && N(m.Groups["b"].Value) % 12 == (said1.Hour + 1) % 12 ? $"at {said1:HH\\:mm}" : m.Value))] };
            if (!ReferenceEquals(read, heard)) FwHour(said1);
        }

        // 「…早上六点半叫我」: getting up
        if (zh && read.Say.Any(x => Regex.IsMatch(x.Trim(), "^加(?:一?个)?叫我(?=[，,])")) && Regex.IsMatch(words, "早上|清晨|凌晨|早晨|上午|一早|[今明后]早")) read = read with { Say = [.. read.Say.Select(x => Regex.Replace(x.Trim(), "^加(?:一?个)?叫我(?=[，,])", "加起床"))] };
        // "bus at 6.10pm on monday to kl, reach 10", heard as a bus and its end
        if (read.Say is [{ } begins, { } ends] && VerbOf(begins.Trim().TrimEnd(ArDots), zh) == "add" && (zh ? EvEndsItZh : EvEndsItEn).Match(ends.Trim()) is { Success: true } over && NewName(begins.Trim().TrimEnd(ArDots), zh) is { Length: > 1 } ride
            && over.Groups["x"].Value.Trim() is { Length: > 1 } its && (ride.Contains(its, StringComparison.OrdinalIgnoreCase) || its.Contains(ride, StringComparison.OrdinalIgnoreCase)) && AkDaysOf(begins) is [var onIt, ..])
        {
            TimeOnly? At1(string one, TimeOnly near) => IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(one, today), today)) is [var hour1, ..] && TimeOnly.TryParse(hour1.Start, CultureInfo.InvariantCulture, out var t1) ? t1 : FbHourIn(one, near);
            if (At1(begins, new TimeOnly(18, 0)) is { } from1 && At1((zh ? string.Empty : "at ") + over.Groups["h"].Value.Trim(), from1.AddHours(1)) is { } till1 && till1 > from1)
            {
                if (!zh && EvGoesTo.Match(begins.Trim()) is { Success: true } to && !ride.Contains(to.Groups["p"].Value, StringComparison.OrdinalIgnoreCase)) ride += " to " + to.Groups["p"].Value.Trim();
                FwHour(from1, till1);
                FtCounted(onIt.Date);
                _seDays.Add(onIt.Date);
                return ArSay(read, "one thing, and when it is over", null, zh ? $"加{ride}，{FtDate(onIt.Date, true)}{from1:HH\\:mm}到{till1:HH\\:mm}。" : $"Add {ride} on {FtDate(onIt.Date, false)} from {from1:HH\\:mm} to {till1:HH\\:mm}.");
            }
        }

        // "i wanna go for a run before the dentist, 45 mins", 「看牙前想去跑个步，四十五分钟」: right before it, and for that long
        if (!asks && read.Say is [{ } ahead1] && VerbOf(ahead1.Trim().TrimEnd(ArDots), zh) == "add" && !NtHasHour(words, today) && !Regex.IsMatch(ahead1, @"\bright\s+(?:before|after)\b|紧接", Loose) && !ArRemindMe.IsMatch(words) && (zh ? EvBeforeForZh : EvBeforeForEn).Match(words) is { Success: true } before1
            && MinutesSaid(EvDigits(words)) is { TotalMinutes: >= 10 and <= 300 } long1 && NewName(ahead1.Trim().TrimEnd(ArDots), zh) is { Length: > 1 } what1 && !EvStudies.IsMatch(what1)
            && known.Where(l => l is { Due: false, TaskCard: false, Day: not null, Start: not null } && GwNames(before1.Groups["x"].Value.Trim(), l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList() is [{ Day: { } onDay1, Start: { } begins1 } goal1] && begins1.ToTimeSpan() > long1)
            return EvBehind(read, what1, onDay1.Date, TimeOnly.FromTimeSpan(begins1.ToTimeSpan() - long1), long1, zh);

        // "an hour of vocab on wed evening and one on thurs evening": the hour is asked once, for all of them
        if (!asks && read.Say.Count is > 1 and <= 7 && !NtHasHour(words, today) && BareHourIn(words) is null && Regex.Match(words, @"\b(?<p>morning|afternoon|evening)s?\b|(?<p>早上|上午|下午|晚上)", Loose) is { Success: true } part && read.Say.All(x => VerbOf(x.Trim().TrimEnd(ArDots), zh) == "add" && !SeAllDay.IsMatch(x))
            && read.Say.Select(x => NewName(x.Trim().TrimEnd(ArDots), zh)?.ToLowerInvariant()).Distinct().ToList() is [{ Length: > 1 }] && NewName(read.Say[0].Trim().TrimEnd(ArDots), zh) is { } same && read.Say.Select(x => AkDaysOf(x)).ToList() is { } each && each.All(d => d.Count == 1) && each.Select(d => d[0].Date).Distinct().Count() == read.Say.Count)
        {
            _evAlso = (same, [.. each.Select(d => d[0].Date).Order()], MinutesSaid(EvDigits(words)) is { TotalMinutes: >= 10 and <= 600 } many ? (int)many.TotalMinutes : 60, part.Groups["p"].Value.ToLowerInvariant(), _turnNo + 1);
            NoteMeant($"one hour is asked for {read.Say.Count} days");
            return read with { Say = [read.Say[0]] };
        }

        return ReferenceEquals(read, heard) ? null : read;
    }
}
