using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What everything in a course counts, and what two or three things count together (12-25: "how is the course graded?", 「小测和期中一共占多少」). The student gets the numbers of the plan
/// first; a list is called the whole mark only when its parts make up the whole.
/// </summary>
public static partial class PlanTable
{
    private static readonly Regex
        AllZh = Words(@"^(?:我的?|这门课?的?|课程的?|这学期的?)?(?:最后的?|最终的?)?(?:课程)?(?:成绩|总评|总分|分数|考核|评分|打分|给分)(?:的)?(?:是|要|会)?(?:怎么|如何|怎样|咋)(?:个)?(?:算|计算|构成|组成|评|给|分配|考核|打|定|来)(?:法|出来)?(?:的)?$"
            + @"|^(?:这门课?的?|课程的?)?(?:课程)?(?:成绩|总评|考核|评分|分数|总分)(?:的)?(?:构成|组成|比例|占比|分布|方式|标准|办法|细则)(?:是|有|都有)?(?:什么|啥|哪些|怎样的?|怎么样的?|多少)?(?:的)?$"
            + @"|^(?:这门课?)?(?:都|一共|总共)?(?:有|要)?哪些(?:考核|作业|考试|评分)(?:项目?|内容)?[，,]?\s*(?:分别|各|都)*占(?:多少|几分)(?:分)?$"
            + @"|^(?:(?:各|每一?)(?:项|部分|个部分|种)|每样)(?:的)?(?:考核|作业|成绩|分数)?(?:分别|都|各)*(?:占|算|是)(?:多少|几分|百分之几)(?:分)?$"),
        AllEn = Words(@"^how\s+(?:is|are|will|does|do)\s+(?:(?:the|this|my|our)\s+)?(?:final\s+|overall\s+|course\s+)?(?:course|class|module|subject|unit|grades?|marks?|score|it|we|coursework)?\s*(?:be\s+)?(?:graded|assessed|marked|calculated|worked\s+out|evaluated|split(?:\s+up)?|divided|distributed|made\s+up|broken\s+down)$"
            + @"|^what(?:['’]?s|\s+is|\s+are)\s+(?:all\s+(?:of\s+)?)?(?:the\s+)?(?:course\s+)?(?:grad(?:e|ing)|mark(?:s|ing)?|assessment|course\s*work|score)\s*(?:breakdown|distribution|scheme|structure|weight(?:age|ing)?s?|split|components?|policy|criteria|parts)$"
            + @"|^what(?:['’]?s|\s+is|\s+are)\s+(?:all\s+(?:of\s+)?)?(?:the\s+)?(?:weight(?:age|ing)?s?|percentages?|marks|assessments?|assessment\s+methods?)(?:\s+(?:of|for)\s+(?:each|every)\s+(?:part|component|assessment|item|task))?$"
            + @"|^how\s+(?:much|many\s+marks)\s+(?:is|does)\s+(?:each|every)\s+(?:part|component|assessment|item|task|thing)\s+(?:worth|count(?:\s+for)?|carry)$"
            + @"|^(?:bagaimana(?:kah)?|macam\s*mana)\s+(?:cara\s+)?(?:markah|gred|kursus|penilaian)(?:\s+(?:kursus|ini|itu|saya))*\s*(?:akan\s+)?(?:dikira|dinilai|diberi(?:kan)?|ditentukan|dibahagikan)$|^apa(?:kah)?\s+(?:pecahan|pembahagian|komponen)\s+(?:markah|penilaian|gred)(?:\s+(?:kursus|ini|itu))*$"),
        CreditAsk = Words(@"^(?:这门课?|这个?课|它|那)?(?:的)?(?:总共|一共)?(?:是|有|算|占|值|修|上)?(?:了)?(?:几|多少)个?学分(?:的)?(?:课)?$|^(?:这门课?的?|课程的?)?学分(?:是|有)?(?:多少|几个?)$|^how\s+many\s+(?:credits?|units?)(?:\s+(?:hours?|units?))?(?:\s+(?:is|are|does|do|has|have)(?:\s+(?:it|this|that|the|we))?(?:\s+(?:course|class|module|subject))?(?:\s+(?:worth|carry|have|get|count))?(?:\s+for)?)?$|^what(?:['’]?s|\s+is)\s+the\s+credit\s+(?:value|hours?|units?)(?:\s+of\s+(?:it|this|the)\s*(?:course|class)?)?$|^berapa\s+(?:jam\s+|unit\s+)?kredit(?:\s+(?:kursus|ini|itu))*$"),
        CreditSaid = Words(@"(?<v>\d{1,2}(?:\.\d)?)\s*个?\s*学分|学分(?:数)?\s*[:：]?\s*(?<v>\d{1,2}(?:\.\d)?)|(?<v>\d{1,2}(?:\.\d)?)\s*-?\s*(?:credits?(?:\s+(?:hours?|units?))?|units?)\b|\bcredits?(?:\s+(?:hours?|units?|value))?\s*[:：=]?\s*(?<v>\d{1,2}(?:\.\d)?)|(?<v>\d{1,2})\s*(?:jam\s+|unit\s+)?kredit\b|\b(?:jam\s+|unit\s+)?kredit\s*[:：]?\s*(?<v>\d{1,2})"),
        ClaimZh = Words(@"^(?<t>它|这个|那个|[^，,。？?]{2,12}?|)(?:是不是|还是|还|是|真的|就|也)*\s*占(?:了|总评的?|总分的?)?\s*(?<v>\d{1,3}(?:\.\d+)?\s*(?:[%％]|分)?|百分之[一二三四五六七八九十\d]{1,3}|一半)\s*(?:的)?(?:吗|么|吧|对吧|对吗|是吗|是吧)?$"),
        ClaimEn = Words(@"^(?:is|are|does|do)\s+(?:the\s+|my\s+|our\s+)?(?<t>it|that|[^?]{3,40}?)\s+(?:(?:really|only|still|actually|indeed)\s+)*(?:worth\s+|count\s+(?:for\s+)?|carry\s+|make\s+up\s+)?(?<v>\d{1,3}(?:\.\d+)?\s*(?:[%％]|percent|marks|points)|half)(?:\s+of\s+(?:the|my)\s+(?:final\s+)?(?:grade|mark|total))?$"),
        MoreEn = Words(@"^(?:is|are|does|do)\s+(?:the\s+|my\s+)?(?<a>[^?]{3,30}?)\s+(?:worth|count(?:\s+for)?|carry|weigh)\s+(?<w>more|less)(?:\s+(?:marks|points))?\s+than\s+(?:the\s+|my\s+)?(?<b>[^?]{3,30}?)$|^(?:which|what)\s+(?:one\s+)?(?:is\s+worth|counts?(?:\s+for)?|carries|weighs)\s+(?<w>more|less)[,\s]+(?:the\s+)?(?<a>[^?,]{3,30}?)\s+or\s+(?:the\s+)?(?<b>[^?]{3,30}?)$"),
        MoreZh = Words(@"^(?<a>[^，,？?和跟与比]{2,9})(?:占的?|的)?(?:分数?|比重|比例)?比(?<b>[^，,？?]{2,9}?)(?:占得?|的)?(?:分数?|比重|比例)?(?:要|还|更)?(?<w>多|高|重|大|少|低)(?:吗|么)?$|^(?<a>[^，,？?和跟与]{2,9})(?:和|跟|与)(?<b>[^，,？?]{2,9}?)(?:哪个|哪一个|谁)(?:占得?|的)?(?:分数?|比重|比例)?(?:占得?)?(?:比较|更)?(?<w>多|高|重|大|少|低)$"),
        KindCount = Words(@"^how\s+many\s+(?<k>[a-z][a-z -]{2,20}?)\s+(?:(?:are|is|will)\s+there(?:\s+be)?|does\s+(?:it|this\s+(?:course|class))\s+have|(?<mine>(?:do|will|must|should)\s+(?:we|i)\s+(?:have(?:\s+to\s+(?:do|take|hand\s+in|submit|write))?|get|need\s+to\s+(?:do|hand\s+in|submit))))(?:\s+(?:in\s+total|altogether|in\s+all|this\s+sem(?:ester)?))?(?:\s+(?:in|for|of)(?:\s+(?:the|this|that|my))?(?:\s+(?:course|class|module|subject|unit))?)?$"
            + @"|^(?:一共|总共|会|这学期)*(?:有|(?<mine>要)(?:交|做|写|考)?)(?:几|多少)(?:次|个|份|篇|场)(?<k>[^，,？?和跟与、]{2,6})$|^(?<k>[^，,？?和跟与、]{2,6}?)(?:一共|总共)?(?:有|(?<mine>要)(?:交|做|考))(?:几|多少)(?:次|个|份|篇|场)$"),
        KindEach = Words(@"^(?:一共|总共)?(?:有|要(?:交|做|写)?)?(?:几|多少)(?:次|个|份|篇|场)(?<k>[^，,？?和跟与、]{2,6})[，,\s]*(?:每(?:次|个|份|篇|场)|分别|各|都)*占(?:多少|几分|百分之几)(?:分)?$|^(?<k>[^，,？?和跟与、]{2,6}?)(?:一共|总共)?(?:有|要(?:交|做))(?:几|多少)(?:次|个|份|篇|场)[，,\s]*(?:每(?:次|个|份|篇|场)|分别|各|都)*占(?:多少|几分|百分之几)(?:分)?$|^每(?:一)?(?:次|个|份|篇|场)(?<k>[^，,？?和跟与、]{2,6}?)(?:分别|各|都)*占(?:多少|几分|百分之几)(?:分)?$"
            + @"|^how\s+much\s+(?:is|does)\s+each\s+(?:of\s+the\s+)?(?<k>[a-z][a-z -]{2,20}?)\s+(?:worth|count(?:\s+for)?|carry)$|^how\s+many\s+(?<k>[a-z][a-z -]{2,20}?)\s+(?:are\s+there|do\s+we\s+have|do\s+i\s+have)(?:\s+and|,)?\s+(?:and\s+)?(?:how\s+much|what)\s+(?:is|are|does|do)\s+(?:each|they|each\s+one|each\s+of\s+them)\s+(?:worth|count(?:\s+for)?|carry)(?:\s+each)?$"),
        ExamsAll = Words("^(?:考试|测试|exams?|examinations?|tests?(?:\\s+and\\s+exams?)?|exams?\\s+and\\s+tests?)$"),
        OfExams = Words(@"考试|期中|机考|笔试|测验|期末(?!论文|报告|项目|作业|展示)|\b(?:exams?|examinations?|tests?|mid-?terms?|finals?(?!\s+(?:essay|project|report|paper|presentation)))\b|\b(?:ujian|peperiksaan)\b"),
        KindSum = Words(@"^(?:the\s+|my\s+|all\s+(?:the\s+)?)?(?<k>[a-z][a-z -]{2,24}?)\s+(?:in\s+)?total(?:ly)?\s+(?:is\s+|are\s+)?(?:worth\s+|counts?\s+(?:for\s+)?)?(?:how\s+much|how\s+many\s+(?:marks|percent))$|^(?:how\s+much|what)\s+do\s+(?:all\s+)?(?:the\s+|my\s+)?(?<k>[a-z][a-z -]{2,24}?)\s+add\s+up\s+to$|^how\s+much\s+(?:is|are|do|does)\s+all\s+(?:of\s+)?(?:the\s+|my\s+)?(?<k>[a-z][a-z -]{2,24}?)\s+(?:worth|count(?:\s+for)?|carry)$|^(?:how\s+much|what\s+percent(?:age)?|how\s+many\s+(?:marks|points))\s+(?:is|are|do|does)\s+(?:all\s+(?:of\s+)?)?(?:the\s+|my\s+|our\s+)?(?:(?:two|three|four|five|six|both|\d)\s+)?(?<k>[a-z][a-z -]{2,24}?)\s+(?:(?:worth|count(?:\s+for)?|carry|make\s+up)\s+)?(?:together|combined|in\s+total|altogether|in\s+all)$"
            + @"|^(?:(?:这|那)?(?:所有|全部|两|三|四|五|几)(?:次|个|份|篇)?的?)?(?<k>[^，,？?和跟与、一二三四五六七八九十\d]{2,6})(?:全部|所有的?)?(?:一共|总共|合计)(?:占|算|是|值|有)(?:了|总评的?|总分的?)?(?:多少|百分之几|几分|几成)(?:分|%)?$"),
        TogetherZh = Words(@"^(?<list>[^，,？?、和跟与加]{2,9}(?:(?:、|和|跟|与|加上?)[^，,、？?和跟与加]{2,9}?){1,3})\s*(?<sum>一共|总共|加起来|合起来|合计|共)?(?:分别|各|都|要|会)*\s*(?:占|算|是|值|有)(?:了|总评的?|总分的?)?(?:多少|百分之几|几分|几成)(?:分|%)?$"),
        TogetherEn = Words(@"^(?:how\s+much|how\s+many\s+(?:marks|points|percent)|what\s+percent(?:age)?(?:\s+of\s+the\s+(?:grade|mark))?)\s+(?:is|are|do|does)\s+(?<list>.{3,70}?)(?:\s+(?:(?<sum>together|combined|in\s+total|altogether|in\s+all)|each|both|worth|count(?:\s+for)?|carry|weigh|make\s+up|add\s+up\s+to))+$"),
        Parted = Words(@"\s*(?:[,，、]\s*(?:and\s+|plus\s+)?|\s+(?:and|plus|dan)\s+|和|跟|与|加上?)\s*"),
        Bars = Words(@"至少|最低|低于|不少于|不足|以上|以下|才能|\b(?:at\s+least|below|above|less\s+than|minimum|bars?|pass(?:ing)?\s+mark|to\s+pass|per\s+day|a\s+day)\b"),
        WholeSum = Words(@"^(?:total|sum|overall|合计|总计|总分|总共|jumlah)\b?"),
        Bracket = Words(@"[（(][^（()）]*[)）]"),
        Times = Words(@"(?<n>\d{1,2})\s*[x×*]\s*(?<p>\d{1,3}(?:\.\d+)?)\s*(?<u>[%％]|分|marks?\b|points?\b)?"),
        Amount = Words(@"\d{1,3}(?:\.\d+)?");

