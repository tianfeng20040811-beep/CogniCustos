using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The courses the student wants read (their own request at the second check on the real portal, 12-29): typed as codes or
/// ticked; none given means every course. A code counts by its letters and its number alone, so "CPT316", "cpt 316" and
/// "CPT316-261-000" are one course; words without a code are looked for in the course's own name.
/// </summary>
public static partial class PortalCourses
{
    [GeneratedRegex(@"\b[A-Za-z]{2,5}\s?\d{2,4}[A-Za-z]?\b(?:-\d+)*", RegexOptions.CultureInvariant)]
    private static partial Regex CodeWord();

    [GeneratedRegex(@"^[A-Z]{2,5}\d{2,4}", RegexOptions.CultureInvariant)]
    private static partial Regex CodeHead();

    /// <summary>What was typed, course by course: commas, semicolons and line ends part them, and so does the space between two codes.</summary>
    public static IReadOnlyList<string> Split(string? typed)
    {
        var list = new List<string>();
        foreach (var part in (typed ?? string.Empty).Split([',', '，', ';', '；', '、', '\n', '\r'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var codes = CodeWord().Matches(part).Select(m => Short(m.Value)).ToList();
            if (codes.Count > 0 && CodeWord().Replace(part, string.Empty).Trim().Length == 0) list.AddRange(codes);
            else list.Add(part);
        }

        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>"CPT316-261-000" and "cpt 316" → "CPT316": the section numbers behind a code go. Words without a code stay as they are.</summary>
    public static string Short(string course)
    {
        var plain = Regex.Replace(course.ToUpperInvariant(), @"\s", string.Empty);
        if (!CodeHead().IsMatch(plain)) return course.Trim();
        var dash = plain.IndexOf('-');
        return dash > 0 ? plain[..dash] : plain;
    }

    /// <summary>The letters and the number of a code at the start of <paramref name="text"/>, or null.</summary>
    private static string? Head(string? text) =>
        CodeHead().Match(Regex.Replace((text ?? string.Empty).ToUpperInvariant(), @"\s", string.Empty)) is { Success: true } m ? m.Value : null;

    /// <summary>Two ways to write one course.</summary>
    public static bool Same(string? a, string? b) =>
        Head(a) is { } one && Head(b) is { } other ? one == other
            : !string.IsNullOrWhiteSpace(a) && string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The course is one of the wanted ones; with none given every course is.</summary>
    public static bool Wants(IReadOnlyCollection<string>? only, string? code, string? name) =>
        only is null || only.Count == 0 || only.Any(w => Is(w, code, name));

    private static bool Is(string wanted, string? code, string? name) =>
        Head(wanted) is { } head
            ? head == Head(code) || head == Head(name)
            : name?.Contains(wanted.Trim(), StringComparison.OrdinalIgnoreCase) == true
              || string.Equals(code?.Trim(), wanted.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>The wanted ones that no course seen answers to.</summary>
    public static IReadOnlyList<string> NotFound(IReadOnlyCollection<string> only, IEnumerable<KeyValuePair<string, string>> seen)
    {
        var courses = seen.ToList();
        return only.Where(w => !courses.Any(c => Is(w, c.Key, c.Value))).ToList();
    }
}
