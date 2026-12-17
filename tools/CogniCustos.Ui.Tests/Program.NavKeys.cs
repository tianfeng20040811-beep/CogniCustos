using Avalonia.Input;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Ctrl+1 to Ctrl+7 follow the navigation icons from top to bottom (open question 743, line D 12-17: the knowledge
/// icon, fifth from the top, had no key, and Ctrl+5 opened the sixth icon, the pending proposals).
/// </summary>
internal static partial class Program
{
    private static void NavKeyTests()
    {
        Test("nav_ctrl_numbers_follow_the_icons_from_top_to_bottom", (vm, _) =>
        {
            var icons = vm.NavLearning.Concat(vm.NavAi).ToList();
            Check(icons.Count == 7, $"{icons.Count} navigation icons, not 7");
            var view = new ShellView { DataContext = vm };
            var pageKeys = view.KeyBindings.Where(b => b.Gesture.KeyModifiers == KeyModifiers.Control && b.Gesture.Key is >= Key.D1 and <= Key.D9).ToList();
            Check(pageKeys.Count == icons.Count, $"{pageKeys.Count} Ctrl+number keys for {icons.Count} icons");
            for (var i = 0; i < icons.Count; i++)
            {
                var number = i + 1;
                var key = pageKeys.SingleOrDefault(b => b.Gesture.Key == Key.D1 + i);
                Check(key is not null, $"no Ctrl+{number}");
                Check(key!.CommandParameter as string == icons[i].Page.ToString(), $"Ctrl+{number} opens {key.CommandParameter}, but icon {number} is {icons[i].Page}");
                Check(icons[i].Tooltip.EndsWith($" · Ctrl+{number}", StringComparison.Ordinal), $"icon {number} ({icons[i].Page}) says '{icons[i].Tooltip}'");
                vm.NavigateCommand.Execute(key.CommandParameter); // what the key binding runs
                Check(icons[i].IsActive && icons.Count(n => n.IsActive) == 1, $"Ctrl+{number} did not leave icon {number} ({icons[i].Page}) as the only one lit");
            }

            // the help line names the same range in both languages
            var before = Localizer.Current;
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var help = Localizer.Get("Help.Keys");
                    Check(help.Contains("Ctrl+1", StringComparison.Ordinal) && help.Contains("Ctrl+7", StringComparison.Ordinal) && !help.Contains("Ctrl+6 ", StringComparison.Ordinal),
                        $"{language} help line: {help}");
                }
            }
            finally
            {
                Localizer.SetLanguage(before);
            }
        });
    }
}
