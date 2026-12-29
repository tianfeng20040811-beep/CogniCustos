using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Mail reading (design 11, 8.2): the card's sender, time, preview and attachments; what the mail did not give; the
/// details and the kept text; 检查邮件 reading once, with a status line that stays; the settings card's true sentences.
/// Driven through the sample's made-up mails and through <see cref="RecordingSource"/>.
/// </summary>
internal static partial class Program
{
    private static void PumpMail(ShellViewModel shell)
    {
        for (var i = 0; i < 20 && shell.MailReading; i++)
        {
            Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(10);
        }
        Pump();
    }

    private static void MailTests()
    {
        Test("mail_card_shows_sender_time_preview_and_attachments", (vm, w) =>
        {
            vm.Navigate(NavPage.Inbox);
            Pump();
            var exam = vm.Inbox.First(e => e.IsMail);
            Check(exam.MailFromLine.Contains("ABC101 Lecturer · abc101@cs.example.edu", StringComparison.Ordinal)
                  && exam.AttachmentText == Localizer.Get("Mail.Attachments.One") && exam.HasPreview && exam.Preview.StartsWith("Dear students", StringComparison.Ordinal),
                $"the mail card lacks its sender, attachments or preview: {exam.MailFromLine}");
            Check(!exam.ShowDetails && exam.MailCaution is null && exam.Time.Contains("09:00–11:00", StringComparison.Ordinal),
                "the mail card lists the write lines, or its facts are wrong");
            Check(w.GetVisualDescendants().OfType<StackPanel>().Any(p => p.Name == "InboxMailFrom" && p.IsEffectivelyVisible)
                  && w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "InboxMailPreview" && t.IsEffectivelyVisible && t.MaxLines == 1),
                "the sender line or the one-line preview is not on screen");
        });

        Test("mail_cards_say_what_the_mail_did_not_give_and_share_a_header", (vm, _) =>
        {
            vm.Navigate(NavPage.Inbox);
            vm.CheckMailCommand.Execute(null);
            PumpMail(vm);
            var mails = vm.Inbox.Where(e => e.IsMail).ToList();
            var work = mails.Single(e => e.Mail!.Subject.StartsWith("DEF204", StringComparison.Ordinal));
            var admin = mails.Single(e => e.Mail!.Subject.StartsWith("Semester", StringComparison.Ordinal));
            var exam = mails.Single(e => e.Mail!.Subject.StartsWith("ABC101", StringComparison.Ordinal));
            Check(work.Tag == Localizer.Get("Card.Tag.Mail") && !work.TagIsCalm && admin.Tag == Localizer.Get("Mail.Tag.Normal") && admin.TagIsCalm
                  && mails.All(e => e.HasKindChip), "the tag must be red only for exams and deadlines, and each card has its category");
            Check(work.Time.Contains("23:59", StringComparison.Ordinal) && work.MailCaution == string.Format(Localizer.Get("Mail.Caution.DueClock"), "23:59")
                  && !admin.HasTime && admin.MailCaution == Localizer.Get("Mail.Caution.NoDate") && exam.MailCaution is null
                  && !work.PlaceMissing && !admin.PlaceMissing, "the cards do not say what the mail did not give");
            var first = mails.First(e => e.Mail!.ReadId == work.Mail!.ReadId);
            Check(first.HasBatchHeader && first.BatchHeader!.EndsWith("3", StringComparison.Ordinal), $"the read's first card has no header with 3: {first.BatchHeader}");
            Check(vm.MailStatusText.Contains("3", StringComparison.Ordinal) && !vm.MailStatusIsWarn, $"the status line does not tell the result: {vm.MailStatusText}");
        });

