namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Open item 606 (12-17, line B): a title wrapped in a narrow place. A colon or comma written straight before a Latin word or a
/// number leaves the line breaker no place to end a line between them, so 「示例：ABC123 …」 on a narrow card of the 7 days kept
/// 「例：ABC123」 together and left 「示」 alone on the first line. A break placed after such a mark lets the line end there
/// (「示例：」, then 「ABC123 …」); where the title fits, nothing changes on screen. Only for text that is shown, never for text
/// that is kept, compared or read out in a hover.
/// </summary>
public static class LineBreaks
{
    /// <summary>Full-width marks that end a phrase: a Chinese reader expects that a line may end after them.</summary>
    private const string PhraseEnds = "：；，、。！？）」』】》";

    /// <summary>The colon, semicolon and comma typed half-width: only straight after a Chinese character, so 10:30 stays whole.</summary>
    private const string HalfWidthEnds = ":;,";

    /// <summary>
    /// A zero-width space, then a word joiner, both drawn with no width. Measured on Avalonia 12.1.6: a zero-width space alone
    /// after 「：」, or after 「业:」, still left the first character alone; with the joiner after it the line ends after the mark.
    /// </summary>
    private const string BreakHere = "\u200B\u2060";

    public static string AfterPhraseMarks(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var shown = new System.Text.StringBuilder(text.Length + 4);
        for (var i = 0; i < text.Length; i++)
        {
            shown.Append(text[i]);
            if (i + 1 < text.Length && char.IsAsciiLetterOrDigit(text[i + 1])
                && (PhraseEnds.Contains(text[i]) || (HalfWidthEnds.Contains(text[i]) && i > 0 && IsChinese(text[i - 1]))))
                shown.Append(BreakHere);
        }

        return shown.ToString();
    }

    private static bool IsChinese(char c) => c is >= '\u2E80' and <= '\u9FFF';
}
