using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-26: "i got 65 for the midterm, how many marks is that", 「期中考了65，折合多少分」: the share stands in the course plan, the rest is a sum of the program's own.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        MkKind = new(@"\b(?:quiz(?:zes)?|tests?|mid[\s-]?terms?(?:\s+(?:test|exam|examination))?|finals?(?:\s+(?:exam|examination|test))?|exams?|assignments?|labs?(?:\s+(?:reports?|tests?|work))?|projects?|reports?|homework|tutorials?|presentations?|participation|attendance|essays?)(?:\s*(?:no\.?\s*|#\s*)?[1-9]\b(?!\s*(?:%|/|out\b|marks?|points?)))?"
            + @"|(?:期中|期末)(?:考试?|测试|测验|报告|项目)?|小测验?\s*(?:[一二三四五六]|[1-9](?![\d.分]))?|测验\s*(?:[一二三四五六]|[1-9](?![\d.分]))?|(?:大)?作业\s*(?:[一二三四五六]|[1-9](?![\d.分]))?|实验(?:[一二三四五六])?(?:报告)?|项目|报告|平时(?:成绩|分)?|出勤|考勤|机考|(?:小组)?(?:汇报|展示)", Loose),
        MkScore = new(@"(?<![\d.])(?<!\b(?:weeks?|wks?|chapters?|lectures?|pages?|units?|sections?|rooms?|slides?)\s{0,2})(?<n>\d{1,3}(?:\.\d)?)(?:\s*(?:/|out\s+of|满分|共)\s*(?<m>\d{1,3})|\s*[（(]\s*(?:满分|out\s+of|/)\s*(?<m>\d{1,3})\s*分?\s*[)）])?(?![\d.])(?!\s*(?:天|周|个?小时|分钟|秒|点|号|月|日|days?|weeks?|hours?|hrs?|minutes?|mins?|am\b|pm\b|[:：]\d))", Loose),
        MkOfCourse = new(@"[A-Za-z]{2,4}\s?\d{3}|\b(?:pass|marks?|grades?|grading|worth|midterm|final|quiz|course|plan)\b|能过|及格|成绩|分|期中|期末|小测|课", Loose),
        MkGot = new(@"\b(?:i\s+)?(?:got|scored|have|had|received|made|my\s+(?:score|mark|result)\b)|(?:我)?[^，,]{0,6}(?:考了?|拿了?|得了?|是)\s*\d{1,3}|\d{1,3}\s*分", Loose),
        MkFull = new(@"(?:满分(?:是|为)?|out\s+of|full\s+marks?\s+(?:is|are|was)|total\s+(?:is|was)\s*)\s*(?<m>\d{1,3})", Loose),
        MkAsks = new(@"\btotal\s+(?:so\s+far|now|then)\b|\bso\s+far\W*$|(?:目前|现在|到现在)(?:一共|总共|加起来)|加起来(?:多少|几)|\b(?:how\s+(?:many|much)\s+(?:marks?|points?|percent|%|of\s+(?:the\s+|my\s+)?(?:total|final\s+(?:mark|grade)|grade|overall)|is\s+(?:that|it)|does\s+(?:that|it)\s+(?:give|make|count|bring|add)|do\s+i\s+(?:have|get))|what(?:['’]?s|\s+is|\s+does|\s+do|\s+will|\s+would)\s+(?:that|it|this|i|my\s+(?:total|mark|score|grade))\b[^?]{0,24}(?:\b(?:give|worth|make|have|get|got|total|overall|so\s+far|grade|weighted|in\s+marks|of\s+the)\b|\?|$)|so\s+far|weighted|convert)"
            + @"|折合|折算|换算|算(?:到|进|成|下来)|(?:占|是|得|拿|有|值)(?:了)?(?:多少|几)(?:分|个点)|(?:多少|几)分(?:了)?[？?]?$|目前(?:有|是)?(?:多少|几)|总(?:评|分|成绩)里", Loose),
        MkNot = new(@"\bneed\b|\bto\s+(?:pass|get|reach|score)\b|\blate\b|需要|还差|至少|才能|及格|迟交|晚交|晚\S{0,2}天|\bif\s+i\s+(?:skip|miss|fail)", Loose);

    /// <summary>The scores said and what each is of; empty when the sentence is not such a question.</summary>
    /// <param name="told">The talk is about the course: 「期中我考了65」 is enough, with nothing asked.</param>
    private static List<(string Thing, double Got, double? Full)> MarksSaid(string message, bool told = false)
    {
        if (message.Length > 160 || message.Contains('\n') || MkNot.IsMatch(message) || !told && !MkAsks.IsMatch(message)) return [];
        message = ScEach(message);   // "90 and 60 quizzes": one for each of them (Scores.cs)
        var found = new List<(string Thing, double Got, double? Full)>();
        var pieces = Regex.Split(message, @"\s*(?:[,，;；、。]|\band\b|\bplus\b|和|以及|加上)\s*", RegexOptions.IgnoreCase).Where(p => p.Length > 0).ToList();
        var full = MkFull.Match(message) is { Success: true } f && double.TryParse(f.Groups["m"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var all) && all > 0 ? all : (double?)null;
        string? thing = null;
        foreach (var piece in pieces)
        {
            var kinds = MkKind.Matches(piece).Select(m => m.Value.Trim()).ToList();
            var rest = MkFull.Replace(MkKind.Replace(piece, " "), m => m.Value.StartsWith("out", StringComparison.OrdinalIgnoreCase) ? m.Value : " ");
            var scores = MkScore.Matches(rest).Select(m => (Got: double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture), Full: m.Groups["m"].Success ? double.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : (double?)null)).ToList();
            if (kinds.Count > 1 || scores.Count > 1) return [];
            thing = kinds.Count == 1 ? kinds[0] : thing;
            // 「期中拿了14分，满分20，小测一5分满分5」: each full score is of the score it stands behind (12-28)
            var its = MkFull.Match(piece) is { Success: true } own && double.TryParse(own.Groups["m"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var ownFull) && ownFull > 0 ? ownFull : (double?)null;
            if (scores.Count == 0 && its is not null && found.Count > 0 && found[^1].Full is null or 0 && found[^1].Got <= its) { found[^1] = found[^1] with { Full = its }; continue; }
            if (scores is not [var score]) continue;
            if (score.Full is null && its is not null && score.Got <= its) score = score with { Full = its };
            if (score.Full is { } of && (of <= 0 || score.Got > of) || score.Full is null && score.Got > 100) return [];
            found.Add((thing ?? string.Empty, score.Got, score.Full));
            thing = null;
        }

        // one full score for all of them, and none of them above it
        if (full is not null && MkFull.Matches(message).Count == 1 && found.All(f9 => f9.Full is null && f9.Got <= full)) found = [.. found.Select(f9 => f9 with { Full = full })];

        // "i got 65, how many marks is that for the midterm"
        if (found is [{ Thing.Length: 0 } alone] && MkKind.Matches(message) is [var later]) found = [(later.Value.Trim(), alone.Got, alone.Full)];
        return found.Count is > 0 and <= 6 ? found : [];
    }

    // "i got 2 assignments", "i have 1 quiz on friday": how many there are, and no score
    private static readonly Regex MkCounts = new(@"\b\d{1,2}\s+(?:more\s+|other\s+)?(?:quiz|test|exam|assignment|project|lab|report|midterm|final|class|paper)\w*|\d+\s*[个次份场]", Loose);

    private static readonly Regex MkShareAsked = new(@"(?:是|占|算)(?:总分|总成绩|整科|全科)?(?:的)?\s*(?:\d{1,3}(?:\.\d+)?\s*(?:[%％]|个点)|百分之[\d一二三四五六七八九十]{1,4})\s*(?:吧|对吧|对不对|是吧|没错吧|是不是|吗|么|嘛|来着)[？?。\s]*$|\b(?:is|counts?(?:\s+for)?|worth)\s+\d{1,3}\s*(?:%|percent)\s*,?\s*(?:right|correct|yeah|no|isn['’]?t\s+it|innit)?\s*\?*\s*$", Loose);

    /// <summary>The scores in a sentence that asks for nothing: 「期中我考了65」, "got 8 out of 10 for quiz 1", or any score while a course is talked of.</summary>
    private List<(string Thing, double Got, double? Full)> MarksToldIn(string message)
    {
        // 「小测二是10%吧」, "final is 50%, right?": the share is asked for, and nobody got ten marks (12-27)
        var tells = MkGot.IsMatch(message) && !MkShareAsked.IsMatch(message) && !MkCounts.IsMatch(message) && !SaysDay(message) && !HourSaid.IsMatch(message)
            && (MkKind.IsMatch(message) || _talkSoFar.Count > 0 && _talkSoFar[^1] is var before && _turnNo - before.Turn <= 1 && MkOfCourse.IsMatch(before.Said));
        return MarksSaid(message, tells);
    }

    private async Task<ChatReply?> MarksOfAsync(string message, CancellationToken ct)
    {
        var said = MarksToldIn(message);
        if (said.Count == 0 || KnowledgeStore is not { } kb || CurrentFrame is { Waiting: not "none" }) return null;
        var talk = _planTalk is { } last && _turnNo - last.Turn <= 2 ? last : ((int Turn, PlanTable.Asked Asked, HashSet<long> Documents)?)null;
        if (said is [{ Thing.Length: 0 } bare])
        {
            if (talk is not { Asked.Thing.Length: > 1 } spoken) return null;
            said = [(spoken.Asked.Thing, bare.Got, bare.Full)];
        }

        if (said.Any(s => s.Thing.Length == 0)) return null;
        var documents = Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList();
        var plans = documents.Count == 0 ? [] : await Task.Run(() => Plans(documents, kb), ct).ConfigureAwait(false);
        var code = CodeOf(message);
        var those = plans.Where(p => code.Length == 0 || CodeOf(p.Document.Name) == code || CodeOf(Regex.Replace(p.Pages.FirstOrDefault()?.Text ?? string.Empty, @"\n[\s\S]*$", string.Empty)) == code)
            .Select(p => (Plan: p, Shares: said.Select(s => PlanTable.ShareOf(s.Thing, p.Pages)).ToList())).Where(p => p.Shares.All(s => s is not null)).ToList();
        if (those.Count > 1 && talk is { } t && those.Where(p => t.Documents.Contains(p.Plan.Document.Id)).ToList() is [var talked]) those = [talked];
        if (those.Count is 0 or > 4) return null;
        var answers = new List<string>();
        var told = new List<(string Name, double Marks)>();
        foreach (var (plan, shares) in those)
        {
            var rows = new List<(string Thing, double Got, double Full, double Share, double Marks, bool Whole)>();
            for (var i = 0; i < said.Count; i++)
            {
                if (!double.TryParse(Regex.Match(shares[i]!.Value.Share, @"\d+(?:\.\d+)?").Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var share) || share <= 0) return null;
                // "4 for quiz 1", which counts 5: the 4 are of these 5
                // (a final that counts for half is marked out of 100: "要是期末只考50分" are 25 of its 50)
                var small = said[i].Full is null && said[i].Got <= share && share < 40;
                var full = small ? share : said[i].Full ?? 100;
                rows.Add((said[i].Thing, said[i].Got, full, share, Math.Round(said[i].Got / full * share, 2), said[i].Full is null && !small));
            }

            told = rows.Select(r => (r.Thing, r.Marks)).ToList();
            answers.Add((those.Count > 1 ? plan.Document.Name + PromptLanguage.A("：", ": ", ": ") : string.Empty) + FrameMessages.T343(rows) + (WkTotalEn.IsMatch(message) || WkTotalZh.IsMatch(message) ? FrameMessages.T378(rows.Sum(r => r.Marks) + 100 - rows.Sum(r => r.Share), 100 - rows.Sum(r => r.Share)) : string.Empty) + (those.Count == 1 ? string.Concat(shares.Select(s => s!.Value.Line).Distinct().Take(3).Select(l => PromptLanguage.A($"资料里写的是「{l.TrimEnd('.', '。')}」。", $" The material says: \"{l.TrimEnd('.', '。')}\".", $" Bahan menyatakan: \"{l.TrimEnd('.', '。')}\"."))) : string.Empty));
        }

        var hits = those.SelectMany(p => p.Shares.Select(s => s!.Value.Hit)).DistinctBy(h => (h.DocumentId, h.Page)).ToList();
        _planTalk = (_turnNo, new PlanTable.Asked(PlanTable.Want.Share, said[0].Thing), those.Select(p => p.Plan.Document.Id).ToHashSet());
        if (those.Count == 1) _marksTold = (_turnNo, [.. (_marksTold is { } had && _turnNo - had.Turn <= 8 ? had.Marks : []).Where(m => told.All(n => !n.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase))), .. told]);
        Log?.Invoke($"course plan: marks of {string.Join(", ", said.Select(s => s.Thing))}, worked out by the program");
        return ChatReply.Of(string.Join("\n", answers)) with { ByProgram = true, Sources = SourcesOf(hits), Retrieval = PlanTrace(hits.Count) };
    }
}

