using Avalonia.Controls;
using Avalonia;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 21, Y4: closing asks only when something would be lost.</summary>
internal static partial class Program
{
    private static void QuitTests()
    {
        Test("pin_keeps_the_window_on_top_and_is_kept_for_the_next_start", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new Window { DataContext = shell, Width = 400, Height = 300 };
            WindowPin.Attach(window);
            Check(!shell.KeepOnTop && !window.Topmost, "the window started on top");
            Check(shell.KeepOnTopTip == Localizer.Get("Window.Pin.On"), $"tip before: '{shell.KeepOnTopTip}'");

            shell.ToggleKeepOnTopCommand.Execute(null);
            Check(shell.KeepOnTop && window.Topmost && source.Pinned, $"the pin did not take (vm {shell.KeepOnTop}, window {window.Topmost}, kept {source.Pinned})");
            Check(shell.KeepOnTopTip == Localizer.Get("Window.Pin.Off"), $"tip after: '{shell.KeepOnTopTip}'");

            var again = new ShellViewModel(source);
            var second = new Window { DataContext = again, Width = 400, Height = 300 };
            WindowPin.Attach(second);
            Check(again.KeepOnTop && second.Topmost, "the pin was not kept for the next start");

            again.ToggleKeepOnTopCommand.Execute(null);
            Check(!second.Topmost && !source.Pinned, "pressing again did not stop keeping it on top");
        });

        Test("pin_sits_left_of_the_search_box", (vm, w) =>
        {
            Pump();
            var pin = w.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().FirstOrDefault(b => b.Name == "PinButton");
            var box = w.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => (c.Name == "SearchBox" || c.Name == "SearchGlassOnly") && c.IsEffectivelyVisible);
            Check(pin is { IsEffectivelyVisible: true } && pin.Bounds.Height >= 36, "no pin button on the page");
            var pinAt = pin!.TranslatePoint(new Avalonia.Point(0, 0), w);
            var boxAt = box?.TranslatePoint(new Avalonia.Point(0, 0), w);
            Check(boxAt is { } b && pinAt is { } p && p.X < b.X && Math.Abs(p.Y - b.Y) < 2, $"pin at {pinAt}, search at {boxAt}");
        });

        Test("quit_asks_only_when_something_would_be_lost", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var shell = new ShellViewModel(new RecordingSource());
                Pump();
                var quits = 0;

                Check(shell.UnfinishedWork().Count == 0 && !shell.AskBeforeQuit(() => quits++), $"{lang}: asked with nothing to lose");
                Check(!shell.Dialog.IsOpen, $"{lang}: a dialog opened with nothing to lose");

                // design 24, Y4: the guidance being edited counts, changed or not
                shell.Sandbox.EditGuidanceCommand.Execute(null);
                shell.Sandbox.GuidanceDraft = "Do not plan anything on Sunday.";
                Check(shell.AskBeforeQuit(() => quits++), $"{lang}: an unsaved guidance did not ask");
                Check(shell.Dialog.Kind == DialogKind.QuitAsk && shell.Dialog.Body.Contains(Localizer.Get("Quit.Item.Guidance")),
                    $"{lang}: the question does not list the guidance: '{shell.Dialog.Body}'");
                var buttons = shell.Dialog.Buttons.Select(b => b.Text).ToList();
                var expected = lang == Localizer.Chinese ? new[] { "留下继续", "仍然退出" } : new[] { "Stay", "Quit anyway" };
                Check(buttons.SequenceEqual(expected), $"{lang}: buttons {string.Join(", ", buttons)}");

                shell.Dialog.Buttons[0].Command.Execute(null); // Stay
                Pump();
                Check(!shell.Dialog.IsOpen && quits == 0, $"{lang}: Stay left the dialog open ({shell.Dialog.IsOpen}) or quit ({quits})");
                Check(shell.Sandbox.GuidanceDraft == "Do not plan anything on Sunday.", $"{lang}: Stay lost the words");

                shell.AskBeforeQuit(() => quits++);
                shell.Dialog.Buttons[1].Command.Execute(null); // Quit anyway
                Pump();
                Check(quits == 1 && !shell.Dialog.IsOpen, $"{lang}: Quit anyway did not quit ({quits})");
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });

        Test("quit_window_stays_open_until_quit_anyway", (_, _) =>
        {
            var shell = new ShellViewModel(new RecordingSource());
            var window = new Window { DataContext = shell, Width = 400, Height = 300 };
            QuitGuard.Attach(window);
            window.Show();
            Pump();

            shell.Sandbox.EditGuidanceCommand.Execute(null);
            shell.Sandbox.GuidanceDraft = "Keep Friday evenings free.";
            window.Close();
            Pump();
            Check(window.IsVisible && shell.Dialog.Kind == DialogKind.QuitAsk, "the window closed with an unsaved guidance");

            shell.Dialog.Buttons[1].Command.Execute(null);
            Pump();
            Check(!window.IsVisible, "Quit anyway did not close the window");

            var plain = new Window { DataContext = new ShellViewModel(new RecordingSource()), Width = 400, Height = 300 };
            // the shell view hooks the window it is put in (design 24, Y4 and Y5)
            var hosted = new Window { DataContext = shell, Width = 400, Height = 300, Content = new CogniCustos.Ui.Views.ShellView() };
            hosted.Show();
            Pump();
            shell.Sandbox.EditGuidanceCommand.Execute(null);
            hosted.Close();
            Pump();
            Check(hosted.IsVisible && shell.Dialog.Kind == DialogKind.QuitAsk, "the shell view did not hook its window's closing");
            shell.Dialog.Buttons[1].Command.Execute(null);
            Pump();
            Check(!hosted.IsVisible, "Quit anyway did not close the hosting window");
            QuitGuard.Attach(plain);
            plain.Show();
            Pump();
            plain.Close();
            Pump();
            Check(!plain.IsVisible, "a window with nothing to lose did not close at once");
        });
    }
}

/// <summary>Design 21, Y5: the pin is kept by the source, as the real settings file keeps it.</summary>
internal sealed partial class RecordingSource
{
    public bool Pinned { get; private set; }

    public bool KeepOnTop() => Pinned;

    public string? SetKeepOnTop(bool on)
    {
        Pinned = on;
        return null;
    }
}
