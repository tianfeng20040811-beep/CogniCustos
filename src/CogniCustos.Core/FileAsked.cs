using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// User, 12-24 (「这对么」): "帮我总结一下第5讲" was answered from three passages, one of them a notice about the mid-term, and none of the pages with the algorithms. A sentence that
/// names one of the student's materials is answered from that material; when nothing but the material is asked about, it is read from beginning to end. Which one is meant is
/// read from the file names: 第5讲, lec 5, L3, Week7, 实验二, or the subject in the name.
/// </summary>
public static class FileAsked
{
    /// <param name="Whole">Nothing but the material is asked about: what it says, its main points. Otherwise something in it.</param>
    /// <param name="Page">One page of it was named.</param>
    public sealed record Named(KnowledgeDocument Document, bool Whole, int? Page = null);

    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const string Number = @"(?<n>\d{1,2}|[一二三四五六七八九十]{1,3})";

    private static readonly Regex Refs = Words(
        @"第\s*" + Number + @"\s*(?:个|次|份|节)?\s*(?<k>讲|课|周|章|单元|实验|作业|辅导)(?:的?课件|的?讲义)?"
        + @"|(?<k>实验|作业|辅导|讲义|单元)\s*" + Number + @"(?![\d.年月号日点:：])"
        + @"|(?<![A-Za-z])(?<k>lectures?|lect?|weeks?|wk|chapters?|chap|ch|labs?|practicals?|tutorials?|tut|assignments?|homework|hw|units?)[\s._#-]*0?(?<n>\d{1,2})(?!\d)"
        + @"|(?<![A-Za-z])(?<k>[LW])0?(?<n>\d{1,2})(?![\dA-Za-z])");

    private static readonly Regex PageRef = Words(@"第\s*(?<n>\d{1,3}|[一二三四五六七八九十]{1,3})\s*(?:页|张(?:幻灯片|ppt)?)|\b(?:page|slide|halaman)\s*(?<n>\d{1,3})\b");

    private static readonly Regex Code = Words(@"(?<![A-Za-z])[A-Za-z]{2,4}[\s_-]?\d{3}[A-Za-z]?(?![\dA-Za-z])");

    /// <summary>What a material as a whole is asked for with.</summary>
    private static readonly Regex AsksWhole = Words(
        @"总结|概括|归纳|梳理|概述|综述|(?:讲|说|写|介绍|包括|包含)了?(?:些|点)?(?:什么|啥|哪些)|主要(?:内容|讲|说|是)?|大意|重点|要点|知识点|考点|脉络|框架"
        + @"|\bsummar(?:y|ies|i[sz]e[sd]?)\b|\boverview\b|\b(?:main|key|important)\s+(?:points?|ideas?|topics?|takeaways?)\b|\bgist\b|\brecap\b|\bcover(?:s|ed)?\b|^what\s+does\s+(?:the\s+)?(?:lecture|chapter|week)\s*\d+\s+say\b|\babout\b|\bringkas(?:an|kan)?\b|\bisi\s+(?:penting|utama)\b");

    private static readonly Regex SaysFile = Words(@"课件|讲义|幻灯片|文件|资料|提纲|笔记|那份|这份|\bpdf\b|\bpptx?\b|\bdocx?\b|\bslides?\b|\bnotes?\b|\bhandouts?\b|\bmaterials?\b|\bfile\b|\bnota\b");

    /// <summary>Asked for a day, the plan of the course may hold it as well as the lecture: every material is looked at.</summary>
    private static readonly Regex AsksWhen = Words(@"什么时候|何时|几号|哪天|哪一天|几点|星期几|周几|截止|\bwhen\b|\bdeadline\b|\bdue\b|\bwhat\s+(?:time|day|date)\b|\bbila\b");

    private static readonly Regex Generic = Words(
        @"内容|课件|讲义|幻灯片|文件|资料|提纲|笔记|知识|部分|全部|全文|整个|整份|整讲|整章|所有|一共|简单|详细|具体|一遍|一下|这|那|份|篇|个|里|中|的|了|呢|吧|呀|都|有|是|把|要|想|看|读|再|也|和|及|用|给|对|关于"
        + @"|\b(?:pdf|pptx?|docx?|slides?|notes?|handouts?|materials?|file|lecture|lectures|chapter|week|whole|entire|all|full|of|in|on|from|the|a|an|for|me|my|to|and|is|are|was|does|do|did|it|its|this|that|please|can|could|you|just|quick|short|brief|briefly|give|tell|show|with|content|contents|topic|topics|point|points|nota|kuliah|untuk|saya|tolong|yang|dan|what|whats|which|there|s)\b");

