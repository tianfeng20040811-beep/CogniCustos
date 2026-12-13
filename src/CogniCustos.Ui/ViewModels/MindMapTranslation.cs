using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-10 ruling on design 27 P2-b: a map that stayed in the wrong language after the retry can be translated node by
/// node, the way A1 translates an answer. The node labels go to the translator as a numbered list; the answer is put
/// back line by line, so the tree keeps its shape. "zh": each node becomes 中文（English）, the English kept in brackets;
/// "both": the Chinese is added after each English node, English（中文）. Nodes already in Chinese stay as they are.
/// Pure code, no window.
/// </summary>
public static partial class MindMapTranslation
{
    public const string Chinese = "zh";
    public const string Both = "both";

    public sealed record Node(int Line, string Lead, string Label);

    /// <summary>The outline's node lines (list items and headings outside code fences), as the map reads them.</summary>
    public static IReadOnlyList<Node> Nodes(string? text)
    {
        var nodes = new List<Node>();
        var lines = Lines(text);
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence) continue;
            var m = ListLine().Match(lines[i]);
            if (!m.Success) m = HeadingLine().Match(lines[i]);
            if (m.Success && m.Groups["text"].Value.Trim().Length > 0) nodes.Add(new Node(i, m.Groups["lead"].Value, m.Groups["text"].Value.Trim()));
        }

        return nodes;
    }

    /// <summary>What goes to the translator: "1. label" per node, nothing else.</summary>
    public static string Numbered(IReadOnlyList<Node> nodes) =>
        string.Join("\n", nodes.Select((n, i) => $"{i + 1}. {ReaderHighlights.Strip(n.Label)}"));

    /// <summary>The translator's numbered lines; a number seen twice keeps its first line.</summary>
    public static IReadOnlyDictionary<int, string> ReadBack(string? reply)
    {
        var back = new Dictionary<int, string>();
        foreach (var line in Lines(reply))
        {
            var m = NumberedLine().Match(line);
            if (m.Success && int.TryParse(m.Groups["n"].Value, out var n) && !back.ContainsKey(n)) back[n] = m.Groups["text"].Value.Trim();
        }

        return back;
    }

    /// <summary>The outline with its nodes translated, or null when no node came back in Chinese.</summary>
    public static string? Rebuild(string text, string mode, string reply)
    {
        var lines = Lines(text);
        var nodes = Nodes(text);
        var back = ReadBack(reply);
        var changed = 0;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (HasChinese(node.Label) || !back.TryGetValue(i + 1, out var said) || !HasChinese(said)) continue;
            var label = ReaderHighlights.Strip(node.Label);
            lines[node.Line] = node.Lead + (mode == Both ? $"{label}（{said}）" : $"{said}（{label}）");
            changed++;
        }

        return changed == 0 ? null : string.Join("\n", lines);
    }

    /// <summary>The check after translating: at least four in five nodes carry Chinese.</summary>
    public static bool InChinese(string? text)
    {
        var nodes = Nodes(text);
        return nodes.Count > 0 && nodes.Count(n => HasChinese(n.Label)) * 5 >= nodes.Count * 4;
    }

    public static bool HasChinese(string? text) => (text ?? string.Empty).Any(c => c is >= '一' and <= '鿿');

    private static string[] Lines(string? text) => (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

    [GeneratedRegex(@"^(?<lead>[ \t]*(?:[-*+•·]|\d{1,2}[.)、])\s+)(?<text>.+?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ListLine();

    [GeneratedRegex(@"^(?<lead>\s{0,3}#{1,6}\s+)(?<text>.+?)\s*#*\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^\s*(?<n>\d{1,3})\s*[.)、:：]\s*(?<text>.+?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedLine();
}
