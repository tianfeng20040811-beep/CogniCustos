using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One judge verdict: relevance and a category, never the material itself.</summary>
public sealed record JudgeVerdict(string ArtifactId, string Title, bool Relevant, string Category, double Score);

/// <summary>
/// The isolated judgement step (docs/PARTITION-MODEL.md §3.2): it may look at
/// unconfirmed material, but it only reports a verdict and a handle - never the body.
/// </summary>
public interface IJudge
{
    IReadOnlyList<JudgeVerdict> Find(string question, IReadOnlyList<RawArtifact> candidates, double threshold = KeywordJudge.Half);
}

/// <summary>
/// Deterministic v1: how many of the question's own words are in the artifact's title +
/// summary, with a few category buckets. No model, so it runs offline and its answers
/// are reproducible; swapping in a model means another <see cref="IJudge"/>.
/// </summary>
public sealed class KeywordJudge : IJudge
{
    private static readonly (string Category, string[] Words)[] Buckets =
    [
        ("日程", ["日程", "考试", "课表", "上课", "schedule", "exam", "class", "calendar"]),
        ("邮件", ["邮件", "通知", "email", "mail", "notice"]),
        ("课程", ["课程", "teaching", "syllabus", "akp", "course"]),
        ("任务", ["任务", "截止", "ddl", "due", "deadline", "task"]),
    ];

    public IReadOnlyList<JudgeVerdict> Find(string question, IReadOnlyList<RawArtifact> candidates,
        double threshold = KeywordJudge.Half)
    {
        // 12-24 (real window): the little words counted here, "is" and "for", 时 and 会, so once a mail had been read every question about a
        // lecture carried "unconfirmed material that may be relevant" with mails about something else. Only words that say something count now
        var asked = SearchTerms.ForQuery(question);
        if (asked.Count == 0) return [];

        var verdicts = new List<JudgeVerdict>();
        foreach (var artifact in candidates)
        {
            // the judge reads the summary only: R1 is all it is allowed to see
            var said = artifact.Title + " " + artifact.Summary;
            var material = SearchTerms.ForIndex(said).ToHashSet(StringComparer.Ordinal);
            if (material.Count == 0) continue;

            var score = (double)asked.Count(material.Contains) / asked.Count;
            if (OtherCourse(question, said)) score = 0;
            else if (score < Half && SameArrangement(question, said)) score = Half;
            verdicts.Add(new JudgeVerdict(artifact.Id, artifact.Title, score >= threshold, Categorize(artifact), score));
        }

        return verdicts
            .OrderByDescending(v => v.Score)
            .ToList();
    }

    private static string Categorize(RawArtifact artifact)
    {
        var haystack = (artifact.Title + " " + artifact.Summary + " " + artifact.Source).ToLowerInvariant();
        foreach (var (category, words) in Buckets)
        {
            if (words.Any(haystack.Contains)) return category;
        }

        return PromptLanguage.L("其他", "other");
    }

    /// <summary>Half of the words that say something: enough for a mail to be about the same thing.</summary>
    public const double Half = 0.5;

    private const RegexOptions NoCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>The question is about when, where or by when, not about the subject of a lecture.</summary>
    private static readonly Regex AsksWhen = new(
        @"什么时候|啥时候|几点|几号|哪天|哪一天|哪里|在哪|时间|地点|截止|要交|改到|改期|\b(?:when|where|what\s+(?:time|day|date)|venue|due|deadline|moved|postponed)\b", NoCase);

    /// <summary>The same thing in both languages: a Chinese question about an English mail, and the other way round.</summary>
    private static readonly Regex[] Alike =
    [
        new(@"考试|测验|小测|期中|期末|\b(?:exam(?:ination)?s?|quiz(?:zes)?|tests?|midterms?|finals?)\b", NoCase),
        new(@"作业|报告|\b(?:assignments?|homework|coursework|reports?|submissions?)\b", NoCase),
        new(@"调课|停课|补课|上课|讲座|辅导课|实验课|\b(?:class(?:es)?|lectures?|tutorials?|labs?)\b", NoCase),
        new(@"选课|注册|报名|\b(?:registration|register|enrolment|enrollment)\b", NoCase),
    ];

    private static readonly Regex CourseCode = new(@"(?<![A-Za-z])[A-Za-z]{2,4}\s?\d{3}(?!\d)", RegexOptions.CultureInvariant);

    private static HashSet<string> Codes(string text) =>
        CourseCode.Matches(text).Select(m => m.Value.Replace(" ", string.Empty).ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);

    /// <summary>Each names a course, and they are not the same one.</summary>
    private static bool OtherCourse(string question, string material) =>
        Codes(question) is { Count: > 0 } asked && Codes(material) is { Count: > 0 } said && !asked.Overlaps(said);

