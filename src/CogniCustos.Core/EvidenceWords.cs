using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24 (real window, built-in model): a point in the page's own language that says almost word for word what a sentence of the page
/// says, and for which the model named none. Pure code: the words that carry the meaning are compared, in their order. It would rather
/// find nothing than name a wrong sentence, so anything that could turn the meaning round is a no.
/// </summary>
public static partial class EvidenceWords
{
    /// <summary>What a point needs to be compared at all: four English words, or eight Chinese characters.</summary>
    public const int Least = 8;

    /// <summary>How much of the point has to be in one sentence.</summary>
    public const double Share = 0.8;

    private const int WordWeight = 2;

    /// <summary>The one sentence that says it, or null.</summary>
    public static string? Find(string? point, IReadOnlyList<string> sentences)
    {
        var text = Plain(point);
        if (Operators().IsMatch(text) || Question().IsMatch(text)) return null;
        var page = sentences.Select(s => new Said(s)).ToList();
        if (Best(new Said(text), null, page) is { } whole) return whole;
        // "Newest first: a stack is a list that …": the name in front is the model's, what follows is the statement. With as much in
        // front as behind it ("there are two kinds of cell: A and B") the front is the statement, and the rest alone says nothing.
        if (Named().Match(text) is not { Success: true } named) return null;
        var (name, rest) = (new Said(named.Groups["name"].Value), new Said(text[named.Length..]));
        return name.Weight * 2 <= rest.Weight ? Best(rest, name, page) : null;
    }

    private static string? Best(Said point, Said? name, List<Said> page)
    {
        if (point.Words < Least) return null;
        Said? best = null;
        var most = 0.0;
        foreach (var sentence in page)
        {
            if (sentence.Words < Least || Question().IsMatch(sentence.Text)) continue;
            var share = Compare(point, name, sentence, page);
            if (share > most || (share == most && best is not null && sentence.Text.Length < best.Text.Length)) (best, most) = (sentence, share);
        }

        return best?.Source;
    }

    /// <summary>The share of the point that is in the sentence, in order; 0 when it is under <see cref="Share"/> or something speaks against it.</summary>
    private static double Compare(Said point, Said? name, Said sentence, List<Said> page)
    {
        var at = InOrder(point.Tokens, sentence.Tokens);
        var weight = 0;
        for (var i = 0; i < at.Length; i++)
            if (at[i] >= 0) weight += point.Tokens[i].Weight;
        var share = (double)weight / point.Weight;
        if (share < Share || at[0] < 0) return 0; // what the point is about has to be there
        // the sentence is read to the end of the clause the point stops in: "…, but few answer" after it is not about the point
        var text = sentence.Until(at.Max());
        // "does not support two-way traffic between any two" is not "does not support traffic between any two"
        if (Negations(text) > 0 && at.Max() - at[0] + 1 > at.Count(i => i >= 0)) return 0;
        if (Denies().IsMatch(sentence.Text) && !Denies().IsMatch(point.Text)) return 0; // "many think that …, which is wrong"
        if (Negations(point.Text) != Negations(text) || !Strict(point.Text).IsSubsetOf(Strict(text))) return 0;
        if (!point.Names.IsSubsetOf(sentence.Names) || Replaced(point, at, sentence)) return 0;
        foreach (var run in Left(point.Tokens, i => at[i] >= 0))
            if (Against(run, sentence, page)) return 0;
        return name is not null && Left(name.Tokens, _ => false).Any(run => !sentence.Has(run) && Against(run, sentence, page)) ? 0 : share;
    }

