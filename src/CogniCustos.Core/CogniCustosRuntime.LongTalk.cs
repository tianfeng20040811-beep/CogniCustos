using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, a sixth batch: talks that go over several turns. "do I have time for a haircut on Monday?" and then "ok 4pm"; "cancel everything next week" and then "just the dentist"; "is that before or
/// after the dentist?", "how long between them?"; "how many weeks until the final?"; "when is it due?" of the thing asked about before; "note it down then" of what the program cannot do itself.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string LtLeadEn = @"^\s*(?:(?:and|so|ok(?:ay)?|k|then|also|but|btw|oh|hey|well|right|alright|cool|great|fine|good|no|nah|wait|hmm+|actually|sorry|yes|yeah|sure|please|pls|maybe|just|can\s+you|could\s+you|perfect|nice)[,.!\s]+)*",
        LtLeadZh = @"^(?:那么?|好的?|行|可以|嗯+|哦|噢|然后|所以|还有|对了|请问|等等|等一下|算了|就|麻烦你?|[，,。！!\s])*",
        LtCountZh = @"(?:[一二两三四五六七八九十]{1,2}|\d{1,2})";

    private static readonly Regex
        LtWishEn = new(@"\b(?:(?:(?:do|will)\s+(?:i|we)|(?:if|whether)\s+(?:i|we))\s+(?:still\s+)?have\s+(?:any\s+|enough\s+|some\s+)?(?:free\s+)?time|is\s+there\s+(?:any\s+|enough\s+|some\s+)?(?:time|space|room|a\s+slot|a\s+gap)|(?:am|are)\s+(?:i|we)\s+(?:free|available)|(?:can|could)\s+(?:i|we)\s+(?:fit|squeeze)(?:\s+in)?|have\s+(?:i|we)\s+got\s+(?:any\s+)?time|any\s+(?:free\s+)?(?:time|slot|space|gap))\s+(?:(?:to|for)\s+)?(?:(?:a|an|the|my|our|some|another|go\s+for\s+an?|have\s+an?|get\s+an?)\s+)?(?<x>(?!(?:on|in|at|this|next|tomorrow|today|tonight|from|between|after|before|until|all|then|that|it|me|us)\b)[^,.?!\n]{2,30}?)(?:\s+in)?\s+(?:on\s+)?(?:(?:this|next|coming|the)\s+)?(?:tomorrow|today|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day|week(?:end)?|\d)", Loose),
        LtWishZh = new(@"^(?:那么?|请问|对了|你|再|(?:帮我|给我|麻烦你?)?(?:看看|看一下|看下|查查|查一下|查下|看|查)|[，,\s])*(?:我们?)?(?<day>" + MaDayZh + @")(?:我们?)?(?:还)?(?:(?:有没有|有)(?:空|时间|空档)(?:去|来|做)?|(?:能不能|能|可不可以|可以|来不来得及|来得及)(?:去|来|安排|排|抽空|做)?)(?:一?[个次场下])?(?<x>[^，,。？?！!\s]{2,10}?)(?:一?下)?(?:吗|么|不)?[？?\s]*$", RegexOptions.CultureInvariant),
        LtWishBeforeEn = new(@"\b(?:(?:do|will)\s+(?:i|we)\s+(?:still\s+)?have\s+(?:any\s+|enough\s+|some\s+)?time|is\s+there\s+(?:any\s+|enough\s+|some\s+)?(?:time|space|room)|(?:can|could)\s+(?:i|we)\s+(?:still\s+)?(?:fit|squeeze|get|do|have|grab|take|go\s+(?:to|for))(?:\s+in)?)\s+(?:(?:to|for)\s+)?(?:(?:a|an|the|my|our|some|another|go\s+for\s+an?|have\s+an?|get\s+an?)\s+)?(?<x>(?!(?:on|in|at|this|next|from|between|after|before|until|all|then|that|it|me|us)\b)[^,.?!\n]{2,30}?)(?:\s+(?:in|done))?\s+(?<w>before|after)\s+(?:the\s+|my\s+|our\s+)?(?<e>[^,.?!\n]{2,30}?)\s*\?*\s*$", Loose),
        LtWishBeforeZh = new(@"^(?:那么?|请问|对了|[，,\s])*(?:我们?)?(?<e>[^，,。？?！!\n]{2,12}?)(?<w>之前|以前|之后|以后|前|后)(?:我们?)?(?:还)?(?:有没有时间|有时间|能不能|能|可不可以|可以|来不来得及|来得及)(?:去|来|先|抽空|做)*(?:一?[个次场下])?(?<x>[^，,。？?！!\s]{2,10}?)(?:一?下)?(?:吗|么|不)?[？?\s]*$", RegexOptions.CultureInvariant),
        LtNotWish = new(@"安排|日程|事情?|空|时间|活动|作业|考试|改|挪|推迟|提前|取消|删|什么|多久|几|换|移|变|调|完成|做完|交|\b(?:anything|something|plans?|more|move|change|cancel|it|that|them|now)\b", Loose),
        LtOnlyWhenEn = new(LtLeadEn + @"(?:(?:let['’]?s\s+(?:do|say|go\s+(?:with|for)|make\s+it|take)|(?:i(?:['’]?ll|\s+will)\s+)?(?:do|go|take|book|put|make|add|schedule|set)(?:\s+(?:it|that))?(?:\s+(?:in|down|for))?|say)\s+)?(?<h>(?!(?:how|what)\s+about\b)[^,.?!\n]{1,30}?)(?:\s+(?:then|please|pls|is\s+(?:fine|good|ok(?:ay)?|perfect|great)|works(?:\s+for\s+me)?|sounds\s+good))*\s*[.!]*\s*$", Loose),
        LtOnlyWhenZh = new(LtLeadZh + @"(?:我们?)?(?:先)?(?:定|安排|放|约|改|选|排|加|订|去)*(?:在|到)?(?<h>[^，,。？?！!\s]{1,14}?)(?:吧|好了|就行|就好|可以|去|的话|了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        LtBookEn = new(LtLeadEn + @"(?:add|book|put|schedule|save|note)\s+(?:it|that|one)(?:\s+(?:in|down|then|for\s+me|please|to\s+my\s+calendar|in\s+my\s+calendar))*\s*[.!]*\s*$", Loose),
        LtBookZh = new(LtLeadZh + @"(?:那么?)?(?:帮我)?(?:加上|加进去|安排上|安排一?下?|排上|记上|约上|放进去|加一个|加)(?:吧|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        LtGapEn = new(LtLeadEn + @"how\s+(?:long|far|much\s+time|many\s+(?:days|hours|weeks))(?:\s+(?:is\s+(?:it|there)|are\s+(?:there|they)|is|are|do\s+i\s+have))?(?:\s+(?:in\s+)?between|\s+from)\s+(?:the\s+|my\s+)?(?<a>[^,.?!\n]{2,40}?)\s+(?:and|to|until|till)\s+(?:the\s+|my\s+)?(?<b>[^,.?!\n]{2,40}?)\s*\?*\s*$|" + LtLeadEn + @"how\s+far\s+apart\s+are\s+(?:the\s+|my\s+)?(?<a>[^,.?!\n]{2,40}?)\s+and\s+(?:the\s+|my\s+)?(?<b>[^,.?!\n]{2,40}?)\s*\?*\s*$", Loose),
        LtGapZh = new(LtLeadZh + @"(?:从)?(?<a>[^，,。？?！!\s]{2,14}?)(?:和|跟|与|到|离)(?<b>[^，,。？?！!\s]{2,14}?)(?:之间|中间|当中)?(?:一共|总共|还)?(?:相?(?:隔|差)|有|空)(?:了|着|出来?)?(?:多久|多长时间|几天|几个(?:小时|钟头|星期)|几周|多少(?:天|时间|小时|分钟))[呢啊呀]?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtBeforeEn = new(LtLeadEn + @"(?:what(?:['’]?s|\s+is|\s+do\s+(?:i|we)\s+have|\s+have\s+i\s+got)?(?:\s+(?:else|on|left|there|planned|scheduled|happening|coming(?:\s+up)?|to\s+do))*|(?:do\s+i\s+have\s+|is\s+there\s+)?anything(?:\s+(?:else|on|planned))*)\s+(?:before|until|till|up\s+to)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,40}?)\s*\?*\s*$", Loose),
        LtBeforeZh = new(LtLeadZh + @"(?:在|到)?(?<x>[^，,。？?！!\s那它这]{2,14}?)(?:之前|以前|前)(?:我)?(?:还|都)*(?:有|要做)(?:什么|哪些|啥)(?:事情?|安排|日程|活动)?(?:要做)?(?:吗|呢|么)?[？?。\s]*$|" + LtLeadZh + @"(?:在|到)?(?<x>[^，,。？?！!\s那它这]{2,14}?)(?:之前|以前|前)(?:我)?(?:还|都)*有(?:没有)?(?:别的|其他)?(?:事情?|安排|日程|活动)(?:吗|么)?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtForDayZh = new(@"^(?:帮我)?(?:给|在)(?<d>" + MaDayZh + @")(?=(?:再)?(?:加|添|新建|新增|记|安排)(?:上)?一?[个条项])", RegexOptions.CultureInvariant),
        LtDayTaskZh = new(@"^(?:帮我|我想|我要)?(?<d>" + MaDayZh + @")?(?:的)?(?:再)?(?:加|添加|添|新建|新增|建|记)(?:上)?一?[个条项]?新?的?(?:任务|待办)(?:吧|呗|一下)?[。！!\s]*$", RegexOptions.CultureInvariant),
        LtSpan = new(LtLeadZh + @"(?:这|那|整|一)?(?:个|门)?(?:学期|课程?|课)(?:一共|总共|到底|总)?(?:有|是|要(?:上|讲)?|上|讲|开|为期)?(?:多少|几)个?(?:周|星期|礼拜)(?:的?课)?[呢啊]?[？?。\s]*$|" + LtLeadEn + @"how\s+(?:many\s+weeks|long(?!\s+(?:is|are|does|do|has|have)\s+(?:there\s+in\s+)?(?:the|this|a|our|my)\s+(?:class|module|subject)\b))\s+(?:is|are|does|do|has|have)\s+(?:there\s+in\s+)?(?:the|this|a|our|my)\s+(?:whole\s+)?(?:semester|term|course|class|module|subject)(?:\s+(?:have|last|take|run|long|got|in\s+total))*\s*\?*\s*$", Loose),
        LtToList = new(@"^\s*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|also)[,\s]+)*(?:add|create|make|put|new)\s+(?:(?:a|an|another|one|new|some)\s+)*(?:task|to-?\s?do|item|thing)\s+(?:to|on|in|onto)\s+(?:the|my|our)\s+(?:to-?\s?do\s+|task\s+)?(?:list|tasks?|to-?dos?)(?:\s+(?:please|for\s+me))*\s*[.!]*\s*$", Loose),
        LtNoTask = new(@"^(?:list|lists|列表|清单|的时候|to\s+(?:the|my|our)\s+(?:list|to-?do|tasks?|calendar)|(?:to|on|in|for)\s+(?:it|that|this)\b)", Loose),
        LtNotDoneEn = new(@"^\s*(?:(?:no+|nope|nah|wait|sorry|oops|actually|hmm+|hold\s+on)[,.!\s]+)+(?:(?:it|that|this)\s*(?:['’]?s|is)?\s*(?:not|isn['’]?t|hasn['’]?t)(?:\s+(?:been|really|actually|quite|yet|all))*(?:\s+(?:done|finished|ready|complete|over|true))?(?:\s+yet)?|i\s*(?:haven['’]?t|have\s+not|didn['’]?t|did\s+not|['’]?m\s+not|am\s+not)(?:\s+(?:finish(?:ed)?|done|do|complete[d]?|submit(?:ted)?|hand(?:ed)?\s+it\s+in))?(?:\s+(?:it|that|with\s+it))?(?:\s+yet)?|not\s+(?:yet|done|finished)(?:\s+yet)?)\s*[.!]*\s*$", Loose),
        LtNotDoneZh = new(@"^(?:(?:不对|不是|等等|等一?下|啊|哦|抱歉|其实|不)[，,。\s]*)+(?:它|这个|我)?(?:还|其实|根本)*(?:没有?|未)(?:写完|做完|完成|弄完|弄好|交|还|好|搞定|买|写|做)?(?:呢|完)?[。！!\s]*$", RegexOptions.CultureInvariant),
        LtExamsOfEn = new(LtLeadEn + @"(?:(?:how|what)\s+about|when\s+(?:are|is)|what\s+are|which|what|(?:are|is)\s+there|do\s+(?:i|we)\s+have|list|tell\s+me)\s+(?:all\s+)?(?:the\s+|any\s+|my\s+)?(?:exams?|tests?|exams?\s+(?:and|or)\s+tests?|tests?\s+(?:and|or)\s+exams?)(?:\s+(?:are\s+there|is\s+there|do\s+(?:i|we)\s+have))?\s+(?:in|of|for|from)\s+(?<c>[^,.?!\n]{3,40}?)\s*\?*\s*$|" + LtLeadEn + @"(?:what|which|how\s+many)\s+(?:exams?|tests?)\s+(?:does|has)\s+(?<c>[^,.?!\n]{3,40}?)\s+(?:have|got)\s*\?*\s*$", Loose),
        LtExamsOfZh = new(LtLeadZh + @"(?<c>[^，,。？?！!\n]{3,20}?)\s*(?:这门课?)?\s*(?:的|都|一共)*(?:有)?(?:哪些|什么|哪几[场次个])?(?:考试|测验)(?:呢|有哪些|有什么|有哪几[场次]|都?是?什么时候|都?在什么时候|怎么安排)?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtExamsEn = new(LtLeadEn + @"(?:(?:what|how)\s+about\s+|any\s+)?(?:(?:the|my|any|other)\s+)*(?:exams?|finals|tests|quizzes|mid-?terms)(?:\s+(?:then|too|as\s+well))?\s*\?*\s*$", Loose),
        LtExamsZh = new(LtLeadZh + @"(?:我的?)?(?:考试|测验)(?:呢|有吗|有没有|有哪些|有什么)?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtWeeksEn = new(LtLeadEn + @"how\s+many\s+(?:more\s+)?weeks(?:\s+(?:are\s+(?:there|left)|is\s+(?:it|that|there)|do\s+(?:i|we)\s+(?:still\s+)?have|have\s+(?:i|we)\s+got|left|to\s+go))*(?:\s+(?:until|till|to|before|for)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{2,40}?))?(?:\s+(?:from\s+now|left))?\s*\?*\s*$", Loose),
        LtWeeksZh = new(LtLeadZh + @"(?:(?:离|距离?|到)?(?<x>[^，,。？?！!\n]{2,16}?))?(?:还)?(?:有|剩|差)(?:下)?(?:多少|几)个?(?:周|星期|礼拜)(?:开始|考|交)?[呢了啊]?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtAllOffEn = new(LtLeadEn + @"(?:i\s+(?:want|need)\s+to\s+|i['’]?d\s+like\s+to\s+|help\s+me\s+(?:to\s+)?)?(?:cancel|delete|remove|clear|drop|call\s+off|wipe|empty|erase)\s+(?:everything|all(?:\s+of)?(?:\s+(?:it|my|the|those|them))?(?:\s+(?<k>plans?|entries|meetings?|events?|appointments?|classes|lectures|things?|stuff|schedules?|calendar))?|my\s+(?:whole\s+|entire\s+)?(?:schedule|calendar|week|day|plans)|the\s+(?:whole|entire)\s+(?:week|day|weekend))(?:\s+(?:that\s+)?i\s+have)?(?:\s+(?:planned|scheduled|on))?(?:\s+(?:(?:on|for|in|from)\s+)?(?<d>" + MaDayEn + @"))?\s*[.!]*\s*$", Loose),
        LtAllOffZh = new(LtLeadZh + @"(?:帮我)?(?:(?:把|将)?(?<d>" + MaDayZh + @"|下个?月|这个?月)?的?(?:所有|全部)?的?(?:安排|日程|行程|事情?|活动|东西|(?<k>会议?|课))?(?:都|全部|全都|全)?(?:给我)?(?:取消|删掉|删除|删|清空|清掉|去掉|清|推掉)(?:掉|了)*|(?:取消|删掉|删除|清空|清掉|推掉)(?<d>" + MaDayZh + @"|下个?月|这个?月)的?(?:所有|全部)?的?(?:安排|日程|行程|事情?|活动|东西|(?<k>会议?|课))?)(?:吧|啊|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        LtWholeZh = new("所有|全部|都|全|安排|日程|行程|事情|清空", RegexOptions.CultureInvariant),
        LtJustEn = new(LtLeadEn + @"(?:only|just)?\s*(?:(?:cancel|delete|remove|drop)\s+)?(?:only\s+|just\s+)?(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{2,40}?)(?:\s+(?:then|please|only|for\s+now|will\s+do|is\s+enough))*\s*[.!]*\s*$", Loose),
        LtJustZh = new(LtLeadZh + @"(?:只|光|仅|先)(?:要|把|取消|删掉|删)*(?<x>[^，,。？?！!\s]{2,14}?)(?:取消|删掉|删)?(?:了)?(?:就行|就好|就可以|就够了?|吧|好了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        LtKeepEn = new(@"^\s*(?:(?:no|nah|nope|wait|hold\s+on|hang\s+on|hmm+|actually|ok(?:ay)?|on\s+second\s+thoughts?|sorry|oh|well|never\s*mind|nvm)[,.!\s]+)*(?:(?:let['’]?s\s+|i(?:['’]?ll|\s+will)\s+|just\s+|better\s+)?(?:keep|leave)\s+(?:it|that|them|those|everything|all\s+of\s+(?:it|them))(?:\s+(?:there|in|alone|as\s+(?:it|they)\s+(?:is|are|was|were)|then|for\s+now|after\s+all))*|don['’]?t\s+(?:cancel|delete|remove|touch)\s+(?:it|that|them|anything))\s*[.!]*\s*$", Loose),
        LtKeepZh = new(@"^(?:(?:不|等等|等一?下|算了|嗯|那|好像|还是)[，,\s]*)*(?:还是)?(?:先)?(?:都)?(?:留着|保留|留下|别(?:取消|删)(?:了)?|不(?:取消|删)了?|不动了?|先不动)(?:吧|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        LtElseEn = new(LtLeadEn + @"what(?:['’]?s|\s+is)?\s+(?:else|left)(?:\s+(?:is\s+there|is\s+happening|is\s+going\s+on|is\s+planned|is\s+on|is|do\s+i\s+have|have\s+i\s+got|do\s+i\s+need\s+to\s+do))?(?:\s+(?:on|for|happening|planned|in))*\s+(?<d>" + MaDayEn + @")\s*\?*\s*$", Loose),
        LtBetweenEn = new(LtLeadEn + @"(?:and\s+)?how\s+(?:long|far(?:\s+apart)?|much\s+time|many\s+(?:days|hours))(?:\s+(?:is\s+(?:it|there)|are\s+(?:there|they)|is|are|do\s+i\s+have))?(?:\s+(?:in\s+)?between(?:\s+(?:them|the\s+two|the\s+2|these|those|both|the\s+both))?|\s+(?:is\s+)?(?:the\s+)?gap(?:\s+between\s+(?:them|the\s+two))?|\s+(?:they\s+)?apart)\s*\?*\s*$|" + LtLeadEn + @"how\s+(?:long|big)\s+is\s+the\s+gap(?:\s+between\s+(?:them|the\s+two))?\s*\?*\s*$", Loose),
        LtBetweenZh = new(LtLeadZh + @"(?:它们|这两个|那两个|两个|两件事|这两件事|中间|之间|当中|[它这那])*(?:一共|总共)?(?:相?(?:隔|差)|有|空)(?:了|着|出来?)?(?:多久|多长时间|几天|几个(?:小时|钟头)|多少(?:天|时间|小时|分钟))[呢啊呀]?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtTaskEn = new(@"^\s*(?:(?:can|could)\s+you\s+|please\s+|pls\s+|ok(?:ay)?[,\s]+|and\s+|also\s+)*(?:add|create|make|new|put\s+in)\s+(?:(?:a|an|another|one|new|this)\s+)*(?:task|to-?\s?do)(?:\s+(?:item|called|named|that\s+says|saying|to))*\s+(?<x>(?!(?:for|on|by|due|in|at|with|like|please|about|list|tomorrow|today|next|this|and|from|it|as|then|to|now|too|again|instead|force|manager|(?:the|my|our)\s+(?:to-?\s?do\s+)?(?:lists?|tasks?|calendar|to-?dos?))\b)[^:：\n]{3,80})$", Loose),
        LtTaskZh = new(@"^(?:帮我|给我|请|麻烦你?|再|那|[，,\s])*(?:加|添加|新建|新增|建|创建|记)(?:上)?一?[个条项]?(?:新)?(?:任务|待办)(?:叫|是)?\s*(?<x>(?![，,。：:;；吧呢吗啊了的到在给为里中上清列去也就怎有要啥什])[^：:\n]{2,40})$", RegexOptions.CultureInvariant),
        LtNoteEn = new(LtLeadEn + @"(?:(?:note|write|jot|put|save|add)\s+(?:it|that|this)(?:\s+(?:down|as\s+a\s+(?:task|note|reminder|to-?do)|(?:on|to|in)\s+my\s+(?:to-?do\s+)?(?:list|tasks?|to-?dos?)))+|(?:make|take|leave|add)\s+(?:(?:it|that)\s+)?a\s+(?:note|task|reminder|to-?do)(?:\s+(?:of|for|about)\s+(?:it|that))?|remind\s+me(?:\s+(?:to\s+do\s+(?:it|that|so)|to\s+[a-z]+\s+(?:it|that|them|those|one)|about\s+(?:it|that)|to))?)(?:\s+(?:for\s+me|then|please|instead|myself))*\s*[.!]*\s*$", Loose),
        LtNoteZh = new(LtLeadZh + @"(?:你)?(?:帮我|给我|替我)?(?:先)?(?:(?:记|写)(?:个|一)?(?:笔|下来?|上|着|任务|待办|条)|提醒我(?:一下|一声|自己)?(?:去)?(?:订|买|做|弄|办|发|交|打|约|借|租|寄|印)?(?:一下)?)(?:就行|就好|吧|就可以|好了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        LtDueEn = new(LtLeadEn + @"(?:when|what\s+(?:day|date)|which\s+day)(?:['’]?s|\s+is|\s+was)?\s+(?:it|that|this)(?:\s+one)?\s+(?:due|to\s+be\s+(?:handed\s+in|submitted))(?:\s+(?:again|exactly|then|by))*\s*\?*\s*$|" + LtLeadEn + @"when\s+(?:do|must|should)\s+i\s+(?:(?:have|need)\s+to\s+)?(?:hand|submit|turn)\s+(?:it|that)(?:\s+in)?(?:\s+by)?\s*\?*\s*$|" + LtLeadEn + @"when\s*(?:is|['’]s)\s+(?:it|that)(?:\s+(?:again|on))?\s*\?*\s*$", Loose),
        LtDueZh = new(LtLeadZh + @"(?:它|这个|那个)?(?:是|要|得|该)*(?:什么时候|哪一?天|几号|周几|星期几|啥时候|什么时间)(?:之前|前)?(?:要|得|该)?(?:交|截止|到期|开始)?(?:来着|的|呢|啊)*[？?。\s]*$", RegexOptions.CultureInvariant),
        LtDueBeforeEn = new(LtLeadEn + @"(?:what(?:['’]?s|\s+is|\s+do\s+i\s+have|\s+have\s+i\s+got|\s+else|\s+must\s+i|\s+should\s+i)*|(?:is\s+|do\s+i\s+have\s+)?(?:there\s+)?anything(?:\s+else)?)(?:\s+(?:else|still|is|i\s+have))*\s+(?:due|to\s+(?:hand\s+in|submit|do|finish)|hand\s+in|submit)\s+(?:before|by|until|till)\s+(?:that|then|it)\s*\?*\s*$", Loose),
        LtDueBeforeZh = new(LtLeadZh + @"(?:在)?(?:那|它|这)?一?(?:天)?(?:之前|以前|前)(?:我)?(?:还|都)*(?:(?:有|要|得|该)*(?:什么|哪些|啥)(?:东西|作业|任务|事)?(?:要|得)?(?:交|截止|到期|做|完成)|(?:要|得|该|需要)*(?:交|做|完成)(?:的)?(?:有)?(?:什么|哪些|啥)(?:东西|作业|任务|事)?|(?:有|还有)(?:没有)?(?:东西|作业|任务|事)?(?:要|得)(?:交|做|完成))(?:的)?(?:吗|呢|么)?[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>「周一一点吃饭」: one o'clock right behind a day, not "a bit" (the hour was lost, 12-25). 「今天一点都不想学」 stays.</summary>
    private static readonly Regex OneOClock = new(@"(?<=[日号][，,]\s*|(?:周|星期|礼拜)[一二三四五六日天][，,]\s*)一点钟?(?=[吧，,。！!\s]*$|[，,])|(?<=(?:周|星期|礼拜)[一二三四五六日天末]|今天|明天|后天|[日号])\s*一点钟?(?=$|[^儿点钟一都也半整没不])(?![^，,。]{0,6}[都也](?:没|不))", RegexOptions.CultureInvariant);

    /// <summary>「今天一点都不想学」, 「明天一点也不忙」, 「一点胃口都没有」: no hour (it was asked "what time?" for 「都不想学」, 12-25).</summary>
    private static readonly Regex NotABit = new(@"(?<![\d晚早上下中])一点儿?(?<x>[\u4e00-\u9fff]{0,4}?)[都也](?<n>没|不)", RegexOptions.CultureInvariant);

    private static readonly Regex
        LtCutEn = new(@"^\s*(?:(?:actually|well|so|hmm+|oh|right|anyway|alright)[,\s]+)+(?=(?:please\s+|can\s+you\s+|could\s+you\s+)?(?:put|add|schedule|book|set|remind|create|note|plan)\b)", Loose),
        LtCutZh = new(@"^那(?:么|就)?[，,\s]*(?=(?:下下?|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|大后天|\d{1,2}\s*(?:月|号|日))", RegexOptions.CultureInvariant),
        LtOutsideEn = new(LtLeadEn + @"(?:(?:can|could)\s+you\s+|please\s+)?(?:cancel|end|stop)\s+(?:the\s+|my\s+|our\s+|that\s+|this\s+)?(?<x>[\w'’ -]{0,24}?(?:subscriptions?|memberships?|orders?|bookings?|reservations?|flights?|tickets?|hotel(?:\s+room)?|(?:free\s+)?trial|account|deliver(?:y|ies)|taxi|ride))(?:\s+(?:for\s+me|please|then|now))*\s*[.!?]*\s*$", Loose),
        LtOutsideZh = new(LtLeadZh + @"(?:帮我)?(?:(?:取消|退掉|退订|退了|退)(?:掉|了)?(?:我的?|那个)?(?<x>[^，,。？?！!\s]{0,8}?(?:订阅|会员|订单|机票|车票|火车票|高铁票|酒店|预订|外卖|套餐|航班|挂号|打车))|把(?:我的?|那个)?(?<x>[^，,。？?！!\s]{0,8}?(?:订阅|会员|订单|机票|车票|火车票|高铁票|酒店|预订|外卖|套餐|航班|挂号))(?:给我)?(?:取消|退掉|退了|退))(?:掉|了|吧|一下)*[。！!\s]*$", RegexOptions.CultureInvariant),
        LtTasksEn = new(LtLeadEn + @"(?:(?:any|my|the|how\s+about|what\s+about)\s+)*(?:tasks?|to-?\s?dos?)(?:\s+(?:then|for\s+me))?\s*\?*\s*$", Loose),
        LtTasksZh = new(LtLeadZh + @"(?:我的?)?(?:任务|待办)(?:呢|有吗|有哪些)?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtElseDue = new(LtLeadEn + @"what(?:['’]?s|\s+is)?\s+else(?:\s+is)?\s+due\s+(?:on\s+|by\s+)?(?<d>" + MaDayEn + @")\s*\?*\s*$", Loose),
        LtThanks = new(@"^\s*(?:(?:ok(?:ay)?|no\s+(?:problem|worries)|that['’]?s\s+(?:fine|ok(?:ay)?)|never\s*mind|all\s+good|fine|alright)[,.!\s]+)*(?:thanks?|thank\s+you|thx|ty)(?:\s+(?:anyway|though|all\s+the\s+same|a\s+lot|so\s+much))+\s*[.!]*\s*$", Loose),
        LtLeadWish = new(@"^\s*(?:(?:and|ok(?:ay)?|also|please|pls)[,\s]+)*(?:with|give\s+me|set|add|i\s+want)\s+(?:an?\s+)?(?<n>(?:\d{1,3}|an|half\s+an|one|two)[\s-]*(?:minutes?|mins?|hours?|hrs?))\s+(?:reminder|alert|notice|heads[\s-]?up)(?:\s+(?:please|too|for\s+it))*\s*[.!]*\s*$", Loose),
        LtFeastEn = new(LtLeadEn + @"how\s+(?:many\s+(?:more\s+)?(?:days|weeks)|long)(?:\s+(?:are\s+(?:there|left)|is\s+(?:it|there)|do\s+(?:i|we)\s+have|left|to\s+go))*\s+(?:until|till|to|before)\s+(?<x>christmas(?:\s+(?:day|eve))?|xmas|(?:the\s+)?new\s+year(?:['’]?s)?(?:\s+(?:day|eve))?|valentine['’]?s(?:\s+day)?)\s*\?*\s*$", Loose),
        LtFeastZh = new(LtLeadZh + @"(?:离|距离?|到)(?<x>圣诞节?|平安夜|元旦|新年|跨年夜?|情人节)(?:还)?(?:有|剩|差)?(?:下)?(?:多少|几)(?:天|周|个?星期|个?礼拜)[呢了啊]?[？?。\s]*$", RegexOptions.CultureInvariant),
        LtMealEn = new(LtLeadEn + @"(?:is|are|will)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{2,40}?)\s+(?:be\s+)?(?<w>before|after)\s+(?<m>breakfast|lunch|noon|midday|dinner)\s*\?*\s*$", Loose),
        LtMealZh = new(LtLeadZh + @"(?<x>[^，,。？?！!\s]{2,14}?)(?:是|在)*(?<m>早饭|早餐|午饭|午餐|中午|晚饭|晚餐)(?:之|以)?(?<w>前|后)面?(?:吗|么|吧)?[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>"actually put gym on Tuesday at 6pm", 「那周二晚上六点健身」: what only leads up to an order is no part of the name; 「给周五加个日程」 is 「周五加个日程」.</summary>
    private static string StraightOrder(string message, bool english)
    {
        if (message.Length > 90 || message.Contains('\n')) return message;
        if (english) return LtCutEn.Match(message) is { Success: true } lead ? message[lead.Length..] : message;
        if (LtForDayZh.Match(message) is { Success: true } day) return day.Groups["d"].Value + message[day.Length..];
        return LtCutZh.Match(message) is { Success: true } then && !AsksByForm(message) ? message[then.Length..] : message;
    }

    /// <summary>What a question was about: "do I have time for a haircut on Monday?"; what the program said it cannot do; the thing the student named last, loosely; the days that were to be cleared.</summary>
    private (string What, int Turn)? _wished, _deedAsked, _spokeOf, _allOff;

    /// <summary>"can you book a room for the group meeting please" is "book a room for the group meeting" as a task.</summary>
    private static readonly Regex LtAsking = new(@"^\s*(?:(?:hey|hi|ok(?:ay)?|so|and|then|also|please|pls|can\s+you|could\s+you|would\s+you|will\s+you|help\s+me(?:\s+to)?|i\s+(?:want|need)\s+you\s+to)[,\s]+)+|(?:[,\s]+(?:for\s+me|please|pls|thanks?))+$|^(?:(?:你)?(?:帮我|给我|替我|帮忙|麻烦你?|请你?|劳驾|能不能|可以|能|可不可以|那|再)[，,\s]*)+|(?:吗|吧|一下|可以吗|好吗|行吗)+$", Loose);

    /// <summary>The two lines that were set side by side.</summary>
    private (string First, string Second, int Turn)? _twoTold;

    /// <summary>A bare hour as the clock has it where it lies inside the span ("9" before 10:00 is 9 in the morning); null when both or neither fit.</summary>
    private static string? HourWithin(string said, string from, string to)
    {
        if (Regex.Match(said, @"^\D*?(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})\s*(?:点(?<half>半)?|[:：](?<m>\d\d))?\s*(?:钟)?\s*$") is not { Success: true } m) return null;
        var hour = int.TryParse(m.Groups["h"].Value, out var n) ? n : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0;
        if (hour is < 1 or > 12) return null;
        var minute = m.Groups["half"].Success ? 30 : m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        var fit = new[] { hour % 12, hour % 12 + 12 }.Select(h => $"{h:00}:{minute:00}").Where(t => string.CompareOrdinal(t, "06:00") >= 0 && string.CompareOrdinal(t, from) >= 0 && string.CompareOrdinal(t, to) < 0).ToList();
        return fit is [var one] ? one : null;
    }

    /// <summary>「理个发」, 「喝个咖啡」 as the name of an entry: 理发, 喝咖啡; 「去趟银行」 keeps its 去.</summary>
    private static string WithoutGe(string thing) => Regex.Match(thing, "^一?趟(?<b>[^\\s]{1,8})$", RegexOptions.CultureInvariant) is { Success: true } trip ? "去" + trip.Groups["b"].Value : Regex.Replace(thing, "^(?<a>[理洗吃睡跑散喝看开剪买打聊拍健上做写逛取拿寄补背练见签办染游爬])一?个(?<b>[\u4e00-\u9fff]{1,4})$", "${a}${b}", RegexOptions.CultureInvariant);

    private void ForgetLongTalk() => (_wished, _deedAsked, _spokeOf, _allOff, _twoTold) = (null, null, null, null, null);

    private void SpokeOf(string message, IReadOnlyCollection<string> names)
    {
        var words = IntentFrame.WithoutDatesAndTimes(message);
        var scored = names.Select(n => (Name: PlannerTools.SplitPlace(n).Title.Trim(), Score: NamedIn(words, PlannerTools.SplitPlace(n).Title, strict: false))).Where(x => x.Score > 0).DistinctBy(x => x.Name).OrderByDescending(x => x.Score).ToList();
        if (scored.Count == 1 || scored.Count > 1 && scored[0].Score > scored[1].Score) _spokeOf = (scored[0].Name, _turnNo);
    }

    /// <summary>What "it" is: the exam a plan was asked for, the thing the student named last, or the one that was told last.</summary>
    private async Task<List<(string Title, bool Task, string Line, DateTime Day)>> TalkedOfAsync(CancellationToken ct)
    {
        var focus = await FocusAsync(2, ct).ConfigureAwait(false);
        if (_planExam is var (exam, asked) && _turnNo - asked <= 3 && (focus is null || focus.Turn <= asked)) return await SaidThingAsync(exam, ct).ConfigureAwait(false);
        if (_spokeOf is var (name, spoken) && _turnNo - spoken is >= 1 and <= 2 && (focus is null || focus.Turn < spoken)) return await SaidThingAsync(name, ct).ConfigureAwait(false);
        return focus is null ? [] : (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Line == focus.Line || PlannerTools.SplitPlace(a.Title).Title.Trim() == focus.Name && a.Day.Date == focus.Day.Date).Take(1).ToList();
    }

    /// <summary>The sentence goes on with the calendar or the tasks that were talked of, or is an order about them: it is not looked up in the materials ("how many weeks until the final?" went there).</summary>
    private async Task<bool> OfTheTalkAsync(string message, CancellationToken ct)
    {
        if (LastExamAsked(message) || SlWeekMost.IsMatch(message)) return true;   // "when was my last exam": the calendar has the days that are over
        // "which week is the final", when no plan gave its week
        if (SlWeekOf.Match(message) is { Success: true } weekOf && await SlOneAsync(weekOf.Groups["x"].Value, ct).ConfigureAwait(false) is not null) return true;
        var text = message.Trim();
        if (text.Length > 110 || text.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return false;
        var english = !text.Any(SearchTerms.IsCjk);
        if ((english ? LtTaskEn : LtTaskZh).IsMatch(text) || _deedAsked is var (_, refused) && _turnNo - refused is >= 1 and <= 2 && (english ? LtNoteEn : LtNoteZh).IsMatch(text)) return true;
        if ((english ? LtAllOffEn : LtAllOffZh).IsMatch(text) && (english || LtWholeZh.IsMatch(text))) return true;
        if (await LongOfAsync(text, ct).ConfigureAwait(false) is not null) return true;   // "how long is the final" was looked up in the materials
        if ((english ? LtWeeksEn : LtWeeksZh).Match(text) is { Success: true } weeks && weeks.Groups["x"].Value.Trim() is { Length: > 1 } x) return (await SaidThingAsync(x, ct).ConfigureAwait(false)).Count > 0;
        if ((english ? LtBetweenEn : LtBetweenZh).IsMatch(text)) return _twoTold is var (_, _, side) && _turnNo - side <= 2 || _manyListed is { Lines.Count: 2 } many && _turnNo - many.Turn <= 2;
        if ((english ? LtGapEn : LtGapZh).Match(text) is { Success: true } gap) return (await SaidThingAsync(gap.Groups["a"].Value, ct).ConfigureAwait(false)).Count == 1 && (await SaidThingAsync(gap.Groups["b"].Value, ct).ConfigureAwait(false)).Count == 1;
        if ((english ? LtBeforeEn : LtBeforeZh).Match(text) is { Success: true } upTo) return (await SaidThingAsync(upTo.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 1;
        return !PlanJustTalkedOf() && (LeftAlone.IsMatch(text) || (english ? LtWeeksEn : LtWeeksZh).IsMatch(text) || (english ? LtDueBeforeEn : LtDueBeforeZh).IsMatch(text) || (english ? LtDueEn : LtDueZh).IsMatch(text)
            || (english ? LtExamsEn : LtExamsZh).IsMatch(text) || (english ? CsLeadDayEn : CsLeadAloneZh).IsMatch(text)) && (await TalkedOfAsync(ct).ConfigureAwait(false)).Count > 0;
    }

    /// <summary>"ok then just note it down for me", 「那帮我记一笔就行」, right after "I can't book …": it becomes a task of the student's own. Read before anything takes "note it down" for a text to write.</summary>
    private string DeedAsTask(string message)
    {
        if (_deedAsked is not var (deed, refused) || _turnNo - refused is < 1 or > 2 || message.Length > 60 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return message;
        var english = !message.Any(SearchTerms.IsCjk);
        if (!(english ? LtNoteEn : LtNoteZh).IsMatch(message)) return message;
        _deedAsked = null;
        _taskLead = _turnNo;
        return (english ? "add a task: " : "加个任务：") + deed;
    }

    private async Task<(ChatReply? Reply, string Message)?> LongTalkAsync(string message, bool english, IReadOnlyCollection<string> names, CancellationToken ct)
    {
        var text = message.Trim();
        if (text.Length > 110) return null;
        var today = FrameClock().Date;
        var pending = CurrentFrame is { } holds && PendingStaged(holds).Count > 0;
        // "no wait, it isn't", 「等等还没写完」, with the card that marks it as done waiting
        if (((english ? LtNotDoneEn : LtNotDoneZh).IsMatch(text) || _doneSpoken is var (_, doneAt) && _turnNo - doneAt == 1 && (english ? LtNotDoneEn : LtNotDoneZh).IsMatch((english ? "no, " : "不，") + text)) && await DoneRefusedAsync(ct).ConfigureAwait(false) is { } unmarked) return (unmarked, message);
        SpokeOf(text, names);

        if ((english ? LtWishEn : LtWishZh).Match(text) is { Success: true } wish && wish.Groups["x"].Value.Trim() is { Length: > 1 } thing && !SaysDay(thing) && !LtNotWish.IsMatch(thing) && !HourSaid.IsMatch(thing) && !PlanTable.IsKind(thing))
        {
            _wished = (WithoutGe(thing), _turnNo);
            if (!english && DayAsked.Read(text, today) is null) return (null, wish.Groups["day"].Value + "有空吗");   // 「周三能不能安排游泳」
        }
        else if ((english ? LtWishBeforeEn : LtWishBeforeZh).Match(text) is { Success: true } edge && edge.Groups["x"].Value.Trim() is { Length: > 1 } wanted && !LtNotWish.IsMatch(wanted) && !HourSaid.IsMatch(wanted) && !PlanTable.IsKind(wanted))
        {
            _wished = (WithoutGe(wanted), _turnNo);
            // "can I go for a run after the group meeting?": the time after it is told, and what for stays in mind
            if ((edge.Groups["w"].Value.Contains('后') || edge.Groups["w"].Value.StartsWith("after", StringComparison.OrdinalIgnoreCase)) && (await SaidThingAsync(edge.Groups["e"].Value, ct).ConfigureAwait(false)).Count(t => !t.Task) == 1)
                return (null, english ? $"am i free after the {edge.Groups["e"].Value.Trim()}?" : $"{edge.Groups["e"].Value.Trim()}以后有空吗");
        }
        else if (!Regex.IsMatch(text, @"(?:呢|吗|么|[？?])\s*$") && _wished is var (want, wished) && _turnNo - wished <= 3 && !(_lastMade is var (_, made) && made > wished))
        {
            // 「周日能洗个衣服吗」, 「下午三点洗」: the verb once more
            if (!english && text.TrimEnd('。', '！', '!', ' ', '吧') is { Length: > 2 } short_ && short_[^1] == want[0] && "点半刻分".Contains(short_[^2])) text = short_[..^1];
            // "ok 4pm", 「那就四点」, "tuesday at 2 then": the hour, or the day with it, for what was asked about
            var day = _dayBefore is ({ Days: [var one] }, var told) && told >= wished ? one : (DateTime?)null;
            var freeStart = day is null && _freeFrom is var (freeAfter, freeTold) && freeTold >= wished && _listedDay is not null ? freeAfter.ToString("HH:mm", CultureInfo.InvariantCulture) : null;
            if (freeStart is not null) day = _listedDay;
            if ((english ? LtOnlyWhenEn : LtOnlyWhenZh).Match(text) is { Success: true } when && when.Groups["h"].Value.Trim() is { Length: > 0 } h && OnlyAnHour(h) is var hour && (hour || SaysDay(h) && OnlyADay(h)))
            {
                if (SaysDay(h))
                {
                    _wished = null;
                    return (null, english ? $"add {want} {(MaBareDay.IsMatch(h) ? "on " : string.Empty)}{h}" : $"加个日程，{h}{want}");
                }

                if (day is { } on)
                {
                    _wished = null;
                    if (freeStart is not null && HourWithin(h, freeStart, "24:00") is { } after0) h = after0;
                    var half = freeStart is null && _dayBefore?.Asked.Part is { } part && !IntentFrame.SaysHalfOfDay(h) && !Regex.IsMatch(h, @"[ap]\.?m\b|noon|midnight|\b(?:1[3-9]|2[0-3])[:.]|[:：]\d\d", Loose) ? part : ((string From, string To, string Zh, string En)?)null;
                    // "before the dentist at 10": nine is the nine that lies before it, and the span itself is no half of the day
                    if (half is { } edge0 && Regex.IsMatch(edge0.From + edge0.To, @"^(?:00:00\d\d:\d\d|\d\d:\d\d24:00)$"))
                    {
                        half = null;
                        if (HourWithin(h, edge0.From, edge0.To) is { } fits) h = fits;
                    }

                    var at = english && !Regex.IsMatch(h, @"^(?:at|from|around|about)\b", Loose) ? "at " + h : h;
                    return (null, english ? $"add {want} on {DayText(on, true)} {at}{(half is { } e ? " in the" + e.En : string.Empty)}" : $"加个日程，{DayText(on, false)}{half?.Zh}{h}{want}");
                }
            }

            // "can I fit a haircut in?" with two days between, and "ok book it for me": which of them is asked
            if (!pending && day is null && (english ? LtBookEn : LtBookZh).IsMatch(text))
            {
                _wished = null;
                var wishedFor = NewFrame("typed", message);
                wishedFor.Title = want;
                return (Wait(wishedFor, "date", FrameMessages.T1(want)), message);
            }

            if (!pending && day is { } that && (english ? LtBookEn : LtBookZh).IsMatch(text))
            {
                _wished = null;
                return (null, english ? $"add {want} on {DayText(that, true)}" : $"加个日程，{DayText(that, false)}{want}");
            }
        }

        // 「周一有空吗」, 「那就四点」: what it is has not been said, so it is asked
        if (!english && _wished is null && !pending && _dayBefore is ({ Days: [var wholeDay], Free: true } free, var freeAt) && _turnNo - freeAt is >= 1 and <= 2 && !Regex.IsMatch(text, "[改挪换推移调]") && LtOnlyWhenZh.Match(text) is { Success: true } alone && alone.Groups["h"].Value.Trim() is { Length: > 0 } at0 && !SaysDay(at0) && OnlyAnHour(at0))
            return (null, $"加个日程，{DayText(wholeDay, false)}{(free.Part is { } half0 && !IntentFrame.SaysHalfOfDay(at0) ? half0.Zh : string.Empty)}{at0}");
        // "am I free on thursday", "ok 4pm then"
        if (english && _wished is null && !pending && _dayBefore is ({ Days: [var thatDay], Free: true } freeOn, var askedAt) && _turnNo - askedAt is >= 1 and <= 2 && LtOnlyWhenEn.Match(text) is { Success: true } onlyHour
            && onlyHour.Groups["h"].Value.Trim() is { Length: > 0 } hourIs && !SaysDay(hourIs) && OnlyAnHour(hourIs))
        {
            var hourSaid = Regex.IsMatch(hourIs, "^(?:at|from|around|about)\\b", Loose) ? hourIs : "at " + hourIs;
            var unnamed = NewFrame("typed", message);
            unnamed.Date = thatDay;
            if (freeOn.Part is { } ofPart && !IntentFrame.SaysHalfOfDay(hourIs)) hourSaid += " in the" + ofPart.En;
            if (IntentFrame.AllTimes(hourSaid) is [var clock, ..])
            {
                if (clock.AmPmUnclear) (unnamed.TimeWords, unnamed.HalfOpen) = (hourSaid, true);
                else (unnamed.Start, unnamed.End, unnamed.EndAssumed, unnamed.TimeWords) = (clock.Start, clock.End, clock.EndAssumed, hourSaid);
            }
            else (unnamed.TimeWords, unnamed.HalfOpen) = (hourSaid, true);   // "ok 4 then"

            return (Wait(unnamed, "title", FrameMessages.T3()), message);
        }

        if ((english ? LtExamsEn : LtExamsZh).IsMatch(text) && !PlanJustTalkedOf() && !(Regex.IsMatch(text, "quiz|小测", Loose) && !(await AheadAsync(ct).ConfigureAwait(false)).Any(a => Regex.IsMatch(a.Title, "quiz|小测|测验", Loose))) && await ExamsAheadAsync(message, new DayAsked([], null, false, "exam") { Assumed = true }, ct).ConfigureAwait(false) is { } exams) return (exams, message);

        // "how many weeks until the final?"
        var weeks = (english ? LtWeeksEn : LtWeeksZh).Match(text);
        // "how many days until Christmas?", 「离元旦还有几周」: a day everyone knows, counted by the program
        if ((english ? LtFeastEn : LtFeastZh).Match(text) is { Success: true } feast && (await SaidThingAsync(feast.Groups["x"].Value, ct).ConfigureAwait(false)).Count == 0)
        {
            var (month, on) = feast.Groups["x"].Value.ToLowerInvariant() switch
            {
                var f when Regex.IsMatch(f, "eve|平安夜", Loose) && Regex.IsMatch(f, "christmas|xmas|平安夜", Loose) => (12, 24), var f when Regex.IsMatch(f, "christmas|xmas|圣诞", Loose) => (12, 25),
                var f when Regex.IsMatch(f, "eve|跨年", Loose) => (12, 31), var f when Regex.IsMatch(f, "valentine|情人节", Loose) => (2, 14), _ => (1, 1),
            };
            var next = new DateTime(today.Year, month, on) is var thisYear && thisYear < today ? thisYear.AddYears(1) : thisYear;
            var (left, line) = ((int)(next - today).TotalDays, $"{feast.Groups["x"].Value.Trim()} {FrameMessages.Day(next)}");
            return (FrameReply(Regex.IsMatch(text, "week|周|星期|礼拜", Loose) ? FrameMessages.T274Weeks(left, line) : FrameMessages.T274Days(left, line)), message);
        }

        if (LtSpan.IsMatch(text)) return SpanOfCourses(message) is { } span ? (span, message) : null;
        if (weeks.Success && (weeks.Groups["x"].Value.Trim() is { Length: > 1 } x ? await SaidThingAsync(x, ct).ConfigureAwait(false) : await TalkedOfAsync(ct).ConfigureAwait(false)) is { Count: > 0 and <= 3 } until)
            return (Listed(message, string.Join("\n", until.Select(u => FrameMessages.T274Weeks((int)(u.Day.Date - today).TotalDays, u.Line))), [.. until.Select(u => u.Line)]), message);
        if (weeks.Success && weeks.Groups["x"].Value.Trim() is { Length: > 1 } unknown && !SaysDay(unknown)) return (FrameReply(FrameMessages.T274NoDay(unknown)), message);

        // "what is due before that?"
        if ((english ? LtDueBeforeEn : LtDueBeforeZh).IsMatch(text) && await TalkedOfAsync(ct).ConfigureAwait(false) is [var limit])
        {
            var due = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Day.Date <= limit.Day.Date && a.Line != limit.Line).Select(a => a.Line).ToList();
            return (due.Count == 0 ? FrameReply(FrameMessages.T274NoneBefore(limit.Day)) : Listed(message, FrameMessages.T274Before(limit.Day, due), due), message);
        }

        // "cancel everything next week": what stands there, and where deleting is done; "just the dentist then" after it
        if ((english ? LtAllOffEn : LtAllOffZh).Match(text) is { Success: true } off && (english || LtWholeZh.IsMatch(text)) && !(pending && off.Groups["d"].Value.Length == 0) && await AllOffAsync(message, off, english, ct).ConfigureAwait(false) is { } list) return (list, message);
        if (_allOff is var (_, offAt) && _turnNo - offAt is >= 1 and <= 3 && (english ? LtJustEn : LtJustZh).Match(text) is { Success: true } just && (!english || Regex.IsMatch(text, @"\b(?:only|just)\b", Loose)) && await SaidThingAsync(just.Groups["x"].Value, ct).ConfigureAwait(false) is { Count: > 0 })
            return (null, english ? "delete the " + just.Groups["x"].Value.Trim() : "取消" + just.Groups["x"].Value.Trim());
        if ((english ? LtKeepEn : LtKeepZh).IsMatch(text) && !pending && !(_lastAtOnce is { } done && _turnNo - done.Turn <= 1)) return (FrameReply(FrameMessages.T68()), message);
        if (english && LtElseEn.Match(text) is { Success: true } rest) return (null, $"what do I have {(MaBareDay.IsMatch(rest.Groups["d"].Value) ? "on " : string.Empty)}{rest.Groups["d"].Value}?");

        // "how many days between the dentist and the final?", 「看牙医和期末隔几天」
        if ((english ? LtGapEn : LtGapZh).Match(text) is { Success: true } two && await SaidThingAsync(two.Groups["a"].Value, ct).ConfigureAwait(false) is [var one0] && await SaidThingAsync(two.Groups["b"].Value, ct).ConfigureAwait(false) is [var other0] && one0.Line != other0.Line)
        {
            _twoTold = (one0.Line, other0.Line, _turnNo);
            if (await BetweenThemAsync(message, ct).ConfigureAwait(false) is { } apart) return (apart, message);
        }

        // "what do I have before the final?": everything up to then, not the final itself
        if ((english ? LtBeforeEn : LtBeforeZh).Match(text) is { Success: true } upTo && await SaidThingAsync(upTo.Groups["x"].Value, ct).ConfigureAwait(false) is [var end0])
        {
            var before0 = (await AheadAsync(ct).ConfigureAwait(false)).TakeWhile(a => a.Line != end0.Line).Select(a => a.Line).ToList();
            var told0 = before0.Take(12).ToList();
            var answer0 = before0.Count == 0 ? FrameReply(FrameMessages.T274Free(end0.Line)) : Listed(message, FrameMessages.T274UpTo(before0.Count, told0, end0.Line), told0);
            _spokeOf = (PlannerTools.SplitPlace(end0.Title).Title.Trim(), _turnNo);
            return (answer0, message);
        }

        // "how long between them?"
        if ((english ? LtBetweenEn : LtBetweenZh).IsMatch(text) && await BetweenThemAsync(message, ct).ConfigureAwait(false) is { } gap) return (gap, message);

        // "add a task buy printer ink", 「加个任务买墨盒」: with no colon and no day; then "when is it due?" is asked
        if (english && LtToList.IsMatch(text))
        {
            _taskLead = _turnNo;
            return (null, "add a new task please");
        }

        if (!english && LtDayTaskZh.Match(text) is { Success: true } onDay)
        {
            _taskLead = _turnNo;
            return (null, "加个任务，" + (onDay.Groups["d"].Value is { Length: > 0 } of ? of + "截止" : string.Empty));
        }

        if (TaskAsk.Match(text) is { Success: true, Index: < 14 } head && text[(head.Index + head.Length)..].Trim() is { Length: > 1 } behind && !AsksByForm(text) && !LtNoTask.IsMatch(behind)) _taskLead = _turnNo;
        if ((english ? LtTaskEn : LtTaskZh).Match(text) is { Success: true } task && !(CurrentFrame is { Waiting: not "none" }))
        {
            _taskLead = _turnNo;
            return (null, (english ? "add a task: " : "加个任务：") + task.Groups["x"].Value.Trim());
        }


        // "when is it due?" of the thing the question before was about
        if ((english ? LtDueEn : LtDueZh).IsMatch(text) && _spokeOf is var (name, spoken) && _turnNo - spoken is >= 1 and <= 2 && (await FocusAsync(2, ct).ConfigureAwait(false) is not { } newer || newer.Turn < spoken) && await SaidThingAsync(name, ct).ConfigureAwait(false) is [var its])
            return (Listed(message, FrameMessages.T88Line(its.Line), [its.Line]), message);
        // "cancel my subscription": nothing of the calendar, and nothing the program can do (the entry told last was listed for it)
        if ((english ? LtOutsideEn : LtOutsideZh).Match(text) is { Success: true } outside && outside.Groups["x"].Value.Trim() is { Length: > 1 } bought && (await SaidThingAsync(bought, ct).ConfigureAwait(false)).Count == 0)
            return (FrameReply(FrameMessages.T275(bought)), message);
        if (LtThanks.IsMatch(text)) return (FrameReply(FrameMessages.T232()), message);
        if (LtLeadWish.Match(text) is { Success: true } ahead) return (null, $"remind me {ahead.Groups["n"].Value} before");
        if ((english ? LtTasksEn : LtTasksZh).IsMatch(text) && !(_dayBefore is var (_, dayAt) && _turnNo - dayAt <= 2)) return (null, english ? "what tasks do I have?" : "我有哪些任务？");
        if (english && LtElseDue.Match(text) is { Success: true } alsoDue) return (null, $"what is due {(MaBareDay.IsMatch(alsoDue.Groups["d"].Value) ? "on " : string.Empty)}{alsoDue.Groups["d"].Value}?");
        // "is the group meeting before lunch?"
        if ((english ? LtMealEn : LtMealZh).Match(text) is { Success: true } meal && (english || AsksByForm(text)) && await SaidThingAsync(meal.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: false } eaten]
            && FxClock(FxHours.Match(eaten.Line).Groups["a"]) is { } from0)
        {
            var edge = new TimeOnly(meal.Groups["m"].Value.ToLowerInvariant() is "breakfast" or "早饭" or "早餐" ? 8 : meal.Groups["m"].Value.ToLowerInvariant() is "dinner" or "晚饭" or "晚餐" ? 18 : 12, 0);
            var early0 = from0 < edge;
            return (Listed(message, (early0 == meal.Groups["w"].Value.ToLowerInvariant() is "before" or "前" ? PromptLanguage.A("是的。", "Yes. ", "Ya. ") : PromptLanguage.A("不是。", "No. ", "Tidak. ")) + FrameMessages.T88Line(eaten.Line), [eaten.Line]), message);
        }

        return null;

        bool OnlyAnHour(string s) => (HourSaid.IsMatch((english ? "at " : string.Empty) + s) || BareHourIn((english ? "at " : string.Empty) + s) is not null || english && CsValueEn.IsMatch(s)) && OnlyADay(s);
        static bool OnlyADay(string s) => Regex.IsMatch(s, @"^(?:at\s+|around\s+|about\s+)?\d{1,2}$", Loose) || ContentOf(Regex.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(s, DateTime.Today)), @"\b(?:at|on|in|the|around|about|from)\b", " ", Loose)).Length == 0 || Regex.IsMatch(s, @"^(?:half\s+past\s+\w+|\w+\s+o['’]?clock)$", Loose);
    }

    /// <summary>「ABC221 的考试呢」, "when are the exams in ABC221?": those the calendar has, and the rows of its plan that give a test a week.</summary>
    private async Task<ChatReply?> ExamsOfCourseAsync(string message, CancellationToken ct)
    {
        var english = !message.Any(SearchTerms.IsCjk) || LtExamsOfEn.IsMatch(message);
        if (message.Length > 80 || AsksToDelete(message) || ChangeAsked.IsMatch(message) || (english ? LtExamsOfEn : LtExamsOfZh).Match(message.Trim()) is not { Success: true } m || m.Groups["c"].Value.Trim() is not { Length: > 2 } course || SaysDay(course) || KnowledgeStore is not { } kb) return null;
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        var code = CodeOf(course);
        var its = plans.Where(p => code.Length > 0 ? CodeOf(p.Document.Name) == code || CodeOf(Regex.Replace(p.Pages.FirstOrDefault()?.Text ?? string.Empty, @"\n[\s\S]*$", string.Empty)) == code
            : PlanTitles(p.Document.Name, p.Pages.FirstOrDefault()?.Text ?? string.Empty).Any(t => course.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
        if (its is not [var plan]) return null;
        var own = code.Length > 0 ? code : CodeOf(plan.Document.Name);
        var there = own.Length == 0 ? [] : (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && TitleExam.IsMatch(a.Title) && CodeOf(a.Title) == own).ToList();
        var rows = PlanTable.ExamRows(plan.Pages).Where(r => !there.Any(a => PlanTable.NamesOf("final exam").Any(g => g.Any(n => PlanTable.Has(a.Title, n) && PlanTable.Has(r.Text, n))))).ToList();
        if (there.Count == 0 && rows.Count == 0) return null;
        List<string> lines = [.. there.Select(a => a.Line)];
        if (rows.Count == 0) return Listed(message, FrameMessages.T88Line(lines[0]), lines);
        _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Week, "exam"), [plan.Document.Id]);
        return ChatReply.Of(FrameMessages.T274Exams(lines, rows.Select(r => r.Text).ToList())) with { ByProgram = true, Sources = SourcesOf(rows.Select(r => r.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(rows.Count) };
    }

    /// <summary>"how many weeks is the course?", 「这门课一共几周」: the last week its plan names. Nothing of the kind stands in the calendar, and a model made up a number.</summary>
    private ChatReply? SpanOfCourses(string message)
    {
        if (KnowledgeStore is not { } kb) return null;
        var plans = Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb);
        var last = plans.Select(p => (p.Document.Name, Row: WeekAsked.RowsOf(p.Pages).OrderByDescending(r => r.Until ?? r.Week).FirstOrDefault())).Where(p => p.Row is not null).Take(6).ToList();
        if (last.Count == 0) return null;
        return ChatReply.Of(FrameMessages.T274Span(last.Select(p => (p.Name, p.Row!.Until ?? p.Row.Week, p.Row.Text)).ToList())) with { ByProgram = true, Sources = SourcesOf(last.Select(p => p.Row!.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(last.Count) };
    }

    private async Task<ChatReply?> AllOffAsync(string message, Match off, bool english, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var (span, today) = (off.Groups["d"].Value.Trim(), FrameClock().Date);
        var days = span.Length > 0 ? DayAsked.Read(english ? $"what do I have {(MaBareDay.IsMatch(span) ? "on " : string.Empty)}{span}?" : span + "有什么安排", today)?.Days : _dayBefore is var (asked, turn) && _turnNo - turn is >= 1 and <= 2 ? asked.Days : null;
        if (days is not { Count: > 0 }) return null;
        var those = days.Select(Iso).ToHashSet(StringComparer.Ordinal);
        var kind = off.Groups["k"].Value;
        var found = (await Schedule.ListRangeAsync(Iso(days.Min()), Iso(days.Max()), ct).ConfigureAwait(false))
            .Where(b => those.Contains(b.Date) && (!Regex.IsMatch(kind, "^会|meeting", Loose) || TitleMeet.IsMatch(b.Title)) && (!Regex.IsMatch(kind, "课|class|lecture", Loose) || TitleClass.IsMatch(b.Title)))
            .OrderBy(b => b.Date, StringComparer.Ordinal).ThenBy(b => b.Start, StringComparer.Ordinal).ToList();
        var what = days.Count == 1 ? FrameMessages.Day(days[0]) : $"{FrameMessages.Day(days.Min())} – {FrameMessages.Day(days.Max())}";
        _allOff = (what, _turnNo);
        _toDelete = (message, _turnNo);
        if (found.Count == 0) return FrameReply(FrameMessages.DeleteNone(what, false));
        var shown = found.Take(8).ToList();
        var lines = shown.Select(b => FrameMessages.DayLine(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, PlannerTools.Told(b))).ToList();
        var on = shown.Select(b => DateTime.Parse(b.Date, CultureInfo.InvariantCulture).Date).Distinct().Take(4).ToList();
        var reply = Listed(message, FrameMessages.DeleteFound(found.Count, shown.Count, what, false) + "\n" + string.Join("\n", shown.Select(b => "- " + FrameMessages.CardLabel(PlannerTools.Told(b), FrameMessages.When(DateTime.Parse(b.Date, CultureInfo.InvariantCulture), b.Start, b.End, string.IsNullOrEmpty(b.Start))))) + "\n" + FrameMessages.DeleteOnCalendar(), lines);
        return reply with { Actions = [.. on.Select(d => new ChatAction(on.Count == 1 ? FrameMessages.OpenThisDay() : FrameMessages.OpenDay(d), CalendarDayAction + Iso(d)))] };
    }

    private async Task<ChatReply?> BetweenThemAsync(string message, CancellationToken ct)
    {
        var (first, second) = _twoTold is var (a, b, turn) && _turnNo - turn <= 2 ? (a, b) : _manyListed is { Lines: [var c, var d] } many && _turnNo - many.Turn <= 2 ? (c, d) : (null, null);
        if (first is null || second is null) return null;
        var ahead = await AheadAsync(ct).ConfigureAwait(false);
        var pair = ahead.Where(x => x.Line == first || x.Line == second || new[] { first, second }.Any(l => l.Contains(PlannerTools.SplitPlace(x.Title).Title.Trim(), StringComparison.OrdinalIgnoreCase) && OnThatDay(l, x.Day))).DistinctBy(x => x.Line).ToList();
        // "wait thats too tight w the meeting?", behind a change that was only shown: counted from the hour it would have (12-27)
        if (pair.Count == 2 && _cardShown is { Task: false } shown9 && _turnNo - shown9.Turn <= 3 && pair.FindIndex(x => PlannerTools.SplitPlace(x.Title).Title.Trim().Equals(PlannerTools.SplitPlace(shown9.Title).Title.Trim(), StringComparison.OrdinalIgnoreCase)) is >= 0 and var at9
            && ImageEvents.DatesIn(shown9.Now, FrameClock().Date).Select(d => d.Date.Date).ToList() is [var newDay9, ..] && FxHours.Match(shown9.Now) is { Success: true } hours9 && FxClock(hours9.Groups["a"]) is { } from9 && FxClock(hours9.Groups["b"]) is { } until9)
        {
            pair[at9] = pair[at9] with { Day = newDay9, Line = FrameMessages.DayLine(newDay9, from9.ToString("HH:mm", CultureInfo.InvariantCulture), until9.ToString("HH:mm", CultureInfo.InvariantCulture), pair[at9].Title) };
            pair = [.. pair.OrderBy(x => x.Day.Date).ThenBy(x => FxClock(FxHours.Match(x.Line).Groups["a"]))];
        }

        if (pair is not [var early, var late]) return null;
        List<string> lines = [early.Line, late.Line];
        if (early.Day.Date == late.Day.Date && FxClock(FxHours.Match(early.Line).Groups["b"]) is { } end && FxClock(FxHours.Match(late.Line).Groups["a"]) is { } start) return Listed(message, FrameMessages.T233((int)(start.ToTimeSpan() - end.ToTimeSpan()).TotalMinutes, lines), lines);   // two hours of the day go round the clock when taken from each other
        return early.Day.Date == late.Day.Date ? null : Listed(message, FrameMessages.T274Apart((int)(late.Day.Date - early.Day.Date).TotalDays, lines), lines);
    }
}

public static partial class FrameMessages
{
    /// <summary>How long it is until a thing, in weeks.</summary>
    public static string T274Weeks(int days, string line)
    {
        var (w, r) = (days / 7, days % 7);
        if (days == 0) return T274Days(0, line);
        return PromptLanguage.A(w == 0 ? $"不到一个星期，还有 {days} 天：{line}。" : r == 0 ? $"还有 {w} 个星期整（{days} 天）：{line}。" : $"还有 {w} 个星期零 {r} 天（{days} 天）：{line}。",
            w == 0 ? $"Less than a week, {Days(days)} to go: {line}." : r == 0 ? $"Exactly {Weeks(w)} to go ({days} days): {line}." : $"{Weeks(w)} and {Days(r)} to go ({days} days): {line}.",
            w == 0 ? $"Kurang daripada seminggu, tinggal {days} hari: {line}." : r == 0 ? $"Tepat {w} minggu lagi ({days} hari): {line}." : $"{w} minggu dan {r} hari lagi ({days} hari): {line}.");
        static string Days(int n) => n == 1 ? "1 day" : n + " days";
        static string Weeks(int n) => n == 1 ? "1 week" : n + " weeks";
    }

    public static string T274Days(int days, string line) => days == 0 ? PromptLanguage.A($"就是今天：{line}。", $"It is today: {line}.", $"Hari ini: {line}.")
        : PromptLanguage.A($"还有 {days} 天：{line}。", $"{(days == 1 ? "1 day" : days + " days")} to go: {line}.", $"{days} hari lagi: {line}.");

    /// <summary>"is that before or after the dentist?"</summary>
    public static string T274Order(bool before) => before ? PromptLanguage.A("在它前面。", "Before it. ", "Sebelumnya. ") : PromptLanguage.A("在它后面。", "After it. ", "Selepasnya. ");

    public static string T274Apart(int days, IReadOnlyList<string> lines) => PromptLanguage.A($"相差 {days} 天：\n- {string.Join("\n- ", lines)}", $"{(days == 1 ? "1 day" : days + " days")} apart:\n- {string.Join("\n- ", lines)}", $"Jaraknya {days} hari:\n- {string.Join("\n- ", lines)}");

    public static string T274Before(DateTime day, IReadOnlyList<string> lines) => PromptLanguage.A($"{PlainDay(day)}之前要交的：\n- {string.Join("\n- ", lines)}", $"Due before {PlainDay(day)}:\n- {string.Join("\n- ", lines)}", $"Perlu dihantar sebelum {PlainDay(day)}:\n- {string.Join("\n- ", lines)}");

    public static string T274NoneBefore(DateTime day) => PromptLanguage.A($"{PlainDay(day)}之前没有要交的任务。", $"No task is due before {PlainDay(day)}.", $"Tiada tugas yang perlu dihantar sebelum {PlainDay(day)}.");

    /// <summary>Asked for the mark of a thing the course plan has no line for: what the mark of the course is made of comes first.</summary>
    public static string T274NoShare(string whole, string thing) => whole + "\n" + PromptLanguage.A($"里面没有单独写「{thing}」。它算在哪一项里，要问老师。", $"\"{thing}\" has no line of its own there. Ask your lecturer which part it counts under.", $"\"{LocalMalay.Named(thing)}\" tidak ditulis secara berasingan di situ. Tanya pensyarah anda bahagian mana yang merangkuminya.");

    /// <summary>What stands before a thing.</summary>
    public static string T274UpTo(int count, IReadOnlyList<string> lines, string end) => PromptLanguage.A($"在「{end}」之前有 {count} 条：", $"{(count == 1 ? "1 thing comes" : count + " things come")} before it ({end}):", $"Ada {count} perkara sebelum itu ({end}):") + string.Concat(lines.Select(l => "\n- " + l));

    public static string T274Free(string end) => PromptLanguage.A($"在它之前什么安排都没有：{end}。", $"Nothing stands before it: {end}.", $"Tiada apa-apa sebelumnya: {end}.");

    /// <summary>Asked to cancel what only the student can: a subscription, an order, a flight.</summary>
    public static string T275(string thing) => PromptLanguage.A($"「{thing}」不在日历和任务里，我也不能替你去取消，这一步要你自己来。", $"\"{thing}\" is not in your calendar or tasks, and I can't cancel it for you, so that is left to you.", $"\"{LocalMalay.Named(thing)}\" tiada dalam kalendar atau tugas anda, dan saya tidak boleh membatalkannya untuk anda; anda perlu melakukannya sendiri.");

    /// <summary>How many weeks until something that has no day anywhere.</summary>
    public static string T274Span(IReadOnlyList<(string Name, int Week, string Row)> plans) => plans is [var one]
        ? PromptLanguage.A($"课程计划写到第 {one.Week} 周为止：「{one.Row}」（{one.Name}）。", $"The course plan goes up to Week {one.Week}: \"{one.Row}\" ({one.Name}).", $"Pelan kursus berakhir pada Minggu {one.Week}: \"{one.Row}\" ({one.Name}).")
        : PromptLanguage.A("各门课的计划写到：", "The course plans go up to:", "Pelan kursus berakhir pada:") + string.Concat(plans.Select(p => PromptLanguage.A($"\n- {p.Name}：第 {p.Week} 周", $"\n- {p.Name}: Week {p.Week}", $"\n- {p.Name}: Minggu {p.Week}")));

    public static string T274NoDay(string thing) => PromptLanguage.A($"日历和任务里没有「{thing}」，所以算不出还有几周。告诉我是哪一天，我就能算。", $"\"{thing}\" is not in your calendar or tasks, so I can't count the weeks. Tell me the day and I can.", $"\"{LocalMalay.Named(thing)}\" tiada dalam kalendar atau tugas anda, jadi saya tidak dapat mengira bilangan minggunya. Beritahu saya tarikhnya.");

    /// <summary>The exams of one course: those with a day, and the weeks its plan gives.</summary>
    public static string T274Exams(IReadOnlyList<string> lines, IReadOnlyList<string> rows) =>
        (lines.Count == 0 ? string.Empty : PromptLanguage.A("日历里有：", "In your calendar:", "Dalam kalendar anda:") + string.Concat(lines.Select(l => "\n- " + l)) + "\n")
        + PromptLanguage.A("课程计划里写的：", "In the course plan:", "Dalam pelan kursus:") + string.Concat(rows.Select(r => "\n- " + r));

    /// <summary>Asked about exams or classes on some days, and none of what stands there is one.</summary>
    public static string T274None(bool exam) => exam ? PromptLanguage.A("日历里这几天没有考试。", "No exam or test is in your calendar then.", "Tiada ujian atau peperiksaan dalam kalendar anda pada masa itu.") : PromptLanguage.A("日历里那时没有课。", "No class is in your calendar then.", "Tiada kelas dalam kalendar anda pada masa itu.");

    /// <summary>A task whose card "mark it as done" still waits.</summary>
    public static string T274DoneWaits() => PromptLanguage.A("，标成完成还在等你确认", ", waiting for you to confirm that it is done", ", menunggu anda mengesahkan bahawa tugas ini sudah selesai");
}
