using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: what can be worked out from a course plan: what the parts before the final make together, half of a part, the smallest part, what lies between two of them, whether a week is covered, how much more one counts than the other.
// Found with four packs of everyday sentences whose right reading was given: the program had the plan and the reading, and let a model answer.
public sealed partial class CogniCustosRuntime
{
    private const string PsPartEn = @"(?:final(?:\s+exam(?:ination)?)?|mid-?\s?term(?:\s+(?:test|exam))?|quiz(?:zes)?(?:\s*\d)?|tests?(?:\s*\d)?|assignments?(?:\s*\d)?|projects?|presentation|lab\s+(?:reports?|tests?)|essay|exam)",
        PsPartZh = @"(?:期末(?:考试|考)?|期中(?:考试|考|测验)?|(?:第[一二三]次)?小测验?(?:[一二三]|\s?\d)?|测验(?:[一二三]|\s?\d)?|大?作业(?:[一二三]|\s?\d)?|项目|报告|论文|展示|考试)",
        PsLeadEn = @"^\W*(?:(?:and|so|ok(?:ay)?|but|then|wait|hey|hmm+|well|suppose|say)[,\s]+)*",
        PsLeadZh = @"^\W*(?:(?:那么?|所以|对了|请问|哦|嗯|话说|就是说)[，,\s]*)*";

