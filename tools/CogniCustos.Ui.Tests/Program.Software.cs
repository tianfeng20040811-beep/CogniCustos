using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

// design 45, 1-7 B: this test program carries a packaging day the way a packaged build does, for SoftwareFacts.Read
[assembly: AssemblyMetadata(SoftwareFacts.PackDateKey, "2026-12-18")]

namespace CogniCustos.Ui.Tests;

/// <summary>Design 45, 1-7 B: Settings › 程序详情.</summary>
internal static partial class Program
{
    private const string MadeUpNotices = @"C:\made-up\CogniCustos\THIRD-PARTY-NOTICES.txt";
    private const string MadeUpSource = @"C:\made-up\CogniCustos\source";

    private static void SoftwareTests()
    {
        // the facts come from the build: the informational version's two halves, the packaging day, and the two things beside the
        // program; what is not a commit or not a day is not shown as one
        Test("software_facts_are_read_from_the_build", (_, _) =>
        {
            var facts = SoftwareFacts.From("1.0.19+0B403AB9C1D2E3F4A5B6C7D8E9F0011223344556", "9.9.9", "2026-12-18", 22, null, null);
            Check(facts is { Version: "1.0.19", Commit: "0b403ab", DataVersion: 22 } && facts.PackDate == new DateOnly(2026, 12, 18), $"read {facts}");
            Check(SoftwareFacts.From("1.0.19", "9.9.9", null, null, null, null) is { Version: "1.0.19", Commit: null, PackDate: null },
                "a version without a commit or a packaging day");
            Check(SoftwareFacts.From(null, "1.0.7", "", null, null, null).Version == "1.0.7", "no informational version: not the assembly's own number");
            Check(SoftwareFacts.From("1.0.19+abc12", "x", null, null, null, null).Commit is null, "a commit shorter than 7 is shown");
            Check(SoftwareFacts.From("1.0.19+not-a-commit", "x", null, null, null, null).Commit is null, "a commit that is not hexadecimal is shown");
            Check(SoftwareFacts.From("1.0.19", "x", "2026/12/18", null, null, null).PackDate is null
                  && SoftwareFacts.From("1.0.19", "x", "2026-13-40", null, null, null).PackDate is null, "a packaging day not written yyyy-MM-dd is read");

            var home = Environment.GetEnvironmentVariable("COGNICUSTOS_HOME");
            var folder = Path.Combine(string.IsNullOrEmpty(home) ? AppContext.BaseDirectory : home, "software-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);
            try
            {
                var bare = SoftwareFacts.Read(typeof(Program).Assembly, 22, folder);
                Check(bare.Version.Length > 0 && bare.PackDate == new DateOnly(2026, 12, 18) && bare.NoticesFile is null && bare.SourceFolder is null,
                    $"a folder without the notices and the source: {bare}");
                File.WriteAllText(Path.Combine(folder, SoftwareFacts.NoticesFileName), "made-up notices");
                Directory.CreateDirectory(Path.Combine(folder, SoftwareFacts.SourceFolderName));
                var package = SoftwareFacts.Read(typeof(Program).Assembly, 22, folder);
                Check(package.NoticesFile == Path.Combine(folder, SoftwareFacts.NoticesFileName)
                      && package.SourceFolder == Path.Combine(folder, SoftwareFacts.SourceFolderName), $"a folder laid out like the package: {package}");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        });

        // on screen in both languages; Copy puts what is shown on the clipboard; Open hands the right path to the source once per
        // press, a second press at once being the same press (design 53, row 11); a press that did not open says why in the
        // language shown (row 27) and the line goes when the section opens again; a development version says it is one
        Test("software_section_shows_the_facts_copies_them_and_opens_the_files", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var software = shell.Settings.Software;
                foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.OpenSettingsSection("Section.Software");
                    Pump();
                    Check(shell.Settings.ShowSoftware && !shell.Settings.ShowPlaceholder, $"{lang}: 程序详情 is not shown");
                    Check(shell.Settings.SelectedTitle == (lang == Localizer.Chinese ? "程序详情" : "App details"), $"{lang}: the title is '{shell.Settings.SelectedTitle}'");
                    var day = WhenText.StampDay(new DateTime(2026, 12, 18), DateTime.Today);
                    string[] shown =
                    [
                        Find<TextBlock>(window, "SoftwareVersion").Text ?? "", Find<TextBlock>(window, "SoftwareCommit").Text ?? "",
                        Find<TextBlock>(window, "SoftwarePackDate").Text ?? "", Find<TextBlock>(window, "SoftwareDataVersion").Text ?? "",
                    ];
                    Check(shown.SequenceEqual(["1.0.20", "a1b2c3d", day, "22"]), $"{lang}: the facts read {string.Join(" | ", shown)}");
                    foreach (var name in new[] { "SoftwareNote", "SoftwareVersion", "SoftwareCommit", "SoftwarePackDate", "SoftwareDataVersion", "SoftwareCopy",
                                 "SoftwareOpenNotices", "SoftwareOpenSource", "SoftwareComputerCheck" })
                        Check(Find<Control>(window, name).IsEffectivelyVisible, $"{lang}: {name} is not shown");
                    Check(!Find<Control>(window, "SoftwareNoNotices").IsEffectivelyVisible && !Find<Control>(window, "SoftwareNoSource").IsEffectivelyVisible
                          && !Find<Control>(window, "SoftwareStatus").IsEffectivelyVisible, $"{lang}: 'not included' or a status line shows for a packaged copy");
                    foreach (var name in new[] { "SoftwareCopy", "SoftwareOpenNotices", "SoftwareOpenSource" })
                        Check(Find<Button>(window, name).Bounds.Height >= 36, $"{lang}: {name} is under 36 high");

                    var line = Localizer.Get("Software.CopyLine");
                    var expected = string.Join("\r\n", "CogniCustos",
                        string.Format(line, Localizer.Get("Software.Version"), "1.0.20"), string.Format(line, Localizer.Get("Software.Commit"), "a1b2c3d"),
                        string.Format(line, Localizer.Get("Software.PackDate"), day), string.Format(line, Localizer.Get("Software.DataVersion"), "22"));
                    Check(software.CopyText == expected, $"{lang}: the copy reads '{software.CopyText}'");
                    Find<Button>(window, "SoftwareCopy").Command!.Execute(null);
                    PumpUntil(() => shell.Toast == Localizer.Get("EnvCheck.Copied"), "the copied line");
                    if (TopLevel.GetTopLevel(window)?.Clipboard is { } clipboard)
                    {
                        var copied = Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard).GetAwaiter().GetResult();
                        Check(copied == expected, $"{lang}: the clipboard holds '{copied}'");
                    }
                }

                var clock = 1_000_000L;
                software.Clock = () => clock;
                var notices = Find<Button>(window, "SoftwareOpenNotices");
                var sourceButton = Find<Button>(window, "SoftwareOpenSource");
                notices.Command!.Execute(null);
                notices.Command!.Execute(null);
                Check(source.OpenedSoftwarePaths.SequenceEqual([MadeUpNotices]), $"two presses at once opened {source.OpenedSoftwarePaths.Count} times");
                clock += SoftwareViewModel.RepeatMilliseconds;
                notices.Command!.Execute(null);
                sourceButton.Command!.Execute(null);
                Check(source.OpenedSoftwarePaths.SequenceEqual([MadeUpNotices, MadeUpNotices, MadeUpSource]) && !software.HasStatus,
                    $"opened: {string.Join(", ", source.OpenedSoftwarePaths)}");

                // Windows could not open it: one line says so, in Chinese, then in English once the language is switched
                clock += SoftwareViewModel.RepeatMilliseconds;
                source.SoftwareOpenAnswer = SoftwareOpenResult.Failed;
                sourceButton.Command!.Execute(null);
                Pump();
                var status = Find<TextBlock>(window, "SoftwareStatus");
                Check(status.IsEffectivelyVisible && status.Text == Localizer.Get("Software.OpenFailed") && Localizer.Current == Localizer.Chinese,
                    $"a failed open says '{status.Text}'");
                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
                Check(shell.Settings.ShowSoftware && status.Text == "Windows could not open it. Nothing was changed. You can open it yourself from the app's folder.",
                    $"after switching to English the line reads '{status.Text}'");

                // gone since the section opened: the line says so, and its row says not included, without the button
                clock += SoftwareViewModel.RepeatMilliseconds;
                source.SoftwareOpenAnswer = SoftwareOpenResult.Gone;
                source.SoftwareShown = source.SoftwareShown with { NoticesFile = null };
                notices.Command!.Execute(null);
                Pump();
                Check(status.Text == Localizer.Get("Software.Gone") && !notices.IsEffectivelyVisible && Find<Control>(window, "SoftwareNoNotices").IsEffectivelyVisible,
                    "a file gone since the section opened keeps its button");

                // the section opened again: the line is gone; a development version says it is one and offers nothing to open
                source.SoftwareShown = new SoftwareFacts("1.0.0", null, null, 22, null, null);
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Software");
                Pump();
                Check(!status.IsEffectivelyVisible, "the line stays after the section opened again");
                Check(Find<TextBlock>(window, "SoftwarePackDate").Text == Localizer.Get("Software.NotPackaged")
                      && Find<TextBlock>(window, "SoftwareCommit").Text == Localizer.Get("Software.Unknown"), "a development version does not say it is one");
                Check(!notices.IsEffectivelyVisible && !sourceButton.IsEffectivelyVisible
                      && Find<Control>(window, "SoftwareNoNotices").IsEffectivelyVisible && Find<Control>(window, "SoftwareNoSource").IsEffectivelyVisible,
                    "a development version offers to open what it does not include");
            }
            finally
            {
                window.Close();
            }
        });

        // only the keyboard (design 53, row 25): Tab goes the way the page reads, and Enter on the link opens 通用 with 检查这台电脑
        // in view and the keyboard on it, in the smallest window of design 24, 7.1
        Test("software_link_opens_general_at_the_computer_check", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            var window = new ShellWindow(shell) { Width = 884, Height = 510 };
            window.Show();
            Pump();
            try
            {
                shell.OpenSettingsSection("Section.Software");
                Pump();
                string[] order = ["SoftwareCopy", "SoftwareOpenNotices", "SoftwareOpenSource", "SoftwareComputerCheck"];
                Find<Button>(window, order[0]).Focus();
                Pump();
                for (var i = 1; i < order.Length; i++)
                {
                    window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    Pump();
                    var focused = window.FocusManager?.GetFocusedElement() as Control;
                    Check(focused?.Name == order[i], $"Tab after {order[i - 1]} went to {focused?.Name ?? "nothing"}, not {order[i]}");
                }

                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                // 通用 gets its template once it is laid out: until then the button is not among the window's visuals
                PumpUntil(() => shell.Settings.ShowGeneral
                                && window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "EnvCheckRun") is { IsFocused: true },
                    "通用 with 检查这台电脑 focused");
                var run = Find<Button>(window, "EnvCheckRun");
                var scroll = Find<ScrollViewer>(window, "SettingsGeneral");
                var at = run.TranslatePoint(new Point(0, 0), scroll);
                Check(at is { } p && p.Y >= 0 && p.Y + run.Bounds.Height <= scroll.Bounds.Height + 0.5, $"检查这台电脑 is out of view at {at} in {scroll.Bounds}");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
