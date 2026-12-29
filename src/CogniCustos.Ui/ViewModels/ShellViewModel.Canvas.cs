using System;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 24, 3.2: the window layout. Adaptive (the default) fills the window with a canvas of the window's shape;
/// fixed keeps the old 1280x720 canvas scaled as a whole. The view measures the window and calls <see cref="SetCanvas"/>.
/// </summary>
public sealed partial class ShellViewModel
{
    public const string LayoutAdaptive = "adaptive";
    public const string LayoutFixed = "fixed";

    private bool? _adaptive;
    private double _canvasWidth = CanvasLayout.DesignWidth;
    private double _canvasHeight = CanvasLayout.DesignHeight;
    private bool _isCompact;
    private bool _isNavCompact;

    /// <summary>R2c: the saved choice, read once; anything but "fixed" is adaptive.</summary>
    public bool IsAdaptiveLayout
    {
        get => _adaptive ??= !string.Equals(_source.WindowLayout(), LayoutFixed, StringComparison.OrdinalIgnoreCase);
        set
        {
            if (IsAdaptiveLayout == value) return;
            _adaptive = value;
            _source.SetWindowLayout(value ? LayoutAdaptive : LayoutFixed);
            OnPropertyChanged(nameof(IsAdaptiveLayout));
            OnPropertyChanged(nameof(IsFixedLayout));
            LayoutModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsFixedLayout
    {
        get => !IsAdaptiveLayout;
        set => IsAdaptiveLayout = !value;
    }

    /// <summary>The view re-measures when the mode changes, so the switch takes effect at once.</summary>
    public event EventHandler? LayoutModeChanged;

    /// <summary>The logical size the shell is laid out at (R2b); the floating calendar keeps inside it.</summary>
    public double CanvasWidth => _canvasWidth;
    public double CanvasHeight => _canvasHeight;

    /// <summary>R2d: adaptive and narrower than 1280 logical pixels: the assistant panel lies over the page.</summary>
    public bool IsCompact => _isCompact;

    /// <summary>R2d: compact, or adaptive and shorter than 720: the navigation shows icons only and is 60 wide.</summary>
    public bool IsNavCompact => _isNavCompact;

    /// <summary>The view's measurement: the canvas it laid out and whether that is the adaptive layout.</summary>
    public void SetCanvas(double width, double height)
    {
        var adaptive = IsAdaptiveLayout;
        var compact = adaptive && CanvasLayout.IsCompactWidth(width);
        var navCompact = compact || (adaptive && CanvasLayout.IsShortHeight(height));
        var changed = Math.Abs(width - _canvasWidth) > 0.01 || Math.Abs(height - _canvasHeight) > 0.01;
        _canvasWidth = width;
        _canvasHeight = height;
        Calendar.CanvasWidth = width;
        Calendar.CanvasHeight = height;
        if (changed)
        {
            OnPropertyChanged(nameof(CanvasWidth));
            OnPropertyChanged(nameof(CanvasHeight));
        }

        if (compact != _isCompact)
        {
            _isCompact = compact;
            OnPropertyChanged(nameof(IsCompact));
            OnPropertyChanged(nameof(ShowPanelToast));
            RaiseCards();
            OnPropertyChanged(nameof(ReminderDrawerMargin));
        }

        if (navCompact != _isNavCompact)
        {
            _isNavCompact = navCompact;
            OnPropertyChanged(nameof(IsNavCompact));
        }
    }

    /// <summary>
    /// Y2: the reminder cards start below the page header (84) and line up with it on the right (40), so the
    /// reminder count and the search box stay clickable. R2d: in the compact layout the open assistant panel lies
    /// over the page, so the cards move 360 to the left of it.
    /// 12-10 ruling (second): on the today page the cards sit beside the next 7 days and scroll with the page. 12-24: the same where they
    /// lie above the 7 days (<see cref="TodayCardsAbove"/>). The folded button's own row under the header is the button's.
    /// </summary>
    public Avalonia.Thickness ReminderLayerMargin =>
        new(0, 84 + _foldRow + (TodayCardsAbove ? 10 : 0) - (TodayMakesRoom || TodayCardsAbove ? _todayScrollY : 0), 40 + (_isCompact && _assistantOpen ? 360 : 0) + RightShift, 0);
}
