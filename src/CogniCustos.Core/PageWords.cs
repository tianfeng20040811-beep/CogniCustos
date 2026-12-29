using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Where a passage stands, in words: 「第 3 页」, or for the transcript of a recording (design 47, 3-7 R6) 「第 12 分钟」. A transcript is
/// written by the speech model and nobody has checked it, so that is said wherever it is quoted.
/// </summary>
public static class PageWords
{
    /// <summary>The kind of a material that is a recording's text; each of its pages is one minute.</summary>
    public const string Recording = "recording";

    /// <summary>After the source's name, for a model: with a space in front, empty without a page.</summary>
    public static string ForModel(KnowledgeHit hit) => hit.Page is not { } page ? string.Empty
        : hit.Kind == Recording
            ? PromptLanguage.L($" 第 {page} 分钟（录音转写，没核对过，可能有听错的字）", $" minute {page} (transcript of a recording, not checked, may contain misheard words)", $" minit ke-{page} (transkrip rakaman, belum disemak, mungkin ada perkataan yang tersalah dengar)")
            : PromptLanguage.L($" 第 {page} 页", $" p.{page}", $" hlm. {page}");

    /// <summary>The line of sources under an answer: the name and its pages or minutes.</summary>
    public static string InAnswer(string name, string? kind, IReadOnlyList<int> pages) => pages.Count == 0 ? name
        : kind == Recording
            ? PromptLanguage.A($"{name} 第 {string.Join("、", pages)} 分钟（录音转写，未核对）", $"{name} min {string.Join(", ", pages)} (transcript, not checked)", $"{name} minit ke-{string.Join(", ", pages)} (transkrip, belum disemak)")
            : PromptLanguage.A($"{name} 第 {string.Join("、", pages)} 页", $"{name} p. {string.Join(", ", pages)}", $"{name} hlm. {string.Join(", ", pages)}");
}
