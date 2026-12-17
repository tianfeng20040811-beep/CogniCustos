using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Views;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 24, 3.2 and 7.1: the adaptive canvas, the compact layout, the minimum window; Y1 and Y2 of design 21.</summary>
internal static partial class Program
{
    /// <summary>7.1: (client width, height) → (scale, logical width, logical height, compact).</summary>
    private static readonly (int W, int H, double S, double LW, double LH, bool Compact)[] CanvasTable =
    [
        (1280, 720, 1.00, 1280, 720, false),
        (1366, 768, 1.067, 1281, 720, false),
        (1536, 864, 1.20, 1280, 720, false),
        (1920, 1080, 1.25, 1536, 864, false),
        (1920, 1200, 1.25, 1536, 960, false),
        (2560, 1440, 1.25, 2048, 1152, false),
        (960, 1040, 1.00, 960, 1040, true),
        (1024, 768, 1.00, 1024, 768, true),
        (884, 1040, 0.978, 904, 1063, true),
        (884, 510, 0.85, 1040, 600, true),
        (1093, 543, 0.85, 1286, 639, false),
    ];

    private static void CanvasTests()
    {
        Test("canvas_compute_follows_the_design_table", (_, _) =>
        {
            foreach (var row in CanvasTable)
            {
                var (s, lw, lh) = CanvasLayout.Compute(row.W, row.H);
                Check(Math.Abs(s - row.S) < 0.0015, $"{row.W}x{row.H}: scale {s:F4}, expected {row.S}");
                Check(Math.Abs(lw - row.LW) < 1 && Math.Abs(lh - row.LH) < 1, $"{row.W}x{row.H}: canvas {lw:F1}x{lh:F1}, expected {row.LW}x{row.LH}");
                Check(CanvasLayout.IsCompactWidth(lw) == row.Compact, $"{row.W}x{row.H}: compact should be {row.Compact}");
            }

            Check(CanvasLayout.IsShortHeight(CanvasLayout.Compute(1093, 543).Height), "1093x543 should show navigation icons only");
            foreach (var (w, h) in new[] { (0.0, 720.0), (1280.0, 0.0), (-5.0, 700.0), (double.NaN, 720.0), (1280.0, double.NaN) })
            {
                var c = CanvasLayout.Compute(w, h);
                Check(c == (1.0, 1280.0, 720.0), $"{w}x{h} should fall back to 1.00, 1280x720, got {c}");
            }
        });

        foreach (var row in CanvasTable)
        {
            var r = row;
            Test($"canvas_fills_the_window_at_{r.W}x{r.H}", (vm, w) =>
            {
                var view = w.GetVisualDescendants().OfType<ShellView>().First();
                var m = view.TransformToVisual(w)!.Value;
                Check(Math.Abs(view.Bounds.Width * m.M11 - r.W) <= 1 && Math.Abs(view.Bounds.Height * m.M22 - r.H) <= 1,
                    $"the canvas {view.Bounds.Width:F1}x{view.Bounds.Height:F1} at {m.M11:F4} does not fill {r.W}x{r.H}");
                Check(Math.Abs(m.M11 - r.S) < 0.0015, $"scale {m.M11:F4}, expected {r.S}");
                Check(vm.IsCompact == r.Compact, $"compact is {vm.IsCompact}, expected {r.Compact}");
            }, r.W, r.H);
        }

        Test("canvas_switches_between_adaptive_and_fixed_without_reopening", (vm, w) =>
        {
            var view = w.GetVisualDescendants().OfType<ShellView>().First();
            Check(Math.Abs(view.Bounds.Width - 1024) < 1, $"adaptive canvas should be 1024 wide, is {view.Bounds.Width}");
            vm.IsFixedLayout = true;
            Pump();
            Check(Math.Abs(view.Bounds.Width - 1280) < 0.5 && Math.Abs(view.Bounds.Height - 720) < 0.5, "fixed should be 1280x720");
            Check(!vm.IsCompact && !vm.IsNavCompact, "fixed is never compact");
            AssertScale(w, 0.8);
            vm.IsAdaptiveLayout = true;
            Pump();
            Check(Math.Abs(view.Bounds.Width - 1024) < 1 && vm.IsCompact, "back to adaptive did not re-measure");
        }, 1024, 768);

        Test("compact_hides_nav_labels_and_lays_the_panel_over_the_page", (vm, w) =>
        {
            Check(vm.IsCompact && vm.IsNavCompact, "1024x768 should be compact");
            var labels = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navLabel")).ToList();
            Check(labels.Count > 0 && labels.All(t => !t.IsEffectivelyVisible), "the navigation labels are still shown");
            var area = Find<Grid>(w, "PageArea");
            var closed = area.Bounds.Width;
            vm.AssistantOpen = true;
            Pump();
            Check(Math.Abs(area.Bounds.Width - closed) < 0.5, $"the page got narrower with the panel open: {closed} -> {area.Bounds.Width}");
            var panel = Rect(Find<Border>(w, "AssistantPanel"), w);
            var reminders = Rect(Find<StackPanel>(w, "ReminderLayer"), w);
            Check(reminders.Right <= panel.Left + 0.5, $"the reminders ({reminders}) lie under the panel ({panel})");
            Check(panel.Right <= w.Bounds.Width + 0.5, "the panel runs off the window");
        }, 1024, 768);

        Test("wide_page_at_1280x720_keeps_the_panel_column_and_a_whole_week", (vm, w) =>
        {
            vm.AssistantOpen = true;
            Pump();
            Check(!vm.IsCompact, "1280x720 is not compact");
            var area = Find<Grid>(w, "PageArea");
            Check(Math.Abs(area.Bounds.Width - 844) < 1, $"the page should be 844 wide with the panel open, is {area.Bounds.Width}");
            // FB-31 (12-16): PageMargin unchanged, the strip has 738 here; with days at least 100 (7 x 104 = 728) the week fits
            AssertWeekFits(w, mayScroll: false);
            vm.AssistantOpen = false;
            Pump();
            AssertWeekFits(w, mayScroll: false);
        });

        Test("compact_960x1040_has_a_900_page_and_a_whole_week", (vm, w) =>
        {
            Check(vm.IsCompact, "960x1040 should be compact");
            var area = Find<Grid>(w, "PageArea");
            Check(Math.Abs(area.Bounds.Width - 900) < 1, $"the page should be 900 wide, is {area.Bounds.Width}");
            AssertWeekFits(w, mayScroll: true);
        }, 960, 1040);

        foreach (var (cw, ch) in new[] { (884, 510), (1093, 543) })
        {
            Test($"smallest_windows_keep_settings_and_today_buttons_reachable_{cw}x{ch}", (vm, w) =>
            {
                Check(vm.IsNavCompact, "a short window should show navigation icons only");
                var client = new Rect(0, 0, w.Bounds.Width, w.Bounds.Height);
                var settings = w.GetVisualDescendants().OfType<Button>()
                    .First(b => b.Classes.Contains("nav") && b.Command == vm.ToggleSettingsCommand);
                Check(client.Contains(Rect(settings, w)), $"the settings button {Rect(settings, w)} is cut off in {client}");
                foreach (var name in new[] { "StripAdd", "StripPlan", "ReminderPill" })
                    Check(client.Contains(Rect(Find<Button>(w, name), w)), $"{name} is outside the window");
                var scroll = Find<ScrollViewer>(w, "TodayScroll");
                Check(scroll.Extent.Height <= scroll.Viewport.Height + 0.5 || scroll.VerticalScrollBarVisibility == ScrollBarVisibility.Auto,
                    "the today page cannot scroll to what does not fit");
            }, cw, ch);
        }

        Test("y1_language_menu_opens_inside_the_window", (vm, w) => AssertLanguageMenuInside(vm, w));
        Test("y1_language_menu_opens_inside_the_window_compact", (vm, w) => AssertLanguageMenuInside(vm, w), 1024, 768);

        Test("y3_portal_card_says_where_to_sign_in_and_brings_the_window_back", (_, _) =>
        {
            var source = new RecordingSource
            {
                Portal = PortalStatusOf(login: PortalLoginState.SignedOut),
                SignInGate = new TaskCompletionSource<PortalSignInResult>(TaskCreationOptions.RunContinuationsAsynchronously),
            };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var where = Find<TextBlock>(window, "PortalSignInWhere");
                Check(where.IsEffectivelyVisible && where.Text == Localizer.Get("Portal.SignIn.Where"), "the card does not say where to sign in");
                Check(!Find<Button>(window, "PortalBringToFront").IsEffectivelyVisible, "the bring-to-front line shows before a sign-in");

                Find<Button>(window, "PortalSignIn").Command!.Execute(null);
                Pump();
                var link = Find<Button>(window, "PortalBringToFront");
                Check(link.IsEffectivelyVisible && !Find<TextBlock>(window, "PortalActionMessage").IsEffectivelyVisible,
                    "while waiting the line should be the link, not plain text");
                link.Command!.Execute(null);
                Pump();
                Check(source.BringToFronts == 1, $"the link asked {source.BringToFronts} times to bring the window back");

                source.SignInGate.SetResult(new PortalSignInResult(PortalSignInOutcome.Closed));
                PumpUntil(() => !link.IsEffectivelyVisible, "the link to go after the window closed");
                Check(Find<TextBlock>(window, "PortalActionMessage").IsEffectivelyVisible, "the outcome line does not show");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("y3_login_window_texts_name_the_done_button", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            Check(Localizer.Get("Portal.Login.Done") == "Done signing in", "the English button is not 'Done signing in'");
            Check(Localizer.Get("Portal.Login.Hint").EndsWith("click 'Done signing in' at the top right.", StringComparison.Ordinal), "the English hint does not name the button");
            Localizer.SetLanguage(Localizer.Chinese);
            Check(Localizer.Get("Portal.Login.Hint").EndsWith("点右上角的「完成登录」。", StringComparison.Ordinal), "the Chinese hint does not name the button");
            Localizer.SetLanguage(Localizer.English);
        });

        Test("y8_study_plan_says_it_plans_seven_days", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            Pump();
            var line = Find<TextBlock>(w, "PlanSevenDays");
            Check(line.IsEffectivelyVisible && line.Text == Localizer.Get("Plan.SevenDays"), "the seven-day line does not show");
            var caption = Find<TextBlock>(w, "PlanCaption");
            Check(!caption.IsEffectivelyVisible || Rect(line, w).Bottom <= Rect(caption, w).Top + 0.5, "the seven-day line is not above the caption");
        });

        Test("general_section_switches_the_layout_and_checks_this_computer", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.General");
            Pump();
            Check(vm.Settings.ShowGeneral && !vm.Settings.ShowPlaceholder, "通用 does not show its content");
            Check(Find<RadioButton>(w, "LayoutAdaptive").IsChecked == true && Find<RadioButton>(w, "LayoutFixed").IsChecked != true,
                "adaptive is not the one picked");
            Find<RadioButton>(w, "LayoutFixed").IsChecked = true;
            Pump();
            Check(vm.IsFixedLayout && !vm.IsAdaptiveLayout, "picking fixed did not switch the layout");
            Find<RadioButton>(w, "LayoutAdaptive").IsChecked = true;
            Pump();
            Check(vm.IsAdaptiveLayout, "picking adaptive did not switch back");

            Check(!Find<Button>(w, "EnvCheckCopy").IsEffectivelyVisible, "复制结果 shows before a check");
            var run = Find<Button>(w, "EnvCheckRun");
            Check((run.Content as string) == Localizer.Get("EnvCheck.Run"), "the button does not say 检查这台电脑");
            run.Command!.Execute(null);
            PumpUntil(() => !vm.Settings.EnvCheck.IsRunning, "the sample check to end");
            Check(vm.Settings.EnvCheck.Lines.Count == 14, $"the sample check gave {vm.Settings.EnvCheck.Lines.Count} rows, not 14 (design 39, Z9)");
            Check(Find<ItemsControl>(w, "EnvCheckList").IsEffectivelyVisible && Find<Button>(w, "EnvCheckCopy").IsEffectivelyVisible, "the result is not shown");
            Check(vm.Settings.EnvCheck.Lines.Count(l => l.Failed) == 1, "the sample's one failed row is not marked (12-11: the Ollama row passes with the built-in OCR)");
            Check(vm.Settings.EnvCheck.CopyText == string.Join("\r\n", EnvCheckSample.Lines()), "复制结果 would not copy the lines as they are");

            Find<Button>(w, "EnvCheckCopy").Command!.Execute(null);
            PumpUntil(() => vm.Toast == Localizer.Get("EnvCheck.Copied"), "the copied line");
            var clipboard = TopLevel.GetTopLevel(w)?.Clipboard;
            if (clipboard is not null)
            {
                var copied = Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard).GetAwaiter().GetResult();
                Check(copied == vm.Settings.EnvCheck.CopyText, "the clipboard does not hold the lines");
            }
        });

        Test("env_check_that_fails_says_it_did_not_finish_and_can_run_again", (_, _) =>
        {
            var source = new RecordingSource { EnvCheckThrows = true };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.General");
                Pump();
                Find<Button>(window, "EnvCheckRun").Command!.Execute(null);
                PumpUntil(() => !shell.Settings.EnvCheck.IsRunning, "the failed check to end");
                Check(shell.Settings.EnvCheck.Lines.Count == 1 && shell.Settings.EnvCheck.Lines[0].Text == Localizer.Get("EnvCheck.NotFinished"),
                    "a failed check should be one line saying it did not finish");
                Check(Find<Button>(window, "EnvCheckRun").IsEffectivelyEnabled, "the button stays grey after a failed check");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("r7_portal_card_says_where_to_get_webview2", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedOut), NoWebView2 = true };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var line = Find<SelectableTextBlock>(window, "PortalWebView2Missing");
                Check(line.IsEffectivelyVisible && line.Text!.Contains("https://developer.microsoft.com/microsoft-edge/webview2/"), "the card does not say where to get WebView2");
                source.NextSignIn = new PortalSignInResult(PortalSignInOutcome.WindowFailed);
                Find<Button>(window, "PortalSignIn").Command!.Execute(null);
                PumpUntil(() => shell.Settings.Portal.HasActionMessage, "the sign-in outcome");
                Check(shell.Settings.Portal.ActionMessage == Localizer.Get("Portal.WebView2.Missing"), $"the window-failed line is not the WebView2 sentence: {shell.Settings.Portal.ActionMessage}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("y2_reminder_cards_leave_the_header_buttons_free", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder");
            Pump();
            var layer = Find<StackPanel>(w, "ReminderLayer");
            Check(layer.Bounds.Height > 10, "the scenario showed no reminder card");
            var cards = Rect(layer, w);
            foreach (var name in new[] { "ReminderPill", "SearchBox" })
            {
                var c = w.GetVisualDescendants().OfType<Control>().First(x => x.Name == name);
                Check(!cards.Intersects(Rect(c, w)), $"the reminder cards {cards} cover {name} {Rect(c, w)}");
            }

        });
    }

    /// <summary>R2h: no day narrower than 100 (FB-31); the strip scrolls sideways only when the page is too narrow for that.</summary>
    private static void AssertWeekFits(ShellWindow w, bool mayScroll)
    {
        var days = w.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("dayColumn") && b.IsEffectivelyVisible).ToList();
        Check(days.Count == 7, $"expected 7 day columns, got {days.Count}");
        Check(days.All(d => d.Bounds.Width >= 100 - 0.5), $"a day column is narrower than 100: {string.Join(",", days.Select(d => d.Bounds.Width.ToString("F0")))}");
        var scroll = Find<ScrollViewer>(w, "WeekStripScroll");
        var fits = scroll.Viewport.Width >= 728 - 0.5;
        if (fits || !mayScroll)
            Check(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"the week scrolls sideways: {scroll.Extent.Width} > {scroll.Viewport.Width}");
        else
            Check(Math.Abs(scroll.Extent.Width - 728) < 1, $"a narrow strip should keep 728 and scroll, extent {scroll.Extent.Width}");
    }

    /// <summary>Y1: the menu opens to the right of the button and grows upwards, so all four edges stay in the window.</summary>
    private static void AssertLanguageMenuInside(ShellViewModel vm, ShellWindow w)
    {
        var picker = w.GetVisualDescendants().OfType<LanguagePicker>().First();
        var popup = picker.GetVisualDescendants().OfType<Popup>().First();
        Check(popup.Placement == PlacementMode.RightEdgeAlignedBottom, $"the menu opens {popup.Placement}");
        vm.IsLanguageMenuOpen = true;
        Pump();
        var button = picker.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("lang"));
        var at = Rect(button, w);
        var scale = button.TransformToVisual(w)!.Value.M11;
        var menu = (popup.Child as Control)!;
        var size = new Size(menu.Bounds.Width * scale, menu.Bounds.Height * scale);
        Check(size.Width > 50 && size.Height > 30, $"the menu was not laid out: {size}");
        var expected = new Rect(at.Right + popup.HorizontalOffset * scale, at.Bottom - size.Height, size.Width, size.Height);
        Check(new Rect(0, 0, w.Bounds.Width, w.Bounds.Height).Contains(expected), $"the menu {expected} leaves the window {w.Bounds.Size}");
        vm.IsLanguageMenuOpen = false;
        Pump();
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>When set, a sign-in waits on it (the window stays "open").</summary>
    public TaskCompletionSource<PortalSignInResult>? SignInGate { get; set; }

    public int BringToFronts { get; private set; }

    public void BringPortalLoginToFront() => BringToFronts++;

    /// <summary>The environment check throws (a child process that died).</summary>
    public bool EnvCheckThrows { get; set; }

    /// <summary>R7: this computer has no WebView2 Runtime.</summary>
    public bool NoWebView2 { get; set; }

    public Task<IReadOnlyList<string>> RunEnvCheckAsync() =>
        EnvCheckThrows ? Task.FromException<IReadOnlyList<string>>(new InvalidOperationException("made up")) : Task.FromResult(EnvCheckSample.Lines());

    public bool WebView2Installed() => !NoWebView2;
}
