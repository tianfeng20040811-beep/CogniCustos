using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R21: a result cut into the points that are looked up, by the program (no model). The text is taken without
/// highlight marks. Lists: one point per item; else paragraphs; a single paragraph: sentences. Lines under 8 characters do
/// not count. 考考我: only what follows "答案：" / "Answers:" (plain text when there is none). Mind map: level 2, then level 3.
/// </summary>
public static class ReaderItems
{
    public const int MinChars = 8;

    private static readonly Regex ListLine = new(@"^\s*(?:[-*•·]|\d{1,2}[.)、．]|[（(]\d{1,2}[)）])\s+", RegexOptions.CultureInvariant);
    private static readonly Regex Sentence = new(@"(?<=[。！？!?；;]|\.(?=\s))\s*", RegexOptions.CultureInvariant);
    private static readonly Regex Answers = new(@"(?:^|\n)\s*(?:#+\s*)?(?:答案|参考答案|Answers?)\s*[:：]?\s*(?:\n|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AnswersInline = new(@"(?:答案|参考答案|Answers?)\s*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The text without ==highlight== marks (the words stay).</summary>
    public static string Unmarked(string? text) => ReaderHighlights.Strip(text); // design 27, R71: code-aware

    /// <summary>All points in order (the caller looks up the first six).</summary>
    public static IReadOnlyList<string> Split(string? text, string actionId, string form)
    {
        var body = Unmarked(text).Replace("\r", "").Trim();
        if (body.Length == 0) return [];
        if (form == ReaderActionForms.Map) return MapPoints(body);
        if (actionId == ReaderActionIds.Quiz)
        {
            var m = Answers.Match(body);
            if (!m.Success) m = AnswersInline.Match(body);
            if (m.Success && m.Index + m.Length < body.Length) body = body[(m.Index + m.Length)..].Trim();
        }

        var lines = body.Split('\n').Select(l => l.Trim()).ToList();
        var listed = lines.Where(l => ListLine.IsMatch(l)).Select(l => ListLine.Replace(l, "").Trim()).Where(Long).ToList();
        if (listed.Count >= 2) return listed;

        var paragraphs = Regex.Split(body, @"\n\s*\n").Select(p => string.Join(' ', p.Split('\n').Select(l => l.Trim())).Trim()).Where(Long).ToList();
        if (paragraphs.Count >= 2) return paragraphs;

        var one = paragraphs.FirstOrDefault() ?? string.Join(' ', lines);
        return Sentence.Split(one).Select(s => s.Trim()).Where(Long).ToList();
    }

    private static bool Long(string s) => s.Trim().Length >= MinChars;

    /// <summary>R21: an indented dash list; the second level first, then the third.</summary>
    private static IReadOnlyList<string> MapPoints(string body)
    {
        var rows = body.Split('\n')
            .Where(l => l.Trim().Length > 0)
            .Select(l => (Indent: l.Length - l.TrimStart().Length, Text: ListLine.Replace(l, "").Trim()))
            .ToList();
        if (rows.Count == 0) return [];
        var levels = rows.Select(r => r.Indent).Distinct().OrderBy(i => i).ToList();
        var second = levels.Count > 1 ? rows.Where(r => r.Indent == levels[1]).Select(r => r.Text) : [];
        var third = levels.Count > 2 ? rows.Where(r => r.Indent == levels[2]).Select(r => r.Text) : [];
        return second.Concat(third).Where(Long).ToList();
    }
}
