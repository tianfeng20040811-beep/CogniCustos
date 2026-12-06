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

    public AvatarLightbox()
    {
        AvaloniaXamlLoader.Load(this);
        SizeChanged += (_, e) => Fit(e.NewSize);
    }

    /// <summary>The picture's side for a window (or layer) of this size, in device-independent pixels.</summary>
    public static double SideFor(Size area) => Math.Max(0, Math.Floor(Share * Math.Min(area.Width, area.Height)));

    private void Fit(Size area)
    {
        if (this.FindControl<Border>("AvatarLightboxFrame") is not { } frame) return;
        var side = SideFor(area);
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
