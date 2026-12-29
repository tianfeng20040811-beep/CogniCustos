using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// The calendar and the reminders from one list (design 12, 8.3): one way of writing a time, deadlines on the
/// calendar, cards that follow the data, dismissals that last, opening a reminder on its day, at most three cards,
/// the Today list and the cards as one list, midnight, nothing unconfirmed reminding. Driven through
/// <see cref="RecordingSource"/> with a fixed clock (<c>now</c> is a local the test moves) and through the sample data.
/// </summary>
internal static partial class Program
{
    private static void CalendarTests()
    {
        Test("when_text_is_24_hour_and_the_same_everywhere", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var today = new DateTime(2026, 12, 10);
                var block = new CalendarItemView("entry:1", CalendarItemView.Entry, today, TimeSpan.FromHours(15), TimeSpan.FromHours(17), "SAD lecture");
                var notice = new ReminderNotice("entry:1:2026-12-10T15:00", ReminderCard.BlockKind, "SAD lecture",
                    today.AddHours(15), today.AddHours(17), ReminderNotice.Soon, "entry:1");
                var card = WhenText.Standalone(notice, today);
                Check(WhenText.InDay(block) == "15:00–17:00" && card.EndsWith("15:00–17:00", StringComparison.Ordinal)
                      && card.StartsWith(Localizer.Get("Reminder.Today"), StringComparison.Ordinal) && WhenText.Short(block) == "15:00",
                    $"{language}: a timed entry is written differently in different places: {card}");
                Check(WhenText.Range(TimeSpan.FromHours(9), null, false) == "09:00", $"{language}: a start alone is not 09:00");
                var allDay = new ReminderNotice("entry:2:2026-12-10:allday", ReminderCard.BlockKind, "Club day", today, null,
                    ReminderNotice.AllDayToday, "entry:2", Timed: false);
                Check(WhenText.Standalone(allDay, today) == string.Format(Localizer.Get("Reminder.When.AllDay"), Localizer.Get("Reminder.Today"),
                    Localizer.Get("Calendar.AllDay")), $"{language}: an all-day entry reads wrong");
                var due = new ReminderNotice("deadline:8:x:day", ReminderCard.TaskKind, "DB homework", today.AddHours(23).AddMinutes(59), null,
                    ReminderNotice.DueToday, "deadline:8", Timed: true);
                Check(WhenText.Standalone(due, today) == string.Format(Localizer.Get("Reminder.When.Task"), Localizer.Get("Reminder.Today") + " 23:59"),
                    $"{language}: a deadline with a time reads wrong: {WhenText.Standalone(due, today)}");
                var late = new ReminderNotice("deadline:9:x:over", ReminderCard.TaskKind, "Quiz", today.AddDays(-3), null,
                    ReminderNotice.Overdue, "deadline:9", Timed: false, OverdueDays: 3);
                var lateText = WhenText.Standalone(late, today);
                var dayText = today.AddDays(-3).ToString(Localizer.Get("Tasks.DateFormat"), System.Globalization.CultureInfo.GetCultureInfo(Localizer.Current));
                Check(lateText == string.Format(Localizer.Get("Reminder.When.Overdue"), string.Format(Localizer.Get("Reminder.When.Task"), dayText), 3),
                    $"{language}: three days overdue reads wrong: {lateText}");
                var deadline = new CalendarItemView("deadline:8", CalendarItemView.Deadline, today, TimeSpan.FromMinutes(23 * 60 + 59), null, "DB homework");
                Check(WhenText.InDay(deadline) == string.Format(Localizer.Get("When.Due.Time"), "23:59")
                      && WhenText.Short(deadline) == WhenText.InDay(deadline), $"{language}: a deadline under its day reads wrong");
                foreach (var key in new[]
                         {
                             "Reminder.Block", "Reminder.Block.Started", "Reminder.Block.AllDay", "Reminder.Block.Tomorrow", "Reminder.Task",
                             "Reminder.Task.Overdue", "Reminder.When.Block", "Reminder.When.AllDay", "Reminder.When.Task", "Reminder.When.Overdue",
                             "When.Due", "When.Due.Time", "Calendar.AllDay", "Calendar.Chip.Deadline", "Calendar.Error.OneTime",
                         })
                {
                    var value = Localizer.Get(key);
                    Check(!value.Contains("am", StringComparison.Ordinal) && !value.Contains("pm", StringComparison.Ordinal)
                          && !value.Contains("上午", StringComparison.Ordinal) && !value.Contains("下午", StringComparison.Ordinal),
                        $"{language}: {key} writes am/pm: {value}");
                }
            }
        });

        Test("calendar_day_lists_deadlines_with_entries_and_done_ticks_the_task", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(2);
            var now = DateTime.Today.AddHours(9);
            source.Items.Add(new CalendarItemView("entry:1", CalendarItemView.Entry, day, TimeSpan.FromHours(15), TimeSpan.FromHours(17), "SAD lecture"));
            source.Items.Add(new CalendarItemView("deadline:7", CalendarItemView.Deadline, day, null, null, "SDLC report"));
            source.TaskList.Add(new TaskEntry("7", "SDLC report", day, false, "short"));
            var shell = new ShellViewModel(source, () => now);
            shell.Calendar.SelectDay(day);
            var rows = shell.Calendar.DayRows;
            Check(rows.Count == 2 && rows[0].IsDeadline && rows[1].IsEntry && rows[0].When == Localizer.Get("When.Due"),
                "the day list must put the deadline before the entry");
            var cell = shell.Calendar.Weeks.SelectMany(w => w.Days).First(d => d.Date.Date == day);
            Check(cell.EntryCount == 2 && cell.Chips[0].IsDeadline && cell.Chips[0].Tip == string.Format(Localizer.Get("Calendar.Chip.Deadline"), "SDLC report"),
                "the month cell's first strip must be the red deadline");
            Check(shell.Strip[2].Count == 2 && shell.Strip[2].EntryCount == 1 && !shell.Strip[2].Entries[0].IsDeadline && shell.Strip[2].Entries[1].IsDeadline,
                "the 7-day strip does not show both, the deadline without an hour last (design 62, R4)");

            rows[0].DoneCommand!.Execute(null);
            Check(source.TaskList.Single().Done && shell.Calendar.DayRows.Count == 1 && shell.Calendar.Message == Localizer.Get("Calendar.Done.Task"),
                "完成 did not tick the task off and take the row away");
        });

        Test("an_all_day_entry_can_be_edited_without_inventing_a_time", (vm, _) =>
        {
            var cal = vm.Calendar;
            var day = DateTime.Today.AddDays(2);
            cal.SelectDay(day);
            cal.FormTitle = "Club day";
            cal.FormStart = string.Empty;
            cal.FormEnd = string.Empty;
            cal.SaveCommand.Execute(null);
            var row = cal.DayRows.SingleOrDefault(r => r.Title == "Club day");
            Check(row is { IsEntry: true } && row.When == Localizer.Get("Calendar.AllDay"), "two empty times did not save an all-day entry");
            row!.Entry!.EditCommand.Execute(null);
            Check(cal.FormStart.Length == 0 && cal.FormEnd.Length == 0, "editing an all-day entry made up a time");
            cal.FormTitle = "Club day (hall)";
            cal.SaveCommand.Execute(null);
            Check(cal.DayRows.Any(r => r.Title == "Club day (hall)" && r.When == Localizer.Get("Calendar.AllDay")), "the all-day entry could not be edited");
            cal.FormTitle = "Half";
            cal.FormStart = "09:00";
            cal.FormEnd = string.Empty;
            cal.SaveCommand.Execute(null);
            Check(cal.Message == Localizer.Get("Calendar.Error.OneTime") && cal.DayRows.All(r => r.Title != "Half"), "one empty time was saved");
        });

        Test("reminder_cards_follow_edits_deletes_and_dismissals_last", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(14).AddMinutes(50);
            var shell = new ShellViewModel(source, () => now);
            var first = new ReminderNotice("entry:1:t15", ReminderCard.BlockKind, "Lecture", DateTime.Today.AddHours(15), DateTime.Today.AddHours(16),
                ReminderNotice.Soon, "entry:1", Priority: 10);
            source.Due.Add(first);
            shell.CheckReminders(now);
            var card = shell.DueReminders.Single();
            source.Due[0] = first with { Title = "Lecture (renamed)" };
            shell.CheckReminders(now);
            Check(shell.DueReminders.Single() == card && card.Title == "Lecture (renamed)", "a renamed item did not keep its card");
            source.Due[0] = first with { Key = "entry:1:t15h10", At = DateTime.Today.AddHours(15).AddMinutes(10), Title = "Lecture" };
            shell.CheckReminders(now);
            Check(shell.DueReminders.Count == 1 && shell.DueReminders[0].When.Contains("15:10"), "a moved item did not show its new time");
            source.Due.Clear();
            shell.CheckReminders(now);
            Check(shell.DueReminders.Count == 0 && shell.Today.Items.Count == 0, "a deleted item kept its card");

            // a dismissal stays after a restart, and the row stays in the list
            source.Due.Add(first);
            shell.CheckReminders(now);
            shell.DueReminders[0].DismissCommand.Execute(null);
            shell.CheckReminders(now.AddSeconds(30));
            var again = new ShellViewModel(source, () => now);
            Check(shell.DueReminders.Count == 0 && again.DueReminders.Count == 0 && source.Dismissed.Contains(first.Key)
                  && again.Today.Items.Any(i => i.Notice?.Key == first.Key), "a dismissed reminder came back after a restart, or left the list");
        });

        Test("opening_a_reminder_shows_its_day_and_marks_its_row", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(9);
            var day = new DateTime(2027, 1, 15);
            source.Items.Add(new CalendarItemView("entry:5", CalendarItemView.Entry, day, TimeSpan.FromHours(10), TimeSpan.FromHours(11), "Talk"));
            source.Items.Add(new CalendarItemView("entry:6", CalendarItemView.Entry, day, TimeSpan.FromHours(14), TimeSpan.FromHours(15), "Exam",
                PairedRef: "deadline:13"));
            var shell = new ShellViewModel(source, () => now);
            source.Due.Add(new ReminderNotice("entry:5:x", ReminderCard.BlockKind, "Talk", day.AddHours(10), day.AddHours(11), ReminderNotice.Soon, "entry:5"));
            shell.CheckReminders(now);
            shell.DueReminders[0].OpenCommand.Execute(null);
            var marked = shell.Calendar.DayRows.Where(r => r.IsHighlighted).ToList();
            Check(shell.IsCalendarPage && shell.Calendar.SelectedDate == day && shell.Calendar.Weeks.SelectMany(w => w.Days).Any(d => d.Date == day && d.InMonth)
                  && marked.Count == 1 && marked[0].Ref == "entry:5", "the reminder did not open its day with its row marked");

            // an overdue task paired with an entry marks that entry; something gone says so
            shell.Calendar.Reveal(day, "deadline:13");
            Check(shell.Calendar.DayRows.Single(r => r.IsHighlighted).Ref == "entry:6", "the pair's entry was not marked");
            shell.Calendar.Reveal(day, "entry:99");
            Check(shell.Calendar.Message == Localizer.Get("Calendar.Gone") && shell.Calendar.DayRows.All(r => !r.IsHighlighted),
                "an item that is gone did not say so");
        });

        Test("at_most_three_cards_and_the_list_is_the_same_list", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(12);
            var shell = new ShellViewModel(source, () => now);
            Check(shell.RemindersText == Localizer.Get("Today.Reminders.None"), "no rows must say there are no reminders");
            source.Due.Add(new ReminderNotice("deadline:1:x:day", ReminderCard.TaskKind, "Only", DateTime.Today, null, ReminderNotice.DueToday, "deadline:1",
                Timed: false, Priority: 20));
            shell.CheckReminders(now);
            Check(shell.RemindersText == Localizer.Get("Today.Reminders.One"), "one row must use the singular");
            source.Due.Clear();
            for (var i = 0; i < 5; i++)
                source.Due.Add(new ReminderNotice($"deadline:{i}:x:day", ReminderCard.TaskKind, $"task {i}", DateTime.Today, null,
                    ReminderNotice.DueToday, $"deadline:{i}", Timed: false, Priority: 20 + i));
            source.Due.Add(new ReminderNotice("entry:9", ReminderCard.BlockKind, "Later today", DateTime.Today.AddHours(18), null,
                ReminderNotice.Later, "entry:9", Reminding: false));
            shell.CheckReminders(now);
            Check(shell.DueReminders.Select(c => c.Title).SequenceEqual(["task 0", "task 1", "task 2"]) && shell.ReminderOverflow == 2
                  && shell.ReminderOverflowText == string.Format(Localizer.Get("Reminder.More"), 3), "three cards and \"3 more\" must make the six rows of the list");
            foreach (var card in shell.DueReminders)
                Check(shell.Today.Items.Any(i => i.Notice?.Key == card.Key && i.Text == card.Title && i.When == card.When),
                    $"the card {card.Title} is not word for word a row of the list");
            Check(shell.Today.Items.Count == 6 && shell.RemindersText.Contains("6", StringComparison.Ordinal), "the button does not count the list's rows");
            shell.DueReminders[0].DismissCommand.Execute(null);
            Check(shell.DueReminders.Count == 3 && shell.DueReminders[2].Title == "task 3" && shell.ReminderOverflow == 1
                  && shell.ReminderOverflowText == string.Format(Localizer.Get("Reminder.More"), 3), "the next reminder did not move up, or the cards and what is behind them are not the six rows");
            shell.OpenReminderListCommand.Execute(null);
            Check(shell.IsTodayPage && shell.Today.IsListOpen, "\"more\" did not open the Today list");
            shell.Today.Items.First(i => i.Text == "Later today").OpenCommand!.Execute(null);
            Check(shell.IsCalendarPage && !shell.Today.IsListOpen && source.Dismissed.Count == 1, "a list row must open its day without counting as seen");
        });

        Test("midnight_moves_everything_to_the_new_day", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(1);
            var now = day.AddSeconds(-30);
            var shell = new ShellViewModel(source, () => now);
            source.Due.Add(new ReminderNotice("deadline:7:d:before", ReminderCard.TaskKind, "Report", day, null, ReminderNotice.DueTomorrow, "deadline:7",
                Timed: false, Priority: 60));
            shell.CheckReminders(now);
            Check(shell.DueReminders.Single().When == string.Format(Localizer.Get("Reminder.When.Task"), Localizer.Get("Reminder.Tomorrow")), "before midnight");
            var titleBefore = shell.TodayTitle;
            now = day.AddSeconds(10);
            source.Due[0] = source.Due[0] with { Key = "deadline:7:d:day", Phase = ReminderNotice.DueToday, Priority = 20 };
            shell.CheckReminders(now);
            var card = shell.DueReminders.Single();
            Check(card.Key.EndsWith(":day", StringComparison.Ordinal)
                  && card.When == string.Format(Localizer.Get("Reminder.When.Task"), Localizer.Get("Reminder.Today")), $"after midnight the card reads {card.When}");
            Check(shell.TodayTitle != titleBefore && shell.Strip[0].Date == day && shell.Strip[0].IsToday
                  && shell.Calendar.Weeks.SelectMany(w => w.Days).Single(d => d.IsToday).Date == day, "the day did not move at midnight");
        });

        Test("nothing_unconfirmed_reminds", (vm, _) =>
        {
            // the sample's waiting cards are on today + 3 and + 6: neither on the calendar nor in the list until confirmed
            var waiting = vm.Cards[1].Items.First(i => i.Ref == "demo-1");
            vm.Calendar.ShowDay(DateTime.Today.AddDays(3), string.Empty);
            Check(vm.Calendar.DayRows.All(r => r.Title != waiting.Title) && vm.Today.Items.All(i => i.Text != waiting.Title)
                  && vm.DueReminders.All(c => c.Title != waiting.Title), "a card still waiting shows on the calendar or reminds");
        });
    }
}
