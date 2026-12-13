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

    private void WireTodayRoom()
    {
        // 12-10 walk-through ruling: off the today page a click anywhere but the reminders folds the cards that popped up
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (DataContext is not ShellViewModel { RemindersAtHome: false, AnyReminderOut: true } shell) return;
            if (this.FindControl<StackPanel>("ReminderLayer") is { } layer && e.Source is Visual v && (v == layer || layer.IsVisualAncestorOf(v))) return;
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

        DataContextChanged += (_, _) =>
        {
            if (DataContext is ShellViewModel shell)
                shell.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName is nameof(ShellViewModel.TodayMakesRoom) or nameof(ShellViewModel.ReminderLayerMargin)) QueueTodayFit();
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

    /// <summary>The 7 days card reaches at least to the bottom of the reminder cards beside it.</summary>
    private void FitTodayCards()
    {
        if (this.FindControl<Border>("StripCard") is not { } strip || this.FindControl<ScrollViewer>("TodayScroll") is not { } scroll) return;
        var need = 0.0;
        if (DataContext is ShellViewModel { TodayMakesRoom: true } && this.FindControl<StackPanel>("ReminderLayer") is { } layer
            && strip.TranslatePoint(new Point(0, 0), scroll) is { } top
            && layer.TranslatePoint(new Point(0, layer.Bounds.Height), scroll) is { } bottom)
            need = Math.Ceiling(bottom.Y - top.Y);
        need = Math.Max(0, need);
        if (Math.Abs(strip.MinHeight - need) > 0.5) strip.MinHeight = need;
    }
}
