using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, the sixth set of conversations on the real 3B: a question with a word of the lectures in it went to the chat and was answered from the model's memory, because of what stood
/// round the word ("昨天听课没跟上，等待图是拿来干嘛的", "move on: whats a safe state"). Here: what only leads to the question, the lecture's word in it, and the plan's weeks beside a thing.
/// </summary>
public static partial class StudyTurn
{
    private static readonly Regex Scene = Words(
        @"^(?:(?:我|俺)?(?:昨天|今天|上周|上次|刚才?|那天|这周)?(?:我)?(?:听课|上课|那节课|那讲|课上)?(?:我)?(?:没(?:太|怎么)?(?:跟上|听懂|听明白|听到|听清|来|去)|走神了?|睡着了?|错过了?|缺课了?|请假了?)了?"
        + @"|(?:好|行|嗯)?(?:回到|继续|接着)(?:刚才|前面|正题|资料|讲义|上课)?(?:的|那)?(?:问题|内容|话题)?(?:上)?|换(?:一)?个(?:话题|问题)"
        + @"|(?:ok(?:ay)?\s+|right\s+|now\s+)?(?:back\s+to\s+(?:it|that|work|the\s+(?:lecture|slides|notes))|moving\s+on|move\s+on|next\s+question|new\s+question|anyway|i\s+(?:missed|skipped|zoned\s+out|was\s+lost|couldn'?t\s+follow)\b[^,:]{0,30}))\s*[，,：:；;。.!！]\s*(?=\S{3})");

    /// <summary>「昨天听课没跟上，」, "ok back to it,", "move on:" say nothing of what is asked.</summary>
    public static string WithoutScene(string message) => Scene.Replace(message ?? string.Empty, string.Empty, 1);

    private static readonly Regex Back = Words(@"^(?:(?:ok(?:ay)?|right|now|so|and)[,\s]+)*back\s+to\s+(?:it|that|this|the\s+(?:lecture|slides|notes|question))\b|^(?:好|行|嗯)?(?:回到|继续|接着)(?:刚才|前面|正题|资料|讲义)");
    private static readonly Regex SoToo = Words(@"^.{1,14}?(?:也|还)(?:是|会)?(?:这样|一样|这么|如此)(?:的)?(?:吗|么)?$|^(?:is\s+it|is\s+that|does\s+it\s+work)\s+(?:the\s+same|like\s+that)\s+(?:as\s+)?(?:for|with|on|in)\s+.{2,24}?(?:\s+too)?$|^does\s+.{2,24}?\s+do\s+(?:that|it|this|the\s+same)(?:\s+too)?$");
    private static readonly Regex ThatThing = Words(@"^(?:刚才?|刚刚|前面|上面)(?:说|问|讲|聊)?(?:的|到的)?(?:那个|那|这个)?(?<x>[^，,]{1,12}?)(?:的?(?:那个)?问题|那个|那里)?[，,\s]*(?<w>(?:是)?在?(?:哪|第几)(?:一|个)?(?:讲|页|份|章|课|里)(?:里|上)?(?:讲|写|说|提)?(?:过|到|的)*)$");
    private static readonly Regex GoodSide = Words(@"好处|优点|优势|长处|好在哪|\b(?:advantages?|benefits?|pros|strengths?|good\s+(?:points?|sides?))\b");
    private static readonly Regex BadSide = Words(@"坏处|缺点|不足|毛病|弊端|短处|缺陷|劣势|啥不好|什么不好|\b(?:disadvantages?|drawbacks?|downsides?|cons|limitations?|weakness(?:es)?|bad\s+(?:points?|sides?))\b");

    /// <summary>「索引是第几周讲的，那周之后隔多久小测」: only a course plan counts its weeks, whatever else the sentence has of days.</summary>
    public static bool AsksPlanWeek(string message) => PlanWeek.IsMatch(message);

