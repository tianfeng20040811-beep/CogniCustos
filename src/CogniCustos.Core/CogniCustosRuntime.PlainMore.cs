using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-26: plain sentences the program had no form for ("In which week does ABC221 cover SQL joins?", 「12月31日那一周有什么安排」): each is put into the one it knows.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        PmoWeekOfEn = new(@"^\W*(?:(?:in|during)\s+)?(?:which|what)\s+week\s+(?:does|do|will|is)\s+(?:the\s+(?:plan\s+(?:of|for)\s+)?)?(?<c>[A-Za-z]{2,4}\s?\d{2,4}|course|class|module|plan)\s+(?:cover|teach|do|have|go\s+over|deal\s+with)\s+(?<t>[^?]{2,60}?)\s*\??\s*$", Loose),
        PmoWeekTopicEn = new(@"^\W*(?:(?:in|during)\s+)?(?:which|what)\s+week\s+(?:is|are|was|were|has|covers?)\s+(?:the\s+)?(?<t>[^?]{2,60}?)(?:\s+(?:topic|part|chapter|lecture|unit)s?)?(?<in>\s+(?:in|of|on)\s+(?:the\s+)?(?:(?<c>[A-Za-z]{2,4}\s?\d{2,4})\s*)?(?:course\s+|class\s+)?(?:plan|outline|syllabus)|\s+(?:in|of)\s+(?<c>[A-Za-z]{2,4}\s?\d{2,4}))?\s*\??\s*$", Loose),
        PmoWholeWeekEn = new(@"\b(?:in|during|for)\s+(?:the\s+)?(?:whole\s+)?week\s+of\s+(?<d>[^?,]{3,30}?)\s*\??\s*$|\b(?:the|that)\s+week\s+(?:of|with)\s+(?<d>[^?,]{3,30}?)\s*\??\s*$", Loose),
        PmoWholeWeekZh = new(@"(?<d>(?:\d{4}年)?\d{1,2}月\d{1,2}[日号](?:\s*[（(]?(?:周|星期|礼拜)[一二三四五六日天][)）]?)?|(?<![\d月])\d{1,2}号)\s*(?:的)?(?:所在的?)?(?:那|这|同)?一?个?(?:周|星期|礼拜)(?![一二三四五六日天])", RegexOptions.CultureInvariant),
        PmoWeekAsks = new(@"\b(?:what|anything|something|busy|free|tasks?|due|do\s+i\s+have|is\s+there|how)\b|什么|啥|哪些|别的|安排|有没有|忙|空|吗|么|事|要交", Loose),
        PmoLateZh = new(@"^(?:那么?|请问)?[，,\s]*(?<t>(?!.*(?:说|讲|通知|答应|同意))[^，,。？?]{2,14}?)(?:能不能|可不可以|能|可以|会不会|可否|允许|让)?(?:晚|迟|拖)(?:一?点|几天|一?两天|些)?儿?再?(?:交|提交)(?:吗|么|不|吧|行吗|可以吗|行不行|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoLateWorkZh = new(@"^(?:那么?|请问|我)?[，,\s]*(?:能不能|可不可以|能|可以)(?:晚|迟|拖)(?:一?点|几天|一?两天|些)?儿?再?(?:交|提交)(?<t>[^，,。？?]{2,10}?)(?:吗|么|不|吧|行吗|可以吗|行不行|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoTestsEn = new(@"^\W*(?:(?:what|which)\s+)(?<k>tests?(?:\s+(?:and|or)\s+exams?)?|exams?(?:\s+(?:and|or)\s+tests?)?|quizzes)\s+(?:are|is)\s+(?:there\s+)?(?:in|for)\s+(?:the\s+)?(?:(?:course\s+)?plan\s+(?:of|for)\s+)?(?<c>[A-Za-z]{2,4}\s?\d{2,4})(?:\s+plan)?\s*\??\s*$", Loose),
        PmoOnDayAfterEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what(?:['’]?s|\s+is)\s+(?:there\s+|on\s+|left\s+)?|(?:is\s+there\s+)?(?:anything|something)\s+(?:else\s+)?)on\s+(?<d>(?:(?:this|next)\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\s+after\s+(?<x>(?:the\s+|my\s+)?[A-Za-z][^?]{2,40}?)\s*\??\s*$", Loose),
        // "whats the earliest one", right behind a list
        PmoOfTheseEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what|which)(?:['’]?s|\s+one(?:['’]?s|\s+is)?|\s+is|\s+comes)?\s+(?:the\s+)?(?<w>earliest|first|soonest|last|latest)(?:\s+(?:one|thing|entry|appointment|of\s+(?:these|those|them|all)))?\s*\??\s*$", Loose),
        PmoOfTheseZh = new(@"^\W*(?:那么?|其中|里面)?[，,\s]*(?<w>最早|第一|最先|最后|最晚)(?:的|一?个|一?件|一?条)*(?:是)?(?:哪一?[个件条场]|什么|啥|几号|哪天)(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "block wednesday 8pm to 10pm to finish the lab report"
        PmoBlockEn = new(@"^\W*(?:(?:ok(?:ay)?|so|then|pls|please|can\s+you|could\s+you)[,\s]+)*(?:block|reserve|keep|book)(?:\s+(?:out|off|me))?\s+(?<w>[^?]{3,50}?)\s+(?:to|for)\s+(?<x>(?!(?:\d|noon\b|midnight\b|mon|tue|wed|thu|fri|sat|sun))[A-Za-z][^?]{2,60}?)\s*[.!]*\s*$", Loose),
        // "What comes first next week?", 「下周最早的是什么」
        PmoFirstEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what|which(?:\s+(?:one|thing|entry))?)\s+(?:comes|is|starts)\s+(?:the\s+)?(?:very\s+)?(?:first|earliest)(?:\s+(?:thing|one|entry|appointment))?\s+(?:(?:in|on|for)\s+)?(?<d>[^?]{4,40}?)\s*\??\s*$|^\W*what(?:['’]?s|\s+is)\s+(?:my|the)\s+(?:very\s+)?(?:first|earliest)\s+(?:thing|one|entry|appointment)\s+(?:(?:in|on|for)\s+)?(?<d>[^?]{4,40}?)\s*\??\s*$", Loose),
        PmoLastEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what|which)(?:['’]?s|\s+is)\s+(?:the\s+|my\s+)?(?:very\s+)?(?:last|latest)\s+(?:thing|one|entry|appointment|event)\s+(?:(?:in|on|for|of)\s+)?(?<d>[^?]{4,40}?)\s*\??\s*$|^\W*(?:what|which(?:\s+(?:one|thing|entry))?)\s+comes\s+last\s+(?:(?:in|on|for)\s+)?(?<d>[^?]{4,40}?)\s*\??\s*$", Loose),
        PmoLastZh = new(@"^\W*(?:那么?)?(?<d>[^，,。？?]{1,16}?)(?:里|的)?(?:最晚|最后)(?:的|件|个|场|项)?(?:的)?(?:一?[个件场条项])?(?:事情?|安排|日程)?(?:是|有)?(?:什么|啥|哪个|哪件|哪一?[个件场])(?:事情?|安排)?(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoFirstZh = new(@"^\W*(?:那么?)?(?<d>[^，,。？?]{1,16}?)(?:里|的)?(?:最早|第一)(?:的|件|个|场|项)?(?:的)?(?:一?[个件场条项])?(?:事情?|安排|日程)?(?:是|有)?(?:什么|啥|哪个|哪件|哪一?[个件场])(?:事情?|安排)?(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "What is due before Fri 8 Jan?": the tasks, and no entries
        PmoBeforeEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:(?:what|which)\s+)?(?:tasks?|deadlines?|things?|what|anything)(?:\s+else)?\s+(?:(?:are|is|do\s+i\s+have)\s+)?(?:(?:still\s+)?(?:left\s+)?due|to\s+(?:hand\s+in|submit))\s+before\s+(?<d>[^?]{3,30}?)\s*\??\s*$|^\W*what(?:['’]?s|\s+is)\s+due\s+before\s+(?<d>[^?]{3,30}?)\s*\??\s*$", Loose),
        PmoBeforeZh = new(@"^\W*(?:在)?(?<d>[^，,。？?]{2,16}?)(?:以前|之前)(?:还)?(?:有)?(?:什么|啥|哪些)?(?:要交|截止|到期)的?(?:任务|东西|作业)?(?:有哪些|是什么|是啥|有什么)?(?:吗|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoAskedDue = new(@"\bdue\b|\bhand\s+in\b|\bdeadlines?\b|\bsubmit\b|要?交|截止|到期", Loose),
        PmoAfterEn = new(@"^\W*(?:what\s+|which\s+)?(?:tasks?|deadlines?|things?|what)\s+(?:are|is|do\s+i\s+have)\s+(?:(?:still\s+)?(?:left\s+)?due|to\s+(?:hand\s+in|do))\s+after\s+(?<d>[^?]{3,30}?)\s*\??\s*$|^\W*what(?:['’]?s|\s+is)\s+due\s+after\s+(?<d>[^?]{3,30}?)\s*\??\s*$", Loose),
        PmoAfterZh = new(@"^\W*(?<d>[^，,。？?]{2,16}?)(?:以后|之后|过后)(?:还)?(?:有)?(?:什么|啥|哪些)?(?:要交|截止|到期)的?(?:任务|东西|作业)?(?:有哪些|是什么|是啥|有什么)?(?:吗|呢)?[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>The sentence as the program knows it, or the same one.</summary>
    private static readonly Regex
        PmoWouldClashEn = new(@"^\W*(?:(?:and|so|but|ok(?:ay)?)[,\s]+)*(?:does|would|will|did)\s+(?:(?:moving|changing|pushing|putting|shifting|having|bringing)\s+(?<x>(?!it\b|that\b|this\b)[^,.?!]{3,60}?)\s+(?:forward\s+|back\s+)?(?:to|at|on)\s+(?<w>[^,.?!]{1,30}?)|(?<w>[^,.?!]{1,30}?)\s+for\s+(?<x>(?!it\b|that\b|this\b|me\b)[^,.?!]{3,60}?))\s+(?:clash|overlap|conflict|collide)(?:\s+with\s+[^?]+)?\W*$", Loose),
        PmoWouldClashZh = new(@"^\W*(?:那么?|如果|要是)?(?:把|将)(?<x>[^，,。？?]{2,20}?)(?:改|挪|移|推|调|换)(?:到|成|至)(?<w>[^，,。？?]{2,16}?)(?:的话)?[，,\s]*(?:会不会|是不是会|会)(?:和|跟|与)?[^，,。？?]{0,20}?(?:撞|冲突|重叠)[^，,。？?]{0,20}(?:吗|呢)?\W*$", RegexOptions.CultureInvariant);

    private static readonly Regex PmoStillMakeEn = new(@"^\W*(?:(?:and|so|but|ok(?:ay)?)[,\s]+)*(?<if>if\s+(?!it\b|that\b|this\b)[^,?]{3,60}?\s+(?:moves?|is\s+moved|shifts?|goes|starts)\s+(?:to|at)\s+[^,?]{1,30}?)\s*,?\s*(?:will|can|could|would|do|am)\s+i\s+(?:still\s+)?(?:make|get\s+to|go\s+to|attend|have\s+time\s+for|be\s+(?:on\s+time|in\s+time|free|able\s+to\s+(?:make|go))|able)\b[^?]*\??\W*$", Loose);

    private static readonly Regex
        PmoTaskZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|给我|再|另外|对了|好的?|嗯|那)[，,\s]*)*(?:(?:加|添加|新增|新建|增加|记|建|来|创建)(?:上|下|一下)?(?:一?个|一条|一项|个)?(?:新的?)?|新(?:的)?)?(?:任务|待办(?:事项)?)(?:加|添加|新增|记)?(?:一?个|一条|上|一下)?\s*(?:[，,]|\s)\s*(?<x>[^？?]{2,60})$|^\W*(?:(?:请|帮我|麻烦你?)[，,\s]*)*(?:待办|任务)(?:里|列表|清单)?(?:加上?|添加|记上?|写上)(?<x>[^，,？?个一]{2,40})$|^\W*(?:(?:请|帮我|麻烦你?)[，,\s]*)*把(?<x>[^，,？?]{2,40}?)(?:加|记|写|放)(?:到|进|入)(?:我的)?(?:任务|待办)(?:里|列表|清单)?(?:里)?\W*$", RegexOptions.CultureInvariant),
        PmoTaskEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|also|oh|hey)[,\s]+)*(?:(?:add|create|make|new|set\s+up|put\s+in)\s+(?:me\s+)?(?:a\s+|an\s+|another\s+|one\s+)?(?:new\s+)?(?:task|to[-\s]?do(?:\s+item)?)|(?:new\s+)?(?:task|to[-\s]?do))\s*(?:[,–—-]|\s-)\s*(?<x>[^?]{2,80})$|^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|also)[,\s]+)*(?:add|put|write|stick)\s+(?:to|on|in)\s+(?:my\s+|the\s+)?(?:to[-\s]?do|task)s?(?:\s+list)?\s*[,:]\s*(?<x>[^?]{2,80})$|^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|and|also)[,\s]+)*(?:add|put|write|stick)\s+(?<x>(?!(?:it|this|that|them|these|those|one|something|everything)\b)[^?]{3,60}?)\s+(?:on|to|in|into|onto)\s+(?:my\s+|the\s+)?(?:(?:to[-\s]?do|task)s?\s+list|to[-\s]?dos?|tasks|list)\W*$", Loose),
        PmoRemindWhenZh = new(@"^\W*(?:那么?|这个)?(?!怎么|如何|怎样|在哪|能不能|想改|想把)(?<x>[^，,。？?]{2,16}?)(?:会|是|要)?(?:在)?(?:提前多久|提前几分钟|提前多长时间|什么时候|几点|啥时候)(?:会|才)?(?:提醒|通知)(?:我)?\W*$|^\W*(?:你)?(?:会)?(?:提前多久|提前几分钟|什么时候|几点|啥时候)(?:会|才)?提醒我(?:去)?(?<y>[^，,。？?]{2,16}?)\W*$", RegexOptions.CultureInvariant),
        PmoLeadEn = new(@"^\W*(?:(?:and|or|but|so|then|maybe|what\s+about|how\s+about|can\s+(?:it|you)(?:\s+(?:be|do|make\s+it))?|could\s+(?:it|you)(?:\s+(?:be|do|make\s+it))?|make\s+(?:it|that)|remind\s+me)[,\s]+)*(?<t>(?:an?|half\s+an|one|two|three|five|ten|fifteen|twenty|thirty|\d{1,2})\s*(?:hours?|hrs?|minutes?|mins?|days?))\s+(?:before|earlier|ahead|in\s+advance|prior)(?:\s+(?:please|pls|instead|that))*\W*$", Loose),
        PmoLeadZh = new(@"^\W*(?:那|再|能不能|可以|可不可以|改成|想要?|要|就)*提前(?<t>(?:[一两二三四五六七八九十半\d]+)\s*个?(?:半)?(?:小时|钟头|分钟|天))(?:呢|吧|可以吗|行吗|行不行|好吗|提醒)?\W*$", RegexOptions.CultureInvariant),
        PmoGotItEn = new(@"^\W*(?:(?:oh|ah|wait|actually|hey|haha|ok(?:ay)?|sorry|never\s*mind)[,\s]+)*(?:(?:i(?:['’]?ve|\s+have)?\s+)?(?:already\s+|just\s+)?(?:bought|done|did|finished|returned|paid|sent|submitted|got|called|handled|sorted|completed)\s+(?:it|that|them|this)(?:\s+(?:already|now|today|yesterday|just\s+now))*|(?:it['’]?s\s+)?already\s+(?:bought|done|finished|returned|paid|sent|submitted|sorted))\W*$", Loose),
        PmoGotItZh = new(@"^\W*(?:哦|噢|啊|诶|对了|不好意思|等等|其实|我|刚才?|刚刚|今天|昨天|[，,\s])*(?:已经)?(?:买|做|还|交|寄|发|打|付|办|弄|写|搞定|完成)(?:好|完|过|掉)?(?:啦|了)(?:已经)?(?:哈|哦|呀)?\W*$", RegexOptions.CultureInvariant),
        PmoTasksListEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+do\s+i\s+have)|show(?:\s+me)?|list)\s+(?:(?:still|left|currently|there|everything|all)\s+)*(?:(?:on|in)\s+)?(?:my|the)\s+(?:(?:to[-\s]?do|task)s?\s+list|to[-\s]?dos?|tasks)(?:\s+(?:right\s+)?now)?\W*$", Loose),
        PmoTasksListZh = new(@"^\W*(?:那|我的?|现在|目前)*(?:任务|待办)(?:列表|清单)?(?:里面?|上面?|中)?(?:现在|目前)?(?:还)?(?:有|剩)(?:什么|哪些|啥|几(?:个|条|项))(?:任务|东西|事情?)?(?:没做)?(?:呢|啊|吗)?\W*$|^\W*(?:看看|列出|列一?下|显示)(?:我的|所有的?|全部)?(?:任务|待办)(?:列表|清单)?\W*$", RegexOptions.CultureInvariant),
        PmoDueRightEn = new(@"^\W*(?:(?:so|and|wait|ok(?:ay)?)[,\s]+)*(?:it['’]?s|it\s+is|that['’]?s)\s+due\s+(?:on\s+)?(?<d>today|tomorrow|(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s*,?\s*(?:right|correct|yes|yeah|no)?\W*$", Loose),
        PmoDueRightZh = new(@"^\W*(?:那|所以|等等|[，,\s])*(?:它|这个)?是(?<d>今天|明天|后天|(?:这|下)?周[一二三四五六日天])(?:要)?(?:交|截止)(?:的)?(?:对吧|对吗|是吧|吧|吗|对不对)\W*$", RegexOptions.CultureInvariant),
        PmoSameTimeEn = new(@"^\W*(?:(?:and|also|then|ok(?:ay)?|plus)[,\s]+)*(?:on\s+)?(?<d>[A-Za-z0-9 ]{3,24}?)\s*,?\s+(?:too|as\s+well|also)[,\s]+(?:at\s+)?(?:the\s+)?same\s+(?:time|hour|thing)\W*$", Loose),
        PmoLateDaysEn = new(@"\b(?<n>\d{1,2}|one|two|three|four|five|six|seven|a)\s+days?\s+(?:too\s+)?late\b|\blate\s+by\s+(?<n>\d{1,2}|one|two|three|four|five|six|seven|a)\s+days?\b", Loose),
        PmoLateDaysZh = new(@"(?:迟交|晚交|迟了?|晚了?)了?\s*(?<n>\d{1,2}|[一二两三四五六七八九十])\s*天", RegexOptions.CultureInvariant),
        PmoScoreEn = new(@"\b(?:got|get|gotten|have|had|scored?|been|be|worth|originally|with)\s+(?:an?\s+|about\s+)?(?<s>\d{2,3})\b(?!\s*(?:days?|%\s*(?:per|a|off)))|\b(?<s>\d{2,3})\s*(?:marks?|points?)\b", Loose),
        PmoScoreZh = new(@"(?<s>\d{2,3})\s*分", RegexOptions.CultureInvariant),
        PmoLateThingEn = new(@"\b(?:the|my|our|an?)\s+(?<x>(?:lab\s+|project\s+|final\s+)?(?:assignment|report|project|essay|homework|coursework)(?:\s+\d{1,2})?)\b", Loose),
        PmoLateThingZh = new(@"(?<x>(?:实验|项目|期末)?(?:作业|报告|项目|论文)[一二三四五\d]?)", RegexOptions.CultureInvariant),
        PmoSlashes = new(@"(?<![\d/])(?<a>\d{1,2})/(?<b>\d{1,2})\s*(?:-|–|—|to|until|till|through|and)\s*(?<c>\d{1,2})/(?<e>\d{1,2})(?![\d/])", Loose);

    /// <summary>「加个任务，买牛奶」 as 「加个任务：买牛奶」; null when it is none, or what stands behind the comma is only a day.</summary>
    private string? TaskBehindComma(string message, bool english)
    {
        if ((english ? PmoTaskEn : PmoTaskZh).Match(message) is not { Success: true } m) return null;
        var name = m.Groups["x"].Value.Trim().TrimEnd('。', '.', '！', '!');
        // 「那帮我加个任务，1月8号截止」 behind a talk of 「作业一」: that is its day, and no name
        if (Regex.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(name), " "), @"截止|之前|以前|前|要交|交|到期|\b(?:due|by|before|on|at|the|is|its|it['’]s|deadline|next|this)\b|\W", string.Empty, Loose).Length == 0) return null;
        if (AsksByForm(name) || TaskTitle(name, FrameClock().Date).Length < 2 || english && Regex.IsMatch(name, @"^(?:due|by|for|on|before|it|that|this)\b[^,]*$", Loose) && !name.Contains(' ')) return null;
        var plain = english ? "add a task: " + name : "加个任务：" + name;
        return plain == message.Trim() ? null : plain;
    }

    /// <summary>The days, the mark and the thing of a question for what is left of a mark, in any order, as the form the program works out.</summary>
    private static string? LateMark(string message, bool english)
    {
        // "the report is worth 20%, what if I hand it in two days late": that is its share, and no mark (12-26)
        if (Regex.IsMatch(message, english ? @"\b(?:worth|weighs?|weighting|weightage|counts?\s+(?:for|as))\b" : "占|权重|比重|比例", Loose)) return null;
        if (!Regex.IsMatch(message, english ? @"\b(?:how\s+much|how\s+many|what)\b" : "多少|几分", Loose) || (english ? PmoLateDaysEn : PmoLateDaysZh).Match(message) is not { Success: true } days
            || (english ? PmoScoreEn : PmoScoreZh).Matches(message) is not { Count: 1 } scores || !int.TryParse(scores[0].Groups["s"].Value, out var mark) || mark > 100) return null;
        var thing = (english ? PmoLateThingEn : PmoLateThingZh).Match(message) is { Success: true } said ? said.Groups["x"].Value : english ? "assignment" : "作业";
        return english ? $"With {mark} for the {thing} and {days.Groups["n"].Value} days late, how much is left?" : $"{thing}拿了{mark}分，晚交{days.Groups["n"].Value}天，最后能算多少分？";
    }

    /// <summary>"12/26 to 1/8" and "26/12 to 8/1": the reading in which both are days and the second comes after the first, from today on.</summary>
    private static string? SlashDays(Match m, DateTime today)
    {
        (int A, int B, int C, int E) n = (int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["c"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["e"].Value, CultureInfo.InvariantCulture));
        DateTime? On(int month, int day, DateTime from)
        {
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(from.Year, month)) return null;
            var at = new DateTime(from.Year, month, day);
            return at < from ? at.AddYears(1) : at;
        }

        foreach (var dayFirst in new[] { true, false })
            if ((dayFirst ? On(n.B, n.A, today) : On(n.A, n.B, today)) is { } first && (dayFirst ? On(n.E, n.C, first) : On(n.C, n.E, first)) is { } last && (last - first).Days is >= 1 and <= 60 && (first - today).Days <= 120)
                return $"from {first.ToString("d MMMM", CultureInfo.InvariantCulture)} to {last.ToString("d MMMM", CultureInfo.InvariantCulture)}";
        return null;
    }

    /// <summary>"i have 3 assignments due next week: essay on monday, slides on wednesday and the survey on friday", 「下周有三个作业：周一交作文，周三交幻灯片，周五交问卷」: each with its day written out.</summary>
    private string? DuesInARow(string message, bool english)
    {
        if (message.Length > 160 || (english ? PmoDuesEn : PmoDuesZh).Match(message) is not { Success: true } all) return null;
        var (today, told) = (FrameClock().Date, new List<string>());
        var next = Regex.IsMatch(all.Groups["w"].Value, "next|下", Loose);
        var items = Regex.Split(all.Groups["l"].Value, english ? @"\s*(?:,\s*and\s+|[,;.]|\s+and\s+)\s*" : "[，,；;、。]|(?<=[^，,])和(?=周|星期|礼拜)").Select(i => i.Trim()).Where(i => i.Length > 0).ToList();
        if (items.Count is < 2 or > 6) return null;
        foreach (var item in items)
        {
            if ((english ? PmoDueItemEn : PmoDueItemZh).Match(item) is not { Success: true } one || one.Groups["x"].Value.Trim() is not { Length: > 1 } x) return null;
            var on = one.Groups["d"].Value.Trim();
            var at = english ? Array.FindIndex(EnglishWeekdays, d => on.StartsWith(d, StringComparison.OrdinalIgnoreCase)) : "日一二三四五六".IndexOf(on[^1] == '天' ? '日' : on[^1]);
            if (at < 0) return null;
            var day = next || Regex.IsMatch(on, "^(?:next|下)", Loose) ? RelativeDates.InWeekOf(today.AddDays(7), (DayOfWeek)at) : RelativeDates.InWeekOf(today, (DayOfWeek)at) is var its && its < today ? its.AddDays(7) : its;
            told.Add(english ? $"{x} is due on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}" : $"{day.Month}月{day.Day}日交{x}");
        }

        return string.Join(english ? ", " : "，", told);
    }

    private static readonly string[] EnglishWeekdays = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    private static readonly Regex
        PmoDuesEn = new(@"^\W*(?:(?:so|ok(?:ay)?|hi|hey|also|and)[,\s]+)*(?:i\s+|we\s+)?(?:(?:also\s+)?(?:need|have|got|supposed)\s+to\s+|must\s+)?(?:hand\s+in|turn\s+in|submit)\s+(?<w>)(?<l>.+)$|^\W*(?:(?:so|ok(?:ay)?|hi|hey|help|ugh)[,\s]+)*(?:i(?:['’]?ve|\s+have)?\s+(?:got\s+)?|there\s+are\s+)(?:(?:\d|two|three|four|five|six|some|a\s+few|several|many)\s+)?(?:assignments?|tasks?|things|deadlines?|home\s?works?|hand-?ins?|submissions?|reports?)\s*(?:(?:are\s+)?due|to\s+(?:do|hand\s+in|submit|finish))?\s*(?<w>next\s+week|this\s+week)?\s*[:：,;–—-]\s*(?<l>.+)$", Loose),
        PmoDuesZh = new(@"^\W*(?:(?:那个|唉|救命|好的?)[，,\s]*)*(?:我)?(?<w>下个?(?:周|星期|礼拜)|(?:这|本)个?(?:周|星期|礼拜))?(?:我)?(?:一共|总共|还)?(?:有|要交|得交)(?:[两二三四五六2-6]|几|好几)(?:个|份|样|项|篇)(?:作业|任务|东西|事情?|截止|报告|课题)?(?:要交|要做|截止)?[：:，,]\s*(?<l>.+)$", RegexOptions.CultureInvariant),
        PmoDueItemEn = new(@"^(?:the\s+|my\s+|an?\s+)?(?<x>[^,]{2,40}?)\s+(?:(?:is\s+|are\s+)?due\s+)?(?:on\s+|by\s+)?(?<d>(?:next\s+|this\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?)\W*$", Loose),
        PmoDueItemZh = new(@"^(?:(?<d>(?:下|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天])(?:要|得|前)?(?:交|截止)(?<x>[^，,]{2,14}?)|(?<x>[^，,]{2,14}?)(?<d>(?:下|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天])(?:要|得|前)?(?:交|截止)?)\W*$", RegexOptions.CultureInvariant),
        PmoTalkFirstEn = new(@"^\W*(?:(?:hey|hi|ok(?:ay)?|so|ugh|omg|man|sorry|yo)[,\s]+)*(?:i['’]?m|i\s+am|i\s+feel|everything['’]?s)\s+(?:(?:so|kinda|kind\s+of|a\s+bit|a\s+little|really|very|super|totally|completely|feeling)\s+)*(?:lost|confused|stressed|tired|exhausted|busy|behind|overwhelmed|swamped|messed\s+up|all\s+over\s+the\s+place)(?:\s+with\s+[^,]{2,25}?)?(?:\s+(?:rn|right\s+now|lately|today|these\s+days|at\s+the\s+moment|now))?\s*[,.;!]+\s*", Loose),
        PmoTalkFirstZh = new(@"^\W*(?:唉|哎|救命|天哪|啊|诶)?[，,\s]*(?:这两天|最近|今天|这几天|这阵子|这周)?(?:我)?(?:的)?(?:脑子|脑袋|头|人|整个人|感觉|真的|日子|事情)?(?:都|都快)?(?:有点儿?|有些|好|很|太|真|超|特别)?(?:乱|晕|懵|忙|累|慌|烦|困|糊涂|忙晕|忙不过来|乱套|一团乱)(?:了|死了|啊|呀|哦|得很)*[，,。！!；;\s]+", RegexOptions.CultureInvariant),
        PmoRangZh = new(@"^\W*(?<x>[^，,。？?\s刚]{2,8}?)(?:那边|诊所|那里|前台)?(?:刚刚?|刚才|今天)?(?:打(?:了)?(?:个)?电话(?:来|过来|给我)?|来(?:了)?(?:个)?电话|发(?:了)?(?:条)?(?:短信|消息|微信)(?:来|给我|过来)?|通知我?)(?:了)?[，,\s]*(?:说|让我?|叫我?|问)?(?:要|想|得)?(?:把)?(?:时间)?改(?:到|成|在|约|为)?(?<w>[^，,。？?]{2,12}?)(?:了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PmoDoingEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then)[,\s]+)*what\s+(?:should|am)\s+i\s+(?:supposed\s+to\s+)?(?:be\s+)?(?:doing|do)\s+(?<d>this\s+(?:weekend|week)|next\s+week|today|tomorrow|(?:on\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day)\W*$", Loose),
        PmoSumUpEn = new(@"^\W*(?:(?:can|could)\s+you\s+|please\s+)*(?:summari[sz]e|sum\s+up|recap|give\s+me\s+(?:a\s+|an\s+)?(?:quick\s+|short\s+)?(?:summary|overview|rundown)\s+of|run\s+me\s+through)\s+(?:my\s+)?(?<d>week|day|today|tomorrow|(?:this|next)\s+week|weekend|(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:\s+(?:please|pls|for\s+me))?\W*$", Loose),
        PmoSumUpZh = new(@"^\W*(?:请|帮我|给我|麻烦|[，,\s])*(?:总结|概括|归纳|汇总|梳理)(?:一下|下)?(?:我)?(?<d>今天|明天|后天|(?:这|本|下)个?(?:周末?|星期|礼拜)|(?:这|本|下)?(?:周|星期|礼拜)[一二三四五六日天])(?:的)?(?:安排|日程|计划|行程|事情?)?(?:吧|呗)?\W*$", RegexOptions.CultureInvariant);

    private string PlainMoreSaid(string message, bool english)
    {
        if (DuesInARow(message, english) is { } dues) return dues;
        // "hey so im kinda lost with my schedule rn, what should i be doing this weekend", 「这两天脑子有点乱，我最近到底有哪些事」: how it is with the student is no part of what is asked
        if ((english ? PmoTalkFirstEn : PmoTalkFirstZh).Match(message) is { Success: true } talk && message[talk.Length..].Trim() is { Length: >= 5 } asked && (AsksByForm(asked) || Regex.IsMatch(asked, "哪些|什么|几|吗|怎么", Loose))) message = asked;
        // 「牙医刚打电话，说改九点半」: the one it is of says so
        if (!english && PmoRangZh.Match(message) is { Success: true } rang) return $"{rang.Groups["x"].Value}改到{rang.Groups["w"].Value}";
        if (english && PmoDoingEn.Match(message) is { Success: true } doing) return $"what do i have {doing.Groups["d"].Value}?";
        if ((english ? PmoSumUpEn : PmoSumUpZh).Match(message) is { Success: true } sumUp)
            return english ? $"what do i have {(Regex.IsMatch(sumUp.Groups["d"].Value, "^(?:week|weekend)$", Loose) ? "this " + sumUp.Groups["d"].Value : Regex.IsMatch(sumUp.Groups["d"].Value, "^day$", Loose) ? "today" : Regex.IsMatch(sumUp.Groups["d"].Value, "day$", Loose) && !Regex.IsMatch(sumUp.Groups["d"].Value, "^today$", Loose) ? "on " + sumUp.Groups["d"].Value : sumUp.Groups["d"].Value)}?" : $"{sumUp.Groups["d"].Value}有什么安排";
        // "oh i bought it already", 「买好了」 while its card waits: the card is not needed any more
        if ((english ? PmoGotItEn : PmoGotItZh).IsMatch(message) && Gate.Pending().SelectMany(p => p.Changes).ToList() is [{ } onlyCard] && onlyCard.Target == BuiltinTools.TargetTasksAdd && Field(onlyCard.Payload, "title") is { Length: > 1 } waits && _talkSoFar.TakeLast(2).Any(t => t.Answer.Contains(waits, StringComparison.OrdinalIgnoreCase))) return english ? "drop it" : "算了";
        if (message.Length is < 5 or > 110 || WorkNow.WantsText(message) || MeantWritesMail.IsMatch(message)) return message;   // 「帮我写封邮件跟老师说作业要晚点交」 wants the mail
        // 「还差啥没做」, "so whats left for me"
        if (!english && MeantToDoZh.IsMatch(message) && Regex.IsMatch(message, "没(?:做|完成|弄|交|搞定)") && !(_planTalk is { } plan && _turnNo - plan.Turn <= 1)) return "还有什么没做？";
        if ((english ? PmoFirstEn : PmoFirstZh).IsMatch(message)) return message;   // answered as it stands, below
        if (HourSheSaid(message, english) is { } hers) return hers;
        // 「群里说是3月5号」, "they said its 5 march", right after the week of a hand-in was told: whether that day is right (T350)
        if (_planTalk is { Asked: { Thing: { Length: > 1 } due } } plan1 && _turnNo - plan1.Turn <= 1 && (english ? PmoTheySayEn : PmoTheySayZh).Match(message) is { Success: true } they && SaysDay(they.Groups["d"].Value)) return english ? $"is the {due} due on {they.Groups["d"].Value.Trim()}?" : $"{due}是{they.Groups["d"].Value.Trim()}截止吗？";
        if ((english ? PmoWouldClashEn : PmoWouldClashZh).Match(message) is { Success: true } clash1 && (HourSaid.IsMatch(message) || SaysDay(clash1.Groups["w"].Value)))
            return english ? $"if {clash1.Groups["x"].Value.Trim()} moves to {clash1.Groups["w"].Value.Trim()}, does it clash with anything?" : $"{clash1.Groups["x"].Value.Trim()}要是改到{clash1.Groups["w"].Value.Trim()}会不会撞上别的";
        // "if the haircut moves to 5pm, will I still make lunch with Mia?"
        if (english && PmoStillMakeEn.Match(message) is { Success: true } still1 && HourSaid.IsMatch(message)) return $"{still1.Groups["if"].Value.Trim()}, does it clash with anything?";
        // "make a checklist for this week", 「把这周要做的事列成清单」: what the calendar and the tasks hold
        if ((english ? PmoWeekListEn : PmoWeekListZh).Match(message) is { Success: true } listOf) return english ? $"what do i have {(Regex.IsMatch(listOf.Groups["d"].Value, @"^\w+day$", Loose) && !Regex.IsMatch(listOf.Groups["d"].Value, "today", Loose) ? "on " : string.Empty)}{listOf.Groups["d"].Value}?" : listOf.Groups["d"].Value + "有什么安排";
        // 「加个任务，买牛奶」, "add a task, buy milk", "put buy milk on my list": the name stands behind the comma, as behind a colon
        if (TaskBehindComma(message, english) is { } named) return named;
        // 「我接下来有什么」, 「这周有什么要注意的」, 「下周我一共要开几个小时的会」, "book me a table for two tonight": in the words the rules read
        if (!english && PmoAheadZh.Match(message) is { Success: true } aheadOf) return (aheadOf.Groups["w"].Success ? aheadOf.Groups["w"].Value : "接下来") + "有什么安排";
        if (!english && PmoMeetHoursZh.Match(message) is { Success: true } hoursOf) return $"{hoursOf.Groups["w"].Value}{hoursOf.Groups["v"].Value}{hoursOf.Groups["k"].Value}一共要几个小时";
        if (english && PmoBookMe.Match(message) is { Success: true } bookMe) return "can you book me " + bookMe.Groups["x"].Value.Trim() + "?";
        // 「小组会什么时候提醒我」 as "when do I get reminded about the group meeting"; "and an hour before?" right behind that answer
        if (!english && PmoRemindWhenZh.Match(message) is { Success: true } minds) return "提醒我" + (minds.Groups["x"].Success ? minds.Groups["x"].Value : minds.Groups["y"].Value).Trim('，', ',', ' ');
        if (_talkSoFar.LastOrDefault() is { Answer: { Length: > 0 } toldLead } && Regex.IsMatch(toldLead, @"提醒你|\breminded\b", Loose) && (english ? PmoLeadEn : PmoLeadZh).Match(message) is { Success: true } lead) return english ? $"remind me {lead.Groups["t"].Value.Trim()} before" : $"提前{lead.Groups["t"].Value.Trim().Replace("个小时", "小时", StringComparison.Ordinal).Replace("个钟头", "小时", StringComparison.Ordinal)}提醒我";
        // 「任务里还有什么」, "what's on my to do list"
        if ((english ? PmoTasksListEn : PmoTasksListZh).IsMatch(message)) return english ? "what do i still have to do?" : "还有什么没做？";
        // "and wednesday too same time"
        if (english && PmoSameTimeEn.Match(message) is { Success: true } sameTime && SaysDay(sameTime.Groups["d"].Value)) return "the same on " + sameTime.Groups["d"].Value.Trim();
        // "the assignment is 2 days late, i would have got 80, what do i get", 「作业晚交两天，本来能拿80分，最后算多少」
        if (LateMark(message, english) is { } lateMark) return lateMark;
        // "make a study plan from 12/28 to 3/1": both ends written out
        if (english && PmoSlashes.Match(message) is { Success: true } ends && Regex.IsMatch(message, @"\b(?:plan|stud(?:y|ying)|revis\w*)\b", Loose) && SlashDays(ends, FrameClock().Date) is { } written) return Regex.Replace(message.Remove(ends.Index, ends.Length).Insert(ends.Index, written), @"\bfrom\s+from\b", "from", Loose);
        // "its due tomorrow right" as the first words of a talk: nothing was named, so what is due then
        if (_talkSoFar.Count == 0 && (english ? PmoDueRightEn : PmoDueRightZh).Match(message) is { Success: true } dueThen) return english ? $"what is due {dueThen.Groups["d"].Value.Trim()}?" : $"{dueThen.Groups["d"].Value.Trim()}有什么要交的";
        // "undo the change to the group meeting"
        if ((english ? PmoUndoEn : PmoUndoZh).IsMatch(message)) return english ? "undo that" : "撤销刚才的改动";
        if (!english && PmoPlanWeekZh.IsMatch(message)) return "给我排个学习计划";
        // right after a plan was drafted: "ok and one for the final too", 「期末也排进去」, "when does the first one start"
        if (_turnNo - _planMadeAt is >= 1 and <= 3 && PendingStudyPlan() is not null)
        {
            if ((english ? PmoPlanTooEn : PmoPlanTooZh).Match(message) is { Success: true } too && StudyPlanner.KindOf(too.Groups["x"].Value) == PlanKind.Exam) return english ? $"make a study plan for {too.Groups["x"].Value.Trim()}" : $"给{too.Groups["x"].Value.Trim()}排个学习计划";
            if (PmoFirstBlock.IsMatch(message)) return english ? "when is the first block?" : "第一段是哪天";
        }

        if (english)
        {
            if (PmoBlockEn.Match(message) is { Success: true } block && SaysWhen(block.Groups["w"].Value) && ContentOf(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(block.Groups["w"].Value, FrameClock().Date))).Length == 0)
                return Regex.Match(block.Groups["w"].Value.Trim(), @"^(?<n>(?:\d+(?:\.\d+)?|an?|one|two|three|four|five|half\s+an)\s*(?:hours?|hrs?|h|min(?:ute)?s?)(?:\s+and\s+a\s+half)?)\s+(?<r>\S.*)$", Loose) is { Success: true } sized ? $"add {block.Groups["x"].Value.Trim()} {sized.Groups["r"].Value.Trim()} for {sized.Groups["n"].Value.Trim()}" : $"add {block.Groups["x"].Value.Trim()} {block.Groups["w"].Value.Trim()}";
            if (PmoWeekOfEn.Match(message) is { Success: true } of) return $"which week is {of.Groups["t"].Value.Trim()}{(CodeOf(of.Groups["c"].Value).Length > 0 ? " in " + of.Groups["c"].Value : string.Empty)}?";
            if (PmoTestsEn.Match(message) is { Success: true } tests) return $"what {tests.Groups["k"].Value.ToLowerInvariant()} does {tests.Groups["c"].Value} have?";
            if (PmoOnDayAfterEn.Match(message) is { Success: true } later) return $"am i free on {later.Groups["d"].Value} after {later.Groups["x"].Value}?";
            if (PmoWeekTopicEn.Match(message) is { Success: true } topic && (topic.Groups["in"].Success || Regex.IsMatch(message, @"\b(?:topic|part|chapter|lecture|unit)s?\b", Loose)) && topic.Groups["t"].Value.Trim() is { Length: > 1 } what && !Regex.IsMatch(what, "^(?:it|that|this|now|we)$", Loose))
                return $"which week is {what}{(topic.Groups["c"].Success ? " in " + topic.Groups["c"].Value : string.Empty)}?";
        }
        else if (PmoLateWorkZh.Match(message) is { Success: true } late1 && PlanTable.KindIn(late1.Groups["t"].Value) is { } work1) return $"{work1}晚交怎么扣分";
        else if (PmoLateZh.Match(message) is { Success: true } late && PlanTable.KindIn(late.Groups["t"].Value) is { } work) return CodeIn(message) is { Length: > 0 } code ? $"{code} 的{work}晚交怎么扣分" : $"{work}晚交怎么扣分";

        // the whole week a day lies in: from its Monday to its Sunday
        if (PmoWeekAsks.IsMatch(message) && !ChangeAsked.IsMatch(message) && (english ? PmoWholeWeekEn : PmoWholeWeekZh).Match(message) is { Success: true } week)
        {
            var today = FrameClock().Date;
            if (ImageEvents.DatesIn(RelativeDates.SpelledOut(week.Groups["d"].Value, today), today).Select(d => d.Date.Date).Distinct().ToList() is [var day])
            {
                var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
                var from = monday < today && day >= today ? today : monday;
                return english ? $"what is on from {DayText(from, true)} to {DayText(monday.AddDays(6), true)}?" : $"{DayText(from, false)}到{DayText(monday.AddDays(6), false)}有什么安排？";
            }
        }

        return message;
    }

    private static readonly Regex
        PmoTheySayEn = new(@"^\W*(?:(?:but|well|hm+|and|so)[,\s]+)*(?:they|(?:the\s+|my\s+)?(?:group(?:\s+chat)?|friends?|classmates?|others?|class\s+rep|tutor|lecturer|someone|somebody|everyone)|he|she)\s+(?:all\s+)?(?:say|says|said|told\s+me|thinks?)\s+(?:that\s+)?(?:it['’]?s\s+|its\s+|it\s+is\s+)?(?:due\s+)?(?:on\s+)?(?<d>[^?,]{4,24}?)\W*$", Loose),
        PmoTheySayZh = new(@"^\W*(?:可是|但是|但|不过|那)?(?:群里|群组里?|他们|她们|同学们?|组员们?|室友|朋友|有人|别人|班长|助教|老师|学长|学姐)(?:都)?(?:说|讲|告诉我)(?:的)?(?:是|在|要)?(?<d>[^，,。？?]{3,12}?)(?:交|截止)?(?:啊|呢|诶|哎)?[。.！!\s]*$", RegexOptions.CultureInvariant),
        PmoUndoEn = new(@"^\W*(?:please\s+|can\s+you\s+)?(?:undo|take\s+back|reverse|revert)\s+(?:the|my|that|this)?\s*(?:last|latest|recent)?\s*(?:change|move|edit|update)s?\s+(?:to|of|for|on|in|with)\s+[^?]{3,40}\??\s*$", Loose),
        PmoUndoZh = new(@"^\W*(?:请|帮我|麻烦)*(?:撤销|撤回|取消)(?:刚才|刚刚|上次|上一?次|那次)?(?:对|给|把)?[^，,。？?]{1,16}?(?:的)(?:那次)?(?:改动|修改|更改|变动)[。.！!\s]*$", RegexOptions.CultureInvariant),
        PmoHowDeleteEn = new(@"^\W*(?:(?:and|so|but|ok(?:ay)?)[,\s]+)*how\s+(?:do|can|could|should|would)\s+(?:i|we)\s+(?:delete|remove|take\s+out|get\s+rid\s+of|cancel)\s+(?:the\s+|my\s+|that\s+)?(?<x>[^?]{3,40}?)(?:\s+(?:from|in|off)\s+(?:the|my)\s+(?:calendar|schedule|tasks?))?\s*\??\s*$", Loose),
        PmoHowDeleteZh = new(@"^\W*(?:那|请问)?(?:我)?(?:要|想|该)?(?:怎么|怎样|如何)(?:才能)?(?:删(?:除|掉|了)?|去掉|取消)(?:日历里的?|日程里的?|那个|这个)?(?<x>[^，,。？?]{2,16}?)(?:呢|啊|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoPlanWeekZh = new(@"^\W*(?:那|我)*(?:这周|本周|这个星期|这一周|这星期|接下来一周|未来一周)(?:的)?(?:我)?(?:该|要|应该)?(?:怎么|如何|怎样)(?:安排|计划|规划)(?:一下)?(?:学习|复习|温习|功课)(?:比较好|好|呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PmoPlanTooEn = new(@"^\W*(?:(?:and|ok(?:ay)?|also|then|plus)[,\s]+)*(?:make\s+|do\s+|add\s+)?(?:one|a\s+plan|it|the\s+same)?\s*(?:for\s+)?(?:the\s+|my\s+)?(?<x>[^?,]{3,40}?)(?:\s+(?:too|as\s+well|also)|\s+(?:in|to)\s+(?:it|the\s+plan)(?:\s+(?:too|as\s+well))?)\W*$", Loose),
        PmoPlanTooZh = new(@"^\W*(?:那|再|还有|把)*(?<x>[^，,。？?]{2,14}?)(?:也|一起|一并)+(?:帮我)?(?:排|加|放|算)(?:进去|上|进来|进计划(?:里)?|一下)?(?:吧|啊|呗)?[。.！!\s]*$", RegexOptions.CultureInvariant),
        PmoFirstBlock = new(@"^\W*(?:(?:and|so)\s+)*(?:when|what\s+(?:day|time))\s+(?:is|does|do|will)\s+(?:the\s+)?first\s+(?:one|block|session|slot|part)(?:\s+(?:start|begin|be))?\s*\??\s*$|^\W*(?:那)?第一(?:个|段|次|场|节)(?:是)?(?:什么时候|几点|哪一?天|几号|周几)(?:开始)?(?:呢|啊)?[？?。\s]*$", Loose),
        PmoFreeEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hey|hi)[,\s]+)*(?:is\s+(?:this|it|the|your)(?:\s+(?:app|program(?:me)?|software|tool|assistant|thing))?\s+(?:really\s+|completely\s+|all\s+|totally\s+)?free(?:\s+(?:of\s+charge|to\s+use))?|(?:do|will)\s+i\s+(?:have|need)\s+to\s+pay(?:\s+(?:for\s+(?:this|it|the\s+(?:app|program)|anything)|anything|money))?|(?:how\s+much\s+)?does\s+(?:this|it|the)(?:\s+(?:app|program(?:me)?|software))?\s+cost(?:\s+(?:anything|money|me))?)\s*\??\s*$", Loose),
        PmoFreeZh = new(@"^\W*(?:请问|那|所以)?(?:使用|用)?(?:这个|这|它|你)?(?:软件|程序|app|应用|东西|系统|助手)?(?:使用|用起来)?(?:是|是不是)?(?:(?:要不要|用不用|需不需要|要|需要|得|会|用)(?:花|付|交|收)?(?:钱|费)|收费|收不收费|收钱|免费|付费|多少钱)(?:的)?(?:用)?(?:吗|嘛|么|呢|啊)?[？?。\s]*$", Loose),
        PmoNamesApp = new(@"\b(?:app|program(?:me)?|software|tool|assistant)\b|软件|程序|应用|系统|助手", Loose),
        PmoPageEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hey)[,\s]+)*(?:where(?:['’]?s|\s+is|\s+do\s+i\s+(?:find|see|open))|how\s+(?:do|can)\s+i\s+(?:open|get\s+to|go\s+to|find))\s+(?:the\s+|my\s+)?(?<p>today|calendar|tasks?|to[-\s]confirm|confirm(?:ation)?|study|knowledge(?:\s+base)?|library|help|settings?)(?:\s+(?:page|tab|list|section|screen))\s*\??\s*$|^\W*(?:(?:but|and|so|sorry|hey)[,\s]+)*i\s+(?:can['’]?t|cannot|don['’]?t|do\s+not)\s+(?:find|see|know\s+where)\s+(?:the\s+|my\s+)?(?<p>today|calendar|tasks?|to[-\s]confirm|study|knowledge(?:\s+base)?|library|help|settings?)(?:\s+(?:page|tab|list|section|screen))?(?:\s+is)?\W*$", Loose),
        PmoPageZh = new(@"^\W*(?:请问|那)?(?:「)?(?<p>今天|日历|日程|任务|待办|待确认|学习|知识库|资料库|帮助|设置)(?:」)?(?:那?一?页面?|列表)(?:在哪(?:里|儿)?|在什么地方|怎么(?:打开|进|去|找)|从哪(?:里)?(?:打开|进))(?:呢|啊)?[？?。\s]*$|^(?:我|那|但是?|可是|[，,\s])*(?:找不到|没找到|看不到|没看到|不知道)(?:「)?(?<p>今天|日历|日程|任务|待办|待确认|学习|知识库|资料库|帮助|设置)(?:」)?(?:那?一?页面?|列表)?(?:在哪(?:里|儿)?|在什么地方)?(?:啊|呀|了)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        PmoFilesEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hey)[,\s]+)*(?:(?:do\s+i\s+(?:already\s+)?have|are\s+there|is\s+there|have\s+i\s+got)\s+(?:any\s+|a\s+|some\s+)?(?:lecture\s+|course\s+|class\s+)?(?:slides?|notes|files?|materials?|past\s+papers?|textbooks?|handouts?|documents?|pdfs?)\s+(?:in|on)\s+(?:my|the|here)\s*(?:files|library|materials?|knowledge(?:\s+base)?|app)?|where\s+(?:are|do\s+i\s+(?:find|see|have)|can\s+i\s+(?:find|see))\s+(?:all\s+)?my\s+(?:files|materials|documents|pdfs|slides)|(?:what|which)\s+(?:files?|materials?|documents?|pdfs?|slides|notes)\s+(?:do\s+i\s+have|are\s+(?:there\s+)?in\s+(?:my|the)\s+(?:library|knowledge(?:\s+base)?|files)|have\s+i\s+(?:added|imported|uploaded))(?:\s+(?:here|in\s+(?:here|(?:my|the)\s+(?:library|knowledge(?:\s+base)?))))?)\s*\??\s*$", Loose),
        PmoFilesZh = new(@"^\W*(?:请问|那)?(?:我的?)?(?:资料|资料库|知识库|文件|文件夹)(?:里|里面|中)?(?:现在)?(?:都)?(?:有没有|有)(?:什么|哪些|几份|多少)?(?:课件|讲义|笔记|资料|文件|往年题|真题|课本|教材)?(?:吗|呢|啊)?[？?。\s]*$|^\W*(?:我)(?:现在)?(?:都)?(?:有|导入了|加了|放了|存了)(?:哪些|什么|几份|多少)(?:课件|讲义|资料|文件|教材)(?:了)?(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        PmoSheSaysZh = new(@"^\W*(?:那|哦|噢|好的?)?[，,\s]*(?:她|他|她们|他们|对方|老师|教授|老板|同学|朋友|妈妈?|爸爸?|奶奶|爷爷)(?:刚刚?|又)?(?:说|讲|要|想要?)(?:要|改|是|定|约|得)?(?:到|在)?(?<h>(?:上午|早上|中午|下午|傍晚|晚上)?\s*(?:\d{1,2}|十[一二]?|[一二两三四五六七八九])\s*点(?:半|一刻|三刻|钟)?)(?:吧|了|啊|呢|才行|比较好)*[。.！!\s]*$", RegexOptions.CultureInvariant),
        PmoSheSaysEn = new(@"^\W*(?:(?:oh|ok(?:ay)?|but|and|wait)[,\s]+)*(?:she|he|they|the\s+(?:lecturer|teacher|boss)|my\s+(?:mum|mom|dad|friend|boss|groupmate))\s+(?:says?|said|wants?|prefers?)\s+(?:it['’]?s\s+|its\s+)?(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)(?:\s+(?:instead|is\s+better|pls|please))*\s*[.!]*\s*$", Loose);

    /// <summary>「她说三点」 right after a card was put down is its hour; the words 「说三点」 alone would be "says three things". Null when no card was just put down.</summary>
    private string? HourSheSaid(string message, bool english) =>
        message.Length <= 40 && _lastMade is { Turn: var made } && _turnNo - made <= 2 && LastPut() is not null && (english ? PmoSheSaysEn : PmoSheSaysZh).Match(message) is { Success: true } m ? english ? $"make it {m.Groups["h"].Value.Trim()}" : $"改到{m.Groups["h"].Value.Trim()}" : null;

    private static readonly Regex
        PmoWorkOnText = new(@"^\W*(?:(?:请|帮我|麻烦你?|给我)[，,\s]*)*(?:总结|概括|归纳|翻译|改写|改改|修改|润色|缩写|精简|校对)(?:一下|下)?[^：:，,。]{0,12}[：:]\s*\S.{7}|^\W*(?:(?:please|pls|can\s+you|could\s+you)[,\s]+)*(?:summari[sz]e|translate|shorten|rewrite|fix|correct|proofread|paraphrase|polish|simplify)\b[^:]{0,40}:\s*\S.{7}", Loose | RegexOptions.Singleline),
        PmoAheadZh = new(@"^\W*(?:那么?|我|[，,\s])*(?<w>接下来|之后|后面|这周|本周|下周|这几天|最近|今天|明天|周末)?(?:我)?(?:还)?(?:有)(?:什么|啥|没有什么|没有)(?:事情?|东西)?(?:是)?(?:我)?(?:要|需要|得|该|应该)?(?:注意|留意|当心|小心|操心|记住|记得)的?(?:事情?|地方)?(?:吗|呢|啊)?\W*$|^\W*(?:那么?|[，,\s])*我?(?<w>接下来|之后|这几天)我?(?:还)?(?:有)(?:什么|啥)(?:事情?|东西)?(?:呢|啊)?\W*$", RegexOptions.CultureInvariant),
        PmoMeetHoursZh = new(@"^\W*(?:那|我)*(?<w>今天|明天|后天|这周|本周|下周|(?:这|下|本)个?(?:星期|礼拜)|周[一二三四五六日天])我?(?:一共|总共)?(?:要|得)?(?<v>开|上)(?:多少|几)(?:个)?(?:小时|钟头)的?(?<k>会|课)(?:呢|啊)?\W*$", RegexOptions.CultureInvariant),
        PmoBookMe = new(@"^\W*(?:(?:please|pls|ok(?:ay)?|hey|and)[,\s]+)*(?:book|order|reserve|buy|get)\s+(?:me|us)\s+(?<x>(?:an?|some|the|two|three|\d+)\s+(?:[\w-]+\s+){0,3}(?:rooms?|tables?|seats?|tickets?|hotels?|flights?|courts?|taxi|cab|grab|food|pizzas?|coffee|venue|hall)\b[^?\n]{0,40})$", Loose),
        PmoClearAll = new(@"^\W*(?:那|请问|[，,\s])*(?:能不能|能|可以|可不可以|有没有办法|怎么)?(?:一次性?|一键|一下子|全部|批量)(?:把)?(?:删掉?|删除|清空|清掉)(?:所有|全部|整个)?的?(?<k>日历|日程|任务|待办|安排)?(?:吗|么)?\W*$|^\W*(?:can|could|is\s+there\s+(?:a\s+way|any\s+way))\s+(?:i|we|you|to)?\s*(?:delete|remove|clear|wipe)\s+(?:all|everything)(?:\s+(?:my\s+|the\s+|of\s+my\s+)?(?<k>calendar|entries|events|tasks?))?(?:\s+(?:at\s+once|in\s+one\s+(?:go|click)))?\W*$", Loose),
        PmoClearEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|just|now|and)[,\s]+)*(?:(?:clear|empty|wipe|reset)\s+(?:out\s+)?(?:all\s+)?(?:of\s+)?(?:my\s+|the\s+)?(?:whole\s+|entire\s+)?(?<k>calendar|schedule|tasks?(?:\s+list)?|to[-\s]?do(?:\s+list)?|everything)|(?:delete|remove|erase|get\s+rid\s+of)\s+(?:everything|all(?:\s+of)?)(?:\s+(?:my\s+|the\s+|these\s+)?(?<k>events?|entries|tasks?|appointments?|schedule|calendar(?:\s+entries)?|to[-\s]?dos?))?(?:\s+(?:in|on|from)\s+(?:my\s+|the\s+)?(?<k>calendar|task\s+list|to[-\s]?do\s+list|schedule))?)(?:\s+(?:please|pls|now))*\W*$", Loose),
        PmoClearZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|给我|可以|能不能|把)[，,\s]*)*(?:(?:清空|清掉|清理|重置)(?:一下)?(?:我的?|整个|所有|全部)*的?(?<k>日历|日程|任务|待办)(?:表|列表|清单)?(?:里的?(?:东西|日程|安排))?|(?:我的?|所有的?|全部的?)*(?<k>日历|日程|任务|待办|安排)(?:里的?)?(?:东西|事情?|安排|日程)?(?:都|全部?|通通|统统)+(?:给我)?(?:删|清)(?:掉|了|空|除)*|(?:删掉|删除|清除|删)(?:我的?)?(?:所有|全部)的?(?<k>日历|日程|任务|待办|安排))(?:吧|了)?\W*$", RegexOptions.CultureInvariant),
        PmoTimerEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|hey)[,\s]+)*(?:(?:set|start|put\s+on|give\s+me|run|do)\s+(?:me\s+)?(?:an?\s+|the\s+)?(?:[\w-]+\s+){0,2}(?:timer|countdown|stopwatch|pomodoro)|(?:timer|countdown|stopwatch|pomodoro)\b)[^?\n]{0,40}\W*$|^\W*(?:do\s+you|can\s+you|is\s+there)\s+(?:have\s+|do\s+|set\s+)?(?:an?\s+)?(?:timer|countdown|stopwatch|pomodoro)s?\W*$", Loose),
        PmoTimerZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|给我|可以|能不能|你)[，,\s]*)*(?:定|设|开|来|弄|搞|有)?(?:没有)?(?:一?个)?(?:\d{1,3}\s*(?:分钟|个?小时)|[一二两三四五六七八九十半]{1,3}\s*(?:分钟|个?小时)|一刻钟)?的?(?:倒计时|计时器?|定时器|番茄钟)(?:\s*(?:\d{1,3}|[一二两三四五六七八九十半]{1,3})\s*(?:分钟|个?小时))?(?:吗|吧|呢)?\W*$|^\W*(?:(?:请|帮我|给我)[，,\s]*)*(?:定|设|开|来)(?:一?个)?(?:\d{1,3}|[一二两三四五六七八九十半]{1,3})\s*(?:分钟|个?小时)(?:后|以后|之后)?的闹钟\W*$", RegexOptions.CultureInvariant),
        PmoNewTalkEn = new(@"^\W*(?:(?:please|pls|can\s+(?:you|we|i)|could\s+you|how\s+do\s+i|let['’]?s|ok(?:ay)?|i\s+want\s+to)[,\s]+)*(?:start|open|begin|make|create|have)\s+(?:a\s+)?(?:new|another|fresh)\s+(?:chat|conversation|session)\W*$|^\W*new\s+(?:chat|conversation)\W*$", Loose),
        PmoNewTalkZh = new(@"^\W*(?:(?:请|帮我|我想|怎么|可以|能不能|给我)[，,\s]*)*(?:新开|重新开|另开|新建|再开|开|另起)(?:始)?(?:一?个|一段)?(?:新的?)?(?:对话|聊天|会话)(?:吧|吗)?\W*$", RegexOptions.CultureInvariant),
        // "is 2 january a holiday", 「1月2号放假吗」
        PmoIsHoliday = new(@"^\W*(?:(?:and|so|btw|ok(?:ay)?)[,\s]+)*(?:is|isn['’]?t)\s+(?<d>[^?]{2,24}?)\s+(?:a\s+|an\s+)?(?:public\s+|bank\s+)?holiday\W*$|^\W*(?:那|请问|顺便|[，,\s])*(?<d>[^，,。？?]{2,12}?)(?:是不是|是|算不算|算)?(?:公共)?(?:假期|假日|节日|放假|放不放假)(?:吗|么)?\W*$", Loose),
        PmoHolidayEn = new(@"^\W*(?:(?:and|so|hey|ok(?:ay)?|btw)[,\s]+)*(?:when(?:['’]?s|\s+is)|what\s+(?:day|date)\s+is|which\s+day\s+is|how\s+(?:many\s+days|long)(?:\s+is\s+it)?(?:\s+left)?\s+(?:until|till|to|before))\s+(?:the\s+)?(?<h>[A-Za-z'’ -]{3,40}?)(?:\s+(?:this|next)\s+year)?\W*$", Loose),
        PmoHolidayZh = new(@"^\W*(?:请问|那|今年的?|明年的?|[，,\s])*(?<h>[^，,。？?\s]{2,8}?)(?:是|在)?(?:今年|明年)?的?(?:哪(?:一)?天|几月几[号日]|几[号日]|什么时候|啥时候|星期几|周几)(?:呢|啊|呀)?\W*$|^\W*(?:那|[，,\s])*(?:(?:距离|离|到)(?<h>[^，,。？?\s]{2,8}?)|(?<h>[^，,。？?\s]{2,8}?))还(?:有|剩)?(?:多少|几)天(?:呢|啊|呀)?\W*$", RegexOptions.CultureInvariant),
        PmoOpenEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|now|just)[,\s]+)*(?:open|go\s+to|take\s+me\s+to|bring\s+up|switch\s+to)\s+(?:up\s+)?(?:the\s+|my\s+|your\s+)?(?<p>calendar|tasks?|to[-\s]confirm|study|knowledge(?:\s+base)?|library|help|settings?)(?:\s+(?:page|tab|list|section|screen|menu))?(?:\s+(?:please|pls))?\W*$", Loose),
        PmoOpenZh = new(@"^\W*(?:(?:请|帮我|麻烦你?|给我|可以|能不能)[，,\s]*)*(?:打开|去|进|进入|跳到|切到|切换到|转到)(?:一下)?(?:「)?(?<p>日历|日程|任务|待办|待确认|学习|知识库|资料库|帮助|设置)(?:」)?(?:那?一?页面?|列表|界面|菜单)?(?:吧|一下)?\W*$", RegexOptions.CultureInvariant),
        // the program itself is asked about: "can I use my phone in the exam" and 「期末能带手机吗」 are of the phone
        PmoDeviceEn = new(@"^(?!.*\b(?:calendar|events?|entries|export\w*|ics|sync\w*|remind\w*|notif\w*|ping|pictures?|photos?|class(?:es)?|timetable|schedule|files?|mails?|tasks?|recording|exam|test)\b)\W*(?:(?:and|so|ok|but|hey|btw|also)[,\s]+)*(?:can|could|does|do|will|is|are|how\s+(?:can|do))\b[^.?!]{0,40}\b(?:use|run|open|works?|install|download|available|access|(?:get|have)\s+(?:it|this|cognicustos|(?:the|this)\s+(?:app|program)))\b[^.?!]{0,24}\b(?:on|for|onto|to)\s+(?:my\s+|his\s+|her\s+|their\s+|our\s+|an?\s+|the\s+|any\s+|other\s+|another\s+|old\s+|this\s+)*(?<d>phones?|iphone|android(?:\s+phone)?|ipads?|tablets?|mobile|ios|mac(?:book)?s?|macos|linux|chromebook|(?:laptop|pc|computer|notebook)s?)\b(?:\s+(?:too|as\s+well|computers?|laptops?))*\W*$|^\W*(?:(?:and|so|ok|but)[,\s]+)*(?:(?:is|are)\s+there|do\s+you\s+have|does\s+it\s+have)?\s*(?:an?\s+|any\s+)?(?<d>phones?|iphone|android(?:\s+phone)?|ipads?|tablets?|mobile|ios|mac(?:book)?s?|macos|linux|chromebook)\s+(?:app|version)\W*$|^\W*(?:does|do|will)\s+(?:it|this|you|cognicustos|(?:the|this)\s+(?:app|program))\s+support\s+(?<d>phones?|iphone|android(?:\s+phone)?|ipads?|tablets?|mobile|ios|mac(?:book)?s?|macos|linux|chromebook)\W*$", Loose),
        PmoDeviceZh = new(@"^(?!.*(?:日历|日程|导出|同步|提醒|通知|照片|图片|课表|文件|邮件|任务|录音|待办|考试|上课|期末|期中|小测))(?:(?:那|你|这个?|它|请问|[，,\s])*(?:软件|程序|应用|APP|CogniCustos)?(?:能不能|可不可以|能|可以|可)?(?:在)?(?:我的?)?(?<d>手机|平板(?:电脑)?|iPad|iPhone|苹果电脑|苹果|安卓|Mac(?:Book)?|Linux|鸿蒙|(?:我的?|别的|其他|另一台|旧)(?:笔记本(?:电脑)?|电脑))(?:上面?|端|里)?(?:也|还)?(?:能不能|可不可以|能|可以|可)?(?:用|打开|装|安装|运行|下载|跑)(?:得?了|到)?(?:这个|它)?(?:软件|程序|应用|APP)?|(?:那|你|这个?|它|请问|[，,\s])*(?:软件|程序|应用|APP|CogniCustos)?(?:有没有|有|支不支持|支持|会出|出)(?<d>手机|平板(?:电脑)?|iPad|iPhone|苹果电脑|苹果|安卓|Mac(?:Book)?|Linux|鸿蒙|(?:我的?|别的|其他|另一台|旧)(?:笔记本(?:电脑)?|电脑))(?:版本?|端|的?APP)?|(?:那|这个?|它|请问|[，,\s])*(?:软件|程序|应用|APP)?(?:能不能|可不可以|能|可以)?(?:装|安装|下载)(?:在|到)(?:我的?)?(?<d>手机|平板(?:电脑)?|iPad|iPhone|苹果电脑|苹果|安卓|Mac(?:Book)?|Linux|鸿蒙|(?:我的?|别的|其他|另一台|旧)(?:笔记本(?:电脑)?|电脑))(?:上面?|里)?)(?:吗|么|不|呢)?\W*$", Loose),
        PmoDeviceAsks = new(@"[吗么不呢?？]\W*$|能不能|可不可以|有没有|有.{0,6}版", RegexOptions.CultureInvariant);

    /// <summary>"phone", "computer" (no Windows) or "windows" for a question whether the program runs on it; null for any other sentence.</summary>
    private static string? OtherDevice(string message)
    {
        if (message.Length is < 3 or > 80) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? PmoDeviceEn : PmoDeviceZh).Match(message) is not { Success: true } m || !english && !PmoDeviceAsks.IsMatch(message)) return null;
        return Regex.IsMatch(m.Groups["d"].Value, @"^(?:mac|linux|chromebook|苹果电脑)", Loose) ? "computer" : Regex.IsMatch(m.Groups["d"].Value, @"laptop|\bpcs?\b|computer|notebook|笔记本|电脑", Loose) ? "windows" : "phone";
    }

    /// <summary>T352: how a page of the program is opened. T353: which files are in the library, by their names. Read from the program itself, so no model is asked.</summary>
    private ChatReply? PageOrFiles(string message)
    {
        if (SmallSum.Of(message) is { } sum) return Program(message, FrameReply(FrameMessages.T354(sum)), "sum");
        if (SmallSum.Clock(message) is { } clock) return Program(message, FrameReply(FrameMessages.T375(clock)), "sum");
        if (PlainWaysTold(message) is { } ways) return ways;
        if (message.Length is < 4 or > 90 || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? PmoFreeEn : PmoFreeZh).IsMatch(message) && (PmoNamesApp.IsMatch(message) || !_talkSoFar.Any(t => FrameClock() - t.At <= TimeSpan.FromMinutes(10))))
            return Program(message, FrameReply(FrameMessages.T355()), "price-asked");
        // "clear my calendar" was answered with what stands in it, "delete all my tasks" looked for a task named "all" (12-26)
        if ((english ? PmoClearEn : PmoClearZh).Match(message) is { Success: true } clear && (clear.Groups["k"].Success || Gate.Pending().Count == 0))
            return Program(message, FrameReply(FrameMessages.T366(Regex.IsMatch(clear.Groups["k"].Value, "task|do|任务|待办", Loose))), "clear-asked");
        if (PmoClearAll.Match(message) is { Success: true } allAtOnce) return Program(message, FrameReply(FrameMessages.T366(Regex.IsMatch(allAtOnce.Groups["k"].Value, "task|任务|待办", Loose))), "clear-asked");
        // "pomodoro any good?" asks what it is worth, and not for a timer (12-28)
        if ((english ? PmoTimerEn : PmoTimerZh).IsMatch(message) && !Regex.IsMatch(message, @"\b(?:any\s+good|worth|works?|helps?|useful|better|what\s+(?:is|are)|how\s+(?:does|do|long))\b|有用|有效|好用|好不好|是什么|是啥|怎么用|靠谱|值得", Loose)) return Program(message, FrameReply(FrameMessages.T367()), "timer-asked");
        if ((english ? PmoNewTalkEn : PmoNewTalkZh).IsMatch(message) && Manual.Topic("chat-history", english ? "en" : "zh") is { } talks && Regex.Match(talks.Body, @"^\s*1\.\s*(?<s>.+)$", RegexOptions.Multiline) is { Success: true } first1)
            return Program(message, FrameReply(FrameMessages.T316(talks.Title, first1.Groups["s"].Value.Trim().Replace("**", string.Empty, StringComparison.Ordinal))), "page-asked");
        if ((english ? PmoHolidayEn : PmoHolidayZh).Match(message) is { Success: true } feast && Holidays.DayOf(feast.Groups["h"].Value, FrameClock().Date) is { } feastDay)
        {
            (_listedDay, _listedTurn) = (feastDay, _turnNo);   // "hiking that day at 10am"
            return Program(message, FrameReply(FrameMessages.T368(feast.Groups["h"].Value.Trim(), feastDay, FrameClock().Date)), "holiday-asked");
        }

        if (PmoIsHoliday.Match(message) is { Success: true } feast1 && (OneDay(feast1.Groups["d"].Value) ?? (Regex.IsMatch(feast1.Groups["d"].Value, "^(?:that|it|那天|这天)$", Loose) ? DaySpokenOf() : null)) is { } asked1)
            return Program(message, FrameReply(FrameMessages.T406(asked1, Holidays.On(asked1, english))), "holiday-asked");

        // "can I use it on my phone" got "Yes." above the page on the calendar's export (4B, 12-26)
        if (OtherDevice(message) is { } device)
        {
            var export = device == "phone" && Manual.Topic("phone-calendar", english ? "en" : "zh") is { } topic && Regex.Match(topic.Body, @"^\s*1\.\s*(?<s>.+)$", RegexOptions.Multiline) is { Success: true } step
                ? FrameMessages.T365Calendar() + FrameMessages.T316(topic.Title, step.Groups["s"].Value.Trim().Replace("**", string.Empty, StringComparison.Ordinal)) : string.Empty;
            return Program(message, FrameReply(FrameMessages.T365(device) + export), "other-device");
        }

        if (((english ? PmoPageEn : PmoPageZh).Match(message) is { Success: true } where1 ? where1 : (english ? PmoOpenEn : PmoOpenZh).Match(message)) is { Success: true } page)
        {
            var p = page.Groups["p"].Value.ToLowerInvariant();
            var name = p switch
            {
                "today" or "今天" => InterfaceNames.TodayPage,
                "calendar" or "日历" or "日程" => InterfaceNames.Calendar,
                "task" or "tasks" or "任务" or "待办" => InterfaceNames.TasksPage,
                "study" or "学习" => InterfaceNames.StudyPage,
                "help" or "帮助" => InterfaceNames.HelpPage,
                "setting" or "settings" or "设置" => InterfaceNames.SettingsPage,
                _ when p.Contains("confirm") || p == "待确认" => InterfaceNames.ToConfirm,
                _ => InterfaceNames.KnowledgePage,
            };
            return Program(message, FrameReply(FrameMessages.T352(name)), "page-asked");
        }

        if (NotesNotThere(message) is { } none) return Program(message, FrameReply(none), "no-notes");
        if (!(english ? PmoFilesEn : PmoFilesZh).IsMatch(message) || KnowledgeStore is not { } kb) return null;
        var files = PaDocuments(kb).Select(d => d.Name).ToList();
        return Program(message, FrameReply(FrameMessages.T353(files, MostFound)), "files-asked");
    }

    /// <summary>
    /// 「用讲义给我出两道选择题」, "according to my notes, what is a transaction", and the library holds no such thing: a model made questions about something else, or asked for the text (12-26).
    /// It is said that the notes are not there, and where they are added. Null when there is something to look in, when a day or an hour is said (then it is a thing to do), and for how the program does it.
    /// </summary>
    private string? NotesNotThere(string message)
    {
        if (message.Length is < 6 or > 160 || message.Contains('\n') || KnowledgeStore is not { } kb || _wrote is not null || CurrentFrame is { Waiting: not "none" } || MeantIs(MeaningReader.App)) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        if ((english ? PmoFromNotesEn : PmoFromNotesZh).Match(message) is not { Success: true } from || PmoHowTo.IsMatch(message[..from.Index]) || !(english ? PmoWorkEn : PmoWorkZh).IsMatch(message)) return null;
        if (SaysWhen(message) && !Regex.IsMatch(message, @"\bweek\s+\d|第\s*[\d一二三四五六七八九十]+\s*周", Loose) || HourSaid.IsMatch(message) || RkPutsDown.IsMatch(message) || CsRemindOnly.IsMatch(message) || Regex.IsMatch(message, @"\bremind\b|提醒", Loose) || WorkNow.BringsText(message)) return null;
        var files = PaDocuments(kb);
        var what = from.Groups["s"].Value;
        if (files.Count == 0) return FrameMessages.T359(what, []);
        // a course plan is no lecture: "materials" and "files" mean the plan as well, "slides" and "notes" do not
        return files.Count <= 6 && PmoLectures.IsMatch(what) && Plans(files, kb).Select(p => p.Document.Id).Distinct().Count() == files.Count ? FrameMessages.T359(what, files.Select(f => f.Name).ToList()) : null;
    }

    private static readonly Regex
        PmoWeekListEn = new(@"^\W*(?:(?:(?:can|could|will|would)\s+you|please|pls|ok(?:ay)?|so|and|help\s+me)[,\s]+)*(?:make|write|give|create|show|prepare|do)\s+(?:me\s+)?(?:a\s+|my\s+|the\s+)?(?:short\s+)?(?:check\s*|to[-\s]?do\s+|task\s+)?list\s+(?:of\s+(?:what|everything|all|the\s+things|things|stuff|my\s+tasks|tasks)\s*(?:(?:that\s+)?i\s+(?:have|need|must|got)\s*(?:to\s+do\s*)?|to\s+do\s*)?)?(?:for\s+|in\s+|on\s+)?(?<d>this\s+week|next\s+week|today|tomorrow|this\s+weekend|the\s+weekend|(?:mon|tues|wednes|thurs|fri|satur|sun)day)\W*$", Loose),
        PmoWeekListZh = new(@"^\W*(?:请|帮我|给我|麻烦)*(?:把|列(?:一下|个|出|一个)?)(?<d>这周|本周|下周|今天|明天|后天|这个星期|下个星期|周末|这周末|周[一二三四五六日天])(?:我)?(?:要|该|得|需要)?(?:做|办|交|完成|处理)?(?:的)?(?:事情?|东西|任务|安排|日程)?(?:都)?(?:给我)?(?:列(?:成|个|一下|出来|一个|出)?(?:一?[个张份])?)?(?:的)?(?:清单|列表|表)?(?:吧|呗|一下|出来)?\W*$", RegexOptions.CultureInvariant),
        PmoFromNotesEn = new(@"\b(?:from|in|with|using|based\s+on|according\s+to|out\s+of|per|summari[sz]e|summary\s+of|explain|go\s+(?:through|over)|read|look\s+(?:at|through|into)|check|outline|points\s+(?:of|from|in)|(?:quiz|test)\s+me\s+on|translate)\s+(?:my|our|the|these|those)\s+(?:own\s+)?(?:(?:lecture|class|course|study|uploaded|imported)\s+)?(?<s>notes?|slides?|materials?|handouts?|textbooks?|readings?|files?|pdfs?|documents?)\b", Loose),
        PmoFromNotesZh = new(@"(?:(?:用|根据|按照?|照着?|从|依据|结合|参考|对照|基于)(?:一下)?(?:我们?)?(?:的|导入的|上传的|这些|那些)*|(?:总结|概括|归纳|梳理|整理|讲解|解释|看|读|翻译|过)(?:一下|一遍|下)?(?:我们?)?(?:的|这些|那些)*)(?<s>讲义|课件|笔记|资料|教材|课本|PPT|幻灯片)(?!精读|库|页|室)|(?<s>讲义|课件|笔记|资料|教材|课本|PPT|幻灯片)(?:里面?|上|中)(?!有(?:什么|哪些|几)(?:资料|文件|课件|讲义)?[？?吗呢。\s]*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        PmoWorkEn = new(@"\?\s*$|^\W*(?:(?:and|so|ok(?:ay)?|hey|please|pls|now|then|(?:can|could|will|would)\s+you|help\s+me(?:\s+to)?)[,\s]+)*(?:summari[sz]e|explain|make|give|write|create|generate|quiz|test|ask|find|check|look|read|go|outline|translate|tell|show|list|what|which|where|how|why|who|is|are|does|do|according|based|from|in|using|with|answer)\b", Loose),
        PmoWorkZh = new(@"[？?吗呢么]\s*$|出|总结|概括|归纳|梳理|整理|讲|解释|看|读|翻译|找|查|回答|告诉|说|列|什么|怎么|哪|多少|是不是|有没有|考考|问我|写", RegexOptions.CultureInvariant),
        PmoHowTo = new(@"\bhow\s+(?:do|can|could|should|would|to)\b|\b(?:is\s+there|there\s*['’]?s|any)\s+(?:a\s+|any\s+)?way\b|有(?:没有|什么)?办法|\b(?:can|could|may)\s+i\b|怎么|如何|怎样|能不能|可不可以|可以", Loose),
        PmoLectures = new(@"^(?:notes?|slides?|handouts?|textbooks?|readings?|讲义|课件|笔记|教材|课本|PPT|幻灯片)$", Loose);

    /// <summary>What comes first in a week or on a day, and what is due after a day: read from the calendar and the tasks.</summary>
    /// <summary>A day and nothing else: 「演讲稿下周五之前要交」 tells of a speech, and does not ask what is due.</summary>
    private bool OnlyADay(string words) => ContentOf(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(words, FrameClock().Date)), " ")).Length == 0;

    private async Task<ChatReply?> FirstOrAfterAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 5 or > 90 || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        var today = FrameClock().Date;
        if ((english ? PmoAfterEn : PmoAfterZh).Match(message) is { Success: true } after && OnlyADay(after.Groups["d"].Value) && DaysOf(after.Groups["d"].Value) is { Count: > 0 } off)
        {
            var due = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Day.Date > off[^1]).OrderBy(a => a.Day).ToList();
            return Listed(message, FrameMessages.T346(off[^1], due.Select(a => a.Line).ToList()), due.Select(a => a.Line).ToList());
        }

        if ((english ? PmoBeforeEn : PmoBeforeZh).Match(message) is { Success: true } early && OnlyADay(early.Groups["d"].Value) && DaysOf(early.Groups["d"].Value) is { Count: > 0 } until)
        {
            var due = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Day.Date < until[0]).OrderBy(a => a.Day).ToList();
            return Listed(message, FrameMessages.T346Before(until[0], due.Select(a => a.Line).ToList()), due.Select(a => a.Line).ToList());
        }

        if (_dayListed is { Count: > 1 } told && _turnNo - _listedTurn <= 1 && (english ? PmoOfTheseEn : PmoOfTheseZh).Match(message) is { Success: true } these)
        {
            var all = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => told.Any(l => l.TrimStart('-', ' ') == a.Line || a.Line.Contains(l.TrimStart('-', ' '), StringComparison.Ordinal))).ToList();
            var entries = all.Where(a => !a.Task).ToList();
            // "what is due next week", then "whats the first one": of what is due
            var ofDays = (_dayAsked ?? _dayBefore?.Asked)?.Days;
            var due = PmoAskedDue.IsMatch(_talkSoFar.LastOrDefault().Said ?? string.Empty) && ofDays is { Count: > 0 } ? (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && ofDays.Contains(a.Day.Date)).ToList() : [];
            var from = due.Count > 0 ? due : entries.Count > 0 ? entries : all;
            if (from.Count > 0)
            {
                var one = Regex.IsMatch(these.Groups["w"].Value, "last|latest|最后|最晚", Loose) ? from[^1] : from[0];
                return Listed(message, FrameMessages.T88Line(one.Line), [one.Line]);
            }
        }

        // "what's the last thing tomorrow", 「明天最后一件事是什么」: the last by the clock; when that is a card that still waits, the last that is written down is told as well
        if ((english ? PmoLastEn : PmoLastZh).Match(message) is { Success: true } last && PlanTable.KindIn(last.Groups["d"].Value) is null && DaysOf(last.Groups["d"].Value) is [var lastDay]
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.Day.Date == lastDay).ToList() is { Count: > 0 } ofDay)
        {
            var lines1 = new List<string> { ofDay[^1].Line };
            for (var i = ofDay.Count - 1; i >= 0 && await StandsNowAsync(ofDay[i].Title, lastDay, _turnNo, ct).ConfigureAwait(false) is { Card: not null }; i--)
                if (i > 0) lines1 = [lines1[0], ofDay[i - 1].Line];
            if (lines1.Count > 1 && await StandsNowAsync(ofDay.First(a => a.Line == lines1[1]).Title, lastDay, _turnNo, ct).ConfigureAwait(false) is { Card: not null }) lines1 = [lines1[0]];
            return Listed(message, FrameMessages.T358(lines1[0], lines1.Count > 1 ? lines1[1] : null), lines1);
        }

        if ((english ? PmoFirstEn : PmoFirstZh).Match(message) is not { Success: true } first || PlanTable.KindIn(first.Groups["d"].Value) is not null || DaysOf(first.Groups["d"].Value) is not { Count: > 0 } days) return null;
        var there = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => days.Contains(a.Day.Date)).ToList();
        var entry = there.FirstOrDefault(a => !a.Task);
        var tasks = there.Where(a => a.Task && (entry.Line is null || a.Day.Date <= entry.Day.Date)).ToList();
        if (entry.Line is null && tasks.Count > 0) tasks = [.. tasks.Where(a => a.Day.Date == tasks.Min(t => t.Day.Date))];
        var lines = new List<string>();
        if (entry.Line is { } line) lines.Add(line);
        lines.AddRange(tasks.Select(t => t.Line));
        return Listed(message, FrameMessages.T345(first.Groups["d"].Value.Trim(), entry.Line, tasks.Select(t => t.Line).ToList()), lines);

        List<DateTime> DaysOf(string words)
        {
            words = Regex.Replace(words.Trim(), @"^(?:the\s+)?week\s+of\s+", "week of ", Loose);
            var whole = Regex.IsMatch(words, @"^week\s+of\b|那一?周$|那个?(?:星期|礼拜)$", Loose);
            if (Regex.Match(words, @"^(?:(?<n>next|this|the\s+coming)\s+week|(?<n>下下?|这|本)个?(?:周|星期|礼拜))$", Loose) is { Success: true } week)
            {
                var by = week.Groups["n"].Value.ToLowerInvariant() switch { "next" or "下" => 7, "下下" => 14, _ => 0 };
                var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + by);
                return [.. Enumerable.Range(0, 7).Select(i => monday.AddDays(i)).Where(d => d >= today)];
            }

            var found = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(Regex.Replace(words, "^week of ", string.Empty, Loose), today), today), today).Select(d => d.Date.Date).Distinct().ToList();
            if (found is not [var day]) return [];
            if (!whole) return [day];
            var from = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
            return [.. Enumerable.Range(0, 7).Select(i => from.AddDays(i))];
        }
    }

    /// <summary>「作业什么时候交」 and no task is called so, but the plan has a row for it: that row is asked for, not the list of the tasks.</summary>
    private async Task<bool> OnlyInPlanAsync(string text, CancellationToken ct)
    {
        if (PlanTable.KindIn(text) is not { Length: > 1 } kind || KnowledgeStore is not { } kb) return false;
        if ((await AheadAsync(ct).ConfigureAwait(false)).Any(a => PlanTable.NamesOf(kind).Any(g => g.Any(n => PlanTable.Has(a.Title, n))))) return false;
        return await Task.Run(() => Plans(Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb)
            .Any(p => PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, kind), p.Pages).Count > 0), ct).ConfigureAwait(false);
    }
}

