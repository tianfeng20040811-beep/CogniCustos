using System.Security.Cryptography;
using System.Text;
using CogniCustos.Core;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Selftest;

/// <summary>Design 55, step 2: files are taken out of made-up mails into a test folder; nothing real is read.</summary>
internal static partial class Program
{
    private const string MfLecturer = "\"Made-up Lecturer\" <lecturer@cs.example.edu>";

    private static byte[] MfPdf(int size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        "%PDF-1.4\n"u8.CopyTo(bytes);
        return bytes;
    }

    private static byte[] MfPng(int width, int height)
    {
        var b = new byte[64];
        ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52]).CopyTo(b);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), height);
        return b;
    }

    private static string MfSha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string MfMail(string messageId, string subject, params (string Name, string Type, byte[] Bytes, string? Cid)[] files) =>
        MfMail(messageId, subject, MfLecturer, "", "<p>Files.</p>", files);

    /// <summary>
    /// One made-up mail: an HTML text that shows its pictures by cid:, then each file as base64. <paramref name="headers"/> are
    /// extra header lines (each ending in CRLF); an empty <paramref name="messageId"/> leaves the Message-ID out.
    /// </summary>
    private static string MfMail(string messageId, string subject, string from, string headers, string html,
        params (string Name, string Type, byte[] Bytes, string? Cid)[] files)
    {
        var b = new StringBuilder();
        b.Append("From: ").Append(from).Append("\r\nSubject: ").Append(subject)
         .Append("\r\nDate: Wed, 16 Dec 2026 10:00:00 +0800\r\n");
        if (messageId.Length > 0) b.Append("Message-ID: <").Append(messageId).Append(">\r\n");
        b.Append(headers)
         .Append("MIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"b1\"\r\n\r\n--b1\r\nContent-Type: text/html; charset=utf-8\r\n\r\n")
         .Append(html);
        foreach (var f in files.Where(f => f.Cid is not null)) b.Append("<img src=\"cid:").Append(f.Cid).Append("\">");
        b.Append("\r\n");
        foreach (var f in files)
        {
            b.Append("--b1\r\nContent-Type: ").Append(f.Type).Append("; name=\"").Append(f.Name).Append("\"\r\n")
             .Append(f.Cid is null ? $"Content-Disposition: attachment; filename=\"{f.Name}\"\r\n" : $"Content-Disposition: inline\r\nContent-ID: <{f.Cid}>\r\n")
             .Append("Content-Transfer-Encoding: base64\r\n\r\n");
            foreach (var line in Convert.ToBase64String(f.Bytes).Chunk(76)) b.Append(line).Append("\r\n");
        }

        return b.Append("--b1--\r\n").ToString();
    }

    /// <summary>The ledger row a mail read would write (the store reads the subject and sender to pick the folder).</summary>
    private static void MfLedger(string db, string key, string subject, string sender)
    {
        using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString());
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO mail_messages (key, read_id, source_kind, subject, sender_name, sender_address, label)
            VALUES ($k, 1, 'folder', $s, $n, 'lecturer@cs.example.edu', 'important');
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$s", subject);
        cmd.Parameters.AddWithValue("$n", sender);
        cmd.ExecuteNonQuery();
    }

    private static IReadOnlyList<MailPart> MfParts(string path)
    {
        using var stream = File.OpenRead(path);
        return MailParts.List(stream);
    }

    private static IEnumerable<string> MfFilesUnder(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories) : [];

    private static async Task MailFileStoreChecksAsync()
    {
        var lecture = MfPdf(300_001, 5);

        await Check("mail files store: a mail's files are listed; a signature logo is left out; programs, macros and unknown kinds are refused with their reason", () =>
        {
            var folder = Stage2Folder("mailfiles-list");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                var eml = Path.Combine(folder, "inbox", "one.eml");
                Directory.CreateDirectory(Path.GetDirectoryName(eml)!);
                File.WriteAllText(eml, MfMail("one@x", "ABC123 week 5",
                    ("lecture.pdf", "application/pdf", lecture, null),
                    ("image001.png", "image/png", MfPng(1200, 800), "table@x"),
                    ("image002.png", "image/png", MfPng(120, 40), "logo@x"),
                    ("notice.pdf.exe", "application/octet-stream", "MZ\x90\0"u8.ToArray(), null),
                    ("marks.xlsm", "application/vnd.ms-excel.sheet.macroEnabled.12", "PK\x03\x04"u8.ToArray(), null),
                    ("data.xyz", "application/octet-stream", [1, 2, 3], null)));
                var rows = store.Record("mail:one@x", "eml:" + eml, MfParts(eml));
                var said = string.Join(", ", rows.Select(r => $"{r.Name}={r.State.ToString().ToLowerInvariant()}{(r.Reason is null ? "" : "/" + r.Reason)}{(r.InText ? "/in text" : "")}"));
                var want = "lecture.pdf=listed, image001.png=listed/in text, notice.pdf.exe=refused/program, marks.xlsm=refused/macros, data.xyz=refused/unknown";
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db }.ToString());
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('mail_messages') WHERE name IN ('sender_flag', 'marked');";
                var columns = Convert.ToInt32(cmd.ExecuteScalar());
                Console.WriteLine($"      {said}; mail columns {columns}/2");
                return Task.FromResult(said == want && columns == 2 && rows[0].Kind == MailFileKind.Pdf && rows[0].Bytes == lecture.Length);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files store: a file comes out byte for byte into its course folder, marked as from the internet; the same content is kept once; another with the same name gets (2)", () =>
        {
            var folder = Stage2Folder("mailfiles-take");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var root = Path.Combine(folder, "mail-files");
                var store = new MailFileStore(db, root);
                var inbox = Path.Combine(folder, "inbox");
                Directory.CreateDirectory(inbox);
                var other = MfPdf(4_000, 9);
                var taken = new List<MailFile>();
                foreach (var (n, bytes) in new[] { (1, lecture), (2, lecture), (3, lecture), (4, other) })
                {
                    var eml = Path.Combine(inbox, $"m{n}.eml");
                    File.WriteAllText(eml, MfMail($"m{n}@x", $"ABC123 notes {n}", ("lecture.pdf", "application/pdf", bytes, null)));
                    MfLedger(db, $"mail:m{n}@x", $"ABC123 notes {n}", "Made-up Lecturer");
                    var row = store.Record($"mail:m{n}@x", "eml:" + eml, MfParts(eml)).Single();
                    var (outcome, file) = store.Take(row.Id);
                    if (outcome != MailTakeOutcome.Taken || file is null) throw new InvalidOperationException($"mail {n}: {outcome}");
                    taken.Add(file);
                }

                var problems = new List<string>();
                var first = store.FullPath(taken[0])!;
                if (taken[0].Path != Path.Combine("ABC123", "lecture.pdf")) problems.Add("path " + taken[0].Path);
                if (MfSha(File.ReadAllBytes(first)) != MfSha(lecture) || taken[0].Sha256 != MfSha(lecture)) problems.Add("not byte for byte");
                if (taken.Take(3).Select(t => t.Path).Distinct().Count() != 1) problems.Add("the same content was saved more than once");
                if (taken[3].Path != Path.Combine("ABC123", "lecture (2).pdf")) problems.Add("other content at " + taken[3].Path);
                if (MfFilesUnder(root).Count(f => !f.Contains(MailFileStore.IncomingFolder, StringComparison.Ordinal)) != 2) problems.Add("files on disk: " + MfFilesUnder(root).Count());
                if (MfFilesUnder(Path.Combine(root, MailFileStore.IncomingFolder)).Any()) problems.Add(".incoming is not empty");
                if (store.TakenBytes() != lecture.Length + other.Length) problems.Add($"taken bytes {store.TakenBytes()}");
                var zone = string.Empty;
                try { zone = File.ReadAllText(first + ":Zone.Identifier"); }
                catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException) { zone = "none: " + e.GetType().Name; }
                if (!zone.Contains("ZoneId=3", StringComparison.Ordinal)) problems.Add("mark " + zone.Trim());
                if (store.Take(taken[0].Id).Outcome != MailTakeOutcome.AlreadyTaken) problems.Add("taking twice read it again");
                Console.WriteLine("      " + (problems.Count == 0
                    ? $"{taken[0].Path}, three mails one file, {taken[3].Path}; ZoneId=3; .incoming empty"
                    : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files store: a name that says PDF over a program is refused and nothing is written; read again it stays refused", () =>
        {
            var folder = Stage2Folder("mailfiles-mismatch");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var root = Path.Combine(folder, "mail-files");
                var store = new MailFileStore(db, root);
                var eml = Path.Combine(folder, "plan.eml");
                File.WriteAllText(eml, MfMail("plan@x", "Course plan", ("plan.pdf", "application/pdf", "MZ\x90\0this is a program"u8.ToArray(), null)));
                MfLedger(db, "mail:plan@x", "Course plan", "Made-up Lecturer");
                var row = store.Record("mail:plan@x", "eml:" + eml, MfParts(eml)).Single();
                var (outcome, file) = store.Take(row.Id);
                var again = store.Record("mail:plan@x", "eml:" + eml, MfParts(eml)).Single();
                var written = MfFilesUnder(root).ToList();
                Console.WriteLine($"      {outcome}, {file?.Reason}; read again {again.State}/{again.Reason}; files {written.Count}");
                return Task.FromResult(outcome == MailTakeOutcome.Refused && file?.Reason == "mismatch"
                                       && again is { State: MailFileState.Refused, Reason: "mismatch" } && written.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files store: a Thunderbird mail is found again by its Message-ID after the mailbox moved it; one no longer there leaves the row listed", () =>
        {
            var folder = Stage2Folder("mailfiles-mbox");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                var mbox = Path.Combine(folder, "Inbox");
                const string from = "From - Wed Dec 16 10:00:00 2026\r\n";
                var a = MfMail("a@x", "Hello", ("a.pdf", "application/pdf", MfPdf(2_000, 1), null));
                var b = MfMail("b@x", "CPT113 lab sheet", ("lab.pdf", "application/pdf", lecture, null));
                File.WriteAllText(mbox, from + a + "\r\n" + from + b + "\r\n");
                MfLedger(db, "mail:b@x", "CPT113 lab sheet", "Made-up Lecturer");
                IReadOnlyList<MailPart> parts;
                using (var stream = File.OpenRead(mbox))
                {
                    var at = MailParts.Locate(stream, "b@x")!.Value;
                    stream.Seek(at.From, SeekOrigin.Begin);
                    parts = MailParts.List(stream, at.To - at.From);
                }

                var row = store.Record("mail:b@x", "mbox:" + mbox, parts).Single();
                // the mail program tidies its file: a new mail lands before ours
                var c = MfMail("c@x", "Notes", ("c.pdf", "application/pdf", MfPdf(3_000, 2), null));
                File.WriteAllText(mbox, from + a + "\r\n" + from + c + "\r\n" + from + b + "\r\n");
                var (outcome, file) = store.Take(row.Id);
                var same = file?.State == MailFileState.Taken && MfSha(File.ReadAllBytes(store.FullPath(file)!)) == MfSha(lecture);

                var lost = store.Record("mail:gone@x", "mbox:" + mbox, parts).Single();
                var (missing, still) = store.Take(lost.Id);
                Console.WriteLine($"      after the move: {outcome} {file?.Path} same={same}; not in the mailbox: {missing}, row {still?.State}");
                return Task.FromResult(outcome == MailTakeOutcome.Taken && same && file?.Path == Path.Combine("CPT113", "lab.pdf")
                                       && missing == MailTakeOutcome.MailMissing && still?.State == MailFileState.Listed);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files store: a file the student deleted is listed again and can be taken again; a mail read again keeps taken files; .incoming goes at start", () =>
        {
            var folder = Stage2Folder("mailfiles-deleted");
            try
            {
                var db = Path.Combine(folder, "state", "test.db");
                var root = Path.Combine(folder, "mail-files");
                var store = new MailFileStore(db, root);
                var inbox = Path.Combine(folder, "inbox");
                Directory.CreateDirectory(inbox);
                var ids = new List<long>();
                foreach (var n in new[] { 1, 2 })
                {
                    var eml = Path.Combine(inbox, $"d{n}.eml");
                    File.WriteAllText(eml, MfMail($"d{n}@x", "Seat plan", ("seats.pdf", "application/pdf", lecture, null)));
                    MfLedger(db, $"mail:d{n}@x", "Seat plan", "Made-up Lecturer");
                    var row = store.Record($"mail:d{n}@x", "eml:" + eml, MfParts(eml)).Single();
                    ids.Add(store.Take(row.Id).File!.Id);
                }

                var problems = new List<string>();
                var kept = store.Record("mail:d1@x", "eml:" + Path.Combine(inbox, "d1.eml"), MfParts(Path.Combine(inbox, "d1.eml"))).Single();
                if (kept.State != MailFileState.Taken) problems.Add("reading the mail again forgot the file");
                var path = store.FullPath(store.Get(ids[0])!)!;
                if (!path.EndsWith(Path.Combine("Made-up Lecturer", "seats.pdf"), StringComparison.Ordinal)) problems.Add("folder " + path);
                File.Delete(path);
                var both = ids.Select(id => store.Get(id)!).ToList();
                if (both.Any(f => f.State != MailFileState.Listed || f.Path is not null)) problems.Add("a deleted file still shows as taken");
                if (store.Taken().Count != 0) problems.Add("the list still has it");
                var (outcome, back) = store.Take(ids[1]);
                if (outcome != MailTakeOutcome.Taken || !File.Exists(store.FullPath(back!)!)) problems.Add("taking it again: " + outcome);

                var incoming = Path.Combine(root, MailFileStore.IncomingFolder);
                Directory.CreateDirectory(incoming);
                File.WriteAllText(Path.Combine(incoming, "half.part"), "cut off");
                new MailFileStore(db, root).ClearIncoming();
                if (Directory.Exists(incoming)) problems.Add(".incoming is still there");
                Console.WriteLine("      " + (problems.Count == 0 ? "deleted → listed for both mails → taken again; read again keeps it; .incoming emptied" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });

        await Check("mail files store: the words of a text, calendar or mail file are read in its own encoding (UTF-8, a Chinese notepad's GB18030, UTF-16); a forwarded mail shows its subject, sender and text; a long one is cut and says so; a PDF or a file not taken has none (R20)", () =>
        {
            var folder = Stage2Folder("mailfiles-text");
            try
            {
                System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
                var db = Path.Combine(folder, "state", "test.db");
                var store = new MailFileStore(db, Path.Combine(folder, "mail-files"));
                var inbox = Path.Combine(folder, "inbox");
                Directory.CreateDirectory(inbox);
                var fwd = "From: Made-up Tutor <tutor@cs.example.edu>\r\nSubject: Fwd: room change\r\nDate: Tue, 15 Dec 2026 09:30:00 +0800\r\n"
                          + "MIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nThe tutorial moves to DK B.\r\n";
                var files = new (string Name, string Type, byte[] Bytes, string? Cid)[]
                {
                    ("notes.txt", "text/plain", Encoding.UTF8.GetBytes("Bring a pencil.\r\nRoom DK A."), null),
                    ("week2-zh.txt", "text/plain", Encoding.GetEncoding("GB18030").GetBytes("第二周的讲义在门户上。"), null),
                    ("week3.txt", "text/plain", [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("Week 3 quiz")], null),
                    ("invite.ics", "text/calendar", Encoding.UTF8.GetBytes("BEGIN:VCALENDAR\r\nSUMMARY:Quiz 2\r\nEND:VCALENDAR\r\n"), null),
                    ("room.eml", "application/octet-stream", Encoding.UTF8.GetBytes(fwd), null),
                    ("long.md", "text/markdown", Encoding.UTF8.GetBytes(new string('x', 300)), null),
                    ("slides.pdf", "application/pdf", MfPdf(3_000, 4), null),
                    ("later.txt", "text/plain", Encoding.UTF8.GetBytes("not taken"), null),
                };
                var eml = Path.Combine(inbox, "t1.eml");
                File.WriteAllText(eml, MfMail("t1@x", "ABC123 notes", files));
                MfLedger(db, "mail:t1@x", "ABC123 notes", "Made-up Lecturer");
                var rows = store.Record("mail:t1@x", "eml:" + eml, MfParts(eml));
                foreach (var row in rows.Where(r => r.Name != "later.txt"))
                    if (store.Take(row.Id).Outcome != MailTakeOutcome.Taken) throw new InvalidOperationException(row.Name + " was not taken");
                string? Words(string name, int max = 200) => store.TextOf(rows.Single(r => r.Name == name).Id, max) is { } t ? (t.Cut ? "CUT:" : "") + t.Text : null;
                var problems = new List<string>();
                void Expect(string name, string? want, int max = 200)
                {
                    var got = Words(name, max);
                    if (got != want) problems.Add($"{name}: '{got}'");
                }

                Expect("notes.txt", "Bring a pencil.\nRoom DK A.");
                Expect("week2-zh.txt", "第二周的讲义在门户上。");
                Expect("week3.txt", "Week 3 quiz");
                Expect("invite.ics", "BEGIN:VCALENDAR\nSUMMARY:Quiz 2\nEND:VCALENDAR\n");
                var mail = Words("room.eml") ?? "";
                if (!mail.StartsWith("Fwd: room change\nMade-up Tutor <tutor@cs.example.edu> · 2026-12-15", StringComparison.Ordinal)
                    || !mail.EndsWith("The tutorial moves to DK B.", StringComparison.Ordinal)) problems.Add($"room.eml: '{mail}'");
                Expect("long.md", "CUT:" + new string('x', 100), 100);
                Expect("slides.pdf", null);
                Expect("later.txt", null);
                Console.WriteLine("      " + (problems.Count == 0 ? "UTF-8, GB18030, UTF-16, .ics, a forwarded mail, cut at 100; PDF and a file not taken: none" : string.Join("; ", problems)));
                return Task.FromResult(problems.Count == 0);
            }
            finally { Stage2Drop(folder); }
        });
    }
}
