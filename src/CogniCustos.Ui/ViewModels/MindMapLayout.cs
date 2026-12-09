using Avalonia;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One drawn node: where, how big, which level and which second-level branch it belongs to.</summary>
public sealed record MindMapBox(MindMapNode Node, int Level, int Branch, Rect Bounds);

/// <summary>A link from a parent's right middle to a child's left middle.</summary>
public sealed record MindMapLink(Point From, Point To, int Branch);

public sealed record MindMapPicture(IReadOnlyList<MindMapBox> Boxes, IReadOnlyList<MindMapLink> Links, Size Size);

/// <summary>
/// Design 14, 5.5 (P2): left to right, one column per level; a node with no children takes the next free row, a
/// parent sits in the middle of its first and last child. Pure: the text measuring comes from outside.
/// </summary>
public static class MindMapLayout
{
    // user test 12-06 (#6): more room between the boxes (were 48, 8, 16)
    public const double ColumnGap = 64;
    public const double SiblingGap = 14;
    public const double GroupGap = 28;
    public const double Margin = 24;

    public static double MaxWidth(int level) => level switch { 1 => 200, 2 => 180, _ => 240 };

    /// <param name="measure">Text and level → the box size (the caller wraps to <see cref="MaxWidth"/>).</param>
    public static MindMapPicture Compute(MindMapNode root, Func<string, int, Size> measure)
    {
        // column x: each column as wide as its widest node
        var widths = new double[4];
        void Widths(MindMapNode n, int level)
        {
            widths[level] = Math.Max(widths[level], measure(n.Text, level).Width);
            foreach (var c in n.Children) Widths(c, Math.Min(level + 1, 3));
        }

        Widths(root, 1);
        var x = new double[4];
        x[1] = Margin;
        x[2] = x[1] + widths[1] + ColumnGap;
        x[3] = x[2] + widths[2] + ColumnGap;

        var boxes = new List<MindMapBox>();
        var links = new List<MindMapLink>();
        var nextY = Margin;
        MindMapNode? lastParent = null;

        Rect Place(MindMapNode n, int level, int branch, MindMapNode? parent)
        {
            var size = measure(n.Text, level);
            Rect bounds;
            if (n.Children.Count == 0)
            {
                // a gap between siblings, a bigger one between groups of different parents
                if (boxes.Count > 0) nextY += parent is not null && ReferenceEquals(parent, lastParent) ? SiblingGap : GroupGap;
                bounds = new Rect(x[level], nextY, size.Width, size.Height);
                nextY += size.Height;
                lastParent = parent;
            }
            else
            {
                var childRects = new List<Rect>();
                var index = 0;
                foreach (var c in n.Children)
                {
                    var childBranch = level == 1 ? index : branch;
                    childRects.Add(Place(c, Math.Min(level + 1, 3), childBranch, n));
                    index++;
                }

                var middle = (childRects[0].Center.Y + childRects[^1].Center.Y) / 2;
                bounds = new Rect(x[level], middle - size.Height / 2, size.Width, size.Height);
                // keep a parent taller than its children inside the picture
                if (bounds.Bottom > nextY) nextY = bounds.Bottom;
                foreach (var r in childRects)
                    links.Add(new MindMapLink(new Point(bounds.Right, bounds.Center.Y), new Point(r.X, r.Center.Y), level == 1 ? childRects.IndexOf(r) : branch));
            }

            boxes.Add(new MindMapBox(n, level, branch, bounds));
            return bounds;
        }

        Place(root, 1, 0, null);
        var top = boxes.Min(b => b.Bounds.Top);
        if (top < Margin)
        {
            var shift = Margin - top;
            boxes = boxes.Select(b => b with { Bounds = b.Bounds.Translate(new Vector(0, shift)) }).ToList();
            links = links.Select(l => l with { From = l.From + new Vector(0, shift), To = l.To + new Vector(0, shift) }).ToList();
        }

        var width = boxes.Max(b => b.Bounds.Right) + Margin;
        var height = boxes.Max(b => b.Bounds.Bottom) + Margin;
        return new MindMapPicture(boxes, links, new Size(width, height));
    }
}
