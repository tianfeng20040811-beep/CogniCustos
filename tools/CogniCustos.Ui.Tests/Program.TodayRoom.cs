using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 12-10 rulings on the window-size screenshots: on the today page the reminder cards take a column of their own, so
/// they never cover the next 7 days or its two buttons; a narrow to-confirm row puts its buttons under the facts.
/// </summary>
internal static partial class Program
{
    /// <summary>12-11 (line C): every navigation label on one line, whole, inside its button, in Chinese and English.</summary>
    private static void AssertNavOneLine(ShellViewModel vm, ShellWindow w)
    {
        foreach (var language in new[] { Localizer.English, Localizer.Chinese })
        {
            vm.SetLanguageCommand.Execute(language);
            Pump();
            var labels = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("navLabel") && t.IsEffectivelyVisible).ToList();
            Check(labels.Count >= 7, $"only {labels.Count} navigation labels show ({language})");
            // each page item active in turn: the active label is SemiBold, so wider (line C's knowledge-en shot)
            var activeLabels = new List<TextBlock>();
            foreach (var item in vm.NavLearning.Concat(vm.NavAi))
            {
                item.Command.Execute(null);
                Pump();
                activeLabels.AddRange(w.GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.Classes.Contains("navLabel") && t.IsEffectivelyVisible && t.Text == item.Label));
                CheckNavLabel(activeLabels[^1], w, language);
            }

