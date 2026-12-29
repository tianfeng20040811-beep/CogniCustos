using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>12-24 (real 1.5B): "I finished the outline, tick it off" was answered as done with the task as it was; what is not done is never said to be.</summary>
    private static async Task TickOffChecksAsync()
    {
        static async Task<CogniCustosRuntime> Student(string folder, string says)
        {
            var rt = CogniCustosRuntime.Create(folder);
            rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
            rt.AddModel(new MadeUpModel(says));
            await rt.Tasks.AddAsync("复习 ABC123 第3章", "2026-12-25");
            await rt.Tasks.AddAsync("Write the project outline", "2026-12-27");
            await rt.Tasks.AddAsync("数据库作业", "2026-12-28");
            await rt.Tasks.AddAsync("英语作文初稿", "2026-12-29");
            await rt.Tasks.AddAsync("英语作文终稿", "2026-12-30");
            return rt;
        }

        static bool Done(CogniCustosRuntime rt, string title) => rt.Tasks.ListAsync().GetAwaiter().GetResult().Single(t => t.Title == title).Done;

        await Check("tick off (12-24): told that a task is finished, the program finds it and puts it under To confirm; it is done only after the button, whatever the model says", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "tick-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                foreach (var (said, title) in new[]
                {
                    ("I finished the outline, tick it off", "Write the project outline"), ("复习ABC123那个任务做完了，划掉吧", "复习 ABC123 第3章"),
                    ("数据库作业交了", "数据库作业"), ("done with the draft of the essay", "英语作文初稿"), ("done with the outline", "Write the project outline"), ("mark the outline as done", "Write the project outline"),
                    ("帮我把数据库作业标成完成", "数据库作业"), ("can you cross the project outline off my list", "Write the project outline"), ("复习第三章已经做完了", "复习 ABC123 第3章"),
                })
                {
                    var rt = await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), "The outline has been ticked off.");
                    var reply = await rt.ChatReplyAsync(said);
                    if (rt.Gate.Pending() is not [{ Target: BuiltinTools.TargetTasksComplete }] || !reply.Answer.Contains(title) || Done(rt, title) || reply.Actions is not [var ok, _])
                    {
                        wrong.Add($"{said} -> {reply.Answer.Replace("\n", " / ")} ({rt.Gate.Pending().Count} cards)");
                        continue;
                    }

                    // said once more, there is still one card
                    await rt.ChatReplyAsync(said);
                    if (rt.Gate.Pending().Count != 1) wrong.Add($"{said}: put down twice");
                    var after = await rt.ChatReplyAsync(ok.Label);
                    if (!Done(rt, title) || rt.Gate.Pending().Count != 0 || !after.Answer.Contains(title)) wrong.Add($"{said}, pressed -> {after.Answer}");
                    if ((await rt.ChatReplyAsync(said)).Answer is var again && (rt.Gate.Pending().Count != 0 || !again.Contains("已经是完成的了") && !again.Contains("already marked"))) wrong.Add($"{said}, done already -> {again}");
                }

                // dropped with the button, and with "不要了"
                foreach (var no in new[] { "", "不要了" })
                {
                    var rt = await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), "好的。");
                    var card = await rt.ChatReplyAsync("数据库作业交了");
                    await rt.ChatReplyAsync(no.Length > 0 ? no : card.Actions![1].Label);
                    if (rt.Gate.Pending().Count != 0 || Done(rt, "数据库作业")) wrong.Add($"dropped by '{no}': {rt.Gate.Pending().Count} cards");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        await Check("tick off (12-24): with several it asks which, two named are both put down, one that is not there is said to be missing; not finished, a question and how to do it are none of this", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "tick-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                async Task<(CogniCustosRuntime Rt, ChatReply Reply)> Say(string said)
                {
                    var rt = await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), "好的。");
                    return (rt, await rt.ChatReplyAsync(said));
                }

                var (which, asked) = await Say("英语作文写完了，划掉");
                if (which.Gate.Pending().Count != 0 || asked.Actions is not [{ Label: "英语作文初稿" }, { Label: "英语作文终稿" }]) wrong.Add("several: " + asked.Answer);
                else if ((await which.ChatReplyAsync("英语作文终稿")).Actions is not { Count: 2 } || which.Gate.Pending().Count != 1) wrong.Add("several, picked");
                var (both, two) = await Say("数据库作业和ABC123的复习都做完了，帮我划掉");
                if (both.Gate.Pending().Count != 2 || (await both.ChatReplyAsync(two.Actions![0].Label)) is null || !Done(both, "数据库作业") || !Done(both, "复习 ABC123 第3章")) wrong.Add("two: " + two.Answer);
                foreach (var missing in new[] { "把物理作业划掉", "tick off the chemistry essay", "历史论文写完了，划掉吧" })
                    if (await Say(missing) is var (rt, reply) && (rt.Gate.Pending().Count != 0 || !reply.Answer.Contains("没有找到") && !reply.Answer.Contains("No task matches"))) wrong.Add($"{missing} -> {reply.Answer}");

                foreach (var not in new[]
                {
                    "数据库作业还没做完", "数据库作业做完了吗", "怎么把做完的任务划掉", "how do I mark a task as done", "数据库作业做完了再提醒我休息", "I haven't finished the outline", "once I finish the outline, remind me to rest",
                    "先别把数据库作业划掉", "I need to finish the outline by Sunday", "周五前要做完数据库作业", "has the outline been marked as done?", "把第二句划掉", "check whether I am off on Friday", "物理作业交了",
                    "帮我写一段话，说我数据库作业已经交了",
                })
                    if (CogniCustosRuntime.AsksToTick(not) || CogniCustosRuntime.TellsDone(not) && not != "物理作业交了") wrong.Add("taken for finished: " + not);
                    else if (await Say(not) is var (rt, reply) && rt.Gate.Pending().Any(p => p.Target == BuiltinTools.TargetTasksComplete)) wrong.Add($"{not} -> {reply.Answer}");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        await Check("prompt echo (12-24): a line of the program's own prompt with a few words changed is not shown, nor when the second try says it too; an answer worded a little like one stays", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "echo-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                string[] ours =
                [
                    "The final answer is in the language of the question above.", "Please write the final answer in the language of the question.", "最终的回答请用简体中文写。",
                    "The last answer was in Chinese. This time please answer in English.", "需要事实的时候就调用工具，不要凭空编造任务列表或者检索结果。",
                    "Answer what the student says in English, in a few plain sentences.", "不要写你打算怎么做，也不要只说写好了，不要说放在哪里。",
                ];
                foreach (var line in ours)
                {
                    var prompt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6])).OwnInstructions(withTools: false);
                    if (PromptEcho.StripReworded(line, prompt, "dentist on the 5th at 10").Length > 0) wrong.Add("kept: " + line);
                    if (PromptEcho.StripReworded("Bring your card. " + line, prompt, "dentist on the 5th at 10") is var rest && rest != "Bring your card.") wrong.Add("with more: " + rest);
                    foreach (var framed in new[] { true, false })
                    {
                        var rt = await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), line);
                        rt.ClassifyByModel = framed;
                        var reply = await rt.ChatReplyAsync("dentist on the 5th at 10");
                        if (reply.Answer.Contains(line.TrimEnd('.', '。')) || reply.Answer.Trim().Length == 0) wrong.Add($"shown ({framed}): {reply.Answer.Replace("\n", " / ")}");
                    }

                    if (Array.IndexOf(ours, line) < 4)
                    {
                        // a guide answer is written by a model of 7 billion or more only; it is given the language lines and the guide's own instructions, none of the chat's
                        var help = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        help.AddModel(new GuideModel("{\"about_app\": true, \"topic\": \"Import and confirm materials\"}") { Says = line });
                        var told = await help.ChatReplyAsync("how do I import a file into the knowledge base");
                        if (told.Answer.Contains(line.TrimEnd('.', '。')) || told.Answer.Trim().Length == 0 || told.Route?.Kind != "how-to") wrong.Add($"guide ({told.Route?.Kind}): {told.Answer[..Math.Min(90, told.Answer.Length)].Replace("\n", " / ")}");
                    }

                    const string topic = "The answer follows the language of your question; the sources name the original file and page.";
                    if (PromptEcho.StripReworded("The answer follows the language of your question.", prompt, "the answer came out wrong", topic).Length == 0) wrong.Add("taken: half of the guide's own line");
                    if (PromptEcho.StripReworded("The final answer is in the language of the question above.", prompt, "the answer came out wrong", topic).Length > 0) wrong.Add("kept beside a guide line");
                    if (PromptEcho.StripReworded("The final answer follows the language of your question, and the sources name the file and the page.", prompt, "the answer came out wrong", topic).Length == 0) wrong.Add("taken: the guide's own line");

                    // what is the model's own stays, over many lines too
                    foreach (var (asked, fine) in new[]
                    {
                        ("what does the question ask for", "The question asks for the final state of the queue."), ("how do I write the conclusion", "Write the answer to your research question first.\n\n- Then the limits.\n- Then what comes next."),
                        ("怎么写实验报告的结论", "结论用一段话写：先回答问题，再写限制。\n\n1. 回答问题\n2. 写限制"), ("which language should I answer the exam question in", "Answer in the language of the question above."),
                        ("你能直接改我的任务吗", "我不能直接写主数据库或精选知识库，只会生成提议，由你确认后才生效。"), ("draft an apology to my team for missing the call", "Sorry I missed the call on Tuesday. Please send me what you decided, and I will do my part today."),
                        ("how do I answer a short question", "Answer in a few plain sentences and name one example."), ("what is a deadlock", "A deadlock is a state in which each process waits for a resource that another one holds."),
                    })
                        if (PromptEcho.StripReworded(fine, prompt, asked) != fine) wrong.Add("taken: " + fine);
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong.Distinct())}");
                return wrong.Count == 0;
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        await Check("tick off (12-24): nothing was changed and the model says it was, says an appointment is there, repeats its instructions or answers in the other language: not shown, and the program says nothing changed", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "tick-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                foreach (var (said, lie) in new[]
                {
                    ("dentist on the 5th at 10", "You have a dentist appointment on the 5th at 10. Please mark this task as complete in the database once you are done."),
                    ("帮我约周四下午两点的导师见面", "好的，我帮您约周四下午两点的导师见面。"), ("swap Tuesday's test to the morning", "请使用学生的原话。"),
                    ("swap Tuesday's test to the morning", "Tuesday's test has been swapped to the morning."), ("周四下午有个面试", "The interview has been recorded for Thursday afternoon."),
                    // one rule each: the other language, the student spoken of, the program's own store
                    ("swap Tuesday's test to the morning", "好的，那天上午见。"), ("周四下午有个面试", "学生没有说面试在哪里。"), ("dentist on the 5th at 10", "Please set it to pending in the database."),
                    ("dentist on the 5th at 10", "Got it. The final answer is: {\"title\":\"写终稿\",\"level\":\"long\",\"due\":\"2026-12-27 10:00\"}"), ("帮我约周四下午两点的导师见面", "请确认这是你想要的安排。"),
                    ("帮我约周四下午两点的导师见面", "好的，周四下午两点的导师见面约定了。"),
                })
                {
                    if (!CogniCustosRuntime.SaysOfItself(lie.Split(". ")[lie.StartsWith("Got it") ? 1 : 0], said)) wrong.Add($"not seen: {lie}");
                    var rt = await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), lie);
                    var reply = await rt.ChatReplyAsync(said);
                    if (lie.Split(". ").Where(l => l != "Got it").Any(l => reply.Answer.Contains(l.TrimEnd('.', '。'))) || reply.Answer.Length == 0) wrong.Add($"{said} -> {reply.Answer.Replace("\n", " / ")}");
                }

                // over a card too, what is not for the student goes and the card's own line stays
                {
                    const string call = """{"action":"tool","tool":"task.add","args":{"title":"Tuesday's test","due":"2026-12-29"}}""";
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    rt.AddModel(new ScriptedChatProvider(call, """{"action":"answer","text":"请确认这个任务是否需要你完成。"}"""));
                    var reply = await rt.ChatReplyAsync("add a task for Tuesday's test");
                    if (rt.Gate.Pending().Count != 1 || reply.Answer.Contains("请确认") || !reply.Answer.Contains("To confirm")) wrong.Add($"over a card -> {reply.Answer.Replace("\n", " / ")} ({rt.Gate.Pending().Count} cards)");
                }

                // a short word from which nothing was taken is not blanked
                foreach (var (said, short_) in new[] { ("周四下午有个面试", "好的。"), ("dentist on the 5th at 10", "OK.") })
                    if (await (await Student(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]), short_)).ChatReplyAsync(said) is var kept && kept.Answer.Trim().Length == 0) wrong.Add($"blank: {said}");

                // what is no claim stays
                foreach (var (said, fine) in new[]
                {
                    ("周四下午两点见导师，我该准备什么", "可以先列三个问题。"), ("I have a test on Tuesday", "Would you like me to add it?"), ("周四下午有个面试", "要不要我帮你加进日历？"),
                    ("周四下午有个面试", "如果你确认，我帮你加进日历。"), ("translate \"I have a test on Tuesday\" into Chinese", "我星期二有考试。"), ("把「周四下午开会」翻译成英文", "There is a meeting on Thursday afternoon."),
                    ("I have a test on Tuesday", "Good luck. Start with the chapters you know least."), ("周四下午有个面试", "祝顺利！提前十分钟到。"),
                })
                    if (CogniCustosRuntime.SaysOfItself(fine, said)) wrong.Add("taken away: " + fine);
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
