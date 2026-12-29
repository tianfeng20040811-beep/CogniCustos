using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>One mail folder found in a Thunderbird profile.</summary>
/// <param name="Account">The directory name (stable key for the mute list).</param>
/// <param name="Address">The mailbox it belongs to, e.g. student@example.edu.</param>
public sealed record ThunderbirdFolder(string Account, string Folder, string Path, long Bytes,
    string Address = "", string Hostname = "")
{
    /// <summary>What the settings page shows: the mailbox, not the server.</summary>
    public string Label => Address.Length > 0 ? Address : Account;
}

/// <summary>One mail account as Thunderbird's prefs describe it.</summary>
public sealed record ThunderbirdAccount(string Email, string Hostname, string UserName, string Directory)
{
    /// <summary>"imap", "pop3" or "none" (the local folders); empty when prefs.js does not say.</summary>
    public string Type { get; init; } = "";
}

/// <summary>
/// Reads mail the way the user already set it up: from Thunderbird's own local store.
///
/// Why not IMAP: many providers (Gmail, Outlook, 163 …) need app passwords or OAuth that a
/// small app cannot reasonably collect, and the protocol dance is fragile. Thunderbird has
/// already solved that; its mbox files sit on disk in a plain, stable format. We look back from
/// the end of each folder for the newest separator lines (at most 256 MB), then read each of those mails from its own start
/// (at most 2 MB each), so a 1 GB file or one 6 MB mail with attachments costs little I/O, and nothing is ever written.
/// </summary>
public static class ThunderbirdMail
{
    private const int MaxBodyChars = MailMessageParser.MaxBodyChars;

    /// <summary>Thunderbird's profiles; COGNICUSTOS_THUNDERBIRD_ROOT points tests at a made-up one (design 11, R33).</summary>
    public static string ProfilesRoot =>
        Environment.GetEnvironmentVariable("COGNICUSTOS_THUNDERBIRD_ROOT") is { Length: > 0 } root
            ? root
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Thunderbird", "Profiles");

    /// <summary>Profiles that actually exist on this machine.</summary>
    public static IReadOnlyList<string> DiscoverProfiles(string? root = null)
    {
        var profilesRoot = root ?? ProfilesRoot;
        if (!Directory.Exists(profilesRoot))
        {
            // some installs use a lowercase folder name; Windows is case-insensitive but a
            // custom root may not be
            return [];
        }

        return Directory.EnumerateDirectories(profilesRoot).ToList();
    }

    /// <summary>
    /// The accounts Thunderbird knows: prefs.js links an account to a server and to an
    /// identity, which is how a folder directory becomes a real mailbox address.
    /// </summary>
    public static IReadOnlyList<ThunderbirdAccount> ParseAccounts(string profile)
    {
        var prefs = Path.Combine(profile, "prefs.js");
        if (!File.Exists(prefs)) return [];

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(prefs))
        {
            var match = Regex.Match(line, "user_pref\\(\"(?<k>[^\"]+)\",\\s*\"(?<v>.*)\"\\);\\s*$");
            if (match.Success) values[match.Groups["k"].Value] = match.Groups["v"].Value;
        }

        var accounts = new List<(int Order, string Server, string Email)>();
        foreach (var (key, server) in values)
        {
            var account = Regex.Match(key, "^mail\\.account\\.account(?<n>\\d+)\\.server$");
            if (!account.Success) continue;

            var order = int.Parse(account.Groups["n"].Value);
            var identities = values.GetValueOrDefault($"mail.account.account{order}.identities", "");
            var email = "";

            foreach (var id in identities.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var candidate = values.GetValueOrDefault($"mail.identity.{id}.useremail", "");
                if (candidate.Length > 0)
                {
                    email = candidate;
                    break;
                }
            }

            accounts.Add((order, server, email));
        }

