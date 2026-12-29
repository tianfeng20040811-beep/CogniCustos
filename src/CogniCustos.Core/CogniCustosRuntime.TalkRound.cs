using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-26, from an eleventh lot of long everyday talks: which of the offered days are meant ("not Friday" had put down Friday), a remark that repeats what was just told ("so it ends at 11"),
/// the day before a thing, what comes after it, what is due before it, being late for it, and a change that is wanted after all.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string TrDayEn = @"(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?(?:\s+(?:of\s+)?(?:january|february|march|april|may|june|july|august|september|october|november|december))?|(?:january|february|march|april|may|june|july|august|september|october|november|december)\s+\d{1,2}",
        TrDayZh = @"(?:(?:这|下)个?)?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[号日]",
        TrOnlineEn = @"online|on\s+zoom|on\s+teams|in\s+person|face\s+to\s+face|physical|offline", TrOnlineZh = @"线上|网上|线下|现场";

    /// <summary>The order that was taken back last, as it was said.</summary>
    private (string Said, int Turn)? _takenBack;

    /// <summary>「等等别取消」 while a card waits: it stays.</summary>
    /// <summary>The first day of the cards just put down for one thing over several days: "in penang from 2 to 4 January".</summary>
    private DateTime? FirstOfRun() => _lastMade is ({ Count: > 1 } run, var at) && _turnNo - at <= 4 && run.Select(i => i.Title).Distinct(StringComparer.Ordinal).Count() == 1 ? run.Min(i => i.Day).ToDateTime(TimeOnly.MinValue) : null;

    private static readonly Regex TrKeepCard = new(@"^(?:(?:等等|等一?下|慢着|先等等|哎|别急|算了|不)[，,\s]*)*(?:还是)?(?:先)?(?:别|不要|不用|不)(?:取消|去掉|撤|删)(?:掉)?(?:它|这条|这个)?(?:了|吧)?[。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex TrBusy = new(@"\b(?:busy|not\s+free|no\s+good|won['’]?t\s+work|don['’]?t\s+work|(?:i\s+)?have\s+(?:class(?:es)?|work|an?\s+(?:exam|test|class)))\b|忙|有事|有课|要上课|有考试|来不了|没时间", Loose);

    private static int TrMinutes(string n, string unit)
    {
        var many = Regex.IsMatch(n, @"^half\b|^半$", Loose) ? 0.5 : int.TryParse(n, out var digits) ? digits : n.ToLowerInvariant() switch { "a" or "an" or "one" or "一" => 1, "two" or "两" or "二" => 2, "three" or "三" => 3, "four" or "四" => 4, _ => SpokenTimes.NumberIn(n) ?? 0 };
        var hours = Regex.IsMatch(unit, "h|小时|钟头", Loose);
        return (int)((many + (unit.Contains('半') ? 0.5 : 0)) * (hours ? 60 : 1));
    }

    private static readonly Regex
        // 「改成四点行不」 of the entry told last: a question, so it is only shown
        TrAskedZh = new(@"^(?:那么?|要不|要么|[，,\s])*(?:把它|把这个|它|这个)?(?:改成|改到|挪到|换到|换成|推到|提到|移到|放到|放在|调到)(?<w>[^，,。？?！!\n]{1,14}?)(?:的话)?[，,\s]*(?:行不行|行不|行吗|行么|可以吗|可以么|可不可以|好吗|好不好|成不成|成不|成吗|怎么样|如何)[？?。\s]*$", RegexOptions.CultureInvariant),
        // 「那还是周二吧」, "OK leave it on Tuesday", "Tuesday then" after another day was shown
        TrStayZh = new(@"^(?:那么?|算了|唉|哎|嗯|好吧|[，,\s])*(?:还是|就)(?:放|留|定)?(?:在)?(?<d>(?:这|下)?(?:周|星期|礼拜)[一二三四五六日天]|原来(?:的?(?:那天|时间|日子))?|原(?:定)?时间|老时间)(?:不变|不动)?(?:吧|好了|算了|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrStayEn = new(@"^\W*(?:(?:ok(?:ay)?|so|then|well|fine|alright|hm+|nah|no)[,.\s]+)*(?:(?:just\s+)?(?:keep|leave)\s+(?:it|that|this|the\s+\w+)?\s*(?:on|for|at)\s+(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)|(?:it\s+)?stays?\s+(?:on\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)|(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?=\s+(?:then|it\s+is|is\s+fine)))(?:\s+(?:then|it\s+is|is\s+fine|instead))*\s*[.!]*\s*$", Loose),
        // "what do I have to do now?", 「现在我要做什么」
        TrToDo = new(TpLeadEn + @"what\s+(?:else\s+)?(?:(?:do\s+i\s+(?:still\s+)?(?:have|need)\s+to\s+do)(?:\s+(?:now|right\s+now|next))?|should\s+i\s+do\s+(?:now|right\s+now|next))\s*\?*\s*$|^(?:那么?|[，,\s])*(?:(?:现在|目前|接下来)我?(?:要|该|得|应该|需要)|我(?:现在|目前|接下来)(?:要|该|得|应该|需要)|我(?:还)?(?:要|得))(?:做(?:些|点)?什么|干什么|干些什么)(?:事|呢|啊|呀)?[？?。\s]*$", Loose),
        // "put 2 hours on Saturday for revision"
        TrPutLong = new(TpLeadEn + @"(?:can\s+you\s+)?(?:put|add|keep|save|leave|set\s+aside|reserve|give\s+me|block(?:\s+out)?|i\s+(?:need|want))\s+(?:me\s+)?(?<n>(?:an?|one|two|three|four|half\s+an|\d{1,2}(?:\.5)?)\s+(?:hours?|minutes?))\s+(?<d>(?:on|this|next|tomorrow|today|tonight)\b[^,.?!\n]{0,24}?)\s+for\s+(?<x>(?!it\b|that\b|this\b|me\b|us\b)[^,.?!\n]{3,40}?)\s*[.!]*\s*$", Loose),
        // "its due on Monday now", "it's at 11 now" of the thing told last
        TrItsNow = new(TpLeadEn + @"(?:it['’]?s|it\s+is)\s+(?:now\s+)?(?<v>due\s+)?(?<w>(?:on|at|by|before|for)\s+[^,.?!\n]{1,30}?|tomorrow|today)(?<n>\s+now)?\s*[.!]*\s*$", Loose),
        TrNone = new(@"^\W*(?:no|nope|nah|no\s+thanks?|neither|none(?:\s+of\s+(?:them|those))?)\W*$|^(?:都)?(?:不|不用|不要|不行|不加)(?:了|吧)?[。！!\s]*$", Loose),
        // "make Friday the deadline for the lab report"
        TrMakeDeadline = new(TpLeadEn + @"(?:make|set)\s+(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\s+(?:as\s+)?the\s+(?:deadline|due\s+date)\s+(?:for|of)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s*[.!]*\s*$", Loose),
        // "move Monday to Tuesday" of the cards that wait, or of the one thing of that day
        TrDayToDay = new(TpLeadEn + @"(?:and\s+)?(?:move|change|shift|push)\s+(?:the\s+)?(?<a>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]?s)?(?:\s+(?:one|card|entry))?\s+to\s+(?<b>(?:next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s*[.!]*\s*$|^(?:那么?|把|[，,\s])*(?<a>(?:周|星期|礼拜)[一二三四五六日天])(?:的|那个|那次|那条|那场)?(?:改到|挪到|换到|移到|改成)(?<b>下?(?:周|星期|礼拜)[一二三四五六日天])(?:吧|了)?[。！!\s]*$", Loose),
        // "add 30 minutes" of the card or the entry told last
        TrMoreTime = new(TpLeadEn + @"(?:add|give\s+(?:it|me|us))\s+(?:another\s+)?(?<l>(?:an?|one|two|half\s+an|\d{1,3})\s*(?:more\s+)?(?:hours?|hrs?|minutes?|mins?))(?:\s+(?:more|extra|to\s+it|for\s+it|to\s+that))*\s*[.!]*\s*$|^(?:那么?|再|给它|多|[，,\s])*加(?<l>(?:半个?|一个|两个|\d{1,3}个?|十五|三十|二十|四十)(?:小时|钟头|分钟))(?:吧)?[。！!\s]*$", Loose),
        TrTitleBefore = new(@"^(?<t>[^\n]{3,60}?)\s+before\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{3,30})$", Loose),
        TrBeforeOnly = new(@"^\s*(?:(?:it['’]?s\s+)?due\s+)?(?:before|by|until)\s+(?:the|my|our)\s+[^,.:;?!\n]{3,30}?\s*[.!]*\s*$|^(?:在)?[^，,：:？?\n]{2,12}?(?:之前|以前|前)(?:吧|就行|交|做完|弄完)*[。！!\s]*$", Loose),
        TrToThatDay = new(@"\bto\s+(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:到|成|在|至)\s*(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天](?!(?:的)?(?:那?[次个场条张节])?(?:的)?(?:改|挪|换|调|推))", Loose),
        // "make Wednesday 7pm" of the cards on Monday and Wednesday
        TrThatDayAt = new(TpLeadEn + @"(?:and\s+)?(?:make|move|change|put|set|have)\s+(?:the\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]?s)?(?:\s+(?:one|card|entry|session))?\s+(?:to\s+|at\s+|be\s+(?:at\s+)?)?(?<h>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?|noon)(?:\s+(?:instead|please))?\s*[.!]*\s*$", Loose),
        // "no, I mean the library book" after "I finished the lab report"
        TrMeant = new(@"^\s*(?:(?:no|sorry|oh|wait|oops|not\s+that(?:\s+one)?)[,.\s]+)+(?:i\s+(?:mean|meant|said)\s+)?(?:the|my)\s+(?<x>[^,.?!\n]{3,30}?)\s*[.!]*\s*$", Loose),
        TrMeantZh = new(@"^(?:不是|不对|哎|错了|[，,\s])*我(?:说的?是?|指的?是?|是说|的意思是)(?:的)?(?:是)?[，,\s]*(?<r>[^，,。？?！!\n]{2,20}?(?:了|完))[。！!\s]*$", RegexOptions.CultureInvariant),
        TrDoneSaid = new(@"\b(?:finish(?:ed)?|done|completed?|handed\s+in|submitted|returned)\b|(?:完|好|交|还|做|写)了|(?:写|做|弄|交|还)完", Loose),
        TrFreeDay = new(TpLeadEn + @"(?:which|what)\s+days?\s+(?:is|are|am\s+i)\s+(?:the\s+)?(?:most\s+)?free(?:\s+(?:one|day))?\s*\?*\s*$", Loose),
        // "not Friday", "everything but Friday", 「周五那次不要了」
        TrNotEn = new(@"\b(?:not|drop|without|skip|remove|no|except(?:\s+for)?|but|leave\s+out|cancel|minus|can['’]?t(?:\s+do)?)\b", Loose),
        TrNotZh = new(@"不要|不行|除了|除去|去掉|去除|不加|不算|别|没空|不去|不用|没时间|不方便|不|删", RegexOptions.CultureInvariant),
        TrClashSpan = new(TpLeadEn + @"(?:what\s+does\s+(?:that|it|this)\s+clash\s+with|does\s+(?:that|it|this)\s+clash(?:\s+with\s+(?:anything|something))?|any\s+clash(?:es)?|(?:is\s+there\s+|do\s+i\s+have\s+)?anything\s+(?:else\s+)?(?:on\s+)?(?:then|(?:on\s+)?th[eo]se\s+days)|what\s+(?:else\s+)?do\s+i\s+have\s+(?:then|(?:on\s+)?th[eo]se\s+days))\s*\?*\s*$"
            + "|" + TpLeadZh + @"(?:这|那)?(?:几天|段时间|时候)?(?:会不会|会|有没有|有)?(?:跟|和|与)?(?:什么|别的|其他的?)?(?:安排|事情?)?(?:会|有|都)?(?:什么)?(?:冲突|撞上?|冲上?)(?:了)?(?:吗|没有?|什么|么)?[？?。\s]*$|" + TpLeadZh + @"(?:这|那)几天(?:还)?(?:有)?(?:别的|其他的?|什么)?(?:安排|事情?|日程)(?:吗|没有?|么)?[？?。\s]*$", Loose),
        // "so it ends at 11", 「那就是十一点结束」
        TrSoAtEn = new(@"^\s*(?:(?:ok(?:ay)?|and|then|ah|oh|right)[,\s]+)*(?:so\s+)(?:(?:it|that|this)(?:['’]?s|\s+is|\s+will\s+be)?|(?:the|my|our)\s+[^,.?!\n]{3,30}?)\s*(?<v>ends?|finish(?:es)?|over|done|starts?|begins?)?\s*(?:at|by)\s+(?<h>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?|noon|midnight)(?:[,\s]+(?:right|yeah|yes|correct|no|then))*\s*[?.!]*\s*$"
            + @"|^\s*(?:(?:ok(?:ay)?|and|then|ah|oh|so)[,\s]+)*(?:it|that|this)(?:['’]?s|\s+is|\s+will\s+be)?\s*(?<v>ends?|finish(?:es)?|over|done|starts?|begins?)?\s*(?:at|by)\s+(?<h>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?|noon|midnight)[,\s]+(?:right|yeah|correct|no|isn['’]?t\s+it|doesn['’]?t\s+it)\s*[?.!]*\s*$", Loose),
        TrSoAtZh = new(@"^(?:那么?|所以|好的?|嗯|[，,\s])*(?:那|所以)(?:么|就)?(?:就)?(?:是|它是|考试是|会是|课是)(?:到)?(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|一刻|三刻|\d{1,2}分?|[一二三四五]?十[一二三四五六七八九]?分?)?|[:：][0-5]\d))(?:就)?(?<v>结束|完|考完|开完|上完|散|开始|开)?(?:对吧|是吧|吧|咯|了|啊|啦|对不对|是不是|吗)*[？?。！!\s]*$"
            + @"|^(?:那么?|所以|[，,\s])*(?:是|它|考试|会|课)*(?:到)?(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:点(?:半|一刻|三刻|\d{1,2}分?)?|[:：][0-5]\d))(?:就)?(?<v>结束|完|考完|开完|上完|散|开始|开)(?:对吧|是吧|对不对|是不是|吧|吗)[？?。\s]*$", RegexOptions.CultureInvariant),
        // "the final is at 9, right?"
        TrIsAtRight = new(TpLeadEn + @"(?<x>(?:the|my|our)\s+[^,.?!\n]{3,40}?)\s+(?:is|starts|begins)\s+(?<w>(?:at|on)\s+[^,.?!\n]{1,24}?)[,\s]+(?:right|yeah|correct|isn['’]?t\s+it|no)\s*\?*\s*$", Loose),
        TrOnline = new(TpLeadEn + @"(?:is\s+(?:it|that|this)\s+|(?:it|that)['’]?s\s+)?(?:" + TrOnlineEn + @")\s+or\s+(?:" + TrOnlineEn + @")\s*\?*\s*$|" + TpLeadEn + @"is\s+(?:it|that|this)\s+(?:" + TrOnlineEn + @")\s*\?*\s*$|" + TpLeadZh + @"(?:它)?(?:是|要|在)*(?:" + TrOnlineZh + @")(?:开|上|考)?(?:的)?(?:还是|或者?)(?:" + TrOnlineZh + @")(?:开|上|考)?(?:的)?(?:啊|呢)?[？?。\s]*$|" + TpLeadZh + @"(?:它)?是(?:" + TrOnlineZh + @")(?:开|上|考)?(?:的)?吗[？?。\s]*$", Loose),
        TrItsOnline = new(TpLeadEn + @"(?:it['’]?s|it\s+is|that['’]?s)\s+(?:now\s+)?online(?:\s+(?:now|then))?\s*[.!]*\s*$", Loose),
        TrThenEn = new(@"^(?<a>\s*(?:put|make|have|do|hold|set)\s+(?:it|that|this)\s+(?:on\s+(?:zoom|teams|google\s*meet|webex)|online|in\s+person))\s+(?:then|please|instead)\s*[.!]*\s*$", Loose),
        TrThenZh = new(@"^(?:那么?|好的?|就|[，,\s])+(?=(?:改成|换成|改到|换到)(?:线上|网上|线下))", RegexOptions.CultureInvariant),
        // "how many days until the final", and then "and the lab report?"
        TrDaysLeft = new(@"\bhow\s+(?:many\s+days|long|soon)\b.*\b(?:until|till|to|left|before)\b|(?:离|距|到).{1,16}(?:几|多少)天|(?:还有|还剩|剩)(?:几|多少)天", Loose),
        TrAndXEn = new(@"^\s*(?:(?:and|what\s+about|how\s+about|ok(?:ay)?|then)[,\s]+)+(?:until\s+|till\s+|til\s+|to\s+|for\s+)?(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,30}?)\s*\?*\s*$", Loose),
        TrAndXZh = new(@"^(?:那么?|还有|[，,\s])*(?:离|距离?|到)?(?<x>[^，,。？?！!\n]{2,12}?)(?:呢|还有几天呢?)[？?\s]*$", RegexOptions.CultureInvariant),
        TrWeekly = new(@"^\s*(?:(?:and|ok(?:ay)?|also|(?:can|could)\s+(?:you|we|i)|please|pls|then|actually)[,\s]+)*(?:(?:make|set|have|let|do)\s+(?:it|that|this|(?:the\s+|my\s+)?[a-z][\w ]{2,40}?)\s+(?:(?:repeat(?:ing)?|happen|recur(?:ring)?)\s+)?|(?:repeat|do)\s+(?:it|that|this)\s+|(?:it|that)(?:['’]?s|\s+is|\s+repeats?|\s+happens?)\s+)?(?:repeat\s+)?(?:every\s+(?:single\s+)?week|weekly|each\s+week)(?:\s+(?:please|too|then|as\s+well))*\s*[.!]*\s*$"
            + @"|^(?:那么?|以后|把它|它|让它|而且|[，,\s])*每(?:一?个?)?(?:周|星期|礼拜)(?:都)?(?:要|这样|有|重复|来一次|一次|加|是|如此|去|做|开)*(?:吧|的|了)?[。！!\s]*$", Loose),
        TrAlsoHasEn = new(@"^\s*(?:(?:and|also|plus|oh|then|btw)[,\s]+)+(?:i(?:['’]?m|['’]?ve|\s+am|\s+have)?\s+)?(?:also\s+)?(?:(?:have|got|having|playing|doing|going\s+to)\s+)?(?:an?\s+)?(?<x>[a-z][^,.?!\n\d]{2,30}?)\s+in\s+the\s+(?<h>morning|afternoon|evening)(?:\s+(?:too|as\s+well))?\s*[.!]*\s*$", Loose),
        TrAlsoHasZh = new(@"^(?:那天|同一天|然后|对了|[，,\s])*(?<h>早上|上午|中午|下午|傍晚|晚上)(?:我们?)?(?:还|也)(?:约了?|有|要|得|想)(?:去)?(?:一?[个场次节])?(?<x>[^，,。？?！!\n\d]{2,12}?)[。！!\s]*$", RegexOptions.CultureInvariant),
        TrNoThing = new(@"^(?:空|时间|事情?|安排|什么|别的|哪些|点事)|吗$|呢$|^(?:time|free|something|nothing|anything|it|that|them)\b", Loose),
        TrWaitDont = new(@"^(?:(?:等等|等一?下|慢着|先等等|哎|别急)[，,\s]*)+(?:先)?(?:别|不要|不用)?(?:删|动|取消|改|加)?(?:了|吧)?[。！!\s]*$|^先(?:别|不要|不|不用)(?:删|动|取消|改|加)?(?:了|吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "ok let's do 6 January then, call it project review", 「那就6号，叫项目评审」, 「那天安排项目评审吧」
        TrLetsDoEn = new(TpLeadEn + @"(?:(?:let['’]?s|we\s+(?:can|could))\s+(?:do|say|take|go\s+(?:with|for)|make\s+it|pick)|make\s+it|i['’]?ll\s+take|go\s+with|do|take|pick)\s+(?:on\s+)?(?<d>" + TrDayEn + @")(?:\s+then)?[,\s]+(?:and\s+)?(?:call\s+it|name\s+it|for|it['’]?s\s+(?:for|the))\s+(?:the\s+|an?\s+)?(?<x>[^,.?!\n]{2,40}?)\s*[.!]*\s*$", Loose),
        TrLetsDoZh = new(@"^(?:那么?|就|好的?|行|定|选|放|[，,\s])*(?<d>" + TrDayZh + @")(?:吧|那天)?[，,\s]*(?:名字)?(?:就)?(?:叫|安排|用来|留给|写上?)\s*(?<x>[^，,。？?！!\n]{2,14}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrThatDayZh = new(@"^(?:那么?|好的?|就|行|[，,\s])*(?:那|这)一?天(?:就)?(?:安排|放|加|记|排|留给|用来)(?:上|一?个)?(?<x>[^，,。？?！!\n]{2,14}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "remind me to print my slip the day before", 「前一天提醒我打印准考证」
        TrDayBeforeEn = new(TpLeadEn + @"(?:can\s+you\s+)?remind\s+me\s+to\s+(?<x>[^,.?!\n]{2,50}?)\s+(?<p>the\s+(?:day|night|evening)\s+before)(?:\s+(?:it|that))?\s*[.!]*\s*$", Loose),
        TrDayBeforeZh = new(@"^(?:那么?|再|也|还有|另外|然后|[，,\s])*(?:提前一天|前一天|前一晚|头一天)(?<h>早上|上午|中午|下午|傍晚|晚上)?(?:再|要)?提醒我(?<x>(?!一下|$)[^，,。？?！!\n]{2,20}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "add lunch after it with Mia", 「考完跟小林吃午饭」
        TrAfterItEn = new(TpLeadEn + @"(?<a>(?:add|put|schedule|book|plan|have)\s+(?!(?:it|that|this)\b)[^,.?!\n]{2,40}?)\s+(?:right\s+|straight\s+)?after\s+(?:it|that|this)\b(?<b>\s+with\s+[^,.?!\n]{2,30}?)?\s*[.!]*\s*$", Loose),
        TrAfterItZh = new(@"^(?:那么?|然后|就|[，,\s])*(?:考|开|上|看|打|忙|弄|结束)(?:完|了)(?:了|试|会|课)?(?:以后|之后|后)?[，,\s]*(?<r>(?:再|就|我|要|想)*(?:和|跟|与|约)(?!你|您|我说|大家说)[^，,。？?！!说讲\n]{2,20}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "what is due before the group meeting?", 「小组会之前还有什么要交的」
        TrDueBeforeEn = new(TpLeadEn + @"(?:what(?:['’]?s|\s+is|\s+do\s+i\s+have|\s+have\s+i\s+got|\s+else|\s+must\s+i|\s+should\s+i|\s+needs?|\s+work)*|(?:is\s+|do\s+i\s+have\s+)?(?:there\s+)?anything(?:\s+else)?)(?:\s+(?:else|still|is|i\s+have|to\s+be))*\s+(?:due|to\s+(?:hand\s+in|submit|turn\s+in|finish)|hand(?:ed)?\s+in|submit(?:ted)?)\s+(?:before|by)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{3,30}?)\s*\?*\s*$", Loose),
        TrDueBeforeZh = new(@"^(?:那么?|在|请问|[，,\s])*(?<x>[^，,。？?！!\n]{2,12}?)(?:之前|以前|前)(?:我)?(?:还|都)*(?:(?:有|要|得|该)*(?:什么|哪些|啥)(?:东西|作业|任务|事)?(?:要|得)?(?:交|截止|到期|完成)|(?:要|得|该|需要)+(?:交|完成)(?:的)?(?:有)?(?:什么|哪些|啥)(?:东西|作业|任务|事)?|(?:有|还有)(?:没有)?(?:东西|作业|任务|事)?(?:要|得)(?:交|完成))(?:的)?(?:吗|呢|么)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "what if I'm late for the final?"
        TrLateEn = new(TpLeadEn + @"(?:(?:what\s+(?:if|happens\s+if|should\s+i\s+do\s+if|do\s+i\s+do\s+if)|am\s+i\s+in\s+trouble\s+if|is\s+it\s+(?:ok(?:ay)?|fine|alright|a\s+problem|bad)\s+if)\s+(?:i['’]?m|i\s+am|i\s+come|i\s+arrive|i\s+get\s+there|i\s+turn\s+up)|(?:can|could|may)\s+i\s+(?:come|be|arrive|turn\s+up|get\s+there))\s+(?:(?:a\s+(?:bit|little)|\d+\s+min(?:ute)?s?)\s+)?late(?:\s+(?:for|to)\s+(?<x>(?:(?:the|my|our)\s+)?[^,.?!\n]{3,40}?))?\s*\?*\s*$", Loose),
        TrClassZh = new(@"上课|课$|课上|教室|老师|\b(?:class|lecture|tutorial|lab|course|school)\b", Loose),
        TrLateZh = new(@"^(?:那么?|要是|如果|万一|我|[，,\s])*(?<x>[^，,。？?！!\n]{0,12}?)(?:要是|如果|万一)?(?:我)?(?:迟到|晚到|来晚|去晚|到晚)(?:了)?(?:[一二两三四五十\d]+分钟)?(?:怎么办|会怎么?样|会怎样|咋办|有什么后果|可以吗|行吗|还能进(?:去)?吗|还能考吗|还让考吗)[？?。\s]*$|^(?:那么?|请问|我|[，,\s])*(?<x>[^，,。？?！!\n]{0,12}?)(?:我)?(?:能不能|可不可以|可以|能)(?:迟到|晚到|晚点(?:儿)?(?:到|去|来)|晚去|晚来)(?:一?会儿|一下|一点儿?|几分钟|[一二两三四五六十\d]+分钟)?(?:吗|么|嘛)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "actually do it again" after an undo
        TrAgainEn = new(@"^\s*(?:(?:no|ok(?:ay)?|oh|wait|hmm|sorry|actually|please|well)[,\s]+)*(?:do\s+(?:it|that)\s+(?:again|after\s+all|anyway)|redo(?:\s+(?:it|that))?|(?:change|move|put)\s+(?:it|that)\s+(?:again|after\s+all)|(?:i\s+)?(?:do\s+)?want\s+(?:it|that)\s+(?:after\s+all|again)|do\s+it\s+then)(?:\s+(?:please|after\s+all))*\s*[.!]*\s*$", Loose),
        TrAgainZh = new(@"^(?:算了|不对|哎|那么?|嗯|[，,\s])*还是(?:要)?(?:改|挪|换)(?:了|一下)?(?:吧|好了)?[。！!\s]*$|^(?:还是)?(?:再改一次|重做|再改回去|按刚才的改|照刚才(?:那样|的)改)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrDayBeforeItEn = new(TpLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:please\s+)?remind\s+me\s+to\s+(?<x>(?=[^,.?!\n]*\b(?:it|that|them)\b)[^,.?!\n]{2,50}?)\s+(?<p>(?:the|a)\s+(?:day|night|evening)\s+before)(?:\s+(?:it|that))?\s*[.!]*\s*$", Loose),
        TrDayBeforeItZh = new(@"^(?:那么?|再|也|还有|另外|然后|好的?|[，,\s])*(?:记得)?提醒我(?:在)?(?<p>提前一天|前一天|前一晚|头一天|头天)(?<h>早上|上午|中午|下午|傍晚|晚上)?(?:的时候)?(?:要|得)?(?<x>[^，,。？?！!\n]{1,20}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrThereEarlyEn = new(TpLeadEn + @"(?:but\s+)?(?:i|we)(?:['’]?d)?\s+(?:should|need\s+to|have\s+to|must|gotta|got\s+to|want\s+to|better|ought\s+to)\s+(?<x>(?:be|get|arrive|check\s+in|leave|set\s+off|go|reach)\b[^,.?!\n]{0,40}?)\s+(?:about\s+|at\s+least\s+)?(?<n>an?|one|two|three|four|\d{1,2}|half\s+an)\s+(?<u>hours?|hrs?|minutes?|mins?)\s+(?:before(?:\s*hand)?(?:\s+(?:it|that|then|take\s?off))?|early|earlier|in\s+advance|ahead)\W*$", Loose),
        TrThereEarlyZh = new(@"^(?:那么?|我|我们|还|就|也|不过|但是?|[，,\s])*(?:得|要|需要|必须|应该|最好|打算)(?:至少)?(?:提前|早)(?:个)?(?<n>半|一|两|二|三|四|\d{1,2}|[一二三四五六]?十[一二三四五六七八九]?)(?<u>个?半?小时|个?钟头|分钟)(?:就)?(?:要|得)?(?<x>(?:到|去|出发|出门|赶到|过去|走)[^，,。？?！!\n]{0,10}?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrWhenThereEn = new(TpLeadEn + @"(?:and\s+|also\s+)?(?:remind\s+me\s+to\s+|i\s+(?:need|have)\s+to\s+|don['’]?t\s+let\s+me\s+forget\s+to\s+)?(?<x>(?:text|call|message|tell|ring|phone|email|let)\s+(?:(?:my|the|our)\s+)?[a-z]+(?:\s+(?:know|and\s+[a-z]+))?)\s+(?:when|once|after|as\s+soon\s+as)\s+(?:i|we)(?:['’]?(?:m|re|ve)|\s+am|\s+are|\s+have)?\s+(?:land(?:ed)?|arrived?|get\s+(?:there|home|back|in)|there|home|back|out|off)\W*$", Loose),
        TrWhenThereZh = new(@"^(?:那么?|再|还|也|然后|对了|[，,\s])*(?:等)?(?:我)?(?:到了|到那边|落地|下飞机|下车|到家|回到家|回来|到站)(?:了)?(?:以后|之后|后|的时候)?[，,\s]*(?:再|就|要|得|我)*(?:记得|别忘了|提醒我|提醒一下我)?(?:要|得)?(?<x>(?:给|跟|打|发)[^，,。？?！!\n]{2,14}?)(?:吧|啊|哦)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TrTimeToldEn = new(TpLeadEn + @"what\s+time\s+did\s+i\s+(?:say|tell\s+(?:them|him|her|everyone)|write|put(?:\s+(?:in|down|there))?|give\s+(?:them|him|her))(?:\s+(?:again|it\s+was|it\s+is))?\W*$", Loose),
        TrTimeToldZh = new(@"^(?:那么?|等下|等等|诶|[，,\s])*(?:我)?(?:刚才|刚刚|刚)?(?:跟(?:他们|大家|组员|组里))?(?:说|写|发|定|告诉(?:他们|大家|组员))的?(?:时间)?(?:是)?几点(?:来着|啊|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TrWhatTime = new(TpLeadEn + @"(?:what\s+time|when)\s+(?:would|will)\s+(?:that|it)\s+be(?:\s+(?:then|now|exactly))?\s*\?*\s*$", Loose),
        // "block 2 hours for that one" right after "which one should I do first?"
        TrFirstAsked = new(@"\bfirst\b|(?:先|最)(?:做|弄|写|交|急|着急)*(?:哪|什么)|哪(?:个|件|项|一个)(?:最)?(?:先|急)", Loose),
        TrThatOne = new(@"\b(?:for|on|to|do|start|finish)\s+(?<o>that\s+one|it|that)\b|(?:给|为|把|做|写|弄)(?<o>它|这个|那个)", Loose),
        TrNextOne = new(TpLeadEn + @"(?:whatever[,\s]+|never\s*mind[,\s]+|anyway[,\s]+)*when(?:['’]?s|\s+is)\s+the\s+next\s+(?:one|time)\s*\?*\s*$|^(?:算了|没事|哦|那么?|不管了|[，,\s])*下(?:一)?(?:次|回|场|个)(?:是|在)?(?:什么时候|啥时候|哪一?天|几[号点]|周几)(?:啊|呢)?[？?。\s]*$", Loose),
        TrRoute = new(TpLeadEn + @"(?:what(?:['’]?s|\s+is)\s+the\s+(?:quickest|fastest|best|shortest|easiest)\s+(?:way|route)|how\s+(?:do|can|should)\s+i\s+(?:get|go|walk))\s+(?:to\s+get\s+)?from\s+[^,.?!\n]{2,30}?\s+to\s+(?<p>[^,.?!\n]{2,30}?)\s*\?*\s*$|^(?:请问|那么?|[，,\s])*从[^，,。？?！!\n]{1,12}?(?:到|去)(?<p>[^，,。？?！!\n]{1,12}?)(?:怎么走|怎么去|走哪)(?:最快|最近|比较快|方便|好)?[？?。\s]*$", Loose),
        TrFitIn = new(TpLeadEn + @"(?:can|could)\s+i\s+(?:fit|squeeze)\s+(?:in\s+)?(?:an?\s+|some\s+)?(?<x>[^,.?!\n]{2,30}?)(?:\s+in)?(?:\s+(?:there|then|between|before|after|that\s+day|in\s+between))?\s*\?*\s*$|^(?:那么?|[，,\s])*中间(?:还)?(?:能|可以|来得及|够不够|够)(?:去|做|抽空)*(?<x>[^，,。？?！!\n]{2,12}?)(?:吗|么|不)[？?。\s]*$", Loose),
        TrLateCosts = new(@"^(?:那么?|所以|也就是说?|[，,\s])*(?:迟|晚)(?:交)?(?<n>\d|[一二两三四五六七])天(?:就是|就|会|要|等于|是)*(?:扣|少)(?:掉)?[^，,。？?！!\n]{1,8}(?:吧|吗|了|咯|对吧)*[？?。\s]*$", RegexOptions.CultureInvariant),
        TrPutThat = new(TpLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:put|add|save|note)\s+(?:it|that|this)\s+(?:in|on|to|into)\s+(?:my|the)\s+(?:calendar|tasks|task\s+list|schedule)(?:\s+(?:then|please|too))*\s*[.!]*\s*$|^(?:那么?|好的?|就|帮我|把它|把这个|[，,\s])*(?:放进|加进|加到|记进|写进|放到)(?:我的)?(?:日历|日程|任务)(?:里)?(?:面)?(?:吧|去)?[。！!\s]*$", Loose),
        TrStyleOf = new(@"^\s*(?:(?:and|now|then|ok(?:ay)?|but|can\s+you|please)[,\s]+)*make\s+(?:that|the|this|my)\s+(?:message|text|msg|letter|email|mail|note|one|draft)\s+(?:a\s+(?:bit|little)\s+)?(?<s>(?:more\s+)?(?:short(?:er)?|long(?:er)?|polite(?:r)?|formal|casual|friendly|simple(?:r)?))\s*[.!]*\s*$", Loose),
        TrWithAtPlace = new(@"^\s*(?:(?:and|also|it['’]?s)\s+)*(?<w>with\s+[^,.?!\n\d]{2,30}?)[,\s]+(?<p>(?:in|at)\s+(?!\d)[^,.?!\n]{2,30}?)\s*[.!]*\s*$|^(?:那|就|还有|是|[，,\s])*(?<w>(?:和|跟|与|约)[^，,。？?！!\n\d]{1,10}?(?:一起)?)[，,\s]*(?<p>(?:在|去)[^，,。？?！!\n]{2,16}?)(?:见|见面|吧)?[。！!\s]*$", Loose);

    /// <summary>"not Friday", "Monday and Wednesday", 「周五那次不要了」 to "you gave more than one day. Which one?": those that are left. Null: another answer.</summary>
    private string? OfTheDaysOffered(OpenFrame open, string message, bool english)
    {
        if (open.Waiting != "conflict" || open.InARow || open.DateOptions.Count < 2 || open.Date is not null || message.Length > 50) return null;
        var today = FrameClock().Date;
        var said = ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).ToHashSet();
        var named = open.DateOptions.Where(o => said.Contains(o.Date.Date) || message.Contains(o.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        var without = (english ? TrNotEn : TrNotZh).IsMatch(message) || TrBusy.IsMatch(message);
        if (named.Count == 0 || !without && named.Count < 2) return null;
        // 「周六晚上六点吃饭，记一下」 is a thing of its own, no answer to "which day?"
        if (!without && (HourSaid.IsMatch(message) || BareHourIn(message) is not null || message.IndexOfAny(['「', '“', '"']) >= 0)) return null;
        var kept = without ? open.DateOptions.Except(named).ToList() : named;
        if (kept.Count == 0) return null;
        open.DateOptions = kept;
        Log?.Invoke("of the days offered: " + string.Join(", ", kept.Select(k => k.Text)));
        return kept.Count == 1 ? kept[0].Text : english ? "all of them" : "都加";
    }

    /// <summary>What stands on the days of a trip, asked while it is still open whether each of them gets an entry.</summary>
    private async Task<ChatReply?> ClashOfSpanAsync(OpenFrame open, string message, CancellationToken ct)
    {
        if (!open.InARow || open.DateOptions.Count < 2 || !TrClashSpan.IsMatch(message)) return null;
        var (from, to) = (open.DateOptions[0].Date.Date, open.DateOptions[^1].Date.Date);
        var there = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Day.Date >= from && a.Day.Date <= to).Select(a => a.Line).ToList();
        return Wait(open, open.Waiting, FrameMessages.T299(from, to, there) + "\n" + FrameMessages.T108(open.Title, open.DateOptions[0].Text, open.DateOptions[^1].Text, open.DateOptions.Count));
    }

    /// <summary>「那还是周二吧」, "Tuesday then" after another day was only shown for an entry of that Tuesday: its line; null when the words are about something else.</summary>
    private async Task<string?> StaysAsync(string text, bool english, CancellationToken ct)
    {
        if (text.Length > 50 || (english ? TrStayEn : TrStayZh).Match(text) is not { Success: true } stay || CurrentFrame is { Waiting: not "none" } || _wouldBeAt is not { } shownAt || _turnNo - shownAt.Turn is < 1 or > 3 || _lastAtOnce is { } made && made.Turn >= shownAt.Turn) return null;
        if ((await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Title.Equals(shownAt.Title, StringComparison.OrdinalIgnoreCase)).ToList() is not [var still]) return null;
        var day = stay.Groups["d"].Value;
        return day.StartsWith('原') || day.StartsWith('老') || await TpDayAsync((english ? "on " : string.Empty) + day, ct).ConfigureAwait(false) is { } on && on.Date == still.Day.Date ? still.Line : null;
    }

    /// <summary>「还是周二吧」 after the entry went from Tuesday to Wednesday: the day it stood on before.</summary>
    private async Task<bool> StoodOnAsync(string said, string was, string now, bool english, CancellationToken ct)
    {
        if (said.StartsWith('原') || said.StartsWith('老')) return true;
        if (await TpDayAsync((english ? "on " : string.Empty) + said, ct).ConfigureAwait(false) is not { } day) return false;
        return OnThatDay(was, day) && !OnThatDay(now, day);
    }

    /// <summary>Whether a line told in either language is about that day: a line is written in the language of its answer, and this turn's is not known yet.</summary>
    private bool OnThatDay(string line, DateTime day) => new[] { "zh", "en", "ms" }.Any(code => line.Contains(AnswerDates.Day(day, FrameClock().Date, code), StringComparison.OrdinalIgnoreCase));

    private static (int Hour, int Minute)? TrClock(string said)
    {
        var s = said.Trim().ToLowerInvariant();
        if (s is "noon") return (12, 0);
        if (s is "midnight") return (0, 0);
        if (Regex.Match(s, @"^(?<h>\d{1,2})(?:[:.：](?<m>[0-5]\d))?\s*(?:[ap]\.?m\.?)?$") is { Success: true } en) return (int.Parse(en.Groups["h"].Value, CultureInfo.InvariantCulture), en.Groups["m"].Success ? int.Parse(en.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);
        if (Regex.Match(s, @"(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：](?<m>[0-5]\d)|点(?<r>.*))$") is not { Success: true } zh || SpokenTimes.NumberIn(zh.Groups["h"].Value) is not { } hour) return null;
        var rest = zh.Groups["r"].Value.TrimEnd('分');
        return (hour, zh.Groups["m"].Success ? int.Parse(zh.Groups["m"].Value, CultureInfo.InvariantCulture) : rest.Length == 0 ? 0 : rest is "半" ? 30 : rest is "一刻" ? 15 : rest is "三刻" ? 45 : SpokenTimes.NumberIn(rest) ?? 0);
    }

    /// <summary>What was said in the shortest way, in words that are known.</summary>
    private async Task<string?> TrPlainerAsync(string text, bool english, int before, CancellationToken ct)
    {
        if (TrOnline.IsMatch(text) && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false }) return english ? "where is it?" : "在哪";
        // 「晚上还约了打球」, "and I have badminton in the evening" right after a card or an entry of one day: another thing on that day, so 「七点」 behind it is its hour (3B, 12-26)
        if ((english ? TrAlsoHasEn : TrAlsoHasZh).Match(text) is { Success: true } alsoHas && alsoHas.Groups["x"].Value.Trim() is { Length: > 1 } hasToo && !TrNoThing.IsMatch(hasToo) && !SaysDay(text) && (_lastMade is ([var madeOne], var madeAt) && madeAt == before ? madeOne.Day.ToDateTime(TimeOnly.MinValue) : TalkDay()) is { } thatDay0)
            return english ? $"add {hasToo} on {DayText(thatDay0, true)} in the {alsoHas.Groups["h"].Value.ToLowerInvariant()}" : $"加个日程，{DayText(thatDay0, false)}{alsoHas.Groups["h"].Value}{hasToo}";
        if (TrItsOnline.IsMatch(text) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false }) return "the place is online";
        if (english && TrThenEn.Match(text) is { Success: true } then) return then.Groups["a"].Value.Trim();
        if (!english && TrThenZh.Match(text) is { Success: true } thenZh) return text[thenZh.Length..];
        if (english && TrIsAtRight.Match(text) is { Success: true } right && await SlOneAsync(right.Groups["x"].Value, ct).ConfigureAwait(false) is { } said) return $"is the {said} {right.Groups["w"].Value.Trim()}?";
        // "and the lab report?" after "how many days until the final"
        if (_last.Said is { Length: > 0 } last && TrDaysLeft.IsMatch(last) && (english ? TrAndXEn : TrAndXZh).Match(text) is { Success: true } andX && (await SaidThingAsync(andX.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)).Count is >= 1 and <= 3)
            return english ? $"how many days until the {andX.Groups["x"].Value.Trim()}?" : $"离{andX.Groups["x"].Value.Trim()}还有几天";
        if (!english && TrKeepCard.IsMatch(text) && CurrentFrame is { StagedIds.Count: > 0 } keeps && PendingStaged(keeps).Count > 0 && !(_toDelete is var (_, askedDrop) && askedDrop == before)) return "留着吧";
        if (!english && TrWaitDont.IsMatch(text)) return _toDelete is var (_, asked) && asked == before ? "不用了" : CurrentFrame is { StagedIds.Count: > 0 } waits && PendingStaged(waits).Count > 0 ? "先别加" : null;
        // a day that was free, and what goes there
        if (TalkDay() is { } day)
        {
            if ((english ? TrLetsDoEn : TrLetsDoZh).Match(text) is { Success: true } lets && lets.Groups["x"].Value.Trim() is { Length: > 1 } what && !SaysDay(what))
            {
                // 「那就6号」 of the 6th of January that was just looked at
                var on = Regex.Match(lets.Groups["d"].Value, @"^(?:the\s+)?(\d{1,2})(?:st|nd|rd|th|[号日])?$", Loose) is { Success: true } n && int.Parse(n.Groups[1].Value, CultureInfo.InvariantCulture) == day.Day ? DayText(day, english) : lets.Groups["d"].Value.Trim();
                return english ? $"put {what} on {on}" : $"加个日程，{on}{what}";
            }

            if (!english && TrThatDayZh.Match(text) is { Success: true } thatDay && thatDay.Groups["x"].Value.Trim() is { Length: > 1 } its && !SaysDay(its) && !HourSaid.IsMatch(its)) return $"加个日程，{DayText(day, false)}{its}";
        }

        // "wait when do i hand it in", "then remind me to print it the day before"; 「那提醒我前一天去打印」
        if ((english ? TrDayBeforeItEn : TrDayBeforeItZh).Match(text) is { Success: true } eveIt && await FocusAsync(4, ct).ConfigureAwait(false) is { } itsEve)
        {
            var does = eveIt.Groups["x"].Value.Trim();
            var evening = Regex.IsMatch(eveIt.Groups["p"].Value, "night|evening|晚", Loose);
            if (english && !evening) return $"add a task: {Regex.Replace(does, @"\b(?:it|that|them)\b", "the " + itsEve.Name, Loose)}, due {DayText(itsEve.Day.AddDays(-1), true)}";
            if (english) return $"remind me to {Regex.Replace(does, @"\b(?:it|that|them)\b", "the " + itsEve.Name, Loose)} on {DayText(itsEve.Day.AddDays(-1), true)}{(evening ? " evening" : string.Empty)}";
            return $"{DayText(itsEve.Day.AddDays(-1), false)}{(eveIt.Groups["h"].Value is { Length: > 0 } half ? half : evening ? "晚上" : string.Empty)}提醒我{(Regex.IsMatch(does, "^(?:打印|打|交|看|复习|写|改|准备|做|检查|带|还|买|取)(?:一下|好|完)?$") ? does + itsEve.Name : does)}";
        }

        // "i should be at the airport 2 hours before", 「得提前两个小时到机场」: a thing of its own, so long before the one just told (12-26)
        if ((english ? TrThereEarlyEn : TrThereEarlyZh).Match(text) is { Success: true } early && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false, Start: { } goes } trip
            && early.Groups["x"].Value.Trim() is { Length: > 1 } isThere && TrMinutes(early.Groups["n"].Value, early.Groups["u"].Value) is > 0 and <= 600 and var sooner && goes.ToTimeSpan().TotalMinutes >= sooner)
        {
            var atHour = goes.AddMinutes(-sooner);
            return english ? $"add {isThere} on {DayText(trip.Day, true)} at {atHour.ToString("HH:mm", CultureInfo.InvariantCulture)}" : $"加个日程，{DayText(trip.Day, false)}{atHour.ToString("HH:mm", CultureInfo.InvariantCulture)}{isThere}";
        }

        // "and text my mum when i land", 「到了记得给我妈发消息」: the student does that, on that day; "Hi! When I land." was the text for her
        if ((english ? TrWhenThereEn : TrWhenThereZh).Match(text) is { Success: true } landed && landed.Groups["x"].Value.Trim() is { Length: > 2 } duty && await FocusAsync(4, ct).ConfigureAwait(false) is { Task: false } journey)
            return english ? $"remind me to {duty} on {DayText(journey.Day, true)}" : $"{DayText(journey.Day, false)}提醒我{Regex.Replace(duty, "^(?<v>给|跟)我(?:(?<m>妈)妈?|(?<m>爸)爸?|(?=[^的]))", "${v}${m}${m}")}";
        // "what time did i tell them", 「我说的是几点来着」
        if ((english ? TrTimeToldEn : TrTimeToldZh).IsMatch(text))
        {
            // of a text about "the meeting": the only one there is ahead
            var toldOf = (await FocusAsync(4, ct).ConfigureAwait(false))?.Name ?? (_talkSoFar.TakeLast(3).Any(x => Regex.IsMatch(x.Said, @"开会|会议|小组会|\bmeeting\b", Loose))
                && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && Regex.IsMatch(a.Title, @"会$|会议|\bmeeting\b", Loose)).Select(a => a.Title).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var meeting] ? meeting : null);
            if (toldOf is { Length: > 0 }) return english ? $"when is the {toldOf}?" : $"{toldOf}是什么时候";
        }

        if (english && TrDayBeforeEn.Match(text) is { Success: true } eve0 && !Regex.IsMatch(eve0.Groups["p"].Value, "night|evening", Loose) && ((await FocusAsync(4, ct).ConfigureAwait(false))?.Day ?? FirstOfRun()) is { } of0) return $"add a task: {eve0.Groups["x"].Value.Trim()}, due {DayText(of0.AddDays(-1), true)}";
        if (english && TrDayBeforeEn.Match(text) is { Success: true } eve && ((await FocusAsync(4, ct).ConfigureAwait(false))?.Day ?? FirstOfRun()) is { } of) return $"remind me to {eve.Groups["x"].Value.Trim()} on {DayText(of.AddDays(-1), true)}{(eve.Groups["p"].Value.Contains("night", StringComparison.OrdinalIgnoreCase) || eve.Groups["p"].Value.Contains("evening", StringComparison.OrdinalIgnoreCase) ? " evening" : string.Empty)}";
        if (!english && TrDayBeforeZh.Match(text) is { Success: true } eveZh && ((await FocusAsync(4, ct).ConfigureAwait(false))?.Day ?? FirstOfRun()) is { } ofZh) return !eveZh.Groups["h"].Success && !eveZh.Value.Contains("晚") ? $"加个任务：{eveZh.Groups["x"].Value.Trim()}，{DayText(ofZh.AddDays(-1), false)}截止" : $"{DayText(ofZh.AddDays(-1), false)}{eveZh.Groups["h"].Value}提醒我{eveZh.Groups["x"].Value.Trim()}";
        if (english && TrAfterItEn.Match(text) is { Success: true } after && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } first) return $"{after.Groups["a"].Value.Trim()}{after.Groups["b"].Value.TrimEnd()} after the {first.Name}";
        if (!english && TrAfterItZh.Match(text) is { Success: true } afterZh && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } firstZh) return $"{firstZh.Name}之后{Regex.Replace(afterZh.Groups["r"].Value.Trim(), "^(?:再|就|我|要|想)+", string.Empty)}";
        if (TrWhatTime.IsMatch(text) && await FocusAsync(2, ct).ConfigureAwait(false) is not null) return "when is it?";
        // the change that was taken back is wanted after all
        if ((english ? TrAgainEn : TrAgainZh).IsMatch(text) && _takenBack is var (order, backAt) && _turnNo - backAt <= 2) return order;
        if (english && TrFreeDay.IsMatch(text)) return SaidBefore(2).Any(t => TpNextWeek.IsMatch(t)) ? "when am I free next week?" : "when am I free this week?";
        // "no, I mean the library book" after "I finished the lab report"
        if (SaidBefore(2).Any(t => TrDoneSaid.IsMatch(t)) && english && TrMeant.Match(text) is { Success: true } meant && (await SaidThingAsync(meant.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)) is [{ Task: true }]) return $"the {meant.Groups["x"].Value.Trim()} is done";
        if (!english && TrMeantZh.Match(text) is { Success: true } meantZh) return meantZh.Groups["r"].Value.Trim();
        // one of the cards that wait, by its day
        if (english && TrThatDayAt.Match(text) is { Success: true } dayAt && CurrentFrame is { StagedIds.Count: > 1 } two && PendingStaged(two).Count > 1) return $"change the {dayAt.Groups["d"].Value} one to {dayAt.Groups["h"].Value.Trim()}";

        // "which one first?", and then "block 2 hours for that one"
        if (_dayListed is { Count: > 1 } list && _listedTurn == before && _last.Said is { Length: > 0 } was && TrFirstAsked.IsMatch(was) && TrThatOne.Match(text) is { Success: true } one && text.Length > 12 && await OfLineAsync(list[0], null, _turnNo, ct).ConfigureAwait(false) is { } nearest)
            return text.Remove(one.Groups["o"].Index, one.Groups["o"].Length).Insert(one.Groups["o"].Index, (english && !nearest.Task ? "the " : string.Empty) + nearest.Name);
        if (TrNextOne.IsMatch(text) && await FocusAsync(1, ct).ConfigureAwait(false) is null)
        {
            var ahead = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var question in SaidBefore(3))
                if (ahead.Where(a => question.Contains(a, StringComparison.OrdinalIgnoreCase)).ToList() is [var its]) return english ? $"when is the {its}?" : its + "是什么时候";
        }

        if (!english && TrAskedZh.Match(text) is { Success: true } asks && SlIsWhen(asks.Groups["w"].Value.Trim(), false) && CurrentFrame is not { Waiting: not "none" } && await FocusAsync(2, ct).ConfigureAwait(false) is { Card: null } of9) return $"{of9.Name}改到{asks.Groups["w"].Value.Trim()}行吗";
        var stayed = (english ? TrStayEn : TrStayZh).Match(text);
        if (stayed is { Success: true } back && _lastAtOnce is { } moved && _turnNo - moved.Turn is >= 1 and <= 3 && (_wouldBeAt is not { } since || since.Turn <= moved.Turn)
            && await StoodOnAsync(back.Groups["d"].Value, moved.Was, moved.Now, english, ct).ConfigureAwait(false)) return english ? "undo" : "撤销";
        // "keep it on Monday" of a thing that is on Monday
        if (stayed.Success && await FocusAsync(2, ct).ConfigureAwait(false) is { } itsDay && stayed.Groups["d"].Value is { Length: > 1 } sameDay && !sameDay.StartsWith('原') && !sameDay.StartsWith('老') && await TpDayAsync((english ? "on " : string.Empty) + sameDay, ct).ConfigureAwait(false) is { } dayOfIt && dayOfIt.Date == itsDay.Day.Date) return "when is it?";
        if (TrToDo.IsMatch(text) && _last.Answer is null && _guided is null) return english ? "what tasks do I have?" : "我有哪些任务";
        if (english && TrPutLong.Match(text) is { Success: true } longFor)
        {
            var onThat = Regex.Replace(longFor.Groups["d"].Value.Trim(), @"\b(?:mon|tue|wed|thu|fri|sat|sun)\b", m => m.Value[..2].ToLowerInvariant() switch { "mo" => "monday", "tu" => "tuesday", "we" => "wednesday", "th" => "thursday", "fr" => "friday", "sa" => "saturday", _ => "sunday" }, Loose);
            return Regex.IsMatch(longFor.Groups["x"].Value, @"^(?:the|my|our)\s", Loose) ? $"block {longFor.Groups["n"].Value} for {longFor.Groups["x"].Value.Trim()} {onThat}" : $"block {longFor.Groups["n"].Value} {onThat} for {longFor.Groups["x"].Value.Trim()}";
        }

        if (english && TrMakeDeadline.Match(text) is { Success: true } deadline && await SlOneAsync(deadline.Groups["x"].Value, ct).ConfigureAwait(false) is { } dueOne) return $"move the {dueOne} to {deadline.Groups["d"].Value}";
        if (TrMoreTime.Match(text) is { Success: true } more && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false, Start: not null }) return english ? NwReader && Regex.IsMatch(text, @"\bgive\s+it\b", Loose) && !Regex.IsMatch(text, @"\b(?:another|more|extra)\b", Loose) ? $"make it {more.Groups["l"].Value.Trim()} long" : $"extend it by {Regex.Replace(more.Groups["l"].Value, @"\s+more\s+", " ", Loose).Trim()}" : $"延长{more.Groups["l"].Value}";
        // "what if I'm late" right after the late rule
        if (_planTalk is { } lateTalk && lateTalk.Turn == before && (english ? TrLateEn : TrLateZh).Match(text) is { Success: true } lateOf && lateOf.Groups["x"].Value.Trim().Length == 0) return english ? "what if I hand it in late?" : "迟交怎么办";
        if (english && TrItsNow.Match(text) is { Success: true } itsNow && (itsNow.Groups["v"].Success || itsNow.Groups["n"].Success || Regex.IsMatch(text, @"\bnow\b", Loose)) && SlIsWhen(Regex.Replace(itsNow.Groups["w"].Value.Trim(), @"^(?:by|before|for)\s+", "on ", Loose), true)
            && await FocusAsync(2, ct).ConfigureAwait(false) is { } nowOf && nowOf.Task == itsNow.Groups["v"].Success) return $"the {nowOf.Name} is {(nowOf.Task ? "due " : string.Empty)}{itsNow.Groups["w"].Value.Trim()} now";
        if (TrRoute.Match(text) is { Success: true } route) return english ? $"how do I get to {route.Groups["p"].Value.Trim()}?" : route.Groups["p"].Value.Trim() + "怎么走";
        if (TrFitIn.Match(text) is { Success: true } fit && fit.Groups["x"].Value.Trim() is { Length: > 1 } wish && !SaysDay(wish) && !HourSaid.IsMatch(wish))
        {
            _wished = (english ? wish : WithoutGe(wish), _turnNo);
            if ((_twoTold is var (a1, b1, told1) && _turnNo - told1 <= 2 ? (a1, b1, told1) : _manyListed is { Lines: [var c1, var d1] } both && _turnNo - both.Turn <= 2 ? (c1, d1, both.Turn) : ((string, string, int)?)null) is var (a, b, told) && told <= before && (await AheadAsync(ct).ConfigureAwait(false)).Where(x => x.Line == a || x.Line == b).Select(x => x.Day.Date).Distinct().OrderBy(d => d).ToList() is { Count: > 0 } on)
                return on.Count == 1 ? english ? $"am I free on {DayText(on[0], true)}?" : $"{DayText(on[0], false)}有空吗" : english ? $"when am I free from {DayText(on[0], true)} to {DayText(on[^1], true)}?" : $"{DayText(on[0], false)}到{DayText(on[^1], false)}什么时候有空";
            if (TalkDay() is { } there) return english ? $"am I free on {DayText(there, true)}?" : $"{DayText(there, false)}有空吗";
            var from0 = FrameClock().Date;
            return english ? $"when am I free from {DayText(from0, true)} to {DayText(from0.AddDays(6), true)}?" : $"{DayText(from0, false)}到{DayText(from0.AddDays(6), false)}什么时候有空";
        }

        if (!english && TrLateCosts.Match(text) is { Success: true } costs && _last.Said is { Length: > 0 } late && SlLateSaid.IsMatch(late)) return $"迟交{costs.Groups["n"].Value}天扣多少";
        // "put that in my calendar" right after the week of the assignment was told: its day is asked
        if (TrStyleOf.Match(text) is { Success: true } style) return "make it " + style.Groups["s"].Value.Trim();
        return null;
    }

    private static readonly Regex
        TrKeptZh = new(@"^(?:那么?|就|反正|[，,\s])*(?<x>[^，,。？?]{1,14}?)(?:的?那[场个次条张])?(?:就|还是|都|的时间)*(?:照旧|不变|不动|不改了?|照常|原样|按原来的(?:时间)?)(?:吧|就行|就好|哈|了)?$", RegexOptions.CultureInvariant),
        TrKeptEn = new(@"^(?:(?:and|so|ok(?:ay)?|then|but)[,\s]+)*(?:the\s+|my\s+)?(?<x>[^,.?]{2,40}?)\s+(?:stays?|remains?|is\s+staying)\s+(?:the\s+same|as\s+(?:it\s+)?(?:is|was)|unchanged|put|where\s+it\s+is)$", Loose);

    private async Task<ChatReply?> RoundToldAsync(string message, string text, bool english, CancellationToken ct)
    {
        // another day was only shown, and it stays where it is
        if (await StaysAsync(text, english, ct).ConfigureAwait(false) is { } still) return Listed(message, FrameMessages.T224([still]), [still]);
        // 「周日那场照旧」, "the dentist stays the same": told, and nothing is asked (12-27)
        if (!AsksByForm(message) && !message.TrimEnd().EndsWith('?') && !message.TrimEnd().EndsWith('？') && (english ? TrKeptEn : TrKeptZh).Match(text) is { Success: true } kept)
        {
            var (called, ahead1) = (kept.Groups["x"].Value.Trim(), (await AheadAsync(ct).ConfigureAwait(false)).ToList());
            var ofDay1 = await TpDayAsync((english ? "on " : string.Empty) + called, ct).ConfigureAwait(false) is { } keptDay ? ahead1.Where(a => !a.Task && a.Day.Date == keptDay.Date).ToList() : [];
            var keptOne = ofDay1.Count == 1 ? ofDay1[0].Line : await OneThingAsync(called, ct).ConfigureAwait(false) is { } keptName ? ahead1.Where(a => PlannerTools.SplitPlace(a.Title).Title.Trim().Equals(PlannerTools.SplitPlace(keptName).Title.Trim(), StringComparison.OrdinalIgnoreCase)).Select(a => a.Line).ToList() is [var its1] ? its1 : null : null;
            if (keptOne is not null) return Listed(message, FrameMessages.T224([keptOne]), [keptOne]);
        }

        // "move Monday to Tuesday" with a card on Monday and one on Wednesday
        if (TrDayToDay.Match(text) is { Success: true } move && CurrentFrame is { Waiting: "none", StagedIds.Count: > 1 } many && PendingStaged(many) is { Count: > 1 } cards
            && await TpDayAsync((english ? "on " : string.Empty) + move.Groups["a"].Value, ct).ConfigureAwait(false) is { } from && await TpDayAsync((english ? "on " : string.Empty) + move.Groups["b"].Value, ct).ConfigureAwait(false) is { } to
            && cards.Where(c => Field(c.Proposal.Payload, "date") == from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList() is [var ofDay]) return ReviseCard(ofDay.Id, new PendingRevision(message, to, null, null, null, false, null));
        // "block 2 hours for the library book tomorrow morning": the name is that of the task
        if (english && NxKeepEn.Match(text) is { Success: true } keep && !HourSaid.IsMatch(keep.Groups["z"].Value) && RelativeDates.LongIn(keep.Groups["n"].Value) is > 0 and var takes && !NxItself.IsMatch(keep.Groups["x"].Value.Trim())
            && (await SaidThingAsync(keep.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)) is [{ Task: true } todo] && await TpDayAsync(keep.Groups["z"].Value, ct).ConfigureAwait(false) is { } onDay)
        {
            var timed = NewFrame("typed", message);
            var z = keep.Groups["z"].Value.ToLowerInvariant();
            (timed.Title, timed.Takes, timed.Date, timed.DateWords) = (PlannerTools.SplitPlace(todo.Title).Title.Trim(), takes, onDay, DayText(onDay, true));
            timed.Half = z.Contains("morning", StringComparison.Ordinal) ? "上午" : z.Contains("afternoon", StringComparison.Ordinal) ? "下午" : z.Contains("evening", StringComparison.Ordinal) || z.Contains("night", StringComparison.Ordinal) ? "晚上" : null;
            return await NextStepAsync(timed, message, ct).ConfigureAwait(false);
        }

        // "so it ends at 11", 「那就是十一点结束」: yes or no, by the thing told last
        if (_turnNo > 1 && (english ? TrSoAtEn : TrSoAtZh).Match(text) is { Success: true } at && TrClock(at.Groups["h"].Value) is var (hour, minute) && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false, Start: { } start } it)
        {
            var end = Regex.IsMatch(at.Groups["v"].Value, @"end|finish|over|done|结束|完|散", Loose);
            if ((end ? it.End : start) is { } stands) return Listed(message, FrameMessages.T210(stands.Hour % 12 == hour % 12 && stands.Minute == minute, [it.Line]), [it.Line]);
        }

        // "put that in my calendar" right after the week of the assignment was told: its day is asked
        if (_turnNo > 1 && TrPutThat.IsMatch(text) && _planTalk is { } told9 && told9.Turn == _turnNo - 1 && PlanSpoken() is { Length: > 1 } part && CurrentFrame is not { Waiting: not "none" })
        {
            var f = NewFrame("typed", message);
            f.Title = part;
            if (TitleExam.IsMatch(part)) return Wait(f, "date", FrameMessages.T1(part));
            f.IsTask = true;
            return Wait(f, "due", PromptLanguage.A($"「{part}」", $"\"{part}\": ", $"\"{part}\": ") + FrameMessages.AskDue(), [new ChatAction(FrameMessages.NoDue(), Act(f, "nodue"))]);
        }

        // "make it weekly"
        if (TrWeekly.IsMatch(text) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false } weekly) return FrameReply(FrameMessages.T87(weekly.Day, weekly.Start?.ToString("HH:mm", CultureInfo.InvariantCulture)));
        // "what is due before the group meeting?"
        if ((english ? TrDueBeforeEn : TrDueBeforeZh).Match(text) is { Success: true } due && await SlOneAsync(due.Groups["x"].Value, ct).ConfigureAwait(false) is { } name && await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) is { } limit)
        {
            var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Day.Date <= limit.Day.Date && a.Line != limit.Line).Select(a => a.Line).ToList();
            return tasks.Count == 0 ? FrameReply(FrameMessages.T274NoneBefore(limit.Day)) : Listed(message, FrameMessages.T274Before(limit.Day, tasks), tasks);
        }

        // "what if I'm late for the final?"
        if ((english ? TrLateEn : TrLateZh).Match(text) is { Success: true } late && !(late.Groups["x"].Value.Trim().Length == 0 && _planTalk is { } plan && plan.Turn == _turnNo - 1))
        {
            var x = late.Groups["x"].Value.Trim();
            var of = x.Length > 1 ? await SlOneAsync(x, ct).ConfigureAwait(false) is { } named ? await StandsNowAsync(named, null, _turnNo, ct).ConfigureAwait(false) : null : await FocusAsync(3, ct).ConfigureAwait(false);
            if (of is { Task: false }) return Listed(message, FrameMessages.T300(of.Line, TitleExam.IsMatch(of.Name)), [of.Line]);
            // no such entry: the class of a course that is not in the calendar
            if (x.Length == 0 || TitleClass.IsMatch(x) || TitleExam.IsMatch(x) || TitleMeet.IsMatch(x) || TrClassZh.IsMatch(x)) return FrameReply(FrameMessages.T356());
        }

        return null;
    }
}

public static partial class FrameMessages
{
    /// <summary>What stands on the days of a trip that is not put down yet.</summary>
    public static string T299(DateTime from, DateTime to, IReadOnlyList<string> lines) => lines.Count == 0
        ? PromptLanguage.A($"{PlainDay(from)}到{PlainDay(to)}，日历和任务里没有别的。", $"Nothing else is in your calendar or your tasks from {PlainDay(from)} to {PlainDay(to)}.", $"Tiada perkara lain dalam kalendar atau tugas anda dari {PlainDay(from)} hingga {PlainDay(to)}.")
        : PromptLanguage.A($"{PlainDay(from)}到{PlainDay(to)}已经有：\n- {string.Join("\n- ", lines)}", $"From {PlainDay(from)} to {PlainDay(to)} there is already:\n- {string.Join("\n- ", lines)}", $"Dari {PlainDay(from)} hingga {PlainDay(to)} sudah ada:\n- {string.Join("\n- ", lines)}");

    /// <summary>Whether the student may come late, with no entry it could be of.</summary>
    public static string T356() => PromptLanguage.A(
        "能不能晚到，要问老师或对方，我这里看不出来。要我写一句话告诉他们，就说告诉谁、晚多久。",
        "Whether you can come late is for your lecturer or the people there to say; I can't see that here. If you want me to write them a message, tell me who it is for and how late you will be.",
        "Sama ada anda boleh datang lewat perlu ditanya kepada pensyarah atau pihak berkenaan; saya tidak dapat mengetahuinya di sini. Jika anda mahu saya menulis mesej kepada mereka, beritahu saya untuk siapa dan berapa lewat.");

    /// <summary>What happens when the student comes late: for the people there to say.</summary>
    public static string T300(string line, bool exam) => exam
        ? PromptLanguage.A($"迟到了还能不能进场，要由老师或考试办公室决定，我这里看不出来。考前先问一句最稳妥。现在记的是：{line}。", $"Whether you may still go in is for the lecturer or the exam office to say; I can't tell from here. Best ask before the day. It stands at: {line}.", $"Sama ada anda masih boleh masuk ditentukan oleh pensyarah atau pejabat peperiksaan; saya tidak dapat mengetahuinya. Sebaiknya tanya lebih awal. Yang dicatat: {line}.")
        : PromptLanguage.A($"早点跟对方说一声就好。要我写这句话，就说一声要告诉谁、晚多久。日程没有改，还是：{line}。", $"Best let them know early. If you want me to write that message, tell me who it is for and how late you will be. The entry is not changed: {line}.", $"Sebaiknya maklumkan lebih awal. Jika anda mahu saya menulis mesej itu, beritahu saya untuk siapa dan berapa lewat. Entri tidak diubah: {line}.");
}
