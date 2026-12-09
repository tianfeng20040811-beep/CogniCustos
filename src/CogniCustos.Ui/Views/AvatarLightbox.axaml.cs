using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>User test 12-06: the profile picture at 75 % of the window's shorter side over a dark layer.</summary>
public sealed partial class AvatarLightbox : UserControl
{
    /// <summary>The share of the window's shorter side the picture takes.</summary>
    public const double Share = 0.75;

    /// <summary>User test round 3 (12-07): a picture is shown at most this many times its own pixels (a small one stays sharp).</summary>
    public const double MaxEnlarge = 2;

    private AvatarViewModel? _watched;

    public AvatarLightbox()
    {
        AvaloniaXamlLoader.Load(this);
        SizeChanged += (_, e) => Fit(e.NewSize);
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnAvatarChanged;
            _watched = (DataContext as ShellViewModel)?.Avatar;
            if (_watched is not null) _watched.PropertyChanged += OnAvatarChanged;
            Fit(Bounds.Size);
        };
    }

    private TopLevel? _scaled;

    /// <summary>Review 3 #15: the 2x cap depends on the screen's scaling, so a move to another monitor re-fits.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scaled = TopLevel.GetTopLevel(this);
        if (_scaled is not null) _scaled.ScalingChanged += OnScalingChanged;
        Fit(Bounds.Size);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_scaled is not null) _scaled.ScalingChanged -= OnScalingChanged;
        _scaled = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnScalingChanged(object? sender, EventArgs e) => Fit(Bounds.Size);

    private void OnAvatarChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AvatarViewModel.Image) or nameof(AvatarViewModel.IsViewOpen)) Fit(Bounds.Size);
    }

    /// <summary>The picture's side for a window (or layer) of this size, in device-independent pixels.</summary>
    public static double SideFor(Size area) => Math.Max(0, Math.Floor(Share * Math.Min(area.Width, area.Height)));

    /// <summary>
    /// 12-07: the smaller of 75 % of the shorter side and twice the picture's own pixels at the screen's scaling, so a
    /// 338-pixel picture is not blown up to 1000 pixels. <paramref name="picturePixels"/> 0: no limit.
    /// </summary>
    public static double SideFor(Size area, int picturePixels, double scaling)
    {
        var side = SideFor(area);
        if (picturePixels <= 0) return side;
        return Math.Min(side, Math.Floor(MaxEnlarge * picturePixels / Math.Max(0.5, scaling)));
    }

    private void Fit(Size area)
    {
        if (this.FindControl<Border>("AvatarLightboxFrame") is not { } frame) return;
        var pixels = _watched?.Image is { } image ? Math.Min(image.PixelSize.Width, image.PixelSize.Height) : 0;
        var side = SideFor(area, pixels, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        frame.Width = side;
        frame.Height = side;
    }

    /// <summary>A press on the dark layer, not on the picture, closes it.</summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.Avatar.IsViewOpen = false;
        e.Handled = true;
    }
}
