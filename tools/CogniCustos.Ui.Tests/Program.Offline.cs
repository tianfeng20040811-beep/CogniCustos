using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 45, 1-7 C: Settings › 离线与网络.</summary>
internal static partial class Program
{
    /// <summary>
    /// Design 45, 1-7 C: every source file that uses the network, and the row of 离线与网络 it belongs to. A file that starts using the
    /// network fails <c>offline_every_file_that_uses_the_network_has_a_row</c> until it is added here with its row (or with null and a
    /// reason), so the section cannot fall behind the code.
    /// </summary>
    private static readonly Dictionary<string, NetworkPlace?> NetworkFiles = new(StringComparer.Ordinal)
    {
        ["src/CogniCustos.Adapters/OpenAiCompatibleProvider.cs"] = NetworkPlace.Cloud,
        ["src/CogniCustos.Core/PortalFetch.cs"] = NetworkPlace.Portal,
        ["src/CogniCustos.Core/WebReading.cs"] = NetworkPlace.Web,
        ["src/CogniCustos.Core/UpdateService.cs"] = NetworkPlace.Update,
        ["src/CogniCustos.Core/BuiltInModelInstaller.cs"] = NetworkPlace.Download,
        ["src/CogniCustos.Core/OcrModels.cs"] = NetworkPlace.Download,   // the reading model (tf/stage1, merged 12-19)
        ["src/CogniCustos.Adapters/OllamaPull.cs"] = NetworkPlace.Download,
        ["src/CogniCustos.Adapters/MailKitImap.cs"] = NetworkPlace.Mail,   // design 44, step A
        ["src/CogniCustos.Portal.Windows/WebView2PortalLogin.cs"] = NetworkPlace.SignIn,
        ["src/CogniCustos.Adapters/OllamaModelProvider.cs"] = NetworkPlace.Ollama,
        ["src/CogniCustos.Adapters/OllamaVisionModel.cs"] = NetworkPlace.Ollama,
        // not reached from the window: the made-up servers of --check, the --measure tool (Ollama on this computer only),
        // and the sidecar of the old desktop host, which is not in the package
        ["samples/CogniCustos.Sample/CloudSilent.cs"] = null,
        ["samples/CogniCustos.Sample/PortalFakeSite.cs"] = null,
        ["samples/CogniCustos.Sample/Measure.cs"] = null,
        ["samples/CogniCustos.Sample/SelfCheck.CloudAccounts.cs"] = null,
        ["src/CogniCustos.Adapters/PortalSidecarTool.cs"] = null,
    };

    /// <summary>The classes that open a connection; the design names the first three, the rest would be new ways of doing it.</summary>
    private static readonly Regex NetworkUse =
        new(@"\b(HttpClient|SocketsHttpHandler|TcpClient|UdpClient|WebClient|ImapClient|HttpWebRequest|ClientWebSocket|CoreWebView2Environment)\b|\bnew Socket\(");

    private static readonly DateTime OfflineToday = new(2026, 12, 18);

    private static void OfflineTests()
    {
        Test("offline_every_file_that_uses_the_network_has_a_row", (_, _) =>
        {
            var root = RepoRoot();
            var found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var top in new[] { "src", "samples" })
                foreach (var file in Directory.EnumerateFiles(Path.Combine(root, top), "*.cs", SearchOption.AllDirectories))
                {
                    var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (rel.Contains("/bin/", StringComparison.Ordinal) || rel.Contains("/obj/", StringComparison.Ordinal)
                        || rel.StartsWith("src/CogniCustos.Selftest/", StringComparison.Ordinal)) continue;
                    if (NetworkUse.IsMatch(File.ReadAllText(file))) found.Add(rel);
                }

            var extra = found.Where(f => !NetworkFiles.ContainsKey(f)).ToList();
            var gone = NetworkFiles.Keys.Where(f => !found.Contains(f)).ToList();
            Check(extra.Count == 0, $"these files use the network and have no row in 离线与网络 (add one, and a line in NetworkFiles): {string.Join(", ", extra)}");
            Check(gone.Count == 0, $"these files no longer use the network (take them out of NetworkFiles): {string.Join(", ", gone)}");

            // each file of the app stamps its own row's time where its requests start
            foreach (var (rel, place) in NetworkFiles)
                if (place is { } p && File.Exists(Path.Combine(root, rel)))
                    Check(File.ReadAllText(Path.Combine(root, rel)).Contains("NetworkContacts." + p, StringComparison.Ordinal),
                        $"{rel} does not stamp NetworkContacts.{p}");

            // and every row has at least one file behind it
            foreach (var place in Enum.GetValues<NetworkPlace>())
                Check(NetworkFiles.Values.Contains(place), $"the row {place} has no file behind it");
        });

