using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Where an answer word comes from, in the order design 47, 3-1 R3 looks for one.</summary>
public enum PracticeAnswerFrom { Definition, TermBank, Subject, ShortForm, Number, Name }

/// <summary>One sentence of a page and the word of it that is asked for. Both are the page's own text.</summary>
public sealed record PracticeSource(string Quote, string Answer, PracticeAnswerFrom From);

/// <summary>A question ready to be shown. <paramref name="Options"/> is empty for fill-in.</summary>
/// <param name="MadeBy">"program" for fill-in, the model's id for multiple choice.</param>
public sealed record PracticeQuestion(int Page, string Kind, string Question, IReadOnlyList<string> Options, string Answer, string Quote, string MadeBy);

public static class PracticeKinds
{
    public const string FillIn = "fill", Choice = "choice";
}

/// <summary>
/// Design 47, 3-1 R1–R8 and R13: practice questions from a page. The program picks a sentence of the page and a word of that
/// sentence as the answer, so the answer is on the page without asking a model. Fill-in needs no model at all; for multiple
/// choice the model writes the question and three wrong options, and the program checks them.
/// </summary>
public static partial class PracticeMaker
{
    public const string Blank = "____";

    /// <summary>R2: characters of an English sentence, Chinese characters of a Chinese one.</summary>
    public const int EnMin = 40, EnMax = 220, ZhMin = 12, ZhMax = 90;

    /// <summary>R4: a page with fewer usable sentences than this gives no questions.</summary>
    public const int PageMin = 2;

    // ---------- the sentences and their answers (R1–R4) ----------

    /// <summary>R1, R2: the page's sentences a question can be made of, in their order.</summary>
    public static IReadOnlyList<string> Usable(string? pageText) =>
        WholeNames(EvidencePick.Sentences(string.Join('\n', Lines(pageText))).Select(Plain)).Where(s => IsUsable(s) && !LeansOnBefore(s)).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>"… Gene Amdahl, Elaine M." and "McGraw, and Arthur Samuel …" are one sentence: the full stop belongs to the initial.</summary>
    private static List<string> WholeNames(IEnumerable<string> sentences)
    {
        var whole = new List<string>();
        foreach (var sentence in sentences)
            if (whole.Count > 0 && Regex.IsMatch(whole[^1], @"(?:\b\p{Lu}[\p{L}.]*\s|\p{Lu}\.\s?)\p{Lu}\.$") && char.IsUpper(sentence[0])) whole[^1] += " " + sentence;
            else whole.Add(sentence);
        return whole;
    }

    /// <summary>
    /// "This is called thrashing.", 「它也叫……」, "… respectively": what the word means was said in the sentence before, so alone it cannot be answered
    /// (unseen articles, 12-24).
    /// </summary>
    internal static bool LeansOnBefore(string sentence) => Leans().IsMatch(sentence);

