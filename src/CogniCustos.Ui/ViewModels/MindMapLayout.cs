using Avalonia;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One drawn node: where, how big, which level and which second-level branch it belongs to.</summary>
/// <param name="Shown">Design 33, R57: the text drawn when it is not the node's own (a step with its number).</param>
public sealed record MindMapBox(MindMapNode Node, int Level, int Branch, Rect Bounds, string? Shown = null);

/// <summary>A link from a parent's right middle to a child's left middle; <paramref name="Straight"/>: a flow's arrow (design 33, R57).</summary>
public sealed record MindMapLink(Point From, Point To, int Branch, bool Straight = false, bool Dashed = false);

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

    /// <summary>Design 33, R57: the gap between two steps of a flow.</summary>
    public const double FlowGap = 28;

    /// <summary>Design 33, R57: a step box is at most 320 wide (three lines).</summary>
    public const double FlowStepWidth = 320;

    /// <summary>Design 33, R58: a step's found sentence sits this far to the right of the steps.</summary>
    public const double QuoteGap = 48;

    /// <summary>
    /// Design 33, R57 (N2): an answer approach top to bottom. The root (Q1) on top, each step under the one before in
    /// one column, numbered "N. " by the program; straight links ending in an arrow; all centred on one axis.
    /// </summary>
    /// <param name="measure">Shown text and level → the box size (the caller wraps steps to <see cref="FlowStepWidth"/>).</param>
    /// <param name="quotes">R58: the found sentence of a step, by step number from 1; drawn 48 to its right.</param>
    public static MindMapPicture ComputeFlow(MindMapNode root, Func<string, int, Size> measure, IReadOnlyDictionary<int, string>? quotes = null)
    {
        var items = new List<(MindMapNode Node, int Level, int Branch, string Shown, Size Size)> { (root, 1, 0, root.Text, measure(root.Text, 1)) };
        var index = 0;
        foreach (var step in root.Children)
        {
            var shown = $"{index + 1}. {step.Text}";
            items.Add((step, 2, index, shown, measure(shown, 2)));
            index++;
        }

        var axis = Margin + items.Max(i => i.Size.Width) / 2;
        var boxes = new List<MindMapBox>();
        var links = new List<MindMapLink>();
        var y = Margin;
        foreach (var item in items)
        {
            var bounds = new Rect(axis - item.Size.Width / 2, y, item.Size.Width, item.Size.Height);
            if (boxes.Count > 0)
            {
                var above = boxes[^1].Bounds;
                links.Add(new MindMapLink(new Point(axis, above.Bottom), new Point(axis, bounds.Top), item.Branch, Straight: true));
            }

            boxes.Add(new MindMapBox(item.Node, item.Level, item.Branch, bounds, item.Shown));
            y = bounds.Bottom + FlowGap;
        }

        // R58: a found sentence beside its step, in the third level's style (at most 240 wide), joined by a dashed line
        var steps = boxes.Where(b => b.Level == 2).ToList();
        var right = steps.Count > 0 ? steps.Max(b => b.Bounds.Right) : 0;
        for (var k = 0; k < steps.Count; k++)
        {
            if (quotes is null || !quotes.TryGetValue(k + 1, out var quote) || string.IsNullOrWhiteSpace(quote)) continue;
            var step = steps[k].Bounds;
            var size = measure(quote, 3);
            var bounds = new Rect(right + QuoteGap, step.Top, size.Width, size.Height);
            links.Add(new MindMapLink(new Point(step.Right, step.Center.Y), new Point(bounds.X, step.Center.Y), k, Dashed: true));
            boxes.Add(new MindMapBox(new MindMapNode(quote, []), 3, k, bounds));
        }

        var width = boxes.Max(b => b.Bounds.Right) + Margin;
        var height = boxes.Max(b => b.Bounds.Bottom) + Margin;
        return new MindMapPicture(boxes, links, new Size(width, height));
    }
}
