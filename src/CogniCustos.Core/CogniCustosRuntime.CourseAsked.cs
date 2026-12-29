using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-26: questions about a course that need its plan and the calendar together: which tests there are, whether it will be passed, what is needed in the final, whether something is due on a day.
public sealed partial class CogniCustosRuntime
{
    private const string CaKindEn = @"(?:tests?|quiz(?:zes)?|exams?|assignments?|projects?|assessments?|midterms?|mid-terms?|finals?|lab\s+reports?|presentations?)";
    private const string CaKindZh = @"(?:考试|测验|小测验?|期中(?:考试)?|期末(?:考试)?|作业|项目|报告|考核|展示)";

    private static readonly Regex
        // "which tests and exams are in the ABC221 plan", "how many quizzes does ABC221 have", "what is in the ABC221 plan about the tests and the exam"
        CaListEn = new($@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*(?:(?:what|which|list|show(?:\s+me)?)\s+(?:the\s+|all\s+(?:the\s+)?)?(?<k>{CaKindEn}(?:\s*(?:,|and|or|&)\s*(?:the\s+)?{CaKindEn})*)\s+(?:(?:are|is)\s+(?:there\s+)?(?:in|for|of)|does|do\s+i\s+have\s+(?:in|for)|(?:of|in|for))\s+[^?]{{2,60}}|(?<n>how\s+many)\s+(?<k>{CaKindEn}(?:\s*(?:,|and|or|&)\s*(?:the\s+)?{CaKindEn})*)\s+(?:are\s+(?:there\s+)?(?:in|for)|does|do\s+(?:i|we)\s+have\s+(?:in|for)|(?:in|for))\s+[^?]{{2,60}}|what\s+(?:is|does)\s+(?:in\s+)?(?:the\s+)?[^?]{{0,40}}?\bplan\b[^?]{{0,20}}?\s+(?:say\s+)?about\s+(?:the\s+)?(?<k>{CaKindEn}(?:\s*(?:,|and|or|&)\s*(?:the\s+)?{CaKindEn})*))\s*\??\s*$", Loose),
        CaListZh = new($@"^\W*(?:那么?|请问|列(?:一下|出)?|说(?:一下|说))?[^，,。？?]{{0,24}}?(?:(?:里|中)?(?:一共|总共)?(?:有|关于)(?:哪些|什么|啥|(?<n>几[次个场]|多少[次个场]))?(?<k>{CaKindZh}(?:(?:和|跟|与|、|还有|以及){CaKindZh})*)(?:的(?:内容|安排)?)?(?:是什么|有哪些|写了(?:什么|啥)|怎么写的?)?|的(?<k>{CaKindZh}(?:(?:和|跟|与|、|还有|以及){CaKindZh})*)(?:有哪些|有(?<n>几[次个场]|多少[次个场])))[？?。\s]*$", RegexOptions.CultureInvariant),
        // "what's coming up for ABC221"
        CaAheadEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?)[,\s]+)*what(?:['’]?s|\s+is|\s+do\s+i\s+have)?\s+(?:still\s+)?(?:coming(?:\s+up)?|next|ahead|left)\s+(?:for|in|with|on)\s+(?<c>(?:the\s+|my\s+)?[^?]{3,50}?)(?:\s+(?:course|class|module))?\s*\??\s*$", Loose),
        CaAheadZh = new(@"^\W*(?:那么?)?(?<c>[A-Za-z]{2,4}\s?\d{2,4}|[^，,。？?的]{2,12}?(?:这?门?课))(?:的)?(?:接下来|后面|之后|最近|还)(?:还)?有(?:什么|啥|哪些)(?:要做的?|安排|事|考试|要交的?)?(?:吗|呢)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "do you think i can pass ABC221", 「我ABC221能过吗」
        CaLostEn = new(@"^(?=.*\b(?:flop(?:ped|s)?|fail(?:ed|s)?|bomb(?:ed)?|mess(?:ed)?\s+up|screw(?:ed)?\s+up|tank(?:ed)?|skip(?:ped)?|miss(?:ed)?|zero|don['’]?t\s+(?:do|sit|take)|go(?:es)?\s+(?:wrong|bad(?:ly)?)|without|0\s+(?:for|in)|skipping)\b).*(?:\bhow\s+(?:much|many\s+\w+)\s+(?:do|would|will|can|could|did)\s+i\s+(?:still\s+)?(?:lose|get|have\s+left)|\bhow\s+(?:much|many\s+\w+)\s+(?:is|are)\s+(?:there\s+)?left|\b(?:still\s+)?leave\s+me\s+\d|\bwhat(?:['’]?s|\s+is)?\s+(?:the\s+)?(?:most|max(?:imum)?|best)\b)", Loose),
        CaLostZh = new(@"(?:没有(?=小测|期中|期末|作业|项目|报告)|少了(?=小测|期中|期末|作业)|考砸|砸了|挂了|没考|不考|零分|0分|没去|不去|翻车|考糊|没做|不做|没交|不交)[^？?]{0,8}(?:还剩|还能|能拿|能得|最多|会丢|丢|扣掉?|少掉?|损失|剩)[^？?]{0,6}(?:多少|几)分?", RegexOptions.CultureInvariant),
        CaParts = new(@"\b(?:quiz(?:zes)?|mid-?\s?terms?|assignments?|finals?|tests?|projects?|labs?|reports?|essays?)(?:\s*\d{1,2})?\b|(?:两次|两个)?(?:小测|期中|期末|作业|项目|实验|报告|测验)(?:[一二三]|\s?\d)?", Loose),
        CaPassEn = new(@"\b(?:will|can|could|would|do\s+you\s+think|am|gonna|going\s+to|chances?|think)\b[^?]{0,40}\b(?:pass|fail(?:ing)?|flunk)\b", Loose),
        CaRuleEn = new(@"\b(?:open[-\s]?book|closed?[-\s]?book|open[-\s]?notes?|cheat\s?sheets?|formula\s+sheets?|calculators?|multiple[-\s]choice|mcqs?|essay\s+questions?|short\s+answers?|online|in\s+person|physical|proctored|negative\s+marking|bonus(?:\s+marks?)?|curved?|how\s+many\s+(?:questions|pages))\b", Loose),
        CaRuleZh = new(@"开卷|闭卷|计算器|公式表|小抄|选择题|简答题|论述题|问答题|(?:线上|网上|线下|机房)考?|(?<!上)机考|笔试|倒扣|加分|几道题|多少道?题|多少题", RegexOptions.CultureInvariant),
        CaRuleBoth = new(@"\b(?:open|closed)[-\s]?book\b|开卷|闭卷|计算器|\bcalculators?\b", Loose),
        CaSkipPass = new(@"^\W*(?:(?:so|and|ok(?:ay)?|wait)[,\s]+)*(?:what\s+)?if\s+i\s+(?:skip|miss|drop|don['’]?t\s+(?:do|hand\s+in|submit|take|sit)|do\s+not\s+(?:do|hand\s+in|submit))\s+(?:the\s+|my\s+)?(?<x>[^,?]{3,30}?)[,\s]+(?:can|could|will|would|do|am)\s+i\b", Loose),
        CaPassZh = new(@"(?:能|会|可以|能不能|会不会|够|够不够|算|算不算)(?:不会)?(?:过|及格|挂科?|通过)(?:吗|么|不|呢|啊)?[？?。\s]*$|(?:过得了|挂不挂)", RegexOptions.CultureInvariant),
        CaPassOther = new(@"\b(?:pass\s+(?:it|this|that|the\s+(?:message|book|salt|ball|time))\s+(?:to|on)|fail\s+to)\b|(?:路|车|船|桥|飞机)[^，,]{0,3}能过", Loose),
        // "what do i need in the final to get 70", 「期末要考多少才能总评70」
        CaNeedEn = new(@"\b(?:what|how\s+(?:much|many|high|well))\b[^?]{0,40}\bneed\b[^?]{0,60}\b(?:(?:for|get|reach|have|score|to)\s+(?:a|an|at\s+least)?\s*(?<t>\d{1,3})\b|pass\b)|\bneed\b[^?]{0,40}\b(?:for|get|reach)\s+(?:an?\s+)?(?<t>\d{1,3})\s*(?:%|percent|marks?|overall|in\s+total|total)?", Loose),
        CaTens = new("[二三四五六七八九]十[一二三四五六七八九]?", RegexOptions.CultureInvariant),   // 「总分八十」
        CaNeedZh = new(@"(?:(?:要|得|需要|至少)[^，,。？?]{0,6}|(?:期末|期中|小测|作业|考试)[一二三]?(?:考试)?)(?:考|拿|得)(?:到)?(?:多少|几)(?:分)?[^？?]{0,8}(?:才|总评|总分|最后|能)[^\d？?]{0,8}(?<t>\d{1,3})|(?:总评|总分|最后)[^\d，,。？?]{0,6}(?<t>\d{1,3})\s*分?[，,\s]*(?:期末|期中)(?:考试)?(?:要|得|需要|至少)?(?:考|拿)(?:到)?(?:多少|几)|(?:总评|总分|最后)[^\d，,。？?]{0,6}(?<t>\d{1,3})\s*分?[^？?]{0,8}(?:要|得|需要)[^？?]{0,6}(?:考|拿)(?:到)?(?:多少|几)", RegexOptions.CultureInvariant),
        // "is the assignment due on 5 march", 「作业是3月5号截止吗」
        CaDueEn = new(@"^\W*(?:(?:and|so|but|wait|ok(?:ay)?)[,\s]+)*(?:is|was)\s+(?:the\s+|my\s+)?(?<x>[^?]{3,40}?)\s+(?:due|to\s+be\s+handed\s+in)\s+(?:on|by)?\s*(?<d>[^?]{4,30}?)\s*\??\s*$|^\W*(?:(?:and|so|but|wait|ok(?:ay)?)[,\s]+)*(?:the\s+|my\s+)?(?<x>[^?]{3,40}?)(?:['’]s|\s+is|\s+was)\s+due\s+(?:on|by)?\s*(?<d>[^?,]{4,30}?)[,\s]*(?:right|correct|yes|no|yeah|isn['’]?t\s+it|is\s+it|ah|is\s+that\s+right)\s*\?*\s*$", Loose),
        CaDueZh = new(@"^\W*(?<x>[^，,。？?是]{1,14}?)(?:的截止(?:日期|时间)?)?是?(?:在)?(?<d>\d{1,2}月\d{1,2}[日号]?(?:\s*(?:周|星期)[一二三四五六日天])?|(?:这|下|本)?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}[日号]|明天|后天|今天)(?:截止|要?交|到期)(?:的)?(?:吗|吧|么|对吗|是吗)?[？?。\s]*$", RegexOptions.CultureInvariant),
        // "what's the fine if the library book is late"
        CaPassMarkEn = new(@"\bwhat(?:['’]?s|\s+is)\s+(?:the\s+)?pass(?:ing)?\s+(?:mark|grade|score)\b|\bhow\s+many\s+(?:marks?|points?|percent)\s+(?:is|are|counts?\s+as|makes?)\s+(?:a\s+)?pass\b|\bis\s+\d{1,3}\s*(?:%|percent|marks?)?\s+a\s+pass\b", Loose),
        CaPassMarkZh = new(@"^(?!.*(?:要考|需要|得考|要拿|考到|才能|还差|还要)).*(?:(?:多少|几)分(?:才)?(?:算|就)?(?:是)?(?:及格|合格|过关|算过)|及格线(?:是)?(?:多少|几)|及格分(?:数)?(?:线)?(?:是)?(?:多少|几))", Loose),
        CaFine = new(@"\b(?:fines?|overdue|penalt(?:y|ies)|charged?|cost|how\s+much|late)\b|罚|过期|逾期|超期|晚还|迟还|多少钱|扣", Loose),
        CaLibrary = new(@"\blibrary\b|图书馆|还书|借的?书|书[^，,。？?]{0,4}(?:过期|逾期|超期|晚还|还晚)", Loose),
        CaAsks = new(@"[?？]\s*$|\b(?:what|how|is\s+there|will|do|does)\b|多少|几|吗|么|会不会|怎么", Loose);

    /// <summary>The course that is named, or the one talked of, or the only one there is.</summary>
    private async Task<(KnowledgeDocument Document, IReadOnlyList<KnowledgeHit> Pages)?> CaPlanAsync(string message, CancellationToken ct)
    {
        if (KnowledgeStore is not { } kb) return null;
        var plans = await Task.Run(() => Plans(PaDocuments(kb), kb).Select(p => (p.Document, p.Pages)).ToList(), ct).ConfigureAwait(false);
        if (plans.Count == 0) return null;
        static string Top(IReadOnlyList<KnowledgeHit> pages) => pages.FirstOrDefault() is { } first ? (first.Text ?? first.Snippet) is { Length: > 300 } text ? text[..300] : first.Text ?? first.Snippet : string.Empty;
        if (CodeOf(message) is { Length: > 0 } code)
            return plans.Where(p => CodeOf(p.Document.Name) == code || CodeInName.Matches(Top(p.Pages)).Any(m => CodeOf(m.Value) == code)).ToList() is [var of] ? of : null;
        if (plans.Where(p => PlanTitles(p.Document.Name, Top(p.Pages)).Any(t => t.Length > 1 && message.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList() is [var titled]) return titled;
        if (_planTalk is { } talk && _turnNo - talk.Turn <= 3 && plans.Where(p => talk.Documents.Contains(p.Document.Id)).ToList() is [var talked]) return talked;
        if (plans is [var only]) return only;
        // the one plan that has a part of the name said: "if i just dont hand in the film log" (12-27)
        return plans.Where(p => PlanTable.SharesIn(p.Pages).Parts.Any(x => OwnPart(message, x.Name))).ToList() is [var having] ? having : null;
    }

    private static readonly Regex OfAnyPlan = new(@"^(?:final(?:s|\s+exam(?:ination)?)?|exams?|mid-?\s?terms?(?:\s+(?:test|exam))?|tests?|quiz(?:zes)?|assignments?|projects?|reports?|labs?|attendance|participation|tutorials?|homework|考试|期末(?:考试)?|期中(?:考试)?|小测|测验|作业|项目|报告|实验|出勤|平时)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A part with a name of its own ("Film log", 「数据表」), said in the message.</summary>
    private static bool OwnPart(string message, string name) =>
        Regex.Replace(name, @"\s*[(（][^)）]*[)）]\s*$", string.Empty).Trim() is { Length: > 2 } bare && !OfAnyPlan.IsMatch(bare) && message.Contains(bare.TrimEnd('s'), StringComparison.OrdinalIgnoreCase);

    /// <param name="only">The one part that was told, when it was only one: "when is it due" is about that.</param>
    private void CaTalked(KnowledgeDocument document, string? only = null) =>
        _planTalk = (_turnNo, only is null ? new PlanTable.Asked(PlanTable.Want.All, string.Empty) : new PlanTable.Asked(PlanTable.Want.Share, only), new[] { document.Id }.ToHashSet());

    private static bool CaIs(string name, string kinds)
    {
        var k = kinds.ToLowerInvariant();
        bool N(string pattern) => Regex.IsMatch(name, pattern, Loose);
        if (Regex.IsMatch(k, "assess|考核", Loose)) return true;
        if (Regex.IsMatch(k, "quiz|小测", Loose) && N("quiz|小测|测验")) return true;
        if (Regex.IsMatch(k, @"\btests?\b|测验", Loose) && N(@"\btest|quiz|exam|final|mid-?\s?term|测|期中|期末|考试")) return true;
        if (Regex.IsMatch(k, @"\bexams?\b|考试", Loose) && N("exam|final|mid-?\\s?term|test|quiz|考试|期末|期中|小测|测验")) return true;
        if (Regex.IsMatch(k, "mid-?\\s?term|期中", Loose) && N("mid-?\\s?term|期中")) return true;
        if (Regex.IsMatch(k, "finals?|期末", Loose) && N("final|期末")) return true;
        if (Regex.IsMatch(k, "assignment|作业", Loose) && N("assignment|homework|作业")) return true;
        if (Regex.IsMatch(k, "project|项目", Loose) && N("project|项目")) return true;
        if (Regex.IsMatch(k, "report|报告", Loose) && N("report|报告")) return true;
        return Regex.IsMatch(k, "presentation|展示", Loose) && N("presentation|展示|汇报");
    }

    /// <summary>The five kinds of questions; null when it is none of them, or nothing is there to answer it from.</summary>
    private async Task<ChatReply?> CourseAskedAsync(string message, CancellationToken ct)
    {
        if (message.Length is < 5 or > 140 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        if (NwReader && (MailDraft.Read(message) is not null || WorkNow.WantsText(message))) return null;   // 「帮我写封邮件问谭老师 期末考试能不能用计算器」 wants the letter
        var english = !message.Any(SearchTerms.IsCjk);
        var today = FrameClock().Date;

        // 「那还剩什么没考」: what is still ahead, and not every part of the course
        if ((MeantStillToSit.IsMatch(message) || _rawSaid is { } raw0 && MeantStillToSit.IsMatch(raw0)) && await ExamsAheadAsync(message, new DayAsked([], null, false, "exam") { Assumed = true }, ct).ConfigureAwait(false) is { } toSit) return Program(message, toSit, "frame-day");
        // 「期中多少分算及格」, "what is the pass mark for the final": the 4B made a pass mark of its own (12-26)
        if ((english ? CaPassMarkEn : CaPassMarkZh).IsMatch(message))
        {
            var its1 = await CaPlanAsync(message, ct).ConfigureAwait(false);
            if (its1 is var (named1, pages1))
            {
                if (pages1.Any(p => Regex.IsMatch(p.Text, @"及格|\bpass(?:ing)?\s+(?:mark|grade|score|rate)|\bto\s+pass\b|\bminimum\b", Loose))) return null;
                CaTalked(named1);
            }

            return Program(message, new ChatReply(FrameMessages.T357(), []) { ByProgram = true }, "program:pass-mark");
        }

        // "is the midterm open book", 「期末能带计算器吗」: the 4B said yes, and the plan says nothing of it (12-26)
        if ((english ? CaRuleEn : CaRuleZh).Match(message) is { Success: true } rule && (PlanTable.KindIn(message) is not null || Regex.IsMatch(message, @"\b(?:exam|test)s?\b|考试|测验", Loose) || PlanJustTalkedOf() && message.Length <= 40))
        {
            if (!AsksByForm(message) && !message.TrimEnd().EndsWith('?') && !message.TrimEnd().EndsWith('？')) return null;
            // two courses and none named, or a notice of its own: the file that writes about it answers
            if ((await Knowledge.SearchAsync(rule.Value.Trim(), 12, ct).ConfigureAwait(false)).Any(h => (h.Text ?? h.Snippet) is var there2 && ((english ? CaRuleEn : CaRuleZh).IsMatch(there2) || CaRuleBoth.IsMatch(there2) && CaRuleBoth.IsMatch(message)))) return null;
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (named2, pages2)) return Program(message, new ChatReply(FrameMessages.T386(rule.Value.Trim(), null), []) { ByProgram = true }, "program:exam-rule");
            if (pages2.Any(p => (english ? CaRuleEn : CaRuleZh).IsMatch(p.Text) || CaRuleBoth.IsMatch(p.Text) && CaRuleBoth.IsMatch(message))) return null;
            CaTalked(named2);
            var lecturer = PlanFact.Said(PlanClause.Want.Teacher, pages2) is { } fact ? PlanFact.Answer(fact).Split('\n')[0] : null;
            return Program(message, new ChatReply(FrameMessages.T386(rule.Value.Trim(), lecturer), []) { ByProgram = true, Sources = SourcesOf(pages2.Take(1).ToList()) }, "program:exam-rule");
        }

        // ("how late is the library open" asks for its hours)
        if (CaLibrary.IsMatch(message) && CaFine.IsMatch(message) && CaAsks.IsMatch(message) && !Regex.IsMatch(message, @"\b(?:open|opens|close[sd]?|closing|opening)\b|开门|关门|开到|开放|闭馆|开馆|营业", Loose) && !ChangeAsked.IsMatch(message) && PlanTable.KindIn(message) is null)
        {
            var its = (await AheadAsync(ct).ConfigureAwait(false)).FirstOrDefault(a => a.Task && Regex.IsMatch(a.Title, @"\b(?:library|book)\b|图书|还.{0,4}书", Loose));
            return Listed(message, FrameMessages.T351(its.Line), its.Line is null ? [] : [its.Line]);
        }

        if ((english ? CaDueEn : CaDueZh).Match(message) is { Success: true } due && PlanTable.KindIn(due.Groups["x"].Value) is { Length: > 1 } item
            && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(due.Groups["d"].Value, today), today), today).Select(d => d.Date.Date).Distinct().ToList() is [var day])
        {
            var tasks = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Task && (SaidIn(due.Groups["x"].Value, a.Title) || NamedIn(due.Groups["x"].Value, a.Title, strict: true) > 0)).ToList();
            if (tasks.Count > 0) return null;   // it is one of the tasks, and its day is known
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
            var rows = PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, item), pages).Select(r => r.Text.Trim()).Distinct().Take(3).ToList();
            if (rows.Count == 0) return null;
            CaTalked(document);
            return Program(message, ChatReply.Of(FrameMessages.T350(due.Groups["x"].Value.Trim(), day, rows)), "plain-plan");
        }

        // 「那还剩什么没考」 asks for what is ahead, and not for all of them
        var kinds = Regex.IsMatch(message, @"剩|没考|还没|提醒|\b(?:left|remaining|still|remind)\b", Loose) ? Match.Empty : (english ? CaListEn : CaListZh).Match(message);
        var ahead = kinds.Success ? Match.Empty : (english ? CaAheadEn : CaAheadZh).Match(message);
        if (kinds.Success && DayAsked.Net(message, today, loose: true) is null || ahead.Success && (CodeOf(ahead.Groups["c"].Value).Length > 0 || !english))
        {
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
            var asked = kinds.Success ? kinds.Groups["k"].Value : "assessments 考核";
            var (parts, _) = PlanTable.SharesIn(pages);
            var those = parts.Where(p => CaIs(p.Name, asked)).ToList();
            if (those.Count == 0) return null;
            var lines = those.Select(p => (p.Name, p.Share, Weeks: PlanTable.WeeksOf(new PlanTable.Asked(PlanTable.Want.Week, p.Name), pages).Select(w => w.Week.ToString(CultureInfo.InvariantCulture)).Distinct().ToList())).ToList();
            var code = CodeOf(document.Name) is { Length: > 0 } own ? own : CodeOf(message);
            var dated = (await AheadAsync(ct).ConfigureAwait(false)).Where(a => code.Length > 0 && CodeInName.Matches(a.Title).Any(m => CodeOf(m.Value) == code) && (ahead.Success || CaIs(a.Title, asked))).Select(a => a.Line).Distinct().Take(6).ToList();
            CaTalked(document, lines is [var single] ? single.Name : null);
            var reply = Program(message, ChatReply.Of(FrameMessages.T347(document.Name, lines.Select(l => (l.Name, l.Share, l.Weeks is [var w] ? w : string.Empty)).ToList(), dated, kinds.Success && kinds.Groups["n"].Success, ahead.Success)), "plain-plan");
            return reply with { Sources = SourcesOf(those.Select(p => p.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(those.Count) };
        }

        if ((english ? CaNeedEn : CaNeedZh).Match(english ? message : CaTens.Replace(message, m => SpokenTimes.NumberIn(m.Value)?.ToString(CultureInfo.InvariantCulture) ?? m.Value)) is { Success: true } need && PlainRead.OfPlan(message) is not { What: "need", Given.Count: > 0 } && !Regex.IsMatch(message, @"\bneed\s+(?:to\s+)?(?:do|study|revise|finish|submit|bring|a\s+(?:break|rest))\b|\bhours?\b|\bdays?\b|小时|几天", Loose))
        {
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
            var (parts, whole) = PlanTable.SharesIn(pages);
            if (parts.Count < 2 || Math.Abs(parts.Sum(p => p.Share) - 100) > 0.5) return null;
            var names = parts.Select(p => p.Name).ToList();
            var at = PlanTable.KindIn(message) is { Length: > 1 } k ? PlanTable.PartOf(k, names) : -1;
            if (at < 0) at = parts.ToList().FindIndex(p => Regex.IsMatch(p.Name, "final|期末", Loose));
            if (at < 0) return null;
            CaTalked(document);
            var target = need.Groups["t"].Success && double.TryParse(need.Groups["t"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var t) && t is > 0 and <= 100 ? t : (double?)null;
            var told = _marksTold is { } had && _turnNo - had.Turn <= 8 ? had.Marks : [];
            var others = parts.Select((p, i) => (p.Name, p.Share, Marks: told.Where(m => PlanTable.PartOf(m.Name, names) == i).Select(m => (double?)m.Marks).FirstOrDefault(), At: i)).Where(o => o.At != at).Select(o => (o.Name, o.Share, o.Marks)).ToList();
            _neededIn = target is null ? null : (_turnNo, target.Value, (parts[at].Name, parts[at].Share), others.Where(o => o.Marks is not null).Sum(o => o.Marks!.Value), others.Where(o => o.Marks is null).Sum(o => o.Share));
            var answer = target is null ? FrameMessages.T349NoTarget(parts[at].Name, parts[at].Share) : FrameMessages.T349(target.Value, (parts[at].Name, parts[at].Share), others);
            return Program(message, ChatReply.Of(answer), "plain-plan") with { Sources = SourcesOf([parts[at].Hit]), Retrieval = PlanTrace(parts.Count) };
        }

        // "if quiz 1 and quiz 2 both flop how much do i lose at most", 「期末要是考砸了还剩多少分能拿」
        if ((english ? CaLostEn : CaLostZh).IsMatch(message) && !Regex.IsMatch(message, @"\b(?:late|days?|hours?)\b|迟|晚交|天", Loose) && (CodeOf(message).Length > 0 || PlanTable.KindIn(message) is not null || CaParts.IsMatch(message)))
        {
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is var (planOf, itsPages) && PlanTable.SharesIn(itsPages).Parts is { Count: > 1 } allParts)
            {
                var called = allParts.Select(p => p.Name).ToList();
                var both = CaParts.Matches(message).SelectMany(m => Regex.IsMatch(m.Value, @"quizzes|tests|两次|两个|都", Loose) || !Regex.IsMatch(m.Value, @"[\d一二三]") && called.Count(n => CaIs(n, m.Value)) > 1 && Regex.IsMatch(message, @"\bboth\b|两|都", Loose)
                    ? called.Select((n, i) => (n, i)).Where(x => CaIs(x.n, m.Value)).Select(x => x.i) : [PlanTable.PartOf(m.Value, called)]).Where(i => i >= 0).Distinct().OrderBy(i => i).ToList();
                if (both.Count > 0 && allParts.Sum(p => p.Share) is > 95 and < 105)
                {
                    CaTalked(planOf);
                    var name = string.Join(english ? " and the " : "和", both.Select(i => called[i]));
                    return Program(message, ChatReply.Of(FrameMessages.T348Without(name, both.Sum(i => allParts[i].Share))), "plain-plan") with { Sources = SourcesOf(both.Select(i => allParts[i].Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(allParts.Count) };
                }
            }
        }

        if ((english ? CaPassEn : CaPassZh).IsMatch(message) && !CaPassOther.IsMatch(message) && AsksByForm(message) && (CodeOf(message).Length > 0 || PlanTable.KindIn(message) is not null || await CaPlanAsync(message, ct).ConfigureAwait(false) is var (_, itsOwn) && PlanTable.SharesIn(itsOwn).Parts.Any(p => OwnPart(message, p.Name)) || Regex.IsMatch(message, @"\b(?:course|class|module|subject|semester)\b|课|这门|科", Loose)))
        {
            if (await CaPlanAsync(message, ct).ConfigureAwait(false) is not var (document, pages)) return null;
            var (parts, _) = PlanTable.SharesIn(pages);
            if (parts.Count < 2) return null;
            CaTalked(document);
            var without = Regex.IsMatch(message, @"\b(?:skip|without|miss|not\s+(?:do|submit|hand)|don['’]?t\s+(?:do|submit|hand)|dont\s+(?:do|submit|hand)|drop)\b|不交|不做|不写|没交|没做|缺考|不考|跳过|不去考", Loose)
                && (PlanTable.KindIn(message) is { Length: > 1 } gone && PlanTable.PartOf(gone, parts.Select(p => p.Name).ToList()) is >= 0 and var byKind ? byKind : parts.Select((p, i) => (p.Name, i)).Where(p => p.Name.Trim().Length > 2 && (message.Contains(p.Name.Trim(), StringComparison.OrdinalIgnoreCase) || message.Contains(p.Name.Trim().TrimEnd('s'), StringComparison.OrdinalIgnoreCase))).Select(p => p.i + 1).FirstOrDefault() - 1) is >= 0 and var lost ? FrameMessages.T348Without(parts[lost].Name, parts[lost].Share) : string.Empty;
            // the plan has its pass mark: whether it can still be reached without that part is counted (12-28)
            if (without.Length > 0 && parts.Where(p => without == FrameMessages.T348Without(p.Name, p.Share)).ToList() is [var lost9] && PaWithout(new PlainRead.PlanSaid("without", lost9.Name), new PaPlanOf(document.Name, document.Id, pages)) is { Good: 2, Hits.Count: 2 } counted)
                return Program(message, ChatReply.Of(counted.Text), "plain-plan") with { Sources = SourcesOf(counted.Hits), Retrieval = PlanTrace(parts.Count) };
            return Program(message, ChatReply.Of(without + FrameMessages.T348(CodeOf(document.Name) is { Length: > 0 } c ? c : document.Name, parts.Select(p => (p.Name, p.Share)).ToList())), "plain-plan") with { Sources = SourcesOf(parts.Select(p => p.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList()), Retrieval = PlanTrace(parts.Count) };
        }

        return null;
    }

    /// <summary>The marks worked out in this talk, by the part of the course.</summary>
    private (int Turn, IReadOnlyList<(string Name, double Marks)> Marks)? _marksTold;
}

public static partial class FrameMessages
{
    private static string CaN(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The tests, quizzes and exams of a course: what each counts and its week, and what of it stands in the calendar.</summary>
    public static string T347(string file, IReadOnlyList<(string Name, double Share, string Week)> parts, IReadOnlyList<string> dated, bool count, bool ahead)
    {
        var rows = string.Concat(parts.Select(p => PromptLanguage.A($"\n- {p.Name}：{CaN(p.Share)}%{(p.Week.Length > 0 ? $"，第 {p.Week} 周" : "，没写第几周")}", $"\n- {p.Name}: {CaN(p.Share)}%{(p.Week.Length > 0 ? $", week {p.Week}" : ", no week written")}", $"\n- {p.Name}: {CaN(p.Share)}%{(p.Week.Length > 0 ? $", minggu {p.Week}" : ", minggu tidak ditulis")}")));
        var head = count ? PromptLanguage.A($"一共 {parts.Count} 个，《{file}》里写的：", $"{parts.Count} of them, in \"{file}\":", $"{parts.Count} kesemuanya, dalam \"{file}\":")
            : PromptLanguage.A($"《{file}》里写的：", $"In \"{file}\":", $"Dalam \"{file}\":");
        var days = dated.Count == 0 ? string.Empty : PromptLanguage.A("日历和任务里有日子的：", "With a day, in your calendar and tasks:", "Yang ada tarikh, dalam kalendar dan tugas anda:") + string.Concat(dated.Select(d => "\n- " + d));
        // what is still to come: the days first
        return ahead && days.Length > 0 ? days + "\n" + head + rows : head + rows + (days.Length > 0 ? "\n" + days : string.Empty);
    }

    /// <summary>"Will I pass?": what it depends on, and the way to work it out.</summary>
    public static string T348(string course, IReadOnlyList<(string Name, double Share)> parts)
    {
        var made = string.Join(PromptLanguage.A("、", ", ", ", "), parts.Select(p => $"{p.Name} {CaN(p.Share)}%"));
        return PromptLanguage.A($"能不能过要看分数，我说不准。{course} 的分数是这样分的：{made}。把已经出来的分数告诉我，比如「{parts[0].Name}考了 80」，我算给你看折合多少分。",
            $"That depends on your marks, so I can't say. {course} is made up like this: {made}. Tell me the scores you have, such as \"I got 80 in {parts[0].Name}\", and I work out how many marks that is.",
            $"Itu bergantung pada markah anda, jadi saya tidak dapat pastikan. {course} terdiri daripada: {made}. Beritahu markah yang sudah ada, dan saya kira nilainya.");
    }

    /// <summary>What is needed in one part to come to a total.</summary>
    public static string T349(double target, (string Name, double Share) part, IReadOnlyList<(string Name, double Share, double? Marks)> others)
    {
        var have = others.Where(o => o.Marks is not null).Sum(o => o.Marks!.Value);
        var open = others.Where(o => o.Marks is null).ToList();
        var share = open.Sum(o => o.Share);
        string Need(double marks)
        {
            var score = (target - marks) / part.Share * 100;
            if (score <= 0) return PromptLanguage.A("已经够了", "already reached", "sudah mencukupi");
            var up = Math.Ceiling(score * 10 - 1e-9) / 10;
            return score > 100 ? PromptLanguage.A("考满分也不够", "not reachable, even with full marks", "tidak tercapai walaupun markah penuh") : PromptLanguage.A($"{part.Name}要考 {CaN(up)} 分", $"{CaN(up)} out of 100 in the {part.Name}", $"{CaN(up)} daripada 100 dalam {part.Name}");
        }

        var last = PromptLanguage.A("都按满分 100 算。这是算出来的，以老师说的为准。", "All with 100 as the full score. This is worked out from the plan: your lecturer's figure is the one that counts.", "Semua dengan 100 sebagai markah penuh. Ini hasil kiraan; angka pensyarah anda yang muktamad.");
        if (open.Count == 0) return PromptLanguage.A($"总评 {CaN(target)} 分：前面已有 {CaN(have)} 分，{Need(have)}。", $"For {CaN(target)} overall: you have {CaN(have)} marks so far, so {Need(have)}. ", $"Untuk {CaN(target)} keseluruhan: anda ada {CaN(have)} markah, jadi {Need(have)}.") + last;
        var names = string.Join(PromptLanguage.A("、", ", ", ", "), open.Select(o => o.Name));
        return PromptLanguage.A($"总评 {CaN(target)} 分要看别的几项拿多少（{names}，一共占 {CaN(share)}%{(have > 0 ? $"；已算出的有 {CaN(have)} 分" : string.Empty)}）：", $"For {CaN(target)} overall it depends on the other parts ({names}: {CaN(share)}% together{(have > 0 ? $"; {CaN(have)} marks are known already" : string.Empty)}):", $"Untuk {CaN(target)} keseluruhan, ia bergantung pada bahagian lain ({names}: {CaN(share)}%{(have > 0 ? $"; {CaN(have)} markah sudah diketahui" : string.Empty)}):")
            + string.Concat(new[] { 90, 80, 70, 60 }.Select(p => PromptLanguage.A($"\n- 平均 {p} 分：{Need(have + share * p / 100)}", $"\n- {p} on average there: {Need(have + share * p / 100)}", $"\n- purata {p}: {Need(have + share * p / 100)}")))
            + "\n" + last;
    }

    public static string T349NoTarget(string part, double share) => PromptLanguage.A($"要总评多少分？告诉我一个数，比如「总评要 60」，我就能算{part}（占 {CaN(share)}%）要考多少。及格线是多少，计划里没有写。",
        $"What total do you want? Give me a number, such as \"60 overall\", and I can work out what you need in the {part} ({CaN(share)}%). The pass mark is not written in the plan.",
        $"Berapa jumlah yang anda mahu? Beri satu angka, dan saya kira markah yang perlu dalam {part} ({CaN(share)}%). Markah lulus tidak ditulis dalam pelan.");

    /// <summary>"Is it due on 5 March?", and the plan gives a week and no day.</summary>
    public static string T350(string thing, DateTime day, IReadOnlyList<string> rows) => PromptLanguage.A(
        $"计划里只写了「{string.Join("」「", rows)}」，没有写哪一天，所以 {Day(day)} 对不对我看不出来，以老师的通知为准。确定了就说「加任务：{thing}，{Day(day)} 截止」，我记下来。",
        $"The plan only says \"{string.Join("\", \"", rows)}\" and gives no day, so I can't tell whether {Day(day)} is right; go by your lecturer's notice. When it is sure, say \"add a task: {thing}, due {Day(day)}\" and I note it down.",
        $"Pelan hanya menyatakan \"{string.Join("\", \"", rows)}\" tanpa hari, jadi saya tidak dapat pastikan {Day(day)}; ikut notis pensyarah anda.");

    /// <summary>What mark passes: the plan at hand does not say it, and no number is made up.</summary>
    /// <summary>12-26: "is the midterm open book", and no plan and no file says so.</summary>
    public static string T386(string what, string? lecturer) => PromptLanguage.A($"课程计划里没有写「{what}」的事，我不猜。{(lecturer is { Length: > 0 } ? "可以问老师：" + lecturer : "问老师，或者看考试通知。")}",
        $"The course plan says nothing about \"{what}\", and I do not guess. {(lecturer is { Length: > 0 } ? "Your lecturer can tell you: " + lecturer : "Ask your lecturer, or look at the exam notice.")}",
        $"Rancangan kursus tidak menyebut tentang \"{what}\", jadi saya tidak meneka. {(lecturer is { Length: > 0 } ? "Pensyarah anda boleh memberitahu: " + lecturer : "Tanya pensyarah anda, atau lihat notis peperiksaan.")}");

    public static string T357() => PromptLanguage.A("多少分算及格，计划里没有写，我也不猜。各校的规定不一样，问老师，或者看学校的规定。",
        "What mark is a pass is not in the course plan, so I will not guess. It depends on your school's rules: ask your lecturer, or look at the rules of your school.",
        "Berapa markah untuk lulus tidak tertulis dalam pelan kursus, jadi saya tidak akan meneka. Hal ini bergantung pada peraturan universiti anda: tanya pensyarah, atau lihat peraturan universiti.");

    /// <summary>What a late library book costs is known by the library alone.</summary>
    public static string T351(string? line) => PromptLanguage.A("过期要不要罚、罚多少，是图书馆定的，我这里查不到，要问图书馆。" + (line is null ? string.Empty : $"你的任务里写的是：{line}。"),
        "Whether there is a fine and how much is up to the library; I can't look that up, so ask the library." + (line is null ? string.Empty : $" In your tasks: {line}."),
        "Ada denda atau tidak, dan berapa, ditentukan oleh perpustakaan; saya tidak dapat menyemaknya." + (line is null ? string.Empty : $" Dalam tugas anda: {line}."));
}
