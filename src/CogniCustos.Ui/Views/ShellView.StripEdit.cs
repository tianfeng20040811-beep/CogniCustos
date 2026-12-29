using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 62: the form behind an entry of the next seven days, as far as the pointer and the keyboard go.</summary>
public sealed partial class ShellView
{
    /// <param name="card">The dialog's card.</param>
    /// <param name="room">The layer it lies on; it is shown while a dialog is open.</param>
    private void WireStripEdit(Border card, Control room)
    {
        // R10: 确认删除 is for the next press only: somewhere else, and the button is 删除 again
        if (this.FindControl<Button>("StripDelete") is { } delete) delete.LostFocus += (_, _) => _vm?.DisarmStripDelete();

        // R12: the keyboard goes back to the entry; when that is not there any more, to its day
        room.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || room.IsVisible) return;
            Dispatcher.UIThread.Post(() =>
            {
                if (room.IsVisible || _vm?.TakeStripReturn() is not { } from || this.FindControl<ItemsControl>("WeekStrip") is not { IsEffectivelyVisible: true } strip) return;
                if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual { IsEffectivelyVisible: true } now and not TopLevel
                    && now != card && !card.IsVisualAncestorOf(now)) return;
                var buttons = strip.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
                (buttons.FirstOrDefault(b => b.DataContext is StripEntry entry && entry.Ref == from.Ref)
                 ?? buttons.FirstOrDefault(b => b.Classes.Contains("stripHead") && b.DataContext is StripDay day && day.Date == from.Day))?.Focus();
            }, DispatcherPriority.Background);
        };
    }
}
