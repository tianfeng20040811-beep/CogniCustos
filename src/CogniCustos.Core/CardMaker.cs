using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One word (or two to compare) a card can be made of, with the sentence and page it stands on. Design 47, 3-3 R2: without a sentence, no card.</summary>
/// <param name="Other">The second word of a comparison; null for a plain card.</param>
/// <param name="Own">The student typed it.</param>
/// <param name="Sure">A word of the student's textbook. The others are the program's guess: of the 22 it found in the last set of real lectures, 10 were no word to
/// learn, so they are listed and not ticked.</param>
public sealed record CardWord(string Term, int Page, string Quote, string? Other = null, int OtherPage = 0, string OtherQuote = "", bool Own = false, bool Sure = false)
{
    public string Front => Other is null ? Term : $"{Term} vs {Other}";
}

/// <summary>The written part of a card. <paramref name="MadeBy"/>: "program" (cut from the sentence) or the model's id. An empty line: open the card and read both sentences.</summary>
public sealed record CardLine(string Line, string Hint, string MadeBy);

/// <summary>
/// Design 47, 3-3: quick cards before an exam: a word, one short line, and behind it the material's own sentence with its page. The
/// program finds the words and copies the sentences; a model only shortens a sentence to a line, and what it writes is checked against it.
/// </summary>
public static partial class CardMaker
{
    /// <summary>R1: at most this many cards at a time.</summary>
    public const int MaxCards = 30;

    /// <summary>R3: characters of the line, Chinese and English; the hint's own limits.</summary>
    public const int ZhLine = 24, EnLine = 60, ZhHint = 40, EnHint = 110;

    public const string Program = "program";

    // ---------- the words (R2, R5) ----------

    /// <summary>
    /// The words the program finds: those the material defines, in page order, then the pairs it compares. The words of the student's
    /// textbooks (design 46, 2-4) go first: <paramref name="terms"/>, those of them a sentence of this material is about, not only mentions.
    /// </summary>
    public static IReadOnlyList<CardWord> Words(IReadOnlyList<(int Page, string Text)> pages, IReadOnlyCollection<string>? terms = null)
    {
        var list = new List<CardWord>();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var term in terms ?? [])
            if (Look(term, pages) is { Rank: <= 2, Word: { } word } && taken.Add(DefinitionSentences.Form(term))) list.Add(word with { Own = false, Sure = true });

        var found = new List<CardWord>();
        var topics = new Topics(pages);
        foreach (var (page, text) in pages)
        {
            // the sentences that say what something is, not what somebody says about it
            foreach (var source in PracticeMaker.Definitions(text)) Take(source.Answer, page, source.Quote);
            foreach (var (term, quote) in Explained(text, topics)) Take(term, page, quote);
        }

        // what the lecture says a thing does or has ("HTML only provides …") counts when the lecture is about that thing
        foreach (var (page, text) in pages)
            foreach (var (term, quote) in Told(text))
                if (topics.Named(term)) Take(term, page, quote);
        var texts = pages.GroupBy(p => p.Page).ToDictionary(g => g.Key, g => g.First().Text);
        list.AddRange(found.OrderBy(w => w.Page).ThenBy(w => texts[w.Page].IndexOf(w.Quote[..Math.Min(10, w.Quote.Length)], StringComparison.Ordinal)));

        void Take(string term, int page, string quote)
        {
            var word = new CardWord(term, page, quote);
            // 「计算机系统是一种抽象」 tells nothing
            if (!IsWord(term) && !ZhCounted().IsMatch(term) || Loose().IsMatch(quote) || Judges().IsMatch(quote) || Excerpt(word).Length < (EvidencePick.IsChinese(quote) ? 6 : 15)) return;
            if (taken.Add(DefinitionSentences.Form(term))) found.Add(word);
        }