        Test("mail_details_and_the_kept_text_open_as_plain_text", (vm, w) =>
        {
            vm.Navigate(NavPage.Inbox);
            vm.CheckMailCommand.Execute(null);
            PumpMail(vm);
            var exam = vm.Inbox.First(e => e.IsMail && e.Mail!.Subject.StartsWith("ABC101", StringComparison.Ordinal));
            vm.SetPartOpen("mail.details", true); // design 54: folded until the student opens them
            exam.Command!.Execute(exam.Head);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Entry is InboxEntry { IsMail: true } entry && entry.EvidenceText!.Contains("Date :", StringComparison.Ordinal)
                  && entry.SentFull == WhenText.Stamp(entry.Mail!.SentAt!.Value, DateTime.Today), "the details do not show the mail's facts and words");   // R11 (C11)
            Check(w.GetVisualDescendants().OfType<Grid>().Any(g => g.Name == "DialogMailFacts" && g.IsEffectivelyVisible)
                  && w.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "DialogMailOpen" && b.IsEffectivelyVisible), "the facts block or the open link is missing");
            var urgent = vm.Inbox.First(e => e.IsMail && e.Mail!.Subject.StartsWith("Urgent", StringComparison.Ordinal));
            vm.OpenMailOriginalCommand.Execute(urgent);
            Pump();
            var overlay = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "MailViewerOverlay");
            Check(vm.MailViewer.IsOpen && !vm.MailViewer.Body.Contains('<') && !vm.MailViewer.Body.Contains("http", StringComparison.Ordinal)
                  && vm.MailViewer.Notes.Contains(Localizer.Get("Mail.View.Html")) && vm.MailViewer.Notes.Contains(Localizer.Get("Mail.View.Note")),
                "the kept text is not plain, or does not say what it is");
            Check(overlay.IsEffectivelyVisible && overlay.GetVisualDescendants().OfType<SelectableTextBlock>().Any(t => t.Name == "MailViewerBody")
                  && !overlay.GetVisualDescendants().OfType<HyperlinkButton>().Any()
                  && overlay.GetVisualDescendants().OfType<Button>().Count() == 1, "the overlay must be selectable text with one close button and no links");
            vm.MailViewer.CloseCommand.Execute(null);
            Check(!vm.MailViewer.IsOpen && vm.Dialog.IsOpen, "closing the text closed the details too");
        });

        Test("mail_original_says_when_the_text_is_gone", (_, _) =>
        {
            var source = new RecordingSource
            {
                MailOriginalAnswer = new MailOriginal("k", "Exam", "A", "a@example.edu", DateTime.Now, MailSourceKind.Folder, "mail", "", [], null, false, false),
            };
            var shell = new ShellViewModel(source);
            shell.OpenMailOriginalCommand.Execute("k");
            Check(shell.MailViewer.IsOpen && shell.MailViewer.Body == Localizer.Get("Mail.View.Gone") && shell.MailViewer.BodyIsNote
                  && shell.MailViewer.Subject == "Exam", "a gone text must say so and keep the facts");
        });

        Test("check_mail_opens_settings_when_nothing_is_set_up", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            shell.CheckMailCommand.Execute(null);
            Pump();
            Check(shell.SettingsOpen && shell.Settings.Selected?.Key == "Section.EmailRetrieval" && source.MailReadCalls == 0 && !shell.HasMailStatus,
                "without a mail source the button must open the mail settings and read nothing");
        });

        Test("check_mail_reads_once_at_a_time_and_the_status_line_stays", (_, _) =>
        {
            var source = new RecordingSource { MailStatusAnswer = MailStatusInfo.NotWired with { Available = true, FolderPath = @"C:\mail", FolderName = "mail", FolderFiles = 3 } };
            var shell = new ShellViewModel(source);
            Check(shell.MailStatusText == Localizer.Get("Mail.Status.Never"), $"set up but never read: {shell.MailStatusText}");
            source.MailReadGate = new TaskCompletionSource();
            shell.CheckMailCommand.Execute(null);
            Pump();
            Check(shell.MailReading && !shell.CanCheckMail && shell.MailStatusText == Localizer.Get("Mail.Status.Reading"), "a running read is not shown");
            shell.CheckMailCommand.Execute(null);
            Pump();
            Check(source.MailReadCalls == 1, "a second press started a second read");
            source.MailReadGate.SetResult();
            PumpMail(shell);
            Check(!shell.MailReading && shell.CanCheckMail && shell.MailStatusText.Contains("1", StringComparison.Ordinal), "the read did not finish");

            foreach (var (answer, warn) in new (MailReadResult, bool)[]
                     {
                         (source.MailReadAnswer with { Cards = 0, NewMails = 2 }, false),
                         (source.MailReadAnswer with { Cards = 0, NewMails = 0 }, false),
                         (source.MailReadAnswer with { Problem = MailProblem.FolderMissing, Next = MailNextStep.OpenSettings }, true),
                         (source.MailReadAnswer with { Unreadable = 2, OtherProblem = MailProblem.ThunderbirdMissing, Next = MailNextStep.OpenSettings }, true),
                     })
            {
                source.MailReadGate = null;
                source.MailReadAnswer = answer;
                shell.CheckMailCommand.Execute(null);
                PumpMail(shell);
                Check(shell.MailStatusText == MailText.LastRead(answer, DateTime.Now) && shell.MailStatusIsWarn == warn
                      && shell.HasMailStatusAction == (answer.Next == MailNextStep.OpenSettings), $"the status line for {answer.Problem}/{answer.Cards}: {shell.MailStatusText}");
            }
        });

        Test("mail_ignore_asks_with_its_own_sentence", (vm, _) =>
        {
            vm.Navigate(NavPage.Inbox);
            var exam = vm.Inbox.First(e => e.IsMail);
            exam.Command!.Execute(exam.Head);
            Pump();
            vm.Dialog.Buttons.First(b => b.Text == Localizer.Get("Dialog.Ignore")).Command.Execute(null);
            Pump();
            Check(vm.Dialog.Kind == DialogKind.IgnoreConfirm && vm.Dialog.Body == Localizer.Get("Mail.Ignore.Body"), $"the ignore question is '{vm.Dialog.Body}'");
        });

        Test("mail_settings_say_only_true_things", (vm, w) =>
        {
            foreach (var language in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(language);
                vm.OpenSettingsSection("Section.EmailRetrieval");
                Pump();
                var claims = vm.Settings.EmailRetrieval.Claims;
                Check(claims.Count == 6 && claims.All(c => c.Length > 0) && vm.Settings.EmailRetrieval is { ShowManualAccounts: true, AdvancedOpen: false }, $"{language}: six true sentences, the accounts folded");
                var shown = string.Join(" ", w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? ""));
                // design 44, R9: the mail accounts are read now, so their block is there, folded: its form is not drawn until it is opened
                foreach (var word in new[] { "每日抓取", "IMAP", "应用专用密码", "daily fetch", "app password" })
                    // the page's own words; a made-up mailbox's host name (imap.example) is not one
                    Check(!shown.Contains(word, word == "IMAP" ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase), $"{language}: the page still says '{word}': "
                        + string.Join(" | ", w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && (t.Text ?? "").Contains(word, StringComparison.OrdinalIgnoreCase))
                            .Select(t => t.Text + " <- " + string.Join("/", t.GetVisualAncestors().OfType<Control>().Take(6).Select(c => c.GetType().Name + ":" + c.Name)))));
                Check(vm.Settings.SelectedTitle == Localizer.Get("Section.EmailRetrieval"), "the section is not called mail reading");
            }

            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            shell.Settings.EmailRetrieval.FolderPath = @"C:\mail";
            shell.Settings.EmailRetrieval.SaveFolderCommand.Execute(null);
            Check(source.MailFoldersSaved.SequenceEqual(new string?[] { @"C:\mail" }) && source.MailReadCalls == 0
                  && shell.Settings.EmailRetrieval.FolderNoteText == Localizer.Get("Mail.Folder.Saved"), "saving the folder must save and not read");
        });

        Test("demo_mail_set_is_ascii_and_made_up", (_, _) =>
        {
            foreach (var mail in DemoMailSet.For(DateTime.Today))
            {
                var all = mail.Subject + mail.Body + mail.SenderName + mail.SenderAddress + string.Concat(mail.Attachments);
                Check(all.All(c => c < 128), $"{mail.File} has non-ASCII text");
                Check(new[] { "example.edu", "example.net", "example.com", "example.org" }.Any(d => mail.SenderAddress.EndsWith(d, StringComparison.Ordinal)),
                    $"{mail.File} uses a real-looking domain");
            }
        });
    }
}