    private static readonly Regex
        // "how much do the parts before the final exam count together", 「期末前我手上最多能有几分」
        PsBeforeEn = new(PsLeadEn + $@"(?:how\s+(?:much|many\s+(?:marks?|points?|percent))|what(?:['’]?s|\s+is|\s+are)?)\b(?![^?]*\b(?:time|days?|weeks?|hours?|long|need|study|revise|do\s+before)\b)[^?]{{0,46}}\bbefore\s+(?:the\s+|my\s+)?(?<x>finals?(?:\s+exam)?|mid-?\s?terms?(?:\s+(?:test|exam))?)\b[^?]{{0,30}}\?*\s*$", Loose),
        PsBeforeZh = new(PsLeadZh + @"(?!.*(?:几天|多少天|多久|几周|多少周|几点|几号|时间|复习))(?:在)?(?<x>期[末中](?:考试|考)?)(?:之前|以前|前)的?[^，,。？?]{0,14}?(?:占|有|拿|算|得|是|能)(?:到|了)?(?:多少|几)(?:分|%|％)?[^，,。？?]{0,4}[？?。\s]*$", RegexOptions.CultureInvariant),
        PsMarksAsked = new(@"\b(?:count|worth|marks?|points?|percent|grade|score|get|have|most)\b|分|占|%|％", Loose),
        // "how many points is half of the assignment", "i got half for the assignment how many points is that", 「作业只拿一半是几分」
        PsHalfEn = new(PsLeadEn + $@"(?:(?:if\s+)?(?:i\s+)?(?:only\s+)?(?:got|get|have|had|score[ds]?)?\s*half\b[^?]{{0,60}}\b{PsPartEn}\b[^?]{{0,40}}\bhow\s+(?:much|many)\b[^?]{{0,40}}|how\s+(?:much|many)\s+(?:points?|marks?|percent)?\s*(?:is|are|would|do|does|for)\b[^?]{{0,20}}\bhalf\b[^?]{{0,60}}\b{PsPartEn}\b[^?]{{0,60}})\?*\s*$", Loose),
        PsHalfZh = new(PsLeadZh + $@"(?:(?:如果|要是|假如|假设|比如)?(?:我)?{PsPartZh}[^，,。？?]{{0,8}}(?:一半|半)(?:的?分数?|的?分)?[^？?]{{0,10}}(?:多少|几)分?|[^？?]{{0,12}}一半[^？?]{{0,8}}{PsPartZh}[^？?]{{0,8}}(?:多少|几)分?)[^，,。？?]{{0,3}}[？?。\s]*$", RegexOptions.CultureInvariant),
        // "which part is worth the least", "whats the smallest component", 「哪一块占得最少」
        PsLeastEn = new(PsLeadEn + @"(?:which|what)(?:['’]?s|\s+is|\s+are)?\s+(?:(?:the\s+)?(?:one|part|thing|component|piece|assessment|item|bit)s?\s+)?(?:(?:that|which)\s+)?(?:(?:is|are|counts?|weighs?|has|have|worth|for)\s+)*(?:the\s+)?(?:least|smallest|lowest|lightest)(?:\s+(?:part|component|one|piece|assessment|item|bit|share|weight(?:age)?|percent(?:age)?|marks?))?(?:\s+(?:of|in|for)\s+(?:the\s+|this\s+)?[^?]{2,30})?\s*\?*\s*$", Loose),
        PsLeastZh = new(PsLeadZh + @"[^，,。？?]{0,10}?(?:哪|什么)[一个块部分项门样]{0,3}[^，,。？?]{0,4}?(?:占|比重|权重|分量?|分数)(?:得|的)?(?:比例|比重|分)?最(?:少|小|低|轻)[^，,。？?]{0,3}[？?。\s]*$|^\W*(?:那么?)?(?:占|分)(?:得|的)?最(?:少|小|低)的是(?:哪|什么)[^，,。？?]{0,4}[？?。\s]*$", RegexOptions.CultureInvariant),
        // "what is between quiz 1 and quiz 2", 「小测一和小测二之间有什么」
        PsBetweenEn = new(PsLeadEn + $@"(?:what(?:['’]?s|\s+is|\s+comes|\s+do\s+(?:i|we)\s+have)?|is\s+there\s+anything|anything|nothing)\s+(?:else\s+)?(?:there\s+)?(?:in\s+)?between\s+(?:the\s+)?(?<a>{PsPartEn})\s+and\s+(?:the\s+)?(?<b>{PsPartEn})\s*\?*\s*$", Loose),
        PsBetweenZh = new(PsLeadZh + $@"(?<a>{PsPartZh})(?:和|跟|与|到)(?<b>{PsPartZh})(?:之间|中间)(?:的?时间)?(?:还|都)?(?:有|是)(?:没有)?(?:什么|啥|哪些|别的)[^，,。？?]{{0,6}}[？?。\s]*$", RegexOptions.CultureInvariant),
        // "how much time is between the mid-term test and the assignment", 「期中和作业隔多久」
        PsGapEn = new(PsLeadEn + $@"(?:how\s+(?:much\s+time|long|many\s+weeks|far(?:\s+apart)?)\s+(?:is|are)\s+(?:(?:there|it)\s+)?(?:between\s+)?(?:the\s+)?(?<a>{PsPartEn})\s+and\s+(?:the\s+)?(?<b>{PsPartEn})(?:\s+apart)?)\s*\?*\s*$", Loose),
        PsGapZh = new(PsLeadZh + $@"(?<a>{PsPartZh})(?:考|交|做)?完?(?:了)?(?:之?后|以后)?(?:和|跟|与|到|离|距离?)(?<b>{PsPartZh})(?:之间|中间)?(?:的?时间)?(?:还|大概)?(?:隔|差|有|相隔|相差)(?:了|着)?(?:多久|多长时间?|几周|多少周|几个?(?:星期|礼拜))[^，,。？?]{{0,3}}[？?。\s]*$", RegexOptions.CultureInvariant),
        // 「作业、两次小测和期中一共占多少」, "how much are the quizzes and the midterm worth together": the program adds, and no model (12-27: one of two was added wrongly, and one had no sum at all)
        PsSumEn = new(PsLeadEn + $@"(?:how\s+(?:much|many\s+(?:marks?|points?|percent))|what(?:\s+percent(?:age)?)?)\s+(?:is|are|do|does)\s+(?<all>[^?]{{0,20}}?\b{PsPartEn}\b[^?]{{0,60}}\b{PsPartEn}\b[^?]{{0,12}}?)\s*(?:worth|count(?:s)?(?:\s+for)?|make(?:\s+up)?|add\s+up\s+to|come\s+to)?\s*(?:together|in\s+total|altogether|combined|in\s+all|all\s+together)?\s*\?*\s*$", Loose),
        PsSumZh = new(PsLeadZh + $@"(?<all>[^？?]{{0,8}}?{PsPartZh}[^？?]{{0,24}}{PsPartZh}[^？?]{{0,6}}?)(?:一共|总共|合起来|加起来|加在一起|合计|共)(?:占|有|是|算|值)?(?:了)?(?:多少|几)(?:分|%|％)?[^，,。？?]{{0,3}}[？?。\s]*$", RegexOptions.CultureInvariant),
        PsOfPart = new(@"\bhalf\b|\bquarter\b|\bthird\s+of\b|\d\s*%\s*(?:for|of|in|on)\b|\b(?:got|get|score[ds]?|with)\s+\d|一半|半数|[三四]分之|拿了?\d|考了?\d|得了?\d", Loose),
        PsSumWord = new(@"\b(?:together|in\s+total|altogether|combined|in\s+all|all\s+together|add\s+up|come\s+to|make\s+up)\b|[一总合]共|合起来|加起来|加在一起|合计", Loose),
        // "is week 8 itself in the midterm", "does the mid-term test cover week 8", 「期中考第8周吗」
        PsCoversEn = new(PsLeadEn + $@"(?:(?:does|do|will|would|is|are)\s+)(?:the\s+)?(?:(?<x>{PsPartEn})\s+(?:also\s+)?(?:cover|include|test)s?\s+week\s*(?<w>\d{{1,2}})|week\s*(?<w>\d{{1,2}})\s+(?:itself\s+|also\s+)?(?:covered\s+|included\s+)?(?:in|by)\s+(?:the\s+)?(?<x>{PsPartEn}))(?:\s+(?:too|also|as\s+well))?\s*\?*\s*$", Loose),
        PsCoversZh = new(PsLeadZh + $@"(?:(?<x>{PsPartZh})(?:会|要|也|还)*(?:考|包括|包含|覆盖|涵盖|有|算)(?:不考|不包括|没有)?(?:到|上)?第\s*(?<w>\d{{1,2}}|[一二三四五六七八九十]{{1,3}})\s*周(?:的)?(?:内容)?|第\s*(?<w>\d{{1,2}}|[一二三四五六七八九十]{{1,3}})\s*周(?:的)?(?:内容)?(?:在不在|在|算不算|算)(?<x>{PsPartZh})(?:的)?(?:范围)?(?:里|内)?)(?:吗|么|不)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // 「作业截止那周有没有小测」, "is there a quiz the week the assignment is due"
        PsSameWeekEn = new(PsLeadEn + $@"(?:is|are)\s+(?:the\s+)?(?<b>{PsPartEn})\s+(?:also\s+)?(?:in|on)\s+the\s+same\s+week\s+(?:as|with)\s+(?:the\s+)?(?<a>{PsPartEn})\s*\?*\s*$|" + PsLeadEn + $@"(?:is|are)\s+there\s+(?:also\s+)?(?:an?\s+|any\s+)?(?<b>{PsPartEn})\s+(?:in\s+|on\s+)?(?:the\s+)?(?:same\s+)?week\s+(?:that\s+|when\s+|of\s+|as\s+)?(?:the\s+)?(?<a>{PsPartEn})\b[^?]{{0,16}}\?*\s*$", Loose),
        PsSameWeekZh = new(PsLeadZh + $@"(?<a>{PsPartZh})(?:和|跟|与)(?<b>{PsPartZh})(?:是不是|是|都)?(?:在|撞在)?同一?个?(?:周|星期|礼拜)(?:里|考|交)?(?:吗|么|吧)?[？?。\s]*$|" + PsLeadZh + $@"(?<a>{PsPartZh})(?:的)?(?:截止|要?交|考)?(?:的)?(?:那|同)一?个?(?:周|星期|礼拜)(?:里|内)?(?:还|也|会|会不会)?(?:有没有|有|要考|考不考|是不是(?:还)?有)(?:别的)?(?<b>{PsPartZh})(?:吗|么|没有?|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // 「期中占的比小测多多少」, "how much more is the midterm worth than the quizzes"
        PsMoreEn = new(PsLeadEn + $@"how\s+much\s+(?<m>more|less)\s+(?:is|does|are|do)\s+(?:the\s+)?(?<a>{PsPartEn})\s+(?:worth\s+|counts?\s+)?(?:than|compared\s+(?:to|with))\s+(?:the\s+|a\s+|both\s+|one\s+)?(?<b>{PsPartEn})\b[^?]{{0,12}}\?*\s*$", Loose),
        PsMoreZh = new(PsLeadZh + $@"(?<a>{PsPartZh})(?:占)?(?:的|得)?(?:比重|分数?|比例|占比)?比(?:两次|两个)?(?<b>{PsPartZh})(?:占)?(?:的|得)?(?<m>多|高|大|重|少|低|小|轻)(?:了|出|占)?(?:多少|几)[^，,。？?]{{0,4}}[？?。\s]*$", RegexOptions.CultureInvariant),
        // "is there anything after the midterm besides the final", 「期中之后除了期末还有啥」
        PsAfterEn = new(PsLeadEn + $@"(?:is\s+there\s+anything|anything|what(?:['’]?s|\s+is|\s+comes|\s+else\s+is(?:\s+there)?)?)\s+(?:else\s+|left\s+)?(?:there\s+)?after\s+(?:the\s+)?(?<a>{PsPartEn})(?:\s+(?:besides|except(?:\s+for)?|apart\s+from|other\s+than|and\s+before)\s+(?:the\s+)?(?<b>{PsPartEn}))?\s*\?*\s*$", Loose),
        PsAfterZh = new(PsLeadZh + $@"(?<a>{PsPartZh})(?:之后|以后|后面|后|完)(?:[，,\s]*除了(?<b>{PsPartZh})(?:以外|之外|外)?)?[，,\s]*(?:还|都)?有(?:没有)?(?:什么|啥|哪些|别的)(?:要(?:考|交|做)的?|东西|考试)?(?:吗|呢|没)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "does the late penalty count weekends", "an hour late", "is the penalty out of 20 or out of 100", 「迟交算周末吗」
        PsLateEn = new(@"\b(?:late|penalt(?:y|ies)|deduct\w*|minus)\b", Loose),
        PsLateZh = new(@"迟交|晚交|扣分|迟到交|交晚|(?:晚|迟)[一两半\d]+个?(?:小时|钟头|分钟)(?:交|(?=.*(?:算|扣|罚|作业|报告|截止)))", RegexOptions.CultureInvariant),
        PsLateWhat = new(@"(?<end>\bweekends?\b|周末|周六日|双休)|(?<holiday>\b(?:public\s+)?holidays?\b|假期|放假|节假日)|(?<hour>\b(?:an|one|two|three|a\s+few|half\s+an|\d{1,2})\s+hours?\b|\bminutes?\b|\bhalf\s+a\s+day\b|[一两半几\d]+个?(?:小时|钟头|分钟)|半天)|(?<of>\bout\s+of\s+(?:the\s+)?\d+|\bof\s+(?:the\s+)?(?:total|full|whole)\b|按(?:哪个|什么|多少)|满分|总分)", Loose);

    private static readonly Regex PsPart = new($@"\b{PsPartEn}\b|{PsPartZh}", Loose),
        // "is 50 the max i can lose in the final", 「期末最多能丢多少分」
        PsMostEn = new(PsLeadEn + $@"(?:(?:is|are)\s+(?<n>\d{{1,3}})\s*(?:%|percent|marks?|points?)?\s+(?:the\s+)?(?:max(?:imum)?|most)|what(?:['’]?s|\s+is)\s+the\s+(?:max(?:imum)?|most)(?:\s+(?:marks?|points?))?)\s+(?:that\s+)?(?:i|you|we)\s+(?:can|could)\s+(?:lose|get|score|earn)\s+(?:in|on|for|from)\s+(?:the\s+)?(?<x>{PsPartEn})\s*\?*\s*$", Loose),
        PsMostZh = new(PsLeadZh + $@"(?<x>{PsPartZh})最多(?:也?就?)?(?:能|会|可以)?(?:丢|扣|拿|得|考)(?:到|掉)?(?:(?<n>\d{{1,3}})|多少|几)\s*分?[^，,。？?]{{0,4}}[？?。\s]*$", RegexOptions.CultureInvariant),
        // "which weeks have a quiz", 「哪几周有小测」
        PsWeeksEn = new(PsLeadEn + $@"(?:which|what)\s+weeks?\s+(?:have|has|had|do\s+we\s+have)\s+(?:an?\s+|the\s+|any\s+|our\s+)?(?<x>{PsPartEn})\s*(?:in|on)?\s*\?*\s*$", Loose),
        PsWeeksZh = new(PsLeadZh + $@"(?:哪[几些]?|什么)个?(?:周|星期)(?:会|要)?(?:有|考|交)(?<x>{PsPartZh})[^，,。？?]{{0,2}}[？?。\s]*$", RegexOptions.CultureInvariant);

    /// <summary>Which parts of the course a phrase speaks of: "both quizzes" are two, "quiz 1" is one.</summary>
    private static List<int> PsWhich(string phrase, List<string> called) =>
        [.. PsPart.Matches(phrase).SelectMany(m => Regex.IsMatch(m.Value, @"^(?:quiz(?:zes)?|tests?|小测验?|测验|assignments|labs|reports|essays|projects)$", Loose) && called.Count(n => CaIs(n, m.Value)) > 1
            ? called.Select((n, i) => (n, i)).Where(x => CaIs(x.n, m.Value)).Select(x => x.i) : [PlanTable.PartOf(m.Value, called)]).Where(i => i >= 0).Distinct().OrderBy(i => i)];

    /// <summary>A part of the grade stands in a row of the plan by its own name: "Week 13 Exam", "Week 13 Moot".</summary>
    private static bool PsInRow(string row, string part) => PlanTable.NamesOf(part).Take(3).Any(g => g.Any(n => PlanTable.Has(row, n)));

    /// <summary>What the plan holds, worked out by the program. Null when the sentence asks for none of it, or no one plan is meant.</summary>
    private async Task<ChatReply?> PlanSumsAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 5 or > 140 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" } || ChangeAsked.IsMatch(message) || RkPutsDown.IsMatch(message) || MeantIs(MeaningReader.Text)) return null;
        var english = !message.Any(SearchTerms.IsCjk);
        Match On(Regex en, Regex zh) => (english ? en : zh).Match(message);
        var (before, half, least, between, gap) = (On(PsBeforeEn, PsBeforeZh), On(PsHalfEn, PsHalfZh), On(PsLeastEn, PsLeastZh), On(PsBetweenEn, PsBetweenZh), On(PsGapEn, PsGapZh));
        var (covers, same, more, after) = (On(PsCoversEn, PsCoversZh), On(PsSameWeekEn, PsSameWeekZh), On(PsMoreEn, PsMoreZh), On(PsAfterEn, PsAfterZh));
        var (most, weeks) = (On(PsMostEn, PsMostZh), On(PsWeeksEn, PsWeeksZh));
        var sum = PsSumWord.IsMatch(message) && !PsOfPart.IsMatch(message) ? On(PsSumEn, PsSumZh) : Match.Empty;
        var late = (english ? PsLateEn : PsLateZh).IsMatch(message) && PsLateWhat.Match(message) is { Success: true } lateWhat ? lateWhat : Match.Empty;
        if (before.Success && (!PsMarksAsked.IsMatch(message) || english && !Regex.IsMatch(message, @"\bhow\s+(?:much|many)\b|\b(?:count|worth|marks?|points?|percent|grade|score)\b", Loose))) before = Match.Empty;   // "what do i have before the final": what is on
        if (least.Success && english && !PlanJustTalkedOf() && !Regex.IsMatch(message, @"\b(?:worth|counts?|part|component|assessment|marks?|percent\w*|weight\w*|share)\b", Loose)) least = Match.Empty;
        if (!before.Success && !half.Success && !least.Success && !between.Success && !gap.Success && !covers.Success && !same.Success && !more.Success && !after.Success && !late.Success && !most.Success && !weeks.Success && !sum.Success && !ElHalfDay.IsMatch(message)) return null;
        if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
        var parts = PlanTable.SharesIn(pages).Parts;
        var called = parts.Select(p => p.Name).ToList();
        int? WeekOf(string part) => PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, part) { Due = true }, pages) is { Count: > 0 } rows ? rows[0].Week : null;
        ChatReply Told(string text, IEnumerable<KnowledgeHit> hits)
        {
            CaTalked(document);
            var its = hits.DistinctBy(h => (h.DocumentId, h.Page)).ToList();
            return Program(message, ChatReply.Of(text), "plain-plan") with { Sources = SourcesOf(its), Retrieval = PlanTrace(its.Count) };
        }

        List<(string Name, double Share)> Rows(IEnumerable<int> of) => [.. of.Select(i => (parts[i].Name, parts[i].Share))];
        var whole = parts.Count > 1 && parts.Sum(p => p.Share) is > 95 and < 105;

        if (before.Success && whole && PsWhich(before.Groups["x"].Value, called) is [var last])
        {
            var its = WeekOf(called[last]);
            // the final is after everything, also when the plan gives no week for it
            var earlier = Enumerable.Range(0, parts.Count).Where(i => i != last && (its is null ? Regex.IsMatch(called[last], "final|期末", Loose) : WeekOf(called[i]) is { } w ? w < its : !Regex.IsMatch(called[i], "final|期末", Loose))).ToList();
            return earlier.Count == 0 ? null : Told(FrameMessages.T392(called[last], Rows(earlier)), earlier.Select(i => parts[i].Hit));
        }

        if (most.Success && PsWhich(most.Groups["x"].Value, called) is [var its1]) return Told(FrameMessages.T402(called[its1], parts[its1].Share, most.Groups["n"].Success ? double.Parse(most.Groups["n"].Value, CultureInfo.InvariantCulture) : null), [parts[its1].Hit]);
        if (weeks.Success && PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, weeks.Groups["x"].Value.Trim()), pages) is { Count: > 0 } inWeeks && inWeeks.Select(w => w.Week).Distinct().Count() > 1)
            return Told(FrameMessages.T403(weeks.Groups["x"].Value.Trim(), inWeeks.DistinctBy(w => w.Text).Select(w => w.Text.Trim()).ToList(), inWeeks.Select(w => w.Week).Distinct().OrderBy(w => w).ToList()), inWeeks.Select(w => w.Hit));
        if (sum.Success && PsWhich(sum.Groups["all"].Value, called) is { Count: > 1 } added && PsPart.Matches(sum.Groups["all"].Value).Count > 1 && PsPart.Matches(sum.Groups["all"].Value).All(m => PsWhich(m.Value, called).Count > 0)
            && !(added.Count == 2 && PlanTable.Read(message) is { What: PlanTable.Want.Together }))   // two of them, each by its name: told with the lines of the plan, as ever (PlanMarks.cs)
            return Told(FrameMessages.T418(Rows(added)), added.Select(i => parts[i].Hit));
        if (half.Success && !ElHalfDay.IsMatch(message) && PsWhich(message, called) is { Count: > 0 } halves) return Told(FrameMessages.T395(Rows(halves)), halves.Select(i => parts[i].Hit));
        if (least.Success && whole && parts.Min(p => p.Share) is var low && Enumerable.Range(0, parts.Count).Where(i => Math.Abs(parts[i].Share - low) < 0.001).ToList() is var lowest) return Told(FrameMessages.T396(Rows(lowest)), lowest.Select(i => parts[i].Hit));
        if (more.Success && PsWhich(more.Groups["a"].Value, called) is { Count: > 0 } first && PsWhich(more.Groups["b"].Value, called) is { Count: > 0 } second && !first.Intersect(second).Any())
            return Told(FrameMessages.T399(Rows(first), Rows(second)), first.Concat(second).Select(i => parts[i].Hit));

        if (gap.Success || between.Success)
        {
            var at = gap.Success ? gap : between;
            var (a, b) = (at.Groups["a"].Value.Trim(), at.Groups["b"].Value.Trim());
            if (WeekOf(a) is not { } wa || WeekOf(b) is not { } wb) return null;
            if (gap.Success) return Told(FrameMessages.T331(a, b, Math.Abs(wa - wb), (wa, null), (wb, null)), pages.Take(1));
            var (from, until) = (Math.Min(wa, wb), Math.Max(wa, wb));
            var rows = WeekAsked.RowsOf(pages).Where(r => r.Week > from && r.Week < until && CaParts.IsMatch(r.Text)).DistinctBy(r => r.Text).Take(8).ToList();
            return Told(FrameMessages.T397((a, wa), (b, wb), rows.Select(r => r.Text.Trim()).ToList()), rows.Select(r => r.Hit).DefaultIfEmpty(pages[0]));
        }

        if (same.Success && WeekOf(same.Groups["a"].Value.Trim()) is { } week)
        {
            var other = same.Groups["b"].Value.Trim();
            var rows = PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, other), pages);
            return rows.Count == 0 ? null : Told(FrameMessages.T398((same.Groups["a"].Value.Trim(), week), other, rows.Select(r => r.Week).Distinct().OrderBy(w => w).ToList()), rows.Select(r => r.Hit));
        }

        if (covers.Success && (int.TryParse(covers.Groups["w"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var wanted) || SpokenTimes.NumberIn(covers.Groups["w"].Value) is { } spoken && (wanted = spoken) > 0)
            && PlanTable.CoveredBy(covers.Groups["x"].Value.Trim(), pages) is { Scope: true } scope && WeekAsked.AboutWeeks(scope.Line) is var (since, till, _))
            {
                // 「第八周之前的内容都考吗 包不包括第八周」: all before it, and not that week itself (12-28)
                if (wanted == till + 1 && Regex.IsMatch(PkTyped(message) ?? message, @"周?(?:之前|以前|前面)的?.{0,8}(?:都|全)|\b(?:everything|all)\b.{0,24}\bbefore\b|\bup\s+to\s+week\b", Loose))
                    return Told(FrameMessages.T453(covers.Groups["x"].Value.Trim(), wanted, since, till, scope.Line.Trim()), [scope.Hit]);
                return Told(FrameMessages.T394(wanted >= since && wanted <= till, covers.Groups["x"].Value.Trim(), wanted, since, till, scope.Line.Trim()), [scope.Hit]);
            }

        if (after.Success)
        {
            var a = after.Groups["a"].Value.Trim();
            // one that stands in the calendar has its day there, and the calendar tells what comes after it
            if (!after.Groups["b"].Success && (await AheadAsync(ct).ConfigureAwait(false)).Any(x => !x.Task && PlanTable.KindIn(x.Title) is { } kind && PlanTable.KindIn(a) == kind)) return null;
            if (WeekOf(a) is not { } wa) return null;
            var without = after.Groups["b"].Success ? after.Groups["b"].Value.Trim() : null;
            var rows = WeekAsked.RowsOf(pages).Where(r => r.Week > wa && (CaParts.Matches(r.Text) is { Count: > 0 } its && (without is null || its.Any(m => !CaIs(without, m.Value))) || called.Any(c => PsInRow(r.Text, c) && (without is null || !CaIs(without, c))))).DistinctBy(r => r.Text).Take(8).ToList();
            return Told(FrameMessages.T401((a, wa), without, rows.Select(r => r.Text.Trim()).ToList()), rows.Select(r => r.Hit).DefaultIfEmpty(pages[0]));
        }

        // 「作业迟了两天半」: what the plan says of whole days (EverydayLast.cs)
        if (NwReader && ElHalfDay.Match(message) is { Success: true } half9 && !half9.Groups["z"].Success && PlanFacts.SpeaksOfLate(message) && PlanTable.LateRules(pages) is { Count: > 0 } rules9 && ElHalfDayLate(PkRead(pages), message, !english) is { } halves9) return Told(halves9, [rules9[0].Hit]);
        if (late.Success && PlanTable.LateRules(pages) is { Count: > 0 } rules)
        {
            var kind = late.Groups["end"].Success ? "end" : late.Groups["holiday"].Success ? "holiday" : late.Groups["hour"].Success ? "hour" : "of";
            // 「Late work: 2% per hour」: five hours are counted elsewhere (PlainAsked.cs)
            if (kind == "hour" && rules.Any(r => PlainRead.PerHourIn(r.Text) is not null)) return null;
            // a rule that tells it answers by itself
            if (rules.Any(r => PsLateWhat.Matches(r.Text).Any(m => m.Groups[kind].Success))) return null;
            var lecturer = PlanFact.Said(PlanClause.Want.Teacher, pages) is { } fact ? PlanFact.Answer(fact).Split('\n')[0] : null;
            return Told(FrameMessages.T393(rules[0].Text.Trim(), kind, lecturer), [rules[0].Hit]);
        }

        return null;
    }
}

