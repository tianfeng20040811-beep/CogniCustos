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
            var encoding = EncodingOf(ContentType);
            return encoding.GetString(Bytes);
        }
    }

    public long Length => Bytes.Length;

    public string Preview(int max = 160) =>
        Text.Length <= max ? Text : Text[..Math.Max(0, max)] + "…";

    private static Encoding EncodingOf(string contentType)
    {
        var marker = contentType.IndexOf("charset=", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            var name = contentType[(marker + "charset=".Length)..].Trim().Trim('"', '\'', ';', ' ');
            try { return Encoding.GetEncoding(name); } catch { /* unknown charset: fall through */ }
        }

        return Encoding.UTF8;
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

    public async Task<PortalResponse> GetAsync(Uri url, string? cookieHeader,
        long maxBytes = DefaultMaxBytes, CancellationToken ct = default)
    {
        // no automatic redirects and no cookie jar: the only cookie sent is the one this hop was
        // given, and a redirect is reported rather than silently followed to another host
        using var http = _handler is null
            ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            : new HttpClient(_handler, disposeHandler: false);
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
                    PromptLanguage.L("转到 " + target, "Redirects to " + target), target.ToString());
            }

            if (status is 401 or 403)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.NeedsLogin,
                    PromptLanguage.L("服务器拒绝访问（HTTP " + status + "）：登录可能已经过期。",
                        "Access refused (HTTP " + status + "): the session may have expired."));

            if (!response.IsSuccessStatusCode)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.HttpError,
                    PromptLanguage.L("服务器返回 HTTP " + status + "（" + response.ReasonPhrase + "）",
                        "The server returned HTTP " + status + " (" + response.ReasonPhrase + ")"));

            var declared = response.Content.Headers.ContentLength;
            if (declared is { } length && length > maxBytes)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.Failed,
                    PromptLanguage.L($"响应太大（{length} 字节），上限 {maxBytes} 字节。",
                        $"The response is too large ({length} bytes); the limit is {maxBytes} bytes."));

            var bytes = await ReadCappedAsync(response, maxBytes, ct).ConfigureAwait(false);
            if (bytes is null)
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.Failed,
                    PromptLanguage.L($"响应超过上限（{maxBytes} 字节），已停止读取。",
                        $"The response went past the limit ({maxBytes} bytes); reading stopped."));

            var fileName = FileNameOf(response);
            var page = new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, fileName, bytes,
                WebVerdict.Read, mediaType);

            // a sign-in form served with 200 is still a sign-in wall, not course material
            if (page.IsHtml && HttpWebFetcher.LooksLikeLogin(finalUrl.ToString(), HttpWebFetcher.ReadableText(page.Html)))
            {
                return new PortalResponse(finalUrl.ToString(), finalUrl.Host, status, mediaType, null, [],
                    WebVerdict.NeedsLogin,
                    PromptLanguage.L("这一页是登录页（" + finalUrl.Host + "）：登录可能已经过期。",
                        "This is a sign-in page (" + finalUrl.Host + "): the session may have expired."));
            }

            return page;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new PortalResponse(url.ToString(), url.Host, 0, string.Empty, null, [],
                WebVerdict.Failed, PromptLanguage.L("抓取失败：", "Fetch failed: ") + ex.Message);
        }
    }

    /// <summary>Reads the body up to the cap; null when the body went past it.</summary>
    private static async Task<byte[]?> ReadCappedAsync(HttpResponseMessage response, long maxBytes, CancellationToken ct)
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
        if (extended.Name is not null && extended.Value is { } value)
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
/// </summary>
public sealed class PortalReader
{
    public const int MaxRedirects = 5;

    private readonly PortalFetcher _fetcher;
    private readonly Func<IReadOnlyList<string>> _allowedDomains;
    private readonly PortalSession _session;

    public PortalReader(PortalFetcher fetcher, Func<IReadOnlyList<string>> allowedDomains, PortalSession session)
    {
        _fetcher = fetcher;
        _allowedDomains = allowedDomains;
        _session = session;
    }

    public bool IsAllowed(string url)
    {
        var host = WebReader.HostOf(url);
        return host.Length > 0 && _allowedDomains().Any(d => WebReader.DomainAllows(d, host));
    }

    /// <summary>A page (HTML expected) or a file (bytes), following allowed redirects one hop at a time.</summary>
    public async Task<PortalResponse> ReadAsync(string url, long maxBytes = PortalFetcher.DefaultMaxBytes,
        CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return Failed(url ?? string.Empty, PromptLanguage.L("不是 http(s) 网址。", "Not an http(s) address."));

        if (!IsAllowed(url))
            return Failed(url, PromptLanguage.L(
                "域名 " + uri.Host + " 还没有被允许读取：先在设置里允许这个门户站点。",
                "The domain " + uri.Host + " is not allowed yet: allow the portal site in Settings first."));

        var current = uri;
        for (var hop = 0; ; hop++)
        {
            var page = await _fetcher.GetAsync(current, _session.HeaderFor(current), maxBytes, ct).ConfigureAwait(false);
            if (page.Verdict != WebVerdict.Redirect) return page;

            if (hop >= MaxRedirects)
                return Failed(current.ToString(), PromptLanguage.L(
                    $"重定向超过 {MaxRedirects} 次，停止读取。", $"More than {MaxRedirects} redirects; stopped reading."));

            if (!Uri.TryCreate(page.RedirectTo, UriKind.Absolute, out var next) ||
                (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps))
                return Failed(current.ToString(), PromptLanguage.L(
                    "重定向到了无法读取的地址。", "Redirected to an address that cannot be read."));

            if (current.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
                return Failed(current.ToString(), PromptLanguage.L(
                    "不从 https 转到不加密的 http，停止读取。", "Will not go from https to unencrypted http; stopped reading."));

            if (!IsAllowed(next.ToString()))
                return HttpWebFetcher.IsLoginAddress(next)
                    ? new PortalResponse(next.ToString(), next.Host, 0, string.Empty, null, [], WebVerdict.NeedsLogin,
                        PromptLanguage.L("登录已经过期：门户把请求转到了登录页，会话没有发到那个地址。",
                            "The session expired: the portal redirected to a sign-in page, and the session was not sent there."))
                    : Failed(next.ToString(), PromptLanguage.L(
                        "这一页转到了没有允许的网站 " + next.Host + "：没有继续读，也没有把会话发过去。",
                        "This page redirects to " + next.Host + ", which is not allowed: it was not read, and the session was not sent there."));

            current = next;
        }
    }

    private static PortalResponse Failed(string url, string detail) =>
        new(url, WebReader.HostOf(url), 0, string.Empty, null, [], WebVerdict.Failed, detail);
}
