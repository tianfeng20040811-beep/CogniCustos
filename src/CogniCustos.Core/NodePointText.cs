using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-24 (real window, F25): a key point has to say something. 「节点入队」 or "Order of the nodes" only names a thing, and a card of
/// such names is no use to anybody. Pure code, by the words that make a statement; and the sentences of a page that speak of a node,
/// for when the model wrote names only.
/// </summary>
public static partial class NodePointText
{
    /// <summary>Whether the text states something (what it is, how, when, why) and does not only name it.</summary>
    public static bool IsSentence(string? text)
    {
        // a question, a line that opens a list ("in two ways:") and a line of code or a tag state nothing
        if (Unsaid().IsMatch(text ?? string.Empty) || AsksInChinese().IsMatch(text ?? string.Empty)) return false;
        var t = Ends().Replace(Bullet().Replace((text ?? string.Empty).Trim(), string.Empty), string.Empty);
        if (t.Length == 0) return false;
        // "Enqueue: adds a node at the rear" says something after the name; "Queue operations: enqueue" does not
        if (Named().Match(t) is { Success: true } named) return IsSentence(t[named.Length..]) || Size(t[named.Length..]) >= 8;
        return t.Any(SearchTerms.IsCjk) ? SaysInChinese(t) : SaysInLatin(t);
    }

    private static bool SaysInChinese(string t)
    {
        if (WhatFor().IsMatch(t) || LeftOpen().IsMatch(t)) return false; // 「要解决的问题」; 「进入临界区的条件是」
        if (ShortOrder().IsMatch(t)) return false; // 「避免部分依赖」
        if (IsWhat().Match(t) is { Success: true } same && same.Groups["a"].Value.EndsWith(same.Groups["b"].Value, StringComparison.Ordinal)) return false; // 「线程栈的大小是栈的大小」
        if (Formula().IsMatch(t) || ChineseVerb().IsMatch(t) || WhoDoesWhat().IsMatch(t)) return true;
        // nothing that makes it a statement: two parts, or long and not ending in a noun after 的 (「数据库规范化的主要目的」)
        // (each part in Chinese: "size_t stacksize; 线程栈的大小" is a line of code with its name beside it)
        if (t.Split('，', ',', '；', ';') is { Length: > 1 } parts && parts.All(p => Size(p) >= 4 && p.Any(SearchTerms.IsCjk))) return true;
        return Size(t) >= 14 && !NounAtEnd().IsMatch(t);
    }

    private static bool SaysInLatin(string t)
    {
        var words = Word().Count(t);
        if (EnglishLeftOpen().IsMatch(t)) return false; // "Public key cryptography works if…"; "The operating system provides"
        if (Formula().IsMatch(t) || EnglishVerb().IsMatch(t) || ThirdPerson().IsMatch(t) || PluralVerb().IsMatch(t)) return words >= 3;
        return words >= 8 || (words >= 4 && (VerbThenObject().IsMatch(t) || Command().IsMatch(t) || AnswerLanguage.IsMalayText(t)));
    }

    /// <summary>
    /// The page's sentences that speak of the node, best first match, at most <paramref name="max"/>, in the page's order. The node's words
    /// in one script are enough: 「入队（Enqueue）」 finds the English page's sentence on enqueue.
    /// </summary>
    public static IReadOnlyList<string> About(string node, IReadOnlyList<string> sentences, int max)
    {
        var terms = SearchTerms.ForIndex(node).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var scripts = terms.GroupBy(t => t.Any(SearchTerms.IsCjk)).Select(g => g.ToList()).ToList();
        double Share(string sentence)
        {
            var own = SearchTerms.ForIndex(sentence).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return scripts.Count == 0 ? 0 : scripts.Max(s => s.Count(own.Contains) / (double)s.Count);
        }

        return sentences.Select((s, i) => (Text: s, At: i, Share: IsSentence(s) && !GoesOnFromBefore().IsMatch(s) && !IsOfAnother(s, node) ? Share(s) : 0))
            .Where(s => s.Share >= 0.6)
            .OrderByDescending(s => s.Share).ThenBy(s => s.At)
            .Take(max)
            .OrderBy(s => s.At)
            .Select(s => s.Text)
            .ToList();
    }

