using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui;

/// <summary>
/// Design 21, Y4: the main window (the demo's and the real program's) asks before closing only when something would be
/// lost. A shutdown of Windows itself is not held up. Design 45, 1-3 R8: when the student chose to stay in the tray, the
/// cross only hides the window and asks nothing; 退出 in the tray menu closes for real, asking as before.
/// </summary>
public static class QuitGuard
{
    public static void Attach(Window window)
    {
        var confirmed = false;
        var exiting = false;
        window.Closing += (_, e) =>
        {
            if (confirmed || e.CloseReason == WindowCloseReason.OSShutdown || window.DataContext is not ShellViewModel shell) return;
            if (!exiting && e.CloseReason == WindowCloseReason.WindowClosing && shell.HideOnClose)
            {
                e.Cancel = true;
                window.Hide();
                shell.HiddenToTray();
                return;
            }

            if (shell.AskBeforeQuit(() =>
                {
                    confirmed = true;
                    window.Close();
                }))
                e.Cancel = true;
        };

        if (window.DataContext is ShellViewModel vm)
            vm.ExitRequested += () =>
            {
                // R8: a real exit; "stay" in the question leaves the next cross hiding again
                exiting = true;
                try
                {
                    window.Close();
                }
                finally
                {
                    exiting = false;
                }
            };
    }
}
