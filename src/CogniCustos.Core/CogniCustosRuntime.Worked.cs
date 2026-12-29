using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>12-26: small things a student asks for that are counted or worked out, and that a model gets wrong or leaves out: how long lies between two days, whether there are more quizzes or more assignments, what the total can still be, and which quiz the last one is.</summary>
public sealed partial class CogniCustosRuntime
{
    private const string WkKindEn = @"quiz(?:zes)?|tests?|exams?|assignments?|labs?|projects?|presentations?|reports?|tutorials?|essays?",
        WkKindZh = "小测验?|测验|考试|作业|报告|实验|项目|展示|演讲|论文";

    private static readonly Regex
        WkBetweenEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*how\s+(?:many\s+(?:days|nights)|long)\s+(?:is\s+it\s+|are\s+(?:there\s+)?|is\s+there\s+)?(?:between|from)\s+(?<a>[^,?\n]{3,26}?)\s+(?:and|to|till?|until)\s+(?<b>[^,?\n]{3,26}?)\W*$", Loose),
        WkBetweenZh = new(@"^(?:那么?|请问|从|[，,\s])*(?<a>[^，,。？?\n]{2,12}?)(?:到|至|和|跟)(?<b>[^，,。？?\n]{2,12}?)(?:之间)?(?:一共|总共|中间)?(?:相?隔了?|相?差|有|是)?(?:几|多少)(?:天|个?晚上?)\W*$", RegexOptions.CultureInvariant),
        WkMoreEn = new($@"\b(?:more\s+(?<a>{WkKindEn})\s+(?:or|than)\s+(?:more\s+)?(?<b>{WkKindEn})|(?:which|what)\s+(?:is|are|has)\s+(?:there\s+)?more(?:\s+of)?\W+(?:the\s+)?(?<a>{WkKindEn})\s+or\s+(?:the\s+)?(?<b>{WkKindEn}))\b(?!\s+worth)", Loose),
        WkMoreZh = new($@"(?<a>{WkKindZh})(?:的?(?:次数|数量|个数))?(?:多还是|和|跟|与)(?<b>{WkKindZh})(?:的?(?:次数|数量|个数))?(?:多|哪个(?:次数)?多|哪种多|谁多)\W*$", RegexOptions.CultureInvariant),
        WkAfterPartEn = new($@"^\W*(?:(?:so|and|wait|oh|ok(?:ay)?)[,\s]+)*(?:is|was|does)\s+(?:that|it|this)\s+(?:come\s+|be\s+)?(?<o>before\s+or\s+after(?<both>)|before|after)\s+(?:the\s+|my\s+)?(?<k>(?:mid-?\s?terms?|finals?|{WkKindEn})(?:\s+(?:test|exam|\d))?)\W*$", Loose),
        WkAfterPartZh = new($@"^(?:那么?|所以|[，,\s])*(?:它|这个?|那个?)?(?:是)?在?(?<k>期中|期末|{WkKindZh}[一二三四五\d]?)(?:考试)?(?:的)?(?<o>之前还是之后(?<both>)|前还是后(?<both>)|之前|之后|以前|以后|前面|后面)(?:吗|么|吧|对吧|对吗)?\W*$", RegexOptions.CultureInvariant),
        WkNthEn = new($@"\b(?:the\s+|my\s+|our\s+)?(?<o>last|final|very\s+last|first)\s+(?<k>quiz|test|assignment|lab|project|presentation|essay)\b", Loose),
        WkNthZh = new($@"(?<o>最后|第一|头)(?:那|这)?(?:一)?(?:次|个|场|份)的?(?<k>{WkKindZh})", RegexOptions.CultureInvariant),
        WkFirstOfEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|btw)[,\s]+)*(?:which|what)(?:\s+one)?\s+(?:is|comes|do\s+i\s+have|happens|will\s+be)\s+(?:first|earlier|sooner)[,:\s]+(?:the\s+|my\s+)?(?<a>[^,?!]{3,30}?)\s*,?\s+or\s+(?:the\s+|my\s+)?(?<b>[^,?!]{3,30}?)\W*$", Loose),
        WkFirstOfZh = new(@"^(?:那|所以|，|,|\s)*(?<a>[^，,。？?]{2,12}?)(?:和|跟|与|还是|、)(?<b>[^，,。？?]{2,12}?)(?:，|,|\s)*(?:哪个|谁|哪一个)(?:先|在前|更早|早)(?:来|到|考|交|开始)?(?:一些|一点)?[呢啊？?\s]*$", RegexOptions.CultureInvariant),
        WkTotalEn = new(@"\b(?:total|overall|altogether|in\s+all|final\s+(?:grade|mark|result|score))\b|\bat\s+most\b|\bmost\b.{0,20}\b(?:get|reach)\b", Loose),
        WkTotalZh = new(@"总分|总评|总成绩|总共|最多|一共能|加起来", RegexOptions.CultureInvariant);

    private static readonly Regex
        WkTickEn = new(@"^\W*(?:(?:is\s+there|got|have\s+i\s+got)\s+)?(?:anything|something|what)\s+(?:(?:that\s+)?i\s+can|can\s+i|could\s+i|to|for\s+me\s+to)\s+(?:tick|check|cross)\s+off\b[^.?!]{0,16}\W*$", Loose),
        WkTickZh = new(@"^(?:那么?|[，,\s])*(?:还)?(?:有没有|有)?(?:什么|啥|哪些|哪个)(?:事情?|任务)?(?:是)?(?:我)?(?:可以|能)(?:打(?:个)?勾|勾掉?|划掉|标(?:成|为)完成)(?:的|了)?(?:吗|么|呢)?\W*$", RegexOptions.CultureInvariant),
        WkOneEn = new(@"^\W*(?:(?:oh|ok(?:ay)?|yes|yeah|then|just)[,\s]+)*(?:the\s+|my\s+)?(?<x>[a-z0-9][^,.?!\n]{2,30}?)(?:\s+(?:one|thing|task))?(?:\s+(?:please|pls))?\W*$", Loose),
        WkOneZh = new(@"^(?:那|就|嗯|好|[，,\s])*(?<x>[^，,。？?！!\n]{1,12}?)(?:那个|那条|那项|的那个|这个)?(?:吧)?\W*$", RegexOptions.CultureInvariant),
        // "leave dinner where it is", 「晚饭还是原来的时间」, right after it was moved
        WkLeaveItEn = new(@"^\W*(?:(?:actually|no|nah|hm+|oh|wait|ok(?:ay)?|but|and)[,\s]+)*(?:just\s+)?(?:leave|keep)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,30}?)\s+(?:where|when|as|how|the\s+way|at\s+the\s+(?:old|same|original)\s+time|on\s+the\s+(?:old|same|original)\s+day)(?:\s+(?:it|they)\s+(?:is|was|are|were))?(?:\s+(?:actually|then|please|pls|for\s+now))*\W*$", Loose),
        WkLeaveItZh = new(@"^(?:算了|那|不过|但是?|[，,\s])*(?<x>[^，,。？?！!\n]{1,12}?)(?:还是|就|先)?(?:按|用|保持|维持)?(?:原来的?|原先的?|之前的?|老)(?:时间|日子|样子|安排|那天|地方)?(?:吧|好了|就行|不变|不动)*\W*$|^(?:算了|那|不过|但是?|[，,\s])*(?<x>[^，,。？?！!\n]{1,12}?)(?:还是|就|先)?(?:别动|不动|不改|别改|不变)(?:了|吧|它)*\W*$", RegexOptions.CultureInvariant),
        // "the dentist wants to know if monday 4pm works", "Would the dentist on monday at 4 pm clash with anything?"
        WkIfWorksEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|btw|hey)[,\s]+)*(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,30}?)\s+(?:(?:is\s+)?(?:wants?|wanted|asked|asks|asking|wondering|would\s+like)(?:\s+(?:to\s+know|me))?)\s+(?:if|whether)\s+(?<w>[^,.?!\n]{3,40}?)\s+(?:works?|(?:is|would\s+be)\s+(?:ok(?:ay)?|fine|good|free|alright)|suits?)(?:\s+(?:for\s+)?(?:me|us))?\W*$", Loose),
        WkWouldClashEn = new(@"^\W*(?:would|will|does|do|if)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,30}?)\s+(?<w>(?:on\s+|at\s+)?(?:next\s+|this\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day\b[^,.?!\n]{0,24}?|(?:on|at)\s+[^,.?!\n]{2,30}?)\s+(?:clash|conflict|overlap)\s+with\s+(?:anything|something)\b[^.?!]{0,12}\W*$", Loose),
        WkIfWorksZh = new(@"^(?:那|对了|[，,\s])*(?<x>[^，,。？?！!\n]{2,12}?)(?:那边|那里)?(?:在)?(?:问|想问|想知道)(?:我|一下)?(?:说)?[，,\s]*(?<w>[^，,。？?！!\n]{3,16}?)(?:行不行|行吗|可不可以|可以吗|有没有空|有空吗|方便吗|方不方便|成不成)\W*$", RegexOptions.CultureInvariant),
        // "does it clash with anything after", 「跟后面的有冲突没」
        WkClashEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then)[,\s]+)*(?:does|will|would|is)\s+(?:the\s+|my\s+)?(?<x>[^,.?!\n]{2,40}?)\s+(?:clash(?:ing|es)?|conflict(?:ing|s)?|overlap(?:ping|s)?)(?:\s+with\s+(?:anything|something|any\s+other|other|the\s+next|the\s+rest|whats?)\b[^.?!]{0,24})?\W*$|^\W*(?:(?:so|and)[,\s]+)*any\s+(?:clash(?:es)?|conflicts?|overlaps?)(?:\s+(?:then|there|with\s+(?:that|it|anything|what\W?s\s+after)))?\W*$", Loose),
        WkClashZh = new(@"^(?:那么?|改完|[，,\s])*(?<x>[^，,。？?！!\n]{0,14}?)(?:会不会|是不是|会|有没有)?(?:和|跟|与)(?:后面|前面|别|其他|其它|那天|当天|后边|别人)的?(?:事情?|安排|日程|东西|课|会)?(?:有|会)?(?:撞|冲突|重叠?|冲)(?:到|上|了|着)?(?:吗|没有?|么|不|没)?\W*$", RegexOptions.CultureInvariant),
        WkOpenEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?)[,\s]+)*(?:what|which\s+(?:ones?|tasks?))\s+(?:(?:haven['’]?t|havent|have)\s+i\s+(?:not\s+)?(?:done|finished|completed|ticked\s+off)(?:\s+yet)?|(?:is|are|['’]s)\s+(?:still\s+)?not\s+done(?:\s+yet)?|(?:do\s+)?i\s+still\s+(?:have|need)\s+to\s+do)(?:\s+(?:today|yet|tonight|this\s+week|for\s+today))*\W*$", Loose),
        WkOpenZh = new(@"^(?:那么?|所以|我|[，,\s])*(?:今天|今晚|这周|现在)?(?:我)?(?:都)?(?:还)?(?:有|剩|剩下)(?:些)?(?:什么|啥|哪些|多少)(?:事情?|任务|活)?(?:是)?(?:我)?(?:还)?没(?:有)?(?:干|做|弄|完成|搞|搞定|弄完|交)(?:完|好)?(?:的)?(?:呢|呀|啊)?\W*$", RegexOptions.CultureInvariant),
        WkStillDueEn = new(@"^\W*(?:(?:so|and|wait|but)[,\s]+)*(?:the\s+)?(?:deadline|due\s+date)(?:\s+is|['’]?s)\s+(?:still\s+)?(?:on\s+)?(?<d>[^,.?!\n]{3,20}?)\s*,?\s*(?:right|correct|yes|yeah|no|isn['’]?t\s+it)?\W*$|^\W*(?:(?:so|and|wait|but)[,\s]+)*(?:it['’]?s|its|it\s+is|is\s+it)\s+still\s+due\s+(?:on\s+)?(?<d>[^,.?!\n]{3,20}?)\s*,?\s*(?:right|correct|yes|yeah|no|isn['’]?t\s+it)?\W*$", Loose),
        WkStillDueZh = new(@"^(?:那么?|所以|不过|等等|[，,\s])*(?:截止|交的?|截止日期|截止时间|死线|ddl)(?:日期|时间|日)?(?:还是|仍然是|没变是|是|在)(?<d>[^，,。？?！!\n]{2,10}?)(?:对吧|对吗|对不对|是吧|吗|吧)\W*$", Loose),
        // "gonna nap, wake me at 8", 「晚上想睡一会儿，八点叫醒我」
        WkNapEn = new(@"^\W*[^.?!\n]{0,40}\b(?:nap|sleep|lie\s+down|rest|bed)\b[^.?!\n]{0,24}[,;]\s*(?:so\s+|and\s+|can\s+you\s+|please\s+|pls\s+)*(?:wake|get)\s+me\s+(?:up\s+)?(?:at|by)\s+(?<h>\d{1,2}(?:[:.]\d{2})?)(?:\s*(?<p>am|pm))?\W*$", Loose),
        WkNapZh = new(@"^[^，,。？?！!\n]{0,14}(?:睡|躺|眯|歇|休息)[^，,。？?！!\n]{0,8}[，,\s]+(?:你)?(?:到时候|到)?(?<p>早上|上午|中午|下午|傍晚|晚上)?(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})点(?<m>半|\d{1,2}分?|一刻|三刻)?(?:叫|喊)(?:醒)?我(?:起床|起来)?(?:一下)?\W*$", RegexOptions.CultureInvariant),
        WkUntickEn = new(@"\b(?:ticked|checked|marked|crossed)\b[^.?!]{0,40}\b(?:by\s+(?:mistake|accident)|accident(?:al)?ly|wrong\s+(?:one|task))\b|\b(?:by\s+(?:mistake|accident)|accidentally)\b[^.?!]{0,30}\b(?:ticked|marked|checked)\b[^.?!]{0,24}\b(?:done|off|it|task)\b|\bun-?(?:tick|check|mark)\b[^.?!]{0,30}\b(?:task|it|one)\b", Loose),
        WkUntickZh = new(@"(?:点错|按错|弄错|误点|手滑|不小心)[^。？?！!\n]{0,14}(?:勾掉|勾了|标成完成|标为完成|打勾|完成)|(?:勾|标|点)错(?:了)?(?:一?个)?(?:任务)?|(?:任务)[^，,。？?！!\n]{0,8}(?:勾错|标错|点错)", RegexOptions.CultureInvariant),
        WkOtherAppsEn = new(@"\b(?:read|see|check|access|look\s+(?:at|in|into)|sync|connect|link|open|scan|monitor)\w*\b[^.?!]{0,30}\b(?:whats\s?app|wechat|telegram|instagram|facebook|messenger|sms|text\s+messages?|discord|slack|signal|line\s+chats?|google\s+(?:calendar|drive|photos)|icloud|outlook\s+calendar)\b", Loose),
        WkOtherAppsZh = new(@"(?:读|看|查|访问|连|连接|同步|接入|导入|打开|扫描)[^，,。？?！!\n]{0,10}(?:微信|短信|QQ|钉钉|飞书|朋友圈|WhatsApp|Telegram|谷歌日历|苹果日历|Google\s*日历|聊天记录)", Loose),
        WkQuizzesLeftEn = new($@"^\W*(?:(?:so|and|ok(?:ay)?)[,\s]+)*how\s+many\s+(?<k>{WkKindEn})\s+(?:(?:are|do\s+(?:i|we)\s+(?:still\s+)?have|have\s+(?:i|we)\s+got)\s+)?(?:there\s+)?(?:still\s+)?(?:left|remaining|to\s+go|to\s+come|coming(?:\s+up)?)\b[^.?!]{{0,16}}\W*$", Loose),
        WkQuizzesLeftZh = new($@"^(?:那么?|这门课|[，,\s])*(?:还|后面还)(?:剩|有|剩下)?(?:几|多少)(?:次|个|场|份)(?<k>{WkKindZh})(?:没考|没交|要考|要交)?(?:呢|啊|了)?\W*$|^(?:那么?|[，,\s])*(?<k>{WkKindZh})(?:还|后面还)(?:剩|有|剩下)?(?:几|多少)(?:次|个|场|份)(?:没考|没交)?(?:呢|啊|了)?\W*$", RegexOptions.CultureInvariant),
        WkLeaveEn = new(@"\b(?:when|what\s+time|how\s+early)\s+(?:do|should|must|shall|will|would|have)\s+(?:i|we)\s+(?:have\s+to\s+|need\s+to\s+|got\s+to\s+)?(?:leave|set\s+off|head\s+out|get\s+going|start\s+walking|go\s+out|go(?=\W*$|\s+(?:to\s+be|then|if)))\b", Loose),
        WkLeaveZh = new(@"(?:几点|什么时候|啥时候|多早|什么时间)(?:就|该|要|得|应该|必须|最晚)*(?:出门|出发|动身|起床(?=.{0,4}(?:赶|来得及|才|路上|[，,？?]))|走(?=[吧呢好合？?。\s]|$))", RegexOptions.CultureInvariant),
        WkEarlyThere = new(@"(?:早到|提前到|早点到)\s*(?<n>[\d一二两三四五六七八九十半]+\s*个?\s*(?:分钟|小时|刻钟))|(?:早|提前)(?<n>[\d一二两三四五六七八九十半]+\s*个?\s*(?:分钟|小时|刻钟))到|\b(?<n>(?:\d{1,3}|half\s+an|an|ten|five|fifteen|twenty|thirty)\s*(?:min(?:ute)?s?|hours?))\s+(?:early|earlier|before)\b", Loose);

    // the open tasks were just asked for with "anything i can tick off?"
    private int _tickAsked = -9;

    /// <summary>
    /// The same thing in the words the program reads: "anything I can tick off?", "leave dinner where it is", "the dentist wants to know if monday 4pm works", 「跟后面的有冲突没」, 「今天还有啥没干」, 「截止还是30号对吧」.
    /// Each of them was answered about something else in talks nobody had seen before (12-26).
    /// </summary>
    private async Task<string?> WorkedWordsAsync(string message, bool english, CancellationToken ct)
    {
        // "before the group meeting on the 30th i have to finish the speech, remind me to write it on the 29th": the reason in front holds a day of its own
        if (english && message.Length is > 40 and < 200 && !message.Contains('\n') && PrBeforeFirstEn.Match(message.Trim().TrimEnd('.', '!')) is { Success: true } before1) return char.ToUpperInvariant(before1.Groups["b"].Value[0]) + before1.Groups["b"].Value[1..] + ", " + before1.Groups["c"].Value;
        if (message.Length > 100 || message.Contains('\n') || WorkNow.WantsText(message)) return null;
        var text = message.Trim();
        if (LeadAgain(text) is { } reminder) return reminder;
        // 「上午」, "no, in the morning", behind a card whose half of the day was a guess (T408)
        if (_halfGuess is { } guess && _turnNo - guess.Turn <= 2 && Gate.Get(guess.Id) is { Status: Contracts.ProposalStatus.Pending } && (english ? WkHalfAloneEn : WkHalfAloneZh).Match(text) is { Success: true } half1)
        {
            var late = half1.Groups["l"].Success;
            var (from1, until1) = (TimeOnly.ParseExact(guess.Start, "HH:mm", CultureInfo.InvariantCulture), guess.End is { Length: 5 } e1 ? TimeOnly.ParseExact(e1, "HH:mm", CultureInfo.InvariantCulture) : (TimeOnly?)null);
            if (late != from1.Hour >= 12)
            {
                (from1, until1) = (from1.AddHours(12), until1?.AddHours(12));
                string At(TimeOnly t) => english ? t.ToString("h:mm tt", CultureInfo.InvariantCulture).ToLowerInvariant() : $"{(t.Hour < 12 ? "上午" : t.Hour < 18 ? "下午" : "晚上")}{(t.Hour + 11) % 12 + 1}点{(t.Minute == 0 ? string.Empty : t.Minute + "分")}";
                var span = until1 is { } u1 ? english ? $"{At(from1)} to {At(u1)}" : $"{At(from1)}到{At(u1)}" : At(from1);
                return english ? "make it " + span : "改成" + span;
            }
        }

        // "the library", 「图书馆」, right behind a card without a place: where it is
        if (text.Length <= 40 && text.TrimEnd('吧', '。', '.', '!', '！') is var where1 && PlaceInName.IsPlace(where1) && !WkAlsoDone.IsMatch(where1) && !AsksByForm(text) && !SaysWhen(text) && LastPut() is { Kind: "block" } put1 && !put1.Title.Contains(where1, StringComparison.OrdinalIgnoreCase)
            && Gate.Get(put1.ProposalId) is { Status: Contracts.ProposalStatus.Pending } putCard && Field(putCard.Payload, "place") is not { Length: > 0 })
            return english ? $"{(Regex.IsMatch(where1, @"^(?:at|in|on)\s", Loose) ? string.Empty : "at ")}{where1}" : where1.StartsWith('在') ? where1 : "在" + where1;
        // 「晚上七点一起吃饭」, "movie at 8pm", right behind a card of Saturday: that day
        if (!CanUnderstand && text.Length <= 60 && _lastMade is ([{ Kind: "block" } made1], var madeAt) && _turnNo - madeAt <= 1 && made1.Day >= DateOnly.FromDateTime(FrameClock().Date) && (SaysWhen(text) || BareHourIn(text) is not null) && !SaysDay(text) && !AsksByForm(text) && !text.EndsWith('?') && !text.EndsWith('？') && !ChangeAsked.IsMatch(text) && !Corrects.IsMatch(text)
            && Gate.Get(made1.ProposalId) is { Status: Contracts.ProposalStatus.Pending, Target: PlannerTools.TargetScheduleAdd } && !WkLeansOnIt.IsMatch(text) && !WkNoNewThing.IsMatch(text) && !PrWatchTillZh.IsMatch(text) && NameFromSentence(text) is { Length: > 1 } newName1 && newName1[^1] is not ('到' or '至') && !SaidWhole(newName1, made1.Title) && !SaidWhole(made1.Title, newName1) && !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => SaidWhole(text, n)))
            return english ? $"add {text.TrimEnd('.', '!')} on {DayText(made1.Day.ToDateTime(TimeOnly.MinValue), true)}" : $"{DayText(made1.Day.ToDateTime(TimeOnly.MinValue), false)}{text}";

        // 「别挪了，保持原样」, "keep it on wednesday after all", "on second thought wednesday was fine", right behind that change
        // (「小测也说推迟一周，那案例还是照原来的交」 is about two other things: the change of the training was taken back, 12-27)
        if (_lastAtOnce is { } moved1 && _turnNo - moved1.Turn <= 1 && MeantStayAsItWas.IsMatch(text) && ShiftSaid(text) is null
            && !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => !n.Equals(BareName(moved1.Title), StringComparison.OrdinalIgnoreCase) && SharedWith(text, n, !english).Length > (english ? 3 : 1) && SharedWith(text, BareName(moved1.Title), !english).Length <= (english ? 3 : 1)) && (_rawSaid is not { Length: > 0 } raw1 || MeantStayAsItWas.IsMatch(raw1)) && !AsksByForm(text) && !HourSaid.IsMatch(text)
            && (!SaysDay(text) || ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(text, FrameClock().Date), FrameClock().Date), FrameClock().Date).Any(d => OnThatDay(moved1.Was, d.Date)))) return english ? "undo that" : "撤销";
        // "sorry i meant half an hour", behind "push the group meeting back an hour": from where it stood before
        if (_lastAtOnce is { } shifted1 && _turnNo - shifted1.Turn <= 1 && (english ? WkMeantLongEn : WkMeantLongZh).Match(text) is { Success: true } meantLong && MinutesSaid(meantLong.Groups["l"].Value) is { } right1 && _lastOrder is { } lastOrder1 && ShiftSaid(lastOrder1) is not null
            && FxHours.Match(shifted1.Was) is { Success: true } wasAt && FxClock(wasAt.Groups["a"]) is { } wasFrom && FxHours.Match(shifted1.Now) is { Success: true } nowAt && FxClock(nowAt.Groups["a"]) is { } nowFrom && wasFrom != nowFrom)
        {
            var from2 = nowFrom > wasFrom ? wasFrom.Add(right1) : wasFrom.Add(-right1);
            return english ? $"Move {shifted1.Title} to {from2:HH:mm}." : $"把{shifted1.Title}改到{from2:HH:mm}";
        }

        // "Put insurance call for 3 to 4pm next Friday", with "Call the insurance" among the tasks: time for it, and no new last day (12-27)
        if (english && WkPutHours.Match(text) is { Success: true } hours9 && IntentFrame.AllTimes(RelativeDates.SpelledOut("at " + Regex.Replace(hours9.Groups["w"].Value, @"^(?:for|in|at|from|on)\s+", string.Empty, Loose), FrameClock().Date)) is [{ EndAssumed: false, End.Length: > 0 }]
            && (await KindOneAsync(hours9.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) ?? LooselyCalled(hours9.Groups["x"].Value.Trim(), await NamesThereAsync(ct).ConfigureAwait(false))) is { } taskOf9 && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => a.Task && a.Title.Equals(taskOf9, StringComparison.OrdinalIgnoreCase))) return $"add {hours9.Groups["x"].Value.Trim()} {Regex.Replace(hours9.Groups["w"].Value.Trim(), @"^(?:for|in|at)\s+", string.Empty, Loose)}";
        // "lets say sunday 4 to 6 for the lab report": time kept for it
        if (english && WkSayTimeFor.Match(text) is { Success: true } kept9 && SaysDay("on " + kept9.Groups["w"].Value)) return $"put {kept9.Groups["w"].Value.Trim()} for {kept9.Groups["x"].Value.Trim()}";
        // "move the dentist at 10 to 11": it stands at ten, and eleven is the new hour
        if (english && WkFromHour.Match(text) is { Success: true } stood1 && int.TryParse(stood1.Groups["a"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var stoodAt1) && await OneThingAsync(stood1.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } fromOne
            && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => !a.Task && PlannerTools.SplitPlace(a.Title).Title.Trim().Equals(PlannerTools.SplitPlace(fromOne).Title.Trim(), StringComparison.OrdinalIgnoreCase) && FxHours.Match(a.Line) is { Success: true } h1 && FxClock(h1.Groups["a"]) is { } begins1 && begins1.Hour % 12 == stoodAt1 % 12))
            return $"{stood1.Groups["v"].Value} {stood1.Groups["x"].Value.Trim()} to {stood1.Groups["b"].Value.Trim()}";
        if (await PlainFormAsync(text, english, ct).ConfigureAwait(false) is { } inPlain) return inPlain;
        if ((english ? WkTickEn : WkTickZh).IsMatch(text))
        {
            _tickAsked = _turnNo;
            return english ? "What is still to do?" : "还有什么没做？";
        }

        if (_turnNo - _tickAsked is >= 1 and <= 2 && text.Length <= 40 && !AsksByForm(text) && (english ? WkOneEn : WkOneZh).Match(text) is { Success: true } one && await OneThingAsync(one.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } done)
            return english ? $"Mark {done} as done." : $"{done}做完了。";
        if (text.Length <= 60 && (english ? WkLeaveItEn : WkLeaveItZh).Match(text) is { Success: true } leave && leave.Groups["x"].Value.Trim() is { Length: > 0 } left)
        {
            var pronoun = Regex.IsMatch(left, @"^(?:it|that|this|them|things?|everything)$|^(?:它|这个|那个)$", Loose);
            var its = pronoun ? null : await OneThingAsync(left, ct).ConfigureAwait(false);
            if (LastChanged() is { } changed && (pronoun || its is not null && its.Equals(changed, StringComparison.OrdinalIgnoreCase)))
            {
                if (!pronoun) _backNamed = _turnNo;
                return english ? "put it back" : "改回去";
            }
        }

        var works = (english ? WkIfWorksEn : WkIfWorksZh).Match(text) is { Success: true } asks ? asks : english ? WkWouldClashEn.Match(text) : Match.Empty;
        if (works.Success && (SaysDay(works.Groups["w"].Value) || HourSaid.IsMatch(works.Groups["w"].Value)) && await OneThingAsync(works.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } who)
            return english ? $"is {WkDayHour.Replace(Regex.Replace(works.Groups["w"].Value.Trim(), @"^(?:on|at)\s+", string.Empty, Loose), "${d} at ")} fine for the {who}?" : $"{who}{works.Groups["w"].Value.Trim()}行吗";
        if ((english ? WkClashEn : WkClashZh).Match(text) is { Success: true } clash)
        {
            var of = clash.Groups["x"].Value.Trim();
            var name = of.Length == 0 || Regex.IsMatch(of, @"^(?:it|that|this|that\s+one|the\s+new\s+(?:time|one))$|^(?:它|这个|那个|这样|新的?时间|改完|推完)$", Loose) ? (await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } focus ? focus.Name : null) : await OneThingAsync(of, ct).ConfigureAwait(false);
            if (name is not null) return english ? $"Does {name} clash with anything?" : $"{name}跟别的事撞吗？";
        }

        if (english && WkNextEn.IsMatch(text)) return "what do i have next";
        // "i have an exam in 2 weeks, help", 「两周后考试，救救我」: the exam that is there, and a plan for it
        if ((english ? WkHelpEn : WkHelpZh).Match(text) is { Success: true } help && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && WkExamName.IsMatch(a.Title)).Select(a => (Title: PlannerTools.SplitPlace(a.Title).Title.Trim(), a.Day)).Distinct().ToList() is { Count: > 0 } exams)
        {
            var now = FrameClock().Date;
            var on = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(help.Groups["w"].Value, now), now), now).Select(d => d.Date.Date).Distinct().ToList();
            var those = exams.Count == 1 && on.Count == 0 ? exams : exams.Where(e => on.Any(d => Math.Abs((d - e.Day.Date).TotalDays) <= 3)).ToList();
            if (those is [var exam]) return english ? $"Make a study plan for {exam.Title}." : $"给{exam.Title}排个学习计划";
        }

        if (!english && !text.Contains('月') && WkBareDay.Match(text) is { Success: true } bareDay && int.TryParse(bareDay.Groups["d"].Value, out var dayNo) && dayNo is >= 1 and <= 31 && dayNo < FrameClock().Day
            && await FocusAsync(2, ct).ConfigureAwait(false) is { } fromThere && fromThere.Day.Date > FrameClock().Date && fromThere.Day.Month != FrameClock().Month && dayNo >= fromThere.Day.Day && dayNo <= DateTime.DaysInMonth(fromThere.Day.Year, fromThere.Day.Month))
            return text.Insert(bareDay.Index, $"{fromThere.Day.Month}月");
        if ((english ? WkWhomEn : WkWhomZh).IsMatch(text) && _planTalk is { } ofCourse && _turnNo - ofCourse.Turn <= 2 && Knowledge.Documents().Where(d => ofCourse.Documents.Contains(d.Id)).ToList() is [var its0])
            return CodeOf(its0.Name) is { Length: > 0 } code0 ? english ? $"Who teaches {code0}?" : $"{code0} 是谁教的？" : english ? "Who teaches the course?" : "这门课是谁教的？";
        // 「不是还有小测吗」, "isnt there a quiz", right behind what is on in a week of the plan
        if ((english ? WkInItTooEn : WkInItTooZh).Match(text) is { Success: true } tooIn && _planTalk is { Asked.Week: { } inWeek } planned && _turnNo - planned.Turn <= 1) return english ? $"Is there a {tooIn.Groups["k"].Value.Trim()} in week {inWeek}?" : $"{tooIn.Groups["k"].Value.Trim()}在第{inWeek}周吗？";
        var names1 = await NamesThereAsync(ct).ConfigureAwait(false);
        if (CurrentFrame is { IsTask: false, StagedIds.Count: > 0, Waiting: "none" } lone && PendingStaged(lone) is [var card1])
        {
            // 「把妈妈来看我改到一点」, "move shopping to 1", with that card waiting: the hour alone, as after 「改到」, takes its half from the card
            var its1 = BareName(card1.Title);
            if ((english ? WkHourOfEn : WkHourOfZh).Match(text) is { Success: true } hourOf && NamedIn(hourOf.Groups["x"].Value, its1, strict: false) > 0 && !names1.Any(n => !BareName(n).Equals(its1, StringComparison.OrdinalIgnoreCase) && NamedIn(hourOf.Groups["x"].Value, n, strict: false) > 0))
                return english ? $"make it {hourOf.Groups["h"].Value.Trim()}" : $"改到{hourOf.Groups["h"].Value.Trim()}";
            // "he cant do 11, 1 instead"
            if (english && WkInsteadEn.Match(text) is { Success: true } other1) return $"make it {other1.Groups["h"].Value.Trim()}";
        }

        // "I need to know when the passport photo is"
        if (english && text.Length > 14 && WkWantsToKnow.IsMatch(text) && WkTurned(text) is var turned9 && turned9 != text) return turned9 + "?";
        // "what's left if both go wrong?", right behind two parts of a course with their shares (12-27)
        if ((english ? WkBothWrongEn : WkBothWrongZh).IsMatch(text) && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 2 && WkPartLine.Matches(_talkSoFar[^1].Answer).Select(m => m.Groups["n"].Value.Trim()).Distinct().ToList() is [var part1, var part2])
            return english ? $"if {part1} and {part2} both flop how much do i lose at most" : $"{part1}和{part2}要是都考砸了还剩多少分能拿";
        // "again tomorrow same way", "same again on friday", 「后天也来一次」, right behind something that was put down: the same thing on that day (12-27)
        if ((english ? WkAgainEn : WkAgainZh).Match(text) is { Success: true } oneMore9 && CurrentFrame is not { Waiting: not "none" } && _lastMade is { } made9 && _turnNo - made9.Turn <= 2 && LastPut() is { Start: { } starts9 } put9 && put9.Kind != "task" && SaysDay(oneMore9.Groups["d"].Value))
        {
            var (from9, to9) = (Plainly(starts9, english), Plainly(put9.End ?? starts9.AddHours(1), english));
            var name9 = PlannerTools.SplitPlace(put9.Title).Title;
            return english ? $"add {name9} {(Regex.IsMatch(oneMore9.Groups["d"].Value.Trim(), @"^(?:tomorrow|tmrw?|today|next|this)\b", Loose) ? string.Empty : "on ")}{oneMore9.Groups["d"].Value.Trim()} from {from9} to {to9}" : $"加{name9}，{oneMore9.Groups["d"].Value}{from9}到{to9}";
        }

        // 「终于约到给银行打电话了，下星期四下午一点三刻」, 「订到餐厅了，周六晚上七点」: something new
        if (!english && WkGotItZh.Match(text) is { Success: true } gotIt && SaysWhen(gotIt.Groups["w"].Value) && !SaysWhen(gotIt.Groups["x"].Value) && await KindOneAsync(gotIt.Groups["x"].Value, ct).ConfigureAwait(false) is null)
            return $"加{gotIt.Groups["x"].Value.Trim()}，{gotIt.Groups["w"].Value.Trim()}";
        // "Block 6 tonight on that", right behind a task: time to work on it
        if (english && WkBlockOnIt.Match(text) is { Success: true } blockIt && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true } workOn) return $"add work on {workOn.Name} {blockIt.Groups["w"].Value.Trim()}";
        // "my shift ends at 6 on monday, whats after": what is on then
        if ((english ? WkEndsEn : WkEndsZh).Match(text) is { Success: true } ends && SaysDay((english ? "on " : string.Empty) + ends.Groups["d"].Value))
        {
            var hour = ends.Groups["h"].Value.Trim();
            var unclear = Regex.IsMatch(hour, english ? @"^\d{1,2}(?:[:.]\d{2})?$" : @"^(?:\d{1,2}|[一二两三四五六七八九十]{1,2})点", Loose) && (Regex.Match(hour, @"^\d{1,2}") is { Success: true } n0 ? int.Parse(n0.Value, CultureInfo.InvariantCulture) : SpokenTimes.NumberIn(hour.Split('点')[0]) ?? 0) is >= 1 and <= 8;
            return english ? $"What is on {ends.Groups["d"].Value.Trim()} after {hour}{(unclear ? " pm" : string.Empty)}?" : $"{ends.Groups["d"].Value.Trim()}{(unclear ? "下午" : string.Empty)}{hour}以后有什么安排？";
        }

        // "i need like 3 hours to write my essay before friday, where can it go": when there is room, and the wish is kept
        if ((english ? WkRoomEn : WkRoomZh).Match(text) is { Success: true } room && room.Groups["x"].Value.Trim() is { Length: > 1 } work && !SaysDay(work))
        {
            _wished = (english ? work : WithoutGe(work), _turnNo);
            var until = room.Groups["d"].Value.Trim();
            var from = FrameClock().Date;
            if (until.Length > 0 && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(PlainTimes((english ? "before " : string.Empty) + until + (english ? string.Empty : "之前"), FrameClock()), from), from), from) is [var last] && last.Date.Date > from)
                return english ? $"when am I free from {DayText(from, true)} to {DayText(last.Date.AddDays(-1), true)}?" : $"{DayText(from, false)}到{DayText(last.Date.AddDays(-1), false)}什么时候有空";
            if (until.Length == 0) return english ? $"when am I free from {DayText(from, true)} to {DayText(from.AddDays(6), true)}?" : $"{DayText(from, false)}到{DayText(from.AddDays(6), false)}什么时候有空";
        }

        // 「帮我在小组会里写上带电脑」, "write in the group meeting that i have to bring my laptop": a note to it
        if ((english ? WkNoteEn : WkNoteZh).Match(text) is { Success: true } note && await OneThingAsync(note.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } noted && note.Groups["n"].Value.Trim() is { Length: > 1 } what0 && !SaysWhen0(what0))
            return english ? $"Add a note to {noted}: {what0}" : $"{noted}的备注写：{(text.Contains("备注", StringComparison.Ordinal) ? Regex.Replace(what0, "^(?:写上?|记上?|加上?)?\\s*[：:，,]?\\s*", string.Empty) : what0)}";
        // 「九点还要跟组里开会」, "and at 9 i have a call with the group", right behind a card or an entry of that day
        if ((english ? WkAlsoThenEn : WkAlsoThenZh).Match(text) is { Success: true } alsoThen && !SaysDay(text) && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false, Start: { } itsStart } beside && (LastPut() is not null || _lastAtOnce is { } at0 && _turnNo - at0.Turn <= 1)
            && HourOf(alsoThen.Groups["h"].Value, itsStart) is { } later)
            return english ? $"Add {alsoThen.Groups["x"].Value.Trim()} on {DayText(beside.Day, true)} at {later:HH:mm}" : $"加一个{WithoutGe(alsoThen.Groups["x"].Value.Trim())}，{DayText(beside.Day, false)}{later:HH:mm}";
        if (english && CaSkipPass.Match(text) is { Success: true } skipped && Regex.IsMatch(text, @"\b(?:pass|fail|flunk)\b", Loose) && PlanTable.KindIn(skipped.Groups["x"].Value) is not null) return $"Can I still pass without the {skipped.Groups["x"].Value.Trim()}?";
        // 「那天空出来了吧」, "so thats a free day now?"
        if ((english ? WkFreeNowEn : WkFreeNowZh).IsMatch(text) && _talkSoFar.Count > 0) 
        {
            var on = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(PlainTimes(_talkSoFar[^1].Said, FrameClock()), FrameClock().Date), FrameClock().Date), FrameClock().Date).Select(d => d.Date.Date).Distinct().ToList();
            var that = on is [var said1] ? said1 : (DateTime?)null;
            return english ? $"Am I free {(that is { } e ? "on " + DayText(e, true) : "that day")}?" : $"{(that is { } z ? DayText(z, false) : "那天")}有空吗？";
        }

        // "what should i work on tonight": what is still to be done, by the day it is due
        if ((english ? WkWorkOnEn : WkWorkOnZh).IsMatch(text) && !AsksWhatFirst(text) && !(Regex.IsMatch(text, @"今天|明天|\btoday\b|\btomorrow\b", Loose) && DayAsked.WhatToDo(text, FrameClock().Date) is not null) && (await AheadAsync(ct).ConfigureAwait(false)).Any(a => a.Task)) return english ? "what should I do first?" : "我该先做什么？";
        if ((english ? WkOpenEn : WkOpenZh).IsMatch(text) && (!Regex.IsMatch(text, @"今天|今晚|\btoday\b|\btonight\b", Loose) || (await AheadAsync(ct).ConfigureAwait(false)).Any(a => a.Task))) return english ? "What is still to do?" : "还有什么没做？";
        if ((english ? WkStillDueEn : WkStillDueZh).Match(text) is { Success: true } due && SaysDay((english ? "on " : string.Empty) + due.Groups["d"].Value) && await DueThenAsync((english ? "on " : string.Empty) + due.Groups["d"].Value, ct).ConfigureAwait(false) is { } task)
            return english ? $"is {task} due on {due.Groups["d"].Value.Trim()}?" : $"{task}是{due.Groups["d"].Value.Trim()}截止吗";
        // 「我最晚哪天要把书还了」: when that task is due
        if ((english ? WkLatestEn : WkLatestZh).Match(text) is { Success: true } latest && await OwedAsync(latest.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } owed) return english ? $"When is {owed} due?" : $"{owed}什么时候截止？";
        // "and jun too", with a card or an entry that was just put down or changed
        if (AlsoWho(text, english) is { } also && await FocusAsync(1, ct).ConfigureAwait(false) is { Task: false, Name.Length: > 1 } put0 && !names1.Any(n => n.Equals(also, StringComparison.OrdinalIgnoreCase)) && NameWith(put0.Name, also, english) is { } together)
            return english ? $"Rename {put0.Name} to {together}." : $"把{put0.Name}的名字改成{together}。";
        // "cool, lunch with priya then", with the card "lunch": who comes along
        if (LastPut() is { Title.Length: > 1 } meal && PlannerTools.SplitPlace(meal.Title).Title.Trim() is { Length: > 1 } course && !SaysWhen0(text)
            && Regex.Match(text, english ? $@"(?:^|[\s,]){Regex.Escape(course)}\s+(?<w>with\s+[a-z][^,.?!]{{1,30}}?)(?:\s+then|\s+please|\s+pls)?\W*$" : $@"^(?:好|行|那|就|嗯|[，,\s])*(?<w>[和跟与同](?!我|它|这|那)[^，,。？?！!\s]{{1,6}}){Regex.Escape(course)}(?:吧|好了|了)?[。！!\s]*$", Loose) is { Success: true } someone)
            return english ? $"Rename {course} to {course} {someone.Groups["w"].Value.Trim()}." : $"把{course}的名字改成{someone.Groups["w"].Value.Trim()}{course}。";
        // "yes im sure", 「确定」, after the answer on how an entry is deleted: the same once more, and not nothing
        if (text.Length <= 30 && _talkSoFar.Count > 0 && _talkSoFar[^1] is var last0 && _turnNo - last0.Turn <= 1 && last0.Said.Length is > 3 and <= 80 && FrameMessages.LedToDelete(last0.Answer) && !WkSure(english).IsMatch(last0.Said) && (WkSure(english).IsMatch(text) && Gate.Pending().Count == 0 || (english ? WkCantYouEn : WkCantYouZh).IsMatch(text))) return last0.Said;
        if ((english ? WkNapEn : WkNapZh).Match(text) is { Success: true } nap && NextHour(nap) is { } wake)
            return english ? $"wake me up {(wake.Date == FrameClock().Date ? "today" : "tomorrow")} at {wake:HH:mm}" : $"{(wake.Date == FrameClock().Date ? "今天" : "明天")}{(wake.Hour < 12 ? "早上" : wake.Hour < 18 ? "下午" : "晚上")}{(wake.Hour > 12 ? wake.Hour - 12 : wake.Hour)}点{(wake.Minute == 0 ? string.Empty : $"{wake.Minute}分")}叫我起床";
        if ((english ? WkQuizzesLeftEn : WkQuizzesLeftZh).Match(text) is { Success: true } many && !(await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => CaIs(n, many.Groups["k"].Value)))
            return english ? $"how many {many.Groups["k"].Value} are there" : $"一共有几次{many.Groups["k"].Value}";
        // 「写到那条卡片上的人」: the meal that waits is told once more, with somebody: it is the same one ("cool, lunch with priya then")
        if (MeantIs(MeaningReader.Order) && Regex.Replace(text, @"[.。]+$", string.Empty) is var plain && VerbOf(plain, !english) == "add" && NewName(plain, !english) is { Length: > 3 } fuller && LastPut() is { Title.Length: > 1 } put
            && PlannerTools.SplitPlace(put.Title).Title.Trim() is { Length: > 1 } was && fuller.Length > was.Length && fuller.StartsWith(was, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(fuller[was.Length..], @"^\s*(?:with|and)\b|^(?:和|跟|与)", Loose)
            && (IntentFrame.AllTimes(plain) is not [var at] || at.Start is null || put.Start?.ToString("HH:mm", CultureInfo.InvariantCulture) == at.Start))
            return english ? $"Rename {was} to {fuller}." : $"把{was}的名字改成{fuller}。";
        return null;
    }

    /// <summary>The turn in which the thing asked about got another name: the question says the new one.</summary>
    private int _namedWhileAsked = -1;

    /// <summary>What is said while the program waits for an answer, in the words that answer it: "the day before", for a thing just told; 「那几天别给我排东西」 for every one of those days.</summary>
    private async Task<string?> WhileAskedAsync(string message, OpenFrame open, bool english, CancellationToken ct)
    {
        if (message.Length > 60) return null;
        if (_talkSoFar.Count > 0 && Regex.IsMatch(_talkSoFar[^1].Answer, "每天都加一条|every one of them|each of them|each day|every day", Loose) && (english ? WkKeepFreeEn : WkKeepFreeZh).IsMatch(message)) return english ? "every day" : "每天都加";
        // 「六号那次不要了」, "not the 6th", to "one for each of the days?": each of the others
        if (NwReader && open is { InARow: true, Waiting: "conflict", DateOptions.Count: > 1 } && AkDaysOf(OneSpelling.Of(message)) is [var without] && Regex.IsMatch(message, @"不要|不用|不|别|除了|除外|去掉|\b(?:not|no|except|skip|without|drop|minus|but)\b", Loose) && open.DateOptions.Count(o => o.Date.Date != without.Date) >= 1
            && without.Date >= open.DateOptions[0].Date.Date.AddDays(-1) && without.Date <= open.DateOptions[^1].Date.Date.AddDays(1))
        {
            open.DateOptions.RemoveAll(o => o.Date.Date == without.Date);
            return english ? "every day" : "每天都加";
        }
        if ((english ? WkLeaveItEn : WkLeaveItZh).IsMatch(message) && await WorkedWordsAsync(message, english, ct).ConfigureAwait(false) is { } left) return left;
        if (AsksByForm(message)) return null;
        if (TcTaskOf(message, open, english) is { } asTask) return asTask;   // ToTheCard.cs
        if (open.StagedIds.Count == 0 && (english ? WkAsTaskEn : WkAsTaskZh).IsMatch(message)) { _frame = null; return null; }
        var plainly = message.Trim().TrimEnd('.', '。', '!', '！', '吧', ' ');
        // "same time as yoga", 「跟瑜伽一个点」, to "What time?"
        if (open.Waiting is "time" or "ampm" && (english ? WkSameHourEn : WkSameHourZh).Match(plainly) is { Success: true } like && await KindOneAsync(like.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } likeName
            && await StandsNowAsync(likeName, null, _turnNo, ct).ConfigureAwait(false) is { Start: { } sameAt }) return english ? "at " + Plainly(sameAt, true) : Plainly(sameAt, false);
        // "he cant do 11, 1 instead", to "Is it in the morning or the afternoon?"
        if (english && open.Waiting is "time" or "ampm" && WkInsteadEn.Match(plainly) is { Success: true } instead0 && !SaysDay("on " + instead0.Groups["h"].Value)) return "at " + instead0.Groups["h"].Value.Trim() + (Regex.IsMatch(instead0.Groups["h"].Value.Trim(), @"^[1-6](?:[:.]\d\d)?$") ? "pm" : string.Empty);
        // "the day after the meeting", 「开会后一天」, to "Which day is it?"
        if (open.Waiting is "date" or "due" && (english ? WkDaysFromEn : WkDaysFromZh).Match(plainly) is { Success: true } daysFrom && await KindOneAsync(daysFrom.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } fromName
            && await StandsNowAsync(fromName, null, _turnNo, ct).ConfigureAwait(false) is { } fromIt)
        {
            var many = Regex.Match(daysFrom.Groups["n"].Value, @"\d+") is { Success: true } digits0 ? int.Parse(digits0.Value, CultureInfo.InvariantCulture) : daysFrom.Groups["n"].Value.ToLowerInvariant() switch { "two" or "两" or "二" => 2, "three" or "三" => 3, _ => 1 };
            var on = fromIt.Day.Date.AddDays(daysFrom.Groups["w"].Value.ToLowerInvariant() is "before" or "前" ? -many : many);
            if (on >= FrameClock().Date) return english ? "on " + DayText(on, true) : DayText(on, false);
        }

        // "actually make it friday, evening", 「改周五吧，晚上」, 「晚上，阿杰也来」, to "in the morning or the afternoon?"
        if (open is { Waiting: "ampm", Title.Length: > 1 } && (english ? WkHalfEn : WkHalfZh).Match(message) is { Success: true } half && message.Trim().Length > half.Length + 1 && !HourSaid.IsMatch(message))
        {
            var part = english ? half.Value.ToLowerInvariant() switch { "morning" => "in the morning", "afternoon" => "in the afternoon", _ => "in the evening" } : half.Value;
            if (SaysDay(message) && OneDay(message) is { } onDay && onDay >= FrameClock().Date) (open.Date, open.DateWords) = (onDay, DayText(onDay, english));
            else if (Regex.Split(message, "[，,]").Select(p => AlsoWho(p, english)).FirstOrDefault(w => w is not null) is { } who1 && NameWith(open.Title, who1, english) is { } withWho) (open.Title, _namedWhileAsked) = (withWho, _turnNo);
            else if (SaysDay(message) || message.IndexOf(half.Value, StringComparison.Ordinal) > (english ? 12 : 4)) return null;
            return part;
        }

        // 「吃完晚饭吧，七点半」
        if (!english && open.Waiting is "time" && WkMealFirst.Match(plainly) is { Success: true } meal0 && !IntentFrame.SaysHalfOfDay(meal0.Groups["h"].Value)) return (meal0.Groups["m"].Value[0] switch { '早' => "早上", '晚' => "晚上", _ => "下午" }) + meal0.Groups["h"].Value.Trim();
        // "and add his sister", 「把小军也叫上」: said of the thing whose day or hour is still asked for; the question comes once more
        if (open is { Waiting: not "title", Title.Length: > 1 } && AlsoWho(message, english) is { } also && NameWith(open.Title, also, english) is { } named)
        {
            (open.Title, _namedWhileAsked) = (named, _turnNo);
            return message;
        }

        if (open is { Waiting: not "title", Title.Length: > 1 } && (english ? WkCallItEn : WkCallItZh).Match(message) is { Success: true } called)
        {
            (open.Title, _namedWhileAsked) = (called.Groups["n"].Value.Trim(), _turnNo);
            return message;
        }

        // "i need to print the report", "when do i hand it in", "then remind me to print it the day before": the day before that one, and the question is answered
        if (open.Waiting is not ("date" or "due") || (english ? WkDayBeforeEn : WkDayBeforeZh).Match(message) is not { Success: true } before) return null;
        var line = _dayListed is [var told] && _turnNo - _listedTurn <= 2 ? told : _talkSoFar.Where(t => _turnNo - t.Turn <= 2).Select(t => t.Answer.Split('\n').FirstOrDefault(l => FxHours.IsMatch(l) || Regex.IsMatch(l, "due|截止", Loose))).LastOrDefault(l => l is not null);
        if (line is null) return null;
        var today = FrameClock().Date;
        var its = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => line.Contains(a.Line, StringComparison.Ordinal) || a.Line.Contains(line, StringComparison.Ordinal)).Select(a => a.Day.Date).Distinct().ToList();
        if (its is not [var day] || day.AddDays(-1) < today) return null;
        return english ? $"on {DayText(day.AddDays(-1), true)}" : DayText(day.AddDays(-1), false);
    }

    private static readonly Regex
        WkAsTaskEn = new(@"^\W*(?:(?:ok(?:ay)?|then|so|just|please|pls)[,\s]+)*(?:add|make|create|put)\s+(?:it\s+(?:as\s+)?)?(?:a\s+)?(?:task|to-?do)\s*[:：]\s*\S", Loose),
        WkAsTaskZh = new(@"^(?:那|就|先|好|[，,\s])*(?:加|新增|添加|记|建)(?:一)?(?:个|条)?(?:任务|待办)\s*[：:]\s*\S", RegexOptions.CultureInvariant),
        WkSameHourEn = new(@"^\W*(?:(?:oh|ok(?:ay)?|just|at)[,\s]+)*(?:the\s+)?same\s+(?:time|hour)\s+(?:as|like)\s+(?:the\s+|my\s+)?(?<x>[^,?]{2,40}?)$", Loose),
        WkSameHourZh = new(@"^(?:就|也|[，,\s])*(?:跟|和|与|同)(?<x>[^，,。？?]{1,14}?)(?:一个(?:点|时间)|同一?(?:个)?(?:时间|点)|一样(?:的?(?:时间|点))?|同时)(?:就(?:行|好))?$", RegexOptions.CultureInvariant),
        WkDaysFromEn = new(@"^\W*(?:(?:oh|ok(?:ay)?|maybe|on)[,\s]+)*(?:the\s+)?(?<n>day|(?:\d{1,2}|two|three)\s+days)\s+(?<w>after|before)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?]{2,40}?)$", Loose),
        WkDaysFromZh = new(@"^(?:就|在|[，,\s])*(?<x>[^，,。？?]{2,14}?)(?:的)?(?:之|以)?(?<w>后|前)(?:的)?(?<n>一|两|二|三|\d)?(?:天|日)$", RegexOptions.CultureInvariant),
        WkHalfEn = new(@"\b(?:morning|afternoon|evening|night)\b", Loose),
        WkHalfZh = new("早上|上午|下午|傍晚|晚上", RegexOptions.CultureInvariant),
        WkMealFirst = new(@"^(?:吃完|等|过了|[，,\s])*(?<m>早饭|早餐|午饭|午餐|中饭|晚饭|晚餐)(?:之后|以后|后|完)?(?:吧|再说)?[，,\s]*(?<h>[^，,\s]{0,2}[一二两三四五六七八九十\d]{1,3}[点:：][^，,]{0,6})$", RegexOptions.CultureInvariant);

    private const string WkKin = "mum|mom|mother|dad|father|sister|brother|parents|cousin|aunt|uncle|grandma|grandpa|roommates?|housemates?|friends?|boyfriend|girlfriend|classmates?|teammates?|groupmates?|partner|wife|husband|son|daughter|kids?";

    /// <summary>「九点」, said behind something that begins at eight in the evening: nine in the evening. The first such hour after it, else null.</summary>
    private static TimeOnly? HourOf(string words, TimeOnly after)
    {
        if (IntentFrame.AllTimes(words) is [{ AmPmUnclear: false } sure] && TimeOnly.TryParse(sure.Start, CultureInfo.InvariantCulture, out var told)) return told;
        var m = Regex.Match(words, @"(?<h>\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:.：点](?<m>\d{2}|半|一刻)?)?");
        if (!m.Success || (int.TryParse(m.Groups["h"].Value, out var h) ? h : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0) is not (>= 1 and <= 23 and var hour)) return null;
        var minute = m.Groups["m"].Value switch { "半" => 30, "一刻" => 15, "" => 0, var digits => int.Parse(digits, CultureInfo.InvariantCulture) };
        if (minute > 59) return null;
        foreach (var candidate in hour > 12 ? [hour] : new[] { hour % 24, hour + 12 })
            if (candidate < (after.Hour >= 19 ? 24 : 22) && new TimeOnly(candidate, minute) > after) return new TimeOnly(candidate, minute);
        return hour is 10 or 11 ? new TimeOnly(hour, minute) : null;   // 「那天我11点还得就业讲座」, with something at 13:45: eleven in the morning
    }

    /// <summary>A task that was finished and something else, in one sentence: "Mark … as done." and the rest as it was typed. Null when it is not so.</summary>
    private static readonly Regex
        WkAlsoDone = new(@"^(?:the\s+)?(?:gym|pool|park|cinema|museum|clinic|hospital|健身房|游泳馆|公园|电影院|影院|医院|诊所|超市|商场)$", Loose),
        WkNoNewThing = new(@"提醒|闹钟|叫我|改|挪|推|别|不|取消|删|还是|行|可以|晚[一]?[点些会]|早[一]?[点些]|\b(?:later|earlier|sooner)\b|^(?:那|就|是|从|到|大概|估计)?(?:上午|下午|晚上|早上|中午)?[\d一二两三四五六七八九十点半:：到至分刻\s]+(?:吧|钟|开始|结束|左右)?$|\b(?:remind|alarm|wake|move|make|change|not|no|cancel|instead|should|starts?|ends?|begins?|finish(?:es)?|until|till|then\s+at|is|was)\b", Loose),
        WkPutHours = new(@"^(?:(?:please|pls|can\s+you|could\s+you)\s+)*(?:put|schedule|slot|pencil\s+in|do)\s+(?:the\s+|my\s+)?(?<x>[^,.?\d]{3,40}?)\s+(?<w>(?:(?:for|in|at|from|on)\s+)?(?:\w+\s+){0,2}?\d[^,.?]*)[.!\s]*$", Loose),
        WkSayTimeFor = new(@"^(?:(?:ok(?:ay)?|so|hm+|then|well)[,\s]+)*(?:let['’]?s\s+say|let\s+us\s+say|say|let['’]?s\s+do|maybe)[,\s]+(?<w>(?:on\s+)?(?:this\s+|next\s+)?(?:mon|tue|wed|thu|fri|sat|sun|tomorrow|tmr|tonight|today|\d)[^,.?]{3,30}?\d[^,.?]{0,8}?)\s+for\s+(?<x>[^,.?]{2,40})[.!\s]*$", Loose),
        WkFromHour = new(@"^(?<v>(?:(?:please|pls|can\s+you|could\s+you)\s+)?(?:move|push|shift|change|reschedule|bring))\s+(?<x>.{2,40}?)\s+at\s+(?<a>\d{1,2})(?:[:.]00)?\s*(?:[ap]m)?\s+to\s+(?<b>\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m)?)[.!?\s]*$", Loose),
        WkLeansOnIt = new(@"^\W*(?:(?:oh|ok(?:ay)?|so|and|then|also|after|afterwards?|before|plus|next)\b|那|然后|接着|再|也|还有|之后|以?后|完了)|[打吃看考上下开做写跑游]完|第二天|再去|散会|下课|\bafter\s+(?:that|it|this|the)\b|\bto\s+\d|\b(?:other|both|same|it|that|this)\b|\b(?:day|month|week(?:end)?|eve|date)\b|[天周月号日]", Loose),   // these have rules of their own, or name a day the reader of days does not know (「考试当天」)
        WkSameOneZh = new(@"(?:是|就是|哦|啊|其实)(?:是)?同一(?:个|件|场|次)|(?:跟|和)(?:原来|之前|日历里)(?:的)?(?:那[个条场]|是)?(?:是)?同一", RegexOptions.CultureInvariant),
        WkSameOneEn = new(@"\b(?:it['’]?s|its|that['’]?s|thats|it\s+is|that\s+is)\s+(?:actually\s+|just\s+|really\s+)?the\s+same\s+(?!(?:day|time|hour|place|week|room|as|for|thing\s+every)\b)\w+[^?]*\b(?:move|change|shift|update)\b", Loose);

    /// <summary>The names of what stands in the calendar, cards left out.</summary>
    private async Task<List<string>> PlacedAsync(CancellationToken ct)
    {
        var waiting = CalendarWaiting.Items(Gate.Pending(), DateOnly.FromDateTime(FrameClock().Date), DateOnly.FromDateTime(FrameClock().Date.AddDays(365))).Select(i => (PlannerTools.SplitPlace(i.Title).Title.Trim(), i.Day)).ToHashSet();
        return [.. (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && !waiting.Contains((PlannerTools.SplitPlace(a.Title).Title.Trim(), DateOnly.FromDateTime(a.Day)))).Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim())];
    }

    private async Task<List<string>?> TwoThingsAsync(string typed, CancellationToken ct)
    {
        var said = PlainTimes(typed.Trim(), FrameClock());
        if (said.Length is < 9 or > 160 || said.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !said.Any(SearchTerms.IsCjk);
        if ((english ? WkCanMakeEn : WkCanMakeZh).IsMatch(said)) return null;
        // 「哦是同一个，改一下就行」, "oh its the same dentist, just move it", behind a new card of a name that is there: the card goes, the entry moves to its day and hour
        if ((english ? WkSameOneEn : WkSameOneZh).IsMatch(said) && _lastMade is ([{ Kind: "block" } made2], var madeAt2) && _turnNo + 1 - madeAt2 <= 2 && made2.Start is { } itsHour
            && (await PlacedAsync(ct).ConfigureAwait(false)).Where(n => SaidWhole(made2.Title, n) || SaidWhole(n, made2.Title) || OtherTongue.Alike(made2.Title, n)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var there2])
            return english ? [$"Drop the card {made2.Title}.", $"Move {there2} to {DayText(made2.Day.ToDateTime(TimeOnly.MinValue), true)} at {itsHour:HH:mm}."] : [$"不要{made2.Title}这张卡片了。", $"把{there2}改到{DayText(made2.Day.ToDateTime(TimeOnly.MinValue), false)}{itsHour:HH:mm}。"];
        // 「我今天有什么安排，该先做什么」: two questions, and the second is what to do first (12-28)
        if (NwReader && FdAsksFirstToo(said) is { } asks2) return asks2;
        // "ask the office about the transcript and send sam the photos, both by tomorrow": two tasks with one last day
        if ((english ? PrBothEn : PrBothZh).Match(said.TrimEnd('.', '。', '!', '！')) is { Success: true } twice && twice.Groups["d"].Value.Trim() is var last1 && SaysDay(english ? "on " + last1 : last1))
            return english ? [$"Add a task: {twice.Groups["a"].Value.Trim()}, due {last1}.", $"Add a task: {twice.Groups["b"].Value.Trim()}, due {last1}."] : [$"加个任务：{twice.Groups["a"].Value.Trim()}，{last1}截止。", $"加个任务：{twice.Groups["b"].Value.Trim()}，{last1}截止。"];
        // "yoga is in the big hall now and starts 15 minutes later", 「瑜伽换到大厅了，还晚十五分钟开始」
        if ((english ? WkPlaceShiftEn : WkPlaceShiftZh).Match(said.TrimEnd('.', '。', '!', '！')) is { Success: true } both1 && !SaysWhen(both1.Groups["p"].Value) && await KindOneAsync(Regex.Replace(both1.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose), ct).ConfigureAwait(false) is { } moved1 && MinutesSaid(both1.Groups["l"].Value) is { TotalMinutes: > 0 } by0 && (int)by0.TotalMinutes is var by1)
        {
            var later1 = Regex.IsMatch(both1.Groups["v"].Value, english ? "later|back" : "晚|推|延", Loose);
            return english ? [$"Set the place of {moved1} to {both1.Groups["p"].Value.Trim()}.", $"Move {moved1} {by1} minutes {(later1 ? "later" : "earlier")}."] : [$"{moved1}的地点写{both1.Groups["p"].Value.Trim()}。", $"把{moved1}{(later1 ? "推迟" : "提前")}{by1}分钟。"];
        }

        // "the group meeting is now at 4 in room 204"
        if (english && PrAtInEn.Match(said.TrimEnd('.', '!')) is { Success: true } atIn && await KindOneAsync(Regex.Replace(atIn.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose), ct).ConfigureAwait(false) is { } atInName)
            return [$"Set the place of {atInName} to {atIn.Groups["p"].Value.Trim()}.", $"Move {atInName} to {Regex.Replace(atIn.Groups["h"].Value.Trim(), "^noon$", "12:00pm", Loose)}."];

        // "rename the mock test to mock exam and make it 11 am", 「机场大巴改名叫数据讨论，时间是早上八点」: the hour first, while the thing still has the name that was said
        if ((english ? WkNameHourEn : WkNameHourZh).Match(said.TrimEnd('.', '。', '!', '！')) is { Success: true } nameHour && nameHour.Groups["w"].Value.Trim() is var newHour && SaysWhen(english ? "at " + newHour : newHour)
            && Regex.Replace(nameHour.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose) is var called1 && await NamesThereAsync(ct).ConfigureAwait(false) is var named2 && (await KindOneAsync(called1, ct).ConfigureAwait(false) ?? OneCalled(called1, named2) ?? (named2.Where(n => NamesTitle(called1, n)).Distinct().ToList() is [var titled1] ? titled1 : null) ?? LooselyCalled(called1, named2)) is { } renamed1)
            return english ? [$"Move {renamed1} to {newHour}.", $"Rename {renamed1} to {nameHour.Groups["n"].Value.Trim()}."] : [$"把{renamed1}改到{newHour}。", $"把{renamed1}的名字改成{nameHour.Groups["n"].Value.Trim()}。"];
        if ((english ? WkAndLongEn : WkAndLongZh).Match(said.TrimEnd('.', '。', '!', '！')) is { Success: true } andLong && await KindOneAsync(Regex.Replace(andLong.Groups["x"].Value.Trim(), @"^(?:the|my|our)\s+", string.Empty, Loose), ct).ConfigureAwait(false) is { } sized1 && MinutesSaid(andLong.Groups["l"].Value) is { TotalMinutes: >= 5 and <= 720 } long0)
            return english ? [$"{andLong.Groups["a"].Value.Trim()}.", $"Make {sized1} {(int)long0.TotalMinutes} minutes long."] : [$"{andLong.Groups["a"].Value.Trim()}。", $"把{sized1}改成{(int)long0.TotalMinutes}分钟。"];
        // "what's on 10 may and what's on friday?", 「后天有空吗？验车哪天？」: two questions, each with a day or a thing of its own
        if (await TwoAskedAsync(said, english, ct).ConfigureAwait(false) is { } asked2) return asked2;
        // "by tuesday, read chapter 6; next sunday at 7:30am, spinning class": nothing of the one is said of the other
        if (!CanUnderstand && said.Split([';', '；'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) is [{ Length: > 7 } half1, { Length: > 7 } half2] && new[] { half1, half2 }.All(h => SaysDay(h) && !AsksByForm(h) && !MeantLeans.IsMatch(h) && !ChangeAsked.IsMatch(h))) return [half1, half2];
        if ((english ? WkCutEn : WkCutZh).Match(said) is not { Success: true, Index: > 3 } cut) return null;
        var (a, b) = (said[..cut.Index].Trim(), said[(cut.Index + cut.Length)..].Trim());
        // "returned the library book, whats next", 「实验报告弄完了 那接下来呢」: what else there is to do
        if ((english ? WkNextAskEn : WkNextAskZh).IsMatch(b)) b = english ? "What is still to do?" : "还有什么没做？";
        if (b.Length < 4 || !AsksByForm(b) && !SaysWhen(b) && !RkPutsDown.IsMatch(b) && !ChangeAsked.IsMatch(b) && !MeantJustDone.IsMatch(b)) return null;
        if (await FinishedAsync(a, ct).ConfigureAwait(false) is { } first && await FinishedAsync(b, ct).ConfigureAwait(false) is null && !MeantLeans.IsMatch(b)) return [english ? $"Mark {first} as done." : $"{first}做完了。", b];
        return await FinishedAsync(b, ct).ConfigureAwait(false) is { } last && await FinishedAsync(a, ct).ConfigureAwait(false) is null && (AsksByForm(a) || SaysWhen(a) || RkPutsDown.IsMatch(a)) ? [a, english ? $"Mark {last} as done." : $"{last}做完了。"] : null;
    }

    /// <summary>"what's on 10 may and what's on friday?", 「19号和下周一都有什么」: two plain questions, each whole by itself; null when it is one, or when both are about a course plan (those have a way of their own).</summary>
    private async Task<List<string>?> TwoAskedAsync(string said, bool english, CancellationToken ct)
    {
        if (said.Length > 120 || SpIf.IsMatch(said)) return null;
        var today = FrameClock().Date;
        if ((english ? WkTwoDaysEn : WkTwoDaysZh).Match(said) is { Success: true } days && days.Groups["a"].Value.Trim() is var dayA && days.Groups["b"].Value.Trim() is var dayB && days.Groups["q"].Value.Trim() is var asks2
            && SaysDay(english ? "on " + dayA : dayA) && SaysDay(english ? "on " + dayB : dayB) && DayAsked.Net(said, today) is not { Days.Count: > 1 })
            return english ? [$"{asks2} {dayA}?", $"{asks2} {dayB}?"] : [$"{dayA}{asks2}？", $"{dayB}{asks2}？"];
        if ((english ? WkTwoAsksEn : WkTwoAsksZh).Match(said) is not { Success: true } two) return null;
        var (a, b) = (two.Groups["a"].Value.Trim(' ', ',', '，'), two.Groups["b"].Value.Trim(' ', ',', '，', '?', '？'));
        // "how many days until the shift and how many until the exam", "I need to know when the photo is and where the movie is" (12-27)
        if (english && WkHowManyOf.Match(a) is { Success: true } unit0 && WkHowManyTo.IsMatch(b)) b = WkHowManyTo.Replace(b, "how many " + unit0.Groups["u"].Value + " ", 1);
        if (english) (a, b) = (WkTurned(a), WkTurned(b));
        if (MeantLeans.IsMatch(b) || PlanTable.Read(a) is not null && PlanTable.Read(b) is not null) return null;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        var (askedA, askedB) = (AsksByForm(a) || said[two.Groups["a"].Length..].TrimStart() is ['?' or '？', ..], AsksByForm(b) || said.TrimEnd().EndsWith('?') || said.TrimEnd().EndsWith('？'));
        return askedA && askedB && Whole(a) && Whole(b) ? english ? [a + "?", b + "?"] : [a + "？", b + "？"] : null;

        bool Whole(string s) => s.Length > (english ? 8 : 4) && (SaysDay(s) || names.Any(n => n.Length > 1 && SaidIn(s, n))) && !(english ? s.Split(' ').Length < 3 : false);
    }

    // "I need to know when the passport photo is": "when is the passport photo"
    private static string WkTurned(string s) => WkWantsToKnow.Match(s) is { Success: true } turned ? $"{turned.Groups["q"].Value} {turned.Groups["v"].Value} {turned.Groups["x"].Value}" : s;

    private static readonly Regex WkHowManyOf = new(@"\bhow\s+many\s+(?<u>days|weeks|hours|months)\b", Loose), WkHowManyTo = new(@"^how\s+many\s+(?=(?:until|till|to|before)\b)", Loose),
        WkWantsToKnow = new(@"^\W*(?:(?:i\s+(?:just\s+)?(?:need|want|have|would\s+like|wanna)\s+(?:to\s+)?know|(?:can|could)\s+you\s+tell\s+me|(?:please\s+)?tell\s+me|do\s+you\s+know|i\s+wonder)\s+)?(?<q>when|where|what\s+time|how\s+long)\s+(?<x>(?:the\s+|my\s+|our\s+)?(?!(?:is|are|do|does|did|will|can|should)\b)[^,?]{3,40}?)\s+(?<v>is|are)$", Loose);

    private const string WkADayEn = @"(?:(?:next|this)\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow|\d{1,2}(?:st|nd|rd|th)?\s+(?:of\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}(?:st|nd|rd|th)?|the\s+\d{1,2}(?:st|nd|rd|th))",
        WkADayZh = @"(?:(?:下下?|这|本)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|大?后天|(?:\d{1,2}月)?\d{1,2}[日号])";

    private static readonly Regex
        WkTwoDaysEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?<q>what(?:['’]?s|\s+is)\s+(?:on|happening(?:\s+on)?|planned(?:\s+(?:on|for))?|due(?:\s+on)?)|what\s+(?:do|have)\s+i\s+(?:have|got)(?:\s+on)?|am\s+i\s+(?:free|busy)(?:\s+on)?|do\s+i\s+have\s+(?:anything|something|plans)(?:\s+on)?|(?:is\s+there\s+)?anything\s+on)\s+(?<a>" + WkADayEn + @")\s+(?:and|&)\s+(?:on\s+)?(?<b>" + WkADayEn + @")\W*$", Loose),
        WkTwoDaysZh = new(@"^(?:那|我|[，,\s])*(?<a>" + WkADayZh + @")(?:和|跟|还有|、)(?<b>" + WkADayZh + @")(?:都|分别|各)?(?<q>(?:有|是)(?:什么|啥|哪些)(?:安排|事情?|课)?|有(?:没有)?(?:安排|事情?|课|空)(?:吗|没|么)?|忙不?忙?吗?)[？?\s]*$", RegexOptions.CultureInvariant),
        WkTwoAsksEn = new(@"^\W*(?<a>[^?\n]{8,70}?)(?:\?\s+(?:(?:and|also|so|then|plus)\s+)?(?:if\s+(?:yes|so|not|no)[,\s]+)?|,?\s+(?:and|also|plus)\s+(?:if\s+(?:yes|so|not|no)[,\s]+)?)(?<b>(?:what|whats|what['’]s|when|whens|when['’]s|where|which|how|am\s+i|do\s+i|is\s+(?:the|my|there))\b[^?\n]{5,70})\??\s*$", Loose),
        WkTwoAsksZh = new(@"^(?<a>[^？?\n]{4,40}?)(?:[？?]\s*|[，,]\s*(?:还有|另外|顺便问?一?下?|那)?[，,\s]*)(?<b>[^？?\n，,]{4,40})[？?]?\s*$", RegexOptions.CultureInvariant),
        WkAndLongEn = new(@"^(?<a>\W*(?:(?:ok(?:ay)?|so|and|please|pls|can\s+you|could\s+you)[,\s]+)*(?:move|put|push|shift|change|reschedule)\s+(?<x>(?!it\b|that\b|this\b|them\b)[^,;:?!]{2,40}?)\s+(?:to|on|at)\s+[^,;?!]{2,40}?)\s*(?:,\s*)?(?:and|,)\s*(?:then\s+)?make\s+it\s+(?<l>(?:\d{1,3}(?:\.\d)?|an?|one|two|three|four|half\s+an)\s*(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)(?:\s+long)?\W*$", Loose),
        WkAndLongZh = new(@"^(?<a>(?:那|就|帮我|请|[，,\s])*(?:把|将)?(?<x>[^，,。？?把将]{2,14}?)(?:改|挪|换|推|调|移)(?:到|成)[^，,。？?]{2,14})[，,\s]+(?:然后|再|并且?|顺便|时间|也)*(?:改成|开|留|排|定|一共|弄成|设成|上)(?<l>(?:\d{1,3}|[一两二三四五六七八九十]{1,3}|半)个?半?(?:小时|钟头|分钟|刻钟)半?)(?:吧|就行|就好)?$", RegexOptions.CultureInvariant),
        // "by tuesday, read chapter 6": something to do with its last day in front
        WkByDayEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|also)[,\s]+)*by\s+(?<d>" + WkADayEn + @")\s*[,:]?\s+(?:i\s+(?:(?:need|have|got)\s+to|must|gotta|should)\s+)?(?<x>(?!is\b|are\b|the\b|a\b|an\b|my\b|i\b|it\b|next\b|this\b|week|morning|afternoon|evening|night|noon|midnight|anything|any\b|nothing|whatever|or\b|and\b|latest|end\b|what|when|how|will\b|do\b|does\b|can\b|am\b|should\b|which\b|at\b|then\b)[a-z][^,;?!]{3,60}?)\W*$", Loose),
        WkNameHourEn = new(@"^\W*(?:(?:ok(?:ay)?|so|and|please|pls|can\s+you|could\s+you)[,\s]+)*(?:(?:rename|retitle|call)\s+(?<x>[^,;:?!]{2,40}?)\s+(?:to|as|into)\s+|(?:change|set)\s+the\s+name\s+of\s+(?<x>[^,;:?!]{2,40}?)\s+to\s+)[""“'‘]?(?<n>[^,;:?!""”]{2,40}?)[""”'’]?\s*(?:,\s*)?(?:and|,|&|then)\s*(?:then\s+)?(?:make|move|set|put|push|shift|change)\s+it\s+(?:to\s+|at\s+|on\s+|for\s+)?(?<w>" + PrOneWhenEn + @"(?:[,\s]+" + PrOneWhenEn + @")?)\W*$", Loose),
        WkNameHourZh = new(@"^(?:那|就|帮我|请|把|[，,\s])*(?<x>[^，,。？?]{2,14}?)(?:改名叫做?|改名为|改叫做?|的?名字改(?:成|为|叫)|重命名为|以后就?叫)(?<n>[^，,。？?]{2,14})[，,\s]+(?:然后|再|并且?|也)?(?:时间(?:也)?(?:是|在|改到|改成|换到|换成|挪到|定在|改)?|(?:也)?(?:是|在|改到|改成|换到|换成|挪到|定在))(?<w>(?:下?下?(?:周|星期|礼拜)|今|明|大?后天|\d|[一二两三四五六七八九十]+[点月号日]|上午|早上|早|中午|下午|傍晚|晚上|晚)[^，,。？?]{1,13}?)(?:吧|了|开始)?$", RegexOptions.CultureInvariant);

    /// <summary>"dropped the book off at the library", 「书我还了」: the one open task that it speaks of.</summary>
    private async Task<string?> FinishedAsync(string clause, CancellationToken ct)
    {
        if (HalfDone.IsMatch(clause)) return null;   // 「实验报告交了一半」 (12-27)
        if (clause.Length > 70 || !MeantJustDone.IsMatch(clause) || MeantNotYet.IsMatch(clause) || WkStillToDo.IsMatch(clause) || AsksByForm(clause) || SaysWhen(clause) && !Regex.IsMatch(clause, @"刚|今天|昨天|昨晚|早上|上午|已经|\b(?:just|today|yesterday|already|this\s+(?:morning|afternoon)|last\s+night)\b", Loose)) return null;
        var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task).Select(a => a.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var its = tasks.Where(t => SaidIn(clause, t)).ToList();
        if (its.Count == 0 && LooselyCalled(Regex.Replace(MeantJustDone.Replace(clause, string.Empty), "^(?:我|那个?|那份|刚刚?|已经|早就|昨天|今天|把|，|,)+", string.Empty).Trim(), tasks) is { } loosely) its = [loosely];
        // 「浇完花了」 of 「给花浇水」: the deed and its thing
        if (its.Count == 0 && WkDidThingZh.Match(clause) is { Success: true } did) its = tasks.Where(t => t.Contains(did.Groups["v"].Value, StringComparison.Ordinal) && did.Groups["o"].Value.All(c => t.Contains(c))).ToList();
        if (its.Count == 0) its = tasks.Where(t => NounOf(clause, t, tasks) || Regex.Matches(t, "[A-Za-z]{4,}").Any(w => Regex.IsMatch(clause, $@"\b{Regex.Escape(w.Value)}\b", Loose))).ToList();
        return its is [var one] ? one : null;
    }

    private static readonly Regex
        WkPlaceShiftEn = new(@"^\W*(?:(?:oh|hey|so|btw|and|ok(?:ay)?)[,\s]+)*(?<x>[a-z][^,;:?!.]{1,40}?)\s+(?:is|got\s+moved|has\s+moved|was\s+moved|moved|moves)\s+(?:now\s+)?(?:in|to|at)\s+(?<p>[^,;?!]{2,30}?)(?:\s+now)?\s*(?:,\s*and|,|\band)\s+(?:it\s+)?(?:now\s+)?(?:starts?|begins?|is|['’]s|its)\s+(?<l>(?:\d{1,3}|an?|one|two|half\s+an)\s*(?:hours?|hrs?|minutes?|mins?))\s+(?<v>later|earlier|back|sooner)(?:\s+(?:too|as\s+well|now))*\W*$", Loose),
        WkPlaceShiftZh = new(@"^(?:对了|那|哦|[，,\s])*(?<x>[^，,。？?]{2,12}?)(?:换到|改到|搬到|挪到|改在|换在)(?:了)?(?<p>[^，,。？?]{2,14}?)(?:了|上|开)?[，,\s]+(?:还|也|而且|并且|时间|要)*(?:往)?(?<v>晚|早|推迟|提前|延后|推后|后推)(?:了|开始)?(?<l>(?:\d{1,3}|[一两二三四五六七八九十]{1,3}|半)个?半?(?:小时|钟头|分钟|刻钟)半?)(?:开始|开)?(?:了|吧)?$", RegexOptions.CultureInvariant),
        WkStillToDo = new(@"(?:要|得|必须|需要|应该|该|记得|别忘了)(?:把|将|去|在)?[^，,。]{0,14}?(?:交|还|做|写|弄|搞|买|寄|打印|完成)[完好掉上去]*了?|(?:之前|以前)[^，,。]{0,16}(?:交|还|做|写)|\b(?:have|has|need|needs|got|must|should|gotta)\s+(?:to\s+)?(?:be\s+)?(?:hand|turn|submit|return|finish|do|write|send)|\bto\s+be\s+(?:handed|submitted|finished|returned|done)\b", Loose),
        WkDidThingZh = new("(?<v>[写做看读填背洗浇寄修打扫])完(?<o>[^，,。了]{1,6})了", RegexOptions.CultureInvariant),
        WkCutEn = new(@"\s*[,;.!]?\s*\b(?:and\s+also|also|btw|by\s+the\s+way|oh\s+and|plus)\b[,\s]+|\s*[,;.!]+\s+(?=(?:what|when|where|which|how|do|does|is|are|am|can|whats|whens|any|anything)\b)", Loose),
        WkCutZh = new(@"[，,。；;！!]\s*(?:另外|对了|还有|顺便|再|然后)?[，,]?\s*", RegexOptions.CultureInvariant);

    /// <summary>Other words for what the program can do: each is written in the form its rules read (12-26, the solved examples typed as they stand).</summary>
    private async Task<string?> PlainFormAsync(string text, bool english, CancellationToken ct)
    {
        var bare = text.TrimEnd('.', '。', '!', '！', ' ');
        // "midterm -> 9:00", 「统计下午3点才对」: a day or an hour put right without a word of change (PutRight.cs)
        if (await PutRightAsync(bare, english, ct).ConfigureAwait(false) is { } putRight) return putRight;
        if (english && WkRowAllDayEn.Match(bare) is { Success: true } rowDays && SaysDay(rowDays.Groups["d"].Value)) return rowDays.Groups["d"].Value;
        if (!english && WkIfClashZh.Match(bare) is { Success: true } ifClash && SaysWhen(ifClash.Groups["w"].Value)) return $"{ifClash.Groups["x"].Value.Trim()}{ifClash.Groups["w"].Value.Trim()}行吗";
        // "remind me to bring my id on friday", 「提醒我周五带身份证」: something to do on a day, and no hour is asked for it
        if (RemindedOf(bare, english) is var (does, dueOn) && (await SaidThingAsync(does, ct).ConfigureAwait(false)).Count == 0) return english ? $"add a task: {does}, due {DayText(dueOn, true)}" : $"加个任务：{does}，{DayText(dueOn, false)}截止";
        // 「周五是元旦，我那天闲着吧」, "friday is new years day, am i free then"
        if ((english ? WkHolidayEn.Match(bare) is { Success: true } holy0 ? holy0 : WkHolidayOnEn.Match(bare) : WkHolidayZh.Match(bare)) is { Success: true } holy && Holidays.DayOf(holy.Groups["h"].Value.Trim(), FrameClock().Date) is { } holyDay)
            return english ? Regex.Replace(Regex.Replace(holy.Groups["rest"].Value, @"\bany\s+(?:events?|plans?|things?|stuff)\b", "anything", Loose), @"\b(?:then|(?:on\s+)?that\s+day|on\s+it)\b", "on " + DayText(holyDay, true), Loose) is var ofHoly && !SaysDay(ofHoly) ? $"what is on {DayText(holyDay, true)}?" : ofHoly : Regex.IsMatch(holy.Groups["rest"].Value, "闲|有空|没事|空着") ? DayText(holyDay, false) + "有空吗" : Regex.Replace(holy.Groups["rest"].Value, "那天|当天", DayText(holyDay, false));
        // 「那我几点能完」, right behind one thing that was told
        if (!english && WkOverWhenZh.IsMatch(bare) && CurrentFrame is not { Waiting: not "none" } && await OneToldAsync(3, ct).ConfigureAwait(false) is { } overThis) return $"{overThis}几点结束？";
        if (MeantOffPlan.Match(bare) is { Success: true } off && _turnNo - _planMadeAt <= 5 && SaysDay(off.Groups["d"].Value)) return english ? $"not on {off.Groups["d"].Value.Trim()}" : $"{off.Groups["d"].Value.Trim()}别排";
        if (english)
        {
            if (WkForgetNotEn.Match(bare) is { Success: true } keepMe && $"remind me to {(keepMe.Groups["to"].Success ? string.Empty : "take ")}{keepMe.Groups["x"].Value.Trim()}" is var remindMe) return RemindedOf(remindMe, true) is var (toDo, toDoOn) ? $"add a task: {toDo}, due {DayText(toDoOn, true)}" : remindMe;
            if (WkSpanForEn.Match(bare) is { Success: true } spanFor && !Regex.IsMatch(spanFor.Groups["x"].Value, @"^(?:\d|an?\s+(?:hour|day|week)|me\b|it\b|now\b|the\s+(?:day|morning|afternoon|evening)\b)", Loose) && !SaysDay("on " + spanFor.Groups["x"].Value) && SaysWhen(spanFor.Groups["w"].Value) && (IntentFrame.AllTimes(spanFor.Groups["w"].Value).Count > 0 || Regex.IsMatch(spanFor.Groups["w"].Value, @"\d\s*(?:to|-|–|till?|until)\s*\d", Loose)))
                return Regex.Match(spanFor.Groups["w"].Value.Trim(), @"^(?<n>(?:\d+(?:\.\d+)?|an?|one|two|three|four|five|half\s+an)\s*(?:hours?|hrs?|h|min(?:ute)?s?)(?:\s+and\s+a\s+half)?)\s+(?<r>\S.*)$", Loose) is { Success: true } sizedFor ? $"add {spanFor.Groups["x"].Value.Trim()} {sizedFor.Groups["r"].Value.Trim()} for {sizedFor.Groups["n"].Value.Trim()}"
                    : $"add {spanFor.Groups["x"].Value.Trim()} {WkBareSpan.Replace(spanFor.Groups["w"].Value.Trim(), "from ${a} to ${b}", 1)}";
            if (WkByDayEn.Match(bare) is { Success: true } byDay && !AsksByForm(bare) && !ChangeAsked.IsMatch(bare) && !SaysWhen(byDay.Groups["x"].Value)) return $"add a task: {byDay.Groups["x"].Value.Trim()}, due {byDay.Groups["d"].Value.Trim()}";
            if (WkDoneWhenEn.IsMatch(bare) && CurrentFrame is not { Waiting: not "none" } && await OneToldAsync(3, ct).ConfigureAwait(false) is { } overWhen) return $"When does {overWhen} end?";
            if (WkInsteadOnEn.Match(bare) is { Success: true } insteadOn && await KindOneAsync(insteadOn.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } movesOn && (SaysDay("on " + insteadOn.Groups["d"].Value) || HourSaid.IsMatch(insteadOn.Groups["d"].Value))) return $"move {movesOn} to {insteadOn.Groups["d"].Value.Trim()}";
            if (WkOneMoreEn.Match(bare) is { Success: true } oneMore) return $"add a task: {oneMore.Groups["x"].Value.Trim()}";
            if (WkActuallyEn.Match(bare) is { Success: true } reallyAt && (SaysDay("on " + reallyAt.Groups["w"].Value) || HourSaid.IsMatch(reallyAt.Groups["w"].Value) || IntentFrame.AllTimes("at " + reallyAt.Groups["w"].Value).Count > 0) && await OneToldAsync(2, ct).ConfigureAwait(false) is not null) return $"make it {reallyAt.Groups["w"].Value.Trim()}";
            if (WkTimeLeftEn.IsMatch(bare) && await FocusAsync(3, ct).ConfigureAwait(false) is { } startsIn) return $"How long until {startsIn.Name}?";
            if (WkHowLateEn.Match(bare) is { Success: true } howLate && (Regex.IsMatch(howLate.Groups["x"].Value, "^(?:it|that|this)$", Loose) ? (await FocusAsync(3, ct).ConfigureAwait(false))?.Name : await KindOneAsync(howLate.Groups["x"].Value.Trim(), ct).ConfigureAwait(false)) is { } endsWhen) return $"When does {endsWhen} end?";
            if (WkMakeEndEn.Match(bare) is { Success: true } endsAt && await EndsAtAsync(endsAt.Groups["x"].Value.Trim(), endsAt.Groups["h"].Value.Trim(), true, ct).ConfigureAwait(false) is { } asLength) return asLength;
            if (WkMakeEndEn.Match(bare) is { Success: true } makeEnd) return $"{makeEnd.Groups["x"].Value.Trim()} ends at {makeEnd.Groups["h"].Value.Trim()}";
            if (WkTillEn.Match(bare) is { Success: true } tillThen && LastPut() is { Kind: "block" } tillIt) return $"{PlannerTools.SplitPlace(tillIt.Title).Title.Trim()} ends at {tillThen.Groups["h"].Value.Trim()}";
            if (WkWholeEn.Match(bare) is { Success: true } wholeDay && SaysDay("on " + wholeDay.Groups["d"].Value)) return $"Add it on {wholeDay.Groups["d"].Value.Trim()} {wholeDay.Groups["p"].Value.ToLowerInvariant()}.";
            if (WkAwayFromEn.Match(bare) is { Success: true } gone && SaysDay("on " + gone.Groups["d"].Value)) return $"add {gone.Groups["x"].Value.Trim()} from {gone.Groups["d"].Value.Trim()} to {gone.Groups["e"].Value.Trim()}";
            if (WkAwayOnEn.Match(bare) is { Success: true } goneOn && SaysDay("on " + goneOn.Groups["d"].Value) && !HourSaid.IsMatch(bare)) return $"add {goneOn.Groups["x"].Value.Trim()} on {goneOn.Groups["d"].Value.Trim()}, all day";
            if (WkManyEn.Match(bare) is { Success: true } many1) return $"how many {many1.Groups["k"].Value} are in {many1.Groups["c"].Value.Trim()}";
            if (WkTaskTooEn.Match(bare) is { Success: true } taskToo && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && FrameMessages.LedToDelete(_talkSoFar[^1].Answer) && (await OnlyTaskAsync(ct).ConfigureAwait(false) ?? null) is { } onlyTask) return $"delete {onlyTask}";
            if (WkWhichFirstEn.IsMatch(bare) && KindTalkedOf() is { } ofKind0 && await SeveralOfKindAsync(ofKind0, ct).ConfigureAwait(false)) return $"which week is the first {ofKind0}";
            if (WkInvitedEn.Match(bare) is { Success: true } invited) return $"add {invited.Groups["x"].Value.Trim()}";
            if (WkLeftEn.IsMatch(bare)) return "What is still to do?";
            if (WkExamsAheadEn.IsMatch(bare)) return "what exams do i have";
            if (WkFreeDayEn.Match(bare) is { Success: true } free) return $"when am i free{(free.Groups["p"].Success ? $" in the {free.Groups["p"].Value}" : string.Empty)} {(free.Groups["w"].Success ? free.Groups["w"].Value : _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && Regex.IsMatch(_talkSoFar[^1].Said, @"\bnext\s+week\b", Loose) ? "next week" : "in the next 7 days")}";
            if (WkKeepDayEn.Match(bare) is { Success: true } keepDay && SaysDay("on " + keepDay.Groups["d"].Value)) 
            {
                var freeOn = Regex.Replace(keepDay.Groups["d"].Value.Trim(), @"^on\s+|\s+(?:free|clear|open|empty)$", string.Empty, Loose);
                // "keep friday free", said on a Friday: the next one
                if (Regex.IsMatch(freeOn, "^(?:mon|tues|wednes|thurs|fri|satur|sun)day$", Loose) && OneDay(freeOn) is { } sameDay && sameDay.Date == FrameClock().Date) freeOn = sameDay.AddDays(7).ToString("d MMMM", CultureInfo.InvariantCulture);
                return Regex.Match(freeOn, @"\b(?:in\s+the\s+)?(?<p>morning|afternoon|evening|night)$", Loose) is { Success: true } partOf
                    ? $"add keep free on {freeOn[..partOf.Index].Trim()}, from {partOf.Groups["p"].Value.ToLowerInvariant() switch { "morning" => "8am to 12pm", "afternoon" => "12pm to 6pm", _ => "6pm to 10pm" }}"
                    : $"add keep free on {freeOn}, all day";
            }
            if (WkRoomNowEn.Match(bare) is { Success: true } room && await KindOneAsync(room.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } itsRoom) return $"Set the place of {itsRoom} to {room.Groups["p"].Value.Trim()}.";
            if (WkVisitEn.Match(bare) is { Success: true } visit) return $"add {visit.Groups["x"].Value.Trim()} {visit.Groups["v"].Value.Trim()} {visit.Groups["d"].Value.Trim()}";
            if (WkHandInEn.Match(bare) is { Success: true } dues && SaysDay("on " + dues.Groups["d1"].Value) && SaysDay("on " + dues.Groups["d2"].Value)) return $"{dues.Groups["a"].Value.Trim()} is due {dues.Groups["d1"].Value.Trim()} and {dues.Groups["b"].Value.Trim()} is due {dues.Groups["d2"].Value.Trim()}";
            if (WkAfterNameEn.Match(bare) is { Success: true } after && await OneThingAsync(after.Groups["n"].Value.Trim(), ct).ConfigureAwait(false) is { } first && await StandsNowAsync(first, null, _turnNo, ct).ConfigureAwait(false) is { } its && OneDay(after.Groups["d"].Value.Trim()) is { } on)
                return $"Add {after.Groups["x"].Value.Trim()} on {after.Groups["d"].Value.Trim()}{(on == its.Day.Date && (its.End ?? its.Start?.AddHours(1)) is { } over ? $" at {over:HH:mm}" : string.Empty)}.";
            if (WkTopicWhenEn.Match(bare) is { Success: true } topic && await TopicWeekAsync(topic.Groups["x"].Value.Trim(), text, ct).ConfigureAwait(false)) return $"Which week is {topic.Groups["x"].Value.Trim()}?";
            if (WkSameWayEn.Match(bare) is { Success: true } same && _lastAtOnce is not null) return $"{same.Groups["x"].Value.Trim()} too";
            if (WkFirstBlockEn.IsMatch(bare) && _turnNo - _planMadeAt <= 5) return "when is the first one";
            return null;
        }

        if (WkForgetNotZh.Match(bare) is { Success: true } keepZh) return RemindedOf("提醒我" + keepZh.Groups["x"].Value.Trim(), false) is var (toDoZh, toDoOnZh) ? $"加个任务：{toDoZh}，{DayText(toDoOnZh, false)}截止" : $"提醒我{keepZh.Groups["x"].Value.Trim()}";
        if (WkEndsWhenZh.IsMatch(bare) && await OneToldAsync(3, ct).ConfigureAwait(false) is { } endsZh) return $"{endsZh}几点结束？";
        if (WkSaysHourZh.Match(bare) is { Success: true } saysAt && (SaysDay(saysAt.Groups["w"].Value) || HourSaid.IsMatch(saysAt.Groups["w"].Value)) && OwnWords(saysAt.Groups["w"].Value, true).Length == 0 && await KindOneAsync(saysAt.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } saysOf) return $"{saysAt.Groups["x"].Value.Trim()}说改到{saysAt.Groups["w"].Value.Trim()}";
        if (WkEndToZh.Match(bare) is { Success: true } endsAtZh && await EndsAtAsync(endsAtZh.Groups["x"].Value.Trim(), endsAtZh.Groups["h"].Value.Trim(), false, ct).ConfigureAwait(false) is { } asLengthZh) return asLengthZh;
        if (WkEndToZh.Match(bare) is { Success: true } endTo) return $"{endTo.Groups["x"].Value.Trim()}{endTo.Groups["h"].Value.Trim()}结束";
        if (WkWeeklyZh.Match(bare) is { Success: true } weeklyZh && await KindOneAsync(weeklyZh.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } eachWeek) return $"{eachWeek}每周都加";
        if (WkActuallyZh.Match(bare) is { Success: true } reallyZh && (SaysDay(reallyZh.Groups["w"].Value) || HourSaid.IsMatch(reallyZh.Groups["w"].Value)) && OwnWords(reallyZh.Groups["w"].Value, true).Length == 0 && await OneToldAsync(2, ct).ConfigureAwait(false) is not null) return $"改到{reallyZh.Groups["w"].Value.Trim()}";
        if (WkThenAtZh.Match(bare) is { Success: true } thenAt && HourSaid.IsMatch(thenAt.Groups["w"].Value) && OwnWords(thenAt.Groups["w"].Value, true).Length == 0 && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: true, Card: null } toWork) return $"加个日程，{thenAt.Groups["w"].Value.Trim()}{(Regex.IsMatch(toWork.Name, "^[做写交还买洗取拿寄打改看读背练修订付缴发填报]") ? string.Empty : "做")}{toWork.Name}";
        if (WkCanGoZh.IsMatch(bare) && await FocusAsync(2, ct).ConfigureAwait(false) is { Task: false } goZh) return $"{goZh.Name}几点结束？";
        if (WkTillZh.Match(bare) is { Success: true } tillZh && LastPut() is { Kind: "block" }) return $"{tillZh.Groups["h"].Value.Trim()}结束";
        if (WkTagDueZh.Match(bare) is { Success: true } tagDue && SaysDay(tagDue.Groups["d"].Value) && await OneThingAsync(tagDue.Groups["x"].Value.Trim(), ct, tasks: true).ConfigureAwait(false) is { } dueThat) return $"{dueThat}{tagDue.Groups["d"].Value.Trim()}交吗";
        if (WkManyZh.Match(bare) is { Success: true } manyZh) return $"{manyZh.Groups["c"].Value.Trim()}有几次{manyZh.Groups["k"].Value}";
        if (WkWhichFirstZh.IsMatch(bare) && KindTalkedOf() is { } ofKindZh && await SeveralOfKindAsync(ofKindZh, ct).ConfigureAwait(false)) return $"第一次{ofKindZh}在第几周";
        if (WkBringZh.Match(bare) is { Success: true } bring && await SaidThingAsync(bring.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is [{ Task: false } bringTo]) return $"{PlannerTools.SplitPlace(bringTo.Title).Title.Trim()}的备注写：{bring.Groups["y"].Value.Trim()}";
        if (WkMeetWhoZh.Match(bare) is { Success: true } meetWho && !(await NamesThereAsync(ct).ConfigureAwait(false)).Contains(meetWho.Groups["who"].Value) && HourSaid.IsMatch(meetWho.Groups["w"].Value))
            return $"加个日程，{(SaysDay(meetWho.Groups["w"].Value) || (DayGoingOn() ?? DaySpokenOf()) is not { } dayOn ? string.Empty : DayText(dayOn, false))}{meetWho.Groups["w"].Value.Trim()}约{meetWho.Groups["who"].Value.Trim()}";
        if (WkInvitedZh.Match(bare) is { Success: true } invitedZh) return $"加个日程，{invitedZh.Groups["x"].Value.Trim()}";
        if (WkFreeDayZh.Match(bare) is { Success: true } freeZh) return $"{(freeZh.Groups["w"].Success ? freeZh.Groups["w"].Value : _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && Regex.IsMatch(_talkSoFar[^1].Said, "下个?(?:周|星期|礼拜)(?![一二三四五六日天])") ? "下周" : freeZh.Groups["p"].Success ? DayText(FrameClock().Date, false) + "到" + DayText(FrameClock().Date.AddDays(6), false) : "这几天")}{freeZh.Groups["p"].Value}什么时候有空";
        if (WkEndOfZh.Match(bare) is { Success: true } endOf) return $"{endOf.Groups["x"].Value.Trim()}{endOf.Groups["h"].Value.Trim()}结束";
        if (WkOtherNameZh.Match(bare) is { Success: true } other && !SaysWhen(other.Groups["y"].Value) && !HourSaid.IsMatch(other.Groups["y"].Value) && MinutesSaid(other.Groups["y"].Value) is null && !MeantLikePlace.IsMatch(other.Groups["y"].Value) && !Regex.IsMatch(other.Groups["y"].Value, @"\d|线[上下]|网上|全天|别的|其他|下|前|后")
            && await OneThingAsync(other.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } called) return $"把{called}的名字改成{other.Groups["y"].Value.Trim()}";
        if (WkInWeekZh.Match(bare) is { Success: true } inWeek) return $"{inWeek.Groups["k"].Value}在第{inWeek.Groups["n"].Value}周吗？";
        if (WkAfterNameZh.Match(bare) is { Success: true } afterZh && await OneThingAsync(afterZh.Groups["n"].Value.Trim(), ct).ConfigureAwait(false) is { } firstZh && await StandsNowAsync(firstZh, null, _turnNo, ct).ConfigureAwait(false) is { } itsZh && OneDay(afterZh.Groups["d"].Value.Trim()) is { } onZh)
            return $"加{afterZh.Groups["x"].Value.Trim()}，{DayText(onZh, false)}{(onZh == itsZh.Day.Date && (itsZh.End ?? itsZh.Start?.AddHours(1)) is { } overZh ? overZh.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty)}";
        if (WkTopicWhenZh.Match(bare) is { Success: true } topicZh && await TopicWeekAsync(topicZh.Groups["x"].Value.Trim(), text, ct).ConfigureAwait(false)) return $"{topicZh.Groups["x"].Value.Trim()}在第几周？";
        if (WkSameWayZh.Match(bare) is { Success: true } sameZh && _lastAtOnce is not null) return $"{sameZh.Groups["x"].Value.Trim()}也一样";
        if (WkFirstBlockZh.IsMatch(bare) && _turnNo - _planMadeAt <= 5) return "第一个是什么时候";
        return null;
    }

    /// <summary>"make the tutorial end at 3:30": how long it then is, so that nothing but its end changes; the half of the day is the first one after its start.</summary>
    private async Task<string?> EndsAtAsync(string words, string hour, bool english, CancellationToken ct)
    {
        if (await KindOneAsync(Regex.Replace(words, @"^(?:the|my|our)\s+", string.Empty, Loose), ct).ConfigureAwait(false) is not { } name || await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) is not { Start: { } starts, Card: null }) return null;
        if (IntentFrame.AllTimes(english ? "at " + hour : hour) is not [{ } said] || !TimeOnly.TryParse(said.Start, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)) return null;
        var (from, to) = (starts.ToTimeSpan(), at.ToTimeSpan());
        if (to <= from && said.AmPmUnclear && at.Hour < 12) to += TimeSpan.FromHours(12);
        var minutes = (int)(to - from).TotalMinutes;
        return minutes is < 5 or > 720 ? null : english ? $"make {name} {minutes} minutes long" : $"把{name}改成{minutes}分钟";
    }

    /// <summary>The entry that is spoken of: the one in focus, or the only one named in the last answers.</summary>
    private async Task<string?> OneToldAsync(int turns, CancellationToken ct)
    {
        if (await FocusAsync(turns, ct).ConfigureAwait(false) is { } focus) return focus.Task ? null : focus.Name;
        var names = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var (_, answer, _, _) in Enumerable.Reverse(_talkSoFar).TakeWhile(t => _turnNo - t.Turn <= turns))
            if (names.Where(n => n.Length > 1 && answer.Contains(FrameMessages.Shown(n), StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } there) return there is [var one] ? one : null;
        return null;
    }

    /// <summary>What the student wants to be reminded of and the day of it, when it is one day and no hour is said.</summary>
    private (string Does, DateTime On)? RemindedOf(string said, bool english)
    {
        if (said.Length > 90 || (english ? WkRemindEn : WkRemindZh).Match(said) is not { Success: true } m || WkRemindNot.IsMatch(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null || IntentFrame.AllTimes(said).Count > 0 || IntentFrame.SaysHalfOfDay(said) || MinutesSaid(said) is not null) return null;
        var today = FrameClock().Date;
        if (OneDay(said) is not { } on || on < today) return null;
        if (on == today && Regex.IsMatch(said, @"(?:周|星期|礼拜)[一二三四五六日天](?:之前|以前|前)|\bbefore\s+(?:mon|tues|wednes|thurs|fri|satur|sun)day\b", Loose)) on = on.AddDays(7);
        var x = $"{m.Groups["d"].Value} {m.Groups["x"].Value}".Trim();
        var does = IntentFrame.WithoutDatesAndTimes(IntentFrame.WithoutDayOnly(RelativeDates.SpelledOut(x, today)));
        does = english ? Regex.Replace(Regex.Replace(does, @"\s+", " ").Trim(' ', ',', '.'), @"^(?:to|on|by)\s+|\s+(?:on|by|for|this|next|the)$", string.Empty, Loose).Trim() : Regex.Replace(Regex.Replace(does, @"\s+", string.Empty).Trim('，', ',', '。'), "^(?:之前|以前|前(?!台|往|面|端|女|男))?(?:的|要|得|记得|去|在)*", string.Empty);
        // 「提醒我周五前决定选哪门课」 as a task of the form "add a task: …" was taken for a question
        return does.Length < (english ? 4 : 2) || SaysDay(does) || !english && Regex.IsMatch(does, "[哪谁几吗呢]|什么|多少|怎么") ? null : (does, on);
    }

    /// <summary>The only task that is open.</summary>
    private async Task<string?> OnlyTaskAsync(CancellationToken ct) => (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task).Select(a => a.Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one] ? one : null;

    /// <summary>The course plan has more than one part of that kind.</summary>
    private async Task<bool> SeveralOfKindAsync(string kind, CancellationToken ct) =>
        await CaPlanAsync(kind, ct).ConfigureAwait(false) is var (_, pages) && PlanTable.SharesIn(pages).Parts.Count(p => CaIs(p.Name, kind)) > 1;

    /// <summary>"quiz", 「小测」: the kind of part the question before was about.</summary>
    private string? KindTalkedOf() => _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 2 && PartOfCourse.Matches(_talkSoFar[^1].Said).Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var kind]
        ? kind.Any(SearchTerms.IsCjk) ? kind : Regex.Replace(kind.ToLowerInvariant(), "(?:(?<=quiz)zes|s)$", string.Empty) : null;

    /// <summary>"any gap between them where i can go to the bank", 「两件事中间有空吗」: between the two things that were just told, also when they are on two days.</summary>
    private async Task<ChatReply?> BetweenThemAsync(string message, bool english, CancellationToken ct)
    {
        if (!(english ? WkOfTwoEn : WkOfTwoZh).IsMatch(message)) return null;
        var told = string.Join("\n", _talkSoFar.Where(t => _turnNo - t.Turn <= 3).Select(t => t.Answer));
        var all = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && FxClock(FxHours.Match(a.Line).Groups["a"]) is not null).ToList();
        if (all.Where(a => told.Contains(a.Name, StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.From).ToList() is not [var a1, var b1]) return null;
        if (a1.At.Date.Date == b1.At.Date.Date && await GapAsync(a1.Name, b1.Name, english, ct).ConfigureAwait(false) is { } sameDay) return Program(message, FrameReply(sameDay), "worked");
        var over = a1.At.Date.Date + (FxClock(FxHours.Match(a1.Line).Groups["b"]) ?? FxClock(FxHours.Match(a1.Line).Groups["a"])!.Value.AddHours(1)).ToTimeSpan();
        var inside = all.Where(a => a != a1 && a != b1 && a.From >= over && a.From < b1.From).Select(a => a.Line).ToList();
        return Listed(message, FrameMessages.T388(over, b1.From, inside), [a1.Line, b1.Line, .. inside]);
    }

    private static readonly Regex
        WkRemindEn = new(@"^\W*(?:(?:please|pls|hey|and|also|ok(?:ay)?|then|so|can\s+you|could\s+you)[,\s]+)*(?:(?<d>(?:on\s+)?(?:next\s+|this\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today))[,\s]+)?remind\s+me\s+(?:(?<d>(?:on\s+)?(?:next\s+|this\s+)?(?:(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow))\s+)?to\s+(?<x>[^?\n]{4,70})$|^\W*(?!.*\b(?:exam|quiz|test|midterm|finals?|meeting|class|lecture|party|dinner|lunch|appointment|interview|match|game|birthday)\b)(?<x>[^?\n,]{4,70}?)\s*(?:\s[-–—]\s|[,;])\s*(?:so\s+|please\s+|pls\s+)?remind\s+me(?:\s+(?:please|pls))?$", Loose),
        WkRemindZh = new(@"^(?:请|麻烦|帮我|记得|那|再|也|还有|到时候?|[，,\s])*(?<d>(?:下?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号])(?:的时候)?)?(?:记得)?提醒(?:一下)?我(?:一下|一声)?(?<x>[^？?\n]{2,40})$", RegexOptions.CultureInvariant),
        WkRemindNot = new(@"\b(?:before|after|when|if|every|each|daily|weekly|until|earlier|early|about|again|both|days?\s+(?:before|ahead)|tonight|from|between)\b|之前|以前|之后|以后|前一天|前一晚|提前|每|如果|要是|的时候|到时|完了|再提醒|一下子|今晚|明晚|几次|还有|和.{1,8}都", Loose),
        WkHolidayEn = new(@"^\W*(?:(?:oh|so|but|hey)[,\s]+)*(?:mon|tues|wednes|thurs|fri|satur|sun)day\s+is\s+(?<h>[^,?]{4,24}?)(?:\s+right)?\s*,\s*(?<rest>(?=[^?]*\b(?:then|that\s+day|on\s+it)\b).{5,70})$", Loose),
        WkHolidayZh = new(@"^(?:那|对了|[，,\s])*(?:下?(?:周|星期)[一二三四五六日天]|\d{1,2}[日号])(?:就)?是(?<h>[^，,？?]{2,8}?)(?:节假日|假期|了|吧|啊)?[，,]\s*(?<rest>(?=.*(?:那天|当天)).{3,30})$", RegexOptions.CultureInvariant),
        WkSpanForEn = new(@"^\W*(?:(?:btw|and|so|ok(?:ay)?|please|pls|then|also|can\s+you|could\s+you)[,\s]+)*(?:put|block(?:\s+(?:off|out))?|reserve|keep|hold|set\s+aside|save|mark)\s+(?<w>[^,?]*?\d[^,?]*?)\s+for\s+(?:the\s+|my\s+|our\s+)?(?<x>[a-z][^,?]{2,60})$", Loose),
        WkBareSpan = new(@"(?<!\bfrom\s+)\b(?<a>\d{1,2}(?:[:.][0-5]\d)?(?:\s*[ap]\.?m)?)\s*(?:to|-|–|till?|until)\s*(?<b>\d{1,2}(?:[:.][0-5]\d)?(?:\s*[ap]\.?m)?)\b", Loose),
        WkNextAskEn = new(@"^\W*(?:(?:and|so|then)\s+)*(?:what['’]?s|what\s+is|what\s+comes|what)\s+(?:next|(?:up\s+)?next|after\s+(?:that|it)|left|now)(?:\s+(?:up|then|for\s+me|on\s+my\s+list))*\W*$", Loose),
        WkNextAskZh = new(@"^(?:那|然后|[，,\s])*(?:接下来|后面|之后|下一?个|再后面|然后|剩下)(?:的|还)?(?:呢|是(?:什么|啥)|做(?:什么|啥)|(?:有|剩)?(?:什么|啥)|该做(?:什么|啥)|(?:还)?有(?:什么|啥))?(?:呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkDoneWhenEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|wait|then)[,\s]+)*(?:when|what\s+time)\s+(?:(?:will|would|are|am|is)\s+)(?:we|i|it|that|this)\s+(?:be\s+)?(?:done|over|finished|out|(?<=be\s+)free|free(?=\s+then))(?:\s+(?:then|with\s+(?:it|that)))?\W*$|^\W*(?:(?:and|so|ok(?:ay)?|wait|then)[,\s]+)*(?:when|what\s+time)\s+(?:does|do|will)\s+(?:we|i|it|that|this)\s+(?:end|finish|get\s+out)(?:\s+(?:then|again|exactly|anyway))?\W*$", Loose),
        WkOverWhenZh = new(@"^(?:那么?|所以|[，,\s])*(?:我|它|这个|那个|会)?(?:几点|什么时候|啥时候)(?:能|可以|会|才能|才)?(?:完|结束|搞定|散|散场|出来|完事)(?:啊|呢|呀)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkHolidayOnEn = new(@"^\W*(?:(?:oh|so|but|hey|and)[,\s]+)*(?<h>[^,?]{4,24}?)\s+is\s+(?:on\s+)?(?:a\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day(?:\s+right)?\s*,\s*(?<rest>(?=[^?]*\b(?:then|that\s+day|on\s+it)\b).{5,70}|(?:is\s+)?(?:there\s+)?any(?:thing|\s+\w+)(?:\s+(?:booked|planned|on|scheduled|going\s+on|in\s+my\s+calendar))+\s*\?*)$", Loose),
        WkAgainEn = new(@"^\W*(?:(?:and|then|ok(?:ay)?|also)[,\s]+)*(?:(?:the\s+)?same(?:\s+(?:again|thing|way))?|again|just\s+like\s+that|exactly\s+like\s+that)[,\s]+(?:for\s+|on\s+)?(?<d>(?:next\s+|this\s+)?[a-z]+day|tomorrow|tmrw?|the\s+\d{1,2}(?:st|nd|rd|th)|\d{1,2}\s+[a-z]{3,9}|[a-z]{3,9}\s+\d{1,2})(?:[,\s]+(?:(?:the\s+)?same\s+(?:way|time|again|hours?)|again|too|as\s+well|please|pls))*\W*$", Loose),
        WkAgainZh = new(@"^(?:那|再|也|然后|[，,\s])*(?<d>明天|后天|(?:下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号])(?:也|再)?(?:来一?[次个场遍]|一样|照样|同样)(?:的)?(?:时间)?(?:来一?[次个场遍])?[吧啊哦]?\W*$", RegexOptions.CultureInvariant),
        WkGotItZh = new(@"^(?:另外|终于|总算|对了|还有|[，,\s])*(?:约|订|抢|排|定)(?:到|好|上)(?:了)?(?<x>[^，,。？?]{2,14}?)了[，,\s]+(?<w>[^，,。？?]{2,20})\W*$", RegexOptions.CultureInvariant),
        WkInsteadOnEn = new(@"^\W*(?:(?:so|ok(?:ay)?|hey|actually)[,\s]+)*(?:(?:can|could|shall|should|may)\s+(?:we|i|you)|let['’]?s|i\s+want\s+to|we\s+should)\s+(?:do|have|put|hold)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,?]{3,40}?)\s+(?:on\s+|at\s+)?(?<d>(?:next\s+|this\s+)?(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*|tomorrow|today|tonight|the\s+\d{1,2}(?:st|nd|rd|th)|\d{1,2}(?:[:.]\d{2})?\s*[ap]\.?m)\s+(?:instead|rather)\W*$", Loose),
        WkOneMoreEn = new(@"^\W*(?:(?:and|also|oh|ok(?:ay)?)[,\s]+)*(?:add\s+)?(?:one\s+more|another(?:\s+one)?|one\s+more\s+(?:thing|task)|(?:the\s+)?next\s+(?:one|task|thing))\s*:\s*(?<x>[^\n]{4,60})$", Loose),
        WkActuallyEn = new(@"^\W*(?:(?:oh|wait|sorry|no|hmm+)[,\s]+)*(?:actually[,\s]+(?:it['’]?s|its|it\s+is)|(?:it['’]?s|its|it\s+is)\s+(?:actually|really))\s+(?:at\s+|on\s+)?(?<w>[^,?]{1,30}?)\W*$", Loose),
        WkSaysHourZh = new(@"^(?:刚才|刚刚?|[，,\s])*(?<x>[^，,。？?说]{2,8}?)(?:那边|那里|那儿|方面|的人)(?:刚|来电|打电话)*说(?:是|要|在)?(?<w>[^，,。？?]{2,14}?)(?:了|的)?$", RegexOptions.CultureInvariant),
        WkEndToZh = new(@"^(?:把|将)(?<x>[^，,。？?]{2,20}?)的?结束(?:时间)?(?:改|推迟|延|挪|调)(?:到|成|为|至)(?<h>[^，,。？?]{2,12})$", RegexOptions.CultureInvariant),
        WkWeeklyZh = new(@"^(?:把|将)?(?<x>[^，,。？?]{2,16}?)(?:改成|改为|变成|设成|弄成)(?:每(?:周|个?星期|个?礼拜))(?:都有|一次|都来|重复|固定)?$", RegexOptions.CultureInvariant),
        WkActuallyZh = new(@"^(?:对了|哦|不对|等等|啊|不|[，,\s])*(?:其实|应该|好像|原来|说错了|记错了|搞错了|看错了)[，,\s]*(?:应该|其实)?(?:是|在|改到|改成)?(?<w>[^，,。？?]{2,14}?)(?:吧|才对|啊|的|来着)?$", RegexOptions.CultureInvariant),
        WkThenAtZh = new(@"^(?:那|就|好|行|[，,\s])+(?<w>[^，,。？?]{2,12}?)(?:吧|弄|做|写|搞|去)+$", RegexOptions.CultureInvariant),
        WkRowAllDayEn = new(@"^(?<d>add\s+.{2,40}?\s+from\s+.{3,22}?\s+to\s+.{3,22}?)\s*,\s*all\s+day$", Loose),
        WkIfClashZh = new(@"^(?:那|如果|要是|[，,\s])*(?:把|将)?(?<x>[^，,。？?]{2,12}?)(?:放|挪|改|移|换|调)(?:到|在|成)?(?<w>[^，,。？?]{3,14}?)(?:的话)?[，,]?(?:会不会|会|有没有|有)?(?:跟别的|和别的|跟其他|撞|冲突)+(?:吗|么|不|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkTimeLeftEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|wait)[,\s]+)*how\s+(?:much\s+time|long)\s+(?:do\s+i\s+(?:still\s+)?have|have\s+i\s+got|is\s+there|is\s+left)\s+(?:left\s+)?(?:before|until|till?)\s+(?:it|that|then|this)(?:\s+(?:starts?|begins?|is))?\W*$", Loose),
        WkHowLateEn = new(@"^\W*(?:(?:wait|so|and|ok(?:ay)?|hmm+|oh|but)[,\s]+)*how\s+late\s+(?:does|will|is|would)\s+(?<x>it|that|this|(?:the|my|our)\s+[\w ]{2,30}?)\s+(?:end|finish|go|run|be|last|over)(?:\s+(?:on|till|until|to))?(?:\s+then)?\W*$", Loose),
        WkMakeEndEn = new(@"^(?:please\s+)?(?:make|let|have)\s+(?<x>[^,?]{2,60}?)\s+(?:end|finish|stop)\s+(?:at|by)\s+(?<h>\d[^,?]{0,8})$", Loose),
        WkTillEn = new(@"^\W*(?:(?:and|so|but|well)[,\s]+)*(?:it|that|this|we|i)(?:['’]?ll|\s+will|\s+might|\s+should|\s+could|\s+may)?\s+(?:probably\s+|prob\s+|maybe\s+|likely\s+)?(?:be\s+there|go|run|last|take|stay)(?:\s+(?:on|there|out))?\s+(?:till?|until|to)\s+(?<h>(?:about\s+|around\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\W*$", Loose),
        WkWholeEn = new(@"^\W*(?:(?:ok(?:ay)?|so|then)[,\s]+)*(?<d>(?:next\s+|this\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|the\s+\d{1,2}(?:st|nd|rd|th))(?:\s+then)?\s*,\s*(?:the\s+)?(?:whole|entire|all)\s+(?<p>morning|afternoon|evening|day)\W*$", Loose),
        WkAwayFromEn = new(@"^\W*(?:(?:and|also|btw|so|hey|oh)[,\s]+)*(?:i['’]m|i\s+am|i['’]ll\s+be|i\s+will\s+be|we['’]re|we\s+are|we['’]ll\s+be)\s+(?<x>away|out\s+of\s+town|on\s+(?:holiday|leave|vacation|a\s+trip)|travell?ing|abroad|gone|overseas)\s+(?:from\s+)?(?<d>[a-z0-9][^,?]{2,22}?)\s+(?:to|till|until|through)\s+(?<e>[a-z0-9][^,?]{2,22})$", Loose),
        WkAwayOnEn = new(@"^\W*(?:(?:and|also|btw|so|hey|oh)[,\s]+)*(?:i['’]m|i\s+am|i['’]ll\s+be|i\s+will\s+be|we['’]re|we\s+are)\s+(?<x>away|out\s+of\s+town|on\s+(?:holiday|leave|vacation)|abroad|gone|overseas)\s+(?:on\s+)?(?<d>(?:the\s+)?[a-z0-9][^,?]{2,20})$", Loose),
        WkManyEn = new(@"^\W*(?:are|is)\s+there\s+(?:a\s+lot\s+of|lots\s+of|many)\s+(?<k>quizzes|tests|exams|assignments)\s+(?:in|for)\s+(?<c>[^?]{3,40}?)\W*$", Loose),
        WkManyZh = new(@"^(?<c>[A-Za-z]{2,4}\s?\d{3}[^，,？?]{0,6}?|这门课|)(?:的)?(?:平时|一共|总共|这学期)*(?<k>小测|测验|考试|作业|小考)(?:多不多|多吗|多么|很多吗|是不是很多)[？?\s]*$", RegexOptions.CultureInvariant),
        WkTaskTooEn = new(@"^\W*(?:and\s+)?the\s+(?:task|to-?do)\s+(?:too|as\s+well|also)\W*$", Loose),
        WkWhichFirstEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:which|what)(?:\s+one)?\s+(?:is|comes|will\s+be|do\s+i\s+have)\s+(?:first|earliest|soonest)\W*$", Loose),
        WkWhichFirstZh = new(@"^(?:那|[，,\s])*(?:哪(?:个|次|场|门)(?:最?先|在前)(?:考|交|来)?|(?:最?先|先)(?:考|交)哪(?:个|次|场|门)?)[呢啊？?\s]*$", RegexOptions.CultureInvariant),
        WkEndsWhenZh = new(@"^(?:那|大概|[，,\s])*几点(?:能|会|可以|要|才)*(?:结束|完事?|散(?:会|场)?|下课|放学|搞完|完)(?:呢|啊)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkCanGoZh = new(@"^(?:那|这么说|所以|[，,\s])*我?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|多)?(?:就|之后|以后)?(?:能|可以)(?:走|回家|下班|溜|撤|离开)了?(?:吧|吗|么|对吧|是吧)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkTillZh = new(@"^(?:估计|大概|可能|应该|预计|看样子|我们|得|要|会|能|[，,\s])*(?:吃|开|聊|上|打|看|玩|学|写|弄|排|忙|练|待|逛|唱|搞)到(?<h>(?:上午|下午|晚上|中午|早上|傍晚|凌晨)?(?:\d{1,2}(?:[:：]\d{2}|点(?:半|\d{1,2}分?)?)|[一二两三四五六七八九十]{1,3}点(?:半)?))(?:左右|的样子|才?(?:能)?(?:结束|完))?$", RegexOptions.CultureInvariant),
        WkTagDueZh = new(@"^(?:那|对了|[，,\s])*(?<x>[^，,。？?]{2,14}?)(?:是|就)?(?<d>今天|明天|后天|大后天|下?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[日号]|\d{1,2}[日号])(?:也|就|都)*(?:得|要|该|必须|截止)*(?:交|还|截止|到期)(?:的)?(?:是吧|对吧|是不是|没错吧|对不对|对么|对吗)[？?\s]*$", RegexOptions.CultureInvariant),
        WkBringZh = new(@"^(?:对了|哦|[，,\s])*(?<x>[^，,。？?]{2,12}?)(?:的时候|那天|时)?(?:要|得|记得|需要|必须)(?<y>(?:带|拿|穿)(?!.*(?:什么|啥|哪|多少|几|谁|吗|么))[^，,。？?]{1,16}?)(?:哈|啊|哦|呀|吧|的)?$", RegexOptions.CultureInvariant),
        WkMeetWhoZh = new(@"^(?:那|就|行|好|[，,\s])*把(?<who>[^，,。？?\s]{1,4}?)约(?:在|到)(?<w>[^，,。？?]{2,14})$", RegexOptions.CultureInvariant),
        WkOfTwoEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|is|there|do|i|have|got|any|a|some|much|free|enough)[,\s]+)*(?:gap|time|room|space|break|window)\s+(?:in\s+)?between\s+(?:them|those(?:\s+two)?|these(?:\s+two)?|the\s+two(?:\s+of\s+them)?|both)\b.{0,60}$", Loose),
        WkOfTwoZh = new(@"^(?:那|这|[，,\s])*(?:两|2|二)(?:件事|个|天|场|节|条|者)?(?:中间|之间|当中)(?:还|有|能)*(?:有没有|没有|有)?(?:空|时间|空档|空隙|间隔)?.{0,20}$", RegexOptions.CultureInvariant);

    private DateTime? OneDay(string words) => ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, FrameClock().Date), FrameClock().Date), FrameClock().Date).Select(d => d.Date.Date).Distinct().ToList() is [var one] ? one : null;

    /// <summary>"the meeting", 「开会」, "class": the one thing of that kind, or the one that is called something like it.</summary>
    private async Task<string?> KindOneAsync(string words, CancellationToken ct)
    {
        if (await OneThingAsync(words, ct).ConfigureAwait(false) is { } called) return called;
        // "group meeting presentation" is neither the meeting nor the report that is there: two kinds are named
        if (LastKind(words) is not { } kind || KindNouns.Count(k => k.Said.IsMatch(words)) > 1) return null;
        var names = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task || kind == "work").Select(a => PlannerTools.SplitPlace(a.Title).Title.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Where(n => LastKind(n) == kind).ToList();
        return names is [var only] && SameSort(words, only) ? only : null;
    }

    // "the presentation" is not the lab report, "the quiz" is not the final, "the project meeting" is not the group meeting: the same noun or the word for all of them, and nothing beside it that the name does not have
    private static bool SameSort(string words, string name)
    {
        var said = KindNouns.SelectMany(k => k.Said.Matches(words)).OrderBy(m => m.Index + m.Length).Last();
        static string Bare(string w) => Regex.Replace(w.ToLowerInvariant(), "(?<=[a-z]{3})s$", string.Empty);
        if (!name.Contains(Bare(said.Value), StringComparison.OrdinalIgnoreCase) && !WholeKind.IsMatch(said.Value) && !Kin.Any(k => k.Any(w => KinHas(said.Value, w)) && k.Any(w => KinHas(name, w)))) return false;
        var beside = words.Remove(said.Index, said.Length);
        return beside.Any(SearchTerms.IsCjk)
            ? KindBesideZh.Replace(beside, string.Empty).All(c => !SearchTerms.IsCjk(c) || name.Contains(c))
            : Regex.Matches(beside, "[A-Za-z]{3,}").All(w => KindBesideEn.IsMatch(w.Value) || name.Contains(Bare(w.Value), StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Regex
        WholeKind = new(@"^(?:assignments?|homework|exams?|meetings?|discussions?|class(?:es)?|作业|考试|会|课)$", Loose),
        KindBesideEn = new(@"^(?:the|and|for|our|your|his|her|their|that|this|those|these|next|last|big|small|only|same|whole|entire|new|old|other|upcoming|today|tomorrow|one|time|date|day|hour|deadline|due|will|does|did|has|was|are|when|what|how|long|much|until|before|after|from|with)$", Loose),
        KindBesideZh = new("[我们你的那这个次场节门份篇项下上周星期一二三四五六日天今明后晚早午要开交到在是就还都也了吗呢吧啊]", RegexOptions.CultureInvariant);

    /// <summary>What kind of thing a name is: its last noun tells, "Project meeting" is a meeting.</summary>
    private static string? LastKind(string text) => KindNouns.SelectMany(k => k.Said.Matches(text).Select(m => (k.What, End: m.Index + m.Length))).OrderBy(x => x.End).Select(x => x.What).LastOrDefault();

    /// <summary>The topic stands in a week of a course plan.</summary>
    private async Task<bool> TopicWeekAsync(string topic, string message, CancellationToken ct) =>
        topic.Length is > 1 and < 40 && await CaPlanAsync(message, ct).ConfigureAwait(false) is var (_, pages) && PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, topic), pages).Any();

    private static readonly Regex
        WkMeantLongEn = new(@"^\W*(?:(?:sorry|oh|no|wait|oops|actually|ah)[,\s]+)*(?:i\s+)?(?:meant|mean|only|just)\s+(?<l>(?:half\s+an|an?|one|two|three|\d{1,3})\s*(?:hours?|hrs?|minutes?|mins?)(?:\s+and\s+a\s+half)?)\W*$", Loose),
        WkMeantLongZh = new(@"^(?:不对|不是|哦|啊|等等|错了|抱歉|[，,\s])*(?:我说的是|我是说|我的意思是|是|只要?|就)(?<l>[\d一两二三四五六七八九十半]+个?半?(?:小时|钟头|分钟|刻钟)半?)[。！!\s]*$", RegexOptions.CultureInvariant),
        WkForgetNotEn = new(@"^\W*(?:(?:please|pls|and|also|ok(?:ay)?)[,\s]+)*(?:don['’]?t|do\s+not)\s+let\s+me\s+forget\s+(?:about\s+)?(?<to>to\s+)?(?<x>[^?\n]{3,70})$", Loose),
        WkForgetNotZh = new(@"^(?:千万|记得|请|帮我|[，,\s])*别让我(?:忘|忘了|忘记)(?:了|记)?(?:要|去)?[，,\s]*(?<x>[^？?\n]{3,40})$", RegexOptions.CultureInvariant),
        WkInvitedEn = new(@"^\W*(?:(?:i|we)\s+)?(?:(?:got|was|were|am|are|have\s+been|has\s+been|been)\s+|(?:i['’]m|i['’]ve\s+been|we['’]re)\s+)?(?:just\s+)?invited\s+(?:me\s+)?to\s+(?:a|an|the|my)?\s*(?<x>[^?\n]{4,90})$", Loose),
        WkInvitedZh = new(@"^(?:我)?(?:被|受到?|收到)?(?:邀请|请)(?:函|我)?(?:去|来|参加|去参加)+(?<x>[^？?\n]{3,40})$", RegexOptions.CultureInvariant),
        WkLeftEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|is\s+there|do\s+i\s+have)[,\s]+)*(?:anything|something|what(?:['’]?s|\s+is)?)\s+(?:is\s+)?(?:still\s+)?(?:left|else)\s+(?:for\s+me\s+)?to\s+(?:do|finish|complete|hand\s+in|submit|get\s+done)\W*$|^\W*(?:(?:so|and|wait)[,\s]+)*(?:did|have)\s+i\s+(?:finish|finished|do|done|complete|completed)\s+(?:everything|it\s+all|all\s+of\s+it)(?:\s+(?:for\s+)?(?:this\s+week|today))?\W*$", Loose),
        WkExamsAheadEn = new(@"^(?:which|what)\s+(?:exams?|tests?)\s+(?:are|is)\s+(?:ahead|coming(?:\s+up)?|left|next)\W*$", Loose),
        WkFreeDayEn = new(@"^(?:and\s+|so\s+)?(?:which|what)\s+days?\s+(?:is|are|am\s+i)\s+(?:completely\s+|totally\s+|fully\s+|all\s+)?(?:free|empty|open|clear)(?:\s+in\s+the\s+(?<p>morning|afternoon|evening)s?)?(?:\s+(?<w>this\s+week|next\s+week))?\W*$|^when\s+am\s+i\s+free\s+in\s+the\s+(?<p>morning|afternoon|evening)s?\W*$", Loose),
        WkFreeDayZh = new(@"^(?:那|我|[，,\s])*(?<w>这周|下周|本周|这几天|最近)?(?:我)?(?:哪|那)(?:一)?天(?<p>早上|上午|中午|下午|晚上)?(?:完全|整天|全天|都|是)?(?:没有安排|没安排|没事|空着?|有空|是空的)(?:的)?[呢啊？?\s]*$", RegexOptions.CultureInvariant),
        WkKeepDayEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|and|ok(?:ay)?)[,\s]+)*(?:(?:don['’]?t|do\s+not)\s+(?:put|plan|schedule|add|book|give\s+me)\s+(?:me\s+)?(?:anything|any\s*thing|stuff|things|plans)\s+(?:in\s+)?(?<d>(?:on\s+|for\s+)?(?:the\s+)?[a-z0-9][\w ]{2,20}?)|(?:keep|leave|block)\s+(?<d>(?:this\s+|next\s+|the\s+)?[a-z0-9][\w ]{2,20}?)\s+(?:free|empty|clear|open|off|for\s+me|for\s+myself))\W*$", Loose),
        WkRoomNowEn = new(@"^\W*(?:(?:note|remember|btw|fyi|oh|hey|also)[,\s]+)*(?:that\s+)?(?:the\s+|my\s+|our\s+)?(?<x>[a-z][\w ]{2,30}?)\s+(?:room|venue|place|location)\s+(?:has\s+|got\s+|was\s+|is\s+)?(?:changed|moved|switched|now)\s+(?:to\s+|in\s+|at\s+)?(?<p>[\w][\w .-]{1,30})$", Loose),
        WkVisitEn = new(@"^\W*(?:(?:and|also|btw|so)[,\s]+)*(?:my\s+|our\s+)(?<x>[a-z][\w ]{2,24}?)\s+(?:are|is|will\s+be)\s+(?<v>in\s+town|here|visiting(?:\s+(?:me|us))?|staying(?:\s+with\s+(?:me|us))?|over)\s+(?<d>from\s+.{3,30}?\s+(?:to|till|until)\s+.{3,30})$", Loose),
        WkHandInEn = new(@"^\W*(?:i|we)\s+(?:have\s+to|need\s+to|must|gotta|got\s+to)\s+(?:hand\s+in|submit|turn\s+in)\s+(?:two|2|a\s+couple\s+of)\s+\w+(?:\s+(?:this|next)\s+week)?\s*[,:-]\s*(?<a>(?:the\s+|my\s+)?[^,]{3,40}?)\s+(?:on|by)\s+(?<d1>[a-z0-9][\w ]{2,20}?)\s*(?:,\s*)?and\s+(?<b>(?:the\s+|my\s+)?[^,]{3,40}?)\s+(?:on|by)\s+(?<d2>[a-z0-9][\w ]{2,20})$", Loose),
        WkAfterNameEn = new(@"^add\s+(?<x>[^,]{2,40}?)\s+on\s+(?<d>[^,]{3,24}?)\s+(?:right\s+)?after\s+(?:the\s+|my\s+)?(?<n>[^,]{3,50})$", Loose),
        WkAfterNameZh = new(@"^加(?:一个)?(?<x>[^，,]{2,14}?)[，,]\s*(?<d>[^，,]{2,14}?)[，,]\s*在(?<n>[^，,]{2,14}?)(?:之后|后面|以后|完)$", RegexOptions.CultureInvariant),
        WkTopicWhenEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:when|which\s+week)\s+(?:are|do|will|did|is)\s+(?:we|he|she|they|the\s+class)\s+(?:be\s+)?(?:going\s+to\s+)?(?:doing|do|cover(?:ing|ed)?|learn(?:ing)?|study(?:ing)?|teach(?:ing)?|start(?:ing)?|getting\s+to|get\s+to)\s+(?:the\s+)?(?<x>[^?]{2,40}?)\W*$", Loose),
        WkTopicWhenZh = new(@"^(?:那|我们?|老师|[，,\s])*(?:什么时候|哪周|哪一周|第几周|几时)(?:会|才|要|开始)?(?:讲|学|上|教)(?:到)?(?<x>[^，,？?]{2,14}?)[呢啊？?\s]*$", RegexOptions.CultureInvariant),
        WkEndOfZh = new(@"^(?:把|将)(?<x>[^，,]{2,20}?)改(?:成|为|到)[开吃上打看学练玩做待聊睡弄忙排写考谈坐]到(?<h>(?:上午|下午|晚上|中午|早上|傍晚|凌晨)?(?:\d{1,2}(?:[:：]\d{2}|点(?:半|\d{1,2}分?)?)|[一二两三四五六七八九十]{1,3}点(?:半|[一二三四五六七八九十]{1,3}分?)?))$", RegexOptions.CultureInvariant),
        WkOtherNameZh = new(@"^(?:把|将)?(?<x>[^，,的]{2,14}?)改(?:成|为)(?<y>[^，,。？?]{2,12})$", RegexOptions.CultureInvariant),
        WkInWeekZh = new(@"^第\s*(?<n>[\d一二三四五六七八九十]{1,3})\s*周有(?:没有)?(?<k>小测|考试|测验|期中考?试?|期末考?试?|作业|实验)[吗么]?[？?\s]*$", RegexOptions.CultureInvariant),
        WkSameWayEn = new(@"^move\s+(?<x>.+?)\s+the\s+same\s+way$", Loose),
        WkSameWayZh = new(@"^把(?<x>.+?)也?(?:一样|同样)(?:地)?(?:改|挪|移)(?:一下)?$", RegexOptions.CultureInvariant),
        WkFirstBlockEn = new(@"^when\s+is\s+the\s+first\s+(?:block|session|slot)\s+of\s+the\s+(?:study\s+)?plan\W*$", Loose),
        WkFirstBlockZh = new(@"^(?:学习)?计划(?:里)?的?第一(?:个|段|次)(?:时间段|时间|时段|安排)?(?:是|在)?(?:什么时候|哪天|几点)[？?\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        WkAwayEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|wait)[,\s]+)*how\s+(?:long|many\s+(?:days|nights))\s+(?:am|will|are|do)\s+(?:i|we)\s+(?:be\s+|stay\s+)?(?:away|gone|there|out|off|stay(?:ing)?)(?:\s+(?:for|in\s+all|then|in\s+total))?\W*$", Loose),
        WkAwayZh = new(@"^(?:那|所以|这么说|[，,\s])*(?:我|我们)?(?:一共|总共|这趟|这次)?(?:要|会)?(?:去|离开|出门|出去|走|待|呆|在外面?|不在)(?:一共)?(?:多久|几天|多少天|多长时间)(?:啊|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkComesBack = new(@"\bback\b|\breturn(?:ing)?\b|\bhome\b|回来|返程|回程|返回|回学校|回宿舍|回校", Loose),
        WkGoesOff = new(@"\b(?:bus|train|flight|fly|flying|trip|travel|ferry|drive|going|go|leave|leaving|visit|away)\b|车|飞|机票|船|去|回老家|旅|出发|出差|玩", Loose),
        WkWhomEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|then|but|well)[,\s]+)*who(?:m)?\s+(?:do|should|can|could|would)\s+i\s+(?:ask|email|contact|talk\s+to|write\s+to)(?:\s+(?:then|now|about\s+(?:it|that|this)))*\W*$", Loose),
        WkWhomZh = new(@"^(?:那|所以|[，,\s])*(?:我)?(?:该|要|应该|得|可以|能)?(?:去)?(?:问|找|联系)(?:谁|哪位|哪个老师|哪位老师)(?:呢|啊|好)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkBothWrongEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?)[,\s]+)*(?:(?:what['’]?s|whats|what\s+is|how\s+much(?:\s+is)?)\s+left|(?:what|how\s+much)\s+can\s+i\s+still\s+(?:get|have))\s+if\s+(?:they\s+)?(?:i\s+(?:fail|flop|bomb|mess\s+up)\s+)?both(?:\s+of\s+them)?(?:\s+(?:go(?:es)?\s+(?:wrong|bad(?:ly)?)|flop|fail|bomb|tank))?\W*$", Loose),
        WkBothWrongZh = new(@"^(?:那|要是|如果|[，,\s])*(?:两个|这两个|两次|都|俩)(?:都)?(?:考)?(?:砸|挂|考砸|没考好|不及格|没了|0分|零分)(?:了)?(?:的话)?[，,\s]*(?:那|我)?(?:还)?(?:能)?(?:剩|拿|有)(?:下)?(?:多少|几)分?\W*$", RegexOptions.CultureInvariant),
        WkPartLine = new(@"-\s*(?<n>[^:：\n%]{2,30}?)\s*[:：]\s*\d{1,3}(?:\.\d)?\s*%", Loose),
        WkBlockOnIt = new(@"^(?:(?:ok(?:ay)?|so|then|please|pls)[,\s]+)*(?:block|keep|save|reserve|set\s+aside)\s+(?:out\s+)?(?<w>(?:(?:from|at)\s+)?\d[^,.?]{2,40}?)\s+(?:on|for|to\s+(?:do|work\s+on))\s+(?:that|it|this)\W*$", Loose),
        WkHourOfEn = new(@"^\W*(?:(?:ok(?:ay)?|so|then|please|pls|can\s+you|could\s+you)[,\s]+)*(?:move|change|push|shift|put|switch|set)\s+(?:the\s+|my\s+|our\s+)?(?<x>[^,.?!\d]{3,40}?)\s+to\s+(?<h>(?:1[0-2]|[1-9])(?:[:.][0-5]\d)?)(?:\s+(?:instead|please|pls|then))*\W*$", Loose),
        WkHourOfZh = new(@"^(?:那|就|好|帮我|请|麻烦|[，,\s])*(?:把|将)(?<x>[^，,。？?！!]{2,16}?)(?:改|挪|换|调|推|移)(?:到|成|为|至)(?<h>" + BareHourZh + @")(?:吧|好了|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        WkInsteadEn = new(@"^\W*(?:(?:oh|no|wait|sorry|but|so|hey|ok(?:ay)?|actually)[,\s]+)*(?:he|she|they|we|i|[a-z]{2,12})\s+(?:can['’]?t|cannot|can\s+not|couldn['’]?t)\s+(?:do|make|come)\s+(?:it\s+)?(?:at\s+|on\s+)?(?:\d{1,2}(?:[:.]\d\d)?(?:\s*[ap]m)?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)[,;.\s]+(?:(?:but|so|how\s+about|make\s+it|maybe|can\s+do)\s+)*(?<h>\d{1,2}(?:[:.]\d\d)?(?:\s*[ap]m)?|(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:\s+(?:instead|is\s+(?:ok|fine|better)|works(?:\s+better)?|then|please|pls))*\W*$", Loose),
        WkBareDay = new(@"(?<![月\d第])(?<d>\d{1,2})[号日](?!线|楼|房|馆|门|院|机|台|桌)", RegexOptions.CultureInvariant),
        WkInItTooEn = new(@"^\W*(?:(?:wait|but|hey|so|oh|hmm+)[,\s]+)*(?:isn['’]?t|is|wasn['’]?t)\s+there\s+(?:also\s+|not\s+)?an?\s+(?<k>quiz|test|mid-?\s?term|assignment|exam|final|project|presentation)(?:\s+(?:then|that\s+week|too|as\s+well|in\s+it|due))*\W*$", Loose),
        WkInItTooZh = new(@"^(?:等等?|诶|欸|咦|那|哦|[，,\s])*(?:不是|难道|是不是)?(?:说)?(?:也|还|那周)?(?:也|还)?有(?:个|一次)?(?<k>小测|测验|期中考?|期末考?|考试|作业|项目|报告|演讲)(?:要交)?(?:吗|么|吧|的吗)[？?。\s]*$", RegexOptions.CultureInvariant),
        WkEndsEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:(?:my|the|our)\s+)?(?:shift|class|work|lecture|lab|exam|game|match|practice|training|tutorial|job|flight|bus|train|school|uni|seminar|rehearsal|(?:i\s+(?:finish|end|get\s+off)(?:\s+(?:work|class|school|uni))?)|i['’]?m\s+(?:done|off|finished)(?:\s+(?:with\s+)?(?:work|class|school))?)\s+(?:(?:ends|finishes|is\s+over|is\s+done|stops)\s+)?(?:at\s+)?(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s+(?:on\s+)?(?<d>(?:next\s+|this\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day|today|tomorrow)[,.;\s]+(?:and\s+|so\s+)?(?:what['’]?s?(?:\s+is|\s+do\s+i\s+have|\s+have\s+i\s+got)?|do\s+i\s+have\s+(?:any\s*thing|something)|(?:is\s+there\s+)?any\s*thing|am\s+i\s+(?:free|busy))\s+(?:on\s+|there\s+)?(?:after(?:wards)?(?:\s+(?:that|it))?|then|next)\W*$", Loose),
        WkEndsZh = new(@"^(?:那|对了|我|[，,\s])*(?<d>(?:下?周|下?星期)[一二三四五六日天]|今天|明天|后天|(?:\d{1,2}月)?\d{1,2}[日号])\s*(?:的?(?:班|课|班级|考试|比赛|训练|兼职|打工|上班|上课)|我)*(?:到|上到|打工到|上班到)?(?<h>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|[\d一二三四五]{1,3}分?)?)(?:下班|下课|结束|完|才完|才下班|放学|打完)[，,\s]*(?:那|然后)?(?:(?:之后|后面|完了|接下来|再后面)?(?:还)?(?:有)?(?:什么|啥)(?:安排|事)?(?:吗|呢|没)?|(?<=然后|那)呢|(?:接着|后面|之后|接下来|完了)呢|(?:后面|之后|接下来|晚点)?(?:还)?有(?:没有?|没)?(?:别的|其他的?)?(?:事情?|安排|活动)?(?:吗|么|没)?)[？?。\s]*$", RegexOptions.CultureInvariant),
        WkRoomEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|hi|well)[,\s]+)*(?:i\s+(?:still\s+)?(?:need|want|have\s+to\s+find|gotta\s+find|must\s+find)\s+)(?:like\s+|about\s+|around\s+|maybe\s+|another\s+|some\s+|at\s+least\s+)*(?:(?:\d+(?:\.\d)?|an?|one|two|three|four|five|six|a\s+few|a\s+couple\s+of)\s+(?:hours?|hrs?|h|minutes?|mins?|evenings?|mornings?|afternoons?)|time)\s+(?:to|for)\s+(?<x>[^,.?!\n]{3,40}?)(?:\s+(?:before|by|until)\s+(?<d>[^,.?!\n]{3,24}?))?[,.;\s]+(?:so\s+|and\s+)?(?:where|when|what\s+time|which\s+day)\s+(?:can|could|should|would|does|will|do)\s+(?:it|that|this|i|we)\s+(?:best\s+)?(?:go|fit|fit\s+(?:it|that)(?:\s+in)?|do\s+(?:it|that)|put\s+(?:it|that)|work|be)\W*$|^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:when|where)\s+(?:can|could|should)\s+i\s+(?:fit|squeeze|put|find|get)\s+(?:in\s+)?(?:like\s+|about\s+|around\s+)?(?:\d+(?:\.\d)?|an?|one|two|three|four|five|six|a\s+few|a\s+couple\s+of)\s+(?:hours?|hrs?|minutes?|mins?)\s+(?:to|for|of)\s+(?<x>[^,.?!\n]{3,40}?)(?:\s+(?:before|by|until)\s+(?<d>[^,.?!\n]{3,24}?))?\W*$", Loose),
        WkRoomZh = new(@"^(?:我|那|对了|[，,\s])*(?:(?<d>[^，,。？?！!\n]{2,8}?)(?:之前|以前|前))?(?:我)?(?:还)?(?:得|要|想|需要)(?:找|留|抽|花)?(?:出)?(?:大概|差不多|至少)?(?:\d+|[一二两三四五六七八九十半]+)个?(?:半)?(?:小时|钟头|分钟)(?:来|去)?(?<x>[^，,。？?！!\n]{2,14}?)[，,\s]+(?:放|排|安排|塞)?(?:在)?(?:哪里?|哪儿|哪天|什么时候|啥时候|哪个时间)(?:放)?(?:比较|最)?(?:合适|好|行|可以|有空|能放|放得下)?(?:吗|呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkNoteEn = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|and|also|ok(?:ay)?|then)[,\s]+)*(?:write|put|note|jot|add)\s+(?:down\s+)?(?:in|on|into|to|under)\s+(?:the\s+|my\s+)?(?<x>[^,.:?!\n]{3,40}?)\s*(?:[:,]\s*|\s+(?:that|to)\s+)(?:i\s+(?:have|need)\s+to\s+|i\s+(?:should|must|gotta)\s+|we\s+(?:have|need)\s+to\s+)?(?<n>[^\n]{3,60}?)[.!\s]*$", Loose),
        WkNoteZh = new(@"^(?:请|麻烦|帮我|给我|替我|再|还有|对了|[，,\s])*(?:在|给|往)?(?<x>[^，,。：:？?！!\n]{2,16}?)(?:里面?|那条|那里|上面?|后面)?(?:写上?|记上?|加上?|注明|标上?|标注|备注上?)(?!一?个|一?条|备注|说明|注释)[：:，,\s]*(?<n>(?:要|得|记得|别忘了?)?(?:带|准备|穿|先|问|交|打印|买|拿|提前|检查|通知|联系|复习|看|读|写)[^，,。？?！!\n]{1,24}?)(?:吧|了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        WkAlsoThenEn = new(@"^\W*(?:(?:and|then|oh|also|plus|after\s+that)[,\s]+)*at\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)\s+(?:i|we)\s*(?:['’]ve|\s+have|\s+also\s+have|\s+still\s+have|['’]ve\s+still|\s+got|['’]ve\s+got|\s+need|\s+gotta|\s+also)?\s*(?:got\s+)?(?:to\s+)?(?:an?\s+|my\s+|the\s+)?(?<x>[^,.?!\n]{3,40}?)(?:\s+(?:too|as\s+well|also))?\W*$", Loose),
        WkAlsoThenZh = new(@"^(?:然后|之后|完了|那天|当天|对了|[，,\s])*(?:我)?(?<h>(?:早上|上午|中午|下午|晚上)?(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|一刻|\d{1,2}分?)?)(?:我)?(?:还要|还得|还有|也要|也得|又要|还约了|还得去)(?<x>[^，,。？?！!\n]{2,14}?)(?:呢|的)?[。！!\s]*$", RegexOptions.CultureInvariant),
        WkFreeNowEn = new(@"^\W*(?:(?:so|and|then|ok(?:ay)?|cool|great)[,\s]+)*(?:(?:that|the)\s+(?:day|evening|morning|afternoon)(?:['’]?s|\s+is)|(?:that|it)(?:['’]?s|\s+is)\s+a)\s+(?:all\s+|completely\s+|totally\s+)?(?:free|empty|open)(?:\s+day)?(?:\s+(?:now|then|again))?(?:[,\s]+(?:right|yes|yeah|no|isnt\s+it|isn['’]t\s+it))?\W*$|^\W*(?:(?:so|and|then|ok(?:ay)?)[,\s]+)*i(?:['’]?m|\s+am)\s+(?:all\s+|completely\s+)?free\s+(?:that|the\s+whole)\s+day(?:\s+(?:now|then))?(?:[,\s]+right)?\W*$", Loose),
        WkFreeNowZh = new(@"^(?:那|所以|这么说|这样|[，,\s])*那?天(?:是不是|不就|就|应该)?(?:都|全|整天)?(?:空)(?:出来|下来|着|闲)?(?:了)?(?:吧|吗|啦|对吧|是吧|么)?[？?。！!\s]*$", RegexOptions.CultureInvariant),
        WkWorkOnEn = new(@"^\W*(?:(?:fine|ok(?:ay)?|so|and|then|well|alright|right|hmm+|ugh|anyway|now)[,\s]+)*what\s+(?:should|do|could|can|shall)\s+i\s+(?:work\s+on|focus\s+on|start\s+(?:with|on)|do\s+first|begin\s+with|tackle|prioriti[sz]e|get\s+(?:done|started\s+(?:on|with)))(?:\s+(?:first|next|now|today|tonight|this\s+(?:evening|afternoon|morning|weekend)|tomorrow))*(?:\s+then)?\W*$", Loose),
        WkWorkOnZh = new(@"^(?:那|所以|[，,\s])*(?:我)?(?:今天晚上|今晚|今天|现在|周末|晚上)?(?:我)?(?:应该|该)(?:干|做|忙|弄)(?:点|些)(?:啥|什么)(?:好)?(?:呢|啊)?[？?\s]*$|^(?:好吧|算了|那|行|嗯|所以|[，,\s])*(?:我)?(?:今晚|今天|现在|明天|周末|晚上)?(?:我)?(?:应该|该|要)?(?:先|从)(?:做|忙|弄|搞|干|写)?(?:什么|啥|哪个|哪件事?|哪里)(?:开始|入手|好|比较好|做起|先做)?(?:呢|啊)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkAlsoWhoEn = new($@"^\W*(?:(?:oh|and|also|then|ok(?:ay)?|please|pls)[,\s]+)*(?:add|bring|invite|include|take|with)\s+(?<who>(?:my|his|her|their|our)\s+(?:{WkKin})(?:\s+and\s+(?:my|his|her|their|our)\s+(?:{WkKin}))?)(?:\s+(?:too|as\s+well|also|along))?\W*$|^\W*(?:(?:oh|and|also|then|ok(?:ay)?|please|pls)[,\s]+)*(?:bring|invite|with|include)?\s*(?<who>[a-z][a-z'’-]{{1,14}}(?:\s+and\s+[a-z][a-z'’-]{{1,14}})?)\s+(?:too|as\s+well|along|is\s+coming\s+too|will\s+come\s+too)\W*$", Loose),
        WkAlsoWhoZh = new(@"^(?!.*(?:多久|几[点天个]|什么|谁|哪|多少|时间|一个点|一样|同时|吗[？?]?$))(?:再|对了|哦|那|也|还|[，,\s])*(?:把)?(?<who>[^，,。？?！!\s把再也还]{2,6}?)(?:也)?(?:一起)?(?:叫上|带上|喊上|加上|约上|一起去|一起来|也去|也来)(?:吧|了)?[。！!\s]*$|^(?!.*(?:多久|几[点天个]|什么|谁|哪|多少|时间|一个点|一样|同时|吗[？?]?$))(?:对了|哦|那|[，,\s])*(?:再|也|还)?(?:叫上|带上|喊上|约上|还有|加上)(?<who>[^，,。？?！!\s]{2,6}?)(?:也)?(?:一起)?(?:吧)?[。！!\s]*$", RegexOptions.CultureInvariant),
        WkWithIn = new(@"\bwith\s+\S", Loose),
        WkWithInZh = new(@"(?<p>[和跟与同陪约])(?<w>[^，,\s]{1,5}?)(?=去|吃|看|打|开|见|聊|喝|逛|讨论|约|一起|学|复习|玩|跑|游|爬|拍|做|写|对|碰|练|上|唱)", RegexOptions.CultureInvariant),
        WkDoesZh = new(@"^(?:去|吃|看|打|开|见|聊|喝|逛|讨论|学|复习|玩|跑|游|爬|拍|做|写|练|上|唱|买)", RegexOptions.CultureInvariant),
        WkNoPersonEn = new(@"^(?:me|that|this|it|those|these|same|the\s+same|yes|no|good|nice|great|thanks?|tomorrow|today|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day|morning|afternoon|evening|one|two|three|me\s+and.*|sunday.*|saturday.*|homework|lunch|dinner|gym|yoga|badminton|football|swimming|basketball|exam|quiz|meeting|class|lab|report|book)$", Loose),
        WkNoPersonZh = new(@"^(?:都|全|剩下?|其[余他它]|另|这|那|它|[上下前后]面|图|刚|请|麻烦|顺便|直接|现在|马上|赶紧|帮|给|替)|的$|帮我|给我|替我|^(?:周.|星期.|明天|今天|后天|.*[点分号日]|时间|地点|备注|提醒|这个|那个|这条|那条|它|这些|那些|开会|会议|小组会|作业|报告|考试|任务|.*(?:课|会|球|饭|考|书))$|\d", RegexOptions.CultureInvariant),
        WkCallItEn = new(@"^\W*(?:(?:oh|and|also|actually|ok(?:ay)?)[,\s]+)*(?:call|name|title)\s+it\s+(?<n>[^,.?!\n]{2,50}?)\W*$", Loose),
        WkCallItZh = new(@"^(?:就|那|对了|[，,\s])*(?:叫|名字(?:叫|是|改成|就叫)|标题(?:叫|是|改成))(?<n>[^，,。？?！!\n]{2,20}?)(?:吧|就行|好了)?[。！!\s]*$", RegexOptions.CultureInvariant),
        WkLatestEn = new(@"^\W*(?:(?:so|and|btw|hey)[,\s]+)*(?:what['’]?s?\s+(?:is\s+)?the\s+(?:latest|last\s+day)(?:\s+(?:day|date|time))?\s+(?:that\s+)?(?:i|we)\s+(?:can|could|may|have\s+to|must)|(?:by\s+when|by\s+what\s+(?:day|date)|until\s+when|till\s+when)\s+(?:do|must|should|can)\s+(?:i|we)(?:\s+(?:have|need)\s+to)?|when\s+(?:do|must)\s+(?:i|we)\s+(?:have\s+to|need\s+to)?)\s*(?<x>(?:return|hand\s+in|submit|turn\s+in|give\s+back|send\s+in|finish|bring\s+back|complete)\s+[^,.?!\n]{2,40}?)(?:\s+(?:by|at\s+the\s+latest))?\W*$", Loose),
        WkLatestZh = new(@"^(?:那|请问|所以|[，,\s])*(?:我)?(?:最晚|最迟)(?:得|要|该)?(?:是)?(?:什么时候|哪一?天|几号|星期几|周几|多久)(?:之前|前)?(?:要|得|该|必须|能|可以|就要)?(?:把)?(?<x>[^，,。？?！!\n]{2,14}?)(?:啊|呢|呀)?[？?。\s]*$|^(?:那|请问|所以|[，,\s])*(?<x>[^，,。？?！!\n]{1,14}?)(?:最晚|最迟)(?:得|要|该)?(?:是)?(?:什么时候|哪一?天|几号|星期几|周几)(?:之前|前)?(?:要|得|该|必须|能|可以)?(?:还|交)?(?:啊|呢|呀)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkGapEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey)[,\s]+)*(?:(?:is|will)\s+there\s+(?:be\s+)?(?:enough\s+)?(?:time|a\s+gap)|do\s+i\s+have\s+(?:enough\s+)?time|how\s+(?:much\s+time|long)\s+(?:is\s+there|do\s+i\s+have)|how\s+much\s+time)\s+between\s+(?<a>[^,.?!\n]{2,40}?)\s+and\s+(?<b>[^,.?!\n]{2,40}?)\W*$", Loose),
        WkGapZh = new(@"^(?:那|请问|[，,\s])*(?<a>[^，,。？?！!\n]{2,16}?)(?:和|跟|到)(?<b>[^，,。？?！!\n]{2,16}?)(?:之间|中间)(?:的)?(?:时间)?(?:来得及|赶得上|够不够|够|有多久|隔多久|隔多长时间|有多长时间|隔了多久|差多久)(?:吗|么|不)?(?:用)?[？?。\s]*$", RegexOptions.CultureInvariant),
        WkDayBeforeEn = new(@"\bthe\s+(?:day|night|evening)\s+before\b(?!\s+(?:the|my|our|it)\b)|\ba\s+day\s+(?:before|earlier)\b", Loose),
        WkDayBeforeZh = new(@"(?:提?前一天|头一天|提前一天|早一天)", RegexOptions.CultureInvariant),
        WkDayHour = new(@"\b(?<d>(?:mon|tues|wednes|thurs|fri|satur|sun)day|tomorrow|today)\s+(?=\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\b)", Loose),
        WkSureEn = new(@"^\W*(?:(?:yes|yeah|yep|ya|ok(?:ay)?|please|sure)[,.!\s]+)*(?:i\s*['’]?a?m\s+(?:very\s+|really\s+)?sure|yes|yeah|yep|sure|do\s+it|go\s+ahead|(?:delete|remove)\s+(?:it|that)|confirm(?:ed)?)(?:\s+(?:please|pls|thanks|then))?\W*$", Loose),
        WkSureZh = new(@"^(?:嗯|对|是的?|好的?|行|可以|确定|确认|没错|我确定|(?:那就)?删(?:了|掉)?(?:吧)?|就删(?:了|掉)?(?:吧)?|[，,。.！!\s])+$", RegexOptions.CultureInvariant),
        WkKeepFreeEn = new(@"\b(?:don['’]?t|do\s+not|dont|nothing|no)\b[^.?!]{0,30}\b(?:those|these|that)\s+days?\b|\bkeep\s+(?:those|these|all\s+(?:those|the))\s+days?\s+free\b", Loose),
        WkKeepFreeZh = new(@"(?:那|这)几天(?:都)?(?:别|不要|不用|先别|不想)(?:再)?(?:给我|帮我|替我)?(?:排|安排|加|放|约)", RegexOptions.CultureInvariant);

    private const string WkMonthEn = "january|february|march|april|may|june|july|august|september|october|november|december|jan|feb|mar|apr|jun|jul|aug|sept?|oct|nov|dec";

    private static readonly Regex
        WkDaysInEn = new($@"^\W*(?:(?:so|and|btw)[,\s]+)*how\s+many\s+days\s+(?:are\s+(?:there\s+)?|does\s+|has\s+|is\s+)?(?:in\s+)?(?<m>{WkMonthEn})(?:\s+(?<y>20\d{{2}}))?(?:\s+have|\s+has)?\W*$", Loose),
        WkDaysInZh = new(@"^(?:那|请问|[，,\s])*(?:(?<y>20\d{2})年)?(?:的)?(?<m>\d{1,2}|十?[一二三四五六七八九十])月(?:份)?(?:一共|总共)?(?:有)?(?:多少|几)天(?:啊|呢|呀)?\W*$", RegexOptions.CultureInvariant),
        WkTimeInEn = new(@"^\W*(?:(?:so|and|btw|hey)[,\s]+)*(?:(?:if|when)\s+(?:it['’]?s|its|it\s+is)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon|midnight)\s+(?:here|in\s+(?:malaysia|penang|kl))[,\s]+)?(?:what(?:['’]?s|\s+is)\s+the\s+(?:local\s+)?time|what\s+time\s+is\s+it|(?:the\s+)?(?:current\s+)?time(?:\s+now)?)\s+(?:right\s+now\s+|now\s+)?(?:in|at)\s+(?<c>[a-z][a-z .]{2,20}?)(?:\s+(?:right\s+now|now|then|at\s+the\s+moment))?\W*$", Loose),
        WkTimeInZh = new(@"^(?:那|请问|[，,\s])*(?:(?:如果|要是|假如)?(?:这里|这边|我们这(?:边|里)?|国内|马来西亚|槟城)(?:是|现在是)?(?<h>(?:早上|上午|中午|下午|晚上)?[\d一二两三四五六七八九十]{1,3}点半?)(?:的话|的时候)?[，,\s]*)?(?:现在)?(?<c>[^，,。？?\d现几]{2,6}?)(?:那边|那里)?(?:现在|那时)?(?:是)?(?:几点|什么时间|几点钟)(?:了|钟)?(?:啊|呢|呀)?\W*$", RegexOptions.CultureInvariant),
        WkSpeakEn = new(@"^\W*(?:(?:can|could)\s+you\s+|please\s+|pls\s+|just\s+)*(?:speak|talk|answer|reply|respond|write)(?:\s+to\s+me)?\s+(?:in\s+)?(?:chinese|english|malay|mandarin|bm|bahasa(?:\s+(?:melayu|malaysia))?)(?:\s+(?:please|pls|from\s+now\s+on|instead|only))*\W*$", Loose),
        WkSpeakZh = new(@"^(?:请|你|能不能|可以|以后|都|改|[，,\s])*(?:说|讲|用)(?:中文|英文|英语|马来文|马来语|华语|普通话|国语)(?:回答|说|讲|回复|跟我说)?(?:我)?(?:吧|好吗|可以吗|行吗|吗)?\W*$", RegexOptions.CultureInvariant),
        WkForgetEn = new(@"^\W*(?:(?:please|pls|just|ok(?:ay)?|oh)[,\s]+)*(?:forget|ignore|disregard|scratch)\s+(?:what\s+i\s+(?:just\s+)?said|that|it|everything\s+i\s+said|my\s+last\s+(?:message|question))\W*$", Loose),
        WkForgetZh = new(@"^(?:请|你|就|先|[，,\s])*(?:忘掉|忘了|忽略|别管|不用管|当我没说|无视)(?:我)?(?:刚才|刚刚|上面|前面)?(?:说|讲)?(?:的)?(?:话|那句|事)?(?:吧|了)?\W*$", RegexOptions.CultureInvariant),
        WkNextEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?)[,\s]+)*what(?:['’]?s|\s+is|s)\s+(?:up\s+)?next(?:\s+(?:for\s+me|on\s+my\s+(?:calendar|schedule|list)))\W*$", Loose),
        WkHelpEn = new(@"^\W*[^.?!\n]{0,20}\b(?:exams?|finals?|test|midterms?)\b(?<w>[^.?!\n]{0,30}?)[,.!\s]+(?:please\s+|pls\s+|omg\s+)*(?:help(?:\s+me)?|save\s+me|im\s+(?:dead|doomed|screwed|panicking)|i['’]?m\s+(?:dead|doomed|screwed|panicking)|what\s+(?:do|should)\s+i\s+do)\W*$", Loose),
        WkHelpZh = new(@"^(?<w>[^，,。？?！!\n]{0,10}?)(?:就)?(?:要)?(?:期末)?(?:考试|考|期末)了?[^，,。？?！!\n]{0,4}[，,。！!\s]+(?:救救?我|救命|怎么办|咋办|帮帮我|帮我|完了)\W*$", RegexOptions.CultureInvariant);

    private static readonly Regex WkExamName = new(@"\b(?:exams?|finals?|tests?|quiz(?:zes)?|mid-?\s?terms?)\b|考试|期末|期中|小测|测验|大考|月考", Loose);

    private static int? MonthNumber(string word)
    {
        if (int.TryParse(word, out var n) || SpokenTimes.NumberIn(word) is { } spoken && (n = spoken) > 0) return n is >= 1 and <= 12 ? n : null;
        var at = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, m => m.Length > 0 && word.StartsWith(m, StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : at + 1;
    }

    // the cities students ask about most; the rules for summer time are in the computer
    private static readonly (string Names, string Zone)[] Cities =
    [
        ("london|uk|england|britain|manchester|edinburgh|伦敦|英国", "Europe/London"), ("dublin|ireland|都柏林|爱尔兰", "Europe/Dublin"), ("paris|france|巴黎|法国", "Europe/Paris"), ("berlin|germany|munich|柏林|德国|慕尼黑", "Europe/Berlin"),
        ("madrid|spain|马德里|西班牙", "Europe/Madrid"), ("rome|italy|milan|罗马|意大利|米兰", "Europe/Rome"), ("amsterdam|netherlands|阿姆斯特丹|荷兰", "Europe/Amsterdam"), ("moscow|russia|莫斯科|俄罗斯", "Europe/Moscow"), ("istanbul|turkey|伊斯坦布尔|土耳其", "Europe/Istanbul"),
        ("dubai|uae|迪拜|阿联酋", "Asia/Dubai"), ("riyadh|saudi arabia|mecca|makkah|利雅得|沙特|麦加", "Asia/Riyadh"), ("cairo|egypt|开罗|埃及", "Africa/Cairo"), ("karachi|pakistan|lahore|巴基斯坦|卡拉奇", "Asia/Karachi"), ("delhi|new delhi|mumbai|india|chennai|bangalore|印度|德里|新德里|孟买", "Asia/Kolkata"),
        ("dhaka|bangladesh|孟加拉|达卡", "Asia/Dhaka"), ("bangkok|thailand|曼谷|泰国", "Asia/Bangkok"), ("hanoi|vietnam|河内|越南|胡志明市", "Asia/Ho_Chi_Minh"), ("jakarta|indonesia|雅加达|印尼|印度尼西亚", "Asia/Jakarta"), ("singapore|新加坡", "Asia/Singapore"),
        ("kuala lumpur|kl|malaysia|penang|吉隆坡|马来西亚|槟城", "Asia/Kuala_Lumpur"), ("manila|philippines|马尼拉|菲律宾", "Asia/Manila"), ("hong kong|香港", "Asia/Hong_Kong"), ("beijing|shanghai|china|guangzhou|shenzhen|北京|上海|中国|广州|深圳", "Asia/Shanghai"), ("taipei|taiwan|台北|台湾", "Asia/Taipei"),
        ("tokyo|japan|osaka|东京|日本|大阪", "Asia/Tokyo"), ("seoul|korea|south korea|首尔|韩国", "Asia/Seoul"), ("sydney|悉尼", "Australia/Sydney"), ("melbourne|墨尔本", "Australia/Melbourne"), ("perth|珀斯", "Australia/Perth"), ("auckland|new zealand|奥克兰|新西兰", "Pacific/Auckland"),
        ("new york|nyc|boston|washington|纽约|波士顿|华盛顿", "America/New_York"), ("toronto|多伦多", "America/Toronto"), ("chicago|芝加哥", "America/Chicago"), ("los angeles|la|san francisco|seattle|california|洛杉矶|旧金山|西雅图|加州", "America/Los_Angeles"), ("vancouver|温哥华", "America/Vancouver"),
    ];

    /// <summary>"is there enough time between the dentist and lunch at 12": from the end of the one to the start of the other, on one day.</summary>
    private static readonly Regex
        // "what time is badminton tomorrow, I finish class at 6:30, can I make it?", "i get off work at 5, will i make it to the gym"
        WkCanMakeEn = new(@"^\W*(?:(?:so|and|ok(?:ay)?|hey|hmm+)[,\s]+)*(?:(?:what\s+time|when)\s+(?:is|does|do)\s+(?:the\s+|my\s+)?(?<x>[^,?;]{3,40}?)(?:\s+(?:start|begin|on))?\s*[,?;.]\s*)?(?:(?:because|since|cos|coz|if|but)\s+)?i\s*(?:will\s+|only\s+|usually\s+)*(?:finish|get\s+(?:off|out(?:\s+of)?|back(?:\s+from)?|home)|end|leave|(?:am|['’]?m)\s+done(?:\s+with)?|land|arrive)\b(?<y>[^,?;]{0,28}?)\s*\b(?:at|around|about|by)\s+(?<h>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)\s*[,.;]?\s*(?:so\s+|then\s+)?(?:can|will|would|could|do\s+you\s+think)\s+i\s+(?:still\s+|even\s+)?(?:be\s+able\s+to\s+)?(?:make|get\s+to|reach)\s+(?:(?:it|that)(?:\s+(?:to|for)\s+(?:the\s+|my\s+)?(?<z>[^,?]{3,40}?))?|(?:the\s+|my\s+)?(?<z>[^,?]{3,40}?))(?:\s+(?:in|on)\s+time)?\s*\?*\s*$", Loose),
        WkCanMakeZh = new(@"^(?:那|所以|[，,\s])*(?:(?<x>[^，,。？?]{2,14}?)(?:是|在)?(?:几点|什么时候)(?:开始)?(?:来着|的)?[？?，,。\s]+)?我(?:大概|要|得|到|才)*(?<h>(?:早上|上午|中午|下午|晚上|傍晚)?(?:\d{1,2}(?:[:：]\d{2}|点(?:半|[一三]刻|\d{1,2}分?)?)|[一二两三四五六七八九十]{1,3}点(?:半|[一三]刻|[一二三四五六七八九十]{1,3}分?)?))(?:才|多)?(?<y>[^，,。？?]{0,8}?)(?:下课|下班|放学|结束|完|到家|回来|走|出来|出发)(?:了|的话)?[，,。\s]*(?:那|还|我|能不能|能|可以|\s)*(?:赶得上|赶得及|来得及|赶上|赶得到|赶不赶得上|来不来得及)(?:去|上)?(?<z>[^，,。？?]{2,14}?)?(?:吗|么|不|嘛|吧)?\s*[？?]?\s*$", RegexOptions.CultureInvariant);

    /// <summary>The hour the student is done, and the thing that begins after it: how long there is in between. How long the way takes nobody here knows (12-27).</summary>
    private async Task<ChatReply?> MakesItAsync(string message, CancellationToken ct)
    {
        var english = !message.Any(SearchTerms.IsCjk);
        if (message.Length is < 8 or > 140 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || (english ? WkCanMakeEn : WkCanMakeZh).Match(message) is not { Success: true } m) return null;
        var words = m.Groups["z"].Value.Trim() is { Length: > 1 } named ? named : m.Groups["x"].Value.Trim();
        FocusThing? it = null;
        if (words.Length > 1)
        {
            if (await KindOneAsync(IntentFrame.WithoutDatesAndTimes(words).Trim(), ct).ConfigureAwait(false) is { } name) it = await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false);
        }
        else it = await FocusAsync(3, ct).ConfigureAwait(false);
        if (it is not { Task: false, Start: { } starts }) return null;
        var hour = m.Groups["h"].Value.Trim();
        // a bare 「两点半」 is no hour for the reader of whole sentences
        if (!(IntentFrame.AllTimes((english && !hour.Equals("noon", StringComparison.OrdinalIgnoreCase) ? "at " : string.Empty) + hour) is [var said, ..] && TimeOnly.TryParse(said.Start, CultureInfo.InvariantCulture, out var at)))
        {
            if (SaidClock(hour) is not ({ } clock, { } past) || clock is < 0 or > 23) return null;
            at = new TimeOnly(clock, past);
        }

        if (!IntentFrame.SaysHalfOfDay(hour) && at.AddHours(12) is var other && Math.Abs((starts.ToTimeSpan() - other.ToTimeSpan()).TotalMinutes) < Math.Abs((starts.ToTimeSpan() - at.ToTimeSpan()).TotalMinutes)) at = other;
        var minutes = (int)(starts.ToTimeSpan() - at.ToTimeSpan()).TotalMinutes;
        return Math.Abs(minutes) > 6 * 60 ? null : Listed(message, FrameMessages.T409(it.Name, it.Day.Date, starts, at, minutes), [it.Line]);
    }

    private async Task<string?> GapAsync(string a, string b, bool english, CancellationToken ct)
    {
        async Task<(string Name, string Line, DateTime Day, TimeOnly? Start, TimeOnly? End)?> Of(string words)
        {
            if (await OneThingAsync(Regex.Replace(words, @"\s+at\s+\d.*$|^[\d一二两三四五六七八九十]{1,3}点(?:半)?的?", string.Empty, Loose).Trim(), ct).ConfigureAwait(false) is not { } name || await StandsNowAsync(name, null, _turnNo, ct).ConfigureAwait(false) is not { Task: false } its) return null;
            return (its.Name, its.Line, its.Day, its.Start, its.End);
        }

        TimeOnly? Typed(string words)
        {
            if (IntentFrame.AllTimes(words) is [{ Start: { } known, AmPmUnclear: false }] && TimeOnly.TryParse(known, CultureInfo.InvariantCulture, out var t)) return t;
            return Regex.Match(words, @"\bat\s+(?<n>\d{1,2})\b|(?<n>[\d一二两三四五六七八九十]{1,3})点(?<h>半)?", Loose) is { Success: true } m && (int.TryParse(m.Groups["n"].Value, out var n) || SpokenTimes.NumberIn(m.Groups["n"].Value) is { } s && (n = s) > 0) && n is >= 1 and <= 24
                ? new TimeOnly((n < 7 ? n + 12 : n) % 24, m.Groups["h"].Success ? 30 : 0) : null;
        }

        var (one, two) = (await Of(a).ConfigureAwait(false), await Of(b).ConfigureAwait(false));
        if (one is null == two is null) return null;   // two entries: the older answer has them, with what overlaps
        var day = (one ?? two)!.Value.Day.Date;
        if (one is { } o && two is { } w && o.Day.Date != w.Day.Date) return null;   // different days: the older answer counts them
        // each side: from, to, what it is called
        (TimeOnly? From, TimeOnly? To, string Said) Side((string Name, string Line, DateTime Day, TimeOnly? Start, TimeOnly? End)? its, string words) => its is { } x ? (x.Start, x.End ?? x.Start, x.Name) : (Typed(words), Typed(words), Regex.Replace(words, @"\s+at\s+\d.*$|^(?:早上|上午|中午|下午|晚上)?[\d一二两三四五六七八九十]{1,3}点(?:半)?的?", string.Empty, Loose).Trim());
        var (s1, s2) = (Side(one, a), Side(two, b));
        if (s1.From is not { } f1 || s2.From is not { } f2) return null;
        var (first, then) = f1 <= f2 ? (s1, s2) : (s2, s1);
        if (first.To is not { } ends || then.From is not { } starts) return null;
        return FrameMessages.T385(first.Said, ends, then.Said, starts, (int)(starts.ToTimeSpan() - ends.ToTimeSpan()).TotalMinutes, day);
    }

    /// <summary>What time it is in another city, now or at an hour of here: worked out from the time zones of the computer. Null for a place that is not known.</summary>
    private string? CityTime(string place, string hour)
    {
        var name = Regex.Replace(place.Trim(), @"^the\s+", string.Empty, Loose);
        if (Cities.FirstOrDefault(c => c.Names.Split('|').Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) is not { Zone: { } zone }) return null;
        var now = DateTime.SpecifyKind(FrameClock(), DateTimeKind.Unspecified);
        var asked = hour.Trim().Length > 0;
        if (asked)
        {
            if (Regex.IsMatch(hour, "noon", Loose)) now = now.Date.AddHours(12);
            else if (Regex.IsMatch(hour, "midnight", Loose)) now = now.Date;
            else if (IntentFrame.AllTimes(hour.Any(SearchTerms.IsCjk) ? hour : "at " + hour) is [{ AmPmUnclear: false } at] && TimeOnly.TryParse(at.Start, CultureInfo.InvariantCulture, out var clock)) now = now.Date + clock.ToTimeSpan();
            else return null;
        }

        try
        {
            var there = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.Local, TimeZoneInfo.FindSystemTimeZoneById(zone));
            return FrameMessages.T369(name.Any(SearchTerms.IsCjk) ? name : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name.Length <= 3 ? name.ToUpperInvariant() : name.ToLowerInvariant()), now, there, asked);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>「书还了」, "hand in the lab report": the task that is meant.</summary>
    private async Task<string?> OwedAsync(string words, CancellationToken ct)
    {
        var tries = new List<string> { words, Regex.Replace(words, @"^(?:return|hand\s+in|submit|turn\s+in|give\s+back|send\s+in|finish|bring\s+back|complete)\s+(?:the\s+|my\s+)?", string.Empty, Loose) };
        if (Regex.Match(words, @"^(?:把)?(?<n>.+?)(?<v>还|交|写|做|提交|归还|写完|做完)(?:了|掉|上去|回去)?$", RegexOptions.CultureInvariant) is { Success: true } m) tries.AddRange([m.Groups["v"].Value + m.Groups["n"].Value, m.Groups["n"].Value]);
        foreach (var one in tries.Where(t => t.Trim().Length > 0).Distinct())
            if (await OneThingAsync(one.Trim(), ct, tasks: true).ConfigureAwait(false) is { } owed) return owed;
        // 「书」 alone: the only task it stands in
        return tries[^1].Trim() is { Length: > 0 } last && last.Any(SearchTerms.IsCjk) && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && a.Title.Contains(last, StringComparison.Ordinal)).Select(a => a.Title).Distinct().ToList() is [var only] ? PlannerTools.SplitPlace(only).Title.Trim() : null;
    }

    /// <summary>"and jun too", "bring my sister along", 「把小军也叫上」: who comes along; null when it is no person.</summary>
    private static string? AlsoWho(string message, bool english)
    {
        if (message.Length > 50 || SaysWhen0(message) || (english ? WkAlsoWhoEn : WkAlsoWhoZh).Match(message.Trim()) is not { Success: true } m || m.Groups["who"].Value.Trim() is not { Length: > 1 } who) return null;
        return (english ? WkNoPersonEn : WkNoPersonZh).IsMatch(who) || !english && Regex.IsMatch(who, "什么|怎么|哪|谁|一条|一个|一次") ? null : who;
    }

    private static bool SaysWhen0(string message) => HourSaid.IsMatch(message) || Regex.IsMatch(message, @"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?:tomorrow|today|tonight)\b|[周星期][一二三四五六日天]|今天|明天|后天|今晚|明晚", Loose);

    /// <summary>"shopping with dan" with his sister is "shopping with dan and his sister", 「和米娅吃饭」 with 小军 is 「和米娅、小军吃饭」. Null when the name does not take somebody.</summary>
    private static string? NameWith(string name, string who, bool english)
    {
        if (name.Contains(who, StringComparison.OrdinalIgnoreCase)) return null;
        if (!name.Any(SearchTerms.IsCjk)) return WkWithIn.IsMatch(name) ? $"{name} and {who}" : $"{name} with {who}";
        if (WkWithInZh.Match(name) is { Success: true } with) return name.Insert(with.Index + with.Length, "、" + who);
        return WkDoesZh.IsMatch(name) ? $"和{who}{name}" : null;
    }

    private static readonly Regex
        WkCantYouEn = new(@"^\W*(?:(?:so|oh|what|wait|huh|but|why)[,\s]+)*(?:u|you)\s+(?:can['’]?t|cannot|can\s+not|won['’]?t)(?:\s+(?:just\s+)?(?:do|delete|remove|cancel)\s+(?:it|that))?(?:\s+(?:for\s+me|yourself|then|or\s+what))*\W*$|^\W*(?:(?:so|but|why)[,\s]+)*(?:can['’]?t|cannot|can)\s+(?:u|you)\s+(?:not\s+)?(?:just\s+)?(?:do|delete|remove|cancel)\s+(?:it|that)(?:\s+for\s+me)?\W*$", Loose),
        WkCantYouZh = new(@"^(?:那|啊|哦|所以|怎么|为什么|[，,\s])*(?:你)?(?:不能|不会|不可以|没法|没办法|删不了|不能帮我|不能直接)(?:直接|帮我)?(?:删掉?|删除|弄|做)?(?:吗|么|啊)?[？?\s]*$", RegexOptions.CultureInvariant);

    private static Regex WkSure(bool english) => english ? WkSureEn : WkSureZh;

    /// <summary>「截止还是30号对吧」: the only task due that day; with several, or none, the one just talked of.</summary>
    private async Task<string?> DueThenAsync(string day, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var on = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(day, today), today), today).Select(d => d.Date.Date).Distinct().ToList();
        var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task).ToList();
        if (on is [var one] && tasks.Where(t => t.Day.Date == one).Select(t => t.Title).Distinct().ToList() is [var only]) return PlannerTools.SplitPlace(only).Title.Trim();
        return await FocusAsync(3, ct).ConfigureAwait(false) is { Task: true } focus ? focus.Name : null;
    }

    /// <summary>「要二十分钟」, "takes half an hour": how long, in minutes.</summary>
    private static TimeSpan? WayLong(string text)
    {
        if (Regex.Match(text, @"(?<n>\d{1,3}(?:\.\d)?|[一二两三四五六七八九十]{1,3}|半)\s*个?\s*(?<h>半)?\s*(?<u>分钟|分|小时|钟头|刻钟)(?<e>半)?", RegexOptions.CultureInvariant) is { Success: true } zh)
        {
            var n = zh.Groups["n"].Value == "半" ? 0.5 : double.TryParse(zh.Groups["n"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : SpokenTimes.NumberIn(zh.Groups["n"].Value) ?? 0;
            if (zh.Groups["h"].Success || zh.Groups["e"].Success) n += 0.5;
            return n <= 0 ? null : TimeSpan.FromMinutes(n * (zh.Groups["u"].Value is "小时" or "钟头" ? 60 : zh.Groups["u"].Value == "刻钟" ? 15 : 1));
        }

        if (Regex.Match(text, @"\b(?<n>\d{1,3}(?:\.\d)?|half\s+an|an|a|one|two|three|ten|fifteen|twenty|thirty|forty|forty-?five)\s*-?\s*(?<u>min(?:ute)?s?|hours?|hrs?)\b(?<e>\s+and\s+a\s+half)?", Loose) is not { Success: true } en) return null;
        var many = Regex.Replace(en.Groups["n"].Value.ToLowerInvariant(), @"\s+", " ") switch { "half an" => 0.5, "an" or "a" or "one" => 1, "two" => 2, "three" => 3, "ten" => 10, "fifteen" => 15, "twenty" => 20, "thirty" => 30, "forty" => 40, "forty-five" or "fortyfive" => 45, var t => double.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0 };
        if (en.Groups["e"].Success) many += 0.5;
        return many <= 0 ? null : TimeSpan.FromMinutes(many * (en.Groups["u"].Value.StartsWith("h", StringComparison.OrdinalIgnoreCase) ? 60 : 1));
    }

    /// <summary>The thing whose card or entry was changed last, within three turns.</summary>
    private string? LastChanged() => _lastAtOnce is { } last && _turnNo - last.Turn is >= 0 and <= 3 ? PlannerTools.SplitPlace(last.Title).Title.Trim() : _lastMade is var (items, turn) && _turnNo - turn is >= 0 and <= 3 && items is [.., var item] ? PlannerTools.SplitPlace(item.Title).Title.Trim() : null;

    /// <summary>"wake me at 8", said at half past five in the afternoon: eight this evening.</summary>
    private DateTime? NextHour(Match nap)
    {
        var hour = int.TryParse(nap.Groups["h"].Value.Split(':', '.')[0], out var digits) ? digits : SpokenTimes.NumberIn(nap.Groups["h"].Value) ?? -1;
        if (hour is < 1 or > 23) return null;
        var minute = Regex.Match(nap.Groups["h"].Value, @"[:.](\d{2})$") is { Success: true } m ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : nap.Groups["m"].Value switch { "半" => 30, "一刻" => 15, "三刻" => 45, var t => Regex.Match(t, @"\d+") is { Success: true } d ? int.Parse(d.Value, CultureInfo.InvariantCulture) : 0 };
        var half = nap.Groups["p"].Value;
        var now = FrameClock();
        IEnumerable<DateTime> At(int h) => [now.Date.AddHours(h % 24).AddMinutes(minute), now.Date.AddDays(1).AddHours(h % 24).AddMinutes(minute)];
        var hours = hour > 12 ? new[] { hour } : half.Length == 0 ? [hour % 12, hour % 12 + 12] : Regex.IsMatch(half, "am|早上|上午", Loose) ? [hour % 12] : [hour % 12 + 12];
        return hours.SelectMany(At).Where(t => t > now).OrderBy(t => t).Cast<DateTime?>().FirstOrDefault();
    }

    /// <summary>"It takes 20 minutes from here, when do I leave?": the start, less the way and what was said about being early.</summary>
    private async Task<ChatReply?> LeaveAtAsync(string message, bool english, CancellationToken ct)
    {
        if (!(english ? WkLeaveEn : WkLeaveZh).IsMatch(message)) return null;
        var named = (await SaidThingAsync(message, ct).ConfigureAwait(false)) is [{ Task: false } only] ? only.Line : null;
        if (named is null && await KindOneAsync(message, ct).ConfigureAwait(false) is { } ofKind && await StandsNowAsync(ofKind, null, _turnNo, ct).ConfigureAwait(false) is { Task: false } ofKindNow) named = ofKindNow.Line;
        var rows = await AheadAsync(ct).ConfigureAwait(false);
        var line = named ?? (rows.Where(a => !a.Task && SaidIn(message, PlannerTools.SplitPlace(a.Title).Title)).Select(a => a.Line).Distinct().ToList() is [var single] ? single : null) ?? (await FocusAsync(3, ct).ConfigureAwait(false) is { Task: false } focus ? focus.Line : null);
        if (line is null || FxClock(FxHours.Match(line).Groups["a"]) is not { } start) return null;
        if ((await PaAllAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Line == line) is { } itself && NowOf(itself) is { Start: { Length: > 0 } from } && TimeOnly.TryParse(from, CultureInfo.InvariantCulture, DateTimeStyles.None, out var now9)) start = now9;
        TimeSpan? Early(string said) => WkEarlyThere.Match(said) is { Success: true } e ? WayLong(e.Groups["n"].Value) : null;
        var here = Early(message);
        var early = here ?? _talkSoFar.Where(t => _turnNo - t.Turn <= 3).Select(t => Early(t.Said)).LastOrDefault(e => e is not null) ?? TimeSpan.Zero;
        var way = WayLong(WkEarlyThere.Replace(message, " ")) ?? _talkSoFar.Where(t => _turnNo - t.Turn <= 2 && Regex.IsMatch(t.Said, @"\b(?:takes?|away|walk|drive|ride|bus|way)\b|要|路上|过去|坐车|走路", Loose)).Select(t => WayLong(WkEarlyThere.Replace(t.Said, " "))).LastOrDefault(w => w is not null);
        // 「去看牙医要四十分钟，几点出门」, read as 「去看牙医几点出门？」: how long it takes stands in what was typed (12-28)
        if (NwReader && (_meant?.Typed ?? _rawSaid) is { Length: > 0 } typed9 && WayLong(WkEarlyThere.Replace(typed9, " ")) is { } said9) way ??= said9;
        if (way is null) return Listed(message, FrameMessages.T379Not(line), [line]);
        var go = start.ToTimeSpan() - way.Value - early;
        return go < TimeSpan.Zero ? null : Listed(message, FrameMessages.T379(go.ToString(@"hh\:mm", CultureInfo.InvariantCulture), (int)way.Value.TotalMinutes, (int)early.TotalMinutes, line), [line]);
    }

    /// <summary>"what comes before the group meeting", 「小组会前面是什么」: the entry in front of it.</summary>
    private async Task<ChatReply?> BeforeThatAsync(string message, string words, CancellationToken ct)
    {
        var name = words.Length == 0 || Regex.IsMatch(words, @"^(?:it|that|this|them)$|^(?:它|这个|那个|这|那)$", Loose) ? (await FocusAsync(3, ct).ConfigureAwait(false))?.Name : await KindOneAsync(words, ct).ConfigureAwait(false);
        if (name is null) return null;
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var its = PaNamed(name, all);
        if ((its.FirstOrDefault(i => !i.Task) ?? its.FirstOrDefault()) is not { } it || it.At.Date.Date == DateTime.MaxValue.Date) return null;
        var before = all.LastOrDefault(a => !a.Task && a != it && a.From < it.From && a.At.Date.Date <= it.At.Date.Date);
        var when = it.Task ? FrameMessages.Day(it.At.Date) : PaWhen(it);
        if (before is not null) _twoTold = (before.Line, it.Line, _turnNo);
        return Program(message, before is null ? Listed(message, FrameMessages.T387None(FrameMessages.Shown(it.Name), when), [it.Line]) : Listed(message, FrameMessages.T387(FrameMessages.Shown(it.Name), when, before.Line), [before.Line]), "worked");
    }

    private static readonly Regex
        WkBeforeEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*what(?:['’]?s|\s+is|\s+comes)?(?:\s+on)?\s+(?:right\s+|just\s+)?before\s+(?:the\s+|my\s+)?(?<x>[a-z][^?,]{1,50}?)\W*$", Loose),
        WkBeforeZh = new(@"^(?:那|[，,\s])*(?<x>[^，,？?]{1,16}?)(?:的)?(?:前面(?:是|有|还有|一个是)?|之前(?:是|一个是)?|前一?[个件](?:是|有)?)(?:什么|啥)(?:安排|事情?|活动)?[？?\s]*$", RegexOptions.CultureInvariant),
        WkLongerEn = new(@"^\W*(?:which|what)(?:\s+one)?\s+(?:is|takes|lasts|will\s+be)\s+(?<w>longer|shorter|quicker)\W+(?:the\s+|my\s+)?(?<a>[^,?]{3,40}?)\s+or\s+(?:the\s+|my\s+)?(?<b>[^,?]{3,40}?)\W*$", Loose),
        WkLongerZh = new(@"^(?<a>[^，,？?]{2,14}?)(?:和|跟|与|还是)(?<b>[^，,？?]{2,14}?)(?:哪个|哪场|谁)(?:更|比较|要)?(?<w>久|长|短|快)(?:一点|些)?[？?\s]*$", RegexOptions.CultureInvariant);

    /// <summary>What is counted or worked out from the days and the course plan.</summary>
    private async Task<ChatReply?> WorkedAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 4 or > 110 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        var today = FrameClock().Date;
        if (await DoneYetAsync(message, english, ct).ConfigureAwait(false) is { } doneYet) return doneYet;
        if (await BetweenThemAsync(message, english, ct).ConfigureAwait(false) is { } gapOfTwo) return gapOfTwo;
        if ((english ? WkBeforeEn : WkBeforeZh).Match(message) is { Success: true } earlier && await BeforeThatAsync(message, earlier.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } inFront) return inFront;
        if ((english ? WkLongerEn : WkLongerZh).Match(message) is { Success: true } longer && await KindOneAsync(longer.Groups["a"].Value.Trim(), ct).ConfigureAwait(false) is { } one1 && await KindOneAsync(longer.Groups["b"].Value.Trim(), ct).ConfigureAwait(false) is { } one2
            && await StandsNowAsync(one1, null, _turnNo, ct).ConfigureAwait(false) is { Start: { } from1, End: { } to1 } first1 && await StandsNowAsync(one2, null, _turnNo, ct).ConfigureAwait(false) is { Start: { } from2, End: { } to2 } second1)
        {
            var (long1, long2) = ((int)(to1 - from1).TotalMinutes, (int)(to2 - from2).TotalMinutes);
            var shortest = Regex.IsMatch(longer.Groups["w"].Value, "short|quick|短|快", Loose);
            List<string> tops = long1 == long2 ? [first1.Line, second1.Line] : (long1 > long2) != shortest ? [first1.Line] : [second1.Line];
            return Listed(message, FrameMessages.T278(shortest ? Math.Min(long1, long2) : Math.Max(long1, long2), tops, shortest), tops);
        }

        if (MeantWeekly.Match(message.Trim().TrimEnd('.', '。')) is { Success: true } weekly && await OneThingAsync(weekly.Groups["x"].Value.Trim(), ct).ConfigureAwait(false) is { } eachWeek && await StandsNowAsync(eachWeek, null, _turnNo, ct).ConfigureAwait(false) is { Task: false } itsNext)
            return Program(message, FrameReply(FrameMessages.T87(itsNext.Day, itsNext.Start?.ToString("HH:mm", CultureInfo.InvariantCulture))), "worked");
        if ((english ? WkOtherAppsEn : WkOtherAppsZh).IsMatch(message) && (AsksByForm(message) || message.TrimEnd().EndsWith('?') || Regex.IsMatch(message, @"^\W*(?:does|do|can|will|is)\b|吗|么|能不能|会不会", Loose))) return Program(message, FrameReply(FrameMessages.T280()), "worked");
        if ((english ? WkGapEn : WkGapZh).Match(message) is { Success: true } gap && await GapAsync(gap.Groups["a"].Value.Trim(), gap.Groups["b"].Value.Trim(), english, ct).ConfigureAwait(false) is { } between) return Program(message, FrameReply(between), "worked");
        if ((english ? WkDaysInEn : WkDaysInZh).Match(message) is { Success: true } inMonth && MonthNumber(inMonth.Groups["m"].Value) is { } month)
        {
            var year = int.TryParse(inMonth.Groups["y"].Value, out var y) ? y : month < today.Month ? today.Year + 1 : today.Year;
            return Program(message, FrameReply(FrameMessages.T384(new DateTime(year, month, 1), DateTime.DaysInMonth(year, month))), "worked");
        }

        // "bus to penang on the 2nd", "coming back on the 4th", "how long am i away"
        if ((english ? WkAwayEn : WkAwayZh).IsMatch(message))
        {
            var rows = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => !a.Task).ToList();
            var home = rows.LastOrDefault(a => WkComesBack.IsMatch(a.Title));
            var out0 = home.Title is null ? default : rows.LastOrDefault(a => a.Day.Date <= home.Day.Date && a.Title != home.Title && !WkComesBack.IsMatch(a.Title) && WkGoesOff.IsMatch(a.Title));
            if (home.Title is not null && out0.Title is not null && home.Day.Date > out0.Day.Date) return Program(message, FrameReply(FrameMessages.T376(out0.Day.Date, home.Day.Date)), "worked");
        }

        if ((english ? WkTimeInEn : WkTimeInZh).Match(message) is { Success: true } city && CityTime(city.Groups["c"].Value, city.Groups["h"].Value) is { } elsewhere) return Program(message, FrameReply(elsewhere), "worked");
        if ((english ? WkSpeakEn : WkSpeakZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T383()), "worked");
        // "forget what i said", with nothing changed just before
        if ((english ? WkForgetEn : WkForgetZh).IsMatch(message) && (_lastAtOnce is not { } w || _turnNo - w.Turn > 2) && (_lastMade is not { } made0 || _turnNo - made0.Turn > 2)) return Program(message, FrameReply(FrameMessages.T68()), "worked");
        if ((english ? WkUntickEn : WkUntickZh).IsMatch(message)) return Program(message, FrameReply(FrameMessages.T380()), "worked");
        if (await LeaveAtAsync(message, english, ct).ConfigureAwait(false) is { } go) return go;
        if ((english ? WkBetweenEn : WkBetweenZh).Match(message) is { Success: true } two)
        {
            DateTime? Day(string words) => ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words.Trim(), today), today), today).Select(d => d.Date.Date).Distinct().ToList() is [var one] ? one : Regex.IsMatch(words, @"^\s*(?:today|now|今天|现在)\s*$", Loose) ? today : null;
            if (Day(two.Groups["a"].Value) is { } a && Day(two.Groups["b"].Value) is { } b && a != b) return Program(message, FrameReply(FrameMessages.T376(a < b ? a : b, a < b ? b : a)), "worked");
        }

        if (_planTalk is { Asked.Thing.Length: > 1 } talked && _turnNo - talked.Turn <= 2 && (english ? WkAfterPartEn : WkAfterPartZh).Match(message) is { Success: true } order && PlanTable.KindIn(order.Groups["k"].Value) is { } than && await CaPlanAsync(message, ct).ConfigureAwait(false) is var (doc2, pages2))
        {
            int? Week(string thing) => PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing), pages2).Select(w => w.Week).Distinct().ToList() is [var w] ? w : null;
            if (Week(talked.Asked.Thing) is { } w1 && Week(than) is { } w2 && w1 != w2)
            {
                CaTalked(doc2);
                return Program(message, ChatReply.Of(FrameMessages.T382(talked.Asked.Thing, w1, order.Groups["k"].Value, w2, Regex.IsMatch(order.Groups["o"].Value, "after|后", Loose) && !order.Groups["both"].Success ? w1 > w2 : order.Groups["both"].Success ? null : w1 < w2)), "plain-plan");
            }
        }

        // "so where am i standing now", right after marks were worked out: what is known, and what is still open (12-26)
        if ((english ? PrStandEn : PrStandZh).IsMatch(message.TrimEnd('？', '?', '。', ' ')) && _marksTold is { Marks.Count: > 0 } mine && _turnNo - mine.Turn <= 8 && await CaPlanAsync(message, ct).ConfigureAwait(false) is var (doc4, pages4) && PlanTable.SharesIn(pages4).Parts is { Count: > 1 } parts4)
        {
            var names4 = parts4.Select(p => p.Name).ToList();
            var shares4 = mine.Marks.Select(m => PlanTable.PartOf(m.Name, names4) is >= 0 and var at4 ? parts4[at4].Share : names4.FindIndex(n => n.Trim().Equals(m.Name.Trim(), StringComparison.OrdinalIgnoreCase)) is >= 0 and var same4 ? parts4[same4].Share : (double?)null).ToList();
            if (shares4.All(s => s is > 0))
            {
                CaTalked(doc4);
                return Program(message, ChatReply.Of(FrameMessages.T391(mine.Marks, shares4.Sum(s => s!.Value))), "plain-plan");
            }
        }

        // "which comes first, the assignment or the midterm?", 「作业和期中考试哪个先」: by their weeks
        if ((english ? WkFirstOfEn : WkFirstOfZh).Match(message) is { Success: true } first2 && (_meant is not null || PlanTable.KindIn(first2.Groups["a"].Value) is not null && PlanTable.KindIn(first2.Groups["b"].Value) is not null) && await CaPlanAsync(message, ct).ConfigureAwait(false) is var (doc3, pages3))
        {
            int? Week(string thing) => PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, thing), pages3).Select(w => w.Week).Distinct().ToList() is [var w] ? w : null;
            var (a2, b2) = (first2.Groups["a"].Value.Trim(), first2.Groups["b"].Value.Trim());
            if (Week(a2) is { } wa && Week(b2) is { } wb && wa != wb)
            {
                CaTalked(doc3);
                return Program(message, ChatReply.Of(wa < wb ? FrameMessages.T390(a2, wa, b2, wb) : FrameMessages.T390(b2, wb, a2, wa)), "plain-plan");
            }
        }

        if ((english ? WkMoreEn : WkMoreZh).Match(message) is { Success: true } more && await CaPlanAsync(message, ct).ConfigureAwait(false) is var (document, pages))
        {
            var (parts, _) = PlanTable.SharesIn(pages);
            List<string> Of(string kind) => [.. parts.Where(p => CaIs(p.Name, kind)).Select(p => p.Name).Distinct()];
            var (first, second) = (Of(more.Groups["a"].Value), Of(more.Groups["b"].Value));
            if (first.Count + second.Count > 0)
            {
                CaTalked(document);
                var hits = parts.Where(p => first.Contains(p.Name) || second.Contains(p.Name)).Select(p => p.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList();
                return Program(message, ChatReply.Of(FrameMessages.T377(more.Groups["a"].Value, first, more.Groups["b"].Value, second, document.Name)), "plain-plan") with { Sources = SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
            }
        }

        return null;
    }

    /// <summary>"which week is the last quiz": the quiz with the highest week of the plan, by its own name; as the word stands it found the mid-term test (12-26).</summary>
    private async Task<string?> NthOfPlanAsync(string message, bool english, CancellationToken ct)
    {
        if (message.Length > 90 || (english ? WkNthEn : WkNthZh).Match(message) is not { Success: true } nth || WorkNow.WantsText(message) || SaysWhen(message)) return null;
        if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (_, pages)) return null;
        var kind = nth.Groups["k"].Value;
        var parts = PlanTable.SharesIn(pages).Parts.Where(p => CaIs(p.Name, kind)).Select(p => p.Name).Distinct()
            .Select(n => (Name: n, Week: PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, n), pages).Select(w => w.Week).Distinct().ToList())).Where(p => p.Week.Count == 1).OrderBy(p => p.Week[0]).ToList();
        if (parts.Count < 2) return null;
        // a thing of that kind in the calendar has a day, and that is what is asked for
        if ((await NamesThereAsync(ct).ConfigureAwait(false)).Any(n => CaIs(n, kind))) return null;
        var its = Regex.IsMatch(nth.Groups["o"].Value, "last|final|最后", Loose) ? parts[^1] : parts[0];
        return message.Remove(nth.Index, nth.Length).Insert(nth.Index, its.Name);
    }
}

