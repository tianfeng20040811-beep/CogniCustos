using System.Security.Cryptography;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 55: the files in a mail are found, judged and decoded; every mail here is made up.</summary>
internal static partial class Program
{
    private static async Task MailFileChecksAsync()
    {
        static Stream Raw(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));
        static string B64(byte[] bytes, string end) => string.Concat(Convert.ToBase64String(bytes).Chunk(76).Select(c => new string(c) + end));
        static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        static byte[] Pdf(int size, int seed)
        {
            var bytes = new byte[size];
            new Random(seed).NextBytes(bytes);
            "%PDF-1.4\n"u8.CopyTo(bytes);
            return bytes;
        }

        static byte[] Png(int width, int height)
        {
            var b = new byte[64];
            ((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52]).CopyTo(b);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), width);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), height);
            return b;
        }

        // a teacher's mail: text and HTML (with a pasted timetable and a logo), a PDF, a Chinese name, a text file, an invitation
        static string Mail(byte[] pdf, byte[] sheet, string n)
        {
            var text = string.Join("\n",
                "From: \"ABC123 Lecturer\" <abc123@cs.example.edu>", "Subject: ABC123 files", "Date: Wed, 16 Dec 2026 10:00:00 +0800",
                "Message-ID: <files-1@mail.example.edu>", "Importance: high", "MIME-Version: 1.0",
                "Content-Type: multipart/mixed;", "\tboundary=\"out-1\"", "", "This is a multi-part message.",
                "--out-1", "Content-Type: multipart/related; boundary=\"in-2\"", "",
                "--in-2", "Content-Type: multipart/alternative; boundary=in-3", "",
                "--in-3", "Content-Type: text/plain; charset=utf-8", "", "Files attached.", "",
                "--in-3", "Content-Type: text/html; charset=utf-8", "Content-Transfer-Encoding: quoted-printable", "",
                "<p>Files attached.</p><img src=3D\"cid:table@x\"><img src=3D\"cid:logo@x\">", "--in-3--", "",
                "--in-2", "Content-Type: image/png; name=\"image001.png\"", "Content-ID: <table@x>", "Content-Transfer-Encoding: base64", "",
                B64(Png(1200, 800), "\n") + "--in-2", "Content-Type: image/png; name=\"image002.png\"", "Content-Disposition: inline", "Content-ID: <logo@x>",
                "Content-Transfer-Encoding: base64", "", B64(Png(120, 40), "\n") + "--in-2--", "",
                "--out-1", "Content-Type: application/pdf; name=\"seat plan.pdf\"", "Content-Disposition: inline; filename=\"seat plan.pdf\"", "Content-Id: <phone@x>",
                "Content-Transfer-Encoding: base64", "", B64(pdf, "\n") + "--out-1",
                "Content-Type: application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "Content-Disposition: attachment;",
                " filename*=utf-8''%E8%80%83%E5%9C%BA%E5%AE%89%E6%8E%92.xlsx", "Content-Transfer-Encoding: base64", "", B64(sheet, "\n") + "--out-1",
                "Content-Type: text/plain; charset=utf-8; name=notes.txt", "Content-Disposition: attachment; filename=notes.txt", "Content-Transfer-Encoding: quoted-printable", "",
                "Week 13 =E2=80=93 bring a calcu=", "lator", "second line", "--out-1", "Content-Type: text/calendar; method=REQUEST; charset=utf-8", "",
                "BEGIN:VCALENDAR", "BEGIN:VEVENT", "DTSTART:20261218T060000Z", "END:VEVENT", "END:VCALENDAR", "--out-1--", "");
            return n == "\n" ? text : text.Replace("\n", n);
        }

        var pdfBytes = Pdf(300_001, 1);
        var sheetBytes = new byte[5000];
        new Random(2).NextBytes(sheetBytes);
        "PK\x03\x04"u8.CopyTo(sheetBytes);

        await Check("mail files: every file of a nested mail is found with its name, size and kind; LF and CRLF, with and without the mbox line", () =>
        {
            foreach (var end in new[] { "\n", "\r\n" })
                foreach (var lead in new[] { "", "From - Wed Dec 16 10:00:00 2026" + end })
                {
                    var files = MailParts.List(Raw(lead + Mail(pdfBytes, sheetBytes, end)));
                    if (files.Count != 6) return Task.FromResult(false);
                    if (files[0] is not { Name: "image001.png", InText: true, Width: 1200, Height: 800 } || files[1] is not { InText: true, Width: 120, Height: 40 }) return Task.FromResult(false);
                    if (files[2] is not { Name: "seat plan.pdf", InText: false, Type: "application/pdf", Bytes: 300_001 }) return Task.FromResult(false);
                    if (files[3] is not { Name: "考场安排.xlsx", Bytes: 5000 } || files[4].Name != "notes.txt" || files[5] is not { Name: "invite.ics", Type: "text/calendar" }) return Task.FromResult(false);
                }

            return Task.FromResult(true);
        });

        await Check("mail files: a file comes out byte for byte (base64, quoted-printable), and one over the limit does not", () =>
        {
            foreach (var end in new[] { "\n", "\r\n" })
            {
                var mail = Mail(pdfBytes, sheetBytes, end);
                using var pdf = new MemoryStream();
                if (MailParts.Copy(Raw(mail), 2, pdf, 1 << 20) is not { } got || got.Sha256 != Sha(pdfBytes) || got.Bytes != pdfBytes.Length || !pdf.ToArray().AsSpan().SequenceEqual(pdfBytes)) return Task.FromResult(false);
                using var sheet = new MemoryStream();
                if (MailParts.Copy(Raw(mail), 3, sheet, 1 << 20)?.Sha256 != Sha(sheetBytes)) return Task.FromResult(false);
                using var note = new MemoryStream();
                if (MailParts.Copy(Raw(mail), 4, note, 1 << 20) is null || Encoding.UTF8.GetString(note.ToArray()) != "Week 13 – bring a calculator" + end + "second line") return Task.FromResult(false);
                if (MailParts.Copy(Raw(mail), 2, new MemoryStream(), 300_000) is not null || MailParts.Copy(Raw(mail), 9, new MemoryStream(), 1 << 20) is not null) return Task.FromResult(false);
            }

            return Task.FromResult(true);
        });

        await Check("mail files: one base64 line of 4 MB, a mail that is a file itself, a cut-off mail and a detached file", () =>
        {
            var big = Pdf(3_000_000, 3);
            var one = "From: a@b.example\nContent-Type: application/pdf; name=big.pdf\nContent-Transfer-Encoding: base64\n\n" + Convert.ToBase64String(big);
            if (MailParts.List(Raw(one)) is not [{ Name: "big.pdf", Bytes: 3_000_000 }]) return Task.FromResult(false);
            using var copy = new MemoryStream();
            if (MailParts.Copy(Raw(one), 0, copy, 1 << 25)?.Sha256 != Sha(big)) return Task.FromResult(false);
            var cut = Mail(pdfBytes, sheetBytes, "\n");
            if (MailParts.List(Raw(cut[..(cut.Length / 2)])) is not { Count: 3 } half || half[2].Bytes >= 300_001) return Task.FromResult(false);
            const string detached = "Content-Type: multipart/mixed; boundary=b\n\n--b\nContent-Type: text/plain\n\nHi\n--b\nContent-Type: text/x-moz-deleted; name=\"Deleted: plan.pdf\"\n\nYou deleted an attachment.\n--b--\n";
            return Task.FromResult(MailParts.List(Raw(detached)) is [{ Gone: true } gone] && MailFileRules.Judge(gone) == MailFileVerdict.Gone
                                   && MailParts.Copy(Raw(detached), 0, new MemoryStream(), 1 << 20) is null);
        });

        await Check("mail files: the mail is found again in a mailbox by its Message-ID, not by an answer that names it", () =>
        {
            static string Short(string id, string more) => $"From - Wed Dec 16 09:00:00 2026\nFrom: x@y.example\nMessage-ID: <{id}>\n{more}\nBody of {id}\n\n";
            var box = Short("a@x", "References: <files-1@mail.example.edu>\n") + "From - Wed Dec 16 10:00:00 2026\n" + Mail(pdfBytes, sheetBytes, "\n") + "\n" + Short("b@x", "In-Reply-To: <files-1@mail.example.edu>\n");
            using var stream = Raw(box);
            if (MailParts.Locate(stream, "files-1@mail.example.edu") is not { } found || MailParts.Locate(stream, "none@x") is not null) return Task.FromResult(false);
            stream.Seek(found.From, SeekOrigin.Begin);
            using var pdf = new MemoryStream();
            return Task.FromResult(MailParts.Copy(stream, 2, pdf, 1 << 20, found.To - found.From)?.Sha256 == Sha(pdfBytes)
                                   && MailParts.Locate(stream, "a@x") is { From: 0 } && MailParts.Locate(stream, "b@x")?.To == stream.Length);
        });

        await Check("mail files: only the allowed kinds are taken, by the last extension, and the first bytes must agree with the name", () =>
        {
            static MailFileVerdict Of(string name, long bytes = 1000, string type = "application/octet-stream") => MailFileRules.Judge(new MailPart(0, name, type, bytes));
            return Task.FromResult(
                Of("plan.pdf") == MailFileVerdict.Take && Of("PLAN.PDF") == MailFileVerdict.Take && Of("课表.xlsx") == MailFileVerdict.Take && Of("invite.ics") == MailFileVerdict.Take
                && Of("notice.pdf.exe") == MailFileVerdict.Program && Of("notice.pdf ") == MailFileVerdict.Take && Of("a.lnk") == MailFileVerdict.Program && Of("marks.xlsm") == MailFileVerdict.Macros
                && Of("winmail.dat", type: "application/ms-tnef") == MailFileVerdict.Gone && Of("model.blend") == MailFileVerdict.Unknown && Of("film.pdf", 26L << 20) == MailFileVerdict.TooLarge
                && Of("notice\u202Efdp.exe") == MailFileVerdict.Program
                && MailFileRules.ContentMatches("a.pdf", "%PDF-1.7"u8) && !MailFileRules.ContentMatches("a.pdf", "MZ\x90"u8) && MailFileRules.ContentMatches("a.docx", "PK\x03\x04"u8)
                && !MailFileRules.ContentMatches("a.txt", "MZ\0\0"u8) && MailFileRules.ContentMatches("a.png", Png(1, 1)));
        });

        await Check("mail files: a stranger's file name becomes a plain name on this computer", () => Task.FromResult(
            MailFileRules.SafeName(@"..\..\Start Menu\evil.pdf") == "evil.pdf" && MailFileRules.SafeName("C:/x/plan.pdf") == "plan.pdf" && MailFileRules.SafeName("a\u202Efdp.exe") == "afdp.exe"
            && MailFileRules.SafeName("CON.pdf") == "_CON.pdf" && MailFileRules.SafeName("plan.pdf. .") == "plan.pdf" && MailFileRules.SafeName("a:b?.pdf") == "a_b_.pdf"
            && MailFileRules.SafeName("") == "attachment" && MailFileRules.SafeName(".pdf") is "attachment.pdf" or "pdf" && MailFileRules.SafeName(new string('长', 300) + ".pptx") is { Length: 100 } cut && cut.EndsWith(".pptx", StringComparison.Ordinal)));

        await Check("mail files: an invitation's time is read in this computer's time; all day, length, cancelled, repeats, unknown zone", () =>
        {
            var here = TimeZoneInfo.CreateCustomTimeZone("here", TimeSpan.FromHours(8), "here", "here");
            static string Ics(string lines, string top = "") => "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" + top + "BEGIN:VTIMEZONE\r\nTZID:X\r\nBEGIN:STANDARD\r\nDTSTART:16010101T000000\r\nEND:STANDARD\r\nEND:VTIMEZONE\r\nBEGIN:VEVENT\r\nUID:u1\r\n" + lines
                                                     + "\r\nBEGIN:VALARM\r\nTRIGGER:-PT15M\r\nDESCRIPTION:Reminder\r\nEND:VALARM\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
            IcsEvent? One(string lines, string top = "") => IcsReader.Read(Ics(lines, top), here) is [var e] ? e : null;
            var utc = One("SUMMARY:ABC123 group\r\n  discussion\\, week 13\r\nDTSTART:20261218T060000Z\r\nDTEND:20261218T080000Z\r\nLOCATION:DK2\\nLevel 1");
            var zoned = One("SUMMARY:Talk\r\nDTSTART;TZID=\"Asia/Tokyo\":20261218T150000\r\nDURATION:PT1H30M");
            var day = One("SUMMARY:Holiday\r\nDTSTART;VALUE=DATE:20261225\r\nDTEND;VALUE=DATE:20261226\r\nRRULE:FREQ=YEARLY");
            var off = One("SUMMARY:Class\r\nDTSTART:20261218T140000", "METHOD:CANCEL\r\n");
            var odd = One("SUMMARY:Lab\r\nDTSTART;TZID=Nowhere/Land:20261218T140000\r\nDTEND;TZID=Nowhere/Land:20261218T130000");
            return Task.FromResult(
                utc is { Title: "ABC123 group discussion, week 13", Place: "DK2 Level 1", AllDay: false, Cancelled: false, Repeats: null, Uid: "u1" } && utc.Start == new DateTime(2026, 12, 18, 14, 0, 0) && utc.End == new DateTime(2026, 12, 18, 16, 0, 0)
                && zoned is not null && zoned.Start == new DateTime(2026, 12, 18, 14, 0, 0) && zoned.End == new DateTime(2026, 12, 18, 15, 30, 0)
                && day is { AllDay: true, Repeats: "FREQ=YEARLY" } && day.Start == day.End
                && off is { Cancelled: true, End: null } && odd is { ZoneUnknown: true, End: null } && odd.Start.Hour == 14
                && IcsReader.Read("not a calendar").Count == 0 && IcsReader.Read(null).Count == 0);
        });
    }
}
