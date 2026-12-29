using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-26: ways of saying things that 124 new talks showed ("which day is best for a haircut", "set a reminder an hour before", "returned it just now", "skip new year's eve", "whats my name"). Each is written
// out in the words the rules know, or answered by the program itself.
public sealed partial class CogniCustosRuntime
{
    private const string
        PwLeadEn = @"^\W*(?:(?:hey|hi|so|and|but|ok(?:ay)?|oh|also|btw|then|well|hm+|um+|uh+|please|pls|wait|actually|quick\s+question)[,.!\s]+)*",
        PwLeadZh = @"^(?:那么?|就|还有|对了|话说|请问|诶|欸|哎|嗯|好的?|然后|不过|但是?|所以|等下|等等|等一下|顺便|[，,。！!\s])*",
        PwStretchEn = @"(?:(?:in\s+|during\s+|for\s+)?(?:this|next|the\s+coming)\s+(?:week(?:end)?|month)|(?:on\s+)?(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today|(?:in|over)\s+the\s+next\s+(?:few|\d{1,2})\s+days)",
        PwStretchZh = @"(?:(?:这|本|下)个?(?:周末?|星期|礼拜|月)|周末|明天|后天|今天|这几天|最近几天)",
        PwLongEn = @"(?:an?|one|two|three|half\s+an?|\d{1,3})\s*(?:hours?|hrs?|h|minutes?|mins?|days?)";

