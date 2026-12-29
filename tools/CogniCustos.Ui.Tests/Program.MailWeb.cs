using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Review 12-24 of the mail, web and portal pages.</summary>
internal static partial class Program
{
    private static void MailWebTests()
    {
        Test("mail_read_that_never_started_is_told", (_, _) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                var last = new MailReadResult("m1", DateTime.Now.AddDays(-1), false, 2, 0, 1, 1, 0, 0, 0, false, MailProblem.None, MailProblem.None, MailNextStep.None);
                var source = new RecordingSource
                {
                    MailStatusAnswer = new MailStatusInfo(true, @"D:\made-up\mail", "mail", 3, MailProblem.None, false, 0, 0, false, last, 0),
                    MailReadAnswer = last with { ReadId = "m2", At = DateTime.Now },
                    MailReadThrows = new IOException("made up"),
                };
                var shell = new ShellViewModel(source);
                shell.RefreshMailStatus();
                var before = shell.MailStatusText;
                _ = shell.ReadMailCoreAsync();
                PumpUntil(() => !shell.MailReading, "the read");
                var failed = Localizer.Get("Mail.Error.Failed");
                Check(shell.Toast == failed && shell.MailStatusText != before && shell.MailStatusText.Contains(failed) && shell.MailStatusIsWarn,
                    $"{language}: toast '{shell.Toast}', line '{shell.MailStatusText}'");
                Check(!shell.HasMailReportLink, $"{language}: the failed read offers a list of mails");
                shell.RefreshMailStatus();
                Check(shell.MailStatusText.Contains(failed), $"{language}: the line went back to the read before");

                source.MailReadThrows = null;
                source.MailReadAnswer = source.MailReadAnswer with { At = DateTime.Now };
                _ = shell.ReadMailCoreAsync();
                PumpUntil(() => !shell.MailReading, "the second read");
                Check(!shell.MailStatusText.Contains(failed) && !shell.MailStatusIsWarn, $"{language}: after a good read the line is '{shell.MailStatusText}'");
            }
        });

        Test("mail_text_names_attachments_in_the_marks_of_its_language", (_, _) =>
        {
            foreach (var (language, wanted) in new[] { (Localizer.English, "Attachments: a.pdf, b.docx"), (Localizer.Chinese, "附件：a.pdf、b.docx") })
            {
                Localizer.SetLanguage(language);
                var viewer = new MailViewerViewModel();
                viewer.Open(new MailOriginal("k", "Exam", "A", "a@example.edu", DateTime.Now, MailSourceKind.Folder, "mail", "", ["a.pdf", "b.docx"], "text", false, false));
                Check(viewer.AttachmentsLine == wanted, $"{language}: '{viewer.AttachmentsLine}'");
            }
        });

        Test("mail_report_keeps_what_was_opened_when_the_sorting_ends", (_0, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            source.AddImportantSender("tan@cs.abc-uni.example");
            _ = shell.ReadMailCoreAsync();
            PumpUntil(() => !shell.MailReading, "the read");
            shell.OpenMailReportCommand.Execute(null);
            var report = shell.MailReport;
            report.AdsOpen = true;
            report.BySender = true;
            report.Groups[0].Expanded = true;
            report.Groups[0].Mails.Single(m => m.ReplyTask is not null).ReplyTask!.Command.Execute(null);

            // the end of the background round, and a language switch, fill the page again
            shell.StartMailDigest();
            PumpUntil(() => shell.MailDigestTask?.IsCompleted != false, "the sorting round");
            Pump();
            Check(report.IsOpen && report.AdsOpen && report.Groups[0].Expanded, $"open {report.IsOpen}, ads {report.AdsOpen}, sender {report.Groups[0].Expanded}");
            Check(report.Groups[0].Mails.Single(m => m.ReplyTask is not null).ReplyTask!.HasState, "the reply task made a moment ago can be made again");
            shell.RefreshText();
            Check(report.AdsOpen && report.Groups[0].Expanded, "a language switch closed them");

            report.Close();
            shell.OpenMailReportCommand.Execute(null);
            Check(!report.AdsOpen, "opened anew, the ads are open");
        });

        Test("web_read_button_waits_and_a_domain_can_be_taken_back", (_0, w) =>
        {
            using var hold = new ManualResetEventSlim();
            var source = new RecordingSource { WebFetchHold = hold };
            source.Pages.Add("https://news.example.edu/n");
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.Navigate(NavPage.Inbox);
            Pump();
            var button = Find<Button>(w, "InboxReadWeb");
            Check(button.IsEffectivelyEnabled && shell.ReadWebText == Localizer.Get("Inbox.ReadWeb"), "the button is off before anything is read");
            shell.CheckWebCommand.Execute(null);
            Pump();
            Check(!button.IsEffectivelyEnabled && shell.ReadWebText == Localizer.Get("Tile.ReadingWeb"), $"while reading: enabled {button.IsEffectivelyEnabled}, '{shell.ReadWebText}'");
            shell.CheckWebCommand.Execute(null);
            hold.Set();
            PumpUntil(() => !shell.WebReading, "the web read");
            Check(source.WebFetches == 1 && button.IsEffectivelyEnabled, $"read {source.WebFetches} times, enabled {button.IsEffectivelyEnabled}");

            Localizer.SetLanguage(Localizer.Current == Localizer.English ? Localizer.Chinese : Localizer.English);
            shell.RefreshText();
            Pump();
            Check(button.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == Localizer.Get("Inbox.ReadWeb")), "the button keeps the language before");

            shell.OpenSettingsSection("Section.WebsiteBrowsing");
            Pump();
            List<string> Shown() => w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content as string ?? "").ToList();
            Check(Shown().Contains(Localizer.Get("Settings.Web.Allow")) && !Shown().Contains(Localizer.Get("Settings.Web.Revoke")), "a page not allowed yet shows the wrong button");
            shell.Settings.WebBrowsing.Sources[0].AllowCommand.Execute(null);
            Pump();
            Check(!Shown().Contains(Localizer.Get("Settings.Web.Allow")) && Shown().Contains(Localizer.Get("Settings.Web.Revoke")), "an allowed domain cannot be taken back");
            shell.Settings.WebBrowsing.Sources[0].RevokeCommand.Execute(null);
            Pump();
            Check(source.WebDomains.Count == 0 && shell.Settings.WebBrowsing.Sources[0].NotApproved && Shown().Contains(Localizer.Get("Settings.Web.Allow")), "taking it back did nothing");

            // a removed page's address waits in the box, so one press puts it back
            shell.Settings.WebBrowsing.Sources[0].DeleteCommand.Execute(null);
            Pump();
            Check(source.Pages.Count == 0 && shell.Settings.WebBrowsing.NewUrl == "https://news.example.edu/n", $"the box holds '{shell.Settings.WebBrowsing.NewUrl}'");
            shell.Settings.WebBrowsing.AddCommand.Execute(null);
            Check(source.Pages.Count == 1, "one press did not put the page back");
        });

        Test("important_sender_removed_can_be_put_back", (_0, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.OpenSettingsSection("Section.EmailRetrieval");
            var card = shell.Settings.EmailRetrieval.Important;
            card.Add("tan@cs.abc-uni.example");
            Pump();
            Check(!card.HasRemoved, "something to put back before anything was removed");
            card.Entries[0].RemoveCommand.Execute(null);
            Pump();
            var back = Find<Button>(w, "ImportantPutBack");
            Check(card.Entries.Count == 0 && back.IsEffectivelyVisible && card.RemovedText == string.Format(Localizer.Get("Mail.Imp.Removed"), "tan@cs.abc-uni.example"), $"'{card.RemovedText}'");
            back.Command!.Execute(null);
            Pump();
            Check(card.Entries.Count == 1 && !card.HasRemoved && !back.IsEffectivelyVisible, "it was not put back");
        });

        Test("important_senders_are_added_several_at_once", (_0, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.OpenSettingsSection("Section.EmailRetrieval");
            var card = shell.Settings.EmailRetrieval.Important;
            Pump();
            foreach (var (typed, wanted) in new[]
                     {
                         ("a@made-up.example, b@made-up.example;c@made-up.example", "a@made-up.example|b@made-up.example|c@made-up.example"),
                         ("a@made-up.example，b@made-up.example；@made-up.example、教务处", "a@made-up.example|b@made-up.example|@made-up.example|教务处"),
                         ("a@made-up.example b@made-up.example\nc@made-up.example\r\n", "a@made-up.example|b@made-up.example|c@made-up.example"),
                         ("Academic Office, a@made-up.example", "Academic Office|a@made-up.example"),
                         ("\"Lim, Mei\" <a@made-up.example>, Tan Wei <b@made-up.example>", "a@made-up.example|b@made-up.example"),
                         ("a@made-up.example Tan Wei <b@made-up.example>", "a@made-up.example|b@made-up.example"),
                         ("Academic Office", "Academic Office"),
                         ("a@made-up.example, A@made-up.example,, ", "a@made-up.example"),
                     })
            {
                foreach (var entry in source.ImportantSenders().ToList()) source.RemoveImportantSender(entry);
                card.Input = typed;
                card.AddCommand.Execute(null);
                var got = string.Join('|', source.ImportantSenders());
                Check(got == wanted && !card.HasError && card.Input.Length == 0, $"'{typed}' gave '{got}', error '{card.ErrorText}', left '{card.Input}'");
            }

            // what does not look like an address is named, stays in the box, and the others are added
            foreach (var entry in source.ImportantSenders().ToList()) source.RemoveImportantSender(entry);
            card.Input = "a@made-up.example wrong@ b@made-up.example";
            card.AddCommand.Execute(null);
            Check(string.Join('|', source.ImportantSenders()) == "a@made-up.example|b@made-up.example" && card.Input == "wrong@"
                  && card.ErrorText == string.Format(Localizer.Get("Mail.Imp.Err.Some"), "wrong@"), $"'{card.ErrorText}', left '{card.Input}'");

            // one that is on the list of senders not to read is named with that reason and stays in the box (design 48, 4-6 b)
            source.AddNotReadSender("shop@made-up.example");
            card.Input = "c@made-up.example, shop@made-up.example";
            card.AddCommand.Execute(null);
            Check(string.Join('|', source.ImportantSenders()) == "a@made-up.example|b@made-up.example|c@made-up.example" && card.Input == "shop@made-up.example"
                  && card.ErrorText == string.Format(Localizer.Get("Mail.Imp.Err.NotReadSome"), "shop@made-up.example"), $"not read: '{card.ErrorText}', left '{card.Input}'");
            source.RemoveNotReadSender("shop@made-up.example");
            source.RemoveImportantSender("c@made-up.example");

            // still at most 20: the ones over it are named and stay in the box
            card.Input = string.Join(",", Enumerable.Range(1, 20).Select(n => $"s{n}@made-up.example"));
            card.AddCommand.Execute(null);
            Check(source.ImportantSenders().Count == 20 && card.Input == "s19@made-up.example, s20@made-up.example"
                  && card.ErrorText == string.Format(Localizer.Get("Mail.Imp.Err.FullSome"), "s19@made-up.example, s20@made-up.example"), $"{source.ImportantSenders().Count}: '{card.ErrorText}', left '{card.Input}'");

            // Enter adds, and lines pasted into the box are all kept
            foreach (var entry in source.ImportantSenders().ToList()) source.RemoveImportantSender(entry);
            var box = Find<TextBox>(w, "ImportantInput");
            Check(box.AcceptsReturn, "only the first pasted line would be kept");
            card.Input = "a@made-up.example\nb@made-up.example";
            Pump();
            box.Focus();
            w.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
            Pump();
            Check(source.ImportantSenders().Count == 2 && string.IsNullOrEmpty(box.Text), $"Enter: {source.ImportantSenders().Count} added, the box holds '{box.Text}'");
        });

        Test("portal_files_pressed_one_after_another_wait_their_turn", (_0, w) =>
        {
            var first = new TaskCompletionSource<PortalDownloadResult>();
            var source = new RecordingSource { DownloadGate = first };
            foreach (var n in new[] { 1, 2, 3 }) source.PortalRows.Add(PortalCard("pc-" + n, PortalCardKind.File, $"Lecture {n}.pdf"));
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            shell.Navigate(NavPage.Inbox);
            Pump();
            InboxEntry Row(int n) => shell.Inbox.Single(e => e.Head.Ref == "pc-" + n);
            foreach (var n in new[] { 1, 2, 3 }) shell.ConfirmIncomingCommand.Execute(Row(n));
            Pump();
            var queued = Localizer.Get("Portal.Download.Queued");
            Check(source.Downloads.Count == 1 && Row(1).Download!.StageText != queued && Row(2).Download is { IsRunning: true, HasFailure: false } two && two.StageText == queued,
                $"started {source.Downloads.Count}, the second says '{Row(2).Download?.StageText}' '{Row(2).Download?.Failure}'");

            // the third is given up while it waits; the second starts by itself when the first is done
            Row(3).Download!.Cancel();
            PumpUntil(() => Row(3).Download is { IsRunning: false }, "the cancel of the third");
            Check(Row(3).Download!.Failure == Localizer.Get("Portal.Download.Cancelled"), $"the third says '{Row(3).Download!.Failure}'");
            source.DownloadGate = null;
            first.SetResult(new PortalDownloadResult(true, "Lecture 1", 3, PortalProblem.None));
            PumpUntil(() => shell.Inbox.All(e => e.Head.Ref != "pc-2"), "the second download");
            Check(source.Downloads.Count == 2 && shell.Inbox.Any(e => e.Head.Ref == "pc-3"), $"downloads {source.Downloads.Count}");
        });

        Test("portal_sign_out_unticks_the_daily_read_at_once", (_, _) =>
        {
            var source = new RecordingSource { Daily = new PortalDailyInfo(true, true, PortalDailyState.WaitingTime, null, 0) };
            var shell = new ShellViewModel(source);
            shell.RefreshPortalDaily();
            Check(shell.PortalDailyOn, "the box is not ticked to start with");
            source.Daily = new PortalDailyInfo(false, false, PortalDailyState.Off, null, 0); // what signing out leaves (DR-2)
            shell.Settings.Portal.SignOutCommand.Execute(null);
            Pump();
            shell.Dialog.Buttons[0].Command.Execute(null);
            PumpUntil(() => source.SignOuts > 0, "the sign-out");
            Pump();
            Check(!shell.PortalDailyOn && shell.PortalDailyStateText == Localizer.Get("Portal.Daily.NeedSignIn"), $"on {shell.PortalDailyOn}, '{shell.PortalDailyStateText}'");
        });
    }
}
