using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 32, 3.3: the saved conversations in the assistant panel; its own keys never reach the page behind it (section 4).</summary>
public partial class AssistantHistoryView : UserControl
{
    public AssistantHistoryView()
    {
        AvaloniaXamlLoader.Load(this);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private AssistantHistoryViewModel? History => DataContext as AssistantHistoryViewModel;

    /// <summary>R21: a press outside the row whose 删除 was pressed once takes that back.</summary>
    private void OnPressed(object? sender, PointerPressedEventArgs e) =>
        History?.Disarm(e.Source is Visual inside ? RowOf(inside) : null);

    private static HistoryRow? RowOf(Visual visual) =>
        visual.GetSelfAndVisualAncestors().OfType<StyledElement>().Select(v => v.DataContext).OfType<HistoryRow>().FirstOrDefault();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && History is { IsOpen: true } history)
        {
            history.StepBack();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        // an input method still composing reports ImeProcessed, not Enter, so its Enter is left alone
        if (e.Key != Key.Enter || sender is not Control { DataContext: HistoryRow row }) return;
        e.Handled = true;
        row.SaveNameCommand.Execute(null);
    }

    /// <summary>A name box or 「再点一次删除」 that appears takes the keyboard.</summary>
    private void OnShown(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || e.NewValue is not true || sender is not Control shown) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (!shown.IsEffectivelyVisible) return;
            shown.Focus();
            (shown as TextBox)?.SelectAll();
        }, DispatcherPriority.Background);
    }
}
