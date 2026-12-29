using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

// 12-27: 「小组会那条我是不是记重了」, "did i add the dentist twice?": how many there are of it, counted by the program. It looked for a thing called "two group meetings" and found none.
public sealed partial class CogniCustosRuntime
{
    private static readonly Regex
        TwTwiceEn = new(@"^\W*(?:(?:so|wait|hey|hmm+|ok(?:ay)?)[,\s]+)*(?:(?:are\s+there|do\s+i\s+have|have\s+i\s+got|is\s+there)\s+(?:two|2|several|more\s+than\s+one|duplicates?)\s+(?:of\s+(?:the\s+|my\s+)?|entries\s+(?:for|of)\s+(?:the\s+)?)?(?<x>[^?]{2,40}?)(?:\s+(?:in|on)\s+(?:my\s+|the\s+)?(?:calendar|schedule|list))?|(?:did|have)\s+(?:i|you)\s+(?:add|put|write|enter|note)(?:ed|ten)?\s+(?:down\s+)?(?:the\s+|my\s+)?(?<x>[^?]{2,40}?)\s+(?:in\s+|down\s+)?(?:twice|two\s+times|double)|is\s+(?:the\s+|my\s+)?(?<x>[^?]{2,40}?)\s+(?:in\s+(?:there|my\s+calendar)\s+|there\s+)?(?:twice|double|duplicated))\W*$", Loose),
        TwTwiceZh = new(@"^\W*(?:那|是不是|[，,\s])*(?:日历|日程|任务|待办)?(?:里面?|上)?有(?:两|2|几|多)(?:条|个|次)(?<x>[^，,。？?]{2,16}?)(?:吗|么)?\W*$|^\W*(?:那|[，,\s])*(?<x>[^，,。？?]{2,16}?)(?:那条|那个|这条)?(?:我)?(?:是不是|有没有)(?:给)?(?:记|加|写|放)?(?:重了|重复了?|了?两次|了?两遍)\W*$", RegexOptions.CultureInvariant);

    private async Task<ChatReply?> TwiceAskedAsync(string message, CancellationToken ct)
    {
        if (message.Length > 70 || CurrentFrame is { Waiting: not "none" } || (message.Any(SearchTerms.IsCjk) ? TwTwiceZh : TwTwiceEn).Match(message) is not { Success: true } asked) return null;
        var all = await PaAllAsync(ct).ConfigureAwait(false);
        var its = PaNamed(asked.Groups["x"].Value.Trim(), all);
        if (its.Count == 0 && !message.Any(SearchTerms.IsCjk)) its = PaNamed(asked.Groups["x"].Value.Trim().TrimEnd('s'), all);
        return its.Count == 0 ? null : Program(message, Listed(message, FrameMessages.T405(its[0].Name, its.Take(8).Select(t => t.Line).ToList()), its.Take(8).Select(t => t.Line).ToList()), "twice-asked");
    }
}
