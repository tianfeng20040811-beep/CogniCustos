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

    private void WireSearchBox()
    {
        if (this.FindControl<TextBox>("SearchBox") is not { } box) return;
        box.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
        box.GotFocus += (_, _) =>
        {
            if (_vm is null) return;
            _vm.Search.Focused = true;
            if (_vm.CurrentPage == NavPage.Today && this.FindControl<ScrollViewer>("TodayScroll") is { Offset.Y: > 0 } scroll) scroll.Offset = default; // it is scrolled away with the title
        };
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