public static partial class FrameMessages
{
    /// <summary>How many days lie between two days.</summary>
    public static string T376(DateTime a, DateTime b)
    {
        var days = (b - a).Days;
        return PromptLanguage.A($"{Day(a)}到{Day(b)}相差 {days} 天，头尾都算是 {days + 1} 天。", $"From {Day(a)} to {Day(b)} is {(days == 1 ? "1 day" : $"{days} days")} ({days + 1} when both days are counted).",
            $"Dari {Day(a)} hingga {Day(b)} ialah {days} hari ({days + 1} hari jika kedua-dua hari dikira).");
    }

    /// <summary>"more quizzes or more assignments", counted in the plan.</summary>
    public static string T377(string a, IReadOnlyList<string> first, string b, IReadOnlyList<string> second, string file)
    {
        static string Row(string kind, IReadOnlyList<string> names) => PromptLanguage.A($"{kind}：{names.Count} 个", $"{kind[..1].ToUpperInvariant()}{kind[1..]}: {names.Count}", $"{kind[..1].ToUpperInvariant()}{kind[1..]}: {names.Count}") + (names.Count == 0 ? string.Empty : PromptLanguage.A($"（{string.Join("、", names)}）", $" ({string.Join(", ", names)})", $" ({string.Join(", ", names)})"));
        var head = first.Count == second.Count ? PromptLanguage.A("一样多。", "As many of both.", "Sama banyak.")
            : first.Count > second.Count ? PromptLanguage.A($"{a}多。", $"More {Many(a)}.", $"Lebih banyak {a}.") : PromptLanguage.A($"{b}多。", $"More {Many(b)}.", $"Lebih banyak {b}.");
        return head + PromptLanguage.A($"《{file}》里写的：", $" In \"{file}\":", $" Dalam \"{file}\":") + $"\n- {Row(a, first)}\n- {Row(b, second)}";

        static string Many(string kind) => kind.EndsWith('s') ? kind : kind.EndsWith("quiz", StringComparison.OrdinalIgnoreCase) ? kind + "zes" : kind + "s";
    }

