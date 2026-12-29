using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>12-24: the 1.5B gave shortest job first the drawback of first come first served, by its name (护航效应).</summary>
    private static async Task OtherThingChecksAsync()
    {
        await Check("other thing (12-24): an effect that the page tells of another thing is seen in an answer, and the page's words on the thing asked about are given; an answer that compares, denies or is right stays", () =>
        {
            IReadOnlyList<KnowledgeHit> zh =
            [
                new KnowledgeHit("os.pdf", "先来先服务（FCFS）按到达的先后运行进程。它的缺点是长进程会让后面的短进程等很久，这叫护航效应。", 1, 2, 7),
                new KnowledgeHit("os.pdf", "最短作业优先（SJF）先运行最短的进程，平均等待时间最短。长进程可能一直等不到，这叫饥饿。", 1, 3, 7),
                new KnowledgeHit("os.pdf", "时间片轮转（RR）让每个进程轮流运行一个时间片。时间片太大就变成先来先服务，太小则切换太频繁。", 1, 4, 7),
            ];
            IReadOnlyList<KnowledgeHit> en =
            [
                new KnowledgeHit("os.pdf", "First come first served (FCFS) runs processes in the order they arrive. Its drawback is that one long process makes the short ones behind it wait. This is called the convoy effect.", 1, 2, 7),
                new KnowledgeHit("os.pdf", "Shortest job first (SJF) runs the shortest process first. Long processes may never run; this is called starvation.", 1, 3, 7),
                new KnowledgeHit("mem.pdf", "FIFO replaces the page that came in first. More frames can give more faults. This is called Belady's anomaly.", 1, 4, 8), new KnowledgeHit("mem.pdf", "LRU replaces the page not used for the longest time.", 1, 5, 8),
            ];
            IReadOnlyList<KnowledgeHit> more = [.. zh, new KnowledgeHit("os.pdf", "优先级调度先运行优先级最高的进程。", 1, 5, 7), new KnowledgeHit("os.pdf", "多级队列把进程分成几队，高一级的先运行。长进程可能一直等不到，这叫饥饿。", 1, 6, 7)];
            // 12-25, the packed 1.1.2 on a lecture with a heading on every page: a right answer on first come first served was put "right"
            IReadOnlyList<KnowledgeHit> lec =
            [
                new KnowledgeHit("l5.pdf", "第5讲：进程调度\n这一讲介绍三种调度算法：先来先服务、最短作业优先、时间片轮转。\n评价调度算法常用三个数：平均等待时间、平均周转时间、响应时间。", 1, 1, 9),
                new KnowledgeHit("l5.pdf", "先来先服务\n先来先服务按进程到达的先后顺序运行，不抢占。\n按 P1、P2、P3 的顺序运行，等待时间是 0、24、27 毫秒。\n平均等待时间是 17 毫秒。\n缺点：短进程排在长进程后面，要等很久，这叫护航效应。", 1, 2, 9),
                new KnowledgeHit("l5.pdf", "最短作业优先\n最短作业优先每次挑运行时间最短的进程。\n平均等待时间是 3 毫秒，是三种算法里最小的。\n缺点：事先不知道进程要运行多久，只能估计；长进程可能一直轮不到，这叫饥饿。", 1, 3, 9),
                new KnowledgeHit("l5.pdf", "时间片轮转\n时间片轮转给每个进程一小段时间，用完就排到队尾。\n平均等待时间约为 5.67 毫秒。\n时间片太大就退化成先来先服务；太小则切换太频繁，开销变大。", 1, 4, 9),
            ];
            IReadOnlyList<KnowledgeHit> lecEn =
            [
                new KnowledgeHit("l5en.pdf", "Lecture 5: scheduling\nToday: first come first served, shortest job first, round robin.\nWe compare the average waiting time.", 1, 1, 9),
                new KnowledgeHit("l5en.pdf", "First come first served\nProcesses run in the order they arrive.\nThe average waiting time is 17 ms.\nDrawback: short processes behind a long one wait a long time. This is called the convoy effect.", 1, 2, 9),
                new KnowledgeHit("l5en.pdf", "Shortest job first\nThe shortest process runs first.\nThe average waiting time is 3 ms.\nDrawback: the length must be guessed, and long processes may never run. This is called starvation.", 1, 3, 9),
            ];
            (IReadOnlyList<KnowledgeHit> Pages, string Subject, string Question, string Answer, string? Quote)[] cases =
            [
                (lec, "先来先服务", "先来先服务有什么缺点", "先来先服务的缺点是短进程排在长进程后面，要等很久，这叫护航效应。", null),
                (lec, "先来先服务", "先来先服务有什么缺点", "长进程会让后面的短进程等很久，这叫护航效应。", null),
                (lec, "最短作业优先", "最短作业优先有什么缺点", "事先不知道进程要运行多久；长进程可能一直轮不到，这叫饥饿。", null),
                (lec, "最短作业优先", "最短作业优先有什么缺点", "它的缺点是短进程排在长进程后面，要等很久，这叫护航效应。", "一直轮不到"),
                (lec, "先来先服务", "先来先服务有什么缺点", "它的缺点是事先不知道进程要运行多久，只能估计；长进程可能一直轮不到，这叫饥饿。", "排在长进程后面"),
                (lec, "时间片轮转", "时间片轮转有什么缺点", "它的缺点是事先不知道进程要运行多久，只能估计；长进程可能一直轮不到，这叫饥饿。", "一小段时间"),
                (lecEn, "first come first served", "what is the drawback of first come first served", "Its drawback is that short processes behind a long one wait a long time. This is called the convoy effect.", null),
                (lecEn, "shortest job first", "what is the drawback of shortest job first", "Its drawback is that long processes may never run. This is called starvation.", null),
                (lecEn, "shortest job first", "what is the drawback of shortest job first", "Its drawback is that short processes behind a long one wait a long time. This is called the convoy effect.", "never run"),
                (zh, "短作业优先", "短作业优先有什么缺点", "短作业优先（SMP）按作业的长度运行进程。它的缺点是长进程会让后面的短进程等很久，这叫护航效应。", "饥饿"),
                (zh, "短作业优先", "短作业优先有什么缺点", "它的缺点是长进程会让后面的短进程等很久，这叫护航效应。", "饥饿"),
                (zh, "短作业优先", "那短作业优先呢", "它的缺点是长进程会让后面的短进程等很久，这叫护航效应。", "饥饿"),
                (zh, "短作业优先", "短作业优先有什么缺点", "它的缺点是长进程可能一直等不到，这叫饥饿。", null),
                (zh, "短作业优先", "短作业优先有什么缺点", "短作业优先没有护航效应，但长进程会饥饿。", null),
                (zh, "短作业优先", "短作业优先有什么缺点", "先来先服务会出现护航效应，短作业优先会让长进程饥饿。", null),
                (zh, "先来先服务", "先来先服务有什么缺点", "它的缺点是护航效应：长进程让后面的短进程等很久。", null),
                (zh, "先来先服务", "先来先服务有什么缺点", "它的缺点是长进程可能一直等不到，这叫饥饿。", "护航效应"),
                (zh, "护航效应", "护航效应是什么", "护航效应是长进程让后面的短进程等很久。", null),
                (zh, "银行家算法", "银行家算法是什么", "银行家算法会出现护航效应。", null),
                // the page does not say it, and it is so: what a model knows besides is left alone
                (more, "优先级调度", "优先级调度有什么缺点", "优先级低的进程会一直得不到处理机，这叫饥饿。", null),
                (more, "多级队列", "多级队列有什么缺点", "低一级的队列里长进程可能一直等不到，这叫饥饿。", null),
                (en, "shortest job first", "what is the drawback of shortest job first", "Shortest job first runs the shortest process. Its drawback is that one long process makes the short ones behind it wait. This is called the convoy effect.", "starvation"),
                (en, "shortest job first", "what is the drawback of shortest job first", "Shortest job first runs the shortest process. Its drawback is that long processes may never run, which is called starvation.", null),
                (en, "SJF", "and SJF?", "SJF runs short processes first. Its drawback is starvation of long ones.", null),
                (en, "SJF", "and SJF?", "SJF avoids the convoy effect, but long processes may starve.", null),
                (en, "LRU", "does LRU have a drawback", "LRU has a drawback: more frames can give more faults, which is called Belady's anomaly.", "longest time"),
                (en, "LRU", "does LRU have a drawback", "Unlike FIFO, LRU never shows Belady's anomaly.", null),
            ];
            var wrong = 0;
            foreach (var c in cases)
            {
                var got = OtherThing.Find(c.Subject, c.Question, c.Answer, c.Pages);
                if (c.Quote is null ? got is null : got?.Quote.Contains(c.Quote, StringComparison.Ordinal) == true) continue;
                wrong++;
                Console.WriteLine($"      {c.Subject} / {c.Answer}: {(got is { } g ? $"{g.Quote} | {g.Name} of {g.Of}" : "nothing")}");
            }

            return Task.FromResult(wrong == 0);
        });

        await Check("other thing: asked again (12-25): the same question in the same words is answered anew; one that leans on what was said keeps it", () =>
        {
            (string Earlier, string Now, bool Same)[] rows =
            [
                ("先来先服务有什么缺点", "先来先服务有什么缺点？", true), ("What is a hash table?", "what is a hash table", true), ("再举一个例子吧", "再举一个例子吧", false), ("为什么", "为什么？", false),
                ("那短作业优先呢", "那短作业优先呢", false), ("give me one more example", "give me one more example", false), ("先来先服务有什么缺点", "先来先服务有什么优点", false), ("explain this in simple words", "explain this in simple words", false),
            ];
            foreach (var r in rows.Where(r => AskedAgain.Same(r.Earlier, r.Now) != r.Same).ToList()) Console.WriteLine($"      {r.Earlier} / {r.Now}: want {r.Same}");
            return Task.FromResult(rows.All(r => AskedAgain.Same(r.Earlier, r.Now) == r.Same));
        });
    }
}
