using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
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

        // review U7 (12-06): Enter while the rows still belong to the previous words opens a result of the new words
        Test("search_enter_before_the_search_finishes_opens_a_result_of_the_new_words", (vm, _) =>
        {
            var s = vm.Search;
            s.Focused = true;
            s.Query = "SDLC";
            Await(s.RunAsync());
            Pump();
            var old = s.VisibleRows.Select(r => r.Result).ToList();
            CogniCustos.Ui.ViewModels.SearchResult? opened = null;
            void Opened(CogniCustos.Ui.ViewModels.SearchResult r) => opened = r;
            s.OpenRequested += Opened;
            // "测验" matches only the waiting change p1; the rows on screen are still SDLC's, task t1 first
            s.Query = "测验";
            s.Enter();
            for (var i = 0; i < 50 && opened is null; i++) { Pump(); System.Threading.Thread.Sleep(20); }
            s.OpenRequested -= Opened;
            Check(old.Count > 1 && opened is not null, "Enter opened nothing");
            Check(opened!.Ref == "p1" && !old.Take(1).Contains(opened), $"Enter opened '{opened.Title}' instead of the result of the new words");
            s.Query = string.Empty;
            s.Focused = false;
        });

        // review U8 (12-06): × and 查看全部 disappear once clicked; the typing goes back to the box
        Test("search_clear_and_show_all_hand_the_focus_back_to_the_box", (vm, _) =>
        {
            var s = vm.Search;
            var asked = 0;
            void Focus() => asked++;
            s.FocusRequested += Focus;
            s.Focused = true;
            s.Query = "SDLC";
            Await(s.RunAsync());
            Pump();
            var more = s.Groups.FirstOrDefault(g => g.HasShowAll);
            if (more is not null)
            {
                more.ShowAllCommand!.Execute(null);
                Check(asked == 1, "查看全部 did not give the focus back");
            }

            s.ClearCommand.Execute(null);
            Check(asked == (more is null ? 1 : 2) && s.Query.Length == 0, $"× did not give the focus back ({asked})");
            s.FocusRequested -= Focus;
            s.Focused = false;
        });

        // review U10 (12-06): a day that cannot be read leaves the shown day selected, so an edit lands on it
        Test("calendar_failed_read_keeps_the_shown_day_so_edits_land_there", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var cal = shell.Calendar;
            var shown = cal.SelectedDate;
            var other = shown.AddDays(3);
            source.FailCalendarReads = true;
            cal.SelectDay(other);
            source.FailCalendarReads = false;
            Check(cal.SelectedDate == shown, $"the selection moved to {other:MM-dd} although its rows never came");
            Check(cal.Weeks.SelectMany(w => w.Days).Where(d => d.IsSelected).All(d => d.Date.Date == shown), "the grid marks a day the panel does not show");
            if (cal.DayEntries.FirstOrDefault() is { } row)
            {
                row.EditCommand.Execute(null);
                cal.FormTitle = row.Entry.Title + " (moved?)";
                cal.SaveCommand.Execute(null);
                var after = source.CalendarEntries(shown.AddDays(-40), shown.AddDays(40)).First(e => e.Id == row.Entry.Id);
                Check(after.Date.Date == shown, $"the edit moved the entry to {after.Date:MM-dd}");
            }
        });

        // review U11 (12-06): the saved picture has the screen's branch colours, not invisible white boxes
        Test("map_image_has_the_theme_colours_out_of_a_window", (_, _) =>
        {
            var canvas = new CogniCustos.Ui.Views.MindMapCanvas();
            var fill = canvas.FillFor(3, 0);
            Check(fill is Avalonia.Media.ISolidColorBrush b && b.Color != Avalonia.Media.Colors.WhiteSmoke && b.Color != Avalonia.Media.Colors.White,
                $"a third-level box out of a window is filled with {(fill as Avalonia.Media.ISolidColorBrush)?.Color.ToString() ?? "nothing"}");
        });

        // review T4 (12-07): a recheck does not call old mail new, and says it looks at the newest 20 per folder
        Test("mail_recheck_status_does_not_call_old_mail_new", (_, _) =>
        {
            var at = DateTime.Today.AddHours(10);
            var read = new MailReadResult("m1", at, false, 0, 5, 1, 0, 0, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None) { Rechecked = 3 };
            var line = MailText.LastRead(read, at.AddMinutes(1));
            Check(line == string.Format(Localizer.Get("Mail.Status.Recheck"), MailText.When(at, at.AddMinutes(1)), 0, 3, 1), $"the recheck line is '{line}'");
            Check(line.Contains("20"), $"the recheck line does not say it looks at the newest 20: '{line}'");
            var plain = MailText.LastRead(read with { Rechecked = 0, NewMails = 2 }, at.AddMinutes(1));
            Check(plain == string.Format(Localizer.Get("Mail.Status.News"), MailText.When(at, at.AddMinutes(1)), 2, 1), $"an ordinary read changed: '{plain}'");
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
