using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>W15 (real window, 12-24): "记一条笔记：…" is written into the notes of the Today page by the program, whatever model runs.</summary>
internal static partial class Program
{
    private static async Task NoteAskedChecks()
    {
        await Check("note asked (W15): what is a note, and its words", () =>
        {
            (string Said, string Text)[] notes =
            [
                ("记一条笔记：图书馆二楼的插座最多", "图书馆二楼的插座最多"), ("帮我记个笔记，期末考占 40%", "期末考占 40%"), ("记一条笔记图书馆二楼的插座最多", "图书馆二楼的插座最多"),
                ("能不能帮我记一条笔记：老师说小测可以带计算器？", "老师说小测可以带计算器"), ("麻烦你在笔记里写一下：Ali 的学号尾数是 88", "Ali 的学号尾数是 88"),
                ("把打印店在一楼记到笔记里", "打印店在一楼"), ("写进笔记：第三章的公式要背", "第三章的公式要背"), ("图书馆二楼的插座最多，帮我记个笔记", "图书馆二楼的插座最多"),
                ("笔记：死锁有四个必要条件", "死锁有四个必要条件"), ("帮我记一下：图书馆二楼的插座最多", "图书馆二楼的插座最多"), ("记一下，实验室的门禁密码是 4711", "实验室的门禁密码是 4711"), ("记在备忘录里：打印店周末不开门", "打印店周末不开门"),
                ("打印店在图书馆一楼，帮我记下来", "打印店在图书馆一楼"), ("帮我记住：期末考占 40%", "期末考占 40%"), ("记一条笔记：图书馆晚上十点关门", "图书馆晚上十点关门"),
                ("记一条笔记：总结第三章的公式", "总结第三章的公式"), ("记一条笔记：老师问为什么会死锁", "老师问为什么会死锁"), ("帮我记一条笔记：\n- 插座在二楼\n- 打印店在一楼", "- 插座在二楼\n- 打印店在一楼"),
                ("Take a note: the second floor of the library has the most sockets.", "the second floor of the library has the most sockets."),
                ("Can you take a quick note: the lab printer is on level 2?", "the lab printer is on level 2"), ("make a note that the quiz allows a calculator", "the quiz allows a calculator"),
                ("Make a note to ask Ali for the slides", "ask Ali for the slides"), ("please note down: the wifi name is StudyNet", "the wifi name is StudyNet"),
                ("add this to my notes: the print shop is on the first floor", "the print shop is on the first floor"), ("Add the print shop is on level 1 to my notes, please", "the print shop is on level 1"),
                ("write down that the library closes at 10 pm", "the library closes at 10 pm"), ("remember that the final counts 40 percent", "the final counts 40 percent"),
                ("remember that the lab printer is on level 2", "the lab printer is on level 2"), ("帮我记一下：实验室在三楼", "实验室在三楼"), ("Take a note: this printer only takes A4", "this printer only takes A4"),
                ("笔记加一条，图书馆周末要预约座位", "图书馆周末要预约座位"), ("这个要记下来：打印店在一楼", "打印店在一楼"), ("给我记着，打印店只收现金，插座在二楼", "打印店只收现金，插座在二楼"),
                ("帮忙记一笔：小组的共享文件夹叫 G15", "小组的共享文件夹叫 G15"), ("记一下哈，李老师的办公室在 B 座 305", "李老师的办公室在 B 座 305"), ("我想记个笔记，图书馆的安静区在四楼", "图书馆的安静区在四楼"),
                ("new note: ask for the marking rubric", "ask for the marking rubric"), ("I want you to note that the campus bus is free", "the campus bus is free"), ("The print shop only takes cash. Put that in my notes.", "The print shop only takes cash"),
                ("make a note about the parking: it is free after six", "the parking: it is free after six"), ("Catatkan dalam nota: bilik B305 tiada projektor", "bilik B305 tiada projektor"),
                ("先记着：答辩评分最看重演示", "答辩评分最看重演示"), ("帮我记：教务处中午不办公", "教务处中午不办公"), ("Take this down: the projector remote is in the drawer", "the projector remote is in the drawer"),
                ("remember this: the cafe has free wifi", "the cafe has free wifi"), ("the scanner is free, note that down please", "the scanner is free"),
                ("Note to self: the red folder has the old papers", "the red folder has the old papers"), ("The print shop is on level 1, please write that down", "The print shop is on level 1"),
                ("take a note, the lab code is 4711, thanks", "the lab code is 4711"), ("Tolong catat: soket paling banyak di tingkat dua", "soket paling banyak di tingkat dua"),
                ("记一条笔记", ""), ("帮我记个笔记吧", ""), ("Take a note, please", ""), ("记一条笔记：", ""), ("Take a note:", ""),
            ];
            string[] others =
            [
                // to do or to go to: the plans, which ask for the day
                "帮我记一下：买牛奶", "帮我记一下小组会", "帮我记一件事", "帮我记一下交报告", "记一下，我有个讲座", "帮我记一下我要去图书馆", "提醒我带学生证", "记得带电脑", "别忘了买牛奶",
                "write down: buy milk", "remember to buy milk", "remind me to call Ali", "remember the group meeting", "I have a meeting, write that down",
                // for the assistant to make, or about what was said before
                "帮我做个笔记，总结第三章", "帮我整理第三章的笔记", "把第三章做成笔记", "把这个记到笔记里", "把刚才的回答写进笔记", "记一条笔记，关于死锁", "记笔记的方法有哪些", "怎么记笔记", "帮我记一下我不去小组会了", "我想记笔记", "我要记一下明天的作业", "记一笔账", "can you note that down?", "你能记笔记吗", "我的笔记在哪里",
                "推荐一个记笔记软件", "写一条通知，说图书馆二楼的插座最多", "帮我写个请假条", "take notes on chapter 3", "make notes about deadlock", "add this to my notes", "put your answer in my notes", "make a note of this", "记一条笔记：这个", "take a note: the above", "帮我记一下，实验课在三楼",
                "how do I take notes", "where are my notes", "can you take notes?", "write a note to my lecturer saying I am sick", "note down the main points of chapter 3", "do you remember that chapter",
                "笔记：死锁的四个条件是什么", "Note: which floor has the most sockets?", "Please note that the lab is closed", "把我笔记里交报告那条删掉", "删掉笔记里的第一条", "改一下我的笔记",
                // guidance for the assistant, talk, and two things in one sentence
                "记住，以后用中文回答我", "你要记住回答要短", "Remember that I prefer short answers from you", "都记住了，谢谢", "我记下了", "记住了", "ok noted", "all noted, thanks",
                "记一条笔记：插座在二楼，然后总结一下第三章", "take a note: sockets on level 2, and then summarise chapter 3", "图书馆二楼的插座最多", "",
                "老师记下来的名单在哪", "记录：图在另一个文件夹里，没有另做", "Note that I'm a beginner. Can you explain deadlock?",
            ];
            var problems = new List<string>();
            foreach (var (said, text) in notes)
                if (NoteAsked.Read(said)?.Text != text) problems.Add($"{said} -> {NoteAsked.Read(said)?.Text ?? "no note"}");
            foreach (var said in others)
                if (NoteAsked.Read(said) is { } wrong) problems.Add($"no note: {said} -> {wrong.Text}");
            foreach (var secret in new[] { "我的银行卡号是 4111 1111 1111 1111", "my card is 4111-1111-1111-1111", "IC no 000101-07-0000", "实验室的门禁密码是 4711", "我的门户密码是 abcd1234", "我室友张三的身份证后六位是一九九八零三", "我的取款密码是六个八", "my portal password is abcd1234", "my pin is one two three four", "passport number A1234567" })
                if (!NoteAsked.HoldsSecret(secret)) problems.Add("written though secret: " + secret);
            foreach (var plain in new[] { "考试要带身份证，坐第 3 排", "图书馆的密码每学期换", "Ali 的电话是 012-345 6789", "Ali 的学号是 123456", "the password policy changed", "bring your passport", "图书馆二楼的插座最多" })
                if (NoteAsked.HoldsSecret(plain)) problems.Add("no secret: " + plain);
            foreach (var p in problems) Console.WriteLine("      " + p.Replace("\n", "⏎"));
            return Task.FromResult(problems.Count == 0);
        });

        await Check("note asked (W15): written at the end of the notes in the student's words, no model asked; a day to come still goes to the calendar", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "noteasked-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 8, 9, 0, 0);
                var store = (SandboxStore)rt.Sandbox;
                var model = new FrameModel(J("add", title: "带学生证", date: "下周一"));
                rt.AddModel(model);
                var problems = new List<string>();
                string Notes() => store.Latest("notes")?.Text ?? string.Empty;
                async Task<ChatReply> Say(string said, string answer, string notes)
                {
                    var r = await rt.ChatReplyAsync(said);
                    if (!r.Answer.Contains(answer, StringComparison.Ordinal)) problems.Add($"{said} -> {r.Answer}");
                    if (Notes() != notes) problems.Add($"{said}: the notes are {Notes()}");
                    return r;
                }

                await store.EditSectionAsync("notes", "周五前交实验报告\r\n带 U 盘");
                await store.WriteSectionAsync("notes", "- AI 写的一条");
                const string before = "周五前交实验报告\n带 U 盘\n\n- AI 写的一条", one = "图书馆二楼的插座最多", two = "The lab printer is on level 2";
                var first = await Say("记一条笔记：" + one, "记在今天页的笔记里了：" + one, before + "\n\n" + one);
                if (first is not { ByProgram: true, Actions: null or { Count: 0 } }) problems.Add("not the program's own answer");
                if (store.Latest("notes") is not { Kind: "user-edit", Status: "unverified" }) problems.Add("the AI's unchecked line was vouched for");
                if (!store.StudentLines("notes").Contains(one)) problems.Add("the note is not the student's");
                await Say("帮我记个笔记，" + one, "已经有这一条", before + "\n\n" + one);
                await Say("记一条笔记", "要记什么", before + "\n\n" + one);
                await Say("Take a note: " + two, "Written in the notes on the Today page: " + two, before + "\n\n" + one + "\n\n" + two);
                if (model.FrameCalls + model.PlainCalls > 0) problems.Add("a model was asked");
                // a day to come: the calendar, as before, and nothing in the notes
                await Say("帮我记一下：下周一带学生证", "带学生证", before + "\n\n" + one + "\n\n" + two);
                if (Notes().Contains("带学生证", StringComparison.Ordinal)) problems.Add("a sentence with a day did not go to the calendar");   // 12-26: the program reads it itself, no model is asked
                const string three = "the library closes at 10 pm";
                await Say("write down that " + three, three, before + "\n\n" + one + "\n\n" + two + "\n\n" + three);
                await store.EditSectionAsync("notes", before + "\n\n" + one + "\n\n" + two);
                await Say("帮我记一下：我的门户密码是 abcd1234", "没有加密，所以没有写进去", before + "\n\n" + one + "\n\n" + two);
                await Say("帮我记一下：昨天的重点是第三章", "记在今天页的笔记里了：昨天的重点是第三章", before + "\n\n" + one + "\n\n" + two + "\n\n昨天的重点是第三章");
                await store.EditSectionAsync("notes", before + "\n\n" + one + "\n\n" + two);
                await Say("记一条笔记：今天下午三点开组会", "", before + "\n\n" + one + "\n\n" + two);
                // the AI writes again: every note of the student's stays
                await store.WriteSectionAsync("notes", "- AI 又写了一条");
                if (Notes() is var kept && !(kept.Contains(one, StringComparison.Ordinal) && kept.Contains(two, StringComparison.Ordinal) && kept.Contains("带 U 盘", StringComparison.Ordinal)))
                    problems.Add("a note of the student's was lost: " + kept);

                foreach (var p in problems) Console.WriteLine("      " + p.Replace("\n", "⏎"));
                return problems.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("note asked (W15): a note asked for while the program waits for a day is written, and the question stays", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "notewait-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 8, 9, 0, 0);
                var store = (SandboxStore)rt.Sandbox;
                rt.AddModel(new FrameModel(J("add", title: "小组会"), J("supply", date: "周五"), J("chat")));
                var asked = await rt.ChatReplyAsync("帮我加个小组会");
                var noted = await rt.ChatReplyAsync("记一条笔记：打印店在一楼");
                var day = await rt.ChatReplyAsync("周五");
                var ok = asked.Answer.Contains("哪一天", StringComparison.Ordinal) && noted.Answer.Contains("记在今天页的笔记里了", StringComparison.Ordinal)
                         && store.Latest("notes")?.Text == "打印店在一楼" && day.Answer.Contains("小组会", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      {asked.Answer} / {noted.Answer} / {day.Answer} / {store.Latest("notes")?.Text}");
                return ok;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
