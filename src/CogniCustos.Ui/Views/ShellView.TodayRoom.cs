using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// 12-10 rulings on the window-size screenshots (second round): on the today page the reminder cards sit beside the
/// next 7 days, and that row is as tall as the taller of the two, so the row under it starts below the cards at full
/// width. The cards scroll with the page. The ask pill's height is kept free under every page.
/// </summary>
public sealed partial class ShellView
{
    private bool _todayFitQueued;

    /// <summary>The 7 days was not laid out yet when it was to be measured: once more after the layout.</summary>
    private bool _fitAfterLayout;

    private void WireTodayRoom()
    {
        // 12-10 walk-through ruling: off the today page a click anywhere but the reminders folds the cards that popped up
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (DataContext is not ShellViewModel { RemindersAtHome: false, AnyReminderOut: true } shell) return;
            if (this.FindControl<StackPanel>("ReminderLayer") is { } layer && e.Source is Visual v && (v == layer || layer.IsVisualAncestorOf(v))) return;
            // the today page's own button opens the list while the cards are out; folding them first would only bring them out again
            if (this.FindControl<Button>("ReminderPill") is { IsEffectivelyVisible: true } own && e.Source is Visual on && (on == own || own.IsVisualAncestorOf(on))) return;
            shell.FoldReminders();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        if (this.FindControl<ScrollViewer>("TodayScroll") is { } scroll)
            scroll.ScrollChanged += (_, _) =>
            {
                if (DataContext is ShellViewModel shell) shell.SetTodayScroll(scroll.Offset.Y);
            };

        if (this.FindControl<StackPanel>("ReminderLayer") is { } layer)
            layer.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty) QueueTodayFit();
            };

        if (this.FindControl<Border>("StripCard") is { } strip)
            strip.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty) QueueTodayFit();
            };

        if (this.FindControl<Border>("AskPill") is { } pill)
            pill.PropertyChanged += (_, e) =>
            {
                if (e.Property == BoundsProperty && DataContext is ShellViewModel shell && pill.IsVisible) shell.SetAskPillHeight(pill.Bounds.Height);
            };

        LayoutUpdated += (_, _) =>
        {
            if (!_fitAfterLayout) return;
            _fitAfterLayout = false;
            QueueTodayFit();
        };

        DataContextChanged += (_, _) =>
        {
            if (DataContext is ShellViewModel shell)
                shell.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(ShellViewModel.TodayMakesRoom) or nameof(ShellViewModel.ReminderLayerMargin) or nameof(ShellViewModel.TodayRowMargin)) QueueTodayFit();
                };
        };
    }

    private void QueueTodayFit()
    {
        if (_todayFitQueued) return;
        _todayFitQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _todayFitQueued = false;
            FitTodayCards();
        }, DispatcherPriority.Render);
    }

    private const double CardsAboveGap = 16;

    /// <summary>
    /// The 7 days card reaches at least to the bottom of the reminder cards beside it. Beside the open assistant panel it begins under
    /// the cards that wait for an answer (12-24).
    /// </summary>
    private void FitTodayCards()
    {
        if (this.FindControl<Border>("StripCard") is not { } strip || this.FindControl<ScrollViewer>("TodayScroll") is not { } scroll) return;
        var need = 0.0;
        var above = DataContext is ShellViewModel { TodayCardsAbove: true } shell ? shell : null;
        if (above is not null && !strip.IsArrangeValid)
        {
            // the 7 days is not where its margin says yet: measured from the old place, the space went 0, 273, 546, 273, 0 for good and the
            // program stood still (12-24). It is measured after the layout that is still to come; a window that is not laid out waits.
            _fitAfterLayout = true;
        }
        else if (above is not null && this.FindControl<StackPanel>("ReminderLayer") is { } cards
            && strip.TranslatePoint(new Point(0, 0), scroll) is { } begins
            && cards.TranslatePoint(new Point(0, cards.Bounds.Height), scroll) is { } ends)
        {
            // a place is rounded to whole pixels: at 150 % an odd space puts the 7 days a third of a unit beside where an even one does, so the space went 221, 222, 221
            // for good and the program stood still (demo walk, 12-29). One unit too many is nothing to see and stays.
            var row = Math.Max(0, Math.Ceiling(ends.Y + CardsAboveGap - (begins.Y - above.CardRow)));
            if (row > above.CardRow || row < above.CardRow - 1.5) above.CardRow = row;
        }
        if (DataContext is ShellViewModel { TodayMakesRoom: true } && this.FindControl<StackPanel>("ReminderLayer") is { } layer
            && strip.TranslatePoint(new Point(0, 0), scroll) is { } top
            && layer.TranslatePoint(new Point(0, layer.Bounds.Height), scroll) is { } bottom)
            need = Math.Ceiling(bottom.Y - top.Y);
        need = Math.Max(0, need);
        if (Math.Abs(strip.MinHeight - need) > 0.5) strip.MinHeight = need;
    }
}
