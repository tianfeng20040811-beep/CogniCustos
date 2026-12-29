using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 47, 3-1 R3, added after the fill-in trial (2026-12-24): what a sentence is about, when it is a term. Few lecture sentences use
/// the words of a definition ("is defined as"), many say what a thing is or does: "A deadlock is a situation in which …", "Starvation
/// occurs when …", 「聚集索引决定了……」. The thing they open with is what a student should be able to name. Rules only: how the sentence is
/// built, and the page's headings; no list of terms.
/// </summary>
public static partial class PracticeMaker
{
    /// <summary>
    /// The term a sentence opens with and explains, as written, or null. A single word is taken only when something shows it is a term:
    /// "a/an" with "is a …", a heading of the page, a word formed like a concept ("starvation", "refactoring"), or one the page also
    /// writes in small letters ("Peek returns the top item": an operation; "Tom" is only ever a name).
    /// </summary>
    /// <param name="headings">The page's headings in <see cref="DefinitionSentences.Form"/>.</param>
    /// <param name="small">The words the page writes in small letters.</param>
    public static string? Subject(string sentence, IReadOnlyCollection<string>? headings = null, IReadOnlySet<string>? small = null)
    {
        if (ZhSubject().Match(sentence) is { Success: true } zh)
        {
            var name = WithoutHelpers(zh.Groups["t"].Value);
            return ZhNotATerm().IsMatch(name) || Cut().IsMatch(name) ? null : name;
        }

        if (EnSubject().Match(sentence) is not { Success: true } m) return null;
        // "McCabe's cyclomatic complexity": the name to know is the last part; "Banker's algorithm" needs all of it
        var whole = Regex.Replace(WithoutHelpers(m.Groups["t"].Value), @"^[A-Z][A-Za-z-]*['’]s\s+(?=\S+\s)", string.Empty);
        var (term, article, isA) = (whole, m.Groups["a"].Value.ToLowerInvariant(), m.Groups["is"].Success);
        var words = term.Split(' ');
        if (NotATerm().IsMatch(term)) return null;
        if (InHeadings()) return term;
        // several words, the later ones in lower case: a common name ("page table"), not a person or a title
        if (words.Length > 1) return words.Skip(1).All(w => char.IsLower(w[0])) ? term : null;
        if (isA && article is "a" or "an") return term;
        return article.Length == 0 && (Concept().IsMatch(term) || small?.Contains(term.ToLowerInvariant()) == true) ? term : null;

        bool InHeadings()
        {
            var form = DefinitionSentences.Form(term);
            return headings?.Any(h => h == form || (" " + h + " ").Contains(" " + form + " ", StringComparison.Ordinal)) == true;
        }
    }

    /// <summary>The term alone: "negative feedback greatly" (reduces …) and 「机会成本必须」（是指……） hold a word that goes with the verb.</summary>
    internal static string WithoutHelpers(string term) => Helpers().Replace(Opener().Replace(term, string.Empty), string.Empty) is { Length: > 1 } bare ? bare : term;

    // 「简单来说长鞭效应就是指……」
    [GeneratedRegex(@"^(?:terms?|words?|verbs?|nouns?|names?|phrases?|expressions?)\s+(?=\S)|^[^，。]{0,8}(?:常[用见]的|典型的|著名的|主要的?|重要的)是|^(?:(?:简单|总的|一般|具体|通俗|大体)[来地上而]?[说讲言]|(?:换句话|也就是)说|换言之|简言之|所谓的?|因此|所以|此外|另外|其实|事实上|实际上|目前|通常|例如|比如)[，,]?\s*(?=.{2})")]
    private static partial Regex Opener();

