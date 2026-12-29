using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25, the packed 1.1.2: a question was asked, then the lecture was put in, then the same question once more. The 1.5B found its first answer in the background and gave it again word for word, although the page was in front of it.
/// A question that says all by itself and was asked before in the same words is answered anew; its earlier answer is not handed to the model.
/// </summary>
public static class AskedAgain
{
    // 「再举一个例子」, "one more please": what was said before is needed for these
    private static readonly Regex LeansOnBefore = new(@"再|又|另|继续|接着|还有|别的|这|那|它|他|她|上面|刚才|\b(?:again|another|more|else|other|this|that|these|those|it|its|he|she|they|them|next|before|above)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Same(string earlier, string now)
    {
        var said = Letters(now);
        return said.Length > (said.Any(SearchTerms.IsCjk) ? 5 : 13) && !LeansOnBefore.IsMatch(now) && Letters(earlier) == said;
    }

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
