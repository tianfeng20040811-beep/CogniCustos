using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 29, section 7: the speech row names the local model, the language shows only for it, a fallback says why.</summary>
internal static partial class Program
{
    /// <summary>The speech row and its dropdown on the model settings page, scrolled into view.</summary>
    private static (ModelRoleRowViewModel Row, ComboBox Combo) SpeechRow(ShellViewModel shell, ShellWindow window)
    {
        shell.OpenSettingsSection("Section.Model");
        var roles = shell.Settings.Model.Roles;
        PumpUntil(() => roles.HasRows && !roles.IsChecking);
        Pump();
        var row = roles.Rows.Single(r => r.Role == "speech");
        var combo = window.GetVisualDescendants().OfType<ComboBox>().Single(c => ReferenceEquals(c.ItemsSource, row.Choices));
        combo.BringIntoView();
        Pump();
        return (row, combo);
    }

    /// <summary>A real click (headless mouse) on the middle of a control, in the top level it is shown in.</summary>
    private static void ClickAt(TopLevel top, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), top) ?? default;
        top.MouseMove(at);
        top.MouseDown(at, MouseButton.Left);
        top.MouseUp(at, MouseButton.Left);
        Pump();
    }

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
                Check(row.StateOk && row.ShowsSpeechLanguage && row.SpeechLanguages.Select(l => l.Text).SequenceEqual(["Automatic", "Chinese", "English", "Malay"])
                      && row.SelectedSpeechLanguage?.Key == "auto", "the language must show, set to automatic, while the local model is chosen");
                Check(window.GetVisualDescendants().OfType<ComboBox>().Any(c => c.Name == "SpeechLanguagePicker" && c.IsEffectivelyVisible),
                    "the language dropdown is not on screen");

                // design 29, R22: the speech model download is offered (small first, then turbo); design 60, V5: turbo's own words
                Check(row.HasInstall && row.InstallText == Localizer.Get("Settings.Speech.Turbo.Download")
                      && row.InstallText.Contains("574 MB", StringComparison.Ordinal),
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
            Check(row.StateOk && row.Detail.Contains("could not be loaded", StringComparison.Ordinal)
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

        // design 60, R3: the speech dropdown pressed for real (not set from the code) opens, and Windows chosen in it sticks
        Test("speech_dropdown_switches_the_engine_with_a_real_press", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                var (row, combo) = SpeechRow(shell, window);
                Check(row.CanChoose && combo.IsEffectivelyEnabled, "the speech dropdown cannot be pressed");
                ClickAt(window, combo);
                Check(combo.IsDropDownOpen, "pressing the speech dropdown did not open it");
                var windows = combo.ContainerFromIndex(1) as Control ?? throw new InvalidOperationException("no Windows item in the open dropdown");
                ClickAt(TopLevel.GetTopLevel(windows) ?? window, windows);
                PumpUntil(() => row.SelectedChoice?.Key == "windows" && !row.ShowsSpeechLanguage, "choosing Windows in the speech dropdown");
                Check(!combo.IsDropDownOpen && row.Detail.EndsWith("Windows speech recognition is used, as you chose.", StringComparison.Ordinal),
                    $"Windows chosen in the dropdown did not stick: open {combo.IsDropDownOpen}, '{row.Detail}'");
            }
            finally
            {
                window.Close();
            }
        });

        // design 60, R2, V1-V3: without Whisper small Windows is the choice, the local model is greyed with "(not installed)" and
        // small is offered with its note, no turbo; in both languages at the narrowest window the button is whole
        Test("speech_without_small_offers_small_and_greys_the_local_model", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                // the demo's rows are read in the language of the moment: set it before the shell reads them
                Localizer.SetLanguage(language);
                var source = new DemoShellDataSource { DemoSpeechModelMissing = true };
                var shell = new ShellViewModel(source);
                shell.SetLanguageCommand.Execute(language);
                var window = new ShellWindow(shell) { Width = 884, Height = 600 };
                window.Show();
                try
                {
                    var (row, combo) = SpeechRow(shell, window);
                    var local = row.Choices.Single(c => c.Key == "speech-model");
                    Check(row.SelectedChoice?.Key == "windows" && !local.IsEnabled
                          && local.Text == string.Format(Localizer.Get("Settings.Roles.Choice.NotInstalled"), Localizer.Get("Settings.Roles.Choice.SpeechModel"))
                          && !row.ShowsSpeechLanguage,
                        $"{language}: without small Windows must be chosen and the local model greyed: {row.SelectedChoice?.Key}, '{local.Text}' enabled {local.IsEnabled}");
                    Check(row.Detail.Contains(language == Localizer.English ? "For better accuracy, download the local speech model" : "想认得更准，下载本机语音模型", StringComparison.Ordinal),
                        $"{language}: the row must say V1: '{row.Detail}'");
                    Check(row.HasInstall && row.InstallText == Localizer.Get("Settings.Speech.Small.Download")
                          && !row.InstallText.Contains("turbo", StringComparison.OrdinalIgnoreCase)
                          && row.InstallFrom.StartsWith(Localizer.Get("Settings.Speech.Small.Note"), StringComparison.Ordinal)
                          && row.InstallFrom.Contains("huggingface.co", StringComparison.Ordinal),
                        $"{language}: the small download must be offered with its note: '{row.InstallText}' / '{row.InstallFrom}'");
                    // the greyed choice cannot be taken: the row stays on Windows
                    row.SelectedChoice = local;
                    Pump();
                    Check(row.SelectedChoice?.Key == "windows", $"{language}: the greyed local model was taken");
                    var button = window.GetVisualDescendants().OfType<Button>()
                        .Single(b => b.IsEffectivelyVisible && Equals(b.Content, row.InstallText));
                    button.BringIntoView();
                    Pump();
                    // T6's judgement for the button's words; the note under it wraps, so it must stay inside the row
                    var label = button.GetVisualDescendants().OfType<TextBlock>().First();
                    var note = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == row.InstallFrom);
                    var panel = note.GetVisualAncestors().OfType<StackPanel>().First();
                    var noteRight = note.TranslatePoint(new Point(note.Bounds.Width, 0), panel)!.Value.X;
                    Check(CutOffProblem(label, window) is null, $"{language}: the download button is cut at 884: {CutOffProblem(label, window)}");
                    Check((note.TextWrapping != Avalonia.Media.TextWrapping.NoWrap || CutOffProblem(note, window) is null) && noteRight <= panel.Bounds.Width + 0.5,
                        $"{language}: the note under the button is cut at 884: {CutOffProblem(note, window)}, right {noteRight:0} of {panel.Bounds.Width:0}");
                }
                finally
                {
                    window.Close();
                }
            }
        });

        // design 60, R5: while Windows listens because small is not downloaded, a miss says where to get the local model (V6, V7);
        // with small here nothing is added
        Test("speech_misses_point_to_the_download_only_without_small", (_, _) =>
        {
            var source = new RecordingSource { SmallHere = false };
            var shell = new ShellViewModel(source);
            string Hint(VoiceEnd end, string error = "")
            {
                source.DictationEnds = end;
                source.DictationError = error;
                shell.MicCommand.Execute(null);
                PumpUntil(() => !shell.IsListening, "the dictation");
                return shell.VoiceHint;
            }

            var noText = Localizer.Get("Voice.End.NoText");
            var v6 = Localizer.Get("Voice.End.NoText.Download");
            var v7 = Localizer.Get("Voice.Windows.Download");
            Check(Hint(VoiceEnd.HeardNoText) == noText + " " + v6, "V6 must follow 'no text' without small: " + shell.VoiceHint);
            Check(Hint(VoiceEnd.Failed, "Windows has no speech recognition for this language.") == "Windows has no speech recognition for this language. " + v7,
                "V7 must follow a Windows failure without small: " + shell.VoiceHint);
            Check(Hint(VoiceEnd.NoSound) == Localizer.Get("Voice.End.NoSound"), "only the misses of the recogniser get the download: " + shell.VoiceHint);
            source.VoiceOk = false;
            shell.MicCommand.Execute(null);
            Pump();
            Check(shell.VoiceHint.EndsWith(" " + v7, StringComparison.Ordinal), "V7 must follow 'Windows cannot listen' without small: " + shell.VoiceHint);
            source.VoiceOk = true;
            source.SmallHere = true;
            Check(Hint(VoiceEnd.HeardNoText) == noText && Hint(VoiceEnd.Failed, "x") == "x", "with small here nothing must be added: " + shell.VoiceHint);
            source.VoiceOk = false;
            shell.MicCommand.Execute(null);
            Pump();
            Check(!shell.VoiceHint.Contains(v7, StringComparison.Ordinal), "with small here V7 must not show: " + shell.VoiceHint);
        });

        // design 47, 3-6 (R5): a word put right is said under the box it went into; 换回去 brings back what was heard; sending ends it
        Test("heard_words_put_right_are_shown_and_can_be_changed_back", (_, _) =>
        {
            var source = new RecordingSource { DictationEnds = VoiceEnd.UserStopped };
            source.HeardFixes["把狂选取消掉"] = new VoiceFix("把框选取消掉", [("狂选", "框选")]);
            source.HeardFixes["打开资料精度"] = new VoiceFix("打开资料精读", [("资料精度", "资料精读")]);
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            void Say(string? into, params string[] phrases)
            {
                source.DictationPhrases.Clear();
                source.DictationPhrases.AddRange(phrases);
                shell.MicCommand.Execute(into);
                PumpUntil(() => !shell.IsListening, "the dictation");
                Pump();
            }

            try
            {
                Say(null, "没有要改的");
                Check(!shell.HeardFix.InInput && shell.InputText == "没有要改的", "nothing was changed, nothing is said: " + shell.HeardFix.Text);
                Say(null, "把狂选取消掉", "打开资料精度");
                Check(shell.InputText == "没有要改的 把框选取消掉 打开资料精读", shell.InputText);
                Check(shell.HeardFix is { InInput: true, InReader: false, InDialog: false }
                      && shell.HeardFix.Text == "Dictation changed 2: 狂选 → 框选, 资料精度 → 资料精读", shell.HeardFix.Text);
                var bar = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "HeardFixInput");
                var pill = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "AskPill");
                Check(bar.IsEffectivelyVisible && bar.TranslatePoint(new Point(0, bar.Bounds.Height), window)!.Value.Y <= pill.TranslatePoint(default, window)!.Value.Y,
                    "the line must stand clear above the input pill");

                // edited in between: only the changed word goes back
                shell.InputText = "把框选取消掉吧，打开资料精读";
                shell.HeardFix.UndoCommand.Execute(null);
                Pump();
                Check(shell.InputText == "把狂选取消掉吧，打开资料精度" && !shell.HeardFix.InInput && !bar.IsEffectivelyVisible, shell.InputText);

                shell.InputText = string.Empty;
                Say(null, "把狂选取消掉");
                Check(shell.HeardFix.InInput, "a new change is said again");
                shell.InputText = string.Empty; // as sending leaves it
                Check(!shell.HeardFix.InInput, "after sending nothing is left to put back");

                shell.Reader.OpenPreview("demo.pdf");
                Pump();
                Say("reader", "把狂选取消掉");
                Check(shell.HeardFix is { InReader: true, InInput: false } && shell.Reader.Question == "把框选取消掉", shell.Reader.Question);
                shell.HeardFix.UndoCommand.Execute(null);
                Check(shell.Reader.Question == "把狂选取消掉" && !shell.HeardFix.InReader, shell.Reader.Question);
            }
            finally
            {
                window.Close();
            }
        });

        // the names put right are the Chinese names on screen: a renamed page must not leave an old word here
        Test("heard_words_are_names_the_chinese_interface_shows", (_, _) =>
        {
            foreach (var key in HeardFixViewModel.NameKeys)
            {
                var name = Localizer.GetIn("zh-CN", key);
                Check(name.Length >= 2 && name.All(c => c is >= '\u4E00' and <= '\u9FFF') && (name.Length > 2 || name == "框选"), key + " = " + name);
            }
        });

        Test("speech_language_offers_malay", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.OpenSettingsSection("Section.Model");
            var roles = shell.Settings.Model.Roles;
            PumpUntil(() => roles.HasRows && !roles.IsChecking);
            var row = roles.Rows.Single(r => r.Role == "speech");
            Check(string.Join("|", row.SpeechLanguages.Select(l => l.Text)) == "Automatic|Chinese|English|Malay", string.Join("|", row.SpeechLanguages.Select(l => l.Text)));
            row.SelectedSpeechLanguage = row.SpeechLanguages.Single(l => l.Key == "ms");
            Check(source.SpeechLanguage() == "ms", source.SpeechLanguage());
        });

        Test("no_sound_says_to_check_the_microphone", (_, _) =>
            Check(Localizer.Get("Voice.End.NoSound") == "No speech was heard. Check the microphone and click again.", Localizer.Get("Voice.End.NoSound")));
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 60, R5: Whisper small is downloaded.</summary>
    public bool SmallHere { get; set; } = true;

    public bool SpeechModelHere() => SmallHere;

    public Dictionary<string, VoiceFix> HeardFixes { get; } = [];

    public VoiceFix FixHeard(string heard) => HeardFixes.TryGetValue(heard, out var fix) ? fix : new VoiceFix(heard, []);

    public (string? Title, string? Page)? VoiceTerms { get; private set; }

    public void SetVoiceTerms(string? documentTitle, string? pageText) => VoiceTerms = (documentTitle, pageText);
}
