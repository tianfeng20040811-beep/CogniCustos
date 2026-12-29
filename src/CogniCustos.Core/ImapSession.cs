using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 44, step A: what to look for in the inbox. The server matches; the reader checks the heads again.</summary>
/// <param name="Since">Arrived on or after this day.</param>
/// <param name="From">In the From header (an address, a domain or a name).</param>
/// <param name="MessageId">In the Message-ID header, without angle brackets.</param>
public sealed record ImapFind(DateTime? Since = null, bool UnreadOnly = false, string? From = null, string? MessageId = null);

/// <summary>One mail's own number, its size on the server, and its From, Subject, Date and Message-ID header lines as sent.</summary>
public sealed record ImapHead(uint Uid, long Size, string Headers);

/// <summary>
/// One leaf of a mail's structure (BODYSTRUCTURE), in the mail's order: where it is, and the header lines a mail's own part would
/// carry, so the rules of <see cref="MailParts"/> and <see cref="MailMessageParser"/> read it as they read a part of an .eml.
/// </summary>
/// <param name="Section">The part's number in the mail ("1", "2.1").</param>
/// <param name="Headers">Content-Type, Content-Transfer-Encoding, Content-Disposition and Content-ID, LF line ends.</param>
/// <param name="Octets">Its size as it is in the mail (base64 counted as sent).</param>
public sealed record ImapPart(string Section, string Headers, long Octets);

/// <summary>
/// Design 44, section 3 (2): one signed-in connection with the inbox opened for reading only (EXAMINE). Nothing here can move,
/// delete, mark or send a mail, and no call marks one as read (BODY.PEEK). One command at a time.
/// </summary>
public interface IImapSession : IAsyncDisposable
{
    /// <summary>How many mails the inbox holds.</summary>
    int Count { get; }

    /// <summary>The inbox's UIDVALIDITY: the mails' numbers mean nothing once it changes.</summary>
    uint Validity { get; }

    /// <summary>The numbers of the mails that match, oldest first.</summary>
    Task<IReadOnlyList<uint>> FindAsync(ImapFind find, CancellationToken ct);

    /// <summary>The heads of these mails; one no longer there is left out.</summary>
    Task<IReadOnlyList<ImapHead>> HeadsAsync(IReadOnlyList<uint> uids, CancellationToken ct);

    /// <summary>A whole mail as it was sent, or its first <paramref name="max"/> bytes.</summary>
    Task<byte[]> MailAsync(uint uid, int? max, CancellationToken ct);

    /// <summary>All header lines of a mail as sent.</summary>
    Task<byte[]> HeaderAsync(uint uid, CancellationToken ct);

    /// <summary>The leaves of a mail's structure; empty when the server does not say.</summary>
    Task<IReadOnlyList<ImapPart>> PartsAsync(uint uid, CancellationToken ct);

    /// <summary>One part as it is in the mail (still base64 or quoted-printable), or its first <paramref name="max"/> bytes.</summary>
    /// <param name="moving">Called while bytes arrive, so a slow download is told from a stuck one.</param>
    Task<Stream> PartAsync(uint uid, string section, int? max, Action? moving, CancellationToken ct);
}

/// <summary>Signs in to a mailbox: TLS from the first byte, the certificate checked, one try with the password.</summary>
public interface IImapConnector
{
    /// <exception cref="ImapException">Why it did not work (design 44, 4.3).</exception>
    Task<IImapSession> OpenAsync(EmailAccount account, string password, CancellationToken ct);
}

/// <summary>Why a mailbox could not be read; only the kind, never the server's words (design 44, 4.3).</summary>
public sealed class ImapException(MailTrouble trouble, Exception? inner = null) : Exception("mail server: " + trouble, inner)
{
    public MailTrouble Trouble { get; } = trouble;
}

/// <summary>
/// Design 44, R2: how long the mail server may keep a read waiting: 30 seconds an account, two minutes for the whole read. Only the
/// time spent on the connection counts, not the sorting of the mails on this computer.
/// </summary>
public sealed class ImapBudget
{
    public static readonly TimeSpan AccountLimit = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan ReadLimit = TimeSpan.FromMinutes(2);

    private readonly TimeSpan _read;
    private TimeSpan _used;

    public ImapBudget(TimeSpan? account = null, TimeSpan? read = null)
    {
        Account = account ?? AccountLimit;
        _read = read ?? ReadLimit;
    }

    public TimeSpan Account { get; }

    /// <summary>A new read begins.</summary>
    public void Restart() => _used = TimeSpan.Zero;

    /// <summary>What is left of the whole read.</summary>
    public TimeSpan Left => _read - _used;

    internal void Spend(TimeSpan time) => _used += time;
}

/// <summary>Design 44: the pure rules of reading a mailbox: which mails, how a large one is put together, where a mail was.</summary>
public static class ImapRules
{
    /// <summary>R8: up to this size a mail is fetched whole; a larger one gives its header lines and its text.</summary>
    public const int WholeBytes = 256 * 1024;

    /// <summary>R6: the newest mails of an account that a read takes, and again as many from important senders.</summary>
    public const int PerRead = 50;