    /// <summary>「成绩怎么算」, "how is the course graded?", "what are all the marks?".</summary>
    private static bool AsksAll(string said) => AllZh.IsMatch(said) || AllEn.IsMatch(said);

    /// <summary>「小测和期中一共占多少」, "how much are the quizzes and the midterm worth together?": the things, and whether their sum is asked.</summary>
    private static Asked? ReadTogether(string said)
    {
        foreach (var form in new[] { MoreEn, MoreZh })
            if (form.Match(said) is { Success: true } more && Tidy(more.Groups["a"].Value) is { Length: > 1 } a && Tidy(more.Groups["b"].Value) is { Length: > 1 } b && WholeKind(a) && WholeKind(b))
                return new Asked(Want.Together, a) { Of = a + "\n" + b, Claim = Regex.IsMatch(said, @"^(?:is|are|does|do)\b|比.+(?:多|高|重|大|少|低)(?:吗|么)?$", Plain) ? Less.IsMatch(more.Groups["w"].Value) ? "<" : ">" : "?" };
        // "how many quizzes are there?", 「有几次小测」
        if (KindCount.Match(said) is { Success: true } count && Tidy(count.Groups["k"].Value) is { Length: > 1 } those && !Numbered(those) && WholeKind(Single(those)))
            return new Asked(Want.Together, Single(those)) { Of = Single(those), Count = true, Mine = count.Groups["mine"].Success || said.Contains("个作业", StringComparison.Ordinal) };
        // 「有几次作业，各占多少」, "how much is each quiz worth?"
        if (KindEach.Match(said) is { Success: true } each && Tidy(each.Groups["k"].Value) is { Length: > 1 } its && !Numbered(its) && WholeKind(Single(its))) return new Asked(Want.Together, Single(its)) { Of = Single(its) };
        // 「小测一共占多少」, "how much are the two assignments worth together?"
        if (KindSum.Match(said) is { Success: true } kind && Tidy(kind.Groups["k"].Value) is { Length: > 1 } all && !Numbered(all) && WholeKind(Single(all))) return new Asked(Want.Together, Single(all)) { Of = Single(all), Sum = true };
        if ((TogetherZh.Match(said) is { Success: true } zh ? zh : TogetherEn.Match(said)) is not { Success: true } m) return null;
        var things = Parted.Split(m.Groups["list"].Value).Select(Tidy).Where(t => t.Length > 0).ToList();
        if (things.Count is < 2 or > 4 || things.Any(t => t.Length < 2 || NoThing.IsMatch(t) || ShareWord.IsMatch(t)) || !things.Any(WholeKind)) return null;
        return new Asked(Want.Together, things[0]) { Of = string.Join('\n', things), Sum = m.Groups["sum"].Success };
    }

