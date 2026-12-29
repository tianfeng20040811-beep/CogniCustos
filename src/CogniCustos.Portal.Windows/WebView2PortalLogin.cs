using CogniCustos.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CogniCustos.Portal.Windows;

/// <summary>
/// What the sign-in window says, in the interface language. The app passes its own Lang texts (worded on
/// its UI thread); <see cref="Default"/> is the command line's fallback.
/// </summary>
/// <param name="Title">The window title ("登录学校门户").</param>
/// <param name="Hint">The one sentence in the top bar ("在下面登录。程序看不到你输入的密码。").</param>
/// <param name="Starting">Shown where the site name goes until the first page has loaded.</param>
/// <param name="Done">The button that hands the sign-in to the app ("完成登录").</param>
/// <param name="Cancel">The button that ends the window without signing in ("取消").</param>
public sealed record PortalLoginTexts(string Title, string Hint, string Starting, string Done, string Cancel)
{
    public static PortalLoginTexts Default => new(
        PromptLanguage.L("登录学校门户", "Sign in to the school portal"),
        PromptLanguage.L("在下面登录。程序看不到你输入的密码。登录完成后，点右上角的「完成登录」。",
            "Sign in below. The app cannot see the password you type. When you have signed in, click 'Done signing in' at the top right."),
        PromptLanguage.L("正在打开登录页…", "Opening the sign-in page…"),
        PromptLanguage.L("完成登录", "Done signing in"),
        PromptLanguage.L("取消", "Cancel"));
}

/// <summary>Where the window starts, where its browser keeps its data, and what it says.</summary>
/// <param name="ProfileDirectory">The browser folder (a folder named portal-profile): the browser keeps its sign-in data there.</param>
/// <param name="Texts">Null: <see cref="PortalLoginTexts.Default"/>.</param>
public sealed record PortalLoginOptions(string StartUrl, string ProfileDirectory, PortalLoginTexts? Texts = null);

/// <summary>How the window ended. Only <see cref="SignedIn"/> carries cookies.</summary>
public enum PortalLoginEnd { SignedIn, Cancelled, Closed, NoCookies, CookieReadFailed, WindowFailed, Unsupported }

/// <summary>What the window produced. Cookie values live in memory only; they never touch a file.</summary>
public sealed record PortalLoginResult(PortalLoginEnd End, IReadOnlyList<PortalCookie> Cookies)
{
    public bool Ok => End == PortalLoginEnd.SignedIn;

    /// <summary>
    /// Cookie names and paths (never values), or the reason the window failed: for the command line and the
    /// developer trace only, never shown in the app.
    /// </summary>
    public string Diagnostics { get; init; } = string.Empty;
}

/// <summary>How clearing the browser folder ended.</summary>
public enum PortalProfileClear
{
    /// <summary>The folder is gone.</summary>
    Cleared,

    /// <summary>There was no folder.</summary>
    NotFound,

    /// <summary>The browser still holds files in it (the window closed a moment ago, or another copy of the app has it open).</summary>
    InUse,

    /// <summary>Not a folder named portal-profile (or a link to somewhere else): nothing was deleted.</summary>
    Refused,
}

/// <summary>
/// Opens a small WebView2 window on its own STA thread, lets the student sign in to the portal once, then
/// exports the cookies for the portal's host into memory (<see cref="PortalSession"/>). The top bar shows
/// the site the window is on right now (with a lock for https), one sentence saying the app cannot see the
/// password, 取消 and 完成登录; 完成登录 is enabled only on a page of the portal's own site that is not a
/// sign-in page. Cancelling the token closes the window.
///
/// The browser keeps its own data in the profile folder (so a second sign-in is often quicker);
/// <see cref="ClearProfileAsync"/> deletes that folder when the student signs out.
/// </summary>
public static class WebView2PortalLogin
{
    /// <summary>The only folder name <see cref="ClearProfileAsync"/> ever deletes.</summary>
    public const string ProfileFolderName = "portal-profile";