    private static readonly Regex
        // "set a reminder an hour before pls": the lead of the reminders, and no entry called "reminder"; the 4B moved the exam to an hour earlier
        PwLeadEn1 = new(PwLeadEn + @"(?:(?:can|could|would)\s+you\s+)?(?:set|add|put|make|create|have|give\s+me)\s+(?:up\s+)?(?:me\s+)?(?:an?\s+|the\s+|another\s+)?(?:reminder|alert|notification)s?\s+(?:for\s+(?:it|that|this|me)\s+)?(?:about\s+)?(?<n>" + PwLongEn + @")\s+(?:before(?:hand)?|early|earlier|ahead|in\s+advance|prior)(?:\s+(?:to\s+|of\s+)?(?<x>[^,.?!\n]{2,40}?))?(?:\s+(?:please|pls|too|thanks|then))*\W*$", Loose),
        PwLeadZh1 = new(PwLeadZh + @"(?:再|也|帮我|请|给我|麻烦你?|能不能|可以)*(?:(?:设|加|定|弄|来|建|放|开)(?:置)?(?:一?个|一?条|一下)?(?:小组会|它|这个)?的?提醒[，,\s]*(?:在)?(?:提前|早)(?<n>[一两二三四五六七八九十半\d]+\s*个?半?(?:小时|钟头|分钟|天))|提前(?<n>[一两二三四五六七八九十半\d]+\s*个?半?(?:小时|钟头|分钟|天))(?:给我)?(?:设|加|定|弄|来|建)(?:置)?(?:一?个|一?条)?提醒|(?:设|加|定|弄|来|建)(?:置)?(?:一?个|一?条)?提前(?<n>[一两二三四五六七八九十半\d]+\s*个?半?(?:小时|钟头|分钟|天))的?提醒)(?:吧|哈|呗)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "i need to print my lab report before handing it in" was "I can't do that from here"
        PwBeforeEn = new(PwLeadEn + @"(?:i|we)(?:['’]?ve)?\s+(?:still\s+|also\s+)?(?:need\s+to|have\s+to|got\s+to|gotta|must|should)\s+(?<x>(?:print|check|proofread|sign|bind|staple|convert|format|re-?read|edit|review|fix|finish)\b[^,.?!\n]{2,40}?)\s+(?:before\s+(?:i\s+)?(?:hand(?:ing)?|submit(?:ting)?|turn(?:ing)?|send(?:ing)?|giv(?:e|ing))(?:\s+(?:it|them|that))?(?:\s+(?:in|off|over))?|and\s+(?:then\s+)?(?:hand|submit|turn)\s+(?:it|them)(?:\s+in)?)\W*$", Loose),
        PwBeforeZh = new(PwLeadZh + @"(?:我)?(?<t>[^，,。？?！!\n\s]{2,14}?)(?:还)?(?:得|要|需要|必须)?先(?<v>打印|打出来|检查|装订|签字|签名|盖章|校对|排版|查重|改)(?:出来|一遍|一下|好|完)?(?:了)?(?:再|才能|才可以|才)(?:能)?(?:交|提交|上交|发)(?:上去)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PwPlanForEn = new(PwLeadEn + @"(?:(?:can|could|would)\s+(?:you|u)\s+(?:please\s+|pls\s+)?)?(?:help\s+(?:me\s+)?(?:to\s+)?(?:plan|schedule|organi[sz]e|sort\s+out)|help\s+me\s+(?:make|draw\s+up)\s+a\s+(?:study\s+)?plan|plan)\s+(?:out\s+)?(?:my\s+)?(?:(?:revision|study(?:ing)?|studies|time)\s+)?(?:for\s+|towards\s+)(?:my\s+|the\s+)?(?<x>finals?|final\s+exams?|exams?|mid-?terms?|mid-?term\s+tests?|[a-z]{2,4}\s?\d{3}\s+(?:final|exam|test|quiz|mid-?term))(?:\s+(?:week|season))?(?:[,.!\s]+(?:im|i['’]?m|i\s+am|please|pls|asap|thanks|so|its|it['’]?s|coz|cos|cuz|because)\b[^?\n]{0,40})?\W*$", Loose),
        PwPlanForZh = new(PwLeadZh + @"(?:你)?(?:能不能|能|可以)?(?:帮我|给我|替我|帮忙)(?:规划|计划|安排|排|做个?计划|订个?计划|制定)(?:一下|下)?(?:我的)?(?<x>期末考?试?|期中考?试?|考试|[A-Za-z]{2,4}\s?\d{3}的?(?:考试|期末|期中|小测))(?:的?(?:复习|时间|学习))?(?:吧|呗|吗)?[，,。！!？?\s]*(?:我)?(?:[^，,。？?\n]{0,14})?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "ok never mind, returned it just now", 「算了，我刚还掉了」: the task that was just told is done
        PwDidEn = new(@"^\W*(?:(?:ok(?:ay)?|oh|never\s?mind|nvm|nah|no|actually|btw|and|so|wait|good\s+news|all\s+good)[,.!\s]+)*(?:i\s+)?(?:['’]?ve\s+|have\s+)?(?:just\s+|already\s+)*(?:returned|submitted|handed|turned|finished|done|did|paid|sent|bought|sorted|completed)(?:\s+(?:it|that|them|this))?(?:\s+(?:in|off|back|up))?(?:\s+(?:just\s+now|already|today|earlier|(?:a|an)\s+(?:minute|moment|while|hour)\s+ago|this\s+(?:morning|afternoon)|yesterday|last\s+night))\W*$", Loose),
        PwDidZh = new(@"^(?:(?:算了|哦|噢|对了|啊|没事|不用了|不急了|行|好|诶|欸)[，,。！!\s]*)*(?:我)?(?:刚刚?|刚才|已经|昨天|今天|早就|早上|中午|下午)(?:已经|就|刚)?(?:把?(?:它|书|那个|这个))?(?:去)?(?:还|交|做|写|办|弄|买|付|发|寄|搞)(?:掉|完|好|上去|过)?(?:了|掉了|啦)[。！!\s]*$", RegexOptions.CultureInvariant),
        PwDidThatZh = new(PwLeadZh + @"(?<x>[^，,。？?！!\n\s]{2,14}?)(?:我)?(?:刚刚?|刚才|已经|昨天|今天|早就)(?:已经|就)?(?:还|交|做|写|办|弄|买|付)(?:掉|完|好|上去|过)?(?:了|掉了|啦)[。！!\s]*$", RegexOptions.CultureInvariant),
        // "which day is best for a haircut", "i wanna go gym 3 times next week, any ideas when", 「下周想去三次健身房，啥时候合适」: the days that are free, and what they are for
        PwBestEn = new(PwLeadEn + @"(?:(?:do\s+you\s+know\s+|any\s+idea\s+)?(?:when(?:['’]?s|\s+is|\s+would\s+be)|what(?:['’]?s|\s+is|\s+would\s+be))\s+(?:the\s+|a\s+)?(?:best|good|right|ideal|better)\s+(?:time|day)(?:\s+(?<s>" + PwStretchEn + @"))?\s+(?:for\s+(?:me\s+to\s+)?|to\s+)|(?:which|what)\s+day(?:\s+(?<s>" + PwStretchEn + @"))?\s+(?:is|would\s+be|works)\s+(?:the\s+)?(?:best|good|better|ideal)\s+(?:for\s+(?:me\s+to\s+)?|to\s+))(?<x>[^,.?!\n]{3,40}?)(?:\s+(?<s>" + PwStretchEn + @"))?\W*$"
            + "|" + PwLeadEn + @"i\s*(?:wanna|want\s+to|would\s+like\s+to|['’]?d\s+like\s+to|need\s+to|have\s+to|plan\s+to|should)\s+(?<x>[^,.?!\n]{3,40}?)\s+(?<s>" + PwStretchEn + @")(?:\s+(?:once|twice|(?:\d|two|three|four)\s+times))?\s*[,.;!]*\s*(?:any\s+(?:ideas?|suggestions?|thoughts?)(?:\s+(?:on\s+)?(?:when|which\s+days?|what\s+days?|what\s+time))?|when(?:['’]?s|\s+is|\s+would\s+be)\s+(?:good|best|a\s+good\s+time)|(?:which|what)\s+days?(?:\s+(?:are|is|would\s+be|should\s+i\s+(?:go|do\s+it|pick)))?(?:\s+(?:good|best))?|when\s+should\s+i(?:\s+go)?)\W*$", Loose),
        PwBestZh = new(PwLeadZh + @"(?:(?<s>" + PwStretchZh + @")[，,\s]*)?(?:我)?(?:想|要|打算|准备)?(?:哪(?:一)?天|什么时候|啥时候|几号)(?:去|来|做|弄|安排)?(?<x>[^，,。？?！!\n]{2,12}?)(?:是)?(?:最好|比较好|最合适|比较合适|合适|好一?点|方便|更好)(?:呢|啊|呀)?[？?。\s]*$"
            + "|" + PwLeadZh + @"(?:我)?(?<s>" + PwStretchZh + @")(?:我)?(?:想|要|打算|准备|得)(?<x>[^，,。？?！!\n]{2,14}?)[，,\s]*(?:哪(?:一)?天|什么时候|啥时候|几号)(?:去)?(?:最好|比较好|合适|最合适|方便|好|行)(?:呢|啊|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwTimesOver = new(@"\s+(?:once|twice|(?:\d|two|three|four|five)\s+(?:times|x))\b|(?<=^|去|来|做)[一两二三四五六七\d]+[次趟回]", Loose),
        PwInGeneral = new(@"^(?:study|studying|revise|revising|sleep|wake|eat|drink|learn|memori\w+|nap|exercise|work\s+out|post|buy|sell|invest|call)\b|效率|状态|学习$|^学$|^复习$|背单词|^睡|^起床|^吃|^喝|记忆|发(?:朋友圈|帖)|买|投资", Loose),
        PwClassOnEn = new(PwLeadEn + @"(?:should|must|do)\s+i\s+(?:have\s+to\s+|need\s+to\s+)?(?:go\s+to|attend|be\s+(?:in|at))\s+(?:any\s+|my\s+)?(?:class(?:es)?|lectures?|school|uni|campus|college)\s+(?<d>[^,.?!\n]{3,24}?)\W*$", Loose),
        PwPortalInEn = new(PwLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:log|sign)\s*(?:me\s+)?(?:in|on)?\s*(?:in)?to\s+(?:the\s+|my\s+)?(?:school\s+|learning\s+|student\s+)?(?:portal|e-?learning|elearn\w*|moodle|lms)(?:\s+for\s+me)?(?:\s+(?:please|pls))?\W*$", Loose),
        PwCallMeEn = new(PwLeadEn + @"(?:call|ping|buzz|notify|alert|warn|poke)\s+me\s+(?:when|once)\s+(?:it['’]?s|it\s+is|its)\s+(?:the\s+)?time\W*$|" + PwLeadEn + @"let\s+me\s+know\s+when\s+(?:it['’]?s|it\s+is|its)\s+(?:the\s+)?time\W*$", Loose),
        PwSaidEn = new(PwLeadEn + @"what\s+(?:did\s+you\s+(?:just\s+)?say|were\s+you\s+(?:just\s+)?saying|was\s+that(?:\s+again)?)(?:\s+(?:again|just\s+now|before))*\W*$", Loose),
        PwSaidZh = new(PwLeadZh + @"你(?:刚才|刚刚|刚|上一?句|前面)(?:都)?(?:说|讲|回答)(?:的|了)?(?:是)?(?:什么|啥)(?:来着|呀|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwForgetEn = new(PwLeadEn + @"(?:forget|ignore|disregard|scrap)\s+(?:what|everything|all|the\s+(?:last\s+)?thing)(?:\s+(?:that\s+)?i(?:['’]?ve)?\s+(?:just\s+)?(?:said|told\s+you|typed|wrote))\W*$", Loose),
        // "what should i study for quiz 2": what the plan says it covers
        PwStudyForEn = new(PwLeadEn + @"what\s+(?:should|do|must|can)\s+i\s+(?:need\s+to\s+|have\s+to\s+)?(?:study|revise|review|prepare|read|learn|focus\s+on|look\s+at)\s+for\s+(?:the\s+|my\s+|this\s+)?(?<x>[^,.?!\n]{3,30}?)\W*$", Loose),
        PwStudyForZh = new(PwLeadZh + @"(?:我)?(?<x>[^，,。？?！!\n\s]{2,12}?)(?:我)?(?:该|要|应该|得|需要)(?:重点)?(?:复习|准备|看|学)(?:些|点)?(?:什么|啥|哪些(?:内容)?|哪里|哪几章)(?:呢|啊|呀|好)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // 「我周五上午十点小测，该复习什么」, "i have a quiz on friday at 10am, what should i study": put down, and asked of it
        PwExamAskEn = new(PwLeadEn + @"i(?:['’]?ve|\s+have)?\s+(?:got\s+)?(?:an?\s+|my\s+|another\s+)?(?<c>[a-z]{2,4}\s?\d{3}\s+)?(?<k>quiz|test|exam|mid-?term|final|presentation|interview|viva)\s+(?<w>(?:on|at|tomorrow|next|this|coming)\b[^,?!\n]{1,32}?)\s*[,.;]\s*what\s+(?:should|do|can|must)\s+i\s+(?:need\s+to\s+)?(?:study|revise|review|prepare|read|learn|focus\s+on|do)(?:\s+for\s+(?:it|that))?\W*$", Loose),
        PwExamAskZh = new(PwLeadZh + @"我(?<w>(?:(?:下|这)?个?(?:周|星期|礼拜)[一二三四五六日天]|明天|后天|大后天|\d{1,2}月\d{1,2}[日号])(?:的)?(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})?(?:点半?|:\d{2})?)(?:有个?|要|考)?(?<k>[^，,。？?\s]{0,8}?(?:小测|测验|考试|期中|期末|面试|展示|答辩))[，,\s]*(?:我)?(?:该|要|应该|得)(?:重点)?(?:复习|准备|看|学)(?:些|点)?(?:什么|啥|哪些)(?:呢|啊|好)?[？?。\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        PwEachEn = new(@"^\W*(?:(?:and|but|ok(?:ay)?|oh|please|pls|also|can\s+you|could\s+you|make\s+it|maybe|how\s+about|actually)[,\s]+)*(?:every|each)\s+(?:day|morning|evening|night|afternoon|weekday|weekend)\b[^,?!\n]{0,30}\W*$|^\W*(?:(?:and|but|ok(?:ay)?|please|pls|maybe|make\s+it)[,\s]+)*(?:from\s+)?\d{1,2}(?::\d{2})?\s*(?:[ap]m\s*)?(?:-|to|till|until)\s*\d{1,2}(?::\d{2})?\s*(?:[ap]m\s+)?(?:every|each)\s+(?:day|morning|evening|night|afternoon)\W*$", Loose),
        PwEachZh = new(@"^(?:那|就|不过|但是?|还是|最好|改成|能不能|可以|[，,\s])*每(?:天|晚|个?晚上|个?早上|个?下午)(?:都)?(?:早上|上午|中午|下午|傍晚|晚上)?[\d一二两三四五六七八九十]{1,3}点[^，,。？?！!\n]{0,12}?(?:吧|可以吗|行吗|好吗|学|复习)?[。！!？?\s]*$", RegexOptions.CultureInvariant),
        // after a plan was drafted: a day that is to be left out, or the only part of the day that is free
        PwSkipEn = new(@"^\W*(?:(?:and|but|ok(?:ay)?|oh|please|pls|also|can\s+you|could\s+you|actually)[,\s]+)*(?:(?:skip|leave\s+out|exclude|avoid|drop|not(?:\s+on)?|no\s+(?:study(?:ing)?|work|revision)\s+on|nothing\s+on|i\s+can['’]?t(?:\s+(?:do|study|make))?(?:\s+on)?|i['’]?m\s+(?:busy|away|not\s+free|out)(?:\s+on)?)\s+(?<d>[^,.?!\n]{3,30}?)|only\s+(?:in\s+the\s+)?(?:evenings?|mornings?|afternoons?|nights?|weekends?|weekdays?)[,.;\s]+(?:because\s+|since\s+|as\s+|cos\s+|cuz\s+)?i\s+(?:work|have|am|['’]?m|got|teach|study)\b[^?\n]{0,40}|i\s+(?:work|have\s+(?:class|classes|work)|am\s+busy|['’]?m\s+busy)\s+(?:in\s+the\s+)?(?:evenings?|mornings?|afternoons?|nights?|weekends?|weekdays?|days?)\b[^?\n]{0,40})\W*$", Loose),
        PwSkipZh = new(@"^(?:那|不过|但是?|对了|还有|[，,\s])*(?:(?<d>[^，,。？?！!\n]{2,8}?)(?:那天|当天|这天)?(?:就|我)?(?:算了|不学了?|跳过|休息|不排|别排|空出来|空着|不行|不要排|不用学|放假|要出去|有事)(?:了|吧)?|(?:我)?(?:白天|上午|早上|下午|晚上|周末|平时|工作日)[^，,。]{0,8}(?:打工|上班|上课|有课|要忙|没空|没时间)[，,\s]*(?:所以)?(?:我)?(?:只|就)(?:能|有)?(?:在)?(?:晚上|早上|上午|下午|白天|周末)[^，,。？?\n]{0,8})[。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        // "the group thing", "the lab stuff"
        PwThing = new(@"\bthe\s+(?<x>[a-z]+(?:\s+[a-z]+)?\s+(?:thing|stuff))\b", Loose),
        // "is the library book thing urgent", 「图书馆那本书急不急」
        PwUrgentEn = new(PwLeadEn + @"(?:is|are)\s+(?<x>(?:the|my|our)\s+[^,.?!\n]{3,30}?)\s+(?:(?:really|very|that|super|still)\s+)?(?:urgent|pressing|due\s+soon|coming\s+up(?:\s+soon)?)\W*$", Loose),
        PwUrgentZh = new(PwLeadZh + @"(?<x>[^，,。？?！!\n\s]{2,12}?)(?:很|着)?(?:急不急|急吗|急么|赶不赶|要紧吗|紧不紧急|紧急吗|着急吗|快到了吗)(?:啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwWeekOfPlanEn = new(PwLeadEn + @"what(?:['’]?s|\s+is|\s+are|\s+will\s+be)?\s+(?:planned\s+)?(?:in|for|on\s+in|happening\s+in|covered\s+in|due\s+in)\s+week\s+(?<n>\d{1,2})\s+(?:of|in|for)\s+(?:the\s+)?(?<c>[a-z]{2,4}\s?\d{3})(?:['’]?s)?(?:\s+(?:course\s+)?(?:plan|outline|syllabus|schedule))?\W*$", Loose),
        // 「实验报告是在小组会之前交还是之后」
        PwOrderZh = new(PwLeadZh + @"(?<x>[^，,。？?！!\n\s]{2,12}?)(?:是)?(?:要|得)?(?:在)?(?<y>[^，,。？?！!\n\s在是]{2,12}?)(?:之前|以前|前|之后|以后|后)(?:面)?(?:交|做|开始|开|考|截止|弄|办)?(?:的)?还是(?:在)?(?:之后|以后|后面|之前|以前|前面|后|前)(?:交|做|开始|开|考|截止|弄|办)?(?:呢|啊|的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "set a reminder at 8pm to call mum": the name was "set a reminder to call mum"
        PwRemindToEn = new(PwLeadEn + @"(?:(?:can|could)\s+you\s+)?(?:set|add|make|create|put|give\s+me)\s+(?:up\s+)?(?:me\s+)?a\s+reminder\s+(?<w>(?:(?:at|on|for|tomorrow|tonight|this|next)\b[^,.?!\n]{0,28}?)\s+)?to\s+(?<x>[^,.?!\n]{3,60}?)\s*[.!]*\s*$", Loose),
        PwRemindToZh = new(PwLeadZh + @"(?:帮我|给我|请|麻烦你?)*(?:设|加|定|弄|来|建)(?:置)?(?:一?个|一?条)?(?<w>[^，,。？?！!\n]{2,14}?)的提醒[，,：:\s]*(?<x>[^，,。？?！!\n]{2,24}?)[。！!\s]*$", RegexOptions.CultureInvariant),
        // 「周五上午十点有个会」
        PwMeetingZh = new(PwLeadZh + @"(?:我|我们)?(?<w>[^，,。？?！!\n]{2,16}?)(?:我|我们)?(?:还|也|得|要)?有(?:一?个|一?场)?会(?:议)?(?:要开)?[。！!\s]*$", RegexOptions.CultureInvariant),
        PwPlanWeekZh = new(PwLeadZh + @"(?:你)?(?:能不能|能|可以)?(?:帮我|给我|替我)(?:规划|计划|安排|排)(?:一下|下)?(?<s>这周|这个?星期|这个?礼拜|接下来(?:几天|一周)|这几天|本周)(?:的?(?:学习|时间|复习))?(?:吧|呗|吗)?[。！!？?\s]*$", RegexOptions.CultureInvariant),
        // "mon wed fri at 7pm then", after free days were asked for something
        PwDaysRowEn = new(PwLeadEn + @"(?:(?:let['’]?s\s+(?:do|say|go\s+(?:with|for))|do|say|make\s+it|put\s+it|book\s+it|ok)\s+)?(?:on\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day(?:(?:\s*,\s*(?:and\s+)?|\s+and\s+)(?:mon|tues|wednes|thurs|fri|satur|sun)day)+)\s+(?<h>(?:(?:at|from|around|about)\s+)?\d{1,2}[^,?!\n]{0,20}?)(?:\s+then)?(?:\s+(?:please|pls))?\W*$", Loose),
        PwDaysRowZh = new(PwLeadZh + @"(?:定|安排|放|约|选|排|加)*(?:在|到)?(?<d>(?:周|星期|礼拜)[一二三四五六日天](?:(?:和|、|，|,|跟)(?:(?:周|星期|礼拜)?[一二三四五六日天]))+)(?:的)?(?:都)?(?<h>(?:早上|上午|中午|下午|傍晚|晚上)?[\d一二两三四五六七八九十][^，,。？?！!\n]{0,10}?)(?:吧|好了|就行)?[。！!\s]*$", RegexOptions.CultureInvariant);

    /// <summary>The sentence in the words the rules know, or null.</summary>
    private async Task<(string? Way, bool Whole)> PlainWaysAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length is < 4 or > 140 || WorkNow.BringsText(message)) return (null, false);
        var asTyped = message;
        if (english && PwThing.Match(message) is { Success: true } thing0 && await SlOneAsync(thing0.Groups["x"].Value, ct).ConfigureAwait(false) is { Length: > 1 } called) message = message.Remove(thing0.Groups["x"].Index, thing0.Groups["x"].Length).Insert(thing0.Groups["x"].Index, called);
        // "ok so tuesday is the group thing right": only the name was filled in, and the steps behind read the sentence
        return await WaysAsync(message, english, ct).ConfigureAwait(false) is { } way ? (way, true) : (message != asTyped ? message : null, false);
    }

    /// <summary>The one thing ahead that goes by these words, 「图书馆那本书」 for 「还图书馆的书」 as well; null when there is none or more than one.</summary>
    private async Task<string?> OneThingAsync(string words, CancellationToken ct, bool tasks = false)
    {
        var said = await SaidThingAsync(words, ct).ConfigureAwait(false);
        if (said.Count == 1) return tasks && !said[0].Task ? null : PlannerTools.SplitPlace(said[0].Title).Title.Trim();
        if (said.Count > 1) return null;
        var short_ = words.Any(SearchTerms.IsCjk) ? Regex.Replace(words, "(?:那|这)(?:本|个|份|篇|件|节|场|次)|我的?|的", string.Empty) : Regex.Replace(words, @"^(?:the|my|our|that)\s+|\s+(?:thing|stuff|one)$", string.Empty, Loose);
        if (short_.Length < 2) return null;
        var names = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !tasks || a.Task).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return LooselyCalled(short_, names);
    }

    private async Task<string?> WaysAsync(string message, bool english, CancellationToken ct)
    {
        if ((english ? PwUrgentEn : PwUrgentZh).Match(message) is { Success: true } urgent && await OneThingAsync(urgent.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } near)
            return english ? $"how many days until {near}?" : $"离{near}还有几天";
        if (await NthOfPlanAsync(message, english, ct).ConfigureAwait(false) is { } nth) return nth;
        if (english && PwWeekOfPlanEn.Match(message) is { Success: true } weekOf) return $"what is on in week {weekOf.Groups["n"].Value} of {weekOf.Groups["c"].Value}";
        if (!english && PwOrderZh.Match(message) is { Success: true } order && (await SaidThingAsync(order.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)).Count == 1 && (await SaidThingAsync(order.Groups["y"].Value.Trim(), ct).ConfigureAwait(false)).Count == 1)
            return $"{order.Groups["x"].Value.Trim()}和{order.Groups["y"].Value.Trim()}哪个先";
        if (!english && PwMeetingZh.Match(message) is { Success: true } meeting && SaysDay(meeting.Groups["w"].Value) && HourSaid.IsMatch(meeting.Groups["w"].Value)) return $"{meeting.Groups["w"].Value.Trim()}开会";
        if (!english && PwPlanWeekZh.IsMatch(message)) return "帮我安排这周的学习";
        // the days of the row that lie in the stretch just asked about: "3 times next week", and then "mon wed fri at 7pm"
        if (_wished is var (want, wished) && _turnNo - wished is >= 1 and <= 3 && (english ? PwDaysRowEn : PwDaysRowZh).Match(message) is { Success: true } row)
        {
            var today = FrameClock().Date;
            var days = Regex.Matches(row.Groups["d"].Value, english ? "(?:mon|tues|wednes|thurs|fri|satur|sun)day" : "[一二三四五六日天](?!期)", Loose).Select(m => english ? Array.IndexOf(new[] { "su", "mo", "tu", "we", "th", "fr", "sa" }, m.Value[..2].ToLowerInvariant()) : "日一二三四五六天".IndexOf(m.Value[0]) % 7).Distinct().ToList();
            var stretch = _dayBefore is ({ Days.Count: > 1 } asked, var askedAt) && _turnNo - askedAt <= 3 ? asked.Days : [];
            var on = days.Select(d => stretch.Where(s => (int)s.DayOfWeek == d && s >= today).Select(s => (DateTime?)s).FirstOrDefault() ?? Enumerable.Range(today.DayOfWeek == (DayOfWeek)d ? 7 : 1, 7).Select(i => today.AddDays(i)).First(x => (int)x.DayOfWeek == d)).Order().ToList();
            _wished = null;
            var hour = row.Groups["h"].Value.Trim();
            if (english && !Regex.IsMatch(hour, "^(?:at|from|around|about)\\b", Loose)) hour = "at " + hour;
            return english ? $"add {want} on {string.Join(", ", on.Take(on.Count - 1).Select(d => DayText(d, true)))} and {DayText(on[^1], true)} {hour}" : $"加个日程，{string.Join("、", on.Select(d => DayText(d, false)))}{hour}{want}";
        }

        if ((english ? PwLeadEn1 : PwLeadZh1).Match(message) is { Success: true } lead)
        {
            var of = lead.Groups["x"].Value.Trim();
            return english ? $"remind me {lead.Groups["n"].Value.Trim()} before{(of.Length > 1 && !Regex.IsMatch(of, "^(?:it|that|this)$", Loose) ? " " + of : string.Empty)}" : $"提前{lead.Groups["n"].Value.Trim()}提醒我";
        }

        if (english && PwRemindToEn.Match(message) is { Success: true } toDo1 && (toDo1.Groups["w"].Success || SaysDay(toDo1.Groups["x"].Value) || HourSaid.IsMatch(toDo1.Groups["x"].Value))) return $"remind me to {toDo1.Groups["x"].Value.Trim()} {toDo1.Groups["w"].Value.Trim()}".Trim();
        if (!english && PwRemindToZh.Match(message) is { Success: true } toDoZh && (SaysDay(toDoZh.Groups["w"].Value) || HourSaid.IsMatch(toDoZh.Groups["w"].Value))) return $"{toDoZh.Groups["w"].Value.Trim()}提醒我{toDoZh.Groups["x"].Value.Trim()}";
        if (english && PwBeforeEn.Match(message) is { Success: true } first) return $"add a task: {first.Groups["x"].Value.Trim()}";
        if (!english && PwBeforeZh.Match(message) is { Success: true } firstZh) return $"加个任务：{(firstZh.Groups["v"].Value == "打出来" ? "打印" : firstZh.Groups["v"].Value)}{firstZh.Groups["t"].Value.Trim()}";
        if (english && PwPlanForEn.Match(message) is { Success: true } plan) return $"make a study plan for my {Regex.Replace(plan.Groups["x"].Value.Trim(), "^finals?$", "final", Loose)}";
        if (!english && PwPlanForZh.Match(message) is { Success: true } planZh && !Regex.IsMatch(message, "时间改|改到|几点|哪天")) return $"帮我安排{planZh.Groups["x"].Value.Trim()}的复习";
        if ((english ? PwExamAskEn : PwExamAskZh).Match(message) is { Success: true } both)
            return english ? $"add {(both.Groups["c"].Value + both.Groups["k"].Value).Trim()} {both.Groups["w"].Value.Trim()}. what does the {both.Groups["k"].Value.Trim()} cover?" : $"{both.Groups["w"].Value}加个{both.Groups["k"].Value}。{both.Groups["k"].Value}考什么";
        if ((english ? PwStudyForEn : PwStudyForZh).Match(message) is { Success: true } covers && PlanTable.KindIn(covers.Groups["x"].Value) is { Length: > 1 } && !LecturesThere() && await CaPlanAsync(message, ct).ConfigureAwait(false) is not null)
            return english ? $"what does the {covers.Groups["x"].Value.Trim()} cover?" : $"{covers.Groups["x"].Value.Trim()}考什么";
        if ((english ? PwDidEn : PwDidZh).IsMatch(message) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true } did) return english ? $"Mark {did.Name} as done" : $"{did.Name}做完了";
        if (!english && PwDidThatZh.Match(message) is { Success: true } didThat && await OneThingAsync(didThat.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } doneZh) return $"{doneZh}做完了";
        if ((english ? PwBestEn : PwBestZh).Match(message) is { Success: true } best && PwTimesOver.Replace(best.Groups["x"].Value.Trim(), string.Empty).Trim() is { Length: > 1 } what && !PwInGeneral.IsMatch(what) && !SaysDay(what)
            && (await SaidThingAsync(what, ct).ConfigureAwait(false)).Count == 0)
        {
            what = english ? Regex.Replace(what, @"^(?:get|have|book|do|take)\s+(?=an?\s)|^(?:an?|the|my)\s+", string.Empty, Loose) : WithoutGe(what);
            what = english ? Regex.Replace(what, @"^(?:an?|the|my)\s+", string.Empty, Loose) : what;
            _wished = (what, _turnNo);
            var stretch = Regex.Replace(best.Groups["s"].Value.Trim(), @"^(?:in|during|for|on)\s+", string.Empty, Loose);
            if (stretch.Length > 0) return english ? $"when am i free {stretch}?" : $"{stretch}什么时候有空";
            var from = FrameClock().Date;
            return english ? $"when am I free from {DayText(from, true)} to {DayText(from.AddDays(6), true)}?" : $"{DayText(from, false)}到{DayText(from.AddDays(6), false)}什么时候有空";
        }

        if (english && PwClassOnEn.Match(message) is { Success: true } classOn && SaysDay(classOn.Groups["d"].Value)) return $"what do i have {classOn.Groups["d"].Value.Trim()}?";
        if (english && PwPortalInEn.IsMatch(message)) return "how do I sign in to the portal";
        if (english && PwCallMeEn.IsMatch(message)) return "how do reminders work";
        if ((english ? PwSaidEn : PwSaidZh).IsMatch(message)) return english ? "say that again" : "再说一遍";
        if (english && PwForgetEn.IsMatch(message)) return "undo that";
        return null;
    }

    private static readonly Regex
        PwInWeek = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then|btw|hey)[,\s]+)*(?:what(?:['’]?s|\s+is|\s+are|\s+will\s+be)?(?:\s+(?:happening|on|up|planned|going\s+on|coming\s+up|due|there|covered|to\s+do))?(?:\s+(?:do|will|are|did)\s+we\s+(?:do(?:ing)?|have|cover(?:ing)?|learn(?:ing)?))?\s+(?:in|for|on|during|by)\s+week\s+\d{1,2}|what\s+(?:does|do)\s+week\s+\d{1,2}\s+(?:cover|have)|what\s+about\s+week\s+\d{1,2})\W*$"
            + @"|^(?:那么?|所以|还有|请问|[，,\s])*第\s*(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*周(?:要|会|都)?(?:有|是|讲|学|上|干|做|交|考)(?:些|的)?(?:什么|啥|哪些(?:内容|东西)?)(?:啊|呢|呀)?[？?。\s]*$", Loose);

    /// <summary>What the program answers from the words as they stand, wherever in the talk they come: no model writes them anew first.</summary>
    private bool AsTyped(string said, bool english)
    {
        if (said.Length > 120 || said.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return false;
        if (KnowledgeStore is { } kb && Plans(PaDocuments(kb), kb).Count > 0)
        {
            if ((english ? CaNeedEn : CaNeedZh).Match(said) is { Success: true } need && need.Groups["t"].Success && !Regex.IsMatch(said, @"\bhours?\b|\bdays?\b|小时|几天", Loose)) return true;
            if (PwInWeek.IsMatch(said)) return true;
        }

        if (_neededIn is { } n && _turnNo - n.Turn <= 2 && (english ? PwPossibleEn : PwPossibleZh).IsMatch(said)) return true;
        return SmallSum.Of(said) is not null || SmallSum.Clock(said) is not null || (english ? PwKnowsMeEn : PwKnowsMeZh).IsMatch(said) || (english ? PwWhoAmIEn : PwWhoAmIZh).IsMatch(said) || (english ? PwTrustEn : PwTrustZh).IsMatch(said) || (english ? PwNightEn : PwNightZh).IsMatch(said)
            || (english ? PmoClearEn : PmoClearZh).Match(said) is { Success: true } clear && (clear.Groups["k"].Success || Gate.Pending().Count == 0) || (english ? PmoTimerEn : PmoTimerZh).IsMatch(said) || (english ? PmoNewTalkEn : PmoNewTalkZh).IsMatch(said)
            || (english ? PmoHolidayEn : PmoHolidayZh).Match(said) is { Success: true } feast && Holidays.DayOf(feast.Groups["h"].Value, FrameClock().Date) is not null
            || (english ? PmoFreeEn : PmoFreeZh).IsMatch(said) && PmoNamesApp.IsMatch(said) || (english ? PmoPageEn : PmoPageZh).IsMatch(said) || (english ? PmoOpenEn : PmoOpenZh).IsMatch(said);
    }

    // ---- what the program says itself

    private static readonly Regex
        PwHistory = new(@"\b(?:what\s+happened|who\s+(?:won|was|invented|discovered|wrote|founded)|when\s+(?:was|did|were))\b[^?\n]{0,60}\b(?:1\d{3}|20[01]\d|202[0-5])\b|\bwho\s+(?:invented|discovered|founded|wrote)\b|\b(?:1\d{3}|20[01]\d)年[^？?\n]{0,12}(?:发生|出了|有)(?:了)?(?:什么|啥)|谁(?:发明|发现|创立|建立|写)了?", Loose),
        PwKnowsMeEn = new(PwLeadEn + @"what\s+(?:do|can|did)\s+you\s+(?:already\s+|actually\s+|really\s+)?(?:know|see|store|remember|save|learn)\s+(?:about|of|on)\s+me\W*$", Loose),
        PwKnowsMeZh = new(PwLeadZh + @"(?:你(?:都|现在|到底)?(?:知道|了解|掌握|记得|存了?)(?:我|关于我的?)(?:的)?(?:什么|啥|哪些(?:事情?|信息|资料)?|多少)|关于我你(?:都)?(?:知道|了解)(?:些)?(?:什么|啥|多少))(?:呢|啊|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwNameIsEn = new(@"\b(?:my\s+name\s+is|my\s+name['’]s|(?:you\s+can\s+)?(?:just\s+)?call\s+me|i\s+go\s+by)\s+(?<n>[A-Za-z][A-Za-z'’\-]{0,19}(?:\s+[A-Z][A-Za-z'’\-]{0,19}){0,2})\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        PwNameIsZh = new(@"(?:我(?:的名字)?(?:叫|是叫)|我的名字是|(?:你)?(?:可以)?叫我)(?:做)?(?<n>[\u4e00-\u9fffA-Za-z·]{1,8}?)(?:吧|就行|就好|哦|啊|呀)?(?=$|[，,。！!\s])", RegexOptions.CultureInvariant),
        PwWhoAmIEn = new(PwLeadEn + @"(?:(?:do\s+you\s+(?:know|remember)\s+)?what(?:['’]?s|\s+is|\s+was)?\s+my\s+name(?:\s+is)?|who\s+am\s+i)(?:\s+(?:again|then))?\W*$", Loose),
        PwWhoAmIZh = new(PwLeadZh + @"(?:你(?:还)?(?:记得|知道))?(?:我(?:的名字)?(?:叫|是)(?:什么|啥)(?:名字?|来着)?|我是谁|我叫啥(?:来着)?)(?:吗|呀|啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwTrustEn = new(PwLeadEn + @"(?:can|should|could)\s+i\s+(?:really\s+)?(?:trust|believe|rely\s+on|depend\s+on)\s+(?:you|your\s+answers?|what\s+you\s+(?:say|tell\s+me|write)|this|the\s+answers?)\W*$|" + PwLeadEn + @"(?:are|is)\s+(?:you|your\s+answers?|what\s+you\s+(?:say|tell\s+me))\s+(?:always\s+|really\s+|100%\s+)?(?:right|correct|accurate|reliable|true)\W*$|" + PwLeadEn + @"(?:can|do)\s+you\s+(?:ever\s+)?(?:make\s+mistakes|get\s+(?:it|things)\s+wrong)\W*$", Loose),
        PwTrustZh = new(PwLeadZh + @"(?:你(?:的回答|说的(?:话)?|答的|的答案|给的答案)?(?:都|一定|真的?|到底)?(?:靠谱|可靠|准|准确|对|正确|可信)(?:吗|么|不)|(?:我)?(?:能|可以)(?:相信|信任|信)你(?:的回答|说的(?:话)?|的答案)?(?:吗|么)|你会(?:不会)?(?:出错|答错|搞错|说错|犯错)(?:吗|么)?)(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwPossibleEn = new(PwLeadEn + @"(?:is|would|will)\s+(?:that|it|this)\s+(?:be\s+)?(?:even\s+|still\s+|at\s+all\s+|really\s+|actually\s+)*(?:possible|doable|realistic|reachable|achievable|feasible)(?:\s+(?:at\s+all|though|or\s+not|for\s+me))?\W*$|" + PwLeadEn + @"can\s+i\s+(?:even\s+|still\s+|really\s+|actually\s+)*(?:do|make|get|reach|manage)\s+(?:that|it)\W*$|" + PwLeadEn + @"do\s+i\s+(?:still\s+)?have\s+a\s+chance\W*$", Loose),
        PwPossibleZh = new(PwLeadZh + @"(?:这|这个|那)?(?:还)?(?:有(?:没有)?(?:可能|希望|戏|机会|救)|可能|做得到|考得到|拿得到|够得着|达得到|现实)(?:吗|么|嘛|不)?[？?。\s]*$", RegexOptions.CultureInvariant),
        PwNightEn = new(@"^\W*(?:ok(?:ay)?[,\s]+)?(?:good\s?night|night\s+night|gn)(?:\s+(?:then|now|everyone|cogni\w*))?\W*$", Loose),
        PwNightZh = new(@"^\W*(?:好的?[，,\s]*)?(?:晚安|睡了|我睡了|我先睡了|去睡了|我去睡了)(?:啊|呀|哦|啦|咯)?\W*$", RegexOptions.CultureInvariant);

    /// <summary>What was needed in one part for a total, as it was last worked out: "is that even possible" is asked of it.</summary>
    private (int Turn, double Target, (string Name, double Share) Part, double Have, double Open)? _neededIn;

    private ChatReply? PlainWaysTold(string message)
    {
        if (message.Length is < 2 or > 90 || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        if (_neededIn is { } n && _turnNo - n.Turn is >= 1 and <= 2 && (english ? PwPossibleEn : PwPossibleZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T370(n.Target, n.Part, n.Have, n.Open)), "plain-plan");
        if ((english ? PwKnowsMeEn : PwKnowsMeZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T371()), "small-talk");
        if ((english ? PwWhoAmIEn : PwWhoAmIZh).IsMatch(message))
        {
            string? name = null;
            lock (_turns)
                foreach (var t in Told().Reverse())
                    if ((PwNameIsEn.Match(t.Question) is { Success: true } en ? en : PwNameIsZh.Match(t.Question)) is { Success: true } said && !Regex.IsMatch(said.Groups["n"].Value, "什么|啥|^(?:when|if|a|the|back|later|at|in|on|to)$", Loose)) { name = said.Groups["n"].Value.Trim(); break; }
            return Program(message, FrameReply(FrameMessages.T372(name)), "small-talk");
        }

        if ((english ? PwTrustEn : PwTrustZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T373()), "small-talk");
        if ((english ? PwNightEn : PwNightZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T374()), "small-talk");
        return null;
    }
}

public static partial class FrameMessages
{
    /// <summary>"is that even possible", after what is needed in the final for a total.</summary>
    public static string T370(double target, (string Name, double Share) part, double have, double open)
    {
        static string N(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);
        var best = (target - have - open) / part.Share * 100;
        var most = have + open + part.Share;
        string last = PromptLanguage.A("这是算出来的，以老师说的为准。", "This is worked out from the plan: your lecturer's figure is the one that counts.", "Ini hasil kiraan; angka pensyarah anda yang muktamad.");
        last = PromptLanguage.A(last, " " + last, " " + last);
        if (best > 100) return PromptLanguage.A($"到不了：别的几项都拿满、{part.Name}也考满分，总评最多 {N(most)} 分。", $"No: with full marks everywhere, the final total is {N(most)} at most.", $"Tidak: walaupun semua markah penuh, jumlahnya paling tinggi {N(most)}.") + last;
        var need = best <= 0 ? 0 : Math.Ceiling(best * 10 - 1e-9) / 10;
        return open > 0
            ? PromptLanguage.A($"有可能：别的几项（共占 {N(open)}%）都拿满的话，{part.Name}考 {N(need)} 分就到 {N(target)}。别的拿得少，{part.Name}就要考得更高。", $"Yes: with full marks on the other parts ({N(open)}% together), {N(need)} in the {part.Name} is enough for {N(target)}. With fewer marks there, you need more in the {part.Name}.",
                $"Ya: dengan markah penuh dalam bahagian lain ({N(open)}%), {N(need)} dalam {part.Name} mencukupi untuk {N(target)}.") + last
            : PromptLanguage.A($"有可能：{part.Name}考 {N(need)} 分就到 {N(target)}。", $"Yes: {N(need)} in the {part.Name} is enough for {N(target)}.", $"Ya: {N(need)} dalam {part.Name} mencukupi untuk {N(target)}.") + last;
    }

    /// <summary>"what do you know about me".</summary>
    public static string T371() => PromptLanguage.A("我知道的都在这台电脑上：你的日历、任务、导入的资料、你打开读取以后的学校邮件和学习门户，还有我们聊过的话。别的我不知道。这些在哪、怎么删，问「我的资料存在哪里」。",
        "What I know is on this computer: your calendar, your tasks, the files you imported, your school mail and the portal once you turned them on, and what we have talked about. I know nothing else about you. To see where it is kept, ask \"where is my data stored\".",
        "Apa yang saya tahu ada pada komputer ini: kalendar, tugas, fail yang anda import, mel sekolah dan portal selepas anda menghidupkannya, serta perbualan kita. Selain itu saya tidak tahu.");

    public static string T372(string? name) => name is { Length: > 0 }
        ? PromptLanguage.A($"你说过你叫{name}。", $"You told me your name is {name}.", $"Anda beritahu saya nama anda {name}.")
        : PromptLanguage.A("你还没有告诉我你叫什么。", "You haven't told me your name in this conversation.", "Anda belum beritahu saya nama anda.");

    /// <summary>"can i trust your answers".</summary>
    public static string T373() => PromptLanguage.A("日历、任务和资料里的内容，我照原样说，后面有出处，可以点开核对。算出来的数会写明是算的。模型自己写的话可能有错，重要的事请看原文，或者问老师。",
        "What comes from your calendar, tasks and files is told as it stands there, with its source, so you can check it. A figure I worked out is marked as worked out. What the model writes by itself can be wrong: for anything important, look at the original or ask your lecturer.",
        "Isi kalendar, tugas dan fail anda diberitahu seperti asalnya, dengan sumbernya. Angka yang dikira ditandakan. Apa yang ditulis model sendiri boleh salah: semak yang asal atau tanya pensyarah anda.");

    public static string T374() => PromptLanguage.A("晚安，早点休息。", "Good night. Sleep well.", "Selamat malam.");
}
