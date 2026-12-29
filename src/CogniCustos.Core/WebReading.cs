using System.Net;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>What a read actually produced. "Blocked" and "NeedsLogin" are verdicts, not failures.</summary>
public enum WebVerdict
{
    /// <summary>Real text came back.</summary>
    Read,

    /// <summary>The domain is not on the person's allow-list, so nothing was fetched at all.</summary>
    NotAllowed,

    /// <summary>The page is a sign-in form (or redirected into one): no article text exists behind it.</summary>
    NeedsLogin,

    /// <summary>Fetched fine, but there is no readable body (a JS-only shell, an empty page).</summary>
    NoText,

    /// <summary>Not an HTML page (a PDF, an image, a JSON API).</summary>
    NotHtml,

    /// <summary>The server said no.</summary>
    HttpError,

    /// <summary>The request itself failed (DNS, TLS, timeout).</summary>
    Failed,

    /// <summary>
    /// The server answered with a redirect. Only the fetcher returns this: <see cref="WebReader"/>
    /// decides hop by hop whether to follow, so its callers never see it.
    /// </summary>
    Redirect
}

/// <summary>One fetched page, with the verdict the caller should branch on instead of guessing.</summary>
public sealed record WebPage(
    string Url,
    string Host,
    int Status,
    string ContentType,
    string Title,
    string Text,
    WebVerdict Verdict,
    string Detail,
    string? RedirectTo = null)
{
    public bool Ok => Verdict == WebVerdict.Read;

    /// <summary>Enough text to show in a status line without drowning it.</summary>
    public string Preview(int max = 160) =>
        Text.Length <= max ? Text : Text[..Math.Max(0, max)] + "…";
}

/// <summary>
/// Everything that can turn a URL into text. A fetcher reads one address and does not follow
/// redirects: it reports them, and <see cref="WebReader"/> checks every hop against the allow-list
/// and picks that hop's session, so a session never travels to a host it does not belong to.
/// </summary>
public interface IWebFetcher
{
    Task<WebPage> GetAsync(Uri url, string? cookieHeader, CancellationToken ct = default);
}

/// <summary>
/// Read-only HTTP: GET only, no forms, no writes. It decides what the response *is* — an article,
/// a sign-in wall, a JS shell — because a reader that stores a login page as "the notes" is worse
/// than one that says "this needs a login".
/// </summary>
public sealed class HttpWebFetcher : IWebFetcher
{
    /// <summary>How a sign-in page announces itself in its own text.</summary>
    private static readonly string[] LoginMarkers =
    [
        "sign in", "log in", "login", "signin", "password", "authenticate",
        "统一身份认证", "登录", "登入", "账号密码"
    ];

    /// <summary>Paths that only exist to ask for credentials.</summary>
    private static readonly string[] LoginPaths =
    [
        "/login", "/signin", "/sign-in", "/auth", "/sso", "/cas", "/adfs", "/oauth", "/saml"
    ];

    private readonly HttpMessageHandler? _handler;
    private readonly TimeSpan _timeout;

    public HttpWebFetcher(HttpMessageHandler? handler = null, TimeSpan? timeout = null)
    {
        _handler = handler;
        _timeout = timeout ?? TimeSpan.FromSeconds(20);
    }

