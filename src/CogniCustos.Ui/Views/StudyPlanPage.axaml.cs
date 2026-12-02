using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The study plan page. The code here only measures: the space the grid has (so the hours fill
/// the card, never under 26 high, and the blocks turn compact when the columns get narrow), and
/// whether the legend fits its row (if not, it leaves out the due dates, then cuts the names).
/// </summary>
public sealed partial class StudyPlanPage : UserControl
{
    /// <summary>The hour labels' column at the left of the grid.</summary>
    private const double HourColumn = 44;

    public StudyPlanPage()
    {
        AvaloniaXamlLoader.Load(this);
        if (this.FindControl<ScrollViewer>("PlanScroll") is { } scroll)
            scroll.SizeChanged += (_, e) => ReportGrid(e.NewSize.Width, e.NewSize.Height);

        // the page got wider (assistant closed, window larger): the legend may show everything again
        if (this.FindControl<Grid>("PlanRoot") is { } root)
            root.SizeChanged += (_, e) =>
            {
                if (e.NewSize.Width > e.PreviousSize.Width + 0.5 && Plan is { } plan) plan.LegendLevel = 0;
            };

        if (this.FindControl<ItemsControl>("PlanLegend") is { } legend)
            legend.LayoutUpdated += (_, _) => FitLegend(legend);
    }

    private StudyPlanViewModel? Plan => (DataContext as ShellViewModel)?.StudyPlan;

    private void ReportGrid(double width, double height) => Plan?.SetViewport(width - HourColumn, height);

    /// <summary>
    /// One step tighter while the chips are wider than their row, never looser here: first the due
    /// dates go, then the names are cut, then the last chips fold into "+N".
    /// </summary>
    private void FitLegend(ItemsControl legend)
    {
        if (Plan is not { } plan) return;
        if (legend.ItemsPanelRoot is not StackPanel panel || legend.Bounds.Width <= 0) return;

        var shown = panel.Children.Where(child => child.DesiredSize.Width > 0).ToList();
        if (shown.Count == 0) return;
        var needed = shown.Sum(child => child.DesiredSize.Width) + (shown.Count - 1) * panel.Spacing;
        if (needed <= legend.Bounds.Width + 0.5) return;

        if (plan.LegendLevel < StudyPlanViewModel.TightestLegend) plan.LegendLevel++;
        else plan.FoldOneChip();
    }

    private StudyPlanViewModel? _watched;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_watched is not null) _watched.ScrollToPlannedHours -= OnScrollToPlannedHours;
        _watched = Plan;
        if (_watched is not null) _watched.ScrollToPlannedHours += OnScrollToPlannedHours;
        if (this.FindControl<ScrollViewer>("PlanScroll") is { Bounds.Width: > 0 } scroll)
            ReportGrid(scroll.Bounds.Width, scroll.Bounds.Height);
    }

    /// <summary>
    /// A draft opened: the hours start at the planned ones, so an early entry that stretches the
    /// grid up to 00:00 does not push the day out of sight. After layout, so the hour height is known.
    /// </summary>
    private void OnScrollToPlannedHours() =>
        Dispatcher.UIThread.Post(() =>
        {
            if (this.FindControl<ScrollViewer>("PlanScroll") is { } scroll && Plan is { } plan)
                scroll.Offset = new Vector(0, plan.ScrollTargetY);
        }, DispatcherPriority.Background);
}
