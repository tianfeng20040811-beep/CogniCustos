using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 45, 1-7 A: the size Settings › 存储与数据 shows for the text of mail and web pages that were read is the files one
/// 「清除读到的原文」 deletes: mail and web pages, not the ones taken into the knowledge base, not portal or note texts. After the
/// clear it is nothing, and the others are still there.
/// </summary>
internal static partial class Program
{
    private static async Task StorageChecksAsync()
    {
        await Check("storage 1-7 A: the read-text size counts mail and web texts still kept (not accepted, not portal or notes); after one clear it is 0 and the others stay", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "storage-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var state = Path.Combine(own, "state");
                var raw = new SqliteRawStore(state);
                var empty = raw.ReadTextBytes();
                var mail = raw.Put("email", "office@example.edu", "Assignment 2 is due on Friday at 11:59 PM. " + new string('m', 300));
                var page = raw.Put("web", "https://test.example/notices", "Notices: the lab moves to A301. " + new string('w', 700));
                var accepted = raw.Put("email", "office@example.edu", "Week 9 notes went into the knowledge base. " + new string('k', 500));
                raw.SetStatus(accepted.Id, "accepted");
                var portal = raw.Put("portal", "https://portal.example.edu/course", "Course page text. " + new string('p', 400));
                var note = raw.Put("note", "typed", "A note typed by hand. " + new string('n', 200));
                long Size(RawArtifact a) => new FileInfo(Path.Combine(state, a.BytesPath!)).Length;
                bool Kept(RawArtifact a) => File.Exists(Path.Combine(state, a.BytesPath!));
                var expected = Size(mail) + Size(page);
                var before = raw.ReadTextBytes();
                var cleared = ReadTextCleanup.Run(raw, null, null, null, "（原文已清除）", DateTimeOffset.Now);
                var after = raw.ReadTextBytes();
                var othersStay = Kept(accepted) && Kept(portal) && Kept(note) && !Kept(mail) && !Kept(page);
                // a row whose file was taken away counts as nothing, not as an error
                var gone = raw.Put("web", "https://test.example/gone", "A page whose file goes. " + new string('g', 100));
                File.Delete(Path.Combine(state, gone.BytesPath!));
                var missing = raw.ReadTextBytes();
                Console.WriteLine($"      empty {empty}; before {before} (mail + page {expected}); cleared {cleared.Mails}/{cleared.Pages}; after {after}; others stay {othersStay}; a missing file {missing}");
                return Task.FromResult(empty == 0 && before == expected && before > 1000 && cleared == new ReadTextCounts(1, 1) && after == 0
                                       && othersStay && missing == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
