using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 26 (batch A5): meeting links in a notice. What a web address is (R1), Outlook's rewritten addresses (R1a), the meeting
/// hosts the program knows (R2), the ones it attaches by itself (R3), the candidates of one text (R4) and the one it attaches (R5);
/// the place written for a class online (R11); whether the window asks before opening (R18); and the address masked in a summary
/// (R22) or before anything goes to a cloud model (R23). Pure functions: the model takes no part (R6), nothing is opened or fetched.
/// </summary>
public static class MeetingLinks
{
    public const int MaxLength = 2000;
    public const int MaxChoices = 5;
    public const int ShortLength = 48;

    private const RegexOptions Words = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>R1: an address in a text runs from http:// or https:// to a space or one of these characters.</summary>
    private static readonly Regex InText = new(@"https?://[^\s<>""'）】，。；]+", Words);

    /// <summary>R1: what may end an address in a sentence and is not part of it.</summary>
    private static readonly char[] TrailingMarks = ['.', ',', ';', ':', '!', '?', ')'];

    /// <summary>R2: a host is a meeting host when it is one of these or ends with "." and one of them.</summary>
    private static readonly string[] KnownHosts = ["webex.com", "zoom.us", "teams.microsoft.com", "teams.live.com", "meet.google.com"];

    /// <summary>R11: the platform words. Letters around them must not be Latin ("Webex上课" counts, "notwebex" does not).</summary>
    private static readonly (Regex Words, string Platform)[] Platforms =
    [
        (Word("webex"), "Webex"),
        (Word("zoom"), "Zoom"),
        (Word(@"microsoft\s+teams|ms\s+teams|via\s+teams|on\s+teams|teams\s+meeting|teams\s+link"), "Teams"),
        (Word(@"google\s+meet"), "Google Meet"),
    ];

    private static readonly Regex OnlineWords = new(@"(?<![A-Za-z0-9])online(?![A-Za-z0-9])|线上|网课", Words);

    private static Regex Word(string inner) => new(@"(?<![A-Za-z0-9])(?:" + inner + @")(?![A-Za-z0-9])", Words);

    /// <summary>R1: the text as an absolute http or https address with a host and no user name, at most 2000 characters; else null.</summary>
    public static Uri? Valid(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0 || t.Length > MaxLength) return null;
        if (!t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        if (u.Host.Length == 0 || u.UserInfo.Length > 0) return null;
        return u;
    }

    /// <summary>R1: the addresses in a text, in order, each with the 0-based line it is on.</summary>
    public static IReadOnlyList<(Uri Uri, int Line)> Find(string? text)
    {
        var list = new List<(Uri, int)>();
        if (string.IsNullOrEmpty(text)) return list;
        foreach (Match m in InText.Matches(text))
            if (Valid(m.Value.TrimEnd(TrailingMarks)) is { } u) list.Add((u, LineOf(text, m.Index)));
        return list;
    }

    private static int LineOf(string text, int index)
    {
        var line = 0;
        for (var i = 0; i < index && i < text.Length; i++)
            if (text[i] == '\n') line++;
        return line;
    }

    /// <summary>The 0-based line of <paramref name="text"/> that holds <paramref name="line"/> (spaces at the ends ignored); null when none.</summary>
    public static int? LineIndex(string? text, string? line)
    {
        var want = (line ?? string.Empty).Trim();
        if (want.Length == 0 || string.IsNullOrEmpty(text)) return null;
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
            if (lines[i].Trim() == want) return i;
        for (var i = 0; i < lines.Length; i++)
            if (lines[i].Contains(want, StringComparison.Ordinal)) return i;
        return null;
    }

    /// <summary>
    /// R1a: an Outlook safe link (safelinks.protection.outlook.com or a subdomain) with a url= parameter is replaced by what it
    /// wraps, percent-decoded once, when that is itself an address (R1). Anything else comes back unchanged.
    /// </summary>
    public static Uri Unwrap(Uri u)
    {
        var host = u.IdnHost.ToLowerInvariant();
        if (host != "safelinks.protection.outlook.com" && !host.EndsWith(".safelinks.protection.outlook.com", StringComparison.Ordinal)) return u;
        foreach (var part in u.Query.TrimStart('?').Split('&'))
            if (part.StartsWith("url=", StringComparison.OrdinalIgnoreCase))
                return Valid(Uri.UnescapeDataString(part[4..])) ?? u;
        return u;
    }

