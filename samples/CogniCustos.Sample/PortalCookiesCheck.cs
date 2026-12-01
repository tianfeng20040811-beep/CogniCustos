using CogniCustos.Core;
using CogniCustos.Portal.Windows;

namespace CogniCustos.Sample;

/// <summary>
/// Checks the saved portal session end to end: it is written, it is not readable as plain text,
/// it reloads with its values, an expired cookie is dropped, and clearing removes the file.
/// </summary>
internal static class PortalCookiesCheck
{
    public static int Run()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "cookie-check-" + Guid.NewGuid().ToString("N")[..6]);
        var path = PortalCookieStore.PathFor(root);
        var now = DateTimeOffset.Now;
        var failures = 0;

        void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + what);
            if (!ok) failures++;
        }

        try
        {
            PortalCookieStore.Save(path, new[]
            {
                new PortalCookie("MoodleSession", "s3cret-value", "elearning.usm.my", "/sidang2627/", true, now.AddDays(1)),
                new PortalCookie("asw", "another-value", "elearning.usm.my", "/", false, now.AddHours(1)),
                new PortalCookie("expired", "old-value", "elearning.usm.my", "/", false, now.AddHours(-1))
            });

            Check(File.Exists(path), "the session file is written");

            var raw = File.ReadAllText(path);
            Check(!raw.Contains("s3cret-value", StringComparison.Ordinal), "the cookie value is not stored in clear text");
            Check(!raw.Contains("MoodleSession", StringComparison.Ordinal), "the cookie name is not stored in clear text");

            var loaded = PortalCookieStore.Load(path, now);
            Check(loaded.Count == 2, $"only the live cookies come back (got {loaded.Count})");
            Check(loaded.Any(c => c.Name == "MoodleSession" && c.Value == "s3cret-value"), "a cookie round-trips with its value");
            Check(loaded.All(c => c.Name != "expired"), "an expired cookie is dropped");

            PortalCookieStore.Clear(path);
            Check(!File.Exists(path) && PortalCookieStore.Load(path).Count == 0, "clearing removes the file");
        }
        catch (Exception ex)
        {
            Console.WriteLine("  FAIL  " + ex.GetType().Name + ": " + ex.Message);
            failures++;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* temp */ }
        }

        Console.WriteLine(failures == 0
            ? "OK: the saved session is encrypted, reloads and expires"
            : $"{failures} check(s) failed");
        return failures == 0 ? 0 : 1;
    }
}
