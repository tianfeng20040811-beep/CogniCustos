using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

public sealed record MindMapNode(string Text, IReadOnlyList<MindMapNode> Children);

/// <param name="RootAdded">The model wrote several top-level nodes, so the program put a root above them.</param>
/// <param name="Trimmed">Nodes beyond the cap were dropped.</param>
public sealed record MindMapParse(MindMapNode Root, int NodeCount, bool RootAdded, bool Trimmed);

/// <summary>
/// Design 14, 6.4: a model's indented list read into a tree of at most three levels and thirty nodes. Pure code, no
/// window: the demo source, the tests, copy and export all use the same reading.
/// </summary>
public static class MindMapOutline
{
    public const int MaxLevels = 3;
    public const int MaxNodes = 30;
    public const int MaxNodeChars = 60;
    public const int MinNodes = 3;
    public const int KeyPointMaxChars = 80;

    private static readonly Regex ListLine = new(@"^(?<indent>[ \t]*)(?:[-*+•·]|\d{1,2}[.)、])\s+(?<text>.+?)\s*$", RegexOptions.Compiled);
    private static readonly Regex HeadingLine = new(@"^\s{0,3}(?<hashes>#{1,6})\s+(?<text>.+?)\s*#*\s*$", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    private sealed class Draft(string text, int level)
    {
        public string Text { get; } = text;
        public int Level { get; } = level;
        public List<Draft> Children { get; } = [];
    }

    /// <summary>Null when the text is not an outline.</summary>
    public static MindMapParse? Parse(string? text, string fallbackRoot)
    {
        var top = new List<Draft>();
        var stack = new Stack<Draft>();
        var inFence = false;
        foreach (var raw in (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Trim().StartsWith("```", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            int level;
            string body;
            var heading = HeadingLine.Match(raw);
            var item = ListLine.Match(raw);
            if (item.Success)
            {
                level = item.Groups["indent"].Value.Sum(c => c == '\t' ? 4 : 1);
                body = item.Groups["text"].Value;
            }
            else if (heading.Success)
            {
                level = heading.Groups["hashes"].Value.Length - 7;
                body = heading.Groups["text"].Value;
            }
            else continue;

            var clean = Clean(body);
            if (clean.Length == 0) continue;
            var node = new Draft(clean, level);
            while (stack.Count > 0 && stack.Peek().Level >= level) stack.Pop();
            if (stack.Count == 0) top.Add(node);
            else stack.Peek().Children.Add(node);
            stack.Push(node);
        }

        if (top.Count == 0) return null;
        var rootAdded = top.Count > 1;
        var root = rootAdded ? new Draft(Clean(fallbackRoot), int.MinValue) : top[0];
        if (rootAdded) root.Children.AddRange(top);

        // repeats go, their children move up; deeper levels flatten into level 3; repeats again; the cap of thirty
        var children = Dedupe(root.Children, [root.Text]);
        children = children.Select(c => Flatten(c, 2)).ToList();
        children = Dedupe(children, [root.Text]);
        var count = 1;
        var trimmed = false;
        var kept = Cap(children, ref count, ref trimmed);
        if (count < MinNodes) return null;
        return new MindMapParse(new MindMapNode(root.Text, kept), count, rootAdded, trimmed);
    }

    private static string Clean(string text)
    {
        var t = (text ?? string.Empty).Trim();
        foreach (var mark in new[] { "**", "__", "`" })
        {
            if (t.StartsWith(mark, StringComparison.Ordinal)) t = t[mark.Length..];
            if (t.EndsWith(mark, StringComparison.Ordinal)) t = t[..^mark.Length];
        }

        t = Spaces.Replace(t, " ").Trim();
        return t.Length > MaxNodeChars ? t[..MaxNodeChars] + "…" : t;
    }

    private static string Key(string text) => text.Trim().ToLowerInvariant();

    /// <summary>A node equal to one of its ancestors or to an earlier sibling goes; its children take its place (and are checked too).</summary>
    private static List<MindMapNode> Dedupe(IEnumerable<object> nodes, List<string> ancestors)
    {
        var result = new List<MindMapNode>();
        var seen = new HashSet<string>();
        var queue = new List<object>(nodes);
        for (var i = 0; i < queue.Count; i++)
        {
            var (text, kids) = queue[i] switch
            {
                Draft d => (d.Text, d.Children.Cast<object>().ToList()),
                MindMapNode n => (n.Text, n.Children.Cast<object>().ToList()),
                _ => (string.Empty, new List<object>()),
            };
            var key = Key(text);
            if (ancestors.Any(a => Key(a) == key) || seen.Contains(key))
            {
                queue.InsertRange(i + 1, kids);
                continue;
            }

            seen.Add(key);
            var below = Dedupe(kids, [.. ancestors, text]);
            result.Add(new MindMapNode(text, below));
        }

        return result;
    }

    /// <summary>Level 3 holds no children: whatever was below follows it as level-3 nodes, in reading order.</summary>
    private static MindMapNode Flatten(MindMapNode node, int level)
    {
        if (level < MaxLevels - 1) return node with { Children = node.Children.Select(c => Flatten(c, level + 1)).ToList() };
        // a level-2 node: each child and everything under it become level-3 siblings
        return node with { Children = node.Children.SelectMany(Walk).Select(text => new MindMapNode(text, [])).ToList() };

        static IEnumerable<string> Walk(MindMapNode n)
        {
            yield return n.Text;
            foreach (var c in n.Children)
                foreach (var t in Walk(c)) yield return t;
        }
    }

    /// <summary>Reading order, the root counted first: from the thirtieth node on, everything goes.</summary>
    private static List<MindMapNode> Cap(IReadOnlyList<MindMapNode> nodes, ref int count, ref bool trimmed)
    {
        var kept = new List<MindMapNode>();
        foreach (var node in nodes)
        {
            if (count >= MaxNodes)
            {
                trimmed = true;
                break;
            }

            count++;
            kept.Add(new MindMapNode(node.Text, Cap(node.Children, ref count, ref trimmed)));
        }

        return kept;
    }

    /// <summary>"- root", "  - child", "    - leaf": two spaces a level, lines joined with "\n".</summary>
    public static string ToMarkdown(MindMapNode root)
    {
        var lines = new List<string>();
        void Add(MindMapNode n, int depth)
        {
            lines.Add(new string(' ', depth * 2) + "- " + n.Text);
            foreach (var c in n.Children) Add(c, depth + 1);
        }

        Add(root, 0);
        return string.Join("\n", lines);
    }

    /// <summary>The one line the review sheet shows for a kept map.</summary>
    public static string KeyPoint(MindMapParse map)
    {
        var second = string.Join(" · ", map.Root.Children.Select(c => c.Text));
        var line = map.RootAdded ? second : second.Length > 0 ? map.Root.Text + (map.Root.Text.Any(ch => ch is >= '\u4e00' and <= '\u9fff') ? "：" : ": ") + second : map.Root.Text;
        return line.Length > KeyPointMaxChars ? line[..KeyPointMaxChars] + "…" : line;
    }

    /// <summary>The export file: a heading, the outline, the label line.</summary>
    public static string BuildExport(MindMapNode root, string documentTitle, int page, DateTime day)
    {
        var nl = Environment.NewLine;
        return new StringBuilder()
            .Append("# ").Append(string.Format(Localizer.Get("Reader.Map.Export.Heading"), documentTitle, page)).Append(nl).Append(nl)
            .Append(ToMarkdown(root).Replace("\n", nl)).Append(nl).Append(nl)
            .Append("> ").Append(string.Format(Localizer.Get("Reader.Map.Export.Label"), documentTitle, page, day.ToString("yyyy-MM-dd"))).Append(nl)
            .ToString();
    }
}
