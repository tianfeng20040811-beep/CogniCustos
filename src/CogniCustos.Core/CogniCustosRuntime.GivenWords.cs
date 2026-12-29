using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-28, two more writers of everyday talk (251 turns, asked for the first time): what the student's own words say plainly and was heard otherwise, or was thrown away by an older
// check. "sorry i meant sunday" is the question before once more; 「不用那么多 半个小时就行」 counts from where the thing stood; "by mid January" has a day; what is told and not to be put
// down is not put down.

public static partial class FrameMessages
{
    /// <summary>12-28: something was told, and it is not to be put down.</summary>
    /// <summary>"confirm", and there is nothing to confirm.</summary>
    public static string T468() => PromptLanguage.A("现在没有等你确认的东西。", "Nothing is waiting for you to confirm.", "Tiada apa-apa yang menunggu pengesahan anda.");

    public static string T466() => PromptLanguage.A("好，这件事不记。日历和任务都没有动。", "OK, that is not put down. Your calendar and your tasks are as they were.", "Baik, perkara itu tidak dicatat. Kalendar dan tugas anda kekal seperti sedia ada.");

    /// <summary>12-28: whether a thing comes before (or after) a day or another thing.</summary>
    public static string T467(bool yes, bool same, bool before, string line, string what) => PromptLanguage.A(
        same ? $"就在那一天：{line}。" : $"{(yes ? "对" : "不是")}：{line}，在{what}{(before ? "之前" : "之后")}。",
        same ? $"It is on that very day: {line}." : $"{(yes ? "Yes" : "No")}: {line}. That is {(before ? "before" : "after")} {what}.",
        same ? $"Pada hari itu juga: {line}." : $"{(yes ? "Ya" : "Tidak")}: {line}. Itu {(before ? "sebelum" : "selepas")} {what}.");
}

public sealed partial class CogniCustosRuntime
{
    private const string GwDayEn = @"(?:on\s+)?(?:the\s+)?(?:(?:this|next|coming)\s+)?(?:today|tonight|tomorrow|tmrw?|tmr|tomoz|mon(?:day)?|tue(?:s(?:day)?)?|wed(?:s|nesday)?|thu(?:rs(?:day)?)?|fri(?:day)?|sat(?:urday)?|sun(?:day)?|weekend|\d{1,2}(?:st|nd|rd|th)(?:\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)?|\d{1,2}\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}(?:st|nd|rd|th)?)";
    private const string GwDayZh = @"(?:大?后天|明天|今天|今晚|明晚|后晚|(?:这|下|上)?个?(?:周|星期|礼拜)(?:[一二三四五六日天]|末)|(?:(?:\d{1,2}|[一二三四五六七八九十]{1,3})月)?(?:\d{1,2}|[一二三四五六七八九十]{1,3})(?:号|日))";
    private const string GwHour = @"(?:(?:凌晨|早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[点點](?:半|[一三]刻|\d{1,2}分?|[一二三四五]?十[一二三四五六七八九]?分?|零?[一二三四五六七八九]分)?钟?|[:：]\d\d)|\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\b\.?)?)";

