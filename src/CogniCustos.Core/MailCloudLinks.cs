using System.Net;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 55, R26: a cloud drive's link in a mail: the address (an Outlook safe link already opened) and what it is called.</summary>
/// <param name="Name">The link's words in the HTML, else the file name a Dropbox address carries; null when neither names it.</param>
public sealed record MailCloudLink(string Url, string? Name);

/// <summary>
/// Design 55, R26: the links of a mail that lead to a file or a folder in OneDrive, SharePoint, Google Drive or Dropbox, listed
/// after the mail's files with 「在网盘里，要登录才能看」. Rules only; the program never fetches them (line E's ruling ㉟ of 12-17:
/// https only, a share's address and not a drive's home page, help, settings or a form; Outlook's safe links are opened first; at
/// most ten, the HTML's links first, so they keep their words).
/// </summary>
public static class MailCloudLinks
{
    public const int Most = 10;

    public const string OneDrive = "OneDrive", SharePoint = "SharePoint", GoogleDrive = "Google Drive", Dropbox = "Dropbox";

    private const int MaxName = 120;

    private static readonly char[] TrailingMarks = ['.', ',', ';', ':', '!', '?', ')', '。', '，', '；', '：', '！', '？', '）'];

    private static readonly Regex Anchor = new(@"<a\b(?<attrs>[^>]*)>(?<words>.*?)</a\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Href = new(@"\bhref\s*=\s*(?:""(?<u>[^""]*)""|'(?<u>[^']*)'|(?<u>[^\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Hidden = new(@"<!--.*?-->|<(head|script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>docs.google.com: a document, sheet, slides or drawing (<c>/d/</c> and its id), with or without an account number.</summary>
    private static readonly Regex GoogleDoc = new(@"^/(document|spreadsheets|presentation|drawings)/(u/\d+/)?d/[^/]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>SharePoint and OneDrive for work: a sharing address such as <c>/:b:/g/personal/…</c>.</summary>
    private static readonly Regex SharePointShare = new(@"^/:[a-z]:/", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Words that say how to use a link, not what it leads to: the row names the file another way.</summary>
    private static readonly HashSet<string> Generic = new(StringComparer.OrdinalIgnoreCase)
    {
        "here", "click here", "click", "link", "this link", "the link", "open", "open link", "view", "view file", "download",
        "这里", "点这里", "点击这里", "点击", "链接", "打开", "查看", "下载",
    };

    /// <summary>The drive a link is a share of; null for any other address, http, or a drive's page that is not a share.</summary>
    public static string? DriveOf(string? url) => MeetingLinks.Valid(url) is { } u ? DriveOf(MeetingLinks.Unwrap(u)) : null;

    /// <summary>The same for an address already checked and opened (R1, R1a of design 26).</summary>
    public static string? DriveOf(Uri u)
    {
        if (u.Scheme != Uri.UriSchemeHttps) return null;
        var host = u.IdnHost.ToLowerInvariant();
        var path = u.AbsolutePath;
        var hasPath = path.Trim('/').Length > 0;
        bool Starts(params string[] prefixes) => prefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        bool HasId() => Regex.IsMatch(u.Query, @"[?&]id=[^&]+", RegexOptions.IgnoreCase);
        switch (host)
        {
            case "1drv.ms":
                return hasPath ? OneDrive : null;
            case "onedrive.live.com":
                // a share carries what it is in the query (?cid=…&id=…, redir?resid=…); the bare site and its pages about OneDrive do not
                return u.Query.Length > 1 || Starts("/redir", "/view.aspx", "/edit.aspx", "/embed", "/download") ? OneDrive : null;
            case "drive.google.com":
                return Starts("/file/d/", "/drive/folders/") || (Starts("/drive/u/") && path.Contains("/folders/", StringComparison.OrdinalIgnoreCase))
                       || (Starts("/open", "/uc") && HasId())
                    ? GoogleDrive : null;
            case "docs.google.com":
                return GoogleDoc.IsMatch(path) ? GoogleDrive : null; // a form is not a file (/forms/)
            case "dropbox.com":
            case "www.dropbox.com":
                return Starts("/s/", "/scl/", "/sh/", "/l/", "/t/", "/preview/") ? Dropbox : null;
            case "dl.dropboxusercontent.com":
            case "dl.dropbox.com":
            case "db.tt":
                return hasPath ? Dropbox : null;
            case "paper.dropbox.com":
                return Starts("/doc/") ? Dropbox : null;
        }

        if (host.EndsWith(".sharepoint.com", StringComparison.Ordinal))
            return SharePointShare.IsMatch(path) || Starts("/personal/", "/sites/", "/teams/", "/_layouts/15/") ? SharePoint : null;
        return null;
    }

    /// <summary>
    /// The cloud-drive links of one mail: first the &lt;a href&gt; links of its HTML parts with their words, then the addresses
    /// found anywhere in it (<paramref name="links"/>, the plain part's included). One per address, at most <see cref="Most"/>.
    /// </summary>
    public static IReadOnlyList<MailCloudLink> Find(IEnumerable<string>? htmls, IEnumerable<string>? links)
    {
        var found = new List<MailCloudLink>();
        var at = new Dictionary<string, int>(StringComparer.Ordinal);

        void Add(string raw, string? words)
        {
            var text = WebUtility.HtmlDecode(raw ?? string.Empty).Trim().TrimEnd(TrailingMarks);
            if (MeetingLinks.Valid(text) is not { } valid) return;
            var u = MeetingLinks.Unwrap(valid);
            if (DriveOf(u) is null) return;
            var url = u.AbsoluteUri;
            if (at.TryGetValue(url, out var i))
            {
                // the same address again: a name found now goes on the one listed without
                if (found[i].Name is null && NameOf(words, u) is { } later) found[i] = found[i] with { Name = later };
                return;
            }

            if (found.Count >= Most) return;
            at[url] = found.Count;
            found.Add(new MailCloudLink(url, NameOf(words, u)));
        }

        foreach (var html in htmls ?? [])
        {
            foreach (Match m in Anchor.Matches(Hidden.Replace(html ?? string.Empty, " ")))
            {
                var href = Href.Match(m.Groups["attrs"].Value);
                if (href.Success) Add(href.Groups["u"].Value, Words(m.Groups["words"].Value));
            }
        }

        foreach (var link in links ?? [])
            Add(link, null);
        return found;
    }

    /// <summary>An anchor's words as the reader sees them: tags out, entities decoded, white space as single spaces.</summary>
    private static string Words(string inner)
    {
        var text = WebUtility.HtmlDecode(Regex.Replace(inner, @"<[^>]+>", " "));
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    /// <summary>
    /// What the row calls the link (ruling ㊱): the link's words, unless they are an address or only say how to use it ("here",
    /// 「点这里」); else the file name at the end of a Dropbox address; else null, and the row shows the address shortened.
    /// </summary>
    private static string? NameOf(string? words, Uri u)
    {
        var w = (words ?? string.Empty).Trim().Trim('"', '\'', '“', '”', '「', '」', '<', '>', '[', ']');
        if (w.Length > 0
            && !w.Contains("://", StringComparison.Ordinal)
            && !w.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(w, u.IdnHost, StringComparison.OrdinalIgnoreCase)
            && !Generic.Contains(w.TrimEnd(TrailingMarks).Trim()))
            return w.Length > MaxName ? w[..MaxName].TrimEnd() + "…" : w;

        if (DriveOf(u) == Dropbox)
        {
            var last = u.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? string.Empty;
            var name = Uri.UnescapeDataString(last);
            if (name.Contains('.') && !name.StartsWith('.') && name.Length <= MaxName) return name;
        }

        return null;
    }
}
