using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 53, row 25, for a panel that lies over part of a page (the course plan's list, the week from a picture): the keyboard goes into it when
/// it opens, stays in it when the button that had it is gone, and is back on the button that opened it when it closes. The page beside it can still
/// be reached with Tab. Never straight onto a button: the next Space must not press it.
/// </summary>
internal static class SidePanelKeys
{
    public static void Wire(UserControl panel, string opener)
    {
        panel.Focusable = true;
        // Tab from the panel itself would go on to what comes after it on the page
        panel.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Tab || Focused(panel) != panel) return;
            var stops = panel.GetVisualDescendants().OfType<InputElement>()
                .Where(c => c is { Focusable: true, IsTabStop: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
            (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? stops.LastOrDefault() : stops.FirstOrDefault())?.Focus(NavigationMethod.Tab, e.KeyModifiers);
            e.Handled = true;
        }, RoutingStrategies.Bubble);
        panel.AddHandler(InputElement.LostFocusEvent, (_, _) => Later(() =>
        {
            if (panel.IsEffectivelyVisible && Focused(panel) is null) panel.Focus();
        }), RoutingStrategies.Bubble, handledEventsToo: true);
        panel.PropertyChanged += (_, e) =>
        {
            if (e.Property != Avalonia.Visual.IsVisibleProperty) return;
            if (panel.IsVisible) Later(() => { if (panel.IsEffectivelyVisible && !panel.IsKeyboardFocusWithin) panel.Focus(); });
            else Later(() =>
            {
                if (panel.IsVisible || Focused(panel) is Avalonia.Visual { IsEffectivelyVisible: true } now && now != panel && !panel.IsVisualAncestorOf(now)) return;
                TopLevel.GetTopLevel(panel)?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == opener && b.IsEffectivelyVisible)?.Focus();
            });
        };
    }

    /// <summary>12-24, real window: the panel is the same one each time, so a new list opened where the last one had been scrolled to, with what is due out of sight above.</summary>
    public static void FromTheTop(ScrollViewer list) => list.PropertyChanged += (_, e) =>
    {
        if (e.Property == Avalonia.Visual.IsVisibleProperty && list.IsVisible) list.ScrollToHome();
    };

    private static IInputElement? Focused(Control panel) => TopLevel.GetTopLevel(panel)?.FocusManager?.GetFocusedElement();

    private static void Later(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Background);
}
