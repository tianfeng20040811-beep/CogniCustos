using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, what is said of a card that has just been put under To confirm: "sorry 7 not 6", 「不是明天，是周日」, 「不是健身，是打羽毛球」, "don't add it" (the card was said to be waiting still), 「把那张卡片删了」, 「加吧」. Each is
/// put into the words the rules for a waiting card read. And some plain questions that had no answer: the busiest day, how many hours, "make the meeting shorter" with no length, "what week is it".
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private const string CsLeadEn = @"^\s*(?:(?:no|nope|nah|sorry|oops|wait|actually|oh|ok(?:ay)?|but|please|pls|can\s+you|could\s+you|just|yes|yeah|yep|sure|alright|great|good|then|so|and)[,.!\s]+)*",
        CsLeadZh = @"^(?:不对|错了|说错了|打错了|算了|哦|噢|啊|嗯|等等|抱歉|不好意思|好的?|行|可以|那么?|就|请|麻烦你?|帮我|给我|直接|先|再|[，,。.！!\s])*";

    private static readonly Regex
        CsNotEn = new(CsLeadEn + @"(?:(?:it['’]?s\s+|it\s+is\s+)?not\s+(?:on\s+|at\s+)?(?<a>[^,.;?!\n]{1,30}?)(?:\s*[,.;]\s*(?:but\s+|rather\s+)?|\s+but\s+)(?:(?:it['’]?s|it\s+is|its|i\s+mean(?:t)?|i\s+said|make\s+it|on|at)\s+)*(?<b>[^,.;?!\n]{1,30}?)|(?:(?:it['’]?s|it\s+is|its|i\s+mean(?:t)?|i\s+said|make\s+it|on|at)\s+)*(?<b>[^,.;?!\n]{1,30}?)\s*,?\s+not\s+(?:on\s+|at\s+)?(?<a>[^,.;?!\n]{1,30}?))\s*[.!]*\s*$", Loose),
        CsNotZh = new(CsLeadZh + @"(?:不是(?<a>[^，,。？?！!\n]{1,12}?)[，,。\s]*(?:而是|应该是|我说的是|是|要|改成|换成)(?<b>[^，,。？?！!\n]{1,14}?)|(?:应该是|我说的是|是|要)?(?<b>[^，,。？?！!\n是]{1,14}?)[，,\s]*(?:而)?不是(?<a>[^，,。？?！!\n]{1,12}?))(?:吧|了|啦|啊)?[。！!\s]*$", RegexOptions.CultureInvariant),
        CsMeantEn = new(CsLeadEn + @"(?:i\s+mean(?:t)?|i\s+said|(?:it['’]?s|it\s+is|it\s+should\s+be)(?:\s+actually)?|should\s+be|make\s+(?:that|it))\s+(?:on\s+|at\s+)?(?<b>[^,.;?!\n]{1,20}?)\s*[.!]*\s*$", Loose),
        CsValueEn = new(@"^(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?(?:\s*[ap]\.?m\.?)?$|^(?:[01]?\d|2[0-3]):[0-5]\d$|^(?:noon|midnight)$", Loose),
        CsDropEn = new(CsLeadEn + @"(?:(?:don['’]?t|do\s+not)\s+(?:add|save|put|write|keep|include|record)\s+(?:it|that|this|them|that\s+one|this\s+one|the\s+card)(?:\s+(?:in|down|any\s?more|then|yet|to\s+(?:my|the)\s+calendar|in(?:to)?\s+(?:my|the)\s+calendar))*|(?:remove|delete|discard|drop|cancel|clear|dismiss|ignore|close)\s+(?:that|this|the|the\s+last)\s+card|get\s+rid\s+of\s+(?:it|that|this|the)(?:\s+card)?|take\s+(?:it|that|this|that\s+card|the\s+card)\s+(?:out|off|away|down))\s*[.!]*\s*$", Loose),
        CsDropZh = new(CsLeadZh + @"(?:(?:把|将)?(?:这|那|刚才那?|刚刚那?|上面那?)?一?[张个条]?卡片?(?:给我)?(?:删掉|删了|删除|去掉|撤掉|撤了|撤回|取消|关掉|不要了|不要)|(?:删掉|删除|去掉|撤掉|撤回|取消|不要)(?:这|那|刚才那?|刚刚那?|上面那?)一?[张]?卡片?|(?:别|不|不用|不要|先不|先别)(?:加|记|写|放|存)(?:进去|上去|上)?(?:了|吧|这个|那个|这条|那条)*|撤掉|撤了|撤回)(?:吧|了)*[。！!\s]*$", RegexOptions.CultureInvariant),
        CsYesEn = new(CsLeadEn + @"(?:(?:add|save|put|write|confirm|accept|approve|keep)\s+(?:it|that|this|them)(?:\s+(?:in|down|then|please|now|there|for\s+me|to\s+(?:my|the)\s+calendar|in(?:to)?\s+(?:my|the)\s+calendar))*|go\s+ahead(?:\s+and\s+add\s+it)?|that['’]?s\s+(?:right|correct|it)|looks\s+(?:good|right|fine))\s*[.!]*\s*$", Loose),
        CsYesZh = new(CsLeadZh + @"(?:加吧|加上吧?|加进去吧?|写进去吧?|写吧|记上吧?|记吧|存吧|存进去吧?|放进去吧?|确认(?:吧|它|一下)?|(?:你)?(?:帮我)?(?:点|按)(?:一下)?确认吧?|就这样(?:吧)?|没错|就它(?:吧)?|对的?|是的)[。！!\s]*$", RegexOptions.CultureInvariant),
        CsBusyEn = new(CsLeadEn + @"(?:(?:which|what)(?:['’]?s|\s+is|\s+will\s+be)?\s+(?:my\s+|the\s+)?(?:day\s+is\s+(?:my\s+|the\s+)?)?(?<w>busiest|fullest|most\s+(?:busy|packed)|(?:freest|quietest|lightest|emptiest|least\s+busy))(?:\s+day)?)(?<rest>[^?!.\n]{0,30})\s*[?.!]*\s*$|" + CsLeadEn + @"when\s+am\s+i\s+(?:the\s+)?(?<w>busiest|most\s+busy|least\s+busy)(?<rest>[^?!.\n]{0,30})\s*[?.!]*\s*$", Loose),
        CsBusyZh = new(CsLeadZh + @"(?:我)?(?<rest>[^，,。？?！!\n]{0,10}?)(?:我)?(?:哪一?天|哪天|什么时候)(?:我)?(?:的)?(?<w>最忙|(?:事情?|安排|日程|活动|任务)最多|最满|最空|最闲|最不忙|(?:事情?|安排|日程|活动|任务)最少)[呢啊呀]?[？?。\s]*$", RegexOptions.CultureInvariant),
        CsHoursEn = new(CsLeadEn + @"how\s+(?:many\s+hours|much\s+time)(?:\s+(?:of|for|on|in))?\s*(?<k>[a-z]{0,14}?)\s+(?:(?:do|will|did)\s+i\s+(?:have|spend(?:\s+(?:in|on))?|need)|are\s+there|is\s+(?:taken|booked|there))(?<rest>[^?!.\n]{0,40})\s*\?*\s*$", Loose),
        CsHoursZh = new(CsLeadZh + @"(?:我)?(?<rest>(?:今天|明天|后天|(?:这|本|下下?)?个?(?:周|星期|礼拜)(?:[一二三四五六日天]|末)?))(?:我)?(?:的)?(?<k>开会|上课|会议|课|日程|安排|活动)?(?:一共|总共|加起来)?(?:要|有|花|占)?(?:多少|几)(?:个)?(?:小时|钟头)(?:的)?(?<k2>会议?|课|日程|安排|活动)?[呢啊呀]?[？?。\s]*$", RegexOptions.CultureInvariant),
        CsLongerEn = new(CsLeadEn + @"(?:(?:can|could|should|shall)\s+(?:we|i|you)\s+|i\s+(?:want|need|would\s+like)\s+(?:to\s+)?|let['’]?s\s+)*(?:make|keep|have|want|need)\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{3,40}?)\s+(?:to\s+be\s+)?(?:a\s+(?:bit|little)\s+|much\s+)?(?:shorter|longer|briefer)\s*[?.!]*\s*$|" + CsLeadEn + @"(?:shorten|extend|lengthen|prolong)\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{3,40}?)(?:\s+a\s+(?:bit|little))?\s*[?.!]*\s*$", Loose),
        CsLongerZh = new(CsLeadZh + @"(?:把|将)?(?<x>[^，,。？?！!\n]{2,14}?)(?:的?时间)?(?:能不能|可不可以|能|可以|要|想)?(?:(?:改|弄|变|开|搞)(?:得|的)?)?(?:再)?(?:短|长|久)(?:一?点|一些|些)?(?:吗|么|吧|行吗|可以吗)?[？?。！!\s]*$|" + CsLeadZh + @"(?:缩短|延长)(?:一下)?(?<x>[^，,。？?！!\n]{2,14}?)(?:的?时间)?(?:吧|吗)?[？?。！!\s]*$|" + CsLeadZh + @"(?:把|将)?(?<x>[^，,。？?！!\n]{2,14}?)(?:的?时间)?(?:缩短|延长)(?:一下|一点|一些)?(?:吧|吗)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        CsWeekEn = new(CsLeadEn + @"(?:(?:what|which)\s+(?:teaching\s+|study\s+|academic\s+)?week\s+(?:of\s+(?:the\s+|this\s+)?(?:sem(?:ester)?|term|course|class)\s+)?(?:is\s+(?:it|this)|are\s+we\s+(?:in|on|at)|r\s+we\s+(?:in|on|at))(?:\s+(?:now|today|currently|of\s+(?:the\s+)?(?:sem(?:ester)?|term)))*|what['’]?s\s+the\s+week\s+(?:number|now))\s*\?*\s*$", Loose),
        CsWeekZh = new(CsLeadZh + @"(?:请问)?(?:现在|今天|这|这周|本周|目前)?(?:是)?(?:这)?(?:学期的?|教学周的?)?第几(?:个)?(?:教学)?周(?:了)?[啊呀呢]?[？?。\s]*$", RegexOptions.CultureInvariant),
        CsHelloEn = new(@"^\s*(?:hi|hello|hey|yo|hiya|helo|good\s+(?:morning|afternoon|evening|day)|morning|are\s+you\s+(?:there|here|awake|ok(?:ay)?)|(?:any|some)(?:one|body)\s+(?:there|here)|you\s+there|how\s+are\s+you(?:\s+doing)?|what['’]?s\s+up|sup)(?:\s+(?:there|again|today|everyone|cogni\w*|assistant|bot))*\s*[?.!~]*\s*$", Loose),
        CsHelloZh = new(@"^\s*(?:你好|您好|嗨|嘿|哈喽|哈啰|在吗|在不在|在么|有人吗|早(?:上好|安)?|上午好|中午好|下午好|晚上好)(?:啊|呀|哦|哈)?[？?。！!~～\s]*$", RegexOptions.CultureInvariant),
        CsByeEn = new(@"^\s*(?:ok(?:ay)?[,\s]+)?(?:(?:good\s?)?bye(?:\s?bye)?|see\s+(?:you|ya|u)(?:\s+(?:later|tomorrow|soon|around))?|cya|good\s?night|gtg|talk\s+(?:to\s+you\s+)?later|i['’]?m\s+(?:off|going|done\s+for\s+(?:today|now)))(?:\s+(?:then|now|everyone))?\s*[.!~]*\s*$", Loose),
        CsByeZh = new(@"^\s*(?:好的?[，,\s]*)?(?:拜拜|再见|晚安|回头见|明天见|下次见|我(?:先)?(?:走|撤|睡|下)了|(?:今天)?先这样(?:吧)?)(?:啊|呀|哦|啦|咯)?[。！!~～\s]*$", RegexOptions.CultureInvariant),
        CsTripEn = new(@"^\s*(?:(?:and|also|then|ok(?:ay)?|i['’]?m|i\s+am|we['’]?re|i['’]?ll|we['’]?ll|i|we|will|be|going\s+to|have\s+to|need\s+to)[,\s]+)*(?<x>(?:travel(?:l?ing)?|go(?:ing)?|fly(?:ing)?|driv(?:e|ing)|trip|heading|leav(?:e|ing)(?=\s+for))\s+(?:to\s+|for\s+|back\s+to\s+)?[^,.?!\n\d]{2,30}?)\s+(?:on\s+)?(?<d1>[^,.?!\n]{3,20}?)\s*(?:[,;]|\s+and|\s+then)\s*(?:and\s+|then\s+)?(?:(?:i['’]?ll\s+|will\s+)?(?:be\s+|come\s+|coming\s+|get\s+)?(?:back|home)|return(?:ing)?|leav(?:e|ing))\s+(?:home\s+)?(?:on\s+)?(?<d2>[^,.?!\n]{3,20}?)\s*[.!]*\s*$", Loose),
        CsTripZh = new(@"^\s*(?:我们?|咱们?|[，,\s])*(?<d1>[^，,。？?！!\n]{2,8}?)(?:早上|上午|中午|下午|晚上)?(?:要|会|就)?(?<x>(?:去|到|飞|回)[^，,。？?！!\n\d]{1,12}?)[，,\s]*(?:然后|再)?(?<d2>[^，,。？?！!\n]{2,8}?)(?:早上|上午|中午|下午|晚上)?(?:才|再|就)?(?:回来?|返回|返程|回家|回程|回校|回学校)[。！!\s]*$", RegexOptions.CultureInvariant),
        CsLeadDayZh = new(CsLeadZh + @"(?:在)?(?<x>[^，,。？?！!\n]{1,16}?)(?:开始|考试|截止|到期)?(?:之前|以前|前|提前)\s*(?<n>[一二两三四五六七]|\d)\s*(?<u>天|周|个星期|星期)(?:的?时候)?(?:就|再|记得|要|帮我|给我)*(?:提醒|通知|叫)(?:一下)?我?(?:一下|一声)?(?:吧)?[。！!\s]*$|" + CsLeadZh + @"(?:提前\s*(?<n>[一二两三四五六七]|\d)\s*(?<u>天|周|个星期|星期)(?:就|再)*(?:提醒|通知|叫)我(?:去)?(?:准备)?(?<x>[^，,。？?！!\n]{2,16}?))(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        CsLeadDayEn = new(CsLeadEn + @"remind\s+me\s+(?:(?:about|of)\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{2,40}?)\s+)?(?:(?<n>\d|an?|one|two|three|four|five|the)\s+(?<u>days?|weeks?|night)\s+(?:before|ahead\s+of|prior\s+to|early|earlier|in\s+advance))(?:\s+(?:the|my|our)\s+(?<x>[^,.?!\n]{2,40}?)(?:\s+(?:is\s+due|starts|deadline))?)?\s*[.!]*\s*$", Loose);

    private static readonly Regex
        CsEveryDay = new(@"^\s*(?:(?:ok(?:ay)?|yes|yeah|sure|fine|then|please|just)[,\s]+)*(?:add|put|book)\s+(?:it|them|that|those)(?:\s+(?:all|in|down|then|please))*\s*[.!]*\s*$|^\s*yes(?:\s+please)?\s*[.!]*\s*$|^(?:那|就|好的?|行|可以|嗯|[，,\s])*(?:都)?(?:加上|加吧|加进去|放进去|记上|加)(?:吧|了)?[。！!\s]*$|^(?:好的?|可以|行|要)(?:吧)?[。！!\s]*$|" + CsLeadEn + @"(?:(?:add|put|make|create|i\s+want|one|an?\s+entry|entries)\s+)*(?:(?:for|on)\s+)?(?:every\s*(?:single\s+)?(?:day|one)|each\s+(?:day|one)|all\s+(?:of\s+(?:them|the\s+days)|(?:the\s+|those\s+)?(?:\w+\s+)?days|\d+|two|three|four|five|six|seven)|all|the\s+whole\s+(?:trip|time|stay|period))(?:\s+please)?\s*[.!]*\s*$"
            + "|" + CsLeadZh + @"(?:我要|要)?(?:每一?天|天天|所有(?:的)?(?:天|日子)|全部|整[个段](?:行程|时间)?|[两二三四五六七八九十\d]+天)(?:都|全)?(?:要|加|记|放|写)?(?:一条|上|进去)?(?:都)?(?:加|要)?(?:吧|了)?[。！!\s]*$", Loose),
        CsOneDay = new(CsLeadEn + @"(?:(?:add|put|make)\s+)?(?:(?:only|just)\s+)*(?:(?:for|on)\s+)?(?:(?:the\s+)?(?:(?<n>first|1st|second|2nd|third|3rd)|(?<last>last|final))\s+(?:day|one)|one(?:\s+(?:entry|day|of\s+them|is\s+(?:enough|fine|ok(?:ay)?)))?(?:\s+for\s+(?:the\s+whole\s+(?:trip|time|thing)|all|everything))?|a\s+single\s+(?:entry|one|day))(?:\s+(?:only|please|is\s+(?:enough|fine|ok(?:ay)?)))*\s*[.!]*\s*$"
            + "|" + CsLeadZh + @"(?:只|就|仅)?(?:要|加|记|放)?(?:(?:第(?<n>[一二三四五六七\d])天|头一天|(?<last>最后一天|末天))(?:的)?|(?:其中)?一[条天个])(?:就)?(?:加|要|记)?(?:就?(?:行|好|可以|够)了?|吧|了)*[。！!\s]*$", Loose),
        CsRemindOnly = new(@"^\W*(?:(?:and|also|ok(?:ay)?|then|please|pls|can\s+you|could\s+you)[,\s]+)*remind\s+me\s+(?:about\s+it\s+)?(?:(?:the\s+)?(?:day|night|evening|morning)\s+before|(?:\d{1,3}|an?|half\s+an|one|two)\s*(?:minutes?|mins?|hours?|hrs?|days?)\s+(?:before(?:hand)?|earlier|ahead))(?:\s+(?:please|pls))?\W*$"
            + @"|^\W*(?:那么?|到时候?|记得|再|也|还要|[，,\s])*(?:提前(?:一天|[\d一二两三半]+个?半?(?:小时|分钟|钟头|天))|前一天(?:晚上)?)(?:再|要|帮我|记得)*提醒(?:一下)?我?(?:一下)?(?:吧|啊|哦)?\W*$", Loose),
        CsUndecided = new(CsLeadEn + @"(?:(?:it['’]?s\s+|i['’]?m\s+|i\s+am\s+|it\s+is\s+|that['’]?s\s+)?(?:still\s+)?(?:not\s+(?:sure|decided|fixed|set|known|certain)|undecided|unknown|tbd|tbc|unsure)|(?:i\s+)?(?:really\s+)?(?:don['’]?t|do\s+not|dunno)(?:\s+know)?|no\s+(?:idea|time|exact\s+time|fixed\s+time)|dunno|idk|any\s*time|whenever|(?:i['’]?ll\s+)?(?:tell|let)\s+you\s+(?:know\s+)?later|later|no\s+clue)(?:\s+(?:yet|now|for\s+now|right\s+now|what\s+time|the\s+time|about\s+(?:it|that|the\s+time)))*\s*[.!]*\s*$"
            + "|" + CsLeadZh + @"(?:时间|几点|钟点|具体(?:时间|几点)?|这个)?(?:我)?(?:也|都|现在|目前)?(?:还)?(?:没有?定(?:下来|好)?|没确定|不(?:太|大)?(?:知道|确定|清楚|晓得)|没说|未定|待定|再说|到时候再说|以后再说|之后再说|随便|都行|都可以|没想好|说不准|不好说)(?:几点|时间|呢|啊|吧|了|先|先?(?:记|放)(?:着|上)|[，,\s])*[。！!\s]*$", Loose);

    /// <summary>12-25: "Add an entry for every day, or for only one of them?" was answered with "every day" and asked again; 「几点？没定可以先记成全天。」 with 「没定」 and asked again.</summary>
    private async Task<(ChatReply? Reply, string Message)> AnsweredPlainlyAsync(string message, CancellationToken ct)
    {
        // "before the group meeting" to "when is it due?": the day before it, whatever a model would read in it (3B, 12-26)
        if (CurrentFrame is { Waiting: "due", IsTask: true, NoDue: false, Date: null } && message.Length is > 3 and <= 60 && TrBeforeOnly.IsMatch(message) && !AsksByForm(message) && await TpDayAsync(message, ct).ConfigureAwait(false) is { } eve0) return (null, DayText(eve0, !message.Any(SearchTerms.IsCjk)));
        if (message.Length > 60 || message.Contains('\n') || CurrentFrame is not { Waiting: "conflict" or "time" or "date" or "title" or "ampm" } open) return (null, message);
        var english = !message.Any(SearchTerms.IsCjk);
        // "change it to 3 to 5", "and move it to Saturday" while the half of the day is asked: the same sentence with the other hours or the other day
        if (open is { Waiting: "ampm", StagedIds.Count: 0, IsTask: false, TimeWords: { Length: > 0 } hours0 } && (english ? CsAnewEn : CsAnewZh).Match(message) is { Success: true } anew && anew.Groups["w"].Value.Trim() is { Length: > 0 } other)
        {
            var byHour = HourSaid.IsMatch((english ? "at " : string.Empty) + other) || BareHourIn((english ? "at " : string.Empty) + other) is not null || english && Regex.IsMatch(other, @"^\d{1,2}(?:[:.]\d\d)?\s*(?:to|-|–|till|until)\s*\d{1,2}(?:[:.]\d\d)?$", Loose);
            var words = SaysDay(other) && !byHour ? open.DateWords : !SaysDay(other) && byHour ? hours0 : null;
            if (words is { Length: > 0 } && open.Said.IndexOf(words, StringComparison.Ordinal) is >= 0 and var there0)
            {
                _frame = null;
                return (null, open.Said.Remove(there0, words.Length).Insert(there0, other));
            }
        }

        // "not Friday", "Monday and Wednesday" of the days offered (12-26: "drop the Friday one" had put down Friday); what stands on the days of a trip
        if (OfTheDaysOffered(open, message, english) is { } leftDays) return (null, leftDays);
        if (await ClashOfSpanAsync(open, message, ct).ConfigureAwait(false) is { } clash) return (clash, message);
        if (open.Waiting == "conflict" && open.StagedIds.Count == 0 && TrNone.IsMatch(message)) return (null, english ? "never mind" : "算了");
        if (open.Waiting == "title") return await NoNameYetAsync(message, open, english, ct).ConfigureAwait(false);
        // "leave that", 「不动」; "whats monday look like now"; "start 7am", 「早上七点出发」
        if (open.StagedIds.Count == 0 && SlLeaveIt.IsMatch(message)) return (null, english ? "never mind" : "算了");
        // "remind me the day before" while the half of the day is asked: how early it reminds is said, and the question comes once more ("Which day is day before?", 4B, 12-26)
        if (open is { IsTask: false, StagedIds.Count: 0, Title.Length: > 1 } && CsRemindOnly.IsMatch(message))
        {
            var once = await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);
            return (once with { Answer = FrameMessages.T12(LeadNow()) + "\n" + once.Answer }, message);
        }

        if ((english ? SlLooksEn : SlLooksZh).IsMatch(message) && await SlPlainerAsync(message.Trim(), english, _turnNo - 1, ct).ConfigureAwait(false) is { } dayAsked) return (null, dayAsked);
        // "7 or 8" to "What time?": which of the two is asked
        if (open.Waiting is "time" or "ampm" && SlTwoHours.Match(message) is { Success: true } hours2 && hours2.Groups["a"].Value.Trim() != hours2.Groups["b"].Value.Trim()) return (Wait(open, open.Waiting, FrameMessages.T295(hours2.Groups["a"].Value.Trim(), hours2.Groups["b"].Value.Trim())), message);
        if (SlStartAt.Match(message) is { Success: true } startAt) message = (english ? "at " : string.Empty) + startAt.Groups["h"].Value.Trim();
        // "afternoon at the mall", 「下午，在学校门口」: the half of the day, and the place with it
        if (open is { IsTask: false } && SlHalfPlace.Match(message) is { Success: true } both && Regex.Replace(both.Groups["p"].Value.Trim(), @"^(?:at|in|on|在|去)\s*", string.Empty, Loose).Trim() is { Length: > 1 } itsPlace && !SaysDay(itsPlace) && !HourSaid.IsMatch(itsPlace) && !(english && NoPlaceAtAll.IsMatch(itsPlace)))
        {
            open.Place = Regex.Replace(itsPlace, @"^the\s+", string.Empty, Loose);
            return (null, both.Groups["h"].Value);
        }

        // "with Dr Tan in his office", 「和谭老师，在他办公室」: both are kept, and the question stays
        if (open is { IsTask: false, Title.Length: > 1, StagedIds.Count: 0 } && TrWithAtPlace.Match(message) is { Success: true } withPlace && WithThem(withPlace.Groups["w"].Value, english, open.Title) is { } both2
            && Regex.Replace(withPlace.Groups["p"].Value.Trim(), @"^(?:at|in|在|去)\s*", string.Empty, Loose).Trim() is { Length: > 1 } place2 && !SaysDay(place2) && !HourSaid.IsMatch(place2))
        {
            (open.Title, open.Place) = (both2, Regex.Replace(place2, @"^the\s+", string.Empty, Loose));
            var again2 = await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);
            return (again2 with { Answer = PromptLanguage.A("记下了。", "Noted. ", "Sudah dicatat. ") + again2.Answer }, message);
        }

        // "and with Ben at 7pm", 「和小林，晚上七点」: who comes along goes into the name, and the hour is the answer
        if (open is { IsTask: false, Title.Length: > 1 } && SlWithAt.Match(message) is { Success: true } withAt && WithThem(withAt.Groups["w"].Value, english, open.Title) is { } wider)
        {
            open.Title = wider;
            return (null, withAt.Groups["r"].Value);
        }

        // "add pick up mum at 3" to "which day is …?": another thing, and the first one is left out and said so
        if (SlNewThing(message, open, english) is { } newThing)
        {
            _frame = null;
            return (null, newThing);
        }

        // "cancel that", 「删掉它」, and "no" to "which day?"
        if (DropsWhatIsAsked(message, open.Waiting, english)) return (null, english ? "never mind" : "算了");
        // "how long is it", "what time then" while the day is asked: there is nothing to tell yet, and the question stands
        if (open.StagedIds.Count == 0 && NxOfIt.IsMatch(message)) return (await NextStepAsync(open, open.Said, ct).ConfigureAwait(false), message);
        // how long it takes, or where it is, said while the hour or the day is asked for: kept, and the question stays ("make it 2 hours" was forgotten, 12-25)
        if (open is { IsTask: false, Waiting: "time" or "date" or "ampm" } && !AsksByForm(message))
        {
            var kept = false;
            if ((SlLongIs.Match(message) is { Success: true } longIs ? RelativeDates.LongIn(longIs.Groups["l"].Value) : LongAlone(message)) is > 0 and < 24 * 60 and var minutes && !SaysWhen(message)) (open.Takes, kept) = (minutes, true);
            else if ((PlaceAlone(message) ?? (CsPlace.Replace(message, string.Empty).Trim(' ', '.', '。', '!', '！', '，', ',') is { Length: > 1 } bare && PlaceInName.IsPlace(bare) ? bare : null)) is { } place && !SaysDay(message)) (open.Place, kept) = (Regex.Replace(place, @"^the\s+", string.Empty, Loose), true);
            if (!kept && open.Title.Length > 1 && WithThem(message, english, open.Title) is { } whole) (open.Title, kept) = (whole, true);
            if (kept)
            {
                var again = await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);
                return (again with { Answer = PromptLanguage.A("记下了。", "Noted. ", "Sudah dicatat. ") + again.Answer }, message);
            }
        }

        if (open.Waiting == "ampm") return (null, message);
        // 「三点」, "the first one" to "you gave more than one time. Which one?"
        if (open.Waiting == "conflict" && !open.InARow && message.Length <= 40 && (open.TimeOptions.Count == 2 && open.Start is null ? open.TimeOptions.Select(o => o.Text).ToList() : open.DateOptions.Count == 2 && open.Date is null ? open.DateOptions.Select(o => o.Text).ToList() : null) is [var opt1, var opt2]
            && SlPicked(message, opt1, opt2) is { } chosen) return (null, chosen);
        if (open is { Waiting: "time", IsTask: false, Start: null, AllDay: false, Date: { } on, EndWords: null })
        {
            // not known yet: put down as all day, and said so
            if (CsUndecided.IsMatch(message))
            {
                _hourUnknown = true;
                try
                {
                    var step = await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);
                    return (step with { Answer = step.Answer + "\n" + FrameMessages.T214() }, message);
                }
                finally
                {
                    _hourUnknown = false;
                }
            }

            if (NxOneAlone.IsMatch(message)) return (null, "1点");   // 「一点」 as the answer to "what time?" is no "a bit"
            if (CsHalf.Match(message) is { Success: true } part)
            {
                open.Half = part.Groups["am"].Success ? "上午" : part.Groups["noon"].Success ? "中午" : part.Groups["pm"].Success ? "下午" : "晚上";
                return (Wait(open, "time", FrameMessages.T273(open.Title, on, open.Half), [new ChatAction(FrameMessages.AllDay(), Act(open, "allday"))]), message);
            }

            if (CsSameHour.Match(message) is { Success: true } same && await SaidThingAsync(same.Groups["x"].Value, ct).ConfigureAwait(false) is [var it] && FxClock(FxHours.Match(it.Line).Groups["a"]) is { } from)
                return (null, (english ? "at " : string.Empty) + Plainly(from, english) + (FxClock(FxHours.Match(it.Line).Groups["b"]) is { } until ? (english ? " to " : "到") + Plainly(until, english) : string.Empty));
            return (null, message);
        }

        if (open is { Waiting: "date", IsTask: false, Date: null })
        {
            if (CsSameDay.Match(message) is { Success: true } day && await SaidThingAsync(day.Groups["x"].Value, ct).ConfigureAwait(false) is [var its]) return (null, DayText(its.Day, english));
            if (CsUndecided.IsMatch(message) && open.Title.Length > 0) return (Wait(open, "date", FrameMessages.T273NoDay(open.Title)), message);
            return (null, message);
        }

        return (null, DaysOfThat(message, open, english));
    }

    private static readonly Regex
        CsLeadAloneZh = new(CsLeadZh + @"(?:提前|前)\s*(?<n>[一二两三四五六七]|\d)\s*(?<u>天|周|个星期|星期)(?:的?时候)?(?:就|再|记得|要|帮我|给我)*(?:提醒|通知|叫)(?:一下)?我?(?:一下|一声)?(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        CsPlace = new(@"^\s*(?:(?:and|oh|ok(?:ay)?|so|it['’]?s|at|in|the\s+place\s+is|location)[:,\s]+)*|^(?:在|去|到|地[点方](?:是|在)?|就在|那|就|嗯|哦|[，,\s])*|(?:吧|好了|就行|那里|那边|见)+[。！!\s]*$", Loose),
        CsWrongEn = new(@"^\s*(?:(?:no+|nope|nah|wait|sorry|oops|actually|hmm+|wrong)[,.\s]+)+(?:(?:i\s+mean(?:t)?|make\s+it|on|at|it['’]?s|should\s+be)\s+)?(?<b>[^,.;?!\n]{1,24}?)\s*[.!]*\s*$", Loose),
        CsAnewEn = new(@"^\s*(?:(?:and|no|sorry|actually|wait|ok(?:ay)?|oh|then)[,\s]+)*(?:can\s+you\s+)?(?:change|move|make|put|set|switch)\s+(?:it|that)\s+(?:(?:to|at|on|for|from)\s+)*(?<w>[^,?!\n]{1,30}?)(?:\s+(?:please|instead|then))?\s*[.!]*\s*$", Loose),
        CsAnewZh = new(@"^(?:(?:不对|不是|不|哦|那么?|还是|算了|等等)[，,\s]*)*(?:把)?(?:它|这个)?(?:改|换|挪|移|调)(?:到|成|为|在)?(?<w>[^，,。？?！!\n]{1,14}?)(?:吧|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        // "done?", 「加好了吗」 with the card waiting: it still waits for the button
        CsDoneYet = new(@"^\W*(?:(?:so|ok(?:ay)?|and|is\s+(?:it|that)|are\s+we|all)\s+)*(?:done|set|saved|added|finished|good\s+to\s+go)\s*(?:now|then|already)?\s*\?+\s*$|^(?:那么?|现在|这样|就|这就|[，,\s])*(?:弄|加|存|记|放|搞|做|添)?(?:好|完)了(?:吗|么|没有?|吧)[？?。\s]*$|^(?:那|这样|就)*好了[。！!\s]*$", Loose),
        CsWrongZh = new(@"^(?:(?:不对|不是|错了|说错了|写错了|搞错了|记错了|等等|不|啊|哦|抱歉)[，,。\s]*)+(?:是|应该是|我说的是|改成|改到|要)?(?<b>[^，,。？?！!\n]{1,14}?)(?:吧|啦|啊)?[。！!\s]*$", RegexOptions.CultureInvariant),
        CsHalf = new(CsLeadEn + @"(?:(?:maybe|probably|perhaps|i\s+think|some\s*time|say)\s+)*(?:(?:in|at|during)\s+)?(?:the\s+)?(?:(?:late|early|mid)\s+)?(?:(?<am>mornings?|before\s+lunch)|(?<noon>noon|midday|lunch\s*time)|(?<pm>afternoons?|after\s+lunch)|(?<eve>evenings?|nights?|tonight|after\s+dinner|dinner\s*time))(?:\s+(?:maybe|probably|i\s+think|please|is\s+(?:fine|ok(?:ay)?|good)|works|then|time))*\s*[.!]*\s*$"
            + "|" + CsLeadZh + @"(?:大概|可能|应该|估计|放|在|是)*(?:(?<am>早上|上午|早晨|午饭前|中饭前)|(?<noon>中午|正午)|(?<pm>下午|午后|午饭后|中饭后|吃完午饭)|(?<eve>晚上|傍晚|夜里|晚饭后|吃完晚饭|晚饭时间?))(?:的时候|那会儿?|左右|吧|好了|就行|可以|都行)*[。！!\s]*$", Loose),
        CsSameHour = new(CsLeadEn + @"(?:at\s+)?(?:the\s+)?same\s+(?:time|hours?)\s+(?:as|with|like)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{2,40}?)\s*[.!]*\s*$|" + CsLeadZh + @"(?:和|跟|与|同)(?<x>[^，,。？?！!\n]{2,16}?)(?:是|用|在)?(?:的)?(?:同一?个?(?:时间|钟点|点)|一样的?(?:时间|钟点|点)|(?:时间|钟点)一样)(?:吧|就行|好了)*[。！!\s]*$", Loose),
        CsSameDay = new(CsLeadEn + @"(?:on\s+)?(?:the\s+)?same\s+(?:day|date)\s+(?:as|with|like)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\n]{2,40}?)\s*[.!]*\s*$|" + CsLeadZh + @"(?:和|跟|与|同)(?<x>[^，,。？?！!\n]{2,16}?)(?:是|在)?(?:的)?(?:同一?天|一样的?(?:日子|日期)|(?:日子|日期)一样)(?:吧|就行|好了)*[。！!\s]*$", Loose);

    private static string DaysOfThat(string message, OpenFrame open, bool english)
    {
        if (open.Waiting != "conflict" || !open.InARow || open.DateOptions.Count < 2 || open.Date is not null) return message;
        if (CsEveryDay.IsMatch(message)) return english ? "all of them" : "都加";
        if (CsOneDay.Match(message) is not { Success: true } one) return message;
        var n = one.Groups["last"].Success ? open.DateOptions.Count - 1 : one.Groups["n"].Value.ToLowerInvariant() switch { "second" or "2nd" or "二" or "2" => 1, "third" or "3rd" or "三" or "3" => 2, "四" or "4" => 3, "五" or "5" => 4, "六" or "6" => 5, "七" or "7" => 6, _ => 0 };
        return n < open.DateOptions.Count ? open.DateOptions[n].Text : message;
    }

    /// <summary>What is said of the one waiting card, in the words its rules know; the same message when it is something else.</summary>
    private string SaidOfCard(string message, bool english)
    {
        if (message.Length > 70 || CurrentFrame is not { Waiting: "none", StagedIds.Count: > 0 } open || PendingStaged(open) is not { Count: > 0 } cards) return message;
        var fresh = _lastMade is var (_, made) && _turnNo - made <= 1 || _lastRevised is { } last && _turnNo - last.Turn <= 1;
        if ((english ? CsDropEn : CsDropZh).IsMatch(message) && (fresh || Regex.IsMatch(message, @"卡片|\bcard\b", Loose))) return english ? "never mind" : "算了";
        // "cancel that" two or three turns later, with nothing else told of since
        if (cards is [var last0] && TmDropsIt.IsMatch(message) && (fresh || _lastMade is var (_, put0) && _turnNo - put0 <= 6 && (_listedTurn <= put0 || _dayListed is [var told0] && told0.Contains(PlannerTools.SplitPlace(last0.Title).Title.Trim(), StringComparison.Ordinal)))) return english ? "never mind" : "算了";
        // "ok add it", "with a friend" two or three turns later, with nothing else told of since
        var still = !fresh && cards is [_] && _lastMade is var (_, put1) && _turnNo - put1 <= 5 && (_listedTurn <= put1 || _dayListed is null || _dayListed is [var told1] && told1.Contains(PlannerTools.SplitPlace(cards[0].Title).Title.Trim(), StringComparison.Ordinal)) && !(_lastAtOnce?.Turn > put1);
        if ((fresh || still && Regex.IsMatch(message, @"\b(?:add|save|put|write|confirm)\b|加|放|记|存|确认", Loose)) && (english ? CsYesEn : CsYesZh).IsMatch(message)) return english ? "yes" : "好的";
        if ((fresh || still) && cards is [_] && CsDoneYet.IsMatch(message)) return english ? "yes" : "好的";
        if (still && cards is [var kept] && !AsksByForm(message) && WithThem(message, english, PlannerTools.SplitPlace(kept.Title).Title.Trim()) is { } withFriend) return english ? $"rename the {PlannerTools.SplitPlace(kept.Title).Title.Trim()} to {withFriend}" : $"把{PlannerTools.SplitPlace(kept.Title).Title.Trim()}改名叫{withFriend}";
        if (cards is not [var alone] || !fresh || AsksByForm(message)) return message;
        // "no thursday", 「不对，周四」
        if ((english ? CsWrongEn : CsWrongZh).Match(message) is { Success: true } wrong && wrong.Groups["b"].Value.Trim() is { Length: > 0 } right && IsDayOrHour(right)) return (english ? "make it " : "改到") + right;
        var name = PlannerTools.SplitPlace(alone.Title).Title.Trim();
        if (WithThem(message, english, name) is { } withThem) return (english ? "call it " : "名字改成") + withThem;
        if ((english ? CsNotEn : CsNotZh).Match(message) is { Success: true } not)
        {
            var (a, b) = (not.Groups["a"].Value.Trim(), not.Groups["b"].Value.Trim());
            if (IsDayOrHour(b)) return english ? "make it " + b : "改到" + b;
            // 「不是健身，是打羽毛球」, "it's badminton not gym"
            if (!IsDayOrHour(a) && ContentOf(b).Length > 0 && (LooselyCalled(a, [name]) is not null || OtherTongue.Alike(a, name))) return english ? "call it " + b : "名字改成" + b;
            return message;
        }

        if (english && CsMeantEn.Match(message) is { Success: true } meant && CsValueEn.IsMatch(meant.Groups["b"].Value.Trim())) return "make it " + meant.Groups["b"].Value.Trim();
        return message;

        bool IsDayOrHour(string s) => ContentOf(IntentFrame.WithoutDatesAndTimes(s)).Length == 0 && (SaysDay(s) || HourSaid.IsMatch((english ? "at " : string.Empty) + s)) || english && CsValueEn.IsMatch(s) || BareHourIn(s) is not null && ContentOf(IntentFrame.WithoutDatesAndTimes(s)).Length == 0;
    }

    /// <summary>"with Mia", 「和小林」, right after the card or while its hour is asked for: whom it is with belongs to its name.</summary>
    private string? WithThem(string message, bool english, string name)
    {
        if ((english ? CsWithEn : CsWithZh).Match(message) is not { Success: true } m || m.Groups["w"].Value.Trim() is not { Length: > 0 } who || SaysDay(who) || HourSaid.IsMatch(who) || CsNobody.IsMatch(who) || name.Length < 2 || message.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(who, StringComparison.OrdinalIgnoreCase)) return null;
        return english ? $"{name} with {who}" : CsDoes.IsMatch(name) ? $"和{who}{name}" : $"{name}（和{who}）";
    }

    private static readonly Regex
        CsWithEn = new(@"^\s*(?:(?:and|oh|ok(?:ay)?|no|so|also|it['’]?s|it\s+is|its|that['’]?s)[,\s]+)*(?:with|invite|i(?:['’]?m|\s+am)\s+going\s+with)\s+(?<w>[^,.?!\n\d]{2,30}?)(?:\s+(?:please|too|as\s+well))*\s*[.!]*\s*$", Loose),
        CsWithZh = new(@"^(?:(?:不对|哦|对了|嗯|那|是|也|还)[，,\s]*)*(?:(?:和|跟|与|叫上|约上|喊上)(?<w>[^，,。？?！!\s的\d]{1,8}?)(?:一起|一块儿?)?|(?:叫|约|喊)(?<w>[^，,。？?！!\s的\d]{1,8}?)(?:一起|一块儿?))(?:去|来|吧|哦|啊)?[。！!\s]*$", RegexOptions.CultureInvariant),
        CsNobody = new(@"谁|哪些|什么人|几个人|[那这][个次场节]|不|没|了$|开会|说好|商量|外卖|车$|^(?:who|whom)\b|^(?:me|you|it|that|this|the\s+card|pleasure|care|我|你|它|这个|那个|昨天|今天|之前|以前|上次|平时|刚才)$|(?:一样|冲突|有关|相同|差不多)$", Loose),
        CsDoes = new(@"^(?:吃|喝|打|看|去|开|见|做|逛|聊|玩|聚|讨论|复习|上|跑|游|唱|爬|买|写|练|学(?!习(?:小组|会|计划|班|日))|约)", RegexOptions.CultureInvariant);

    private bool PlanJustTalkedOf() => _planTalk is { } talk && _turnNo - talk.Turn <= 1;

    private static bool WeekNowAsked(string message) => message.Length <= 60 && (message.Any(SearchTerms.IsCjk) ? CsWeekZh : CsWeekEn).IsMatch(message);

    /// <summary>The entry whose new length was asked for: "30 minutes" is the answer to it.</summary>
    private (string Name, int Turn)? _longAsked;

    /// <summary>Plain questions about what stands there: which day has most of it, how many hours, a length that is not said, the week of the term, a hello with no model to say it.</summary>
    private async Task<(ChatReply? Reply, string Message)?> PlainlyAskedAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90) return null;
        if (_longAsked is var (which, asked) && _turnNo - asked <= 2 && LongAlone(message) is > 0 and < 24 * 60 and var minutes)
        {
            _longAsked = null;
            return (null, english ? $"make the {which} {minutes} minutes long" : $"把{which}改成{minutes}分钟");
        }

        // "morning" after "in the morning or in the evening?" is the answer to it
        if (OnDevice.Reasoning(Models) is null && !(_changeAsk is { } unanswered && _turnNo - unanswered.Turn == 1))
        {
            if (_turns.Count > 0 && (english ? CsHelloEn : CsHelloZh).IsMatch(message)) return (FrameReply(FrameMessages.T272Hello()), message);
            if ((english ? CsByeEn : CsByeZh).IsMatch(message)) return (FrameReply(FrameMessages.T272Bye()), message);
        }

        if ((english ? CsBusyEn : CsBusyZh).Match(message) is { Success: true } busy)
        {
            if (!Regex.IsMatch(busy.Groups["w"].Value, "忙|多|满|busiest|fullest|most", Loose) || busy.Groups["w"].Value.Contains('不')) return (null, english ? "when am I free " + (busy.Groups["rest"].Value.Trim() is { Length: > 0 } on ? on : "this week") : (busy.Groups["rest"].Value is { Length: > 0 } z ? z : "这周") + "什么时候有空");
            if (await InSpanAsync(busy.Groups["rest"].Value.Trim(), english, ct).ConfigureAwait(false) is { Count: > 0 } there)
            {
                var most = there.GroupBy(a => a.Day.Date).ToList();
                var top = most.Max(g => g.Count());
                var days = most.Where(g => g.Count() == top).ToList();
                var lines = days.SelectMany(g => g).Select(a => a.Line).Take(12).ToList();
                return (Listed(message, FrameMessages.T272Busy([.. days.Select(g => g.Key)], top, lines), lines), message);
            }
        }

        if ((english ? CsHoursEn : CsHoursZh).Match(message) is { Success: true } hours)
        {
            var kind = hours.Groups["k"].Value + hours.Groups["k2"].Value;
            var its = (await InSpanAsync(hours.Groups["rest"].Value.Trim(), english, ct).ConfigureAwait(false)).Where(a => !a.Task && (!Regex.IsMatch(kind, "^会|开会|会议|meeting", Loose) || TitleMeet.IsMatch(a.Title)) && (!Regex.IsMatch(kind, "课|class|lecture", Loose) || TitleClass.IsMatch(a.Title))).ToList();
            var spans = its.Select(a => (a.Line, From: FxClock(FxHours.Match(a.Line).Groups["a"]), To: FxClock(FxHours.Match(a.Line).Groups["b"]))).Where(s => s is { From: not null, To: not null }).ToList();
            if (spans.Count > 0) return (Listed(message, FrameMessages.T272Hours((int)spans.Sum(s => (s.To!.Value - s.From!.Value).TotalMinutes), [.. spans.Select(s => s.Line)]), [.. spans.Select(s => s.Line)]), message);
        }

        if ((english ? CsLongerEn : CsLongerZh).Match(message) is { Success: true } longer && !WorkNow.WantsText(message) && await SaidThingAsync(longer.Groups["x"].Value, ct).ConfigureAwait(false) is [{ Task: false } thing])
        {
            _longAsked = (PlannerTools.SplitPlace(thing.Title).Title.Trim(), _turnNo);
            return (Listed(message, FrameMessages.T272Long(thing.Line, PlannerTools.SplitPlace(thing.Title).Title.Trim(), !Regex.IsMatch(message, "long|extend|length|prolong|长|久", Loose)), [thing.Line]), message);
        }

        // "travel to Penang on 2 January, back on 4 January", 「1月2号去槟城，4号回来」
        if ((english ? CsTripEn : CsTripZh).Match(message) is { Success: true } trip && !HourSaid.IsMatch(message) && OneDay(trip.Groups["d1"].Value, null) is { } first && OneDay(trip.Groups["d2"].Value, first) is { } until && until > first && (until - first).TotalDays <= 31)
            return (null, english ? $"add {trip.Groups["x"].Value.Trim()} from {DayText(first, true)} to {DayText(until, true)}" : $"加个日程，{DayText(first, false)}到{DayText(until, false)}{trip.Groups["x"].Value.Trim()}");

        // 「期末前两天提醒我」, "remind me the day before the final": one setting for all of them; what does work is said
        if (((english ? CsLeadDayEn : CsLeadAloneZh).Match(message) is { Success: true } alone ? alone : (english ? CsLeadDayEn : CsLeadDayZh).Match(message)) is { Success: true } lead && (lead.Groups["x"].Value is { Length: > 1 } x ? await SaidThingAsync(x, ct).ConfigureAwait(false) : await TalkedOfAsync(ct).ConfigureAwait(false)) is [var it])
        {
            var n = lead.Groups["n"].Value.ToLowerInvariant() is var said && int.TryParse(said, NumberStyles.None, CultureInfo.InvariantCulture, out var digits) ? digits : said switch { "两" or "二" or "two" => 2, "三" or "three" => 3, "四" or "four" => 4, "五" or "five" => 5, "六" => 6, "七" => 7, _ => 1 };
            var on = it.Day.Date.AddDays(-n * (Regex.IsMatch(lead.Groups["u"].Value, "周|星期|week", Loose) ? 7 : 1));
            var title = PlannerTools.SplitPlace(it.Title).Title.Trim();
            var how = it.Task ? FrameMessages.T217() : FrameMessages.T32(message.Trim(' ', '.', '。', '!', '！'), LeadNow());
            var reply = Listed(message, FrameMessages.T88Line(it.Line) + "\n" + how + (on >= FrameClock().Date && !(it.Task && n == 1) ? "\n" + FrameMessages.T272OnDay(DayText(on, english), title) : string.Empty), [it.Line]);
            return (it.Task ? reply : WithSettingsButton(reply, ReminderSettingsAction), message);
        }

        return null;

        DateTime? OneDay(string words, DateTime? after)
        {
            var today = FrameClock().Date;
            if (after is { } from && Regex.Match(words, @"^\s*(?:the\s+)?(?<n>\d{1,2})\s*(?:st|nd|rd|th|号|日)?\s*$", Loose) is { Success: true } alone && int.Parse(alone.Groups["n"].Value, CultureInfo.InvariantCulture) is var d && d > from.Day && d <= DateTime.DaysInMonth(from.Year, from.Month)) return new DateTime(from.Year, from.Month, d);
            var plain = RelativeDates.SpelledOut(words, today);
            return ContentOf(IntentFrame.WithoutDatesAndTimes(plain)).Length == 0 && ImageEvents.DatesIn(plain, after ?? today).Select(x => x.Date.Date).Distinct().ToList() is [var day] ? day : null;
        }
    }

    /// <summary>The entries and tasks of the days that are said; of the next seven days when none is.</summary>
    private async Task<List<(string Title, bool Task, string Line, DateTime Day)>> InSpanAsync(string words, bool english, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var days = words.Length > 0 && DayAsked.Read(english ? $"what do I have {words}?" : words + "有什么安排", today) is { Days.Count: > 0 } read ? read.Days.Select(d => d.Date).ToHashSet() : Enumerable.Range(0, 7).Select(i => today.AddDays(i)).ToHashSet();
        return (await AheadAsync(ct).ConfigureAwait(false)).Where(a => days.Contains(a.Day.Date)).Select(a => (a.Title, a.Task, a.Line, a.Day)).ToList();
    }
}

public static partial class FrameMessages
{
    /// <summary>The half of the day was said for "What time?": which hour of it.</summary>
    public static string T273(string title, DateTime day, string half) => PromptLanguage.A($"「{title}」，{PlainDay(day)}{half}几点？没定可以先记成全天。",
        $"\"{title}\", {PlainDay(day)}, {(half switch { "上午" => "in the morning", "中午" => "around noon", "下午" => "in the afternoon", _ => "in the evening" })}. At what time? It can be all day for now.",
        $"\"{title}\", {PlainDay(day)}, waktu {(half switch { "上午" => "pagi", "中午" => "tengah hari", "下午" => "petang", _ => "malam" })}. Pukul berapa? Buat masa ini, entri ini boleh dijadikan entri sepanjang hari.");

    /// <summary>"not sure yet" to "Which day?".</summary>
    public static string T273NoDay(string title) => PromptLanguage.A($"没有日子放不进日历。可以先记成任务，说「加个任务：{title}」就行；日子定了直接告诉我是哪天。", $"Without a day it cannot go into the calendar. It can be a task for now: say \"add a task: {title}\". When you know the day, just tell me.",
        $"Tanpa tarikh, perkara ini tidak boleh dimasukkan ke dalam kalendar. Buat masa ini, jadikannya tugas: taip \"add a task: {title}\". Apabila anda tahu tarikhnya, beritahu saya.");

    public static string T272Hello() => PromptLanguage.A("在的。日程、任务和资料都可以问我，比如「明天有什么安排」。", "Hello. You can ask me about your calendar, your tasks and your materials, for example \"what do I have tomorrow\".",
        "Helo. Anda boleh bertanya tentang kalendar, tugas dan bahan anda, contohnya \"esok ada apa\".");

    public static string T272Bye() => PromptLanguage.A("好的，回头见。", "Bye. See you later.", "Baik, jumpa lagi.");

    private static string PlainDay(DateTime d) => PromptLanguage.A($"{d.Month}月{d.Day}日 {RelativeDates.ZhWeekdays[(int)d.DayOfWeek]}", d.ToString("ddd d MMM", CultureInfo.InvariantCulture), MalayDates.Day(d));

    public static string T272Week(DateTime today) => PromptLanguage.A($"今天是 {PlainDay(today)}。这是学期的第几周，我不知道：日历里没有写学期从哪天开始。课程计划按周写的内容，可以直接问，比如「第 5 周讲什么」。",
        $"Today is {PlainDay(today)}. Which week of the semester it is I don't know: the calendar does not say when the semester began. You can ask what a week of your course plan holds, for example \"what is week 5 about\".",
        $"Hari ini {PlainDay(today)}. Saya tidak tahu sekarang minggu ke berapa dalam semester ini: kalendar tidak menyatakan bila semester bermula. Anda boleh bertanya tentang satu minggu dalam pelan kursus, contohnya \"minggu 5 tentang apa\".");

    public static string T272Busy(IReadOnlyList<DateTime> days, int count, IReadOnlyList<string> lines)
    {
        static string Day(DateTime d) => PlainDay(d);
        return PromptLanguage.A(days.Count == 1 ? $"最忙的是 {Day(days[0])}，有 {count} 件：\n- {string.Join("\n- ", lines)}" : $"{string.Join("、", days.Select(Day))}一样多，每天 {count} 件：\n- {string.Join("\n- ", lines)}",
            days.Count == 1 ? $"The busiest day is {Day(days[0])}, with {count}:\n- {string.Join("\n- ", lines)}" : $"{string.Join(", ", days.Select(Day))} are equally full, with {count} each:\n- {string.Join("\n- ", lines)}",
            days.Count == 1 ? $"Hari paling sibuk ialah {Day(days[0])}, dengan {count} perkara:\n- {string.Join("\n- ", lines)}" : $"{string.Join(", ", days.Select(Day))} sama sibuk, {count} perkara setiap hari:\n- {string.Join("\n- ", lines)}");
    }

    public static string T272Hours(int minutes, IReadOnlyList<string> lines)
    {
        var (h, m) = (minutes / 60, minutes % 60);
        return PromptLanguage.A($"一共 {(h > 0 ? $"{h} 小时" : string.Empty)}{(h > 0 && m > 0 ? " " : string.Empty)}{(m > 0 ? $"{m} 分钟" : string.Empty)}：\n- {string.Join("\n- ", lines)}",
            $"{(h > 0 ? $"{h} hour{(h == 1 ? string.Empty : "s")}" : string.Empty)}{(h > 0 && m > 0 ? " " : string.Empty)}{(m > 0 ? $"{m} minutes" : string.Empty)} in all:\n- {string.Join("\n- ", lines)}",
            $"Jumlahnya {(h > 0 ? $"{h} jam" : string.Empty)}{(h > 0 && m > 0 ? " " : string.Empty)}{(m > 0 ? $"{m} minit" : string.Empty)}:\n- {string.Join("\n- ", lines)}");
    }

    public static string T272Long(string line, string name, bool shorter = true)
    {
        // the end in the example is one this entry can have
        var hours = System.Text.RegularExpressions.Regex.Match(line, @"(\d{1,2}):(\d{2})(?:\s*–\s*(\d{1,2}):(\d{2}))?");
        var from = hours.Success ? int.Parse(hours.Groups[1].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(hours.Groups[2].Value, CultureInfo.InvariantCulture) : 15 * 60;
        var until = hours.Groups[3].Success ? int.Parse(hours.Groups[3].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(hours.Groups[4].Value, CultureInfo.InvariantCulture) : from + 60;
        var minutes = (until - from, shorter) switch { ( > 30, true) => 30, ( > 15, true) => 15, (_, true) => 10, ( < 60, _) => 60, var (long_, _) => long_ + 30 };
        var end = new TimeOnly(0, 0).AddMinutes(Math.Min(from + minutes, 23 * 60 + 45));
        var (zh, en) = ((end.Hour < 12 ? "上午" : string.Empty) + end.ToString("HH:mm", CultureInfo.InvariantCulture), end.ToString("h:mmtt", CultureInfo.InvariantCulture).ToLowerInvariant());
        return PromptLanguage.A($"现在是：{line}。要多长，说「{name}改成{(minutes == 30 ? "半个小时" : minutes == 60 ? "一个小时" : $" {minutes} 分钟")}」，或者「{name}{zh}前结束」就行。", $"It is now: {line}. Say how long it should be, for example \"make the {name} {minutes} minutes long\" or \"end the {name} at {en}\".",
            $"Sekarang: {line}. Nyatakan tempohnya, contohnya \"make the {name} {minutes} minutes long\" atau \"end the {name} at {en}\".");
    }

    public static string T272OnDay(string day, string name) => PromptLanguage.A($"想在那天也看到它，可以说「{day}晚上七点准备{name}」，会另放一条日程。", $"To see it on that day as well, say \"prepare for {name} on {day} at 7pm\": it becomes an entry of its own.",
        $"Untuk melihatnya pada hari itu juga, taip \"prepare for {name} on {day} at 7pm\": satu entri berasingan akan dibuat.");
}
