using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>How plainly a sentence of the material says that something will be examined or must be learnt.</summary>
public enum ExamHintKind
{
    /// <summary>No such word, or the sentence only gives an exam's time, place or marks.</summary>
    None,

    /// <summary>A word that may mean it and often does not ("important", "likely", "note that").</summary>
    Word,

    /// <summary>It speaks of an exam, a test or a quiz.</summary>
    Mention,

    /// <summary>It says so in as many words ("likely to be tested", "必考", "key point:").</summary>
    Plain,
}

/// <summary>One sentence that may be a hint, as it stands on its page.</summary>
public sealed record ExamCandidate(int Page, string Quote, ExamHintKind Kind);

/// <summary>A hint to show. <paramref name="Sure"/>: a model that passed the trial read it; otherwise the student is asked to look.</summary>
public sealed record ExamHint(int Page, string Quote, bool Sure, ExamHintKind Kind);

/// <summary>
/// Design 47, 3-2: what the material itself says about what will be examined. The program finds the sentences that may say it (R1);
/// a model that passed the trial picks among them (R2), and what the material says in as many words is kept even when the model
/// passes over it (the user's 12-24 word: keywords and the model together). No sentence: no model is asked and nothing is shown.
/// The program shows the sentence and its page, never a verdict of its own.
/// </summary>
public static partial class ExamHints
{
    /// <summary>R4: pages with text that are looked at in one go.</summary>
    public const int MaxPages = 60;

    /// <summary>Sentences given to the model in one question.</summary>
    public const int Batch = 12;

    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The smallest local model, in billions of parameters, that passed the trial of design 47, 3-2 (of 6 hints at least 5
    /// picked, of 6 sentences that only look like one at most 1). Until a size has been measured none counts as passed: the
    /// sentences are then listed for the student to judge.
    /// </summary>
    public static double PassedFrom => double.PositiveInfinity;

    /// <summary>The model that may judge: on this computer, held to a shape, and of a size that passed.</summary>
    public static IConstrainedModelProvider? Judge(IModelProvider? provider)
    {
        var used = provider is FallbackModelProvider chain ? chain.CloudFirst ? null : chain.Primary : provider;
        return used is IConstrainedModelProvider held && OnDevice.Is(used) && EvidencePick.SizeOf(used.Id) is { } size && size >= PassedFrom ? held : null;
    }

    /// <summary>R1: the sentences of these pages that may be a hint, in order; the same sentence on several pages counts once.</summary>
    public static IReadOnlyList<ExamCandidate> Candidates(IEnumerable<(int Page, string Text)> pages)
    {
        var found = new List<ExamCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (page, text) in pages)
        {
            var sentences = EvidencePick.Sentences(ImagePageText.Unmarked(text), int.MaxValue, least: 2); // 「重点：」 is a line too
            for (var i = 0; i < sentences.Count; i++)
            {
                var quote = sentences[i];
                var kind = Of(quote);
                if (kind == ExamHintKind.None) continue;
                // a label on its own ("考试重点", "Key points:") says nothing without the line under it
                if (IsLabel(quote) && i + 1 < sentences.Count && quote.Length + sentences[i + 1].Length < ReaderEvidence.MaxQuote)
                    quote = quote + "\n" + sentences[++i]; // as on the page, so the page can be searched for it
                if (quote.Length < ReaderEvidence.MinQuote) continue; // a label with nothing under it
                if (seen.Add(ReaderEvidence.Normalize(quote))) found.Add(new ExamCandidate(page, quote, kind));
            }
        }

        return found;
    }

    /// <summary>R1 and R2: what the words of one sentence show. A sentence about an exam's time, place or marks is none.</summary>
    public static ExamHintKind Of(string? sentence)
    {
        var s = Regex.Replace(sentence ?? string.Empty, @"\s+", " ").Trim();
        if (s.Length == 0) return ExamHintKind.None;
        if (Examined().IsMatch(s)) return ExamHintKind.Plain;
        var exam = Exam().IsMatch(s);
        if (exam && Arrangement().IsMatch(s)) return ExamHintKind.None;
        if (KeyPoint().IsMatch(s)) return ExamHintKind.Plain;
        if (exam) return ExamHintKind.Mention;
        return MayBe().IsMatch(s) ? ExamHintKind.Word : ExamHintKind.None;
    }

    /// <summary>Only the label: under 24 characters and little left once the words of the lists are taken away.</summary>
    private static bool IsLabel(string quote)
    {
        if (quote.Length > 24) return false;
        var rest = LabelWord().Replace(quote, string.Empty);
        return rest.Count(char.IsLetter) < 4;
    }

