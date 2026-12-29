namespace CogniCustos.Core;

/// <summary>Design 46, 2-3 R5: a material imported again keeps the close reader's page names and flags on unchanged pages.</summary>
public static class KnowledgeVersions
{
    /// <summary>
    /// Copies the names and flags kept under the old version's SHA-256 to the new version's, for each page whose text
    /// (normalised as R25 does) is the same in both: the page with the same number first, else the one page of the new
    /// version with that text; when several have it, none. When no page has the same text, the texts are compared once
    /// more without digits, because a page number in a header or footer ("Page 4 of 20") changes on every page when a
    /// page is added: then only one page of the new version may match, the old version too may have that text on this page
    /// only (Fable, 12-17: "Exercise 3" and "Exercise 4" differ in a digit, and with Exercise 4 gone its flag would land on
    /// Exercise 3), and enough letters must be left
    /// (<see cref="MinLooseLetters"/>) that a picture page with only its footer is not carried. A page without text (a
    /// picture) is not carried. A name or flag the new version already has stays. The old entry is left as it is.
    /// Returns how many pages got something.
    /// </summary>
    public static int CarryMarks(ReaderMarksStore store, string oldHash, IReadOnlyDictionary<int, string> oldPages, int oldPageCount,
        string newHash, IReadOnlyDictionary<int, string> newPages, int newPageCount)
    {
        if (string.Equals(oldHash, newHash, StringComparison.OrdinalIgnoreCase)) return 0;
        var old = store.Get(oldHash, oldPageCount);
        if (old.IsEmpty) return 0;

        string Text(IReadOnlyDictionary<int, string> pages, int page) =>
            pages.TryGetValue(page, out var text) ? ReaderEvidence.Normalize(text) : string.Empty;
        var newTexts = Enumerable.Range(1, newPageCount).ToDictionary(p => p, p => Text(newPages, p));

        Dictionary<int, string>? newLoose = null;
        Dictionary<int, string>? oldLoose = null;

        int? Target(int page)
        {
            var text = Text(oldPages, page);
            if (text.Length == 0) return null;
            if (newTexts.TryGetValue(page, out var same) && same == text) return page;
            var elsewhere = newTexts.Where(p => p.Value == text).Select(p => p.Key).ToList();
            if (elsewhere.Count > 0) return elsewhere.Count == 1 ? elsewhere[0] : null;

            var loose = Loose(text);
            if (loose.Length == 0) return null;
            oldLoose ??= Enumerable.Range(1, oldPageCount).ToDictionary(p => p, p => Loose(Text(oldPages, p)));
            if (oldLoose.Count(p => p.Value == loose) != 1) return null;
            newLoose ??= newTexts.ToDictionary(p => p.Key, p => Loose(p.Value));
            var near = newLoose.Where(p => p.Value == loose).Select(p => p.Key).ToList();
            return near.Count == 1 ? near[0] : null;
        }

        var current = store.Get(newHash, newPageCount);
        var names = new Dictionary<int, string>(current.Names);
        var flags = new SortedSet<int>(current.Flags);
        var carried = new HashSet<int>();
        foreach (var page in old.Names.Keys.Concat(old.Flags).Distinct().Order())
        {
            if (Target(page) is not { } target) continue;
            if (old.Names.TryGetValue(page, out var name) && !names.ContainsKey(target))
            {
                names[target] = name;
                carried.Add(target);
            }

            if (old.Flags.Contains(page) && flags.Add(target)) carried.Add(target);
        }

        if (carried.Count > 0) store.Save(newHash, new ReaderFileMarks(names, flags.ToList()));
        return carried.Count;
    }

    /// <summary>
    /// How many letters a page must keep without its digits to be matched that way; a Chinese character counts two.
    /// "Page of" (a footer alone) has 6, 「第页共页」 8; "Use case modelling" has 16.
    /// </summary>
    public const int MinLooseLetters = 12;

    private static readonly System.Text.RegularExpressions.Regex Digits = new(@"\p{Nd}+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex Spaces = new(@"\s+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A normalised page text without digits, or empty when too few letters are left to tell pages apart.</summary>
    private static string Loose(string normalized)
    {
        var text = Spaces.Replace(Digits.Replace(normalized, " "), " ").Trim();
        var letters = text.Sum(c => !char.IsLetter(c) ? 0 : c >= '\u2E80' ? 2 : 1);
        return letters >= MinLooseLetters ? text : string.Empty;
    }
}
