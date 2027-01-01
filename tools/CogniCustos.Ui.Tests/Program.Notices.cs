using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 48, 4-4: the card of a mail that moves something or calls it off: the entry picked on the card, the old and the new time,
/// taken off the calendar or only told; the type of a calendar entry and what the chosen day's week holds.
/// </summary>
internal static partial class Program
{
    private static CardItem NoticeRow(MailChangeInfo change, string when)
    {
        var day = DateTime.Today.AddDays(7);
        return new CardItem("ABC123 Quiz 2", string.Empty, "From mail")
        {
            Ref = "n1", Heading = "ABC123 Quiz 2", EventTime = when,
            Mail = new MailCardInfo("k1", "ABC123 Quiz 2", "ABC123 Lecturer", "abc123@cs.example.edu", DateTime.Now.AddHours(-1), MailSourceKind.Folder, "", "",
                "Dear students, please note the change.", [], MailCategory.Exam, true, true, day, "11:00", "12:00", null, null, MailTimeKind.Range, null, null, false, "r1", DateTime.Now, false)
            { Change = change },
        };
    }

    private static MailChangeEntry NoticeEntry(string title) => new(title, DateTime.Today.AddDays(5), "09:00", "10:00", DateTime.Today.AddDays(7), "11:00", "12:00");

