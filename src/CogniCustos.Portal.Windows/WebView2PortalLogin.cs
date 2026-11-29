using CogniCustos.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CogniCustos.Portal.Windows;

/// <summary>How the login window should look and where its browser profile lives.</summary>
public sealed record PortalLoginOptions(
    string StartUrl,
    string ProfileDirectory,
    string Title = "登录学校门户",
    string Hint = "在这个窗口里登录；登录成功后点「完成」。窗口关闭后 Cookie 只留在内存里。");

/// <summary>What the login window produced. Cookie values never touch a file.</summary>
public sealed record PortalLoginResult(bool Ok, IReadOnlyList<PortalCookie> Cookies, string Message)
{
    public static PortalLoginResult Failed(string message) => new(false, [], message);
}

/// <summary>
/// Opens a small WebView2 window on its own STA thread, lets the person log in once, then exports
/// the cookies for the portal host into <see cref="PortalSession"/>. Ported from the cookie plugin's
/// "visible login window": the browser profile is persistent (so a second run usually needs no
/// login), while the cookie values themselves are only ever read into memory.
/// </summary>
public static class WebView2PortalLogin
{
    /// <summary>Runs the window and waits for the answer. Safe to call from a background thread.</summary>
    public static Task<PortalLoginResult> RunAsync(PortalLoginOptions options, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
            return Task.FromResult(PortalLoginResult.Failed("WebView2 只在 Windows 上可用。 / WebView2 is Windows-only."));

        var tcs = new TaskCompletionSource<PortalLoginResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => RunWindow(options, tcs, ct))
        {
            IsBackground = true,
            Name = "portal-login"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        using var registration = ct.Register(() => tcs.TrySetCanceled(ct));
        return tcs.Task;
    }

    private static void RunWindow(PortalLoginOptions options, TaskCompletionSource<PortalLoginResult> tcs, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(options.ProfileDirectory);

            using var form = new Form
            {
                Text = options.Title,
                Width = 1100,
                Height = 820,
                StartPosition = FormStartPosition.CenterScreen,
                MinimizeBox = false,
            };

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(6) };
            var where = new Label
            {
                AutoSize = false, Width = 640, Height = 30, TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true, Text = "正在启动浏览器…"
            };
            var done = new Button { Text = "完成登录", Width = 110, Enabled = false };
            var cancel = new Button { Text = "取消", Width = 80 };
            bar.Controls.AddRange([where, done, cancel]);