        Test("offline_connections_are_folded_and_say_where_when_and_how_much", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Settings.Offline.Today = () => OfflineToday;
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                List<string> Drawn() => Find<Control>(window, "OfflineList").GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                var button = Find<Button>(window, "OfflineListButton");
                Check(Drawn().Count == 0 && Equals(button.Content, string.Format(Localizer.Get("Offline.Log.Show"), 4)), $"at first: {Drawn().Count} lines, the button says {button.Content}");
                foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    if (!shell.Settings.Offline.ListOpen) button.Command!.Execute(null);
                    Pump();
                    var (zh, drawn) = (lang == Localizer.Chinese, Drawn());
                    string Head(int day, int h, int m, string place, string host) => $"{WhenText.Stamp(new DateTime(2026, 12, day, h, m, 0), OfflineToday)} · {Localizer.Get($"Offline.{place}.Name")} · {host}";
                    foreach (var line in new[]
                             {
                                 Localizer.Get("Offline.Log.Note"), Head(18, 9, 41, "Cloud", "api.example.edu"), zh ? "收到 3 KB" : "Received 3 KB",
                                 zh ? "2 次 · 1 次没有连成 · 收到 83 KB" : "2 times · 1 did not work · Received 83 KB",
                                 Head(17, 20, 5, "Portal", "portal.example.edu"), zh ? "14 次 · 收到 3.3 MB" : "14 times · Received 3.3 MB", zh ? "大小不知道" : "Size not known",
                             })
                        Check(drawn.Contains(line), $"{lang}: '{line}' is not drawn; drawn: {string.Join(" | ", drawn)}");
                    Check(Equals(button.Content, Localizer.Get("Offline.Log.Hide")), $"{lang}: the button says {button.Content}");
                }

