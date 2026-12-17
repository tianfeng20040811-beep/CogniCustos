using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// C19 step 6, design 31 R13 (section 7, "P2"): in the calendar's day list, the entries that overlap each other on that day, waiting
/// ones too, carry a small amber 时间重叠 after their time (DayRowClash), with the card's sentences when it is hovered; a deadline
/// row never does. The month, the week strip and the day's line are design 58's: Program.DayMarks.cs.
/// </summary>
internal static partial class Program
{
    /// <summary>The marks the window shows: whose row, the mark's words, what hovering it says.</summary>
    private static List<(string Row, string Mark, string Tip)> DayMarks(Visual root) =>
        Shown<Border>(root, "DayRowClash")
            .Select(b => (b.DataContext switch { CalendarEntryRow r => r.Title, CalendarDayRow d => d.Title, _ => "?" },
                (b.Child as TextBlock)?.Text ?? string.Empty, ToolTip.GetTip(b) as string ?? string.Empty))
            .ToList();

    private static string Said(IReadOnlyList<ClashInfo> clashes) => string.Join("\n", ClashText.Lines(clashes));

    private static void DayClashTests()
    {
        Test("clash_day_list_marks_the_entries_that_overlap_each_other_never_a_deadline_and_says_with_what_when_hovered", (_, _) =>
        {
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    var (shell, window, source) = ClashShell(language);
                    try
                    {
                        var day = DateTime.Today.AddDays(5);
                        shell.Navigate(NavPage.Calendar);
                        var cal = shell.Calendar;
                        cal.SelectDay(day);
                        Pump();
                        Check(DayMarks(window).Count == 0, $"{language}: the sample's day has a mark before anything overlaps");

                        // a lab over the sample's 13:00–14:00 class, and a deadline at 13:45 inside both
                        Check(source.AddCalendarEntry(day, "13:30", "14:30", "XYZ110 Lab") is null, "the lab was not added");
                        Check(source.AddTask("ABC123 Quiz", day.AddHours(13).AddMinutes(45)) is null, "the quiz was not added");
                        cal.Reload();
                        Pump();
                        var noon = cal.DayEntries.Single(r => r.Entry.Start == "13:00").Title;
                        var marks = DayMarks(window);
                        string Seen() => $"{language}: " + string.Join(" / ", marks.Select(m => $"{m.Row} [{m.Mark}] {m.Tip}"));
                        var mark = Localizer.Get("Clash.Mark");
                        Check(cal.DayRows.Any(r => r.IsDeadline && r.Title == "ABC123 Quiz") && cal.DayEntries.Count == 4,
                            $"{language}: the day list has {cal.DayEntries.Count} entries and no quiz");
                        Check(marks.Count == 2, "two marks, one on each of the two that overlap: " + Seen());
                        Check(marks.Any(m => m.Row == noon && m.Mark == mark && m.Tip == Said([new ClashInfo("XYZ110 Lab", "13:30–14:30", false)])),
                            "the class's mark: " + Seen());
                        Check(marks.Any(m => m.Row == "XYZ110 Lab" && m.Mark == mark && m.Tip == Said([new ClashInfo(noon, "13:00–14:00", false)])),
                            "the lab's mark: " + Seen());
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

        Test("clash_day_list_marks_a_waiting_row_and_an_entry_as_the_source_says_never_a_deadline_row_and_follows_the_language", (_, _) =>
        {
            var day = DateTime.Today.AddDays(3);
            var lecture = new ClashInfo("ABC123 Lecture", "14:00–15:30", false);
            var group = new ClashInfo("Group study", "15:00–16:00", true);
            var source = new RecordingSource();
            source.Entries.Add(new CalendarEntry("41", day, "14:00", "15:30", "ABC123 Lecture"));
            source.Entries.Add(new CalendarEntry("42", day, "18:00", "19:00", "Club"));
            source.Items.Add(new CalendarItemView("entry:41", CalendarItemView.Entry, day, TimeSpan.FromHours(14), TimeSpan.FromHours(15.5), "ABC123 Lecture")
                { Clashes = [group] });
            source.Items.Add(new CalendarItemView("waiting:p9", CalendarItemView.Entry, day, TimeSpan.FromHours(15), TimeSpan.FromHours(16), "Group study",
                Waiting: true, ProposalId: "p9") { Clashes = [lecture] });
            // a deadline and a waiting task the source says overlap something: their rows still carry no mark
            source.Items.Add(new CalendarItemView("deadline:7", CalendarItemView.Deadline, day, TimeSpan.FromHours(15), null, "XYZ110 Essay")
                { Clashes = [lecture] });
            source.Items.Add(new CalendarItemView("waiting:p10", CalendarItemView.Deadline, day, TimeSpan.FromHours(15), null, "Hand in the report",
                Waiting: true, ProposalId: "p10") { Clashes = [lecture] });
            Localizer.SetLanguage(Localizer.Chinese);
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.SelectDay(day);
                Pump();
                var marks = DayMarks(window);
                string Seen() => string.Join(" / ", marks.Select(m => $"{m.Row} [{m.Mark}] {m.Tip}"));
                var rows = shell.Calendar.DayRows;
                Check(rows.Any(r => r.IsDeadline && r.Title == "XYZ110 Essay") && rows.Any(r => r.IsWaiting && r.Title == "Hand in the report")
                      && rows.Any(r => r.IsWaiting && r.Title == "Group study") && rows.Any(r => r.Title == "Club"), $"{rows.Count} rows");
                Check(marks.Count == 2 && marks.All(m => m.Mark == "时间重叠")
                      && marks.Any(m => m.Row == "ABC123 Lecture" && m.Tip == Said([group])) && marks.Any(m => m.Row == "Group study" && m.Tip == Said([lecture])),
                    "zh: " + Seen());

                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
                marks = DayMarks(window);
                Check(marks.Count == 2 && marks.All(m => m.Mark == "Overlaps")
                      && marks.Any(m => m.Row == "Group study" && m.Tip == Said([lecture]) && m.Tip.StartsWith("Overlaps with", StringComparison.Ordinal)),
                    "en: " + Seen());
            }
            finally
            {
                window.Close();
                Pump();
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });

        Test("clash_day_mark_state_of_the_cut_off_check_has_both_marks_in_both_languages", (_, _) =>
        {
            // the cut-off check (Program.CutOff.cs) looks at calendar-day-clash: it proves something only if the marks are there
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    var vm = new ShellViewModel();
                    vm.ApplyLanguage(language);
                    var window = new ShellWindow(vm) { Width = 1280, Height = 720 };
                    window.Show();
                    Pump();
                    try
                    {
                        ShellScenarios.Apply(vm, "calendar-day-clash");
                        Pump();
                        var marks = DayMarks(window);
                        Check(marks.Count == 2 && marks.All(m => m.Mark == Localizer.Get("Clash.Mark")) && marks.Any(m => m.Row == "XYZ110 Lab"),
                            $"{language}: '{string.Join(" / ", marks.Select(m => $"{m.Row} [{m.Mark}]"))}'");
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
    }
}
