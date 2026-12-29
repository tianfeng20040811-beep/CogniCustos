using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>A small model sometimes says the same words over and over until its space is used up (12-29: "cuba cuba cuba cuba"). Such a text is no answer from there on.</summary>
public static class TextLoop
{
    // the same word five times running, or the same few words, or a Chinese phrase, four times running
    private static readonly Regex Again = new(@"\b([\p{L}]{2,})(?:[\s,]+\1\b){4,}|(\b\p{L}[^\n.!?。！？]{5,60}?)(?:\s*\2){3,}|([\u4e00-\u9fff]{2,12}?)\3{4,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(400));

    public static bool In(string? text) => At(text) >= 0;

    /// <summary>The text up to the last whole sentence before it begins to repeat itself; as it is when it never does, and empty when nothing whole stands before.</summary>
    public static string Cut(string text)
    {
        if (At(text) is not (>= 0 and var at)) return text;
        var before = text[..at];
        var end = before.LastIndexOfAny(['.', '!', '?', '。', '！', '？', '\n']);
        return end < 12 ? string.Empty : before[..(end + 1)].TrimEnd();
    }

    private static int At(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length < 24) return -1;
        try
        {
            return Again.Match(text) is { Success: true } m ? m.Index : -1;
        }
        catch (RegexMatchTimeoutException)
        {
            return -1;
        }
    }
}
