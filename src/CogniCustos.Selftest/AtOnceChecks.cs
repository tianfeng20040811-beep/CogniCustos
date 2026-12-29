using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>The user's rule of 12-24: a change the student asks for is written at once; one that only wonders, or is read from a mail, waits (the turns are in calendar-cases, AT01 on).</summary>
internal static partial class Program
{
    private static async Task AtOnceChecksAsync()
    {
        await Check("change at once (12-24): an order is one, also asked politely; hearsay, a question of one's own, a condition and a pasted text are none", () =>
        {
            string[] orders = ["把小组会改到周六下午三点", "小组会改到周六", "帮我把测验挪到周五可以吗", "能不能把小组会改到周六？", "如果可以的话，把小组会改到周六", "对进度那个改成三点了", "主要是把小组会改到周六",
                "move the group meeting to Saturday 3 pm", "can you move my dentist to Friday?", "please push it back an hour", "if possible, move the meeting to 4 pm"];
            string[] none = ["听说小组会改到周六了", "小组会是不是改到周六了", "要不要把小组会改到周六", "小组会可能要改到周六", "如果下雨就把羽毛球改到周日", "should I move the meeting to Friday?", "I heard the quiz moved to Friday",
                "if it rains move badminton to Sunday", "maybe the quiz goes to Friday", "【通知】\n测验改到周五上午十点\n地点 DK1"];
            var wrong = orders.Where(s => !CogniCustosRuntime.OrdersChange(s)).Select(s => "no order: " + s).Concat(none.Where(CogniCustosRuntime.OrdersChange).Select(s => "an order: " + s)).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("change at once (12-24): the words that take it back are read in both languages; another day, an hour later and a question how are none", () =>
        {
            string[] back = ["撤销", "撤销刚才那一步", "改回去", "改回来吧", "还是原来的时间吧", "改错了，改回去", "不改了", "算了，不改了", "还原", "undo", "undo that", "put it back", "change it back to what it was", "move it back please", "leave it as it was", "go back to the old time", "keep the original time"];
            string[] none = ["把小组会改回周三", "改回下午三点", "怎么撤销", "算了", "原来如此", "原来是周六啊", "move it back an hour", "put it back to Friday", "leave it", "go back", "keep it"];
            var wrong = back.Where(s => !CogniCustosRuntime.AsksForOldTime(s)).Select(s => "not read: " + s)
                .Concat(none.Where(s => CogniCustosRuntime.AsksForOldTime(s) && !StagedTruth.AsksTheWay(s)).Select(s => "read: " + s)).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("change at once (12-24): the program's own sentence, copied by a model that changed nothing, is taken out", () =>
        {
            string[] copied = ["已改好：「小组会」现在是 12月12日 周六 15:00–16:30（原来是 12月10日 周四 19:00–20:30）。", "已改好：「交报告」的截止现在是 12月16日 周三（原来是 12月14日 周一）。", "已改好，小组会现在是周六下午三点。",
                "Done: \"Group meeting\" is now on Sat 12 Dec, 15:00–16:30 (it was Thu 10 Dec, 19:00–20:30).", "Done: \"Essay\" is now due Wed 16 Dec (it was Mon 14 Dec).", "Done: the group meeting is now on Saturday."];
            string[] fine = ["改好的初稿放在桌面就行。", "老师已改好上周的作业。", "The meeting is now on Zoom.", "The essay is due on Wednesday."];
            var wrong = copied.Where(s => StagedTruth.StripForStaged(s).Length > 0).Select(s => "stays: " + s).Concat(fine.Where(s => StagedTruth.StripForStaged(s) != s).Select(s => "taken out: " + s)).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("change at once (12-24): one line on a picture is not the student's own word: it changes nothing before 「确认」; the student's sentence after it does", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "at-once-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                foreach (var (words, line, own) in new[] { ("帮我改一下", "小组会改到周六下午三点", "把小组会改到周日"), ("", "小组会改到周六下午三点", "把小组会改到周日"), ("please update my calendar", "Group meeting moved to Saturday 3 pm", "move the group meeting to Sunday") })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);   // a Thursday
                    var title = own[0] < 0x80 ? "Group meeting" : "小组会";
                    await rt.Schedule.AddAsync("2026-12-25", "10:00", "11:00", title, null);
                    rt.AddModel(new FrameModel([J("change", date: own[0] < 0x80 ? "Saturday" : "周六", time: own[0] < 0x80 ? "3 pm" : "下午三点", title: title), J("change", title: title)]));
                    async Task<string> Now() => string.Join(", ", (await rt.Schedule.ListRangeAsync("2026-12-01", "2027-01-31")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title}"));
                    var answer = (await rt.ChatReplyWithImageAsync(words, new ImageReading(ImageReadOutcome.Read, line, false, "m", 1))).Answer;
                    if (await Now() != $"2026-12-25 10:00-11:00 {title}") problems.Add($"after the picture '{words}': {await Now()} — {answer}");
                    Console.WriteLine($"      '{words}' with '{line}': {rt.Gate.Pending().Count} waiting; {answer.ReplaceLineEndings(" / ")}");
                    foreach (var card in rt.Gate.Pending().ToList()) rt.Gate.Reject(card.Id);
                    answer = (await rt.ChatReplyAsync(own)).Answer;
                    if (await Now() != $"2026-12-27 10:00-11:00 {title}") problems.Add($"after '{own}': {await Now()} — {answer}");
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("asked where it moved (12-24, real models): \"小组会改到什么时候了\", \"when is it now\" are told from the calendar and To confirm, no model asked, no card made", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "moved-where-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                foreach (var zh in new[] { true, false })
                {
                    var title = zh ? "小组会" : "Group meeting";
                    async Task<(CogniCustosRuntime Rt, FrameModel Model)> New(bool inCalendar)
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                        if (inCalendar) await rt.Schedule.AddAsync("2026-12-25", "10:00", "11:00", title, null);
                        // like it, but not it: the calendar with the sample entries on the real models
                        await rt.Schedule.AddAsync("2026-12-30", "14:00", "16:00", zh ? "小组项目讨论" : "Group project meeting", null);
                        await rt.Tasks.AddAsync(zh ? "写小组项目大纲" : "Group outline before the meeting", "2026-12-29");
                        // what the 3B read in the first of these: one more entry
                        var model = new FrameModel(J("add", date: zh ? "周日" : "Sunday", time: "15:00", title: title), J("add", date: zh ? "周日" : "Sunday", time: "15:00", title: title));
                        rt.AddModel(model);
                        return (rt, model);
                    }

                    async Task Ask(CogniCustosRuntime rt, FrameModel model, string said, int waiting, params string[] told)
                    {
                        var (frames, plain) = (model.FrameCalls, model.PlainCalls);
                        var answer = (await rt.ChatReplyAsync(said)).Answer.ReplaceLineEndings(" / ");
                        if (told.Any(t => !answer.Contains(t, StringComparison.Ordinal)) || answer.Contains("对得上的有", StringComparison.Ordinal) || answer.Contains("entries match", StringComparison.Ordinal) || rt.Gate.Pending().Count != waiting || model.FrameCalls + model.PlainCalls != frames + plain)
                            problems.Add($"{said}: {answer} ({rt.Gate.Pending().Count} waiting, {model.FrameCalls - frames} frames, {model.PlainCalls - plain} plain)");
                    }

                    foreach (var said in zh ? ["小组会改到什么时候了", "小组会挪到几点了？", "请问小组会改成哪天了", "刚才把小组会改到哪天了", "老师把小组会改到几号了来着", "小组会现在是几点？", "小组会现在是什么时候", "我们的小组会被推迟到哪天了呀", "小组会会改到什么时候"]
                                 : new[] { "When is the group meeting now?", "what day was the group meeting moved to?", "when did I move the group meeting to", "What time did the group meeting move to?", "where did you move the group meeting?", "When has our group meeting been changed to?" })
                    {
                        var (rt, model) = await New(true);
                        await Ask(rt, model, said, 0, zh ? "12月25日 周五 10:00–11:00 小组会" : "Fri 25 Dec, 10:00–11:00 Group meeting");
                    }

                    // a mail wants to move it: both days are told, on either day, and by its name
                    var (mail, silent) = await New(true);
                    var id = (await mail.Schedule.ListRangeAsync("2026-12-25", "2026-12-25"))[0].Id;
                    mail.Gate.Propose("change " + title, "a mail", PlannerTools.TargetScheduleUpdate, $$"""{"id":{{id}},"date":"2026-12-31","start":"11:00","end":"12:00","title":"{{title}}"}""");
                    var note = zh ? "（待确认里有一条要把它改到 12月31日 周四 11:00–12:00，确认后才改）" : "(under To confirm there is a change to Thu 31 Dec, 11:00–12:00; it moves only after you confirm)";
                    await Ask(mail, silent, zh ? "小组会是什么时候？" : "When is the group meeting?", 1, zh ? "12月25日 周五 10:00–11:00 小组会" : "Fri 25 Dec, 10:00–11:00 Group meeting", note);
                    await Ask(mail, silent, zh ? "周五有什么安排" : "What do I have on Friday?", 1, "10:00–11:00", note);
                    await Ask(mail, silent, zh ? "我31号有什么安排" : "What do I have on 31 December?", 1, zh ? "小组会 改到 12月31日 周四 11:00–12:00" : "Group meeting, to move to Thu 31 Dec, 11:00–12:00");

                    // only under To confirm
                    var (card, quiet) = await New(false);
                    card.Gate.Propose(title, "said", PlannerTools.TargetScheduleAdd, $$"""{"date":"2026-12-27","start":"15:00","end":"16:00","title":"{{title}}"}""");
                    await Ask(card, quiet, zh ? "小组会改到什么时候了" : "When is the group meeting now?", 1, zh ? "12月27日 周日 15:00–16:00 小组会（还在待确认里，确认后才算）" : "Sun 27 Dec, 15:00–16:00 Group meeting (still under To confirm");
                }

                // no such question: nothing is told of the calendar's entry as if it had been asked
                foreach (var said in new[] { "帮我把小组会改到哪天比较好", "把小组会改到什么时候好？", "现在是几点" })
                {
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    await rt.Schedule.AddAsync("2026-12-25", "10:00", "11:00", "小组会", null);
                    rt.AddModel(new FrameModel(J("chat")));
                    if ((await rt.ChatReplyAsync(said)).Answer is var answer && answer.StartsWith("是这一条", StringComparison.Ordinal)) problems.Add($"{said}: {answer}");
                }
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("a bare yes (12-24, the 7B asked \"What should I call it?\"): while a card waits it is told that the card's button writes it, no model asked; with none it goes on as before", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "bare-yes-" + Guid.NewGuid().ToString("N")[..6]);
            var problems = new List<string>();
            try
            {
                foreach (var (first, date, title, yes) in new (string, string, string, string[])[]
                         {
                             ("周五下午三点到四点小组会，帮我加到日历", "周五", "小组会", ["好的", "好，就这样", "可以的", "嗯嗯", "没问题！"]),
                             ("Add a group meeting on Friday from 3 pm to 4 pm", "Friday", "group meeting", ["yes", "Yes, please", "ok sure", "sounds good", "That's right."]),
                         })
                    foreach (var said in yes)
                    {
                        var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        rt.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                        var model = new FrameModel(J("add", date: date, time: first[0] < 0x80 ? "3 pm" : "下午三点", title: title), J("pick"));
                        rt.AddModel(model);
                        await rt.ChatReplyAsync(first);
                        var (cards, calls) = (rt.Gate.Pending().Count, model.FrameCalls + model.PlainCalls);
                        var answer = (await rt.ChatReplyAsync(said)).Answer;
                        if (cards != 1 || rt.Gate.Pending().Count != 1 || model.FrameCalls + model.PlainCalls != calls || !(answer.Contains("还在等你确认") || answer.Contains("Still waiting: click")))
                            problems.Add($"{said}: {answer} ({cards} then {rt.Gate.Pending().Count} waiting, {model.FrameCalls + model.PlainCalls - calls} calls)");
                    }
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }
}