    public static (string System, string User) Prompt(IReadOnlyList<ExamCandidate> list)
    {
        var lang = EvidencePick.IsChinese(string.Join("\n", list.Select(c => c.Quote))) ? "zh" : "en";
        string Seg(string id) => PromptCatalog.Segment(PromptKeys.LectureExamHints, id + "-" + lang);
        var user = new StringBuilder().AppendLine(Seg("list"));
        for (var k = 0; k < list.Count; k++)
        {
            var s = Regex.Replace(list[k].Quote, @"\s+", " ");
            user.AppendLine($"[{k + 1}] " + (s.Length > 200 ? s[..200] + "…" : s));
        }

        return (Seg("system"), user.AppendLine().Append(Seg("ask")).ToString());
    }

    /// <summary>R2: numbers of the list, or none at all.</summary>
    public static ConstrainedOutput Shape(int sentences)
    {
        var numbers = string.Join(" | ", Enumerable.Range(1, sentences).Select(n => $"\"{n}\""));
        var gbnf = $"root ::= \"{{\\\"s\\\": [\" (n (\", \" n){{0,{sentences - 1}}})? \"]}}\"\nn ::= " + numbers;
        var schema = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>
            {
                ["s"] = new Dictionary<string, object>
                {
                    ["type"] = "array", ["maxItems"] = sentences,
                    ["items"] = new Dictionary<string, object> { ["type"] = "integer", ["enum"] = Enumerable.Range(1, sentences).ToArray() },
                },
            },
            ["required"] = new[] { "s" },
            ["additionalProperties"] = false,
        });
        return new ConstrainedOutput(gbnf, schema, 12 + sentences * 4);
    }

    /// <summary>The numbers picked, or null when the answer is not in the shape asked for (nothing was judged then).</summary>
    public static IReadOnlySet<int>? Parse(string? raw, int sentences)
    {
        var text = raw ?? string.Empty;
        int open = text.IndexOf('['), close = text.IndexOf(']', Math.Max(0, open));
        if (open < 0 || close < 0) return null;
        return Number().Matches(text[open..close]).Select(m => int.TryParse(m.Value, out var n) ? n : 0).Where(n => n >= 1 && n <= sentences).ToHashSet();
    }

    /// <summary>The sentences to show from one judged list: the model's, and what the material says in as many words.</summary>
    public static IEnumerable<ExamHint> Judged(IReadOnlyList<ExamCandidate> list, IReadOnlySet<int> picked) =>
        list.Where((c, k) => picked.Contains(k + 1) || c.Kind == ExamHintKind.Plain).Select(c => new ExamHint(c.Page, c.Quote, true, c.Kind));

    /// <summary>With nobody to judge: only sentences that speak of an exam or say it plainly, for the student to look at.</summary>
    public static IEnumerable<ExamHint> Unjudged(IReadOnlyList<ExamCandidate> list) =>
        list.Where(c => c.Kind >= ExamHintKind.Mention).Select(c => new ExamHint(c.Page, c.Quote, false, c.Kind));

    /// <summary>Words that name an exam by themselves.</summary>
    private const string EnExam = @"exams?|examinations?(?!\s+of\b)|quiz(?:zes)?|mid-?\s?terms?|past(?:[- ]year)?\s+papers?|test\s+(?:papers?|questions?)|finals\s+questions?|final\s+(?:exam|papers?)"
        + @"|(?:class|final|practice|open[- ]book|closed[- ]book|in[- ]class|end[- ]of[- ](?:term|year|chapter))\s+tests?";

    /// <summary>
    /// "test" and "final" are an exam only in such a place ("in the test", "every final"): 919 pages of real lectures spoke of a
    /// test figure, a litmus test, a Test-and-Set instruction and a final position, and never of an exam (12-24).
    /// </summary>
    private const string EnTest = @"(?:tests?(?!\s+(?:data|cases?|sets?|tubes?|statistics?|values?|suites?|scores?|results?|figures?|programs?|runs?|servers?|benches|bench|images?|sentences?|inputs?|for|whether|if|and|the|a|an)\b|-)"
        + @"|finals?(?=\s*(?:$|[.,;:!?)]|exam|test|paper|question|and\b|so\b|every\b|last\b|this\b)))";

    private const string En = EnExam + "|" + EnTest;

    // 参考、思考、备考、考虑、考察 are not about an exam, and neither are 周期中 and 学期末
    private const string ZhExam = @"(?<![参思备])(?:考试|考题|考卷|考纲|考(?=[到了过的这哪你]|大家|一[道题]|[，。、；！？]|$))|试卷|真题|小测|测验|随堂测|单元测|(?<![周长短学假时初近定])期[中末]";

    // not the "test" of statistics or of software
    private const string NotAnExam = @"(?<!\b(?:hypothesis|t|z|f|chi-square|unit|significance|blood|stress|regression|integration|system|acceptance|smoke|load|performance|usability|automated|functional|software|failing|passing|litmus|turing|acid)[- ](?=tests?\b))";

    [GeneratedRegex(@"\b(?:" + EnExam + @")\b|\b(?:in|on|before)\s+(?:(?:the|your|this|every|most|past|each|our|last|next)\s+){1,2}(?:\w+\s+)?" + NotAnExam + EnTest + @"\b"
        + @"|\b(?:your|every|last\s+year's|for\s+(?:the|this))\s+" + NotAnExam + EnTest + @"\b|\bexaminable\b|" + ZhExam + @"|\b(?:peperiksaan|ujian|kuiz)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Exam();

    /// <summary>The material says this part is examined.</summary>
    [GeneratedRegex(
        @"\bexaminable\b|\b(?:likely|sure|bound)\s+to\s+(?:be\s+)?(?:\w+\s+)?(?:tested|examined|asked|assessed|appear|come\s+(?:up|out))\b"
        + @"|\b(?:appears?|comes?\s+(?:up|out)|came\s+(?:up|out)|(?:be|is|are)(?=\s+(?:in|on)\b)|asked|tested|examined|covered|included)\s+(?:\w+\s+){0,2}?(?:in|on|for)\s+(?:the|your|this|every|most|past|each)\s+(?:\w+\s+){0,2}?(?:"
        + En + @")\b(?!\s+(?:hall|room|venue|week|period|date|time|day|timetable|schedule|data|case|set|tube))"
        + @"|(?:必|常|会|要|爱|可能|经常|每年都?|历年都?|年年)考(?!虑|察|究|古|证|量|核|勤|研|官|取|上|入|文|据|生|场|试)|考过|考点(?!设|在|为|地址)|考试(?:的)?(?:重点|范围)|(?:期中|期末|小测|测验)[^，。；！？]{0,8}(?:会|要|常|必|都)(?:有|出|考)"
        + @"|\b(?:akan|selalu|sering|mungkin)\s+(?:keluar|ditanya|diuji|masuk)\b|\b(?:keluar|masuk|ditanya)\s+(?:dalam|di)\s+(?:peperiksaan|ujian|kuiz)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Examined();

    /// <summary>The material says this part must be learnt.</summary>
    [GeneratedRegex(
        @"^\W*(?:very\s+|most\s+)?(?:important|key\s+(?:points?|concepts?|ideas?|formulas?|facts?)|exam\s+(?:tips?|focus|hints?|notes?)|must[- ]knows?|remember|take\s+note)\s*(?:[:：!]|\s[-–—]\s)"
        // "remember the schema of the other day" only looks back, and "server 2 must know to ask" is no student (real lectures, 12-24)
        + @"|^\W*remember\s+(?:this|these|how\s+to)\b(?!\s+(?:from|last|time))|\bmust-know\b"
        + @"|\b(?:you|students?)\s+(?:must|should|need\s+to|have\s+to|are\s+expected\s+to)\s+(?:\w+\s+)?(?:know(?!\s+(?:about|if|whether))|remember|memori[sz]e|learn|understand|be\s+able\s+to)\b"
        + @"|\bmake\s+sure\s+(?:that\s+)?you\s+(?:know|understand|remember|can\s+(?:explain|define|derive|draw|trace|prove|list|describe|calculate|compute|solve|state|write|compare))\b"
        + @"|\bimportant\s+(?:to\s+(?:know|remember|understand|memori[sz]e|learn)|for\s+(?:the|your)\s+(?:\w+\s+)?(?:" + En + @"))\b|\bmemori[sz]e\s+(?:this|the|these)\b|\bby\s+heart\b"
        + @"|^\W*★|^\W*重点(?!大学|学校|高校|中学|实验室|项目|企业|城市)|重点\s*[:：]|(?:本[章节课讲页]|这[章节课讲页]|复习|学习|教学)(?:的)?重点|重点(?:掌握|记|复习|理解|看|内容|公式|概念)|重要\s*[:：!！]"
        + @"|(?:必须|务必|一定要|要求|需要|重点)[^，。；！？]{0,4}(?:掌握|背下来|背熟|会背|牢记|熟记|记牢)|(?:请|大家|同学们?|你们?|务必|一定)[^，。；！？]{0,8}(?:记住|牢记|背下来|背熟)|^\W*(?:必须|要)?(?:记住|牢记|背下来|背熟)"
        + @"|(?:必须|务必|需要|都要|重点)[^，。；！？]{0,2}记住(?=\W*$|[，。；！：])" // 「这几个端口号必须记住」, not 「浏览器记住密码」 or 「服务器必须记住每个客户」
        + @"|\b(?:mesti|perlu|wajib|harus)\s+(?:tahu|ingat|hafal|kuasai|faham|dihafal|diingat)\b|^\W*(?:penting|ingat)\s*[:!]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyPoint();

    [GeneratedRegex(@"\b(?:important|importantly|remember|(?:must|need\s+to)\s+know|note\s+that|likely|essential|memori[sz]e|tested|examined|assessed)\b|\bkey\s+(?:points?|concepts?|ideas?)\b"
        + @"|重点(?!大学|学校|高校|中学|实验室|项目|企业|城市)|重要|必须掌握|记住|牢记|★|\b(?:penting|ingat|hafal)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MayBe();

    /// <summary>R2: an exam's date, clock time, length, place or share of the marks.</summary>
    [GeneratedRegex(
        @"\d{1,2}\s*[:.]\s*\d{2}(?!\d)|\b\d{1,2}\s*(?:am|pm|a\.m\.|p\.m\.)|\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|\b\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b"
        + @"|\b(?:jan|feb|mar|apr|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d{1,2}\b|\bweek\s+\d+\b|\d+\s*(?:%|％|percent\b|per\s+cent\b|marks?\b|points?\b|minutes?\b|mins?\b|hours?\b)|\b(?:venue|hall|room|duration|weight(?:age|ing)?|worth|invigilators?|seat(?:ing|s)?|timetable)\b"
        + @"|\d+\s*月\s*\d+\s*[日号]|(?:周|星期|礼拜)[一二三四五六日天]|第\s*[\d一二三四五六七八九十]+\s*周|\d+\s*(?:点|分钟|小时|分(?![类析布子])|成)|[一二三四五六七八九十两]\s*(?:个)?小时|考场|教室|地点|时长|占[^，。；]{0,12}(?:%|％|分|成)|百分之|开卷|闭卷|准考证"
        + @"|\bcancel+ed\b|\bpostponed\b|\brescheduled\b|延期|推迟|取消|改期|\b(?:jam|pukul|dewan|bilik|tempat)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Arrangement();

    [GeneratedRegex(@"exam(?:ination)?s?|tests?|quiz(?:zes)?|finals?|midterms?|important|key|points?|concepts?|focus|tips?|hints?|notes?|remember|must|know|考试|考点|必考|常考|重点|重要|本[章节课讲]|复习|内容|记住|penting|ingat|peperiksaan", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelWord();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Number();
}

public sealed partial class DocLecture
{
    /// <summary>
    /// Design 47, 3-2 R1 and R2: the exam hints of these pages. No sentence that may be one: no model is asked. A list nobody
    /// could judge (no model that passed, the time ran out, no usable answer) comes back for the student to look at. A cancel
    /// from the caller is thrown. <paramref name="looked"/>: the page of the last sentence judged, for a progress line.
    /// </summary>
    public async Task<IReadOnlyList<ExamHint>> ExamHintsAsync(IEnumerable<(int Page, string Text)> pages, IModelProvider? provider,
        IProgress<int>? looked = null, CancellationToken ct = default)
    {
        var found = ExamHints.Candidates(pages);
        if (found.Count == 0) return [];
        var judge = ExamHints.Judge(provider);
        var result = new List<ExamHint>();
        for (var at = 0; at < found.Count; at += ExamHints.Batch)
        {
            ct.ThrowIfCancellationRequested();
            var list = found.Skip(at).Take(ExamHints.Batch).ToList();
            looked?.Report(list[^1].Page);
            var picked = judge is null ? null : await PickHintsAsync(list, judge, ct).ConfigureAwait(false);
            result.AddRange(picked is null ? ExamHints.Unjudged(list) : ExamHints.Judged(list, picked));
        }

        return result;
    }

    /// <summary>R2: the numbers a model picks from one list; null when the time ran out, it failed or gave no list.</summary>
    public async Task<IReadOnlySet<int>?> PickHintsAsync(IReadOnlyList<ExamCandidate> list, IConstrainedModelProvider model, CancellationToken ct = default)
    {
        var (system, user) = ExamHints.Prompt(list);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(ExamHints.Budget);
        try
        {
            PromptTrace?.Invoke(system, user);
            var raw = await model.CompleteConstrainedAsync(system, user, ExamHints.Shape(list.Count), budget.Token).ConfigureAwait(false);
            var picked = ExamHints.Parse(raw, list.Count);
            _log?.Invoke($"exam hints: {list.Count} sentences, answered \"{Clip(Collapse(raw), 60)}\"");
            return picked;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log?.Invoke($"exam hints: time ran out after {ExamHints.Budget.TotalSeconds:0} s");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("exam hints failed: " + ex.Message);
            return null;
        }
    }
}
