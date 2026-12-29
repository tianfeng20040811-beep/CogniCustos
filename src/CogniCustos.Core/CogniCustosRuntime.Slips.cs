using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26, the eighth lot of long talks: "the dentist one, can it be later?" and "like 11" had no answer, "add pick up mum at 3" said while the day of something else was asked got that question
/// three times over, 「到凌晨一点」 of a party at nine in the evening moved it to one in the morning, and "write him an email then" became a letter that said "Then."
/// </summary>
public sealed partial class CogniCustosRuntime
{
    // the one day a remark named: "my mum is coming on Saturday"; the last "how do I change …?"; what is told to be left out when something new came in between
    private (DateTime Day, int Turn)? _saidDay;
    private (string Verb, int Turn)? _howAsked;
    private (string Name, int Turn)? _putAway;

    /// <summary>What the program itself answered last, for 「什么意思」 behind it.</summary>
    private (string Text, int Turn)? _lastTold;

    private void ForgetSlips()
    {
        (_saidDay, _howAsked, _putAway, _twoTimes, _lastTold) = (null, null, null, null, null);
        ForgetTalkPlain();
    }

    /// <summary>The two times that were named for one thing: the next sentence chooses one of them.</summary>
    private (string Name, string A, string B, string Best, int Turn)? _twoTimes;

    // "ok wednesday then", 「那就周四吧」, "let's go with the first one": without what goes round the choice
    private static readonly Regex
        SlPickLead = new(@"^\s*(?:(?:ok(?:ay)?|then|so|yes|well|hmm+|let['’]?s|go\s+with|do|make\s+it|move\s+it|to|on|at|i['’]?ll|take|pick|choose|prefer|i\s+(?:prefer|think|choose))[,\s]+)+|(?:\s+(?:then|please|pls|is\s+(?:better|fine|good|ok(?:ay)?)|works))+\s*[.!]*\s*$|^(?:那么?|就|还是|选|改到|挪到|改成|用|定|我选|[，,\s])+|(?:吧|好了|就行|好一点|好|比较好)+[。！!\s]*$|[.!。！]+$", Loose),
        SlOneIsOut = new(@"^\s*(?:(?:ok(?:ay)?|well|hmm+|oh|sorry|but|no)[,\s]+)*(?:(?:i|we|they|he|she|my\s+\w+)\s+(?:can['’]?t|cannot|can\s+not|couldn['’]?t|(?:am|are|is|['’]m|['’]re)\s+(?:busy|not\s+free|away))(?:\s+(?:do|make(?:\s+it)?|come))?\s+(?:on\s+|at\s+)?(?<a>[^,.?!\n]{1,24}?)|not\s+(?:on\s+|at\s+)?(?<a>[^,.?!\n]{1,24}?)|(?<a>[^,.?!\n]{1,24}?)\s+(?:is\s+(?:not\s+(?:possible|good|ok(?:ay)?|free)|bad|out|too\s+(?:late|early|full)|full|busy)|does(?:n['’]?t|\s+not)\s+work|won['’]?t\s+work|isn['’]?t\s+(?:possible|good|ok(?:ay)?|free)))\s*[.!]*\s*$|"
            + @"^(?:那|可是|但是?|不过|我们?|他们?|她们?|大家|[，,\s])*(?:不(?:要|是|能)?(?<a>(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[日号])|(?<a>[^，,。？?！!\n]{1,14}?)(?:我|我们|大家)?(?:不行|不可以|不方便|不合适|没空|没时间|来不了|去不了|有事|太早|太晚|太赶|满了|不好))(?:了|啊|吧|的)?[。！!\s]*$", Loose),
        SlEitherIsFine = new(@"^\s*(?:(?:ok(?:ay)?|well|hmm+|oh)[,\s]+)*(?:whichever\s+(?:one\s+)?(?:is\s+(?:free|better|earlier|empty)|works(?:\s+better)?|has\s+(?:more\s+)?(?:time|nothing))|the\s+(?:free|empty)\s+one|either(?:\s+(?:one|way))?(?:\s+(?:is|are)\s+(?:fine|ok(?:ay)?|good)|\s+works)?|both\s+(?:are\s+)?(?:fine|ok(?:ay)?|good|work)|you\s+(?:choose|pick|decide)|(?:i\s+)?don['’]?t\s+mind|whichever|any)\s*[.!]*\s*$|^(?:都行|都可以|都好|哪个都行|哪个(?:有空|没事|合适|方便|行|好|空)(?:就)?(?:选|用|定|改)?(?:到)?哪个|有空的那个|空的那个|随便|你(?:来)?(?:定|选|决定)|无所谓)(?:吧|啊)?[。！!\s]*$", Loose),
        SlNeither = new(@"^\s*(?:(?:ok(?:ay)?|well|hmm+|oh|no)[,\s]+)*(?:neither(?:\s+(?:one|works?|is\s+good))?|none(?:\s+of\s+(?:them|those|these))?(?:\s+works?)?)\s*[.!]*\s*$|^(?:这?两个|[^，,。？?！!\n]{2,14})?都(?:不行|不好|不可以|不合适|不要|不方便)(?:啊|吧|了)?[。！!\s]*$", Loose),
        SlOfThatDay = new(@"^(?:那么?|哦|嗯|[，,\s])*(?<d>今天|明天|后天|大后天|(?:下|这)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[号日])的(?:那[个节次堂场])?(?:还是|也|就|仍然|照样)*(?<h>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻)?)(?:吧|啊|呢|了|哦|咯)*[。！!\s]*$", RegexOptions.CultureInvariant),
        SlWhatOf = new(@"^\s*(?:(?:and|or|ok(?:ay)?|hmm+)[,\s]+)*(?:what|how)\s+about\s+(?<a>[^,.?!\n]{1,30}?)\s*\?*\s*$|^(?:那么?|要不|或者|[，,\s])*(?<a>[^，,。？?！!\n]{1,14}?)(?:呢|怎么样|行吗|可以吗)[？?。\s]*$", Loose),
        SlFirstTwo = new(@"^(?:the\s+)?(?:first|former|earlier|1st)(?:\s+(?:one|time|day))?$|^(?:第一|前一?|前面那?)(?:个|天)?$|^前者$", Loose), SlSecondTwo = new(@"^(?:the\s+)?(?:second|latter|later|last|2nd|other)(?:\s+(?:one|time|day))?$|^(?:第二|后一?|后面那?)(?:个|天)?$|^后者$", Loose);

    /// <summary>The one of the choices that the words name: "wednesday", 「四点」, "the first one"; null when they name neither or both.</summary>
    private static string? SlPicked(string said, string a, string b)
    {
        var word = said.Trim();
        for (var i = 0; i < 4 && SlPickLead.Replace(word, string.Empty) is var less && less != word && less.Trim().Length > 0; i++) word = less.Trim();
        if (SlFirstTwo.IsMatch(word)) return a;
        if (SlSecondTwo.IsMatch(word)) return b;
        static string Core(string s) => Regex.Replace(s, @"\s+|\b(?:on|at|in|the)\b", string.Empty, Loose).ToLowerInvariant();
        var (w, first, second) = (Core(word), Core(a), Core(b));
        if (w.Length == 0) return null;
        bool In(string whole) => whole == w || Regex.IsMatch(whole, (char.IsDigit(w[0]) ? @"(?<!\d)" : string.Empty) + Regex.Escape(w) + (char.IsDigit(w[^1]) ? @"(?!\d)" : string.Empty), RegexOptions.CultureInvariant);
        return (In(first), In(second)) switch { (true, false) => a, (false, true) => b, _ => null };
    }

    private const string SlLeadEn = @"^\s*(?:(?:and|so|ok(?:ay)?|oh|then|also|well|hmm+|hey|but|btw|right|please|pls)[,\s]+)*", SlLeadZh = @"^(?:那么?|然后|对了|还有|好的?|嗯|哦|再|请|请问|[，,\s])*";

