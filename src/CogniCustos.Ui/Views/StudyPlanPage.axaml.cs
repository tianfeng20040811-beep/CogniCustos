using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The study plan page. The code here only measures: the space the grid has (so the hours fill
/// the card, never under 26 high, and the blocks turn compact when the columns get narrow), and
/// whether the legend and the header fit their rows (if not, the legend leaves out the due dates, then cuts the names).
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

        if (this.FindControl<Grid>("PlanHead") is { } head)
            head.LayoutUpdated += (_, _) => FitHead(head);
    }

    /// <summary>
    /// 12-23: the title, the tag and the decisions are wider than a narrow window leaves beside the search box (English, or
    /// "press again" on the discard button), and the last button lay over the pin. First the tag goes (the buttons say the same),
    /// then the decisions move to a row of their own. The dates between them are cut before either. The widest wording of each
    /// button counts ("Click again to discard", "Move the ones I removed"), so a press or a block left out moves nothing.
    /// Design 47, 3-4 R1: 「7 天」 and 「14 天」 stand between the title and the dates. While one of them waits for its second press it is
    /// longer: then the tag stays as it is (it stands to their left, the second press would miss) and the decisions may only go down.
    /// </summary>
    private void FitHead(Grid head)
    {
        if (this.FindControl<Panel>("PlanTagHost") is not { } host || this.FindControl<Border>("PlanTag") is not { } tag
            || this.FindControl<StackPanel>("PlanDecisions") is not { IsVisible: true } decisions || head.Bounds.Width < 1 || Plan is not { } plan) return;

        const double gap = 12, dates = 100; // the dates are cut, but their start stays readable
        if (!host.IsVisible) tag.Measure(Size.Infinity);
        var title = head.Children.Where(c => c.IsVisible && c != host && c != decisions && c.Name != "PlanRange").Sum(c => c.DesiredSize.Width);
        var buttons = decisions.DesiredSize.Width - decisions.Margin.Left - decisions.Margin.Right
                      + Longer("PlanDiscard", "Plan.Discard", "Plan.DiscardArmed") + Longer("PlanReplan", "Plan.Replan", "Plan.MoveRemoved");
        var room = head.Bounds.Width - title - gap - dates - buttons;
        var (waits, low) = (plan.Days7.IsArmed || plan.Days14.IsArmed, Grid.GetRow(decisions) == 1);
        var ownRow = room < (waits && host.IsVisible ? tag.DesiredSize.Width : 0) || waits && low;
        if (!waits) host.IsVisible = ownRow || room >= tag.DesiredSize.Width;

        // the second row runs on under the search box, to the edge of the page
        var margin = ownRow ? new Thickness(0, 8, -head.Margin.Right, 0) : default;
        if (low == ownRow && decisions.Margin == margin) return;
        Grid.SetRow(decisions, ownRow ? 1 : 0);
        Grid.SetColumn(decisions, ownRow ? 0 : 5);
        Grid.SetColumnSpan(decisions, ownRow ? 6 : 1);
        decisions.Margin = margin;
    }

    /// <summary>How much wider the button gets with the longest of its wordings than it is now.</summary>
    private double Longer(string button, params string[] wordings)
    {
        if (this.FindControl<Button>(button) is not { Content: string now } shown) return 0;
        double Width(string text)
        {
            var words = new TextBlock { Text = text, FontSize = shown.FontSize, FontFamily = shown.FontFamily, FontWeight = shown.FontWeight };
            words.Measure(Size.Infinity);
            return words.DesiredSize.Width;
        }

        return Math.Max(0, wordings.Max(key => Width(Localizer.Get(key))) - Width(now));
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
