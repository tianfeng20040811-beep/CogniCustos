using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R21: a result cut into the points that are looked up, by the program (no model). The text is taken without
/// highlight marks. Lists: one point per item; else paragraphs; a single paragraph: sentences. Lines under 8 characters do
/// not count. 考考我: only what follows "答案：" / "Answers:" (plain text when there is none). Mind map: level 2, then level 3;
/// a node that is one short term is not a point (design 43, R13).
/// </summary>
public static class ReaderItems
{
    public const int MinChars = 8;

    /// <summary>Design 43, R13: at most this many short nodes of a map are looked for on the page.</summary>
    public const int MaxShortNodes = 12;

    private static readonly Regex ListLine = new(@"^\s*(?:[-*•·]|\d{1,2}[.)、．]|[（(]\d{1,2}[)）])\s+", RegexOptions.CultureInvariant);
    private static readonly Regex Sentence = new(@"(?<=[。！？!?；;]|\.(?=\s))\s*", RegexOptions.CultureInvariant);
    private static readonly Regex Answers = new(@"(?:^|\n)\s*(?:#+\s*)?(?:答案|参考答案|Answers?)\s*[:：]?\s*(?:\n|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AnswersInline = new(@"(?:答案|参考答案|Answers?)\s*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Walk of 12-29: "Hey there! Great catch on that line. Here's the breakdown:" was the first point of an explanation, and the page was
    /// searched for it; "Let me know if you want to dig in" was the last. What only greets, leads in or takes leave says nothing about the page.
    /// </summary>
    private static readonly Regex Greeting = new(@"^(?:\W*(?:(?:hey|hi|hello|hai|helo)\b[^.!?,\n]{0,24}[.!,]|(?:great|good|nice|excellent)\s+(?:catch|question|pick|choice|eye|find|spot|point)\b[^.!?\n]{0,60}[.!]|(?:嗨|嘿|哈喽|你好|同学(?:你)?好)[^。！!，,\n]{0,12}[。！!，,]|(?:好问题|问得好|选得好)[^。！!\n]{0,20}[。！!])\s*)+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Leave = new(@"^\W*(?:let me know\b|feel free\b|hope (?:this|that|it) helps\b|if you(?:'d| would)? (?:like|want|need|have)\b[^.!?\n]*\b(?:let me know|just ask|ask me|i can|i could)\b|good luck\b|希望(?:这|对你)|(?:如果)?(?:你)?还?有(?:什么|哪里)?(?:不懂|不明白|问题|疑问)[^。\n]*(?:问我|告诉我|说一声)|需要的话[^。\n]*(?:问我|告诉我|说一声)|beritahu saya\b|semoga\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The point without a greeting before it; null when nothing about the page is left.</summary>
    private static string? Said(string point)
    {
        var s = Greeting.Replace(point, string.Empty).Trim();
        return !Long(s) || Leave.IsMatch(s) || (s.Length <= 120 && s.TrimEnd('*', '_', ' ') is [.., ':' or '：']) ? null : s;
    }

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
        var listed = lines.Where(l => ListLine.IsMatch(l)).Select(l => Said(ListLine.Replace(l, "").Trim())).OfType<string>().ToList();
        if (listed.Count >= 2) return listed;

        var paragraphs = Regex.Split(body, @"\n\s*\n").Select(p => string.Join(' ', p.Split('\n').Select(l => l.Trim())).Trim()).Select(Said).OfType<string>().ToList();
        if (paragraphs.Count >= 2) return paragraphs;

        var one = paragraphs.FirstOrDefault() ?? string.Join(' ', lines);
        return Sentence.Split(one).Select(s => Said(s.Trim())).OfType<string>().ToList();
    }

    private static bool Long(string s) => s.Trim().Length >= MinChars;

    private static readonly Regex Bracketed = new(@"^(?<zh>[^（(]*[\u4e00-\u9fff][^（(]*)[（(][^（()）]*[A-Za-z][^（()）]*[)）]$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 43, R13: a node that is one term, under 8 characters; in "主键（primary key）" the English in brackets does not count.
    /// It is a name: the page does not support or contradict it, it only has it or not. So it is looked for, never asked about.
    /// </summary>
    public static bool IsTerm(string node)
    {
        var s = node.Trim();
        return !Long(s) || (Bracketed.Match(s) is { Success: true } m && !Long(m.Groups["zh"].Value));
    }

    /// <summary>Design 43, R13: the short nodes, the second level first, then the third. One character alone says too little to look for.</summary>
    public static IReadOnlyList<MindMapNode> ShortNodes(MindMapNode root) =>
        root.Children.Concat(root.Children.SelectMany(c => c.Children))
            .Where(n => IsTerm(n.Text) && n.Text.Trim().Length > 1)
            .Take(MaxShortNodes)
            .ToList();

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
        return second.Concat(third).Where(t => !IsTerm(t)).ToList();
    }
}
