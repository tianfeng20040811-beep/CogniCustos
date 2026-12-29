using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 28, 7.2: the important-senders card, the folded ads and the rows of listed mail, on the sample's made-up mails.</summary>
internal static partial class Program
{
    private static void ImportantSenderTests()
    {
        Test("mail_important_card_adds_refuses_and_removes", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.OpenSettingsSection("Section.EmailRetrieval");
            Pump();
            var card = shell.Settings.EmailRetrieval.Important;
            Check(w.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "ImportantSendersBox" && b.IsEffectivelyVisible), "the card is not on the mail page");
            Check(card.HasCandidates && !card.HasEntries && card.CountText == "0 / 20", $"start: {card.CountText}, candidates {card.Candidates.Count}");

            Check(card.Add("tan@cs.abc-uni.example") == ImportantAddResult.Added
                  && card.Add("Academic Office") == ImportantAddResult.Added
                  && card.Add("@abc-uni.example") == ImportantAddResult.Added, "one entry of each kind is not added");
            Check(card.CountText == "3 / 20" && card.Since == DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), $"after three: {card.CountText}, since {card.Since}");
            Check(card.Candidates.All(c => c.Address != "tan@cs.abc-uni.example"), "an address on the list is still a candidate");

            card.Input = "not valid@";
            card.AddCommand.Execute(null);
            Check(card.HasError && card.ErrorText == Localizer.Get("Mail.Imp.Err.Bad") && card.Input == "not valid@", $"bad entry: '{card.ErrorText}'");
            Check(card.Add("TAN@cs.abc-uni.example") == ImportantAddResult.Same && card.ErrorText == Localizer.Get("Mail.Imp.Err.Same"), "the same address in capitals was added");

            card.Entries.First(e => e.Entry == "Academic Office").RemoveCommand.Execute(null);
            Check(card.CountText == "2 / 20" && !card.HasError, $"after removing: {card.CountText}");

            card.Since = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd");
            card.SaveSinceCommand.Execute(null);
            Check(card.ErrorText == Localizer.Get("Mail.Imp.Err.Date"), "tomorrow as the start date was taken");

