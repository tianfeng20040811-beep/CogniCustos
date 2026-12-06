using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 11, P2 (F11–F15): checks with made-up mails in temporary folders.</summary>
internal static partial class Program
{
    private static async Task MailP2ChecksAsync()
    {
        await Check("mail F15: the same change already waiting gets no second card; the mail is logged against the first", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailf15-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                const string text = "作业截止通知\n作业截止 2026-12-16 23:59，请提交。";
                File.WriteAllText(Path.Combine(inbox, "week1.txt"), text);
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, new IInfoSource[] { new InboxInfoSource(inbox) },
                    Path.Combine(own, "state", "settings.json"), mail: runtime.Mail);
                await poller.RunAsync(new DateTime(2026, 12, 5));
                File.WriteAllText(Path.Combine(inbox, "week2.txt"), text + "（再次提醒）");   // the weekly reminder, sent again with one more word
                var second = await poller.RunAsync(new DateTime(2026, 12, 6));
                var pending = runtime.Gate.Pending();
                var rows = runtime.Mail.OfRead(second.Mail!.ReadId);
                Console.WriteLine($"      cards {pending.Count}; second read: cards {second.Mail.Cards}, row skip {rows.FirstOrDefault()?.SkipReason}");
                return pending.Count == 1 && second.Mail.Cards == 0 && rows.Count == 1
                       && rows[0] is { SkipReason: "duplicate" } && rows[0].ProposalId == pending[0].Id;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("mail F11: month names (English, Malay), a written Chinese year, am/pm times; the first date not before the sent day", () =>
        {
            var k = new InfoKeywords();
            var sent = new DateTime(2026, 12, 4);
            string? D(string s) => k.FindDate(s, sent)?.ToString("yyyy-MM-dd");
            string T(string s) => k.FindTime(s) is { } t ? t.Start + "-" + t.End : "none";
            var dates = new (string Text, string? Want)[]
            {
                ("Exam on 11 December 2026", "2026-12-11"), ("due 11th Dec", "2026-12-11"), ("December 11, 2026 at DK A", "2026-12-11"),
                ("Peperiksaan pada 11 Disember 2026", "2026-12-11"), ("2027 年 4 月 6 日开学", "2027-04-06"), ("Tarikh: 3 Januari", "2027-01-03"),
                ("Ogos 5", "2027-08-05"), ("you may 12 times", null), ("12 mac", null), ("12 Mac 2027", "2027-03-12"),
                ("12/12 and 9.00", null), ("December 2026 semester", null),
                ("根据 2026-11-20 的公告，考试改到 2026-12-15", "2026-12-15"), ("2026-11-20 与 2026-11-25", "2026-11-20"),
            };
            var times = new (string Text, string Want)[]
            {
                ("Time: 9.00 am - 11.00 am", "09:00-11:00"), ("from 2 to 4pm", "14:00-16:00"), ("9 am hingga 11 am", "09:00-11:00"),
                ("starts 9 am", "09:00-10:00"), ("at 2pm", "14:00-15:00"), ("version 9.00", "none"), ("Masa: 2.30 pm", "14:30-15:30"),
                ("09:00 - 11:00", "09:00-11:00"),
            };
            var wrong = dates.Where(c => D(c.Text) != c.Want).Select(c => $"{c.Text} -> {D(c.Text) ?? "null"}")
                .Concat(times.Where(c => T(c.Text) != c.Want).Select(c => $"{c.Text} -> {T(c.Text)}")).ToList();
            if (wrong.Count > 0) Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            var ranges = InfoKeywords.IsRange("9.00 am - 11.00 am") && !InfoKeywords.IsRange("at 2pm");
            return Task.FromResult(wrong.Count == 0 && ranges);
        });

        await Check("mail F12: Thunderbird mail over 14 days old and any mail whose date has passed get no card; both are logged", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailf12-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var today = new DateTime(2026, 12, 6);
                var items = new[]
                {
                    new FetchedItem("email", "tb", "作业截止通知 A", "作业截止 2026-12-20 23:59", Key: "a", When: today.AddDays(-20), Mailbox: "m", Folder: "INBOX"),
                    new FetchedItem("email", "tb", "作业截止通知 B", "作业截止 2026-12-20 23:59", Key: "b", When: today.AddDays(-3), Mailbox: "m", Folder: "INBOX"),
                    new FetchedItem("email", "tb", "作业截止通知 C", "作业截止 2026-12-01 23:59", Key: "c", When: today.AddDays(-3), Mailbox: "m", Folder: "INBOX"),
                    new FetchedItem("email", "folder", "作业截止通知 D", "作业截止 2026-12-21 23:59", Key: "d", When: today.AddDays(-30)),
                };
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, new IInfoSource[] { new FixedSource(items) },
                    Path.Combine(own, "state", "settings.json"), mail: runtime.Mail);
                var result = await poller.RunAsync(today);
                var rows = runtime.Mail.OfRead(result.Mail!.ReadId).ToDictionary(r => r.Subject[^1..], r => r.SkipReason ?? "card");
                Console.WriteLine($"      cards {result.Mail.Cards}; " + string.Join(", ", rows.OrderBy(r => r.Key).Select(r => r.Key + "=" + r.Value)));
                return result.Mail.Cards == 2 && rows["A"] == "old" && rows["B"] == "card" && rows["C"] == "past" && rows["D"] == "card";
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("mail F14: a base64 or quoted-printable part is read in the character set it names (GBK, Big5, Latin-1)", () =>
        {
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            string Eml(string charset, string transfer, string body) =>
                $"From: a@example.edu\r\nSubject: t\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset=\"{charset}\"\r\nContent-Transfer-Encoding: {transfer}\r\n\r\n{body}";
            string B64(string text, string charset) => Convert.ToBase64String(System.Text.Encoding.GetEncoding(charset).GetBytes(text));
            var gbk = MailMessageParser.Parse(Eml("gbk", "base64", B64("期中考试在周五", "gbk"))).Body;
            var big5 = MailMessageParser.Parse(Eml("big5", "base64", B64("期中考試在週五", "big5"))).Body;
            var latin = MailMessageParser.Parse(Eml("iso-8859-1", "quoted-printable", "Caf=E9 at 3pm")).Body;
            var unknown = MailMessageParser.Parse(Eml("x-made-up", "base64", B64("plain words", "utf-8"))).Body;
            Console.WriteLine($"      gbk '{gbk.Trim()}', big5 '{big5.Trim()}', latin '{latin.Trim()}', unknown '{unknown.Trim()}'");
            return Task.FromResult(gbk.Contains("期中考试在周五") && big5.Contains("期中考試在週五") && latin.Contains("Café") && unknown.Contains("plain words"));
        });

        await Check("tools (design 12, F15): task.add and plan.add refuse a deadline the app cannot read; readable ones and none still stage", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "duef15-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var bad = await rt.Tools.InvokeAsync("task.add", new Dictionary<string, string> { ["title"] = "f15 a", ["due"] = "end of the semester-ish" });
                var badPlan = await rt.Tools.InvokeAsync("plan.add", new Dictionary<string, string> { ["title"] = "f15 b", ["level"] = "mid", ["due"] = "sometime soon" });
                var good = await rt.Tools.InvokeAsync("task.add", new Dictionary<string, string> { ["title"] = "f15 c", ["due"] = "2026-12-18 17:00" });
                var none = await rt.Tools.InvokeAsync("task.add", new Dictionary<string, string> { ["title"] = "f15 d" });
                var words = await rt.Tools.InvokeAsync("task.add", new Dictionary<string, string> { ["title"] = "f15 e", ["due"] = "周五前" });
                Console.WriteLine($"      unreadable task {bad.Ok}, plan {badPlan.Ok}; dated {good.Ok}, none {none.Ok}, words {words.Ok}; staged {rt.Gate.Pending().Count}");
                return !bad.Ok && !badPlan.Ok && good.Ok && none.Ok && words.Ok && rt.Gate.Pending().Count == 3;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}

internal sealed class FixedSource(IReadOnlyList<CogniCustos.Core.FetchedItem> items) : CogniCustos.Core.IInfoSource
{
    public string Kind => "email";
    public Task<IReadOnlyList<CogniCustos.Core.FetchedItem>> FetchAsync(CancellationToken ct) => Task.FromResult(items);
}
