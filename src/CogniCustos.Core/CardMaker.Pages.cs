using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The pages of real lectures (49 of MIT and Tsinghua, 919 pages, 12-24): two of three words the first rules found were no words to learn:
/// labels ("Challenge:", 「思路：」), pieces of figures, footers, half words.
/// </summary>
public static partial class CardMaker
{
    /// <summary>
    /// The pages without what is printed around their text: lines that stand on many pages (the course, the lecturer), page numbers, titles
    /// drawn twice for their shadow. A bullet whose sign the font does not name is one again, and a line that opens with a label is not
    /// joined to the line before it.
    /// </summary>
    public static IReadOnlyList<(int Page, string Text)> Readable(IReadOnlyList<(int Page, string Text)> pages)
    {
        var on = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, text) in pages)
            foreach (var key in Rows(text).Select(Key).Where(k => k.Length > 0).Distinct()) on[key] = on.GetValueOrDefault(key) + 1;
        var many = Math.Max(3, pages.Count / 5);
        return pages.Select(p => (p.Page, Page(p.Text))).ToList();

        string Page(string text)
        {
            var kept = new List<string>();
            foreach (var row in Rows(text))
            {
                if (PageNumber().IsMatch(row) || on.GetValueOrDefault(Key(row)) >= many && row.Length <= 100) continue;
                var line = OddBullet().Replace(Twice().Match(row) is { Success: true } twice ? twice.Groups["a"].Value : row, "• ");
                // "… best performance" + "There are two main approaches": a new sentence, though the one before has no full stop
                // and two lines that open with the same word are two points: 「文件是……集合」 「文件是……单位」
                if (Label().IsMatch(line) || kept.Count > 0 && char.IsLetter(kept[^1][^1]) && (Opens().IsMatch(line) || Alike(kept[^1], line))) line = "• " + line;
                kept.Add(line);
            }

            return string.Join('\n', kept);
        }

        static bool Alike(string before, string line) => before.TrimStart('•', ' ') is { Length: > 2 } first && line.Length > 2 && SearchTerms.IsCjk(line[0]) && first[..2] == line[..2];

        static IEnumerable<string> Rows(string? text) => (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0);
        static string Key(string line) => Regex.Replace(line, @"[\d\s]+", string.Empty).ToLowerInvariant();
    }

    /// <summary>What a lecture is about: the words of its pages' titles, and those that stand on three pages or more.</summary>
    /// <param name="asked">The form of a word the student typed: it is a topic wherever it stands.</param>
    internal sealed class Topics(IReadOnlyList<(int Page, string Text)> pages, string? asked = null)
    {
        private readonly List<string> _pages = pages.Select(p => " " + DefinitionSentences.Form(p.Text) + " ").ToList();
        private readonly List<string> _titles = pages.Select(p => " " + DefinitionSentences.Form(p.Text.Split('\n')[0]) + " ").ToList();

        /// <summary>A title has it.</summary>
        public bool Named(string term) => asked is not null && DefinitionSentences.Form(term) == asked || Whole(term) is { } whole && _titles.Any(t => t.Contains(whole, StringComparison.Ordinal));

        /// <summary>A title or three pages have it.</summary>
        public bool Has(string term) => Named(term) || Whole(term) is { } whole && _pages.Count(p => p.Contains(whole, StringComparison.Ordinal)) >= 3;

        private static string? Whole(string term) => DefinitionSentences.Form(term) is var form && form.Any(SearchTerms.IsCjk) ? form.Length > 1 ? form : null : form.Length > 2 ? " " + form + " " : null;
    }

    /// <summary>
    /// What lecture notes explain without the words of a definition: "Cohesion: how closely …" and 「僵尸进程：已经退出、还没有被父进程回收的进程」 when what
    /// follows the mark says what the word is, the parts of a counted list (「死锁的四个必要条件：互斥、…」), 「……，这叫饥饿。」, and a sentence that opens with
    /// the page's own title. The student takes out what is no word to learn (R1).
    /// </summary>
    internal static IEnumerable<(string Term, string Quote)> Explained(string? pageText, Topics? topics = null)
    {
        var lines = PracticeMaker.Lines(pageText);
        var labels = lines.Select(PracticeMaker.Plain).Select(l => ZhColon().Match(l)).Where(m => m.Success).Select(m => m.Groups["t"].Value.Trim()).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = PracticeMaker.Plain(lines[i]);
            var chinese = EvidencePick.IsChinese(line);
            if (PracticeMaker.AboutCourse(line) || line.Length > (chinese ? 90 : 220)) continue;
            // a slide's line without a full stop: "Files are variable-size byte sequences", 「命名管道是阻塞式的单向通信管道」, about what the lecture is about
            if (topics is not null && !(chinese && IsBrokenOff(i)) && (chinese ? ZhIsA() : IsA()).Match(line) is { Success: true } isA && !(chinese ? ZhNoWord() : NoWord()).IsMatch(isA.Groups["t"].Value)
                && (chinese ? topics.Named(isA.Groups["t"].Value) : isA.Groups["set"].Success || topics.Has(isA.Groups["t"].Value))) yield return (isA.Groups["t"].Value, line);
            if ((chinese ? ZhColon() : Colon()).Match(line) is not { Success: true } m) continue;
            var (term, meaning) = (m.Groups["t"].Value.Trim(), m.Groups["d"].Value.Trim());
            // 「成功：」「主流：」: two characters are a word to learn only when the lecture is about it
            if (chinese ? !ZhNoWord().IsMatch(term) && (term.Length > 2 || topics is null || topics.Named(term)) && ZhSaysWhat(meaning) || ZhCounted().IsMatch(term) && meaning.Count(c => c == '、') >= 2 && !meaning.Contains('？')
                    : !NoWord().IsMatch(term) && SaysWhat().IsMatch(meaning))
                yield return (term, line);
            // three of a kind: 「时间局部性：…」「空间局部性：…」「分支局部性：…」
            else if (chinese && term.Length is >= 4 and <= 10 && !ZhNoWord().IsMatch(term) && meaning.Length >= 14 && !meaning.Contains('？') && !meaning.Contains('、') && !ZhDoes().IsMatch(meaning)
                     && meaning.Count(SearchTerms.IsCjk) >= meaning.Length * 0.8 && labels.Count(l => l.Length > 2 && l[^2..] == term[^2..]) >= 3)
                yield return (term, line);
        }

        // 「线程是进程内的指令执」 beside a picture: no full stop, and the next line is no point of its own
        bool IsBrokenOff(int i) => !"。.！!".Contains(lines[i][^1]) && i + 1 < lines.Count && SearchTerms.IsCjk(lines[i + 1][0]) && lines[i].Length >= 0.8 * lines.Skip(Math.Max(0, i - 1)).Take(3).Max(l => l.Length);

        var title = lines.Count > 0 ? PracticeMaker.Plain(lines[0]) : string.Empty;
        // a slide's title and, right under it, what that is: "Cookies" / "A method for identifying web users …"
        if (lines.Count > 1 && TitleTerm().Match(title) is { Success: true } named && !NoWord().IsMatch(named.Groups["t"].Value)
            && PracticeMaker.Plain(lines[1]) is { Length: >= 25 and <= 220 } under && IsAKind().IsMatch(under)) yield return (named.Groups["t"].Value, under);
        foreach (var sentence in EvidencePick.Sentences(string.Join('\n', lines)).Select(PracticeMaker.Plain))
        {
            if (!EvidencePick.IsChinese(sentence) || !PracticeMaker.IsUsable(sentence) || PracticeMaker.AboutCourse(sentence)) continue;
            if (ZhCalled().Match(sentence) is { Success: true } called && !ZhNoWord().IsMatch(called.Groups["t"].Value)) yield return (called.Groups["t"].Value, sentence);
            // the title itself, and more than the title: 「最短作业优先每次挑运行时间最短的进程。」
            else if (title.Length is >= 2 and <= 12 && title.All(SearchTerms.IsCjk) && !ZhNoWord().IsMatch(title) && sentence.StartsWith(title, StringComparison.Ordinal)
                     && sentence.Length >= title.Length + 6 && sentence[title.Length] is not ('的' or '和' or '与' or '、' or '：')) yield return (title, sentence);
        }
    }

    /// <summary>What a sentence, or a slide's line without a full stop, says about the word it opens with.</summary>
    private static IEnumerable<(string Term, string Quote)> Told(string? pageText)
    {
        foreach (var source in PracticeMaker.Sources(pageText))
            if (source.From == PracticeAnswerFrom.Subject && IsWord(source.Answer) && Does().IsMatch(source.Quote)) yield return (source.Answer, source.Quote);
        var headings = PracticeMaker.Headings(pageText);
        foreach (var line in Open(pageText))
            if (!line.Contains('：') && !line.Contains(": ", StringComparison.Ordinal) && Does().IsMatch(line) && PracticeMaker.Subject(line, headings) is { } term && IsWord(term))
                yield return (term, line);
    }

    private static bool IsWord(string term) => !(EvidencePick.IsChinese(term) ? ZhNoWord() : NoWord()).IsMatch(term);

    /// <summary>The lines of a slide that say as much as a sentence and have no full stop.</summary>
    private static IEnumerable<string> Open(string? pageText) => PracticeMaker.Lines(pageText).Select(PracticeMaker.Plain)
        .Where(l => l.Length > 0 && (char.IsLetterOrDigit(l[^1]) || ")）”’\"".Contains(l[^1])) && !PracticeMaker.AboutCourse(l) && PracticeMaker.IsUsable(l + (EvidencePick.IsChinese(l) ? "。" : ".")));

    /// <summary>「……的进程」: one of its two outer clauses ends in the kind of thing it is, and it neither asks nor says what to do.</summary>
    private static bool ZhSaysWhat(string meaning)
    {
        if (meaning.Length < 8 || meaning.Contains('？') || meaning.Contains('?') || Regex.IsMatch(meaning, @"\d{4}\s*年|\d\s*月")) return false;
        var clauses = Regex.Split(Regex.Replace(meaning, @"（[^（）]*）|\([^()]*\)", string.Empty), "[，,；;。]").Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        return clauses.Count > 0 && !ZhDoes().IsMatch(clauses[0]) && (ZhKindOf().IsMatch(clauses[0]) || ZhKindOf().IsMatch(clauses[^1]) && !ZhIf().IsMatch(clauses[^1]));
    }

    // what a thing does or has; not "requires", "is used to construct the tree"
    [GeneratedRegex(@"\b(?:only\s+\w+|provides?|stores?|contains?|holds?|consists?\s+of|represents?|allows?|enables?|performs?|describes?|specif(?:y|ies)|defines?|returns?|creates?|takes?|manages?|controls?|converts?|combines?|measures?|maps?|translates?)\b|[一-鿿]", RegexOptions.IgnoreCase)]
    private static partial Regex Does();

    // no sentence that can stand on a card: "for example, …", "Moreover …", cut off before its end ("… that says what")
    [GeneratedRegex(@"^(?:for\s+example|e\.g|moreover|however|also|in\s+addition|thus|therefore|hence|then|so|but|and|or|note)\b|\b(?:what|who|how|where|when|which|that|the|an?|of|to|in|on|for|and|or|with|by|from|is|are)$|[，,、：:(（的和与或在把被对从及]$|是一[种个]\S{1,3}[。.]?$", RegexOptions.IgnoreCase)]
    private static partial Regex Loose();

    // a lecturer's opinion or a word to the class, not what the word means: "is a powerful force", "one of the worst", "what you get", 「同学们可以……」
    [GeneratedRegex(@"\b(?:we|our|us|you|your|I|my|let['’]?s)\b|\bone\s+of\s+the\s+(?:most|best|worst|main|biggest)\b|(?:\b(?:is|are)|[:–—-])\s+(?:an?\s+|the\s+)?(?:(?:very|really|quite|so|most)\s+)?(?:important|powerful|large|huge|big|great|good|bad|better|best|worst|hard|easy|difficult|nice|terrible|critical|crucial|useful|interesting|major|serious|natural|strong|weak|real)\s|我们|你们?|同学|大家|\d\.\d\s*[一-鿿]", RegexOptions.IgnoreCase)]
    private static partial Regex Judges();

    [GeneratedRegex(@"^(?:There|This|These|It|We|You|In|For|When|If|However|Note|Then|But|So)\s|^[A-Za-z_][A-Za-z_0-9]+\s*(?:是|指向|用于)")]
    private static partial Regex Opens();

    // the title of a slide, up to five words: "What is a Database", "The File System", "Cookies"
    [GeneratedRegex(@"^(?:what\s+(?:is|are)\s+)?(?:an?\s+|the\s+)?(?<t>[A-Za-z][\w+#/'’-]*(?: [\w+#/'’-]+){0,4}?)(?: ?\([A-Z][A-Za-z]{1,7}\))?\??$", RegexOptions.IgnoreCase)]
    private static partial Regex TitleTerm();

    // "A method for …", "An abstraction for storing …", "A DIRECTORY kept by …": a kind of thing and what sets it apart, not a whole sentence
    [GeneratedRegex(@"^(?!.*\?)(?!(?:(?!\b(?:that|which|who|whose|where|when|what|if|how|as)\b)[^.;,(])*\s(?:is|are|was|were|has|have|had|will|can|must|should|does|do)\s)an?\s+(?:[\w-]+\s+){1,3}?(?:for|that|which|who|of|to|with|by|used|kept|between|in|from|where)\s", RegexOptions.IgnoreCase)]
    private static partial Regex IsAKind();

    // "Tracks are sets of sectors", "Linux is a type of Unix", "“Token” is a data signal …": not "is a problem", "are a lot"
    [GeneratedRegex(@"^(?=.{22,220}$)(?!.*\?)(?:an?\s+|the\s+)?[“""]?(?<t>[A-Za-z][\w+#/'’-]+(?: [a-z][\w+#/'’-]*){0,2})[”""]?\s+(?:is|are)\s+(?:(?<set>(?:an?\s+)?(?:sets?|sequences?|collections?|groups?|lists?|[\w-]+\s+(?:[\w-]+\s+)?sequences?)\b)|an?\s+(?!(?:[\w-]+\s+){0,2}(?:problem|issue|advantage|disadvantage|good|bad|great|big|key|lot|must|way|mistake|reason|example|difference|challenge|goal|question|concern|benefit|drawback|matter|fact|result|function|little|bit)\b)\w)", RegexOptions.IgnoreCase)]
    private static partial Regex IsA();

    [GeneratedRegex(@"^(?<t>[一-鿿A-Za-z][一-鿿A-Za-z0-9_-]{1,9}?)\s*(?:（[^（）]{1,40}）|\([^()]{1,40}\))?\s*是(?!否|不|为了|因为|由于|怎么|什么|哪|如何|可以|否则|很|非常|异步|同步|要)(?!.*[？?])\S.{6,80}(?<![的和与或在是把被对从及了时，、：])$")]
    private static partial Regex ZhIsA();

    [GeneratedRegex(@"^(?:如果|若|当|为了|因为|由于|而且|并且|所以)")]
    private static partial Regex ZhIf();

    // "12", "- 12 -", "Page 8", "Lecture 4 -- Page 8", 「第 8 页」
    [GeneratedRegex(@"^\W*(?:(?:lecture|chapter|unit|week)\s*\d+\W*)?(?:page|slide|p\.|第)?\s*\d{1,4}\s*(?:页|/\s*\d{1,4}|of\s+\d{1,4})?\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex PageNumber();

    // "Cookies Cookies": a title and its shadow
    [GeneratedRegex(@"^(?<a>\S.{1,60}?)\s+\k<a>$")]
    private static partial Regex Twice();

    [GeneratedRegex(@"^[-�❑❖➢➤✓✔★☆◆◇▶►▸¾Ø§]\s*|^o\s+(?=\S)")]
    private static partial Regex OddBullet();

    [GeneratedRegex(@"^(?:[一-鿿A-Za-z][一-鿿A-Za-z0-9_+#/ （）()-]{1,15}[：:]|[A-Za-z][A-Za-z+#/'’-]*(?: [A-Za-z+#/'’-]+){0,3}:)\s*\S")]
    private static partial Regex Label();

    // "Cohesion: how closely …", "Mutex – a lock that …": at most four words before the mark, at least four after it
    [GeneratedRegex(@"^(?<t>[A-Za-z][A-Za-z+#/'’-]+(?: [A-Za-z+#/'’-]+){0,3}(?: ?\([A-Z][A-Za-z]{1,7}\))?)(?:\s?:| [–—-])\s+(?<d>(?:\S+\s+){3,}\S.*)$")]
    private static partial Regex Colon();

    [GeneratedRegex(@"^(?<t>[一-鿿A-Za-z][一-鿿A-Za-z0-9_+#/ -]{1,13})\s*(?:（[^（）]{1,40}）|\([^()]{1,40}\))?\s*(?:[：:]|——?)\s*(?<d>.{8,})$")]
    private static partial Regex ZhColon();

    // "a lock that …", "re-ordering operators …", "how closely …"; not "the web is slow" (a sentence of its own) and not a question
    [GeneratedRegex(@"^(?!.*\?)(?:how\s+\w+ly\s|(?!(?:(?!\b(?:that|which|who|whose|where|when|what|if|how|as)\b)[^.;,(])*\s(?:is|are|was|were|has|have|had|will|can|must|should|does|do)\s)(?:(?:an?|the|any)\s+[A-Za-z]|(?!(?:during|nothing|something|anything|everything|using|being|having|thing|floating|following|remaining|existing|according|assuming|including)\b)[A-Za-z][a-z-]*ing\s(?=.*\b(?:an?|the|of|in|at|to|for|with|that|which|and|or|among)\b)|Looping\s))", RegexOptions.IgnoreCase)]
    private static partial Regex SaysWhat();

    // the end of a clause that names a kind of thing
    [GeneratedRegex(@"\S\s*的\s*(?!.*(?:进行|处理$|管理$|调度$|规则$|难度|开销|行为$|问题$))[^的\s？?]{2,7}$|^(?:一种|一类|一组|一段)\S{6,}$")]
    private static partial Regex ZhKindOf();

    [GeneratedRegex(@"^(?:如果|若|只|将|把|当(?!前)|通过|使|让|可|能|会|不|没|是否|为了|因为|由于|但|而|并|在|从|对|利用|采用|删除|获取|设置|返回|需|要|应|请|按|根据|例|比如|怎|如何|为什么|什么|有|增|减|提高|降低|保证|实现|支持|避免|防止|写入|释放|更新|标记)")]
    private static partial Regex ZhDoes();

    // before a colon but no word to learn: labels, the course's own words, the start of a sentence
    [GeneratedRegex(@"^(?:notes?|ex|e\.g|for|dates?|times?|venue|place|lecturer|instructor|tutor|week|chapter|section|part|unit|lecture|figure|fig|table|warning|remember|assignment|labs?|due|e-?mail|office|room|why|how|what|when|where|who|which|if|but|and|or|so|then|not|no|yes|it|its|this|that|these|those|there|here|we|you|they|he|she|i|first|second|third|next|last|finally|also|today|copyright|total|better|enter|new|other|more|some|all|each|every|many|most|several|such|common|simple|typical|various|different|both|lemma|theorem|proof|corollary|claim|fact|subtlety|intuition|correctness|strategy|property|recall|invariant|question|task|turns)\b|\b(?:there|said|says|of|for|to|in|on|with|by|from|as|at|setup|examples?|topics?|objectives?|aims?|goals?|questions?|answers?|hints?|exercises?|references?|sources?|(?:dis)?advantages?|pros|cons|steps?|input|output|results?|summary|agenda|outline|contents?|tips?|links?|points?|purpose|definition|problems?|solutions?|reading|homework|recap|review|outcomes?|idea|approach|motivation|benefits?|issues?|challenges?|implications?|implementation|options?|rules?|cases?|reasons?|assumptions?|observations?|conclusions?|notation|competition|provides|supports|displays|shows|stores|returns|sends|reads|writes|keeps|holds|runs|uses|allows|means\s+\S+|contains|includes|has|means)$", RegexOptions.IgnoreCase)]
    private static partial Regex NoWord();

    [GeneratedRegex(@"第|的|^具有|^(?:实验|方法|方案|阶段|任务|情况|作业|案例|层次|类型|模式|步骤|问题|部分|选项|练习)\s*[一二三四五六七八九十\dA-Z]|^(?:奖|比赛|课程|考核|成绩|助教|评分)|^(?:注|时间|日期|地点|教室|老师|讲师|作业|要求|步骤|题目|答案|解答|参考|来源|提示|重点|难点|总结|小结|复习|目录|提纲|输入|输出|原因|练习|思考|备注|程序|系统|用户|操作)$|^(?:例|如|这|那|它|他|她|我|你|其|该|此|同一|另|也|就|还|又|所以|因为|如果|但|对|在|从|把|被|让|当|通过|关于|详细|以上|以下)|(?:是|有|为|了|如下|包括|例如|比如|时|时候|以后|之后|之前|思路|方法|方式|办法|做法|功能|作用|意义|挑战|优势|劣势|规则|原则|时机|背景|动机|现象|策略|优点|缺点|特点|好处|坏处|结果|结论|目的|目标|关系|区别|问题|例子|示例|情况|经验|假设|要点|内容|概念|特征|本质|定义|描述|说明|比较|分类|过程|流程|步骤|代价|开销|条件)$")]
    private static partial Regex ZhNoWord();

    // 「死锁的四个必要条件」
    [GeneratedRegex(@"^\S{2,8}的?[两三四五六七八九十]\s*(?:个|种|类|大|条|项)?\S{0,4}(?:条件|原则|阶段|要素|特征|特性|类型|状态|性质|层次|步骤)$")]
    private static partial Regex ZhCounted();
}
