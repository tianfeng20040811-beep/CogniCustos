using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

// 12-28, the same 517 practice sentences with the small model: what it heard otherwise than it was said. Where the student's own words say it plainly, they put the
// reading right before it is looked at: "half eight" is the hour and not the eight that stands there already, 「结束也跟着挪」 moves the end along and sets no other one.

public static partial class FrameMessages
{
    /// <summary>12-28: a card that ticks a task waits already.</summary>
    /// <summary>Asked when a thing is that stands nowhere.</summary>
    public static string T465(string thing) => PromptLanguage.A($"日历、任务和待确认里都没有「{thing}」。", $"There is no \"{thing}\" in your calendar, your tasks or under To confirm.", $"Tiada \"{thing}\" dalam kalendar atau tugas anda, atau di Pengesahan.");
    public static string T464() => PromptLanguage.A($"这条还在等你确认：点卡片上的「{InterfaceNames.Confirm}」才标成完成。", $"Still waiting: click \"{InterfaceNames.Confirm}\" on the card to mark it as done.", $"Masih menunggu: klik \"{InterfaceNames.Confirm}\" pada kad untuk menandakannya selesai.");
}

public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        FwClash = new(@"^(?:does\s+|is\s+)?(?:the\s+|my\s+)?(?<x>[^,.?!]{2,40}?)\s+(?:clash(?:es|ing)?|conflict(?:s|ing)?|overlap(?:s|ping)?)(?:\s+(?:or\s+not|or\s+what|anot|ah|with\s+(?:any\w*|sth|something)))?\W*$|^(?<x>[^，,。？?]{2,12}?)(?:会不会|有没有|会|有)?(?:撞车?|冲突|重叠)(?:了|到)?(?:吗|没有?|不|么|啥|什么)?\W*$", Loose),
        FwNextDue = new(@"^下一?[个件项]?(?:事|任务)?(?:是)?(?:什么|啥)?(?:要交|截止|到期)(?:的)?(?:是)?(?:什么|啥)?[？?。]?$|^最(?:早|近)(?:要交|截止)(?:的)?是(?:什么|啥)[？?。]?$|^what\s+is\s+due\s+(?:next|first)\??$", Loose),
        FwOfTasks = new(@"交|截止|作业|任务|到期|要做|待办|急|赶|\burgent\b|\bdue\b|\bd[aeio]{1,2}d\w*\b|\bhand|\bsubmi|\btasks?\b|\bassignments?\b|\bto-?\s?do\b|\bhomework\b", Loose),
        FwNextOf = new(@"下一?[个件项](?:事|安排|日程|活动)|接下来|\bnext\s+(?:thing|event|one|item|appointment|entry|plan)\b|\bwhat(?:['’]?s|\s+is|\s+comes)?\s+next\b|\bnext\s+(?:up|on\s+my)\b|\bcoming\s+up\b", Loose),
        FwEndToo = new(@"结束(?:时间|的时间)?(?:也|都)(?:跟着|一起|一块|同样)?(?:往后|往前)?(?:挪|移|推|改|顺延|调|延|提前)|\b(?:the\s+)?(?:end|finish)\w*\b.{0,14}\b(?:too|also|as\s+well|with\s+it|the\s+same\s+amount)\b", Loose),
        FwSetsEnd = new(@"^把?(?<x>[^，,。]+?)的?结束时间改[到成为](?<h>[^，,。]+?)。?$|^(?:Make|Move|Set)\s+(?<x>.+?)\s+(?:end|finish)\s+(?:at\s+)?(?<h>.+?)\.?$", Loose),
        FwStartsAt = new(@"(?:提前|推迟|改|挪|提早)?(?:到)?(?<h>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)?(?:\d{1,2}|[一二三四五六七八九十两]{1,3})(?:[点點](?:半|[一三]刻|(?:\d{1,2}|[一二三四五六七八九十]{1,3})分?)?|[:：]\d\d))(?:就)?开始|\bstart(?:s|ing)?\s+(?:at\s+|from\s+)(?<h>\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b)?)", Loose),
        FwNotDone = new(@"^把?(?<x>[^，,。]+?)(?:还没(?:有)?|没有?)(?:做|写|交|弄|完成|还|买|标)(?:完|好|成完成)?(?:了)?。?$|^(?<x>.+?)\s+is\s+not\s+(?:yet\s+)?(?:done|finished|complete)(?:\s+yet)?\.?$", Loose),
        FwDrops = new(@"^Drop\s+(?:the\s+)?card\s+(?:for\s+|of\s+)?(?<x>.+?)\.?$|^不要(?<x>.+?)(?:这张|那张|的)?卡片?了?。?$", Loose),
        FwDays = new(@"(?<n>两|三|四|五|几|[2-5])天(?:之)?(?:内|以内)?截止", Loose),
        FwLate = new(@"\s+(?:till?|until|to)\s+(?:very\s+|quite\s+|so\s+)?late\b|[，,]?(?:一直)?(?:到|玩到|弄到)(?:很|好)晚", Loose),
        FwBook = new(@"^(?<a>Add\s+)book\s+(?!(?:club|fair|report|review|return|store|shop|launch|reading|exchange)\b)(?=\S)", Loose), FwBooks = new(@"^\W*(?:(?:can|could)\s+(?:you|u)\s+|pls\s+|please\s+|ok\s+|then\s+)*book\b", Loose),
        FwNoDate = new(@"没有?(?:什么)?(?:具体|固定|特定|明确)的?(?:日子|日期|时间|期限|哪天)|\bno\s+(?:rush|hurry)\b|\bno\s+(?:particular|specific|fixed|set|certain|real)?\s*(?:due\s+)?(?:date|day|deadline)\b|\bwhenever\b|不急|不赶|没(?:有)?(?:什么)?(?:具体的?|固定的?|明确的?)?(?:期限|截止|日期|时限)|不限(?:时间|期限|日期)|无期限|\bany\s*time\b(?!\s+(?:before|after|between|on|from|this|next|tomorrow|today|tonight|now|soon))|什么时候都行|哪天都行|不着急|想起来(?:再|就)|有空(?:再|就)|\bnot\s+urgent\b", Loose),
        FwDue = new(@"[,，]?\s*(?:\bdue\s+[^,.]+?|[^，,。:：]{1,14}截止)(?=\s*[.。]?\s*$)", Loose),
        FwLeaves = new(@"[点點半刻\d](?:钟|分)?(?:就|要|得|先|再|才)*(?:走|撤|溜|回家|离开|闪)(?:人)?(?:了|吧|啊|啦)?\W*$|\b(?:leave|leaving|head(?:ing)?\s+(?:out|off|home)|go(?:ing)?\s+home|be\s+out|(?:i['’]?m|im|we['’]?re)\s+out)\s+(?:at|by)\b", Loose),
        FwMarks = new("^把(?<x>.{2,40}?)(?:标记|标|记|算|设|改)(?:成|为|作)?(?:是)?(?:已经?)?(?:完成|做完|搞定)(?:了)?[。.]?$", Loose),
        FwFromFor = new(@"\bfrom\s+(?<h>\d{1,2}(?:[:.]\d\d)?)\s*(?<half>in\s+the\s+(?<w>morning|afternoon|evening)|[ap]\.?m\.?)?,?\s+(?:for\s+)?(?<n>\d+(?:\.\d+)?|half\s+an|an?|one|two|three|four)\s*(?<u>hours?|hrs?|minutes?|mins?)(?:\s+long)?\.?$", Loose),
        FwWhichWeeks = new(@"(?<x>期末考试|期中考试|期末考?|期中考?|小测\s*[一二三四\d]?|测验\s*[一二三四\d]?|小考\s*[一二三四\d]?)(?:要|会|都|是)*(?:考|包括|覆盖)?(?:的)?(?:是)?哪几?周", Loose),
        FwDayHour = new("(?<=(?:周|星期|礼拜)[一二三四五六日天])(?=[一二两三四五六七八九十]{1,3}[点點])", Loose),
        // answers and remarks of everyday talk (12-28, from two more writers)
        FwNoDayNow = new(@"\b(?:any\s*time|some\s*time|some\s?day|eventually|whenever|dunno|idk|no\s+idea|not\s+sure|does\s*n[o'’]?t\s+matter)\b|随便|都行|都可以|无所谓|说不准|没定|再说", Loose),
        FwKeepSo = new(@"^\W*(?:(?:那|好|嗯|行|ok(?:ay)?|then|so|well|just)[，,\s]*)*(?:就)?(?:先)?(?:这样|这么)(?:先)?(?:记|放|留|写)(?:着|下来?)?(?:吧|就行|就好)?\W*$|^\W*(?:(?:ok(?:ay)?|well|just|no|nah)[,\s]+)*(?:just\s+)?(?:note|leave|keep|write)\s+(?:it|that)(?:\s+down)?(?:\s+(?:like\s+that|as\s+(?:it\s+)?is|for\s+now|then))?\W*$", Loose),
        FwToNote = new(@"\bjust\s+(?:make\s+a\s+)?note\b|\bnote\s+(?:that|down|it)\b|\bmake\s+a\s+note\b|\b(?:jot|write)\s+(?:it|that|this)?\s*down\b|\bjot\b|记一下|记下来?|记着|记个|备注|注记|标注|标记一下|写上|写进", Loose),
        FwToTick = new(@"\b(?:mark|tick|check|cross)\s+(?:(?:it|that|this|them)\s+)?(?:as\s+)?(?:done|off|complete\w*|finished)\b|标(?:成|为|记)?(?:完成|做完)|打(?:个)?[勾钩]|划掉|勾掉", Loose),
        FwNoTick = new(@"\b(?:do\s*n[o'’]?t|dont|do\s+not|no\s+need\s+to|not)\s+(?:any\s*how\s+)?(?:tick|mark|check|cross)\b|(?:先)?(?:别|不要|不用|先不)(?:急着|着急)?(?:给我|帮我)?(?:打[勾钩]|勾|划掉|标(?:成|为)?完成|标)", Loose),
        FwGoes = new(@"\b(?:i['’]?ll|i\s+will|i['’]?m|i\s+am|we['’]?ll|we\s+will)\s+(?:(?:still|just|probably|gonna|actually|definitely|def)\s+)*(?:go(?:ing)?|be\s+there|attend|make\s+it|show\s+up)\b(?!\s+(?:to\s+)?(?:cancel|skip|miss|delete|bail))|(?:还是|我|就|会|要)去(?:吧|的|了|好了)?\W*$", Loose),
        FwDropWord = new(@"\b(?:cancel\w*|delet\w*|remov\w*|drop\w*|scrap\w*|skip\w*|take\s+(?:it|that)\s+off|called\s+off|not\s+going|can\s*n[o'’]?t|won['’]?t)\b|取消|删|去掉|不去|不用去|退掉", Loose),
        FwButNot = new(@"\b(?:but|just|only|still|and)\b[^.?!]{0,16}?\b(?:have\s*n[o'’]?t|havent|has\s*n[o'’]?t|hasnt|did\s*n[o'’]?t|not\s+yet|yet\s+to|need\s+to|needs\s+to|have\s+to|gotta|got\s+to)\s+(?:yet\s+)?(?:be\s+)?(?:post|send|sent|submit|hand|print|pay|paid|upload|sign|return|mail|email|check|proof|drop|deliver|finish)\w*(?:\s+(?:it|them|that|in|off|out|yet|though))*\W*$|(?:还)?没(?:有)?(?:寄|交|发|打印|付|签|上传|提交|检查|改|给|拿|送)(?:出去|上去|呢|啊|它)?\W*$", Loose),
        FwUrgent = new(@"最(?:紧急|急|赶|要紧)|\bmost\s+urgent\b|\bwhat\s*(?:['’]?s|\s+is)\s+(?:the\s+)?next\s+(?:on|in)\s+(?:the|my)\s+(?:to-?\s?do\s+)?list\b|\bwhat\s*(?:['’]?s|\s+is)\s+(?:the\s+)?(?:most\s+)?(?:urgent|pressing)\b", Loose),
        FwWithIt = new(@"^(?:那|所以|但|诶|咦|哎)?(?<x>[^，,。？?]{2,12}?)(?:会不会|会|是不是|有没有)?(?:跟|和|与)(?:它|这个|那个|这|那)(?:会不会|有没有|会|有)?(?:撞车?|冲突|重叠)(?:了|到|吗|么|没有?|不)*\W*$|^(?:(?:and|so|but|then|ok|wait)\s+)*(?:does|will|would|is)\s+(?:the\s+|my\s+)?(?<x>[^,.?!]{2,40}?)\s+(?:clash|conflict|overlap)\w*\s+with\s+(?:it|that|this)\W*$", Loose),
        FwHits = new(@"\b(?:anything|something|sth)\b[^,.?!]{0,16}\b(?:clash|conflict|overlap)\w*\s+with\s+(?:the\s+|my\s+)?(?<x>[^,.?!]{2,40}?)(?:\s+(?:on|at)\s+[^,.?!]{2,20})?\W*$|(?:有没有|有什么|有啥)(?:事|东西|安排)?(?:跟|和|与)(?<x>[^，,。？?]{2,12}?)(?:撞|冲突|重叠)", Loose),
        FwAfraid = new(@"怕(?:我)?(?:自己)?(?:会|又|到时候)?(?:忘|漏)(?:记|了|掉|带)?(?<w>[^，,。！!]{2,16})|\b(?:scared|afraid|worried)\s+(?:that\s+)?(?:i['’]?ll|i\s+will|i\s+might|of)\s+forget(?:ting)?\s+(?<w>[^,.!?]{2,40})", Loose),
        FwOfNote = new(@"^(?<x>.+?)(?:开始)?(?:之前|前|的?时候|时|那天)(?:要|记得|提醒我?)*(?<w>(?:问|带|拿|说|讲|交|给|买|看|填|准备).{1,24}?)。?$", RegexOptions.CultureInvariant),
        FwPart = new(@"\b(?<e>morning|afternoon|evening|night)(?:-?ish)?\b|(?<z>早上|上午|中午|下午|傍晚|晚上)", Loose),
        FwFromTo = new(@"\s+(?:from|at)\s+\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?(?:\s*(?:to|until|till|-|–)\s*\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)?(?=[\s,.]|$)", Loose),
        FwForMe = new(@"^\W*(?:(?:那|好|麻烦|请|嗯)(?:你)?[，,\s]*)*(?:帮我|给我|替我)(?:改|挪|换|调)(?:一下)?(?:日子|日期|时间|它|这个|那个)?(?:吧|呗|哈|就行)?\W*$|^\W*(?:(?:ok(?:ay)?|yes|yeah|please|pls|then|can\s+you|could\s+you)[,\s]+)*(?:change|move|update|shift)\s+(?:it|that|the\s+(?:date|day|time|deadline))(?:\s+(?:for\s+me|then|please|pls))*\W*$", Loose),
        FwLetBe = new(@"^\W*(?:(?:那|我|你|就|好|嗯|哦|唉|哎|ok(?:ay)?|no+|nah|hmm+|actually|oh|well|so|then|sorry|wait)[，,.。!！\s]*)*(?:算了|不(?:用|要|必)?(?:再)?(?:改|动|换|挪)了?(?=\W|$)|(?:就)?别(?:再)?(?:改|动|换|挪)(?:了|它)?(?=\W|$)|先不(?:改|动|换)|never\s*mind|nvm\b|forget\s+(?:it|that)|leave\s+it\b|keep\s+it\b|do\s*n[o'’]?t\s+(?:change|move|bother)|no\s+need\b)|[,，。\s](?:(?:so|just|then|就|那就|还是)\s*)?(?:leave\s+it|never\s*mind|forget\s+it|do\s*n[o'’]?t\s+(?:move|change)\s+it|算了|不改了|别改了|别动了?|不动了?|不换了)\W*$", Loose),
        FwAsksTo = new(@"改到(?:什么时候|几点|哪天|早上几点|[上下中]午几点|晚上几点|傍晚几点|凌晨几点)|(?:to\s+(?:when|what)|what\s+(?:time|day|hour)|which\s+(?:day|hour))[^.?!]*\?", Loose),
        FwAfterLet = new(@"改(?:到|成|为)|挪到|换到|推到|\b(?:move|make|set|put|change)\s+(?:it|that)\s+(?:to|for)\b", Loose),
        FwTill = new(@"^\W*(?:(?:那|就|嗯|好|大概|差不多|应该|会|ok(?:ay)?|maybe|probably|say|about|so)[，,\s]*)*(?:到|玩到|搞到|弄到|一直到|till|til|until)\s*(?<h>[^，,。]{2,8}?)(?:吧|左右|结束|就好|就行|probably|i\s+think)?\W*$", Loose),
        FwWhichSure = new(@"\b(?:not\s+sure|dunno|do\s*n[o'’]?t\s+know|no\s+idea|undecided)\s+(?:which|what|when|if|whether|where|who|how)\b|不(?:确定|知道|清楚)(?:是)?(?:哪|什么|几|谁|去不去|要不要)|没想好", Loose),
        FwCanMove = new(@"(?:能不能|可不可以|能否|可以|能)[^，,。？?]{0,10}(?:提前|推迟|延后|延|改|挪|移|换|调)到|(?:提前|推迟|延后|延|改|挪|移|换|调)到[^，,。？?]{1,10}(?:吗|么|行不行|可以吗|好吗|[？?])", Loose),
        FwFeast = new(@"(?:新年|元旦)(?:那|当|这)(?:天|日)(?!的)|\b(?:on\s+)?new\s+year['’]?s\s+day\b(?!\s+(?:dinner|lunch|party|brunch|dip|swim|walk))", Loose),
        FwBesideDay = new(@"\b(?:before|after|during|until|till)\s+(?:the\s+|my\s+)?(?<x>[^,.?!]{2,40}?)\s+(?<d>on\s+(?:mon|tue|tues|wed|weds|thu|thur|thurs|fri|sat|sun)(?:day|nesday|sday|rsday|urday)?)\b|(?<!到|至|成|为|下|上|去)(?<d>(?:周|星期|礼拜)[一二三四五六日天])(?:早上|上午|中午|下午|晚上)?(?:的)?(?<x>[^，,。？?的]{2,12}?)(?:之前|之后|以前|以后|前|后)", Loose),
        FwWhenIs = new(@"^(?:When\s+is|Is)\s+(?:the\s+|my\s+)?(?<x>.+?)(?:\s+(?:still\s+)?(?:in\s+my\s+calendar|on))?\??$|^(?<x>.+?)(?:是什么时候|是哪天|是几点|还在吗|还在不在)[？?]?$", Loose),
        FwToDoEn = new(@"^\W*(?:(?:jot\s+down|note\s+down|write\s+down|put\s+down|to-?\s?do|oh|and|also|plus|ok(?:ay)?|so|then|hmm+|um+|right|wait|quick\s+one|new\s+one|next)[,:.\s]+){0,3}(?<t>(?:buy|get|grab|pick\s+up|pay|send|email|call|ring|text|print|return|submit|hand\s+in|finish|book|fix|clean|renew|wash|water|order|post|charge|pack|check|read|write|reply|draft|sign|bring|drop\s+off|collect|reset|update|install|download|upload|scan|register|apply|top\s+up|feed|sort\s+out|look\s+up|prepare|practi[sc]e|revise|study|learn|cook|make|tidy|cancel\s+my)\s+(?!it\b|that\b|them\b|this\b|sure\b|up\b)[^?!\n]{2,50}?)\W*$", Loose),
        FwToDoZh = new(@"^\W*(?:(?:哦|还有|对了|另外|嗯|啊|再|然后)[，,\s]*){0,3}(?<t>(?:买|交|还|寄|取|拿|领|付|缴|发|写|打印|打电话|给|回|订|预约|约|洗|修|换|办|续|整理|复习|看|读|背|准备|收拾|打扫|喂|浇|报名|填|签|上传|下载|备份|充|退|做|洗|晒|扔|借)[^，,。？?！!\n吗么呢吧了过]{1,18})\W*$", RegexOptions.CultureInvariant),
        FwLateBy = new(@"\b(?<n>a|one|two|three|[1-3])\s+days?\s+late\b|(?:晚|迟)(?<n>[一两二三1-3])天(?:交|给|再交)?", Loose),
        // "call the bank", 「给房东打电话」: something to do, and nobody asks the program to ring them
        FwCalls = new(@"^\W*(?:(?:oh|and|also|then|ok(?:ay)?)[,\s]+)*(?:call|ring|phone|email|text|order|book)\s+(?!me\b|it\b|that\b)[^?!\n]{2,40}$|^(?:(?:还有|对了|哦|再)[，,\s]*)*(?:给[^，,。？?]{1,8}(?:打|回)(?:个)?电话|打电话给[^，,。？?]{1,10})[^？?]{0,12}$", Loose),
        FwStillOn = new(@"^\W*(?:(?:so|and|wait|ok(?:ay)?|hey|btw)[,\s]+)*(?:is|are)\s+(?:the\s+|my\s+|that\s+)?(?<x>[^,.?!]{3,40}?)\s+still\s+(?:on|happening|there|going\s+ahead|in\s+(?:my|the)\s+calendar|scheduled)\W*$|^(?:那|所以|诶|哎)?(?<x>[^，,。？?]{2,14}?)(?:还在)(?:不在|没有|吗|么|日历里吗|日历上吗)?\W*$", Loose),
        FwOfProgram = new(@"之前|以前|以后|之后|原来|关[了掉]|打开|聊|对话|记录|资料|文件|笔记|数据|录音|设置|程序|软件|电脑|手机|邮|卡片|待确认|撤销|恢复|网|链接|密码|\b(?:apps?|programs?|chats?|files?|notes?|data|history|settings?|messages?|e?-?mails?|cards?|recordings?|reminders?|wi-?fi|internet|password|undo|offline)\b", Loose),
        FwOfCourse = new(@"^(?:it|that|this|there|he|she|they|everything|anything)\b|[它他她]|考试|小测|期[末中]|作业|课$|假|\b(?:exam|final|test|quiz|midterm|mid-term|assignment|class|lecture|holiday|break|week|semester|term|deadline|due)s?\b", Loose),
        FwDoIt = new(@"\b(?:i['’]?ll|i\s+will|i['’]?m\s+(?:gonna|going\s+to)|gonna)\s+(?:do|finish|get\s+to|sort|handle)\s+(?:it|that|them)\b|(?:明天|后天|周.|星期.)(?:就|再|会|去)?(?:做|弄|搞|写|去)", Loose),
        FwQuarter = new(@"(?<h>二十[一二三四]?|十[一二三四五六七八九]?|[零一二两三四五六七八九]|\d{1,2})[点點](?<q>十五|二十五?|三十五?|四十五?|五十五?|[1-5][05])(?:分)?\s*(?:到|至|[-–—~])\s*(?<h2>二十[一二三四]?|十[一二三四五六七八九]?|[一二两三四五六七八九]|\d{1,2})(?:[点點](?<q2>半|一刻|三刻|十五|二十五?|三十五?|四十五?|五十五?|[1-5][05])?(?:分|钟)?|[:：](?<q2>[0-5]\d))", RegexOptions.CultureInvariant),
        FwAlso = new(@"\b(?:also|too|again|as\s+well)\W*$|(?:也|还)(?:是)?(?:一样|照旧|同样|来|去|有|打|上|练|安排)(?:一次|一场)?(?:的|吧|哈|哦)?\W*$|^(?:same\s+as\s+(?:last\s+time|usual|always|this\s+week)|跟(?:上次|这周|平时)一样)", Loose),
        FwShort = new(@"坐不|待不|呆不|撑不|受不了|太久|太长|早点?走|早些走|先走|先撤|提前走|\bcan\s?(?:no|['’]?)t\s+(?:stay|sit)|\bcant\s+(?:stay|sit)|\btoo\s+long\b|\bonly\s+stay|\bleav\w+\s+early\b|\bnot\s+staying\b", Loose),
        FwEndsAt = new(@"\b(?:ends?|ending|finish(?:es|ing)?|done|over|until|till?|closes?)\s+(?:is\s+|at\s+|by\s+|still\s+|around\s+)*(?:\d|noon|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|half|quarter)|结束(?:时间)?(?:还是|还|就|是|在|到|仍|仍是)*\s*(?:[早上中下晚]\S)?[\d一二两三四五六七八九十]+[点點:：]|[点點:：](?:半|\d{1,2}|[一三]刻)?(?:分)?(?:还是|还|就|才|照样)?(?:结束|完|散)", Loose),
        FwGoneBefore = new(@"(?:\d+|half|an?|one|two|three|a\s+few|couple)\s*(?:and\s+a\s+half\s+)?(?:an?\s+)?(?:min(?:ute)?s?|hours?|hrs?|h)\s+(?:before|earlier|ahead)\b|(?:分钟|小时|钟头|刻钟)(?:之?前|以前)", Loose),
        FwFinish = new(@"\b(?:finish|complete|get\s+(?:it|that)\s+done|do\s+it|hand\s+it\s+in|submit)\b|做完|写完|搞定|弄完|交掉", Loose), FwPutsOff = new(@"\b(?:put\s+off|push|postpone|delay|later|extend|move|instead|after)\b|推|延|往后|晚|拖|改", Loose),
        FwToDay = new(@"^(?:把(?<x>[^，,。]+?)改到|Move\s+(?<x>.+?)\s+to\s+)(?<d>[^，,。]+?)[.。]?$", Loose),
        FwPlainMove = new(@"^(?:把|那个?)?(?<x>[^，,。把]{2,14}?)(?:改|挪|移|换|调)(?:到|成|至)(?<d>[^，,。]{2,8}?)(?:的?(?:同一(?:个)?时间|同样的?时间|同个时间|老时间|原来的时间)|[，,]\s*时间不变)?[。!！]?$|^(?:(?:pls|please|can\s+(?:you|u))\s+)?(?:move|shift|push|change|reschedule)\s+(?:the\s+|my\s+)?(?<x>[^,.]{3,40}?)\s+to\s+(?<d>[^,.]{3,20}?)(?:\s*,?\s*(?:at\s+the\s+)?same\s+(?:time|hour))?\W*$", Loose),
        FwAsksFree = new(@"^(?:so\s+|and\s+|then\s+|ok\s+|wait\s+)*(?:am\s+i|are\s+we)\s+free\b[^,.;]*$|^[^，,。？?]{0,14}(?:有空|空)(?:不(?:空)?|吗|么|没有?|嘛|吧)[？?]?$", Loose),
        FwAsWas = new(@"^\W*(?:(?:actually|ok(?:ay)?|no+|nah|nope|hmm+|wait|sorry|pls|please|just|then|oh|ugh|yeah)[,.!\s]+)*(?:leave|keep|put)\s+(?:it|that|them)(?:\s+back)?\s+(?:exactly\s+)?(?:how|as|the\s+way|like|where)\s+(?:it|that|they)\s+(?:was|is|were|are)\b|^\W*(?:(?:算了|哎|唉|不|不了|还是|那|好|嗯|啊)[，,。\s]*)*(?:就|还是|保持)?(?:照|按)?原来(?:的|那)(?:样|时间)?(?:吧|好了)?(?=\W|$)", Loose),
        FwIfFree = new(@"(?:不撞|不冲突|没冲突|没有?撞|不重叠|没别的事?|那时候?有空)(?:的话)?(?:你)?(?:就|那就)(?:直接)?(?:改|挪|换|这样|定|写)|\bif\s+(?:it|that|nothing|there)\s*(?:does\s?n[o'’]?t|do(?:es)?\s+not|is\s+no|clash(?:es)?|is\s+free|['’]s\s+(?:no|free))[^,.]{0,20}?[,\s]+(?:then\s+)?(?:just\s+)?(?:change|move|do|write|shift)\s+it\b|\bif\s+no\s+clash", Loose),
        FwEnough = new(@"^(?:那|这|所以|所以说)?(?:够不够|够)(?:我们?)?(?:去|跑|走|逛|吃|睡|做|写|洗|回|看|打|买)[^，,。？?]{1,12}(?:吗|么|不|吧)?[？?]?$|^(?:so\s+|and\s+)?(?:is\s+(?:that|it)\s+)?enough\s+(?:time\s+)?(?:for\s+|to\s+)[^,.?]{3,40}\??$", Loose),
        FwArticle = new(@"^\W*(?:(?:the|my|our|那个?|这个?|我的|关于)\s*)?|\W+$", Loose),
        FwSameDay = new(@"\b(?:that\s+|the\s+)?same\s+day\b|同一天|(?<![交到去])当天", Loose),
        FwSecond = new(@"改|算了|还是|不对|不然|干脆|\bactually\b|\bno\s+wait\b|\binstead\b|\bon\s+second\s+thought", Loose),
        FwTwoWhens = new(@"^加(?<n>[^，,。]+)[，,](?<a>[^，,。]+)[，,](?<b>[^，,。]+)。?$", Loose),
        FwSameLong = new(@"\bsame\s+(?:length|long|duration)\b|一样长|时长(?:一样|不变|照旧)|\bas\s+long\s+as\s+before\b", Loose),
        FwBefore = new(@"\bbefore\s+(?:the\s+|my\s+|our\s+)?(?<t>[^,.;]{2,40})|(?<t>[^，,。]{1,12}?)(?:之前|以前|前)(?!天)", Loose),
        FwDayBefore = new(@"(?:考试?|[\u4e00-\u9fff]{1,6}?)前(?:那|的?一)(?:天|晚|个晚上)|\b(?:day|night|evening)\s+before\b", Loose),
        FwLong = new(@"[,，]?\s*(?:for\s+)?(?:\d+(?:\.\d)?|an?|one|two|three|half\s+an?)\s*(?:and\s+a\s+half\s+)?(?:minutes?|mins?|hours?|hrs?)(?:\s+and\s+(?:a\s+half|\d+\s+minutes?))?(?:\s+long)?(?=\s*\.?$)|[，,](?:半个?|[一两二三\d]+个?半?)(?:小时|钟头|分钟|刻钟)(?=。?$)", Loose),
        FwStartBy = new(@"^把?(?<x>[^，,。]+?)的?开始时间(?:往)?(?<w>提前|提早|推迟|推后|延后|后推|后挪|前挪|前推)(?<l>[^，,。]+?)。?$|^(?:Make|Move|Set)\s+(?<x>.+?)\s+start\s+(?<l>.+?)\s+(?<w>earlier|later|sooner)\.?$", Loose), FwSooner = new(@"提|前|earlier|sooner", Loose),
        FwOver = new(@"^\W*(?:(?:哦|诶|对了|那个|刚刚?|我|已经|都|[，,\s])*)(?<x>[\u4e00-\u9fff]{1,8}?)(?:也|都|已经|刚|刚刚)*(?:买|拿|取|寄|还|交|做|写|弄|洗|修|送|付|订)(?:好|到|完|掉)?(?:了|啦)", Loose);

    /// <summary>An hour that the program worked out: nobody said it, and it is right all the same.</summary>
    private void FwHour(params TimeOnly[] hours)
    {
        if (_arHoursOf != _sentenceFrom) (_arHours, _arHoursOf) = ([], _sentenceFrom);
        foreach (var h in hours) _arHours.Add(h.ToString("HH:mm", CultureInfo.InvariantCulture));
        foreach (var h in hours.Select(t => t.ToString("HH:mm", CultureInfo.InvariantCulture))) { _workedHours.Add(h); _relHours.Add(h); }
    }

    /// <summary>What else is at the hour that a card waits for.</summary>
    private async Task<List<string>> FwTakenAsync(string card, CancellationToken ct)
    {
        static TimeOnly? At(string? s) => TimeOnly.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        if (Gate.Get(card)?.Changes is not [{ } change, ..] || Field(change.Payload, "date") is not { Length: >= 10 } on || !DateTime.TryParse(on[..10], CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || At(Field(change.Payload, "start")) is not { } from || At(Field(change.Payload, "end")) is not { } to) return [];
        var title = Field(change.Payload, "title") ?? string.Empty;
        return [.. (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && !a.Waits && !a.Name.Equals(title, StringComparison.OrdinalIgnoreCase)).Select(a => (a.Line, Now: NowOf(a)))
            .Where(a => a.Now.Day.Date == day.Date && At(a.Now.Start) is { } s && At(a.Now.End) is { } e && s < to && e > from).Select(a => a.Line)];
    }

    /// <summary>"buy a sketchbook", 「买速写本」, and nothing else: something to do, said as one writes it on a list.</summary>
    private static bool FwPlainToDo(string said, string? name) => name is { Length: > 1 } && (FwToDoEn.Match(said.Trim()) is { Success: true } en ? en : FwToDoZh.Match(said.Trim())) is { Success: true } todo
        && (todo.Groups["t"].Value.Any(SearchTerms.IsCjk) ? todo.Groups["t"].Value.Contains(name.Trim(), StringComparison.Ordinal) || name.Contains(todo.Groups["t"].Value.Trim(), StringComparison.Ordinal)
            : Regex.Matches(name, @"[A-Za-z]{3,}").Select(m => m.Value).ToList() is { Count: > 0 } all && all.All(w => todo.Groups["t"].Value.Contains(w, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The end of an evening that goes on behind midnight, as an order of its own.</summary>
    private string FwNight(string title, string hour, bool zh, TimeOnly? at)
    {
        FwHour(new TimeOnly(23, 59));
        _cwOver = at is { } t ? t.AddHours(t.Hour >= 12 ? 12 : 0).ToString("HH:mm", CultureInfo.InvariantCulture) : hour;   // one entry covers one day: it ends at 23:59, and that is said (CardWords.cs)
        return zh ? $"把{title}的结束时间改到23:59。" : $"Make {title} end at 23:59.";
    }

    /// <summary>「十二点十五到一点」: "fifteen to one" was read in it, and it ended at a quarter past one.</summary>
    /// <summary>「七点三刻」 in a reading: 7:45, and the other hours of that reading written the same way, or the range of the two is lost.</summary>
    private static string FwQuarters(string s) => GwPlainHour.Replace(GwQuarterHour.Replace(s, m => SpokenTimes.NumberIn(m.Groups["h"].Value) is >= 0 and <= 24 and var h ? $"{h}:{(m.Groups["q"].Value is "三" or "3" ? "45" : "15")}" : m.Value),
        m => SpokenTimes.NumberIn(m.Groups["h"].Value) is >= 0 and <= 24 and var h ? $"{h}:{(m.Groups["m"].Success ? "30" : "00")}" : m.Value);

    private static string FwClockDigits(string s) => FwQuarter.Replace(FwDayHour.Replace(s, " "), m =>
    {
        if (SpokenTimes.NumberIn(m.Groups["h"].Value) is not (>= 0 and <= 24 and var from) || SpokenTimes.NumberIn(m.Groups["h2"].Value) is not (>= 0 and <= 24 and var till)) return m.Value;
        var past = m.Groups["q2"].Value switch { "" => 0, "半" => 30, "一刻" => 15, "三刻" => 45, var q => SpokenTimes.NumberIn(q) ?? 0 };
        return $"{from}:{SpokenTimes.NumberIn(m.Groups["q"].Value):00}到{(till <= from && till + 12 is > 12 and <= 24 ? till + 12 : till)}:{past:00}";
    });

    /// <summary>What was wished for is another thing than the one that is there, though the same person comes to both ("play ball with Jun", "Movie with Jun").</summary>
    private static bool FwOther(string wished, string there)
    {
        var zh = there.Any(SearchTerms.IsCjk);
        var shared = SharedWith(wished, there, zh);
        if (shared.Length < (zh ? 2 : 4)) return true;
        var rest = wished[(wished.IndexOf(shared, StringComparison.OrdinalIgnoreCase) + shared.Length)..].Trim();
        return Regex.IsMatch(there, (zh ? "(?:和|跟|与|同|约|陪|带)" : @"\bwith\s+") + Regex.Escape(shared), Loose) && (zh ? rest.Length > 0 && !there.Contains(rest, StringComparison.Ordinal) : !Regex.Matches(wished.Replace(shared, " ", StringComparison.OrdinalIgnoreCase), "[A-Za-z]{4,}").Any(w => there.Contains(w.Value, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>"is my yoga session still on?", 「跟小雅的火锅还在吗」: its line, or that it stands nowhere.</summary>
    private async Task<ChatReply?> FwStillOnAsync(string message, string text, CancellationToken ct)
    {
        if (FwStillOn.Match(text) is not { Success: true } still || still.Groups["x"].Value.Trim() is not { Length: > 1 } thing || Regex.IsMatch(thing, @"^(?:it|that|this|there|he|she|they|everything|anything)$|^[它他她这那]", Loose)) return null;
        var all9 = await PaAllAsync(ct).ConfigureAwait(false);
        var there = all9.Where(a => FbNames(thing, a.Name)).ToList();
        // "is game night still on?", with "Board games" in the calendar: the reader hears which one is meant (12-28)
        if (there.Count == 0 && Regex.Matches(thing, "[A-Za-z]{4,}").Select(m => m.Value).Any(w => all9.Any(a => Regex.IsMatch(a.Name, @"\b" + Regex.Escape(MeantEnding.Replace(w, string.Empty) is { Length: > 3 } stem ? stem : w), Loose)))) return null;
        if (there.Count is > 0 and < 4) return Program(message, Listed(message, FrameMessages.T228([.. there.Select(a => a.Line)]), [.. there.Select(a => a.Line)]), "card-words");
        return there.Count == 0 && !FwOfCourse.IsMatch(thing) && !FwOfProgram.IsMatch(thing) && !SaysDay(thing) ? Program(message, FrameReply(FrameMessages.T465(thing)), "card-words") : null;
    }

    /// <summary>"no wait, leave it", 「这个不用改了，我记错了」, with nothing that waits and nothing that was changed: nothing is changed.</summary>
    private bool FwNothingChanges(string said) => NwReader && said.Trim().Length <= 40 && FwLetBe.IsMatch(said) && GwOnlyNothing.Replace(FwLetBe.Replace(said, " "), string.Empty).Length == 0 && !FwAfterLet.IsMatch(said) && !HourSaid.IsMatch(said) && AkDaysOf(OneSpelling.Of(said)).Count == 0 && CurrentFrame is not { Waiting: not "none" } && _changeWhen is null
        && CwCards(2).Count == 0 && !(_cardShown is { } shown && _turnNo - shown.Turn <= 2) && !(_lastAtOnce is { } did && _turnNo - did.Turn <= 2) && _talkSoFar.Count > 0;

    /// <summary>「算了，早上挺好的」, "nah leave it", while the program asks to what day or hour a thing is to be moved.</summary>
    private bool FwDropsAsked(string said) => NwReader && _changeWhen is not null && said.Length <= 60 && FwLetBe.IsMatch(said) && !FwAfterLet.IsMatch(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && AkDaysOf(OneSpelling.Of(said)).Count == 0
        && _talkSoFar is [.., { Answer: { Length: > 0 } asked }] && FwAsksTo.IsMatch(asked);

    /// <summary>What was heard, put right by the plain words of the sentence.</summary>
    private Meaning FwRead(Meaning read, string said, List<MeaningLine> lines)
    {
        if (!NwReader || said.Length > 320) return read;
        var (words, today, zh) = (OneSpelling.Of(said), FrameClock().Date, said.Any(SearchTerms.IsCjk));
        var known = lines.Where(l => l.Name.Length > 1).ToList();
        MeaningLine? Its(string name) => known.FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        Meaning Now(string why, string kind, params string[] say)
        {
            NoteMeant("by the words themselves: " + why);
            return new Meaning(kind, read.Lean, say);
        }

        if (GwRead(read, said, words, known, zh) is { } given)   // GivenWords.cs
        {
            if (given.Kind != read.Kind && given.Kind != MeaningReader.Order || given.Kind == MeaningReader.Ask && !ReferenceEquals(given, read)) return given;
            read = given;
        }

        // 「够不够去趟图书馆」, behind "two hours are between them": how long the way takes nobody knows here, and the two hours are told once more
        if (read.Kind is MeaningReader.Outside or MeaningReader.Ask or MeaningReader.Know or MeaningReader.Chat && FwEnough.IsMatch(words.Trim()) && _talkSoFar is [.., { Answer: { Length: > 0 } gap } before9] && _turnNo - before9.Turn <= 2 && Regex.IsMatch(gap, @"^中间有|\bbetween\b|小时：|hours?\s+between", Loose))
        {
            // the two things that the answer named, so that the question can be asked once more in full
            var two = Regex.Matches(gap, @"[「""“](?<n>[^」""”\n]{2,40})[」""”]", Loose).Select(m => m.Groups["n"].Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => known.Any(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).Take(2).ToList();
            return Now("whether that is enough: how long it is", MeaningReader.Ask, two is [var from9, var to9] ? zh ? $"{from9}和{to9}之间有多久？" : $"How long is it between {from9} and {to9}?" : before9.Said);
        }

        var last9 = _talkSoFar is [.., { } before8] && _turnNo - before8.Turn <= 1 ? before8.Answer ?? string.Empty : string.Empty;
        List<string> InLast(string but) => [.. known.Where(l => !l.Name.Equals(but, StringComparison.OrdinalIgnoreCase) && last9.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase)];
        // 「什么事情是今天最紧急的」, "what's next on the list": the nearest deadline
        if (read.Kind is MeaningReader.Ask or MeaningReader.Chat or MeaningReader.Know && FwUrgent.IsMatch(words) && !read.Say.Any(x => Regex.IsMatch(x, "截止|到期|deadline", Loose) && !Regex.IsMatch(x, "今天", Loose))) return Now("the nearest deadline", MeaningReader.Ask, zh ? "最近的截止是哪个？" : "What is my next deadline?");
        // "Lab report 3 will be a day late": the day behind its last day, counted
        if (read.Kind == MeaningReader.Order && read.Say is [{ } late9] && FwLateBy.Match(words) is { Success: true } by9 && known.Where(l => (l.Due || l.TaskCard) && l.Day is not null && late9.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } was9 }]
            && AkDaysOf(late9).Select(d => d.Date).ToList() is [var goes9] && goes9 == was9.Date.AddDays(by9.Groups["n"].Value.ToLowerInvariant() switch { "a" or "one" or "一" or "1" => 1, "two" or "两" or "二" or "2" => 2, "three" or "三" or "3" => 3, _ => 0 })) FtCounted(goes9);
        // 「先别打勾啊」: it is still open
        if (FwNoTick.IsMatch(words) && known.Where(l => (l.Due || l.TaskCard) && (FbNames(words, l.Name) || l.Name.Equals(read.Lean, StringComparison.OrdinalIgnoreCase) || last9.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } unticked]) return Now("it is not ticked", MeaningReader.Ask, zh ? $"{unticked.Name}做完了吗？" : $"Is {unticked.Name} done?");
        // 「那晚班会不会跟它冲突」, "do I have anything that clashes with the vet on 29th"
        if (read.Kind is not (MeaningReader.Text or MeaningReader.App) && (FwWithIt.Match(words.Trim()) is { Success: true } with9 ? with9 : FwHits.Match(words)) is { Success: true } hits && known.Where(l => FbNames(hits.Groups["x"].Value, l.Name)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var first9])
        {
            if (!FwWithIt.IsMatch(words.Trim())) return Now("whether anything clashes with it", MeaningReader.Ask, zh ? $"{first9}跟别的有冲突吗？" : $"Does {first9} clash with anything?");
            if (InLast(first9) is [var other9]) return Now("whether the two clash", MeaningReader.Ask, zh ? $"{first9}和{other9}撞吗？" : $"Does {first9} clash with {other9}?");
        }
        // "so am i free for a call at half 9", behind "i finish at 9 now" in the evening: the half of the day that comes behind it
        if (read.Kind == MeaningReader.Ask && read.Say is [{ } halfOpen] && _lastAtOnce is { } did8 && _turnNo - did8.Turn <= 1 && CwHours(did8.Now) is ({ }, { Hour: >= 17 } over8) && AkDaysOf(halfOpen) is [var asked8] && AkDaysOf(did8.Now) is [var on8, ..] && asked8.Date == on8.Date
            && Regex.Match(halfOpen, @"\bat\s+(?<h>\d{1,2}(?:[:.]\d\d)?)(?=\s*\??$)|(?<h>(?<![上下中早晚]午?|凌晨)[一二两三四五六七八九十]{1,3}点半?)(?=有空|$)", Loose) is { Success: true } bare8 && !FwPart.IsMatch(words) && FbHourIn(Hour(bare8.Groups["h"].Value), over8, over8.AddMinutes(-1)) is { } later8 && later8.Hour >= 12 && later8 - over8 <= TimeSpan.FromHours(4))
        {
            FwHour(later8);
            return Now("behind what is over by then", MeaningReader.Ask, zh ? halfOpen.Replace(bare8.Groups["h"].Value, NtClock(later8, true), StringComparison.Ordinal) : halfOpen.Replace(bare8.Value, "at " + NtClock(later8, false), StringComparison.Ordinal));
        }
        // "so am i free now", heard as whether the report is done: what is asked is the time
        if (read.Kind is MeaningReader.Ask or MeaningReader.Chat && FwAsksFree.IsMatch(words.Trim()) && read.Say.All(x => !Regex.IsMatch(x, @"\bfree\b|\bbusy\b|空|忙", Loose)) && !HourSaid.IsMatch(words))
            return Now("whether that time is free", MeaningReader.Ask, zh ? $"{(AkDaysOf(OneSpelling.Of(words)) is [var free8] ? DayText(free8, false) : "今天")}有空吗？" : $"Am I free {(AkDaysOf(OneSpelling.Of(words)) is [var free9] ? "on " + free9.ToString("d MMMM", CultureInfo.InvariantCulture) : "today")}?");
        // 「那期末考哪几周的内容写了没」: the weeks it is about
        if (read.Kind == MeaningReader.Ask && zh && read.Say is [{ } weeks9] && FwWhichWeeks.Match(words) is { Success: true } about && !weeks9.EndsWith("考哪几周？", StringComparison.Ordinal))
            return Now("which weeks it is about", MeaningReader.Ask, $"{Regex.Replace(about.Groups["x"].Value.Trim(), "^(期末|期中)考?$", "$1考试")}考哪几周？");
        // 「把还图书馆的书标成完成」: done
        if (read.Kind == MeaningReader.Order && read.Say.Any(x => FwMarks.IsMatch(x.Trim()))) return Now("done", MeaningReader.Order, [.. read.Say.Select(x => FwMarks.Match(x.Trim()) is { Success: true } marks ? marks.Groups["x"].Value.Trim() + "做完了。" : x)]);

        // 「那下周日兼职也一样」, "and badminton on saturday too": one more of it, at the hours it has
        if (read.Kind == MeaningReader.Order && read.Say is [{ } adds9] && VerbOf(adds9.TrimEnd('.', '。'), zh) == "add" && FwAlso.IsMatch(words.Trim()) && !NtHasHour(adds9, today) && !NtHasHour(words, today) && AkDaysOf(adds9) is [var onto8] && DxNewOf(adds9) is { Length: > 1 } name8
            && known.Where(l => l is { Day: not null, Start: not null, Card: false, Due: false } && l.Name.Equals(name8, StringComparison.OrdinalIgnoreCase)).ToList() is [{ End: not null } like8] && like8.Day!.Value.Date != onto8.Date)
        {
            FtCounted(onto8);
            FwHour(like8.Start!.Value, like8.End!.Value);
            return Now("one more of it, at its hours", MeaningReader.Order, zh ? $"加{like8.Name}，{DayText(onto8, false)}{NtClock(like8.Start!.Value, true)}到{NtClock(like8.End!.Value, true)}。" : $"Add {like8.Name} on {onto8.ToString("d MMMM", CultureInfo.InvariantCulture)} from {NtClock(like8.Start!.Value, false)} to {NtClock(like8.End!.Value, false)}.");
        }

        // the day for one more of it: "next tuesday" of a thing that stands on this very Tuesday is a week later; none when it is the day the thing is on
        DateTime? Behind(DateTime day, MeaningLine it) => it.Day!.Value.Date != day.Date ? day : Regex.IsMatch(said, @"\bnext\b|下个?(?:周|星期|礼拜)", Loose) ? day.AddDays(7) : null;

        // "same as last time, badminton next sat also", heard as talk: one more of it on that day, at its hours
        if (read.Kind == MeaningReader.Chat && said.Length <= 70 && FwAlso.IsMatch(words.Trim()) && !Regex.IsMatch(said, @"[?？]|\b(?:cancel\w*|off|not|no|never|don['’]?t|won['’]?t|can['’]?t)\b|取消|没|不|吗|么", Loose)
            && AkDaysOf(OneSpelling.Of(CwDated(said, today))) is [var onto] && onto.Date >= today && known.Where(l => l is { Day: not null, Start: not null, Card: false, Due: false } && SaidWhole(words, [l.Name]).Count > 0).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } more1] && Behind(onto, more1) is { } next1)
        {
            FtCounted(next1);
            FwHour([.. new[] { more1.Start, more1.End }.OfType<TimeOnly>()]);
            return Now("one more of it", MeaningReader.Order, zh ? $"加{more1.Name}，{DayText(next1, false)}{NtClock(more1.Start!.Value, true)}{(more1.End is { } e7 ? $"到{NtClock(e7, true)}" : string.Empty)}。" : $"Add {more1.Name} on {next1.ToString("d MMMM", CultureInfo.InvariantCulture)} {(more1.End is { } e6 ? $"from {NtClock(more1.Start!.Value, false)} to {NtClock(e6, false)}" : $"at {NtClock(more1.Start!.Value, false)}")}.");
        }
        if (read.Kind == MeaningReader.Chat && _turnNo > 0 && CurrentFrame is not { Waiting: not "none" })
        {
            // "actually no leave it how it was", with the change still waiting, or just written
            if (FwAsWas.IsMatch(words) && (_cardShown is { } shown9 && _turnNo - shown9.Turn <= 2 && Gate.Get(shown9.Id) is { Status: Contracts.ProposalStatus.Pending } || _lastAtOnce is { } just9 && _turnNo - just9.Turn <= 2)) return Now("as it was", MeaningReader.Order, zh ? "撤销刚才的改动。" : "Undo the last change.");
        }

        // "lunch with mei", and nothing else: what the calendar says of it
        if (read.Kind == MeaningReader.Chat && CurrentFrame is not { Waiting: not "none" } && Its(FwArticle.Replace(words, string.Empty)) is { Card: false } itself && known.Count(l => l.Name.Equals(itself.Name, StringComparison.OrdinalIgnoreCase)) == 1)
            return Now("its name, and nothing else", MeaningReader.Ask, zh ? $"{itself.Name}是什么时候？" : $"When is {itself.Name}?");
        if (read.Kind == MeaningReader.Chat)
            // "stats exam clash"
            return FwClash.Match(words.Trim()) is { Success: true } clash && known.Where(l => FbNames(clash.Groups["x"].Value, l.Name)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one]
                ? Now("whether it clashes is asked", MeaningReader.Ask, zh ? $"{one}跟别的有冲突吗？" : $"Does {one} clash with anything?") : read;
        if (read.Kind == MeaningReader.Ask)
            // 「下一个事情是什么」, heard as what is to be handed in next
            return read.Say is [{ } asks] && FwNextDue.IsMatch(asks.Trim()) && !FwOfTasks.IsMatch(words) && FwNextOf.IsMatch(words)
                ? Now("the next thing, and no deadline", MeaningReader.Ask, zh ? "我的日历里的下一件事是什么？" : "What is the next thing in my calendar?") : read;
        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return read;

        var say = read.Say.Select(s => s.Trim()).ToList();
        for (var i = 0; i < say.Count; i++)
            if (GwOne(say[i], say, words, said, known, read.Lean ?? string.Empty) is { Length: > 1 } mended && mended != say[i])
            {
                NoteMeant("by the words themselves: " + mended);
                say[i] = mended;
            }

        if (say is [{ } single])
        {
            // "nah forget it, i'll go", of a swimming lesson one was not sure of: nothing is called off
            if (Regex.IsMatch(single, @"^(?:Delete|Cancel)\b|^(?:删掉|取消)", Loose) && FwGoes.IsMatch(words) && !FwDropWord.IsMatch(words)) return Now("they go: nothing is called off", MeaningReader.Chat);
            // "the thank you card, i wrote it but havent posted it": it is not done
            if (FtMarks.Match(single) is { Success: true } half9 && FwButNot.IsMatch(words)) return Now("a part of it is still open", MeaningReader.Ask, zh ? $"{half9.Groups["x"].Value.Trim()}做完了吗？" : $"Is {half9.Groups["x"].Value.Trim()} done?");
            // 「那个，银行的事，我怕忘记带护照」: a note of the bank
            if (FwAfraid.Match(words) is { Success: true } afraid && (Regex.IsMatch(single, @"^(?:Add\s+a\s+task\b|加个任务)", Loose) || VerbOf(single.TrimEnd('.', '。'), zh) == "add") && !NtHasHour(single, today)
                && known.Where(l => !l.Card && !FbNames(afraid.Groups["w"].Value, l.Name) && (FbNames(words, l.Name) || SharedWith(words, l.Name, zh).Length > (zh ? 1 : 3))).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } noted])
                return Now("a note of it", MeaningReader.Order, zh ? $"{noted.Name}的备注写{(afraid.Value.Contains('带') && !afraid.Groups["w"].Value.StartsWith('带') ? "带" : string.Empty)}{afraid.Groups["w"].Value.Trim()}。" : $"Add a note to {noted.Name}: {Regex.Replace(afraid.Groups["w"].Value.Trim(), "^to\\s+", string.Empty, Loose)}.");
            // 「带猫看兽医开始前问猫最近有没有打喷嚏」 is no sentence that is carried out: a note of it
            if (zh && FwOfNote.Match(single) is { Success: true } ofNote && Its(ofNote.Groups["x"].Value) is { Card: false } itsNote) return Now("a note of it", MeaningReader.Order, $"{itsNote.Name}的备注写{ofNote.Groups["w"].Value.Trim()}。");
            // "just change the start, the end stays", behind a change of the whole: the end it had before
            if (ChEndStays.IsMatch(said) && _lastAtOnce is { } did9 && _turnNo - did9.Turn <= 1 && FwSetsEnd.Match(single) is { Success: true } sets9 && !(CwHours(did9.Now).To is { } now9 && FbHourIn(Hour(sets9.Groups["h"].Value), now9) is { } heard0 && HourSaid.Matches(words).Any(m => FbHourIn(Hour(m.Value.Trim()), now9) == heard0)) && BareName(did9.Title).Equals(sets9.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && CwHours(did9.Was) is ({ }, { } had9) && CwHours(did9.Now) is ({ } from8, { } has9) && had9 != has9 && had9 > from8)
            {
                FwHour(had9);
                say[0] = single = zh ? $"把{sets9.Groups["x"].Value.Trim()}的结束时间改到{NtClock(had9, true)}。" : $"Make {sets9.Groups["x"].Value.Trim()} end at {NtClock(had9, false)}.";
                NoteMeant("by the words themselves: the end it had before: " + single);
            }
            // "quiz not yet hor, dont anyhow tick", heard as dropping the card of another thing
            if (FwDrops.Match(single) is { Success: true } drops && drops.Groups["x"].Value.Trim() is var off && !FbNames(words, off) && known.Any(l => !l.Name.Equals(off, StringComparison.OrdinalIgnoreCase) && FbNames(words, l.Name)))
                return Now("another thing is named, and nothing is dropped", MeaningReader.Chat);
            // 「猫粮买好了」, heard as another task that is there
            if (FtMarks.Match(single) is { Success: true } marks && marks.Groups["x"].Value.Trim() is var ticked && (FwOver.Match(said) is { Success: true } over ? over.Groups["x"].Value : null) is { Length: > 1 } thing && thing.Any(SearchTerms.IsCjk) == ticked.Any(SearchTerms.IsCjk)
                && !Regex.IsMatch(thing, @"[这那它]|\b(?:it|that|this|one|both|all|everything)\b|全部|都", Loose) && !FbNames(thing, ticked) && !thing.Where(char.IsLetter).Any(c => SearchTerms.IsCjk(c) && ticked.Contains(c)) && LooselyCalled(thing, [ticked]) is null)
                return known.Where(l => l.Name.Contains(thing, StringComparison.OrdinalIgnoreCase)).Select(l => l.Name).Distinct().ToList() is [var meant] ? Now("what is done is another thing", MeaningReader.Order, zh ? $"{meant}做完了。" : $"Mark {meant} as done.") : Now("what is done is another thing", MeaningReader.Chat);
            // 「实验三报告还没做。」 is nothing to carry out: whether it is marked is told
            if (FwNotDone.Match(single) is { Success: true } open && Its(open.Groups["x"].Value) is { } still && (still.Due || still.TaskCard)) return Now("it is not done yet", MeaningReader.Ask, zh ? $"{still.Name}做完了吗？" : $"Is {still.Name} done?");
            if (FwSameLong.IsMatch(said) && Regex.IsMatch(single, @"^(?:Undo\b|撤销)", Loose)) return Now("the length stays", MeaningReader.Chat);
        }

        // 「小组会挪到周三同一时间」, heard as 「把周三的小组会改到周一」: an order in the plainest form of its own
        if (say is [{ } turned] && FwPlainMove.Match(said.Trim()) is { Success: true } plainly && FwToDay.Match(turned) is { Success: true } heardAs && known.Where(l => !l.Card && FbNames(plainly.Groups["x"].Value, l.Name)).DistinctBy(l => l.Name).ToList() is [{ Day: { } nowOn } mover]
            && FbNames(heardAs.Groups["x"].Value, mover.Name) && !HourSaid.IsMatch(plainly.Groups["d"].Value) && AkDaysOf(plainly.Groups["d"].Value) is [var goesTo] && AkDaysOf(heardAs.Groups["d"].Value).All(d => d.Date != goesTo.Date) && goesTo.Date != nowOn.Date)
        {
            say[0] = zh ? $"把{mover.Name}改到{FtDate(goesTo.Date, true)}。" : $"Move {mover.Name} to {FtDate(goesTo.Date, false)}.";
            NoteMeant("by the words themselves: " + say[0]);
        }

        // 「结束也跟着挪」: the end goes along, and no other one is set
        if (say.Count > 1 && FwEndToo.IsMatch(said) && say.Where(s => !FwSetsEnd.IsMatch(s)).ToList() is { Count: > 0 } moved && moved.Count < say.Count)
        {
            NoteMeant("by the words themselves: the end goes along");
            say = moved;
        }

        // 「提前到十一点半开始，三点结束不变」, heard as the end alone: that one is there already, and it is the start that changes
        if (ChEndStays.IsMatch(said) && say.FirstOrDefault(s => FwSetsEnd.Match(s) is { Success: true } e && Its(e.Groups["x"].Value) is { End: { } stands } && FbHourIn(Hour(e.Groups["h"].Value), stands) == stands) is { } same && Its(FwSetsEnd.Match(same).Groups["x"].Value) is { Start: { } from } of)
        {
            if (say.Count > 1) say.Remove(same);
            else if (FwStartsAt.Match(words) is { Success: true } starts && FbHourIn(Hour(starts.Groups["h"].Value), from) is { } begins && begins != from)
            {
                FwHour(begins);
                say[0] = zh ? $"把{of.Name}的开始时间改到{NtClock(begins, true)}。" : $"Make {of.Name} start at {NtClock(begins, false)}.";
            }

            NoteMeant("by the words themselves: the end stays: " + string.Join(" // ", say));
        }

        // 「合唱团的开始时间提前半小时」, with an end that stays: the hour is counted
        if (say is [{ } shift] && ChEndStays.IsMatch(said) && FwStartBy.Match(shift) is { Success: true } by && Its(by.Groups["x"].Value) is { Start: { } was, End: { } until9 } moves && (MinutesSaid(by.Groups["l"].Value) ?? SaidLength(by.Groups["l"].Value)) is { TotalMinutes: > 0 and < 720 } amount
            && was.Add(FwSooner.IsMatch(by.Groups["w"].Value) ? -amount : amount) is var then && then < until9)
        {
            FwHour(then);
            say[0] = zh ? $"把{moves.Name}的开始时间改到{NtClock(then, true)}。" : $"Make {moves.Name} start at {NtClock(then, false)}.";
            NoteMeant("by the words themselves: " + say[0]);
        }

        // 「周四想去超市囤零食，还要给手机贴膜，再加一个晚上九点跟爸妈视频」: the one hour belongs to the thing it was said with
        if (say.Count > 1 && HourSaid.Matches(words) is { Count: 1 } once && say.All(s => HourSaid.Matches(s).Count == 1 && DxNewOf(s) is { Length: > 1 }) && say.Select(s => HourSaid.Match(s).Value.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
        {
            var clause = Regex.Split(words, @"[，,。；;！!？?]|\s+(?:and|then|also|plus)\s+|还有|另外", Loose).FirstOrDefault(c => c.Contains(once[0].Value.Trim(), StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
            var its = say.Where(s => FbNames(clause, DxNewOf(s)!.Trim())).ToList();
            if (its is [var owner])
            {
                NoteMeant("by the words themselves: the hour is that of one of them");
                say = [.. say.Select(s => s == owner ? s : Regex.Replace(Regex.Replace(HourSaid.Replace(s, string.Empty), @"\s+(?:at|from)\s*(?=[.\s]|$)", string.Empty, Loose), @"[，,]\s*(?=[。.]?$)", string.Empty))];
            }
        }

        var alone = say.Count == 1;
        for (var i = 0; i < say.Count; i++)
            if (Word(say[i]) is { } better && better != say[i])
            {
                NoteMeant("by the words themselves: " + better);
                say[i] = better;
            }

        return say.SequenceEqual(read.Say.Select(s => s.Trim())) ? read : read with { Say = say };

        static string Hour(string h) => h.Any(SearchTerms.IsCjk) || Regex.IsMatch(h, @"^\s*(?:at|noon|mid)", Loose) ? h : "at " + h;

        string? Word(string one)
        {
            var cn = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set|delete|mark)", Loose);
            var verb = Regex.IsMatch(one, @"^(?:Add\s+a\s+task\b|加个任务)", Loose) ? "task" : VerbOf(one.TrimEnd('.', '。'), cn);
            // 「加个任务：买猫粮，两天截止。」
            if (verb == "task" && AkDaysOf(CwDated(words, today)).Count == 0 && FwDays.Match(one) is { Success: true } within)
            {
                var day = today.AddDays(within.Groups["n"].Value switch { "两" => 2, "三" or "几" => 3, "四" => 4, "五" => 5, var n => int.Parse(n, CultureInfo.InvariantCulture) });
                FtCounted(day);
                one = FwDays.Replace(one, $"{DayText(day, false)}截止", 1);
            }

            if (verb is "add" or "task")
            {
                // "karaoke 8pm till late", "book nap two", 「加做发简历」: no part of the name
                if (FwLate.IsMatch(one)) one = Regex.Replace(FwLate.Replace(one, string.Empty), @"\bfrom(?=\s+\d{1,2}(?:[:.]\d\d)?(?:\s*[ap]\.?m)?\s*\.?$)", "at", Loose);
                if (FwBook.IsMatch(one) && FwBooks.IsMatch(words)) one = FwBook.Replace(one, "${a}");
                // "from 9 in the morning, 2 hours": at nine, and so long
                if (FwFromFor.Match(one) is { Success: true } lasts) one = one[..lasts.Index] + $"at {lasts.Groups["h"].Value}{(lasts.Groups["w"].Value.ToLowerInvariant() is { Length: > 0 } part ? part == "morning" ? " am" : " pm" : lasts.Groups["half"].Value.Length > 0 ? " " + lasts.Groups["half"].Value : string.Empty)}, {lasts.Groups["n"].Value} {lasts.Groups["u"].Value} long.";
                // 「约了圆圆写作业」, heard as 「加帮圆圆写作业」: with her, and not for her
                if (cn && one.StartsWith("加帮", StringComparison.Ordinal) && !words.Contains('帮') && !words.Contains('替') && Regex.IsMatch(words, "约|跟|和|找|同", Loose)) one = "加和" + one[2..];
                if (cn && Regex.Match(one, @"^加(?<v>做|去|弄)(?<n>.+)$") is { Success: true } does && known.Any(l => "发交还写买看读做打寄拿取洗订付练背抄改修送准复预整收".Contains(l.Name[0]) && does.Groups["n"].Value.StartsWith(l.Name, StringComparison.Ordinal))) one = "加" + does.Groups["n"].Value;
                // "also remind me to ask for the money from last week no rush on a day": no last day, unless one was said
                if (verb == "task" && FwNoDate.IsMatch(words) && FwDue.Match(one) is { Success: true } due && !AkDaysOf(CwDated(words, today)).Any(d => d.Date >= today && AkDaysOf(due.Value).Any(x => x.Date == d.Date)))
                    one = one.Remove(due.Index, due.Length).TrimEnd('.', '。', ' ') + (cn ? "。" : ".");
                // 「改周三早上八点」 behind another day and hour: the later one counts
                if (cn && FwSecond.IsMatch(said) && FwTwoWhens.Match(one) is { Success: true } two && new[] { "a", "b" }.All(g => HourSaid.IsMatch(two.Groups[g].Value) && SaysDay(two.Groups[g].Value))) one = $"加{two.Groups["n"].Value}，{two.Groups["b"].Value}。";
            }

            // "block two hours on the 2nd to revise, afternoon-ish", heard with the hours two to four: the hour is asked, the part of the day and the length stay
            if (alone && !cn && verb == "add" && NtHasHour(one, today) && !NtHasHour(words, today) && BareHourIn(words) is null && FwPart.Match(words) is { Success: true } part9 && part9.Groups["e"].Success && SaidLength(words) is { TotalMinutes: > 0 and < 720 } long9 && !NtAfterEn.IsMatch(words) && !NtBeforeEn.IsMatch(words) && FwFromTo.IsMatch(one))
                return $"{FwFromTo.Replace(FwLong.Replace(one, string.Empty), string.Empty).TrimEnd('.', ' ', ',')}{(part9.Groups["e"].Value.Equals("night", StringComparison.OrdinalIgnoreCase) ? " at night" : " in the " + part9.Groups["e"].Value.ToLowerInvariant())}, {FtLong((int)long9.TotalMinutes, false)} long.";
            // 「练车结束后我去吃早餐 半小时」, "it has to be before sunday shift": an hour that nobody said gives way to what was said
            if (verb == "add" && NtHasHour(one, today) && !NtHasHour(words, today) && !FwGoneBefore.IsMatch(words) && FwName(one) is { Length: > 1 } fresh)
            {
                if (alone && _seOwn != _sentenceFrom && FtMust.IsMatch(words) && FwBefore.Match(words) is { Success: true } ahead && Timed(ahead.Groups["t"].Value) is { } until) return cn ? $"加个任务：{fresh.Trim()}，{until.Name}之前截止。" : $"Add a task: {fresh.Trim()}, due before {until.Name}.";
                // a thing that is there on several days: the one of the day that was heard
                var onDay = AkDaysOf(one).Select(d => d.Date).Distinct().ToList();
                MeaningLine? Only(IEnumerable<MeaningLine> of) => of.Where(l => l is { Start: not null, Day: not null }).ToList() is { Count: > 0 } all9 ? all9.Count == 1 ? all9[0] : onDay is [var that9] && all9.Where(l => l.Day!.Value.Date == that9).ToList() is [var it9] ? it9 : null : null;
                if ((zh ? NtAfterZh : NtAfterEn).Matches(words).Select(m => Only(NtNamed(m.Groups["x"].Value, m.Value, known)) ?? (m.Groups["x"].Value.Trim() is { Length: > 1 } called9 ? Only(known.Where(l => FbNames(called9, l.Name))) : null)).FirstOrDefault(l => l is not null) is { } behind && !FbNames(fresh, behind.Name))
                {
                    if (known.Count(l => l.Name.Equals(behind.Name, StringComparison.OrdinalIgnoreCase)) > 1 || behind.End is { } over9 && HourSaid.Match(one) is { Success: true } heard9 && FbHourIn(Hour(heard9.Value.Trim()), over9) == over9) return one;   // heard as it is counted, or counted by the day (NextTo.cs)
                    var longs = SaidLength(alone ? words : FbClause(words, fresh.Trim())) is { TotalMinutes: > 0 and < 600 } l9 ? FtLong((int)l9.TotalMinutes, cn) : null;
                    return cn ? $"加{fresh.Trim()}，紧接在{behind.Name}后面{(longs is null ? string.Empty : "，" + longs)}。" : $"Add {fresh.Trim()} right after {behind.Name}{(longs is null ? string.Empty : $", {longs} long")}.";
                }
            }

            // "and same day evening i said id watch the dog": the day that was just spoken of
            if (verb is "add" or "task" && FwSameDay.IsMatch(words) && AkDaysOf(CwDated(words, today)).Count == 0 && AkDaysOf(one).Select(d => d.Date).Distinct().ToList() is { Count: < 2 } heard && LastDay() is { } that && (heard.Count == 0 || heard[0] != that))
            {
                FtCounted(that);
                return heard.Count == 0 ? one.TrimEnd('.', '。') + (cn ? $"，{FtDate(that, true)}。" : $" on {FtDate(that, false)}.") : FtSwapDay(one, heard[0], that, cn) ?? one;
            }

            // "swimming on saturday the second at the same time as my usual badminton slot": from when to when that one is
            if (verb == "add" && FtSameTime.Match(words) is { Success: true } like && DxNewOf(one) is { Length: > 1 } its && Timed(like.Groups["x"].Value) is { Start: { } s, End: { } e } model && !model.Name.Equals(its.Trim(), StringComparison.OrdinalIgnoreCase) && AkDaysOf(one).Count == 1)
            {
                FwHour(s, e);
                var bare = Regex.Replace(HourSaid.Replace(one, string.Empty).TrimEnd('.', '。', ' ', ','), @"\s+(?:at|from)$", string.Empty, Loose);   // the day stays as it was heard: it is looked at right behind this (FtDays)
                return cn ? $"{bare}{NtClock(s, true)}到{NtClock(e, true)}。" : $"{bare} from {NtClock(s, false)} to {NtClock(e, false)}.";
            }

            if (alone && verb == "move" && FwToDay.Match(one) is { Success: true } to && Its(to.Groups["x"].Value) is { } goes)
            {
                var target = to.Groups["d"].Value;
                if (goes is { Start: { } start, End: { } end } && HourSaid.Matches(Hour(target)).Count == 1 && !Regex.IsMatch(target, @"\d\s*[-–~]\s*\d|[到至]|\b(?:to|till?|until|from)\b", Loose) && FbHourIn(Hour(target), start) is { } at)
                {
                    // 「到一点吧」, then 「哎算了还是十二点半」, of an evening that begins at eight: its end once more
                    if (goes.Card && start.Hour >= 17 && at.Hour < 6 && _talkSoFar is [.., { } till8] && _turnNo - till8.Turn <= 1 && FwTill.IsMatch(till8.Said)) return FwNight(goes.Name, target, cn, at);
                    // 「太久了坐不住，三点就走」: when it is over, and not when it begins
                    if (FwLeaves.IsMatch(words) && FwShort.IsMatch(words) && FbHourIn(Hour(target), end) is { } leaves && leaves > start && leaves < end) return cn ? $"把{goes.Name}的结束时间改到{NtClock(leaves, true)}。" : $"Make {goes.Name} end at {NtClock(leaves, false)}.";
                    // "half eight actually my show is at eight", of a thing at eight: the other hour is the new one
                    if (at == start && !SaysDay(words) && HourSaid.Matches(words).Select(m => FbHourIn(Hour(m.Value.Trim()), start)).OfType<TimeOnly>().Distinct().Where(h => h != start && h != end).ToList() is [var other])
                    {
                        FwHour(other);
                        return cn ? $"把{goes.Name}改到{NtClock(other, true)}。" : $"Move {goes.Name} to {NtClock(other, false)}.";
                    }
                }

                // "not yet, I'll do it tmrw": when they mean to do it, and not a new last day; shown only
                if ((goes.Due || goes.TaskCard) && goes.Day is { } dueOn && FwDoIt.IsMatch(words) && !ChangeAsked.IsMatch(words) && !FwPutsOff.IsMatch(words) && AkDaysOf(target) is [var doOn] && doOn.Date < dueOn.Date) _ftUnsure = _sentenceFrom;
                // "finish sunday", of notes that are due the Monday behind the next one: the Sunday to come, and only shown
                if ((goes.Due || goes.TaskCard) && goes.Day is { } last && FwFinish.IsMatch(words) && !FwPutsOff.IsMatch(words) && WeekdaysIn(target).ToList() is [var weekday] && !HourSaid.IsMatch(target) && Enumerable.Range(1, 7).Select(n => today.AddDays(n)).First(d => d.DayOfWeek == weekday) is var soon && soon < last.Date)
                {
                    FtCounted(soon);
                    _ftUnsure = _sentenceFrom;
                    return cn ? $"把{goes.Name}改到{FtDate(soon, true)}。" : $"Move {goes.Name} to {FtDate(soon, false)}.";
                }
            }

            return one;
        }

        // "Add work on Stats worksheet tomorrow at 9": "on …" that is no day is a part of the name
        string? FwName(string one)
        {
            if (DxNewOf(FwLong.Replace(one, string.Empty)) is not { Length: > 1 } name || one.Any(SearchTerms.IsCjk) || one.IndexOf(name, StringComparison.Ordinal) is not (>= 0 and var at)) return DxNewOf(FwLong.Replace(one, string.Empty));
            return Regex.Match(one[(at + name.Length)..], @"^\s+(?:on|for|with|at)\s+(?<m>[^,.]+?)(?=\s+(?:on|at|from|by|due|today|tomorrow|tonight|next|this)\b|,|\.?$)", Loose) is { Success: true } more && !AkOnlyWhen(more.Groups["m"].Value) && !SaysDay(more.Groups["m"].Value) && !HourSaid.IsMatch(more.Value) ? name + more.Value.TrimEnd() : name;
        }

        // the thing of the calendar with an hour that these words name
        MeaningLine? Timed(string name) => name.Trim().Length < 2 ? null : known.Where(l => l is { Start: not null, Day: not null } && FbNames(name, l.Name)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [var it] ? it : null;

        DateTime? LastDay() => CwCards(2) is [{ Item.Day: var card }, ..] && card != DateOnly.FromDateTime(DateTime.MaxValue) ? card.ToDateTime(TimeOnly.MinValue)
            : _talkSoFar is [.., { Answer: { Length: > 0 } told }] && AkDaysOf(told).Select(d => d.Date).Distinct().ToList() is [var day] ? day : null;
    }
}