public static partial class FrameMessages
{
    private static string PsList(IReadOnlyList<(string Name, double Share)> rows) => string.Join(PromptLanguage.A("、", ", ", ", "), rows.Select(r => $"{Shown(r.Name)} {CaN(r.Share)}%"));

    /// <summary>What the parts before an exam make together.</summary>
    public static string T392(string exam, IReadOnlyList<(string Name, double Share)> rows)
    {
        var sum = rows.Sum(r => r.Share);
        return PromptLanguage.A($"{Shown(exam)}之前的部分一共 {CaN(sum)}%：{PsList(rows)}。都拿满就是 {CaN(sum)} 分（总分按 100 算）。这是照课程计划加出来的。",
            $"Before the {Shown(exam)}: {CaN(sum)}% in all ({PsList(rows)}). With full marks that is {CaN(sum)} of 100. Added up from the course plan.",
            $"Sebelum {Shown(exam)}: {CaN(sum)}% kesemuanya ({PsList(rows)}). Dengan markah penuh, {CaN(sum)} daripada 100. Dijumlahkan daripada rancangan kursus.");
    }

    /// <summary>The parts the student named, together.</summary>
    public static string T418(IReadOnlyList<(string Name, double Share)> rows)
    {
        var sum = rows.Sum(r => r.Share);
        return PromptLanguage.A($"一共 {CaN(sum)}%：{PsList(rows)}。这是照课程计划加出来的。", $"{CaN(sum)}% in all: {PsList(rows)}. Added up from the course plan.", $"{CaN(sum)}% kesemuanya: {PsList(rows)}. Dijumlahkan daripada rancangan kursus.");
    }

