using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 12 (F14): a deadline's reminder card has 完成; an entry's card does not.</summary>
internal static partial class Program
{
    private static void ReminderDoneTests()
    {
        Test("deadline_reminder_card_done_ticks_the_task_off", (_, _) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(14);
            source.TaskList.Add(new TaskEntry("7", "SDLC report", DateTime.Today, false, "short"));
            var shell = new ShellViewModel(source, () => now);
            source.Due.Add(new ReminderNotice("deadline:7:x:day", ReminderCard.TaskKind, "SDLC report", DateTime.Today.AddHours(23).AddMinutes(59), null,
                ReminderNotice.DueToday, "deadline:7", Timed: true));
            source.Due.Add(new ReminderNotice("entry:1:t15", ReminderCard.BlockKind, "Lecture", DateTime.Today.AddHours(15), DateTime.Today.AddHours(16),
                ReminderNotice.Soon, "entry:1", Priority: 10));
            shell.CheckReminders(now);
            var deadline = shell.DueReminders.Single(c => !c.IsBlock);
            var entry = shell.DueReminders.Single(c => c.IsBlock);
            Check(deadline.HasDone && !entry.HasDone, "完成 should be on the deadline's card only");
            deadline.DoneCommand.Execute(null);
            Check(source.TaskList.Single(t => t.Id == "7").Done, "the task was not ticked off");
            Check(!shell.DueReminders.Contains(deadline) && shell.Toast == Localizer.Get("Calendar.Done.Task"), "the card stayed or nothing was said");
        });
    }
}
