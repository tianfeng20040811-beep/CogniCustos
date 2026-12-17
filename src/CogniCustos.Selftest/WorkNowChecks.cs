using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 57: work done in the answer, told apart from what goes into the calendar or the tasks.</summary>
internal static partial class Program
{
    private static async Task WorkNowChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        static string Frame(string act, string title = "", string date = "", string time = "") =>
            $$"""{"act": "{{act}}", "kind": "event", "which": [], "all": false, "date_text": "{{date}}", "time_text": "{{time}}", "title_text": "{{title}}", "place_text": ""}""";

        await Check("work now (design 57, R3): the request and the text a sentence brings along are told apart; a clock time is not a label", () =>
        {
            var cases = new (string Sentence, string? Request, string? Text)[]
            {
                ("把这段话翻译成英文：今天的课很有意思", "把这段话翻译成英文", "今天的课很有意思"),
                ("翻译成英文\n老师，我明天要去医院", "翻译成英文", "老师，我明天要去医院"),
                ("「作业要按时交」用英文怎么说", "用英文怎么说", "作业要按时交"),
                ("how do I say \"good luck\" in Chinese", "how do I say  in Chinese", "good luck"),
                ("make this shorter: see you at 15:30 in the hall", "make this shorter", "see you at 15:30 in the hall"),
                ("明天 15:30 开会", null, null), ("帮我写个请假条", null, null), ("注：", null, null),
            };
            var wrong = cases.Where(c => WorkNow.Parts(c.Sentence) is var p && (p?.Request != c.Request || p?.Text != c.Text)).Select(c => c.Sentence).ToList();
            var language = WorkNow.AskedInChinese("翻译成英文：see you") && !WorkNow.AskedInChinese("into Chinese please: 明天见，同学们");
            var shown = WorkNow.Finished("\"Today's class was interesting.\"") == "Today's class was interesting." && WorkNow.Finished("“甲”和“乙”") == "“甲”和“乙”"
                        && WorkNow.Finished("结果：See you.") == "See you." && WorkNow.Finished("Sure, here they are:\n\n要求：译成英文\n文字：我们明天见") == "";
            Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}; language {language}; marks {shown}");
            return Task.FromResult(wrong.Count == 0 && language && shown);
        });

        await Check("work now (design 57, R3, R4): a text to translate or polish is done at once by one plain call; the day in it is not read as the student's", async () =>
        {
            var folder = Own("work-text");
            try
            {
                async Task<(ChatReply Reply, GuideModel Model, CogniCustosRuntime Runtime)> Turn(string sentence, string? where, string job, string says, string frame, string id = "ollama:pick-test:7b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, id, where: where, job: job) { Says = says };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model, runtime);
                }

                const string leave = "翻译成英文：老师，我明天要去医院，能不能请假一天";
                var add = Frame("add", "去医院", "明天");
                var (done, one, rt) = await Turn(leave, "reply", "rewrite", "\"Teacher, may I take a day off tomorrow to go to the hospital?\"", add);
                var atOnce = done.Answer == "Teacher, may I take a day off tomorrow to go to the hospital?" && done.Route is { Kind: "chat", Basis: "text-back" }
                             && one.FramesAsked == 0 && one.Users.Count == 1 && one.Users[0].Contains("文字：老师，我明天要去医院") && rt.Gate.Pending().Count == 0 && done.ServedBy is not null;
                // "has been moved" in the text is not a claim of the assistant's: no line about the calendar under it (12-17, 3B)
                var (moved, _, _) = await Turn("把「期中考试推迟到下周五」翻成英文", "reply", "rewrite", "The midterm exam has been postponed to next Friday.", Frame("ask"));
                atOnce &= moved.Answer == "The midterm exam has been postponed to next Friday." && moved.Notes.Count == 0;
                // a weekday that is not the text's gets a line under the answer ("Khamis" is Thursday)
                var (khamis, _, _) = await Turn("转成马来文：请在星期五之前回复", "reply", "rewrite", "Silakan balas sebelum Khamis.", Frame("ask"));
                var (jumaat, _, _) = await Turn("转成马来文：请在星期五之前回复", "reply", "rewrite", "Silakan balas sebelum Jumaat.", Frame("ask"));
                var days = new (string Text, string Result, bool Agree)[]
                {
                    ("周六日图书馆不开", "The library is closed on Saturday and Sunday.", true), ("周二、四有课", "Classes are on Tuesday and Thursday.", true),
                    ("每周一次，周五交", "Hand it in once a week, on Friday.", true), ("明天见", "See you on Friday.", true), ("I sat in the sun on Monday", "我周一晒了太阳", true),
                    ("the quiz is on Wednesday", "测验在周三", true), ("the quiz is on Wednesday", "测验在周四", false), ("周五三点交", "Hand it in on Thursday at three.", false),
                }.Where(d => WorkNow.OtherWeekday(d.Text, d.Result) is null != d.Agree).Select(d => d.Text).ToList();
                atOnce &= khamis.Notes.Count == 1 && khamis.Notes[0].StartsWith("原文里是周五，这里写成了周四") && jumaat.Notes.Count == 0 && days.Count == 0;
                // the same words as something to put down, and the smallest model, which is not asked: on they go as before
                var (plan, _, _) = await Turn("提醒我：明天交作业", "plan", "rewrite", "好的。", Frame("add", "交作业", "明天"));
                var (small, tiny, _) = await Turn(leave, "reply", "rewrite", "好的。", add, "ollama:pick-test:1.5b");
                var goesOn = plan.Route?.Kind == "planner" && small.Route?.Kind == "planner" && tiny.WhereAsked == 0;
                // text to explain: an ordinary question, with the materials looked up
                var (explain, _, _) = await Turn("解释一下：死锁的四个条件", "reply", "answer", "互斥、占有并等待……", Frame("ask"));
                var question = explain.Route?.Basis != "text-back";
                Console.WriteLine($"      at once {atOnce} [{done.Route?.Basis}] '{done.Answer}'; goes on {goesOn} [{plan.Route?.Basis}, {small.Route?.Basis}]; question [{explain.Route?.Basis}]; weekday line '{string.Join("|", khamis.Notes)}' {string.Join("|", days)}");
                return atOnce && goesOn && question;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R6, R7, R8): a model that only asks for tools gets one more turn without them; no note about proposals under work done in the answer; sentences of the prompt are left out", async () =>
        {
            var folder = Own("work-last");
            try
            {
                const string call = """{"action":"tool","tool":"task.list","args":{}}""", add = """{"action":"tool","tool":"schedule.add","args":{"date":"2027-03-02","start":"15:00","end":"16:00","title":"请假条"}}""";
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string sentence, string frame, string says, string last, string? where = null, string? after = null)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, where: where) { Says = says, SaysWithoutTools = last, SaysAfterTools = after };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                var (joke, asked) = await Turn("讲个笑话听听", Frame("chat"), call, "有只猫去面试，说自己擅长抓鼠标。");
                // the label of the script in front of a call that cannot be read (3B, 12-17: the student saw "工具：" and nothing else)
                var (broken, twice) = await Turn("我有点紧张，说点什么", Frame("chat"), "工具：\n{\"action\":\"tool\",\"tool\":\"task.list\",\"args\":{", "深呼吸，慢慢来。");
                var label = ToolSyntax.Remove("工具：\n大家好，欢迎。\n工具：\n" + call + "\n结果：") is ("工具：\n大家好，欢迎。" or "大家好，欢迎。", true)
                            && PromptEcho.Strip("工具：\n大家好，欢迎来到今天的小组会。", "# 语言") == "大家好，欢迎来到今天的小组会。" && PromptEcho.Strip("工具：剪刀、胶水和一张卡纸，别的都不用。", "# 语言") == "工具：剪刀、胶水和一张卡纸，别的都不用。";
                var (still, _) = await Turn("讲个笑话听听", Frame("chat"), call, call);
                // the 7B put the sentence into its notes under a section that is not there, then read the tool's complaint out (12-17)
                const string complaint = "The section parameter must be one of: brief, notes, proposals, output. Please choose an appropriate section.";
                var (english, thrice) = await Turn("帮我用英文写一句话跟老师请假", Frame("ask"), """{"action":"tool","tool":"sandbox.write","args":{"section":"letter","content":"May I take tomorrow off?"}}""", "May I take tomorrow off?", after: complaint);
                var (stuck, _) = await Turn("帮我用英文写一句话跟老师请假", Frame("ask"), """{"action":"tool","tool":"sandbox.write","args":{"section":"letter","content":"May I take tomorrow off?"}}""", complaint, after: complaint);
                const string threw = "sandbox.write threw: section must be one of: brief, notes, proposals, output";
                var readsOut = PromptEcho.ReadsOut(complaint, threw) && PromptEcho.ReadsOut("section 必须是 brief、notes、proposals、output 之一，请选一个。", threw)
                               && PromptEcho.ReadsOut("The sandbox.write section must be one of: brief, notes, proposals, output. Please provide the content for one of these sections.", threw)
                               && PromptEcho.IsComplaint(threw, ["section", "content"]) && !PromptEcho.IsComplaint("no task #5", ["id", "due"]) && !PromptEcho.IsComplaint("the class did not match", ["id"])
                               && !PromptEcho.ReadsOut("Which section of the report is it for, the brief or the notes?", threw) && !PromptEcho.ReadsOut("要加到哪一部分？", threw) && !PromptEcho.ReadsOut(null, threw);
                var (leave, _) = await Turn("帮我写个请假条", Frame("add", "写个请假条"), add, "老师：我明天请假一天。", "reply");
                var (question, _) = await Turn("几点？", Frame("ask"), add, "现在是下午。");
                static bool Note(ChatReply reply) => reply.Notes.Any(n => n.StartsWith("这次只当作提问"));
                const string prompt = "# 语言\n但用户自己的语言优先：如果他这一轮的提问用的是别的语言，就整段改用那种语言回答。\n直接回答问题。\nWrite in plain words and keep it short.";
                var echoes = new (string Answer, string Want)[]
                {
                    ("但用户自己的语言优先：如果他这一轮的提问用的是别的语言，就整段改用那种语言回答。", ""), ("Sorting Algorithms Compared", "Sorting Algorithms Compared"),
                    ("可以叫「排序算法比较」。\nWrite in plain words and keep it short.", "可以叫「排序算法比较」。"), ("直接回答问题。", "直接回答问题。"), ("", ""),
                    ("要翻译哪一段？\n• 学生问过「讲个笑话」，你答过「好的。有只猫去面试。」\n• 学生问过「谢谢」，你答过「不客气。」", "要翻译哪一段？"),
                    ("你问过两件事：\n• 讲个笑话\n• 道谢", "你问过两件事：\n• 讲个笑话\n• 道谢"),
                };
                // the line for a second try in the right language, said again in nearly the same words (3B, 12-17), and answers that are not that
                var line = AnswerLanguage.StrongLine("en", "make this sentence sound more formal");
                var restates = PromptEcho.Restates("The last response was in Chinese. This time, please respond in English. Course names, terms, and file names can remain as they are.", line)
                               && !PromptEcho.Restates("A queue is served in the order the items arrive; a stack gives back the last one first.", line)
                               && !PromptEcho.Restates("Which sentence do you mean?", line) && !PromptEcho.Restates(null, line)
                               && PromptEcho.Restates("上次回答的语言不对。这一次请整段用简体中文回答，课程名、术语和文件名可以保留原文。", AnswerLanguage.StrongLine("zh"))
                               && !PromptEcho.Restates("队列先进先出，栈后进先出；两者都能用数组或者链表来实现。", AnswerLanguage.StrongLine("zh"));
                // the frame called it a question, so the model is asked only when the line would be written
                var (names, _) = await Turn("给我们小组想个名字", Frame("ask"), add, "「晚风组」怎么样？", "reply");
                var (plan, _) = await Turn("给我们小组想个名字", Frame("ask"), add, "「晚风组」怎么样？", "plan");
                var wrong = echoes.Where(e => PromptEcho.Strip(e.Answer, prompt) != e.Want).Select(e => $"'{e.Answer}' -> '{PromptEcho.Strip(e.Answer, prompt)}'").ToList();
                Console.WriteLine($"      after {asked.Systems.Count} calls: '{joke.Answer}'; tools to the end: '{still.Answer}'; a complaint read out '{english.Answer}' after {thrice.Systems.Count}, again '{stuck.Answer}', {readsOut}; leave note '{leave.Answer}' {Note(leave)}; a question {Note(question)}; a call that cannot be read '{broken.Answer}' after {twice.Systems.Count}, labels {label}; a name for the group {Note(names)}, {Note(plan)}; restates {restates}; echoes wrong: {string.Join(" | ", wrong)}");
                return broken.Answer == "深呼吸，慢慢来。" && broken.Notes.Count == 0 && twice.Systems.Count == 2 && label && joke.Answer == "有只猫去面试，说自己擅长抓鼠标。" && asked.Systems.Count == CogniCustosRuntime.MaxToolSteps + 1 && asked.Users[^1].Contains("--- 已经查到的 ---")
                       && english.Answer == "May I take tomorrow off?" && thrice.Systems.Count == 3 && stuck.Answer.StartsWith("试了几步还没有得出回答") && readsOut
                       && still.Answer.StartsWith("试了几步还没有得出回答") && leave.Answer.StartsWith("老师：我明天请假一天。") && !Note(leave) && Note(question) && !Note(names) && Note(plan) && restates && wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("work now (design 57, R1): what the frame read as an entry is done in the answer when the model says so; a plan is never dropped when it cannot be asked", async () =>
        {
            var folder = Own("work-where");
            try
            {
                var cases = new (string Sentence, string Frame, string? Where, bool Planner, int Asked)[]
                {
                    ("帮我写个请假条", Frame("add", "写个请假条"), "reply", false, 1), ("帮我写个请假条", Frame("add", "写个请假条"), "plan", true, 1),
                    ("split thirty people into four groups", Frame("change"), "reply", false, 1), ("write a slogan for my poster", Frame("change", "slogan"), "reply", false, 1),
                    ("把「期中考试推迟到下周五」翻成英文", Frame("ask"), "reply", false, 1),   // not "日历里没有找到「期中考试」"
                    ("晚上七点和阿明吃饭", Frame("add", "和阿明吃饭", time: "晚上七点"), "reply", true, 0),   // an hour or a day to come: not asked
                    ("讲座不去了", Frame("cancel"), "reply", true, 0), ("帮我加个组会", Frame("add", "组会"), null, true, 1),
                    ("复习一下昨天讲的内容", Frame("supply", "复习", "昨天"), "reply", false, 1),   // the only day in it has passed
                    ("can it nudge me before class starts", Frame("supply"), "plan", false, 0),   // a question by its form
                    ("牛顿第二定律怎么推", Frame("ask"), "plan", false, 0),   // a question to the frame: nothing to ask about
                };
                var wrong = new List<string>();
                foreach (var (sentence, frame, where, planner, asked) in cases)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, where: where);
                    runtime.AddModel(model);
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if ((reply.Route?.Kind == "planner") != planner || model.WhereAsked != asked)
                        wrong.Add($"{sentence} ({where ?? "no answer"}) -> {reply.Route?.Kind}/{reply.Route?.Basis}, asked {model.WhereAsked}: {reply.Answer.Split('\n')[0]}");
                }

                // an answer to the program's own question is never asked about ("是哪一天？" - "明天")
                var open = CogniCustosRuntime.Create(Path.Combine(folder, "open"));
                var first = new GuideModel("""{"about_app": false}""", Frame("add", "组会"), where: "plan");
                open.AddModel(first);
                await open.ChatReplyAsync("帮我加个组会");
                await open.ChatReplyAsync("明天");
                Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}; asked {first.WhereAsked} time(s) over a question and its answer");
                return wrong.Count == 0 && first.WhereAsked == 1;
            }
            finally { Drop(folder); }
        });
    }
}
