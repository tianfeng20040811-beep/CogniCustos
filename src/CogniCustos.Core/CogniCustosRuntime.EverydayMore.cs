using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The second half of Everyday.cs (12-28): what sixty more talks of every day showed with both models. "and again a week later", "skip new years eve", "shopping list for saturday: eggs, rice, batteries",
/// "i wanna be there by quarter to", 「1号交房租，450」, "saturday morning works, put it there".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        EvDayAfter = new(@"^\W*(?:(?:and|ok(?:ay)?|so|then|cool|what|whats|what['’]s|anything|something|nothing|how|hows|how['’]s|is|are|am|do|does|did|i|have|got|there|on|up|about|going|happening|planned|free|busy|it|look|like|else)\W+){0,8}(?:on\s+)?the\s+day\s+(?<w>after|before)(?:\s+that)?\s*\W*$", Loose),
        EvFeast = new(@"\b(?:new\s+year['’]?s?\s+eve|nye|new\s+year['’]?s?(?:\s+day)?|christmas\s+eve|christmas(?:\s+day)?|boxing\s+day)\b|跨年(?:夜|那天|当天)?|元旦(?:那天|当天)?|平安夜(?:那天)?|圣诞节?(?:那天|当天)?|除夕(?:那天)?", Loose),
        EvAgainEn = new(@"^\W*(?:(?:and|then|also|ok(?:ay)?|oh)\W+)*(?:(?:do|put|add|have|book)\s+)?(?:(?:it|that|(?:the\s+)?same(?:\s+(?:thing|again|one))?)\s+)?(?:again|once\s+more|another(?:\s+one)?|one\s+more|same(?:\s+(?:thing|again|one))?)\s+(?:(?:in\s+)?(?<n>an?|one|two|three|four|\d)\s+(?<u>days?|weeks?)(?:\s+(?:later|after(?:wards)?(?:\s+that)?|from\s+(?:then|that)))?|the\s+(?<w>week|day)\s+after(?:\s+that)?|the\s+(?:following|next)\s+(?<w>week|day)|(?<w>next)\s+week)\W*$", Loose),
        EvAgainZh = new("^(?:(?:然后|还有|那|再|嗯)[，,\\s]*)*(?:(?<n>[一两三四1234])个?(?<u>周|星期|礼拜|天)(?:后|之后|以后)|隔(?<n>[一两三1-3])?个?(?<u>周|星期|礼拜|天)|(?<x>下|下下)个?(?<u>周|星期|礼拜))(?:的?同一?(?:个)?时间)?(?:再|又|也|还)(?:来|约|做|去|加|排|有|要)?(?:一次|一个|一回|一趟|一遍)?(?:吧|哈)?[。！!]?$", Loose),
        EvShopEn = new(@"^\W*(?:(?:my|the|a|here['’]?s\s+(?:the|my))\s+)?(?:shopping|grocer(?:y|ies))(?:\s+(?:list|run))?(?:\s+(?:for|on)\s+(?<d>" + SeDayEn + @"|today|tomorrow|tmr))?\s*[:：–-]\s*(?<l>\S.*)$|^\W*(?:things|stuff|what)\s+(?:i\s+(?:need|have)\s+)?to\s+(?:buy|get)(?:\s+(?:for|on)\s+(?<d>" + SeDayEn + @"|today|tomorrow|tmr))?\s*[:：–-]\s*(?<l>\S.*)$", Loose),
        EvShopZh = new("^(?:(?<d>" + SeDayZh + "|今天|明天|后天)的?)?(?:要买的?(?:东西|菜)?|购物清单|买菜清单|采购清单|买东西|超市清单)(?:有|是)?\\s*[:：]\\s*(?<l>\\S.*)$", Loose),
        EvAddToEn = new(@"^\W*(?:(?:and|oh|also|can\s+you|pls|please|actually)\W+)*(?:add|put|stick)\s+(?<x>(?!it\b|that\b|this\b)[a-z][^,.?!\d]{1,30}?)\s+(?:to|on|onto|in)\s+(?:that|it|the\s+(?:list|shopping(?:\s+list)?)|there)(?:\s+(?:too|as\s+well))?\W*$|^\W*(?:(?:and|oh|also)\W+)+(?:some\s+|a\s+)?(?<x>(?!sorry\b|thanks?\b|thx\b|cheers\b|nice\b|cool\b|great\b|good\b|perfect\b|yes\b|yeah\b|yep\b|nope\b|well\b|wait\b|done\b|nothing\b|that\b|this\b|then\b|what\b|when\b|undo\b|sure\b|okay\b|never\b)[a-z]{3,16})(?:\s+(?:too|as\s+well))?\W*$", Loose),
        EvAddToZh = new("^(?:哦|对了|还有|那|噢|[，,\\s])*(?:再|还要|还得|另外|也)(?:加|买|要|带)(?:上|个|一个|点|些|一些|瓶|袋|盒|包)*(?<x>[^，,。？?\\d]{1,8}?)(?:吧|哈)?[。！!]?$", Loose),
        EvNumberOnly = new(@"^\W*(?:(?:no|sorry|actually|oh|wait|change|make|set|it|its|it['’]s|that|to|is|now|be)[,\s]+)*(?<n>\d{2,6}(?:\.\d{1,2})?)(?:\s*(?:quid|pounds?|rm|ringgit|dollars?|bucks|yuan))?(?:\s+(?:now|actually|not\s+\d+))?\W*$|^(?:不对|不是|哦|是|应该是|改成|改为|变成|其实是|[，,\\s])*(?<n>\d{2,6})(?:块钱?|元|令吉)?(?:[，,\\s]*(?:改一下|改下|帮我改(?:一下)?))?(?:了|吧)?[。！!]?$", Loose),
        EvHoursFor = new(@"\b(?:when|where|what\s+time|which\s+day)\b.*\bhours?\b|\bhours?\b.*\bfree\b|(?:什么时候|哪天|几时|哪个时间).*(?:小时|钟头)|(?:小时|钟头).*(?:空|写|做|复习)", Loose),
        EvThere = new(@"\b(?:put|stick|pop|do|slot|book|schedule)\s+(?:it|that|this)\s+(?:there|then|in)\b|\bworks\b|\b(?:is|sounds)\s+(?:good|fine|ok(?:ay)?|great)\b|放那|就那|放在那|可以|就(?:它|这个|那个)|排(?:那|进)|行", Loose),
        EvBeThereEn = new(@"(?:\b(?:be|get|arrive|gotta\s+be)\s+(?:there|in|early)|(?<=\b(?:i|we|i['’]?m|i['’]?ll|i['’]?d)\b[^,.;?!]{0,34})\b(?:be|get|arrive|gotta\s+be)(?:\s+at\s+the\s+[a-z ]{3,16}?)?)\s*(?:by|for|at|around)\s+(?:about\s+|like\s+)?(?:(?<q>quarter|ten|five|twenty|twenty[- ]five|\d{1,2})\s+to(?!\s+\d|\s+(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve))|(?<h>" + EvHour + @"))(?!\s*(?:minutes?|mins?|hours?))", Loose),
        EvBeThereZh = new("(?<h>" + EvHourZh + ")(?:之前|以前|前|就|要|得|左右)*(?:到场|到那(?:儿|里|边)?|到考场|到现场|赶到|进场|到)(?![\\d一二两三四五六七八九十]|[早晚上下中])", Loose),
        EvPutThatIn = new(@"^\W*(?:(?:ok(?:ay)?|and|then|cool|great|yeah|yes|good|right|sure|can\s+you|pls|please)\W+)*(?:put|add|stick|pop|note|write|save|block|get)\s+(?:that|it|this|that\s+one|both(?:\s+of\s+(?:them|those))?|them(?:\s+both)?)(?:\s+(?:in|down|on\s+there|in\s+there|in\s+(?:my|the)\s+calendar))?(?:\s+(?:too|as\s+well|also|then|please|pls))*\W*$|^(?:(?:那|好|嗯|行)[，,\\s]*)*(?:这个|那个|这条|它|(?:这|那)?(?:两|俩)(?:个|条|件)?)?(?:也|都)*(?:帮我|给我)?(?:记|加|放|写|标)(?:一下|上|下|进去|下来|进日历|上去)*(?:吧|哈|了)?[。！!]?$", Loose),
        EvAsItWas = new("^(?:(?:算了|不|那|还是|就|嗯|哦|不用了|不改了)[，,\\s]*)*(?:还是|就|按|照|回到)*(?:原来|之前|本来|原先)的?(?:那样|那个样子|样子|时间|安排|那个)?(?:吧|好了|不变|就行|就好)?[。！!]?$", Loose),
        EvWhatAdded = new(@"^\W*(?:(?:so|ok(?:ay)?|hey|and|wait)[,\s]+)*what\s+(?:(?:did|have|had)\s+(?:i|we|you)|(?:i|we)\s+have|all\s+did\s+i|all\s+have\s+i)\s+(?:just\s+)?(?:add|put|added|put\s+in|added\s+in)(?:\s+(?:in|today|so\s+far|just\s+now|now|here|to\s+(?:my|the)\s+calendar|this\s+time))*\W*$|^(?:那|所以|哎|[，,\s])*(?:我|你|咱们?|我们)?(?:今天|刚刚?|刚才|到现在|目前|这次)?(?:我|你)?(?:一共|总共|都|已经)*(?:加|记|添|放)(?:了|过|进去了?)(?:些|哪些|几个)?(?:什么|啥|哪些|什么东西|哪几个)(?:东西|事|日程|安排|来着|了|呀|啊)*[？?]?$", Loose),
        EvLooseAfter = new(@",?\s+(?:somewhere\s+|sometime\s+|some\s+time\s+|right\s+|just\s+|straight\s+)?(?:after|before|around)\s+(?:lunch(?:time)?|dinner|breakfast|work|school|class(?:es)?|uni|tea|supper)(?=\s*\.?$)", Loose),
        EvBeforeHour = new(@"^Add\s+(?!a\s+task\b)(?<x>.+?),?\s+(?:on\s+)?(?<d>today|tomorrow|tonight|" + SeDayEn + @")\s*,?\s+(?:before|by)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|midnight)\s*\.?$", Loose),
        EvTaskRest = new(@"^(?<a>Add\s+a\s+task:\s*[^,]+),\s*(?<due>due\s+[^,]+),\s*(?<r>[^,]{1,30}?)\s*\.?$|^(?<a>加个任务：[^，]+)，(?<due>[^，]+截止)，(?<r>[^，]{1,20}?)。?$", Loose),
        EvAbout = new(@"\bremind\s+me\s+(?:about|of)\b", Loose),
        EvDone = new(@"^\W*(?:(?:ok(?:ay)?|yep|yeah|oh)[,\s]+)*(?:done|did\s+it|finished|sorted|all\s+done)\s*[,.!–-]+\s*(?:i\s+|just\s+|already\s+)*(?:picked|got|did|handed|sent|paid|returned|bought|finished|called|dropped|took|emailed|posted|fixed)\b[^?]{0,24}$", Loose),
        EvRowWeeksEn = new(@"(?<w>\b" + SeWd + @"(?:\s*(?:,|\band\b|&|\+|/)\s*(?:and\s+)?(?:on\s+)?" + SeWd + @")*)[^.?!]{0,40}?\b(?:for|over|in)\s+(?:the\s+)?(?:next|coming|following)\s+(?<n>" + SeNumEn + @")\s+(?:weeks|wks)\b|\b(?:for|over|in)\s+(?:the\s+)?(?:next|coming|following)\s+(?<n>" + SeNumEn + @")\s+(?:weeks|wks)\b[^.?!]{0,30}?(?<w>\b" + SeWd + @"(?:\s*(?:,|\band\b|&|\+|/)\s*(?:and\s+)?" + SeWd + ")*)", Loose),
        EvRowWeeksZh = new("(?:接下来|未来|往后|之后|以后|后面|连着|连续|一连|这)的?(?<n>" + SeNumZh + ")个?(?:周|星期|礼拜)(?![一二三四五六日天末])(?:的|里|内|都|每|个|，|,|\\s)*(?<w>(?:周|星期|礼拜)[一二三四五六日天](?:[、,，和跟及]?(?:周|星期|礼拜)?[一二三四五六日天](?!点|个|号|月|十|分))*)", Loose),
        EvWeeklyMonthEn = new(@"\b(?:in|during|throughout|all\s+(?:of|through)?|through)\s*(?<m>" + SeMonthName + @")\b", Loose),
        EvThereTo = new("(?:到场|进场|到(?:那儿|那里|现场|考场)?)(?:去|来|帮忙)?(?<x>签到|化妆|布置|热身|候场|彩排|集合|报到|排队|准备|占位|领号|换衣服|搬东西|帮忙)", Loose),
        EvSwapThem = new(@"^\W*(?:(?:actually|oh|wait|ok(?:ay)?|can\s+(?:you|we)|pls|please|and|then|no|just|hmm+|let['’]?s)\W+)*(?:swap|switch|flip|exchange)\s+(?:them|those|these|(?:the|those|these)\s+two|both|the\s+two\s+of\s+them|the\s+times?|their\s+times?|the\s+order|it\s+around|around)(?:\s+(?:around|over|please|pls|round))?\W*$|^(?:那|还是|要不|算了|嗯|把|哦|不对|[，,\s])*(?:这|那)?(?:两|俩)?(?:个|件|条|者|件事)?(?:的)?(?:时间|顺序)?(?:对调|互换|交换|调换|换一?下|调一?下|换过来|反过来)(?:一?下|过来|时间|位置|顺序)*(?:吧|哈|好了)?[。！!]?$", Loose),
        EvBareAsked = new(@"^\W*(?:(?:how\s+about|what\s+about|maybe|like|or|那|要不|大概)\W*)?(?<h>" + EvHour + "|" + EvHourZh + @")\s*(?:吧|呢)?\s*[?？]\W*$", Loose),
        EvDayBesideEn = new(@"^\W*(?:(?:and|also|ok(?:ay)?|oh|plus)\W+)*the\s+day\s+(?<w>before|after)(?:\s+(?:that|it))?(?:\s+one)?,?\s+(?:too|as\s+well|also|same)(?:\s+(?:pls|please|thing|time))*\W*$", Loose),
        EvDayBesideZh = new("^(?:那|还有|然后|嗯|哦|对了|[，,\\s])*(?:再|往)?(?<w>前|后)(?:面)?(?:一|那)?天(?:晚上|早上|上午|下午)?(?:也|同样|一样)(?:是|要|来|排|加|空出来|留着)*(?:一?下|一样|的|吧|哈)*[。！!]?$", Loose),
        EvStartIt = new(@"^\W*(?:(?:but|and|still|i|also|tho|though|have|need|want|gotta|wanna|should|must|gonna|to|just|really|ok(?:ay)?)\W+)*(?<v>start|begin|work\s+on|get\s+started\s+(?:on|with)|finish|look\s+at|read|revise|print|check)\s+(?:(?:on|with)\s+)?(?:it|that)\b(?=.*\bremind\s+me\b)", Loose),
        EvTheRest = new(@"\b(?:for|on|to\s+(?:do|write|finish))\s+the\s+rest(?:\s+of\s+it)?\b(?!\s+of)", Loose),
        EvRideZh = new("^(?<d>[^，,。？?]{0,8}?)(?<a>" + EvHourZh + ")的?(?<x>大巴|巴士|火车|高铁|动车|飞机|航班|船|轮渡|车|地铁|长途车)[，,\\s]*(?:大概|大约|差不多|要)?(?<b>" + EvHourZh + ")(?:多|左右)?(?:到|到站|到达|落地|才到|能到)[。！!]?$", Loose),
        EvRemindOnly = new(@"^\W*(?:(?:i\s+mean|no|ok(?:ay)?|oh|like|just|actually)\W+)*(?:to\s+)?(?:just\s+)?remind\s+me(?:\s+(?:lah|la|only|then|pls|please|about\s+it|of\s+it))*\W*$|^(?:就是|我是说|只是|就|其实|我意思是|[，,\s])*(?:想)?(?:要)?(?:提醒|叫)(?:我|一下|我一下)?(?:一下|就行|而已|就好)*(?:吧|哈|啦)?[。！!]?$", Loose),
        EvBossComes = new(@"\b(?:boss|manager|supervisor|they|she|he|work)\b[^.?!]{0,30}?\b(?:come|start|be\s+(?:in|there)|get\s+(?:in|there))\s+(?:in\s+)?(?:at|by|from|for)\s+(?<h>" + EvHour + @")|(?:老板|店长|经理|主管|领班|店里|公司|他们|那边)[^，,。？?]{0,6}?(?<h>" + EvHourZh + ")(?:就|要|得|过)*(?:到|来|开始|过去|上班|去)", Loose),
        EvFixedStart = new(@"考|测|答辩|牙|医|诊|体检|疫苗|签证|航班|飞机|火车|高铁|动车|大巴|演出|音乐会|婚礼|面试|\b(?:exam|test|quiz|viva|dentist|doctor|clinic|check-?up|vaccine|jab|visa|flight|train|coach|bus|ferry|concert|show|play|gig|wedding|interview|trial|hearing|scan|surgery|appointment)s?\b", Loose),
        EvIsWork = new(@"勤工|活儿|值班|实习|志愿|助教|\b(?:work|shift|job)\b|打工|兼职|上班|值班|班$|实习", Loose),
        EvEarlyBy = new(@"\b(?:come|be\s+there|get\s+there|arrive|show\s+up|turn\s+up|(?:be\s+)?(?:seated|inside|in\s+(?:our|your|my)\s+seats?)|be)\s+(?:(?:at|for|to)\s+(?:the\s+|my\s+)?[a-z][a-z ]{2,18}?\s+)?(?<n>(?:an?|half\s+an|\d{1,2}|ten|five|fifteen|twenty|thirty)\s*(?:minutes?|mins?|hours?|quarter))\s+(?:early|earlier|before|ahead)\b|(?:早|提前)(?:一?点)?到(?<n>一刻钟|[一二两三四五\d]{1,3}十?[一二三四五]?个?(?:分钟|小时)|半个?小时|半个?钟头?)|(?:早|提前)(?<n>一刻钟|[一二两三四五\d]{1,3}十?[一二三四五]?个?(?:分钟|小时)|半个?小时|半个?钟头?|[一二两三\d]个半?钟头?)(?:到|来|过去)", Loose),
        EvAfterIt = new("^(?:那天|周[一二三四五六日天]|\\d{1,2}号)?(?<v>[\u4e00-\u9fff])完(?<o>[\u4e00-\u9fff]{1,3}?)(?:以后|之后|后)?[，,]?(?:就|再|然后|我|要|得|想|去)*(?<y>(?:和|跟|约|陪)[^，,。？?]{3,16}|(?:吃|喝|剪|买|打|练|写|复习|取|交|见)[^，,。？?]{1,14})$", Loose),
        EvStudyFor = new(@"\b(?:study|revise|revision|prepare|prep|practi[cs]e|cram)\s+(?:for|on)\s+(?:it|that)\b|(?:复习|准备|预习|背|练)(?:一下)?(?:它|这个|那个)", Loose),
        EvOnHour = new(@"\bon\s+(?<h>(?:0?\d|1\d|2[0-3])[.:][0-5]\d)(?!\d|[.:]\d)", Loose),
        EvBareLateZh = new(@"(?<![上下晚早中午晨\d十:：])(?<h>十一|[六七八九十]|1[01]|[6-9])(?:点|[:：]\d{2})", Loose), EvBareLateEn = new(@"\b(?:at|from)\s+(?<h>1[01]|[6-9])(?:[:.]\d{2})?(?!\s*(?:[ap]\.?m\b|\d|[:.]))", Loose),
        EvWeeklyMonthZh = new("(?<m>1[0-2]|[1-9]|十[一二]?|[一二三四五六七八九])月份?(?:的|里)?每", Loose);

    private static readonly Regex EvTaskBehind = new(@"^\W*(?:add\s+(?:a\s+)?(?:new\s+)?task|new\s+task|加个?任务|新增任务|添加任务)\s*[:：]\s*(?<x>[^\n]{2,120}?)\s*[.。]?\s*$", Loose);

    /// <summary>"…, two weeks" at the end of a reading: how many weeks is counted from the words, and no part of the name (12-28).</summary>
    private static readonly Regex EvWeeksTail = new(@"[，,\s]*(?:一共|共|连着|连续|持续|为期|(?:for|over)\s+(?:the\s+)?(?:next\s+|coming\s+|following\s+)?)?(?:[一二两三四五六七八]|\d|two|three|four|five|six)个?(?:周|星期|礼拜|\s+weeks|\s+wks)(?=[。.\s]*$)", Loose);

    /// <summary>"put that in", 「这个也记一下」, right behind a card that was just put there.</summary>
    private bool EvPutsIn(string s) => EvPutThatIn.IsMatch(s) && _madeAll.Any(m => m.Turn == _sentenceFrom - 1 && Gate.Get(m.Id) is { Status: ProposalStatus.Pending }) && _talkSoFar is [.., { Answer: { } just }] && !ArLeftAt.IsMatch(just);

    /// <summary>Something of its own right behind a thing that is over by then, for as long as was said.</summary>
    private Meaning EvBehind(Meaning read, string what, DateTime day, TimeOnly over, TimeSpan length, bool zh)
    {
        var till = over.Add(length);
        FwHour(over, till);
        FtCounted(day);
        _seDays.Add(day);
        return ArSay(read, "right behind what is over by then, for as long as was said", null, zh ? $"加{what}，{FtDate(day, true)}{over:HH\\:mm}到{till:HH\\:mm}。" : $"Add {what} on {FtDate(day, false)} from {over:HH\\:mm} to {till:HH\\:mm}.");
    }

    /// <summary>All cards the sentence before put down, one for each of its parts.</summary>
    private List<(string Id, string Name, WaitingItem Item)> EvLastCards()
    {
        var ids = _madeAll.Where(m => m.Turn >= _sentenceBefore && m.Turn < _sentenceFrom).Select(m => m.Id).ToHashSet();
        return [.. CwCards(20).Where(c => ids.Contains(c.Id))];
    }

    /// <summary>What this talk has put down: the cards that wait, and what is written.</summary>
    private List<string> EvAdded() => [.. _madeAll.Select(m => Gate.Get(m.Id)).Where(p => p is { Status: ProposalStatus.Pending } or { Status: ProposalStatus.Approved, UndoneAt: null }).DistinctBy(p => p!.Id).TakeLast(8).SelectMany(p => Planned([p!]).Select(i => CwLine(i) + (p!.Status == ProposalStatus.Pending ? FrameMessages.T477() : string.Empty)))];

    /// <summary>The last list of things to buy that was put down: "add milk to that".</summary>
    private (string Name, int Turn)? _evShop;

    /// <summary>"tues and thurs for the next two weeks", "every tuesday in january": the days, or null.</summary>
    internal static List<DateTime>? EvRowDays(string words, DateTime today)
    {
        var zh = words.Any(SearchTerms.IsCjk);
        List<DayOfWeek> Named(string of) => (zh ? Regex.Matches(of, "[一二三四五六日天]") : Regex.Matches(of, SeWd, Loose)).Select(m => SeDayOf(m.Value, today, today)?.DayOfWeek).OfType<DayOfWeek>().Distinct().ToList();
        if ((zh ? EvRowWeeksZh : EvRowWeeksEn).Match(words) is { Success: true } row && SeN(row.Groups["n"].Value) is var n and >= 2 and <= 8 && Named(row.Groups["w"].Value) is { Count: > 0 } week)
            return [.. week.SelectMany(w => { var d = today.AddDays(1); while (d.DayOfWeek != w) d = d.AddDays(1); return Enumerable.Range(0, n).Select(i => d.AddDays(7 * i)); }).Order()];
        if ((zh ? SeWeeklyZh : SeWeeklyEn).Match(words) is { Success: true } each && (zh ? EvWeeklyMonthZh : EvWeeklyMonthEn).Match(words) is { Success: true } inMonth && Named(each.Groups["w"].Value) is { Count: > 0 } those)
        {
            var month = zh ? int.TryParse(inMonth.Groups["m"].Value, out var m1) ? m1 : SpokenTimes.NumberIn(inMonth.Groups["m"].Value) ?? 0 : Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, x => x.Length > 0 && inMonth.Groups["m"].Value.StartsWith(x, StringComparison.OrdinalIgnoreCase)) + 1;
            if (month is < 1 or > 12) return null;
            var first = new DateTime(month < today.Month ? today.Year + 1 : today.Year, month, 1);
            return [.. Enumerable.Range(0, DateTime.DaysInMonth(first.Year, month)).Select(i => first.AddDays(i)).Where(d => d > today && those.Contains(d.DayOfWeek))];
        }

        return null;
    }

    /// <summary>The one day the last turn was about.</summary>
    private DateTime? EvTalkDay()
    {
        if (_talkSoFar is not [.., { } last] || _turnNo - last.Turn > 1) return null;
        if (AkDaysOf(OneSpelling.Of(last.Said)).Select(d => d.Date).Distinct().ToList() is [var said]) return said;
        return AkDaysOf(last.Answer.Split('\n')[0]).Select(d => d.Date).Distinct().ToList() is [var told] ? told : null;
    }

    /// <summary>"study for the quiz" beside the card "quiz", "leave for train" beside "train": something done for it, and not the thing itself on another day (12-28).</summary>
    internal static bool EvForIt(string longer, string name) =>
        name.Length > 1 && longer.Length > name.Length && longer.IndexOf(name, StringComparison.OrdinalIgnoreCase) is > 0 and var at
        && Regex.IsMatch(longer[..at], @"^\s*(?:study|studying|revis\w+|prepare|prep|practi[cs]e|leave|leaving|pack|travel|get\s+ready|buy|print|pick\s+up|warm\s*up|set\s+up|book|pay|work|start|finish|write|read|look|check|call|ask|drive|walk|go|clean|cook|rest)\b|^\s*(?:复习|准备|预习|温习|背|练|出门|出发|收拾|打包|提前|买|写|取|送|接|化妆|热身|布置|打印|检查|看|弄|做|整理|休息|开始)", Loose);

    private static readonly Regex EvRideName = new("^(?:大巴|巴士|火车|高铁|动车|飞机|航班|船|轮渡|车|地铁|长途车)", RegexOptions.CultureInvariant);

    /// <summary>"buy paint", 「还书」: a task whose name says already what is done.</summary>
    private static readonly Regex EvDeedName = new(@"^(?:buy|return|pay|renew|fix|call|send|print|pick|get|take|do|finish|write|read|submit|clean|wash|book|collect|hand|go|apply|sign|reply|e?mail|text|make|bring|work|study|revise|prepare|practi[cs]e|edit|design|draw|cook|pack|sell|order|cancel|check|draft|plan)\b|^(?:买|还|交|付|修|续|打|发|印|取|拿|做|写|读|看|洗|订|领|去|申请|签|回|复习|准备|整理|收拾|寄|改|画|剪|练|背|查|退|换|约|找|送)", Loose);

    /// <summary>「阿杰来不了，就阿明那个」, "she can't come, just the one with Ming": the other one stays, and this one goes.</summary>
    private static readonly Regex EvTheOther = new(@"就(?:留|要|去)?[^，,。]{1,8}(?:那个|那场|那次|的)(?:吧|了|好了)?\W*$|只(?:留|要|去)[^，,。]{1,10}|\b(?:just|only|keep)\s+(?:the\s+)?[^,.]{2,24}\s+one\b", Loose);

    // 12-28, the fifth list of new talks: once more of an entry, the same last day, time behind a thing for something of its own, till when one stays
    private static readonly Regex
        EvFreeEn = new(EvLead + @"(?:keep|leave|hold|save|block(?:\s+(?:out|off))?)\s+(?:the\s+|my\s+)?(?<d>" + SeDayEn + @"|tomorrow|tmr|tmrw|today)(?:['’]?s)?\s+(?<p>morning|afternoon|evening|night)\s+(?:free|open|clear|empty)(?:\s*[,.]?\s*(?<m>maybe|might|perhaps|possibly|for\s+(?:a\s+)?(?:maybe|possible))\s+(?:(?:i['’]?ll|we['’]?ll|i|we|be|do|have|watch|see)\s+)*(?:go\s+(?:to\s+(?:see\s+|watch\s+)?|see\s+|watch\s+|for\s+))?(?:an?\s+|the\s+)?(?<x>[^,.?!\d]{2,30}?))?\W*$", Loose),
        EvFreeZh = new("^(?:(?:那|再|帮我|把|还有|然后|另外)[，,\\s]*)*(?<d>" + SeDayZh + ")的?(?<p>上午|早上|下午|晚上)(?:的?时间)?(?:都|先|就|也|给我|帮我)*(?:空着|留着|空出来|留出来|腾出来|留空|空出|别安排(?:事|别的)?|不安排(?:事|别的)?)(?:[，,。\\s]*(?<m>可能|也许|说不定|没准|或许|大概)(?:会|要|得|想)*(?<x>[^，,。？?\\d]{2,14}?))?(?:吧|哈|了)?[。！!]?$", Loose),
        EvOnceMoreEn = new(EvLead + @"(?:(?:book|add|put\s+in|i\s+need|need|i['’]?ve\s+got)\s+(?:me\s+)?(?:in\s+)?)?(?:one\s+more|another|a\s+second)\s+(?<x>[^,\d]{3,34}?),?\s+(?<n>an?|one|two|three|four|\d)\s+(?<u>days?|weeks?|months?)\s+(?:later|after(?:\s+(?:that|the\s+first(?:\s+one)?))?|from\s+(?:then|that))\b(?:,?\s*(?:at\s+)?(?:the\s+)?same\s+(?:time|hour))?\W*$", Loose),
        EvOnceMoreZh = new("^(?:(?:那|再|还要|帮我|我)[，,\\s]*)*(?<n>[一两二三四1-4])个?(?<u>周|星期|礼拜|天|月)(?:后|之后|以后)的?(?:同一?(?:个)?时间|老时间|同样的?时间|这个时间)(?:还要|还得|要|得|再|又|还)+(?:去|来)?(?<x>[^，,。？?]{2,12}?)(?:吧|哈)?[。！!]?$", Loose),
        EvSameDueEn = new(@"^\W*(?:(?:and|also|oh|then|plus)\W+)+(?<x>(?!the\b|it\b|that\b)[a-z][^,?]{3,40}?),?\s+(?:(?:with\s+)?(?:the\s+)?same\s+(?:deadline|due\s+date|day|date|time)|(?:also\s+)?by\s+then(?:\s+(?:too|as\s+well))?|due\s+(?:then|the\s+same\s+day)(?:\s+(?:too|as\s+well))?)\W*$", Loose),
        EvSameDueZh = new("^(?:(?:还有|另外|对了|然后)[，,\\s]*)*(?:还要|还得|还有|再|顺便|也要|要)?(?<x>[^，,。？?]{2,16})[，,\\s]\\s*(?:也是|也|同样是?|都是|一样是?)(?:那时候?|那天|那个时间|同一天|这个时间|那会儿)(?:之?前)?(?:交|截止|弄完|做完|搞定)?(?:吧|哈|的)?[。！!]?$", Loose),
        EvLimitEn = new(@"^\W*(?:by|before|until|no\s+later\s+than)\s+(?<d>[^,?]{3,24}?)\W*$", Loose), EvLimitZh = new("^(?:最晚|最迟|要|得)?(?<d>[^，,。？?]{2,8}?)(?:之前|以前|前)(?:吧|要|就行|发|弄完|搞定)?[。！!]?$", Loose),
        EvMustWriteEn = new(@"^\W*(?:i\s+)?(?:(?:still|also|really)\s+)?(?:need|have|got|gotta|must|should|remember)\s+(?:to\s+)?(?<x>(?:e?mail|text|message|write|ask|tell|call|contact|reply)\b[^,.?!]{3,60}?)\W*$", Loose), EvMustWriteZh = new("^(?:我)?(?:还)?(?:要|得|需要|记得|该|想着要)(?<x>(?:给|跟|向|问|发|写|回)[^，,。？?]{2,24}?)(?:呢|了|的)?[。！!]?$", Loose),
        EvDidThatEn = new(@"^\W*(?:(?:i['’]?ve|i|ok(?:ay)?|yep|yes|yeah)\W+)*(?:(?:already|just)\s+)?(?:did|done|finished|sorted|handled|returned|sent|paid)\s+(?:that|it|that\s+one|this)(?:\s+(?:just\s+now|already|now|today|earlier|this\s+(?:morning|afternoon)))*\W*$", Loose),
        EvForAfterEn = new(@"\b(?<n>(?:an?|another|\d{1,3}|ten|fifteen|twenty|thirty|forty|half\s+an)\s+(?:more\s+|extra\s+)?(?:minutes?|mins?|hours?|hrs?))\s+(?:right\s+|straight\s+|just\s+)?after\s+(?:the\s+|my\s+)?(?<v>[^,.?!]{3,30}?)\s+for\s+(?:the\s+|a\s+|an\s+|my\s+)?(?<x>[^,.?!\d]{3,30}?)\W*$", Loose),
        EvForAfterZh = new("^(?:那天|周[一二三四五六日天]|\\d{1,2}号)?(?<v>[\u4e00-\u9fff])完(?<o>[\u4e00-\u9fff]{1,3}?)(?:以后|之后|后)?[，,]?(?:我)?(?:还|再|顺便|顺路)*(?:要|得|想)?(?<x>(?:去|到|买|取|拿|接|送|找|等)[^，,。？?]{1,10})[，,\\s]\\s*(?:就|帮我|给我|所以)*(?:多|再|预)*(?:留|空|腾|预留|加|算)(?:出|个)?(?<n>[一二两三四五\\d]{1,3}十?[一二三四五]?个?(?:分钟|小时)|半个?小时|一刻钟)(?:吧|就行|的时间|时间)?[。！!]?$", Loose),
        EvThenFor = new("^(?:(?:那天|(?<d>周[一二三四五六日天]|明天|后天|\\d{1,2}号))的?)?(?<v>[\u4e00-\u9fff])完(?<o>[\u4e00-\u9fff]{1,3}?)(?:以后|之后|后)?[，,]?(?:就|再|接着|然后|马上|直接|继续|我|要|得|想)+(?<x>[^，,。？?]{2,20})$", Loose),
        EvOneOfDay = new("^(?:(?:那|然后|还有)[，,\\s]*)*(?:把)?(?<d>" + SeDayZh + ")(?:早上|上午|中午|下午|晚上|晚)?(?:的那|那|的)(?:一)?(?:个|次|天|场|节|段|趟|班)?(?:的?时间)?(?:改成|改到|换成|换到|挪到|调到|改为|变成)(?<h>[^，,。？?]{3,20})[。！!]?$", Loose),
        EvGoesHome = new(@"^(?:走|离开|回家|回来|回去|撤|散场|结束|散|回宿舍|回学校|leave|leaving|go\s+home|going\s+home|head\s+(?:home|back)|heading\s+home|end|finish|done|leave\s+there)$", Loose),
        EvJoined = new("^把.{1,20}[和跟与].{1,20}(?:连在一起|连着|接在一起|排在一起|挨着)[。]?$", RegexOptions.CultureInvariant),
        EvPlaceNote = new("^(?<a>.{1,30}的地点(?:写|改成|改到))(?<p>[^，,]{1,20})[，,]\\s*(?:备注(?:写|是|为)?[：:]?)?(?<n>(?:会议号|房间号?|链接|密码|ID|id).+?)[。]?$", RegexOptions.CultureInvariant),
        EvMovesLater = new(@"^Move\s+(?<x>.+?)\s+(?:later|earlier|sooner)\.?$", Loose),
        EvMakesIt = new(@"\b(?:so|then|and|just|pls|please|lets|let['’]?s|can\s+(?:yo)?u)\s+(?:make|move|change|put|push)\s+(?:it|that)\b", Loose);

    /// <summary>"she needs 40 mins to get out so make it 3", 「我妹3号下午两点二十落地，我去接她」: somebody else is spoken of, and what is ordered is the student's own.</summary>
    private bool EvOwnWish(Meaning read, string said) => _kindSure >= 0.9 && (EvMakesIt.IsMatch(said) || read.Say.All(x => VerbOf(x.Trim().TrimEnd(ArDots), x.Any(SearchTerms.IsCjk)) is "add" or "task") && Regex.IsMatch(said, @"\b(?:i|we|me|us|i['’]?ll|i['’]?m|we['’]?re|we['’]?ll)\b|我|咱", Loose));

    /// <summary>What is over with 「开完会」, 「看完牙」, 「考完试」: the thing itself, on that day or the only one of its kind that is ahead.</summary>
    private static MeaningLine? EvOver(string verb, string of, IEnumerable<MeaningLine> known, DateTime? day)
    {
        var what = verb + of;
        bool Is(string name) => what switch { "开会" or "开个会" => Regex.IsMatch(name, "会(?!计|计学)|讨论|\\bmeeting\\b", Loose), "看牙" or "看牙医" => Regex.IsMatch(name, "牙|\\bdentist\\b", Loose), "考试" or "考" => Regex.IsMatch(name, "考|测|\\b(?:exam|test|quiz)\\b", Loose), "上课" or "下课" => Regex.IsMatch(name, "课|\\b(?:class|lecture)\\b", Loose), "上班" => Regex.IsMatch(name, "班|兼职|打工|\\b(?:shift|work)\\b", Loose), _ => GwNames(what, name) || of.Length > 1 && name.Contains(of, StringComparison.Ordinal) };
        var its = known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null } && (day is null || l.Day.Value.Date == day) && Is(l.Name)).DistinctBy(l => (l.Name, l.Day, l.Start)).ToList();
        return its is [{ } one] ? one : null;
    }

    /// <summary>Names the program gives by itself.</summary>
    private static readonly Regex EvOwnName = new(@"^(?:be\s+there\s+early|leave\s+for\b.*|work\s+on\b.*|(?:walk|ride|drive|cycle|journey|commute)\s+to\b.*|(?:走路|骑车|开车|坐车|打车)去.*|提前到场.*|出门.*|留空|写.+)$", Loose);

    /// <summary>The one task the last answer was about: "\"Lab report 3\" is now due …", "Wed 30 Dec, due: Lab report 3".</summary>
    private string? EvTalkedTask()
    {
        if (_talkSoFar is not [.., { Answer: { Length: > 0 } told } last] || _turnNo - last.Turn > 1 || !Regex.IsMatch(told, @"\bdue\b|\bdeadline\b|截止", Loose)) return null;
        var names = Regex.Matches(told, "[\"「](?<x>[^\"」\n]{2,60})[\"」]|\\bdue:\\s*(?<x>[^\n.]{2,60}?)(?=\\.?(?:\n|$))|截止\\s+(?<x>[^\n。]{2,30}?)(?=。?(?:\n|$))", Loose).Select(m => m.Groups["x"].Value.Trim()).Where(n => !Regex.IsMatch(n, @"^(?:撤销|确认|忽略.*|待确认|任务|日历|改动|Undo.*|Confirm|Ignore.*|To\s+confirm|Tasks|Calendar|Changes)$", Loose)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return names is [var one] ? one : null;
    }

    private string? EvHeadMore(string s, bool zh)
    {
        if (s.Length > 200 || s.Contains('\n')) return null;
        var (clock, today) = (FrameClock(), FrameClock().Date);
        // "skip new years eve", 「跨年那天不踢」, of several cards of one name: the day it is
        if (s.Length <= 48 && EvFeast.Match(s) is { Success: true } feast && SeSet().Count > 1 && AkDaysOf(OneSpelling.Of(s)).Count == 0 && EvFeastDay(feast.Value, zh, today) is { } feastDay)
        {
            s = s[..feast.Index] + FtDate(feastDay, zh) + (zh ? string.Empty : " ") + s[(feast.Index + feast.Length)..].TrimStart();
            if (zh && Regex.Match(s, "^(?:那|嗯|哦|[，,\\s])*\\d{1,2}月\\d{1,2}[日号](?:我|就|先)?不(?<v>[\\u4e00-\\u9fff])", Loose) is { Success: true } not && SeSet()[0].Title.Contains(not.Groups["v"].Value, StringComparison.Ordinal)) return FtDate(feastDay, true) + "的不要了";
            return s;
        }

        // "anything the day after", behind "whats happening tomorrow"
        if (!zh && s.Length <= 60 && EvDayAfter.Match(s) is { Success: true } next && EvTalkDay() is { } of && _madeAll.All(m => m.Turn != _turnNo) && _talkSoFar is [.., { Said: { } asked9 }] && (AsksByForm(asked9) || DpAsks.IsMatch(asked9)))
            return $"what is on {FtDate(of.AddDays(next.Groups["w"].Value.StartsWith("a", StringComparison.OrdinalIgnoreCase) ? 1 : -1), false)}";
        // 「前一天晚上呢」, behind 「考试那天还有别的事吗」
        if (zh && s.Length <= 16 && Regex.Match(s, "^(?:那|那么)?(?:的)?(?<w>前一天|头一天|前一晚|后一天|第二天)(?<p>早上|上午|下午|晚上)?(?:呢|有(?:什么)?(?:事|安排)(?:吗|么)?|有空(?:吗|么)?)[？?]?$", Loose) is { Success: true } next1 && EvTalkDay() is { } of1 && _talkSoFar is [.., { Said: { } asked1 }] && AsksByForm(asked1))
            return $"{FtDate(of1.AddDays(next1.Groups["w"].Value is "后一天" or "第二天" ? 1 : -1), true)}{(next1.Groups["w"].Value == "前一晚" ? "晚上" : next1.Groups["p"].Value)}有什么安排";
        // "and print the slides, same deadline", 「还要打印课件，也是那时候」: one more thing to do until the day of the last one
        if (s.Length <= 80 && (zh ? EvSameDueZh : EvSameDueEn).Match(s) is { Success: true } same && !NtHasHour(s, today) && _talkSoFar is [.., { Answer: { Length: > 0 } toldOf } lastOf] && _turnNo - lastOf.Turn <= 1
            && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && Field(c.Payload, "title") is { Length: > 1 } t && toldOf.Contains(t, StringComparison.OrdinalIgnoreCase)) is { } withDue && DateTime.TryParse(Field(withDue.Changes[0].Payload, "due"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var dueThen))
            return _ownHead = zh ? $"加个任务：{same.Groups["x"].Value.Trim()}，{FtDate(dueThen.Date, true)}截止" : $"Add a task: {same.Groups["x"].Value.Trim()}, due {FtDate(dueThen.Date, false)}";
        // "before tomorrow night", 「明晚之前」, behind "need to email the prof about an extension": what there is to do, until then
        if (s.Length <= 32 && (zh ? EvLimitZh : EvLimitEn).IsMatch(s) && _talkSoFar is [.., { } asked2] && _turnNo - asked2.Turn <= 1 && (zh ? EvMustWriteZh : EvMustWriteEn).Match(asked2.Said) is { Success: true } must && AkDaysOf(OneSpelling.Of(s)).Select(d => d.Date).Distinct().ToList() is [var until1] && until1 >= today)
            return _ownHead = zh ? $"加个任务：{Regex.Replace(must.Groups["x"].Value.Trim(), "能不能|可不可以|行不行|是不是|有没有", "可否")}，{FtDate(until1, true)}截止" : $"Add a task: {must.Groups["x"].Value.Trim()}, due {FtDate(until1, false)}";
        // 「周五的改成八点到九点」, of several cards of one name: the card of that weekday, also when that is today's
        if (zh && s.Length <= 40 && EvOneOfDay.Match(s) is { Success: true } ofDay && SeSet() is { Count: > 1 } set5 && set5.Where(i => SeIsOn(ofDay.Groups["d"].Value, i.Day, today)).ToList() is [{ Start: { } was5 } ofIt] && ArStretch(OneSpelling.Of(ofDay.Groups["h"].Value), was5) is var (from5, till5))
        {
            FwHour(from5, till5);
            return _ownHead = ArMove(ofIt.Title, ofIt.Day, ofIt.Day, from5, till5, true).TrimEnd(ArDots);
        }

        // "done that just now", behind the one task that was spoken of
        if (!zh && s.Length <= 48 && EvDidThatEn.IsMatch(s) && EvTalkedTask() is { } did) return _ownHead = $"Mark {did} as done";
        // "and again a week later", 「一周后再来一次」: one more of the card that was just made
        if (s.Length <= 60 && (zh ? EvAgainZh : EvAgainEn).Match(s) is { Success: true } again && CwCards(1) is [{ Name.Length: > 1, Item.Kind: "block" } made, ..])
        {
            var unit = again.Groups["u"].Success ? again.Groups["u"].Value : again.Groups["w"].Value;
            var n = again.Groups["n"].Success && SeN(again.Groups["n"].Value) is > 1 and var many ? many : again.Groups["x"].Value == "下下" ? 2 : 1;
            var on = made.Item.Day.ToDateTime(TimeOnly.MinValue).AddDays(unit.StartsWith("d", StringComparison.OrdinalIgnoreCase) || unit == "天" ? n : 7 * n);
            if (made.Item is { Start: { } from, End: { } till }) return _ownHead = zh ? $"加{made.Name}，{FtDate(on, true)}{from:HH\\:mm}到{till:HH\\:mm}" : $"Add {made.Name} on {FtDate(on, false)} from {from:HH\\:mm} to {till:HH\\:mm}";
            return _ownHead = zh ? $"加{made.Name}，{FtDate(on, true)}全天" : $"Add {made.Name} on {FtDate(on, false)}, all day";
        }

        // "shopping list for saturday: eggs, rice, batteries": one thing to do
        if ((zh ? EvShopZh : EvShopEn).Match(s) is { Success: true } shop && shop.Groups["l"].Value.Trim().TrimEnd('.', '。', '!', '！') is { Length: > 1 and <= 120 } goods && !NtHasHour(goods, today))
        {
            var items = Regex.Split(goods, @"\s*(?:[,，、;；]\s*(?:and\s+|还有|以及)?|\s+and\s+|还有|以及|和)\s*", Loose).Select(x => Regex.Replace(x.Trim(), "^(?:买|要|some\\s+|a\\s+)", string.Empty, Loose)).Where(x => x.Length > 0).ToList();
            if (items.Count is >= 2 and <= 12)
            {
                var name = zh ? "买" + string.Join("、", items) : "buy " + string.Join(" + ", items);
                DateTime? due = shop.Groups["d"].Success ? AkDaysOf(OneSpelling.Of(shop.Groups["d"].Value)) is [var d1] ? d1.Date : null : null;
                _evShop = (name, _turnNo + 1);
                if (due is { } dueOn) FtCounted(dueOn);
                if (due is null) _arListAt = _turnNo + 1;   // things to buy need no last day, and it is not asked (TaskFlow.cs)
                return _ownHead = zh ? $"加个任务：{name}{(due is { } z ? "，" + FtDate(z, true) + "截止" : string.Empty)}" : $"Add a task: {name}{(due is { } e ? ", due " + FtDate(e, false) : string.Empty)}";
            }
        }

        if (_evShop is { } list && _turnNo - list.Turn <= 3 && (zh ? EvAddToZh : EvAddToEn).Match(s) is { Success: true } more && Planned(Gate.Pending()).Any(p => BareName(p.Title).Equals(list.Name, StringComparison.OrdinalIgnoreCase)))
        {
            var longer = list.Name + (zh ? "、" : " + ") + more.Groups["x"].Value.Trim();
            _evShop = (longer, _turnNo + 1);
            return _ownHead = zh ? $"把{list.Name}的名字改成{longer}" : $"Rename {list.Name} to {longer}";
        }

        // 「是460，改一下」, of 「交房租（450）」
        if (s.Length <= 40 && EvNumberOnly.Match(s) is { Success: true } sum && CwCards(2) is [{ } last9, ..] && Regex.Match(last9.Name, @"[（(][^）)]*?(?<n>\d{2,6}(?:\.\d{1,2})?)[^）)]*[）)]$") is { Success: true } was && was.Groups["n"].Value != sum.Groups["n"].Value && !Regex.IsMatch(sum.Groups["n"].Value, @"^\d{1,2}[.]\d{2}$") && sum.Groups["n"].Value.Length >= was.Groups["n"].Value.Length - 1)
        {
            var at = was.Groups["n"];
            var renamed = last9.Name.Remove(at.Index, at.Length).Insert(at.Index, sum.Groups["n"].Value);
            return _ownHead = zh ? $"把{last9.Name}的名字改成{renamed}" : $"Rename {last9.Name} to {renamed}";
        }

        // "saturday morning works, put it there", behind "3 hours in one piece fit on: …": that long, in that part of that day
        if (s.Length <= 80 && _talkSoFar is [.., { } offer] && _turnNo - offer.Turn <= 1 && EvHoursFor.IsMatch(offer.Said) && EvThere.IsMatch(s) && !HourSaid.IsMatch(s) && !AsksByForm(s) && MinutesSaid(EvDigits(OneSpelling.Of(offer.Said))) is { TotalMinutes: >= 30 and <= 600 } need
            && AkDaysOf(OneSpelling.Of(s)).Select(d => d.Date).Distinct().ToList() is [var day] && day >= today && Regex.Match(s, @"\b(?<p>morning|afternoon|evening|night)\b|(?<p>上午|早上|下午|晚上)", Loose) is { Success: true } part && Regex.Match(offer.Answer, "^[\"「](?<x>[^\"」]{2,60})[\"」]") is { Success: true } what)
        {
            var (a, b) = EvPart(part.Groups["p"].Value);
            if (a.AddHours(1).ToTimeSpan() + need <= b.ToTimeSpan()) a = a.AddHours(1);
            var till = a.ToTimeSpan() + need;
            if (till < TimeSpan.FromHours(24))
            {
                FwHour(a, TimeOnly.FromTimeSpan(till));
                return _ownHead = zh ? $"加写{what.Groups["x"].Value}，{FtDate(day, true)}{a:HH\\:mm}到{TimeOnly.FromTimeSpan(till):HH\\:mm}" : $"Add work on {what.Groups["x"].Value} on {FtDate(day, false)} from {a:HH\\:mm} to {TimeOnly.FromTimeSpan(till):HH\\:mm}";
            }
        }

        // "swap them", 「对调一下」: the two cards that were just put there take each other's day and hours
        if (s.Length <= 40 && EvSwapThem.IsMatch(s) && EvLastCards() is [{ Item: { Start: { } s1, End: { } e1 } } one1, { Item: { Start: { } s2, End: { } e2 } } two1] && one1.Name != two1.Name)
        {
            string To(string name, DateOnly was, DateOnly day, TimeOnly a, TimeOnly b) => zh ? $"把{FtDate(was.ToDateTime(TimeOnly.MinValue), true)}的{name}改到{(was == day ? string.Empty : FtDate(day.ToDateTime(TimeOnly.MinValue), true))}{a:HH\\:mm}到{b:HH\\:mm}" : $"Move {name} on {FtDate(was.ToDateTime(TimeOnly.MinValue), false)} to {(was == day ? string.Empty : FtDate(day.ToDateTime(TimeOnly.MinValue), false) + ", ")}{a:HH\\:mm} to {b:HH\\:mm}";
            FwHour(s1, e1, s2, e2);
            return _ownHead = To(one1.Name, one1.Item.Day, two1.Item.Day, s2, e2) + " // " + To(two1.Name, two1.Item.Day, one1.Item.Day, s1, e1);
        }

        // 「再前一天也是」, "and the day before that too": one more of the card, on the day beside it
        if (s.Length <= 40 && (zh ? EvDayBesideZh : EvDayBesideEn).Match(s) is { Success: true } beside && CwCards(0) is [{ Name.Length: > 1, Item.Kind: "block" } last1, ..])
        {
            var on = last1.Item.Day.ToDateTime(TimeOnly.MinValue).AddDays(beside.Groups["w"].Value is "前" or "before" ? -1 : 1);
            if (on >= today) return _ownHead = last1.Item is { Start: { } a1, End: { } b1 } ? zh ? $"加{last1.Name}，{FtDate(on, true)}{a1:HH\\:mm}到{b1:HH\\:mm}" : $"Add {last1.Name} on {FtDate(on, false)} from {a1:HH\\:mm} to {b1:HH\\:mm}" : zh ? $"加{last1.Name}，{FtDate(on, true)}全天" : $"Add {last1.Name} on {FtDate(on, false)}, all day";
        }

        // "still need to start it on sunday tho, remind me", behind a change of the lab report
        if (!zh && s.Length <= 90 && EvStartIt.Match(s) is { Success: true } begins9 && !HourSaid.IsMatch(s) && AkDaysOf(OneSpelling.Of(s)).Select(d => d.Date).Distinct().ToList() is [var startOn] && startOn >= today && EvTalkedTask() is { } of9)
        {
            FtCounted(startOn);
            return _ownHead = $"Add {begins9.Groups["v"].Value.Trim().ToLowerInvariant()} {of9} reminder on {FtDate(startOn, false)}, all day";
        }

        // "put 1 hour tmr nite for the rest", behind "i finished half the lab report"
        if (!zh && s.Length <= 90 && EvTheRest.Match(s) is { Success: true } rest9 && EvTalkedTask() is { } left9) return s[..rest9.Index] + "for the rest of " + left9 + s[(rest9.Index + rest9.Length)..];
        // 「周一下午六点十分的大巴，十点到」: from one hour until the other
        if (zh && s.Length <= 40 && EvRideZh.Match(s) is { Success: true } ride && AkDaysOf(OneSpelling.Of(ride.Groups["d"].Value)).Select(d => d.Date).Distinct().ToList() is [var rideOn] && rideOn >= today && Regex.IsMatch(ride.Groups["a"].Value, "早上|上午|中午|下午|傍晚|晚上|(?:1[3-9]|2[0-3])[:：点]", Loose) && FbHourIn(ride.Groups["a"].Value, new TimeOnly(12, 0)) is { } goes9 && EvHourOf(ride.Groups["b"].Value, true, goes9) is { } comes9 && comes9 > goes9)
        {
            FwHour(goes9, comes9);
            FtCounted(rideOn);
            return _ownHead = $"加{ride.Groups["x"].Value}，{FtDate(rideOn, true)}{goes9:HH\\:mm}到{comes9:HH\\:mm}";
        }

        // "i mean remind me lah", 「就是提醒一下」, right behind a card
        if (s.Length <= 40 && EvRemindOnly.IsMatch(s)) return CwCards(0) is [{ Name.Length: > 1, Item: { Kind: "block", Start: not null } }] ? zh ? "到时候会提醒我吗" : "will it remind me before that" : CwCards(2).Count == 0 && _talkSoFar.Count == 0 ? zh ? "加个提醒" : "add a reminder" : null;
        // 「算了还是原来那样」, while a change only waits
        if (zh && s.Length <= 24 && EvAsItWas.IsMatch(s) && _cardShown is { } shown && _turnNo - shown.Turn <= 1 && !(_lastAtOnce is { } done && _turnNo - done.Turn <= 1)) return _ownHead = "撤销刚才的改动";
        return null;
    }

    /// <summary>31 December for "new years eve".</summary>
    private static DateTime? EvFeastDay(string feast, bool zh, DateTime today)
    {
        var bare = Regex.Replace(feast, "(?:那天|当天)$", string.Empty);
        var dated = Holidays.Dated(zh ? bare + "去" : "on " + (feast.Equals("nye", StringComparison.OrdinalIgnoreCase) ? "new year's eve" : feast), today);
        if (Regex.Match(dated, @"(?<m>\d{1,2})月(?<d>\d{1,2})[日号]") is { Success: true } z) { var d = new DateTime(today.Year, int.Parse(z.Groups["m"].Value, CultureInfo.InvariantCulture), int.Parse(z.Groups["d"].Value, CultureInfo.InvariantCulture)); return d < today ? d.AddYears(1) : d; }
        return Regex.Match(dated, @"(?<d>\d{1,2} [A-Z][a-z]+)(?<y> \d{4})?") is { Success: true } e && DateTime.TryParse(e.Groups["d"].Value + (e.Groups["y"].Success ? e.Groups["y"].Value : " " + today.Year), CultureInfo.InvariantCulture, DateTimeStyles.None, out var p) ? p < today ? p.AddYears(1) : p : null;
    }

    private Meaning? EvReadMore(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        var today = FrameClock().Date;
        var asks = AsksByForm(words) || words.EndsWith('?') || words.EndsWith('？');
        // "actually my boss say come at 5.30", 「老板让我五点半就到」, of a shift from six to ten: it begins then, and its end stays
        if (!asks && read.Kind is MeaningReader.Order or MeaningReader.Chat && EvBossComes.Match(words) is { Success: true } comes && (ArNamed(words, known, read) ?? (CwCards(3) is [{ } shift, ..] ? known.FirstOrDefault(l => l.Name.Equals(shift.Name, StringComparison.OrdinalIgnoreCase) && l.Start is not null) : null)) is { Due: false, Day: not null, Start: { } was9, End: { } ends9 } job && EvIsWork.IsMatch(job.Name)
            && EvHourOf(comes.Groups["h"].Value, zh, was9, later: false) is { } comesAt && comesAt != was9 && comesAt < ends9 && Math.Abs((comesAt.ToTimeSpan() - was9.ToTimeSpan()).TotalMinutes) <= 180)
        {
            FwHour(comesAt);
            return ArSay(read, "it begins then, and its end stays", job.Name, zh ? $"把{job.Name}的开始时间改到{comesAt:HH\\:mm}。" : $"Make {job.Name} start at {comesAt:HH\\:mm}.");
        }

        // 「好那就改吧」, "ok change it then", behind the card "be there early": the thing itself begins then, its end stays, and that card goes
        if (read is { Kind: MeaningReader.Order, Say: [{ } moves9] } && VerbOf(moves9.Trim().TrimEnd(ArDots), zh) == "move" && words.Length <= 40 && !HourSaid.IsMatch(words) && !SaysDay(words) && EvLastCards() is [{ Item: { Kind: "block", Start: { } early1, End: { } upTo1 } } card1] && Regex.IsMatch(card1.Name, "^(?:be there early|提前到场)", Loose)
            && known.FirstOrDefault(l => l is { Card: false, Due: false, Start: not null, End: not null, Day: not null } && DateOnly.FromDateTime(l.Day.Value) == card1.Item.Day && l.Start == upTo1 && moves9.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) is { } its1)
        {
            FwHour(early1, its1.End!.Value);
            FtCounted(its1.Day!.Value.Date);
            _seDays.Add(its1.Day.Value.Date);
            return ArSay(read, "the thing itself begins then, and the card in front of it goes", its1.Name, ArMove(its1.Name, its1.Day.Value.Date, its1.Day.Value.Date, early1, its1.End.Value, zh), zh ? $"不要{card1.Name}这张卡片了。" : $"Drop the card {card1.Name}.");
        }

        // 「牙医让我早到一刻钟」, "dentist said come 15 min earlier": a card in front of it as well
        if (!asks && !Regex.IsMatch(words, @"改|推|挪|开始|结束|提醒|\b(?:move|push|shift|starts?|ends?|instead|remind|wrap|finish)\b", Loose) && EvEarlyBy.Match(words) is { Success: true } sooner && MinutesSaid(EvDigits(sooner.Groups["n"].Value)) is { TotalMinutes: >= 5 and <= 120 } by9 && ArNamed(words, known, read) is { Due: false, Day: { } on9, Start: { } start9 } its9 && start9.ToTimeSpan() > by9 && !ArSpot.IsMatch(words) && !GwNotes.IsMatch(words) && !read.Say.Any(x => TcNote.IsMatch(x)) && read.Kind is MeaningReader.Order or MeaningReader.Chat
            // what begins at a fixed hour whoever comes (an exam, the dentist, a train); of a match, of a card that only waits, the start itself moves, as it was read
            && (EvIsWork.IsMatch(its9.Name) || EvFixedStart.IsMatch(its9.Name) && !(its9.Card && read is { Kind: MeaningReader.Order, Say: [{ } moved8] } && VerbOf(moved8.Trim().TrimEnd(ArDots), zh) == "move") || read is { Kind: MeaningReader.Order, Say: [{ } adds8] } && VerbOf(adds8.Trim().TrimEnd(ArDots), zh) == "add"))
        {
            var at9 = start9.Add(-by9);
            FwHour(at9, start9);
            // 「兼职老板让我礼拜天早一个钟到」: a shift begins then, and its end stays
            if (EvIsWork.IsMatch(its9.Name)) FwHour(its9.End ?? start9);
            if (EvIsWork.IsMatch(its9.Name)) return ArSay(read, "it begins then, and its end stays", its9.Name, zh ? $"把{its9.Name}的开始时间改到{at9:HH\\:mm}。" : $"Make {its9.Name} start at {at9:HH\\:mm}.");
            FtCounted(on9);
            _seDays.Add(on9.Date);
            // "we have to be at the concert 90 min early, add warm up for that": what they are there for is what it is called
            if (read is { Kind: MeaningReader.Order, Say: [{ } adds9] } && VerbOf(adds9.Trim().TrimEnd(ArDots), zh) == "add" && NewName(adds9.Trim().TrimEnd(ArDots), zh) is { Length: > 1 and < 40 } heard9 && words.Contains(heard9, StringComparison.OrdinalIgnoreCase) && !heard9.Contains(its9.Name, StringComparison.OrdinalIgnoreCase) && !its9.Name.Contains(heard9, StringComparison.OrdinalIgnoreCase))
                return ArSay(read, "to be there before it begins, for something of its own", its9.Name, zh ? $"加{heard9}，{FtDate(on9, true)}{at9:HH\\:mm}到{start9:HH\\:mm}。" : $"Add {heard9} on {FtDate(on9, false)} from {at9:HH\\:mm} to {start9:HH\\:mm}.");
            return ArSay(read, "to be there before it begins", its9.Name, zh ? $"加提前到场，{FtDate(on9, true)}{at9:HH\\:mm}到{start9:HH\\:mm}。" : $"Add be there early on {FtDate(on9, false)} from {at9:HH\\:mm} to {start9:HH\\:mm}.");
        }

        // 「看完牙和导师吃午饭」: something else on that day, and the dentist keeps its name
        // … and a meal is not eaten at the hour the dentist is over, unless it is the hour of that meal: then the hour is asked
        if (zh && !asks && EvAfterIt.Match(words) is { Success: true } after9 && (!(read is { Kind: MeaningReader.Order, Say: [{ } said9] } && VerbOf(said9.Trim().TrimEnd(ArDots), true) == "add") || Regex.IsMatch(after9.Groups["y"].Value, "午饭|中饭|晚饭|晚餐|午餐|夜宵|宵夜") && !Regex.IsMatch(words, "马上|直接|紧接着|立刻")) && known.Where(l => l is { Due: false, Day: not null } && GwNames(after9.Groups["v"].Value + after9.Groups["o"].Value, l.Name)).DistinctBy(l => l.Name).ToList() is [{ Day: { } thatDay } first9] && !known.Any(l => l.Name != first9.Name && GwNames(after9.Groups["y"].Value, l.Name)) && !HourSaid.IsMatch(words))
        {
            FtCounted(thatDay);
            _seDays.Add(thatDay.Date);
            return ArSay(read, "after it, on that day", first9.Name, $"加{after9.Groups["y"].Value.Trim()}，{FtDate(thatDay, true)}。");
        }

        // "the exam starts at 9 but i wanna be there by quarter to": a card in front of it, and the exam stays where it is
        if (!asks && (zh ? EvBeThereZh : EvBeThereEn).Match(words) is { Success: true } there && !ChangeAsked.IsMatch(words) && !Regex.IsMatch(words, @"\binstead\b|\bmoved?\b|\bnow\s+at\b|按.{1,8}(?:开始|记)|改|提前(?:到|了)", Loose) && !Regex.IsMatch(words[..there.Index], @"(?:他们?|她们?|师傅|公司|司机|对方|人家|老师|教练|客户)[^，,。让叫要我]{0,6}$|\b(?:they|he|she|driver|guy|coach|teacher)\b[^,.;]{0,16}$", Loose) && read.Kind is MeaningReader.Order or MeaningReader.Chat && ArNamed(words, known, read) is { Due: false, Day: { } on, Start: { } begins } goal
            // "its a surprise so we gotta be there at 7", of a card for half past seven that was just put there, and the reader moves it: it begins then
            && !(goal.Card && read is { Kind: MeaningReader.Order, Say: [{ } moved9] } && VerbOf(moved9.Trim().TrimEnd(ArDots), zh) == "move" && !Regex.IsMatch(words, @"\b(?:by|early|before|earlier|sign|check|warm|set\s*up)\b|提前|之前|先|签到|热身|准备|检票|安检|化妆", Loose))
            && (there.Groups["q"].Success ? (there.Groups["q"].Value.ToLowerInvariant() switch { "quarter" => 15, "ten" => 10, "five" => 5, "twenty" => 20, "twenty five" or "twenty-five" => 25, var q => int.TryParse(q, out var by) ? by : 0 }) is > 0 and var early ? begins.AddMinutes(-(begins.Minute == 0 ? early : begins.Minute + early)) : (TimeOnly?)null
                : EvHourOf(there.Groups["h"].Value, zh, begins, later: false)) is { } at && at < begins && begins - at <= TimeSpan.FromHours(3))
        {
            FwHour(at, begins);
            FtCounted(on);
            _seDays.Add(on.Date);
            return ArSay(read, "to be there before it begins", goal.Name, zh ? $"加提前到场{(EvThereTo.Match(words, there.Index) is { Success: true } to9 ? to9.Groups["x"].Value : string.Empty)}，{FtDate(on, true)}{at:HH\\:mm}到{begins:HH\\:mm}。" : $"Add be there early on {FtDate(on, false)} from {at:HH\\:mm} to {begins:HH\\:mm}.");
        }

        // "one more dentist visit two weeks later, same time", 「两周后同一时间再去看一次牙」: a new one, counted from the one that is there
        if (!asks && words.Length <= 90 && (zh ? EvOnceMoreZh : EvOnceMoreEn).Match(words) is { Success: true } more && known.Where(l => l is { Due: false, Day: not null, Start: not null, End: not null } && (zh ? EvOver(string.Empty, Regex.Replace(more.Groups["x"].Value, "一?[次趟回遍]", string.Empty), [l], null) is not null || GwNames(Regex.Replace(more.Groups["x"].Value, "一?[次趟回遍]", string.Empty), l.Name) : GwNames(more.Groups["x"].Value, l.Name))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } first1])
        {
            var (n1, u1) = (SeN(more.Groups["n"].Value) is > 0 and var many ? many : 1, more.Groups["u"].Value.ToLowerInvariant());
            var then1 = u1.StartsWith("month", StringComparison.Ordinal) || u1 == "月" ? first1.Day!.Value.Date.AddMonths(n1) : first1.Day!.Value.Date.AddDays(u1.StartsWith("day", StringComparison.Ordinal) || u1 == "天" ? n1 : 7 * n1);
            FwHour(first1.Start!.Value, first1.End!.Value);
            FtCounted(then1);
            _seDays.Add(then1);
            return ArSay(read, "once more, and the first one stays", first1.Name, zh ? $"加{first1.Name}，{FtDate(then1, true)}{first1.Start:HH\\:mm}到{first1.End:HH\\:mm}。" : $"Add {first1.Name} on {FtDate(then1, false)} from {first1.Start:HH\\:mm} to {first1.End:HH\\:mm}.");
        }

        // "need 15 more minutes after the dentist for the pharmacy", 「看完牙还要去药店，多留十五分钟」: right behind it, for that long, and it is not made longer itself
        if (!asks && words.Length <= 90 && (zh ? EvForAfterZh : EvForAfterEn).Match(words) is { Success: true } behind && MinutesSaid(EvDigits(Regex.Replace(behind.Groups["n"].Value, @"\b(?:more|extra)\s+", string.Empty, Loose))) is { TotalMinutes: >= 5 and <= 300 } long1
            && (zh ? EvOver(behind.Groups["v"].Value, behind.Groups["o"].Value, known, null) : known.Where(l => l is { Due: false, Day: not null, End: not null } && GwNames(behind.Groups["v"].Value, l.Name)).DistinctBy(l => (l.Name, l.Day)).ToList() is [{ } only1] ? only1 : null) is { Day: { } day1, End: { } over1 } && over1.ToTimeSpan() + long1 < TimeSpan.FromHours(24))
            return EvBehind(read, behind.Groups["x"].Value.Trim(), day1.Date, over1, long1, zh);
        if (read.Kind == MeaningReader.Ask && read.Say.Count == 2)
        {
            // "showings are 5.10 and 8.40, which one fits": the second one is later on that day
            if (Regex.Match(read.Say[0], @"\bat\s+(?<h>[1-6])[:.](?<m>\d{2})(?!\s*[ap]\.?m)", Loose) is { Success: true } show1 && Regex.Match(read.Say[1], @"\bat\s+(?<h>[1-9]|1[01])[:.](?<m>\d{2})(?!\s*[ap]\.?m)", Loose) is { Success: true } show2 && int.Parse(show2.Groups["h"].Value, CultureInfo.InvariantCulture) > int.Parse(show1.Groups["h"].Value, CultureInfo.InvariantCulture) && !Regex.IsMatch(words, @"\bmorning\b|\d\s*am\b", Loose))
                return read with { Say = [read.Say[0].Insert(show1.Index + show1.Length, " pm"), read.Say[1].Insert(show2.Index + show2.Length, " pm")] };
            return null;
        }

        if (read is not { Kind: MeaningReader.Order, Say.Count: > 0 }) return null;
        var heard = read;
        // "make it an evening later", heard as "Move call grandpa later.": how much later was said
        if (!zh && !ArAll.IsMatch(words) && read.Say is [{ } vague] && EvMovesLater.Match(vague.Trim()) is { Success: true } laterOf && ShiftSaid(OneSpelling.Of(words)) is { Days: not 0 } byDays && byDays.Time == TimeSpan.Zero)
            read = read with { Say = [$"Move {laterOf.Groups["x"].Value.Trim()} {Math.Abs(byDays.Days)} day{(Math.Abs(byDays.Days) == 1 ? string.Empty : "s")} {(byDays.Days < 0 ? "earlier" : "later")}."] };
        // 「不看了，取消吧」, heard as 「删掉看电影。」, with only a card of that name: the card goes, and nothing is deleted
        if (read.Say is [{ } deletes] && VerbOf(deletes.Trim().TrimEnd(ArDots), zh) == "delete" && TcUnwanted.IsMatch(words) && Regex.Match(deletes.Trim().TrimEnd(ArDots), "^(?:删掉|删除|取消|Delete|Cancel|Remove)\\s*(?<x>.{2,40})$", Loose) is { Success: true } gone1 && !known.Any(l => l is { Card: false, TaskCard: false } && (l.Name.Contains(gone1.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || gone1.Groups["x"].Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))
            && known.Where(l => (l.Card || l.TaskCard) && l.Name.Contains(gone1.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Name, l.Day)).ToList() is [{ } card2])
            read = read with { Say = [zh ? $"不要{card2.Name}这张卡片了。" : $"Drop the card {card2.Name}."] };
        // 「小组会能不能改到周一，看完牙马上开」: that the two lie side by side is how it was counted, and no order
        if (read.Say.Count > 1 && read.Say.Any(s => EvJoined.IsMatch(s.Trim()))) read = read with { Say = [.. read.Say.Where(s => !EvJoined.IsMatch(s.Trim()))] };
        if (read.Say.Count == 0) return null;
        // 「小组会的地点写线上，备注会议号812 345。」: one place, and the number stands behind it
        if (read.Say.Any(s => EvPlaceNote.IsMatch(s.Trim()))) read = read with { Say = [.. read.Say.Select(s => EvPlaceNote.Replace(s.Trim(), "${a}${p}（${n}）。"))] };
        // 「元旦晚上六点去姑姑家吃饭，九点走」, heard as two things: the second is when the first one is over
        if (read.Say is [{ } stays, { } leaves] && VerbOf(stays.Trim().TrimEnd(ArDots), zh) == "add" && VerbOf(leaves.Trim().TrimEnd(ArDots), zh) == "add" && NewName(leaves.Trim().TrimEnd(ArDots), zh) is { } goes1 && EvGoesHome.IsMatch(goes1.Trim()) && NewName(stays.Trim().TrimEnd(ArDots), zh) is { Length: > 1 } stay1
            && AkDaysOf(stays) is [var on1, ..])
        {
            TimeOnly? At1(string one, TimeOnly near) => IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(one, today), today)) is [var hour1, ..] && TimeOnly.TryParse(hour1.Start, CultureInfo.InvariantCulture, out var t1) ? t1 : FbHourIn(one, near);
            var from1 = At1(stays, new TimeOnly(18, 0));
            var till1 = from1 is { } begins1 ? At1(leaves, begins1.AddHours(1)) : null;
            if (from1 is { } a1 && till1 is { } b1 && b1 > a1 && b1.ToTimeSpan() - a1.ToTimeSpan() <= TimeSpan.FromHours(12))
            {
                FwHour(a1, b1);
                FtCounted(on1.Date);
                _seDays.Add(on1.Date);
                return ArSay(read, "the second is when the first one is over", null, zh ? $"加{stay1}，{FtDate(on1.Date, true)}{a1:HH\\:mm}到{b1:HH\\:mm}。" : $"Add {stay1} on {FtDate(on1.Date, false)} from {a1:HH\\:mm} to {b1:HH\\:mm}.");
            }
        }

        // 「周二开完会再写两小时实验报告」: right behind the meeting of that day
        if (zh && !asks && read.Say is [{ } then2] && VerbOf(then2.Trim().TrimEnd(ArDots), true) == "add" && !NtHasHour(words, today) && EvThenFor.Match(words) is { Success: true } after2 && MinutesSaid(EvDigits(words)) is { TotalMinutes: >= 10 and <= 480 } long2 && NewName(then2.Trim().TrimEnd(ArDots), true) is { Length: > 1 } what2
            && EvOver(after2.Groups["v"].Value, after2.Groups["o"].Value, known, after2.Groups["d"].Success && AkDaysOf(after2.Groups["d"].Value) is [var typed2] ? typed2.Date : null) is { Day: { } day2, End: { } over2 } && over2.ToTimeSpan() + long2 < TimeSpan.FromHours(24))
            return EvBehind(read, known.Any(l => (l.Due || l.TaskCard) && l.Name.Equals(what2, StringComparison.OrdinalIgnoreCase)) && !EvDeedName.IsMatch(what2) ? "写" + what2 : what2, day2.Date, over2, long2, true);
        // "remind me about the library book on sunday": a reminder of its own, and the task stays where it is
        if ((EvAbout.IsMatch(words) || zh && Regex.IsMatch(words, "提醒|[叫喊]我一声|(?:记得|到时候?|[天日号])[叫喊]我")) && read.Say is [{ } about] && !ArWantsBoth(words) && known.Where(l => l.Due || l.Day is not null).Where(l => about.Contains(l.Name, StringComparison.OrdinalIgnoreCase) || GwNames(words, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } its]
            && AkDaysOf(CwDated(words, today)).Select(d => d.Date).Distinct().ToList() is [var remindOn] && remindOn >= today && remindOn != its.Day?.Date && !NtHasHour(words, today) && MinutesSaid(words) is null && !Regex.IsMatch(words, @"\b(?:evening|night|morning|afternoon)\b|晚上|早上|上午|下午", Loose))
        {
            FtCounted(remindOn);
            _seDays.Add(remindOn);
            return ArSay(read, "a reminder of its own", its.Name, zh ? $"加{its.Name}提醒，{FtDate(remindOn, true)}全天。" : $"Add {its.Name} reminder on {FtDate(remindOn, false)}, all day.");
        }

        // "on 12.30" is an hour; "swimming in January", 「加家教，1月每周三…」: the month says which weeks, and is no part of the name
        if (read.Say.Any(s => EvOnHour.IsMatch(s))) read = read with { Say = [.. read.Say.Select(s => EvOnHour.Replace(s, "at ${h}"))] };
        // 「31号晚上七点先吃饭，十一点去倒数」: the evening goes on
        if (read.Say.Count is > 1 and <= 6 && (zh ? Regex.Matches(words, "晚上|今晚|明晚|当晚|夜里").Count : Regex.Matches(words, @"\b(?:evening|tonight|night)\b|\d\s*pm\b", Loose).Count) == 1 && !Regex.IsMatch(words, @"早上|上午|早晨|\bmorning\b|\d\s*am\b", Loose))
        {
            List<string> goesOn = [.. read.Say];
            TimeOnly? evening = null;
            for (var i = 0; i < goesOn.Count; i++)
            {
                var clear = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(goesOn[i], today), today)).FirstOrDefault(t => !t.AmPmUnclear);
                if (clear is { Start: { } c9 } && ArTime(c9) is { } at9) { evening = at9.Hour >= 17 ? at9 : null; continue; }
                if (evening is not { } from9 || (zh ? EvBareLateZh : EvBareLateEn).Match(goesOn[i]) is not { Success: true } late || (zh ? SpokenTimes.NumberIn(late.Groups["h"].Value) ?? (int.TryParse(late.Groups["h"].Value, out var z9) ? z9 : 0) : int.Parse(late.Groups["h"].Value, CultureInfo.InvariantCulture)) is not (>= 6 and <= 11 and var hour9) || hour9 + 12 <= from9.Hour) continue;
                goesOn[i] = zh ? goesOn[i].Insert(late.Groups["h"].Index, "晚上") : goesOn[i].Insert(late.Index + late.Length, " pm");
                evening = new TimeOnly(hour9 + 12, 0);
                FwHour(evening.Value);
            }

            if (!goesOn.SequenceEqual(read.Say)) read = read with { Say = goesOn };
        }

        List<string> say = [.. read.Say];
        // "done, picked it up", heard as "Drop the card pick up parcel.": it is done, and it still waits under To confirm
        if (EvDone.IsMatch(words) && say is [{ } dropped] && Regex.Match(dropped.Trim(), @"^Drop\s+the\s+card\s+(?<x>.+?)\.?$", Loose) is { Success: true } done && known.Any(l => l.TaskCard && l.Name.Equals(done.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase))) return read with { Say = [$"Mark {done.Groups["x"].Value.Trim()} as done."] };
        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i].Trim();
            // "Add pick up parcel tomorrow before 5.": something to be done until then
            if (!zh && EvBeforeHour.Match(OneSpelling.Of(one)) is { Success: true } until && AkDaysOf(until.Groups["d"].Value) is [var by] && FbHourIn("at " + until.Groups["h"].Value, new TimeOnly(15, 0)) is { } hour)
            {
                FwHour(hour);
                FtCounted(by.Date);
                say[i] = $"Add a task: {until.Groups["x"].Value.Trim().TrimEnd(',')}, due {FtDate(by.Date, false)} at {hour:HH\\:mm}.";
            }
            // "Add a task: pay rent, due the 1st, 450 quid.": what stands behind the day belongs to the name
            else if (EvTaskRest.Match(one) is { Success: true } rest && !NtHasHour(rest.Groups["r"].Value, today) && AkDaysOf(rest.Groups["r"].Value).Count == 0 && Regex.IsMatch(rest.Groups["r"].Value, @"\d"))
                say[i] = rest.Groups["a"].Value.TrimEnd() + (zh ? $"（{Regex.Replace(rest.Groups["r"].Value.Trim(), "^(?:备注|金额|一共|共|大概|数目)(?:是|为|写)?", string.Empty)}），{rest.Groups["due"].Value}。" : $" ({rest.Groups["r"].Value.Trim()}), {rest.Groups["due"].Value}.");
            // "Add Lab report 3 on Sunday, 2 hours long.", of the task of that name: time to work on it, and its hour is asked
            else if (VerbOf(one.TrimEnd(ArDots), zh) == "add" && !FbNewTask.IsMatch(one) && !NtHasHour(one, today) && MinutesSaid(one) is { TotalMinutes: >= 15 } && NewName(one.TrimEnd(ArDots), zh) is { Length: > 1 } worked && !EvDeedName.IsMatch(worked) && known.Any(l => (l.Due || l.TaskCard) && l.Name.Equals(worked, StringComparison.OrdinalIgnoreCase)) && one.IndexOf(worked, StringComparison.OrdinalIgnoreCase) is >= 0 and var at0)
                say[i] = one[..at0] + (zh ? "写" : "work on ") + one[at0..];
            // "Add call the bank tomorrow after lunch.": when is not what it is called
            else if (!zh && VerbOf(one.TrimEnd(ArDots), false) == "add" && !NtHasHour(one, today) && EvLooseAfter.Match(one) is { Success: true } loose && !known.Any(l => loose.Value.Contains(l.Name, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(l.Name, @"\b(?:lunch|dinner|breakfast|class|tea)\b", Loose) && loose.Value.Contains(Regex.Match(l.Name, @"\b(?:lunch|dinner|breakfast|class|tea)\b", Loose).Value, StringComparison.OrdinalIgnoreCase)))
                say[i] = one.Remove(loose.Index, loose.Length);
        }

        if (!say.SequenceEqual(read.Say))
        {
            NoteMeant("in plainer words: " + string.Join(" // ", say));
            return read with { Say = say };
        }

        // the one day that was typed stands in the only new thing: "new years day lunch at grandmas 12.30", read without its day
        if (say is [{ } dayless] && VerbOf(dayless.Trim().TrimEnd(ArDots), zh) == "add" && !FbNewTask.IsMatch(dayless.Trim()) && AkDaysOf(dayless).Count == 0 && WeekdaysIn(dayless).Count == 0 && NtHasHour(dayless, today) && AkDaysOf(CwDated(words, today)).Select(d => d.Date).Distinct().ToList() is [var saidOn] && saidOn >= today && WeekdaysIn(words).Count <= 1)
        {
            FtCounted(saidOn);
            var put = NtPutDay(dayless, saidOn);
            if (put != dayless) { NoteMeant("the day that was said: " + put); return read with { Say = [put] }; }
        }

        if (ReferenceEquals(heard, read)) return null;
        NoteMeant("in plainer words: " + string.Join(" // ", read.Say));
        return read;
    }
}

public static partial class FrameMessages
{
    public static string T476(IReadOnlyList<string> lines) => lines.Count == 0 ? PromptLanguage.A("这次聊天里还没有加过东西。", "Nothing was added in this chat yet.", "Belum ada apa-apa yang ditambah dalam perbualan ini.")
        : PromptLanguage.A("这次聊天里加的：", "Added in this chat:", "Yang ditambah dalam perbualan ini:") + "\n- " + string.Join("\n- ", lines);

    public static string T477() => PromptLanguage.A($"（还在{InterfaceNames.ToConfirm}里）", $" (still under {InterfaceNames.ToConfirm})", $" (masih di {InterfaceNames.ToConfirm})");
}
