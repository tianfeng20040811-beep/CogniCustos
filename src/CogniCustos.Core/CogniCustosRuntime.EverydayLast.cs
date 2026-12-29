using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Everyday sentences, what the fourth round of never-seen talks showed (12-28): a word put in front of a name, "give it til half 5", "this sat and next sat", a wish or a resolution that is no task,
/// an exam that is over, half a day late, a sum of parts against one part, the words of a note as they were typed.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        ElFrontEn = new(@"\b(?:put|add|write|stick)\s+(?:the\s+words?\s+)?[""“'‘]?(?<p>[^""”'’,.\n]{1,30}?)[""”'’]?\s+(?:(?<f>in\s+front\s+of|before|(?:at|to)\s+the\s+(?:start|front|beginning)\s+of)|behind|after|(?:at|to)\s+the\s+end\s+of)\s+(?:(?:the|its|that|this|my|our)\s+)?(?:[a-z0-9][a-z0-9 ]{1,40}?['’]?s\s+)?(?:name|title)\b", Loose),
        ElFrontZh = new("(?:名字|标题|名称)(?:的)?(?:(?<f>最?前面?|开头)|最?后面?|末尾|结尾)(?:再|都|也)?(?:加上?|写上?|标上?|放上?|添上?)(?:一?个|一句|几个字)?[「“\"'：:\\s]*(?<p>[^，,。”」\"'\\n]{1,12}?)[」”\"']?(?:这?[两三几]个字|字样)?(?:吧|就行|就好|就可以了?|好了)?[。！!\\s]*$", Loose),
        ElRenames = new(@"^(?:Rename\s+(?<x>.+?)\s+to\s+(?<y>.+?)|把(?<x>.+?)的名字改成(?<y>.+?))[.。]?$", Loose),
        ElTill = new(@"\b(?:give|let|leave)\s+(?:it|that|them|this)\s+(?:run\s+|go\s+(?:on\s+)?|have\s+)?(?:till?|['’]til|until)\s+(?<h>(?:half\s+(?:past\s+)?|quarter\s+(?:past|to)\s+)?\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)(?=\s|[,.;]|$)", Loose),
        ElRightTill = new(@"\bright\s+after\s+(?:that\s+)?(?:till?|until|to)\s+(?<h>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)\W*$", Loose),
        ElNoonZh = new("(?<=[点點:：](?:半|一刻|三刻|[零一二三四五六七八九十\\d]{1,3}分?)?\\s?)(?:到|至|[-~～—])(?:大概|差不多)?中午(?![\\d一二三四五六七八九十])", Loose),
        ElThenNoonZh = new("^(?<a>加[^，]+，[^，。]*[点點:：][^，。]*)，(?:大概|到)?中午(?:十二点|12点|12[:：]00)?。?$", Loose),
        ElBackNoonZh = new("中午(?:就|能|才|会|应该)?(?:回来|回去|回到|结束|完|下山|到家|收工|散)", Loose),
        ElMonthDue = new(@"^Add\s+a\s+task:\s+(?<x>.+?),\s+due\s+(?:in\s+)?(?<m>January|February|March|April|May|June|July|August|September|October|November|December)\.?$", Loose),
        ElNoRush = new(@"(?<!不)(?:不着?急)|有空再|什么时候都行|哪天都行|\bno\s+(?:rush|hurry)\b|\bnot\s+urgent\b|\bwhenever\b", Loose),
        ElTaskAlone = new(@"^(?:Add\s+a\s+task:\s+[^,]+|加个任务：[^，]+)[.。]?$", Loose),
        ElNoteTailZh = new("^(?:还有|另外|再|也|对了|哦|[，,\\s])*(?<n>[^\\n]{3,30}?)[，,\\s]*(?:也|都)?(?:一起|一并|顺便)?(?:帮我|给我)?(?:写上去?|写进去|备注上|备注进去|记上去?|注明)(?:吧|一下)?[。！!\\s]*$", Loose),
        ElNoteHeadZh = new("^(?:还有|顺便|另外|再|也|然后|对了|帮我|给我|麻烦|请|[，,\\s])*(?:写上|写一下|备注上?|备注一下|备注写|注明|标注|记上|记一下)[：:，,\\s]+(?<n>[^\\n]{2,40}?)[。！!\\s]*$", Loose),
        ElNoteHeadEn = new(@"^(?:(?:and|also|pls|please|ok(?:ay)?|btw|oh|can\s+you|could\s+you)\W+)*(?:(?:jot|note|write)\s+(?:it\s+|this\s+)?down\s+that|(?:make|add|leave)\s+a\s+note\s+(?:that|saying))\s+(?<n>[^\n]{4,80}?)[.!\s]*$", Loose),
        ElNoteSaid = new(@"^(?:Add\s+a\s+note\s+to\s+(?<x>.+?):\s*(?<m>.+?)|(?<x>.+?)的?备注写?[：:]?(?<m>.+?))[.。]?$", Loose),
        // told, and nothing of it is to be put down
        ElResolve = new(@"\bresolutions?\b|新年(?:目标|愿望|计划)|立(?:个|了)?flag", Loose),
        ElPutsIt = new(@"\b(?:add|put|remind|tasks?|list|calendar|note|schedule|reminders?)\b|加|记|提醒|任务|日历|日程|待办", Loose),
        ElPassed = new(@"(?:考试?|笔试|面试|测验|小测|期中|期末|驾照|科目[一二三四])(?:都|终于|居然|竟然|也)?(?:过|通过)了|\b(?:passed|aced|nailed|flunked)\b", Loose),
        ElWish = new(@"^\W*(?:我)?(?:好|真|很|突然|有点|最近)*想(?:要?养|要?学|要?买|吃|喝|去|睡|玩|看|当|变|有|躺|回|过|染|剪|换个)[^点點:：\d]*$|^\W*(?:i\s+)?(?:(?:kinda|really|sorta|so)\s+)*(?:wanna|want\s+to|wish|would\s+love\s+to|feel\s+like)\b[^\d]*$", Loose),
        ElHoldOut = new(@"(?:可|千万|求你)?别(?:给我|再)?(?:坏|崩|死机|罢工|掉链子|挂|卡死|黑屏)|\b(?:don['’]?t|do\s+not)\s+(?:you\s+)?(?:die|crash|break(?:\s+down)?|quit)\b", Loose),
        ElPutDown = new(@"先(?:帮我)?(?:记着|记下|记上|记一下|加上|放着)|\b(?:put|jot|pencil)\s+(?:it|that|this)\s+(?:in|down)\b", Loose),
        // days and weeks
        ElThisNext = new(@"(?:\b(?:on|every)\s+)?\bthis\s+(?<d>mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\s+(?:and|&|\+)\s+(?:the\s+)?next(?:\s+(?:one|week)\b|\s+\k<d>(?:day)?\b|(?=\s*(?:,|$)))", Loose),
        ElWeekOrNext = new(@"\bthis\s+week\s+(?<c>or|and|&|\+)\s+(?:the\s+)?next(?!\s+(?:week|mon|tue|wed|thu|fri|sat|sun))(?:\s+one)?\b", Loose),
        ElFromNow = new(@"^\W*(?:(?:so|ok(?:ay)?|hey|and)\W+)*(?:what(?:['’]?s|\s+is|\s+do\s+i\s+have|\s+have\s+i\s+got|\s+else\s+is)?|anything|is\s+there\s+anything|do\s+i\s+have\s+anything)\b(?<m>[^?\d]{0,30}?)\b(?:between\s+now\s+and|from\s+now\s+(?:until|till?|to))\s+(?<d>[^?]{2,24}?)\s*\??\s*$", Loose),
        ElFromNowOf = new(@"^\W*(?:on\s+my\s+plate|on|up|happening|going\s+on|coming\s+up|left|planned|due|to\s+do|there|scheduled)?\W*$", Loose),
        ElBackEn = new(@"(?:^|[,.;!]\s*|\b(?:so|and|pls|please|just)\s+)(?:put|change|move|switch|set|turn)\s+(?:it|that|them)\s+back\W*$", Loose),
        ElBackZh = new("(?:^|[，,。！!\\s])(?:还是|就|再|帮我|给我|把它|快)*(?:改|换|挪|调|移|放)回(?:去|来)(?:吧|了)?[。！!\\s]*$|^(?:把)?(?:刚刚|刚才|上面|前面)(?:那个|那次|的|改的)*(?:日期|时间|钟点|改动|改期)(?:的?(?:改动|修改))?(?:给我)?(?:撤掉|撤了|撤回|撤销|收回|取消掉?|还原|退回去)(?:吧|了)?[。！!\\s]*$", Loose),
        ElFitsZh = new("^(?:那|那我|我)?(?<h>(?:上午|下午|中午|晚上|傍晚)?[一二两三四五六七八九十\\d]{1,3}[点點](?:半|一刻|三刻)?)(?:想)?(?:去|来)?(?<x>[^，,。？?\\d点點]{1,8}?)(?<n>一?个半钟头?|一?个半小时|(?:一|两|三|1|2|3)个?(?:小时|钟头?)|半个?(?:小时|钟头?))(?:还)?(?:来不来得及|来得及|行不行|可不可以|可以|行)(?:不|吗|么|嘛)?[？?\\s]*$", Loose),
        // the plan
        ElLeftFor = new(@"\b(?:what(?:['’]?s|\s+is|s)?|how\s+much(?:\s+is)?)\s+(?:then\s+)?left\s+for\s+(?:the\s+)?(?<x>finals?(?:\s+exam)?|mid-?\s?terms?(?:\s+test)?|assignment|project)\W*$|(?:剩|留)(?:下来?|下)?(?:多少|几成)?给(?<x>期末|期中|作业)(?:考试)?(?:的)?(?:还有|是|有)?(?:多少|几成)?[？?\s]*$", Loose),
        ElHalfDay = new(@"(?<n>[一二两三四1-4])天半|(?<z>半天)|\b(?<n>a|one|two|three|1|2|3)\s+(?:days?\s+)?and\s+a\s+half(?:\s+days?)?\b|\b(?<n>[123])\.5\s+days?\b|\b(?<z>half\s+a\s+day)\b", Loose),
        ElAgainstZh = new("^(?:那|那么)?(?:跟|和|与|比|比起)(?<b>[^，,。？?]{1,10}?)(?:比|相比)?(?:呢|起来)?[，,]?\\s*(?:哪个|哪边|谁|是不是|有没有)?(?:更|还)?(?:多|高|大|重)(?:一些|一?点|啊|呢|吗)?[？?\\s]*$", Loose),
        ElAgainstEn = new(@"\b(?:is|are|does|do)\s+(?:that|those|it|they)(?:\s+all)?(?:\s+(?:together|worth|count))?\s+(?:more|less|bigger|higher)\s+than\s+(?:the\s+)?(?<b>[^?,]{2,30}?)\W*$", Loose),
        ElSumAgainst = new(@"^(?<a>.{2,40}?)(?:加起来|加在一起|合起来|一共|总共)(?:的?(?:分|占比|比重))?[，,]?(?:跟|和|与|比)(?<b>[^，,。？?]{1,12}?)(?:比|相比)?[，,]?\s*(?:哪个|哪边|谁|是不是|有没有|会不会)?(?:更|还)?(?:多|高|大|重|少)[^，,。？?]{0,3}[？?\s]*$|^(?<a>.{4,70}?)\s+(?:together|combined|altogether|added\s+up|in\s+total)\s+(?:(?:worth|count(?:s|ing)?)\s+)?(?:more|less|bigger|higher|heavier)\s+than\s+(?:the\s+)?(?<b>[^?,]{2,30}?)\W*$", Loose);

    private static readonly Dictionary<string, string> ElDayNames = new(StringComparer.Ordinal) { ["mon"] = "Monday", ["tue"] = "Tuesday", ["wed"] = "Wednesday", ["thu"] = "Thursday", ["fri"] = "Friday", ["sat"] = "Saturday", ["sun"] = "Sunday" };

    /// <summary>The turn whose question the program wrote out itself, with the hours in it: nothing is worked out from the typed words once more.</summary>
    private int _elAsked = -9;

    private static readonly Regex
        ElOutBackZh = new("^(?:定了|好的?|行|嗯|那就?|就|[，,\\s])*(?<a>(?<w>凌晨|清晨|早上|上午|中午|下午)?[一二两三四五六七八九十\\d]{1,3}[点點:：](?:半|一刻|三刻|[零一二三四五\\d]{1,3}分?)?)(?:左右)?(?:就|准时)?(?:出发|出门|动身|走|开始|集合|去)[，,\\s]*(?:大概|大约|差不多|应该|预计|估计)*(?:要?到)?(?<b>中午|(?:上午|下午|傍晚|晚上)?[一二两三四五六七八九十\\d]{1,3}[点點:：](?:半|一刻|三刻)?)(?:左右|前后|之前|以前|前)?(?:就|能|会|可以|才|应该)*(?:回来|回到家|回家|回去|到家|结束|完事?|收工|散)(?:了|吧)?[。！!\\s]*$", Loose),
        ElOutBackEn = new(@"^\W*(?:(?:ok(?:ay)?|yeah|yes|so|right)\W+)*(?:we['’]?re\s+|i['’]?m\s+|we\s+|i\s+)?(?:gonna\s+)?(?:leav(?:e|ing)|set(?:ting)?\s+off|head(?:ing)?\s+(?:out|off)|start(?:ing)?|go(?:ing)?)\s+(?:at\s+|around\s+)?(?<a>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)\W+(?:and\s+|then\s+)?(?:(?:be|we['’]?ll\s+be|i['’]?ll\s+be|should\s+be)\s+)?(?:back|home|done)\s+(?:(?:home|by|at|around|about)\s+)*(?<b>noon|midday|\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)\W*$", Loose);

    private static readonly Regex
        ElBuysZh = new("^(?:顺便|再|还有|还要|也|哦|对了|帮我记|记得|要|[，,\\s])*(?<x>(?:买|订|取|拿|洗|修|换|寄|打印|还|整理|打扫)[^，,。！？!?\\s]{1,14}?)[，,\\s。]+(?:这个|也|但|反正)*(?:不急|不着急|不用急|不赶|有空再[^，,。\\s]{0,3}|什么时候都行)[的啦哈。！!\\s]*$", Loose),
        ElBuysEn = new(@"^\W*(?:(?:and|also|oh|then|ok(?:ay)?)\W+)*(?<x>(?:buy|get|grab|pick\s+up|order|print|return|bring|wash|clean)\s+[^,.;!?\n]{2,50}?)[,;.\s–-]+(?:(?:but|it['’]?s|there['’]?s)\s+)*(?:no\s+(?:rush|hurry)|not\s+urgent|whenever(?:\s+i\s+can)?)\W*$", Loose),
        ElHomeZh = new("^(?:改一下|更正|不对|哦|啊|其实|[，,\\s])*(?:(?<d>(?:\\d{1,2}月)?\\d{1,2}[号日]|(?:下?周|星期|礼拜)[一二三四五六日天])|(?<l>最后一天))的?(?<h>(?:凌晨|早上|上午|中午|下午|傍晚|晚上)?[一二两三四五六七八九十\\d]{1,3}[点點:：](?:半|一刻|三刻)?)(?:左右|前后|多)?(?:就|才|会|要|能)*(?:回来|到家|回去|回宿舍|回学校|结束)了?[。！!\\s]*$", Loose),
        ElHomeEn = new(@"^\W*(?:(?:actually|oh|and|but|ok(?:ay)?)\W+)*(?:(?:we|i)(?:['’]?(?:re|m|ll))?\s+(?:be\s+|am\s+|are\s+)?)?(?:back|home|heading\s+back|coming\s+back|coming\s+home)\s+(?:on\s+)?(?:(?<d>the\s+\d{1,2}(?:st|nd|rd|th)|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|(?<l>the\s+last\s+day))\s+(?:at|by|around)\s+(?<h>\d{1,2}(?:[:.]\d\d)?\s*(?:[ap]\.?m\.?)?)\W*$", Loose),
        ElDeed = new(@"^\W*(?:(?:also|and|then|oh|ok(?:ay)?|btw)\W+)*(?:i\s+(?:need|have|want|got)\s+to\s+)?(?:buy|grab|pick\s+up|print|pack|charge|order(?!\s[^\n]*\b(?:by|from)\b)|wash|clean|return|iron|withdraw|borrow)\s+(?!marks?\b|points?\b)|^(?:还|再|顺便|记得|要|得|我|去|先|[，,\s])*(?:买|打印|充电|寄|取快递|领)", Loose),
        ElWhenIs = new(@"^\W*when(?:['’]?s|\s+is|\s+are)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.;?]{3,40}?)(?:\s+due)?\W*$|^(?<x>[^，,。！？!?\s]{2,14}?)(?:是|要|在)?(?:什么时候|哪天|几号|哪一?周|第几周)(?:交|截止|考|开始|要交|到期)?[啊呀呢？?\s]*$", Loose),
        ElPointsAt = new(@"[他她它]|这[个本张件]|那[个本张件]|\b(?:it|him|her|his|them|their|that|those|this|these)\b", Loose),   // whose, the talk says: that is read (12-29)
        ElStartThen = new(@"\b(?:and|then|so)\s+(?:we\s+|i\s+)?(?:start|begin)\s+(?:the\s+|my\s+|our\s+)?(?<y>[^,.;]{2,30}?)\s+(?:then|right\s+after|after\s+that|from\s+then)\b", Loose),
        ElGivesIt = new(@"^\W*(?:(?:ok(?:ay)?|haha+|lol|well|but)\W+)*i(?:['’]?d|['’]?ll)?\s+(?:only\s+)?give\s+(?:it|that|this)\s+(?:about\s+|maybe\s+|like\s+)?(?:[a-z0-9]+\s+){1,3}?(?:days?|weeks?|months?)(?:\s+(?:tops|max|at\s+most|or\s+so|lol))?\W*$", Loose),   // "i give it three days", of a resolution (12-28)
        ElEarlyZh = new("(?:提前|早)(?:一刻钟|半个?(?:小时|钟头?)|[一二两三四五六七八九十\\d]{1,3}(?:个?小时|分钟|个?钟头?))[^，,。]{0,3}到", Loose);

    /// <summary>A word put beside the name of a thing, and 「要提前二十分钟到 也写上去」: written out with the name of the one thing that was named, or that the last answer told of.</summary>
    private async Task<string?> ElNamedAsync(string s, bool zh, CancellationToken ct)
    {
        if (s.Length > 90 || CurrentFrame is { Waiting: not "none" }) return null;
        var put = (zh ? ElFrontZh : ElFrontEn).Match(s);
        var early = zh && !put.Success && ElNoteTailZh.Match(s) is { Success: true } t && ElEarlyZh.IsMatch(t.Groups["n"].Value) && !s.Contains("提醒", StringComparison.Ordinal) ? t.Groups["n"].Value.Trim() : null;
        if (!put.Success && early is null) return null;
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Select(a => a.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var of = all.Where(n => s.Contains(n, StringComparison.OrdinalIgnoreCase) || GwNames(s, n)).ToList();
        if (of.Count == 0 && _talkSoFar is [.., { Answer: { Length: > 0 } told } last] && _turnNo - last.Turn <= 1) of = all.Where(n => told.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList();
        if (of is not [var name]) return null;
        if (early is not null) return _ownHead = $"{name}的备注写{early}";
        var word = put.Groups["p"].Value.Trim();
        if (word.Length == 0 || word.Contains(name, StringComparison.OrdinalIgnoreCase)) return null;
        var between = word.Any(SearchTerms.IsCjk) && name.Any(SearchTerms.IsCjk) ? string.Empty : " ";
        var whole = put.Groups["f"].Success ? word + between + name : name + between + word;
        return _ownHead = zh ? $"把{name}的名字改成{whole}" : $"Rename {name} to {whole}";
    }

    /// <summary>「早上八点出发 中午回来」, to "what time?": from then until then.</summary>
    private static string? ElOutAndBack(string s, bool zh)
    {
        if (s.Length > 60 || (zh ? ElOutBackZh : ElOutBackEn).Match(s) is not { Success: true } way) return null;
        var (from, till) = (way.Groups["a"].Value.Trim(), way.Groups["b"].Value.Trim());
        if (zh) return (till is "中午" && !way.Groups["w"].Success ? "早上" : string.Empty) + from + "到" + (till is "中午" ? "中午十二点" : till);
        return $"from {from} to {(char.IsDigit(till[0]) ? till : "12pm")}";
    }

    /// <summary>A sentence about the last change, two days named by "this" and "next", or a time of the calendar, said in the words the program knows.</summary>
    private string? ElHead(string s, bool zh)
    {
        if (s.Length > 140 || s.Contains('\n')) return null;
        var today = FrameClock().Date;
        // "choir practice this sat and next sat": the coming one, and the one a week later
        if (!zh && ElThisNext.Match(s) is { Success: true } both && AkDaysOf(ElDayNames[both.Groups["d"].Value.ToLowerInvariant()[..3]]) is [var coming])
        {
            Log?.Invoke("this one and the next, both by their dates");
            return s[..both.Index] + $"on {FtDate(coming.Date, false)} and {FtDate(coming.Date.AddDays(7), false)}" + s[(both.Index + both.Length)..];
        }

        // "is anything due this week or next"
        if (!zh && ElWeekOrNext.Match(s) is { Success: true } weeks && (AsksByForm(s) || Regex.IsMatch(s, @"^\W*(?:(?:so|and|ok|hey)\W+)*(?:any|what|is|are|do|does|have|did|how)\w*\b", Loose))) return s[..weeks.Index] + $"this week {weeks.Groups["c"].Value} next week" + s[(weeks.Index + weeks.Length)..];
        // "whats on my plate between now and new year"
        if (!zh && ElFromNow.Match(s) is { Success: true } span && ElFromNowOf.IsMatch(span.Groups["m"].Value) && SeDayOf(Regex.Replace(span.Groups["d"].Value.Trim(), @"^the\s+", string.Empty, Loose), today, null) is { } until && until.Date > today && (until.Date - today).TotalDays <= 92)
        {
            _evQuestion = _turnNo + 1;
            _elAsked = _turnNo + 1;
            return $"What is on from {FtDate(today, false)} to {FtDate(until.Date, false)}?";
        }

        // "oh no thats the other module, put it back", 「刚刚那个日期撤掉」, right behind a change that was written
        if (s.Length <= 90 && (zh ? ElBackZh : ElBackEn).IsMatch(s) && _lastAtOnce is { } lastly && _turnNo - lastly.Turn <= 1 && AkDaysOf(OneSpelling.Of(s)).Count == 0 && !NtHasHour(s, today))
        {
            Log?.Invoke("the last change goes back");
            return zh ? "撤销刚才的改动" : "undo the last change";
        }

        // 「四点半去健身一个钟来得及不」, behind an answer about one day: is that hour free
        if (zh && ElFitsZh.Match(s.Trim()) is { Success: true } fits && _talkSoFar is [.., { Answer: { Length: > 0 } lastly9 } spoke] && _turnNo - spoke.Turn <= 1 && AkDaysOf(lastly9).Select(d => d.Date).Distinct().ToList() is [var onDay9] && onDay9 >= today
            && EvHourOf(fits.Groups["h"].Value, true, new TimeOnly(12, 30)) is { } begins && MinutesSaid(EvDigits(Regex.Replace(fits.Groups["n"].Value, "钟头?", "小时"))) is { TotalMinutes: >= 10 and <= 300 } lasts && begins.ToTimeSpan() + lasts < TimeSpan.FromHours(24))
        {
            _elAsked = _evQuestion = _turnNo + 1;
            Log?.Invoke("is that hour free: a question on the calendar");
            return $"{FtDate(onDay9, true)}{begins:HH\\:mm}到{begins.Add(lasts):HH\\:mm}有空吗？";
        }

        // 「买个新水杯 不着急」, "and pick up some pens, no rush": something to do without a last day
        if (AkDaysOf(OneSpelling.Of(s)).Count == 0 && !NtHasHour(s, today) && (zh ? ElBuysZh : ElBuysEn).Match(s) is { Success: true } buys && !ElPointsAt.IsMatch(buys.Groups["x"].Value))
        {
            _arListAt = _turnNo + 1;   // it needs no last day, and it is not asked (TaskFlow.cs)
            return _ownHead = zh ? $"加个任务：{buys.Groups["x"].Value.Trim()}" : $"Add a task: {buys.Groups["x"].Value.Trim()}";
        }
        // 「3号下午四点就回来了」, behind a stretch of whole days: that day ends then
        if ((zh ? ElHomeZh : ElHomeEn).Match(s) is { Success: true } home && EvLastCards().Where(c => c.Item is { Kind: "block", Start: null }).ToList() is { Count: > 1 } away && away.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
            && (home.Groups["l"].Success ? away.Max(c => c.Item.Day) : SeDayOf(Regex.Replace(home.Groups["d"].Value, @"^the\s+", string.Empty, Loose), today, null) is { } on8 ? DateOnly.FromDateTime(on8) : default) is var lastDay && away.Any(c => c.Item.Day == lastDay) && EvHourOf(home.Groups["h"].Value, zh, new TimeOnly(12, 30)) is { } ends8)
        {
            FwHour(new TimeOnly(0, 0), ends8);
            var on9 = lastDay.ToDateTime(TimeOnly.MinValue);
            FtCounted(on9);
            Log?.Invoke("the last day of the stretch ends then");
            return _ownHead = ArMove(away[0].Name, on9, on9, new TimeOnly(0, 0), ends8, zh);
        }

        // "and if i ace those plus assignment, whats left for the final": what the final counts
        if (ElLeftFor.Match(s) is { Success: true } leaves9)
        {
            var part = leaves9.Groups["x"].Value.Trim();
            return zh ? part is "作业" ? "作业占多少？" : part + "考试占多少？" : $"How much is the {(part.StartsWith("final", StringComparison.OrdinalIgnoreCase) ? "final exam" : part)} worth?";
        }

        return null;
    }

    /// <summary>What was read of a sentence, put right by the words it was said in.</summary>
    private Meaning? ElRead(Meaning read, string words, List<MeaningLine> known, bool zh)
    {
        if (words.Length > 200 || words.Contains('\n') || read is not { Kind: MeaningReader.Order, Say.Count: > 0 }) return null;
        var today = FrameClock().Date;
        var typed = _seTyped is { Length: > 0 } asTyped ? asTyped : words;
        MeaningLine? Its(string name) => known.FirstOrDefault(l => l.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        Meaning Now(string why, params string[] say) { NoteMeant("by the words themselves: " + why); _evEnd = _sentenceFrom; return read with { Say = say }; }

        // "just put CANCELLED in front of the name", heard as a new name: the word, and the name as it is
        if (read.Say is [{ } renames] && ElRenames.Match(renames.Trim()) is { Success: true } rn && (zh ? ElFrontZh : ElFrontEn).Match(typed) is { Success: true } put && Its(rn.Groups["x"].Value) is { } bears && put.Groups["p"].Value.Trim() is { Length: > 0 } word && !word.Contains(bears.Name, StringComparison.OrdinalIgnoreCase))
        {
            var between = word.Any(SearchTerms.IsCjk) && bears.Name.Any(SearchTerms.IsCjk) ? string.Empty : " ";
            var whole = put.Groups["f"].Success ? word + between + bears.Name : bears.Name + between + word;
            return Now("a word beside the name", zh ? $"把{bears.Name}的名字改成{whole}。" : $"Rename {bears.Name} to {whole}.");
        }

        // "give it til half 5 and start dinner then": it ends then, and it begins when it did
        if (!zh && ElTill.Match(words) is { Success: true } till && (EvMovesTo.Match(read.Say[0].Trim()) is { Success: true } moves9 && AkDaysOf(moves9.Groups["h"].Value).Count == 0 ? moves9 : FwSetsEnd.Match(read.Say[0].Trim())) is { Success: true } runs && Its(runs.Groups["x"].Value) is { Start: { } begins9, End: { } over9 } run
            && FbHourIn(RelativeDates.SpelledOut("at " + till.Groups["h"].Value.Trim(), today), over9) is { } ends9 && ends9 > begins9)
        {
            FwHour(ends9);
            var more9 = read.Say.Skip(1).ToList();
            // "and start dinner then": what lies right behind it begins when it ends
            if (ElStartThen.Match(words) is { Success: true } then9 && known.FirstOrDefault(l => l.Day == run.Day && l.Start < ends9 && l.End > ends9 && !l.Name.Equals(run.Name, StringComparison.OrdinalIgnoreCase) && FbNames(then9.Groups["y"].Value, l.Name)) is { } behind9)
                more9 = [.. more9.Where(s => !s.Contains(behind9.Name, StringComparison.OrdinalIgnoreCase)), $"Make {behind9.Name} start at {NtClock(ends9, false)}."];
            return Now("until then", [$"Make {run.Name} end at {NtClock(ends9, false)}.", .. more9]);
        }

        // "then dinner with the team right after till 7"
        if (!zh && read.Say is [{ } first1, { } second1] && ElRightTill.Match(words) is { Success: true } upTo && DxNewOf(first1.Trim()) is not null && DxNewOf(second1.Trim()) is not null && AkDaysOf(first1) is [var day1] && ArStretch(first1, new TimeOnly(15, 0)) is { Till: { } over1 }
            && SeParts(second1, false).Name is { Length: > 1 } next1 && EvHourOf(upTo.Groups["h"].Value, false, over1) is { } end1 && end1 > over1 && end1.ToTimeSpan() - over1.ToTimeSpan() <= TimeSpan.FromHours(8))
        {
            FwHour(over1, end1);
            FtCounted(day1.Date);
            return Now("right behind the first, until then", first1, $"Add {next1} on {FtDate(day1.Date, false)} from {over1:HH\\:mm} to {end1:HH\\:mm}.");
        }

        if (read.Say is not [{ } only]) return null;
        var one = only.Trim();

        // 「早上七点出发 大概中午回来」, heard as 「到中午」, or as two hours
        if (zh && words.Contains("中午", StringComparison.Ordinal) && (ElNoonZh.IsMatch(one) || ElThenNoonZh.IsMatch(one) && ElBackNoonZh.IsMatch(words)))
        {
            FwHour(new TimeOnly(12, 0));
            return Now("until noon", ElThenNoonZh.Match(one) is { Success: true } then9 ? then9.Groups["a"].Value + "到中午十二点。" : ElNoonZh.Replace(one, "到中午十二点"));
        }

        // "rent is due on the 1st every month, just add the january one", heard as "due January"
        if (!zh && ElMonthDue.Match(one) is { Success: true } due && Regex.Matches(words, @"\b(?<n>\d{1,2})(?:st|nd|rd|th)\b", Loose) is [{ } nth] && DateTime.TryParseExact($"1 {due.Groups["m"].Value}", "d MMMM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var inMonth)
            && int.Parse(nth.Groups["n"].Value, CultureInfo.InvariantCulture) is var onThe && onThe >= 1 && new DateTime(today.Year, inMonth.Month, 1) is var month && (month < new DateTime(today.Year, today.Month, 1) ? month.AddYears(1) : month) is var itsMonth && onThe <= DateTime.DaysInMonth(itsMonth.Year, itsMonth.Month) && itsMonth.AddDays(onThe - 1) is var dueOn && dueOn >= today)
        {
            FtCounted(dueOn);
            return Now("on that day of the month", $"Add a task: {due.Groups["x"].Value.Trim()}, due {FtDate(dueOn, false)}.");
        }

        // 「顺便买个U盘 不急」: it has no last day, and it takes none from another task
        if (ElTaskAlone.IsMatch(one) && ElNoRush.IsMatch(words) && AkDaysOf(words).Count == 0 && GwVague(words) is null)
            return Now("no last day", one.TrimEnd('.', '。') + (one.Any(SearchTerms.IsCjk) ? "，没期限。" : ", no due date."));

        // 「顺便写上 要拔牙 别吃太饱」, "jot down that im doing the er diagram part": the words of a note are those that were typed
        var tail = zh && ElNoteTailZh.Match(typed) is { Success: true } end9 && !ElNoteHeadZh.IsMatch(typed) ? end9 : null;
        if ((tail ?? (zh ? ElNoteHeadZh : ElNoteHeadEn).Match(typed)) is { Success: true } says && says.Groups["n"].Value.Trim() is { Length: > 1 } text9)
        {
            if (ElNoteSaid.Match(one) is { Success: true } noted && Its(noted.Groups["x"].Value) is { } holds)
            {
                var heard = noted.Groups["m"].Value;
                var lost = zh ? Enumerable.Range(0, Math.Max(0, text9.Length - 1)).Select(i => text9.Substring(i, 2)).Any(p => p.All(SearchTerms.IsCjk) && !heard.Contains(p, StringComparison.Ordinal))
                    : Regex.Matches(text9, @"\b[a-z]{4,}\b", Loose).Any(w => !heard.Contains(w.Value, StringComparison.OrdinalIgnoreCase));
                if (lost) return Now("the note as it was typed", zh ? $"{holds.Name}的备注写{text9}。" : $"Add a note to {holds.Name}: {text9}.");
            }
            // 「还有要提前半小时到 一起写上」, heard as a reminder
            else if (tail is not null && !text9.Contains("提醒", StringComparison.Ordinal) && !NtHasHour(text9, today) && AkDaysOf(text9).Count == 0 && known.Where(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).DistinctBy(l => l.Name.ToLowerInvariant()).ToList() is [{ } about] && Regex.IsMatch(one, "提醒|提前", Loose))
                return Now("written to it, as it was typed", $"{about.Name}的备注写{text9}。");
        }

        return null;
    }

    /// <summary>"give it til half 5": the end that was said.</summary>
    private TimeOnly? ElTillIs(string words, TimeOnly near) => ElTill.Match(words) is { Success: true } till ? FbHourIn(RelativeDates.SpelledOut("at " + till.Groups["h"].Value.Trim(), FrameClock().Date), near) : null;

    /// <summary>What was only told: a resolution for the new year, a wish, an exam that is passed, a word to the computer itself. Nothing of it is put down, taken away or looked up.</summary>
    private bool ElOnlyTold(Meaning read, double sure, Meaning? other, string said)
    {
        if (said.Length > 90 || AsksByForm(said)) return false;
        var orders = read.Kind == MeaningReader.Order ? read : other is { Kind: MeaningReader.Order } ? other : null;
        if (read.Kind == MeaningReader.App) return ElHoldOut.IsMatch(said);
        if (orders is null || ElPutsIt.IsMatch(said)) return false;
        bool Adds() => orders.Say.All(s => s.Trim() is var o && (VerbOf(o.TrimEnd('.', '。'), o.Any(SearchTerms.IsCjk)) is "add" or "task"));
        if ((ElResolve.IsMatch(said) || ElGivesIt.IsMatch(said) && EvLastCards().Count == 0) && Adds()) return true;
        if (ElPassed.IsMatch(said) && orders.Say.All(s => MeantCallsOff.IsMatch(s.Trim()) || NwDropsCard.IsMatch(s.Trim()))) return true;
        return read.Kind == MeaningReader.Chat && sure >= 0.8 && ElWish.IsMatch(said) && !SaysDay(said) && !NtHasHour(said, FrameClock().Date) && Adds();
    }

    /// <summary>「晚交了一天半」: what the plan says of a whole day, and that it says nothing of half a one.</summary>
    private static string? ElHalfDayLate(PlanFacts.Plan read, string own, bool zh)
    {
        if (read.Late is not { PerDay: > 0 } rule || ElHalfDay.Match(own) is not { Success: true } half) return null;
        var whole = half.Groups["z"].Success ? 0 : half.Groups["n"].Value.ToLowerInvariant() switch { "a" or "one" or "一" or "1" => 1, "two" or "二" or "两" or "2" => 2, "three" or "三" or "3" => 3, "four" or "四" or "4" => 4, _ => -1 };
        if (whole < 0 || rule.Most is { } most && whole + 1 > Math.Abs(most)) return null;
        string Takes(int days) => zh ? $"{days} 天扣 {days * rule.PerDay}{rule.Unit}" : $"{days} {(days == 1 ? "day" : "days")} {days * rule.PerDay}{(rule.Unit == "%" ? "%" : " " + rule.Unit)}";
        return zh ? $"计划里只写了整天：{(whole > 0 ? Takes(whole) + "，" : string.Empty)}{Takes(whole + 1)}。半天怎么算没有写，问老师最稳。" : $"The plan speaks of whole days only: {(whole > 0 ? Takes(whole) + ", " : string.Empty)}{Takes(whole + 1)} off. How half a day counts is not written there; it is safest to ask your lecturer.";
    }

    /// <summary>The words of a phrase that tell what it is about: two characters each in Chinese, the first five letters in English.</summary>
    private static List<string> ElWordsOf(string phrase) => phrase.Any(SearchTerms.IsCjk)
        ? [.. Enumerable.Range(0, Math.Max(0, phrase.Length - 1)).Select(i => phrase.Substring(i, 2)).Where(p => p.All(SearchTerms.IsCjk))]
        : [.. Regex.Matches(phrase, @"\b[a-z]{4,}\b", Loose).Select(m => m.Value.ToLowerInvariant()).Where(w => w is not ("about" or "what" or "when" or "where" or "which" or "course" or "this" or "that" or "with" or "from" or "have")).Select(w => w[..Math.Min(5, w.Length)])];

    /// <summary>A sum of some parts against one: 「小测一、小测二和作业加起来跟期末比，哪个多」.</summary>
    private static string? ElSumOver(PlanFacts.Plan read, IReadOnlyList<int> some, int alone, bool zh)
    {
        if (some.Count < 2 || some.Contains(alone)) return null;
        var (sum, one) = (some.Sum(i => read.Parts[i].Share), read.Parts[alone].Share);
        var by = Math.Round(Math.Abs(sum - one), 2);
        string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        var names = some.Select(i => read.Parts[i].Name).ToList();
        var list = zh ? string.Join("、", names.Take(names.Count - 1)) + "和" + names[^1] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        return zh ? $"{list}加起来 {N(sum)}，{read.Parts[alone].Name} {N(one)}：{(by < 0.01 ? "一样多" : (sum > one ? "加起来的多 " : read.Parts[alone].Name + "多 ") + N(by))}。"
            : $"{list} count {N(sum)} together, {read.Parts[alone].Name} {N(one)}: {(by < 0.01 ? "the same" : (sum > one ? "together they are " : read.Parts[alone].Name + " is ") + N(by) + " more")}.";
    }
}