            var pick = card.Candidates.First();
            var address = pick.Address;
            pick.AddCommand.Execute(null);
            Check(card.Entries.Any(e => e.Entry == address) && card.Candidates.All(c => c.Address != address), "the picked sender did not move to the list");
        });

        Test("mail_report_folds_ads_and_shows_listed_rows", (_0, w) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var source = new DemoShellDataSource();
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                Pump();

                // no list: the advert folds into the last row, closed at first
                _ = shell.ReadMailCoreAsync();
                PumpUntil(() => !shell.MailReading, "the read");
                shell.OpenMailReportCommand.Execute(null);
                Pump();
                var report = shell.MailReport;
                Check(report.HasAds && report.AdRows.Count == 1 && !report.AdsOpen && report.Rows.All(r => r.Item.Verdict != MailVerdict.Promo)
                      && report.AdsText == string.Format(Localizer.Get("Mail.Report.Ads"), 1), $"{language}: ads {report.AdRows.Count}, '{report.AdsText}'");
                Check(!report.ShowTabs && report.Rows.All(r => !r.IsListed), $"{language}: tabs or tags without a list");
                var adList = w.GetVisualDescendants().OfType<ItemsControl>().First(c => c.Name == "MailReportAdList");
                Check(!adList.IsEffectivelyVisible, $"{language}: the ads are open at first");
                report.ToggleAdsCommand.Execute(null);
                Pump();
                Check(report.AdsOpen && adList.IsEffectivelyVisible, $"{language}: the ads do not open");
                report.AdRows[0].OpenCommand.Execute(null);
                Check(shell.MailViewer.IsOpen, $"{language}: an advert does not open its original");
                shell.CloseTopmost();
                shell.CloseTopmost();

                // with @example.edu on the list, its mails get the tag and two lines; the by-sender tab shows
                Check(source.AddImportantSender("@example.edu") == ImportantAddResult.Added, "the domain was not added");
                shell.OpenMailReportCommand.Execute(null);
                Pump();
                var listed = report.Rows.Where(r => r.IsListed).ToList();
                Check(listed.Count > 0 && listed.All(r => r.ListedTag == Localizer.Get("Mail.Tag.Listed") && r.TopicLine.Length > 0
                                                          && r.FactsLine.StartsWith(Localizer.Get("Mail.Facts.Label"), StringComparison.Ordinal)),
                    $"{language}: listed rows {listed.Count}");
                Check(listed.All(r => r.TopicLine.Contains(Localizer.Get("Mail.Sum.NoModel"), StringComparison.Ordinal)),
                    $"{language}: the sample has no model but a row does not say so: {listed.FirstOrDefault()?.TopicLine}");
                Check(report.ShowTabs, $"{language}: no tabs with a list");
                report.BySenderTabCommand.Execute(null);
                Pump();
                Check(report.Groups.Count == 1 && report.Groups[0].Head.StartsWith("@example.edu", StringComparison.Ordinal)
                      && w.GetVisualDescendants().OfType<ItemsControl>().Any(c => c.Name == "MailBySenderList" && c.IsEffectivelyVisible),
                    $"{language}: the by-sender view: {report.Groups.FirstOrDefault()?.Head}");
                shell.CloseTopmost();
            }
        });

        Test("mail_junk_folder_warns_and_folder_picker_fills_the_box", (_0, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            var mail = shell.Settings.EmailRetrieval;
            mail.SetMailFolders([
                new MailFolderInfo("a", "INBOX", "one@made-up.example", "imap.made-up.example", 10, true, "2026-12-04"),
                new MailFolderInfo("a", "Junk", "one@made-up.example", "imap.made-up.example", 2, false, "2026-12-04")]);
            mail.BuildMailboxes();
            Check(!mail.HasJunkWarn, "a warning while the junk folder is not ticked");
            // ticking goes through the source, which hands the folders back ticked
            mail.SetMailFolders([
                new MailFolderInfo("a", "INBOX", "one@made-up.example", "imap.made-up.example", 10, true, "2026-12-04"),
                new MailFolderInfo("a", "Junk", "one@made-up.example", "imap.made-up.example", 2, true, "2026-12-04")]);
            mail.BuildMailboxes();
            Check(mail.HasJunkWarn && mail.JunkWarnText == string.Format(Localizer.Get("Mail.Junk.Warn"), "Junk")
                  && mail.MailFolders.First(f => f.Folder == "Junk").Enabled, $"R27: '{mail.JunkWarnText}'");

            mail.PickFolder = () => Task.FromResult<string?>(@"D:\made-up\mail");
            mail.PickFolderAsync().GetAwaiter().GetResult();
            Check(mail.FolderPath == @"D:\made-up\mail" && mail.CanSaveFolder, $"R28: the box holds '{mail.FolderPath}' and still waits for save");
        });

        Test("mail_reply_mail_becomes_one_task_proposal", (_0, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            source.AddImportantSender("tan@cs.abc-uni.example");
            _ = shell.ReadMailCoreAsync();
            PumpUntil(() => !shell.MailReading, "the read");
            shell.OpenMailReportCommand.Execute(null);
            shell.MailReport.BySenderTabCommand.Execute(null);
            shell.MailReport.Groups[0].Expanded = true;
            Pump();
            var rows = shell.MailReport.Groups[0].Mails;
            var reply = rows.Single(r => r.ReplyTask is not null);
            Check(reply.Subject == "ABC123 project groups" && rows.Count(r => r.IsReply) == 1, "the reply mail has no button, or others have one");
            var button = w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && (b.Content as string) == Localizer.Get("Mail.Reply.MakeTask")).ToList();
            Check(button.Count == 1, $"visible buttons {button.Count}");
            reply.ReplyTask!.Command.Execute(null);
            Pump();
            Check(source.ReplyTasks.Values.SingleOrDefault() == "Reply: ABC123 project groups" && reply.ReplyTask.State == Localizer.Get("Mail.Reply.Done")
                  && !reply.ReplyTask.CanMake && !reply.ReplyTask.Command.CanExecute(null), "the proposal or its state is wrong");
        });

        Test("mail_summary_in_another_language_can_be_written_again", (vm, w) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var source = new DemoShellDataSource { MailSummaryForTests = ("The groups close on Friday.", Localizer.English) };
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            source.AddImportantSender("@example.edu"); // its mails stand in the list of what was read as well as by sender
            _ = shell.ReadMailCoreAsync();
            PumpUntil(() => !shell.MailReading, "the read");
            shell.OpenMailReportCommand.Execute(null);
            Pump();
            int Buttons() => w.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && (b.Content as string) == Localizer.Get("Mail.Sum.Rewrite"));
            Check(Buttons() == 0, "a summary in the interface language offers to be written again");
            foreach (var bySender in new[] { false, true })
            {
                Localizer.SetLanguage(Localizer.English);
                source.MailRewriteForTests = null;
                (bySender ? shell.MailReport.BySenderTabCommand : shell.MailReport.ReadTabCommand).Execute(null);
                Localizer.SetLanguage(Localizer.Chinese);
                Pump();
                if (bySender) shell.MailReport.Groups[0].Expanded = true;
                Pump();
                var row = shell.MailReport.Rows.First(r => r.IsListed);
                var mine = bySender ? shell.MailReport.Groups[0].Mails[0].Rewrite! : row.Rewrite!;
                string Line() => bySender ? shell.MailReport.Groups[0].Mails[0].TopicLine : row.TopicLine;
                var before = Buttons();
                Check(before > 0 && Line().Contains("The groups close on Friday.", StringComparison.Ordinal), $"by sender {bySender}: buttons {before}, '{Line()}'");
                mine.Command.Execute(null);
                PumpUntil(() => mine.IsIdle, "the failed rewrite");
                Check(mine.HasState && mine.State == Localizer.Get("Mail.Sum.Rewrite.Failed") && Line().Contains("The groups close on Friday.", StringComparison.Ordinal)
                      && Buttons() == before, $"by sender {bySender}: a failed rewrite says '{mine.State}', the line '{Line()}'");
                source.MailRewriteForTests = "分组周五截止。";
                mine.Command.Execute(null);
                PumpUntil(() => mine.IsIdle && !mine.IsShown, "the rewrite");
                Pump();
                Check(Line().Contains("分组周五截止。", StringComparison.Ordinal) && Buttons() == before - 1, $"by sender {bySender}: after it '{Line()}', buttons {Buttons()} of {before}");
            }
        });

        Test("mail_listed_lines_say_waiting_and_card_tag", (_, w) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var info = new MailListedInfo("@abc-uni.example", MailTopic.Assignment, false, null, MailSummaryState.Waiting,
                    "2026-12-15", "23:59", null, ["lms.abc-uni.example"], ["a.pdf", "b.pdf", "c.pdf", "d.pdf"], MailCardState.Waiting);
                var topic = MailListedText.TopicLine(info);
                var facts = MailListedText.FactsLine(info);
                Check(topic.StartsWith(Localizer.Get("Mail.Topic.assignment") + Localizer.Get("Mail.Topic.ByRule.Paren"), StringComparison.Ordinal)
                      && topic.EndsWith(Localizer.Get("Mail.Sum.Waiting"), StringComparison.Ordinal), $"{language}: {topic}");
                Check(facts.Contains("2026-12-15", StringComparison.Ordinal) && facts.Contains("lms.abc-uni.example", StringComparison.Ordinal)
                      && facts.Contains("+1", StringComparison.Ordinal) && !facts.Contains("d.pdf", StringComparison.Ordinal), $"{language}: {facts}");
                var ready = info with { Summary = "x", SummaryState = MailSummaryState.Ready, ByModel = true };
                Check(MailListedText.TopicLine(ready) == Localizer.Get("Mail.Topic.assignment") + " · " + Localizer.Get("Mail.Sum.Label") + Localizer.Get("Mail.Demo.Colon") + "x",
                    $"{language}: {MailListedText.TopicLine(ready)}");
                // design 39 Z6 (12-10 ruling): a mail with a line giving an order to an AI ends its row with one sentence saying it was ignored
                var order = MailListedText.TopicLine(ready with { AiOrder = true });
                Check(order == MailListedText.TopicLine(ready) + " · " + Localizer.Get("Mail.Sum.AiNote") && Localizer.Get("Mail.Sum.AiNote").Length > 10
                      && !Localizer.Get("Mail.Sum.AiNote").StartsWith("Mail.", StringComparison.Ordinal), $"{language}: {order}");

                var source = new DemoShellDataSource();
                var shell = new ShellViewModel(source);
                w.DataContext = shell;
                source.AddImportantSender("@example.edu");
                shell.ReloadBoards();
                shell.Navigate(NavPage.Inbox);
                Pump();
                var mails = shell.Inbox.Where(e => e.IsMail).ToList();
                Check(mails.Count > 0 && mails.All(e => e.Tag == (e.Mail!.SenderAddress.EndsWith("example.edu", StringComparison.Ordinal)
                          ? Localizer.Get("Mail.Tag.Listed") : e.Tag)) && mails.Any(e => e.Tag == Localizer.Get("Mail.Tag.Listed")),
                    $"{language}: tags {string.Join(",", mails.Select(e => e.Tag))}");
            }
        });
    }
}