    private static readonly Regex
        SlOneEn = new(@"^\s*(?:(?:and|so|ok(?:ay)?|oh|for|about)[,\s]+)*(?:the\s+|my\s+|that\s+)?(?<x>[^,.?!\n]{2,30}?)\s+(?:one|thing)\s*[,:-]\s*(?<r>[^\n]{4,80})$", Loose),
        SlOneZh = new(SlLeadZh + @"(?<x>[^，,。？?！!\n]{1,10}?)(?:那|这)(?:一)?(?:个|件事?|场|节|条|次)[，,\s]*(?<r>[^\n]{2,40})$", RegexOptions.CultureInvariant),
        SlComes = new(@"\b(?:coming|comes?|visit(?:s|ing)?|arriv(?:es?|ing)|over|in\s+town|here|back|birthday|going|off|free|trip|party|holiday|staying|flying|landing)\b|来|过来|到|回|生日|放假|休息|不上课|没课|聚|有空", Loose),
        SlOver = new(@"\b(?:was|were|had|did|went|came|got|last|yesterday|ago)\b|了(?![^，,。]{0,3}(?:来|到))|昨|前天|上(?:个|一)?(?:周|星期|礼拜|月)|刚才|刚刚", Loose),
        SlThey = new(@"^\s*(?:(?:and|so|but|ok(?:ay)?|oh|well)[,\s]+)*(?:he|she|they|(?:my|his|her|their|our)\s+(?:mum|mom|mother|dad|father|parents|brother|sister|friends?|cousin|aunt|uncle|grandma|grandpa|grandparents|roommate|housemate|boyfriend|girlfriend|train|flight|bus|plane))\s+(?!and\b|with\b)[a-z]+", Loose),
        SlPronoun = new(@"^(?:it|that|this|them|these|those|one|him|her|me|us|something|anything)\b|^(?:它|这个|那个|这些|那些|他|她)", Loose),
        SlAlsoThing = new(@"^\s*(?:(?:and|then|also|plus)\s+)+|^(?:还有|另外|然后|再)", Loose),
        // "so leave the house at 6", while it is asked whether the weigh in at 7 is in the morning
        SlSoVerb = new(@"^\s*so\s+(?:(?:i|we)\s+)?(?:(?:need|have|want|gotta|must|should)\s+(?:to\s+)?)?(?:leave|pick|drop|call|meet|buy|get\s+(?:up|there|the|my)|wake|go|eat|cook|pack|print|send|set\s+up)\b(?!\s+(?:it|that|for)\b).*\b(?:at|by|around)\s+\d", Loose),
        SlMakesIt = new(@"^\s*(?:(?:and|then|also|plus)\s+)*(?:make|let|keep|have|put|set|change|move|it|that|until|till|for|at|from|to|in|on|with|the\s+(?:place|time|end))\b", Loose),
        SlNoName = new(@"^(?:在|和|跟|与|带|到|去|从|给|要|是|就|大概|可以|差不多|左右|开始|见面?|结束|吧|好)", RegexOptions.CultureInvariant),
        SlWriteThen = new(@"^(?<a>\s*(?:(?:can|could)\s+you\s+|please\s+|help\s+me\s+(?:to\s+)?)*(?:write|draft|compose|reply|email|text|message|send)\b[^\n]{2,60}?)(?:[,\s]+(?:then|now|please|pls|plz|thanks|thank\s+you|for\s+me|too|instead))+\s*[.!?]*\s*$", Loose),
        SlLeadAlone = new(SlLeadEn + @"(?:can\s+you\s+|could\s+you\s+|please\s+)?(?:remind|notify|alert|tell|warn)\s+me\s+(?<l>(?:an?|one|two|half\s+an|\d{1,3})\s*(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\s+(?:before(?:hand)?|earlier|in\s+advance|ahead)|the\s+(?:day|night|evening)\s+before)(?:\s+(?:it|that|then|please|instead|every\s*(?:thing|time)|each\s+(?:one|time)|all\s+of\s+them))*\s*[.!?]*\s*$|" + SlLeadZh + @"(?:都|全部)?(?:要|能|可以)?(?<l>提前\s*(?:半个?|一个?|两个?|\d{1,3}\s*个?|十五|三十|五|十|一|两|三|几)\s*(?:小时|钟头|分钟|天|周|星期))(?:就|再)?提醒(?:一下)?我?(?:一下|一声)?(?:吧|吗|就行)?[？?。！!\s]*$", Loose),
        SlToHandIn = new(@"^(?:那么?|所以|[，,\s])*(?:我)?(?:还)?(?:要|得|该|需要)(?:交|做|还|完成)的(?:东西|作业|任务|事)?(?:还)?(?:有|是)(?:哪些|什么|啥)(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlWhenVerb = new(@"^(?:那么?|所以|[，,\s])*(?:什么时候|啥时候|哪一?天|几号|周几|几点)(?:要|得|该|能|去)?(?:还|交|去|开始|开|考|见|上|打|截止|到期)(?:啊|呢|来着)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlCanMiss = new(@"^(?:那么?|[，,\s])*(?<d>(?:这|下|下下)?个?(?:周|星期|礼拜)(?:[一二三四五六日天])?|今天|明天|后天|这几天)(?:我)?(?:还)?有(?:什么|哪些|啥)(?:事|安排|课|会)?(?:是)?(?:可以|能)(?:不去|推掉|不参加|取消|推迟|翘掉?|跳过)(?:的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlStyle = new(@"^\s*(?:(?:and|now|then|ok(?:ay)?|but)[,\s]+)*(?:make\s+it\s+)?(?:a\s+(?:bit|little)\s+)?(?:(?:more\s+)?(?:short(?:er)?|long(?:er)?|polite(?:r)?|formal|casual|friendly|simple(?:r)?))\s*[.!]*\s*$|^(?:再|更|那|[，,\s])*(?:短|长|客气|正式|随意|简单|礼貌)(?:一?点儿?|一些|些)(?:吧)?[。！!\s]*$", Loose),
        SlAboutHour = new(@"^\s*(?:like|say|maybe|around|about|roughly|approximately|probably|perhaps)\s+(?=\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?(?:\s+or\s+so)?\s*[.!]*\s*$)|\s+or\s+so\s*[.!]*\s*$", Loose),
        SlAboutHourZh = new(@"(?<=[点半钟刻分])(?:左右|前后|上下|差不多|的样子|吧)+[。！!\s]*$|^(?:大概|差不多|大约|可能|估计)(?=.{0,4}[点:：])", RegexOptions.CultureInvariant),
        SlWorthThat = new(SlLeadEn + @"(?:how\s+(?:much|many\s+marks)\s+(?:is|was|does|did)\s+(?:that|it|this)(?:\s+one)?\s+(?:worth|count(?:\s+for)?|carry)|what\s+(?:is|was)\s+(?:that|it)\s+worth)\s*\?*\s*$", Loose),
        SlWorthThatZh = new(SlLeadZh + @"(?:它|这个|那个|这次|这场)?(?:占|值|算)(?:总评|总分)?(?:的)?(?:多少|几)(?:分|%|％)?(?:来着|呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlPlanPls = new(SlLeadEn + @"(?:(?:a|an|my|new)\s+)*(?:study|revision)\s+(?:plan|schedule|timetable)(?:\s+(?:pls|plz|please|then|now|for\s+me))+\s*[.!?]*\s*$", Loose),
        SlAddEn = new(SlLeadEn + @"(?:can\s+you\s+|could\s+you\s+|i\s+(?:need|have|want)\s+to\s+)?(?:add|put(?:\s+down)?|schedule|book|set|note(?:\s+down)?|remind\s+me\s+(?:to|about))\b", Loose),
        SlAddZh = new(@"^(?:那么?|然后|再|也|帮我|请|给我|麻烦|[，,\s])*(?:加|添|记|安排|排|约|提醒我|放|定)(?:上|个|一个|一条|一下|一场|一次)?", RegexOptions.CultureInvariant),
        SlHourAtZh = new(@"(?:早上|上午|中午|下午|傍晚|晚上|凌晨)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点:：](?!都|也|儿|不)", RegexOptions.CultureInvariant),
        SlLetterThen = new(@"^(?<a>.*\b(?:write|draft|compose|send|do)\b.*\b(?:e-?mail|mail|letter|message|text|draft|note)\b)(?:\s+(?:then|now|please|pls|plz|thanks|for\s+me|instead|too))+\s*[.!?]*\s*$", Loose),
        SlSkipEn = new(SlLeadEn + @"(?:(?:can|could|may|should|shall)\s+(?:i|we)\s+(?:just\s+|maybe\s+)?(?:skip|miss|not\s+go\s+to|not\s+attend|stay\s+away\s+from|leave\s+out)|(?:do|must)\s+(?:i|we)\s+(?:really\s+|still\s+)?(?:(?:have|need)\s+to\s+)?(?:go\s+to|attend|be\s+at)|is\s+it\s+(?:ok(?:ay)?|fine|alright)\s+(?:to|if\s+i)\s+(?:skip|miss|don['’]?t\s+go\s+to)|what\s+(?:happens\s+)?if\s+i\s+(?:skip|miss|don['’]?t\s+go\s+to))\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{3,40}?)\s*\?*\s*$", Loose),
        SlSkipZh = new(SlLeadZh + @"我?(?:(?:能不能|可不可以|可以|能|想)(?:不去|不参加|不上|翘掉?|跳过|请假不去)(?:这次|那个)?(?<x>[^，,。？?！!\n]{2,12}?)|(?<x>[^，,。？?！!\n]{2,12}?)(?:我)?(?:能不能|可不可以|可以|能)(?:不去|不参加|不上|翘掉?|跳过)|(?<x>[^，,。？?！!\n]{2,12}?)(?:我)?(?:一定|必须|非)(?:要|得)?(?:去|参加|上)|(?:我)?(?:一定|必须|非)(?:要|得)?(?:去|参加|上)(?<x>[^，,。？?！!\n]{2,12}?))(?:吗|么|呢|不可)*[？?。\s]*$", RegexOptions.CultureInvariant),
        SlTellZh = new(SlLeadZh + @"(?:你|帮我|麻烦你?|替我)*(?:(?:跟|和|同|向|给)(?<who>他们|她们|大家|组员们?|同学们?|群里|小组(?:的人)?)(?:说|讲)(?:一?声|一下)?|(?:告诉|通知)(?:一下|一声)?(?<who>他们|她们|大家|组员们?|同学们?))[，,]?(?=我(?!们?(?:的)?(?:日程|安排|小组会))[^？?吗]{1,12}$)", RegexOptions.CultureInvariant),
        SlSaysTo = new(@"^(?<lead>(?:那么?|然后|对了|请|帮我|麻烦你?|替我|你|再|[，,\s])*)(?:跟|和|同|向)(?<who>他们|她们|大家|各位|组员们?|同学们?|队友们?)(?:说|讲)(?:一?声|一下)?[，,]?(?![了过好完清起到得，,？?吗]|明(?![天早晚年日]))(?=[^？?吗]{4,}$)", RegexOptions.CultureInvariant),
        SlHalfPlace = new(@"^\s*(?:(?:in\s+)?(?:the\s+)?(?<h>morning|afternoon|evening|night)|(?<h>[ap]m))[,\s]+(?<p>(?:at|in|on)\s+[^,.?!\n]{2,40}?)\s*[.!]*\s*$|^(?:是|在)?(?<h>早上|上午|中午|下午|傍晚|晚上)(?:吧|的)?[，,\s]*(?<p>(?:在|去)[^，,。？?！!\n]{2,16}?)(?:吧)?[。！!\s]*$", Loose),
        SlWithAt = new(@"^\s*(?:(?:and|then|also)\s+)*(?<w>with\s+[^,.?!\n]{2,30}?)[,\s]+(?<r>(?:at|from|on|around|about)\s+[^.?!\n]{1,30}?)\s*[.!]*\s*$|^(?:那|就|还有|[，,\s])*(?<w>(?:和|跟|与|约)[^，,。？?！!\n]{1,10}?(?:一起)?)[，,\s]*(?<r>(?:早上|上午|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点:：][^，,。？?！!\n]{0,6})[。！!\s]*$"
            + @"|^\s*(?:(?:and|then|also)\s+)*(?<r>(?:(?:at|from|around|about)\s+)?\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?(?:\s*(?:to|-|until)\s*\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?)?)[,\s]+(?<w>with\s+[^,.?!\n]{2,30}?)\s*[.!]*\s*$|^(?:那|就|还有|[，,\s])*(?<r>(?:早上|上午|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点:：](?:半|一刻|三刻|\d{1,2}分?)?)(?:吧)?[，,\s]*(?<w>(?:和|跟|与|约)[^，,。？?！!\n]{1,10}?(?:一起)?)[。！!\s]*$", Loose),
        SlTellOfEn = new(SlLeadEn + @"(?:can\s+you\s+|could\s+you\s+|please\s+)?(?:tell|let|remind|inform|update|message|text|email)\s+(?<who>(?:my|the|our)\s+(?:group|team|teammates|classmates|friends|others|guys|rest(?:\s+of\s+the\s+group)?|members)|them|everyone|everybody|(?-i:[A-Z][a-z]+))\s+(?:know\s+)?(?:(?:about|of)\s+(?:the\s+|our\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)|(?:when|what\s+(?:time|day)|on\s+(?:which|what)\s+day)\s+(?:the\s+|our\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s+(?:is|starts|begins|will\s+be|takes\s+place)(?:\s+on)?)\s*[.!?]*\s*$", Loose),
        SlTellOfZh = new(SlLeadZh + @"(?:你|帮我|麻烦你?|替我)*(?:告诉|通知|提醒|跟|和|向)(?:一下|一声)?(?<who>大家|组员们?|他们|她们|同学们?|队友们?|全组)(?:说|讲)?(?:一?声|一下)?(?<x>[^，,。？?！!\n]{2,12}?)(?:的|是|在)?(?:时间(?:和?地点)?|什么时候|啥时候|几点(?:开始)?|哪一?天|几号)(?:开|上|考)?[。？?！!\s]*$", RegexOptions.CultureInvariant),
        SlTellWhen = new(@"^(?<lead>(?:那么?|然后|对了|请|帮我|麻烦你?|替我|你|再|[，,\s])*)(?:告诉|通知)(?:一下|一声)?(?<who>大家|各位|组员们?|他们|她们|同学们?|队友们?)(?=[^，,：:？?吗]{4,40}$)", RegexOptions.CultureInvariant),
        SlNoTell = new(@"^\s*(?:(?:actually|no|nah|wait|sorry|ok(?:ay)?|oh|well|hmm+)[,.\s]+)*(?:don['’]?t\s+(?:tell|send|write|message|text|email)(?:\s+(?:them|him|her|it|anyone|anything))?|never\s*mind(?:\s+(?:the|that)\s+(?:message|text|mail|email))?|forget\s+(?:it|that|the\s+(?:message|text|mail|email)))\s*[.!]*\s*$"
            + @"|^(?:算了|还是|那|先|不|别|等等|[，,\s])*(?:别|不用|不要|不)(?:跟|和|给)?(?:他们|她们|他|她|大家|组员)?(?:说|讲|告诉|发|写|通知)(?:他们|她们|他|她|大家|组员)?(?:了|吧)*[。！!\s]*$", Loose),
        SlStillOn = new(SlLeadEn + @"what(?:['’]?s|\s+is|\s+else\s+is)\s+(?:still\s+)?(?:on|left|there|happening)(?:\s+(?:then|now|for\s+that))?\s*\?*\s*$|" + SlLeadZh + @"(?:还剩(?:下)?(?:什么|哪些|啥)|还有(?:什么|哪些)在)(?:了|呢|啊)?[？?。\s]*$", Loose),
        SlHowEn = new(@"^\s*(?:(?:hey|hi|so|and|ok(?:ay)?|please)[,\s]+)*(?<h>(?:how\s+(?:do|can|could|would|should)\s+(?:i|we|you)|how\s+to|where\s+(?:do|can)\s+(?:i|we))\s+(?:change|set(?:\s+up)?|switch|turn\s+(?:on|off)|edit|adjust|pick|choose|customi[sz]e))\s+(?:the\s+|my\s+)?[^,.?!\n]{2,40}?\s*\?*\s*$", Loose),
        SlHowZh = new(@"^(?:请问|那么?|[，,\s])*(?<h>(?:怎么|如何|怎样|在哪(?:里|儿)?)(?:才能)?(?:改|换|设置?|切换|调整?|关掉?|开启?|选))[^，,。？?！!\n]{1,14}?(?:啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlAndEn = new(@"^\s*(?:and|what\s+about|how\s+about|(?:and\s+)?(?:what|how)\s+about)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,30}?)\s*\?*\s*$", Loose),
        SlAndZh = new(@"^(?:那么?|还有|[，,\s])*(?<x>[^，,。？?！!\n]{2,10}?)(?:呢|怎么改|怎么换|怎么弄)[？?。\s]*$", RegexOptions.CultureInvariant),
        SlLongerIt = new(SlLeadEn + @"(?:(?:can|could|may)\s+(?:i|we)\s+(?:keep\s+(?:it|them)\s+(?:for\s+)?(?:a\s+(?:bit|little|few\s+(?:more\s+)?days|week)\s*)?(?:longer|more)?|renew\s+(?:it|them)|return\s+(?:it|them)\s+(?:a\s+(?:bit|little)\s+)?late(?:r)?|borrow\s+(?:it|them)\s+(?:for\s+)?longer))\s*\?*\s*$"
            + "|" + SlLeadZh + @"(?:我)?(?:能不能|可不可以|可以|能)?(?:再|多|晚)?(?:续借|多借|再借|晚还|晚点还|晚(?:几|两|一)天还|多留|续)(?:一?下|几天|两天|一周|一阵子|一?点)?(?:吗|么|不)?[？?。\s]*$", Loose),
        SlRemindDay = new(SlLeadEn + @"remind\s+me\s+(?:again\s+)?(?<w>(?:on|this|next|tomorrow|tonight|in\s+the|the\s+(?:day|night|evening|morning)\s+before\b(?!\s+the))\b[^,.?!\n]{0,40}?)\s*[.!]*\s*$", Loose),
        SlRemindDayZh = new(SlLeadZh + @"(?<w>(?:今天|今晚|明天|明晚|后天|(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}\s*(?:号|日)|\d{1,2}月\d{1,2}[日号])(?:早上|上午|中午|下午|傍晚|晚上)?(?:(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点半?)?)(?:再)?提醒(?:一下)?我(?:一下)?(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        SlKeepCard = new(@"^\s*(?:(?:oh|no|nah|wait|actually|sorry|ok(?:ay)?|hold\s+on|stop|well)[,.!\s]+)*(?:keep\s+(?:it|that|the\s+card)|don['’]?t\s+(?:cancel|drop|delete|remove)(?:\s+(?:it|that))?|leave\s+it(?:\s+(?:there|in))?|i\s+(?:still\s+)?want\s+(?:to\s+keep\s+)?it)(?:\s+(?:then|please|after\s+all))*\s*[.!]*\s*$"
            + @"|^(?:等等|等一下|等下|不|哦|啊|先|还是|别|不对|[，,\s])*(?:别|不|先别|不要|先不)(?:取消|撤|撤掉|删|删掉|去掉)(?:它|了|吧)*[。！!\s]*$|^(?:等等|等一下|等下|不|哦|还是|先|[，,\s])*(?:留着|保留|留下)(?:它|吧|好了)*[。！!\s]*$", Loose),
        SlLeadCan = new(SlLeadEn + @"(?:can|could|will|would)\s+(?:it|you|the\s+(?:app|program|reminders?))\s+(?:also\s+)?(?:remind|notify|alert|tell)\s+me\s+(?<l>(?:\d{1,3}|an?|half\s+an|one|two|five|ten|fifteen|twenty|thirty)\s*(?:minutes?|mins?|hours?|hrs?))\s+(?:before(?:hand)?|earlier|early|ahead|in\s+advance)\s*\?*\s*$|"
            + SlLeadZh + @"(?:你|它|程序|软件)?(?:能不能|可不可以|可以|能)(?<l>提前[\d一两二三四五六七八九十半]+个?半?(?:分钟|小时|钟头))(?:就)?(?:提醒|通知|叫)(?:一下)?(?:我)?(?:一下)?(?:吗|么|不|嘛)?[？?。\s]*$", Loose),
        SlStartPlan = new(SlLeadEn + @"(?:when|which\s+day|what\s+day)\s+(?:does|do|will)\s+(?:it|the\s+plan|i)\s+(?:start|begin)\s*\?*\s*$|" + SlLeadZh + @"(?:从)?(?:哪一?天|什么时候|几号|周几)(?:开始|起)(?:学|复习)?(?:啊|呢)?[？?。\s]*$", Loose),
        SlTogether = new(SlLeadEn + @"(?:what\s+about\s+)?(?!(?:how|what|when|which|is|are|do|does)\b)(?:the\s+)?(?<a>[a-z][a-z0-9 -]{2,24}?)\s+(?:and|plus|\+)\s+(?:the\s+)?(?<b>[a-z][a-z0-9 -]{2,24}?)\s+(?:together|combined|in\s+total|altogether|in\s+all)\s*\?*\s*$", Loose),
        SlNotIn = new(SlLeadEn + @"what\s+(?:happens\s+|will\s+happen\s+)?if\s+i\s+(?:miss|forget(?:\s+to\s+hand\s+in)?|don['’]?t\s+(?:hand\s+in|submit|do|finish))\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,30}?)(?:\s+(?:on\s+time|in\s+time|deadline))?\s*\?*\s*$", Loose),
        SlNotInZh = new(SlLeadZh + @"(?:要是|如果|万一)?(?:我)?(?<x>[^，,。？?！!\n]{2,10}?)(?:没有?|不|忘了?)(?:按时|准时|及时)?交(?:上去)?(?:了|的话)*[，,]?(?:会|是)?(?:怎么样|怎样|怎么办|有什么后果|扣多少(?:分)?|扣分吗)[？?。\s]*$", RegexOptions.CultureInvariant),
        SlSaidOf = new(SlLeadEn + @"(?:(?:can\s+you\s+)?tell\s+me\s+(?:more\s+)?|what\s+(?:did|have)\s+i\s+(?:say|said|tell\s+you|told\s+you|put|note(?:d)?)\s+(?:down\s+)?)about\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,40}?)\s*\?*\s*$|" + SlLeadZh + @"(?:关于)?(?<x>[^，,。？?！!\n]{2,14}?)(?:的事)?[，,]?我(?:之前|刚才|前面)?(?:说|讲|记)(?:过|了)(?:些)?(?:什么|啥)(?:来着)?[？?。\s]*$", Loose),
        SlWeekEn = new(SlLeadEn + @"tell\s+me\s+(?:about|what['’]?s\s+in)\s+(?<w>week\s+\d{1,2})\s*[.?]*\s*$", Loose),
        SlSameWeek = new(SlLeadEn + @"(?:is|are|was)\s+(?:the\s+)?(?<x>[^,.?!\n]{3,30}?)\s+(?:also\s+)?(?:in\s+)?(?:the\s+same|that)\s+week(?:\s+too)?\s*\?*\s*$|" + SlLeadZh + @"(?<x>[^，,。？?！!\n]{2,10}?)(?:是不是)?(?:也|是)?在(?:那|这|同)一?(?:个)?周(?:考|交)?(?:吗|么)?[？?。\s]*$", Loose),
        SlLongIs = new(SlLeadEn + @"(?:it['’]?s|it\s+is|it\s+will\s+be|it['’]?ll\s+be|it\s+(?:takes|lasts)|that['’]?s|takes|lasts|for|about|around)\s+(?:about\s+|around\s+|only\s+|just\s+)*(?<l>(?:an?|one|two|three|four|half\s+an|\d{1,3}(?:\.5)?)\s*(?:and\s+a\s+half\s+)?(?:hours?|hrs?|h|minutes?|mins?)(?:\s+and\s+(?:a\s+half|a\s+quarter|\d{1,2}\s*(?:minutes?|mins?)))?)(?:\s+long)?\s*[.!]*\s*$", Loose),
        SlOnline = new(@"^\s*(?:(?:it['’]?s|it\s+is|it\s+will\s+be|and|oh)\s+)*(?:on|via|over|using|through)\s+(?<p>zoom|(?:ms\s+|microsoft\s+)?teams|google\s*meet|webex|discord|whatsapp|skype)(?:\s+(?:call|meeting))?\s*[.!]*\s*$|^(?:是|就|会|那|在|用|走|开|[，,\s])*(?<p>腾讯会议|钉钉|飞书|线上|网上|zoom|teams|google\s*meet|webex)(?:上)?(?:开|进行|见|聊)?(?:的|吧|哦)*[。！!\s]*$", Loose),
        SlTooShort = new(SlLeadEn + @"(?:(?<l>\d{1,3})\s*(?:min(?:ute)?s?|hours?)\s+(?:is|was)\s+too\s+(?:short|late|little|long|early|soon)|that['’]?s\s+too\s+(?:late|short|early|soon))\s*[.!]*\s*$|" + SlLeadZh + @"(?:\d{1,3}|[一二两三四五十]{1,3})\s*(?:分钟|个?小时)(?:也)?太(?:短|晚|长|早|少|久)(?:了)?[。！!\s]*$", Loose),
        SlMakeItLong = new(SlLeadEn + @"(?:make|set|change)\s+it\s+(?:to\s+)?(?<l>(?:an?|one|half\s+an|\d{1,3})\s*(?:hours?|minutes?|mins?))(?:\s+(?:before|earlier|instead|please))*\s*[.!]*\s*$|" + SlLeadZh + @"(?:改成|改为|设成|设为|换成|调成|调到)(?:提前)?(?<l>(?:半个?|一个?|\d{1,3}\s*个?|十五|三十|五|十)\s*(?:小时|钟头|分钟))(?:吧|好了)?[。！!\s]*$", Loose),
        SlCalledZh = new(@"^(?:那么?|帮我|请|给我|[，,\s])*(?:加|添加|新建|建|记|放)(?:一?[个条])?(?:日程|安排|日历)[：:，,\s]+(?<x>[^，,。：:\s]{2,14})[。！!\s]*$", RegexOptions.CultureInvariant),
        SlDayNow = new(@"(?<=(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|[日号]|(?:这|下)个?(?:周|星期|礼拜|月))(?:现在|目前|这会儿)(?=(?:都|还)?(?:有|安排|剩))", RegexOptions.CultureInvariant),
        SlLater = new(@"(?:can|could|may|might)\s+(?<x>(?:the\s+|my\s+|our\s+)?[^,.?!\n]{3,40}?)\s+be\s+(?:(?:a\s+(?:bit|little)\s+)?(?:later|earlier|sooner)|(?:at|on)\s+(?:another|a\s+different|some\s+other)\s+(?:time|day|date))\s*(?:please|pls)?\s*\?*\s*$", Loose),
        SlLaterZh = new(@"^(?:那么?|请问|[，,\s])*(?<x>[^，,。？?！!\n]{2,14}?)(?:的时间)?(?:能不能|可不可以|可以|能)(?:再)?(?:早|晚|推迟|提前)(?:一?点儿?|一?些|一会儿)?(?:开始|开|去)?(?:吗|么)?[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// A sentence of the kind above as the older rules know it; the message as it is otherwise. Read only while no question is open.
    /// </summary>
    private async Task<string> SlipsAsync(string message, bool english, CancellationToken ct)
    {
        var (before, text) = (_turnNo - 1, message.Trim());
        // "start 7am", "starts at 7" right behind a card: its hour ("Which day is start?", 12-26)
        if (CurrentFrame is { Waiting: "none", IsTask: false, StagedIds.Count: > 0 } itsCard && PendingStaged(itsCard).Count == 1 && LastPut() is not null && SlStartAt.Match(text) is { Success: true } startsAt) return (english ? "at " : string.Empty) + startsAt.Groups["h"].Value.Trim();
        // 「后天的还是七点吧」, after tomorrow's lesson was talked of: the one of that day (tomorrow's was moved there, 12-27)
        if (!english && SlOfThatDay.Match(text) is { Success: true } ofThat && AkDaysOf(ofThat.Groups["d"].Value) is [var thatOn] && (await FocusAsync(2, ct).ConfigureAwait(false))?.Name is { Length: > 1 } talked
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.Day.Date == thatOn.Date && PlannerTools.SplitPlace(a.Title).Title.Trim().Equals(talked, StringComparison.OrdinalIgnoreCase)).ToList() is [var ofDay7])
            return Regex.Match(ofDay7.Line, @"(?<h>\d{2}):(?<m>\d{2})") is { Success: true } at7 && ClockSaid(ofThat.Groups["h"].Value) is { } said7 && Alike(said7, new TimeOnly(int.Parse(at7.Groups["h"].Value, CultureInfo.InvariantCulture), int.Parse(at7.Groups["m"].Value, CultureInfo.InvariantCulture)))
                ? $"{ofThat.Groups["d"].Value}的{talked}是什么时候" : $"把{ofThat.Groups["d"].Value}的{talked}改到{ofThat.Groups["h"].Value}";
        // while the new time of a thing is asked, "like 11", 「十一点左右」 is that hour
        if (_changeWhen is not null && _changeWhenAt == before && (english ? SlAboutHour : SlAboutHourZh).Replace(text, string.Empty).Trim() is { Length: > 0 } hour && hour != text && (HourSaid.IsMatch((english ? "at " : string.Empty) + hour) || BareHourIn((english ? "at " : string.Empty) + hour) is not null))
            return english && char.IsAsciiDigit(hour[0]) ? "at " + hour : hour;
        // 「四点」 after "Wednesday at 3 or at 4?": that one, with its day
        if (_twoTimes is var (which, oneOf, otherOf, best, choiceAt) && choiceAt == before && text.Length <= 40)
        {
            if ((SlEitherIsFine.IsMatch(text) ? best : SlPicked(text, oneOf, otherOf)) is { } picked) return english ? $"move the {which} to {picked}" : $"把{which}改到{picked}";
            if (SlNeither.IsMatch(text)) return english ? "never mind" : "算了";
            // 「周三不行」 leaves the other one: shown, not written
            if (SlOneIsOut.Match(text) is { Success: true } without && SlPicked(without.Groups["a"].Value, oneOf, otherOf) is { } gone)
            {
                var left = gone == oneOf ? otherOf : oneOf;
                return english ? $"is it possible to move the {which} to {left}?" : $"{which}能改到{left}吗";
            }

            // 「那周五呢」: a third time is only asked about
            if (SlWhatOf.Match(text) is { Success: true } third && SlIsWhen(third.Groups["a"].Value, english)) return english ? $"is it possible to move the {which} to {third.Groups["a"].Value.Trim()}?" : $"{which}能改到{third.Groups["a"].Value.Trim()}吗";
        }

        if ((english ? SlNotFreeEn : SlNotFreeZh).Match(text) is { Success: true } notFree && (english ? SlMovesToEn : SlMovesTo).IsMatch(notFree.Groups["r"].Value)) return notFree.Groups["r"].Value.Trim();
        if (await PfPlainAsync(text, english, ct).ConfigureAwait(false) is { } inOrder) text = message = inOrder;
        if (await SlPlainerAsync(text, english, before, ct).ConfigureAwait(false) is { } inPlain) return inPlain;
        // "the dentist one, can it be later?", 「看牙医那个能晚一点吗」
        if ((english ? SlOneEn : SlOneZh).Match(text) is { Success: true } one && await SlNamedAsync(one.Groups["x"].Value, ct).ConfigureAwait(false) is { } named)
        {
            var rest = one.Groups["r"].Value.Trim();
            if (!english) text = message = named + rest;
            else if (Regex.Match(rest, @"\b(?:it|that|this)\b", Loose) is { Success: true } it) text = message = rest.Remove(it.Index, it.Length).Insert(it.Index, "the " + named);
        }

        if ((english ? SlLater : SlLaterZh).Match(text) is { Success: true } later && await SlNamedAsync(later.Groups["x"].Value, ct).ConfigureAwait(false) is { } moves) return english ? $"can the {moves} be moved?" : $"{moves}能改时间吗";
        if (!english && SlCalledZh.Match(text) is { Success: true } called && !SaysDay(called.Groups["x"].Value) && !HourSaid.IsMatch(called.Groups["x"].Value)) return $"把{called.Groups["x"].Value}加进日历";
        if (english && (SlLetterThen.Match(text) is { Success: true } letter0 ? letter0 : SlWriteThen.Match(text)) is { Success: true } letter) return letter.Groups["a"].Value.Trim();
        if (!english && SlToHandIn.IsMatch(text)) return "有哪些要交的";
        if (!english && SlCanMiss.Match(text) is { Success: true } canMiss) return canMiss.Groups["d"].Value + "有什么安排";
        if (!english && SlWhenVerb.IsMatch(text) && await FocusAsync(3, ct).ConfigureAwait(false) is { Card: null } its0) return its0.Name + "是什么时候";
        // "when does it start?" of the study plan just drafted
        if (SlStartPlan.IsMatch(text) && _turnNo - _planMadeAt is >= 1 and <= 5 && _listedTurn < before) return english ? "when is the first block?" : "第一段是什么时候";
        // 「算了还是原来的」 to "when should it move to?"
        if (!english && _changeWhen is not null && _changeWhenAt == before && _lastAtOnce?.Turn != before && _lastRevised?.Turn != before && Regex.IsMatch(text, "^(?:算了|还是|那|就|不了|不|[，,\\s])*(?:用|按|照)?(?:原来|原先|本来|之前)(?:的|那样|那个)?(?:时间)?(?:吧|好了)?[。！!\\s]*$", RegexOptions.CultureInvariant)) return "算了";
        if (english && SlPlanPls.IsMatch(text)) return "make me a study plan";
        // "and the colours?" after "how do I change the language?"
        if (_howAsked is var (how, asked) && asked == before && (english ? SlAndEn : SlAndZh).Match(text) is { Success: true } and && !SaysDay(text) && (await SaidThingAsync(and.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 0)
        {
            _howAsked = (how, _turnNo);
            return english ? $"{how} the {and.Groups["x"].Value.Trim()}?" : $"{how}{and.Groups["x"].Value.Trim()}";
        }

        if ((english ? SlHowEn : SlHowZh).Match(text) is { Success: true } first) _howAsked = (first.Groups["h"].Value, _turnNo);
        // "15 minutes is too short", "make it an hour" after the reminders were spoken of
        if (_last.Said is { Length: > 0 } spoken && Regex.IsMatch(spoken, @"\bremind|提醒", Loose) && _lastMade?.Turn != before && _lastAtOnce?.Turn != before)
        {
            if (SlMakeItLong.Match(text) is { Success: true } length) return english ? $"remind me {length.Groups["l"].Value} before" : $"提前{length.Groups["l"].Value}提醒我";
            if (SlTooShort.IsMatch(text)) return english ? "how do i change the reminder time?" : "怎么改提前多久提醒";
        }

        // "how much was that worth?" after "I got 78 for the midterm"
        if ((english ? SlWorthThat : SlWorthThatZh).IsMatch(text) && _last is { Said: { Length: > 0 } remark } && _listedTurn != before && PlanTable.KindIn(remark) is { Length: > 1 } kind && PlanSpoken() is null && !(_noCourse is var (missingAt, _, _, _) && missingAt == before)) return english ? $"how much is the {kind} worth?" : $"{kind}占多少分";
        if (english && SlTogether.Match(text) is { Success: true } sum && PlanTable.KindIn(sum.Groups["a"].Value) is not null && PlanTable.KindIn(sum.Groups["b"].Value) is not null) return $"how much are the {sum.Groups["a"].Value.Trim()} and the {sum.Groups["b"].Value.Trim()} worth together?";
        if ((english ? SlNotIn : SlNotInZh).Match(text) is { Success: true } missed && PlanTable.IsCourseWork(missed.Groups["x"].Value))
            // a test is not handed in late, one is not there (12-27)
            return PlainRead.IsSat(missed.Groups["x"].Value) ? english ? $"what happens if i miss the {missed.Groups["x"].Value.Trim()}?" : $"缺席{missed.Groups["x"].Value.Trim()}会怎样？" : english ? $"what happens if the {missed.Groups["x"].Value.Trim()} is late?" : $"{missed.Groups["x"].Value.Trim()}晚交会怎么样";
        if (SlSaidOf.Match(text) is { Success: true } about && await SlNamedAsync(about.Groups["x"].Value, ct).ConfigureAwait(false) is { } itsName) return english ? $"when is the {itsName}?" : $"{itsName}是什么时候";
        if (english && SlWeekEn.Match(text) is { Success: true } week) return $"what is in {week.Groups["w"].Value}?";
        if (SlSameWeek.Match(text) is { Success: true } same && PlanTable.IsKind(same.Groups["x"].Value.Trim())) return english ? $"what week is the {same.Groups["x"].Value.Trim()}?" : $"{same.Groups["x"].Value.Trim()}是第几周";
        // 「跟大家说小组会改到周四了」 is 「告诉大家…」: words for the others, and no order to move anything
        if (!english && SlSaysTo.Match(text) is { Success: true } saysTo && !SlTellZh.IsMatch(text)) text = message = $"{saysTo.Groups["lead"].Value}告诉{saysTo.Groups["who"].Value}{text[(saysTo.Index + saysTo.Length)..]}";
        // 「告诉大家明天下午三点开会」: the words for them, and no entry called 「告诉大家开会」
        if (!english && SlTellWhen.Match(text) is { Success: true } tellWhen && text[tellWhen.Length..] is var words0 && SaysWhen(words0) && !ChangesSomething(words0) && !AsksByForm(words0) && !Regex.IsMatch(words0, "改|推迟|提前|取消|挪")) return $"帮我告诉{tellWhen.Groups["who"].Value}：{words0}";
        if (!english && SlTellZh.Match(text) is { Success: true } tell) return $"帮我告诉{tell.Groups["who"].Value.Replace("群里", "大家", StringComparison.Ordinal)}：{text[(tell.Index + tell.Length)..]}";
        // "ok remind me on Sunday" of the thing told last
        if ((english ? SlRemindDay : SlRemindDayZh).Match(text) is { Success: true } remind && SaysDay(remind.Groups["w"].Value) && await FocusAsync(2, ct).ConfigureAwait(false) is { Card: null } focus)
            return english ? focus.Task ? $"remind me {remind.Groups["w"].Value.Trim()} to {char.ToLowerInvariant(focus.Name[0])}{focus.Name[1..]}" : $"remind me about the {focus.Name} {remind.Groups["w"].Value.Trim()}" : $"{remind.Groups["w"].Value}提醒我{focus.Name}";
        return WithSaidDay(message, english);
    }

    /// <summary>"add pick up mum at 3" after "my mum is coming on Saturday": the day of that remark, when the sentence has an hour and no day; the card shows it before anything is written.</summary>
    private string WithSaidDay(string message, bool english)
    {
        var today = FrameClock().Date;
        var days = ImageEvents.DatesIn(RelativeDates.SpelledOut(message, today), today).Select(d => d.Date.Date).Distinct().ToList();
        if (days is [var day] && day >= today)
        {
            if (!AsksByForm(message) && !(english ? SlAddEn : SlAddZh).IsMatch(message) && !ChangesSomething(message) && SlComes.IsMatch(message) && !SlOver.IsMatch(message)) _saidDay = (day, _turnNo);
            return message;
        }

        if (days.Count > 0 || SaysDay(message) || _saidDay is not var (on, at) || _turnNo - at > 3 || AsksByForm(message)) return message;
        // a day looked at or put down since then is nearer; the card a model made of that very remark is no other day (12-26)
        if (_dayBefore is var (_, looked) && looked >= at || _lastMade is var (items0, made) && made >= at && !items0.All(i => i.Day.ToDateTime(TimeOnly.MinValue) == on) || _listedTurn >= at) return message;
        if (!(english ? SlAddEn : SlAddZh).IsMatch(message)) return message;
        if (english) return HourSaid.IsMatch(message) || BareHourIn(message) is not null ? $"{message.TrimEnd(' ', '.', '!')} on {DayText(on, true)}" : message;
        return SlHourAtZh.Match(message) is { Success: true } hour ? message.Insert(hour.Index, DayText(on, false)) : message;
    }

    /// <summary>The one thing ahead that the words name, also by one word of it: "the dentist", "the lab one"; null for none or several.</summary>
    private async Task<string?> SlNamedAsync(string words, CancellationToken ct)
    {
        var x = Regex.Replace(words.Trim(), @"^(?:the|my|our|that)\s+", string.Empty, Loose).Trim();
        if (x.Length < 2) return null;
        if (await SaidThingAsync(x, ct).ConfigureAwait(false) is [var one]) return PlannerTools.SplitPlace(one.Title).Title.Trim();
        var english = !x.Any(SearchTerms.IsCjk);
        var names = (await AheadAsync(ct).ConfigureAwait(false)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => english ? Regex.IsMatch(n, $@"(?<![A-Za-z]){Regex.Escape(x)}(?![A-Za-z])", Loose) : n.Contains(x, StringComparison.Ordinal)).ToList();
        return names is [var only] ? only : null;
    }

    /// <summary>The one thing ahead that the words name, as the thing talked of.</summary>
    private async Task<FocusThing?> SlThingAsync(string words, CancellationToken ct) =>
        await SlNamedAsync(words, ct).ConfigureAwait(false) is { } name && (await AheadAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => PlannerTools.SplitPlace(a.Title).Title.Trim() == name) is { Line.Length: > 0 } a0
            ? await StandsNowAsync(name, a0.Day.Date, _turnNo, ct).ConfigureAwait(false) ?? (a0.Task ? new FocusThing(name, a0.Day.Date, null, null, true, null, _turnNo, a0.Line) : null) : null;

    /// <summary>What the program answers by itself to such a sentence.</summary>
    private async Task<ChatReply?> SlipsToldAsync(string message, bool english, CancellationToken ct)
    {
        var (before, text) = (_turnNo - 1, message.Trim());
        var waits = CurrentFrame is { Waiting: "none", StagedIds.Count: > 0 } open && PendingStaged(open).Count > 0;
        if (await PlainToldAsync(message, text, english, ct).ConfigureAwait(false) is { } plain) return plain;
        if (await RoundToldAsync(message, text, english, ct).ConfigureAwait(false) is { } round) return round;
        // 「什么意思」 of what the program itself has just said: it is said once more (a page of the guide was opened for it, 3B and 7B, 12-26)
        if (_lastTold is var (toldText, toldAt) && toldAt == before && SlWhatMeant.IsMatch(text)) return FrameReply(FrameMessages.T301(toldText));
        // "make it shorter" right after "who is it for, and what should it say?": there is no letter yet
        if (_turnNo > 1 && _last.Answer is null && SlStyle.IsMatch(text) && _last.Said is { Length: > 0 } request && MailDraft.Read(request) is { Kind: MailDraft.Kind.Nothing }) return FrameReply(FrameMessages.T160());
        // "remind me an hour before", with nothing named: how early is one setting for all
        if ((SlLeadAlone.Match(text) is { Success: true } alone1 ? alone1 : SlLeadCan.Match(text)) is { Success: true } lead && !waits && !(_lastNamed is var (_, namedAt) && _turnNo - namedAt is >= 1 and <= 3) && await FocusAsync(2, ct).ConfigureAwait(false) is null)
        {
            var now = LeadNow();
            // the thing told of three or four turns ago, when no other has come up since
            if (await FocusAsync(4, ct).ConfigureAwait(false) is { Card: null } before4)
                return WithSettingsButton(Listed(message, FrameMessages.T88Line(before4.Line) + "\n" + (before4.Task ? FrameMessages.T217() : before4.Start is null ? FrameMessages.T13() : now == LeadMinutes(text) ? FrameMessages.T32Same(now) : FrameMessages.T32(lead.Groups["l"].Value.Trim(), now)), [before4.Line]), ReminderSettingsAction);
            return WithSettingsButton(FrameReply(now == LeadMinutes(text) ? FrameMessages.T32Same(now) : FrameMessages.T32(lead.Groups["l"].Value.Trim(), now)), ReminderSettingsAction);
        }

        // "can I skip the group meeting?", 「小组会能不去吗」
        if ((english ? SlSkipEn : SlSkipZh).Match(text) is { Success: true } skip && (await SaidThingAsync(skip.Groups["x"].Value, ct).ConfigureAwait(false)) is [{ Task: false } thing])
            return Listed(message, FrameMessages.T290(thing.Line, TitleExam.IsMatch(thing.Title) || TitleClass.IsMatch(thing.Title) ? 1 : TitleMeet.IsMatch(thing.Title) ? 2 : 0), [thing.Line]);
        // "no wait, keep it" with a card waiting
        if (waits && SlKeepCard.IsMatch(text)) return FrameReply(FrameMessages.T19());
        // "an hour long", 「一个小时」 of a card that takes an hour already: its end was a guess, and is one no more
        if (waits && CurrentFrame is { } card && PendingStaged(card) is [var its] && (SlLongIs.Match(text) is { Success: true } isLong ? RelativeDates.LongIn(isLong.Groups["l"].Value) : LongAlone(text)) is > 0 and var takes
            && TimeOnly.TryParse(Field(its.Proposal.Payload, "start"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) && TimeOnly.TryParse(Field(its.Proposal.Payload, "end"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var to)
            && to > from && (int)(to - from).TotalMinutes == takes && DateTime.TryParse(Field(its.Proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var on))
        {
            card.EndAssumed = false;
            return FrameReply(FrameMessages.T54(its.Title, FrameMessages.When(on, from.ToString("HH:mm", CultureInfo.InvariantCulture), to.ToString("HH:mm", CultureInfo.InvariantCulture), false)) + "\n" + FrameMessages.T19());
        }

        // "actually no, don't tell them", 「算了别说了」
        if (_turnNo > 1 && !waits && SlNoTell.IsMatch(text) && !(_textBefore is not null && (TextOutZh.IsMatch(text) || TextOutEn.IsMatch(text)) && !Regex.IsMatch(text, @"算了|不发|\bmind\b|\bforget\b|\bsend\b", Loose))) return FrameReply(FrameMessages.T68());
        // "so what's still on?" after a week was looked at
        if (SlStillOn.IsMatch(text) && _dayBefore is var (asked, at) && _turnNo - at is >= 1 and <= 5 && !(_dayListed is { Count: > 0 } && _tasksSpoken == before)) return await DayReplyAsync(message, asked, ct).ConfigureAwait(false);
        // "can I keep it longer?" of a book to be returned
        if (SlLongerIt.IsMatch(text) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true, Card: null } due) return Listed(message, FrameMessages.T255(due.Line, due.Name), [due.Line]);
        // "ok do that" after it was done at once
        if (!waits && SlDoThat.IsMatch(text) && _offeredTurn != before && _lastAtOnce is { } did && _turnNo - did.Turn <= 3 && !(_lastMade is { } put && put.Turn > did.Turn)) return Listed(message, FrameMessages.T237(did.Title, did.Was, did.Now), [$"{did.Now} {did.Title}"]);
        // "sign me up", "how do I get there?" of the talk told of last
        if (SlSignUp.IsMatch(text) && SlOfCourse.IsMatch(text)) return FrameReply(FrameMessages.T293Course());
        if (SlSignUp.IsMatch(text)) return await FocusAsync(4, ct).ConfigureAwait(false) is { } talk ? Listed(message, FrameMessages.T293() + "\n" + FrameMessages.T88Line(talk.Line), [talk.Line]) : FrameReply(FrameMessages.T293());
        if (SlGetThere.IsMatch(text) && await FocusAsync(4, ct).ConfigureAwait(false) is { Task: false } goes) return Listed(message, FrameMessages.T259(LiveAsk.Topic.Place, FrameClock()) + "\n" + FrameMessages.T88Line(goes.Line), [goes.Line]);
        // 「小组会改到周三还是周四好」, "move the dentist to 2 or 3": neither is chosen yet (12-26: the second one was written at once)
        if ((english ? SlChoiceEn : SlChoiceZh).Match(text) is { Success: true } choice && SlIsWhen(choice.Groups["a"].Value, english) && SlIsWhen(choice.Groups["b"].Value, english)
            && await ChoiceOfTimesAsync(choice.Groups["x"].Value.Trim(), choice.Groups["a"].Value.Trim(), choice.Groups["b"].Value.Trim(), english, ct).ConfigureAwait(false) is { } either) return either;
        if ((english ? SlElseEn : SlElseZh).Match(text) is { Success: true } orElse && SlIsWhen(orElse.Groups["a"].Value, english) && SlIsWhen(orElse.Groups["b"].Value, english)
            && await ChoiceOfTimesAsync(orElse.Groups["x"].Value.Trim(), orElse.Groups["a"].Value.Trim(), orElse.Groups["b"].Value.Trim(), english, ct).ConfigureAwait(false) is { } inTurn) return inTurn;
        if (SlOrOff.Match(text) is { Success: true } orOff && await SlOneAsync(orOff.Groups["x"].Value, ct).ConfigureAwait(false) is { } undecided && await StandsNowAsync(undecided, null, _turnNo, ct).ConfigureAwait(false) is { } itNow) return Listed(message, FrameMessages.T224([itNow.Line]), [itNow.Line]);
        // "which week is the final?" when no plan gives its week: the calendar has its day
        if (SlWeekOf.Match(text) is { Success: true } weekOf && await SlOneAsync(weekOf.Groups["x"].Value, ct).ConfigureAwait(false) is { } itsWeek && await StandsNowAsync(itsWeek, null, _turnNo, ct).ConfigureAwait(false) is { } stands) return Listed(message, FrameMessages.T88Line(stands.Line), [stands.Line]);
        // "which week is worst?"
        if (SlWeekMost.IsMatch(text))
        {
            static DateTime Monday(DateTime d) => d.Date.AddDays(-(((int)d.DayOfWeek + 6) % 7));
            var weeks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Day.Date <= FrameClock().Date.AddDays(70)).GroupBy(a => Monday(a.Day)).OrderBy(g => g.Key).ToList();
            if (weeks.Count > 0)
            {
                var top = weeks.Max(g => g.Count());
                var most = weeks.Where(g => g.Count() == top).ToList();
                var lines = most.SelectMany(g => g).Select(a => a.Line).Take(12).ToList();
                return Listed(message, FrameMessages.T292([.. most.Select(g => g.Key)], top, lines), lines);
            }
        }

        if (SlStartPlan.IsMatch(text) && _turnNo - _planMadeAt <= 5) return await OfThePlanDraftAsync(english ? "when is the first block?" : "第一段是什么时候", english, ct).ConfigureAwait(false);
        return null;
    }

    // the ninth lot (12-26): everyday openings, "is it Tuesday or Wednesday?", "show me January", "book it for hiking" ---------------------------------------------------------------------------

    private const string SlDaysEn = @"(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day(?:\s+(?:morning|afternoon|evening|night))?|(?:this|next)\s+(?:week(?:end)?|month)|january|february|march|april|may|june|july|august|september|october|november|december";
    private const string SlDaysZh = @"(?:(?:这|本|下|下下)?个?(?:周|星期|礼拜)(?:[一二三四五六日天]|末)|(?:这|本|下|下下)个?(?:周|星期|礼拜|月)|今天|明天|后天|大后天|(?:十[一二]?|[一二三四五六七八九]|\d{1,2})月(?:份)?(?!\d|[一二三四五六七八九十]))";

    private static readonly Regex
        SlWasWorth = new(SlLeadEn + @"(?:what|how\s+much)\s+(?:is|was|were|are)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{3,30}?)\s+worth(?:\s+again)?\s*\?*\s*$", Loose),
        SlDueAll = new(SlLeadEn + @"what\s+else\s+(?:is|do\s+i\s+have)\s+(?:due|to\s+(?:hand|turn)\s+in|to\s+submit)\s*\?*\s*$|" + SlLeadEn + @"when\s+(?:is|are|does|do)\s+(?:everything|it\s+all|they(?:\s+all)?|all\s+(?:of\s+)?(?:them|my\s+(?:tasks|assignments|work|homework))|my\s+(?:tasks|assignments|homeworks?))\s+due\s*\?*\s*$|^(?:那么?|请问|[，,\s])*(?:(?:都|全部|这些|作业|任务)(?:都)?(?:是)?(?:什么时候|哪一?天|几号)(?:截止|要?交|到期)|(?:都)(?:要)?(?:什么时候|哪一?天|几号)(?:截止|要?交|到期))(?:啊|呢)?[？?。\s]*$", Loose),
        SlEitherEn = new(SlLeadEn + @"(?:is|are|was)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{3,40}?)\s+(?:(?:on|at|in)\s+)?(?<a>[a-z0-9:. ]{1,14}?)\s+or\s+(?:(?:on|at|in)\s+)?(?<b>[a-z0-9:. ]{1,14}?)\s*\?*\s*$", Loose),
        SlEitherZh = new(SlLeadZh + @"(?<x>[^，,。？?！!\n]{1,12}?)(?:到底|究竟)?(?:是|在)(?<a>[^，,。？?！!\n]{1,8}?)还是(?:在)?(?<b>[^，,。？?！!\n]{1,8}?)(?:来着|啊|呢|的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlLooksEn = new(SlLeadEn + @"(?:(?:what|how)(?:['’]?s|\s+is|\s+does)\s+(?:my\s+)?(?<d>" + SlDaysEn + @")(?:\s+(?:looks?|looking|like|now|then|so\s+far|again|at\s+the\s+moment))*|(?:show(?:\s+me)?|let\s+me\s+see|give\s+me|open)\s+(?:my\s+)?(?<d>" + SlDaysEn + @"|today|tomorrow)|(?:what|how)(?:['’]?s|\s+is|\s+does)\s+(?:my\s+)?(?<d>today|tomorrow|tonight)\s+look(?:s|ing)?(?:\s+(?:like|now|then|so\s+far|again|at\s+the\s+moment))*)\s*[?.]*\s*$", Loose),
        SlLooksZh = new(SlLeadZh + @"(?:(?:看看|看一下|看下|瞧瞧|给我看看|让我看看)?(?<d>" + SlDaysZh + @")(?:现在|目前)?(?:是)?(?:什么样子?|啥样子?|长什么样|什么情况|啥情况)|(?:看看|看一下|看下|瞧瞧|给我看看|让我看看)(?<d>" + SlDaysZh + @")(?:的)?)(?:了|的|啊|呢|吧)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        SlLeaveIt = new(@"^\s*(?:(?:no|ok(?:ay)?|actually|nah|just|then|well|hmm+)[,.\s]+)*(?:leave\s+(?:it|that|them|things)(?:\s+(?:as\s+(?:it\s+is|is)|alone|there|for\s+now|then))?|(?:don['’]?t|do\s+not)\s+(?:touch|change|move)\s+(?:it|that|anything))\s*[.!]*\s*$|^(?:算了|那|就|先|还是|[，,\s])*(?:别动|不动|不用动|先不动|不改|保持不变)(?:它|了|吧)*[。！!\s]*$", Loose),
        SlWholeDay = new(SlLeadEn + @"(?:the\s+)?(?:whole|entire|full|all)\s+day(?:\s+(?:long|too|free))?\s*\?+\s*$|" + SlLeadZh + @"(?:一整天|整天|全天)(?:都)?(?:有空|空着?|没事|可以)?(?:吗|么)[？?。\s]*$", Loose),
        SlBookFor = new(SlLeadEn + @"(?:(?:please|can\s+you|could\s+you)\s+)?(?:book|use|take|keep|reserve|block|save|spend|mark)\s+(?:it|that|the\s+day|that\s+day|the\s+whole\s+day)\s+(?:for|on|as)\s+(?:an?\s+|the\s+|my\s+|some\s+|our\s+)?(?<x>[^,.?!\n]{3,40}?)\s*[.!]*\s*$|"
            + SlLeadEn + @"(?:let['’]?s|i['’]?ll|we['’]?ll|i\s+will|we\s+will|i['’]?m\s+gonna)\s+(?<x>(?:go|do|have|play|watch|see|visit|study|meet)\s+[^,.?!\n]{3,40}?)(?:\s+(?:then|that\s+day|instead))+\s*[.!]*\s*$|"
            + @"^(?:(?:好的?|行|嗯|太好了|不错)[，,\s]*)*那(?:我们|我|天|么)?(?:就)?(?:安排|定|留给)?(?<x>(?:去|打|看|吃|爬|逛|跑|游|学|复习|写|做|约|见|骑|钓|唱|玩|健身|睡|在家)[^，,。？?！!\s]{1,10}?)(?:吧|好了|啦)?[。！!\s]*$", Loose),
        SlStartAt = new(@"^\s*(?:(?:and|we|i|it|ok(?:ay)?|so)\s+)*(?:start(?:s|ing)?|begin(?:s|ning)?|leav(?:es?|ing)|set(?:ting)?\s+off|meet(?:ing)?|go(?:ing)?)\s+(?:(?:at|from|around|about|by)\s+)?(?<h>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?(?:\s*(?:to|-|until)\s*\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?)?)\s*[.!]*\s*$|"
            + @"^(?:那|就|大概|我们|[，,\s])*(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|三刻|\d{1,2}分?)?)(?:出发|开始|走|集合|见面?|动身)(?:吧|就行)?[。！!\s]*$", Loose),
        SlDaysLate = new(SlLeadEn + @"(?:(?:what|how)\s+about\s+|what\s+)?(?:if\s+)?(?:(?:it['’]?s|it\s+is|i['’]?m|i\s+am)\s+)?(?<n>\d{1,2}|an?|one|two|three|four|five|six|seven)\s+days?(?:\s+(?:late|after|over))?(?:\s+then)?\s*\?*\s*$", Loose),
        SlLateSaid = new(@"\blate\b|overdue|penalt|deadline|晚交|迟交|逾期", Loose),
        SlThinkEn = new(SlLeadEn + @"(?:i\s+(?:think|guess|believe|feel\s+like|thought)|maybe|probably)\s+(?:i|we)\s+(?:(?:have|had|got)|['’]?ve\s+got)\s+(?:(?:about|like|only|just)\s+)?(?:\d+|an?|one|two|three|four|five|no|nothing|something|a\s+few|some|several|a\s+lot)(?:\s+(?:things?|entries|events?|meetings?|classes|stuff|plans?|appointments?))?\s+(?:on\s+|for\s+)?(?<d>" + SlDaysEn + @"|today|tomorrow)\s*[?.]*\s*$", Loose),
        SlThinkZh = new(@"^(?:那么?|我|[，,\s])*(?<d>" + SlDaysZh + @")(?:我)?(?:好像|应该|大概|记得|印象中)(?:是|只|还)?有(?:[一两二三四五六七八九\d]+|几|不少|很多|好多)(?:个|件|场|节|条|项)?(?:事情?|安排|日程|课|会|活动)?(?:吧|的)?[。？?\s]*$", RegexOptions.CultureInvariant),
        SlAllThat = new(SlLeadEn + @"(?:is\s+(?:that|this|it)\s+(?:all|it|everything|the\s+lot)\s*\?*|(?:that['’]?s|thats)\s+(?:all|it|everything)\s*\?+|nothing\s+else\s*\?+)\s*$|" + SlLeadZh + @"(?:就(?:这|那)(?:些|[一两二三四五]?[个件条])(?:吗|了吗)?|没(?:有)?(?:别的|其他的?)?了吗?|只有这些(?:吗)?)(?<=吗|么|[？?])?[？?\s]*$", Loose),
        SlIfAddEn = new(SlLeadEn + @"(?:what|how\s+about|what\s+about)\s+if\s+i\s+(?:add|put|have|schedule|do|plan|book)\s+(?:an?\s+|the\s+|my\s+|some\s+)?(?<x>[^,.?!\n]{2,30}?)\s+(?<h>(?:at|around)\s+\d[^,.?!\n]{0,14}?)\s*\?*\s*$", Loose),
        SlIfAddZh = new(@"^(?:那么?|要是|如果|[，,\s])*(?:我)?(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半)?)(?:加|安排|放|排|约)(?:[个场次])?(?<x>[^，,。？?！!\s]{2,8}?)(?:呢|行吗|可以吗|会冲突吗|会不会冲突)[？?。\s]*$", RegexOptions.CultureInvariant),
        SlTheMeeting = new(@"(?<=^(?:那么?|请|帮我|麻烦你?|就|[，,\s])*把)(?:那个|这个|我的|我们的?)?会(?=(?:往|向)?(?:挪|改|推|移|调|提前|延|换))", RegexOptions.CultureInvariant),
        SlWeekMost = new(SlLeadEn + @"(?:(?:which|what)\s+week\s+(?:is|will\s+be|looks?|has)\s+(?:the\s+|my\s+)?(?:worst|busiest|fullest|heaviest|hardest|toughest|most(?:\s+\w+)?)|what(?:['’]?s|\s+is)\s+my\s+(?:busiest|worst|heaviest|fullest)\s+week)(?:\s+(?:for\s+me|then))?\s*\?*\s*$|" + SlLeadZh + @"(?:哪|那)一?个?(?:周|星期|礼拜)(?:我)?(?:的)?(?:最忙|(?:事情?|安排|日程|东西)?(?:最多|最满|最累))[？?。\s]*$", Loose),
        SlPlanAlone = new(SlLeadEn + @"(?:(?:can|could)\s+you\s+|help\s+me\s+(?:to\s+)?)?(?:make|draft|draw\s+up|give|create|write)\s+(?:me\s+)?(?:a|the|my)\s+plan(?:\s+(?:then|please|for\s+me|for\s+(?:it|that)|now))*\s*[.?!]*\s*$|" + SlLeadZh + @"(?:给我|帮我|麻烦你?)*(?:排|做|定|列|写|弄|制定|安排)(?:一?[个份])?计划(?:吧|一下)?[。！!？?\s]*$", Loose),
        SlStudyTalk = new(@"\b(?:exams?|finals?|mid-?terms?|tests?|quiz(?:zes)?|stud(?:y|ying)|revis(?:e|ion|ing))\b|复习|考试|期末|期中|小测|测验|备考", Loose),
        SlWhatChanged = new(@"^(?:那么?|[，,\s])*(?:你|我|咱们?)?(?:都|到底|究竟|刚)?(?:改|动|撤销|撤回|撤)(?:了)?(?:什么|啥|哪(?:些|里|儿))(?:了|啊|呢|来着)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlFineThen = new(@"^(?:行吧|那行(?:吧)?|那好(?:吧)?|好吧|那就这样(?:吧)?|没事了|可以了)[。！!\s]*$", RegexOptions.CultureInvariant),
        SlOfCourse = new(@"\b(?:drop|withdraw)\b|退|选", Loose),
        SlSignUp = new(SlLeadEn + @"(?:(?:please|can\s+you|could\s+you)\s+)?(?:sign\s+me\s+up|enrol?l?\s+me|register\s+(?:me|for\s+(?:it|that|this))|sign\s+up\s+for\s+(?:it|that|this))(?:\s+(?:for|to|in)\s+(?:it|that|this|the\s+[a-z ]{3,30}?))?(?:\s+(?:please|then|too))*\s*[.!?]*\s*$|" + SlLeadZh + @"(?:帮我|替我|给我|麻烦你?)(?:去)?(?:报个?名|报上名|登记|注册)(?:一下|吧|参加)*[。！!？?\s]*$"
            + "|" + SlLeadEn + @"(?:(?:please|can\s+you|could\s+you|i\s+(?:want|need|would\s+like|['’]d\s+like)\s+to|help\s+me)\s+)?(?:drop|withdraw\s+from)\s+(?:out\s+of\s+)?(?:(?:the|this|that|a|my)\s+)?(?:course|class|module|subject|[a-z]{2,4}\s?\d{3})\s*[.!?]*\s*$|" + SlLeadZh + @"(?:帮我|替我|给我|麻烦你?|我|想|要|能不能|可以)*(?:退(?:掉|选|了)?|选|加选|改选)(?:这|那|一)?(?:一)?(?:门|个)?(?:课|课程|科目|[A-Za-z]{2,4}\s?\d{3}(?:这门课|的课)?)(?:了|吗|吧|呢)*[。！!？?\s]*$", Loose),
        SlGetThere = new(SlLeadEn + @"how\s+(?:do|can|should)\s+(?:i|we)\s+(?:get|go)\s+(?:there|to\s+it)\s*\?*\s*$|^(?:那么?|请问|[，,\s])*(?:我)?(?:要|该)?怎么(?:去|走|过去|到那(?:里|儿)?)(?:啊|呢)?[？?。\s]*$", Loose),
        SlExamsLeft = new(SlLeadZh + @"(?:还(?:剩|有)(?:下)?(?:什么|哪些|啥|几[门场个])(?:考试)?(?:没考|要考|没有考|需要考|考试)|(?:什么|哪些|啥)(?:还)?没考)(?:了|啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlWhoToAsk = new(SlLeadEn + @"who\s+(?:do|can|should|could)\s+i\s+(?:ask|talk\s+to|email|contact|write\s+to)(?:\s+about\s+(?:it|that|this))?\s*\?*\s*$|" + SlLeadZh + @"(?:我)?(?:该|要|应该|可以|能)?(?:去)?(?:问谁|找谁(?:问|说)?|跟谁说|联系谁)(?:啊|呢)?[？?。\s]*$", Loose),
        SlFirstEn = new(SlLeadEn + @"(?:(?:which|what)\s+(?:one\s+)?(?:do\s+i\s+do\s+|should\s+i\s+(?:do|start\s+with)\s+|comes\s+|to\s+do\s+)?first|which\s+(?:one\s+)?(?:should\s+i\s+(?:do|start)\s+(?:with\s+)?first|do\s+i\s+start\s+with))\s*\?*\s*$", Loose),
        SlAfterIt = new(SlLeadEn + @"what(?:['’]?s|\s+is|\s+comes|\s+do\s+i\s+have)\s+(?:next\s+|on\s+)?(?:right\s+)?after\s+(?:it|that|this)\s*\?*\s*$|^(?:那么?|[，,\s])*(?:开|上|看|考|打|吃|弄|忙|做)完(?:了|以后|之后)?(?:我)?(?:还)?有(?:什么|啥|别的|其他的?)?(?:事情?|安排)?(?:吗|呢)?[？?。\s]*$", Loose),
        SlEarlierZh = new(SlLeadZh + @"(?:能不能|可不可以|可以|能)(?:再)?(?<w>早|晚)(?<l>(?:半个?|一个?|两个?|\d{1,2}\s*个?|十五|二十|三十|四十五?|五|十)\s*(?:小时|钟头|分钟|天))(?:开始|开|去)?(?:吗|么)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlGroupOne = new(SlLeadEn + @"(?:(?:what|how)\s+about\s+|and\s+)?the\s+(?<x>[^,.?!\n]{2,24}?)\s+one\s*\?*\s*$", Loose),
        SlNameIs = new(@"^(?:那么?|就|好|[，,\s])*名字(?:就)?(?:写成?|写上|用|取|起|叫做?|填)(?<x>[^，,。？?！!\n]{2,20}?)(?:吧|就行|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        SlDoThat = new(SlLeadEn + @"(?:do\s+(?:that|it|so)|go\s+ahead|yes(?:\s+do\s+(?:that|it))?)(?:\s+(?:then|please|pls))?\s*[.!]*\s*$|^(?:那|就|好的?|行|可以|嗯|[，,\s])*(?:就)?这(?:么|样)(?:改|办|定|来|弄)(?:吧|了)?[。！!\s]*$", Loose),
        SlRemindBefore = new(SlLeadEn + @"(?:please\s+)?(?:remind|notify|alert)\s+me\s+(?:before(?:hand)?(?:\s+(?:it|that|then))?|in\s+advance|when\s+it['’]?s\s+(?:close|near))\s*[.!]*\s*$", Loose),
        // a choice of two times for a thing that is there: "move the group meeting to Tuesday or Wednesday", 「小组会改到周三还是周四好」
        SlChoiceEn = new(SlLeadEn + @"(?:(?:should|shall|can|could|may)\s+(?:i|we|you)\s+|is\s+it\s+(?:better|best|ok(?:ay)?)\s+to\s+|please\s+|i\s+(?:want|need)\s+to\s+|let['’]?s\s+|do\s+(?:i|we)\s+)?(?:move|change|shift|push|reschedule|postpone|put|switch|bring)\s+(?<x>(?:the\s+|my\s+|our\s+)?[^,.?!\n]{2,40}?)\s+(?:(?:back|forward)\s+)?(?:to|on|at|for|until)\s+(?<a>[^,.?!\n]{1,24}?)\s+or\s+(?:(?:to|on|at)\s+)?(?<b>[^,.?!\n]{1,24}?)(?:\s+(?:instead|then|please|better))*\s*[?.!]*\s*$|"
            + SlLeadEn + @"(?:should|can|could|may)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{2,40}?)\s+be\s+(?:(?:on|at)\s+)?(?<a>[^,.?!\n]{1,24}?)\s+or\s+(?:(?:on|at)\s+)?(?<b>[^,.?!\n]{1,24}?)\s*\?*\s*$|"
            + SlLeadEn + @"(?<x>(?:the|my|our)\s+[^,.?!\n]{2,40}?)\s+to\s+(?<a>[^,.?!\n]{1,24}?)\s+or\s+(?:to\s+)?(?<b>[^,.?!\n]{1,24}?)\s*\?+\s*$", Loose),
        SlChoiceZh = new(SlLeadZh + @"(?:(?:组员|同学|他们|大家|老师|小组|有人)(?:在)?问(?:我)?)?(?:我们?)?(?:是不是|要不要|该|应该|想|要|能不能|可以|能)*(?:把|将)?(?<x>[^，,。？?！!\n]{0,12}?)(?:的时间)?(?:我们?)?(?:是|要|该|应该|想|可以|能|得|往后|往前)*(?:改|挪|推|移|放|调|换|延)(?:到|在|成|为)?(?<a>[^，,。？?！!\n]{1,12}?)(?:比较|更)?(?:好|合适|方便)?(?:呢)?[，,]?(?:还是|或者?|要么)(?:是)?(?:改|挪|推|移|放|调|换|延)?(?:到|在|成)?(?<b>[^，,。？?！!\n]{1,12}?)(?:比较|更)?(?:都行|都可以|好|合适|行|方便)?(?:一点|些)?(?:呢|啊|吧|吗)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlShouldEn = new(SlLeadEn + @"(?:should|shall)\s+(?:i|we)\s+(?:maybe\s+|just\s+)?(?:move|change|shift|push|reschedule|postpone|bring|switch)\s+(?<x>(?:the\s+|my\s+|our\s+)?[^,.?!\n]{2,40}?)\s+(?:(?:back|forward)\s+)?(?:to|on|until)\s+(?<a>[^,.?!\n]{1,24}?)(?:\s+(?:instead|then))?\s*\?*\s*$", Loose),
        SlShouldZh = new(SlLeadZh + @"(?:我们?)?(?:要不要|该不该|是不是(?:该|要|应该)|用不用|需不需要|应不应该)(?:把|将)?(?<x>[^，,。？?！!\n]{0,12}?)(?:改|挪|推|移|调|换|延)(?:到|在|成|为)(?<a>[^，,。？?！!\n]{1,12}?)(?:啊|呢|吗|好)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlEitherHourZh = new(@"(?<p>早上|上午|中午|下午|傍晚|晚上)(?<a>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点半?)(?<o>或者?|还是)(?<b>(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点半?)", RegexOptions.CultureInvariant),
        SlEitherHourEn = new(@"(?<![\d:.])(?<a>\d{1,2}(?:[:.][0-5]\d)?)(?:\s*(?<p>[ap]\.?m\.?)\s+or\s+(?<b>\d{1,2}(?:[:.][0-5]\d)?)(?!\s*[ap]\.?m|[\d:.]|\s*(?:days?|hours?|minutes?|mins?|weeks?|people|\w+s\b))|\s+or\s+(?<b>\d{1,2}(?:[:.][0-5]\d)?)\s*(?<q>[ap]\.?m\.?))", Loose),
        // "to Thursday, or Friday if Thursday is full", 「改到周四，周四满了就周五」
        SlElseEn = new(SlLeadEn + @"(?:(?:please|can\s+you|could\s+you|let['’]?s)\s+)*(?:move|change|shift|push|reschedule|postpone|put|switch|bring)\s+(?<x>(?:the\s+|my\s+|our\s+)?[^,.?!\n]{2,40}?)\s+to\s+(?<a>[^,.?!\n]{1,24}?)[,\s]+(?:or|and\s+if\s+not|if\s+not|otherwise|else)(?:\s+(?:to|on))?\s+(?<b>[^,.?!\n]{1,24}?)(?:\s+(?:if|when)\s+[^.?!\n]{3,40})?\s*[?.!]*\s*$", Loose),
        SlElseZh = new(SlLeadZh + @"(?:把|将)?(?<x>[^，,。？?！!\n]{0,12}?)(?:改|挪|推|移|调|换)(?:到|在|成)(?<a>[^，,。？?！!\n]{1,12}?)[，,；;\s]*(?:要是|如果|万一)?(?:[^，,。？?！!\n]{0,8}?)(?:满了|不行|没空|有事|冲突|撞了|不方便|不可以)(?:的话)?[，,]?(?:就|那就|再|则)?(?:改|挪|推|移|调|换)?(?:到|在|成)?(?<b>[^，,。？?！!\n]{1,12}?)[。！!\s]*$", RegexOptions.CultureInvariant),
        // "to Thursday or cancel it": two different wishes, and neither is done
        SlOrOff = new(@"\b(?:cancel|delete|remove|drop|skip)\s+(?<x>[^,.?!\n]{2,40}?)[,\s]+or\s+(?:just\s+|maybe\s+)?(?:move|change|shift|push|reschedule|postpone)\s+(?:it|that)\b|^(?:把|将)?(?<x>[^，,。？?！!\n]{1,12}?)(?:取消|删掉|删了|不开了)[，,]?(?:或者?|还是|要么)(?:干脆|直接|就)?(?:改|挪|推|移|调|换)(?:到|在|成)|\b(?:move|change|shift|push|reschedule|postpone)\s+(?<x>[^,.?!\n]{2,40}?)\s+to\s+[^,.?!\n]{1,24}?[,\s]+or\s+(?:just\s+|maybe\s+)?(?:cancel|delete|remove|drop|skip|leave)\b|^(?:把|将)?(?<x>[^，,。？?！!\n]{1,12}?)(?:改|挪|推|移|调|换)(?:到|在|成)[^，,。？?！!\n]{1,12}?[，,]?(?:或者?|还是|要么)(?:干脆|直接|就)?(?:取消|删掉|删了|不开了|不去了)", Loose),
        // 「小组会改到周四，我周五没空」: the clause on the day somebody is not free is no part of the change
        SlNotFreeZh = new(@"^(?<o>(?:因为|反正|可是|但是?|不过)?(?:我们?|他们?|她们?|大家|组员|同学|老师)?(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天](?:的?(?:上午|下午|晚上))?(?:我们?|他们?|她们?|大家|组员|同学|老师)?(?:没空|有事|不行|来不了|去不了|没时间|不方便|要上[课班]|有课|要考试|要出门|不在)(?:了|的|啊)?)[，,；;]\s*(?<r>[^，,。；;？?！!\n]{4,40}?)[。！!\s]*$|^(?<r>[^，,。；;？?！!\n]{4,40}?)[，,；;]\s*(?<o>(?:因为|反正|可是|但是?|不过)?(?:我们?|他们?|她们?|大家|组员|同学|老师)?(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天](?:的?(?:上午|下午|晚上))?(?:我们?|他们?|她们?|大家|组员|同学|老师)?(?:没空|有事|不行|来不了|去不了|没时间|不方便|要上[课班]|有课|要考试|要出门|不在)(?:了|的|啊)?)[。！!\s]*$", RegexOptions.CultureInvariant),
        SlNotFreeEn = new(@"^(?<o>(?:(?:because|but|sorry|well|and|so)[,\s]+)*(?:i|we|they|he|she|my\s+[a-z]+|ben|mia)\s*(?:can['’]?t|cannot|can\s+not|couldn['’]?t|(?:am|are|is|['’]m|['’]re)\s+(?:not\s+free|busy|away)|(?:have|has|['’]ve)(?:\s+got)?\s+(?:a\s+)?(?:class|classes|exam|exams|work|quiz|test))(?:\s+(?:come|make\s+it|do\s+it))?\s+(?:on\s+)?(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)[,;\s]+(?:so\s+)?(?<r>(?:please\s+|can\s+you\s+|let['’]?s\s+)?(?:move|change|shift|push|reschedule|postpone|put)\s+[^,;?!\n]{6,60}?)[.!\s]*$|^(?<r>(?:please\s+|can\s+you\s+|let['’]?s\s+)?(?:move|change|shift|push|reschedule|postpone|put)\s+[^,;?!\n]{6,60}?)[,;\s]+(?<o>(?:(?:because|but|sorry|well|and|as|since)[,\s]+)*(?:i|we|they|he|she|my\s+[a-z]+|ben|mia)\s*(?:can['’]?t|cannot|can\s+not|couldn['’]?t|(?:am|are|is|['’]m|['’]re)\s+(?:not\s+free|busy|away)|(?:have|has|['’]ve)(?:\s+got)?\s+(?:a\s+)?(?:class|classes|exam|exams|work|quiz|test))(?:\s+(?:come|make\s+it|do\s+it))?\s+(?:on\s+)?(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)[.!\s]*$", Loose),
        SlMovesToEn = new(@"\s(?:to|on|until)\s+(?:(?:this|next)\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|\d{1,2}\s+[a-z]{3,9}|[a-z]{3,9}\s+\d{1,2})\b", Loose),
        SlMovesTo = new(@"(?:改|挪|推|移|调|换|提前|推迟)(?:到|在|成|至)\s*(?:这|下)?个?(?:(?:周|星期|礼拜)[一二三四五六日天]|明天|后天|\d{1,2}[月日号])", RegexOptions.CultureInvariant),
        SlTwoHours = new(@"^\s*(?:(?:maybe|probably|like|around|about|say|start(?:ing)?|either|at|from|so|um+)\s+)*(?<a>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?)\s+or\s+(?:maybe\s+|at\s+)?(?<b>\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?)(?:\s+(?:maybe|or\s+so|i\s+think))*\s*[.!?]*\s*$|"
            + @"^(?:那|大概|可能|就|[，,\s])*(?<a>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点半?)(?:或者?|还是)(?<b>(?:早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点半?)(?:吧|都行|都可以|好|呢)*[。？?！!\s]*$", Loose),
        SlWeekOf = new(SlLeadEn + @"(?:which|what)\s+week\s+(?:is|are|will)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{3,30}?)(?:\s+(?:in|on|be))?\s*\?*\s*$|" + SlLeadZh + @"(?<x>[^，,。？?！!\n]{2,10}?)(?:是|在)?(?:第几周|哪一?周|哪个(?:星期|礼拜))[？?。\s]*$", Loose),
        SlHowLongLeft = new(SlLeadEn + @"how\s+(?:long|much\s+time)\s+do\s+i\s+(?:still\s+)?have\s+(?:left\s+)?(?:for|to\s+do|to\s+finish)\s+(?:it|that|this)\s*\?*\s*$", Loose),
        SlHowLongLeftZh = new(SlLeadZh + @"(?:我)?还(?:有|剩)(?:多久|多少时间|几天|多少天)[？?。\s]*$", RegexOptions.CultureInvariant),
        SlWhatMeant = new(@"^(?:那么?|你|这|这个|这句|那个|上面|[，,\s])*(?:说的?)?(?:是)?(?:什么|啥)意思(?:啊|呀|呢)?[？?。\s]*$|^(?:没|不|听不|看不|没听|没看)(?:懂|明白)(?:你说的?)?(?:啊|呢)?[。！!？?\s]*$|" + SlLeadEn + @"(?:what\s+do\s+you\s+mean(?:\s+by\s+(?:that|this))?|what\s+does\s+(?:that|this|it)\s+mean|i\s+(?:don['’]?t|do\s+not)\s+(?:understand|get\s+it)|meaning|huh)\s*[?.!]*\s*$", Loose),
        SlWhenDo = new(SlLeadEn + @"when\s+(?:do|should|must|shall)\s+(?:i|we)\s+(?:have\s+to\s+|need\s+to\s+)?(?<x>(?!i\b)[a-z][^,.?!\n]{4,40}?)(?:\s+by)?\s*\?*\s*$", Loose),
        SlWhenDoZh = new(SlLeadZh + @"(?:我)?(?:什么时候|哪一?天|几号)(?:我)?(?:要|得|该|去|之前)*(?<x>[^，,。？?！!\s]{2,10}?)(?:呢|啊|来着|的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlFirstExam = new(SlLeadZh + @"(?:你|再|帮我)*(?:提醒(?:一下)?我(?:一下)?[，,\s]*)?(?:哪(?:一?[门个场科]|门)(?:课|考试|科目)?(?:是)?(?:最)?先考(?:试)?|(?:最)?先考(?:的是|哪)[^，,。？?\n]{0,6})(?:来着|呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        SlSkip = new(@"不去|不来|翘|缺席|逃|\b(?:skip|miss|not\s+go|not\s+come|don['’]?t\s+go)\b", Loose),
        SlGoAfterAllZh = new(SlLeadZh + @"(?:那)?我?(?:还是|就)(?:去|来|参加)(?:一下|一趟)?(?:吧|好了|算了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        SlGoAfterAll = new(SlLeadEn + @"(?:(?:fine|alright|then)[,\s]+)*i(?:['’]?ll|\s+will|['’]?d\s+better|\s+should)\s+(?:just\s+)?(?:go|come|attend)(?:\s+(?:then|anyway|after\s+all))?\s*[.!]*\s*$", Loose),
        // 「提醒我哪门课先考」: asked, and nothing to be reminded of
        SlRemindAsk = new(SlLeadZh + @"(?:你|再|帮我)*提醒(?:一下)?我(?:一下)?[，,\s]*(?=(?:哪|什么时候|几[点号月]|多少|谁|第几)[^，,。\n]{1,24}$)", RegexOptions.CultureInvariant);

    /// <summary>Whole questions in other words: "what was the assignment worth", "is the meeting on Tuesday or Wednesday", "show me January", "I think I have two things on Tuesday".</summary>
    private async Task<string?> SlPlainerAsync(string text, bool english, int before, CancellationToken ct)
    {
        if (await TpPlainerAsync(text, english, before, ct).ConfigureAwait(false) is { } spoken) return spoken;
        if (await TrPlainerAsync(text, english, before, ct).ConfigureAwait(false) is { } round) return round;
        if (english && WhenXIs.Match(text) is { Success: true } whenIs) return $"when is {whenIs.Groups["x"].Value}?";
        if (english && SlWasWorth.Match(text) is { Success: true } worth && PlanTable.IsCourseWork(worth.Groups["x"].Value.Trim())) return $"how much is the {worth.Groups["x"].Value.Trim()} worth?";
        if (SlDueAll.IsMatch(text) && !(_planTalk is { } ofPlan && _turnNo - ofPlan.Turn <= 2 && PlanTable.KindIn(text) is not null) && !await OnlyInPlanAsync(text, ct).ConfigureAwait(false)) return english ? "whats due" : "有哪些要交的";   // 「作业什么时候交」 after the late rule of the plan is of that plan
        if ((english ? SlEitherEn : SlEitherZh).Match(text) is { Success: true } either && IsWhen(either.Groups["a"].Value) && IsWhen(either.Groups["b"].Value) && await SlOneAsync(either.Groups["x"].Value, ct).ConfigureAwait(false) is { } its) return english ? $"when is the {its}?" : $"{its}是什么时候";
        if ((english ? SlThinkEn : SlThinkZh).Match(text) is { Success: true } think) return english ? "what do I have " + OnDay(think.Groups["d"].Value) + "?" : think.Groups["d"].Value + "有什么安排";
        if ((english ? SlLooksEn : SlLooksZh).Match(text) is { Success: true } looks) return english ? "what do I have " + OnDay(looks.Groups["d"].Value) + "?" : looks.Groups["d"].Value + "有什么安排";
        if (!english && SlTheMeeting.Match(text) is { Success: true } meeting && await SlOneAsync("开会", ct).ConfigureAwait(false) is { } its0) return text.Remove(meeting.Index, meeting.Length).Insert(meeting.Index, its0);
        if (!english && SlWhatChanged.IsMatch(text)) return "我刚才改了什么";
        if (!english && SlFineThen.IsMatch(text) && _offeredTurn != before && !(CurrentFrame is { } waits && PendingStaged(waits).Count > 0)) return "好的";
        if (!english && SlExamsLeft.IsMatch(text)) return "我还有几场考试";
        if (english && SlFirstEn.IsMatch(text) && _last.Said is { Length: > 0 } && _listedTurn == before) return "what should I do first?";
        if (english && SlRemindBefore.IsMatch(text)) return "remind me about it";
        if (english && SlGroupOne.Match(text) is { Success: true } groupOne && await SlNamedAsync(groupOne.Groups["x"].Value, ct).ConfigureAwait(false) is { } itsOne) return $"when is the {itsOne}?";
        if (!english && SlNameIs.Match(text) is { Success: true } nameIs) return "名字改成" + nameIs.Groups["x"].Value.Trim();
        // "what's after it?", 「开完还有什么」, 「能早一个小时吗」: of the thing told last
        if ((SlAfterIt.IsMatch(text) || !english && SlEarlierZh.IsMatch(text)) && await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } toldOf)
        {
            if (!english && SlEarlierZh.Match(text) is { Success: true } shift) return toldOf.Card is null ? $"{toldOf.Name}能{shift.Groups["w"].Value}{shift.Groups["l"].Value}吗" : $"{(shift.Groups["w"].Value == "早" ? "提前" : "推迟")}{shift.Groups["l"].Value}";
            return toldOf is { Card: not null, Task: false, End: { } itsEnd } ? english ? $"What is on {DayText(toldOf.Day, true)} after {itsEnd:HH:mm}?" : $"{DayText(toldOf.Day, false)}{itsEnd:HH:mm}以后有什么安排？"
                : english ? $"what is after the {toldOf.Name}?" : $"{toldOf.Name}之后还有什么安排";
        }

        // after 「先做哪个」 the first of what was listed
        if (!english && SlHowLongLeftZh.IsMatch(text) && _dayListed is { Count: > 1 } listZh && _listedTurn == before && Regex.IsMatch(_last.Said ?? string.Empty, "先", RegexOptions.CultureInvariant) && await OfLineAsync(listZh[0], null, _turnNo, ct).ConfigureAwait(false) is { } firstZh) return $"离{firstZh.Name}还有几天";
        if (!english && SlFirstExam.IsMatch(text)) return "下一场考试是什么时候";
        // 「什么时候还书」, "when do I return the book": the one thing ahead that holds these words
        if ((english ? SlWhenDo : SlWhenDoZh).Match(text) is { Success: true } whenDo && !SaysDay(whenDo.Groups["x"].Value)
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => TpHolds(whenDo.Groups["x"].Value.Trim(), a.Title)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.Ordinal).ToList() is [var only9]) return english ? $"when is the {only9}?" : $"{only9}是什么时候";
        // 「什么时候开会」 with one meeting ahead
        if (!english && SlWhenDoZh.Match(text) is { Success: true } whenMeet && whenMeet.Groups["x"].Value is "开会" or "开组会" or "碰头" && await SlNamedAsync("开会", ct).ConfigureAwait(false) is { } theMeeting) return $"{theMeeting}是什么时候";
        if (!english && SlRemindAsk.Match(text) is { Success: true } asksOnly) return text[asksOnly.Length..];
        // 「那我还是去吧」 after "can I skip the group meeting?": it stays as it is, and is no entry of its own (3B, 12-26)
        if ((english ? SlGoAfterAll : SlGoAfterAllZh).IsMatch(text) && _last.Said is { Length: > 0 } skipped && (SaidBefore(1).Append(skipped).Any(s => SlSkip.IsMatch(s)))) return english ? "never mind" : "不改了";
        if (SlHowLongLeft.IsMatch(text)) return _dayListed is { Count: > 1 } several && _listedTurn == before && Regex.IsMatch(_last.Said ?? string.Empty, @"\bfirst\b", Loose) && await OfLineAsync(several[0], null, _turnNo, ct).ConfigureAwait(false) is { } firstOf ? $"how many days until the {firstOf.Name}?" : "how long until it?";
        // "should I move the group meeting to Thursday?": when it would be, and what else is on then
        if ((english ? SlShouldEn : SlShouldZh).Match(text) is { Success: true } should && SlIsWhen(should.Groups["a"].Value, english))
        {
            var what = should.Groups["x"].Value.Trim();
            if ((what.Length == 0 || SlPronoun.IsMatch(what) ? (await FocusAsync(2, ct).ConfigureAwait(false))?.Name : await SlOneAsync(what, ct).ConfigureAwait(false)) is { Length: > 1 } its1)
                return english ? $"is it possible to move the {its1} to {should.Groups["a"].Value.Trim()}?" : $"{its1}能改到{should.Groups["a"].Value.Trim()}吗";
        }

        // "a plan" right after the exam or the days left to study were talked of
        if (SlPlanAlone.IsMatch(text) && (_turns.TakeLast(4).Any(t => SlStudyTalk.IsMatch(t.Question)) || _dayListed is [var told] && SlStudyTalk.IsMatch(told))) return english ? "make me a study plan" : "给我排个学习计划";
        // "2 days?" after the late rule was told, and "who do I ask?"
        if (_last.Said is { Length: > 0 } last && SlLateSaid.IsMatch(last) && english && SlDaysLate.Match(text) is { Success: true } late) return $"what if I hand {(PlanSpoken() is { Length: > 1 } lateOf ? "the " + lateOf : "it")} in {late.Groups["n"].Value} days late?";
        if (SlWhoToAsk.IsMatch(text) && (_planTalk is { } plan && _turnNo - plan.Turn <= 3 || _turns.TakeLast(3).Any(t => SlLateSaid.IsMatch(t.Question)))) return english ? "who is the lecturer?" : "老师叫什么名字";
        if (SlAllThat.IsMatch(text) && (_listedTurn == before || _dayBefore is var (_, asked) && asked == before)) return english ? "anything else?" : "还有别的吗";
        if (TalkDay() is { } day)
        {
            if (SlWholeDay.IsMatch(text)) return english ? $"am I free on {DayText(day, true)}?" : $"{DayText(day, false)}我有空吗";
            if (_dayBefore is ({ Free: true }, _) && SlBookFor.Match(text) is { Success: true } book && book.Groups["x"].Value.Trim() is { Length: > 1 } x && !SaysDay(x) && !HourSaid.IsMatch(x) && !SlPronoun.IsMatch(x)) return english ? $"put {x} on {DayText(day, true)}" : $"加个日程，{DayText(day, false)}{x}";
            if ((english ? SlIfAddEn : SlIfAddZh).Match(text) is { Success: true } add && !SaysDay(text))
            {
                _wished = (WithoutGe(add.Groups["x"].Value.Trim()), _turnNo);
                var at = add.Groups["h"].Value.Trim();
                // "at 3", 「三点」 of a plan for the day is the afternoon
                if (english && Regex.IsMatch(at, @"\s[1-6](?::[0-5]\d)?$", Loose)) at += "pm";
                if (!english && Regex.IsMatch(at, "^(?:[1-6]|[一二两三四五六])点", RegexOptions.CultureInvariant)) at = "下午" + at;
                return english ? $"am I free on {DayText(day, true)} {at}?" : $"{DayText(day, false)}{at}有空吗";
            }
        }

        return null;

        bool IsWhen(string s) => SlIsWhen(s, english);
        static string OnDay(string d) => Regex.IsMatch(d, @"^(?:this|next)\b|^(?:today|tomorrow)$", Loose) ? d : Regex.IsMatch(d, @"day\b", Loose) ? "on " + d : "in " + d;
    }

    /// <summary>A day or an hour, and nothing else.</summary>
    private bool SlIsWhen(string s, bool english)
    {
        var w = Regex.Replace(s.Trim(), @"\s+(?:on|at)\s+(?=[a-z\d])|^(?:on|at|to)\s+", " ", Loose).Trim();
        if (w.Length == 0) return false;
        // "11 on Monday", "Monday 10am": the hour beside the day
        if (english && Regex.Replace(w, @"^\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?\s+(?=[a-z])|(?<=[a-z])\s+\d{1,2}(?:[:.][0-5]\d)?\s*(?:[ap]\.?m\.?)?$", string.Empty, Loose) is var onlyDay && onlyDay != w) return SaysDay("on " + onlyDay) && ContentOf(IntentFrame.WithoutDatesAndTimes(onlyDay)).Length == 0;
        if (Regex.IsMatch(w, @"^\d{1,2}$|^(?:in\s+)?(?:the\s+)?(?:morning|afternoon|evening)$|^(?:早上|上午|中午|下午|傍晚|晚上)$", Loose)) return true;
        var (day, hour) = (SaysDay(english ? "on " + w : w), HourSaid.IsMatch(english ? "at " + w : w) || BareHourIn(english ? "at " + w : w) is not null);
        return (day || hour) && ContentOf(Regex.Replace(IntentFrame.WithoutDatesAndTimes((english ? day ? "on " : "at " : string.Empty) + w), @"^\s*(?:on|at)\b|\b(?:on|at)\s*$", string.Empty, Loose)).Length == 0;
    }

    /// <summary>"Monday at 10 or 11", "10 or 11 on Monday", 「周一十点还是十一点」: the day said once belongs to both.</summary>
    private (string A, string B) SlBothDays(string a, string b, bool english)
    {
        bool Hour(string s) => HourSaid.IsMatch(english ? "at " + s : s) || BareHourIn(english ? "at " + s : s) is not null || Regex.IsMatch(s, @"^\d{1,2}$");
        bool Day(string s) => SaysDay(english ? "on " + s : s);
        string Said(string s) => Regex.Match(s, english ? @"(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|(?:the\s+)?\d{1,2}(?:st|nd|rd|th)|\d{1,2}\s+[a-z]{3,9}\b" : @"(?:这|本|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[日号]", Loose).Value;
        if (Day(a) && Hour(a) && !Day(b) && Said(a) is { Length: > 0 } first) return (a, english ? $"{first} at {Regex.Replace(b, @"^at\s+", string.Empty, Loose)}" : first + b);
        if (Day(b) && Hour(b) && !Day(a) && Said(b) is { Length: > 0 } then) return (english ? $"{then} at {Regex.Replace(a, @"^at\s+", string.Empty, Loose)}" : then + a, english && Regex.Match(b, @"^(?<h>\d{1,2}\S*(?:\s*[ap]\.?m\.?)?)\s+on\s+", Loose) is { Success: true } on ? $"{then} at {on.Groups["h"].Value}" : b);
        return (a, b);
    }

    /// <summary>Two times are named for one thing: when each would be and whether something else is on then; the next sentence says which.</summary>
    private async Task<ChatReply?> ChoiceOfTimesAsync(string x, string a, string b, bool english, CancellationToken ct)
    {
        // 「放下周五...算了还是下礼拜四」: the second one is chosen
        if (System.Text.RegularExpressions.Regex.IsMatch(a, @"算了|不对|错了|等等|不不|\b(?:no|wait|actually|scratch|sorry)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return null;
        var it = x.Length == 0 || SlPronoun.IsMatch(x) ? await FocusAsync(2, ct).ConfigureAwait(false) : await SlOneAsync(x, ct).ConfigureAwait(false) is { } name ? await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) : null;
        if (it is null || await TargetOfAsync(it, ct).ConfigureAwait(false) is not { } target) return null;
        Log?.Invoke("two times are named, and neither is chosen");
        (a, b) = SlBothDays(a, b, english);
        List<string> lines = [];
        string? best = null;
        foreach (var to in target.Block is { } ? (string[])[a, b] : [])
        {
            var kept = (_frame, _changeAsk, _changeWhen, _lastChange, _dayListed);
            (_onlyIf, _wouldBe, _wouldBeAt) = (true, false, null);
            try
            {
                await ChangeMissingAsync(english ? $"move {it.Name} to {to}" : $"把{it.Name}改到{to}", CurrentFrame, ct).ConfigureAwait(false);
            }
            finally
            {
                _onlyIf = false;
                (_frame, _changeAsk, _changeWhen, _lastChange, _dayListed) = kept;
            }

            if (_wouldBeAt is not { Start.Length: 5 } at) break;
            var day = at.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var until = at.End.Length == 5 ? at.End : at.Start;
            var over = (await Schedule.ListRangeAsync(day, day, ct).ConfigureAwait(false)).Where(o => o.Id != target.Block!.Id && o.Start is { Length: 5 } && string.CompareOrdinal(o.Start, until) < 0 && string.CompareOrdinal(o.End is { Length: 5 } ? o.End : o.Start, at.Start) > 0)
                .Select(o => FrameMessages.DayLine(at.Day, o.Start, o.End, PlannerTools.Told(o))).ToList();
            var same = at.Day == target.Date && at.Start == target.Start && at.End == target.End;
            if (!same && over.Count == 0) best ??= to;
            lines.Add(FrameMessages.T294Line(FrameMessages.When(at.Day, at.Start, at.End.Length == 5 ? at.End : null, false), over, same));
        }

        _wouldBeAt = null;
        var asks = AskWhen(target);
        _twoTimes = (it.Name, a, b, best ?? a, _turnNo);
        return lines.Count == 2 ? asks with { Answer = FrameMessages.T294(target.Title, WhenShown(target), lines) } : asks;
    }

    /// <summary>The one thing ahead that the words name, also by its kind alone: "the meeting", 「开会」, "the exam".</summary>
    private async Task<string?> SlOneAsync(string words, CancellationToken ct)
    {
        if (await SlNamedAsync(words, ct).ConfigureAwait(false) is { } name) return name;
        var x = Regex.Replace(words.Trim(), @"^(?:the|my|our|that)\s+|^(?:我们?的?|那个|这个)", string.Empty, Loose).Trim();
        // "the group thing", 「小组那个」
        if (Regex.Replace(x, @"\s+(?:thing|one|stuff|event|entry)$|(?:的|那|这)?(?:个|件)(?:事情?)?$", string.Empty, Loose).Trim() is { Length: > 1 } shorter && shorter != x && await SlNamedAsync(shorter, ct).ConfigureAwait(false) is { } loose) return loose;
        var of = Regex.IsMatch(x, "^(?:(?:group\\s+)?meeting|开会|会议?|碰头)$", Loose) ? TitleMeet : Regex.IsMatch(x, "^(?:exam|test|final|考试|期末|期末考)$", Loose) ? TitleExam : Regex.IsMatch(x, "^(?:class|lecture|上课|课)$", Loose) ? TitleClass : null;
        return of is not null && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && of.IsMatch(a.Title)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var only] ? only : null;
    }

    /// <summary>
    /// A new thing said while the day or the hour of another one is asked ("add pick up mum at 3" to "which day is …?"): it is read afresh, and the answer says that the other one was not put down.
    /// </summary>
    private string? SlNewThing(string message, OpenFrame open, bool english)
    {
        if (open.StagedIds.Count > 0 || open.Waiting is not ("date" or "time" or "ampm" or "conflict") || message.Length > 90 || AsksByForm(message) || Corrects.IsMatch(message) && !english) return null;
        var title = TitleFromSentence(message).Trim();
        var adds = (english ? SlAddEn : SlAddZh).IsMatch(message);
        // "add pick up mum at 3" beside "mum is coming", 「加一个三点接我妈」 beside 「我妈」: more than the name that is asked about, with an hour of its own (12-26)
        var ofIts = open.Title.Length > 0 && (NamedIn(message, open.Title, strict: false) > 0 || title.Contains(open.Title, StringComparison.OrdinalIgnoreCase));
        var another = adds && ofIts && open.Waiting is "date" or "time" && title.Length > open.Title.Length - (english ? 4 : 0) && !title.Equals(open.Title, StringComparison.OrdinalIgnoreCase) && !(english && title.StartsWith(open.Title, StringComparison.OrdinalIgnoreCase)) && (HourSaid.IsMatch(message) || BareHourIn(message) is not null);
        if (title.Length < 2 || ContentOf(title).Length < 2 || SlPronoun.IsMatch(title) || open.Title.Length > 0 && (ofIts && !another || open.Title.Contains(title, StringComparison.OrdinalIgnoreCase))) return null;
        // 「周日晚上八点看电影」 while it is asked which of the days the gym is on: a day, an hour and a name of its own
        if (open.Waiting == "conflict")
        {
            if (!SaysDay(message) || !HourSaid.IsMatch(message) && BareHourIn(message) is null || TrBusy.IsMatch(message) || title.Length < (english ? 4 : 2)) return null;
            _putAway = (FrameMessages.T291(open.Title), _turnNo);
            return adds ? message : english ? "add " + Regex.Replace(message, @"^\s*(?:(?:and|then|also)\s+)+", string.Empty, Loose) : "加个日程，" + message;
        }

        // "and dinner with her at 7", 「晚上七点一起吃饭」: an hour and a name of its own, when the first thing has its hour already or is asked for the half of the day
        var itsHour = (open.Waiting == "date" && open.Start is not null || open.Waiting == "ampm" || open.Waiting == "time" && SlAlsoThing.IsMatch(message) && !SlMakesIt.IsMatch(message)) && (HourSaid.IsMatch(message) || BareHourIn(message) is not null) && (english ? Regex.IsMatch(message, @"^\s*(?:and|then|also)\b", Loose) || open.Waiting == "ampm" && SlSoVerb.IsMatch(message) && !SlMakesIt.IsMatch(message) : (title.Length >= 3 || SlAlsoThing.IsMatch(message)) && !SlNoName.IsMatch(title));
        if (!adds && !itsHour) return null;
        if (!adds) message = english ? "add " + Regex.Replace(message, @"^\s*(?:(?:and|then|also)\s+)+|^\s*so\s+(?:(?:i|we)\s+)?(?:(?:need|have|want|gotta|must|should)\s+(?:to\s+)?)?", string.Empty, Loose) : "加个日程，" + message;
        if (open.Title.Length > 0 && !another && !Regex.IsMatch(open.Title, @"^(?:she|he|they|it|we|i|her|his|their)\b|^[她他它]", Loose)) _putAway = (FrameMessages.T291(open.Title), _turnNo);
        // the day of a remark before it is nearer than the question of the program in between
        // 「晚上七点一起吃饭」 while the half of the day is asked for Saturday's haircut: the same day
        if ((!adds || another || english && Regex.IsMatch(message, @"\b(?:with|for|to)\s+(?:him|her|them)\b|\b(?:then|too|also|as\s+well)\b", Loose) || !english && Regex.IsMatch(message, "跟[他她它]|和[他她]|带[他她]|接[他她]|也|再")) && open.Date is { } same && !SaysDay(message)) return english ? $"{message.TrimEnd(' ', '.', '!')} on {DayText(same, true)}" : SlHourAtZh.Match(message) is { Success: true } sameHour ? message.Insert(sameHour.Index, DayText(same, false)) : message;
        return _saidDay is var (day, at) && _turnNo - at <= 5 && !SaysDay(message) ? english ? $"{message.TrimEnd(' ', '.', '!')} on {DayText(day, true)}" : SlHourAtZh.Match(message) is { Success: true } hour ? message.Insert(hour.Index, DayText(day, false)) : message : message;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-26 "can I skip the group meeting?": that is not the program's to say. <paramref name="who"/>: 1 a class or an exam, 2 a meeting of the group.</summary>
    public static string T290(string line, int who) => PromptLanguage.A(
        $"能不能不去，要问{(who == 1 ? "老师" : who == 2 ? "组员" : "那边的人")}，我这里看不出来。这一条还在：{line}。真不去了，到日历页点它，再点「删除」；想换时间，说改到哪天、几点就行。",
        $"Whether you can miss it is up to {(who == 1 ? "your lecturer" : who == 2 ? "your group" : "the people there")}; I can't see that here. It is still there: {line}. If you are not going, delete it on the Calendar page; to move it, say the new day or time.",
        $"Sama ada anda boleh tidak hadir perlu ditanya kepada {(who == 1 ? "pensyarah" : who == 2 ? "ahli kumpulan" : "pihak berkenaan")}; saya tidak dapat mengetahuinya di sini. Entri ini masih ada: {line}. Jika tidak pergi, padamkannya di halaman Kalendar; untuk mengalihkannya, nyatakan hari atau masa baharu.");

    /// <summary>"which week is worst?": the week with most in it, of the ten weeks ahead.</summary>
    public static string T292(IReadOnlyList<DateTime> weeks, int count, IReadOnlyList<string> lines)
    {
        string Week(DateTime monday) => PromptLanguage.A($"{PlainDay(monday)}到{PlainDay(monday.AddDays(6))}", $"{PlainDay(monday)} to {PlainDay(monday.AddDays(6))}", $"{PlainDay(monday)} hingga {PlainDay(monday.AddDays(6))}");
        var list = "\n- " + string.Join("\n- ", lines);
        return weeks.Count == 1
            ? PromptLanguage.A($"最忙的是{Week(weeks[0])}这一周，有 {count} 件：{list}", $"The busiest week is {Week(weeks[0])}, with {count}:{list}", $"Minggu paling sibuk ialah {Week(weeks[0])}, dengan {count} perkara:{list}")
            : PromptLanguage.A($"这几周一样多，每周 {count} 件：{string.Join("、", weeks.Take(4).Select(Week))}：{list}", $"These weeks are equally full, with {count} each: {string.Join("; ", weeks.Take(4).Select(Week))}:{list}", $"Minggu-minggu ini sama sibuk, {count} perkara setiap minggu: {string.Join("; ", weeks.Take(4).Select(Week))}:{list}");
    }

    /// <summary>Two times were named for one thing, and neither was chosen.</summary>
    public static string T294(string title, string was, IReadOnlyList<string> lines)
    {
        var list = "\n- " + string.Join("\n- ", lines);
        return PromptLanguage.A($"「{Bare(title)}」现在是 {was}。你说的两个时间：{list}\n要改到哪个，说出来就改。", $"\"{Bare(title)}\" is on {was} now. The two times you name:{list}\nSay which one and I'll change it.",
            $"\"{Bare(title)}\" kini pada {was}. Dua masa yang anda sebut:{list}\nNyatakan yang mana satu dan saya akan mengubahnya.");
    }

    public static string T294Line(string when, IReadOnlyList<string> over, bool now) => when + (now ? PromptLanguage.A("：现在就是这个时间", ": that is when it is now", ": sama dengan masa sekarang")
        : over.Count == 0 ? PromptLanguage.A("：那时没有别的安排", ": nothing else is on then", ": tiada entri lain pada masa itu")
        : PromptLanguage.A($"：会撞上 {string.Join("；", over.Take(3))}", $": it would overlap with {string.Join("; ", over.Take(3))}", $": akan bertindih dengan {string.Join("; ", over.Take(3))}"));

    /// <summary>"sign me up".</summary>
    public static string T293() => PromptLanguage.A("我不能替你报名，这一步要你自己来。", "I can't sign up for you, so that is left to you.", "Saya tidak boleh mendaftar bagi pihak anda, jadi langkah ini perlu anda buat sendiri.");

    /// <summary>"i want to drop the course": the school does it, and nobody here.</summary>
    public static string T293Course() => PromptLanguage.A("选课、退课我办不了，要你自己到学校的选课系统或教务处办。办好以后，不用的日程可以在日历页删掉。", "I can't add or drop a course for you: that is done in the school's own registration system or at its office. Afterwards you can delete the entries you no longer need on the Calendar page.",
        "Saya tidak boleh menambah atau menggugurkan kursus untuk anda: perkara itu dibuat dalam sistem pendaftaran universiti atau di pejabatnya. Selepas itu, entri yang tidak diperlukan boleh dipadamkan di halaman Kalendar.");

    /// <summary>Several cards wait, and the student says that they are right.</summary>
    public static string T19Many(int count) => PromptLanguage.A($"这 {count} 条都还在等你确认：点每张卡片上的「{InterfaceNames.Confirm}」。", $"{count} cards are still waiting: click \"{InterfaceNames.Confirm}\" on each of them.", $"{count} kad masih menunggu: klik \"{InterfaceNames.Confirm}\" pada setiap kad.");

    /// <summary>"7 or 8" to "What time?".</summary>
    public static string T295(string a, string b) => PromptLanguage.A($"「{a}」和「{b}」选哪个？说一个就行。", $"Which one, \"{a}\" or \"{b}\"?", $"Yang mana satu, \"{a}\" atau \"{b}\"?");

    /// <summary>The thing whose day was still asked when another one was said.</summary>
    public static string T301(string told) => PromptLanguage.A($"我刚才说的是：\n{told}\n哪里不清楚，就说那个词，或者换个说法再问。", $"I said this:\n{told}\nSay which word is not clear, or ask it another way.", $"Yang saya nyatakan tadi:\n{told}\nNyatakan perkataan yang kurang jelas, atau tanya dengan cara lain.");

    public static string T291(string name) => PromptLanguage.A($"「{Bare(name)}」还没有加，时间还没说全。要加，就连名字带日子和钟点再说一次。",
        $"\"{Bare(name)}\" was not added: its time is not complete yet. To add it, say its name with the day and the time.",
        $"\"{Bare(name)}\" belum ditambah: masanya belum lengkap. Untuk menambahnya, nyatakan namanya bersama hari dan masa.");
}