        foreach (var (a, b) in pages.SelectMany(p => PracticeMaker.Lines(p.Text).SelectMany(Compared)))
            // both from the comparing sentence itself ("Explain the difference between A and B."): nothing to put on a card
            // and neither from a sentence that only mentions the word
            if (Look(a, pages).Rank <= 1 && Look(b, pages).Rank <= 1 && Pair(a, b, pages) is { } pair && pair.Quote != pair.OtherQuote && !list.Any(w => SamePair(w, pair))) list.Add(pair);
        return list;
    }

    /// <summary>A word the student typed: the sentence that defines it, else one that opens with it, else the first that has it. Null: it is in no usable sentence.</summary>
    public static CardWord? Find(string? term, IReadOnlyList<(int Page, string Text)> pages) => Look(term, pages).Word;

    /// <summary>0: the sentence defines it; 1: it says what it is or does; 2: it opens with it; 3: it has it.</summary>
    private static (CardWord? Word, int Rank) Look(string? term, IReadOnlyList<(int Page, string Text)> pages)
    {
        var word = Regex.Replace(term ?? string.Empty, @"\s+", " ").Trim();
        var form = DefinitionSentences.Form(word);
        if (form.Length == 0) return (null, 4);
        CardWord? best = null;
        var rank = 4;
        var topics = new Topics(pages, form);
        foreach (var (page, text) in pages)
        {
            var said = PracticeMaker.Definitions(text).Select(s => (Term: s.Answer, s.Quote)).Concat(Explained(text, topics));
            if (said.FirstOrDefault(e => DefinitionSentences.Form(e.Term) == form) is { Quote: { } explained }) return (new CardWord(word, page, explained, Own: true), 0);
            foreach (var sentence in PracticeMaker.Usable(text).Concat(Open(text)))
            {
                if (PracticeMaker.AsWritten(sentence, word) is not { } written) continue;
                var at = sentence.IndexOf(written, StringComparison.Ordinal);
                var now = DefinitionSentences.Of(sentence) is { } d && DefinitionSentences.Form(d.Term) == form ? 0
                    : PracticeMaker.Subject(sentence) is { } s && DefinitionSentences.Form(s) == form ? 1
                    : at <= 4 ? 2 : 3;
                if (now >= rank) continue;
                (rank, best) = (now, new CardWord(word, page, sentence, Own: true));
                if (rank == 0) return (best, rank);
            }
        }

        return (best, rank);
    }

    /// <summary>R5: two words side by side, each with its own sentence. Null when one of them has none, or both are the same word.</summary>
    public static CardWord? Pair(string? a, string? b, IReadOnlyList<(int Page, string Text)> pages)
    {
        if (Find(a, pages) is not { } one || Find(b, pages) is not { } two || DefinitionSentences.Form(one.Term) == DefinitionSentences.Form(two.Term)) return null;
        return new CardWord(one.Term, one.Page, one.Quote, two.Term, two.Page, two.Quote);
    }

    public static bool SamePair(CardWord a, CardWord b)
    {
        if (a.Other is null || b.Other is null) return false;
        var (x, y, u, v) = (DefinitionSentences.Form(a.Term), DefinitionSentences.Form(a.Other), DefinitionSentences.Form(b.Term), DefinitionSentences.Form(b.Other));
        return (x, y) == (u, v) || (x, y) == (v, u);
    }

    /// <summary>R5: what a line of the material (a sentence or a heading) sets against each other: "A vs B", "the difference between A and B", 「A 和 B 的区别」.</summary>
    public static IEnumerable<(string A, string B)> Compared(string line)
    {
        foreach (var pattern in new[] { Difference(), Versus(), ComparedWith(), ZhDifference() })
            foreach (Match m in pattern.Matches(line))
                if (Side(m.Groups["a"].Value) is { } a && Side(m.Groups["b"].Value) is { } b) yield return (a, b);
    }

    private static string? Side(string text)
    {
        var term = SideArticle().Replace(text.Trim(' ', '"', '“', '”', '‘', '’', '「', '」', '.', ',', ':', '：'), string.Empty).Trim();
        return term.Length is < 2 or > 40 || !term.Any(char.IsLetter) || SideNoise().IsMatch(term) ? null : term;
    }

    // ---------- the line (R3) ----------

    public static bool Fits(string line, bool chinese) => line.Length <= (chinese ? ZhLine : EnLine);

    /// <summary>Cut where a word ends, with 「…」, the whole not longer than a line.</summary>
    public static string Cut(string text, bool chinese)
    {
        var line = Regex.Replace(text, @"\s+", " ").Trim().TrimEnd('.', '。', '；', ';');
        if (Fits(line, chinese)) return line;
        var end = (chinese ? ZhLine : EnLine) - 1;
        // inside a Latin word or a number: back to where it began
        while (end > 0 && IsWordChar(line[end]) && IsWordChar(line[end - 1])) end--;
        if (end == 0) end = (chinese ? ZhLine : EnLine) - 1;
        return line[..end].TrimEnd(' ', ',', '，', '、', ';', '；', ':', '：', '(', '（', '-') + "…";

        static bool IsWordChar(char c) => c < 0x2E80 && (char.IsLetterOrDigit(c) || c is '\'' or '’' or '.');
    }

    /// <summary>
    /// The line without a model: the sentence's own words. What only names the word again ("A use case is defined as …", 「……是指」)
    /// is left off, because the word stands on the front of the card; so is the word at the end ("… is called sampling", 「……称为主键」).
    /// </summary>
    public static string Excerpt(CardWord word)
    {
        if (word.Other is not null) return string.Empty;
        var chinese = EvidencePick.IsChinese(word.Quote);
        var term = DefinitionSentences.Form(word.Term);
        if ((chinese ? ZhColon() : Colon()).Match(word.Quote) is { Success: true } line && DefinitionSentences.Form(line.Groups["t"].Value) == term) return Cut(Regex.Replace(line.Groups["d"].Value, "^是(?!否)", string.Empty), chinese);
        // "The term legacy system refers to …" as well, but not "The call stack keeps one frame …, which is why …"
        var rest = Opening().Match(word.Quote) is { Success: true } m && (" " + DefinitionSentences.Form(m.Groups["t"].Value)).EndsWith(" " + term, StringComparison.Ordinal)
                   || chinese && (m = ZhOpening().Match(word.Quote)).Success && m.Groups["t"].Value.EndsWith(word.Term, StringComparison.Ordinal)
            ? word.Quote[m.Length..]
            : (chinese ? ZhCalled() : Called()).Match(word.Quote) is { Success: true } called && DefinitionSentences.Form(called.Groups["t"].Value) == term
                ? called.Groups["d"].Value : word.Quote;
        return Cut(rest.Trim().Length >= 6 ? rest : word.Quote, chinese);
    }

    public static readonly ConstrainedOutput LineOutput = new(
        "root ::= \"{\\\"line\\\": \\\"\" ch{2,120} \"\\\"}\"\nch ::= [^\"\\\\\\n\\r]",
        """{"type":"object","properties":{"line":{"type":"string"}},"required":["line"]}""", 90);

    public static readonly ConstrainedOutput LineAndHintOutput = new(
        "root ::= \"{\\\"line\\\": \\\"\" ch{2,120} \"\\\", \\\"hint\\\": \\\"\" ch{2,140} \"\\\"}\"\nch ::= [^\"\\\\\\n\\r]",
        """{"type":"object","properties":{"line":{"type":"string"},"hint":{"type":"string"}},"required":["line","hint"]}""", 180);

    public static string System(CardWord word, bool hint) => PromptCatalog.Segment(PromptKeys.CardLine,
        (word.Other is not null ? "pair" : hint ? "line-hint" : "line") + (EvidencePick.IsChinese(word.Quote) ? string.Empty : "-en")).Replace("\r\n", "\n");

    /// <summary>Only the sentence (for a pair, both) and the word, never the page. <paramref name="problem"/>: what the first try got wrong.</summary>
    public static string User(CardWord word, string? problem = null)
    {
        var chinese = EvidencePick.IsChinese(word.Quote);
        var user = word.Other is { } other
            ? chinese ? $"甲：{word.Term}\n甲的原句：{word.Quote}\n乙：{other}\n乙的原句：{word.OtherQuote}" : $"A: {word.Term}\nSentence about A: {word.Quote}\nB: {other}\nSentence about B: {word.OtherQuote}"
            : chinese ? $"词：{word.Term}\n原句：{word.Quote}" : $"Word: {word.Term}\nSentence: {word.Quote}";
        return problem is null ? user : user + "\n" + (chinese ? "上一次不行：" : "The last try was not usable: ") + problem;
    }

    public static (string Line, string Hint)? Read(string? raw)
    {
        try
        {
            using var json = JsonDocument.Parse(raw ?? string.Empty);
            string Text(string name) => json.RootElement.TryGetProperty(name, out var v) ? Regex.Replace(v.GetString() ?? string.Empty, @"\s+", " ").Trim() : string.Empty;
            return (Text("line").TrimEnd('.', '。', ' '), Text("hint"));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Why this line cannot stand under the word, in words the model can use for its second try; null when it can. The length is not among
    /// them (it is cut). A number, a "not" or a condition the sentence does not have, or a lost "not", turns a true line into a false one.
    /// </summary>
    public static string? LineProblem(CardWord word, string line)
    {
        var chinese = EvidencePick.IsChinese(word.Quote);
        string Say(string zh, string en) => chinese ? zh : en;
        var source = word.Quote + "\n" + word.OtherQuote;
        if (line.Length < 2) return Say("没有写要点。", "there is no line.");
        if (EvidencePick.IsChinese(line) != chinese && Regex.IsMatch(line, @"[A-Za-z一-鿿]{2}")) return Say("要点要用中文写。", "the line must be in English.");
        if (word.Other is null && DefinitionSentences.Form(line) == DefinitionSentences.Form(word.Term)) return Say("只重复了那个词。", "it only repeats the word.");
        if (word.Other is not null && !IsPairLine(line)) return Say("要写成「甲的 / 乙的」，最多两组，两组之间用「 · 」。", "write \"of A / of B\", at most two such pairs with \" · \" between them.");
        var there = Numbers(source);
        if (Numbers(line).FirstOrDefault(n => !there.Contains(n)) is { } number) return Say($"原句里没有「{number}」。", $"the sentence has no \"{number}\".");
        if (word.Other is null && Negated().IsMatch(line) != Negated().IsMatch(source))
            return Negated().IsMatch(line) ? Say("原句没有否定的意思。", "the sentence does not say \"not\".") : Say("原句里的否定漏掉了。", "the \"not\" of the sentence is lost.");
        if (Condition().IsMatch(line) && !Conditional().IsMatch(source) || Restriction().IsMatch(line) && !Restricted().IsMatch(source))
            return Say("原句没有这个条件。", "the sentence has no such condition.");
        // "常见的是 20 毫秒" came back as 「最多…是20毫秒」, "may never arrive" would be "never arrives" (1.5B, 12-24)
        if (Hedged().IsMatch(source) && !Hedged().IsMatch(line) && (Numbers(line).Count > 0 || Negated().IsMatch(line)))
            return Say("原句里的「常见、通常、可能」漏掉了。", "the \"usually\" or \"may\" of the sentence is lost.");
        return null;
    }

    /// <summary>The line without the word and its 「是指」 at the front: the word stands on the front of the card already.</summary>
    private static string WithoutWord(CardWord word, string line)
    {
        if (word.Other is not null) return line;
        var m = (EvidencePick.IsChinese(line) ? ZhOpening() : Opening()).Match(line);
        return m.Success && DefinitionSentences.Form(m.Groups["t"].Value) == DefinitionSentences.Form(word.Term) && line.Length > m.Length + 1 ? line[m.Length..] : line;
    }

    private static bool IsPairLine(string line)
    {
        var groups = line.Split('·');
        return groups.Length is 1 or 2 && groups.All(g => g.Split('/') is { Length: 2 } sides && sides.All(s => s.Trim().Length > 0));
    }

    /// <summary>The numbers of a text, "two" and 「两个」 as 2: a line may write either.</summary>
    private static HashSet<string> Numbers(string text)
    {
        var numbers = Number().Matches(text).Select(m => m.Value.Replace(",", string.Empty)).ToHashSet(StringComparer.Ordinal);
        foreach (Match m in EnNumberWord().Matches(text)) numbers.Add((Array.IndexOf(EnNumbers, m.Value.ToLowerInvariant()) + 2).ToString(CultureInfo.InvariantCulture));
        foreach (Match m in ZhNumberWord().Matches(text)) numbers.Add(m.Value[0] == '两' ? "2" : (ZhNumbers.IndexOf(m.Value[0]) + 2).ToString(CultureInfo.InvariantCulture));
        return numbers;
    }

    private static readonly string[] EnNumbers = ["two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"];
    private const string ZhNumbers = "二三四五六七八九十";

    /// <summary>
    /// A card's line and hint. When the sentence's own words fit the line they are the line: a model can only make them worse, and takes seconds
    /// (1.5B trial of 12-24: "each process may run at most …, commonly 20 ms" became "… is 20 ms"). It is asked for the long ones, and for a hint.
    /// </summary>
    public static async Task<CardLine> CardAsync(CardWord word, IConstrainedModelProvider? model, bool hint, TimeSpan limit, CancellationToken ct = default, Action<string>? log = null)
    {
        var own = Excerpt(word);
        var fits = own.Length > 0 && !own.EndsWith('…');
        var card = await WriteAsync(word, fits && !hint ? null : model, hint, limit, ct, log).ConfigureAwait(false);
        return fits ? card with { Line = own, MadeBy = Program } : card;
    }

    /// <summary>
    /// R3, R4: asks the model, checks, asks once more with the reason; then an over-long line is cut, and one that is wrong gives way to the
    /// sentence's own words. The hint is the model's own idea and is only kept in the right language and length. Only a stop by the student
    /// comes out as a cancellation.
    /// </summary>
    public static async Task<CardLine> WriteAsync(CardWord word, IConstrainedModelProvider? model, bool hint, TimeSpan limit, CancellationToken ct = default, Action<string>? log = null)
    {
        var program = new CardLine(Excerpt(word), string.Empty, Program);
        if (model is null) return program;
        var chinese = EvidencePick.IsChinese(word.Quote);
        hint &= word.Other is null;
        string? problem = null;
        CardLine? tooLong = null;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(limit);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var raw = await model.CompleteConstrainedAsync(System(word, hint), User(word, problem), hint ? LineAndHintOutput : LineOutput, budget.Token).ConfigureAwait(false);
                if (Read(raw) is not var (line, idea)) problem = chinese ? "没有照格式写。" : "it was not in the form asked for.";
                else if ((problem = LineProblem(word, line = WithoutWord(word, line))) is null)
                {
                    if (idea.Length > (chinese ? ZhHint : EnHint) || EvidencePick.IsChinese(idea) != chinese) idea = string.Empty;
                    if (Fits(line, chinese)) return new CardLine(line, idea, model.Id);
                    // half a comparison says nothing: a pair's line is never cut
                    // and a sentence copied and then cut is no line of the model's
                    if (word.Other is null) tooLong = word.Quote.Contains(Cut(line, chinese).TrimEnd('…'), StringComparison.OrdinalIgnoreCase) ? null : new CardLine(Cut(line, chinese), idea, model.Id);
                    problem = chinese ? $"太长了，最多 {ZhLine} 个字。" : $"too long: at most {EnLine} characters.";
                }

                log?.Invoke($"card: {word.Front}, try {attempt + 1}: {problem}");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log?.Invoke($"card: {word.Front}, {model.Id}: {ex.GetType().Name}");
                break;
            }
        }

        return tooLong ?? program;
    }

    [GeneratedRegex(@"\b(?:usually|typically|often|generally|normally|commonly|sometimes|may|might|likely|probably|e\.g|for example|(?:about|around|approximately|roughly)(?=\s+\S*\d))\b|通常|一般|常见|经常|往往|大约|大概|约(?=\s*\d)|左右|可能|有时|(?:例|比)?如(?![果此何下])", RegexOptions.IgnoreCase)]
    private static partial Regex Hedged();

    // "Difference between verification and validation", up to the sentence's next verb or mark
    [GeneratedRegex(@"\bdifferences?\s+between\s+(?<a>[^.,;:?!]{2,40}?)\s+and\s+(?<b>[^.,;:?!]{2,40}?)(?=\s*(?:[.,;:?!]|$|\b(?:is|are|was|lies|in|can|should|that|which)\b))", RegexOptions.IgnoreCase)]
    private static partial Regex Difference();

    [GeneratedRegex(@"(?:^|[.,;:?!(]\s*|\b(?:compare|of)\s+)(?<a>[^.,;:?!()]{2,40}?)\s+(?:vs\.?|versus)\s+(?<b>[^.,;:?!()]{2,40}?)(?=\s*(?:[.,;:?!)]|$))", RegexOptions.IgnoreCase)]
    private static partial Regex Versus();

    [GeneratedRegex(@"(?:^|[.;:]\s*)(?:unlike\s+(?<b>[^.,;:]{2,40}?),\s+(?<a>(?:an?\s+|the\s+)?[A-Za-z][\w-]*(?:\s+[\w-]+)?)\s+(?:is|are|has|have|can|does|do|\w+s)\b|(?<a>[^.,;:]{2,40}?)\s+(?:is|are|as)?\s*compared\s+(?:with|to)\s+(?<b>[^.,;:]{2,40}?)(?=\s*[.,;:]|$))", RegexOptions.IgnoreCase)]
    private static partial Regex ComparedWith();

    [GeneratedRegex(@"(?:^|[，。；：,;:、（(]|比较|对比|说明|理解|掌握)\s*(?<a>[^，。；：,;:！？和与跟及、（）()]{2,14}?)\s*(?:和|与|跟|及)\s*(?<b>[^，。；：,;:！？和与跟及、（）()]{2,14}?)\s*(?:之间)?的?(?:区别|不同|差别|差异|对比|比较)")]
    private static partial Regex ZhDifference();

    [GeneratedRegex(@"^(?:(?:an?|the|both)\s+|说明|比较|对比|解释|简述|阐述|论述|分析|理解|掌握|讨论|关于)", RegexOptions.IgnoreCase)]
    private static partial Regex SideArticle();

    [GeneratedRegex(@"^(?:it|this|that|these|those|them|two|both|other|others|each|one|我们|它|这|那|两者|二者|前者|后者|其他|别的)$|\b(?:is|are|was|were|has|have|will|can)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SideNoise();

    [GeneratedRegex(@"^(?<d>[^.;:]{12,}?),?\s+(?:is|are)\s+(?:also |often |usually |commonly |generally |sometimes )?(?:called|known\s+as|referred\s+to\s+as|termed)\s+(?:an?\s+|the\s+)?[“""']?(?<t>[^.;:,“”""']{2,60})[”""']?\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex Called();

    [GeneratedRegex(@"^(?:.*[；：])?(?<d>[^。；：]{6,}?)[，,]?\s*(?:这)?(?:就)?(?:被)?(?:称为|称作|叫做|叫作|叫)\s*[「“]?(?<t>[^，。；「」“”]{2,20})[」”]?。?$")]
    private static partial Regex ZhCalled();

    [GeneratedRegex(@"^(?<t>[^.,;:]{2,90}?)\s+(?:(?:is|are|can be|may be)\s+(?:\w+ly |often |also )?defined\s+as|refers?\s+to|means|is|are)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Opening();

    [GeneratedRegex(@"^(?:所谓的?)?(?<t>[^，。；：]{2,24}?)\s*[，,]?\s*(?:就是|(?:一般|通常)?是指|指的是|是)")]
    private static partial Regex ZhOpening();

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@"\b(?:two|three|four|five|six|seven|eight|nine|ten)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EnNumberWord();

    [GeneratedRegex(@"(?<![第十百千])[二两三四五六七八九十](?=[个种条步层次类项级位份张段组台])")]
    private static partial Regex ZhNumberWord();

    // 「不同」, 「不断」, 「非常」, 「分别」, 「类别」, 「未来」 deny nothing; "not only … but" neither
    [GeneratedRegex(@"\b(?:not(?!\s+only)|no|never|none|nor|neither|without|cannot|\w+n['’]t)\b|不(?![同断仅只])|没|无(?![线论限])|非(?!常)|未(?![来必])", RegexOptions.IgnoreCase)]
    private static partial Regex Negated();

    // a condition the line may only have when the sentence has one, in any words
    [GeneratedRegex(@"\b(?:if|unless)\b|如果|除非|一旦", RegexOptions.IgnoreCase)]
    private static partial Regex Condition();

    [GeneratedRegex(@"\b(?:if|when|whenever|unless|once|until|while|provided)\b|如果|若|当(?![前然作成])|时(?=[，,。；]|$)|的时候|除非|一旦|只要|的话", RegexOptions.IgnoreCase)]
    private static partial Regex Conditional();

    [GeneratedRegex(@"\b(?:only|must|always|except)\b|只有|只能|只在|必须|一定要|总是|除了", RegexOptions.IgnoreCase)]
    private static partial Regex Restriction();

    [GeneratedRegex(@"\b(?:only|must|always|except|has\s+to|have\s+to|needs?|required|shall|exactly|unique(?:ly)?|single)\b|只|必须|须|一定|总|唯一|除", RegexOptions.IgnoreCase)]
    private static partial Regex Restricted();
}
