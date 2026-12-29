using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 61, R1–R7 through the chat: made-up mails (design 41's ledger) with made-up files listed by the store, no local model, so
/// R2 is read by the words. Nothing is fetched or opened.
/// </summary>
internal static partial class Program
{
    private static async Task MailFileAskChecksAsync()
    {
        await Check("mail file ask (design 61, R1–R3, R5–R7): a named file of a mail read is answered by the program with its row, newest mail first and the other mail's files counted; what it says and making one go on as usual; an attachment without a name lists the mails with files; the next sentence picks one with all its files; the record has no file name", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailfileask-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 16, 10, 0, 0);
                FillLedger(rt, At(12, 16, 8));
                rt.MailFiles.Record("m1", null, [new MailPart(0, "ABC123_quiz2_venue.pdf", "application/pdf", 52_000)]);
                rt.MailFiles.Record("m2", null, [new MailPart(0, "期末考试座位表.pdf", "application/pdf", 84_000), new MailPart(1, "考试须知.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 20_000)]);
                rt.MailFiles.Record("m3", null, [new MailPart(0, "lab5_marking_rubric.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 30_000)]);
                rt.MailFiles.Record("m4", null, [new MailPart(0, "座位表优惠券.pdf", "application/pdf", 10_000)]);
                rt.MailFiles.Record("m6", null, [new MailPart(0, "期末考试座位表.pdf", "application/pdf", 84_000)]);
                var problems = new List<string>();
                static string Groups(ChatReply r) => r.MailFiles is null ? "none" : string.Join(" | ", r.MailFiles.Select(g => $"{g.MailKey}:{g.FileIds.Count}+{g.More}"));

                var seat = await rt.ChatReplyAsync("老师发的座位表在哪");
                Console.WriteLine($"      座位表在哪 -> {Groups(seat)}; {seat.Answer.Split('\n')[0]}");
                if (!seat.ByProgram || Groups(seat) != "m6:1+0 | m2:1+1" || !seat.Answer.StartsWith("有 2 封邮件带着这个名字的文件：", StringComparison.Ordinal)
                    || !seat.Answer.Contains("Ahmad Faiz", StringComparison.Ordinal) || !seat.Answer.Contains("这台电脑没有现在去查邮箱", StringComparison.Ordinal))
                    problems.Add("seat plan: " + seat.Answer.Replace('\n', '/'));

                var rubric = await rt.ChatReplyAsync("can I download the marking rubric");
                Console.WriteLine($"      marking rubric -> {Groups(rubric)}; {rubric.Answer.Split('\n')[0]}");
                if (Groups(rubric) != "m3:1+0" || !rubric.Answer.StartsWith("It came with the email \"Lab 5 report reminder\" from Ms Tan Mei Ling,", StringComparison.Ordinal))
                    problems.Add("rubric: " + rubric.Answer.Replace('\n', '/'));
                // 5.5: the rows as words for --ask, in the answer's language
                var rows = string.Join(" / ", seat.MailFiles?.SelectMany(g => g.Rows) ?? []) + " | " + string.Join(" / ", rubric.MailFiles?.SelectMany(g => g.Rows) ?? []);
                Console.WriteLine($"      rows -> {rows}");
                if (rows != "期末考试座位表.pdf · 83 KB · 还在邮件里 / 期末考试座位表.pdf · 83 KB · 还在邮件里 | lab5_marking_rubric.docx · 30 KB · still in the mail")
                    problems.Add("rows: " + rows);

                foreach (var usual in new[] { "座位表里我坐哪", "帮我做一个座位表" })
                    if ((await rt.ChatReplyAsync(usual)).MailFiles is not null) problems.Add("taken: " + usual);

                var attached = await rt.ChatReplyAsync("老师发的那个文件在哪");
                Console.WriteLine($"      那个文件在哪 -> {Groups(attached)}");
                if (Groups(attached) != "m6:1+0 | m1:1+0 | m2:2+0 | m3:1+0" || !attached.Answer.StartsWith("最近带文件的邮件：", StringComparison.Ordinal))
                    problems.Add("attachment: " + Groups(attached) + " / " + attached.Answer.Split('\n')[0]);
                var second = await rt.ChatReplyAsync("第二个");
                Console.WriteLine($"      第二个 -> {Groups(second)}");
                if (Groups(second) != "m1:1+0") problems.Add("follow-up: " + Groups(second));

                var records = ((SandboxStore)rt.Sandbox).Requests().Where(r => r.Model == "program:mail").ToList();
                string[] names = ["座位表", "须知", "rubric", "quiz2", "优惠券"];
                var leaked = names.Where(n => records.Any(r => (r.Question + r.Answer + string.Join(" ", r.Retrieved)).Contains(n, StringComparison.Ordinal)
                                                               && !r.Question.Contains(n, StringComparison.Ordinal))).ToList();
                if (!records.Any(r => r.Answer.Contains("（邮件里的文件：列了 2 个）", StringComparison.Ordinal)) || leaked.Count > 0)
                    problems.Add($"records: {string.Join(" / ", records.Select(r => r.Answer))}; leaked [{string.Join(",", leaked)}]");
                Console.WriteLine("      " + (problems.Count == 0 ? "answered as R3, R5 and R6 say; the record counts files only" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
    /// <summary>
    /// Design 61, R4 through the chat: what a mailed file says goes the usual path (a scripted model answers; its reply is no "wants",
    /// so R2 reads the words). A file not in the knowledge base gets T132 and its row with 「收进知识库」 on it, first in place of
    /// "nothing found" when the search found nothing; a file in the knowledge base gets nothing added.
    /// </summary>
    private static async Task MailFileInsideChecksAsync()
    {
        await Check("mail file inside (design 61, R4): the usual answer; T132 and the row with 收进知识库 when the file is not in the knowledge base, first in place of nothing found; nothing added when it is", async () =>
        {
            async Task<ChatReply> Ask(string question, bool mailFiles, MaterialImport? material, string text)
            {
                var own = Path.Combine(AppContext.BaseDirectory, "mailfileinside-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 16, 10, 0, 0);
                    FillLedger(rt, At(12, 16, 8));
                    if (mailFiles)
                    {
                        rt.MailFiles.Record("m2", null, [new MailPart(0, "期末考试座位表.pdf", "application/pdf", 84_000)]);
                        rt.MailFiles.Record("m3", null, [new MailPart(0, "lab5_marking_rubric.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 30_000)]);
                    }
                    if (material is not null) rt.Knowledge.Import(material);
                    rt.AddModel(new ScriptedChatProvider($$"""{"action":"answer","text":"{{text}}"}"""));
                    return await rt.ChatReplyAsync(question);
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                }
            }

            static string Shape(ChatReply r) =>
                $"program {r.ByProgram}; groups {(r.MailFiles is null ? "none" : string.Join(" | ", r.MailFiles.Select(g => $"{g.MailKey}:{g.FileIds.Count}+{g.More}{(g.AddShown ? " add" : "")}")))}; notes [{string.Join(" / ", r.Notes)}]";
            const string seatNote = "《期末考试座位表.pdf》还没有收进知识库，这次没有看它里面写了什么。收进去以后可以直接问。";
            const string rubricNote = "\"lab5_marking_rubric.docx\" is not in the knowledge base yet, so what it says was not used here. Import it and you can ask about it.";
            var problems = new List<string>();

            // 1. the knowledge base is empty: the usual answer, T132 and the row with 收进知识库; in English as well
            var zh = await Ask("座位表里写了什么", true, null, "第三排。");
            var en = await Ask("what does the marking rubric say about tests", true, null, "It lists the tests.");
            Console.WriteLine($"      empty: {Shape(zh)}\n      empty, English: {Shape(en)}");
            if (zh.ByProgram || !zh.Answer.Contains("第三排", StringComparison.Ordinal) || zh.Notes.Count(n => n == seatNote) != 1
                || zh.MailFiles is not [{ MailKey: "m2", AddShown: true, More: 0 } seat] || seat.FileIds.Count != 1)
                problems.Add("empty: " + Shape(zh));
            if (en.ByProgram || en.Notes.Count(n => n == rubricNote) != 1 || en.MailFiles is not [{ MailKey: "m3", AddShown: true }])
                problems.Add("English: " + Shape(en));

            // 2. a material of the same name is in the knowledge base: nothing is added
            var stored = await Ask("座位表里写了什么", true, new MaterialImport("期末考试座位表.pdf", "material", @"C:\made-up\期末考试座位表.pdf", ["第三排 座位 12。"]), "第三排。");
            Console.WriteLine($"      in the knowledge base: {Shape(stored)}");
            if (stored.MailFiles is not null || stored.Notes.Any(n => n.Contains("还没有收进知识库", StringComparison.Ordinal))) problems.Add("stored: " + Shape(stored));

            // 3. the search ran and found nothing: T132 first, no "nothing found"; without the mail's file the same turn says nothing found
            var other = new MaterialImport("A notes.pdf", "material", @"C:\made-up\A notes.pdf", ["参与者是系统外部的角色。"]);
            var missing = await Ask("座位表里写了什么", true, other, "第三排。");
            var control = await Ask("座位表里写了什么", false, other, "第三排。");
            Console.WriteLine($"      nothing found: {Shape(missing)}\n      control without the file: {Shape(control)}");
            if (control.Notes.FirstOrDefault()?.Contains("没查到相关内容", StringComparison.Ordinal) != true || control.MailFiles is not null)
                problems.Add("control: " + Shape(control));
            if (missing.Notes.FirstOrDefault() != seatNote || missing.Notes.Any(n => n.Contains("没查到相关内容", StringComparison.Ordinal)) || missing.MailFiles is not [{ AddShown: true }])
                problems.Add("nothing found: " + Shape(missing));

            // 4. a course code and nothing found: the program's own answer (所以我不猜) becomes T132, without "nothing found" (Fable 12-19)
            var coded = await Ask("CPT111 座位表里写了什么", true, other, "第三排。");
            var codedControl = await Ask("CPT111 座位表里写了什么", false, other, "第三排。");
            Console.WriteLine($"      course code: {Shape(coded)}; answer {coded.Answer.Replace('\n', '/')}\n      course code, control: {codedControl.Answer.Split('\n')[0]}");
            if (!codedControl.ByProgram || !codedControl.Answer.Contains("所以我不猜", StringComparison.Ordinal)) problems.Add("course code, control: " + codedControl.Answer);
            if (!coded.ByProgram || coded.Answer != seatNote || coded.MailFiles is not [{ AddShown: true }]) problems.Add("course code: " + Shape(coded) + " / " + coded.Answer);

            Console.WriteLine("      " + (problems.Count == 0 ? "answered as R4 says" : string.Join("; ", problems)));
            return problems.Count == 0;
        });
    }

    /// <summary>Design 61, R3 (T133): a material of the same name in the knowledge base: T133 in the answer, the material apart from the sources.</summary>
    private static async Task MailFileOpenChecksAsync()
    {
        await Check("mail file open (design 61, R3, T133): a material of the same name in the knowledge base is named by T133 and comes as its own material to open, not among the answer's sources", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailfileopen-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 16, 10, 0, 0);
                FillLedger(rt, At(12, 16, 8));
                rt.MailFiles.Record("m2", null, [new MailPart(0, "期末考试座位表.pdf", "application/pdf", 84_000)]);
                rt.MailFiles.Record("m3", null, [new MailPart(0, "lab5_marking_rubric.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", 30_000)]);
                rt.Knowledge.Import(new MaterialImport("期末考试座位表.pdf", "material", @"C:\made-up\期末考试座位表.pdf", ["第三排 座位 12。"]));
                var stored = rt.Knowledge.Documents().Single(d => d.Name == "期末考试座位表.pdf");
                var seat = await rt.ChatReplyAsync("老师发的座位表在哪");
                var rubric = await rt.ChatReplyAsync("can I download the marking rubric");
                var materials = string.Join(" / ", seat.MailFileMaterials?.Select(m => $"{m.Name} #{m.DocumentId} p{m.Page?.ToString() ?? "-"} {m.Via}") ?? []);
                Console.WriteLine($"      座位表在哪 -> materials [{materials}], sources {seat.Sources.Count}; rubric materials {rubric.MailFileMaterials?.Count ?? 0}");
                return seat.ByProgram && seat.Answer.Contains("知识库里也有《期末考试座位表.pdf》。", StringComparison.Ordinal)
                       && seat.MailFileMaterials is [{ Name: "期末考试座位表.pdf", Page: null } only] && only.DocumentId == stored.Id
                       && seat.Sources.Count == 0 && rubric.MailFileMaterials is null && !rubric.Answer.Contains("knowledge base", StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }

    /// <summary>
    /// Design 61, R6 (Fable 12-19): "把第二个收进知识库" after files or mails were listed: that mail with its rows, 「收进知识库」 on them, and
    /// what to press; the program adds nothing. By place, by a file's name, "it" for the one just shown. Two files are really taken out
    /// of a made-up mail, so their rows have the button.
    /// </summary>
    private static async Task MailFileToKnowledgeChecksAsync()
    {
        await Check("mail file to the knowledge base (design 61, R6): the mail picked with its rows and what to press, true to each row (T136 taken, T138 still in the mail, T139 none can, T137 no file, T133 already there); nothing is added; without a listing, or told not to, the usual path", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "mailfileadd-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                CogniCustosRuntime Start(string name)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(own, name));
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 16, 10, 0, 0);
                    FillLedger(rt, At(12, 16, 8));
                    var eml = Path.Combine(own, name, "m2.eml");
                    File.WriteAllText(eml, MfMail("m2@x", "Exam seats", ("期末考试座位表.pdf", "application/pdf", MfPdf(900, 61), null), ("考试须知.pdf", "application/pdf", MfPdf(900, 62), null)));
                    foreach (var part in rt.MailFiles.Record("m2", "eml:" + eml, MfParts(eml)))
                        if (rt.MailFiles.Take(part.Id).Outcome != MailTakeOutcome.Taken) throw new InvalidOperationException("not taken: " + part.Name);
                    rt.MailFiles.Record("m1", null, [new MailPart(0, "ABC123_quiz2_venue.pdf", "application/pdf", 52_000)]);
                    rt.MailFiles.Record("m6", null, [new MailPart(0, "club_photos.zip", "application/zip", 84_000)]);
                    rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"好的。"}"""));
                    return rt;
                }

                static string Shape(ChatReply r) =>
                    $"{(r.MailFiles is null ? "none" : string.Join(" | ", r.MailFiles.Select(g => $"{g.MailKey}:{g.FileIds.Count}+{g.More}{(g.AddShown ? " add" : "")}")))}; {r.Answer.Replace('\n', '/')}";
                const string press = "要收进知识库，按这一行上的「收进知识库」。";
                // the answer is in English, the window in Chinese: the buttons are named as they are on the screen (review 12-23)
                const string takeFirst = "For a file still in the mail, press \"取出\" first, then \"收进知识库\".";
                var problems = new List<string>();
                var rt = Start("a");
                async Task Say(string question, string groups, params string[] ends)
                {
                    var reply = await rt.ChatReplyAsync(question);
                    Console.WriteLine($"      {question} -> {Shape(reply)}");
                    var lines = reply.Answer.Split('\n');
                    if (!reply.ByProgram || !Shape(reply).StartsWith(groups + ";", StringComparison.Ordinal) || !lines[1..].SequenceEqual(ends))
                        problems.Add($"{question}: {Shape(reply)}");
                }

                // nothing listed before: the usual path
                var before = await rt.ChatReplyAsync("把第二个收进知识库");
                if (before.MailFiles is not null || before.Answer.Contains("按这一行", StringComparison.Ordinal)) problems.Add("nothing listed: " + Shape(before));

                var listed = await rt.ChatReplyAsync("老师发的那个文件在哪");
                Console.WriteLine($"      listed: {Shape(listed)}");
                if (listed.MailFiles?.Select(g => g.MailKey).SequenceEqual(["m6", "m1", "m2"]) != true) problems.Add("the list: " + Shape(listed));
                await Say("把第三个收进知识库", "m2:2+0 add", press);
                await Say("add the second one to my knowledge base", "m1:1+0 add", takeFirst);
                await Say("把第一个放进资料库", "m6:1+0 add", MailFileMessages.T139());
                await Say("把座位表收进知识库", "m2:1+1 add", press);
                var not = await rt.ChatReplyAsync("不要把第三个收进知识库");
                if (not.MailFiles is not null) problems.Add("told not to: " + Shape(not));
                if (rt.Knowledge.Documents().Count != 0) problems.Add("something was added: " + rt.Knowledge.Documents().Count);

                // the file is in the knowledge base already: T133 and its material, nothing to press
                rt.Knowledge.Import(new MaterialImport("期末考试座位表.pdf", "material", @"C:\made-up\期末考试座位表.pdf", ["第三排 座位 12。"]));
                var there = await rt.ChatReplyAsync("把座位表收进知识库");
                Console.WriteLine($"      already there -> {Shape(there)}; materials {there.MailFileMaterials?.Count ?? 0}");
                if (!there.Answer.EndsWith("知识库里也有《期末考试座位表.pdf》。", StringComparison.Ordinal) || there.MailFileMaterials is not [_]) problems.Add("already there: " + Shape(there));

                // mails listed without their files (design 41): one with no file
                rt = Start("b");
                var mails = await rt.ChatReplyAsync("最近的邮件说了什么");
                var bare = rt.Mail.Recent(DateTime.MinValue, new DateTime(2026, 12, 17), 50).Where(m => m.Key is not ("m1" or "m2" or "m6")).Select(m => m.Subject).ToList();
                var row = Enumerable.Range(1, 5).FirstOrDefault(n => mails.Answer.Split('\n').Any(l => l.StartsWith($"{n}. ", StringComparison.Ordinal) && bare.Any(s => l.Contains(s, StringComparison.Ordinal))));
                Console.WriteLine($"      mails: {mails.Answer.Split('\n')[0]}; without a file: {row}");
                if (row == 0) problems.Add("no listed mail without a file: " + mails.Answer.Replace('\n', '/'));
                else await Say($"把第{"一二三四五"[row - 1]}封收进知识库", "none", $"第 {row} 封没有附件。");

                // after R4's answer, whose row was just shown: "it"
                rt = Start("c");
                var inside = await rt.ChatReplyAsync("座位表里写了什么");
                if (inside.MailFiles is not [{ MailKey: "m2", AddShown: true }]) problems.Add("R4: " + Shape(inside));
                await Say("把它收进知识库", "m2:1+1 add", press);
                rt.ResetConversation();
                if ((await rt.ChatReplyAsync("把它收进知识库")).MailFiles is not null) problems.Add("a new conversation still knew the file");

                // the words alone
                string[] adds = ["把第二个收进知识库", "第二份加到我的资料库", "往知识库里加第二个", "put the last file in the knowledge base", "add it to my knowledge base"];
                string[] others = ["知识库里有第二个吗", "第二个加进日历", "别把它收进知识库", "is the second one in the knowledge base", "don't add it to my knowledge base", "把它收起来"];
                var wrong = adds.Where(a => !MailQuestion.AddsToKnowledge(a)).Concat(others.Where(MailQuestion.AddsToKnowledge)).ToList();
                if (wrong.Count > 0) problems.Add("the words: " + string.Join(" / ", wrong));
                if (MailQuestion.KnowledgePlace(adds[1], 3) != 2 || MailQuestion.KnowledgePlace(adds[3], 3) != 3 || MailQuestion.KnowledgePlace("把第二章收进知识库", 3) is not null)
                    problems.Add("the places");

                Console.WriteLine("      " + (problems.Count == 0 ? "answered as R6 says, and nothing was added" : string.Join("; ", problems)));
                return problems.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
