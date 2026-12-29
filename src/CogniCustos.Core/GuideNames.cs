using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 42, B (R5-R8): the interface names a model's how-to answer uses, and which of them have no source: neither in the
/// guide text the model was given nor in the student's question. Pure functions; the guide route replaces the whole answer
/// with the topic as written when one has none (R7).
/// </summary>
public static partial class GuideNames
{
    /// <summary>One name found in an answer; <see cref="Core"/> is the name without a 按钮, 页 or 菜单 (button, page, tab, menu)
    /// ending, for the names a verb led to ("打开设置页", "open the Settings page").</summary>
    public sealed record Name(string Text, string? Core);

    /// <summary>
    /// R5: text in **bold**, 「」, “” or "" of 2 to 30 characters; after 点, 点击, 按, 打开, 进入 or 选择, a word ending in 按钮, 页
    /// or 菜单; after click, press, select, open or go to, words starting with a capital and ending in button, page, tab or menu.
    /// </summary>
    public static IReadOnlyList<Name> Find(string answer)
    {
        var found = new List<Name>();
        foreach (Match m in Quoted().Matches(answer ?? string.Empty))
        {
            var text = TrimEnds(m.Groups["v"].Value);
            if (text.Length is >= 2 and <= 30) found.Add(new Name(text, null));
        }

        foreach (Match m in ZhVerb().Matches(answer ?? string.Empty))
            found.Add(new Name(m.Groups["n"].Value, m.Groups["core"].Value));
        foreach (Match m in EnVerb().Matches(answer ?? string.Empty))
            found.Add(new Name(m.Groups["n"].Value, m.Groups["core"].Value));
        return found.DistinctBy(n => n.Text).ToList();
    }

    /// <summary>
    /// R6: the names with no source. A name counts as found when, with its first and last punctuation and spaces trimmed,
    /// full-width letters made half-width and English case ignored, it is in the guide text or the question (their own
    /// marks, ** and the quotes, do not count); a verb-led name also when its core is. Topic titles are not checked.
    /// An English end has to be a word end there too: "Add" is not found in "Address" (Chinese has no word ends to keep).
    /// </summary>
    public static IReadOnlyList<string> Unsourced(string answer, string guideText, string question, IEnumerable<string> titles)
    {
        var hay = Plain(guideText) + "\n" + Plain(question);
        var skip = titles.Select(Key).ToHashSet(StringComparer.Ordinal);
        bool In(string? s) => s is not null && Key(s) is { Length: > 0 } k && Has(hay, k);
        return Find(answer)
            .Where(n => Key(n.Text).Length > 0 && !skip.Contains(Key(n.Text)) && !In(n.Text) && !In(n.Core))
            .Select(n => n.Text).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>R7: the answer that replaces one with a name of the model's own, in the topic's language.</summary>
    public static string Mismatch(GuideHit top) =>
        (top.Language == "en"
            ? PromptLanguage.AnswerMalay ? $"Langkah yang ditulis model tidak sepadan dengan panduan, jadi berikut ialah teks asal topik \"{top.Title}\" (dalam bahasa Inggeris):"
            : $"The model's steps did not match the guide, so here is the topic \"{top.Title}\" as written:"
            : $"模型写的步骤和说明对不上，下面是使用说明《{top.Title}》的原文：")
        + "\n\n" + top.Body.Trim();

    private static string Key(string s) => TrimEnds(Fold(s));

    private static bool Has(string hay, string key)
    {
        static bool Word(char c) => c is (>= 'a' and <= 'z') or (>= '0' and <= '9');
        for (var at = hay.IndexOf(key, StringComparison.Ordinal); at >= 0; at = hay.IndexOf(key, at + 1, StringComparison.Ordinal))
        {
            var end = at + key.Length;
            if ((!Word(key[0]) || at == 0 || !Word(hay[at - 1])) && (!Word(key[^1]) || end == hay.Length || !Word(hay[end])))
                return true;
        }

        return false;
    }

    private static string Plain(string s) => Fold(Marks().Replace(s ?? string.Empty, string.Empty));

    private static string Fold(string s) => s.Normalize(NormalizationForm.FormKC).ToLowerInvariant();

    private static string TrimEnds(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && (char.IsWhiteSpace(s[a]) || char.IsPunctuation(s[a]) || char.IsSymbol(s[a]))) a++;
        while (b > a && (char.IsWhiteSpace(s[b - 1]) || char.IsPunctuation(s[b - 1]) || char.IsSymbol(s[b - 1]))) b--;
        return s[a..b];
    }

    [GeneratedRegex(@"\*\*(?<v>[^*\n]+?)\*\*|「(?<v>[^」\n]+)」|“(?<v>[^”\n]+)”|""(?<v>[^""\n]+)""")]
    private static partial Regex Quoted();

    // 点 not as a time (三点, 几点, 3点) or in 一点; 按 not as in 按照, 按时; the name stops at a mark or a space
    [GeneratedRegex(@"(?:点击|(?<![\d一二三四五六七八九十几两半重])点|按(?![照时])|打开|进入|选择)(?<n>(?<core>[^\s，。、；：！？,.;:!?「」“”""*（）()《》]{1,12}?)(?:按钮|页|菜单))")]
    private static partial Regex ZhVerb();

    [GeneratedRegex(@"\b(?i:click|press|select|open|go\s+to)\s+(?i:on\s+)?(?i:the\s+)?(?<n>(?<core>[A-Z][\w'-]*(?:\s+[\w'-]+){0,3}?)\s+(?i:button|page|tab|menu))\b")]
    private static partial Regex EnVerb();

    [GeneratedRegex(@"\*\*|[「」“”""]")]
    private static partial Regex Marks();
}
