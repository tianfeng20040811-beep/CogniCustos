using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>User test 12-07: a sent picture, whole and large, over a dark layer (like <see cref="AvatarLightbox"/>).</summary>
public sealed partial class PictureLightbox : UserControl
{
    /// <summary>The share of the window's width the picture may take.</summary>
    public const double WidthShare = 0.9;

    /// <summary>The share of the window's height the picture may take (the hint line sits under it).</summary>
    public const double HeightShare = 0.8;

    private ShellViewModel? _watched;
    private TopLevel? _scaled;

    public PictureLightbox()
    {
        AvaloniaXamlLoader.Load(this);
        SizeChanged += (_, e) => Fit(e.NewSize);
        DataContextChanged += (_, _) =>
        {
            if (_watched is not null) _watched.PropertyChanged -= OnShellChanged;
            _watched = DataContext as ShellViewModel;
            if (_watched is not null) _watched.PropertyChanged += OnShellChanged;
            Fit(Bounds.Size);
        };
    }

    /// <summary>The 2x cap depends on the screen's scaling, so a move to another monitor re-fits (as the profile picture's view).</summary>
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

    private void OnShellChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.ViewedPicture)) Fit(Bounds.Size);
    }

    /// <summary>
    /// The picture's size in a window (or layer) of this size, in device-independent pixels: the whole picture, at most
    /// <see cref="WidthShare"/> of the width, <see cref="HeightShare"/> of the height and twice its own pixels at this scaling.
    /// </summary>
    public static Size FitFor(Size area, PixelSize picture, double scaling)
    {
        if (picture.Width <= 0 || picture.Height <= 0) return default;
        var factor = Math.Min(Math.Min(WidthShare * area.Width / picture.Width, HeightShare * area.Height / picture.Height),
            AvatarLightbox.MaxEnlarge / Math.Max(0.5, scaling));
        factor = Math.Max(0, factor);
        return new Size(Math.Floor(factor * picture.Width), Math.Floor(factor * picture.Height));
    }

    private void Fit(Size area)
    {
        if (this.FindControl<Border>("PictureLightboxFrame") is not { } frame || _watched?.ViewedPicture is not { } image) return;
        var size = FitFor(area, image.PixelSize, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        frame.Width = size.Width;
        frame.Height = size.Height;
    }

    /// <summary>
    /// A press on the dark layer, not on the picture, closes it; not the second press of the double click that opened it (53 #11:
    /// this layer sits on the window, outside the shell's watch, and a picture is no button), as the dialog's dark layer since 12-07.
    /// </summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount > 1) return;
        (DataContext as ShellViewModel)?.ClosePicture();
    }
}
