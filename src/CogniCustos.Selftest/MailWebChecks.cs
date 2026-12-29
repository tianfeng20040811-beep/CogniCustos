using System.Net;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Review 12-24 of mail and web reading: the recheck's number is kept, texts that are not UTF-8, the same page's card once.</summary>
internal static partial class Program
{
    /// <summary>A page whose text the test changes between reads; slow, so that two reads overlap.</summary>
    private sealed class ChangingPage : IWebFetcher
    {
        public string Html = string.Empty;
        public int Reads;

        public async Task<WebPage> GetAsync(Uri url, string? cookieHeader, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Reads);
            await Task.Delay(60, ct);
            return new WebPage(url.ToString(), url.Host, 200, "text/html", HttpWebFetcher.TitleOf(Html), HttpWebFetcher.ReadableText(Html), WebVerdict.Read, string.Empty);
        }
    }

    private sealed class RawBytesHandler(byte[] body, string contentType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new ByteArrayContent(body);
            content.Headers.TryAddWithoutValidation("Content-Type", contentType);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content, RequestMessage = request });
        }
    }

    private static async Task MailWebChecksAsync()
    {
        await Check("mail web (12-24): the mail record keeps how many mails were judged again, so the line under To confirm can say it", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailweb-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var today = new DateTime(2026, 12, 6);
                var source = new MadeUpMail([
                    new FetchedItem("email", "made-up", "Lab group photo", "See you all next week.", Key: "w-1", When: today.AddDays(-2)),
                    new FetchedItem("email", "made-up", "Library hours", "Open until ten.", Key: "w-2", When: today.AddDays(-3)),
                ]);
                await rt.Poller.RunSourcesAsync([source], today);
                var first = rt.Mail.LastFinished();
                await rt.Poller.RunSourcesAsync([source], today, recheckRecent: true);
                var again = rt.Mail.LastFinished();
                await rt.Poller.RunSourcesAsync([source], today);
                var plain = rt.Mail.LastFinished();
                Console.WriteLine($"      first {first?.NewMails}/{first?.Rechecked}, again {again?.NewMails}/{again?.Rechecked}, plain {plain?.NewMails}/{plain?.Rechecked}");
                return first is { NewMails: 2, Rechecked: 0 } && again is { NewMails: 0, Rechecked: 2 } && plain is { NewMails: 0, Rechecked: 0 }
                       && rt.Mail.OfRead(again.ReadId).Count == 2;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("mail web (12-24): mails, text files and pages that are not UTF-8 are read as they were written", async () =>
        {
            var gbk = TextBytes.Known("gb2312")!;
            const string body = "期中考试改到周五上午九点，地点在三号楼。";
            var problems = new List<string>();
            void Same(string what, string got, string want)
            {
                if (!got.Contains(want, StringComparison.Ordinal)) problems.Add($"{what}: '{got.Trim()}'");
            }

            Same("utf-8", TextBytes.Decode(Encoding.UTF8.GetBytes(body)), body);
            Same("utf-8 named gbk", TextBytes.Decode(Encoding.UTF8.GetBytes(body), "gbk"), body);
            Same("gbk named", TextBytes.Decode(gbk.GetBytes(body), "gb2312"), body);
            Same("gbk not named", TextBytes.Decode(gbk.GetBytes(body)), body);
            Same("big5", TextBytes.Decode(TextBytes.Known("big5")!.GetBytes("期中考試改到週五"), "big5"), "期中考試改到週五");
            Same("utf-16", TextBytes.Decode([0xFF, 0xFE, .. Encoding.Unicode.GetBytes(body)]), body);
            Same("cut in half", TextBytes.Decode(Encoding.UTF8.GetBytes(body)[..^1]), body[..^1]);
            Same("unknown name", TextBytes.Decode(Encoding.UTF8.GetBytes(body), "x-made-up"), body);
            var jp = TextBytes.Known("iso-2022-jp")!;
            Same("ascii bytes, another set", TextBytes.Decode(jp.GetBytes("試験は金曜日"), "iso-2022-jp"), "試験は金曜日");

            foreach (var set in new[] { "utf-16", "gbk" })
            {
                // the mail itself is ASCII; only its base64 part is in the set it names
                var part = Convert.ToBase64String((set == "gbk" ? gbk : Encoding.Unicode).GetBytes(body));
                var eml = $"From: a@example.edu\nSubject: x\nContent-Type: text/plain; charset={set}\nContent-Transfer-Encoding: base64\n\n{part}\n";
                Same("base64 " + set, MailMessageParser.Parse(TextBytes.Decode(Encoding.ASCII.GetBytes(eml))).Body, body);
            }
            Same("utf-7 named", TextBytes.Decode(Encoding.UTF8.GetBytes(body), "utf-7"), body);

            var own = Path.Combine(AppContext.BaseDirectory, "bytes-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            try
            {
                string Eml(string charset, string id) => $"From: Course Office <office@example.edu>\r\nSubject: =?utf-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes("考试"))}?=\r\n"
                    + $"Message-ID: <{id}@example.edu>\r\nDate: Wed, 02 Dec 2026 10:00:00 +0800\r\nMIME-Version: 1.0\r\nContent-Type: text/plain; charset={charset}\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{body}\r\n";
                File.WriteAllBytes(Path.Combine(own, "a.eml"), gbk.GetBytes(Eml("gb2312", "a")));
                File.WriteAllBytes(Path.Combine(own, "b.eml"), Encoding.UTF8.GetBytes(Eml("utf-8", "b")));
                File.WriteAllBytes(Path.Combine(own, "c.txt"), gbk.GetBytes("通知\r\n" + body));
                foreach (var item in await new InboxInfoSource(own).FetchAsync(CancellationToken.None)) Same("folder " + Path.GetFileName(item.Url), item.Text, body);

                // one mailbox file with mails in both character sets
                var box = Path.Combine(own, "INBOX");
                using (var file = File.Create(box))
                    foreach (var (set, charset, id) in new[] { (gbk, "gb2312", "m1"), (Encoding.UTF8, "utf-8", "m2") })
                    {
                        file.Write(Encoding.ASCII.GetBytes("From - Wed Dec 02 10:00:00 2026\r\n"));
                        file.Write(set.GetBytes(Eml(charset, id)));
                        file.Write("\r\n"u8);
                    }
                var recent = ThunderbirdMail.ReadRecentParsed(box, 20, out _);
                var listed = ThunderbirdMail.ReadListedParsed(box, s => s.Address == "office@example.edu", null, out _);
                if (recent.Count != 2 || listed.Count != 2) problems.Add($"mailbox: {recent.Count} and {listed.Count} mails");
                foreach (var mail in recent.Concat(listed)) Same("mailbox " + mail.MessageId, mail.Subject + mail.Body, body);
            }
            finally
            {
                try { Directory.Delete(own, true); } catch { }
            }

            // a page in GBK: named by the header, by the page itself, and a page in UTF-8 that names nothing
            const string page = "<html><head><title>教务通知</title></head><body>期中考试改到周五上午九点，地点在三号楼，请同学们带好学生证并提前十五分钟到场，迟到不得入场。</body></html>";
            foreach (var (bytes, type, what) in new[]
                     {
                         (gbk.GetBytes(page), "text/html; charset=gb2312", "header"),
                         (gbk.GetBytes(page.Replace("<head>", "<head><meta charset=\"gbk\">")), "text/html", "meta"),
                         (Encoding.UTF8.GetBytes(page), "text/html", "utf-8"),
                     })
            {
                var read = await new WebReader(new HttpWebFetcher(new RawBytesHandler(bytes, type)), () => ["test.example"]).ReadAsync("https://test.example/n");
                Same("page " + what, read.Title + read.Text, "教务通知");
                Same("page " + what, read.Text, "期中考试改到周五上午九点");
            }
            Same("portal", new PortalResponse("https://test.example/n", "test.example", 200, "text/html; charset=gb2312", null, gbk.GetBytes(page), WebVerdict.Read, "").Text, "期中考试改到周五上午九点");

            foreach (var problem in problems) Console.WriteLine("      " + problem);
            return problems.Count == 0;
        });

        await Check("mail web (12-24): a web page makes the same card once: not after a changed counter, not after 忽略, not when two reads overlap; a new date makes a new one", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "webonce-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.WebSources.Add("https://test.example/notices");
                rt.WebSources.Allow("test.example");
                var page = new ChangingPage();
                rt.WebFetcher = page;
                string Notice(int days, int visitors) => "<html><title>Notices</title><body>Final exam: deadline " + DateTime.Today.AddDays(days).ToString("yyyy-MM-dd")
                                                         + ", place A301. Bring your student card with you. Visitors: " + visitors + "</body></html>";
                page.Html = Notice(20, 1);
                await Task.WhenAll(rt.RunWebFetchAsync(), rt.RunWebFetchAsync());
                var together = rt.Gate.Pending().Count;
                page.Html = Notice(20, 2);
                await rt.RunWebFetchAsync();
                var counter = rt.Gate.Pending().Count;
                rt.Gate.Reject(rt.Gate.Pending()[0].Id);
                page.Html = Notice(20, 3);
                await rt.RunWebFetchAsync();
                var ignored = rt.Gate.Pending().Count;
                page.Html = Notice(21, 4);
                await rt.RunWebFetchAsync();
                var moved = rt.Gate.Pending().Count;
                Console.WriteLine($"      reads {page.Reads}; cards: two at once {together}, counter {counter}, after ignoring {ignored}, another date {moved}");
                return page.Reads == 5 && together == 1 && counter == 1 && ignored == 0 && moved == 1;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("mail web (12-24): taking a domain back really stops it, also when a parent domain allowed it", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "revoke-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.WebSources.Allow("example.edu");
                rt.WebSources.Allow("other.example");
                var before = rt.WebSources.IsAllowed("https://news.example.edu/n");
                rt.WebSources.Revoke("news.example.edu");
                return Task.FromResult(before && !rt.WebSources.IsAllowed("https://news.example.edu/n") && rt.WebSources.IsAllowed("https://other.example/n"));
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
