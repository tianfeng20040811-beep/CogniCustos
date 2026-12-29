using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>12-24: the sentence of the materials that says what is asked about, found by its words; the program quotes it above a model's answer.</summary>
public static class OriginalWords
{
    private static Regex Words(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // a line of a slide or a page ends where the paper ends: "exceeds\n0.75", and a long Chinese line without a full stop
    private static readonly Regex Wrapped = new(@"(?<=[\p{L}\p{N},])[ \t]*\r?\n[ \t]*(?=[a-z]|\d(?!\d?[.、)）]\s))|(?<=[^\n]{16}[\u4e00-\u9fff，、])[ \t]*\r?\n[ \t]*(?=[\u4e00-\u9fff])", RegexOptions.CultureInvariant);
    private static readonly Regex Ends = new(@"(?<=[。！？!?])\s*|(?<=\.)\s+(?=[\p{Lu}\d""“(•])|\s*\n+\s*", RegexOptions.CultureInvariant);
    private static readonly Regex Mark = new(@"^[•·●○▪■□◦*–—-]+\s*", RegexOptions.CultureInvariant);

    /// <summary>A question of the homework names a thing and does not say what it is.</summary>
    private static readonly Regex OnlyAsks = Words(@"[?？]$|第\s*[\d一二三四五六七八九十]+\s*题|作业|练习|思考题|^(?:说明|比较|解释|讨论|计算|简述|证明)|\b(?:question|exercise|homework|assignment)\b|^(?:explain|discuss|compare|describe|calculate|state|show)\b");

    public static IReadOnlyList<string> Sentences(string text) => Ends.Split(Wrapped.Replace(text, m => m.Value.Any(char.IsWhiteSpace) && m.Index > 0 && SearchTerms.IsCjk(text[m.Index - 1]) ? string.Empty : " "))
        .Select(s => Mark.Replace(s.Trim(), string.Empty)).Where(s => s.Count(char.IsLetter) > 1).ToList();

    /// <summary>The sentence for these words, or one for each of their parts: a small model puts three sentences of three pages into one. Empty when none says enough of it.</summary>
    /// <param name="enough">The share of the words that must stand in the sentence.</param>
    /// <param name="least">So many of them; with fewer in the question, a sentence that says what the thing is.</param>
    public static IReadOnlyList<(string Sentence, KnowledgeHit Hit)> For(string words, IReadOnlyList<KnowledgeHit> read, double enough, int least = 3)
    {
        var parts = words.Split(['；', ';'], StringSplitOptions.RemoveEmptyEntries).Where(p => p.Count(char.IsLetter) > 5).Take(4).ToList();
        var found = (parts.Count > 1 ? parts : [words]).Select(p => One(p, read, enough, least)).Where(o => o is not null).Select(o => o!.Value).DistinctBy(o => o.Sentence).ToList();
        return found.Count > 0 || parts.Count < 2 ? found : One(words, read, enough, least) is { } whole ? [whole] : [];
    }

    private static (string Sentence, KnowledgeHit Hit)? One(string words, IReadOnlyList<KnowledgeHit> read, double enough, int least)
    {
        var asked = SearchTerms.ForIndex(words).Where(t => t.Length > 1).Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return null;
        var said = asked.Count >= least ? null : Said(words.Trim());
        (string Sentence, KnowledgeHit Hit)? best = null;
        var most = 0;
        foreach (var hit in read)
            foreach (var sentence in Sentences(hit.Text ?? hit.Snippet))
            {
                if (OnlyAsks.IsMatch(sentence) || StudyTurn.HeadingOnly.IsMatch(sentence)) continue;
                var has = SearchTerms.ForIndex(sentence).Where(t => t.Length > 1).ToHashSet(StringComparer.Ordinal);
                var shared = asked.Count(has.Contains);
                if (said is not null ? shared < asked.Count || !said.IsMatch(sentence) : shared < least || shared < enough * asked.Count) continue;
                // a heading holds the words and says nothing ("Load factor"): one that goes on, and of two with the same words the shorter
                if (has.Count <= shared + 1 && sentence.Count(char.IsLetter) < (sentence.Any(SearchTerms.IsCjk) ? 10 : 30) || shared < most || shared == most && best is { } b && b.Sentence.Length <= sentence.Length) continue;
                (best, most) = ((sentence, hit), shared);
            }

        return best;
    }

    /// <summary>"…这叫护航效应", "栈是…", "a collision: …", "chaining keeps …": what is said of the one thing asked about.</summary>
    private static Regex Said(string thing) => Words(@"(?:这叫|叫做?|称为|称作|即|[:：]\s*(?:an?\s+|the\s+)?|\bcalled\s+(?:an?\s+|the\s+)?)" + Regex.Escape(thing)
        + "|" + Regex.Escape(thing) + @"s?\s*(?:（[^）]*）|\([^)]*\))?\s*(?:是|指|叫|即|为|[:：=]|\b(?:is|are|means?|refers?\s+to|keeps?|happens?|occurs?)\b)");
}
