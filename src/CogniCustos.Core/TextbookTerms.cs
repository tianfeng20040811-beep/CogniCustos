using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One line of a textbook page as it is read; <paramref name="Bold"/>: how many characters at its start are bold.</summary>
public sealed record BookLine(string Text, int Bold = 0);

/// <summary>Design 46, 2-4: where a textbook's meaning of a word comes from. Glossary and sentence are the book's own words.</summary>
public enum BookTermSource { Glossary, Sentence, Index }

/// <param name="Word">The term as the book writes it, without an article.</param>
/// <param name="Keys">R5: what it is looked up by: endings and spelling aside, and an abbreviation next to it ("uml") as well.</param>
/// <param name="Meaning">The book's own words; for <see cref="BookTermSource.Index"/> the page numbers it prints.</param>
/// <param name="Page">The page of the file, from 1.</param>
public sealed record BookTerm(string Word, IReadOnlyList<string> Keys, string Meaning, int Page, BookTermSource Source);

/// <summary>
/// Design 46, 2-4 (R2 to R5): the terms of a textbook, taken from its glossary or key-terms pages, its index and its defining
/// sentences (<see cref="DefinitionSentences"/>) by fixed rules. No model takes part, and nothing is reworded.
/// </summary>
public static partial class TextbookTerms
{
    public const int MaxSentencesPerWord = 3;

    public static IReadOnlyList<BookTerm> Extract(IReadOnlyList<IReadOnlyList<BookLine>> pages)
    {
        // a book set with ligatures ("ﬁnd") and soft hyphens is read by its letters
        var clean = WithoutRunningLines(pages.Select(p => (IReadOnlyList<BookLine>)p.Select(Letters).ToList()).ToList());
        var glossary = new List<BookTerm>();
        var index = new List<BookTerm>();
        var special = new HashSet<int>();                 // pages that hold a list, not running text
        var mode = Mode.Body;
        for (var p = 0; p < clean.Count; p++)
        {
            var from = 0;
            var before = mode;
            for (var i = 0; i <= clean[p].Count; i++)
            {
                var heading = i < clean[p].Count ? HeadingOf(clean[p][i]) : (Mode?)null;
                if (heading is null && i < clean[p].Count) continue;
                if (mode != Mode.Body && i > from)
                {
                    var part = clean[p].GetRange(from, i - from);
                    var found = mode == Mode.Glossary ? GlossaryLines(part, p + 1) : IndexLines(part, p + 1);
                    // "连续几页都算": a page in a row that has no list is the end of it, even without a heading
                    if (found.Count < 2 && before == mode && from == 0) mode = Mode.Body;
                    else
                    {
                        (mode == Mode.Glossary ? glossary : index).AddRange(found);
                        special.Add(p);
                    }
                }

                if (heading is not { } next) continue;
                mode = next;
                from = i + 1;
            }
        }

        var known = glossary.Concat(index).SelectMany(t => t.Keys).ToHashSet(StringComparer.Ordinal); // R4: "is a … that" is for these only
        var sentences = new List<BookTerm>();
        for (var p = 0; p < clean.Count; p++)
            if (!special.Contains(p)) sentences.AddRange(Defining(Sentences(clean[p]), p + 1, known));

        // R4: the glossary first, and at most three places for one word
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        var kept = new List<BookTerm>();
        foreach (var t in glossary.Concat(sentences))
        {
            var n = count.GetValueOrDefault(t.Keys[0]);
            if (n >= MaxSentencesPerWord || kept.Any(k => k.Keys[0] == t.Keys[0] && k.Meaning == t.Meaning)) continue;
            count[t.Keys[0]] = n + 1;
            kept.Add(t);
        }

        return [.. kept, .. index.DistinctBy(t => t.Keys[0])];
    }

    /// <summary>The pages of a file as lines; <paramref name="bold"/>: for each page, how much of each line's start is bold, when the
    /// file says (a PDF). A page read from its picture has other lines than that, so it is taken without.</summary>
    public static IReadOnlyList<IReadOnlyList<BookLine>> Lines(IReadOnlyList<string> pages, IReadOnlyList<IReadOnlyList<int>>? bold = null) =>
        pages.Select((page, p) =>
        {
            var lines = page.Replace("\r", string.Empty).Split('\n');
            var starts = bold is not null && p < bold.Count && bold[p].Count == lines.Length ? bold[p] : null;
            return (IReadOnlyList<BookLine>)lines.Select((l, i) => new BookLine(l, starts?[i] ?? 0)).ToList();
        }).ToList();

