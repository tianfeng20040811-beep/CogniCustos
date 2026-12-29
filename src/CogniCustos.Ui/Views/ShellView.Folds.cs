using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace CogniCustos.Ui.Views;

public sealed partial class ShellView
{
    private const double DialogEdge = 24;

    /// <summary>While a part is being folded the dialog may come this close to the window's lower edge before it moves up.</summary>
    private const double DialogFoot = 12;

    /// <summary>The dialog's title, its buttons, the space between them and its own edges: what the scrolling part leaves.</summary>
    private const double DialogRest = 150;

    /// <summary>
    /// Design 54, R6: the dialog sits in the middle of the window, so folding a part would move its head away from the pointer.
    /// The first press keeps the top edge where it is; after that the dialog grows and shrinks at the bottom, and moves up only
    /// when it would leave the window. Closing it, or resizing the window, puts it back in the middle.
    /// </summary>
    private void WireDialogFolds()
    {
        if (this.FindControl<Border>("DialogCard") is not { Parent: Control room } card) return;
        var scroll = this.FindControl<ScrollViewer>("DialogEntryScroll");
        var words = this.FindControl<ScrollViewer>("DialogBodyScroll");
        card.AddHandler(FoldSection.ToggledEvent, (_, _) =>
        {
            if (card.VerticalAlignment == VerticalAlignment.Center)
            {
                card.Margin = new Thickness(0, Math.Max(0, card.Bounds.Top), 0, 0);
                card.VerticalAlignment = VerticalAlignment.Top;
            }

            Dispatcher.UIThread.Post(() =>
            {
                var over = card.Bounds.Bottom + DialogFoot - room.Bounds.Height;
                if (card.VerticalAlignment != VerticalAlignment.Top || over <= 0) return;
                card.Margin = new Thickness(0, Math.Max(DialogFoot, card.Margin.Top - over), 0, 0);
            }, DispatcherPriority.Background);
        });
        room.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !room.IsVisible) Centre();
        };
        room.SizeChanged += (_, _) => Centre();
        WireDialogKeys(card, room, this.FindControl<ItemsControl>("DialogButtons"));
        WireStripEdit(card, room);
        WireOverlayKeys();
        WireCoveredPages();

        void Centre()
        {
            card.VerticalAlignment = VerticalAlignment.Center;
            card.Margin = default;
            // R8: the part that scrolls is as high as this window allows, so a small window still shows the buttons
            if (room.Bounds.Height <= 0) return;
            var high = Math.Max(160, room.Bounds.Height - 2 * DialogEdge - DialogRest);
            if (scroll is not null) scroll.MaxHeight = high;
            if (words is null) return;
            words.MaxHeight = high;
            if (!room.IsVisible) words.Offset = default; // the next text starts at its top
        }
    }
}