public static partial class FrameMessages
{
    /// <summary>The last thing of a day; and, when that one is a card that still waits, the last that is in the calendar already.</summary>
    public static string T358(string line, string? written) =>
        PromptLanguage.A($"最晚的一件是：{line}。", $"The last one is {line}. ", $"Yang terakhir ialah {line}. ")
        + (written is null ? string.Empty : PromptLanguage.A($"已经写进日历的里面，最晚的是：{written}。", $"Of what is already in your calendar, the last is {written}.", $"Antara yang sudah ada dalam kalendar, yang terakhir ialah {written}."));

    /// <summary>12-26: what comes first in a week or on a day.</summary>
    public static string T345(string when, string? line, IReadOnlyList<string> due)
    {
        if (line is null && due.Count == 0) return PromptLanguage.A($"「{when}」日历和任务里都没有安排。", $"Nothing is in your calendar or tasks for \"{when}\".", $"Tiada apa-apa dalam kalendar atau tugas anda untuk \"{when}\".");
        var tasks = string.Join(PromptLanguage.A("；", "; "), due);
        if (line is null) return PromptLanguage.A($"最早的是要交的：{tasks}。", $"The first is something due: {tasks}.", $"Yang pertama ialah tugas: {tasks}.");
        return PromptLanguage.A($"最早的是：{line}。", $"The first is: {line}.", $"Yang pertama: {line}.") + (due.Count == 0 ? string.Empty : PromptLanguage.A($"到那天为止要交的：{tasks}。", $" Due by that day: {tasks}.", $" Perlu dihantar selewat-lewatnya pada hari itu: {tasks}."));
    }

