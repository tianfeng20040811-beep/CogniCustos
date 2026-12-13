namespace CogniCustos.Core;

/// <summary>
/// 12-11 ruling (待定 「第二层检索的词和资料拼法对不上」): the other British or American spelling of an English search word,
/// searched as an "or" in the same query. Only these fixed rules: single or double l on model, label, travel, cancel;
/// -ize/-ise, -ization/-isation, -yze/-yse; -or/-our on a fixed list of words; -er/-re only on center, meter, theater, fiber.
/// A word no rule covers has no other spelling (model, order, water, motor stay as they are).
/// </summary>
public static class SpellingVariants
{
    private static readonly string[] DoubleL = ["model", "label", "travel", "cancel"];
    private static readonly string[] LEndings = ["ing", "ed", "er", "ers"];
    private static readonly string[] OurStems = ["behavio", "colo", "favo", "hono", "labo", "neighbo", "humo", "flavo", "rumo", "harbo", "endeavo"];
    private static readonly (string Us, string Uk)[] ErRe = [("center", "centre"), ("meter", "metre"), ("theater", "theatre"), ("fiber", "fibre")];
    private static readonly (string Us, string Uk)[] Endings =
    [
        ("izations", "isations"), ("ization", "isation"),
        ("izing", "ising"), ("ized", "ised"), ("izes", "ises"), ("izer", "iser"), ("ize", "ise"),
        ("yzing", "ysing"), ("yzed", "ysed"), ("yzes", "yses"), ("yzer", "yser"), ("yze", "yse"),
    ];

    /// <summary>The other spelling of <paramref name="word"/> in lower case, or null when no rule covers it.</summary>
    public static string? Other(string word)
    {
        var w = word.Trim().ToLowerInvariant();
        if (w.Length < 4 || !w.All(c => c is >= 'a' and <= 'z')) return null;

        foreach (var stem in DoubleL)
            foreach (var end in LEndings)
            {
                if (w == stem + end) return stem + "l" + end;
                if (w == stem + "l" + end) return stem + end;
            }

        foreach (var (us, uk) in ErRe)
        {
            if (w == us || w == us + "s") return uk + w[us.Length..];
            if (w == uk || w == uk + "s") return us + w[uk.Length..];
        }

        foreach (var stem in OurStems)
        {
            if (w.StartsWith("laborator", StringComparison.Ordinal)) break;   // laboratory has no -our spelling
            if (w.StartsWith(stem + "ur", StringComparison.Ordinal)) return stem + "r" + w[(stem.Length + 2)..];
            if (w.StartsWith(stem + "r", StringComparison.Ordinal)) return stem + "ur" + w[(stem.Length + 1)..];
        }

        // -ize/-ise and -yze/-yse need a stem of at least four letters before the ending (size, rise, wise stay)
        foreach (var (us, uk) in Endings)
        {
            if (w.EndsWith(us, StringComparison.Ordinal) && w.Length - us.Length >= 4) return w[..^us.Length] + uk;
            if (w.EndsWith(uk, StringComparison.Ordinal) && w.Length - uk.Length >= 4) return w[..^uk.Length] + us;
        }

        return null;
    }

    /// <summary>The words with each one's other spelling added after it (no duplicates).</summary>
    public static List<string> WithOthers(IEnumerable<string> words)
    {
        var list = new List<string>();
        foreach (var w in words)
        {
            if (!list.Contains(w, StringComparer.Ordinal)) list.Add(w);
            if (Other(w) is { } o && !list.Contains(o, StringComparer.Ordinal)) list.Add(o);
        }
        return list;
    }
}
