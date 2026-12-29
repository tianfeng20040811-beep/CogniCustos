using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Where the program's own documentation lives (design 05, U2). A published copy has a
/// <c>source</c> folder beside the program and uses only what is beside it; a development build
/// walks up to the folder holding <c>CogniCustos.slnx</c>. Nothing found means "not carried".
/// </summary>
public sealed record SelfDocsLayout(string Base, string? GuideRoot, IReadOnlyList<string> SourceRoots, string? Readme)
{
    /// <summary>The folders fs.read may read: the guide and the source (the README is one file, allowed on its own).</summary>
    public IReadOnlyList<string> ReadRoots =>
        (GuideRoot is null ? [] : new[] { GuideRoot }).Concat(SourceRoots).ToList();

    public static SelfDocsLayout Resolve(string? start = null)
    {
        var program = Path.GetFullPath(start ?? AppContext.BaseDirectory);
        var guideHere = Path.Combine(program, "guide");
        var sourceHere = Path.Combine(program, "source");
        if (Directory.Exists(sourceHere))
        {
            var readme = Path.Combine(program, "README.md");
            return new SelfDocsLayout(program, Directory.Exists(guideHere) ? guideHere : null, [sourceHere],
                File.Exists(readme) ? readme : null);
        }

        var dir = new DirectoryInfo(program);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            if (!File.Exists(Path.Combine(dir.FullName, "CogniCustos.slnx"))) continue;
            var layout = ForRoot(dir.FullName);
            return Directory.Exists(guideHere) ? layout with { GuideRoot = guideHere } : layout;
        }

        return new SelfDocsLayout(program, Directory.Exists(guideHere) ? guideHere : null, [], null);
    }

    /// <summary>A development root: docs/user-guide, the whole tree as source, README.md.</summary>
    public static SelfDocsLayout ForRoot(string root)
    {
        root = Path.GetFullPath(root);
        var guide = Path.Combine(root, "docs", "user-guide");
        if (!Directory.Exists(guide) && Directory.Exists(Path.Combine(root, "guide"))) guide = Path.Combine(root, "guide");
        var readme = Path.Combine(root, "README.md");
        return new SelfDocsLayout(root, Directory.Exists(guide) ? guide : null, [root], File.Exists(readme) ? readme : null);
    }
}

/// <summary>One topic of the user guide: four header lines (title, asks, order, about) and a short body.</summary>
public sealed record GuideTopic(string Id, string Language, string Title, IReadOnlyList<string> Asks, string Body, int Order)
{
    /// <summary>Design 56, R1: in one line, what a student comes to this topic for. Empty when the file has no such line.</summary>
    public string About { get; init; } = string.Empty;

    /// <summary>12-29: the way there, click by click ("Calendar (left) → click the day → New entry"); the Help panel shows it above the steps.</summary>
    public string Where { get; init; } = string.Empty;

    /// <summary>
    /// 12-25: other wordings of a question that is answered here. A sentence that is one of them opens the topic (<see cref="SelfDocs.AskedFor"/>); they are not among the words the
    /// topics are ranked by, so a page does not come nearer to a sentence it has nothing to do with for having many of them.
    /// </summary>
    public IReadOnlyList<string> Also { get; init; } = [];
}

/// <summary>Design 56, R2: a topic and how near it is to a sentence by words (BM25; from 6 up the words say something, see R6).</summary>
public sealed record NearTopic(GuideTopic Topic, double Score);

/// <summary>A guide topic found for a question; TitleHits counts the terms that fell in its title or asks.</summary>
public sealed record GuideHit(string Id, string Language, string Title, string Body, double Score, int TitleHits);

/// <summary>
/// The application's own documentation and source, made searchable so the assistant
/// can answer "how do I use this?" from facts instead of inventing them
/// (proposal objective 7 / UC14; design 05, U1–U9).
/// </summary>
public sealed partial class SelfDocs : ISelfDocs
{
    /// <summary>A guide topic counts as found from this score up (design 05, U5).</summary>
    public const double GuideThreshold = 0.5;

    private sealed record Doc(string Source, string Text, string[] Tokens);