    /// <summary>12-26: where a page of the program is.</summary>
    /// <summary>A small sum that was asked for in figures.</summary>
    public static string T375((string From, bool Later, int Minutes, string To, int Days) sum)
    {
        var length = sum.Minutes % 60 == 0 ? PromptLanguage.A($"{sum.Minutes / 60} 小时", $"{sum.Minutes / 60} h", $"{sum.Minutes / 60} jam") : PromptLanguage.A($"{sum.Minutes} 分钟", $"{sum.Minutes} min", $"{sum.Minutes} minit");
        return $"{sum.From} {(sum.Later ? "+" : "−")} {length} = {sum.To}" + (sum.Days > 0 ? PromptLanguage.A("（第二天）", " (the next day)", " (hari berikutnya)") : sum.Days < 0 ? PromptLanguage.A("（前一天）", " (the day before)", " (hari sebelumnya)") : string.Empty);
    }

    public static string T354((string Asked, string Result, bool Share) sum) => sum.Share
        ? PromptLanguage.A($"{sum.Asked.Split('|')[1]} 的 {sum.Asked.Split('|')[0]}% 是 {sum.Result}。", $"{sum.Asked.Split('|')[0]}% of {sum.Asked.Split('|')[1]} is {sum.Result}.", $"{sum.Asked.Split('|')[0]}% daripada {sum.Asked.Split('|')[1]} ialah {sum.Result}.")
        : $"{sum.Asked} = {sum.Result}";

