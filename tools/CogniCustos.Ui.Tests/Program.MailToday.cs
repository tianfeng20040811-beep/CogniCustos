using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 11 (F13): a mail card on the today page names its sender after the facts.</summary>
internal static partial class Program
{
    private static void MailTodayTests()
    {
        Test("today_mail_row_names_the_sender", (vm, w) =>
        {
            Pump();
            var mail = vm.PendingPreview.FirstOrDefault(e => e.IsMail);
            Check(mail is not null, "the demo today page has no mail card");
            Check(mail!.HasTodayFrom && mail.TodayFrom == string.Format(Localizer.Get("Mail.Today.From"), mail.Mail!.SenderName.Length > 0 ? mail.Mail.SenderName : mail.Mail.SenderAddress),
                $"the line reads '{mail.TodayFrom}'");
            var shown = w.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.Name is "TodayFrom" or "NarrowTodayFrom" && t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            Check(shown.Contains(mail.TodayFrom), "the sender is not shown on the today page");
            Check(vm.PendingPreview.Where(e => !e.IsMail).All(e => !e.HasTodayFrom), "a card that is not mail has a sender line");
        });
    }
}

/// <summary>Design 11 (F10): "这次读到的邮件" lists the mails one read found; a row opens the kept text above it.</summary>
internal static partial class Program
{
    private static void MailReportTests()
    {
        Test("mail_report_lists_the_read_and_opens_a_mail", (vm, w) =>
        {
            vm.RefreshMailStatus();
            Check(vm.HasMailReportLink, "yesterday's read found a mail but there is no link");
            vm.OpenMailReportCommand.Execute(null);
            Pump();
            Check(vm.MailReport.IsOpen && vm.MailReport.Rows.Count == 1 && vm.MailReport.Rows[0].IsCard, $"rows {vm.MailReport.Rows.Count}");
            var overlay = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "MailReportOverlay");
            Check(overlay.IsEffectivelyVisible, "the overlay is not shown");

            // today's read: five new mails, newest first (the one the sender marked first), with their verdicts, and one read before
            _ = vm.ReadMailCoreAsync();
            PumpUntil(() => !vm.MailReading, "the read");
            vm.OpenMailReportCommand.Execute(null);
            Pump();
            // design 28, R24: the advert is folded into the last row
            var verdicts = vm.MailReport.Rows.Concat(vm.MailReport.AdRows).Select(r => r.Item.Verdict).ToList();
            Check(verdicts.Count == 5 && verdicts.Count(v => v == MailVerdict.Card) == 3 && verdicts.Contains(MailVerdict.Promo) && verdicts.Contains(MailVerdict.Routine),
                $"verdicts {string.Join(",", verdicts)}");
            // design 55, R19 (line E's ruling ㉙ of 12-17): the mails the sender marked important come first, then newest first
            var sent = vm.MailReport.Rows.Select(r => (Flagged: r.IsFlagged, At: r.Item.SentAt ?? DateTime.MinValue)).ToList();
            Check(sent.Count(s => s.Flagged) == 1 && sent.SequenceEqual(sent.OrderByDescending(s => s.Flagged).ThenByDescending(s => s.At)),
                "the rows are not the sender's marked first, then newest first");
            Check(vm.MailReport.HasSkipped && vm.MailReport.SkippedText == string.Format(Localizer.Get("Mail.Report.Skipped"), 1), vm.MailReport.SkippedText);

            vm.MailReport.Rows[0].OpenCommand.Execute(null);
            Check(vm.MailViewer.IsOpen && vm.MailReport.IsOpen, "the row did not open the mail above the list");
            vm.CloseTopmost();
            Check(!vm.MailViewer.IsOpen && vm.MailReport.IsOpen, "Esc should close the mail first and keep the list");
            vm.CloseTopmost();
            Check(!vm.MailReport.IsOpen, "Esc did not close the list");
        });
    }
}