    /// <summary>「小测占多少分」, "how much is the quiz worth?", with Quiz 1 and Quiz 2 in the plan and no row for both: together, and each of them. (12-25: a model or the older way told the mid-term's share.)</summary>
    public static (string Text, IReadOnlyList<KnowledgeHit> Hits)? SharesOfKind(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var kind = Single(thing.Trim());
        return kind.Length > 1 && !Numbered(kind) && WholeKind(kind) && ShareOf(kind + " 1", pages) is not null && ShareOf(kind + " 2", pages) is not null ? Together(new Asked(Want.Together, kind) { Of = kind, Sum = true }, pages) : null;
    }

    /// <summary>Quiz 1 and Quiz 2 taken together, when the plan has no row for "quiz": the sum, and what it is made of.</summary>
    private static (string Share, string Parts, string Line, KnowledgeHit Hit)? SumOfKind(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var kind = Single(thing.Trim());
        if (kind.Length < 2 || Numbered(kind) || !WholeKind(kind)) return null;
        var each = new List<(string Name, string Share, string Line, KnowledgeHit Hit)>();
        for (var n = 1; each.Count == n - 1 && n <= 12 && kind + " " + n.ToString(CultureInfo.InvariantCulture) is var name && ShareOf(name, pages) is var (share, line, hit); n++) each.Add((name, share, line, hit));
        if (each.Count < 2 || each.Select(e => Unit(e.Share).Trim()).Distinct().Count() > 1) return null;
        return (Plainly(each.Sum(e => AmountOf(e.Share))) + Unit(each[0].Share), PromptLanguage.A("（", " (", " (") + string.Join(PromptLanguage.A("，", ", ", ", "), each.Select(e => $"{e.Name} {e.Share}")) + PromptLanguage.A("）", ")", ")"), each[0].Line, each[0].Hit);
    }