    /// <summary>R2: a host the program knows as a meeting site: one of the five or a subdomain of one; no xn-- (punycode) labels.</summary>
    public static bool IsMeetingHost(string? host)
    {
        var h = (host ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        if (h.Length == 0 || h.Contains("xn--", StringComparison.Ordinal)) return false;
        return KnownHosts.Any(k => h == k || h.EndsWith("." + k, StringComparison.Ordinal));
    }

    /// <summary>R3: an address the program may attach by itself: https and a meeting host.</summary>
    public static bool Attachable(Uri u) => u.Scheme == Uri.UriSchemeHttps && IsMeetingHost(u.IdnHost);

    /// <summary>R4: a candidate: the address as parsed, its host as shown (R20) and every line it is on.</summary>
    public sealed record Candidate(string Url, string Host, IReadOnlyList<int> Lines);

    /// <summary>
    /// R4: the addresses of a text the program may attach (R3, after R1a), one per <see cref="Uri.AbsoluteUri"/>, with the lines
    /// they are on. <paramref name="extra"/> are addresses found outside the words (a mail's &lt;a href&gt;) with their line.
    /// </summary>
    public static IReadOnlyList<Candidate> Candidates(string? text, IEnumerable<(string Url, int Line)>? extra = null)
    {
        var found = Find(text).ToList();
        foreach (var (url, line) in extra ?? [])
            if (Valid(url) is { } u) found.Add((u, line));

        var lines = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var hosts = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var (raw, line) in found)
        {
            var u = Unwrap(raw);
            if (!Attachable(u)) continue;
            var key = u.AbsoluteUri;
            if (!lines.TryGetValue(key, out var at))
            {
                lines[key] = at = [];
                hosts[key] = u.IdnHost;
                order.Add(key);
            }

            if (!at.Contains(line)) at.Add(line);
        }

        return order.Select(k => new Candidate(k, hosts[k], lines[k])).ToList();
    }

    /// <summary>
    /// R5: the link to attach and, when none is, up to five to choose from. One candidate: that one. Several: the one on the date's
    /// line or the line after it, when exactly one is; else none, and the candidates become the choices. No candidate: nothing.
    /// <paramref name="dateLine"/> is 0-based, null when the date's line is not known.
    /// </summary>
    public static (string? Link, IReadOnlyList<string> Choices) Pick(IReadOnlyList<Candidate> candidates, int? dateLine)
    {
        if (candidates.Count == 0) return (null, []);
        if (candidates.Count == 1) return (candidates[0].Url, []);
        if (dateLine is { } d)
        {
            var near = candidates.Where(c => c.Lines.Any(l => l == d || l == d + 1)).ToList();
            if (near.Count == 1) return (near[0].Url, []);
        }

        return (null, candidates.Take(MaxChoices).Select(c => c.Url).ToList());
    }

    /// <summary>R4 and R5 on one text.</summary>
    public static (string? Link, IReadOnlyList<string> Choices) Pick(string? text, int? dateLine, IEnumerable<(string Url, int Line)>? extra = null) =>
        Pick(Candidates(text, extra), dateLine);

    /// <summary>
    /// R11: the meeting platform a text names (Webex, Zoom, Teams, Google Meet), "" when it only says online (online, 线上, 网课),
    /// null when neither. Addresses are taken out first, so a link's host is not a word of the text. "Teams" or "Meet" alone does
    /// not count.
    /// </summary>
    public static string? Platform(string? text)
    {
        var t = InText.Replace(text ?? string.Empty, " ");
        foreach (var (words, name) in Platforms)
            if (words.IsMatch(t)) return name;
        return OnlineWords.IsMatch(t) ? string.Empty : null;
    }

    /// <summary>12-23: something in the text looks like a web address, also one the program would not attach (http, another site) or the picture reader broke up.</summary>
    public static bool LooksLinked(string? text) => WebAddress.IsMatch(text ?? string.Empty);