    private static readonly Regex
        // "sorry i meant sunday", 「哦不 我是问后天的」
        GwMeantDay = new(@"^\W*(?:(?:oh|sorry|no+|nope|wait|hmm+|ah|oops|ok(?:ay)?|actually|and|but)[,.!\s]+)*(?:i\s+(?:mean|meant)|(?:i\s+was|i['’]?m|i\s+am)\s+asking\s+(?:about|for)|not\s+(?:that|today|tomorrow)[,\s]+(?:i\s+meant?\s+)?)\s*(?<d>" + GwDayEn + @")(?:\s+(?:sorry|instead|actually|though|tho))?\W*$"
            + @"|^\W*(?:(?:哦|噢|啊|呃|诶|哎|不是?|不对|错了|说错了?|抱歉|不好意思|对不起|等等)[，,。！!\s]*)*我(?:是|想|要)?(?:在)?(?:问|说|指|看|讲)的?(?:是)?\s*(?<d>" + GwDayZh + @")(?:的|呢|啦|啊|那天)*\W*$", Loose),
        GwAnyDay = new(@"\b" + GwDayEn + @"\b|" + GwDayZh, Loose),
        // "my sister's birthday is 3 jan, don't put it in, just remind me the day before"
        GwDayBefore = new(@"^\W*(?:(?:oh|and|also|btw|by\s+the\s+way)[,\s]+)*(?<x>(?!it\b|that\b|this\b)[a-z][^,.?!]{2,40}?)(?:\s+is|['’]s)\s+(?<d>" + GwDayEn + @")\b.*\bremind\s+me\s+(?:about\s+it\s+|of\s+it\s+)?(?:on\s+)?(?:the|a|one)\s+day\s+(?:before|ahead|earlier)\b.{0,12}$"
            + @"|^\W*(?:(?:哦|对了|还有|那个)[，,\s]*)*(?<x>[^，,。？?]{2,16}?)(?:是|在)(?<d>" + GwDayZh + @")[，,。\s].*?(?:提前一天|前一天|头一天)(?:再|来|就)?提醒(?:我|我一下|一下|一声|我一声)?(?:就行|就好|就可以|吧)?\W*$", Loose),
        // 「不用那么多 半个小时就行」, "half an hour is enough"
        GwLess = new(@"不(?:用|要|必)(?:那么|这么)?(?:多|久|晚|早)|太(?:多|久|晚|早)了?|(?:就|只|才|也)?(?:够|行|好|可以)(?:了|啦|吧)?\W*$|少(?:一)?点|\b(?:enough|only|just|plenty|less|will\s+do|is\s+fine|too\s+(?:much|long|late|early))\b", Loose),
        // what may stand around it: anything more, and the sentence is about something else ("put it into the note, 15 minutes before is enough")
        GwAroundLess = new(@"(?:半个?|[一两二三四五六七八九十]+个?半?|\d+(?:\.\d+)?个?半?)\s*(?:小时|钟头|分钟?|刻钟)|\b(?:half\s+an\s+hour|an?\s+hour(?:\s+and\s+a\s+half)?|\d+(?:\.\d+)?\s*(?:hours?|hrs?|h|minutes?|mins?|min)|(?:five|ten|fifteen|twenty|thirty|forty|one|two|three)\s+(?:hours?|minutes?|mins?))\b|不(?:用|要|必)|那么|这么|往后|往前|提前|推迟|其实|等等|可以|[多久晚早太少点了就只才也够行好吧啦哦噢嗯啊诶哎不对推挪改延到]|\b(?:enough|only|just|plenty|less|will|do|is|fine|too|much|long|late|early|no|not|need|for|that|this|actually|hmm+|wait|oh|ok(?:ay)?|it|by|make|sorry|later|earlier|back|push|move|should|would|be|good|and|so)\b|\W", Loose),
        GwNotes = new(@"备注|提醒|记(?:一)?(?:下|个|上)|\b(?:note|remind|write)\b", Loose),
        GwLetGo = new(@"算了|[他她它]|还没|确定|\b(?:he|she|it|they|never\s*mind|sure|yet)\b", Loose),
        GwOnlyNothing = new(@"先?放着|没事|记错了?|搞错了?|看错了?|说错了?|不用了?|还是|原来|这样|照旧|保持|这件?事?|那件?事?|[这那个它我你就了吧好嗯哦唉哎啊先行]|\b(?:good|ok(?:ay)?|no+|nah|wait|it|that|this|as|is|the|way|just|then|for|now|like|so|my|mistake|bad|i|was|wrong|sorry|all|fine|actually|oh|yeah|yes|please|pls|thanks?|thank\s+you|never\s*mind|there|alone)\b|\W", Loose),
        GwDropsCard = new(@"^不要.+卡片|^Drop\s+the\s+card\b", Loose),
        GwOfLength = new(@"长|时长|[开上做排学]\s*(?:半|一|两|\d)|\blong\b|\blasts?\b|\bmeeting\s+is\b", Loose),
        GwMonthPart = new(@"(?<m>这个?月|本月|下个?月|(?:\d{1,2}|[一二三四五六七八九十]{1,3})月|月)份?的?(?<p>上旬|中旬|下旬|初|中(?![午间])|底|末)|\b(?<p>early|mid(?:dle)?|late|(?:the\s+)?(?:beginning|start|middle|end))(?:\s+of|[-\s])\s*(?<m>(?:the|this|next)\s+month|jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?)\b", Loose),
        GwNextWeek = new(@"\bnext\s+week\b(?!end)|下个?(?:周|星期|礼拜)(?![一二三四五六日天末])", Loose),
        GwThisWeek = new(@"\bthis\s+week\b(?!end)|\bend\s+of\s+(?:the|this)\s+week\b(?!end)|(?:这个?|本)(?:周|星期|礼拜)(?![一二三四五六日天末])", Loose),
        GwLastDay = new(@"[，,]\s*[^，,。]*?(?:截止|之?前)。?$|,?\s*\b(?:due|by|before)\s+[^,.]+\.?$", Loose),
        GwNotDown = new(@"(?:别|不要|不用|不必|甭|无需|不需要)(?:再|帮我|给我|把它|把这个)*(?:写|记|加|放|添|录)(?!错|得|住|混|清|挂)(?:上去|进去|下来|上|进|到|在)?(?:我的?)?(?:日历|日程|待办|任务)?(?:里面?|上面?|中)?(?:东西)?(?:了|啦|哈|哦)?(?=\W|$|我|吧)"
            + @"|\b(?:do\s*n[o'’]?t|dont|no\s+need\s+to|need\s*n[o'’]?t|not\s+to)\s+(?:actually\s+|really\s+|even\s+|have\s+to\s+)?(?:put|write|add|note|save|record|enter|log|jot)\s+(?:(?:it|that|this|them|anything|any\s+of\s+it)\b\s*)?(?:down\b|in(?:to)?\b|on(?:to)?\b|to\b)?\s*(?:the\s+|my\s+)?(?:calendar|list|schedule|there|to-?\s?do(?:\s+list)?)?", Loose),
        GwStillOrders = new(@"提醒|改|挪|换|推迟|提前|而是|只要|(?:加|记|放|写|排|约)(?:个|一|上|到|在|成|为)|\b(?:remind|add|put|move|change|make|set|write|text|tell|but|just|instead)\b", Loose),
        GwFillers = new(@"对了|那个?|哦|嗯|好的?|行|我?自己(?:来)?(?:会)?记(?:着|得|住)?|已经有了?|有了|知道了|谢谢|这件?事?|这个|你|吧|了|就|\b(?:ok(?:ay)?|oh|no|it['’]?s|its|already|there|thanks?|then|so|and|please|pls)\b|\W", Loose),
        GwNotYet = new(@"\b(?:do\s*n[o'’]?t|dont)\s+(?:change|move|touch|do|update|write)\s*(?:it|that|this|anything)?\s*(?:first|yet|for\s+now)\b|先(?:别|不要|不用|不)(?:帮我)?(?:改|动|换|挪|写)", Loose),
        // what I do myself later: 「我明天再改」, "I'll tell you tomorrow"
        GwSelfLater = new(@"\bi(?:['’]?ll|\s+will)\s+\w+|我[^，,。\s]{0,8}(?:再|自己)(?:改|换|动|挪|定|说)|改不改|换不换", Loose),
        // "not the insurance one, I mean the card", 「不是牙医，是小组会」
        GwNotThat = new(@"\bnot\s+(?:the\s+|my\s+)?(?<a>[^,.;]{2,30}?)(?:\s+(?:one|thing))?\s*[,.;]+\s*(?:no[,\s]+)?(?:i\s+(?:mean|meant)\s+|but\s+|it['’]?s\s+)?(?:the\s+|my\s+)?(?<b>[^.;]{2,60})$|不是(?<a>[^，,。]{1,12}?)(?:那个|那条|那件|的)?[，,。\s]+(?:是|我?(?:说|指|讲)的?(?:是)?)(?<b>[^，,。]{2,20})", Loose),
        GwUntil = new(@"\bat\s+(?<a>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m)?)\s*,?\s*(?:until|till|til)\s+(?<b>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m)?)(?=[\s,.]|$)|(?<a>" + GwHour + @")[，,]\s*(?:开?到|至)\s*(?<b>" + GwHour + ")", Loose),
        GwHourAndHalf = new(@"\ban?\s+hour\s+and\s+a\s+half\b|一个半(?:小时|钟头?)", Loose),
        GwHalfSaid = new(@"\bhalf\b|1[.:]5|\b90\b|\bninety\b|半", Loose),
        GwBa = new(@"^(?<lead>加个任务[:：]\s*|加)把(?<o>[^，,。]{1,14}?)(?:(?<v>洗|买|修|扔|寄|还|交|写|做|整理|打扫|收拾|清空|清理|擦|换|拿|取|订|退|办|打印|发|倒|晒|浇|喂|拆|装)(?:一下|了|掉|好|完)*|(?<v>改|看|背|读|弄|搞|补|填|练|学|抄|画|拍|录|复习|预习)(?:完|好|掉))(?=[，,。]|$)", Loose),
        GwBit = new(@"^把?(?<x>[^，,。]+?)(?:改到|改|挪到|挪|调到|调|提前|推迟|往前挪?|往后挪?|往前推|往后推)(?<w>早|晚|迟)?(?:一|有)?(?:点儿?|些|一下下?)。?$|^Move\s+(?<x>.+?)\s+(?:to\s+)?(?:a\s+(?:bit|little)|slightly|somewhat)\s+(?<w>earlier|later|sooner)\.?$", Loose),
        GwBitSaid = new(@"(?:早|晚|迟|提前|推迟|往前|往后|推后)(?:一|有)?(?:点儿?|些|一下下?)(?!钟|半|\d|[一二三四五十])", Loose),
        GwEarly = new("早|提前|往前|earlier|sooner", Loose),
        GwToHalf = new(@"(?:改|挪|换|移|推|调|放|排)(?:到|去|成|在)?(?<d>" + GwDayZh + @")?(?<p>上午|早上|下午|傍晚|晚上)(?:去|来)?(?:可以|行|好)?(?:吗|嘛|么|呢|吧|不)?\W*$|\b(?:to|into|for)\s+(?:the\s+|that\s+)?(?:(?<d>" + GwDayEn + @")\s+)?(?<p>morning|afternoon|evening)(?:\s+(?:instead|please|pls|plz))?\W*$", Loose),
        GwStartOnly = new(@"(?:改|换|调|挪)(?:一下)?(?:它的?|的)?开始(?:的)?时间|开始(?:的)?时间(?:改|换|调|挪)|\b(?:change|move|shift|update|fix)\s+(?:just\s+|only\s+)?(?:the\s+|its\s+)?start(?:ing)?(?:\s+time)?\b", Loose),
        GwEndToo = new(@"结束|\b(?:end|ends|finish|finishes|until|till|whole|both)\b|一起|整个", Loose),
        GwRange = new("(?<a>" + GwHour + @")\s*(?:到|至|[-–—~～]|\bto\b|\btill?\b|\buntil\b)\s*(?<b>" + GwHour + @")(?!\s*(?:st|nd|rd|th|月|号|日|天|jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", Loose),
        GwTooLate = new("(?<a>" + GwHour + @")\s*(?:太晚|太早|太迟|太久|不行|来不及|有点晚|有点早|\bis\s+(?:too|a\s+bit)\s+(?:late|early|long))(?:了|啦)?[，,.\s]+(?:还是|就|那|make\s+it|let['’]?s\s+(?:do|say))?\s*(?:改?[成到])?\s*(?<b>" + GwHour + @")(?:吧|就好|就行|结束)?\W*$", Loose),
        GwEndsAt = new(@"\b(?:finish|end|stop|done)\s+(?:at|by)\s+(?<h>\d{1,2}(?:[:.]\d\d)?(?:\s*[ap]\.?m)?)\b", Loose),
        GwHalfWord = new(@"凌晨|早|上午|中午|下午|傍晚|晚|夜|\b(?:morning|noon|afternoon|evening|night|midnight|tonight)\b|\d\s*[ap]\.?m\b", Loose),
        GwToNoon = new(@"(?<a>(?:[七八九]|[7-9])[点點](?:半)?)\s*(?:到|至|[-–—~])\s*(?:十二|12)[点點](?!半)|\bfrom\s+(?<a>[7-9](?:[:.]\d\d)?)\s*(?:to|till?|until|-)\s*(?:12|noon|twelve)\b", Loose),
        GwBeside = new(@"完|之后|以后|后(?=[，,\s我去再就来]|$)|顺路|顺便|结束|\b(?:after|on\s+the\s+way|once\s+i['’]?m\s+done)\b", Loose),
        // 「前一晚」, "the night before", "the day after": counted from it, and not on its day
        GwShiftWord = new(@"推|延|挪|礼拜|星期|周|天|\b(?:weeks?|days?|next|later|earlier|push\w*|move\w*)\b", Loose),
        GwOtherDay = new(@"前一|头一|前[天晚夜]|第二天|后一天|隔天|次日|之前|以前|前(?=[，,\s]|$)|\b(?:before|day\s+after(?!\s+tomorrow)|next\s+(?:day|morning)|morning\s+after|eve)\b", Loose),
        GwClashDay = new(@"^Does\s+(?<x>.+?)\s+(?<d>" + GwDayEn + @")\s+clash\s+with\s+anything\?$|^(?<d>" + GwDayZh + @")的?(?<x>.+?)(?:跟|和)别的.*$", Loose),
        GwFreeAfter = new(@"(?<x>[^，,。？?]{2,14}?)(?:结束|完)?(?:之后|以后|后)[，,\s]*我?(?:还|就)?(?:有没有|有|是不是有?)?(?:什么)?(?:空档|空闲|空|时间)|\bfree\s+(?:right\s+)?after\s+(?:the\s+|my\s+)?(?<x>[^?.,]{3,30})|\bafter\s+(?:the\s+|my\s+)?(?<x>[^?.,]{3,30}?),?\s+(?:am\s+i|will\s+i\s+be|do\s+i\s+have\s+(?:any\s+)?(?:time|anything))\b", Loose),
        GwBlock = new(@"\bblock\s+(?:out\s+|off\s+)?(?:the\s+|that\s+|my\s+)?(?:whole\s+|entire\s+)?(?<p>morning|afternoon|evening|day)\b(?!\s+(?:for|to))|(?<p>上午|早上|下午|晚上)(?:的时间)?(?:都)?(?:给我)?(?:空出来|留出来|腾出来)(?=\W|$|好|可以|行|吧)", Loose),
        GwIsBefore = new(@"^\W*(?:(?:and|so|ok(?:ay)?|wait)\b[,\s]*)*(?<x>[^,?]{2,40}?)[,\s]+(?:is|are)\s+(?:that|it|they)\s+(?:due\s+)?(?<w>before|after)\s+(?!or\b)(?<y>[^?]{2,40}?)\W*$|^(?:那|所以|还有|诶)*[，,\s]*(?<x>[^，,。？?]{2,14}?)[，,\s]*(?:是不是|是否)(?:要|得)?在(?<y>[^，,。？?]{2,12}?)(?:之)?(?<w>前|后)(?:吗|么|呢|啊)?\W*$", Loose),
        GwNewYear = new(@"^(?:the\s+)?new\s+year(?:['’]?s)?(?:\s+day)?$|^(?:元旦|新年|过年|跨年)(?:那天)?$", Loose),
        GwNotDelete = new(@"(?:先)?(?:别|不要|不用|不)删|\bdo\s*n[o'’]?t\s+(?:delete|remove|cancel)\b|\bdont\s+(?:delete|remove|cancel)\b", Loose),
        // 「还有记得还小林雨伞，不急」, "also i need to return his umbrella, no rush": to be done, and no day for it
        GwRemember = new(@"^\W*(?:(?:还有|对了|哦|嗯|顺便|那)[，,\s]*)*(?:(?:帮我|我)?(?:要|得)?记(?:得|着)|(?:别|不要)忘了?|提醒我)(?:要|去)?(?<x>[^，,。？?]{2,18})[，,。\s]+(?:不急|不着急|不赶|有空(?:再|的时候)?[^，,。]{0,4}|什么时候都(?:行|可以))\W*$"
            + @"|^\W*(?:(?:also|oh|and|btw)[,\s]+)*(?:(?:i\s+)?(?:need|have)\s+to\s+|remember\s+to\s+|do\s*n[o'’]?t\s+(?:let\s+me\s+)?forget\s+to\s+|remind\s+me\s+to\s+)(?<x>[^,.?!]{3,40})[,.;\s]+(?:no\s+(?:rush|hurry|deadline)|whenever|not\s+urgent|any\s*time)\b[^,.?!]{0,12}\W*$", Loose),
        // 「哦不对 好像已经有了 那就算了」, with a question still open
        GwLetsGo = new(@"(?:已经有了?|有了|不用了?|不需要了?|不去了|不加了|不记了|不约了)[，,。\s]*(?:那)?(?:就)?(?:算了|不用了|不加了)(?:吧)?\W*$|\b(?:already\s+(?:there|have\s+(?:it|that)|in\s+there|got\s+(?:it|that)))\b.*\b(?:never\s*mind|forget\s+it|leave\s+it|no\s+need)\W*$", Loose),
        // 「那请一个上午吧」, of a whole day
        GwHalfOfIt = new(@"(?:那|就|只|改成|请|休|占|要|一个|一|[，,\s])+(?<p>上午|早上|下午|晚上)(?:就好|就行|就可以|就够|吧|而已)?\W*$|\b(?:just|only)\s+(?:the\s+|that\s+)?(?<p>morning|afternoon|evening)(?:\s+(?:then|pls|please|is\s+(?:fine|enough|ok)|will\s+do))?\W*$", Loose),
        GwBaSaid = new(@"把(?<o>[^，,。]{1,14}?)(?:(?<v>洗|买|修|扔|寄|还|交|写|做|整理|打扫|收拾|清空|清理|擦|换|拿|取|订|退|办|打印|发|倒|晒|浇|喂|拆|装)(?:一下|了|掉|好|完)|(?<v>改|看|背|读|弄|搞|补|填|练|学|抄|画|拍|录|复习|预习)(?:完|好|掉))", Loose),
        GwAroundVague = new(@"到|之?前|以前|吧|截止|左右|就(?:好|行)|大概|应该|是|\b(?:by|before|sometime|some\s+time|the|in|around|until|end|of|maybe|ok|i\s+guess|or\s+so|due)\b|\W", Loose),
        // 「同学说解剖实验课取消了 不确定是不是真的」, "the lab might be cancelled, not sure"
        GwMaybeOff = new(@"^(?=.*(?:取消|不上了|停课|不开了))(?=.*(?:不确定|不太确定|不知道(?:是不是|真假)|没确认|还没定|好像|可能|不一定)).+$|^(?=.*\b(?:cancel(?:led|ed|ing)?|called\s+off|not\s+happening)\b)(?=.*\b(?:not\s+(?:sure|certain|confirmed|100)|might|maybe|probably|i\s+think|i\s+heard|apparently|idk)\b).+$", Loose),
        GwOtherWish = new(@"提醒|加|改|挪|推迟|提前|记[下住得]|\b(?:remind|add|move|put|change|set|write|tell|text|then|so)\b", Loose),
        GwGlue = new(@"\b(?:with|the|my|our|and|for|at|to|of|on|in)\b|[跟和与]", Loose),
        GwPlainHour = new(@"(?<h>二十[一二三四]?|十[一二]?|[一二两三四五六七八九]|\d{1,2})[点點](?<m>半)?钟?(?![\d一二三四五六七八九十刻分])", RegexOptions.CultureInvariant),
        GwTakesOff = new(@"\b(?:take|taking|have|having|book|booking)\s+(?<d>(?:the\s+)?(?:\d|mon|tue|wed|thu|fri|sat|sun|next|this|tomorrow)[\w\s]{0,16}?)\s+off\b", Loose),
        // a text or its characters are what is asked for
        GwOfWords = new(@"繁体|繁體|简体|簡體|翻译|翻譯|正体|正體|怎么读|怎么念|怎么写", RegexOptions.CultureInvariant),
        GwMovesWord = new(@"\b(?:moved?|moving|push(?:ed)?|shift(?:ed)?|postponed?|reschedul\w+|delay(?:ed)?|put\s+off|chang(?:e|ed|ing))\b|改|推迟|推到|挪|移到|延到|延期", Loose),
        GwQuestionEnd = new(@"[?？]+", RegexOptions.CultureInvariant),
        GwNotForget = new(@"(?:[\s,;.!–-]+(?:and|so|but|then|also|pls|please|really|just|i|we|you))*[\s,;.!–-]+(?:can\s*['’]?n?['’]?t|cannot|can\s+not|do\s*n?['’]?t|dun|won['’]?t|wont|must\s*n['’]?t|must\s+not|should\s*n['’]?t|should\s+not|better\s+not|never|not)\s+(?:(?:let\s+me|allow\s+me\s+to|wanna|want\s+to|gonna|ever|also|to)\s+)*forget\s+(?:(?:about|abt)\s+)?(?:it|that|this)\b(?:\s+(?:again|ok(?:ay)?|la+h?|pls|please|thanks|thx))*[\s.!]*$", Loose),
        GwForgetWord = new(@"\b(?:forget|undo|scrap|cancel|never\s*mind|nvm|revert)\b|算了|撤销|当我没说|作罢", Loose),
        GwForgetFill = new(@"\b(?:no|oh|ok(?:ay)?|wait|hmm+|sorry|actually|please|pls|just|that|it|about|all|both|the\s+whole\s+thing)\b|[那请了吧啊哦嗯都就，,。.!！\s]", Loose),
        GwEndHalf = new(@"(?<=到\s?)(?<q>早上|上午|中午|下午|傍晚|晚上|夜里)(?=(?<e>\d{1,2})[:：点])|(?<=\bto\s+(?<e>\d{1,2})(?::\d{2})?\s*)(?<q>[ap]m)\b", Loose),
        // "hmm that works, shift it", behind a change that is only shown
        GwYesDo = new(@"^\W*(?:(?:hmm+|ok(?:ay)?|yes|yeah|yep|yup|sure|fine|good|great|cool|alright|right|(?:that|it)\s+(?:works|suits\s+me|is\s+(?:fine|good|ok(?:ay)?))|(?:that|it)['’]?s\s+(?:fine|good|ok(?:ay)?)|works(?:\s+for\s+me)?|no\s+problem|please|pls|so|then|just|and)[,.\s]+)*(?:please\s+)?(?:shift|move|change|make|update|put|do)\s+(?:it|that)(?:\s+(?:then|there|please|pls|now|for\s+me))*\W*$|^\W*(?:(?:好的?|行|可以|嗯+|那|没问题|对)[，,\s]*)*(?:就)?(?:改吧|挪吧|换吧|动吧|照这样改|按这个改|这么定|定吧)\W*$", Loose),
        GwYesDay = new(@"^\W*(?:(?:ok(?:ay)?|yes|yeah|yep|sure|fine|good|right|alright)[,\s]+)+(?<d>.{3,30}?)(?:\s+(?:then|it\s+is|works|is\s+(?:good|fine|ok(?:ay)?)|please|pls))+\W*$|^\W*(?:(?:好的?|行|可以|嗯+|对)[，,\s]*)+(?:那?就)?(?<d>.{2,14}?)(?:吧|好了|可以)\W*$", Loose),
        GwNotFinished = new(@"\b(?:(?:only\s+)?half\s+done|not\s+(?:quite\s+|really\s+|yet\s+)?(?:done|finished)|did\s*n['’]?t\s+(?:really\s+)?finish|have\s*n['’]?t\s+finished|is\s*n['’]?t\s+(?:done|finished))\b|还没(?:有)?(?:做|写|弄|画|交|办|续|买|还)?完|没(?:做|写|弄|画)完|只(?:做|写|画|弄)了一半", Loose),
        GwIsOver = new(@"\b(?:was|were|went|had|did|yesterday|last\s+(?:week|night|month|year)|ago|might|maybe|perhaps|if|or|not|n['’]t|never)\b|昨天|上周|上个?月|刚才|刚刚|了$|可能|也许|如果|要是|还是|不", Loose),
        GwForgot = new(@"我?(?:忘了|忘记了?|不记得|记不得|想不起来)|\b(?:i\s+)?(?:forgot|forget|(?:can['’]?t|cannot|don['’]?t)\s+(?:remember|recall))\b", Loose),
        GwExceptDay = new(@"(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?:那天)?(?:早上|上午|中午|下午|晚上)?除了(?<x>[^，,。？?]{2,12}?)(?:以外|之外|外|还|，|,)|(?<d>(?:on\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b[^.?!]{0,30}?\b(?:besides|apart\s+from|other\s+than|except(?:\s+for)?)\s+(?:the\s+|my\s+)?(?<x>[\w\s]{3,25})", Loose),
        GwAsksWord = new(@"\b(?:what|when|which|how|where)(?:['’]?s)?\b|什么|几点|哪|多久|几个", Loose),
        GwClashAt = new(@"^\W*(?:(?:ok(?:ay)?|and|so|hmm+|does|do|will|would|it|that|this|i|any)\s+)*clash(?:es)?\s+(?:w/?|with)\s*(?:anything|something|sth|any)\s+(?:on\s+)?(?<d>(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*|today|tomorrow|tmr|tmrw|tonight)\s+(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?)\W*$|^(?:那)?(?<d>(?:下|这)?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天)(?<h>[^，,。？?\s]{1,6}点半?)(?:会|有)?(?:没有?)?(?:跟|和)?(?:什么|别的)?(?:撞|冲突)[^，,。]{0,4}$", Loose),
        GwOnDays = new(@"\b(?<w>mon|tues|wednes|thurs|fri|satur|sun)days\b", Loose),
        GwRightThen = new(@"^\W*(?<h>(?:早上|上午|中午|下午|晚上)?[^，,。\s]{1,5}点(?:半|[一三]刻|\S{1,3}分)?)(?:对不对|对吧|是吧|没错吧|对吗|是不是)[，,。？?\s]+(?<r>[^，,。？?]{2,30})\W*$", RegexOptions.CultureInvariant),
        GwDaysBetween = new(@"^How\s+many\s+days\s+(?:are|is)(?:\s+there)?\s+between\s+today\s+and\s+(?<x>.+?)\s*\?$|^(?:今天|现在)(?:到|和|跟|离)(?<x>.+?)(?:之间|中间)?(?:还?有|隔|差)(?:多少|几)天[？?]?$", Loose),
        GwComesAfter = new(@"^What\s+(?:comes|is|do\s+I\s+have)\s+(?:next\s+|on\s+)?after\s+(?<x>.+?)\s*\?$|^(?<x>.+?)(?:之后|以后|后面|后)(?:还)?(?:有|是)什么(?:安排|事)?[？?]$", Loose),
        GwToDoBefore = new(@"^What\s+is\s+still\s+to\s+do\s+(?:before|by|until)\s+.+\?$|^.{2,14}(?:之前|以前|前)(?:还)?(?:有)?什么(?:没做|要做|要交)[^？?]{0,4}[？?]$", Loose),
        GwFirstOn = new(@"^What\s+is\s+on\s+(?<d>.+?)\s+first\s*\?$", Loose),
        GwPutBack = new(@"\bput\s+(?:it|that|them)\s+back(?:\s+in)?\b(?!\s+(?:to|on|at|by|an?|half|\d|one|two))|(?:放|加)回(?:来|去)|(?<!没|不)恢复(?!期)", Loose),
        GwNextDays = new(@"\bnext\s+(?<n>two|three|2|3)\s+(?:days|mornings)\b|(?:接下来|之后|往后)(?:的)?(?<n>两|二|三)天|明后(?:两)?天", Loose),
        GwSaysBack = new(@"\b(?:fine|ok(?:ay)?|right|cool|good|that['’]?s\s+(?:it|right|fine)|no\s+problem)\b|没事|就对了|写的是|那就好|没错|行了", Loose),
        // "what day is New Year's Day" asks for the day of the week, and the feast is known by its name (HL783)
        GwWhichFeast = new(@"\b(?:what|which)\s+(?:day|date|weekday)\b|\bwhen(?:['’]?s|\s+is)\b|星期几|周几|礼拜几|几号|哪一?天|什么时候", Loose),
        GwThenAt = new(@"(?:那就|就|改成?|改到|还是|换成?)\s*(?:早上|上午|中午|下午|晚上)?[\d一二两三四五六七八九十]+\s*点|\b(?:make|set|put|do|have)\s+it\b|\bthen\b|\binstead\b", Loose),
        GwAskedEnd = new(@"\b(?:end|ends|finish\w*|over|done|until|till|off)\b|结束|到几点|几点(?:完|走|下班|放学|散)|多久", Loose),
        GwOnlyLong = new(@"^\W*(?:大概|差不多|大约|约|就|也就|about|around|roughly|maybe|for|like)?\s*(?:about\s+)?(?<n>一个半小时|[\d一二两三四五六七八九十半]+\s*(?:个)?(?:半)?(?:小时|分钟)|(?:an?|half\s+an|one|two|three|\d+)\s*(?:hours?|minutes?|mins?))(?:左右)?\W*$", Loose),
        GwUndoes = new(@"撤销|\bundo\b", Loose),
        GwPlaceOrNote = new(@"的地点|的备注|\bplace\s+of\b|\bnote\s+to\b", Loose),
        GwLongSet = new(@"改成.{1,8}(?:小时|分钟)|\blong\b", Loose),
        GwMovedBare = new(@"^\W*(?:(?:oh|ugh|ok(?:ay)?|so|and|btw|hey)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!]{3,40}?)\s+(?:has\s+|have\s+|got\s+|is\s+|was\s+)?(?:been\s+)?(?:moved|changed|shifted|rescheduled|postponed|delayed)(?:\s+(?:again|now))?\W*$|^\W*(?<x>[^，,。？?]{2,12}?)(?:又)?(?:改时间|改期|延期|推迟|换时间)了\W*$", Loose),
        GwLaterBy = new(@"(?:(?:结束|下课|散场|吃完|弄完|完了?|它|那|这个|那个)(?:之|以)?后)(?:再)?(?:过)?(?<n>[\d一二两三四五六七八九十]+|半|一个半)(?<u>个?小时|分钟|刻钟)(?:左右)?(?=[，,\s]*(?:帮我|叫|去|提醒|再|接|出发|走|吃|回|打|给|排|安排|约|见|喊|加))", RegexOptions.CultureInvariant),
        GwSoonerWord = new(@"提前|提早|往前|早一?点|\b(?:earlier|sooner|bring\w*\s+(?:it\s+)?forward)\b", Loose),
        GwToLength = new(@"(?:加|延|延长|加长|拉长|增加|缩|缩短|减|减少|压缩?|拖)到(?<n>一个半小时|[\d一二两三四五六七八九十]+(?:个)?(?:半)?(?:小时|分钟)|半个?小时)|\b(?:extend|stretch|lengthen|shorten|cut|bring|take)\s+(?:[\w\s'’]{1,40}?\s)?(?:down\s+|up\s+|out\s+)?to\s+(?<n>(?:an?|half\s+an|one|two|three|\d+)\s*(?:hours?|minutes?|mins?)(?:\s+and\s+a\s+half)?)\b", Loose),
        GwBySome = new(@"^把(?<x>.+?)(?:延长|缩短|加长|拉长)(?<n>[^，。]+?)。?$|^Make\s+(?<x>.+?)\s+(?<n>(?:an?|half\s+an|one|two|three|\d+)\s*(?:hours?|minutes?|mins?))\s+(?:longer|shorter)\.?$", Loose),
        GwFromToLong = new(@"\bfrom\s+(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<a>[ap]m)?\s+to\s+(?<n>\d{1,3})\s*(?:minutes?|mins?)\b", Loose),
        GwQuarterHour = new(@"(?<h>二十[一二三四]?|十[一二]?|[一二两三四五六七八九]|\d{1,2})[点點](?<q>[一三13])刻钟?", RegexOptions.CultureInvariant),
        // 「乐队排练下周二 是不是跟看兽医那天撞了」, "does band clash with the vet"
        GwAsksClash = new(@"(?:是不是|会不会|有没有|是否)[^，,。]{0,14}(?:撞|冲突)|(?:撞|冲突)(?:了)?(?:吗|么|没有?|不)\W*$|\b(?:does|do|will|would|is|are)\b.*\b(?:clash|conflict|overlap)", Loose),
        // "i want to leave early that day, can you remind me", 「那天我想早点走 你能提醒我吗」: what the reminder is for stands in front
        GwAnyClash = new(@"撞|冲突|重叠|\b(?:clash|conflict|overlap)", Loose),
        GwAnything = new(@"别的|其他|其它|什么|啥|哪|\b(?:anything|something|everything|any\s+of|else|other)\b", Loose),
        GwRemindTail = new(@"^\W*(?:(?:还有|对了|哦|嗯|那|诶)[，,\s]*)*(?:[^，,。\s]{0,10}(?:那天|当天)|到时候)?我?(?:想|要|得|打算)(?<x>[^，,。？?]{2,12}?)[，,。\s]*(?:到时候)?(?:你)?(?:能不能|能|可不可以|可以|会|记得|到时)?提醒(?:一下)?我?(?:一下|一声)?(?:吗|么|吧|呗)?\W*$|^\W*(?:(?:also|oh|and|btw)[,\s]+)*i\s+(?:want|need|have)\s+to\s+(?<x>[^,.?!]{3,30}?)(?:\s+(?:that|on\s+that)\s+day)?[,.;\s]+(?:so\s+)?(?:can|could|will|would)\s+you\s+remind\s+me\W*$", Loose),
        GwNoName = new(@"^加(?:个|一个)?提醒[，,]|^Add\s+(?:a\s+)?reminder\s+(?:on|at)\b", Loose),
        // 「我想请一天假 三十号」, "i wanna take the 30th off"
        GwLeave = new(@"(?:想|要|得|打算|准备)请(?:个|一天|半天|两天)?(?:病|事|年)?假|\b(?:take|taking|have|book)\s+(?:a\s+|the\s+)?(?:day\s+off\b|[\w\s]{2,18}?\s+off\b)", Loose),
        GwToSomebody = new(@"帮我|[跟向给]\S{1,4}(?:请|说)|老师|经理|老板|主管|导师|邮件|消息|短信|条|信|\b(?:mail|email|message|text|letter|write|ask|tell|boss|manager|prof\w*|dr)\b", Loose),
        GwPerhapsDay = new(@"^\W*(?:(?:哦|嗯|那|应该|好像|可能|大概|估计)[，,\s]*)*(?:应该|好像|可能|大概|估计|也许)?是?(?:周|星期|礼拜)(?<d>[一二三四五六日天])(?:吧|左右)?(?:[，,。\s].*)?$|^\W*(?:(?:oh|hmm+|i\s+think|maybe|probably|perhaps|it['’]?s|its|on|the)[,\s]+)*(?<e>mon|tue|wed|thu|fri|sat|sun)[a-z]*(?:\s+i\s+think)?(?:[,.\s].*)?$", Loose),
        GwWeekdayDate = new(@"\bon\s+(?<w>mon|tue|wed|thu|fri|sat|sun)[a-z]*\.?,?\s+(?<d>\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*)", Loose),
        // "my friend amir say our lab move to the afternoon": told by one who does not decide on it
        GwFriendSays = new(@"\b(?:my|a|our)\s+(?:friend|classmate|course\s*mate|room\s*mate|house\s*mate|flat\s*mate|cousin|sister|brother)s?(?:\s+\w+)?\s+(?:says?|said|heard|thinks?|told\s+me)\b|(?:朋友|同学|室友|舍友)(?:跟我)?(?:说|讲|听说)", Loose),
        // 「下周要交电话费」, "i have to pay my phone bill": to be done, in whatever words
        GwMustDo = new(@"(?:得|要|需要|必须|该|想)(?:去|交|还|买|付|缴|寄|拿|取|办|请|约|找|洗|修|写|做|订|看|带|搬|打|回|把)|\b(?:i|we)\s+(?:have\s+to|need\s+to|must|gotta|got\s+to|should|want\s+to|wanna)\b|\bi['’]?ve\s+got\s+to\b", Loose),
        GwGoesThere = new(@"(?:去|到)[^，,。]{1,12}?(?:处|店|局|馆|行|所|院|中心|办公室|超市|系|柜台|前台|楼|站|学校)[^，,。]{0,3}?(?:交|还|寄|取|拿|领|办|缴|付|退)", RegexOptions.CultureInvariant);