    /// <summary>
    /// Whether a quote in the point's own language bears the point out. That it stands on the page is not enough: a heading or a line of a
    /// table is a name, and 「线程栈的大小」 says nothing of 「决定了内存分配」. Of what the point says beside the node's own words, a name has
    /// to hold two fifths and a sentence some; and one of the two saying "not" where the other does not is the opposite.
    /// </summary>
    public static bool BearsOut(string quote, string point, string node)
    {
        var said = Said(point);
        var own = said.Except(Said(node), StringComparer.OrdinalIgnoreCase).ToList();
        if (own.Count == 0) own = said;
        var there = Said(quote);
        var chinese = point.Any(SearchTerms.IsCjk);
        int Weight(string term) => chinese && !SearchTerms.IsCjk(term[0]) ? 3 : 1; // stacksize in a Chinese sentence says more than two characters do
        var share = own.Where(t => there.Any(o => SameWord(t, o))).Sum(Weight) / (double)Math.Max(1, own.Sum(Weight));
        return share >= (IsSentence(quote) ? 0.15 : 0.4) && EvidenceWords.Denied(quote) == EvidenceWords.Denied(point);
    }

    /// <summary>Two points that were given the same sentence and say it in half the same words: the second adds nothing. Other numbers or names, and it is another point.</summary>
    public static bool Repeats(string point, string before)
    {
        var (a, b) = (Said(point), Said(before));
        if (point.Any(SearchTerms.IsCjk) ? !a.Where(t => !SearchTerms.IsCjk(t[0])).ToHashSet().SetEquals(b.Where(t => !SearchTerms.IsCjk(t[0]))) : !a.Where(t => char.IsDigit(t[0])).ToHashSet().SetEquals(b.Where(t => char.IsDigit(t[0])))) return false;
        return a.Count(t => b.Any(o => SameWord(t, o))) * 2 >= Math.Min(a.Count, b.Count);
    }

    /// <summary>
    /// The quote names another one of the row the node stands in: 「第二范式」 with "1NF: …" or "third normal form …". Only when the node has
    /// a number in its name and the quote has others and not that one.
    /// </summary>
    public static bool IsOfAnother(string quote, string node)
    {
        var (own, there) = (Places(node), Places(quote, node));
        return own.Count == 1 && there.Count > 0 && !Places(quote).Contains(own.First());
    }

