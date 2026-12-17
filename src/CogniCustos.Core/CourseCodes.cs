using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// A course code in what the student wrote or a picture showed: "CAT304W", "CAT 304", "abc221" (design 23, R13; one
/// place for every reader). No <c>\b</c>: in .NET a Chinese character is a word character, so "ABC221的" has no
/// boundary after the digits. Capitals may have one space before the digits; lower case must run on into them.
/// </summary>
public static class CourseCodes
{
    public static readonly Regex Pattern = new(
        @"(?<![A-Za-z0-9])(?:[A-Z]{2,5}\s?\d{3,4}[A-Z]?|[A-Za-z]{2,5}\d{3,4}[A-Za-z]?)(?![A-Za-z0-9])",
        RegexOptions.CultureInvariant);

    /// <summary>The first code in the text, without its space and in capitals ("CAT 304" → "CAT304"); null when none.</summary>
    public static string? First(string? text) =>
        Pattern.Match(text ?? string.Empty) is { Success: true } m ? Regex.Replace(m.Value, @"\s+", "").ToUpperInvariant() : null;

    /// <summary>
    /// Design 31, R14: every code in the text, each without its space and in capitals, in the order they come and once each
    /// ("ABC 123" and "abc123" both give "ABC123"; "abc 123" gives none).
    /// </summary>
    public static IReadOnlyList<string> All(string? text) =>
        Pattern.Matches(text ?? string.Empty).Select(m => Regex.Replace(m.Value, @"\s+", "").ToUpperInvariant())
            .Distinct(StringComparer.Ordinal).ToList();
}