    /// <summary>What the late rule does not say.</summary>
    public static string T393(string rule, string kind, string? lecturer)
    {
        var ask = lecturer is { Length: > 0 } ? PromptLanguage.A($"问老师最准：{lecturer}", $" Ask your lecturer: {lecturer}", $" Tanya pensyarah anda: {lecturer}") : PromptLanguage.A("问老师最准。", " Ask your lecturer.", " Tanya pensyarah anda.");
        var what = kind switch
        {
            "end" => PromptLanguage.A("周末算不算，资料里没有写。", "It does not say whether weekends count.", "Ia tidak menyatakan sama ada hujung minggu dikira."),
            "holiday" => PromptLanguage.A("放假的日子算不算，资料里没有写。", "It does not say whether holidays count.", "Ia tidak menyatakan sama ada hari cuti dikira."),
            "hour" => PromptLanguage.A("不到一天怎么算，资料里没有写，多半会按一天算。", "It does not say how less than a day counts; often it is taken as a whole day.", "Ia tidak menyatakan cara mengira masa yang kurang daripada sehari."),
            _ => PromptLanguage.A("按哪个总分来扣，资料里没有写。", "It does not say what the percentage is taken from.", "Ia tidak menyatakan peratusan itu diambil daripada jumlah yang mana."),
        };
        return PromptLanguage.A($"资料里写的是「{rule}」。{what}{ask}", $"The material says: \"{rule}\". {what}{ask}", $"Bahan menyatakan: \"{rule}\". {what}{ask}");
    }

