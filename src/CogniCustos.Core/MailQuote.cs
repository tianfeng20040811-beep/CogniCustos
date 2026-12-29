using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// The head of an older mail quoted or forwarded below this one ("From: … / Sent: Thursday, December 10, 2026 12:04 PM / To: …"): when that
/// mail was sent is no date of this one. In a real mailbox (12-29) two of four important mails had it as their deadline.
/// </summary>
public static partial class MailQuote
{
    [GeneratedRegex(@"^[\s>*\uFEFF]*(?:sent|date|发送时间|发件时间|发送日期|日期|时间|dihantar|tarikh)[\s*]*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SentLine();

    /// <summary>The sender's line. "From: 3 pm" is an hour of an event, not a sender: a value that starts with a digit does not count.</summary>
    [GeneratedRegex(@"^[\s>*\uFEFF]*(?:from|发件人|寄件人|daripada|dari)[\s*]*[:：][\s*]*(?!\d)\S", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FromLine();

    [GeneratedRegex(@"^[\s>*\uFEFF]*(?:to|cc|subject|收件人|抄送|主题|kepada|subjek|perkara)[\s*]*[:：]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherLine();

    /// <summary>"On Thu, Dec 10, 2026 at 12:04 PM, … wrote:", on one line or broken over two.</summary>
    [GeneratedRegex(@"^[\s>]*(?:on\s[^\n]{4,300}?\n?[^\n]{0,200}\bwrote:|在[^\n]{2,300}写道[:：]|pada\s[^\n]{4,300}\bmenulis:)[ \t]*$",
        RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Wrote();

    /// <summary>The same text with those lines blanked, letter for letter, so every place in it stays where it was.</summary>
    public static string WithoutSent(string text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        var letters = text.ToCharArray();
        void Blank(int from, int length)
        {
            for (var i = from; i < from + length; i++)
                if (letters[i] is not ('\n' or '\r')) letters[i] = ' ';
        }

        foreach (Match m in Wrote().Matches(text)) Blank(m.Index, m.Length);

        var lines = text.Split('\n');
        var at = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (SentLine().IsMatch(lines[i]) && Near(FromLine(), i, 3) && Near(OtherLine(), i, 3)) Blank(at, lines[i].Length);
            at += lines[i].Length + 1;
        }

        return new string(letters);

        bool Near(Regex what, int line, int reach)
        {
            for (var j = Math.Max(0, line - reach); j <= Math.Min(lines.Length - 1, line + reach); j++)
                if (j != line && what.IsMatch(lines[j])) return true;
            return false;
        }
    }
}