public static partial class FrameMessages
{
    /// <summary>12-26: scores turned into the marks they bring, by the shares of the plan.</summary>
    public static string T343(IReadOnlyList<(string Thing, double Got, double Full, double Share, double Marks, bool Whole)> rows)
    {
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        var each = string.Join(PromptLanguage.A("", " ", " "), rows.Select(r => PromptLanguage.A($"{r.Thing}占 {N(r.Share)} 分，满分 {N(r.Full)} 拿了 {N(r.Got)}，折合 {N(r.Marks)} 分。",
            $"{N(r.Got)} out of {N(r.Full)} in the {r.Thing} is {N(r.Marks)} of its {N(r.Share)} marks.", $"{N(r.Got)} daripada {N(r.Full)} dalam {r.Thing} ialah {N(r.Marks)} daripada {N(r.Share)} markahnya.")));
        var total = rows.Count < 2 ? string.Empty : PromptLanguage.A($"加起来 {N(rows.Sum(r => r.Marks))} 分，这几项一共 {N(rows.Sum(r => r.Share))} 分。", $" Together that is {N(rows.Sum(r => r.Marks))} of {N(rows.Sum(r => r.Share))} marks.", $" Jumlahnya {N(rows.Sum(r => r.Marks))} daripada {N(rows.Sum(r => r.Share))} markah.");
        var how = rows.Any(r => r.Whole) ? PromptLanguage.A("按满分 100 算的，满分不是 100 就告诉我。这是算出来的，以老师说的为准。", " I took 100 as the full score; tell me if it was another one. This is worked out from the plan: your lecturer's figure is the one that counts.", " Markah penuh dikira sebagai 100; beritahu saya jika lain. Ini hasil kiraan daripada pelan: angka pensyarah anda yang muktamad.")
            : PromptLanguage.A("这是算出来的，以老师说的为准。", " This is worked out from the plan: your lecturer's figure is the one that counts.", " Ini hasil kiraan daripada pelan: angka pensyarah anda yang muktamad.");
        return each + total + how;
    }
}