    private static BookLine Letters(BookLine line)
    {
        if (!line.Text.Any(c => c is >= '\uFB00' and <= '\uFB06' or '\u00AD')) return line;
        static string Plain(string s) => string.Concat(s.Select(c => c is >= '\uFB00' and <= '\uFB06' ? c.ToString().Normalize(NormalizationForm.FormKC) : c == '\u00AD' ? "-" : c.ToString()));
        return new BookLine(Plain(line.Text), Plain(line.Text[..Math.Min(line.Bold, line.Text.Length)]).Length);
    }

    // ---------- pages ----------

    private enum Mode { Body, Glossary, Index }

    /// <summary>A heading on a line of its own: which list begins under it, or <see cref="Mode.Body"/> when one ends.</summary>
    private static Mode? HeadingOf(BookLine line)
    {
        var t = Numbering().Replace(line.Text.Trim(), "").Trim();
        if (t.Length is 0 or > 60) return null;
        if (GlossaryHeading().IsMatch(t)) return Mode.Glossary;
        if (IndexHeading().IsMatch(t)) return Mode.Index;
        return OtherHeading().IsMatch(t) ? Mode.Body : null;
    }

    /// <summary>Page numbers and the running title: a first or last line that comes on many pages, digits aside.</summary>
    private static List<List<BookLine>> WithoutRunningLines(IReadOnlyList<IReadOnlyList<BookLine>> pages)
    {
        static string Bare(string s) => Digits().Replace(s, "").Trim();
        IEnumerable<int> Edge(IReadOnlyList<BookLine> page) => new[] { 0, 1, page.Count - 2, page.Count - 1 }.Where(i => i >= 0 && i < page.Count).Distinct();
        var often = pages.SelectMany(p => Edge(p).Select(i => Bare(p[i].Text)).Where(s => s.Length > 0).Distinct()).GroupBy(s => s, StringComparer.Ordinal)
            .Where(g => g.Count() >= 4).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        return pages.Select(p =>
        {
            var edge = Edge(p).ToHashSet();
            return p.Where((l, i) => l.Text.Trim().Length > 0 && !(edge.Contains(i) && (Bare(l.Text).Length == 0 || often.Contains(Bare(l.Text)) && HeadingOf(l) is null))).ToList();
        }).ToList();
    }

    // ---------- R2: a glossary ----------

    private static List<BookTerm> GlossaryLines(List<BookLine> lines, int page)
    {
        var found = new List<(string Word, StringBuilder Meaning)>();
        var bolded = lines.Count(l => l.Bold >= 2 && l.Bold < l.Text.Trim().Length) >= 3;   // then a wrapped line with a colon is not a new word
        for (var i = 0; i < lines.Count; i++)
        {
            var text = lines[i].Text.Trim();
            if (Start(i) is { } start)
            {
                found.Add((start.Word, new StringBuilder(start.Meaning)));
                continue;
            }

            if (found.Count > 0) Join(found[^1].Meaning, text);
        }

        return found.Select(f => Term(f.Word, f.Meaning.ToString().Trim(), page, BookTermSource.Glossary)).OfType<BookTerm>()
            .Where(t => t.Meaning.Length >= 4).ToList();

        (string Word, string Meaning)? Start(int i)
        {
            var text = lines[i].Text.Trim();
            var bold = Math.Min(lines[i].Bold, text.Length);
            if (bold >= 2 && bold < text.Length && WordLike(text[..bold])) return (text[..bold], text[bold..].TrimStart(' ', ':', '：', '—', '–', '-'));
            if (bolded) return bold >= text.Length && WordLike(text) && i + 1 < lines.Count && lines[i + 1].Bold == 0 ? (text, string.Empty) : null;
            if (Separated().Match(text) is { Success: true } m && WordLike(m.Groups["w"].Value)) return (m.Groups["w"].Value, m.Groups["m"].Value);
            // the word alone on a line, its meaning under it
            var ended = found.Count == 0 || found[^1].Meaning.Length > 0 && Ends(found[^1].Meaning[^1]);
            var alone = ended && i + 1 < lines.Count && !Ends(text[^1]) && WordLike(text) && (bold == text.Length || Words(text) <= 5 && Upper(text));
            return alone ? (text, string.Empty) : null;
        }
    }