    /// <summary>"第三讲讲了什么" with two third lectures: the files that all fit, when nothing but the material is asked about.</summary>
    public static IReadOnlyList<KnowledgeDocument> Several(string? question, IReadOnlyList<KnowledgeDocument> documents)
    {
        var said = (question ?? string.Empty).Trim();
        if (said.Length is 0 or > 160 || AsksWhen.IsMatch(said) || RefsOf(said) is not { Count: 1 } refs || CodesOf(said).Count > 0) return [];
        if (refs.All(r => r.StartsWith("week", StringComparison.Ordinal)) || !AsksWhole.IsMatch(said) && !PageRef.IsMatch(said) && !Regex.IsMatch(said, @"\bsays?\b", RegexOptions.IgnoreCase)) return [];
        var found = documents.Where(d => d.Kind != "review" && RefsOf(Bare(d.Name)).Overlaps(refs)).ToList();
        if (found.Count < 2 || found.Any(d => IsName(Topic(d.Name)) && Plain(said).Contains(Plain(Topic(d.Name)), StringComparison.Ordinal))) return [];
        var rest = PageRef.Replace(Refs.Replace(said, " "), " ");
        return Plain(Generic.Replace(SubjectAsked.Of(AsksWhole.Replace(rest, " ")), " ")) is { Length: <= 4 } ? found : [];
    }

