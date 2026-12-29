using Avalonia;
using Avalonia.Controls;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The reminder cards. In a layer 360 wide they stand under each other. Above the 7 days, beside the open assistant panel, they lie side by side and share its width (user, 12-24:
/// "I quite like the small cards"; one under the other they pushed the 7 days out of sight and left the page empty at their left). A card alone stays small, at the right.
/// </summary>
public sealed class SmallCards : Panel
{
    private const double Gap = ShellViewModel.CardGap;
    private const double Small = 360;
    private const double Widest = 440;

    public static readonly StyledProperty<int> InRowProperty = AvaloniaProperty.Register<SmallCards, int>(nameof(InRow));

    static SmallCards() => AffectsMeasure<SmallCards>(InRowProperty);

    /// <summary>So many lie side by side; 0 and 1: under each other.</summary>
    public int InRow
    {
        get => GetValue(InRowProperty);
        set => SetValue(InRowProperty, value);
    }

    private int Columns(int cards) => Math.Max(1, Math.Min(InRow, cards));

    private static double CardWidth(double width, int columns) => columns == 1 ? Math.Min(width, Small) : Math.Min(Widest, (width - Gap * (columns - 1)) / columns);

    /// <summary>A folded card is there and takes no room.</summary>
    private List<Control> Shown() => Children.Where(c => c.DataContext is not ReminderCard { IsShown: false }).ToList();

    protected override Size MeasureOverride(Size availableSize)
    {
        var shown = Shown();
        var width = double.IsInfinity(availableSize.Width) ? Small : availableSize.Width;
        var card = CardWidth(width, Columns(shown.Count));
        foreach (var child in Children) child.Measure(new Size(card, double.PositiveInfinity));
        return new Size(width, Rows(shown).Select(r => r.Max(c => c.DesiredSize.Height)).DefaultIfEmpty().Sum() + Gap * Math.Max(0, Rows(shown).Count() - 1));
    }

    private IEnumerable<Control[]> Rows(IReadOnlyList<Control> shown) => shown.Chunk(Columns(shown.Count));

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shown = Shown();
        var columns = Columns(shown.Count);
        var card = CardWidth(finalSize.Width, columns);
        var left = finalSize.Width - columns * card - Gap * (columns - 1);
        var top = 0d;
        foreach (var child in Children.Except(shown)) child.Arrange(default);
        foreach (var row in Rows(shown))
        {
            var height = row.Max(c => c.DesiredSize.Height);
            for (var i = 0; i < row.Length; i++) row[i].Arrange(new Rect(left + i * (card + Gap), top, card, height));
            top += height + Gap;
        }

        return finalSize;
    }
}
