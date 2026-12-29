using Avalonia;
using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui;

/// <summary>
/// Design 45, 1-3: the window tells the shell whether it is in front (R2: shown, not minimized, the foreground window),
/// and comes back when the shell asks (R5 a clicked notification, R8 打开 in the tray menu, R9 a second start).
/// </summary>
public static class WindowFront
{
    public static void Attach(Window window)
    {
        if (window.DataContext is not ShellViewModel shell) return;
        var restoreTo = window.WindowState == WindowState.Minimized ? WindowState.Normal : window.WindowState;

        void Report() =>
            shell.WindowInFront = window.IsVisible && window.WindowState != WindowState.Minimized && window.IsActive;

        window.Activated += (_, _) => Report();
        window.Deactivated += (_, _) => Report();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
            {
                if (window.WindowState != WindowState.Minimized) restoreTo = window.WindowState;
                Report();
            }
            else if (e.Property == Visual.IsVisibleProperty || e.Property == WindowBase.IsActiveProperty)
            {
                Report();
            }
        };

        Action front = () =>
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = restoreTo;
            window.Activate();
            Report();
        };
        shell.FrontRequested += front;
        // a request after the window has closed (a second start while the program shuts down, a late click) goes nowhere:
        // a closed window cannot be shown again, and the shell must not keep it
        window.Closed += (_, _) => shell.FrontRequested -= front;

        Report();
    }
}