    /// <summary>The window's size at 100 % scaling; it never grows past the screen's working area.</summary>
    private static readonly Size WindowSize = new(1100, 780);

    /// <summary>Segoe Fluent Icons / Segoe MDL2 Assets "Lock" (checked in both fonts: a closed padlock).</summary>
    private const string LockGlyph = "\uE72E";

    private static int _open;
    private static int _visualStyles;

    /// <summary>The open sign-in window (it lives on its own thread), for <see cref="BringToFront"/>.</summary>
    private static Form? _form;

    /// <summary>%LOCALAPPDATA%\CogniCustos\portal-profile.</summary>
    public static string DefaultProfileDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CogniCustos", ProfileFolderName);

    /// <summary>A sign-in window is open (its browser holds the profile folder).</summary>
    public static bool IsOpen => Volatile.Read(ref _open) > 0;

    /// <summary>
    /// Design 24, R7: the WebView2 Runtime is on this computer (the sign-in window needs it). An exception or an empty
    /// version both count as not installed.
    /// </summary>
    public static bool RuntimeInstalled()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            return !string.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString());
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Design 21, Y3: brings the open sign-in window to the front; does nothing when none is open.</summary>
    public static void BringToFront()
    {
        var form = Volatile.Read(ref _form);
        if (form is null || form.IsDisposed || !form.IsHandleCreated) return;
        try
        {
            form.BeginInvoke(() =>
            {
                if (form.IsDisposed) return;
                if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
                form.Activate();
                form.BringToFront();
            });
        }
        catch (InvalidOperationException)
        {
            // the window closed between the check and the call
        }
    }

    /// <summary>The portal's own site: the host itself or one of its subdomains (a dot boundary, so "xelearning.example" is not "elearning.example").</summary>
    public static bool IsPortalHost(string host, string portalHost)
    {
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(portalHost)) return false;
        var h = host.Trim().TrimEnd('.');
        var p = portalHost.Trim().TrimEnd('.');
        return h.Equals(p, StringComparison.OrdinalIgnoreCase)
               || h.EndsWith("." + p, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>完成登录 may be pressed here: a page of the portal's own site that is not a sign-in page.</summary>
    public static bool CanFinishAt(Uri page, string portalHost) =>
        page is { IsAbsoluteUri: true }
        && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp)
        && IsPortalHost(page.Host, portalHost)
        && !HttpWebFetcher.IsLoginAddress(page);

    /// <summary>
    /// Runs the window and waits for the answer; safe to call from any thread. Cancelling
    /// <paramref name="ct"/> closes the window (the result is then <see cref="PortalLoginEnd.Cancelled"/>).
    /// </summary>
    public static Task<PortalLoginResult> RunAsync(PortalLoginOptions options, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
            return Task.FromResult(Ended(PortalLoginEnd.Unsupported, "WebView2 is Windows-only"));

        if (options is null || string.IsNullOrWhiteSpace(options.ProfileDirectory) ||
            !Uri.TryCreate(options.StartUrl, UriKind.Absolute, out var start) ||
            (start.Scheme != Uri.UriSchemeHttps && start.Scheme != Uri.UriSchemeHttp))
            return Task.FromResult(Ended(PortalLoginEnd.WindowFailed, "the start address is not an http(s) address"));

        if (ct.IsCancellationRequested)
            return Task.FromResult(Ended(PortalLoginEnd.Cancelled, "cancelled before the window opened"));

        var tcs = new TaskCompletionSource<PortalLoginResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref _open);
        var thread = new Thread(() =>
        {
            try
            {
                RunWindow(options, start, tcs, ct);
            }
            finally
            {
                Interlocked.Decrement(ref _open);
                // every path above answers; this only covers a window that died without saying how
                tcs.TrySetResult(Ended(PortalLoginEnd.WindowFailed, "the window ended without an answer"));
            }
        })
        {
            IsBackground = true,
            Name = "portal-login",
        };
        thread.SetApartmentState(ApartmentState.STA);
        NetworkContacts.Touch(NetworkContacts.SignIn); // design 45, 1-7 C: the window opens on the sign-in page
        ConnectionLog.Begin(NetworkContacts.SignIn, start.Host)?.End(true, counted: false); // the pages are the window's own: only that it opened
        thread.Start();
        return tcs.Task;
    }

    private static void RunWindow(PortalLoginOptions options, Uri start, TaskCompletionSource<PortalLoginResult> tcs,
        CancellationToken ct)
    {
        var texts = options.Texts ?? PortalLoginTexts.Default;
        var portalHost = start.Host;
        var registration = default(CancellationTokenRegistration);
        try
        {
            Directory.CreateDirectory(options.ProfileDirectory);
            if (Interlocked.Exchange(ref _visualStyles, 1) == 0) Application.EnableVisualStyles();

            using var form = new Form
            {
                Text = texts.Title,
                StartPosition = FormStartPosition.Manual,
                MinimizeBox = false,
                Font = SystemFonts.MessageBoxFont ?? Control.DefaultFont,
                AutoScaleMode = AutoScaleMode.Dpi,
                AutoScaleDimensions = new SizeF(96F, 96F),
                ClientSize = WindowSize,
            };
            form.SuspendLayout();

            // the top bar: [lock + the site the window is on] [the one sentence] [取消] [完成登录]
            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(10, 8, 10, 8),
                BackColor = SystemColors.Window,
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // the site pill is read-only text: the student checks the address here, nothing can be typed
            var pill = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                BackColor = SystemColors.Control,
                Padding = new Padding(8, 4, 10, 4),
                Margin = new Padding(0, 0, 12, 0),
                Anchor = AnchorStyles.Left,
            };
            var lockMark = new Label
            {
                AutoSize = true,
                Text = LockGlyph,
                Font = IconFont(form.Font.SizeInPoints),
                Margin = new Padding(0, 2, 4, 0),
                Visible = false,
            };
            var site = new Label
            {
                AutoSize = true,
                Text = texts.Starting,
                Font = new Font(form.Font, FontStyle.Bold),
                Margin = new Padding(0),
            };
            pill.Controls.Add(lockMark);
            pill.Controls.Add(site);
            if (lockMark.Font.Name is not ("Segoe Fluent Icons" or "Segoe MDL2 Assets")) lockMark.Text = string.Empty;

            var hint = new Label
            {
                Text = texts.Hint,
                AutoSize = false,
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 12, 0),
            };
            var cancel = new Button
            {
                Text = texts.Cancel,
                AutoSize = true,
                MinimumSize = new Size(88, 30),
                Margin = new Padding(0, 0, 8, 0),
                Anchor = AnchorStyles.Right,
            };
            var done = new Button
            {
                Text = texts.Done,
                AutoSize = true,
                MinimumSize = new Size(110, 30),
                Margin = new Padding(0),
                Enabled = false,
                Anchor = AnchorStyles.Right,
            };
            bar.Controls.Add(pill, 0, 0);
            bar.Controls.Add(hint, 1, 0);
            bar.Controls.Add(cancel, 2, 0);
            bar.Controls.Add(done, 3, 0);

            var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = SystemColors.ControlDark };
            var view = new WebView2 { Dock = DockStyle.Fill };

            // docking runs from the back of the z-order: the bar sits on top, then the line, then the page
            form.Controls.Add(view);
            form.Controls.Add(line);
            form.Controls.Add(bar);
            form.ResumeLayout(true);

            var decided = false;

            void End(PortalLoginEnd end, string diagnostics)
            {
                if (decided) return;
                decided = true;
                tcs.TrySetResult(Ended(end, diagnostics));
                form.Close();
            }

            // the site the window is on right now: the host only (punycode for a lookalike name), a lock for https
            void ShowPlace(string? url)
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var at) || at.Host.Length == 0) return;
                site.Text = at.IdnHost;
                lockMark.Visible = lockMark.Text.Length > 0 && at.Scheme == Uri.UriSchemeHttps;
            }

            done.Click += async (_, _) =>
            {
                if (decided || view.CoreWebView2 is null) return;
                decided = true;
                done.Enabled = false;
                cancel.Enabled = false;
                try
                {
                    // ask against where the window actually is: a Moodle under a site path (/sidang2627/) sets its
                    // session cookie with that path, and GetCookiesAsync("https://host/") filters by path
                    var exportUrl = view.CoreWebView2.Source;
                    if (string.IsNullOrWhiteSpace(exportUrl)) exportUrl = options.StartUrl;

                    var (cookies, notes) = await ExportCookiesAsync(view, exportUrl).ConfigureAwait(true);
                    tcs.TrySetResult(cookies.Count == 0
                        ? Ended(PortalLoginEnd.NoCookies, notes.Length == 0 ? "no cookie applies to the portal" : notes)
                        : new PortalLoginResult(PortalLoginEnd.SignedIn, cookies) { Diagnostics = notes });
                }
                catch (Exception ex)
                {
                    tcs.TrySetResult(Ended(PortalLoginEnd.CookieReadFailed, ex.GetType().Name + ": " + ex.Message));
                }
                finally
                {
                    form.Close();
                }
            };

            cancel.Click += (_, _) => End(PortalLoginEnd.Cancelled, "cancelled in the window");

            form.FormClosed += (_, _) =>
            {
                if (decided) return;
                decided = true;
                tcs.TrySetResult(Ended(PortalLoginEnd.Closed, "the window was closed"));
            };

            form.Load += (_, _) =>
            {
                FitToScreen(form);

                // the app's token closes the window; registered once the window has a handle to post to
                registration = ct.Register(() =>
                {
                    try
                    {
                        form.BeginInvoke(new Action(() => End(PortalLoginEnd.Cancelled, "cancelled by the app")));
                    }
                    catch (InvalidOperationException)
                    {
                        // the window is already gone (a disposed window throws ObjectDisposedException, one of these)
                    }
                });
            };

            form.Shown += async (_, _) =>
            {
                try
                {
                    var env = await CoreWebView2Environment.CreateAsync(null, options.ProfileDirectory).ConfigureAwait(true);
                    await view.EnsureCoreWebView2Async(env).ConfigureAwait(true);
                    if (decided) return;

                    view.CoreWebView2.Settings.IsStatusBarEnabled = false;
                    // the browser offers to keep nothing the student types: no saved passwords, no form autofill
                    view.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                    view.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                    view.CoreWebView2.NavigationStarting += (_, _) => done.Enabled = false;
                    view.CoreWebView2.SourceChanged += (_, _) => ShowPlace(view.CoreWebView2.Source);
                    view.CoreWebView2.NavigationCompleted += (_, e) =>
                    {
                        var url = view.CoreWebView2.Source;
                        ShowPlace(url);
                        done.Enabled = !decided && e.IsSuccess
                                       && Uri.TryCreate(url, UriKind.Absolute, out var at)
                                       && CanFinishAt(at, portalHost);
                    };
                    view.CoreWebView2.Navigate(start.ToString());
                }
                catch (Exception ex)
                {
                    End(PortalLoginEnd.WindowFailed, ex.GetType().Name + ": " + ex.Message);
                }
            };

            Volatile.Write(ref _form, form);
            Application.Run(form);
        }
        catch (Exception ex)
        {
            tcs.TrySetResult(Ended(PortalLoginEnd.WindowFailed, ex.GetType().Name + ": " + ex.Message));
        }
        finally
        {
            Volatile.Write(ref _form, null);
            registration.Dispose();
        }
    }

    /// <summary>Not larger than 92 % of the working area of the screen it opens on, and centred there.</summary>
    private static void FitToScreen(Form form)
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var width = Math.Min(form.Width, (int)(area.Width * 0.92));
        var height = Math.Min(form.Height, (int)(area.Height * 0.92));
        form.Bounds = new Rectangle(area.Left + (area.Width - width) / 2, area.Top + (area.Height - height) / 2, width, height);
    }

    /// <summary>The icon font of this Windows: Segoe Fluent Icons (11), else Segoe MDL2 Assets (10).</summary>
    private static Font IconFont(float size)
    {
        foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            var font = new Font(name, size);
            if (font.Name == name) return font;
            font.Dispose();
        }

        return new Font(FontFamily.GenericSansSerif, size);
    }

    private static PortalLoginResult Ended(PortalLoginEnd end, string diagnostics) =>
        new(end, []) { Diagnostics = diagnostics };

    /// <summary>
    /// Deletes the sign-in window's browser folder, but only a folder named portal-profile (never a link to
    /// somewhere else). The browser can hold files for a moment after its window closed, so a locked folder
    /// is tried again a few times before the answer is <see cref="PortalProfileClear.InUse"/>.
    /// </summary>
    public static Task<PortalProfileClear> ClearProfileAsync(string profileDirectory, CancellationToken ct = default) =>
        ClearProfileAsync(profileDirectory, attempts: 6, ct);

    /// <param name="attempts">How many times to try a locked folder (about 250 ms apart); at least one.</param>
    public static async Task<PortalProfileClear> ClearProfileAsync(string profileDirectory, int attempts,
        CancellationToken ct = default)
    {
        string full;
        try
        {
            if (string.IsNullOrWhiteSpace(profileDirectory)) return PortalProfileClear.Refused;
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(profileDirectory.Trim()));
        }
        catch (Exception)
        {
            return PortalProfileClear.Refused;
        }

        if (!string.Equals(Path.GetFileName(full), ProfileFolderName, StringComparison.OrdinalIgnoreCase))
            return PortalProfileClear.Refused;

        if (!Directory.Exists(full)) return File.Exists(full) ? PortalProfileClear.Refused : PortalProfileClear.NotFound;

        // a junction or link named portal-profile would point somewhere else: never followed, never deleted
        var folder = new DirectoryInfo(full);
        if (folder.LinkTarget is not null || folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            return PortalProfileClear.Refused;

        for (var attempt = 0; attempt < Math.Max(1, attempts); attempt++)
        {
            if (attempt > 0) await Task.Delay(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
            if (await Task.Run(() => TryDeleteTree(full), ct).ConfigureAwait(false)) return PortalProfileClear.Cleared;
        }

        return Directory.Exists(full) ? PortalProfileClear.InUse : PortalProfileClear.Cleared;
    }

    /// <summary>One attempt: clears read-only marks (links inside are skipped, not followed), then deletes the tree.</summary>
    private static bool TryDeleteTree(string full)
    {
        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = true,
            };
            foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos("*", options))
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
                    entry.Attributes &= ~FileAttributes.ReadOnly;
            }

            Directory.Delete(full, recursive: true);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (IOException)
        {
            return false;   // a file is still open
        }
        catch (UnauthorizedAccessException)
        {
            return false;   // a file is still open, or it is protected
        }
    }

    /// <summary>
    /// Cookies that apply to the page the student ended on, to the site root, and to the parent domain (where
    /// an SSO cookie usually lives). Asking for the ended page matters: a cookie scoped to "/sidang2627/" is
    /// not returned for "https://host/". Values are read into memory only; the notes list names and paths
    /// (never values), so a failed session can be diagnosed from the command line.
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
                notes.Add($"{url}: {ex.GetType().Name}");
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
    /// The ended page (keeps the site path), the authority root (path "/" cookies), and the parent domain (an
    /// SSO cookie set on "usm.my").
    /// </summary>
    private static IReadOnlyList<string> UrlsToAsk(string startUrl)
    {
        var urls = new List<string>();
        if (!Uri.TryCreate(startUrl, UriKind.Absolute, out var seed)) return urls;

        urls.Add(seed.ToString());
        urls.Add(seed.GetLeftPart(UriPartial.Authority) + "/");

        var labels = seed.Host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (labels.Length >= 3 && seed.HostNameType == UriHostNameType.Dns)
            urls.Add($"https://{string.Join('.', labels[^2..])}/");

        return urls.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
