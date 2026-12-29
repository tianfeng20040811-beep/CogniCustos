using CogniCustos.Contracts;
using SkiaSharp;

namespace CogniCustos.Adapters;

/// <summary>
/// Design 48, 4-2 R2: the edges of the cell or the coloured block a piece of text stands in, by the colour around it: from the text to both sides, then up
/// and down along the two margins, as far as the colour stays the same. A class of three hours in a merged cell has its name in the middle hour only, so
/// without the edges it would be written with one hour. Text on an open background has no edges and keeps its own.
/// </summary>
internal static class CellEdges
{
    public static IReadOnlyList<PlacedWords> Around(SKBitmap picture, IReadOnlyList<PlacedWords> words) => words.Select(w => One(picture, w)).ToList();

    private static bool Same(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) <= 14 && Math.Abs(a.Green - b.Green) <= 14 && Math.Abs(a.Blue - b.Blue) <= 14;

    private static PlacedWords One(SKBitmap p, PlacedWords w)
    {
        int X(double v) => Math.Clamp((int)Math.Round(v), 1, p.Width - 2);
        int Y(double v) => Math.Clamp((int)Math.Round(v), 1, p.Height - 2);
        var (x0, x1, y0, y1) = (X(w.X0), X(w.X1), Y(w.Y0), Y(w.Y1));
        var (midX, midY) = ((x0 + x1) / 2, (y0 + y1) / 2);
        // the colour behind the text: what most of the points just around it have
        SKColor[] near = [p.GetPixel(X(x0 - 3), midY), p.GetPixel(X(x1 + 3), midY), p.GetPixel(midX, Y(y0 - 3)), p.GetPixel(midX, Y(y1 + 3)), p.GetPixel(X(x0 - 3), y0), p.GetPixel(X(x1 + 3), y1)];
        var behind = near.OrderByDescending(c => near.Count(o => Same(c, o))).First();
        if (near.Count(o => Same(behind, o)) < 3) return w;
        // text as wide as its block: what is beside it is already the next cell, so the colour between the letters must be the same
        var inside = Enumerable.Range(0, 40).Select(i => p.GetPixel(X(x0 + (x1 - x0) * (i + 0.5) / 40), i % 2 == 0 ? Y(y0 + 1) : midY)).ToList();
        if (inside.Count(c => Same(c, behind)) < 12) return w;

        // how far the colour goes from a point; the end of the picture is no edge
        int Go(int x, int y, int dx, int dy)
        {
            while (x > 0 && y > 0 && x < p.Width - 1 && y < p.Height - 1 && Same(p.GetPixel(x, y), behind)) (x, y) = (x + dx, y + dy);
            return dx != 0 ? x : y;
        }

        // another word in the way stops one of the lines, the edge stops them all: the furthest counts
        int[] rows = [Y(y0 + (y1 - y0) * 0.1), midY, Y(y1 - (y1 - y0) * 0.1)];
        var left = rows.Min(y => Go(X(x0 - 3), y, -1, 0));
        var right = rows.Max(y => Go(X(x1 + 3), y, 1, 0));
        // a name as wide as its cell: its box reaches over the border, and from there the way led through the next cell. Above and below the letters the
        // way from the middle stops at the border on both sides
        int[] free = [Y(y0 - 1), Y(y0 + 1), Y(y1 - 1), Y(y1 + 1)];
        var (inLeft, inRight) = (free.Min(y => Go(midX, y, -1, 0)), free.Max(y => Go(midX, y, 1, 0)));
        if (inLeft > 0 && inRight < p.Width - 1 && inRight - inLeft > (x1 - x0) * 0.9 && (inLeft >= x0 - 3 || inRight <= x1 + 3)) (left, right) = (inLeft, inRight);
        if (left <= 0 || right >= p.Width - 1 || right - left > p.Width * 0.6 || right - left < (x1 - x0) * 0.9) return w;
        var inset = Math.Max(3, (right - left) / 30);
        var columns = new[] { left + inset, right - inset, left + 2 * inset, right - 2 * inset }.Where(x => x > 0 && x < p.Width - 1 && Same(p.GetPixel(x, midY), behind)).ToList();
        if (columns.Count == 0) return w;
        var top = columns.Min(x => Go(x, midY, 0, -1));
        var bottom = columns.Max(x => Go(x, midY, 0, 1));
        return top <= 0 || bottom >= p.Height - 1 || bottom - top > p.Height * 0.6 ? w : w with { Left = left, Right = right, Top = Math.Min(top, w.Y0), Bottom = Math.Max(bottom, w.Y1) };
    }
}
