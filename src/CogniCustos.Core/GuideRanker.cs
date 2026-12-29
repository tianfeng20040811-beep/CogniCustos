using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 56, R2: puts the guide topics in order of how near they are to a sentence, by words alone (BM25). A word few topics use
/// counts more than one every topic uses ("WebView2" over "电脑"); the title, the asks and the one-line summary count three times the body.
/// It only orders: how near is near enough is for the model on this computer to say (<see cref="GuidePick"/>).
/// </summary>
internal sealed class GuideRanker
{
    private const double K = 1.2, B = 0.75;
    private const int HeadWeight = 3;

    private sealed record Row(GuideTopic Topic, Dictionary<string, int> Counts, int BodyTerms);

    private readonly List<Row> _rows = [];
    private readonly Dictionary<string, int> _topicsWith = new(StringComparer.Ordinal);
    private readonly double _average;

    public GuideRanker(IEnumerable<GuideTopic> topics)
    {
        foreach (var topic in topics)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var body = Terms(topic.Body);
            foreach (var term in body) counts[term] = counts.GetValueOrDefault(term) + 1;
            foreach (var term in Terms(string.Join(" ", [topic.Title, .. topic.Asks, topic.About])))
                counts[term] = counts.GetValueOrDefault(term) + HeadWeight;
            foreach (var term in counts.Keys) _topicsWith[term] = _topicsWith.GetValueOrDefault(term) + 1;
            _rows.Add(new Row(topic, counts, body.Count));
        }

        _average = _rows.Count == 0 ? 1 : Math.Max(1, _rows.Average(r => r.BodyTerms));
    }

    /// <summary>Topics that share at least one word with the sentence, the nearest first; topics of equal score keep the guide's order.</summary>
    public IReadOnlyList<NearTopic> Rank(string sentence, int topK)
    {
        var terms = Terms(sentence).Distinct().ToList();
        return _rows
            .Select(r => new NearTopic(r.Topic, terms.Sum(t => Score(r, t))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Topic.Order)
            .Take(topK).ToList();
    }

    private double Score(Row row, string term)
    {
        if (!row.Counts.TryGetValue(term, out var n)) return 0;
        var with = _topicsWith[term];
        var rarity = Math.Log(1 + (_rows.Count - with + 0.5) / (with + 0.5));
        return rarity * n * (K + 1) / (n + K * (1 - B + B * row.BodyTerms / _average));
    }

    /// <summary>Characters that carry no topic; a pair of two of them is left out ("怎么", "这个"), a pair with one is kept ("登不").</summary>
    private const string LightZh = "的了吗呢啊是我你他它她们有和把里用在就都也还要会能不没这那个么什怎样如何哪上下中到去来着很太想请问帮给对跟让被从";

    private static readonly HashSet<string> LightEn = new(StringComparer.Ordinal)
    {
        "how", "do", "does", "i", "to", "the", "a", "an", "can", "could", "where", "what", "is", "are", "it", "in", "on", "of",
        "my", "me", "you", "this", "that", "for", "there", "have", "has", "had", "was", "were", "be", "been", "am", "will", "would",
        "should", "if", "just", "get", "got", "out", "up", "at", "from", "with", "and", "or", "so", "but", "not", "no", "its", "your",
        "we", "they", "them", "he", "she", "which", "who", "when", "why", "any", "some", "all", "one", "two", "then", "than", "about",
        "into", "over", "by", "as", "did", "don't", "doesn't", "won't",
    };

    /// <summary>English words without their endings, Chinese in neighbouring pairs; the words that name no topic left out.</summary>
    internal static List<string> Terms(string text)
    {
        // C25 (12-24): "换了新笔记本，之前的东西怎么弄过去" was answered with the old versions of the notes: that 笔记本 is a computer
        var lower = Laptop.Replace((text ?? string.Empty).ToLowerInvariant(), m => m.Value[0] < 128 ? "computer" : "电脑");
        var terms = Regex.Matches(lower, @"[a-z0-9][a-z0-9\-']*").Select(m => m.Value)
            .Where(w => w.Length > 1 && !LightEn.Contains(w)).Select(Stem).ToList();
        foreach (Match run in Regex.Matches(lower, @"[一-鿿]+"))
            for (var i = 0; i + 1 < run.Length; i++)
                if (!(LightZh.Contains(run.Value[i]) && LightZh.Contains(run.Value[i + 1]))) terms.Add(run.Value.Substring(i, 2));
        return terms;
    }

    private static readonly Regex Laptop = new(@"笔记本电脑|(?<=新|旧|台|换了?|换个|换成|换到|买了?|买个)笔记本(?!子|里|上写)|手提电脑|\blaptops?\b|\bnotebook\s+computers?\b", RegexOptions.CultureInvariant);

    private static string Stem(string word)
    {
        foreach (var end in new[] { "ing", "ies", "es", "ed", "s" })
            if (word.Length - end.Length >= 3 && word.EndsWith(end, StringComparison.Ordinal)) return word[..^end.Length] + (end == "ies" ? "y" : "");
        return word;
    }
}
