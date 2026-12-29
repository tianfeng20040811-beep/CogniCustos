using System.Net;
using System.Text;

namespace CogniCustos.Core;

/// <summary>
/// One answer from the portal: the body (already capped), the verdict the caller branches on, and
/// the file name when the server sent one. <see cref="Html"/> is only filled for HTML responses.
/// </summary>
public sealed record PortalResponse(
    string Url,
    string Host,
    int Status,
    string ContentType,
    string? FileName,
    byte[] Bytes,
    WebVerdict Verdict,
    string Detail,
    string? RedirectTo = null)
{
    public bool Ok => Verdict == WebVerdict.Read;

    /// <summary>What went wrong, as a value the read row and the log can store; None when the page or file was read.</summary>
    public PortalFetchProblem Problem { get; init; }

    public bool IsHtml => ContentType.Contains("html", StringComparison.OrdinalIgnoreCase)
                          || (ContentType.Length == 0 && Bytes.Length > 0 && Bytes[0] == '<');

    /// <summary>The HTML as text (empty for a non-HTML response).</summary>
    public string Html => IsHtml ? Text : string.Empty;

    /// <summary>The body decoded as text, using the charset the server declared.</summary>
    public string Text
    {
        get
        {
            if (Bytes.Length == 0) return string.Empty;
            return TextBytes.Decode(Bytes, CharsetOf(ContentType));
        }
    }

    public long Length => Bytes.Length;

    public string Preview(int max = 160) =>
        Text.Length <= max ? Text : Text[..Math.Max(0, max)] + "…";

    private static string? CharsetOf(string contentType)
    {
        var marker = contentType.IndexOf("charset=", StringComparison.OrdinalIgnoreCase);
        return marker < 0 ? null : contentType[(marker + "charset=".Length)..].Split(';')[0];
    }
}

/// <summary>
/// One HTTP hop against a portal page or file, with the session cookie attached by the caller. It
/// never follows redirects itself: <see cref="PortalReader"/> checks every hop against the allow-list
/// and picks that hop's own cookies (the same rule the app's <see cref="HttpWebFetcher"/> follows).
/// </summary>
public sealed class PortalFetcher
{
    /// <summary>16 MiB: a course planner PDF fits; a mislabelled video does not.</summary>
    public const long DefaultMaxBytes = 16L * 1024 * 1024;

    private readonly HttpMessageHandler? _handler;
    private readonly TimeSpan _timeout;

    public PortalFetcher(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _handler = handler;
        _timeout = timeout ?? TimeSpan.FromSeconds(30);
    }

    /// <param name="received">Bytes of the body read so far, reported while it is read.</param>
    public async Task<PortalResponse> GetAsync(Uri url, string? cookieHeader,
        long maxBytes = DefaultMaxBytes, CancellationToken ct = default, IProgress<long>? received = null)
    {
        // no automatic redirects and no cookie jar: the only cookie sent is the one this hop was
        // given, and a redirect is reported rather than silently followed to another host
        using var http = _handler is null
            ? new HttpClient(NetworkContacts.Counting(NetworkContacts.Portal, new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }))
            : new HttpClient(NetworkContacts.Counting(NetworkContacts.Portal, _handler), disposeHandler: false);
        http.Timeout = _timeout;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CogniCustos/1.0 (read-only; +https://example.invalid)");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(cookieHeader))
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);

            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            var finalUrl = response.RequestMessage?.RequestUri ?? url;
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            var status = (int)response.StatusCode;

