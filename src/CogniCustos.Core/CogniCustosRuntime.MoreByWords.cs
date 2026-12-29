using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-27 (evening), after the used exam packs had been asked again: half of a sentence was heard, or it was heard in words the program did not know. What the student typed settles it.
public sealed partial class CogniCustosRuntime
{
    private const string
        MwLen = @"(?:an?|one|half\s+an|\d+(?:\.5)?|two|three|five|ten|fifteen|twenty|thirty|forty(?:[\s-]five)?|ninety)\s*(?:and\s+a\s+half\s+)?(?:h|hrs?|hours?|mins?|minutes?)\b(?:\s+and\s+a\s+half)?",
        MwLenZh = "(?:一个半|半个?|[一二两三四五六七八九十\\d]{1,3}个?半?)(?:小时|钟头|分钟|钟)",
        MwLenEnd = @"(?:\s+(?:tops|max|ish|or\s+so|at\s+most|long|only|roughly|maybe))*\W*$",
        MwLenLead = @"(?:(?:for|about|abt|like|only|just|takes?|its?|it['’]s)\s+)*";

    private static readonly Regex
        // "gonna get chips straight after with the girls, an hour tops", "and before that, take bus, 30 min"
        MwBehindEn = new(@"^\W*(?:(?:and|then|so|also|oh|ok(?:ay)?|right|well|gonna|going\s+to|gotta|we(?:['’]?ll|['’]?re)?|i(?:['’]?ll|['’]?m)?|ill|im|need\s+to|have\s+to|want\s+to|let['’]?s|lets)[,\s]+)*(?<w>[a-z][a-z'’ ]{2,40}?)\s+(?:straight|right|directly|immediately)\s+(?<o>after|before)(?:wards?|hand)?(?:\s+(?:that|it|this|them))?(?<more>\s+with\s+[a-z'’ ]{2,25}?)?[,.\s]+" + MwLenLead + "(?<len>" + MwLen + ")" + MwLenEnd, Loose),
        MwBesideEn = new(@"^\W*(?:(?:and|then|so|also|oh|ok(?:ay)?|well)[,\s]+)*(?:(?:right|straight|just)\s+)?(?<o>before|after)\s+(?:that|it|this)[,\s]+(?:(?:i|we|i['’]?ll|we['’]?ll|ill|gonna|gotta|need\s+to|have\s+to|want\s+to|let['’]?s|lets)\s+)*(?<w>[a-z][a-z'’ ]{2,40}?)[,\s]+" + MwLenLead + "(?<len>" + MwLen + ")" + MwLenEnd, Loose),
        // 「搬完我接着补觉，睡到中午十二点」, 「前一天晚上值完班，我再留一个小时理理思路」
        MwBehindZh = new("(?<x>[\\u4e00-\\u9fffA-Za-z0-9]{0,8}?)(?:完(?:了|事|班|课|车|球|饭|会)?|(?:之后|以后))[，,\\s]*(?:我|咱|我们)?(?:(?:再|就|接着|马上|直接|顺便|紧接着)+|(?=[留花腾]))(?:(?:留|花|用|腾)(?:出)?(?<len>" + MwLenZh + ")(?<w>[^，,。\\s]{2,8})|(?<w>[^，,。\\s]{2,8})[，,\\s]+[^，,。]{0,4}?(?:(?:到|至)(?<till>(?:早上|上午|中午|下午|晚上)?[一二三四五六七八九十两\\d]{1,3}点(?:半|一刻|三刻)?)|(?<len>" + MwLenZh + ")))", RegexOptions.CultureInvariant),
        MwNoDeed = new(@"^(?:make|move|push|put|shift|change|start|end|finish|set|keep|it|that|went|was|were|had|did|got|took|came|is|are|he|she|they|the|how|what|when|if)\b", Loose),
        MwSameHour = new(@"\bsame\s+(?:time|hour)s?\b|(?:时间|钟点)(?:不变|照旧|一样)|同(?:一个?|样)(?:时间|钟点)", Loose),
        MwNoStudy = new(@"\b(?:nap|sleep|meal|diet|travel|trip|escape|exit|backup|holiday|party|emergency)\s+plan\b", Loose),
        MwAtPlace = new(@"(?<=\d(?:\s*[ap]\.?m\.?)?)\s+(?:at|in)\s+(?:the\s+)?[a-z][a-z' ]{2,25}(?=\?\s*$)", Loose),
        MwPlaceOf = new(@"^set\s+the\s+place\s+of\s+(?<n>.+?)\s+to\s+|^把(?<n>.+?)的?(?:地点|地方)(?:改成|改到|改为|设为|写成|换成)", Loose),
        // 「嗯不看了」, "maybe not, im broke": said of the card that waits
        MwNotAnyMoreZh = new("^(?:嗯+|哦|噢|好吧?|行吧?|那就?|唉|诶|还是|算了|那算了|我们?|也|就|[，,、。\\s])*(?:不|没)(?<v>去|来|要|弄|搞|约|看|吃|练|打|做|买|跑|学|上|参加|唱|逛|玩|喝|剪|洗|游|爬|骑|聚)了(?:吧|啦|哈|呀|[。！!~～\\s])*$", RegexOptions.CultureInvariant),
        MwNotAnyMoreEn = new(@"^\W*(?:(?:ok(?:ay)?|hmm+|nah+|no|well|um+|actually|yeah|ah+|oh|then|so|eh|i\s+think)[,.\s]+)*(?:maybe\s+not|probably\s+not|(?:i['’]?m|we['’]?re|im|were|i\s+am|we\s+are)\s+not\s+(?:going|gonna\s+go|coming|doing\s+(?:it|that))|not\s+(?:going|doing\s+(?:it|that))|(?:i|we)\s+(?:won['’]?t|wont)\s+(?:go|do\s+(?:it|that)|bother)|(?:let['’]?s|lets)\s+not|let['’]?s\s+skip\s+(?:it|that))\b(?:\s*,?\s*(?:then|anymore|after\s+all|la+h?|haha|lol|sorry|(?:i['’]?m|im)\s+(?:so\s+|too\s+)?\w+|too\s+\w+))*\W*$", Loose),
        MwNotChangedZh = new("(?:不对|不是|搞错|弄错|说错|记错|看错|错了)[^。！？]{0,14}?(?:没有?|不)(?:变|改|动)(?!成|到|了主意)|(?:没有?)(?:变|改)[^。！？]{0,10}(?:搞错|弄错|说错|记错|看错)", RegexOptions.CultureInvariant),
        MwNotChangedEn = new(@"\b(?:no|wait|oops|sorry|actually|my\s+bad|wrong|mistake|misread|nvm|ignore)\b.{0,60}?\b(?:(?:has\s?n['’]?t|has\s+not|did\s?n['’]?t|did\s+not|is\s?n['’]?t|is\s+not|not)\s+(?:been\s+)?(?:chang\w+|mov\w+|shift\w*)|(?:is|stays?|still)\s+(?:the\s+same|as\s+(?:it\s+)?(?:was|before)|unchanged))\b", Loose),
        MwOnePartZh = new("(?:地点|地方|教室|房间|结束|开始|日子|日期|时间|钟点|名字)[^，,。]{0,3}(?:没有?|不)(?:变|改|动)", RegexOptions.CultureInvariant),
        MwWeekAfter = new(@"^what\s+(?:is|do\s+i\s+have|comes)\s+(?:on\s+|due\s+|up\s+)*(?:in\s+|during\s+)?the\s+(?:week\s+after|following\s+week)(?:\s+(?:that|this|it))?\W*$", Loose),
        MwAnywhere = new(@"\bdouble[\s-]*book\w*|\b(?:any(?:where|thing|\s+of\s+(?:it|them|my)\b.{0,12})?|stuff|things)\b.{0,20}\b(?:clash|overlap|conflict)\w*|\b(?:clash|overlap|conflict)\w*\s+(?:any(?:where)?|at\s+all)\b|有(?:没有)?(?:什么)?(?:时间)?(?:冲突|撞|重叠)(?:的)?(?:吗|么|没)?\W*$|^\W*(?:有)?没(?:有)?(?:什么)?(?:撞|冲突|重叠)", Loose),
        MwPointsAt = new(@"\b(?:it|that|this|those|these|they)\b|那|这|它", Loose),
        MwRemindIt = new(@"\b(?:remind|nudge|ping|tell)\s+me\s+(?:about|abt|of)\s+(?:it|that|this|them)\b|\bremind\s+me\s+(?:again\s+)?(?:the\s+(?:night|day|evening|morning)|on|at|tonight|tomorrow)\b(?!.*\bto\s+[a-z]{2,})", Loose),
        MwRemindItZh = new("提醒(?:一下)?我(?:一下|一声|这件事|这个)?(?:吧|哈|哦|呀|啊)?[。！!\\s]*$", RegexOptions.CultureInvariant),
        MwMoveTo = new(@"^move\s+(?<n>.+?)\s+to\s+(?<w>.+?)\W*$", Loose),
        MwMoveToZh = new("^把(?<n>.+?)(?:改到|挪到|移到)(?<w>.+?)[。\\s]*$", RegexOptions.CultureInvariant),
        MwBothZh = new("(?<a>[^，,。；;]{1,16}?)(?:跟|和|与|、|还有|同)(?<b>[^，,。；;]{1,16}?)(?:这)?(?:两个|两件|俩)?(?:事|任务)?(?:都|全都?|一起|统统|一块儿?)", RegexOptions.CultureInvariant),
        MwBothEn = new(@"\bboth\s+(?:the\s+|my\s+|of\s+)*(?<a>[^,.;]{2,40}?)\s+and\s+(?:the\s+|my\s+)?(?<b>[^,.;]{2,40}?)(?=\s+(?:to|on|by|till|until|are|is|can|should|need|got|get|have|moved?|pushed?|done|finished|back|an?|one|two|\d)\b|\W*$)|(?:^|[,.;]|\b(?:move|push|put|shift|bring|the|my)\s)\s*(?:the\s+|my\s+)?(?<a>[^,.;]{2,40}?)\s+and\s+(?:the\s+|my\s+)?(?<b>[^,.;]{2,40}?)\s+(?:should\s+|can\s+|need\s+to\s+|are\s+|have\s+|got\s+)?(?:both|together)\b", Loose),
        MwFreeBefore = new(@"^(?<x>.{2,24}?)(?:之前|以前|前)(?:的)?(?:还)?(?:有)?(?:几天|哪几天|哪些天|哪天|哪一天)(?:是|会|都)?(?:全|完全|整天)?(?:有空|空|没事|没安排|没有安排)(?:的)?[？?\s]*$|^(?:which|what|how\s+many)\s+(?:free\s+)?days\s+(?:are\s+(?:still\s+)?(?:free|empty)\s+|am\s+i\s+(?:completely\s+)?free\s+|do\s+i\s+have\s+(?:free\s+)?)?(?:left\s+)?before\s+(?:the\s+|my\s+)?(?<x>.{3,50}?)(?:\s+(?:am\s+i|are)\s+free)?\W*$", Loose),
        MwRemindThing = new(@"\bremind\s+me\s+(?:about|abt|of)\b|提醒(?:一下)?我", Loose),
        MwWriteTo = new("^(?:帮我|请|麻烦)?写给(?<w>[^，,。：:\\s]{1,8})[，,：:\\s]+(?<m>.{3,})$", RegexOptions.CultureInvariant),
        MwSwapZh = new("^(?:还有|然后|再|顺便|那|哦|对了|[，,\\s])*(?:把|将)?(?<x>[^，,。]{2,10}?)(?:改|换)(?:成|为|到|做)?(?<y>[^，,。]{1,16})$", RegexOptions.CultureInvariant),
        MwSwapEn = new(@"^\W*(?:(?:and|also|oh|ok(?:ay)?|then|pls|please|wait|actually)[,\s]+)*(?:change|swap|replace)\s+(?:the\s+)?(?<x>[^,]{3,40}?)\s+(?:to|with|into|for)\s+(?<y>[^,]{1,60}?)\W*$", Loose),
        MwAddToZh = new("^(?:还有|然后|再|顺便|那|哦|也|对了|[，,\\s])*(?:加上|补上|添上|加一句|补一句|写上|说上)(?!.{0,6}(?:日历|日程|待办|任务|提醒))", RegexOptions.CultureInvariant),
        MwAddToEn = new(@"^\W*(?:(?:and|also|oh|ok(?:ay)?|then)[,\s]+)*(?:add|say|mention|include)\s+(?:in\s+)?that\b(?!\s*(?:to|in|on)\s+(?:my|the)\s+(?:calendar|list|tasks?))", Loose),
        // 「晚上那两个字前面放地点 艺术中心」, "put the place in the first line"
        MwInText = new(@"那[两几三一]?个?字|那(?:一)?(?:句|段|行)|(?:开头|结尾|末尾|最前面|最后面|标题|称呼|落款|署名).{0,6}(?:加|放|写|改|换|补)|\b(?:in|at)\s+the\s+(?:first|last|top|bottom|end|beginning|start)\s*(?:line|sentence|of\s+(?:it|the\s+(?:message|msg|text|mail|email)))\b", Loose),
        MwWrites = new(@"^(?:please\s+)?(?:write|draft|compose)\s+(?:me\s+)?(?:an?|the|one|it)\b.{0,20}?\b(?:message|msg|text|mail|e-?mail|reply|letter)\b|^(?:帮我)?(?:给.{1,8})?写(?:一?(?:条|封|段|句|个))?(?:消息|信|邮件|话|短信|通知)", Loose),
        MwEarlier = new(@"\b(?:earlier|sooner)\b|提前|提早|往前|早(?:点|些|一点|[一二两三四五六半\d])", Loose),
        MwLater = new(@"\blater\b|\bpush\w*\s+back\b|\bdelay|推迟|延后|往后|推后|晚(?:点|些|一点|[一二两三四五六半\d])", Loose),
        MwReminderOf = new(@"\breminder$|提醒$", Loose),
        // "can you add a thing the evening before", 「前一晚」: the day before the thing that is spoken of
        MwEveOf = new(@"\bthe\s+(?:evening|night|day)\s+before\b(?!\s+(?:the|my|our|his|her|yesterday)\b)|前一(?:天|晚)|头一(?:天|晚)", Loose),
        MwSameMuch = new(@"一样多|同样多|同样的时间|\bby\s+the\s+same(?:\s+amount)?\b|\bthe\s+same\s+amount\b|\bjust\s+as\s+much\b", Loose),
        MwRoomNow = new(@"\b(?:chang\w*|moved?|swap\w*|switch\w*|new)\s+(?:the\s+)?(?:rooms?|venues?|places?|locations?|halls?|labs?)\b[,;.\s]*(?:and\s+)?(?:(?:its?|it['’]s|we['’]?re)\s+)*(?:now|to|in|at)\s+(?:in\s+|at\s+)?(?<p>[A-Za-z0-9][\w .\-]{0,24}?)\W*$|(?:换|改)(?:了)?(?:教室|地方|地点|房间|场地)(?:了)?[，,\s]*(?:现在)?(?:是|在|到|去)(?<p>[^，,。\s]{1,14}?)(?:了)?\W*$", Loose),
        MwWhenever = new(@"\bwhenever\b|随便几点|几点都行|几点都可以|看情况|不知道几点", Loose),
        MwArrives = new(@"(?:点|[:：]\d{2})(?:半|一刻|三刻|[一二三四五六七八九十\d]{1,3}分?)?(?:钟)?(?:前)?(?:就)?(?:要)?到(?:就行|就好|也行|即可|就可以|那边|那里|场)?\W*$|\b(?:be\s+there|get\s+there|arrive)\b.{0,12}?\b(?:at|by|for)\s+\d", Loose),
        MwEnds = new(@"\b(?:end|ends|ending|finish\w*|over|done|until|till|til)\b|结束|完|为止|散", Loose),
        MwEndOf = new(@"^make\s+(?<n>.+?)\s+end\s+at\s+(?<h>.+?)\W*$|^把(?<n>.+?)的结束时间(?:改到|改成|定在)(?<h>.+?)[。\s]*$", Loose),
        MwThatDayThen = new("那天(?<h>(?:早上|上午|中午|下午|晚上)?(?:[一二三四五六七八九十两\\d]{1,3}点(?:半|一刻|三刻)?))(?:就|得|要|先|到场|到|去|来){1,4}(?<w>[\\u4e00-\\u9fff]{2,6})[。！!\\s]*$", RegexOptions.CultureInvariant),
        MwAlarmAt = new(@"闹钟[^，,。]{0,4}?(?<h>(?:早上|上午)?[一二三四五六七八九十两\d]{1,3}点(?:半|一刻|三刻)?)|\balarm\b.{0,10}?\b(?<h>\d{1,2}(?:[:.]\d{2})?)(?!\s*(?:min|hour|h\b))", Loose),
        MwLeadOf = new(@"^remind\s+me\s+(?<n>.+?)\s+before\s+(?<x>.+?)\W*$|^(?<x>.+?)提前(?<n>.+?)提醒我", Loose),
        MwLastOf = new(@"^what\s+is\s+the\s+last\s+(?:task|thing|one|entry|item|event)\s+(?:on\s+)?(?<s>this\s+week|next\s+week|today|tomorrow|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\W*$|^(?<s>今天|明天|这周|下周|周[一二三四五六日天])最后(?:一(?:件事|节课|个|项)|的(?:安排|事))是(?:什么|啥)\W*$", Loose),
        MwAnHourOff = new("(?:推迟?|延后?|晚|早|提前|挪|拖)(?:后|迟)?(?<n>[一两半])个点儿?(?!\\w)", RegexOptions.CultureInvariant),
        MwThenAt = new(@"^(?:那么?|然后|接着)(?!天|个|边|里|时)|^\W*(?:and\s+)?(?:then|so)\b", Loose),
        MwIsDone = new(@"\b(?:already|all\s+done|done|finished|sorted|paid|pay(?:ed)?\s+already|submitted|sent|handed\s+(?:it\s+)?in)\b|(?:已经|都)?(?:交|弄|做|写|搞|办|买|还|寄|付|缴)(?:完|好|掉|了)+(?:了)?[。！!\s]*$|搞定了", Loose),
        MwOneOfThem = new(@"(?<w>短|长|早|晚)(?:一?点)?的那(?:个|场|节|条|次|趟|顿)|那(?:个|场|节|条|次|趟|顿)(?:时间)?(?<w>短|长|早|晚)(?:一?点)?的(?!话|时候)|\bthe\s+(?<w>short|long|early|earli|late)(?:er|est|r)?\s+(?:[a-z]+\s+)?one\b", Loose),
        MwPartDone = new(@"\b(?:some|part|most|bit|few|one|two|three|four|five|six|seven|eight|nine|ten|questions?|pages?)\b|一部分|一点|一些|几道|几页|[一二两三四五六七八九十]+(?:道|页|题|张|份|个)", Loose),
        MwNotYet = new(@"\bnot\b|n['’]?t\b|\b(?:almost|nearly|half|when|if|once|after|before|until|get|be|to|gonna|will|should|must|never|wish)\b|没|还没|快|等|如果|要是|之前|以后|之后|才|再", Loose),
        MwDont = new(@"^\W*(?:(?:hmm+|no|nah|wait|actually|oh|ok(?:ay)?|sorry|um+|uh+)[,.\s]+)+(?:please\s+)?don['’]?t\b(?:\s+(?:do\s+(?:it|that)|bother)|\s*[,.!]|\s+(?:i|im|i['’]m|we|it|its|it['’]s|too)\b|\W*$)", Loose),
        MwLeadOnly = new(@"\b(?<n>(?:an?|half\s+an|\d+|two|three|ten|fifteen|twenty|thirty)\s+(?:hour|day|min(?:ute)?)s?)\s+(?:before|ahead|earlier|in\s+advance)\W*$", Loose),
        MwTo24 = new(@"\bfrom\s+(?<a>\d{1,2})\s+to\s+(?<b>1[3-9]|2[0-3])\b(?![:.]\d|\s*[ap]\.?m)", Loose),
        MwAfterAt = new(@"^(?<m>move\s+.+?\s+to\s+)after\s+(?<h>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m)?)\W*$", Loose),
        MwEveRemind = new(@"^(?<x>.+?)(?:的)?前(?:一天|一晚|一日)(?:的)?(?<h>(?:早上|上午|中午|下午|晚上)?[一二三四五六七八九十两\d]{1,3}点(?:半|一刻|三刻)?)提醒我|^remind\s+me\s+(?:the\s+)?(?:evening|night|day)\s+before\s+(?<x>.+?)\s+at\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?)\W*$", Loose),
        MwDropCard = new(@"^drop\s+the\s+card\s+(?<x>.+?)\W*$|^不要(?<x>.+?)这张卡片", Loose),
        MwNotice = new(@"\b(?:give|want|need|get)\s+(?:me\s+)?(?<n>(?:an?|half\s+an|\d+|two|three|ten|fifteen|twenty|thirty)\s+(?:hour|day|min(?:ute)?)s?)(?:['’]s|s?['’])?\s+(?:of\s+)?(?:notice|warning|heads[\s-]*up)\b", Loose),
        MwKeptAt = new(@"\b(?:keep|leave|stay|stick)\w*\s+(?:it\s+)?(?:(?:on|with|to|at)\s+)?(?<d>(?:next\s+|this\s+)?(?:mon|tue|wed|thu|fri|sat|sun)\w*)\W*$|(?:还是|就)(?<d>(?:下|这)?个?(?:周|星期|礼拜)[一二三四五六日天])(?:吧|好了|算了)?\W*$", Loose),
        MwDeletes = new(@"\b(?:delet\w*|remov\w*|cancel\w*|get\s+rid|take\s+(?:it|that)\s+(?:off|out)|scrap\w*|drop\w*|call\w*\s+off|off)\b|删|没课|没有课|不上课|停课|取消|去掉|拿掉|不要了|不去了|撤掉", Loose),
        MwKeeps = new(@"\b(?:keep|leave)\s+(?:it|that|the\s+\w+|(?:mon|tue|wed|thu|fri|sat|sun)\w*|as\b)|\bstays?\b|还是原来|照旧|不变|别动|不动", Loose),
        MwIgnores = new(@"\b(?:ignore|disregard|forget|scratch)\s+(?:that|it|this|the\s+(?:last|previous))\b|\bnever\s*mind\b|当我没说|不算|别管|别理", Loose),
        MwPlanTime = new(@"\b(?:plan|find|block|set\s+aside|schedule|give)\s+(?:me\s+)?(?:out\s+)?(?:some|a\s+bit\s+of|enough|a\s+few)\s*(?:time|slots?|sessions?|blocks?)\s+(?:to|for)\b|(?:排|安排|留|腾|分)(?:点|些|几段|几个)时间", Loose),
        MwBeside = new(@"\b(?:before|after|beside|with|near|like|than)\b|之前|之后|以前|以后|跟|和|一样", Loose),
        MwGoDo = new("去(?<v>交|还|取|拿|领|办|寄)", RegexOptions.CultureInvariant),
        MwTodayIn = new(@"\btoday\b|今天", Loose),
        MwTodaySaid = new(@"\b(?:today|tonight|now|later|this\s+(?:morning|afternoon|evening))\b|今|等下|待会|一会|马上|现在", Loose),
        MwStatesDay = new(@"^\W*(?:(?:wait|no|oh|ah|actually|sorry|hmm+|other\s+way\s+(?:a)?round)[,.\s]+)*[^,.]{2,40}?\s+(?:is|r|are)\s+(?:on\s+)?(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*\W*$|^(?:等等|不对|哦|啊|诶|反了|搞反了|[，,\s])*[^，,。]{2,12}(?:是|在)(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天](?:的|啊|呀)?\W*$", Loose),
        MwDenies = new(@"\bnot\b|n['’]?t\b|\b(?:bad|no\s+good|no\s+longer|full|busy|clash\w*|instead|out|off|closed?|cancel\w*|can(?:no|')?t)\b|不行|不是|不能|不在|没法|没空|撞|冲突|满了|改", Loose),
        MwPlaceToBe = new(@"\b(?:airport|station|terminal|bus\s+stop|platform)\b|^(?:be|get|arrive|leave|set\s+off|check[\s-]*in|depart\w*)\b|机场|车站|火车站|高铁站|码头|^(?:出发|集合)", Loose);

