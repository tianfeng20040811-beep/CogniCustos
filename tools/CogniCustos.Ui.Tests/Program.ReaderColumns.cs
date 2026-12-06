using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>User test 12-06, second round: the reader's three columns (collapse one, drag the bars, kept for the next start).</summary>
internal static partial class Program
{
    private static void ReaderColumnsTests()
    {
        Test("reader_columns_collapse_one_at_a_time_and_leave_a_strip", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var grid = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "ReaderColumns");
            Control Named(string name) => w.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);
            Check(grid.ColumnDefinitions[0].Width.Value == ReaderLayout.DefaultLeft && grid.ColumnDefinitions[4].Width.Value == ReaderLayout.DefaultRight,
                $"the default widths are {grid.ColumnDefinitions[0].Width} / {grid.ColumnDefinitions[4].Width}");

            vm.Reader.ToggleColumnCommand.Execute("left");
            Pump();
            Check(vm.Reader.LeftCollapsed && !Named("ReaderSummaryCard").IsVisible && Named("ReaderStripLeft").IsVisible, "the left column did not collapse to its strip");
            Check(grid.ColumnDefinitions[0].Width.Value == ReaderLayout.Strip, $"the strip is {grid.ColumnDefinitions[0].Width}");

            vm.Reader.ToggleColumnCommand.Execute("right");
            Pump();
            Check(vm.Reader.RightCollapsed && !vm.Reader.LeftCollapsed && Named("ReaderSummaryCard").IsVisible, "collapsing a second column did not open the first");

            vm.Reader.ToggleColumnCommand.Execute("middle");
            Pump();
            Check(vm.Reader.MiddleCollapsed && !vm.Reader.RightCollapsed && !Named("ReaderMiddle").IsVisible && Named("ReaderStripMiddle").IsVisible,
                "the page column did not collapse");
            var halves = (grid.ColumnDefinitions[0].Width.Value, grid.ColumnDefinitions[4].Width.Value);
            Check(Math.Abs(halves.Item1 - halves.Item2) < 2, $"the two columns left do not share the room: {halves}");

            // the strip opens its column again
            ((Button)Named("ReaderStripMiddle")).Command!.Execute("middle");
            Pump();
            Check(vm.Reader.Layout.Collapsed == string.Empty && Named("ReaderMiddle").IsVisible, "the strip did not open the page column");
            vm.Reader.Close();
        });

        Test("reader_columns_drag_within_limits_double_click_resets", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var grid = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "ReaderColumns");
            var total = grid.Bounds.Width;
            vm.Reader.DragLeftBar(400, total);
            Pump();
            Check(grid.ColumnDefinitions[0].Width.Value == 400, $"the left column is {grid.ColumnDefinitions[0].Width} after a drag to 400");
            vm.Reader.DragLeftBar(20, total);
            Check(vm.Reader.Layout.LeftWidth == ReaderLayout.MinLeft, $"the left column went below its minimum: {vm.Reader.Layout.LeftWidth}");
            vm.Reader.DragRightBar(5000, total);
            Pump();
            Check(grid.ColumnDefinitions[2].Width.Value >= ReaderLayout.MinMiddle - 0.5, $"the page column was squeezed to {grid.ColumnDefinitions[2].Width}");
            vm.Reader.ResetBar("right");
            vm.Reader.ResetBar("left");
            Check(vm.Reader.Layout.LeftWidth == ReaderLayout.DefaultLeft && vm.Reader.Layout.RightWidth == ReaderLayout.DefaultRight, "a double-click did not go back to the default");

            // with the page collapsed, a bar moves the split between the two columns left
            vm.Reader.ToggleColumnCommand.Execute("middle");
            vm.Reader.DragLeftBar(total * 0.3, total);
            Check(vm.Reader.Layout.SplitShare < 0.45, $"the split did not move: {vm.Reader.Layout.SplitShare}");
            vm.Reader.ResetBar("left");
            Check(vm.Reader.Layout.SplitShare == 0.5, "a double-click did not give half and half");
            vm.Reader.Close();
        });

        Test("reader_columns_are_kept_for_the_next_start", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var first = new ShellViewModel(source);
            first.Reader.ToggleColumnCommand.Execute("right");
            first.Reader.DragLeftBar(300, 1200);
            first.Reader.CommitLayout();
            var again = new ShellViewModel(source);
            Check(again.Reader.RightCollapsed && again.Reader.Layout.LeftWidth == 300,
                $"the next start shows {again.Reader.Layout} instead of the kept columns");

            // a kept layout that makes no sense is made safe, never thrown at the reader
            source.KeptReaderLayout = new ReaderLayout("sideways", double.NaN, -5, 3);
            var odd = new ShellViewModel(source);
            Check(odd.Reader.Layout == ReaderLayout.Default with { RightWidth = ReaderLayout.MinRight, SplitShare = 0.85 },
                $"an odd kept layout became {odd.Reader.Layout}");
        });
    }
}