            foreach (var label in labels) CheckNavLabel(label, w, language);
        }
    }

    private static void CheckNavLabel(TextBlock label, ShellWindow w, string language)
    {
        var button = label.GetVisualAncestors().OfType<Button>().First();
        var lines = label.TextLayout.TextLines.Count;
        var box = Rect(label, w);
        var inside = Rect(button, w);
        Check(lines == 1 && box.Left >= inside.Left - 0.5 && box.Right <= inside.Right + 0.5
              && label.TextLayout.WidthIncludingTrailingWhitespace <= label.Bounds.Width + 0.5,
            $"'{label.Text}' ({language}, {label.FontWeight}) takes {lines} line(s), {label.TextLayout.WidthIncludingTrailingWhitespace:0.#} wide in {label.Bounds.Width:0.#}, box {box} in button {inside}");
    }

    private static void TodayRoomTests()
    {
        foreach (var (width, height) in new[] { (1280, 720), (1366, 768) })
            Test($"nav_labels_stay_on_one_line_in_both_languages_{width}x{height}", (vm, w) => AssertNavOneLine(vm, w), width, height);

        foreach (var (width, height) in new[] { (1366, 768), (884, 600), (1080, 1920), (1920, 1200) })
        {
            Test($"today_reminder_column_keeps_the_strip_buttons_clear_{width}x{height}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                Pump();
                var stack = Find<ItemsControl>(w, "ReminderStack");
                Check(stack.IsEffectivelyVisible && stack.Bounds.Height > 10, "no reminder card is showing");
                Check(vm.TodayMakesRoom, "the today page does not make room for the cards");
                var cards = Rect(stack, w);
                foreach (var name in new[] { "StripPlan", "StripAdd", "StripCard", "PendingCard", "NotesCard" })
                {
                    var c = Find<Control>(w, name);
                    Check(!cards.Intersects(Rect(c, w)), $"the reminder cards {cards} cover {name} {Rect(c, w)} (row margin {vm.TodayRowMargin}, "
                                                          + $"strip margin {Find<Control>(w, "StripCard").Margin}, window {w.Bounds.Width:0})");
                }

                // second ruling: the row under the 7 days is full width and starts below the cards, also after scrolling
                var strip = Rect(Find<Control>(w, "StripCard"), w);
                Check(Rect(Find<Control>(w, "PendingCard"), w).Top >= cards.Bottom - 0.5 && strip.Bottom >= cards.Bottom - 1,
                    $"the row under the 7 days does not start below the cards {cards} (strip {strip})");
                // 12-24: made higher by the cards beside it, the 7 days card had an empty foot under the days
                var days = Rect(Find<ItemsControl>(w, "WeekStrip"), w);
                Check(days.Bottom >= strip.Bottom - 24, $"an empty foot under the days {days} in the 7 days card {strip}");
                var scroll = Find<ScrollViewer>(w, "TodayScroll");
                scroll.Offset = new Vector(0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
                Pump();
                var scrolled = Rect(stack, w);
                foreach (var name in new[] { "PendingCard", "NotesCard", "StripPlan", "StripAdd" })
                    Check(!scrolled.Intersects(Rect(Find<Control>(w, name), w)), $"scrolled, the cards {scrolled} cover {name}");
                scroll.Offset = default;
                Pump();

                // the column goes when the cards do
                foreach (var card in vm.DueReminders.ToList()) card.DismissCommand.Execute(null);
                Pump();
                Check(!vm.TodayMakesRoom && Find<Control>(w, "StripCard").Margin.Right == 0 && Find<Control>(w, "StripCard").MinHeight == 0,
                    "the column stayed after the cards went");
            }, width, height);
        }

        // second ruling: at the bottom of the page every to-confirm button is above the ask pill; on 1366x768 the first
        // row's buttons show without scrolling
        foreach (var (width, height) in new[] { (1366, 768), (884, 600) })
        foreach (var cards in new[] { false, true })
        {
            Test($"today_pending_buttons_clear_the_ask_pill_{width}x{height}{(cards ? "_with_cards" : "")}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, cards ? "reminder-zh" : "home-zh");
                Pump();
                var pill = Rect(Find<Control>(w, "AskPill"), w);
                List<Button> Buttons() => Find<Control>(w, "PendingCard").GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 1).ToList();
                if (width == 1366)
                {
                    var first = Buttons().OrderBy(b => Rect(b, w).Top).First();
                    var r = Rect(first, w);
                    Check(r.Bottom <= pill.Top - 0.5 && r.Bottom <= w.Bounds.Height, $"the first row's button {r} is not in sight above the pill {pill}");
                }

                var scroll = Find<ScrollViewer>(w, "TodayScroll");
                scroll.Offset = new Vector(0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
                Pump();
                foreach (var b in Buttons())
                    Check(!Rect(b, w).Intersects(pill), $"scrolled to the bottom, a button {Rect(b, w)} is under the pill {pill}");
            }, width, height);
        }

        Test("today_pending_row_text_and_buttons_never_overlap_with_the_assistant_open", (vm, w) =>
        {
            vm.AssistantOpen = true;
            Pump();
            AssertPendingApart(w);
        });

        foreach (var (width, height) in new[] { (884, 600), (960, 1040), (1080, 1920) })
        foreach (var cards in new[] { false, true })
        {
            Test($"today_pending_row_text_and_buttons_never_overlap_{width}x{height}{(cards ? "_with_cards" : "")}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, cards ? "reminder-zh" : "home-zh");
                Pump();
                AssertPendingApart(w);
            }, width, height);
        }
    }

    private static void AssertPendingApart(ShellWindow w)
    {
                var pending = Find<Control>(w, "PendingCard");
                var all = pending.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 1 && c.Bounds.Height > 1).ToList();
                var buttons = all.OfType<Button>().ToList();
                var texts = all.Where(c => c is TextBlock or ContentControl && c is not Button)
                    .Where(c => !c.GetVisualAncestors().OfType<Button>().Any()).ToList();
                Check(buttons.Count >= 4 && texts.Count >= 4, $"the to-confirm rows did not show ({buttons.Count} buttons, {texts.Count} texts)");
                foreach (var b in buttons)
                {
                    var br = Rect(b, w).Deflate(0.5);
                    foreach (var t in texts)
                    {
                        var tr = Rect(t, w).Deflate(0.5);
                        Check(!br.Intersects(tr), $"'{(t as TextBlock)?.Text ?? t.Name ?? t.GetType().Name}' {tr} runs under a button {br}");
                    }
                }

                Check(Rect(pending, w).Right <= w.Bounds.Width + 0.5, "the to-confirm card goes past the window");
    }
}