    /// <summary>A name no thing has, whoever wrote it.</summary>
    private static readonly Regex MwOddName = new(@"->|=>|^(?:about|for|with|at|to|of|before|after|like|from|it|that|this|them|on|in|then|now|today|tonight|noon|and|or|so)\b|\b(?:about|for|with|at|to|of|before|after|like|from|it|that|now|then|and|or)$|^(?:first|second|third|last|other)\s+one\b|\b(?:works?|good|fine|free)\s+for\s+(?:me|her|him|them|us)\b|\b(?:called|rang|texted|emailed|says|said)\b|\brunning\s+late\b|我打算|^打算|从到|差一个|约一个|^没有的话|(?:提早|提前|推迟|改|挪|换|延|移)到?$|^(?:去)?(?:写|做|弄|交|取|拿|搞|吃|买|看|还|送|办)(?:掉|完|好|了)?$", Loose);

    /// <summary>The last text that was written for the student, and in which turn: "and change black box to studio 2" may come two sentences behind it.</summary>
    private (string Text, int Turn)? _textKept;

    /// <summary>What was read, with what the words say beside it.</summary>
    private Meaning MwByWords(Meaning read0, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before) => MwByWordsOf(FbRead(FtRead(read0, said, lines, before), said, lines), said, lines, before);   // FromBefore.cs

