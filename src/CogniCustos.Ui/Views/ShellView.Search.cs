using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Global search (三层规划 十.2): the box's keys and focus.</summary>
public sealed partial class ShellView
{
    private SearchViewModel? _search;

    /// <summary>User test 12-06 (#3): one stored pixel to one screen pixel, whatever the system scaling is.</summary>
    private void FitAvatarView()
    {
        if (this.FindControl<Image>("AvatarViewImage") is not { Source: Avalonia.Media.Imaging.Bitmap bitmap } image) return;
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        image.Width = bitmap.PixelSize.Width / scaling;
        image.Height = bitmap.PixelSize.Height / scaling;
    }

    private void WireSearchBox()
    {
        if (this.FindControl<Image>("AvatarViewImage") is { } avatarView)
            avatarView.PropertyChanged += (_, e) => { if (e.Property == Image.SourceProperty || e.Property == IsVisibleProperty) FitAvatarView(); };
        if (this.FindControl<Border>("AvatarViewCard") is { } card) card.AttachedToVisualTree += (_, _) => FitAvatarView();
        if (this.FindControl<TextBox>("SearchBox") is not { } box) return;
        box.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        box.GotFocus += (_, _) => { if (_vm is not null) _vm.Search.Focused = true; };
        // clicking a row moves the focus into the panel: only a focus outside the search layer closes it
        box.LostFocus += (_, _) => Dispatcher.UIThread.Post(CloseSearchIfOutside);
        if (this.FindControl<Panel>("SearchLayer") is { } layer)
            layer.LostFocus += (_, _) => Dispatcher.UIThread.Post(CloseSearchIfOutside);
        DataContextChanged += (_, _) => HookSearch();
        HookSearch();
    }

    private void HookSearch()
    {
        if (_search is not null) _search.FocusRequested -= FocusSearchBox;
        _search = (DataContext as ShellViewModel)?.Search;
        if (_search is not null) _search.FocusRequested += FocusSearchBox;
    }

    private void FocusSearchBox() => Dispatcher.UIThread.Post(() =>
    {
        if (this.FindControl<TextBox>("SearchBox") is not { } box) return;
        box.Focus();
        box.CaretIndex = box.Text?.Length ?? 0;
    });

    private void CloseSearchIfOutside()
    {
        if (_vm is null) return;
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        var layer = this.FindControl<Panel>("SearchLayer");
        if (focused is not null && layer is not null && (focused == layer || layer.IsVisualAncestorOf(focused))) return;
        _vm.Search.Focused = false;
        _vm.Search.PanelOpen = false;
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;
        var search = _vm.Search;
        switch (e.Key)
        {
            case Key.Down: search.MoveSelection(1); e.Handled = true; break;
            case Key.Up: search.MoveSelection(-1); e.Handled = true; break;
            case Key.Enter: search.Enter(); e.Handled = true; break;
            case Key.Escape:
                search.Escape();
                e.Handled = true;
                break;
        }
    }
}
