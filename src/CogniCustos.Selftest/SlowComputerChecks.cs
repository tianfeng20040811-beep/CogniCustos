using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>A model on this computer with a scripted frame and a scripted plain answer; <paramref name="wait"/> is how long a frame takes.</summary>
    private sealed class SlowModel(string frame, string plain, TimeSpan wait = default) : IConstrainedModelProvider
    {
        public int FrameCalls { get; private set; }
        public string Id => "builtin:slow-test";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(plain);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (!output.KeepPrefix) return """{"about_app": false}""";
            FrameCalls++;
            if (frame == "throw") throw new InvalidOperationException("scripted failure");
            await Task.Delay(wait, ct);
            return frame;
        }
    }

    /// <summary>W17 (real window, 12-24): on a slow or busy computer the student's plan was sent to the chat and lost, and the answer showed "task.add".</summary>
    private static async Task SlowComputerChecksAsync()
    {
        var thursday = new DateTime(2026, 12, 24, 1, 40, 0);
        async Task<T> With<T>(string name, SlowModel model, Func<CogniCustosRuntime, Task<T>> run, string language = "zh")
        {
            var (own, was) = (Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]), PromptLanguage.Code);
            try
            {
                PromptLanguage.Set(language);
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => thursday;
                rt.AddModel(model);
                return await run(rt);
            }
            finally
            {
                PromptLanguage.Set(was);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        }

        static void Slow(CogniCustosRuntime rt, params long[] ms) { foreach (var one in ms) rt.NoteFrameTime(one); }

        await Check("slow computer (W17): a sentence with a day or an hour to come and nothing asked is still read; a question, a text to be written and what has passed are not", async () =>
        {
            string[] plans =
            [
                "后天考线性代数", "这周日晚上八点线上班会", "周五交实验报告", "明天下午三点小组讨论", "下周二数据库小测", "12月28号去医院复查", "今晚九点和爸妈视频", "周六早上十点打羽毛球",
                "我周五下午三点有个面试，帮我放进去，顺便告诉我那天还有没有别的事", "I have an interview on Friday at 3pm, put it in please, and is there anything else that day?",
                "26号前交选课表", "下午两点图书馆还书", "圣诞节和室友吃饭", "明早八点体检，空腹", "下周一开始实习",
                "Quiz next Tue 2pm, room B302", "Dentist on Friday at 3pm", "Lab report due Friday", "Group meeting tomorrow 4pm", "Assignment 2 is due on 28 December", "Dinner with Mei on Saturday 7pm",
                "Presentation on 29 Dec, 10am", "Badminton tonight at 9", "I have a statistics test on Monday", "Library books due 27 December", "Call home on Sunday evening", "Train leaves at 6:40am tomorrow",
            ];
            string[] others =
            [
                "明天有课吗", "周五几点交，谢谢", "when is the quiz on Friday, thanks", "后天考什么", "周五几点交", "明天下午三点有雨吗", "帮我写一条通知，说周五的讨论改到周六", "昨天的讲座挺有意思", "线性代数怎么复习", "你好", "明天的课要带什么", "写一段周五班会的开场白", "给我讲讲明天要考的特征值",
                "what's on Friday", "is there a class tomorrow?", "when is the quiz", "write a short message about Friday's meeting", "the talk yesterday was great", "how do I revise for Monday", "hello",
                "can you explain what is due on Friday", "help me prepare for the test tomorrow",
            ];
            return await With("w17read", new SlowModel(J("chat"), "好的。"), rt =>
            {
                var missed = plans.Where(p => !rt.TellsOfPlanForTests(p)).ToList();
                var taken = others.Where(rt.TellsOfPlanForTests).ToList();
                if (missed.Count + taken.Count > 0) Console.WriteLine($"      not read: {string.Join(" | ", missed)}; read: {string.Join(" | ", taken)}");
                return Task.FromResult(missed.Count + taken.Count == 0);
            });
        });

        await Check("slow computer (W17): the same sentence gets the same answer on a slow computer as on a quick one, in both languages; a question still costs no reading", async () =>
        {
            var ok = true;
            foreach (var (said, frame, language) in new[]
                     {
                         ("后天考线性代数", J("add", date: "后天", title: "考线性代数"), "zh"), ("这周日晚上八点线上班会", J("add", date: "这周日", time: "晚上八点", title: "线上班会"), "zh"),
                         ("Quiz next Tue 2pm, room B302", J("add", date: "next Tue", time: "2pm", title: "Quiz", place: "room B302"), "en"),
                     })
            {
                var answers = new List<string>();
                foreach (var slow in new[] { false, true })
                    answers.Add(await With("w17same", new SlowModel(frame, "请确认以下任务：\n- task.add  / 复习线性代数"), async rt =>
                    {
                        if (slow) Slow(rt, 9000, 9000, 9000);
                        var reply = await rt.ChatReplyAsync(said);
                        return $"{rt.FrameLight == slow} {rt.Gate.Pending().Count} {reply.Answer}";
                    }, language));
                ok &= answers[0] == answers[1] && answers[0].StartsWith("True", StringComparison.Ordinal) && !answers[0].Contains("task.add");
                if (answers[0] != answers[1]) Console.WriteLine($"      {said}: quick {answers[0]} | slow {answers[1]}");
            }

            var asked = new SlowModel(J("ask"), "不知道。");
            ok &= await With("w17ask", asked, async rt => { Slow(rt, 9000, 9000, 9000); await rt.ChatReplyAsync("后天考什么"); return asked.FrameCalls == 0; });
            return ok;
        });

        await Check("slow computer (W17): it stops counting as slow once the last three readings are back within 5 seconds; a model that fails at once is no sign of that", async () =>
        {
            var failing = new SlowModel("throw", "好的。");
            return await With("w17off", failing, async rt =>
            {
                rt.FormFirst = false;   // so that the model is asked
                Slow(rt, 9000, 9000, 9000);
                var on = rt.FrameLight;
                for (var i = 0; i < 3; i++) await rt.ChatReplyAsync("周六早上十点打羽毛球");
                var failed = rt.FrameLight && failing.FrameCalls == 3;
                Slow(rt, 6000, 6000, 6000);
                var between = rt.FrameLight;
                Slow(rt, 3000);
                var one = rt.FrameLight;
                Slow(rt, 3000);
                var off = !rt.FrameLight;
                Slow(rt, 9000, 9000);
                if (!(on && failed && between && one && off && rt.FrameLight)) Console.WriteLine($"      on {on}, after failures {failed}, at 6 s {between}, one quick {one}, two quick off {off}, again {rt.FrameLight}");
                return on && failed && between && one && off && rt.FrameLight;
            });
        });

        await Check("slow computer (W17): when the reading runs out of time a test or a hand-in is not left to the chat: the answer says nothing was written and to send it again", async () =>
        {
            var was = CogniCustosRuntime.FrameLimit;
            try
            {
                CogniCustosRuntime.FrameLimit = TimeSpan.FromMilliseconds(300);
                var said = await With("w17late", new SlowModel(J("chat"), "加油！", TimeSpan.FromSeconds(30)), async rt =>
                    (Plan: await rt.ChatReplyAsync("后天考线性代数"), Talk: await rt.ChatReplyAsync("今天好累")));
                // 12-24: read by its form when the model is too slow, so the hour is asked for; what is only talk goes to the chat, also while that question is open
                var ok = said.Plan.Answer.Contains("几点") && said.Talk.Answer == "加油！";
                if (!ok) Console.WriteLine($"      {said.Plan.Answer} | {said.Talk.Answer}");
                // 12-24, the 1.5B: "好的，我明天中午12点和你一起去吃火锅" to the first of these, and nothing was put down
                foreach (var (sentence, plan) in new[] { ("我答应小陈明天中午十二点一起吃火锅", true), ("期末考试1月12号上午九点，考场在三号楼201", true), ("周日之前把图书馆的书还了", true),
                             ("31号晚上跨年，七点半集合，体育馆门口", true), ("把周二的测验改到周三同一时间", true), ("明天好像要下雨", false), ("明天下午三点会下雨吗", false) })
                {
                    var answer = (await With("w17late2", new SlowModel(J("chat"), "加油！", TimeSpan.FromSeconds(30)), async rt => await rt.ChatReplyAsync(sentence))).Answer;
                    if ((answer == FrameMessages.T60() || answer.StartsWith("已放进待确认", StringComparison.Ordinal) || answer.Contains("所以没有改")) == plan) continue;
                    ok = false;
                    Console.WriteLine($"      {sentence}: {answer}");
                }

                return ok;
            }
            finally { CogniCustosRuntime.FrameLimit = was; }
        });

        await Check("tool names (W17): an answer that shows a call it never made says that nothing was added and how to say it; the rest of an answer, code and a name the student wrote stay", async () =>
        {
            var ok = true;
            const string None = "这次没有生成新的提议", NoneEn = "No new proposal was made this time", How = "要加或要改，请说清楚是哪件事、哪天、几点";
            static bool Once(string text, string part) => text.IndexOf(part, StringComparison.Ordinal) is >= 0 and var at && text.IndexOf(part, at + 1, StringComparison.Ordinal) < 0;
            foreach (var (said, raw, language, right) in new (string, string, string, Func<string, bool>)[]
                     {
                         ("后天考线性代数", "请确认以下任务：\n- task.add  / 复习线性代数", "zh", a => a.StartsWith(None) && Once(a, How)),
                         ("提醒我后天复习线性代数", "请确认以下任务：\n- task.add  / 复习线性代数", "zh", a => !a.Contains("请确认") && Once(a, How)),
                         ("提醒我复习线性代数", "请确认以下任务：\n- task.add  / 复习线性代数", "zh", a => !a.Contains("请确认") && Once(a, "要加请说哪天、几点、什么事")),
                         ("后天考线性代数", "好的。\n\n请确认以下任务：\n\n1. task.add\n   复习线性代数\n   截止：周五", "zh", a => a.StartsWith(None) && Once(a, How) && !a.Contains("截止")),
                         ("后天考线性代数", "先看特征值，再做两套旧题。下面是任务：\n- schedule.add / 复习", "zh", a => a == "先看特征值，再做两套旧题。"),
                         ("Algebra test on Monday", "Please confirm the following tasks:\n- task.add / revise algebra", "en", a => a.StartsWith(NoneEn) && Once(a, "say which item, the day and the time")),
                         ("Python 里怎么等一秒", "用 time.sleep(1)。\n例子：\nimport time\ntime.sleep(1)", "zh", a => a == "用 time.sleep(1)。\n例子：\nimport time\ntime.sleep(1)"),
                         ("线性代数还有哪里没看", "- kb.search / 线性代数", "zh", a => a.Contains("什么都没有")),
                         ("后天考线性代数，我在说明里看到 task.add", "task.add 是程序里面的叫法。", "zh", a => a == "task.add 是程序里面的叫法。"),
                         ("后天考线性代数", "可以先做这两步：\n- 看特征值\n- 做旧题\n\n祝顺利。", "zh", a => a == "可以先做这两步：\n- 看特征值\n- 做旧题\n\n祝顺利。"),
                     })
            {
                var reply = await With("w17name", new SlowModel(J("chat"), raw), rt =>
                {
                    rt.ClassifyByModel = false;   // the way of the planner by the rules alone, which the slow computer took
                    return rt.ChatReplyAsync(said);
                }, language);
                if (right(reply.Answer) && (said.Contains("task.add") || !reply.Notes.Append(reply.Answer).Any(t => t.Contains("task.add") || t.Contains("schedule.add")))) continue;
                ok = false;
                Console.WriteLine($"      {said}: {reply.Answer.Replace("\n", "\\n")} || {string.Join(" / ", reply.Notes)}");
            }

            return ok;
        });
    }
}
