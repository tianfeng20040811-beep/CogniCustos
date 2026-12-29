using Avalonia;
using Avalonia.Controls;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 55, step 6c (line E's real-window pass of 12-17, ruling ㉝): small tags followed by a title on one row. In English
/// the sender's mark (M5, "Marked important by the sender") beside two other tags left the title a sliver: nothing at all on
/// the today card, one word a line in the dialog, and the report's subject ran under its status. Here the tags take their own
/// width, and the title stays on their line when it fits there whole or still gets <see cref="MinTitleWidth"/>; otherwise it
/// starts a line of its own at the full width. Tags wrap among themselves when even they are wider than the row. The last
/// child is the title and every other child a tag; hidden children take no room.
/// </summary>
public sealed class ChipsThenTitle : Panel
{
    public static readonly StyledProperty<double> MinTitleWidthProperty =
        AvaloniaProperty.Register<ChipsThenTitle, double>(nameof(MinTitleWidth), 160);

    public static readonly StyledProperty<double> LineSpacingProperty =
        AvaloniaProperty.Register<ChipsThenTitle, double>(nameof(LineSpacing), 6);

    static ChipsThenTitle() => AffectsMeasure<ChipsThenTitle>(MinTitleWidthProperty, LineSpacingProperty);

    /// <summary>The least width the title keeps beside the tags before it moves to a line of its own.</summary>
    public double MinTitleWidth
    {
        get => GetValue(MinTitleWidthProperty);
        set => SetValue(MinTitleWidthProperty, value);
    }

    /// <summary>The gap between lines when the tags or the title wrap.</summary>
    public double LineSpacing
    {
        get => GetValue(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    /// <summary>Whether the last measure put the title on a line of its own (read by the UI tests).</summary>
    public bool TitleOnOwnLine { get; private set; }

    /// <summary>The width the title would take on one line with no limit, from the last measure (read by the UI tests).</summary>
    public double TitleWholeWidth { get; private set; }

    // each shown child's line, and each line's height, from the last measure
    private readonly List<(Control Child, int Line)> _placed = [];
    private readonly List<double> _lineHeights = [];

    private Control? Title => Children.Count > 0 && Children[^1].IsVisible ? Children[^1] : null;

    protected override Size MeasureOverride(Size availableSize)
    {
        _placed.Clear();
        _lineHeights.Clear();
        TitleOnOwnLine = false;
        TitleWholeWidth = 0;
        var width = availableSize.Width;
        var title = Title;
        var line = 0;
        var x = 0.0;
        var widest = 0.0;
        _lineHeights.Add(0);

        void Place(Control child)
        {
            _placed.Add((child, line));
            x += child.DesiredSize.Width;
            widest = Math.Max(widest, x);
            _lineHeights[line] = Math.Max(_lineHeights[line], child.DesiredSize.Height);
        }

        void NewLine()
        {
            line++;
            x = 0;
            _lineHeights.Add(0);
        }

        foreach (var tag in Children)
        {
            if (!tag.IsVisible || ReferenceEquals(tag, title)) continue;
            tag.Measure(Size.Infinity);
            if (x > 0 && x + tag.DesiredSize.Width > width) NewLine();
            Place(tag);
        }

        if (title is not null)
        {
            title.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            TitleWholeWidth = title.DesiredSize.Width;
            var left = width - x;
            if (x > 0 && !double.IsInfinity(width) && TitleWholeWidth > left && left < MinTitleWidth)
            {
                NewLine();
                TitleOnOwnLine = true;
                left = width;
            }
            title.Measure(new Size(Math.Max(0, left), availableSize.Height));
            Place(title);
        }

        if (_placed.Count == 0) return default;
        var height = _lineHeights.Sum() + LineSpacing * (_lineHeights.Count - 1);
        return new Size(double.IsInfinity(width) ? widest : Math.Min(widest, width), height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var tops = new double[_lineHeights.Count];
        for (var i = 1; i < tops.Length; i++) tops[i] = tops[i - 1] + _lineHeights[i - 1] + LineSpacing;
        var title = Title;
        var x = 0.0;
        var current = 0;
        foreach (var (child, line) in _placed)
        {
            if (line != current)
            {
                current = line;
                x = 0;
            }
            var size = child.DesiredSize;
            // the title takes the rest of its line, so it trims or wraps at the row's edge and never runs past it
            var w = ReferenceEquals(child, title) ? Math.Max(0, finalSize.Width - x) : size.Width;
            child.Arrange(new Rect(x, tops[line] + (_lineHeights[line] - size.Height) / 2, w, size.Height));
            x += size.Width;
        }
        return finalSize;
    }
}
