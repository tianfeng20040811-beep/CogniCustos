using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What a point can share with a sentence of another language (design 43, R1–R3).</summary>
/// <param name="Numbers">The values, two digits or more ("40", "2.5", "100000").</param>
/// <param name="Words">Latin words and abbreviations of the point.</param>
/// <param name="Groups">The topic rows of <see cref="StudyGlossary"/> the point names.</param>
public sealed record EvidenceAnchorSet(IReadOnlyList<string> Numbers, IReadOnlyList<EvidenceWord> Words, IReadOnlyList<GlossaryGroup> Groups);

/// <summary>One Latin word as written, with the forms it is compared by (<see cref="EvidenceAnchors"/>).</summary>
public sealed record EvidenceWord(string Text, IReadOnlySet<string> Forms);

/// <summary>What looking for a map's short term on the page gave (design 43, R13).</summary>
/// <param name="Checked">False: nothing to look with (a Chinese term over an English page, not in the glossary).</param>
/// <param name="Here">The page's own words, or null when the term is not there.</param>
public sealed record TermOnPage(bool Checked, string? Here);

/// <summary>
/// Design 43, 4.1: what the program can compare by itself between a point and a page in another language: numbers, words
/// written alike in both, and the glossary's rows. Pure code: no model, no translation.
/// </summary>
public static partial class EvidenceAnchors
{
    /// <summary>R5: the program names a sentence by itself only when this many anchors are in it.</summary>
    public const int BestNeeds = 2;

    /// <summary>R1–R3: the anchors of one point.</summary>
    public static EvidenceAnchorSet Of(string? point)
    {
        var text = Plain(point);
        var chinese = EvidencePick.IsChinese(point);
        return new EvidenceAnchorSet(
            NumbersIn(text).Distinct(StringComparer.Ordinal).ToList(), // a number said twice is one anchor
            WordsIn(text).Where(w => Counts(w.Text)).DistinctBy(w => Key(w.Text)).Select(w => new EvidenceWord(w.Text, w.Forms)).ToList(),
            StudyGlossary.Match(text, fromChinese: chinese, fromEnglish: !chinese).Groups.Where(g => g.Topic).ToList());
    }

    /// <summary>R4: an anchor is in the sentence, and no number and no Latin word of the point is missing from it.</summary>
    public static bool Holds(string? point, string? sentence)
    {
        var anchors = Of(point);
        var there = new Sentence(sentence);
        return anchors.Numbers.All(there.Numbers.Contains) && anchors.Words.All(there.Has) && Count(anchors, there) > 0;
    }

    /// <summary>How many of the point's anchors are in the sentence.</summary>
    public static int Count(string? point, string? sentence) => Count(Of(point), new Sentence(sentence));

    /// <summary>R5: the one sentence holding the most anchors, two at least; null when there is none, or two are level.</summary>
    public static string? Best(string? point, IReadOnlyList<string> sentences)
    {
        var anchors = Of(point);
        string? best = null;
        var most = 0;
        var level = false;
        foreach (var sentence in sentences)
        {
            var n = Count(anchors, new Sentence(sentence));
            if (n == 0 || n < most) continue;
            level = n == most;
            if (!level) (best, most) = (sentence, n);
        }

        return most >= BestNeeds && !level ? best : null;
    }

    private static int Count(EvidenceAnchorSet anchors, Sentence there)
    {
        var words = anchors.Words.Where(there.Has).ToList();
        // the same thing said twice is one anchor: a term beside its English word ("小测（quiz）"), or two rows with one saying
        var said = words.SelectMany(w => SearchTerms.ForIndex(w.Text)).ToHashSet(StringComparer.Ordinal);
        var rows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in anchors.Groups)
            if (group.FoundIn(there.Text, there.IndexWords) is { } found && !(group.ToEnglish ? found : group.Found).Split(' ').All(said.Contains))
                rows.Add(found);

