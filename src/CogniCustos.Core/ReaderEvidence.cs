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

    /// <summary>R25: the third point and on that give the same sentence are E13 and not counted.</summary>
    public static IReadOnlyList<EvidencePoint> MarkRepeats(IReadOnlyList<EvidencePoint> points)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var list = new List<EvidencePoint>(points.Count);
        foreach (var p in points)
        {
            if (p.State != EvidenceState.Found)
            {
                list.Add(p);
                continue;
            }

            var key = Normalize(p.Quote);
            seen[key] = seen.GetValueOrDefault(key) + 1;
            list.Add(seen[key] > 2 ? p with { State = EvidenceState.Repeated } : p);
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
