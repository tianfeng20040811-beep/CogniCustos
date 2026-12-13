using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 26 (class links), section 7: 进入课堂 on the day row, the reminder card and the Today list; the question before a link
/// opens (R18); the calendar form's link box (R15). The sample source keeps the addresses it is asked to open: no browser starts.
/// </summary>
internal static partial class Program
{
    private const string LinkWebex = DemoShellDataSource.DemoClassLink;
    private const string LinkFiles = "https://files.abc-uni.example/week12";
    private const string LinkHttp = "http://abc-uni.example/week12";

    private static (ShellViewModel Shell, ShellWindow Window, DemoShellDataSource Source) LinkShell(DateTime now)
    {
        var source = new DemoShellDataSource();
        var shell = new ShellViewModel(source, () => now);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        return (shell, window, source);
    }

    private static int VisibleButtons(ShellWindow window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Count(b => b.Name == name && b.IsEffectivelyVisible);

    private static CalendarEntryRow LinkRow(ShellViewModel shell, string title) =>
        shell.Calendar.DayRows.Single(r => r.Entry?.Title == title).Entry!;

    private static void LinkTests()
    {
        Test("links_join_on_the_day_row_the_reminder_card_and_today", (_, _) =>
        {
            var now = DateTime.Today.AddHours(8);
            var (shell, window, source) = LinkShell(now);
            try
            {
                Check(source.AddCalendarEntry(DateTime.Today, "17:30", "19:00", "ABC123 Week 12", LinkWebex) is null, "the linked entry was not saved");
                Check(source.AddCalendarEntry(DateTime.Today, "20:00", "21:00", "ABC123 notes") is null, "the plain entry was not saved");
                var linked = source.CalendarEntries(DateTime.Today, DateTime.Today).Single(e => e.Title == "ABC123 Week 12");
                Check(linked.Link is { Host: "abc-uni.webex.com", Ask: LinkView.No }, $"the entry's link reads {linked.Link}");
                source.Pinned.Add(new ReminderNotice($"entry:{linked.Id}:soon", ReminderCard.BlockKind, linked.Title, DateTime.Today.AddHours(17.5),
                    DateTime.Today.AddHours(19), ReminderNotice.Soon, "entry:" + linked.Id, Link: linked.Link));
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.SelectDay(DateTime.Today);
                shell.ReloadBoards();
                Pump();

                Check(LinkRow(shell, "ABC123 Week 12") is { HasLink: true, LinkHost: "abc-uni.webex.com" }, "the day row has no 进入课堂");
                Check(!LinkRow(shell, "ABC123 notes").HasLink, "the plain entry has a button");
                Check(VisibleButtons(window, "EntryJoin") == 1, $"{VisibleButtons(window, "EntryJoin")} join buttons on the day list");

                var card = shell.DueReminders.Single(c => c.Title == "ABC123 Week 12");
                Check(card is { HasLink: true, LinkHost: "abc-uni.webex.com" }, "the reminder card has no 进入课堂");
                Check(shell.DueReminders.Where(c => c.Title != "ABC123 Week 12").All(c => !c.HasLink), "another card has a button");
                Check(VisibleButtons(window, "ReminderJoin") == 1, $"{VisibleButtons(window, "ReminderJoin")} join buttons on the cards");

                var row = shell.Today.Items.Single(i => i.Text == "ABC123 Week 12");
                Check(row is { HasLink: true, LinkHost: "abc-uni.webex.com" }, "the Today row has no 进入课堂");
                Check(!shell.Today.Items.Single(i => i.Text == "ABC123 notes").HasLink, "the plain Today row has a button");
                shell.Navigate(NavPage.Today);
                shell.Today.OpenList();
                Pump();
                Check(VisibleButtons(window, "TodayJoin") == 1, $"{VisibleButtons(window, "TodayJoin")} join buttons on the Today list");

                // a usual meeting site over https opens at once, from each of the three places
                LinkRow(shell, "ABC123 Week 12").JoinCommand.Execute(null);
                card.JoinCommand.Execute(null);
                row.JoinCommand!.Execute(null);
                Check(!shell.Dialog.IsOpen, "a meeting site asked first");
                Check(source.OpenedLinks.Count == 3 && source.OpenedLinks.All(u => u == LinkWebex), $"opened: {string.Join(", ", source.OpenedLinks)}");
            }
            finally
            {
                window.Close();
            }
        });

        Test("links_other_sites_ask_first_and_http_every_time", (_, _) =>
        {
            var (shell, window, source) = LinkShell(DateTime.Today.AddHours(8));
            try
            {
                source.AddCalendarEntry(DateTime.Today, "17:30", "19:00", "Week 12 files", LinkFiles);
                source.AddCalendarEntry(DateTime.Today, "19:30", "20:00", "Week 12 old page", LinkHttp);
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.SelectDay(DateTime.Today);
                Pump();

                LinkRow(shell, "Week 12 files").JoinCommand.Execute(null);
                Pump();
                Check(shell.Dialog.Kind == DialogKind.OpenLink && shell.Dialog.ShowRemember, "another site did not ask, or the tick box is missing");
                Check(shell.Dialog.Title == "Open files.abc-uni.example?", $"the question reads {shell.Dialog.Title}");
                shell.Dialog.Buttons.Single(b => b.Text == Localizer.Get("Link.Ask.Cancel")).Command.Execute(null);
                Check(!shell.Dialog.IsOpen && source.OpenedLinks.Count == 0, "Cancel opened the link or left the question");

                LinkRow(shell, "Week 12 files").JoinCommand.Execute(null);
                Check(!shell.Dialog.Remember, "the tick box was ticked before the student ticked it");
                shell.Dialog.Remember = true;
                shell.Dialog.Buttons.Single(b => b.Primary).Command.Execute(null);
                Pump();
                Check(source.OpenedLinks.SequenceEqual([LinkFiles]), $"Open did not open it once: {string.Join(", ", source.OpenedLinks)}");
                Check(source.TrustedLinkHosts.SetEquals(["files.abc-uni.example"]), "the site was not kept");
                LinkRow(shell, "Week 12 files").JoinCommand.Execute(null);
                Check(!shell.Dialog.IsOpen && source.OpenedLinks.Count == 2, "a trusted site asked again");

                LinkRow(shell, "Week 12 old page").JoinCommand.Execute(null);
                Check(shell.Dialog.Kind == DialogKind.OpenLink && !shell.Dialog.ShowRemember
                      && shell.Dialog.Body == Localizer.Get("Link.Ask.Http"), "http did not ask, or offered not to ask again");
                shell.Dialog.Buttons.Single(b => b.Primary).Command.Execute(null);
                LinkRow(shell, "Week 12 old page").JoinCommand.Execute(null);
                Check(shell.Dialog.Kind == DialogKind.OpenLink, "http did not ask the second time");
                shell.Dialog.CancelCommand.Execute(null);
                Check(source.OpenedLinks.Count(u => u == LinkHttp) == 1, "http opened a wrong number of times");

                // the question in Chinese, word for word from the language file
                Localizer.SetLanguage(Localizer.Chinese);
                LinkRow(shell, "Week 12 old page").JoinCommand.Execute(null);
                Check(shell.Dialog.Title == "要打开 abc-uni.example 吗？" && shell.Dialog.Body == "这个链接没有加密（http）。",
                    $"the Chinese question reads {shell.Dialog.Title} / {shell.Dialog.Body}");
                Check(shell.Dialog.Buttons.Select(b => b.Text).SequenceEqual(["打开", "取消"]), "the Chinese buttons");
                shell.Dialog.CancelCommand.Execute(null);
                Localizer.SetLanguage(Localizer.English);
            }
            finally
            {
                window.Close();
            }
        });

        Test("links_to_confirm_card_lines_and_the_edit_forms_choices", (_, _) =>
        {
            const string Main = "https://abc-uni.webex.com/meet/main13", Backup = "https://abc-uni.webex.com/meet/backup13";
            var source = new RecordingSource
            {
                Draft = new PendingDraft("ABC123 Week 13 quiz", DateTime.Today.AddDays(2), "09:00", "10:00", "Online (Webex)", null,
                    HasEvent: true, HasTask: false, LinkChoices: [Main, Backup]),
            };
            var note = string.Format(Localizer.Get("Link.Card.Several"), 2, Localizer.Get("Dialog.Revise"));
            source.ExtraRows.Add(new CardItem("Week 12 class", "12/17 17:30–19:00") { Ref = "p-link", LinkHost = "abc-uni.webex.com", Place = "Online (Webex)" });
            source.ExtraRows.Add(new CardItem("Week 13 quiz", "12/18 09:00–10:00") { Ref = "p-choices", LinkNote = note, Place = "Online (Webex)" });
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.Navigate(NavPage.Inbox);
                Pump();
                var linked = shell.Inbox.Single(e => e.Head.Ref == "p-link");
                Check(linked is { HasLinkLine: true, LinkLine: "Link: abc-uni.webex.com", HasLinkNote: false }, $"the card's link line: {linked.LinkLine}");
                Check(shell.Inbox.Single(e => e.Head.Ref == "p-choices") is { HasLinkLine: false, HasLinkNote: true } choices && choices.LinkNote == note,
                    "the card with several links does not say so");
                var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
                Check(texts.Any(t => t.Name == "CardLinkLine" && t.Text == "Link: abc-uni.webex.com"), "the link line is not on screen");
                Check(texts.Any(t => t.Name == "CardLinkNote" && t.Text == note), "the several-links note is not on screen");
                Check(shell.Inbox.Where(e => e.Head.Ref is not ("p-link" or "p-choices")).All(e => !e.HasLinkLine && !e.HasLinkNote), "a card without a link has a link line");

                var first = shell.Cards[1].Items.First(i => i.Ref == "p1");
                first.Command!.Execute(first);
                Pump();
                shell.Dialog.Buttons.First(b => b.Text == Localizer.Get("Dialog.Revise")).Command.Execute(null);
                Pump();
                var form = shell.Dialog.Form!;
                Check(form is { HasChoices: true, Link: "" } && form.Choices.Select(c => c.Text).SequenceEqual(["abc-uni.webex.com/meet/main13", "abc-uni.webex.com/meet/backup13"]),
                    "the form does not list the two links");
                var buttons = window.GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible && b.FindAncestorOfType<ItemsControl>()?.Name == "ReviseLinkChoices").ToList();
                Check(buttons.Count == 2, $"{buttons.Count} choice buttons on screen");
                buttons[1].Command!.Execute(null);
                Pump();
                Check(form.Link == Backup && window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ReviseLink").Text == Backup,
                    "the chosen link is not in the box");
                shell.Dialog.Buttons.First(b => b.Text == Localizer.Get("Revise.Save")).Command.Execute(null);
                Pump();
                Check(source.Revisions.Single() is { Link: Backup, LinkChoices.Count: 2 }, "the chosen link did not reach the source, or the choices were lost");
            }
            finally
            {
                window.Close();
            }
        });