    /// <summary>Whether a week belongs to what a test is about.</summary>
    public static string T394(bool yes, string test, int week, int from, int until, string line) => PromptLanguage.A(
        $"{(yes ? "考" : "不考")}。{Shown(test)}考第 {from} 到第 {until} 周，第 {week} 周{(yes ? "在里面" : "不在里面")}。资料里写的是「{line}」。",
        $"{(yes ? "Yes" : "No")}: the {Shown(test)} is about weeks {from} to {until}, {(yes ? $"and week {week} is one of them" : $"not week {week}")}. The material says: \"{line}\".",
        $"{(yes ? "Ya" : "Tidak")}: {Shown(test)} meliputi minggu {from} hingga {until}. Bahan menyatakan: \"{line}\".");

    /// <summary>A task of which a part is done.</summary>
    public static string T404(string line) => PromptLanguage.A($"那先不标完成，它还在任务里：{line}。全部做完了告诉我一声就行。", $"Then it stays open: {line}. Tell me when all of it is done.", $"Jadi ia kekal terbuka: {line}. Beritahu saya apabila semuanya siap.");

    /// <summary>An entry of the calendar that somebody wants to tick off.</summary>
    public static string T407(string line) => PromptLanguage.A($"这是日历里的日程，日程没有「完成」这个标记：{line}。留着就行；不想留的话，在「{InterfaceNames.Calendar}」页删掉。",
        $"That is an entry of the calendar, and entries are not marked as done: {line}. It can simply stay; to take it away, delete it on the {InterfaceNames.Calendar} page.",
        $"Itu entri kalendar, dan entri tidak ditanda siap: {line}. Biarkan sahaja, atau padamkannya di halaman {InterfaceNames.Calendar}.");