    /// <summary>The page's lines, a sentence wrapped over several of them on one again.</summary>
    internal static IReadOnlyList<string> Lines(string? pageText) => Unwrap(ImagePageText.Unmarked(pageText)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    internal static string Plain(string sentence) => Bullet().Replace(Regex.Replace(sentence, @"\s+", " ").Trim(), string.Empty);

    /// <summary>R2: the length, a mark at its end, and neither a heading, a table-of-contents line nor an address.</summary>
    public static bool IsUsable(string sentence)
    {
        if (!Regex.IsMatch(sentence, @"[.!。！][”’""')）\]]*$") || NotASentence().IsMatch(sentence)) return false;
        if (sentence.Any(char.IsSurrogate)) return false; // a formula in letters most fonts do not have
        var length = EvidencePick.IsChinese(sentence) ? sentence.Count(c => !char.IsWhiteSpace(c)) : sentence.Length;
        return EvidencePick.IsChinese(sentence) ? length is >= ZhMin and <= ZhMax : length is >= EnMin and <= EnMax;
    }

    /// <summary>
    /// A sentence wrapped over lines is one line again, whatever the next line starts with: the line before it has no end mark
    /// and is about as wide as the page's widest. (<see cref="EvidencePick.Sentences"/> joins only lines that go on in lower case,
    /// so the second half of a Chinese sentence would be taken for a sentence.)
    /// </summary>
    private static string Unwrap(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (lines.Count == 0) return string.Empty;
        var widest = lines.Max(Width);
        var joined = new List<string> { lines[0] };
        for (var i = 1; i < lines.Count; i++)
        {
            var (before, line) = (joined[^1], lines[i]);
            var full = Width(lines[i - 1]) >= widest * 0.72 && Width(lines[i - 1]) >= 30;
            if (".!?。！？:：;；".Contains(before[^1]) || Bullet().IsMatch(line) || !full && !char.IsLower(line[0])) joined.Add(line);
            else if (before[^1] == '-' && char.IsLower(line[0])) joined[^1] = Hyphenated(before, line, text);
            else joined[^1] = before + (SearchTerms.IsCjk(before[^1]) || SearchTerms.IsCjk(line[0]) ? string.Empty : " ") + line;
        }

        return string.Join('\n', joined);

        static int Width(string line) => line.Sum(c => c > 0xFF ? 2 : 1);

        // "require-" + "ments": the hyphen goes when the whole word stands elsewhere on the page or neither half does ("non-" + "functional" stays)
        static string Hyphenated(string before, string line, string page)
        {
            var first = Regex.Match(before, @"[A-Za-z]+(?=-$)").Value;
            var second = Regex.Match(line, @"^[a-z]+").Value;
            var keep = !Regex.IsMatch(page, $@"\b{first}{second}\b", RegexOptions.IgnoreCase)
                       && (Regex.IsMatch(page, $@"\b{first}-{second}\b", RegexOptions.IgnoreCase) || first.ToLowerInvariant() is "non" or "self" or "well" or "co" or "user" or "real" or "object");
            return (keep ? before : before[..^1]) + line;
        }
    }

    /// <summary>
    /// R3, R4: the sentences of a page with the answer of each, no answer asked for twice. An answer another sentence of the page has
    /// taken gives way to the sentence's next one; a sentence left without any is not used.
    /// </summary>
    /// <param name="terms">The term book's terms (design 46, 2-4), when there is one.</param>
    /// <param name="skip">Sentences never asked again: a question made from them was marked wrong (R14).</param>
    public static IReadOnlyList<PracticeSource> Sources(string? pageText, IReadOnlyCollection<string>? terms = null, Func<string, bool>? skip = null)
    {
        var known = terms is null ? null : terms.Select(DefinitionSentences.Form).Where(f => f.Length > 0).ToHashSet(StringComparer.Ordinal);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var (headings, small) = (Headings(pageText), SmallWords(pageText));
        var list = new List<PracticeSource>();
        var named = false; // who did it: one such question a page, a page of history is not a list of names
        foreach (var sentence in Usable(pageText))
        {
            if (AboutCourse(sentence) || skip?.Invoke(sentence) == true) continue;
            foreach (var (answer, from) in Answers(sentence, terms, known, headings, small))
            {
                if (!Askable(sentence, answer, from) || from == PracticeAnswerFrom.Name && named || !taken.Add(DefinitionSentences.Form(answer))) continue;
                named |= from == PracticeAnswerFrom.Name;
                list.Add(new PracticeSource(sentence, answer, from));
                break;
            }
        }

        return list;
    }

    /// <summary>
    /// R3: the answer words of a sentence, best first. The search glossary is not one of them: its topic rows are words about a course
    /// (group, final, report, pass), so "the Object Management Group" became "the Object Management ____".
    /// </summary>
    public static IEnumerable<(string Answer, PracticeAnswerFrom From)> Answers(string sentence, IReadOnlyCollection<string>? terms = null, IReadOnlySet<string>? known = null,
        IReadOnlyCollection<string>? headings = null, IReadOnlySet<string>? small = null)
    {
        // 「台湾称为行销）」, 「称为血液低压或舒张压」: half a bracket, or two names of which either would be right
        if (DefinitionSentences.Of(sentence, known) is { } definition && !CapitalWords().IsMatch(definition.Term.Contains(' ') && Regex.IsMatch(sentence, @"^\S+(?:\s\S+){1,2}\s+refers?\s+to\s+(?:this|these|those|it|them|him|her|the)\b") ? definition.Term : string.Empty)
            && !Regex.IsMatch(definition.Term, @"[（）()]|或|\s+or\s+|的(?:人|事|东西|做法|办法|情况)$"))
            yield return (WithoutHelpers(definition.Term), PracticeAnswerFrom.Definition);
        if (terms is not null)
            foreach (var found in terms.OrderByDescending(t => t.Length).Select(t => AsWritten(sentence, t)).OfType<string>())
                yield return (found, PracticeAnswerFrom.TermBank);
        if (Subject(sentence, headings, small) is { } subject) yield return (subject, PracticeAnswerFrom.Subject);
        foreach (var (full, _) in DefinitionSentences.Pairs(sentence))
            // Chinese has no word breaks: 「这时丙酮酸会转化为乙醇和二氧化碳（CO2）」 gives no name that can be cut out for certain
            if (WithoutHelpers(full) is var name && (!EvidencePick.IsChinese(name) || IsBareName(name))) yield return (name, PracticeAnswerFrom.ShortForm);
        foreach (Match m in NumberWithUnit().Matches(sentence))
            if (!InRange(sentence, m) && !InBrackets(sentence, m.Index)) yield return (m.Groups["n"].Value, PracticeAnswerFrom.Number);
        foreach (Match m in CapitalWords().Matches(sentence))
        {
            var name = LeadingArticle().Replace(m.Value, string.Empty);
            var at = m.Index + (m.Length - name.Length);
            // not the words a sentence opens with, which are in capitals anyway; after "The" the name itself is meant
            // "Windows and Linux" are two names
            if (name.Contains(' ') && !Regex.IsMatch(name, @"\sand\s|^(?:Professor|Doctor|President|Director|Department|Head|Chair|School|Faculty)\s+of\s") && at > 0 && !InBrackets(sentence, at) && !PartOfLonger(sentence, at, name.Length) && !Regex.IsMatch(sentence[..at], @"^[“""'‘(（]*$")) yield return (name, PracticeAnswerFrom.Name);
        }
    }

    /// <summary>One end of "10 to 100 milliseconds": either number alone is a guess.</summary>
    private static bool InRange(string sentence, Match number) =>
        Regex.IsMatch(sentence[..number.Index], @"(?:\d|\bzero|\bone)\s*(?:[%％℃°年月日]|[A-Za-z]{1,12})?\s*(?:to|and|or|[-–—~～至到])\s*$") || Regex.IsMatch(sentence[number.Index..], @"^[\d.,]+\s*[%％℃°年月日]?\s*(?:to|or|[-–—~～至到])\s*\d");

    /// <summary>An aside ("(see Purple Earth hypothesis)", 「卡马卡（Narendra Karmarkar）」): not what the sentence says.</summary>
    private static bool InBrackets(string sentence, int at) =>
        sentence[..at].Count(c => c is '(' or '（' or '[') > sentence[..at].Count(c => c is ')' or '）' or ']');

    /// <summary>"IBM System" of "IBM System/360", "Apple Mac" of "Apple Mac 2".</summary>
    private static bool PartOfLonger(string sentence, int at, int length) =>
        at > 0 && sentence[at - 1] is '/' or '-' or '_' or '.' || Regex.IsMatch(sentence[(at + length)..], @"^(?:[/_-]|\s?\d)");

    /// <summary>The words of the sentence that are this term, as the sentence writes them (plural, spelling and capitals may differ), or null.</summary>
    internal static string? AsWritten(string sentence, string term) =>
        Pattern(term) is { } pattern && pattern.Match(sentence) is { Success: true } m ? m.Value : null;

    /// <summary>A question needs something left to read: enough other words, and not a gap at every turn.</summary>
    private static bool Askable(string sentence, string answer, PracticeAnswerFrom from)
    {
        var gapped = Gap(sentence, answer);
        // "it followed from his work with ____": whose? "…并不能称为____": says what it is not. "The term ____ usually refers to oxygenic ____": explains itself
        if (from == PracticeAnswerFrom.Name && Person().Match(gapped) is { Success: true } p && p.Index < gapped.IndexOf(Blank, StringComparison.Ordinal)) return false;
        if (NotCalled().IsMatch(gapped)) return false;
        if (from is PracticeAnswerFrom.Definition or PracticeAnswerFrom.Subject && Regex.IsMatch(gapped, @"____.*\b(?:refers?\s+to|means?|is|are)\b[^,.;]*____")) return false;
        var gaps = Regex.Matches(gapped, Regex.Escape(Blank)).Count;
        var left = gapped.Replace(Blank, " ");
        return gaps is >= 1 and <= 3 && (EvidencePick.IsChinese(sentence) ? left.Count(SearchTerms.IsCjk) >= 8 : Regex.Matches(left, "[A-Za-z]{2,}").Count >= 5);
    }

    // ---------- fill-in (R5) ----------

    public static PracticeQuestion FillIn(int page, PracticeSource source) =>
        new(page, PracticeKinds.FillIn, Gap(source.Quote, source.Answer), [], source.Answer, source.Quote, "program");

    /// <summary>
    /// R5: the sentence with the answer taken out wherever it stands, in any spelling, and with its short or full form when the sentence
    /// writes the two together (either one gives the other away). A number's unit stays.
    /// </summary>
    public static string Gap(string sentence, string answer)
    {
        var text = sentence;
        foreach (var word in SameNames(sentence, answer).Prepend(answer).OrderByDescending(w => w.Length))
            if (Pattern(word) is { } pattern) text = pattern.Replace(text, Blank);
        return text;
    }

    /// <summary>The other name of the answer where the sentence writes a name and its short form together (R13).</summary>
    private static IEnumerable<string> SameNames(string sentence, string answer)
    {
        var form = DefinitionSentences.Form(answer);
        foreach (var (full, brief) in DefinitionSentences.Pairs(sentence))
        {
            if (DefinitionSentences.Form(full) == form) yield return brief;
            if (DefinitionSentences.Form(brief) == form) yield return full;
        }
    }

    /// <summary>Finds a term in a sentence: whole words, any case, hyphen or space, plural or not, British or American.</summary>
    private static Regex? Pattern(string term)
    {
        var text = term.Trim();
        if (text.Length == 0) return null;
        if (Regex.IsMatch(text, @"^[\d.,]+$")) return new Regex($@"(?<![\d.,]){Regex.Escape(text)}(?![\d]|[.,]\d)", RegexOptions.CultureInvariant);
        if (text.Any(SearchTerms.IsCjk)) return new Regex(Regex.Escape(text), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var words = Regex.Split(text, @"[\s-]+").Where(w => w.Length > 0).Select(w =>
        {
            var forms = new List<string> { w };
            if (SearchTerms.Stem(w) is { } stem && !string.Equals(stem, w, StringComparison.OrdinalIgnoreCase)) forms.Add(stem);
            forms.AddRange(forms.Select(SpellingVariants.Other).OfType<string>().ToList());
            return "(?:" + string.Join('|', forms.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Plurals).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(f => f.Length).Select(Regex.Escape)) + ")";
        });
        // a Chinese character beside an English name is no part of it: 「ARCNET网络」
        return new Regex($@"(?<![\w-[\u3400-\u9fff]]){string.Join(@"[\s-]+", words)}(?![\w-[\u3400-\u9fff]]|-\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static IEnumerable<string> Plurals(string w)
        {
            yield return w;
            if (w.Length < 3 || !char.IsLetter(w[^1])) yield break;
            yield return w + "s";
            if (w.EndsWith('y')) yield return w[..^1] + "ies";
            if (Regex.IsMatch(w, "(?:s|x|z|ch|sh)$", RegexOptions.IgnoreCase)) yield return w + "es";
        }
    }

    // ---------- judging (R13) ----------

    /// <summary>
    /// R13: whether what the student typed is the answer: spaces, marks, full or half width and capitals do not count, nor do plural
    /// endings, British or American spelling, an article in front, a number's unit or its thousands commas; and where the
    /// sentence writes a name with its short form, either is right.
    /// </summary>
    public static bool IsRight(string? given, string answer, string quote)
    {
        var said = Typed(given);
        if (said.Length == 0) return false;
        if (Number(answer) is { } number)
            return Number(said) is { } n ? n == number
                : Regex.Match(said, @"^(?<n>\d[\d,]*(?:\.\d+)?)\s*(?<u>\D+)$") is { Success: true } m && Number(m.Groups["n"].Value) == number
                  && Squeezed(quote).Contains(Squeezed(answer + m.Groups["u"].Value), StringComparison.Ordinal);
        return SameNames(quote, answer).Prepend(answer).Any(a => Same(said, a));

        static string Squeezed(string text) => Regex.Replace(text.Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"[\s,]+", string.Empty);
    }

    /// <summary>Two words that are the same word: the form the checks of R7 and R13 compare.</summary>
    public static bool Same(string? a, string? b)
    {
        var (x, y) = (DefinitionSentences.Form(Typed(a)), DefinitionSentences.Form(Typed(b)));
        // a sign says something letters do not (C and C#): compared as typed when no letters or digits are left
        return x.Length == 0 || y.Length == 0 ? string.Equals(Typed(a), Typed(b), StringComparison.OrdinalIgnoreCase) : x == y;
    }

    private static string Typed(string? text) =>
        LeadingArticle().Replace((text ?? string.Empty).Normalize(NormalizationForm.FormKC).Trim().Trim(' ', '.', ',', ';', ':', '!', '?', '。', '、', '"', '\'', '“', '”', '‘', '’', '「', '」', '(', ')', '_'), string.Empty);

    private static decimal? Number(string text) =>
        decimal.TryParse(text.Trim().Replace(",", string.Empty), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;

    // ---------- multiple choice (R6, R7, R8) ----------

    public const int MaxTokens = 260;

    /// <summary>R6: the model fills in a question and three wrong options, nothing else.</summary>
    public static readonly ConstrainedOutput ChoiceOutput = new(
        string.Join("\n",
            "root ::= \"{\\\"question\\\": \\\"\" ch{8,160} \"\\\", \\\"wrong\\\": [\\\"\" ch{1,60} \"\\\", \\\"\" ch{1,60} \"\\\", \\\"\" ch{1,60} \"\\\"]}\"",
            "ch ::= [^\"\\\\\\n\\r]"),
        """{"type":"object","properties":{"question":{"type":"string"},"wrong":{"type":"array","items":{"type":"string"},"minItems":3,"maxItems":3}},"required":["question","wrong"]}""",
        MaxTokens);

    /// <summary>R6: in the language of the sentence, not of the interface: the exam is in the material's language.</summary>
    public static string ChoiceSystem(string quote) =>
        PromptCatalog.Segment(PromptKeys.PracticeChoice, EvidencePick.IsChinese(quote) ? "instruction" : "instruction-en").Replace("\r\n", "\n");

    /// <summary>R6: only this sentence and the answer, never the page. <paramref name="problem"/>: what the first try got wrong (R7).</summary>
    public static string ChoiceUser(PracticeSource source, string? problem = null)
    {
        var chinese = EvidencePick.IsChinese(source.Quote);
        var user = chinese ? $"原句：{source.Quote}\n答案：{source.Answer}" : $"Sentence: {source.Quote}\nAnswer: {source.Answer}";
        return problem is null ? user : user + "\n" + (chinese ? "上一次不行：" : "The last try was not usable: ") + problem;
    }

    public static (string Question, IReadOnlyList<string> Wrong)? ReadChoice(string? raw)
    {
        try
        {
            using var json = JsonDocument.Parse(raw ?? string.Empty);
            var question = json.RootElement.GetProperty("question").GetString()?.Trim() ?? string.Empty;
            return (question, json.RootElement.GetProperty("wrong").EnumerateArray().Select(w => w.GetString()?.Trim() ?? string.Empty).ToList());
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>R7: why this question cannot be asked, in words the model can use for its second try; null when it can.</summary>
    public static string? ChoiceProblem(PracticeSource source, string question, IReadOnlyList<string> wrong)
    {
        var chinese = EvidencePick.IsChinese(source.Quote);
        string Say(string zh, string en) => chinese ? zh : en;
        if (question.Length < (chinese ? 5 : 12)) return Say("没有写题目。", "there is no question.");
        if (EvidencePick.IsChinese(question) != chinese) return Say("题目要用中文写。", "the question must be in English.");
        if (SameNames(source.Quote, source.Answer).Prepend(source.Answer).Any(a => AsWritten(question, a) is not null))
            return Say($"题目里写出了答案「{source.Answer}」。", $"the question gives the answer \"{source.Answer}\" away.");
        if (wrong.Count != 3 || wrong.Any(w => w.Length == 0)) return Say("要三个错的选项。", "three wrong options are needed.");
        for (var i = 0; i < wrong.Count; i++)
        {
            if (AllOrNone().IsMatch(wrong[i])) return Say("不要写「以上都对」这一类。", "no \"all of the above\" or \"none of the above\".");
            if (SameNames(source.Quote, source.Answer).Prepend(source.Answer).Any(a => Same(a, wrong[i])))
                return Say($"错的选项「{wrong[i]}」就是答案。", $"the wrong option \"{wrong[i]}\" is the answer.");
            if (wrong.Take(i).Any(w => Same(w, wrong[i]))) return Say("两个错的选项是同一个。", "two wrong options are the same.");
            if (AsWritten(source.Quote, wrong[i]) is not null) return Say($"「{wrong[i]}」在原句里，不能当错的选项。", $"\"{wrong[i]}\" is in the sentence, so it cannot be a wrong option.");
            if (wrong[i].Length > Math.Max(source.Answer.Length * 3, 6)) return Say("错的选项太长，要和答案差不多长。", "a wrong option is too long; keep it about as long as the answer.");
        }

        return null;
    }

    /// <summary>R8: the program mixes the options, and keeps the order for looking back.</summary>
    public static PracticeQuestion Choice(int page, PracticeSource source, string question, IReadOnlyList<string> wrong, string madeBy, Random random)
    {
        var options = wrong.Append(source.Answer).ToArray();
        random.Shuffle(options);
        return new PracticeQuestion(page, PracticeKinds.Choice, question, options, source.Answer, source.Quote, madeBy);
    }

    /// <summary>
    /// R6, R7: asks the model, checks, asks once more with the reason, and falls back on fill-in: when the model fails, takes too long or its
    /// question does not pass. Only a stop by the student comes out as a cancellation.
    /// </summary>
    public static async Task<PracticeQuestion> MakeAsync(int page, PracticeSource source, IConstrainedModelProvider? model, Random random, TimeSpan limit,
        CancellationToken ct = default, Action<string>? log = null)
    {
        if (model is null) return FillIn(page, source);
        string? problem = null;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(limit);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var raw = await model.CompleteConstrainedAsync(ChoiceSystem(source.Quote), ChoiceUser(source, problem), ChoiceOutput, budget.Token).ConfigureAwait(false);
                if (ReadChoice(raw) is not var (question, wrong)) problem = EvidencePick.IsChinese(source.Quote) ? "没有照格式写。" : "it was not in the form asked for.";
                else if ((problem = ChoiceProblem(source, question, wrong)) is null) return Choice(page, source, question, wrong, model.Id, random);
                log?.Invoke($"practice: page {page}, try {attempt + 1}: {problem}");
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log?.Invoke($"practice: page {page}, {model.Id}: {ex.GetType().Name}");
                break;
            }
        }

        return FillIn(page, source);
    }

    [GeneratedRegex(@"^\s*(?:[•▪●○■□◦‣⁃·*–—-]\s*|\(?[0-9a-zA-Z]{1,2}[.)、]\s+|[（(]?[一二三四五六七八九十]{1,2}[）)、]\s*)")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"\b(?:he|she|his|her|their)\b|[他她]", RegexOptions.IgnoreCase)]
    private static partial Regex Person();

    [GeneratedRegex(@"\b(?:not|never)\s+(?:be\s+)?(?:called|known\s+as|named)\s+(?:an?\s+|the\s+)?____|(?:不能|不可以?|不应该?|不是|不|并非|没有)(?:再|被)?(?:称为|称作|叫做|叫作|叫)\s*[“「]?____|(?:称为|称作|叫做|叫作|叫)\s*[“「]?____[”」]?的", RegexOptions.IgnoreCase)]
    private static partial Regex NotCalled();

    [GeneratedRegex(@"^(?:the|an?|one|some|each|all|both|most|many|another)\s+(?:\S+\s+){0,2}?of\s+(?:these|those|this|them)\b|^(?:this|these|those|that|it|they|he|she|such|the\s+(?:former|latter|above|following))\b|\brespectively\b|\b(?:mentioned|described|listed|shown|given|discussed)\s+(?:above|below|earlier|before)\b|(?:上面|前面|上文|下面)(?:提到|说|讲|列|所)|^(?:这|那|它|他|她|该|其|此|上述|以上|前者|后者|[一二三四五]是)|分别", RegexOptions.IgnoreCase)]
    private static partial Regex Leans();

    // a table-of-contents line, an address, a copyright line, a line of code or symbols
    [GeneratedRegex(@"\.{4,}|…{2,}|(?:\. ){4,}|https?://|www\.|\S+@\S+\.\w|©|\(c\)\s*\d{4}|all rights reserved|版权所有|[{}<>=]{2,}|;\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NotASentence();

    [GeneratedRegex(@"(?<![A-Za-z0-9_.,$]|[第×*^/]\s?|公元前?\s?|第\s?\d+\s?条第\s?)(?<n>\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)\s*-?(?:[%％℃°]|(?:per\s?cent|percent|percentage points?|times|people|persons|users|participants|steps?|stages?|phases?|types?|kinds?|levels?|layers?|parts?|groups?|elements?|items?|rows?|columns?|marks?|points?|credits?|hours?|minutes?|seconds?|milliseconds?|days?|weeks?|months?|years?|centuries|bits?|bytes?|ms|[kmgt]b|hz|[kmg]hz|km|cm|mm|kg|metres?|meters?|grams?|litres?|liters?|dollars?|ringgit)\b|个|种|类|次|步|条|项|层|级|位|人|名|组|篇|节课|天|周|星期|小时|分钟|秒|毫秒|(?<!\d{4}\s*)年(?!代)|个月|个世纪|分|米|厘米|毫米|公里|千克|公斤|克|升|元|倍|字节|字)", RegexOptions.IgnoreCase)]
    private static partial Regex NumberWithUnit();

    [GeneratedRegex(@"\b\p{Lu}[\p{L}0-9-[\u3400-\u9fff]]*(?:-[\p{L}0-9-[\u3400-\u9fff]]+)*(?:\s+(?:(?:of|and|for|the|in)\s+(?:the\s+)?)?\p{Lu}[\p{L}0-9-[\u3400-\u9fff]]*(?:-[\p{L}0-9-[\u3400-\u9fff]]+)*)+")]
    private static partial Regex CapitalWords();

    [GeneratedRegex(@"^(?:the|an?|in|on|at|by|for|this|these|if|when|while|as|both|each|every|all)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex LeadingArticle();

    [GeneratedRegex(@"\b(?:all|none|both|neither|any)\s+(?:of\s+)?(?:the\s+)?(?:above|these|options|them|answers)\b|以上(?:都|皆|全|均)|(?:都|皆|全|均)(?:对|不对|正确|错误|是|不是)$|^[a-d]\s*(?:和|and|&)\s*[a-d]$", RegexOptions.IgnoreCase)]
    private static partial Regex AllOrNone();
}
