using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// Marks the student tells, and what they come to by the shares of the course plan (12-28): "so how much of the 100 is that", 「期末只考了40 总分还能及格吗 我前面拿了35」, "like if i got zero on both",
// "85 for assignment, 70 mid, 90 and 60 quizzes, total so far?". The program adds; nothing here is left to a model. And 「计划里没写是吗」 behind an answer from the plan.

public static partial class FrameMessages
{
    /// <summary>One part's score on top of the marks that are there.</summary>
    public static string T450(string part, double got, double share, double marks, double had) => PromptLanguage.A(
        $"{part}拿 {CaN(got)} 分（满分 100，占 {CaN(share)}%），折合 {CaN(marks)} 分；加上前面的 {CaN(had)} 分，总评 {CaN(marks + had)} 分。",
        $"{CaN(got)} out of 100 in the {part}, which counts {CaN(share)}%, is {CaN(marks)} marks. With the {CaN(had)} you have already, the total is {CaN(marks + had)}. ",
        $"{CaN(got)} daripada 100 dalam {part} ({CaN(share)}%) ialah {CaN(marks)} markah. Dengan {CaN(had)} yang sudah ada, jumlahnya {CaN(marks + had)}. ");

    /// <summary>"so how much of the 100 is that".</summary>
    public static string T451(double marks) => PromptLanguage.A($"占整门课 100 分里的 {CaN(marks)} 分。", $"{CaN(marks)} of the 100 marks of the whole course.", $"{CaN(marks)} daripada 100 markah seluruh kursus.");

    /// <summary>「第八周之前的内容都考吗 包不包括第八周」.</summary>
    public static string T453(string test, int week, int from, int until, string line) => PromptLanguage.A($"第 {week} 周之前的都考，第 {week} 周不包括：{test}考第 {from} 到第 {until} 周。资料里写的是「{Shown(line)}」。",
        $"Everything before week {week} is covered, week {week} itself is not: the {test} covers weeks {from} to {until}. The material says: \"{Shown(line)}\".", $"Semua sebelum minggu {week} diliputi, minggu {week} tidak: {test} meliputi minggu {from} hingga {until}. Bahan menyatakan: \"{Shown(line)}\".");

    /// <summary>「计划里没写是吗」, behind an answer from the plan that did not hold it.</summary>
    public static string T452(IReadOnlyList<string> lines) => PromptLanguage.A("对，计划里没有写这一点。", "Right, the plan does not say that. ", "Ya, pelan tidak menyatakannya. ")
        + (lines.Count == 0 ? string.Empty : PromptLanguage.A($"写到它的只有：{string.Join("；", lines.Select(l => $"「{Shown(l)}」"))}。", $"It only has: {string.Join("; ", lines.Select(l => $"\"{Shown(l)}\""))}. ", $"Yang ada hanya: {string.Join("; ", lines.Select(l => $"\"{Shown(l)}\""))}. "))
        + PromptLanguage.A("最稳妥是问老师。", "It is safest to ask your lecturer.", "Paling selamat ialah bertanya kepada pensyarah anda.");
}

