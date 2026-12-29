using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 12-23 (design 53, row 25): the keyboard goes into a dialog when it opens, Tab stays inside it, and closing it puts the keyboard back
/// where it was. Before, it stayed on the button behind: Tab walked through the covered page, and Space pressed that button again.
/// </summary>
public sealed partial class ShellView
{
    /// <summary>The other windows inside the window (import, saved to, a mail, what goes to the cloud): the same, never into a box.</summary>
    private void WireOverlayKeys()
    {
        foreach (var name in new[] { "MailReportOverlay", "MailViewerOverlay", "SavedOverlay", "ImportOverlay", "OutboundOverlay" })
            if (this.FindControl<Grid>(name) is { } room && room.Children.OfType<Border>().LastOrDefault() is { } card)
                WireDialogKeys(card, room, toBox: false);
    }

    /// <param name="buttons">The dialog's buttons when they are replaced by those of its next step.</param>
    private void WireDialogKeys(Border card, Control room, ItemsControl? buttons = null, bool toBox = true)
    {
        card.Focusable = true;
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        IInputElement? before = null;
        // the button that had the keyboard is gone (the dialog shows its next step): the keyboard stays in the dialog
        if (buttons is not null)
            buttons.ContainerClearing += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (room.IsVisible && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null) Enter();
            }, DispatcherPriority.Background);
        // Tab from the dialog itself (nothing chosen in it yet) went to the page behind: the cycle only counts from inside
        card.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Tab || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() != card) return;
            var stops = card.GetVisualDescendants().OfType<InputElement>()
                .Where(c => c is { Focusable: true, IsTabStop: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
            (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? stops.LastOrDefault() : stops.FirstOrDefault())?.Focus(NavigationMethod.Tab, e.KeyModifiers);
            e.Handled = true;
        };
        room.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            var keyboard = TopLevel.GetTopLevel(this)?.FocusManager;
            if (room.IsVisible)
            {
                before = keyboard?.GetFocusedElement();
                Dispatcher.UIThread.Post(Enter, DispatcherPriority.Background);
                return;
            }

            var back = before;
            before = null;
            Dispatcher.UIThread.Post(() =>
            {
                if (room.IsVisible || back is not Visual { IsEffectivelyVisible: true }) return;
                var now = keyboard?.GetFocusedElement() as Visual;
                if (now is null || now == card || card.IsVisualAncestorOf(now) || !now.IsEffectivelyVisible) back.Focus();
            }, DispatcherPriority.Background);
        };

        void Enter()
        {
            if (!room.IsVisible || card.IsKeyboardFocusWithin) return;
            // the box to type in when there is one. Never a button: a dialog may open while the student is typing,
            // and the next Space or Enter must not answer it.
            var box = !toBox ? null : card.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });
            if (box is null) card.Focus();
            else
            {
                box.Focus();
                box.CaretIndex = box.Text?.Length ?? 0;
            }
        }
    }
}
