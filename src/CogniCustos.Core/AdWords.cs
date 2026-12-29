using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 48, 4-6 c: why a word was not added.</summary>
public enum AdWordAdd { Added, Full, Same, Bad }

/// <summary>
/// Design 48, 4-6 c: the student's own words for advertising. They are looked for in a mail's subject and its sender's name, never
/// in its text; the mail then goes under 广告 in the read's list and makes no card. The list is only in the settings file.
/// </summary>
public static class AdWords
{
    public const int Max = 30;
    public const int Shortest = 2;
    public const int Longest = 20;

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    /// <summary>The word as it is kept, or null: 2 to 20 characters with a letter or a digit among them.</summary>
    public static string? Normalize(string? raw)
    {
        var word = Spaces.Replace((raw ?? string.Empty).Trim(), " ");
        return word.Length is >= Shortest and <= Longest && word.Any(char.IsLetterOrDigit) ? word : null;
    }

    public static (AdWordAdd Result, List<string> List) Add(IReadOnlyList<string>? list, string? raw)
    {
        var current = (list ?? []).ToList();
        if (Normalize(raw) is not { } word) return (AdWordAdd.Bad, current);
        if (current.Any(w => string.Equals(w, word, StringComparison.OrdinalIgnoreCase))) return (AdWordAdd.Same, current);
        if (current.Count >= Max) return (AdWordAdd.Full, current);
        current.Add(word);
        return (AdWordAdd.Added, current);
    }

    /// <summary>The first of the words in the subject or the sender's name; null when none is. "sale" is not found in "wholesale".</summary>
    public static string? Match(IReadOnlyList<string>? list, string? subject, string? senderName)
    {
        foreach (var word in list ?? [])
        {
            var whole = (Spelled(word[0]) ? @"(?<![\p{L}\p{N}-[\p{IsCJKUnifiedIdeographs}]])" : "") + Regex.Escape(word).Replace(@"\ ", @"\s+")
                        + (Spelled(word[^1]) ? @"(?![\p{L}\p{N}-[\p{IsCJKUnifiedIdeographs}]])" : "");
            if (Regex.IsMatch(subject ?? string.Empty, whole, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                || Regex.IsMatch(senderName ?? string.Empty, whole, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return word;
        }

        return null;
    }

    /// <summary>A script that puts spaces between its words, so the word must stand alone; a Chinese word is found anywhere.</summary>
    private static bool Spelled(char c) => char.IsLetterOrDigit(c) && c is not (>= '\u2E80' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF');
}
