using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: a change as the trained reader writes it, put right by what was said and by the line of the thing. Read on 2,066 sentences of four writers the reader had never seen: "Move Bubble tea shift to ten."
// for "they need me till ten this time", "Move Film society screening to half one." where "it still finishes the same time" was said as well, "Move Site visit to next week.", "Move Driving lesson to
// Sunday at 10." of "the saturday one" with two lessons there. What is put right is said in the sentence or stands in the calendar; nothing is guessed.
public sealed partial class CogniCustosRuntime
{
    private const string ChHour = @"(?:(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?\s*(?:am|pm)?|noon)", ChHourZh = @"(?:(?:早上|上午|中午|下午|傍晚|晚上|今晚|明早)?(?:\d{1,2}[:：]\d{2}|(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|[一二三四五]?十[一二三四五六七八九]?分?|\d{1,2}分?)?))",
        ChNumber = "one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve";

    private static readonly Regex
        ChMoveEn = new(@"^move\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?))?\s+to\s+(?<h>.+?)\s*[.!]*$", Loose),
        ChMoveZh = new(@"^把(?<x>.+?)改到(?<h>.+?)\s*[。！!]*$", Loose),
        ChPlaceEn = new(@"^set\s+the\s+place\s+of\s+(?<x>.+?)\s+to\s+", Loose),
        ChPlaceZh = new(@"^(?:把)?(?<x>.+?)的(?:地点|地方|位置)(?:写|改|定|在|是|换)", Loose),
        // the hours of an English reading, in figures: "half eight", "quarter to six", "five"; "ten to twelve" is a stretch
        ChHourWords = new(@"(?<=\b(?:to|at|from|till|until|by)\s)(?<h>(?:(?:half(?:\s+past)?|quarter\s+(?:past|to)|(?:five|ten|twenty|twenty-?\s?five)\s+past)\s+)?(?:" + ChNumber + @"|1[0-2]|[1-9])(?:\s+(?:thirty|fifteen|forty-?\s?five|twenty))?)(?=\s*(?:[,.!]|$|(?:to|till|until)\b|-|[ap]\.?m\b|o['’]?clock|on\b|in\s+the\b|for\b|and\b|to(?:day|night|morrow)\b))", Loose),
        ChAddLong = new(@"^(?<a>add\s.+?),\s*(?:for\s+)?(?<n>half\s+an\s+hour|an\s+hour(?:\s+and\s+a\s+half)?|(?:\d+(?:\.\d+)?|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty|forty-?\s?five|sixty|ninety)(?:\s+and\s+a\s+half)?\s*(?:hours?|hrs?|h|minutes?|mins?))\s*[.!]*$", Loose),
        ChLeadOn = new(@"^(?<a>remind\s+me\s+.+?\s+before\s+(?<x>.+?))\s+on\s+(?:[A-Za-z]+day|\d{1,2}\s+[A-Za-z]+|[A-Za-z]+\s+\d{1,2})\s*[.!]*$", Loose),
        ChWhenAgain = new(@"^remind\s+me\s+(?:again\s+)?(?:when|what\s+(?:day|date|time))\s+(?<x>.+?)\s+(?:is|are|starts?|begins?)(?:\s+again)?\s*[.!?]*$|^(?:再)?提醒我(?:一下)?(?<y>.+?)(?:是)?(?:什么时候|几点|哪天|几号)\s*[。！？]*$", Loose),
        ChNoBa = new("^(?<x>[^，。：]+?)(?<r>(?:提前|提早|推迟|延后|往后推|往后挪|往前挪|往前推|改到|改成|挪到|移到|延长|缩短).+)$", RegexOptions.CultureInvariant),
        ChMakeLonger = new(@"^make\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?))?\s+(?<n>(?:\d|an?\b|half|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty|sixty|ninety)[^.]{0,24}?)\s+(?:(?<less>shorter)|longer)\s*[.!]*$|^把(?<x>.+?)(?:的?时间|的?时长)?(?:延长|加长|(?<less>缩短|减少))(?<n>[^到成为，,]{1,8})\s*[。！!]*$", Loose),
        ChShiftWhole = new(@"^(?:move|make|shift|bring)\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?))?\s+(?<n>(?:\d|an?\b|half|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty|sixty|ninety)[^.]{0,24}?)\s+(?<d>earlier|later)\s*[.!]*$|^把(?<x>.+?)(?<d>提前|提早|推迟|延后|往后推|往后挪|往前挪|往前推)(?<n>[^到成为，,]{1,8})\s*[。！!]*$", Loose),
        ChEarlierSaid = new(@"\b(?:earlier|sooner)\b|提早|提前|早(?:半|一|两|三|\d|[十四五]十?分)", Loose), ChLaterSaid = new(@"\blater\b|推迟|延后|往后|晚(?:半|一|两|三|\d|[十四五]十?分)", Loose),
        ChLongSaid = new(@"\b(?:longer|shorter|extend\w*|cut|add(?:ed)?|extra|more|last\w*|run\w*|over)\b|长|延|缩|短|多", Loose),
        ChEndSaid = new(@"\b(?:end\w*|finish\w*|done|out|off|over|leav\w+|till?|until)\b|结束|下课|下班|散|收工|到", Loose),
        ChEndsToo = new(@"(?:结束|下课|下班|散场|收工)(?:时间)?(?:也|跟着|一样)|\b(?:end|finish)(?:es|ing)?\s+(?:is\s+)?(?:also|too)\b|\b(?:end|finish)(?:es|ing)?\b.*\b(?:too|also|as\s+well)\W*(?:\w{2,3}\W*)?$", Loose),
        ChOnlyEndShifts = new(@"(?:结束|下课|下班|散场|收工)(?:时间)?(?:也|就|会|要|得|能|可以|都)*(?:提前|提早|早|晚|推迟|延后|往后|往前)|\b(?:end|finish(?:es)?|ending|finishing)\s+(?:is\s+)?(?:also\s+|too\s+)?(?:[\w\s]{0,18}?)(?:earlier|later)\b|\b(?:end|finish)\s+(?:also|too)\b", Loose),
        ChStartShifts = new(@"\b(?:start\w*|begin\w*|come\s+in|go\s+in|get\s+in|clock\s+in|open\w*)\b|开始|上班|上课|开门|到岗|集合|报到|到场|入场|出发", Loose),
        ChNextDay = new(@"\b(?:the\s+(?:next|following)\s+day|the\s+day\s+after(?!\s+tomorrow))\b|第二天|隔天|次日", Loose), ChTomorrow = new(@"\b(?:tomorrow|tmr\w?|tmrw|tmw)\b|明天", Loose),
        ChSameTime = new(@"\b(?:same\s+(?:time|hour)s?|time\s+(?:is\s+|stays?\s+)?(?:the\s+)?same)\b|时间(?:不变|一样|照旧|没变)|同(?:一|样)(?:个)?时间|(?:还是)?(?:那个|原来的?|老)时间", Loose),
        ChIsItOn = new(@"^is\s+(?<x>.+?)\s+(?:(?:still|now)\s+)?on\s+(?<d>[A-Za-z]+day|\d{1,2}\s+[A-Za-z]+)(?<h>\s+at\s+[^?]+)?\s*\?*$|^(?<x>.+?)(?:是|在)(?<d>(?:下)?(?:周|星期|礼拜)[一二三四五六日天]|明天|后天)(?<h>[^吗？?]*?)(?:吗)?\s*[？?]*$", Loose),
        ChClosed = new(@"\b(?:shut|shuts|close[sd]?|can['’]?t|cannot|cant|not\s+(?:free|open|available|around)|no\s+(?:more\s+)?(?:slots?|space)|full|fully\s+booked|off|away|sick|cancel\w*|busy)\b|关门|关|休息|不行|没空|没位|满|请假|放假|不开|不在", Loose),
        ChAsksDay = new(@"(?:\b(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|\btomorrow\b|\btmr\b|(?:周|星期|礼拜)[一二三四五六日天]|明天|后天)[^,.;，。？?]{0,18}[?？]\s*$", Loose),
        ChByHourZh = new("^(?<v>删掉|取消|把)(?<d>[^，。]{0,8}?)(?<h>(?:早上|上午|中午|下午|傍晚|晚上|明早|今晚|明晚|今早)?(?:\\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻)?)(?:钟)?的?(?:那|这)?(?:[个节场次堂门])?(?<k>课|会|考试|训练|安排|活动|事情?|东西|约)?(?<r>(?:改到|挪到|推迟|提前|换到).+|\\s*。?)$", RegexOptions.CultureInvariant),
        ChByHourEn = new(@"^(?<v>delete|cancel|move)\s+(?:the\s+)?(?:(?<d1>[A-Za-z]+day|today|tomorrow)(?:['’]s)?\s+)?(?<h>" + ChHour + @")(?:\s+o['’]?clock)?\s+(?:one|class|lecture|meeting|lesson|session|thing|entry|appointment)(?:\s+(?:on\s+)?(?<d2>[A-Za-z]+day|today|tomorrow))?(?<r>\s+to\s+.+|\s*\.?)$", Loose),
        ChStartsAt = new(@"\b(?:start(?:s|ing)?|begin(?:s|ning)?)\s+(?:at\s+|from\s+)?(?<h>" + ChHour + "|" + ChNumber + @")\b|(?<h>" + ChHourZh + ")(?:就|才|要)?(?:开始|起|开工|开场)|从(?<h>" + ChHourZh + ")(?!\\s*(?:改|挪|换))", Loose),
        ChEndOnly = new(@"^make\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?))?\s+end\s+at\s+(?<h>.+?)\s*[.!]*$|^把(?<x>.+?)的?结束时间改到(?<h>.+?)\s*[。！!]*$", Loose),
        ChFreePlace = new(@"\b(?:free|open|empty)\s+(?:place|slot|spot|space|time)\b|\b(?:got|has|have|had)\s+(?:an?\s+)?(?:opening|slot|spot|space|cancellation)\b|空位|有位|有号|空档|空出来", Loose),
        ChAddOn = new(@"^add\s+(?<x>.+?)\s+(?<w>(?:on\s+|today|tomorrow|tonight|this\s|next\s|at\s).+?)\s*[.!]*$|^加(?<x>[^，。：]+?)[，,](?<w>.+?)\s*[。！!]*$", Loose),
        ChOwnLate = new(@"我们?(?:会|可能|要|得|大概|应该)?(?:晚|迟)(?:一?点|\S{0,4})?到|我们?(?:会|可能|要|得)?迟到|\bi(?:['’]?ll|\s+will|\s+might|\s+may|['’]?m\s+(?:gonna|going\s+to)|\s+could)\s+(?:be|arrive|come|get\s+there)\s+(?:[\w']+\s+){0,3}late\b", Loose),
        ChReasonHour = new(@"\b(?:have|has|had|got|having)\s+(?:an?\s+|to\s+)?[a-z]+(?:\s+[a-z]+)?\s+(?:at|from|till?|until)\s+(?<h>" + ChHour + "|" + ChNumber + @")\b", Loose),
        ChOnlyHour = new("^(?:at\\s+)?" + ChHour + "$", Loose), ChOnlyHourZh = new("^" + ChHourZh + "$", Loose),
        ChTill = new(@"\b(?:till?|until|(?:ends?|finish(?:es|ing)?|done|(?<!\b(?:tak|t[ao]k|go|goes|going|set|sets|kick|kicks|lift|lifts|start|starts)(?:es?|ing|ed|s)?\s)off|out|over)(?:\s+(?:up|work))?(?:\s+(?:at|by))?)\s+(?:like\s+|about\s+|around\s+|at\s+)?(?<h>" + ChHour + "|" + ChNumber + @")\b", Loose),
        ChTillZh = new("(?:做|上|开|忙|待|呆|干|看|弄|搞|练|打|学|顾|排|录|写|考|站|值|守|拍|搬|吃|玩|谈|聊)到(?<h>" + ChHourZh + ")|(?<h>" + ChHourZh + ")(?:就|才|要)?(?:结束|收(?:工|车|摊|档|市|队|场|店|班)|下班|下课|放学|散场|走人|搞定|完事|打烊|关门|闭馆)|(?:要|得|会|开)到(?<h>" + ChHourZh + ")(?!(?:以|之)?后|才|[左右]*(?:到|去|来))", Loose),
        ChEndStays = new(@"\b(?:finish\w*|ends?|ending)\s+(?:when|as|where)\s+(?:it|that|we)\s+(?:did|does|do|was|always)\b|\bstill\s+(?:finish\w*|ends?|over|done|till?|until)\b|\b(?:finish\w*|ends?|ending)\s+(?:at\s+)?(?:the\s+)?same\b|\bsame\s+(?:end|finish)\w*\b|(?:结束|收[工场摊]?|下班|下课|放学|散[场会]?|完事?|走|离开)(?:的)?(?:时间|时候|钟点)?(?:还是|都)?(?:不变|不动|照旧|一样|没变|不改)|(?:还是|仍然|照样)\S{0,6}(?:结束|收工|下班|下课|放学|散)", Loose),
        ChNotTill = new(@"\b(?:can['’]?t|cannot|cant|not|won['’]?t|isn['’]?t|aren['’]?t|doesn['’]?t|don['’]?t|no)\b[^,.;]{0,60}\b(?:till?|until)\b|(?:不能|没法|没空|不行|要到[^，,。]{0,10}才)", Loose),
        ChDayBehind = new(@"^(?<a>.*?)(?<n>[^\s（(][^（(]*?)\s*[（(]\s*(?<d>\d{1,2}月\d{1,2}日|(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+\d{1,2}\s+[a-z]{3,9})(?:\s*(?:周|星期)[一二三四五六日天])?\s*[）)](?<b>.*)$", Loose),
        // no place was said: "somewhere cheap please", "vball thurs no court", "thesis meeting is in person"
        ChNoPlace = new(@"^(?:something|somewhere|anywhere|elsewhere|some\s*place|another\s+place|a\s+(?:different|new|better|nice\w*|cheap\w*)\s+(?:place|one)|in\s+person|face\s+to\s+face|no\s+[a-z]+|not\s+\S+|tb[acd]|unknown|(?:the\s+)?same(?:\s+place)?)\b|^(?:别的?|另外的?|另一个|新的?|其[他它]的?|某个|同一个?|一样的?|原来的?|便宜的?)(?:地方|地点|教室|场地|店)$|^(?:没定|未定|待定|不知道|不确定|面对面|当面|换地方)", Loose),
        ChPlaceOf = new(@"^set\s+the\s+place\s+of\s+(?<x>.+?)\s+to\s+(?<p>.+?)\s*[.!]*$|^(?:把)?(?<x>.+?)的(?:地点|地方|位置)(?:写上?|改成|改到|改为|改|定在|定|在|是|换成|换到|换)(?<p>.+?)\s*[。！!]*$", Loose),
        // the start or the end alone, by a length: "Make Improv club end an hour earlier.", 「把社团招新的结束提前半小时」
        ChEdge = new(@"^(?:make\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?))?\s+(?:(?<end>end|finish)|start|begin)|start\s+(?<x>.+?))\s+(?<n>(?:\d|an?\b|half|one|two|three|four|five|six|ten|fifteen|twenty|thirty|forty|sixty|ninety)[^.]{0,24}?)\s+(?:(?<e>earlier|sooner)|later)(?:\s+and\s+keep\s+the\s+end)?\s*[.!]*$"
            + @"|^(?:把|让)?(?<x>.+?)的?(?:(?<end>结束|下课|收工)|开始)(?:时间)?(?:(?<e>提前|提早|早)|推迟|延后|晚)(?<n>[^到成为，,]{1,8})\s*[。！!]*$|^(?:把|让)?(?<x>.+?)(?:(?<e>提前|提早|早)|推迟|延后|晚)(?<n>[^到成为，,提]{1,8}?)(?:(?<end>结束|下课|收工)|开始)\s*[。！!]*$", Loose),
        ChLeadBare = new(@"^(?<x>[^，。：]{2,}?)(?:提前|提早)(?<n>[^，。到]{1,8}?)(?:叫我|提醒我?(?:一下)?)\s*[。！!]*$", Loose),
        ChOverByThen = new(@"(?:能|可以|应该|肯定|大概)*(?:搞|弄|做|忙|考|上|开|搬|写|打|练|看|拍)完(?:的)?(?:吧|了|啦)?|\b(?:done|over|finished)\s+by\s+(?:noon|lunch|then|midday|\d{1,2})\b", Loose),
        ChDrops = new(@"^(?:delete|cancel)\s+(?<r>.+?)\s*[.!]*$|^(?:删掉|删除|取消)(?<r>.+?)\s*[。！!]*$", Loose),
        ChDropCard = new(@"^drop\s+the\s+card\s+(?<x>.+?)(?<on>\s+on\s+(?:[A-Za-z]+day|\d[^.]*?|the\s+\d+\w*))?\s*[.!]*$|^不要(?<x>.+?)这张卡片了?\s*[。！!]*$", Loose),
        ChDoneOn = new(@"^mark\s+(?<x>.+?)\s+on\s+(?<d>.+?)\s+as\s+(?:done|finished|complete\w*)\s*[.!]*$", Loose),
        ChNotHour = new(@"\b(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]m)?\s*,?\s+(?:and\s+)?not\s+(?:at\s+)?(?<old>\d{1,2}(?:[:.]\d{2})?)(?!\s*(?:hours?|min|people|of))|不是(?<old>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻)?)", Loose),
        ChSameLength = new(@"\b(?:same|usual)\s+(?:length|duration)\b|\bsame\s+amount\s+of\s+time\b|(?:时长|长度)(?:不变|一样|照旧)|一样长", Loose),
        ChMakesLong = new(@"^make\s+.+\s+long\W*$|^把.+改成.+(?:分钟|小时|钟头|个钟)\W*$", Loose),
        ChTwoDays = new(@"^move\s+(?<x>.+?)\s+to\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:and|or)\s+(?:the\s+)?\d{1,2}(?:st|nd|rd|th)?\b(?![:.]\d|\s*[ap]m)", Loose),
        ChComesBefore = new(@"\b(?:come|arrive|be\s+there|get\s+there|show\s+up|turn\s+up|check\s+in)\b[^.?!]*\bbefore\b|提前.{1,8}(?:到|来|去)(?!处)", Loose),
        ChOwnAt = new(@"^\W*(?:(?:ok(?:ay)?|so|then|and|but|well|actually)[,\s]+)*(?<n>(?!(?:it|that|this|start|starts|begin|begins|end|ends|make|move|push|change|be|meet|leave|come|say|maybe|rather|is|at|how|what|can|could|let)\b)[a-z]+(?:\s+[a-z]+)?)\s+at\s+(?<h>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]m)?)\s+(?:that|the\s+same)\s+(?<p>night|evening|day|morning|afternoon)(?:\s+instead)?\W*$", Loose),
        ChMovesToZh = new(@"^把(?<x>.+?)改到(?<h>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻)?)\s*[。！!]*$", Loose),
        ChMovesTo = new(@"^move\s+(?<x>.+?)\s+to\s+(?<h>(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?\s*(?:am|pm)?)\s*[.!]*$", Loose),
        ChStartsSaid = new(@"\b(?:start|begin)(?:s|ing)?\b", Loose),
        ChTillSaid = new(@"\b(?:till?|until)\s+(?<h>(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?\s*(?:am|pm)?)(?![\d:.])", Loose),
        ChReminds = new(@"^remind\s+me\s+(?<n>.+?)\s+before\s+(?<x>.+?)\s*[.!]*$|^(?<x>.+?)(?:开始前|提前|前)(?<n>[^，。到]{1,8}?)(?:提醒|叫)我?(?:一下)?\s*[。！!]*$", Loose),
        ChRemindSaid = new(@"提醒|叫我|叫醒|通知|闹钟|\b(?:remind\w*|alert\w*|notif\w*|ping|nudge|heads|wake|call|tell|alarm)\b", Loose),
        ChHalfDay = new("^把(?<x>.+?)(?:改成|改为|缩短到|缩短成|延长到)(?:半天|一?整天|大半天)\\s*。?$", RegexOptions.CultureInvariant),
        ChNaming = new(@"\b(?:re-?name\w*|call(?:ed)?|names?|named|titled?)\b|改名|叫|名字|称|标题|写成", Loose), ChRenames = new(@"^rename\s+(?<x>.+?)\s+to\s+(?<t>.+?)\s*\.?$|^把(?<x>.+?)(?:改名为|改名叫|改名成)(?<t>.+?)\s*。?$", Loose),
        ChAnotherDay = new(@"(?<!\b(?:needs?|takes?|gives?|gave|give\s+(?:me|us|it|her|him|them)|gave\s+(?:me|us|it)|gets?|got|for|yet|one)\s+)\b(?:another|some\s+other|a\s+different|other)\s+(?:day|time)\b|改天|别的(?:日子|时间)|另外(?:找|约)", Loose), ChOneDayOn = new(@"^move\s+(?<x>.+?)\s+(?:one|a|1)\s+day\s+later\s*\.?$|^把(?<x>.+?)(?:推迟|延后|往后推)一天\s*。?$", Loose),
        ChNextWeek = new(@"^(?:the\s+)?next\s+week$|^the\s+week\s+after$|^下(?:一?个)?(?:周|星期|礼拜)$", Loose),
        ChShifts = new(@"\b(?:another|more|later|earlier|sooner|instead|rather|push\w*|mov\w+|shift\w*|delay\w*|resched\w*|postpon\w*|bump\w*|chang\w*|swap\w*)\b|再|延|推|提前|晚|早|改|换|挪|移|调|往", Loose),
        ChTimeWord = new(@"\d|\b(?:weeks?|days?|noon|midday|midnight|lunch|dinner|morning|afternoon|evening|night|tonight|tomorrow|tmr|today|half|quarter|o['’]?clock|" + ChNumber + @")\b|周|星期|礼拜|天|日|号|点|早|午|晚|钟|刻|饭", Loose),
        // "can u submit the pset for me on gradescope": somebody asks for a deed, and not how the program is used
        ChForMe = new(@"^\W*(?:(?:hey|hi|ok(?:ay)?|so|btw|pls|please)[,\s]+)*(?:can|could|would|will)\s+(?:u|you|ya)\b.*\b(?:for\s+me|pls|please)\b|帮我|替我|帮忙", Loose),
        ChDeed = new(@"\b(?:submit|upload|hand\s+in|turn\s+in|e-?mail|send|call|phone|text|message|dm|ring|pay|order|buy|book|reserve|print|register|sign\s+me\s+up|enrol+|log\s*in|apply|reply|post|transfer|pick\s+up|drop\s+off)\b|交(?:上去|了|掉)?|上传|提交|发(?:给|过去|出去)|打(?:个)?电话|付(?:款|钱|掉)|缴|订(?!正)|买|下单|预约|打印|报名|注册|登录|申请|回复|寄|转账|领取?|抢课|选课|占座|挂号", Loose);

