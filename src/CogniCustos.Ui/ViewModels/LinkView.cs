namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 26, section 5: a class link as the UI sees it. <see cref="Ask"/> says what a press does (R18), worked out by the
/// data source: <see cref="No"/> opens it, <see cref="First"/> asks with "don't ask again for this site", <see cref="Always"/>
/// (an http address) asks every time.
/// </summary>
/// <param name="Host">The host as shown beside the button (R20: <see cref="Uri.IdnHost"/>).</param>
public sealed record LinkView(string Url, string Host, string Ask)
{
    public const string No = "no", First = "first", Always = "always";

    /// <summary>
    /// R1 for the forms; the UI does not reference Core, whose MeetingLinks.Valid is the same rule: http or https, a host,
    /// no user name, at most 2000 characters.
    /// </summary>
    public static Uri? Valid(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.Length == 0 || t.Length > 2000) return null;
        if (!t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !t.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        if (!Uri.TryCreate(t, UriKind.Absolute, out var u)) return null;
        if (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps) return null;
        return u.Host.Length == 0 || u.UserInfo.Length > 0 ? null : u;
    }

    /// <summary>R16: a choice as its button says it: the host and the path, without what follows ?, at most 48 characters.</summary>
    public static string Short(string? url)
    {
        var s = Valid(url) is { } u ? u.IdnHost + u.AbsolutePath.TrimEnd('/') : url ?? string.Empty;
        return s.Length > 48 ? s[..47] + "…" : s;
    }
}
