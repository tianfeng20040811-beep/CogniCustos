namespace CogniCustos.Ui;

/// <summary>
/// Design 24, R2a: how the 1280x720 design canvas fills a window of any size. The canvas grows or shrinks to the
/// window's shape (no white edges); the text scale only changes between 0.85 and 1.25. When the window is short, the
/// text shrinks down to 0.85; when it is narrow, the text keeps its size and the compact layout takes over first,
/// shrinking only below a logical width of 904 (so the page area never gets narrower than 844).
/// </summary>
public static class CanvasLayout
{
    public const double DesignWidth = 1280;
    public const double DesignHeight = 720;
    public const double MinScale = 0.85;
    public const double MaxScale = 1.25;

    /// <summary>The logical width below which the text starts to shrink with the window's width.</summary>
    public const double NarrowestWidth = 904;

    /// <summary>The text scale and the logical canvas for a client area of <paramref name="width"/> x <paramref name="height"/>.</summary>
    public static (double Scale, double Width, double Height) Compute(double width, double height)
    {
        if (!(width > 0) || !(height > 0) || double.IsInfinity(width) || double.IsInfinity(height))
            return (1.0, DesignWidth, DesignHeight);

        var widthScale = Math.Clamp(width / DesignWidth, Math.Clamp(width / NarrowestWidth, MinScale, 1.0), MaxScale);
        var heightScale = Math.Clamp(height / DesignHeight, MinScale, MaxScale);
        var scale = Math.Min(widthScale, heightScale);
        return (scale, width / scale, height / scale);
    }

    /// <summary>R2d: narrower than the design canvas, so the assistant panel lies over the page and the navigation shows icons only.</summary>
    public static bool IsCompactWidth(double logicalWidth) => logicalWidth < DesignWidth - 0.5;

    /// <summary>R2d: shorter than the design canvas, so the navigation shows icons only (its labels need about 680 of height).</summary>
    public static bool IsShortHeight(double logicalHeight) => logicalHeight < DesignHeight - 0.5;
}
