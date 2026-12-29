using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>A real mailbox (12-29): the day an older, quoted mail was sent was taken for this mail's deadline; long mails were cut at 4,000 characters.</summary>
internal static partial class Program
{
    private static async Task MailQuoteChecksAsync()
    {
        await Check("mail quotes (12-29): the sent line of a quoted mail is blanked, a notice's own date line stays", async () =>
        {
            await Task.CompletedTask;
            const string outlook = "Dear Dr,\nthank you.\n________________________________\nFrom: A. B. <a@x.invalid>\nSent: Thursday, December 10, 2026 12:04 PM\nTo: C D <c@x.invalid>\nSubject: Lab\nThe report is due on 27 December 2026.";
            const string gmail = "See below.\n---------- Forwarded message ---------\nFrom: A B <a@x.invalid>\nDate: Thu, Dec 10, 2026 at 12:04 PM\nSubject: Lab\nTo: <c@x.invalid>\n\nDue on 27 December 2026.";
            const string chinese = "收到。\n发件人: 某某 <a@x.invalid>\n发送时间: 2026年12月10日 12:04\n收件人: 某人\n主题: 作业\n12 月 27 日前交。";
            const string wrote = "Noted.\nOn Thu, Dec 10, 2026 at 12:04 PM A B <a@x.invalid>\nwrote:\n> due on 27 December 2026";
            const string notice = "Test 1\nDate: Friday, 23 October 2026\nFrom: 3.00 pm\nTo: 5.00 pm\nVenue: DK A";
            const string plain = "The talk is on Thursday, December 10, 2026.\nDate: Thursday, December 10, 2026\nTime: 12:04 PM";
            var words = new InfoKeywords();
            var from = new DateTime(2026, 12, 10);
            string? Found(string text) => words.FindDateWithText("Re: Lab\n" + MailQuote.WithoutSent(text), from)?.Date.ToString("yyyy-MM-dd");
            var kept = new[] { outlook, gmail, chinese, wrote, notice, plain }.All(x => MailQuote.WithoutSent(x).Length == x.Length);
            var same = MailQuote.WithoutSent(notice) == notice && MailQuote.WithoutSent(plain) == plain && MailQuote.WithoutSent("") == "";
            var days = string.Join(" ", new[] { outlook, gmail, chinese, wrote }.Select(Found));
            Console.WriteLine($"      kept {kept} same {same} days {days}");
            return kept && same && days == "2026-12-27 2026-12-27 2026-12-27 2026-12-27";
        });

        await Check("mail quotes (12-29): a reply with nothing but an old mail's sent line gets no deadline; a long mail is read to its end", async () =>
        {
            var soon = DateTime.Today.AddDays(6);
            string Head(DateTime sent) => "________________________________\nFrom: A. B. <a@school.invalid>\nSent: "
                + sent.ToString("dddd, MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) + " 12:04 PM\nTo: C D <c@school.invalid>\nSubject: Assignment 2\n";
            string Mail(string id, string body) => $"From: A. B. <a@school.invalid>\nTo: c@school.invalid\nSubject: Re: Assignment 2\nMessage-ID: <{id}@school.invalid>\nDate: "
                + DateTime.Now.AddHours(-2).ToString("ddd, dd MMM yyyy HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + " +0800\nContent-Type: text/plain; charset=utf-8\n\n" + body;
            var root = Path.Combine(AppContext.BaseDirectory, "mailquote-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var inbox = Path.Combine(root, "inbox");
                Directory.CreateDirectory(inbox);
                File.WriteAllText(Path.Combine(inbox, "a.eml"), Mail("a", "Dear all, please submit assignment 2 as I wrote.\n" + Head(soon) + "Please submit the assignment.\n"));
                File.WriteAllText(Path.Combine(inbox, "b.eml"), Mail("b", "Dear all,\n" + string.Concat(Enumerable.Repeat("This line says nothing of a day. ", 200))
                    + "\nPlease submit assignment 3 by " + soon.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ", 5:00 PM.\n"));
                // an old mail far below speaks of an assignment; this one is a greeting
                File.WriteAllText(Path.Combine(inbox, "c.eml"), Mail("c", "See you there.\n" + string.Concat(Enumerable.Repeat("This line says nothing of a day. ", 200))
                    + "\nPlease submit the assignment, it is important.\n").Replace("Subject: Re: Assignment 2", "Subject: Re: lunch", StringComparison.Ordinal));
                var rt = CogniCustosRuntime.Create(root);
                var poller = new InfoPoller(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(root, "state", "settings.json"), mail: rt.Mail);
                await poller.RunAsync(DateTime.Today);
                var rows = new[] { "a", "b" }.Select(id => rt.Mail.ByKey($"mail:{id}@school.invalid")).Select(m => m is null ? "none" : $"{m.FoundDate ?? "-"}/{(m.Truncated ? "cut" : "whole")}").ToList();
                var lunch = rt.Mail.ByKey("mail:c@school.invalid");
                Console.WriteLine("      " + string.Join(" | ", rows) + $" | lunch {lunch?.Label}");
                return lunch is { Label: "routine", Truncated: false } && rows.Count == 2 && rows.Contains("-/whole") && rows.Contains($"{soon:yyyy-MM-dd}/whole");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });
    }
}