    private static bool Upper(string s) => s.Any(SearchTerms.IsCjk) ? s.Length <= 14 : char.IsUpper(s[0]);

    private static bool WordLike(string s)
    {
        var t = s.Trim();
        return t.Length >= 2 && t.Any(char.IsLetter) && (t.Any(SearchTerms.IsCjk) ? t.Length <= 24 : t.Length <= 70 && Words(t) <= 8) && !t.Contains("...", StringComparison.Ordinal);
    }

    // ---------- R3: an index ----------

    /// <summary>"Actor, 3, 15" and two or more on one line (a page in columns); the numbers are the ones the book prints.</summary>
    private static List<BookTerm> IndexLines(List<BookLine> lines, int page) =>
        lines.SelectMany(l => IndexEntry().Matches(l.Text).Select(m => Term(m.Groups["w"].Value, m.Groups["p"].Value, page, BookTermSource.Index)))
            .OfType<BookTerm>().Where(t => WordLike(t.Word)).ToList();

    // ---------- R4: defining sentences ----------

    /// <summary>The page's sentences; a heading (a short line all in bold, no mark at its end) belongs to none of them.</summary>
    private static List<string> Sentences(List<BookLine> lines)
    {
        var all = new StringBuilder();
        var found = new List<string>();
        void Cut()
        {
            found.AddRange(SentenceEnd().Split(all.ToString()).Select(s => Spaces().Replace(s, " ").Trim()).Where(s => s.Length is >= 6 and <= 400));
            all.Clear();
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var text = lines[i].Text.Trim();
            // bold words can fill a line in the middle of a sentence; then the line before does not end one
            var heading = lines[i].Bold >= text.Length && text.Length <= 90 && !Ends(text[^1]) && (all.Length == 0 || Ends(all[^1]) || lines[i - 1].Bold >= lines[i - 1].Text.Trim().Length);
            if (heading) Cut();
            else Join(all, text);
        }

        Cut();
        return found;
    }

    /// <summary>R4 by <see cref="DefinitionSentences"/>; "This is called sampling." takes the sentence before it along, which says what.</summary>
    private static IEnumerable<BookTerm> Defining(List<string> sentences, int page, HashSet<string> known)
    {
        for (var i = 0; i < sentences.Count; i++)
        {
            var s = sentences[i];
            // a list of terms in the text, "Veracity: The veracity dimension refers to …": the word is the one before the colon
            var label = Labelled().Match(s);
            if (DefinitionSentences.Of(label.Success ? s[label.Length..] : s, known) is not { } found) continue;
            var points = OnlyPoints().IsMatch(s);
            if (points && i == 0) continue;
            var meaning = points ? sentences[i - 1] + (s.Any(SearchTerms.IsCjk) ? "" : " ") + s : s;
            var word = label.Success && found.Term.Contains(label.Groups["w"].Value, StringComparison.OrdinalIgnoreCase)
                ? label.Groups["w"].Value : Context().Replace(found.Term, "");
            // "Unified Modeling Language (UML) is defined as …": the short form goes with the word
            if (Regex.Match(s, Regex.Escape(word) + @"\s*[(（]\s*(?<s>[A-Z][A-Za-z0-9]{0,8}[A-Z][A-Za-z0-9]?)\s*[)）]", RegexOptions.IgnoreCase) is { Success: true } brief
                && brief.Groups["s"].Value.Count(char.IsUpper) > 1) word += " (" + brief.Groups["s"].Value + ")";
            if (Term(word, meaning, page, BookTermSource.Sentence) is { } term) yield return term;
        }
    }

    // ---------- R5 ----------