    /// <summary>The rows of the plan that give a test or an exam a week: "Week 8 Mid-term test".</summary>
    public static IReadOnlyList<WeekAsked.Line> ExamRows(IReadOnlyList<KnowledgeHit> pages) => WeekAsked.RowsOf(pages).Where(r => OfExams.IsMatch(WeekAsked.OfItself(r.Text))).DistinctBy(r => r.Text).Take(6).ToList();

    private static readonly Regex Less = Words("^(?:less|少|低)$");
    private static string Single(string kind) => Regex.Replace(Regex.Replace(kind, "(?<=quiz)zes$", string.Empty, Plain), "(?<=[a-z]{3}[^s])s$", string.Empty, Plain);

    private const string Month = @"(?:jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|june?|july?|aug(?:ust)?|sept?(?:ember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?|januari|februari|mac|mei|julai|ogos|oktober|disember)";
    private static readonly Regex Dated = Words(@"(?:\d{4}\s*年\s*)?\d{1,2}\s*月\s*\d{1,2}\s*[日号]|\b\d{4}[-/.]\d{1,2}[-/.]\d{1,2}\b|\b\d{1,2}(?:st|nd|rd|th)?\s+" + Month + @"\b\.?(?:,?\s+\d{4})?|\b" + Month + @"\b\.?\s+\d{1,2}(?:st|nd|rd|th)?\b(?:,?\s+\d{4})?|\b\d{1,2}/\d{1,2}/\d{2,4}\b");

