using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>A sender split into its parts; either may be empty.</summary>
public sealed record MailSender(string Name, string Address);

/// <summary>Design 26, R9: an http(s) address behind an HTML mail's link words, and the 0-based body line the words are on (-1: not in the body kept).</summary>
public sealed record MailLink(string Url, int Line);

/// <summary>One mail read whole (design 11, R8–R13): only text, names of attachments, nothing opened.</summary>
/// <param name="MessageId">Without angle brackets; empty when the mail has none.</param>
/// <param name="FromRaw">The decoded From header as it stands (TW's FetchedItem.From).</param>
/// <param name="SentAt">The Date header, else the time after the last ';' of the first Received header (R10).</param>
public sealed record ParsedMail(
    string MessageId, string Subject, MailSender From, string FromRaw, DateTimeOffset? SentAt,
    string Body, bool BodyWasHtml, bool BodyTruncated, IReadOnlyList<string> Attachments)
{
    /// <summary>Design 28, R13: the host names of the http(s) links, found before HTML tags are removed (distinct, at most five).</summary>
    public IReadOnlyList<string> LinkHosts { get; init; } = [];

    /// <summary>Design 26, R9: an HTML body's &lt;a href&gt; addresses with the line their words are on; empty for a text/plain body.</summary>
    public IReadOnlyList<MailLink> Links { get; init; } = [];

    /// <summary>Design 55, R19: "high" when the sender marked the mail important; null otherwise.</summary>
    public string? SenderFlag { get; init; }

    /// <summary>Design 55, R26: the links to a file or folder in a cloud drive, from every part (<see cref="MailCloudLinks"/>).</summary>
    public IReadOnlyList<MailCloudLink> CloudLinks { get; init; } = [];

    /// <summary>
    /// Design 55, R18: what the sender marked in the HTML (<see cref="MailMarks"/>), at most three passages; read from the HTML
    /// part even when the body is the plain one. Empty for a mail without HTML.
    /// </summary>
    public IReadOnlyList<string> Marked { get; init; } = [];

    /// <summary>Design 55, R27: where the mail was read, so its files can be taken out later; null when not read from a file.</summary>
    public MailOrigin? Origin { get; init; }
}

/// <summary>
/// Design 55, R27: where a mail was read: an .eml file, or a Thunderbird mailbox file. <see cref="From"/>..<see cref="To"/> are
/// the mail's bytes in the mailbox when the reader knew them; they move when Thunderbird tidies the file, so a mail with a
/// Message-ID is looked for again by it.
/// </summary>
/// <param name="Path">For a mail read from an account over the network (design 44): <see cref="ImapRules.RefOf"/> instead of a path.</param>
public sealed record MailOrigin(string Path, bool Mailbox, long From = -1, long To = -1)
{
    /// <summary>Design 44: the files of a mail read over the network, listed while it was read; null when the server did not tell.</summary>
    public IReadOnlyList<MailPart>? Files { get; init; }
}

/// <summary>
/// Reads one RFC 5322 message: headers (RFC 2047 words decoded), the text part (text/plain first, else text/html
/// turned into plain text with its line breaks), attachment names. Nothing is downloaded, opened or written.
/// </summary>
public static class MailMessageParser
{
    /// <summary>
    /// Long enough for a whole mail with the older ones quoted below it. It was 4,000 until the check on a real mailbox (12-29): 12 of its
    /// 38 mails were longer, the longest a little over 16,000.
    /// </summary>
    public const int MaxBodyChars = 20_000;
    public const int MaxAttachmentNames = 20;

