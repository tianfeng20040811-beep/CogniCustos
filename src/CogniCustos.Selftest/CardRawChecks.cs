using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 06, F10: a proposal made from a read piece remembers the piece.</summary>
internal static partial class Program
{
    private static async Task CardRawChecksAsync()
    {
        await Check("raw (F10): a card made from a read notice links back to its text", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "cardraw-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                File.WriteAllText(Path.Combine(inbox, "a.txt"), "作业截止通知\n作业截止 2026-12-16 23:59，请提交。");
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, new IInfoSource[] { new InboxInfoSource(inbox) }, Path.Combine(own, "state", "settings.json"));
                await poller.RunAsync(new DateTime(2026, 12, 5));
                var proposal = runtime.Gate.Pending().Single();
                var piece = runtime.Raw.ForProposal(proposal.Id);
                Console.WriteLine($"      piece for the card: {piece?.Title}; unknown proposal: {runtime.Raw.ForProposal("nope") is null}");
                return piece is not null && runtime.Raw.ForProposal("nope") is null;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
