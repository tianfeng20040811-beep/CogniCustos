using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// User 12-17: on a waiting item, 忽略 sat at the left of a wide button and 确认 was narrower than the other two.
/// The decisions (确认 / 忽略 / 修改) keep one least width and their word in the middle, on Today and on To confirm.
/// </summary>
internal static partial class Program
{
    private static void DecisionButtonTests()
    {
        foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
        {
            Test($"decision_buttons_keep_one_width_and_their_word_in_the_middle_{lang}", (_, w) =>
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                for (var i = 1; i <= 3; i++)
                    source.ExtraRows.Add(new CardItem($"Waiting item {i:00}", "11/29 9am – 10am", "From example.org") { Ref = $"q{i}" });
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();
                CheckDecisions(w, "Today", lang);

                shell.Navigate(NavPage.Inbox);
                Pump();
                CheckDecisions(w, "To confirm", lang);
            });
        }
    }

    private static void CheckDecisions(Window w, string where, string lang)
    {
        var buttons = w.GetVisualDescendants().OfType<Button>()
            .Where(b => b.Classes.Contains("decide") && b.IsEffectivelyVisible && b.Bounds.Width > 0).ToList();
        Check(buttons.Count >= 6, $"{where}: {buttons.Count} decision buttons shown, not two rows of three");
        foreach (var button in buttons)
        {
            Check(button.Bounds.Width >= 63.5, $"{where}: '{button.Content}' is {button.Bounds.Width:0.#} wide, less than 64");
            var word = button.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible);
            var left = word.TranslatePoint(new Point(0, 0), button)!.Value.X;
            var right = button.Bounds.Width - left - word.Bounds.Width;
            Check(Math.Abs(left - right) <= 1.5,
                $"{where}: '{button.Content}' has {left:0.#} on the left of its word and {right:0.#} on the right");
        }

        // in Chinese the three words are as long, so the three buttons of a row are as wide
        if (lang != Localizer.Chinese) return;
        foreach (var row in buttons.GroupBy(b => b.GetVisualParent()))
        {
            var widths = row.Select(b => b.Bounds.Width).ToList();
            Check(widths.Max() - widths.Min() <= 0.5,
                $"{where}: the buttons of one row are {string.Join(" / ", widths.Select(x => x.ToString("0.#")))} wide");
        }
    }
}
