using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 14, 5.5 (P2): the mind map drawn left to right. Colours come from the existing tokens only; text wraps
/// to the level's width and ends with "…" past two lines (three for level 3).
/// </summary>
public sealed class MindMapCanvas : Control
{
    public static readonly StyledProperty<MindMapNode?> RootProperty =
        AvaloniaProperty.Register<MindMapCanvas, MindMapNode?>(nameof(Root));

    private MindMapPicture? _picture;

    static MindMapCanvas() => AffectsMeasure<MindMapCanvas>(RootProperty);

    public MindMapNode? Root
    {
        get => GetValue(RootProperty);
        set => SetValue(RootProperty, value);
    }

    /// <summary>The last layout, for tests and for saving the picture.</summary>
    public MindMapPicture? Picture => _picture;

    private const double LineHeight = 18;
    private const double PadX = 10;
    private const double PadY = 7;

    private static double FontSizeOf(int level) => level == 1 ? 14 : 13;
    private static int MaxLines(int level) => level == 3 ? 3 : 2;

    private FormattedText Text(string text, int level, IBrush brush)
    {
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, level <= 2 ? FontWeight.SemiBold : FontWeight.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, FontSizeOf(level), brush)
        {
            MaxTextWidth = MindMapLayout.MaxWidth(level) - PadX * 2,
            MaxLineCount = MaxLines(level),
            Trimming = TextTrimming.CharacterEllipsis,
            LineHeight = LineHeight,
        };
        return formatted;
    }

    private Size Measure(string text, int level)
    {
        var t = Text(text, level, Brushes.Black);
        return new Size(Math.Ceiling(t.WidthIncludingTrailingWhitespace) + PadX * 2, Math.Ceiling(t.Height) + PadY * 2);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _picture = Root is null ? null : MindMapLayout.Compute(Root, Measure);
        return _picture?.Size ?? default;
    }

    /// <summary>
    /// A theme brush. Review U11 (12-06): 存成图片 draws on a canvas that is in no window, so its own lookup finds
    /// nothing; the application's resources for the current theme are asked next, so the file has the screen's colours.
    /// </summary>
    private IBrush Brush(string key, IBrush fallback) => Lookup(key) ?? fallback;

    private IBrush? Lookup(string key)
    {
        if (this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush) return brush;
        var app = Application.Current;
        return app is not null && app.TryFindResource(key, app.ActualThemeVariant, out var shared) && shared is IBrush appBrush
            ? appBrush
            : null;
    }

    /// <summary>The fill a box of this level gets (for the export check).</summary>
    public IBrush? FillFor(int level, int branch) => level == 1 ? Lookup("Accent") : Lookup($"PlanTint{branch % 12 + 1}");

    public override void Render(DrawingContext context)
    {
        if (_picture is null) return;
        foreach (var link in _picture.Links)
        {
            var hue = Brush($"PlanHue{link.Branch % 12 + 1}", Brushes.Gray);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                var mid = (link.From.X + link.To.X) / 2;
                g.BeginFigure(link.From, false);
                g.CubicBezierTo(new Point(mid, link.From.Y), new Point(mid, link.To.Y), link.To);
                g.EndFigure(false);
            }

            context.DrawGeometry(null, new Pen(hue, 1.5), geometry);
        }

        foreach (var box in _picture.Boxes)
        {
            IBrush fill, ink;
            IPen? border = null;
            var radius = 8.0;
            switch (box.Level)
            {
                case 1:
                    fill = Brush("Accent", Brushes.SlateBlue);
                    ink = Brush("OnAccent", Brushes.White);
                    radius = 10;
                    break;
                case 2:
                    // user test 12-06 (#6): the second level weighs more than the third: a 1.5 border in the branch's hue, semi-bold text
                    fill = Brush($"PlanTint{box.Branch % 12 + 1}", Brushes.WhiteSmoke);
                    border = new Pen(Brush($"PlanHue{box.Branch % 12 + 1}", Brushes.Gray), 1.5);
                    ink = Brush("Text1", Brushes.Black);
                    break;
                default:
                    // #6: the third level in its branch's tint, not white boxes that all look alike
                    fill = Brush($"PlanTint{box.Branch % 12 + 1}", Brushes.WhiteSmoke);
                    ink = Brush("Text1", Brushes.Black);
                    // U11: with no theme at all, a thin border keeps the box visible on a white page
                    if (Lookup($"PlanTint{box.Branch % 12 + 1}") is null) border = new Pen(Brushes.LightGray, 1);
                    break;
            }

            context.DrawRectangle(fill, border, box.Bounds, radius, radius);
            context.DrawText(Text(box.Node.Text, box.Level, ink), new Point(box.Bounds.X + PadX, box.Bounds.Y + PadY));
        }
    }
}