    /// <summary>
    /// The places in a row a text names. "leaves first" and "the first packet" are none for "Second normal form": in the node's own language
    /// what comes after the number has to be in the node's name.
    /// </summary>
    private static HashSet<int> Places(string text, string? node = null) => Place().Matches(text).Where(m =>
        node is null || m.Groups["of"].Value is not { Length: > 0 } of || of.Any(SearchTerms.IsCjk) != node.Any(SearchTerms.IsCjk) || node.Contains(of, StringComparison.OrdinalIgnoreCase)).Select(m =>
        m.Groups["n"].Success ? int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)
        : m.Groups["zh"].Success ? "一二三四五六七八九十".IndexOf(m.Groups["zh"].Value[0]) + 1
        : Array.IndexOf(EnglishPlaces, m.Groups["en"].Value.ToLowerInvariant()) + 1).ToHashSet();

    private static readonly string[] EnglishPlaces = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];

    /// <summary>
    /// The quote stands on the page under another one of the row: the nearest short line above it that is numbered as the node is, or is
    /// written like the node with one part changed ("3NF" for 「第二范式」, "Half Duplex" for "Full Duplex"), is not the node's.
    /// </summary>
    public static bool IsUnderAnother(string quote, string node, string? page)
    {
        var lines = (page ?? string.Empty).Split('\n').Select(OneLine).Where(l => l.Length > 0).ToList();
        var first = ReaderEvidence.Normalize(OneLine(quote.Trim().Split('\n')[0]));
        var at = first.Length == 0 ? -1 : lines.FindIndex(l => ReaderEvidence.Normalize(l).Contains(first, StringComparison.Ordinal));
        for (var i = at - 1; i >= 0 && i >= at - 6; i--)
        {
            if (Size(lines[i]) > 12 || IsSentence(lines[i])) continue;
            if (Places(node).Count == 1 && Places(lines[i]) is { Count: 1 } place) return !place.SetEquals(Places(node));
            if (string.Equals(lines[i], node, StringComparison.OrdinalIgnoreCase)) return false;
            if (IsBeside(lines[i], node)) return true;
        }

        return false;
    }

    /// <summary>As long as the node and like it in half its words (characters in Chinese) or more, in the same places, but not in all.</summary>
    private static bool IsBeside(string line, string node)
    {
        static List<string> Units(string t) => t.Any(SearchTerms.IsCjk) ? t.Where(SearchTerms.IsCjk).Select(c => c.ToString()).ToList() : Word().Matches(t).Select(m => m.Value).ToList();
        var (a, b) = (Units(line), Units(node));
        if (a.Count != b.Count || a.Count < 2 || line.Any(SearchTerms.IsCjk) != node.Any(SearchTerms.IsCjk)) return false;
        var same = a.Zip(b).Count(p => string.Equals(p.First, p.Second, StringComparison.OrdinalIgnoreCase));
        return same * 2 >= a.Count && same < a.Count;
    }

    /// <summary>The page's line a quote is in, bullet left off: the name of a variable says nothing without the note beside it.</summary>
    public static string LineOf(string quote, string? page)
    {
        var q = ReaderEvidence.Normalize(quote);
        return (page ?? string.Empty).Split('\n').Select(OneLine).FirstOrDefault(l => ReaderEvidence.Normalize(l).Contains(q, StringComparison.Ordinal)) ?? quote;
    }

    /// <summary>The first sentence of a point that has several and was asked to have one; as it is when the first part is only a name.</summary>
    public static string FirstSentence(string text) =>
        SentenceBreak().Match(text) is { Success: true } end && IsSentence(text[..end.Index]) ? text[..(end.Index + 1)].Trim() : text;

    /// <summary>A sentence, or a statement in signs ("flag[0] = true;"): something that can bear a point out. "size_t stacksize;" is a name.</summary>
    public static bool States(string quote) => IsSentence(quote) || Formula().IsMatch(quote);

    /// <summary>
    /// The part of a quote that is on the page when the whole is not: a model writes the heading or the label in front
    /// ("2NF: 'Every column …'", "Full Duplex ⏎ Stations both …"), or a word more or less than the page. Of at most four parts the one
    /// that has most in common with the point, then the longest; a quote of the whole page has none.
    /// </summary>
    public static string PartOnPage(string quote, string point, string? pageText, string? selection, IReadOnlyList<string> sentences)
    {
        if (ReaderEvidence.Verify(quote, pageText, selection)) return quote;
        var said = Said(point);
        int InCommon(string part) => EvidencePick.SameLanguage(point, part) ? Said(part).Count(o => said.Any(t => SameWord(t, o))) : EvidenceAnchors.Count(point, part);
        var parts = QuoteParts().Split(quote).Select(p => p.Trim(' ', '"', '\'', '“', '”', '‘', '’', '.', '。', '．')).Where(p => p.Length >= ReaderEvidence.MinQuote).ToList();
        return parts.Count > 4 ? string.Empty : parts.Where(p => ReaderEvidence.Verify(p, pageText, selection)).OrderByDescending(InCommon).ThenByDescending(p => p.Length).FirstOrDefault()
                                                 ?? parts.Select(p => EvidenceWords.Find(p, sentences)).FirstOrDefault(p => p is not null) ?? string.Empty;
    }

    public static bool IsQuestion(string text) => Asks().IsMatch(text);

    /// <summary>A line in letters only and a Chinese one after it are two sentences, whatever the slide's line breaks look like.</summary>
    public static IEnumerable<string> ByScript(string sentence)
    {
        var from = 0;
        foreach (Match m in LineBreak().Matches(sentence))
            if (sentence[from..m.Index] is var before && !before.Any(SearchTerms.IsCjk) && Word().Count(before) >= 4 && SearchTerms.IsCjk(sentence[m.Index + m.Length]))
            {
                yield return before.Trim();
                from = m.Index + m.Length;
            }

        yield return sentence[from..].Trim();
    }

    /// <summary>What a text is compared by: its words, and Chinese two characters at a time.</summary>
    private static List<string> Said(string text)
    {
        var all = SearchTerms.ForIndex(text).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var words = all.Where(t => t.Length > 1 || !SearchTerms.IsCjk(t[0])).ToList();
        return words.Count > 0 ? words : all;
    }

    /// <summary>The same term, or an English word in another form (send, sending; simultaneous, simultaneously).</summary>
    private static bool SameWord(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;
        var shorter = Math.Min(a.Length, b.Length);
        if (shorter < 4 || !a.All(char.IsAsciiLetter) || !b.All(char.IsAsciiLetter)) return false;
        return string.Compare(a, 0, b, 0, Math.Max(4, shorter - 1), StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>A point too long for the card ends where a part of it ends, with "…", never inside a word.</summary>
    public static string Short(string text, int units)
    {
        if (ReaderActionRules.NameUnits(text) <= units) return text;
        var fits = text;
        while (ReaderActionRules.NameUnits(fits) >= units) fits = fits[..^1];
        var at = PartEnd().Matches(text).Select(m => m.Index).LastOrDefault(i => i <= fits.Length);
        if (at < fits.Length / 2) at = text[..fits.Length].Any(SearchTerms.IsCjk) ? 0 : fits.LastIndexOf(' ');
        return (at > 0 ? fits[..at] : fits).TrimEnd() + "…";
    }

    /// <summary>A sentence as one line: the page's own line breaks go, without a space inside Chinese, and so does the bullet in front.</summary>
    public static string OneLine(string text) => Bullet().Replace(Spaces().Replace(ChineseBreak().Replace(text, string.Empty), " ").Trim(), string.Empty);

    /// <summary>One for a Chinese character, two for a word in letters or a number.</summary>
    private static int Size(string t) => t.Count(SearchTerms.IsCjk) + 2 * Word().Count(t);

    [GeneratedRegex(@"[?？:：{}]\s*$|;\s*$(?<![\u4e00-\u9fff]\s*;\s*)(?<=[=(){}<>\[\]].*)|</?[A-Za-z][\w:]*(?:\s[^>]*)?/?>|\w\.\w+\([^)]*\)\s*[;{]", RegexOptions.Singleline)]
    private static partial Regex Unsaid();

    [GeneratedRegex(@"\b(?:if|the|an?|of|to|and|or|with|for|by|is|are|was|were|from|in|on|at|that|which|when|because|as|than|provides?|includes?|contains?|requires?|allows?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnglishLeftOpen();

    [GeneratedRegex(@"^(?<a>[^，。；]{2,}?)(?:就是|指的是|是指|是|为)(?<b>[^，。；]{2,})$")]
    private static partial Regex IsWhat();

    [GeneratedRegex(@"[?？]\s*$")]
    private static partial Regex Asks();

    [GeneratedRegex(@"\s*\r?\n\s*(?=\S)")]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"[。！？；](?=\s*\S)|(?<=[a-z)]{3})[.!?](?=\s+[A-Z])")]
    private static partial Regex SentenceBreak();

    /// <summary>「接收方如何确认数据是否收到」: a question without its mark. 「调度算法决定如何分配时间片」 is none.</summary>
    [GeneratedRegex(@"^(?![^，。；]*(?:决定|规定|描述|说明|定义|指定|表示|记录|告诉|指出))[^，。；]*(?:如何|怎么|怎样|为什么|是什么|有哪些)[^，。；]*$")]
    private static partial Regex AsksInChinese();

    /// <summary>「避免部分依赖」: an order of a few characters says neither who nor how.</summary>
    [GeneratedRegex(@"^(?:避免|防止|确保|保证|允许|提供)[^，。；]{1,6}$")]
    private static partial Regex ShortOrder();

    [GeneratedRegex(@"\r?\n|：\s*|:\s|(?<=[.。．])\s|\s[•●▪]\s")]
    private static partial Regex QuoteParts();

    /// <summary>第二, "third", 1NF, Step 3, Layer 4: a place in a row.</summary>
    [GeneratedRegex(@"第\s*(?:(?<n>\d{1,2})|(?<zh>[一二三四五六七八九十]))(?![\d一二三四五六七八九十])(?<of>[\u4e00-\u9fff]?)|\b(?<n>\d{1,2})(?!(?:[KMGT]?B|[KMG]?HZ|[KMGT]?BPS|[KCM]M|MS)\b)[A-Z]{2,}\b|\b(?i:step|phase|level|layer|stage|type|rule)\s+(?<n>\d{1,2})\b|\b(?<en>(?i:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth))\s+(?<of>[A-Za-z]+)", RegexOptions.CultureInvariant)]
    private static partial Regex Place();

    /// <summary>The second half of a sentence a slide breaks (「是进程内的指令执」): no sentence to show by itself.</summary>
    [GeneratedRegex(@"^\s*[是的和了等与及或，。、；）)]")]
    private static partial Regex GoesOnFromBefore();

    [GeneratedRegex(@"[\s。．.!！;；,，、…]+$")]
    private static partial Regex Ends();

    [GeneratedRegex(@"[。！？；，;,](?=.)|[.!?](?=\s)", RegexOptions.Singleline)]
    private static partial Regex PartEnd();

    [GeneratedRegex(@"^[^:：。.!！?？]{1,30}[:：]\s*(?=\S)")]
    private static partial Regex Named();

    [GeneratedRegex(@"[A-Za-z0-9][A-Za-z0-9'’\-]*|[À-ÖØ-öø-ɏ]+")]
    private static partial Regex Word();

    /// <summary>"front = rear", "O(n) → O(1)": a statement in signs.</summary>
    [GeneratedRegex(@"[=<>≤≥≠≈→⇒]")]
    private static partial Regex Formula();

    /// <summary>的 and a few characters at the end: a name with something in front of it.</summary>
    [GeneratedRegex(@"的[^的，。；]{1,8}$")]
    private static partial Regex NounAtEnd();

    /// <summary>What it is stands after the last word, and nothing does.</summary>
    [GeneratedRegex(@"(?:是|为|包括|包含|由|把|被|和|与|或|以及|分为|例如|比如)$")]
    private static partial Regex LeftOpen();

    [GeneratedRegex(@"^(?:可能[^，。；是有]{0,3}|(?:要|需要|应该?|能够?|会)[^，。；是有]{1,6})的[^的，。；]{1,6}$")]
    private static partial Regex WhatFor();

    /// <summary>
    /// The words a Chinese statement is made with. Doing words alone are left out (插入, 删除, 入队): 「删除节点」 is the name of an operation.
    /// What stands behind some of them keeps terms out: 有向图, 功能, 需求, 不可重复读.
    /// </summary>
    [GeneratedRegex(@"(?<!非)是(?!否|非)|(?<!所|占|私|公|国|固|特|共)有(?!效|限|序|向|关|害|趣|机|色|丝|氧|理数|符号)|没有|无(?:法|需|须|论)|不(?!同|等式|变式|变量|可重复|动产|定|良|平衡|规则|相容|连续|确定|足(?:$|之处))"
                    + @"|必须|一定|需(?!求)|(?<!响|对|反|适|相|供|效)应(?!用|急|力|变|激|答)|可以|(?<!功|性|智|职|技|潜|动|势|热|电|核|光|节|机|官|才|效|产|储|赋)能(?!力|量|源|级|耗|效|见度|指数|带)"
                    + @"|(?<!社|机|工|协|学|议|委员|晚|体|商|教)会(?!议|话|员|计|场|合|社|徽)|(?<!主|重|需|必|概|摘|纲|简|首|次|扼|提|纪|紧|机)要(?!点|素|求|件|害|领|义|旨|塞)"
                    + @"|位于|大于|小于|等于|高于|低于|多于|少于|早于|晚于|用于|属于|取决于|用来|来自|(?<!自|理|缘|路|事)由(?!来)|(?<!主|服|顺|随|侍)从(?!属|句|机|业|众|动)|到(?!达率|期|岸|场)"
                    + @"|(?<!潜|内|外|实|现|自|所)在(?!线|校|职|野|建|途)|存在(?!性|主义)|把(?!手|握|关)|被(?!子|动|试|除数|减数|告)|(?<!转|出)让|给(?!定|水|药)|将(?!来|军)|使得|使用.+(?=来|存|保存|表示|实现)"
                    + @"|是指|指的是|叫做|称为|称作|成为|变成|作为|视为|为(?=\s*[A-Za-zΟΘ\d一二两三四五六七八九十空零真假])|表示(?!法|方|形式|学|$)|包括|包含(?!关系)|含有|分为|分成|导致|引起|造成|防止|避免|保证(?!金|书)|确保|允许|提供(?!者|商|方)|决定(?!系数|因素|性|树|论)|返回(?!值|地址|类型|语句|$)|依赖(?!关系|倒置|注入|项|性|图|$)"
                    + @"|了(?!解|望|结)|着(?!色|陆|重|床|力)|(?<!所|心|获|值|求|取)得(?!分|失|数|知|出)|如果|因为|由于|所以|因此|但|否则|通常|往往|总是|经常|才(?!能|干|华)|就(?!业|绪|诊|地)|只(?!读)|都(?!市|城)|越.+越|当.+时|比.+[大小高低多少快慢长短好差强弱早晚]"
                    + @"|先.{1,8}(?:再|然后|最后)|先(?:出去|出来|进来|进去|处理|执行|做|算|走|用)|(?<=[^\s，。、：])(?:先进先出|后进先出)$")]
    private static partial Regex ChineseVerb();

    [GeneratedRegex(@"\b(?:is|are|was|were|be|been|has|have|had|can|cannot|could|may|might|must|shall|should|will|would|do|does|did|needs?|means|becomes?|happens?|lets|makes|gives|keeps|takes|goes|comes|depends|consists|adalah|ialah|boleh|mesti|perlu|akan|tidak|ada|mempunyai|merupakan)\b|n't\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnglishVerb();

    /// <summary>
    /// 「接收方发送 ACK」: somebody who does it, the doing word, and what it is done to. With a kind of thing at the end it is a name
    /// (消息传递机制, 资源请求算法), and so is a doing word with nobody in front (发送确认).
    /// </summary>
    [GeneratedRegex(@"^(?:[^，。；的]{0,12}(?:方|者|端|器|机|户|程|站点?|系统|协议|管道|数据包|分组|事务|函数|节点|路由|主机|内核|服务|对象|类))(?:同时|分别|只|再|直接|各自|共同|依次|自动)?(?:发送|发回|接收|收到|请求|占用|持有|保存|修改|读取|写入|调用|执行|生成|产生|获取|释放|使用|采用|遵循|满足|检查|连接|走|返回|拥有|处理)[^，。；]{2,}(?<!过程|机制|算法|方式|方法|策略|权限|控制|管理|原则|条件|结构|类型|操作|步骤|模型|流程|顺序|技术|协议|延迟|时间|表|图)$")]
    private static partial Regex WhoDoesWhat();

    /// <summary>"Pipelining minimizes delay": words in -s that are hardly ever a plural noun (calls, states, structures, uses are left out).</summary>
    [GeneratedRegex(@"\w\W+(?:requires|reduces|minimi[sz]es|maximi[sz]es|allows|enables|sends|receives|holds|contains|includes|provides|prevents|ensures|guarantees|removes|adds|protects|follows|represents|describes|connects|avoids|creates|deletes|compares|combines|improves|defines|assumes|applies|replaces|translates|converts|determines|enforces|violates|satisfies|eliminates|tells|waits|brings|says|asks|works|serves|occurs)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ThirdPerson();

    /// <summary>"Packets take different routes": a plural at the start and a doing word in its plain form with something after it.</summary>
    [GeneratedRegex(@"^(?:the\s+|all\s+|both\s+|two\s+)?(?:[a-z\-]+\s+){0,2}[a-z]{2,}(?<!ss|us|is)s\s+(?:both\s+|also\s+|only\s+|always\s+|often\s+)?(?:share|use|take|send|receive|hold|need|run|wait|work|allow|cause|depend|follow|keep|make|give|get|go|come|leave|start|stop|return|lead|help|protect|prevent|reduce|contain|include|require|provide|represent|describe|connect|compete|block|carry|read|write|call|store|travel|arrive)\s+(?!cases?\b)\w", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PluralVerb();

    /// <summary>"Push adds an item", "The newest item leaves first": a word in -s or -ed with its object or an adverb after it, not at the start.</summary>
    [GeneratedRegex(@"\w\W+[a-z]{2,}(?:(?<!ss|us|is)s|ed)\s+(?:an?|the|its|their|no|each|every|all|only|one|two|into|onto|new|first|last|once|twice|again|away|out|up|down|before|after|when|if|until|faster|slower)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VerbThenObject();

    /// <summary>"Use a stack to …", "Remove the front node first".</summary>
    [GeneratedRegex(@"^(?:use|add|remove|insert|delete|check|keep|avoid|remember|start|choose|call|make|put|take|set|move|store|read|write|find|compare|divide|multiply|give|get|define|send|split|do|never|always)\s+(?:an?|the|it|its|only|all|each|every|one|two|no|not)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Command();

    [GeneratedRegex(@"(?<=[一-鿿，。、；：！？（）])[ \t]*\r?\n\s*(?=[一-鿿，。、；：！？（）])")]
    private static partial Regex ChineseBreak();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>A list mark at the start, also as the unreadable character a slide's own symbol font gives.</summary>
    [GeneratedRegex(@"^(?:[\uFFFD\uE000-\uF8FF•●○◦▪■□◆◇►▶➢➤✓∗*·–—\-]+\s+|[\uFFFD\uE000-\uF8FF•●▪■◆►➢➤]+)(?=\S)")]
    private static partial Regex Bullet();
}
