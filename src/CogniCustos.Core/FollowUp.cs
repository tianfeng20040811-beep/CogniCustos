using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>What a sentence may follow on from (design 50, A).</summary>
public enum FollowKind { Guide, Picture }

/// <summary>
/// Design 50, A: one yes/no question, asked only where the answer matters: just after an answer from the user guide, or after a picture. The
/// intent table was not widened for it (12-16: with one more field, one size of model or another read calendar sentences worse).
/// </summary>
public static class FollowUp
{
    /// <summary>A3: how much of the text read in the picture goes with the question.</summary>
    public const int MaxText = 400;

    /// <summary>A6: no answer in this time is a no.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(8);

    /// <summary>A6: one word from two.</summary>
    public static readonly ConstrainedOutput Output = new(
        "root ::= \"{\\\"answer\\\": \\\"\" (\"yes\" | \"no\") \"\\\"}\"",
        """{"type":"object","properties":{"answer":{"type":"string","enum":["yes","no"]}},"required":["answer"]}""", 14);

    public static string System(FollowKind kind) =>
        PromptCatalog.Segment(kind == FollowKind.Guide ? PromptKeys.FollowGuide : PromptKeys.FollowPicture, "instruction").Replace("\r", string.Empty);

    /// <summary>The line in the shape of the examples: what came before, then the student's sentence.</summary>
    public static string User(FollowKind kind, string before, string sentence)
    {
        var text = Spaces.Replace(before ?? string.Empty, " ").Trim();
        if (kind == FollowKind.Picture) text = SensitiveContentChecker.ClipSafely(text, MaxText);
        return (kind == FollowKind.Guide ? $"刚讲过：《{text}》" : "图里的字：" + text) + "｜学生：" + Spaces.Replace(sentence ?? string.Empty, " ").Trim();
    }

    public static bool IsYes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            using var json = JsonDocument.Parse(raw.Trim());
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("answer", out var value)
                   && value.ValueKind == JsonValueKind.String && value.GetString() == "yes";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// A5: "什么是死锁", "死锁是什么意思", "explain normal forms", "what is a primary key" ask what a word means. When the word is not in
    /// the text that came before, the sentence does not follow on from it, and no model is asked.
    /// </summary>
    public static bool AsksOtherWord(string sentence, string text)
    {
        var said = (sentence ?? string.Empty).Trim().TrimEnd('?', '？', '.', '。', '!', '！', ' ', '呢', '啊', '呀');
        var found = WhatIs.Match(said);
        if (!found.Success) return false;
        var word = Article.Replace(found.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value.Trim(), string.Empty).Trim();
        // "这是什么意思", "what is it": it points back, so it is no other word
        return word.Length > 0 && !PointsBack.IsMatch(word) && !(text ?? string.Empty).Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant);

    private static readonly Regex WhatIs = new(
        @"^(?:请问\s*)?(?:什么是|什么叫|解释一下|解释)\s*(.{1,40})$|^(?:请问\s*)?(.{1,40}?)(?:是什么意思|是什么|是啥意思|是啥)$"
        + @"|^(?:please\s+)?explain\s+(.{1,60})$|^what(?:\s+is|\s+are|['’]s)\s+(.{1,60})$|^what\s+does\s+(.{1,60}?)\s+mean$", Plain);

    private static readonly Regex Article = new(@"^(?:an?|the)\s+", Plain);

    private static readonly Regex PointsBack = new(
        // "下一步是什么", "解释清楚一点", "what's the difference": asked about what was just said, no word of its own
        @"^(?:下一步|步骤|流程|顺序|区别|不同|原因|限制|条件|要求|方法|办法|选项|好处|坏处|steps?|next steps?|differences?|reasons?|limits?|options?|point)$|^(?:一下|清楚|详细|具体|明白|简单|仔细|more|again|further)"
        + @"|^(?:这|那|它|上面|里面|第[一二三四五六七八九十\d]+(?:个|步|条|项|行|句|点|段|页|张|种))|\b(?:it|this|that|these|those|they|them|its|their|first|second|third|last|next)\b|(?:\bon|\bin|\bat|\bof)\s+(?:it|this|that)\b", Plain);
}
