using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>User, 12-24 (「这对么」): a summary of lecture 5 was made from three passages, one of them of another file.</summary>
    private static async Task FileAskedChecksAsync()
    {
        await Check("file asked (12-24): which material a sentence names, and whether all of it is asked for, is read from the file names", () =>
        {
            KnowledgeDocument Doc(long id, string name) => new(id, name, "material", null, 5, [], 5, DateTimeOffset.UnixEpoch);
            KnowledgeDocument[] files = [Doc(1, "ABC123_第5讲_进程调度.pdf"), Doc(2, "ABC123_第6讲_死锁.pdf"), Doc(3, "ABC123_L3.pdf"), Doc(4, "ABC123_Week7_HashTables.pptx"), Doc(5, "ABC123_实验二_栈.docx"),
                Doc(6, "ABC123_复习提纲.txt"), Doc(7, "ABC123_期中考试通知_扫描件.pdf"), Doc(8, "Chapter 4 - Virtual Memory.pdf"), Doc(9, "XYZ221_lec05.pdf"), Doc(10, "raw:77")];
            (string Said, long? Id, bool Whole, int? Page)[] cases =
            [
                ("帮我总结一下第5讲", null, false, null),   // two fifth lectures: ABC123 and XYZ221
                ("帮我总结一下 ABC123 第5讲", 1, true, null), ("总结ABC123第五讲的主要内容", 1, true, null), ("ABC123 第 5 讲讲了什么？", 1, true, null), ("第5讲进程调度的重点有哪些", 1, true, null),
                ("第6讲讲了什么", 2, true, null), ("第六讲的重点是什么", 2, true, null), ("那第6讲呢", 2, true, null), ("第6讲里死锁的四个条件是什么", 2, false, null), ("第6讲怎么预防循环等待", 2, false, null),
                ("第6讲第3页讲了什么", 2, true, 3), ("L3 讲了什么", 3, true, null), ("第三讲概括一下", 3, true, null), ("总结一下实验二", 5, true, null), ("实验2要交什么代码", 5, false, null),
                ("第7周的课件总结一下", 4, true, null), ("第7周有什么测验", null, false, null), ("第6讲的作业什么时候交", null, false, null), ("总结一下死锁", 2, true, null), ("死锁是什么", null, false, null),
                ("总结一下死锁的四个条件", 2, false, null), ("总结一下第9讲", null, false, null), ("总结一下这周的课", null, false, null), ("总结一下复习提纲", 6, true, null), ("期中考试通知那份文件讲了什么", 7, true, null),
                ("summarise lecture 6", 2, true, null), ("Can you give me a short summary of lecture 6 please?", 2, true, null), ("what does lecture 6 say about circular wait", 2, false, null),
                ("what are the main points of L3?", 3, true, null), ("summarise the hash tables slides", 4, true, null), ("What is covered in week 7?", 4, true, null), ("what do I have in week 7", null, false, null),
                ("overview of chapter 4", 8, true, null), ("summarise XYZ221 lecture 5", 9, true, null), ("when is the lab 2 report due", null, false, null), ("ABC123 是什么课", null, false, null), ("今天有什么安排", null, false, null),
                ("把第6讲的会议改到周六", 2, false, null),   // never asked here: a change is not looked up
            ];
            var wrong = 0;
            foreach (var (said, id, whole, page) in cases)
            {
                var named = FileAsked.Of(said, files);
                if (named?.Document.Id == id && (named is null || named.Whole == whole && named.Page == page)) continue;
                wrong++;
                Console.WriteLine($"      {said}: {(named is null ? "none" : $"{named.Document.Name}, whole {named.Whole}, page {named.Page}")}, not {id?.ToString() ?? "none"}, {whole}, {page}");
            }

            return Task.FromResult(wrong == 0);
        });

        await Check("file asked (12-24): pages are cut to what a model can read, a short one stays whole, and a book is too long", () =>
        {
            string[] five = ["短的一页。", new string('长', 400) + "。" + new string('文', 400), "第三页。", "第四页。", "第五页。"];
            var fits = FileAsked.Fit(five, 1600) is ({ } all, false) && all.SequenceEqual(five);
            var cut = FileAsked.Fit(five, 300) is ({ } some, true) && some[0] == five[0] && some[4] == five[4] && some[1].Length < five[1].Length && some[1].EndsWith(" …", StringComparison.Ordinal) && some.Sum(FileAsked.Cost) <= 300;
            var book = Enumerable.Range(1, 600).Select(i => $"Page {i} of a textbook with a good many words on it, as they are.").ToList();
            var slides = Enumerable.Range(1, 60).Select(i => $"Slide {i}. " + string.Concat(Enumerable.Repeat("Words on a slide. ", 20))).ToList();
            var sixty = FileAsked.Fit(slides, 1600) is ({ } begun, true) && begun.Select((t, i) => t.StartsWith($"Slide {i + 1}.", StringComparison.Ordinal)).All(x => x);
            return Task.FromResult(fits && cut && FileAsked.Fit(book, 1600) is null && sixty);
        });

        await Check("file asked (12-24): the sentence quoted from the material says the thing: joined where a slide breaks it, never a homework question, one for each part of a long point", () =>
        {
            KnowledgeHit Page(int page, string text) => new("ABC123_L5.pdf", text, 1, page, 1, text, null, "keyword", "material");
            KnowledgeHit[] zh =
            [
                Page(2, "先来先服务（FCFS）\n按进程到达的先后顺序运行，不抢占。\n短进程排在长进程后面，要等很久，这叫护航效应。\n平均等待时间是 17 毫秒。"),
                Page(3, "最短作业优先（SJF）\n每次挑运行时间最短的进程。\n平均等待时间是 3 毫秒，是最小的。\n长进程可能一直等不到，这叫饥饿。"),
                Page(4, "时间片轮转（RR）\n给每个进程一小段时间，用完就排到队尾。\n时间片太大就退化成先来先服务；太小则切换太频繁，开销变大。\n平均等待时间约为 5.67 毫秒。"),
                Page(5, "作业第 1 题：算出四个进程的平均等待时间。\n作业第 2 题：说明护航效应和饥饿的区别。"),
            ];
            KnowledgeHit[] en = [Page(2, "Load factor\n• Load factor = number of items / number of buckets\n• Resize the table when the load factor exceeds\n0.75\n• Resizing doubles the number of buckets"),
                Page(3, "Collisions\n• Two keys can map to the same bucket: a collision\n• Chaining keeps a linked list in each bucket\n• Exercise: explain a collision in your own words")];
            (string Words, KnowledgeHit[] In, double Enough, string Quoted)[] cases =
            [
                ("护航效应", zh, 0.75, "短进程排在长进程后面，要等很久，这叫护航效应。"),
                ("饥饿", zh, 0.75, "长进程可能一直等不到，这叫饥饿。"),
                ("时间片太大 太小", zh, 0.75, "时间片太大就退化成先来先服务；太小则切换太频繁，开销变大。"),
                ("先来先服务按进程到达的先后顺序运行，平均等待时间是17毫秒；最短作业优先每次挑运行时间最短的进程；时间片轮转给每个进程一小段时间", zh, 0.3,
                    "按进程到达的先后顺序运行，不抢占。|每次挑运行时间最短的进程。|给每个进程一小段时间，用完就排到队尾。"),
                ("时间片轮转", [Page(4, "时间片轮转\n时间片轮转给每个进程一小段时间，用完就排到队尾。")], 0.75, "时间片轮转给每个进程一小段时间，用完就排到队尾。"),
                ("银行家算法", zh, 0.75, ""), ("天气怎么样", zh, 0.3, ""),
                ("collision", en, 0.75, "Two keys can map to the same bucket: a collision"),
                ("chaining", en, 0.75, "Chaining keeps a linked list in each bucket"),
                ("Resize the table when the load factor exceeds 0.75.", en, 0.3, "Resize the table when the load factor exceeds 0.75"),
                ("deadlock", en, 0.75, ""),
            ];
            var wrong = 0;
            foreach (var (words, read, enough, quoted) in cases)
            {
                var got = string.Join("|", OriginalWords.For(words, read, enough).Select(o => o.Sentence));
                if (got == quoted) continue;
                wrong++;
                Console.WriteLine($"      {words}: \"{got}\", not \"{quoted}\"");
            }

            (string Said, string Subject)[] subjects = [("第5讲里护航效应是什么", "护航效应"), ("时间片太大或太小各会怎样", "时间片太大 太小"), ("what is a collision in the week 7 slides?", "collision"), ("什么是饥饿？", "饥饿")];
            foreach (var (said, subject) in subjects)
                if (FileAsked.Subject(said) != subject) { wrong++; Console.WriteLine($"      {said}: about \"{FileAsked.Subject(said)}\", not \"{subject}\""); }
            return Task.FromResult(wrong == 0);
        });

        await Check("chat ledger (12-24): a fraction in a calculation is no date, a day the materials do not say still is", () =>
        {
            var day = new DateTime(2026, 12, 24);
            return Task.FromResult(CogniCustosRuntime.UnsaidDay("With 10 buckets and 5 items the load factor would be 5/10 = 0.5.", "Load factor = items / buckets", day) is null
                && CogniCustosRuntime.UnsaidDay("The quiz is on 5/10.", "The quiz covers week 6.", day) == "5/10"
                && CogniCustosRuntime.UnsaidDay("测验在 1月9日。", "测验考第 1 讲到第 5 讲。", day) is not null);
        });

        await Check("file asked (12-24): the model reads every page of the lecture named and nothing of the notice; one source; a point is told from the page that says it", async () =>
        {
            var wrong = new List<string>();
            foreach (var language in new[] { "zh", "en" })
            {
                var (own, was, zh) = (Path.Combine(AppContext.BaseDirectory, "file-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code, language == "zh");
                try
                {
                    PromptLanguage.Set(language);
                    var rt = CogniCustosRuntime.Create(own);
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    string[] pages = zh
                        ? ["这一讲介绍三种调度算法。评价调度算法常用三个数：平均等待时间、平均周转时间、响应时间。", "先来先服务按进程到达的先后顺序运行，不抢占。", "最短作业优先每次挑运行时间最短的进程。", "时间片轮转给每个进程一小段时间，用完就排到队尾。时间片太大就退化成先来先服务；太小则切换太频繁，开销变大。", "第 5 讲作业在 1 月 8 日前交。"]
                        : ["This lecture is about three scheduling algorithms. They are compared by waiting time, turnaround time and response time.", "First come, first served runs processes in the order they arrive.", "Shortest job first always picks the process with the shortest burst.",
                            "Round robin gives each process a short time slice. A slice that is too large turns it into first come, first served; one that is too small switches too often and wastes time.", "The homework of lecture 5 is due on 8 January."];
                    var name = zh ? "ABC123_第5讲_进程调度.pdf" : "ABC123_Lecture5_Scheduling.pdf";
                    rt.KnowledgeStore!.Import(new MaterialImport(name, "material", Path.Combine(own, name), pages));
                    rt.KnowledgeStore!.Import(new MaterialImport("ABC123_Midterm_Notice.pdf", "material", Path.Combine(own, "ABC123_Midterm_Notice.pdf"), [zh ? "期中考试通知：考第 1 讲到第 5 讲，请总结复习。" : "Mid-term notice: it covers lecture 1 to lecture 5. A summary sheet is allowed."]));
                    var sum = zh ? "这一讲比较了三种调度算法。时间片太大就退化成先来先服务，太小则切换太频繁。" : "The lecture compares three scheduling algorithms. A time slice that is too small switches too often and wastes time.";
                    var more = zh ? "每换一个进程都要保存和恢复寄存器，换得越勤，真正算题的时间就越少。" : "Every switch saves and loads registers, so with many of them less time is left for the work itself.";
                    var model = new SayingModel(sum, more, more);
                    rt.AddModel(model);
                    var reply = await rt.ChatReplyAsync(zh ? "帮我总结一下第5讲" : "summarise lecture 5");
                    var read = model.Given[^1];
                    if (!pages.All(p => read.Contains(p, StringComparison.Ordinal)) || read.Contains(zh ? "期中考试通知" : "Mid-term notice", StringComparison.Ordinal)) wrong.Add(language + ": read " + read.Replace("\n", " / "));
                    if (reply.Sources.Count != 1 || reply.Sources[0].Name != name || reply.Sources[0].Page is not null) wrong.Add(language + ": sources " + string.Join(", ", reply.Sources.Select(s => s.Name + " " + s.Page)));
                    var point = await rt.ChatReplyAsync(zh ? "第二点再讲细一点" : "more on the second point");
                    if (!point.Notes.Any(n => n.Contains(zh ? "时间片太大就退化成先来先服务；太小则切换太频繁" : "one that is too small switches too often", StringComparison.Ordinal)
                            && n.Contains(zh ? "以原话为准" : "go by the material", StringComparison.Ordinal))) wrong.Add(language + ": notes " + string.Join(" | ", point.Notes));
                    var inside = await rt.ChatReplyAsync(zh ? "第5讲里响应时间是什么" : "what is response time in lecture 5?");
                    if (inside.Sources.Count == 0 || inside.Sources[0].Name != name || inside.Sources[0].Page != 1) wrong.Add(language + ": inside from " + string.Join(", ", inside.Sources.Select(s => s.Name + " " + s.Page)));
                    if (point.Sources.Count == 0 || point.Sources[0].Page != 4 || model.Given[^2].Contains(pages[4], StringComparison.Ordinal)) wrong.Add(language + ": point from " + string.Join(", ", point.Sources.Select(s => s.Name + " " + s.Page)));
                }
                finally
                {
                    PromptLanguage.Set(was);
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                }
            }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return wrong.Count == 0;
        });
    }
}
