using CogniCustos.Documents;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 27, R25 and R26: how one point of a result stands against the page.</summary>
public enum EvidenceState
{
    /// <summary>Not looked up (over the limit of 6, the time ran out, or the look-up was skipped).</summary>
    NotAsked,
    /// <summary>E7: a sentence that is really on the page.</summary>
    Found,
    /// <summary>E8: no sentence, or one that is not on the page.</summary>
    NotFound,
    /// <summary>E13: the same sentence as two earlier points; not counted again.</summary>
    Repeated,
    /// <summary>Design 43, R10: the point is in another language than the page and the program cannot match the words; a
    /// sentence of the page that may be the one. Never counted as found.</summary>
    Possible,
}

/// <summary>One point of a result and what was found for it.</summary>
public sealed record EvidencePoint(int Index, string Text, EvidenceState State, string Quote = "");

/// <summary>
/// Design 27, R21–R25: the result's points against this page's text. All pure code except <see cref="DocLecture.EvidenceAsync"/>.
/// </summary>
public static class ReaderEvidence
{
    public const int MaxPoints = 6;
    public const int MinQuote = 6;
    public const int MaxQuote = 300;
    public const int SelfMatch = 12;

    private static readonly Regex LineHyphen = new(@"(?<=\p{L})-[ \t]*\r?\n\s*(?=\p{L})", RegexOptions.CultureInvariant);
    private static readonly Regex InnerHyphen = new(@"(?<=\p{L})-(?=\p{L})", RegexOptions.CultureInvariant);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex CjkSpace = new(@"(?<=[　-鿿＀-￯]) (?=[　-鿿＀-￯])", RegexOptions.CultureInvariant);
    private static readonly Regex Ellipsis = new(@"…|\.\.\.", RegexOptions.CultureInvariant);

    /// <summary>R25: NFKC, lower case, hyphens across a line end or between letters gone, soft hyphens gone, quotes and
    /// dashes made one kind, spaces made one, spaces between Chinese characters gone.</summary>
    public static string Normalize(string? text)
    {
        var t = (text ?? string.Empty).Replace("­", "");
        t = t.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        t = t.Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('‘', '\'').Replace('’', '\'')
             .Replace('–', '-').Replace('—', '-').Replace('‐', '-').Replace('‑', '-').Replace('−', '-');
        t = LineHyphen.Replace(t, "");
        t = InnerHyphen.Replace(t, "");
        t = Spaces.Replace(t, " ").Trim();
        return CjkSpace.Replace(t, "");
    }

    /// <summary>R25: whether the quote is really in the page or in the box, in pieces split at "…" kept in order.</summary>
    public static bool Verify(string? quote, string? pageText, string? selection)
    {
        var q = TrimEnd(Normalize(quote));
        if (q.Length < MinQuote || q.Length > MaxQuote) return false;
        var sources = new[] { Normalize(pageText), Normalize(selection) }.Where(s => s.Length > 0).ToList();
        var pieces = Ellipsis.Split(q).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (pieces.Count == 0) return false;
        if (pieces.Count > 1 && pieces.Any(p => p.Length < MinQuote)) return false;
        foreach (var source in sources)
        {
            var at = 0;
            var all = true;
            foreach (var piece in pieces)
            {
                var found = source.IndexOf(piece, at, StringComparison.Ordinal);
                if (found < 0)
                {
                    all = false;
                    break;
                }

                at = found + piece.Length;
            }

            if (all) return true;
        }

        return false;
    }

    /// <summary>
    /// R26: where a quote stands on its page: one rectangle a line, 0..1 of the page, the first place it is found; empty when the
    /// page's words do not give it (a page read from a picture, words only the box had). The words are put in the order
    /// <c>DocumentBook.Text</c> puts them and compared as <see cref="Verify"/> compares, so what was found is found here too.
    /// </summary>
    public static IReadOnlyList<WordBox> Locate(string? quote, IReadOnlyList<WordBox> words)
    {
        var q = TrimEnd(Normalize(quote));
        var pieces = Ellipsis.Split(q).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (words.Count == 0 || q.Length < MinQuote || q.Length > MaxQuote || pieces.Count == 0) return [];
        if (pieces.Count > 1 && pieces.Any(p => p.Length < MinQuote)) return [];

        // the lines and the text as DocumentBook.Text makes them, with where each word ends in that text
        var ordered = words.Where(w => !string.IsNullOrWhiteSpace(w.Text)).OrderBy(w => w.Y1).ThenBy(w => w.X0).ToList();
        if (ordered.Count == 0) return [];
        var text = new StringBuilder();
        var (ends, lines) = (new int[ordered.Count], new int[ordered.Count]);
        var (baseline, height, line) = (ordered[0].Y1, ordered[0].Y1 - ordered[0].Y0, 0);
        for (var i = 0; i < ordered.Count; i++)
        {
            if (Math.Abs(ordered[i].Y1 - baseline) > height * 0.6)
            {
                text.Append('\n');
                baseline = ordered[i].Y1;
                line++;
            }
            else if (i > 0) text.Append(' ');
            text.Append(ordered[i].Text);
            (ends[i], lines[i]) = (text.Length, line);
        }

        var all = text.ToString();
        // how far into the normalised text word i reaches; a hyphen at its end may be dropped with the line break after it
        int Reach(int i) => Normalize(all[..ends[i]].TrimEnd('-')).Length;
        int WordAt(int position)
        {
            var (low, high) = (0, ordered.Count - 1);
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (Reach(middle) > position) high = middle;
                else low = middle + 1;
            }

            return low;
        }

