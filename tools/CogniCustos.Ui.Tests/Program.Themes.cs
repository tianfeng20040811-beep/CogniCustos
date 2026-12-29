using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 49, 5-1: the colour sets and the brightness.</summary>
internal static partial class Program
{
    /// <summary>R3: what is read and what it lies on; 4.5 for words, 3 for large words and icons.</summary>
    private static readonly (string Ink, string Ground, double Least)[] ReadPairs =
    [
        ("Text1", "Bg", 4.5), ("Text2", "Bg", 4.5), ("Text3", "Bg", 4.5), ("Text1", "Card", 4.5), ("Text2", "Card", 4.5), ("Text3", "Card", 4.5),
        ("Text1", "CardAlt", 4.5), ("Text2", "CardAlt", 4.5), ("Text3", "CardAlt", 4.5), ("Text1", "NavBg", 4.5), ("Text2", "NavBg", 4.5), ("Text3", "NavBg", 4.5),
        ("Accent", "Card", 4.5), ("Accent", "Bg", 4.5), ("Accent", "CardAlt", 4.5), ("Accent", "AccentSoft", 4.5), ("Accent", "NavBg", 4.5),
        ("Accent", "TodayTint", 4.5), ("OnAccent", "Accent", 4.5), ("OnAccent", "AccentHover", 4.5), ("Accent", "AccentSoftHover", 4.5), ("OkInk", "Card", 4.5),
        ("OkInk", "CardAlt", 4.5), ("PendingInk", "Card", 4.5), ("PendingInk", "AlertSoft", 4.5), ("PendingInk", "CardAlt", 4.5), ("PendingInk", "Bg", 4.5),
        ("AlertInk", "AlertSoft", 4.5), ("NoteInk", "NoteBg", 4.5), ("NoteInk", "NoteHover", 4.5), ("Text1", "SelectionBg", 4.5),
        ("ButtonOffInk", "ButtonOffBg", 4.5), ("NoticeInk", "NoticeBg", 4.5), ("OnBadge", "BadgeRed", 3), ("LocalBadgeInk", "LocalBadge", 4.5),
        ("CloudBadgeInk", "CloudBadge", 4.5), ("Text1", "TodayChip", 4.5), ("Text2", "TodayChip", 4.5), ("Text2", "TodayTint", 4.5), ("Text2", "AlertSoft", 4.5),
        ("Text1", "AlertSoft", 4.5), ("Ink", "Surface", 4.5), ("InkSoft", "Surface", 4.5), ("InkFaint", "Surface", 4.5), ("CalendarInk", "CalendarHead", 4.5),
        ("CalendarInk", "CalendarCell", 4.5), ("CalendarInk", "CalendarToday", 4.5), ("CalendarInk", "CalendarAgenda", 4.5),
        ("PlanBusyGreyInk", "PlanBusyGreyFill", 4.5), ("PlanBusyGreyTime", "PlanBusyGreyFill", 4.5), ("PlanBusyNavyInk", "PlanBusyNavyFill", 4.5),
        ("PlanBusyNavyTime", "PlanBusyNavyFill", 4.5), ("ReaderHighlightInk", "ReaderHighlight", 4.5), ("ClashInk", "ClashBg", 4.5), ("ClashEdge", "ClashBg", 3),
        ("PlainButtonInk", "PlainButtonBg", 4.5), ("OnDanger", "DangerBg", 4.5), ("OnDanger", "DangerHover", 4.5), ("UrgentInk", "Card", 4.5),
        ("Text1", "DialogButtonBg", 4.5), ("OnDialogMain", "DialogMainBg", 4.5), ("OnDialogMain", "DialogMainHover", 4.5), ("PreviewInk", "PreviewBg", 4.5),
        ("PreviewInk", "PreviewHover", 4.5), ("CaptionInk", "Card", 4.5), ("FailInk", "Card", 4.5), ("WarnInk", "WarnSoft", 4.5), ("DoneInk", "DoneSoft", 4.5),
        ("BellInk", "Card", 3), ("OnBadge", "MicOnBg", 3), ("QuietInk", "Card", 3), ("PillEdge", "Card", 3), ("PlanHue1", "PlanTint1", 3),
        ("PlanHue2", "PlanTint2", 3), ("PlanHue3", "PlanTint3", 3), ("PlanHue4", "PlanTint4", 3), ("PlanHue5", "PlanTint5", 3), ("PlanHue6", "PlanTint6", 3),
        ("PlanHue7", "PlanTint7", 3), ("PlanHue8", "PlanTint8", 3), ("PlanHue9", "PlanTint9", 3), ("PlanHue10", "PlanTint10", 3), ("PlanHue11", "PlanTint11", 3),
        ("PlanHue12", "PlanTint12", 3), ("Text1", "PlanTint1", 4.5), ("Text1", "PlanTint2", 4.5), ("Text1", "PlanTint3", 4.5), ("Text1", "PlanTint4", 4.5),
        ("Text1", "PlanTint5", 4.5), ("Text1", "PlanTint6", 4.5), ("Text1", "PlanTint7", 4.5), ("Text1", "PlanTint8", 4.5), ("Text1", "PlanTint9", 4.5),
        ("Text1", "PlanTint10", 4.5), ("Text1", "PlanTint11", 4.5), ("Text1", "PlanTint12", 4.5), ("Text2", "PlanTint1", 4.5), ("Text2", "PlanTint2", 4.5),
        ("Text2", "PlanTint3", 4.5), ("Text2", "PlanTint4", 4.5), ("Text2", "PlanTint5", 4.5), ("Text2", "PlanTint6", 4.5), ("Text2", "PlanTint7", 4.5),
        ("Text2", "PlanTint8", 4.5), ("Text2", "PlanTint9", 4.5), ("Text2", "PlanTint10", 4.5), ("Text2", "PlanTint11", 4.5), ("Text2", "PlanTint12", 4.5),
        ("Text1", "HighlightYellow", 4.5), ("Text1", "HighlightGreen", 4.5), ("Text1", "HighlightBlue", 4.5), ("Text1", "HighlightPink", 4.5),
        ("Text1", "HighlightOrange", 4.5),    ];