        // several accounts can share one hostname, each with its own server key, so the
        // index has to count per hostname (not per server): the n-th account for a host
        // gets imap.host-N.com, exactly the directory Thunderbird creates
        var resolved = accounts
            .OrderBy(a => a.Order)
            .Select(a => (a.Order, Hostname: values.GetValueOrDefault($"mail.server.{a.Server}.hostname", ""),
                a.Email, UserName: values.GetValueOrDefault($"mail.server.{a.Server}.userName", ""),
                Type: values.GetValueOrDefault($"mail.server.{a.Server}.type", "")))
            .Where(a => a.Hostname.Length > 0)
            .ToList();

        var counters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ThunderbirdAccount>();

        foreach (var account in resolved)
        {
            counters.TryGetValue(account.Hostname, out var index);
            counters[account.Hostname] = index + 1;

            // an account without an identity still has a login name; when that looks like an
            // address it is the mailbox, and an empty label would be worse than a guess
            var email = account.Email.Length > 0
                ? account.Email
                : account.UserName.Contains('@') ? account.UserName : "";

            result.Add(new ThunderbirdAccount(email, account.Hostname, account.UserName,
                DirectoryName(account.Hostname, index)) { Type = account.Type });
        }

        return result;
    }

    /// <summary>imap.gmail.com + 2 → imap.gmail-2.com (Thunderbird inserts before the last dot).</summary>
    private static string DirectoryName(string hostname, int index)
    {
        if (index == 0) return hostname;

        var dot = hostname.LastIndexOf('.');
        return dot <= 0 ? $"{hostname}-{index}" : hostname[..dot] + $"-{index}" + hostname[dot..];
    }

    /// <summary>Folders with mail in them (mbox files that are not the .msf index).</summary>
    public static IReadOnlyList<ThunderbirdFolder> DiscoverFolders(IEnumerable<string> profiles)
    {
        var folders = new List<ThunderbirdFolder>();

        foreach (var profile in profiles)
        {
            // directory name → the mailbox it belongs to
            var byDirectory = ParseAccounts(profile)
                .GroupBy(a => a.Directory)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (var root in new[] { "ImapMail", "Mail" })
            {
                var rootPath = Path.Combine(profile, root);
                if (!Directory.Exists(rootPath)) continue;

                foreach (var accountDir in Directory.EnumerateDirectories(rootPath))
                {
                    var directory = Path.GetFileName(accountDir);
                    byDirectory.TryGetValue(directory, out var account);

                    foreach (var file in Directory.EnumerateFiles(accountDir))
                    {
                        var name = Path.GetFileName(file);
                        if (name.EndsWith(".msf", StringComparison.OrdinalIgnoreCase)) continue;
                        if (name.StartsWith("msgFilterRules", StringComparison.OrdinalIgnoreCase)) continue;

                        var info = new FileInfo(file);
                        if (info.Length == 0) continue;

                        folders.Add(new ThunderbirdFolder(directory, name, file, info.Length,
                            account?.Email ?? "", account?.Hostname ?? directory));
                    }
                }
            }
        }

        return folders.OrderByDescending(f => f.Bytes).ToList();
    }

    /// <summary>The newest messages of one mbox, newest first (the tuple older callers use).</summary>
    public static IReadOnlyList<(string MessageId, string Subject, string From, DateTime Date, string Body)> ReadRecent(
        string mboxPath, int max = 20) =>
        ReadRecentParsed(mboxPath, max)
            .Select(m => (m.MessageId, m.Subject, m.FromRaw, m.SentAt?.UtcDateTime ?? DateTime.MinValue, m.Body))
            .ToList();

    /// <summary>The newest messages of one mbox, read whole (design 11, F1), newest first.</summary>
    public static IReadOnlyList<ParsedMail> ReadRecentParsed(string mboxPath, int max = 20) => ReadRecentParsed(mboxPath, max, out _);

    /// <summary>
    /// Real mail 12-11, ruling 1: how far back from the end of an mbox the separator lines are looked for. Past it the rest of
    /// the file is not looked at, and that is said (counted as unreadable). Self-tests make it small instead of writing big files.
    /// </summary>
    public static long ScanLimitBytes { get; set; } = 256L * 1024 * 1024;

    private const int ScanChunk = 1 << 20;

    /// <summary>
    /// At least this much of the end is always looked through, even past <c>max</c> starts, as the 4 MB tail read did before:
    /// mails written out of date order, or deleted ones, still leave the newest <c>max</c> by date (design 28, R8 self-test).
    /// </summary>
    private const int AlwaysScanBytes = 4 * 1024 * 1024;

    private static readonly byte[] SeparatorBytes = Encoding.ASCII.GetBytes("\nFrom ");

    /// <summary>
    /// Real mail 12-11, rulings 1-4 (replaces the 4 MB tail read): the separator lines ("From …", the same pattern as before) are
    /// found by reading back from the end of the file in chunks, keeping only their offsets, until <paramref name="max"/> starts
    /// or the start of the file (at most <see cref="ScanLimitBytes"/>). Each mail is then read from its own start, at most
    /// <see cref="ListedMessageBytes"/> (the rest, usually attachments after the text, is dropped and the mail marked truncated).
    /// A piece with no blank line after its headers, or no From and Date headers, is not a mail: it is counted in
    /// <paramref name="unreadable"/> and gives nothing; so is the part of the file past the scan limit. Read-only, shared.
    /// </summary>
    public static IReadOnlyList<ParsedMail> ReadRecentParsed(string mboxPath, int max, out int unreadable)
    {
        unreadable = 0;
        if (!File.Exists(mboxPath) || max <= 0) return [];
        var messages = new List<ParsedMail>();
        try
        {
            using var stream = new FileStream(mboxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var length = stream.Length;
            var (starts, capped, atStart) = SeparatorStarts(stream, length, max);
            if (capped) unreadable++;
            else if (atStart && (starts.Count > 0 ? starts[^1] : length) is var lead and > 0)
            {
                // the file reached its start without a separator line first: that leading piece has no headers to read (ruling 3)
                var head = new byte[(int)Math.Min(lead, 4096)];
                stream.Seek(0, SeekOrigin.Begin);
                var got = stream.Read(head, 0, head.Length);
                if (Encoding.UTF8.GetString(head, 0, got).Trim().TrimStart('\uFEFF').Trim().Length > 0) unreadable++;
            }
            for (var i = 0; i < starts.Count; i++)
            {
                var from = starts[i];
                var next = i == 0 ? length : starts[i - 1];
                var size = next - from;
                var truncated = size > ListedMessageBytes;
                var buffer = new byte[Math.Min(size, ListedMessageBytes)];
                stream.Seek(from, SeekOrigin.Begin);
                var read = 0;
                while (read < buffer.Length)
                {
                    var n = stream.Read(buffer, read, buffer.Length - read);
                    if (n == 0) break;
                    read += n;
                }

                var text = TextBytes.Decode(buffer.AsSpan(0, read)).Replace("\r\n", "\n");
                var line = text.IndexOf('\n');
                text = line >= 0 ? text[(line + 1)..] : string.Empty;   // the separator line itself
                var split = text.IndexOf("\n\n", StringComparison.Ordinal);
                var headers = split > 0 ? text[..split] : string.Empty;
                if (split <= 0 || (!Regex.IsMatch(headers, @"(?im)^from:") && !Regex.IsMatch(headers, @"(?im)^date:")))
                {
                    unreadable++;   // ruling 3: a piece with no headers is not a mail
                    continue;
                }

                if (Deleted(headers)) continue; // design 28, ruling 5
                try
                {
                    // design 55, R27: where the mail is, so its files can be listed and taken out
                    var mail = MailMessageParser.Parse(text) with { Origin = new MailOrigin(mboxPath, true, from, next) };
                    // cut by its size: the words are whole when a file or picture was met behind them (a real mailbox, 12-29: 2,048 characters
                    // and a large picture were said to be cut)
                    messages.Add(truncated && mail.Attachments.Count == 0 ? mail with { BodyTruncated = true } : mail);
                }
                catch
                {
                    unreadable++;   // one message that cannot be read does not stop the others
                }
            }
        }
        catch (IOException)
        {
            // a mailbox that cannot be read gives what was found so far
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }

        return messages
            .OrderByDescending(m => m.SentAt ?? DateTimeOffset.MinValue)
            .Take(max)
            .ToList();
    }

    /// <summary>
    /// The offsets of the last <paramref name="max"/> separator lines, newest first, found by reading back in chunks; only the
    /// offsets are kept. Capped is true when <see cref="ScanLimitBytes"/> stopped the search before the start of the file.
    /// </summary>
    private static (List<long> Starts, bool Capped, bool AtStart) SeparatorStarts(FileStream stream, long length, int max)
    {
        var starts = new List<long>();
        var overlap = SeparatorBytes.Length - 1;
        var end = length;
        long scanned = 0;
        while (end > 0 && (starts.Count < max || scanned < AlwaysScanBytes))
        {
            if (scanned >= ScanLimitBytes) return (starts, true, false);
            var take = (int)Math.Min(Math.Min(ScanChunk, end), Math.Max(1, ScanLimitBytes - scanned));
            var begin = end - take;
            // a little past the chunk's end, so a separator split across two chunks is still seen once
            var extra = (int)Math.Min(overlap, length - end);
            var buffer = new byte[take + extra];
            stream.Seek(begin, SeekOrigin.Begin);
            var read = 0;
            while (read < buffer.Length)
            {
                var n = stream.Read(buffer, read, buffer.Length - read);
                if (n == 0) break;
                read += n;
            }

            int i;
            for (i = Math.Min(read, take + extra) - SeparatorBytes.Length; i >= 0 && (starts.Count < max || scanned < AlwaysScanBytes); i--)
            {
                if (begin + i >= end) continue;   // found in the previous chunk already
                if (buffer.AsSpan(i, SeparatorBytes.Length).SequenceEqual(SeparatorBytes)) starts.Add(begin + i + 1);
            }

            // enough starts before the chunk was gone through: the part before them was not looked at, so the file's start is
            // neither a start nor reached (review 12-11: otherwise everything from byte 0 to the oldest start read as one mail)
            if (i >= 0) return (starts, false, false);

            // the file's first line (after a UTF-8 byte-order mark, if one was written) has no line break before it
            var bom = read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
            if (begin == 0 && read >= bom + 5 && buffer.AsSpan(bom, 5).SequenceEqual(SeparatorBytes.AsSpan(1)))
                starts.Add(bom);
            scanned += take;
            end = begin;
        }

        return (starts, false, end == 0);
    }

    /// <summary>
    /// Design 55, R27: where the mails with these Message-IDs are in a mailbox. One walk back from the end finds them all, recent
    /// mail first; it stops when all are found and has no size limit. A copy Thunderbird marked deleted (left behind by a move,
    /// or by deleting or detaching a file) is passed over, so the live copy is the one found. A mail not found is left out.
    /// </summary>
    /// <param name="fits">Asked of each mail with a wanted Message-ID: false goes on to an older one with the same (review 12-23: two
    /// mails may carry one Message-ID, a copy sent again or a mail made to look like another).</param>
    public static Dictionary<string, (long From, long To)> SpansOf(string mboxPath, IEnumerable<string> messageIds, CancellationToken ct = default,
        Func<string, (long From, long To), bool>? fits = null)
    {
        var found = new Dictionary<string, (long From, long To)>(StringComparer.Ordinal);
        var wanted = messageIds.Where(i => i.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0 || !File.Exists(mboxPath)) return found;
        try
        {
            using var stream = new FileStream(mboxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var next = stream.Length;
            var head = new byte[MaxHeaderBytes];
            foreach (var start in StartsBackward(stream, ct))
            {
                if (HeaderAt(stream, start, head) is { } headers && !Deleted(headers)
                    && (MailMessageParser.Header(headers, "Message-ID") ?? string.Empty).Trim().Trim('<', '>') is { Length: > 0 } id
                    && wanted.Contains(id) && fits?.Invoke(id, (start, next)) != false && wanted.Remove(id))
                {
                    found[id] = (start, next);
                    if (wanted.Count == 0) break;
                }

                next = start;
            }
        }
        catch (IOException)
        {
            // a mailbox that cannot be read gives what was found so far
        }
        catch (UnauthorizedAccessException)
        {
        }

        return found;
    }

    /// <summary>A mail's headers are looked at this far.</summary>
    private const int MaxHeaderBytes = 64 * 1024;

    /// <summary>The separator lines' starts from the end of the file back to its start (as <see cref="SeparatorStarts"/>, without a limit).</summary>
    private static IEnumerable<long> StartsBackward(FileStream stream, CancellationToken ct)
    {
        var length = stream.Length;
        var overlap = SeparatorBytes.Length - 1;
        var buffer = new byte[ScanChunk + overlap];
        var end = length;
        while (end > 0)
        {
            ct.ThrowIfCancellationRequested();
            var take = (int)Math.Min(ScanChunk, end);
            var begin = end - take;
            var extra = (int)Math.Min(overlap, length - end);
            stream.Seek(begin, SeekOrigin.Begin);
            var read = stream.ReadAtLeast(buffer.AsSpan(0, take + extra), take + extra, throwOnEndOfStream: false);
            var starts = new List<long>();
            for (var i = read - SeparatorBytes.Length; i >= 0; i--)
                if (begin + i < end && buffer.AsSpan(i, SeparatorBytes.Length).SequenceEqual(SeparatorBytes)) starts.Add(begin + i + 1);
            if (begin == 0)
            {
                var bom = read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
                if (read >= bom + 5 && buffer.AsSpan(bom, 5).SequenceEqual(SeparatorBytes.AsSpan(1))) starts.Add(bom);
            }

            foreach (var start in starts) yield return start;
            end = begin;
        }
    }

    /// <summary>The headers of the mail whose separator line starts at <paramref name="start"/> (LF line ends), or null.</summary>
    private static string? HeaderAt(FileStream stream, long start, byte[] buffer)
    {
        foreach (var size in new[] { 16 * 1024, buffer.Length })
        {
            stream.Seek(start, SeekOrigin.Begin);
            var n = stream.ReadAtLeast(buffer.AsSpan(0, size), size, throwOnEndOfStream: false);
            var text = Encoding.UTF8.GetString(buffer, 0, n).Replace("\r\n", "\n");
            var line = text.IndexOf('\n');
            if (line < 0) return null;
            text = text[(line + 1)..];
            var end = text.IndexOf("\n\n", StringComparison.Ordinal);
            if (end >= 0) return text[..end];
            if (n < size) return text;   // the file ends inside the headers
        }

        return null;
    }

    /// <summary>
    /// Design 28, ruling 5: a message Thunderbird marked deleted (X-Mozilla-Status with the 0x0008 bit) is not read
    /// [UNVERIFIED: the flag value follows Thunderbird's nsMsgMessageFlags; pinned by a self-test with a made-up mail].
    /// </summary>
    internal static bool Deleted(string headers)
    {
        var m = Regex.Match(headers, @"(?im)^X-Mozilla-Status:\s*([0-9a-f]{1,8})\s*$");
        return m.Success && (Convert.ToUInt32(m.Groups[1].Value, 16) & 0x0008) != 0;
    }

    /// <summary>Design 28, R8: at most this many listed mails per folder and read.</summary>
    public const int ListedPerFolder = 200;

    /// <summary>Design 28, R8: a message's part beyond this is not kept.</summary>
    public const int ListedMessageBytes = 2 * 1024 * 1024;

    /// <summary>
    /// Design 28, R8: every mail of the whole mbox whose sender is on the list and that was sent on or after
    /// <paramref name="since"/> (or has no sent time), newest first, at most <see cref="ListedPerFolder"/>. Read front to back,
    /// shared and read-only; only the From and Date headers are looked at until a mail matches.
    /// </summary>
    public static IReadOnlyList<ParsedMail> ReadListedParsed(string mboxPath, Func<MailSender, bool> listed, DateTime? since, out int leftOut)
    {
        leftOut = 0;
        if (!File.Exists(mboxPath)) return [];
        var found = new List<ParsedMail>();
        try
        {
            using var stream = new FileStream(mboxPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // one character per byte, so that each mail is decoded on its own in Finish (they need not share a character set)
            using var reader = new StreamReader(stream, Encoding.Latin1, false, 1 << 16);
            var current = new StringBuilder();
            var inHeaders = true;
            var keep = true;
            string? line;

            void Finish()
            {
                if (current.Length == 0 || !keep) return;
                var text = TextBytes.Decode(Encoding.Latin1.GetBytes(current.ToString()));
                if (text.IndexOf("\n\n", StringComparison.Ordinal) <= 0) return;
                try
                {
                    // design 55, R27: read line by line, so only the mailbox is known; the mail is found again by its Message-ID
                    found.Add(MailMessageParser.Parse(text) with { Origin = new MailOrigin(mboxPath, true) });
                }
                catch
                {
                    // one message that cannot be read does not stop the others
                }
            }

            while ((line = reader.ReadLine()) is not null)
            {
                if (line.StartsWith("From ", StringComparison.Ordinal) && Regex.IsMatch(line, @"^From -? ?"))
                {
                    Finish();
                    current.Clear();
                    inHeaders = true;
                    keep = true;
                    continue;
                }

                if (!keep) continue;
                if (inHeaders && line.Length == 0)
                {
                    inHeaders = false;
                    var headers = TextBytes.Decode(Encoding.Latin1.GetBytes(current.ToString()));
                    keep = !Deleted(headers) && Matches(headers);
                    if (!keep) continue;
                }

                if (current.Length < ListedMessageBytes) current.Append(line).Append('\n');
            }

            Finish();
        }
        catch (IOException)
        {
            // a mailbox that cannot be read gives what was found so far
        }

        var newest = found.OrderByDescending(m => m.SentAt ?? DateTimeOffset.MaxValue).ToList();
        leftOut = Math.Max(0, newest.Count - ListedPerFolder);
        return newest.Take(ListedPerFolder).ToList();

        bool Matches(string headers)
        {
            var head = MailMessageParser.Parse(headers + "\n\n");
            if (!listed(head.From)) return false;
            return since is null || head.SentAt is null || head.SentAt.Value.LocalDateTime.Date >= since.Value.Date;
        }
    }

    private static string? Header(string headers, string name)
    {
        var match = Regex.Match(headers, $@"^{name}:\s*(?<v>.*(?:\n[ \t].*)*)", RegexOptions.Multiline);
        return match.Success ? Regex.Replace(match.Groups["v"].Value, @"\s*\n\s*", " ").Trim() : null;
    }

    private static DateTime ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return DateTime.MinValue;

        // senders get the weekday wrong often enough that a strict parse rejects the whole
        // message; the weekday carries no information we need, so drop it
        value = Regex.Replace(value.Trim(), @"^[A-Za-z]{3},\s*", "");

        // mail dates look like "01 Jan 2026 10:00:00 +0800": a DateTimeOffset parse is the
        // one that understands the numeric zone
        if (DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var offset))
            return offset.UtcDateTime;

        return DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : DateTime.MinValue;
    }

    /// <summary>RFC 2047 encoded words: =?utf-8?B?…?= and =?gb2312?Q?…?=</summary>
    private static string DecodeHeader(string value)
    {
        try
        {
            return Regex.Replace(value, @"=\?(?<charset>[^?]+)\?(?<encoding>[BbQq])\?(?<text>[^?]*)\?=",
                match =>
                {
                    var charset = match.Groups["charset"].Value;
                    var encoding = match.Groups["encoding"].Value.ToUpperInvariant();
                    var payload = match.Groups["text"].Value;

                    var bytes = encoding == "B"
                        ? Convert.FromBase64String(pad(payload))
                        : Encoding.ASCII.GetBytes(payload.Replace('_', ' '));

                    try
                    {
                        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                        return Encoding.GetEncoding(charset).GetString(bytes);
                    }
                    catch
                    {
                        return Encoding.UTF8.GetString(bytes);
                    }

                    static string pad(string s) => s + new string('=', (4 - s.Length % 4) % 4);
                });
        }
        catch
        {
            return value;
        }
    }

    /// <summary>
    /// The readable text of one message. Mail nests multiparts (mixed → alternative →
    /// text/plain), so this walks down: the first text/plain wins, text/html is the
    /// fallback, and a part is only accepted when its own headers say it is text.
    /// </summary>
    private static string ReadableBody(string headers, string body) =>
        ExtractText(headers, body, 0);

    private static string ExtractText(string headers, string body, int depth)
    {
        if (depth > 3) return string.Empty;

        var type = Header(headers, "Content-Type") ?? string.Empty;

        if (type.Contains("multipart", StringComparison.OrdinalIgnoreCase))
        {
            var boundary = Regex.Match(headers, @"boundary=""?(?<b>[^"";\s]+)");
            if (boundary.Success)
            {
                var separator = "--" + boundary.Groups["b"].Value;
                string? html = null;

                foreach (var part in body.Split(separator))
                {
                    var (partHeaders, partBody) = SplitHeaders(part);
                    if (partHeaders is null) continue;

                    var partType = Header(partHeaders, "Content-Type") ?? string.Empty;
                    if (partType.Contains("multipart", StringComparison.OrdinalIgnoreCase))
                    {
                        var nested = ExtractText(partHeaders, partBody, depth + 1);
                        if (nested.Length > 0) return nested;
                        continue;
                    }

                    if (partType.Contains("text/plain", StringComparison.OrdinalIgnoreCase))
                        return Clean(DecodeTransfer(partHeaders, partBody), html: false);

                    if (partType.Contains("text/html", StringComparison.OrdinalIgnoreCase))
                        html ??= Clean(DecodeTransfer(partHeaders, partBody), html: true);
                }

                return html ?? string.Empty;
            }
        }

        return Clean(DecodeTransfer(headers, body), type.Contains("html", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Header block and body of a part, with the boundaries' leading blank lines removed.</summary>
    private static (string? Headers, string Body) SplitHeaders(string part)
    {
        var trimmed = part.TrimStart('\n', '\r', ' ', '\t');
        var end = trimmed.IndexOf("\n\n", StringComparison.Ordinal);
        return end <= 0 ? (null, string.Empty) : (trimmed[..end], trimmed[(end + 2)..]);
    }

    private static string DecodeTransfer(string headers, string body)
    {
        var encoding = (Header(headers, "Content-Transfer-Encoding") ?? "").ToLowerInvariant();

        if (encoding.Contains("base64"))
        {
            try
            {
                var cleaned = Regex.Replace(body, @"[^A-Za-z0-9+/=]", "");
                var padding = new string('=', (4 - cleaned.Length % 4) % 4);
                return Encoding.UTF8.GetString(Convert.FromBase64String(cleaned + padding));
            }
            catch
            {
                return body;
            }
        }

        if (encoding.Contains("quoted-printable")) return DecodeQuotedPrintable(body);

        return body;
    }

    private static string DecodeQuotedPrintable(string text)
    {
        text = Regex.Replace(text, @"=(\r?\n)", "");
        var builder = new StringBuilder();

        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '=' && i + 2 < text.Length &&
                byte.TryParse(text.AsSpan(i + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out var value))
            {
                builder.Append((char)value);
                i += 2;
                continue;
            }

            builder.Append(text[i]);
        }

        var bytes = Encoding.Latin1.GetBytes(builder.ToString());
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Tags out, entities decoded, blank lines collapsed: enough for the judge and a summary.</summary>
    private static string Clean(string text, bool html)
    {
        if (html)
        {
            text = Regex.Replace(text, @"<(script|style)[^>]*>.*?</\1>", " ",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            text = Regex.Replace(text, "<[^>]+>", " ");
        }

        text = System.Net.WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"(\r?\n\s*){2,}", "\n");
        text = text.Trim();

        return text.Length > MaxBodyChars ? text[..MaxBodyChars] : text;
    }

}

/// <summary>
/// The email source the daily fetch really uses: Thunderbird's folders, newest first.
/// No account setup, no protocol, no credentials — just what the user already has.
/// </summary>
public sealed class ThunderbirdMailSource : IInfoSource, IMailSourceReport
{
    public MailSourceReport LastReport { get; private set; } = new("thunderbird", "Thunderbird", 0, 0, 0, MailTrouble.None);

    private readonly int _perFolder;
    private readonly Func<bool> _enabled;

    public ThunderbirdMailSource(int perFolder = 20, Func<bool>? enabled = null)
    {
        _perFolder = perFolder;
        _enabled = enabled ?? (() => true);
    }

    /// <summary>Only the folders the user kept switched on.</summary>
    public IEnumerable<ThunderbirdFolder> Selected(string settingsPath)
    {
        var muted = SettingsStore.Load(settingsPath).MutedMailFolders ?? [];
        return Folders().Where(f => !muted.Contains($"{f.Account}/{f.Folder}"));
    }

    public string Kind => "email";

    private Func<IEnumerable<ThunderbirdFolder>> _selected = () => ThunderbirdMail.DiscoverFolders(ThunderbirdMail.DiscoverProfiles());

    /// <summary>How the source decides which folders to read (the runtime wires this to settings).</summary>
    public void UseSelection(Func<IEnumerable<ThunderbirdFolder>> selection) => _selected = selection;

    private Func<(IReadOnlyList<string> List, DateTime? Since)> _important = () => ([], null);

    /// <summary>Design 28, R8: the important-senders list and start date, read at each fetch (the runtime wires this to settings).</summary>
    public void UseImportant(Func<(IReadOnlyList<string> List, DateTime? Since)> important) => _important = important;

    /// <summary>Folders that would be read, for the settings page.</summary>
    public IReadOnlyList<ThunderbirdFolder> Folders() =>
        ThunderbirdMail.DiscoverFolders(ThunderbirdMail.DiscoverProfiles());

    public Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct)
    {
        var items = new List<FetchedItem>();
        if (!_enabled()) return Task.FromResult<IReadOnlyList<FetchedItem>>(items);

        var selected = _selected().ToList();
        if (selected.Count == 0)
        {
            var any = ThunderbirdMail.DiscoverFolders(ThunderbirdMail.DiscoverProfiles()).Count > 0;
            LastReport = new MailSourceReport("thunderbird", "Thunderbird", 0, 0, 0, any ? MailTrouble.NoMailboxSelected : MailTrouble.ThunderbirdMissing);
            return Task.FromResult<IReadOnlyList<FetchedItem>>(items);
        }

        var (list, since) = _important();
        var leftOut = 0;
        var unreadable = 0;
        foreach (var folder in selected)
        {
            ct.ThrowIfCancellationRequested();

            // design 28, R8: besides the newest 20, every listed mail since the start date; the same mail once
            var messages = ThunderbirdMail.ReadRecentParsed(folder.Path, _perFolder, out var bad).ToList();
            unreadable += bad;   // real mail 12-11, rulings 1 and 3: said, not quietly fewer
            if (list.Count > 0)
            {
                var listed = ThunderbirdMail.ReadListedParsed(folder.Path,
                    s => ImportantSenders.Match(list, s.Name, s.Address) is not null, since, out var over);
                leftOut += over;
                var seen = messages.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
                messages.AddRange(listed.Where(m => seen.Add(KeyOf(m))));
            }

            string KeyOf(ParsedMail m) => m.MessageId.Length > 0
                ? "mail:" + m.MessageId
                : $"mail:{folder.Account}/{folder.Folder}|{m.SentAt?.UtcDateTime ?? DateTime.MinValue:O}|{m.Subject}";

            foreach (var message in messages)
            {
                // Message-ID is the natural identity; without one, the folder + date +
                // subject still separates two different mails well enough
                var date = message.SentAt?.UtcDateTime ?? DateTime.MinValue;
                var key = message.MessageId.Length > 0
                    ? "mail:" + message.MessageId
                    : $"mail:{folder.Account}/{folder.Folder}|{date:O}|{message.Subject}";

                items.Add(new FetchedItem("email", $"Thunderbird · {folder.Label}/{folder.Folder}",
                    message.Subject, message.Body, null, key, message.FromRaw.Length > 0 ? message.FromRaw : null,
                    message.SentAt?.LocalDateTime, message, null, folder.Label, folder.Folder));
            }
        }

        LastReport = new MailSourceReport("thunderbird", "Thunderbird", items.Count, unreadable, leftOut, MailTrouble.None);
        return Task.FromResult<IReadOnlyList<FetchedItem>>(items);
    }
}
