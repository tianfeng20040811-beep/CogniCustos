using System.Reflection;
using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 55, R17 (「认日程」): a mail file's dated items listed, or put under To confirm, by rules only; made-up mail and files.</summary>
internal static partial class Program
{
    /// <summary>A runtime whose made-up mail was read on 17 Dec 2026 (its files taken by R1), at 09:00, with no model deciding anything.</summary>
    private static async Task<(CogniCustosRuntime Rt, string Own)> FdRuntimeAsync(string name, params (string File, string Mail)[] mails)
    {
        var own = Stage2Folder(name);
        var rt = CogniCustosRuntime.Create(own);
        rt.ClassifyByModel = false;
        rt.FrameClock = () => new DateTime(2026, 12, 17, 9, 0, 0);
        var inbox = Path.Combine(own, "inbox");
        Directory.CreateDirectory(inbox);
        foreach (var (file, mail) in mails) File.WriteAllText(Path.Combine(inbox, file), mail);
        var poller = new InfoPoller(rt.Raw, rt.Gate, [new InboxInfoSource(inbox)], Path.Combine(own, "state", "settings.json"),
            mail: rt.Mail, important: () => ([], null)) { Files = rt.MailFiles };
        await poller.RunAsync(new DateTime(2026, 12, 17));
        return (rt, own);
    }

    /// <summary>The file's id, taken out of its mail first when R1 only listed it (the student pressed 取文件: 认日程 is on taken files).</summary>
    private static long FdFile(CogniCustosRuntime rt, string mailId, string name)
    {
        var file = rt.MailFiles.OfMail($"mail:{mailId}@x").First(f => f.Name == name);
        if (file.State == MailFileState.Listed && rt.MailFiles.Take(file.Id).Outcome != MailTakeOutcome.Taken)
            throw new InvalidOperationException($"{name} was not taken");
        return file.Id;
    }

    private static byte[] FdText(params string[] lines) => Encoding.UTF8.GetBytes(string.Join("\n", lines));

    private static string FdMail(string id, string subject, string body, params (string Name, string Type, byte[] Bytes)[] files) =>
        MfMail($"{id}@x", subject, MfLecturer, "", $"<p>{body}</p>", [.. files.Select(f => (f.Name, f.Type, f.Bytes, (string?)null))]);

    private static string FdChoices(ChatReply reply) => string.Join(" | ", reply.Choices ?? []);