    /// <summary>Both are about the same kind of arrangement ("ABC101 期中考试在哪里考" and "ABC101 Midterm Exam: venue and time").</summary>
    private static bool SameArrangement(string question, string material) =>
        AsksWhen.IsMatch(question) && Alike.Any(a => a.IsMatch(question) && a.IsMatch(material));
}

/// <summary>
/// The model-backed judge. It keeps the same contract as the keyword one — a verdict and
/// a handle, never the material — and it still degrades to the deterministic judge when
/// no model answers, so a missing model never breaks the conversation.
///
/// The model only ever sees the title and the R1 summary (§3.2), capped to keep the prompt
/// small: the point of the judge is a cheap filter, not another assistant.
/// </summary>
public sealed class ModelJudge : IJudge
{
    public const int MaxCandidates = 8;
    public const int MaxSummaryChars = 80;

    private readonly Func<IModelProvider?> _provider;
    private readonly IJudge _fallback;

    public ModelJudge(Func<IModelProvider?> provider, IJudge? fallback = null)
    {
        _provider = provider;
        _fallback = fallback ?? new KeywordJudge();
    }

    public IReadOnlyList<JudgeVerdict> Find(string question, IReadOnlyList<RawArtifact> candidates,
        double threshold = KeywordJudge.Half)
    {
        // the deterministic pass always runs: it is free, and it is the answer if the
        // model is unavailable or answers something unparsable
        var deterministic = _fallback.Find(question, candidates, threshold);

        var provider = Provider();
        if (provider is null || candidates.Count == 0) return deterministic;

        var picked = Ask(provider, question, candidates.Take(MaxCandidates).ToList());
        if (picked is null) return deterministic;

        var merged = new List<JudgeVerdict>();
        foreach (var artifact in candidates)
        {
            if (picked.TryGetValue(artifact.Id, out var choice))
            {
                merged.Add(new JudgeVerdict(artifact.Id, artifact.Title, choice.Relevant,
                    string.IsNullOrWhiteSpace(choice.Category) ? DeterministicCategory(deterministic, artifact.Id) : choice.Category,
                    choice.Relevant ? 1.0 : 0.0));
                continue;
            }

            merged.Add(deterministic.FirstOrDefault(v => v.ArtifactId == artifact.Id)
                       ?? new JudgeVerdict(artifact.Id, artifact.Title, false, PromptLanguage.L("其他", "other"), 0));
        }

        return merged;
    }

    private static string DeterministicCategory(IReadOnlyList<JudgeVerdict> deterministic, string id) =>
        deterministic.FirstOrDefault(v => v.ArtifactId == id)?.Category ?? PromptLanguage.L("其他", "other");

    private IModelProvider? Provider()
    {
        try
        {
            var provider = _provider();
            return provider is { IsAvailable: true } ? provider : null;
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, (bool Relevant, string Category)>? Ask(IModelProvider provider,
        string question, IReadOnlyList<RawArtifact> candidates)
    {
        var lines = new System.Text.StringBuilder();
        foreach (var artifact in candidates)
        {
            var summary = artifact.Summary.Length > MaxSummaryChars
                ? artifact.Summary[..MaxSummaryChars]
                : artifact.Summary;
            lines.Append($"#{artifact.Id} 标题：{artifact.Title} 摘要：{summary}\n");
        }

        var system = PromptCatalog.Render(PromptKeys.JudgeSystem);
        var user = "问题：" + question + "\n\n材料：\n" + lines + PromptCatalog.Render(PromptKeys.JudgeFormat);

        string answer;
        try
        {
            answer = provider.CompleteAsync(system, user).GetAwaiter().GetResult();
        }
        catch
        {
            return null;
        }

        return Parse(question, answer, candidates);
    }

    /// <summary>Tolerant parse: a small model will wrap JSON in prose or fences.</summary>
    private static Dictionary<string, (bool, string)>? Parse(string question, string answer,
        IReadOnlyList<RawArtifact> candidates)
    {
        if (string.IsNullOrWhiteSpace(answer)) return null;

        var start = answer.IndexOf('[');
        var end = answer.LastIndexOf(']');
        if (start < 0 || end <= start) return null;

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answer[start..(end + 1)]);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array) return null;

            var map = new Dictionary<string, (bool, string)>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != System.Text.Json.JsonValueKind.Object) continue;

                var id = item.TryGetProperty("id", out var idElement) ? idElement.ToString().TrimStart('#') : "";
                if (id.Length == 0) continue;

                var relevant = item.TryGetProperty("relevant", out var relevantElement)
                               && (relevantElement.ValueKind == System.Text.Json.JsonValueKind.True
                                   || (relevantElement.ValueKind == System.Text.Json.JsonValueKind.String
                                       && relevantElement.GetString() is "true" or "是" or "相关"));
                var category = item.TryGetProperty("category", out var categoryElement)
                    ? categoryElement.ToString()
                    : "";

                map[id] = (relevant, category);
            }

            return map.Count == 0 ? null : map;
        }
        catch
        {
            return null;
        }
    }
}