    /// <summary>How many times a thing stands in the calendar, in the tasks and on the cards.</summary>
    public static string T405(string name, IReadOnlyList<string> lines) => lines.Count == 1
        ? PromptLanguage.A($"「{Shown(name)}」只有一条，没有重复：{lines[0]}。", $"There is only one \"{Shown(name)}\": {lines[0]}.", $"Hanya ada satu \"{Shown(name)}\": {lines[0]}.")
        : PromptLanguage.A($"「{Shown(name)}」有 {lines.Count} 条：", $"There are {lines.Count} of \"{Shown(name)}\":", $"Ada {lines.Count} \"{Shown(name)}\":") + string.Concat(lines.Select(l => "\n- " + l));

    /// <summary>Whether a day is a holiday, by the holidays the program knows.</summary>
    public static string T406(DateTime day, string? holiday) => PromptLanguage.A(
        holiday is null ? $"{AnswerDates.Day(day, day, "zh")}不是我知道的节日。放不放假以学校的校历为准。" : $"是，{AnswerDates.Day(day, day, "zh")}是{holiday}。放不放假以学校的校历为准。",
        holiday is null ? $"Not one that I know of: {AnswerDates.Day(day, day, "en")} is an ordinary day. Your university's own calendar counts." : $"Yes: {AnswerDates.Day(day, day, "en")} is {holiday}. Your university's own calendar tells whether there are classes.",
        holiday is null ? $"Bukan cuti yang saya tahu: {AnswerDates.Day(day, day, "ms")}. Rujuk kalendar universiti anda." : $"Ya: {AnswerDates.Day(day, day, "ms")} ialah {holiday}. Rujuk kalendar universiti anda.");

