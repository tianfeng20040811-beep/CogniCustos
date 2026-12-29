using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, evening: the seventh lot of long talks, over the calendar, the tasks, the course plan and the guide at once. What is said next leans on what was told last: "then put study there", 「哪件事最久」, "no, a day later",
/// "2pm is fine", "and again on Monday, same time", "I finished everything". Most of them had no answer, two were written down under a wrong name.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The turn that said repeats every week are not possible yet; the turn that asked which of the tasks are done.</summary>
    private int _weeklyAt = -9, _allDoneAsked = -9;

    /// <summary>"move the dentist to next week", and the day of that week was asked for.</summary>
    private (string Name, DateTime Day, int Turn)? _nextWeekMove;

    private static readonly Regex
        WkHalfAloneZh = new(@"^(?:不对|不是|错了?|不|是|应该是?|改成?|改到|换成|我?说的是|那|就|哦|啊|噢|[，,\s])*(?:凌晨|早上|早晨|上午|(?<l>中午|下午|傍晚|晚上))(?:的|吧|啊|哦|呢|才对|不是(?:上午|下午|晚上|早上)|[，,。.！!\s])*$", RegexOptions.CultureInvariant),
        WkHalfAloneEn = new(@"^(?:(?:no|nope|sorry|oh|wait|actually|i\s+mean(?:t)?|it['’]?s|its|it\s+is|make\s+(?:it|that)|(?:it\s+)?should\s+be|change\s+(?:it|that)\s+to|in|at|the|that['’]?s|is|was)[,.\s]+)*(?:morning|a\.?m|(?<l>afternoon|evening|night|noon|p\.?m))\b\.?(?:[,\s]+(?:please|pls|sorry|instead|not\s+(?:in\s+)?(?:the\s+)?(?:morning|afternoon|evening|night|am|pm)))*\W*$", Loose);

    private void ForgetTalkMore()
    {
        (_workedHours, _countedDays, _onlyBack, _nowCalled, _shareOfTwo) = ([], [], null, [], null);
        (_changeSaid, _askedOf, _saidNow, _workedDay, _whenAskedAt, _onlySpokenAt, _leftTask) = (null, null, null, null, -9, -9, null);
        (_halfGuess, _tickAsked) = (null, -9);
        (_asItWas, _noonTaken, _cardWaitsAgain) = (-9, -9, -9);
        (_pkAt, _mannerAsked) = (-9, null);
        (_dpAt, _dpRead, _dpWhole, _cwOver) = (-9, null, null, null);
        (_evEnd, _elAsked) = (-9, -9);
        (_guidePage, _guideUnsaid, _kindSure) = (null, false, 1);
        (_plainLetter, _tcNowhere, _planRowsAt) = (null, null, -9);
        (_ftHead, _ftSwapped, _ftNoteOff, _ftUnsure, _ftKept, _ftRights, _ftMaybe) = (null, -9, -9, -9, -9, -9, null);
        (_seOf, _seTouched, _seIds, _seTyped) = (null, [], new Dictionary<string, string>(), null);
        _seDays.Clear();
        (_seSure, _seOwn) = (0, 0);
        (_arThings, _arWay, _arShow) = ([], null, 0);
        (_arFirst, _arTimed, _arListAt, _arSplit) = (0, 0, 0, null);
        _arWritten.Clear();
        _arHours.Clear();
        (_arHoursOf, _ownHead, _evPart, _evRun, _evDays, _evShop, _evAlso, _evQuestion, _evKnew) = (0, null, null, null, null, null, null, 0, 0);
        _rightedFrom.Clear();
        _textKept = null;
        _withLast.Clear();
        (_leanedOn, _leansNow, _oneRead, _oneRaw, _ownRemarkAt, _forgetOf) = (null, null, null, null, -1, null);
        (_oneMoreAt, _endPutRight, _itselfAt, _stillAsked, _daysDropped) = (0, 0, -9, null, null);
        (_weeklyAt, _allDoneAsked, _nextWeekMove) = (-9, -9, null);
        ForgetNextSaid();
        ForgetPast();
        ForgetSlips();
    }

    private static readonly Regex
        TmMeanEn = new(LtLeadEn + @"(?:i\s+mean(?:t)?|what\s+i\s+mean\s+is|my\s+question\s+is|i\s+was\s+asking)\s*[,:]?\s+(?=\S)", Loose),
        TmMeanZh = new(@"^(?:(?:不是|不对|哦|啊|呃)[，,\s]*)?(?:我是(?:说|问|想问)|我的意思是|意思是|我想问的是|我问的是)[，,：:\s]*", RegexOptions.CultureInvariant),
        TmFreeEn = new(LtLeadEn + @"(?:(?:am\s+i|are\s+we|will\s+i\s+be)\s+(?:actually\s+|really\s+|even\s+)?(?:free|available|busy)|do\s+i\s+have\s+(?:any\s+)?(?:free\s+)?time)(?:\s+(?:then|that\s+day|or\s+not))?\s*\?*\s*$", Loose),
        TmFreeZh = new(@"^(?:那|所以|[，,\s])*(?:我们?)?(?:到底|究竟)?(?:有没有(?:空|时间)|有空|有时间|忙)(?:吗|么|不忙|不)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmThereEn = new(LtLeadEn + @"(?:(?:let['’]?s|i['’]?ll|i\s+will|i\s+want\s+to|we\s+can)\s+)*(?:put|add|schedule|fit|squeeze|slot|place|plan|have)\s+(?<x>(?!(?:it|that|this|them|me|something|anything|nothing)\b)[^,.;?!\n]{2,50}?)\s+(?:in\s+)?(?:there|then)(?<z>(?:\s+(?:at|from|for|until|around)\b[^,.;?!\n]{1,30})?)(?:\s+(?:please|pls))?\s*[.!]*\s*$", Loose),
        TmThenZh = new(@"^(?:(?:好的?|行|嗯|ok)[，,\s]*)?那(?:么|就|我就|天就)?[，,\s]*(?:安排|放|加|排|用来|留给|拿来)(?:个|一?下|一个|点)?(?<x>(?![进到上入在它这那])[^，,。？?！!\s]{2,12}?)(?:吧|好了|就行)?[。！!\s]*$", Loose),
        TmNoThen = new("计划|日程|日历|任务|提醒|待办|几点|什么|哪|时间$", RegexOptions.CultureInvariant),
        TmPlanEn = new(@"\b(?:plan|revision|schedule|timetable)\b", Loose),
        TmPlanZh = new("计划|排一?[下排]", RegexOptions.CultureInvariant),
        TmBeforeEn = new(@"\b(?:for\s+|in\s+|over\s+)?(?:the\s+)?(?:last\s+|final\s+|whole\s+|entire\s+)?(?:(?<n>\d{1,2}|one|two|three|four|a|couple\s+of|few)\s+)?(?<u>weeks?|days?|fortnight)\s+(?:right\s+|just\s+|leading\s+up\s+)?(?:before|to|until)\s+(?:the\s+|my\s+|our\s+)?(?<x>it\b|that\b|then\b|[^,.?!\n]{3,40}?)(?=\s*(?:[,.?!]|$|\bplease\b|\bfor\s+me\b))", Loose),
        TmBeforeZh = new(@"(?<x>[^，,。？?！!\s给帮我排的就那]{0,14}?)(?:考试|考)?(?:之|以)?前(?:的)?(?:最后)?(?<n>[一二两三四]|\d{1,2})(?:个)?(?<u>周|星期|礼拜|天)(?:里|内|的时间|时间)?", RegexOptions.CultureInvariant),
        TmRemindEn = new(LtLeadEn + @"(?:i\s+need\s+(?:you\s+)?to\s+)?remind\s+me\s+(?:later\s+)?(?:that\s+i\s+(?:have|need)\s+)?to\s+(?<x>[^,.;:?!\n]{2,60}?)(?:\s+(?:later|sometime|some\s+time|soon|please|pls))*\s*[.!]*\s*$", Loose),
        TmRemindZh = new(LtLeadZh + @"(?:请|帮我|记得|到时候?|回头|待会儿?|一会儿?|改天|[，,\s])*提醒(?:一下)?我(?:一下)?(?:要|去|记得|别忘了?|不要忘了?|得)*(?<x>[^，,。？?！!：:\n]{2,30}?)(?:吧|啊|哦|一下)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmRemindLater = new(@"\b(?:when(?:ever)?|once|after|before|if|every|each|until|till|as\s+soon|while|by|again|daily|weekly|always)\b|时候|以后|之后|之前|以前|如果|要是|每|一到|到了|再|截止|提前", Loose),
        TmNoReminder = new(@"^(?:do|be|not|it|that|this|them|check\s+(?:my\s+)?(?:tasks?|calendar))\b[^a-z]*$|^(?:这|那|它)[件个些]?(?:事情?)?$|^(?:一声|开会|上课|吃饭|的?事情?)$", Loose),
        TmPutEn = new(LtLeadEn + @"(?:did|have|had)\s+i\s+(?:already\s+)?(?:put|add(?:ed)?|plan(?:ned)?|schedule[d]?|write|written|note[d]?|enter(?:ed)?|book(?:ed)?)\s+(?:down\s+)?(?:anything|something)(?:\s+(?:down|in))?\s+(?:on|for)\s+(?<d>" + MaDayEn + @")\s*\?*\s*$", Loose),
        TmPutZh = new(LtLeadZh + @"(?:我)?(?<d>" + MaDayZh + @")(?:我)?(?:有没有|是不是)?(?:已经)?(?:放|加|记|写|排|约|安排|添|填)(?:了|过)?(?:什么|啥|东西|事情?|安排)(?:了|过)?(?:吗|么|没有|没|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmThingsOn = new(@"^\s*(?:(?:hey|hi|ok(?:ay)?|so|well)[,\s]+)*(?:i(?:['’]?ve)?\s+(?:have|got)|i['’]ve|there\s+are|we\s+have)\s+(?:got\s+)?(?:\d|two|three|four|five|a\s+few|some|several)\s+(?:things|events|entries|appointments|plans)\s+(?<d>(?:(?:on|this|next)\s+)*(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow)\s*[:：]\s*(?=\S)", Loose),
        TmTheseEn = new(@"^\s*(?:(?:please|pls|ok(?:ay)?|hey|hi|can\s+you|could\s+you)[,\s]+)*(?:put|add|enter|note|write|get)\s+(?:these|them|this|those|the\s+following|all\s+(?:of\s+)?(?:these|this|those))(?:\s+(?:things?|ones?|events?|entries|dates?|appointments?))?(?:\s+(?:in|into|to|down|on|for\s+me|my|the|calendar|schedule|diary|please))*\s*[:：\-–]\s*(?=\S)", Loose),
        TmTheseZh = new(@"^\s*(?:(?:请|帮我|麻烦你?|好的?|那|你)[，,\s]*)*(?:把)?(?:这|下面|以下)(?:几|些|两|三|四)?(?:个|件|条|场)?(?:事情?|安排|日程|活动|日子)?(?:都)?(?:帮我)?(?:加|放|记|写|排)?(?:一?下|上|进去|到日历里?|进日历里?|到日程里?)?\s*[:：]\s*(?=\S)|^\s*(?:(?:请|帮我|麻烦你?)[，,\s]*)*(?:加|放|记|写|排)(?:上|一?下|进)?(?:这|下面|以下)(?:几|些|两|三|四)?(?:个|件|条|场)?(?:事情?|安排|日程|活动)?\s*[:：]\s*(?=\S)", RegexOptions.CultureInvariant);

    private static readonly Regex
        TmUntilEn = new(LtLeadEn + @"(?:until\s+(?:when|what\s+(?:date|day))|for\s+how\s+(?:long|many\s+weeks)|how\s+long\s+(?:for|will\s+it\s+(?:repeat|go\s+on))|(?:only|just)\s+(?:for|in|during|until)\s+[^,.?!\n]{3,24}|until\s+(?:the\s+)?[^,.?!\n]{3,24}|for\s+(?:the\s+(?:whole|rest\s+of\s+the)\s+)?(?:\d{1,2}\s+weeks|semester|term|month)|every\s+week(?:\s+please)?|(?:so\s+)?(?:does\s+it|will\s+it|can\s+it)\s+repeat)\s*[?.!]*\s*$", Loose),
        TmUntilZh = new(LtLeadZh + @"(?:(?:最多|到底)?(?:能|可以|会)?(?:一直|持续)?(?:到|排到|放到|加到|重复到)(?:什么时候|啥时候|几月|哪天|哪一?周)|(?:只|就)(?:要|在|排|加)?(?:一|二|三|四|五|六|七|八|九|十|十一|十二|\d{1,2}|这个|下个)月(?:份)?(?:的)?|(?:一直)?(?:到|排到)(?:期末|学期末|放假|考试|学期结束|月底|年底|\d{1,2}月(?:底|份)?)(?:为止)?|(?:一共|要)?(?:几|多少)周|\d{1,2}周|整个?学期|每周都?(?:要|加)?|会?重复吗|(?:能不能|可不可以|能|可以|会)(?:一直)?(?:排|放|加|重复|记)?到(?:这个|本)?(?:期末|学期末|放假|考试|学期结束|月底|年底|\d{1,2}月(?:底|份)?)(?:吗|么)?)(?:吧|就行|好了|呢|啊)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        TmAllDoneEn = new(LtLeadEn + @"(?:i(?:['’]?ve|\s+have|['’]?m|\s+am)?\s+(?:(?:just|finally|already|now)\s+)*(?:finished|done|completed|did)\s+(?:with\s+)?(?:everything|(?:it\s+)?all|all\s+(?:of\s+)?(?:it|them|my\s+(?:tasks|work|homework|assignments)|the\s+(?:tasks|work)))|(?:everything|all\s+(?:of\s+)?(?:it|them|my\s+(?:tasks|work|homework|assignments)|the\s+(?:tasks|work)))(?:['’]s|\s+is|\s+are|\s+have\s+been)?\s+(?:(?:all|now|already|finally)\s+)*(?:done|finished|completed))(?:\s+(?:now|already|today|finally))*\s*[.!]*\s*$", Loose),
        TmAllDoneZh = new(LtLeadZh + @"(?:我们?|终于|今天|已经|总算|[，,\s])*(?:(?:(?:任务|作业|事情?|活儿?|功课)?(?:全部|全都|全|都)(?:已经)?(?:做|写|弄|搞|干|忙)(?:完|好|定)(?:了)?|(?:任务|作业|事情?|活儿?|功课)?(?:全部|全都|全|都)(?:已经)?(?:完成|搞定|结束)(?:了)?))(?:啦|啊|呀|咯)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmAllOfThem = new(@"^\s*(?:(?:yes|yeah|ok(?:ay)?)[,\s]+)*(?:all(?:\s+of\s+(?:them|it|those))?|both(?:\s+of\s+them)?|every(?:thing|\s+one(?:\s+of\s+them)?)|the\s+(?:whole\s+lot|two|three))(?:\s+(?:are\s+)?(?:done|finished))?\s*[.!]*\s*$|^(?:全部?|都|全都|两个都|三个都|这些都|所有的?|都做完了|全做完了|每[一个条]+都?)(?:是|做完了|完成了|好了)?[。！!\s]*$", Loose),
        TmLongEn = new(LtLeadEn + @"(?:(?:which|what)(?:\s+(?:one|thing|event|entry|meeting|of\s+(?:those|them|these|the\s+two)))*(?:['’]?s|\s+is|\s+are|\s+takes?|\s+lasts?|\s+will\s+be)?|whats)\s+(?:the\s+)?(?<w>longest|shortest)(?:\s+(?:one|thing|event|entry|meeting))?(?:\s+of\s+(?:them|those|these))?\s*\?*\s*$", Loose),
        TmLongZh = new(LtLeadZh + @"(?:其中|里面|这里面|这些里面?|这几[件个条]里?)?(?:哪|什么)(?:一)?(?:件|个|条|场|项)?(?:事情?|安排|活动|会)?(?:的)?(?:花的?|要的?|用的?)?(?:时间)?最(?<w>久|长|短|耗时)(?:的)?[呢啊呀]?[？?。\s]*$|" + LtLeadZh + @"最(?<w>长|久|短)的(?:是|那)?(?:哪|什么)[^，,。\s]{0,4}[？?。\s]*$", RegexOptions.CultureInvariant),
        TmShiftEn = new(@"^\s*(?:(?:hmm+|no+|nope|wait|sorry|actually|oops|not\s+that|wrong|my\s+bad|i\s+mean(?:t)?|make\s+(?:it|that)|rather|push\s+it|move\s+it)[,.\s]+)+(?<n>an?|one|two|three|four|five|\d{1,2}|half\s+an)\s+(?<u>days?|weeks?|hours?|hrs?|minutes?|mins?)\s+(?<w>later|earlier|after|before)(?:\s+(?:instead|please|not\s+(?:earlier|later|before|after)))*\s*[.!]*\s*$", Loose),
        TmCorrects = new(@"^\W*(?:hmm+|no+|nope|wait|sorry|oops|not\s+that|wrong|my\s+bad|i\s+mean(?:t)?)\b|\binstead\b", Loose),
        TmMakeIt = new(@"\bmake\s+(?:it|that)\b", Loose),
        TmShiftZh = new(@"^(?:(?:不对|不是|错了|说错了|搞错了|不|等等|啊|哦|抱歉)[，,\s]*)+(?:是|应该是|我说的是|要|我是说)?(?:把它|它)?(?<w>往后推?|推后|推迟|延后|往后挪|晚|往前提?|往前挪|提前|早)(?<n>一|二|两|三|四|五|六|七|半|\d{1,2})\s*(?:个)?(?<u>天|周|星期|礼拜|小时|钟头|分钟)(?:才对|吧|啦|啊)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmAgainWord = new(@"\b(?:again|another|one\s+more|same\s+(?:thing|one|again))\b|再|又|也[来加排]|同样|一样", Loose),
        TmAgainEn = new(@"^\s*(?:(?:and|ok(?:ay)?|then|also|now|please|pls|can\s+you|could\s+you|yes|great|cool)[,\s]+)*(?:(?:do|put|add|have|make|schedule|repeat)\s+)?(?:(?:it|that|this|the\s+same(?:\s+(?:thing|one))?|same(?:\s+(?:thing|one))?|another(?:\s+one)?|one\s+more)\s+)?(?:again\s+)?(?:(?:at\s+)?(?:the\s+)?same\s+(?:time|hours?)\s+)?(?:again\s+)?(?:on\s+|for\s+)?(?<d>" + MaDayEn + @")(?:[,\s]+(?:at\s+)?(?:the\s+)?same\s+(?:time|hours?))?(?:\s+(?:again|too|as\s+well|please))*\s*[.!]*\s*$", Loose),
        TmAgainZh = new(@"^(?:(?:那|然后|还有|再|也|好的?|帮我|请|顺便)[，,\s]*)*(?<d>" + MaDayZh + @")(?:的)?(?:[，,\s])*(?:(?:也是?|再|又|在)?(?:同一?个?时间|同样的?时间|一样的?时间|老时间|这个时间|时间一样))?[，,\s]*(?:也|再|又|同样)*(?:来|加|安排|排|约|放|搞|弄)(?:一|多|上)?(?:次|个|场|条|遍|回)(?:一样的|同样的)?(?:[，,\s]*(?:同一?个?时间|同样的?时间|一样的?时间|时间一样))?(?:吧|好了|就行)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmWhichEn = new(LtLeadEn + @"(?:on\s+)?which\s+(?<d>monday|tuesday|wednesday|thursday|friday|saturday|sunday)(?:\s+(?:do\s+you\s+mean|is\s+(?:that|it)|are\s+you\s+talking\s+about|was\s+that|exactly))?\s*\?*\s*$", Loose),
        TmWhichZh = new(@"^(?:是|你说的?是?|那|请问|[，,\s])*(?:哪(?:一)?个|几号的?|哪一?周的?|什么)(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?:啊|呀|呢)?[？?。\s]*$|^(?:是|那)?(?:这|那)?个?(?<d>(?:周|星期|礼拜)[一二三四五六日天])是(?:几号|哪一?天)[？?。\s]*$", RegexOptions.CultureInvariant),
        TmAddAllEn = new(LtLeadEn + @"(?:(?:add|confirm|save|accept|approve|keep|put)\s+(?:all(?:\s+of\s+(?:them|these|those))?|them\s+all|them|everything|both(?:\s+of\s+them)?|the\s+(?:rest|others?))(?:\s+(?:in|please|now|to\s+(?:my|the)\s+calendar))*)\s*[.!]*\s*$", Loose),
        TmAddAllZh = new(LtLeadZh + @"(?:(?:全部?|都|全都|这些都?|两个都|三个都|其他的?都?|剩下的?都?)(?:帮我)?(?:加|确认|记|写|放|存)(?:上|进去|下来?|了|一下)?|(?:加|确认)(?:全部|所有的?))(?:吧|好了|就行)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmNthEn = new(LtLeadEn + @"(?:(?:move|change|make|put|set|switch|push)\s+)?(?<n>the\s+(?:first|second|third|fourth|last)(?:\s+(?:one|card|entry|event|thing))?)\s+(?:(?:is|should\s+be)\s+)?(?:(?:to|at|on)\s+)?(?<w>[^,.?!\n]{2,24}?)(?:\s+(?:instead|please))?\s*[.!]*\s*$", Loose),
        TmNthZh = new(LtLeadZh + @"(?:把)?(?<n>第[一二三四五1-5]|最后一)(?:个|条|件|张|场|项)?(?:的?时间)?(?:要|就)?(?:改|换|挪|移|调|放|定|推|提前)?(?:成|到|在|为)?(?<w>[^，,。？?！!\n]{2,14}?)(?:吧|好了|就行)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmNthOff = new(LtLeadEn + @"(?:remove|delete|drop|cancel|skip|discard|forget|don['’]?t\s+add)\s+(?<n>the\s+(?:first|second|third|fourth|last)(?:\s+(?:one|card|entry|event|thing))?)\s*[.!]*\s*$", Loose),
        TmAboutEn = new(LtLeadEn + @"(?:what|how)\s+about\s+(?:the|my|our)\s+(?<x>[^,?!\n]{2,30}?)\s*[,;]\s*(?<q>[^?\n]{4,60})\?*\s*$", Loose),
        TmByThenZh = new(@"^(?:那么?|请问|[，,\s])*(?<x>[^，,。？?！!\s]{1,10}?)(?:能不能|可不可以|可以|来不来得及|来得及|能)(?:在)?(?:那|这|它)(?:之|以)?前(?<v>还|交|做|写|完成|弄|看|买|取|拿)(?:完|好|掉|上)?(?:吗|么|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmGoodEn = new(@"^\s*(?:(?:ok(?:ay)?|k|good|great|cool|nice|perfect|fine|alright|awesome|sweet|got\s+it|sounds?\s+(?:good|great)|noted|excellent|lovely|yay|that['’]?s\s+(?:good|great|fine|perfect|all)|all\s+good|very\s+good|no\s+problem|nvm|never\s*mind|forget\s+it)[,.!\s]*)+$", Loose),
        TmLeavesEn = new(@"^\W*(?:(?:ok(?:ay)?|ah|oh|well)[,\s]+)?(?:never\s*mind|nvm|forget\s+(?:about\s+)?(?:it|that)|leave\s+(?:it|that)|anyways?|whatever)(?:\s+then)?\s*[,.;!…]+\s*", Loose),
        TmLeavesZh = new(@"^\W*(?:(?:哎|唉|好吧|那)[，,\s]*)?(?:算了|不管了|先不管(?:它|这个)?了?|不说(?:这|那)?个?了|先不说(?:这|那)?个?了?|随便吧?)(?:吧|啦)?\s*[，,。；;！!]+\s*", RegexOptions.CultureInvariant),
        TmGoodZh = new(@"^(?:(?:好的?|好吧|好啊|行|可以|嗯+|哦+|噢|ok|很好|太好了|不错|完美|没问题|明白了?|知道了|了解|收到|就这样|没事了?|不用了|算了)[，,。.！!~～\s]*)+$", Loose),
        TmNoName = new(@"^\s*(?:(?:ok(?:ay)?|good|great|cool|nice|perfect|fine|awesome|sounds?\s+(?:good|great)|very\s+good|thanks?|thank\s+you|excellent|yay|sure|yes|yeah|好的?|好吧|好啊|行|可以|嗯+|很好|太好了|不错|完美|没问题|谢谢你?|对的?|是的?)[,.!，。！\s]*)+$", Loose),
        TmFineEn = new(@"^\s*(?:(?:yes|yeah|ok(?:ay)?|sure|well|then|so|hmm+|maybe|probably|i\s+think|let['’]?s\s+(?:say|do|go\s+(?:for|with)))[,\s]+)*(?<v>[^,.?!\n]{1,24}?)\s+(?:(?:is|was|would\s+be|will\s+be|should\s+be|seems?|sounds?|works?)\s+)?(?:(?:totally|perfectly|just|also)\s+)?(?:fine|ok(?:ay)?|good|great|better|best|perfect|alright|works?|cool|possible|then|please)(?:\s+(?:for\s+(?:me|us|them|everyone)|too|then|by\s+me))*\s*[.!]*\s*$", Loose),
        TmFineZh = new(@"^(?:(?:那|好的?|嗯|行|可以|就|要不|不如)[，,\s]*)*(?<v>[^，,。？?！!\n]{2,14}?)(?:就|也|都|是|比较|挺|更|应该)*(?:可以|行|没问题|好|合适|方便|ok|好一点|好了)(?:的|了|吧|啊|哦)*[。！!\s]*$", Loose),
        TmFromEn = new(LtLeadEn + @"(?:for\s+)?(?<n>(?:\d{1,3}(?:\.5)?|an?|one|two|three|four|half\s+an)(?:\s+and\s+a\s+half)?[\s-]*(?:hours?|hrs?|minutes?|mins?))\s+(?:from|starting(?:\s+(?:at|from))?|beginning\s+at)\s+(?<h>[^,.?!\n]{1,14}?)\s*[.!]*\s*$", Loose),
        TmFromZh = new(@"^(?:那|就|从|[，,\s])*(?<h>(?:早上|上午|中午|下午|晚上)?\s*[一二两三四五六七八九十\d:：点半]{2,8})(?:开始|起)[，,\s]*(?:要|共|一共)?(?<n>[^，,。\s]{2,8}?(?:小时|钟头|分钟)半?)(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmSameTimeEn = new(LtLeadEn + @"(?:(?:at\s+)?(?:the\s+)?same\s+(?:time|hours?|day(?:\s+and\s+(?:the\s+)?(?:same\s+)?time)?|time\s+and\s+day|weekday)|keep\s+the\s+(?:same\s+)?time)(?:\s+(?:please|next\s+week|as\s+(?:before|now)))*\s*[.!]*\s*$", Loose),
        TmSameTimeZh = new(LtLeadZh + @"(?:(?:还是)?(?:同一?个?|一样的?|同样的?|原来的?|老)(?:时间|天|日子)?|时间(?:不变|一样|照旧)|(?:时间)?照旧|不变)(?:就行|就好|吧)?[。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        TmDropsIt = new(@"^\s*(?:(?:ok(?:ay)?|no|nah|actually|hmm+|well|so|then|please|pls|oh|sorry|wait)[,.\s]+)*(?:cancel|remove|delete|drop|scrap|discard|forget)\s+(?:that|it|this|that\s+(?:one|thing)|the\s+whole\s+thing)(?:\s+(?:then|please|pls|now))*\s*[.!]*\s*$|^(?:(?:那|还是|就|算了|好的?|嗯|不|唉)[，,\s]*)*(?:取消|删掉|删了|去掉|撤掉|不要)(?:它|这个|那个|这条|那条)?(?:吧|了|算了)*[。！!\s]*$", Loose),
        TmSeesEn = new(LtLeadEn + @"(?:can|could|do|will|are)\s+you\s+(?:able\s+to\s+)?(?:actually\s+|also\s+)?(?:see|read|look(?:ing)?\s+(?:at|in|through)|access|view|watch|open|check)\s+(?:all\s+)?my\s+(?:other\s+)?(?:photos?|pictures?|gallery|files?|documents?|folders?|screen|computer|laptop|desktop|camera|phone|messages?|chats?|texts?|whatsapp|wechat|browser|passwords?)(?:\s+(?:on\s+(?:my|this)\s+\w+|too|as\s+well|here))*\s*\?*\s*$", Loose),
        TmSeesZh = new(@"^(?:那|请问|[，,\s])*你?(?:能不能|可不可以|会不会|是不是|能|可以|会|是)?(?:看(?:到|得到|见|得见)?|读取?|访问|打开|查看|监视)(?:到)?我(?:的)?(?:电脑|手机|本机)?(?:里|上)?(?:面)?(?:的)?(?:其他的?|别的)?(?:照片|相册|图片|文件夹?|文档|屏幕|桌面|摄像头|聊天记录|微信|短信|浏览器|密码|电脑|手机)(?:吗|么|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmAndEn = new(@"^\s*(?:(?:and|ok(?:ay)?|so|then|also)[,\s]+)*(?:what\s+about\s+|how\s+about\s+|and\s+)?(?:an?\s+|the\s+|my\s+)?(?<x>[a-z]+(?:\s+[a-z]+){0,2}?)(?:\s+then)?\s*\?*\s*$", Loose),
        TmAndZh = new(@"^(?:那么?|还有|如果是|要是|[，,\s])*(?<x>[^，,。？?！!\s]{1,8}?)(?:呢|怎么办|怎么弄|也一样吗)[？?。\s]*$", RegexOptions.CultureInvariant),
        TmHowEn = new(@"^\s*(?:(?:ok(?:ay)?|so|hey|hi|and|then)[,\s]+)*(?<h>how\s+(?:do|can|could|would|should)\s+(?:i|we|you)\s+[a-z]+)\s+(?:an?\s+|the\s+|my\s+)?[a-z][a-z ]{1,40}\s*\?*\s*$", Loose),
        TmHowZh = new(@"^(?:那么?|请问|[，,\s])*(?<h>(?:要|该|应该)?怎么(?:样)?(?:导入|导出|上传|下载|添加|加|新建|删除|删|修改|改|打开|关掉|关闭|关|设置|用|发|连接?|看|找))(?<x>[^，,。？?！!\s]{1,10}?)(?:呢|啊|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmOkToThem = new(@"^\s*(?:(?:ok(?:ay)?|and|then|so|please|pls|great|cool)[,\s]+)*(?:tell|text|message|reply(?:\s+to)?|answer)\s+(?<who>them|him|her|everyone|everybody|(?:the\s+|my\s+)?(?:group(?:\s*mates?)?|team(?:\s*mates?)?|others|friends?))\s*,?\s+(?:that\s+)?(?:(?:it['’]?s|that['’]?s|it|that|this|we['’]?re|i['’]?m|the\s+new\s+time|\w{2,9})\s+(?:is\s+)?)?(?:ok(?:ay)?|fine|yes|good|great|sure|works?|confirmed)(?:\s+(?:with|for|by)\s+(?:me|us))?\s*[.!]*\s*$"
            + @"|^(?:(?:好的?|那|就|帮我|麻烦你?|请|再)[，,\s]*)*(?:跟|和|给|对|向|告诉|回复?)(?<who>他们|她们|他|她|大家|组员们?|小组|群里|同学们?|队友们?)(?:说|回|讲)?(?:一声|一下)?[，,：:\s]*(?:我)?(?:好的?|行|可以|没问题|同意了?|定了|ok)(?:吧|了|啊)?[。！!\s]*$", Loose),
        TmRoomEn = new(LtLeadEn + @"(?:(?:what|which)\s+(?:room|place|venue|building|classroom|floor|cafe|library)(?:\s+(?:is\s+(?:it|that)(?:\s+in)?|was\s+it|then|again|exactly))*|what['’]?s\s+the\s+(?:room|place|venue)(?:\s+(?:number|again))?|where\s+again)\s*\?*\s*$", Loose),
        TmRoomOfEn = new(LtLeadEn + @"(?:what|which)\s+(?:room|place|venue|building|classroom|hall|floor)\s+(?:is|are)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{2,40}?)(?:\s+(?:in|at|on|held(?:\s+(?:in|at))?))?\s*\?*\s*$", Loose),
        TmRoomOfZh = new(@"^(?:那么?|请问|[，,\s])*(?<x>[^，,。？?！!\s]{2,14}?)(?:是)?(?:在|去)(?:几号|哪个|哪一?间|什么|几楼的?哪间)(?:教室|房间?|会议室|考场|地方|楼)(?:考|开|上|举行)?(?:的)?(?:啊|呀|呢|来着)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmExamPlaceEn = new(LtLeadEn + @"(?:(?:what|which)\s+(?:room|place|venue|building|classroom|hall|floor)\s+is|where(?:['’]?s|\s+is|\s+will))\s+(?:the|my|our)\s+(?:final\s+)?exam(?:\s+(?:be|in|at|on|held|taking\s+place|going\s+to\s+be))*\s*\?*\s*$", Loose),
        TmExamPlaceZh = new(@"^(?:那么?|请问|[，,\s])*(?:(?:期末)?考试?(?:是)?(?:在|去)(?:几号|哪个|哪一?间|什么|几楼的?哪间)(?:教室|房间?|会议室|考场|地方|楼)?(?:考)?|(?:期末)?考试在哪(?:里|儿)?(?:考)?|在哪(?:里|儿|个教室|间教室|个考场)?考试?)(?:啊|呀|呢|来着)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmFineForZh = new(@"^(?:那么?|请问|要不|[，,\s])*(?:把)?(?<x>[^，,。？?！!\s]{2,12}?)(?:改到|放到|挪到|放在|定在|改|放)?(?<v>(?:(?:下下?|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|\d{1,2}月\d{1,2}[号日]|\d{1,2}[号日])?(?:早上|上午|中午|下午|傍晚|晚上)?(?:[\d一二两三四五六七八九十]{1,3}点(?:半|一刻|[\d一二三四五]{1,3}分?)?)?)(?:可以|行|好|方便|合适|行得通)(?:吗|么|不|不可以|不行|不好)[？?。\s]*$", RegexOptions.CultureInvariant),
        TmLookAt = new(@"^\s*(?:(?:hey|hi|ok(?:ay)?|please|pls|can\s+you|could\s+you|help\s+me)[,\s]+)*(?:read|look\s+at|check|see|have\s+a\s+look\s+at|take\s+a\s+look\s+at)\s+(?:this|these)(?:\s+(?:for\s+me|please|pls|picture|photo|image|screenshot|file|one))*\s*[?.!]*\s*$|^\s*what(?:['’]?s|\s+is)\s+this(?:\s+(?:picture|photo|image|about))?\s*\?*\s*$|^(?:(?:你|请|帮我|麻烦你?|那|能不能|可以)[，,\s]*)*(?:看(?:一?下|看|一看)?|读(?:一?下|读)?|瞧瞧)(?:这个|这张图?|这张图片|这份|这段|这条|这些)(?:图片?|照片|截图|文件|通知)?(?:吧|呢)?[？?。！!\s]*$|^这(?:个|张图?|张图片)?是(?:什么|啥)[？?。\s]*$", Loose),
        TmFromNow = new(@"^\s*(?:in\s+)?(?<n>\d{1,2}(?:\.5)?|an?|one|two|three|four|five|six|half\s+an)\s+(?<u>hours?|hrs?|minutes?|mins?)\s+(?:from\s+now)\s*[.!]*\s*$|^\s*in\s+(?<n>\d{1,2}(?:\.5)?|an?|one|two|three|four|five|six|half\s+an)\s+(?<u>hours?|hrs?|minutes?|mins?)\s*[.!]*\s*$", Loose),
        TmFineForEn = new(LtLeadEn + @"(?:is|would|will)\s+(?<v>[^,.?!\n]{1,24}?)\s+(?:be\s+)?(?:still\s+|also\s+)?(?:fine|ok(?:ay)?|good|possible|alright|better)\s+for\s+(?<x>(?:the|my|our)\s+(?!(?:group|team|class|others?|rest|people|members|family|brain|body|health|students?)\s*\??\s*$)[^,.?!\n]{2,40}?)\s*\?*\s*$", Loose),
        TmRoomZh = new(@"^(?:那么?|请问|是|在|具体|[，,\s])*(?:几号|哪个?|哪一?间|什么|几楼的?哪间)(?:教室|房间?|会议室|地方|楼|馆|咖啡厅|图书馆)(?:啊|呀|呢|来着)?[？?。\s]*$|^(?:那么?|是|在)?几楼(?:啊|呀|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        TmWantEn = new(@"^\s*(?:(?:hey|hi|so|ok(?:ay)?|and|but|oh)[,\s]+)*(?<who>(?:my|the|our)\s+(?:group(?:\s*mates?)?|team(?:\s*mates?)?|friends?|partners?)|they|everyone)\s+(?:all\s+)?(?:wants?|would\s+like|prefers?|asked|hopes?|need)\s+(?:to\s+)?(?:meet|move\s+(?:it|the\s+meeting)|have\s+(?:it|the\s+meeting)|do\s+it)\s+", Loose),
        TmWantZh = new(@"^(?:(?:那|但是?|对了|哦)[，,\s]*)*(?<who>我?的?(?:组员们?|小组|队友们?|同学们?)|大家|他们|她们)(?:都)?(?:想|要|希望|打算|建议|说(?:想|要|希望)|提议)(?:把)?(?<x>会议?|小组会|开会|讨论|见面)?(?:的?时间)?(?:改|换|挪|移|提前|推迟)(?:到|成|在)(?<w>[^，,。？?！!\n]{1,14}?)(?:吧|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        TmWriteIt = new(LtLeadEn + @"(?:help\s+me\s+(?:to\s+)?)?(?:write|draft|do|start|make)\s+(?:me\s+)?(?:the|that|this|it|an?)?\s*(?:e-?mail|mail|letter|message|text|one)?(?:\s+(?:to|for)\s+(?:him|her|them|me))?(?:\s+(?:then|now|please|pls|first))*\s*[.!?]*\s*$|^(?:(?:那|好的?|就|现在|先|请|麻烦你?|你)[，,\s]*)*(?:帮我|替我|给我)?(?:先)?(?:写|起草|拟)(?:一下)?(?:这|那|刚才那|刚说的那)?(?:一)?(?:封|个|份|条)?(?:邮件|信|消息)?(?:吧|好了|一下)?[。！!\s]*$", Loose),
        TmMailName = new(@"^(?:send\s+(?:an?\s+)?(?:e-?mail|mail)\s+to|write\s+(?:an?\s+)?(?:(?:e-?mail|mail|letter)\s+)?to|e-?mail|mail|message|text)\s+(?<who>.{2,24}?)\s+(?:about|on|regarding|to\s+ask(?:\s+(?:about|for|him|her|if))?|asking(?:\s+(?:about|for|if))?|for|because|that)\s+(?<what>.{3,60})$|^(?:给|向)(?<who>[^，,\s]{1,8}?)(?:写|发)(?:一?封)?(?:邮件|信|消息)[，,\s]*(?<what>.{2,40})$", Loose);

    /// <summary>"tell them ok", 「跟他们说好的」 right after a change: what they are to be told is the change.</summary>
    private string OkToOthers(string message) => message.Length <= 60 && TmOkToThem.Match(message) is { Success: true } ok && _lastAtOnce is { } done && _turnNo - done.Turn <= 1 ? message.Any(SearchTerms.IsCjk) ? $"帮我跟{ok.Groups["who"].Value}说一声" : $"tell {ok.Groups["who"].Value} about it" : message;

    private static double? CountEn(string said) => Regex.Replace(said.Trim().ToLowerInvariant(), @"\s+", " ") switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "half an" => 0.5,
        var n => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null
    };

    private string LastAsked()
    {
        lock (_turns) return _turns.Count == 0 ? string.Empty : _turns[^1].Question;
    }

    // before anything else reads the sentence ----------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>The one day the last two turns were about.</summary>
    private DateTime? TalkDay() => _dayBefore is ({ Days: [var one] }, var at) && _turnNo - at is >= 1 and <= 2 && (_listedDay is null || _listedTurn <= at) ? one.Date
        : _listedDay is { } told && _turnNo - _listedTurn is >= 1 and <= 2 ? told.Date : null;

    /// <summary>"I mean am I free", "then put study there", 「那就安排复习」 after a question about one day; "a plan for the two weeks before the final".</summary>
    /// <summary>
    /// "finish the group meeting 15 mins earlier", "start it half an hour earlier but finish as planned": only the one end moves. Read by the older ways the whole of it moved, and that was written at once
    /// (12-27, found by holding every order against every state of a talk).
    /// </summary>
    private async Task<string?> OneSideAsync(string message, bool english, CancellationToken ct)
    {
        if (!english) return null;
        var text = message.Trim();
        if (OsFinish.Match(text) is { Success: true } end)
            return $"{(end.Groups["less"].Success ? "shorten" : "extend")} {end.Groups["x"].Value} by {end.Groups["n"].Value}";
        if (OsStart.Match(text) is not { Success: true } start || MinutesSaid(start.Groups["n"].Value) is not { } by || by <= TimeSpan.Zero) return null;
        var name = Regex.Replace(start.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose);
        var it = Regex.IsMatch(name, "^(?:it|that|this)$", Loose) ? await FocusAsync(2, ct).ConfigureAwait(false) : await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false);
        if (it is not { Task: false, Start: { } from, End: { } until }) return null;
        var begins = from.Add(start.Groups["less"].Success ? -by : by);
        return begins >= until ? null : $"move {it.Name} to {DayText(it.Day, true)} from {begins:HH\\:mm} to {until:HH\\:mm}";
    }

    private static readonly Regex
        OsFinish = new(@"^(?:please\s+|can\s+(?:you|we)\s+|let['’]?s\s+)?(?:finish|end|wrap\s+up)\s+(?<x>(?:the|my|our)\s+.{2,60}?|it|that)\s+(?<n>(?:\d+|an?|half|quarter|one|two|three|five|ten|fifteen|twenty|thirty|forty)\b[^,.;]{0,24}?)\s+(?:(?<less>earl(?:y|ier)|sooner)|late(?:r)?)\s*(?:please|pls)?[.!]*$", Loose),
        OsStart = new(@"^(?:please\s+|can\s+(?:you|we)\s+|let['’]?s\s+)?(?:start|begin)\s+(?<x>(?:the|my|our)\s+.{2,60}?|it|that)\s+(?<n>(?:\d+|an?|half|quarter|one|two|three|five|ten|fifteen|twenty|thirty|forty)\b[^,.;]{0,24}?)\s+(?:(?<less>earl(?:y|ier)|sooner)|late(?:r)?)\b[,\s]*(?:but|and|with|though)?\s*(?:still\s+)?(?:(?:the\s+)?(?:finish|end)(?:es|s|ing)?\s+(?:time\s+)?(?:it\s+)?(?:as\s+(?:planned|before|usual|normal|it\s+is)|(?:at\s+)?(?:the\s+)?same(?:\s+time)?|stays?(?:\s+the\s+same)?|unchanged)|(?:the\s+)?same\s+(?:end|finish)\w*(?:\s+time)?)\s*(?:please|pls)?[.!]*$", Loose);

    private async Task<string> AheadOfAllAsync(string message, CancellationToken ct)
    {
        OfferOver(message);
        if (message.Length > 160 || message.Contains('\n')) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if (_meant is null && await OneSideAsync(message, english, ct).ConfigureAwait(false) is { } oneSide)
        {
            Log?.Invoke("one of its two ends only: " + oneSide);
            message = oneSide;
        }

        if (CurrentFrame is { Waiting: not "none" } asking) return await WhileAskedAsync(message, asking, english, ct).ConfigureAwait(false) ?? message;
        if (!(FbTakesAlong.Match(message) is { Success: true } along && !FbPerson.IsMatch(along.Groups["x"].Value)) && await WorkedWordsAsync(message, english, ct).ConfigureAwait(false) is { } worded && worded != message)
        {
            Log?.Invoke("in the words the program reads: " + worded);
            message = worded;
        }

        if ((english ? TmLeavesEn : TmLeavesZh).Match(message) is { Success: true } leaves && AsksByForm(message[leaves.Length..]) && !ChangeAsked.IsMatch(message) && !HowBack.IsMatch(message)) message = message[leaves.Length..];
        // 「加学习小组，周一」 is 「加个学习小组，周一」, which the rules read
        if (!english && AddsOnDay.Match(message) is { Success: true } adds0 && SaysDay(message)) message = message.Remove(adds0.Groups["a"].Index, adds0.Groups["a"].Length).Insert(adds0.Groups["a"].Index, "加个");
        message = await ItAskedAsync(message, english, ct).ConfigureAwait(false);   // design 64: "when does it end" of the thing just named
        if (await PlainWaysAsync(message, english, ct).ConfigureAwait(false) is ({ } way, var said1) && way != message)
        {
            Log?.Invoke("in the words the program knows: " + way);
            if (said1) return way;
            message = way;
        }

        if (PlainMoreSaid(message, english) is var known && known != message)
        {
            Log?.Invoke("in the form the program knows: " + known);
            return known;
        }

        // "how do I delete the group meeting?": the thing and the way to delete it, as after "delete the group meeting"
        if ((english ? PmoHowDeleteEn : PmoHowDeleteZh).Match(message) is { Success: true } gone && gone.Groups["x"].Value.Trim() is { Length: > 1 } thing
            && (await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => SaidWhole(thing, n) || LooselyCalled(thing, [n]) is not null)) return english ? "delete " + thing : "删掉" + thing;

        // design 64, 5.1: "wake me at 10", 「时间还没定呢，先别加了」, "we got 2 more days", "how many weeks from now", a text for others whose words were said (Remarks.cs)
        if (await BesideCalendarAsync(message, english, ct).ConfigureAwait(false) is var beside && beside != message)
        {
            Log?.Invoke("beside the calendar: " + beside);
            return beside;
        }

        if (!(NwReader && WorkNow.TextFor(message) is not null) && await SlipsAsync(message, english, ct).ConfigureAwait(false) is var plainer && plainer != message)   // the words of a message stay as they were typed: "…, fixing now"
        {
            Log?.Invoke("in plainer words: " + plainer);
            message = plainer;
        }

        if (await StaysAsync(message.Trim(), english, ct).ConfigureAwait(false) is not null) return message;   // 「那还是周二吧」 is of the entry whose other day was shown, whatever came in between
        if (await NextSaidAsync(message, english, ct).ConfigureAwait(false) is var whole && whole != message)
        {
            Log?.Invoke("said behind the last answer, it stands for: " + whole);
            return whole;
        }

        if (await WholeSaidAsync(message, english, ct).ConfigureAwait(false) is var plain0 && plain0 != message) return plain0;
        // design 64, 5.1: "anything else that week", 「那下午我就空了吧」, 「那现在最急的是哪个」, "sunday?"
        if (LeansOnDay(message, english) is var full && full != message)
        {
            Log?.Invoke("pointed at: " + full);
            return full;
        }

        if (PlanMoreSaid(message, english) is var ofPlan && ofPlan != message)
        {
            Log?.Invoke("of the plan: " + ofPlan);
            return ofPlan;
        }

        if ((english ? TmMeanEn : TmMeanZh).Match(message) is { Success: true } mean && message[mean.Length..].Trim() is { Length: > 3 } meant && (AsksByForm(meant) || (english ? TmFreeEn : TmFreeZh).IsMatch(meant))) message = meant;
        // "how do I import a file", then "and a picture?": the same question of that, when the guide has a page for it
        if ((english ? TmAndEn : TmAndZh).Match(message) is { Success: true } and && (english ? TmHowEn : TmHowZh).Match(LastAsked()) is { Success: true } how
            && new[] { (english ? " a " : string.Empty), (english ? " my " : string.Empty), (english ? " " : string.Empty) }.Select(a => how.Groups["h"].Value + a + and.Groups["x"].Value.Trim()).Distinct().FirstOrDefault(q => Manual.AskedFor(q) is not null) is { } alsoHow) return alsoHow;
        // 「最近一封说了什么」: a letter is a mail
        if (!english && message.Length <= 30 && Regex.Match(message, @"(?:最近|最新|上|最后|刚收到)的?(?:那)?一?封(?!邮件|信|电邮|情书)", RegexOptions.CultureInvariant) is { Success: true } letter && Regex.IsMatch(message, "说|写|讲|内容|什么", RegexOptions.CultureInvariant)) return message.Insert(letter.Index + letter.Length, "邮件");
        if (!english && TmNextZh.IsMatch(message)) return "接下来做什么";
        if ((english ? TmRoomEn : TmRoomZh).IsMatch(message)) return english ? "where is it?" : "在哪？";
        // "what room is the exam in", 「考试在几号教室」: where it is
        if ((english ? TmExamPlaceEn : TmExamPlaceZh).IsMatch(message) && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleExam.IsMatch(a.Title)).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.Ordinal).ToList() is { Count: > 0 } exams)
            return exams is [var onlyExam] ? english ? $"where is {onlyExam}?" : $"{onlyExam}在哪？" : english ? "when are my exams?" : "考试都在什么时候";
        if ((english ? TmRoomOfEn : TmRoomOfZh).Match(message) is { Success: true } roomOf) return english ? $"where is {roomOf.Groups["x"].Value.Trim()}?" : $"{roomOf.Groups["x"].Value.Trim()}在哪？";
        // "is 2pm fine for the dentist": whether it could be moved there
        if (english && TmFineForEn.Match(message) is { Success: true } fineFor && (SaysDay(fineFor.Groups["v"].Value) || HourSaid.IsMatch("at " + fineFor.Groups["v"].Value)) && (await SaidThingAsync(fineFor.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 1)
            return $"is it possible to move {fineFor.Groups["x"].Value.Trim()} to {fineFor.Groups["v"].Value.Trim()}?";
        // 「小组会两点可以吗」, 「看牙医下午两点行吗」
        if (!english && TmFineForZh.Match(message) is { Success: true } fineZh && fineZh.Groups["v"].Value.Trim() is { Length: > 1 } newTime && (SaysDay(newTime) || HourSaid.IsMatch(newTime) || BareHourIn(newTime) is not null) && (await SaidThingAsync(fineZh.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 1)
            return $"{fineZh.Groups["x"].Value.Trim()}能改到{newTime}吗";
        // "give me 2 hours on Sunday morning at 10 for it" after the quiz was asked of the plan
        if (PlanSpoken() is { } planned && _listedTurn < _turnNo - 1)
        {
            if (english && TmHoursForItEn.Match(message) is { Success: true } hours) return $"add revise for the {planned} {hours.Groups["w"].Value.Trim()} for {hours.Groups["n"].Value.Trim()}";
            if (!english && TmHoursForItZh.Match(message) is { Success: true } forIt) return message.Remove(forIt.Index, forIt.Length).Insert(forIt.Index, "给复习" + planned);
        }

        // "ok write the mail to him then": what the thing told of last says
        if (TmWriteIt.IsMatch(message) && MailTold() is { } mail) return english ? $"write an email to {mail.Who} about {mail.What}" : $"帮我给{mail.Who}写一封邮件，{mail.What}";
        // 「组员想改到周四」: the one meeting there is
        if (!english && TmWantZh.Match(message) is { Success: true } want && ImageEvents.DatesIn(want.Groups["w"].Value, FrameClock().Date).Count > 0 && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleMeet.IsMatch(a.Title)).ToList() is [var meeting])
            return $"{want.Groups["who"].Value}想把{PlannerTools.SplitPlace(meeting.Title).Title.Trim()}改到{want.Groups["w"].Value}";
        if (TalkDay() is { } day && !SaysDay(message))
        {
            if ((english ? TmFreeEn : TmFreeZh).IsMatch(message)) return english ? $"am I free on {DayText(day, true)}?" : $"{DayText(day, false)}我有空吗";
            if (english && !(ThenTail.IsMatch(message) && (HourSaid.IsMatch(message) || BareHourIn(message) is not null)) && TmThereEn.Match(message) is { Success: true } there && !Regex.IsMatch(there.Groups["x"].Value, @"^(?:an?\s+|the\s+|my\s+)?(?:task|reminder|study\s+plan|plan)s?$", Loose)) return $"put {there.Groups["x"].Value.Trim()} on {DayText(day, true)}{there.Groups["z"].Value}";
            if (!english && TmThenZh.Match(message) is { Success: true } then && !TmNoThen.IsMatch(then.Groups["x"].Value)) return $"加个日程，{DayText(day, false)}{then.Groups["x"].Value}";
        }

        // the planner plans from today on, for 7 or 14 days: "the week before the final" is told to it with its days
        if ((english ? TmPlanEn : TmPlanZh).IsMatch(message) && !AsksToDelete(message) && !ChangeAsked.IsMatch(message) && (english ? TmBeforeEn : TmBeforeZh).Match(message) is { Success: true } before)
        {
            var x = Regex.Replace(before.Groups["x"].Value.Trim(), "^期(?<k>末|中)$", "期${k}考试", RegexOptions.CultureInvariant);
            var named = !Regex.IsMatch(x, "^(?:it|that|then)?$", Loose);
            var its = named ? await SaidThingAsync(x, ct).ConfigureAwait(false) : (await TalkedOfAsync(ct).ConfigureAwait(false)).Where(a => TitleExam.IsMatch(a.Title)).ToList();
            if (its.Count == 0 && (!named || TitleExam.IsMatch(x))) its = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleExam.IsMatch(a.Title) && (!named || OtherTongue.Alike(x, a.Title))).ToList();
            if (its.Select(a => a.Day.Date).Distinct().ToList() is [var on] && on > FrameClock().Date.AddDays(1))
            {
                var n = before.Groups["n"].Value.ToLowerInvariant() is var said && int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : said switch { "two" or "couple of" or "二" or "两" => 2, "three" or "few" or "三" => 3, "four" or "四" => 4, _ => 1 };
                if (before.Groups["u"].Value.StartsWith("fort", StringComparison.OrdinalIgnoreCase)) n = 2;
                var from = on.AddDays(-n * (Regex.IsMatch(before.Groups["u"].Value, "day|天", Loose) ? 1 : 7));
                if (from < FrameClock().Date) from = FrameClock().Date;
                var to = on.AddDays(-1);
                var of = PlannerTools.SplitPlace(its[0].Title).Title.Trim();
                return english ? $"make me a study plan for the {of} from {from.ToString("d MMMM", CultureInfo.InvariantCulture)} to {to.ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"给我排个{of}的复习计划，{from.Month}月{from.Day}日到{to.Month}月{to.Day}日";
            }
        }

        return message;
    }

    private static readonly Regex
        TmNextZh = new(@"^(?:(?:太好了|好的?|很好|不错|那么?|嗯|行|ok|然后)[，,。！!\s]*)+(?:接下来|下一[步个件])(?:呢|是什么|有什么)?[？?。\s]*$", Loose),
        TmBeforeAskedEn = new(LtLeadEn + @"what\s+(?:did|have)\s+i\s+(?:just\s+)?(?:ask(?:ed)?|sa(?:y|id)|t(?:ell|old))(?:\s+(?:to\s+)?you)?(?:\s+(?:about|to\s+do))?(?:\s+(?:before|just\s+now|earlier|last|so\s+far|previously|a\s+moment\s+ago|first))*\s*\?*\s*$|" + LtLeadEn + @"what\s+(?:was|were)\s+(?:my\s+)?(?:the\s+)?(?:last|previous|earlier)\s+(?:questions?|messages?)\s*\?*\s*$", Loose),
        TmBeforeAskedZh = new(@"^(?:那么?|请问|[，,\s])*我(?:刚才|刚刚|之前|前面|上一?[句次个])(?:都)?(?:问|说|讲)(?:了|过|的)?(?:你)?(?:是|的是)?(?:些)?(?:什么|啥|哪些)(?:问题|话)?(?:来着)?[？?。\s]*$|^(?:那么?)?我(?:的)?(?:上一?个|前一?个|刚才的?)问题是(?:什么|啥)[？?。\s]*$", RegexOptions.CultureInvariant),
        TmHoursForItEn = new(LtLeadEn + @"(?:give\s+(?:me|it)|put|block(?:\s+(?:out|off))?|set\s+aside|reserve|keep|leave|add|schedule|find|i\s+(?:need|want))\s+(?:me\s+)?(?<n>(?:\d(?:\.5)?|an?|one|two|three|four|half\s+an)(?:\s+and\s+a\s+half)?\s*(?:hours?|hrs?))\s+(?:(?<w>(?:on|this|next|tomorrow|today|tonight|in|at)\b[^,.?!\n]{0,50}?)\s+for\s+(?:it|that|this)|for\s+(?:it|that|this)\s+(?<w>[^,.?!\n]{3,50}?))\s*[.!]*\s*$", Loose),
        TmHoursForItZh = new(@"给(?:它|这个|那个)(?=[吧了。！!\s]*$)|(?<=(?:小时|钟头|分钟)(?:的?时间)?)(?:来)?(?:弄|准备|复习|看)(?:它|这个|那个)(?=[吧了。！!\s]*$)", RegexOptions.CultureInvariant);

    /// <summary>The mail that the entry or the task told of in the last six turns is about: "email Dr Tan about the late penalty".</summary>
    private (string Who, string What)? MailTold() =>
        (_lastMade is var (items, made) && _turnNo - made <= 6 ? items.Select(i => i.Title) : []).Concat(_dayListed is [var line] && _turnNo - _listedTurn <= 4 ? [NameInLine(line)] : []).Select(t => TmMailName.Match(PlannerTools.SplitPlace(t ?? string.Empty).Title.Trim())).FirstOrDefault(m => m.Success) is { } m ? (m.Groups["who"].Value.Trim(), m.Groups["what"].Value.Trim()) : null;

    // answers to a question that is open ---------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>"2pm is fine", 「下午两点可以」, "2 hours from 10am"; "perfect" is no name for an entry.</summary>
    private (ChatReply? Reply, string Message) AnswersMore(string message)
    {
        if (message.Length > 70 || message.Contains('\n') || AsksByForm(message)) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        // "move the dentist to next week", "When should it move to?": the day of the week after the one it is in
        if (_nextWeekMove is var (moved, was, asked) && _turnNo - asked == 1 && _changeWhen is not null && CurrentFrame is not { Waiting: not "none" })
        {
            _nextWeekMove = null;
            if ((english ? TmSameTimeEn : TmSameTimeZh).IsMatch(message)) return (null, english ? $"move the {moved} to {DayText(was.AddDays(7), true)}" : $"把{moved}改到{DayText(was.AddDays(7), false)}");
            if (FoWeekday.Match(message) is { Success: true } week && ImageEvents.DatesIn(week.Value, FrameClock().Date) is [var said, ..] && message.Replace(week.Value, " ", StringComparison.Ordinal) is var behind && OnlyWhen(behind.Trim().Length > 0 ? behind : "on"))
            {
                var on = was.AddDays(7 - ((int)was.DayOfWeek + 6) % 7 + ((int)said.Date.DayOfWeek + 6) % 7);
                return (null, english ? $"move the {moved} to {DayText(on, true)}{(HourSaid.IsMatch(message) || BareHourIn(message) is not null ? " " + message.Replace(week.Value, string.Empty, StringComparison.Ordinal).Trim(' ', ',') : string.Empty)}" : $"把{moved}改到{DayText(on, false)}{message.Replace(week.Value, string.Empty, StringComparison.Ordinal).Trim(' ', '，')}");
            }
        }

        // "it would then be on Thursday, 3 to 4", and "2pm is fine": that day, at that hour
        if (_heldBack is var (held, heldAt) && _turnNo - heldAt == 1 && _offeredTurn == heldAt && CurrentFrame is not { Waiting: not "none" } && (english ? TmFineEn : TmFineZh).Match(message) is { Success: true } suits && suits.Groups["v"].Value.Trim() is { Length: > 0 } at0
            && !SaysDay(at0) && (HourSaid.IsMatch((english ? "at " : string.Empty) + at0) || BareHourIn(at0) is not null) && SaysDay(held) && !SaysWhen(held) && OnlyWhen(HalfWords.Replace((english ? "at " : string.Empty) + at0, " ")))
        {
            _heldBack = null;
            return (null, english ? $"{held.TrimEnd('.', '!', '?', ' ')} at {Regex.Replace(at0, @"^at\s+", string.Empty, Loose)}" : held.TrimEnd('。', '？', '?', '！', '吗', '吧', ' ') + at0);
        }

        // 「好」 alone, with nothing open and no model
        if (message.Trim().Length == 1 && _offeredTurn != _turnNo - 1 && TmGoodZh.IsMatch(message) && OnDevice.Reasoning(Models) is null && !(CurrentFrame is { } idle && (idle.Waiting != "none" || PendingStaged(idle).Count > 0))) return (FrameReply(FrameMessages.T276Ok()), message);
        if (CurrentFrame is not { Waiting: not "none" } open) return (null, message);
        var plain = (english ? TmFineEn : TmFineZh).Match(message) is { Success: true } fine ? fine.Groups["v"].Value.Trim() : message;
        var hour = HourSaid.IsMatch((english ? "at " : string.Empty) + plain) || BareHourIn(plain) is not null || ImageEvents.TimeOf(plain) is not null;
        if (plain != message && !hour && !SaysDay(plain)) plain = message;
        // "This is the closest one. Change it?" and "2pm is fine": yes, on the day said before, at that hour
        if (_changeAsk is { Past: false, Targets: [var target], Options.Count: 0 } ask && ask.Turn == _turnNo - 1 && (hour || SaysDay(plain)) && OnlyWhen(HalfWords.Replace(IntentFrame.WithMonth(plain, FrameClock().Date), " ")))
        {
            var on = SaysDay(plain) ? (DateTime?)null : ask.Change.Date;
            if (ask.OwnFrame) _frame = null;
            _changeAsk = null;
            var at = english && hour && !SaysDay(plain) ? "at " + Regex.Replace(plain, @"^at\s+", string.Empty, Loose) : plain;
            return (null, english ? $"move the {BareTitle(target)} to {(on is { } d ? DayText(d, true) + " " : string.Empty)}{at}" : $"把{BareTitle(target)}改到{(on is { } z ? DayText(z, false) : string.Empty)}{at}");
        }

        if (open.Waiting == "title" && TmNoName.IsMatch(message)) return (Wait(open, "title", FrameMessages.T3()), message);
        if (open is { IsTask: false, Waiting: "time" or "date" } && (english ? TmFromEn : TmFromZh).Match(message) is { Success: true } span && LongAlone(span.Groups["n"].Value.Trim()) is > 0 and < 24 * 60 and var minutes)
        {
            open.Takes = minutes;
            return (null, span.Groups["h"].Value.Trim());
        }

        return (null, open.Waiting is "time" or "date" or "ampm" ? plain : message);
    }

    // what is said next --------------------------------------------------------------------------------------------------------------------------------------------------------------------

    private async Task<(ChatReply? Reply, string Message)?> TalkMoreAsync(string message, bool english, IReadOnlyList<string> called, CancellationToken ct)
    {
        if (message.Length > 220) return null;
        if ((english ? TmTheseEn : TmTheseZh).Match(message) is { Success: true } these && message.Length - these.Length > 8) return (null, message[these.Length..]);   // "put these in: Monday 5pm laundry, …"
        // "I have 3 things on Tuesday: meeting at 3, gym at 5"
        if (english && TmThingsOn.Match(message) is { Success: true } thingsOn && HourSaid.IsMatch(message[thingsOn.Length..])) return (null, thingsOn.Groups["d"].Value + " " + message[thingsOn.Length..]);
        if (message.Length > 100) return null;
        if (await SlipsToldAsync(message, english, ct).ConfigureAwait(false) is { } slip) return (slip, message);
        if (await NextToldAsync(message, english, ct).ConfigureAwait(false) is { } toldNext) return toldNext;
        if ((await PastAskedAsync(message, english, ct).ConfigureAwait(false) ?? await NextOrLastAsync(message, english, ct).ConfigureAwait(false) ?? await OfThePlanDraftAsync(message, english, ct).ConfigureAwait(false)) is { } pastOrPlan) return (pastOrPlan, message);
        if ((english ? TmBeforeAskedEn : TmBeforeAskedZh).IsMatch(message))
        {
            List<string> asked;
            lock (_turns) asked = _turns.Select(t => t.Question.Trim()).Where(q => q.Length > 0).TakeLast(4).Select(q => q.Length > 60 ? q[..60] + "…" : q).ToList();
            return (FrameReply(FrameMessages.T281(asked)), message);
        }

        if ((english ? TmSeesEn : TmSeesZh).IsMatch(message)) return (FrameReply(FrameMessages.T280()), message);
        if ((english ? TmPutEn : TmPutZh).Match(message) is { Success: true } put) return (null, english ? $"what do I have {(MaBareDay.IsMatch(put.Groups["d"].Value) ? "on " : string.Empty)}{put.Groups["d"].Value}?" : put.Groups["d"].Value + "有什么安排");

        // every week is not possible yet: "until when", 「只要一月份」
        if (_turnNo - _weeklyAt is >= 1 and <= 3 && (english ? TmUntilEn : TmUntilZh).IsMatch(message) && _lastMade is var (items, _) && items is [var only] && await StandsNowAsync(only.Title, only.Day.ToDateTime(TimeOnly.MinValue), _turnNo, ct).ConfigureAwait(false) is { } single)
            return (Listed(message, FrameMessages.T276(single.Line), [single.Line]), message);

        // "I finished everything": which of them, when there are several; then "the book and the lab report"
        var open = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done).ToList();
        if ((english ? TmAllDoneEn : TmAllDoneZh).IsMatch(message) && open.Count > 0 && !(_doneSpoken is var (_, spokeAt) && _turnNo - spokeAt == 1))
        {
            if (open is [var last]) return (StageDone([last]), message);
            _allDoneAsked = _turnNo;
            var lines = open.Take(8).Select(DayMessages.DueLine).ToList();
            return (FrameReply(FrameMessages.T277(open.Count, lines)), message);
        }

        if (open.Count > 1 && await DoneTogether(message, english, open, _turnNo - _allDoneAsked is >= 1 and <= 2).ConfigureAwait(false) is { } together) return (together, message);

        // of the lines told last: which takes longest
        if ((english ? TmLongEn : TmLongZh).Match(message) is { Success: true } longest && _dayListed is { Count: > 0 } told && _turnNo - _listedTurn <= 2)
        {
            var spans = told.Select(l => (Line: l, From: FxClock(FxHours.Match(l).Groups["a"]), To: FxClock(FxHours.Match(l).Groups["b"]))).Where(s => s is { From: not null, To: not null }).Select(s => (s.Line, Minutes: (int)(s.To!.Value - s.From!.Value).TotalMinutes)).ToList();
            var shortest = longest.Groups["w"].Value.ToLowerInvariant() is "shortest" or "短";
            if (spans.Count > 0 && (shortest ? spans.Min(s => s.Minutes) : spans.Max(s => s.Minutes)) is var most && spans.Where(s => s.Minutes == most).Select(s => s.Line).ToList() is var tops)
                return (Listed(message, FrameMessages.T278(most, tops, shortest), tops), message);
        }

        // "no, a day later" after "bring it forward a day": the change made just now went the wrong way, and is counted from where the thing stood before
        // "make it an hour earlier" after "move it to Thursday" is counted from Thursday: it went back to the first day (own test, 12-26)
        if ((english ? TmShiftEn : TmShiftZh).Match(message) is { Success: true } shift && ChangedLast() is { WasDay: { } was } changed && _lastAtOnce is { } done && _turnNo - done.Turn == 1
            && (!english || ShiftSaid(changed.Said ?? string.Empty) is { } first && (TmCorrects.IsMatch(message) || TmMakeIt.IsMatch(message) && Regex.IsMatch(shift.Groups["w"].Value, "later|after", Loose) == (first.Days > 0 || first.Time > TimeSpan.Zero))))
        {
            var n = shift.Groups["n"].Value.ToLowerInvariant() is var said && int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : said switch { "two" or "二" or "两" => 2, "three" or "三" => 3, "four" or "四" => 4, "five" or "五" => 5, "六" => 6, "七" => 7, _ => 1 };
            var (unit, back) = (shift.Groups["u"].Value.ToLowerInvariant(), Regex.IsMatch(shift.Groups["w"].Value, "earlier|before|前|早", Loose));
            if (back) n = -n;
            var name = PlannerTools.SplitPlace(changed.Title).Title.Trim();
            if (Regex.IsMatch(unit, "^(?:day|week|天|周|星期|礼拜)", Loose))
            {
                var to = was.AddDays(n * (Regex.IsMatch(unit, "week|周|星期|礼拜", Loose) ? 7 : 1));
                return (null, english ? $"move the {name} to {DayText(to, true)}" : $"把{name}改到{DayText(to, false)}");
            }

            if (changed.WasStart is { } at)
            {
                var minutes = Regex.IsMatch(unit, "^(?:min|分)", Loose) ? n : shift.Groups["n"].Value.ToLowerInvariant() is "half an" or "半" ? 30 * Math.Sign(n) : 60 * n;
                var to = was.Add(at.ToTimeSpan()).AddMinutes(minutes);
                return (null, english ? $"move the {name} to {DayText(to.Date, true)} at {Plainly(TimeOnly.FromDateTime(to), true)}" : $"把{name}改到{DayText(to.Date, false)}{Plainly(TimeOnly.FromDateTime(to), false)}");
            }
        }

        // "and again on Monday, same time", 「周一同一时间再来一次」: one more of the thing put down or told of last
        if (TmAgainWord.IsMatch(message) && !ChangeAsked.IsMatch(message) && !AsksByForm(message) && (english ? TmAgainEn : TmAgainZh).Match(message) is { Success: true } again && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false, Start: { } start } one && ImageEvents.DatesIn(again.Groups["d"].Value, FrameClock().Date) is [var next] && next.Date.Date != one.Day.Date)
        {
            var hours = Plainly(start, english) + (one.End is { } end && end > start ? (english ? " to " : "到") + Plainly(end, english) : string.Empty);
            _frame = null;
            return (null, english ? $"add {one.Name} on {DayText(next.Date, true)} at {hours}" : $"加个日程，{DayText(next.Date, false)}{hours}{one.Name}");
        }

        // "which Friday do you mean?"
        if ((english ? TmWhichEn : TmWhichZh).Match(message) is { Success: true } which && RelativeDates.IsWeekday(which.Groups["d"].Value) && ImageEvents.DatesIn(which.Groups["d"].Value, FrameClock().Date) is [var near] && TalkDay() is var talked)
        {
            var on = talked is { } t && t.DayOfWeek == near.Date.DayOfWeek ? t : near.Date.Date;
            _dayBefore = (new DayAsked([on], null, false, string.Empty), _turnNo);
            return (FrameReply(FrameMessages.T279(on, FrameClock().Date)), message);
        }

        if (await PlaceAgainAsync(message, english, ct).ConfigureAwait(false) is { } placed) return placed;
        if (await NthOfCardsAsync(message, english, ct).ConfigureAwait(false) is { } nth) return nth;
        if (CurrentFrame is { } holds && PendingStaged(holds).Count > 1 && (english ? TmAddAllEn : TmAddAllZh).IsMatch(message)) return (null, english ? "yes" : "好的");

        // "make it 90 minutes" of an entry with a place in its name, or one told of last
        if (LongAlone(message) is > 0 and < 24 * 60 and var length && (_turnNo - _listedTurn <= 2 || _turnNo - (_lastAtOnce?.Turn ?? -9) <= 2) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false, Card: null, Start: not null } its)
            return (null, english ? $"make the {its.Name} {length} minutes long" : $"把{its.Name}改成{length}分钟");

        // "what about the book, can I return it before that?"
        if (english && TmAboutEn.Match(message) is { Success: true } about && await SaidThingAsync(about.Groups["x"].Value, ct).ConfigureAwait(false) is [var it] && !ChangeAsked.IsMatch(about.Groups["q"].Value)) return (Listed(message, FrameMessages.T88Line(it.Line), [it.Line]), message);
        if (!english && TmByThenZh.Match(message) is { Success: true } byThen && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Title.Contains(byThen.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && a.Title.Contains(byThen.Groups["v"].Value, StringComparison.Ordinal)).ToList() is [var due])
            return (Listed(message, FrameMessages.T88Line(due.Line), [due.Line]), message);

        // "move the dentist to next week": which day of it is asked next
        if ((ChangeAsked.IsMatch(message) || Regex.IsMatch(message, @"\b(?:move|push|shift|postpone|put)\b|推|挪|改|移|换", Loose)) && !AsksByForm(message) && FxNextWeek.Match(message) is { Success: true } week && ImageEvents.DatesIn(message, FrameClock().Date).Count == 0 && !HourSaid.IsMatch(message)
            && await SaidThingAsync(Regex.Replace(Regex.Replace(message.Remove(week.Index, week.Length), LtLeadEn[1..] + @"(?:move|push|shift|postpone|put|change)\s+|" + @"\s+(?:to|until|back|till)\s*$|把|将|也|都|(?:往后|再)?(?:推迟?|挪|改|移|换|延|调)(?:到|成|至)?|[。.！!，,]", " ", Loose), @"^\s*(?:and|also|then)\s+|\s+", " ", Loose).Trim(), ct).ConfigureAwait(false) is [{ Task: false } mover])
        {
            var name = PlannerTools.SplitPlace(mover.Title).Title.Trim();
            _nextWeekMove = (name, mover.Day.Date, _turnNo);
            if (!english && !Regex.IsMatch(message, "^把|^将")) return (null, $"把{name}改到{week.Value}");
            return null;
        }

        // "perfect", 「很好」 with a card waiting: it still waits
        // "can you read this", 「你看看这个」 as the first thing said: nothing came with it
        if (TmLookAt.IsMatch(message) && LastAsked().Length == 0) return (FrameReply(FrameMessages.T282()), message);
        // "2 hours from now" with the card just made: 「两个小时后」 did it
        if (english && TmFromNow.Match(message) is { Success: true } fromNow && CurrentFrame is { } card && PendingStaged(card).Count == 1 && CountEn(fromNow.Groups["n"].Value) is { } many)
        {
            var then = FrameClock().AddMinutes(fromNow.Groups["u"].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? many * 60 : many);
            return (null, $"make it {then.ToString("d MMMM", CultureInfo.InvariantCulture)} at {then:HH:mm}");
        }

        if (!RefusesOnly(message) && (english ? TmGoodEn : TmGoodZh).IsMatch(message) && CurrentFrame is { } waits && PendingStaged(waits).Count > 0) return (null, english ? "yes" : "好的");
        // "ok good", 「很好」 with nothing open; with a model it is the model's to answer
        if (OnDevice.Reasoning(Models) is null && (english ? TmGoodEn : TmGoodZh).IsMatch(message) && !(_changeAsk is { } unanswered && _turnNo - unanswered.Turn == 1) && !(_lastAtOnce is { } newest && _turnNo - newest.Turn == 1 && RefusesOnly(message)) && !(RefusesOnly(message) && CurrentFrame is { } holding && PendingStaged(holding).Count > 0))
            return (FrameReply(RefusesOnly(message) ? FrameMessages.T68() : FrameMessages.T276Ok()), message);

        // "remind me to call mum": the day is asked for
        if ((english ? TmRemindEn : TmRemindZh).Match(message) is { Success: true } remind && remind.Groups["x"].Value.Trim() is { Length: > 1 } what && !SaysDay(message) && !SaysWhen(message) && !HourSaid.IsMatch(message) && BareHourIn(message) is null && !TmRemindLater.IsMatch(what) && ImageEvents.DatesIn(RelativeDates.SpelledOut(message, FrameClock().Date), FrameClock().Date).Count == 0
            && !TmNoReminder.IsMatch(what) && ShiftSaid(message) is null && RelativeDates.FromNow(message, FrameClock()) == message && SaidWhole(what, called).Count == 0 && (await SaidThingAsync(what, ct).ConfigureAwait(false)).Count == 0 && _changeWhen is null)
        {
            var f = NewFrame("typed", message);
            f.Title = what;
            return (Wait(f, "date", FrameMessages.T1(what)), message);
        }

        return null;
    }

    /// <summary>"the book and the lab report are done", 「书和实验报告都弄完了」; after "which of them?" the names alone, or "all of them".</summary>
    private Task<ChatReply?> DoneTogether(string message, bool english, List<TaskItem> open, bool asked)
    {
        ChatReply? reply = null;
        if (asked && TmAllOfThem.IsMatch(message)) reply = StageDone(open.Take(5).ToList());
        else
        {
            var said = message.Trim(' ', '.', '。', '!', '！');
            var tail = Regex.Match(said, english ? @"\s+(?:are|have\s+been|is)\s+(?:(?:both|all|already|finally|now)\s+)*(?:done|finished|completed?|submitted|handed\s+in|returned)(?:\s+(?:now|already|today))*$" : @"(?:我|也|已经|都|全|[，,\s])*(?:都|全)(?:已经)?(?:做|写|弄|搞|办|交|还|完成)(?:完|好|定|掉)?(?:了|啦)+$", Loose);
            if (tail.Success) said = said[..tail.Index];
            if (tail.Success || asked)
            {
                var parts = Regex.Split(said, @"\s*(?:[,，、]|\band\b|和|跟|与|还有)\s*(?:and\s+)?", Loose).Select(p => Regex.Replace(p.Trim(), @"^(?:the|my|just|only|只有|就|是|把|我)\s*", string.Empty, Loose)).Where(p => p.Length > 0).ToList();
                var names = open.Select(t => t.Title).ToList();
                var its = parts.Count is >= 1 and <= 5 ? parts.Select(p => OneCalled(p, names) ?? LooselyCalled(p, names) ?? (names.Where(n => p.All(char.IsLetter) && n.Contains(p, StringComparison.OrdinalIgnoreCase)).ToList() is [var holds] ? holds : null)).ToList() : [];
                if (its.Count > (asked ? 0 : 1) && its.All(n => n is not null) && its.Distinct().Count() == its.Count) reply = StageDone(its.Select(n => open.First(t => t.Title == n)).ToList());
            }
        }

        if (reply is not null) _allDoneAsked = -9;
        return Task.FromResult(reply);
    }

    /// <summary>"no wait the cafe", 「不对，是咖啡厅」 right after the place was changed.</summary>
    private async Task<(ChatReply? Reply, string Message)?> PlaceAgainAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? CsWrongEn : CsWrongZh).Match(message) is not { Success: true } wrong || wrong.Groups["b"].Value.Trim() is not { Length: > 1 } place || SaysDay(place) || HourSaid.IsMatch((english ? "at " : string.Empty) + place) || BareHourIn(place) is not null) return null;
        var id = _lastAtOnce is { } done && _turnNo - done.Turn == 1 ? done.Id : _lastRevised is { } card && _turnNo - card.Turn == 1 ? card.Id : null;
        if (id is null || Gate.Get(id)?.Changes is not [var c, ..] || Field(c.Payload, "place") is not { Length: > 0 } now || PlaceBefore(c.Payload) == now) return null;
        if (!PlaceInName.IsPlace(place) && !FxPlaceWord.IsMatch(place)) return null;
        var called = PlannerTools.SplitPlace(_lastAtOnce is { } moved && moved.Id == id ? moved.Title : _lastRevised is { } held ? held.Title : string.Empty).Title.Trim();
        return await PlaceSaidAsync(english ? $"set the place of {called} to {place}" : $"{called}的地点是{place}", ct).ConfigureAwait(false) is { } reply ? (reply, message) : null;
    }

    private static string? PlaceBefore(string payload)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(payload);
        return doc.RootElement.TryGetProperty("was", out var was) && was.ValueKind == System.Text.Json.JsonValueKind.Object && was.TryGetProperty("place", out var p) && p.ValueKind == System.Text.Json.JsonValueKind.String ? p.GetString() : string.Empty;
    }

    /// <summary>「第二个改成九点」, "the second one at 9pm", "remove the third" of several cards put down together.</summary>
    private async Task<(ChatReply? Reply, string Message)?> NthOfCardsAsync(string message, bool english, CancellationToken ct)
    {
        if (CurrentFrame is not { } f || PendingStaged(f) is not { Count: > 1 } cards || AsksByForm(message) || _listedTurn > (_lastMade?.Turn ?? -1) && _dayListed is { Count: > 1 }) return null;
        var off = english ? TmNthOff.Match(message) : Match.Empty;
        var m = off.Success ? off : (english ? TmNthEn : TmNthZh).Match(message);
        if (!m.Success) return null;
        var n = m.Groups["n"].Value.ToLowerInvariant();
        var at = n.Contains("first") || n.EndsWith('一') && !n.StartsWith("最后", StringComparison.Ordinal) || n.EndsWith('1') ? 0 : n.Contains("second") || n.EndsWith('二') || n.EndsWith('2') ? 1 : n.Contains("third") || n.EndsWith('三') || n.EndsWith('3') ? 2 : n.Contains("fourth") || n.EndsWith('四') || n.EndsWith('4') ? 3 : n.EndsWith('五') || n.EndsWith('5') ? 4 : cards.Count - 1;
        if (at >= cards.Count || cards[at].Proposal is not { Changes: [{ Target: PlannerTools.TargetScheduleAdd } c] } its) return null;
        if (off.Success) return (await DropOpenAsync(f, message, ct).ConfigureAwait(false), message);
        var when = m.Groups["w"].Value.Trim();
        if (english && !SaysDay(when) && !when.StartsWith("at ", StringComparison.OrdinalIgnoreCase) && HourSaid.IsMatch("at " + when)) when = "at " + when;
        if (!(SaysDay(when) || HourSaid.IsMatch(when) || BareHourIn(when) is not null) || !OnlyWhen(HalfWords.Replace(when, " ")) || !DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        return await ChangeWhenAsync(new ChangeWhen(new ChangeTarget(its.Id, Field(c.Payload, "title"), day.Date, Field(c.Payload, "start"), Field(c.Payload, "end")), FrameClock()), when, ct).ConfigureAwait(false) is { } changed ? (changed, message) : null;
    }
}

public static partial class FrameMessages
{
    /// <summary>"until when?" of a thing that was asked for every week.</summary>
    public static string T276(string line) => PromptLanguage.A($"每周重复现在还做不了，所以没有「到什么时候」：现在只有这一条：{line}。别的几周要一次说一条，比如「下周一晚上六点健身」。",
        $"Weekly repeats are not possible yet, so there is no last week to set. There is only this one now: {line}. Say each of the other weeks on its own, for example \"gym on 4 January at 6pm\".",
        $"Entri yang berulang setiap minggu belum boleh dibuat, jadi tiada minggu terakhir untuk ditetapkan. Sekarang hanya ada satu: {line}. Nyatakan setiap minggu yang lain satu demi satu, contohnya \"gym on 4 January at 6pm\".");

    /// <summary>"can you read this" with nothing in it to read.</summary>
    public static string T282() => PromptLanguage.A($"这句话没有带图片，也没有带文字。点「{InterfaceNames.AddPicture}」加一张图片，或者把文字贴进来。",
        $"Nothing came with your message. Click \"{InterfaceNames.AddPicture}\", or paste the text here.",
        $"Tiada gambar atau teks disertakan dengan mesej anda. Klik \"{InterfaceNames.AddPicture}\", atau tampal teks di sini.");

    /// <summary>"what did I ask you before?"; the oldest first.</summary>
    public static string T281(IReadOnlyList<string> asked) => asked.Count == 0
        ? PromptLanguage.A("这是这次对话里的第一句，前面还没有问过。以前的对话在助手标题旁边的「历史」里。", "This is the first thing you said in this conversation. Earlier conversations are under \"History\" beside the assistant's title.", "Ini ayat pertama anda dalam perbualan ini. Perbualan terdahulu ada di bawah \"Sejarah\" di sebelah tajuk pembantu.")
        : PromptLanguage.A($"这次对话里你前面说过：\n- {string.Join("\n- ", asked)}", $"Before this, you said in this conversation:\n- {string.Join("\n- ", asked)}", $"Sebelum ini, anda telah menulis dalam perbualan ini:\n- {string.Join("\n- ", asked)}");

    /// <summary>"can you see my photos?"</summary>
    public static string T280() => PromptLanguage.A("我只看得到你给我的：你加进来的图片、导入的资料，还有你打开读取以后的学校邮件和学习门户。电脑里别的照片和文件、屏幕、聊天记录，我都看不到。",
        "I only see what you give me: the pictures you add here, the materials you import, and your school mail and the learning portal after you turn them on. I cannot see your other photos and files, your screen or your chats.",
        "Saya hanya dapat melihat apa yang anda berikan: gambar yang anda tambah di sini, bahan yang anda import, serta e-mel universiti dan portal pembelajaran selepas anda menghidupkannya. Saya tidak dapat melihat foto dan fail anda yang lain, skrin atau sembang anda.");

    public static string T276Ok() => PromptLanguage.A("好的。", "OK.", "Baik.");

    /// <summary>"I finished everything" with several tasks open.</summary>
    public static string T277(int count, IReadOnlyList<string> lines) => PromptLanguage.A($"还没标成完成的任务有 {count} 条：\n- {string.Join("\n- ", lines)}\n哪几条做完了？说名字，或者说「都是」。",
        $"{count} tasks are still open:\n- {string.Join("\n- ", lines)}\nWhich of them are done? Say their names, or \"all of them\".", $"{count} tugas masih belum ditanda selesai:\n- {string.Join("\n- ", lines)}\nYang mana sudah selesai? Nyatakan namanya, atau taip \"all of them\".");

    /// <summary>Which of the entries told takes longest.</summary>
    public static string T278(int minutes, IReadOnlyList<string> lines, bool shortest)
    {
        var (h, m) = (minutes / 60, minutes % 60);
        var zh = (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty);
        var en = (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? m == 1 ? "1 minute" : $"{m} minutes" : string.Empty);
        var ms = (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty);
        return PromptLanguage.A($"最{(shortest ? "短" : "长")}的有 {zh}：", $"The {(shortest ? "shortest" : "longest")} takes {en}: ", $"Yang paling {(shortest ? "pendek" : "lama")} ialah {ms}: ") + (lines.Count == 1 ? lines[0] + PromptLanguage.A("。", ".", ".") : "\n- " + string.Join("\n- ", lines));
    }

    /// <summary>"which Friday do you mean?"</summary>
    public static string T279(DateTime day, DateTime today)
    {
        var after = day.AddDays(7);
        return PromptLanguage.A($"{PlainDay(day)}{(day == today ? "，就是今天" : string.Empty)}。再下一个是{after.Month}月{after.Day}日。", $"{PlainDay(day)}{(day == today ? ", which is today" : string.Empty)}. The one after it is {after.ToString("d MMM", CultureInfo.InvariantCulture)}.",
            $"{PlainDay(day)}{(day == today ? ", iaitu hari ini" : string.Empty)}. Yang selepasnya ialah {MalayDates.Date(after)}.");
    }
}