            var hint = new Label
            {
                Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 2, 8, 2),
                Text = options.Hint, AutoEllipsis = true
            };

            var view = new WebView2 { Dock = DockStyle.Fill };
            form.Controls.Add(view);
            form.Controls.Add(hint);
            form.Controls.Add(bar);

            var portalHost = new Uri(options.StartUrl).Host;
            var closed = false;

            async Task FinishAsync()
            {
                if (closed) return;
                closed = true;
                try
                {
                    // Ask against where the window actually is. A Moodle installed under a site path
                    // (/sidang2627/) sets its session cookie with that path, and GetCookiesAsync("https://host/")
                    // filters by path — asking for "/" returns nothing usable.
                    var exportUrl = view.CoreWebView2.Source;
                    if (string.IsNullOrWhiteSpace(exportUrl)) exportUrl = options.StartUrl;

                    var (cookies, notes) = await ExportCookiesAsync(view, exportUrl).ConfigureAwait(true);
                    tcs.TrySetResult(cookies.Count == 0
                        ? PortalLoginResult.Failed("没有拿到门户的 Cookie：登录可能没有完成。 / No portal cookies were found.")
                        : new PortalLoginResult(true, cookies, $"已取得 {cookies.Count} 个 Cookie：{notes}"));
                }
                catch (Exception ex)
                {
                    tcs.TrySetResult(PortalLoginResult.Failed("读取 Cookie 失败： / Could not read cookies: " + ex.Message));
                }
                finally
                {
                    form.Close();
                }
            }

            done.Click += async (_, _) => await FinishAsync();
            cancel.Click += (_, _) =>
            {
                closed = true;
                tcs.TrySetResult(PortalLoginResult.Failed("已取消登录。 / Sign-in cancelled."));
                form.Close();
            };
            form.FormClosed += (_, _) =>
            {
                if (!closed)
                {
                    closed = true;
                    tcs.TrySetResult(PortalLoginResult.Failed("登录窗口被关掉了。 / The sign-in window was closed."));
                }
            };

            form.Shown += async (_, _) =>
            {
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, options.ProfileDirectory);
                    await view.EnsureCoreWebView2Async(env);
                    view.CoreWebView2.Settings.IsStatusBarEnabled = false;
                    view.CoreWebView2.NavigationCompleted += (_, e) =>
                    {
                        var url = view.CoreWebView2.Source;
                        where.Text = url;
                        var onPortal = Uri.TryCreate(url, UriKind.Absolute, out var at)
                                       && at.Host.EndsWith(portalHost, StringComparison.OrdinalIgnoreCase)
                                       && !HttpWebFetcher.IsLoginAddress(at);
                        done.Enabled = onPortal;
                        if (!e.IsSuccess && onPortal) done.Enabled = true;
                    };
                    view.CoreWebView2.Navigate(options.StartUrl);
                }
                catch (Exception ex)
                {
                    closed = true;
                    tcs.TrySetResult(PortalLoginResult.Failed("WebView2 启动失败： / WebView2 failed to start: " + ex.Message));
                    form.Close();
                }
            };

            Application.Run(form);
        }
        catch (Exception ex)
        {
            tcs.TrySetResult(PortalLoginResult.Failed("登录窗口出错： / The sign-in window failed: " + ex.Message));
        }
    }

    /// <summary>
    /// Cookies that apply to the page the person ended on, to the site root, and to the parent
    /// domain (where an SSO cookie usually lives). Asking for the ended page matters: a cookie
    /// scoped to "/sidang2627/" is not returned for "https://host/". Values are read into memory only;
    /// the note lists names and paths (never values) so a failed session can be diagnosed.
    /// </summary>
    private static async Task<(IReadOnlyList<PortalCookie> Cookies, string Notes)> ExportCookiesAsync(
        WebView2 view, string startUrl)
    {
        var cookies = new List<PortalCookie>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notes = new List<string>();

        foreach (var url in UrlsToAsk(startUrl))
        {
            IReadOnlyList<CoreWebView2Cookie> found;
            try
            {
                found = await view.CoreWebView2.CookieManager.GetCookiesAsync(url);
            }
            catch (Exception ex)
            {
                notes.Add($"{url} 读取失败：{ex.Message}");
                continue;
            }

            foreach (var cookie in found)
            {
                if (!seen.Add(cookie.Domain + "|" + cookie.Path + "|" + cookie.Name)) continue;
                cookies.Add(new PortalCookie(
                    cookie.Name,
                    cookie.Value,
                    cookie.Domain,
                    cookie.Path,
                    cookie.IsSecure,
                    cookie.IsSession ? null : cookie.Expires));
                notes.Add($"{cookie.Name}({cookie.Path})");
            }
        }

        var text = string.Join(", ", notes.Distinct(StringComparer.Ordinal));
        return (cookies, text.Length > 300 ? text[..300] + "…" : text);
    }

    /// <summary>
    /// The ended page (keeps the site path), the authority root (path "/" cookies), and the parent
    /// domain (an SSO cookie set on "usm.my").
    /// </summary>
    private static IReadOnlyList<string> UrlsToAsk(string startUrl)
    {
        var urls = new List<string>();
        if (!Uri.TryCreate(startUrl, UriKind.Absolute, out var seed)) return urls;

        urls.Add(seed.ToString());
        urls.Add(seed.GetLeftPart(UriPartial.Authority) + "/");

        var labels = seed.Host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length >= 3)
            urls.Add($"https://{string.Join('.', labels[^2..])}/");

        return urls.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