    /// <summary>How many heads are asked for at a time.</summary>
    public const int HeadsAtOnce = 50;

    private const string RefPrefix = "imap:";

    /// <summary>R10: an address or a server of Microsoft's, which takes no app password.</summary>
    public static bool IsMicrosoft(string? address, string? host)
    {
        // only the part after the @, and "live" as a name of its own: "hotmail.fan@example.edu" and "imap.olive.example" are not Microsoft's
        static bool Named(string? text) => text is not null
            && Regex.IsMatch(text, @"outlook|office365|hotmail|(?<![\p{L}\d])live\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var at = (address ?? string.Empty).LastIndexOf('@');
        var domain = at < 0 ? string.Empty : address![(at + 1)..].Trim();
        return Named(host) || Named(domain) || domain.Equals("msn.com", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Section 5 (3): what a read is called: the part of the address after the @, never the whole address.</summary>
    public static string LabelOf(EmailAccount account) => account.Address[(account.Address.LastIndexOf('@') + 1)..].Trim();

    /// <summary>
    /// Where a mail was read, for the rows of its files (design 55, R27): the account by a hash (the address itself is only in the
    /// settings file), the inbox's UIDVALIDITY and the mail's number.
    /// </summary>
    public static string RefOf(EmailAccount account, uint validity, uint uid) =>
        FormattableString.Invariant($"{RefPrefix}{AccountRef(account)}|{validity}|{uid}");

    public static bool IsRef(string? sourceRef) => sourceRef?.StartsWith(RefPrefix, StringComparison.Ordinal) == true;

    public static (string Account, uint Validity, uint Uid)? ReadRef(string? sourceRef)
    {
        if (!IsRef(sourceRef)) return null;
        var parts = sourceRef![RefPrefix.Length..].Split('|');
        return parts.Length == 3 && uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var validity)
               && uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var uid)
            ? (parts[0], validity, uid)
            : null;
    }

    public static string AccountRef(EmailAccount account) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(account.Address.Trim().ToLowerInvariant() + "|" + account.ImapHost.Trim().ToLowerInvariant())))[..16].ToLowerInvariant();

    /// <summary>
    /// Section 3 (3): the same identity as a mail read from Thunderbird or an .eml, so the same mail counts once. Without a
    /// Message-ID: the account's label, the date and the subject.
    /// </summary>
    public static string KeyOf(ParsedMail mail, string label) => mail.MessageId.Length > 0
        ? "mail:" + mail.MessageId
        : $"mail:imap:{label}/INBOX|{mail.SentAt?.UtcDateTime ?? DateTime.MinValue:O}|{mail.Subject}";

    /// <summary>
    /// R8: a large mail as a mail of text only: its own header lines, and the plain and HTML parts with their own encodings, for
    /// <see cref="MailMessageParser"/>. Both are taken because what the sender marked and the cloud-drive links are read from the
    /// HTML even when the plain text is shown (design 55, R18, R26).
    /// </summary>
    public static byte[] TextOnly(byte[] headers, IReadOnlyList<(string Headers, byte[] Body)> texts)
    {
        var kept = new StringBuilder();
        var skipping = false;
        foreach (var line in Encoding.Latin1.GetString(headers).Replace("\r\n", "\n").Split('\n'))
        {
            if (line.Length == 0) continue;
            if (line[0] is not (' ' or '\t'))
                skipping = line.StartsWith("Content-", StringComparison.OrdinalIgnoreCase) || line.StartsWith("MIME-Version", StringComparison.OrdinalIgnoreCase);
            if (!skipping) kept.Append(line).Append('\n');
        }

        var boundary = "text-" + Guid.NewGuid().ToString("N");
        var whole = new MemoryStream();
        void Write(string text) => whole.Write(Encoding.Latin1.GetBytes(text));
        Write(kept.ToString());
        Write($"Content-Type: multipart/alternative; boundary=\"{boundary}\"\n\n");
        foreach (var (partHeaders, body) in texts)
        {
            Write($"--{boundary}\n");
            whole.Write(Encoding.UTF8.GetBytes(partHeaders.TrimEnd('\n')));
            Write("\n\n");
            whole.Write(body);
            Write("\n");
        }

        Write($"--{boundary}--\n");
        return whole.ToArray();
    }

    /// <summary>A part cut at a size ends at its last whole line, so its base64 or its last word is still readable.</summary>
    public static byte[] WholeLines(byte[] body)
    {
        var last = Array.LastIndexOf(body, (byte)'\n');
        return last > 0 ? body[..(last + 1)] : body;
    }

    /// <summary>The first plain and the first HTML part that are the mail's own text, not files of it.</summary>
    public static IReadOnlyList<ImapPart> TextParts(IReadOnlyList<ImapPart> parts)
    {
        ImapPart? First(string type) => parts.FirstOrDefault(p => MailParts.KindOfHeaders(p.Headers) is { IsFile: false } k && k.Type == type);
        return new[] { First("text/plain"), First("text/html") }.OfType<ImapPart>().ToList();
    }
}