        return anchors.Numbers.Count(there.Numbers.Contains) + words.Count + rows.Count;
    }

    /// <summary>One sentence of the page, taken apart once.</summary>
    private sealed class Sentence
    {
        private readonly HashSet<string> _forms;

        public Sentence(string? sentence)
        {
            Text = Plain(sentence);
            Numbers = NumbersIn(Text).ToHashSet(StringComparer.Ordinal);
            IndexWords = SearchTerms.ForIndex(Text).ToHashSet(StringComparer.Ordinal);
            _forms = WordsIn(Text).SelectMany(w => w.Forms).ToHashSet(StringComparer.Ordinal);
        }

        public string Text { get; }
        public HashSet<string> Numbers { get; }
        public HashSet<string> IndexWords { get; }
        public bool Has(EvidenceWord word) => word.Forms.Overlaps(_forms);
    }

    // ---- R13: a map's short term on the page -----------------------------------------------------------------------

    /// <summary>
    /// R13 and R16: whether a map's short node is on the page. "中文（English term）": the English, every word in the same order
    /// and next to each other; a Chinese term by its characters; a term of the other language through the glossary, when the
    /// row is the whole term. No model.
    /// </summary>
    public static TermOnPage Term(string? node, string? page)
    {
        var text = Plain(node).Trim();
        var paper = Plain(page);
        if (text.Length == 0 || paper.Trim().Length == 0) return new TermOnPage(false, null);
        var bracket = Bracketed().Match(text);
        var parts = bracket.Success ? new[] { bracket.Groups["in"].Value.Trim(), bracket.Groups["out"].Value.Trim() } : [text];
        var chinesePage = EvidencePick.IsChinese(page);
        var latin = parts.Where(p => p.Any(char.IsAsciiLetter) && !p.Any(SearchTerms.IsCjk)).ToList();
        var chinese = parts.Where(p => p.Any(SearchTerms.IsCjk)).ToList();

        foreach (var part in latin)
            if (Phrase(part, paper) is { } found) return new TermOnPage(true, found);
        var plain = ReaderEvidence.Normalize(page);
        foreach (var part in chinese)
            if (ReaderEvidence.Normalize(part) is { Length: > 0 } p && plain.Contains(p, StringComparison.Ordinal)) return new TermOnPage(true, part);

        // written in the page's language, so it could have been found: it is not there
        if (chinesePage ? chinese.Count > 0 : latin.Count > 0) return new TermOnPage(true, null);
        foreach (var part in chinesePage ? latin : chinese)
        {
            var whole = chinesePage ? string.Join(' ', SearchTerms.ForIndex(part)) : part;
            var row = StudyGlossary.Match(part, fromChinese: !chinesePage, fromEnglish: chinesePage).Groups.FirstOrDefault(g => g.Topic && g.Found == whole);
            if (row is null) continue;
            var here = row.Sayings.Select(s => row.ToEnglish ? Phrase(s, paper) : plain.Contains(s, StringComparison.Ordinal) ? s : null).FirstOrDefault(s => s is not null);
            return new TermOnPage(true, here);
        }

        return new TermOnPage(false, null);
    }

    /// <summary>The words of a term, one after the other on the page; what the page has there, or null.</summary>
    private static string? Phrase(string term, string page)
    {
        var there = WordsIn(page).ToList();
        foreach (var spelled in new[] { term, term.Replace("-", string.Empty) }.Distinct())
        {
            var words = WordsIn(spelled).ToList();
            if (words.Count == 0 || !words.Any(w => w.Text.Length > 1 && !SearchTerms.IsStop(w.Text))) continue;
            for (var at = 0; at + words.Count <= there.Count; at++)
            {
                var fits = true;
                for (var k = 0; k < words.Count && fits; k++)
                    fits = words[k].Forms.Overlaps(there[at + k].Forms)
                           && (k == 0 || OnlySpace().IsMatch(page[there[at + k - 1].End..there[at + k].Start]));
                if (fits) return Spaces().Replace(page[there[at].From..there[at + words.Count - 1].To], " ");
            }
        }

        return null;
    }

    // ---- taking a text apart ----------------------------------------------------------------------------------------

    /// <summary>NFKC, one kind of dash, no soft hyphens, a word cut at a line end put back together; the case and the line ends stay.</summary>
    private static string Plain(string? text)
    {
        var t = (text ?? string.Empty).Replace("\u00AD", string.Empty).Normalize(NormalizationForm.FormKC);
        t = Dashes().Replace(t, "-");
        return LineHyphen().Replace(t, string.Empty);
    }

    /// <summary>R1: the numbers by value. The thousands commas and the percent sign do not count; a scale word does (10 万 is 100,000).
    /// A single digit is no anchor.</summary>
    private static IEnumerable<string> NumbersIn(string text)
    {
        foreach (Match m in Number().Matches(text))
        {
            if (!decimal.TryParse(m.Groups["n"].Value.Replace(",", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) continue;
            var scale = m.Groups["s"].Value.ToLowerInvariant() switch
            {
                "千" or "thousand" => 1_000m,
                "万" => 10_000m,
                "百万" or "million" => 1_000_000m,
                "千万" => 10_000_000m,
                "亿" => 100_000_000m,
                "十亿" or "billion" => 1_000_000_000m,
                _ => 1m,
            };
            if (value < 1_000_000_000_000m) value *= scale;
            if (value < 10 && value == decimal.Truncate(value)) continue;
            yield return value.ToString("0.############", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>A Latin word and where it is: <see cref="Start"/> to <see cref="End"/>, and the hyphenated word around it.</summary>
    private readonly record struct Piece(string Text, IReadOnlySet<string> Forms, int Start, int End, int From, int To);

    private static IEnumerable<Piece> WordsIn(string text)
    {
        foreach (Match m in Word().Matches(text))
        {
            var parts = m.Value.Split('-');
            var at = m.Index;
            foreach (var part in parts)
            {
                var forms = FormsOf(part);
                // "non-functional" and "nonfunctional" are the same word
                if (parts.Length > 1) forms.UnionWith(FormsOf(string.Concat(parts)));
                yield return new Piece(part, forms, at, at + part.Length, m.Index, m.Index + m.Length);
                at += part.Length + 1;
            }
        }
    }

    private static HashSet<string> FormsOf(string word)
    {
        var forms = new HashSet<string>(StringComparer.Ordinal) { Key(word) };
        if (SpellingVariants.Other(word) is { } other) forms.Add(Key(other));
        forms.UnionWith(SearchTerms.ForIndex(word)); // the glossary's sayings are kept in this form
        return forms;
    }

    /// <summary>Lower case with the plain ending off; an abbreviation in the plural (APIs, UIs) loses its s.</summary>
    private static string Key(string word) =>
        PluralAbbreviation().IsMatch(word) ? word[..^1].ToLowerInvariant() : SearchTerms.Stem(word.ToLowerInvariant());

    /// <summary>R2: three letters or more, or an abbreviation in capitals of two or more; never a stop word.</summary>
    private static bool Counts(string word)
    {
        if (SearchTerms.IsStop(word)) return false;
        var letters = word.Count(char.IsLetter);
        return letters >= 3 || (letters == 2 && word.Where(char.IsLetter).All(char.IsUpper));
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9.])(?<n>\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)(?!\d)(?:\s*(?<s>百万|千万|十亿|万|亿|千(?![克米瓦字赫卡])|(?:thousand|million|billion)\b))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    [GeneratedRegex(@"[A-Za-zÀ-ÖØ-öø-ɏ][A-Za-zÀ-ÖØ-öø-ɏ0-9]*(?:-[A-Za-zÀ-ÖØ-öø-ɏ][A-Za-zÀ-ÖØ-öø-ɏ0-9]*)*")]
    private static partial Regex Word();

    [GeneratedRegex(@"^[A-Z]{2,}s$")]
    private static partial Regex PluralAbbreviation();

    [GeneratedRegex(@"[‐-―−]")]
    private static partial Regex Dashes();

    [GeneratedRegex(@"(?<=\p{L})-[ \t]*\r?\n\s*(?=\p{L})")]
    private static partial Regex LineHyphen();

    [GeneratedRegex(@"^(?<out>[^()]+)\((?<in>[^()]+)\)$")]
    private static partial Regex Bracketed();

    [GeneratedRegex(@"^[\s\-'’""]*$")]
    private static partial Regex OnlySpace();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