            if (status is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var target = location.IsAbsoluteUri ? location : new Uri(finalUrl, location);
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.Redirect,
                    PromptLanguage.L("转到 " + target, "Redirects to " + target, "Dialihkan ke " + target), target.ToString());
            }

            if (status is 401 or 403)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.NeedsLogin,
                    PromptLanguage.L("服务器拒绝访问（HTTP " + status + "）：登录可能已经过期。",
                        "Access refused (HTTP " + status + "): the session may have expired.", "Akses ditolak (HTTP " + status + "): sesi log masuk mungkin telah tamat tempoh."))
                { Problem = PortalFetchProblem.NeedsLogin };

            if (!response.IsSuccessStatusCode)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.HttpError,
                    PromptLanguage.L("服务器返回 HTTP " + status + "（" + response.ReasonPhrase + "）",
                        "The server returned HTTP " + status + " (" + response.ReasonPhrase + ")",
                        "Pelayan membalas HTTP " + status + " (" + response.ReasonPhrase + ")"))
                { Problem = status is 404 or 410 ? PortalFetchProblem.NotFound : PortalFetchProblem.HttpError };

            var declared = response.Content.Headers.ContentLength;
            if (declared is { } length && length > maxBytes)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.Failed,
                    PromptLanguage.L($"响应太大（{length} 字节），上限 {maxBytes} 字节。",
                        $"The response is too large ({length} bytes); the limit is {maxBytes} bytes.",
                        $"Respons terlalu besar ({length} bait); hadnya {maxBytes} bait."))
                { Problem = PortalFetchProblem.TooLarge };

            var bytes = await ReadCappedAsync(response, maxBytes, ct, received).ConfigureAwait(false);
            if (bytes is null)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.Failed,
                    PromptLanguage.L($"响应超过上限（{maxBytes} 字节），已停止读取。",
                        $"The response went past the limit ({maxBytes} bytes); reading stopped.",
                        $"Respons melebihi had ({maxBytes} bait); bacaan dihentikan."))
                { Problem = PortalFetchProblem.TooLarge };

            var fileName = FileNameOf(response);
            var page = new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, fileName, bytes,
                WebVerdict.Read, mediaType);

            // a sign-in form served with 200 is still a sign-in wall, not course material
            if (page.IsHtml && HttpWebFetcher.LooksLikeLogin(finalUrl.ToString(), HttpWebFetcher.ReadableText(page.Html)))
            {
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.NeedsLogin,
                    PromptLanguage.L("这一页是登录页（" + finalUrl.Host + "）：登录可能已经过期。",
                        "This is a sign-in page (" + finalUrl.Host + "): the session may have expired.",
                        "Ini ialah halaman log masuk (" + finalUrl.Host + "): sesi log masuk mungkin telah tamat tempoh."))
                { Problem = PortalFetchProblem.NeedsLogin };
            }

            return page;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // the message stays in Detail for the command line; the app only sees the problem value
            return new PortalResponse(url.ToString(), url.Host, 0, string.Empty, null, [],
                WebVerdict.Failed, PromptLanguage.L("读取失败：", "Reading failed: ") + ex.Message)
            {
                Problem = ex is TaskCanceledException or TimeoutException
                    ? PortalFetchProblem.Timeout
                    : PortalFetchProblem.Unreachable
            };
        }
    }

    /// <summary>Reads the body up to the cap; null when the body went past it.</summary>
    private static async Task<byte[]?> ReadCappedAsync(HttpResponseMessage response, long maxBytes, CancellationToken ct,
        IProgress<long>? received = null)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, ct).ConfigureAwait(false);
            if (read == 0) break;
            if (buffer.Length + read > maxBytes) return null;
            buffer.Write(chunk, 0, read);
            received?.Report(buffer.Length);
        }

        return buffer.ToArray();
    }

    /// <summary>What the server says the file is called: RFC 5987 <c>filename*</c> first, then plain <c>filename</c>.</summary>
    private static string? FileNameOf(HttpResponseMessage response)
    {
        var disposition = response.Content.Headers.ContentDisposition;
        if (disposition is null) return null;

        var extended = disposition.Parameters.FirstOrDefault(p =>
            p.Name.Equals("filename*", StringComparison.OrdinalIgnoreCase));
        if (extended is { Name: not null, Value: { } value })
        {
            var decoded = Uri.UnescapeDataString(value.Trim('"'));
            var quote = decoded.IndexOf("''", StringComparison.Ordinal);
            return quote >= 0 ? decoded[(quote + 2)..] : decoded;
        }

        var plain = disposition.FileName?.Trim('"');
        return string.IsNullOrWhiteSpace(plain) ? null : plain;
    }
}

/// <summary>
/// The gate in front of the portal fetcher: nothing outside the allow-list is requested, every hop
/// is checked, and each hop gets only its own host's cookies. Copies the app's web-reading rules
/// rather than replacing them, because the portal needs the raw HTML and files, not readable text.
///
/// Every hop takes one turn of the shared <see cref="PortalThrottle"/> and is reported to the log as one
/// record; a refusal made before anything is sent is reported too, with status 0. A record holds the
/// host, the path with its query values masked, the status, the result and the size: never the page.
/// </summary>
public sealed class PortalReader
{
    public const int MaxRedirects = 5;