    /// <summary>A whole message; line ends may be CRLF or LF.</summary>
    public static ParsedMail Parse(string message)
    {
        var text = (message ?? string.Empty).Replace("\r\n", "\n");
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        var headers = end < 0 ? text : text[..end];
        var body = end < 0 ? string.Empty : text[(end + 2)..];

        var subject = Tidy(DecodeHeader(Header(headers, "Subject") ?? string.Empty)).Replace('\n', ' ').Trim();
        var fromRaw = Tidy(DecodeHeader(Header(headers, "From") ?? string.Empty)).Replace('\n', ' ').Trim();
        var messageId = (Header(headers, "Message-ID") ?? string.Empty).Trim().Trim('<', '>');
        var sent = ParseDate(Header(headers, "Date"));
        if (sent is null && Header(headers, "Received") is { } received)
        {
            var semicolon = received.LastIndexOf(';');
            if (semicolon >= 0) sent = ParseDate(received[(semicolon + 1)..]);
        }

        var attachments = new List<string>();
        var links = new List<string>();
        var htmls = new List<string>();
        var (bodyText, wasHtml, anchors) = ExtractText(headers, body, 0, attachments, links, htmls);
        bodyText = Tidy(bodyText).Trim();
        var truncated = bodyText.Length > MaxBodyChars;
        if (truncated) bodyText = SensitiveContentChecker.ClipSafely(bodyText, MaxBodyChars);

        return new ParsedMail(messageId, subject, SplitSender(fromRaw), fromRaw, sent, bodyText, wasHtml, truncated,
            attachments.Take(MaxAttachmentNames).ToList())
        {
            LinkHosts = HostsOf(links),
            Links = anchors.Select(a => new MailLink(a.Url, LineAt(bodyText, a.At))).ToList(),
            SenderFlag = SenderFlagOf(headers),
            Marked = htmls.Count > 0 ? MailMarks.Of(htmls[0], subject) : [],
            CloudLinks = MailCloudLinks.Find(htmls, links),
        };
    }

    /// <summary>
    /// Design 55, R19: "high" when the sender marked the mail: Importance: high, X-Priority 1 or 2, Priority: urgent or
    /// X-MSMail-Priority: high. A low or normal mark, or none, gives null.
    /// </summary>
    public static string? SenderFlagOf(string headers)
    {
        static string Value(string? v) => (v ?? string.Empty).Trim().ToLowerInvariant();
        var high = Value(Header(headers, "Importance")) == "high"
                   || Regex.IsMatch(Value(Header(headers, "X-Priority")), @"^[12](\D|$)")
                   || Value(Header(headers, "Priority")) == "urgent"
                   || Value(Header(headers, "X-MSMail-Priority")) == "high";
        return high ? "high" : null;
    }

    /// <summary>"Name" &lt;a@b&gt; → both; a bare address → address only; anything else → the name.</summary>
    public static MailSender SplitSender(string from)
    {
        var text = (from ?? string.Empty).Trim();
        var match = Regex.Match(text, @"^\s*""?(?<name>[^""<]*?)""?\s*<(?<addr>[^<>\s]+@[^<>\s]+)>\s*$");
        if (match.Success) return new MailSender(match.Groups["name"].Value.Trim(), match.Groups["addr"].Value.Trim());
        if (text.Contains('@') && !text.Contains(' ')) return new MailSender(string.Empty, text.Trim('<', '>'));
        return new MailSender(text, string.Empty);
    }