    private static readonly Regex PlanWeek = Words(@"第几周(?:讲|教|学|上|有|考)?|哪一?周(?:讲|教|学)|\b(?:which|what)\s+week\s+(?:do\s+we\s+(?:do|learn|cover)|is\s+.{2,24}\s+(?:taught|covered))\b");

    /// <summary>"is a safe state the same as no deadlock": the first of the two; null when nothing is asked so.</summary>
    public static string? HeldAgainst(string question) => SameAs.Match(Lead.Replace(question.Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m && m.Groups["a"].Value.Trim() is { Length: > 2 } a && !Pronoun.IsMatch(a) && a.Split(' ').Length <= 3 ? a : null;

    /// <summary>The terms of a Chinese question that the pages have only in English, with the English of each.</summary>
    public static IReadOnlyList<(string Chinese, string English)> InEnglish(string question, IReadOnlyList<KnowledgeHit> used) =>
        !question.Any(SearchTerms.IsCjk) ? [] : StudyGlossary.Rows.Where(r => r.Topic && r.English.Any()).Select(r => (Chinese: r.Chinese.OrderByDescending(z => z.Length).FirstOrDefault(z => question.Contains(z, StringComparison.Ordinal)) ?? string.Empty, English: r.English.First(), Row: r))
            .Where(t => t.Chinese.Length > 1 && !used.Any(h => t.Row.Chinese.Any(z => (h.Text ?? h.Snippet).Contains(z, StringComparison.Ordinal))) && used.Any(h => (h.Text ?? h.Snippet) is var text && text.Count(SearchTerms.IsCjk) * 5 < text.Length))
            .Select(t => (t.Chinese, t.English)).ToList() is var terms ? terms.Where(t => !terms.Any(o => o.Chinese.Length > t.Chinese.Length && o.Chinese.Contains(t.Chinese, StringComparison.Ordinal))).Take(3).ToList() : [];

    /// <summary>「一个线程崩溃，整个进程会不会跟着崩溃」 without the words that only join it: no page has them, and its sentence was not found.</summary>
    public static string Plainly(string question) => question.Any(SearchTerms.IsCjk) ? Regex.Replace(question, "整个|会不会|是不是|能不能|跟着|一起|也会|就会|难道|到底", string.Empty) : question;

    /// <summary>"fine, lecture 7 then" after a lecture that is not there: what it says is asked. Null when more is said than the lecture.</summary>
    public static string? BareLecture(string message, string? before) => Regex.Replace(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty), @"\s+(?:then|instead)$|吧$", string.Empty, RegexOptions.IgnoreCase) is var t && Lecture.Match(t) is { Success: true } bare && bare.Length == t.Length
        ? t.Any(SearchTerms.IsCjk) ? $"{CourseIn(before ?? string.Empty)}{t}讲了什么" : $"what does {t} say{(CourseIn(before ?? string.Empty) is { } course ? " for " + course : string.Empty)}" : null;

    /// <summary>"ok back to it, …", 「回到刚才的，…」: said after something else, about what was asked before that.</summary>
    public static bool Returns(string message) => Back.IsMatch((message ?? string.Empty).Trim());

    /// <summary>"what about the customers table", 「那长期的呢」: the same question about another thing.</summary>
    public static bool AsksOfAnother(string message) => Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty) is var t && WhatAbout.Match(t) is { Success: true } m && !Part.IsMatch(m.Groups["x"].Value) && !OtherWords.IsMatch(t);

    /// <summary>「刚才那个线程的问题，在第几页讲的」: its place is asked; null when it is no such sentence, or nothing like it was asked before.</summary>
    public static string? PlaceOfThat(string message, string? before) => before is not null && ThatThing.Match((message ?? string.Empty).Trim().TrimEnd(Ends)) is { Success: true } m && before.Contains(m.Groups["x"].Value.Trim(), StringComparison.OrdinalIgnoreCase) ? "在第几页" : null;

