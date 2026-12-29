using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 44, step A: mail read from an account without Thunderbird. Everything goes to <see cref="FakeImapServer"/> on 127.0.0.1 with
/// made-up mails, through the real MailKit session; no mailbox of anybody's is ever connected to.
/// </summary>
internal static partial class Program
{
    private const string ImapUser = "student.imap@student.example.edu";
    private const string ImapPass = "made-up-app-pass";

    private static byte[] ImapPdf(int size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        "%PDF-1.4\n"u8.CopyTo(bytes);
        return bytes;
    }

    private static byte[] ImapMail(string id, string subject, string body, DateTimeOffset sent, string from = "ABC123 Lecturer <lecturer@cs.example.edu>",
        params (string Name, byte[] Bytes)[] files)
    {
        static string B64(byte[] bytes) => string.Concat(Convert.ToBase64String(bytes).Chunk(76).Select(c => new string(c) + "\n"));
        static string Word(string text) => text.All(c => c < 128) ? text : "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text)) + "?=";
        var head = $"Received: from mx.example.edu by mail.example.edu; {sent:r}\nMessage-ID: <{id}>\nDate: {sent.ToString("ddd, dd MMM yyyy HH:mm:ss zz00", System.Globalization.CultureInfo.InvariantCulture)}\nFrom: {from}\nTo: {ImapUser}\nSubject: {Word(subject)}\nMIME-Version: 1.0\n";
        var text = "Content-Type: text/plain; charset=utf-8\nContent-Transfer-Encoding: base64\n\n" + B64(Encoding.UTF8.GetBytes(body));
        if (files.Length == 0) return Encoding.UTF8.GetBytes((head + text).Replace("\n", "\r\n"));
        var html = "Content-Type: text/html; charset=utf-8\nContent-Transfer-Encoding: base64\n\n"
                   + B64(Encoding.UTF8.GetBytes("<html><body><p>" + body + "</p><p>" + MkFiller + "</p><p>Please <span style=\"color:red\">bring your student card with you</span>.</p><p>" + MkFiller + "</p></body></html>"));
        var all = new StringBuilder(head).Append("Content-Type: multipart/mixed; boundary=\"=_o\"\n\n--=_o\nContent-Type: multipart/alternative; boundary=\"=_i\"\n\n--=_i\n")
            .Append(text).Append("--=_i\n").Append(html).Append("--=_i--\n");
        foreach (var (name, bytes) in files)
            all.Append("--=_o\nContent-Type: application/octet-stream\nContent-Disposition: attachment; filename*=utf-8''").Append(Uri.EscapeDataString(name))
                .Append("\nContent-Transfer-Encoding: base64\n\n").Append(B64(bytes));
        return Encoding.UTF8.GetBytes(all.Append("--=_o--\n").ToString().Replace("\n", "\r\n"));
    }

    private static FakeImapMail ImapArrived(uint uid, byte[] raw, DateTimeOffset at) => new(uid, raw, at);