    private readonly List<Doc> _docs = new();
    private IReadOnlyList<Lazy<IReadOnlyList<Doc>>> _source = [];
    private readonly List<GuideTopic> _topics = new();
    // the same pages in Malay, line for line: for reading only, a question is looked for in the English ones
    private Dictionary<string, GuideTopic> _malay = new(StringComparer.Ordinal);
    private Dictionary<string, GuideRanker> _rankers = new(StringComparer.Ordinal);
    private Dictionary<string, GuideTopic> _asked = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    /// <summary>The program's own files were read; before that, or when reading them failed, nothing can be said about what they hold.</summary>
    public bool Indexed { get; private set; }

    public SelfDocs(string root) : this(SelfDocsLayout.ForRoot(root)) { }

    public SelfDocs(SelfDocsLayout layout)
    {
        Layout = layout;
        Root = layout.Base;
    }

    public SelfDocsLayout Layout { get; }

    public string Root { get; }

    /// <summary>Kept for callers that only want a folder: the base of <see cref="SelfDocsLayout.Resolve"/>.</summary>
    public static string ResolveAppRoot(string? start = null) => SelfDocsLayout.Resolve(start).Base;

    public Task<int> IndexAsync(CancellationToken ct = default)
    {
        var fresh = new List<Doc>();
        var topics = new List<GuideTopic>();

        if (Layout.GuideRoot is { } guide)
        {
            foreach (var language in new[] { "zh", "en" })
            {
                var folder = Path.Combine(guide, language);
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.md").OrderBy(f => f, StringComparer.Ordinal))
                {
                    try { topics.Add(ReadTopic(file, language)); }
                    catch (IOException) { /* a topic that cannot be read is left out */ }
                }
            }
        }

        var malay = new Dictionary<string, GuideTopic>(StringComparer.Ordinal);
        if (Layout.GuideRoot is { } pages && Path.Combine(pages, "ms") is var inMalay && Directory.Exists(inMalay))
            foreach (var file in Directory.EnumerateFiles(inMalay, "*.md"))
            {
                try { if (ReadTopic(file, "ms") is var page) malay[page.Id] = page; }
                catch (IOException) { /* the English page is shown in its place */ }
            }

        // README, split by heading so a hit points at a section.
        if (Layout.Readme is { } readme && File.Exists(readme))
        {
            var lines = File.ReadAllLines(readme);
            var section = "README";
            var buffer = new List<string>();
            foreach (var line in lines)
            {
                if (line.StartsWith("## "))
                {
                    AddDoc(fresh, $"{Path.GetFileName(readme)} › {section}", string.Join("\n", buffer));
                    section = line[3..].Trim();
                    buffer.Clear();
                }
                else if (line.StartsWith("# "))
                {
                    section = line[2..].Trim();
                }
                else buffer.Add(line);
            }
            AddDoc(fresh, $"{Path.GetFileName(readme)} › {section}", string.Join("\n", buffer));
        }

        // Source files: path + the leading summary, enough to answer "where is X implemented".
        // Some six hundred files, seconds on a computer that has just been started and looks at each of them for viruses: read behind the start, or when somebody asks for it
        var source = Layout.SourceRoots.Where(Directory.Exists).Select(r => Sources.GetOrAdd(r, root => new Lazy<IReadOnlyList<Doc>>(() => SourceDocs(root)))).ToList();
        if (source.Any(s => !s.IsValueCreated)) _ = ReadBehindAsync(source);

        lock (_sync)
        {
            _docs.Clear();
            _docs.AddRange(fresh);
            _source = source;
            Indexed = true;
            _topics.Clear();
            _topics.AddRange(topics);
            _malay = malay;
            _rankers = topics.GroupBy(t => t.Language).ToDictionary(g => g.Key, g => new GuideRanker(g), StringComparer.Ordinal);
            // a question two pages have is left to the words and the model
            _asked = topics.SelectMany(t => t.Asks.Concat(t.Also).Select(a => (Core: GuideAsk.Core(a), Topic: t))).Where(a => a.Core.Length > 2).GroupBy(a => a.Core)
                .Where(g => g.Select(a => a.Topic.Id).Distinct().Count() == 1).ToDictionary(g => g.Key, g => g.First().Topic, StringComparer.Ordinal);
        }
        return Task.FromResult(fresh.Count + topics.Count);
    }

