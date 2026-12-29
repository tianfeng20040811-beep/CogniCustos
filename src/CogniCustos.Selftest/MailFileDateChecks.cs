using System.IO.Compression;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 55, step 6: dates from a mail's invitation and attachments (R15, R16), by rules only; made-up mail and files.</summary>
internal static partial class Program
{
    private static string MdIcs(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//made-up//EN\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";

    private static string MdEvent(string uid, string start, string? end, string extra = "") =>
        $"BEGIN:VEVENT\r\nUID:{uid}\r\nSUMMARY:Midterm review\r\nLOCATION:DK A\r\nDTSTART{start}\r\n"
        + (end is null ? "" : $"DTEND{end}\r\n") + extra + "END:VEVENT\r\n";

    /// <summary>A PDF with a text layer, one line after another on each page (PdfPig writes what it reads).</summary>
    private static byte[] MdPdf(params string[][] pages)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        var font = builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
        foreach (var lines in pages)
        {
            var page = builder.AddPage(595, 842);
            for (var i = 0; i < lines.Length; i++) page.AddText(lines[i], 11, new UglyToad.PdfPig.Core.PdfPoint(50, 780 - 18 * i), font);
        }

        return builder.Build();
    }

    /// <summary>A .docx package with only its document part, made of the given paragraph XML.</summary>
    private static byte[] MdDocx(string body)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var part = zip.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(part.Open(), new UTF8Encoding(false));
            writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                         + body + "</w:body></w:document>");
        }

        return memory.ToArray();
    }

    private static async Task MailFileDateChecksAsync()
    {
        await Check("mail dates (R15): an invitation's one event gives its day, times and place; all-day, a repeat, a cancel, several events, a changed time of the same event, no end, over midnight, an unknown time zone", () =>
        {
            var utc = TimeZoneInfo.Utc;
            MailFileDate? One(params string[] events) => MailFileDates.FromInvite("invite.ics", IcsReader.Read(MdIcs(events), utc));
            var day = new DateTime(2026, 12, 22);
            var cases = new (string Name, MailFileDate? Got, bool Ok)[]
            {
                ("timed", One(MdEvent("a@x", ":20261222T100000Z", ":20261222T113000Z")), false),
                ("all day", One(MdEvent("b@x", ";VALUE=DATE:20261223", ";VALUE=DATE:20261224")), false),
                ("weekly", One(MdEvent("c@x", ":20270105T020000Z", ":20270105T040000Z", "RRULE:FREQ=WEEKLY;COUNT=14\r\n")), false),
                ("daily", One(MdEvent("d@x", ":20261222T100000Z", ":20261222T110000Z", "RRULE:FREQ=DAILY;COUNT=3\r\n")), false),
                ("cancel", MailFileDates.FromInvite("invite.ics", IcsReader.Read(MdIcs(MdEvent("e@x", ":20261222T100000Z", ":20261222T110000Z")).Replace("VERSION:2.0", "VERSION:2.0\r\nMETHOD:CANCEL"), utc)), false),
                ("cancelled", One(MdEvent("f@x", ":20261222T100000Z", ":20261222T110000Z", "STATUS:CANCELLED\r\n")), false),
                ("several", One(MdEvent("g1@x", ":20261222T100000Z", ":20261222T110000Z"), MdEvent("g2@x", ":20261229T100000Z", ":20261229T110000Z")), false),
                ("same uid", One(MdEvent("h@x", ":20261222T100000Z", ":20261222T110000Z", "RRULE:FREQ=WEEKLY;COUNT=4\r\n"),
                    MdEvent("h@x", ":20261229T140000Z", ":20261229T150000Z", "RECURRENCE-ID:20261229T100000Z\r\n")), false),
                ("no end", One(MdEvent("i@x", ":20261222T100000Z", null)), false),
                ("over midnight", One(MdEvent("j@x", ":20261222T230000Z", ":20261223T010000Z")), false),
                ("late, no end", One(MdEvent("k@x", ":20261222T233000Z", null)), false),
                ("unknown zone", One(MdEvent("l@x", ";TZID=Mars/Olympus_Mons:20261222T100000", ";TZID=Mars/Olympus_Mons:20261222T110000")), false),
                ("no event", MailFileDates.FromInvite("invite.ics", IcsReader.Read(MdIcs(), utc)), false),
            };
            bool Ok(string name, MailFileDate? d) => name switch
            {
                "timed" => d is { Source: MailDateSource.Invite, Start: "10:00", End: "11:30", Place: "DK A", EndAssumed: false, Repeats: null, ZoneUnknown: false } && d.Date == day,
                "all day" => d is { Source: MailDateSource.Invite, Start: null, End: null } && d.Date == new DateTime(2026, 12, 23),
                "weekly" => d is { Source: MailDateSource.Invite, Repeats: "WEEKLY", Start: "02:00", End: "04:00" } && d.Date == new DateTime(2027, 1, 5),
                "daily" => d is { Source: MailDateSource.Invite, Repeats: "DAILY" },
                "cancel" or "cancelled" => d is { Source: MailDateSource.InviteCancelled, Date: null },
                "several" => d is { Source: MailDateSource.InviteMany, Count: 2, Date: null },
                "same uid" => d is { Source: MailDateSource.Invite, Start: "10:00", Repeats: "WEEKLY" } && d.Date == day,
                "no end" => d is { Source: MailDateSource.Invite, Start: "10:00", End: "11:00", EndAssumed: true },
                "over midnight" => d is { Source: MailDateSource.Invite, Start: "23:00", End: "23:59" },
                "late, no end" => d is { Source: MailDateSource.Invite, Start: "23:30", End: "23:59", EndAssumed: true },
                "unknown zone" => d is { Source: MailDateSource.Invite, Start: "10:00", End: "11:00", ZoneUnknown: true },
                "no event" => d is null,
                _ => false,
            };
            var wrong = cases.Where(c => !Ok(c.Name, c.Got)).Select(c => $"{c.Name}: {c.Got}").ToList();
            // what the ledger keeps reads back the same
            var kept = new[]
            {
                new MailFileDate(MailDateSource.Invite, "invite.ics") { Repeats = "WEEKLY", ZoneUnknown = true },
                new MailFileDate(MailDateSource.File, "brief.pdf") { Page = 2 },
                new MailFileDate(MailDateSource.FileMany, "plan.pdf", 14) { Files = 2 },
                new MailFileDate(MailDateSource.InviteCancelled, "invite.ics"),
            };
            var back = kept.Select(k => MailFileDate.FromJson(k.ToJson())).ToList();
            var same = back[0] is { Source: MailDateSource.Invite, File: "invite.ics", Repeats: "WEEKLY", ZoneUnknown: true }
                       && back[1] is { Source: MailDateSource.File, Page: 2 } && back[2] is { Source: MailDateSource.FileMany, Count: 14, Files: 2 }
                       && back[3] is { Source: MailDateSource.InviteCancelled } && MailFileDate.FromJson("{\"From\":\"later\"}") is null
                       && MailFileDate.FromJson("not json") is null && MailFileDate.FromJson(null) is null;
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} invitations as expected" : "wrong: " + string.Join(" | ", wrong)) + $"; kept and read back {same}");
            return Task.FromResult(wrong.Count == 0 && same);
        });

        await Check("mail dates (R16): the one dated item in a file's first five pages, with its page and hall; a 14-item plan is counted, not filled; past items, page six and after 20 000 characters are not read", () =>
        {
            var today = new DateTime(2026, 12, 17);
            var brief = MailFileDates.ItemsIn(["ABC123 Software Engineering\nCourse information", "Assessment\nFinal exam: 2026-12-22 10:00 DK A\nBring your student card."], today);
            var plan = MailFileDates.ItemsIn([string.Join("\n", Enumerable.Range(1, 14).Select(k => $"Week {k}: {new DateTime(2027, 1, 4).AddDays(7 * (k - 1)):yyyy-MM-dd} lab {k}"))], today);
            var past = MailFileDates.ItemsIn(["Quiz 1: 2026-12-10 09:00\nQuiz 2: 2026-12-15 09:00 DK B"], today);
            var sixth = MailFileDates.ItemsIn([.. Enumerable.Range(1, 5).Select(p => $"Page {p} of notes"), "Final exam: 2026-12-22 10:00 DK A"], today);
            var long1 = MailFileDates.ItemsIn([new string('x', 20_000) + "\nFinal exam: 2026-12-22 10:00 DK A"], today);
            var hall = MailFileDates.ItemsIn(["Lab test on 2026-12-23 14:00 at Dewan Kuliah B"], today);
            var one = MailFileDates.FromFiles([("brief.pdf", true, brief), ("other.pdf", true, past)]);
            var many = MailFileDates.FromFiles([("plan.pdf", true, plan)]);
            var two = MailFileDates.FromFiles([("a.pdf", true, brief), ("b.txt", false, hall)]);
            var text = MailFileDates.FromFiles([("brief.txt", false, brief)]);
            var none = MailFileDates.FromFiles([("old.pdf", true, past)]);
            var b = brief.SingleOrDefault();
            var ok = b is { Start: "10:00", Place: "DK A", Page: 2 } && b.Date == new DateTime(2026, 12, 22) && b.Line.Contains("Final exam: 2026-12-22 10:00", StringComparison.Ordinal)
                     && plan.Count == 14 && plan.All(i => i.Start is null) && past.Count == 0 && sixth.Count == 0 && long1.Count == 0
                     && hall.SingleOrDefault() is { Place: "Dewan Kuliah B", Start: "14:00" }
                     && one is { Source: MailDateSource.File, File: "brief.pdf", Page: 2, Start: "10:00", Place: "DK A" } && one.Date == new DateTime(2026, 12, 22)
                     && many is { Source: MailDateSource.FileMany, File: "plan.pdf", Count: 14, Files: 1, Date: null }
                     && two is { Source: MailDateSource.FileMany, Count: 2, Files: 2 } && text is { Source: MailDateSource.File, Page: 0 } && none is null;
            Console.WriteLine($"      brief {brief.Count} ({b?.Date:yyyy-MM-dd} {b?.Start} {b?.Place} p.{b?.Page}), plan {plan.Count}, past {past.Count}, page six {sixth.Count}, long {long1.Count}, hall '{hall.FirstOrDefault()?.Place}'; " +
                              $"one {one?.Source} p.{one?.Page}, many {many?.Source} {many?.Count}, two {two?.Source} {two?.Count}/{two?.Files}, text p.{text?.Page}, none {none is null}");
            return Task.FromResult(ok);
        });

        await Check("mail dates (R16): a docx is read from its package without Word; Word's page marks make the pages (a typed break and its mark are one); a package without the document part, or not a package, gives nothing", () =>
        {
            var own = Stage2Folder("maildates-docx");
            try
            {
                Directory.CreateDirectory(own);
                var docx = Path.Combine(own, "brief.docx");
                File.WriteAllBytes(docx, MdDocx(
                    "<w:p><w:r><w:t>ABC123 brief</w:t></w:r></w:p>"
                    + "<w:p><w:r><w:t xml:space=\"preserve\">Part </w:t></w:r><w:r><w:t>one</w:t></w:r><w:r><w:tab/><w:t>tab</w:t></w:r></w:p>"
                    + "<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>"
                    + "<w:p><w:r><w:lastRenderedPageBreak/><w:t>Final exam: 2026-12-22 10:00 DK A</w:t></w:r></w:p>"
                    + "<w:p><w:r><w:lastRenderedPageBreak/><w:t>Page three</w:t></w:r></w:p>"));
                var plain = Path.Combine(own, "plain.docx");
                File.WriteAllBytes(plain, MdDocx("<w:p><w:r><w:t>Final exam: 2026-12-22 10:00 DK A</w:t></w:r></w:p>"));
                var notZip = Path.Combine(own, "notzip.docx");
                File.WriteAllText(notZip, "hello");
                var noPart = Path.Combine(own, "nopart.docx");
                using (var zip = ZipFile.Open(noPart, ZipArchiveMode.Create)) zip.CreateEntry("word/other.xml");
                var read = DocxText.Read(docx);
                var flat = DocxText.Read(plain);
                var items = read is { } r ? MailFileDates.ItemsIn(r.Pages, new DateTime(2026, 12, 17)) : [];
                var ok = read is { Paged: true, Pages.Count: 3 } && read.Value.Pages[0].Contains("Part one\ttab", StringComparison.Ordinal)
                         && read.Value.Pages[1].Contains("Final exam", StringComparison.Ordinal) && read.Value.Pages[2].Contains("Page three", StringComparison.Ordinal)
                         && items.SingleOrDefault() is { Page: 2, Start: "10:00" } && flat is { Paged: false, Pages.Count: 1 }
                         && DocxText.Read(notZip) is null && DocxText.Read(noPart) is null;
                Console.WriteLine($"      pages {read?.Pages.Count} (paged {read?.Paged}), item page {items.FirstOrDefault()?.Page}; one page {flat?.Pages.Count} (paged {flat?.Paged}); not a package {DocxText.Read(notZip) is null}, no part {DocxText.Read(noPart) is null}");
                return Task.FromResult(ok);
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail dates (R15, R16): reading mail, an invitation sets the card's time and place over the mail's words; one attachment date fills a mail without one; a 14-item plan is only counted; a mail with its own date reads no file", async () =>
        {
            var own = Stage2Folder("maildates-read");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                void Write(string file, string mail) => File.WriteAllText(Path.Combine(inbox, file), mail);
                var invite = Encoding.UTF8.GetBytes(MdIcs(MdEvent("r1@x", ":20261222T100000", ":20261222T113000")));
                Write("i1.eml", MfMail("i1@x", "ABC123 midterm review", MfLecturer, "", "<p>It was first planned for 2026-12-23 15:00. The time is in the invitation.</p>",
                    ("invite.ics", "text/calendar", invite, null)));
                Write("f1.eml", MfMail("f1@x", "ABC123 final exam", MfLecturer, "", "<p>The details are in the attached file.</p>",
                    ("final.pdf", "application/pdf", MdPdf(["ABC123 Final exam", "Read all of it."], ["Final exam: 2026-12-22 10:00 DK A", "Bring your student card."]), null)));
                Write("p1.eml", MfMail("p1@x", "ABC123 assignment plan", MfLecturer, "", "<p>The plan for next term is attached.</p>",
                    ("plan.pdf", "application/pdf", MdPdf(Enumerable.Range(1, 14).Select(k => $"Week {k}: {new DateTime(2027, 1, 4).AddDays(7 * (k - 1)):yyyy-MM-dd} lab {k}").ToArray()), null)));
                Write("n1.eml", MfMail("n1@x", "ABC123 quiz", MfLecturer, "", "<p>Quiz on 2026-12-21 09:00. Venue: DK B.</p>",
                    ("notes.pdf", "application/pdf", MdPdf(["Final exam: 2026-12-22 10:00 DK A"]), null)));
                var poller = new InfoPoller(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
                    mail: rt.Mail, important: () => ([], null)) { Files = rt.MailFiles };
                var read = (await poller.RunAsync(new DateTime(2026, 12, 17))).Mail!;
                string Block(string id)
                {
                    var facts = rt.Mail.ByKey($"mail:{id}@x");
                    var proposal = facts?.ProposalId is { } pid ? rt.Gate.Get(pid) : null;
                    var block = proposal?.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd);
                    var task = proposal?.Changes.FirstOrDefault(c => c.Target == BuiltinTools.TargetTasksAdd);
                    string F(Change? c, string name) => c is null ? "-" : JsonDocument.Parse(c.Payload).RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "-";
                    return $"{F(block, "date")} {F(block, "start")}-{F(block, "end")} @{F(block, "place")} due {F(task, "due")} from {MailFileDate.FromJson(facts?.DateFrom)?.Source.ToString() ?? "-"}";
                }

                int? Found(string id) => rt.MailFiles.OfMail($"mail:{id}@x").FirstOrDefault()?.DatesFound;
                var said = new[] { "i1", "f1", "p1", "n1" }.ToDictionary(id => id, Block);
                var f1 = rt.Mail.ByKey("mail:f1@x");
                var page = MailFileDate.FromJson(f1?.DateFrom)?.Page;
                Console.WriteLine("      " + string.Join("; ", said.Select(s => $"{s.Key}: {s.Value}")) + $"; f1 page {page}, words '{f1?.Evidence}'; found f1 {Found("f1")}, p1 {Found("p1")}, n1 {Found("n1")?.ToString() ?? "not read"}; cards {read.Cards}, taken {read.FilesTaken}");
                return said["i1"] == "2026-12-22 10:00-11:30 @DK A due 2026-12-22 from Invite"
                       && said["f1"] == "2026-12-22 10:00-11:00 @DK A due 2026-12-22 from File"
                       && said["p1"] == "- --- @- due - from FileMany"
                       && said["n1"] == "2026-12-21 09:00-10:00 @DK B due 2026-12-21 from -"
                       && page == 2 && f1?.Evidence?.Contains("Final exam: 2026-12-22 10:00", StringComparison.Ordinal) == true
                       && Found("f1") == 1 && Found("p1") == 14 && Found("n1") is null && read is { Cards: 4, FilesTaken: 4 };
            }
            finally { Stage2Drop(own); }
        });
    }
}