    /// <summary>
    /// A word of the point the sentence does not have in that place: a no when it stands elsewhere in the sentence (the order is another),
    /// when another sentence of the page has it (the point speaks of that), or when the sentence has its opposite.
    /// </summary>
    private static bool Against(string run, Said sentence, List<Said> page)
    {
        if (char.IsAsciiLetterUpper(run[0])) return !sentence.Has(run); // an abbreviation or a letter that names something (TCP, M-mode)
        if (run.Length == 1 && SearchTerms.IsCjk(run[0])) return Turning.Contains(run[0]);
        if (sentence.Has(run) || page.Any(s => s.Has(run))) return true;
        return SearchTerms.IsCjk(run[0]) ? run.Any(Turning.Contains) : Opposites(run).Any(sentence.Has);
    }

    /// <summary>Where the point has a word of its own, the sentence has another one: 算法示例 for 算法特征, "take more risks" for "take part".</summary>
    private static bool Replaced(Said point, int[] at, Said sentence)
    {
        for (var i = 0; i < at.Length; i++)
        {
            if (at[i] >= 0) continue;
            var (from, own) = (i, 0);
            for (; i < at.Length && at[i] < 0; i++) own += point.Tokens[i].Weight;
            var before = from > 0 ? at[from - 1] : -1;
            var after = i < at.Length ? at[i] : sentence.ClauseEnd(before);
            if (sentence.Tokens.Take(after).Skip(before + 1).Sum(t => t.Weight) >= Math.Min(own, WordWeight)) return true; // one character for one: 单核 for 多核
        }

        return false;
    }

    /// <summary>The parts of the point that were not matched: single words, and Chinese characters that stand together.</summary>
    private static IEnumerable<string> Left(IReadOnlyList<Token> tokens, Func<int, bool> matched)
    {
        var run = new StringBuilder();
        for (var i = 0; i < tokens.Count; i++)
        {
            var cjk = tokens[i].Weight == 1;
            if (!matched(i) && cjk) run.Append(tokens[i].Key);
            if (run.Length > 0 && (matched(i) || !cjk || i == tokens.Count - 1))
            {
                yield return run.ToString();
                run.Clear();
            }

            if (!matched(i) && !cjk) yield return tokens[i].Key;
        }
    }

    /// <summary>The longest common sequence by weight: for each token of the point the one of the sentence it goes with, or -1.</summary>
    private static int[] InOrder(IReadOnlyList<Token> a, IReadOnlyList<Token> b)
    {
        var best = new int[a.Count + 1, b.Count + 1];
        for (var i = a.Count - 1; i >= 0; i--)
            for (var j = b.Count - 1; j >= 0; j--)
                best[i, j] = a[i].Key == b[j].Key ? best[i + 1, j + 1] + a[i].Weight : Math.Max(best[i + 1, j], best[i, j + 1]);
        var at = Enumerable.Repeat(-1, a.Count).ToArray();
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            if (a[i].Key == b[j].Key) at[i++] = j++;
            else if (best[i + 1, j] > best[i, j + 1]) i++;
            else j++;
        }