    /// <summary>The most a part can bring or cost.</summary>
    public static string T402(string part, double share, double? said) => PromptLanguage.A(
        $"{(said is null ? string.Empty : Math.Abs(said.Value - share) < 0.001 ? "对，" : "不对，")}{Shown(part)}占 {CaN(share)}%，最多就是 {CaN(share)} 分（总分按 100 算）。",
        $"{(said is null ? "The" : Math.Abs(said.Value - share) < 0.001 ? "Yes: the" : "No: the")} {Shown(part)} counts {CaN(share)}%, so it is {CaN(share)} marks of the 100 at most.",
        $"{(said is null ? string.Empty : Math.Abs(said.Value - share) < 0.001 ? "Ya: " : "Tidak: ")}{Shown(part)} membawa {CaN(share)}%, jadi paling banyak {CaN(share)} daripada 100 markah.");

    /// <summary>The weeks a part falls in.</summary>
    public static string T403(string part, IReadOnlyList<string> rows, IReadOnlyList<int> weeks) => PromptLanguage.A($"第 {string.Join("、", weeks)} 周。资料里写着：", $"{(weeks.Count == 1 ? "Week" : "Weeks")} {string.Join(" and ", weeks)}. The materials say:", $"Minggu {string.Join(" dan ", weeks)}. Bahan menyatakan:") + string.Concat(rows.Select(r => "\n- " + r));

    /// <summary>Half of a part, in marks of the total.</summary>
    public static string T395(IReadOnlyList<(string Name, double Share)> rows)
    {
        var sum = rows.Sum(r => r.Share) / 2;
        var each = string.Join(PromptLanguage.A("，", ", ", ", "), rows.Select(r => PromptLanguage.A($"{Shown(r.Name)}占 {CaN(r.Share)}%，一半是 {CaN(r.Share / 2)} 分", $"half of the {Shown(r.Name)} ({CaN(r.Share)}%) is {CaN(r.Share / 2)} marks", $"separuh daripada {Shown(r.Name)} ({CaN(r.Share)}%) ialah {CaN(r.Share / 2)} markah")));
        return char.ToUpperInvariant(each[0]) + each[1..] + (rows.Count < 2 ? string.Empty : PromptLanguage.A($"，加起来 {CaN(sum)} 分", $": {CaN(sum)} together", $": {CaN(sum)} kesemuanya")) + PromptLanguage.A("（总分按 100 算）。这是算出来的，以老师说的为准。", " (of 100 in all). This is worked out from the plan: your lecturer's figure is the one that counts.", " (daripada 100). Ini hasil kiraan; angka pensyarah anda yang muktamad.");
    }

