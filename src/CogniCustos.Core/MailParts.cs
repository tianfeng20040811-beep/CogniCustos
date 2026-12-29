using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 55: one file inside a mail, from its headers; <see cref="Bytes"/> is the size it will have once decoded.</summary>
/// <param name="Index">Its place among the files of this mail (0-based); the same each time the same mail is walked.</param>
/// <param name="Type">The media type in lower case ("application/pdf").</param>
public sealed record MailPart(int Index, string Name, string Type, long Bytes)
{
    /// <summary>A picture shown inside the mail's own text (a pasted timetable, a logo), not an attachment.</summary>
    public bool InText { get; init; }

    /// <summary>Pixels of a picture; 0 when not a picture or not known.</summary>
    public int Width { get; init; }

    public int Height { get; init; }

    /// <summary>The mail program took the content out (Thunderbird: delete or detach attachment): only the name is left.</summary>
    public bool Gone { get; init; }

    /// <summary>The mail ends inside this file (only partly downloaded): <see cref="Bytes"/> is what is there, not the whole.</summary>
    public bool Cut { get; init; }
}

/// <summary>
/// Design 55: walks one mail's bytes from a stream and finds the files in it, or decodes one of them. A line at a time, so a
/// 20 MB attachment needs no more memory than a small one. Read-only; nothing is opened, run or fetched.
/// </summary>
public static class MailParts
{
    /// <summary>A mail is looked at this far; 25 MB of files are about 35 MB as base64 lines.</summary>
    public const long MaxMessageBytes = 60L * 1024 * 1024;

    private const int MaxFiles = 50;
    private const int MaxHeaderBytes = 64 * 1024;

    /// <summary>The files of the mail that starts at the stream's position (an mbox "From " line first is skipped).</summary>
    public static IReadOnlyList<MailPart> List(Stream message, long maxBytes = MaxMessageBytes, CancellationToken ct = default)
    {
        var files = new List<(Head Head, Counting Sink)>();
        var pages = new List<Keeping>();
        Walk(message, maxBytes, head =>
        {
            if (head.IsFile)
            {
                var sink = new Counting(head);
                if (files.Count < MaxFiles) files.Add((head, sink));
                return sink;
            }

            if (head.Type != "text/html") return null;
            var page = new Keeping(head, 1 << 20);
            pages.Add(page);
            return page;
        }, ct);

        var shown = PicturesShown(pages.Select(p => p.Kept.ToArray()));
        return files.Select((f, i) => new MailPart(i, f.Head.Name, f.Head.Type, f.Sink.Decoded)
        {
            Gone = f.Head.Gone,
            InText = InText(f.Head, shown),
            Width = f.Sink.Size.Width,
            Height = f.Sink.Size.Height,
            Cut = f.Sink.Cut,
        }).ToList();
    }

    /// <summary>
    /// Decodes file <paramref name="index"/> of the mail at the stream's position into <paramref name="target"/>. Null when the mail
    /// has no such file, its content was taken out, or it is larger than <paramref name="maxFileBytes"/> (the target may then
    /// hold a part of it: the caller writes to a temporary file and throws it away). <c>Cut</c>: the mail ended before the file did,
    /// so what was written is only its first part (review 12-23).
    /// </summary>
    public static (string Sha256, long Bytes, bool Cut)? Copy(Stream message, int index, Stream target, long maxFileBytes,
        long maxBytes = MaxMessageBytes, CancellationToken ct = default)
    {
        Copying? copy = null;
        var at = -1;
        Walk(message, maxBytes, head =>
        {
            if (!head.IsFile || ++at != index || head.Gone) return null;
            return copy = new Copying(head, target, maxFileBytes);
        }, ct);
        return copy is { TooLarge: false, Done: true } ? (Convert.ToHexString(copy.Hash.GetHashAndReset()).ToLowerInvariant(), copy.Decoded, copy.Cut) : null;
    }

    // ---------- a mail that is not here, only its structure (design 44, R8; design 55, section 7) ----------

    /// <summary>What a part is by its header lines alone (LF line ends), by the same rules as a part met in the walk.</summary>
    public static (string Type, string Name, bool IsFile, bool Gone) KindOfHeaders(string headers)
    {
        var head = new Head(headers);
        return (head.Type, head.Name, head.IsFile, head.Gone);
    }

