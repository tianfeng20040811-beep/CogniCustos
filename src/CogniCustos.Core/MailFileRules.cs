using System.Buffers.Binary;

namespace CogniCustos.Core;

/// <summary>What a file from a mail is, for its icon and for what the student can do with it.</summary>
public enum MailFileKind { Pdf, Word, Slides, Sheet, Text, Picture, Calendar, Zip, Mail, Other }

/// <summary>Whether the program takes a file out of a mail, and if not, why.</summary>
public enum MailFileVerdict
{
    Take,
    /// <summary>A program, a script, a shortcut or a disk image: teachers do not mail those.</summary>
    Program,
    /// <summary>An Office file that carries macros.</summary>
    Macros,
    /// <summary>A kind this program has no use for; the student can still save it from the mail program.</summary>
    Unknown,
    TooLarge,
    /// <summary>Outlook packed the files into winmail.dat, or the mail program took the content out: only the name is there.</summary>
    Gone,
}

/// <summary>
/// Design 55, R5–R8: which files are taken out of a mail, by a list of kinds that are allowed (never by a list of bad ones), and
/// how a name from a stranger becomes a name on this computer. Pure functions, no file is touched.
/// </summary>
public static class MailFileRules
{
    /// <summary>Design 61, R6: the kinds the knowledge base reads (MaterialReader), the same as the row's 「收进知识库」 is offered for.</summary>
    public static bool KnowledgeReads(string name) =>
        Path.GetExtension(name).ToLowerInvariant() is ".pdf" or ".ppt" or ".pptx" or ".doc" or ".docx" or ".txt" or ".md";

    public const long MaxFileBytes = 25L * 1024 * 1024;

    public static MailFileKind KindOf(string name) => Extension(name) switch
    {
        ".pdf" => MailFileKind.Pdf,
        ".doc" or ".docx" or ".odt" or ".rtf" => MailFileKind.Word,
        ".ppt" or ".pptx" or ".odp" => MailFileKind.Slides,
        ".xls" or ".xlsx" or ".ods" or ".csv" => MailFileKind.Sheet,
        ".txt" or ".md" => MailFileKind.Text,
        ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" => MailFileKind.Picture,
        ".ics" => MailFileKind.Calendar,
        ".zip" => MailFileKind.Zip,
        ".eml" => MailFileKind.Mail,
        _ => MailFileKind.Other,
    };

    /// <summary>By the last extension only: "notice.pdf.exe" is a program.</summary>
    public static MailFileVerdict Judge(MailPart part)
    {
        if (part.Gone || Extension(part.Name) == ".dat" && part.Type == "application/ms-tnef") return MailFileVerdict.Gone;
        if (KindOf(part.Name) == MailFileKind.Other)
            return Extension(part.Name) switch
            {
                ".docm" or ".xlsm" or ".pptm" or ".dotm" or ".xltm" or ".potm" or ".xlam" or ".ppam" => MailFileVerdict.Macros,
                ".exe" or ".msi" or ".bat" or ".cmd" or ".com" or ".scr" or ".pif" or ".ps1" or ".vbs" or ".vbe" or ".js" or ".jse" or ".wsf" or ".hta"
                    or ".lnk" or ".url" or ".reg" or ".jar" or ".dll" or ".cpl" or ".chm" or ".iso" or ".img" or ".vhd" or ".vhdx" or ".apk" => MailFileVerdict.Program,
                _ => MailFileVerdict.Unknown,
            };
        return part.Bytes > MaxFileBytes ? MailFileVerdict.TooLarge : MailFileVerdict.Take;
    }

