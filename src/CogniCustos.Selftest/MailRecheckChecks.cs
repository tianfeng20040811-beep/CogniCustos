using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#25): "check the last two weeks again" judges the recent mails that made no card, never one that did.</summary>
internal static partial class Program
{
    private sealed class MadeUpMail(IReadOnlyList<FetchedItem> items) : IInfoSource
    {
        public string Kind => "email";
        public Task<IReadOnlyList<FetchedItem>> FetchAsync(CancellationToken ct) => Task.FromResult(items);
    }

    private static Task MailRecheckChecksAsync() =>
        Check("mail (#25): checking the last two weeks again judges recent mails without a card; a mail that made a card, or an older one, is not", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "recheck-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var today = new DateTime(2026, 12, 6);
                var exam = today.AddDays(10);
                var source = new MadeUpMail(
                [
                    new FetchedItem("email", "made-up", "Lab group photo", "See you all next week.", Key: "m-plain", When: today.AddDays(-2)),
                    new FetchedItem("email", "made-up", "Midterm exam venue", $"The midterm exam is on {exam:yyyy-MM-dd} 09:00-11:00 at DK A.", Key: "m-exam", When: today.AddDays(-3)),
                    new FetchedItem("email", "made-up", "Old notice", "Nothing new.", Key: "m-old", When: today.AddDays(-20)),
                ]);
                var first = await rt.Poller.RunSourcesAsync([source], today);
                var cardsAfterFirst = rt.Gate.Pending().Count;
                var plain = await rt.Poller.RunSourcesAsync([source], today);
                var again = await rt.Poller.RunSourcesAsync([source], today, recheckRecent: true);
                var cardsAfterAgain = rt.Gate.Pending().Count;
                Console.WriteLine($"      first new {first.Mail?.NewMails} cards {cardsAfterFirst}; plain new {plain.Mail?.NewMails} read {plain.Mail?.AlreadyRead}; again new {again.Mail?.NewMails} rechecked {again.Mail?.Rechecked} read {again.Mail?.AlreadyRead} cards {cardsAfterAgain}");
                return first.Mail?.NewMails == 3 && cardsAfterFirst == 1
                       && plain.Mail?.NewMails == 0 && plain.Mail.AlreadyRead == 3
                       // review T4 (12-07): the mail judged again is counted apart, never as new mail
                       && again.Mail?.NewMails == 0 && again.Mail.Rechecked == 1 && again.Mail.AlreadyRead == 2 && cardsAfterAgain == 1;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
}
