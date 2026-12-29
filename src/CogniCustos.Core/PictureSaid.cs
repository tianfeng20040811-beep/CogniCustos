using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What a model says about the items of a picture is held against what the program read in it (12-29: the 2B put the group presentation on the day of the lab test).</summary>
public static class PictureSaid
{
    private static readonly string[] Months = ["jan|januari|january", "feb|februari|february", "mar|mac|march", "apr|april", "may|mei", "jun|june", "jul|julai|july", "aug|ogo|ogos|august", "sep|sept|september", "oct|okt|oktober|october", "nov|november", "dec|dis|disember|december"];

    private static readonly string AnyMonth = string.Join('|', Months.SelectMany(m => m.Split('|')).OrderByDescending(m => m.Length));

    private static readonly Regex
        Day = new(@"(?:\d{4}\s*年\s*)?(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*[日号]|\b\d{4}-(?<m>\d{2})-(?<d>\d{2})\b|\b(?<w>" + AnyMonth + @")\.?\s+(?<d>\d{1,2})(?:st|nd|rd|th)?\b(?!\s*:)|\b(?<d>\d{1,2})(?:st|nd|rd|th)?\s+(?:of\s+)?(?<w>" + AnyMonth + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        Code = new(@"^\s*[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?\s+", RegexOptions.CultureInvariant);

    /// <summary>True when an item is named and the first day behind its name is not its own, or the place behind it is that of another item.</summary>
    public static bool Wrong(string answer, IReadOnlyList<ImageEventCandidate> items)
    {
        if (items.Count == 0 || string.IsNullOrWhiteSpace(answer)) return false;
        var named = new List<(int At, int End, ImageEventCandidate Item)>();
        foreach (var item in items)
        {
            var name = Code.Replace(item.Title, string.Empty).Trim();
            if (name.Length < 2) continue;
            for (var at = answer.IndexOf(name, StringComparison.OrdinalIgnoreCase); at >= 0; at = answer.IndexOf(name, at + name.Length, StringComparison.OrdinalIgnoreCase)) named.Add((at, at + name.Length, item));
        }

        named.Sort((a, b) => a.At.CompareTo(b.At));
        for (var i = 0; i < named.Count; i++)
        {
            var (_, end, item) = named[i];
            var to = i + 1 < named.Count ? Math.Max(end, named[i + 1].At) : answer.Length;
            var part = answer[end..Math.Min(to, end + 220)];
            if (FirstDay(part) is var (month, day, at) && at <= 60 && (month, day) != (item.Date.Month, item.Date.Day)) return true;
            var others = items.Where(o => !ReferenceEquals(o, item) && !string.IsNullOrWhiteSpace(o.Place) && !string.Equals(o.Place!.Trim(), item.Place?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(o => o.Place!.Trim());
            if (!string.IsNullOrWhiteSpace(item.Place) && !part.Contains(item.Place.Trim(), StringComparison.OrdinalIgnoreCase) && others.Any(p => p.Length > 2 && Regex.IsMatch(part, @"(?<![\p{L}\d])" + Regex.Escape(p) + @"(?![\p{L}\d])", RegexOptions.IgnoreCase))) return true;
        }

        return false;
    }

    /// <summary>A picture of a few items was sent without a word, and the answer leaves one of them out (2B, 12-29: "The picture lists two lab tests").</summary>
    public static bool Misses(string answer, IReadOnlyList<ImageEventCandidate> items)
    {
        if (items.Count is < 2 or > 5 || string.IsNullOrWhiteSpace(answer)) return false;
        return items.Any(item => Code.Replace(item.Title, string.Empty).Trim() is { Length: >= 2 } name && !answer.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    private static (int Month, int Day, int At)? FirstDay(string part)
    {
        foreach (Match m in Day.Matches(part))
        {
            var month = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : Array.FindIndex(Months, names => names.Split('|').Contains(m.Groups["w"].Value.ToLowerInvariant())) + 1;
            var day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            if (month is >= 1 and <= 12 && day is >= 1 and <= 31) return (month, day, m.Index);
        }

        return null;
    }
}
