using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>Line F's rulings of 12-10 on the picture path (22a): one record per press, the read-back of a past item, one promise pattern.</summary>
internal static partial class Program
{
    private static async Task LineFRulingChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        const string timetable = "Week 12 timetable (14 - 18 December 2026)\nDay Time Course Venue\nMon 14 Dec 09:00-10:00 ABC101 Lecture DK1\n"
                                 + "Wed 16 Dec 14:00-16:00 ABC123 Lab Lab 3\nFri 18 Dec 10:00-11:00 ABC205 Tutorial BT2";

        await Check("line F ruling (22a, 12-10): one press of a listed item, typed as its label or pressed, makes exactly one request record, as a button", async () =>
        {
            var folder = Own("lf1");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                var store = (SandboxStore)rt.Sandbox;
                var listed = await rt.ChatReplyWithImageAsync("帮我加进日历", new ImageReading(ImageReadOutcome.Read, timetable, false, "test-vl", 10));
                var second = listed.Actions!.First(a => a.Label.Contains("ABC123 Lab"));
                var before = store.RequestCount();
                await rt.ChatReplyAsync(second.Label, null);    // the label comes back as the next message
                var afterTyped = store.RequestCount();
                var again = await rt.ChatReplyWithImageAsync("帮我加进日历", new ImageReading(ImageReadOutcome.Read, timetable, false, "test-vl", 10));
                var third = again.Actions!.First(a => a.Label.Contains("ABC205"));
                var before2 = store.RequestCount();
                await rt.ChatChoiceAsync(third.Id, third.Label);   // the window's press
                var afterPressed = store.RequestCount();
                var last = store.Requests(1).First();
                Console.WriteLine($"      typed label +{afterTyped - before}, pressed +{afterPressed - before2}, last '{last.Question}' {last.Model}");
                return afterTyped - before == 1 && afterPressed - before2 == 1 && last.Model == "program:button" && last.Question == third.Label;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("line F ruling (22a S1, 12-10): a passed item added anyway says 放进待确认 only with the proposal waiting in the gate", async () =>
        {
            var folder = Own("lf2");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.FrameClock = () => new DateTime(2026, 12, 15, 9, 0, 0);   // 12-14 has passed
                var listed = await rt.ChatReplyWithImageAsync("帮我加进日历", new ImageReading(ImageReadOutcome.Read, timetable, false, "test-vl", 10));
                var past = listed.Actions!.First(a => a.Label.Contains("ABC101"));
                var asked = await rt.ChatChoiceAsync(past.Id, past.Label);
                var anyway = asked.Actions?.FirstOrDefault(a => a.Id.Contains("pastpick"));
                var added = anyway is null ? null : await rt.ChatChoiceAsync(anyway.Id, anyway.Label);
                var waiting = rt.Gate.Pending().Where(p => p.Target == PlannerTools.TargetScheduleAdd).ToList();
                Console.WriteLine($"      past label '{past.Label}'; asked '{asked.Answer}'; added '{added?.Answer}'; waiting {waiting.Count}");
                return past.Label.Contains("已过去") && asked.Answer.Contains("已经过去") && added is not null
                       && added.Answer.Contains("已放进待确认") && waiting.Count == 1 && waiting[0].Title.Contains("ABC101");
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("line F ruling (22a G5, 12-10): a chat bubble the built-in reader wrapped keeps its room: Quiz 2 at DK1, the presentation in Room 108", () =>
        {
            // the built-in reader's lines for p5 (12-10): the bubble's sentence runs over two lines, the time and room on the second
            const string read = "9:41 5G 87%\nABC123 Class Group\nDr Lim\nReminder: Quiz 2 will be on Tue 15 Dec,\n10am at DK1. Bring your calculator.\n21:03\n"
                                + "Dr Lim\nAlso the group presentation is on\nFri 18 Dec, 2-4pm, Room 108.\n21:04\nNoted, thanks Dr.\n21:10";
            var all = ImageEvents.Find(read, new DateTime(2026, 12, 10)).All;
            Console.WriteLine($"      [{string.Join(" | ", all.Select(c => $"{c.Title} {c.Date:MM-dd} {c.Start}-{c.End} @{c.Place}"))}]");
            return Task.FromResult(all.Count == 2 && all[0].Title.EndsWith("Quiz 2") && all[0].Place == "DK1" && all[0].Start == "10:00"
                                   && all[1].Title.EndsWith("group presentation") && all[1].Place == "Room 108" && all[1].Start == "14:00");
        });

        await Check("22a G5 (12-17, line A): a room at the end of the date line is the place, and the title line above still gives the title ('ABC221 Lab test' over '…, Lab 2')", () =>
        {
            // Place null: not checked here
            (string Text, string Title, string? Place)[] cases =
            [
                ("ABC221 Lab test\nThu 17 Dec 2026, 9:00am-10:00am, Lab 2", "ABC221 Lab test", "Lab 2"),
                ("ABC221 Lab test\nThu 17 Dec 2026, 9:00am-10:00am at Lab 2", "ABC221 Lab test", "Lab 2"),
                ("ABC221 Lab test\nThu 17 Dec 2026, 9:00am-10:00am\nLab 2", "ABC221 Lab test", null),
                ("ABC123 group discussion\nFriday, 18 December 2026, 3:00pm, Room 108", "ABC123 group discussion", "Room 108"),
                ("Week 12 timetable\nWed 16 Dec 2026 14:00-16:00 ABC123 Lab Lab 3", "ABC123 Lab", "Lab 3"),
                ("Mon 14 Dec 2026 09:00-10:00 ABC101 Lecture DK1", "ABC101 Lecture", "DK1"),
            ];
            var wrong = new List<string>();
            foreach (var (text, title, place) in cases)
            {
                var all = ImageEvents.Find(text, new DateTime(2026, 12, 10)).All;
                if (all.Count != 1 || all[0].Title != title || place is not null && all[0].Place != place)
                    wrong.Add($"{text.Replace("\n", " / ")} -> [{string.Join(" | ", all.Select(c => c.Title + " @" + c.Place))}]");
            }

            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("line F ruling (22a P3, 12-10): words that name nothing (嗯好, 好的加吧, ok) do not take the model's pick; words that name something do", () =>
        {
            string[] nothing = ["嗯好", "好的，加吧", "ok", "嗯", "行", "好"];
            string[] something = ["小组展示那个", "不都要", "Quiz 那个", "要实验课"];
            var wrong = nothing.Where(w => !CogniCustosRuntime.NamesNothingForTests(w)).Concat(something.Where(CogniCustosRuntime.NamesNothingForTests)).ToList();
            Console.WriteLine($"      wrong [{string.Join(" | ", wrong)}]");
            return Task.FromResult(wrong.Count == 0);
        });

        // FB-08 follow-up (Fable 12-16, 待定 477–486): frame-46 rows 25 and 40. Words first, then the turns, with scripted frames
        await Check("FB-08 follow-up (Fable 12-16): '还有这个', '这个也加上', 'and this one too' name nothing, '还有展示那个' and '另外那个小测' name one; another kind of thing is two kinds that share none", () =>
        {
            string[] nothing = ["还有这个", "这个也加上", "and this one too", "嗯好", "是的", "加吧", "yes"];
            string[] something = ["还有展示那个", "另外那个小测", "不都要", "还有 Quiz 2", "and the quiz too"];
            var wrong = nothing.Where(w => !CogniCustosRuntime.NamesNothingForTests(w)).Concat(something.Where(CogniCustosRuntime.NamesNothingForTests)).ToList();
            (string Said, string Title, bool Other)[] kinds =
            [
                ("小组展示", "ABC123 Week 12 online class", true), ("考试", "ABC123 Week 12 online class", true),
                ("group meeting", "ABC123 Quiz 2", true), ("作业", "ABC123 讲座", true),
                ("这节课", "ABC123 Week 12 online class", false), ("讲座", "ABC123 网课", false), ("考试", "ABC221 Lab test", false),
                ("报告", "ABC221 Assignment 2", false), ("presentation", "ABC123 Group presentation", false),
                // a side that shows no kind: put under To confirm as before
                ("活动", "ABC123 Week 12 online class", false), ("小组展示", "XYZ110 field trip", false), ("talk", "ABC123 Quiz 2", false),
                // 下课, 课后 are no class
                ("下课以后", "ABC123 Quiz 2", false),
            ];
            var kindWrong = kinds.Where(k => CogniCustosRuntime.OtherKindForTests(k.Said, k.Title) != k.Other).Select(k => $"{k.Said} / {k.Title}").ToList();
            Console.WriteLine($"      words wrong [{string.Join(" | ", wrong)}]; kinds wrong [{string.Join(" | ", kindWrong)}]");
            return Task.FromResult(wrong.Count == 0 && kindWrong.Count == 0);
        });

        const string fb08Cases = """
            fixture b1
            ABC123 Week 12 online class
            Fri 25 Dec 2026, 5:30pm-7:00pm

            fixture b2
            ABC221 Lab test
            Thu 17 Dec 2026, 9:00am-10:00am
            Lab 2

            fixture b3
            ABC123 Quiz 2: Tue 22 Dec 2026, 10:00am-11:00am, DK1
            ABC123 Group presentation: Wed 23 Dec 2026, 2:00pm-4:00pm, Room 108

            ## B01 one online class, 「帮我把小组展示加进日历」: T8 with its two buttons, no card; 「是的」 puts that one under To confirm
            picture b1
            frame add title=小组展示
            > 帮我把小组展示加进日历
            = code T8
            = says 只认出一条：12月25日 周五 17:30–19:00 ABC123 Week 12 online class。你说的是「小组展示」。加这一条吗？
            = buttons 是，加这一条 | 不加
            = staged 0
            > 是的
            = card ABC123 Week 12 online class | 2026-12-25 | 17:30 | 19:00
            = staged 1

            ## B02 the same class, 「帮我把这节课加进日历」: the same kind, put under To confirm
            picture b1
            frame add title=这节课
            > 帮我把这节课加进日历
            = not-says 只认出一条
            = card ABC123 Week 12 online class | 2026-12-25 | 17:30 | 19:00
            = staged 1

            ## B02a the same class, 「把这个讲座加进日历」: 讲座 is a class too, put under To confirm
            picture b1
            frame add title=讲座
            > 把这个讲座加进日历
            = not-says 只认出一条
            = card ABC123 Week 12 online class | 2026-12-25 | 17:30 | 19:00
            = staged 1

            ## B03 a lab test, 「考试帮我记到日历里」: one kind the same (考), put under To confirm
            picture b2
            frame add title=考试
            > 考试帮我记到日历里
            = card ABC221 Lab test | 2026-12-17 | 09:00 | 10:00
            = staged 1

            ## B04 「小组展示」 with no frame (the model failed): put under To confirm as before
            picture b1
            frame fail
            > 帮我把小组展示加进日历
            = not-says 只认出一条
            = staged 1

            ## B05 T8, then 不加 pressed: T16, nothing
            picture b1
            frame add title=小组展示
            > 帮我把小组展示加进日历
            = code T8
            > !press no
            = code T16
            = staged 0

            ## B06 two items, only the model named one (「要上台讲的那个」): T35; 「好」 puts that one under To confirm
            picture b3
            frame add which=2
            > 帮我把要上台讲的那个加进日历
            = says 没完全对上。你说的是「ABC123 Group presentation 12月23日 周三」吗？
            = staged 0
            > 好
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = no-card 2026-12-22
            = staged 1

            ## B06b the words speak of the whole picture and the model named one item: the buttons, no "没完全对上" (12-24, 3B, 3 of 18 pictures)
            picture b3
            frame add which=2
            > 把这张图里的安排加进日历
            = code T7
            = not-says 没完全对上
            = staged 0

            ## B06c the same in other words
            picture b3
            frame add which=1
            > 帮我把截图里的内容都放到日历里吧
            = not-says 没完全对上

            ## B06d the same in English
            picture b3
            frame add which=1
            > Add the events in this picture to my calendar
            = not-says 没完全对上
            = not-says did not quite match
            = staged 0

            ## B07 T35, then a remark that picks nothing: the talk goes on and the list is not put in front of the student once more (12-29); nothing is added
            picture b3
            frame add which=2
            > 帮我把要上台讲的那个加进日历
            = staged 0
            > 我再想想
            = not-says 没听出
            = staged 0
            > 嗯好
            = staged 0

            ## B08 one card from another picture, then two items and 「还有这个」 (frame-46 row 40): the model's which is not taken, T7
            picture b1
            frame add
            > 加一下
            = staged 1
            picture b3
            frame add which=1
            > 还有这个
            = code T7
            = buttons ABC123 Quiz 2 | ABC123 Group presentation | 都加（2） | 不加
            = no-card 2026-12-22
            = no-card 2026-12-23
            = staged 1

            ## B09 English: "add the group presentation" with one online class: T8 in English; "yes" puts it under To confirm
            picture b1
            frame add title=group presentation
            > add the group presentation to my calendar
            = code T8
            = says Only one item was found: Fri 25 Dec, 17:30–19:00 ABC123 Week 12 online class. You said "group presentation". Add it?
            = buttons Yes, add this one | Don't add
            = staged 0
            > yes
            = card ABC123 Week 12 online class | 2026-12-25 | 17:30 | 19:00
            = staged 1

            ## B10 22a M5: T8, then 「算了，不加了」 (the frame reads cancel): T16 and the question closes; a later 「是的」 adds nothing
            picture b1
            frame add title=小组展示
            > 帮我把小组展示加进日历
            = code T8
            frame cancel
            > 算了，不加了
            = code T16
            = staged 0
            > 是的
            = not-says 已放进待确认
            = staged 0

            ## B11 22a M5 in English: a listing (T7), then "never mind" (the frame reads cancel): T16, nothing
            picture b3
            frame add
            > add it to my calendar
            = code T7
            frame cancel
            > never mind
            = says OK, nothing was added.
            = staged 0

            ## B12a a listing, then a remark about something else that only the model read as "all" (「那天都排满了」, the real 3B 12-19): no card, and no question about the picture (12-29)
            picture b3
            frame add
            > 帮我加进日历
            = code T7
            frame pick all
            > 那天都排满了
            = not-says 都加吗
            = staged 0

            ## B12 a listing, then words that lean on the list and only the model read as "all": T80, no card; 「是的」 puts both under To confirm
            picture b3
            frame add
            > 帮我加进日历
            = code T7
            frame pick all
            > 那几个我都想去
            = says 这 2 条都加吗？
            = buttons 都加（2） | ABC123 Quiz 2 | ABC123 Group presentation | 不加
            = staged 0
            > 是的
            = card ABC123 Quiz 2 | 2026-12-22 | 10:00 | 11:00
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = staged 2

            ## B13a 「都记住了，谢谢」 (the real 7B 12-19): thanks, and nothing is added or asked
            picture b3
            frame add
            > 帮我加进日历
            frame pick all
            > 都记住了，谢谢
            = not-says 都加吗
            = staged 0

            ## B13 T80, then 「不用了」: T16, nothing
            picture b3
            frame add
            > 帮我加进日历
            frame pick all
            > 那几个我都想去
            = says 这 2 条都加吗？
            = staged 0
            > 不用了
            = code T16
            = staged 0

            ## B14 T80, then 「第二个」: that one alone
            picture b3
            frame add
            > 帮我加进日历
            frame pick all
            > 那几个我都想去
            = staged 0
            > 第二个
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = no-card 2026-12-22
            = staged 1

            ## B15 T80, then a remark that picks nothing: the talk goes on, and what T80 asked is forgotten: 「嗯好」 adds nothing
            picture b3
            frame add
            > 帮我加进日历
            frame pick all
            > 那几个我都想去
            = staged 0
            > 我再想想
            = not-says 没听出
            = staged 0
            > 嗯好
            = staged 0

            ## B16 English: "all of those look interesting" read as "all" by the model: T80 in English; "yes" puts both under To confirm
            picture b3
            frame add
            > add it to my calendar
            = code T7
            frame pick all
            > all of those look interesting
            = says Should I add both items?
            = buttons Add all (2) | ABC123 Quiz 2 | ABC123 Group presentation | Don't add
            = staged 0
            > yes
            = card ABC123 Quiz 2 | 2026-12-22 | 10:00 | 11:00
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = staged 2

            ## B17 one of the two has passed and only the model read "all": T35 about the one still to come; 「好」 puts it under To confirm
            today 2026-12-23 09:00
            picture b3
            frame add
            > 帮我加进日历
            = code T7
            frame pick all
            > 那几个我都想去
            = says 没完全对上。你说的是「ABC123 Group presentation 12月23日 周三」吗？
            = staged 0
            > 好
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = no-card 2026-12-22
            = staged 1

            ## B18 the student's own words say all (「两个我都要」): put under To confirm at once, whatever the model reads
            picture b3
            frame add
            > 帮我加进日历
            frame ask
            > 两个我都要
            = not-says 都加吗
            = card ABC123 Quiz 2 | 2026-12-22 | 10:00 | 11:00
            = card ABC123 Group presentation | 2026-12-23 | 14:00 | 16:00
            = staged 2
            """;
        var fb08File = Path.Combine(AppContext.BaseDirectory, "fb08-cases-" + Guid.NewGuid().ToString("N")[..6] + ".txt");
        File.WriteAllText(fb08File, fb08Cases);
        var (fb08Fixtures, fb08List) = CalendarCases.Parse(fb08File);
        File.Delete(fb08File);
        foreach (var c in fb08List)
        {
            await Check($"FB-08 follow-up case {c.Id} {c.Title}", async () =>
            {
                var folder = Own("fb08" + c.Id);
                var was = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set("zh");
                    var rt = CogniCustosRuntime.Create(folder);
                    var model = new CaseModel();
                    rt.AddModel(model);
                    var clock = CalendarCases.DefaultToday;
                    rt.FrameClock = () => clock;
                    var seen = new List<string>();
                    rt.Log += line => seen.Add("  . " + line);
                    var problems = await CalendarCases.RunAsync(c, rt, fb08Fixtures,
                        turn =>
                        {
                            clock = turn.Today ?? clock;
                            model.NextFrame = turn.Frame is null ? null : CalendarCases.FrameJson(turn.Frame);
                            model.NextReply = turn.Reply;
                            rt.Vision = new FakeVision(turn.Picture is { } p && fb08Fixtures.TryGetValue(p, out var text) ? text : null);
                        },
                        _ => rt.ReadImageAsync(TinyPng), seen.Add);
                    // the turns are printed only when a case fails
                    foreach (var line in problems.Count > 0 ? seen : []) Console.WriteLine("    " + line);
                    foreach (var p in problems) Console.WriteLine("      " + p);
                    return problems.Count == 0;
                }
                finally
                {
                    PromptLanguage.Set(was);
                    Drop(folder);
                }
            });
        }

        await Check("line F ruling (22a S2, 12-10): one promise pattern: ours or no subject goes, someone else's stays, in both strips", () =>
        {
            string[] ours = ["会议开始前半小时会收到提醒。", "我会提醒你的。", "到时候会提醒你。", "提醒已经设好了。", "我已经确认了时间。", "已为你设置好提醒。",
                "You will get a reminder 30 minutes before.", "I'll remind you on Friday."];
            string[] theirs = ["老师会通知你考试范围。", "老师已经确认了考试时间。", "到时候老师会提醒大家带计算器。", "The lecturer will confirm the room."];
            var missed = ours.Where(s => !StagedTruth.Promises(s) || StagedTruth.Strip(s).Contains(s.TrimEnd('。', '.'))).ToList();
            var cut = theirs.Where(s => StagedTruth.Promises(s) || !StagedTruth.Strip(s).Contains(s.TrimEnd('。', '.'))).ToList();
            Console.WriteLine($"      ours kept [{string.Join(" | ", missed)}]; theirs cut [{string.Join(" | ", cut)}]");
            return Task.FromResult(missed.Count == 0 && cut.Count == 0);
        });
    }
}
