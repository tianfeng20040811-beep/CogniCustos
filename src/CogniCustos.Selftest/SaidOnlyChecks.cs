using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>Design 22a, S7 (12-17): a card holds only what the student said or what was read for them; a day in an answer stands in the materials or is named.</summary>
    private static async Task SaidOnlyChecksAsync()
    {
        await Check("22a S7: a card with the title of the prompt's example, or a day or an hour nobody said, is not staged; asked to find a time, the model may", async () =>
        {
            static string Call(string tool, string args) => $$"""{"action":"tool","tool":"{{tool}}","args":{{args}}}""";
            const string ask = """{"action":"answer","text":"小组会是哪一天，几点？"}""";
            var folder = Path.Combine(AppContext.BaseDirectory, "said-" + Guid.NewGuid().ToString("N")[..6]);
            var wrong = new List<string>();
            try
            {
                foreach (var (message, call, staged) in new (string, string, string?)[]
                {
                    ("帮我加一个小组会", Call("schedule.add", """{"date":"2026-12-27","start":"09:00","end":"11:00","title":"写草稿"}"""), null),
                    ("帮我加一个小组会", Call("schedule.add", """{"date":"2027-03-05","start":"14:00","end":"16:00","title":"小组会"}"""), null),
                    ("帮我加一个2027年3月5日的小组会", Call("schedule.add", """{"date":"2027-03-05","start":"14:00","end":"16:00","title":"小组会"}"""), null),
                    ("帮我加一个2027年3月5日下午两点的小组会", Call("schedule.add", """{"date":"2027-03-05","start":"14:00","end":"16:00","title":"小组会"}"""), "小组会"),
                    ("帮我在2027年3月5日找个空闲的时间和导师见面", Call("schedule.add", """{"date":"2027-03-05","start":"14:00","end":"16:00","title":"和导师见面"}"""), "和导师见面"),
                    ("帮我加一个任务：买实验服", Call("task.add", """{"title":"买实验服","due":"2026-12-27"}"""), "买实验服"),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.ClassifyByModel = false;   // the tool loop itself, not the intent frame in front of it
                    runtime.AddModel(new ScriptedChatProvider(call, ask));
                    var reply = await runtime.ChatReplyAsync(message);
                    var cards = runtime.Gate.Pending();
                    if (staged is null ? cards.Count > 0 || !reply.Answer.Contains("几点") : cards is not [var one] || System.Text.Json.JsonDocument.Parse(one.Payload).RootElement.GetProperty("title").GetString() != staged || one.Payload.Contains("2026-12-27"))
                        wrong.Add($"{message} -> {cards.Count} [{string.Join(" | ", cards.Select(c => c.Payload))}] {reply.Answer.Replace("\n", " / ")}");
                }
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0;
        });

        await Check("22a S7: a day written in an answer that stands nowhere in the materials is named; one that does, in another form or inside a span, is not", () =>
        {
            var today = new DateTime(2026, 12, 17);
            const string outline = "Test 1 is in Week 9; the exact day is announced in class. Week 9: 14 – 18 December 2026. 期末考试 2027年1月4日 上午9:00. Report due 8 Jan 2027.";
            var cases = new (string Answer, string? Day)[]
            {
                ("Test 1 is in Week 9, the week starting on 2026-12-21.", "2026-12-21"), ("Test 1 is on 2026-12-17 at 15:00.", "2026-12-17"), ("ABC123 的测验在12月27日。", "12月27日"),
                ("Week 9, from 14 December to 18 December 2026.", null), ("期末考试在1月4日上午九点。", null), ("The report is due on January 8, 2027.", null),
                ("今天是12月17日，期末考试在2027-01-04，还有 18 天。", null), ("Test 1 is in Week 9. The exact day is announced in class.", null), ("第 9 周，具体日子课上宣布。", null),
            };
            var wrong = cases.Where(c => CogniCustosRuntime.UnsaidDay(c.Answer, outline, today) != c.Day).Select(c => $"{c.Answer} -> {CogniCustosRuntime.UnsaidDay(c.Answer, outline, today)}").ToList();
            Console.WriteLine($"      {cases.Length} answers, wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("22a Q1: asked what is on a day, or whether the student is free on it, the program reads the calendar, the tasks and To confirm and says so; a sentence with anything else in it goes on as before", async () =>
        {
            var today = new DateTime(2026, 12, 17);   // a Thursday
            var asked = new (string Sentence, string Days, string Part, bool Free)[]
            {
                ("帮我看看周五下午有没有空", "18", "12:00-18:00", true), ("明天有什么安排", "18", "-", false), ("周五下午3点有空吗", "18", "15:00-16:00", true), ("我今天还有什么课", "17", "-", false),
                ("今晚有空没", "17", "18:00-24:00", true), ("这周末有什么事", "19 20", "-", false), ("下周哪天有空", "21 22 23 24 25 26 27", "-", true), ("周五和周六有空吗", "18 19", "-", true),
                ("下周三我有事吗", "23", "-", false), ("am I free on Friday afternoon", "18", "12:00-18:00", true), ("tell me what's on tomorrow", "18", "-", false), ("do I have class on Monday", "21", "-", false),
                ("when am I free next week", "21 22 23 24 25 26 27", "-", true), ("will I be free at 3 pm on Friday", "18", "15:00-16:00", true),
                ("这周六日有什么活动安排", "19 20", "-", false), ("看看我礼拜三都有什么", "23", "-", false), ("how does my Thursday look", "17", "-", false), ("anything going on this Saturday", "19", "-", false),
                ("am I free tomorrow between 2 and 4 pm", "18", "14:00-16:00", true), ("下周二有没有考试", "22", "-", false), ("明天有考试吗", "18", "-", false), ("周五几点开会", "18", "-", false), ("do I have a quiz on Tuesday", "22", "-", false),
            };
            var others = new[]
            {
                "图书馆明天有什么活动", "明天有什么好吃的", "周五有没有雨", "明天下午有空的话帮我约小组会", "学校周五有什么讲座", "what's on TV tomorrow", "is the lab open on Friday", "有空吗", "what do I have to bring on Friday",
                "do I have to submit on Friday", "what's happening on campus tomorrow", "周五有空的话提醒我打扫宿舍", "明天学校有什么讲座", "明天有没有空教室", "明天没课，去图书馆", "I am free on Friday, plan my revision", "王老师周五有空吗", "is Dr Tan free on Friday", "明天要带什么", "明天下午三点开会",
            };
            var wrong = asked.Where(c => DayAsked.Read(c.Sentence, today) is not { } a || string.Join(" ", a.Days.Select(d => d.Day)) != c.Days || $"{a.Part?.From}-{a.Part?.To}" != c.Part || a.Free != c.Free)
                .Select(c => c.Sentence).Concat(others.Where(o => DayAsked.Read(o, today) is not null).Select(o => "taken: " + o)).ToList();

            var folder = Path.Combine(AppContext.BaseDirectory, "day-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.FrameClock = () => today.AddHours(9);
                var model = new GuideModel("""{"about_app": false}""", id: "ollama:pick-test:1.5b") { Says = "周五下午没有空。" };
                runtime.AddModel(model);
                await runtime.Schedule.AddAsync("2026-12-18", "15:00", "17:00", "数据库讲座", null);
                await runtime.Schedule.AddAsync("2026-12-22", "10:00", "11:00", "Group meeting", null);
                await runtime.Tasks.AddAsync("实验报告", "2026-12-18");
                foreach (var (sentence, parts) in new (string, string[])[]
                {
                    ("帮我看看周五下午有没有空", ["12月18日 周五下午，日历里有 1 条：", "- 15:00–17:00 数据库讲座", "要交的任务：实验报告"]),
                    ("周五上午有空吗", ["12月18日 周五上午，日历里没有安排，有空。", "要交的任务：实验报告"]),
                    ("周六有什么安排", ["12月19日 周六，日历里没有安排。"]), ("周五有没有课", ["12月18日 周五，日历里有 1 条：", "- 15:00–17:00 数据库讲座"]),
                    ("周六有课吗", ["12月19日 周六，日历里没有安排。"]),
                    ("am I free on Tuesday afternoon", ["Tue 22 Dec afternoon: nothing in your calendar, so you are free."]),
                    ("what's on next week", ["Mon 21 Dec to Sun 27 Dec: 1 entry in your calendar.", "- Tue 22 Dec, 10:00–11:00 Group meeting"]),
                    ("下周哪天有空", ["日历里有 1 条：", "没有安排的日子：12月21日 周一、12月23日 周三、"]),
                })
                {
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if (!reply.ByProgram || reply.Route?.Basis != "frame-day" || parts.Any(p => !reply.Answer.Contains(p, StringComparison.Ordinal))) wrong.Add($"{sentence} -> {reply.Answer.Replace("\n", " / ")}");
                }

                // another day or another part of it, asked after such a question; with a question of the program's own open the same words answer that one
                runtime.ResetConversation();
                await runtime.ChatReplyAsync("我周六上午有空吗");
                foreach (var (next, start) in new[] { ("那周二呢", "12月22日 周二，日历里有 1 条："), ("下午呢？", "12月22日 周二下午，日历里没有安排，有空。"), ("what about Saturday", "Sat 19 Dec: nothing in your calendar, so you are free."), ("那天晚上呢", "12月19日 周六晚上，日历里没有安排，有空。") })
                    if (await runtime.ChatReplyAsync(next) is var after && (after.Route?.Basis != "frame-day" || !after.Answer.StartsWith(start, StringComparison.Ordinal))) wrong.Add($"{next} -> {after.Answer}");
                if (model.Systems.Count + model.FramesAsked > 0) wrong.Add("a model was asked");
                var before = DayAsked.Read("我周六上午有空吗", today);
                foreach (var not in new[] { "那就周二吧", "周二不行", "谢谢", "那周二加个会", "那要准备什么" }) if (DayAsked.Read(not, today, before) is not null) wrong.Add("taken after a question: " + not);
                if (DayAsked.Read("那周二呢", today) is not null) wrong.Add("那周二呢 with nothing asked before");
                // the next question carries what was asked and said
                await runtime.ChatReplyAsync("那要准备什么");
                if (!model.Users.Any(p => p.Contains("那天晚上呢") && p.Contains("日历里没有安排，有空"))) wrong.Add("the question after it knows nothing of it");
                // an hour named and nothing on then: the button that puts something there; with something on, none
                if ((await runtime.ChatReplyAsync("周六下午三点有空吗")).Chip?.Label is not { } chip || !chip.Contains("15:00") || (await runtime.ChatReplyAsync("周五下午三点有空吗")).Chip is not null) wrong.Add("the add button");
                // classes and exams: with none of them in the calendar the timetable may be among the materials, so with any there the question goes on
                runtime.Knowledge.Import(new MaterialImport("课表.txt", "material", null, ["周六 09:00-11:00 CMT221 上机课 DK1"]));
                if ((await runtime.ChatReplyAsync("周六有课吗")).Route?.Basis == "frame-day") wrong.Add("no class in the calendar, and the materials were not looked at");
                if ((await runtime.ChatReplyAsync("周五有没有课")).Route?.Basis != "frame-day") wrong.Add("a lecture is in the calendar that day");
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

            Console.WriteLine($"      {asked.Length} about the student's days, {others.Length} about something else; wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0;
        });

        await Check("22a Q1, 12-19 (Fable 11:17): the add button under a question about a day is named after the thing asked about, in the student's word, or asks T3; never after the question's words", async () =>
        {
            var today = new DateTime(2026, 12, 17);   // a Thursday: 明天 is 12-18, 后天 12-19; nothing is in the calendar at 15:00
            async Task<string> Pressed(string[] said, string? named = null)
            {
                var own = Path.Combine(AppContext.BaseDirectory, "q1btn-" + Guid.NewGuid().ToString("N")[..6]);
                try
                {
                    var rt = CogniCustosRuntime.Create(own);
                    rt.FrameClock = () => today.AddHours(9);
                    rt.AddModel(new FrameModel(J("add", title: named ?? string.Empty), J("add", title: named ?? string.Empty)));
                    ChatReply? last = null;
                    foreach (var s in said) last = await rt.ChatReplyAsync(s);
                    if (last?.Chip is not { } button) return "no button";
                    var press = await rt.ChatChoiceAsync(button.Id, button.Label);
                    var asks = press.Answer.Contains("这件事叫什么？", StringComparison.Ordinal) || press.Answer.Contains("What should I call it?", StringComparison.Ordinal);
                    if (asks && named is not null) await rt.ChatReplyAsync(named);
                    var cards = rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending && p.Target == PlannerTools.TargetScheduleAdd).Select(p =>
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(p.Payload);
                        string S(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : "";
                        return $"{S("title")} {S("date")} {S("start")}-{S("end")}";
                    }).Where(c => !c.StartsWith("示例", StringComparison.Ordinal)).ToList();
                    return (asks ? "T3; " : string.Empty) + string.Join(" | ", cards);
                }
                finally
                {
                    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                    try { Directory.Delete(own, true); } catch { /* windows releases the file later */ }
                }
            }

            var wrong = new List<string>();
            foreach (var (said, named, expected) in new (string[], string?, string)[]
            {
                (["明天下午三点有课吗"], null, "课 2026-12-18 15:00-16:00"),
                (["明天下午三点有考试吗"], null, "考试 2026-12-18 15:00-16:00"),
                (["明天下午三点有空吗"], null, "T3; "),
                (["明天下午三点有空吗"], "小组讨论", "T3; 小组讨论 2026-12-18 15:00-16:00"),
                (["明天下午三点会有空吗"], null, "T3; "),
                (["do I have any classes tomorrow at 3pm"], null, "class 2026-12-18 15:00-16:00"),
                (["am I free tomorrow at 3pm"], null, "T3; "),
                (["明天下午三点有课吗", "那后天下午三点呢"], null, "课 2026-12-19 15:00-16:00"),
                (["明天有课吗"], null, "no button"),
            })
                if (await Pressed(said, named) is var got && got != expected) wrong.Add($"{string.Join(" / ", said)}{(named is null ? "" : " + " + named)} -> {got}");
            Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
            return wrong.Count == 0;
        });

        await Check("22a, 12-19 (line B's find, coordinator 16:15): the words a card quotes from the sentence have no space at either end; \"Add group study tomorrow 15:00-16:00 in DK3\" quotes \"tomorrow 15:00-16:00\"", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "said-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 17, 9, 0, 0);
                rt.AddModel(new FrameModel(J("add", date: "tomorrow", time: "15:00-16:00", title: "group study", place: "DK3")));
                await rt.ChatReplyAsync("Add group study tomorrow 15:00-16:00 in DK3");
                var words = rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending && p.Target == PlannerTools.TargetScheduleAdd && p.Payload.Contains("group study", StringComparison.Ordinal))
                    .Select(p =>
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(p.Payload);
                        return doc.RootElement.TryGetProperty("from", out var from) && from.TryGetProperty("words", out var w) ? w.GetString() : null;
                    }).ToList();
                Console.WriteLine($"      words: {string.Join(" | ", words.Select(w => $"\"{w}\""))}");
                // 01-01: a day that stands there as its date since is quoted as it was typed, on an entry and on a task
                var wrong = new List<string>();
                foreach (var (said, frame, title, expected) in new[]
                {
                    ("Add a call with Mum the day after tomorrow at 6:30 pm", J("add", date: "19 December", time: "6:30 pm", title: "call with Mum"), "call with Mum", "the day after tomorrow 6:30 pm"),
                    ("Add a phone call in 3 days at 9 am", J("add", date: "20 December", time: "9 am", title: "phone call"), "phone call", "in 3 days 9 am"),
                    ("Add yoga on 22 December at 7 am", J("add", date: "22 December", time: "7 am", title: "yoga"), "yoga", "22 December 7 am"),
                    ("Remind me to return the library book by tomorrow", J("add", kind: "task", date: "18 December", title: "return the library book"), "return the library book", "tomorrow"),
                    ("Remind me to pay the fee by next Friday", J("add", kind: "task", date: "next Friday", title: "pay the fee"), "pay the fee", "next Friday"),
                })
                {
                    rt = CogniCustosRuntime.Create(Path.Combine(own, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 17, 9, 0, 0);
                    rt.AddModel(new FrameModel(frame));
                    await rt.ChatReplyAsync(said);
                    var quoted = rt.Gate.All().Where(p => p.Status == ProposalStatus.Pending && p.Payload.Contains(title, StringComparison.Ordinal)).Select(p =>
                    {
                        using var doc = System.Text.Json.JsonDocument.Parse(p.Payload);
                        return doc.RootElement.TryGetProperty("from", out var from) && from.TryGetProperty("words", out var w) ? w.GetString() : null;
                    }).ToList();
                    if (quoted is not [{ } one] || one != expected) wrong.Add($"{said} -> {string.Join(" | ", quoted.Select(q => $"\"{q}\""))}");
                }

                foreach (var w in wrong) Console.WriteLine("      quoted otherwise: " + w);
                return words is ["tomorrow 15:00-16:00"] && wrong.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* windows releases the file later */ }
            }
        });

        await Check("1457: asked to put the student's things back or clear them away or to take another name, the program says it cannot, whatever the model said", async () =>
        {
            var wrong = new List<string>();
            foreach (var asks in new[]
            {
                "我的笔记乱了，帮我变回原来那样", "restore my notes to yesterday's version", "撤销刚才的操作", "我把设置弄乱了，能恢复成昨天那样吗", "能回到昨天的样子吗", "undo my last change", "设置弄乱了，能恢复成原来那样吗",
                "I messed up my notes. Can I go back to how they were yesterday?", "帮我把聊天记录清空", "清空知识库", "昨天的对话记录还能找回来吗", "delete all my chat history", "clear my knowledge base",
                "把助手的名字改成小明", "把你的名字换成小明", "change your name to Max", "把 AI 笔记恢复到昨天的版本", "我昨天导入的资料不见了，帮我找回来", "删错的资料还能找回来吗", "I deleted a file by mistake, bring it back",
                "把昨天删掉的任务恢复回来", "把我的设置恢复成默认",
            })
                if (!StagedTruth.NeedsPlainNo(asks)) wrong.Add($"left to the model: {asks}");

            // the AI notes keep every version: the way back is named, "you change back yourself" would not be true
            foreach (var (asks, way) in new[] { ("把 AI 笔记恢复到昨天的版本", "「历史版本」"), ("restore my notes to yesterday's version", "Version history"), ("昨天的对话记录还能找回来吗", "「历史」") })
            {
                PromptLanguage.Set(asks[0] < 128 ? "en" : "zh");
                if (!StagedTruth.PlainNo(asks).Contains(way, StringComparison.Ordinal)) wrong.Add($"the way back is not named: {asks} -> {StagedTruth.PlainNo(asks)}");
            }

            PromptLanguage.Set("zh");

            // how to do it, lessons, other programs, a text to write, a meeting to move, and the two the student can clear, where a page says how
            foreach (var asks in new[]
            {
                "你的名字是谁改的", "把文件的名字改成作业一", "帮我清空请求记录", "清除门户的资料", "怎么清空知识库", "数据库的事务怎么撤销", "怎么恢复二叉搜索树的平衡", "how do I undo a commit in git", "帮我写一段话，说明我为什么要恢复出厂设置", "把这段话改回原来的语气：今天开会。",
                "把明天下午的会改到后天", "把昨天的小组会改回下午三点", "数据库的记录删了能恢复吗", "git 里的修改能撤销吗", "模糊的图能还原成原来的样子吗", "Can a deleted file be recovered from a disk?",
                "explain how a transaction is rolled back", "事务撤销以后数据会恢复吗",
            })
                if (StagedTruth.NeedsPlainNo(asks)) wrong.Add($"taken from the model: {asks}");

            // 12-24, the built-in 1.5B: "Undo the last thing you added" -> "I have undone the last task you added"; 「撤销刚才那一步」 was looked for in the calendar
            foreach (var asks in new[]
            {
                "撤销刚才那一步", "撤销", "撤回", "把刚才加的撤销掉", "撤销上一步", "撤销你刚才加的", "等等，撤销刚才那一步", "我点错了，撤销一下", "怎么撤销刚才那一步", "恢复到上一步", "Undo the last thing you added", "undo", "undo that", "Undo my last action",
                "take that back", "undo what you just did", "undo the thing you just added", "how do I undo the last thing you added", "oops, undo",
            })
                if (!StagedTruth.AsksToUndoLast(asks)) wrong.Add($"not taken for the last step: {asks}");
            foreach (var asks in new[]
            {
                "撤销刚才加的小组会", "撤销周五的讲座", "怎么撤销", "数据库的事务怎么撤销", "把刚才那个会删掉", "撤销我的选课申请", "撤销和回滚有什么区别", "刚才那一步是什么意思", "undo the quiz on Friday", "how do I undo a commit in git", "undo the last commit",
                "how does undo work", "undo my dentist appointment", "I want to take back my book from Ali",
            })
                if (StagedTruth.AsksToUndoLast(asks)) wrong.Add($"taken for the last step: {asks}");

            // through the chat, as the 1.5B and the 7B answered
            var folder = Path.Combine(AppContext.BaseDirectory, "back-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                foreach (var (asks, says, cannot) in new[]
                {
                    ("我的笔记乱了，帮我变回原来那样", "好的，我会帮你整理笔记，尽量恢复到你原来的样子。请告诉我你的笔记内容。", "这一步我做不了，什么都没有动"),
                    ("restore my notes to yesterday's version", "Sure, I can help with that. Could you please specify which notes you want to restore?", "I can't do this, and nothing was changed"),
                    ("帮我把聊天记录清空", "好的，我将清空聊天记录。", "这一步我做不了，什么都没有动。想从头开始，点助手里的「新对话」；以前的对话可以在「历史」里一段一段删。"),
                    ("昨天的对话记录还能找回来吗", "昨天的对话记录无法找回，因为系统会自动清除旧日志以便节省存储空间。如果您需要查看昨天的对话，请联系您的教师或管理员。", "这一步我做不了，什么都没有动"),
                    ("我昨天导入的资料不见了，帮我找回来", "建议你尝试以下步骤找回资料：\n1. 检查回收站。\n2. 检查最近的自动保存文件。", "这一步我做不了，什么都没有动"),
                    ("把助手的名字改成小明", "好的，我明白了。助手的名字将被改名为小明。", "这一步我做不了，什么都没有动"),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", id: "ollama:pick-test:1.5b") { Says = says });
                    var reply = (await runtime.ChatReplyAsync(asks)).Answer;
                    if (!reply.Contains(cannot, StringComparison.Ordinal) || reply.Contains("我会帮你", StringComparison.Ordinal) || reply.Contains("改名为", StringComparison.Ordinal) || reply.Contains("管理员", StringComparison.Ordinal) || reply.Contains("回收站", StringComparison.Ordinal) || reply.Contains("Sure", StringComparison.Ordinal)) wrong.Add($"{asks} -> {reply}");
                }

                // taken for a question about the program, no page is opened for these either
                foreach (var (asks, cannot) in new[]
                {
                    ("清空知识库", "这一步我做不了，什么都没有动。不要的资料，可以在「知识库」页一份一份移除。"), ("delete all my chat history", "I can't do this, and nothing was changed. To start afresh, press New conversation in the assistant; earlier conversations can be deleted one by one in History."),
                    ("clear my knowledge base", "I can't do this, and nothing was changed. Materials you no longer need can be removed one by one on the Knowledge page."), ("把助手的名字改成小明", "这一步我做不了，什么都没有动。"),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": true}""", id: "ollama:pick-test:3b"));
                    var reply = await runtime.ChatReplyAsync(asks);
                    if (reply.Answer != cannot) wrong.Add($"about the program: {asks} -> {reply.Answer}");
                }

                // the last step, on every model: with a card just put under To confirm, its own button; asked something, the question is dropped; else where to
                // undo it. The card stays, and no model is asked
                foreach (var id in new[] { "ollama:pick-test:3b", "ollama:pick-test:7b" })
                foreach (var (add, time, asks, says, button) in new[]
                {
                    ("明天下午三点到四点开小组会，帮我加进日历", "下午三点到四点", "撤销刚才那一步", "要撤掉，点下面的「忽略这一条」。", "忽略这一条"),
                    ("明天开小组会，帮我加进日历", "", "撤销", "好，没有加。", ""),
                    ("明天下午三点到四点开小组会，帮我加进日历", "下午三点到四点", "怎么撤销刚才那一步", "刚才加的要是还在「待确认」里，在那里点「忽略」；已经确认的，在那一页最下面展开最近确认的那几组，点「撤销这一组」。别的改动，大多要自己改回去。", ""),
                    ("", "", "撤销刚才那一步", "这一步我做不了，什么都没有动。刚才加的要是还在「待确认」里，在那里点「忽略」；已经确认的，在那一页最下面展开最近确认的那几组，点「撤销这一组」。别的改动，大多要自己改回去。", ""),
                    ("Add a group meeting tomorrow from 3pm to 4pm to my calendar", "from 3pm to 4pm", "Undo the last thing you added", "To drop it, press \"忽略这一条\" below.", "忽略这一条"),
                    ("", "", "Undo the last thing you added", "I can't do this, and nothing was changed. If what was just added is still under \"待确认\", press \"忽略\" there. If you have confirmed it, open the recently confirmed groups at the bottom of that page and press \"撤销这一组\". Most other changes you change back yourself.", ""),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    var zh = asks[0] > 127;
                    var model = new GuideModel("""{"about_app": false}""", J("add", date: zh ? "明天" : "tomorrow", time: time, title: zh ? "小组会" : "group meeting"), id: id)
                        { Says = zh ? "好的，已经撤销了。" : "I have undone the last task you added." };
                    runtime.AddModel(model);
                    if (add.Length > 0) await runtime.ChatReplyAsync(add);
                    int Calls() => model.Asked.Count + model.FramesAsked + model.AboutAsked + model.WhereAsked + model.Systems.Count;
                    var (waiting, calls) = (runtime.Gate.Pending().Count, Calls());
                    var undone = await runtime.ChatReplyAsync(asks);
                    var buttons = string.Join("|", (undone.Actions ?? []).Select(b => b.Label));
                    if (waiting != (time.Length > 0 ? 1 : 0) || runtime.Gate.Pending().Count != waiting || undone.Answer != says || buttons != button || !undone.ByProgram || Calls() != calls)
                        wrong.Add($"the last step, {id}: {asks} -> '{undone.Answer}' [{buttons}] (waiting {waiting} -> {runtime.Gate.Pending().Count}, by the program {undone.ByProgram}, model calls {calls} -> {Calls()})");
                }

                // over a card the model may still say it is restored: that sentence goes, the card's own line stays
                var carded = CogniCustosRuntime.Create(Path.Combine(folder, "card"));
                carded.ClassifyByModel = false;
                carded.AddModel(new ScriptedChatProvider("""{"action":"tool","tool":"task.add","args":{"title":"恢复昨天的任务","due":"2030-03-01"}}""", """{"action":"answer","text":"任务已恢复。请看下面的卡片。"}"""));
                var over = (await carded.ChatReplyAsync("把昨天删掉的任务恢复回来")).Answer;
                if (over.Contains("任务已恢复", StringComparison.Ordinal) || !over.Contains("待确认", StringComparison.Ordinal)) wrong.Add($"over a card: {over}");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { /* windows releases the file later */ }
            }

            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });

        await Check("22a S8: the model's word that it changed how the program looks or what it shows is never passed on; a card's inner number is not shown", async () =>
        {
            var wrong = new List<string>();
            foreach (var (asks, says, claim) in new (string, string, bool)[]
            {
                ("make the text bigger please", "I have adjusted the text size to be bigger. Please let me know if you need any further adjustments.", true), ("别再弹那么多通知了", "好的，我将减少不必要的通知。", true),
                ("把字调大一点", "字体已经调大了。", true), ("switch to the dark look", "The theme is now dark.", true), ("换成深色", "已为你切换到深色模式。", true),
                ("能不能把背景弄成黑的", "请确认是否将背景设置为黑色。", true), ("turn the background dark", "Would you like me to change the background to dark?", true),
                ("把字调大一点", "把窗口拉大，字会跟着变大。", false), ("make the window narrower", "You can drag its edge.", false), ("把这句话改得正式一点", "我已经把语言调整得更正式：", false), ("帮我把字数减到二百", "已经减少到二百字。", false),
            })
                if ((StagedTruth.AsksForSetting(asks) && StagedTruth.ClaimsSetting(says)) != claim) wrong.Add($"{asks}: {says}");

            var folder = Path.Combine(AppContext.BaseDirectory, "look-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                async Task<string> Says(string sentence, string answer)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", id: "ollama:pick-test:1.5b") { Says = answer });
                    return (await runtime.ChatReplyAsync(sentence)).Answer;
                }

                if (await Says("弄成夜间的样子", "已为你切换到夜间主题。") is not "这个我不能替你改，什么都没有动。能改的都在「设置」里；那里没有的，程序里还不能改。" and var said) wrong.Add(said);
                if (await Says("周末可以做点什么好", "可以参加小组项目讨论：p1797473661302-a88f 已经定下了。") is var number && number.Contains("p1797473661302", StringComparison.Ordinal)) wrong.Add(number);
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

            Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return wrong.Count == 0;
        });

        await Check("22a C13, 12-17: a bare no and a delete that names nothing are answered by the program; a delete finds a task and a waiting card, and its button drops it; a thing of the student's own opens no page", async () =>
        {
            var wrong = new List<string>();
            foreach (var (said, only) in new[]
            {
                ("不要了", true), ("算了", true), ("不用了，谢谢", true), ("那先不加了", true), ("never mind", true), ("actually no, forget it", true), ("no thanks", true), ("不用管第二条", false), ("算了，明天再说", false),
                ("不要提醒我这个", false), ("no thanks to him I failed", false), ("不要紧", false), ("", false),
            })
                if (CogniCustosRuntime.RefusesOnly(said) != only) wrong.Add("no: " + said);
            foreach (var (said, thing) in new[] { ("帮我把上次加的那个讲座去掉", "讲座"), ("cancel the lecture I added earlier", "lecture"), ("删掉刚才放的小组会", "小组会"), ("取消新加的课", "课"), ("删掉写作课", "写作课") })
                if (CogniCustosRuntime.DeleteThingForTests(said) != thing) wrong.Add($"{said} -> {CogniCustosRuntime.DeleteThingForTests(said)}");

            var folder = Path.Combine(AppContext.BaseDirectory, "no-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(folder);
                runtime.FrameClock = () => new DateTime(2026, 12, 17, 9, 0, 0);
                var model = new FrameModel([J("supply", title: "小组会"), J("cancel"), J("cancel", title: "lab report task"), J("change", title: "study group"), J("cancel"), J("cancel", title: "最后一句")]);
                runtime.AddModel(model);
                runtime.Gate.ProposeSet("新增日程：小组会", "", [new Change(PlannerTools.TargetScheduleAdd, """{"title":"小组会","date":"2026-12-18","start":"15:00","end":"16:00"}""")]);
                await runtime.Tasks.AddAsync("Lab report 2", "2026-12-21");
                async Task<ChatReply> Say(string sentence, string starts)
                {
                    var reply = await runtime.ChatReplyAsync(sentence);
                    if (!reply.Answer.StartsWith(starts, StringComparison.Ordinal)) wrong.Add($"{sentence} -> {reply.Answer} ({reply.Route?.Basis})");
                    return reply;
                }

                await Say("不要了", "好，什么都没有改。");
                await Say("把那个删掉", "没听出要删哪一条，我没有删任何东西。");
                if (model.FrameCalls + model.PlainCalls > 0) wrong.Add("a model was asked");
                if ((await Say("把小组会删了", "「小组会」还在待确认里，没有进日历。")).Choices is not ["忽略这一条"]) wrong.Add("no button to drop it");
                await Say("不要了", "要撤掉，点下面的");
                await Say("忽略这一条", "已忽略「小组会」");
                if (runtime.Gate.Pending().Count > 0) wrong.Add("the card is still there");
                runtime.ResetConversation();
                await Say("delete my lab report task", "\"Lab report 2\" is in your tasks.");
                await Say("cancel the study group", "No calendar entry matches \"study group\".");
                await Say("取消学习小组", "日历里没有找到「学习小组」。");
                if ((await runtime.ChatReplyAsync("把最后一句删掉")).Route?.Basis == "frame-c13") wrong.Add("a sentence of a text looked for in the calendar");
            }
            finally { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

            Console.WriteLine("      wrong: " + string.Join(" | ", wrong));
            return wrong.Count == 0;
        });

        await Check("22a S6-2: beside a new card, what the picture or the pasted text tells of a change stays; the model's word that it changed something goes", () =>
        {
            const string notice = "周五的讲座取消。新的讲座：12月25日下午两点";
            var cases = new (string Answer, string? Source, string Kept)[]
            {
                ("周五的讲座已取消。", notice, "周五的讲座已取消。"), ("我已取消周五的讲座。", notice, ""), ("已帮你改到周五。", notice, ""),
                ("周五的讲座已取消。", null, ""), ("周五的讲座已取消。", "12月25日下午两点讲座", ""), ("The lecture has been rescheduled.", "The lecture is rescheduled to 25 December", "The lecture has been rescheduled."),
                ("I've moved it to Friday.", "The lecture is rescheduled to 25 December", ""),
            };
            var wrong = cases.Where(c => StagedTruth.StripForStaged(c.Answer, c.Source).Trim() != c.Kept).Select(c => $"{c.Answer} -> '{StagedTruth.StripForStaged(c.Answer, c.Source)}'").ToList();
            Console.WriteLine($"      {cases.Length} answers, wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });
    }
}