        return at;
    }

    /// <summary>Whether the text says that something is not so.</summary>
    internal static bool Denied(string text) => Negations(Plain(text)) > 0;

    private static int Negations(string text) => Negation().Count(NotNegation().Replace(text, " "));

    private static HashSet<string> Strict(string text) => Classes.Where(c => c.Value.IsMatch(text)).Select(c => c.Key).ToHashSet();

    /// <summary>One word (or one Chinese character) that carries meaning, in the form it is compared by, and where it ends.</summary>
    private readonly record struct Token(string Key, int Weight, int End);

    /// <summary>A text taken apart once.</summary>
    private sealed class Said
    {
        private readonly HashSet<string> _keys;
        private readonly string _chinese;

        public Said(string source)
        {
            Source = source;
            Text = Plain(source);
            foreach (Match m in Piece().Matches(CountWord().Replace(Text, m => Digits[m.Value[0]])))
            {
                var end = m.Index + m.Length;
                var value = m.Value;
                if (SearchTerms.IsCjk(value[0]))
                {
                    if (!Particles.Contains(value[0])) Tokens.Add(new Token(value, 1, end));
                }
                else if (char.IsDigit(value[0]))
                {
                    var number = decimal.TryParse(value.Replace(",", string.Empty), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
                        ? n.ToString("0.############", CultureInfo.InvariantCulture) : value;
                    Names.Add(number);
                    Tokens.Add(new Token(number, WordWeight, end));
                }
                else if (NumberWords.TryGetValue(value.ToLowerInvariant(), out var spelled))
                {
                    Names.Add(spelled);
                    Tokens.Add(new Token(spelled, WordWeight, end));
                }
                else if (value.Length == 1 && !"aAiIsStT".Contains(value[0])) Names.Add(value);
                else if (Counts(value)) Tokens.Add(new Token(Key(value), WordWeight, end));
            }

            _keys = Tokens.Select(t => t.Key).ToHashSet(StringComparer.Ordinal);
            _chinese = string.Concat(Tokens.Where(t => t.Weight == 1).Select(t => t.Key));
            Weight = Tokens.Sum(t => t.Weight);
            Words = Tokens.Where(t => !char.IsDigit(t.Key[0])).Sum(t => t.Weight);
        }

        public string Source { get; }
        public string Text { get; }
        public List<Token> Tokens { get; } = [];

        /// <summary>The numbers and the single letters (the n of O(n)): what the point names, the sentence has to name.</summary>
        public HashSet<string> Names { get; } = new(StringComparer.Ordinal);
        public int Weight { get; }

        /// <summary>The weight without the numbers: a row of numbers says nothing.</summary>
        public int Words { get; }

        /// <summary>The text up to the end of the clause this token is in.</summary>
        public string Until(int token) => ClauseMark().Match(Text, Tokens[token].End) is { Success: true } mark ? Text[..mark.Index] : Text;

        /// <summary>How many of the tokens stand before the end of the clause this token is in.</summary>
        public int ClauseEnd(int token)
        {
            var end = Until(token).Length;
            return Tokens.Count(t => t.End <= end);
        }

        public bool Has(string run) => SearchTerms.IsCjk(run[0]) ? _chinese.Contains(run, StringComparison.Ordinal) : _keys.Contains(run);
    }

    // ---- words ------------------------------------------------------------------------------------------------------

    /// <summary>Words that carry no meaning of their own here, besides <see cref="SearchTerms.IsStop"/>; the strict and the negating ones
    /// are looked at apart.</summary>
    private static readonly HashSet<string> Small = new(StringComparer.Ordinal)
    {
        "they", "them", "their", "theirs", "he", "she", "his", "her", "him", "us", "ours", "been", "being", "am", "has", "have", "had", "having",
        "will", "would", "shall", "should", "may", "might", "must", "also", "such", "thus", "hence", "therefore", "however", "but", "yet",
        "not", "no", "nor", "never", "without", "cannot", "only", "just", "all", "every", "each", "always", "one", "ones", "here", "etc", "very",
        "called", "known", "means", "mean", "refers", "refer", "some", "other", "own", "while", "because", "since", "through", "within", "upon",
        "one's", "itself", "themselves", "whether", "both", "more", "using", "used", "use", "uses", "via", "eg", "ie", "s", "t",
    };

    /// <summary>"More" and "used" say little, but these small Chinese ones too; negations and 只 / 都 / 必须 are looked at apart.</summary>
    private const string Particles = "的了是在和与及或也就都而把被对从到于之其这那个种些让会能可以将为由所则即且并着过得地你我他它们不没无非未只仅";

    private static bool Counts(string word)
    {
        var w = word.ToLowerInvariant();
        return !SearchTerms.IsStop(w) && !Small.Contains(w) && (word.Length > 2 || word.All(char.IsUpper));
    }

    /// <summary>The form a word is compared by: British spelling as American, no plural, no -ing, -ed or final e.</summary>
    private static string Key(string word)
    {
        if (word.All(char.IsUpper)) return word;
        if (word.Length > 2 && word[^1] == 's' && word[..^1].All(char.IsUpper)) return word[..^1]; // APIs
        var w = word.ToLowerInvariant();
        if (SpellingVariants.Other(w) is { } other && string.CompareOrdinal(other, w) < 0) w = other.ToLowerInvariant();
        w = SearchTerms.Stem(w);
        if (w.Length > 5 && w.EndsWith("ing", StringComparison.Ordinal)) w = w[..^3];
        else if (w.Length > 4 && w.EndsWith("ed", StringComparison.Ordinal)) w = w[..^2];
        if (w.Length > 3 && w[^1] == w[^2] && w[^1] is not ('s' or 'l' or 'e')) w = w[..^1];
        return w.Length > 3 && w[^1] == 'e' ? w[..^1] : w;
    }

    private static readonly Dictionary<string, string> NumberWords = new(StringComparer.Ordinal)
    {
        ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9", ["ten"] = "10",
        ["eleven"] = "11", ["twelve"] = "12", ["twice"] = "2", ["double"] = "2",
    };

    private static readonly Dictionary<char, string> Digits = new()
        { ['两'] = "2", ['二'] = "2", ['三'] = "3", ['四'] = "4", ['五'] = "5", ['六'] = "6", ['七'] = "7", ['八'] = "8", ['九'] = "9" };

    /// <summary>A claim about all, about only one, or about what has to be: the sentence has to make it too.</summary>
    private static readonly Dictionary<string, Regex> Classes = new()
    {
        ["all"] = new(@"\b(?:all|every|each|any|always|both|entire|whole)\b|所有|全部|每|任何|总是|一切|都", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ["only"] = new(@"\b(?:only|solely|just|sole|exactly|alone|exclusively)\b|只|仅|唯一|恰好", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        ["must"] = new(@"\b(?:must|shall|required?|requires|needs?|ha(?:s|ve) to|should)\b|必须|一定|务必|必需|需要|应当?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
    };

    /// <summary>Characters that turn a Chinese statement round when they differ.</summary>
    private const string Turning = "先后新旧高低增减大小多少前上下入出有加内外左右升降快慢早晚最同异正反真假长短强弱始终开关二两三四五六七八九十百千万亿";

    private static readonly string[][] Pairs =
    [
        ["first", "last"], ["newest", "oldest"], ["new", "old"], ["newer", "older"], ["latest", "earliest"], ["before", "after"], ["high", "low"], ["higher", "lower"],
        ["highest", "lowest"], ["more", "less"], ["more", "fewer"], ["most", "least"], ["maximum", "minimum"], ["max", "min"], ["maximize", "minimize"],
        ["increase", "decrease"], ["increase", "reduce"], ["increase", "lower"], ["rise", "fall"], ["grow", "shrink"], ["large", "small"], ["larger", "smaller"],
        ["largest", "smallest"], ["big", "small"], ["long", "short"], ["longer", "shorter"], ["fast", "slow"], ["faster", "slower"], ["early", "late"],
        ["top", "bottom"], ["left", "right"], ["up", "down"], ["upper", "lower"], ["inside", "outside"], ["internal", "external"], ["input", "output"],
        ["read", "write"], ["add", "remove"], ["insert", "delete"], ["push", "pop"], ["open", "close"], ["start", "end"], ["begin", "end"], ["enable", "disable"],
        ["allow", "prevent"], ["accept", "reject"], ["true", "false"], ["positive", "negative"], ["strong", "weak"], ["stronger", "weaker"], ["easy", "difficult"],
        ["easy", "hard"], ["cheap", "expensive"], ["best", "worst"], ["better", "worse"], ["good", "bad"], ["same", "different"], ["public", "private"],
        ["static", "dynamic"], ["local", "global"], ["single", "multiple"], ["send", "receive"], ["sender", "receiver"], ["parent", "child"], ["cause", "effect"],
        ["advantage", "disadvantage"], ["buy", "sell"], ["demand", "supply"], ["import", "export"], ["rich", "poor"], ["hot", "cold"], ["wide", "narrow"],
        ["direct", "indirect"], ["ascending", "descending"], ["acid", "base"], ["often", "rarely"], ["always", "sometimes"], ["encrypt", "decrypt"], ["load", "store"],
    ];

    private static readonly ILookup<string, string> Turned =
        Pairs.SelectMany(p => new[] { (Key(p[0]), Key(p[1])), (Key(p[1]), Key(p[0])) }).ToLookup(p => p.Item1, p => p.Item2, StringComparer.Ordinal);

    private static readonly string[] Prefixes = ["un", "in", "im", "ir", "il", "non", "dis", "a"];

    private static IEnumerable<string> Opposites(string key) =>
        Turned[key].Concat(Prefixes.Select(p => p + key)).Concat(Prefixes.Where(p => key.Length > p.Length + 3 && key.StartsWith(p, StringComparison.Ordinal)).Select(p => key[p.Length..]));

    // ---- text -------------------------------------------------------------------------------------------------------

    /// <summary>As <see cref="ReaderEvidence.Normalize"/>, with the case kept and without the marks a model puts around words.</summary>
    private static string Plain(string? text)
    {
        var t = (text ?? string.Empty).Replace("\u00AD", string.Empty).Normalize(NormalizationForm.FormKC).Replace('’', '\'').Replace('‘', '\'');
        t = LineHyphen().Replace(t, string.Empty);
        t = Marks().Replace(t, " ");
        return Spaces().Replace(t, " ").Trim();
    }

    [GeneratedRegex(@"[=<>≤≥≠≈∝→←⇒]")]
    private static partial Regex Operators();

    [GeneratedRegex(@"[,，;；。.](?!\d)")]
    private static partial Regex ClauseMark();

    [GeneratedRegex(@"[?？]\s*$")]
    private static partial Regex Question();

    [GeneratedRegex(@"^(?<name>[^:：.。!！]{2,60})[:：]\s*(?=\S)")]
    private static partial Regex Named();

    [GeneratedRegex(@"\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?|[A-Za-zÀ-ÖØ-öø-ɏ][A-Za-zÀ-ÖØ-öø-ɏ0-9]*(?:'[a-z]+)?|[一-鿿]")]
    private static partial Regex Piece();

    [GeneratedRegex(@"(?<![一二两三四五六七八九十百千万])[两二三四五六七八九](?=[个种类步层条次章项阶大部位级点件倍年月天周])")]
    private static partial Regex CountWord();

    [GeneratedRegex(@"\b(?:not|no|never|without|cannot|neither|nor|none|nothing|nobody|hardly|rarely|seldom|unable|impossible|false|wrong|incorrect|mistake|mistakenly|misconception|myth|unlike|instead)\b|n't\b|[不没无非未勿别禁误错]",
        RegexOptions.IgnoreCase)]
    private static partial Regex Negation();

    /// <summary>The sentence says that what it repeats is not so.</summary>
    [GeneratedRegex(@"\b(?:wrong|false|incorrect|untrue|not true|not the case|mistake\w*|misconceptions?|myths?|fallacy)\b|误以为|误认为|误区|误解|是错的|不对|不成立|其实不|并不是", RegexOptions.IgnoreCase)]
    private static partial Regex Denies();

    [GeneratedRegex(@"\bnot (?:only|just)\b|不同|不断|不仅|不但|不过|不管|不论|无论|非常|除非|未来|无线|无穷|别的|(?<=[区差级类分识个特性判鉴辨])别|误差|错误率", RegexOptions.IgnoreCase)]
    private static partial Regex NotNegation();

    [GeneratedRegex(@"(?<=\p{L})-[ \t]*\r?\n\s*(?=\p{L})")]
    private static partial Regex LineHyphen();

    [GeneratedRegex(@"[*_`#""“”]+")]
    private static partial Regex Marks();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
