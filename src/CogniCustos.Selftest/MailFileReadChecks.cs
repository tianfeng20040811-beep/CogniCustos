using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 55, step 3: files listed and taken while made-up mail is read from test folders; nothing real is read.</summary>
internal static partial class Program
{
    private static async Task MailFileReadChecksAsync()
    {
        await Check("mail files read: the sender's own mark is read (Importance, X-Priority, Priority, X-MSMail-Priority); low, normal and none are not", () =>
        {
            var cases = new (string Header, string? Want)[]
            {
                ("Importance: High", "high"), ("importance: high", "high"), ("X-Priority: 1 (Highest)", "high"), ("X-Priority: 2", "high"),
                ("Priority: urgent", "high"), ("X-MSMail-Priority: High", "high"), ("Importance: low", null), ("Importance: Normal", null),
                ("X-Priority: 3 (Normal)", null), ("X-Priority: 5 (Lowest)", null), ("X-Priority: 12", null), ("Priority: normal", null), ("", null),
            };
            var wrong = cases
                .Where(c => MailMessageParser.Parse($"From: a@b.example\r\nSubject: s\r\n{(c.Header.Length > 0 ? c.Header + "\r\n" : "")}\r\nBody").SenderFlag != c.Want)
                .Select(c => c.Header.Length > 0 ? c.Header : "(none)").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} headers as expected" : "wrong: " + string.Join(" | ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail files read: a listed teacher's files come in as the mail is read (the logo stays out); a stranger's are only listed; a card, or the sender's own mark on a mail that is not advertising, takes them too", async () =>
        {
            var own = Stage2Folder("mailfiles-read");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                var lecture = MfPdf(300_001, 5);
                var timetable = MfPng(1200, 800);
                void Write(string file, string mail) => File.WriteAllText(Path.Combine(inbox, file), mail);
                Write("m1.eml", MfMail("m1@x", "ABC123 week 5", MfLecturer, "", "<p>Slides for this week.</p>",
                    ("lecture.pdf", "application/pdf", lecture, null), ("image001.png", "image/png", timetable, "table@x"),
                    ("image002.png", "image/png", MfPng(120, 40), "logo@x")));
                Write("m2.eml", MfMail("m2@x", "Hello", "Someone <someone@example.com>", "", "<p>See the notes.</p>",
                    ("notes.pdf", "application/pdf", MfPdf(2_000, 2), null)));
                Write("m3.eml", MfMail("m3@x", "考试通知", "Office <office@example.com>", "", "<p>期末考试 2026-12-22 10:00 在 DK A 举行。</p>",
                    ("seats.pdf", "application/pdf", MfPdf(3_000, 3), null)));
                Write("m4.eml", MfMail("m4@x", "Club meeting", "Club <club@example.com>", "Importance: high\r\n", "<p>Notes from the meeting.</p>",
                    ("minutes.pdf", "application/pdf", MfPdf(4_000, 4), null)));
                Write("m5.eml", MfMail("m5@x", "Big sale", "Shop <shop@example.com>", "X-Priority: 1 (Highest)\r\n", "<p>Everything half price. Unsubscribe here.</p>",
                    ("flyer.pdf", "application/pdf", MfPdf(5_000, 5), null)));
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
                    mail: runtime.Mail, important: () => (["lecturer@cs.example.edu"], null)) { Files = runtime.MailFiles };
                var read = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                string States(string id) => string.Join(",", runtime.MailFiles.OfMail($"mail:{id}@x").Select(f => $"{f.Name}={f.State.ToString().ToLowerInvariant()}"));
                var said = string.Join("; ", new[] { "m1", "m2", "m3", "m4", "m5" }.Select(id => $"{id}: {States(id)}"));
                const string want = "m1: lecture.pdf=taken,image001.png=taken; m2: notes.pdf=listed; m3: seats.pdf=taken; m4: minutes.pdf=taken; m5: flyer.pdf=listed";
                var m1 = runtime.MailFiles.OfMail("mail:m1@x");
                var same = m1.Count == 2 && m1.All(f => f.State == MailFileState.Taken)
                           && MfSha(File.ReadAllBytes(runtime.MailFiles.FullPath(m1[0])!)) == MfSha(lecture)
                           && MfSha(File.ReadAllBytes(runtime.MailFiles.FullPath(m1[1])!)) == MfSha(timetable);
                var names = runtime.Mail.ByKey("mail:m1@x")?.Attachments ?? [];
                var flags = string.Join("/", new[] { "m4", "m5", "m2" }.Select(id => runtime.Mail.ByKey($"mail:{id}@x")?.SenderFlag ?? "none"));
                Console.WriteLine($"      {said}; same bytes {same}; names [{string.Join(", ", names)}]; flags {flags}; read: taken {read.FilesTaken}, left {read.FilesLeft}, cards {read.Cards}");
                return said == want && same && names.SequenceEqual(["lecture.pdf", "image001.png"]) && flags == "high/high/none"
                       && read is { FilesTaken: 4, FilesLeft: 2, Cards: 1 };
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files read: an .eml over 8 MB is read now (its text from the start) and its 7 MB file is taken; it is not counted as unreadable, nor its short text as cut", async () =>
        {
            var own = Stage2Folder("mailfiles-big");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                var big = MfPdf(7_000_000, 21);
                var path = Path.Combine(inbox, "big.eml");
                File.WriteAllText(path, MfMail("big@x", "ABC123 recording notes", MfLecturer, "", "<p>The notes.</p>", ("notes.pdf", "application/pdf", big, null)));
                var size = new FileInfo(path).Length;
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
                    mail: runtime.Mail, important: () => (["lecturer@cs.example.edu"], null)) { Files = runtime.MailFiles };
                var read = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                var file = runtime.MailFiles.OfMail("mail:big@x").SingleOrDefault();
                var same = file is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(runtime.MailFiles.FullPath(file)!)) == MfSha(big);
                var row = runtime.Mail.ByKey("mail:big@x");
                Console.WriteLine($"      {size / (1024.0 * 1024):0.0} MB mail: new {read.NewMails}, unreadable {read.Unreadable}, file {file?.State}, same {same}, text cut {row?.Truncated}, preview \"{row?.Preview}\"");
                return size > InboxInfoSource.MaxBytes && read is { NewMails: 1, Unreadable: 0 } && same && row is { Truncated: false, Preview: "The notes." };
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files read: in a Thunderbird mailbox the names after a first file over 2 MB are listed; an important sender's older mail, found line by line, gets its files too", async () =>
        {
            var own = Stage2Folder("mailfiles-tb");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var mbox = Path.Combine(own, "Inbox");
                var marks = MfPdf(9_000, 31);
                var sb = new StringBuilder();
                const string sep = "From - Wed Dec 16 10:00:00 2026\r\n";
                // the oldest: the teacher's mail, outside the newest 20, so only the important-sender pass finds it
                sb.Append(sep).Append(MfMail("L@x", "ABC123 marks", MfLecturer, "", "<p>Marks attached.</p>", ("marks.pdf", "application/pdf", marks, null))).Append("\r\n");
                for (var i = 0; i < 22; i++)
                    sb.Append(sep).Append(MfMail($"f{i}@x", $"Note {i}", "Shop <news@shop.example.com>", "", "<p>Hello.</p>")).Append("\r\n");
                // the newest: a stranger's mail whose first file is over 2 MB
                sb.Append(sep).Append(MfMail("B@x", "Photos", "Friend <friend@example.com>", "", "<p>Here they are.</p>",
                    ("big.pdf", "application/pdf", MfPdf(3_000_000, 32), null), ("a.pdf", "application/pdf", MfPdf(1_000, 33), null),
                    ("b.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "PK\x03\x04 a document"u8.ToArray(), null))).Append("\r\n");
                File.WriteAllText(mbox, sb.ToString());
                var since = new DateTime(2026, 12, 1);
                var source = new ThunderbirdMailSource();
                source.UseSelection(() => [new ThunderbirdFolder("acc", "Inbox", mbox, new FileInfo(mbox).Length)]);
                source.UseImportant(() => (["lecturer@cs.example.edu"], since));
                var parserOnly = ThunderbirdMail.ReadRecentParsed(mbox, 20).First(m => m.MessageId == "B@x").Attachments.Count;
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, [source], Path.Combine(own, "state", "settings.json"),
                    mail: runtime.Mail, important: () => (["lecturer@cs.example.edu"], since)) { Files = runtime.MailFiles };
                var read = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                var b = runtime.MailFiles.OfMail("mail:B@x");
                var names = runtime.Mail.ByKey("mail:B@x")?.Attachments ?? [];
                var l = runtime.MailFiles.OfMail("mail:L@x").SingleOrDefault();
                var same = l is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(runtime.MailFiles.FullPath(l)!)) == MfSha(marks);
                Console.WriteLine($"      newest: {string.Join(", ", b.Select(f => $"{f.Name}={f.State.ToString().ToLowerInvariant()}"))} (the parser alone named {parserOnly}); "
                                  + $"ledger [{string.Join(", ", names)}]; teacher's older mail: {l?.Name}={l?.State}, same {same}, at {l?.Path}; read: taken {read.FilesTaken}, left {read.FilesLeft}");
                return b.Select(f => f.Name).SequenceEqual(["big.pdf", "a.pdf", "b.docx"]) && b.All(f => f.State == MailFileState.Listed) && parserOnly < 3
                       && names.SequenceEqual(["big.pdf", "a.pdf", "b.docx"]) && same && l?.Path == Path.Combine("ABC123", "marks.pdf")
                       && read is { FilesTaken: 1, FilesLeft: 3 };
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files read: a read takes at most 10 files a mail, 100 MB and 60 seconds, and none once the kept files reach 500 MB; what is past it stays listed", () =>
        {
            var folder = Stage2Folder("mailfiles-allowance");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                void Mail(string id, params int[] sizes)
                {
                    var eml = Path.Combine(folder, id + ".eml");
                    File.WriteAllText(eml, MfMail(id + "@x", "Files " + id,
                        sizes.Select((s, i) => ($"f{i}.pdf", "application/pdf", MfPdf(s, s + i), (string?)null)).ToArray()));
                    MfLedger(db, $"mail:{id}@x", "Files " + id, "Made-up Lecturer");
                    store.Record($"mail:{id}@x", "eml:" + eml, MfParts(eml));
                }

                string Take(string id, MailFileAllowance allowance) =>
                    string.Concat(store.TakeAuto($"mail:{id}@x", allowance).Select(f => f.State == MailFileState.Taken ? "T" : "L"));
                Mail("a", 1000, 1100, 1200);
                var a = Take("a", new MailFileAllowance { FilesPerMail = 2 });
                Mail("b", 5000, 6000, 400);
                var b = Take("b", new MailFileAllowance { BytesPerRead = 5500 });
                Mail("c", 700);
                var c = Take("c", new MailFileAllowance { TimePerRead = TimeSpan.Zero });
                Mail("d", 800);
                var full = new MailFileAllowance { BytesKept = store.TakenBytes() };
                var d = Take("d", full);
                Mail("e", 3000);
                Mail("f", 3100);
                var shared = new MailFileAllowance { BytesPerRead = 4000 };
                var e = Take("e", shared) + Take("f", shared);
                var defaults = new MailFileAllowance();
                var limits = defaults is { FilesPerMail: 10, BytesPerRead: 100L * 1024 * 1024, BytesKept: 500L * 1024 * 1024 }
                             && defaults.TimePerRead == TimeSpan.FromSeconds(60);
                Console.WriteLine($"      2 a mail: {a}; 5500 bytes: {b}; no time: {c}; kept full: {d} (full {full.Full}); one read, two mails: {e}; 10/100 MB/500 MB/60 s {limits}");
                return Task.FromResult(a == "TTL" && b == "TLT" && c == "L" && d == "L" && full.Full && e == "TL" && limits);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files read: a mail moved to another folder after the read is taken from there, the deleted copy left behind passed over; a mail with no Message-ID, or an .eml now holding another mail, is not taken from the wrong mail", () =>
        {
            var folder = Stage2Folder("mailfiles-moved");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                const string sep = "From - Wed Dec 16 10:00:00 2026\r\n";
                var slides = MfPdf(6_000, 41);
                var inbox = Path.Combine(folder, "Inbox");
                var courses = Path.Combine(folder, "Courses");
                var x = MfMail("x@x", "ABC123 slides", ("slides.pdf", "application/pdf", slides, null));
                File.WriteAllText(inbox, sep + x + "\r\n");
                MfLedger(db, "mail:x@x", "ABC123 slides", "Made-up Lecturer");
                var origin = ThunderbirdMail.ReadRecentParsed(inbox, 20).Single().Origin!;
                var row = store.Record("mail:x@x", MailFileStore.SourceRefOf(origin, "mail:x@x"), MailFileStore.ListParts(origin, "mail:x@x")!).Single();
                // Thunderbird moves it: the Inbox copy is marked deleted until the file is compacted; the live copy is in Courses
                File.WriteAllText(inbox, sep + x.Replace("MIME-Version:", "X-Mozilla-Status: 0009\r\nMIME-Version:") + "\r\n");
                File.WriteAllText(courses, sep + x + "\r\n");
                var passed = ThunderbirdMail.SpansOf(inbox, ["x@x"]).Count == 0;
                var before = store.Take(row.Id).Outcome;
                store.OtherMailboxes = () => [inbox, courses];
                var (moved, file) = store.Take(row.Id);
                var same = file is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(store.FullPath(file)!)) == MfSha(slides);

                // no Message-ID: found where it was, and only while the mail there still holds the file
                var other = Path.Combine(folder, "Other");
                var y = MfMail("", "No id", ("y.pdf", "application/pdf", MfPdf(2_500, 42), null));
                File.WriteAllText(other, sep + y + "\r\n");
                const string yKey = "mail:acc/Other|2026-12-16T02:00:00.0000000Z|No id";
                MfLedger(db, yKey, "No id", "Made-up Lecturer");
                var yOrigin = ThunderbirdMail.ReadRecentParsed(other, 20).Single().Origin!;
                var yRef = MailFileStore.SourceRefOf(yOrigin, yKey);
                var yRow = store.Record(yKey, yRef, MailFileStore.ListParts(yOrigin, yKey)!).Single();
                File.WriteAllText(other, sep + MfMail("", "No id either", ("z.pdf", "application/pdf", MfPdf(2_500, 43), null)) + "\r\n");
                var wrongPlace = store.Take(yRow.Id).Outcome;
                File.WriteAllText(other, sep + y + "\r\n");
                var rightPlace = store.Take(yRow.Id).Outcome;

                // an .eml file that now holds another mail
                var eml = Path.Combine(folder, "e.eml");
                File.WriteAllText(eml, MfMail("e@x", "Handout", ("handout.pdf", "application/pdf", MfPdf(1_500, 44), null)));
                MfLedger(db, "mail:e@x", "Handout", "Made-up Lecturer");
                var eRow = store.Record("mail:e@x", "eml:" + eml, MfParts(eml)).Single();
                File.WriteAllText(eml, MfMail("other@x", "Handout", ("handout.pdf", "application/pdf", MfPdf(1_500, 45), null)));
                var replaced = store.Take(eRow.Id).Outcome;
                Console.WriteLine($"      deleted copy passed over {passed}; before the folders are known {before}; moved: {moved} {file?.Path} same {same}; "
                                  + $"no Message-ID ({(yRef.Contains('|') ? "by place" : "?")}): another mail there {wrongPlace}, back {rightPlace}; replaced .eml {replaced}");
                return Task.FromResult(passed && before == MailTakeOutcome.MailMissing && moved == MailTakeOutcome.Taken && same && yRef.Contains('|')
                                       && wrongPlace == MailTakeOutcome.MailMissing && rightPlace == MailTakeOutcome.Taken && replaced == MailTakeOutcome.MailMissing);
            }
            finally { Stage2Drop(folder); }
        });
    }
}
