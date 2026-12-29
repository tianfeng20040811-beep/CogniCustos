using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, the 1.5B on 「那短作业优先呢」 after 「先来先服务有什么缺点」: it gave shortest job first the drawback of first come first served, 护航效应 by name. The page says of whom that is.
/// An answer that repeats, of one thing, what the page says of another and calls by a name is not what the material says; the page's own words on the thing asked about go in its place.
/// </summary>
public static class OtherThing
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // 「这叫护航效应」, "this is called the convoy effect", "Belady's anomaly"
    private static readonly Regex Named = new(@"(?:叫做?|称为|称作)[「“""]?(?<n>[\u4e00-\u9fff]{2,8})|(?<n>[\u4e00-\u9fff]{2,5}(?:效应|异常|现象))|\b(?:called|known\s+as)\s+(?:the\s+|an?\s+)?[“""]?(?<n>[a-z][a-z'’\- ]{3,28}?)(?=[”"".,;:(]|\s+(?:and|in|when|if|because)\b|$)|\b(?<n>[a-z]+(?:['’]s)?\s+(?:effect|anomaly|phenomenon))\b", Loose);

    // said of the whole sentence, and only of the clause with the name ("长进程可能一直等不到，这叫饥饿" has a 不 that is not about it)
    private static readonly Regex Cures = new(@"避免|防止|减少|消除|缓解|解决|而非|相比|\b(?:avoid\w*|without|unlike|prevent\w*|reduc\w*|instead|compared|than|solve[sd]?|whereas|while)\b", Loose);
    private static readonly Regex NotSo = new(@"不|没|无|\b(?:not?|never|cannot)\b|n['’]t\b", Loose);
    private static readonly Regex PointsBack = new(@"^\s*(?:它们?|其|这|该|此|但|(?:its?|this|these|they|but|however)\b)", Loose);

    // what a page counts, not what it is about: 「平均等待时间是 17 毫秒。缺点：…，这叫护航效应」 on a page called 先来先服务 speaks of 先来先服务 (12-25: a right answer was put "right" with that)
    private static readonly Regex Measure = new(@"(?:时间|时刻|周期|利用率|吞吐率|吞吐量|开销|复杂度)$|(?:time|rate|ratio|throughput|turnaround|utili[sz]ation|overhead|complexity)$", Loose);
    private static readonly Regex Drawback = new(@"缺点|不足|坏处|劣势|\b(?:drawback|disadvantage|downside|weakness)\w*", Loose);

    /// <summary>The page's words on <paramref name="subject"/> when <paramref name="answer"/> gives it what the page says of another thing; null when it does not, or when the pages say nothing of the subject.</summary>
    public static (string Quote, KnowledgeHit Hit, string Name, string Of)? Find(string subject, string question, string answer, IReadOnlyList<KnowledgeHit> pages)
    {
        if (subject.Trim().Length < 2 || answer.Trim().Length < 6) return null;
        var names = StudyGlossary.SayingsOf(subject.Trim()).Where(n => n.Length > 1).ToList();
        bool Own(string s) => names.Any(n => StudyTurn.Holds(s, n));
        var read = pages.Select(h => (Hit: h, Lines: OriginalWords.Sentences(h.Text ?? h.Snippet).Select(s => s.Trim()).Where(s => s.Length > 1).ToList())).ToList();
        // the page that has the thing in its heading before one that only lists it
        if (read.Select(p => (p.Hit, p.Lines, At: p.Lines.FindIndex(Own))).Where(p => p.At >= 0).OrderBy(p => p.At == 0 && p.Lines[0].Length < 40 ? 0 : 1).FirstOrDefault() is not { Lines: not null } own) return null;
        var said = Regex.Split(answer.Replace("**", string.Empty), @"(?<=[。！？!?\n；;])|(?<=\.)\s").Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        // every named effect of the pages, whose it is and the words it is told in
        var effects = new List<(string Name, string Of, string Told, bool Own)>();
        foreach (var (_, lines) in read)
            for (var i = 0; i < lines.Count; i++)
                foreach (Match m in Named.Matches(lines[i]))
                {
                    var name = m.Groups["n"].Value.Trim();
                    if (name.Length < 2 || Own(name) || StudyTurn.Holds(question, name)) continue;
                    // the thing named in this sentence, or in the ones it points back to ("它的缺点是…，这叫护航效应")
                    var from = i;
                    while (from > 0 && i - from < 2 && PointsBack.IsMatch(lines[from])) from--;
                    var whole = string.Join(' ', lines.Skip(from).Take(i - from + 1));
                    var of = TopicIn(whole, name);
                    // it names nobody: when the page has named the thing asked about by then, that may be the one; else the thing named just before, else the heading
                    var mine = Own(whole) || of is null && lines.Take(from).Any(Own);
                    for (var b = from - 1; of is null && b >= 0 && b >= from - 2; b--) of = TopicIn(lines[b], name);
                    of ??= TopicIn(lines[0], name);
                    effects.Add((name, of ?? string.Empty, from < i && TopicIn(lines[from], name) is not null ? string.Join(' ', lines.Skip(from + 1).Take(i - from)) : whole, mine));
                }

        var words = Terms(answer);
        foreach (var e in effects)
        {
            // told of the thing asked about as well, or of nobody: nothing to hold against the answer. And only what the answer repeats nearly word for word: a model may know more than the page
            if (e.Own || e.Of.Length == 0 || effects.Any(o => o.Own && o.Name.Equals(e.Name, StringComparison.OrdinalIgnoreCase))) continue;
            if (Terms(e.Told) is not { Count: > 3 } told || told.Count(words.Contains) < 0.6 * told.Count) continue;
            var whose = StudyGlossary.SayingsOf(e.Of);
            if (said.Any(s => StudyTurn.Holds(s, e.Name) && !Cures.IsMatch(s) && Regex.Split(s, "[，,]").Any(c => StudyTurn.Holds(c, e.Name) && !NotSo.IsMatch(c))) && !said.Any(s => whose.Any(w => StudyTurn.Holds(s, w))))
                return (Quote(own.Lines, own.At, Drawback.IsMatch(question), Own), own.Hit, e.Name, e.Of);
        }

        return null;
    }

    private static HashSet<string> Terms(string text) => SearchTerms.ForIndex(text).Where(t => t.Length > 1).ToHashSet(StringComparer.Ordinal);

    private static string Quote(IReadOnlyList<string> lines, int at, bool drawback, Func<string, bool> own)
    {
        // a heading is no sentence about the thing: the next line that names it, or the one under it
        var titled = at == 0 && lines[0].Length < 40 && !Regex.IsMatch(lines[0], "[。.!！?？；;:：]");
        if (titled && lines.Count > 1) at = lines.Skip(1).Take(3).ToList().FindIndex(l => own(l)) is >= 0 and var next ? next + 1 : 1;
        var more = drawback && titled ? lines.Skip(at + 1).FirstOrDefault(l => Drawback.IsMatch(l)) : null;
        more ??= at + 1 < lines.Count && (PointsBack.IsMatch(lines[at + 1]) || Named.IsMatch(lines[at + 1]) || TopicIn(lines[at + 1], string.Empty) is null) ? lines[at + 1] : null;
        return more is null ? lines[at] : lines[at] + (lines[at].Any(SearchTerms.IsCjk) ? string.Empty : " ") + more;
    }

    /// <summary>The first thing of the terms table that a sentence names, in its own letters; <paramref name="but"/> left out.</summary>
    private static string? TopicIn(string sentence, string but) => StudyGlossary.Rows.Where(r => r.Topic).SelectMany(r => r.Chinese.Concat(r.English.Where(e => e.Contains(' ') || e.Length is > 2 and < 6)))
        .Where(n => n.Length > 2 && !Measure.IsMatch(n) && !n.Equals(but, StringComparison.OrdinalIgnoreCase) && !but.Contains(n, StringComparison.OrdinalIgnoreCase) && StudyTurn.Holds(sentence, n))
        .Select(n => (Name: n, At: sentence.IndexOf(n, StringComparison.OrdinalIgnoreCase))).OrderBy(n => n.At < 0 ? int.MaxValue : n.At).ThenByDescending(n => n.Name.Length)
        .Select(n => n.At < 0 ? n.Name : sentence.Substring(n.At, n.Name.Length)).FirstOrDefault();
}