    private Meaning MwByWordsOf(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before) => CwPutRight(read, said) is var put9 && !ReferenceEquals(put9, read) ? put9 : MwOfText(read, said, lines, before) ?? MwFollows(read, said, lines, before) ?? read.Kind switch
    {
        // "would you kindly give me an hour's notice of it?", taken for a question about the settings
        MeaningReader.App when MwNotice.Match(said) is { Success: true } notice && before.Count > 0 && lines.Where(l => l.Name.Length > 1 && before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Name).ToList() is [var told] =>
            new Meaning(MeaningReader.Order, told.Name, [$"Remind me {notice.Groups["n"].Value} before {told.Name}."]),
        // "okay for now just the bank one, an hour before", of the reminders, taken for a question about the program
        MeaningReader.App when MwLeadOnly.Match(said) is { Success: true } only9 && lines.Where(l => l.Start is not null && l.Name.Length > 1 && SharedWith(said, l.Name, l.Name.Any(SearchTerms.IsCjk)).Length > (l.Name.Any(SearchTerms.IsCjk) ? 1 : 3)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var its9] =>
            new Meaning(MeaningReader.Order, its9.Name, [$"Remind me {Regex.Replace(Regex.Replace(only9.Groups["n"].Value, @"^half\s+an\s+hour$", "30 minutes", Loose), @"^an?\b", "1", Loose)} before {its9.Name}."]),
        MeaningReader.Chat => MwNoTalk(read, said, lines, before),
        MeaningReader.Ask => MwAsked(read, said, lines, before),
        MeaningReader.Order => MwOrdered(MwDirection(MwTidy(read, said, lines), said), said, lines, before),
        _ => read,
    };

    // "no only the dentist", of two that wait: the other one is dropped, though the sentence names this one
    private static readonly Regex MwOnlyThis = new(@"\b(?:only|just)\b|只(?:要|留|改|动|有)?|就(?:要|改|动)", Loose), MwDrops = new(@"^\s*(?:Drop|Undo|Delete|Cancel|Remove)\b|^(?:取消|不要|撤|丢掉|删)", Loose);
    private static readonly Regex MwShift = new(@"\b(?:\d+|half|an?|one|two|three|four|quarter)\b[^.\n]{0,24}\b(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\s+(?:later|earlier)\b|(?:推迟|延后|推后|往后(?:推|挪|移)?|提前|提早|往前(?:推|挪|移)?)[^，,。\n]{0,6}(?:小时|分钟|刻钟|个钟|钟头|天|周|星期|礼拜)", Loose);

    private static readonly Regex
        MwFirstLast = new(@"^(?:what(?:['’]s|\s+is)|when(?:['’]s|\s+is|\s+does)|what\s+time\s+(?:is|does))\s+(?:the\s+|my\s+)?(?:very\s+)?(?:(?<first>first|earliest)|(?<last>last|latest))\s+(?:(?<c>class|lecture|lesson|tutorial)|thing|event|entry|one|appointment)\s*(?:start|begin)?\s*(?:on\s+|for\s+)?(?<s>today|tonight|tomorrow|(?:(?:next|this)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|this\s+week|next\s+week)\s*\??$"
            + @"|^(?<s>今天|明天|后天|(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]?)的?(?:(?<first>第一|最早的?一?)|(?<last>最后一|最晚的?一?))(?:(?<c>节课?|堂课?|门课)|[个件项](?:安排|事|活动|日程|会)?)(?:是|在)?(?:什么|啥|几点|哪个)?(?:时候|时间)?(?:开始|上课|上)?[？?]?$", Loose),
        MwLighter = new(@"^Which\s+(?:one\s+)?is\s+(?<w>lighter|busier|emptier|freer|fuller|quieter)[,:]?\s+(?<a>.+?)\s+or\s+(?<b>.+?)\s*\??$|^(?<a>.+?)(?:和|跟|与|还是)(?<b>.+?)哪[个天一]*(?:比较|更)?(?<w>空|闲|忙|满|轻松)[？?]?$", Loose),
        MwItFree = new(@"^Is\s+(?<n>.+?)\s+free\s*\??$|^(?<n>.+?)(?:那时候|那会儿|的时候|那个时间)?(?:有空|空着|没事)(?:吗|么|吧)?[？?]?$", Loose),
        MwLesson = new(@"课|班|讲座|实验|\b(?:class|lecture|lesson|tutorial|lab|seminar|workshop)\b|\b[A-Z]{2,4}\d{3}\b", Loose),
        MwNameDay = new(@"^(?<h>What\s+comes\s+(?:after|before)\s+)(?<n>.+?)(?<t>)\s+(?:tonight|today|tomorrow|this\s+(?:morning|afternoon|evening|week)|on\s+\w+day)\s*\?$|^(?<h>)(?:今天|今晚|明天|明晚|后天|(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天])的?(?<n>.+?)(?<t>(?:之后|以后|后面|之前|以前|前面)(?:是|有|还有)(?:什么|啥)(?:安排|事)?[？?]?)$", Loose);

