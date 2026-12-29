using Avalonia;
using Avalonia.Controls;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 61, the coordinator's real-window pass of 12-24: a row of a sign, a name and what can be done with it. In an answer beside the page (about 330 wide)
/// the buttons took the whole row, and of the file's name nothing was left. The name stays beside the rest when it fits there whole or still gets
/// <see cref="MinNameWidth"/>; otherwise it has the first line to itself and the rest goes under it, and wraps when even that is too wide.
/// Three children, in this order: the sign, the name, the rest.
/// </summary>
public sealed class NameThenRest : Panel
{
    public static readonly StyledProperty<double> MinNameWidthProperty = AvaloniaProperty.Register<NameThenRest, double>(nameof(MinNameWidth), 160);

    static NameThenRest() => AffectsMeasure<NameThenRest>(MinNameWidthProperty);

    /// <summary>The least width a longer name keeps beside the rest before it gets a line of its own.</summary>
    public double MinNameWidth
    {
        get => GetValue(MinNameWidthProperty);
        set => SetValue(MinNameWidthProperty, value);
    }

    /// <summary>Whether the last measure put the name on a line of its own (read by the UI tests).</summary>
    public bool NameOnOwnLine { get; private set; }

    /// <summary>The sign's column, the gap between the name and the rest, the least height of a name's own line.</summary>
    private const double SignWidth = 22, Gap = 10, NameLine = 28;

    private double _nameHeight;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Children.Count != 3) throw new InvalidOperationException("NameThenRest takes three children: the sign, the name, the rest.");
        var (sign, name, rest) = (Children[0], Children[1], Children[2]);
        sign.Measure(new Size(SignWidth, double.PositiveInfinity));
        rest.Measure(Size.Infinity);
        name.Measure(Size.Infinity);
        var (whole, beside) = (name.DesiredSize.Width, rest.DesiredSize.Width);
        var text = Math.Max(0, availableSize.Width - SignWidth);
        var left = text - Gap - beside;
        NameOnOwnLine = !double.IsInfinity(availableSize.Width) && left < Math.Min(whole, MinNameWidth);
        if (!NameOnOwnLine)
        {
            if (!double.IsInfinity(left)) name.Measure(new Size(left, double.PositiveInfinity));
            return new Size(SignWidth + name.DesiredSize.Width + Gap + beside, Math.Max(sign.DesiredSize.Height, Math.Max(name.DesiredSize.Height, rest.DesiredSize.Height)));
        }

        name.Measure(new Size(text, double.PositiveInfinity));
        rest.Measure(new Size(text, double.PositiveInfinity));
        _nameHeight = Math.Max(NameLine, Math.Max(sign.DesiredSize.Height, name.DesiredSize.Height));
        return new Size(SignWidth + Math.Max(name.DesiredSize.Width, rest.DesiredSize.Width), _nameHeight + rest.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (sign, name, rest) = (Children[0], Children[1], Children[2]);
        var text = Math.Max(0, finalSize.Width - SignWidth);
        if (NameOnOwnLine)
        {
            sign.Arrange(new Rect(0, 0, SignWidth, _nameHeight));
            name.Arrange(new Rect(SignWidth, 0, text, _nameHeight));
            rest.Arrange(new Rect(SignWidth, _nameHeight, text, Math.Max(0, finalSize.Height - _nameHeight)));
            return finalSize;
        }

        var beside = rest.DesiredSize.Width;
        sign.Arrange(new Rect(0, 0, SignWidth, finalSize.Height));
        name.Arrange(new Rect(SignWidth, 0, Math.Max(0, text - Gap - beside), finalSize.Height));
        rest.Arrange(new Rect(Math.Max(SignWidth, finalSize.Width - beside), 0, beside, finalSize.Height));
        return finalSize;
    }
}
