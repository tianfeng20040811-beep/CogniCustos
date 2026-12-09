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
}
