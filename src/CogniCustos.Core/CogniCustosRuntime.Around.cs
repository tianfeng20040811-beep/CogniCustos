using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What is worked out around a thing from the student's own words (12-28): it starts earlier and "ends same as before"; everything of a day, or of an afternoon, goes to another day or on by half
/// an hour; the way there and the way back; "leave me 45 minutes between the nap and work"; a birthday or a last day AND the reminder of the day before; one thing cut into two. Two new writers
/// wrote sixty kinds of everyday sentences each. The bigger model heard most of these as one half of what was said, and the smaller one wrote four of them wrongly into the calendar
/// ("the way takes half an hour, keep it free": the dinner itself was moved).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>All that is in the calendar and the tasks, and the cards; looked up only for a sentence that speaks of more than it names.</summary>
    private IReadOnlyList<PaThing> _arThings = [];

    /// <summary>What the way that was put down last leads to: "and the way back too, same length".</summary>
    private (string Name, DateTime Day, TimeOnly Start, TimeOnly End, int Minutes, int Turn)? _arWay;

    /// <summary>The turn whose changes are only shown: the words name none of the things.</summary>
    private int _arShow;

    private const string ArRest = @"(?:(?:the\s+)?same(?:\s+(?:as\s+(?:before|now|always|usual|it\s+was|planned)|time))?|as\s+(?:it\s+)?(?:is|was|before|planned|usual|always)|unchanged|where\s+it\s+(?:is|was)|at\s+the\s+same\s+time)";

    private static readonly Regex ArMoreThanOne = new(@"\b(?:parents|grandparents|folks|friends|cousins|brothers|sisters|kids|children|people|guys|(?:room|house|flat|class|team|group|course)?mates|neighbou?rs|twins|others|colleagues|students)\b|\band\b|,", Loose);

    private static readonly Regex
        ArEndStays = new(@"\b(?:ends?|ending|finish(?:es|ing)?)\s+(?:time\s+)?(?:it\s+|stays?\s+|is\s+|at\s+)*" + ArRest + @"\b|\b(?:end|finish)(?:ing)?(?:\s+time)?\s+(?:stays?|doesn['’]?t\s+change|remains)(?:\s+put)?\b|\bsame\s+(?:end(?:ing)?|finish)(?:\s+time)?\b|\b(?:but\s+|and\s+)?(?:still|keep)\s+(?:the\s+same\s+end|(?:it\s+)?ending\s+(?:when|as))\b.*$"
            + "|(?:结束|下课|散场|收工|下班)(?:的?时间)?(?:还是|也|就)?(?:照旧|照原来(?:的)?|不变|不动|一样|不用(?:改|动|变)|别(?:改|动)|跟原来一样|和原来一样)|(?:还是|照旧|照样|仍然?)(?:原来|那个)?(?:的)?(?:时间|点)?(?:结束|下课|散场)", Loose),
        ArEndStaysZh = new(@"(?:几点|什么时候|啥时候|什么时间)?(?:的)?(?:结束|下课|散场|收工|完事|收尾|散会)(?:的?时间|的?点)?(?:都|还是|仍然?)?(?:不变|不动|照旧|照常|没变|别动|一样|是原来的?|跟原来一样|和原来一样|不用(?:变|改|动))", Loose),
        ArStartStays = new(@"\bsame\s+(?:start(?:ing)?|kick[\s-]?off|beginning)(?:\s+time)?\b|\b(?:starts?|starting|begins?|kicks?\s+off)\s+(?:time\s+)?(?:it\s+|stays?\s+|is\s+|at\s+)*" + ArRest + @"\b|\bstart(?:ing)?(?:\s+time)?\s+(?:stays?|doesn['’]?t\s+change|remains)(?:\s+put)?\b"
            + "|开始(?:的?时间)?(?:还是|也|就)?(?:照旧|照原来(?:的)?|不变|不动|一样|不用(?:改|动|变)|别(?:改|动)|跟原来一样|和原来一样)|(?:还是|照旧|照样)(?:原来|那个)(?:的)?(?:时间|点)?开始", Loose),
        ArUnderWay = new(@"(?:堵|卡|困)在(?:了)?路上|(?:还|正|已经|人|我|都)在路上|在路上了|\b(?:stuck|caught)\s+in\s+(?:the\s+)?(?:traffic|jam)|\bon\s+(?:my|our|the)\s+way\b", Loose),
        ArAll = new(@"\b(?:everyth?i?n?g|evrything|everythin|whatever(?:['’]?s|\s+is)?|all\s+(?:of\s+)?(?:my\s+|the\s+)?(?:stuff|things|plans|entries|appointments|events|bookings)|(?:the|my)\s+(?:whole|entire)\s+(?:lot|day|morning|afternoon|evening|schedule|monday|tuesday|wednesday|thursday|friday|saturday|sunday))\b"
            + "|(?:全部|所有|整个|通通|统统)的?(?:安排|活动|事情?|日程|东西|计划)|(?:安排|活动|事情?|日程|东西|计划)(?:全部|全都|都|整个|通通|统统|一起|整体)|(?:那天|当天|这天|上午|下午|晚上|周[一二三四五六日])的?(?:全部|全都|都|整个)", Loose),
        ArMoves = new(@"\b(?:move|push|shift|shove|bump|drag|carry|swing|shunt|starts?|put|postpone|bring|slide|goes|later|earlier|over\s+to)\b|挪|推|改|移|延|提前|搬|换", Loose),
        ArToEn = new(@"\b(?:to|onto|on\s+to|until|till)\s+(?:the\s+)?(?<d>" + SeDayEn + ")", Loose),
        ArToZh = new("(?:挪|推|改|移|延|搬|换|推迟|提前|延后|放)?[到至](?<d>" + SeDayZh + ")", Loose),
        ArExcept = new(@"\b(?:except|apart\s+from|other\s+than|but\s+not|besides)\s+(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^,.;]{2,40})|除了(?<x>[^，,。]{1,20}?)(?:以外|之外|[，,\s]|$)|(?<x>[^，,。\s]{2,16}?)(?:除外|不(?:用)?(?:动|挪|改))", Loose),
        ArAfterHour = new(@"\b(?:from|after)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|noon)\s*(?:on(?:wards?)?|and\s+later)?\b|(?<h>[\d一二两三四五六七八九十]{1,3}点半?)(?:以后|之后|过后|后|起)", Loose),
        ArGap = new(@"\b(?:between|gap|clear|free|spare|break|breathing\s+(?:space|room)|buffer|apart)\b|(?:之间|中间|当中).{0,8}(?:空|留|隔|歇|休息)|(?:空|留|隔)(?:出|开|个)?.{0,8}(?:小时|分钟|钟头|刻钟)", Loose),
        ArEndsSooner = new(@"\b(?:shorten|shorter|cut|trim|end|ends|ending|finish|finishes|wrap\s+up|stop)\b|早(?:一?点|些)?(?:结束|完|散|收)|缩短|提前(?:结束|完|收)|(?:结束|收)早", Loose),
        ArStartsLater = new(@"\b(?:start|starts|starting|begin|begins)\b.*\blater\b|\bpush\b.*\bback\b|晚(?:一?点|些)?(?:开始|去|再)|推(?:迟|后)|往后(?:推|挪)", Loose),
        ArWayBack = new(@"\b(?:way|drive|ride|walk|trip|journey|bus|train|travel(?:ling)?|cycle)\s+(?:back|home)\b|\bget(?:ting)?\s+(?:back|home)\b|回来|回程|回家|返程|回去|回宿舍|回学校", Loose),
        ArWayThere = new(@"\b(?:min(?:ute)?s?|hours?|hrs?)\s+to\s+(?:get|drive|walk|cycle|travel|go)\s+(?:to|there|over|home|across)\b|(?:过去|去那(?:边|里)?|去考场)(?:的?路上)?(?:得|要|需要|大概|差不多)+[^，,。]{0,4}(?:分钟|小时|钟头)|\b(?:min(?:ute)?s?|hours?|hrs?)\s+(?:drive|ride|walk|bus|train|trip|journey|commute|cycle|away)\b|\b(?:the\s+)?(?:way|drive|ride|walk|trip|journey|bus|train|cycle)\s+(?:there|over|in)\b|\b(?:drive|travel|commute|journey|walking|driving|travelling)\s+time\b|\b(?:drive|commute|get(?:ting)?)\s+(?:there|to\s+it)\b|\btakes?\s+(?:me\s+)?[^,.;]{2,24}\s+to\s+(?:get|drive|walk|cycle|travel)\b"
            + "|路上|路程|车程|过去(?:要|得|需要|大概)|(?:开车|坐车|骑车|走路|走过去|赶过去|通勤|打车)(?:过去)?(?:要|得|需要|大概|差不多)?", Loose),
        ArBlocks = new(@"\b(?:block|put|add|leave|book|keep|mark|reserve|include|count|pop|stick|need)\b|占|留|加|记|排|算|标|放|空", Loose),
        ArSameLong = new(@"\bsame\b|\btoo\b|\balso\b|\bas\s+well\b|也|一样|同样", Loose),
        ArWayWord = new(@"\b(?:way|drive|driving|ride|walk|trip|journey|bus|train|travel(?:ling)?|commute|cycle|airport|station)\b|路|车|程|赶|通勤|机场", Loose),
        ArEve = new(@"\b(?:the|a|one)\s+(?:day|night|evening)\s+(?:before|ahead|earlier|prior)\b|前一?(?:天|晚)|提前一天", Loose),
        ArRemindMe = new(@"\bremind(?:er)?\b|\bnudge\b|\bping\s+me\b|提醒|叫我|喊我", Loose),
        ArThingOn = new(@"^\W*(?:(?:oh|and|also|btw|by\s+the\s+way|so|ok(?:ay)?|hey|hi)[,\s]+)*(?:(?:my|our|the)\s+)?(?<x>(?!it\b|that\b|this\b|remind\b)[^,.?!]{2,48}?)(?<due>\s+(?:is|are|['’]s)\s+due|\s+due)?(?:\s+is|\s+are|['’]s)?(?<due2>\s+due)?\s+(?:on\s+|by\s+|for\s+)?(?<d>" + SeDayEn + @")(?=[\s,.;!]|$)"
            + "|^(?:(?:对了|还有|那个|哦|嗯|另外)[，,\\s]*)*(?<x>[^，,。？?]{1,20}?)(?:是|在|定在|：|:)?(?<d>" + SeDayZh + ")", Loose),
        ArThingToo = new(@"\b(?:note|put|add|pop|write|pencil|jot)\s+(?:it|that|this|both)\b|\b(?:due|deadline|expires?|runs\s+out)\b|记(?:一下|上|下来?|进|着)|加(?:上|进|一下)|截止|最后(?:期限|一天)|期限|要交|到期|过期", Loose),
        ArDueWord = new(@"\b(?:due|deadline|expires?|runs\s+out)\b|截止|最后(?:期限|一天)|期限|要交|到期|过期|之前交|前交", Loose),
        ArDueTail = new(@"(?:的)?(?:最后(?:期限|一天)|截止(?:日期?|时间)?|期限|到期(?:日)?|要交)$|\s+(?:deadline|due(?:\s+date)?)$", Loose),
        ArSplit = new(@"\b(?:cut|split|divide|break)\b.*\b(?:two|2|half|halves|both)\b|(?:拆|分|切)成(?:两|2|二)(?:半|段|次|个|节|部分)", Loose),
        ArRange = new(@"(?<![\d:.])(?<a>\d{1,2}(?:[:.]\d{2})?)\s*(?:-|–|—|to|till?|until|到|至)\s*(?<b>\d{1,2}(?:[:.]\d{2})?)(?![\d:])", Loose),
        ArMoveBare = new(@"^Move\s+(?<x>.+?)\s+to\s+(?:from\s+)?(?<a>\d{1,2}(?:[:.]\d{2})?|noon)\s*(?:-|–|to|till?|until)\s*(?<b>\d{1,2}(?:[:.]\d{2})?)\s*\.?$|^把(?<x>.+?)改到(?<a>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\d{2}|点半?|点)?)(?:到|至|-)(?<b>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\d{2}|点半?|点)?)。?$", Loose),
        ArOnlyWhen = new(@"^\W*(?:(?:ok(?:ay)?|um+|so|and|at|it['’]?s|that['’]?s|the)[,\s]+)*(?:(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?|[^，,\sA-Za-z]{1,8}点半?)\b?[,，\s]*(?:for\s+|就|大概|约)?(?:an?\s+|one\s+|two\s+|half\s+an?\s+|\d+\s*|[一两半二三]个?半?)?(?:hours?|minutes?|mins?|hrs?|小时|钟头|分钟)?(?:\s+(?:long|and\s+a\s+half))?\W*$", Loose),
        ArAsTask = new(@"^(?:make|turn|change|convert)\s+(?<x>.+?)\s+(?:into\s+|to\s+)?an?\s+(?:task|to-?do)(?:,?\s+due\s+[^.]+)?\s*\.?$|^把(?<x>.+?)(?:改成|改为|变成|换成|转成)(?:一个|个)?(?:任务|待办)(?:[，,][^，,。]{1,12}截止)?。?$", Loose),
        ArNoDue = new(@"\b(?:forget|drop|remove|scrap|lose|without|no|ditch|kill|clear)\s+(?:about\s+)?(?:a\s+|the\s+|its\s+|any\s+)?(?:deadline|due\s*date|last\s+day)\b|\bno\s+(?:fixed\s+)?date\b|不(?:设|要|用|定|写)(?:日期|截止(?:日期)?|期限|时间限制)|没(?:有)?(?:截止(?:日期)?|期限)|(?:取消|去掉|删掉|撤掉)(?:了)?(?:它的)?(?:截止(?:日期)?|期限)|(?:截止(?:日期)?|期限)(?:取消|去掉|不要|删掉|不设)", Loose),
        ArNoDueOf = new(@"^Remove\s+the\s+deadline\s+of\s+(?<x>.+?)\s*\.?$|^(?<x>.+?)不设截止。?$", Loose),
        ArBookIn = new(@"^book\s+(?:in\s+)?(?:an?\s+|the\s+)?(?<x>(?:quick\s+|short\s+|little\s+)?(?:catch[\s-]?up|meeting|call|chat|session|coffee|lunch|dinner|brunch|study\s+\w+|one-?on-?one|meet-?up)\b.{0,40}?)\s*\.?$|^(?:约|安排|预约)(?<x>(?:和|跟|与).{1,20}?(?:见面|开会|吃饭|聊聊?|通话|碰面|讨论))。?$", Loose),
        ArComesToo = new(@"也(?:要|会|想)?(?:一起)?(?:来|去|参加)|一起(?:来|去)|带上|\b(?:tagging\s+along|coming\s+(?:too|along|with)|joining|comes\s+too)\b", Loose),
        ArRenameWith = new(@"^把(?<x>.+?)的?(?:名字|名称|标题)改成(?<n>.+?)。?$|^Rename\s+(?<x>.+?)\s+to\s+(?<n>.+?)\s*\.?$", Loose),
        ArFirstToDo = new(@"\b(?:first|next|top|soonest|most\s+urgent|earliest)\b.*\b(?:to-?\s?do|task)s?\b|\b(?:to-?\s?do|task)s?\b.*\b(?:first|next|top|soonest|most\s+urgent|earliest)\b|(?:待办|任务).*(?:最急|最先|第一个|最近|排第一)|(?:最急|最先|第一个)的?.*(?:待办|任务)", Loose);

    /// <summary>The sentence speaks of what it does not name: all that is there is looked up for it.</summary>
    /// <summary>A sentence with something in it that only these rules work out: the older ones answer half of it, and do not go first.</summary>
    private static readonly Regex
        ArDaysAhead = new(@"^\W*(?:(?:and|oh|ok(?:ay)?|pls|please|then|also|so)[,\s]+)*(?:(?:can|could)\s+(?:yo)?u\s+)?(?:remind|nudge|ping|tell|warn)\s+me\s+(?:(?:about|of)\s+(?<x>[^,.?!]{2,40}?)\s+)?(?<n>an?|one|two|three|four|five|six|seven|a\s+couple\s+of|\d{1,2})\s+(?<u>days?|weeks?)\s+(?:before(?:\s*hand)?|ahead|earlier|in\s+advance|prior|early)(?:\s+(?:that|it|then|please|pls|ok(?:ay)?|thanks?|thx|ty))*\W*$"
            + "|^\\W*(?:(?:那|再|然后|还有|对了|麻烦|帮我|请)[，,\\s]*)*(?<x>[^，,。提\\d]{2,16}?)?(?:的话)?[，,\\s]*(?:也)?(?:要|得)?(?:提前|早)(?<n>[一两二三四五六七]|\\d{1,2})个?(?<u>天|周|星期|礼拜)(?:再|也|就|要|来)*(?:提醒|叫|告诉|通知)(?:一下)?我?(?:一下|一声|吧|哈|就行|就好|啊|哦)*\\W*$", Loose),
        ArBornEn = new(@"^\W*(?:(?:oh|and|also|btw|fyi|so|ok(?:ay)?)[,\s]+)*(?:it['’]?s\s+)?(?<x>[a-z][a-z'’ -]{1,30}?)\s+(?<k>birthday|bday|b-day|anniversary)(?:\s+is|['’]?s)?\s+(?:on\s+)?(?<d>[^,.?!]{3,24}?)\W*$", Loose),
        ArBornZh = new("^\\W*(?:(?:哦|噢|对了|还有|然后|那个)[，,\\s]*)*(?<x>[^，,。！!？?\\d]{1,10}?)(?:的)?(?:(?<k>生日|结婚纪念日|纪念日)(?:是|在|就是)?(?<d>(?:\\d{1,2}月)?\\d{1,2}[号日])|(?:是|在)?(?<d>(?:\\d{1,2}月)?\\d{1,2}[号日])(?:过|是|的)?(?<k>生日|结婚纪念日|纪念日))(?:哈|啊|哦|呢|呀|了)*\\W*$", Loose),
        ArStillToDo = new("^\\W*(?:(?:今年|年前|年底前|放假前|元旦前|年内|现在|目前)(?:里|内|之内)?)?(?:我)?(?:还|都)?(?:剩|有|剩下)(?:下|了)?(?:哪些|什么|啥|几件|多少)(?:事情?|任务|东西|活儿?|作业)?(?:还)?没(?:做|弄|干|完成|搞|交)(?:完|好|定)?(?:的|呢|啊|了)*\\W*$", Loose),
        ArLasts = new("(?:开|上|聊|弄|打|练|谈|学|写|跑|一共|总共|时长|时间|改成|改为|就)(?:开|上|聊|要|是|为)?(?:[半一二两三四五六七八九十\\d]+个?半?(?:小时|钟头)半?|[一二两三四五六七八九十百\\d]+分钟|一?刻钟|三刻钟)", Loose),
        ArOnlyDays = new(@"\b(?:swap|switch|trade|exchange)\b[^.;?]{0,50}\bdays\b(?![^.;]*\btimes?\b)|\bdays?\s+swapped\b|(?:换|对调|互换|交换|调换)(?:一下|个|下)?(?:日子|日期|天)(?!气)|(?:日子|日期)(?:对调|互换|换一下|换|交换|调换)", Loose),
        ArTakeIt = new(@"^\W*(?:(?:yeah|yes|yep|ok(?:ay)?|sure|fine|alright|great|cool)[,\s]+)*(?:take|go\s+with|keep|use)\s+(?:it|that|that\s+one)\W*$", Loose),
        ArAllBy = new(@"^\W*(?:(?:ok(?:ay)?|so|right|ugh|hey|and|also)[,\s]+)*(?:i|we)\s*(?:have|need|got|gotta|['’]?ve\s+got|still\s+have|still\s+need)\s*(?:to\s+)?(?<l>[^.?!]{8,160}?),?\s+(?:(?:all|both|everything)\s+)?(?:done\s+)?(?<due>(?:by|before)\s+(?:the\s+)?[a-z0-9 ]{3,20})\W*$", Loose),
        ArStartsWithVerb = new(@"^(?:finish|call|ring|phone|get|buy|pick|drop|pay|send|email|mail|text|write|print|hand|submit|return|book|clean|wash|fix|sort|read|revise|study|do|make|take|bring|renew|cancel|order|post|check|ask|tell|message|pack|cook|go|see|meet|update|sign|fill|scan|upload|download|finali[sz]e|prep(?:are)?|practi[sc]e|water|feed|collect|reply|apply|register|charge|back|tidy|hoover|vacuum|iron|start|edit|proofread|review|plan)\b", Loose);

    private static readonly Regex ArAsItWas = new(@"^(?:Make|Keep|Leave|Set)\s+.{1,40}?\s+(?:the\s+)?(?:same\s+(?:length|duration|time|hours?|day)|as\s+long)(?:\s+(?:as\s+)?(?:before|it\s+was|now))?\.?$|^(?:Keep|Leave)\s+the\s+(?:length|duration|time|hour|day)\s+of\s+.{1,40}?(?:\s+(?:the\s+same|as\s+it\s+(?:is|was)))?\.?$|^(?:把)?.{1,20}?的?(?:时长|长度|时间长短)(?:保持)?(?:不变|照旧|一样)。?$", Loose),
        ArPutLeaving = new(@"\b(?:put|add|stick|note|pop|block|write|save)\s+(?:the|that|my|this|in\s+the)?\s*(?:leaving|departure|setting[\s-]off|set[\s-]off|leave|walk|ride|drive|cycle|journey|commute)(?:\s+(?:time|slot|there))?\b|(?:走路|路上|骑车|开车|坐车|打车)(?:的)?(?:那一?段|这一?段|时间)?(?:也|帮我|给我|都)*(?:加|放|记|写|标|排)(?:进|上|下|到)|(?:出门|出发|动身)(?:的)?(?:时间|那个时间|点)?(?:也|帮我|给我|都)*(?:加|放|记|写|标|排)(?:进|上|下|到)|(?:加|记|放|写)(?:一?下|个|上)?(?:出门|出发)(?:的)?(?:时间|提醒)?", Loose),
        ArLeftAt = new(@"\bleave\s+at\s+(?<h>\d{1,2}:\d{2})|(?<h>\d{1,2}:\d{2})\s*出门", Loose);

    private Meaning? ArLeaving(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (words.Length > 60 || !ArPutLeaving.IsMatch(words) && !EvPutThatIn.IsMatch(words) || _talkSoFar is not [.., { Answer: { Length: > 0 } told } last] || _turnNo - last.Turn > 1 || ArLeftAt.Match(told) is not { Success: true } at || ArTime(at.Groups["h"].Value.PadLeft(5, '0')) is not { } leaves) return null;
        if (known.Where(l => l is { Due: false, Day: not null, Start: not null } && told.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day)).ToList() is not [{ Day: { } day, Start: { } start } it] || leaves >= start) return null;
        FwHour(leaves, start);
        FtCounted(day);
        _seDays.Add(day.Date);
        _arWay = (it.Name, day.Date, start, it.End ?? start, (int)(start - leaves).TotalMinutes, _turnNo + 1);
        return ArSay(read, "from the hour to leave until it begins", it.Name, zh ? $"加{(Regex.Match(words, "走路|骑车|开车|坐车|打车") is { Success: true } by9 ? by9.Value : "出门")}{(it.Name.StartsWith('去') ? it.Name : EvRideName.IsMatch(it.Name) ? "赶" + it.Name : "去" + it.Name)}，{FtDate(day, true)}{leaves:HH\\:mm}到{start:HH\\:mm}。" : $"Add {(EvWayWalk.Match(words) is { Success: true } walk9 ? walk9.Groups["w"].Value.ToLowerInvariant() + " to" : "leave for")} {it.Name} on {FtDate(day, false)} from {leaves:HH\\:mm} to {start:HH\\:mm}.");
    }

    /// <summary>A sentence the program wrote out itself from what was typed and what stood before it: it is carried out as it stands, and nobody is asked what it means.</summary>
    private string? _ownHead;

    /// <summary>「会改到两点开，另外提醒我带电脑」, "remind me to bring the laptop to the meeting": to be reminded of something on a day, with no hour of its own, is a task of that day.</summary>
    private Meaning ArRemindTask(Meaning read, string said)
    {
        if (!NwReader || read.Kind != MeaningReader.Order || read.Say.Count == 0 || ArRemindMe.Match(said) is not { Success: true } asks) return read;
        // 「面试前一天晚上提醒我熨衬衫」: at an hour of that evening, and it is asked which
        if (Regex.IsMatch(said, @"\b(?:evening|night|tonight|morning|afternoon)\b|晚上|[今明后当那]晚|夜里|早上|上午|下午|中午", Loose)) return read;
        var (say, any) = (new List<string>(), false);
        foreach (var s in read.Say)
        {
            var one = s.Trim().TrimEnd(ArDots);
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^add\\b", Loose);
            say.Add(s);
            if (FbNewTask.IsMatch(one) || VerbOf(one, zh) != "add" || NtHasHour(one, FrameClock().Date) || SeAllDay.IsMatch(one) || SeParts(one, zh) is not ({ Length: > 1 } name, _) || Regex.IsMatch(name, "提醒|reminder", Loose) || AkDaysOf(one) is not [var day]) continue;
            if (said.IndexOf(name, asks.Index, StringComparison.OrdinalIgnoreCase) is not (>= 0 and var at) || at < asks.Index + asks.Length || at > asks.Index + asks.Length + 8 || HourSaid.IsMatch(said[at..]) || BareHourIn(said[at..]) is not null) continue;
            (say[^1], any) = (zh ? $"加个任务：{name}，{FtDate(day.Date, true)}截止。" : $"Add a task: {name}, due {FtDate(day.Date, false)}.", true);
        }

        if (!any) return read;
        NoteMeant("to be reminded of it, without an hour: a task of that day");
        return read with { Say = say };
    }

    /// <summary>Where one has to be before a thing begins: "at the exam hall 20 minutes early", 「提前二十分钟到考场」.</summary>
    private static readonly Regex ArSpot = new(@"\b(?:at|to)\s+the\s+(?<p>airport|station|terminal|gate|exam\s+hall|hall|venue|exam\s+room|test\s+cent(?:re|er)|clinic|theat(?:re|er)|cinema|stadium|restaurant|office)\b|到(?:达)?(?<p>机场|车站|火车站|高铁站|考场|会场|现场|教室|诊所|医院|影院|剧院|球场|公司|餐厅|酒店)", Loose);

    private static readonly char[] ArDots = ['.', '。', ' '];

    private bool ArOwn(string said) => NwReader && _ownHead is { Length: > 3 } own && own.TrimEnd(ArDots) == said.TrimEnd(ArDots);

    private static int ArCount(string n) => n.Trim().ToLowerInvariant() is var t && int.TryParse(t, out var i) ? i : t switch { "a" or "an" or "one" or "一" => 1, "two" or "两" or "二" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, "six" or "六" => 6, "seven" or "七" => 7, _ => t.Contains("couple", StringComparison.Ordinal) ? 2 : 0 };

    /// <summary>"mums bday is 3 jan", 「我妈1月3号生日」: it is told so that it is put down, and it is the whole day.</summary>
    private string? ArBirthday(string s, bool zh)
    {
        if (s.Length > 50 || AsksByForm(s) || (zh ? ArBornZh : ArBornEn).Match(s) is not { Success: true } m) return null;
        if (AkDaysOf(OneSpelling.Of(m.Groups["d"].Value)) is not [var on] || on.Date < FrameClock().Date || Regex.IsMatch(m.Groups["x"].Value.Trim(), @"^(?:when|what|is|was|if|不是|是不是|谁|哪|记得|提醒)", Loose)) return null;
        var name = Regex.Replace(m.Groups["x"].Value.Trim(), zh ? "^(?:我的?|咱)(?=.)(?!妈|爸|姐|哥|弟|妹|奶|爷|外|姨|姑|叔|舅)" : @"^(?:my|our|the)\s+", string.Empty, Loose);
        return zh ? $"加{name}{m.Groups["k"].Value}，{FtDate(on.Date, true)}全天" : $"Add {name} {m.Groups["k"].Value} on {FtDate(on.Date, false)}, all day";
    }

    /// <summary>"dentist and group meeting swap days": each goes to the day of the other, at its own hours.</summary>
    private string[]? ArSwapDays(string words, List<MeaningLine> known, bool zh)
    {
        if (!ArOnlyDays.IsMatch(words) || NtHasHour(words, FrameClock().Date)) return null;
        var two = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null } && GwNames(words, l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList();
        if (two is not [{ Day: { } d0, Start: { } s0, End: { } e0 } one, { Day: { } d1, Start: { } s1, End: { } e1 } other] || d0.Date == d1.Date) return null;
        return [ArMove(one.Name, d0, d1, s0, e0, zh), ArMove(other.Name, d1, d0, s1, e1, zh)];
    }

    /// <summary>「小组会提前一小时，开一个半小时」: the beginning is moved by the one, and it lasts as long as the other.</summary>
    private Meaning? ArShiftAndLong(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (!zh || ArLasts.Match(words) is not { Success: true } lasts || ShiftSaid(words.Remove(lasts.Index, lasts.Length)) is not { Days: 0 } by || by.Time == TimeSpan.Zero || MinutesSaid(lasts.Value) is not { TotalMinutes: >= 5 and <= 720 } takes) return null;
        if (ArNamed(words, known, read) is not { Day: { } on, Start: { } from, End: not null } it || from.ToTimeSpan() + by.Time is not { TotalMinutes: >= 0 } begins || begins + takes >= TimeSpan.FromHours(24)) return null;
        return ArSay(read, "moved by the one, and as long as the other", it.Name, ArMove(it.Name, on, on, TimeOnly.FromTimeSpan(begins), TimeOnly.FromTimeSpan(begins + takes), zh));
    }

    private static bool ArAsks(string words) => ArOnlyDays.IsMatch(words) || EvEarlyBy.IsMatch(words) || ArLasts.IsMatch(words) && ShiftSaid(ArLasts.Replace(words, " ")) is not null || ArEndStays.IsMatch(words) || ArEndStaysZh.IsMatch(words) || ArStartStays.IsMatch(words) || ArGap.IsMatch(words) || ArSplit.IsMatch(words) || ArRemindMe.IsMatch(words) && ArEve.IsMatch(words) && ArWantsBoth(words);

    private static bool ArNeedsAll(string words) => ArAll.IsMatch(words) && ArMoves.IsMatch(words) || ArGap.IsMatch(words) && (ArEndsSooner.IsMatch(words) || ArStartsLater.IsMatch(words)) || ArSplit.IsMatch(words);

    private static TimeOnly? ArTime(string? text) => TimeOnly.TryParse(text, CultureInfo.InvariantCulture, out var t) ? t : null;

    /// <summary>The one dated thing a sentence is about: named in its own words, else in what was read.</summary>
    private static MeaningLine? ArNamed(string words, List<MeaningLine> known, Meaning read)
    {
        var timed = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null }).ToList();
        List<MeaningLine> In(string text) => [.. timed.Where(l => GwNames(text, l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start))];
        if (In(words) is [var named]) return named;
        var heard = read.Say.SelectMany(s => timed.Where(l => s.Contains(l.Name, StringComparison.OrdinalIgnoreCase))).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList();
        return heard is [var one] ? one : null;
    }

    private string ArMove(string name, DateTime was, DateTime day, TimeOnly from, TimeOnly till, bool zh)
    {
        FwHour(from, till);
        FtCounted(was);
        _seDays.Add(was.Date);
        if (day.Date != was.Date) { FtCounted(day); _seDays.Add(day.Date); }
        return zh ? $"把{FtDate(was, true)}的{name}改到{(day.Date != was.Date ? FtDate(day, true) : string.Empty)}{from:HH\\:mm}到{till:HH\\:mm}。"
            : $"Move {name} on {FtDate(was, false)} to {(day.Date != was.Date ? FtDate(day, false) + ", " : string.Empty)}{from:HH\\:mm} to {till:HH\\:mm}.";
    }

    private Meaning ArSay(Meaning read, string why, string? lean, params string[] say)
    {
        (_seSure, _seOwn) = (_sentenceFrom, _sentenceFrom);
        NoteMeant("by the words themselves: " + why);
        return new Meaning(MeaningReader.Order, lean ?? read.Lean, say);
    }

    private Meaning? ArRead(Meaning read, string said, string words, List<MeaningLine> known, bool zh)
    {
        if (words.Length > 260 || said.Contains('\n') || read.Kind is MeaningReader.Text) return null;
        var today = FrameClock().Date;
        var heard9 = read;
        var order = read.Kind == MeaningReader.Order && read.Say.Count > 0;
        var asks = !order && read.Kind != MeaningReader.Text && !SeNicely.IsMatch(said) && !ArNicely.IsMatch(said) && (AsksByForm(said) || said.EndsWith('?') || said.EndsWith('？'));

        // "what's first up on my to-do list"
        if (read is { Kind: MeaningReader.Ask, Say.Count: > 0 } && ArFirstToDo.IsMatch(words) && read.Say.Count == 1 && known.All(l => !GwNames(words, l.Name)))
        {
            NoteMeant("by the words themselves: the first of what is to do");
            _arFirst = _sentenceFrom;
            return new Meaning(MeaningReader.Ask, read.Lean, [zh ? "我最近要交的是什么？" : "What is my next deadline?"]);
        }

        // "can you book in a catch-up with Sam": into the calendar, and no booking anywhere else
        if (read is { Kind: MeaningReader.Outside, Say: [{ } outside] } && ArBookIn.Match(outside.Trim()) is { Success: true } booked) return ArSay(read, "an entry of the calendar", null, zh ? $"加{booked.Groups["x"].Value.Trim()}。" : $"Add {booked.Groups["x"].Value.Trim()}.");
        // "is anything clashing if i book driving lesson mon 10:15 for 45 min", heard as from 10:15 "to 45 minutes" or with the length behind it
        if (read is { Kind: MeaningReader.Ask, Say: [{ } free] } && ArFreeLong.Match(free.Trim()) is { Success: true } takes9 && ArTime(takes9.Groups["h"].Value.PadLeft(5, '0')) is { } from8 && int.TryParse(takes9.Groups["n"].Value, out var minutes8) && minutes8 is >= 5 and <= 600 && AkDaysOf(takes9.Groups["d"].Value) is [var freeDay])
        {
            NoteMeant("by the words themselves: free for so long");
            return new Meaning(MeaningReader.Ask, read.Lean, [zh ? $"我{FtDate(freeDay, true)}{from8:HH\\:mm}到{from8.AddMinutes(minutes8):HH\\:mm}有空吗？" : $"Am I free on {FtDate(freeDay, false)} from {from8:HH\\:mm} to {from8.AddMinutes(minutes8):HH\\:mm}?"]);
        }

        if (asks) return null;
        // "push it to the afternoon, same length": what stays as it was is no order of its own (12-28)
        if (order && read.Say.Count > 1 && read.Say.Where(s => !ArAsItWas.IsMatch(s.Trim())).ToList() is { Count: > 0 } real9 && real9.Count < read.Say.Count) read = read with { Say = real9 };
        // "put the leaving time in", right behind "Leave at 08:25": from then until the thing begins
        if (ArLeaving(read, words, known, zh) is { } leaving) return leaving;
        if (order && ArTidied(read, words, known, zh) is { } tidied) read = tidied;
        // "between the dentist and lunch at 12 i want an hour of reading": the hours the reader found for it lie between the two, and are as long as was said
        if (order && read.Say is [{ } within9] && ArBothEnds.IsMatch(words) && MinutesSaid(words) is { } long9 && VerbOf(within9.Trim().TrimEnd('.', '。'), zh) == "add" && IntentFrame.AllTimes(within9) is [{ AmPmUnclear: false, EndAssumed: false } its9]
            && ArTime(its9.Start) is { } lies9 && ArTime(its9.End) is { } ends9 && ends9 - lies9 == long9) FwHour(lies9, ends9);
        if (ArToDoList(read, words, zh, today) is { } list) return list;

        // "start the movie half an hour earlier, finish as it is", 「提前到八点开始，结束时间照旧」
        var (endStays, startStays) = (ArEndStays.IsMatch(words) || ArEndStaysZh.IsMatch(words), ArStartStays.IsMatch(words));
        var around9 = words;
        if (order && !endStays && !startStays && ArStillEnds.Match(words) is { Success: true } still9 && ArNamed(words, known, read) is { Start: not null, End: { } itsEnd } && FbHourIn("at " + still9.Groups["h"].Value, itsEnd) == itsEnd) (endStays, around9) = (true, words.Remove(still9.Index, still9.Length));
        if (order && endStays != startStays && ArNamed(words, known, read) is { Day: { } on, Start: { } s0, End: { } e0 } it)
        {
            var bare = (endStays ? ArEndStays : ArStartStays).Replace(endStays ? ArEndStaysZh.Replace(around9, " ") : around9, " ");
            foreach (var l in known.OrderByDescending(l => l.Name.Length)) bare = bare.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase);
            var near = endStays ? s0 : e0;
            var hour = FbHourIn(bare, near, endStays ? null : s0);
            if (hour is null && ShiftSaid(bare) is { Days: 0 } by && by.Time != TimeSpan.Zero) hour = near.Add(by.Time);
            else if (hour is null && !endStays && MinutesSaid(bare) is { } longer && Regex.IsMatch(bare, @"\blonger\b|多|延长|加长", Loose)) hour = near.Add(longer);
            if (hour is { } to && (endStays ? to < e0 : to > s0)) return ArSay(read, endStays ? "the end stays" : "the start stays", it.Name, ArMove(it.Name, on, on, endStays ? to : s0, endStays ? e0 : to, zh));
        }

        if (ArWhole(read, words, zh, today) is { } whole) return whole;
        if (!ArUnderWay.IsMatch(words) && ArWayOf(read, words, known, zh) is { } way) return way;
        if (ArGapOf(read, words, known, zh) is { } gap) return gap;
        if (ArWithReminder(read, words, known, zh, today) is { } both) return both;
        if (ArTwoParts(read, words, known, zh) is { } parts) return parts;
        if (ArBetween(read, words, known, zh) is { } between) return between;
        if (ArSwapDays(words, known, zh) is { } days9) return ArSay(read, "each on the day of the other, at its own hours", null, days9);
        if (ArShiftAndLong(read, words, known, zh) is { } both9) return both9;
        if (ArSwapStarts(words, known, zh) is { } swapped) return ArSay(read, "each at the other's hour, as long as it was", null, swapped);
        if (ArPerhaps(read, words, zh, today) is { } perhaps) return perhaps;

        // "3pm, an hour", behind a dentist at ten and a tutor of whom no hour was said
        if (order && ArOnlyWhen.IsMatch(words) && _madeAll.Where(m => m.Turn >= _sentenceBefore && m.Turn < _sentenceFrom).Select(m => Gate.Get(m.Id)).OfType<Proposal>().Where(p => p.Status == ProposalStatus.Pending).ToList() is { Count: > 1 } fresh
            && fresh.Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleAdd } c] && Field(c.Payload, "start").Length == 0).ToList() is [var open] && BareName(Field(open.Changes[0].Payload, "title")) is { Length: > 1 } its
            && read.Say.All(s => !s.Contains(its, StringComparison.OrdinalIgnoreCase)) && (IntentFrame.AllTimes(words) is [{ AmPmUnclear: false } at] ? ArTime(at.Start) : null) is { } from9)
        {
            var till9 = from9.Add(MinutesSaid(words) ?? TimeSpan.FromHours(1));
            if (till9 > from9 && DateTime.TryParse(Field(open.Changes[0].Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day9)) return ArSay(read, "of the one that has no hour yet", its, ArMove(its, day9.Date, day9.Date, from9, till9, zh));
        }

        if (!order) return null;

        // "no wait, it's lunch, 12 to 2", of a card for the whole day
        if (read.Say is [{ } moves] && ArMoveBare.Match(moves.Trim()) is { Success: true } bareTo && known.LastOrDefault(l => l.Name.Equals(bareTo.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { Start: null, Due: false, Day: { } wholeDay } allDay
            && ArHalves(bareTo.Groups["a"].Value, bareTo.Groups["b"].Value, null) is var (fromA, toB)) return ArSay(read, "hours for a whole day", allDay.Name, ArMove(allDay.Name, wholeDay, wholeDay, fromA, toB, zh));

        // 「去银行办业务那个别占时间了，改成待办就行」, of an entry that is in the calendar
        if (ArNightEnd(read, words, known, zh) is { } nightEnd) return nightEnd;
        if (ArOtherShift(read, words, known, zh) is { } shift9) return shift9;
        if (ArDayTyped(read, words, known, zh, today) is { } dayTyped) return dayTyped;
        // "and take the timed one off the calendar", with a card of the same name to be done
        if (ArTimedOne.IsMatch(words) && read.Say is [{ } takesOff] && Regex.Match(takesOff.Trim().TrimEnd('.', '。'), @"^(?:Delete|Remove)\s+(?<x>.+)$|^(?:删掉|删除|删了|取消|去掉)(?<x>.+)$", Loose) is { Success: true } goesOff
            && known.Where(l => l is { Card: false, Due: false, Day: not null } && goesOff.Groups["x"].Value.StartsWith(l.Name, StringComparison.OrdinalIgnoreCase)).MaxBy(l => l.Name.Length) is { } inCalendar)
        {
            _arTimed = _sentenceFrom;
            return ArSay(read, "the one in the calendar", inCalendar.Name, zh ? $"删除{inCalendar.Name}。" : $"Delete {inCalendar.Name}.");
        }

        if (read.Say.Select(s => ArAsTask.Match(s.Trim())).FirstOrDefault(m => m.Success) is { } asTask && known.FirstOrDefault(l => l is { Card: false, Due: false, Day: not null } && l.Name.Equals(asTask.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { Day: { } itsDay } entry)
        {
            var due = AkDaysOf(words).Select(d => d.Date).Distinct().ToList() is [var said1] ? said1 : itsDay.Date;
            FtCounted(due);
            _seDays.Add(due);
            return ArSay(read, "to be done, and no hour kept for it", entry.Name, zh ? $"删除{entry.Name}。" : $"Delete {entry.Name}.", zh ? $"加个任务：{entry.Name}，{FtDate(due, true)}截止。" : $"Add a task: {entry.Name}, due {FtDate(due, false)}.");
        }

        // "actually forget a deadline for it altogether, no date"
        if (ArNoDue.IsMatch(words) && AkDaysOf(words).Count == 0 && known.Where(l => l is { Due: true, Card: false } && read.Say.Any(s => s.Contains(l.Name, StringComparison.OrdinalIgnoreCase))).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var noDue])
            return ArSay(read, "its last day goes", noDue, zh ? $"{noDue}不设截止。" : $"Remove the deadline of {noDue}.");

        if (!ReferenceEquals(read, heard9)) return read;
        // 「周日跟阿凯吃早午餐，小林也要一起来，帮我记上」, read as a new name: who comes along is a note
        if (read.Say is [{ } renames] && ArComesToo.IsMatch(words) && ArRenameWith.Match(renames.Trim()) is { Success: true } withWho && known.Where(l => withWho.Groups["x"].Value.Trim().StartsWith(l.Name, StringComparison.OrdinalIgnoreCase)).MaxBy(l => l.Name.Length) is { } joined
            && withWho.Groups["n"].Value.StartsWith(joined.Name, StringComparison.OrdinalIgnoreCase) && Regex.Replace(withWho.Groups["n"].Value[joined.Name.Length..], @"^\s*(?:(?:还有|以及|带上|和|跟|与|及|and\b|with\b|plus\b|\+|&|[，,、])\s*)+", string.Empty, Loose).Trim() is { Length: > 0 and < 30 } who)
            return ArSay(read, "who comes along is a note", joined.Name, zh ? $"{joined.Name}的备注写{who}也来。" : $"Add a note to {joined.Name}: {who} {(ArMoreThanOne.IsMatch(who) ? "come" : "comes")} too.");
        return null;
    }

    /// <summary>Two bare hours of one stretch: noon for twelve, the afternoon up to six, else the half that is nearest to what it was.</summary>
    private static (TimeOnly From, TimeOnly Till)? ArHalves(string a, string b, TimeOnly? near)
    {
        if (a.Equals("noon", StringComparison.OrdinalIgnoreCase)) a = "12";
        static (int H, int M)? Read(string t) => SaidClock(t.Contains('点') || t.Contains(':') || t.Contains('：') ? t : t.Replace('.', ':') is var c && c.Contains(':') ? c : "at " + c) is ( >= 0 and < 25, _) and var v ? v : int.TryParse(t, out var n) && n < 25 ? (n, 0) : null;
        if (Read(a) is not var (h1, m1) || Read(b) is not var (h2, m2)) return null;
        if (near is { } n && h1 < 12) h1 = Math.Abs(h1 * 60 + m1 - n.Hour * 60 - n.Minute) <= Math.Abs((h1 + 12) * 60 + m1 - n.Hour * 60 - n.Minute) ? h1 : h1 + 12;
        else if (h1 is > 0 and < 7) h1 += 12;
        while (h2 * 60 + m2 <= h1 * 60 + m1 && h2 < 12) h2 += 12;
        return h1 < 24 && h2 < 24 && h2 * 60 + m2 > h1 * 60 + m1 ? (new TimeOnly(h1, m1), new TimeOnly(h2, m2)) : null;
    }

    /// <summary>"move everything on that day over to tuesday, same times", 「周一下午的事全部往后推半小时」, "everything from 3 onwards starts an hour later". They are shown and not written: none of them is named.</summary>
    private Meaning? ArWhole(Meaning read, string words, bool zh, DateTime today)
    {
        if (_arThings.Count == 0 || !ArAll.IsMatch(words) || !ArMoves.IsMatch(words)) return null;
        var except = ArExcept.Match(words) is { Success: true } but ? but.Groups["x"].Value : null;
        var to = (zh ? ArToZh : ArToEn).Matches(words).LastOrDefault();
        var target = to is null ? null : SeDayOf(to.Groups["d"].Value, today, null);
        var rest = target is null ? words : words.Remove(to!.Index, to.Length);
        var typed = AkDaysOf(rest).Select(d => d.Date).Distinct().Where(d => d != target).ToList();
        var spoken = _talkSoFar is [.., { } last] && _turnNo - last.Turn <= 3 ? AkDaysOf(last.Answer).Select(d => d.Date).Distinct().ToList() : [];
        if ((typed is [var one] ? one : typed.Count == 0 && spoken is [var ofBefore] ? ofBefore : (DateTime?)null) is not { } day) return null;
        var by = target is null ? ShiftSaid(rest) : null;
        if (target is null && by is null) return null;
        var (from, till) = (TimeOnly.MinValue, TimeOnly.MaxValue);
        if (ArAfterHour.Match(rest) is { Success: true } since && FbHourIn(since.Groups["h"].Value, new TimeOnly(15, 0)) is { } sinceHour) from = sinceHour;
        else if (Regex.Match(rest, @"\b(?<p>morning|afternoon|evening|night)\b|(?<p>上午|早上|下午|晚上)", Loose) is { Success: true } part)
            (from, till) = part.Groups["p"].Value.ToLowerInvariant() switch { "morning" or "上午" or "早上" => (TimeOnly.MinValue, new TimeOnly(12, 0)), "afternoon" or "下午" => (new TimeOnly(12, 0), new TimeOnly(18, 0)), _ => (new TimeOnly(17, 30), TimeOnly.MaxValue) };
        var now = FrameClock();
        var say = new List<string>();
        foreach (var t in _arThings.Where(t => !t.Task && (except is null || !GwNames(except, t.Name))))
        {
            var (its, start, end) = NowOf(t);
            if (its.Date != day) continue;
            if (ArTime(start) is not { } s || ArTime(end) is not { } e)
            {
                // a whole day goes along when the day does
                if (target is not { } goes || from > TimeOnly.MinValue || till < TimeOnly.MaxValue) continue;
                FtCounted(day);
                FtCounted(goes);
                _seDays.UnionWith([day, goes]);
                say.Add(zh ? $"把{FtDate(day, true)}的{t.Name}改到{FtDate(goes, true)}。" : $"Move {t.Name} on {FtDate(day, false)} to {FtDate(goes, false)}.");
                continue;
            }

            if (s < from || s >= till && till < TimeOnly.MaxValue || day == now.Date && s <= TimeOnly.FromDateTime(now)) continue;
            var (s9, e9) = by is { } shift ? (s.ToTimeSpan() + shift.Time, e.ToTimeSpan() + shift.Time) : (s.ToTimeSpan(), e.ToTimeSpan());
            if (s9 < TimeSpan.Zero || e9 >= TimeSpan.FromHours(24)) return null;
            say.Add(ArMove(t.Name, day, target ?? day.AddDays(by?.Days ?? 0), TimeOnly.FromTimeSpan(s9), TimeOnly.FromTimeSpan(e9), zh));
        }

        if (say.Count is 0 or > 8) return null;
        _arShow = _sentenceFrom;
        return ArSay(read, $"all {say.Count} of that day", null, [.. say]);
    }

    /// <summary>"the vet is a 40 min drive, block the way there", 「回来也要半小时，一起占了」, "be at the airport 2 hours before, block that too": the time in front of the thing or behind it.</summary>
    private Meaning? ArWayOf(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        var back = ArWayBack.IsMatch(words);
        var spot9 = back ? Match.Empty : ArSpot.Match(words);
        var early = spot9.Success && Regex.IsMatch(words, @"\b(?:before|early|earlier|ahead)\b|提前|早到|之前", Loose);
        if (!back && !early && !ArWayThere.IsMatch(words)) return null;
        var adds = read.Say.Select(s => s.Trim().TrimEnd('.', '。')).FirstOrDefault(s => !FbNewTask.IsMatch(s) && VerbOf(s, zh) == "add");
        if (!ArBlocks.IsMatch(words) && adds is null || read.Kind is MeaningReader.App or MeaningReader.Outside || Regex.IsMatch(words, @"\b(?:remind|leave\s+(?:at|the\s+house|home))\b|提醒|出门|出发", Loose)) return null;
        var kept = _arWay is { } lastWay && _turnNo - lastWay.Turn <= 4 ? _arWay : null;
        if ((MinutesSaid(EvDigits(words)) ?? (ArSameLong.IsMatch(words) && kept is { } k ? TimeSpan.FromMinutes(k.Minutes) : null)) is not { TotalMinutes: >= 5 and <= 300 } way) return null;
        var timed = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null }).ToList();
        var named = timed.Where(l => GwNames(words, l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList();
        // 「回来的路上也一样」, with 「看牙医的路上」 just put there: from the end of the dentist, and not of the way there
        if (back && named.All(n => ArWayWord.IsMatch(n.Name)) && (kept is { } led ? timed.FirstOrDefault(l => l.Name.Equals(led.Name, StringComparison.OrdinalIgnoreCase) && !ArWayWord.IsMatch(l.Name)) : named is [{ } there9] ? timed.FirstOrDefault(l => l.Day == there9.Day && l.Start == there9.End && !ArWayWord.IsMatch(l.Name)) : null) is { } goal) named = [goal];
        if (named.Count == 0 && kept is { } to1) named = [new MeaningLine(to1.Name, string.Empty, to1.Day, to1.Start, to1.End, false)];
        if (named.Count == 0) named = timed.Where(l => l.Name.Equals(read.Lean, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Day, l.Start)).ToList();
        if (named.Count == 0 && _leanedOn is { } lean && _turnNo - lean.Turn <= 2) named = timed.Where(l => l.Name.Equals(lean.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Day, l.Start)).ToList();
        if (named is not [{ Day: { } day, Start: { } start, End: { } end } it] || ArWayWord.IsMatch(it.Name) && !zh && adds is null) return null;
        var (from, till) = back ? (end.ToTimeSpan(), end.ToTimeSpan() + way) : (start.ToTimeSpan() - way, start.ToTimeSpan());
        if (from < TimeSpan.Zero || till >= TimeSpan.FromHours(24)) return null;
        var heard = adds is null ? null : NewName(adds, zh);
        var fits = heard is { Length: > 1 and < 40 } && ArWayWord.IsMatch(heard) && !heard.Equals(it.Name, StringComparison.OrdinalIgnoreCase) && back == ArWayBack.IsMatch(heard) && !Regex.IsMatch(heard, @"\d");
        // "wants us at the hall an hour before the concert starts for warm up": what they are there for is what it is called
        var called9 = early && heard is { Length: > 1 and < 40 } && !ArWayWord.IsMatch(heard) && words.Contains(heard, StringComparison.OrdinalIgnoreCase) && !heard.Equals(it.Name, StringComparison.OrdinalIgnoreCase) && !heard.Contains(spot9.Groups["p"].Value, StringComparison.OrdinalIgnoreCase);
        var name = fits || called9 ? heard! : zh ? back ? "回来的路上" : early ? "到" + spot9.Groups["p"].Value : "路上" : back ? "way back" : early ? "at the " + spot9.Groups["p"].Value : $"travel to {it.Name}";
        _arWay = (it.Name, day.Date, start, end, (int)way.TotalMinutes, _turnNo + 1);
        FwHour(TimeOnly.FromTimeSpan(from), TimeOnly.FromTimeSpan(till));
        FtCounted(day);
        _seDays.Add(day.Date);
        var hours = zh ? $"{TimeOnly.FromTimeSpan(from):HH\\:mm}到{TimeOnly.FromTimeSpan(till):HH\\:mm}" : $"from {TimeOnly.FromTimeSpan(from):HH\\:mm} to {TimeOnly.FromTimeSpan(till):HH\\:mm}";
        return ArSay(read, back ? "the way back, right behind it" : "the way there, right in front of it", it.Name, zh ? $"加{name}，{FtDate(day, true)}{hours}。" : $"Add {name} on {FtDate(day, false)} {hours}.");
    }

    /// <summary>"leave me a clear 45 minutes between waking up and work, shorten the nap for that", 「大扫除和看电影之间要空出一个小时，大扫除早点结束」.</summary>
    private Meaning? ArGapOf(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (_arThings.Count == 0 || !ArGap.IsMatch(words) || MinutesSaid(words) is not { TotalMinutes: >= 5 and <= 300 } gap) return null;
        var (sooner, later) = (ArEndsSooner.IsMatch(words), ArStartsLater.IsMatch(words));
        if (sooner == later) return null;
        var timed = _arThings.Where(t => !t.Task).Select(t => (Thing: t, Now: NowOf(t))).Where(x => ArTime(x.Now.Start) is not null && ArTime(x.Now.End) is not null).Select(x => (x.Thing.Name, x.Now.Day, Start: ArTime(x.Now.Start)!.Value, End: ArTime(x.Now.End)!.Value)).ToList();
        var named = timed.Where(t => GwNames(words, t.Name) || read.Say.Any(s => s.Contains(t.Name, StringComparison.OrdinalIgnoreCase))).OrderBy(t => t.Day).ThenBy(t => t.Start).ToList();
        if (named.Count is 0 or > 2 || named.Count == 2 && named[0].Day != named[1].Day) return null;
        var first = named[0];
        var next = named.Count == 2 ? named[1] : timed.Where(t => t.Day == first.Day && t.Start > first.Start && t.Name != first.Name).OrderBy(t => t.Start).FirstOrDefault();
        if (next.Name is null) return null;
        if (sooner)
        {
            var end = next.Start.ToTimeSpan() - gap;
            return end > first.Start.ToTimeSpan() && end != first.End.ToTimeSpan() ? ArSay(read, "so much is free in front of the next one", first.Name, ArMove(first.Name, first.Day, first.Day, first.Start, TimeOnly.FromTimeSpan(end), zh)) : null;
        }

        var (from, till) = (first.End.ToTimeSpan() + gap, first.End.ToTimeSpan() + gap + (next.End - next.Start));
        return till < TimeSpan.FromHours(24) && from != next.Start.ToTimeSpan() ? ArSay(read, "so much is free behind the first one", next.Name, ArMove(next.Name, next.Day, next.Day, TimeOnly.FromTimeSpan(from), TimeOnly.FromTimeSpan(till), zh)) : null;
    }

    /// <summary>"Priya's birthday is on the 3rd, can you note it and remind me the day before", 「房租最后期限是1月5号，前一天提醒我」: the thing on its day, and the reminder.</summary>
    private static readonly Regex ArDayInside = new("^[^\\p{L}\\d]*(?:那个?|对了|还有)?(?<x>[^，,。？?\\d]{1,8}?)(?:是|在)?(?<d>" + SeDayZh + ")(?:是|要|有)?(?<y>(?:过)?(?:生日|婚礼|毕业|搬家|结婚|比赛|演出|考试|面试|入职|体检|开学|满月|聚会)[^，,。？?]{0,4})(?=[，,。]|$)", Loose);
    private static readonly Regex ArNotBoth = new(@"\b(?:no\s+need|don['’]?t|do\s+not|not|without|never)\b[^,.;]{0,24}\b(?:note|put|add|pop|write|pencil|jot|enter)\b|(?:不用|别|不要|不必|无需|没必要)[^，,。]{0,4}(?:记|加|写|放)", Loose),
        // 「交房租的提醒时间改到早上九点。」, "Set the reminder for Priya's birthday to 6 pm."
        ArReminderOf = new(@"^(?<x>.{1,24}?)的提醒(?:的?时间)?(?:改到|改成|改为|设在|设到|设为|设成|定在|定到|放在|调到|挪到)(?<w>.+?)。?$|^把(?<x>.{1,24}?)的提醒(?:的?时间)?(?:改到|改成|改为|设在|设到|设为|设成|定在|定到|放在|调到|挪到)(?<w>.+?)。?$|^(?:Set|Move|Change|Make)\s+the\s+reminder(?:\s+time)?\s+(?:of|for|about)\s+(?<x>.+?)\s+(?:to|at|for)\s+(?<w>.+?)\.?$", Loose);

    /// <summary>The thing itself is to be put down as well, and not only the reminder of it.</summary>
    private static bool ArWantsBoth(string words) => ArThingToo.IsMatch(words) && !ArNotBoth.IsMatch(words);

    private Meaning? ArWithReminder(Meaning read, string words, List<MeaningLine> known, bool zh, DateTime today)
    {
        if (!ArRemindMe.IsMatch(words) || !ArEve.IsMatch(words) || !ArWantsBoth(words) || (ArDayInside.Match(words) is { Success: true } inside9 ? inside9 : ArThingOn.Match(words)) is not { Success: true } m) return null;
        if (SeDayOf(m.Groups["d"].Value, today, null) is not { } day || day <= today || AkDaysOf(words).Select(d => d.Date).Where(d => d != day).Any()) return null;
        var name = ArDueTail.Replace(m.Groups["x"].Value.Trim() + (m.Groups["y"].Success ? m.Groups["y"].Value.Trim() : string.Empty), string.Empty).Trim();
        if (name.Length < 2 || Regex.IsMatch(name, @"^(?:i|we|you|he|she|they|there)\b|我|你", Loose)) return null;
        var isTask = m.Groups["due"].Success || m.Groups["due2"].Success || ArDueWord.IsMatch(words);
        // the name as it was heard, when that is the same thing in better words (「交房租」)
        if (read.Say.Select(s => NewName(s.TrimEnd('.', '。'), zh)).FirstOrDefault(n => n is { Length: > 1 } && !ArRemindMe.IsMatch(n) && n.Contains(name, StringComparison.OrdinalIgnoreCase)) is { } better) name = better;
        if (known.Any(l => l.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(l.Name, StringComparison.OrdinalIgnoreCase))) return null;
        var eve = day.AddDays(-1);
        foreach (var d in new[] { day, eve }) { FtCounted(d); _seDays.Add(d); }
        var at = IntentFrame.AllTimes(words) is [{ AmPmUnclear: false } said] ? ArTime(said.Start) : null;
        if (at is { } hour) FwHour(hour, hour.AddMinutes(30));
        var when = at is { } h ? zh ? $"{h:HH\\:mm}到{h.AddMinutes(30):HH\\:mm}" : $" from {h:HH\\:mm} to {h.AddMinutes(30):HH\\:mm}" : zh ? "全天" : ", all day";
        // 「妈妈6号生日，帮我记上，前一天提醒我买蛋糕」: what they want to be reminded of
        var of9 = ArToRemindOf.Match(words) is { Success: true } wants9 && wants9.Groups["w"].Value.Trim() is { Length: > 1 } w9 && !ArRemindMe.IsMatch(w9) && !ArEve.IsMatch(w9) && !Regex.IsMatch(w9, @"^(?:一下|一声|就行|就好|哈|吧|啊|哦)", Loose) ? w9 : null;
        if (of9 is not null)
            return ArSay(read, "the thing, and what they want to be reminded of the day before", name,
                isTask ? zh ? $"加个任务：{name}，{FtDate(day, true)}截止。" : $"Add a task: {name}, due {FtDate(day, false)}." : zh ? $"加{name}，{FtDate(day, true)}全天。" : $"Add {name} on {FtDate(day, false)}, all day.",
                zh ? $"加{of9}，{FtDate(eve, true)}{when}。" : $"Add {of9} on {FtDate(eve, false)}{when}.");
        return ArSay(read, "the thing, and the reminder of the day before", name,
            isTask ? zh ? $"加个任务：{name}，{FtDate(day, true)}截止。" : $"Add a task: {name}, due {FtDate(day, false)}." : zh ? $"加{name}，{FtDate(day, true)}全天。" : $"Add {name} on {FtDate(day, false)}, all day.",
            zh ? $"加{name}提醒，{FtDate(eve, true)}{when}。" : $"Add {name} reminder on {FtDate(eve, false)}{when}.");
    }

    /// <summary>"can you cut the football tonight into two bits, 9 to 9.45 and then 10.15 to 11": the thing keeps the first part, the second one is new.</summary>
    private Meaning? ArTwoParts(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (!ArSplit.IsMatch(words) || ArNamed(words, known, read) is not { Day: { } day, Start: { } start } it) return null;
        var bare = known.OrderByDescending(l => l.Name.Length).Aggregate(words, (w, l) => w.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
        List<(TimeOnly From, TimeOnly Till)> two = [];
        var said = IntentFrame.AllTimes(bare).Where(t => t is { AmPmUnclear: false, EndAssumed: false }).ToList();
        if (!Regex.IsMatch(bare, @"\d\s*[ap]\.?m\b", Loose) && ArRange.Matches(bare) is { Count: 2 } ranges) { foreach (Match r in ranges) if (ArHalves(r.Groups["a"].Value, r.Groups["b"].Value, two.Count == 0 ? start : two[0].Till) is { } t) two.Add(t); }
        else if (said.Count == 2) { foreach (var t in said) if (ArTime(t.Start) is { } a && ArTime(t.End) is { } b) two.Add((a, b)); }
        if (two.Count != 2) return null;
        var days = AkDaysOf(bare).Select(d => d.Date).Distinct().ToList();
        var second = days.Count == 2 ? days.First(d => d != day.Date) : day.Date;
        FtCounted(second);
        _seDays.Add(second);
        var first = ArMove(it.Name, day, day, two[0].From, two[0].Till, zh);
        FwHour(two[0].From, two[0].Till, two[1].From, two[1].Till);
        _arSplit = (it.Name, day.Date, two[0].From, two[0].Till, _turnNo + 1);
        return ArSay(read, "one thing in two parts", it.Name, first, zh ? $"加{it.Name}，{FtDate(second, true)}{two[1].From:HH\\:mm}到{two[1].Till:HH\\:mm}。" : $"Add {it.Name} on {FtDate(second, false)} from {two[1].From:HH\\:mm} to {two[1].Till:HH\\:mm}.");
    }

    private int _arFirst, _arTimed, _arListAt;

    private static readonly Regex ArStillEnds = new(@"(?:,\s*|\b(?:but|and)\s+)?\b(?:still|also|again)\s+(?:it\s+|will\s+|should\s+|has\s+to\s+)*(?:finish(?:es|ing)?|end(?:s|ing)?)\s+(?:at|by|around)\s+(?<h>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b)?)|(?:还是|照样|仍然?|依然|照旧|照常)(?:在)?(?<h>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻)?)(?:钟)?(?:结束|下课|散|完)", Loose),
        ArToRemindOf = new(@"(?:提醒|叫)我(?:去|要|得)?(?<w>[^，,。！!\d]{2,10})(?=[，,。！!]|$)|\bremind\s+me\s+(?:(?:the\s+)?(?:day|night|evening)\s+(?:before|ahead)\s+)?to\s+(?<w>[^,.!?]{3,40}?)(?=\s+(?:the\s+)?(?:day|night|evening)\s+(?:before|ahead)|[,.!?]|$)", Loose),
        ArBothEnds = new(@"\bbetween\b.{2,60}\band\b|\bin\s+between\b|之间|中间", Loose);

    private static readonly Regex ArUntil = new(@"(?:到|至|-|–|—|~|\bto\b|\btill?\b|\buntil\b)\s*(?<e>[^到至–—~-]{1,12})$", Loose);

    /// <summary>The name in "Add X on Sunday …", 「加X，周日…」.</summary>
    private static string? ArNewName(string plain) => NewName(plain.Trim().TrimEnd('.', '。'), plain.Any(SearchTerms.IsCjk) && !Regex.IsMatch(plain, @"^\s*add\b", Loose))?.Trim();

    /// <summary>What is to be done and waits under To confirm; without a last day it is in none of the lists.</summary>
    private IEnumerable<PaThing> ArUndated() => Gate.Pending().Where(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && Field(c.Payload, "due").Length == 0)
        .Select(p => new PaThing(new ChangeTarget(p.Id, BareName(Field(p.Changes[0].Payload, "title")), DateTime.MaxValue.Date, string.Empty, string.Empty, Due: true), FrameMessages.Shown(BareName(Field(p.Changes[0].Payload, "title")))));

    /// <summary>The names of all tasks that wait.</summary>
    private List<string> ArTaskCards() => [.. Gate.Pending().Where(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd }]).Select(p => BareName(Field(p.Changes[0].Payload, "title"))).Where(n => n.Length > 1)];

    /// <summary>The hours this sentence's own rules counted: which half of the day they are in is no question.</summary>
    private HashSet<string> _arHours = [];

    private int _arHoursOf;

    /// <summary>「七点」, "7", "7:30" as an hour of the morning; null when it is none.</summary>
    private static string? ArBareMorning(string words) => FbHourIn(words.Trim() is { } w && Regex.IsMatch(w, @"^\d") ? "at " + w : words, new TimeOnly(6, 0)) is { Hour: >= 1 and <= 11 } at ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : null;

    /// <summary>An entry that was cut into two: "second bit ends at 11.15 actually" means the card of that name, and "the first half" the entry.</summary>
    private (string Name, DateTime Day, TimeOnly From, TimeOnly Till, int Turn)? _arSplit;

    /// <summary>What the student's own orders have changed at once in this talk: "undo both of those".</summary>
    private readonly List<(string Id, string Title, string Was, int Turn)> _arWritten = [];

    private static readonly Regex
        ArNicely = new(@"\b(?:can|could|would|will)\s+(?:yo)?u\s+(?:please\s+|just\s+|also\s+|maybe\s+)*(?:note|put|add|remind|move|block|pop|write|mark|make|set|change|shift|push|leave|keep|cut|split|book|pencil|stick|jot|save|pick|swap|bring|clear|free|give|fit|tick|drop|take)\b|(?:能不能|可不可以|可以|能)(?:帮|给|替)?我?[^，,。？?]{0,8}(?:记|加|挪|推|改|提醒|放|留|空|占|排|写|换|调|删|勾)", Loose),
        ArListEn = new(@"^\W*(?:(?:ok(?:ay)?|hey|hi|pls|please|right|so|and|also)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:(?:add|put|note|new|my|a\s+few|a\s+couple\s+of|some|these|more|the|this\s+week['’]?s|today['’]?s)\s+(?:(?:down|in|to)\s+)?)*(?:to-?\s?do(?:s|\s+list)?|tasks?(?:\s+list)?|things\s+to\s+do)(?:\s+(?:for|to|on)\s+[a-z\s]{2,16})?\s*[:：–-]\s*(?<l>\S.*)$", Loose),
        ArListMineEn = new(@"^\W*(?:(?:ok(?:ay)?|hey|hi|pls|please|right|so|and|also)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:add|put|stick|note|pop)\s+(?:these|this|the\s+following|a\s+few\s+things|some\s+things|three\s+things|two\s+things)?\s*(?:down\s+)?(?:to|on|onto|in)\s+(?:my|the)\s+(?:(?:to-?\s?do|task|shopping)\s+)?lists?\s*[:：–-]\s*(?<l>\S.*)$|^\W*(?:(?:things|stuff|jobs|errands|chores)\s+(?:i\s+(?:have|need|got)\s+to\s+do|to\s+(?:sort|get\s+done))(?:\s+[a-z\s]{2,16})?|(?:my\s+)?(?:errands|chores|jobs))\s*[:：–-]\s*(?<l>\S.*)$", Loose),
        ArListMineZh = new("^(?:(?:帮我|麻烦|再|给我|请|往|在|把|我的?)\\s*)*(?:(?:下面)?(?:这几个|这几件|这些|几个|几件)(?:都)?(?:加|放|记|写)(?:到|进|在)?)?(?:清单|列表|单子|代办)(?:里|上|中)?(?:再?(?:加|记|写|放)(?:上|下|一下|进)?)?(?:几个|几件|这几个|这几件|这些|一些|些|[两三四五六]个|[两三四五六]件)?(?:事情?)?\\s*[:：]\\s*(?<l>\\S.*)$", Loose),
        ArListZh = new("^(?:(?:帮我|麻烦|再|给我|请|我的?|还有)\\s*)*(?:(?:加|记|新增|添加|放)(?:几个|几件|一些|一下|些|下|上)?)?(?:待办|任务|要做的(?:事情?)?)(?:事项|清单|列表)?(?:里)?(?:再?(?:加|记|有|放)(?:上|下|一下)?)?(?:几个|几件|这几个|这几件|这些|一些|些|[两三四五]个)?(?:事情?)?\\s*[:：]\\s*(?<l>\\S.*)$", Loose),
        ArListParts = new(@"\s*(?:[,，、;；]\s*(?:and\s+|还有|以及|再)?|(?<=\S+\s\S+)\s+and\s+(?=\S+\s\S+)|还有|以及)\s*", Loose),
        ArDueEn = new(@"[\s,]*\b(?:(?:by|before|due|until|till?|for|on)\s+)+(?:the\s+(?=\d|" + SeWd + "))?(?:" + SeDayEn + @")(?:\s+(?:latest|at\s+the\s+latest))?|\s+(?:" + SeDayEn + @")\s*$|^\s*(?:" + SeDayEn + @")\s*[:-]?\s+", Loose),
        ArDueZh = new("(?:" + SeDayZh + ")(?:之前|以前|前|截止|内)?(?:要交|交|要|得)?(?:的)?", Loose),
        ArLikeIt = new(@"\b(?:just|exactly)\s+like\b|\blike\s+(?:it|that\s+one|this\s+one)\b|\b(?:the\s+same|an?\s+identical)\s+(?:thing|one)\b|一模一样|(?:一样|同样)的", Loose),
        ArMiddle = new(@"\b(?:in\s+the\s+middle|halfway|midway|half\s+way)\s+(?:of|between)\b|(?:正中间|正当中|中间(?=插|加|放|塞|排|睡|去|来))", Loose),
        ArMaybe = new(@"^\W*(?:maybe|perhaps|possibly|probably|(?:i\s+)?(?:might|may)(?:\s+(?:be|have|do|go\s+(?:to|for)))?)\s+", Loose),
        ArMaybeZh = new("^(?:可能|也许|说不定|或许|大概)(?:会|要|去)?", Loose),
        ArPutIt = new(@"\b(?:pencil|put|pop|jot|note|write|stick|add|mark|block|keep)\s+(?:it|that|this)\b|(?:先)?(?:记|写|放|加)(?:上|下|着|一下|进)", Loose),
        ArAsMaybe = new(@"[,\s]*(?:\b(?:not\s+sure(?:\s+yet)?|not\s+certain|tentative(?:ly)?|(?:pencil|put|pop|jot|note|stick|mark)\s+(?:it|that)\b.*|as\s+a\s+maybe|if\s+i\s+feel\s+like\s+it)\b.*)$", Loose),
        ArShiftZh = new("大夜班|小夜班|通宵班|早班|中班|晚班|夜班|白班", Loose),
        ArShiftEn = new(@"\b(?:early|late|morning|afternoon|evening|night|day|graveyard)\s+shift\b", Loose),
        ArSwaps = new(@"对调|互换|交换|调换|对换|\b(?:swap|switch|trade|exchange)\b", Loose),
        ArOwnLong = new(@"(?:时长|长度|时间长短|多长)(?:各自)?(?:都)?(?:不变|照旧|不动|一样)|各自(?:的)?(?:时长|长度)|\b(?:keep|same|own|leave)\b[^.;]{0,24}\b(?:lengths?|durations?)\b|\b(?:lengths?|durations?)\b[^.;]{0,16}\b(?:stay|same|unchanged|as)\b|\bas\s+long\s+as\s+(?:it|they)\b", Loose),
        ArTimedOne = new(@"\b(?:timed|scheduled)\s+one\b|\b(?:off|from|out\s+of)\s+(?:the|my)\s+calendar\b|日历(?:里|上)的?(?:那)?", Loose),
        ArBothOf = new(@"\bboth\b|\ball\s+(?:of\s+)?(?:those|them|that|this|it|the\s+changes)\b|\bthe\s+last\s+(?<n>two|three|2|3)\b|两个都|都(?:撤销|撤回|改回|还原|不改|退回)|全部?(?:撤销|撤回|改回|还原)|(?:刚才|前面)(?:那)?(?<n>两|三|几)(?:个|次|条|处)", Loose),
        ArDoneButZh = new("除了(?<x>[^，,。]{1,30}?)(?:以外|之外|外)?[，,\\s]*(?:我|其他|别的|剩下的?)*(?:全都?|都|全部)(?:已经)?(?:做|完成|弄|搞|交|写|办|搞定)(?:完|好|定|掉)?了?", Loose),
        ArDoneBut = new("除了(?<x>[^，,。]{1,30}?)(?:以外|之外|外)?[，,\\s]*(?:我)?(?:别的|其他|其它|其余|剩下|剩余|别项)的?(?:几个|所有)?(?:待办|任务|事情?|东西|作业)?(?:我)?(?:都|全都?|全部)?(?:已经)?(?:做|完成|弄|搞|交|写|办)(?:完|好|定|掉)?了?"
            + @"|\b(?:everything|all)\b[^.;]{0,50}\b(?:done|finished|completed?|ticked\s+off)\b[^.;]{0,20}?\b(?:except|apart\s+from|but|other\s+than|besides)\s+(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^,.;]{2,40})|\b(?:done|finished|completed)\s+(?:with\s+)?(?:everything|all)\b[^.;]{0,40}?\b(?:except|apart\s+from|but|other\s+than|besides)\s+(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^,.;]{2,40})"
            + @"|\b(?:except|apart\s+from|other\s+than|besides)\s+(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^,.;]{2,40}?)[,\s]+(?:everything|all\b)[^.;]{0,40}\b(?:done|finished|completed)\b|\b(?:tick|mark|check)\s+(?:off\s+)?(?:everything|all\b)[^.;]{0,40}?\b(?:except|apart\s+from|but|other\s+than|besides)\s+(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^,.;]{2,40})", Loose),
        ArDoesIt = new(@"^\W*(?:(?:yeah|yes|yep|yup|ok(?:ay)?|sure|fine|good|great|right|alright|deal|perfect|cool|i['’]?ll\s+take\s+it|that\s+works|works(?:\s+for\s+me)?)[,.!\s]*)+(?:(?:please|just|then|so|go\s+ahead\s+and)\s+)*(?:change|move|do|switch|update)\s+(?:it|that)(?:\s+(?:then|please|pls|now))?\W*$|^\W*(?:(?:好|行|可以|嗯|对|没问题|就这样|那就)[的啊吧了，,。\s]*)+(?:就)?(?:改|换|挪)(?:吧|了吧|过去吧?)\W*$", Loose),
        ArLeaves = new(@"^(?=.*(?:[\d一二三四五六日天]|\b(?:exam|class|meeting|the)\b|考|课|会))[^？?]{2,30}?(?:没问题|没事|没关系|可以|照旧|不变|不冲突|好的?)[，,\s]*(?:就)?(?:不用|别|不必|不要)(?:再)?(?:动|改|挪|管)(?:了|它)?\W*$|^[^?]{4,50}?\b(?:is|are|['’]s)\s+(?:fine|ok(?:ay)?|all\s+right|alright|good)[,.\s]+(?:so\s+|just\s+)?(?:don['’]?t\s+(?:touch|move|change)\s+(?:it|that|them)|leave\s+(?:it|that|them)(?:\s+(?:as\s+(?:it|they)\s+(?:is|are)|alone|there))?|no\s+need\s+to\s+(?:move|change|touch)\s+(?:it|that|them))\W*$", Loose),
        ArAdded = new(@"^\W*(?:(?:wait|so|ok(?:ay)?|hey|and|hmm+|um+|sorry)[,\s]+)*(?:what\s+(?:did|have)\s+(?:i|we|you)\s+(?:just\s+|only\s+)?(?:add|added|put(?:\s+(?:down|in))?|book|booked|note|noted)|what\s+was\s+(?:it\s+|that\s+|the\s+(?:last\s+)?(?:thing|one)\s+)?(?:that\s+)?i\s+(?:just\s+)?(?:added|put\s+(?:in|down)|booked))(?:\s+(?:there|now|exactly|again|just\s+now))*\W*$|^\W*(?:(?:等等|那|所以|诶|哎|咦|对了)[，,\s]*)*(?:我|咱们?|你)?(?:刚刚?|刚才)(?:到底|都)?(?:加|记|放|添|写|安排|建|新增)(?:了|的|进去|上|下)*(?:的?是)?(?:什么|啥|哪些|哪几个|哪个|哪件)(?:事情?|东西)?(?:了|啊|呢|呀|来着)*\W*$", Loose),
        ArBothHalves = new(@"(?<a>\b\d{1,2}(?:[:.]\d{2})?\s*(?<h>[ap]\.?m\b\.?))(?<w>\W+(?:(?:oh|er|um|uh|ah|actually|sorry|wait|no|nope|make\s+(?:it|that)|it['’]?s|i\s+mean)[\s,.!…-]+){1,4})(?<b>\d{1,2}(?:[:.]\d{2})?)(?![\d:.]|\s*[ap]\.?m\b|\s*(?:min|hour|hr|day|week|people|st\b|nd\b|rd\b|th\b)|\s*/\s*\d|\s*(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b)", Loose);

    /// <summary>"monday 10am... actually no, 11, for half an hour": eleven in the morning, and the half hour is counted from it.</summary>
    private static string ArHalfBoth(string said) => said.Length > 260 ? said : ArBothHalves.Replace(said, m => m.Groups["a"].Value + m.Groups["w"].Value + m.Groups["b"].Value + m.Groups["h"].Value.TrimEnd('.'));

    /// <summary>"to do: wrap presents, print the lab sheets by monday, …", 「待办加几个：洗球衣，30号之前交房租」: every one of them, and one without a day has no last day.</summary>
    private static Match ArListOf(string said) => new[] { ArListEn, ArListZh, ArListMineEn, ArListMineZh }.Select(r => r.Match(said)).FirstOrDefault(m => m.Success) ?? Match.Empty;

    /// <summary>"i have to finish the report, call the bank and get stamps, all by tuesday": what there is to do, and the one day for all of it.</summary>
    private static (List<string> Parts, string Due)? ArAllOf(string said)
    {
        if (said.Contains('\n') || said.Length > 220 || AsksByForm(said) || ArAllBy.Match(said) is not { Success: true } m) return null;
        var parts = Regex.Split(m.Groups["l"].Value, @"\s*,\s*(?:and\s+)?|\s+(?:and|&)\s+", Loose).Select(p => Regex.Replace(p.Trim(), @"^(?:to|also|then)\s+", string.Empty, Loose)).Where(p => p.Length > 1).ToList();
        return parts.Count is > 1 and < 9 && parts.All(p => ArStartsWithVerb.IsMatch(p)) ? (parts, m.Groups["due"].Value.Trim()) : null;
    }

    private static bool ArListed(string said) => ArAllOf(said) is not null || !said.Contains('\n') && said.Length <= 260 && (ArListOf(said) is { Success: true } m) && ArListParts.Split(m.Groups["l"].Value).Count(p => p.Trim().Length > 1) > 1;

    private Meaning? ArToDoList(Meaning read, string words, bool zh, DateTime today)
    {
        var typed = _seTyped is { } whole && whole.Length >= words.Length ? OneSpelling.Of(whole) : words;
        if (!ArListed(typed)) return null;
        if (!zh && ArAllOf(typed) is var (parts9, due9))
        {
            if (AkDaysOf(due9) is not [var by9] || by9.Date < today || IntentFrame.AllTimes(typed).Count > 0 || BareHourIn(typed) is not null) return null;
            FtCounted(by9.Date);
            _seDays.Add(by9.Date);
            _arListAt = _sentenceFrom;
            return ArSay(read, $"{parts9.Count} things to do, all by one day", null, [.. parts9.Select(p => $"Add a task: {p}, due {FtDate(by9.Date, false)}.")]);
        }

        var list = ArListOf(typed).Groups["l"].Value.Trim().TrimEnd('.', '。', '!', '！');
        var say = new List<string>();
        var days = new List<DateTime>();
        foreach (var part in ArListParts.Split(list).Select(p => Regex.Replace(p.Trim(), @"^(?:and|还有|以及|再)\s*", string.Empty, Loose).Trim()).Where(p => p.Length > 1))
        {
            // one with an hour is no task of a list: the reader has it
            if (IntentFrame.AllTimes(part).Count > 0 || BareHourIn(part) is not null || HourSaid.IsMatch(part)) return null;
            var on = AkDaysOf(part).Select(d => d.Date).Distinct().ToList();
            if (on.Count > 1) return null;
            var vague = on.Count == 0 ? GwVague(part) : null;
            var name = part;
            if (on.Count == 1) name = (zh && part.Any(SearchTerms.IsCjk) ? ArDueZh : ArDueEn).Replace(part, " ", 1).Trim(' ', ',', '，', '、', '-', ':');
            else if (vague is not null) name = Regex.Replace(GwMonthPart.Replace(GwNextWeek.Replace(GwThisWeek.Replace(part, " "), " "), " "), @"\b(?:by|before|in|until|some\s*time)\b\s*$|(?:之前|以前|前|内|要)$", string.Empty, Loose).Trim(' ', ',', '，');
            if (name.Length is < 2 or > 60 || on.Count == 1 && name.Length == part.Length) return null;
            DateTime? due = on.Count == 1 ? on[0] : vague;
            if (due is { } by && by < today) return null;
            if (due is { } counts) days.Add(counts);
            say.Add(zh ? $"加个任务：{name}，{(due is { } d ? FtDate(d, true) + "截止" : "没期限")}。" : $"Add a task: {name}, {(due is { } d1 ? "due " + FtDate(d1, false) : "no due date")}.");
        }

        if (say.Count is < 2 or > 9) return null;
        foreach (var d in days) { FtCounted(d); _seDays.Add(d); }
        _arListAt = _sentenceFrom;
        return ArSay(read, $"a list of {say.Count} to do", null, [.. say]);
    }

    /// <summary>「周二兽医和排练正中间插一个45分钟的午觉」: the middle of what is free between them.</summary>
    private Meaning? ArBetween(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (read.Kind != MeaningReader.Order || !ArMiddle.IsMatch(words) || MinutesSaid(words) is not { TotalMinutes: >= 5 and <= 300 } takes || HourSaid.IsMatch(words)) return null;
        var adds = read.Say.Select(s => s.Trim().TrimEnd('.', '。')).Where(s => !FbNewTask.IsMatch(s) && VerbOf(s, zh) == "add").ToList();
        if (adds is not [{ } add] || NewName(add, zh) is not { Length: > 1 } name) return null;
        var two = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null } && GwNames(words, l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).OrderBy(l => l.Day).ThenBy(l => l.Start).ToList();
        if (two is not [{ } first, { } next] || first.Day!.Value.Date != next.Day!.Value.Date) return null;
        var (from, till) = (first.End!.Value.ToTimeSpan(), next.Start!.Value.ToTimeSpan());
        if (till - from < takes) return null;
        // "in the middle of the gap", to the nearest quarter of an hour inside it
        var start = TimeSpan.FromMinutes(Math.Round((from.TotalMinutes + till.TotalMinutes - takes.TotalMinutes) / 30) * 15);
        if (start < from) start = from;
        if (start + takes > till) start = till - takes;
        var (s0, e0) = (TimeOnly.FromTimeSpan(start), TimeOnly.FromTimeSpan(start + takes));
        FwHour(s0, e0);
        FtCounted(first.Day.Value);
        _seDays.Add(first.Day.Value.Date);
        return ArSay(read, "in the middle between two", name, zh ? $"加{name}，{FtDate(first.Day.Value, true)}{s0:HH\\:mm}到{e0:HH\\:mm}。" : $"Add {name} on {FtDate(first.Day.Value, false)} from {s0:HH\\:mm} to {e0:HH\\:mm}.");
    }

    /// <summary>「把验光和周一的解剖实验课对调一下开始时间，时长各自不变」: each goes to the other's day and beginning, and lasts as long as it did.</summary>
    private string[]? ArSwapStarts(string words, List<MeaningLine> known, bool zh)
    {
        if (!ArSwaps.IsMatch(words) || !ArOwnLong.IsMatch(words)) return null;
        var two = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null } && GwNames(words, l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList();
        if (two is not [{ Day: { } d0, Start: { } s0, End: { } e0 } one, { Day: { } d1, Start: { } s1, End: { } e1 } other]) return null;
        var (till0, till1) = (s1.ToTimeSpan() + (e0 - s0), s0.ToTimeSpan() + (e1 - s1));
        if (till0 >= TimeSpan.FromHours(24) || till1 >= TimeSpan.FromHours(24)) return null;
        return [ArMove(one.Name, d0, d1, s1, TimeOnly.FromTimeSpan(till0), zh), ArMove(other.Name, d1, d0, s0, TimeOnly.FromTimeSpan(till1), zh)];
    }

    /// <summary>"maybe badminton on Wednesday 30th at 6pm, not sure yet, pencil it in as a maybe": put down like any other, "maybe" is no part of its name.</summary>
    private Meaning? ArPerhaps(Meaning read, string words, bool zh, DateTime today)
    {
        if (read.Kind == MeaningReader.Order)
        {
            var clean = read.Say.Select(s => zh ? Regex.Replace(s, "^加(?:可能|也许|说不定|或许)(?:会|要|去)?", "加") : Regex.Replace(s, @"^(Add\s+)(?:maybe|perhaps|possibly|probably)\s+", "$1", Loose)).ToList();
            return clean.SequenceEqual(read.Say) ? null : ArSay(read, "it may be, and is put down", null, [.. clean]);
        }

        if (read.Kind is not (MeaningReader.App or MeaningReader.Chat) || !ArPutIt.IsMatch(words) || AsksHow.IsMatch(words) || !(zh ? ArMaybeZh : ArMaybe).IsMatch(words)) return null;
        var bare = (zh ? ArMaybeZh : ArMaybe).Replace(ArAsMaybe.Replace(words, string.Empty), string.Empty).Trim(' ', ',', '，');
        if (AkDaysOf(bare).Select(d => d.Date).Distinct().ToList() is not [var day] || day < today) return null;
        var (name, rest) = SeParts(zh ? "加" + bare : "Add " + bare, zh);
        if (name.Length < 2 || !SeHasHour.IsMatch(rest)) return null;
        FtCounted(day);
        _seDays.Add(day);
        return ArSay(read, "it may be, and is put down", null, zh ? $"加{name}，{FtDate(day, true)}{rest}。" : $"Add {name} on {FtDate(day, false)} {rest}.");
    }

    /// <summary>"they're letting me off at 5 instead", of a shift from ten at night: five the next morning.</summary>
    private static readonly Regex ArNightSpan = new(@"\bfrom\s+(?<a>\d{1,2}(?::\d{2})?\s*pm)\s+to\s+(?<e>(?<b>\d{1,2})(?::(?<m>\d{2}))?\s*pm)\b", Loose),
        ArTypedSpan = new(@"\b(?:\d{1,2}(?::\d{2})?\s*pm)\s*(?:to|till?|until|-|–)\s*(?<b>\d{1,2})(?::\d{2})?(?!\s*(?:pm|:|\d))\b", Loose);

    private Meaning? ArNightEnd(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        // "night shift saturday 11 pm to 7", heard as "from 11 pm to 7 pm"
        if (read.Say is [{ } adds9] && VerbOf(adds9.Trim().TrimEnd('.', '。'), zh) == "add" && ArNightSpan.Match(adds9) is { Success: true } span9 && ArTime(span9.Groups["a"].Value) is { Hour: >= 18 } from9 && int.TryParse(span9.Groups["b"].Value, out var b9) && b9 is >= 1 and <= 10 && ArTypedSpan.Match(words) is { Success: true } typed9 && int.TryParse(typed9.Groups["b"].Value, out var t9) && t9 == b9)
        {
            var till9 = new TimeOnly(b9, span9.Groups["m"].Success ? int.Parse(span9.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);
            FwHour(from9, till9);
            return ArSay(read, "through the night", null, adds9[..span9.Groups["e"].Index] + till9.ToString("h:mm", CultureInfo.InvariantCulture) + " am" + adds9[(span9.Groups["e"].Index + span9.Groups["e"].Length)..]);
        }

        if (read.Say is not [{ } one] || IntentFrame.SaysHalfOfDay(words) || ChEndStays.IsMatch(words)) return null;   // 「结束不变」
        var m = Regex.Match(one.Trim(), @"^Make\s+(?<x>.+?)\s+end\s+at\s+(?<h>\d{1,2}(?:[:.]\d{2})?)\s*\.?$|^把(?<x>.+?)的?结束时间改到(?<h>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\d{2}|点(?:半|一刻|三刻)?)?)。?$", Loose);
        if (!m.Success || known.LastOrDefault(l => l.Name.Equals(m.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is not { Start: { Hour: >= 13 } start, End: { Hour: 23, Minute: 59 } } night) return null;
        if (ArHalves("0", m.Groups["h"].Value, null) is not var (_, end) || end.Hour >= 12 || end >= start) return null;
        // one entry covers one day: it ends at 23:59, and until when it was said is told
        FwHour(end, new TimeOnly(23, 59));
        _cwOver = end.ToString("HH:mm", CultureInfo.InvariantCulture);
        return ArSay(read, "of a night, so it is the next morning", night.Name, zh ? $"把{night.Name}的结束时间改到23:59。" : $"Make {night.Name} end at 23:59.");
    }

    /// <summary>「下周二夜班，晚上十一点到第二天早上七点」, heard as a move of 「晚班」: another shift, and a new one.</summary>
    private Meaning? ArOtherShift(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        var said = (zh ? ArShiftZh : ArShiftEn).Matches(words).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (said is not [var shift] || known.Any(l => l.Name.Contains(shift, StringComparison.OrdinalIgnoreCase)) || read.Say is not [{ } one] || VerbOf(one.Trim().TrimEnd('.', '。'), zh) != "move" || ChangeAsked.IsMatch(words)) return null;
        if ((zh ? ArShiftZh : ArShiftEn).Match(one) is not { Success: true } heard || heard.Value.Equals(shift, StringComparison.OrdinalIgnoreCase)) return null;
        if ((zh ? SeAloneDayZh : SeAloneDayEn).Match(words) is not { Success: true } token || SeDayOf(token.Groups["d"].Value, FrameClock().Date, null) is not { } day) return null;
        var tail = Regex.Replace(words.Remove(token.Index, token.Length).Replace(shift, string.Empty, StringComparison.OrdinalIgnoreCase), @"(?<=[到至-])(?:第二天|次日|隔天)(?:的)?|\bthe\s+next\s+(?:day|morning)\b", string.Empty, Loose).Trim(' ', ',', '，', '。', '.');
        if (!HourSaid.IsMatch(tail) || tail.Length > 40) return null;
        FtCounted(day);
        _seDays.Add(day);
        return ArSay(read, "another shift than the one that is there", shift, zh ? $"加{shift}，{FtDate(day, true)}{tail}。" : $"Add {shift} on {FtDate(day, false)} {tail}.");
    }

    private static readonly Regex SeAloneDayEn = new(@"(?:\bon\s+)?\b(?<d>" + SeDayEn + @")(?=[\s,.;!]|$)", Loose), SeAloneDayZh = new("(?<d>" + SeDayZh + ")", Loose);

    /// <summary>"and the monday before i'll take the whole day off too", heard as Sunday: the one weekday that was typed.</summary>
    private Meaning? ArDayTyped(Meaning read, string words, List<MeaningLine> known, bool zh, DateTime today)
    {
        if (read.Say is not [{ } one] || VerbOf(one.Trim().TrimEnd('.', '。'), zh) != "add" || FbNewTask.IsMatch(one.Trim()) || AkDaysOf(one).Select(d => d.Date).Distinct().ToList() is not [var heard] || SeParts(one, zh) is not ({ Length: > 1 } name, var tail)) return null;
        // "nine to twelve same as sunday": Sunday is what it is likened to
        words = ArLikeDay.Replace(words, " ");
        // a bare weekday nobody typed in this sentence is the day the question before asked of: "can i do saturday the second" (12-28)
        if (WeekdaysIn(words).Count == 0 && AkDaysOf(words).Count == 0 && Regex.IsMatch(one, @"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:周|星期|礼拜)[一二三四五六日天]", Loose) && _talkSoFar is [.., { } just9] && _turnNo - just9.Turn <= 1
            && AkDaysOf(OneSpelling.Of(just9.Said)).Select(d => d.Date).Distinct().ToList() is [var spoken9] && spoken9 != heard && spoken9.DayOfWeek == heard.DayOfWeek && spoken9 > today
            // "after that i wanna celebrate, 12 noon", behind the exam of the Friday after: the thing it leans on has that weekday itself
            && !known.Any(l => l.Day is { } its8 && its8.Date != spoken9 && its8.DayOfWeek == heard.DayOfWeek && l.Name.Equals(read.Lean?.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            FtCounted(spoken9);
            _seDays.Add(spoken9);
            return ArSay(read, "the day the question before asked of", name, zh ? $"加{name}，{FtDate(spoken9, true)}{tail}。" : $"Add {name} on {FtDate(spoken9, false)}{(tail.StartsWith(',') ? tail : Regex.IsMatch(tail, "^all\\s+day", Loose) ? ", " + tail : " " + tail)}.");
        }

        if (WeekdaysIn(words).Distinct().ToList() is not [var typed] || typed == heard.DayOfWeek || AkDaysOf(words).Select(d => d.Date).Distinct().Count() > 1 || GwBeside.IsMatch(words) || known.Any(l => GwNames(words, l.Name)) || Regex.IsMatch(words, @"\d{1,2}(?:st|nd|rd|th)\b|[号日](?!天)", Loose)) return null;
        var day = today.AddDays(((int)typed - (int)today.DayOfWeek + 7) % 7 is var ahead && ahead == 0 ? 7 : ahead);
        if (Regex.IsMatch(words, @"\bbefore\b|(?:之前|前面)的?(?:那个)?|上一个", Loose) && SeSet() is [{ } first, ..])
        {
            var back = first.Day.AddDays(-1);
            while (back.DayOfWeek != typed) back = back.AddDays(-1);
            if (back >= today) day = back;
        }

        FtCounted(day);
        _seDays.Add(day);
        return ArSay(read, "the weekday as it was typed", name, zh ? $"加{name}，{FtDate(day, true)}{tail}。" : $"Add {name} on {FtDate(day, false)}{(tail.StartsWith(',') ? tail : Regex.IsMatch(tail, "^all\\s+day", Loose) ? ", " + tail : " " + tail)}.");
    }

    private static readonly Regex
        ArFreeLong = new(@"^(?:Am\s+I\s+free|Does\s+.+?)\s+on\s+(?<d>[^,?]+?)\s+(?:from|at)\s+(?<h>\d{1,2}:\d{2})(?:,|\s+to|\s+for)?\s+(?<n>\d{1,3})\s+min(?:ute)?s?(?:\s+long)?(?:\s+clash\s+with\s+anything)?\s*\?*$|^我?(?<d>[^，,？?\d]{1,8}|\d{1,2}月\d{1,2}日)(?<h>\d{1,2}:\d{2})(?:开始)?[，,]?\s*(?<n>\d{1,3})\s*分钟有空吗[？?]?$", Loose),
        ArLikeDay = new(@"\b(?:(?:the\s+)?same\s+(?:time|times|hours?|length|slot)?\s*(?:as|like)|just\s+like|exactly\s+like|like|as)\s+(?:on\s+|the\s+|my\s+|last\s+|this\s+|for\s+)*(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?s?(?:['’]s)?\b(?:\s+(?:one|shift|slot|time|hours?))?|(?:跟|和|像|同|照)(?:着)?(?:这|那|上|本)?(?:个)?(?:周|星期|礼拜)[一二三四五六日天](?:的|那[天次个]|时间|时候|点)*(?:一样|相同|差不多|同样|来)", Loose),
        ArWeekdayBeside = new(@"(?<=\d{1,2}月\d{1,2}[日号])[，,]?\s*[（(]?(?:周|星期|礼拜)[一二三四五六日天][）)]?|\b(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?,?\s+(?=\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose),
        ArByHour = new(@"^(?<a>Add\s+.+?)\s+by\s+(?<h>\d{1,2}(?::\d{2})?)\s*(?<p>[ap]m)?\s+(?<d>on\s+.+?)\s*\.?$", Loose),
        ArTaskDue = new(@"^(?<add>加个任务[：:]\s*)?(?<x>[^，,。]{2,24})[，,]\s*(?<d>[^，,。]{2,12}?)(?:之前|前)?(?:截止|到期|交|完成)。?$|^(?<add>Add\s+a\s+task:\s*)?(?<x>[^,.]{2,40}),\s*due\s+(?<d>[^,]{2,24}?)\.?$", Loose),
        ArMarks = new(@"^Mark\s+(?<x>.+?)\s+as\s+done\s*\.?$|^(?<x>.+?)做完了。?$", Loose);

    /// <summary>A word of this name was said, in either language.</summary>
    private static bool ArSaysOf(string words, string name) => GwNames(words, name) || FbNames(words, name)
        || (name.Any(SearchTerms.IsCjk) ? name.Any(c => SearchTerms.IsCjk(c) && !"的了一二三四五六七八九十交做写还完".Contains(c) && words.Contains(c)) || !words.Any(SearchTerms.IsCjk)
            : Regex.Matches(name, "[A-Za-z]{3,}").Any(w => Regex.IsMatch(words, $@"\b{Regex.Escape(w.Value[..Math.Min(4, w.Length)])}", Loose)) || words.Any(SearchTerms.IsCjk));

    /// <summary>What a small model adds of its own to a plain sentence: a weekday that does not agree with the date it counted, "by 11" for the hour of an entry, a second task as done that nobody named.</summary>
    private Meaning? ArTidied(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        var typedDays = WeekdaysIn(words).ToHashSet();
        List<string> say = [.. read.Say.Select(s => ArWeekdayBeside.Replace(s, m => WeekdaysIn(m.Value).Any(typedDays.Contains) ? m.Value : m.Value.EndsWith('）') && !m.Value.Contains('（') ? "）" : m.Value.EndsWith(')') && !m.Value.Contains('(') ? ")" : string.Empty))];
        // "remind myself to sleep by 11 the night before, make it an entry"
        if (Regex.IsMatch(words, @"\b(?:night|evening|tonight)\b|晚", Loose)) say = [.. say.Select(s => ArByHour.Match(s.Trim()) is { Success: true } by && !FbNewTask.IsMatch(s) ? $"{by.Groups["a"].Value} {by.Groups["d"].Value} at {by.Groups["h"].Value} {(by.Groups["p"].Success ? by.Groups["p"].Value : "pm")}." : s)];
        // "paid the hostel fee and returned the book", heard as the book and the lab report
        if (say.Count > 1 && say.All(s => ArMarks.IsMatch(s.Trim())) && say.Where(s => ArSaysOf(words, ArMarks.Match(s.Trim()).Groups["x"].Value.Trim())).ToList() is { Count: > 0 } named && named.Count < say.Count)
        {
            NoteMeant("only what was named is done: " + string.Join(" // ", named));
            say = named;
        }

        if (!zh) say = [.. say.Select(s => VerbOf(s.Trim().TrimEnd(ArDots), false) == "add" ? EvPlainly(s) : s)];   // Everyday.cs
        // 「给房东打电话那个周日之前」, written as 「给房东打电话，周日截止。」 or as the task once more: its last day
        if (say is [{ } dueOf] && ArTaskDue.Match(dueOf.Trim()) is { Success: true } dueTo && (!dueTo.Groups["add"].Success || Regex.IsMatch(words, @"那个|这个|那件|这件|\b(?:the|that)\b.{1,30}\bone\b", Loose) && !Regex.IsMatch(words, @"\b(?:put|add|write|jot)\b.{0,30}\b(?:in|down|too|as\s+well)\b|\badd\b|\bevery\s+month\b|每个?月", Loose)) && known.Where(l => l.Due || l.TaskCard).Select(l => l.Name).Concat(ArTaskCards()).FirstOrDefault(n => n.Equals(dueTo.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } itsTask && SeDayOf(dueTo.Groups["d"].Value.Trim(), FrameClock().Date, null) is { } dueDay && !Regex.IsMatch(words, @"\b(?:another|new|also\s+add|one\s+more)\b|再加|另加|新加|还要加", Loose))
        {
            FtCounted(dueDay);
            _seDays.Add(dueDay);
            _seOwn = _sentenceFrom;
            say = [zh ? $"把{itsTask}改到{FtDate(dueDay, true)}。" : $"Move {itsTask} to {FtDate(dueDay, false)}."];
        }

        // 「提醒时间定在早上九点」, with a card 「交房租提醒」 there: the reminder is a card of its own
        say = [.. say.Select(s => ArReminderOf.Match(s.Trim()) is { Success: true } of && known.LastOrDefault(l => l.Name.Equals(of.Groups["x"].Value.Trim() + "提醒", StringComparison.OrdinalIgnoreCase) || l.Name.Equals(of.Groups["x"].Value.Trim() + " reminder", StringComparison.OrdinalIgnoreCase)) is { } itsOwn
            ? s.Any(SearchTerms.IsCjk) && !Regex.IsMatch(s, "^(?:set|move|change|make)", Loose) ? $"把{itsOwn.Name}改到{of.Groups["w"].Value}。" : $"Move {itsOwn.Name} to {of.Groups["w"].Value}." : s)];
        if (say.SequenceEqual(read.Say)) return null;
        NoteMeant("tidied: " + string.Join(" // ", say));
        return read with { Say = say };
    }

    /// <summary>"undo both of those": the last changes of this talk, the written ones and those that only wait.</summary>
    private async Task<ChatReply?> ArUndoBothAsync(string words, CancellationToken ct)
    {
        if (ArBothOf.Match(words) is not { Success: true } both) return null;
        var most = both.Groups["n"].Value.ToLowerInvariant() switch { "three" or "3" or "三" => 3, "几" => 9, "" when !Regex.IsMatch(both.Value, @"both|两", Loose) => 9, _ => 2 };
        var waits = Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate or BuiltinTools.TargetTasksUpdate }]).Select(p => (p.Id, Title: BareName(Field(p.Changes[0].Payload, "title") ?? string.Empty)))
            .Select(p => (p.Id, p.Title, Was: string.Empty, _talkSoFar.LastOrDefault(t => (t.Answer ?? string.Empty).Contains(FrameMessages.Shown(p.Title), StringComparison.OrdinalIgnoreCase)).Turn)).ToList();
        var all = _arWritten.Where(w => Gate.Get(w.Id) is { Status: ProposalStatus.Approved, UndoneAt: null }).Concat(waits).Where(w => w.Title.Length > 0 && _turnNo - w.Turn <= 8).OrderByDescending(w => w.Turn).Take(most).ToList();
        if (all.Count < 2) return null;
        var there = await PaAllAsync(ct).ConfigureAwait(false);
        var told = new List<string>();
        foreach (var (id, title, was, _) in all)
            if (was.Length > 0 && Gate.Undo(id) is { Ok: true, Left: 0 }) told.Add(FrameMessages.PutBack(title, was));
            else if (was.Length == 0 && Gate.Reject(id).Ok) told.Add(FrameMessages.T430(title, there.Where(a => !a.Waits && a.Name.Equals(title, StringComparison.OrdinalIgnoreCase)).Select(a => WhenShown(a.At)).FirstOrDefault() ?? string.Empty));
        if (told.Count == 0) return null;
        (_lastAtOnce, _lastChange, _changeWhen, _changeAsk, _lastRevised, _cardShown) = (null, null, null, null, null, null);
        _withLast.Clear();
        _movedBefore.Clear();
        _arWritten.RemoveAll(w => all.Any(a => a.Id == w.Id));
        if (CurrentFrame is { PendingChange: not null }) _frame = null;
        NoteMeant($"{told.Count} changes of this talk are taken back");
        return FrameReply(string.Join("\n", told));
    }

    /// <summary>「我刚刚加了什么来着」: the cards of the last sentences, and what came of them.</summary>
    private string? ArJustAdded()
    {
        var made = _madeAll.Where(m => _turnNo - m.Turn <= 8).OrderByDescending(m => m.Turn).Select(m => Gate.Get(m.Id)).OfType<Proposal>().Where(p => p.Status == ProposalStatus.Pending || p is { Status: ProposalStatus.Approved, UndoneAt: null }).DistinctBy(p => p.Id).ToList();
        var newest = Gate.Pending().Where(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd }]).ToList();
        if (made.Count == 0) made = [.. newest.TakeLast(1)];
        if (made.Count == 0) return null;
        return string.Join("\n", made.Take(3).SelectMany(p => Planned([p]).Select(i => p.Status == ProposalStatus.Pending ? FrameMessages.T473(CwLine(i)) : FrameMessages.T474(CwLine(i)))));
    }

    /// <summary>"no due date after all", of a task that is there: it stays, and its last day goes. The student's own order is written at once, with its way back.</summary>
    private async Task<ChatReply?> ArNoDueAsync(TaskItem task, string message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(task.Due) || !TaskDue.TryParse(task.Due, out var oldDay, out var oldAt)) return FrameReply(FrameMessages.T471(task.Title));
        var was = FrameMessages.DueWhen(oldDay.ToDateTime(TimeOnly.MinValue), oldAt?.ToString("HH:mm", CultureInfo.InvariantCulture));
        var none = PromptLanguage.A("没有截止日期", "no deadline", "tiada tarikh akhir");
        foreach (var waiting in Gate.Pending().Where(p => p.Changes is [{ Target: BuiltinTools.TargetTasksUpdate } c] && IdOf(c.Payload) == task.Id).ToList()) Gate.Reject(waiting.Id);
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = task.Id, ["title"] = task.Title, ["due"] = string.Empty, ["level"] = task.Level, ["reason"] = "changed in the chat", ["was"] = new Dictionary<string, string?> { ["due"] = task.Due },
        });
        var code = PromptLanguage.Code;
        var summary = $"{PromptLanguage.L("来自对话", "From the chat")}（{AnswerDates.Stamp(DateTime.Now, code: code)}）\n" + PromptLanguage.L("原文：", "Text: ") + Typed(message) + "\n"
            + PromptLanguage.L($"截止：原来 {was}，现在不设", $"Due: was {was}; now none", $"Tarikh akhir: asalnya {was}; kini tiada");
        var proposal = ((ApprovalGate)Gate).Propose(PromptLanguage.L($"修改任务：{task.Title}", $"Change task: {task.Title}", $"Ubah tugas: {task.Title}"), summary, BuiltinTools.TargetTasksUpdate, payload);
        await Sandbox.AppendThoughtAsync($"staged a task change (typed) -> {proposal.Id}", ct).ConfigureAwait(false);
        if (Gate.Get(proposal.Id)?.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.TaskNotStaged(task.Title));
        if (!Ordered(message) || !WriteAtOnce(proposal.Id, task.Title, was, none))
        {
            _cardShown = (proposal.Id, task.Title, was, none, true, _ => Task.CompletedTask, _turnNo);
            return FrameReply(FrameMessages.T472(task.Title, was));
        }

        return FrameReply(FrameMessages.T470(task.Title, was));
    }
}