                source.ConnectionsShown = [new(OfflineToday.AddHours(8), NetworkPlace.Web, "gone.example.edu", Bytes: 0, Failed: 1)];
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                Check(Drawn().Contains("没有连成"), "one that did not work: " + string.Join(" | ", Drawn()));
                source.ConnectionsShown = [];
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                Check(Drawn().Contains(Localizer.Get("Offline.Log.None")), "none yet: " + string.Join(" | ", Drawn()));
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("offline_section_shows_each_place_on_or_off_where_it_connects_what_goes_out_and_the_last_time", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var offline = shell.Settings.Offline;
                offline.Today = () => OfflineToday;
                Check(offline.Rows.Select(r => r.Place).SequenceEqual([NetworkPlace.Cloud, NetworkPlace.Portal, NetworkPlace.Web, NetworkPlace.Update,
                    NetworkPlace.Download, NetworkPlace.Mail, NetworkPlace.SignIn]) && offline.Ollama.Place == NetworkPlace.Ollama,
                    $"the rows are {string.Join(", ", offline.Rows.Select(r => r.Place))} and {offline.Ollama.Place}");

                foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.OpenSettingsSection("Section.General"); // an open section is not read again by opening it
                    var reads = source.NetworkPlacesRead;
                    shell.OpenSettingsSection("Section.Offline");
                    Pump();
                    Check(shell.Settings.ShowOffline && !shell.Settings.ShowPlaceholder, $"{lang}: 离线与网络 is not shown");
                    Check(shell.Settings.SelectedTitle == (lang == Localizer.Chinese ? "离线与网络" : "Offline and network"),
                        $"{lang}: the title is '{shell.Settings.SelectedTitle}'");
                    Check(source.NetworkPlacesRead > reads, $"{lang}: opening the section did not read the facts again");
                    Check(Find<TextBlock>(window, "OfflineNote").Text == Localizer.Get("Offline.Note") && Find<TextBlock>(window, "OfflineNote").IsEffectivelyVisible,
                        $"{lang}: the sentence at the top reads '{Find<TextBlock>(window, "OfflineNote").Text}'");

                    string F(string key, string value) => string.Format(CultureInfo.InvariantCulture, Localizer.Get(key), value);
                    var at = (int day, int hour, int minute) => WhenText.Stamp(new DateTime(2026, 12, day, hour, minute, 0), OfflineToday);
                    (NetworkPlace Place, string Now, string To, string Sends, string Last)[] expected =
                    [
                        (NetworkPlace.Cloud, Localizer.Get("Offline.On"), F("Offline.Cloud.To", "api.example.edu"), Localizer.Get("Offline.Cloud.Sends"), at(18, 9, 41)),
                        (NetworkPlace.Portal, Localizer.Get("Offline.Portal.Off"), F("Offline.Portal.To", "portal.example.edu"), Localizer.Get("Offline.Portal.Sends"), at(17, 20, 5)),
                        (NetworkPlace.Web, Localizer.Get("Offline.Daily"), F("Offline.Web.To", "2"), Localizer.Get("Offline.Web.Sends"), at(18, 8, 2)),
                        (NetworkPlace.Update, Localizer.Get("Offline.OnlyWhenClicked"), Localizer.Get("Offline.Update.To"), Localizer.Get("Offline.Update.Sends"), Localizer.Get("Offline.Never")),
                        (NetworkPlace.Download, Localizer.Get("Offline.OnlyWhenClicked"), F("Offline.Download.To", "huggingface.co"), Localizer.Get("Offline.Download.Sends"), at(2, 14, 30)),
                        (NetworkPlace.Mail, Localizer.Get("Offline.Daily"), F("Offline.Mail.To", "imap.example.edu"), Localizer.Get("Offline.Mail.Sends"), Localizer.Get("Offline.Never")),
                        (NetworkPlace.SignIn, Localizer.Get("Offline.OnlyWhenClicked"), F("Offline.SignIn.To", "portal.example.edu"), Localizer.Get("Offline.SignIn.Sends"), at(17, 20, 4)),
                        (NetworkPlace.Ollama, Localizer.Get("Offline.Off"), F("Offline.Ollama.ToHere", "127.0.0.1:11434"), Localizer.Get("Offline.Ollama.SendsHere"), Localizer.Get("Offline.Never")),
                    ];

                    // what the window draws, not only the view model: every line of every block is on screen in this language
                    var section = Find<Control>(window, "SettingsOfflineSection");
                    var drawn = section.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    foreach (var (place, now, to, sends, last) in expected)
                    {
                        var row = offline.Row(place);
                        string[] got = [row.NowText, row.ToText, row.SendsText, row.LastText];
                        Check(got.SequenceEqual([now, to, sends, last]), $"{lang}: {place} reads {string.Join(" | ", got)}");
                        foreach (var text in new[] { row.Name, now, to, sends, last })
                            Check(drawn.Contains(text), $"{lang}: '{text}' ({place}) is not drawn");
                    }

                    foreach (var label in new[] { "Offline.Now", "Offline.To", "Offline.Sends", "Offline.Last" })
                        Check(drawn.Count(t => t == Localizer.Get(label)) == 8, $"{lang}: the label {label} is drawn {drawn.Count(t => t == Localizer.Get(label))} times, not 8");

                    // links only where there is a switch: the cloud, the portal, the web pages, the mail accounts, Ollama
                    var links = section.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.DataContext is NetworkPlaceRow).ToList();
                    var linked = links.Select(b => (b.DataContext as NetworkPlaceRow)?.Place).ToList();
                    Check(linked.SequenceEqual(new NetworkPlace?[] { NetworkPlace.Cloud, NetworkPlace.Portal, NetworkPlace.Web, NetworkPlace.Mail, NetworkPlace.Ollama }),
                        $"{lang}: links are shown for {string.Join(", ", linked)}");
                    foreach (var link in links)
                    {
                        var row = (NetworkPlaceRow)link.DataContext!;
                        Check(link.Content as string == Localizer.Get("Offline." + row.Place + ".Link") && link.Bounds.Height >= 32,
                            $"{lang}: the {row.Place} link reads '{link.Content}', {link.Bounds.Height} high");
                    }
                }

                // other facts: no cloud account, the daily portal read on, one page, two mail servers, an Ollama elsewhere in use, never connected
                source.NetworkPlacesShown =
                [
                    new(NetworkPlace.Cloud, NetworkState.Off),
                    new(NetworkPlace.Portal, NetworkState.On, "portal.example.edu"),
                    new(NetworkPlace.Web, NetworkState.On, Count: 1),
                    new(NetworkPlace.Update, NetworkState.OnlyWhenClicked),
                    new(NetworkPlace.Download, NetworkState.OnlyWhenClicked, "huggingface.co"),
                    new(NetworkPlace.Mail, NetworkState.On, "imap.example.edu, mail.example.org", Count: 2),
                    new(NetworkPlace.SignIn, NetworkState.OnlyWhenClicked),
                    new(NetworkPlace.Ollama, NetworkState.On, "192.0.2.20:11434", OnThisComputer: false),
                ];
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                var o = offline;
                Check(o.Row(NetworkPlace.Cloud).NowText == "关着" && o.Row(NetworkPlace.Cloud).ToText == "没有在用的云端账户", $"cloud off reads {o.Row(NetworkPlace.Cloud).NowText} | {o.Row(NetworkPlace.Cloud).ToText}");
                Check(o.Row(NetworkPlace.Portal).NowText == "开着：每天读一次", $"the daily portal read reads {o.Row(NetworkPlace.Portal).NowText}");
                Check(o.Row(NetworkPlace.Web).ToText == "你加的 1 个网页", $"one page reads {o.Row(NetworkPlace.Web).ToText}");
                Check(o.Row(NetworkPlace.Mail).ToText == "你填的收信服务器：imap.example.edu, mail.example.org", $"two servers read {o.Row(NetworkPlace.Mail).ToText}");
                Check(o.Row(NetworkPlace.SignIn).ToText == "还没填门户地址", $"no portal address reads {o.Row(NetworkPlace.SignIn).ToText}");
                Check(o.Ollama.NowText == "开着" && o.Ollama.ToText == "另一台电脑（192.0.2.20:11434）" && o.Ollama.SendsText == Localizer.Get("Offline.Ollama.SendsElsewhere"),
                    $"an Ollama elsewhere reads {o.Ollama.NowText} | {o.Ollama.ToText} | {o.Ollama.SendsText}");
                Check(o.All.All(r => r.LastText == "还没连过"), "a place never connected shows a time");

                // the language changes while the section is open: every line follows
                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
                Check(o.Row(NetworkPlace.Mail).ToText == "The receiving servers you entered: imap.example.edu, mail.example.org"
                      && o.Ollama.ToText == "Another computer (192.0.2.20:11434)" && o.Row(NetworkPlace.Web).ToText == "The page you added"
                      && o.Row(NetworkPlace.Cloud).LastText == "Never", "the English lines did not follow the switch");
                var drawnEnglish = Find<Control>(window, "SettingsOfflineSection").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
                Check(drawnEnglish.Contains("Another computer (192.0.2.20:11434)") && !drawnEnglish.Contains("另一台电脑（192.0.2.20:11434）"),
                    "the window still draws the Chinese line for Ollama");

                // a source that cannot tell: off, or only when clicked; nothing set; never
                source.NetworkPlacesShown = [];
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                Check(o.All.All(r => r.NowText == Localizer.Get(NetworkPlaceFacts.OnlyOnClick(r.Place) ? "Offline.OnlyWhenClicked"
                          : r.Place == NetworkPlace.Portal ? "Offline.Portal.Off" : "Offline.Off")),
                    $"unknown facts read {string.Join(" | ", o.All.Select(r => r.NowText))}");
                Check(o.Row(NetworkPlace.Download).ToText == Localizer.Get("Software.Unknown") && o.Ollama.ToText == Localizer.Get("Software.Unknown"),
                    $"an unknown address reads {o.Row(NetworkPlace.Download).ToText} | {o.Ollama.ToText}");

                // settings closed and opened again while on 离线与网络: the facts are read again, once, as on 存储与数据
                shell.ToggleSettingsCommand.Execute(null);
                Pump();
                var readsClosed = source.NetworkPlacesRead;
                shell.ToggleSettingsCommand.Execute(null);
                Pump();
                Check(shell.SettingsOpen && shell.Settings.ShowOffline && source.NetworkPlacesRead == readsClosed + 1,
                    $"settings opened again on 离线与网络 read the facts {source.NetworkPlacesRead - readsClosed} times, not once");
            }
            finally
            {
                window.Close();
            }
        });

        // design 45, 1-7 C and 53 (keyboard): each link opens the section with its switch and brings the switch into view, by mouse and by
        // Tab and Enter, in the smallest window of design 24, 7.1
        // 53 #11: a link opens another section on the first click; the second click of a double click must not press whatever that
        // section has under the pointer (a test button, a checkbox, the daily read itself)
        Test("offline_links_double_clicked_open_the_section_and_press_nothing_there", (_, _) =>
        {
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (884, 510, "en"), (1280, 720, "zh"), (1280, 720, "en") })
            {
                var shell = new ShellViewModel(new DemoShellDataSource());
                shell.ApplyLanguage(lang);
                var window = new ShellWindow(shell) { Width = w, Height = h };
                window.Show();
                Pump();
                var clicked = new List<string>();
                window.AddHandler(Button.ClickEvent, (_, e) => clicked.Add(Describe(e.Source)), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
                try
                {
                    foreach (var (place, section) in new[] { (NetworkPlace.Cloud, "Section.Model"), (NetworkPlace.Portal, "Section.Portal"),
                                                             (NetworkPlace.Web, "Section.WebsiteBrowsing"), (NetworkPlace.Ollama, "Section.Model") })
                    {
                        shell.OpenSettingsSection("Section.General");
                        Pump();
                        shell.OpenSettingsSection("Section.Offline");
                        Pump();
                        var link = Find<Control>(window, "SettingsOfflineSection").GetVisualDescendants().OfType<Button>()
                            .First(b => (b.DataContext as NetworkPlaceRow)?.Place == place);
                        link.BringIntoView();
                        Pump();
                        var at = link.TranslatePoint(new Point(link.Bounds.Width / 2, link.Bounds.Height / 2), window)!.Value;
                        var dailyBefore = shell.PortalDailyOn;
                        clicked.Clear();

                        window.MouseDown(at, MouseButton.Left);
                        window.MouseUp(at, MouseButton.Left);
                        for (var i = 0; i < 6; i++) Pump(); // a real double click leaves the new section time to be laid out
                        window.MouseDown(at, MouseButton.Left);
                        window.MouseUp(at, MouseButton.Left);
                        Pump();

                        var where = $"{w}x{h} {lang}, the {place} link";
                        Check(shell.Settings.Selected?.Key == section, $"{where}: opened {shell.Settings.Selected?.Key}, not {section}");
                        Check(clicked.Count == 1 && clicked[0] == Describe(link), $"{where}: clicked {string.Join(" + ", clicked)}");
                        Check(!window.GetVisualDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen), $"{where}: a list opened under the second click");
                        Check(window.FocusManager?.GetFocusedElement() is not TextBox, $"{where}: a text box took the keyboard");
                        Check(shell.PortalDailyOn == dailyBefore, $"{where}: the daily read changed");

                        // a click somewhere else right away is a new click, and it is passed on (the menu goes back to 离线与网络)
                        var menu = window.GetVisualDescendants().OfType<ListBoxItem>()
                            .First(i => (i.DataContext as SettingsSectionViewModel)?.Key == "Section.Offline" && i.IsEffectivelyVisible);
                        var menuAt = menu.TranslatePoint(new Point(menu.Bounds.Width / 2, menu.Bounds.Height / 2), window)!.Value;
                        window.MouseDown(menuAt, MouseButton.Left);
                        window.MouseUp(menuAt, MouseButton.Left);
                        Pump();
                        Check(shell.Settings.Selected?.Key == "Section.Offline", $"{where}: a click on the menu right after went nowhere ({shell.Settings.Selected?.Key})");
                    }
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }

            static string Describe(object? source) => source is Control c
                ? $"{c.GetType().Name} '{c.Name}' {(c as ContentControl)?.Content as string ?? (c.DataContext as NetworkPlaceRow)?.Place.ToString()}"
                : source?.GetType().Name ?? "nothing";
        });

        Test("offline_links_open_the_section_with_each_switch", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            var window = new ShellWindow(shell) { Width = 884, Height = 510 };
            window.Show();
            Pump();
            try
            {
                bool InView(string name)
                {
                    if (window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name) is not { } control) return false;
                    if (control.FindAncestorOfType<ScrollViewer>() is not { } scroll) return false;
                    var at = control.TranslatePoint(new Point(0, 0), scroll);
                    return at is { } p && p.Y >= -0.5 && p.Y < scroll.Bounds.Height;
                }

                string Where(string name)
                {
                    var control = window.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == name);
                    var scroll = control?.FindAncestorOfType<ScrollViewer>();
                    return $"section {shell.Settings.Selected?.Key}, {name} {(control is null ? "not drawn" : $"visible {control.IsEffectivelyVisible}")}, "
                           + $"at {(scroll is null ? "no scroll" : $"{control!.TranslatePoint(new Point(0, 0), scroll)} in {scroll.Name} {scroll.Bounds.Size}, offset {scroll.Offset}")}";
                }

                void Reach(Func<bool> done, string what)
                {
                    for (var i = 0; i < 200 && !done(); i++) Pump();
                    Check(done(), what);
                }

                Button Link(NetworkPlace place) => Find<Control>(window, "SettingsOfflineSection").GetVisualDescendants().OfType<Button>()
                    .First(b => (b.DataContext as NetworkPlaceRow)?.Place == place);

                (NetworkPlace Place, string Section, string Target)[] links =
                [
                    (NetworkPlace.Cloud, "Section.Model", "ModelCloudHeader"),
                    (NetworkPlace.Portal, "Section.Portal", "PortalDaily"),
                    (NetworkPlace.Web, "Section.WebsiteBrowsing", ""),
                    (NetworkPlace.Mail, "Section.EmailRetrieval", "MailAccounts"),
                    (NetworkPlace.Ollama, "Section.Model", "ModelRolesTable"),
                ];
                foreach (var (place, section, target) in links)
                {
                    shell.OpenSettingsSection("Section.Offline");
                    Pump();
                    Link(place).Command!.Execute(null);
                    Reach(() => shell.Settings.Selected?.Key == section && (target.Length == 0 || InView(target)),
                        $"{place}: {section} with {target} in view; {(target.Length == 0 ? shell.Settings.Selected?.Key : Where(target))}");
                    if (place == NetworkPlace.Portal)
                    {
                        var daily = window.GetVisualDescendants().OfType<CheckBox>().First(c => c.Name == "PortalDaily");
                        PumpUntil(() => daily.IsFocused || !daily.IsEffectivelyEnabled, "每天读一次 takes the keyboard");
                    }
                }

                // the keyboard: Tab goes from link to link down the page, Enter on the last one opens the roles table
                shell.OpenSettingsSection("Section.Offline");
                Pump();
                NetworkPlace[] order = [NetworkPlace.Cloud, NetworkPlace.Portal, NetworkPlace.Web, NetworkPlace.Mail, NetworkPlace.Ollama];
                Link(order[0]).Focus();
                Pump();
                for (var i = 1; i < order.Length; i++)
                {
                    window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    Pump();
                    var focused = window.FocusManager?.GetFocusedElement() as Control;
                    Check((focused?.DataContext as NetworkPlaceRow)?.Place == order[i] && focused is Button,
                        $"Tab after the {order[i - 1]} link went to {focused?.GetType().Name} {(focused?.DataContext as NetworkPlaceRow)?.Place}, not the {order[i]} link");
                }

                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Reach(() => shell.Settings.ShowModelConfiguration && InView("ModelRolesTable"), $"Enter on the Ollama link opens the roles table; {Where("ModelRolesTable")}");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