    /// <summary>The first bytes are what the name says ("report.pdf" starts with %PDF). Text kinds only must not hold a zero byte.</summary>
    public static bool ContentMatches(string name, ReadOnlySpan<byte> start)
    {
        if (start.Length == 0) return false;
        var zip = start.StartsWith("PK\x03\x04"u8) || start.StartsWith("PK\x05\x06"u8);
        ReadOnlySpan<byte> ole = [0xD0, 0xCF, 0x11, 0xE0];
        return Extension(name) switch
        {
            ".pdf" => start[..Math.Min(start.Length, 1024)].IndexOf("%PDF-"u8) >= 0,
            ".docx" or ".pptx" or ".xlsx" or ".odt" or ".odp" or ".ods" or ".zip" => zip,
            ".doc" or ".ppt" or ".xls" => start.StartsWith(ole) || zip || start.StartsWith("{\\rtf"u8),
            ".rtf" => start.StartsWith("{\\rtf"u8),
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" => IsPicture(start),
            ".ics" => start[..Math.Min(start.Length, 1024)].IndexOf("BEGIN:VCALENDAR"u8) >= 0,
            ".txt" or ".md" or ".csv" or ".eml" => start.IndexOf((byte)0) < 0 || start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || start.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]),
            _ => false,
        };
    }

    private static bool IsPicture(ReadOnlySpan<byte> s) =>
        s.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || s.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) || s.StartsWith("GIF8"u8) || s.StartsWith("BM"u8)
        || (s.Length > 12 && s.StartsWith("RIFF"u8) && s[8..12].SequenceEqual("WEBP"u8));

    /// <summary>
    /// A file name this computer can hold: no folders, no control or direction characters ("a‮fdp.exe" is "afdp.exe"), no
    /// device name, no dot or space at the end, at most 100 characters with the extension kept.
    /// </summary>
    public static string SafeName(string name)
    {
        var text = MailMessageParser.Tidy(name ?? string.Empty).Replace('\n', ' ').Replace('\t', ' ');
        text = text[(text.LastIndexOfAny(['/', '\\']) + 1)..];
        var invalid = Path.GetInvalidFileNameChars();
        text = new string(text.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.', ' ').TrimStart('.', ' ');
        var extension = Path.GetExtension(text);
        if (extension.Length > 12) extension = string.Empty;
        var stem = text[..(text.Length - extension.Length)].TrimEnd('.', ' ');
        if (stem.Length == 0) stem = "attachment";
        if (stem.Length + extension.Length > 100) stem = Cut(stem, 100 - extension.Length).TrimEnd('.', ' ');
        var device = stem.Split('.')[0].ToUpperInvariant();
        if (device is "CON" or "PRN" or "AUX" or "NUL" || (device.Length == 4 && (device.StartsWith("COM", StringComparison.Ordinal) || device.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(device[3])))
            stem = "_" + stem;
        return stem + extension;
    }

    /// <summary>The first <paramref name="length"/> characters, never half of a pair (an emoji): half of one does not come back from the
    /// database as it went in, and the file would be lost behind a name nobody has (review 12-23).</summary>
    internal static string Cut(string text, int length) =>
        text.Length <= length ? text : text[..(length > 0 && char.IsHighSurrogate(text[length - 1]) ? length - 1 : length)];

    private static string Extension(string name) => Path.GetExtension(SafeName(name)).ToLowerInvariant();

    /// <summary>Width and height from the first bytes of a PNG, GIF, BMP or JPEG; (0, 0) when they are not there.</summary>
    public static (int Width, int Height) PictureSize(ReadOnlySpan<byte> s)
    {
        if (s.Length >= 24 && s.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]))
            return (BinaryPrimitives.ReadInt32BigEndian(s[16..]), BinaryPrimitives.ReadInt32BigEndian(s[20..]));
        if (s.Length >= 10 && s.StartsWith("GIF8"u8))
            return (BinaryPrimitives.ReadUInt16LittleEndian(s[6..]), BinaryPrimitives.ReadUInt16LittleEndian(s[8..]));
        if (s.Length >= 26 && s.StartsWith("BM"u8))
            return (BinaryPrimitives.ReadInt32LittleEndian(s[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(s[22..])));
        if (s.Length < 4 || s[0] != 0xFF || s[1] != 0xD8) return (0, 0);
        for (var i = 2; i + 9 < s.Length && s[i] == 0xFF;)
        {
            var marker = s[i + 1];
            if (marker == 0xFF) { i++; continue; }
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                return (BinaryPrimitives.ReadUInt16BigEndian(s[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(s[(i + 5)..]));
            i += 2 + BinaryPrimitives.ReadUInt16BigEndian(s[(i + 2)..]);
        }

        return (0, 0);
    }
}
