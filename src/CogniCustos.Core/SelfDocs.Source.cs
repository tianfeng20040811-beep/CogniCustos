using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 42, D (38's 1-9): /docs finds the source file a question is about. R11: a source file's name counts, split at its dots and
/// capitals with English plurals dropped ("ReminderLog" is reminder, log); a word of the question in the name is worth 3, in the
/// text 1. R12: a Chinese question is first turned into English words, by the program's module table (<see cref="ModulesFile"/>
/// beside the guide topics, in the package too) and design 23's glossary. The how-to answer's own search (<see cref="SearchNotes"/>,
/// read at 0.6 of the words) stays as it was.
/// </summary>
public sealed partial class SelfDocs
{
    /// <summary>R12: one Chinese module name and its English words a line, a tab between ("提醒	reminder").</summary>
    public const string ModulesFile = "modules.tsv";

    private IReadOnlyList<(string Zh, string[] En)>? _modules;

    /// <summary>R11, R12: README, then source (design 05, U9, as <see cref="SearchNotes"/> has it), each by its score; a file's name weighs 3.</summary>
    public IReadOnlyList<KnowledgeHit> SearchSource(string query, int topK = 5)
    {
        var q = SourceWords(query ?? string.Empty);
        if (q.Length == 0) return Array.Empty<KnowledgeHit>();
        return AllDocs()
            .Select(d => new KnowledgeHit(d.Source, KeywordKnowledgeBase.Snippet(d.Text, q), Weigh(d, q)))
            .Where(h => h.Score > 0)
            .OrderBy(h => h.Source.StartsWith("README", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenByDescending(h => h.Score)
            .Take(topK)
            .ToList();
    }

    /// <summary>R11: the words of a source file's name ("CogniCustosRuntime.ChangeMissing.cs" is cogni, custo, runtime, change, missing); none for README.</summary>
    public static IReadOnlyList<string> NameWords(string source)
    {
        if (source.StartsWith("README", StringComparison.OrdinalIgnoreCase) || !source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) return [];
        var name = Path.GetFileNameWithoutExtension(source.Replace('\\', '/').Split('/')[^1]);
        return NamePart.Matches(name).Select(m => Singular(m.Value)).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>R11: English plurals dropped, in lower case ("reminders" is reminder, "entries" entry; "class", "status" stay).</summary>
    public static string Singular(string word)
    {
        var w = word.ToLowerInvariant();
        if (w.Length > 4 && w.EndsWith("ies", StringComparison.Ordinal)) return w[..^3] + "y";
        if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal) && !w.EndsWith("us", StringComparison.Ordinal)
            && !w.EndsWith("is", StringComparison.Ordinal)) return w[..^1];
        return w;
    }

    /// <summary>
    /// The words to look for, without the words that only frame the question. A Chinese question that names a module or a glossary
    /// word, or has Latin letters of its own ("MCP"): those English words; its Chinese characters, each a word on its own, would
    /// match any file with Chinese in it. Anything else: its own words, as before.
    /// </summary>
    private string[] SourceWords(string query, bool chinese = true)
    {
        var all = KeywordKnowledgeBase.Tokenize(query);
        var own = all.Where(t => !FrameWords.Contains(Singular(t))).ToArray() is { Length: > 0 } topic ? topic : all;
        if (!query.Any(c => c >= 0x3400 && c <= 0x9FFF)) return Words(own);

        var english = new List<string>();
        var rest = query;
        foreach (var (zh, en) in Modules().OrderByDescending(m => m.Zh.Length))
        {
            if (!rest.Contains(zh, StringComparison.Ordinal)) continue;
            english.AddRange(en);
            rest = rest.Replace(zh, " ", StringComparison.Ordinal);   // 资料精读 is the reader, not also 资料
        }

        // topic rows only: a question row only orders passages (design 23), and its 在哪 (venue, room) is "where in the code" here
        foreach (var group in StudyGlossary.Match(rest, fromChinese: true, fromEnglish: false).Groups.Where(g => g.Topic && g.ToEnglish))
            english.AddRange(group.QueryWords());
        english.AddRange(own.Where(t => t.All(char.IsAscii)));
        return Words(english.Count > 0 || !chinese ? english : own);
    }

    /// <summary>R13: a source file for an answer in the conversation: where it is and the first line of its own comment (empty when it has none).</summary>
    public sealed record SourceFile(string Path, string About);

    /// <summary>R13: this copy carries source files.</summary>
    public bool HasSource => AllDocs().Any(d => d.Source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// R13: the program's own files (its tests left out) for a question asked in the conversation, with the words looked for. Chinese words
    /// that are in neither table are not looked for: a character of theirs stands in the text of nearly every file. No words: nothing to look for.
    /// </summary>
    public (IReadOnlyList<string> Words, IReadOnlyList<SourceFile> Files) SourceFiles(string question, int topK = 3)
    {
        var words = SourceWords(ProgramSaid.Replace(question ?? string.Empty, " "), chinese: false).Where(w => !FrameWords.Contains(w) && !AskWords.Contains(w)).ToArray();
        if (words.Length == 0) return (words, []);
        return (words, AllDocs().Where(d => d.Source.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) && !TestFile.IsMatch(d.Source))
            .Select(d => (Doc: d, Score: Weigh(d, words))).Where(d => d.Score > 0)
            .OrderByDescending(d => d.Score).ThenBy(d => d.Doc.Source.Length).ThenBy(d => d.Doc.Source, StringComparer.Ordinal)
            .Take(topK).Select(d => new SourceFile(d.Doc.Source, FirstComment(d.Doc.Text))).ToList());
    }

    /// <summary>
    /// R13: the question asks where something of this program is written: it asks where or which file, speaks of source or of implementing, and
    /// names a part of the program. A module word that is also an everyday or a course word (更新, cloud, image) counts only beside "this
    /// program" or "source"; a question about the student's own materials never does.
    /// </summary>
    public bool AsksWhereWritten(string message)
    {
        var said = (message ?? string.Empty).Trim();
        if (said.Length is 0 or > 160 || said.Contains('\n') || !AsksWhere.IsMatch(said) || !Written.IsMatch(said) || OwnMaterials.IsMatch(said) || OtherCode.IsMatch(said)) return false;
        var program = ProgramSaid.IsMatch(said);
        if (!program && OtherSoftware.IsMatch(said)) return false;
        if (program || SourceSaid.IsMatch(said)) return program || Modules().Any(m => Names(said, m.Zh, m.En));
        return Modules().Where(m => !Everyday.Contains(m.Zh)).Any(m => Names(said, m.Zh, m.En));

        static bool Names(string said, string zh, string[] en) => said.Contains(zh, StringComparison.Ordinal)
            || en.All(w => Regex.IsMatch(said, $@"\b{Regex.Escape(w)}s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            || en.Any(w => !EverydayWords.Contains(w) && Regex.IsMatch(said, $@"\b{Regex.Escape(w)}s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    /// <summary>The first sentence a file says about itself (a comment's first line often stops inside one): of its summary, else of its first comment; tags taken out, 160 characters at most.</summary>
    public static string FirstComment(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        var from = lines.FindIndex(l => l.StartsWith("///", StringComparison.Ordinal) && Words(l).Length > 0);
        if (from < 0) from = lines.FindIndex(l => l.StartsWith("//", StringComparison.Ordinal) && Words(l).Length > 0);
        if (from < 0) return string.Empty;
        var slashes = lines[from].StartsWith("///", StringComparison.Ordinal) ? "///" : "//";
        var said = new List<string>();
        foreach (var line in lines.Skip(from).TakeWhile(l => l.StartsWith(slashes, StringComparison.Ordinal)))
        {
            said.Add(Words(line));
            if (line.Contains("</summary>", StringComparison.Ordinal)) break;
        }

        var all = string.Join(" ", said.Where(s => s.Length > 0));
        if (SentenceEnd.Match(all) is { Success: true } end) all = all[..(end.Index + 1)];
        return all.Length <= 160 ? all : all[..160].TrimEnd() + "…";

        static string Words(string line) => CommentTag.Replace(CommentRef.Replace(line.TrimStart('/').Trim(), "$1"), string.Empty).Trim();
    }

    private static readonly Regex SentenceEnd = new(@"[.。](?=\s|$)", RegexOptions.CultureInvariant);

    private static readonly Regex AsksWhere = new(@"在?哪(?:里|儿|个|些|一?个?文件|一?段)?|什么文件|\b(?:where|which|what)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Written = new(@"实现|源码|源代码|代码|源文件|哪(?:个|些|一个)文件|什么文件|\b(?:implemented|implements?|implementation|source|code|coded)\b|\b(?:which|what) files?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SourceSaid = new(@"源码|源代码|源文件|\bsource\s+(?:files?|code)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ProgramSaid = new(@"(?:这|本|该)个?(?:程序|软件|应用|助手)|程序(?:里|自己)|\bCogni\s*Custos\b|\b(?:this|your|the)\s+(?:app|program|application|assistant)(?:'s)?\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OwnMaterials = new(@"讲义|课件|课本|教材|作业|论文|幻灯片|笔记|我的(?:资料|文件|代码)|\b(?:lectures?|slides?|handouts?|textbooks?|assignments?|papers?|(?:my|our)\s+(?:files?|notes?|materials?|code|project))\b|\.(?:pdf|pptx?|docx?)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    /// <summary>A course's code, where data is kept, a folder: none of them is where something is written (review 12-23).</summary>
    private static readonly Regex OtherCode = new(@"(?:课程?|科目|班级)的?代码|哪门课|代码是|数据|文件夹|目录|(?:存|保存|放)(?:在|到)哪|\b(?:course|class|subject|unit)\s+codes?\b|\bcoursework\b|\bfolders?\b|\bstored\b|\bsaved\b|\bmy\s+data\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OtherSoftware = new(@"\b(?:python|java|javascript|typescript|linux|unix|windows|android|ios|kernel|sql|posix)\b|\bC\+\+|内核|标准库",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TestFile = new(@"Selftest|SelfCheck|\.Tests\b|(?:^|/)tests?/|Checks\.cs$|(?:^|/)artifacts/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CommentRef = new("<(?:see|paramref|typeparamref)\\s+(?:cref|name|langword|href)=\"(?:[A-Z]:)?([^\"]*)\"\\s*/>", RegexOptions.CultureInvariant);
    private static readonly Regex CommentTag = new(@"</?[a-zA-Z][^>]*>", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Everyday = new(StringComparer.Ordinal) { "更新", "资料", "云端" };
    private static readonly HashSet<string> EverydayWords = new(StringComparer.Ordinal)
        { "schedule", "knowledge", "material", "image", "vision", "update", "cloud", "study", "plan", "speech", "voice", "approval" };
    private static readonly HashSet<string> AskWords = new(StringComparer.Ordinal)
        { "feature", "function", "part", "class", "method", "module", "coded", "tell", "me", "can", "you", "show", "please", "i", "here", "folder", "there", "app", "program" };

    private static string[] Words(IEnumerable<string> words) => words.Select(Singular).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>R11: per word of the question, 3 when it is in the file's name and 1 when it is in the text; over the number of words, as before.</summary>
    private static double Weigh(Doc doc, string[] q)
    {
        var name = NameWords(doc.Source).ToHashSet(StringComparer.Ordinal);
        var text = doc.Tokens.Select(Singular).ToHashSet(StringComparer.Ordinal);
        return (double)q.Sum(t => (name.Contains(t) ? 3 : 0) + (text.Contains(t) ? 1 : 0)) / q.Length;
    }

    /// <summary>R12: the module table, read once; none when the guide folder or the file is not there.</summary>
    private IReadOnlyList<(string Zh, string[] En)> Modules()
    {
        if (_modules is { } known) return known;
        var rows = new List<(string Zh, string[] En)>();
        var path = Layout.GuideRoot is { } guide ? Path.Combine(guide, ModulesFile) : null;
        if (path is not null && File.Exists(path))
        {
            foreach (var line in File.ReadAllLines(path))
            {
                var cells = line.Split('\t');
                if (cells.Length < 2 || cells[0].Trim() is not { Length: > 0 } zh || zh.StartsWith('#')) continue;
                var en = cells[1].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(w => w.ToLowerInvariant()).ToArray();
                if (en.Length > 0) rows.Add((zh, en));
            }
        }

        return _modules = rows;
    }

    /// <summary>
    /// Words that only frame the question ("where is the … implemented"), not what it is about: in the text of nearly every file, they
    /// outweighed the one word that named the thing. When nothing else is left, all the words count, as before.
    /// </summary>
    private static readonly HashSet<string> FrameWords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "is", "are", "was", "be", "where", "what", "which", "how", "who", "why", "when", "do", "doe", "did", "in", "on",
        "of", "to", "for", "and", "or", "it", "this", "that", "with", "by", "at", "from",
        "implemented", "implement", "implementation", "file", "source", "code", "located", "defined", "written", "find",
    };

    /// <summary>A capital run before a capitalised word ("ICS" in "ICSWriter"), a word, a capital run, or digits.</summary>
    private static readonly Regex NamePart = new(@"[A-Z]+(?=[A-Z][a-z])|[A-Z]?[a-z]+|[A-Z]+|\d+", RegexOptions.CultureInvariant);
}
