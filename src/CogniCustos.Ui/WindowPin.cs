using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui;

/// <summary>Design 21, Y5: the window follows the shell's pin (Topmost), from the start and on every press.</summary>
public static class WindowPin
{
    public static void Attach(Window window)
    {
        if (window.DataContext is not ShellViewModel shell) return;
        window.Topmost = shell.KeepOnTop;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.KeepOnTop)) window.Topmost = shell.KeepOnTop;
        };
    }
}
