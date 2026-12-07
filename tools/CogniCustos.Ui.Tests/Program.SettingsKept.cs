using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// User test 12-06, round 2: the language was set to Chinese, the app was opened again and it was English. A start
/// with a saved choice shows that choice, and opening the window and the settings page writes nothing back.
/// </summary>
internal static partial class Program
{
    private static void SettingsKeptTests()
    {
        Test("saved_chinese_opens_chinese_and_is_not_written_back", (_, w) =>
        {
            // what the app does at start with "zh-CN" in the settings (AppRuntime.StartLanguage): it means Chinese
            Localizer.SetLanguage(Localizer.Match("zh-CN") ?? Localizer.English);
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();

            Check(Localizer.Current == Localizer.Chinese, $"the start language is {Localizer.Current}");
            var today = Localizer.Get("Nav.Today");
            Check(today == "今天", $"the dictionary is not the Chinese one: {today}");
            Check(w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == today && t.IsEffectivelyVisible), "the left navigation is not in Chinese");
            Check(shell.CurrentLanguageCode == Localizer.Code(Localizer.Chinese), $"the picker shows {shell.CurrentLanguageCode}");
            Check(shell.Languages.First(o => o.Code == Localizer.Chinese).IsActive, "the menu does not mark Chinese");

            // the picker opened and closed again without a choice, and every settings page shown once
            shell.ToggleLanguageMenuCommand.Execute(null);
            Pump();
            shell.ToggleLanguageMenuCommand.Execute(null);
            foreach (var key in shell.Settings.Sections.Select(s => s.Key).ToList())
            {
                shell.OpenSettingsSection(key);
                Pump();
            }

            Check(source.Languages.Count == 0, $"the start wrote a language back: {string.Join(",", source.Languages)}");
            Check(Localizer.Current == Localizer.Chinese, "something switched the language back");

            Check(Localizer.Match("zh") == "zh" && Localizer.Match("ZH_hans") == "zh" && Localizer.Match("en-US") == "en"
                  && Localizer.Match("fr") is null && Localizer.Match(" ") is null, "a saved code is not matched to a language the app has");
        });

        // user test 12-06, round 2 follow-up: nothing saved → the system's language; a saved choice always wins
        Test("first_start_follows_the_system_language_and_a_saved_choice_wins", (_, w) =>
        {
            var zhCn = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
            var enUs = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Check(Localizer.StartChoice(null, zhCn) == Localizer.Chinese, "nothing saved on Chinese Windows did not give Chinese");
            Check(Localizer.StartChoice("", enUs) == Localizer.English, "nothing saved on English Windows did not give English");
            Check(Localizer.StartChoice("en", zhCn) == Localizer.English, "a saved English lost to Chinese Windows");
            Check(Localizer.StartChoice("zh", enUs) == Localizer.Chinese, "a saved Chinese lost to English Windows");
            Check(Localizer.StartChoice(null, System.Globalization.CultureInfo.GetCultureInfo("zh-TW")) == Localizer.Chinese
                  && Localizer.StartChoice(null, System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) == Localizer.English
                  && Localizer.StartChoice(null, System.Globalization.CultureInfo.InvariantCulture) == Localizer.English
                  && Localizer.StartChoice("fr", zhCn) == Localizer.Chinese, "other systems or an unknown saved code are not handled");

            // the window opened in the system's choice shows Chinese and does not write the language again
            Localizer.SetLanguage(Localizer.StartChoice(null, zhCn));
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            Check(Localizer.Current == Localizer.Chinese && Localizer.Get("Nav.Today") == "今天", $"the window opened in {Localizer.Current}");
            Check(source.Languages.Count == 0, $"the window wrote a language: {string.Join(",", source.Languages)}");
        });

        Test("opening_every_settings_page_writes_no_setting_back", (_, w) =>
        {
            var source = new RecordingSource();
            source.SetGpu(true);
            source.SetUseThunderbird(false);
            source.Daily = new PortalDailyInfo(true, true, PortalDailyState.WaitingTime, null, 0);
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();

            foreach (var key in shell.Settings.Sections.Select(s => s.Key).ToList())
            {
                shell.OpenSettingsSection(key);
                Pump();
            }

            Check(source.Gpu, "opening the settings turned the graphics card off");
            Check(!source.ThunderbirdEnabled, "opening the settings turned Thunderbird on");
            Check(source.DailySet is null && shell.PortalDailyOn, $"opening the settings wrote the daily portal read ({source.DailySet}) or shows it unticked ({shell.PortalDailyOn})");
            Check(shell.Settings.Model.GpuOn, "the model page shows the graphics card off");
            Check(!shell.Settings.EmailRetrieval.ThunderbirdOn, "the mail page shows Thunderbird on");
            Check(source.ChoicesMade.Count == 0, $"opening the settings chose a model: {string.Join(",", source.ChoicesMade)}");
            Check(source.Languages.Count == 0, "opening the settings wrote a language");
        });
    }
}
