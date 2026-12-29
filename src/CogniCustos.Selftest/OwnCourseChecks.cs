using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>The same answer to every question, and every sentence is taken for something to be done in the answer itself, after a try to add an entry (the 3B).</summary>
    private sealed class InTheReplyModel(string says) : IConstrainedModelProvider
    {
        public string Id => "ollama:in-the-reply";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(user.Contains("schedule.add", StringComparison.Ordinal) ? says
            : """{"action":"tool","tool":"schedule.add","args":{"date":"2026-12-25","start":"13:00","end":"15:00","title":"羽毛球"}}""");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(output.KeepPrefix ? J("supply") : """{"where": "reply"}""");
    }

    /// <summary>F20, F21 (real window, 12-24): the student's own course matter is never made up, and "what should I do today" is told from the plans.</summary>
    private static async Task OwnCourseChecksAsync()
    {
        await Check("own course (F20): what only their course can know is seen as that; a question about a subject, about how to do something or about the world is not", () =>
        {
            string[] own =
            [
                "What did my lecturer say about the quiz?", "what has our professor announced", "did my lecturer mention the exam", "when is my quiz", "where is our tutorial", "which room is my lecture in", "what time does my lab start", "how many marks is my assignment worth",
                "what is the deadline for our group report", "what topics are covered in my exam", "is my exam open book", "has our class been cancelled", "what grade did I get", "what is my project about", "Do you know when our midterm is?", "what room is the tutorial in", "what will be on my final exam", "When is the quiz?", "where is the next lecture", "how much is my project worth",
                "老师说了什么关于测验的事", "老师上课讲了什么", "老师有没有说考试范围", "我的测验在哪个教室", "我们什么时候考试", "我的作业占多少分", "我们的期末考什么", "我的考试取消了吗", "我的成绩出来了没", "测验是什么时候", "下次作业哪天交", "这门课的考试在哪里考", "期末考在哪里考", "明天的考试几点开始，在哪个教室", "我们的小测考哪几章", "老师布置了哪些作业",
            ];
            string[] not =
            [
                "What year was the first moon landing?", "第一次登月是哪一年", "what is a stack", "how should I prepare for my exam", "how do I write my report", "what does my lecturer mean by polymorphism", "why did my professor say recursion is slow", "when do we use a queue in our project",
                "where is my error in the assignment", "我的考试怎么复习", "我的作业写什么主题好", "老师说的递归是什么意思", "二叉树是什么", "我的作业哪里报错", "我的课程作业里循环几点会超时", "where is the class defined in my code", "我的项目里用户在哪里登录", "老师说要用递归，递归什么时候停止", "我想做一个测验系统的项目，用什么数据库", "give me a quiz on my lecture", "what is a good title for my report", "我的报告结构应该怎么写", "进程是什么时候被创建的", "宿舍申请什么时候截止？", "雅思考试一般什么时候", "what should I do first in a binary search",
                "天气怎么样？", "几点？", "什么是参与者？", "explain the first lecture", "summarise my report", "when was the exam system invented", "我想知道进程和线程有什么冲突", "when did World War II end", "圣诞节是哪天", "how long does quicksort take",
            ];
            var (missed, taken) = (own.Where(s => !OwnCourse.Asks(s)).ToList(), not.Where(OwnCourse.Asks).ToList());
            Console.WriteLine($"      {own.Length} questions, missed: {string.Join(" | ", missed)}; {not.Length} others, taken: {string.Join(" | ", taken)}");
            return Task.FromResult(missed.Count == 0 && taken.Count == 0);
        });

        static CogniCustosRuntime New(string folder, IModelProvider model, bool books)
        {
            var rt = CogniCustosRuntime.Create(folder);
            rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
            rt.AddModel(model);
            if (books) rt.Knowledge.Import(new MaterialImport("操作系统讲义.txt", "material", null, ["死锁有四个必要条件。A page table maps pages to frames."]));
            return rt;
        }

        const string Quiz = "The quiz is scheduled for 2026-12-27 at 09:00.";

        await Check("own course (F20): with nothing in the materials the program answers and no model is asked: what the calendar has on it is listed, else it is said that it is nowhere; what the student said before, and what the materials say, go to the model", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "owncourse-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                foreach (var (name, books) in new[] { ("a", true), ("b", false) })
                {
                    var rt = New(folder + name, new MadeUpModel(Quiz + "测验在 12 月 27 日上午 9 点。"), books);
                    async Task Says(string said, params string[] parts)
                    {
                        rt.ResetConversation();
                        var reply = await rt.ChatReplyAsync(said);
                        if (!reply.ByProgram || reply.Answer.Contains("27", StringComparison.Ordinal) || reply.Notes.Any(n => n.Contains("模型自己", StringComparison.Ordinal) || n.Contains("model's own", StringComparison.Ordinal))) wrong.Add($"[{name}] {said} -> {string.Join("/", reply.Notes)} {reply.Answer.Replace("\n", " / ")}");
                        foreach (var part in parts) if (reply.Answer.Contains(part.TrimStart('!'), StringComparison.Ordinal) == (part[0] == '!')) wrong.Add($"[{name}] {said}: no '{part}' in {reply.Answer.Replace("\n", " / ")}");
                    }

                    await Says("What did my lecturer say about the quiz?", "will not guess", "mail read so far", InterfaceNames.CheckMail);
                    await Says("老师说了什么关于测验的事", "都没有这件事，我不猜", "读过的邮件", InterfaceNames.CheckMail);
                    await Says("我的作业占多少分", "我不猜");
                    await rt.Schedule.AddAsync("2026-12-29", "15:00", "17:00", "数据库测验", null);
                    await rt.Tasks.AddAsync("数据库报告", "2026-12-25");
                    rt.Gate.Propose("Networks quiz", "Networks quiz", PlannerTools.TargetScheduleAdd, """{"date":"2026-12-30","start":"14:00","end":"16:00","title":"Networks quiz"}""");
                    await Says("What did my lecturer say about the quiz?", "will not guess", "29 Dec", "15:00–17:00", "数据库测验", "Networks quiz", "To confirm");
                    await Says("老师说了什么关于数据库测验的事", "我不猜", "12月29日", "数据库测验", "!数据库报告");
                    if (rt.Gate.Pending().Count != 1) wrong.Add($"[{name}] {rt.Gate.Pending().Count} cards");

                    // told in this conversation: the model has it in front of it
                    rt.ResetConversation();
                    await rt.ChatReplyAsync("My lecturer said the quiz covers chapters 1 to 3");
                    if (await rt.ChatReplyAsync("what did my lecturer say about the quiz") is { ByProgram: true } told) wrong.Add($"[{name}] told before, and not left to the model: {told.Answer.Replace("\n", " / ")}");
                }

                // the materials say it: the model words it, with its source
                var known = New(folder + "c", new MadeUpModel("Your lecturer said the quiz covers chapters 1 to 3 [1]."), false);
                known.Knowledge.Import(new MaterialImport("Course outline.txt", "material", null, ["Lecturer notes. The quiz covers chapters 1 to 3 and is closed book."]));
                if ((await known.ChatReplyAsync("What did my lecturer say about the quiz?")) is var found && (found.ByProgram || found.Sources.Count == 0)) wrong.Add("in the materials: " + found.Answer);
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Gone(folder, "a", "b", "c"); }
        });

        await Check("own course (F20): an answer with no source that gives a day of these weeks loses that sentence; history, a day the student said, one in their plans and work asked for keep theirs", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "owncourse-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                async Task Says(string name, string said, string model, bool kept, params string[] parts)
                {
                    var rt = New(folder + name, name[0] == 'g' ? new InTheReplyModel(model) : new MadeUpModel(model), true);
                    await rt.Schedule.AddAsync("2027-01-11", "09:00", "11:00", "操作系统考试", null);
                    await rt.Schedule.AddAsync("2026-12-30", "14:00", "16:00", "Group project meeting", null);
                    await rt.Tasks.AddAsync("写草图", "2026-12-28");
                    var reply = await rt.ChatReplyAsync(said);
                    var told = reply.Answer.Contains("will not guess", StringComparison.Ordinal) || reply.Answer.Contains("我不猜", StringComparison.Ordinal);
                    if (told == kept || parts.Any(p => reply.Answer.Contains(p.TrimStart('!'), StringComparison.Ordinal) == (p[0] == '!'))) wrong.Add($"{said} -> {string.Join("/", reply.Notes)} {reply.Answer.Replace("\n", " / ")}");
                }

                await Says("d1", "is there something new with the faculty dinner", "Dinners bring people together. The faculty dinner is on 27 December 2026 at 19:00.", false, "Dinners bring people", "!19:00");
                await Says("d2", "学生会的活动有消息吗", "活动定在 12 月 28 日晚上 7 点。", false, "!28");
                await Says("d3", "第一次登月是哪一年", "第一次登月是 1969 年 7 月 20 日。", true, "1969");
                await Says("d4", "what year was the first moon landing", "Apollo 11 landed on July 20, 1969.", true, "1969");
                await Says("d5", "what is special about 27 December 2026", "27 December 2026 is a Sunday.", true, "Sunday");
                await Says("d6", "tell me something about operating systems and time", "Your exam is on 2027-01-11 at 09:00.", true, "2027-01-11");
                await Says("d7", "when is Thanksgiving next year", "Thanksgiving is on 25 November 2027.", true, "25 November");
                await Says("d9", "What time does fencing finish on Friday?", "Fencing finishes at 16:00 on Friday.", false, "!16:00");
                await Says("e2", "What time does fencing finish on Friday?", "Fencing finishes at 14:00 on Friday.", false, "!14:00");   // 14:00 is another thing's
                await Says("e3", "学生会的迎新活动定在什么时候", "迎新活动定在2026-12-28，日期换算为2026-12-28。", false, "!28");
                await Says("e4", "周五的击剑几点结束", "击剑安排在周五（2026-12-25）从16:00到19:00结束。", false, "!19:00");
                await Says("g1", "周五的羽毛球几点结束", "周五的羽毛球活动从 13:00 开始，到 15:00 结束。", false, "!13:00");   // the 3B took it for work in the answer
                await Says("h2", "写一条通知，说周五下午的讨论", "各位：讨论在 12 月 25 日 15:30 开始。", true, "15:30");
                await Says("e1", "how should I spend Sunday before my flight", "On Sunday, get up at 09:00 and pack.", true, "09:00");
                await Says("d8", "为什么大学喜欢把聚餐放在周五", "因为周五第二天不用上课。", true, "周五");
                // a text to be translated or worded says its own days
                await Says("d11", "帮我把刚才那句话翻译成英文", "Group meeting on Monday at 10am.", true, "Monday at 10am");
                await Says("d10", "帮我把刚才那段话润色一下", "您好，请问 12 月 28 日下午两点方便见面吗？", true, "12 月 28 日");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Gone(folder, "d1", "d2", "d3", "d4", "d5", "d6", "d7", "d8", "d9", "e1", "e2", "e3", "e4", "g1", "h2", "d10", "d11"); }
        });

        await Check("own days (E02, E04): a name of theirs with a day beside it, or somebody they see, is looked up by the program; one that is nowhere is said to be nowhere", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "owncourse-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                var rt = New(folder + "f", new MadeUpModel("It finishes at 16:00. 下午四点。"), true);
                await rt.Schedule.AddAsync("2026-12-25", "19:00", "21:00", "Badminton", null);
                await rt.Schedule.AddAsync("2026-12-27", "10:00", "11:30", "Badminton", null);
                await rt.Schedule.AddAsync("2026-12-29", "14:00", "15:00", "Catch up with Miro", null);
                await rt.Schedule.AddAsync("2026-12-30", "10:00", "11:00", "看牙医", null);
                await rt.Schedule.AddAsync("2026-12-31", "20:00", "22:00", "跨年聚餐", null);
                await rt.Schedule.AddAsync("2027-01-02", "15:00", "17:00", "羽毛球训练", null);
                foreach (var (said, parts) in new (string, string[])[]
                {
                    ("When am I seeing Miro?", ["29 Dec", "14:00–15:00"]), ("What time does badminton finish on Friday?", ["25 Dec", "19:00–21:00", "!27 Dec"]), ("when do I meet Miro", ["29 Dec", "14:00"]), ("what day am I meeting with Miro next", ["29 Dec"]),
                    ("what time is badminton over on Sunday", ["27 Dec", "10:00–11:30", "!25 Dec"]), ("when will I be seeing Miro", ["29 Dec"]), ("what time do I see Miro on Tuesday", ["29 Dec", "14:00"]), ("what time is badminton", ["25 Dec", "27 Dec"]), ("when does badminton start on the 27th", ["27 Dec", "10:00"]),
                    ("下周三看牙医是几点来着", ["12月30日", "10:00–11:00"]), ("跨年聚餐31号几点结束", ["12月31日", "20:00–22:00"]), ("1月2号羽毛球打到几点", ["1月2日", "15:00–17:00"]), ("我什么时候见 Miro", ["12月29日", "14:00–15:00"]), ("羽毛球训练是哪天", ["1月2日"]),
                    ("When am I seeing Oriel?", ["Oriel", "!16:00"]), ("我什么时候见 Oriel", ["Oriel", "!四点"]),
                })
                {
                    rt.ResetConversation();
                    var reply = await rt.ChatReplyAsync(said);
                    if (!reply.ByProgram || parts.Any(p => reply.Answer.Contains(p.TrimStart('!'), StringComparison.Ordinal) == (p[0] == '!'))) wrong.Add($"{said} -> {reply.Answer.Replace("\n", " / ")}");
                }

                foreach (var said in new[] { "when is a badminton racket strung on Friday nights", "what time does the badminton hall open on Friday", "when was badminton invented", "羽毛球是哪天发明的", "when will I see results from exercise", "how do dentists clean teeth" })
                {
                    rt.ResetConversation();
                    if ((await rt.ChatReplyAsync(said)).Answer is var a && (a.Contains("19:00", StringComparison.Ordinal) || a.Contains("15:00–17:00", StringComparison.Ordinal))) wrong.Add($"taken: {said} -> {a.Replace("\n", " / ")}");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Gone(folder, "f"); }
        });

        await Check("own days (F21): what to do today, tomorrow, this week or next is told from the calendar, the tasks and To confirm, also with lectures imported; the same words about a subject go on as before", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "owncourse-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                var rt = New(folder + "e", new MadeUpModel("Today you should implement both the stack and the queue."), true);
                rt.Knowledge.Import(new MaterialImport("Lab.txt", "material", null, ["Today you should implement both the stack and the queue. 今天先做栈，接下来做队列。"]));
                await rt.Schedule.AddAsync("2026-12-24", "14:00", "16:00", "Networks class", null);
                await rt.Schedule.AddAsync("2026-12-25", "09:00", "10:00", "Dentist", null);
                await rt.Tasks.AddAsync("Hand in lab 3", "2026-12-24");
                await rt.Tasks.AddAsync("写项目大纲", "2026-12-25");
                foreach (var (said, there) in new[]
                {
                    ("What should I do today?", "Networks class"), ("what should I do today", "Hand in lab 3"), ("what should I work on today", "Hand in lab 3"), ("what's next", "Networks class"), ("what's next?", "Networks class"), ("anything I need to do today", "Hand in lab 3"), ("what do I need to do today?", "Networks class"),
                    ("what should I do tomorrow", "Dentist"), ("What should I do this week?", "Dentist"), ("so what should I do first today", "Hand in lab 3"), ("what should I focus on tomorrow", "写项目大纲"), ("can you tell me what I should do today", "Networks class"), ("what should we do this afternoon", "Networks class"),
                    ("我今天要做什么", "Networks class"), ("我今天该做什么", "Networks class"), ("今天先做什么", "Hand in lab 3"), ("接下来做什么", "Networks class"), ("今天应该做些什么呢", "Networks class"), ("明天我该干什么", "Dentist"), ("这周我得做哪些事", "写项目大纲"), ("现在该做什么", "Hand in lab 3"),
                })
                {
                    rt.ResetConversation();
                    var reply = await rt.ChatReplyAsync(said);
                    if (!reply.ByProgram || !reply.Answer.Contains(there, StringComparison.Ordinal) || reply.Answer.Contains("queue", StringComparison.Ordinal)) wrong.Add($"{said} -> {reply.Answer.Replace("\n", " / ")}");
                }

                var today = new DateTime(2026, 12, 24);
                foreach (var said in new[]
                {
                    "what should I do first in a binary search", "what should I do", "我该做什么", "要做什么", "what should I do if the queue is full", "what should I do in the lab today", "what do i need to do for assignment 2", "周末做什么好", "今晚吃什么好", "明天要带什么", "what is next in the list after the head", "接下来做什么运算",
                    "栈先做什么操作", "what should my roommate do today", "what should I wear today", "what should I revise before Friday's quiz", "今天要复习什么", "what should I do to pass today's quiz", "what can I do with a stack",
                })
                    if (DayAsked.WhatToDo(said, today) is not null) wrong.Add("taken: " + said);

                // right after a model's answer, "what's next" may ask on about that
                rt.ResetConversation();
                await rt.ChatReplyAsync("how do I build a linked list");
                if ((await rt.ChatReplyAsync("what's next")).ByProgram) wrong.Add("what's next, after an answer of the model, was taken for the calendar");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Gone(folder, "e"); }
        });

        static void Gone(string folder, params string[] names)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var name in names)
                try { Directory.Delete(folder + name, true); } catch { /* left for the next clean */ }
        }
    }
}
