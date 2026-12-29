using Avalonia;
using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>The next seven days beside each other, each as wide as <see cref="StripWidths"/> gives it: a free day is narrow, the busy ones share the rest.</summary>
public sealed class StripPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var widths = Widths(availableSize.Width);
        double all = 0, height = 0;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Measure(new Size(widths[i], availableSize.Height));
            all += widths[i];
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        return new Size(all, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var widths = Widths(finalSize.Width);
        var left = 0d;
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(new Rect(left, 0, widths[i], finalSize.Height));
            left += widths[i];
        }

        return finalSize;
    }

    private IReadOnlyList<double> Widths(double width)
    {
        var busy = Children.Select(c => c.DataContext is not StripDay { IsQuiet: true }).ToList();
        return StripWidths.Of(double.IsInfinity(width) ? 7 * StripWidths.Widest : width, busy);
    }
}
