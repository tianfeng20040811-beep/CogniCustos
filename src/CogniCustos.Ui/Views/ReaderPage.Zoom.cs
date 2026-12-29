using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// User test 12-06 (#4, #11): the page's zoom (the picture is sized here and rendered again when shown bigger),
/// Ctrl+wheel around the pointer, the wheel turning pages, and PageUp/PageDown and the arrows when the page has the keys.
/// </summary>
public sealed partial class ReaderPage
{
    private ReaderViewModel? _zoomWatched;

    private void WireZoom()
    {
        if (this.FindControl<ScrollViewer>("PageScroll") is not { } scroll) return;
        PageHost.AddHandler(PointerWheelChangedEvent, OnPageWheel, RoutingStrategies.Tunnel);
        PageHost.AddHandler(KeyDownEvent, OnPageKeyDown, RoutingStrategies.Tunnel);
        PageHost.PropertyChanged += (_, e) => { if (e.Property == BoundsProperty) ApplyZoom(); };
        scroll.ScrollChanged += (_, _) =>
        {
            if (_watched?.HasSelection == true) DrawCommitted();
            DrawSource();
        };
        DataContextChanged += (_, _) => WatchZoom();
        WatchZoom();
    }

    private void WatchZoom()
    {
        if (_zoomWatched is not null)
        {
            _zoomWatched.ZoomChanged -= ApplyZoom;
            _zoomWatched.PropertyChanged -= OnZoomReaderChanged;
        }

        _zoomWatched = Reader;
        if (_zoomWatched is not null)
        {
            _zoomWatched.ZoomChanged += ApplyZoom;
            _zoomWatched.PropertyChanged += OnZoomReaderChanged;
        }
    }

    private void OnZoomReaderChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReaderViewModel.PageBitmap)) ApplyZoom();
        // review U5: a page turned by keys, the header buttons or the index starts at the new page's top (X kept);
        // the wheel path sets its own offset right after this
        if (e.PropertyName == nameof(ReaderViewModel.CurrentPage) && Reader is { PageFit: false }
            && this.FindControl<ScrollViewer>("PageScroll") is { } scroll)
            scroll.Offset = new Vector(scroll.Offset.X, 0);
    }

    /// <summary>The page box's inside, where "fit" fits.</summary>
    private Size Viewport => this.FindControl<ScrollViewer>("PageScroll") is { } s && s.Bounds.Width > 0 ? s.Bounds.Size : PageHost.Bounds.Size;

    /// <summary>The size the page has at "fit" (Uniform in the viewport).</summary>
    private Size FitSize()
    {
        if (PageImage.Source is not Bitmap bitmap || bitmap.PixelSize.Width == 0) return default;
        var v = Viewport;
        var ratio = (double)bitmap.PixelSize.Height / bitmap.PixelSize.Width;
        var w = Math.Min(v.Width, v.Height / ratio);
        return new Size(w, w * ratio);
    }

    /// <summary>Fit: no scroll bars, the picture fits. Zoomed: the picture is fit × zoom, scroll bars both ways, a sharper render asked for.</summary>
    private void ApplyZoom()
    {
        if (Reader is not { } reader || this.FindControl<ScrollViewer>("PageScroll") is not { } scroll) return;
        if (reader.PageFit)
        {
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            PageImage.Width = double.NaN;
            PageImage.Height = double.NaN;
            return;
        }

        var fit = FitSize();
        if (fit.Width <= 0) return;
        scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        PageImage.Width = fit.Width * reader.PageZoom;
        PageImage.Height = fit.Height * reader.PageZoom;
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        reader.EnsureRenderWidth(PageImage.Width * scaling);
    }

    /// <summary>"适应宽度": the page as wide as the box.</summary>
    private void OnPageFitWidthClicked(object? sender, RoutedEventArgs e)
    {
        if (Reader is not { } reader) return;
        var fit = FitSize();
        if (fit.Width <= 0) return;
        reader.SetPageZoom(Viewport.Width / fit.Width);
    }

    /// <summary>Ctrl+wheel deltas not yet worth a zoom step (review U4).</summary>
    private double _zoomWheel;

    /// <summary>Review B2: the same for the mind map.</summary>
    private double _mapWheel;

    /// <summary>Review B2: +1 / -1 once the map's Ctrl+wheel deltas add up to a full notch, else 0.</summary>
    internal int MapWheelStep(double deltaY) => WheelStep(ref _mapWheel, deltaY);

    /// <summary>Adds a wheel delta to <paramref name="sum"/>; a full notch gives its direction and starts again.</summary>
    public static int WheelStep(ref double sum, double deltaY)
    {
        if (deltaY == 0) return 0;
        if (Math.Sign(deltaY) != Math.Sign(sum)) sum = 0;
        sum += deltaY;
        if (Math.Abs(sum) < 1) return 0;
        var direction = Math.Sign(sum);
        sum = 0;
        return direction;
    }

    private void OnPageWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Reader is not { HasPage: true } reader || this.FindControl<ScrollViewer>("PageScroll") is not { } scroll) return;

        // Ctrl+wheel: zoom around the pointer, never a page turn
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            // review U4: touchpads send many small deltas; one step per full notch, a sideways swipe is no zoom
            if (e.Delta.Y == 0) return;
            if (Math.Sign(e.Delta.Y) != Math.Sign(_zoomWheel)) _zoomWheel = 0;
            _zoomWheel += e.Delta.Y;
            if (Math.Abs(_zoomWheel) < 1) return;
            var direction = Math.Sign(_zoomWheel);
            _zoomWheel = 0;
            var before = reader.PageFit ? 1 : reader.PageZoom;
            var after = Math.Round(Math.Clamp(before + (direction > 0 ? ReaderViewModel.PageZoomStep : -ReaderViewModel.PageZoomStep),
                ReaderViewModel.MinPageZoom, ReaderViewModel.MaxPageZoom), 2);
            if (after == before) return;
            var at = e.GetPosition(scroll);
            var content = new Point(scroll.Offset.X + at.X, scroll.Offset.Y + at.Y);
            reader.SetPageZoom(after);
            scroll.UpdateLayout();
            var k = after / before;
            scroll.Offset = new Vector(Math.Max(0, content.X * k - at.X), Math.Max(0, content.Y * k - at.Y));
            return;
        }

        if (e.Delta.Y == 0) return;
        var down = e.Delta.Y < 0;
        if (!reader.PageFit)
        {
            // zoomed: scroll inside the page first; only at its end does the wheel turn the page
            var bottom = scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 1;
            var top = scroll.Offset.Y <= 1;
            if (down ? !bottom : !top) return;
        }

        e.Handled = true;
        var turned = reader.WheelTurn(e.Delta.Y, DateTime.UtcNow);
        if (turned == 0 || reader.PageFit) return;
        scroll.UpdateLayout();
        // the next page from its top, the previous one from its bottom
        scroll.Offset = new Vector(scroll.Offset.X, down ? 0 : Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
    }

    private void OnPageKeyDown(object? sender, KeyEventArgs e)
    {
        // review U2: the map panel covers the page; keys do not turn the hidden page
        if (Reader is not { HasPage: true } reader || e.KeyModifiers != KeyModifiers.None || reader.MapView.IsOpen) return;
        var step = e.Key switch
        {
            Key.PageDown or Key.Right => 1,
            Key.PageUp or Key.Left => -1,
            _ => 0,
        };
        if (step == 0) return;
        e.Handled = true;
        reader.GoToPage(reader.CurrentPage + step);
    }
}
