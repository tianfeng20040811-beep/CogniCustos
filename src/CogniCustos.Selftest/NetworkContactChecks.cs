using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 45, 1-7 C: the times Settings › 离线与网络 shows. Only the minute; at most one write a minute for each place; a file that
/// cannot be read counts as empty; a data folder taken away is not made again; each kind of request stamps its own place before it
/// goes. Nothing leaves this computer: the requests go to message handlers in this process, or to 127.0.0.1.
/// </summary>
internal static partial class Program
{
    private static async Task NetworkContactChecksAsync()
    {
        await Check("network contacts 1-7 C: a contact keeps its minute only, in network-last.json; a new start reads it back", () =>
            InContactsHome("keep", (path, clock) =>
            {
                clock(new DateTime(2026, 12, 18, 9, 41, 37));
                NetworkContacts.Touch(NetworkContacts.Cloud);
                var minute = NetworkContacts.Last(NetworkContacts.Cloud) == new DateTime(2026, 12, 18, 9, 41, 0);
                var text = File.Exists(path) ? File.ReadAllText(path) : "";
                using var doc = JsonDocument.Parse(text.Length > 0 ? text : "{}");
                var written = doc.RootElement.TryGetProperty("cloud", out var cloud) && cloud.GetString() == "2026-12-18T09:41"
                              && doc.RootElement.EnumerateObject().Count() == 1;
                NetworkContacts.Configure(path); // the next start
                var readBack = NetworkContacts.Last(NetworkContacts.Cloud) == new DateTime(2026, 12, 18, 9, 41, 0)
                               && NetworkContacts.Last(NetworkContacts.Portal) is null;
                if (!(minute && written && readBack)) Console.WriteLine($"        minute {minute}, written {written} ({text}), read back {readBack}");
                return minute && written && readBack;
            }));

        await Check("network contacts 1-7 C: one write a minute for each place; another place in the same minute is written beside it", () =>
            InContactsHome("minute", (path, clock) =>
            {
                clock(new DateTime(2026, 12, 18, 10, 0, 5));
                NetworkContacts.Touch(NetworkContacts.Portal);
                var first = File.Exists(path);
                File.Delete(path);
                clock(new DateTime(2026, 12, 18, 10, 0, 50));
                NetworkContacts.Touch(NetworkContacts.Portal);
                var sameMinuteNotWritten = !File.Exists(path);
                clock(new DateTime(2026, 12, 18, 10, 1, 2));
                NetworkContacts.Touch(NetworkContacts.Portal);
                clock(new DateTime(2026, 12, 18, 10, 1, 30));
                NetworkContacts.Touch(NetworkContacts.Web);
                using var doc = JsonDocument.Parse(File.Exists(path) ? File.ReadAllText(path) : "{}");
                var both = doc.RootElement.TryGetProperty("portal", out var portal) && portal.GetString() == "2026-12-18T10:01"
                           && doc.RootElement.TryGetProperty("web", out var web) && web.GetString() == "2026-12-18T10:01";
                if (!(first && sameMinuteNotWritten && both)) Console.WriteLine($"        first {first}, same minute not written {sameMinuteNotWritten}, both {both}");
                return first && sameMinuteNotWritten && both;
            }));

        await Check("network contacts 1-7 C: a file that cannot be read counts as empty and is written over; a folder taken away is not made again", () =>
            InContactsHome("bad", (path, clock) =>
            {
                clock(new DateTime(2026, 12, 18, 11, 15, 0));
                File.WriteAllText(path, "{ not json");
                NetworkContacts.Configure(path);
                var empty = NetworkContacts.Places.All(p => NetworkContacts.Last(p) is null);
                NetworkContacts.Touch(NetworkContacts.Update);
                using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
                    empty &= doc.RootElement.TryGetProperty("update", out var update) && update.GetString() == "2026-12-18T11:15";

                var folder = Path.GetDirectoryName(path)!;
                Directory.Delete(folder, true);
                clock(new DateTime(2026, 12, 18, 11, 16, 0));
                NetworkContacts.Touch(NetworkContacts.Mail);
                var notMade = !Directory.Exists(folder) && NetworkContacts.Last(NetworkContacts.Mail) == new DateTime(2026, 12, 18, 11, 16, 0);

                NetworkContacts.Configure(null);
                NetworkContacts.Touch(NetworkContacts.SignIn);
                var memoryOnly = NetworkContacts.Last(NetworkContacts.SignIn) is not null && !Directory.Exists(folder);
                if (!(empty && notMade && memoryOnly)) Console.WriteLine($"        empty then written {empty}, folder not made {notMade}, memory only {memoryOnly}");
                return empty && notMade && memoryOnly;
            }));

        await Check("connections (12-24): each one is noted with its host, time, size and how it ended, over a restart; never a path, a cookie or what came; this computer is left out", async () =>
        {
            var (wasContacts, wasClock) = (NetworkContacts.FilePath, NetworkContacts.Clock);
            var own = Path.Combine(AppContext.BaseDirectory, "connections-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(own);
            var path = Path.Combine(own, ConnectionLog.FileName);
            var now = new DateTime(2026, 12, 24, 4, 0, 0);
            var problems = new List<string>();
            void Expect(string what, params string[] rows)
            {
                var got = ConnectionLog.Recent(50).Select(r => $"{r.At:HH:mm} {r.Place} {r.Host} x{r.Times} {r.Bytes?.ToString() ?? "?"} -{r.Failed}").ToList();
                if (!got.SequenceEqual(rows)) problems.Add(what + ": " + string.Join(" | ", got));
            }

            try
            {
                NetworkContacts.Clock = () => now;
                ConnectionLog.Configure(path);
                var page = "<html><body>SECRET-WORDS " + new string('x', 5000) + "</body></html>";
                HttpMessageHandler Gives(string body, HttpStatusCode code = HttpStatusCode.OK, string? movedTo = null) => new AnswerHandler(_ => new HttpResponseMessage(code)
                {
                    Content = new StringContent(body, System.Text.Encoding.UTF8, "text/html"),
                    RequestMessage = movedTo is null ? null : new HttpRequestMessage(HttpMethod.Get, movedTo),
                });
                var size = page.Length;

                // the portal read page by page is one row; an error answered is one that did not work
                await new PortalFetcher(Gives(page)).GetAsync(new Uri("https://portal.example.edu/secret-path?id=7"), "session=SECRET-COOKIE");
                now = now.AddMinutes(3);
                var read = await new PortalFetcher(Gives(page)).GetAsync(new Uri("https://portal.example.edu/two"), null);
                if (!System.Text.Encoding.UTF8.GetString(read.Bytes).Contains("SECRET-WORDS")) problems.Add("the page did not come through the counter whole");
                now = now.AddMinutes(3);
                await new PortalFetcher(Gives("", HttpStatusCode.NotFound)).GetAsync(new Uri("https://portal.example.edu/three"), null);
                Expect("the portal", $"04:06 portal portal.example.edu x3 {2 * size} -1");

                // later, a web page, one that cannot be reached, this computer, and a file passed on to another host and broken off
                now = now.AddMinutes(20);
                var web = await new HttpWebFetcher(Gives(page)).GetAsync(new Uri("https://news.example.edu/a"), null);
                if (!web.Text.Contains("SECRET-WORDS")) problems.Add("the web page did not come through the counter");
                try { await new HttpWebFetcher(new AnswerHandler(_ => throw new HttpRequestException("no such host"))).GetAsync(new Uri("https://gone.example.edu/a"), null); } catch (HttpRequestException) { }
                await new HttpWebFetcher(Gives(page)).GetAsync(new Uri("http://127.0.0.1:9/a"), null);
                using (var http = new HttpClient(NetworkContacts.Counting(NetworkContacts.Download, Gives(page, movedTo: "https://files.example.org/x"))))
                using (var answer = await http.GetAsync("https://models.example.edu/x", HttpCompletionOption.ResponseHeadersRead))
                {
                    if (answer.Content.Headers.ContentLength != size || answer.Content.Headers.ContentType?.MediaType != "text/html") problems.Add("the answer lost its headers");
                    await (await answer.Content.ReadAsStreamAsync()).ReadExactlyAsync(new byte[100]);
                }

                string[] all =
                [
                    "04:26 download models.example.edu → files.example.org x1 100 -1", "04:26 web gone.example.edu x1 0 -1", $"04:26 web news.example.edu x1 {size} -0",
                    $"04:06 portal portal.example.edu x3 {2 * size} -1",
                ];
                Expect("the others", all);

                // the program is closed in the middle of one, and the last line is cut off: the next start shows it as not ended
                now = now.AddMinutes(30);
                var open = ConnectionLog.Begin(NetworkContacts.Mail, "imap.example.edu");
                Expect("under way", ["04:56 mail imap.example.edu x1 ? -0", .. all]);
                File.AppendAllText(path, "{\"id\":\"cut");
                var kept = File.ReadAllText(path);
                if (new[] { "SECRET", "secret-path", "/two", "127.0.0.1", "id=7" }.FirstOrDefault(w => kept.Contains(w)) is { } told) problems.Add("the file says " + told);
                ConnectionLog.Configure(path);
                Expect("after a restart", ["04:56 mail imap.example.edu x1 ? -1", .. all]);

                // only the newest thousand stay
                File.WriteAllLines(path, Enumerable.Range(0, 2100).Select(i => $"{{\"id\":\"n{i}\",\"at\":\"2026-12-23T00:00:00+08:00\",\"place\":\"web\",\"host\":\"h{i}.example.edu\"}}"));
                ConnectionLog.Configure(path);
                var lines = File.ReadAllLines(path);
                if (lines.Length != ConnectionLog.Keep || !lines[^1].Contains("h2099.") || ConnectionLog.Recent(5000).Count != ConnectionLog.Keep) problems.Add($"{lines.Length} lines kept");

                Directory.Delete(own, true);
                using (ConnectionLog.Begin(NetworkContacts.Web, "late.example.edu")) { }
                if (Directory.Exists(own)) problems.Add("a data folder that was taken away was made again");
            }
            finally
            {
                NetworkContacts.Clock = wasClock;
                ConnectionLog.Configure(wasContacts is null ? null : Path.Combine(Path.GetDirectoryName(wasContacts)!, ConnectionLog.FileName));
                try { Directory.Delete(own, true); } catch { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("network contacts 1-7 C: Ollama, the portal, web pages, downloads and a pull stamp their own place before the request goes", async () =>
        {
            var wasPath = NetworkContacts.FilePath;
            var wasClock = NetworkContacts.Clock;
            var own = Path.Combine(AppContext.BaseDirectory, "net-kinds-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                NetworkContacts.Configure(null);
                NetworkContacts.Clock = () => new DateTime(2026, 12, 18, 12, 30, 0);
                var seen = new List<string>();
                var stampedFirst = true;
                // each request records which places were stamped when it reached the handler, then gets a 404
                HttpMessageHandler Fake(string place) => new AnswerHandler(_ =>
                {
                    seen.Add(place);
                    stampedFirst &= NetworkContacts.Last(place) is not null;
                    return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
                });

                // what each request comes to does not matter here, only that its place was stamped before it went
                static async Task Quietly(Func<Task> call)
                {
                    try { await call(); } catch (Exception) { }
                }

                var ollama = new OllamaModelProvider("http://127.0.0.1:9", "made-up", handler: Fake(NetworkContacts.Ollama));
                await Quietly(() => Task.FromResult(ollama.IsAvailable));
                await Quietly(() => new PortalFetcher(Fake(NetworkContacts.Portal)).GetAsync(new Uri("https://portal.example.edu/a"), null));
                await Quietly(() => new HttpWebFetcher(Fake(NetworkContacts.Web)).GetAsync(new Uri("https://news.example.edu/b"), null));
                await Quietly(() => new BuiltInModelInstaller(own, LocalModelCatalog.Default, handler: Fake(NetworkContacts.Download)).InstallAsync());
                var others = NetworkContacts.Places.Where(p => p is not (NetworkContacts.Ollama or NetworkContacts.Portal or NetworkContacts.Web
                    or NetworkContacts.Download)).All(p => NetworkContacts.Last(p) is null);
                NetworkContacts.Configure(null);
                await Quietly(() => OllamaPull.PullAsync("http://127.0.0.1:9", "made-up", null, CancellationToken.None, Fake(NetworkContacts.Download)));
                var pulled = NetworkContacts.Last(NetworkContacts.Download) is not null && NetworkContacts.Last(NetworkContacts.Ollama) is null;
                var all = seen.Distinct().Count() == 4;
                if (!(stampedFirst && others && pulled && all))
                    Console.WriteLine($"        stamped first {stampedFirst}, others untouched {others}, pull is a download {pulled}, reached {string.Join(",", seen)}");
                return stampedFirst && others && pulled && all;
            }
            finally
            {
                NetworkContacts.Clock = wasClock;
                NetworkContacts.Configure(wasPath);
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("network contacts 1-7 C: a mail account's 测试 and a cloud account stamp mail and cloud (127.0.0.1 only)", async () =>
        {
            var wasPath = NetworkContacts.FilePath;
            var wasClock = NetworkContacts.Clock;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            var own = Path.Combine(AppContext.BaseDirectory, "net-mail-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                NetworkContacts.Configure(null);
                NetworkContacts.Clock = () => new DateTime(2026, 12, 18, 13, 5, 0);
                ConnectionLog.Configure(null);
                ConnectionLog.HereToo = true;
                // design 44, R12: the test really signs in, to a made-up server
                using var server = new FakeImapServer("student@example.edu", "made-up-net");
                var accounts = new EmailAccountsService(Path.Combine(own, "settings.json"))
                {
                    Connector = new CogniCustos.Adapters.MailKitImapConnector((_, _, _, _) => true),
                };
                accounts.Add("student@example.edu", "127.0.0.1", server.Port, "made-up-net", 7, false);
                var mail = await accounts.TestAsync(accounts.Accounts[0]);
                var mailStamped = mail.Trouble == MailTrouble.None && NetworkContacts.Last(NetworkContacts.Mail) == new DateTime(2026, 12, 18, 13, 5, 0);
                listener.Start();
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();

                // a port nobody listens on: the request fails, and its time is still kept
                var cloud = await new OpenAiCompatibleProvider($"http://127.0.0.1:{port}/v1", "made-up", "made-up-key").TestAsync();
                var cloudStamped = !cloud.Ok && NetworkContacts.Last(NetworkContacts.Cloud) == new DateTime(2026, 12, 18, 13, 5, 0);
                // each in the list of connections: what the mail server sent was counted, the cloud that is not there did not work
                var noted = ConnectionLog.Recent(5);
                var listed = noted is [{ Place: NetworkContacts.Cloud, Failed: > 0, Bytes: 0 }, { Place: NetworkContacts.Mail, Host: "127.0.0.1", Failed: 0, Bytes: > 50 }];
                if (!listed) Console.WriteLine("        listed: " + string.Join(" | ", noted));
                mailStamped &= listed;
                if (!(mailStamped && cloudStamped)) Console.WriteLine($"        mail {mail.Trouble}/{mailStamped}, cloud stamped {cloudStamped}");
                return mailStamped && cloudStamped;
            }
            finally
            {
                ConnectionLog.HereToo = false;
                ConnectionLog.Configure(wasPath is null ? null : Path.Combine(Path.GetDirectoryName(wasPath)!, ConnectionLog.FileName));
                try { listener.Stop(); } catch { }
                try { Directory.Delete(own, true); } catch { }
                NetworkContacts.Clock = wasClock;
                NetworkContacts.Configure(wasPath);
            }
        });
    }

    /// <summary>A data state folder of its own for one check; the recorder's path and clock are put back afterwards.</summary>
    private static Task<bool> InContactsHome(string tag, Func<string, Action<DateTime>, bool> body)
    {
        var own = Path.Combine(AppContext.BaseDirectory, "net-" + tag + "-" + Guid.NewGuid().ToString("N")[..6]);
        var path = Path.Combine(own, "state", NetworkContacts.FileName);
        var wasPath = NetworkContacts.FilePath;
        var wasClock = NetworkContacts.Clock;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            NetworkContacts.Configure(path);
            var now = DateTime.Now;
            NetworkContacts.Clock = () => now;
            return Task.FromResult(body(path, at => now = at));
        }
        finally
        {
            NetworkContacts.Clock = wasClock;
            NetworkContacts.Configure(wasPath);
            try { Directory.Delete(own, true); } catch { }
        }
    }

    /// <summary>A message handler that answers in this process; nothing is sent anywhere.</summary>
    private sealed class AnswerHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