    /// <summary>What a word is looked up by (<see cref="DefinitionSentences.Form"/>), and an abbreviation beside it on its own: "UML" and
    /// "Unified Modeling Language" both find "Unified Modeling Language (UML)".</summary>
    public static IReadOnlyList<string> KeysOf(string word)
    {
        var text = Article().Replace(word.Trim(), "");
        var keys = Abbreviated().Match(text) is { Success: true } m
            ? new[] { DefinitionSentences.Form(text[..m.Index] + text[(m.Index + m.Length)..]), DefinitionSentences.Form(m.Groups["s"].Value) }
            : [DefinitionSentences.Form(text)];
        return keys.Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>A text in the form its words are looked up by; Chinese stays as it is written.</summary>
    public static string FormOf(string? text) => DefinitionSentences.Form(text);

    private static BookTerm? Term(string word, string meaning, int page, BookTermSource source)
    {
        var w = Spaces().Replace(Article().Replace(word.Trim(), ""), " ").Trim(' ', ':', '：', ',', '，', '—', '–');
        var keys = KeysOf(w);
        return keys.Count == 0 || meaning.Length == 0 ? null : new BookTerm(w, keys, Spaces().Replace(meaning, " "), page, source);
    }

    /// <summary>Adds a wrapped line: a word cut by a hyphen is joined, Chinese goes on without a space.</summary>
    private static void Join(StringBuilder all, string line)
    {
        if (line.Length == 0) return;
        if (all.Length > 0)
        {
            var last = all[^1];
            if (last == '-' && char.IsLower(line[0]) && all.Length > 1 && char.IsLetter(all[^2])) all.Length--;
            else if (!(SearchTerms.IsCjk(line[0]) || "，。；：、？！）》」”".Contains(line[0])) || !(SearchTerms.IsCjk(last) || "，。；：、？！（《「“".Contains(last))) all.Append(' ');
        }

        all.Append(line);
    }

    private static int Words(string s) => LatinWord().Matches(s).Count;
    private static bool Ends(char c) => ".!?。！？;；".Contains(c);

    [GeneratedRegex(@"^(?:chapter\s+)?\d+(?:\.\d+)*\.?\s+|^第\s*[\d一二三四五六七八九十]+\s*[章节]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Numbering();
    [GeneratedRegex(@"^(?:glossary(?: of terms)?|key terms(?: and definitions)?|key terminology|important terms|terms to know|术语表|词汇表|名词解释|关键术语|重要术语|术语)$", RegexOptions.IgnoreCase)]
    private static partial Regex GlossaryHeading();
    [GeneratedRegex(@"^(?:index|subject index|索引|主题索引)$", RegexOptions.IgnoreCase)]
    private static partial Regex IndexHeading();
    [GeneratedRegex(@"^(?:summary|chapter summary|key takeaways|references|bibliography|further reading|works cited|appendix(?: \w+)?|answers?(?: key)?|answers to .*|exercises|problems|(?:chapter |applied )?review questions|check your understanding questions|application questions|discussion questions|acknowledge?ments|chapter \d+.*|参考文献|附录.*|小结|本章小结|习题|练习题?|复习题|思考题|答案|第.{1,4}章.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex OtherHeading();
    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
    [GeneratedRegex(@"^(?<w>[^:：.。]{2,70}?)(?:\s*[:：]\s*|\s+[—–-]{1,2}\s+|——)(?<m>.+)$")]
    private static partial Regex Separated();
    [GeneratedRegex(@"(?<w>[\p{L}][^,，\d]{1,60}?)(?:[,，]|\s)\s*(?<p>\d{1,4}(?:\s*[–-]\s*\d{1,4})?(?:\s*[,，、]\s*\d{1,4}(?:\s*[–-]\s*\d{1,4})?)*)(?=\s|$)")]
    private static partial Regex IndexEntry();
    [GeneratedRegex(@"(?<=[.!?][""”’)]?)\s+(?=[\p{Lu}“""(])|(?<=[。！？][”」]?)|\s*[•▪■●◦]\s*")]
    private static partial Regex SentenceEnd();
    [GeneratedRegex(@"^(?:this|that|it|these|those|such a? ?\w+|this \w+|these \w+)\s+(?:is|are)\b|^这(?:就|种\w{0,4}|个\w{0,4})?(?:称为|叫做|称作|叫作)", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyPoints();
    [GeneratedRegex(@"^(?:an? |the )", RegexOptions.IgnoreCase)]
    private static partial Regex Article();
    [GeneratedRegex(@"^(?<w>\p{L}[^:：.,;]{1,40}?)\s*[:：]\s*(?=\S)")]
    private static partial Regex Labelled();
    [GeneratedRegex(@"\s+in (?:this|that) (?:context|sense|case)$", RegexOptions.IgnoreCase)]
    private static partial Regex Context();
    [GeneratedRegex(@"\s*[(（](?<s>[A-Z][A-Za-z]{0,9}|[A-Za-z][A-Za-z .-]{2,50})[)）]")]
    private static partial Regex Abbreviated();
    [GeneratedRegex(@"[A-Za-z]+\d*")]
    private static partial Regex LatinWord();
}
