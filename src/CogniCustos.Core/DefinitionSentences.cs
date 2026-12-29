using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One sentence that says what a term means, and the term, both as they stand in the material.</summary>
public sealed record DefinitionSentence(string Term, string Sentence);

/// <summary>
/// Design 46, 2-4 R4: which sentences of a material define a term. Rules only, no model: English "is defined as", "is called" (also
/// "is known as", "is referred to as", "is termed"), "refers to" and, for a term the glossary or the index already has, "is a/an … that/which"; Chinese 「……是指」「所谓……就是」「……称为」.
/// The practice questions (design 47, 3-1 R3) and the term book (design 46, 2-4) read the same rule.
/// </summary>
public static partial class DefinitionSentences
{
    /// <summary>R4: at most this many sentences for one term.</summary>
    public const int PerTerm = 3;

    /// <summary>A term is a name, not a clause: at most this many English words, or Chinese characters.</summary>
    public const int MaxWords = 6, MaxCharacters = 14;

    /// <summary>
    /// The term this sentence defines, or null. <paramref name="known"/>: the glossary's and the index's terms in
    /// <see cref="Form"/>; without them "is a … that" is not a definition ("Tom is a student who …").
    /// </summary>
    public static DefinitionSentence? Of(string? sentence, IReadOnlySet<string>? known = null)
    {
        var s = Regex.Replace(sentence ?? string.Empty, @"\s+", " ").Trim();
        if (s.Length == 0 || s.EndsWith('?') || s.EndsWith('？')) return null;
        var term = English(s, known) ?? Chinese(s);
        return term is null ? null : new DefinitionSentence(term, s);
    }

    /// <summary>Every definition among the sentences, in their order, at most <see cref="PerTerm"/> for a term (R4, R5).</summary>
    public static IReadOnlyList<DefinitionSentence> In(IEnumerable<string> sentences, IReadOnlySet<string>? known = null)
    {
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        var list = new List<DefinitionSentence>();
        foreach (var sentence in sentences)
        {
            if (Of(sentence, known) is not { } found) continue;
            var form = Form(found.Term);
            var n = count.GetValueOrDefault(form);
            if (n >= PerTerm) continue;
            count[form] = n + 1;
            list.Add(found);
        }

        return list;
    }

    /// <summary>
    /// R5: one form for a term however it is written: lower case, plain plural off, the American spelling's partner folded in
    /// (the two spellings give the same form), hyphens as spaces, full-width letters as half-width.
    /// </summary>
    public static string Form(string? term)
    {
        var text = (term ?? string.Empty).Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant();
        return string.Join(' ', Token().Matches(text).Select(m =>
        {
            var word = m.Value;
            // the alphabetically first of the two spellings stands for both
            if (SpellingVariants.Other(word) is { } other && string.CompareOrdinal(other, word) < 0) word = other;
            word = SearchTerms.Stem(word);
            return SpellingVariants.Other(word) is { } root && string.CompareOrdinal(root, word) < 0 ? root : word;
        }));
    }

    private static string? English(string s, IReadOnlySet<string>? known)
    {
        if (DefinedAs().Match(s) is { Success: true } defined) return Head(defined.Groups["t"].Value);
        if (Called().Match(s) is { Success: true } called) return Name(called.Groups["t"].Value);
        // "The report refers to three interviews": one plain noun after "the" points at a thing, it is not a term being explained
        if (RefersTo().Match(s) is { Success: true } refers)
            return Regex.IsMatch(refers.Groups["t"].Value.Trim(), @"^(?:the|this|that|his|her|their|our|my|its)\s+\w+$", RegexOptions.IgnoreCase) || Points(refers.Groups["t"].Value) ? null : Head(refers.Groups["t"].Value);
        if (known is { Count: > 0 } && (IsAThat().Match(s) is { Success: true } a && !Praises().IsMatch(a.Groups["g"].Value) ? a : IsTheActOf().Match(s)) is { Success: true } isA
            && !Points(isA.Groups["t"].Value) && Head(isA.Groups["t"].Value) is { } head && known.Contains(Form(head)))
            return head;
        return null;
    }

