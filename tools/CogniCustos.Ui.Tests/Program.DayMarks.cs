using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 58: two things at the same time are amber and bold on the calendar and say with what on hover; a full day says so beside
/// its date. It only says so: every button stays as it was.
/// </summary>
internal static partial class Program
{
    private static CalendarDay CellOf(ShellViewModel shell, DateTime day) =>
        shell.Calendar.Weeks.SelectMany(w => w.Days).First(d => d.Date.Date == day.Date);

    private static CalendarItemView Timed(int id, DateTime day, double from, double to, string title, params ClashInfo[] over) =>
        new("entry:" + id, CalendarItemView.Entry, day, TimeSpan.FromHours(from), TimeSpan.FromHours(to), title) { Clashes = over };

    private static void DayMarkTests()
    {
        Test("marks_a_day_is_full_from_six_rows_or_eight_hours_and_shared_minutes_count_once", (_, _) =>
        {
            var day = DateTime.Today;
            var deadline = new CalendarItemView("deadline:1", CalendarItemView.Deadline, day, TimeSpan.FromHours(23), null, "Report");
            var allDay = new CalendarItemView("entry:90", CalendarItemView.Entry, day, null, null, "Holiday", AllDay: true);
            var noEnd = new CalendarItemView("entry:91", CalendarItemView.Entry, day, TimeSpan.FromHours(20), null, "Call");
            var load = DayLoad.Of([Timed(1, day, 9, 12, "A"), Timed(2, day, 11, 13, "B"), deadline, allDay, noEnd]);
            Check(load is { Things: 5, Minutes: 240, Full: false } && load.Sentence() is null, $"five rows, four hours: {load}");
            load = DayLoad.Of([Timed(1, day, 9, 12, "A"), Timed(2, day, 11, 13, "B"), deadline, allDay, noEnd, Timed(3, day, 14, 15, "C")]);
            Check(load is { Things: 6, Minutes: 300, Full: true, LongHours: false }, $"six rows: {load}");
            Check(DayLoad.Of([Timed(1, day, 8, 12, "A"), Timed(2, day, 13, 16.9, "B")]) is { Full: false }, "under eight hours was full");
            Check(DayLoad.Of([Timed(1, day, 8, 12, "A")], TimeSpan.FromHours(13), TimeSpan.FromHours(17)) is { Things: 2, Minutes: 480, Full: true },
                "eight hours with the form's entry were not full");
            // R5 (12-17 line B): what waits for confirmation is not counted in the day itself, only on its card; a sixth row that is
            // confirmed makes the day full, a sixth that waits does not
            List<CalendarItemView> five = [Timed(1, day, 9, 12, "A"), Timed(2, day, 11, 13, "B"), deadline, allDay, noEnd];
            var waits = new CalendarItemView("waiting:p1", CalendarItemView.Entry, day, TimeSpan.FromHours(16), TimeSpan.FromHours(17), "Study group",
                Waiting: true, ProposalId: "p1");
            Check(new DayMarks(day, [.. five, waits], day) is { Word.Length: 0, Tip: null }, "a waiting entry made the day full");
            Check(new DayMarks(day, [.. five, Timed(3, day, 16, 17, "C")], day).Word == Localizer.Get("Day.Mark.Full"), "a sixth confirmed row did not make the day full");
            try
            {
                Localizer.SetLanguage(Localizer.Chinese);
                Check(new DayLoad(7, 510).Sentence() == "排得较满：7 件，共 8 小时 30 分。" && new DayLoad(6, 60).Sentence() == "排得较满：6 件。"
                      && new DayLoad(3, 540).Sentence("Day.Full.With") == "加上这件，这一天排得较满：共 9 小时。", "the Chinese sentences");
                Localizer.SetLanguage(Localizer.English);
                Check(new DayLoad(7, 510).Sentence() == "A full day: 7 items, 8 h 30 min.", $"the English sentence: {new DayLoad(7, 510).Sentence()}");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("marks_two_entries_at_one_time_are_amber_and_bold_in_the_month_the_day_and_the_week_and_go_when_one_is_moved", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    var (shell, window, source) = ClashShell(language);
                    try
                    {
                        var day = DateTime.Today.AddDays(2);
                        Check(source.AddCalendarEntry(day, "10:00", "12:00", "ABC123 Lecture") is null
                              && source.AddCalendarEntry(day, "11:00", "12:30", "Group meeting") is null
                              && source.AddCalendarEntry(day, "14:00", "15:00", "XYZ200 Lab") is null, "the sample entries were not saved");
                        shell.Navigate(NavPage.Calendar);
                        shell.RefreshTimeViews();
                        shell.Calendar.SelectDay(day);
                        Pump();

                        List<Border> Marked(string kind) => [.. window.GetVisualDescendants().OfType<Border>()
                            .Where(b => b.Classes.Contains(kind) && b.Classes.Contains("clash") && b.IsEffectivelyVisible)];
                        var chips = Marked("dayChip");
                        Check(chips.Count == 2 && chips.All(c => c.GetVisualDescendants().OfType<TextBlock>().All(t => t.FontWeight == FontWeight.Bold)),
                            $"{language}: {chips.Count} marked chips");
                        Check(Equals((chips[0].Background as ISolidColorBrush)?.Color, Color.Parse("#FFE4BF")), "the chip is not amber");
                        var tip = ToolTip.GetTip(chips[0]) as string ?? string.Empty;
                        Check(tip.Contains("10:00–12:00", StringComparison.Ordinal) && tip.Contains("ABC123 Lecture", StringComparison.Ordinal)
                              && tip.Contains(ClashText.Lines([new ClashInfo("Group meeting", "11:00–12:30", false)])[0], StringComparison.Ordinal), "the chip's hover: " + tip);

                        Check(Marked("entryRow").Count == 2 && Shown<Border>(window, "DayRowClash").Count == 2, "the day's rows are not marked");
                        Check(shell.Calendar.DayNote == string.Format(Localizer.Get("Day.Clash"), 2) && Shown<TextBlock>(window, "DayNote").Count == 1,
                            "the line under the date: " + shell.Calendar.DayNote);
                        Check(CellOf(shell, day) is { HasClash: true, Mark: "" }, "the corner says what the chips already show");

                        shell.Navigate(NavPage.Today);
                        Pump();
                        var strip = Marked("stripChip");
                        Check(strip.Count == 2 && strip.All(c => (ToolTip.GetTip(c) as string)?.Contains(Environment.NewLine, StringComparison.Ordinal) == true),
                            $"{language}: {strip.Count} marked on the 7 days");

                        // moved apart: nothing is marked any more
                        var moved = source.CalendarEntries(day, day).Single(e => e.Title == "Group meeting");
                        Check(source.UpdateCalendarEntry(moved.Id, day, "12:00", "13:00", moved.Title) is null, "the entry was not moved");
                        shell.Navigate(NavPage.Calendar);
                        shell.RefreshTimeViews();
                        shell.Calendar.SelectDay(day);
                        Pump();
                        Check(Marked("dayChip").Count == 0 && Marked("entryRow").Count == 0 && !shell.Calendar.HasDayNote, "moved apart, still marked");
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("marks_an_overlap_no_chip_shows_is_one_word_in_the_corner_before_that_the_day_is_full", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(1);
            var late = new ClashInfo("D", "15:30–16:30", false);
            source.Items.AddRange([Timed(1, day, 8, 9, "A"), Timed(2, day, 9, 14, "B"), Timed(3, day, 15, 16, "C", late),
                Timed(4, day, 15.5, 16.5, "D", new ClashInfo("C", "15:00–16:00", false)), Timed(5, day, 17, 18.5, "E"), Timed(6, day, 20, 21, "F")]);
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            var cell = CellOf(shell, day);
            Check(cell.Mark == Localizer.Get("Day.Mark.Clash") && cell.MarkIsClash && cell.Chips.All(c => !c.IsClash), $"the corner says '{cell.Mark}'");
            var tip = cell.Tip ?? string.Empty;
            var lines = tip.Split(Environment.NewLine);
            Check(lines.Length == 4 && lines[0] == string.Format(Localizer.Get("Day.Clash"), 2) && lines[1].Contains("15:00–16:00", StringComparison.Ordinal)
                  && lines[3] == new DayLoad(6, 600).Sentence(), "the day's hover: " + tip.Replace(Environment.NewLine, " / "));

            // the same day without the overlap: the word is that it is full
            source.Items.RemoveAll(i => i.Title == "D");
            source.Items.Add(Timed(4, day, 18.5, 19.5, "D"));
            source.Items.RemoveAll(i => i.Title == "C");
            source.Items.Add(Timed(3, day, 15, 16, "C"));
            shell.Calendar.Reload();
            cell = CellOf(shell, day);
            Check(cell.Mark == Localizer.Get("Day.Mark.Full") && !cell.MarkIsClash && cell.Tip == new DayLoad(6, 630).Sentence(), $"a full day says '{cell.Mark}', '{cell.Tip}'");
            var free = CellOf(shell, day.AddDays(1));
            Check(free is { HasMark: false, HasNarrowMark: false, Tip: null }, "a free day says something");
        });

        Test("marks_a_day_that_is_over_says_nothing", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(-1);
            source.Items.AddRange([Timed(1, day, 8, 13, "A", new ClashInfo("B", "12:00–17:00", false)), Timed(2, day, 12, 17, "B", new ClashInfo("A", "08:00–13:00", false))]);
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            shell.Calendar.SelectDay(day);
            var cell = CellOf(shell, day);
            Check(cell is { HasClash: false, HasMark: false, HasNarrowMark: false, Tip: null } && cell.Chips.Count == 2 && cell.Chips.All(c => !c.IsClash)
                  && !shell.Calendar.HasDayNote && shell.Calendar.DayRows.All(r => !r.HasClash), "a day that is over is marked");
        });

        Test("marks_a_waiting_entry_keeps_its_clear_background_and_is_named_as_waiting", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(1);
            source.Items.AddRange([Timed(1, day, 14, 16, "ABC123 Lecture", new ClashInfo("Group meeting", "15:00–17:00", true)),
                new CalendarItemView("waiting:p1", CalendarItemView.Entry, day, TimeSpan.FromHours(15), TimeSpan.FromHours(17), "Group meeting", Waiting: true, ProposalId: "p1")
                    { Clashes = [new ClashInfo("ABC123 Lecture", "14:00–16:00", false)] }]);
            var shell = new ShellViewModel(source, () => DateTime.Today.AddHours(9));
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            shell.Navigate(NavPage.Calendar);
            shell.Calendar.SelectDay(day);
            Pump();
            try
            {
                var chip = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("dayChip") && b.Classes.Contains("waiting") && b.IsEffectivelyVisible);
                Check(chip.Classes.Contains("clash") && chip.Background is ISolidColorBrush { Color.A: 0 } && chip.BorderThickness == new Thickness(1),
                    $"the waiting chip is drawn as a written one: {chip.Background}, {chip.BorderThickness}");
                Check(Shown<Border>(window, "DayRowClash").Count(b => b.DataContext is CalendarDayRow { IsWaiting: true }) == 1, "the waiting row has no mark");
                Check(shell.Calendar.DayNote == string.Format(Localizer.Get("Day.Clash"), 2), "the line under the date: " + shell.Calendar.DayNote);
                Check(CellOf(shell, day).Tip?.Contains(string.Format(Localizer.Get("Calendar.Chip.Waiting"), "Group meeting"), StringComparison.Ordinal) == true,
                    "the day's hover does not say the second one still waits");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("marks_hovering_an_entry_shows_its_own_note_and_the_rest_of_the_day_shows_the_days", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.Chinese);
            try
            {
                var day = DateTime.Today.AddDays(2);
                source.AddCalendarEntry(day, "10:00", "12:00", "ABC123 Lecture");
                source.AddCalendarEntry(day, "11:00", "12:30", "Group meeting");
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.Reload();
                Pump();
                var chip = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("dayChip") && b.Classes.Contains("clash") && b.IsEffectivelyVisible);
                var cell = chip.GetVisualAncestors().OfType<Button>().First(b => b.Classes.Contains("dayCell"));
                ToolTip.SetShowDelay(chip, 0);
                ToolTip.SetShowDelay(cell, 0);
                window.MouseMove(chip.TranslatePoint(new Point(20, 6), window) ?? default);
                Pump();
                Check(ToolTip.GetIsOpen(chip) && !ToolTip.GetIsOpen(cell), "resting on the entry did not show the entry's note alone");
                window.MouseMove(cell.TranslatePoint(new Point(12, 14), window) ?? default);
                Pump();
                Check(ToolTip.GetIsOpen(cell) && !ToolTip.GetIsOpen(chip), "resting on the day's number did not show the day's note");

                // the day's list (12-17 line B): an entry row that overlaps says, when hovered, its time and whole name, then with what;
                // one that overlaps nothing says its name alone
                source.AddCalendarEntry(day, "15:00", "16:00", "Club");
                shell.Calendar.SelectDay(day);
                Pump();
                var meeting = shell.Calendar.DayEntries.First(e => e.Title == "Group meeting");
                var said = meeting.Tip.Split(Environment.NewLine);
                Check(said.Length == 2 && said[0].StartsWith("11:00", StringComparison.Ordinal) && said[0].EndsWith("Group meeting", StringComparison.Ordinal)
                      && said[1] == ClashText.Lines([new ClashInfo("ABC123 Lecture", "10:00–12:00", false)])[0], $"the meeting's row says '{meeting.Tip}'");
                Check(shell.Calendar.DayEntries.First(e => e.Title == "Club").Tip == "Club", "a row that overlaps nothing says more than its name");
                var row = window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("entryRow") && ReferenceEquals(b.DataContext, meeting));
                Check(Equals(ToolTip.GetTip(row), meeting.Tip), "the meeting's row does not show its note when hovered");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("marks_a_narrow_month_says_it_under_the_number_and_nothing_is_cut", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.Chinese);
            try
            {
                var day = DateTime.Today.AddDays(2);
                source.AddCalendarEntry(day, "10:00", "12:00", "ABC123 Lecture");
                source.AddCalendarEntry(day, "11:00", "12:30", "Group meeting");
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.Reload();
                shell.ToggleAssistantCommand.Execute(null);
                Pump();
                var counts = Shown<TextBlock>(window, "DayCount");
                Check(counts.Count > 0 && counts.Any(c => c.Classes.Contains("clash") && c.FontWeight == FontWeight.Bold), "the count of the day is not marked");
                Check(Shown<TextBlock>(window, "DayNarrowMark") is [{ Text: "重叠" }], "the word is not under the count");
                foreach (var text in counts.Concat(Shown<TextBlock>(window, "DayNarrowMark")))
                {
                    var cell = text.GetVisualAncestors().OfType<Button>().First(b => b.Classes.Contains("dayCell"));
                    var right = text.TranslatePoint(new Point(text.Bounds.Width, 0), cell)!.Value.X;
                    Check(right <= cell.Bounds.Width, $"'{text.Text}' is cut: {right:0} of {cell.Bounds.Width:0}");
                }
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("marks_the_form_and_the_cards_say_the_overlap_first_and_the_full_day_last", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.Chinese);
            try
            {
                var day = DateTime.Today.AddDays(2);
                source.AddCalendarEntry(day, "08:00", "12:00", "ABC123 Lab");
                source.AddCalendarEntry(day, "13:00", "16:30", "XYZ200 Project");
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.Reload();
                shell.Calendar.SelectDay(day);
                var cal = shell.Calendar;
                cal.FormTitle = "Club";
                cal.FormStart = "18:00";
                cal.FormEnd = "18:15";
                Pump();
                Check(!cal.HasFormClash, "seven hours and three quarters are called full: " + string.Join(" | ", cal.FormClashLines));
                cal.FormEnd = "19:00";
                Pump();
                Check(cal.FormClashLines.SequenceEqual(["加上这件，这一天排得较满：共 8 小时 30 分。"]), "the full day: " + string.Join(" | ", cal.FormClashLines));
                cal.FormStart = "16:00";
                Pump();
                Check(cal.FormClashLines.Count == 2 && cal.FormClashLines[0].Contains("XYZ200 Project", StringComparison.Ordinal)
                      && cal.FormClashLines[1].StartsWith("加上这件", StringComparison.Ordinal), "overlap, then full: " + string.Join(" | ", cal.FormClashLines));
                cal.SaveCommand.Execute(null);
                Pump();
                Check(cal.ShowDoneMessage && cal.DayEntries.Count == 3, "the hints held the saving back");

                var row = new CardItem("Club") { Clashes = [new ClashInfo("XYZ200 Project", "13:00–16:30", false)], Day = new DayLoad(6, 600) };
                Check(row.TimeHints.Count == 2 && row.TimeHints[1] == "加上待确认里的，这一天排得较满：6 件，共 10 小时。"
                      && ChatCardText.Lines(row, day, DateTime.Today).SequenceEqual(row.TimeHints), "the card: " + string.Join(" | ", row.TimeHints));
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("marks_the_study_plans_week_marks_calendar_entries_at_one_time_too", (_, _) =>
        {
            var (shell, window, source) = ClashShell(Localizer.Chinese);
            try
            {
                var day = DateTime.Today.AddDays(2);
                source.AddCalendarEntry(day, "10:00", "12:00", "ABC123 Lecture");
                source.AddCalendarEntry(day, "11:00", "12:30", "Group meeting");
                shell.PlanStudyCommand.Execute(null);
                Pump();
                var boxes = shell.StudyPlan.Days.SelectMany(d => d.Busy).Where(b => b.IsClash).ToList();
                Check(boxes.Count == 2 && boxes.All(b => b.Bar == "ClashEdge" && b.Tip.Contains("时间重叠", StringComparison.Ordinal)),
                    $"{boxes.Count} marked in the plan's week");
                Check(window.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Classes.Contains("busyText") && t.Classes.Contains("clash")
                                                                                  && t.FontWeight == FontWeight.Bold) == 2, "they are not bold");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });
    }
}