    /// <summary>The changes of a reading so.</summary>
    private Meaning ChangesInUsualForm(Meaning read, string said, IReadOnlyList<MeaningLine> lines)
    {
        if (read.Kind == MeaningReader.App && ChForMe.IsMatch(said) && ChDeed.IsMatch(said) && !Regex.IsMatch(said, @"\bhow\b|怎么|如何", Loose)) return new Meaning(MeaningReader.Outside, string.Empty, read.Say);
        // "barbers shut fridays apparently, saturday?", "hair shop message me they close tomorrow. friday same hour?": whether it may be moved, and not whether it is there
        if (read.Kind == MeaningReader.Ask && read.Say is [var only] && ChIsItOn.Match(only.Trim()) is { Success: true } on && ChClosed.IsMatch(said) && ChAsksDay.IsMatch(said) && lines.Where(l => l.Name.Equals(on.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } stood }]
            && AkDaysOf(on.Groups["d"].Value) is [var wished] && wished.Date != stood.Date)
        {
            var (thing, at) = (on.Groups["x"].Value.Trim(), ChSameTime.IsMatch(said) ? string.Empty : on.Groups["h"].Value.TrimEnd('?', '？', '吗', ' '));
            return new Meaning(MeaningReader.Order, read.Lean, [only.Any(SearchTerms.IsCjk) ? $"把{thing}改到{on.Groups["d"].Value}{at}。" : $"Move {thing} to {on.Groups["d"].Value}{at}."]);
        }

        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return read;
        // "alright put it in for ten then same length": the length it has
        if (read.Say.Count > 1 && ChSameLength.IsMatch(said) && read.Say.Where(s => !ChMakesLong.IsMatch(s.Trim())).ToList() is { Count: > 0 } withoutLength && withoutLength.Count < read.Say.Count) read = read with { Say = withoutLength };
        // "she's around 5 and 6 jan" of a task: neither day is chosen
        if (read.Say is [var twoDays] && ChTwoDays.Match(twoDays.Trim()) is { Success: true } either && lines.Where(l => l.Name.Equals(either.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } ofTask && ofTask.All(MeantTaskLine))
            return new Meaning(MeaningReader.Chat, read.Lean, []);
        // 「支教培训（1月27日 周三）的地点写图书馆」: which of them, in brackets
        if (read.Say.Any(s => s.Contains('（') || s.Contains('('))) read = read with { Say = [.. read.Say.Select(s => DayInFront(s, lines))] };
        // "no wait sorry its an hour earlier not later, i read it wrong": counted from the hour it had before
        if (read.Say is [var turned] && ChWrongWay.IsMatch(said) && _lastAtOnce is { } lastly && _turnNo - lastly.Turn <= 2 && turned.Contains(BareName(lastly.Title), StringComparison.OrdinalIgnoreCase) && ShiftSaid(turned) is { Time: var back } && back != TimeSpan.Zero
            && Gate.Get(lastly.Id) is { Status: ProposalStatus.Approved, Changes: [{ } made, ..] } && ChatChange.Was(made) is ({ Length: > 0 }, { Length: 5 } stoodAt, var stoodTill) && TimeOnly.TryParse(stoodAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stoodHour))
        {
            // its end as well: an end that was cut at midnight made it a minute short
            var to9 = stoodHour.Add(back);
            var till9 = TimeOnly.TryParse(stoodTill, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stoodEnd) && stoodEnd.Add(back) is var moved9 && moved9 > to9 ? $"{moved9:HH:mm}" : string.Empty;
            NoteMeant("counted from the hour it had before: " + turned);
            return read with { Say = [turned.Any(SearchTerms.IsCjk) ? $"把{BareName(lastly.Title)}改到{to9:HH:mm}{(till9.Length > 0 ? "到" + till9 : string.Empty)}。" : $"Move {BareName(lastly.Title)} to {to9:HH:mm}{(till9.Length > 0 ? "-" + till9 : string.Empty)}."] };
        }

        // a place that nobody said, or that is none
        if (read.Say.Any(s => NoPlace(s.Trim(), said)))
        {
            var placed = read.Say.Where(s => !NoPlace(s.Trim(), said)).ToList();
            NoteMeant("no place was said: " + read.Say.First(s => NoPlace(s.Trim(), said)));
            if (placed.Count == 0) return new Meaning(MeaningReader.Chat, read.Lean, []);
            read = read with { Say = placed };
        }

        // "start half an hour earlier and finish an hour earlier": both edges of one thing
        if (read.Say.Count == 2 && Edge(read.Say[0].Trim()) is { } edge1 && Edge(read.Say[1].Trim()) is { } edge2 && edge1.End != edge2.End && edge1.Name.Equals(edge2.Name, StringComparison.OrdinalIgnoreCase)
            && lines.Where(l => l.Name.Equals(edge1.Name, StringComparison.OrdinalIgnoreCase) && l.Start is not null && l.End is not null).DistinctBy(l => (l.Day, l.Start, l.End)).ToList() is [var both])
        {
            var (first, last) = edge1.End ? (edge2, edge1) : (edge1, edge2);
            var (from2, until2) = (both.Start!.Value.Add(first.By), both.End!.Value.Add(last.By));
            if (from2 < until2) return read with { Say = [read.Say[0].Any(SearchTerms.IsCjk) ? $"把{both.Name}改到{from2:HH:mm}到{until2:HH:mm}。" : $"Move {both.Name}{first.On} to {from2:HH:mm}-{until2:HH:mm}."] };
        }

        // "remind me again when the jab is": to be told, and no reminder
        if (read.Say is [var again] && ChWhenAgain.Match(again.Trim()) is { Success: true } when)
            return new Meaning(MeaningReader.Ask, read.Lean, [when.Groups["y"].Success ? $"{when.Groups["y"].Value.Trim()}是什么时候？" : $"When is {when.Groups["x"].Value.Trim()}?"]);
        // 「展览开幕那天我会晚到半个钟」: they come late, and the opening stays
        if (read.Say is [var late] && ChOwnLate.IsMatch(said) && !ChangeAsked.IsMatch(said) && (ChShiftWhole.IsMatch(late.Trim()) || ChMoveEn.IsMatch(late.Trim()) || ChMoveZh.IsMatch(late.Trim()))) return new Meaning(MeaningReader.Chat, read.Lean, []);
        var say = read.Say.Select(s => ChangeInUsualForm(s.Trim(), read.Say.Count == 1, said, lines)).ToList();
        // "frisbee moved indoor, mpsh 2, time same", read with "to 2 pm" as well: no new hour
        if (say.Count > 1 && ChSameTime.IsMatch(said) && !ChEndStays.IsMatch(said) && IntentFrame.AllTimes(said).Count == 0 && BareHourIn(said) is null) say = say.Where(s => !((ChMoveEn.Match(s) is { Success: true } m1 ? m1 : ChMoveZh.Match(s)) is { Success: true } m2 && (ChOnlyHour.IsMatch(m2.Groups["h"].Value.Trim()) || ChOnlyHourZh.IsMatch(m2.Groups["h"].Value.Trim())))).ToList() is { Count: > 0 } left ? left : say;
        // "so start 11 end 2", 「下午四点开始 七点应该搞定」, of which only the end was written down
        if (say is [var one1] && ChEndOnly.Match(one1) is { Success: true } ending && ChStartsAt.Matches(said).Select(m => m.Groups["h"].Value.Trim()).Distinct().ToList() is [var starts] && ClockSaid(starts) is { } from1 && !(ClockSaid(ending.Groups["h"].Value) is { } until1 && Alike(from1, until1)))
            say = [one1.Any(SearchTerms.IsCjk) ? $"把{ending.Groups["x"].Value.Trim()}改到{starts}到{ending.Groups["h"].Value.Trim()}。" : $"Move {ending.Groups["x"].Value.Trim()}{ending.Groups["on"].Value} to {HoursInFigures("at " + starts)[3..].Trim()} to {ending.Groups["h"].Value.Trim()}."];
        return say.SequenceEqual(read.Say) ? read : read with { Say = say };
    }