    /// <summary>"This type of innovation refers to …", "What term refers to …?": what is meant stands in another sentence, or is asked for.</summary>
    private static bool Points(string subject) => PointsAway().IsMatch(subject[(subject.LastIndexOf(',') + 1)..].TrimStart());

    private static string? Chinese(string s)
    {
        if (SoCalled().Match(s) is { Success: true } so) return ZhTerm(so.Groups["t"].Value);
        if (Means().Match(s) is { Success: true } means) return ZhTerm(means.Groups["t"].Value);
        return Named().Match(s) is { Success: true } named && !ZhNoName().IsMatch(named.Groups["t"].Value) ? ZhTerm(named.Groups["t"].Value) : null;
    }

    /// <summary>
    /// What stands before the verb, as a term: the clause it opens with is dropped ("In UML, an actor"), the article and the
    /// brackets too. Null for a pronoun or a pointer ("this", "the figure", "section 3"), which define nothing.
    /// </summary>
    private static string? Head(string subject)
    {
        var text = Brackets().Replace(subject, " ");
        var comma = text.LastIndexOf(',');
        if (comma >= 0) text = text[(comma + 1)..];
        return Name(text);
    }

    private static string? Name(string text)
    {
        var term = Article().Replace(Quotes().Replace(Brackets().Replace(text, " "), string.Empty).Trim(), string.Empty);
        term = ConceptOf().Replace(term, string.Empty);
        term = Regex.Replace(term, @"\s+", " ").Trim(' ', '"', '\'', '“', '”', '‘', '’', '*', '_', '.', ',', ';', ':');
        term = Adverb().Replace(term, string.Empty).Trim();
        if (term.Length < 2 || !term.Any(char.IsLetter)) return null;
        var words = term.Split(' ');
        return words.Length > MaxWords || Pointer().IsMatch(term) || Clause().IsMatch(term) || Unfinished().IsMatch(term) ? null : term;
    }

    private static string? ZhTerm(string text)
    {
        var term = Brackets().Replace(text, string.Empty).Trim();
        term = ZhOpening().Replace(term, string.Empty).Trim(' ', '「', '」', '“', '”', '"', '《', '》', '：', ':', '，', ',');
        var length = term.Count(c => !char.IsWhiteSpace(c));
        // a Latin name in a Chinese sentence is counted in words
        var tooLong = term.Any(SearchTerms.IsCjk) ? length > MaxCharacters : term.Split(' ').Length > MaxWords;
        return length < 2 || tooLong || ZhPointer().IsMatch(term) ? null : term;
    }

    /// <summary>
    /// Names written together with their short form: "Unified Modeling Language (UML)", "UML (Unified Modeling Language)",
    /// 「统一建模语言（UML）」. Each gives the pair; either one may be asked for and typed (design 46 R5, design 47 R13).
    /// </summary>
    public static IReadOnlyList<(string Full, string Short)> Pairs(string? text)
    {
        var pairs = new List<(string, string)>();
        void Add(string full, string brief)
        {
            if (!pairs.Contains((full, brief))) pairs.Add((full, brief));
        }

        foreach (Match m in ShortInBrackets().Matches(text ?? string.Empty))
        {
            var brief = m.Groups["s"].Value;
            var before = m.Groups["b"].Value;
            if (before.Length > 0 && SearchTerms.IsCjk(before[^1]))
            {
                // Chinese has no word breaks: the name is what stands between the last mark and the bracket, when short enough
                var name = Regex.Match(before, @"[一-鿿]{2,14}$").Value;
                if (name.Length >= 2 && ZhTerm(name) is { } term) Add(term, brief);
                continue;
            }

            // as many words back as the short form has letters, small words not counted
            var words = Regex.Split(before.Trim(), @"\s+");
            var letters = brief.TrimEnd('s').ToLowerInvariant();
            for (var take = 2; take <= Math.Min(words.Length, letters.Length + 3); take++)
            {
                var tail = words[^take..];
                if (Initials(tail) != letters) continue;
                Add(string.Join(' ', tail), brief);
                break;
            }
        }

        foreach (Match m in FullInBrackets().Matches(text ?? string.Empty))
            if (Initials(Regex.Split(m.Groups["f"].Value.Trim(), @"\s+")) == m.Groups["s"].Value.TrimEnd('s').ToLowerInvariant())
                Add(m.Groups["f"].Value.Trim(), m.Groups["s"].Value);

        return pairs;
    }

