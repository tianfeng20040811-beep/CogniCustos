using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 24, R2f2: five pages stop at 1440 on a very wide window; the search box and reminders follow them.</summary>
internal static partial class Program
{
    private static void WideTests()
    {
        // 3200x1440 lays out at 1.25, a 2560 x 1152 canvas
        Test("wide_window_caps_five_pages_at_1440_and_the_search_follows", (vm, w) =>
        {
            vm.AssistantOpen = false;
            vm.Navigate(NavPage.Today);
            Pump();
            var view = w.GetVisualDescendants().OfType<ShellView>().First();
            var area = Find<Grid>(w, "PageArea");
            Check(area.Bounds.Width > 1600, $"the page area is only {area.Bounds.Width} wide; the test needs a wide one");
            var inset = vm.WideInset;
            Check(Math.Abs(inset - Math.Floor((area.Bounds.Width - 80 - 1440) / 2)) < 0.5, $"inset {inset} for an area {area.Bounds.Width}");

            var today = (Control)Find<ScrollViewer>(w, "TodayScroll").Content!;
            var page = Rect(today, view);
            var areaBox = Rect(area, view);
            var contentWidth = page.Width; // Bounds leave the margin out
            Check(Math.Abs(contentWidth - 1440) < 2, $"today's content is {contentWidth} wide, not 1440");
            var left = page.X - areaBox.X;
            var right = areaBox.Right - page.Right;
            Check(Math.Abs(left - right) < 2, $"today is not centred ({left} left, {right} right)");

            var search = Rect(Find<Panel>(w, "SearchLayer"), view);
            var pageRight = page.Right;
            Check(Math.Abs(search.Right - pageRight) < 2, $"the search box ends at {search.Right}, the page at {pageRight}");
            var drawerMargin = Find<Border>(w, "ReminderDrawer").Margin;
            Check(Math.Abs(drawerMargin.Right - (40 + inset)) < 0.5, $"the reminder drawer's right margin is {drawerMargin.Right}");
            Check(Math.Abs(vm.ReminderLayerMargin.Right - (40 + inset)) < 0.5, $"the reminder cards' right margin is {vm.ReminderLayerMargin.Right}");

            // the calendar is not capped: the search goes back to the corner
            vm.Navigate(NavPage.Calendar);
            Pump();
            Check(vm.SearchMargin.Right == 40 && vm.ReminderDrawerMargin.Right == 40, $"on the calendar the search keeps {vm.SearchMargin.Right}");
            // study is not capped, the knowledge base on the same grid is
            vm.Navigate(NavPage.Study);
            Pump();
            Check(vm.StudyPageMargin.Left == 40, "the study page was capped");
            vm.Navigate(NavPage.Knowledge);
            Pump();
            Check(Math.Abs(vm.StudyPageMargin.Left - (40 + inset)) < 0.5, "the knowledge base was not capped");
            vm.Navigate(NavPage.Today);
            Pump();
        }, 3200, 1440);

        Test("normal_window_keeps_the_pages_as_they_were", (vm, w) =>
        {
            Pump();
            Check(vm.WideInset == 0 && vm.CappedPageMargin == vm.PageMargin && vm.SearchMargin == new Thickness(0, 28, 40, 0),
                $"at 1920x1080 the inset is {vm.WideInset}");
        }, 1920, 1080);
    }
}
