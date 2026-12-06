using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// User test round 2 (12-06): the column widths from <see cref="ReaderViewModel.Layout"/>, and the two bars: a drag
/// changes the widths (kept when the drag ends), a double-click goes back to the default.
/// </summary>
public sealed partial class ReaderPage
{
    private ReaderViewModel? _layoutWatched;
    private string? _dragBar;
    private double _dragStartX;
    private double _dragStartWidth;

    private void WireLayout()
    {
        if (this.FindControl<Grid>("ReaderColumns") is not { } grid) return;
        grid.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) ApplyLayout(); };
        foreach (var (name, bar) in new[] { ("ReaderBarLeft", "left"), ("ReaderBarRight", "right") })
        {
            if (this.FindControl<Border>(name) is not { } border) continue;
            border.PointerPressed += (_, e) => OnBarPressed(bar, e);
            border.PointerMoved += OnBarMoved;
            border.PointerReleased += OnBarReleased;
            border.PointerCaptureLost += (_, _) => EndDrag();
            border.DoubleTapped += (_, e) =>
            {
                Reader?.ResetBar(bar);
                e.Handled = true;
            };
        }

        DataContextChanged += (_, _) => WatchLayout();
        WatchLayout();
    }

    private void WatchLayout()
    {
        if (_layoutWatched is not null) _layoutWatched.LayoutChanged -= ApplyLayout;
        _layoutWatched = Reader;
        if (_layoutWatched is not null) _layoutWatched.LayoutChanged += ApplyLayout;
        ApplyLayout();
    }

    /// <summary>The widths for the grid's present width; a collapsed column is a strip, its bar does nothing.</summary>
    private void ApplyLayout()
    {
        if (Reader is not { } reader || this.FindControl<Grid>("ReaderColumns") is not { } grid || grid.ColumnDefinitions.Count != 5) return;
        var total = grid.Bounds.Width;
        if (total <= 0) return;
        if (total > 0) reader.LastTotal = total;
        var (left, middle, right) = reader.Layout.Widths(total);
        var cols = grid.ColumnDefinitions;
        cols[0].Width = new GridLength(left, GridUnitType.Pixel);
        cols[2].Width = new GridLength(Math.Max(0, middle), GridUnitType.Pixel);
        cols[4].Width = new GridLength(right, GridUnitType.Pixel);
        // a bar next to a collapsed side column does not drag; with the page collapsed both bars move the split
        SetBar("ReaderBarLeft", !reader.LeftCollapsed);
        SetBar("ReaderBarRight", !reader.RightCollapsed);
    }

    private void SetBar(string name, bool active)
    {
        if (this.FindControl<Border>(name) is not { } bar) return;
        bar.IsHitTestVisible = active;
        bar.Opacity = active ? 1 : 0;
    }

    private void OnBarPressed(string bar, PointerPressedEventArgs e)
    {
        if (Reader is not { } reader || this.FindControl<Grid>("ReaderColumns") is not { } grid) return;
        if (!e.GetCurrentPoint(grid).Properties.IsLeftButtonPressed || e.ClickCount > 1) return;
        var (left, _, right) = reader.Layout.Widths(grid.Bounds.Width);
        _dragBar = bar;
        _dragStartX = e.GetPosition(grid).X;
        _dragStartWidth = bar == "left" ? left : right;
        e.Pointer.Capture(e.Source as IInputElement);
        e.Handled = true;
    }

    private void OnBarMoved(object? sender, PointerEventArgs e)
    {
        if (_dragBar is null || Reader is not { } reader || this.FindControl<Grid>("ReaderColumns") is not { } grid) return;
        var dx = e.GetPosition(grid).X - _dragStartX;
        if (_dragBar == "left") reader.DragLeftBar(_dragStartWidth + dx, grid.Bounds.Width);
        else reader.DragRightBar(_dragStartWidth - dx, grid.Bounds.Width);
        e.Handled = true;
    }

    private void OnBarReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragBar is null) return;
        e.Pointer.Capture(null);
        EndDrag();
        e.Handled = true;
    }

    private void EndDrag()
    {
        if (_dragBar is null) return;
        _dragBar = null;
        Reader?.CommitLayout();
    }
}
