using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 43 made-up conversations with a student on the real models (12-24): what went wrong was seldom the model. "我说的是操作系统的", "for ABC221 I mean", "how is it solved" and
/// "刚才那个再说一遍" were read as sentences of their own. Here half a sentence is made whole from the question before it, and what stands in the materials in a form of its
/// own is found by the program. Pure functions: no model takes part.
/// </summary>
public static partial class StudyTurn
{
    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly char[] Ends = ['?', '？', '。', '.', '!', '！', '~', '，', ',', ' '];

    // ---------- once more ----------

    private static readonly Regex AgainForm = Words(
        @"^(?:请|麻烦|能不能|可以|帮我|你|把)*(?:(?:刚才|刚刚|上面|前面|最后)(?:的|说的|讲的)?(?:那|这)?(?:[个条句段]|一[个条句段])?|上一?[个条句段]|(?:那|这)[个条句段])?(?:的?(?:话|回答|答案))?(?:再|重新)(?:说|讲|来|念|发|重复)一?[遍次](?:吧|呗|好吗|可以吗|行吗)?$"
        + @"|^(?:请|你)?(?:再)?重复一[遍次](?:吧)?$|^(?:我)?(?:刚才|刚刚|上面|前面)(?:问|说)的?(?:那|这)?个?(?:问题)?(?:你)?(?:再|重新)?(?:重复|回答|答|说|讲)一?[遍次](?:吧)?$"
        + @"|^(?:(?:can|could)\s+you\s+|please\s+)*(?:say|repeat|tell\s+me|read)\s+(?:that|it|this|the\s+last\s+(?:one|answer|bit|thing|part))(?:\s+last\s+(?:one|answer|bit|thing|part))?(?:\s+to\s+me)?(?:\s+(?:again|once\s+more|one\s+more\s+time))?(?:\s+please)?$"
        + @"|^(?:come\s+again|once\s+more|one\s+more\s+time)(?:\s+please)?$");

