using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Threading;

namespace CogniCustos.Ui.Views;

/// <summary>Design 27, R26: the source sentence a line under a result jumped to, marked on the page in the highlight colour.</summary>
public partial class ReaderPage
{
    /// <summary>The marks as the view-model has them, over the page where it is drawn now (fit, zoomed or scrolled).</summary>
    private void DrawSource()
    {
        var areas = _watched?.SourceAreas ?? [];
        if (!TryPageRect(out _)) areas = [];
        while (SourceMarks.Children.Count > areas.Count) SourceMarks.Children.RemoveAt(SourceMarks.Children.Count - 1);
        while (SourceMarks.Children.Count < areas.Count)
        {
            var mark = new Rectangle { Classes = { "sourceMark" }, RadiusX = 2, RadiusY = 2 };
            mark[!Shape.FillProperty] = new DynamicResourceExtension("ReaderHighlight");
            SourceMarks.Children.Add(mark);
        }

        // the page is measured from the host's outer edge, the canvas starts inside its border
        var inner = PageHost.TranslatePoint(new Point(0, 0), SourceMarks) ?? default;
        for (var i = 0; i < areas.Count; i++)
        {
            var (from, to) = (ToViewPoint(areas[i].X0, areas[i].Y0) + inner, ToViewPoint(areas[i].X1, areas[i].Y1) + inner);
            var (x, y, width, height) = (from.X - 2, from.Y - 1, to.X - from.X + 4, to.Y - from.Y + 2);
            var mark = (Rectangle)SourceMarks.Children[i];
            // LayoutUpdated calls this on every pass: only what moved is written
            if (Math.Abs(Canvas.GetLeft(mark) - x) < 0.5 && Math.Abs(Canvas.GetTop(mark) - y) < 0.5
                && Math.Abs(mark.Width - width) < 0.5 && Math.Abs(mark.Height - height) < 0.5) continue;
            Canvas.SetLeft(mark, x);
            Canvas.SetTop(mark, y);
            (mark.Width, mark.Height) = (width, height);
        }
    }

    /// <summary>A zoomed page scrolls to the sentence, a third of the way down.</summary>
    private void BringSourceIntoView() => Dispatcher.UIThread.Post(() =>
    {
        if (_watched?.SourceAreas is not [var first, ..] || !TryPageRect(out _)) return;
        var (top, left) = (ToViewPoint(first.X0, first.Y0).Y, ToViewPoint(first.X0, first.Y0).X);
        var (width, height) = (PageScroll.Viewport.Width, PageScroll.Viewport.Height);
        var (dx, dy) = (left < 0 || left > width * 0.8 ? left - width * 0.1 : 0, top < 0 || top > height * 0.8 ? top - height / 3 : 0);
        if (dx != 0 || dy != 0)
            PageScroll.Offset = new Vector(Math.Max(0, PageScroll.Offset.X + dx), Math.Max(0, PageScroll.Offset.Y + dy));
        DrawSource();
    }, DispatcherPriority.Background);
}
