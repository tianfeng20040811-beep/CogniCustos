using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 33, R55 and R56 (N2): the steps of an answer approach read from the model's text, and the map they are
/// drawn from. Pure code, tested by the interface tests.
/// </summary>
public static class AnswerFlow
{
    public const int MinSteps = 3;
    public const int MaxSteps = 6;

    /// <summary>R55 and ruling 2: 80 width units, 40 Chinese characters or 80 English ones.</summary>
    public const int MaxUnits = 80;

    // a list line ("1." "1)" "1、" "-" "*" "•") or "步骤 1：" / "第 1 步：" / "Step 1:"
    private static readonly Regex StepLine = new(
        @"^\s*(?:\d{1,2}\s*[.)、:：]|[-*+•·]|(?:步骤|Step)\s*\d{1,2}\s*[.)、:：]?|第\s*\d{1,2}\s*步\s*[.)、:：]?)\s*(?<text>.+?)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // the format example of lecture.answer-flow (4.3): copied lines are dropped
    private static readonly string[] ExampleSteps =
    [
        "烧一壶水", "往杯里放茶叶", "倒水，等三分钟",
        "Boil a kettle of water", "Put tea leaves in the cup", "Pour the water and wait three minutes",
    ];

    /// <summary>3 to 6 steps (more keeps the first six), or null when fewer than three lines read as steps.</summary>
    public static IReadOnlyList<string>? Parse(string? text)
    {
        var steps = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int? top = null; // 7.3 (12-10): lines indented under a step are its details, not steps of their own
        foreach (var raw in (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Replace("**", string.Empty).Trim();
            var m = StepLine.Match(line);
            if (!m.Success) continue;
            var indent = raw.Length - raw.TrimStart().Length;
            if (indent > (top ??= indent)) continue;
            var step = m.Groups["text"].Value.Trim().Trim('`', '_').Trim();
            if (step.Length == 0) continue;
            var bare = step.TrimEnd('。', '.', '；', ';');
            if (ExampleSteps.Any(e => string.Equals(e, bare, StringComparison.OrdinalIgnoreCase))) continue;
            if (!seen.Add(bare)) continue;
            steps.Add(Cut(step));
            if (steps.Count == MaxSteps) break;
        }

        return steps.Count >= MinSteps ? steps : null;
    }

    private static string Cut(string step)
    {
        if (ReaderActionLimits.NameUnits(step) <= MaxUnits) return step;
        var cut = new StringBuilder();
        var units = 0;
        foreach (var c in step)
        {
            var w = c >= '⺀' ? 2 : 1;
            if (units + w > MaxUnits - 1) break;
            cut.Append(c);
            units += w;
        }

        return cut.ToString().TrimEnd() + "…";
    }

    /// <summary>R56: the root is Q1 (added by the program), each step a second-level node.</summary>
    public static MindMapParse ToMap(IReadOnlyList<string> steps, string rootText) =>
        new(new MindMapNode(rootText, steps.Select(s => new MindMapNode(s, [])).ToList()), steps.Count + 1, RootAdded: true, Trimmed: false);

    /// <summary>R56: copy and export write the steps as a numbered list.</summary>
    public static string ToList(MindMapParse map) =>
        string.Join("\n", map.Root.Children.Select((step, i) => $"{i + 1}. {step.Text}"));
}
