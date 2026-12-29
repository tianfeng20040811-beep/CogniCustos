using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>What the walk through the course version's window found on 12-24 (278fde5, built-in 1.5B): W1, W2, W10 and W11, each with other ways to say it.</summary>
internal static partial class Program
{
    private static async Task WalkChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        await Check("walk (12-24) W1: beside the name a clause that only says where, or only asks for the entry, is left out; two things stay two", () =>
        {
            (string Said, string Name)[] cases =
            [
                ("周五下午四点半要跟组员碰个头，在三楼休息区，帮我记一下", "跟组员碰个头"), ("每周四晚上七点上瑜伽课，帮我排上", "上瑜伽课"), ("明天下午三点小组讨论，在图书馆二楼，帮我加一下", "小组讨论"),
                ("帮我记一下，周六上午十点看牙医，在校医院", "看牙医"), ("下周一早上九点面试，地点是行政楼三楼", "面试"), ("周日下午两点打羽毛球，在体育馆，别让我忘了", "打羽毛球"),
                ("Badminton every Tuesday at 8 pm, at the sports hall, put it in", "Badminton"), ("每天早上七点跑步，在操场，帮我记着", "跑步"), ("周三晚上八点社团例会，老地方，到时候提醒我", "社团例会"), ("28号上午十点跟导师见面，在他办公室，记上", "跟导师见面"), ("周二下午五点练舞，在活动中心见，麻烦排一下", "练舞"), ("后天中午十二点和室友吃饭，学校门口集合，帮我写上", "和室友吃饭"),
                ("football practice on Saturday at 9 am, at the sports centre, put it in for me", "football practice"), ("Group meeting on Friday at 3 pm, in the library, please add it", "Group meeting"),
                ("dentist on Monday at 10 am, at the clinic, don't let me forget", "dentist"), ("Yoga class at 7 pm on Thursday, note it down", "Yoga class"), ("Remind me, project demo on Tuesday at 2 pm, in Room 301", "project demo"),
                ("coffee with Ali on Sunday at 11 am, at the usual place, add that please", "coffee with Ali"), ("job interview on 28 December at 9 am, it's at the main office", "job interview"), ("lab session on Wednesday at 4 pm, venue: DK1", "lab session"),
                ("piano lesson on Friday at 6 pm, at home, jot it down for me", "piano lesson"), ("study group on Saturday at 2 pm, we're meeting in the cafeteria, set a reminder", "study group"),
                // two things, or a clause that is something to do, are not one name
                ("周五开组会，还要交报告", ""), ("周五下午三点小组讨论，在家写报告", "小组讨论"), ("明天下午三点在家复习，帮我记一下", "在家复习"), ("周六去三楼打印，买本子", ""), ("quiz on Monday, essay on Tuesday", ""),
            ];
            var wrong = cases.Select(c => (c, Got: CogniCustosRuntime.NameFromSentenceForTests(c.Said))).Where(x => x.Got != x.c.Name).Select(x => $"{x.c.Said} -> '{x.Got}'").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("walk (12-24) W2: what is asked of the assistant outside the program is read as that; the student's own plans, questions and entries are not", () =>
        {
            var today = new DateTime(2026, 12, 24);
            (string Said, string Want)[] cases =
            [
                ("帮我把报告发给老师", "Send"), ("把这个发到群里吧", "Send"), ("那你帮我发出去", "Send"), ("麻烦你转发给组员", "Send"), ("帮我发个邮件给导师", "Send"), ("能不能帮我把文件传给小李", "Send"), ("帮我告诉老师我明天请假", "Send"),
                ("你能帮我把作业交了吗", "HandIn"), ("帮我提交一下实验报告", "HandIn"), ("帮我把论文上传到学校网站", "HandIn"), ("帮我打印一下讲义", "Print"), ("把这份笔记打印出来", "Print"), ("帮我复印两份", "Print"),
                ("帮我打个电话给宿舍管理处", "Phone"), ("替我打电话请个假", "Phone"), ("帮我订一间讨论室", "Book"), ("帮我订周五晚上的餐厅", "Book"), ("帮我买张去吉隆坡的车票", "Book"), ("帮我点个外卖", "Book"), ("帮我预约牙医", "Book"),
                ("Send my report to my lecturer", "Send"), ("把座位表发给小明", "Send"), ("把复习计划发给小明", "Send"), ("帮我把任务清单发到群里", "Send"), ("把小组的日程表转发给组员", "Send"), ("send the seating plan to Ming", "Send"),
                ("Can you share my study plan with my group?", "Send"), ("forward the to-do list to Ming", "Send"), ("提醒我把复习计划发给小明", ""), ("明天把复习计划发给小明", ""), ("把复习计划改到周五", ""), ("把复习计划加到日历", ""), ("把发计划给小明加到任务", ""),
                ("add a task to send the study plan to Ming", ""), ("send the study plan to Ming on Friday", ""), ("I have to send the seating plan to Ming", ""), ("plan my week", ""), ("remind me to send the checklist to Ming", ""), ("Can you forward this to my group?", "Send"), ("please email him the notes", "Send"), ("can you text my roommate that I'm late", "Send"), ("Submit my assignment for me", "HandIn"),
                ("Could you hand in my essay?", "HandIn"), ("Print the slides for me", "Print"), ("can you print this", "Print"), ("Call the clinic for me", "Phone"), ("could you make a phone call to my landlord", "Phone"),
                ("Book a room in the library for us", "Book"), ("can you order a pizza", "Book"), ("Can you book a table for Friday night?", "Book"),
                // with a day, or beside something a model can do: the turn goes on, with the note
                ("帮我明天下午三点把报告发给老师", "Send+"), ("帮我总结一下报告，再发给老师", "Send+"), ("Can you call the dentist on Monday at 9 am", "Phone+"), ("can you shorten this and send it to my lecturer", "Send+"),
                // not asked of the assistant, or not outside the program
                ("明天把报告发给老师", ""), ("周五订餐厅", ""), ("我要把报告发给老师", ""), ("我把报告发给老师了", ""), ("老师让我把报告发给他", ""), ("怎么把报告发给老师", ""), ("要不要把报告发给老师", ""), ("提醒我把报告发给老师", ""),
                ("帮我记一下打电话给导师", ""), ("帮我加一个交作业的任务", ""), ("把周五的讨论改到周六", ""), ("帮我订一个周五下午三点的会议", ""), ("你会把我的文件发给别人吗", ""), ("把答案发给我看看", ""), ("给我讲讲交流电", ""), ("帮我解释一下交通信号灯", ""),
                ("帮我写一个打印乘法表的函数", ""), ("把报告翻译成英文", ""), ("帮我出五道题", ""), ("打印机坏了", ""), ("老师发给我的邮件写了什么", ""), ("帮我找一下老师发给我的通知", ""), ("请假条怎么写", ""), ("帮我看一下报告交了没", ""), ("帮我讲讲交作业的流程", ""), ("打电话给妈妈", ""), ("打印讲义", ""), ("帮我查一下老师发给组长的通知", ""), ("帮我算算买三张票的总价", ""), ("帮我把交报告推迟两周", ""), ("帮我把交报告标成完成", ""), ("把打电话给导师挪到下周一", ""), ("can you move the call to the dentist to Friday", ""), ("mark submit the report as done", ""), ("那就打印一下", "Print"), ("帮我把这句话发给老师：我明天要交作业", "Send"), ("帮我检查一下这句话，再发给老师：我明天要交了作业", "Send+"), ("帮我看看这段话，再发给导师", "Send+"),
                ("Book a room on Friday", ""), ("I need to send the report to my lecturer", ""), ("How do I send an email?", ""), ("Remind me to call my mum", ""), ("add a task to submit my report", ""), ("send me the summary", ""), ("print the numbers from 1 to 10 in python", ""),
                ("Can you explain how to call a function?", ""), ("tell me about the exam", ""), ("I sent my report to my lecturer", ""), ("Move the meeting on Friday to Saturday", ""),
            ];
            var wrong = cases.Select(c => (c, Got: OutsideAsk.Read(c.Said, today) is { } a ? a.Deed + (a.Alone ? "" : "+") : "")).Where(x => x.Got != x.c.Want).Select(x => $"{x.c.Said} -> '{x.Got}', not '{x.c.Want}'").ToList();
            string[] promises = ["I have prepared the seating plan and am ready to send it to Ming.", "好的，我将把你的线性代数复习报告发给老师。", "我会帮你打印讲义。", "好的，马上帮你订好房间。", "I'll send it to your lecturer.", "Sure, let me book a table for you.", "我这就替你提交作业。"];
            string[] honest = ["我不能替你发送。", "我会帮你写好邮件。", "我建议你把报告发给老师。", "你可以把报告发给老师。", "I can't send it for you.", "I can draft the email for you to send.", "The letter is ready to send.", "老师会把成绩发给你。"];
            wrong.AddRange(promises.Where(p => !OutsideAsk.Promises(p)).Select(p => "no promise seen: " + p));
            wrong.AddRange(honest.Where(OutsideAsk.Promises).Select(p => "taken for a promise: " + p));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("walk (12-24) W2: the assistant never agrees to send, print or book, on the built-in model and a bigger one, after other talk too; an entry for it still goes under To confirm, with the note", async () =>
        {
            var folder = Own("outside");
            try
            {
                var wrong = new List<string>();
                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:7b" })
                {
                    async Task<(CogniCustosRuntime Rt, GuideModel Model)> New(string frame, bool talk = true)
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                        var model = new GuideModel("""{"about_app": false}""", frame, id: id) { Says = "行列式可以按行展开。" };
                        rt.AddModel(model);
                        if (talk) await rt.ChatReplyAsync("行列式怎么算");
                        model.Says = "好的，我将把你的线性代数复习报告发给老师。";
                        return (rt, model);
                    }

                    var (rt, _) = await New(J("chat"));
                    foreach (var (said, part) in new[] { ("帮我把报告发给老师", "我不能替你发"), ("帮我打印一下", "我不能替你打印"), ("帮我订一间讨论室", "我不能替你预订"), ("Can you send my report to my lecturer?", "I can't send anything"), ("Print the slides for me", "I can't print") })
                    {
                        var reply = await rt.ChatReplyAsync(said);
                        if (!reply.Answer.Contains(part) || reply.Answer.Contains("好的") || !reply.ByProgram || rt.Gate.Pending().Count > 0) wrong.Add($"{id} {said}: '{reply.Answer}'");
                    }

                    // beside work for the model: its promise goes, the truth stands
                    var both = await rt.ChatReplyAsync("帮我检查一下报告，再发给老师");
                    if (both.Combined.Contains("我将把") || !both.Combined.Contains("我不能替你发")) wrong.Add($"{id} both: '{both.Combined}'");
                    var (plans, _) = await New(J("add", date: "明天", time: "下午三点", title: "把报告发给老师"), talk: false);
                    var card = await plans.ChatReplyAsync("帮我明天下午三点把报告发给老师");
                    if (plans.Gate.Pending().Count != (id.EndsWith("1.5b", StringComparison.Ordinal) ? 0 : 1) || !card.Combined.Contains("我不能替你发")) wrong.Add($"{id} card: {plans.Gate.Pending().Count} '{card.Combined}'");
                    var (own, _) = await New(J("add", date: "明天", time: "下午三点", title: "把报告发给老师"), talk: false);
                    var mine = await own.ChatReplyAsync("明天下午三点把报告发给老师");
                    if (own.Gate.Pending().Count != 1 || mine.Combined.Contains("我不能替你发")) wrong.Add($"{id} own plan: {own.Gate.Pending().Count} '{mine.Combined}'");
                }

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("walk (12-24): what a model says to itself about the student is not shown; the rest of the answer is, and an answer with nothing else is asked for again", async () =>
        {
            (string Said, string Shown)[] cases =
            [
                ("The student wants to send their report to the lecturer. I need to ask which day it is for.", ""), ("The student wants to know the date. The exam is on 28 December.", "The exam is on 28 December."),
                ("Okay, the user is asking about recursion. Recursion is a function that calls itself.", "Recursion is a function that calls itself."), ("The student's request is unclear. I should ask for the time. What time does it start?", "What time does it start?"),
                ("学生想把报告发给老师。我需要问是哪一天。", ""), ("学生想知道行列式怎么算。行列式可以按行展开。", "行列式可以按行展开。"), ("用户没有说几点。请问是几点？", "请问是几点？"), ("好的，用户想要一份总结。\n\n1. 栈是后进先出。\n2. 队列是先进先出。", "1. 栈是后进先出。\n2. 队列是先进先出。"),
                ("I need to ask which day it is for.", "I need to ask which day it is for."), ("我需要确认一下是哪一天。", "我需要确认一下是哪一天。"), ("学生证要带上。", "学生证要带上。"), ("Version 2.5 is out. See abc-uni.example/a.html.", "Version 2.5 is out. See abc-uni.example/a.html."),
                ("The student wants version 2.5. Version 2.5 is at abc-uni.example/a.html now.", "Version 2.5 is at abc-uni.example/a.html now."),
            ];
            var wrong = cases.Where(c => ThinkingAloud.Strip(c.Said, "怎么算") != c.Shown).Select(c => $"{c.Said} -> '{ThinkingAloud.Strip(c.Said, "怎么算")}'").ToList();
            const string useCase = "The student wants to register a course. The system checks the seats.";
            if (ThinkingAloud.Strip(useCase, "Explain the use case where a student registers") != useCase) wrong.Add("an answer about a student in the question was cut");
            var folder = Own("aloud");
            try
            {
                foreach (var (says, then, want) in new[] { ("The student wants to know what a stack is. A stack is last in, first out.", "", "A stack is last in, first out."), ("The student wants to know what a stack is. I need to explain it.", "A stack is last in, first out.", "A stack is last in, first out."),
                             ("The student wants to know what a stack is.", "The user asked what a stack is.", "") })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", J("chat"), id: "ollama:pick-test:1.5b") { SaysFirst = new([says]), Says = then.Length > 0 ? then : says };
                    rt.AddModel(model);
                    var reply = await rt.ChatReplyAsync("What is a stack?");
                    if (!reply.Answer.Contains(want) || reply.Answer.Trim().Length == 0 || reply.Combined.Contains("The student") || reply.Combined.Contains("The user")) wrong.Add($"'{says}' then '{then}': '{reply.Combined}'");
                }
            }
            finally { Drop(folder); }

            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });

        await Check("walk (12-24) W3: the commands of a formula in a model's JSON answer come out as written, and a line break stays one", () =>
        {
            (string Raw, string Text)[] cases =
            [
                (@"{""action"":""answer"",""text"":""\[ 1 \times 4 - 2 \times 3 \]""}", @"\[ 1 \times 4 - 2 \times 3 \]".Replace(@"\\", @"\")),
                ("{\"action\":\"answer\",\"text\":\"1 \\times 4\\nso \\frac{1}{2} \\neq \\theta, \\right) \\beta\"}", "1 \\times 4\nso \\frac{1}{2} \\neq \\theta, \\right) \\beta"),
                ("{\"action\":\"answer\",\"text\":\"1 \\\\times 4 \\(a \\text{ or } b\\)\"}", "1 \\times 4 \\(a \\text{ or } b\\)"),
                ("{\"action\":\"answer\",\"text\":\"first\\nnext\\n\\tthen\\n- to do\\neg. a list\"}", "first\nnext\n\tthen\n- to do\neg. a list"),
            ];
            var wrong = cases.Select(c => (c, Got: AgentProtocol.Parse(c.Raw, _ => false, _ => null)?.Text)).Where(x => x.Got != x.c.Text).Select(x => $"{x.c.Raw} -> '{x.Got}'").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("walk (12-24) a sentence brought along to be checked is checked, it is no question about the program", () =>
        {
            (string Said, string? Text)[] cases =
            [
                ("帮我检查一下这句话，再发给老师：我明天要交了作业", "我明天要交了作业"), ("改一下这段：我们昨天讨论了，然后结果是没有。", "我们昨天讨论了，然后结果是没有。"),
                ("Check this sentence and send it to my lecturer: I have submit my report yesterday", "I have submit my report yesterday"),
                ("检查这台电脑", null), ("怎么检查这台电脑：装模型以前要看什么", null), ("Check this computer: does it have enough memory", null),
            ];
            var wrong = cases.Select(c => (c, Got: WorkNow.PartsByWords(c.Said)?.Text)).Where(x => x.Got != x.c.Text).Select(x => $"{x.c.Said} -> '{x.Got}'").ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("walk (12-24) W24: a text for somebody else is written at once on every model, no entry is tried first, and its days are written the way people write them", async () =>
        {
            var folder = Own("letter");
            try
            {
                var wrong = new List<string>();
                var today = new DateTime(2026, 12, 24);
                foreach (var (text, source, want) in new[]
                {
                    ("具体时间是2026-12-26 15:00。", "", "具体时间是12月26日（周六）下午3点。"), ("讨论改到周六（2026-12-26 15:30），地点不变", "", "讨论改到周六（12月26日下午3点半），地点不变"),
                    ("时间：2026-12-28 09:05-10:00", "", "时间：12月28日（周一）上午9点05分到10点".Replace("到10点", "到上午10点")), ("请在2026/12/31前交", "", "请在12月31日（周四）前交"), ("2027-08-02 19:00 开始上课", "", "2027年8月2日（周一）晚上7点 开始上课"),
                    ("The discussion is on 2026-12-26 at 15:00, same place.", "", "The discussion is on Saturday 26 December at 3 pm, same place."), ("moved to Saturday, 2026-12-26 15:30", "", "moved to Saturday, 26 December at 3:30 pm"),
                    ("Lab: 2026-12-28T09:00-11:00", "", "Lab: Monday 28 December, 9 am to 11 am"), ("编号 2026-12-26 的那份", "把编号 2026-12-26 的那份给我", "编号 2026-12-26 的那份"), ("see 2026-12-26-notes and 192.168.2026-1", "", "see 2026-12-26-notes and 192.168.2026-1"),
                    ("周六下午三点，地点不变。", "", "周六下午三点，地点不变。"),
                })
                    if (WorkNow.SaidDates(text, source, today) is var got && got != want) wrong.Add($"'{text}' -> '{got}'");

                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:3b", "ollama:pick-test:7b" })
                    foreach (var (said, says, want) in new[]
                    {
                        ("帮我给组里写条通知，就说周五的讨论改到周六下午三点，地点不变", "各位：周五的讨论改到2026-12-26 15:00，地点不变。", "各位：周五的讨论改到12月26日（周六）下午3点，地点不变。"),
                        ("Write a short notice for my group saying the discussion on Friday is moved to Saturday at 3 pm", "Hi all, Friday's discussion is moved to 2026-12-26 15:00.", "Hi all, Friday's discussion is moved to Saturday 26 December at 3 pm."),
                    })
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                        var log = new List<string>();
                        rt.Log += log.Add;
                        // what the 7B said in the real run: an entry for the calendar
                        rt.AddModel(new GuideModel("""{"about_app": false}""", J("add", date: "周六", time: "下午三点", title: "讨论"), id: id, where: "calendar") { Says = says });
                        var reply = await rt.ChatReplyAsync(said);
                        if (reply.Answer != want || reply.Route?.Basis != "text-back" || rt.Gate.Pending().Count > 0 || log.Any(l => l.Contains("tool "))) wrong.Add($"{id}: '{reply.Answer}' {reply.Route?.Basis}, {rt.Gate.Pending().Count} waiting; {string.Join(" / ", log.Where(l => l.Contains("tool ")))}");
                        if (!said.StartsWith("帮", StringComparison.Ordinal)) continue;
                        var next = await rt.ChatReplyAsync("把周六改成周日");
                        if (next.Answer != "各位：周五的讨论改到12月27日（周日）下午3点，地点不变。") wrong.Add($"{id}: then '{next.Answer}'");
                    }

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("walk (12-24) W24, real 1.5B: a text the model declines or gives back as the bare sentence is asked for again in the student's words, and a longer English change is still about that text", async () =>
        {
            var folder = Own("letter2");
            try
            {
                var wrong = new List<string>();
                const string refused = "I'm sorry, but I cannot complete this request as it is incomplete. Please provide the full text for me to complete.";
                foreach (var (said, declines) in new[]
                {
                    (refused, true), ("抱歉，我无法完成这个请求。", true), ("请提供更多信息，以便我帮你写。", true), ("Please share the details so I can write it.", true),
                    ("I'm sorry, but I can't come to class on Friday because I have a fever.", false), ("老师您好，我周五不能来上课，请您提供更多资料，谢谢。", false), ("Could you please provide the slides before Friday?", false), ("各位：周五不能完成的，周日补上。", false),
                })
                    if (WorkNow.Declines(said) != declines) wrong.Add($"declines: '{said}'");

                CogniCustosRuntime Asked(string says, params string[] first)
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    rt.AddModel(new GuideModel("""{"about_app": false}""", J("change", date: "Sunday", title: "to and make more formal"), id: "ollama:pick-test:1.5b", where: "calendar") { Says = says, SaysFirst = new Queue<string>(first) });
                    return rt;
                }

                const string letter = "Dear Dr Tan,\nI left my calculator in the lab on Friday.\nThank you.", ask = "Write a message to my lecturer saying I left my calculator in the lab on Friday";   // F9: leave is written by the program
                if (await Asked(letter, refused).ChatReplyAsync(ask) is var once && once.Answer != letter) wrong.Add($"declined once: '{once.Answer}'");
                if (await Asked(refused).ChatReplyAsync(ask) is var twice && twice.Answer.Contains("cannot complete")) wrong.Add($"declined twice: '{twice.Answer}'");

                const string bare = "周五下午三点的见面改到下周一上午十点。", mail = "老师您好：\n周五下午三点的见面，想改到下周一上午十点，不知道您方便吗？\n谢谢老师。\n（姓名）", write = "帮我写封邮件给老师，说周五下午三点的见面改到下周一上午十点";
                if (await Asked(mail, bare).ChatReplyAsync(write) is var full && full.Answer != mail) wrong.Add($"a bare e-mail: '{full.Answer}'");
                if (await Asked(bare).ChatReplyAsync(write) is var still && !(still.Answer.StartsWith("老师您好：", StringComparison.Ordinal) && still.Answer.Contains(bare))) wrong.Add($"bare twice: '{still.Answer}'");
                if (await Asked(mail, bare).ChatReplyAsync("帮我给组里发条短信，说周五下午三点的见面改到下周一上午十点") is var sms && sms.Answer != "大家好，" + bare) wrong.Add($"a text message is one line to those who read it: '{sms.Answer}'");

                // the days the wrong way round, and a sentence to be checked that comes back in English (3B)
                const string turned = "下周一上午10点的见面时间改为周五下午3点，麻烦老师见。";
                foreach (var (source, made, around) in new[]
                {
                    ("周五下午三点的见面改到下周一上午十点", turned, true), ("周五下午三点的见面改到下周一上午十点", mail, false), ("周五下午三点的见面改到下周一上午十点", "原定周五下午三点的见面，改到下周一上午十点，不再是周五。", false),
                    ("周五的讨论改到周六下午三点", "各位：讨论改在周六下午三点。", false), ("周五的讨论改到周六下午三点", "讨论从周六改到周五下午三点。", true), ("我周五不能来上课", "周五不能来，改到周一可以吗？", false),
                    ("the discussion on Friday is moved to Saturday at 3 pm", "The discussion has been moved from Friday to Saturday at 3 pm.", false), ("the discussion on Friday is moved to Saturday at 3 pm", "Saturday's discussion is moved to Friday at 3 pm.", true),
                })
                    if (WorkNow.TurnsAround(source, made) != around) wrong.Add($"the wrong way round: '{made}'");
                if (await Asked(mail, turned).ChatReplyAsync(write) is var again && again.Answer != mail) wrong.Add($"turned once: '{again.Answer}'");
                if (await Asked(turned).ChatReplyAsync(write) is var right && !(right.Answer.StartsWith("老师您好：", StringComparison.Ordinal) && right.Answer.Contains("周五下午三点的见面改到下周一上午十点。"))) wrong.Add($"turned twice: '{right.Answer}'");
                const string check = "帮我检查一下这句话，再发给老师：我明天要交了作业";
                if (await Asked("我明天要交作业。", "I need to submit my homework tomorrow.").ChatReplyAsync(check) is var same && same.Answer != "我明天要交作业。") wrong.Add($"another language: '{same.Answer}'");
                if (await Asked("I need to submit my homework tomorrow.").ChatReplyAsync("把这句话翻译成英文：我明天要交作业") is var english && english.Answer != "I need to submit my homework tomorrow.") wrong.Add($"asked for in English: '{english.Answer}'");

                const string notice = "The discussion on Friday is moved to Saturday at 3 PM, same place.", formal = "Dear all, the discussion on Friday has been moved to Sunday at 3 PM, at the same place.";
                var group = Asked(formal, notice);
                await group.ChatReplyAsync("Write a short notice for my group: the discussion on Friday is moved to Saturday at 3 pm, same place");
                if (await group.ChatReplyAsync("Change Saturday to Sunday and make it more formal, I'm posting it in the group") is var next && (next.Answer != formal || next.Route?.Basis != "text-back")) wrong.Add($"a longer change: '{next.Answer}' {next.Route?.Basis}");

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("walk (12-24) W11: the new words end where the next wish begins, so nothing of the request stands in the text; what else is asked for is left over", () =>
        {
            var today = new DateTime(2026, 12, 24);
            const string zh = "各位同学：原定周六下午三点进行的讨论，地点在图书馆。", en = "Hi all, the discussion is on Saturday at 3 pm in the library.";
            (string Request, string Text, string? Made, string? More)[] cases =
            [
                ("把周六改成周日，再短一点，我要发群里", zh, zh.Replace("周六", "周日"), "再短一点"), ("把周六改成周日", zh, zh.Replace("周六", "周日"), null), ("把周六改成周日，我要发群里", zh, zh.Replace("周六", "周日"), null),
                ("把周六改成周日，其他不变，谢谢", zh, zh.Replace("周六", "周日"), null), ("把周六改成周日，把三点改成四点", zh, zh.Replace("周六", "周日").Replace("三点", "四点"), null), ("把周六改成周日，三点改成四点，语气客气一点", zh, zh.Replace("周六", "周日").Replace("三点", "四点"), "语气客气一点"),
                ("把图书馆改成食堂；短一点", zh, zh.Replace("图书馆", "食堂"), "短一点"), ("周六改成周日，再短一点", zh, zh.Replace("周六", "周日"), "再短一点"), ("把周六换成周日然后再正式一点", zh, zh.Replace("周六", "周日"), "再正式一点"),
                ("把周六改成周日。再加一句请大家准时", zh, zh.Replace("周六", "周日"), "再加一句请大家准时"), ("把「周六」改成「周日，不见不散」", zh, zh.Replace("周六", "周日，不见不散"), null),
                ("change Saturday to Sunday and make it shorter, I'm posting it in the group", en, en.Replace("Saturday", "Sunday"), "make it shorter"), ("Change Saturday to Sunday, please", en, en.Replace("Saturday", "Sunday"), null),
                ("replace the library with the cafeteria, keep the rest", en, en.Replace("the library", "the cafeteria"), null), ("change Saturday to Sunday, 3 pm to 4 pm", en, null, null), ("change Saturday to Sunday then make it more polite", en, en.Replace("Saturday", "Sunday"), "make it more polite"),
                ("say Sunday instead of Saturday. Make it shorter.", en, en.Replace("Saturday", "Sunday"), "Make it shorter"),
                // the program does not do these alone
                ("再短一点，把周六改成周日", zh, zh.Replace("周六", "周日"), "再短一点"), ("再短一点", zh, null, null), ("帮我订个会议，把周六改成周日", zh, null, null), ("把「下周」换成「周五」", "我下周想请一天假。", "我周五想请一天假。", null), ("把讨论改成周日", zh, null, null), ("把时间改成周日，短一点", zh, null, null), ("把讨论改成周日", zh, null, null), ("周五的会改成周日", zh, null, null),
            ];
            var wrong = new List<string>();
            foreach (var (request, text, made, more) in cases)
                if (TextWork.Changed(request, text, today) is var got && (got?.Text != made || got?.More != more) && !(request.Contains("3 pm to 4 pm") && got is { Text: var t } && !t.Contains("to 4 pm") && t.Contains("Sunday")))
                    wrong.Add($"{request} -> '{got?.Text}' more '{got?.More}'");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("walk (12-24) W11, W10: the notice comes back with the day changed and shorter; when the model spoils it, the student gets the changed text and is told; no line about the user guide stands over a text", async () =>
        {
            var folder = Own("swap");
            try
            {
                var wrong = new List<string>();
                const string notice = "各位同学：原定周五的讨论改到周六下午三点进行，地点不变，请互相转告。", changed = "各位同学：原定周五的讨论改到周日下午三点进行，地点不变，请互相转告。";
                foreach (var id in new[] { "ollama:pick-test:1.5b", "ollama:pick-test:7b" })
                    foreach (var (says, want) in new[] { ("周五的讨论改到周日下午三点，地点不变。", "周五的讨论改到周日下午三点，地点不变。"), ("周五的讨论改到周六下午三点。", changed), ("讨论改时间了。", changed), (changed, changed) })
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                        var model = new GuideModel("""{"about_app": false}""", J("chat"), id: id, where: "reply") { Says = notice, Next = "edit" };
                        rt.AddModel(model);
                        var first = await rt.ChatReplyAsync("帮我给组里写条通知，就说周五的讨论改到周六下午三点，地点不变");
                        if (first.Notes.Any(n => n.Contains("使用说明"))) wrong.Add($"{id}: the guide's line over the notice: {string.Join(";", first.Notes)}");
                        model.Says = says;
                        var reply = await rt.ChatReplyAsync("把周六改成周日，再短一点，我要发群里");
                        if (reply.Answer != want || (want == changed) != reply.Notes.Any(n => n.Contains("没有做成")) || reply.Route?.Basis != "text-back") wrong.Add($"{id} model '{says}': '{reply.Answer}' {string.Join(";", reply.Notes)} {reply.Route?.Basis}");
                        var next = await rt.ChatReplyAsync("把三点改成四点");
                        if (next.Answer != want.Replace("三点", "四点")) wrong.Add($"{id}: next '{next.Answer}'");
                    }

                // sentences whose words stand near a topic of the guide: a text asked for carries no line about it, a question about the program keeps its line
                var asks = CogniCustosRuntime.Create(Path.Combine(folder, "asks"));
                asks.AddModel(new GuideModel("""{"about_app": true}""", J("chat"), id: "builtin:pick-test") { Says = "可以在那一页改。" });
                foreach (var (said, line) in new[]
                {
                    ("你把我的专业记错了，在哪纠正", true), ("帮我给组里写条通知，日历和待确认里的提醒都要写上", false), ("写一封邮件给老师，说学校门户登录不了，读不到作业", false), ("把「在设置里添加邮箱，再检查新邮件」翻译成英文", false),
                    ("Write an email to my lecturer: I cannot sign in to the school portal, and the portal reads no assignments", false),
                })
                {
                    if (asks.Manual.NearestTopics(said, 1) is not [{ Score: >= GuidePick.WorthNaming }]) wrong.Add("not near the guide, so it shows nothing: " + said);
                    var reply = await asks.ChatReplyAsync(said);
                    if (reply.Notes.Any(n => n.StartsWith("要是在问这个程序怎么用", StringComparison.Ordinal) || n.StartsWith("If this is about how to use the app", StringComparison.Ordinal)) != line) wrong.Add($"the guide's line {(line ? "is gone" : "stands")}: {said} {string.Join(";", reply.Notes)} {reply.Route?.Basis}");
                }

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });
    }
}