    private static async Task MailFileFindDatesChecksAsync()
    {
        await Check("mail dates (6b): a day without a clock time is an item only when no item has a time (22a, P6), as the picture rules count", () =>
        {
            var today = new DateTime(2026, 12, 17);
            var mixed = MailFileDates.ItemsIn(["Final exam: 2026-12-22 10:00 DK A\nResults are out on 2027-01-15."], today);
            var daysOnly = MailFileDates.ItemsIn(["Talk: 2026-12-28\nVisit: 2026-12-30"], today);
            var find = MailFileDates.FindIn(["Final exam: 2026-12-22 10:00 DK A\nResults are out on 2027-01-15."], today, true);
            var findDays = MailFileDates.FindIn(["Talk: 2026-12-28\nVisit: 2026-12-30"], today, false);
            Console.WriteLine($"      mixed {mixed.Count} ({mixed.FirstOrDefault()?.Start}), days only {daysOnly.Count}; find {find.Future.Count}/{find.DatesOnly} place '{find.Future.FirstOrDefault().Item?.Place}' p.{find.Future.FirstOrDefault().Page}, days {findDays.Future.Count}/{findDays.DatesOnly}");
            return Task.FromResult(mixed is [{ Start: "10:00" }] && daysOnly.Count == 2 && find.Future.Count == 1 && find.DatesOnly == 0
                                   && find.Future[0] is { Page: 1, Item.Place: "DK A" } && findDays.Future.Count == 0 && findDays.DatesOnly == 2);
        });

        await Check("mail dates (R17): 认日程 puts a file's one item under To confirm with the file and page; several are listed with a button each and 都加, a press puts that one with its file; days only, a passed one, nothing, a file gone are said; no model", async () =>
        {
            var (rt, own) = await FdRuntimeAsync("finddates-one",
                ("s1.eml", FdMail("s1", "ABC123 quiz", "Quiz on 2026-12-21 09:00. Venue: DK B.", ("notes.pdf", "application/pdf", MdPdf(["Final exam: 2026-12-22 10:00 DK A"])))),
                ("q1.eml", FdMail("q1", "ABC123 quizzes", "The dates are in the attached file.",
                    ("quizzes.txt", "text/plain", FdText("Quiz 1: 2026-12-21 09:00 DK B", "Quiz 2: 2027-01-11 09:00 DK B", "Lab test: 2027-01-18 14:00 DK C")))),
                ("w1.eml", FdMail("w1", "ABC123 plan", "The plan is attached.",
                    ("plan.pdf", "application/pdf", MdPdf(Enumerable.Range(1, 14).Select(k => $"Week {k}: {new DateTime(2027, 1, 4).AddDays(7 * (k - 1)):yyyy-MM-dd} lab {k}").ToArray())))),
                ("p0.eml", FdMail("p0", "ABC123 old quiz", "See the file.", ("old.txt", "text/plain", FdText("Quiz 1: 2026-12-10 09:00 DK B")))),
                ("n0.eml", FdMail("n0", "ABC123 reading", "See the file.", ("readme.txt", "text/plain", FdText("Read chapter 3 before class.")))),
                ("g0.eml", FdMail("g0", "ABC123 gone", "See the file.", ("gone.txt", "text/plain", FdText("Quiz 3: 2027-02-01 09:00 DK B")))));
            try
            {
                var before = rt.Gate.Pending().Count;
                var one = await rt.FileDatesReplyAsync("把「notes.pdf」里的安排加进日历", "zh", [FdFile(rt, "s1", "notes.pdf")]);
                var staged = rt.Gate.Pending().Where(p => p.Id == one.ImageProposalId).ToList();
                var many = await rt.FileDatesReplyAsync("把「quizzes.txt」里的安排加进日历", "zh", [FdFile(rt, "q1", "quizzes.txt")]);
                var listedFirst = rt.Gate.Pending().Count;
                var waiting = rt.Gate.Pending().Select(p => p.Id).ToHashSet();
                var pressed = await rt.ChatReplyAsync(many.Choices![1]);
                var picked = rt.Gate.Pending().FirstOrDefault(p => !waiting.Contains(p.Id));
                var days = await rt.FileDatesReplyAsync("把「plan.pdf」里的安排加进日历", "zh", [FdFile(rt, "w1", "plan.pdf")]);
                var past = await rt.FileDatesReplyAsync("把「old.txt」里的安排加进日历", "zh", [FdFile(rt, "p0", "old.txt")]);
                var none = await rt.FileDatesReplyAsync("把「readme.txt」里的安排加进日历", "zh", [FdFile(rt, "n0", "readme.txt")]);
                var goneId = FdFile(rt, "g0", "gone.txt");
                File.Delete(rt.MailFiles.FullPath(rt.MailFiles.Get(goneId)!)!);
                var gone = await rt.FileDatesReplyAsync("把「gone.txt」里的安排加进日历", "zh", [goneId]);
                var records = ((SandboxStore)rt.Sandbox).Requests();
                // R23: each press is background for the next question on this computer only: a private turn never sent out
                var turns = ((System.Collections.IEnumerable)typeof(CogniCustosRuntime).GetField("_turns", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(rt)!).Cast<object>().Select(x => x.ToString()!).ToList();
                var local = new A1Model(null, Says("DK B 是一个讲堂。"));
                rt.AddModel(local);
                await rt.ChatReplyAsync("什么是 DK B？");
                var background = string.Join("\n", local.ChatUsers.Concat(local.ChatSystems));
                Console.WriteLine($"      kept turns: {turns.Count}, the last '{turns.LastOrDefault()?[..Math.Min(60, turns.LastOrDefault()?.Length ?? 0)]}…' ends private and unsent {turns.LastOrDefault()?.EndsWith(", True, True, False)", StringComparison.Ordinal)}; local model saw it {background.Contains("gone.txt", StringComparison.Ordinal)}");
                Console.WriteLine($"      one: '{one.Answer}' [{FdChoices(one)}] staged '{staged.FirstOrDefault()?.Summary.Split('\n')[0]}'");
                Console.WriteLine($"      many: '{many.Answer}' [{FdChoices(many)}]; pressed: '{pressed.Answer.Split('\n')[0]}' -> '{picked?.Summary.Split('\n')[0]}'");
                Console.WriteLine($"      days: '{days.Answer}'; past: '{past.Answer}' [{FdChoices(past)}]; none: '{none.Answer}'; gone: '{gone.Answer}'");
                Console.WriteLine($"      records: {string.Join(" | ", records.Take(6).Select(r => r.Model + " " + string.Join(",", r.Retrieved)))}");
                return one.ByProgram && staged.Count == 1 && rt.Gate.Pending().Count - before >= 2
                       && staged[0].Summary.StartsWith("来自附件「notes.pdf」第 1 页（", StringComparison.Ordinal)
                       && one.Choices is ["确认写进日历", "忽略这一条"]
                       && many.Answer.StartsWith("认出 3 条安排，要加哪条？", StringComparison.Ordinal) && listedFirst == before + 1
                       && many.Choices is [var c1, var c2, var c3, "都加（3）", "不加"] && c1.StartsWith("1. Quiz 1 ", StringComparison.Ordinal)
                       && c2.StartsWith("2. Quiz 2 ", StringComparison.Ordinal) && c3.StartsWith("3. Lab test ", StringComparison.Ordinal)
                       && picked?.Summary.StartsWith("来自附件「quizzes.txt」（", StringComparison.Ordinal) == true
                       // window pass 12-17: the file (and page) ride in the unwritten "from" for the card's tag; other items stay as they were
                       && staged[0].Payload.Contains("\"file\":\"notes.pdf\",\"page\":1}", StringComparison.Ordinal)
                       && picked.Payload.Contains("\"file\":\"quizzes.txt\"}", StringComparison.Ordinal)
                       && ImageEvents.Find("Quiz 9: 2027-01-20 10:00 DK B", new DateTime(2026, 12, 17), "text").First is { } typed
                       && !ImageEvents.Payload(typed, "text").Contains("\"file\"", StringComparison.Ordinal)
                       && pressed.Answer.Contains(" Quiz 2", StringComparison.Ordinal) && !pressed.Answer.Contains("Quiz 2: DK B", StringComparison.Ordinal)
                       && days.Answer.StartsWith("「plan.pdf」里认出 14 个日期，但都没写几点，什么都没有提。", StringComparison.Ordinal)
                       && past.Answer.Contains("已经过去了。还要加吗？", StringComparison.Ordinal) && past.Choices?.Count == 2
                       && none.Answer == "「readme.txt」里没有认出带日期的安排，什么都没有提。"
                       && gone.Answer.StartsWith("这个文件已经不在这台电脑上了", StringComparison.Ordinal)
                       && records.Where(r => r.Question.Contains("里的安排加进日历", StringComparison.Ordinal)).All(r => r.Model == "program:file")
                       && records.Any(r => r.Model == "program:file" && r.Retrieved.Contains("quizzes.txt"))
                       && turns.LastOrDefault()?.StartsWith("(把「gone.txt」里的安排加进日历, ", StringComparison.Ordinal) == true
                       && turns.Last().EndsWith(", True, True, False)", StringComparison.Ordinal) && background.Contains("gone.txt", StringComparison.Ordinal);
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail dates (R17): an invitation's events to pick from (a cancelled one left out); the card's own item is not listed again; over five as lines, over twenty counted; a 7-page file says five were read; English", async () =>
        {
            var invite = Encoding.UTF8.GetBytes(MdIcs(
                MdEvent("r2@x", ":20270112T100000", ":20270112T110000"),
                MdEvent("r1@x", ":20261222T100000", ":20261222T113000"),
                MdEvent("r3@x", ":20261229T100000", ":20261229T110000", "STATUS:CANCELLED\r\n"),
                MdEvent("r4@x", ";VALUE=DATE:20261230", ";VALUE=DATE:20261231")));
            var seven = MdPdf(["Briefing notes"], ["Agenda"], ["Site visit: 2026-12-23 14:00 DK C"], ["Notes"], ["More notes"], ["Even more"], ["Last page"]);
            var (rt, own) = await FdRuntimeAsync("finddates-two",
                ("i1.eml", FdMail("i1", "ABC123 reviews", "The times are in the invitation.", ("invite.ics", "text/calendar", invite))),
                ("h1.eml", FdMail("h1", "ABC123 final exam", "The details are in the attached file.",
                    ("final.pdf", "application/pdf", MdPdf(["ABC123 Final exam", "Read all of it."], ["Final exam: 2026-12-22 10:00 DK A", "Bring your student card."])))),
                ("m7.eml", FdMail("m7", "ABC123 briefing", "Briefing on 2026-12-19 15:00 in DK A.", ("brief.pdf", "application/pdf", seven))),
                ("t1.eml", FdMail("t1", "ABC123 labs", "The lab dates are attached.",
                    ("labs.txt", "text/plain", FdText([.. Enumerable.Range(1, 23).Select(k => $"Lab {k}: {new DateTime(2027, 1, 4).AddDays(k):yyyy-MM-dd} 10:00 DK D")])))),
                ("e1.eml", FdMail("e1", "ABC123 quizzes again", "The dates are in the attached file.",
                    ("quizzes.txt", "text/plain", FdText("Quiz 1: 2026-12-21 09:00 DK B", "Quiz 2: 2027-01-11 09:00 DK B")))),
                ("a1.eml", FdMail("a1", "ABC123 notes", "Notes attached.",
                    ("brief2.txt", "text/plain", FdText("ABC123 Software Engineering", "Assignment 1 submission: 2026-12-22 23:59", "Late work loses marks.")))));
            try
            {
                var events = await rt.FileDatesReplyAsync("把「invite.ics」里的安排加进日历", "zh", [FdFile(rt, "i1", "invite.ics")]);
                var held = await rt.FileDatesReplyAsync("把「final.pdf」里的安排加进日历", "zh", [FdFile(rt, "h1", "final.pdf")]);
                var cut = await rt.FileDatesReplyAsync("把「brief.pdf」里的安排加进日历", "zh", [FdFile(rt, "m7", "brief.pdf")]);
                var cutCard = rt.Gate.Pending().FirstOrDefault(p => p.Id == cut.ImageProposalId);
                var labs = await rt.FileDatesReplyAsync("把「labs.txt」里的安排加进日历", "zh", [FdFile(rt, "t1", "labs.txt")]);
                var waiting = rt.Gate.Pending().Select(p => p.Id).ToHashSet();
                var seventh = await rt.ChatReplyAsync("加第7条");
                var lab7 = rt.Gate.Pending().FirstOrDefault(p => !waiting.Contains(p.Id));
                var assignment = await rt.FileDatesReplyAsync("把「brief2.txt」里的安排加进日历", "zh", [FdFile(rt, "a1", "brief2.txt")]);
                var english = await rt.FileDatesReplyAsync("Add the dated items in \"quizzes.txt\" to my calendar", "en", [FdFile(rt, "e1", "quizzes.txt")]);
                var lines = labs.Answer.Split('\n');
                Console.WriteLine($"      events: '{events.Answer}' [{FdChoices(events)}]");
                Console.WriteLine($"      held: '{held.Answer}' [{FdChoices(held)}]; cut: '{cut.Answer.Split('\n')[0]}' notes '{string.Join(" / ", cut.Notes)}' card '{cutCard?.Summary.Split('\n')[0]}'");
                Console.WriteLine($"      labs: {lines.Length} lines, first '{lines[0]}', 6th '{lines.ElementAtOrDefault(1)}', last '{lines[^1]}' [{FdChoices(labs)}] notes '{string.Join(" / ", labs.Notes)}'");
                Console.WriteLine($"      english: '{english.Answer}' [{FdChoices(english)}]");
                Console.WriteLine($"      seventh: '{seventh.Answer}' -> '{lab7?.Summary.Split('\n')[0]}'; assignment: '{assignment.Answer}'");
                return events.Answer.StartsWith("认出 2 条安排，要加哪条？", StringComparison.Ordinal)
                       && events.Choices is [var e1, var e2, "都加（2）", "不加"] && e1.StartsWith("1. Midterm review 12月22日", StringComparison.Ordinal) && e1.EndsWith("10:00", StringComparison.Ordinal)
                       && e2.StartsWith("2. Midterm review 1月12日", StringComparison.Ordinal)
                       && held.Answer.StartsWith("12月22日 周二 10:00–11:00 ABC123 Final exam：已经在这封邮件的待确认里了，没有再列。", StringComparison.Ordinal)
                       && held.Answer.Contains("没有认出带日期的安排", StringComparison.Ordinal) == false && (held.Choices ?? []).Count == 0
                       && cut.Notes.Contains("「brief.pdf」只看了前 5 页（最多 2 万字）。")
                       && cutCard?.Summary.StartsWith("来自附件「brief.pdf」第 3 页（", StringComparison.Ordinal) == true
                       && cut.Answer.Contains(" Site visit。", StringComparison.Ordinal)
                       && labs.Answer.StartsWith("认出 23 条安排，要加哪条？", StringComparison.Ordinal) && lines.Length == 17
                       && lines[1].StartsWith("6. Lab 6 ", StringComparison.Ordinal) && lines[15].StartsWith("20. Lab 20 ", StringComparison.Ordinal)
                       && lines[16] == "按钮只放得下前 5 条；要加后面的，说日期或名字就行。"
                       && labs.Choices?.Count == 7 && labs.Choices[5] == "都加（20）" && labs.Choices[6] == "不加" && labs.Notes.Contains("只列了前 20 条，后面还有 3 条没有列。")
                       && english.Answer.StartsWith("2 items found. Which should I add?", StringComparison.Ordinal)
                       && english.Choices is [var n1, _, "Add all (2)", "Don't add"] && n1.StartsWith("1. Quiz 1 Mon 21 Dec", StringComparison.Ordinal)
                       && seventh.Answer.Contains(" Lab 7", StringComparison.Ordinal) && lab7?.Summary.StartsWith("来自附件「labs.txt」（", StringComparison.Ordinal) == true
                       && assignment.Answer.Contains(" ABC123 Assignment 1 submission。", StringComparison.Ordinal);
            }
            finally { Stage2Drop(own); }
        });

        await Check("mail dates (R17): a picture's reading: its item under To confirm from the attachment, its words shown; not read: T34 with its two ways on; stopped: said", async () =>
        {
            var (rt, own) = await FdRuntimeAsync("finddates-picture",
                ("c1.eml", FdMail("c1", "ABC123 poster", "The poster is attached.", ("poster.png", "image/png", TinyPng))));
            try
            {
                var id = FdFile(rt, "c1", "poster.png");
                var read = new ImageReading(ImageReadOutcome.Read, "ABC123 Career talk\nTalk: 2026-12-28 15:00 DK B", false, ImageText.BuiltInReader, 1200);
                var one = await rt.FileDatesReplyAsync("把「poster.png」里的安排加进日历", "zh", [id], read);
                var card = rt.Gate.Pending().FirstOrDefault(p => p.Id == one.ImageProposalId);
                var failed = await rt.FileDatesReplyAsync("把「poster.png」里的安排加进日历", "zh", [id],
                    new ImageReading(ImageReadOutcome.NothingRead, "", false, ImageText.BuiltInReader, 900));
                var stopped = await rt.FileDatesReplyAsync("把「poster.png」里的安排加进日历", "zh", [id],
                    new ImageReading(ImageReadOutcome.Cancelled, "", false, ImageText.BuiltInReader, 300));
                Console.WriteLine($"      one: '{one.Answer}' notes '{string.Join(" / ", one.Notes).Replace('\n', ' ')}' card '{card?.Summary.Split('\n')[0]}'");
                Console.WriteLine($"      failed: '{failed.Answer}' [{FdChoices(failed)}]; stopped: '{stopped.Answer}'");
                return card?.Summary.StartsWith("来自附件「poster.png」（", StringComparison.Ordinal) == true
                       && one.Answer.Contains(" ABC123 Talk。", StringComparison.Ordinal) && card.Payload.Contains("\"place\":\"DK B\"", StringComparison.Ordinal)
                       && card.Payload.Contains("\"kind\":\"image\"", StringComparison.Ordinal)
                       && one.Notes.Any(n => n.Contains("Talk: 2026-12-28 15:00 DK B", StringComparison.Ordinal))
                       && failed.Answer.StartsWith("这张图没读出来", StringComparison.Ordinal) && failed.Choices is ["把图里的字贴给我", "到日历页手动加"]
                       && stopped.Answer == "已取消，没有识别这张图片。";
            }
            finally { Stage2Drop(own); }
        });
    }
}