    /// <summary>The day a plan gives for the thing, as it stands there: "Final essay: due 8 January 2027". Null when it gives none, or more than one.</summary>
    public static (string Date, string Line, KnowledgeHit Hit)? DateOf(Asked asked, IReadOnlyList<KnowledgeHit> pages)
    {
        var lines = LinesOf(asked.Thing, pages).Where(l => Dated.Matches(l.Text).Count == 1).ToList();
        if (lines.Count > 1 && lines.Where(l => SaysDue.IsMatch(l.Text)).ToList() is { Count: 1 } due) lines = due;
        return lines is [var one] ? (Regex.Replace(Dated.Match(one.Text).Value, @"\s+", " ").Trim(), one.Text, one.Hit) : null;
    }

    private static bool AsksCredits(string said) => CreditAsk.IsMatch(said);

    /// <summary>「这门课几个学分」: the one line that says it.</summary>
    public static (string Credits, string Line, KnowledgeHit Hit)? CreditsOf(IReadOnlyList<KnowledgeHit> pages)
    {
        var said = pages.SelectMany(h => WeekAsked.Lines(h).Select(l => (Line: l, Hit: h))).Select(l => (l.Line, l.Hit, Match: CreditSaid.Match(l.Line))).Where(l => l.Match.Success).ToList();
        if (said.Select(s => s.Match.Groups["v"].Value).Distinct().Count() != 1) return null;
        var number = said[0].Match.Groups["v"].Value;
        return (PromptLanguage.A($"{number} 学分", number is "1" ? "1 credit" : $"{number} credits", $"{number} kredit"), said[0].Line, said[0].Hit);
    }

    /// <summary>「期末占 60% 吗」, "is the final worth half?": the share, held against what they said.</summary>
    private static Asked? ReadClaim(string said)
    {
        if ((ClaimZh.Match(said) is { Success: true } zh && Regex.IsMatch(said, "(?:吗|么|吧|是吗|对吗)$|是不是", Plain) ? zh : ClaimEn.Match(said)) is not { Success: true } m) return null;
        var thing = Tidy(m.Groups["t"].Value);
        // "is it still worth 50%?", 「还占一半吗」: of what was spoken of last
        if (Pronoun.IsMatch(m.Groups["t"].Value.Trim()) || m.Groups["t"].Value.Length == 0) return new Asked(Want.Share, string.Empty) { Claim = m.Groups["v"].Value.Trim() };
        return thing.Length > 1 && WholeKind(thing) ? new Asked(Want.Share, thing) { Claim = m.Groups["v"].Value.Trim() } : null;
    }

    /// <summary>"Yes. " or "No. " for a number they said; nothing when the plan's own is of another sort (marks, not percent).</summary>
    public static string YesOrNo(string claim, string share)
    {
        var said = Regex.IsMatch(claim, "^(?:half|一半)$", Plain) ? 50 : Regex.Match(claim, "百分之(?<n>.+)") is { Success: true } zh ? NumberOf(zh.Groups["n"].Value) ?? -1 : AmountOf(claim);
        if (said <= 0) return string.Empty;
        return Math.Abs(said - AmountOf(share)) < 0.05 ? PromptLanguage.A("对，", "Yes: ", "Ya: ") : PromptLanguage.A("不是，是 ", "No, it is ", "Tidak, yang betul ialah ");
    }

    /// <summary>What stands behind the words in front of a list: 「考核方式：平时 20%，…」.</summary>
    private static string AfterHead(string line) => line.IndexOfAny([':', '：']) is > 0 and var colon && !Percent.IsMatch(line[..colon]) && Percent.Matches(line[colon..]).Count > 1 ? line[(colon + 1)..] : line;

    private static readonly Regex ShareWord = Words(@"占|多少|几分|\b(?:worth|how|much|count|when|what)\b");