    /// <summary>The files among a mail's leaves, in the mail's order and as many as the walk lists: file n here is file n when it is taken.</summary>
    public static IReadOnlyList<ImapPart> FilesOf(IReadOnlyList<ImapPart> leaves) => leaves.Where(p => new Head(p.Headers).IsFile).Take(MaxFiles).ToList();

    /// <summary>
    /// A file as its structure tells of it. The size is worked out from the size it has in the mail (base64 puts 57 bytes on a line
    /// of 78); the real one is known once it is taken.
    /// </summary>
    public static MailPart PartOf(int index, string headers, long octets, IReadOnlySet<string> shown)
    {
        var head = new Head(headers);
        return new MailPart(index, head.Name, head.Type, head.Encoding == "base64" ? octets * 57 / 78 : octets)
        {
            Gone = head.Gone,
            InText = InText(head, shown),
        };
    }

    /// <summary>The Content-IDs of the pictures HTML texts show.</summary>
    public static IReadOnlySet<string> PicturesShown(IEnumerable<byte[]> texts)
    {
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var text in texts)
            foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(text), @"cid:(?<id>[^""'\s>)]+)", RegexOptions.IgnoreCase))
                shown.Add(Uri.UnescapeDataString(m.Groups["id"].Value));
        return shown;
    }

    private static bool InText(Head head, IReadOnlySet<string> shown) =>
        head.Type.StartsWith("image/", StringComparison.Ordinal) && head.ContentId.Length > 0 && (head.Inline || shown.Contains(head.ContentId));

    /// <summary>A part's bytes as they are in the mail, decoded by its header lines.</summary>
    public static byte[] Decoded(string headers, byte[] body)
    {
        var keep = new Keeping(new Head(headers), int.MaxValue);
        for (var rest = body.AsSpan(); rest.Length > 0;)
        {
            var end = rest[..Math.Min(rest.Length, 1 << 16)].IndexOf((byte)'\n');
            var line = rest[..(end < 0 ? Math.Min(rest.Length, 1 << 16) : end + 1)];
            keep.Take(line);
            rest = rest[line.Length..];
        }

        keep.Finish();
        return keep.Kept.ToArray();
    }

    /// <summary>
    /// Decodes one part fetched on its own (<paramref name="body"/>: as it is in the mail) into <paramref name="target"/>; null when
    /// it is larger than <paramref name="maxFileBytes"/>, as <see cref="Copy"/>.
    /// </summary>
    public static (string Sha256, long Bytes, bool Cut)? CopyPart(string headers, Stream body, Stream target, long maxFileBytes, CancellationToken ct = default)
    {
        var copy = new Copying(new Head(headers), target, maxFileBytes);
        var lines = new Lines(body, long.MaxValue);
        while (lines.Next(out _) is { Length: > 0 } line)
        {
            ct.ThrowIfCancellationRequested();
            copy.Take(line);
            if (copy.TooLarge) return null;
        }

        copy.Finish();
        return copy.TooLarge ? null : (Convert.ToHexString(copy.Hash.GetHashAndReset()).ToLowerInvariant(), copy.Decoded, false);
    }

    /// <summary>
    /// Where the mail with this Message-ID (without angle brackets) starts and ends in an mbox, for a file asked for after the read:
    /// offsets move when the mail program tidies its file, so the ID is looked for each time. Null when it is not there.
    /// </summary>
    public static (long From, long To)? Locate(Stream mbox, string messageId, CancellationToken ct = default)
    {
        if (messageId.Length == 0) return null;
        var id = Encoding.UTF8.GetBytes("<" + messageId + ">");
        for (long from = 0; IndexOf(mbox, id, from, long.MaxValue, ct) is var hit and >= 0; from = hit + 1)
        {
            // the header line itself, not an answer that names it ("References:", "In-Reply-To:")
            var back = (int)Math.Min(hit, MaxHeaderBytes);
            var before = new byte[back];
            mbox.Seek(hit - back, SeekOrigin.Begin);
            mbox.ReadExactly(before);
            if (!Regex.IsMatch(Encoding.Latin1.GetString(before), @"(?:^|\n)message-id:\s*$", RegexOptions.IgnoreCase)) continue;
            var lead = before.AsSpan().LastIndexOf("\nFrom "u8);
            var start = lead >= 0 ? hit - back + lead + 1 : back == hit ? 0 : -1;
            if (start < 0) continue;
            var end = IndexOf(mbox, "\nFrom "u8.ToArray(), hit, long.MaxValue, ct);
            return (start, end < 0 ? mbox.Length : end + 1);
        }

        return null;
    }

    private static long IndexOf(Stream stream, byte[] what, long from, long to, CancellationToken ct)
    {
        var buffer = new byte[1 << 20];
        var length = Math.Min(stream.Length, to);
        while (from < length)
        {
            ct.ThrowIfCancellationRequested();
            stream.Seek(from, SeekOrigin.Begin);
            var read = stream.ReadAtLeast(buffer, (int)Math.Min(buffer.Length, length - from), throwOnEndOfStream: false);
            if (read < what.Length) return -1;
            var at = buffer.AsSpan(0, read).IndexOf(what);
            if (at >= 0) return from + at;
            from += read - what.Length + 1;
        }

        return -1;
    }

    // ---------- the walk ----------

    /// <summary>One part's headers.</summary>
    private sealed class Head
    {
        public Head(string headers)
        {
            var type = MailMessageParser.Header(headers, "Content-Type") ?? "text/plain";
            var disposition = MailMessageParser.Header(headers, "Content-Disposition") ?? string.Empty;
            Type = type.Split(';')[0].Trim().ToLowerInvariant();
            Boundary = Type.StartsWith("multipart/", StringComparison.Ordinal) ? MailMessageParser.Parameter(type, "boundary")?.Trim() : null;
            ContentId = (MailMessageParser.Header(headers, "Content-ID") ?? string.Empty).Trim().Trim('<', '>');
            Encoding = (MailMessageParser.Header(headers, "Content-Transfer-Encoding") ?? string.Empty).Trim().ToLowerInvariant();
            Inline = disposition.StartsWith("inline", StringComparison.OrdinalIgnoreCase);
            Gone = Type == "text/x-moz-deleted" || MailMessageParser.Header(headers, "X-Mozilla-External-Attachment-URL") is not null;
            var named = MailMessageParser.Parameter(disposition, "filename") ?? MailMessageParser.Parameter(type, "name");
            var name = MailMessageParser.Tidy(MailMessageParser.DecodeHeader(named ?? string.Empty)).Replace('\n', ' ').Trim();
            IsFile = Boundary is null && (named is not null || disposition.StartsWith("attachment", StringComparison.OrdinalIgnoreCase) || Gone
                     || Type is "text/calendar" or "message/rfc822" or "application/ms-tnef"
                     || (Type.StartsWith("image/", StringComparison.Ordinal) && ContentId.Length > 0));
            Name = name.Length > 0 ? name : Type switch
            {
                "text/calendar" => "invite.ics",
                "message/rfc822" => "mail.eml",
                "application/ms-tnef" => "winmail.dat",
                "application/pdf" => "attachment.pdf",
                "image/png" => "picture.png",
                "image/jpeg" => "picture.jpg",
                "image/gif" => "picture.gif",
                _ => "attachment",
            };
        }

        public string Type { get; }
        public string? Boundary { get; }
        public string ContentId { get; }
        public string Encoding { get; }
        public string Name { get; }
        public bool Inline { get; }
        public bool Gone { get; }
        public bool IsFile { get; }
    }

    private static void Walk(Stream message, long maxBytes, Func<Head, Part?> open, CancellationToken ct)
    {
        var lines = new Lines(message, maxBytes);
        var bounds = new List<byte[]>(); // outermost first, each with its leading "--"
        Part? part = null;
        var inHeaders = true;
        var first = true;
        var headers = new MemoryStream();
        while (lines.Next(out var lineStart) is { Length: > 0 } line)
        {
            ct.ThrowIfCancellationRequested();
            if (first && line.StartsWith("From "u8)) { first = false; continue; }
            first = false;
            if (lineStart && line.Length > 2 && line[0] == '-' && line[1] == '-' && bounds.Count > 0)
            {
                var bare = line.TrimEnd(" \t\r\n"u8);
                var hit = -1;
                var last = false;
                for (var i = bounds.Count - 1; i >= 0 && hit < 0; i--)
                {
                    if (!bare.StartsWith(bounds[i])) continue;
                    last = bare.Length == bounds[i].Length + 2 && bare.EndsWith("--"u8);
                    if (last || bare.Length == bounds[i].Length) hit = i;
                }

                if (hit >= 0)
                {
                    part?.Finish();
                    if (part?.Stop == true) return;
                    part = null;
                    bounds.RemoveRange(last ? hit : hit + 1, bounds.Count - (last ? hit : hit + 1));
                    inHeaders = !last;
                    headers.SetLength(0);
                    continue;
                }
            }

            if (!inHeaders)
            {
                part?.Take(line);
                if (part?.Stop == true) return;
                continue;
            }

            if (line.TrimEnd("\r\n"u8).Length > 0)
            {
                if (headers.Length < MaxHeaderBytes) headers.Write(line);
                continue;
            }

            if (headers.Length == 0 && bounds.Count == 0) continue; // blank lines before the first header
            inHeaders = false;
            var head = new Head(TextBytes.Decode(headers.GetBuffer().AsSpan(0, (int)headers.Length)).Replace("\r\n", "\n"));
            if (head.Boundary is { Length: > 0 } b && bounds.Count < 8) bounds.Add(Encoding.UTF8.GetBytes("--" + b));
            else part = open(head);
        }

        // the end of the mail with a boundary still open: a part inside it was not all there, unless its own last line says it was
        // (some programs leave the closing boundary out; such a mail is as complete as it will ever be)
        if (part is not null && bounds.Count > 0) part.Cut = !part.EndedWell;
        part?.Finish();
    }

    /// <summary>The stream's lines with their ends; a line longer than the buffer comes in pieces, only the first with lineStart.</summary>
    private sealed class Lines(Stream stream, long left)
    {
        private readonly byte[] _buffer = new byte[1 << 16];
        private int _at;
        private int _end;
        private bool _middle;

        public ReadOnlySpan<byte> Next(out bool lineStart)
        {
            lineStart = !_middle;
            var end = _buffer.AsSpan(_at, _end - _at).IndexOf((byte)'\n');
            if (end < 0)
            {
                _buffer.AsSpan(_at, _end - _at).CopyTo(_buffer);
                (_at, _end) = (0, _end - _at);
                while (end < 0 && _end < _buffer.Length && left > 0)
                {
                    var read = stream.Read(_buffer, _end, (int)Math.Min(_buffer.Length - _end, left));
                    if (read == 0) break;
                    end = _buffer.AsSpan(_end, read).IndexOf((byte)'\n') is var n and >= 0 ? _end + n : -1;
                    (_end, left) = (_end + read, left - read);
                }
            }

            var take = end < 0 ? _end - _at : end + 1;
            _middle = end < 0;
            var line = _buffer.AsSpan(_at, take);
            _at += take;
            return line;
        }
    }

    // ---------- what is done with one part's bytes ----------

    /// <summary>Decodes a part's lines (base64, quoted-printable or as they are) and hands the bytes on.</summary>
    private abstract class Part(Head head)
    {
        private readonly byte[] _four = new byte[(1 << 16) + 4];
        private readonly byte[] _out = new byte[(1 << 16) + 4];
        private int _held;       // base64 letters waiting for a full group of four
        private int _longest;    // the longest base64 line so far
        private int _ending;     // the line end before a boundary belongs to the boundary: written only when more follows

        protected Head Head { get; } = head;

        public long Decoded { get; private set; }

        public bool Done { get; private set; }

        /// <summary>The mail ended before the boundary that closes this part.</summary>
        public bool Cut { get; set; }

        /// <summary>Base64 whose last line is padded, or a whole line shorter than the others: the file's real end, not a cut.</summary>
        public bool EndedWell { get; private set; }

        /// <summary>Nothing more of the mail is needed.</summary>
        public virtual bool Stop => false;

        protected abstract void Bytes(ReadOnlySpan<byte> data);

        private void Give(ReadOnlySpan<byte> data)
        {
            if (data.Length == 0) return;
            Decoded += data.Length;
            Bytes(data);
        }

        public void Take(ReadOnlySpan<byte> line)
        {
            if (Head.Encoding == "base64")
            {
                var row = line.TrimEnd("\r\n \t"u8);
                if (row.Length > 0)
                {
                    EndedWell = row[^1] == '=' || (row.Length < line.Length && row.Length % 4 == 0 && row.Length < (_longest == 0 ? 76 : _longest));
                    _longest = Math.Max(_longest, row.Length);
                }

                foreach (var c in line)
                    if (c is (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z') or (>= (byte)'0' and <= (byte)'9') or (byte)'+' or (byte)'/')
                        _four[_held++] = c;
                var whole = _held - _held % 4;
                if (whole == 0) return;
                Base64.DecodeFromUtf8(_four.AsSpan(0, whole), _out, out _, out var written);
                Give(_out.AsSpan(0, written));
                _four.AsSpan(whole, _held - whole).CopyTo(_four);
                _held -= whole;
                return;
            }

            var text = line.TrimEnd("\r\n"u8);
            var ending = line.Length - text.Length;
            if (_ending > 0) Give(_ending == 2 ? "\r\n"u8 : "\n"u8);
            _ending = ending;
            if (Head.Encoding != "quoted-printable")
            {
                Give(text);
                return;
            }

            text = text.TrimEnd(" \t"u8);
            if (text.Length > 0 && text[^1] == '=') // the line goes on
            {
                text = text[..^1];
                _ending = 0;
            }

            var n = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] == '=' && i + 2 < text.Length && Hex(text[i + 1]) is var high and >= 0 && Hex(text[i + 2]) is var low and >= 0)
                {
                    _out[n++] = (byte)(high << 4 | low);
                    i += 2;
                }
                else _out[n++] = text[i];
            }

            Give(_out.AsSpan(0, n));
        }

        private static int Hex(byte c) => c switch
        {
            >= (byte)'0' and <= (byte)'9' => c - '0',
            >= (byte)'A' and <= (byte)'F' => c - 'A' + 10,
            >= (byte)'a' and <= (byte)'f' => c - 'a' + 10,
            _ => -1,
        };

        public virtual void Finish()
        {
            if (_held is 2 or 3)
            {
                _four.AsSpan(_held, 4 - _held).Fill((byte)'=');
                if (Base64.DecodeFromUtf8(_four.AsSpan(0, 4), _out, out _, out var written) == System.Buffers.OperationStatus.Done)
                    Give(_out.AsSpan(0, written));
            }

            _held = 0;
            Done = true;
        }
    }

    /// <summary>Counts the bytes; keeps the start of a picture long enough to read its width and height.</summary>
    private sealed class Counting(Head head) : Part(head)
    {
        private MemoryStream? _start = head.Type.StartsWith("image/", StringComparison.Ordinal) ? new MemoryStream() : null;

        public (int Width, int Height) Size { get; private set; }

        protected override void Bytes(ReadOnlySpan<byte> data)
        {
            if (_start is null) return;
            _start.Write(data);
            if (_start.Length >= 1 << 18) Read();
        }

        public override void Finish()
        {
            base.Finish();
            Read();
        }

        private void Read()
        {
            if (_start is null) return;
            Size = MailFileRules.PictureSize(_start.GetBuffer().AsSpan(0, (int)_start.Length));
            _start = null;
        }
    }

    /// <summary>Keeps the start of a part in memory (the HTML body, to see which pictures it shows).</summary>
    private sealed class Keeping(Head head, int max) : Part(head)
    {
        public MemoryStream Kept { get; } = new();

        protected override void Bytes(ReadOnlySpan<byte> data)
        {
            if (Kept.Length < max) Kept.Write(data[..(int)Math.Min(data.Length, max - Kept.Length)]);
        }
    }

    private sealed class Copying(Head head, Stream target, long max) : Part(head)
    {
        public IncrementalHash Hash { get; } = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public bool TooLarge { get; private set; }

        public override bool Stop => TooLarge || Done;

        protected override void Bytes(ReadOnlySpan<byte> data)
        {
            if (TooLarge = TooLarge || Decoded > max) return;
            Hash.AppendData(data);
            target.Write(data);
        }
    }
}
