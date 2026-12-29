using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 25, T6 (S7): on the P1 pages, in both languages, at 1280x720 and at the smallest window, a TextBlock that neither
/// wraps nor trims gets at least the width its text needs, and is not pushed past the edge of a panel that clips it.
/// Text cut off on purpose goes on the allow list with the reason.
/// </summary>
internal static partial class Program
{
    /// <summary>The P1 pages of design 25, section 4.2: the state for each language (null: the same state, the language set first).</summary>
    private static readonly (string Page, string En, string Zh)[] CutOffStates =
    [
        ("today", "home", "home-zh"),
        ("assistant", "assistant", "assistant-zh"),
        ("chat", "chat", "chat-note-zh"),
        ("chat-picture", "chat-picture", "chat-picture"), // a picture sent with no words: its read text and the sample answer
        ("to-confirm", "inbox", "inbox-zh"),
        ("to-confirm-mail", "inbox-mail", "inbox-mail"),
        ("calendar", "calendar", "calendar-zh"),
        ("calendar-clash", "calendar-clash", "calendar-clash"), // design 31, R11: the hint under the add form's two times
        ("calendar-day-clash", "calendar-day-clash", "calendar-day-clash"), // design 31, R13: the mark after the time of two rows
        ("revise-clash", "revise-clash", "revise-clash"), // design 31, R11: the hint in the edit form of a waiting item
        ("tasks", "tasks", "tasks-zh"),
        ("knowledge", "knowledge-en", "knowledge-zh"),
        ("knowledge-reading", "knowledge-reading-en", "knowledge-reading-zh"), // design 53, row 10
        ("knowledge-aside", "knowledge-aside-en", "knowledge-aside-zh"), // design 53, row 10
        ("study", "study", "study-zh"),
        ("practice", "practice", "practice-zh"), // design 47, 3-1
        ("practice-wrong", "practice-wrong", "practice-wrong-zh"),
        ("practice-choice", "practice-choice", "practice-choice-zh"),
        ("practice-done", "practice-done", "practice-done-zh"),
        ("cards-pick", "cards-pick", "cards-pick-zh"), // 3-3
        ("cards", "cards", "cards-zh"),
        ("cards-open", "cards-open", "cards-open-zh"),
        ("cards-cover", "cards-cover", "cards-cover-zh"),
        ("cards-shown", "cards-shown", "cards-shown-zh"),
        ("cards-done", "cards-done", "cards-done-zh"),
        ("reader", "reader", "reader-zh"),
        ("reader-quick", "reader-quick", "reader-quick-zh"),
        ("portal", "portal-done", "portal-done"),
        ("settings-model", "settings-model", "settings-model-zh"),
        ("settings-reader", "settings-reader", "settings-reader-zh"),
        ("settings-mail", "settings-email", "settings-email-zh"),
        ("settings-web", "settings-web", "settings-web-zh"),
        ("settings-portal", "portal-signedin", "portal-signedin"),
        ("settings-privacy", "settings-privacy", "settings-privacy-zh"),
        ("settings-shortcuts", "settings-shortcuts-en", "settings-shortcuts-zh"), // design 45, 1-7 D
        ("settings-software", "settings-software-en", "settings-software-zh"), // design 45, 1-7 B
        ("settings-offline", "settings-offline-en", "settings-offline-zh"), // design 45, 1-7 C
        ("settings-storage", "settings-storage-en", "settings-storage-zh"), // design 45, 1-7 A
        ("settings-storage-armed", "settings-storage-armed-en", "settings-storage-armed-zh"), // design 45, 1-7 A
        ("settings-storage-none", "settings-storage-none-en", "settings-storage-none-zh"), // design 45, 1-7 A; 53 #4
        ("settings-storage-many", "settings-storage-many-en", "settings-storage-many-zh"), // design 45, 1-7 A; 53 #23
        ("settings-move", "settings-move-en", "settings-move-zh"), // design 49, 5-4
        ("settings-move-done", "settings-move-done-en", "settings-move-done-zh"), // design 49, 5-4
    ];

    /// <summary>Text cut off on purpose: the element's name (or its text) and why. Empty until a case needs one.</summary>
    private static readonly Dictionary<string, string> CutOffAllowed = new(StringComparer.Ordinal);

