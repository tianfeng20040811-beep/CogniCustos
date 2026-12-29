using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>Gives the answers it was handed, one after another, and keeps what it was asked.</summary>
    private sealed class SayingModel(params string[] answers) : IConstrainedModelProvider
    {
        public List<string> Given { get; } = [];
        public string Id => "builtin:saying-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Given.Add(user);
            return Task.FromResult(answers[Math.Min(Given.Count, answers.Length) - 1]);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(output.KeepPrefix ? J("chat") : """{"about_app": false}""");
    }

    /// <summary>F15 (real window on the final package, 12-24): 「第二点再讲细一点」 got the last answer again, word for word.</summary>
    private static async Task PointAskedChecksAsync()
    {
        await Check("point asked (F15): which point of the answer is meant is read in both languages; an hour, a day, a plan are none", () =>
        {
            (string Said, int? Which)[] cases =
            [
                ("第二点再讲细一点", 2), ("第二点能不能展开讲讲", 2), ("第3点没懂", 3), ("第一条是什么意思", 1), ("那第二点呢", 2), ("第二点", 2), ("最后一点再说说", 0), ("第三步为什么要这样", 3), ("第2个方面举个例子", 2), ("详细讲讲第二个原因", 2), ("把第四点解释一下", 4), ("第二个再具体一点", 2),
                ("more on the second point", 2), ("explain point 2 please", 2), ("can you expand on the third one?", 3), ("tell me more about the last point", 0), ("what does step 3 mean", 3), ("I don't understand number two", 2), ("why the first reason?", 1), ("point 2 in more detail", 2), ("terangkan lagi perkara kedua", 2),
                ("第二点钟开会", null), ("第二点钟再说", null), ("第二天再讲细一点", null), ("两点开会再说", null), ("明天下午三点讲讲作业", null), ("把第二个任务删掉", null), ("第二周的作业是什么", null), ("the second assignment is due on Friday", null), ("讲细一点", null), ("I have two points to make tomorrow", null), ("第二次小测什么时候", null), ("第三章讲什么", null), ("下周第二个会改到三点", null),
            ];
            var wrong = cases.Where(c => PointAsked.In(c.Said) != c.Which).ToList();
            foreach (var (said, which) in wrong) Console.WriteLine($"      {said}: {PointAsked.In(said)?.ToString() ?? "none"}, not {which?.ToString() ?? "none"}");
            return Task.FromResult(wrong.Count == 0);
        });

        const string paragraph = "在进程调度中，时间片的大小对系统性能有着重要影响。时间片太小会导致频繁切换，开销增大；时间片太大则退化成先来先服务。经验做法是让百分之八十的处理器突发时间短于一个时间片。";
        await Check("point asked (F15): the words of the point are taken from the answer, however it numbers them; no such point, nothing; an answer in one paragraph gives its sentence", () =>
        {
            (string Answer, int Which, string? Point)[] cases =
            [
                ("时间片太大或太小都不好：\n1. 太大：退化成先来先服务。\n2. 太小：切换太频繁，开销变大。\n\n所以一般取 10 到 100 毫秒。", 2, "太小：切换太频繁，开销变大。"),
                ("1. **太大**：退化成先来先服务。\n2. **太小**：切换太频繁。", 1, "太大：退化成先来先服务。"), ("有两点。1）太大会退化；2）太小会切换太频繁。", 2, "太小会切换太频繁。"), ("一、栈后进先出。\n二、队列先进先出。", 2, "队列先进先出。"),
                ("第一，栈后进先出。\n第二，队列先进先出。", 2, "队列先进先出。"), ("The four conditions in the lecture are: mutual exclusion, hold and wait, no preemption, and circular wait.", 3, "no preemption"), ("The four conditions are Mutual exclusion, Hold and wait, No preemption, and Circular wait. Mutual exclusion means only one process can use the resource at a time. Hold and wait means a process holds one resource while waiting for another. No preemption means a resource cannot be taken away by force. Circular wait is a circle of processes.", 3, "No preemption"), ("① 链地址法 ② 开放定址法", 2, "开放定址法"), ("- 链地址法：挂成一串\n- 开放定址法：往后找空位", 2, "开放定址法：往后找空位"), ("首先，要算出位置。其次，要处理冲突。最后，表满了要扩容。", 0, "表满了要扩容。"),
                ("1. Too large: it becomes first come, first served.\n2. Too small: it switches too often.\n   - each switch costs time\n3. Typical values are 10 to 100 ms.", 2, "Too small: it switches too often.\n- each switch costs time"), ("First, hash the key. Second, look for a free slot.", 2, "look for a free slot."),
                ("装填因子超过 0.75 就扩容，一般取 1.5 倍。", 2, null), ("1. 只有一点。", 2, null), ("1. 甲\n2. 乙", 3, null), ("", 1, null), ("栈后进先出。队列先进先出。", 2, null),
            ];
            var wrong = cases.Where(c => PointAsked.Of(c.Answer, c.Which) != c.Point).ToList();
            foreach (var (answer, which, point) in wrong) Console.WriteLine($"      {which} of {answer.Replace("\n", " / ")}: {PointAsked.Of(answer, which)?.Replace("\n", " / ") ?? "none"}");
            // one paragraph: the sentence that stands there
            (string Answer, int Which, (string, int)? Sentence)[] plain =
            [
                (paragraph, 2, ("时间片太小会导致频繁切换，开销增大；时间片太大则退化成先来先服务。", 2)), (paragraph, 0, ("经验做法是让百分之八十的处理器突发时间短于一个时间片。", 3)), (paragraph, 4, null), ("只有一句话。", 1, null),
                ("Round robin gives each process a slice of 0.5 ms. If it is too large, it becomes first come, first served. If it is too small, it switches often.", 2, ("If it is too large, it becomes first come, first served.", 2)),
                ("1. 栈后进先出。\n2. 队列先进先出。", 3, null), ("", 1, null),
            ];
            var other = plain.Where(c => PointAsked.Sentence(c.Answer, c.Which) != c.Sentence).ToList();
            foreach (var (answer, which, _) in other) Console.WriteLine($"      sentence {which} of {answer.Replace("\n", " / ")}: {PointAsked.Sentence(answer, which)?.ToString() ?? "none"}");
            return Task.FromResult(wrong.Count + other.Count == 0);
        });

        await Check("point asked (F15, real window 12-24): more on one point is asked with that point's words; an answer that repeats the last one is asked for once more, and a second repeat is said to be all there is", async () =>
        {
            const string first = "时间片太大或太小都不好：\n1. 太大：退化成先来先服务，后面的进程要等很久。\n2. 太小：切换太频繁，大部分时间花在切换上。\n3. 一般取 10 到 100 毫秒。";
            const string more = "每次切换都要保存和恢复寄存器，大约要 0.1 毫秒。要是时间片只有 0.2 毫秒，三分之一的时间就白白用掉了；取 20 毫秒，浪费不到百分之一。";
            const string firstEn = "Both are bad:\n1. Too large: it turns into first come, first served.\n2. Too small: the switches take most of the time.";
            const string moreEn = "Saving and loading the registers costs about 0.1 ms. With a slice of 0.2 ms a third of the processor is wasted; with 20 ms it is under one percent.";
            var wrong = new List<string>();
            foreach (var slow in new[] { false, true })
                foreach (var (language, said, answers, calls, want, holds, without) in new (string, string, string[], int, string, string, string)[]
                         {
                             ("zh", "第二点再讲细一点", [first, more], 2, more, "大部分时间花在切换上", "10 到 100 毫秒"),
                             ("zh", "第二点再讲细一点", [first, first, more], 3, more, "大部分时间花在切换上", "后面的进程要等很久"),
                             ("zh", "第二点再讲细一点", [first, first, first], 3, "这一点我讲不出更细的了", "大部分时间花在切换上", "后面的进程要等很久"),
                             ("zh", "第二点再讲细一点", [first, "太小：切换太频繁，大部分时间花在切换上。", more], 3, more, "大部分时间花在切换上", "后面的进程要等很久"),
                             ("en", "more on the second point", [firstEn, firstEn, moreEn], 3, moreEn, "the switches take most of the time", "it turns into first come"),
                             ("en", "explain point 2 in more detail", [firstEn, firstEn, firstEn], 3, "I can't say more about this point", "the switches take most of the time", "it turns into first come"),
                             ("zh", "第二点再讲细一点", [paragraph, paragraph, more], 3, more, "时间片太小会导致频繁切换", "百分之八十"),
                             ("zh", "第二点再讲细一点", [paragraph, paragraph, paragraph], 3, "这一点我讲不出更细的了", "时间片太小会导致频繁切换", "百分之八十"),
                             ("zh", "第五点再讲细一点", [first, first], 2, "时间片太大或太小都不好", "第五点再讲细一点", "你的回答里有这样一点"),   // there is no fifth: the usual way
                         })
                {
                    var (own, was) = (Path.Combine(AppContext.BaseDirectory, "point-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code);
                    try
                    {
                        PromptLanguage.Set(language);
                        var rt = CogniCustosRuntime.Create(own);
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                        var model = new SayingModel(answers);
                        rt.AddModel(model);
                        await rt.ChatReplyAsync(language == "zh" ? "时间片太大或太小会怎样？" : "what happens if the time slice is too large or too small?");
                        if (slow) for (var i = 0; i < 3; i++) rt.NoteFrameTime(9000);
                        var reply = await rt.ChatReplyAsync(said);
                        var ok = reply.Notes.Any(n => n.StartsWith("上一条没有分点，我按第 2 句来讲：「时间片太小", StringComparison.Ordinal)) == ReferenceEquals(answers[0], paragraph) && model.Given.Count == calls && reply.Answer.StartsWith(want, StringComparison.Ordinal) && model.Given[^1].Contains(holds, StringComparison.Ordinal)
                                 && !model.Given[^1].Contains(without, StringComparison.Ordinal) && rt.Gate.Pending().Count == 0 && reply.ByProgram == want.StartsWith(language == "zh" ? "这一点" : "I can't", StringComparison.Ordinal);
                        if (!ok) wrong.Add($"{said} (slow {slow}): {model.Given.Count} calls, program {reply.ByProgram}, {reply.Answer.Replace("\n", " / ")} | asked with: {model.Given[^1].Replace("\n", " / ")}");
                    }
                    finally
                    {
                        PromptLanguage.Set(was);
                        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                        try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
                    }
                }

            // the program was closed, the conversation is opened again from the list
            var home = Path.Combine(AppContext.BaseDirectory, "point-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(home);
                rt.KeepConversations = true;
                rt.AddModel(new SayingModel(first));
                await rt.ChatReplyAsync("时间片太大或太小会怎样？");
                var again = CogniCustosRuntime.Create(home);
                again.KeepConversations = true;
                var model = new SayingModel(first, more);
                again.AddModel(model);
                var opened = again.Conversations.Latest() is { } id && again.OpenConversation(id);
                var reply = await again.ChatReplyAsync("第二点再讲细一点");
                // the steps of the user guide are the guide's: a model does not make more of them
                var guide = new SayingModel(first, first);
                var third = CogniCustosRuntime.Create(home);
                third.AddModel(guide);
                var how = await third.ChatReplyAsync("这个软件怎么导入课件？");
                await third.ChatReplyAsync("第二步再讲细一点");
                if (how.Route?.Kind != "how-to" || guide.Given.Any(g => g.Contains("你的回答里有这样一点", StringComparison.Ordinal))) wrong.Add($"after the guide ({how.Route?.Kind}): {guide.Given[^1].Replace("\n", " / ")}");
                if (!opened || reply.Answer != more || !model.Given[0].Contains("你的回答里有这样一点", StringComparison.Ordinal)) wrong.Add($"opened again ({opened}): {reply.Answer.Replace("\n", " / ")} | {model.Given[0].Replace("\n", " / ")}");
            }
            finally
            {
                PromptLanguage.Set("zh");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(home, true); } catch { /* left for the next clean */ }
            }

            foreach (var line in wrong) Console.WriteLine("      " + line);
            return wrong.Count == 0;
        });
    }
}