    private static readonly Regex ChWrongWay = new(@"\bnot\s+(?:later|earlier|after|before|forward|back(?:wards?)?)\b|\bread\s+(?:it|that)\s+wrong\b|\b(?:wrong|other)\s+way\b|[看说听搞弄记]反了|不是(?:往|晚|早|推迟|提前|延后)|是(?:提前|推迟|晚|早)不是", Loose),
        ChDayInBrackets = new(@"\s*[（(](?<d>[^（）()]{2,18})[）)]", RegexOptions.CultureInvariant);

    /// <summary>「支教培训（1月27日 周三）的地点写图书馆」 is 「1月27日的支教培训的地点写图书馆」, "Set the place of Training (27 Jan) to the library." "Training on 27 Jan".</summary>
    private string DayInFront(string one, IReadOnlyList<MeaningLine> lines)
    {
        if (ChDayInBrackets.Match(one) is not { Success: true } m || AkDaysOf(m.Groups["d"].Value) is not [var day]) return one;
        var name = lines.Select(l => l.Name).Where(n => n.Length > 1 && one[..m.Index].EndsWith(n, StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => n.Length).FirstOrDefault();
        if (name is null || !lines.Any(l => l.Name == name && l.Day?.Date == day)) return one;
        var bare = one.Remove(m.Index, m.Length);
        var made = one.Any(SearchTerms.IsCjk) ? bare.Insert(m.Index - name.Length, $"{day.Month}月{day.Day}日的") : bare.Insert(m.Index, $" on {DayText(day, true)}");
        NoteMeant("which one, in front of the name: " + made);
        return made;
    }

    /// <summary>The place in a sentence of a reading is none, or nobody said it: 「周五吃饭又换地方」 was written with the place of another dinner of that day.</summary>
    private bool NoPlace(string one, string said)
    {
        if (ChPlaceOf.Match(one) is not { Success: true } m) return false;
        var place = m.Groups["p"].Value.Trim().TrimStart('：', ':', ' ');
        if (ChNoPlace.IsMatch(place)) return true;
        var talk = said + "\n" + string.Join("\n", _talkSoFar.TakeLast(2).Select(t => t.Said + "\n" + t.Answer));
        if (place.All(ch => SearchTerms.IsCjk(ch)) && said.Any(SearchTerms.IsCjk) && place.Length > 1) return !Enumerable.Range(0, place.Length - 1).Any(i => talk.Contains(place.Substring(i, 2), StringComparison.Ordinal));
        return false;
    }

    private (string Name, string On, bool End, TimeSpan By)? Edge(string one)
    {
        if (ChEdge.Match(one) is not { Success: true } m || (SaidLength(m.Groups["n"].Value) ?? MinutesSaid(m.Groups["n"].Value)) is not { } by || by <= TimeSpan.Zero) return null;
        return (m.Groups["x"].Value.Trim(), m.Groups["on"].Value, m.Groups["end"].Success, m.Groups["e"].Success ? -by : by);
    }

    private static bool Alike(TimeOnly a, TimeOnly b) => a.Hour % 12 == b.Hour % 12 && a.Minute == b.Minute;

    private static TimeOnly? ClockSaid(string hour)
    {
        // only the clock: "3 pm", 「明早八点」 are three and eight
        hour = Regex.Replace(hour.Trim(), @"^at\s+|^(?:早上|上午|中午|下午|傍晚|晚上|明早|今晚|明晚|今早)|\s*[ap]\.?m\.?$|(?<=点)钟$", string.Empty, Loose);
        if (Regex.IsMatch(hour, "^noon$", Loose)) return new TimeOnly(12, 0);
        if (Array.IndexOf(ChNumber.Split('|'), hour.ToLowerInvariant()) is >= 0 and var word) return new TimeOnly(word + 1, 0);
        return SaidClock(hour) is var (h, m) && h is >= 0 and < 24 ? new TimeOnly(h, m) : null;
    }

    private string HoursInFigures(string s) => ChHourWords.Replace(s, m =>
    {
        var h = Regex.Replace(m.Groups["h"].Value.Trim(), @"^half\s+(?!past\b)", "half past ", Loose);
        if (Regex.IsMatch(h, @"^\d{1,2}$")) return m.Value;
        if (Array.IndexOf(ChNumber.Split('|'), h.ToLowerInvariant()) is >= 0 and var word) return (word + 1).ToString(CultureInfo.InvariantCulture);
        return RelativeDates.SpelledOut("at " + h, FrameClock().Date) is ['a', 't', ' ', .. var plain] && Regex.IsMatch(plain.Trim(), @"^\d{1,2}:\d{2}$") ? plain.Trim() : m.Value;
    });

    private string ChangeInUsualForm(string one, bool alone, string said, IReadOnlyList<MeaningLine> lines)
    {
        var chinese = one.Any(SearchTerms.IsCjk);
        // 「Placement logbook的地点写图书馆」, right behind the card 「写Placement logbook」: a task has no place and no hour, and the card is what was just put down
        if ((chinese ? ChPlaceZh : ChPlaceEn).Match(one) is { Success: true } placed && CardOf(placed.Groups["x"].Value.Trim()) is { } waits1) return one.Remove(placed.Groups["x"].Index, placed.Groups["x"].Length).Insert(placed.Groups["x"].Index, waits1);
        var known = lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        // 「啊元旦人家放假，那下个周一」, written as 「下周一」: the word that was said, for it is counted from the first of January
        if (chinese && Regex.Match(said, "下个(?:周|星期|礼拜)(?<d>[一二三四五六日天])", RegexOptions.CultureInvariant) is { Success: true } asSaid1 && !one.Contains("下个", StringComparison.Ordinal))
            one = Regex.Replace(one, "下(?:周|星期|礼拜)" + asSaid1.Groups["d"].Value, asSaid1.Value, RegexOptions.CultureInvariant);
        // 「英语角提前半小时提醒我。」: a reminder, and no earlier start
        if (chinese && ChRemindSaid.IsMatch(said) && ChLeadBare.Match(one) is { Success: true } leads && known.Any(n => leads.Groups["x"].Value.Trim().EndsWith(n, StringComparison.OrdinalIgnoreCase))) return $"{leads.Groups["x"].Value.Trim()}开始前{leads.Groups["n"].Value.Trim()}提醒我。";
        // "dentist said come 15 mins before my slot": a note to it, and nobody asked to be reminded
        if (alone && ChReminds.Match(one) is { Success: true } comes && !ChRemindSaid.IsMatch(said) && ChComesBefore.IsMatch(said) && known.FirstOrDefault(n => comes.Groups["x"].Value.Trim().Equals(n, StringComparison.OrdinalIgnoreCase)) is { } visit)
            return chinese ? $"{visit}的备注写提前{comes.Groups["n"].Value.Trim()}到。" : $"Add a note to {visit}: come {comes.Groups["n"].Value.Trim()} before.";
        // "bed at 9 that night instead", written as a move of the class that evening: something of its own
        if (alone && !chinese && ChMovesTo.Match(one) is { Success: true } toHour && ChOwnAt.Match(said) is { Success: true } ownAt && lines.FirstOrDefault(l => l.Day is not null && l.Name.Equals(toHour.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } besideIt
            && !WordsOf(ownAt.Groups["n"].Value, false).Any(w => besideIt.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            return $"Add {ownAt.Groups["n"].Value.Trim()} on {DayText(besideIt.Day!.Value, true)} at {ownAt.Groups["h"].Value.Trim()}{(Regex.IsMatch(ownAt.Groups["p"].Value, "night|evening", Loose) && !Regex.IsMatch(ownAt.Groups["h"].Value, "[ap]m", Loose) ? " pm" : string.Empty)}.";
        // "prof now says 5" of a trip from nine to six: it cannot begin at five, and may well end then
        if (alone && !ChStartsSaid.IsMatch(said) && !Regex.IsMatch(said, "开始|出发|集合|从", Loose) && (chinese ? ChMovesToZh : ChMovesTo).Match(one) is { Success: true } toEnd && lines.Where(l => l.Start is not null && l.End is not null && l.Name.Equals(toEnd.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).DistinctBy(l => (l.Day, l.Start, l.End)).ToList() is [{ Start: { } since, End: { } till }]
            && till > since && till - since >= TimeSpan.FromHours(4) && ClockSaid(toEnd.Groups["h"].Value) is { } clock9 && !Regex.IsMatch(toEnd.Groups["h"].Value, "[ap]m|上午|下午|早|晚", Loose)
            && new[] { clock9.Hour % 12, clock9.Hour % 12 + 12 }.Select(h => h * 60 + clock9.Minute).All(x => x < 360 || x + (till - since).TotalMinutes >= 1440) && new[] { clock9.Hour % 12, clock9.Hour % 12 + 12 }.Select(h => h * 60 + clock9.Minute).Any(x => x > since.Hour * 60 + since.Minute + 60 && Math.Abs(x - till.Hour * 60 - till.Minute) <= 180))
            return chinese ? $"把{toEnd.Groups["x"].Value.Trim()}的结束时间改到{toEnd.Groups["h"].Value.Trim()}。" : $"Make {toEnd.Groups["x"].Value.Trim()} end at {toEnd.Groups["h"].Value.Trim()}.";
        // "also meet at 6 not 7", written of a meeting at two: the one that is at seven (it was written at once, 12-27)
        if (alone && ChNotHour.Match(said) is { Success: true } notHour && ClockSaid(notHour.Groups["old"].Value) is { } oldHour && (chinese ? ChMovesToZh : ChMovesTo).Match(one) is { Success: true } wrongOne && lines.Where(l => l.Name.Equals(wrongOne.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && l.Start is not null).ToList() is { Count: > 0 } itsHours
            && !itsHours.Any(l => Alike(l.Start!.Value, oldHour)))
        {
            if (lines.Where(l => l.Start is { } st && Alike(st, oldHour)).Select(l => l.Name).Distinct().ToList() is [var meantOne] && !SaidIn(said, wrongOne.Groups["x"].Value.Trim()))
            {
                NoteMeant("the one that is at that hour: " + meantOne);
                return one.Replace(wrongOne.Groups["x"].Value.Trim(), meantOne, StringComparison.OrdinalIgnoreCase);
            }

            NoteMeant("only shown: the hour that is taken back is not the one it has");
            _onlyShown = true;
        }

        // 「拍照提前半小时集合」, "20 min early for that one", read as a reminder: nobody asked to be reminded, so it is earlier
        if (alone && ChReminds.Match(one) is { Success: true } reminds && !ChRemindSaid.IsMatch(said) && Regex.IsMatch(said, @"提前|提早|早|\bearl(?:y|ier)\b", Loose) && known.FirstOrDefault(n => reminds.Groups["x"].Value.Trim().Equals(n, StringComparison.OrdinalIgnoreCase)) is { } itself)
            return chinese ? $"把{itself}提前{reminds.Groups["n"].Value.Trim()}。" : $"Move {itself} {reminds.Groups["n"].Value.Trim()} earlier.";
        // "i babysit till 7 sat", and then "and can start later too, 3": the end was said a sentence ago, and stays
        if (alone && !chinese && ChMovesTo.Match(one) is { Success: true } starts9 && ChStartsSaid.IsMatch(said) && _talkSoFar.Count > 0 && ChTillSaid.Match(_talkSoFar[^1].Said) is { Success: true } tillSaid && _talkSoFar[^1].Answer.Contains(starts9.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)
            && !Regex.IsMatch(said, @"\b(?:end|finish|same|whole|all)\w*\b", Loose)) return $"Move {starts9.Groups["x"].Value.Trim()} to {starts9.Groups["h"].Value.Trim()}-{tillSaid.Groups["h"].Value.Trim()}.";
        // "Mark Dentist on the 28th as done."
        if (ChDoneOn.Match(one) is { Success: true } doneOn && lines.Count(l => l.Name.Equals(doneOn.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) == 1) return $"Mark {doneOn.Groups["x"].Value.Trim()} as done.";
        // "Drop the card boardgames night at Bella's.", 「不要去去看展这张卡片了。」: the card is called a little otherwise
        if (ChDropCard.Match(one) is { Success: true } dropped && lines.Where(l => l.Card).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } cards9 && dropped.Groups["x"].Value.Trim() is var asWritten && !cards9.Any(n => n.Equals(asWritten, StringComparison.OrdinalIgnoreCase) || asWritten.EndsWith("的" + n, StringComparison.Ordinal))
            && NearlyCalled(asWritten, cards9) is { } card9) return chinese ? $"不要{card9}这张卡片了。" : $"Drop the card {card9}{dropped.Groups["on"].Value}.";
        // 「周五那次不要了」, written as 「删掉周五的练口语。」: only its card is there, so the card is dropped
        if (ChDrops.Match(one) is { Success: true } drops && known.FirstOrDefault(n => drops.Groups["r"].Value.Contains(n, StringComparison.OrdinalIgnoreCase)) is { } goes1 && drops.Groups["r"].Value.Replace(goes1, " ", StringComparison.OrdinalIgnoreCase) is var beside2 && AkDaysOf(beside2) is { Count: < 2 } goesOn
            && (goesOn.Count == 1 || Regex.Replace(beside2, @"\b(?:the|my|card)\b|[\s\p{P}的]+", string.Empty, Loose).Length == 0)
            && lines.Where(l => l.Name.Equals(goes1, StringComparison.OrdinalIgnoreCase) && (goesOn.Count == 0 || l.Day?.Date == goesOn[0].Date)).ToList() is { Count: > 0 } those && those.All(l => l.Card))
            return chinese ? $"不要{drops.Groups["r"].Value.Trim()}这张卡片了。" : $"Drop the card {goes1}{(goesOn.Count == 1 ? " on " + DayText(goesOn[0], true) : string.Empty)}.";
        // "Make Improv club end an hour earlier."
        if (Edge(one) is { End: true } ends1) return chinese ? $"把{ends1.Name}{(ends1.By < TimeSpan.Zero ? "缩短" : "延长")}{ChEdge.Match(one).Groups["n"].Value.Trim()}。" : $"Make {ends1.Name}{ends1.On} {ChEdge.Match(one).Groups["n"].Value.Trim()} {(ends1.By < TimeSpan.Zero ? "shorter" : "longer")}.";
        if (!chinese)
        {
            // the name of a thing stays as it is
            var whole = known.FirstOrDefault(n => one.Contains(n, StringComparison.OrdinalIgnoreCase));
            var after = whole is null ? 0 : one.IndexOf(whole, StringComparison.OrdinalIgnoreCase) + whole.Length;
            one = one[..after] + HoursInFigures(one[after..]);
            // "Add Lab safety quiz tonight at 9, half an hour."
            if (ChAddLong.Match(one) is { Success: true } lasts) one = $"{lasts.Groups["a"].Value} for {lasts.Groups["n"].Value}.";
            if (ChLeadOn.Match(one) is { Success: true } lead && lines.Count(l => l.Name.Equals(lead.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) == 1) return lead.Groups["a"].Value + ".";
        }
        else
        {
            // 「图书馆勤工俭学提前半小时。」, 「把X改到五点，到八点。」
            if (!one.StartsWith('把') && ChNoBa.Match(one) is { Success: true } bare && known.Any(n => n.Equals(bare.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase))) one = "把" + bare.Groups["x"].Value.Trim() + Regex.Replace(bare.Groups["r"].Value, "^提早", "提前");
            one = Regex.Replace(one, "(?<=^把.+?改到[^，。]*[点半刻分])，到(?=[^，。]*[点半刻分]。?$)", "到");
        }

        // 「支教培训（1月27日 周三）的地点写图书馆。」: the day in front of the name
        if (ChDayBehind.Match(one) is { Success: true } behind && known.FirstOrDefault(n => behind.Groups["n"].Value.EndsWith(n, StringComparison.OrdinalIgnoreCase)) is { } ofName)
        {
            var lead1 = behind.Groups["a"].Value + behind.Groups["n"].Value[..^ofName.Length];
            one = chinese ? $"{lead1}{behind.Groups["d"].Value}的{ofName}{behind.Groups["b"].Value}" : $"{lead1}{ofName} on {behind.Groups["d"].Value}{behind.Groups["b"].Value}";
        }

        // 「今天那节课老师说线上」, written without its day while there are two of that name: the one of the day that was said
        if (!Regex.IsMatch(one, @"^(?:add|when|is|where|how|what|make\s+a\s+study)\b|^加", Loose) && AkDaysOf(one).Count == 0 && AkDaysOf(said) is [var saidOn] && known.FirstOrDefault(n => one.Contains(n, StringComparison.OrdinalIgnoreCase)) is { } two2
            && lines.Where(l => !l.Card && l.Day is not null && l.Name.Equals(two2, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is { Count: > 1 } ofTwo2 && ofTwo2.Contains(saidOn.Date) && one.IndexOf(two2, StringComparison.OrdinalIgnoreCase) is var at2)
            one = chinese ? one.Insert(at2, DayText(saidOn, false) + "的") : one.Insert(at2 + two2.Length, " on " + DayText(saidOn, true));
        // 「career expo 我只去半天就好了」: until when is asked, and it is no name
        if (ChHalfDay.Match(one) is { Success: true } half1) return $"把{half1.Groups["x"].Value.Trim()}改一下时间。";
        // "sam wants to do dinner instead", read as a new name: nobody spoke of a name
        if (ChRenames.Match(one) is { Success: true } renames && !ChNaming.IsMatch(said) && Regex.IsMatch(renames.Groups["t"].Value, @"^(?:dinner|lunch|breakfast|brunch|supper|晚饭|晚餐|午饭|午餐|早饭|早餐|半天|全天)$", Loose)
            && !(lines.FirstOrDefault(l => l.Start is not null && l.Name.Equals(renames.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase))?.Start is { } sits && FbMealHour(renames.Groups["t"].Value, sits))) return chinese ? $"把{renames.Groups["x"].Value.Trim()}改一下时间。" : $"Move {renames.Groups["x"].Value.Trim()}.";
        // "putri has fever, we study another day": on which, is asked
        if (ChOneDayOn.Match(one) is { Success: true } nextDay && ChAnotherDay.IsMatch(said)) return chinese ? $"把{nextDay.Groups["x"].Value.Trim()}改一下时间。" : $"Move {nextDay.Groups["x"].Value.Trim()}.";
        // "same end", written with an hour of its own: the end it has
        if (alone && ChEndOnly.Match(one) is { Success: true } sameEnd && ChEndStays.IsMatch(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && IntentFrame.AllTimes(said).Count == 0
            && (known.FirstOrDefault(n => sameEnd.Groups["x"].Value.Trim().EndsWith(n, StringComparison.OrdinalIgnoreCase)) ?? sameEnd.Groups["x"].Value.Trim()) is var ofIt9
            && (WasUntil(ofIt9) ?? (lines.Where(l => l.Name.Equals(ofIt9, StringComparison.OrdinalIgnoreCase) && !l.Card).Select(l => l.End).Distinct().ToList() is [{ } its9] ? its9 : null)) is { } stays)
            return chinese ? $"把{sameEnd.Groups["x"].Value.Trim()}的结束时间改到{stays.ToString("HH:mm", CultureInfo.InvariantCulture)}。" : $"Make {sameEnd.Groups["x"].Value.Trim()} end at {stays.ToString("HH:mm", CultureInfo.InvariantCulture)}.";

        // 「删掉明早八点的课。」, "Move the 10 o'clock one to 11.": the thing that begins at that hour
        if ((chinese ? ChByHourZh : ChByHourEn).Match(one) is { Success: true } hours && ClockSaid(hours.Groups["h"].Value) is { } begins)
        {
            var dayWords = chinese ? hours.Groups["d"].Value + Regex.Match(hours.Groups["h"].Value, "^(?:明早|明晚|今早|今晚)").Value : hours.Groups["d1"].Value + hours.Groups["d2"].Value;
            var onDays = dayWords.Length > 0 ? AkDaysOf(dayWords) : [];
            if ((dayWords.Length == 0 || onDays.Count == 1) && lines.Where(l => l.Start is { } st && Alike(st, begins) && l.Day is { } d1 && (onDays.Count == 0 || d1.Date == onDays[0].Date)).Select(l => l.Name).Distinct().ToList() is [var its1])
                one = hours.Groups["v"].Value + (chinese ? string.Empty : " ") + its1 + (hours.Groups["r"].Value.Trim() is { Length: > 1 } rest ? (chinese ? string.Empty : " ") + rest : chinese ? "。" : ".");
        }

        // "my tutor wants to see me half an hour earlier", written as "30 minutes longer"; 「然后结束也早半小时」, written as the whole of it earlier
        if (alone || read1Shift(one))
        {
            if (ChMakeLonger.Match(one) is { Success: true } longer && !ChLongSaid.IsMatch(said) && (ChEarlierSaid.IsMatch(said) != ChLaterSaid.IsMatch(said)) && (!ChEndSaid.IsMatch(said) || ChStartShifts.IsMatch(said)))
                return chinese ? $"把{longer.Groups["x"].Value.Trim()}{(ChEarlierSaid.IsMatch(said) ? "提前" : "推迟")}{longer.Groups["n"].Value.Trim()}。" : $"Move {longer.Groups["x"].Value.Trim()}{longer.Groups["on"].Value} {longer.Groups["n"].Value.Trim()} {(ChEarlierSaid.IsMatch(said) ? "earlier" : "later")}.";
            if (ChShiftWhole.Match(one) is { Success: true } shifted && ChOnlyEndShifts.IsMatch(said) && !ChStartShifts.IsMatch(said))
            {
                var less = Regex.IsMatch(shifted.Groups["d"].Value, "earlier|提|前", Loose);
                return chinese ? $"把{shifted.Groups["x"].Value.Trim()}{(less ? "缩短" : "延长")}{shifted.Groups["n"].Value.Trim()}。" : $"Make {shifted.Groups["x"].Value.Trim()}{shifted.Groups["on"].Value} {shifted.Groups["n"].Value.Trim()} {(less ? "shorter" : "longer")}.";
            }
        }

        // "phone shop has a free place today 12.30, i take that", with the repair there on another day
        if (alone && ChFreePlace.IsMatch(said) && ChAddOn.Match(one) is { Success: true } again && lines.Where(l => l.Name.Equals(again.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && l.Start is not null && !l.Card).ToList() is [var there])
            one = chinese ? $"把{there.Name}改到{again.Groups["w"].Value.Trim()}。" : $"Move {there.Name} to {Regex.Replace(again.Groups["w"].Value.Trim(), @"^(?:on|at)\s+", string.Empty, Loose)}.";
        if ((chinese ? ChMoveZh : ChMoveEn).Match(one) is not { Success: true } moved) return one;
        var (name, to) = (moved.Groups["x"].Value.Trim(), moved.Groups["h"].Value.Trim());
        var its = lines.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        var hourOnly = (chinese ? ChOnlyHourZh : ChOnlyHour).IsMatch(to);
        if (hourOnly && its.Count > 0 && its.All(MeantTaskLine) && CardOf(name) is { } waits2) return one.Remove(moved.Groups["x"].Index, moved.Groups["x"].Length).Insert(moved.Groups["x"].Index, waits2);
        // 「搬家上午能搞完的吧那就两点」: that one is over by then, and two o'clock is for the thing the talk was of
        if (alone && hourOnly && said.IndexOf(name, StringComparison.OrdinalIgnoreCase) is >= 0 and var stands && ChOverByThen.Match(said, stands) is { Success: true } over && over.Index - stands - name.Length <= 8 && said[(over.Index + over.Length)..] is { Length: > 1 } behind9 && (IntentFrame.AllTimes(behind9).Count > 0 || BareHourIn(behind9) is not null))
        {
            var talkedOf = _talkSoFar.Count > 0 ? known.Where(n => !n.Equals(name, StringComparison.OrdinalIgnoreCase) && _talkSoFar[^1].Answer.Contains(FrameMessages.Shown(n), StringComparison.OrdinalIgnoreCase)).ToList() : [];
            return talkedOf is [var other9] ? chinese ? $"把{other9}改到{to}。" : $"Move {other9} to {to}." : chinese ? $"把{name}改一下时间。" : $"Move {name}.";
        }

        // "the bank rang they can only do the next day": the day after the one it is on
        if (ChNextDay.IsMatch(said) && !ChTomorrow.IsMatch(said) && ChTomorrow.IsMatch(to) && its is [{ Day: { } onDay }])
            return chinese ? $"把{name}改到{DayText(onDay.AddDays(1), false)}{ChTomorrow.Replace(to, string.Empty).Trim()}。" : $"Move {name} to {DayText(onDay.AddDays(1), true)}{(ChTomorrow.Replace(to, string.Empty).Trim() is { Length: > 0 } rest1 ? " " + rest1 : string.Empty)}.";
        // "rehearsal need to be earlier, two ppl have class at 4": four is the hour of the class
        if (alone && hourOnly && !chinese && (ChEarlierSaid.IsMatch(said) || ChLaterSaid.IsMatch(said)) && MinutesSaid(said) is null && ChReasonHour.Matches(said).Select(m => m.Groups["h"].Value.Trim()).ToList() is { Count: > 0 } reasons && ClockSaid(to) is { } newHour && reasons.Any(h => ClockSaid(h) is { } c && Alike(c, newHour))
            && ChReasonHour.Replace(said, " ") is var without && !IntentFrame.AllTimes(without).Any() && BareHourIn(without) is null)
            return $"Move {name} {(ChEarlierSaid.IsMatch(said) ? "earlier" : "later")}.";
        // "to next week": the same weekday of it
        if (ChNextWeek.IsMatch(to) && its.Select(l => l.Day).Where(d => d is not null).Distinct().ToList() is [{ } day])
        {
            // written as a date: said on a Friday, "next Tuesday" is the one of next week, where the thing may stand already ("he says the group meeting goes to next week")
            var today9 = FrameClock().Date;
            var inWeek = today9.AddDays(7 - ((int)today9.DayOfWeek + 6) % 7 + ((int)day.DayOfWeek + 6) % 7);
            if (inWeek == day.Date) inWeek = day.Date.AddDays(7);
            return chinese ? $"把{name}改到{DayText(inWeek, false)}。" : $"Move {name} to {DayText(inWeek, true)}.";
        }
        if (hourOnly && its.Count > 0 && its.All(l => l.Start is not null))
        {
            bool Same(string hour) => ClockSaid(hour) is { } a && ClockSaid(to) is { } b && Alike(a, b);
            var tills = (chinese ? ChTillZh : ChTill).Matches(said).Select(m => m.Groups["h"].Value.Trim()).ToList();
            if (alone && !ChNotTill.IsMatch(said) && !(NwReader && ShiftSaid(said) is not null) && tills.Any(Same)) return chinese ? $"把{name}的结束时间改到{to}。" : $"Make {name} end at {Regex.Replace(to, @"^at\s+", string.Empty, Loose)}.";
            if (alone && ChEndStays.IsMatch(said) && its.Select(l => l.End).Distinct().ToList() is [{ } end] && ClockSaid(to) is { } newStart)
            {
                // "bumped to half one but it still finishes the same time", of 13:00 to 17:00: half past one in the afternoon
                if (!Regex.IsMatch(to, @"[ap]\.?m\b|早|上午|凌晨", Loose) && newStart.AddHours(12) is var later && later.Hour >= 12 && later < end) newStart = later;
                var stretch = $"{newStart.ToString("HH:mm", CultureInfo.InvariantCulture)}{(chinese ? "到" : "-")}{end.ToString("HH:mm", CultureInfo.InvariantCulture)}";
                return chinese ? $"把{name}改到{stretch}。" : $"Move {name} to {stretch}.";
            }
        }

        // "instructor can't do the saturday one, he said sunday 10": two of that name, and the other day that was said tells which
        if (!moved.Groups["on"].Success && its.Where(l => l.Day is not null).Select(l => l.Day!.Value.Date).Distinct().ToList() is { Count: > 1 } on && AkDaysOf(to) is { Count: <= 1 } goes)
        {
            var other = AkDaysOf(said).Select(d => d.Date).Where(d => on.Contains(d) && !goes.Select(g => g.Date).Contains(d)).Distinct().ToList();
            if (other is [var from] && (goes.Count == 1 || AkDaysOf(said).Select(d => d.Date).Distinct().Count() == 1 && hourOnly))
                return chinese ? $"把{DayText(from, false)}的{name}改到{to}。" : $"Move {name} on {DayText(from, true)} to {to}.";
        }

        return one;

        string? CardOf(string task) => lines.Any(l => l.Name.Equals(task, StringComparison.OrdinalIgnoreCase) && MeantTaskLine(l) && !l.Card)
            && lines.Where(l => l.Card && l.Start is not null && !l.Name.Equals(task, StringComparison.OrdinalIgnoreCase) && l.Name.Contains(task, StringComparison.OrdinalIgnoreCase)).Select(l => l.Name).Distinct().ToList() is [var card] ? card : null;
        // the end it had before the change the last answer told of: "(it was Thu 25 Feb, 16:00–18:00)", 「（原来是 … 16:30–18:30）」
        TimeOnly? WasUntil(string thing) => _talkSoFar.Count > 0 && _talkSoFar[^1].Answer is { } told9 && told9.Contains(FrameMessages.Shown(thing), StringComparison.OrdinalIgnoreCase)
            && Regex.Match(told9, @"(?:it\s+was|原来是)[^()（）]*?\d{2}:\d{2}[–-](?<e>\d{2}:\d{2})", Loose) is { Success: true } was9 && TimeOnly.TryParse(was9.Groups["e"].Value, CultureInfo.InvariantCulture, out var until9) ? until9 : null;
        // "Make Personal tutor 30 minutes longer. // Set the place of Personal tutor to twenty two.": the other sentence is of the place
        static bool read1Shift(string s) => ChMakeLonger.IsMatch(s) || ChShiftWhole.IsMatch(s);
    }
}