    private static double AmountOf(string share) => double.TryParse(Amount.Match(share).Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : 0;
    private static string Unit(string share) => Amount.Match(share) is { Success: true } m ? share[(m.Index + m.Length)..] : string.Empty;
    private static string Capital(string s) => s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;
    private static string Plainly(double n) => Math.Round(n, 1).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"how many quizzes are there?": those that stand in the plan by their numbers, or the number it gives; else its lines as they stand, and that it gives none.</summary>
    private static (string Text, IReadOnlyList<KnowledgeHit> Hits)? CountOf(string kind, IReadOnlyList<KnowledgeHit> pages)
    {
        static string Line(string text) => Regex.Replace(text, @"^[-–—•·*]\s*", string.Empty).TrimEnd('.', '。');
        static IReadOnlyList<KnowledgeHit> Once(IEnumerable<KnowledgeHit> hits) => hits.DistinctBy(h => (h.DocumentId, h.Page)).ToList();
        var there = ExamsAll.IsMatch(kind) ? RowsOfMarks(pages).Parts.Where(p => OfExams.IsMatch(p.Name)).Select(p => (Thing: p.Name, p.Share, p.Hit)).ToList()
            : Enumerable.Range(1, 15).Select(n => kind + " " + n.ToString(CultureInfo.InvariantCulture)).Select(name => (Thing: name, Lines: LinesOf(name, pages))).TakeWhile(x => x.Lines.Count > 0)
                .Select(x => (x.Thing, Share: ShareOf(x.Thing, pages)?.Share ?? string.Empty, x.Lines[0].Hit)).ToList();
        if (there.Count > 1)
        {
            var list = string.Join(PromptLanguage.A("、", ", ", ", "), there.Select(t => t.Thing + (t.Share.Length > 0 ? PromptLanguage.A($"（{t.Share}）", $" ({t.Share})", $" ({t.Share})") : string.Empty)));
            return (PromptLanguage.A($"{there.Count} 次：{list}。", $"{there.Count}: {list}.", $"{there.Count}: {list}."), Once(there.Select(t => t.Hit)));
        }

        var lines = LinesOf(kind, pages);
        if (lines.Count == 0) return null;
        var told = lines.Select(l => (l.Text, l.Hit, N: Times.Match(l.Text) is { Success: true } t ? t.Groups["n"].Value : HowMany.Match(l.Text) is { Success: true } h ? h.Groups["n"].Value : string.Empty)).Where(l => l.N.Length > 0).ToList();
        if (told.Select(t => t.N).Distinct().Count() == 1)
            return (PromptLanguage.A($"{told[0].N} 次。资料里写的是「{Line(told[0].Text)}」。", $"{told[0].N}. The material says: \"{Line(told[0].Text)}\".", $"{told[0].N}. Bahan menyatakan: \"{Line(told[0].Text)}\"."), [told[0].Hit]);
        return (PromptLanguage.A("资料里没有写一共几次，写到的是：", "The material does not say how many there are. What it says:", "Bahan tidak menyatakan jumlahnya. Yang dinyatakan:") + string.Concat(lines.Take(5).Select(l => "\n- " + Line(l.Text))), Once(lines.Take(5).Select(l => l.Hit)));
    }

    /// <summary>What each of the things counts, and their sum when it was asked for; null when one of them has no share of its own in the plan.</summary>
    public static (string Text, IReadOnlyList<KnowledgeHit> Hits)? Together(Asked asked, IReadOnlyList<KnowledgeHit> pages)
    {
        if (asked.Count) return CountOf(asked.Of, pages);
        var shares = new List<(string Thing, string Share, string Line, KnowledgeHit Hit)>();
        // one kind: its own row when there is one, else each of them by its number
        if (!asked.Of.Contains('\n'))
        {
            // 「考试一共占多少」: the midterm and the final are both exams
            if (asked.Sum && ExamsAll.IsMatch(asked.Of) && RowsOfMarks(pages).Parts.Where(p => OfExams.IsMatch(p.Name)).ToList() is { Count: > 1 } exams)
                shares.AddRange(exams.Select(p => (p.Name, p.Share, p.Line, p.Hit)));
            for (var n = 1; shares.Count == n - 1 && n <= 12 && ShareOf(asked.Of + " " + n.ToString(CultureInfo.InvariantCulture), pages) is var (each, row, at); n++) shares.Add((asked.Of + " " + n.ToString(CultureInfo.InvariantCulture), each, row, at));
            if (shares.Count < 2)
                return ShareOf(asked.Of, pages) is var (one, its, page) ? (PromptLanguage.A($"{one}。资料里写的是「{its.TrimEnd('.', '。')}」。", $"{one}. The material says: \"{its.TrimEnd('.', '。')}\".", $"{one}. Bahan menyatakan: \"{its.TrimEnd('.', '。')}\"."), [page]) : null;
        }

        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var thing in shares.Count > 0 ? [] : asked.Of.Split('\n'))
        {
            // "is the final worth more than the quiz?" with Quiz 1 and Quiz 2 in the plan: both of them together (12-25)
            if (ShareOf(thing, pages) is not var (share, line, hit))
            {
                if (SumOfKind(thing, pages) is not { } sum) return null;
                (share, line, hit) = (sum.Share, sum.Line, sum.Hit);
                parts[thing] = sum.Parts;
            }

            shares.Add((thing, share, line, hit));
        }

        var text = PromptLanguage.A("资料里写的是：", "The material says:", "Bahan menyatakan:") + string.Concat(shares.Select(s => $"\n- {PromptLanguage.A(s.Thing, s.Thing, LocalMalay.Named(s.Thing))}{PromptLanguage.A("：", ": ", ": ")}{s.Share}{parts.GetValueOrDefault(s.Thing)}"));
        if (asked.Sum && shares.Select(s => Unit(s.Share).Trim()).Distinct().Count() == 1)
            text = PromptLanguage.A("一共 ", "Together ", "Jumlahnya ") + Plainly(shares.Sum(s => AmountOf(s.Share))) + Unit(shares[0].Share) + PromptLanguage.A("。", ". ", ". ") + text;
        // "is the final worth more than the midterm?", 「期中和期末哪个占得多」
        if (asked.Claim.Length > 0 && shares is [var a, var b] && Unit(a.Share).Trim() == Unit(b.Share).Trim())
        {
            var (x, y) = (AmountOf(a.Share), AmountOf(b.Share));
            var lead = Math.Abs(x - y) < 0.05 ? PromptLanguage.A("一样多。", "They count the same. ", "Markahnya sama. ")
                : asked.Claim is "?" ? PromptLanguage.A($"{(x > y ? a.Thing : b.Thing)}占得多。", $"{Capital(x > y ? a.Thing : b.Thing)} counts more. ", $"{Capital(LocalMalay.Named(x > y ? a.Thing : b.Thing))} membawa lebih banyak markah. ")
                : asked.Claim is ">" == x > y ? PromptLanguage.A("是的。", "Yes. ", "Ya. ") : PromptLanguage.A("不是。", "No. ", "Tidak. ");
            text = lead + text;
        }

        return (text, shares.Select(s => s.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList());
    }

    /// <summary>
    /// Every part of the mark with its share. Parts that do not make up the whole are not called the whole mark: then the lines that give shares are quoted as they stand. Null when the plan
    /// gives fewer than two.
    /// </summary>
    public static (string Text, IReadOnlyList<KnowledgeHit> Hits)? AllOf(IReadOnlyList<KnowledgeHit> pages)
    {
        var (parts, lines, whole) = RowsOfMarks(pages);
        var hits = lines.Select(l => l.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList();
        if (parts.Count > 1 && whole > 0 && Math.Abs(parts.Sum(p => AmountOf(p.Share)) - whole) < 0.6)
            return (PromptLanguage.A("成绩由这几项组成：", "The mark is made up of:", "Markah terdiri daripada:") + string.Concat(parts.Select(p => $"\n- {p.Name} {p.Share}{p.Inner}")), hits);
        return lines.Count is > 0 and < 10 && lines.Sum(l => Percent.Matches(l.Text).Count) > 1
            ? (PromptLanguage.A("资料里写到分数的是：", "What the material says of the marks:", "Yang dinyatakan bahan tentang markah:") + string.Concat(lines.Select(l => "\n- " + Regex.Replace(l.Text, @"^[-–—•·*]\s*", string.Empty))), hits) : null;
    }

    private sealed record Part(string Name, string Share, string Line, KnowledgeHit Hit) { public string Inner { get; init; } = string.Empty; }

    private static readonly Regex
        OnlyNote = new(@"^(?:covers?|covering|based\s+on|on\s+(?:weeks?|chapters?)|(?:weeks?|chapters?)\s*\d|涵盖|范围|包括|考第)", Plain),
        WhenInName = new(@"\s+(?:(?:due|in|by|on)\s+)?weeks?\s*\d+(?:\s*[-–—]\s*\d+)?$|\s+all\s+topics$|\s+covers?\s.*$", Plain);

    /// <summary>The parts of the mark with their shares, the lines they stand in, and what they make up together.</summary>
    private static (List<Part> Parts, List<(string Text, KnowledgeHit Hit)> Lines, double Whole) RowsOfMarks(IReadOnlyList<KnowledgeHit> pages)
    {
        var (parts, lines, whole) = (new List<Part>(), new List<(string Text, KnowledgeHit Hit)>(), 100.0);
        // "Coursework (40%):" and the rows under it that make up its 40
        var (group, open, inner) = (-1, 0.0, new List<string>());
        foreach (var hit in pages)
        {
            var head = string.Empty;
            foreach (var line in WeekAsked.Lines(hit))
            {
                if (MarksHead.IsMatch(line)) { head = line; continue; }
                if (WeekAsked.OpensWithWeek(line)) { head = string.Empty; continue; }
                // "Component | Marks", and under it "Lab reports 25"
                if (head.Length > 0 && !Percent.IsMatch(line) && BareNumber.Match(line) is { Success: true } bare)
                {
                    if (WholeSum.IsMatch(line.Trim())) { whole = AmountOf(bare.Value); head = string.Empty; continue; }
                    var unit = Regex.IsMatch(head, "[%％]|percent|百分", Plain) ? "%" : PromptLanguage.A(" 分", " marks", " markah");
                    parts.Add(new Part(NameOf(line[..bare.Index]), bare.Groups["n"].Value + unit, line, hit));
                    lines.Add((line, hit));
                    continue;
                }

                // 「访谈作业 35%（至少访谈3人）」: what stands in brackets behind the share is no bar that must be reached (12-28)
                if (!Percent.IsMatch(line) || LateSaid.IsMatch(line) || Bars.IsMatch(Regex.Replace(line, @"(?<=[%％]\s*)[(（][^)）%％]*[)）]", " "))) continue;
                if (lines.All(l => l.Text != line)) lines.Add((line, hit)); else continue;
                var pieces = PartsOf(AfterHead(line)).ToList();
                // 12-29: "Test 1 in Week 9, covers Weeks 1-7 20%" was the part "covers Weeks 1-7": the share stands behind a note, and the part is what the row begins with
                if (pieces is [var lone] && OnlyNote.IsMatch(lone.Name) && NameOf(Regex.Split(AfterHead(line), "[,，;；]")[0]) is { Length: > 1 } first && !OnlyNote.IsMatch(first)) pieces = [(first, lone.Share)];
                pieces = pieces.Select(p => (WhenInName.Replace(p.Name, string.Empty) is { Length: > 2 } bareName ? bareName.Trim() : p.Name, p.Share)).ToList();
                if (open > 0.5 && pieces.Count > 0 && pieces.Sum(p => AmountOf(p.Share)) <= open + 0.05)
                {
                    inner.AddRange(pieces.Select(p => $"{p.Name} {p.Share}"));
                    open -= pieces.Sum(p => AmountOf(p.Share));
                    if (open < 0.05 && group >= 0) parts[group] = parts[group] with { Inner = PromptLanguage.A("（", " (", " (") + string.Join(PromptLanguage.A("，", ", ", ", "), inner) + PromptLanguage.A("）", ")", ")") };
                    continue;
                }

                open = 0;
                foreach (var piece in pieces)
                    if (WholeSum.IsMatch(piece.Name)) whole = AmountOf(piece.Share); else parts.Add(new Part(piece.Name, piece.Share, line, hit));
                if (pieces.Count == 1 && Regex.IsMatch(line, @"[:：]\s*$")) (group, open, inner) = (parts.Count - 1, AmountOf(pieces[0].Share), []);
            }
        }

        return (parts.Where(p => p.Name.Length > 1).DistinctBy(p => Even(p.Name)).ToList(), lines, whole);
    }

    /// <summary>A file that is a course plan by what stands in it: rows of weeks with tests or work to hand in among them, or shares of tests and work that make up the whole mark.</summary>
    public static bool ReadsAsPlan(IReadOnlyList<KnowledgeHit> pages)
    {
        var rows = pages.SelectMany(p => WeekAsked.Lines(p)).Where(WeekAsked.OpensWithWeek).Distinct().ToList();
        var (parts, _, whole) = RowsOfMarks(pages);
        var work = parts.Count(p => WorkNamed.IsMatch(p.Name) || OfExams.IsMatch(p.Name) || WholeKind(p.Name));
        if (work >= 2 && (rows.Count > 0 || whole > 0 && Math.Abs(parts.Sum(p => AmountOf(p.Share)) - whole) < 0.6)) return true;
        // "OSCE 50%, Case write-ups 30%, Reflection 20%": no part has a name that is known, and they make up the whole mark (12-28)
        if (parts.Count >= 2 && Math.Abs(parts.Sum(p => AmountOf(p.Share)) - (whole > 0 ? whole : 100)) < 0.6 && (rows.Count >= 2 && parts.Count >= 3 || rows.Count > 0 && pages.SelectMany(p => WeekAsked.Lines(p)).Any(l => MarksHead.IsMatch(l)))) return true;
        return rows.Count >= 4 && (work > 0 || rows.Any(r => WorkNamed.IsMatch(r) || OfExams.IsMatch(r)));
    }

    private static string NameOf(string words) => Regex.Replace(Regex.Replace(Bracket.Replace(words, " "), @"\s+", " "), @"^[\s\d.)、•·*–—:：-]+(?=\D)|[\s:：=|（(–—,，、.。-]+$|\s*(?:占|是|is|are|worth|counts?(?:\s+for)?)\s*$", string.Empty, Plain).Trim();

    /// <summary>"two assignments (2 x 10%), one test 20%", "10% Quizzes": each with its own share.</summary>
    private static IEnumerable<(string Name, string Share)> PartsOf(string text)
    {
        // a comma in brackets parts nothing
        var flat = Bracket.Replace(text, m => m.Value.Replace(',', '\u0001').Replace('，', '\u0002').Replace('、', '\u0003').Replace(";", "\u0004").Replace("；", "\u0005"));
        foreach (var piece in Regex.Split(flat, @"[,，、;；|•·]|\s+(?:and|plus|dan)\s+", Plain).Select(p => p.Trim()).Where(p => p.Length > 1))
        {
            var outside = Bracket.Replace(piece, m => new string(' ', m.Length));
            var own = Percent.Matches(outside);
            if (own.Count > 1)
            {
                // a table in one line: each share ends its piece, or opens it
                var cuts = own[0].Index == 0 ? own.Select(m => m.Index).Append(piece.Length).ToList() : own.Select(m => m.Index + m.Length).Prepend(0).ToList();
                foreach (var part in cuts.Zip(cuts.Skip(1), (a, b) => piece[a..b]))
                    if (Percent.Match(part) is { Success: true } its) yield return (NameOf(part.Remove(its.Index, its.Length)), its.Value.Trim());
            }
            else if (own.Count == 1) yield return (NameOf(piece.Remove(own[0].Index, own[0].Length)), own[0].Value.Trim());
            else if (Times.Match(piece) is { Success: true } n && n.Groups["u"].Success)
                yield return (NameOf(piece), Plainly(AmountOf(n.Groups["n"].Value) * AmountOf(n.Groups["p"].Value)) + n.Groups["u"].Value);
            else if (Percent.Matches(piece) is [var inside]) yield return (NameOf(piece), inside.Value.Trim());
        }
    }
}