    private static void NoticeTests()
    {
        Test("notice_card_asks_which_entry_then_shows_the_old_and_the_new_time", (_, _) => EachLanguage(lang =>
        {
            var day = DateTime.Today.AddDays(5);
            MailChangeChoice[] Choices(string picked) =>
                [new("b:1", "ABC123 Quiz 2", day, "09:00", "10:00", picked == "b:1"), new("b:2", "ABC123 Quiz 2 make-up", day.AddDays(1), "14:00", "15:00", picked == "b:2"), new("new", "", null, "", "", picked == "new")];
            var source = new RecordingSource();
            source.ExtraRows.Add(NoticeRow(new MailChangeInfo(MailChangeKind.Moved, null, Choices("")), "x"));
            source.OnPickMailChange = key => source.ExtraRows[0] = NoticeRow(new MailChangeInfo(MailChangeKind.Moved, key == "new" ? null : NoticeEntry("ABC123 Quiz 2"), Choices(key)), "x");
            var (shell, window) = OpenChat(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var card = shell.Inbox.Single(e => e.IsMail);
                var options = window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.IsEffectivelyVisible).ToList();
                Check(card.MailCaution == null || card.HasChangeChoices, $"{lang}: no question");
                Check(options.Count == 3 && options.All(o => o.IsChecked == false) && options[2].Content as string == Localizer.Get("Mail.Change.Choice.New"), $"{lang}: {options.Count} choices");
                Check(!card.CanConfirm && card.MailEffect == Localizer.Get("Mail.Effect.Ask") && !card.HasOldTime, $"{lang}: it can be confirmed before one is chosen: {card.MailEffect}");
                Check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Localizer.Get("Mail.Change.Moved.Ask")), $"{lang}: the question is not on the card");
                Stage4Shot(window, "notice-ask-" + lang);

                options[0].Command!.Execute(options[0].CommandParameter);
                Pump();
                card = shell.Inbox.Single(e => e.IsMail);
                Check(source.PickedMailChange == "b:1" && card.CanConfirm && card.HasOldTime && card.OldTime!.Contains("09:00", StringComparison.Ordinal) && card.Time.Contains("11:00", StringComparison.Ordinal),
                    $"{lang}: after it: '{card.OldTime}' → '{card.Time}'");
                Check(window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.IsEffectivelyVisible).Select(b => b.IsChecked == true).SequenceEqual([true, false, false]), $"{lang}: the one chosen is not marked");
                Check(card.MailEffect == Localizer.Get("Mail.Effect.Change"), $"{lang}: '{card.MailEffect}'");
                Stage4Shot(window, "notice-chosen-" + lang);

                options = window.GetVisualDescendants().OfType<RadioButton>().Where(b => b.IsEffectivelyVisible).ToList();
                options[2].Command!.Execute(options[2].CommandParameter);
                Pump();
                card = shell.Inbox.Single(e => e.IsMail);
                Check(source.PickedMailChange == "new" && card.CanConfirm && !card.HasOldTime, $"{lang}: as a new one: '{card.OldTime}'");
            }
            finally
            {
                window.Close();
            }
        }));

        Test("notice_card_of_something_called_off_takes_it_off_or_leaves_it", (_, _) => EachLanguage(lang =>
        {
            foreach (var seen in new[] { false, true })
            {
                var source = new RecordingSource();
                source.ExtraRows.Add(NoticeRow(new MailChangeInfo(MailChangeKind.CalledOff, NoticeEntry("ABC123 Quiz 2"), []), "x"));
                var (shell, window) = OpenChat(source);
                try
                {
                    shell.Navigate(NavPage.Inbox);
                    Pump();
                    var card = shell.Inbox.Single(e => e.IsMail);
                    Check(card.PrimaryLabel == Localizer.Get("Mail.Change.TakeOff") && card.SecondaryLabel == Localizer.Get("Mail.Notice.Seen") && card.MailEffect == Localizer.Get("Mail.Effect.TakeOff"),
                        $"{lang}: '{card.PrimaryLabel}' '{card.SecondaryLabel}' '{card.MailEffect}'");
                    Check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == string.Format(Localizer.Get("Mail.Change.CalledOff"), "ABC123 Quiz 2")), $"{lang}: it does not say what is called off");
                    if (!seen) Stage4Shot(window, "notice-off-" + lang);
                    (seen ? shell.IgnoreIncomingCommand : shell.ConfirmIncomingCommand).Execute(card);
                    PumpConfirmation(shell);
                    Pump();
                    Check(!shell.Dialog.IsOpen && (seen ? source.Ignored.Count == 1 && source.Confirmed.Count == 0 : source.Confirmed.Count == 1 && source.Ignored.Count == 0), $"{lang}, seen {seen}: confirmed {source.Confirmed.Count}, ignored {source.Ignored.Count}, asks {shell.Dialog.IsOpen}");
                }
                finally
                {
                    window.Close();
                }
            }
        }));

        Test("notice_card_with_nothing_in_the_calendar_only_tells", (_, _) => EachLanguage(lang =>
        {
            var source = new RecordingSource();
            source.ExtraRows.Add(NoticeRow(new MailChangeInfo(MailChangeKind.CalledOff, null, []), "x"));
            var (shell, window) = OpenChat(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var card = shell.Inbox.Single(e => e.IsMail);
                Check(card.PrimaryLabel == Localizer.Get("Mail.Notice.Seen") && !card.HasSecondary && !card.CanRevise, $"{lang}: '{card.PrimaryLabel}', second {card.HasSecondary}");
                Check(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == Localizer.Get("Mail.Change.CalledOff.None")), $"{lang}: it does not say that nothing was found");
                shell.ConfirmIncomingCommand.Execute(card);
                PumpConfirmation(shell);
                Pump();
                Check(source.Confirmed.Count == 0 && source.Ignored.Count == 1 && !shell.Dialog.IsOpen, $"{lang}: 知道了 wrote {source.Confirmed.Count}");
            }
            finally
            {
                window.Close();
            }
        }));

        Test("calendar_type_is_chosen_in_the_form_and_the_week_counts_exams_and_deadlines", (_, _) => EachLanguage(lang =>
        {
            var source = new DemoShellDataSource();
            var (shell, window) = OpenChat(source);
            try
            {
                shell.Navigate(NavPage.Calendar);
                Pump();
                var calendar = shell.Calendar;
                var day = DateTime.Today.AddDays(70);
                calendar.SelectDay(day);
                Pump();
                Check(calendar.CategoryOptions.Count == 5 && calendar.FormCategoryIndex == 0 && !calendar.WeekLoad.Any, $"{lang}: an empty week says '{calendar.WeekLoad.Text}'");
                calendar.FormTitle = "ABC123 Final";
                calendar.FormStart = "09:00";
                calendar.FormEnd = "11:00";
                calendar.FormCategoryIndex = 1;
                calendar.SaveCommand.Execute(null);
                Pump();
                Check(source.CalendarEntries(day, day) is [{ Category: "exam" } made] && calendar.FormCategoryIndex == 0, $"{lang}: stored as {source.CalendarEntries(day, day).FirstOrDefault()?.Category}");
                var one = lang == Localizer.English ? "0 due, 1 exam" : "截止 0，考试 1";
                Check(calendar.WeekLoad.Text.EndsWith(one, StringComparison.Ordinal) && calendar.WeekLoad.Tip.Contains("ABC123 Final", StringComparison.Ordinal) && Drawn(window, "WeekLoad") == calendar.WeekLoad.Text, $"{lang}: '{calendar.WeekLoad.Text}' / '{calendar.WeekLoad.Tip}'");
                Stage4Shot(window, "week-load-" + lang);

                // one from a mail has no kind and is an exam by its name; it is a task too, and still one thing. A task that is due stays due
                var mixed = WeekLoad.Of(day, [
                    new CalendarItemView("entry:1", CalendarItemView.Entry, day, TimeSpan.FromHours(10), TimeSpan.FromHours(11), "Exam: ABC123 Quiz 2", PairedRef: "deadline:9") { IsExam = true },
                    new CalendarItemView("deadline:2", CalendarItemView.Deadline, day, null, null, "ABC214 Lab report 3")]);
                Check(mixed is { Due: 1, Exams: 1 }, $"{lang}: an exam from a mail and a task: '{mixed.Text}'");

                // another day of the week says the same, the week after says nothing
                calendar.SelectDay(day.AddDays(day.DayOfWeek == DayOfWeek.Sunday ? -1 : 1));
                Check(calendar.WeekLoad.Any, $"{lang}: another day of that week");
                calendar.SelectDay(day.AddDays(7));
                Check(!calendar.WeekLoad.Any, $"{lang}: the week after: '{calendar.WeekLoad.Text}'");

                // changed: the form shows the type, and a change of the time alone keeps it
                calendar.SelectDay(day);
                calendar.DayRows.First(r => r.Entry is not null).Entry!.EditCommand.Execute(null);
                Check(calendar.FormCategoryIndex == 1, $"{lang}: the form shows type {calendar.FormCategoryIndex}");
                calendar.FormEnd = "12:00";
                calendar.SaveCommand.Execute(null);
                Check(source.CalendarEntries(day, day) is [{ Category: "exam", End: "12:00" }], $"{lang}: the type is lost by a change");
            }
            finally
            {
                window.Close();
            }
        }));
    }

    private static void EachLanguage(Action<string> body)
    {
        try
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                body(lang);
            }
        }
        finally
        {
            Localizer.SetLanguage(Localizer.Chinese);
        }
    }
}

/// <summary>4-4: the entry a mail's notice is about, picked on the card.</summary>
internal sealed partial class RecordingSource
{
    public Action<string>? OnPickMailChange { get; set; }

    public string? PickedMailChange { get; private set; }

    public string? PickMailChange(CardItem item, string key)
    {
        PickedMailChange = key;
        OnPickMailChange?.Invoke(key);
        return null;
    }
}
