using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 61 read again on 12-23, line E: ordinary questions that share common words with a mailed file's name, questions about a
/// mailed file that also speak of mail or its sender, and answers that said more than was true. Made-up mails and files, no local model.
/// </summary>
internal static partial class Program
{
    private static async Task MailFileReviewChecksAsync()
    {
        await Check("mail file review (12-23), names: a day, a week number, an exam or two common words are no file's name; a file's own words, its whole name of common words, and its full name typed out are", () =>
        {
            string[] names =
            [
                "第九周课件.pptx", "2026年春季学期校历.pdf", "期末考试座位表.pdf", "Friday lab notes.pdf", "Final Exam Paper Review.pdf", "Lecture notes.pdf",
                "Dr Lim timetable.xlsx", "操作系统课件.pdf", "Assignment 2.docx", "seating plan.pdf",
            ];
            (string Said, int[] Named)[] cases =
            [
                // no file's name in these
                ("第九周有什么作业", []), ("春季学期什么时候开始", []), ("期末考试在哪考", []), ("期末考试什么时候", []), ("do I have class on Friday", []), ("when is the final exam", []),
                ("is the exam paper hard", []), ("what is due this week", []), ("which room is the lab in", []), ("does Dr Lim teach tomorrow", []), ("I need to plan my week", []), ("第九章讲了什么", []),
                // and in these there is one
                ("第九周课件在哪", [0]), ("第九周的课件在哪", []), ("校历在哪", []), ("座位表在哪", [2]), ("where are the lecture notes", [5]), ("操作系统课件在哪", [7]), ("where is assignment 2", [8]),
                ("where is the seating plan", [9]), ("open Friday lab notes.pdf", [3]), ("where is final exam paper review.pdf", [4]),
            ];
            var wrong = cases.Where(c => !MailFileQuestion.Named(c.Said, names, ["Dr Lim"]).SequenceEqual(c.Named))
                .Select(c => $"{c.Said} -> [{string.Join(",", MailFileQuestion.Named(c.Said, names, ["Dr Lim"]))}], want [{string.Join(",", c.Named)}]").ToList();
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} sentences read as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file review (12-23), what is wanted: a file whose name only describes the thing looked for is not the file; the file is, however the sentence names its sender", () =>
        {
            (string File, string Said, MailFileWant Want)[] cases =
            [
                ("操作系统课件.pdf", "操作系统的课在哪", MailFileWant.Other), ("operating systems slides.pdf", "where is the operating systems class", MailFileWant.Other),
                ("Assignment 2.docx", "can I get an extension for assignment 2", MailFileWant.Other), ("座位表.pdf", "我看完座位表了。作业在哪", MailFileWant.Inside),
                ("座位表.pdf", "座位表里考场在哪里", MailFileWant.Inside), ("作业三说明.docx", "帮我看一下作业三说明第二题怎么做", MailFileWant.Inside),
                ("座位表.pdf", "老师发了座位表，我应该坐哪里", MailFileWant.Inside),
                ("操作系统课件.pdf", "操作系统课件在哪", MailFileWant.File), ("seating plan.pdf", "the seating plan that Dr Lim sent, where is it", MailFileWant.File),
                ("seating plan.pdf", "where is the seating plan from Dr Lim", MailFileWant.File), ("座位表.pdf", "座位表呢，我找不到", MailFileWant.File), ("座位表.pdf", "没看到座位表。它在哪", MailFileWant.File),
                ("座位表.pdf", "帮我看一下座位表", MailFileWant.File), ("座位表.pdf", "打开 Dr Lim 发来的座位表", MailFileWant.File), ("seating plan.pdf", "please open the seating plan for me", MailFileWant.File),
                ("座位表.pdf", "座位表.pdf 在哪", MailFileWant.File), ("座位表.pdf", "哪里可以下载座位表？", MailFileWant.File),
            ];
            var wrong = cases.Where(c => MailFileQuestion.ByWords(c.Said, c.File) != c.Want).Select(c => $"{c.Said}: {MailFileQuestion.ByWords(c.Said, c.File)}, want {c.Want}").ToList();
            // what a model calls "other" is set right the same way
            if (MailFileQuestion.Read("""{"wants":"other"}""", "操作系统的课在哪", "操作系统课件.pdf") != MailFileWant.Other) wrong.Add("the model's other");
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{cases.Length} sentences read as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file review (12-23), attachment: the word of psychology is no file; one sent with a mail is", () =>
        {
            string[] no = ["what is attachment theory", "explain the attachment theory of Bowlby", "explain secure attachment", "what are the attachment styles", "the attachment between mother and child", "attachment to the mother in infants", "what is an attachment figure"];
            string[] yes = ["where is the attachment", "open Dr Lim's attachment", "any attachments today", "is there an attachment", "那个附件呢", "the email attachment please"];
            var wrong = no.Where(MailFileQuestion.SaysAttachment).Select(s => "took " + s).Concat(yes.Where(s => !MailFileQuestion.SaysAttachment(s)).Select(s => "missed " + s)).ToList();
            string[] asks = ["第二个存在知识库里吗", "第二个加到知识库了吗", "did you add it to my knowledge base", "把它收进知识库没有"];
            string[] adds = ["能把第二个收进知识库吗", "帮我把它收进知识库好吗", "can you add it to my knowledge base", "把第二个存进知识库"];
            wrong.AddRange(asks.Where(MailQuestion.AddsToKnowledge).Select(s => "an add: " + s).Concat(adds.Where(s => !MailQuestion.AddsToKnowledge(s)).Select(s => "no add: " + s)));
            Console.WriteLine("      " + (wrong.Count == 0 ? $"{no.Length + yes.Length + asks.Length + adds.Length} sentences read as expected" : string.Join("; ", wrong)));
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("mail file review (12-23), buttons: T136 and T138 name the row's buttons by the interface's own words, in both languages", () =>
        {
            static string? Lang(string code, string key)
            {
                for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
                    if (Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources", $"Lang.{code}.axaml") is var file && File.Exists(file))
                        return Regex.Match(File.ReadAllText(file), $@"x:Key=""{Regex.Escape(key)}"">([^<]*)<") is { Success: true } m ? m.Groups[1].Value : null;
                return null;
            }

            var saved = InterfaceNames.Lookup;
            var was = PromptLanguage.Code;
            InterfaceNames.Lookup = null;
            try
            {
                var wrong = new List<string>();
                foreach (var code in new[] { "zh", "en" })
                {
                    PromptLanguage.Set(code);
                    if (InterfaceNames.AddToKnowledge != Lang(code, "MailFiles.AddToKnowledge")) wrong.Add($"{code} add: {InterfaceNames.AddToKnowledge}");
                    if (InterfaceNames.TakeFile != Lang(code, "MailFiles.Take")) wrong.Add($"{code} take: {InterfaceNames.TakeFile}");
                }

                InterfaceNames.Lookup = key => "<" + key + ">";
                if (!MailFileMessages.T138().Contains("<MailFiles.Take>", StringComparison.Ordinal) || !MailFileMessages.T138().Contains("<MailFiles.AddToKnowledge>", StringComparison.Ordinal)
                    || !MailFileMessages.T136().Contains("<MailFiles.AddToKnowledge>", StringComparison.Ordinal)) wrong.Add("a name written in the sentence: " + MailFileMessages.T136() + MailFileMessages.T138());
                Console.WriteLine("      " + (wrong.Count == 0 ? "both buttons, both languages" : string.Join("; ", wrong)));
                return Task.FromResult(wrong.Count == 0);
            }
            finally
            {
                PromptLanguage.Set(was);
                InterfaceNames.Lookup = saved;
            }
        });

        await Check("mail file review (12-23), chat: a mailed file asked for with its mail or sender is the file; pasted text is not asked about; older mail is looked in; what is said of a spreadsheet, of no file, of many mails and in the record is true", MailFileReviewChatAsync);
    }

    private static async Task<bool> MailFileReviewChatAsync()
    {
        var own = Path.Combine(AppContext.BaseDirectory, "mailfilereview-" + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            CogniCustosRuntime Start(string name, DateTime? now = null)
            {
                var rt = CogniCustosRuntime.Create(Path.Combine(own, name));
                rt.ClassifyByModel = false;
                var clock = now ?? new DateTime(2026, 12, 16, 10, 0, 0);
                rt.FrameClock = () => clock;
                FillLedger(rt, At(12, 16, 8));
                rt.MailFiles.Record("m2", null, [new MailPart(0, "期末考试座位表.pdf", "application/pdf", 84_000)]);
                rt.MailFiles.Record("m3", null, [new MailPart(0, "lab5_marks_list.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", 30_000)]);
                rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"好的。"}"""));
                return rt;
            }

            static string Shape(ChatReply r) => $"{(r.MailFiles is null ? "none" : string.Join(" | ", r.MailFiles.Select(g => $"{g.MailKey}:{g.FileIds.Count}+{g.More}")))}; {r.Answer.Replace('\n', '/')}{(r.Notes.Count > 0 ? " ~ " + string.Join(" / ", r.Notes) : "")}";
            var problems = new List<string>();
            async Task<ChatReply> Say(CogniCustosRuntime rt, string question, Func<ChatReply, bool> right)
            {
                var reply = await rt.ChatReplyAsync(question);
                Console.WriteLine($"      {question.Split('\n')[0]} -> {Shape(reply)}");
                if (!right(reply)) problems.Add($"{question.Split('\n')[0]}: {Shape(reply)}");
                return reply;
            }

            static bool Seat(ChatReply r) => r.ByProgram && r.MailFiles is [{ MailKey: "m2" }];
            var rt = Start("a");
            // H, I, E: the file, though the sentence also speaks of mail, names the sender, or holds a word that is a verb elsewhere
            foreach (var q in new[] { "邮件里的座位表在哪", "怎么打开座位表", "邮箱里那个座位表在哪里", "打开座位表" })
            {
                rt.ResetConversation();
                await Say(rt, q, Seat);
            }

            // C: a pasted notice that says 附件 is what is asked about
            rt.ResetConversation();
            await Say(rt, "这段在说什么\n各位同学：\n座位表见附件，请于周五前确认自己的座位。\n教务处", r => r.MailFiles is null);
            rt.ResetConversation();
            await Say(rt, "这段在说什么\n各位同学：\n最近的邮件里有附件，是考试的座位，请大家看一下邮箱。\n教务处", r => r.MailFiles is null && !r.ByProgram);

            // A: the knowledge base never takes a spreadsheet, so no "import it and ask"
            rt.ResetConversation();
            await Say(rt, "what does the lab5 marks list say", r => r.MailFiles is [{ MailKey: "m3" }]
                && (r.Answer + string.Join(" ", r.Notes)) is var all && all.Contains("does not take this kind of file", StringComparison.Ordinal) && !all.Contains("Import it", StringComparison.Ordinal));

            // J: after files were listed, one of them named is about that file, not about its mail
            rt.ResetConversation();
            await Say(rt, "老师发的那个文件在哪", r => r.MailFiles is { Count: > 0 });
            await Say(rt, "座位表里写了什么", r => (r.Answer + string.Join(" ", r.Notes)).Contains("还没有收进知识库", StringComparison.Ordinal));
            // L: "it" is the file only right after
            await Say(rt, "什么是死锁", r => r.MailFiles is null);
            await Say(rt, "把它收进知识库", r => r.MailFiles is null);

            // F: nothing in the last 7 days: older mail; days or a sender said: only of them
            rt = Start("b", new DateTime(2027, 1, 20, 10, 0, 0));
            await Say(rt, "老师发的那个文件在哪", r => r.MailFiles is { Count: 2 } && r.Answer.StartsWith("最近带文件的邮件：", StringComparison.Ordinal));
            rt.ResetConversation();
            await Say(rt, "昨天老师发的那个文件在哪", r => r.MailFiles is null && r.Answer.StartsWith("昨天读到的邮件里没有带文件的。", StringComparison.Ordinal));

            // N: more mails than are listed
            if (MailFileMessages.T131(7, 5) is var many && (!many.Contains("7 封", StringComparison.Ordinal) || !many.Contains("最近的 5 封", StringComparison.Ordinal))) problems.Add("many: " + many);
            if (MailFileMessages.T131(2, 2) != "有 2 封邮件带着这个名字的文件：") problems.Add("two: " + MailFileMessages.T131(2, 2));

            // G: the record of an answer that is only "not used here" counts the files and names none
            var records = ((SandboxStore)Start("c").Sandbox).Requests().Count;
            var c = Start("d");
            await Say(c, "ABC777 的座位表里写了什么", r => r.MailFiles is [{ MailKey: "m2" }]);
            var kept = ((SandboxStore)c.Sandbox).Requests().ToList();
            if (kept.Count == 0 || kept.Any(r => r.Answer.Contains("期末考试座位表", StringComparison.Ordinal))) problems.Add($"record: {kept.Count}: {string.Join(" / ", kept.Select(r => r.Answer))}");
            Console.WriteLine("      " + (problems.Count == 0 ? "answered as they should be" : "PROBLEMS " + string.Join("; ", problems)));
            return problems.Count == 0 && records == 0;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
        }
    }
}
