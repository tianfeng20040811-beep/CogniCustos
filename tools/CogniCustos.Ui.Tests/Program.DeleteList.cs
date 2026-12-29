using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>C13 (design 40, section 10): an answer that carries "cal:day:yyyy-MM-dd" opens the calendar on that day; nothing else does.</summary>
internal static partial class Program
{
    private static void DeleteListTests()
    {
        Test("answer_with_a_day_opens_the_calendar_on_that_day_and_keeps_the_chat", (_, _) =>
        {
            // both interface languages: the page and the day come from the Id, never from the words
            var answers = new[]
            {
                (Localizer.English, "Fri 11 Dec on the Calendar page: delete the entry there.", "Open this day in the calendar"),
                (Localizer.Chinese, "在日历页看 12月11日 周五，要删的那一条在那里删。", "去日历页看这一天"),
            };
            try
            {
                foreach (var (language, answer, pressed) in answers)
                {
                    Localizer.SetLanguage(language);
                    var source = new RecordingSource { NextReply = new AssistantReply(answer, []) { Open = "cal:day:2026-12-11" } };
                    var shell = new ShellViewModel(source);
                    var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                    window.Show();
                    Pump();
                    try
                    {
                        shell.Navigate(NavPage.Tasks);
                        shell.InputText = pressed;
                        shell.SubmitInputCommand.Execute(null);
                        Pump();
                        Check(shell.CurrentPage == NavPage.Calendar, $"{language}: the page is {shell.CurrentPage}, not the calendar");
                        Check(shell.Calendar.SelectedDate == new DateTime(2026, 12, 11), $"{language}: the calendar shows {shell.Calendar.SelectedDate:yyyy-MM-dd}");
                        Check(shell.AssistantOpen && shell.Chat.Last().Text == answer, $"{language}: the answer is not in the chat");

                        // an answer with no page, or one this window does not know, leaves the page as it is
                        shell.Navigate(NavPage.Tasks);
                        foreach (var open in new string?[] { null, "cal:day:2026-13-40", "kb:doc:1" })
                        {
                            source.NextReply = new AssistantReply("OK.", []) { Open = open };
                            shell.InputText = "OK";
                            shell.SubmitInputCommand.Execute(null);
                            Pump();
                            Check(shell.CurrentPage == NavPage.Tasks, $"{language}: '{open}' moved the page to {shell.CurrentPage}");
                        }
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        // design 50, A7: 去设置 under an answer about mail or the portal opens Settings at that part, a second time as well
        Test("answer_with_a_settings_part_opens_settings_there_and_keeps_the_chat", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    Localizer.SetLanguage(language);
                    var source = new RecordingSource();
                    var shell = new ShellViewModel(source);
                    var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                    window.Show();
                    Pump();
                    try
                    {
                        foreach (var (open, section) in new[] { ("set:mail", "Section.EmailRetrieval"), ("set:portal", "Section.Portal"), ("set:portal", "Section.Portal"), ("set:reminders", "Section.Notifications") })
                        {
                            if (shell.SettingsOpen) shell.ToggleSettingsCommand.Execute(null);
                            source.NextReply = new AssistantReply("Settings is open.", []) { Open = open };
                            shell.InputText = "go";
                            shell.SubmitInputCommand.Execute(null);
                            Pump();
                            Check(shell.SettingsOpen && shell.Settings.Selected?.Key == section, $"{language}: '{open}' opened {shell.Settings.Selected?.Key} ({shell.SettingsOpen})");
                            Check(shell.Chat.Last().Text == "Settings is open.", $"{language}: the answer is not in the chat");
                        }
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}