    [GeneratedRegex(@"(?:\s+(?!(?:family|supply|assembly|anomaly|monopoly|reply|ally|butterfly)\b)[a-z]{3,}ly)+$|(?<=[一-鿿A-Za-z0-9]{2})(?:必须|可以|应该|本身|只|仅|往往|一般|通常|常常|经常|一定|主要|不仅|其实|实际上|就|也|都|才)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Helpers();

    // 「广泛使|用于房屋……」, 「多种纤维被|用于……」, 「弹簧系统这|种……」
    [GeneratedRegex(@"(?:[使被应可常多能会将把这那适作通]|起初|最初|当时|后来|现在|当初)$|^(?:广泛|大量|多种|各种|许多|很多|大部分|有些|一些|某些)")]
    private static partial Regex Cut();

    /// <summary>A Chinese name without a piece of the sentence before it (a verb, a preposition, 了, 的, 和).</summary>
    private static bool IsBareName(string name) => !ZhNotATerm().IsMatch(name) && !SentencePiece().IsMatch(name);

    [GeneratedRegex(@"^(?:于|以|由|向|将|让|使|会|能|要|再|又|并|及|其中|通过|根据|依据|按照?|经过|包括|例如|比如|对于|关于|每|一个|这个|几乎|大多|多数)|(?:形成|转化|配备|变成|成为|产生|得到|使用|采用|利用|叫做|称为|进行|提供|分为|分成)")]
    private static partial Regex SentencePiece();

    /// <summary>Lines without an end mark and of at most eight words: what the page is about.</summary>
    internal static List<string> Headings(string? pageText) => Lines(pageText)
        .Where(l => !Regex.IsMatch(l, @"[.!?。！？;；,，:：]$") && (EvidencePick.IsChinese(l) ? l.Length <= 20 : l.Split(' ').Length <= 8))
        .Select(DefinitionSentences.Form).Where(f => f.Length > 0).ToList();

    /// <summary>The words a page writes in small letters somewhere.</summary>
    private static HashSet<string> SmallWords(string? pageText) =>
        Regex.Matches(pageText ?? string.Empty, @"(?<![\w'’-])[a-z][a-z'’-]{2,}").Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// A sentence about the course and not about its subject: what the project counts for, what to read before the tutorial, when the exam
    /// is. Nobody practises those.
    /// </summary>
    internal static bool AboutCourse(string sentence) => Course().IsMatch(sentence);

    [GeneratedRegex(@"\bfinal\s+grades?\b|\btotal\s+marks?\b|[%％]\s+of\s+(?:the|your)\s+(?:final\s+|overall\s+|total\s+|course\s+)?(?:grades?|marks?|scores?)\b|\bcoursework\b|\btutorials?\b|\blecturers?\b|\btextbooks?\b|\boffice\s+hours?\b|\b(?:is|are)\s+due\b(?!\s+to\b)|\bdue\s+(?:in|on|by)\b|\bhand(?:ed)?\s+in\b|\bsubmit\s+(?:your|the)\b|\bexam(?:s|ination|inations)?\b|\bmid-?\s?terms?\b|\bquiz(?:zes)?\b|\bthis\s+(?:course|lecture)\b|\bend\s+of\s+(?:this|the)\s+(?:lecture|lesson|chapter|unit)\b|\bweek\s+\d+\b|总成绩|总分|平时分|占分|学分|(?:交|写|做|改|布置|课后|小组|个人)[^，。；]{0,4}作业|作业(?:占|截止|要求)|课本|教材|老师|助教|辅导课|考试|期中|期末|小测|第\s*\d+\s*周|交报告|这门课|本课程|这节课|本节课|上课|下课", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Course();

    // the opening: an article or none, one to four words, then the verb of a sentence that says what a thing is or does. The
    // longest name wins ("a process control block stores"), so only verb forms in -s count: in "testing derives test cases" the word "test" is none
    [GeneratedRegex(@"^(?:(?<a>an?|the)\s+)?(?<t>(?!(?:an?|the|this|that|these|those|which|who|when|where|while|if|is|are|was|were|be|has|have|had|can|could|may|might|must|should|will|would|not|do|does|did|to|also|and|or|but|its?|their|each|every|all|both|often|usually|always|generally|typically|only)\b)[A-Za-z][A-Za-z0-9'’-]*(?:\s+(?!(?:an?|the|this|that|these|those|which|who|when|where|while|if|is|are|was|were|be|has|have|had|can|could|may|might|must|should|will|would|not|do|does|did|to|also|and|or|but|its?|their|each|every|all|both|often|usually|always|generally|typically|only)\b)[A-Za-z][A-Za-z0-9'’-]*){0,3})(?:\s*\([^()]{2,30}\))?\s+(?:(?:also|often|usually|always|generally|typically|only)\s+)?(?:(?<is>is|are)\s+(?:an?|the)\s+(?!(?:same|most|best|main|only|first|second|last|next|more|good|bad|better|right|wrong)\b(?!-))|(?:is|are)\s+(?:used\s+(?:to|for|by|in|when)|responsible\s+for|made\s+up\s+of|based\s+on|caused\s+by|measured\s+(?:by|in)|carried\s+out\s+by)\s|(?:means|occurs|happens|consists\s+of|refers\s+to|describes|represents|defines|specifies|maps|holds|stores|keeps|saves|records|lets|allows|enables|prevents|avoids|ensures|guarantees|protects|hides|separates|divides|splits|combines|joins|links|connects|translates|converts|compiles|replaces|removes|reduces|increases|raises|lowers|improves|adds|gives|takes|puts|moves|sends|receives|checks|tests|verifies|measures|counts|compares|chooses|selects|sorts|searches|looks\s+for|organi[sz]es|controls|manages|schedules|assigns|shows|models|derives|produces|creates|builds|runs|starts|ends|covers|deals\s+with|returns|uses|serves|inserts|deletes|reads|writes|loads|visits|finds|calculates|computes|provides|contains|includes|supports|requires|binds|shares|explains|determines|decides|leads\s+to)\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnSubject();

    // words that point, people of the course, and names too wide to be asked for
    [GeneratedRegex(@"\b(?:measure|type|kind|example|part|form|result|number|amount|set|way|use|cause|aim|goal|purpose|role|idea|method|name|case|basis|effect|advantage|disadvantage|benefit|problem|definition|difference|relationship|concept|branch)s?\s+of\b|^(?:this|that|these|those|it|he|she|they|we|you|i|there|here|which|what|who|one|some|all|both|each|every|many|most|few|several|other|another|such|no|not|if|when|while|because|although|as|in|on|at|by|for|from|with|to|of|and|or|but|so|then|than|its|their|his|her|our|my|your)\b|\b(?:and|or|but|that|which|who|when|if|is|are|was|were|be|been|has|have|had|can|could|may|might|must|should|will|would|not|do|does|did|to|also)\b|^(?:students?|people|persons?|users?|developers?|programmers?|teams?|groups?|members?|authors?|companies|company|managers?|engineers?|customers?|clients?|system|systems|program|programs|computer|computers|software|figure|table|diagram|example|slide|page|section|chapter|lecture|course|project|report|result|results|answer|question|problem|thing|things|way|ways|step|steps|part|parts|point|points|case|cases|time|number|value|word|words|picture|image|following|above|below|next|previous|first|second|third|last|main|same)$|\b(?:project|report|course|lecture|slide|chapter|section|figure)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotATerm();

    [GeneratedRegex(@"(?:ing|tion|sion|ity|ment|ness|ism|ance|ence|ancy|ency|ship|graphy|logy|sis)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Concept();

    [GeneratedRegex(@"^(?<t>[一-鿿A-Za-z0-9+#-]{2,14}?)\s*(?:（[^（）]{1,30}）|\([^()]{1,30}\))?\s*(?:也|通常|一般|主要)?\s*(?:是一[种组类个项段套条份次]|是由|是用来|用来|用于|决定了?(?![，。；、])|负责|指的是|由[^，。]{2,12}组成)")]
    private static partial Regex ZhSubject();

    [GeneratedRegex(@"^(?:这|那|它|他|她|我|你|其|该|此|每|各|某|有|如|当|因|所|但|而|在|从|把|被|对|用|为|不|没|很|也|就|还|只|都|如果|虽然|因为|所以|可以|应该|需要|老师|学生|同学|程序员|用户|作者|图|表\d)|[的了是在和与或就都也还]|^(?:系统|程序|电脑|软件|计算机|问题|方法|结果|例子|内容|部分|步骤|时候)$")]
    private static partial Regex ZhNotATerm();
}