    /// <summary>A last day that was said loosely: "by mid January", 「一月中旬」, "sometime next week". The card shows which day was taken.</summary>
    private static readonly Regex GwInMonth = new(@"(?:这个?月|本月|下个?月)(?:之内|以内|内|里|之前|截止)|\b(?:within|before\s+the\s+end\s+of|by\s+the\s+end\s+of|sometime|some\s+time|during|due|by|in)\s+(?:this|next)\s+month\b", Loose);

    private DateTime? GwVague(string words)
    {
        var today = FrameClock().Date;
        if (GwMonthPart.Match(words) is { Success: true } part)
        {
            var m = part.Groups["m"].Value.ToLowerInvariant();
            int? month = m.EndsWith('月') && m.Length > 1 && !"这本下个".Contains(m[0]) ? SpokenTimes.NumberIn(m[..^1])
                : m.Length >= 3 && Array.IndexOf(new[] { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" }, m[..3]) is >= 0 and var at ? at + 1 : null;
            var first = month is >= 1 and <= 12 and var of ? new DateTime(of < today.Month ? today.Year + 1 : today.Year, of, 1) : new DateTime(today.Year, today.Month, 1).AddMonths(Regex.IsMatch(m, "下|next", Loose) ? 1 : 0);
            var p = part.Groups["p"].Value.ToLowerInvariant();
            var day = p == "上旬" ? first.AddDays(9) : Regex.IsMatch(p, "初|early|begin|start", Loose) ? first.AddDays(4) : Regex.IsMatch(p, "中|mid", Loose) ? first.AddDays(14) : first.AddMonths(1).AddDays(-1);
            return day < today ? null : day;
        }

        // 「这个月内」, "sometime this month"
        if (GwInMonth.Match(words) is { Success: true } inMonth) return new DateTime(today.Year, today.Month, 1).AddMonths(Regex.IsMatch(inMonth.Value, "下|next", Loose) ? 2 : 1).AddDays(-1);
        var sunday = today.AddDays((7 - (int)today.DayOfWeek) % 7);
        return GwNextWeek.IsMatch(words) ? sunday.AddDays(7) : GwThisWeek.IsMatch(words) ? sunday : null;
    }

    /// <summary>"no forget that, dinner can't be at three": the name stands in the reason, and all of it goes back.</summary>
    private static bool GwForgetsAll(string said) => Regex.Split(said, @"[,，.。;；!！]") is { Length: > 1 } parts && parts.FirstOrDefault(p => GwForgetWord.IsMatch(p)) is { } own && GwForgetFill.Replace(GwForgetWord.Replace(own, string.Empty), string.Empty).Length == 0;

    /// <summary>The end of a stretch whose beginning went to the other half of the day: 9 to 11 stays 9 to 11.</summary>
    private static string GwWithEnd(string s, bool evening, int from, bool zh) => GwEndHalf.Replace(s, m =>
    {
        if (!int.TryParse(m.Groups["e"].Value, out var till) || till is < 1 or > 12) return m.Value;
        var after = till % 12 > from % 12;
        var pm = evening ? after : !after;
        return zh ? pm ? till >= 6 && till != 12 ? "晚上" : till == 12 ? "中午" : "下午" : "上午" : pm ? "pm" : "am";
    });

    /// <summary>"it is half done", told and not asked: "how many things are still not done" speaks of all of them.</summary>
    private bool GwHalfDone(string said) => (GwNotFinished.IsMatch(said) || EvNotHanded.IsMatch(said)) && !AsksByForm(said) && !GwAsksWord.IsMatch(said) && !Regex.IsMatch(said, @"[?？]\s*$|吗|呢$", Loose);

    /// <summary>The card "is done" that the last two sentences put there.</summary>
    private Contracts.Proposal? GwTicked() => _talkSoFar.Count > 0 && _turnNo + 1 - _talkSoFar[^1].Turn <= 2
        ? Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksComplete }] && _talkSoFar.TakeLast(1).Any(t => t.Answer.Contains(FrameMessages.Shown(TbTicked(p)), StringComparison.OrdinalIgnoreCase) || TbTicked(p).Split(' ').Where(w => w.Length > 3).Any(w => t.Answer.Contains(w, StringComparison.OrdinalIgnoreCase)))) : null;

    /// <summary>"what's first tomorrow and what's last on Sunday": two questions, and one fact answers one of them.</summary>
    private bool GwTwoAsked(string said) => NwReader && (GwQuestionEnd.Split(said).Count(p => p.Trim().Length >= 4 && (GwAsksWord.IsMatch(p) || AsksByForm(p.Trim()))) >= 2 || said.Length <= 160 && GwAsksWord.Matches(said).Count >= 2 && Regex.IsMatch(said, @"\band\b|\balso\b|[，,。？?]|还有", Loose) && WeekdaysIn(said).Distinct().Count() + (Regex.IsMatch(said, @"\b(?:today|tonight|tomorrow|tmr)\b|今天|今晚|明天|后天", Loose) ? 1 : 0) >= 2);

    /// <summary>The thing is named, and not only the "with" of its name ("is that going to clash with anything" is not the call with mum).</summary>
    private static bool GwNames(string words, string title) => FbNames(GwGlue.Replace(words, " "), GwGlue.Replace(title, " ").Trim());

    /// <summary>What the typed sentence means by the talk before it, in full; null when it is none of these.</summary>
    private string? GwHead(string s, bool zh)
    {
        if (!NwReader) return null;
        // "book club's next fri at 5.45, can't forget that": it is wanted, and nothing is to be forgotten (12-28: "Okay, nothing was changed.")
        var wanted9 = !zh && s.Length <= 300 && !s.Contains('\n') && GwNotForget.Match(s) is { Success: true, Index: > 5 } kept9 ? s[..kept9.Index].TrimEnd(' ', ',', ';', '-', '–') : null;
        if (wanted9 is not null) s = wanted9;
        var asks = CurrentFrame is { Waiting: not "none" } open ? open : null;
        // 「到一月中旬前吧」, to "when is it due?"
        if (asks is { IsTask: true, Waiting: "due" } && s.Length <= 40 && AkDaysOf(OneSpelling.Of(s)).Count == 0 && !AsksByForm(s) && GwVague(s) is { } vague) return FtDate(vague, zh);
        if (asks is { PendingChange: null } && s.Length <= 60 && GwLetsGo.IsMatch(s) && !SaysDay(s)) return zh ? "算了" : "never mind";
        // "8?", to "What time?": an answer, and nothing asked (EverydayMore.cs)
        if (asks is { Waiting: "time" or "ampm" } && s.Length <= 24 && EvBareAsked.Match(s) is { Success: true } bare9) return bare9.Groups["h"].Value;
        if (asks is { Waiting: "time" or "ampm" } && ElOutAndBack(s, zh) is { } span9) return span9;   // EverydayLast.cs
        if (asks is { Waiting: "time" or "ampm" or "title" } && EvForAll(s, zh) is { } forAll9) return forAll9;   // EverydayPlus.cs
        if (asks is not null) return wanted9;
        // 「到一月中旬前吧」, right behind a card of something to do that has no last day yet
        if (s.Length <= 40 && !AsksByForm(s) && AkDaysOf(OneSpelling.Of(s)).Count == 0 && GwVague(s) is { } by && GwAroundVague.Replace(GwMonthPart.Replace(GwNextWeek.Replace(GwThisWeek.Replace(s, " "), " "), " "), string.Empty).Length == 0
            && _talkSoFar is [.., { } made] && _turnNo - made.Turn <= 1 && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && string.IsNullOrEmpty(Field(c.Payload, "due")) && Field(c.Payload, "title") is { Length: > 1 } t && (made.Answer ?? string.Empty).Contains(t, StringComparison.OrdinalIgnoreCase)) is { } todo && Field(todo.Changes[0].Payload, "title") is { Length: > 1 } called)
            return zh ? $"加个任务：{called}，{FtDate(by, true)}截止" : $"add a task: {called}, due {FtDate(by, false)}";
        // 「下周要交电话费」, then 「好像是周五」: the Friday of that week
        if (s.Length <= 40 && !AsksByForm(s) && WeekdaysIn(s).Distinct().Count() == 1 && GwPerhapsDay.Match(s) is { Success: true } perhaps && _talkSoFar is [.., { } wk] && _turnNo - wk.Turn <= 1 && (GwNextWeek.IsMatch(wk.Said) || GwThisWeek.IsMatch(wk.Said)) && GwVague(wk.Said) is { } itsSunday && AkDaysOf(OneSpelling.Of(wk.Said)).Count == 0
            && Gate.Pending().LastOrDefault(p => p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && Field(c.Payload, "title") is { Length: > 1 } t && (wk.Answer ?? string.Empty).Contains(t, StringComparison.OrdinalIgnoreCase)) is { } inWeek && Field(inWeek.Changes[0].Payload, "title") is { Length: > 1 } calledIn)
        {
            var nth = perhaps.Groups["d"].Success ? "一二三四五六日天".IndexOf(perhaps.Groups["d"].Value[0]) is var z && z > 6 ? 6 : z : Array.IndexOf(new[] { "mon", "tue", "wed", "thu", "fri", "sat", "sun" }, perhaps.Groups["e"].Value.ToLowerInvariant());
            var onIt = itsSunday.AddDays(nth - 6);
            if (onIt >= FrameClock().Date) return zh ? $"加个任务：{calledIn}，{FtDate(onIt, true)}截止" : $"add a task: {calledIn}, due {FtDate(onIt, false)}";
        }

        // "oh and friday", 「周五也是」 (Series.cs); "mums bday is 3 jan", 「我妈1月3号生日」 (Around.cs)
        if (ElHead(s, zh) is { } fourth9) return fourth9;   // EverydayLast.cs
        if (EvHead(s, zh) is { } everyday9) return everyday9;   // Everyday.cs
        if (EvHeadMore(s, zh) is { } more9) return more9;   // EverydayMore.cs
        if (EvHeadEnd(s, zh) is { } end9) return end9;   // EverydayEnd.cs
        if (EvHeadLast(s, zh) is { } last9) return last9;   // EverydayPlus.cs
        if (SeAlsoOn(s, zh) is { } also9) return _ownHead = also9;
        if (ArBirthday(s, zh) is { } born9) return _ownHead = born9;
        // 「今年还剩哪些事没做」: what is still to do, and not what is on after that day
        if (zh && s.Length <= 30 && ArStillToDo.IsMatch(s)) return "还有什么没做？";
        // 「周三下午我有空吧」 asks
        if (zh && s.Length <= 40 && Regex.IsMatch(s, "(?:有空|没事|空着|没安排|没有安排)吧[？?。]?$")) return Regex.Replace(s, "吧[？?。]?$", "吗？");
        // "got their email?", behind the name of the lecturer
        if (TcTheirs.Match(s) is { Success: true } theirs && _talkSoFar is [.., { } taught] && _turnNo - taught.Turn <= 1 && TcTeacher.Match((taught.Answer ?? string.Empty).Trim()) is { Success: true } who) return zh ? $"计划里有没有写{who.Groups["t"].Value}的{theirs.Groups["w"].Value}？" : $"what is {who.Groups["t"].Value}'s {theirs.Groups["w"].Value.ToLowerInvariant()}?";
        // "clash w anything thu 4?": is that hour free
        if (GwClashAt.Match(s) is { Success: true } hits) return zh ? $"{hits.Groups["d"].Value}{hits.Groups["h"].Value}有空吗？" : $"am I free on {hits.Groups["d"].Value} at {hits.Groups["h"].Value.Trim()}?";
        // "what is free on thursdays after eight": the coming one
        if (!zh && (AsksByForm(s) || Regex.IsMatch(s, @"\bfree\b|\bwhat['’]?s\b", Loose)) && GwOnDays.Matches(s) is { Count: 1 } && !Regex.IsMatch(s, @"\b(?:every|each|add|put)\b", Loose)) return GwOnDays.Replace(s, "${w}day");
        // 「七点对不对 那我想早点走」: yes or no comes first, and what is behind it is a remark
        if (zh && GwRightThen.Match(s) is { Success: true } sure9 && !ChangeAsked.IsMatch(sure9.Groups["r"].Value) && !SaysDay(sure9.Groups["r"].Value) && _talkSoFar is [.., { } told9] && _turnNo - told9.Turn <= 1) return sure9.Groups["h"].Value + "对吧？";
        // 「哦不 我是问后天的」, "sorry i meant sunday", behind a question of another day
        if (GwMeantDay.Match(s) is { Success: true } meant && _talkSoFar is [.., { Said: { Length: > 0 and <= 80 } before } asked] && _turnNo - asked.Turn <= 1 && (AsksByForm(before) || DpAsks.IsMatch(DpPolite.Replace(before, string.Empty))) && GwAnyDay.Matches(before) is { Count: 1 } olds)
        {
            var d = meant.Groups["d"].Value.Trim();
            if (Regex.IsMatch(olds[0].Value, @"^on\s", Loose) && !Regex.IsMatch(d, @"^(?:on\s|today|tonight|tomorrow|tmr)", Loose)) d = "on " + d;
            return before[..olds[0].Index] + d + before[(olds[0].Index + olds[0].Length)..];
        }

        // "my sister's birthday is 3 jan, please don't put it on the calendar, just remind me the day before"
        if (GwDayBefore.Match(s) is { Success: true } eve && !ArWantsBoth(s) && AkDaysOf(OneSpelling.Of(eve.Groups["d"].Value)) is [var on] && on.Date > FrameClock().Date && Regex.Replace(eve.Groups["x"].Value.Trim(), @"^(?:my|our|the)\s+", string.Empty, Loose) is { Length: > 1 } thing)
            return zh ? $"加{thing}提醒，{FtDate(on.Date.AddDays(-1), true)}" : $"Add {thing} reminder on {FtDate(on.Date.AddDays(-1), false)}";
        return wanted9;
    }

    /// <summary>「不用那么多 半个小时就行」 behind a shift of an hour: half an hour from where it stood before.</summary>
    private (TimeOnly From, TimeOnly Till)? GwOnlyBy(string s, TimeOnly a1, TimeOnly a2, TimeOnly b1, TimeOnly b2)
    {
        if (!NwReader || a1 == b1 || a2 - a1 != b2 - b1 || SaysDay(s) || HourSaid.IsMatch(s) || !GwLess.IsMatch(s) || GwAroundLess.Replace(s, string.Empty).Length > 2 || GwOfLength.IsMatch(s) || AsksByForm(s) || _talkSoFar is not [.., { Said: { Length: > 0 } before }] || ShiftSaid(before) is null) return null;
        var moved = (b1.ToTimeSpan() - a1.ToTimeSpan()).TotalMinutes;
        if (SaidInFull.LengthsOf(OneSpelling.Of(s)).Distinct().ToList() is not [var by] || by <= 0 || by >= Math.Abs(moved)) return null;
        var from = a1.AddMinutes(moved > 0 ? by : -by);
        return (from, from.Add(a2 - a1));
    }

    /// <summary>「我妈的生日别写上去 我自己记」, "don't put it in the calendar": told, and nothing is to be written.</summary>
    private bool GwNotDownSaid(string said)
    {
        if (!NwReader || said.Length > 160 || (_textBefore is not null || _wrote is not null) && !Regex.IsMatch(said, @"日历|日程|任务|\b(?:calendar|schedule|list)\b", Loose) || GwNotDown.Match(said) is not { Success: true, Length: > 1 } not || AsksByForm(said)) return false;
        var rest = said.Remove(not.Index, not.Length);
        if (GwStillOrders.IsMatch(rest)) return false;
        var open = CurrentFrame is { Waiting: not "none", Title.Length: > 1 } asked ? asked.Title : null;
        var cards = CwCards(2).Select(c => c.Name).ToList();
        if (open is null && cards.Count == 0) return true;
        if (GwLetGo.IsMatch(rest)) return false;   // 「算了别加了 他还没确定」: the card that waits
        // with a card or a question still open, "no need to add it" is of that one, unless another thing is named
        return GwFillers.Replace(rest, string.Empty) is { Length: > 2 } own && !(open is not null && GwNames(own, open)) && !cards.Any(c => GwNames(own, c));
    }

    /// <summary>What stands beside "after", "on the way": 「银行办完顺路寄」 is the bank, "once i'm done with the dentist" the dentist; what is new in the sentence names nothing.</summary>
    private static string? GwBesideWhat(string words)
    {
        if (GwBeside.Match(words) is not { Success: true } beside) return null;
        if (!words.Any(SearchTerms.IsCjk)) return Regex.Match(words[(beside.Index + beside.Length)..], @"^\s*(?:with\s+|from\s+)?(?<w>[^,.;?!]{2,30})", Loose) is { Success: true } behind ? behind.Groups["w"].Value : null;
        var end = beside.Value.StartsWith('完') ? Math.Min(words.Length, beside.Index + 3) : beside.Index;
        return words[..end].Replace("完", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>"not sure yet, only he heard. don't change first", with the change only shown: it waits, and that is said.</summary>
    private (string Title, string When)? GwWaitsYet(string said) =>
        NwReader && GwNotYet.IsMatch(said) && !GwNotes.IsMatch(said) && !SaysDay(said) && !HourSaid.IsMatch(said) && _cardShown is { } shown && _turnNo - shown.Turn <= 1 && Gate.Get(shown.Id) is { Status: Contracts.ProposalStatus.Pending } ? (shown.Title, shown.Now) : null;

    /// <summary>「先别动哈 我明天问清楚」: what stands beside "don't change it yet" orders nothing either (12-29).</summary>
    private static bool GwOnlyNotYet(string said) =>
        GwNotYet.Match(said) is { Success: true } wait && !GwNotes.IsMatch(said) && !GwStillOrders.IsMatch(GwSelfLater.Replace(said.Remove(wait.Index, wait.Length), string.Empty));

    /// <summary>Whole readings that the typed words put right; null when they say nothing against it.</summary>
    private Meaning? GwRead(Meaning read, string said, string words, List<MeaningLine> known, bool zh)
    {
        var today = FrameClock().Date;
        MeaningLine? Its(string name) => known.FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        List<string> NamedIn9(string text) => [.. known.Where(l => GwNames(text, l.Name)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase)];
        Meaning Now(string why, string kind, params string[] say)
        {
            NoteMeant("by the words themselves: " + why);
            return new Meaning(kind, read.Lean, say);
        }

        if (read.Kind is not MeaningReader.Text && !read.Say.Any(x => GwDropsCard.IsMatch(x)) && GwNotDownSaid(said)) return Now("told, and not to be put down", MeaningReader.Chat);
        // the day in it is when he asks, not when the thing is
        if (read.Kind == MeaningReader.Order && GwOnlyNotYet(said) && !(_lastAtOnce is { } wrote9 && _turnNo - wrote9.Turn <= 1)) return Now("not yet: nothing is ordered", MeaningReader.Chat);
        if (SeRead(read, words, known, zh) is { } several9) return several9;   // Series.cs
        if (ElRead(read, words, known, zh) is { } fourth9) read = fourth9;   // EverydayLast.cs
        if (EvRead(read, words, known, zh) is { } everyday9) return everyday9;   // Everyday.cs
        if (EvReadEnd(read, words, known, zh) is { } end9) read = end9;   // EverydayEnd.cs
        if (EvReadMore(read, words, known, zh) is { } more9) return _seOwn == _sentenceFrom ? more9 : EvReadLast(more9, words, known, zh) ?? more9;   // EverydayMore.cs
        if (EvReadLast(read, words, known, zh) is { } last9) return last9;   // EverydayPlus.cs
        if (_evEnd == _sentenceFrom) return read;
        if (ArRead(read, said, words, known, zh) is { } around9) return around9;   // Around.cs
        if (TcRead(read, said, words, known, zh) is { } toCard) return toCard;   // ToTheCard.cs
        // 「周三晚上六点有空吗」, then 「那七点呢」: the half of the day goes on, when none was said (12-28)
        if (read is { Kind: MeaningReader.Ask, Say: [{ } asks9] } && said.Length <= 40 && DpAsWell.IsMatch(said.Trim()) && BareHourIn(asks9) is { Length: > 0 } bare9 && SaidClock(Regex.Replace(bare9, @"^(?:at|to|by|from|till|until|after|before)\s+", string.Empty, Loose)) is ( > 0 and < 12, _) and var (h9, _)
            && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(asks9, today), today)).Count == 0 && _talkSoFar is [.., { } prior9] && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(OneSpelling.Of(prior9.Said), today), today)) is [{ Start: { } start9 }] && TimeOnly.TryParse(start9, CultureInfo.InvariantCulture, out var before9))
            return Now("the half of the day of the question before", MeaningReader.Ask, asks9.Replace(bare9, zh ? (before9.Hour < 12 ? "上午" : h9 >= 6 ? "晚上" : "下午") + bare9 : bare9 + (before9.Hour < 12 ? " am" : " pm"), StringComparison.Ordinal));
        if (read.Kind is MeaningReader.Order or MeaningReader.Chat && GwWaitsYet(said) is not null) return Now("not yet: the change waits", MeaningReader.Chat);
        if (read.Kind is not MeaningReader.Text && GwRemember.Match(words) is { Success: true } keep && !read.Say.Any(x => Regex.IsMatch(x, @"^(?:Add\b(?!\s+a\s+note)|加(?!个?备注))", Loose)) && !SaysDay(keep.Groups["x"].Value) && !HourSaid.IsMatch(words))
            return Now("to be done, and no day for it", MeaningReader.Order, zh ? $"加个任务：{keep.Groups["x"].Value.Trim()}。" : $"Add a task: {keep.Groups["x"].Value.Trim()}.");
        if (read.Kind is MeaningReader.Order or MeaningReader.Chat or MeaningReader.Ask && GwHalfOfIt.Match(words) is { Success: true } part && !AsksByForm(said) && !NtHasHour(words, today) && CwCards(2) is [{ Item: { Kind: "block", Start: null } } whole, ..] && NamedIn9(part.Value).Count == 0)
        {
            var (from1, till1) = part.Groups["p"].Value.ToLowerInvariant() switch { "morning" or "上午" or "早上" => (8, 12), "afternoon" or "下午" => (13, 18), _ => (18, 22) };
            FtCounted(whole.Item.Day.ToDateTime(TimeOnly.MinValue));
            FwHour(new TimeOnly(from1, 0), new TimeOnly(till1, 0));
            return Now("a part of that day only", MeaningReader.Order, zh ? $"把{whole.Name}改到{FtDate(whole.Item.Day.ToDateTime(TimeOnly.MinValue), true)} {from1:00}:00到{till1:00}:00。" : $"Move {whole.Name} to {FtDate(whole.Item.Day.ToDateTime(TimeOnly.MinValue), false)} {from1:00}:00 to {till1:00}:00.");
        }

        // "is not sure yet, only he heard. Don't change first", behind a change that was written
        if (read.Kind is MeaningReader.Order or MeaningReader.Chat && GwNotYet.IsMatch(words) && !GwNotes.IsMatch(words) && _lastAtOnce is { } done && _turnNo - done.Turn <= 1 && Gate.Get(done.Id) is { Status: Contracts.ProposalStatus.Approved, UndoneAt: null } && NamedIn9(words).All(n => n.Equals(BareName(done.Title), StringComparison.OrdinalIgnoreCase)) && (GwOnlyNotYet(said) || !SaysDay(words) && !NtHasHour(words, today)))
            return Now("not yet: as it was before", MeaningReader.Order, zh ? "撤销刚才的改动。" : "Undo the last change.");
        // "then just block the morning please"
        if (read.Kind is MeaningReader.Order or MeaningReader.Chat or MeaningReader.Ask && GwBlock.Match(words) is { Success: true } block && !FtKeepFree.IsMatch(words) && !NtHasHour(words, today)
            && (AkDaysOf(CwDated(words, today)) is [var typed8] ? typed8 : AkDaysOf(CwDated(words, today)).Count == 0 && _talkSoFar is [.., { } just] ? AkDaysOf(just.Answer ?? string.Empty).Concat(AkDaysOf(just.Said)).Select(d => d.Date).Distinct().ToList() is [var told8] ? told8 : null : (DateTime?)null) is { } onDay && onDay.Date >= today)
        {
            var (from, till) = block.Groups["p"].Value.ToLowerInvariant() switch { "morning" or "上午" or "早上" => (8, 12), "afternoon" or "下午" => (13, 18), "evening" or "晚上" => (18, 22), _ => (8, 22) };
            FtCounted(onDay.Date);
            FwHour(new TimeOnly(from, 0), new TimeOnly(till, 0));
            return Now("a part of the day is kept", MeaningReader.Order, zh ? $"加留空，{FtDate(onDay.Date, true)} {from:00}:00到{till:00}:00。" : $"Add Blocked time on {FtDate(onDay.Date, false)} from {from:00}:00 to {till:00}:00.");
        }

        if (read.Kind is (MeaningReader.Ask or MeaningReader.Order or MeaningReader.Chat) && GwAsksClash.IsMatch(words) && !GwAnything.IsMatch(words) && !read.Say.Any(x => GwAnyClash.IsMatch(x)) && !(read.Kind == MeaningReader.Order && read.Say.Any(x => NtHasHour(x, today))) && NamedIn9(words).Where(n => Its(n) is { Day: not null }).ToList() is [var one9, var two9]) return Now("whether the two clash", MeaningReader.Ask, zh ? $"{one9}和{two9}撞吗？" : $"Does {one9} clash with {two9}?");
        if (read.Kind == MeaningReader.Order && read.Say is [{ } nameless] && GwNoName.IsMatch(nameless) && GwRemindTail.Match(words) is { Success: true } tail && AkDaysOf(nameless) is [var remindOn])
        {
            FtCounted(remindOn.Date);
            return Now("what the reminder is for", MeaningReader.Order, zh ? $"加{tail.Groups["x"].Value.Trim()}提醒，{FtDate(remindOn.Date, true)}。" : $"Add {tail.Groups["x"].Value.Trim()} reminder on {FtDate(remindOn.Date, false)}.");
        }

        if (read.Kind == MeaningReader.Chat && GwLeave.IsMatch(words) && !GwToSomebody.IsMatch(words) && !AsksByForm(said) && AkDaysOf(GwTakesOff.Replace(CwDated(words, today), "on ${d}, ")) is [var offDay] && offDay.Date >= today) return Now("a day off", MeaningReader.Order, zh ? $"加请假，{FtDate(offDay.Date, true)}，全天。" : $"Add day off on {FtDate(offDay.Date, false)}, all day.");
        // "dentist's been moved": to when is what is missing
        if (read.Kind == MeaningReader.Chat && GwMovedBare.Match(words) is { Success: true } moved && NamedIn9(moved.Groups["x"].Value) is [var movedOne] && !AsksByForm(said)) return Now("it was moved, and not to when", MeaningReader.Order, zh ? $"把{movedOne}推迟。" : $"Move {movedOne} later.");
        // "put it back", behind "I have not deleted anything"
        if (read.Kind is MeaningReader.Order or MeaningReader.Chat && GwPutBack.IsMatch(words) && !SaysDay(words) && !NtHasHour(words, today) && !read.Say.Any(x => GwUndoes.IsMatch(x) || GwPlaceOrNote.IsMatch(x))) return Now("to be as it was", MeaningReader.Order, zh ? "撤销刚才的改动。" : "Undo the last change.");
        // "ugh fine 10 ok, thats it", behind "it ends at 22:00": only said back
        if (read.Kind == MeaningReader.Order && read.Say is [{ } back] && FwToDay.Match(back) is { Success: true } backTo && Its(backTo.Groups["x"].Value) is { Start: { } b0, End: { } b1 } && AkDaysOf(backTo.Groups["d"].Value).Count == 0 && GwSaysBack.IsMatch(words) && !ChangeAsked.IsMatch(said) && ShiftSaid(said) is null && !GwThenAt.IsMatch(words)
            && (GwAskedEnd.IsMatch(_talkSoFar.Count > 0 ? _talkSoFar[^1].Said : string.Empty) || Regex.IsMatch(words, @"写的是|没事|\bthat['’]?s\s+it\b", Loose))
            && HourSaid.Matches(backTo.Groups["d"].Value.Any(SearchTerms.IsCjk) ? backTo.Groups["d"].Value : "at " + backTo.Groups["d"].Value) is [var bh] && FbHourIn(bh.Value.Trim(), b1, b0) == b1 && _talkSoFar is [.., { } toldEnd] && (toldEnd.Answer ?? string.Empty).Contains(b1.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.Ordinal)) return Now("only said back", MeaningReader.Chat);
        // "book revision every one of the next two mornings": tomorrow and the day after
        if (read.Kind == MeaningReader.Order && read.Say.Count is 2 or 3 && GwNextDays.Match(words) is { Success: true } row && (row.Groups["n"].Value is "three" or "3" or "三" ? 3 : 2) == read.Say.Count && read.Say.All(x => Regex.IsMatch(x, @"^(?:Add\b|加)", Loose) && AkDaysOf(x).Count == 1) && read.Say.Select((x, i) => (x, i)).Any(p => AkDaysOf(p.x)[0].Date != today.AddDays(p.i + 1)))
        {
            var days9 = read.Say.Select((x, i) => (Was: x, Now: FtSwapDay(x, AkDaysOf(x)[0].Date, today.AddDays(i + 1), zh))).ToList();
            if (days9.All(d => d.Now is not null))
            {
                for (var i = 1; i <= days9.Count; i++) FtCounted(today.AddDays(i));
                return Now("the days that come next", MeaningReader.Order, [.. days9.Select(d => d.Now!)]);
            }
        }

        // 「火车站，大概四十分钟」, heard as a place of that name: how long is a clause of its own
        if (read.Kind == MeaningReader.Order && read.Say.Count is 1 or 2 && Regex.Split(words, @"[，,]") is { Length: > 1 } clauses && clauses.Select(c => GwOnlyLong.Match(c)).Where(m => m.Success).ToList() is [var length9] && length9.Groups["n"].Value is var long9 && read.Say.Any(x => GwPlaceOrNote.IsMatch(x)) && !read.Say.Any(x => GwLongSet.IsMatch(x))
            && known.Where(l => l.Start is not null && read.Say[0].Contains(l.Name, StringComparison.OrdinalIgnoreCase)).OrderByDescending(l => l.Name.Length).FirstOrDefault() is { } longer9)
        {
            var kept9 = read.Say.Select(x => string.Join(zh ? "，" : ", ", Regex.Split(x.TrimEnd('。', '.'), @"[，,]\s*").Where(c => !GwOnlyLong.IsMatch(c)))).Select(x => Regex.Replace(x, @"\s*(?:大概|差不多|大约|about|around|for)?\s*" + Regex.Escape(long9), string.Empty, Loose)).Where(x => !Regex.IsMatch(x, @"(?:写|:|：|\bto)\W*$", Loose)).Select(x => zh ? x.TrimEnd('。', '，') + "。" : x.TrimEnd('.', ',') + ".").ToList();
            return Now("how long, beside the place", MeaningReader.Order, [.. kept9, zh ? $"把{longer9.Name}改成{long9}。" : $"Make {longer9.Name} {long9} long."]);
        }

        if (read.Say.Count > 0 && GwNotThat.Match(words) is { Success: true } no && NamedIn9(no.Groups["a"].Value) is [var wrong] && NamedIn9(no.Groups["b"].Value).Where(n => !n.Equals(wrong, StringComparison.OrdinalIgnoreCase)).ToList() is [var right] && read.Say.All(x => x.Contains(wrong, StringComparison.OrdinalIgnoreCase) && !x.Contains(right, StringComparison.OrdinalIgnoreCase)))
        {
            NoteMeant($"by the words themselves: not {wrong}, but {right}");
            read = read with { Lean = right, Say = [.. read.Say.Select(x => x.Replace(wrong, right, StringComparison.OrdinalIgnoreCase))] };
        }

        if (read.Kind == MeaningReader.Ask)
        {
            if (read.Say is [{ } plain9])
            {
                if (GwOnDays.IsMatch(plain9)) return Now("the coming one of these days", MeaningReader.Ask, GwOnDays.Replace(plain9, "${w}day"));
                if (GwDaysBetween.Match(plain9.Trim()) is { Success: true } apart9 && Its(apart9.Groups["x"].Value) is { } until9) return Now("how many days", MeaningReader.Ask, zh ? $"离{until9.Name}还有几天？" : $"How many days until {until9.Name}?");
                if (GwToDoBefore.IsMatch(plain9.Trim())) return Now("what is still to do", MeaningReader.Ask, zh ? "还有什么没做？" : "What is still to do?");
                if (GwFirstOn.Match(plain9.Trim()) is { Success: true } first9) return Now("the first of that day", MeaningReader.Ask, $"What is the first thing on {first9.Groups["d"].Value}?");
            }

            // "Does Yoga class tomorrow clash with anything?"
            if (read.Say is [{ } clash] && GwClashDay.Match(clash.Trim()) is { Success: true } on && Its(on.Groups["x"].Value) is { } clashes) return Now("whether it clashes", MeaningReader.Ask, zh ? $"{clashes.Name}跟别的有冲突吗？" : $"Does {clashes.Name} clash with anything?");
            // 「看房之后我还有空吗」: from where it ends
            if (read.Say.Count == 1 && GwFreeAfter.Match(words) is { Success: true } free && known.Where(l => l is { Day: not null, End: not null } && GwNames(free.Groups["x"].Value.Replace("完", string.Empty, StringComparison.Ordinal), l.Name)).DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day)).ToList() is [{ End: { } over, Day: { } day9 } behind])
            {
                FtCounted(day9.Date);
                FwHour(over);
                return Now("free behind " + behind.Name, MeaningReader.Ask, zh ? $"{FtDate(day9.Date, true)} {over:HH:mm} 以后有空吗？" : $"Am I free on {FtDate(day9.Date, false)} after {over:HH:mm}?");
            }
        }

        return read;
    }

    /// <summary>One plain sentence of the reading, put right by what was typed.</summary>
    private string GwOne(string one, List<string> all, string words, string said, List<MeaningLine> known, string lean)
    {
        var cn = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set|delete|mark)", Loose);
        var task = FbNewTask.IsMatch(one);
        var verb = task ? "task" : VerbOf(one.TrimEnd('.', '。'), cn);
        var today = FrameClock().Date;
        MeaningLine? Its(string name) => known.FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        static string At(string h) => h.Any(SearchTerms.IsCjk) || Regex.IsMatch(h, @"^\s*(?:at|noon|mid)", Loose) ? h : "at " + h.Trim();
        string Ends(string name, TimeOnly t) { FwHour(t); return cn ? $"把{name}的结束时间改到{NtClock(t, true)}。" : $"Make {name} end at {NtClock(t, false)}."; }

        if (verb is "add" or "move") one = GwUntil.Replace(one, m => cn ? $"{m.Groups["a"].Value.Trim()}到{m.Groups["b"].Value.Trim()}" : $"from {m.Groups["a"].Value.Trim()} to {m.Groups["b"].Value.Trim()}");
        // "on Sat 2 Jan from 10 to 12 at Camp5": the name was "climbing with Haziq on"
        one = GwWeekdayDate.Replace(one, m => AkDaysOf(m.Groups["d"].Value) is [var that] && that.DayOfWeek.ToString().StartsWith(m.Groups["w"].Value, StringComparison.OrdinalIgnoreCase) ? "on " + m.Groups["d"].Value : m.Value);
        one = TcOne(OneSpelling.HoursAndMinutes(one), said, known);
        // "at 12 for 45 min", heard as "from 12 to 45 minutes"
        if (verb == "add") one = GwFromToLong.Replace(one, m =>
        {
            var at = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) * 60 + (m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);
            var till = at + int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            FwHour(new TimeOnly(till / 60 % 24, till % 60), new TimeOnly((till / 60 + 12) % 24, till % 60));
            return $"from {at / 60}:{at % 60:00}{m.Groups["a"].Value} to {(till / 60 > 12 && at / 60 <= 12 ? till / 60 - 12 : till / 60)}:{till % 60:00}{m.Groups["a"].Value}";
        });
        // 「佢话想倾耐啲，加到一个钟」, heard as "an hour longer": an hour in all
        if (GwBySome.Match(one) is { Success: true } some && GwToLength.Match(words) is { Success: true } whole && Its(some.Groups["x"].Value) is { } wholeOne && MinutesSaid(some.Groups["n"].Value) == MinutesSaid(whole.Groups["n"].Value)) return cn ? $"把{wholeOne.Name}改成{whole.Groups["n"].Value}。" : $"Make {wholeOne.Name} {whole.Groups["n"].Value} long.";
        // 「那结束后一个小时帮我排个吃早餐」: an hour behind the end of what was spoken of
        if (cn && verb == "add" && GwLaterBy.Match(words) is { Success: true } lag && MinutesSaid(lag.Groups["n"].Value + lag.Groups["u"].Value) is { TotalMinutes: > 0 and <= 240 } by && NewName(one, true) is { Length: > 1 } what9
            && (known.Where(l => l is { Day: not null, End: not null } && l.Name.Equals(lean.Trim(), StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Day, l.End)).ToList() is [var leanOne] ? leanOne
                : _talkSoFar is [.., { } spoke] && known.Where(l => l is { Day: not null, End: not null } && (spoke.Answer ?? string.Empty).Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Name, l.Day)).ToList() is [var spokenOne] ? spokenOne : null) is { End: { } over9, Day: { } onDay9 })
        {
            var goesAt = over9.Add(by);
            FtCounted(onDay9.Date);
            FwHour(goesAt);
            return $"加{Regex.Replace(what9, @"^(?:在)?.{2,12}?(?:之后|后)(?:\S{1,4}(?:分钟|小时))?", string.Empty, Loose) switch { { Length: > 1 } bare9 => bare9, _ => what9 }}，{FtDate(onDay9.Date, true)} {goesAt:HH:mm}。";
        }

        // "yes saturday 2 pm, put it there", of a task due on the Saturday after the next one: that Saturday
        if (verb == "add" && AkDaysOf(one) is [var weekday9] && AkDaysOf(OneSpelling.Of(said)) is [var typed9] && typed9.Date == weekday9.Date && WeekdaysIn(said).Distinct().Count() == 1 && NewName(one, cn) is { Length: > 1 } called9 && Its(called9) is not null
            && _talkSoFar is [.., { } toldDay] && _turnNo - toldDay.Turn <= 1 && (toldDay.Answer ?? string.Empty).Contains(called9, StringComparison.OrdinalIgnoreCase) && AkDaysOf(toldDay.Answer ?? string.Empty).Select(d => d.Date).Distinct().Where(d => d > weekday9.Date && d.DayOfWeek == weekday9.DayOfWeek && d <= weekday9.Date.AddDays(14)).ToList() is [var itsOwn] && FtSwapDay(one, weekday9.Date, itsOwn.Date, cn) is { } onItsOwn)
        {
            FtCounted(itsOwn.Date);
            one = onItsOwn;
        }

        // "swap the dentist and the pottery class": the hour of the other one is that very hour, and not the one twelve hours off that lies nearer
        if (verb == "move" && all.Count == 2 && FtSwap.IsMatch(words) && FwToDay.Match(one) is { Success: true } swaps && Its(swaps.Groups["x"].Value) is { } swapped9 && HourSaid.Matches(At(swaps.Groups["d"].Value)) is [var otherHour] && !GwHalfWord.IsMatch(swaps.Groups["d"].Value)
            && known.Where(l => l.Start is { } && !l.Name.Equals(swapped9.Name, StringComparison.OrdinalIgnoreCase) && all.Any(a => a != all[all.IndexOf(one) is >= 0 and var me ? me : 0] && a.Contains(l.Name, StringComparison.OrdinalIgnoreCase))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ Start: { } theirs }] && FbHourIn(otherHour.Value.Trim(), theirs) == theirs && swaps.Groups["d"].Value.LastIndexOf(Regex.Replace(otherHour.Value.Trim(), @"^at\s+", string.Empty, Loose), StringComparison.OrdinalIgnoreCase) is >= 0 and var hourAt)
        {
            var bare9 = Regex.Replace(otherHour.Value.Trim(), @"^at\s+", string.Empty, Loose);
            var target9 = swaps.Groups["d"].Value.Remove(hourAt, bare9.Length).Insert(hourAt, NtClock(theirs, cn));
            FwHour(theirs);
            return one[..swaps.Groups["d"].Index] + target9 + one[(swaps.Groups["d"].Index + swaps.Groups["d"].Length)..];
        }

        // "ten minutes before nine", 「九点前十五分钟」, heard as nine; and in the morning when what begins at nine that day does
        if (verb == "add" && OneSpelling.AheadOf(said) is var (from8, at8) && HourSaid.Matches(OneSpelling.Of(said)).Count == 1 && HourSaid.Matches(one) is [var h8] && FbHourIn(At(h8.Value.Trim()), at8 < new TimeOnly(12, 0) ? at8 : at8.AddHours(-12)) is { } heard8)
        {
            var bare8 = Regex.Replace(h8.Value, @"^\s*at\s+", string.Empty, Loose).Trim();
            var half8 = GwHalfWord.Match(h8.Value) is { Success: true } hw ? hw.Value.Trim() : null;
            var begins8 = AkDaysOf(one) is [var on8] && known.Where(l => l.Start is { } s8 && l.Day?.Date == on8.Date && s8.Hour % 12 == from8.Hour % 12 && s8.Minute == from8.Minute).ToList() is [{ Start: { } s9 }] ? s9 : (TimeOnly?)null;
            if (heard8.Hour % 12 != at8.Hour % 12 || heard8.Minute != at8.Minute || half8 is null && begins8 is not null)
            {
                var put8 = begins8 is { Hour: var bh8 } ? new TimeOnly(at8.Hour % 12 + (bh8 >= 12 && !(bh8 == 12 && at8.Hour % 12 == 11) ? 12 : 0), at8.Minute) : at8;
                if (begins8 is null && heard8.Hour % 12 != from8.Hour % 12) half8 = null;   // 「下午三点」, made of fifteen minutes
                FwHour(put8, put8.AddHours(12));
                one = one[..h8.Index] + h8.Value.Replace(bare8, begins8 is not null ? NtClock(put8, cn) : (cn && half8 is not null ? half8 : string.Empty) + $"{at8.Hour % 12 switch { 0 => 12, var k => k }}:{at8.Minute:00}" + (!cn && half8 is not null ? " " + half8 : string.Empty), StringComparison.Ordinal) + one[(h8.Index + h8.Length)..];
            }
        }

        // 「因为下周一要交表，所以银行那个先提前」, heard as a move to that Monday, on which it stands: earlier is not that day
        if (verb == "move" && FwToDay.Match(one) is { Success: true } soon && Its(soon.Groups["x"].Value) is { Day: { } stands9 } sooner9 && GwSoonerWord.IsMatch(words) && ShiftSaid(said) is null && AkDaysOf(soon.Groups["d"].Value) is [var notSooner] && notSooner.Date >= stands9.Date && !HourSaid.IsMatch(soon.Groups["d"].Value) && !GwHalfWord.IsMatch(soon.Groups["d"].Value) && !NtHasHour(words, today)) return cn ? $"把{sooner9.Name}提前。" : $"Move {sooner9.Name} earlier.";
        // "at 11 for about an hour and a haircut at 1", heard as "an hour and a half"
        if (GwHourAndHalf.IsMatch(one) && !GwHalfSaid.IsMatch(said)) one = GwHourAndHalf.Replace(one, cn ? "一个小时" : "1 hour");
        if (cn && verb is "add" or "task")
        {
            one = GwBa.Replace(one, "${lead}${v}${o}");
            if (GwBaSaid.Match(said) is { Success: true } ba && ba.Groups["o"].Value + ba.Groups["v"].Value is var turned && one.Contains(turned, StringComparison.Ordinal)) one = one.Replace(turned, ba.Groups["v"].Value + ba.Groups["o"].Value, StringComparison.Ordinal);   // 「客厅窗帘洗」
        }

        // 「把冰箱清空的截止改到一月底」, "due by the end of January": the last day of that month
        if (GwMonthPart.Match(one) is { Success: true } part && part.Groups["m"].Value is { Length: > 1 } month && !Regex.IsMatch(month, "[这本下个]|month", Loose) && (task || verb == "move" || Regex.IsMatch(one, @"截止|\bdue\b|\bdeadline\b", Loose)) && GwVague(part.Value) is { } onIt)
        {
            FtCounted(onIt);
            one = one[..part.Index] + FtDate(onIt, cn) + one[(part.Index + part.Length)..];
        }

        // "due sometime next week", 「一月中旬截止」
        if (task && AkDaysOf(one).Count == 0 && GwLastDay.Match(one) is { Success: true } last && GwVague(last.Value) is { } vague)
        {
            FtCounted(vague);
            one = one[..last.Index] + (cn ? $"，{FtDate(vague, true)}截止。" : $", due {FtDate(vague, false)}.");
        }

        // 「没说上午还是下午」 of nine to twelve: it ends at noon
        if (verb == "add" && !GwHalfWord.IsMatch(said) && !GwHalfWord.IsMatch(one) && GwToNoon.Match(one) is { Success: true } noon)
            one = cn ? one.Insert(noon.Groups["a"].Index, "上午") : one.Insert(noon.Groups["a"].Index + noon.Groups["a"].Length, " am");

        if (verb == "add" && AkDaysOf(CwDated(words, today)).Count == 0 && !SaysDay(words) && GwVague(words) is null && AkDaysOf(one).Select(d => d.Date).Distinct().ToList() is [var heardOn])
        {
            // 「那快递就银行办完顺路寄」: on the day of the bank; 「那四点到五点塞个去超市」: on the day that was just told
            DateTime? its = !GwOtherDay.IsMatch(words) && GwBesideWhat(words) is { } besides && known.Where(l => l is { Day: not null, Start: not null } && l.Day.Value.Date >= today && GwNames(besides, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ Day: { } beside }] ? beside.Date : null;
            if (its is null && _talkSoFar is [.., { } just] && _turnNo - just.Turn <= 1 && AkDaysOf(just.Answer ?? string.Empty).Select(d => d.Date).Distinct().ToList() is [var told] && told >= today && !GwOtherDay.IsMatch(words) && !AkDaysOf(just.Said).Any(d => d.Date == heardOn) && heardOn != today && ShiftSaid(said) is null && !GwShiftWord.IsMatch(words)
                && lean.Length > 1 && known.Where(l => l.Day is not null && GwNames(lean, l.Name)).ToList() is { Count: > 0 } leaned && leaned.Any(l => l.Day!.Value.Date == told) && !leaned.Any(l => l.Day!.Value.Date == heardOn)) its = told;
            if (its is { } day && day != heardOn && FtSwapDay(one, heardOn, day, cn) is { } put && AkDaysOf(put).All(d => d.Date == day))
            {
                FtCounted(day);
                one = put;
            }
        }

        // "make it finish at 10, I'm meeting Lisa at 10.30": behind an evening that ends at ten
        if (verb == "add" && all.Count > 1 && all.Select(s => FwSetsEnd.Match(s)).FirstOrDefault(m => m.Success) is { } ending && Its(ending.Groups["x"].Value) is { Start: { Hour: >= 12 } s6, End: { } e6, Day: { } d6 } && FbHourIn(At(ending.Groups["h"].Value), e6, s6) is { } over && HourSaid.Matches(one) is { Count: 1 } h6 && !GwHalfWord.IsMatch(h6[0].Value)
            && AkDaysOf(one).All(d => d.Date == d6.Date) && FbHourIn(At(h6[0].Value.Trim()), over, over.AddMinutes(-1)) is { Hour: >= 12 } next && next.ToTimeSpan() - over.ToTimeSpan() <= TimeSpan.FromHours(3))
        {
            FwHour(next);
            var lead = Regex.Match(h6[0].Value, @"^\s*(?:at\s+)?", Loose).Value;
            one = one[..h6[0].Index] + lead + NtClock(next, cn) + one[(h6[0].Index + h6[0].Length)..];
        }

        // 「几点结束不知道 先写到一点好了」, heard of the drinks to buy: what has a beginning has an end
        if (FwSetsEnd.Match(one) is { Success: true } ends)
        {
            var name = ends.Groups["x"].Value.Trim();
            var its = Its(name);
            if (its is { Start: null } && (its.Due || its.TaskCard) && CwCards(3).LastOrDefault(c => c.Item is { Kind: "block", Start: not null }) is { Name.Length: > 1 } begins && Its(begins.Name) is { } entry)
            {
                (its, one) = (entry, one.Replace(name, entry.Name, StringComparison.OrdinalIgnoreCase));
                name = entry.Name;
            }

            if (its is { Start: { } s5, End: { } e5 })
            {
                if (GwEndsAt.Matches(words) is { Count: 1 } typedEnd && FbHourIn(At(typedEnd[0].Groups["h"].Value), e5, s5) is { } t5 && FbHourIn(At(ends.Groups["h"].Value), e5, s5) is { } h5 && t5 != h5 && ElTillIs(words, e5) != h5) return Ends(its.Name, t5);   // "give it til half 5 … still done by 7": two ends, of two things
                if (s5.Hour >= 17 && !Regex.IsMatch(said, @"早上|上午|中午|下午|\b(?:noon|morning|afternoon|pm)\b", Loose) && FbHourIn(At(ends.Groups["h"].Value), new TimeOnly(1, 0)) is { Hour: < 4 } into) return FwNight(its.Name, ends.Groups["h"].Value.Trim(), cn, into);
            }

            return one;
        }

        // 「我妈说视频改早一点」: how much earlier was not said
        if (verb == "move" && !said.Contains("个点", StringComparison.Ordinal) && GwBit.Match(one) is { Success: true } bit && Its(bit.Groups["x"].Value) is { } bits && MinutesSaid(GwBitSaid.Replace(said, " ")) is null && !HourSaid.IsMatch(GwBitSaid.Replace(said, " ")))
            return cn ? $"把{bits.Name}{(GwEarly.IsMatch(bit.Value[bit.Groups["x"].Length..]) ? "提前" : "推迟")}。" : $"Move {bits.Name} {(GwEarly.IsMatch(bit.Groups["w"].Value) ? "earlier" : "later")}.";
        if (verb != "move" || FwToDay.Match(one) is not { Success: true } to || Its(to.Groups["x"].Value) is not { } goes) return one;

        var target = to.Groups["d"].Value;
        if ((goes.Due || goes.TaskCard) && AkDaysOf(target).Count == 0 && !HourSaid.IsMatch(target) && GwVague(target) is { } loose)
        {
            FtCounted(loose);
            return cn ? $"把{goes.Name}改到{FtDate(loose, true)}。" : $"Move {goes.Name} to {FtDate(loose, false)}.";
        }

        if (goes is not { Start: { } start, End: { } end } || HourSaid.Matches(At(target)) is not { Count: 1 } || GwRange.IsMatch(target)) return one;
        // 「星期一十一点半银行那个 能不能改到下午」, heard as "half past eleven in the afternoon": which hour of the afternoon was not said
        if (GwToHalf.Match(words.Trim()) is { Success: true } half)
        {
            var day = AkDaysOf(half.Groups["d"].Value) is [var d9] ? d9.Date : (DateTime?)null;
            return cn ? $"把{goes.Name}改到{(day is { } z ? FtDate(z, true) : string.Empty)}{half.Groups["p"].Value}。" : $"Move {goes.Name} to {(day is { } e ? FtDate(e, false) + " in " : string.Empty)}the {half.Groups["p"].Value.ToLowerInvariant()}.";
        }

        // 「九点到九点半 就这样」, heard as half past nine alone
        if (all.Count == 1 && AkDaysOf(target).All(d => d.Date == goes.Day?.Date) && !Regex.IsMatch(target, @"\bfrom\b|到", Loose) && GwRange.Match(words) is { Success: true } range && FbHourIn(At(range.Groups["a"].Value), start) is { } from && FbHourIn(At(range.Groups["b"].Value), from.AddHours(1), from) is { } till && FbHourIn(At(target), start) is { } heard && (heard == from || heard == till))
        {
            FwHour(from, till);
            return cn ? $"把{goes.Name}改到{NtClock(from, true)}到{NtClock(till, true)}。" : $"Move {goes.Name} to {NtClock(from, false)} to {NtClock(till, false)}.";
        }

        // 「四点太晚了 三点半」, of something that ends at four
        if (GwTooLate.Match(words) is { Success: true } late && FbHourIn(At(late.Groups["a"].Value), end) == end && FbHourIn(At(late.Groups["a"].Value), start) != start && FbHourIn(At(late.Groups["b"].Value), end, start) is { } sooner) return Ends(goes.Name, sooner);
        // 「迟到十五分钟，九点一刻才能到，改一下开始时间」
        if (GwStartOnly.IsMatch(said) && !GwEndToo.IsMatch(said) && FbHourIn(At(target), start) is { } begin && begin != start && begin < end && AkDaysOf(target).All(d => d.Date == goes.Day?.Date))
        {
            FwHour(begin);
            return cn ? $"把{goes.Name}的开始时间改到{NtClock(begin, true)}。" : $"Make {goes.Name} start at {NtClock(begin, false)}.";
        }

        return one;
    }

    /// <summary>"and buy paint, is that before new year", 「那海报初稿是不是在考试之前」: yes or no, with the line.</summary>
    private async Task<ChatReply?> GwIsBeforeAsync(string message, string text, CancellationToken ct)
    {
        if (GwIsBefore.Match(text) is not { Success: true } ask) return null;
        var today = FrameClock().Date;
        var zh = text.Any(SearchTerms.IsCjk);
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Select(a => (a.Name, a.Line, NowOf(a).Day)).Where(a => a.Day != DateTime.MaxValue.Date).ToList();
        if (all.Where(a => GwNames(ask.Groups["x"].Value, a.Name)).DistinctBy(a => (a.Name.ToLowerInvariant(), a.Day)).ToList() is not [var x]) return null;
        var other = ask.Groups["y"].Value.Trim();
        DateTime? day = GwNewYear.IsMatch(other) ? new DateTime(today.Month == 1 && today.Day == 1 ? today.Year : today.Year + 1, 1, 1) : AkDaysOf(OneSpelling.Of(other)) is [var said] ? said.Date : null;
        string? what = day is { } d ? FrameMessages.Day(d) : null;
        if (day is null && all.Where(a => a.Name != x.Name && GwNames(other, a.Name)).DistinctBy(a => (a.Name.ToLowerInvariant(), a.Day)).ToList() is [var y]) (day, what) = (y.Day, zh ? $"「{y.Name}」（{FrameMessages.Day(y.Day)}）" : $"\"{y.Name}\" ({FrameMessages.Day(y.Day)})");
        if (day is not { } on || what is null) return null;
        var asksBefore = Regex.IsMatch(ask.Groups["w"].Value, "before|前", Loose);
        var isBefore = x.Day.Date < on.Date;
        return Program(message, Listed(message, FrameMessages.T467(isBefore == asksBefore, x.Day.Date == on.Date, isBefore, x.Line, what), [x.Line]), "card-words");
    }

    /// <summary>"sam says anatomy lab is cancelled, not sure though. dont delete it yet": it stands, and that is said.</summary>
    private async Task<ChatReply?> GwNotDeletedAsync(string message, string text, CancellationToken ct) =>
        (GwNotDelete.IsMatch(text) || GwMaybeOff.IsMatch(text) && !AsksToDelete(text) && !AsksByForm(text) && !GwOtherWish.IsMatch(text)) && !ChangeAsked.IsMatch(text) && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => GwNames(text, a.Name)).ToList() is { Count: > 0 and < 4 } there && there.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
            ? Program(message, Listed(message, FrameMessages.T228([.. there.Select(a => a.Line)]), [.. there.Select(a => a.Line)]), "card-words") : null;
}