    /// <summary>Which of two things of a course plan comes first, by their weeks; <paramref name="yes"/> null when it was not asked with a yes or no.</summary>
    public static string T382(string thing, int week, string other, int otherWeek, bool? yes) => (yes is null ? string.Empty : yes.Value ? PromptLanguage.A("对。", "Yes. ", "Ya. ") : PromptLanguage.A("不是。", "No. ", "Tidak. "))
        + PromptLanguage.A($"「{thing}」在第 {week} 周，{other}在第 {otherWeek} 周，{(week < otherWeek ? "在它前面" : "在它后面")}。", $"\"{thing}\" is in week {week}, the {other} in week {otherWeek}, so it comes {(week < otherWeek ? "before" : "after")} it.",
            $"\"{thing}\" pada minggu {week}, {other} pada minggu {otherWeek}, jadi ia {(week < otherWeek ? "sebelum" : "selepas")} itu.");

    /// <summary>T390: which of two parts of a course comes first, by the weeks of its plan.</summary>
    public static string T390(string first, int week, string then, int thenWeek) => PromptLanguage.A($"先是{first}，在第 {week} 周；{then}在第 {thenWeek} 周。", $"The {first} comes first, in week {week}. The {then} is in week {thenWeek}.", $"{first} dahulu, pada minggu {week}. {then} pada minggu {thenWeek}.");