    /// <summary>R13: control characters (except newline and tab) and format characters (Cf) removed.</summary>
    public static string Tidy(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\n' or '\t') { builder.Append(c); continue; }
            if (char.IsControl(c)) continue;
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format) continue;
            builder.Append(c);
        }
        return builder.ToString();
    }

    /// <summary>R14: the start of the body without quoted lines, white space joined, cut safely.</summary>
    public static string Preview(string body, int max = 160)
    {
        var lines = (body ?? string.Empty).Split('\n').Where(l => !l.TrimStart().StartsWith('>'));
        var joined = Regex.Replace(string.Join(" ", lines), @"\s+", " ").Trim();
        return SensitiveContentChecker.ClipSafely(joined, max);
    }

    // ---------- headers ----------

    internal static string? Header(string headers, string name)
    {
        var match = Regex.Match(headers, $@"^{Regex.Escape(name)}:\s*(?<v>.*(?:\n[ \t].*)*)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return match.Success ? Regex.Replace(match.Groups["v"].Value, @"\s*\n\s*", " ").Trim() : null;
    }

    internal static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        // senders get the weekday wrong often enough; it carries nothing we need
        var text = Regex.Replace(value.Trim(), @"^[A-Za-z]{3},\s*", "");
        text = Regex.Replace(text, @"\s*\([^)]*\)\s*$", "");
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var offset)) return offset;
        foreach (var format in new[] { "d MMM yyyy H:mm:ss zzz", "d MMM yyyy H:mm zzz", "d MMM yyyy H:mm:ss" })
            if (DateTimeOffset.TryParseExact(Regex.Replace(text, @"([+-]\d{2})(\d{2})$", "$1:$2"), format, CultureInfo.InvariantCulture,
                    DateTimeStyles.AllowWhiteSpaces, out offset))
                return offset;
        return null;
    }

    /// <summary>RFC 2047 encoded words: =?utf-8?B?…?= and =?gb2312?Q?…?=</summary>
    internal static string DecodeHeader(string value)
    {
        try
        {
            // adjacent encoded words are joined without the white space between them
            value = Regex.Replace(value, @"(\?=)\s+(=\?)", "$1$2");
            return Regex.Replace(value, @"=\?(?<charset>[^?]+)\?(?<encoding>[BbQq])\?(?<text>[^?]*)\?=",
                match =>
                {
                    var charset = match.Groups["charset"].Value;
                    var encoding = match.Groups["encoding"].Value.ToUpperInvariant();
                    var payload = match.Groups["text"].Value;
                    var bytes = encoding == "B"
                        ? Convert.FromBase64String(payload + new string('=', (4 - payload.Length % 4) % 4))
                        : QBytes(payload.Replace('_', ' '));
                    return Decode(bytes, charset);
                });
        }
        catch
        {
            return value;
        }
    }

    private static byte[] QBytes(string text)
    {
        var bytes = new List<byte>();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '=' && i + 2 < text.Length &&
                byte.TryParse(text.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var value))
            {
                bytes.Add(value);
                i += 2;
                continue;
            }
            bytes.Add((byte)text[i]);
        }
        return bytes.ToArray();
    }

    private static string Decode(byte[] bytes, string? charset)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(charset))
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                return Encoding.GetEncoding(charset.Trim().Trim('"')).GetString(bytes);
            }
        }
        catch
        {
            // an unknown character set: by the bytes
        }
        return TextBytes.Decode(bytes);
    }

    // ---------- body and attachments ----------

    private static readonly Regex LinkPattern = new(@"https?://[^\s""'<>()\[\]]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Design 28, R13: the links of a decoded text part, kept as found (the host is taken later).</summary>
    private static string Links(string decoded, List<string> links)
    {
        foreach (Match m in LinkPattern.Matches(decoded)) links.Add(m.Value);
        return decoded;
    }

    /// <summary>Design 28, R13: host names, distinct, at most five.</summary>
    public static IReadOnlyList<string> HostsOf(IEnumerable<string> links) =>
        links.Select(WebReader.HostOf).Where(h => h.Length > 0).Distinct(StringComparer.Ordinal).Take(5).ToList();

    /// <remarks>
    /// Design 26, R9: <c>Anchors</c> are the chosen HTML part's links (<see cref="AnchorsOf"/>); a text/plain body has none.
    /// Design 55, R18: <paramref name="htmls"/> gets every HTML part as it was written, the plain part chosen or not.
    /// </remarks>
    private static (string Text, bool Html, IReadOnlyList<(string Url, int At)> Anchors) ExtractText(
        string headers, string body, int depth, List<string> attachments, List<string> links, List<string> htmls)
    {
        if (depth > 4) return (string.Empty, false, []);
        var type = Header(headers, "Content-Type") ?? "text/plain";

        if (type.Contains("multipart", StringComparison.OrdinalIgnoreCase))
        {
            var boundary = Regex.Match(type, @"boundary=""?(?<b>[^"";]+)""?", RegexOptions.IgnoreCase);
            if (!boundary.Success) return (string.Empty, false, []);
            var separator = "--" + boundary.Groups["b"].Value.Trim();
            string? plain = null;
            string? html = null;
            IReadOnlyList<(string Url, int At)> anchors = [];
            foreach (var part in body.Split(separator).Skip(1))
            {
                if (part.StartsWith("--", StringComparison.Ordinal)) break;
                var trimmed = part.TrimStart('\n', '\r', ' ', '\t');
                var end = trimmed.IndexOf("\n\n", StringComparison.Ordinal);
                var partHeaders = end < 0 ? trimmed : trimmed[..end];
                var partBody = end < 0 ? string.Empty : trimmed[(end + 2)..];
                if (AttachmentName(partHeaders) is { } name)
                {
                    attachments.Add(name);
                    continue;
                }

                var partType = Header(partHeaders, "Content-Type") ?? "text/plain";
                if (partType.Contains("multipart", StringComparison.OrdinalIgnoreCase))
                {
                    var (nested, nestedHtml, nestedAnchors) = ExtractText(partHeaders, partBody, depth + 1, attachments, links, htmls);
                    if (nested.Length > 0)
                    {
                        if (nestedHtml)
                        {
                            if (html is null) (html, anchors) = (nested, nestedAnchors);
                        }
                        else plain ??= nested;
                    }
                    continue;
                }

                if (partType.Contains("text/plain", StringComparison.OrdinalIgnoreCase))
                    plain ??= PlainText(Links(DecodeTransfer(partHeaders, partBody), links));
                else if (partType.Contains("text/html", StringComparison.OrdinalIgnoreCase) && html is null)
                {
                    var decoded = Links(DecodeTransfer(partHeaders, partBody), links);
                    htmls.Add(decoded);
                    (html, anchors) = (HtmlToText(decoded), AnchorsOf(decoded));
                }
            }

            return plain is not null ? (plain, false, []) : html is not null ? (html, true, anchors) : (string.Empty, false, []);
        }

        if (AttachmentName(headers) is { } single)
        {
            attachments.Add(single);
            return (string.Empty, false, []);
        }

        if (type.Contains("text/html", StringComparison.OrdinalIgnoreCase))
        {
            var decoded = Links(DecodeTransfer(headers, body), links);
            htmls.Add(decoded);
            return (HtmlToText(decoded), true, AnchorsOf(decoded));
        }

        if (type.Contains("text/", StringComparison.OrdinalIgnoreCase)) return (PlainText(Links(DecodeTransfer(headers, body), links)), false, []);
        return (string.Empty, false, []); // a single part that is not text has no body
    }

    /// <summary>R12: Content-Disposition filename, else Content-Type name; inline parts with a Content-ID are not attachments.</summary>
    private static string? AttachmentName(string headers)
    {
        var disposition = Header(headers, "Content-Disposition") ?? string.Empty;
        var type = Header(headers, "Content-Type") ?? string.Empty;
        if (disposition.StartsWith("inline", StringComparison.OrdinalIgnoreCase) && Header(headers, "Content-ID") is not null) return null;
        var name = Parameter(disposition, "filename") ?? Parameter(type, "name");
        if (name is null)
        {
            if (!disposition.StartsWith("attachment", StringComparison.OrdinalIgnoreCase)) return null;
            name = string.Empty;
        }
        name = Tidy(DecodeHeader(name)).Replace('\n', ' ').Trim();
        return name.Length == 0 ? "(attachment)" : name;
    }

    internal static string? Parameter(string header, string name)
    {
        // RFC 2231: filename*=utf-8''%E4%B8%AD.pdf
        var star = Regex.Match(header, $@"\b{name}\*=(?<v>[^;]+)", RegexOptions.IgnoreCase);
        if (star.Success)
        {
            var v = star.Groups["v"].Value.Trim().Trim('"');
            var quote = v.IndexOf("''", StringComparison.Ordinal);
            var charset = quote > 0 ? v[..quote] : null;
            var encoded = quote >= 0 ? v[(quote + 2)..] : v;
            try { return Decode(System.Web.HttpUtility.UrlDecodeToBytes(encoded), charset); }
            catch { return Uri.UnescapeDataString(encoded); }
        }
        var plain = Regex.Match(header, $@"\b{name}=(?:""(?<q>[^""]*)""|(?<v>[^;]+))", RegexOptions.IgnoreCase);
        if (!plain.Success) return null;
        return plain.Groups["q"].Success ? plain.Groups["q"].Value : plain.Groups["v"].Value.Trim();
    }

    private static string DecodeTransfer(string headers, string body)
    {
        var encoding = (Header(headers, "Content-Transfer-Encoding") ?? string.Empty).ToLowerInvariant();
        var charset = Parameter(Header(headers, "Content-Type") ?? string.Empty, "charset");
        if (encoding.Contains("base64"))
        {
            try
            {
                var cleaned = Regex.Replace(body, @"[^A-Za-z0-9+/=]", "");
                return Decode(Convert.FromBase64String(cleaned + new string('=', (4 - cleaned.Length % 4) % 4)), charset);
            }
            catch
            {
                return body;
            }
        }

        if (encoding.Contains("quoted-printable"))
            return Decode(QBytes(Regex.Replace(body, @"=\r?\n", "")), charset);
        return body;
    }

    private static string PlainText(string text)
    {
        text = text.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"[ \t]+\n", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }

    /// <summary>Design 26, R9: an &lt;a&gt; start tag, spanning exactly what the tag removal in <see cref="HtmlToText"/> takes away.</summary>
    private static readonly Regex AnchorTag = new(@"<a\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex Href = new(@"\bhref\s*=\s*(?:""(?<u>[^""]*)""|'(?<u>[^']*)'|(?<u>[^\s""'>]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const char MarkOpen = '\uE000', MarkClose = '\uE001';

    /// <summary>A character that turning HTML into text and tidying never adds, drops or changes: not white space, control or format.</summary>
    private static bool Kept(char c) =>
        !char.IsWhiteSpace(c) && !char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format;

    /// <summary>
    /// Design 26, R9: the http(s) addresses of a part's &lt;a href&gt; tags, each with where its words start in the text
    /// <see cref="HtmlToText"/> makes of the part: the number of <see cref="Kept"/> characters before them. The text itself is made
    /// by <see cref="HtmlToText"/> alone, so the body stays as it was. Anything else in href (mailto:, a relative path) is left out.
    /// </summary>
    public static IReadOnlyList<(string Url, int At)> AnchorsOf(string html)
    {
        var urls = new List<string?>();
        var text = (html ?? string.Empty).Replace("\r\n", "\n");
        text = Regex.Replace(text, @"<!--.*?-->", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"<(head|script|style)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = AnchorTag.Replace(text, m =>
        {
            var href = Href.Match(m.Value);
            urls.Add(href.Success ? MeetingLinks.Valid(System.Net.WebUtility.HtmlDecode(href.Groups["u"].Value))?.AbsoluteUri : null);
            return $"{MarkOpen}{urls.Count - 1}{MarkClose}";
        });
        if (urls.All(u => u is null)) return [];

        // the other tags go as in HtmlToText; what it turns into spaces and line breaks does not change the count
        text = System.Net.WebUtility.HtmlDecode(Regex.Replace(text, @"<[^>]+>", ""));
        var found = new List<(string, int)>();
        var kept = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == MarkOpen)
            {
                var close = text.IndexOf(MarkClose, i + 1);
                if (close > i + 1 && int.TryParse(text.AsSpan(i + 1, close - i - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n < urls.Count)
                {
                    if (urls[n] is { } url) found.Add((url, kept));
                    i = close;
                    continue;
                }
            }

            if (Kept(text[i])) kept++;
        }

        return found;
    }

    /// <summary>Design 26, R9: the 0-based line of the body that holds its <paramref name="at"/>-th <see cref="Kept"/> character; -1 past the end.</summary>
    private static int LineAt(string body, int at)
    {
        var kept = 0;
        var line = 0;
        foreach (var c in body)
        {
            if (Kept(c))
            {
                if (kept == at) return line;
                kept++;
            }
            else if (c == '\n') line++;
        }

        return -1;
    }

    /// <summary>R11: head, script, style and comments out; block ends become line breaks; links keep their words only.</summary>
    public static string HtmlToText(string html)
    {
        var text = html.Replace("\r\n", "\n");
        text = Regex.Replace(text, @"<!--.*?-->", " ", RegexOptions.Singleline);
        text = Regex.Replace(text, @"<(head|script|style)\b[^>]*>.*?</\1\s*>", " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = Regex.Replace(text, @"\s*\n\s*", " ");
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</(p|div|tr|li|h[1-6])\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</(td|th)\s*>", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<[^>]+>", "");
        text = System.Net.WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @" *\n *", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }
}