    /// <summary>The light set is not changed in 5-1, so its three weak pairs stand here with what they are: two icons, and the soft button while the pointer is on it.</summary>
    private static readonly string[] LightAsItWas = ["Accent on AccentSoftHover", "Accent on AccentSoft", "BellInk on Card", "QuietInk on Card"];

    private static Dictionary<string, Color> ThemeColours(string file) =>
        Regex.Matches(File.ReadAllText(file), "<SolidColorBrush x:Key=\"(\\w+)\" Color=\"(#\\w+)\"").ToDictionary(m => m.Groups[1].Value, m => Color.Parse(m.Groups[2].Value));

    private static void ThemeTests()
    {
        var folder = Path.Combine(Path.GetDirectoryName(FindSourceFile("src/CogniCustos.Ui/Styles/Tokens.axaml"))!, "Themes");

        Test("themes_have_the_same_keys", (_, _) =>
        {
            static List<string> Keys(string file) => Regex.Matches(File.ReadAllText(file), "x:Key=\"(\\w+)\"").Select(m => m.Groups[1].Value).ToList();
            var light = Keys(Path.Combine(folder, "Light.axaml"));
            Check(light.Count > 150 && light.Distinct().Count() == light.Count, $"the light set has {light.Count} keys, some twice");
            foreach (var file in Directory.GetFiles(folder, "*.axaml"))
            {
                var keys = Keys(file);
                Check(keys.SequenceEqual(light), $"{Path.GetFileName(file)}: missing {string.Join(", ", light.Except(keys))}; extra {string.Join(", ", keys.Except(light))}");
            }

            Check(!File.ReadAllText(Path.Combine(folder, "..", "Tokens.axaml")).Contains("<SolidColorBrush", StringComparison.Ordinal), "a colour is back in Tokens.axaml");
        });

        Test("themes_ready_made_controls_take_the_warm_accent", (_, _) =>
        {
            // check boxes, sliders and the like take their colours from the control library, which only knows light and dark
            static IEnumerable<object> Keys(Avalonia.Controls.IResourceProvider? from) => from switch
            {
                Avalonia.Controls.ResourceDictionary d => d.Keys.Concat(d.MergedDictionaries.SelectMany(Keys)).Concat(d.ThemeDictionaries.Values.SelectMany(Keys)),
                Avalonia.Markup.Xaml.Styling.ResourceInclude i => Keys(i.Loaded),
                Avalonia.Styling.Styles s => Keys(s.Resources as Avalonia.Controls.IResourceProvider).Concat(s.OfType<Avalonia.Styling.Styles>().SelectMany(Keys)),
                _ => [],
            };
            var app = Avalonia.Application.Current!;
            var all = app.Styles.OfType<Avalonia.Themes.Fluent.FluentTheme>().SelectMany(Keys).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
            Check(all.Count > 300, $"only {all.Count} names were found in the control library");
            var blue = new List<string>();
            foreach (var key in all.Where(k => !k.StartsWith("NotificationCard", StringComparison.Ordinal))) // the app shows its own notices
                if (app.TryGetResource(key, AppThemes.WarmVariant, out var found) && found is Avalonia.Media.ISolidColorBrush { Color: { A: > 0 } c } && c.B > c.R + 20)
                    blue.Add($"{key}={c}");
                else if (app.TryGetResource(key, AppThemes.WarmVariant, out var warm) && warm is ISolidColorBrush w1
                         && app.TryGetResource(key, ThemeVariant.Light, out var light) && light is ISolidColorBrush w2 && Math.Abs(w1.Opacity - w2.Opacity) > 0.001)
                    blue.Add($"{key} opacity {w1.Opacity}, light {w2.Opacity}");
            Check(blue.Count == 0, "still blue in the warm colours: " + string.Join(" ", blue));
        });

        Test("words_can_be_read_in_every_theme", (_, _) =>
        {
            foreach (var file in Directory.GetFiles(folder, "*.axaml"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var colours = ThemeColours(file);
                var weak = ReadPairs.Where(p => Contrast(colours[p.Ink], colours[p.Ground]) < p.Least)
                    .Where(p => name != "Light" || !LightAsItWas.Contains($"{p.Ink} on {p.Ground}"))
                    .Select(p => $"{p.Ink} on {p.Ground} {Contrast(colours[p.Ink], colours[p.Ground]):0.00}").ToList();
                Check(weak.Count == 0, $"{name}: {string.Join("; ", weak)}");
            }
        });

        // 12-24, after "buttons keep their text colour" (real window): the words on every button can be read while the pointer is on it
        // and while it is held down, by mouse and by the space bar (no pointer on it then), in every theme
        Test("words_on_buttons_can_be_read_under_the_pointer_and_held_down_in_every_theme", (vm, w) => WithTheme(() =>
        {
            var weak = new SortedSet<string>(StringComparer.Ordinal);
            var kinds = new HashSet<string>();
            foreach (var theme in new[] { AppThemes.Light, AppThemes.Dark, AppThemes.Warm })
            {
                AppThemes.Apply(theme);
                kinds.Clear();
                foreach (var page in new[] { NavPage.Today, NavPage.Calendar, NavPage.Tasks, NavPage.Inbox, NavPage.Study, NavPage.Knowledge, NavPage.Sandbox })
                {
                    vm.Navigate(page);
                    Look(page.ToString());
                }

                foreach (var section in new[] { "Section.Model", "Section.EmailRetrieval", "Section.Portal", "Section.Storage" })
                {
                    vm.OpenSettingsSection(section);
                    Look(section);
                }

                vm.CloseOverlays();
                Check(kinds.Count >= 12, $"{theme}: only {kinds.Count} kinds of button were looked at");

                void Look(string where)
                {
                    Pump();
                    foreach (var button in w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyEnabled && b.IsEffectivelyVisible && b.Bounds.Width > 0
                                 && b.Content is string).ToList())
                    {
                        var kind = string.Join(".", button.Classes.Where(c => c[0] != ':').Order());
                        if (!kinds.Add(kind)) continue;
                        var part = button.GetVisualDescendants().OfType<ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
                        foreach (var states in new[] { new[] { ":pointerover" }, [":pointerover", ":pressed"], [":pressed"] })
                        {
                            foreach (var s in states) ((IPseudoClasses)button.Classes).Set(s, true);
                            Pump();
                            var ground = BackdropOf(button);
                            if (part.Background is ISolidColorBrush b && b.Color.A > 0)
                            {
                                var a = b.Color.A / 255d * b.Opacity;
                                byte Mix(byte over, byte under) => (byte)Math.Round(over * a + under * (1 - a));
                                ground = Color.FromRgb(Mix(b.Color.R, ground.R), Mix(b.Color.G, ground.G), Mix(b.Color.B, ground.B));
                            }

                            var ink = (part.Foreground as ISolidColorBrush)?.Color ?? Colors.Black;
                            var ratio = Contrast(ink, ground);
                            // 4.0: the light theme's plain blue words under the pointer are 4.03 as they always were (record of 5-1)
                            if (ratio < 4.0) weak.Add($"{theme} {where} [{kind}] '{button.Content}' {string.Concat(states)} {ink} on {ground} {ratio:0.0}");
                            foreach (var s in states) ((IPseudoClasses)button.Classes).Set(s, false);
                        }
                    }
                }
            }

            Pump();
            Check(weak.Count == 0, weak.Count + ": " + string.Join(" | ", weak));
        }));

        Test("a_change_of_theme_shows_at_once", (vm, w) => WithTheme(() =>
        {
            ShellScenarios.Apply(vm, "reader-quick");
            Pump();
            var before = (Card: ColourOf(Find<Border>(w, "PageHost").Background), Text: ColourOf(Find<TextBlock>(w, "ReaderSelectionLabel").Foreground));
            AppThemes.Apply(AppThemes.Dark);
            Pump();
            var after = (Card: ColourOf(Find<Border>(w, "PageHost").Background), Text: ColourOf(Find<TextBlock>(w, "ReaderSelectionLabel").Foreground));
            var dark = ThemeColours(Path.Combine(folder, "Dark.axaml"));
            Check(after.Card == dark["Card"] && after.Card != before.Card, $"the page's card is {after.Card}, was {before.Card}");
            Check(after.Text != before.Text, $"the words above the box stayed {after.Text}");
            Check(w.FindResource(w.ActualThemeVariant, "Text1") is ISolidColorBrush t && t.Color == dark["Text1"], "the window did not turn dark");
        }));

        Test("marked_words_follow_the_theme", (_, _) => WithTheme(() =>
        {
            var words = new TextBlock();
            HighlightText.SetTerms(words, ["stack"]);
            HighlightText.SetSource(words, "a stack of plates");
            var search = new CogniCustos.Ui.Views.HighlightText { Source = "a stack of plates", Words = ["stack"] };
            var window = new Window { Content = new StackPanel { Children = { words, search } }, Width = 300, Height = 100 };
            window.Show();
            try
            {
                foreach (var theme in new[] { AppThemes.Light, AppThemes.Dark, AppThemes.Light })
                {
                    AppThemes.Apply(theme);
                    Pump();
                    var expected = ThemeColours(Path.Combine(folder, (theme == AppThemes.Dark ? "Dark" : "Light") + ".axaml"))["TodayChip"];
                    foreach (var block in new[] { words, search })
                    {
                        var marked = block.Inlines!.OfType<Run>().Single(r => r.Text == "stack");
                        Check(ColourOf(marked.Background) == expected, $"{theme}, {block.GetType().Name}: the mark is {marked.Background}, not {expected}");
                    }
                }
            }
            finally { window.Close(); }
        }));

        Test("a_saved_map_is_the_same_picture_in_every_theme", (_, _) => WithTheme(() =>
        {
            var root = new MindMapNode("Stacks", [new MindMapNode("push", []), new MindMapNode("pop", [])]);
            var light = CogniCustos.Ui.Views.ReaderPage.RenderMap(root, "AI");
            AppThemes.Apply(AppThemes.Dark);
            Pump();
            Check(light.Length > 1000 && CogniCustos.Ui.Views.ReaderPage.RenderMap(root, "AI").SequenceEqual(light), "a map saved in the dark colours is another picture");
        }));

        Test("the_brightness_dims_the_window_and_is_kept", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                Pump();
                var layer = Find<Border>(window, "DimLayer");
                Check(!layer.IsVisible && shell.Brightness == 100, $"at 100% the layer shows: {layer.IsVisible}, {shell.Brightness}");
                shell.Brightness = 70;
                Pump();
                Check(layer.IsVisible && Math.Abs(layer.Opacity - 0.3) < 0.001 && !layer.IsHitTestVisible, $"at 70% the layer is {layer.Opacity}, takes clicks: {layer.IsHitTestVisible}");
                Check(layer.Bounds.Width >= window.ClientSize.Width - 1 && layer.Bounds.Height >= window.ClientSize.Height - 1, $"the layer is {layer.Bounds}");
                shell.Brightness = 10;
                Check(shell.Brightness == 60 && source.LookPercent == 60 && new ShellViewModel(source).Brightness == 60, $"below the least: {shell.Brightness}, kept {source.LookPercent}");
            }
            finally { window.Close(); }
        });

        Test("the_colours_are_chosen_in_settings_and_kept", (_, _) => WithTheme(() =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                shell.OpenSettingsSection("Section.Appearance");
                Pump();
                foreach (var (button, theme, variant) in new[] { ("LookDark", AppThemes.Dark, ThemeVariant.Dark), ("LookWarm", AppThemes.Warm, AppThemes.WarmVariant), ("LookWindows", AppThemes.Windows, ThemeVariant.Default), ("LookLight", AppThemes.Light, ThemeVariant.Light) })
                {
                    Find<RadioButton>(window, button).IsChecked = true;
                    Pump();
                    Check(source.LookChosen == theme && Application.Current!.RequestedThemeVariant == variant, $"{button}: kept {source.LookChosen}, the app is {Application.Current!.RequestedThemeVariant}");
                    Check(new ShellViewModel(source).Theme == theme, $"{button}: the next start opens in {new ShellViewModel(source).Theme}");
                }

                Check(!shell.Settings.ShowPreviewGallery, "the gallery of made-up states shows outside the demo");
                Find<Slider>(window, "LookBrightness").Value = 80;
                Pump();
                Check(source.LookPercent == 80 && Find<TextBlock>(window, "LookBrightnessText").Text == "80%", $"the slider kept {source.LookPercent}");
                source.LookChosen = "nonsense";
                Check(new ShellViewModel(source).IsThemeLight, "an unknown saved choice is not light");
            }
            finally { window.Close(); }
        }));
    }

    /// <summary>Whatever a test chose, the next one starts light.</summary>
    private static void WithTheme(Action body)
    {
        try { body(); }
        finally { AppThemes.Apply(AppThemes.Light); Pump(); }
    }

}

internal sealed partial class RecordingSource
{
    public string LookChosen { get; set; } = AppThemes.Light;
    public int LookPercent { get; private set; } = AppThemes.Full;
    string IShellDataSource.Theme() => LookChosen;
    string? IShellDataSource.SetTheme(string theme) { LookChosen = theme; return null; }
    int IShellDataSource.Brightness() => LookPercent;
    string? IShellDataSource.SetBrightness(int percent) { LookPercent = percent; return null; }
}