    private readonly PortalFetcher _fetcher;
    private readonly Func<IReadOnlyList<string>> _allowedDomains;
    private readonly PortalSession _session;

    /// <param name="throttle">Shared across reads and downloads; every hop takes one turn (null: no spacing).</param>
    /// <param name="log">Receives one record per hop and per refusal made before a request; never page content.</param>
    /// <param name="action">The log's action for this reader's requests: "read" or "download".</param>
    public PortalReader(PortalFetcher fetcher, Func<IReadOnlyList<string>> allowedDomains, PortalSession session,
        PortalThrottle? throttle = null, Action<PortalRequestRecord>? log = null, string action = "read")
    {
        _fetcher = fetcher;
        _allowedDomains = allowedDomains;
        _session = session;
        Throttle = throttle;
        Log = log;
        LogAction = action;
    }

    /// <summary>Requests this reader has sent, redirect hops included (a refusal sends none).</summary>
    public int RequestsSent { get; private set; }

    /// <summary>
    /// When set, no request is sent once <see cref="RequestsSent"/> has reached it: the next hop is refused
    /// (status 0), so a redirect chain cannot carry a read past its ceiling.
    /// </summary>
    public int? RequestLimit { get; set; }

    /// <summary>The time a log record carries; defaults to <see cref="DateTimeOffset.Now"/>.</summary>
    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.Now;

    private PortalThrottle? Throttle { get; }

    private Action<PortalRequestRecord>? Log { get; }

    private string LogAction { get; }

    public bool IsAllowed(string url)
    {
        var host = WebReader.HostOf(url);
        return host.Length > 0 && _allowedDomains().Any(d => WebReader.DomainAllows(d, host));
    }

    /// <summary>A page (HTML expected) or a file (bytes), following allowed redirects one hop at a time.</summary>
    /// <param name="received">Bytes of the current hop's body read so far.</param>
    public async Task<PortalResponse> ReadAsync(string url, long maxBytes = PortalFetcher.DefaultMaxBytes,
        CancellationToken ct = default, IProgress<long>? received = null)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return Refused(url ?? string.Empty, null, PortalFetchProblem.BadAddress, "failed",
                PromptLanguage.L("不是 http(s) 网址。", "Not an http(s) address."));

        if (!IsAllowed(url))
            return Refused(url, uri, PortalFetchProblem.NotAllowed, "not-allowed", PromptLanguage.L(
                "域名 " + uri.Host + " 还没有被允许读取：先在设置里允许这个门户站点。",
                "The domain " + uri.Host + " is not allowed yet: allow the portal site in Settings first.",
                "Domain " + uri.Host + " belum dibenarkan: benarkan laman portal dalam Tetapan dahulu."));

        var current = uri;
        for (var hop = 0; ; hop++)
        {
            if (RequestLimit is { } limit && RequestsSent >= limit)
                return Refused(current.ToString(), current, PortalFetchProblem.RequestLimit, "not-allowed", PromptLanguage.L(
                    $"这次读取已经发了 {RequestsSent} 个请求，到了上限，停止读取。",
                    $"This read has sent {RequestsSent} requests, its ceiling; stopped reading.",
                    $"Bacaan ini telah menghantar {RequestsSent} permintaan, iaitu had maksimum; bacaan dihentikan."));

            var page = await SendAsync(current, maxBytes, ct, received).ConfigureAwait(false);
            if (page.Verdict != WebVerdict.Redirect) return page;

            var parsed = Uri.TryCreate(page.RedirectTo, UriKind.Absolute, out var next);

            if (hop >= MaxRedirects)
                return Refused(current.ToString(), parsed ? next : current, PortalFetchProblem.TooManyRedirects, "failed",
                    PromptLanguage.L($"重定向超过 {MaxRedirects} 次，停止读取。", $"More than {MaxRedirects} redirects; stopped reading.", $"Lebih daripada {MaxRedirects} pengalihan; bacaan dihentikan."));

            if (!parsed || next is null || (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps))
                return Refused(current.ToString(), parsed ? next : null, PortalFetchProblem.BadAddress, "failed", PromptLanguage.L(
                    "重定向到了无法读取的地址。", "Redirected to an address that cannot be read."));

            if (current.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
                return Refused(current.ToString(), next, PortalFetchProblem.InsecureRedirect, "not-allowed", PromptLanguage.L(
                    "不从 https 转到不加密的 http，停止读取。", "Will not go from https to unencrypted http; stopped reading."));

            if (!IsAllowed(next.ToString()))
            {
                if (HttpWebFetcher.IsLoginAddress(next))
                {
                    Record(next, 0, "needs-login", 0, null);
                    return new PortalResponse(next.ToString(), next.Host, 0, string.Empty, null, [], WebVerdict.NeedsLogin,
                        PromptLanguage.L("登录已经过期：门户把请求转到了登录页，会话没有发到那个地址。",
                            "The session expired: the portal redirected to a sign-in page, and the session was not sent there."))
                    { Problem = PortalFetchProblem.NeedsLogin };
                }

                return Refused(next.ToString(), next, PortalFetchProblem.NotAllowed, "not-allowed", PromptLanguage.L(
                    "这一页转到了没有允许的网站 " + next.Host + "：没有继续读，也没有把会话发过去。",
                    "This page redirects to " + next.Host + ", which is not allowed: it was not read, and the session was not sent there.",
                    "Halaman ini dialihkan ke " + next.Host + ", yang tidak dibenarkan: laman itu tidak dibaca, dan sesi log masuk tidak dihantar ke sana."));
            }

            current = next;
        }
    }

