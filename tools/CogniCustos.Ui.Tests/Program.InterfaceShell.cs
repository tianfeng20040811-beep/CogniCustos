using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>12-24, the look of the shell's pages, as line J's check found it.</summary>
internal static partial class Program
{
    private static void InterfaceShellTests()
    {
        static void At(string state, Action<ShellViewModel, ShellWindow> look)
        {
            var vm = new ShellViewModel(new DemoShellDataSource());
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            try { ShellScenarios.Apply(vm, state); Pump(); Pump(); SaveShot(w, "look_" + state); look(vm, w); }
            finally { w.Close(); Localizer.SetLanguage(Localizer.English); }
        }

        Test("a_document_tag_is_not_the_red_of_urgent_mail", (_, _) => At("knowledge-en", (_, w) =>
        {
            var tags = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("tagChip") && b.IsEffectivelyVisible).ToList();
            Check(tags.Count > 0 && tags.All(t => t.Classes.Contains("portal")), $"{tags.Count} tags, {tags.Count(t => !t.Classes.Contains("portal"))} red");
        }));

        Test("the_icon_of_a_filled_button_is_as_light_as_its_words", (_, _) => At("review-cover-zh", (_, w) =>
        {
            var cover = Find<Button>(w, "ReviewCover");
            Check(cover.IsEffectivelyVisible && cover.Classes.Contains("filled"), "the cover button is not in its filled state");
            var inks = cover.GetVisualDescendants().OfType<TextBlock>().Select(t => (t.Foreground as ISolidColorBrush)?.Color).Distinct().ToList();
            Check(inks.Count == 1, "icon and words differ: " + string.Join(", ", inks));
        }));

        Test("today_cards_are_whole_beside_the_open_assistant", (_, _) =>
        {
            foreach (var state in new[] { "home-plan-assistant-zh", "home-portal-assistant" })
                At(state, (_, w) =>
                {
                    var list = w.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible
                        && (c is TextBlock { Text.Length: > 0 } t && t.Classes.Contains("factNote") || c.Name == "PlanThumbNarrow")).ToList();
                    Check(list.Count > 0, $"{state}: neither the note nor the little week is on screen");
                    foreach (var c in list)
                    {
                        var card = c.GetVisualAncestors().OfType<Control>().First(a => a is ItemsControl { DataContext: ShellViewModel });
                        Check(Rect(c, w).Right <= Rect(card, w).Right + 0.5, $"{state}: {c.Name ?? ((TextBlock)c).Text} runs to {Rect(c, w).Right:0}, the card ends at {Rect(card, w).Right:0}");
                    }
                });
        });

        Test("reminder_cards_keep_their_shadow", (_, _) => At("reminder", (_, w) =>
            Check(!Find<ItemsControl>(w, "ReminderStack").ClipToBounds, "the list cuts the cards' shadow at its edge")));

        // the walk of 12-23, table 1.2: with the cards out the strip was 10 short and got a bar to drag, at the size the window opens with
        Test("week_strip_fits_beside_the_reminder_cards", (_, _) => At("reminder", (_, w) =>
        {
            var strip = Find<ScrollViewer>(w, "WeekStripScroll");
            Check(strip.Extent.Width <= strip.Viewport.Width + 0.5, $"the week is {strip.Extent.Width:0} wide in {strip.Viewport.Width:0}");
        }));

        Test("the_pin_stays_where_it_is_when_the_search_opens", (_, _) => At("home", (vm, w) =>
        {
            var pin = Find<Avalonia.Controls.Primitives.ToggleButton>(w, "PinButton");
            var before = Rect(pin, w);
            ShellScenarios.Apply(vm, "search-zh");
            Pump();
            var panel = Rect(Find<Border>(w, "SearchPanel"), w);
            Check(Rect(pin, w) == before, $"the pin moved from {before} to {Rect(pin, w)}");
            Check(Math.Abs(panel.Right - Rect(Find<TextBox>(w, "SearchBox"), w).Right) < 1 && panel.Width >= 519, $"the panel is at {panel}");
        }));

        Test("the_model_names_change_with_the_language", (_, _) => At("home", (vm, w) =>
        {
            foreach (var code in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(code);
                vm.OpenSettingsSection("Section.Model");
                var other = code == Localizer.English ? "内置" : "Built-in";
                PumpUntil(() => !VisibleTexts(w).Any(t => t.Contains(other)));
                var left = VisibleTexts(w).FirstOrDefault(t => t.Contains(other));
                Check(left is null, $"{code}: '{left}' is left in the other language");
                Check(vm.Settings.Model.Roles.Rows.Count > 0, "no rows");
            }
        }));
    }
}