    /// <summary>A runtime in a folder of its own, reading from the made-up server; the folder is deleted afterwards.</summary>
    private static async Task<bool> WithImap(FakeImapServer server, Func<CogniCustosRuntime, string, Task<bool>> body, bool add = true, bool trusted = true)
    {
        var own = Path.Combine(AppContext.BaseDirectory, "imap-" + Guid.NewGuid().ToString("N")[..6]);
        var was = SecretBox.Protector;
        var contacts = NetworkContacts.FilePath;
        try
        {
            SecretBox.Protector = new FlipProtector();
            var rt = CogniCustosRuntime.Create(own);
            SettingsStore.Update(rt.SettingsPath, s => s with { UseThunderbird = false });
            // the made-up server's certificate is the only one accepted beside a good one; "not trusted" is the program's own check
            rt.UseMailAccounts(trusted
                ? new MailKitImapConnector((_, certificate, _, _) => certificate?.GetCertHashString() == server.Certificate.GetCertHashString())
                : new MailKitImapConnector());
            if (add && rt.EmailAccounts.Add(ImapUser, "127.0.0.1", server.Port, ImapPass, 7, false) is { Ok: false } refused)
                throw new InvalidOperationException(refused.Message);
            return await body(rt, own);
        }
        finally
        {
            SecretBox.Protector = was;
            NetworkContacts.Configure(contacts);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(own, true); } catch { }
            try { if (Directory.Exists(own + "-eml")) Directory.Delete(own + "-eml", true); } catch { }
        }
    }

    private static async Task ImapChecks()
    {
        var now = DateTimeOffset.Now;
        var due = DateTime.Today.AddDays(6);
        string Due(int plus = 0) => due.AddDays(plus).ToString("yyyy-MM-dd");
        byte[] Assignment(string id, int plus = 0) => ImapMail(id, "ABC123 作业一截止", $"各位同学：作业一请在 {Due(plus)} 23:59 前提交。", now.AddHours(-2));

        await Check("imap (design 44 A): a mail read from an account makes its card, the box is only looked at, and the same mail from a folder counts once", async () =>
        {
            var raw = Assignment("hw-1@cs.example.edu");
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(11, raw, now.AddHours(-2)),
                ImapArrived(12, ImapMail("news-1@shop.example.com", "Weekend sale", "Everything 50% off, unsubscribe here.", now.AddHours(-1), "Shop <news@shop.example.com>"), now.AddHours(-1)));
            return await WithImap(server, async (rt, own) =>
            {
                // the same mail as an .eml first: the account's copy is then known, and only its head is fetched
                var folder = own + "-eml"; // outside the data folder: one inside it is refused
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "one.eml"), raw);
                rt.SetMailFolder(folder);
                var first = await rt.RunMailReadAsync();
                var pending = rt.Gate.Pending();
                var facts = rt.Mail.ByKey("mail:news-1@shop.example.com");
                var wholeAsked = server.Commands.Count(c => c.Contains("BODY.PEEK[]"));
                var second = await rt.RunMailReadAsync();
                var signOut = server.Commands.Last() == "LOGOUT";
                var onlyLooked = server.Commands.All(c => !c.StartsWith("SELECT") && !c.Contains("STORE") && !c.Contains("COPY") && !c.Contains("MOVE")
                    && !c.Contains("EXPUNGE") && !c.Contains("APPEND") && !(c.Contains("BODY[") && !c.Contains("BODY.PEEK["))) && server.Inbox.All(m => !m.Seen);
                Console.WriteLine($"      first: new {first.NewMails}, read before {first.AlreadyRead}, cards {first.Cards}, {string.Join("; ", first.Sources.Select(s => $"{s.Kind} {s.Label} {s.Found} {s.Trouble}"))}; whole mails asked {wholeAsked}; pending {pending.Count}; ledger {facts?.SourceKind}/{facts?.Mailbox}/{facts?.Folder}; second new {second.NewMails}, before {second.AlreadyRead}; signed out {signOut}, only looked {onlyLooked}, server faults {server.Errors.Count}");
                return first is { NewMails: 2, AlreadyRead: 1, Cards: 1 } && pending.Count == 1 && wholeAsked == 1
                       && first.Sources is [{ Kind: "folder" }, { Kind: "imap", Label: "student.example.edu", Found: 2, Trouble: MailTrouble.None }]
                       && facts is { SourceKind: "imap", Mailbox: "student.example.edu", Folder: "INBOX", Label: "promo" }
                       && second is { NewMails: 0, AlreadyRead: 3, Cards: 0 } && signOut && onlyLooked && server.Errors.Count == 0;
            });
        });

        await Check("imap: a mail in GBK is read as it was written, its file's name and a .txt and an .eml inside it too", async () =>
        {
            var gbk = TextBytes.Known("gbk")!;
            string Raw(string id, string body, string rest = "", string subject = "ABC123 考试安排") => $"Message-ID: <{id}@cs.example.edu>\r\nDate: {now.AddHours(-2):ddd, dd MMM yyyy HH:mm:ss} {now.ToString("zzz").Replace(":", "")}\r\nFrom: Office <office@cs.example.edu>\r\nSubject: {subject}\r\nMIME-Version: 1.0\r\n"
                + (rest.Length == 0 ? "Content-Type: text/plain; charset=gb2312\r\nContent-Transfer-Encoding: 8bit\r\n\r\n" + body + "\r\n"
                    : "Content-Type: multipart/mixed; boundary=\"=_g\"\r\n\r\n--=_g\r\nContent-Type: text/plain; charset=gb2312\r\nContent-Transfer-Encoding: 8bit\r\n\r\n" + body + "\r\n" + rest + "--=_g--\r\n");
            string File(string name, byte[] bytes) => $"--=_g\r\nContent-Type: application/octet-stream\r\nContent-Disposition: attachment; filename=\"{name}\"\r\nContent-Transfer-Encoding: base64\r\n\r\n{Convert.ToBase64String(bytes)}\r\n";
            var body = $"期中考试 {Due()} 14:00-16:00，地点：三号楼。";
            var inner = gbk.GetBytes(Raw("inner", "转发：请带学生证。"));
            var one = gbk.GetBytes(Raw("gbk-1", body));
            var two = gbk.GetBytes(Raw("gbk-2", "见附件。", File("座位表.txt", gbk.GetBytes("第一排：甲班")) + File("原邮件.eml", inner), "资料"));
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(31, one, now.AddHours(-2)), ImapArrived(32, two, now.AddHours(-1)));
            return await WithImap(server, async (rt, _) =>
            {
                var read = await rt.RunMailReadAsync();
                var card = rt.Gate.Pending().SingleOrDefault();
                var facts = rt.Mail.ByKey("mail:gbk-1@cs.example.edu");
                var files = rt.MailFiles.OfMail("mail:gbk-2@cs.example.edu");
                foreach (var file in files) rt.MailFiles.Take(file.Id);
                var texts = files.Select(f => rt.MailFiles.TextOf(f.Id, 4000)?.Text ?? string.Empty).ToList();
                Console.WriteLine($"      cards {read.Cards}: {card?.Title}; {facts?.Subject}; found {facts?.FoundDate} {facts?.FoundClock}; files {string.Join(", ", files.Select(f => f.Name))}; texts {string.Join(" | ", texts).ReplaceLineEndings(" ")}");
                return read is { NewMails: 2, Cards: 1 } && facts is { } && facts.FoundDate == Due() && facts.Subject == "ABC123 考试安排"
                       && files.Select(f => f.Name).SequenceEqual(["座位表.txt", "原邮件.eml"]) && texts[0] == "第一排：甲班" && texts[1].Contains("ABC123 考试安排") && texts[1].Contains("转发：请带学生证。");
            });
        });

        await Check("imap: a mail over 256 KB gives its text, its marks and its files' names, not the file; the file is fetched when asked for, over a connection of its own", async () =>
        {
            var pdf = ImapPdf(900_001, 3);
            var small = ImapPdf(4_001, 4);
            var raw = ImapMail("big-1@cs.example.edu", "ABC123 期中考试安排", $"期中考试 {Due()} 14:00-16:00，地点：DK A。", now.AddHours(-3), "Office <office@cs.example.edu>",
                ("考场安排.pdf", pdf), ("notes.pdf", small));
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(21, raw, now.AddHours(-3)));
            return await WithImap(server, async (rt, _) =>
            {
                var read = await rt.RunMailReadAsync();
                var bytes = server.BytesSent;
                const string key = "mail:big-1@cs.example.edu";
                var facts = rt.Mail.ByKey(key);
                var files = rt.MailFiles.OfMail(key);
                var fromRaw = MailParts.List(new MemoryStream(raw));
                var direct = MailMessageParser.Parse(Encoding.UTF8.GetString(raw));
                var connections = server.Connections;
                var (outcome, file) = rt.MailFiles.Take(files[0].Id);
                var path = file is null ? null : rt.MailFiles.FullPath(file);
                var same = path is not null && File.ReadAllBytes(path).AsSpan().SequenceEqual(pdf);
                var again = rt.MailFiles.Take(files[0].Id).Outcome;
                Console.WriteLine($"      sent {bytes} of {raw.Length} bytes; cards {read.Cards}; {facts?.FoundDate} {facts?.FoundClock}; marked {string.Join("|", facts?.Marked ?? [])}; files {string.Join(", ", files.Select(f => $"{f.Name} {f.Bytes} {f.State}"))}; ref {(files[0].SourceRef ?? "").Split('|').Length} parts, address in it {files[0].SourceRef?.Contains('@')}; taken {outcome}, same {same}, connections {connections}->{server.Connections}, again {again}");
                return bytes < 20_000 && read is { NewMails: 1, Cards: 1 } && facts is not null && facts.Attachments.SequenceEqual(direct.Attachments)
                       && facts.FoundDate == Due() && facts.Marked.SequenceEqual(direct.Marked) && direct.Marked.Count == 1
                       && files.Select(f => f.Name).SequenceEqual(fromRaw.Select(f => f.Name)) && files.All(f => f.State == MailFileState.Listed)
                       && files.Zip(fromRaw).All(p => Math.Abs(p.First.Bytes - p.Second.Bytes) <= 60 && p.First.Ord == p.Second.Index)
                       && files[0].SourceRef!.StartsWith("imap:") && !files[0].SourceRef!.Contains('@')
                       && outcome == MailTakeOutcome.Taken && same && server.Connections == connections + 1 && again == MailTakeOutcome.AlreadyTaken;
            });
        });

        await Check("imap: an important sender's files come in the same connection, from before the days looked back too; a mail of others keeps them in the mailbox", async () =>
        {
            var pdf = ImapPdf(400_001, 5);
            using var server = new FakeImapServer(ImapUser, ImapPass,
                ImapArrived(31, ImapMail("imp-1@cs.example.edu", "ABC123 讲义", "讲义在附件。", now.AddDays(-20), "ABC123 Lecturer <lecturer@cs.example.edu>", ("讲义.pdf", pdf)), now.AddDays(-20)),
                ImapArrived(32, ImapMail("oth-1@cs.example.edu", "ABC123 讲义", "讲义在附件。", now.AddDays(-1), "Office <office@cs.example.edu>", ("讲义.pdf", pdf)), now.AddDays(-1)),
                ImapArrived(33, ImapMail("old-1@cs.example.edu", "Old notice", "Nothing.", now.AddDays(-20), "Office <office@cs.example.edu>"), now.AddDays(-20)));
            return await WithImap(server, async (rt, _) =>
            {
                rt.AddImportantSender("lecturer@cs.example.edu");
                rt.SetImportantSince(DateTime.Today.AddDays(-30));
                var read = await rt.RunMailReadAsync();
                var mine = rt.MailFiles.OfMail("mail:imp-1@cs.example.edu");
                var other = rt.MailFiles.OfMail("mail:oth-1@cs.example.edu");
                Console.WriteLine($"      new {read.NewMails}, listed {read.Listed}, connections {server.Connections}; important {string.Join(",", mine.Select(f => f.State))}, other {string.Join(",", other.Select(f => f.State))}; searches {string.Join(" / ", server.Commands.Where(c => c.Contains("SEARCH")))}");
                return read is { NewMails: 2, Listed: 1 } && server.Connections == 1 && mine is [{ State: MailFileState.Taken }] && other is [{ State: MailFileState.Listed }]
                       && File.ReadAllBytes(rt.MailFiles.FullPath(mine[0])!).AsSpan().SequenceEqual(pdf) && rt.Mail.ByKey("mail:old-1@cs.example.edu") is null;
            });
        });

        await Check("imap: a wrong password is tried once, not again by the read of the day, again when the student asks, and the next day", async () =>
        {
            using var server = new FakeImapServer(ImapUser, "another-made-up-pass", ImapArrived(41, Assignment("hw-2@cs.example.edu"), now.AddHours(-1)));
            return await WithImap(server, async (rt, _) =>
            {
                var day = DateTime.Today;
                var daily = await rt.RunDailyFetchAsync(day);
                var afterDaily = server.FailedSignIns;
                // the marker of the day is not what stops it: the daily read's own sources, run once more
                var again = await rt.Poller.RunSourcesAsync(rt.Poller.Sources, day, default, "daily");
                var connectionsAgain = server.Connections;
                var manual = await rt.RunMailReadAsync();
                var afterManual = server.FailedSignIns;
                rt.EmailAccounts.Clock = () => DateTime.Now.AddDays(1);
                await rt.Poller.RunSourcesAsync(rt.Poller.Sources, day.AddDays(1), default, "daily");
                var afterNextDay = server.FailedSignIns;
                rt.EmailAccounts.Clock = () => DateTime.Now;
                // a new password is a new try, and it clears the mark
                rt.EmailAccounts.Add(ImapUser, "127.0.0.1", server.Port, "another-made-up-pass", 7, false);
                var right = await rt.Poller.RunSourcesAsync(rt.Poller.Sources, day, default, "daily");
                Console.WriteLine($"      daily {daily?.Mail?.Trouble}, failed sign-ins {afterDaily}; again {again.Mail?.Trouble}, connections {connectionsAgain}; asked {manual.Trouble} {afterManual}; next day {afterNextDay}; right password {right.Mail?.Trouble}, new {right.Mail?.NewMails}");
                return daily?.Mail?.Trouble == MailTrouble.SignInFailed && afterDaily == 1 && again.Mail?.Trouble == MailTrouble.SignInFailed && connectionsAgain == 1
                       && manual.Trouble == MailTrouble.SignInFailed && afterManual == 2 && afterNextDay == 3
                       && right.Mail is { Trouble: MailTrouble.None, NewMails: 1 };
            });
        });

        await Check("imap: a certificate that does not pass the check ends it before anything is said; no TLS, no server and an unopened port are one 'cannot reach' each, the folder still read", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(51, Assignment("hw-3@cs.example.edu"), now.AddHours(-1)));
            var bad = await WithImap(server, async (rt, own) =>
            {
                var folder = own + "-eml"; // outside the data folder: one inside it is refused
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "one.eml"), Assignment("hw-4@cs.example.edu", 1));
                rt.SetMailFolder(folder);
                var read = await rt.RunMailReadAsync();
                var tested = await rt.EmailAccounts.TestAsync(rt.EmailAccounts.Accounts[0]);
                Console.WriteLine($"      certificate: {read.Trouble}, {string.Join("; ", read.Sources.Select(s => s.Trouble))}, cards {read.Cards}; test {tested.Trouble}; said to the server {server.Commands.Count}, sign-ins {server.SignIns}+{server.FailedSignIns}");
                return read is { Trouble: MailTrouble.None, Cards: 1 } && read.Sources[1].Trouble == MailTrouble.CertificateBad
                       && tested.Trouble == MailTrouble.CertificateBad && server.Commands.Count == 0;
            }, trusted: false);

            using var plain = new FakeImapServer(ImapUser, ImapPass) { Tls = false };
            var noTls = await WithImap(plain, async (rt, _) =>
            {
                var read = await rt.RunMailReadAsync();
                return read.Trouble == MailTrouble.ServerUnreachable && plain.SignIns + plain.FailedSignIns == 0 && plain.Commands.All(c => !c.Contains("LOGIN") && !c.Contains("AUTH"));
            });
            int port;
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var closed = await WithImap(server, async (rt, own) =>
            {
                rt.EmailAccounts.Add(ImapUser, "127.0.0.1", port, ImapPass, 7, false);
                rt.EmailAccounts.Add("second@student.example.edu", "nobody.invalid", 993, ImapPass, 7, false);
                var folder = own + "-eml"; // outside the data folder: one inside it is refused
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "one.eml"), Assignment("hw-5@cs.example.edu", 2));
                rt.SetMailFolder(folder);
                var read = await rt.RunMailReadAsync();
                Console.WriteLine($"      unreachable: {string.Join("; ", read.Sources.Select(s => s.Kind + " " + s.Trouble))}, cards {read.Cards}");
                return read is { Trouble: MailTrouble.None, Cards: 1 } && read.Sources.Skip(1).All(s => s.Trouble == MailTrouble.ServerUnreachable) && read.Sources.Count == 3;
            });
            return bad && noTls && closed;
        });

        await Check("imap: at the time limit the read stops, what it had read still makes cards, and the rest is said and read the next time", async () =>
        {
            var mails = Enumerable.Range(0, 12).Select(i => ImapArrived((uint)(60 + i), Assignment($"slow-{i}@cs.example.edu", i), now.AddHours(-20 + i))).ToArray();
            using var server = new FakeImapServer(ImapUser, ImapPass, mails);
            return await WithImap(server, async (rt, _) =>
            {
                rt.MailAccounts.NewBudget = () => new ImapBudget(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(12));
                server.FetchDelay = TimeSpan.FromSeconds(1);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var slow = await rt.RunMailReadAsync();
                var took = clock.Elapsed;
                server.FetchDelay = TimeSpan.Zero;
                rt.MailAccounts.NewBudget = () => new ImapBudget();
                var rest = await rt.RunMailReadAsync();
                Console.WriteLine($"      {took.TotalSeconds:0.0} s: new {slow.NewMails}, cards {slow.Cards}, left {slow.LeftOut}, {slow.Trouble}; then new {rest.NewMails}, left {rest.LeftOut}");
                return took < TimeSpan.FromSeconds(20) && slow.Trouble == MailTrouble.None && slow.NewMails is > 0 and < 12 && slow.Cards == slow.NewMails
                       && slow.NewMails + slow.LeftOut == 12 && rest.NewMails == slow.LeftOut && rest.LeftOut == 0;
            });
        });

        await Check("imap: a mail the server will not give is counted as unreadable, and the ones behind it are read, that day and the next", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass,
                ImapArrived(55, Assignment("behind-1@cs.example.edu"), now.AddHours(-3)), ImapArrived(56, Assignment("broken-1@cs.example.edu", 1), now.AddHours(-2)),
                ImapArrived(57, Assignment("ahead-1@cs.example.edu", 2), now.AddHours(-1)));
            server.Refused.Add(56);
            return await WithImap(server, async (rt, _) =>
            {
                var read = await rt.RunMailReadAsync();
                var next = await rt.RunMailReadAsync();
                Console.WriteLine($"      new {read.NewMails}, unreadable {read.Unreadable}, left {read.LeftOut}, {read.Trouble}, connections {server.Connections}; next new {next.NewMails}, unreadable {next.Unreadable}");
                return read is { NewMails: 2, Cards: 2, Unreadable: 1, LeftOut: 0, Trouble: MailTrouble.None } && next is { NewMails: 0, AlreadyRead: 2, Unreadable: 1 };
            });
        });

        await Check("imap: the newest 50 a read; the next read goes on with the ones it left, and important senders get up to 50 more", async () =>
        {
            var mails = Enumerable.Range(0, 120).Select(i => ImapArrived((uint)(1000 + i),
                ImapMail($"many-{i}@cs.example.edu", $"Notice {i}", "Nothing to do.", now.AddHours(-120 + i), i % 2 == 0 ? "ABC123 Lecturer <lecturer@cs.example.edu>" : "Office <office@cs.example.edu>"),
                now.AddHours(-120 + i))).ToArray();
            using var server = new FakeImapServer(ImapUser, ImapPass, mails);
            return await WithImap(server, async (rt, _) =>
            {
                var one = await rt.RunMailReadAsync();
                var newest = rt.Mail.ByKey("mail:many-119@cs.example.edu") is not null && rt.Mail.ByKey("mail:many-69@cs.example.edu") is null;
                var two = await rt.RunMailReadAsync();
                rt.AddImportantSender("lecturer@cs.example.edu");
                var three = await rt.RunMailReadAsync();
                Console.WriteLine($"      {one.NewMails}/{one.LeftOut}, {two.NewMails}/{two.LeftOut}, {three.NewMails}/{three.LeftOut} rechecked {three.Rechecked}");
                return one is { NewMails: 50, LeftOut: 70 } && newest && two is { NewMails: 50, LeftOut: 20 } && three is { NewMails: 20, LeftOut: 0 };
            });
        });

        await Check("imap: nothing in the data folder has the password, only the settings have the address, and the log and the read record have neither", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(71, ImapMail("me-1@cs.example.edu", "ABC123", "Hello.", now, "Office <office@cs.example.edu>"), now));
            var log = new List<string>();
            return await WithImap(server, async (rt, own) =>
            {
                rt.Log += log.Add;
                await rt.RunMailReadAsync();
                rt.EmailAccounts.Add("second@student.example.edu", "127.0.0.1", server.Port, "wrong-made-up", 7, false);
                await rt.RunMailReadAsync();
                await rt.EmailAccounts.TestAsync(rt.EmailAccounts.Accounts[1]);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                List<string> With(string text) => Directory.EnumerateFiles(own, "*", SearchOption.AllDirectories)
                    .Where(f => Encoding.Latin1.GetString(File.ReadAllBytes(f)).Contains(text, StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetFileName(f)).Order().ToList();
                var pass = With(ImapPass).Concat(With("wrong-made-up")).ToList();
                var address = With("student.imap@").Concat(With("second@student")).Distinct().ToList();
                Console.WriteLine($"      password in {pass.Count} files; address in {string.Join(", ", address)}; log lines {log.Count}; commands with the password {server.Commands.Count(c => c.Contains(ImapPass))}");
                return pass.Count == 0 && address.All(f => f is "settings.json" or "secrets.json" || f.StartsWith("settings.json.") || f.StartsWith("secrets.json."))
                       && address.Count > 0 && log.All(l => !l.Contains('@')) && server.Commands.All(c => !c.Contains(ImapPass));
            });
        });

        await Check("imap: test signs in and counts, reads no mail; a server that wants ID first (as 163.com) opens; unread only and the days looked back are asked for", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass,
                ImapArrived(81, Assignment("a-1@cs.example.edu"), now.AddDays(-2)) with { Seen = true },
                ImapArrived(82, Assignment("a-2@cs.example.edu", 1), now.AddDays(-1)),
                ImapArrived(83, Assignment("a-3@cs.example.edu", 2), now.AddDays(-12))) { RequireId = true };
            return await WithImap(server, async (rt, _) =>
            {
                var tested = await rt.EmailAccounts.TestAsync(rt.EmailAccounts.Accounts[0]);
                var noMail = server.Commands.All(c => !c.Contains("FETCH") && !c.Contains("SEARCH")) && server.Commands[^1] == "LOGOUT";
                rt.EmailAccounts.Add(ImapUser, "127.0.0.1", server.Port, ImapPass, 7, true);
                var unread = await rt.RunMailReadAsync();
                // the same mailbox with other capitals, and the password pasted with spaces around it: still the one account
                rt.EmailAccounts.Add(ImapUser.ToUpperInvariant(), "127.0.0.1", server.Port, " " + ImapPass + " \r\n", 30, false);
                var all = await rt.RunMailReadAsync();
                Console.WriteLine($"      test {tested.Trouble}, {tested.Count} mails, no mail read {noMail}; unread only {unread.NewMails}; 30 days, all {all.NewMails}; accounts {rt.EmailAccounts.Accounts.Count}");
                return tested == (MailTrouble.None, 3) && noMail && unread.NewMails == 1 && all is { NewMails: 2, Trouble: MailTrouble.None } && rt.EmailAccounts.Accounts.Count == 1;
            });
        });

        await Check("imap: a file asked for later: the mail found again by its Message-ID when the numbers changed; gone, unreachable, wrong password and a removed account each say so", async () =>
        {
            var pdf = ImapPdf(300_001, 6);
            var raw = ImapMail("late-1@cs.example.edu", "ABC123 讲义", "讲义在附件。", now.AddHours(-1), "Office <office@cs.example.edu>", ("讲义.pdf", pdf), ("第二份.pdf", ImapPdf(5001, 7)));
            var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(91, raw, now.AddHours(-1)));
            try
            {
                return await WithImap(server, async (rt, _) =>
                {
                    await rt.RunMailReadAsync();
                    var files = rt.MailFiles.OfMail("mail:late-1@cs.example.edu");
                    // the server numbered its mails anew: 91 is another mail now
                    server.UidValidity = 2;
                    server.Inbox.Clear();
                    server.Deliver(ImapArrived(91, Assignment("else-1@cs.example.edu"), now));
                    server.Deliver(ImapArrived(95, raw, now));
                    var moved = rt.MailFiles.Take(files[0].Id);
                    var same = moved.File is { } f && rt.MailFiles.FullPath(f) is { } p && File.ReadAllBytes(p).AsSpan().SequenceEqual(pdf);
                    server.Inbox.RemoveAt(1);
                    var gone = rt.MailFiles.Take(files[1].Id).Outcome;
                    rt.EmailAccounts.SaveSecret(ImapUser, "changed-made-up");
                    var refused = rt.MailFiles.Take(files[1].Id).Outcome;
                    var marked = rt.EmailAccounts.SignInFailedToday(ImapUser);
                    server.Dispose();
                    var unreachable = rt.MailFiles.Take(files[1].Id).Outcome;
                    rt.EmailAccounts.Remove(ImapUser);
                    var removed = rt.MailFiles.Take(files[1].Id).Outcome;
                    var still = rt.MailFiles.Get(files[1].Id)?.State;
                    var left = Directory.Exists(Path.Combine(rt.Root, MailFileStore.FolderName, "_incoming"))
                        ? Directory.GetFiles(Path.Combine(rt.Root, MailFileStore.FolderName, "_incoming")).Length : 0;
                    Console.WriteLine($"      numbered anew {moved.Outcome} same {same}; gone {gone}; refused {refused} marked {marked}; unreachable {unreachable}; account removed {removed}; row {still}, half files {left}");
                    return moved.Outcome == MailTakeOutcome.Taken && same && gone == MailTakeOutcome.MailMissing && refused == MailTakeOutcome.SignInFailed && marked
                           && unreachable == MailTakeOutcome.Unreachable && removed == MailTakeOutcome.AccountGone && still == MailFileState.Listed && left == 0;
                });
            }
            finally
            {
                server.Dispose();
            }
        });

        await Check("imap: check the last two weeks again fetches those mails whole again; a mail deleted meanwhile is not a fault", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass,
                ImapArrived(101, ImapMail("re-1@cs.example.edu", "ABC123 notice", "Room changed.", now.AddDays(-1), "Office <office@cs.example.edu>"), now.AddDays(-1)),
                ImapArrived(102, Assignment("re-2@cs.example.edu"), now.AddDays(-1)));
            return await WithImap(server, async (rt, _) =>
            {
                var first = await rt.RunMailReadAsync();
                var wholeBefore = server.Commands.Count(c => c.Contains("BODY.PEEK[]"));
                var again = await rt.RunMailReadAsync(recheckRecent: true);
                var wholeAfter = server.Commands.Count(c => c.Contains("BODY.PEEK[]"));
                Console.WriteLine($"      new {first.NewMails}, whole {wholeBefore}; again rechecked {again.Rechecked}, new {again.NewMails}, whole {wholeAfter}, cards waiting {rt.Gate.Pending().Count}");
                return first.NewMails == 2 && wholeBefore == 2 && again is { Rechecked: 1, NewMails: 0, LeftOut: 0 } && wholeAfter == 3 && rt.Gate.Pending().Count == 1;
            });
        });

        await Check("imap: Microsoft mailboxes are refused with the reason and not tried; accounts from before are read from now on with 'unread only' off, said once; none, no connection", async () =>
        {
            using var server = new FakeImapServer(ImapUser, ImapPass, ImapArrived(111, Assignment("ms-1@cs.example.edu"), now) with { Seen = true });
            return await WithImap(server, async (rt, own) =>
            {
                var none = await rt.RunMailReadAsync();
                var quiet = none.Trouble == MailTrouble.NotSetUp && server.Connections == 0;
                string[] refusedAddresses = ["me@outlook.com", "me@hotmail.com", "me@live.example", "me@student.example.edu"];
                var refused = refusedAddresses.Select((a, i) => rt.EmailAccounts.Add(a, i == 3 ? "outlook.office365.com" : "imap.example.edu", 993, "x-made-up", 7, false)).ToList();
                var allowed = rt.EmailAccounts.Add("hotmail.fan@olive.example", "imap.olive.example", 993, "x-made-up", 7, false).Ok;
                rt.EmailAccounts.Remove("hotmail.fan@olive.example");

                // as an older version left it: two accounts with "unread only", one of them Microsoft's
                SettingsStore.Update(rt.SettingsPath, s => s with
                {
                    EmailAccounts = [new EmailAccount(ImapUser, "127.0.0.1", server.Port, 7, true), new EmailAccount("old@outlook.com", "outlook.office365.com", 993, 7, true)],
                    MailAccountsRead = false,
                });
                rt.EmailAccounts.SaveSecret(ImapUser, ImapPass);
                rt.UseMailAccounts(rt.EmailAccounts.Connector!);
                var settings = SettingsStore.Load(rt.SettingsPath);
                var read = await rt.RunMailReadAsync();
                SettingsStore.Update(rt.SettingsPath, s => s with { MailAccountsNote = false, EmailAccounts = [s.EmailAccounts![0] with { UnreadOnly = true }] });
                rt.UseMailAccounts(rt.EmailAccounts.Connector!);
                var later = SettingsStore.Load(rt.SettingsPath);
                Console.WriteLine($"      none: {none.Trouble}, connections {(quiet ? 0 : server.Connections)}; refused {refused.Count(r => !r.Ok)} with the reason {refused.Count(r => r.Message == EmailAccountsService.MicrosoftNote())}, a look-alike allowed {allowed}; from before: unread only {settings.EmailAccounts!.Count(a => a.UnreadOnly)}, note {settings.MailAccountsNote}, read {read.NewMails} from {read.Sources.Count} account; later kept {later.EmailAccounts![0].UnreadOnly}, note {later.MailAccountsNote}");
                return quiet && refused.All(r => !r.Ok && r.Message == EmailAccountsService.MicrosoftNote()) && allowed
                       && settings.EmailAccounts!.All(a => !a.UnreadOnly) && settings.MailAccountsNote && read is { NewMails: 1, Sources.Count: 1 }
                       && later.EmailAccounts![0].UnreadOnly && !later.MailAccountsNote;
            }, add: false);
        });

        await Check("imap: removing an account removes its password; a busy file is written down and cleaned at the next start, never by guessing", () =>
        {
            var was = SecretBox.Protector;
            var own = Path.Combine(AppContext.BaseDirectory, "imap-rm-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                SecretBox.Protector = new FlipProtector();
                var rt = CogniCustosRuntime.Create(own);
                var mail = rt.EmailAccounts;
                mail.Add("rm-1@example.edu", "imap.example.edu", 993, "made-up-1", 7, false);
                mail.Add("rm-2@example.edu", "imap.example.edu", 993, "made-up-2", 7, false);
                mail.SaveSecret("alone@example.edu", "made-up-3"); // belongs to no account; nobody asked to delete it
                using (new FileStream(mail.SecretsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    mail.Remove("rm-1@example.edu");
                var waiting = SettingsStore.Load(rt.SettingsPath).MailSecretsToDelete;
                var stillThere = File.ReadAllText(mail.SecretsPath).Contains("rm-1@");
                mail.Remove("rm-2@example.edu");
                var second = !File.ReadAllText(mail.SecretsPath).Contains("rm-2@");
                CogniCustosRuntime.Create(own);
                var text = File.ReadAllText(mail.SecretsPath);
                var after = SettingsStore.Load(rt.SettingsPath).MailSecretsToDelete;
                Console.WriteLine($"      busy: written down {string.Join(",", waiting ?? [])}, still in the file {stillThere}; free: gone {second}; next start: gone {!text.Contains("rm-1@")}, the other kept {text.Contains("alone@")}, list {after?.Count ?? 0}");
                return Task.FromResult(waiting is ["rm-1@example.edu"] && stillThere && second && !text.Contains("rm-1@") && text.Contains("alone@") && after is null);
            }
            finally
            {
                SecretBox.Protector = was;
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("imap: the code has no call that moves, deletes, marks or sends a mail, and connects only with TLS from the first byte", () =>
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
            var code = string.Join("\n", new[] { @"src\CogniCustos.Adapters\MailKitImap.cs", @"src\CogniCustos.Core\ImapMailSource.cs", @"src\CogniCustos.Core\ImapSession.cs" }
                .Select(f => File.ReadAllText(Path.Combine(root!.FullName, f.Replace('\\', Path.DirectorySeparatorChar)))));
            var code2 = System.Text.RegularExpressions.Regex.Replace(code, @"^\s*///?.*$", "", System.Text.RegularExpressions.RegexOptions.Multiline);
            string[] banned = ["StoreAsync(", ".Store(", "AddFlags", "RemoveFlags", "SetFlags", "MoveTo", "CopyTo(", "CopyToAsync(new", "Expunge", "AppendAsync", "ReplaceAsync", "DeleteAsync", "SmtpClient",
                "ReadWrite", "StartTls", "SecureSocketOptions.Auto", "SecureSocketOptions.None", "IdleAsync"];
            var found = banned.Where(code2.Contains).ToList();
            Console.WriteLine($"      found: {(found.Count == 0 ? "none" : string.Join(", ", found))}; read-only {code2.Contains("FolderAccess.ReadOnly")}, TLS {code2.Contains("SecureSocketOptions.SslOnConnect")}");
            return Task.FromResult(found.Count == 0 && code2.Contains("FolderAccess.ReadOnly") && code2.Contains("SecureSocketOptions.SslOnConnect"));
        });
    }
}
