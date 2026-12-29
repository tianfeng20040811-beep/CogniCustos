using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Everyday sentences, the last part (12-28, own talks asked of both built-in models): a journey is over when one gets there, a part of the day kept for something, a visit of some days,
/// "moved from 6 to 7, put it in", 「看完牙顺便去拿眼镜」, a message to the one just named.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string
        EvPartDayEn = @"(?:the\s+|that\s+|my\s+)?(?:whole\s+|entire\s+)?(?<p>morning|afternoon|evening)",
        EvAnHour = @"\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?";

    private static readonly Regex
        EvRide = new(@"\b(?:bus|coach|train|flight|plane|ferry|boat|tickets?)\b|^(?:去|回|坐|飞)(?!.*接)|车票|大巴|巴士|火车|高铁|动车|飞机|航班|机票|船票|轮船", Loose),
        EvGetsThere = new(@"^\W*(?:(?:it|that|we|i|the\s+(?:bus|train|flight|ferry|coach))\s+)?(?:(?:should|will|would)\s+)?(?:gets?|arrives?|lands?|reach(?:es)?|be)\s*(?:there|in|here|into\s+[a-z]+|[a-z]+)?\s*(?:at|by|around|about|round)?\s*(?:about\s+|around\s+)?(?<h>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?|ish)?)\W*$"
            + "|^(?:大概|大约|差不多|预计|应该)*(?:是|在)?(?<h>(?:" + SpokenTimes.Period + @")?[零一二两三四五六七八九十\d]{1,3}[点:：](?:半|一刻|三刻|[零一二三四五六七八九十\d]{1,3}分?)?)(?:左右|前后|多)?(?:就|会|能|才)?(?:到(?:那边|那里|那儿|站)?|抵达|下车|落地)[了吧。！\s]*$", Loose),
        EvMovesTo = new(@"^(?:Move\s+(?<x>.+)\s+to\s+(?<h>[^,.]+)|把(?<x>.+?)改到(?<h>[^，。]+))[.。]?$", Loose),
        EvEndsTo = new(@"^(?:Make\s+(?<x>.+?)\s+end\s+at\s+(?<h>[^,.]+)|把(?<x>.+?)的结束时间改[到成](?<h>[^，。]+))[.。]?$", Loose),
        EvFromToMoved = new(@"\b(?:moved|changed|shifted|pushed|switched|rescheduled)\s+(?:back\s+|forward\s+|up\s+)?from\s+(?<a>" + EvAnHour + @")\s+to\s+(?<b>" + EvAnHour + @")(?=\s|[,.;]|$)|从(?<a>[^，,。从到]{1,8}?[点:：][^，,。从到]{0,4})(?:改|挪|推|调|换)(?:到|成|为|至)(?<b>[^，,。]{1,8}?[点:：](?:半|一刻|三刻|\d{1,2}分?)?)", Loose),
        EvKeepsFor = new(@"\b(?:block|keep|reserve|save|set\s+aside|leave)\s+(?:out\s+|off\s+)?" + EvPartDayEn + @"\s+(?:free\s+)?(?:for|to)\s+[a-z]|(?<p>上午|早上|下午|晚上)(?:的?时间)?(?:都|就)?(?:先)?(?:留给|留着|留来|空给|空着|拿来|用来|腾给|腾来)", Loose),
        EvPlainAdd = new(@"^(?:Add\s+(?<x>.+?)\s+on\s+(?<d>[^,.]+?)(?:,|\s+in\s+the|\s+at)?\s*(?:the\s+)?(?:whole\s+)?(?:morning|afternoon|evening|night|all\s+day|day)?|加(?<x>[^，]+?)，(?<d>[^，。]+?)\s*(?:的)?(?:上午|早上|下午|晚上|全天|整天)?)[.。]?$", Loose),
        EvRenamesAnd = new(@"^把(?<x>.+?)的名字改成\k<x>(?:和|、|及|跟|顺便|再)(?<y>[^。]+)[。]?$|^Rename\s+(?<x>.+?)\s+to\s+\k<x>\s+(?:and|\+|&)\s+(?<y>[^.]+)\.?$", Loose),
        EvNamesIt = new(@"名字|名称|标题|改名|叫(?:做|成)?|\b(?:re)?name\b|\bcall(?:ed)?\b|\btitle\b", Loose),
        EvThenDoes = new(@"顺便|顺路|顺道|然后|接着|之后|以后|完.{0,4}(?:去|再|就|拿|买|取)|再去|\b(?:then|after|afterwards|on\s+(?:the|my)\s+way|right\s+behind)\b|\band\s+(?:also\s+)?(?:get|pick|buy|go|drop|collect)\b", Loose),
        EvComesAlong = new(@"也来|也去|也会来|一起来|一起去|跟着来|在路上|(?:['’]s|\bis|\bare)\s+on\s+(?:the|his|her|their)\s+way\b|\b(?:coming|comes|joining|joins|tagging|along|with\s+(?:me|us))\b", Loose),
        EvOnlineNow = new(@"(?:改|变|换|转)(?:成|到|为|在)?了?(?:线上|网课|网上)|(?:线上|网上)(?:开|上|进行)|\b(?:moved?|switched|changed|turned|gone|went|goes|going|held|happening|done|its|it['’]?s|is|now|be)\s+(?:just\s+)?(?:now\s+)?(?:to\s+)?(?:being\s+)?online\b", Loose),
        EvElsewhere = new(@"^Move\s+(?<x>.+?)\s+to\s+(?:another\s+place|a\s+(?:different|new)\s+place|online|an?\s+online\s+(?:meeting|call))\.?$|^把(?<x>.+?)(?:改|换|移|挪)到(?:另一个地方|别的地方|其他地方|线上|网上)。?$", Loose),
        EvDayOnly = new(@"^(?:Move\s+(?<x>.+?)\s+to\s+(?<d>[^,.]+)|把(?<x>.+?)改到(?<d>[^，。]+))[.。]?$", Loose),
        EvWhenOver = new("(?<v>[\u4e00-\u9fff])完(?<o>[\u4e00-\u9fff]{1,2}?)(?:以后|之后|后)?(?=[，,]?(?:就|再|去|接着|然后|马上|直接))", Loose),
        EvBeforeWhat = new(@"\bbefore\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{2,40})|(?<x>[^，,。？?\n]{1,12}?)(?:之前|以前|前)[，,]?(?:我)?(?:得|要|必须|需要|记得|先)", Loose),
        EvAsksBefore = new(@"^(?<d>(?:\d{4}年)?\d{1,2}月\d{1,2}[日号])[，,\s]*(?:周[一二三四五六日天])?\s*(?:之前|以前|前)(?:还)?有(?:什么|哪些)(?:安排|事)？?$|^What\s+(?:else\s+)?is\s+on\s+before\s+(?<d>\d{1,2}\s+[a-z]+|[a-z]+\s+\d{1,2})\??$", Loose),
        EvBackEn = new(@"^\W*(?:(?:and|then|ok(?:ay)?|also)\W+)*(?:(?:the\s+|my\s+|our\s+)?(?:way\s+back|return(?:\s+(?:trip|bus|train|flight|ferry))?|back)|(?:we|i)(?:['’]?(?:re|m|ll))?\s+(?:am\s+|are\s+|will\s+)?(?:be\s+)?(?:com(?:ing|e)|head(?:ing)?|get(?:ting)?|go(?:ing)?|return(?:ing)?)(?:\s+back|\s+home)?|returning|coming\s+(?:back|home))\s+(?:is\s+)?(?:home\s+)?(?:on\s+)?(?<d>(?:(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*)?|(?:next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day))(?:[,\s]+(?:(?:at\s+)?(?<same>(?:the\s+)?same\s+(?:time|hour))|(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)))\W*$", Loose),
        EvBackZh = new("^(?:(?:然后|再|还有|那)[，,\\s]*)*(?<d>(?:(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天]))(?:的)?(?:(?<same>同一?个?时间|一样的?时间|老时间|同时间)|(?<h>[^，,。]{2,10}?[点點:：](?:半|一刻|三刻|[零一二三四五六七八九十\\d]{1,3}分?)?))(?:的(?:船|车|票|飞机|航班))?(?:再)?(?:回来|返程|回程|回去|坐回来)[了吧。\\s]*$", Loose),
        EvNoteIn = new(@"^(?<a>加[^，]+，.+?)[，,]\s*(?:备注|注明|附注)(?:写|是|：|:)?(?<m>[^，。]+)[。]?$|^(?<a>Add\s+.+?),\s*(?:with\s+(?:the|a)\s+)?note:?\s+(?<m>[^.]+)\.?$", Loose),
        EvBeforeIt = new(@"^Add\s+(?<x>.+?)\s+right\s+before\s+(?<y>.+?)\.?$|^加(?<x>[^，]+)，紧[接挨]着?在(?<y>.+?)(?:的)?(?:前面?|之前)。?$", Loose),
        EvMustBefore = new(@"\b(?:need|have|got|gotta|must|supposed)\s*(?:to\b)?.{2,60}\bbefore\b|^\W*(?:(?:also|and|oh|then|pls|please|ok(?:ay)?|btw|later)\W+)*(?:buy|get|grab|print|pick\s+up|finish|book|return|pack|charge|bring|submit|prepare|read|review|check|order|renew|collect|wash|clean|email|text|call|pay|revise|practi[cs]e)\b.{2,50}\bbefore\b|(?:得|要|必须|需要).{1,20}(?:之前|以前|前)|(?:之前|以前|前)(?:得|要|必须|需要|记得)", Loose),
        EvVisitEn = new(@"^\W*(?:my\s+)?(?<w>(?:mum|mom|dad|mother|father|parents|folks|family|sister|brother|cousins?|aunt(?:ie|y)?|uncle|gran(?:dma|dpa|ny)?|friends?|roommate|[A-Z]?[a-z]{2,12})(?:\s+and\s+(?:my\s+)?(?:mum|mom|dad|sister|brother|aunt(?:ie|y)?|uncle|cousins?|gran(?:dma|dpa|ny)?|[A-Z]?[a-z]{2,12}))?)\s+(?:(?:is|are|r|will\s+be|will)\s+)?(?:coming|comes?|visiting|visits?|staying|stays?|arriving|arrives?|here|in\s+town|over)\b(?<r>.{0,30}?)\b(?:on|from)\s+(?<a>(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*)?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b.{0,24}?\b(?:till|until|til|to|through)\s+(?<b>(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*)?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\W*$", Loose),
        EvVisitZh = new("^(?:我)?(?<w>爸妈|爸爸妈妈|妈妈?|爸爸?|家里人|家人|奶奶|爷爷|外婆|外公|表?[哥姐弟妹]{1,2}|姑姑|舅舅|阿姨|朋友|同学|[^，,。\\s的是在]{2,3})(?:要|会)?(?<a>(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天])(?:要|会)?(?:过来|来|到|上来|下来)(?:玩|看我|住|找我)?(?:[，,\\s]*(?:待|住|呆|玩|留|一直)到(?<b>(?:(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天])))(?:才)?(?:走|回去|回)?[。\\s]*$"
            + "|^(?:我)?(?<w>爸妈|爸爸妈妈|妈妈?|爸爸?|家里人|家人|奶奶|爷爷|外婆|外公|表?[哥姐弟妹]{1,2}|姑姑|舅舅|阿姨|朋友|同学|[^，,。\\s的是在]{2,3})(?:要|会)?(?<a>(?:(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天]))(?:到|至|[-~～])(?<b>(?:(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天]))(?:要|会)?(?:过来|来|上来|下来)(?:玩|看我|住|找我)?[。\\s]*$", Loose),
        EvHimEn = new(@"\b(?<v>write|drop|text|shoot|send|tell|ask|message|msg|email|mail)\s+(?:him|her|them)\b", Loose),
        EvHimZh = new("(?<v>给|跟|问|告诉|发给|写给)(?:他|她|老师)(?!们)", Loose),
        EvTeacherTold = new(@"^(?<n>[^。\n]{2,14}?)(?:。|\.\s+(?:The\s+(?:material|plan)|Bahan))", Loose),
        EvNotHanded = new(@"^(?:其实|不过|但是?|可是|只是|哦|啊|等等|嗯|[，,\s])*(?:还没有?|没有?)(?:交|提交|还|寄|发)(?:出去|上去)?(?:呢|呀|啊)?[。！!\s]*$|^(?:其实|不过|但是?|哦|啊|等等|嗯|[，,\s])*(?:还没有?|没有?)(?:交|提交|还|寄|发)(?:出去)?(?:呢|呀|啊)?[，,\s].{0,14}(?:写完|做完|弄完|写好|做好)|(?:只是|就是|只)(?:写完|做完|弄完|写好|做好)了?[，,\s]*(?:还没有?|没有?)(?:交|提交)"
            + @"|\b(?:have\s*n[o'’]?t|haven['’]?t|havent|didn['’]?t|didnt|did\s+not|not)\s+(?:actually\s+|really\s+)?(?:handed|hand|submitted|submit|turned|turn|sent|returned)\b.{0,30}\b(?:yet|just|only)\b|\b(?:just|only)\s+(?:finished|done)\s+(?:writing|with|it)\b.{0,30}\b(?:not|have\s*n['’]?t|havent)\s+(?:handed|submitted|sent|turned)", Loose),
        EvKeptLate = new(@"^(?!.*(?:改|挪|换|推|备注)).{2,60}[，,。；;\s](?:先|就)?(?:别删|不删|不用删|不要删|留着)(?:了|吧|它|掉)*[。！!\s]*$|^(?!.*\b(?:move|change|note|remind|but\s+(?:move|change|add))\b).{4,70}[,.;\s]\s*(?:so\s+|please\s+|pls\s+)?(?:leave|keep)\s+it(?:\s+(?:in|there|on|then|please|pls))?\s*[.!]*$|^(?!.*\b(?:move|change|note|remind)\b).{4,70}[,.;\s]\s*(?:so\s+|please\s+|pls\s+)?(?:do\s*n[o'’]?t|dont)\s+(?:delete|remove|cancel)\s+it(?:\s+(?:yet|then|please|pls))?\s*[.!]*$", Loose),
        EvNthDayAny = new(@"第(?<n>[一二两三四五六七]|[1-7])(?:天|晚|个晚上)|(?<l>最后一[天晚])|\b(?:the\s+|their\s+|on\s+)*(?<n>first|second|third|fourth|fifth)\s+(?:day|evening|morning|night|afternoon)\b|\bday\s+(?<n>one|two|three|four|five|[1-5])\b|\bthe\s+(?<l>last)\s+(?:day|evening|morning|night)\b", Loose),
        EvAfterHour = new(@"以后|之后|以後|後|\bafter\b|\blater\b|\bpast\b", Loose),
        EvAnyTest = new(@"^(?:有|什么|任何|有没有|要)*(?:考试?|测验|测试|小测验?|考)$|^(?:there\s+)?(?:an?\s+|any\s+|the\s+)?(?:tests?|exams?|quiz(?:zes)?|assessments?)$", Loose),
        EvTestWord = new(@"小测|测验|测试|考试|考核|\b(?:quiz|test|exam|mid[\s-]?term|assessment)", Loose);

    /// <summary>The reading was put right here, and no later part changed it.</summary>
    private int _evEnd = -9;

    /// <summary>An hour said without its half, of a thing that is in no calendar yet: one to six in the afternoon, ten and eleven in the morning, seven to nine as the thing is.</summary>
    private static TimeOnly? EvUsualHalf(string hour, bool zh, string name) => EvHourOf(hour, zh, new TimeOnly(12, 30)) is not { } late ? null
        : late.Hour is 22 or 23 ? EvHourOf(hour, zh, new TimeOnly(9, 0)) : late.Hour is 0 ? EvHourOf(hour, zh, new TimeOnly(11, 0)) : late.Hour is >= 19 and <= 21 && HalfByThing.IsByDay(name) ? EvHourOf(hour, zh, new TimeOnly(6, 30)) : late;

    private static int EvNo(string n) => n.ToLowerInvariant() switch { "first" or "one" or "一" or "1" => 1, "second" or "two" or "二" or "两" or "2" => 2, "third" or "three" or "三" or "3" => 3, "fourth" or "four" or "四" or "4" => 4, "fifth" or "five" or "五" or "5" => 5, "六" or "6" => 6, "七" or "7" => 7, _ => 0 };

    /// <summary>「去槟城的大巴」 is 「从槟城回来的大巴」 on the way back, 「去槟城」 「从槟城回来」.</summary>
    private static string EvWayBack(string name)
    {
        var from = "从" + name[1..];
        return Regex.Match(from, "的(?:船|车|票|飞机|航班|大巴|巴士|火车|高铁|动车|渡轮|机票|车票|船票)$") is { Success: true } by ? from[..by.Index] + "回来" + by.Value : from + "回来";
    }

    /// <summary>A sentence that takes up who was just named, or says a visit of some days, written out in full.</summary>
    private string? EvHeadEnd(string s, bool zh)
    {
        if (s.Length > 110 || s.Contains('\n')) return null;
        // "can you write him a line asking …", 「帮我给他写句话」, behind the name of the lecturer: the name stands there
        if (_talkSoFar is [.., { } last] && _turnNo - last.Turn <= 1 && EvOfTeacher.IsMatch(last.Said + "\n" + last.Answer) && EvTeacherTold.Match(last.Answer ?? string.Empty) is { Success: true } told && (zh ? EvHimZh : EvHimEn).Match(s) is { Success: true } him && !(zh ? EvHimZh : EvHimEn).IsMatch(s[(him.Index + him.Length)..]))
            return s[..him.Index] + him.Groups["v"].Value + (zh ? string.Empty : " ") + told.Groups["n"].Value.Trim() + s[(him.Index + him.Length)..];
        // "ok cancel it", 「不要了」, right behind the one card that was just told of: it goes, and it can be fetched back
        if (s.Length <= 30 && EvDropsIt.IsMatch(s.Trim()) && CwCards(3) is [{ } drops] && _talkSoFar is [.., { Answer: { Length: > 0 } toldLast } justTold] && _turnNo - justTold.Turn <= 1 && toldLast.Contains(drops.Name, StringComparison.OrdinalIgnoreCase) && !FrameMessages.LedToDelete(toldLast)
            && !(_lastAtOnce is { } written && written.Turn >= justTold.Turn) && !(_cardShown is { } shownNow && shownNow.Turn >= justTold.Turn) && CurrentFrame is not { Waiting: not "none" })
        {
            Log?.Invoke("the card that was just told of is dropped");
            return _ownHead = zh ? $"不要{drops.Name}这张卡片了" : $"Drop the card {drops.Name}";
        }

        // "we land around 11", 「大概十一点到」, right behind the card of a journey: that is when it is over
        if (s.Length <= 40 && EvGetsThere.Match(s.Trim()) is { Success: true } landsAt && CwCards(2).Where(c => c.Item is { Kind: "block", Start: not null, End: not null }).ToList() is [{ Item: { Start: { } off, End: not null } way } rideCard] && EvRide.IsMatch(rideCard.Name)
            && EvHourOf(Regex.Replace(landsAt.Groups["h"].Value.Trim(), @"\s*ish$", string.Empty, Loose), zh, off) is { } about && (about > off ? about : about.AddHours(12)) is var landed && landed > off && landed.ToTimeSpan() - off.ToTimeSpan() >= TimeSpan.FromMinutes(10))
        {
            FwHour(off, landed);
            var on = way.Day.ToDateTime(TimeOnly.MinValue);
            FtCounted(on);
            Log?.Invoke("one gets there at the end of the journey");
            return _ownHead = ArMove(rideCard.Name, on, on, off, landed, zh);
        }

        // "and back on the 5th, same time", 「5号同一时间回来」, behind the card of a journey: the way back, a card of its own
        if (s.Length <= 60 && (zh ? EvBackZh : EvBackEn).Match(s.Trim()) is { Success: true } back && CwCards(4).Where(c => c.Item is { Kind: "block", Start: not null, End: not null } && (EvRide.IsMatch(c.Name) || MeantJourney.IsMatch(c.Name))).ToList() is [{ Item: { Start: { } leaves, End: { } lands } } trip, ..] && SeDayOf(Regex.Replace(back.Groups["d"].Value, @"^the\s+", string.Empty, Loose), FrameClock().Date, null) is { } backOn)
        {
            var home = zh ? Regex.IsMatch(trip.Name, "^[去到飞]") ? EvWayBack(trip.Name) : trip.Name + "回程"
                : Regex.IsMatch(trip.Name, @"\bto\s+\S", Loose) ? Regex.Replace(trip.Name, @"\bto\s+(?=\S)", "from ", Loose) : trip.Name + " back";
            Log?.Invoke("the way back, a card of its own");
            if ((back.Groups["same"].Success ? leaves : EvHourOf(back.Groups["h"].Value, zh, new TimeOnly(12, 30))) is { } starts && starts.ToTimeSpan() + (lands.ToTimeSpan() - leaves.ToTimeSpan()) is var over && over < TimeSpan.FromHours(24) && over > starts.ToTimeSpan())
            {
                FwHour(starts, TimeOnly.FromTimeSpan(over));
                FtCounted(backOn.Date);
                _seDays.Add(backOn.Date);
                return _ownHead = zh ? $"加{home}，{FtDate(backOn.Date, true)}{starts:HH\\:mm}到{TimeOnly.FromTimeSpan(over):HH\\:mm}" : $"Add {home} on {FtDate(backOn.Date, false)} from {starts:HH\\:mm} to {TimeOnly.FromTimeSpan(over):HH\\:mm}";
            }

            return back.Groups["same"].Success ? zh ? $"加{home}，{FtDate(backOn.Date, true)}{leaves:HH\\:mm}到{lands:HH\\:mm}" : $"Add {home} on {FtDate(backOn.Date, false)} from {leaves:HH\\:mm} to {lands:HH\\:mm}"
                : zh ? $"加{home}，{FtDate(backOn.Date, true)}{back.Groups["h"].Value}" : $"Add {home} on {FtDate(backOn.Date, false)} at {back.Groups["h"].Value.Trim()}";
        }

        // "mum and dad are coming down on the 2nd and staying till the 4th", 「爸妈2号过来，待到4号」: on each of these days, all day
        if ((zh ? EvVisitZh : EvVisitEn).Match(s) is { Success: true } visit && !NtHasHour(s, FrameClock().Date) && !EvNotAWho.IsMatch(visit.Groups["w"].Value.Trim()))
        {
            var who = visit.Groups["w"].Value.Trim();
            var today = FrameClock().Date;
            if (SeDayOf(Regex.Replace(visit.Groups["a"].Value, @"^the\s+", string.Empty, Loose), today, null) is { } from && from >= today && SeDayOf(Regex.Replace(visit.Groups["b"].Value, @"^the\s+", string.Empty, Loose), today, from) is { } till && (till - from).Days is >= 1 and < SeMost)
            {
                Log?.Invoke("a visit of some days, written out in full");
                var each = Enumerable.Range(0, (till.Date - from.Date).Days + 1).Select(i => from.Date.AddDays(i)).ToList();
                foreach (var d in each) { FtCounted(d); _seDays.Add(d); }
                return _ownHead = string.Join(" // ", each.Select(d => zh ? $"加{who}{(s.Contains('住') ? "来住" : "来玩")}，{FtDate(d, true)}全天" : $"Add {who} visiting on {FtDate(d, false)}, all day"));
            }
        }

        return null;
    }

    /// <summary>Of several things with one name the one the last answers told of: its day stands there, alone or in front of the day it had.</summary>
    private DateTime? EvToldDay(string name, IEnumerable<(string Name, DateTime? Day)> known)
    {
        var days = known.Where(l => l.Day is not null && l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList();
        if (days.Count < 2) return null;
        foreach (var (_, told, turn, _) in _talkSoFar.AsEnumerable().Reverse().Take(2))
        {
            if (_turnNo - turn > 3 || told is not { Length: > 0 }) break;
            var there = days.Select(d => (Day: d, At: new[] { $"{d.Day} {d.ToString("MMM", CultureInfo.InvariantCulture)}", $"{d.Month}月{d.Day}日" }.Select(t => Regex.Match(told, @"(?<!\d)" + Regex.Escape(t))).Where(m => m.Success).Select(m => m.Index).DefaultIfEmpty(-1).Min())).Where(x => x.At >= 0).OrderBy(x => x.At).ToList();
            if (there.Count == 1 || there.Count > 1 && Regex.IsMatch(told, @"\bit\s+was\b|原来是", Loose)) return there[0].Day;
            if (there.Count > 1) return null;
        }

        return null;
    }

    private static readonly Regex
        EvLengthSaid = new(@"\blong\b|\b(?:hours?|minutes?|mins)\b|小时|钟头|分钟|刻钟", Loose),
        EvStartsAt = new(@"^Make\s+(?<x>.+?)\s+start\s+at\s+(?<h>[^,.]+)\.?$", Loose),
        EvAsksOne = new(@"^(?:When|What\s+time|How\s+long|Where)\s+(?:is|does)\b|(?:几点|什么时候|哪天|多久|多长|在哪)", Loose),
        EvDropsIt = new(@"^\W*(?:(?:ok(?:ay)?|no|nah|actually|wait|hm+|oh|sorry|then|well|pls|please|can\s+you)[,\s]+)*(?:cancel|delete|remove|drop|scrap)\s+(?:it|this|that|(?:this|that)\s+one|the\s+card)(?:\s+(?:then|please|pls|again))?\W*$|^(?:算了|那|哦|嗯|不|还是|好|[，,\s])*(?:(?:这|那)(?:个|条|张)?(?:卡片)?|它)?(?:不要了|取消(?:了|掉)?吧?|删(?:了|掉)吧?|去掉吧?)[。！!\s]*$", Loose),
        EvTornName = new("^加(?<x>[^，]+)，(?<d>.+?)，在(?<p>[^，。]{1,8})。?$", Loose);

    private static readonly Regex EvNotAWho = new(@"^(?:it|they|we|you|i|he|she|this|that|there|exams?|classes|the)$|^(?:他们?|她们?|我们?|你|考试|这个?|那个?|东西|快递|包裹)$", Loose);

    /// <summary>The reading, put right where the student's words say plainly what is meant. Null when nothing of it is changed.</summary>
    private Meaning? EvReadEnd(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        // 「那之前还有什么事」, heard as "what is on before 28 December": from today to that day
        if (words.Length <= 80 && read is { Kind: MeaningReader.Ask, Say: [{ } asksIt] } && EvAsksBefore.Match(asksIt.Trim()) is { Success: true } asksBefore && AkDaysOf(asksBefore.Groups["d"].Value) is [var till8] && till8.Date > FrameClock().Date)
        {
            NoteMeant("by the words themselves: from today to that day");
            _evEnd = _sentenceFrom;
            FtCounted(FrameClock().Date);
            return read with { Say = [zh ? $"{FtDate(FrameClock().Date, true)}到{FtDate(till8.Date, true)}有什么安排？" : $"What is on from {FtDate(FrameClock().Date, false)} to {FtDate(till8.Date, false)}?"] };
        }

        // "and make it an hour and a half", "when is it again", of the card just put there, with an entry of the same name on another day: the one the last answer told of
        if (words.Length <= 80 && read is { Kind: MeaningReader.Order or MeaningReader.Ask, Say: [{ } ofSome] } && known.Select(l => l.Name).Where(n => n.Length > 1 && ofSome.Contains(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length).FirstOrDefault() is { } shared
            && !GwNames(words, shared) && AkDaysOf(words).Count == 0 && AkDaysOf(ofSome).Count == 0 && (read.Kind == MeaningReader.Ask ? EvAsksOne.IsMatch(ofSome.Trim()) : EvLengthSaid.IsMatch(ofSome) || EvStartsAt.IsMatch(ofSome.Trim())) && EvToldDay(shared, known.Select(l => (l.Name, l.Day))) is { } toldOn)
        {
            NoteMeant($"of several called {shared} the one just told of: {toldOn:yyyy-MM-dd}");
            _evEnd = _sentenceFrom;
            FtCounted(toldOn);
            var called = zh ? $"{FtDate(toldOn, true)}的{shared}" : $"{shared} on {FtDate(toldOn, false)}";
            return read with { Say = [EvStartsAt.Match(ofSome.Trim()) is { Success: true } startsAt ? $"Move {called} to {startsAt.Groups["h"].Value.Trim()}." : ofSome.Replace(shared, called, StringComparison.OrdinalIgnoreCase)] };
        }

        if (words.Length > 200 || words.Contains('\n') || read is not { Kind: MeaningReader.Order, Say.Count: > 0 }) return null;
        var today = FrameClock().Date;
        MeaningLine? Its(string name) => known.FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        Meaning Now(string why, params string[] say) { NoteMeant("by the words themselves: " + why); _evEnd = _sentenceFrom; return read with { Say = say }; }

        // 「备注穿正装」, inside the order that adds the thing: a note of its own
        if (read.Say is [{ } noted] && EvNoteIn.Match(noted.Trim()) is { Success: true } note && DxNewOf(note.Groups["a"].Value.Trim()) is { Length: > 1 } of9)
            return Now("the note is said by itself", note.Groups["a"].Value.Trim() + (zh ? "。" : "."), zh ? $"{of9.Trim()}的备注写{note.Groups["m"].Value.Trim()}。" : $"Add a note to {of9.Trim()}: {note.Groups["m"].Value.Trim()}.");
        // 「上午留来洗衣服和打扫」, heard as two: one part of the day, for both
        if (read.Say is [{ } first2, { } second2] && EvKeepsFor.Match(words) is { Success: true } both2 && !NtHasHour(words, today) && DxNewOf(first2.Trim()) is { Length: > 1 } a2 && DxNewOf(second2.Trim()) is { Length: > 1 } b2
            && AkDaysOf(first2) is [var d2] && AkDaysOf(second2) is [var d3] && d2.Date == d3.Date && Regex.IsMatch(words, @"和|跟|\band\b|&", Loose))
        {
            var (from2, till2) = EvPart(both2.Groups["p"].Value);
            FwHour(from2, till2);
            FtCounted(d2.Date);
            return Now("a part of the day, for both", zh ? $"加{a2.Trim()}和{b2.Trim()}，{FtDate(d2.Date, true)}{from2:HH\\:mm}到{till2:HH\\:mm}。" : $"Add {a2.Trim()} and {b2.Trim()} on {FtDate(d2.Date, false)} from {from2:HH\\:mm} to {till2:HH\\:mm}.");
        }

        if (read.Say is not [{ } only]) return null;
        var one = only.Trim();

        // 「去浮罗交怡的船」, heard as 「交怡的船，…，在浮罗」: these words stand together in the sentence
        if (zh && EvTornName.Match(one) is { Success: true } torn && (torn.Groups["p"].Value + torn.Groups["x"].Value) is { } wholeName && words.Contains(wholeName, StringComparison.Ordinal) && !words.Contains("在" + torn.Groups["p"].Value, StringComparison.Ordinal))
            return Now("the name is whole", $"加{Regex.Match(words, "[去到回]?" + Regex.Escape(wholeName)).Value}，{torn.Groups["d"].Value}。");

        // "its just moved online", heard as "to another place": the place is said
        if (EvElsewhere.Match(one) is { Success: true } where && EvOnlineNow.IsMatch(words) && !NtHasHour(words, today) && Its(where.Groups["x"].Value) is { } held9)
            return Now("the place is said", zh ? $"{held9.Name}的地点写线上。" : $"Set the place of {held9.Name} to online.");

        // 「改成周二开完会去买」, heard with the day alone: right behind what is over then
        if (zh && EvDayOnly.Match(one) is { Success: true } onDayOnly && !NtHasHour(words, today) && !NtHasHour(one, today) && AkDaysOf(onDayOnly.Groups["d"].Value) is [var thatDay] && Its(onDayOnly.Groups["x"].Value) is { Due: false, TaskCard: false } mover && EvWhenOver.Match(words) is { Success: true } over
            && EvOver(over.Groups["v"].Value, over.Groups["o"].Value, known, thatDay.Date) is { End: { } ends } && known.Count(l => l.Name.Equals(mover.Name, StringComparison.OrdinalIgnoreCase)) == 1)
        {
            FwHour(ends);
            FtCounted(thatDay.Date);
            return Now("right behind what is over then", $"把{mover.Name}改到{FtDate(thatDay.Date, true)}{NtClock(ends, true)}。");
        }

        // 「能不能往后挪一点，我三点还在上课」, heard as "to after three", where it stands already: how late was not said, and it is asked
        if (EvMovesTo.Match(one) is { Success: true } behind && EvAfterHour.IsMatch(behind.Groups["h"].Value) && MwLater.IsMatch(words) && Its(behind.Groups["x"].Value) is { Start: { } stands } same && FbHourIn(zh ? behind.Groups["h"].Value : "at " + behind.Groups["h"].Value, stands.AddMinutes(-30)) == stands)
            return Now("later, and not how much", zh ? $"把{same.Name}往后挪。" : $"Move {same.Name} later.");

        // "gets there at 1ish", 「大概一点到」, of a journey that begins before: that is its end
        if (EvGetsThere.Match(words.Trim()) is { Success: true } there && (EvMovesTo.Match(one) is { Success: true } moves ? moves : EvEndsTo.Match(one)) is { Success: true } ride && Its(ride.Groups["x"].Value) is { Start: { } leaves } trip && EvRide.IsMatch(trip.Name)
            && EvHourOf(Regex.Replace(there.Groups["h"].Value.Trim(), @"\s*ish$", string.Empty, Loose), zh, leaves) is { } near && (near > leaves ? near : near.AddHours(12)) is var lands && lands > leaves && lands.ToTimeSpan() - leaves.ToTimeSpan() >= TimeSpan.FromMinutes(10))
        {
            FwHour(lands);
            return Now("one gets there at the end", zh ? $"把{trip.Name}的结束时间改到{NtClock(lands, true)}。" : $"Make {trip.Name} end at {NtClock(lands, false)}.");
        }

        // "band practice moved from 6 to 7 on wednesday, put it in", and it is in no calendar yet: at the later hour, in the half of the earlier one
        if (EvFromToMoved.Match(words) is { Success: true } moved && DxNewOf(one) is { Length: > 1 } fresh && VerbOf(one.TrimEnd(ArDots), zh) == "add" && AkDaysOf(one) is [var onDay]
            && EvUsualHalf(moved.Groups["a"].Value, zh, fresh) is { } was && EvHourOf(moved.Groups["b"].Value, zh, was) is { } will && will != was)
        {
            FwHour(will);
            return Now("the later hour counts", zh ? $"加{fresh.Trim()}，{FtDate(onDay.Date, true)}{NtClock(will, true)}。" : $"Add {fresh.Trim()} on {FtDate(onDay.Date, false)} at {NtClock(will, false)}.");
        }

        // "block the morning for cleaning my room", 「上午留给我打扫房间」: that part of the day, for this
        if (EvKeepsFor.Match(words) is { Success: true } keeps && !NtHasHour(words, today) && !NtHasHour(one, today) && DxNewOf(one) is { Length: > 1 } kept && VerbOf(one.TrimEnd(ArDots), zh) == "add" && AkDaysOf(one) is [var keepDay])
        {
            var (from, till) = EvPart(keeps.Groups["p"].Value);
            FwHour(from, till);
            FtCounted(keepDay.Date);
            return Now("a part of the day, for this", zh ? $"加{Regex.Replace(kept.Trim(), "^我", string.Empty)}，{FtDate(keepDay.Date, true)}{from:HH\\:mm}到{till:HH\\:mm}。" : $"Add {kept.Trim()} on {FtDate(keepDay.Date, false)} from {from:HH\\:mm} to {till:HH\\:mm}.");
        }

        // 「看完牙顺便去拿眼镜」, heard as a longer name: a thing of its own, right behind
        if (EvRenamesAnd.Match(one) is { Success: true } longer && !EvNamesIt.IsMatch(words) && EvThenDoes.IsMatch(words) && !EvComesAlong.IsMatch(words) && Its(longer.Groups["x"].Value) is { Start: not null } first)
            return Now("one more thing, right behind it", zh ? $"加{Regex.Replace(longer.Groups["y"].Value.Trim(), "^(?:顺便|再|去)+", string.Empty)}，紧接在{first.Name}后面。" : $"Add {longer.Groups["y"].Value.Trim()} right after {first.Name}.");

        // "i need to print the poster before the group meeting": to be done by then, and no entry of an hour
        if (EvBeforeIt.Match(one) is { Success: true } before && EvMustBefore.IsMatch(words) && MinutesSaid(EvDigits(words)) is null && !NtHasHour(words, today) && Its(before.Groups["y"].Value) is { Day: not null } until)
            return Now("to be done before it", zh ? $"加个任务：{before.Groups["x"].Value.Trim()}，{until.Name}之前截止。" : $"Add a task: {before.Groups["x"].Value.Trim()}, due before {until.Name}.");
        // the same, heard with the day of that thing alone
        if (EvMustBefore.IsMatch(words) && !NtHasHour(words, today) && !NtHasHour(one, today) && MinutesSaid(EvDigits(words)) is null && VerbOf(one.TrimEnd(ArDots), zh) == "add" && DxNewOf(one) is { Length: > 1 } deed && AkDaysOf(one) is [var deedDay] && AkDaysOf(words).Count == 0 && EvBeforeWhat.Match(words) is { Success: true } what9
            && known.Where(l => l is { Day: not null, Start: not null, Due: false } && l.Day.Value.Date == deedDay.Date && GwNames(what9.Groups["x"].Value.Trim(), l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } until9])
            return Now("to be done before it", zh ? $"加个任务：{deed.Trim()}，{until9.Name}之前截止。" : $"Add a task: {deed.Trim()}, due before {until9.Name}.");
        return null;
    }
}
