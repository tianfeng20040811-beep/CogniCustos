using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// "Move Quiz 1 to 2pm" (whole check, 12-24): the 1 is the number of the quiz and no hour. It was moved to 13:00–14:00, and what the student says themselves is
/// written at once. "Put Test 2 to Monday 9am" lost its number the same way. Such a number is hidden from everything that reads an hour, and put back in what is left.
/// </summary>
internal static class NameNumber
{
    private const char First = '\uE010';

    private const string Kinds = "quiz|test|exam|midterm|lab|assignment|homework|hw|project|lecture|tutorial|report|chapter|week|part|unit|module|topic|practical|presentation|essay|session|group|team|section|workshop|seminar|phase|milestone|sprint|kuiz|ujian|makmal|tugasan",
        Hour = @"\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\b|o['’]?clock|noon|(?![\w/.:]|\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)))";

    // the number, "to", and what it goes to; "lab 3 to 5pm to Friday" says how long the lab is
    private static readonly Regex InName = new(@"\b(?:" + Kinds + @")\s+(?:no\.?\s*|#\s*)?(?<n>\d{1,2})(?=\s+(?:to|until|till)\s+(?<h>" + Hour + @"(?!\s+to\b))?)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A word of a change in front, so that "lab 3 to 5pm on Friday" stays a lab of two hours.</summary>
    private static readonly Regex Moves = new(
        @"\b(?:mov(?:e|ed|ing)|chang(?:e|ed|ing)|shift(?:ed|ing)?|re-?schedul\w+|push(?:ed|ing)?|postpon\w+|bring|brought|switch(?:ed|ing)?|delay(?:ed|ing)?|swap(?:ped)?|set)\b[^.?!;,\n]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        LongEnough = new(@"^\s+(?:to|until|till)\s+" + Hour + @"\s+to\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string Hidden(string text) => InName.Replace(text, m =>
    {
        var (number, before) = (m.Groups["n"], text[..m.Index]);
        if (m.Groups["h"].Success && !Moves.IsMatch(before) || LongEnough.IsMatch(text[(number.Index + number.Length)..])) return m.Value;
        return m.Value[..(number.Index - m.Index)] + string.Concat(number.Value.Select(c => (char)(First + (c - '0'))));
    });

    /// <summary>The text with its numbers again.</summary>
    public static string Shown(string text) => string.Concat(text.Select(c => c >= First && c <= First + 9 ? (char)('0' + (c - First)) : c));
}