        Test("links_calendar_form_checks_saves_and_clears_the_link", (_, _) =>
        {
            var (shell, window, source) = LinkShell(DateTime.Today.AddHours(8));
            try
            {
                var day = DateTime.Today.AddDays(2);
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.OpenForAdd(day);
                Pump();
                Check(window.GetVisualDescendants().OfType<TextBox>().Any(b => b.Name == "EntryLinkBox" && b.IsEffectivelyVisible), "no link box in the form");
                shell.Calendar.FormTitle = "ABC123 Week 13";
                shell.Calendar.FormStart = "17:30";
                shell.Calendar.FormEnd = "19:00";
                shell.Calendar.FormLink = "abc";
                shell.Calendar.SaveCommand.Execute(null);
                Check(shell.Calendar.ShowErrorMessage && shell.Calendar.Message == Localizer.Get("Link.Invalid"), $"the form said {shell.Calendar.Message}");
                Check(source.CalendarEntries(day, day).All(e => e.Title != "ABC123 Week 13"), "an entry with a bad link was saved");

                shell.Calendar.FormLink = "  " + LinkWebex + " ";
                shell.Calendar.SaveCommand.Execute(null);
                Pump();
                Check(LinkRow(shell, "ABC123 Week 13").HasLink, "the saved entry has no 进入课堂");
                Check(VisibleButtons(window, "EntryJoin") == 1, "the join button is not on screen after saving");

                LinkRow(shell, "ABC123 Week 13").EditCommand.Execute(null);
                Check(shell.Calendar.FormLink == LinkWebex, $"the edit form shows {shell.Calendar.FormLink}");
                shell.Calendar.FormLink = string.Empty;
                shell.Calendar.SaveCommand.Execute(null);
                Pump();
                Check(!LinkRow(shell, "ABC123 Week 13").HasLink && VisibleButtons(window, "EntryJoin") == 0, "clearing the box did not remove the link");
                Check(shell.Calendar.FormLink.Length == 0, "the form kept the old link after saving");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
