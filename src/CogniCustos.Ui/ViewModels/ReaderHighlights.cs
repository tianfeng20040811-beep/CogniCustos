using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R71: the AI's highlight marks. Only <c>==X==</c> counts: X does not start or end with a space, stays on
/// one line and holds no <c>=</c>; inside backticks or a fenced code block nothing counts (<c>a == b</c> is never a mark).
/// A result keeps its marks only when there are 1 to 5, each 1 to 80 characters with at most one sentence-ending mark,
/// at the end; otherwise the marks found are taken away and their words stay. Other <c>==</c> are left alone.
/// </summary>
public static partial class ReaderHighlights
{
    public const string Yellow = "yellow";

    /// <summary>
    /// R73: the five highlight colours, each a light background under dark ink (<see cref="Ink"/>) in both themes, so the
    /// contrast does not depend on the theme (all are above 4.5:1; the UI test works it out).
    /// </summary>
    public static IReadOnlyList<(string Name, string Hex)> Colours { get; } =
    [
        (Yellow, "#FFE58A"),
        ("green", "#B7EBC0"),
        ("blue", "#BFDDFF"),
        ("pink", "#FFC9DE"),
        ("orange", "#FFD0A1"),
    ];

    /// <summary>The ink on a highlight.</summary>
    public const string Ink = "#1A1A1A";

    /// <summary>A known colour name, else yellow.</summary>
    public static string ColourOf(string? name) => Colours.Any(c => c.Name == name) ? name! : Yellow;

    public static string HexOf(string? name) => Colours.First(c => c.Name == ColourOf(name)).Hex;

    public const int MaxMarks = 5;
    public const int MaxChars = 80;

    private const string SentenceEnds = "。！？.!?";

    /// <summary>The recognised marks: where the "==" starts, how long the whole mark is, and the words inside.</summary>
    public static IReadOnlyList<(int Index, int Length, string Words)> Find(string? text)
    {
        var source = text ?? string.Empty;
        var code = CodeSpans(source);
        var found = new List<(int, int, string)>();
        foreach (Match m in Mark().Matches(source))
        {
            if (code.Any(c => m.Index < c.End && m.Index + m.Length > c.Start)) continue;
            found.Add((m.Index, m.Length, m.Groups[1].Value));
        }

        return found;
    }

    /// <summary>R71: the result as kept (good marks stay, otherwise the marks go and the words stay).</summary>
    public static string Clean(string? text)
    {
        var source = text ?? string.Empty;
        source = Unwrap(source); // 12-10 ruling ①
        // real window, 12-24: the 3B coloured "This" and nothing else; a mark round a word that says nothing goes, the others stay
        source = Replace(source, Find(source).Where(m => SaysNothing(m.Words)).ToList(), w => w);
        var marks = Find(source);
        if (marks.Count == 0) return source;
        var good = marks.Count <= MaxMarks && marks.All(m => Fits(m.Words));
        return good ? source : Replace(source, marks, w => w);
    }

    /// <summary>The words without their marks (points, evidence, review, the knowledge base).</summary>
    public static string Strip(string? text)
    {
        var source = Unwrap(text ?? string.Empty);
        return Replace(source, Find(source), w => w);
    }

    /// <summary>
    /// 12-10 ruling on acceptance 10: a mark that runs over a line break but otherwise looks like one (tight at both ends,
    /// no '=' inside, not in code) loses its "==" and keeps its words, never coloured; "a == b" stays as it is.
    /// </summary>
    public static string Unwrap(string source)
    {
        var code = CodeSpans(source);
        var found = new List<(int, int, string)>();
        foreach (Match m in CrossLine().Matches(source))
        {
            if (code.Any(c => m.Index < c.End && m.Index + m.Length > c.Start)) continue;
            found.Add((m.Index, m.Length, m.Groups[1].Value));
        }

        return Replace(source, found, w => w);
    }

    /// <summary>R74: copy and .txt with highlights on, 【words】.</summary>
    public static string Brackets(string? text) => Replace(text ?? string.Empty, Find(text), w => "【" + w + "】");

    /// <summary>R74: .md with highlights on, **words**.</summary>
    public static string Bold(string? text) => Replace(text ?? string.Empty, Find(text), w => "**" + w.Replace("**", "") + "**"); // a whole sentence (design 50, C12) may hold bold words

    public static bool HasMarks(string? text) => Find(text).Count > 0;

    /// <summary>12-10 ruling ②: closing quotes and brackets at the end do not count when finding the last character.</summary>
    private const string Closers = "”’\"'」』）)】》]";

    /// <summary>One small word alone ("This", "Firstly,", 「其中」); capitals are a name ("IT", process "A").</summary>
    private static bool SaysNothing(string words) => SmallWord().IsMatch(words) && !words.All(char.IsUpper);

    private static bool Fits(string words)
    {
        if (words.Length is < 1 or > MaxChars) return false;
        var core = words.TrimEnd(Closers.ToCharArray());
        if (core.Length == 0) return false;
        var ends = core.Count(c => SentenceEnds.Contains(c));
        return ends == 0 || (ends == 1 && SentenceEnds.Contains(core[^1]));
    }

    private static string Replace(string source, IReadOnlyList<(int Index, int Length, string Words)> marks, Func<string, string> words)
    {
        if (marks.Count == 0) return source;
        var result = new StringBuilder();
        var at = 0;
        foreach (var (index, length, inside) in marks)
        {
            result.Append(source, at, index - at).Append(words(inside));
            at = index + length;
        }

        return result.Append(source, at, source.Length - at).ToString();
    }

    /// <summary>Fenced blocks first, then inline code outside them.</summary>
    private static List<(int Start, int End)> CodeSpans(string source)
    {
        var spans = new List<(int Start, int End)>();
        foreach (Match f in Fence().Matches(source)) spans.Add((f.Index, f.Index + f.Length));
        foreach (Match c in InlineCode().Matches(source))
            if (!spans.Any(s => c.Index >= s.Start && c.Index < s.End)) spans.Add((c.Index, c.Index + c.Length));
        return spans;
    }

    // X: one character, or several that neither start nor end with white space; no '=' and no line break inside
    [GeneratedRegex(@"(?<!=)==([^=\s]|[^=\s][^=\r\n]*?[^=\s])==(?!=)", RegexOptions.CultureInvariant)]
    private static partial Regex Mark();

    // the same, but with a line break inside (ruling ①)
    [GeneratedRegex(@"(?<!=)==([^=\s][^=]*?[\r\n][^=]*?[^=\s])==(?!=)", RegexOptions.CultureInvariant)]
    private static partial Regex CrossLine();

    [GeneratedRegex(@"```.*?(```|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^[\s\p{P}]*(?:this|that|these|those|its?|they|them|their|he|she|we|you|your|i|the|an?|and|or|but|so|in|on|at|of|to|for|with|is|are|was|were|be|as|by|from|here|there|then|also|first(?:ly)?|second(?:ly)?|finally|however"
        + "|[这那它](?:个|些|里|们)?|其中|所以|因此|因为|但是|首先|其次|最后|另外|此外)[\\s\\p{P}]*$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex SmallWord();

    [GeneratedRegex(@"`[^`\r\n]+`", RegexOptions.CultureInvariant)]
    private static partial Regex InlineCode();
}
