using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 12, F13 and O7: waiting items on the calendar, labelled and not counted; their reminder opens To confirm.</summary>
internal static partial class Program
{
    private static void WaitingTests()
    {
        Test("waiting_items_show_labelled_on_the_calendar_and_remind_to_confirm", (_, _) =>
        {
            var source = new RecordingSource();
            var day = DateTime.Today.AddDays(1);
            var now = DateTime.Today.AddHours(9);
            source.Items.Add(new CalendarItemView("entry:1", CalendarItemView.Entry, day, TimeSpan.FromHours(9), TimeSpan.FromHours(10), "SAD lecture"));
            source.Items.Add(new CalendarItemView("waiting:p1", CalendarItemView.Entry, day, TimeSpan.FromHours(15), TimeSpan.FromHours(17), "Group meeting",
                Waiting: true, ProposalId: "p1"));
            var shell = new ShellViewModel(source, () => now);
            shell.Calendar.SelectDay(day);
            var waiting = shell.Calendar.DayRows.Single(r => r.IsWaiting);
            Check(!waiting.IsEntry && !waiting.IsDeadline && waiting.WaitingTag == Localizer.Get("Inbox.Title") && waiting.InboxCommand is not null,
                "the waiting row is not labelled or has no way to To confirm");
            var cell = shell.Calendar.Weeks.SelectMany(w => w.Days).First(d => d.Date.Date == day);
            Check(cell.EntryCount == 1 && cell.Chips.Any(c => c.IsWaiting && c.Shown == string.Format(Localizer.Get("Calendar.Chip.Waiting"), "Group meeting")),
                "the waiting item was counted or its chip is not labelled");
            waiting.InboxCommand!.Execute(null);
            Check(shell.CurrentPage == NavPage.Inbox, "the row did not open To confirm");

            source.Due.Add(new ReminderNotice("waiting:p1:" + day.ToString("yyyy-MM-dd"), ReminderCard.WaitingKind, "Group meeting",
                day.AddHours(15), day.AddHours(17), "waiting", "waiting:p1", Priority: 30, ProposalId: "p1"));
            shell.CheckReminders(now);
            var card = shell.DueReminders.Single();
            Check(card.Heading == Localizer.Get("Reminder.Waiting") && card.OpenLabel == Localizer.Get("Reminder.OpenInbox") && !card.HasDone,
                "the card does not say 'not confirmed yet'");
            shell.Navigate(NavPage.Today);
            card.OpenCommand.Execute(null);
            Check(shell.CurrentPage == NavPage.Inbox, "the card did not open To confirm");
        });
    }
}