public static partial class FrameMessages
{
    /// <summary>What was put down last, and it still waits.</summary>
    public static string T473(string line) => PromptLanguage.A($"刚才放进待确认的：{line}。还没写进去，点「{InterfaceNames.Confirm}」才会写。", $"The last one put under To confirm: {line}. It is written once you click \"{InterfaceNames.Confirm}\".", $"Yang terakhir dimasukkan ke Pengesahan: {line}. Ia ditulis setelah anda klik \"{InterfaceNames.Confirm}\".");

    public static string T474(string line) => PromptLanguage.A($"刚才加的：{line}，已经写进去了。", $"The last one added: {line}. It is written already.", $"Yang terakhir ditambah: {line}. Ia sudah ditulis.");

    /// <summary>"yeah change it", behind the change that was written already.</summary>
    public static string T475(string title, string now) => PromptLanguage.A($"已经改好了：「{Shown(title)}」现在是 {now}。", $"It is changed already: \"{Shown(title)}\" is now on {now}.", $"Ia sudah diubah: \"{Shown(title)}\" kini pada {now}.");

    /// <summary>A task has no last day any more; written, with the way back.</summary>
    public static string T470(string title, string was) => PromptLanguage.A($"已改好：「{Shown(title)}」不设截止了（原来是 {was}）。改错了就点卡片上的「撤销」，或者说「撤销」。", $"Done: \"{Shown(title)}\" has no deadline now (it was {was}). If that is wrong, press \"{InterfaceNames.UndoOne}\" on the card, or say \"undo\".",
        $"Siap: \"{Shown(title)}\" tiada tarikh akhir sekarang (asalnya {was}). Jika itu salah, tekan \"{InterfaceNames.UndoOne}\" pada kad, atau taip \"undo\".");

    public static string T471(string title) => PromptLanguage.A($"「{Shown(title)}」本来就没有截止日期，没有改。", $"\"{Shown(title)}\" has no deadline already. Nothing changed.", $"\"{Shown(title)}\" memang tiada tarikh akhir. Tiada apa-apa yang berubah.");

    public static string T472(string title, string was) => PromptLanguage.A($"已放进待确认：「{Shown(title)}」不设截止（原来是 {was}）。确认以后才会变。", $"To confirm: \"{Shown(title)}\" without a deadline (it was {was}). It changes only after you confirm.",
        $"Untuk disahkan: \"{Shown(title)}\" tanpa tarikh akhir (asalnya {was}). Ia berubah hanya selepas anda sahkan.");
}
