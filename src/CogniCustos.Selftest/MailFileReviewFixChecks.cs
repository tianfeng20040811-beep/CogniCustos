using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 55 read again on 12-23, line E: two mails with one Message-ID, a mail only partly downloaded, a mailbox held by another
/// program, a read stopped in the middle, a weekly class that has started, all-day and called-off invitations, and dates without a
/// year in a file. Made-up mails and files; nothing is fetched.
/// </summary>
internal static partial class Program
{
    private static async Task MailFileReviewFixChecksAsync()
    {
        const string sep = "From - Wed Dec 16 10:00:00 2026\r\n";

        await Check("mail files review (12-23): with two mails under one Message-ID the file comes from the mail that holds it by name and size, never from the other; none that does leaves the row listed", () =>
        {
            var own = Stage2Folder("mailfiles-twin");
            try
            {
                Directory.CreateDirectory(own);
                var db = Path.Combine(own, "t.db");
                var store = new MailFileStore(db, Path.Combine(own, "mail-files"));
                var box = Path.Combine(own, "Inbox");
                var seats = MfPdf(6_000, 41);
                var other = MfPdf(7_500, 42);
                var teacher = MfMail("same@x", "ABC123 seats", ("seats.pdf", "application/pdf", seats, null));
                File.WriteAllText(box, sep + teacher + "\r\n");
                var origin = new MailOrigin(box, true, 0, new FileInfo(box).Length);
                MfLedger(db, "mail:same@x", "ABC123 seats", "Lecturer");
                var row = store.Record("mail:same@x", MailFileStore.SourceRefOf(origin, "mail:same@x"), MailFileStore.ListParts(origin, "mail:same@x")!).Single();
                // a second mail made to carry the lecturer's Message-ID and file name comes in after it
                File.AppendAllText(box, sep + MfMail("same@x", "ABC123 seats", ("seats.pdf", "application/pdf", other, null)) + "\r\n");
                var (outcome, got) = store.Take(row.Id);
                var right = got is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(store.FullPath(got)!)) == MfSha(seats);
                // only the other one is left: nothing is taken in its place
                store.Remove(row.Id);
                File.WriteAllText(box, sep + MfMail("same@x", "ABC123 seats", ("seats.pdf", "application/pdf", other, null)) + "\r\n");
                var (left, still) = store.Take(row.Id);
                Console.WriteLine($"      two mails: {outcome}, the lecturer's {right}; only the other left: {left}, row {still?.State}");
                return Task.FromResult(outcome == MailTakeOutcome.Taken && right && left == MailTakeOutcome.MailMissing && still is { State: MailFileState.Listed, Path: null });
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files review (12-23): half a file from a mail only partly downloaded is not kept and says so; when the mail is there in full it is taken; a mailbox another program holds is \"not now\", not \"gone\"", () =>
        {
            var own = Stage2Folder("mailfiles-cut");
            try
            {
                Directory.CreateDirectory(own);
                var db = Path.Combine(own, "t.db");
                var root = Path.Combine(own, "mail-files");
                var store = new MailFileStore(db, root);
                var box = Path.Combine(own, "Inbox");
                var pdf = MfPdf(60_000, 43);
                var whole = MfMail("part@x", "ABC123 notes", ("small.pdf", "application/pdf", MfPdf(2_000, 44), null), ("notes.pdf", "application/pdf", pdf, null));
                File.WriteAllText(box, sep + whole[..(whole.Length * 3 / 5)]);
                var origin = new MailOrigin(box, true, 0, new FileInfo(box).Length);
                MfLedger(db, "mail:part@x", "ABC123 notes", "Lecturer");
                var rows = store.Record("mail:part@x", MailFileStore.SourceRefOf(origin, "mail:part@x"), MailFileStore.ListParts(origin, "mail:part@x")!);
                var auto = store.TakeAuto("mail:part@x", new MailFileAllowance());
                var notes = rows.Single(f => f.Name == "notes.pdf");
                var (half, halfRow) = store.Take(notes.Id);
                var files = MfFilesUnder(root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
                File.WriteAllText(box, sep + whole + "\r\n");
                MailTakeOutcome busy;
                using (new FileStream(box, FileMode.Open, FileAccess.Read, FileShare.None)) busy = store.Take(notes.Id).Outcome;
                var (full, fullRow) = store.Take(notes.Id);
                var same = fullRow is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(store.FullPath(fullRow)!)) == MfSha(pdf);
                // a mail whose program left the closing line out is as complete as it will ever be: its last file is taken, padded or not
                var odd = new List<string>();
                foreach (var size in new[] { 5_000, 5_001, 5_002 })
                {
                    var last = MfPdf(size, 46);
                    var open = MfMail($"open{size}@x", "ABC123 open", ("last.pdf", "application/pdf", last, null)).Replace("--b1--\r\n", "", StringComparison.Ordinal);
                    var eml = Path.Combine(own, $"open{size}.eml");
                    File.WriteAllText(eml, open);
                    var at = new MailOrigin(eml, false);
                    MfLedger(db, $"mail:open{size}@x", "ABC123 open", "Lecturer");
                    var one = store.Record($"mail:open{size}@x", MailFileStore.SourceRefOf(at, $"mail:open{size}@x"), MailFileStore.ListParts(at, $"mail:open{size}@x")!).Single();
                    var (how, kept) = store.Take(one.Id);
                    odd.Add($"{size % 3}:{how} {(kept is { State: MailFileState.Taken } && MfSha(File.ReadAllBytes(store.FullPath(kept)!)) == MfSha(last) ? "whole" : "not whole")}");
                }

                Console.WriteLine($"      without a closing line: {string.Join(", ", odd)}");
                Console.WriteLine($"      partly there: auto [{string.Join(", ", auto.Select(f => $"{f.Name}={f.State}"))}], pressed {half}, row {halfRow?.State}, kept [{string.Join(", ", files)}]; held by another program: {busy}; in full: {full}, same {same}");
                return Task.FromResult(auto.Select(f => f.State).SequenceEqual([MailFileState.Taken, MailFileState.Listed]) && half == MailTakeOutcome.Cut && halfRow is { State: MailFileState.Listed }
                                       && files.SequenceEqual(["small.pdf"]) && busy == MailTakeOutcome.Busy && full == MailTakeOutcome.Taken && same && odd.All(o => o.EndsWith("Taken whole", StringComparison.Ordinal)));
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files review (12-23): a long name cut inside an emoji keeps its file: it is still taken when looked up again", () =>
        {
            var own = Stage2Folder("mailfiles-emoji");
            try
            {
                Directory.CreateDirectory(own);
                var db = Path.Combine(own, "t.db");
                var store = new MailFileStore(db, Path.Combine(own, "mail-files"));
                Directory.CreateDirectory(Path.Combine(own, "inbox"));
                var name = new string('a', 95) + "\U0001F4DA" + new string('b', 20) + ".pdf"; // the 96th and 97th characters are one emoji; ".pdf" leaves room for 96
                var file = MfTakeOne(store, db, Path.Combine(own, "inbox"), "emoji@x", "ABC123 book", name, MfPdf(2_000, 45));
                var again = store.Get(file.Id);
                Console.WriteLine($"      name {file.Name.Length} long, half a pair {file.Name.Any(char.IsHighSurrogate) != file.Name.Any(char.IsLowSurrogate)}; looked up again: {again?.State}");
                return Task.FromResult(file.State == MailFileState.Taken && again is { State: MailFileState.Taken } && file.Name.All(c => !char.IsSurrogate(c)));
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files review (12-23): a mail whose read is stopped at its files is read again next time and makes its card once; one begun and never finished makes it without its files being looked into", async () =>
        {
            var own = Stage2Folder("mailfiles-stop");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                File.WriteAllText(Path.Combine(inbox, "a.eml"), MfMail("stop@x", "Final exam", MfLecturer, "", "<p>The final exam details are attached.</p>",
                    ("final.txt", "text/plain", "Final exam: 2026-12-22 10:00 DK A"u8.ToArray(), null)));
                InfoPoller Poller() => new(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"), mail: rt.Mail) { Files = rt.MailFiles };
                var today = new DateTime(2026, 12, 17);
                using var stop = new CancellationTokenSource();
                var stopped = false;
                try
                {
                    InfoPoller.BeforeFileRead = stop.Cancel;   // the student presses stop just when the file is being read
                    try { await Poller().RunAsync(today, stop.Token); }
                    catch (OperationCanceledException) { stopped = true; }
                }
                finally { InfoPoller.BeforeFileRead = null; }

                var none = rt.Gate.Pending().Count;
                var read = (await Poller().RunAsync(today)).Mail!;
                var once = (await Poller().RunAsync(today)).Mail!;
                var card = rt.Gate.Pending().SingleOrDefault();
                var row = rt.Mail.ByKey("mail:stop@x");

                // the program went down while reading it: begun, never finished
                File.WriteAllText(Path.Combine(inbox, "b.eml"), MfMail("down@x", "Midterm exam", MfLecturer, "", "<p>The midterm exam details are attached.</p>",
                    ("mid.txt", "text/plain", "Midterm exam: 2026-12-23 14:00 DK B"u8.ToArray(), null)));
                rt.Raw.MarkIngested("begun|mail:down@x", "inbox");
                var looked = 0;
                InfoPoller.BeforeFileRead = () => looked++;
                MailReadOutcome down;
                try { down = (await Poller().RunAsync(today)).Mail!; }
                finally { InfoPoller.BeforeFileRead = null; }
                Console.WriteLine($"      stopped {stopped}, cards then {none}; read again: new {read.NewMails}, cards {read.Cards}, on {row?.FoundDate}; a third read: new {once.NewMails}; begun before: new {down.NewMails}, cards {down.Cards}, files looked into {looked}, marks left {rt.Raw.WasIngested("begun|mail:down@x")}");
                return stopped && none == 0 && read is { NewMails: 1, Cards: 1 } && row?.FoundDate == "2026-12-22" && once.NewMails == 0 && card is not null
                       && down is { NewMails: 1, Cards: 1 } && looked == 0 && !rt.Raw.WasIngested("begun|mail:down@x");
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files review (12-23): the copy Office converts has no \"from the internet\" mark; the file from the mail keeps its own", () =>
        {
            var own = Stage2Folder("mailfiles-mark");
            try
            {
                Directory.CreateDirectory(own);
                var file = Path.Combine(own, "a.docx");
                var copy = Path.Combine(own, "conv-1.docx");
                File.WriteAllText(file, "PK made up");
                File.WriteAllText(file + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
                CogniCustos.Documents.OfficePdfConverter.PrivateCopy(file, copy);
                var marked = File.Exists(file + ":Zone.Identifier");
                var clean = !File.Exists(copy + ":Zone.Identifier");
                Console.WriteLine($"      the original marked {marked}, the copy without {clean}, same words {File.ReadAllText(copy) == "PK made up"}");
                return Task.FromResult(marked && clean && File.ReadAllText(copy) == "PK made up");
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail files review (12-23): the next time of a repeat is worked out for days and weeks; one that has ended, is monthly or leaves times out gives none", () =>
        {
            IcsEvent Weekly(string rule, bool exceptions = false) => new("Tutorial", new DateTime(2026, 11, 3, 14, 0, 0), new DateTime(2026, 11, 3, 15, 0, 0), false, "", "u") { Repeats = rule, Exceptions = exceptions };
            var today = new DateTime(2026, 12, 17);   // a Thursday; the first time was Tuesday 3 November
            // written in another zone, read on a computer in Malaysia: the weekday and the hour go by the zone it is written in
            var here = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kuala_Lumpur");
            IcsEvent Read(string start, string rule) => IcsReader.Read(MdIcs(MdEvent("z@x", start, null, $"RRULE:{rule}\r\n")), here).Single();
            (string Name, IcsEvent Event, string Want)[] cases =
            [
                ("weekly", Weekly("FREQ=WEEKLY"), "2026-12-22 14:00"), ("every two weeks", Weekly("FREQ=WEEKLY;INTERVAL=2"), "2026-12-29 14:00"),
                ("two days a week", Weekly("FREQ=WEEKLY;BYDAY=TU,TH"), "2026-12-17 14:00"), ("7 times", Weekly("FREQ=WEEKLY;COUNT=7"), "none"), ("8 times", Weekly("FREQ=WEEKLY;COUNT=8"), "2026-12-22 14:00"),
                ("until the 15th", Weekly("FREQ=WEEKLY;UNTIL=20261215T160000Z"), "none"), ("daily", Weekly("FREQ=DAILY;INTERVAL=3"), "2026-12-18 14:00"),
                ("monthly", Weekly("FREQ=MONTHLY"), "none"), ("a time left out", Weekly("FREQ=WEEKLY", true), "none"), ("the second Tuesday", Weekly("FREQ=WEEKLY;BYDAY=2TU"), "none"),
                ("Monday night in New York", Read(";TZID=America/New_York:20261102T200000", "FREQ=WEEKLY;BYDAY=MO"), "2026-12-22 09:00"),
                ("London, begun in summer time", Read(";TZID=Europe/London:20261006T100000", "FREQ=WEEKLY"), "2026-12-22 18:00"),
                ("ends a second before", Read(";TZID=Asia/Kuala_Lumpur:20261103T100000", "FREQ=WEEKLY;UNTIL=20261222T015959Z"), "none"),
                ("its last one is the next", Read(";TZID=Asia/Kuala_Lumpur:20261103T100000", "FREQ=WEEKLY;UNTIL=20261222T020000Z"), "2026-12-22 10:00"),
            ];
            var wrong = cases.Select(c => (c.Name, c.Want, Got: c.Event.NextFrom(today)?.ToString("yyyy-MM-dd HH:mm") ?? "none")).Where(c => c.Got != c.Want).Select(c => $"{c.Name}: {c.Got}, want {c.Want}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} repeats as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail files review (12-23): a weekly class that has started makes a card for its next time; an all-day invitation one all-day entry and no task, over several days on the first; a date without a year is the mail's year", async () =>
        {
            var own = Stage2Folder("mailfiles-invites");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                void Mail(string id, string subject, string file, string type, string text) => File.WriteAllText(Path.Combine(inbox, id + ".eml"),
                    MfMail(id + "@x", subject, MfLecturer, "", "<p>Exam week details are attached.</p>", (file, type, Encoding.UTF8.GetBytes(text), null)));
                Mail("weekly", "Exam tutorial", "invite.ics", "text/calendar", MdIcs(MdEvent("w@x", ":20261103T140000", ":20261103T150000", "RRULE:FREQ=WEEKLY\r\n")));
                Mail("allday", "Exam week", "invite.ics", "text/calendar", MdIcs(MdEvent("d@x", ";VALUE=DATE:20261221", ";VALUE=DATE:20261224")));
                Mail("noyear", "Exam dates", "dates.txt", "text/plain", "Final exam: 14 December 10:00 DK A");
                var poller = new InfoPoller(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"), mail: rt.Mail) { Files = rt.MailFiles };
                await poller.RunAsync(new DateTime(2026, 12, 17));
                string Card(string id)
                {
                    var row = rt.Mail.ByKey($"mail:{id}@x");
                    var proposal = row?.ProposalId is { } p ? rt.Gate.Get(p) : null;
                    return proposal is null ? $"no card ({row?.SkipReason}, date {row?.FoundDate ?? "none"})"
                        : string.Join(" + ", proposal.Changes.Select(c => $"{c.Target} {c.Payload}")) + " | " + row!.DateFrom;
                }

                var weekly = Card("weekly");
                var allday = Card("allday");
                var noyear = Card("noyear");
                // a day two months ago without its year, in a mail of then: it has passed. Counted from the day of reading it would be next year's
                var october = MailFileDates.FindIn(["Quiz 2: 14 October 10:00 DK A"], new DateTime(2026, 12, 17), false, sent: new DateTime(2026, 10, 10));
                Console.WriteLine($"      weekly: {weekly}\n      all day: {allday}\n      no year: {noyear}\n      October: {october.Future.Count} to come, passed {october.Past?.Item.Date:yyyy-MM-dd}");
                return weekly.Contains("\"date\":\"2026-12-22\"", StringComparison.Ordinal) && weekly.Contains("\"start\":\"14:00\"", StringComparison.Ordinal) && MailFileDate.FromJson(weekly[(weekly.LastIndexOf('|') + 2)..]) is { Next: true, Repeats: "WEEKLY" }
                       && !allday.Contains("tasks.add", StringComparison.Ordinal) && allday.Contains("\"date\":\"2026-12-21\",\"start\":\"\",\"end\":\"\"", StringComparison.Ordinal)
                       && MailFileDate.FromJson(allday[(allday.LastIndexOf('|') + 2)..])?.Until == new DateTime(2026, 12, 23)
                       && !noyear.Contains("2027", StringComparison.Ordinal)
                       && october.Future.Count == 0 && october.Past?.Item.Date == new DateTime(2026, 10, 14);
            }
            finally { Stage2Drop(own); }
        });
    }
}