    /// <summary>12-26: what the program costs.</summary>
    /// <summary>T366: all of the calendar or all tasks are to go: nothing is deleted from here, and the way to do it is told.</summary>
    public static string T366(bool tasks) => tasks
        ? PromptLanguage.A(
            $"我不会一次删掉全部任务，要你自己点：点左边的「{InterfaceNames.TasksPage}」，找到不要的那条，点它后面的「{InterfaceNames.DeleteTask}」。我没有删任何东西。",
            $"I don't delete all tasks at once; you do that yourself: on the left, click \"{InterfaceNames.TasksPage}\", find the one you don't want, and click \"{InterfaceNames.DeleteTask}\" beside it. I have not deleted anything.",
            $"Saya tidak memadam semua tugas sekali gus; anda perlu melakukannya sendiri: di sebelah kiri, klik \"{InterfaceNames.TasksPage}\", cari tugas yang tidak diperlukan, dan klik \"{InterfaceNames.DeleteTask}\" di sebelahnya. Tiada apa-apa yang dipadam.")
        : PromptLanguage.A(
            $"我不会一次清空日历，要你自己点：打开「{InterfaceNames.Calendar}」页，点那一天，找到不要的那条，点「{InterfaceNames.DeleteEntry}」，再点「{InterfaceNames.DeleteEntryConfirm}」。我没有删任何东西。",
            $"I don't clear the whole calendar; you do that yourself: open the \"{InterfaceNames.Calendar}\" page, click the day, find the entry you don't want, click \"{InterfaceNames.DeleteEntry}\", then \"{InterfaceNames.DeleteEntryConfirm}\". I have not deleted anything.",
            $"Saya tidak mengosongkan seluruh kalendar; anda perlu melakukannya sendiri: buka halaman \"{InterfaceNames.Calendar}\", klik hari itu, cari entri yang tidak diperlukan, klik \"{InterfaceNames.DeleteEntry}\", kemudian \"{InterfaceNames.DeleteEntryConfirm}\". Tiada apa-apa yang dipadam.");

