using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Only the sentences that say what something is, and the word they explain. Written for the practice of a page (3-1), which real lectures
/// did not give enough of; the word cards (3-3) list what it finds, and the student ticks the words to learn.
/// </summary>
public static partial class PracticeMaker
{
    /// <summary>The page's definitions with the word each one explains, no word asked for twice.</summary>
    /// <param name="terms">The term book's terms (design 46, 2-4), when there is one.</param>
    /// <param name="skip">Sentences never asked again: a question made from them was marked wrong (R14).</param>
    public static IReadOnlyList<PracticeSource> Definitions(string? pageText, IReadOnlyCollection<string>? terms = null, Func<string, bool>? skip = null)
    {
        var known = terms?.Select(DefinitionSentences.Form).Where(f => f.Length > 0).ToHashSet(StringComparer.Ordinal);
        var (headings, small) = (Headings(pageText), SmallWords(pageText));
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<PracticeSource>();
        foreach (var sentence in Usable(pageText).Concat(OpenLines(pageText)))
        {
            if (AboutCourse(sentence) || skip?.Invoke(sentence) == true || TwiceDrawn().IsMatch(sentence)) continue;
            var (answer, from) = (Answers(sentence, null, known).Where(a => a.From == PracticeAnswerFrom.Definition).Select(a => a.Answer).FirstOrDefault(), PracticeAnswerFrom.Definition);
            if (answer is null) (answer, from) = (SaysWhat(sentence, headings, small), PracticeAnswerFrom.Subject);
            if (answer is null || !Askable(sentence, answer, from) || !taken.Add(DefinitionSentences.Form(answer))) continue;
            list.Add(new PracticeSource(sentence, answer, from));
        }

        return list;
    }

    /// <summary>A line of a slide has no full stop: it counts when it is as long as a sentence has to be (R2) and everything else fits.</summary>
    private static IEnumerable<string> OpenLines(string? pageText) => Lines(pageText).Select(Plain)
        .Where(l => l.Length > 0 && !Regex.IsMatch(l, @"[\p{P}\p{S}]$|\b(?:a|an|the|of|to|in|on|for|and|or|with|that|which|by|from|is|are|as|at)$|[的和与或在是把被对从不任各每]$|\d$"))
        .Where(l => { var whole = l + (EvidencePick.IsChinese(l) ? "。" : "."); return IsUsable(whole) && !LeansOnBefore(whole); });

    /// <summary>"A process control block is a record that …", 「进程是程序的一次执行过程」: the word it opens with, when the rest says what that is. Not what it does.</summary>
    private static string? SaysWhat(string sentence, IReadOnlyCollection<string> headings, IReadOnlySet<string> small)
    {
        if (EvidencePick.IsChinese(sentence))
            return ZhIsWhat().Match(sentence) is { Success: true } zh && WithoutHelpers(zh.Groups["t"].Value) is var name && !ZhNotATerm().IsMatch(name) && !Cut().IsMatch(name)
                   && !SentencePiece().IsMatch(name) ? name : null;
        return Subject(sentence, headings, small) is { } term && !Opening().IsMatch(term) && sentence.IndexOf(term, StringComparison.Ordinal) is >= 0 and var at && IsWhat().IsMatch(sentence[(at + term.Length)..]) ? term : null;
    }

    /// <summary>"PPllaann GGeenneerraattoorr": bold drawn by setting every letter twice.</summary>
    [GeneratedRegex(@"(?:([A-Za-z])\1){3,}")]
    private static partial Regex TwiceDrawn();

    // "Based on knowing what is the pattern of attack": the sentence began before its subject
    [GeneratedRegex(@"^(?:based|given|using|knowing|moreover|however|therefore|thus|hence|furthermore|finally|also|once|before|after|during|without|within|under|over|between|now|today|sometimes)\b|\b(?:then|just|what|how|why|on|in|at|for|by|with|from|to)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Opening();

    // not "is a key to performance", "is the reason why", "is a big difference": what somebody thinks of it
    [GeneratedRegex(@"^(?:\s*\([^()]{2,40}\))?\s+(?:(?:also|often|usually|generally|typically)\s+)?(?:(?:is|are)\s+(?:an?|the)\s+(?!(?:[\w-]+\s+){0,2}(?:key|problem|issue|reason|example|way|ways|challenge|advantage|disadvantage|benefit|drawback|question|goal|aim|result|consequence|difference|matter|must|lot|fact|mistake|same|case|bit|step|topic|subject|focus|choice|solution|answer|(?:good|bad|big|great|best|worst|better|important|main|major|common|popular|useful)(?:\s+\w+)?)\b)|means\s+(?!that\b)|refers?\s+to\s|consists?\s+of\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex IsWhat();

    [GeneratedRegex(@"^(?<t>[一-鿿A-Za-z0-9+#-]{2,14}?)\s*(?:（[^（）]{1,40}）|\([^()]{1,40}\))?\s*(?:也|通常|一般)?\s*(?:是一[种组类个项段套](?!(?:很|非常|比较|特别|相当)?(?:好|重要|常见|大|关键|难|简单|复杂)|问题|例子|挑战|难题|办法)|是由[^，。]{2,30}(?:组成|构成)|是(?![否不很要在有为因可通如什谁哪一])[^，。]{2,40}(?:集合|过程|抽象|单位|标识符?|方法|技术|机制|软件|程序|数据结构|硬件|接口|模型|算法|协议|设备|空间|区域|策略|语言|文件|指令)[。]?$)")]
    private static partial Regex ZhIsWhat();
}