    /// <summary>One hop: wait for the turn, send, record. A cancel while waiting sends nothing; a cancel in flight is recorded.</summary>
    private async Task<PortalResponse> SendAsync(Uri url, long maxBytes, CancellationToken ct, IProgress<long>? received)
    {
        var lease = Throttle is null ? null : await Throttle.TurnAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();   // nothing sent yet, so nothing to record

            var at = Clock();
            RequestsSent++;
            PortalResponse page;
            try
            {
                page = await _fetcher.GetAsync(url, _session.HeaderFor(url), maxBytes, ct, received).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Record(url, 0, "cancelled", 0, null, at);
                throw;
            }

            Record(url, page.Status, ResultOf(page), page.Length, FileNameFor(page), at);
            return page;
        }
        finally
        {
            if (lease is not null) await lease.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The log's result word for a hop that was sent.</summary>
    public static string ResultOf(PortalResponse page) => page.Verdict switch
    {
        WebVerdict.Read => "ok",
        WebVerdict.Redirect => "redirect",
        _ => page.Problem switch
        {
            PortalFetchProblem.NeedsLogin => "needs-login",
            PortalFetchProblem.HttpError or PortalFetchProblem.NotFound => "http-error",
            PortalFetchProblem.TooLarge => "too-large",
            PortalFetchProblem.NotAllowed or PortalFetchProblem.InsecureRedirect or PortalFetchProblem.RequestLimit => "not-allowed",
            PortalFetchProblem.Unreachable or PortalFetchProblem.Timeout => "unreachable",
            PortalFetchProblem.Cancelled => "cancelled",
            _ => page.Verdict == WebVerdict.NeedsLogin ? "needs-login" : "failed",
        },
    };

    /// <summary>A download names its file; a page names nothing.</summary>
    private string? FileNameFor(PortalResponse page)
    {
        if (page.FileName is { Length: > 0 } named) return named;
        if (LogAction != "download" || !page.Ok || page.IsHtml) return null;
        return PortalLinks.FileNameFor(page, "portal");
    }

    /// <summary>A refusal: nothing was sent to <paramref name="target"/> (null when it is not even an address), one record with status 0.</summary>
    private PortalResponse Refused(string url, Uri? target, PortalFetchProblem problem, string result, string detail)
    {
        if (target is not null) Record(target, 0, result, 0, null);
        else Record(url, 0, result);
        return new PortalResponse(url, WebReader.HostOf(url), 0, string.Empty, null, [], WebVerdict.Failed, detail)
        {
            Problem = problem
        };
    }

    private void Record(Uri url, int status, string result, long bytes, string? fileName, DateTimeOffset? at = null) =>
        Log?.Invoke(new PortalRequestRecord(at ?? Clock(), LogAction, url.Host.ToLowerInvariant(), PortalDisplay.MaskedPath(url),
            fileName, status, result, bytes));

    /// <summary>A refusal of something that is not even an address: the host as far as it can be read, no path.</summary>
    private void Record(string url, int status, string result) =>
        Log?.Invoke(new PortalRequestRecord(Clock(), LogAction, WebReader.HostOf(url), string.Empty, null, status, result, 0));
}