    private static GuideTopic ReadTopic(string file, string language)
    {
        var id = Path.GetFileNameWithoutExtension(file);
        var lines = File.ReadAllText(file).Replace("\r\n", "\n").Split('\n').ToList();
        string title = id, asks = string.Empty, about = string.Empty, also = string.Empty, where = string.Empty;
        var order = 999;
        if (lines.Count > 0 && lines[0].Trim() == "---")
        {
            var end = lines.FindIndex(1, l => l.Trim() == "---");
            if (end > 0)
            {
                foreach (var line in lines.Skip(1).Take(end - 1))
                {
                    var colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    var key = line[..colon].Trim();
                    var value = line[(colon + 1)..].Trim();
                    if (key == "title") title = value;
                    else if (key == "asks") asks = value;
                    else if (key == "order" && int.TryParse(value, out var n)) order = n;
                    else if (key == "about") about = value;
                    else if (key == "also") also = value;
                    else if (key == "where") where = value;
                }
                lines = lines.Skip(end + 1).ToList();
            }
        }
        else if (lines.Count > 0)
        {
            title = lines[0].TrimStart('#', ' ').Trim();
            lines = lines.Skip(1).ToList();
        }

        static string[] Each(string questions) => questions.Split(['；', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new GuideTopic(id, language, title, Each(asks), string.Join("\n", lines).Trim(), order) { About = about, Also = Each(also), Where = where };
    }

    /// <summary>README and the source; it waits for the source when nobody has read it yet.</summary>
    private List<Doc> AllDocs()
    {
        List<Doc> docs;
        IReadOnlyList<Lazy<IReadOnlyList<Doc>>> source;
        lock (_sync) (docs, source) = ([.. _docs], _source);
        foreach (var part in source) docs.AddRange(part.Value);
        return docs;
    }

    /// <summary>The source is read a while after the start, when the window stands and the models have been looked for.</summary>
    private static async Task ReadBehindAsync(IReadOnlyList<Lazy<IReadOnlyList<Doc>>> source)
    {
        await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        foreach (var part in source) _ = part.Value;
    }

    /// <summary>
    /// The source as this process first saw it. A running program looks once; the self-tests make a program for every small conversation, some thousands of them, and reading all of the source for each
    /// one, with the folders of old builds, took most of their time (12-27).
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<IReadOnlyList<Doc>>> Sources = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Path and first lines of every source file, a folder before the ones below it; what a build left behind is not looked into.</summary>
    private static IReadOnlyList<Doc> SourceDocs(string root)
    {
        var docs = new List<Doc>();
        var folders = new Queue<string>([root]);
        while (folders.TryDequeue(out var folder))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "*.cs"))
                    AddDoc(docs, Path.GetRelativePath(root, file).Replace('\\', '/'), string.Join("\n", File.ReadLines(file).Take(40)));
                foreach (var below in Directory.EnumerateDirectories(folder))
                    if (Path.GetFileName(below) is not ("bin" or "obj")) folders.Enqueue(below);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* what cannot be read is left out */ }
        }

        return docs;
    }

    private static void AddDoc(List<Doc> target, string source, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        target.Add(new Doc(source, text, KeywordKnowledgeBase.Tokenize(text)));
    }

    /// <summary>The topics of one language, in their order. "ms": the Malay pages, and the English one where there is none.</summary>
    public IReadOnlyList<GuideTopic> Topics(string language)
    {
        lock (_sync) return _topics.Where(t => t.Language == (language == "ms" ? "en" : language)).Select(t => language == "ms" && _malay.GetValueOrDefault(t.Id) is { } own ? own : t).OrderBy(t => t.Order).ThenBy(t => t.Id).ToList();
    }

    public GuideTopic? Topic(string id, string language)
    {
        lock (_sync) return language == "ms" && _malay.GetValueOrDefault(id) is { } own ? own : _topics.FirstOrDefault(t => t.Id == id && t.Language == (language == "ms" ? "en" : language));
    }

    /// <summary>The Malay page of this topic; null when there is none.</summary>
    public GuideTopic? MalayPage(string id)
    {
        lock (_sync) return _malay.GetValueOrDefault(id);
    }

    /// <summary>
    /// A text made of the English pages, with the Malay pages' own words in their place: titles, whole pages, and single sentences (the two have the same lines, one for one, so the
    /// line a sentence stands in is shown). The question is matched with the English pages; what is read is Malay (12-29).
    /// </summary>
    public string InMalay(string text)
    {
        List<(GuideTopic En, GuideTopic Ms)> pairs;
        lock (_sync) pairs = _topics.Where(t => t.Language == "en" && _malay.ContainsKey(t.Id)).Select(t => (t, _malay[t.Id])).ToList();
        foreach (var (en, ms) in pairs)
        {
            // every page that is quoted is named as well
            if (!text.Contains($"\"{en.Title}\"", StringComparison.Ordinal)) continue;
            text = text.Replace(en.Body, ms.Body, StringComparison.Ordinal);
            var (from, to) = (LinesOf(en.Body), LinesOf(ms.Body));
            for (var i = 0; from.Count == to.Count && i < from.Count; i++)
                foreach (var said in GuideLine.Sentences(from[i]).Prepend(from[i]).Where(s => s.Length >= 12))
                    text = text.Replace(said, to[i], StringComparison.Ordinal);
            text = text.Replace($"\"{en.Title}\" (dalam bahasa Inggeris)", $"\"{ms.Title}\"", StringComparison.Ordinal).Replace($"\"{en.Title}\"", $"\"{ms.Title}\"", StringComparison.Ordinal);
        }

        return text;
    }

    private static List<string> LinesOf(string body) =>
        body.Replace("\r", string.Empty).Split('\n').Select(l => Regex.Replace(l.Trim(), @"^(?:\d+\.|[-*])\s+", string.Empty)).Where(l => l.Length > 0).ToList();

    public int TopicCount(string language)
    {
        lock (_sync) return _topics.Count(t => t.Language == language);
    }

    private static readonly string[] AskWordsZh =
    [
        "怎么样", "怎么", "怎样", "如何", "什么", "能不能", "可不可以", "可以", "请问", "一下", "这个", "那个", "我想", "我要", "帮我",
        "在哪里", "在哪", "哪里", "哪儿", "是不是", "没有",
        "的", "了", "吗", "呢", "啊", "是", "我", "你", "有", "和", "把", "里", "用",
    ];

    private static readonly HashSet<string> AskWordsEn = new(StringComparer.OrdinalIgnoreCase)
    {
        "how", "do", "does", "i", "to", "the", "a", "an", "can", "could", "where", "what", "is", "are", "it", "in", "on", "of",
        "my", "me", "you", "this", "that", "for", "there",
    };

    private static readonly Regex AskWordZh = new(string.Join("|", AskWordsZh.Select(Regex.Escape)), RegexOptions.CultureInvariant);

    private static bool IsHan(char c) => c >= 0x4E00 && c <= 0x9FFF;

    /// <summary>
    /// The search terms of a question (U5): asking words removed and broken at; Chinese runs cut into
    /// neighbouring pairs, English words of two letters or more.
    /// </summary>
    public static IReadOnlyList<string> QueryTerms(string query)
    {
        var terms = new List<string>();
        var text = AskWordZh.Replace((query ?? string.Empty).ToLowerInvariant(), " ");
        foreach (Match word in Regex.Matches(text, @"[a-z0-9][a-z0-9\-]+"))
            if (!AskWordsEn.Contains(word.Value)) terms.Add(word.Value);

        var run = new System.Text.StringBuilder();
        void Flush()
        {
            if (run.Length == 1) terms.Add(run.ToString());
            for (var i = 0; i + 1 < run.Length; i++) terms.Add(run.ToString(i, 2));
            run.Clear();
        }
        foreach (var c in text)
        {
            if (IsHan(c)) run.Append(c);
            else Flush();
        }
        Flush();
        return terms.Where(t => t.Length > 1).Distinct().ToList();
    }

    /// <summary>
    /// Guide topics for a question (U5): a term in the title or asks scores 3, only in the body 1;
    /// the sum over terms × 3. A question with Chinese characters keeps the Chinese topic, otherwise the English.
    /// </summary>
    public IReadOnlyList<GuideHit> SearchGuide(string query, int topK = 2)
    {
        var terms = QueryTerms(query);
        if (terms.Count == 0) return [];
        var language = (query ?? string.Empty).Any(IsHan) ? "zh" : "en";
        List<GuideTopic> topics;
        lock (_sync) topics = _topics.ToList();

        var scored = new Dictionary<string, GuideHit>(StringComparer.Ordinal);
        foreach (var topic in topics)
        {
            var head = (topic.Title + " " + string.Join(" ", topic.Asks)).ToLowerInvariant();
            var body = topic.Body.ToLowerInvariant();
            int points = 0, inTitle = 0;
            foreach (var term in terms)
            {
                if (head.Contains(term, StringComparison.Ordinal)) { points += 3; inTitle++; }
                else if (body.Contains(term, StringComparison.Ordinal)) points += 1;
            }

            var score = (double)points / (terms.Count * 3);
            if (score < GuideThreshold) continue;
            var hit = new GuideHit(topic.Id, topic.Language, topic.Title, topic.Body, score, inTitle);
            if (!scored.TryGetValue(topic.Id, out var before) || hit.Score > before.Score
                || (hit.Score == before.Score && topic.Language == language))
                scored[topic.Id] = hit;
        }

        // one copy per topic, in the question's language when that copy exists
        return scored.Values
            .Select(h => h.Language == language ? h : Prefer(h, language))
            .OrderByDescending(h => h.Score).ThenByDescending(h => h.TitleHits)
            .Take(topK)
            .ToList();
    }

    /// <summary>
    /// Design 56, R2: the topics nearest to a sentence in its own language, the nearest first; none when no word is shared. This only
    /// orders them: that the first is the right one is for <see cref="GuidePick"/> to say.
    /// </summary>
    public IReadOnlyList<NearTopic> NearestTopics(string sentence, int topK)
    {
        GuideRanker? ranker;
        lock (_sync) ranker = _rankers.GetValueOrDefault((sentence ?? string.Empty).Any(IsHan) ? "zh" : "en");
        return ranker?.Rank(sentence ?? string.Empty, topK) ?? [];
    }

    /// <summary>The page that has this very question among its own (<see cref="GuideAsk"/>); null for any other sentence.</summary>
    public GuideTopic? AskedFor(string? sentence)
    {
        if (sentence is null || sentence.Length > 90 || GuideAsk.Core(sentence) is not { Length: > 2 } core) return null;
        lock (_sync) return _asked.GetValueOrDefault(core);
    }

    private GuideHit Prefer(GuideHit hit, string language) =>
        Topic(hit.Id, language) is { } other ? hit with { Language = language, Title = other.Title, Body = other.Body } : hit;

    /// <summary>README and source with the earlier keyword score; the guide is searched with <see cref="SearchGuide"/>.</summary>
    public IReadOnlyList<KnowledgeHit> SearchNotes(string query, int topK = 5)
    {
        var q = KeywordKnowledgeBase.Tokenize(query);
        if (q.Length == 0) return Array.Empty<KnowledgeHit>();
        return AllDocs()
            .Select(d => new KnowledgeHit(d.Source,
                KeywordKnowledgeBase.Snippet(d.Text, q),
                (double)q.Count(t => d.Tokens.Contains(t, StringComparer.OrdinalIgnoreCase)) / q.Length))
            .Where(h => h.Score > 0)
            .OrderBy(h => h.Source.StartsWith("README", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenByDescending(h => h.Score)
            .Take(topK)
            .ToList();
    }

    /// <summary>The guide first, then README, then source (U9).</summary>
    public IReadOnlyList<KnowledgeHit> Search(string query, int topK = 5)
    {
        var guide = SearchGuide(query, 2)
            .Select(h => new KnowledgeHit(PromptLanguage.L($"使用说明《{h.Title}》", $"Guide: {h.Title}", $"Panduan: {h.Title}"), Clip(h.Body, 600), h.Score));
        return guide.Concat(SearchSource(query, topK)).Take(topK).ToList();   // design 42, R11 and R12: SelfDocs.Source.cs
    }

    private static string Clip(string text, int length) => text.Length <= length ? text : text[..length] + "…";

    public int Count => AllDocs().Count + Topics("zh").Count + Topics("en").Count;
}
