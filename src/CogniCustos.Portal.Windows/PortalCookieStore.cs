using System.Security.Cryptography;
using System.Text.Json;
using CogniCustos.Core;

namespace CogniCustos.Portal.Windows;

/// <summary>
/// The portal session kept between runs, so signing in is needed only when the site actually
/// rejects the cookies.
///
/// The file is sealed with DPAPI (current user): another account on the same machine cannot read
/// it, and it never leaves this computer. What is stored is exactly what the login window handed
/// over — the cookie records, not the password.
/// </summary>
public static class PortalCookieStore
{
    // design 39, Z2 (R2): the same DPAPI call, through the one protector class; the file format does not change
    private static readonly DpapiProtector Dpapi = new();

    public const string FileName = "portal-cookies.bin";

    public static string PathFor(string dataRoot) => Path.Combine(dataRoot, FileName);

    /// <summary>Writes the session; an empty list removes the file (nothing to remember).</summary>
    public static void Save(string path, IEnumerable<PortalCookie> cookies)
    {
        var list = cookies.ToList();
        if (list.Count == 0)
        {
            Clear(path);
            return;
        }

        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);

        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(list);
            var sealedBytes = Dpapi.Protect(json);
            File.WriteAllBytes(path, sealedBytes);
        }
        catch (Exception)
        {
            // a session that cannot be stored is still valid for this run
        }
    }

    /// <summary>Reads the saved session; missing, unreadable or expired cookies come back empty.</summary>
    public static IReadOnlyList<PortalCookie> Load(string path, DateTimeOffset? now = null)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var sealedBytes = File.ReadAllBytes(path);
            var json = Dpapi.Unprotect(sealedBytes);
            var cookies = JsonSerializer.Deserialize<List<PortalCookie>>(json) ?? [];

            var at = now ?? DateTimeOffset.Now;
            return cookies.Where(c => c.Expires is null || c.Expires > at).ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    public static void Clear(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception)
        {
            // a leftover file only costs one unnecessary sign-in
        }
    }
}