public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        ScOfWhole = new(@"\b(?:how\s+(?:much|many)|what)\b.{0,24}\bof\s+(?:the\s+)?(?:whole|total|100|hundred|overall|course|final\s+(?:mark|grade))\b|\b(?:in|out\s+of)\s+the\s+total\b.*\bhow\s+(?:much|many)\b|(?:占|是|算|折)?总(?:分|评|成绩)(?:里面?|的)?(?:占|是|算|有)?(?:多少|几)", Loose),
        ScThat = new(@"\b(?:that|it|this|those|they)\b|这|那|它|^\W*(?:占|折|算)", Loose),
        ScHave = new(@"(?:我)?(?:前面|之前|目前|现在|已经|平时|别的|其他|其它)(?:的)?(?:一共|总共|加起来|都|就|只)?(?:已经)?(?:拿|有|得|攒|是)(?:了|到)?\s*(?<h>\d{1,3}(?:\.\d)?)\s*分?(?!\s*(?:天|周|个|次|点|号|月|%|％))"
            + @"|\b(?:i(?:['’]?ve)?\s+(?:have|got|already\s+have|already\s+got)|with|have|got)\s+(?:about\s+)?(?<h>\d{1,3}(?:\.\d)?)\s*(?:marks?|points?|%)?\s*(?:so\s+far|already|before\s+(?:the\s+)?final|from\s+(?:the\s+)?(?:others?|rest|course\s*work|carry\s*marks?))\b|\bso\s+far\s+(?:i\s+)?(?:have|got|am\s+at)\s+(?<h>\d{1,3}(?:\.\d)?)|\b(?:carry\s*marks?|course\s*work)\s*(?:is|are|was|of|:)?\s*(?<h>\d{1,3}(?:\.\d)?)", Loose),
        ScPass = new(@"及格|能过|过得了|挂科|会挂|\bpass|\bfail", Loose),
        ScZero = new(@"\b(?:zero|0|nothing|no\s+marks?)\s+(?:on|in|for|from)\s+(?:both|them|all|each|it|that|the\b)|\b(?:skip|miss|fail|flunk)(?:ed)?\s+(?:both|them|all\s+of\s+them)\b|(?:都|全部?|两次|两个)(?:都)?(?:是|得|拿|考)?(?:了)?(?:零|0)分|(?:都|两次|两个)(?:都)?(?:没去|没考|没交|不交|不考|缺考)", Loose),
        ScNotWritten = new(@"(?:计划|资料|课程|大纲|里面?|上面?|那里|那份|文件)?(?:里面?|上面?|中)?(?:都|也|是|真的)?(?:没有?|没)(?:写|说|提|提到|讲)(?:到|过)?(?:这个?|那个?)?(?:是吗|是吧|对吗|对吧|吗|么|吧|是不是)?\W*$"
            + @"|\b(?:(?:the\s+)?(?:plan|outline|syllabus|pdf|file|it)\s+(?:does\s*n['’]?t|does\s+not|did\s*n['’]?t)\s+(?:say|mention|tell|cover|have)|(?:not|isn['’]?t|nothing)\s+(?:written|mentioned|stated|said|about\s+(?:it|that))?\s*(?:in|on)\s+(?:the\s+)?(?:plan|outline|syllabus|there|it))\b", Loose),
        ScTwoZh = new(@"(?<a>\d{1,3})\s*(?:分)?\s*(?:和|跟|、|,|，|/)\s*(?<b>\d{1,3})\s*(?:分)?\s*的?(?:两次|两个)?(?<k>小测验?|测验|作业)|(?:两次|两个)?(?<k>小测验?|测验|作业)(?:分别)?(?:是|考了|拿了|得了|考|拿)?\s*(?<a>\d{1,3})\s*(?:分)?\s*(?:和|跟|、|/)\s*(?<b>\d{1,3})", Loose),
        ScTwoEn = new(@"\b(?<a>\d{1,3})\s*(?:,|and|&|/)\s*(?<b>\d{1,3})\s+(?:(?:for|in|on)\s+)?(?:(?:the|both|my)\s+)*(?:two\s+)?(?<k>quiz|test|assignment|lab)(?:zes|s)\b|\b(?:(?:the|both|my)\s+)*(?:two\s+)?(?<k>quiz|test|assignment|lab)(?:zes|s)\s*(?:were|are|got|was|is|:|=)?\s*(?<a>\d{1,3})\s*(?:,|and|&|/)\s*(?<b>\d{1,3})\b(?!\s*%)", Loose),
        ScMid = new(@"\bmids?\b(?!\s*-?\s*(?:term|day|week|night|morning|afternoon|year|sem|size|way|point|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)\w*))", Loose);

    // asked of a course: whether attendance counts, a book to buy, a lab; heard as something of the program or of the world outside
    private static readonly Regex
        ScMadeUp = new(@"(?:什么|啥|哪些|哪几项|怎么)(?:才|到底|究竟)?(?:都)?(?:算|计)(?:分|入|进)|分数?怎么(?:算|来)|\bwhat\s+(?:actually\s+|really\s+)?counts\b(?!\s+(?:as|for)\b)", Loose),
        ScCourse = new(@"(?<t>考勤|出勤|点名|签到|课本|教材|教科书|参考书|补考|缓考|开卷|闭卷|助教|学分|平时分|实验课|小组作业)|\b(?<t>attendance|text\s*books?|resits?|re-?takes?|make-?up\s+(?:test|exam|quiz)|(?:open|closed?)[\s-]*book|credit\s+hours?|extra\s+credit|group\s+project)\b|\b(?:have|there)\s+(?:a\s+|any\s+)?(?<t>labs?)\b", Loose),
        ScBuys = new(@"\bwhere\b|\bcheap|\bprice|\bhow\s+much\s+(?:is|does)\b|哪里?买|在哪买|帮我(?:买|订|借)|多少钱|便宜", Loose),
        ScWeekOf = new(@"^(?<x>.+?)(?:是|在)(?:第几|哪一?|哪个)(?:周|个?星期)[？?。]?$|^Which\s+week\s+is\s+(?<x>.+?)\s*\??$", Loose),
        ScDateAsked = new(@"几号|几月|哪天|哪一天|什么日期|(?<!第)星期几|周几|\b(?:what|which)\s+(?:date|day)\b|\bwhen(?:['’]?s)?\b", Loose),
        ScWeeksAsked = new(@"(?:哪几|哪些|几到几|第几到第几)周|\b(?:which|what)\s+weeks\b|\b(?:from|up\s+to)\s+(?:which|what)\s+week\b", Loose);

    /// <summary>A question on a course that was heard as one on the program or on the world outside, a date that was heard as a week, and the weeks a test covers.</summary>
    private async Task<Meaning> ScReadAsync(Meaning read, string said, List<MeaningLine> lines, CancellationToken ct)
    {
        if (!NwReader || said.Length > 120 || said.Contains('\n')) return read;
        if (read.Kind is MeaningReader.App or MeaningReader.Outside && ScMadeUp.IsMatch(said) && !NamesTheApp.IsMatch(said) && await CaPlanAsync(said, ct).ConfigureAwait(false) is not null)
        {
            NoteMeant("asked of the course: what counts");
            return new Meaning(MeaningReader.Ask, string.Empty, [said.Any(SearchTerms.IsCjk) ? "成绩怎么算？" : "How is the mark made up?"]);
        }

        if (read.Kind is MeaningReader.App or MeaningReader.Outside or MeaningReader.Ask && ScCourse.Match(said) is { Success: true } topic && !ScBuys.IsMatch(said) && !NamesTheApp.IsMatch(said) && (topic.Value.StartsWith("have", StringComparison.OrdinalIgnoreCase) || topic.Value.StartsWith("there", StringComparison.OrdinalIgnoreCase) || !lines.Any(l => l.Name.Contains(topic.Groups["t"].Value, StringComparison.OrdinalIgnoreCase)))
            && (read.Kind != MeaningReader.Ask || read.Say is [{ } plain0] && PlanTable.Read(plain0) is null && PlainRead.OfPlan(plain0) is null) && await CaPlanAsync(said, ct).ConfigureAwait(false) is not null)
        {
            var t = topic.Groups["t"].Value.Trim();
            var one = said.Any(SearchTerms.IsCjk) ? $"计划里有没有写{t}？" : $"Does the plan say anything about {t}?";
            NoteMeant("asked of the course: " + one);
            return new Meaning(MeaningReader.Ask, string.Empty, [one]);
        }

        if (read is { Kind: MeaningReader.Ask, Say: [{ } plain] } && ScWeekOf.Match(plain.Trim()) is { Success: true } week && week.Groups["x"].Value.Trim() is { Length: > 1 } x)
        {
            var zh = plain.Any(SearchTerms.IsCjk);
            var asked = ScWeeksAsked.IsMatch(said) ? zh ? $"{x}考哪几周？" : $"Which weeks does {x} cover?"
                : ScDateAsked.IsMatch(said) && !NtWeekNumber.IsMatch(said) && lines.Any(l => l.Day is not null && l.Name.Equals(x, StringComparison.OrdinalIgnoreCase)) ? zh ? $"{x}是什么时候？" : $"When is {x}?" : null;
            if (asked is not null) { NoteMeant("as the words ask for it: " + asked); return read with { Say = [asked] }; }
        }

        return read;
    }

    /// <summary>"90 and 60 quizzes" is one for each of them: "quiz 1 90, quiz 2 60".</summary>
    // "full marks in both quizzes", 「两次小测都满分」, 「作业满分」: the whole of it (12-28)
    private static readonly Regex
        ScFullTwoEn = new(@"\b(?:full|top|perfect)\s+(?:marks?|scores?)\s+(?:in|on|for)\s+(?:(?:the|both|my|all)\s+)*(?:two\s+)?(?<k>quiz|test|assignment|lab)(?:zes|s)\b|\b(?:both\s+|the\s+two\s+)(?<k>quiz|test|assignment|lab)(?:zes|s)\s+(?:were\s+|are\s+|got\s+)?(?:full|perfect)(?:\s+marks?|\s+scores?)?\b", Loose),
        ScFullOneEn = new(@"\b(?:full|top|perfect)\s+(?:marks?|scores?)\s+(?:in|on|for)\s+(?:(?:the|my)\s+)*(?<k>(?:quiz|test|assignment|lab|mid[\s-]?term|project|final)(?:\s+(?:test|exam|report))?(?:\s*\d)?)\b(?!\s*(?:is|are|was)\b)", Loose),
        ScFullTwoZh = new(@"(?:两次|两个|两回)(?<k>小测验?|测验|作业)(?:也|又)?(?:都|全部?|全都)?(?:是|拿了?|考了?|得了?)?(?:了)?满分(?!\s*\d)|(?<k>小测验?|测验)(?:两次|两个)?(?:都|全都)(?:是|拿了?|考了?|得了?)?满分(?!\s*\d)", Loose),
        ScFullOneZh = new(@"(?<k>(?:期中|期末)(?:考试?|测试)?|小测验?[一二三四\d]|测验[一二三四\d]|作业|项目)(?:也|又)?(?:是|拿了?|考了?|得了?)?(?:了)?满分(?!\s*\d|是|为)", Loose);

    private static string ScWhole(string said) => ScFullOneZh.Replace(ScFullTwoZh.Replace(ScFullOneEn.Replace(ScFullTwoEn.Replace(said,
        m => $"{m.Groups["k"].Value} 1 100 out of 100, {m.Groups["k"].Value} 2 100 out of 100"), m => $"{m.Groups["k"].Value} 100 out of 100"),
        m => $"{m.Groups["k"].Value}一100/100，{m.Groups["k"].Value}二100/100"), m => $"{m.Groups["k"].Value}100/100");

    private static string ScEach(string said0) => ScWhole(said0) is var said ? ScMid.Replace(ScTwoEn.Replace(ScTwoZh.Replace(said,
        m => $"{m.Groups["k"].Value}一{m.Groups["a"].Value}，{m.Groups["k"].Value}二{m.Groups["b"].Value}"),
        m => $"{m.Groups["k"].Value} 1 {m.Groups["a"].Value}, {m.Groups["k"].Value} 2 {m.Groups["b"].Value}"), "mid-term") : said0;

    private static double? ScShare(string? words) => double.TryParse(Regex.Match(words ?? string.Empty, @"\d+(?:\.\d+)?").Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null;

    /// <summary>What the marks the student tells come to; null when the sentence is not of this kind.</summary>
    private async Task<ChatReply?> ScoresAsync(string message, CancellationToken ct)
    {
        if (KnowledgeStore is null || message.Length > 160 || message.Contains('\n') || CurrentFrame is { Waiting: not "none" }) return null;
        var said = PkTyped(message) ?? message;
        ChatReply Told(string text, IReadOnlyList<KnowledgeHit> hits, string what)
        {
            Log?.Invoke("course plan: " + what + ", worked out by the program");
            _pkAt = _turnNo;
            return ChatReply.Of(text) with { ByProgram = true, Sources = SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
        }

        // "so how much of the 100 is that", behind "60 out of 100 in the mid-term test is 12 of its 20 marks"
        if (_marksTold is { } told && _turnNo - told.Turn <= 1 && _talkSoFar.Count > 0 && ScOfWhole.IsMatch(said) && ScThat.IsMatch(said) && !MkKind.IsMatch(said)
            && told.Marks.Where(m => _talkSoFar[^1].Answer.Contains(m.Name, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } last)
        {
            _marksTold = (_turnNo, told.Marks);
            return Told(FrameMessages.T451(Math.Round(last.Sum(m => m.Marks), 2)), [], "the marks just told, of the whole");
        }

        // 「期末只考了40 总分还能及格吗 我前面拿了35」
        if (ScHave.Match(said) is { Success: true } have && double.TryParse(have.Groups["h"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var had))
        {
            var rest = said.Remove(have.Index, have.Length);
            if (MkKind.Matches(rest) is [var kind] && MkScore.Matches(MkKind.Replace(rest, " ")) is [var score] && double.TryParse(score.Groups["n"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var got) && !Regex.IsMatch(rest, @"\bneed\b|要考|需要|才能|至少", Loose)
                && await CaPlanAsync(said, ct).ConfigureAwait(false) is { } plan && PlanTable.ShareOf(kind.Value.Trim(), plan.Pages) is var (words, line, hit) && ScShare(words) is { } share && had <= 100 - share)
            {
                var full = score.Groups["m"].Success && double.TryParse(score.Groups["m"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var of) && of > 0 ? of : 100;
                if (got <= full)
                {
                    var name = PlanTable.SharesIn(plan.Pages).Parts.FirstOrDefault(p => p.Line == line).Name is { Length: > 1 } called ? called : kind.Value.Trim();
                    _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Share, name), [plan.Document.Id]);
                    var mark = Math.Round(got / full * share, 2);
                    var pass = !ScPass.IsMatch(said) ? string.Empty : plan.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet)).FirstOrDefault(l => PassMarkLine.IsMatch(l)) is { } passes ? PromptLanguage.A($"及格线：「{FrameMessages.Shown(passes)}」。", $"On passing the plan says: \"{FrameMessages.Shown(passes)}\".", $"Tentang lulus, pelan menyatakan: \"{FrameMessages.Shown(passes)}\".") : FrameMessages.T357();
                    return Told(FrameMessages.T450(name, Math.Round(got / full * 100, 1), share, mark, had) + pass, [hit], "a score on top of the marks that are there");
                }
            }
        }

        // "like if i got zero on both": these marks are gone
        if (ScZero.IsMatch(said) && await CaPlanAsync(said, ct).ConfigureAwait(false) is { } its)
        {
            var parts = PlanTable.SharesIn(its.Pages).Parts;
            List<string> about = [said, message, _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 ? _talkSoFar[^1].Said : string.Empty];
            var gone = about.Select(a => parts.Where(p => OwnPart(a, p.Name) || MkKind.Matches(a).Any(k => CaIs(p.Name, k.Value) || PlanTable.PartOf(k.Value, [p.Name]) >= 0)).ToList()).FirstOrDefault(g => g.Count > 0);
            if (gone is { Count: > 1 } && gone.Count < parts.Count)
            {
                var lost = gone.Sum(g => g.Share);
                _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Share, gone[0].Name), [its.Document.Id]);
                return Told(FrameMessages.T348Without(string.Join(PromptLanguage.A("」和「", " and the ", " dan "), gone.Select(g => g.Name)), lost).TrimEnd(), gone.Select(g => g.Hit).DistinctBy(h => (h.DocumentId, h.Page)).ToList(), "marks that are gone");
            }
        }

        // 「计划里没写是吗」, behind an answer from the plan
        if (ScNotWritten.IsMatch(said) && said.Length <= 40 && _planTalk is { } talk && _turnNo - talk.Turn <= 1 && _talkSoFar.Count > 0 && await CaPlanAsync(said, ct).ConfigureAwait(false) is { } file && file.Document.Id is var id && talk.Documents.Contains(id))
        {
            var thing = talk.Asked.Thing;
            var rows = thing.Length < 2 ? [] : file.Pages.SelectMany(h => PlainRead.LinesOf(h.Text ?? h.Snippet).Select(l => (Text: l.Trim(), Hit: h))).Where(l => l.Text.Length is > 3 and <= 120 && PlanTable.NamesOf(thing).Take(3).Any(g => g.Any(n => PlanTable.Has(l.Text, n)))).DistinctBy(l => l.Text).Take(3).ToList();
            _planTalk = (_turnNo, talk.Asked, talk.Documents);
            return Told(FrameMessages.T452([.. rows.Select(r => r.Text)]), [.. rows.Select(r => r.Hit).DistinctBy(h => (h.DocumentId, h.Page))], "whether the plan says it");
        }

        return null;
    }
}