    /// <summary>
    /// Cut off, and the fix is a layout change for line B (design 25, S7: shorter words first, a width value by line A, a bigger
    /// layout change listed for line B). Printed on every run so they are not forgotten; remove a line once it is fixed.
    /// </summary>
    private static readonly Dictionary<string, string> CutOffForLineB = new(StringComparer.Ordinal)
    {
    };

    private static void CutOffTests()
    {
        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        {
            Test($"no_text_is_cut_off_in_either_language_{width}x{height}", (_, _) =>
            {
                var found = new List<string>();
                foreach (var (page, en, zh) in CutOffStates)
                foreach (var (code, state) in new[] { (Localizer.English, en), (Localizer.Chinese, zh) })
                    found.AddRange(CutOffIn(state, code, width, height).Select(f => $"{page}/{(code == Localizer.Chinese ? "zh" : "en")}: {f}"));
                foreach (var f in found) Console.WriteLine("      " + f);
                Check(found.Count == 0, $"{found.Count} piece(s) of text are cut off (listed above)");
            });
        }

        // the 12-11 screenshot pass found the privacy page's data-folder block still in English after switching to Chinese:
        // a visible text that is exactly the other language's value of a key (and differs from this language's) is left over
        Test("no_interface_text_left_in_the_other_language_1280x720", (_, _) =>
        {
            var found = new List<string>();
            foreach (var (page, en, zh) in CutOffStates)
            foreach (var (code, state) in new[] { (Localizer.English, en), (Localizer.Chinese, zh) })
            {
                var mixed = new List<string>();
                CutOffIn(state, code, 1280, 720, mixed);
                found.AddRange(mixed.Select(f => $"{page}/{(code == Localizer.Chinese ? "zh" : "en")}: {f}"));
            }
            foreach (var f in found.Distinct()) Console.WriteLine("      " + f);
            Check(found.Count == 0, $"{found.Count} text(s) are in the other language (listed above)");
        });

        // 12-11 review, m8: the search box gives its right padding to the placeholder only while nothing is typed
        Test("search_box_keeps_room_for_the_clear_button_once_text_is_typed", (vm, w) =>
        {
            var box = w.GetVisualDescendants().OfType<TextBox>().First(t => t.Name == "SearchBox");
            var empty = box.Padding.Right;
            vm.Search.Query = "made-up words";
            Pump();
            var typed = box.Padding.Right;
            var clear = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "SearchClear");
            vm.Search.Query = "";
            Pump();
            Console.WriteLine($"      right padding: empty {empty}, typed {typed}, empty again {box.Padding.Right}; clear button shown {clear.IsVisible}");
            Check(empty == 14 && typed == 32 && box.Padding.Right == 14, "14 without text, 32 with text (room for the clear button)");
        });

        // 12-11 review, m8 and m9: the stricter judgement reports what the old one let through, in a small made-up window
        Test("t6_judgement_reports_squeezed_text_and_text_past_a_page_that_does_not_scroll_sideways", (_, _) =>
        {
            const string Long = "A made-up label that is far too long for this small window";
            static TextBlock Label(string name) => new() { Name = name, Text = Long, TextWrapping = TextWrapping.NoWrap };
            static Control Sideways(string name, Avalonia.Controls.Primitives.ScrollBarVisibility bar) => new ScrollViewer
            {
                Height = 40, HorizontalScrollBarVisibility = bar,
                Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { new TextBlock { Text = "Start" }, Label(name) } },
            };
            var squeezed = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 40 };
            var zero = Label("CaseZeroWidth");
            squeezed.Children.Add(zero);
            var wide = new Border { MinWidth = 600 };
            Grid.SetColumn(wide, 1);
            squeezed.Children.Add(wide);

            var window = new Window
            {
                Width = 400, Height = 300,
                Content = new StackPanel
                {
                    Children =
                    {
                        Sideways("CaseDisabled", Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled),
                        Sideways("CaseHidden", Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden),
                        Sideways("CaseScrolls", Avalonia.Controls.Primitives.ScrollBarVisibility.Auto),
                        squeezed,
                    },
                },
            };
            window.Show();
            for (var i = 0; i < 12; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }

