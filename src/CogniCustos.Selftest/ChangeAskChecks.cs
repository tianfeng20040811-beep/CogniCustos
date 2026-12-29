using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>Changing what the calendar already has in the chat (design 50 B): the review of 12-23 and 12-24. The conversations are in tests/calendar-cases.txt, H25 on.</summary>
internal static partial class Program
{
    private static async Task ChangeAskChecksAsync()
    {
        await Check("change 50 B: words that move a thing are a change, and \"bring your card and we look forward\" is not (review 12-23)", () =>
        {
            var wrong = new (string Said, bool Change)[]
            {
                ("Bring the lecture forward by an hour", true), ("Bring your matric card and we look forward to seeing you at the lecture", false),
                ("bring a pen, looking forward to the lecture", false), ("Bring your laptop to the lecture and we will go forward from there", false),
                ("Push the lecture back an hour", true), ("Push back the lecture by an hour", true), ("Delay the lecture by thirty minutes", true),
                ("把讲座提前一小时", true), ("讲座推迟一小时", true),
            }.Where(x => CogniCustosRuntime.ChangeForOtherForTests(x.Said, "Zumba") != x.Change).Select(x => x.Said).ToList();
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("change 50 B4: the entry was deleted while the question stood, and the button says it was not changed (review 12-23)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "change-gone-" + Guid.NewGuid().ToString("N")[..12]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var model = new CaseModel { NextFrame = CalendarCases.FrameJson("change date=昨天 title=复习") };
                rt.AddModel(model);
                rt.FrameClock = () => CalendarCases.DefaultToday;
                var id = await rt.Schedule.AddAsync("2026-12-10", "19:00", "20:30", "复习", null);
                var asked = await rt.ChatReplyAsync("把复习改到昨天");
                if (asked.Actions?.FirstOrDefault(a => a.Id.EndsWith("c1:past", StringComparison.Ordinal)) is not { } yes) { Console.WriteLine("      " + asked.Answer); return false; }
                await rt.Schedule.DeleteAsync(id);
                var pressed = await rt.ChatChoiceAsync(yes.Id, yes.Label);
                Console.WriteLine("      " + pressed.Answer);
                return rt.Gate.Pending().Count == 0 && pressed.Answer.Contains("没有改成", StringComparison.Ordinal);
            }
            finally { try { Directory.Delete(own, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        });

        await Check("change 50 B: everyday words for a new time or a new end, and for the thing they are about (line C's sentences, 12-24)", () =>
        {
            var wrong = new List<string>();
            foreach (var (said, want) in new[]
            {
                ("make badminton half an hour shorter", "-30|badminton"), ("羽毛球缩短半小时", "-30"), ("把羽毛球训练延长一个小时", "+60"), ("羽毛球短半个小时", "-30"), ("cut the revision class by 30 minutes", "-30|revision class"),
                ("extend badminton by an hour", "+60|badminton"), ("羽毛球提前半小时结束", "-30"), ("badminton finishes half an hour earlier", "-30"), ("make badminton an hour long", "=60|badminton"), ("羽毛球改成一个小时", "=60"),
                ("extend badminton to 9:30pm", "to 9:30pm|badminton"), ("羽毛球延长到九点半", "to 九点半"), ("概率论补课改到十点半结束", "to 十点半"), ("badminton ends at 8:30 now", "to 8:30"),
                ("把讲座改到三点到五点结束", ""), ("讲座推迟半小时", ""), ("两个多小时才写完", ""), ("把讲座改到晚上散步之后", ""), ("extend the essay to the 28th", ""), ("把讲座改成一个小时后", ""), ("I need to finish the essay an hour early", ""),
            })
                if (CogniCustosRuntime.EndSaidForTests(said) is var got && got != want) wrong.Add($"end of '{said}': '{got}', want '{want}'");
            foreach (var (said, want) in new[]
            {
                ("the dentist moved me to 3pm", "dentist"), ("实验二报告老师给延到30号了", "实验二报告"), ("Speech draft is due on Monday now", "Speech draft"), ("they moved the statistics revision class to Tuesday", "statistics revision class"),
                ("概率论补课调到周二了", "概率论补课"), ("老师说概率论补课调到周二了", "概率论补课"), ("班会现在是周四四点", "班会"), ("the lab starts at 4 now", "lab"), ("the quiz is actually on Thursday", "quiz"), ("make the dentist 3pm", "dentist"),
                ("英语演讲稿周一就要交了", "英语演讲稿"), ("we got an extension on the lab report till Friday", "lab report"), ("my yoga night got pushed to Friday", "yoga night"),
                ("I am at the lab right now", null), ("the quiz is on Thursday", null), ("把字体调到最大", null), ("I moved to Penang", null), ("现在几点", null), ("put the kettle on", null),
            })
                if (CogniCustosRuntime.AlsoMovedForTests(said) is var got && (got.Length == 0 ? null : got.Split('|')[0]) != want) wrong.Add($"thing of '{said}': '{got}', want '{want}'");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("change 50 B: a change of a thing that is there, in everyday words, is written at once as one change whatever the model reads (line C's five, 12-24)", async () =>
        {
            var wrong = new List<string>();
            foreach (var (said, frame, want) in NowSaidCases)
                if (await NowSaidAsync(said, frame) is var got && got != want) wrong.Add($"'{said}': {got}, want {want}");
            // the five line C found: done before any model is asked (the real 1.5B refused one of them, and no scripted model could show it)
            foreach (var (said, _, _) in NowSaidCases.Take(5)) if (_nowSaidByModel.Contains(said)) wrong.Add($"'{said}': a model was asked first");
            Console.WriteLine("      a model was asked first: " + string.Join(" | ", _nowSaidByModel));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
        });

        // "The New Year dinner is at 7 now, not 8" was changed by the built-in 1.5B in one run and answered "Which day is …?" in the next (12-24): the act a small model reads
        // differs from run to run, so what is written must not hang on it. Asking about that one thing is right too; doing nothing, or something else, is not
        // every sentence in seven readings, each in a home of its own: in one check it was ten minutes, so it is six that can run side by side
        for (var part = 0; part < 6; part++)
        {
          var mine = part;
          await Check($"change 50 B: the same sentences ({mine + 1} of 6), whichever act a small model reads: the wanted change, or a question about that one thing", async () =>
          {
            var wrong = new List<string>();
            foreach (var (said, frame, want) in NowSaidCases.Where(c => c.Want.StartsWith("schedule ", StringComparison.Ordinal) || c.Want.StartsWith("task ", StringComparison.Ordinal)).Where((_, i) => i % 6 == mine))
                foreach (var other in new[] { "ask", "chat", "supply", "pick", "change", "fail", "add title=" + (frame.Contains("title=", StringComparison.Ordinal) ? frame[(frame.IndexOf("title=", StringComparison.Ordinal) + 6)..] : said) }.Where(o => o != frame))
                    if (await NowSaidAsync(said, other) is var got && got != want && got != "asks 1") wrong.Add($"'{said}' as {other}: {got}, want {want}");
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return wrong.Count == 0;
          });
        }
    }

    private static readonly List<string> _nowSaidByModel = [];

    /// <summary>The sentence, what a small model made of it, and what has to be written (or what is asked). The calendar is the one line C tried its sentences on.</summary>
    private static readonly (string Said, string Frame, string Want)[] NowSaidCases =
    [
        ("组长说对进度那个改成三点了", "change title=进度", "schedule 和组长对进度 2026-12-29 15:00-16:00"),
        ("实验二报告老师给延到30号了", "add title=实验二报告", "task 实验二报告 2026-12-30"),
        ("the dentist moved me to 3pm", "change title=dentist", "schedule Dentist 2026-12-24 15:00-16:00"),
        ("Speech draft is due on Monday now", "add title=Speech draft", "task Speech draft 2026-12-28"),
        ("make badminton half an hour shorter", "ask", "schedule Badminton practice 2026-12-25 19:00-20:30"),
        // the same kinds of sentence, made up after the rule was written
        ("牙医那边让改到下午四点了", "ask", "schedule 看牙医 2026-12-24 16:00-17:00"),
        ("补课挪到29号同一时间了", "add title=补课", "schedule 概率论补课 2026-12-29 09:00-11:00"),
        ("老师刚说演讲稿提前到28号交", "add title=演讲稿", "task 英语演讲稿 2026-12-28"),
        ("英语演讲稿周一就要交了", "add title=英语演讲稿", "task 英语演讲稿 2026-12-28"),
        ("跨年聚餐七点就开始了", "ask", "schedule 跨年聚餐 2026-12-31 19:00-21:00"),
        ("图书馆的书续到下个月5号了", "add title=图书馆的书", "task 还图书馆的书 2027-01-05"),
        ("羽毛球教练说延长半小时", "ask", "schedule 羽毛球训练 2026-12-25 19:00-21:30"),
        ("看牙改成后天上午九点半", "change title=看牙", "schedule 看牙医 2026-12-25 09:30-10:30"),
        ("概率论补课改到十点半结束", "change title=概率论补课", "schedule 概率论补课 2026-12-28 09:00-10:30"),
        ("Dentist wants me at 11 instead", "add title=Dentist", "schedule Dentist 2026-12-24 11:00-12:00"),
        ("badminton's at 8 now", "ask", "schedule Badminton practice 2026-12-25 20:00-22:00"),
        ("revision class got bumped to Tuesday morning", "add title=revision class", "schedule Statistics revision class 2026-12-29 09:00-11:00"),
        ("lab 2 report extended till the 2nd", "add title=lab 2 report", "task Lab 2 report 2027-01-02"),
        ("new year dinner starts at half past 7 now", "ask", "schedule New Year dinner 2026-12-31 19:30-21:30"),
        ("we're cutting badminton down to an hour", "chat", "schedule Badminton practice 2026-12-25 19:00-20:00"),
        ("can you make the networks lab an hour longer", "ask", "schedule Networks lab 2026-12-23 15:00-18:00"),
        ("Miro moved our meeting to Wednesday", "add title=meeting", "schedule Meeting with Miro 2026-12-30 14:00-15:00"),
        // a second set nobody had tried, after the first was put right
        ("羽毛球那节挪去周六了", "ask", "schedule 羽毛球训练 2026-12-26 19:00-21:00"),
        ("网络实验今天提早一个小时", "ask", "schedule 网络实验课 2026-12-23 14:00-16:00"),
        ("概率论补课往后拖一小时", "change title=概率论补课", "schedule 概率论补课 2026-12-28 10:00-12:00"),
        ("看牙医的时间定在后天下午两点了", "add title=看牙医", "schedule 看牙医 2026-12-25 14:00-15:00"),
        ("演讲稿老师多给了两天", "ask", "task 英语演讲稿 2027-01-01"),
        ("跨年聚餐改成八点半开始", "change title=跨年聚餐", "schedule 跨年聚餐 2026-12-31 20:30-22:30"),
        ("对进度提前到28号同一时间", "add title=对进度", "schedule 和组长对进度 2026-12-28 14:00-15:00"),
        ("the Miro meeting is now at 4:30", "add title=Miro meeting", "schedule Meeting with Miro 2026-12-29 16:30-17:30"),
        ("library books renewed until 4 January", "add title=library books", "task Return library books 2027-01-04"),
        ("my dentist appointment slid to Monday", "ask", "schedule Dentist 2026-12-28 10:00-11:00"),
        ("speech draft got an extra two days", "ask", "task Speech draft 2027-01-01"),
        ("push badminton an hour later", "change title=badminton", "schedule Badminton practice 2026-12-25 20:00-22:00"),
        ("networks lab will be an hour shorter today", "ask", "schedule Networks lab 2026-12-23 15:00-16:00"),
        ("statistics class has been moved up to 8am", "add title=statistics class", "schedule Statistics revision class 2026-12-28 08:00-10:00"),
        ("New Year dinner is at 9 instead of 8", "add title=New Year dinner", "schedule New Year dinner 2026-12-31 21:00-23:00"),
        ("the lab report deadline moved to the 29th", "add title=lab report", "task Lab 2 report 2026-12-29"),
        ("finish badminton at 8 instead", "ask", "schedule Badminton practice 2026-12-25 19:00-20:00"),
        // a third set
        ("英语演讲稿老师宽限了三天", "ask", "task 英语演讲稿 2027-01-02"),
        ("牙医把我移到周五上午十点了", "change title=牙医", "schedule 看牙医 2026-12-25 10:00-11:00"),
        ("补课拖到下午两点了", "ask", "schedule 概率论补课 2026-12-28 14:00-16:00"),
        ("跨年聚餐往前赶半小时", "ask", "schedule 跨年聚餐 2026-12-31 19:30-21:30"),
        ("和组长对进度多半个小时", "ask", "schedule 和组长对进度 2026-12-29 14:00-15:30"),
        ("实验二报告现在27号就得交了", "add title=实验二报告", "task 实验二报告 2026-12-27"),
        ("羽毛球八点就结束了", "ask", "schedule 羽毛球训练 2026-12-25 19:00-20:00"),
        ("Miro pushed us to 5", "ask", "schedule Meeting with Miro 2026-12-29 17:00-18:00"),
        ("the prof gave us two more days for the lab 2 report", "ask", "task Lab 2 report 2026-12-28"),
        ("dentist is Friday now, same time", "add title=dentist", "schedule Dentist 2026-12-25 10:00-11:00"),
        ("badminton practice has been cut to one hour", "ask", "schedule Badminton practice 2026-12-25 19:00-20:00"),
        ("revision class starts 30 minutes late", "ask", "schedule Statistics revision class 2026-12-28 09:30-11:30"),
        ("let's push the new year dinner back an hour", "change title=new year dinner", "schedule New Year dinner 2026-12-31 21:00-23:00"),
        ("books are due back on 2 January now", "add title=books", "task Return library books 2027-01-02"),
        ("networks lab got shifted to Thursday, same time", "add title=networks lab", "schedule Networks lab 2026-12-24 15:00-17:00"),
        // a fourth set
        ("看牙医往后挪了一天", "ask", "schedule 看牙医 2026-12-25 10:00-11:00"),
        ("网络实验课今天提前到一点上", "ask", "schedule 网络实验课 2026-12-23 13:00-15:00"),
        ("实验二报告的截止日期又往后推了一周", "ask", "task 实验二报告 2027-01-02"),
        ("概率论补课换到周二下午三点了", "add title=概率论补课", "schedule 概率论补课 2026-12-29 15:00-17:00"),
        ("羽毛球训练这周多打一个小时", "ask", "schedule 羽毛球训练 2026-12-25 19:00-22:00"),
        ("对进度那个会我们约到30号早上十点了", "add title=对进度", "schedule 和组长对进度 2026-12-30 10:00-11:00"),
        ("networks lab today starts at 4 instead", "ask", "schedule Networks lab 2026-12-23 16:00-18:00"),
        ("the dentist can only do Friday at 9 now", "add title=dentist", "asks 1"),
        ("Miro asked to move our meeting to Wednesday at 2", "ask", "schedule Meeting with Miro 2026-12-30 14:00-15:00"),
        ("speech draft deadline is now 2 January", "add title=speech draft", "task Speech draft 2027-01-02"),
        ("my badminton practice ends at 8:30 now", "ask", "schedule Badminton practice 2026-12-25 19:00-20:30"),
        ("revision class got pushed back to 10", "ask", "schedule Statistics revision class 2026-12-28 10:00-12:00"),
        ("the lab 2 report is due a day later", "ask", "task Lab 2 report 2026-12-27"),
        ("New Year dinner moved half an hour earlier", "ask", "schedule New Year dinner 2026-12-31 19:30-21:30"),
        // said in ways no list has (real built-in model, 12-24): the thing that is there is asked about, or changed when the words are plain
        ("刚接到电话，牙医那边让我改到后天下午四点", "change title=牙医", "schedule 看牙医 2026-12-25 16:00-17:00"), ("羽毛球教练有事，这次少打半小时", "ask", "schedule 羽毛球训练 2026-12-25 19:00-20:30"),
        ("organisers bumped the new year dinner to 9pm, noted?", "ask", "schedule New Year dinner 2026-12-31 21:00-23:00"), ("could the networks lab go an hour longer", "ask", "asks 1"), ("老师说演讲稿下周二再交也行", "add title=演讲稿 再交也行", "asks 1"),
        ("补课地点没变，时间晚半小时", "supply", "schedule 概率论补课 2026-12-28 09:30-11:30"), ("Miro can't do 2, let's say 4 for our meeting", "pick", "asks 1"), ("教练说羽毛球这周只能打到八点半", "chat", "asks 1"),
        ("跨年聚餐订不到八点的位子，换九点吧", "ask", "schedule 跨年聚餐 2026-12-31 21:00-23:00"), ("the lab 2 report can go in on Monday, the prof says", "ask", "asks 1"), ("图书馆来短信，书31号还也行", "chat", "asks 1"),
        ("老师发消息说概率论补课改到周二了", "ask", "schedule 概率论补课 2026-12-29 09:00-11:00"), ("Miro texted that our meeting moved to 5pm", "ask", "waits: schedule Meeting with Miro 2026-12-29 17:00-18:00"),
        ("羽毛球场地被占了，咱们九点再打", "add title=羽毛球场地被占", "asks 1"), ("看牙医那天有课，能不能换成周五同一时间", "change title=看牙医", "schedule 看牙医 2026-12-25 10:00-11:00"), ("演讲稿助教说可以拖到元旦", "ask", "asks 1"),
        ("the lab got switched to Thursday", "ask", "schedule Networks lab 2026-12-24 15:00-17:00"), ("跨年聚餐还是七点半好", "ask", "asks 1"),
        // a thing that is there is named and nothing of it changes
        ("打完羽毛球以后九点去吃宵夜", "ask", "schedule.add 去吃宵夜 2026-12-25 21:00"), ("今晚两个小时复习概率论", "ask", "none"), ("羽毛球训练我可能晚十分钟到", "chat", "none"), ("我等不及跨年聚餐了，八点见", "chat", "none"),
        ("after the networks lab let's get tea at 6", "chat", "schedule.add get tea 2026-12-23 18:00"), ("the dentist was nice about it, see you at 10", "chat", "none"), ("告诉大家羽毛球训练改到周六了", "ask", "none"),
        // more than one it may be, or one that is surely not there: asked, and nothing waits
        ("my supervisor moved our meeting to 4pm", "change title=meeting", "asks 1"),
        ("the physio moved me to 3pm", "change title=physio", "asks 0"),
        ("Speech draft: due Monday", "add title=Speech draft", "asks 1"), ("英语演讲稿28号交", "add title=英语演讲稿", "asks 1"), ("英语演讲稿30号交", "add title=英语演讲稿", "none"),   // that task has this last day already: said so, not put down twice (T268)
        // no change of the calendar
        ("把英语演讲稿缩短到三分钟", "ask", "none"), ("如果羽毛球改到八点我还能来吗", "ask", "tells 12月25日"), ("I finished the speech draft on Monday", "chat", "tasks.complete   "), ("the dentist moved me to tears", "chat", "none"),
        ("概率论补课现在是第几周", "ask", "none"), ("make badminton posters", "ask", "none"), ("羽毛球训练延长半小时会不会太累", "ask", "none"), ("make the lab 2 report shorter", "ask", "none"),
        ("帮我写条消息告诉大家羽毛球训练改到周六了", "ask", "none"), ("把这句翻译成英文：羽毛球训练改到周六了", "ask", "none"), ("羽毛球训练改到周六了吗", "ask", "tells 12月25日"), ("组长是不是把对进度挪了", "ask", "tells 12月29日"),
        ("write a message to Miro that our meeting is at 3pm now", "ask", "none"), ("How do I say the meeting moved to 3pm in Malay?", "ask", "none"), ("did badminton move to Saturday?", "ask", "tells 25 Dec"),
        ("I need two more days for the speech draft", "chat", "none"), ("羽毛球训练提前十分钟到场", "ask", "none"), ("跨年聚餐比去年晚一个小时吗", "ask", "none"),
    ];

    private static async Task<string> NowSaidAsync(string said, string frame)
    {
        var own = Path.Combine(AppContext.BaseDirectory, "now-said-" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            var rt = CogniCustosRuntime.Create(own);
            rt.AddModel(new CaseModel { NextFrame = CalendarCases.FrameJson(frame) });
            rt.FrameClock = () => new DateTime(2026, 12, 23, 9, 0, 0);
            var zh = said.Any(c => c >= 0x4E00);
            foreach (var (day, from, to, name) in zh
                ? new[] { ("23", "15:00", "17:00", "网络实验课"), ("24", "10:00", "11:00", "看牙医"), ("25", "19:00", "21:00", "羽毛球训练"), ("28", "09:00", "11:00", "概率论补课"), ("29", "14:00", "15:00", "和组长对进度"), ("31", "20:00", "22:00", "跨年聚餐") }
                : new[] { ("23", "15:00", "17:00", "Networks lab"), ("24", "10:00", "11:00", "Dentist"), ("25", "19:00", "21:00", "Badminton practice"), ("28", "09:00", "11:00", "Statistics revision class"), ("29", "14:00", "15:00", "Meeting with Miro"), ("31", "20:00", "22:00", "New Year dinner") })
                await rt.Schedule.AddAsync("2026-12-" + day, from, to, name, null);
            foreach (var (name, due) in zh ? new[] { ("实验二报告", "2026-12-26"), ("还图书馆的书", "2026-12-28"), ("英语演讲稿", "2026-12-30") } : new[] { ("Lab 2 report", "2026-12-26"), ("Return library books", "2026-12-28"), ("Speech draft", "2026-12-30") })
                await rt.Tasks.AddAsync(name, due);
            var reply = await rt.ChatReplyAsync(said);
            // what the student moves is written at once (the user's rule of 12-24); a change that still waits is not what these want
            var cards = rt.Gate.All().Where(p => p.Status is ProposalStatus.Pending or ProposalStatus.Approved).SelectMany(p => p.Changes.Select(c => (p.Status, c))).Select(x =>
            {
                var (status, c) = x;
                var waits = status == ProposalStatus.Pending ? "waits: " : "";
                using var doc = System.Text.Json.JsonDocument.Parse(c.Payload);
                string Of(string k) => doc.RootElement.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() ?? "" : "";
                return c.Target switch
                {
                    "schedule.update" => waits + $"schedule {Of("title")} {Of("date")} {Of("start")}-{Of("end")}", "tasks.update" => waits + $"task {Of("title")} {Of("due")}",
                    _ => $"{c.Target} {Of("title")} {Of("date")}{Of("due")} {Of("start")}",
                };
            }).ToList();
            if (cards.Count > 0 && cards[0].Contains(' ') && reply.Route is { Basis: "frame-c1", ClassifierModel: not null }) _nowSaidByModel.Add(said);
            if (cards.Count > 0) return string.Join(" + ", cards);
            if (reply.Actions?.Any(a => a.Id.Contains(":c1:", StringComparison.Ordinal)) == true) { Console.WriteLine($"      {said} -> {reply.Answer.Split('\n')[0]}"); return $"asks {reply.Actions.Count(a => a.Id.Contains("c1:pick", StringComparison.Ordinal))}"; }
            if (reply.Route?.Basis == "frame-day") return "tells " + System.Text.RegularExpressions.Regex.Match(reply.Answer, @"\d+月\d+日|\d+ Dec").Value;
            return reply.Route?.Basis == "frame-c1" ? "says: " + reply.Answer.Split('\n')[0] : "none";
        }
        finally { try { Directory.Delete(own, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }
}
