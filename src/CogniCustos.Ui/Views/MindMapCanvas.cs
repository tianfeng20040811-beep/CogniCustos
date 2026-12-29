using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 14, 5.5 (P2): the mind map drawn left to right. Colours come from the existing tokens only; text wraps
/// to the level's width and ends with "…" past two lines (three for level 3).
/// </summary>
public sealed class MindMapCanvas : Control, ICustomHitTest
{
    public static readonly StyledProperty<MindMapNode?> RootProperty =
        AvaloniaProperty.Register<MindMapCanvas, MindMapNode?>(nameof(Root));

    /// <summary>Design 33, R11: the node whose card is open gets a 2-wide Accent border (never in a saved picture).</summary>
    public static readonly StyledProperty<MindMapNode?> SelectedProperty =
        AvaloniaProperty.Register<MindMapCanvas, MindMapNode?>(nameof(Selected));

    /// <summary>Design 33, R57: draw the root's children as a top-to-bottom flow (an answer approach).</summary>
    public static readonly StyledProperty<bool> FlowProperty =
        AvaloniaProperty.Register<MindMapCanvas, bool>(nameof(Flow));

    /// <summary>Design 33, R58: the found sentence of each step of a flow, by step number from 1.</summary>
    public static readonly StyledProperty<IReadOnlyDictionary<int, string>?> QuotesProperty =
        AvaloniaProperty.Register<MindMapCanvas, IReadOnlyDictionary<int, string>?>(nameof(Quotes));

    private static readonly Cursor HandCursor = new(StandardCursorType.Hand);

    /// <summary>Design 49, 5-1: drawn for a saved picture on white: the light colours, whatever the window has.</summary>
    public bool OnPaper { get; init; }

    public MindMapCanvas() => ActualThemeVariantChanged += (_, _) => InvalidateVisual(); // the colours are looked up while drawing

    private MindMapPicture? _picture;

    static MindMapCanvas()
    {
        AffectsMeasure<MindMapCanvas>(RootProperty, FlowProperty, QuotesProperty);
        AffectsRender<MindMapCanvas>(SelectedProperty);
    }

    public IReadOnlyDictionary<int, string>? Quotes
    {
        get => GetValue(QuotesProperty);
        set => SetValue(QuotesProperty, value);
    }

    public bool Flow
    {
        get => GetValue(FlowProperty);
        set => SetValue(FlowProperty, value);
    }

    public MindMapNode? Selected
    {
        get => GetValue(SelectedProperty);
        set => SetValue(SelectedProperty, value);
    }

    /// <summary>Design 33, R10: which boxes can be clicked (null: none).</summary>
    public Func<MindMapNode, int, bool>? Selectable { get; set; }

    /// <summary>Design 33, R11: a clickable box was clicked.</summary>
    public event Action<MindMapBox>? NodeClicked;

    /// <summary>Design 33, step 3: the clickable box under this point of the picture, or null.</summary>
    public MindMapBox? NodeAt(Point point)
    {
        // design 33, R57: the boxes of a flow cannot be clicked
        if (_picture is null || Flow || Selectable is not { } can) return null;
        for (var k = _picture.Boxes.Count - 1; k >= 0; k--)
        {
            var box = _picture.Boxes[k];
            if (box.Bounds.Contains(point)) return can(box.Node, box.Level) ? box : null;
        }

        return null;
    }

    /// <summary>The whole drawn area takes the pointer, so a click between boxes still arrives (and selects nothing).</summary>
    public bool HitTest(Point point) => new Rect(Bounds.Size).Contains(point);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = NodeAt(e.GetPosition(this)) is null ? null : HandCursor;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Cursor = null;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (NodeAt(e.GetPosition(this)) is not { } box) return;
        NodeClicked?.Invoke(box);
        e.Handled = true;
    }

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
    private int MaxLines(int level) => level == 3 || (Flow && level == 2) ? 3 : 2;

    private double MaxWidth(int level) => Flow && level == 2 ? MindMapLayout.FlowStepWidth : MindMapLayout.MaxWidth(level);

    private FormattedText Text(string text, int level, IBrush brush)
    {
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, level <= 2 ? FontWeight.SemiBold : FontWeight.Normal);
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, FontSizeOf(level), brush)
        {
            MaxTextWidth = MaxWidth(level) - PadX * 2,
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
        _picture = Root is null ? null : Flow ? MindMapLayout.ComputeFlow(Root, Measure, Quotes) : MindMapLayout.Compute(Root, Measure);
        return _picture?.Size ?? default;
    }

    /// <summary>
    /// A theme brush. Review U11 (12-06): 存成图片 draws on a canvas that is in no window, so its own lookup finds
    /// nothing; the application's resources for the current theme are asked next, so the file has the screen's colours.
    /// </summary>
    private IBrush Brush(string key, IBrush fallback) => Lookup(key) ?? fallback;

    private IBrush? Lookup(string key)
    {
        if (!OnPaper && this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush) return brush;
        var app = Application.Current;
        return app is not null && app.TryFindResource(key, OnPaper ? Avalonia.Styling.ThemeVariant.Light : app.ActualThemeVariant, out var shared) && shared is IBrush appBrush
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
            if (link.Straight)
            {
                // design 33, R57: a straight 1.5 line ending in a 6-pixel arrow head
                var pen = new Pen(hue, 1.5);
                var tip = link.To;
                var back = link.From - tip;
                var length = Math.Sqrt(back.X * back.X + back.Y * back.Y);
                var unit = length > 0 ? back / length : new Vector(0, -1);
                var side = new Vector(-unit.Y, unit.X);
                context.DrawLine(pen, link.From, tip - unit * 2);
                var head = new StreamGeometry();
                using (var h = head.Open())
                {
                    h.BeginFigure(tip, true);
                    h.LineTo(tip + unit * 6 + side * 4);
                    h.LineTo(tip + unit * 6 - side * 4);
                    h.EndFigure(true);
                }

                context.DrawGeometry(hue, null, head);
                continue;
            }

            if (link.Dashed)
            {
                context.DrawLine(new Pen(hue, 1.2) { DashStyle = DashStyle.Dash }, link.From, link.To); // R58
                continue;
            }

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
            if (Selected is { } chosen && ReferenceEquals(chosen, box.Node))
                context.DrawRectangle(null, new Pen(Brush("Accent", Brushes.SlateBlue), 2), box.Bounds.Inflate(1), radius + 1, radius + 1);
            context.DrawText(Text(box.Shown ?? box.Node.Text, box.Level, ink), new Point(box.Bounds.X + PadX, box.Bounds.Y + PadY));
        }
    }
}