    private static string Initials(IEnumerable<string> words) => string.Concat(words
        .SelectMany(w => w.Split('-', '/')).Select(w => w.Trim('"', '“', '”', '(', ')', ','))
        .Where(w => w.Length > 0 && !(w.Length <= 3 && w.ToLowerInvariant() is "of" or "and" or "the" or "for" or "to" or "in" or "a" or "an"))
        .Select(w => char.ToLowerInvariant(w[0])));

    [GeneratedRegex(@"^(?<t>(?:[^.;:]|\.(?=\d)){2,90}?)\s+(?:is|are|was|can be|may be|could be)\s+(?:formally |usually |often |generally |commonly |also )?defined\s+as\b(?!\s+(?:follows|above|below|before|shown)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex DefinedAs();

    // "is called twice", "is called by the server": a call, not a name
    [GeneratedRegex(@"\b(?:is|are|was)\s+(?:also |often |usually |commonly |generally |sometimes )?(?:called|known as|referred to as|termed)\s+(?!(?:by|when|once|twice|in|on|from|after|before|with|for|to|at|every|each|again|only|if|automatically|recursively|directly|here|there|back|out|off|upon|during|while|until|as|and|or|but|first|last|again)\b)(?<t>(?:[^.,;:()（）]|\.(?=\d)){2,60}?)(?=\s*(?:[,;:()（）]|\.(?!\d)|$|\b(?:and|which|that|because|when|where|while|if|so|in|by|for|or|since|although|but|with|as)\b))", RegexOptions.IgnoreCase)]
    private static partial Regex Called();

    [GeneratedRegex(@"^(?<t>(?:[^.;:]|\.(?=\d)){2,90}?)\s+(?:refers|refer)\s+to\b", RegexOptions.IgnoreCase)]
    private static partial Regex RefersTo();

    // "a stack is a list that …": the kind of thing (at most sixteen words) and what sets it apart. "Security is a priority because …" says how
    // something is, not what it is
    [GeneratedRegex(@"^(?<t>(?:[^.;:]|\.(?=\d)){2,60}?)\s+(?:is|are)\s+(?:also\s+)?(?:an?|the|any|those)\s+(?<g>[\w'’+-]+(?:,?\s+[\w'’+/-]+){0,15}?)(?:,?\s+that|\s+(?:which|who|whose|where|with\s+the\s+property\s+that))\s", RegexOptions.IgnoreCase)]
    private static partial Regex IsAThat();

    [GeneratedRegex(@"^(?<t>(?:[^.;:]|\.(?=\d)){2,60}?)\s+(?:is|are)\s+(?:an?|the)\s+(?:\w+\s+)?(?:process|practice|act|activity|method|technique|art|science|study|ability|measure|set|collection|use)\s+(?:of|for|to)\s", RegexOptions.IgnoreCase)]
    private static partial Regex IsTheActOf();

    [GeneratedRegex(@"\b(?:example|priority|problem|challenge|concern|reason|issue|trend|aspect|driver|result|essential|important|critical|crucial|key|necessary|effective|next|rapidly|trade-off|popular|sizable|good|great|best|worst|because|how|as|so|if|but|has|have|is|are)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Praises();

    [GeneratedRegex(@"^(?:this|these|that|those|such|what|which)\s", RegexOptions.IgnoreCase)]
    private static partial Regex PointsAway();

    [GeneratedRegex(@"^(?:concept|idea|notion)s?\s+of\s+(?:an?\s+|the\s+)?", RegexOptions.IgnoreCase)]
    private static partial Regex ConceptOf();

    // "a term used to refer to": what stands before the verb is no name
    [GeneratedRegex(@"\s(?:to|of|by|in|on|at|and|or|with|for|from|as|than)$", RegexOptions.IgnoreCase)]
    private static partial Regex Unfinished();

    [GeneratedRegex(@"[""“”]")]
    private static partial Regex Quotes();

    [GeneratedRegex(@"[（(][^（）()]*[）)]|\s*\[\d[\d\s,–-]*\]")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"^(?:an?|the|this|these|its|their|so-called|term|word|phrase)\s+(?:term\s+|word\s+|phrase\s+)?", RegexOptions.IgnoreCase)]
    private static partial Regex Article();

    [GeneratedRegex(@"\s+(?:also|often|usually|commonly|generally|formally|simply|sometimes|here|itself|thus|therefore|then)$", RegexOptions.IgnoreCase)]
    private static partial Regex Adverb();

    // a pointer into the text, or a word that stands for something said before
    [GeneratedRegex(@"^(?:it|he|she|they|we|you|i|this|that|these|those|which|who|what|here|there|both|each|one|some|all|the following|following|(?:figure|table|section|chapter|page|slide|line|step|equation|appendix|arrow|letter|number|symbol|example|diagram above|former|latter|first|second|last|name|result|value|author|authors|student|students|lecturer|teacher|user)s?(?:\s+[\w.]{1,4})?)$", RegexOptions.IgnoreCase)]
    private static partial Regex Pointer();

    // a verb or a linking word inside: a clause, not a name
    [GeneratedRegex(@"\b(?:is|are|was|were|has|have|had|can|could|will|would|should|must|may|might|does|do|did|when|if|because|that|which|who|although|while)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Clause();

    [GeneratedRegex(@"所谓(?:的)?\s*(?<t>[^，。；：,;:！？]{2,24}?)\s*[，,]?\s*(?:就是(?!没|这样|那样|不(?:对|行|是|好))|是指(?![望示导出明定责挥标针数南向着给])|指的是)")]
    private static partial Regex SoCalled();

    [GeneratedRegex(@"(?:^|[，。；：,;:）)])\s*(?<t>[^，。；：,;:！？]{2,40}?)\s*(?:一般|通常)?是指(?![望示导出明定责挥标针数南向着给])")]
    private static partial Regex Means();

    [GeneratedRegex(@"(?<=[^，。；！？\s]{3}[，,]?\s*)(?<!把(?:它|他|她|这|那|其)[^，。]{0,3})称为\s*(?!什么|哪|何|谁)(?<t>「[^」]{2,24}」|“[^”]{2,24}”|[^，。；：,;:！？、（(]{2,24})")]
    private static partial Regex Named();

    // 「称为第二次讨论也可以」, 「称为自己的笔记」: no name follows
    [GeneratedRegex(@"^(?:第[一二三四五六七八九十\d]|自己|不(?:是|能|会|要))|的|可以|也")]
    private static partial Regex ZhNoName();

    [GeneratedRegex(@"^(?:其中|这里的?|我们说的?|通常所说的|在[^，]{1,12}(?:中|里)|本(?:章|节|课)(?:中|里)?的?|而|则|即)")]
    private static partial Regex ZhOpening();

    [GeneratedRegex(@"^(?:这|那|它|他|她|它们|他们|这个|那个|这些|那些|这里|那里|其中|前者|后者|上面|下面|上述|意思|前面|后面|上图|下图|图|表|这句话|这一步|这种说法|我|你|我们|你们|作者|老师|学生)(?:\s*\d+)?$|^(?:这|那|此|该)(?:个|种|些|类|句|段|步)?|说的$|(?:图|表)\s*\d+")]
    private static partial Regex ZhPointer();

    [GeneratedRegex(@"[a-z0-9]+(?:\+\+|#)?|[一-鿿]+")]
    private static partial Regex Token();

    [GeneratedRegex(@"(?<b>[^（）()\n。.，,;；:：]{2,80}?)\s*[（(]\s*(?<s>[A-Z][A-Z0-9]{1,7}s?)\s*[）)]")]
    private static partial Regex ShortInBrackets();

    [GeneratedRegex(@"\b(?<s>[A-Z][A-Z0-9]{1,7}s?)\s*[（(]\s*(?<f>[A-Za-z][A-Za-z-]+(?:\s+[A-Za-z][A-Za-z-]*){1,7})\s*[）)]")]
    private static partial Regex FullInBrackets();
}