        var page = Normalize(all);
        var (at, spans) = (0, new List<(int First, int Last)>());
        foreach (var piece in pieces)
        {
            var found = page.IndexOf(piece, at, StringComparison.Ordinal);
            if (found < 0) return [];
            at = found + piece.Length;
            spans.Add((WordAt(found), WordAt(at - 1)));
        }

        return spans.SelectMany(s => Enumerable.Range(s.First, s.Last - s.First + 1).GroupBy(i => lines[i]))
            .Select(row => row.Select(i => ordered[i]).ToList())
            .Select(row => new WordBox(string.Join(' ', row.Select(w => w.Text)), row.Min(w => w.X0), row.Min(w => w.Y0), row.Max(w => w.X1), row.Max(w => w.Y1)))
            .ToList();
    }

    // 12-10 ruling (33 N1): a quote's own closing punctuation, quote marks and brackets are not compared; nothing in the
    // middle is loosened and the page text is not changed
    private const string QuoteEnd = ".。!?;；:：,，、\"'」』)]）】》>";

    private static string TrimEnd(string q) => q.TrimEnd().TrimEnd(QuoteEnd.ToCharArray()).TrimEnd();

    /// <summary>R22: a point that is itself (12 characters or more) a piece of the page needs no model.</summary>
    public static bool SelfFound(string point, string? pageText, string? selection)
    {
        var p = Normalize(point);
        return p.Length >= SelfMatch && p.Length <= MaxQuote
               && (Normalize(pageText).Contains(p, StringComparison.Ordinal) || Normalize(selection).Contains(p, StringComparison.Ordinal));
    }

    /// <summary>
    /// R24: every innermost complete {…} with "i" and "quote" (braces in strings do not count), so an answer cut off
    /// before its outer brace still gives the points it finished. Out of range and repeated "i" are dropped.
    /// </summary>
    public static IReadOnlyDictionary<int, string> Parse(string? raw, int count)
    {
        var result = new Dictionary<int, string>();
        foreach (var json in InnerObjects(raw)) TryTake(json, count, result);
        return result;
    }

    /// <summary>R24's scan: every innermost complete {…}, in order (braces inside strings do not count). Design 33 reuses it.</summary>
    public static IEnumerable<string> InnerObjects(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) yield break;
        var starts = new Stack<(int At, bool HasInner)>();
        var inString = false;
        var escaped = false;
        for (var k = 0; k < raw.Length; k++)
        {
            var c = raw[k];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') inString = false;
                continue;
            }

            if (c == '"') inString = true;
            else if (c == '{')
            {
                if (starts.Count > 0)
                {
                    var outer = starts.Pop();
                    starts.Push((outer.At, true));
                }

                starts.Push((k, false));
            }
            else if (c == '}' && starts.Count > 0)
            {
                var (at, hasInner) = starts.Pop();
                if (hasInner) continue;
                yield return raw[at..(k + 1)];
            }
        }
    }

    private static void TryTake(string json, int count, Dictionary<int, string> into)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("i", out var i) || !root.TryGetProperty("quote", out var q)) return;
            var index = i.ValueKind == JsonValueKind.Number && i.TryGetInt32(out var n) ? n
                : i.ValueKind == JsonValueKind.String && int.TryParse(i.GetString(), out var m) ? m : 0;
            if (index < 1 || index > count || into.ContainsKey(index)) return;
            into[index] = q.ValueKind == JsonValueKind.String ? (q.GetString() ?? string.Empty).Trim() : string.Empty;
        }
        catch (JsonException)
        {
            // a broken piece gives nothing
        }
    }

    /// <summary>R23: the box first, then the page when the box is under 600 characters, 1500 in all (the box always in).</summary>
    public static string SourceText(string? selection, string? pageText, int limit = 1500)
    {
        var box = (selection ?? string.Empty).Trim();
        var page = (pageText ?? string.Empty).Trim();
        var text = box.Length >= 600 || page.Length == 0 ? box : box.Length == 0 ? page : box + "\n\n" + page;
        return text.Length > limit ? text[..limit] : text;
    }

    /// <summary>R25: the third point and on that give the same sentence are E13 and not counted. Design 43, R10: possible
    /// sentences repeat too, but one never takes a found sentence out of the count.</summary>
    public static IReadOnlyList<EvidencePoint> MarkRepeats(IReadOnlyList<EvidencePoint> points)
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        var shown = new Dictionary<string, int>(StringComparer.Ordinal);
        var list = new List<EvidencePoint>(points.Count);
        foreach (var p in points)
        {
            if (p.State is not (EvidenceState.Found or EvidenceState.Possible))
            {
                list.Add(p);
                continue;
            }

            var key = Normalize(p.Quote);
            var before = p.State == EvidenceState.Found ? found : shown;
            var repeated = before.GetValueOrDefault(key) >= 2;
            shown[key] = shown.GetValueOrDefault(key) + 1;
            if (p.State == EvidenceState.Found) found[key] = found.GetValueOrDefault(key) + 1;
            list.Add(repeated ? p with { State = EvidenceState.Repeated } : p);
        }

        return list;
    }
}

/// <summary>R27: E3 (all looked up), E3 with E4 (some not looked up), or E5 (nothing looked up).</summary>
public enum EvidenceOutcome
{
    Checked,
    Partial,
    NotChecked,
}

/// <summary>What one look-up gave: the points, the label, how many points were over the limit, whether the time ran out.</summary>
public sealed record EvidenceRun(IReadOnlyList<EvidencePoint> Points, EvidenceOutcome Outcome, int Extra, bool TimedOut)
{
    public int Found => Points.Count(p => p.State == EvidenceState.Found);
    public int NotLookedUp => Points.Count(p => p.State == EvidenceState.NotAsked);
}
