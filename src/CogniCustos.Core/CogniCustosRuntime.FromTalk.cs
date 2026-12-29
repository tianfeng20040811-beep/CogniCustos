using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-28, 517 practice sentences of two new writers: the reader heard them, and the program lost a part on the way. What the sentence leans on is taken from the talk here: the Friday "after that" is the
// Friday of the exam that was just spoken of, "half an hour later" is the amount of a bare "later", "same time the choir was" is the hour of the choir.

public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        FtWeekday = new(@"\b(?:(?<on>on\s+))?(?:the\s+)?(?:(?:this|coming|last)\s+)?(?<w>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\b|(?:这|本)?(?:个)?(?:周|星期|礼拜)(?<z>[一二三四五六日天])", Loose),
        FtDated = new(@"\d\s*[月/]\s*\d|\d\s*[号日]|\b(?:\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+\d{1,2})", Loose),
        FtWeekdayAfter = new(@"\bthe\s+(?<w>(?:mon|tues|wednes|thurs|fri|satur|sun)day)\s+after\b(?!\s+(?:next|the|my|that|new|christmas|\w+\s+(?:day|exam|class)))|(?:再)?下一?个(?:周|星期|礼拜)(?<z>[一二三四五六日天])", Loose),
        FtBehind = new(@"后|完|之?前|散了|\b(?:after|before|once|when)\b", Loose),
        FtWithin = new(@"(?<n>[一两二三四五六七\d]{1,2})\s*天(?:之)?内|(?<two>这两天|这一两天)|\b(?:with)?in\s+(?:the\s+next\s+)?(?<n>\d|one|two|three|four|five|six|seven)\s+days?\b|\bin\s+the\s+next\s+(?:couple\s+of|few)\s+days\b", Loose),
        FtLater = new(@"^(?:move|push|make|start|shift)\s+(?<x>.+?)\s+(?:start\s+)?(?<w>later|earlier|back|forward)\s*\.?$|^把(?<x>.+?)(?:的?(?:开始)?时间)?(?<w>推迟|推后|延后|往后推|往后挪|改晚|提前|提早|往前推|往前挪|改早)(?:一点|一些|一下|点)?。?$", Loose),
        FtEarly = new("earlier|forward|提前|提早|往前|改早", Loose),
        FtLaterSaid = new(@"\b(?:later|back|after)\b|晚|后|推迟|延", Loose), FtEarlySaid = new(@"\b(?:earl\w*|sooner|forward)\b|早|前", Loose),
        FtLongerNot = new(@"\blonger\b.{0,12}\bnot\s+short\w*|\bnot\s+shorter\b|\bi\s+mean[t]?\s+(?:\w+\s+){0,3}longer\b|不是(?:缩|减|变)短|是(?:加|延|变)长", Loose),
        FtNameHour = new(@"^Add\s+(?<x>.+?)\s+(?<n>one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|\d{1,2})(?=\s+(?:on|today|tomorrow|tonight|this|next)\b|\s*,|\s*\.?$)", Loose),
        FtOfADay = new(@"\b(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?|to|till?|until|from|the|day|for)\.?$", Loose),
        FtNumbered = new(@"\b(?:reports?|chapters?|ch|quiz|part|lab|units?|weeks?|assignments?|tests?|levels?|no|number|groups?|rooms?|class|lectures?|tutorials?|exercises?|questions?|sections?|modules?|phase|grade|year|form|season|episode|vol(?:ume)?|step|hall|block|gate|court|table|size)$", Loose),
        FtBeforeThing = new(@"^Add\s+(?<x>[^,.]{2,60}?)(?<d>\s+(?:on|tomorrow|today|this|next)\b[^,.]*?)?\s*,?\s+before\s+(?:the\s+|my\s+)?(?<t>[^,.]{2,40}?)\s*\.?$|^加(?<x>[^，,。]{1,30})[，,](?<d>[^，,。]*?)[，,]?(?:在)?(?<t>[^，,。]{1,20}?)(?:之前|以前|前)。?$", Loose),
        FtMust = new(@"\b(?:has|have|need(?:s)?|must|gotta|got)\s+(?:to\s+)?(?:be\s+|get\s+)?(?:done\s+)?.{0,30}\bbefore\b|(?:要|得|必须).{0,16}(?:之前|以前|前)", Loose),
        FtMoves = new(@"^(?:move|shift|change|push)\s+(?<x>.+?)\s+to\s+(?<w>.+?)\s*\.?$|^把(?<x>.+?)(?:的时间)?(?:改|挪|移|调|换|推迟|提前)(?:到|成|至)(?<w>.+?)。?$", Loose),
        FtWrong = new(@"改错|弄错|搞错|写错|加错|\bwrong\s+(?:one|thing|entry)\b|\bmistake\b|\bmixed\s+(?:it|them|that)?\s*up\b", Loose),
        FtSameTime = new(@"\bsame\s+(?:time|slot|hours?)\s+(?:as\s+)?(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!]{2,30}?)(?:\s+(?:was|is|had|has|usually\s+is))?\s*$|(?:和|跟|同)(?<x>[^，,。]{1,12}?)(?:同一|一样的?|相同的?|同样的?)(?:个)?时间", Loose),
        FtSameHours = new(@"时间(?:也|都|就|还是)?(?:一样|照旧|不变|相同)|(?:一样|同样|相同|同一)的?(?:个)?时间|\bsame\s+(?:time|hours?)\b(?!\s+(?:as|the)\b)|\bsame\s+as\s+(?:last\s+time|usual|before|always)\b|\busual\s+time\b", Loose),
        FtTogether = new(@"放(?:在)?一起|一起(?:买|办|弄|做|拿|处理)|顺便|顺手|顺路|\bwhile\s+(?:i['’]?m|im|i\s+am)\s+(?:there|at\s+it|out)\b|\bsame\s+(?:trip|day)\b|\bon\s+the\s+way\b", Loose),
        FtNoDate = new(@"\b(?:no|without\s+(?:a|any)|no\s+need\s+for\s+a)\s+(?:date|deadline|due\s*date|rush|hurry|specific\s+day|fixed\s+day)\b(?:\s+one)?|\b(?:doesn['’]?t|dont|don['’]?t)\s+(?:need|have)\s+a\s+(?:date|deadline|day)\b|不急|没有?(?:日期|期限|截止)|不(?:设|要|用)(?:日期|期限|截止)|不赶", Loose),
        FtNoDateOnly = new(@"^(?:\W|\b(?:nah|no|nope|actually|oh|wait|hmm+|ok(?:ay)?|the|this|that|it|its|it['’]?s|is|one|task|for|there|there['’]?s|has|got|lol|la+h?|le+h?|tho|though|really|any\w*|sorry|just|make|with)\b|那个|这个|那|这|个|的|了|啦|吧|呢|其实|算了|都|也|就|先|它|任务|不对|哦|嗯|啊)*$", Loose),
        FtNotTheDay = new(@"不是(?:要|让你|叫你|说)?(?:改|动|挪|换)(?:期限|时间|日期|截止|日子)|\bnot\s+(?:to\s+)?(?:move|change)\s+(?:the\s+)?(?:deadline|due\s+date|date|day)\b|\bdidn['’]?t\s+(?:ask|want|mean)\s+(?:you\s+)?to\s+(?:move|change)\b", Loose),
        FtRemindOn = new(@"提醒我?(?:在)?(?<d>[^，,。]{0,8}?(?:\d{1,2}\s*[号日]|(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|大后天))(?:要|去|得)?(?<x>[^，,。！!？?]{2,14})|\bremind\s+me\s+(?:on\s+(?:the\s+)?(?<d>[^,.]{2,14}?)\s+)?to\s+(?<x>[^,.!?]{3,40}?)(?:\s+on\s+(?:the\s+)?(?<d>[^,.]{2,14}?))?\s*[.!]*$", Loose),
        FtSwap = new(@"\b(?:swap|switch|exchange|trade)\b|对调|互换|交换|对换|换一换", Loose),
        FtTimeOnly = new(@"\b(?:only|just)\s+the\s+times?\b|\btimes?\s+only\b|\bdays?\s+(?:stay|remain|same)\w*|(?:只|就)(?:是)?(?:换|改|调)时间|(?:日子|日期|哪天)(?:都)?不(?:变|动|换)", Loose),
        FtKeepPart = new(@"(?:别|不要|不许|不准)(?:再)?(?:给|帮|替)我(?:再)?(?:排|安排|加|放|塞|约)|\b(?:do\s*n['’]?t|dont|do\s+not|never)\s+(?:put|add|book|schedule|plan|give\s+me)\s+(?:me\s+)?(?:any\s*thing|any\s+\w+|nothing)\b", Loose),
        FtFreeNamed = new(@"^(?:加(?:个|一个)?|Add\s+|Block\s+|Keep\s+)(?:空出来|空出|留空|空着|空闲|不排|没安排|补觉时间|keep\s+free|free(?:\s+time)?|nothing|block(?:ed)?(?:\s+time)?|no\s+plans?)", Loose),
        // "it still shows", behind "I have not deleted anything"; 「下雨就算了」, of what was just put down
        FtThere = new(@"^\W*(?:(?:but|hm+|oh|why|how\s+come|and)[,\s]+)*(?:is\s+)?(?:it|that|this)?(?:['’]?s|\s+is)?\s*still\s+(?:there|shows?|showing|here|on\s+(?:the|my)\s+list|in\s+(?:the|my)\s+(?:tasks?|calendar|list))(?:\s+(?:tho(?:ugh)?|lah?|leh|up))?\W*$|^\W*(?:可是|但是?|怎么|为什么|咦|诶|它|那条|[，,\s])*(?:还在(?:那|那里|上面)?|还(?:看得到|有|显示)(?:着)?(?:它|那条)?|没(?:有)?(?:消失|不见|删掉?))(?:啊|呀|呢|诶|吗)?\W*$", Loose),
        FtIfNot = new(@"^\W*(?:那)?(?:要是|如果|万一|假如)?(?<c>(?![^，,。？?]*(?:那天|那次|那个|周|号|日))[^，,。？?\s]{2,10}?)(?:的话)?[，,\s]*(?:就|那就)(?:算了|不去了?|取消(?:吧|了)?|不打了|作罢|改天)(?:吧|啊|哈)?\W*$|^\W*if\s+(?:it|he|she|they|i|we)\b[^,.?]{2,30}[,\s]+(?:(?:then|just|we|i|ll)\s+)*(?:forget|skip|cancel|scrap|drop|call\s+off|leave)\s+(?:it|that)(?:\s+off)?\W*$|^\W*(?:forget|skip|cancel|scrap|drop)\s+it\s+if\s+(?:it|he|she|they|i|we)\b[^,.?]{2,30}\W*$", Loose),
        FtDoneYet = new(@"\byet\W*$|(?:了|过)没(?:有)?(?:呢|啊|呀)?\W*$", Loose), FtMarks = new(@"^Mark\s+(?<x>.+?)\s+as\s+done\.?$|^把?(?<x>.+?)(?:标成|标为)(?:已)?(?:完成|做完)了?。?$|^(?<x>.+?)(?:做完|完成)了。?$", Loose),
        FtNeeds = new(@"\b(?:i|we)\s+(?:still\s+|also\s+|really\s+)*(?:need|have|got)\s+to\b|\b(?:gotta|must)\s+\w+|(?:我)?(?:还|也)?(?:得|要|必须)(?!是|不|求)[\u4e00-\u9fff]{2,}", Loose),
        FtMaybe = new(@"\b(?:might|may|maybe|perhaps|not\s+sure|dunno|unsure)\b|可能|也许|说不定|不确定|不一定|没定", Loose),
        FtBeforeThat = new(@"^(?<x>.{1,14}?)(?:是不是|是)?在(?:它|这个|那个)(?:之?前|之?后)面?(?:吗|吧|么|对吧|对吗)?[？?]?$|^(?:so\s+|and\s+)?(?:is\s+)?(?:the\s+|my\s+)?(?<x>[^,.?]{3,30}?)\s+(?:is\s+|comes\s+)?(?:before|after)\s+(?:that|it)(?:\s+right)?\s*\??$", Loose),
        FtDayOf = new(@"^把(?<d>[^，,把]{1,8}?)的(?<x>[^，,]{2,20}?)(?<r>(?:改|挪|移|推迟|提前|调|换)(?:到|成|至).+)$|^Move\s+(?:the\s+)?(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:['’]s)?\s+(?<x>.+?)\s+(?<r>to\s+.+)$", Loose),
        FtCalls = new(@"^把(?<x>.+?)(?:的名字)?(?:改成|改名为|改名叫|改名成|改叫|叫做)(?<t>.+?)\s*。?$|^Rename\s+(?:the\s+)?(?<x>.+?)\s+to\s+(?<t>.+?)\s*\.?$", Loose),
        FtVerb = new(@"^(?:move|make|mark|delete|rename|push|shift|set\s+the\s+place\s+of|drop\s+the\s+(?:card|change)\s+(?:of\s+)?)\s+(?:the\s+|my\s+)?|^(?:把|删除|删掉|不要)", Loose),
        FtVerbMoves = new(@"^(?:move|make|shift|push)\b|^把.+?(?:改到|挪到|移到|推迟|提前|换到|调到)", Loose), FtVerbDrops = new(@"^(?:delete|drop|undo|cancel|mark)\b|^(?:删|撤|不要|取消)", Loose),
        FtBeforeIt = new(@"^(?<x>.{2,40}?)(?:之前|以前|前)(?:还)?有(?:什么|哪些)(?:别的)?(?:安排|事|日程)[？?]?$|^What\s+(?:do\s+I\s+have|is\s+(?:there|on))\s+before\s+(?:the\s+|my\s+)?(?<x>[^?]{2,40}?)\??$", Loose),
        FtThatDay = new(@"那天|当天|当日|\bthat\s+(?:day|morning|afternoon)\b", Loose), FtNextDay = new(@"第二天|隔天|\bthe\s+(?:next\s+day|day\s+after)\b(?!\s+tomorrow)", Loose),
        FtMarkIt = new(@"\b(?:mark|call|label|put)\s+(?:it|that|the\s+day|this)\b|\bday\s+off\b|标(?:上|成|为)|写(?:上|成)|记(?:上|成)", Loose),
        FtKeepFree = new(@"(?:什么(?:事|东西|安排)?都|啥都|都|千万)?(?:别|不要|不许|不准)(?:再)?(?:给|帮|替)我(?:再)?(?:排|安排|加|放|塞|约)(?:.{0,8}(?:东西|事|安排|活动|课|的)|任何.*)?(?:了|啊|吧|哦|喔)?\W*$|\b(?:do\s*n['’]?t|dont|do\s+not|never)\s+(?:put|add|book|schedule|plan|give\s+me)\s+(?:me\s+)?(?:anything|any\s*thing|any\s+\w+|stuff)\b|\bno\s+(?:planning|plans|appointments)\b", Loose),
        FtNoteOff = new(@"^(?:delete|remove)\s+the\s+note\b|^删(?:除|掉).*的?(?:笔记|备注)", Loose),
        FtEntryOf = new(@"^delete\s+(?:the\s+|my\s+)?(?<x>[^,.]{2,40}?)\s+(?:entry|event|appointment|card|thing)\s*\.?$|^删(?:除|掉)(?<x>[^，,。]{2,20}?)(?:那条|这条|那个|那张)?(?:日程|卡片|安排)。?$", Loose),
        FtDone = new(@"(?:买|办|拿|取|洗|修|搬|收|订|打|贴|寄|还|缴|付|倒|浇|晒|扔)(?:好|完|到|掉)?(?:了|啦|咯)", Loose),
        FtWishZh = new(@"^(?:我们?|咱们?|本来|原本|那天|那|还|也|就|只|(?:这|下|下个)?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|今晚|明晚|\d+[号日]|早上|上午|中午|下午|晚上|\s)*(?:想|打算|准备|要(?=约|找))(?=约|跟|和|找|去|带|陪)(?<x>[^，,。…！!？?]{3,16}?)(?:[，,。…！!？?]|不对)|[，,]\s*(?:我们?|咱们?)(?:也|还|就)?(?:想|打算|准备)(?=约|跟|和|找|带|陪)(?<x>[^，,。…！!？?]{3,16}?)\W*$", Loose),
        FtWishEn = new(@"^(?:[^,.…]{0,24}?\b(?:i|we|i['’]?m|i['’]?d|we['’]?re)\s+(?:(?:also|really|kinda|was|were|am|just|still|maybe|would)\s+){0,2})?(?:(?:so|and|ok|then|hmm+|um+|oh|also|maybe|actually|tmr|tomorrow|tonight|on|(?:mon|tue|wed|thu|fri|sat|sun)\w*)\s+){0,4}(?:wanna|want\s+to|would\s+like\s+to|thinking\s+of|planning\s+to)\s+(?<x>[^,.…!?]{4,40}?)(?:[,.…!?]|\bno\s+wait\b|\bactually\b)", Loose),
        FtBesideThing = new(@"\s+(?:right\s+|just\s+)?(?:after|before)\s+(?:the\s+|my\s+)?(?<t>[^,.]{2,40}?)(?=\s*\.?$)|[，,]?(?:紧接)?(?:在)?(?<t>[^，,。到]{1,16}?)(?:后面|之后|以后|前面|之前|以前)(?=。?$)", Loose),
        FtNotNow = new(@"(?<!区|特|分|级|类|间|点|就)(?:先|暂时)?(?:不要|别)(?:加|放|动|改|记|排|弄)?(?:了|吧|啦)?\W*$|\bnot\s+(?:yet|now|that\s+one)\W*$", Loose),
        FtSameBehind = new(@"[，,]\s*(?:和|跟|同)[^，,。]{1,10}?(?:一样|相同)(?:的?时间)?\s*。?$|,?\s*(?:at\s+)?(?:the\s+)?same\s+(?:time|hours?)(?:\s+as\s+[^,.]{2,30})?\s*\.?$|,?\s*same\s+as\s+[^,.]{2,30}\s*\.?$", Loose),
        FtTellMe = new(@"\b(?:tell|show|say|check|see|know)\b(?:\s+me)?\s+(?:if|whether)\s+(?:i['’]?m|im|i\s+am|i)\s+(?:am\s+)?(?<s>busy|free)\b(?:\s+(?:then|that\s+day))?|告诉我(?:那天|到时)?(?:有没有空|忙不忙|有空吗)", Loose);

    /// <summary>"Add water the plants tonight." as a thing for the whole of that day, when the student's own words want it; null when it was only told.</summary>
    private string? FtWholeDay(string one, string typed)
    {
        if (DxNewOf(one) is not { Length: > 1 } name || AkDaysOf(CwDated(one, FrameClock().Date)).Select(d => d.Date).Distinct().ToList() is not [var day]) return null;
        var clause = FbClause(typed, name);
        if (!FtWants.IsMatch(clause) && !FtWants.IsMatch(typed)) return null;
        return one.Any(SearchTerms.IsCjk) && !one.StartsWith("Add", StringComparison.OrdinalIgnoreCase) ? $"加{name}，{DayText(day, false)}全天" : $"Add {name} on {day.ToString("d MMMM", CultureInfo.InvariantCulture)}, all day";
    }

    private static readonly Regex FtWants = new(@"还要|还得|还想|也要|也得|也想|要去|得去|想去|打算|记得|别忘|顺便|再加|\b(?:need\s+to|have\s+to|got(?:ta|\s+to)|must|wanna|want\s+to|gonna|going\s+to|also|remember\s+to|two\s+things|\w+\s+things)\b", Loose);

    private static readonly Regex
        FtAsksWhen = new(@"^When\s+is\s+(?<x>.+?)(?:\s+due)?\s*\?$|^(?<x>.+?)(?:是|在)?(?:什么时候|几号|哪天|几点)(?:截止|到期|要?交)?[？?]$", Loose),
        FtAsksFree = new(@"^(?:Am\s+I|Is)\b.*\bfree\b.*\?$|^How\s+(?:many|much)\b.*\bfree\b.*\?$|有空吗[？?]$", Loose);

    private static DayOfWeek FtWeekdayOf(Match m) => m.Groups["z"] is { Success: true } z
        ? (DayOfWeek)(("一二三四五六日天".IndexOf(z.Value[0]) + 1) is var n && n >= 7 ? 0 : n)
        : Enum.GetValues<DayOfWeek>().First(d => d.ToString().Equals(m.Groups["w"].Value, StringComparison.OrdinalIgnoreCase));

    private static string FtLong(int minutes, bool zh) => zh ? minutes % 60 == 0 ? $"{minutes / 60}小时" : $"{minutes}分钟" : minutes == 60 ? "1 hour" : minutes % 60 == 0 ? $"{minutes / 60} hours" : $"{minutes} minutes";

    /// <summary>The day a change of this entry waits for, under To confirm.</summary>
    private IEnumerable<DateTime> FtWaitsFor(string name) =>
        Gate.Pending().Where(p => p.Changes is [{ Target: PlannerTools.TargetScheduleUpdate } c] && PlannerTools.SplitPlace(Field(c.Payload, "title")).Title.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(p => DateTime.TryParse(Field(p.Changes[0].Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : (DateTime?)null).OfType<DateTime>();

    /// <summary>The day in a plain sentence, written as another one.</summary>
    private string? FtSwapDay(string sentence, DateTime old, DateTime now, bool zh)
    {
        var today = FrameClock().Date;
        var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(sentence, today), today);
        var was = ImageEvents.DatesIn(spelled, today).FirstOrDefault(d => d.Date.Date == old);
        if (was.Text is not { Length: > 0 } text || spelled.IndexOf(text, StringComparison.OrdinalIgnoreCase) is not (>= 0 and var at)) return null;
        var before = FtWeekday.Replace(spelled[..at], m => m.Index + m.Length >= at - 2 ? string.Empty : m.Value);
        // "a movie today at 8", said of the second: "a movie on 2 January at 8"
        return before + (zh || Regex.IsMatch(before, @"\b(?:on|due|to|by|from|until|till|for|before|after)\s*$", Loose) ? string.Empty : "on ") + FtDate(now, zh) + spelled[(at + text.Length)..];
    }

    private static string FtDate(DateTime d, bool zh) => zh ? DayText(d, false) : d.ToString("d MMMM", CultureInfo.InvariantCulture);

    /// <summary>"it still shows", right behind an answer that nothing was deleted.</summary>
    private bool? FtStillThere(string said) => FtThere.IsMatch(said) && _talkSoFar is [.., { Answer: { Length: > 0 } told9 }] && (told9.Contains("没有删任何东西", StringComparison.Ordinal) || told9.Contains("not deleted anything", StringComparison.Ordinal))
        ? told9.Contains("任务", StringComparison.Ordinal) || Regex.IsMatch(told9, @"\btasks?\b", Loose) : null;

    /// <summary>「下雨就算了」: of the card, or of what was written, within the last turns.</summary>
    private (string Title, bool Waits)? FtIfThenNot(string said)
    {
        if (!FtIfNot.IsMatch(said) || _madeAll.Count == 0) return null;
        var last9 = _madeAll[^1];
        return Math.Max(_turnNo, _sentenceFrom) - last9.Turn > 6 ? null : (last9.Title, Gate.Pending().Any(p => p.Id == last9.Id));
    }

    /// <summary>What may move, in a sentence that was heard as talk, and next as the move: "the lunch itself might be half one instead not sure".</summary>
    private (string Name, int At)? _ftMaybe;

    private static string? FtMaybeMoves(Meaning? other, string said) =>
        other is { Kind: MeaningReader.Order, Say: [{ } one] } && FtVerbMoves.IsMatch(one.Trim()) && FtMaybe.IsMatch(said) && other.Lean is { Length: > 1 } lean ? lean : null;

    /// <summary>Until when "what do I have to do" asks: today, tomorrow, this week; null when no such word was said.</summary>
    private static (DateTime Until, string Zh, string En)? FtDueBy(string said, DateTime today) =>
        Regex.IsMatch(said, @"今天|今晚|\b(?:today|tonight)\b", Loose) ? (today, "今天", "today")
        : Regex.IsMatch(said, @"明天|\b(?:tomorrow|tmr|tmrw)\b", Loose) ? (today.AddDays(1), "明天", "tomorrow")
        : Regex.IsMatch(said, @"(?<!下)(?<!上)(?:这|本)(?:个)?(?:周|星期|礼拜)(?!末)|\bthis\s+week\b", Loose) ? (today.AddDays((7 - (int)today.DayOfWeek) % 7), "这周日", "this Sunday")
        // "what else is still to do before the new year" (12-28)
        : Regex.IsMatch(said, @"\b(?:before|by|until|till)\s+(?:the\s+)?(?:new\s+year|end\s+of\s+(?:the\s+)?year|year\s+ends?)|(?:新年|元旦|年底|跨年|过年)(?:之|以)?前|年前", Loose) ? (new DateTime(today.Year, 12, 31), "12月31日", "31 December") : null;

    /// <summary>The sentence whose two things change places, and the one that asks for a note to be taken off.</summary>
    private int _ftSwapped = -9, _ftNoteOff = -9, _ftUnsure = -9, _ftKept = -9, _ftRights = -9;

    private static string? FtWishName(string x)
    {
        var s = IntentFrame.WithoutDatesAndTimes(x).Trim();
        s = Regex.Replace(s, @"^(?:有)?(?:空)?(?:再)?去(?=约|跟|和|找)|^(?:again|to)\s+|\s+(?:on|at|this|next)$", string.Empty, Loose).Trim();
        return s.Length is > 1 and < 40 ? s : null;
    }

    private void FtCounted(DateTime day) { _countedDays.Add(day.Date); _relDays.Add(day.Date); }

    /// <summary>
    /// A weekday in a reading of which the student said more, or said nothing: "saturday the second" is the second; "after that i wanna celebrate" of an exam on Friday the eighth is that Friday, and so is
    /// 「周五晚上家庭聚餐完了还想唱歌」 of a lunch on Friday the first. Read as the coming one until now (12-28).
    /// </summary>
    private Meaning FtDays(Meaning read, string said, List<MeaningLine> lines)
    {
        if (!NwReader || read.Kind != MeaningReader.Order || read.Say.Count == 0 || said.Length > 320) return read;
        var today = FrameClock().Date;
        var words = CwDated(OneSpelling.Of(said), today);
        var typed = AkDaysOf(words).Select(d => d.Date).Distinct().ToList();
        var typedWeekdays = FtWeekday.Matches(words).Select(FtWeekdayOf).ToHashSet();
        var clauses = Regex.Split(words, @"[,，.。;；!！?？、\n]|\s+(?:and|then|also|but|plus)\s+|还有|另外|然后|顺便", Loose).Where(c => c.Trim().Length > 0).ToList();
        List<string> say = [.. read.Say];
        var any = false;
        for (var i = 0; i < say.Count; i++)
        {
            var one = say[i];
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set)", Loose);
            // 「两天内截止」, "due within two days"
            if (FtWithin.Match(one) is { Success: true } within && Regex.IsMatch(one, @"截止|\bdue\b", Loose))
            {
                var n = within.Groups["n"].Success ? int.TryParse(within.Groups["n"].Value, out var x) ? x : SpokenTimes.NumberIn(within.Groups["n"].Value) ?? Array.IndexOf(ChNumber.Split('|'), within.Groups["n"].Value.ToLowerInvariant()) + 1 : 2;
                if (n is > 0 and < 15)
                {
                    say[i] = Regex.Replace(one.Remove(within.Index, within.Length).Insert(within.Index, FtDate(today.AddDays(n), zh)), @"(\d日)(?:\s*周[一二三四五六日])?之?内?", "$1", Loose);
                    (any, _) = (true, 0);
                    FtCounted(today.AddDays(n));
                    NoteMeant("the days that were given are counted: " + say[i]);
                    continue;
                }
            }

            // "mean the tuesday after": the Tuesday behind the day that was told of it last
            if (FtVerbMoves.IsMatch(one) && FtWeekdayAfter.Match(words) is { Success: true } behind9 && FtSubject(one, lines) is { Day: not null } its9 && AkDaysOf(one).Select(d => d.Date).Distinct().ToList() is [var heard9]
                && lines.Where(l => l.Day is not null && l.Name.Equals(its9.Name, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Concat(FtWaitsFor(its9.Name)).Max() is var last9 && FtWeekdayOf(behind9) is var wd9 && last9.AddDays(((int)wd9 - (int)last9.DayOfWeek + 6) % 7 + 1) is var next9)
            {
                if (heard9 != next9 && FtSwapDay(one, heard9, next9, zh) is { } moved9) { say[i] = moved9; any = true; NoteMeant("the one after the day told last: " + moved9); }
                FtCounted(next9);
                if (heard9 != its9.Day!.Value.Date) _ftUnsure = _sentenceFrom;   // behind which of the days is the student's to say: shown only; 「那下个周一」 of a thing on this Monday can only be the one after it
                continue;
            }

            // "revise chapter 4 before the stats exam": the last day for it is the one before (NextTo.cs)
            if (Regex.IsMatch(one, @"^(?:Add\s+a\s+task|加个任务)", Loose) && Regex.IsMatch(words, @"\bbefore\b|之?前", Loose)) continue;
            if (FtDated.IsMatch(one) || FtWeekday.Matches(one) is not [{ } w] || AkDaysOf(one).Select(d => d.Date).Distinct().ToList() is not [var at] || at.DayOfWeek != FtWeekdayOf(w)) continue;
            var own = NtSubject.Match(one) is { Success: true } subject ? subject.Groups["n"].Value.Trim() : DxNewOf(one) ?? string.Empty;
            DateTime? to = null;
            if (!typed.Contains(at) && typed.Where(d => d.DayOfWeek == at.DayOfWeek && d > at).ToList() is [var exact] && clauses.Any(c => FtWeekday.Matches(c).Any(x => FtWeekdayOf(x) == at.DayOfWeek) && AkDaysOf(c).Any(d => d.Date == exact))) to = exact;
            else if (typed.All(d => d.DayOfWeek == at.DayOfWeek))
            {
                var there = lines.Where(l => l.Day is { } d && d.Date.DayOfWeek == at.DayOfWeek && d.Date > at && l.Name.Length > 1 && !l.Name.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList();
                var weekdaySaid = typedWeekdays.Contains(at.DayOfWeek);
                var its = weekdaySaid ? clauses.Where(c => FtWeekday.Matches(c).Any(x => FtWeekdayOf(x) == at.DayOfWeek)).ToList() : [words];
                if ((!weekdaySaid || its.Any(FtBehind.IsMatch)) && there.Where(l => its.Any(c => FbNames(c, l.Name))).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var ofNamed]) to = ofNamed;
                else if (!weekdaySaid && typed.Count == 0 && there.Where(l => l.Name.Equals(read.Lean, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var ofLean]) to = ofLean;
            }

            if (to is not { } day) continue;
            say[i] = one.Remove(w.Index, w.Length).Insert(w.Index, (w.Groups["on"].Success ? "on " : string.Empty) + FtDate(day, zh));
            any = true;
            FtCounted(day);
            NoteMeant("the day of what it is said of: " + say[i]);
        }

        return any ? read with { Say = say } : read;
    }

    /// <summary>The known thing a plain sentence begins with, behind its verb; "Print Lab report 3" as well, whose number is part of the name.</summary>
    private static MeaningLine? FtSubject(string sentence, IEnumerable<MeaningLine> lines)
    {
        if (FtVerb.Match(sentence.Trim()) is not { Success: true } verb) return null;
        var rest = sentence.Trim()[verb.Length..];
        return lines.Where(l => l.Name.Length > 1 && rest.StartsWith(l.Name, StringComparison.OrdinalIgnoreCase) && (rest.Length == l.Name.Length || SearchTerms.IsCjk(l.Name[^1]) || !char.IsLetterOrDigit(rest[l.Name.Length]))).OrderByDescending(l => l.Name.Length).FirstOrDefault();
    }

    /// <summary>What stands at the head of the answer to this sentence.</summary>
    private (string Text, int At)? _ftHead;

    /// <summary>What a plain sentence of the reading left out, and the student's own words or the talk say (12-28).</summary>
    private Meaning FtRead(Meaning read, string said, List<MeaningLine> lines, IReadOnlyList<(string Said, string Answer)> before)
    {
        if (!NwReader || said.Length > 320) return read;
        var words = OneSpelling.Of(said);
        var today = FrameClock().Date;
        if (read.Kind == MeaningReader.Chat)
        {
            // "i havent answered so dont put anything yet just tell me if im busy then"
            if (FtTellMe.IsMatch(words) && AkDaysOf(CwDated(words, today)).Select(d => d.Date).Distinct().ToList() is [var then])
            {
                NoteMeant("it asks whether that day is free");
                return new Meaning(MeaningReader.Ask, read.Lean, [said.Any(SearchTerms.IsCjk) ? $"{DayText(then, false)}有空吗？" : $"Am I free on {then.ToString("d MMMM", CultureInfo.InvariantCulture)}?"]);
            }

            return read;
        }

        if (read.Kind == MeaningReader.Ask && read.Say is [{ } asks])
        {
            // 「考试在它前面吧」, said of the book that was just spoken of: which of the two comes first
            if (FtBeforeThat.Match(words.Trim()) is { Success: true } ofTwo && read.Lean is { Length: > 1 } that && lines.Any(l => l.Name.Equals(that, StringComparison.OrdinalIgnoreCase))
                && lines.Where(l => l.Name.Length > 1 && !l.Name.Equals(that, StringComparison.OrdinalIgnoreCase) && FbNames(ofTwo.Groups["x"].Value, l.Name)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var firstOf])
            {
                NoteMeant("which of the two comes first");
                return read with { Say = [said.Any(SearchTerms.IsCjk) ? $"{firstOf}和{that}哪个先？" : $"Is {firstOf} before or after {that}?"] };
            }

            // 「期末考前还有别的事吗」, of an exam in two weeks: from now until it, and not the hours before it on that day
            if (FtBeforeIt.Match(asks.Trim()) is { Success: true } until && !FtThatDay.IsMatch(said) && lines.Where(l => l.Day is { } d && d.Date > today.AddDays(1) && l.Name.Equals(until.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var last9])
            {
                NoteMeant("from now until it");
                return read with { Say = [asks.Any(SearchTerms.IsCjk) && !asks.StartsWith("What", StringComparison.OrdinalIgnoreCase) ? $"今天到{DayText(last9, false)}有什么安排？" : $"What do I have from today to {last9.ToString("d MMMM", CultureInfo.InvariantCulture)}?"] };
            }

            return read;
        }

        if (read.Kind != MeaningReader.Order || read.Say.Count == 0) return read;
        var known = lines.Where(l => l.Name.Length > 1).ToList();
        // 「1号中午12点前别给我排东西 顺便2号晚上6点约了老同学吃饭」: the first part puts nothing down, and the other one is carried out
        if (read.Say.Count > 1 && FtKeepPart.IsMatch(said) && read.Say.Where(s => !FtFreeNamed.IsMatch(s.Trim())).ToList() is { Count: > 0 } rest8 && rest8.Count < read.Say.Count)
        {
            _ftHead = (string.Empty, _sentenceFrom);
            _ftKept = _sentenceFrom;
            NoteMeant("nothing is to go in there, and the rest is carried out");
            read = read with { Say = rest8 };
        }

        // 「考前那天晚上什么都别给我排」, "no planning on saturday": nothing goes in by itself, and what is there that day is told
        // "i'll take the whole day off too, no plans, just mark it day off": that is to be put down (12-28)
        if (FtKeepFree.IsMatch(said) && !FtMarkIt.IsMatch(said) && !read.Say.Any(s => FtVerbMoves.IsMatch(s)) && !(_ftKept == _sentenceFrom && !read.Say.Any(s => FtFreeNamed.IsMatch(s.Trim()))))
        {
            var ofNext = FtNextDay.IsMatch(said) ? known.Where(l => l.Day is not null && l.Name.Equals(read.Lean, StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date.AddDays(1)).Distinct().ToList() : [];
            var free = ofNext.Count == 1 ? ofNext : AkDaysOf(CwDated(string.Join(" ", read.Say), today)).Concat(AkDaysOf(CwDated(words, today))).Select(d => d.Date).Distinct().Take(1).ToList();
            // 「考前那天晚上」, heard as the day of the exam (12-28)
            if (free is [var ofIt] && FwDayBefore.IsMatch(said) && known.Any(l => l.Day is { } itsOwn && itsOwn.Date == ofIt)) free = [ofIt.AddDays(-1)];
            if (free is [var kept9])
            {
                var zh = said.Any(SearchTerms.IsCjk);
                var part = IntentFrame.HalfAlone(said, null) ?? IntentFrame.HalfAlone(string.Join(" ", read.Say), null) ?? (Regex.IsMatch(said, "[那当前]晚") ? "晚上" : null);
                _ftHead = (string.Empty, _sentenceFrom);
                FtCounted(kept9);
                NoteMeant("nothing is to go in there");
                return new Meaning(MeaningReader.Ask, read.Lean, [zh ? $"{DayText(kept9, false)}{part}有空吗？" : $"Am I free on {kept9.ToString("d MMMM", CultureInfo.InvariantCulture)}{(part switch { "上午" => " in the morning", "中午" => " at noon", "下午" => " in the afternoon", "晚上" => " in the evening", _ => string.Empty })}?"]);
            }
        }

        // "rent paid yet": it is asked, and nothing is ticked
        if (read.Say is [{ } done9] && FtDoneYet.IsMatch(said) && FtMarks.Match(done9.Trim()) is { Success: true } marks)
        {
            NoteMeant("whether it is done is asked");
            return new Meaning(MeaningReader.Ask, read.Lean, [said.Any(SearchTerms.IsCjk) ? $"{marks.Groups["x"].Value.Trim()}做完了吗？" : $"Is {marks.Groups["x"].Value.Trim()} done?"]);
        }

        // "take the note off": a note is not the entry, and it is taken off where it stands
        if (read.Say is [{ } offs] && FtNoteOff.IsMatch(offs.Trim()))
        {
            NoteMeant("the note, and not the entry");
            _ftNoteOff = _sentenceFrom;
            return read;
        }

        // 「再下一个礼拜的先不要」, read as a move to that week: nothing is to be done
        if (read.Say is [{ } only9] && FtNotNow.IsMatch(words.Trim()) && !NtHasHour(only9, today) && !FtVerbDrops.IsMatch(only9))
        {
            NoteMeant("not now: nothing is done");
            return new Meaning(MeaningReader.Chat, read.Lean, []);
        }

        // 「周四想约小美吃晚饭……不对周四跨年，周三七点吧」, read as the New Year's dinner moved to Wednesday: what is wished for is new, and the dinner is only why
        if (read.Say is [{ } moved9] && FbLast() is null && FtSubject(moved9, known) is { Card: false } reason && FtVerbMoves.IsMatch(moved9) && FtMoves.Match(moved9) is { Success: true } to9 && (said.Any(SearchTerms.IsCjk) ? FtWishZh : FtWishEn).Match(known.Aggregate(said, (t, l) => t.Replace(l.Name, " · ", StringComparison.OrdinalIgnoreCase))) is { Success: true } wish
            && FtWishName(wish.Groups["x"].Value) is { Length: > 2 } wished && SharedWith(wished, reason.Name, reason.Name.Any(SearchTerms.IsCjk)).Length < 2)
        {
            NoteMeant("what is wished for is new: " + wished);
            var when9 = to9.Groups["w"].Value.Trim();
            return read with { Say = [said.Any(SearchTerms.IsCjk) ? $"加{wished}，{when9}。" : $"Add {wished} {(Regex.IsMatch(when9, @"^(?:today|tomorrow|tonight|this|next|on|at)\b", Loose) ? string.Empty : "on ")}{when9}."] };
        }

        // 「周日有没有空，我想约阿俊打球」, then 「那就下午三点到五点」, read as the film with him moved there: what was wished for just before is new (12-28)
        if (read.Say is [{ } moved8] && FbLast() is null && FtSubject(moved8, known) is { Card: false } other8 && FtVerbMoves.IsMatch(moved8) && !FbNames(words, other8.Name) && FtMoves.Match(moved8) is { Success: true } whither8 && _talkSoFar is [.., { Said: { Length: > 0 and < 160 } wish0 } turn8] && _turnNo - turn8.Turn <= 1
            && (wish0.Any(SearchTerms.IsCjk) ? FtWishZh : FtWishEn).Match(wish0) is { Success: true } wish8 && FtWishName(wish8.Groups["x"].Value) is { Length: > 2 } wished8 && !known.Any(l => l.Name.Equals(wished8, StringComparison.OrdinalIgnoreCase)) && FwOther(wished8, other8.Name))
        {
            NoteMeant("what was wished for just before is new: " + wished8);
            var when8 = whither8.Groups["w"].Value.Trim();
            return read with { Say = [said.Any(SearchTerms.IsCjk) ? $"加{wished8}，{when8}。" : $"Add {wished8} {(Regex.IsMatch(when8, @"^(?:today|tomorrow|tonight|this|next|on|at|from)\b", Loose) ? string.Empty : "on ")}{when8}."] };
        }

        // "swap driving and lunch" with two lunches: the one the reading named, and it is only shown
        if (read.Say is [{ } s1, { } s2] && FtSwap.IsMatch(words) && Named(s1) is { Day: not null, Start: not null } x1 && Named(s2) is { Day: not null, Start: not null } x2 && x1.Name != x2.Name)
        {
            FtCounted(x1.Day!.Value);
            FtCounted(x2.Day!.Value);
            _workedHours.UnionWith([x1.Start!.Value.ToString("HH:mm", CultureInfo.InvariantCulture), x2.Start!.Value.ToString("HH:mm", CultureInfo.InvariantCulture)]);
            _ftSwapped = _sentenceFrom;
            if (new[] { x1, x2 }.Any(x => SharedWith(words, x.Name, x.Name.Any(SearchTerms.IsCjk)) is { Length: > 1 } shared9 && known.Where(l => !l.Due && !l.TaskCard).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(n => shared9.Split(' ').All(w => n.Contains(w, StringComparison.OrdinalIgnoreCase))) > 1)) _ftUnsure = _sentenceFrom;
        }

        // "no, lunch is tuesday", behind the swap of two things: that one goes back, day and hour
        if (read.Say is [{ } back9] && _talkSoFar is [.., { } swapped9] && _turnNo - swapped9.Turn <= 1 && FtSwap.IsMatch(swapped9.Said) && FtMoves.Match(back9) is { Success: true } to8 && !NtHasHour(back9, today) && !NtHasHour(words, today) && AkDaysOf(to8.Groups["w"].Value) is [var onto9]
            && (_lastAtOnce is { } l9 && _turnNo - l9.Turn <= 1 ? _withLast.Select(w => (Title: BareName(w.Title), w.Was)).Append((Title: BareName(l9.Title), l9.Was)).Where(w => w.Title.Equals(to8.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() : []) is [var stood9] && AkDaysOf(stood9.Was) is [var was9, ..] && was9.Date == onto9.Date)
        {
            NoteMeant("that one of the two goes back: " + stood9.Title);
            _onlyBack = (stood9.Title, _turnNo);
            _asItWas = _turnNo;
            return read with { Say = [said.Any(SearchTerms.IsCjk) ? "撤销刚才的改动。" : "Undo the last change."] };
        }

        // 「不是改期限啦 就提醒我30号转账」, behind a change just made: it goes back, and what they are to be reminded of is a task of its own
        if (FtNotTheDay.IsMatch(said) && FbLast() is not null && _lastAtOnce is { } wrongly && _turnNo - wrongly.Turn <= 1 && FtRemindOn.Match(said) is { Success: true } on && on.Groups["d"].Success)
        {
            var zh = said.Any(SearchTerms.IsCjk);
            NoteMeant("not the day of it: undone, and a task of its own");
            _asItWas = _turnNo;
            return read with { Say = zh ? ["撤销刚才的改动。", $"加个任务：{on.Groups["x"].Value.Trim()}，{on.Groups["d"].Value.Trim()}截止。"] : ["Undo the last change.", $"Add a task: {on.Groups["x"].Value.Trim()}, due {on.Groups["d"].Value.Trim()}."] };
        }

        // "swap only the times of the dentist and the group meeting": the hours, and each stays on its day; "i mean the time only, day stay", behind the swap of both
        if (FtSwap.IsMatch(words) && FtTimeOnly.IsMatch(words) && read.Say is [{ } swapA, { } swapB] && Named(swapA) is { Day: not null, Start: not null } a && Named(swapB) is { Day: not null, Start: not null } b && a.Name != b.Name)
            return Swapped((a.Name, a.Day!.Value, a.Start!.Value), (b.Name, b.Day!.Value, b.Start!.Value));
        if (FtTimeOnly.IsMatch(words) && _lastAtOnce is { } lastly && _turnNo - lastly.Turn <= 2 && _withLast.Where(w => w.Title != lastly.Title).ToList() is [var other] && AkDaysOf(lastly.Was) is [var d1, ..] && AkDaysOf(other.Was) is [var d2, ..] && CwHours(lastly.Was).From is { } h1 && CwHours(other.Was).From is { } h2)
            return Swapped((BareName(lastly.Title), d1, h1), (BareName(other.Title), d2, h2));

        List<string> say = [.. read.Say];
        for (var i = 0; i < say.Count; i++)
            if (One(say[i].Trim()) is { } better)
            {
                NoteMeant("said in full by the talk: " + better);
                say[i] = better;
            }

        return say.SequenceEqual(read.Say) ? read : read with { Say = say };

        MeaningLine? Named(string sentence) => FtSubject(sentence, known);

        Meaning Swapped((string Name, DateTime Day, TimeOnly At) x, (string Name, DateTime Day, TimeOnly At) y)
        {
            var zh = said.Any(SearchTerms.IsCjk);
            _workedHours.UnionWith([x.At.ToString("HH:mm", CultureInfo.InvariantCulture), y.At.ToString("HH:mm", CultureInfo.InvariantCulture)]);
            FtCounted(x.Day);
            FtCounted(y.Day);
            NoteMeant("only the hours change places");
            _ftSwapped = _sentenceFrom;
            if (_lastAtOnce is { } first9 && _turnNo - first9.Turn <= 2) _ftRights = _sentenceFrom;   // it puts the swap right: "forget it" takes back both
            string Move(string name, DateTime day, TimeOnly at) => zh ? $"把{name}改到{DayText(day, false)}{NtClock(at, true)}。" : $"Move {name} to {day.ToString("d MMMM", CultureInfo.InvariantCulture)} at {NtClock(at, false)}.";
            return read with { Say = [Move(x.Name, x.Day, y.At), Move(y.Name, y.Day, x.At)] };
        }

        string? One(string one)
        {
            var zh = one.Any(SearchTerms.IsCjk) && !Regex.IsMatch(one, "^(?:add|move|make|set|delete)", Loose);
            var verb = Regex.IsMatch(one, @"^Add\s+a\s+task\b", Loose) ? "task" : VerbOf(one.TrimEnd('.', '。'), zh);
            var alone = read.Say.Count == 1;
            // 「把周三的小组会改到…」, of the only one there is, which is on Tuesday: the day in front is where it goes, or nothing at all
            if (verb == "move" && FtDayOf.Match(one) is { Success: true } dayOf && known.Where(l => !l.Card && l.Day is not null && l.Name.Equals(dayOf.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() is [{ Day: { } standsOn } only] && !Gate.Pending().Any(p => p.Changes.Count > 0 && Field(p.Changes[0].Payload, "title").StartsWith(only.Name, StringComparison.OrdinalIgnoreCase))
                && AkDaysOf(dayOf.Groups["d"].Value).Select(d => d.Date).ToList() is [var saidOn] && saidOn != standsOn.Date)
                one = zh ? $"把{only.Name}{dayOf.Groups["r"].Value}" : $"Move {only.Name} {dayOf.Groups["r"].Value}";
            // "can it be like half an hour later", read as a bare "later"
            if (alone && FtLater.Match(one) is { Success: true } later && known.Any(l => l.Name.Equals(later.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) && (MinutesSaid(words) ?? SaidLength(words)) is { } by && by.TotalMinutes is >= 5 and <= 720)
            {
                var early = FtEarly.IsMatch(later.Groups["w"].Value);
                if ((early ? FtEarlySaid : FtLaterSaid).IsMatch(words)) return zh ? $"把{later.Groups["x"].Value.Trim()}{(early ? "提前" : "推迟")}{FtLong((int)by.TotalMinutes, true)}。" : $"Move {later.Groups["x"].Value.Trim()} {FtLong((int)by.TotalMinutes, false)} {(early ? "earlier" : "later")}.";
            }

            // "half an hour" was taken for the whole length: "longer not shorter"
            if (alone && FtLongerNot.IsMatch(words) && FbLast() is { Task: false } last && CwHours(last.Was) is ({ } a1, { } a2) && CwHours(last.Now) is ({ } b1, { } b2) && b2 - b1 < a2 - a1 && a2.Add(b2 - b1) is var till && till > a2)
            {
                _cwRight = true;
                _workedHours.UnionWith([a1.ToString("HH:mm", CultureInfo.InvariantCulture), till.ToString("HH:mm", CultureInfo.InvariantCulture)]);
                return zh ? $"把{BareName(last.Title)}改到{a1:HH:mm}到{till:HH:mm}。" : $"Move {BareName(last.Title)} to {a1:HH:mm}-{till:HH:mm}.";
            }

            // "book nap two": the hour at the end, and no part of the name
            if (verb == "add" && !zh && !NtHasHour(one, today) && FtNameHour.Match(one) is { Success: true } hour && !FtOfADay.IsMatch(hour.Groups["x"].Value.Trim()) && !FtNumbered.IsMatch(hour.Groups["x"].Value.Trim()) && Regex.IsMatch(words, $@"\b{hour.Groups["n"].Value}\W*$", Loose)
                && FbHourIn((Regex.IsMatch(one, @"\bmorning\b", Loose) ? "morning at " : "at ") + hour.Groups["n"].Value, new TimeOnly(14, 0)) is { } atHour)
            {
                _workedHours.Add(atHour.ToString("HH:mm", CultureInfo.InvariantCulture));
                return Regex.Replace(one.Remove(hour.Groups["n"].Index, hour.Groups["n"].Length).TrimEnd('.', ' '), @"\s{2,}", " ") + $" at {NtClock(atHour, false)}.";
            }

            // "i need to do a food shop and it has to be before sunday shift": the last day for it, and no part of its name
            if (verb == "add" && !NtHasHour(one, today) && FtBeforeThing.Match(one) is { Success: true } ahead && known.FirstOrDefault(l => l.Day is not null && (l.Name.Equals(ahead.Groups["t"].Value.Trim(), StringComparison.OrdinalIgnoreCase) || FbNames(ahead.Groups["t"].Value, l.Name))) is { Day: { } itsDay }
                && AkDaysOf(ahead.Groups["d"].Value) is [var onDay] && onDay.Date < itsDay.Date && FtMust.IsMatch(words))
            {
                FtCounted(onDay);
                return zh ? $"加个任务：{ahead.Groups["x"].Value.Trim()}，{DayText(onDay, false)}截止。" : $"Add a task: {ahead.Groups["x"].Value.Trim()}, due {onDay.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
            }

            // "gym tmr after driving?", then "tired la, shift to sunday morning 9": it was never put down, so it is put down now
            if (verb == "move" && FtMoves.Match(one) is { Success: true } moves && moves.Groups["x"].Value.Trim() is { Length: > 1 } gone && !_madeAll.Any(m => FbNames(gone, m.Title)) && !(NwReader && Gate.Pending().Any(p => p.Changes is [{ } c0] && (Field(c0.Payload, "title") ?? string.Empty).Trim().Equals(gone, StringComparison.OrdinalIgnoreCase))) && !known.Any(l => l.Name.Contains(gone, StringComparison.OrdinalIgnoreCase) || gone.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) && LooselyCalled(gone, [.. known.Select(l => l.Name)]) is null
                && !(CurrentFrame is { Waiting: not "none", Title: { } asked } && asked.Contains(gone, StringComparison.OrdinalIgnoreCase)) && before.TakeLast(2).Any(t => t.Said.Contains(gone, StringComparison.OrdinalIgnoreCase)))
            {
                var when = moves.Groups["w"].Value.Trim();
                if (NwReader && AkDaysOf(when).Count == 0 && AkDaysOf(words).Count == 0 && before.LastOrDefault(t => t.Said.Contains(gone, StringComparison.OrdinalIgnoreCase)).Said is { Length: > 0 } asked9 && !before.SkipWhile(t => t.Said != asked9).Skip(1).Any(t => SaysDay(t.Said)) && AkDaysOf(OneSpelling.Of(asked9)).Select(d => d.Date).Distinct().ToList() is [var askedDay] && askedDay >= today
                    && FbHourIn(Regex.IsMatch(when, @"^\d") ? "at " + when : when, IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(OneSpelling.Of(asked9), today), today)) is [{ } at8, ..] && TimeOnly.TryParse(at8.Start, CultureInfo.InvariantCulture, out var was8) ? was8 : new TimeOnly(13, 0)) is { } hour8)
                {
                    var long8 = MinutesSaid(words) ?? MinutesSaid(asked9);
                    FtCounted(askedDay);
                    _seDays.Add(askedDay);
                    _workedHours.Add(hour8.ToString("HH:mm", CultureInfo.InvariantCulture));   // which half of the day was a guess: the answer says so
                    if (long8 is { } l8) _workedHours.Add(hour8.Add(l8).ToString("HH:mm", CultureInfo.InvariantCulture));
                    return zh ? $"加{gone}，{FtDate(askedDay, true)}{hour8:HH\\:mm}{(long8 is { } z8 ? $"到{hour8.Add(z8):HH\\:mm}" : string.Empty)}。" : $"Add {gone} on {FtDate(askedDay, false)} {(long8 is { } e8 ? $"from {hour8:HH\\:mm} to {hour8.Add(e8):HH\\:mm}" : $"at {hour8:HH\\:mm}")}.";
                }

                return zh ? $"加{gone}，{when}。" : $"Add {gone} {(Regex.IsMatch(when, @"^(?:today|tomorrow|tonight|this|next|on|at)\b", Loose) ? string.Empty : Regex.IsMatch(when, @"^\d{1,2}(?:[:.]\d{2})?(?:\s*[ap]\.?m\b|$)|^(?:noon|midnight)\b", Loose) ? "at " : "on ")}{when}.";
            }

            // 「刚刚那个改错了，是小组会不是牙医，牙医别动」, read as another name for the dentist
            if (alone && verb == "delete" && FtEntryOf.Match(one) is { Success: true } entry && Named(one) is null && !SaysDay(entry.Groups["x"].Value) && !Regex.IsMatch(entry.Groups["x"].Value, @"全部|所有|一切|\b(?:all|every|everything|whole)\b", Loose)) return zh ? $"删除{entry.Groups["x"].Value.Trim()}。" : $"Delete {entry.Groups["x"].Value.Trim()}.";
            if (alone && verb == "rename" && (FbLast() is not null || CwCards(3).Count > 0) && FtWrong.IsMatch(said) && !Regex.IsMatch(said, @"名字|名称|标题|改名|\b(?:name|title|rename|call)\w*\b", Loose))
            {
                _asItWas = _turnNo;
                return zh ? "撤销刚才的改动。" : "Undo the last change.";
            }

            // "hang on make it monday after the dentist": a task has a last day, and no place behind another thing (12-28: the dentist was moved instead)
            if (verb == "move" && Named(one) is { } waitsFor && (waitsFor.Due || waitsFor.TaskCard) && FtBesideThing.Match(one) is { Success: true } besideIt && known.Any(l => !l.Name.Equals(waitsFor.Name, StringComparison.OrdinalIgnoreCase) && FbNames(besideIt.Groups["t"].Value, l.Name)) && SaysDay(one.Remove(besideIt.Index, besideIt.Length)))
                return one.Remove(besideIt.Index, besideIt.Length).TrimEnd('.', '。', ' ', '，', ',') + (zh ? "。" : ".");
            // 「猫粮买好了」 of the card 「买猫粮」 that waits, read as the task once more
            if (verb is "task" or "add" && DxNewOf(one)?.Replace("task: ", string.Empty, StringComparison.OrdinalIgnoreCase) is { Length: > 1 } doneNow && (TellsDone(said) || FtDone.IsMatch(said)) && CwCards(6).Any(c => c.Name.Equals(doneNow.Trim(), StringComparison.OrdinalIgnoreCase))) return zh ? $"{doneNow.Trim()}做完了。" : $"Mark {doneNow.Trim()} as done.";

            // "could you put badminton there instead same time the choir was"
            if (verb == "move" && !NtHasHour(one, today) && SaysDay(one) && FtSameTime.Match(words) is { Success: true } same && NtSubject.Match(one) is { Success: true } mover
                && known.Where(l => l.Start is not null && !l.Name.Equals(mover.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) && FbNames(same.Groups["x"].Value, l.Name)).DistinctBy(l => (l.Name, l.Start)).ToList() is [{ Start: { } itsStart }])
            {
                _workedHours.Add(itsStart.ToString("HH:mm", CultureInfo.InvariantCulture));
                return zh ? one.TrimEnd('。') + NtClock(itsStart, true) + "。" : one.TrimEnd('.', ' ') + $" at {NtClock(itsStart, false)}.";
            }

            // 「加一个吧 时间一样」: the hours of the one that is there
            if (verb == "add" && FtSameBehind.IsMatch(one)) one = FtSameBehind.Replace(one, zh ? "。" : ".");
            if (verb == "add" && !NtHasHour(one, today) && FtSameHours.IsMatch(words) && DxNewOf(one) is { Length: > 1 } called && known.LastOrDefault(l => l is { Start: not null, End: not null } && l.Name.Equals(called.Trim(), StringComparison.OrdinalIgnoreCase)) is { Start: { } s9, End: { } e9 })
            {
                _workedHours.UnionWith([s9.ToString("HH:mm", CultureInfo.InvariantCulture), e9.ToString("HH:mm", CultureInfo.InvariantCulture)]);
                return zh ? $"{one.TrimEnd('。')}{NtClock(s9, true)}到{NtClock(e9, true)}。" : $"{one.TrimEnd('.', ' ')} from {NtClock(s9, false)} to {NtClock(e9, false)}.";
            }

            // 「顺便买邮票 放在一起就好」, behind 「去邮局寄东西」 on Wednesday: for that day
            if (verb == "task" && !SaysDay(one) && !SaysDay(words) && FtTogether.IsMatch(words) && CwCards(3) is [var beside, ..] && beside.Item.Day != DateOnly.FromDateTime(DateTime.MaxValue))
            {
                var day = beside.Item.Day.ToDateTime(TimeOnly.MinValue);
                FtCounted(day);
                return zh ? $"{one.TrimEnd('。')}，{DayText(day, false)}截止。" : $"{one.TrimEnd('.', ' ')}, due {day.ToString("d MMMM", CultureInfo.InvariantCulture)}.";
            }

            return null;
        }
    }

    /// <summary>"nah no date", "the paper one no rush one", 「那个不急」, behind a task that waits with a last day: the day goes, the card stays (12-28: the card was dropped, or put a week later).</summary>
    private Proposal? FtTaskOf(string text)
    {
        if (text.Length > 44 || !FtNoDate.IsMatch(text)) return null;
        var cards = _madeAll.Where(m => _turnNo - m.Turn <= 4).Select(m => m.Id).Distinct().Select(id => Gate.Get(id)).OfType<Proposal>()
            .Where(p => p.Status == Contracts.ProposalStatus.Pending && p.Changes is [{ Target: BuiltinTools.TargetTasksAdd } c] && Field(c.Payload, "due").Length > 0).ToList();
        if (cards.Count == 0) return null;
        var rest = FtNoDate.Replace(text, " ");
        string TitleOf(Proposal p) => Field(p.Changes[0].Payload, "title");
        var named = cards.Where(p => WordsOf(TitleOf(p), TitleOf(p).Any(SearchTerms.IsCjk)).Any(w => w.Length > 1 && rest.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
        return named is [var one] ? one : named.Count == 0 && FtNoDateOnly.IsMatch(rest) ? cards[^1] : null;
    }

    private ChatReply? FtNoLastDay(string text)
    {
        if (FtTaskOf(text) is not { } card) return null;
        var title = Field(card.Changes[0].Payload, "title");
        var changed = (JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(card.Changes[0].Payload) ?? []).Where(p => p.Key != "due").ToDictionary(p => p.Key, p => (object?)p.Value);
        var note = PromptLanguage.L($"去掉了截止：{text}", $"No deadline any more: {text}", $"Tiada tarikh akhir lagi: {text}");
        if (!((ApprovalGate)Gate).Revise(card.Id, [new Change(card.Changes[0].Target, JsonSerializer.Serialize(changed))], null, note).Ok) return null;
        return FrameReply(FrameMessages.T455(title));
    }
}

public static partial class FrameMessages
{
    /// <summary>What is due by the day of the next entry.</summary>
    public static string T461() => PromptLanguage.A("到那天为止要交的：", "Due by then:", "Perlu disiapkan sebelum itu:");

    /// <summary>「下雨就算了」: nothing changes now; what to press when it comes to that.</summary>
    public static string T462(string title, bool waits) => waits
        ? PromptLanguage.A($"好，现在什么都没改，「{Shown(title)}」还在待确认。到时候不去，就点「{InterfaceNames.IgnoreOne}」；已经确认过的，在日历页删掉它。", $"All right, nothing is changed now: \"{Shown(title)}\" is still waiting to be confirmed. If it comes to that, press \"{InterfaceNames.IgnoreOne}\", or delete it on the Calendar page once it is confirmed.", $"Baik, tiada apa-apa diubah sekarang: \"{Shown(title)}\" masih menunggu pengesahan. Jika perlu, tekan \"{InterfaceNames.IgnoreOne}\", atau padamkannya di halaman Kalendar selepas disahkan.")
        : PromptLanguage.A($"好，现在什么都没改，「{Shown(title)}」还在日历里。到时候不去，在日历页删掉它，或者跟我说改到哪天。", $"All right, nothing is changed now: \"{Shown(title)}\" stays in your calendar. If it comes to that, delete it on the Calendar page, or tell me which day it moves to.", $"Baik, tiada apa-apa diubah sekarang: \"{Shown(title)}\" kekal dalam kalendar. Jika perlu, padamkannya di halaman Kalendar, atau beritahu saya hari baharunya.");

    /// <summary>"it still shows": nothing was deleted, and where it is done.</summary>
    public static string T463(bool task) => task
        ? PromptLanguage.A($"还在，因为我没有删它。要去掉它：在「任务」页点它的「{InterfaceNames.DeleteTask}」，再点「{InterfaceNames.DeleteEntryConfirm}」。", $"It is still there because I did not delete it. To remove it, go to the Tasks page, press \"{InterfaceNames.DeleteTask}\" on it, then \"{InterfaceNames.DeleteEntryConfirm}\".", $"Ia masih ada kerana saya tidak memadamkannya. Untuk membuangnya, pergi ke halaman Tugas, tekan \"{InterfaceNames.DeleteTask}\" padanya, kemudian \"{InterfaceNames.DeleteEntryConfirm}\".")
        : PromptLanguage.A($"还在，因为我没有删它。要去掉它：在「日历」页点那条安排的「{InterfaceNames.DeleteEntry}」，再点「{InterfaceNames.DeleteEntryConfirm}」。", $"It is still there because I did not delete it. To remove it, go to the Calendar page, press \"{InterfaceNames.DeleteEntry}\" on the entry, then \"{InterfaceNames.DeleteEntryConfirm}\".", $"Ia masih ada kerana saya tidak memadamkannya. Untuk membuangnya, pergi ke halaman Kalendar, tekan \"{InterfaceNames.DeleteEntry}\" pada catatan itu, kemudian \"{InterfaceNames.DeleteEntryConfirm}\".");

    /// <summary>12-28: nothing is due by the day that was asked about, what is, and what comes behind it.</summary>
    public static string T458(string zh, string en) => PromptLanguage.A($"到{zh}为止没有要交的任务。", $"Nothing is due by {en}.", "Tiada tugas yang perlu disiapkan sebelum itu.");

    public static string T459(string zh, string en) => PromptLanguage.A($"到{zh}为止要做的：", $"Due by {en}:", "Perlu disiapkan sebelum itu:");

    public static string T460() => PromptLanguage.A("之后的：", "After that:", "Selepas itu:");

    /// <summary>12-28: "don't put anything on Saturday".</summary>
    public static string T456() => PromptLanguage.A($"你不点「{InterfaceNames.Confirm}」，什么都不会进日历。", $"Nothing goes into your calendar unless you press {InterfaceNames.Confirm}.", $"Tiada apa-apa masuk ke kalendar selagi anda tidak menekan {InterfaceNames.Confirm}.");

    /// <summary>12-28: "take the note off".</summary>
    public static string T457() => PromptLanguage.A("笔记要你自己去掉：左边「AI 笔记」里的「AI 写下的内容」，点「修改」，改完点「保存」。日历没有动。", "You take a note off yourself: \"AI notes\" on the left, under what the AI wrote, press Edit, then Save. Your calendar was not changed.",
        "Anda sendiri yang membuang nota: \"Nota AI\" di sebelah kiri, pada kandungan yang ditulis oleh AI, tekan Sunting, kemudian Simpan. Kalendar anda tidak diubah.");

    /// <summary>12-28: a waiting task whose last day was taken away.</summary>
    public static string T455(string title) => PromptLanguage.A($"「{Shown(title)}」不设截止了，还在待确认里。", $"\"{Shown(title)}\" has no deadline now; still waiting to be confirmed.", $"\"{Shown(title)}\" tiada tarikh akhir sekarang; masih menunggu pengesahan.");
}