    public async Task<WebPage> GetAsync(Uri url, string? cookieHeader, CancellationToken ct = default)
    {
        // No automatic redirects: .NET would follow them with the hand-set Cookie header still on the
        // request, to any host (found 11-29 with a loopback server: the session reached a second host).
        // No cookie jar either: the only cookie sent is the one this request was given.
        using var http = _handler is null
            ? new HttpClient(NetworkContacts.Counting(NetworkContacts.Web, new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }))
            : new HttpClient(NetworkContacts.Counting(NetworkContacts.Web, _handler), disposeHandler: false);
        http.Timeout = _timeout;
        http.DefaultRequestHeaders.UserAgent.ParseAdd("CogniCustos/1.0 (read-only; +https://example.invalid)");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(cookieHeader))
                request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);

            using var response = await http
                .SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
                .ConfigureAwait(false);

            var finalUrl = response.RequestMessage?.RequestUri ?? url;
            var mediaType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;

            var status = (int)response.StatusCode;
            if (status is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                var target = location.IsAbsoluteUri ? location : new Uri(finalUrl, location);
                return new WebPage(finalUrl.ToString(), finalUrl.Host, status, mediaType,
                    string.Empty, string.Empty, WebVerdict.Redirect,
                    PromptLanguage.L("转到 " + target, "Redirects to " + target, "Dialihkan ke " + target), target.ToString());
            }

            // a sign-in wall can come with an error status (plan defect 27): 401 and 403 say so,
            // and other error pages are read to see whether they are a sign-in page
            if (status is 401 or 403)
                return new WebPage(finalUrl.ToString(), finalUrl.Host, status, mediaType,
                    string.Empty, string.Empty, WebVerdict.NeedsLogin,
                    PromptLanguage.L("服务器拒绝访问（HTTP " + status + "）：这一页可能需要登录，或者没有权限。",
                        "Access refused (HTTP " + status + "): the page may need a sign-in, or you may not have access.",
                        "Akses ditolak (HTTP " + status + "): halaman ini mungkin memerlukan log masuk, atau anda tidak mempunyai akses."));

            if (!response.IsSuccessStatusCode)
            {
                if (mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
                {
                    var errorText = ReadableText(await TextOf(response, ct).ConfigureAwait(false));
                    if (LooksLikeLogin(finalUrl, errorText))
                        return new WebPage(finalUrl.ToString(), finalUrl.Host, status, mediaType,
                            string.Empty, string.Empty, WebVerdict.NeedsLogin,
                            PromptLanguage.L("这一页是登录页（HTTP " + status + "）：需要登录后才能读到正文。",
                                "This is a sign-in page (HTTP " + status + "): the text can only be read after signing in.",
                                "Ini ialah halaman log masuk (HTTP " + status + "): teksnya hanya dapat dibaca selepas log masuk."));
                }

                return new WebPage(finalUrl.ToString(), finalUrl.Host, (int)response.StatusCode, mediaType,
                    string.Empty, string.Empty, WebVerdict.HttpError,
                    PromptLanguage.L("没读成：", "Not read: ") + PlainErrors.Status((int)response.StatusCode) + PromptLanguage.L("。", "."));
            }

            if (mediaType.Length > 0 && !mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                return new WebPage(finalUrl.ToString(), finalUrl.Host, (int)response.StatusCode, mediaType,
                    string.Empty, string.Empty, WebVerdict.NotHtml,
                    PromptLanguage.L("这不是 HTML 页面（" + mediaType + "）", "This is not an HTML page (" + mediaType + ")", "Ini bukan halaman HTML (" + mediaType + ")"));
            }

            var html = await TextOf(response, ct).ConfigureAwait(false);
            var title = TitleOf(html);
            var text = ReadableText(html);

            if (LooksLikeLogin(finalUrl, text))
            {
                return new WebPage(finalUrl.ToString(), finalUrl.Host, (int)response.StatusCode, mediaType,
                    title, string.Empty, WebVerdict.NeedsLogin,
                    PromptLanguage.L("这一页是登录页（" + Host(finalUrl) + "）：需要登录后才能读到正文。",
                        "This is a sign-in page (" + Host(finalUrl) + "): the text can only be read after signing in.",
                        "Ini ialah halaman log masuk (" + Host(finalUrl) + "): teksnya hanya dapat dibaca selepas log masuk."));
            }

            if (text.Length < 40)
            {
                return new WebPage(finalUrl.ToString(), finalUrl.Host, (int)response.StatusCode, mediaType,
                    title, text, WebVerdict.NoText,
                    PromptLanguage.L("这一页没有可读正文（可能整页由脚本画出来，或内容为空）。",
                        "This page has no readable text (it may be drawn entirely by scripts, or be empty)."));
            }

            return new WebPage(finalUrl.ToString(), finalUrl.Host, (int)response.StatusCode, mediaType,
                title, text, WebVerdict.Read, title);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new WebPage(url.ToString(), url.Host, 0, string.Empty, string.Empty, string.Empty,
                WebVerdict.Failed, PromptLanguage.L("没读成：", "Not read: ") + PlainErrors.Say(ex) + PromptLanguage.L("。", "."));
        }
    }

    /// <summary>The page's own character set: the header's, else the one its meta tag names (many Chinese school pages are GBK).</summary>
    private static async Task<string> TextOf(HttpResponseMessage response, CancellationToken ct) =>
        TextBytes.Decode(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false), response.Content.Headers.ContentType?.CharSet);

    private static string Host(Uri uri) => uri.Host;

    /// <summary>Title, else empty. Entities decoded, whitespace collapsed.</summary>
    public static string TitleOf(string html)
    {
        var match = Regex.Match(html, @"<title[^>]*>(?<t>.*?)</title>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        return match.Success ? Clean(match.Groups["t"].Value) : string.Empty;
    }

    /// <summary>
    /// The readable body: scripts and styles removed, tags stripped, entities decoded, whitespace
    /// collapsed. It is deliberately crude — a real article extractor would hide navigation, but
    /// it would also need a model to be reliable, and this has to work offline.
    /// </summary>
    public static string ReadableText(string html)
    {
        var withoutScripts = Regex.Replace(html, @"<(script|style|noscript)[^>]*>.*?</\1>",
            " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var withoutComments = Regex.Replace(withoutScripts, @"<!--.*?-->", " ", RegexOptions.Singleline);
        var text = Regex.Replace(withoutComments, @"<[^>]+>", " ");
        return Clean(text);
    }

    public static string Clean(string text) =>
        Regex.Replace(WebUtility.HtmlDecode(text ?? string.Empty), @"\s+", " ").Trim();

    /// <summary>The address itself is a sign-in page: its path is one that only exists to ask for credentials.</summary>
    public static bool IsLoginAddress(Uri url)
    {
        var path = url.AbsolutePath.ToLowerInvariant();
        return LoginPaths.Any(p => path.Contains(p, StringComparison.Ordinal));
    }

    /// <summary>
    /// A sign-in wall: the page ended on a login path, or it is short and talks about signing in.
    /// (A redirect to a sign-in page on another host is caught by <see cref="WebReader"/>, which does
    /// not follow it.)
    /// </summary>
    private static bool LooksLikeLogin(Uri finalUrl, string text)
    {
        if (IsLoginAddress(finalUrl)) return true;

        var head = text.Length <= 600 ? text : text[..600];
        var lowered = head.ToLowerInvariant();
        var mentionsLogin = LoginMarkers.Any(m => lowered.Contains(m, StringComparison.Ordinal));
        return mentionsLogin && text.Length < 600;
    }

    /// <summary>The same test for callers that only have the address as text (the portal reader).</summary>
    public static bool LooksLikeLogin(string url, string text) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && LooksLikeLogin(uri, text);
}

/// <summary>
/// The gate in front of the fetcher: nothing is fetched from a domain the person has not allowed,
/// and the reason is a verdict rather than an exception. This mirrors how the cookie plugin on
/// this machine behaves — a new site is not read until it is explicitly approved.
/// </summary>
public sealed class WebReader
{
    private readonly IWebFetcher _fetcher;
    private readonly Func<IReadOnlyList<string>> _allowedDomains;
    private readonly Func<string, string?> _cookieFor;

    /// <summary>Design 39, Z1 (R2): the read record, fetched when a request is made (it may come later than the reader).</summary>
    private readonly Func<PortalReadLog?> _log;

    public WebReader(IWebFetcher fetcher, Func<IReadOnlyList<string>> allowedDomains,
        Func<string, string?>? cookieFor = null, Func<PortalReadLog?>? log = null)
    {
        _fetcher = fetcher;
        _allowedDomains = allowedDomains;
        _cookieFor = cookieFor ?? (_ => null);
        _log = log ?? (() => null);
    }

    /// <summary>One row per request (R2): action web-read, host and the masked path for an http(s) address, never content.</summary>
    private void Record(Uri? at, int status, string result)
    {
        try
        {
            _log()?.Write(null, new PortalRequestRecord(DateTimeOffset.Now, "web-read", at?.Host.ToLowerInvariant() ?? string.Empty,
                at is null ? string.Empty : PortalDisplay.MaskedPath(at), null, status, result, 0));
        }
        catch (Exception)
        {
            // R4: a record that cannot be written never changes the read
        }
    }

    private static string ResultOf(WebVerdict verdict) => verdict switch
    {
        WebVerdict.Read => "ok",
        WebVerdict.Redirect => "redirect",
        WebVerdict.NotAllowed => "not-allowed",
        WebVerdict.NeedsLogin => "needs-login",
        _ => "failed",
    };

    /// <summary>The host a URL belongs to, lowercased, without a trailing dot.</summary>
    public static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host.ToLowerInvariant() : string.Empty;

    /// <summary>
    /// An allowed domain covers itself and its subdomains: approving <c>usm.my</c> is how a person
    /// thinks about it, and approving <c>elearning.usm.my</c> must not silently cover all of usm.my.
    /// </summary>
    public static bool DomainAllows(string allowedDomain, string host)
    {
        var allowed = allowedDomain.Trim().TrimStart('.').ToLowerInvariant();
        if (allowed.Length == 0) return false;
        return host.Equals(allowed, StringComparison.OrdinalIgnoreCase)
               || host.EndsWith("." + allowed, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsAllowed(string url)
    {
        var host = HostOf(url);
        return host.Length > 0 && _allowedDomains().Any(d => DomainAllows(d, host));
    }

    /// <summary>How many redirects one read follows before giving up.</summary>
    public const int MaxRedirects = 5;

    /// <summary>
    /// Read a page, following redirects one hop at a time. Every hop must be on the allow-list and
    /// gets only its own host's session; a hop to a host that is not allowed is not requested at all,
    /// so neither the session nor the read reaches it.
    /// </summary>
    public async Task<WebPage> ReadAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            Record(null, 0, "refused-bad-address");
            return new WebPage(url ?? string.Empty, string.Empty, 0, string.Empty, string.Empty, string.Empty,
                WebVerdict.Failed, PromptLanguage.L("不是 http(s) 网址。", "Not an http(s) address."));
        }

        if (!IsAllowed(url))
        {
            Record(uri, 0, "not-allowed");
            return new WebPage(url, uri.Host, 0, string.Empty, string.Empty, string.Empty,
                WebVerdict.NotAllowed,
                PromptLanguage.L("域名 " + uri.Host + " 还没有被允许读取；在设置里允许之后才会读。",
                    "The domain " + uri.Host + " is not allowed yet; it is read only after you allow it in Settings.",
                    "Domain " + uri.Host + " belum dibenarkan; domain ini hanya dibaca selepas anda membenarkannya dalam Tetapan."));
        }

        var current = uri;
        for (var hop = 0; ; hop++)
        {
            var page = await _fetcher.GetAsync(current, _cookieFor(current.Host), ct).ConfigureAwait(false);
            Record(current, page.Status, ResultOf(page.Verdict));
            if (page.Verdict != WebVerdict.Redirect) return page;

            if (hop >= MaxRedirects)
                return Stopped(current, WebVerdict.Failed, PromptLanguage.L(
                    $"重定向超过 {MaxRedirects} 次，停止读取。", $"More than {MaxRedirects} redirects; stopped reading.", $"Lebih daripada {MaxRedirects} pengalihan; bacaan dihentikan."));

            if (!Uri.TryCreate(page.RedirectTo, UriKind.Absolute, out var next) ||
                (next.Scheme != Uri.UriSchemeHttp && next.Scheme != Uri.UriSchemeHttps))
                return Stopped(current, WebVerdict.Failed, PromptLanguage.L(
                    "重定向到了无法读取的地址。", "Redirected to an address that cannot be read."));

            if (current.Scheme == Uri.UriSchemeHttps && next.Scheme == Uri.UriSchemeHttp)
                return Stopped(current, WebVerdict.Failed, PromptLanguage.L(
                    "不从 https 转到不加密的 http，停止读取。", "Will not go from https to unencrypted http; stopped reading."));

            if (!IsAllowed(next.ToString()))
            {
                Record(next, 0, HttpWebFetcher.IsLoginAddress(next) ? "needs-login" : "not-allowed");
                return HttpWebFetcher.IsLoginAddress(next)
                    ? Stopped(next, WebVerdict.NeedsLogin, PromptLanguage.L(
                        "这一页转到了登录页（" + next.Host + "）：需要登录后才能读到正文；会话没有发到那里。",
                        "This page redirects to a sign-in page (" + next.Host + "): it can only be read after signing in; the session was not sent there.",
                        "Halaman ini dialihkan ke halaman log masuk (" + next.Host + "): teksnya hanya dapat dibaca selepas log masuk; sesi log masuk tidak dihantar ke sana."))
                    : Stopped(next, WebVerdict.NotAllowed, PromptLanguage.L(
                        "这一页转到了没有允许的网站 " + next.Host + "：没有继续读，也没有把会话发过去。",
                        "This page redirects to " + next.Host + ", which is not allowed: it was not read, and the session was not sent there.",
                        "Halaman ini dialihkan ke " + next.Host + ", yang tidak dibenarkan: laman itu tidak dibaca, dan sesi log masuk tidak dihantar ke sana."));
            }

            current = next;
        }
    }

    private static WebPage Stopped(Uri at, WebVerdict verdict, string detail) =>
        new(at.ToString(), at.Host, 0, string.Empty, string.Empty, string.Empty, verdict, detail);
}
