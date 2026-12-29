using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 24, 3.2: the shell sits in a Viewbox. In the adaptive layout it takes the logical size that fills the
/// window (<see cref="CanvasLayout.Compute"/>), so the Viewbox's factor is exactly the text scale and nothing is left
/// white; in the fixed layout it stays 1280x720 as before. The size comes from the Viewbox's parent (the Viewbox's own
/// bounds are the scaled size).
/// </summary>
public sealed partial class ShellView
{
    // FB-31 (12-16): 100, not 112; 7 x (100 + 2) = 714 fits the 738 the page has at 1280x720 with the assistant open, and the 718 beside the reminder cards (12-24)
    private const double StripMinWidth = 7 * (100 + 2);
    private Control? _canvasHost;
    private Window? _hookedWindow;
    private ShellViewModel? _canvasVm;

    private void WireCanvas()
    {
        AttachedToVisualTree += (_, _) => HookCanvas();
        // design 24, Y4 and Y5: the view hooks the window it sits in (the demo's and the real program's alike)
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not Window window || _hookedWindow == window) return;
            _hookedWindow = window;
            QuitGuard.Attach(window);
            WindowPin.Attach(window);
            WindowFront.Attach(window); // design 45, 1-3
        };
        DetachedFromVisualTree += (_, _) => UnhookCanvas();
        DataContextChanged += (_, _) =>
        {
            if (_canvasVm is not null)
            {
                _canvasVm.LayoutModeChanged -= OnLayoutModeChanged;
                _canvasVm.PropertyChanged -= OnCanvasVmChanged;
            }

            _canvasVm = DataContext as ShellViewModel;
            if (_canvasVm is not null)
            {
                _canvasVm.LayoutModeChanged += OnLayoutModeChanged;
                _canvasVm.PropertyChanged += OnCanvasVmChanged;
                if (this.FindControl<Grid>("PageArea") is { } area) _canvasVm.SetPageAreaWidth(area.Bounds.Width);
            }

            ApplyCanvas();
        };

        // design 24, R2f2: the page area's width decides how far a capped page is pulled in
        if (this.FindControl<Grid>("PageArea") is { } area)
            area.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty && DataContext is ShellViewModel shell) shell.SetPageAreaWidth(area.Bounds.Width);
            };

        if (this.FindControl<ScrollViewer>("WeekStripScroll") is { } strip)
            strip.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty) FitWeekStrip();
            };
    }

    private void HookCanvas()
    {
        UnhookCanvas();
        _canvasHost = this.FindAncestorOfType<Viewbox>()?.GetVisualParent() as Control;
        if (_canvasHost is not null) _canvasHost.PropertyChanged += OnHostChanged;
        ApplyCanvas();
    }

    private void UnhookCanvas()
    {
        if (_canvasHost is not null) _canvasHost.PropertyChanged -= OnHostChanged;
        _canvasHost = null;
    }

    private void OnHostChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty) ApplyCanvas();
    }

    private void OnLayoutModeChanged(object? sender, EventArgs e) => ApplyCanvas();

    private void OnCanvasVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ShellViewModel.IsCompact) or nameof(ShellViewModel.IsNavCompact)) ApplyCompact();
    }

    /// <summary>R2a-R2c: size the shell for the window it is in.</summary>
    private void ApplyCanvas()
    {
        if (_canvasVm is not { } vm || _canvasHost is not { } host) return;
        var size = host.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;

        double width = CanvasLayout.DesignWidth, height = CanvasLayout.DesignHeight;
        if (vm.IsAdaptiveLayout) (_, width, height) = CanvasLayout.Compute(size.Width, size.Height);
        if (double.IsNaN(Width) || Math.Abs(Width - width) > 0.01) Width = width;
        if (double.IsNaN(Height) || Math.Abs(Height - height) > 0.01) Height = height;
        vm.SetCanvas(width, height);
        ApplyCompact();
    }

    /// <summary>
    /// R2d: icons-only navigation 60 wide; when narrow, the assistant panel lies over the right of the page
    /// (column 1, above it, with a shadow on its left) instead of taking a column of its own.
    /// </summary>
    private void ApplyCompact()
    {
        if (_canvasVm is not { } vm || this.FindControl<Grid>("RootGrid") is not { } root) return;
        root.Classes.Set("compact", vm.IsNavCompact);
        var navWidth = vm.IsNavCompact ? 60 : 76;
        if (Math.Abs(root.ColumnDefinitions[0].Width.Value - navWidth) > 0.01)
            root.ColumnDefinitions[0].Width = new GridLength(navWidth);

        if (this.FindControl<Border>("AssistantPanel") is { } panel)
        {
            Grid.SetColumn(panel, vm.IsCompact ? 1 : 2);
            panel.HorizontalAlignment = vm.IsCompact ? Avalonia.Layout.HorizontalAlignment.Right : Avalonia.Layout.HorizontalAlignment.Stretch;
            panel.ZIndex = vm.IsCompact ? 9 : 0;
            if (vm.IsCompact) panel[!Border.BoxShadowProperty] = new DynamicResourceExtension("ShadowDrawer");
            else panel.ClearValue(Border.BoxShadowProperty);
        }
    }

    /// <summary>R2h: the week strip fills the page, but no day with entries is narrower than 100 (FB-31).</summary>
    private void FitWeekStrip()
    {
        if (this.FindControl<ScrollViewer>("WeekStripScroll") is not { } scroll
            || this.FindControl<ItemsControl>("WeekStrip") is not { } strip) return;
        var width = Math.Max(StripMinWidth, scroll.Bounds.Width);
        if (double.IsNaN(strip.Width) || Math.Abs(strip.Width - width) > 0.5) strip.Width = width;
    }
}