    /// <summary>T367: a timer was asked for.</summary>
    public static string T367() => PromptLanguage.A(
        "我没有计时器，提醒卡也没有声音。要卡着点响，用手机的倒计时更准。要记下来的事，可以说「晚上八点提醒我复习」，我放进「" + InterfaceNames.ToConfirm + "」。",
        "I have no timer, and my reminder cards make no sound. For an exact alarm, the timer on your phone is better. For something to remember, say \"remind me at 8pm to revise\", and I'll put it under \"" + InterfaceNames.ToConfirm + "\".",
        "Saya tiada pemasa, dan kad peringatan saya tidak berbunyi. Untuk masa yang tepat, pemasa pada telefon anda lebih baik. Untuk perkara yang perlu diingat, tulis \"ingatkan saya pukul 8 malam untuk ulang kaji\", dan saya letakkannya di \"" + InterfaceNames.ToConfirm + "\".");

    /// <summary>T368: which day a holiday is.</summary>
    public static string T368(string name, DateTime day, DateTime today)
    {
        var days = (day.Date - today.Date).Days;
        var called = name.Length <= 3 ? name.ToUpperInvariant() : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.ToLowerInvariant());   // "chinese new year"
        return PromptLanguage.A(
            $"{name}是 {day.Year}年{day.Month}月{day.Day}日 {"周日周一周二周三周四周五周六".Substring((int)day.DayOfWeek * 2, 2)}{(days == 0 ? "，就是今天" : $"，还有 {days} 天")}。",
            $"{called} is on {day.ToString("dddd, d MMMM yyyy", CultureInfo.InvariantCulture)}{(days == 0 ? ", that is today" : days == 1 ? ", tomorrow" : $", {days} days from today")}.",
            $"{called} jatuh pada {day.Day}/{day.Month}/{day.Year}{(days == 0 ? ", iaitu hari ini" : $", {days} hari lagi")}.");
    }

    /// <summary>T365: the program was asked for on a phone, a tablet or a computer without Windows.</summary>
    public static string T365(string device) => device == "phone"
        ? PromptLanguage.A("手机和平板上用不了：这个程序只能在 Windows 电脑上运行。", "Not on a phone or a tablet: this program runs on Windows computers only.", "Tidak pada telefon atau tablet: program ini hanya berjalan pada komputer Windows.")
        : device == "windows" ? PromptLanguage.A("装着 Windows 10 或 Windows 11（64 位）的电脑就能用；苹果电脑和 Linux 用不了。", "Yes, if it has Windows 10 or Windows 11 (64-bit). It does not run on a Mac or on Linux.", "Ya, jika komputer itu mempunyai Windows 10 atau Windows 11 (64-bit). Ia tidak berjalan pada Mac atau Linux.")
        : PromptLanguage.A("用不了：这个程序只能在 Windows 10 或 Windows 11（64 位）的电脑上运行。", "No: this program runs on computers with Windows 10 or Windows 11 (64-bit) only.", "Tidak: program ini hanya berjalan pada komputer dengan Windows 10 atau Windows 11 (64-bit).");

    public static string T365Calendar() => PromptLanguage.A("\n能带到手机上的是日历。", "\nYour calendar can go to the phone. ", "\nKalendar anda boleh dibawa ke telefon. ");

    public static string T355() => PromptLanguage.A(
        "这个程序不收钱，装在这台电脑上的模型也不收钱。自己接了云端模型的话，费用由那家服务商收，价格以它的网站为准。",
        "This program is free, and so are the models that run on this computer. If you add a cloud model yourself, its provider charges for it; see the provider's site for the price.",
        "Program ini percuma, begitu juga model yang berjalan pada komputer ini. Jika anda menambah model awan sendiri, penyedianya mengenakan bayaran; lihat laman web penyedia itu untuk harganya.");

    public static string T352(string page) => PromptLanguage.A($"点左边的「{page}」就能打开。", $"Click \"{page}\" on the left to open it.", $"Klik \"{page}\" di sebelah kiri untuk membukanya.");

    /// <summary>12-26: work with notes that are not in the library.</summary>
    public static string T359(string what, IReadOnlyList<string> plans)
    {
        var page = InterfaceNames.KnowledgePage;
        var where = PromptLanguage.A($"点左边的「{page}」，再点「导入资料」，加进来以后再说一次；也可以把那段文字直接贴给我。", $"Click \"{page}\" on the left to import them, then ask me again; or paste the text here.", $"Klik \"{page}\" di sebelah kiri untuk mengimportnya, kemudian tanya saya sekali lagi; atau tampal teksnya di sini.");
        return (plans.Count == 0 ? PromptLanguage.A($"知识库里还没有资料，所以没法照着{what}来做。", $"There are no files in the library yet, so I can't work from your {what.ToLowerInvariant()}. ", "Belum ada fail dalam pustaka, jadi saya tidak boleh merujuk nota anda. ")
            : PromptLanguage.A($"知识库里现在只有教学计划（{string.Join("、", plans)}），没有{what}。", $"The library only holds {(plans.Count == 1 ? "a course plan" : "course plans")} ({string.Join(", ", plans)}), so I can't work from your {what.ToLowerInvariant()}. ", $"Pustaka hanya ada rancangan kursus ({string.Join(", ", plans)}), jadi saya tidak boleh merujuk nota anda. ")) + where;
    }

    /// <summary>12-26: the files of the library, by their names.</summary>
    public static string T353(IReadOnlyList<string> files, int most) => files.Count == 0
        ? PromptLanguage.A($"知识库里还没有资料。点左边的「{InterfaceNames.KnowledgePage}」，再点「导入资料」就能加。", $"There are no files in the library yet. Click \"{InterfaceNames.KnowledgePage}\" on the left to import one.", $"Belum ada fail dalam pustaka. Klik \"{InterfaceNames.KnowledgePage}\" di sebelah kiri untuk mengimport satu.")
        : PromptLanguage.A($"知识库里有 {files.Count} 份资料：", files.Count == 1 ? "There is 1 file in the library:" : $"There are {files.Count} files in the library:", $"Terdapat {files.Count} fail dalam pustaka:")
            + string.Concat(files.Take(most).Select(f => "\n- " + f)) + (files.Count > most ? "\n- …" : string.Empty);

    /// <summary>12-26: what has to be handed in before a day.</summary>
    public static string T346Before(DateTime day, IReadOnlyList<string> due) => due.Count == 0
        ? PromptLanguage.A($"{Day(day)}以前没有要交的任务。", $"No task is due before {Day(day)}.", $"Tiada tugas yang perlu dihantar sebelum {Day(day)}.")
        : PromptLanguage.A($"{Day(day)}以前要交的：{string.Join("；", due)}。", $"Due before {Day(day)}: {string.Join("; ", due)}.", $"Perlu dihantar sebelum {Day(day)}: {string.Join("; ", due)}.");

    /// <summary>12-26: what has to be handed in after a day.</summary>
    public static string T346(DateTime day, IReadOnlyList<string> due) => due.Count == 0
        ? PromptLanguage.A($"{Day(day)}以后没有要交的任务。", $"No task is due after {Day(day)}.", $"Tiada tugas yang perlu dihantar selepas {Day(day)}.")
        : PromptLanguage.A($"{Day(day)}以后要交的：{string.Join("；", due)}。", $"Due after {Day(day)}: {string.Join("; ", due)}.", $"Perlu dihantar selepas {Day(day)}: {string.Join("; ", due)}.");
}
