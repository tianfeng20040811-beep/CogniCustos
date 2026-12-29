using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 50, C9: the window that asks before data of an earlier copy is brought over.</summary>
internal static partial class Program
{
    private static void OldDataTests()
    {
        Test("old_data_window_asks_in_the_designs_words_and_a_failed_copy_can_be_tried_again", (_, _) =>
        {
            const string folder = @"D:\Made-up downloads\CogniCustos-ver1.0.4-win-x64\data";
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var zh = lang == Localizer.Chinese;
                var answers = new List<bool>();
                var fail = true;
                var decided = 0;
                TaskCompletionSource? copying = null;
                IProgress<double>? told = null;
                var window = new OldDataWindow(folder, new DateTime(2026, 12, 18, 21, 5, 0), (bringOver, progress) =>
                {
                    answers.Add(bringOver);
                    told = progress;
                    if (!bringOver) return Task.CompletedTask;
                    if (fail) return Task.FromException(new IOException("made up"));
                    copying = new TaskCompletionSource();
                    return copying.Task;
                });
                window.Decided += (_, _) => decided++;
                window.Show();
                Pump();
                string Shown() => string.Join(" | ", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));
                var asked = zh ? $"找到以前用过的数据（{folder}，最后一次用是 2026-12-18）。搬过来用吗？原来那份会留着。"
                    : $"Found data from an earlier copy ({folder}, last used 2026-12-18). Bring it over? The old copy stays where it is.";
                Check(Shown().Contains(asked, StringComparison.Ordinal), $"{lang}: the question is '{Shown()}'");
                Check(Equals(window.BringButton.Content, zh ? "搬过来" : "Bring it over") && Equals(window.FreshButton.Content, zh ? "从新开始" : "Start fresh"),
                    $"{lang}: buttons '{window.BringButton.Content}' '{window.FreshButton.Content}'");
                Check(answers.Count == 0 && window.Note.Length == 0, $"{lang}: something was done before a choice");
                Save(window, $"old-data-{lang}-1-asks");

                // the copy fails: said, both buttons can be pressed again, the main window does not open
                window.BringButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Check(window.Note == Localizer.Get("Startup.OldData.Failed") && window.BringButton.IsEnabled && window.FreshButton.IsEnabled && decided == 0,
                    $"{lang}: after a failed copy: '{window.Note}', buttons {window.BringButton.IsEnabled}/{window.FreshButton.IsEnabled}, decided {decided}");
                foreach (var text in window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible))
                {
                    var box = Rect(text, window);
                    Check(text.TextWrapping == Avalonia.Media.TextWrapping.Wrap || CutOffProblem(text, window) is null, $"{lang}: '{text.Text}' {CutOffProblem(text, window)}");
                    Check(box.Left >= 0 && box.Right <= window.ClientSize.Width && box.Bottom <= window.ClientSize.Height, $"{lang}: '{text.Text}' at {box} in a window of {window.ClientSize}");
                }
                Save(window, $"old-data-{lang}-2-failed");

                // again: how far it is, no second press while it copies, and one decision at the end
                fail = false;
                window.BringButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                told!.Report(0.42);
                Pump();
                Check(window.Note == (zh ? "正在搬，已完成 42%…" : "Bringing it over, 42% done…") && !window.BringButton.IsEnabled && !window.FreshButton.IsEnabled && decided == 0,
                    $"{lang}: while copying: '{window.Note}', buttons {window.BringButton.IsEnabled}/{window.FreshButton.IsEnabled}, decided {decided}");
                Save(window, $"old-data-{lang}-3-copying");
                copying!.SetResult();
                Pump();
                Check(decided == 1 && answers.SequenceEqual([true, true]), $"{lang}: decided {decided}, answers {string.Join(',', answers)}");
                window.Close();

                // start fresh: no copy, no bar
                answers.Clear();
                var second = new OldDataWindow(folder, new DateTime(2026, 12, 18), (bringOver, _) => { answers.Add(bringOver); return Task.CompletedTask; });
                var opened = 0;
                second.Decided += (_, _) => opened++;
                second.Show();
                Pump();
                second.FreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
                Check(opened == 1 && answers.SequenceEqual([false]) && second.Note.Length == 0, $"{lang}: start fresh: opened {opened}, answers {string.Join(',', answers)}, note '{second.Note}'");
                second.Close();
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });
    }

    /// <summary>A picture of the window when CC_UI_SHOTS names a folder, for a person to look at.</summary>
    private static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("CC_UI_SHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"));
    }
}
