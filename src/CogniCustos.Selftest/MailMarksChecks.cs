using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 55, step 6c (R18, R19): what the sender marked in a mail's HTML, by rule only (line E's rulings ㉒–㉖ of 12-17), and
/// how it is stored with the sender's own mark. Made-up mail only; nothing real is read.
/// </summary>
internal static partial class Program
{
    /// <summary>Unmarked words around a test passage, so that the share stays well under 30 % (124 characters counted).</summary>
    private const string MkFiller = "The quiz is closed book and lasts forty minutes. Please arrive early so that we can start on time, "
                                    + "and keep your phone in your bag during the whole quiz.";

    private static string MkAround(string marked) => $"<html><body><p>{MkFiller}</p><p>{marked}</p><p>{MkFiller}</p></body></html>";

    private static string MkSaid(IReadOnlyList<string> found) => "[" + string.Join(" | ", found) + "]";

    private static async Task MailMarksChecksAsync()
    {
        await Check("mail marks (R18): bold, red, mark and strong are read from the HTML version while the text stays the plain one; at most three, in the mail's order", () =>
        {
            var mail = string.Join("\r\n",
                "From: ABC123 Lecturer <lecturer@cs.example.edu>", "Subject: ABC123 this week", "Importance: high", "MIME-Version: 1.0",
                "Content-Type: multipart/alternative; boundary=\"alt\"", "",
                "--alt", "Content-Type: text/plain; charset=utf-8", "",
                "Dear students,", "",
                "Quiz 2 is moved to Friday 10:00 in DK B. Please bring your student card and a calculator. The quiz covers chapters 3 to 5. Late arrivals lose ten minutes.",
                "", MkFiller, "", MkFiller, "", "ABC123 Lecturer",
                "--alt", "Content-Type: text/html; charset=utf-8", "",
                "<html><body><p>Dear students,</p><p><b>Quiz 2 is moved to Friday 10:00 in DK B.</b> Please <span style=\"color:#ff0000\">bring your student card</span> "
                + "and a calculator. The quiz covers <mark>chapters 3 to 5</mark>. Late arrivals lose <strong>ten minutes</strong>.</p>"
                + $"<p>{MkFiller}</p><p>{MkFiller}</p><p>ABC123 Lecturer</p></body></html>",
                "--alt--", "");
            var parsed = MailMessageParser.Parse(mail);
            // words between the marks keep them apart (only white space between two marks makes them one passage, ruling ㉓)
            string[] want = ["Quiz 2 is moved to Friday 10:00 in DK B.", "bring your student card", "chapters 3 to 5"];
            var ok = parsed.Marked.SequenceEqual(want) && !parsed.BodyWasHtml && parsed.Body.Contains("DK B. Please bring", StringComparison.Ordinal) && !parsed.Body.Contains('<')
                     && parsed.SenderFlag == "high";
            Console.WriteLine($"      marked {MkSaid(parsed.Marked)}; body from html {parsed.BodyWasHtml}; flag {parsed.SenderFlag}");
            return Task.FromResult(ok);
        });

        await Check("mail marks (R18): not a highlight: under 8 characters, a label, a link's words, a heading, the title again, a signature, a closing, a reply's quote; a Google Docs paste is not bold; a forward's words and a link inside a sentence count", () =>
        {
            const string title = "ABC123 Quiz 2 moved to Friday";
            var cases = new (string Name, string Html, string[] Want)[]
            {
                ("short", "<b>Note</b> the room.", []),
                ("label", "<b>Venue and time:</b> DK B, 10:00", []),
                ("link", "<a href=\"https://lms.example.edu/quiz\"><b>Open the quiz page here</b></a>", []),
                ("address", "<b>https://lms.example.edu/abc123/quiz2</b>", []),
                ("link in a sentence", "<b>Register at <a href=\"https://portal.example.edu\">the portal</a> by Friday noon</b>", ["Register at the portal by Friday noon"]),
                ("heading", "<h2><b>Week 5 announcement for all</b></h2>", []),
                ("title again", "<b>Quiz 2 moved to Friday</b>", []),
                ("signature box", "<div class=\"gmail_signature\"><b>Dr. A. Made-up, Lecturer</b></div>", []),
                ("signature line", "--<br><b>Dr. A. Made-up, Lecturer</b>", []),
                ("closing", "Best regards,<br><b>Dr. A. Made-up, Lecturer</b>", []),
                ("closing zh", "谢谢！<br><b>陈老师，计算机学院讲师</b>", []),
                ("blockquote", "<blockquote type=\"cite\"><b>My question about the Quiz 2 timing</b></blockquote>", []),
                ("reply line", "On Mon, 14 Dec 2026 at 10:00, Student wrote:<br><b>Can the quiz be moved please</b>", []),
                ("docs paste", "<b style=\"font-weight:normal;\" id=\"docs-internal-guid-1\"><span style=\"font-weight:400\">The plan for next week is ready.</span> "
                               + "<span style=\"font-weight:700\">Submit the form by Friday noon.</span></b>", ["Submit the form by Friday noon."]),
                ("forward", "<div class=\"gmail_quote\">---------- Forwarded message ---------<br>From: Exam Office<br><b>The exam hall is now DK A.</b></div>",
                    ["The exam hall is now DK A."]),
            };
            var wrong = cases.Select(c => (c.Name, Got: MailMarks.Of(MkAround(c.Html), title), c.Want))
                .Where(c => !c.Got.SequenceEqual(c.Want)).Select(c => $"{c.Name}: {MkSaid(c.Got)}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} cases as expected" : "wrong: " + string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail marks (R18): over 30 % marked is the mail's style; no HTML, none; a long passage ends at its sentence or a space; spaces join runs, a run inside a run is one, entities are read, Chinese counts by character", () =>
        {
            const string longText = "Bring your laptop with the lab software installed and charged. The lab starts at two and ends at five. "
                                    + "Each group hands in one report at the end of the session, so agree on one writer before you come.";
            const string noStop = "Bring your laptop with the lab software installed and charged and come early so we can start on time and "
                                  + "finish the whole session before five in the evening";
            var five = string.Concat(Enumerable.Repeat($"<p>{MkFiller}</p>", 5));
            var cases = new (string Name, IReadOnlyList<string> Got, string[] Want)[]
            {
                ("all bold", MailMarks.Of($"<b><p>{MkFiller}</p><p>{MkFiller}</p></b>"), []),
                ("most bold", MailMarks.Of($"<p><b>{MkFiller}</b></p><p>{MkFiller[..60]}</p>"), []),
                ("long", MailMarks.Of($"<p><b>{longText}</b></p>{five}"), ["Bring your laptop with the lab software installed and charged. The lab starts at two and ends at five."]),
                ("no stop", MailMarks.Of($"<p><b>{noStop}</b></p>{five}"),
                    ["Bring your laptop with the lab software installed and charged and come early so we can start on time and finish the…"]),
                ("joined", MailMarks.Of(MkAround("<b>Quiz 2</b> <b>moved to Friday</b>")), ["Quiz 2 moved to Friday"]),
                ("nested", MailMarks.Of(MkAround("<b><span style=\"color:red\">Bring your own laptop</span></b>")), ["Bring your own laptop"]),
                ("entities", MailMarks.Of(MkAround("<b>Quiz&nbsp;2 &amp; Quiz 3 are moved</b>")), ["Quiz 2 & Quiz 3 are moved"]),
                ("zh", MailMarks.Of(MkAround("<b>期中考试改到周五上午九点</b>，<b>重要</b>。<b>地点：</b>DK A")), ["期中考试改到周五上午九点"]),
                ("plain only", MailMessageParser.Parse("From: a@b.example\r\nSubject: s\r\nContent-Type: text/plain\r\n\r\n*Quiz 2 is moved to Friday*").Marked, []),
                ("empty", MailMarks.Of(""), []),
            };
            var wrong = cases.Where(c => !c.Got.SequenceEqual(c.Want)).Select(c => $"{c.Name}: {MkSaid(c.Got)}").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} cases as expected" : "wrong: " + string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail marks (R18): red is red (named, #rgb, rgb(), <font>), orange, dark blue, black and grey are not; a background on words counts, white, transparent, light grey and a paragraph's background do not", () =>
        {
            const string words = "The quiz starts at nine sharp";
            var cases = new (string Html, bool Want)[]
            {
                ($"<span style=\"color:#ff0000\">{words}</span>", true), ($"<span style=\"color: red\">{words}</span>", true),
                ($"<span style=\"color:rgb(220, 20, 60)\">{words}</span>", true), ($"<font color=\"#c00000\">{words}</font>", true),
                ($"<span style=\"color:darkred !important\">{words}</span>", true), ($"<span style=\"COLOR: #E74C3C\">{words}</span>", true),
                ($"<p style=\"color:#f00\">{words}</p>", true),
                ($"<span style=\"color:#ff6600\">{words}</span>", false), ($"<span style=\"color:#1F497D\">{words}</span>", false),
                ($"<span style=\"color:#000000\">{words}</span>", false), ($"<span style=\"color: rgb(128,128,128)\">{words}</span>", false),
                ($"<span style=\"background-color:#ffff00\">{words}</span>", true), ($"<span style=\"background: yellow; mso-highlight: yellow\">{words}</span>", true),
                ($"<span style=\"background-color: rgb(255, 250, 165)\">{words}</span>", true), ($"<mark>{words}</mark>", true),
                ($"<span style=\"background-color:#ffffff\">{words}</span>", false), ($"<span style=\"background-color: transparent\">{words}</span>", false),
                ($"<span style=\"background:#f2f2f2\">{words}</span>", false), ($"<p style=\"background:#ffeb9c\">{words}</p>", false),
                ($"<td style=\"background-color:#ffff00\">{words}</td>", false), ($"<mark style=\"background:transparent\">{words}</mark>", false),
                ($"<span style=\"background-color:rgba(255,255,0,0)\">{words}</span>", false), ($"<u>{words}</u>", false), ($"<i>{words}</i>", false),
            };
            var wrong = cases.Where(c => MailMarks.Of(MkAround(c.Html)).SequenceEqual([words]) != c.Want).Select(c => c.Html).ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} colours and tags as expected" : "wrong: " + string.Join(" ; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail marks (R18, R19): a read stores what the sender marked and the sender's own mark (an advert's too, shown or not is the window's rule); a mail without marks stores none", async () =>
        {
            var own = Stage2Folder("mailmarks-read");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                void Write(string file, string mail) => File.WriteAllText(Path.Combine(inbox, file), mail);
                Write("k1.eml", MfMail("k1@x", "ABC123 Quiz 2", MfLecturer, "X-Priority: 1 (Highest)\r\n",
                    MkAround("<b>Quiz 2 is moved to Friday 10:00 in DK B.</b>")));
                Write("k2.eml", MfMail("k2@x", "ABC123 notes", MfLecturer, "", MkAround("The notes are on the course page.")));
                Write("k3.eml", MfMail("k3@x", "Big sale", "Shop <shop@example.com>", "Importance: high\r\n",
                    "<p>Everything half price this week only, while stock lasts, on all notebooks, pens and bags in the shop.</p>"
                    + "<p><b>Use the code SALE20 at the till.</b></p><p>Unsubscribe here.</p>"));
                var poller = new InfoPoller(runtime.Raw, runtime.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
                    mail: runtime.Mail, important: () => ([], null)) { Files = runtime.MailFiles };
                await poller.RunAsync(new DateTime(2026, 12, 17));
                var k1 = runtime.Mail.ByKey("mail:k1@x");
                var k2 = runtime.Mail.ByKey("mail:k2@x");
                var k3 = runtime.Mail.ByKey("mail:k3@x");
                Console.WriteLine($"      k1 flag {k1?.SenderFlag ?? "none"} marked {MkSaid(k1?.Marked ?? [])}; k2 flag {k2?.SenderFlag ?? "none"} marked {MkSaid(k2?.Marked ?? [])}; "
                                  + $"k3 {k3?.Label} flag {k3?.SenderFlag ?? "none"} marked {MkSaid(k3?.Marked ?? [])}");
                return k1 is { SenderFlag: "high" } && k1.Marked.SequenceEqual(["Quiz 2 is moved to Friday 10:00 in DK B."])
                       && k2 is { SenderFlag: null, Marked.Count: 0 }
                       && k3 is { SenderFlag: "high", Label: "promo" } && k3.Marked.SequenceEqual(["Use the code SALE20 at the till."]);
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail marks (R18, design 39 Z3): 清除读到的邮件和网页原文 takes the highlights with the text, they are its words; the sender's own mark stays, as the sender and the time do", async () =>
        {
            var own = Stage2Folder("mailmarks-clear");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var inbox = Path.Combine(own, "inbox");
                Directory.CreateDirectory(inbox);
                File.WriteAllText(Path.Combine(inbox, "c1.eml"), MfMail("c1@x", "Club news", "Chess Club <chess@example.org>", "Importance: high\r\n",
                    "<p>The club meets every Thursday evening in the student centre, and new members are welcome to join in any week of the semester.</p>"
                    + "<p><b>Violet compasses point north at dawn.</b></p><p>Bring a friend if you like; the boards and the clocks are provided by the club.</p>"));
                SettingsStore.Save(rt.SettingsPath, SettingsStore.Load(rt.SettingsPath) with { InboxPath = inbox, LastFetchDate = "2000-01-01" });
                rt.SetMailFolder(inbox);
                var read = await rt.RunMailReadAsync();
                var before = rt.Mail.ByKey("mail:c1@x");
                var outcome = rt.ClearReadText("（原文已清除）");
                var after = rt.Mail.ByKey("mail:c1@x");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var files = Directory.GetFiles(Path.Combine(own, "state"), "*", SearchOption.TopDirectoryOnly)
                    .Where(f => Path.GetFileName(f).StartsWith("cognicustos.db", StringComparison.Ordinal) || Path.GetFileName(f) == "proposals.json").ToList();
                var left = files.Where(f => MkShared(f).Contains("Violet compasses", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
                Console.WriteLine($"      read {read.NewMails}; before flag {before?.SenderFlag} marked {MkSaid(before?.Marked ?? [])}; cleared {outcome.Ok} {outcome.Cleared.Mails}; "
                                  + $"after flag {after?.SenderFlag} marked {MkSaid(after?.Marked ?? [])}; the words still in [{string.Join(", ", left)}] of {files.Count} files");
                return read.NewMails == 1 && before is { SenderFlag: "high" } && before.Marked.SequenceEqual(["Violet compasses point north at dawn."])
                       && outcome is { Ok: true, Cleared.Mails: 1 } && after is { SenderFlag: "high", Marked.Count: 0 } && files.Count > 0 && left.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                Stage2Drop(own);
            }
        });
    }

    /// <summary>A file's text while the program may still hold it open.</summary>
    private static string MkShared(string file)
    {
        using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }
}
