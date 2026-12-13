using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui;

/// <summary>
/// Design 21, Y4: the main window (the demo's and the real program's) asks before closing only when something would be
/// lost. A shutdown of Windows itself is not held up.
/// </summary>
public static class QuitGuard
{
    public static void Attach(Window window)
    {
        var confirmed = false;
        window.Closing += (_, e) =>
        {
            if (confirmed || e.CloseReason == WindowCloseReason.OSShutdown || window.DataContext is not ShellViewModel shell) return;
            if (shell.AskBeforeQuit(() =>
                {
                    confirmed = true;
                    window.Close();
                }))
                e.Cancel = true;
        };
    }
}
