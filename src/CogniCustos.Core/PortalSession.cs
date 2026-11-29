namespace CogniCustos.Core;

/// <summary>
/// One cookie exactly as the browser holds it. The value only ever lives in memory: it is not
/// written to a file, not logged, and not put in an audit record (the plugin this was ported from
/// has the same rule).
/// </summary>
public sealed record PortalCookie(
    string Name,
    string Value,
    string Domain,
    string Path = "/",
    bool Secure = true,
    DateTimeOffset? Expires = null);

/// <summary>
/// The in-memory cookie jar in front of the portal reader (ported from the cookie plugin's vault).
/// The login window owns the session; this type only answers "which cookie header belongs to this
/// URL?" — domain, path, secure flag and expiry are all re-checked here, so a header is never sent
/// to a host that cookie was not set for.
/// </summary>
public sealed class PortalSession
{
    private readonly List<PortalCookie> _cookies = [];
    private readonly object _sync = new();

    /// <summary>When the jar was last filled (the login window sets it after a login or a refresh).</summary>
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.MinValue;

    public int Count
    {
        get { lock (_sync) return _cookies.Count; }
    }

    public bool IsEmpty => Count == 0;

    /// <summary>Replaces the whole jar: what the browser has now *is* the session.</summary>
    public void Replace(IEnumerable<PortalCookie> cookies, DateTimeOffset? now = null)
    {
        lock (_sync)
        {
            _cookies.Clear();
            foreach (var cookie in cookies)
            {
                if (string.IsNullOrWhiteSpace(cookie.Name)) continue;
                _cookies.Add(cookie with { Domain = NormaliseDomain(cookie.Domain), Path = NormalisePath(cookie.Path) });
            }

            UpdatedAt = now ?? DateTimeOffset.Now;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _cookies.Clear();
            UpdatedAt = DateTimeOffset.MinValue;
        }
    }

    /// <summary>The distinct hosts the jar can speak for, for a status line ("elearning.usm.my").</summary>
    public IReadOnlyList<string> Hosts
    {
        get
        {
            lock (_sync) return _cookies.Select(c => c.Domain.TrimStart('.')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    /// <summary>Would any live cookie apply to this host? Used to say "not logged in" honestly.</summary>
    public bool Covers(string host, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.Now;
        lock (_sync)
            return _cookies.Any(c => !IsExpired(c, at) && DomainMatches(c.Domain, host));
    }

    /// <summary>
    /// The Cookie header for one URL, or null. More specific paths go first, as browsers send them.
    /// An https-only cookie is never put on a plain-http request.
    /// </summary>
    public string? HeaderFor(Uri url, DateTimeOffset? now = null)
    {
        if (url is null) return null;
        var at = now ?? DateTimeOffset.Now;
        var host = url.Host;
        var path = string.IsNullOrEmpty(url.AbsolutePath) ? "/" : url.AbsolutePath;
        var secure = url.Scheme == Uri.UriSchemeHttps;

        List<PortalCookie> matching;
        lock (_sync)
        {
            matching = _cookies
                .Where(c => !IsExpired(c, at))
                .Where(c => DomainMatches(c.Domain, host))
                .Where(c => PathMatches(c.Path, path))
                .Where(c => !c.Secure || secure)
                .OrderByDescending(c => c.Path.Length)
                .ThenBy(c => c.Name, StringComparer.Ordinal)
                .ToList();
        }

        return matching.Count == 0
            ? null
            : string.Join("; ", matching.Select(c => c.Name + "=" + c.Value));
    }

    private static bool IsExpired(PortalCookie cookie, DateTimeOffset now) =>
        cookie.Expires is { } expires && expires <= now;

    /// <summary>
    /// ".usm.my" or "usm.my" both cover usm.my and its subdomains; they never cover a look-alike
    /// neighbour ("usm.my.example" or "notusm.my").
    /// </summary>
    public static bool DomainMatches(string cookieDomain, string host)
    {
        var domain = NormaliseDomain(cookieDomain);
        if (domain.Length == 0 || string.IsNullOrEmpty(host)) return false;
        host = host.TrimEnd('.');
        return host.Equals(domain, StringComparison.OrdinalIgnoreCase)
               || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>RFC 6265 path matching: "/" covers everything, "/course" covers "/course/x" but not "/courses".</summary>
    public static bool PathMatches(string cookiePath, string requestPath)
    {
        var cookie = NormalisePath(cookiePath);
        var path = string.IsNullOrEmpty(requestPath) ? "/" : requestPath;
        if (cookie == "/") return true;
        if (!path.StartsWith(cookie, StringComparison.Ordinal)) return false;
        return path.Length == cookie.Length || cookie.EndsWith('/') || path[cookie.Length] == '/';
    }

    private static string NormaliseDomain(string domain) =>
        (domain ?? string.Empty).Trim().TrimStart('.').TrimEnd('.').ToLowerInvariant();

    private static string NormalisePath(string path)
    {
        path = (path ?? string.Empty).Trim();
        if (path.Length == 0) return "/";
        if (!path.StartsWith('/')) path = "/" + path;
        return path;
    }
}
