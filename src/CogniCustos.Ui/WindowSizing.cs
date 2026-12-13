using Avalonia.Controls;

namespace CogniCustos.Ui;

/// <summary>
/// Keeps the main window inside the screen's working area. A fixed 1280x720 window does not fit on
/// a 1366x768 laptop at 125% scaling, where only about 614 logical pixels of height are usable, so
/// the preferred size is clamped to what the screen actually offers.
/// </summary>
public static class WindowSizing
{
    public static void FitToScreen(Window window, double preferredWidth = 1280, double preferredHeight = 720,
        double floorWidth = 884, double floorHeight = 510)
    {
        window.Opened += (_, _) =>
        {
            // design 24, R2e: the smallest window (logical canvas 1040x600) holds for every window, the tests' too
            window.MinWidth = Math.Min(floorWidth, window.Width);
            window.MinHeight = Math.Min(floorHeight, window.Height);

            // a caller that sized the window on purpose (the UI tests do) keeps its size
            if (Math.Abs(window.Width - preferredWidth) > 1 || Math.Abs(window.Height - preferredHeight) > 1)
                return;

            var screen = window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
            if (screen is null) return;

            var scaling = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
            var working = screen.WorkingArea;

            // WorkingArea is in physical pixels; Width/Height are logical
            var width = Math.Min(preferredWidth, working.Width / scaling - 24);
            var height = Math.Min(preferredHeight, working.Height / scaling - 24);

            window.Width = Math.Max(floorWidth, Math.Min(width, preferredWidth));
            window.Height = Math.Max(floorHeight, Math.Min(height, preferredHeight));

            // the floor must move down too, or the window cannot shrink on a small screen
            window.MinWidth = Math.Min(floorWidth, window.Width);
            window.MinHeight = Math.Min(floorHeight, window.Height);
        };
    }
}