    public static string T396(IReadOnlyList<(string Name, double Share)> rows) => rows.Count == 1
        ? PromptLanguage.A($"占得最少的是{Shown(rows[0].Name)}：{CaN(rows[0].Share)}%。", $"The {Shown(rows[0].Name)} counts the least: {CaN(rows[0].Share)}%.", $"{Shown(rows[0].Name)} paling kecil: {CaN(rows[0].Share)}%.")
        : PromptLanguage.A($"占得最少的是{string.Join("和", rows.Select(r => Shown(r.Name)))}，各 {CaN(rows[0].Share)}%。", $"{string.Join(" and ", rows.Select(r => Shown(r.Name)))} count the least: {CaN(rows[0].Share)}% each.", $"{string.Join(" dan ", rows.Select(r => Shown(r.Name)))} paling kecil: {CaN(rows[0].Share)}% setiap satu.");

    /// <summary>What the plan has between two parts, by the weeks.</summary>
    public static string T397((string Name, int Week) a, (string Name, int Week) b, IReadOnlyList<string> rows)
    {
        var span = PromptLanguage.A($"{Shown(a.Name)}（第 {a.Week} 周）和{Shown(b.Name)}（第 {b.Week} 周）之间", $"Between {Shown(a.Name)} (week {a.Week}) and {Shown(b.Name)} (week {b.Week})", $"Antara {Shown(a.Name)} (minggu {a.Week}) dan {Shown(b.Name)} (minggu {b.Week})");
        return rows.Count == 0 ? span + PromptLanguage.A("，计划里没有别的考试或要交的东西。", " the plan has no other test and nothing to hand in.", " tiada ujian lain atau kerja untuk dihantar.")
            : span + PromptLanguage.A("，计划里有：", " the plan has:", " rancangan ada:") + string.Concat(rows.Select(r => "\n- " + r));
    }

    /// <summary>Whether one part falls in the week of another.</summary>
    public static string T398((string Name, int Week) a, string other, IReadOnlyList<int> weeks)
    {
        var yes = weeks.Contains(a.Week);
        return PromptLanguage.A($"{(yes ? "有" : "没有")}。{Shown(a.Name)}在第 {a.Week} 周，{Shown(other)}在第 {string.Join("、", weeks)} 周。这是照课程计划看的。",
            $"{(yes ? "Yes" : "No")}: the {Shown(a.Name)} is in week {a.Week}, the {Shown(other)} in {(weeks.Count == 1 ? "week " : "weeks ")}{string.Join(" and ", weeks)}. This goes by the course plan.",
            $"{(yes ? "Ya" : "Tidak")}: {Shown(a.Name)} dalam minggu {a.Week}, {Shown(other)} dalam minggu {string.Join(" dan ", weeks)}.");
    }

    /// <summary>How much more one part counts than another.</summary>
    public static string T399(IReadOnlyList<(string Name, double Share)> a, IReadOnlyList<(string Name, double Share)> b)
    {
        static string Of(IReadOnlyList<(string Name, double Share)> rows) => rows.Count == 1 ? $"{Shown(rows[0].Name)} {CaN(rows[0].Share)}%" : PromptLanguage.A($"{string.Join("和", rows.Select(r => Shown(r.Name)))}一共 {CaN(rows.Sum(r => r.Share))}%", $"{string.Join(" and ", rows.Select(r => Shown(r.Name)))} {CaN(rows.Sum(r => r.Share))}% together", $"{string.Join(" dan ", rows.Select(r => Shown(r.Name)))} {CaN(rows.Sum(r => r.Share))}% bersama");
        var by = a.Sum(r => r.Share) - b.Sum(r => r.Share);
        string By(double d) => Math.Abs(d) < 0.001 ? PromptLanguage.A("一样多", "the same", "sama") : d > 0 ? PromptLanguage.A($"多 {CaN(d)}%", $"{CaN(d)}% more", $"{CaN(d)}% lebih") : PromptLanguage.A($"少 {CaN(-d)}%", $"{CaN(-d)}% less", $"{CaN(-d)}% kurang");
        // two quizzes of 5% each: with one of them the difference is another
        var one = b.Count > 1 && b.All(r => Math.Abs(r.Share - b[0].Share) < 0.001) ? PromptLanguage.A($"只跟其中一次比，{By(a.Sum(r => r.Share) - b[0].Share)}。", $" Against one of them alone: {By(a.Sum(r => r.Share) - b[0].Share)}.", $" Berbanding satu sahaja: {By(a.Sum(r => r.Share) - b[0].Share)}.") : string.Empty;
        return PromptLanguage.A($"{By(by)}：{Of(a)}，{Of(b)}。{one}", $"{char.ToUpperInvariant(By(by)[0]) + By(by)[1..]}: {Of(a)}, {Of(b)}.{one}", $"{By(by)}: {Of(a)}, {Of(b)}.{one}");
    }

    /// <summary>What the plan has after a part, by the weeks.</summary>
    public static string T401((string Name, int Week) a, string? without, IReadOnlyList<string> rows)
    {
        var head = PromptLanguage.A($"{Shown(a.Name)}（第 {a.Week} 周）以后，{(without is null ? string.Empty : $"除了{Shown(without)}，")}", $"After the {Shown(a.Name)} (week {a.Week}){(without is null ? string.Empty : $", besides the {Shown(without)},")} ", $"Selepas {Shown(a.Name)} (minggu {a.Week}) ");
        return rows.Count == 0 ? head + PromptLanguage.A("计划里没有别的考试或要交的东西。", "the plan has no other test and nothing to hand in.", "tiada ujian lain atau kerja untuk dihantar.")
            : head + PromptLanguage.A("计划里还有：", "the plan has:", "rancangan ada:") + string.Concat(rows.Select(r => "\n- " + r));
    }
}