    /// <summary>T391: what is known of the total so far, from the marks the student told.</summary>
    public static string T391(IReadOnlyList<(string Name, double Marks)> known, double share)
    {
        static string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
        var each = string.Join(PromptLanguage.A("、", ", ", ", "), known.Select(k => $"{k.Name} {N(k.Marks)}"));
        var got = known.Sum(k => k.Marks);
        return PromptLanguage.A($"现在知道的有 {N(got)} 分（{each}），这几项一共占 {N(share)} 分。", $"So far {N(got)} of {N(share)} marks are known ({each}).", $"Setakat ini {N(got)} daripada {N(share)} markah diketahui ({each}).")
            + T378(got + 100 - share, 100 - share) + PromptLanguage.A("这是算出来的，以老师说的为准。", " This is worked out from the plan: your lecturer's figure is the one that counts.", " Ini hasil kiraan daripada pelan: angka pensyarah anda yang muktamad.");
    }

    /// <summary>When to leave: the start, less the way and the minutes to be early.</summary>
    public static string T379(string at, int way, int early, string line) => PromptLanguage.A($"{at} 出门：路上 {way} 分钟{(early > 0 ? $"，再早到 {early} 分钟" : string.Empty)}。{line}。",
        $"Leave at {at}: {way} minutes on the way{(early > 0 ? $" and {early} minutes early" : string.Empty)}. {line}.", $"Bertolak pada {at}: {way} minit perjalanan{(early > 0 ? $" dan {early} minit lebih awal" : string.Empty)}. {line}.");

