using Avalonia;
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

            var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
            if (screen is null) return;

            var frame = window.FrameSize is { } outer ? new Size(Math.Max(0, outer.Width - window.ClientSize.Width), Math.Max(0, outer.Height - window.ClientSize.Height)) : new Size(0, 0);
            var (size, corner) = Fit(screen.WorkingArea, screen.Scaling, frame, new Size(preferredWidth, preferredHeight), new Size(floorWidth, floorHeight));
            var smaller = Math.Abs(size.Width - window.Width) > 1 || Math.Abs(size.Height - window.Height) > 1;
            window.Width = size.Width;
            window.Height = size.Height;
            // the system centred the window at its first size, so on a small screen its title bar began above the top edge
            if (smaller || window.Position.Y < screen.WorkingArea.Y) window.Position = corner;

            // the floor must move down too, or the window cannot shrink on a small screen
            window.MinWidth = Math.Min(floorWidth, window.Width);
            window.MinHeight = Math.Min(floorHeight, window.Height);
        };
    }

    /// <summary>
    /// The size inside the frame (logical) and the top left corner (physical pixels) for a screen's working area. The title bar
    /// and the borders count, so the whole window is on the screen; when even the smallest size does not fit, its title bar still is.
    /// </summary>
    public static (Size Size, PixelPoint Corner) Fit(PixelRect working, double scaling, Size frame, Size preferred, Size floor)
    {
        if (scaling <= 0) scaling = 1;
        const double Air = 24;
        // WorkingArea is in physical pixels; Width/Height are logical
        var width = Math.Max(floor.Width, Math.Min(preferred.Width, working.Width / scaling - frame.Width - Air));
        var height = Math.Max(floor.Height, Math.Min(preferred.Height, working.Height / scaling - frame.Height - Air));
        var left = working.X + (int)Math.Max(0, (working.Width - (width + frame.Width) * scaling) / 2);
        var top = working.Y + (int)Math.Max(0, (working.Height - (height + frame.Height) * scaling) / 2);
        return (new Size(width, height), new PixelPoint(left, top));
    }
}
