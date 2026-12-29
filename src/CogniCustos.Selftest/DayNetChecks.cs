using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>
    /// W19 (real window, 12-24): whatever way the student asks about their own days, what is told is what is there. The questions of the real window, and
    /// new ones written before the rules were; what sounds like one and is not goes on as before.
    /// </summary>
    private static async Task DayNetChecksAsync()
    {
        string[] own =
        [
            // the real window's, 12-24 01:46 and 01:51
            "下周哪天下午没事", "周三晚上我能不能去看电影，有冲突吗", "下周三我还能再安排一个会吗", "我这周还剩几件事没做", "最近有什么考试要准备", "明天上午能睡懒觉吗", "帮我看看下周哪天下午没事",
            "can I meet a friend on Wednesday at 3", "what time do I finish on the 30th", "is there anything clashing next Wednesday", "do I have time for the gym tomorrow morning", "what's the first thing on my list tomorrow",
            "how many things are due before New Year", "could I sleep in on Saturday", "what does my week look like after Tuesday",
            // written before the rules
            "周六我可以跟室友去逛街吗", "后天晚上约同学吃饭来得及吗", "我明天几点能回宿舍", "下周二上午我是不是撞课了", "这周我还有多少任务没搞定", "我周日能不能回一趟家", "周五下午三点见导师的话我有没有别的安排", "明天下午我要是去打球会不会耽误什么",
            "还有哪些作业我没交", "我这个周末是不是可以好好休息", "下周一早上八点我起得来吗，有课没", "我手头还有几个ddl", "周三下午能插进去一个小组讨论吗", "我接下来最近的一个截止日期是哪天", "礼拜四中午我抽得出一小时吗", "明天的会和课撞不撞",
            "我今天下午还剩下什么", "最近忙不忙得过来，我想多接一个兼职", "这周五晚上我空出来了吗", "下周我有没有哪天是完全空的", "我明天最早几点要出门", "周二能请同学来宿舍复习吗，我有事没",
            "will I be done by 5 on Wednesday", "could I squeeze in a haircut on Friday afternoon", "anything I'm forgetting for tomorrow", "which days next week are completely empty for me", "do I have to wake up early on Monday", "is my Wednesday full",
            "what's next on my calendar", "how late does my Tuesday go", "would a 4pm coffee on Wednesday work for me", "have I got something at 2 on the 30th", "can we do dinner on Saturday or do I have plans", "how much do I still have to do this week",
            "am I double booked next week", "what am I supposed to hand in this week", "when's my next free afternoon", "do I have a gap between classes on Monday", "is there room for one more meeting on Thursday", "could I leave early on Friday",
            "what's keeping me busy next week", "do I need to be on campus tomorrow", "can I go home for the weekend", "am I good to go out tonight", "is Friday evening open", "does anything overlap on the 30th", "tell me if I'm booked on Sunday",
            // a second list, new again: thirty of these forty were seen by the first rules
            "周五我大概几点能忙完", "下周有没有哪个晚上可以约饭", "明儿个我得几点起", "我这礼拜是不是排得有点满", "还差几个作业没弄", "周三我赶得上六点的车吗", "我什么时候能歇一天", "明天我是上午忙还是下午忙", "要是周日出去玩，有没有事会冲突", "我是不是忘了明天有什么事",
            "这两天有什么急着要弄的", "下礼拜五之前我一共要交几样东西", "我最近的一次考试是啥时候", "今天剩下的时间我还能干点别的吗", "我二十九号下午三点能接电话吗", "三十一号晚上我有约了吗", "今晚能不能早点睡，还有没有任务", "我下周一的早课取消了吗，还有别的课没",
            "wanna go hiking Sunday, am I clear", "is there anything I must do before Sunday", "what's left on my plate for this week", "any chance I can take Friday off", "what time should be my first class on Monday", "am I meeting anyone on Wednesday",
            "which day has the least going on next week", "can I fit in a nap tomorrow afternoon", "when can I rest this week", "have I handed everything in or is something still due", "do I have two things at the same time next week", "what do I have to finish first", "when is my next deadline",
            // a third
            "周末我能陪爸妈去吃顿饭吗", "下周一中午我有没有功夫去取快递", "我周五是不是从早忙到晚", "星期二那天我几点才能走", "我这两天手上的事多不多", "三十号之前我还有啥要赶的", "明天我用不用去学校", "下周四我要不要早点出门", "我还欠着几份作业", "周日晚上我约了人没有", "下周哪天我能腾出半天",
            "could I take a long lunch tomorrow", "is anything in the way of a movie on Saturday night", "do I have enough time to nap before my class on Monday", "what's my earliest start next week", "who do I meet on Wednesday", "how many hours am I in class next week", "what am I missing for Friday",
            "does my Tuesday have any gaps", "can I catch the 7pm bus on Wednesday", "is there something I have to turn in tomorrow", "how's my weekend looking", "when's my next commitment",
            // the real window again, 12-24 03:57: eight of thirty-four went past the net; then twenty-two more, of which these nineteen name what they ask of
            "我周五晚上走得开吗", "29号我脱得开身吗", "朋友约我周三下午喝奶茶，我去得了吗", "我这礼拜过得紧不紧", "周末有空的话我想回趟家，行吗", "which assignment should I start first", "is Wednesday a heavy day for me", "will I make it to dinner at 5 on Tuesday",
            "我周四下午溜得掉吗", "26号晚上我来得及看个演唱会吗", "下周一我会不会累死", "周六中午我妈叫我吃饭，我到得了吗", "我30号下午走开一会儿行不行", "下周我哪天能喘口气", "周日我想睡一整天，可以吗", "我这几天是不是得赶东西", "周三下午三点我能不能去剪头发", "下周二晚上我想约人打球，合适不",
            "would Wednesday afternoon work if I want a haircut", "do I get a breather on Tuesday", "am I swamped next week", "which task should I tackle first", "can I get away on Tuesday afternoon", "is my Tuesday evening spoken for", "my friend wants lunch on Tuesday at 1, can I go", "how rough is my week", "I want to visit my grandma on Sunday, is that ok",
        ];
        string[] not =
        [
            "我周五考数据结构，二叉树是什么", "我明天考试可以带计算器吗", "我周三要交的报告写什么主题好", "我下周考试，能给我几个练习题吗", "我明天面试，你能模拟一下吗", "我的考试考哪几章", "我这周的作业要求是什么", "图书馆周六能借书吗", "小明周五有空吗", "我妈周五有空吗",
            "我室友明天有课吗", "明天会下雨吗", "作业能晚交吗", "我能不能用手机登录", "帮我在周五下午三点加一个会", "我周五下午三点有个面试，帮我放进去", "提醒我明天交作业", "把周三的会改到周四", "周五的讲座讲什么", "我明天要考操作系统，死锁怎么判断",
            "下周的课我应该怎么预习", "什么时候放假", "第二次世界大战是什么时候结束的", "考试周怎么安排复习时间比较好", "我这周末想看书，推荐几本", "这个软件能不能导入课表", "我上周考得怎么样", "老师说周五交报告，是真的吗", "明天有什么新闻", "我周末去爬山穿什么好",
            "帮我写一封请假邮件，说我周三有事去不了", "周三的小组讨论我该说点什么", "TCP的三次握手是什么时候完成的", "我想知道进程和线程有什么冲突", "这两个版本有冲突吗", "哈希冲突怎么解决",
            "can I use a calculator in the exam tomorrow", "can I submit the report late on Friday", "could you add a meeting on Friday at 3", "what does my lecturer want in the report due Friday", "is the library open on Saturday", "is Ali free on Friday",
            "does my roommate have class tomorrow", "will it rain tomorrow", "what topics are covered in the exam next week", "how should I prepare for the exam on Monday", "what should I wear to the interview tomorrow", "can you explain deadlocks before my exam on Friday",
            "write an email saying I can't come on Friday", "remind me to submit the form on Monday", "move my Wednesday meeting to Thursday", "what is a merge conflict", "is there a conflict between these two definitions", "can I delete a task", "what's a good time to study",
            "plan my week around the exam on Friday", "is tomorrow a public holiday", "can I import my timetable", "what happens if I miss the deadline", "how do I add a class on Friday", "what time does the library close on Friday", "is the exam on Friday open book", "what did I do last week",
            "明天几点天亮", "明天的课我能不去吗", "下午要打辩论，正方可以从哪几个角度说", "老师，我下周三要去比赛，能不能晚两天交？", "几点开始", "什么时候截止？", "有没有截止日期？", "要交钱吗", "作业有哪些", "我什么时候能毕业", "周末可以做点什么好", "明天有没有空教室", "帮我看看这周有哪些任务，写成一段话",
            "周五那个会往后挪一个小时", "我周四有一个小组会", "老师周五几点在办公室", "what is due process", "what do i need to do for assignment 2", "what do I have to bring on Friday", "Is there a deadline for the SAD report?", "what's on TV tomorrow", "can my friend join the meeting on Wednesday", "I have a meeting on Friday",
            "明天的会议室在几楼", "周三的作业我能和同学一起写吗", "我周四的演讲可以用中文讲吗", "什么时候交学费", "我能把日程导出来吗", "老师这周什么时候有空", "我考试那天可以迟到吗", "我周五考试，时间片轮转有几种", "我周五考试，死锁和饥饿有什么不同", "我周三要交的报告要多少字", "我们班明天谁做报告", "在哪里看明天的安排",
            "can I eat during the exam on Friday", "is my professor in the office on Friday", "tell me a joke about deadlines", "could my teammate finish the slides by Friday", "do I need a pencil for the test on Monday", "how can I finish my report by Friday", "what's on the exam on Friday", "any mail about Friday's class",
            "我周五要请假，可以吗", "我明天带计算器去考试可以吗", "我周三的报告写五页行吗", "我周五考试，这道题用归纳法证行吗", "帮我记一下周三下午三点开会，好吗", "把周三的会改到周四，行吗", "周三下午三点跟同学打球，加进日历好吗", "我室友周五走得开吗", "老师周三来得了吗", "我周四的报告用英文写可以吗", "我周五迟到十分钟可以吗", "作业做不完怎么办", "我周五考试考得过吗", "我周五想补交作业，可以吗",
            "what should I do first in a binary search", "which algorithm should I use for my Friday assignment", "is the exam on Friday heavy on theory", "can my roommate make it to dinner on Friday", "will I be able to see my grades on Friday", "I want to skip class on Friday, is that ok", "can I bring my notes to the quiz on Tuesday, is that ok", "could I hand in my report on Saturday, is that ok", "which question should I start with in the exam on Friday", "remind me to start my assignment first on Friday, ok?", "add dinner at 5 on Tuesday", "what light source should I use for the lab on Friday", "what should I do next",
        ];

        await Check("own days, W19: a question about the student's own days or work is seen as one in ways no rule was written for; one about a subject, a place, somebody else or a thing to be done is not", () =>
        {
            var today = new DateTime(2026, 12, 24);
            bool Taken(string said) => !CogniCustosRuntime.IsChangeRequest(DayAsked.WithoutFit(DayAsked.Asking(said)))
                && (DayAsked.Read(DayAsked.Asking(said), today) ?? DayAsked.Net(DayAsked.WithoutFit(DayAsked.Asking(said)), today)) is not null;
            var (missed, taken) = (own.Where(s => !Taken(s)).ToList(), not.Where(Taken).ToList());
            Console.WriteLine($"      {own.Length} questions, missed: {string.Join(" | ", missed)}; {not.Length} others, taken: {string.Join(" | ", taken)}");
            // the day they name, and no other
            string On(string said) => DayAsked.Net(said, today) is { } a ? string.Join(" ", a.Days.Select(d => $"{d.Month}/{d.Day}")) + a.Part?.En : "none";
            var days = new[] { ("我二十九号下午三点能接电话吗", "12/29 at 15:00"), ("三十一号晚上我有约了吗", "12/31 evening"), ("明儿个我得几点起", "12/25"), ("这周三下午有人约我了吗", "12/23 afternoon"), ("我周五以后哪天能歇", "12/26 12/27 12/28 12/29 12/30 12/31 1/1"),
                ("我 3 月 15 日能休息吗", "3/15"), ("will I make it to dinner at 5 on Tuesday", "12/29 at 17:00"), ("could I still see a film after lunch tomorrow", "12/25 afternoon") }.Where(d => On(d.Item1) != d.Item2).Select(d => $"{d.Item1} -> {On(d.Item1)}").ToList();
            Console.WriteLine($"      wrong days: {string.Join(" | ", days)}");
            return Task.FromResult(missed.Count == 0 && taken.Count == 0 && days.Count == 0);
        });

        await Check("own days: busy or free, with no day said (line A, 12-24: 「最近忙不忙啊」 got \"最近比较忙\" with nothing looked up): the program tells the seven days from today, today for \"now\", the day before it when one was just asked about; somebody else, a thing, the assistant and what is only said are left alone", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daynet-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            string[] week =
            [
                "最近忙不忙啊", "最近忙不忙", "最近忙吗", "忙不忙", "忙吗", "我忙不忙", "我最近忙吗", "最近忙嘛", "最近会很忙吗", "我最近是不是很忙", "这阵子忙不忙", "这段时间忙吗", "近期忙不忙", "接下来忙吗", "看看我忙不忙", "帮我看看最近忙不忙", "你觉得我最近忙不忙",
                "最近有空吗", "有空吗", "有没有空", "有空没", "最近有没有时间", "我最近有没有空", "最近空不空", "最近闲不闲", "最近闲吗", "什么时候有空", "哪天有空", "最近哪天不忙", "最近有空闲时间吗", "我最近有没有空闲时间", "最近有空吗，想约同学吃饭", "最近忙不忙得过来",
                "最近事情多不多", "最近事多吗", "最近日程满不满", "我的日程排得满吗", "最近安排得紧不紧", "日程紧不紧", "最近课多吗", "我有没有时间学吉他", "我最近忙得过来吗，想接个兼职", "我抽得出时间学游泳吗",
                // new ones, after the rules were written: eleven of these and the last list below went past them
                "最近时间够不够用", "最近能不能抽出时间", "最近腾得出空吗", "最近哪天比较空", "最近哪天比较闲", "最近是忙还是闲", "哪天能抽出空来", "我什么时候能闲下来", "想问下我最近忙不忙", "我是不是太忙了", "有空档吗", "我最近忙还是不忙", "什么时候不忙",
                "am I busy", "am I busy lately", "am I really busy these days", "how busy am I", "how busy am I these days", "busy lately?", "busy these days?", "am I free lately", "am I free anytime soon", "do I have any free time", "do I have free time lately", "any free time?", "any free time lately?", "got any free time these days?",
                "is my schedule full", "is my schedule busy", "how packed is my schedule", "how full is my calendar", "is my calendar empty", "do I have a lot on", "do I have a lot going on", "do I have a lot on my plate lately", "am I swamped", "am I overbooked", "can you tell me if I'm busy", "tell me how busy I am", "do you think I'm busy these days",
                "am I too busy for a part-time job", "do I have time for a part-time job", "do I have enough time to learn guitar", "will I be busy", "when am I free", "have I been busy lately",
                "what's my workload like", "any gaps in my schedule", "is it a busy time for me", "how much free time do I have", "when do I have free time", "do I look busy", "am I overloaded with work", "when will I be less busy", "do I have a busy schedule",
            ];
            string[] today = ["现在忙吗", "我现在有空吗", "现在有空吗", "am I free now", "am I busy right now"];
            string[] not =
            [
                "你最近忙吗", "你忙吗", "你忙不忙", "在忙吗", "您最近忙吗", "are you busy", "are you free", "are you busy these days", "图书馆最近忙吗", "小明最近忙不忙", "我室友最近忙吗", "我妈最近有空吗", "老师最近忙不忙", "导师有空吗", "食堂现在人多吗", "CPU 忙不忙", "服务器忙吗",
                "is it free", "is this free", "free?", "is the library busy these days", "is my roommate busy lately", "is Ali free", "is my professor busy these days", "is the line busy", "am I free to leave early", "is this app free", "what does busy waiting mean", "忙等待是什么", "忙等待好不好", "什么是忙等待", "空闲链表是什么", "时间片有多长",
                "我最近很忙", "最近好忙啊", "最近有空", "我最近没空", "忙死了", "I am busy these days", "I'm free lately", "课多吗", "作业多吗", "满了吗", "够不够", "多不多", "有空教室吗", "有没有空位", "有时间限制吗", "时间够吗", "方便吗", "最近有什么好看的电影", "最近天气怎么样", "最近有什么新闻", "最近怎么样",
                "这道题我有没有时间做完", "do I have time to answer every question", "最近忙不忙用英语怎么说", "翻译一下：最近忙吗", "is the exam full", "is the list empty", "is the stack full", "how full is the queue", "is the hash table full", "栈满了吗", "队列空不空", "栈空吗", "最近最少使用算法忙不忙", "how busy is the CPU",
            ];
            try
            {
                var rt = await Student(folder + "-a", new MadeUpModel("最近比较忙，需要处理一些重要的任务。You have been busy."));
                async Task<string> Told(string said)
                {
                    var reply = await rt.ChatReplyAsync(said);
                    return reply.ByProgram ? reply.Answer : "model: " + reply.Answer;
                }

                foreach (var said in week)
                {
                    rt.ResetConversation();
                    if (await Told(said) is var a && !(a.Contains("数据库测验", StringComparison.Ordinal) && a.Contains("复习数据库第3章", StringComparison.Ordinal) && (a.Contains("12月24日", StringComparison.Ordinal) && a.Contains("12月30日", StringComparison.Ordinal) || a.Contains("24 Dec", StringComparison.Ordinal) && a.Contains("30 Dec", StringComparison.Ordinal)))) wrong.Add($"{said} -> {a.Replace("\n", " / ")}");
                }

                foreach (var said in today)
                {
                    rt.ResetConversation();
                    if (await Told(said) is var a && (a.StartsWith("model", StringComparison.Ordinal) || a.Contains("数据库", StringComparison.Ordinal))) wrong.Add($"{said} -> {a.Replace("\n", " / ")}");
                }

                foreach (var said in not)
                {
                    rt.ResetConversation();
                    if (await Told(said) is var a && (a.Contains("数据库", StringComparison.Ordinal) || a.Contains("Dec", StringComparison.Ordinal) || a.Contains("12月", StringComparison.Ordinal))) wrong.Add($"taken: {said} -> {a.Replace("\n", " / ")}");
                }

                // right after a day was asked about, it is about that day
                foreach (var (first, then) in new[] { ("下周二有什么安排", "忙不忙"), ("what's on Tuesday", "am I busy"), ("下周二有什么安排", "那我忙不忙"), ("what's on Tuesday", "am I swamped") })
                {
                    rt.ResetConversation();
                    await Told(first);
                    if (await Told(then) is var a && (!a.Contains("数据库测验", StringComparison.Ordinal) || a.Contains("复习数据库第3章", StringComparison.Ordinal))) wrong.Add($"{first}, {then} -> {a.Replace("\n", " / ")}");
                }

                if (rt.Gate.Pending().Count != 1) wrong.Add($"{rt.Gate.Pending().Count} cards");
                Console.WriteLine($"      {week.Length + today.Length} questions, {not.Length} others; wrong {wrong.Count}: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Clean(folder, "-a"); }
        });

        await Check("own days, W19: a question about a day of their own that names nothing it asks of keeps the model's answer, and what is really there stands under it; with no day, about something else, or once the plans were read, nothing is added", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daynet-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                // one that answers in the language of the question: half a line of each is no Chinese answer since design 64, 4.5
                var (zh, en) = (await Student(folder + "-l", new MadeUpModel("应该还好，别太担心。")), await Student(folder + "-e", new MadeUpModel("It should be fine, try not to worry about it.")));
                foreach (var (said, there) in new[] { ("明天我是不是又要泡一天", "复习数据库第3章"), ("will Tuesday be a nightmare for me", "数据库测验"), ("will I survive Tuesday", "数据库测验"), ("我周三会挨骂吗", "Group project meeting") })
                {
                    var rt = said.Any(c => c >= 0x4E00) ? zh : en;
                    rt.ResetConversation();
                    var a = (await rt.ChatReplyAsync(said)).Answer;
                    if (!a.StartsWith(rt == zh ? "应该还好，别太担心。" : "It should be fine", StringComparison.Ordinal) || a.IndexOf(there, StringComparison.Ordinal) < a.IndexOf(rt == zh ? "安排" : "your plans", StringComparison.Ordinal)
                        || !a.Contains(there, StringComparison.Ordinal) || !(a.Contains("上面的回答没有查过你的安排", StringComparison.Ordinal) || a.Contains("did not look at your plans", StringComparison.Ordinal))) wrong.Add($"{said} -> {a.Replace("\n", " / ")}");
                    if (rt.Gate.Pending().Count != 1) wrong.Add($"{said}: {rt.Gate.Pending().Count} cards");
                }

                foreach (var said in new[] { "我是不是太笨了", "我周五考试，时间片轮转有几种", "进程和线程哪个快", "我周五要请假，可以吗", "周五的讲座讲什么", "will my roommate survive Tuesday", "am I bad at maths", "what does a page table do" })
                {
                    var rt = said.Any(c => c >= 0x4E00) ? zh : en;
                    rt.ResetConversation();
                    if ((await rt.ChatReplyAsync(said)).Answer is var a && (a.Contains("查到的是", StringComparison.Ordinal) || a.Contains("They say:", StringComparison.Ordinal))) wrong.Add($"added to: {said} -> {a.Replace("\n", " / ")}");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Clean(folder, "-l", "-e"); }
        });

        static async Task<CogniCustosRuntime> Student(string folder, IModelProvider model)
        {
            var rt = CogniCustosRuntime.Create(folder);
            rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
            rt.AddModel(model);
            await rt.Schedule.AddAsync("2026-12-29", "15:00", "17:00", "数据库测验", null);
            await rt.Tasks.AddAsync("复习数据库第3章", "2026-12-25");
            await rt.Tasks.AddAsync("写项目大纲", "2026-12-27");
            rt.Gate.Propose("Group project meeting", "Group project meeting", PlannerTools.TargetScheduleAdd, """{"date":"2026-12-30","start":"14:00","end":"16:00","title":"Group project meeting","place":"Library room 2"}""");
            return rt;
        }

        await Check("own days, W19: with a model that looks nothing up and makes the answer up, every one of them is answered by the program from the calendar, the tasks and To confirm, also with materials imported and with no frame in front", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daynet-" + Guid.NewGuid().ToString("N")[..6]);
            const string lie = "你周三晚上有电影，没有冲突。You are busy with Movie Night.";
            var wrong = new List<string>();
            try
            {
                foreach (var (name, books, framed) in new[] { ("plain", false, true), ("books", true, true), ("noframe", true, false) })
                {
                    var rt = await Student(folder + "-" + name, new MadeUpModel(lie));
                    rt.ClassifyByModel = framed;
                    if (books) await rt.Knowledge.IndexAsync("操作系统讲义.txt", "死锁有四个必要条件。A page table maps pages to frames.");
                    foreach (var said in own.Concat(["when is my group discussion", "我什么时候要交那个复习", "我的体检是哪天", "when is my dentist appointment", "when do my exams start"]))
                    {
                        rt.ResetConversation();
                        var reply = await rt.ChatReplyAsync(said);
                        if (!reply.ByProgram || reply.Answer.Contains("电影") && !said.Contains("电影") || reply.Answer.Contains("Movie")) wrong.Add($"[{name}] {said} -> {reply.Answer.Replace("\n", " / ")}");
                        if (rt.Gate.Pending().Count != 1) { wrong.Add($"[{name}] {said}: {rt.Gate.Pending().Count} cards"); break; }
                    }
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Clean(folder, "-plain", "-books", "-noframe"); }
        });

        await Check("own days, W19: what is told: the card of that day, the tasks that are due, the thing of that name in To confirm; a name that is nowhere is said to be nowhere; a model that did look keeps its answer", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daynet-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                var rt = await Student(folder + "-a", new MadeUpModel("没有。"));
                async Task Says(string said, params string[] parts)
                {
                    var reply = await rt.ChatReplyAsync(said);
                    foreach (var part in parts)
                        if (reply.Answer.Contains(part.TrimStart('!'), StringComparison.Ordinal) == (part[0] == '!')) wrong.Add($"{said}: {part} -> '{reply.Answer.Replace("\n", " / ")}'");
                }

                await Says("can I meet a friend on Wednesday at 3", "30 Dec", "Group project meeting", "14:00–16:00", "To confirm");
                await Says("下周哪天下午没事", "12月29日", "15:00–17:00", "数据库测验", "Group project meeting", "待确认");
                await Says("我这周还剩几件事没做", "复习数据库第3章", "写项目大纲", "!测验");
                await rt.Tasks.AddAsync("交实验二", "2026-12-26");   // put in last, due before the outline
                foreach (var said in new[] { "我该先做哪个作业", "which assignment should I start first" })
                    if ((await rt.ChatReplyAsync(said)).Answer is var first && !(first.IndexOf("复习数据库", StringComparison.Ordinal) is var a and >= 0 && first.IndexOf("交实验二", StringComparison.Ordinal) is var b && b > a && first.IndexOf("写项目大纲", StringComparison.Ordinal) > b)) wrong.Add($"{said}: {first.Replace("\n", " / ")}");
                await Says("how many things are due before New Year", "复习数据库第3章", "写项目大纲", "Tasks due");
                await Says("when is my group discussion", "Wed 30 Dec", "14:00–16:00", "Group project meeting", "To confirm");
                await Says("我什么时候要交那个复习", "12月25日", "截止", "复习数据库第3章");
                await Says("我的体检是哪天", "没有叫「体检」的", "!12月");
                await Says("when is my dentist appointment", "Nothing called \"dentist appointment\"", "!Dec");
                await Says("最近有什么考试要准备", "12月29日", "数据库测验");
                await Says("when do my exams start", "29 Dec", "数据库测验");
                await rt.Schedule.AddAsync("2027-01-11", "09:00", "11:00", "操作系统考试", null);
                await Says("最近有什么考试要准备", "数据库测验", "1月11日", "操作系统考试");
                // the names of their own things are key words too: a few characters of one, and what is asked of it
                await Says("操作系统的考试安排在哪儿", "1月11日", "09:00–11:00", "操作系统考试", "没有记地点", "!数据库");
                await Says("考试地点在哪里公布", "!没有记地点");
                await Says("项目大纲到底哪天要交掉呀", "12月27日", "写项目大纲", "!数据库");
                await Says("数据库是什么时候", "对得上的有 2 条", "数据库测验", "复习数据库第3章");
                await Says("where is the project meeting", "30 Dec", "Group project meeting (place: Library room 2)", "To confirm", "!No place");
                await Says("数据库测验在哪儿", "12月29日", "数据库测验", "没有记地点", "!第3章");
                await Says("数据库是什么时候发明的", "!测验", "!第3章");
                await Says("when was the first project management book written", "!30 Dec");

                // the calendar was read for it: what the model says of it stands
                var looked = await Student(folder + "-b", new ScriptedChatProvider("""{"action":"tool","tool":"schedule.day","args":{"date":"2026-12-29"}}""", """{"action":"answer","text":"12月29日 15:00–17:00 有数据库测验，之前都可以去。"}"""));
                looked.ClassifyByModel = false;
                if ((await looked.ChatReplyAsync("下周二我能不能去看牙")).Answer is var kept && !kept.Contains("之前都可以去")) wrong.Add("looked up, and put aside: " + kept);
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Clean(folder, "-a", "-b"); }
        });

        await Check("own days, W19: \"what time was that again\" and 「我刚才加的那个是几点来着」 name what was just put down, where it stands now; 「…放进去，顺便告诉我那天还有没有别的事」 adds it and tells the day", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daynet-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                CogniCustosRuntime New(string name, params string[] frames)
                {
                    var rt = CogniCustosRuntime.Create(folder + name);
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 10, 0, 0);
                    rt.AddModel(new FrameModel(frames));
                    return rt;
                }

                async Task Says(CogniCustosRuntime rt, string said, params string[] parts)
                {
                    var reply = await rt.ChatReplyAsync(said);
                    foreach (var part in parts)
                        if (reply.Answer.Contains(part.TrimStart('!'), StringComparison.Ordinal) == (part[0] == '!')) wrong.Add($"{said}: {part} -> '{reply.Answer.Replace("\n", " / ")}'");
                }

                var en = New("-en", J("add", date: "this Saturday", time: "10 to 11 in the morning", title: "Dentist"));
                await Says(en, "Dentist this Saturday 10 to 11 in the morning", "To confirm", "Dentist");
                foreach (var again in new[] { "What time was that again?", "when is it again", "when was the one I just added", "sorry, what time is it on", "remind me when that is" })
                    await Says(en, again, "Sat 26 Dec", "10:00–11:00", "Dentist", "To confirm");

                var zh = New("-zh", J("add", date: "下下周二", time: "上午九点", title: "体检"));
                await Says(zh, "下下周二上午九点体检，要空腹", "体检");
                foreach (var again in new[] { "我刚才加的那个是几点来着", "那个是几点来着", "刚加的那条是哪天", "它是几点", "几点来着" })
                    await Says(zh, again, "1月5日", "09:00–10:00", "体检", "待确认");
                zh.Gate.Approve(zh.Gate.Pending()[0].Id);
                await Says(zh, "我刚才加的那个是几点来着", "1月5日", "09:00–10:00", "体检", "!待确认");
                await Says(zh, "那个定理是什么时候提出的", "!体检");
                await Says(zh, "现在几点", "!体检");

                var also = New("-also", J("add", date: "周五", time: "下午三点", title: "面试"));
                await also.Schedule.AddAsync("2026-12-25", "09:00", "10:00", "操作系统课", null);
                await Says(also, "我周五下午三点有个面试，帮我放进去，顺便告诉我那天还有没有别的事", "待确认", "面试", "日历里有 1 条", "操作系统课", "09:00–10:00");
                var alone = New("-alone", J("add", date: "Friday", time: "3pm", title: "interview"));
                await Says(alone, "I have an interview on Friday at 3pm, please add it and tell me what else is on that day", "interview", "nothing in your calendar", "!Still under");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Clean(folder, "-en", "-zh", "-also", "-alone"); }
        });

        static void Clean(string folder, params string[] names)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var name in names)
                try { Directory.Delete(folder + name, true); } catch { /* left for the next clean */ }
        }
    }

    /// <summary>A model that never looks anything up: every question gets the same sentence.</summary>
    private sealed class MadeUpModel(string says) : IConstrainedModelProvider
    {
        public string Id => "builtin:made-up";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(says);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            Task.FromResult(output.KeepPrefix ? J("ask") : """{"about_app": false}""");
    }
}