            try
            {
                var labels = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name?.StartsWith("Case", StringComparison.Ordinal) == true).ToList();
                var now = labels.Where(t => CutOffProblem(t, window) is not null).Select(t => t.Name!).OrderBy(n => n, StringComparer.Ordinal).ToList();
                var before = labels.Where(t => CutOffProblem(t, window, legacy: true) is not null).Select(t => t.Name!).ToList();
                foreach (var t in labels) Console.WriteLine($"      {t.Name}: width {t.Bounds.Width:0}; now {CutOffProblem(t, window) ?? "fine"}; before {CutOffProblem(t, window, legacy: true) ?? "fine"}");
                Check(labels.Count == 4, $"the four made-up labels are in the window ({labels.Count})");
                Check(zero.Bounds.Width <= 0, $"the '*' column is squeezed to nothing ({zero.Bounds.Width:0})");
                Check(now.SequenceEqual(["CaseDisabled", "CaseHidden", "CaseZeroWidth"]), $"the new judgement reports the three, not the one that scrolls ({string.Join(", ", now)})");
                Check(before.Count == 0, $"the old judgement let all of them through ({string.Join(", ", before)})");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }
        });
    }

    /// <summary>Per language: the texts that belong only to the other language (its value for a key whose value here differs).</summary>
    private static Dictionary<string, HashSet<string>>? _otherLanguageTexts;

    private static HashSet<string> OtherLanguageTexts(string language)
    {
        if (_otherLanguageTexts is null)
        {
            static Dictionary<string, string> Read(string file) => System.Text.RegularExpressions.Regex
                .Matches(File.ReadAllText(FindSourceFile(file)), "<x:String x:Key=\"([^\"]+)\">([^<]*)</x:String>")
                .GroupBy(m => m.Groups[1].Value).ToDictionary(g => g.Key, g => System.Net.WebUtility.HtmlDecode(g.First().Groups[2].Value));
            var zh = Read("src/CogniCustos.Ui/Resources/Lang.zh.axaml");
            var en = Read("src/CogniCustos.Ui/Resources/Lang.en.axaml");
            var ms = Read("src/CogniCustos.Ui/Resources/Lang.ms.axaml");
            static bool Plain(string v) => v.Trim().Length > 1 && !v.Contains('{');
            var zhAll = zh.Values.ToHashSet(StringComparer.Ordinal);
            var enAll = en.Values.ToHashSet(StringComparer.Ordinal);
            var msAll = ms.Values.ToHashSet(StringComparer.Ordinal);
            _otherLanguageTexts = new()
            {
                // shown in Chinese, an English-only value is left over; shown in English, a Chinese-only value
                [Localizer.Chinese] = en.Where(p => Plain(p.Value) && !zhAll.Contains(p.Value)).Select(p => p.Value).ToHashSet(StringComparer.Ordinal),
                [Localizer.English] = zh.Where(p => Plain(p.Value) && !enAll.Contains(p.Value)).Select(p => p.Value).ToHashSet(StringComparer.Ordinal),
                // shown in Malay, an English value whose Malay differs (design 49, 5-2)
                [Localizer.Malay] = en.Where(p => Plain(p.Value) && !msAll.Contains(p.Value)).Select(p => p.Value).ToHashSet(StringComparer.Ordinal),
            };
        }

        return _otherLanguageTexts[language];
    }

    /// <summary>One state in one language at one size: every cut-off text, as "name 'text' needs N, gets M".</summary>
    private static List<string> CutOffIn(string state, string language, int width, int height, List<string>? mixed = null, string? then = null)
    {
        Localizer.SetLanguage(Localizer.English);
        var vm = new ShellViewModel();
        // the language check opens the window in the other language and switches, as the 中/EN button does
        vm.ApplyLanguage(mixed is null ? language : language == Localizer.Chinese ? Localizer.English : Localizer.Chinese);
        var window = new ShellWindow(vm) { Width = width, Height = height };
        window.Show();
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }

        if (mixed is not null) vm.ApplyLanguage(language);

        ShellScenarios.Apply(vm, state);
        if (then is not null) vm.ApplyLanguage(then); // a state sets its own language; this one is switched to with everything open
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }

        var found = new List<string>();
        try
        {
            if (mixed is not null)
            {
                var other = OtherLanguageTexts(then ?? language);
                foreach (var tb in window.GetVisualDescendants().OfType<TextBlock>())
                    if (tb.IsEffectivelyVisible && tb.Text is { } t && other.Contains(t.Trim()))
                        mixed.Add($"{state} {Describe(tb)} '{Short(t)}'");
                return found;
            }

            foreach (var tb in window.GetVisualDescendants().OfType<TextBlock>())
            {
                if (!tb.IsEffectivelyVisible || tb.TextWrapping != TextWrapping.NoWrap) continue;
                var text = tb.Text;
                if (string.IsNullOrWhiteSpace(text) || tb.Bounds.Height <= 0) continue;
                var name = Describe(tb);
                if (CutOffAllowed.ContainsKey(name) || CutOffAllowed.ContainsKey(text)) continue;

                var problem = (tb.TextTrimming == TextTrimming.None ? CutOffProblem(tb, window) : SqueezedProblem(tb)) is { } p ? $"{state} {p}" : null;
                if (problem is null) continue;
                if (CutOffForLineB.TryGetValue(name, out var why)) Console.WriteLine($"      left for line B: {problem} ({why})");
                else found.Add(problem);
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }

        return found;
    }

    /// <summary>
    /// T6's judgement for one visible NoWrap, untrimmed TextBlock: null when all of its text can be seen, otherwise what is wrong.
    /// The 12-11 review (m8, m9) made it stricter; <paramref name="legacy"/> keeps the old judgement only for the test that proves
    /// the difference:
    /// - m9: a text squeezed to width 0 is reported (it used to be skipped);
    /// - m8: a scrolling area stops the search for a clipping parent only when it scrolls sideways (Auto or Visible); with
    ///   sideways scrolling Disabled or Hidden its viewport clips like any other parent (it used to count as "can be scrolled to").
    /// </summary>
    private static string? CutOffProblem(TextBlock tb, Visual root, bool legacy = false)
    {
        var text = tb.Text ?? string.Empty;
        if (legacy && tb.Bounds.Width <= 0) return null;
        var name = Describe(tb);
        using var layout = new TextLayout(text, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, null);
        var need = layout.WidthIncludingTrailingWhitespace + tb.Padding.Left + tb.Padding.Right;
        if (need > tb.Bounds.Width + 1) return $"{name} '{Short(text)}' needs {need:0}, gets {tb.Bounds.Width:0}";

        // pushed past the edge of something that clips it (a scrolling area that scrolls sideways does not count: it can be scrolled to)
        var rect = Rect(tb, root);
        foreach (var clip in tb.GetVisualAncestors().OfType<Visual>())
        {
            if (legacy && clip is ScrollContentPresenter or ScrollViewer) break;
            if (clip is ScrollContentPresenter presenter && SidewaysScroll(presenter)) break;
            if (clip is ScrollViewer viewer && viewer.HorizontalScrollBarVisibility is Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                    or Avalonia.Controls.Primitives.ScrollBarVisibility.Visible) break;
            if (!clip.ClipToBounds && clip != root && clip is not ScrollContentPresenter) continue;
            var box = Rect(clip, root);
            if (rect.Right > box.Right + 1 || rect.Left < box.Left - 1)
                return $"{name} '{Short(text)}' runs past {Describe(clip)} ({rect.Left:0}-{rect.Right:0} in {box.Left:0}-{box.Right:0})";
        }

        return null;

        static bool SidewaysScroll(ScrollContentPresenter presenter) =>
            presenter.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() is { } owner
            && owner.HorizontalScrollBarVisibility is Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
                or Avalonia.Controls.Primitives.ScrollBarVisibility.Visible;
    }

    /// <summary>A title that ends in "…" on purpose is still lost when hardly a letter is left of it (12-17, line E's note): under two letters' width.</summary>
    private static string? SqueezedProblem(TextBlock tb)
    {
        using var layout = new TextLayout(tb.Text ?? string.Empty, new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize, null);
        var need = layout.WidthIncludingTrailingWhitespace;
        return tb.Bounds.Width < Math.Min(need - 1, tb.FontSize * 2) ? $"{Describe(tb)} '{Short(tb.Text ?? string.Empty)}' needs {need:0}, only {tb.Bounds.Width:0} left before its dots" : null;
    }

    private static string Describe(Visual v)
    {
        for (var at = v; at is not null; at = at.GetVisualParent())
            if (at is Control { Name: { Length: > 0 } named }) return at == v ? named : $"{named}>{v.GetType().Name}";
        return v.GetType().Name;
    }

    private static string Short(string text) => text.Length <= 40 ? text : text[..40] + "…";
}
