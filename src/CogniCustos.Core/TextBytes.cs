using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Turns the bytes of a mail, a text file or a web page into text. They were always read as UTF-8 (review 12-24), so a page in
/// GBK, an 8-bit GBK mail or a text file saved by Notepad as ANSI came out as marks nobody can read, and was kept and put on a
/// card like that. In order: the byte order mark, UTF-8 when the bytes are valid UTF-8, the character set the text names, GB18030
/// (the rule of the knowledge base's text files).
/// </summary>
public static class TextBytes
{
    static TextBytes() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static readonly Regex Named = new(@"charset\s*=\s*[""']?\s*(?<c>[A-Za-z0-9_.:\-]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <param name="charset">The character set a header gave; null: the first one other than UTF-8 named in the text itself is used.</param>
    public static string Decode(ReadOnlySpan<byte> bytes, string? charset = null)
    {
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(bytes[3..]);
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes[2..]);

        var named = Known(charset) ?? NamedIn(bytes);
        // ISO-2022 and HZ write everything in ASCII bytes, so "valid UTF-8" says nothing against them
        if (named is { CodePage: >= 50220 and <= 50229 or 52936 } && bytes.IndexOfAnyExceptInRange((byte)0, (byte)0x7F) < 0) return named.GetString(bytes);
        if (ValidUtf8(bytes) is { } text) return text;
        return (named ?? Encoding.GetEncoding("GB18030")).GetString(bytes);
    }

    /// <summary>
    /// The encoding of a name; null for UTF-8, an empty or an unknown one, and for UTF-16, UTF-32 and UTF-7: a mail or a page that
    /// names one of those cannot be written in it as a whole (its own header lines are single bytes), only a part of it.
    /// </summary>
    public static Encoding? Known(string? charset)
    {
        if (string.IsNullOrWhiteSpace(charset)) return null;
        try
        {
            var encoding = Encoding.GetEncoding(charset.Trim().Trim('"', '\'', ';', ' '));
            return encoding.CodePage is 65001 or 20127 or 1200 or 1201 or 12000 or 12001 or 65000 ? null : encoding;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static Encoding? NamedIn(ReadOnlySpan<byte> bytes)
    {
        foreach (Match match in Named.Matches(Encoding.Latin1.GetString(bytes[..Math.Min(bytes.Length, 64 * 1024)])))
            if (Known(match.Groups["c"].Value) is { } encoding)
                return encoding;
        return null;
    }

    /// <summary>Null when the bytes are not UTF-8. A character cut in half at the end (a long mail is read in part) does not count.</summary>
    private static string? ValidUtf8(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var decoder = new UTF8Encoding(false, throwOnInvalidBytes: true).GetDecoder();
            var chars = new char[bytes.Length];
            return new string(chars, 0, decoder.GetChars(bytes, chars, flush: false));
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