    /// <summary>The days a word speaks of: one day, this week from today on, or next week.</summary>
    private (DateTime From, DateTime To)? MwSpanOf(string words)
    {
        var today = FrameClock().Date;
        var sunday = today.AddDays(((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7);
        if (Regex.IsMatch(words, @"^this\s+week$|^(?:这|本)?个?(?:周|星期|礼拜)$", Loose)) return (today, sunday);
        if (Regex.IsMatch(words, @"^next\s+week$|^下个?(?:周|星期|礼拜)$", Loose)) return (sunday.AddDays(1), sunday.AddDays(7));
        return AkDaysOf(OneSpelling.Of(words)) is [var day] ? (day.Date, day.Date) : null;
    }

    private static readonly Regex
        MwNightSaid = new(@"晚上|今晚|明晚|昨晚|后晚|前晚|当晚|那晚|每晚|晚[间饭餐课]|[一二三四五六日天]晚|夜|傍晚", Loose), MwLaterThan = new(@"晚(?:一|点|些|半|两|二|三|几|\d)", Loose),
        MwEndIn = new(@"^把?(?<n>.+?)的结束时间改(?:到|成|为)(?<l>(?:\d{1,3}|[一二两三四五六七八九十半]{1,4})(?:个半?|来|多)?(?:分钟|小时|钟头|钟|刻钟))(?:之?后|以后)?$", Loose),
        MwAlsoNamed = new(@"^(?<a>把.+?的名字改成.+?)[，,]\s*(?:还有|还加上?|加上|外加|以及|和)(?<b>.+)$", Loose),
        MwDayOne = new(@"(?<d>今天|明天|后天|大后天|今晚|明晚|(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天])(?:的)?那(?:节|堂|个|场|次|条|门)", Loose),
        MwNightBefore = new(@"\bremind\b[^.?!]{0,50}\b(?:night|evening|day|morning)\s+before\b|\b(?:night|evening|day|morning)\s+before\b[^.?!]{0,30}\bremind\b|前一?[晚天日][^，,。]{0,8}(?:提醒|叫|喊)我|(?:提醒|叫|喊)我[^，,。]{0,8}前一?[晚天日]", Loose),
        MwNowOnline = new(@"\b(?:is|are|its|it['’]s|be|now|via|by|on|over)\s+(?:now\s+)?(?:an?\s+|on\s+|over\s+)?(?<w>phone\s+call|phone|video\s+call|zoom|(?:ms\s+)?teams|google\s+meet|online)\b|(?:改|变|换|转)(?:成|到|为)?了?(?<w>线上|网课|电话|腾讯会议|视频)|(?<w>线上)(?:开|上|进行)", Loose),
        MwGone = new(@"\bcancel|\bdelete|\bremove|\bdrop\b|\bscrap|\boff\b|\bnot\s+(?:happening|going)|取消|删|不用|不要|没了|不上|停", Loose);

    /// <summary>Small things of a reading that the program cannot carry out as they were written, or that the student's own words speak against (12-28, from the used packs).</summary>
    private Meaning MwTidy(Meaning read, string said, List<MeaningLine> lines)
    {
        var names = lines.Where(l => l.Name.Length > 1).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        string Tidied(string s)
        {
            var one = s.Trim().TrimEnd('.', '。', ' ');
            var zh = one.Any(SearchTerms.IsCjk);
            // 「大概二十分钟就完事」: 「把…的结束时间改到二十分钟后」
            if (MwEndIn.Match(one) is { Success: true } length) return $"把{length.Groups["n"].Value}改成{length.Groups["l"].Value}。";
            // 「叫上小鱼」: 「把拔草的名字改成拔草，还有小鱼」
            if (MwAlsoNamed.Match(one) is { Success: true } also) return $"{also.Groups["a"].Value}和{also.Groups["b"].Value}。";
            // 「改成晚一班的十点二十那趟」, heard as ten at night: the later one is no word of the night
            if (one.Contains("晚上", StringComparison.Ordinal) && !MwNightSaid.IsMatch(said) && MwLaterThan.IsMatch(said) && !names.Any(n => n.Contains("晚上", StringComparison.Ordinal))) return one.Replace("晚上", string.Empty, StringComparison.Ordinal) + "。";
            // 「明天那节课改线上」: 「明天那节暑期建模课的地点写线上」
            if (zh && MwDayOne.Match(one) is { Success: true } day && names.Any(n => one[(day.Index + day.Length)..].StartsWith(n, StringComparison.OrdinalIgnoreCase))) return one[..day.Index] + day.Groups["d"].Value + "的" + one[(day.Index + day.Length)..] + "。";
            // "remind me about it the night before, 9pm", written as the thing itself on the evening before
            if (MwNightBefore.IsMatch(said) && names.FirstOrDefault(n => one.StartsWith(zh ? "加" + n : "Add " + n, StringComparison.OrdinalIgnoreCase)) is { } what && !what.Contains(zh ? "提醒" : "reminder", StringComparison.OrdinalIgnoreCase) && one[((zh ? 1 : 4) + what.Length)..] is { } rest && (rest.Length == 0 || rest[0] is ' ' or '，' or ',') && !Regex.IsMatch(rest, @"^\s*(?:reminder\b|提醒)", Loose))
                return zh ? $"加{what}提醒{rest}。" : $"Add {what} reminder{rest}.";
            // "feedback is a phone call now", read as "Delete …": it goes on, only not in a room
            if (VerbOf(one, zh) is "delete" && MwNowOnline.Match(said) is { Success: true } way && !MwGone.IsMatch(said) && names.FirstOrDefault(n => one.Contains(n, StringComparison.OrdinalIgnoreCase)) is { } its)
                return zh ? $"{its}的地点写{way.Groups["w"].Value}。" : $"Set the place of {its} to {Regex.Replace(way.Groups["w"].Value.ToLowerInvariant(), "zoom|teams", m => m.Value == "zoom" ? "Zoom" : "Teams", Loose)}.";
            return s;
        }

        var say = read.Say.Select(Tidied).ToList();
        if (say.SequenceEqual(read.Say)) return read;
        NoteMeant("put into the usual form: " + string.Join(" // ", say));
        return read with { Say = say };
    }

    /// <summary>"dentist half an hour earlier", read as "Move Dentist 30 minutes later.", was written the wrong way round (12-27): which way it goes is the student's word.</summary>
    private Meaning MwDirection(Meaning read, string said)
    {
        if (MwEarlier.IsMatch(said) == MwLater.IsMatch(said) || !SaidInFull.LengthsOf(said).Any() && !Regex.IsMatch(said, @"\b(?:days?|weeks?)\b|[天周]|星期|礼拜", Loose)) return read;
        var earlier = MwEarlier.IsMatch(said);
        string Turned(string s) => !MwShift.IsMatch(s) ? s
            : earlier ? Regex.Replace(Regex.Replace(s, @"\blater\b", "earlier", Loose), "推迟|延后|推后|往后(?:推|挪|移)?", "提前", Loose)
            : Regex.Replace(Regex.Replace(s, @"\bearlier\b", "later", Loose), "提前|提早|往前(?:推|挪|移)?", "推迟", Loose);
        var say = read.Say.Select(Turned).ToList();
        if (say.SequenceEqual(read.Say)) return read;
        NoteMeant("the other way round: " + say[0]);
        return read with { Say = say };
    }

    /// <summary>"and change black box to studio 2", 「周四改周五」, 「加上周日五点来排练」, right behind a message that was written: the message is changed, and the calendar stands (12-27, one of them had been written into it).</summary>
    private Meaning? MwOfText(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        if (read.Kind != MeaningReader.Order || said.Length > 160) return null;
        var zh = said.Any(SearchTerms.IsCjk);
        // 「写给义工们 培训改在礼拜四晚上七点半」
        if (zh && MwWriteTo.Match(said) is { Success: true } to)
        {
            NoteMeant("a message to somebody, and no order");
            return new Meaning(MeaningReader.Text, string.Empty, [$"写条消息给{to.Groups["w"].Value.Trim()}：{to.Groups["m"].Value.Trim()}"]);
        }

        // "Write a message to the club: …" is no order for the calendar, whatever it was called
        if (read.Say is [{ } writes] && MwWrites.IsMatch(writes.Trim()))
        {
            NoteMeant("a text to be written, and no order");
            return new Meaning(MeaningReader.Text, string.Empty, [writes.Trim()]);
        }

        if ((_wrote ?? _textBefore ?? (_textKept is var (kept9, keptAt9) && _turnNo - keptAt9 <= 2 ? kept9 : null)) is not { Length: > 0 } text) return null;
        var held = text + "\n" + string.Join("\n", before.TakeLast(3).Select(b => b.Said));
        var swapped = (zh ? MwSwapZh : MwSwapEn).Match(said) is { Success: true } swap ? swap.Groups["x"].Value.Trim() : string.Empty;
        var inIt = swapped.Length > 1 && held.Contains(swapped, StringComparison.OrdinalIgnoreCase) && !lines.Any(l => l.Name.Length > 1 && (l.Name.Contains(swapped, StringComparison.OrdinalIgnoreCase) || swapped.Contains(l.Name, StringComparison.OrdinalIgnoreCase)));
        if (!inIt && !(zh ? MwAddToZh : MwAddToEn).IsMatch(said) && !MwInText.IsMatch(said)) return null;
        NoteMeant("of the message that was just written, and not of the calendar");
        _wrote ??= _textBefore ?? text;
        return new Meaning(MeaningReader.Text, string.Empty, [zh ? $"改一下刚才那段话：{said}" : $"Change the last message: {said}"]);
    }

    /// <summary>"and we pack up straight after, thirty minutes", "gonna get chips straight after with the girls, an hour tops", taken for talk or for a change of the thing before it: it is something new that
    /// begins where the other one ends, and it is as long as was said (12-27).</summary>
    private Meaning? MwFollows(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        if (said.Length > 120 || said.Contains('?') || said.Contains('？') || CurrentFrame is { Waiting: not "none" } || !(read.Kind == MeaningReader.Chat || read.Kind == MeaningReader.Order && read.Say.Count == 1 && VerbOf(read.Say[0].Trim().TrimEnd('.', '。'), read.Say[0].Any(SearchTerms.IsCjk)) is "move" or "")) return null;
        var zh = said.Any(SearchTerms.IsCjk);
        var m = zh ? MwBehindZh.Match(said) : MwBehindEn.Match(said) is { Success: true } straight ? straight : MwBesideEn.Match(said);
        if (!m.Success) return null;
        var what = (m.Groups["w"].Value + m.Groups["more"].Value).Trim();
        if (what.Length < 2 || !zh && MwNoDeed.IsMatch(what)) return null;
        var known = NtLines(lines);
        var x = m.Groups["x"].Value;
        var leant = known.Where(l => l.Name.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (leant.Count == 0 && before.Count > 0) leant = [.. known.Where(l => l.Name.Length > 1 && before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase))];
        // "gonna get chips straight after", two sentences after the shift was spoken of
        if (leant.Count == 0 && before.Count > 1) leant = [.. known.Where(l => l.Name.Length > 1 && before[^2].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase))];
        var fits = zh && x.Trim().Length > 0 ? NtNamed(x, m.Value, known) : leant;
        if (fits.Count == 0 && leant.DistinctBy(l => l.Name.ToLowerInvariant()).Count() == 1) fits = leant;   // 「撤了之后直接去超市」, of the stall
        if (Regex.IsMatch(said, "前一(?:天|晚)", RegexOptions.CultureInvariant)) fits = leant.Select(l => l.Day!.Value.Date.AddDays(-1)).Distinct().ToList() is [var eve] ? [.. known.Where(l => l.Day!.Value.Date == eve && NtNamed(x, m.Value, [l]).Count == 1)] : [];
        if (fits.Count > 1 && AkDaysOf(OneSpelling.Of(said)) is [var onIt]) fits = [.. fits.Where(l => l.Day!.Value.Date == onIt.Date)];
        if (fits.DistinctBy(l => (l.Name.ToLowerInvariant(), l.Day, l.Start)).ToList() is not [{ Start: { } start, Day: { } day } anchor]) return null;
        var ahead = m.Groups["o"].Value.StartsWith("before", StringComparison.OrdinalIgnoreCase);
        TimeOnly from, to;
        if (m.Groups["till"] is { Success: true } till)
        {
            if (anchor.End is not { } ends || IntentFrame.AllTimes(till.Value) is not [{ AmPmUnclear: false } stops] || !TimeOnly.TryParse(stops.Start, CultureInfo.InvariantCulture, out var stop) || stop <= ends) return null;
            (from, to) = (ends, stop);
        }
        else
        {
            if (SaidInFull.LengthsOf(m.Groups["len"].Value).Distinct().ToList() is not [var minutes] || minutes is < 5 or > 600) return null;
            if (ahead)
            {
                if (start.ToTimeSpan().TotalMinutes < minutes) return null;
                (from, to) = (start.AddMinutes(-minutes), start);
            }
            else
            {
                if (anchor.End is not { } ends || ends.ToTimeSpan().TotalMinutes + minutes >= 24 * 60) return null;
                (from, to) = (ends, ends.AddMinutes(minutes));
            }
        }

        foreach (var t in new[] { from, to }) _workedHours.Add(t.ToString("HH:mm", CultureInfo.InvariantCulture));
        _countedDays.Add(day.Date);
        var plain = zh ? $"加{what}，{DayText(day.Date, false)}{NtClock(from, true)}到{NtClock(to, true)}。" : $"Add {what} on {DayText(day.Date, true)} from {NtClock(from, false)} to {NtClock(to, false)}.";
        NoteMeant("something new beside it: " + plain);
        return new Meaning(MeaningReader.Order, anchor.Name, [plain]);
    }

    /// <summary>Two sentences that sound like talk and are none: the card that waits is not wanted after all, and what was just changed had not changed.</summary>
    private Meaning MwNoTalk(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        if (said.Length > 60 || CurrentFrame is { Waiting: not "none" }) return read;
        var zh = said.Any(SearchTerms.IsCjk);
        // "i pay already", of the task that is spoken of: it is ticked off once they confirm it
        // (not "the sheet is 12 questions and ive done 9": a part of it is done)
        if (said.Length <= 40 && !said.Any(char.IsAsciiDigit) && MwIsDone.IsMatch(said) && !MwNotYet.IsMatch(said) && !MwPartDone.IsMatch(said) && !said.Contains('?') && !said.Contains('？') && lines.Where(l => l.Name.Length > 1 && l.Name.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ } task9] && MeantTaskLine(task9))
        {
            NoteMeant("it is done, by these words: " + task9.Name);
            return new Meaning(MeaningReader.Order, task9.Name, [zh ? $"{task9.Name}做完了。" : $"Mark {task9.Name} as done."]);
        }

        // "hmm actually dont im wrecked", right behind what was written or put down
        if (MwDont.IsMatch(said))
        {
            if (_lastAtOnce is { } done4 && _turnNo - done4.Turn == 1) _asItWas = _turnNo;
            if (_lastAtOnce is { } done5 && _turnNo - done5.Turn == 1) return new Meaning(MeaningReader.Order, done5.Title, ["Undo the last change."]);
            if (_madeAll.Where(m => _turnNo - m.Turn == 1 && Gate.Get(m.Id) is { Status: Contracts.ProposalStatus.Pending }).DistinctBy(m => m.Id).ToList() is [var card5] && BareName(card5.Title) is { Length: > 1 } off5) return new Meaning(MeaningReader.Order, off5, [$"Drop the card {off5}."]);
        }

        // "ok he choose tue, same hour": of the thing that was spoken of just before
        if (before.Count > 0 && MwSameHour.IsMatch(said) && !said.Contains('?') && !said.Contains('？') && WoAnyDay.Matches(said) is [{ } onDay] && AkDaysOf(OneSpelling.Of(said)).Count == 1
            && lines.Where(l => l.Name.Length > 1 && (read.Lean.Trim().Length > 1 ? l.Name.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase) : before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var ofIt])
        {
            var goes = onDay.Value.Trim();
            // "thurs or next tue, he not sure yet", and then "he choose tue"
            if (!zh && !goes.Contains("next", StringComparison.OrdinalIgnoreCase) && goes.Length >= 3 && Regex.IsMatch(before[^1].Said, @"\bnext\s+" + Regex.Escape(goes[..3]), Loose)) 
            {
                var nextOne = AkDaysOf(OneSpelling.Of("next " + goes));
                if (nextOne.Count != 1) return read;
                goes = DayText(nextOne[0], true);
                _countedDays.Add(nextOne[0].Date);
            }

            var plain = zh ? $"把{ofIt.Name}改到{goes}。" : $"Move {ofIt.Name} to {goes}.";
            NoteMeant("the same hour on that day: " + plain);
            return new Meaning(MeaningReader.Order, ofIt.Name, [plain]);
        }

        if ((zh ? MwNotAnyMoreZh : MwNotAnyMoreEn).Match(said) is { Success: true } no && _madeAll.Where(m => _turnNo - m.Turn <= 3 && Gate.Get(m.Id) is { Status: Contracts.ProposalStatus.Pending }).DistinctBy(m => m.Id).ToList() is [var only] && BareName(only.Title) is { Length: > 1 } name
            && (!zh || no.Groups["v"].Value is "去" or "来" or "要" or "弄" or "搞" or "约" || name.Contains(no.Groups["v"].Value, StringComparison.Ordinal)))
        {
            NoteMeant("the card that waits is not wanted after all: " + name);
            return new Meaning(MeaningReader.Order, name, [zh ? $"不要{name}这张卡片了。" : $"Drop the card {name}."]);
        }

        if (_lastAtOnce is { } last && _turnNo - last.Turn is >= 1 and <= 2 && (zh ? MwNotChangedZh : MwNotChangedEn).IsMatch(said) && !TbOneSide.IsMatch(said) && !MwOnePartZh.IsMatch(said))
        {
            NoteMeant("it had not changed: what was written is taken back, " + last.Title);
            return new Meaning(MeaningReader.Order, last.Title, [zh ? "撤销刚才的改动。" : "Undo the last change."]);
        }

        return read;
    }

