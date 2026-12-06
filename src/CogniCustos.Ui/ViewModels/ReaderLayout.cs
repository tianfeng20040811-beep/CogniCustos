using System;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// User test round 2 (12-06): the reader's three columns. At most one is collapsed ("left", "middle", "right" or "");
/// the widths apply while the page column shows; <see cref="SplitShare"/> is the left column's share of the two that
/// stay when the page column is collapsed.
/// </summary>
public sealed record ReaderLayout(string Collapsed, double LeftWidth, double RightWidth, double SplitShare)
{
    public const double DefaultLeft = 236;
    public const double DefaultRight = 324;
    public const double MinLeft = 180;
    public const double MinMiddle = 320;
    public const double MinRight = 220;

    /// <summary>Width of a collapsed column's strip, and of the gap between two columns (the drag bar).</summary>
    public const double Strip = 32;
    public const double Gap = 16;

    public static ReaderLayout Default { get; } = new(string.Empty, DefaultLeft, DefaultRight, 0.5);

    /// <summary>A layout read from a file, made safe: an unknown column is none, widths and share within their limits.</summary>
    public ReaderLayout Clean() => new(
        Collapsed is "left" or "middle" or "right" ? Collapsed : string.Empty,
        double.IsFinite(LeftWidth) ? Math.Clamp(LeftWidth, MinLeft, 900) : DefaultLeft,
        double.IsFinite(RightWidth) ? Math.Clamp(RightWidth, MinRight, 900) : DefaultRight,
        double.IsFinite(SplitShare) ? Math.Clamp(SplitShare, 0.15, 0.85) : 0.5);

    /// <summary>
    /// The three column widths for a total width: a collapsed column is a strip, the page column takes what is left,
    /// and a side column gives way (never below its minimum) when the window is too narrow for the page's minimum.
    /// </summary>
    /// <summary>
    /// Review B1 (12-07): with all three columns open, the kept widths made to fit <paramref name="total"/>: the side other
    /// than <paramref name="keep"/> gives way first (never below its minimum), then <paramref name="keep"/> itself.
    /// </summary>
    public ReaderLayout Fit(double total, string keep)
    {
        if (Collapsed.Length > 0 || total <= 0) return this;
        var room = Math.Max(0, total - 2 * Gap) - MinMiddle;
        var left = LeftWidth;
        var right = RightWidth;
        var over = left + right - room;
        if (over <= 0) return this;
        if (keep == "left")
        {
            var give = Math.Min(over, Math.Max(0, right - MinRight));
            right -= give;
            left = Math.Max(MinLeft, left - (over - give));
        }
        else
        {
            var give = Math.Min(over, Math.Max(0, left - MinLeft));
            left -= give;
            right = Math.Max(MinRight, right - (over - give));
        }

        return this with { LeftWidth = left, RightWidth = right };
    }

    public (double Left, double Middle, double Right) Widths(double total)
    {
        var free = Math.Max(0, total - 2 * Gap);
        switch (Collapsed)
        {
            case "middle":
            {
                var both = Math.Max(0, free - Strip);
                var left = Math.Clamp(both * SplitShare, Math.Min(MinLeft, both / 2), Math.Max(Math.Min(MinLeft, both / 2), both - MinRight));
                return (left, Strip, Math.Max(0, both - left));
            }
            case "left":
            {
                var right = Math.Max(MinRight, Math.Min(RightWidth, free - Strip - MinMiddle));
                return (Strip, Math.Max(0, free - Strip - right), right);
            }
            case "right":
            {
                var left = Math.Max(MinLeft, Math.Min(LeftWidth, free - Strip - MinMiddle));
                return (left, Math.Max(0, free - Strip - left), Strip);
            }
            default:
            {
                var left = LeftWidth;
                var right = RightWidth;
                var over = left + right + MinMiddle - free;
                if (over > 0)
                {
                    // the wider side gives way first, neither below its minimum
                    var giveRight = Math.Min(Math.Max(0, right - MinRight), over * right / (left + right));
                    right -= giveRight;
                    over -= giveRight;
                    var giveLeft = Math.Min(Math.Max(0, left - MinLeft), over);
                    left -= giveLeft;
                    over -= giveLeft;
                    if (over > 0) right = Math.Max(MinRight, right - over);
                }

                return (left, Math.Max(0, free - left - right), right);
            }
        }
    }
}