    public static Named? Of(string? question, IReadOnlyList<KnowledgeDocument> documents)
    {
        var said = (question ?? string.Empty).Trim();
        if (said.Length is 0 or > 160 || AsksWhen.IsMatch(said)) return null;
        var files = documents.Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal)).ToList();
        var codes = CodesOf(said);
        if (codes.Count > 0 && files.Where(d => CodesOf(Bare(d.Name)).Overlaps(codes)).ToList() is { Count: > 0 } ofCourse) files = ofCourse;

        var refs = RefsOf(said);
        var found = refs.Count > 0 ? files.Where(d => RefsOf(Bare(d.Name)).Overlaps(refs)).ToList()
            : AsksWhole.IsMatch(said) || SaysFile.IsMatch(said) || PageRef.IsMatch(said) ? files.Where(d => Topic(d.Name) is var topic && IsName(topic) && Plain(said).Contains(Plain(topic), StringComparison.Ordinal)).ToList() : [];
        // two files of the fifth lecture: the subject in the name tells them apart, or nothing does
        if (found.Count > 1 && found.Where(d => IsName(Topic(d.Name)) && Plain(said).Contains(Plain(Topic(d.Name)), StringComparison.Ordinal)).ToList() is { Count: 1 } bySubject) found = bySubject;
        if (found.Count != 1) return null;
        // "第7周有什么测验" is about the week, not about the slides of that week
        if (refs.Count > 0 && refs.All(r => r.StartsWith("week", StringComparison.Ordinal)) && !AsksWhole.IsMatch(said) && !SaysFile.IsMatch(said) && !PageRef.IsMatch(said)) return null;

        var rest = PageRef.Replace(Refs.Replace(Code.Replace(said, " "), " "), " ");
        foreach (var word in Topic(found[0].Name).Split(' ', StringSplitOptions.RemoveEmptyEntries)) rest = Regex.Replace(rest, Regex.Escape(word), " ", RegexOptions.IgnoreCase);
        var left = Plain(Generic.Replace(SubjectAsked.Of(AsksWhole.Replace(rest, " ")), " "));
        return new Named(found[0], left.Length <= 1, PageRef.Match(said) is { Success: true } page ? NumberOf(page.Groups["n"].Value) : null);
    }

    /// <summary>What is asked about, without the asking and without the name of the material: "护航效应" of "第5讲里护航效应是什么".</summary>
    public static string Subject(string question)
    {
        var rest = SubjectAsked.Of(SaysFile.Replace(PageRef.Replace(Refs.Replace(Code.Replace(question, " "), " "), " "), " "));
        rest = Regex.Replace(rest, @"^[里中的\s]+|\b(?:in|from|of|the|and|slides?|notes?)\b|\s+", " ", RegexOptions.IgnoreCase).Trim();
        return Regex.Replace(rest, @"^(?:what|which|who|how|why|where|when)(?:['’]s|\s+(?:is|are|was|were|does|do|did|can))?\s+(?:an?\s+)?", string.Empty, RegexOptions.IgnoreCase).Trim(' ', '?', '？');
    }

    private static string Bare(string name) => Regex.Replace(Path.GetFileNameWithoutExtension(name), @"[_\-.]+", " ");

    /// <summary>The subject in a file's name: "ABC123_Week7_HashTables.pptx" is about "Hash Tables".</summary>
    internal static string Topic(string name)
    {
        var t = Regex.Replace(Bare(name), @"(?<=[a-z])(?=[A-Z])", " ");
        t = Refs.Replace(Code.Replace(t, " "), " ");
        t = Regex.Replace(t, @"[（(]\s*\d+\s*[)）]|\bv\d+\b|\b(?:final|slides?|notes?|handouts?|copy|new|pdf|pptx?|docx?)\b|课件|讲义|副本|最终版?|扫描件|(?<!\S)\d+(?!\S)", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static bool IsName(string topic) => Plain(topic) is var t && (t.Count(SearchTerms.IsCjk) >= 2 || t.Length >= 4);

    private static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static HashSet<string> CodesOf(string text) => Code.Matches(text).Select(m => Plain(m.Value)).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> RefsOf(string text) => Refs.Matches(Code.Replace(text, " ")).Select(m => (Kind: KindOf(m.Groups["k"].Value), At: NumberOf(m.Groups["n"].Value)))
        .Where(r => r.At > 0).Select(r => r.Kind + r.At).ToHashSet(StringComparer.Ordinal);

    private static string KindOf(string word) => word.ToLowerInvariant() switch
    {
        "周" or "week" or "weeks" or "wk" or "w" => "week",
        "章" or "chapter" or "chapters" or "chap" or "ch" => "chapter",
        "单元" or "unit" or "units" => "unit",
        "实验" or "lab" or "labs" or "practical" or "practicals" => "lab",
        "作业" or "assignment" or "assignments" or "homework" or "hw" => "work",
        "辅导" or "tutorial" or "tutorials" or "tut" => "tutorial",
        _ => "lecture",
    };

    private static int NumberOf(string text)
    {
        if (int.TryParse(text, out var digits)) return digits;
        const string ones = "一二三四五六七八九";
        var ten = text.IndexOf('十');
        if (ten < 0) return text.Length == 1 ? ones.IndexOf(text[0]) + 1 : 0;
        return (ten == 0 ? 1 : ones.IndexOf(text[0]) + 1) * 10 + (ten == text.Length - 1 ? 0 : ones.IndexOf(text[^1]) + 1);
    }

    /// <summary>About what a text costs a model to read: a Chinese character three quarters of a token, a digit a whole one, a Latin letter less than a third.</summary>
    public static double Cost(string text) => text.Sum(c => SearchTerms.IsCjk(c) ? 0.75 : char.IsDigit(c) ? 1 : 0.3);

    /// <summary>The pages cut to what a model can read at once: a short page stays whole, and what it does not need goes to the long ones. Null: too many pages for a line of each.</summary>
    public static (IReadOnlyList<string> Texts, bool Cut)? Fit(IReadOnlyList<string> pages, double budget)
    {
        const double label = 6, least = 16;
        var room = budget - label * pages.Count;
        if (pages.Count == 0 || room < Math.Min(least * pages.Count, pages.Sum(Cost))) return null;
        var texts = new string[pages.Count];
        var (left, cut) = (pages.Count, false);
        foreach (var (text, cost, at) in pages.Select((p, i) => (p, Cost(p), i)).OrderBy(p => p.Item2))
        {
            var share = room / left--;
            texts[at] = cost <= share ? text : Beginning(text, (int)(text.Length * share / cost));
            cut |= cost > share;
            room -= Math.Min(cost, share);
        }

        return (texts, cut);
    }

    private static string Beginning(string text, int length)
    {
        var head = SensitiveContentChecker.ClipSafely(text, Math.Max(12, length));
        var end = head.LastIndexOfAny(['\n', '。', '！', '？', '；', '.', ';']);
        return (end > head.Length / 2 ? head[..(end + 1)] : head).TrimEnd() + " …";
    }
}