    // "whats it worth again": it is what was spoken of, and the reading has its name (12-28)
    private static readonly Regex MwOnlyIt = new(@"^(?:it|that|this|they|them|those|these|he|she|each|one|all|both)\b|^(?:它|他|她|那|这|各|分别|一共|总共)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MwShareOf = new(@"^How\s+much\s+(?:is|are)\s+(?:the\s+)?(?<x>.{2,50}?)\s+worth\W*$|^(?<x>.{2,30}?)(?:一共|总共)?占(?:了)?(?:多少|几)(?:分)?[？?]?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        MwShareTyped = new(@"\bwhat(?:['’]?s|\s+is|\s+are)?\s+(?:the\s+)?(?<x>[a-z][a-z -]{1,30}?)\s+worth\b|\bhow\s+much\s+(?:is|are|does)\s+(?:the\s+)?(?<x>[a-z][a-z -]{1,30}?)\s+(?:worth|count)\b|(?:那|这|那个|这个)?(?<x>[\u4e00-\u9fff]{2,8}?)(?:一共|总共)?占(?:了)?(?:多少|几)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly (string Zh, string En, Regex Of)[] MwPartsSaid =
    [
        ("期中考试", "mid-term test", new(@"期中(?:考试|考|测验|测试)?|\bmid-?\s?terms?(?:\s+(?:test|exam)s?)?\b", Loose)),
        ("期末考试", "final exam", new(@"期末(?:考试|考)?(?!作业|项目|报告|论文)|\bfinals?\b(?!\s+(?:project|assignment|report|essay|week))(?:\s+exam)?", Loose)),
        ("小测", "quizzes", new(@"小测验?|\bquiz(?:zes)?\b(?:\s*\d)?", Loose)),
        ("作业", "assignment", new(@"作业|\bassignments?\b", Loose)),
        ("项目", "project", new(@"项目|\bprojects?\b", Loose)),
        ("展示", "presentation", new(@"展示|\bpresentations?\b", Loose)),
    ];

    private Meaning MwAsked(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        if (read.Say is not [{ } one]) return read;
        // 「期中加期末一共多少」, heard as the quizzes and the final: the parts that were typed are the ones asked about (2B, 12-28)
        if (NwReader && read.Kind == MeaningReader.Ask)
        {
            var cn9 = one.Any(SearchTerms.IsCjk);
            var (typedOf, heardOf) = (MwPartsSaid.Where(k => k.Of.IsMatch(said)).ToList(), MwPartsSaid.Where(k => k.Of.IsMatch(one)).ToList());
            if (typedOf.Except(heardOf).ToList() is [var gone9] && heardOf.Except(typedOf).ToList() is [var odd9] && !lines.Any(l => odd9.Of.IsMatch(l.Name) && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))
            {
                var put9 = odd9.Of.Replace(one, cn9 ? gone9.Zh : gone9.En, 1);
                NoteMeant("the part that was typed: " + put9);
                return read with { Say = [put9] };
            }
        }

        // "and whats the audit worth", read as what "Audit data" is worth, a task of the calendar: what counts so much is a part of a course, and is called as it was typed (12-28)
        if (MwShareOf.Match(one.Trim()) is { Success: true } share && lines.Any(l => l.Name.Equals(share.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) && !said.Contains(share.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)
            && MwShareTyped.Match(said) is { Success: true } typed9 && !MwOnlyIt.IsMatch(typed9.Groups["x"].Value.Trim()))
        {
            var plain = one.Any(SearchTerms.IsCjk) ? $"{typed9.Groups["x"].Value.Trim()}占多少？" : $"How much is the {typed9.Groups["x"].Value.Trim()} worth?";
            NoteMeant("a part of a course, and no thing of the calendar: " + plain);
            return read with { Lean = string.Empty, Say = [plain] };
        }

        // "Am I free on Wednesday from 2 to 6 at the bank?": where it is changes nothing about whether there is time
        if (one.StartsWith("Am I free", StringComparison.OrdinalIgnoreCase) && MwAtPlace.IsMatch(one))
        {
            one = MwAtPlace.Replace(one, string.Empty);
            read = read with { Say = [one] };
        }

        // "thesis talk is today yes? they change room, now 3.14", of which only the question was heard: the answer to the order says the day and the hour as well (12-27)
        if (MwRoomNow.Match(said) is { Success: true } room && room.Groups["p"].Value.Trim() is { Length: > 0 } newRoom && !Regex.IsMatch(newRoom, @"^\d{1,2}(?::\d{2})?\s*(?:am|pm)$|点$", Loose) && lines.Where(l => l.Start is not null && l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var inRoom])
        {
            var plain = said.Any(SearchTerms.IsCjk) ? $"把{inRoom.Name}的地点改成{newRoom}。" : $"Set the place of {inRoom.Name} to {newRoom}.";
            NoteMeant("they changed the room: " + plain);
            return new Meaning(MeaningReader.Order, inRoom.Name, [plain]);
        }

        // "which one is lighter", of two days that were listed, read as "Which is lighter, Dentist or Group meeting?": a day is light or full, and no entry (12-28)
        if (MwLighter.Match(one.Trim()) is { Success: true } light && lines.FirstOrDefault(l => l.Day is not null && l.Name.Equals(light.Groups["a"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { Day: { } dayA } && lines.FirstOrDefault(l => l.Day is not null && l.Name.Equals(light.Groups["b"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { Day: { } dayB } && dayA.Date != dayB.Date)
        {
            var plain = one.Any(SearchTerms.IsCjk) ? $"{DayText(dayA, false)}和{DayText(dayB, false)}哪天更{light.Groups["w"].Value}？" : $"Which is {light.Groups["w"].Value.ToLowerInvariant()}, {DayText(dayA, true)} or {DayText(dayB, true)}?";
            NoteMeant("the days are compared: " + plain);
            return read with { Say = [plain] };
        }

        // "thats free right", behind a new thing, read as "Is Eye test free?"
        if (MwItFree.Match(one.Trim()) is { Success: true } free && lines.FirstOrDefault(l => l.Start is not null && l.Name.Equals(free.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } itsTime)
        {
            var plain = one.Any(SearchTerms.IsCjk) ? $"{itsTime.Name}跟别的有冲突吗？" : $"Does {itsTime.Name} clash with anything?";
            NoteMeant("whether its time is free: " + plain);
            return read with { Lean = itsTime.Name, Say = [plain] };
        }

        // 「明天第一节是几点」, "the last thing this week is what": which one that is, the program looks up (12-28)
        if (MwFirstLast.Match(one.Trim()) is { Success: true } ends9 && MwSpanOf(ends9.Groups["s"].Value) is var (from9, to9))
        {
            var now9 = FrameClock();
            var all9 = lines.Where(l => l.Start is not null && !l.Card && l.Day is not null).ToList();
            var there = all9.Where(l => l.Day!.Value.Date >= from9 && l.Day.Value.Date <= to9 && (l.Day.Value.Date > now9.Date || l.Start > TimeOnly.FromDateTime(now9))).OrderBy(l => l.Day).ThenBy(l => l.Start).ToList();
            if (ends9.Groups["c"].Success && there.Where(l => MwLesson.IsMatch(l.Name)).ToList() is { Count: > 0 } lessons) there = lessons;
            if (there.Count > 0 && (all9.Count < 10 || all9.Max(l => l.Day) > to9) && (ends9.Groups["last"].Success ? there[^1] : there[0]) is var it9 && lines.Count(l => l.Name.Equals(it9.Name, StringComparison.OrdinalIgnoreCase)) == 1)
            {
                var plain = one.Any(SearchTerms.IsCjk) ? $"{it9.Name}是什么时候？" : $"When is {it9.Name}?";
                NoteMeant("the first or the last one, looked up: " + plain);
                return read with { Lean = it9.Name, Say = [plain] };
            }
        }

        // "What comes after Sign language class tonight?": the day belongs to no name
        if (MwNameDay.Match(one.Trim()) is { Success: true } withDay && lines.Where(l => l.Name.Equals(withDay.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ } its7])
        {
            var plain = withDay.Groups["h"].Value + its7.Name + withDay.Groups["t"].Value + (one.Any(SearchTerms.IsCjk) ? string.Empty : "?");
            NoteMeant("the day is no part of the name: " + plain);
            return read with { Lean = its7.Name, Say = [plain] };
        }

        // "What is the last task this week?": all of it, in the order of the days, ends with that one
        if (MwLastOf.Match(one.Trim()) is { Success: true } lastOf)
        {
            var plain = one.Any(SearchTerms.IsCjk) ? $"{lastOf.Groups["s"].Value}有什么安排？" : $"What is on {lastOf.Groups["s"].Value}?";
            NoteMeant("the last one stands at the end of the list: " + plain);
            return read with { Say = [plain] };
        }

        // "phew, and the week after that?", behind a question about this week
        if (MwWeekAfter.IsMatch(one.Trim()) && before.Count > 0)
        {
            var spoken = string.Join("\n", before.TakeLast(2).Select(b => b.Said));
            var next = Regex.IsMatch(spoken, @"\bnext\s+week\b", Loose);
            if (next || Regex.IsMatch(spoken, @"\bweek\b", Loose))
            {
                NoteMeant("the week after " + (next ? "next week" : "this one"));
                return read with { Say = [next ? "What is on the week after next?" : "What is on next week?"] };
            }
        }

        // "ABC221 期末考试之前几天有空？": from now on to that day
        if (MwFreeBefore.Match(one.Trim()) is { Success: true } until)
        {
            var upTo = until.Groups["x"].Value.Trim();
            var plain = one.Any(SearchTerms.IsCjk) ? $"从今天到{upTo}哪几天有空？" : $"Which days are free between today and {upTo}?";
            NoteMeant("the free days up to it: " + plain);
            return read with { Say = [plain] };
        }

        // 「理发店讲明天十点 full 了」, and then 「十一点有撞吗」: of that day at eleven, and of no thing by the name of what the barber says (12-27)
        if (QdClashAny.IsMatch(one) && said.Length <= 24 && before.Count > 0 && said.Any(SearchTerms.IsCjk) && TbClockZh.Match(said) is { Success: true } atHour && AkDaysOf(OneSpelling.Of(said)).Count == 0 && AkDaysOf(OneSpelling.Of(before[^1].Said)) is [var thatDay]
            && !lines.Any(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))
        {
            var plain = $"{DayText(thatDay, false)}{atHour.Groups["t"].Value}有空吗？";
            _countedDays.Add(thatDay.Date);
            NoteMeant("of that day, at the hour that is said: " + plain);
            return read with { Say = [plain] };
        }

        // "am i double booked anywhere", read as "Does Dentist clash with anything?"
        if (QdClashAny.IsMatch(one) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && MwAnywhere.IsMatch(said) && !MwPointsAt.IsMatch(said) && !lines.Any(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && (SaidIn(said, l.Name) || l.Name.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase))))
        {
            NoteMeant("no thing was named: whether anything clashes");
            return read with { Say = [one.Any(SearchTerms.IsCjk) ? "我的安排有没有撞的？" : "Am I double booked?"] };
        }

        return read;
    }

    private Meaning MwOrdered(Meaning read, string said, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        if (read.Say.Count is 0 or > 3) return read;
        if (said.Length <= 40 && MwWhenever.IsMatch(said) && !said.Any(char.IsAsciiDigit) && !HourSaid.IsMatch(said) && !SaysDay(said)) return new Meaning(MeaningReader.Chat, read.Lean, []);   // "ends whenever"
        if (MwNoStudy.IsMatch(said) && read.Say is [{ } plans] && plans.StartsWith("Make a study plan", StringComparison.OrdinalIgnoreCase)) return new Meaning(MeaningReader.Chat, string.Empty, []);   // "k. nap plan needed"
        var say = read.Say.Select(s => s.Trim()).ToList();
        // "push it to thursday, no friday, ugh no keep it wednesday", and then "but make it start at one": the Thursday was taken back (12-27)
        if (say.Count > 1 && before.Count > 0 && MwKeptAt.Match(before[^1].Said) is { Success: true } keptAt && AkDaysOf(OneSpelling.Of(keptAt.Groups["d"].Value)) is [var stays4])
        {
            var saidNow = AkDaysOf(OneSpelling.Of(said));
            foreach (var x in say.ToList())
            {
                var line4 = lines.FirstOrDefault(l => l.Day is not null && l.Name.Length > 1 && x.Contains(l.Name, StringComparison.OrdinalIgnoreCase));
                if (line4 is null || say.Count < 2 || !say.Any(y => y != x && y.Contains(line4.Name, StringComparison.OrdinalIgnoreCase))) continue;
                var rest4 = x.Replace(line4.Name, " ", StringComparison.OrdinalIgnoreCase);
                if (VerbOf(x.TrimEnd('.', '。', ' '), x.Any(SearchTerms.IsCjk)) != "move" || NtHasHour(rest4, FrameClock().Date) || AkDaysOf(rest4) is not [var d4] || d4 == stays4 || saidNow.Contains(d4)) continue;
                say.Remove(x);
                NoteMeant("that day was taken back: left out " + x);
            }
        }

        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i].TrimEnd('.', '。', ' ');
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, @"^(?:add|move|make|set|mark|drop|delete)\b", Loose);
            var verb = VerbOf(one, zh);
            var its = lines.Where(l => l.Day is not null && l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList();
            var bare = its.Aggregate(one, (x, l) => x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase));
            // 「图书角那个短的往后推一个点儿」, "the later one goes to 5": of two things that share a word the program knows which is the shorter, and which the later one (12-27)
            if (say.Count == 1 && its is [{ Start: not null, Day: not null } heard8] && MwOneOfThem.Match(said) is { Success: true } which8)
            {
                var kin8 = lines.Where(l => l.Start is not null && l.Day is not null && l.Name.Length > 1 && (l.Name.Equals(heard8.Name, StringComparison.OrdinalIgnoreCase) || SharedWith(said, l.Name, zh).Length > (zh ? 1 : 3) || SharedWith(heard8.Name, l.Name, zh).Length > (zh ? 1 : 3))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList();
                int Long8(MeaningLine l) => l.End is { } until8 ? (int)(until8.ToTimeSpan() - l.Start!.Value.ToTimeSpan()).TotalMinutes : 0;
                var word8 = which8.Groups["w"].Value.ToLowerInvariant().Replace("earli", "early", StringComparison.Ordinal);
                var by8 = word8 is "短" or "short" or "长" or "long" ? kin8.Where(l => Long8(l) > 0).OrderBy(Long8).ToList() : [.. kin8.OrderBy(l => l.Day).ThenBy(l => l.Start)];
                if (kin8.Count > 1 && by8.Count == kin8.Count && (word8 is "短" or "short" or "早" or "early" ? by8[0] : by8[^1]) is var picked8 && !picked8.Name.Equals(heard8.Name, StringComparison.OrdinalIgnoreCase)
                    && !(word8 is "短" or "short" or "长" or "long" && Long8(by8[0]) == Long8(by8[^1])))
                {
                    say[i] = one.Replace(heard8.Name, picked8.Name, StringComparison.OrdinalIgnoreCase) + (zh ? "。" : ".");
                    one = say[i].TrimEnd('.', '。');
                    its = [picked8];
                    bare = one.Replace(picked8.Name, " ", StringComparison.OrdinalIgnoreCase);
                    NoteMeant("the one that is meant by that word: " + say[i]);
                }
            }

            // "actually the email says ignore that", "no forget it keep friday", read as a deletion: what was changed is taken back, and nothing goes (12-27)
            if (say.Count == 1 && verb is "delete" or "drop" && its is [{ Card: false, TaskCard: false }] && !MwDeletes.IsMatch(said)
                && (MwKeeps.IsMatch(said) || MwIgnores.IsMatch(said))
                && (_lastAtOnce is { } done9 && _turnNo - done9.Turn <= 2 && done9.Title.Contains(its[0].Name, StringComparison.OrdinalIgnoreCase) || TbWaiting(2).Its.Any(w => w.Title.Contains(its[0].Name, StringComparison.OrdinalIgnoreCase))))
            {
                say[i] = zh ? "撤销刚才的改动。" : "Undo the last change.";
                NoteMeant("nothing is to be deleted: " + say[i]);
                continue;
            }

            // 「八点半那场有 就那场」, of the film whose card was just ignored: it is put down again, at that hour (12-27)
            if (verb == "move" && its.Count == 0 && (zh ? MwMoveToZh : MwMoveTo).Match(one) is { Success: true } again && _madeAll.LastOrDefault(x => _turnNo - x.Turn <= 8 && BareName(x.Title).Equals(again.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && Gate.Get(x.Id) is { Status: Contracts.ProposalStatus.Rejected }) is { Id.Length: > 0 } gone)
            {
                var when = again.Groups["w"].Value.Trim();
                if (!TbHalfThere.IsMatch(when) && NtHasHour(zh ? when : "at " + when, FrameClock().Date) && TimeOnly.TryParse(Field(Gate.Get(gone.Id)!.Payload, "start") ?? string.Empty, CultureInfo.InvariantCulture, out var was9) && BareHourIn(when) is not null)
                    when = zh ? Regex.Replace(when, @"(?=[一二三四五六七八九十\d]{1,3}[点:：])", was9.Hour < 12 ? "上午" : was9.Hour < 18 ? "下午" : "晚上", RegexOptions.None, TimeSpan.FromSeconds(1)) : when + (was9.Hour < 12 ? " am" : " pm");
                // "saturday same time instead": the hours the card had (12-28)
                if (AkDaysOf(when).Count > 0 && BareHourIn(when) is null && !NtHasHour(when, FrameClock().Date) && !TbHalfThere.IsMatch(said) && Gate.Get(gone.Id)!.Payload is { } payload9 && TimeOnly.TryParse(Field(payload9, "start") ?? string.Empty, CultureInfo.InvariantCulture, out var from9))
                {
                    var till9 = !EndGuessed(payload9) && TimeOnly.TryParse(Field(payload9, "end") ?? string.Empty, CultureInfo.InvariantCulture, out var e9) ? e9 : (TimeOnly?)null;
                    when = Regex.Replace(when, @"[,，\s]*(?:(?:at\s+)?the\s+)?same\s+(?:time|hours?)\W*$|[,，\s]*(?:同一?|一样的?)(?:时间|点|时候)\W*$", string.Empty, Loose) + (zh ? NtClock(from9, true) + (till9 is { } z9 ? "到" + NtClock(z9, true) : string.Empty) : till9 is { } q9 ? $" from {NtClock(from9, false)} to {NtClock(q9, false)}" : $" at {NtClock(from9, false)}");
                    _workedHours.Add(from9.ToString("HH:mm", CultureInfo.InvariantCulture));
                    if (till9 is { } k9) _workedHours.Add(k9.ToString("HH:mm", CultureInfo.InvariantCulture));
                }

                var onDay = AkDaysOf(when).Count > 0 ? string.Empty : DayText(gone.Day.ToDateTime(TimeOnly.MinValue), !zh);
                say[i] = zh ? $"加{again.Groups["n"].Value.Trim()}，{onDay}{when}。" : $"Add {again.Groups["n"].Value.Trim()} {(onDay.Length > 0 ? $"on {onDay} at {when}" : "on " + when)}.";
                if (onDay.Length > 0) _countedDays.Add(gone.Day.ToDateTime(TimeOnly.MinValue));
                NoteMeant("its card was ignored: put down again, " + say[i]);
                continue;
            }

            // "plan my day", read as "Make a plan for today" (12-28)
            if (FdPlainPlan.Match(bare) is { Success: true } day9 && FdDays(day9.Groups["d"].Value.Trim()))
            {
                say[i] = zh ? "排个学习计划。" : "Make a study plan for the week.";
                NoteMeant("a plan for some days is the study plan: " + say[i]);
                continue;
            }

            // "plan me some time to do them, i wont otherwise", read as one entry without an hour (12-27)
            if (say.Count == 1 && verb == "add" && MwPlanTime.IsMatch(said) && !NtHasHour(bare, FrameClock().Date) && !HourSaid.IsMatch(said) && its is [{ } planned] && MeantTaskLine(planned))
            {
                say[i] = zh ? $"给{planned.Name}排个学习计划。" : $"Make a study plan for {planned.Name}.";
                NoteMeant("time for it is a plan: " + say[i]);
                continue;
            }

            // "from 11 to 14", of a cooking: the clock of twenty-four hours
            if (!zh && MwTo24.IsMatch(one))
            {
                say[i] = MwTo24.Replace(one, m => $"from {m.Groups["a"].Value.PadLeft(2, '0')}:00 to {m.Groups["b"].Value}:00") + ".";
                one = say[i].TrimEnd('.');
                foreach (Match m in MwTo24.Matches(read.Say[Math.Min(i, read.Say.Count - 1)])) foreach (var g in new[] { "a", "b" }) if (int.TryParse(m.Groups[g].Value, CultureInfo.InvariantCulture, out var h24)) _workedHours.Add($"{h24:00}:00");
                NoteMeant("on the clock of 24 hours: " + say[i]);
            }

            // "Move Coach check-in to after 2", of "after lunch at two"
            if (!zh && MwAfterAt.Match(one) is { Success: true } afterAt && BareHourIn(said) is not null && !Regex.IsMatch(said, @"\bafter\s+(?:\d|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|noon)\b", Loose))
            {
                say[i] = $"{afterAt.Groups["m"].Value}{afterAt.Groups["h"].Value}.";
                NoteMeant("at that hour, and not after it: " + say[i]);
                continue;
            }

            // "no only bbq": the card of what had been written at once is no card any more; what was written is taken back (12-27)
            if (say.Count == 1 && MwDropCard.Match(one) is { Success: true } dropped8 && _withLast.Where(w => BareName(w.Title).Equals(dropped8.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [_] && _lastAtOnce is { } last8 && _turnNo - last8.Turn <= 2 && !_madeAll.Any(m => BareName(m.Title).Equals(dropped8.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && Gate.Get(m.Id) is { Status: Contracts.ProposalStatus.Pending }))
            {
                _onlyBack = (dropped8.Groups["x"].Value.Trim(), _turnNo);
                say[i] = zh ? "撤销刚才的改动。" : "Undo the last change.";
                NoteMeant("it was written and is no card: only that one is taken back, " + dropped8.Groups["x"].Value.Trim());
                continue;
            }

            // 「办健康证前一天晚上八点提醒我」: a card of its own on the evening before
            if (say.Count == 1 && MwEveRemind.Match(one) is { Success: true } eveOf && lines.Where(l => l.Day is not null && l.Name.Equals(eveOf.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var ofDay9])
            {
                say[i] = zh ? $"加{eveOf.Groups["x"].Value.Trim()}提醒，{DayText(ofDay9.AddDays(-1), false)}{eveOf.Groups["h"].Value}。" : $"Add {eveOf.Groups["x"].Value.Trim()} reminder on {DayText(ofDay9.AddDays(-1), true)} at {eveOf.Groups["h"].Value.Trim()}.";
                _countedDays.Add(ofDay9.AddDays(-1));
                NoteMeant("a card of its own the evening before: " + say[i]);
                continue;
            }

            // 「往后推一个点儿」 is an hour
            if (zh && MwAnHourOff.Match(said) is { Success: true } hourOff && Regex.Match(one, "(?:推迟|提前|延后)(?:一点|一些|一会儿?)$", RegexOptions.CultureInvariant) is { Success: true } bit)
            {
                say[i] = one.Remove(bit.Index) + (MwEarlier.IsMatch(said) ? "提前" : "推迟") + (hourOff.Groups["n"].Value == "半" ? "半个小时。" : hourOff.Groups["n"].Value + "个小时。");
                NoteMeant("that is an hour: " + say[i]);
                continue;
            }

            // 「儿科那边说我八点半到就行」, 「三点十分到」, heard as the end: one arrives when it begins (12-27)
            if (MwEndOf.Match(one) is { Success: true } endOf && MwArrives.IsMatch(said) && !MwEnds.IsMatch(said) && !EvRide.IsMatch(endOf.Groups["n"].Value.Trim()))   // a journey is over when one gets there (12-28)
            {
                say[i] = zh ? $"把{endOf.Groups["n"].Value.Trim()}改到{endOf.Groups["h"].Value.Trim()}。" : $"Move {endOf.Groups["n"].Value.Trim()} to {endOf.Groups["h"].Value.Trim()}.";
                NoteMeant("one arrives at the beginning: " + say[i]);
                continue;
            }

            // 「到的时间也往后挪一样多」, "and the end by the same amount", behind a change of the start: the program does the sum (12-27)
            if (MwSameMuch.IsMatch(said) && _lastAtOnce is { } moved3 && _turnNo - moved3.Turn is >= 1 and <= 2 && SaidInFull.Minutes(moved3.Was) is [var s3, var e3, ..] && SaidInFull.Minutes(moved3.Now) is [var s4, ..] && s4 != s3 && e3 + s4 - s3 is > 0 and < 24 * 60 and var e4 && BareName(moved3.Title) is { Length: > 1 } name3)
            {
                var stop3 = new TimeOnly(e4 / 60, e4 % 60);
                _workedHours.Add(stop3.ToString("HH:mm", CultureInfo.InvariantCulture));
                say[i] = zh ? $"把{name3}的结束时间改到{NtClock(stop3, true)}。" : $"Make {name3} end at {NtClock(stop3, false)}.";
                NoteMeant("the end by the same amount: " + say[i]);
                continue;
            }

            // "add a thing the evening before", counted wrongly by a small model: the program counts it (12-27)
            if (verb is "add" or "task" && MwEveOf.IsMatch(said) && AkDaysOf(bare) is [var eve4] && lines.Where(l => l.Day is not null && l.Name.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var of4] && eve4.Date != of4.AddDays(-1)
                && AkDaysOf(OneSpelling.Of(said)).Count == 0)
            {
                say[i] = NtPutDay(one, of4.AddDays(-1));
                _countedDays.Add(of4.AddDays(-1));
                NoteMeant("the day before it: " + say[i]);
            }

            // 「合唱指挥说汇演那天五点就要到场化妆」, read as a new beginning of the show: it is something else on that day (12-27)
            if (zh && say.Count == 1 && verb == "move" && its is [{ Day: { } showDay, Start: { } showStart } show] && MwThatDayThen.Match(said) is { Success: true } thenW && !Regex.IsMatch(thenW.Groups["w"].Value, "开始|结束|改|推|提前", RegexOptions.CultureInvariant) && SaidClock(thenW.Groups["h"].Value) is var (h6, m6))
            {
                var half6 = TbHalfThere.IsMatch(thenW.Groups["h"].Value) || h6 > 12 ? string.Empty : h6 + 12 <= showStart.Hour ? "下午" : h6 < 12 ? "上午" : string.Empty;
                say[i] = $"加{thenW.Groups["w"].Value}，{DayText(showDay.Date, false)}{half6}{thenW.Groups["h"].Value}。";
                if (half6.Length > 0) _workedHours.Add(new TimeOnly(half6 == "下午" ? h6 % 12 + 12 : h6 % 24, m6).ToString("HH:mm", CultureInfo.InvariantCulture));
                _countedDays.Add(showDay.Date);
                NoteMeant("something else on that day: " + say[i]);
                continue;
            }

            // 「八点半啊那闹钟七点半」, read as a reminder seven and a half hours ahead: an alarm at that hour, on the day of the thing (12-27)
            if (say.Count == 1 && MwLeadOf.Match(one) is { Success: true } lead5 && MwAlarmAt.Match(said) is { Success: true } alarm5 && !SaidInFull.LengthsOf(said).Any() && lines.Where(l => l.Day is not null && l.Start is not null && l.Name.Equals(lead5.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } day5, Start: { } start5 }] && SaidClock(alarm5.Groups["h"].Value.Replace('.', ':')) is var (h5, m5))
            {
                var at5 = new TimeOnly(h5 % 24, m5);
                if (at5 < start5)
                {
                    say[i] = zh ? $"加闹钟，{DayText(day5.Date, false)}{NtClock(at5, true)}。" : $"Add alarm on {DayText(day5.Date, true)} at {NtClock(at5, false)}.";
                    _workedHours.Add(at5.ToString("HH:mm", CultureInfo.InvariantCulture));
                    _countedDays.Add(day5.Date);
                    NoteMeant("an alarm at that hour: " + say[i]);
                    continue;
                }
            }

            // 「那下午两点去办手机卡」, behind a talk of Wednesday, written as of today: nobody said today (12-27)
            if (say.Count == 1 && verb == "add" && MwTodayIn.IsMatch(bare) && MwThenAt.IsMatch(said) && !MwTodaySaid.IsMatch(said) && before.Count > 0 && AkDaysOf(OneSpelling.Of(said)).Count == 0
                && lines.Where(l => l.Day is not null && l.Name.Length > 1 && before[^1].Answer.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var talked7] && talked7 > FrameClock().Date)
            {
                say[i] = NtPutDay(one, talked7);
                _countedDays.Add(talked7);
                NoteMeant("nobody said today: the day that is spoken of, " + say[i]);
                continue;
            }

            // "half an hour earlier", written as half an hour later by a small model that does the sum itself: the sum is the program's (12-27)
            if (verb == "move" && its is [{ Start: { } was8 } shifted] && MwEarlier.IsMatch(said) != MwLater.IsMatch(said) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(bare, FrameClock().Date), FrameClock().Date)) is [{ AmPmUnclear: false } goes8] && TimeOnly.TryParse(goes8.Start, CultureInfo.InvariantCulture, out var to8)
                && (int)(to8.ToTimeSpan() - was8.ToTimeSpan()).TotalMinutes is var off8 && off8 != 0 && SaidInFull.LengthsOf(said).Contains(Math.Abs(off8)) && off8 > 0 == MwEarlier.IsMatch(said) && !HoursOf(said).Any(h => h % 12 == to8.Hour % 12)
                && was8.ToTimeSpan().TotalMinutes - off8 is >= 0 and < 24 * 60)
            {
                var right8 = was8.AddMinutes(-off8);
                _workedHours.Add(right8.ToString("HH:mm", CultureInfo.InvariantCulture));
                var at7 = say[i].LastIndexOf(goes8.Text, StringComparison.OrdinalIgnoreCase);
                if (at7 >= 0)
                {
                    var end8 = goes8 is { EndAssumed: false, End.Length: > 0 } && TimeOnly.TryParse(goes8.End, CultureInfo.InvariantCulture, out var e8) ? e8 : (TimeOnly?)null;
                    if (end8 is { } keeps8) _workedHours.Add(keeps8.ToString("HH:mm", CultureInfo.InvariantCulture));
                    say[i] = say[i].Remove(at7, goes8.Text.Length).Insert(at7, zh ? NtClock(right8, true) + (end8 is { } z8 ? "到" + NtClock(z8, true) : string.Empty) : (end8 is { } q8 ? $"from {NtClock(right8, false)} to {NtClock(q8, false)}" : NtClock(right8, false)));
                    NoteMeant("the other way round: " + say[i]);
                }
            }

            // "where i volunteer again? no place? put city hall", written for the thing of the sentence before: the one that is named (12-27)
            // 「地点是图书馆三楼 帮我记上」: the word stands in the place itself, and names no other thing (12-28)
            var said6 = verb == "place" && Regex.Match(one, @"(?:地点|地方|位置)(?:写|改成|改到|改为|是|定在|设为)(?<p>.+?)[。.]?$|\b(?:place|location)\b.*?\b(?:to|is|as)\s+(?<p>.+?)\.?$|^put\s+.+?\s+(?:at|in)\s+(?<p>.+?)\.?$", Loose) is { Success: true } place6 ? said.Replace(place6.Groups["p"].Value.Trim(), " ", StringComparison.OrdinalIgnoreCase) : said;
            if (verb == "place" && (its is [{ } placed] ? placed.Name : its.Count == 0 && MwPlaceOf.Match(one) is { Success: true } ofPlace ? ofPlace.Groups["n"].Value.Trim() : null) is { Length: > 1 } placedAt && say.Count == 1 && !SaidIn(said, placedAt) && SharedWith(said, placedAt, placedAt.Any(SearchTerms.IsCjk)).Length < (placedAt.Any(SearchTerms.IsCjk) ? 1 : 3) && !MwBeside.IsMatch(said) && !Regex.IsMatch(said, @"\b(?:it|this|that|there)\b|那个|这个|它", Loose)
                && lines.Where(l => !l.Due && !l.TaskCard && l.Name.Length > 1 && !l.Name.Equals(placedAt, StringComparison.OrdinalIgnoreCase) && SharedWith(said, l.Name, l.Name.Any(SearchTerms.IsCjk)).Length > (l.Name.Any(SearchTerms.IsCjk) ? 1 : 4)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var named9] && SharedWith(said6, named9.Name, named9.Name.Any(SearchTerms.IsCjk)).Length > (named9.Name.Any(SearchTerms.IsCjk) ? 1 : 4))
            {
                say[i] = say[i].Replace(placedAt, named9.Name, StringComparison.OrdinalIgnoreCase);
                NoteMeant("the one that is named: " + say[i]);
                continue;
            }

            // 「那礼拜五去交押金收据 十一点」: what one goes to an office for is done by day (12-27)
            if (zh && verb is "add" or "task" && MwGoDo.Match(said) is { Success: true } go && one.Contains(go.Groups["v"].Value, StringComparison.Ordinal) && !TbHalfThere.IsMatch(one) && !TbHalfThere.IsMatch(said) && (TbClockZh.Matches(said) is [{ } typed8] && one.LastIndexOf(typed8.Groups["t"].Value, StringComparison.Ordinal) is > 0 and var at0 ? (At: at0, Clock: typed8.Groups["t"].Value) : TbClockZh.Matches(one) is [{ } read8] ? (At: read8.Index, Clock: read8.Groups["t"].Value) : (At: -1, Clock: string.Empty)) is { At: > 0 } at8 && SaidClock(at8.Clock) is var (h8, _) && h8 is >= 8 and <= 11)
            {
                say[i] = say[i].Insert(at8.At, "上午");
                NoteMeant("done by day: " + say[i]);
            }

            // "remind me about it the night before, 9pm", read as "Move leave house to Sunday at 9 pm" or as a new thing called "about it": a card of its own, and the thing stays (12-27)
            if (say.Count == 1 && (zh ? MwRemindItZh : MwRemindIt).IsMatch(said) && NtHasHour(OneSpelling.Of(said), FrameClock().Date) && !SaidInFull.LengthsOf(said).Any())
            {
                (string Name, string When) to = (zh ? MwMoveToZh : MwMoveTo).Match(one) is { Success: true } moved ? (moved.Groups["n"].Value.Trim(), moved.Groups["w"].Value.Trim()) : (string.Empty, string.Empty);
                if (to.Name.Length > 1)
                {
                    var asNew = zh ? $"加{to.Name}提醒，{to.When}。" : $"Add {to.Name} reminder {(Regex.IsMatch(to.When, @"^\d|^noon|^midnight", Loose) ? "at" : "on")} {to.When}.";
                    NoteMeant("to be reminded of it: " + asNew);
                    say[i] = asNew;
                    continue;
                }

                // only what the talk before was about: "remind me on saturday to send mei the photos" says itself what it is
                if (verb == "add" && NewName(one, zh) is { Length: > 1 } named && !Regex.IsMatch(named, @"\breminder\b|提醒", Loose) && (!SaidIn(said, named) || Regex.IsMatch(named, @"^(?:about\s+)?(?:it|that|this)$", Loose)))
                {
                    var of = Regex.IsMatch(named, @"^(?:about\s+)?(?:it|that|this)$", Loose) || named is "这件事" or "这个" or "它" ? read.Lean.Trim() is { Length: > 1 } lean ? lean : string.Empty : named;
                    if (of.Length > 1 && one.IndexOf(named, StringComparison.Ordinal) is >= 0 and var at)
                    {
                        say[i] = one.Remove(at, named.Length).Insert(at, zh ? of + "提醒" : of + " reminder") + (zh ? "。" : ".");
                        NoteMeant("to be reminded of it: " + say[i]);
                        continue;
                    }
                }
            }

            // 「前一晚九点提醒我看牙」, read as a second 「看牙医」 on the evening before: a card that says what it is (12-27)
            if (say.Count == 1 && verb == "add" && MwRemindThing.IsMatch(said) && NtHasHour(OneSpelling.Of(said), FrameClock().Date) && NewName(one, zh) is { Length: > 1 } same && lines.FirstOrDefault(l => !l.Due && !l.TaskCard && l.Name.Equals(same, StringComparison.OrdinalIgnoreCase)) is not null && one.IndexOf(same, StringComparison.OrdinalIgnoreCase) is >= 0 and var from)
            {
                say[i] = one.Remove(from, same.Length).Insert(from, zh ? same + "提醒" : same + " reminder") + (zh ? "。" : ".");
                NoteMeant("to be reminded of it: " + say[i]);
                continue;
            }

            // 「看牙推到下午两点，然后四点我约了阿禾喝东西」, the second written as of today: nobody said today, and the first is on Monday (12-27)
            if (say.Count > 1 && verb == "add" && MwTodayIn.IsMatch(bare) && !MwTodaySaid.IsMatch(said) && AkDaysOf(lines.Where(l => l.Name.Length > 1).Aggregate(said, (x, l) => x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase))).Count == 0)
            {
                var others = say.Where((_, j) => j != i).Select(x => (Line: x, Of: lines.FirstOrDefault(l => l.Day is not null && l.Name.Length > 1 && x.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))).Where(x => x.Of is not null).ToList();
                if (others is [var (line, of)] && (AkDaysOf(line.Replace(of!.Name, " ", StringComparison.OrdinalIgnoreCase)) is [var goes] ? goes : of.Day!.Value.Date) is var on && on > FrameClock().Date)
                {
                    say[i] = NtPutDay(say[i], on);
                    _countedDays.Add(on);
                    NoteMeant("nobody said today: the day of what stands beside it, " + say[i]);
                    continue;
                }
            }

            // "wait no other way round, keys r fri", written as "to Thursday": the one day that was said is the day it stands on (12-27)
            if (verb == "move" && MwStatesDay.IsMatch(said) && !MwDenies.IsMatch(said) && WoAnyDay.Matches(lines.Where(l => l.Name.Length > 1).Aggregate(OneSpelling.Of(said), (x, l) => x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase))).Count == 1 && !HourSaid.IsMatch(bare) && its is [{ Day: { } stands }] && AkDaysOf(bare) is [var to9] && AkDaysOf(OneSpelling.Of(said)) is [var said9] && said9.Date == stands.Date && to9.Date != said9.Date && !_countedDays.Contains(to9.Date) && !NtShifts.IsMatch(said))
            {
                say[i] = NtPutDay(say[i], stands.Date);
                NoteMeant("the day that was said is the one it stands on: " + say[i]);
            }
        }

        // 「还书跟实验报告都改到29号吧」, and only the report was written: the other one as well (12-27)
        if (say is [{ } alone] && MwBothOf(said, lines) is ({ } a, { } b) && alone.Contains(a.Name, StringComparison.OrdinalIgnoreCase) != alone.Contains(b.Name, StringComparison.OrdinalIgnoreCase) && VerbOf(alone.TrimEnd('.', '。', ' '), alone.Any(SearchTerms.IsCjk)) is "move" or "done" or "delete")
        {
            var (there, left) = alone.Contains(a.Name, StringComparison.OrdinalIgnoreCase) ? (a, b) : (b, a);
            say.Add(alone.Replace(there.Name, left.Name, StringComparison.OrdinalIgnoreCase));
            NoteMeant("two were named, and both are meant: " + string.Join(" // ", say));
        }

        return say.SequenceEqual(read.Say.Select(s => s.Trim())) ? read : read with { Say = say };
    }

    /// <summary>The two things of 「还书跟实验报告都…」, "both the essay and the lab report …", when each of them is one thing that is there.</summary>
    private static (MeaningLine? A, MeaningLine? B) MwBothOf(string said, List<MeaningLine> lines)
    {
        if ((said.Any(SearchTerms.IsCjk) ? MwBothZh : MwBothEn).Match(said) is not { Success: true } both) return (null, null);
        var (a, b) = (MwTheOne(both.Groups["a"].Value, lines), MwTheOne(both.Groups["b"].Value, lines));
        return a is null || b is null || a.Name.Equals(b.Name, StringComparison.OrdinalIgnoreCase) ? (null, null) : (a, b);
    }

    /// <summary>The one thing these few words stand for: all of them are in its name, in their order (「还书」 in 「还图书馆的书」, "the report" in "Lab report 3").</summary>
    private static MeaningLine? MwTheOne(string words, List<MeaningLine> lines)
    {
        words = Regex.Replace(words.Trim(), "^(?:请|麻烦|帮我|把|将|那|就|我的?|然后)+|(?:这个|那个|的|这|那)$", string.Empty).Trim();
        if (words.Length < 2) return null;
        if (lines.FirstOrDefault(l => l.Name.Equals(words, StringComparison.OrdinalIgnoreCase)) is { } exactly) return exactly;
        var zh = words.Any(SearchTerms.IsCjk);
        bool Fits(string name)
        {
            if (zh)
            {
                var at = 0;
                foreach (var c in name) if (at < words.Length && c == words[at]) at++;
                return at == words.Length;
            }

            var its = Regex.Matches(name, @"[A-Za-z0-9]+").Select(m => m.Value.ToLowerInvariant()).ToList();
            var mine = Regex.Matches(words, @"[A-Za-z0-9]+").Select(m => m.Value.ToLowerInvariant()).Where(w => w is not ("the" or "my" or "thing" or "a" or "an" or "of")).ToList();
            return mine.Count > 0 && mine.All(w => its.Any(i => i == w || w.Length > 3 && (i.StartsWith(w, StringComparison.Ordinal) || w.StartsWith(i, StringComparison.Ordinal) && i.Length > 3)));
        }

        return lines.Where(l => l.Name.Length > 1 && Fits(l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var one] ? one : null;
    }
}
