using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 29, section 7: the speech row names the local model, the language shows only for it, a fallback says why.</summary>
internal static partial class Program
{
    private static void SpeechUiTests()
    {
        Test("speech_row_names_the_local_model_and_offers_the_language_only_for_it", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                shell.OpenSettingsSection("Section.Model");
                var roles = shell.Settings.Model.Roles;
                PumpUntil(() => roles.HasRows && !roles.IsChecking);
                var row = roles.Rows.Single(r => r.Role == "speech");
                Check(row.Choices.Count == 2 && row.Choices[0].Text == "Local speech model (Whisper)" && row.Choices.All(c => c.IsEnabled),
                    "the speech row must offer the local model first, then Windows: " + string.Join(" / ", row.Choices.Select(c => c.Text)));
                Check(row.StateOk && row.ShowsSpeechLanguage && row.SpeechLanguages.Select(l => l.Text).SequenceEqual(["Automatic", "Chinese", "English"])
                      && row.SelectedSpeechLanguage?.Key == "auto", "the language must show, set to automatic, while the local model is chosen");
                Check(window.GetVisualDescendants().OfType<ComboBox>().Any(c => c.Name == "SpeechLanguagePicker" && c.IsEffectivelyVisible),
                    "the language dropdown is not on screen");

                // design 29, R22: the speech model download is offered with its name and size (small first, then turbo)
                Check(row.HasInstall && row.InstallText == string.Format(Localizer.Get("Settings.Roles.Install"), "Whisper large-v3-turbo", "0.6"),
                    "the speech download is not offered: " + row.InstallText);

                row.SelectedSpeechLanguage = row.SpeechLanguages.Single(l => l.Key == "en");
                Check(source.SpeechLanguage() == "en", "the chosen language did not reach the store");

                row.SelectedChoice = row.Choices.Single(c => c.Key == "windows");
                PumpUntil(() => !row.ShowsSpeechLanguage);
                Check(!row.ShowsSpeechLanguage && row.Detail.Length > 0, "choosing Windows must hide the speech language");
            }
            finally
            {
                window.Close();
            }
        });

        Test("speech_fallback_stays_ready_and_says_why", (_, _) =>
        {
            var source = new DemoShellDataSource { DemoSpeechFallback = true };
            var shell = new ShellViewModel(source);
            shell.OpenSettingsSection("Section.Model");
            var roles = shell.Settings.Model.Roles;
            PumpUntil(() => roles.HasRows && !roles.IsChecking);
            var row = roles.Rows.Single(r => r.Role == "speech");
            Check(row.StateOk && row.Detail.Contains("was not found", StringComparison.Ordinal)
                  && row.Detail.Contains("Windows speech recognition is used", StringComparison.Ordinal), "the fallback must stay ready and say why: " + row.Detail);
        });

        Test("reader_microphone_hands_the_title_and_page_to_the_speech_model", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            shell.Reader.OpenPreview("demo.pdf");
            source.DictationEnds = VoiceEnd.UserStopped;
            shell.MicCommand.Execute("reader");
            PumpUntil(() => !shell.IsListening, "the dictation");
            Check(source.VoiceTerms is { Title.Length: > 0, Page.Length: > 0 }, $"the reader's title did not reach the speech words: {source.VoiceTerms}");
            shell.Reader.Close();
            shell.MicCommand.Execute(null);
            PumpUntil(() => !shell.IsListening, "the dictation");
            Check(source.VoiceTerms is { Title: null, Page: null }, "outside the reader the speech words must be cleared");
        });

        Test("no_sound_says_to_check_the_microphone", (_, _) =>
            Check(Localizer.Get("Voice.End.NoSound") == "No speech was heard. Check the microphone and click again.", Localizer.Get("Voice.End.NoSound")));
    }
}

internal sealed partial class RecordingSource
{
    public (string? Title, string? Page)? VoiceTerms { get; private set; }

    public void SetVoiceTerms(string? documentTitle, string? pageText) => VoiceTerms = (documentTitle, pageText);
}