    private static readonly Regex Rated = Words(@"^(?<t>[a-z][\w\- ]{1,30}?)(?:\s+(?:crash|fail|run|happen|occur|break|die|stop|change)(?:s|es)?)?\s+(?:only\s+|about\s+)?(?<r>(?:once|twice)(?:\s+or\s+twice)?\s+(?:a|an|per|every)\s+(?:second|minute|hour|day|week|month|year))$");
    private static readonly Regex RateIn = new(@"\b(?:once|twice)\s+(?:a|an|per|every)\s+(?:second|minute|hour|day|week|month|year)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"linux crashes once a week": the thing and how often it is said to happen.</summary>
    public static (string Thing, string Rate)? RateOf(string claim) => Rated.Match(claim.Trim().TrimEnd(Ends)) is { Success: true } m ? (m.Groups["t"].Value.Trim(), m.Groups["r"].Value) : null;

    /// <summary>What a page says of that thing, in its own part of a list ("MVS crashes once a year, Linux once a month"); null when no page has it, or two say different things.</summary>
    public static (string Rate, string Line, KnowledgeHit Hit)? RateSaid(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var found = pages.SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).SelectMany(s => Regex.Split(s, @"[,;，；()（）]|\s[–-]\s")).Where(p => Holds(p, thing) && RateIn.IsMatch(p)).Select(p => (Rate: Regex.Replace(RateIn.Match(p).Value, @"\s+", " ").ToLowerInvariant(), Line: p.Trim(), Hit: h))).ToList();
        return found.Select(f => f.Rate).Distinct().Count() == 1 ? found[0] : null;
    }

    /// <summary>The page with the most words of a question; null when that is less than half of them.</summary>
    public static KnowledgeHit? Best(string question, IReadOnlyList<KnowledgeHit> pages)
    {
        var words = SearchTerms.ForIndex(question).Where(w => w.Length > 1).Distinct().ToList();
        if (words.Count == 0 || pages.Count == 0) return null;
        var (hit, count) = pages.Select(h => (h, SearchTerms.ForIndex(h.Text ?? h.Snippet).ToHashSet(StringComparer.Ordinal) is var on ? words.Count(on.Contains) : 0)).MaxBy(p => p.Item2);
        return count * 2 >= words.Count ? hit : null;
    }

    /// <summary>The pages headed by the good or the bad sides of the thing asked about, one of each that is asked; empty when no page is.</summary>
    public static IReadOnlyList<KnowledgeHit> SidesOf(string question, IReadOnlyList<KnowledgeHit> pages)
    {
        var bare = BadSide.Replace(GoodSide.Replace(question, " "), " ");
        var words = Regex.Matches(bare, "[\u4e00-\u9fff]{2,}").SelectMany(m => Enumerable.Range(0, m.Length - 1).Select(i => m.Value.Substring(i, 2))).Where(w => !w.Any(c => "有啥什么是又的呢吗和跟都那这哪些了".Contains(c)))
            .Concat(Regex.Matches(bare, "[A-Za-z]{4,}").Select(m => m.Value).Where(w => !SubjectAsked.IsEveryday(w) && !Regex.IsMatch(w, "^(?:what|does|have|with|from|that|this|there|them|were)$", RegexOptions.IgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (words.Count == 0) return [];
        KnowledgeHit? Headed(Regex side) => pages.Select(h => (Hit: h, Head: string.Join("\n", (h.Text ?? h.Snippet).Split('\n').Where(l => l.Trim().Length > 0).Take(2))))
            .Where(p => side.IsMatch(p.Head)).Select(p => (p.Hit, Count: words.Count(w => p.Head.Contains(w, StringComparison.OrdinalIgnoreCase)))).Where(p => p.Count * 5 >= words.Count * 3).OrderByDescending(p => p.Count).Select(p => p.Hit).FirstOrDefault();
        return new[] { GoodSide.IsMatch(question) ? Headed(GoodSide) : null, BadSide.IsMatch(question) ? Headed(BadSide) : null }.OfType<KnowledgeHit>().Distinct().ToList();
    }

    public static bool IsLettered(string term) => Lettered.IsMatch(term);

    /// <summary>Asks for weeks of a course plan and nothing else: 「银行家算法第几周讲来着，跟死锁一周吗」. 「一周」 is no day of the student's there.</summary>
    public static bool OnlyWeeks(string message) => WeeksAsked(message) is not null || PlanClause.In(message) is { All: true, Clauses: { Count: > 0 } weeks } && weeks.All(c => c.Kind == PlanClause.Want.Week);

    private static readonly Regex Lettered = new(@"(?<![A-Za-z])[A-Z][A-Za-z0-9+]{0,2}\s*[锁树表]", RegexOptions.CultureInvariant);

    private static readonly Regex WhoMade = Words(@"(?:谁|哪个人|什么人)(?:最早|先)?(?:发明|提出|想出来?|发现)|(?:发明|提出)(?:者|的人)?是谁|\bwho\s+(?:first\s+)?(?:invented|came\s+up\s+with|discovered|proposed|introduced)\b");
    private static readonly Regex Made = Words(@"发明|提出|\b(?:invent|propos|introduced\s+by|discover)");

    /// <summary>「这是谁提出的」: asked of a thing, and no sentence of the pages says who.</summary>
    public static bool AsksWhoMade(string message) => WhoMade.IsMatch(message);

    public static bool SaysWhoMade(string thing, IReadOnlyList<KnowledgeHit> pages) => pages.Any(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Any(s => Made.IsMatch(s) && Speaks(s, thing)));

    private static readonly Regex YesOrNo = Words(@"^(?<c>.{4,40}?)(?:吗|么|不|不能)$|^(?:does|do|can|will)\s+(?<c>.{6,60})$");

    /// <summary>「两段锁协议能防死锁不」 as the sentence that would be a yes. Null when it is no such question.</summary>
    public static string? AsYes(string question) => YesOrNo.Match(Lead.Replace(question.Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m && !Regex.IsMatch(m.Groups["c"].Value, @"什么|啥|哪|怎|几|多少|谁") && Regex.IsMatch(m.Value, @"能|会|可以|需要|是|^\w+\s") ? m.Groups["c"].Value.Trim() : null;

    private const string Small = "的了是在有个这那吗呢啊吧什么怎哪几多我你他它和跟与或也就都还不没要能会可以把被给从到";

    /// <summary>A word of the lectures in the question: letters like TLB, a row of the terms table, three characters or two words in a row that a page has. What the guide says too is none.</summary>
    public static string? TermIn(string question, IReadOnlyList<KnowledgeHit> lectures, string guide)
    {
        if (lectures.Count == 0) return null;
        var texts = lectures.Select(h => h.Text ?? h.Snippet).ToList();
        // of several the one on the fewest pages: 「X 锁能几个事务一起拿吗」 is about the lock
        var found = new List<(string Said, int Pages)>();
        void Try(string said, IReadOnlyList<string> names, bool guideToo)
        {
            if (guideToo && names.Any(n => Holds(guide, n))) return;
            if (texts.Count(t => names.Any(n => Holds(t, n))) is > 0 and var pages) found.Add((said, pages));
        }

        foreach (Match m in Acronym.Matches(question))
            if (m.Value is not ("OS" or "PDF" or "AI" or "OK" or "PPT" or "USM")) Try(m.Value, [m.Value], false);
        foreach (Match m in Lettered.Matches(question)) Try(m.Value, [m.Value], true);   // "X 锁", "B+ 树"
        var courses = StudyGlossary.CoursesIn(question);
        var index = " " + string.Join(' ', SearchTerms.ForIndex(question)) + " ";
        foreach (var row in StudyGlossary.Rows.Where(r => r.Topic && !courses.Contains(r)))
            if ((row.Chinese.FirstOrDefault(z => z.Length > 1 && question.Contains(z, StringComparison.Ordinal)) ?? row.English.FirstOrDefault(e => e.Length > 3 && index.Contains(" " + e + " ", StringComparison.Ordinal))) is { } said) Try(said, row.Chinese.Concat(row.English).ToList(), true);
        if (found.Count > 0) return found.MinBy(f => f.Pages).Said;
        for (var length = 5; length >= 3; length--)
            for (var i = 0; i + length <= question.Length; i++)
                if (question.Substring(i, length) is var run && run.All(SearchTerms.IsCjk) && !run.Any(c => Small.Contains(c)) && texts.Any(t => t.Contains(run, StringComparison.Ordinal)) && !guide.Contains(run, StringComparison.Ordinal)) return run;
        var words = Regex.Matches(question, "[A-Za-z][A-Za-z\\-]+").Select(m => m.Value).ToList();
        for (var i = 0; i + 1 < words.Count; i++)
            if (words[i].Length > 3 && words[i + 1].Length > 3 && !SubjectAsked.IsEveryday(words[i]) && $"{words[i]} {words[i + 1]}" is var two && question.Contains(two, StringComparison.OrdinalIgnoreCase) && texts.Any(t => Holds(t, two)) && !Holds(guide, two)) return two;
        return null;
    }

    /// <summary>「更新丢失」 where the page says 「丢失更新」: the two halves of a word of four, the other way round. Null when nothing is.</summary>
    public static (string From, string To)? Swapped(string question, IReadOnlyList<KnowledgeHit> lectures)
    {
        var texts = lectures.Select(h => h.Text ?? h.Snippet).ToList();
        for (var i = 0; i + 4 <= question.Length; i++)
            if (question.Substring(i, 4) is var run && run.All(SearchTerms.IsCjk) && !run.Any(c => Small.Contains(c)) && run[2..] + run[..2] is var other && other != run
                && texts.Any(t => t.Contains(other, StringComparison.Ordinal)) && !texts.Any(t => t.Contains(run, StringComparison.Ordinal))) return (run, other);
        return null;
    }

    private static readonly Regex OneAndSame = Words(@"^(?<a>.{2,14}?)(?:和|跟|与)(?<b>.{2,14}?)(?:其实|根本|应该|就|都)*是?(?:一回事|一样的?|一个(?:东西|意思)|同一(?:个东西|回事|个意思))$|^(?<a>[^,]{2,30}?)\s+(?:and|is|equals)\s+(?<b>[^,]{2,30}?)\s+(?:are|mean)?\s*(?:the\s+same(?:\s+thing)?|identical)$|^(?<a>[^,]{2,30}?)\s+(?:is|means)\s+the\s+same\s+(?:thing\s+)?as\s+(?<b>[^,]{2,30})$");

    /// <summary>「丢失更新和脏读是一回事」: the two that are said to be one.</summary>
    public static (string A, string B)? SaidSame(string claim) => OneAndSame.Match(claim) is { Success: true } m ? (m.Groups["a"].Value.Trim(), m.Groups["b"].Value.Trim()) : null;

    private static readonly Regex Number = Words(@"第\s*(?<n>\d{1,2}|[一二三四五六七八九十]{1,3})\s*[讲章课]|(?:lectures?|lec|chapters?|ch)[\s_\-]*(?<n>\d{1,2})(?!\d)");
    private static readonly Regex OfContent = Words(@"(?:讲|说|写)(?:了|的是|的)*(?:什么|啥|哪些)|内容|总结|概括|\b(?:about|cover(?:s|ed)?|says?|summar\w+|in\s+it|contents?)\b");

    /// <summary>The number of the lecture a sentence or a file's name has; 0 when it has none.</summary>
    public static int LectureNumber(string text) => Number.Match(text) is { Success: true } m ? int.TryParse(m.Groups["n"].Value, out var n) ? n : NumberOf(m.Groups["n"].Value) : 0;

    /// <summary>「第九讲讲了什么」, "lecture 9, what is it about": the whole of a lecture is asked.</summary>
    public static bool AsksLecture(string question) => OfContent.IsMatch(Number.Replace(question, " "));

    private static readonly Regex PartOf = Words(@"^(?:它的?|这一?讲的?|里面的?)?第\s*(?<n>[一二三四五六七八九\d])\s*(?:部分|节|小节)(?:讲|说|写|是)?(?:了|的是|的)?(?:什么|啥|呢)?$|^(?:and\s+|what(?:'s|\s+is|\s+does)?\s+)*(?:its|the)\s+(?<n>first|second|third|fourth|fifth)\s+(?:part|section)(?:\s+(?:about|say|cover))?$");

    /// <summary>「第三部分讲什么」, "its third part", of the lecture talked of; 0 when it is not asked.</summary>
    public static int PartAsked(string message) => PartOf.Match(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m ? m.Groups["n"].Value.ToLowerInvariant() switch
        { "first" => 1, "second" => 2, "third" => 3, "fourth" => 4, "fifth" => 5, var n => int.TryParse(n, out var d) ? d : NumberOf(n) } : 0;

    /// <summary>The section "3. Page replacement" of a lecture, to the next number or the end of its page.</summary>
    public static (string Text, KnowledgeHit Hit)? Section(int number, IReadOnlyList<KnowledgeHit> pages)
    {
        foreach (var hit in pages)
        {
            var lines = (hit.Text ?? hit.Snippet).Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var from = lines.FindIndex(l => Regex.IsMatch(l, $@"^{number}\s*[.、．]\s*\D"));
            if (from >= 0) return (string.Join('\n', lines.Skip(from).TakeWhile((l, i) => i == 0 || !Regex.IsMatch(l, @"^\d{1,2}\s*[.、．]\s*\D"))), hit);
        }

        return null;
    }

    private static readonly Regex OtherTongue = Words(@"^(?<t>.{0,14}?)(?:这个?词|这个)?的?(?:用)?(?:英文|英语|中文)(?:名字?|单词)?(?:是|叫|怎么)(?:什么|啥|说|写|讲|叫)?(?:来着)?$|^(?:what(?:'s|\s+is)|how\s+do\s+(?:you|i)\s+say)\s+(?<t>.{2,30}?)\s+(?:called\s+)?in\s+(?:chinese|english)$");

    /// <summary>「这个词英文是啥」, "what's starvation in Chinese": the thing, empty for the one talked of. Null when no other language is asked for.</summary>
    public static string? OtherName(string message) => OtherTongue.Match(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m
        ? m.Groups["t"].Value.Trim() is var t && Regex.IsMatch(t, "^(?:它|这|那|这个|那个|it|that|this)$", RegexOptions.IgnoreCase) ? string.Empty : t : null;

    private static readonly Regex TaughtWhere = Words(@"^(?<t>.{2,16}?)(?:这个|这部分)?(?:是|都)?在(?:哪|第几)(?:里|儿|一|个)?(?:讲|页|份|章|课|课件|讲义|资料)?(?:里|上|中)?(?:有)?(?:讲|写|提|说|出现)(?:过|到|了)?的?$|^(?:in\s+)?(?:which|what)\s+(?:lecture|page|file|slides?|chapter)\s+(?:covers?|has|explains?|mentions?|is)\s+(?<t>.{2,30}?)(?:\s+(?:in|on))?$|^where\s+(?:is|are|do\s+(?:they|we)\s+(?:cover|do|learn))\s+(?<t>.{2,30}?)(?:\s+(?:covered|explained|taught|mentioned|written))$");

    /// <summary>「索引到底在哪讲的」, "where is ageing covered": the thing whose place is asked.</summary>
    public static string? PlaceOf(string question) => TaughtWhere.Match(Lead.Replace(question.Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m && m.Groups["t"].Value.Trim() is { Length: > 1 } t && !Regex.IsMatch(t, "^(?:它们?|这个|那个|it|that|they)$", RegexOptions.IgnoreCase) && Course(t) is null ? t : null;

    private static readonly Regex BesideThing = Words(
        @"^(?<t>.{2,14}?)(?:那(?:一)?(?:讲|章|周|课|部分))?的?(?:之|以)?(?:(?<a>前)|(?<b>后))面?(?:(?<n>[一两二三四\d])周)?(?:讲|上|学|是)(?:的是|的|了)?(?:什么|啥|哪些)$"
        + @"|^(?:and\s+)?what\s+(?:comes|do\s+we\s+(?:do|have|cover)|is|was)\s+(?:right\s+|straight\s+|just\s+)?(?:(?<b>after)|(?<a>before))\s+(?:the\s+)?(?<t>.{2,30}?)$"
        + @"|^(?:and\s+)?(?:what\s+about\s+|what(?:'s|\s+is)\s+(?:in\s+)?)?(?:the\s+)?week\s+(?:(?<b>after)|(?<a>before))\s+(?:the\s+)?(?<t>.{2,30}?)$");
    private static readonly Regex InThePlan = Words(@"\s+(?:in|on|for)\s+(?:the\s+|my\s+)?(?:[\w ]{2,20}\s+)?(?:plan|schedule|course|class|outline)$");
    private static readonly Regex Onwards = Words(@"^(?:那|从那|再)*(?:往|向)?(?:(?<a>前)|(?<b>后))面?(?:再)?(?:数)?(?<n>[一两二三四\d])周(?:讲|上|学|是)?(?:的是|的|了)?(?:什么|啥|哪些)?$|^(?:and\s+)?(?:what\s+(?:is|comes|do\s+we\s+do)\s+)?(?<n>one|two|three|four|\d)\s+weeks?\s+(?:(?<b>after|later|on)|(?<a>before|earlier))(?:\s+that)?$");
    private static readonly Regex Until = Words(@"^(?:and\s+)?how\s+(?:many\s+weeks|long)\s+(?:is\s+it\s+)?(?:until|till|to|before)\s+(?:the\s+)?(?<t>.{2,30}?)(?:\s+(?:from|after)\s+(?:there|then|that|it))?$|^(?:那|从那)*(?:离|距离|到)(?<t>.{2,12}?)(?:还)?(?:有|隔|差)?(?:多少|几)(?:个)?(?:周|星期)$");

    /// <summary>What stands in the plan beside a thing: 「SQL 那讲在第几周，再往后两周讲啥」, "what comes after deadlock in the OS plan, and how many weeks until the project demo from there".
    /// Step 0: the week of the thing itself; Next: the week that follows in the plan, however far; To: the thing the weeks are counted to.</summary>
    public static (string Thing, IReadOnlyList<(int Step, bool Next, string? To)> Asked)? WeeksAsked(string question)
    {
        var pieces = PlanClause.Pieces(question);
        if (pieces.Count is 0 or > 3) return null;
        var (thing, asked) = (string.Empty, new List<(int, bool, string?)>());
        foreach (var piece in pieces)
        {
            var t = Lead.Replace(piece, string.Empty);
            if (asked.Count > 0 && Onwards.Match(t) is { Success: true } on) asked.Add((Sign(on) * Many(on), false, null));
            else if (asked.Count > 0 && Until.Match(t) is { Success: true } until) asked.Add((0, false, until.Groups["t"].Value.Trim()));
            else if (asked.Count == 0 && BesideThing.Match(InThePlan.Replace(t, string.Empty)) is { Success: true } beside)
            {
                thing = beside.Groups["t"].Value.Trim();
                asked.Add((Sign(beside) * Many(beside), !beside.Groups["n"].Success && !t.Contains("week", StringComparison.OrdinalIgnoreCase), null));
            }
            else if (asked.Count == 0 && pieces.Count > 1 && WeekAsked.Topic(t) is { } topic) { thing = topic; asked.Add((0, false, null)); }
            else return null;
        }

        return asked.All(a => a is (0, _, null)) ? null : (WithoutCourse(thing), asked);

        static int Sign(Match m) => m.Groups["a"].Success ? -1 : 1;
        static int Many(Match m) => m.Groups["n"] is { Success: true } n ? n.Value.ToLowerInvariant() switch { "one" => 1, "two" => 2, "three" => 3, "four" => 4, var v => int.TryParse(v, out var d) ? d : NumberOf(v) } : 1;
    }

    private static readonly Regex MineThatWeek = Words(@"^(?:那么?|嗯|哦)?[，,\s]*(?:那|这)一?周(?:我)?(?:还)?有(?:什么|啥|没有|别的|其他)*(?:事|安排|课|活动)(?:吗|么|没)?$|^(?:do\s+i|am\s+i|have\s+i)\b.{0,30}\bthat\s+week$");

    /// <summary>「那周我有别的事吗」 after a week of a plan, which has a number and no date.</summary>
    public static bool AsksMineThatWeek(string message) => MineThatWeek.IsMatch((message ?? string.Empty).Trim().TrimEnd(Ends));

    private static readonly Regex LateIn = Words(@"^(?:which|what)\s+(?:of\s+my\s+|one\s+of\s+my\s+)?(?:course|class|one|subject)(?:es|s)?\b.{0,40}\blate\b|哪(?:一)?(?:门|个)(?:课)?.{0,10}(?:晚交|迟交)|(?:晚交|迟交).{0,10}哪(?:一)?(?:门|个)");
    private static readonly Regex ExamsBeside = Words(@"(?:期末|考试|\bfinals?\b|\bexams?\b).{0,40}(?:不同|不一样|区别|差别|\bdiffer\w*)|(?:不同|不一样|区别|差别|\bdiffer\w*).{0,40}(?:期末|考试|\bfinals?\b|\bexams?\b)");

    /// <summary>"which of my courses drops late work sooner": the rule of each.</summary>
    public static bool AsksWhichLate(string question) => LateIn.IsMatch(question);

    /// <summary>"what's the difference between the finals, databases vs OS".</summary>
    public static bool AsksExamsBeside(string question) => ExamsBeside.IsMatch(question);

    /// <summary>「数据库作业呢」 without the asking.</summary>
    public static string WithoutThen(string piece) => Regex.Replace(Lead.Replace(piece.Trim().TrimEnd(Ends), string.Empty), @"^(?:what|how)\s+about\s+(?:the\s+)?|呢$", string.Empty, RegexOptions.IgnoreCase).Trim();

    private static readonly Regex LateToo = Words(@"^(?:要是|如果|那)*(?:我)?(?:都)?(?:晚|迟)(?:交)?(?<n>\d{1,2}|[一二两三四五六七八九十])天[，,\s]*(?:的话)?[，,\s]*(?:各|分别|都|一共)*(?:要)?扣(?:多少|几)分?$|^(?:and\s+)?(?:if|what\s+if)\s+(?:both\s+are|they(?:'re|\s+are)|it(?:'s|\s+is)|i(?:'m|\s+am))\s+(?<n>\d{1,2}|one|two|three|four|five|six)\s+days?\s+late\b.{0,30}$");

    /// <summary>「要是晚三天，各扣多少」: the number of days; null when that is not asked.</summary>
    public static string? DaysToo(string message) => LateToo.Match(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m ? m.Groups["n"].Value : null;

    private static readonly Regex DayName = Words(@"(?:周|星期|礼拜)(?<z>[一二三四五六日天])|\b(?<e>mon|tue|wed|thu|fri|sat|sun)[a-z]*\b");

    /// <summary>The day of the week a line names, 0 to 6; null when it names none.</summary>
    public static int? DayOf(string line) => DayName.Match(line) is not { Success: true } m ? null : m.Groups["z"].Success ? "一二三四五六日天".IndexOf(m.Groups["z"].Value, StringComparison.Ordinal) is var z && z > 6 ? 6 : z : Array.IndexOf(["mon", "tue", "wed", "thu", "fri", "sat", "sun"], m.Groups["e"].Value.ToLowerInvariant());
}