    private static readonly Regex WebAddress = new(@"https?\s*[:：]\s*/|\bwww\s?\.|[\w-]+\.(?:com|us|cn|my|edu|net|org|io)(?:\.[a-z]{2})?\s?/", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R11: the platform of a notice: the one its words name; else the one of the attached link, or the one all the choices share;
    /// else "" when the words only say online; else null.
    /// </summary>
    public static string? PlatformOf(string? text, string? link, IReadOnlyList<string>? choices)
    {
        var named = Platform(text);
        if (named is { Length: > 0 }) return named;
        IReadOnlyList<string> links = link is not null ? [link] : choices ?? [];
        var platforms = links.Select(u => PlatformOfHost(HostOf(u))).Distinct().ToList();
        return platforms is [{ } one] ? one : named;
    }

    /// <summary>R11: the platform of an attached link, for a notice that names none.</summary>
    public static string? PlatformOfHost(string? host)
    {
        var h = (host ?? string.Empty).ToLowerInvariant();
        bool Is(string k) => h == k || h.EndsWith("." + k, StringComparison.Ordinal);
        if (Is("webex.com")) return "Webex";
        if (Is("zoom.us")) return "Zoom";
        if (Is("teams.microsoft.com") || Is("teams.live.com")) return "Teams";
        if (Is("meet.google.com")) return "Google Meet";
        return null;
    }

    /// <summary>R11: the place written for a class online: 线上（Webex） / Online (Webex); 线上 / Online with no platform.</summary>
    public static string OnlinePlace(string platform, string lang) =>
        platform.Length == 0
            ? (lang == "en" ? "Online" : "线上")
            : (lang == "en" ? $"Online ({platform})" : $"线上（{platform}）");

    /// <summary>
    /// R12: a schedule.add payload's three keys, after "place" and each only when it has a value, so a proposal without a link keeps
    /// the string it had before (the duplicate check compares strings). <paramref name="online"/>: the platform, "" for online only.
    /// </summary>
    public static Dictionary<string, object?> WithLinkKeys(Dictionary<string, object?> payload, string? link, IReadOnlyList<string>? choices, string? online)
    {
        if (link is not null) payload["link"] = link;
        if (choices is { Count: > 0 }) payload["linkChoices"] = choices;
        if (online is not null) payload["online"] = online;
        return payload;
    }

    /// <summary>R11: the place for a class online, in the language prompts and cards use now.</summary>
    public static string OnlinePlace(string platform) =>
        PromptLanguage.L(OnlinePlace(platform, "zh"), OnlinePlace(platform, "en"), platform.Length == 0 ? "Dalam talian" : $"Dalam talian ({platform})");

    /// <summary>R16: an address as a button: host and path, nothing after ? or #, at most 48 characters.</summary>
    public static string Short(string? url)
    {
        var s = Valid(url) is { } u ? u.IdnHost + u.AbsolutePath.TrimEnd('/') : (url ?? string.Empty);
        return s.Length > ShortLength ? s[..(ShortLength - 1)] + "…" : s;
    }

    /// <summary>R20: the host shown next to a link's button; empty when the text is not an address.</summary>
    public static string HostOf(string? url) => Valid(url)?.IdnHost ?? string.Empty;

    /// <summary>
    /// R18: whether the window asks before it opens a link. "no": a meeting host over https, or a host the student trusted;
    /// "always": http, every time and with no "don't ask again"; "first": any other host, until the student trusts it.
    /// </summary>
    public static string Ask(Uri u, IEnumerable<string>? trusted)
    {
        if (u.Scheme == Uri.UriSchemeHttp) return "always";
        if (IsMeetingHost(u.IdnHost)) return "no";
        var h = u.IdnHost.ToLowerInvariant();
        return (trusted ?? []).Any(t => string.Equals(t?.Trim(), h, StringComparison.OrdinalIgnoreCase)) ? "no" : "first";
    }

    /// <summary>
    /// R23: a text as it may go to a cloud model. A meeting host's address becomes scheme://host/…; any other keeps its path, and
    /// what follows ? or # becomes …; one that is not a clean address (a user name in it) keeps only scheme://host/…. The hosts
    /// whose addresses were changed come back for the record (R24). A text with no address comes back unchanged.
    /// </summary>
    public static (string Text, IReadOnlyList<string> Hosts) MaskForCloud(string? text)
    {
        var hosts = new List<string>();
        if (string.IsNullOrEmpty(text)) return (text ?? string.Empty, hosts);
        var masked = InText.Replace(text, m =>
        {
            var raw = m.Value.TrimEnd(TrailingMarks);
            var tail = m.Value[raw.Length..];
            string shown, host;
            if (Valid(raw) is { } u && IsMeetingHost(u.IdnHost)) (shown, host) = ($"{u.Scheme}://{u.IdnHost}/…", u.IdnHost);
            else if (Valid(raw) is { } v)
            {
                var cut = raw.IndexOfAny(['?', '#']);
                if (cut < 0) return m.Value;
                (shown, host) = (raw[..(cut + 1)] + "…", v.IdnHost);
            }
            else if (Uri.TryCreate(raw, UriKind.Absolute, out var w) && w.Host.Length > 0) (shown, host) = ($"{w.Scheme}://{w.IdnHost}/…", w.IdnHost);
            else (shown, host) = (raw.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "https://…" : "http://…", "?");

            if (!hosts.Contains(host)) hosts.Add(host);
            return shown + tail;
        });
        return (masked, hosts);
    }

    /// <summary>R22: a text as kept in a proposal's summary or a thinking record: every address becomes [链接 host] / [link host].</summary>
    public static string MaskForDisplay(string? text, string lang) =>
        InText.Replace(text ?? string.Empty, m =>
        {
            var raw = m.Value.TrimEnd(TrailingMarks);
            var host = Uri.TryCreate(raw, UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.IdnHost : "?";
            return (lang == "en" ? $"[link {host}]" : $"[链接 {host}]") + m.Value[raw.Length..];
        });
}
