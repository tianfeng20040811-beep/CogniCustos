using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The lines a document prints on page after page: the course's name, the lecturer, the page number. They are no part of what a page
/// says, and a look-up for a supporting sentence that is shown them can pick one (real lectures, 12-24: one line in eight).
/// </summary>
public static partial class PageFurniture
{
    /// <summary>Pages looked at on each side of the page.</summary>
    public const int Around = 8;

    /// <summary>The page's text without the lines that also stand on at least three of its neighbours, and on a third of them.</summary>
    public static string Without(int page, int pageCount, Func<int, string> textOf)
    {
        var text = textOf(page);
        if (string.IsNullOrWhiteSpace(text)) return text;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var looked = 0;
        for (var p = Math.Max(1, page - Around); p <= Math.Min(pageCount, page + Around); p++)
        {
            if (p == page) continue;
            var other = textOf(p);
            if (string.IsNullOrWhiteSpace(other)) continue;
            looked++;
            foreach (var line in other.Split('\n').Select(Shape).Where(l => l.Length > 0).Distinct(StringComparer.Ordinal)) seen[line] = seen.GetValueOrDefault(line) + 1;
        }

        var least = Math.Max(3, (looked + 2) / 3);
        var lines = text.Split('\n');
        var kept = lines.Where(l => seen.GetValueOrDefault(Shape(l)) < least).ToList();
        return kept.Count == lines.Length ? text : string.Join('\n', kept);
    }

    /// <summary>Two lines are the same line when only their numbers, spaces and end marks differ.</summary>
    private static string Shape(string line) => Rest().Replace(Digits().Replace(line, "#"), string.Empty).ToLowerInvariant();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"[\s.。,，|·•-]+")]
    private static partial Regex Rest();
}