    public static string T379Not(string line) => PromptLanguage.A($"要看路上多久。是这一条：{line}。告诉我路上要几分钟，我算给你几点出门。", $"That depends on how long the way is. It is this one: {line}. Tell me how many minutes it takes, and I work out when to leave.",
        $"Itu bergantung pada tempoh perjalanan. Entrinya: {line}. Beritahu saya berapa minit, dan saya kira bila perlu bertolak.");

    /// <summary>The gap between two things of one day.</summary>
    /// <summary>The hour the student is done, and the thing behind it.</summary>
    public static string T409(string name, DateTime day, TimeOnly starts, TimeOnly done, int minutes)
    {
        var (s, d) = (starts.ToString("HH:mm", CultureInfo.InvariantCulture), done.ToString("HH:mm", CultureInfo.InvariantCulture));
        var (h, m) = (Math.Abs(minutes) / 60, Math.Abs(minutes) % 60);
        var zh = (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty);
        var en = (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minutes" : string.Empty);
        var ms = (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty);
        if (minutes < 0) return PromptLanguage.A($"赶不上开头：「{name}」{s} 就开始（{Day(day)}），你 {d} 才完，晚了 {zh}。", $"Not for the start: \"{name}\" begins at {s} ({Day(day)}) and you are done at {d}, {en} later.", $"Tidak sempat untuk permulaan: \"{name}\" bermula {s} ({Day(day)}) dan anda habis pada {d}, {ms} kemudian.");
        if (minutes == 0) return PromptLanguage.A($"刚好接上：「{name}」{s} 开始（{Day(day)}），你也是 {d} 才完，路上没有时间。", $"It begins just then: \"{name}\" is at {s} ({Day(day)}), and you are done at {d}, so there is no time for the way.", $"Ia bermula tepat pada masa itu: \"{name}\" pada {s} ({Day(day)}), dan anda habis pada {d}, jadi tiada masa untuk perjalanan.");
        return PromptLanguage.A($"中间有 {zh}：你 {d} 完，「{name}」{s} 开始（{Day(day)}）。路上要多久，你自己看够不够。", $"There are {en} in between: you are done at {d}, and \"{name}\" begins at {s} ({Day(day)}). Whether that is enough depends on the way.", $"Ada {ms} di antaranya: anda habis pada {d}, dan \"{name}\" bermula {s} ({Day(day)}). Cukup atau tidak bergantung pada perjalanan.");
    }

    public static string T385(string first, TimeOnly ends, string then, TimeOnly starts, int minutes, DateTime day)
    {
        var (e, s) = (ends.ToString("HH:mm", CultureInfo.InvariantCulture), starts.ToString("HH:mm", CultureInfo.InvariantCulture));
        if (minutes <= 0) return PromptLanguage.A($"没有空档：「{first}」到 {e}，「{then}」{s} 就开始（{Day(day)}）。", $"There is no gap: \"{first}\" runs until {e}, and \"{then}\" starts at {s} ({Day(day)}).", $"Tiada selang: \"{first}\" hingga {e}, dan \"{then}\" bermula {s} ({Day(day)}).");
        var (h, m) = (minutes / 60, minutes % 60);
        var zh = (h > 0 ? $"{h} 小时" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} 分钟" : string.Empty);
        var en = (h > 0 ? h == 1 ? "1 hour" : $"{h} hours" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minutes" : string.Empty);
        var ms = (h > 0 ? $"{h} jam" : string.Empty) + (h > 0 && m > 0 ? " " : string.Empty) + (m > 0 ? $"{m} minit" : string.Empty);
        return PromptLanguage.A($"中间有 {zh}：「{first}」{e} 结束，「{then}」{s} 开始（{Day(day)}）。路上要多久，你自己看够不够。", $"The gap is {en}: \"{first}\" ends at {e}, \"{then}\" starts at {s} ({Day(day)}). Whether that is enough depends on the way between them.",
            $"Ada {ms} antara keduanya: \"{first}\" tamat {e}, \"{then}\" bermula {s} ({Day(day)}). Cukup atau tidak bergantung pada jarak perjalanan.");
    }

    /// <summary>The time in another city.</summary>
    public static string T369(string city, DateTime here, DateTime there, bool asked)
    {
        var minutes = (int)Math.Round((there - here).TotalMinutes);
        var (h, half) = (Math.Abs(minutes) / 60, Math.Abs(minutes) % 60);
        string Hours(string one, string more) => $"{h}{(half == 30 ? ".5" : string.Empty)} {(h == 1 && half == 0 ? one : more)}";
        var (at, now) = ($"{there:HH:mm}", $"{here:HH:mm}");
        var day = there.Date == here.Date ? string.Empty : PromptLanguage.A($"（{Day(there)}）", $" ({Day(there)})", $" ({Day(there)})");
        var gap = minutes == 0 ? PromptLanguage.A("和这里一样", "the same as here", "sama seperti di sini")
            : minutes > 0 ? PromptLanguage.A($"比这里早 {Hours("小时", "小时")}", $"{Hours("hour", "hours")} ahead of here", $"{Hours("jam", "jam")} lebih awal") : PromptLanguage.A($"比这里晚 {Hours("小时", "小时")}", $"{Hours("hour", "hours")} behind here", $"{Hours("jam", "jam")} lebih lewat");
        return asked ? PromptLanguage.A($"这里 {now} 的时候，{city}是 {at}{day}，{gap}。", $"When it is {now} here, it is {at} in {city}{day}, {gap}.", $"Apabila di sini {now}, di {city} ialah {at}{day}, {gap}.")
            : PromptLanguage.A($"{city}现在是 {at}{day}，{gap}。", $"It is {at} in {city}{day}, {gap}.", $"Sekarang {at} di {city}{day}, {gap}.");
    }

    /// <summary>"speak chinese please": the answer follows the question; the window has a language of its own.</summary>
    public static string T383() => PromptLanguage.A("你用什么语言写，我就用什么语言回答。界面的语言另外换：点左下角的语言按钮（中 / EN / BM）。",
        "I answer in the language you write in. The language of the window is changed separately, with the button at the bottom left (中 / EN / BM).", "Saya menjawab dalam bahasa yang anda tulis. Bahasa tetingkap ditukar secara berasingan, dengan butang di kiri bawah (中 / EN / BM).");

    public static string T384(DateTime month, int days) => PromptLanguage.A($"{month.Year}年{month.Month}月有 {days} 天。", $"{month.ToString("MMMM yyyy", CultureInfo.InvariantCulture)} has {days} days.", $"Bulan {month.Month}/{month.Year} ada {days} hari.");

    /// <summary>A task ticked by mistake.</summary>
    public static string T380() => PromptLanguage.A($"可以改回来：到「{InterfaceNames.TasksPage}」页，展开最下面的「{InterfaceNames.DoneTasks}」，在那条任务上点「{InterfaceNames.MarkOpen}」。要是它的卡片还在「{InterfaceNames.ToConfirm}」里，点「{InterfaceNames.Ignore}」就行，那时任务还没有标成完成。",
        $"It can be taken back: on the {InterfaceNames.TasksPage} page, unfold \"{InterfaceNames.DoneTasks}\" at the bottom and click \"{InterfaceNames.MarkOpen}\" on that task. If its card still waits under {InterfaceNames.ToConfirm}, click \"{InterfaceNames.Ignore}\" there: the task is not marked done yet.",
        $"Boleh dikembalikan: di halaman {InterfaceNames.TasksPage}, buka \"{InterfaceNames.DoneTasks}\" di bahagian bawah dan klik \"{InterfaceNames.MarkOpen}\" pada tugas itu. Jika kadnya masih di {InterfaceNames.ToConfirm}, klik \"{InterfaceNames.Ignore}\": tugas itu belum ditandakan siap.");

    /// <summary>How long until something of today starts.</summary>
    public static string T381(int minutes)
    {
        var (h, m) = (minutes / 60, minutes % 60);
        return PromptLanguage.A($"还有{(h > 0 ? $" {h} 小时" : string.Empty)}{(m > 0 ? $" {m} 分钟" : string.Empty)}开始。",
            $" It starts in {string.Join(" ", new[] { h > 0 ? (h == 1 ? "1 hour" : $"{h} hours") : null, m > 0 ? (m == 1 ? "1 minute" : $"{m} minutes") : null }.OfType<string>())}.", $" Ia bermula dalam {(h > 0 ? $"{h} jam " : string.Empty)}{(m > 0 ? $"{m} minit" : string.Empty)}".TrimEnd() + ".");
    }

    /// <summary>"if I skip the assignment can I still pass": what is gone, and what can still be reached.</summary>
    public static string T348Without(string part, double share) => PromptLanguage.A($"不交「{part}」就少 {CaN(share)} 分，别的全拿满最多 {CaN(100 - share)} 分。", $"Without the {part}, {CaN(share)} marks are gone: with full marks in everything else, the total is {CaN(100 - share)} at most. ",
        $"Tanpa {part}, {CaN(share)} markah hilang: jika semua yang lain penuh, jumlahnya paling tinggi {CaN(100 - share)}. ");

    /// <summary>What the total can still be with these marks and full marks everywhere else.</summary>
    /// <summary>12-26: the entry in front of another one.</summary>
    public static string T387(string name, string when, string line) => PromptLanguage.A($"「{name}」（{when}）之前是：{line}。", $"Before \"{name}\" ({when}) comes: {line}.", $"Sebelum \"{name}\" ({when}): {line}.");
    /// <summary>12-26: the free time between two things on two days.</summary>
    public static string T388(DateTime from, DateTime to, IReadOnlyList<string> inside)
    {
        string At(DateTime d) => $"{Day(d)} {d:HH:mm}";
        var rows = string.Concat(inside.Select(l => "\n- " + l));
        return inside.Count == 0
            ? PromptLanguage.A($"这两件之间，从{At(from)}到{At(to)}，日历里没有别的安排。", $"Between the two, from {At(from)} to {At(to)}, there is nothing else in your calendar.", $"Antara kedua-duanya, dari {At(from)} hingga {At(to)}, tiada apa-apa lagi dalam kalendar anda.")
            : PromptLanguage.A($"这两件之间（{At(from)}到{At(to)}）日历里还有：{rows}", $"Between the two ({At(from)} to {At(to)}) your calendar has:{rows}", $"Antara kedua-duanya ({At(from)} hingga {At(to)}), kalendar anda ada:{rows}");
    }

    public static string T387None(string name, string when) => PromptLanguage.A($"「{name}」（{when}）之前，日历里没有别的安排。", $"There is nothing in your calendar before \"{name}\" ({when}).", $"Tiada apa-apa dalam kalendar anda sebelum \"{name}\" ({when}).");
    public static string T378(double most, double open)
    {
        static string N(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
        return open <= 0 ? string.Empty : PromptLanguage.A($"别的几项一共 {N(open)} 分，都拿满的话总分最多 {N(most)} 分。", $" The other parts are worth {N(open)} marks: with full marks there, the total is {N(most)} at most.", $" Bahagian lain bernilai {N(open)} markah: jika semuanya penuh, jumlahnya paling tinggi {N(most)}.");
    }
}
