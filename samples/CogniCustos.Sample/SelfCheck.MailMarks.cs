using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 55, step 6c (R18, R19): the six made-up mails read through the real bridge: what the sender marked and the sender's own
/// mark reach the cards, the kept text and the report; the advert keeps neither (line E's ruling ㉗ of 12-17); the text read is
/// still the plain version.
/// </summary>
internal static partial class SelfCheck
{
    private static bool MailMarkBridgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "mail-marks-check"));
            var source = new RuntimeShellDataSource(runtime);
            var folder = Path.Combine(root, "mail-marks-mails");
            var today = DateTime.Today;
            DemoMailSet.WriteTo(folder, today);
            var read = source.SetMailFolder(folder) == MailProblem.None ? source.MailReadAsync().GetAwaiter().GetResult() : null;

            // 1. the cards: 01 (exam) says 重要邮件, so the mark is a line; 03 (registration) gets the small tag; 02 has neither
            var entries = InboxEntry.Group(source.PendingCard().Items).Where(e => e.IsMail).ToList();
            InboxEntry? Entry(string start) => entries.FirstOrDefault(e => e.Mail!.Subject.StartsWith(start, StringComparison.Ordinal));
            var exam = Entry("ABC101");
            var admin = Entry("Semester");
            var work = Entry("DEF204");
            var cardsOk = exam is { HasFlagChip: false, HasFlagLine: true } && exam.MarkedLines.SequenceEqual(["Venue: DK A", "Please bring your student card."])
                          && admin is { HasFlagChip: true, HasFlagLine: false } && admin.MarkedLines.SequenceEqual(["No action is needed today."])
                          && work is { HasFlagChip: false, HasFlagLine: false, HasMarked: false };

            // 2. the advert: stored as it came, shown with neither (ruling ㉗); its kept text has no highlight either
            var mails = DemoMailSet.For(today);
            var advertKey = $"mail:demo-05-{today:yyyyMMdd}@mail.example.edu";
            var advert = runtime.Mail.ByKey(advertKey);
            var items = read is null ? [] : source.MailReadItems(read.ReadId, 50);
            var advertItem = items.FirstOrDefault(i => i.Key == advertKey);
            var advertOriginal = source.MailOriginalOf(advertKey);
            var advertOk = advert is { SenderFlag: "high", Label: "promo" } && advert.Marked.SequenceEqual(["20% off all notebooks"])
                           && advertItem is { Verdict: MailVerdict.Promo, SenderFlagged: false }
                           && advertOriginal is { SenderFlagged: false, Marked.Count: 0 };

            // 3. the kept text of 01 has its highlights and mark; its words are the plain version's, as before the HTML was added
            var examOriginal = exam is null ? null : source.MailOriginalOf(exam.Mail!.Key);
            var plainBefore = MailMessageParser.Parse(DemoMailSet.Eml(mails[0] with { Marks = [], Flag = null }, today)).Body;
            var plainNow = MailMessageParser.Parse(DemoMailSet.Eml(mails[0], today));
            var textOk = examOriginal is { SenderFlagged: true } && examOriginal.Marked.SequenceEqual(["Venue: DK A", "Please bring your student card."])
                         && plainNow.Body == plainBefore && !plainNow.BodyWasHtml && examOriginal.Body == plainBefore;

            // 4. the report: the two the sender marked come first, newest first between them; the advert is not moved (ruling ㉙)
            var report = new MailReportViewModel();
            if (read is not null) report.Open(read, items, _ => { });
            var order = report.Rows.Select(r => r.Item.Subject[..Math.Min(8, r.Item.Subject.Length)]).ToList();
            var reportOk = report.Rows.Count == 5 && report.Rows[0].Item.Key == exam?.Mail!.Key && report.Rows[1].Item.Key == admin?.Mail!.Key
                           && report.Rows.Take(2).All(r => r.IsFlagged) && report.Rows.Skip(2).All(r => !r.IsFlagged)
                           && report.AdRows.Count == 1 && !report.AdRows[0].IsFlagged;

            // 5. 清除读到的邮件和网页原文 (design 39, Z3): the highlights are the text's own words and go with it; the sender's mark
            //    stays, as the sender and the time do
            var cleared = source.ClearReadText("（原文已清除）");
            var examAfter = exam is null ? null : source.MailOriginalOf(exam.Mail!.Key);
            var examCard = InboxEntry.Group(source.PendingCard().Items).FirstOrDefault(e => e.IsMail && e.Mail!.Subject.StartsWith("ABC101", StringComparison.Ordinal));
            var clearOk = cleared is { Ok: true, Mails: 6 } && examAfter is { Body: null, SenderFlagged: true, Marked.Count: 0 }
                          && examCard is { HasFlagLine: true, HasMarked: false };

            // 6. with @example.edu on the important-senders list before the read: under 按发件人 the two the sender marked come first
            //    (ruling ㉙), and the listed exam card says 重要发件人, so the sender's mark is the small tag (ruling ㉘)
            var listedRuntime = CogniCustosRuntime.Create(Path.Combine(root, "mail-marks-sender"));
            var listedSource = new RuntimeShellDataSource(listedRuntime);
            var added = listedSource.AddImportantSender("@example.edu");
            var listedFolder = Path.Combine(root, "mail-marks-sender-mails");
            DemoMailSet.WriteTo(listedFolder, today);
            var listedRead = listedSource.SetMailFolder(listedFolder) == MailProblem.None ? listedSource.MailReadAsync().GetAwaiter().GetResult() : null;
            var group = listedSource.MailBySender().FirstOrDefault(g => g.Entry == "@example.edu");
            var groupOrder = group?.Mails.Select(m => m.Subject[..Math.Min(8, m.Subject.Length)] + (m.SenderFlagged ? "*" : "")).ToList() ?? [];
            var listedExam = InboxEntry.Group(listedSource.PendingCard().Items)
                .FirstOrDefault(e => e.IsMail && e.Mail!.Subject.StartsWith("ABC101", StringComparison.Ordinal));
            var senderOk = added == ImportantAddResult.Added && listedRead is { NewMails: 6 } && groupOrder.SequenceEqual(["ABC101 M*", "Semester*", "DEF204 A"])
                           && listedExam is { HasFlagChip: true, HasFlagLine: false };

            var ok = read is { NewMails: 6 } && cardsOk && advertOk && textOk && reportOk && clearOk && senderOk;
            Console.WriteLine($"mailmarks: exam chip {exam?.HasFlagChip} line {exam?.HasFlagLine} [{string.Join(" | ", exam?.MarkedLines ?? [])}]; "
                              + $"admin chip {admin?.HasFlagChip} [{string.Join(" | ", admin?.MarkedLines ?? [])}]; work {work?.HasFlagChip}/{work?.HasMarked}; "
                              + $"advert stored {advert?.SenderFlag}/{advert?.Label} [{string.Join(" | ", advert?.Marked ?? [])}] shown {advertItem?.SenderFlagged}/{advertOriginal?.Marked.Count}; "
                              + $"text same {plainNow.Body == plainBefore} kept {examOriginal?.Body == plainBefore}; report [{string.Join(", ", order)}]; "
                              + $"cleared {cleared.Ok}/{cleared.Mails}: text {(examAfter?.Body is null ? "gone" : "kept")}, mark {examAfter?.SenderFlagged}, "
                              + $"highlights {examAfter?.Marked.Count}, card line {examCard?.HasFlagLine} box {examCard?.HasMarked}; "
                              + $"listed {added}: by sender [{string.Join(", ", groupOrder)}], exam chip {listedExam?.HasFlagChip}; ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"mailmarks: failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