    /// <summary>The last answer is wanted once more, as it was.</summary>
    public static bool SaysAgain(string? message) => Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty) is { Length: > 2 and < 60 } t && AgainForm.IsMatch(t);

    // ---------- half a sentence ----------

    /// <summary>What a sentence asks when the question before it is read along with it.</summary>
    /// <param name="Question">The whole question.</param>
    /// <param name="Whole">It says everything itself: what was talked of before is not needed, and a small model would only say it again.</param>
    public sealed record Next(string Question, bool Whole);

    private static readonly Regex Lead = Words(@"^(?:(?:嗯+|哦|噢|好的?|那么?|不对|不是|等等|等一?下|诶|哎|欸|对了|所以|其实|(?:ok(?:ay)?|fine|alright|cool|great|no|wait|sorry|and|so|then|hmm+|actually|oh)(?![A-Za-z]))[\s，,。.!！…]*)+");

    private static readonly Regex Meant = Words(
        @"^我(?:说|问|指|要|想问)的是(?<x>.{1,20}?)$|^我(?:是)?(?:说|指|问)的?是?(?<x>.{1,20}?)$|^(?:是|要)(?<x>.{1,16}?)(?:，不是.*|啊|呀)?$"
        + @"|^i\s+(?:meant?|was\s+asking\s+about|am\s+asking\s+about)\s+(?:the\s+|in\s+|for\s+)*(?<x>.{2,40}?)$|^(?:for|in)\s+(?:the\s+)?(?<x>.{2,40}?),?\s+i\s+meant?$|^the\s+(?<x>.{2,40}?)\s+(?:one|course|class|version)(?:,?\s+i\s+meant?)?$");

    private static readonly Regex Corrects = Words(@"^(?:嗯+|哦)?[\s，,]*(?:不对|不是|错了|等等)|我(?:说|问|指|要)的是|我是(?:说|指|问)|^(?:no\b|wait\b|sorry\b)|\bi\s+meant?\b");

    private static readonly Regex WhatAbout = Words(@"^(?<x>.{1,14}?)(?:的)?(?:呢|怎么样)$|^(?:what|how)\s+about\s+(?:the\s+|my\s+|for\s+|in\s+)*(?<x>[^,;]{2,40})$");

    private static readonly Regex AndAbout = Words(@"^(?:and|ok(?:ay)?,?\s+and)\s+(?:the\s+|my\s+|for\s+|in\s+)*(?<x>(?!what|how|why|who|where|when|which|if|is|are|do|does|can|then|so\b)[a-z0-9][^,;]{1,40})$");

    private static readonly Regex OtherWords = Words(
        @"一句话|(?:简单|通俗|容易|详细|具体|短|细)一?(?:点|些)|大白话|换(?:个|种)(?:说法|讲法|方式)|(?:再|多)(?:讲|说|解释)|举.{0,3}例|例子|没(?:听|看)?懂|不(?:太)?(?:懂|明白)"
        + @"|\b(?:simpl(?:er|y)|shorter|(?:in\s+)?(?:one|a)[-\s](?:sentence|few\s+words)(?:\s+version)?|(?:an?|another|some|more)\s+examples?|for\s+example|plain(?:er)?\s+(?:words|english)|more\s+detail|don'?t\s+(?:get|understand))\b|\bwith\s+a\s+(?:simple\s+)?(?:table|example|diagram)\b");

    private static readonly Regex OnlyWhy = Words(@"^(?:为什么|为啥|怎么会(?:这样)?|why(?:\s+(?:is\s+that|not|so))?|how\s+(?:come|so))$");
    private static readonly Regex HowMany = Words(@"^(?:到底|究竟|总共|一共)*(?:是|有)?(?:哪|几|多少)(?:几)?个(?:条件|呢)?$|^(?:到底|究竟)(?:是|有)?(?:哪|几|多少).{0,6}$|^how\s+many\s+(?:are|is)\s+(?:there|it)(?:\s+(?:really|actually|then))*$|^(?:what|which)\s+(?:are|is)\s+(?:they|it)(?:\s+(?:really|then))?$|^(?:剩下|还差|漏掉?|少)(?:的|了)?(?:那|哪|是哪)?(?:一|几)?个(?:是什么|是啥)?$|^(?:which|what)\s+one\s+(?:did\s+i\s+miss|is\s+missing|have\s+i\s+missed)$|^what(?:'?s|\s+is)\s+the\s+(?:other|missing|last)\s+one$");
    private static readonly Regex NoSubject = Words(@"^(?:能不能|可不可以|会不会|是不是|有没有|要不要|需不需要|能|会|可以|需要|怎么(?!样$)|如何|为什么|有什么|有哪些)");
    private static readonly Regex AlikeWith = Words(@"^(?:is|are|isn'?t)\s+(?:that|it|they|this|those)\s+(?:just\s+|not\s+)?(?:the\s+same(?:\s+thing)?|similar|different|like)\s*(?:as|to|from)?\s+(?!as\b|in\b|for\b|with\b|on\b)(?<c>[a-z][\w\s\-]{2,28})$|^(?:这个?|那个?|它)(?:跟|和|与)(?<c>[^，,]{2,10}?)(?:是不是)?(?:是)?(?:一样|一回事|同一个(?:东西)?)(?:的)?(?:吗|么)?$");
    private static readonly Regex IfIt = Words(@"^if\b(?!.*\b(?:what|how|why|does|do|is\s+it)\b[^,]*$)|^(?:如果|要是|万一)(?![^，]*(?:怎么|什么|啥|怎样|吗|会))");
    private static readonly Regex IsItShape = Words(@"^(?:is|are|does|do|can|could|would|was|were|should)\s+(?:it|that|this|they|these|those)\b");
    private static readonly Regex Pronoun = Words(@"\b(?:it|they|them|that|this)\b(?!\s+(?:the\s+same|in|raining))|(?<![其吉])[它](?:们)?");
    private static readonly Regex Hour = Words(@"^(?:what\s+time|when)\s+(?:is|was)\s+it$");
    private static readonly Regex Days = Words(@"^(?:and\s+|(?:what|how)\s+about\s+)?(?:for\s+)?(?:如果|要是)?(?:我)?(?:晚|迟|拖)?(?:交|了)?(?<n>\d{1,2}|[一二两三四五六七八九十]|one|two|three|four|five|six|seven|ten)\s*(?:天|days?)(?:呢)?$");

    /// <summary>「那晚两天」, "what about 4 days": so many days late, and no day of the calendar.</summary>
    public static bool OnlyDays(string message) => Days.IsMatch(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty));

    private static readonly Regex WeekWith = Words(@"^(?:讲|上|学|教|有)?(?<t>[^第\s]{0,12}?)(?:的)?(?:那|这|同)一?(?:个)?周(?:里)?(?:还|也|都|又)*(?:会|要)?(?:讲|有|上|考|学|教)(?:了)?(?:别的|其他的?|什么|啥|哪些)(?:内容|东西)?(?:吗|么|呢|没有?)?$"
        + @"|^what\s+else\s+(?:do\s+we\s+(?:do|cover|learn|have)|is\s+(?:there|taught|covered|on))\s+(?:in\s+)?(?:the\s+(?:same\s+)?week\s+(?:of|with|we\s+(?:do|cover|learn))\s+(?:the\s+)?(?<t>.{2,24})|(?:in\s+)?(?:that|the\s+same)\s+week)$");

    private static readonly Regex WeekBeside = Words(@"^(?:那|这)一?周(?:的)?(?:之|以)?(?:(?<a>前)|(?<b>后))(?:面)?(?:的?一周|那周)?(?:都|是|在)*(?:讲|上|学|教|有)(?:的是|的|了)?(?:什么|啥|哪些)$|^(?:(?<a>前)|(?<b>后))一周(?:讲|上|学|教|有)(?:的是|的|了)?(?:什么|啥|哪些)$|^what\s+(?:do\s+we\s+(?:do|cover|learn)|comes|is|was)\s+(?:the\s+week\s+)?(?:right\s+)?(?:(?<a>before)|(?<b>after))(?:\s+(?:that|it|then))?(?:\s+week)?$");

    /// <summary>「那周之前讲啥」: the week before the one talked of, or after it; 0 when no such thing is asked.</summary>
    public static int BesideWeek(string message) => WeekBeside.Match(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m ? m.Groups["a"].Success ? -1 : 1 : WeekBeside.IsMatch((message ?? string.Empty).Trim().TrimEnd(Ends)) ? WeekBeside.Match((message ?? string.Empty).Trim().TrimEnd(Ends)).Groups["a"].Success ? -1 : 1 : 0;

    /// <summary>「索引那周还讲别的吗」, "what else do we do that week": the thing whose week is meant; empty for the one talked of. Null when no such thing is asked.</summary>
    public static string? WeekOfThing(string message) => WeekWith.Match(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m ? m.Groups["t"].Value.Trim() : null;

    private static readonly Regex TeachesToo = Words(@"^(?:他|她|这(?:位|个)老师|.{1,8}老师)(?:也|还|同时)*(?:教|带|上)(?:不教)?(?<c>.{2,14}?)(?:课)?(?:吗|么)?$|^(?:does|do|is)\s+(?:he|she|they|(?:dr|prof(?:essor)?)\.?\s+\w+)\s+(?:also\s+)?teach(?:ing)?\s+(?<c>.{2,40}?)(?:\s+(?:too|as\s+well|also))?$");
    /// <summary>「LRU 全称是啥」, "what does TLB stand for": the letters, when the question names one set of them.</summary>
    public static string? FullNameOf(string question) => FullName.IsMatch(question) && question.Trim().Length < 40 && Acronym.Matches(question) is [var one] ? one.Value : null;

    /// <summary>The words those letters begin: "Translation lookaside buffer (TLB)" on a page, else the terms table ("least recently used"). Null when neither has them.</summary>
    public static (string Name, string Other, KnowledgeHit? Hit)? FullNameRead(string letters, IReadOnlyList<KnowledgeHit> pages)
    {
        var words = string.Join(@"[\s\-]+", letters.Select(l => $@"{l}[A-Za-z]+"));
        var table = StudyGlossary.SpelledOut(letters);
        var chinese = table?.Chinese ?? string.Empty;
        foreach (var hit in pages)
            if (Regex.Match(hit.Text ?? hit.Snippet, $@"(?<![A-Za-z])(?<n>{words})\s*[（(]\s*(?:the\s+)?{letters}s?\s*[）)]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m) return (Regex.Replace(m.Groups["n"].Value, @"\s+", " "), chinese, hit);
        return table is { } row ? (row.English, chinese, null) : null;
    }

    private static readonly Regex LetterIn = new(@"(?<![A-Za-z])(?<a>[A-Z]{3,8})\s*(?:里面?|中|当中)?的?\s*(?:那个|字母)?\s*(?<l>[A-Z])(?![A-Za-z])|(?<![A-Za-z])[Tt]he\s+(?:letter\s+)?(?<l>[A-Z])\s+(?:in|of)\s+(?<a>[A-Z]{3,8})(?![A-Za-z])", RegexOptions.CultureInvariant);
    private static readonly Regex LetterAlone = new(@"^\W*(?:那么?|(?:[Aa]nd|[Ss]o|[Tt]hen|[Ww]hat\s+about)\s+)?(?:[Tt]he\s+)?(?<l>[A-Z])\s*(?:呢|是(?:什么|啥)|代表(?:什么|啥))?\W*$", RegexOptions.CultureInvariant);

    /// <summary>「ACID 里的 D 是啥」, "what does the D in ACID stand for", and "and the C?" after it: the letters and the one asked about.</summary>
    public static (string Letters, char One)? LetterOf(string message, string? before)
    {
        if (LetterIn.Match(message ?? string.Empty) is { Success: true } m && m.Groups["a"].Value.Contains(m.Groups["l"].Value, StringComparison.Ordinal)) return (m.Groups["a"].Value, m.Groups["l"].Value[0]);
        return LetterAlone.Match(message ?? string.Empty) is { Success: true } alone && LetterIn.Match(before ?? string.Empty) is { Success: true } of && of.Groups["a"].Value.Contains(alone.Groups["l"].Value, StringComparison.Ordinal)
            ? (of.Groups["a"].Value, alone.Groups["l"].Value[0]) : null;
    }

    /// <summary>The line under a heading with those letters whose name, in English, begins with the one: 「持久性」 (durability) of 「四个特性（ACID）」. Null unless there is exactly one, and as many lines as letters.</summary>
    public static (string Name, string English, string Line, KnowledgeHit Hit)? LetterRead(string letters, char one, IReadOnlyList<KnowledgeHit> pages)
    {
        foreach (var hit in pages)
        {
            var lines = (hit.Text ?? hit.Snippet).Replace("\r", string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var head = lines.FindIndex(l => Regex.IsMatch(l, $"(?<![A-Za-z]){letters}(?![A-Za-z])") && !Named.IsMatch(l));
            if (head < 0) continue;
            var items = lines.Skip(head + 1).TakeWhile(l => Named.IsMatch(l)).Select(l => (Name: Named.Match(l).Groups["n"].Value.Trim(), Line: l)).ToList();
            if (items.Count != letters.Length) continue;
            var fits = items.Select(i => (i.Name, i.Line, English: i.Name.Any(SearchTerms.IsCjk) ? StudyGlossary.SayingsOf(i.Name).FirstOrDefault(s => !s.Any(SearchTerms.IsCjk)) ?? string.Empty : i.Name)).Where(i => i.English.StartsWith(one.ToString(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (fits is [var it]) return (it.Name, it.English, it.Line, hit);
        }

        return null;
    }

    private static readonly Regex Named = new(@"^(?:\d+[.、)）]\s*|[-•]\s*)?(?<n>[^:：。.]{2,24})[:：]\s*\S", RegexOptions.CultureInvariant);
    private static readonly Regex WeeksWith = Words(@"(?:哪(?:几|些)(?:个)?周|第几周).{0,6}有(?:什么|哪些)?(?:考试|测验|小测|考核|汇报|展示)|\bwh(?:ich|at)\s+weeks\b.{0,20}\b(?:tests?|exams?|quiz(?:zes)?|presentations?|assessments?)\b");
    private static readonly Regex Assessed = Words(@"小测|测验|考试|期中|期末|汇报|展示|答辩|\b(?:test|quiz|exam|mid-?term|presentation|demo(?:nstration)?|viva)\b");
    private static readonly Regex WeekRow = Words(@"第\s*[\d一二三四五六七八九十]+\s*周|\bweek\s*\d");

    public static bool AsksWeeksWith(string message) => WeeksWith.IsMatch(message);

    /// <summary>A row of a plan with a week and something that is marked in it.</summary>
    public static bool AssessedWeek(string line) => line.Length < 120 && WeekRow.IsMatch(line) && Assessed.IsMatch(line);

    public static bool AsksOneSentence(string message) => OneSentence.IsMatch(message) && message.Trim().Length < 40;

    private static readonly Regex SameTime = Words(@"^(?:is|are)\s+(?:it|that|they|this)\s+(?:on\s+|at\s+)?the\s+same\s+(?:day|time)\s+as\s+(?<c>.{2,30})$|^(?:它|这个?)?(?:跟|和|与)(?<c>.{2,12}?)(?:是|在)*(?:同)?一(?:天|个?时间)(?:上课?|吗|么)*$");
    private static readonly Regex Earlier = Words(@"^(?:(?:这|那)?(?:两|俩)(?:个|样)?)?(?:哪|谁)(?:一)?个?(?:更|比较|要)?(?:早|先|晚|后)(?:一点|些)?$|^which\s+(?:one\s+)?(?:is|comes|of\s+(?:them|the\s+two)\s+(?:is|comes))\s+(?:first|earlier|later|sooner)$");
    private static readonly Regex CureZh = Words(@"^(?:该|要|应该|那)*(?:怎么|如何|咋)(?:办|治|破|防|避免|预防|解决|消掉|消除|去掉|处理|搞定)(?:它|这个)?$");
    private static readonly Regex GapAsked = Words(@"^(?:那)?多(?:了|出)?多少$|^(?:那)?(?:两个|俩)?(?:相)?差(?:了)?(?:多少|几分|几个点)$|^(?:by\s+)?how\s+much\s+(?:bigger|more|higher|larger|difference|is\s+the\s+difference)(?:\s+is\s+it)?$|^what(?:'s|\s+is)\s+the\s+difference$|^by\s+how\s+much$");
    private static readonly Regex MarksAsked = Words(@"^how\s+many\s+marks\s+(?:(?:is|for|does|are)\s+)?(?:it|that|this)(?:\s+(?:worth|carry|carries|get))?$|^(?:它|这个?)?(?:考试)?(?:会|能)?(?:占|值|考)(?:多少|几)分$");
    private static readonly Regex AmountAsked = Words(@"多久|多少|多大|多长|几(?:个|次|秒|分钟|毫秒|天|遍|页)|\bhow\s+(?:long|many|much|large|big|often)\b");
    private static readonly Regex AmountWords = Words(@"最多|最少|多久|多少|多大|多长|几个|几次|几秒|几天|来着|一般|通常|可以|需要|时候|什么|大概|一共|总共|到底|\b(?:how|long|many|much|large|big|often|does|do|did|is|are|the|can|will|should|usually|there|have|with|what|when|that|this|from)\b");
    private static readonly Regex NameAsked = Words(@"叫(?:做)?(?:什么|啥)|(?:什么|啥)名字|\bwhat(?:'s|\s+is|\s+are)\b.{0,60}\bcalled\b|\bthe\s+name\s+(?:of|for)\b");
    private static readonly Regex NameSaid = Words(@"(?:叫做?|称为|名为|\bcalled|\bknown\s+as)\s*(?:the\s+)?[“""「*《]*(?<t>[^，。,.（(”""」*》\n]{2,30})");

    /// <summary>「差多少」 of two shares just told.</summary>
    public static bool AsksGap(string message) => GapAsked.IsMatch(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty));

    /// <summary>"how many marks for it".</summary>
    public static bool AsksMarks(string message) => MarksAsked.IsMatch(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty));

    /// <summary>「太长呢」, "and if it's huge": a size of the thing talked of.</summary>
    public static bool AsksSize(string message) => TooMuch.IsMatch(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty));

    public static bool AsksAmount(string question) => AmountAsked.IsMatch(question);

    /// <summary>What an answer named when the question was what something is called.</summary>
    public static string? NameGiven(string question, string answer) => NameAsked.IsMatch(question) && NameSaid.Match(answer) is { Success: true } m && m.Groups["t"].Value.Trim() is { Length: > 1 } name && name.Split(' ').Length <= 5 ? name : null;

    /// <summary>The one page with a number near the words of the question, and its line when that has two of them; a word that stands in the guide as well counts for nothing.
    /// A page of a real lecture has few full stops: the words are counted close to the number, and a web address is no sentence.</summary>
    public static (KnowledgeHit Hit, string? Line)? WithNumber(string question, IReadOnlyList<KnowledgeHit> pages, string guide)
    {
        var said = AmountWords.Replace(question, " ");
        var words = Regex.Matches(said, "[\u4e00-\u9fff]+").SelectMany(m => Enumerable.Range(0, Math.Max(0, m.Length - 1)).Select(i => m.Value.Substring(i, 2)))
            .Concat(Regex.Matches(said, "[A-Za-z]{4,}").Select(m => m.Value)).Distinct(StringComparer.OrdinalIgnoreCase).Where(w => !guide.Contains(w, StringComparison.OrdinalIgnoreCase)).ToList();
        if (words.Count == 0) return null;
        int In(string near) => words.Count(w => near.Contains(w, StringComparison.OrdinalIgnoreCase));
        var found = pages.SelectMany(h => OriginalWords.Sentences(Address.Replace(h.Text ?? h.Snippet, " ")).Select(s => (Hit: h, Line: s.Trim(),
            Count: Regex.Matches(s, "\\d").Select(d => In(s[Math.Max(0, d.Index - 90)..Math.Min(s.Length, d.Index + 90)])).DefaultIfEmpty(0).Max()))).Where(f => f.Count > 0).ToList();
        if (found.Count == 0) return null;
        var most = found.Max(f => f.Count);
        var best = found.Where(f => f.Count == most).ToList();
        return best.Select(f => (f.Hit.DocumentId, f.Hit.Page)).Distinct().Count() > 1 ? null : (best[0].Hit, most > 1 && best is [{ Line.Length: > 8 and < 200 } one] ? one.Line : null);
    }

    private static readonly Regex Address = new(@"https?://\S+(?:\s*\n\s*\S*(?:\.html?|/)\S*)?", RegexOptions.CultureInvariant);

    /// <summary>The words themselves, not another way to say them.</summary>
    public static bool HasWords(string text, string words) => Regex.IsMatch(text, $@"(?<![A-Za-z]){Regex.Escape(words).Replace("\\ ", @"[\s\-]+")}s?(?![A-Za-z])", RegexOptions.IgnoreCase);

    // "and the other one, non repeatable"
    private static readonly Regex SideOf = Words(@"^(?:the\s+)?(?:(?<a>first|former)|(?<b>second|latter|other))(?:\s+one)?'?s\s+(?<w>[a-z]+(?:\s+[a-z]+)?)$|^(?:(?<a>第一个|前者|前一个)|(?<b>第二个|后者|后一个))的?(?<w>缺点|优点|好处|坏处|毛病|不足|作用|例子|定义|原因)(?:是)?(?:什么|啥|呢)?$");
    private static readonly Regex OtherOfTwo = Words(@"^(?:and\s+|ok\s+)*(?:what\s+about\s+)?(?:the\s+)?other(?:\s+one)?$|^(?:那)?另(?:外)?一个呢?$");
    private static readonly Regex OtherOne = Words(@"^(?:and\s+|what\s+about\s+)?(?:the\s+)?other\s+(?:one|kind|type)\s*,\s*(?:the\s+)?(?=[a-z])|^(?:那)?另(?:外)?一个[，,]\s*(?=\S{2})");
    /// <summary>"and the other one, non repeatable": the name is said.</summary>
    public static string NamedOther(string message) => OtherOne.Replace(message ?? string.Empty, "and ", 1);

    private static readonly Regex HandedIn = Words(@"(?<x>[^的，,\s]{2,8}?)\s*(?=(?:(?<![昨今明当])晚|迟)[交了]|逾期)|\b(?:the|my|an?|in)\s+(?:(?:os|database|databases)\s+)?(?<x>[a-z]+(?:\s[a-z]+)?)(?=\s+(?:(?:is|was|goes\s+in|in)\s+)?(?:\d+|one|two|three|four|five|six|a)\s+days?\s+late)");
    private static readonly Regex SameIn = Words(@"^(?:is|are)\s+(?:that|it|they|this)\s+(?:the\s+same|similar|any\s+different|different)\s+(?:(?:as|to|from)\s+)?(?:in|for)\s+(?<c>.{2,30})$|^(?:它|这个?)?(?:跟|和|与)(?<c>.{2,12}?)(?:里|中)?面?的?(?:是)?(?:一样|相同|一回事|有(?:什么)?区别|有(?:什么)?不同)(?:吗|么)?$");
    private static readonly Regex NormalForm = Words(@"范式|\bnormal\s+form|\b[1-5]NF\b");
    private static readonly Regex BareOrdinal = Words(@"第(?<n>[一二三四五])(?!\s*(?:个|点|条|范式|讲|章|课|周|页|步|份|次|天|题|\d))");
    private static readonly Regex Acronym = new("(?<![A-Za-z])[A-Z]{2,8}(?![A-Za-z])", RegexOptions.CultureInvariant);
    private static readonly Regex FullName = Words(@"全称|全名|缩写|\bstand(?:s)?\s+for\b|\bfull\s+(?:name|form)\b|\bshort\s+for\b");
    private static readonly Regex WhoToAsk = Words(@"^who\s+(?:do|should|can|could)\s+(?:i|we)\s+(?:ask|contact|e-?mail|talk\s+to)(?:\s+about\s+(?:it|this|that))?$|^(?:这个?)?(?:我)?(?:该|要|应该|可以|能)*(?:去)?(?:问|找|联系)(?:谁|哪(?:位|个)老师)(?:问)?$");
    private static readonly Regex OfTeacher = Words(@"谁|老师|讲师|\b(?:who|teach(?:es)?|lecturer|teacher)\b");
    // "how do you break the second one", 「第二个怎么解决」
    private static readonly Regex SecondIn = Words(@"\bthe\s+(?:(?<a>first|former)|(?<b>second|latter))(?:\s+one)?$|(?:(?<a>第一个|前者)|(?<b>第二个|后者))(?=怎么|如何|为什么|有|能|会|是|要|可以|$)");

    /// <summary>The whole question, or null when the sentence stands for itself or goes on about something else.</summary>
    /// <param name="before">The question before it, whole itself.</param>
    /// <param name="subject">What that one asked about; empty when it is not one thing.</param>
    /// <param name="topic">What to say in other words: after "is it in the slides?" that is the thing, not the asking for its place.</param>
    public static Next? After(string message, string before, string subject, string topic = "")
    {
        var said = (message ?? string.Empty).Trim().TrimEnd(Ends);
        if (said.Length is 0 or > 80 || said.Contains('\n') || before.Length == 0) return null;
        var t = Lead.Replace(said, string.Empty).Trim();
        if (t.Length == 0) return null;
        before = before.Trim().TrimEnd('?', '？', '。', '.', ' ');
        topic = topic.Length > 0 ? topic : before;

        // "那第一周呢" after 「系统分析第二周讲什么」
        if (WeekAsked.GoesOn(before, message) is { } week) return new Next(week, true);

        // "the first one's weakness", 「第一个的缺点」 of two things
        if (Pair(before) is { } ofTwo && SideOf.Match(t) is { Success: true } side)
        {
            var its = side.Groups["b"].Success ? ofTwo.B : ofTwo.A;
            return new Next(t.Any(SearchTerms.IsCjk) ? $"{its}的{side.Groups["w"].Value}是什么" : $"what is the {side.Groups["w"].Value} of {its}", true);
        }

        // "ok and the other one?" after "which one is for reading": the other of the two
        if (Pair(before) is not null && OtherOfTwo.IsMatch(t)) return new Next($"{before}{(before.Any(SearchTerms.IsCjk) ? "，" : "? ")}{t}", false);
        if (Pair(before) is { } two && Second.Match(t) is { Success: true } which)
        {
            var one = which.Groups["b"].Success ? two.B : two.A;
            return one.Any(SearchTerms.IsCjk) ? new Next(one + "是什么" + (t.Contains('例') ? "，举个例子" : string.Empty), true) : new Next("what is " + one + (t.Contains("example", StringComparison.OrdinalIgnoreCase) ? ", with an example" : string.Empty), true);
        }

        if (Pair(before) is { } both && SecondIn.Match(t) is { Success: true, Index: > 0 } inside) return new Next(t[..inside.Index] + (inside.Groups["b"].Success ? both.B : both.A) + t[(inside.Index + inside.Length)..], true);
        // "who do I ask about it": the one who teaches it
        if (WhoToAsk.IsMatch(t) && CourseIn(before) is { } whose) return new Next(whose.Any(SearchTerms.IsCjk) ? $"{whose}是谁教的" : $"who teaches {whose}", true);
        // 「他教数据库吗」 after 「操作系统的老师是谁」
        if (OfTeacher.IsMatch(before) && TeachesToo.Match(t) is { Success: true } teaches && Course(teaches.Groups["c"].Value) is { } hers)
            return new Next(before.Any(SearchTerms.IsCjk) ? $"{before}，和{hers}是同一个老师吗" : $"{before}, and is it the same person as {hers}", true);

        // "太大呢" after "太小会怎样"
        if (TooMuch.Match(t) is { Success: true } much)
        {
            var size = much.Groups["w"].Value.ToLowerInvariant() switch { "huge" or "enormous" => "large", "tiny" => "small", var other => other };
            if (Turned(before, size) is { } turned) return new Next(turned, true);
            if (subject.Length > 1) return new Next(size.Any(SearchTerms.IsCjk) ? $"{subject}太{size}会怎样" : $"what happens if {subject} is too {size}", true);
        }

        // "is that the same as in OS", 「跟操作系统里的一样吗」
        if (subject.Length > 1 && SameIn.Match(t) is { Success: true } same && CourseIn(before) is { } here && Course(same.Groups["c"].Value) is { } there)
            return new Next(t.Any(SearchTerms.IsCjk) ? $"{subject}在{here}和{there}里有什么不同" : $"{subject} in {here} vs in {there}, what's different", true);
        // "is that the same as deadlock", 「这个跟死锁一样吗」
        if (subject.Length > 1 && AlikeWith.Match(t) is { Success: true } alike && Course(alike.Groups["c"].Value) is null && !SameTime.IsMatch(t))
            return new Next(t.Any(SearchTerms.IsCjk) ? $"{subject}和{alike.Groups["c"].Value}有什么区别" : $"is {subject} the same as {alike.Groups["c"].Value}, or what is different", true);
        // "is it on the same day as OS", after the hours of one course: the hours of both
        if (SameTime.Match(t) is { Success: true } when && CourseIn(before) is { } one1 && Course(when.Groups["c"].Value) is { } other1)
            return new Next(t.Any(SearchTerms.IsCjk) ? $"几点上课，{one1}和{other1}" : $"what time is the class, {one1} and {other1}", true);
        // 「这俩哪个更早」 after two things of a plan: the week of each
        if (Earlier.IsMatch(t) && PlanClause.In(before).Clauses.Where(c => c.Thing.Length > 1).DistinctBy(c => c.Thing).ToList() is { Count: 2 } things)
            return new Next(string.Join(t.Any(SearchTerms.IsCjk) ? "，" : ", ", things.Select(c => CourseIn(c.Said) is var its ? t.Any(SearchTerms.IsCjk) ? $"{its}{(its is null ? string.Empty : "的")}{c.Thing}在第几周" : $"which week is {c.Thing}{(its is null ? string.Empty : " for " + its)}" : string.Empty)), true);
        // 「那怎么治」, "how do you get rid of it"
        if (subject.Length > 1 && CureZh.IsMatch(t)) return new Next(subject + "怎么解决", true);
        // 「数据库的」 to a question that fits two courses
        if (t.EndsWith('的') && t.Length <= 14 && Course(t[..^1]) is { } ofIt) return new Next(OfCourse(before, ofIt), true);
        // 「第三跟第二差在哪」 while the normal forms are talked of
        if (NormalForm.IsMatch(before + subject) && BareOrdinal.IsMatch(t)) return new Next(BareOrdinal.Replace(t, m => $"第{m.Groups["n"].Value}范式"), true);
        if (WhichOf.IsMatch(t)) return new Next($"{topic}{(before.Any(SearchTerms.IsCjk) ? "，" : "? ")}{t}", false);

        // 「那第五天交还行吗」 behind 「迟两天扣多少」 (12-28)
        if (LateDays(t) is { } now9 && LateDays(before) is { } was9) return new Next(before[..was9.At] + t.Substring(now9.At, now9.Length) + before[(was9.At + was9.Length)..], true);
        if (Days.Match(t) is { Success: true } days && LateDays(before) is { } was) return new Next(before[..was.At] + days.Groups["n"].Value + before[(was.At + was.Length)..], true);
        if (DaysToo(t) is { } many && LateDays(before) is { } said3) return new Next(before[..said3.At] + many + before[(said3.At + said3.Length)..], true);
        if (HowMany.IsMatch(t)) return new Next(before, false);
        if (OnlyWhy.IsMatch(t)) return new Next(topic + (t.Any(SearchTerms.IsCjk) ? "，为什么" : ", and why"), false);

        // "databases?"
        if (Course(t) is { } only && (message ?? string.Empty).TrimEnd().EndsWith('?') | (message ?? string.Empty).TrimEnd().EndsWith('？')) return new Next(OfCourse(before, only), true);
        var meant = Meant.Match(t);
        if (!meant.Success || !Corrects.IsMatch(said) && Course(meant.Groups["x"].Value) is null) meant = Match.Empty;
        var about = meant.Success ? meant : WhatAbout.Match(t) is { Success: true } w ? w : AndAbout.Match(said);
        if (about.Success)
        {
            var x = Regex.Replace(about.Groups["x"].Value.Trim().TrimEnd(Ends), @"(?:的|那门课?|那个|那份|那门)$", string.Empty).Trim();
            // 「那第三周呢」 after 「死锁是什么」: a week of the plan or of the calendar, nothing of deadlock
            if (!meant.Success && (Aside.IsMatch(x) || OneWeek.IsMatch(x))) return null;
            // 「那项目晚交呢」 after 「报告晚交六天还收吗」
            if (LateDays(before) is not null) x = Regex.Replace(x, @"(?:晚|迟)交$|\s+(?:being\s+|handed\s+in\s+)?late$", string.Empty, RegexOptions.IgnoreCase).Trim();
            if (LateDays(before) is not null && Course(x) is null && x.Length is > 1 and <= 24 && HandedIn.Match(before) is { Success: true, Groups: var parts } && parts["x"] is { } old && x.IndexOf(old.Value, StringComparison.OrdinalIgnoreCase) < 0)
                return new Next(before[..old.Index] + Regex.Replace(x, @"^(?:the|my|an?)\s+", string.Empty, RegexOptions.IgnoreCase) + before[(old.Index + old.Length)..], true);
            // 「S 呢」 after 「X 锁能几个事务一起拿吗」
            if (Regex.IsMatch(x, "^[A-Za-z]$") && Regex.Match(before, "(?<![A-Za-z])[A-Z]\\s?(?<k>锁|范式|模式)") is { Success: true } lettered) return new Next(before[..lettered.Index] + x.ToUpperInvariant() + " " + lettered.Groups["k"].Value + before[(lettered.Index + lettered.Length)..], true);
            if (Course(x) is { } course) return new Next(OfCourse(before, course), true);
            // "那数据库第六讲呢", "and lecture 6?"
            if (Lecture.Match(x) is { Success: true } lecture)
            {
                var its = Course(x.Remove(lecture.Index, lecture.Length)) ?? (x.Length == lecture.Length ? CourseIn(before) : null);
                if (its is not null || x.Length == lecture.Length) return new Next(lecture.Value.Any(SearchTerms.IsCjk) ? $"{its}{lecture.Value}讲了什么" : $"what does {lecture.Value} say{(its is null ? string.Empty : " for " + its)}", true);
            }

            // "and for the OS lab report?", "and test 1 for ABC331?", 「那操作系统的实验报告呢」
            if (subject.Length > 1 && before.Contains(subject, StringComparison.OrdinalIgnoreCase) && Apart(x) is { } apart) return new Next(OfCourse(before.Replace(subject, apart.Thing, StringComparison.OrdinalIgnoreCase), apart.Course), true);
            if (x.Length == 0) return null;
            if (meant.Success) return subject.Length > 1 && before.Contains(subject, StringComparison.OrdinalIgnoreCase)
                ? new Next(before.Replace(subject, x, StringComparison.OrdinalIgnoreCase), true) : new Next(x, true);
            // "and fifo" after "does LRU have Belady's anomaly"
            if (Either.Match(before) is { Success: true } either && either.Groups["s"] is { Length: <= 24 } first && x.Length <= 24 && !Part.IsMatch(x) && !Regex.IsMatch(first.Value, "[说我你]|\\b(?:i|you|we|said)\\b", RegexOptions.IgnoreCase))
                return new Next(before[..first.Index] + x + before[(first.Index + first.Length)..], true);
            if (subject.Length > 1 && (CoverAsked(before) is not null || PlanClause.Brought(before) is not null || PlanClause.In(before).Clauses.Any(c => c.Thing.Contains(subject, StringComparison.OrdinalIgnoreCase))) && before.Contains(subject, StringComparison.OrdinalIgnoreCase))
                return new Next(before.Replace(subject, x, StringComparison.OrdinalIgnoreCase), true);
            if (subject.Length > 1 && x.Length <= 24 && Says.IsMatch(before) && before.Contains(subject, StringComparison.OrdinalIgnoreCase) && !Part.IsMatch(x)) return new Next(before.Replace(subject, x, StringComparison.OrdinalIgnoreCase), true);
            // "what about the customers table" after "how many rows has the fact table"
            if (!Part.IsMatch(x) && Regex.Match(x, @"^(?:the\s+)?[\w-]+\s+(?<h>[a-z]{3,})$", RegexOptions.IgnoreCase) is { Success: true } headed && Regex.Matches(before, $@"\b(?:the\s+|an?\s+)?(?!the\b|an?\b|of\b|in\b)[\w-]+\s+{headed.Groups["h"].Value}\b", RegexOptions.IgnoreCase) is { Count: 1 } sameHead)
                return new Next(before[..sameHead[0].Index] + "the " + Regex.Replace(x, @"^the\s+", string.Empty, RegexOptions.IgnoreCase) + before[(sameHead[0].Index + sameHead[0].Length)..], true);
            return x.Any(SearchTerms.IsCjk) || x.Split(' ').Length < 5 ? new Next($"{before}{(before.Any(SearchTerms.IsCjk) ? "，" : "? ")}{t}", false) : null;
        }

        // 「Java 也这样吗」, "is it like that for windows too"
        if (SoToo.IsMatch(t)) return new Next($"{before}{(before.Any(SearchTerms.IsCjk) ? "，" : "? ")}{t}", true);
        // "排它锁呢" after "共享锁是什么意思"
        if (OtherWords.IsMatch(t) && (t.Any(SearchTerms.IsCjk) ? t.Length <= 16 : t.Split(' ').Length <= 9) && Left(t).Length < 4) return new Next(topic, false);
        if (Hour.IsMatch(t)) return null;
        // nothing is known to stand for "it": the whole question goes along
        if (subject.Length < 2) return SubjectAsked.Asks(message) && Pronoun.IsMatch(t) && t.Length <= 40 ? new Next($"{topic}{(before.Any(SearchTerms.IsCjk) ? "，" : "? ")}{t}", false) : null;
        // 「它全称叫什么」 after "TLB 命中率"
        if (FullName.IsMatch(t) && Acronym.Match(subject) is { Success: true } letters && !Acronym.IsMatch(t)) return new Next(t.Any(SearchTerms.IsCjk) ? letters.Value + " 的全称是什么" : $"what does {letters.Value} stand for", true);
        // "ok, I understand it now" asks nothing
        // "and if there arent enough frames for it", "is that the same as deadlock"
        if (IfIt.IsMatch(t) && Pronoun.Match(t) is { Success: true } his && !t.Contains(subject, StringComparison.OrdinalIgnoreCase)) return new Next((t.Any(SearchTerms.IsCjk) ? string.Empty : "what happens ") + t[..his.Index] + subject + t[(his.Index + his.Length)..] + (t.Any(SearchTerms.IsCjk) ? "会怎样" : string.Empty), true);
        if ((SubjectAsked.Asks(message) || IsItShape.IsMatch(t) || said.Length < message.Trim().Length && message.TrimEnd().EndsWith('?')) && Pronoun.Match(t) is { Success: true } p && InFirst(t, p.Index) && !t.Contains(subject, StringComparison.OrdinalIgnoreCase)) return new Next(t[..p.Index] + subject + t[(p.Index + p.Length)..], true);
        if (NoSubject.IsMatch(t) && t.Length <= 14 && subject.Any(SearchTerms.IsCjk) && !t.Contains(subject, StringComparison.Ordinal)) return new Next(subject + t, true);
        return null;
    }

    // 「天气怎么样」 right after 「什么是参与者」 was read as "what is weather", with the page on actors under it (12-24)
    private static readonly Regex Aside = Words(@"^(?:(?:今天|明天|最近|现在|外面|那边|这边|你们?|我们?)的?)*(?:天气|心情|生活|食堂|宿舍|早饭|午饭|晚饭|早餐|午餐|晚餐|夜宵|外卖|电影|音乐|歌|手机|身体|睡眠|室友|朋友|你自己|你)$|^(?:the\s+|my\s+|your\s+)?(?:weather|mood|life|food|canteen|dorm|hostel|breakfast|lunch|dinner|supper|movies?|music|phone|sleep|friends?|roommates?|you|yourself)$");

    private static readonly Regex OneWeek = Words(@"^第?\s*[\d一二三四五六七八九十]{1,3}\s*(?:周|个?星期|个?礼拜)$|^(?:the\s+)?(?:week\s+(?:\d{1,2}|one|two|three|four|five|six|seven|eight|nine|ten)|(?:first|second|third|fourth|fifth|next|last)\s+week)$");

    private static readonly Regex Says = Words(@"是(?:什么|啥)(?:意思)?$|^(?:什么是|讲讲|解释|介绍)|^(?:what\s+(?:is|are)|explain|define)\b");
    // "and the cure?", "太大呢": a side of the same thing
    private static readonly Regex Part = Words(@"^(?:太|更|最|不)|作用|好处|坏处|优点|缺点|例|原因|办法|方法|用途|步骤|公式|\b(?:cure|fix|cause|reason|example|use|benefits?|drawbacks?|advantages?|disadvantages?|downsides?|formula|steps?|solution)\b");

    /// <summary>The question without the name of the course, which says which file and is in none of its pages.</summary>
    public static string WithoutCourse(string question)
    {
        var bare = StudyGlossary.WithoutCourses(question, StudyGlossary.CoursesIn(question));
        return Regex.Replace(bare, @"\s+(?:for|in|of)\s*(?:the\s*)?(?:course|class|module)?(?=[?？.]?\s*$)", string.Empty, RegexOptions.IgnoreCase).Trim().TrimStart('的', ' ') is { Length: > 1 } left ? left : question;
    }

    public static KnowledgeHit? Nearest(string words, IReadOnlyList<KnowledgeHit> pages)
    {
        var asked = SearchTerms.ForIndex(words).Where(t => t.Length > 1).ToHashSet(StringComparer.Ordinal);
        var best = pages.Select(p => (Page: p, Has: SearchTerms.ForIndex(p.Text ?? p.Snippet).ToHashSet(StringComparer.Ordinal).Count(asked.Contains))).OrderByDescending(p => p.Has).FirstOrDefault();
        return best.Has >= 2 && best.Has >= 0.25 * asked.Count ? best.Page : null;
    }

    private static readonly Regex WhereToo = Words(@"^(?:(?:这|那)(?:两|几|些)?个|它们?|他们)?(?:都|分别|又)?(?:是)?(?:写|讲|说)?在(?:哪|第几)(?:一|个|份)?(?:讲|页|份|章|课)(?:里|上)?(?:的|讲的)?$|^(?:in\s+)?which\s+(?:lecture|page|file|slides?|chapter)\s+(?:is|are)\s+(?:it|that|they|this|these|both)(?:\s+(?:in|on))?$");

    /// <summary>「…，顺便说说这两个在第几讲」: the question without that part; null when it has none.</summary>
    public static string? WithoutWhere(string question)
    {
        var pieces = PlanClause.Pieces(question);
        return pieces.Count > 1 && pieces.Any(p => WhereToo.IsMatch(p)) ? string.Join(question.Any(SearchTerms.IsCjk) ? "，" : ", ", pieces.Where(p => !WhereToo.IsMatch(p))) : null;
    }

    private static readonly Regex Examined = Words(@"^(?:这个?|它|那个?)?(?:期末|期中)?(?:考试|测验|小测)?(?:会|要)?考(?:不考|到)?(?:它|这个?)?(?:吗|么)?$|^(?:is|will)\s+(?:it|this|that)\s+(?:be\s+)?(?:in|on)\s+the\s+(?:exam|test|final|quiz|midterm)$");

    /// <summary>「考试会考吗」: whether the thing talked of is in the exam.</summary>
    public static bool AsksExam(string message) => Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty) is { Length: > 2 } t && Examined.IsMatch(t);

    public static readonly Regex ExamScope = Words(@"考试范围|(?:考试|测验|小测|期中|期末)[^。\n]{0,12}(?:考|覆盖|包括|范围)[^。\n]{0,4}(?:第|前|全部)|\b(?:exam|test|quiz|midterm|final)\b[^.\n]{0,30}\b(?:covers?|scope|includes?|on\s+(?:lectures?|weeks?|chapters?))\b");

    // "how much is the project worth and which week is it": the project, and nothing said before
    private static bool InFirst(string t, int at) => PlanClause.Pieces(t) is { Count: > 1 } pieces ? at < pieces[0].Length : true;

    private static readonly Regex TooMuch = Words(@"^(?:要是|如果|万一)?(?:它|是)?(?:太|很|特别|非常)(?<w>[大小长短多少快慢高低])(?:呢|会怎样|会怎么样|怎么办)$|^(?:what\s+(?:if|about\s+when)\s+(?:it'?s?|they'?re|it\s+is|they\s+are)|(?:and\s+)?if\s+it'?s?|and)\s+(?:is\s+)?(?:(?:too|very|really|super)\s+)?(?<w>large|big|huge|enormous|small|tiny|long|short|high|low|many|few)$");
    private static readonly (string A, string B)[] Opposites = [("大", "小"), ("长", "短"), ("多", "少"), ("快", "慢"), ("高", "低"), ("large", "small"), ("big", "small"), ("long", "short"), ("high", "low"), ("many", "few")];

    private static string? Turned(string before, string word)
    {
        foreach (var (a, b) in Opposites)
            foreach (var (now, was) in new[] { (a, b), (b, a) })
                if (now.Equals(word, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(before, $@"(?:太|很|特别|非常|too\s+|very\s+){was}(?![A-Za-z])", RegexOptions.IgnoreCase))
                    return Regex.Replace(before, $@"(?<h>太|很|特别|非常|too\s+|very\s+){was}(?![A-Za-z])", "${h}" + now, RegexOptions.IgnoreCase);
        return null;
    }

    /// <summary>"If the quantum is very large …" says nothing of a quantum that is too small.</summary>
    public static bool OtherSide(string question, string sentence)
    {
        static bool Says(string text, string word) => Regex.IsMatch(text, $@"(?:太|很|特别|非常|too\s+|very\s+){word}(?![A-Za-z])", RegexOptions.IgnoreCase);
        return Opposites.Any(o => Says(question, o.A) && !Says(question, o.B) && Says(sentence, o.B) && !Says(sentence, o.A) || Says(question, o.B) && !Says(question, o.A) && Says(sentence, o.A) && !Says(sentence, o.B));
    }

    private static readonly Regex LooksBack = Words(@"^(?:This|These|It|They|这|它)(?![A-Za-z])");

    /// <summary>The sentence that says what a thing is, with the one before it when it only points back ("This is called the ostrich algorithm").</summary>
    public static (string Sentence, KnowledgeHit Hit)? Defined(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        if (thing.Length < 2) return null;
        var names = StudyGlossary.SayingsOf(thing);
        (string Sentence, KnowledgeHit Hit)? said = null;
        foreach (var hit in pages)
        {
            var sentences = OriginalWords.Sentences(hit.Text ?? hit.Snippet);
            for (var i = 0; i < sentences.Count; i++)
            {
                if (HeadingOnly.IsMatch(sentences[i]) || !names.Any(n => Holds(sentences[i], n)) || sentences[i].Count(char.IsLetter) < (sentences[i].Any(SearchTerms.IsCjk) ? 10 : 30)) continue;
                var whole = i > 0 && LooksBack.IsMatch(sentences[i]) ? sentences[i - 1] + " " + sentences[i] : sentences[i];
                if (names.Any(n => Regex.IsMatch(sentences[i], @"^(?:The\s+|A\s+|第.范式（)?" + Regex.Escape(n), RegexOptions.IgnoreCase) || Regex.IsMatch(sentences[i], "[（(]" + Regex.Escape(n) + "[)）]", RegexOptions.IgnoreCase)) || whole != sentences[i]) return (whole, hit);
                said ??= (whole, hit);
            }
        }

        return said;
    }

    private static readonly Regex Definition = Words(@"^(?:什么是|讲讲|解释一?下?|介绍一?下?)(?<x>.{2,14})$|^(?<x>.{2,14}?)(?:是(?:什么|啥)(?:意思)?|是指(?:什么|啥)|(?:是)?(?:用来)?(?:干嘛|干什么|做什么|干啥)(?:用)?的?|有(?:什么|啥)用)$|^(?:sorry,?\s+)?what(?:'?s|\s+is|\s+was)\s+the\s+(?:definition|meaning)\s+of\s+(?:the\s+|an?\s+)?(?<x>[^,?]{2,30}?)(?:\s+again)?$|^(?:actually\s+)?(?:what(?:'?s|\s+is|\s+are)|explain|define)\s+(?:the\s+|an?\s+)?(?<x>[^,?]{2,30}?)(?:\s+again)?$");

    /// <summary>"what is 2NF", 「讲讲鸵鸟算法」: the thing; null when more is asked of it.</summary>
    public static string? AsksWhatIs(string question) => Definition.Match(Lead.Replace(question.Trim().TrimEnd(Ends), string.Empty)) is { Success: true } m && m.Groups["x"].Value is var x && !Regex.IsMatch(x, @"[的在]|\b(?:of|for|in|between|on)\b", RegexOptions.IgnoreCase) ? x.Trim() : null;

    /// <summary>"FIFO 会不会有 Belady 异常，LRU 呢": the sentence for each of the things, when the page has the rest of the question as well.</summary>
    public static IReadOnlyList<(string Sentence, KnowledgeHit Hit)> Settled(string question, IReadOnlyList<KnowledgeHit> pages)
    {
        var pieces = PlanClause.Pieces(question);
        if (pieces.Count is 0 or > 3 || Either.Match(pieces[0]) is not { Success: true } first) return [];
        var things = pieces.Skip(1).Select(p => WhatAbout.Match(p) is { Success: true } w ? w.Groups["x"].Value.Trim() : null).OfType<string>().Prepend(first.Groups["s"].Value.Trim());
        var rest = first.Groups["o"].Value;
        return things.Select(t => (Thing: t, Found: Against($"{t} {rest}", t, pages))).Where(f => f.Found is { } g && g.Missing.Count < SearchTerms.ForIndex(rest).Count(w => w.Length > 1)).Select(f => (f.Found!.Value.Quote, f.Found.Value.Hit)).ToList();
    }

    private static readonly Regex Second = Words(@"^(?:(?<a>第一个|前面?(?:那|这)?一?个|前者)|(?<b>第二个|后面?(?:那|这)?一?个|后者))|^(?:the\s+)?(?:(?<a>first|former)|(?<b>second|latter))(?:\s+one)?\b");
    private static readonly Regex WhichOf = Words(@"^which\s+(?:one|of\s+(?:them|these|the\s+two))\b|^(?:这|那)?(?:两|几)?(?:个|种)?(?:里面?|中)?(?:哪|谁)(?:一)?(?:个|种|边)|^[^，,第]{1,10}?(?:是|有|用|属于)(?:的)?哪(?:一)?(?:个|种)$|^so\s+which\b");
    private static readonly Regex Two = Words(@"(?<a>[^\s，,。？?的]{1,12}?)(?:这个)?\s*(?:和|跟|与|还是)\s*(?<b>[^\s，,。？?的有是这哪差]{2,12})|(?<a>[a-z0-9][a-z0-9\-]*(?:\s[a-z0-9\-]+)?)\s+(?:vs\.?|versus|and|or)\s+(?:an?\s+|the\s+)?(?<b>[a-z0-9][a-z0-9\-]*(?:\s[a-z0-9\-]+)?)(?=$|[\s?,.])");
    private static readonly Regex SameAs = Words(@"^(?:is|are)\s+(?:an?\s+|the\s+)?(?<a>.{2,23}?)\s+(?:really\s+)?(?:(?:the\s+)?same\s+(?:thing\s+)?as|different\s+(?:from|to|than))\s+(?:an?\s+|the\s+)?(?<b>.{2,23})$");
    internal static readonly Regex HeadingOnly = new(@"^\s*\d{1,2}(?:\.\d{1,2})*[.、\s]\s*(?!.*(?:是|指|要求|叫|：|:|\b(?:is|are|means|gives|has)\b)).{1,40}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PairAsked = Words(@"不(?:一样|同)|一样|一回事|差在哪|差别|区别|分不清|对比|比较|关系|哪个|\bvs\b|versus|\bdiff\w*|\bthe\s+same\b|between|compare|confus|\bget\b|which");

    /// <summary>"我分不清隔离性和原子性": the two things of a question that holds one against the other.</summary>
    public static (string A, string B)? Pair(string question)
    {
        if (!PairAsked.IsMatch(question)) return null;
        if (SameAs.Match(question.Trim().TrimEnd(Ends)) is { Success: true } same) return (same.Groups["a"].Value.Trim(), same.Groups["b"].Value.Trim());
        var first = SubjectAsked.Of(question.Split('，', ',')[0]);
        foreach (Match m in Two.Matches(question))
        {
            static string Clean(string s) => Regex.Replace(s, @"^(?:我|分不清|不懂|比较|对比|事务的?|the\s+|get\s+|between\s+|compare\s+)+|(?:有|不一样|不同).*$", string.Empty, RegexOptions.IgnoreCase).Trim();
            var (a, b) = (Clean(m.Groups["a"].Value), Clean(m.Groups["b"].Value));
            if (a is "" or "它" or "它们" || a.Length < 2) a = Tidy(first);
            if (a.Length is > 1 and < 24 && b.Length is > 1 and < 24) return (a, b);
        }

        return null;
    }

    private static readonly Regex OneSentence = Words(@"一句话|\b(?:in|with)\s+(?:one|a\s+single)\s+sentence\b|\bone[-\s]liner\b|\bone[-\s]sentence\b");

    /// <summary>「用一句话说」: a small model writes three; the first is kept.</summary>
    public static string Shortened(string message, string answer) => !OneSentence.IsMatch(message) || answer.Contains("\n", StringComparison.Ordinal) && Regex.IsMatch(answer, @"^\s*(?:[-*•]|\d+[.、])", RegexOptions.Multiline) ? answer
        : Regex.Match(answer.Trim(), @"^.{8,}?(?:[。！？]|[.!?](?=\s|$))", RegexOptions.Singleline) is { Success: true } m ? m.Value : answer;

    private static readonly Regex PageSays = Words(@"第\s*\S{1,3}\s*页(?:上|里)?(?:都)?(?:写|讲|说|有)了?(?:些|的是)?(?:什么|啥)|\bwhat(?:'?s|\s+is)\s+(?:written\s+)?on\s+(?:page|slide)\s*\d+|\bwhat\s+does\s+(?:page|slide)\s*\d+(?:\s+(?:of|in)\s+[^?]{2,40}?)?\s+say");

    public static bool AsksPageWords(string question) => PageSays.IsMatch(question);

    private static readonly Regex Where = Words(@"^where\s+(?:is|are)\s+(?:it|that|they|those)(?:\s+then)?$|^(?:它们?|它俩|[这那](?:俩|两个|个)?)?(?:都|分别)?(?:是)?(?:写|讲|说)?(?:在)?(?:哪|第几)(?:一|个|份)?(?:讲|页|份|章|课|课件|讲义|文件|资料)(?:里|上)?(?:的)?$|^(?:in\s+)?(?:which|what)\s+(?:lecture|page|file|slides?|chapter|material)\s+(?:is|has|covers?|says?)\s*(?:it|that)?(?:\s+(?:in|on))?(?:\s+then)?$|^(?:in\s+)?which\s+(?:lecture|page|file|slides?|chapter)$|^(?:in\s+)?which\s+(?:lecture|page|file|slides?|chapter)\s+(?:is|was)\s+(?:it|that|this)(?:\s+(?:in|on|from))?$|^where\s+(?:is\s+(?:it|that)\s+written|does\s+it\s+say\s+(?:so|that))$");

    /// <summary>"which lecture is it in then": where the thing talked of stands.</summary>
    public static bool AsksWhere(string message) => Where.IsMatch(Regex.Replace(Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty), @"\s*[，,]\s*(?:第)?\s*[\d一二三四五六七八九十]{1,2}\s*(?:讲)?\s*(?:or|还是|或)\s*(?:第)?\s*[\d一二三四五六七八九十]{1,2}\s*(?:讲)?$", string.Empty));

    /// <summary>A question's subject without the words that only lead to it ("里说 共享锁", "s 2NF").</summary>
    public static string Tidy(string subject) => Regex.Replace(Regex.Replace(subject.Trim(), @"^(?:(?:里面?|中|上面?|课|讲义)*(?:说|讲|写|提)(?:到|过)?的?(?=[\s\u4e00-\u9fff])|s\s+|the\s+|an?\s+|(?:is|are|does|do|can)\s+)+", string.Empty, RegexOptions.IgnoreCase), @"\s+(?:again|really|exactly|mean)$|(?:是什么意思|什么意思|呢|吗)$", string.Empty, RegexOptions.IgnoreCase).Trim();

    private static string Left(string t) => Regex.Replace(SubjectAsked.Of(OtherWords.Replace(t, " ")), @"\b(?:please|it|that|this|me|give|explain|version|sentence|numbers?|table|word|with|again|but|the|whole|thing|all|just|so|put|say|tell|summar(?:i[sz]e|y)|sum\s+up)\b|整个|全部|总结|概括|归纳|一下|那|这|个|后面|前面|第|一|再|说|讲|用|吧|\W", string.Empty, RegexOptions.IgnoreCase);

    // ---------- the course that is meant ----------

    private static readonly Regex Lecture = Words(@"第\s*(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*[讲章课]|\b(?:lecture|chapter)\s*\d{1,2}\b");

    /// <summary>The course a question names, as it is written there.</summary>
    private static string? CourseIn(string question) => Code.Match(question) is { Success: true } code ? code.Value.ToUpperInvariant()
        : StudyGlossary.CoursesIn(question) is [var row] ? row.Chinese.Concat(row.English).Where(n => question.Contains(n, StringComparison.OrdinalIgnoreCase)).MaxBy(n => n.Length) : null;

    /// <summary>"OS lab report", "test 1 for ABC331": the thing and its course.</summary>
    private static (string Thing, string Course)? Apart(string x)
    {
        if (CourseIn(Regex.Replace(x, @"(?<![A-Za-z])OS(?![A-Za-z])", "operating system")) is not { } course) return null;
        var thing = Regex.Replace(StudyGlossary.WithoutCourses(Code.Replace(x, " "), StudyGlossary.CoursesIn(x)), @"\b(?:for|in|of|the|my|course|class)\b|^\s*的", " ", RegexOptions.IgnoreCase);
        thing = Regex.Replace(thing, @"\s+", " ").Trim();
        return thing.Length > 1 ? (thing, course) : null;
    }

    private static readonly Regex Onward = Words(@"^(?:那|所以|(?:and|so|then|but)\b)");
    private static readonly Regex General = Words(@"办法|方法|解决|处理|避免|原因|好处|坏处|作用|优点|缺点|步骤|公式|例子|区别|意思|典型|一般|常见|多少|什么|怎么|为什么|哪些|有没有|可以|的|吗|呢|有|是|值|要|会|能|用"
        + @"|\b(?:typical|usual|common|normal|values?|reasons?|examples?|advantages?|disadvantages?|solutions?|fix|steps?|formula|differences?|meaning|uses?|used|for|the|an?|any|what|why|how|is|are|do|does|to|i|you|we|avoid|solve|stop|prevent|other|ways?|there)\b");

    /// <summary>The sentence goes on about what was asked before: it says so ("那…", "so …"), or it has no thing of its own ("typical value?", 「有没有办法解决」).</summary>
    public static bool GoesOn(string message)
    {
        var t = (message ?? string.Empty).Trim().TrimEnd(Ends);
        return t.Length is > 1 and <= 60 && (Onward.IsMatch(t) && (SubjectAsked.Asks(message) || message!.Contains('?') || message.Contains('？')) || (t.Any(SearchTerms.IsCjk) ? t.Length <= 12 : t.Split(' ').Length <= 6) && Regex.Replace(General.Replace(t, string.Empty), @"[\W_]+", string.Empty).Length < 2);
    }

    /// <summary>「另一门课」, "the other course": to be read with the two courses there are.</summary>
    public static readonly Regex OtherCourse = Words(@"另一?门课?|\bthe\s+other\s+(?:course|class|one|module)\b");

    private static readonly Regex Code = Words(@"(?<![A-Za-z])[A-Za-z]{2,4}\s?\d{3,4}[A-Za-z]?(?![\dA-Za-z])");

    /// <summary>A course's name or code and nothing else; null for anything that says more.</summary>
    public static string? Course(string x)
    {
        x = Regex.Replace(x.Trim(), @"^(?:the|my|our)\s+|\s+(?:one|course|class|module|slides?|notes?|lectures?)$|(?:那|这)?(?:门|个|份)?(?:课程?|讲义|课件|原理|的)$|(?:那|这)(?:门|个|份|边)$", string.Empty, RegexOptions.IgnoreCase).Trim();
        if (Code.Match(x) is { Success: true } code && code.Length >= x.Length - 1) return x.ToUpperInvariant();
        return x.Length <= 30 && StudyGlossary.CoursesIn(x) is { Count: > 0 } rows && StudyGlossary.WithoutCourses(x, rows).Trim(' ', '的', '原', '理', 's').Length == 0 ? x : null;
    }

    public static string OfCourse(string question, string course)
    {
        // where the other course stood
        if (CourseIn(question) is { } named && Code.Count(question) == 0 && Regex.Matches(question, @"(?<![A-Za-z])" + Regex.Escape(named) + @"(?:s(?![A-Za-z]))?", RegexOptions.IgnoreCase) is [var there]) return question[..there.Index] + course + question[(there.Index + there.Length)..];
        if (Code.Matches(question) is [var was]) return question[..was.Index] + course + question[(was.Index + was.Length)..];
        var bare = StudyGlossary.WithoutCourses(Code.Replace(question, " "), StudyGlossary.CoursesIn(question));
        bare = Regex.Replace(bare, @"\s+(?:in|for|of)\s+(?:the\s+)?(?:course)?\s*$|^\s*(?:原理)?的?", string.Empty, RegexOptions.IgnoreCase);
        bare = Regex.Replace(bare, @"\s+", " ").Trim();
        return bare.Any(SearchTerms.IsCjk) ? course + bare : $"{bare} for {course}";
    }

    // ---------- does it stand in the materials ----------

    private const string Material = @"讲义|课件|资料|幻灯片|笔记|课本|教材|课程计划|课程安排|大纲|这门课|课上|第\s*[\d一二三四五六七八九十]+\s*[讲章课周]|这一?[讲份]|那一?[讲份]|里面|它|ppt|pdf";

    private const string PlanThing = @"期中(?:考试?|测验|小测)?|期末(?:考试?)?|小测|测验|考试|项目|作业|实验(?:报告|课)?|小组(?:汇报|项目|作业)|展示|辅导课?|(?:mid-?terms?|finals?|quiz(?:zes)?|tests?|exams?|projects?|labs?|lab\s+reports?|homework|assignments?|(?:group\s+)?presentations?|tutorials?)(?:\s+(?:test|exam))?";

    private static readonly Regex[] Covers =
    [
        Words($@"^(?<w>.{{0,16}}?(?:{Material}).{{0,4}}?)(?:里|上|中)?面?(?:(?:有没有|有|没有?)(?:讲|提|写|说|教)(?:到|过)?|(?:提|讲|说|写|涉及)[到过])(?:关于)?(?<x>.{{1,20}}?)(?:的内容|这个)?了?(?:吗|么|没有?)?$"),
        Words($@"^(?<w>.{{0,16}}?(?:{Material}).{{0,4}}?)(?:里|上|中)?面?(?:讲|提|写|说|教)了(?<x>.{{1,20}}?)(?:吗|么|没有?)$"),
        Words($@"^(?<c>.{{2,20}}?)(?:这门课|的)?(?:有没有|有)(?<x>{PlanThing})(?:吗|么|没有?)?$"),
        Words($@"^(?:does|do|did|is\s+there)\s+(?<c>.{{2,30}}?)\s+have\s+(?:an?\s+|any\s+)?(?<x>{PlanThing})$|^is\s+there\s+(?:an?\s+|any\s+)?(?<x>{PlanThing})\s+(?:in|for)\s+(?<c>.{{2,30}}?)$"),
        Words($@"^(?<x>.{{1,16}}?)(?:是?在|有没有在)(?<w>.{{0,12}}?(?:{Material}))(?:里面?|上|中)?(?:有)?(?:讲到?|提到?|写到?)?(?:了?吗|么|没有?)$"),
        Words(@"^(?:does|do|did)\s+(?<w>(?:the\s+|my\s+|our\s+)?[^,]{0,24}?(?:lectures?|slides?|notes?|materials?|course|chapter|pdf|plan|outline|syllabus|handbook)(?:\s+\d+)?|it|they)\s+(?:also\s+)?(?:cover|mention|include|talk\s+about|say\s+anything\s+about|discuss)\s+(?<x>.{2,40})$"),
        Words(@"^(?:is|are)\s+(?<x>.{2,40}?)\s+(?:also\s+)?(?:covered\s+|mentioned\s+|discussed\s+)?(?:in|on)\s+(?<w>(?:the\s+|my\s+|our\s+)?[^,]{0,24}?(?:lectures?|slides?|notes?|materials?|pdf)(?:\s+\d+)?|it|there)$"),
    ];

    /// <summary>"讲义里有没有讲红黑树", "does it mention thrashing": what is looked for and where.</summary>
    public static (string Thing, string Where)? CoverAsked(string? message)
    {
        var t = Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty);
        if (t.Length is < 4 or > 80) return null;
        foreach (var form in Covers)
            if (form.Match(t) is { Success: true } m && (!m.Groups["c"].Success || Course(m.Groups["c"].Value) is not null) && m.Groups["x"].Value.Trim() is { Length: > 1 } x && !Regex.IsMatch(x, @"^(?:什么|哪|几|多少|作业|what|which|anything)", RegexOptions.IgnoreCase))
                return (Regex.Replace(x, @"^(?:the|an?)\s+", string.Empty, RegexOptions.IgnoreCase), (m.Groups["c"].Success ? m.Groups["c"] : m.Groups["w"]).Value.Trim());
        return null;
    }

    /// <summary>The first sentence that has the thing, in its own words or in those the glossary has for it.</summary>
    public static (string Sentence, KnowledgeHit Hit)? Written(string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        var names = StudyGlossary.SayingsOf(thing);
        foreach (var hit in pages)
        {
            var text = hit.Text ?? hit.Snippet;
            if (!names.Any(n => Holds(text, n))) continue;
            var sentences = OriginalWords.Sentences(text).Where(s => names.Any(n => Holds(s, n))).ToList();
            return ((sentences.FirstOrDefault(s => s.Count(char.IsLetter) > 12) ?? sentences.FirstOrDefault() ?? thing).Trim(), hit);
        }

        return null;
    }

    /// <summary>In its own words or another way it is said; 实验报告 is said by "lab reports", each part by its own row.</summary>
    public static bool Speaks(string text, string thing)
    {
        if (StudyGlossary.SayingsOf(thing).Any(n => Holds(text, n))) return true;
        if (!thing.Any(SearchTerms.IsCjk) || thing.Length < 4) return false;
        var rest = thing;
        foreach (var row in StudyGlossary.Rows.Where(r => r.Topic))
        {
            if (row.Chinese.OrderByDescending(z => z.Length).FirstOrDefault(z => rest.Contains(z, StringComparison.Ordinal)) is not { } part) continue;
            if (!row.Chinese.Concat(row.English).Any(n => Holds(text, n))) return false;
            rest = rest.Replace(part, string.Empty, StringComparison.Ordinal);
        }

        return rest.Length < 2 && rest.Length < thing.Length;
    }

    public static bool Holds(string text, string name)
    {
        static string Tight(string s) => Regex.Replace(s, @"[\s\-–]+", string.Empty).ToLowerInvariant();
        static string Same(string s) => Regex.Replace(s, "防止|预防|防(?!火)", "避免");
        if (name.Any(SearchTerms.IsCjk)) return Same(Tight(text)).Contains(Same(Tight(name)), StringComparison.Ordinal);
        var word = Regex.Escape(Regex.Replace(name.Trim(), @"[\s\-–]+", " ")).Replace(@"\ ", @"[\s\-–]+");
        return Regex.IsMatch(text, @"(?<![A-Za-z0-9])" + Regex.Replace(word, @"(?:es|s)$", string.Empty) + @"(?:s|es|ing|d)?(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    // ---------- handed in late ----------

    private static readonly Regex Late = Words(
        @"(?:晚|迟|逾期|拖)(?:交|了|到)?\s*(?<n>\d{1,2}|[一二两三四五六七八九十])\s*天|(?<n>\d{1,2}|one|two|three|four|five|six|seven|ten|a)\s+days?\s+late|\blate\s+by\s+(?<n>\d{1,2}|one|two|three|four|five|six|seven|ten|a)\s+days?|第\s*(?<n>\d{1,2}|[一二两三四五六七八九十])\s*天(?:才|再|来)?(?:交|还能|还行|能)|(?:过了?|超过)\s*(?<n>\d{1,2}|[一二两三四五六七八九十])\s*天(?:才|再)?交");

    public static (int Days, int At, int Length)? LateDays(string text) =>
        Late.Match(text) is { Success: true } m && NumberOf(m.Groups["n"].Value) is > 0 and var n ? (n, m.Groups["n"].Index, m.Groups["n"].Length) : null;

    private static readonly Regex LateRule = Words(
        @"(?:每(?:迟|晚)?(?:交)?一?天|(?:迟|晚)交?一天)(?:扣|减)\s*(?<p>\d{1,3})\s*(?<u>分|[%％])|(?:lose[sd]?|deduct(?:ed|ion\s+of)?|penalty\s+(?:of|is)|minus)\s+(?<p>\d{1,3})\s*(?<u>marks?|points?|%|percent)\s*(?:of\s+(?:the|your|its)\s+(?:total\s+|full\s+)?(?:marks?|score|grade)\s+)?(?:will\s+be\s+(?:lost|deducted)\s+)?(?:a|per|each|for\s+each|for\s+every|every)\s+(?:late\s+)?day"
        + @"|(?<p>\d{1,3})\s*(?<u>marks?|points?|%|percent)\s+(?:of\s+(?:the|your|its)\s+(?:total\s+|full\s+)?(?:marks?|score|grade)\s+)?(?:is|are|will\s+be)?\s*(?:lost|deducted|off|taken\s+off)?\s*(?:a|per|each|for\s+each|for\s+every|every)\s+(?:late\s+)?day");

    // "up to 3 days": what comes after them is not said
    private static readonly Regex LateUpTo = Words(@"(?:up\s+to|at\s+most|max(?:imum)?(?:\s+of)?|no\s+more\s+than)\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+days?|最多(?:可以?)?(?:迟|晚|拖)?(?:交)?\s*(?<m>\d{1,2}|[一二两三四五六七八九十])\s*天");

    private static readonly Regex LateEnd = Words(
        @"(?:nothing|no\s+(?:late\s+)?(?:work|submissions?|assignments?|reports?))\s+(?:is|are|will\s+be)\s+(?:accepted|taken|marked|collected)\s+(?:after|beyond|later\s+than)\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+days?|超过\s*(?<m>\d{1,2}|[一二两三四五六七八九十])\s*天(?:就|则|后)?(?:不(?:再)?(?:收|接受)|记零分|零分|没有分)|(?:not\s+(?:be\s+)?(?:accepted|marked)|no\s+marks?|zero)\s+after\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+days?|after\s+(?<m>\d{1,2}|one|two|three|four|five|six|seven|ten)\s+days?[^.]{0,30}?(?:not\s+(?:be\s+)?(?:accepted|marked)|no\s+marks?|zero)");

    /// <summary>The rule of a plan and what it comes to; null when the plan has no rule for it in a form of its own.</summary>
    public static (int PerDay, string Unit, int? Most, string Line)? LateRuleIn(string text, string thing)
    {
        foreach (var sentence in Regex.Split(text, @"(?<=[。！？；;])\s*|(?<=[.!?])\s+(?=[A-Z第])|\n+"))
        {
            if (!Regex.IsMatch(sentence, @"迟交|晚交|逾期|\blate\b", RegexOptions.IgnoreCase) || LateRule.Match(sentence) is not { Success: true } rule) continue;
            if (thing.Length > 1 && !Speaks(sentence, thing)) continue;
            var end = LateEnd.Match(sentence) is { Success: true } own ? own : LateEnd.Match(text);
            return (int.Parse(rule.Groups["p"].Value), rule.Groups["u"].Value, end.Success ? NumberOf(end.Groups["m"].Value) : LateUpTo.Match(sentence) is { Success: true } upTo ? -NumberOf(upTo.Groups["m"].Value) : null, sentence.Trim().TrimEnd('。', '.'));
        }

        return null;
    }

    // ---------- so many of them ----------

    private const string Nouns = "条件=condition 特性=propert|characteristic 性质=propert 异常=anomal 问题=problem|issue 步骤=step 步=step 阶段=phase|stage 类型=type|kind 种类=type|kind 类=type|class|kind 层=layer|level 原则=principle 要素=element|factor 原因=reason|cause 方法=method|way 算法=algorithm 状态=state 目标=goal|objective 部分=part|component 范式=normal form 优点=advantage 缺点=disadvantage";
    private static readonly (string Zh, string En)[] NounRows = Nouns.Replace("normal form", "normal_form").Split(' ').Select(r => r.Split('=')).Select(p => (p[0], p[1].Replace('_', ' '))).ToArray();
    private const string Count = @"(?<n>\d{1,2}|[一二两三四五六七八九十]|two|three|four|five|six|seven|eight|nine|ten)";

    /// <summary>"死锁有五个条件", "deadlock has five conditions": the number and the noun; null when none is said.</summary>
    public static (int Number, string Zh, string En)? CountSaid(string text)
    {
        foreach (var (zh, en) in NounRows)
            if (Counted(text, zh, en) is { } said) return (said.Number, zh, en);
        return null;
    }

    private static (int Number, int At)? Counted(string text, string zh, string en) =>
        Regex.Match(text, $@"(?<!第)(?<!第\s){Count}\s*[个种条大点类项]?(?:必要|基本|主要|充分)*的?{zh}|(?<![A-Za-z]){Count}\s+(?:[a-z]+\s+){{0,2}}(?:{en})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) is { Success: true } m
        && NumberOf(m.Groups["n"].Value) is > 0 and var n ? (n, m.Index) : null;

    /// <summary>The materials count them too: how many, the line that says so, and their names when they stand below it.</summary>
    public static (int Number, string Line, IReadOnlyList<string> Items, KnowledgeHit Hit)? CountWritten(string zh, string en, IReadOnlyList<KnowledgeHit> pages)
    {
        foreach (var hit in pages)
        {
            var text = (hit.Text ?? hit.Snippet).Replace("\r", string.Empty);
            if (Counted(text, zh, en) is not { } said) continue;
            var start = text.LastIndexOf('\n', said.At) + 1;
            var lines = text[start..].Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var items = lines.Skip(1).Select(l => Regex.Match(l, @"^(?:[•·\-*]|\d+[.、)）])?\s*(?<t>[^:：]{2,40})[:：]\s*\S")).TakeWhile(m => m.Success).Select(m => m.Value.Length > 0 ? m.Groups["t"].Value.Trim() : string.Empty).Take(said.Number).ToList();
            return (said.Number, Regex.Replace(lines[0], @"^\d+[.、]\s*", string.Empty), items.Count == said.Number ? items : [], hit);
        }

        return null;
    }

    // ---------- is it so ----------

    private static readonly Regex Tag = Words(@"[，,\s]*(?:对吧|是吧|对吗|对不对|是不是(?:这样)?|没错吧|是这样的?吗|(?:这)?是?真的(?:吗|假的)|(?:,\s*|\s+)(?:right|yes|correct|isn'?t\s+it|doesn'?t\s+it|is\s+(?:that|it)\s+(?:right|correct|true)|really|am\s+i\s+right))$");
    private static readonly Regex SaysSo = Words(@"^.{0,14}?(?:讲义|课件|资料|老师|书|有人|同学|室友|网上)(?:第\s*\S{1,3}\s*[讲章课页])?(?:里面?|上)?(?:告诉我|跟我说|说|写|讲)的?(?:是)?[，,：:]?\s*|^(?:in\s+)?(?:the\s+)?(?:slides?|lecture(?:\s+\d+)?|notes?|materials?)\s*,?\s*(?:it\s+|they\s+)?(?:sa(?:y|ys|id)|claims?|states?|tells?\s+(?:me|us))\s+(?:that\s+)?|^(?:(?:my\s+)?(?:friend|classmate|roommate)|someone|people|chatgpt)\s+(?:says?|said|told\s+me)\s+(?:that\s+)?|^i\s+(?:heard|read|thought|think)\s+(?:that\s+)?");
    private static readonly Regex Verb = Words(@"^(?<s>.{2,24}?)\s*(?:比|不?是|就是|不用|不需要|用不着|没有|要求|指的?是?|会|能|不能|可以|\s(?:is|are|means?|never|always|has|have|can|cannot|requires?|removes?|makes?|causes?|solves?|prevents?|reduces?|increases?|uses?|gives?|needs?|replaces?|keeps?|guarantees?|avoids?|allows?|stops?|works?|happens?|never|always)\s|让|使|导致|解决|避免|防止|需要)");

    /// <summary>The student says what a thing is and asks whether it is so: the claim without the asking, and the thing.</summary>
    public static (string Claim, string Thing)? Claimed(string? message)
    {
        var t = (message ?? string.Empty).Trim().TrimEnd(Ends);
        if (t.Length is < 6 or > 160) return null;
        var tag = Tag.Match(t);
        if (tag is not { Success: true, Index: > 4 } && !Believed.IsMatch(t)) return null;
        var claim = Regex.Replace(SaysSo.Replace(Believed.Replace(tag is { Success: true, Index: > 4 } ? t[..tag.Index] : t, string.Empty), string.Empty), @"^我?(?:还)?(?:听说|据说|记得|觉得|以为|印象(?:里|中))(?:说|是)?[，,\s]*", string.Empty).Trim();
        return claim.Length > 3 ? (claim, Verb.Match(claim) is { Success: true } m ? m.Groups["s"].Value.Trim() : SubjectAsked.Of(claim)) : null;
    }

    private static readonly Regex Believed = Words(@"^(?:but\s+|wait\s+)?i\s+(?:always\s+)?(?:thought|was\s+told|heard|read)\s+(?:that\s+)?(?=\S+\s\S)|^我(?:一直|还|本来)*以为(?=.{4})");
    private static readonly Regex Thinks = Words(@"^(?:我(?:觉得|记得|以为|听说)|听说|好像|应该是?|(?:i\s+(?:think|thought|heard|believe|guess)|isn'?t\s+it\s+that)(?:\s+that)?)\s*[，,]?\s*");
    private static readonly Regex ShareSaid = Words(@"^(?<t>.{2,40}?)\s*(?:一共|总共|是|要)?(?:占|算|\s(?:is|are|counts?\s+for|is\s+worth|are\s+worth|has|carries)\s)(?:了|总评|总分|总成绩|成绩)*(?:about\s+)?\s*(?:百分之)?(?<n>\d{1,3})\s*(?:%|％|percent|per\s+cent|marks|分)?$");

    /// <summary>"I think the final for databases is 40 percent, right?": the question it asks of the plan, and the number the student has in mind.</summary>
    public static (string Question, int Number)? ShareClaimed(string? message)
    {
        var t = Lead.Replace((message ?? string.Empty).Trim().TrimEnd(Ends), string.Empty);
        if (t.Length is < 6 or > 100) return null;
        var (tag, thinks) = (Tag.Match(t), Thinks.IsMatch(t));
        if (!tag.Success && !(thinks || message!.TrimEnd().EndsWith('?') || message.TrimEnd().EndsWith('？') || Regex.IsMatch(t, "[吗么]$"))) return null;
        t = Regex.Replace(Thinks.Replace(tag.Success ? t[..tag.Index] : t, string.Empty), "[吗么]$", string.Empty).Trim();
        if (ShareSaid.Match(t) is not { Success: true } m || !Regex.IsMatch(t, @"%|％|百分之|percent|per\s+cent|占", RegexOptions.IgnoreCase)) return null;
        var thing = m.Groups["t"].Value.Trim();
        return (thing.Any(SearchTerms.IsCjk) ? thing + "占多少" : $"how much is {thing} worth", int.Parse(m.Groups["n"].Value));
    }

    private static readonly Regex Compared = Words(@"^(?:is|are)\s+(?<a>.{2,24}?)\s+(?:more\s+|less\s+)?[a-z]+\s+than\s+(?<b>.{2,24})$|^(?<a>[^，,]{2,14}?)(?:是不是)?比(?<b>[^，,]{2,14}?)(?:更|还|要)?[^，,]{1,5}(?:吗|么|些吗|一点吗)$");

    /// <summary>"is 3NF stricter than BCNF", 「先来先服务和短作业优先哪个平均等待时间短」: the sentence that has both, or one of them and what they are held against each other for.</summary>
    public static IReadOnlyList<(string Sentence, KnowledgeHit Hit)> HeldTogether(string question, IReadOnlyList<KnowledgeHit> pages)
    {
        var t = Regex.Replace(Lead.Replace((question ?? string.Empty).Trim().TrimEnd(Ends), string.Empty), @"(?:，为什么|,\s*and\s+why)$", string.Empty);
        var sentences = pages.SelectMany(h => OriginalWords.Sentences(h.Text ?? h.Snippet).Select(s => (Sentence: s, Hit: h))).Where(s => s.Sentence.Count(char.IsLetter) >= 12 && !NoSaying.IsMatch(s.Sentence)).ToList();
        if (Compared.Match(t) is { Success: true } m)
        {
            var (a, b) = (StudyGlossary.SayingsOf(m.Groups["a"].Value.Trim()), StudyGlossary.SayingsOf(m.Groups["b"].Value.Trim()));
            return sentences.Where(s => a.Any(n => Holds(s.Sentence, n)) && b.Any(n => Holds(s.Sentence, n))).Take(1).ToList();
        }

        // "what if the quantum is too small": the sentence on that side
        if (Sizes.FirstOrDefault(z => Regex.IsMatch(t, $@"(?:太|过){z.Zh}|\btoo\s+(?:{z.En})\b", RegexOptions.IgnoreCase)) is { Zh.Length: > 0 } size)
            return sentences.Where(s => Regex.IsMatch(s.Sentence, $@"(?:太|过|很|特别|非常){size.Zh}|\b(?:too|very)\s+(?:{size.En})\b", RegexOptions.IgnoreCase) && SearchTerms.ForIndex(s.Sentence).Intersect(SearchTerms.ForIndex(t)).Any(w => w.Length > 3 || w.Any(SearchTerms.IsCjk) && w.Length > 1)).Take(1).ToList();
        if (!WhichBetter.IsMatch(t) || Pair(t) is not { } two) return [];
        var names = StudyGlossary.SayingsOf(two.A).Concat(StudyGlossary.SayingsOf(two.B)).ToList();
        var rest = names.Aggregate(t, (c, n) => Regex.Replace(c, Regex.Escape(n), " ", RegexOptions.IgnoreCase));
        var words = SearchTerms.ForIndex(rest).ToHashSet(StringComparer.Ordinal);
        var about = StudyGlossary.Rows.Where(r => r.Topic && (r.Chinese.Any(z => rest.Contains(z, StringComparison.Ordinal)) || r.English.Any(e => e.Split(' ').All(words.Contains)))).SelectMany(r => r.Chinese.Concat(r.English)).ToList();
        return about.Count == 0 ? [] : sentences.Where(s => about.Any(n => Holds(s.Sentence, n)) && names.Any(n => Holds(s.Sentence, n))).Take(2).ToList();
    }

    private static readonly (string Zh, string En)[] Sizes = [("大", "large|big|huge"), ("小", "small|little"), ("长", "long"), ("短", "short"), ("多", "many"), ("少", "few"), ("高", "high"), ("低", "low")];

    public static bool Compares(string question) => Compared.IsMatch(Lead.Replace((question ?? string.Empty).Trim().TrimEnd(Ends), string.Empty));

    private static readonly Regex Denies = Words(@"^(?:\d+[.、]\s*)?(?<s>[^，。；,]{2,16}?)(?:并|也|都)?(?:不能|不会|不可以|无法)(?:完全)?(?<p>[^，。；,]{2,14})[。；]?$|^(?:The\s+|An?\s+)?(?<s>[A-Za-z][A-Za-z\- ]{1,30}?)\s+(?:never|cannot|can\s+not|does\s+not|do\s+not)\s+(?<p>[^,.;]{4,40})\.?$");

    /// <summary>"两段锁可以避免死锁" in an answer, where the page has 「两段锁协议不能避免死锁」: the page's sentence, when the answer says the other thing and never what the page says.</summary>
    public static (string Sentence, KnowledgeHit Hit)? Contradicted(string answer, IReadOnlyList<KnowledgeHit> pages)
    {
        var said = Regex.Split(answer.Replace("**", string.Empty), @"(?<=[。！？!?\n])|(?<=\.)\s").Where(c => c.Trim().Length > 0).ToList();
        foreach (var hit in pages)
        {
            var last = string.Empty;
            foreach (var sentence in OriginalWords.Sentences(hit.Text ?? hit.Snippet))
            {
                if (Denies.Match(sentence.Trim()) is not { Success: true } m) { last = sentence; continue; }
                // "LRU replaces … It never shows Belady's anomaly."
                var whom = m.Groups["s"].Value.Trim();
                var whole = sentence.Trim();
                if (Regex.IsMatch(whom, "^(?:it|they|this)$", RegexOptions.IgnoreCase))
                {
                    if (FirstThing.Match(last) is not { Success: true } first) continue;
                    (whom, whole) = (first.Groups["x"].Value, last.Trim() + " " + whole);
                }

                var names = new[] { whom, Regex.Replace(whom, "(?:协议|算法|方法)$", string.Empty) }.SelectMany(StudyGlossary.SayingsOf).Where(n => n.Length > 1).Distinct().ToList();
                var does = m.Groups["p"].Value.Trim();
                // an answer in Chinese on an English page: "Belady" is in both
                var latin = does.Any(SearchTerms.IsCjk) ? [] : Regex.Matches(does, "(?<![A-Za-z])[A-Z][A-Za-z]{3,}").Select(w => w.Value).ToList();
                for (var i = 0; i < said.Count; i++)
                    foreach (var clause in Regex.Split(said[i], "(?<=[；;，,])").Where(c => (Holds(c, does) || latin.Count > 0 && c.Any(SearchTerms.IsCjk) && latin.All(w => c.Contains(w, StringComparison.OrdinalIgnoreCase))) && !Not.IsMatch(c) && !Asks.IsMatch(c)))
                    {
                        // of whom it is said: the words before it, and the sentences before when it only points back
                        var before = said[i][..said[i].IndexOf(clause, StringComparison.Ordinal)] + clause;
                        if (PointsBack.IsMatch(said[i])) before = string.Concat(said.Take(i).TakeLast(3)) + before;
                        var other = Regex.Matches(before, "(?<![A-Za-z])[A-Z]{2,}(?![A-Za-z])").LastOrDefault()?.Value;
                        if (names.Any(n => Holds(before, n)) && (other is null || names.Contains(other, StringComparer.OrdinalIgnoreCase))) return (whole, hit);
                    }
            }
        }

        return null;
    }

    private static readonly Regex Asks = Words(@"吗|是否|能否|如果|为|想|\b(?:if|whether|to)\b");
    private static readonly Regex FirstThing = Words(@"^\s*(?:\d+[.、]\s*)?(?:The\s+|An?\s+)?(?<x>[A-Z]{2,8}\b|[A-Za-z][A-Za-z\-]+(?:\s[a-z\-]+)?)");
    private static readonly Regex PointsBack = Words(@"^\s*(?:通过(?:这|该)|(?:这|该|它|因此|所以)|(?:this|it|these|by\s+doing|therefore|thus)\b)");

    private static readonly Regex LectureSaid = Words(@"(?:在)?第\s*(?:\d{1,2}|[一二三四五六七八九十]{1,3})\s*[讲章课](?:里面?|中|上)?(?:说|讲|提|写)?(?:到|过)?的?|\b(?:in|from|of)\s+(?:the\s+)?(?:lecture|chapter)\s*\d{1,2}\b,?|^\s*(?:lecture|chapter)\s*\d{1,2}(?:'s)?\b");

    /// <summary>「数据库第3讲里说的共享锁是什么意思」 without the lecture it does not stand in; a model sent the student back there.</summary>
    public static string WithoutLecture(string question) => WithoutCourse(LectureSaid.Replace(question, " ")).Trim() is { Length: > 3 } left ? Regex.Replace(left, @"\s+", " ") : question;

    // "3. 第三范式和 BCNF" is a heading, "Exercise: compute …" a task
    private static readonly Regex NoSaying = Words(@"^\s*(?:\d+\s*[.、]\s*[^。.!?！？]{0,24}$|(?:exercise|question|homework|练习|习题|思考题?|例题)\s*\d*\s*[:：.])");

    private static readonly Regex WhichBetter = Words(@"哪(?:一)?(?:个|种)|谁|\bwhich\b");

    private static readonly Regex Either = Words(@"^(?<s>.{2,16}?)(?:到底)?(?:能不能|会不会|可不可以|能|会|可以)(?<o>.{2,16}?)(?:吗|么|不)?$|^(?:can|does|do|will)\s+(?<s>.{2,40}?)\s+(?<o>(?:prevent|avoid|cause|guarantee|suffer|solve|allow|need|starve|have|show|use|support|require)s?\b.{1,40})$");

    /// <summary>「两段锁能避免死锁吗」: the words of a yes-or-no question about the material, for the sentence that settles it. A small model says yes to all of them.</summary>
    public static string? YesNo(string question)
    {
        var t = (question ?? string.Empty).Trim().TrimEnd(Ends);
        return Either.Match(t) is { Success: true } m && (t.EndsWith('吗') || t.EndsWith('不') || t.EndsWith('么') || Regex.IsMatch(t, "能不能|会不会|可不可以|^(?:can|does|do|will) ", RegexOptions.IgnoreCase))
            && !Regex.IsMatch(m.Groups["s"].Value, @"[我你您]|\b(?:i|you|we|my|it)\b", RegexOptions.IgnoreCase) ? m.Groups["s"].Value + " " + m.Groups["o"].Value : null;
    }

    /// <summary>"is paging free of internal fragmentation": the 3B said no and yes in two sentences; the page's own go above it.</summary>
    public static bool AsksYesNo(string question) => Regex.IsMatch(Lead.Replace(question.Trim(), string.Empty), @"^(?:is|are|does|do|can|will|has|have)\s+(?!i\b|you\b|we\b|my\b)|(?:吗|么)\W*$|是不是|能不能|会不会", RegexOptions.IgnoreCase);

    private static readonly Regex Not = Words(@"不|没有?|无|从不|\b(?:not?|never|cannot|without|none)\b|n't\b");
    /// <summary>A sentence of each page that has the word.</summary>
    public static IReadOnlyList<(string Sentence, KnowledgeHit Hit)> Holding(string search, string question, IReadOnlyList<KnowledgeHit> pages)
    {
        var words = SearchTerms.ForQuery(search).Where(w => w.Length > 3 && !question.Contains(w, StringComparison.OrdinalIgnoreCase)).ToList();
        return pages.Select(p => (Sentence: OriginalWords.Sentences(p.Text ?? p.Snippet).FirstOrDefault(s => words.Count > 0 && Holds(s, words[^1])), Hit: p)).Where(p => p.Sentence is not null).Take(2).Select(p => (p.Sentence!, p.Hit)).ToList();
    }

    private static readonly HashSet<string> Plain = new(["is", "are", "the", "a", "an", "it", "to", "of", "in", "has", "have", "means", "mean", "do", "does", "always", "really", "就是", "其实"], StringComparer.OrdinalIgnoreCase);

    /// <summary>What the materials say of the thing, and which words of the claim do not stand there; no missing words and the same yes or no: it agrees.</summary>
    public static (string Quote, KnowledgeHit Hit, IReadOnlyList<string> Missing, bool SameSense, string Claimed)? Against(string claim, string thing, IReadOnlyList<KnowledgeHit> pages)
    {
        if (thing.Length < 2) return null;
        claim = claim.Replace("部份", "部分", StringComparison.Ordinal);
        var names = StudyGlossary.SayingsOf(thing);
        var rest = names.Aggregate(claim, (c, n) => Regex.Replace(c, Regex.Escape(n), " ", RegexOptions.IgnoreCase));
        var said = SearchTerms.ForIndex(rest).Where(t => t.Length > 1 && !Plain.Contains(t)).Distinct(StringComparer.Ordinal).ToList();
        if (said.Count == 0) return null;
        (string Quote, KnowledgeHit Hit, List<string> Missing, double Score)? best = null;
        foreach (var hit in pages)
        {
            var sentences = OriginalWords.Sentences(hit.Text ?? hit.Snippet).ToList();
            for (var i = 0; i < sentences.Count; i++)
            {
                if (HeadingOnly.IsMatch(sentences[i]) || !names.Any(n => Holds(sentences[i], n)) || sentences[i].Count(char.IsLetter) < (sentences[i].Any(SearchTerms.IsCjk) ? 8 : 18)) continue;
                var quote = sentences[i];
                while (++i < sentences.Count && Regex.IsMatch(sentences[i], @"^(?:It|They|This|它|这)(?![A-Za-z])")) quote += " " + sentences[i];
                i--;
                var has = SearchTerms.ForIndex(quote).ToHashSet(StringComparer.Ordinal);
                var missing = said.Where(w => !has.Contains(w)).ToList();
                var score = (names.Any(n => quote.StartsWith(n, StringComparison.OrdinalIgnoreCase)) ? 1.5 : 0) + 1 - (double)missing.Count / said.Count;
                if (best is not { } b || score > b.Score) best = (quote, hit, missing, score);
            }
        }

        return best is { } found ? (found.Quote, found.Hit, found.Missing, Not.IsMatch(claim) == Not.IsMatch(found.Quote), Regex.Replace(rest.Trim(), @"^(?:就?是|指的?是?|会|能|要|\s)+", string.Empty).Trim()) : null;
    }

    internal static int NumberOf(string text)
    {
        if (int.TryParse(text, out var n)) return n;
        if (text is "两") return 2;
        if (text.Length == 1 && "一二三四五六七八九十".IndexOf(text[0]) is >= 0 and var at) return at + 1;
        return Array.IndexOf(["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"], text.ToLowerInvariant()) is > 0 and var w ? w : text.Equals("a", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }
}

/// <summary>One thing asked of a course plan. A sentence may ask for several: 「操作系统在哪上课，谁教，几点」, "how much is Test 1 worth and when is it".</summary>
public sealed record PlanClause(PlanClause.Want Kind, string Thing)
{
    /// <summary>The words of the clause itself, in which a course may be named.</summary>
    public string Said { get; init; } = string.Empty;

    /// <summary>The clause that names the other course, when the hours of two are held against each other.</summary>
    public string? With { get; init; }

    public enum Want { Place, Teacher, SameTeacher, ClassTime, Share, Week, Gap }

    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Between = Words(@"[，,；;？?]\s*(?:and\s+|顺便(?:说说|说下|问下?|讲讲)?|还有|另外)?|\s+and\s+|顺便(?:说说|问下?)?|还有");

    private static readonly Regex OfWhich = Words(@"\s+(?:for|in|of)\s+(?:the\s+)?(?<c>[^?]{2,30})$");
    private static readonly Regex Asking = Words(@"^(?:我?(?:想|要)?(?:请?问|知道)一?下?|请问|帮我(?:看看|查查?)一?下?|(?:can|could)\s+you\s+tell\s+me|(?:i\s+(?:want|need)\s+to\s+know|do\s+you\s+know|tell\s+me))\s*[，,]?\s*(?=.{3})");

    private static readonly (Want Kind, Regex Form)[] Short =
    [
        (Want.SameTeacher, Words(@"(?:是)?同一(?:个|位)(?:人|老师|讲师)|\bthe\s+same\s+(?:person|lecturer|teacher|one)\b")),
        (Want.Place, Words(@"^.{0,14}?在(?:哪|什么)(?:一)?(?:个|栋|幢|间|座)?(?:楼|教室|地方|讲堂|礼堂)(?:里)?(?:上课?)?$|^(?:在)?(?:哪儿?|哪里|什么地方)(?:上课?)?$|^(?:哪个|什么)教室$|^(?:and\s+)?where(?:\s+is\s+(?:it|that|the\s+class))?$|^(?:which|what)\s+(?:room|venue|hall)$")),
        (Want.Teacher, Words(@"^(?:是)?谁(?:来)?(?:教|上|讲)(?:的)?$|^老师是谁$|^who\s+(?:teaches|is\s+teaching|gives)\s+(?:it|that|the\s+class)$|^who(?:'s|\s+is)\s+the\s+(?:lecturer|teacher)$")),
        (Want.ClassTime, Words(@"^(?:是)?(?:几点|什么时候|星期几|周几)(?:上课|开始)?$|^(?<t>.{2,20}?)(?:课)?(?:是)?(?:几点|什么时候|星期几|周几)上课$|^(?:what\s+time|when)\s+(?:is|does)\s+(?:that|the|this|our|my)\s+(?:class|lecture)(?:\s+start)?$|^(?:what\s+time|when)\s+(?:is|does)\s+(?:the\s+)?(?<t>.{3,30}?)\s+(?:class|lecture)(?:\s+(?:start|on|held))?$")),
        (Want.Gap, Words(@"^(?:那|这|之后|以后|周|后)*(?:再)?隔(?:多久|几周|多长时间)(?:后)?(?:才)?(?:是|有|考)?(?<t>.{2,12})$")),
        (Want.Week, Words(@"^(?:when|which\s+week|what\s+week)\s+is\s+it$|^(?:which|what)\s+week\s+(?:do|did|will)\s+we\s+(?:do|cover|have|learn)\s+(?:it|that)$|^(?:(?:这个?|它)?(?:是|在)?第几周(?:讲|考|交|展示|汇报|开始|截止)?(?:的)?)$|^(?:and\s+)?when(?:\s+is|'?s)\s+(?:the\s+|my\s+|our\s+)*(?<t>(?:group\s+|project\s+)?(?:test(?:\s*\d)?|quiz(?:\s*\d)?|mid-?terms?(?:\s+test)?|project|presentation|demo(?:nstration)?))(?:\s+(?:for|in|of)\s+.{2,30})?$")),
        // "which has a bigger final, OS or databases", 「哪门期末占得多」: the share in each
        (Want.Share, Words(@"^(?:那)?(?<t>期末|期中|小测|作业|项目|考试|实验报告|小组汇报)(?:考试)?呢?[，,\s]*哪(?:一)?(?:门|个)(?:课)?(?:占|占比|比重|分量)(?:得|的)?(?:更|比较)?(?:多|高|大|重)$")),
        (Want.Share, Words(@"^.{0,20}?哪(?:一)?(?:门|个)(?:课)?的?(?<t>期末|期中|小测|作业|项目|考试|实验报告|小组汇报)(?:考试)?(?:占|占比|比重|分量)(?:得|的)?(?:更|比较)?(?:多|高|大|重)$|^which\s+(?:course\s+|class\s+|one\s+)?(?:has|gives|puts)\s+(?:a\s+|the\s+)?(?:bigger|higher|larger|heavier|biggest|highest|more\s+important)\s+(?<t>final|midterm|test|project|homework|quiz)(?:\s+(?:exam|weight|share))?(?:\s+.{2,40})?$")),
        (Want.Week, Words(@"^(?<t>.{2,14}?)(?:是|在|要)*第几周(?:讲|考|交|上|学|说)(?:的|到|了|过)*$")),
        // 「跟死锁一周吗」 after "in which week is the banker's algorithm"
        (Want.Week, Words(@"^(?:跟|和|与)(?<t>.{2,12}?)(?:是|在)*(?:同)?一(?:个)?周(?:吗|么)?$|^(?:is\s+(?:it|that)\s+)?(?:in\s+)?the\s+same\s+week\s+as\s+(?<t>.{2,30})$")),
        (Want.Share, Words(@"^(?:它|这个)?占(?:多少|几)(?:分|%)?$|^how\s+much\s+is\s+it\s+worth$|^how\s+many\s+marks\s+(?:is|are|does)\s+(?:the\s+)?(?<t>.{2,40}?)\s+(?:worth|carry|count(?:s)?(?:\s+for)?)$|^(?:what|how\s+many)\s+(?:percent|marks)\s+is\s+it(?:\s+worth)?$")),
    ];

    public static IReadOnlyList<string> Pieces(string sentence) => Between.Split(sentence).Select(p => p.Trim().TrimEnd('?', '？', '。', '.', ' ')).Where(p => p.Length > 0).ToList();

    private static readonly Regex Bring = Words(@"(?:可以|能不能|能|让|准|可不可以|允许).{0,4}(?:带|用|拿)(?<x>计算器|笔记|小抄|手机|词典|字典|课本|电脑)|\b(?:bring|use|allow(?:ed|s)?|take)\b.{0,20}?\b(?<x>calculators?|notes?|cheat\s*sheets?|phones?|dictionar(?:y|ies)|textbooks?|laptops?)\b|\b(?<x>calculators?|notes?|cheat\s*sheets?|phones?)\s+(?:is\s+|are\s+)?allowed\b");

    /// <summary>"Can I bring a calculator to the final?": the thing.</summary>
    public static string? Brought(string question) => Bring.Match(question) is { Success: true } m ? Regex.Replace(m.Groups["x"].Value, "s$", string.Empty) : null;

    private static readonly Regex WithDay = Words(@"^(?:和|跟|与).{2,12}?(?:课)?(?:是|在)*(?:同)?一(?:天|个?时间)(?:上课?|吗|么)*$|^(?:is|are)\s+(?:it|that|they)\s+(?:on\s+)?the\s+same\s+(?:day|time)\s+as\s+.{2,30}$");
    private static readonly Regex OnlyWhen = Words(@"^(?:and\s+)?(?:when|(?:at\s+)?what\s+time|什么时候|几点|星期几)(?:呢)?[?？]?$");
    private static readonly Regex AndThat = Words(@"^(?:那|and\s+|what\s+about\s+|how\s+about\s+)*(?:the\s+)?(?<t>.{2,30}?)(?:呢|\?|？)$");

    /// <summary>One clause; null when it asks nothing of a plan.</summary>
    public static PlanClause? Of(string clause)
    {
        clause = Asking.Replace(clause.Trim(), string.Empty).TrimEnd('?', '？', '.', ' ');
        clause = Regex.Replace(Regex.Replace(clause, @"(?:来着|来的|呀|啊|呢)+$", string.Empty), @"^(?:那|这)(?:门|个)课的?(?=.{3})", string.Empty);
        if (OfWhich.Match(clause) is { Success: true } of && StudyTurn.Course(of.Groups["c"].Value) is not null) clause = clause[..of.Index];
        var t = Regex.Replace(clause.Trim().TrimEnd('?', '？', '。', '.', ' '), @"^(?:那|那么|and|so|ok)[\s，,]+", string.Empty, RegexOptions.IgnoreCase);
        foreach (var (kind, form) in Short) if (form.Match(t) is { Success: true } m) return new PlanClause(kind, m.Groups["t"].Value.Trim());
        if (PlanFact.Of(t) is { } fact) return new PlanClause(fact.Kind switch { PlanFact.Kind.Place => Want.Place, PlanFact.Kind.Teacher => Want.Teacher, _ => Want.Share }, fact.Kind == PlanFact.Kind.Share ? Regex.Replace(fact.Thing, @"^(?:the|my|our|a)\s+", string.Empty, RegexOptions.IgnoreCase) : string.Empty);
        return WeekAsked.Topic(t) is { } week ? new PlanClause(Want.Week, week) : null;
    }

    /// <summary>Everything the sentence asks of the plan, and whether that is all it asks. A clause without a thing of its own goes on about the one before.</summary>
    public static (IReadOnlyList<PlanClause> Clauses, bool All) In(string sentence)
    {
        var pieces = Between.Split(sentence).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (pieces.Count > 1) pieces.RemoveAll(p => p.Split([" or ", " and ", "还是", "和"], StringSplitOptions.None).All(c => StudyTurn.Course(Regex.Replace(c.Trim(), @"^or\s+|[?？.]$", string.Empty)) is not null));   // "…, OS or databases"
        var read = pieces.Select(p => Of(p) is { } own ? own with { Said = p } : null).ToList();
        for (var i = 1; i < pieces.Count; i++)
        {
            if (read[i - 1] is not { } before) continue;
            // "who gives the lectures and when", "how much is Test 1 worth and when"
            if (OnlyWhen.IsMatch(pieces[i])) read[i] = new PlanClause(before is { Kind: Want.Share or Want.Week, Thing.Length: > 1 } ? Want.Week : Want.ClassTime, before.Kind is Want.Share or Want.Week ? before.Thing : string.Empty) { Said = pieces[i] };
            // 「在哪栋楼，谁上，跟数据库是同一天吗」: the hours of both
            else if (read[i] is null && WithDay.Match(pieces[i].TrimEnd('?', '？')) is { Success: true }) read[i] = new PlanClause(Want.ClassTime, string.Empty) { Said = pieces[i], With = pieces[0] };
            // 「数据库的小组汇报占多少，操作系统的项目呢」
            else if (read[i] is null && before is { Kind: Want.Share or Want.Week, Thing.Length: > 1 } && AndThat.Match(pieces[i]) is { Success: true } also && StudyTurn.WithoutCourse(also.Groups["t"].Value) .TrimStart(' ', '的') is { Length: > 1 } its) read[i] = before with { Thing = its, Said = pieces[i] };
        }

        if ((pieces.Count < 2 || read.All(r => r is null)) && Of(sentence) is { } one) return ([one], true);
        var found = new List<PlanClause>();
        // "what is a TLB, and which week do we do it": the thing of the clause before
        var spoken = pieces.Zip(read).Where(p => p.Second is null).Select(p => StudyTurn.Tidy(SubjectAsked.Of(p.First))).FirstOrDefault(s => s.Length is > 1 and < 24) ?? string.Empty;
        foreach (var clause in read.OfType<PlanClause>())
            found.Add(clause.Thing.Length > 0 || clause.Kind is not (Want.Share or Want.Week) ? clause : clause with { Thing = found.LastOrDefault(f => f.Thing.Length > 0)?.Thing ?? spoken });
        return (found, found.Count == pieces.Count && pieces.Count > 0);
    }

    /// <summary>What the sentence asks besides the plan: "what is a TLB, why does it help".</summary>
    public static string Rest(string sentence) => string.Join(sentence.Any(SearchTerms.IsCjk) ? "，" : ", ", Between.Split(sentence).Select(p => p.Trim()).Where(p => p.Length > 0 && Of(p) is null));

    private static readonly Regex Matter = Words(
        @"计算器|(?:能|可以|让|准)?带.{0,6}(?:笔记|资料|词典|手机|小抄|进考场)|开卷|闭卷|(?:迟|晚)交|占(?:多少|几)|成绩构成|上课(?:时间|地点)|几点上课|在哪.{0,3}上课?|谁教|老师是谁|(?:第几|哪一?)周"
        + @"|\b(?:calculators?|cheat\s*sheets?|open[-\s]book|closed[-\s]book|worth|venue|who\s+teaches|which\s+week|what\s+week|days?\s+late)\b|\bbring\b.{0,40}\b(?:exam|final|test|quiz)\b|\b(?:test|quiz|exam|midterm|final)\b.{0,30}\bwhen\b|\bwhen\b.{0,20}\b(?:test|quiz|exam|midterm|final|class)\b");

    /// <summary>How a course is run: what a plan says and a lecture does not.</summary>
    public static bool OfPlan(string question) => Matter.IsMatch(question) || PlanFact.AsksLargest(question) || In(question).Clauses.Count > 0;

    private static readonly Regex PlanName = Words(@"课程(?:安排|计划|大纲|说明)|教学(?:计划|大纲|安排)|\bcourse[\s_-]*(?:plan|outline|info(?:rmation)?|schedule|guide)\b|\bsyllabus\b|\bteaching[\s_-]*plan\b|\b(?:rancangan|pelan)[\s_-]+(?:kursus|pengajaran|kuliah)\b|\bsilibus\b");

    public static bool IsPlan(string name, string firstText) => PlanName.IsMatch(Regex.Replace(name, @"[_\-.]+", " ")) || PlanName.IsMatch(firstText.Length > 200 ? firstText[..200] : firstText);
}
