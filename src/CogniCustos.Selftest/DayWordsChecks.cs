using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>12-24, line N (pending list 1889, 1893, 1911): the many ways to ask about one's own days, and what sounds like it and is not.</summary>
    private static async Task DayWordsChecksAsync()
    {
        await Check("own days (12-24): a stretch between two days is every day of it, not its two ends; an end that would come first is the next one of that weekday", () =>
        {
            var today = new DateTime(2026, 12, 23);   // a Wednesday
            var cases = new (string Said, string Days)[]
            {
                ("12月24日-12月26日有空吗", "24 25 26"), ("12月24号到26号有空吗", "24 25 26"), ("24号到26号有什么安排", "24 25 26"), ("12/24-12/26有什么安排", "24 25 26"), ("周一到周三有什么安排", "28 29 30"), ("下周一到周三有什么安排", "28 29 30"),
                ("周五到周日有空吗", "25 26 27"), ("明天到周日有什么安排", "24 25 26 27"), ("从今天到下周三有什么安排", "23 24 25 26 27 28 29 30"), ("30号到2号有什么安排", "30 31 1 2"), ("12月30日到1月2日有空吗", "30 31 1 2"),
                ("am I free from 24 Dec to 26 Dec", "24 25 26"), ("what do I have from Monday to Wednesday", "28 29 30"), ("what do i have monday to friday", "28 29 30 31 1"), ("am i free friday through sunday", "25 26 27"), ("whats on mon-fri", "28 29 30 31 1"),
                ("周五之前有什么要交的", "23 24 25 due"), ("what's due by friday", "23 24 25 due"), ("这周末之前要交什么", "23 24 25 26 27 due"), ("到周日有什么安排", "23 24 25 26 27"), ("周一、周三有空吗", "23 28"), ("周五和周末有空吗", "25 26 27"), ("今天和明天有什么安排", "23 24"),
            };
            return Same(cases.Select(c => (c.Said, c.Days + (c.Said.Contains("有空") || c.Said.Contains(" free", StringComparison.OrdinalIgnoreCase) ? " free" : ""), DayAsked.Read(c.Said, today))));
        });

        await Check("own days (12-24): the common ways to ask are read by the program: short forms, a day by its number or with its weekday, a part of today, seven days when no day is said, and what is due", () =>
        {
            var today = new DateTime(2026, 12, 23);
            const string Week = "23 24 25 26 27 28 29", Next = "28 29 30 31 1 2 3";
            var cases = new (string Said, string Days)[]
            {
                // line C's four (1911)
                ("这几天我都有啥事儿", Week), ("最近有什么要做的", Week), ("明后两天有事吗", "24 25"), ("12月28号我有什么课和事情", "28 class"),
                ("周五下午有时间吗", "25 12:00-18:00 free"), ("周五3点有空吗", "25 free"), ("明天下午没事吧", "24 12:00-18:00 free"), ("周五下午有空吗，想约同学打球", "25 12:00-18:00 free"), ("明天下午3点后有空吗", "24 15:00-24:00 free"),
                ("25号有什么安排", "25"), ("12月25日周五有空吗", "25 free"), ("12月25日（周五）有空吗", "25 free"), ("12.25有空吗", "25 free"), ("what's on Friday 25 Dec", "25"), ("am i free on Friday, 25 December", "25 free"),
                ("下午有课吗", "23 12:00-18:00 class"), ("晚上有什么安排", "23 18:00-24:00"), ("等下有什么安排", "23"), ("我什么时候有空", Week + " free"), ("when am i free", Week + " free"), ("我的日程", Week), ("这个月还有什么安排", "23 24 25 26 27 28 29 30 31"),
                ("明天要上课吗", "24 class"), ("明天上不上课", "24 class"), ("周四的课在哪上", "24 class"), ("明天第一节课几点", "24 class"), ("我明天几点下课", "24 class"), ("下周课多不多", Next + " class"), ("明天考试吗", "24 exam"), ("明天要开会吗", "24"),
                ("明天日程", "24"), ("我明天干嘛", "24"), ("下周一我第一件事是什么", "28"), ("后天下午我是不是被占满了", "25 12:00-18:00 free"), ("这两天日程紧不紧", "23 24 25"), ("明后天有啥要忙活的", "24 25"), ("明天有神马安排", "24"), ("明天有什么按排", "24"),
                ("do I have class tmr", "24 class"), ("am I free on Fri afternoon?", "25 12:00-18:00 free"), ("is friday afternoon free", "25 12:00-18:00 free"), ("is next week busy", Next + " free"), ("free tomorrow?", "24 free"), ("tomorrow at 3 am i free", "24 free"),
                ("any classes tomorrow?", "24 class"), ("do i have a lecture tomorrow", "24 class"), ("show me tomorrow's schedule", "24"), ("my schedule tomorrow", "24"), ("what am i doing tomorrow", "24"), ("what's my week look like", "23 24 25 26 27"),
                ("what do i need to do tomorrow", "24"), ("am I booked on Thursday afternoon", "24 12:00-18:00 free"), ("when is my lab on Friday", "25 class"), ("do I get a break on Wednesday", "23 free"), ("is there an exam this week", "23 24 25 26 27 exam"),
                ("周五要交什么", "25 due"), ("哪些作业周五交", "25 due"), ("最近有什么要交的", Week + " due"), ("这周有什么作业要交", "23 24 25 26 27 due"), ("明天要交作业吗", "24 due"), ("what's due this week", "23 24 25 26 27 due"), ("anything due tomorrow?", "24 due"),
                ("周三晚上我能抽出时间吗", "23 18:00-24:00 free"), ("这周哪几天比较闲", "23 24 25 26 27 free"), ("下礼拜一早上是不是要去上课", "28 00:00-12:00 class"), ("我礼拜五都排了些什么", "25"), ("29号那天有别的安排没", "29"), ("元旦那天我有安排吗", "1"), ("圣诞节有空吗", "25 free"),
                ("明天最早的一件事几点", "24"), ("我明天忙得过来吗", "24 free"), ("下周四有没有空呀想约个会", "31 free"), ("有什么作业这周要交", "23 24 25 26 27 due"), ("这个星期要交几份作业", "23 24 25 26 27 due"), ("what do i need to hand in this week", "23 24 25 26 27 due"), ("how many things are due tomorrow", "24 due"), ("下周我哪几天有课", Next + " class"), ("这周还剩几节课", "23 24 25 26 27 class"), ("what classes do i have tomorrow", "24 class"), ("1月有什么考试", string.Join(" ", Enumerable.Range(1, 31)) + " exam"),
                ("帮我瞅一眼下周的行程", Next), ("周末两天都空着吗", "26 27 free"), ("how many classes do I have on Monday", "28 class"), ("do I have to be anywhere tomorrow", "24"), ("could you check if Wednesday afternoon is clear", "23 12:00-18:00 free"),
            };
            return Same(cases.Select(c => (c.Said, c.Days, DayAsked.Read(c.Said, today))));
        });

        await Check("own days (12-24): what sounds like it and is not goes on as before: about somebody else, about the thing itself, something said and not asked, a plan or a change to be made", () =>
        {
            var today = new DateTime(2026, 12, 23);
            string[] others =
            [
                "明天的课讲什么", "明天考试考什么", "周五的讲座讲什么", "明天的作业怎么写", "帮我写一个明天的日程", "帮我做一个下周的日程表", "给我安排明天的行程", "明天怎么安排复习", "is tomorrow a public holiday", "明天是星期几", "what's tomorrow's weather like",
                "how's the weather tomorrow", "is the library busy tomorrow", "明天图书馆有空位吗", "are you free tomorrow", "你明天有空吗", "你今晚忙吗", "最近忙吗", "小明周五有空吗", "is Ali free on Friday", "what is due process", "what is a deadline", "deadline是什么意思",
                "什么是作业", "作业有哪些", "what's up", "what's happening", "what are you doing tomorrow", "要做什么", "干嘛", "我该做什么", "接下来要做什么", "what do i need to do for assignment 2", "明天要带什么", "明后天要带什么", "有空吗", "有什么事吗",
                "我周五要考试", "我明天有课", "我明天有个会", "我周五有空", "周五没空", "我下周很忙", "明天有个会", "明天考试", "周五交报告", "周五要交报告", "周五下午3点交作业", "周五交", "周五有组会", "明天有讲座", "周五有考试", "下周一有测验", "明天有安排", "周五有事", "明天不上课", "我周五要交作业", "明天有作业要交", "due friday", "report due friday", "it is due friday", "提醒我明天开会", "周五有课，帮我请假", "明天没课", "明天没事",
                "I have a class tomorrow", "I'm free tomorrow", "I am busy on Friday", "there is a quiz on Friday", "schedule a meeting tomorrow", "schedule lunch for Friday", "plan my week", "make a plan for this week", "书上第3号题是什么", "25号楼在哪", "3号线怎么走",
                "什么课比较好", "这学期有什么课", "有什么课可以选", "明天有什么新闻", "周末有什么好玩的", "周末做什么好", "今天几号", "how does TCP look like", "what does a binary tree look like", "how does my code look", "明天学什么", "今天要复习什么", "昨天有什么课",
                "我上周有什么课", "what did i have yesterday", "这个月有什么节日", "周五下午有空吗，帮我约导师", "周五有空吗，加一个会", "我什么时候能毕业", "什么时候放假", "我的课表怎么导入", "日程怎么加", "日历在哪", "周五以后有什么安排", "没有截止日期", "明天没有课", "周五没有安排了。", "the assignment is due on 27 November", "what's on after 25 dec", "把明天的安排删掉", "明天的安排取消了吗", "明天的会改到几点",
                "any tests for this function", "are there any exams in the course", "第二次作业什么时候交", "what tasks are there in chapter 2", "明天下雨吗", "图书馆周末几点关门", "明天的测验考哪几章", "周五交的报告开头怎么写", "帮我把周五的碰头改到周六", "下周帮我排个复习计划",
                "明天要考操作系统，死锁怎么判断", "今晚吃什么好", "后天之前把第二章讲义总结一下", "下周三是几号", "学校下周放假吗", "明天开会我该准备点什么", "周六加一个打球，下午四点", "what should I revise before Friday's quiz", "what date is next Monday", "remind me on Friday to bring my lab coat",
            ];
            var taken = others.Where(o => DayAsked.Read(o, today) is not null).ToList();
            Console.WriteLine($"      {others.Length} sentences, taken: {string.Join(" | ", taken)}");
            return Task.FromResult(taken.Count == 0);
        });

        await Check("own days (12-24): the answers: an entry in the middle of a stretch is told; what is due comes first, and with nothing due it is said that only the tasks were looked at; when a thing is, and how many days to it, are read from the calendar", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "daywords-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var wrong = new List<string>();
                var rt = CogniCustosRuntime.Create(folder);
                rt.FrameClock = () => new DateTime(2026, 12, 23, 10, 0, 0);
                await rt.Schedule.AddAsync("2026-12-25", "14:00", "16:00", "小组会 @DK2", null);
                await rt.Schedule.AddAsync("2026-12-30", "09:00", "11:00", "操作系统考试", null);
                await rt.Schedule.AddAsync("2027-01-04", "09:00", "11:00", "Database exam", null);
                await rt.Schedule.AddAsync("2026-12-22", "09:00", "11:00", "数学考试", null);
                await rt.Tasks.AddAsync("数据库报告", "2026-12-25 17:00");
                rt.AddModel(new FrameModel([J("chat")]));
                async Task Says(string said, params string[] parts)
                {
                    var reply = await rt.ChatReplyAsync(said);
                    var at = -1;
                    foreach (var part in parts)
                        if (reply.Answer.IndexOf(part.TrimStart('!'), StringComparison.Ordinal) is var found && (part[0] == '!' ? found >= 0 : found <= at)) wrong.Add($"{said}: {part} -> '{reply.Answer.Replace("\n", " / ")}'");
                        else if (part[0] != '!') at = found;
                    if (parts.Length > 0 != reply.ByProgram) wrong.Add($"{said}: by the program: {reply.ByProgram}");
                }

                await Says("12月24日-12月26日有空吗", "日历里有 1 条", "小组会");
                await Says("几点开始", "14:00–16:00", "小组会");
                await rt.Tasks.AddAsync("概率作业三", "2026-12-21");
                await Says("这周还有哪些作业没交", "数据库报告", "已经过了日子", "概率作业三");
                if ((await rt.ChatReplyAsync("周五要交什么")).Answer.Contains("概率作业三")) wrong.Add("周五要交什么 names what was due on Monday");
                await Says("周五要交什么", "要交的任务", "数据库报告 17:00", "日历里有 1 条");
                await Says("周六要交什么", "任务里没有要交的", "!资料", "!日历里");
                rt.Gate.Propose("加任务：实验报告", "实验报告", BuiltinTools.TargetTasksAdd, """{"title":"实验报告","due":"2026-12-26"}""");
                await Says("周六要交什么", "任务里没有要交的", "待确认里还有", "实验报告");
                // no day said: what is due later and what has no day are told as well
                await rt.Tasks.AddAsync("毕业设计初稿", "2027-01-15");
                await rt.Tasks.AddAsync("还图书馆的书", null);
                await Says("我有哪些任务？", "数据库报告", "已经过了日子", "概率作业三", "再往后要交的有 1 条", "毕业设计初稿 (1月15日", "没写截止日期的有 1 条", "还图书馆的书");
                await Says("what tasks do I have?", "Due after that (1)", "15 Jan", "With no due date (1)");
                await Says("周五要交什么", "数据库报告", "!毕业设计", "!还图书馆");
                await Says("小组会是什么时候", "12月25日", "14:00–16:00", "小组会");
                await Says("考试是哪天", "对得上的有 2 条", "操作系统考试", "Database exam", "!数学");
                await Says("数学考试是哪天");
                await Says("下次考试什么时候", "12月30日", "操作系统考试", "!Database");
                await Says("离考试还有几天", "还有 7 天", "操作系统考试");
                await Says("how many days until the database exam", "12 days to go", "4 Jan", "Database exam");
                await Says("when is my next meeting", "25 Dec", "小组会");
                await Says("my schedule tomorrow", "24 Dec", "nothing in your calendar");
                await Says("remind me what I've got on Friday", "25 Dec", "小组会");
                await Says("数据库报告什么时候交", "12月25日 周五 17:00 截止 数据库报告");
                await Says("第二次工业革命是什么时候");
                // a notice was just pasted: with no day said, the question is about that
                var pasted = CogniCustosRuntime.Create(folder + "-p");
                pasted.FrameClock = rt.FrameClock;
                await pasted.Schedule.AddAsync("2026-12-30", "09:00", "11:00", "操作系统考试", null);
                pasted.AddModel(new FrameModel([J("chat"), J("chat")]));
                await pasted.ChatReplyAsync("帮我把这两句说得简单一点：\n期中考试占三成，开卷，带一张手写的纸。");
                if ((await pasted.ChatReplyAsync("考试是哪天")).ByProgram) wrong.Add("考试是哪天, after a text was pasted, was answered from the calendar");
                if (!(await pasted.ChatReplyAsync("明天有考试吗")).ByProgram) wrong.Add("明天有考试吗, after a text was pasted, has its day in it");
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                foreach (var made in new[] { folder, folder + "-p" })
                    try { Directory.Delete(made, true); } catch { /* left for the next clean */ }
            }
        });

        static Task<bool> Same(IEnumerable<(string Said, string Want, DayAsked? Got)> cases)
        {
            static string Show(DayAsked? a) => a is null ? "none" : string.Join(" ", a.Days.Select(d => d.Day)) + (a.Part is { } p ? $" {p.From}-{p.To}" : "") + (a.Free ? " free" : "") + (a.Of.Length > 0 ? " " + a.Of : "");
            var all = cases.Select(c => (c.Said, c.Want, Got: Show(c.Got))).ToList();
            var wrong = all.Where(c => c.Got != c.Want).Select(c => $"{c.Said} -> {c.Got}").ToList();
            var asChange = all.Where(c => CogniCustosRuntime.IsChangeRequest(DayAsked.Asking(c.Said))).Select(c => c.Said).ToList();
            Console.WriteLine($"      {all.Count} questions, wrong: {string.Join(" | ", wrong)}; taken for a change: {string.Join(" | ", asChange)}");
            return Task.FromResult(wrong.Count == 0 && asChange.Count == 0);
        }
    }
}
