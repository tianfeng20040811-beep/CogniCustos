using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 22, step 5 (22a P1 to P3, P8, S01): a notice pasted into the chat is read as a notice, and its items go the way a picture's do.</summary>
internal static partial class Program
{
    private static async Task NoticeReadChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }
        static string Frame(string act, string title = "", string kind = "event") =>
            $$"""{"act": "{{act}}", "kind": "{{kind}}", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "{{title}}", "place_text": ""}""";

        await Check("pasted notice: what the program reads of a line or a notice (Malay clock words, noon, a course code before the month, labels that are no title)", () =>
        {
            var times = new (string Line, string? Read)[]
            {
                ("Isnin, 21 Disember, 10 pagi", "10:00-11:00?"), ("8.30 malam", "20:30-21:30?"), ("2.00 petang - 4.00 petang", "14:00-16:00"), ("9 - 11 pagi", "09:00-11:00"),
                ("10.00 pagi hingga 12.00 tengah hari", "10:00-12:00"), ("11 - 1 petang", "11:00-13:00"), ("12 malam", null), ("11 am to 12 noon", "11:00-12:00"), ("12 noon", "12:00-13:00?"),
                ("CMT221：12月28日 上午9:00", "09:00-10:00?"), ("CAT201：12月30日 下午2:00", "14:00-15:00?"), ("上午9:00-11:00", "09:00-11:00"), ("2026-12-18 14:00:00", "14:00-15:00?"),
            };
            static string? Shown(string line) => ImageEvents.TimeOf(line) is { } t ? $"{t.Start}-{t.End}{(t.EndAssumed ? "?" : "")}" : null;
            var wrong = times.Where(t => Shown(t.Line) != t.Read).Select(t => $"{t.Line} -> {Shown(t.Line)}").ToList();
            var today = new DateTime(2026, 12, 17);
            var titles = new (string Notice, string Title)[]
            {
                ("【通知】期末复习课\n时间：12月24日 周四 14:00–16:00\n地点：DKG31", "期末复习课"), ("各位同学，\n周五的辅导课改到12月21日周一下午三点，地点不变。", "辅导课"),
                ("学生会招新面试\n12月23日晚上7点半\n活动中心 201", "学生会招新面试"), ("Webex meeting\nDate: 23 December 2026\nTime: 2.00 pm - 3.00 pm", "Webex meeting"),
                ("Makluman\nKelas ganti pada 26 Disember, 10 pagi\nSila hadir tepat pada waktunya.", "Kelas ganti"), ("Career talk by Intel\n21 December 2026, 11:00 AM, Dewan Kuliah A", "Career talk by Intel"),
                ("CSR seminar: AI in healthcare, 28 December 2026, 2.30 pm", "CSR seminar: AI in healthcare"), ("Quiz 2\n22 December, 9 am, Lab 3", "Quiz 2"),
                ("本周安排：\n周一（12月21日）上午10点 组会\n周三（12月23日）下午2点 汇报", "组会"), ("例会（12月22日）从下午2点改到4点", "例会"),
            };
            wrong.AddRange(titles.Where(t => ImageEvents.Find(t.Notice, today, "text").First?.Title != t.Title).Select(t => $"{t.Title} -> {ImageEvents.Find(t.Notice, today, "text").First?.Title}"));
            // a class that moves: the day and the hour after the word that moves it are the ones that count
            var moves = new (string Notice, string When)[]
            {
                ("Dear all,\nThe meeting on 22 December is moved from 2 pm to 4 pm.\nSame room.", "12-22 16:00"), ("例会（12月22日）从下午2点改到4点", "12-22 16:00"),
                ("The meeting on 22 December is moved to 24 December, 2 pm.", "12-24 14:00"), ("Seminar moved from DK1 to DK2\n22 December, 10 am - 12 pm", "12-22 10:00"),
            };
            static string When(ImageEventCandidate? c) => c is null ? "" : $"{c.Date:MM-dd} {c.Start}";
            wrong.AddRange(moves.Where(m => When(ImageEvents.Find(m.Notice, today, "text").First) != m.When).Select(m => $"{m.Notice} -> {When(ImageEvents.Find(m.Notice, today, "text").First)}"));
            Console.WriteLine($"      {times.Length} times, {titles.Length} titles, {moves.Length} moves, wrong: {string.Join(" | ", wrong)}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("pasted notice: one item is staged, several are asked about with 都加, a list of the student's own is staged line by line, one that has passed asks first", async () =>
        {
            var folder = Own("notice");
            try
            {
                PromptLanguage.Set("zh");
                var (d1, d2) = (DateTime.Today.AddDays(8), DateTime.Today.AddDays(10));
                string Zh(DateTime d) => $"{d.Month}月{d.Day}日";
                string En(DateTime d) => d.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
                async Task<(ChatReply Reply, GuideModel Model, CogniCustosRuntime Runtime)> Turn(string message, string frame, string where = "plan", string[]? own = null, string id = "ollama:pick-test:7b")
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", frame, id, where: where) { Says = "made-up answer", OwnLines = own ?? [] };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(message), model, runtime);
                }

                static string Cards(CogniCustosRuntime rt) => string.Join("; ", rt.Gate.Pending().OrderBy(p => p.Payload, StringComparer.Ordinal).Select(p => System.Text.Json.JsonDocument.Parse(p.Payload).RootElement).Select(r =>
                    string.Join(" ", new[] { "title", "date", "start", "end", "due" }.Select(k => r.TryGetProperty(k, out var v) ? v.GetString() : null).Where(v => !string.IsNullOrEmpty(v)))));
                var webex = $"Webex meeting\nDate: {En(d1)}\nTime: 2.00 pm - 3.00 pm\nJoin: https://usm.webex.com/meet/abc";
                var expected = $"Webex meeting {d1:yyyy-MM-dd} 14:00 15:00";
                // the smallest model is not asked whose lines they are, and reads the same; whatever act a bare notice gets, nobody asked for an answer
                var (_, _, small) = await Turn(webex, Frame("add", "Webex meeting"), id: "ollama:pick-test:1.5b");
                var (_, _, seven) = await Turn(webex, Frame("add", "Webex meeting"));
                var (_, _, asked) = await Turn(webex, Frame("ask", "Webex meeting"), "reply");
                var one = Cards(small) == expected && Cards(seven) == expected && Cards(asked) == expected;
                var exams = $"期中考试安排\nCMT221：{Zh(d1)} 上午9:00\nCAT201：{Zh(d2)} 下午2:00";
                var (listed, _, rt) = await Turn(exams, Frame("add", "期中考试"));
                var nothing = rt.Gate.Pending().Count == 0;
                var (first, all) = (listed.Choices?[0] ?? "", listed.Choices?[^2] ?? "");
                await rt.ChatReplyAsync(all);
                var several = nothing && listed.Answer == "认出 2 条安排，要加哪条？" && listed.Choices is { Count: 4 } && listed.Choices[^1] == FrameMessages.DontAdd() && first.Contains("CMT221 期中考试 ") && all.Contains("都加")
                              && Cards(rt) == $"CMT221 期中考试 {d1:yyyy-MM-dd} 09:00 10:00; CAT201 期中考试 {d2:yyyy-MM-dd} 14:00 15:00";
                var (_, _, list) = await Turn($"{Zh(d1)}下午两点交流会\n{Zh(d2)}上午十点小组会", Frame("add", "交流会"));
                var own = Cards(list) == $"交流会 {d1:yyyy-MM-dd} 14:00 15:00; 小组会 {d2:yyyy-MM-dd} 10:00 11:00";
                // one day with its hours under it: an item for each line, the day's name in front; what is in none of the items is named
                var (day, _, rtDay) = await Turn($"开放日安排\n{Zh(d1)}\n上午9点 签到\n下午2点 参观实验室", Frame("add", "开放日"));
                await rtDay.ChatReplyAsync(day.Choices?[^2] ?? "");
                var hours = Cards(rtDay) == $"开放日 签到 {d1:yyyy-MM-dd} 09:00 10:00; 开放日 参观实验室 {d1:yyyy-MM-dd} 14:00 15:00";
                var (door, _, rtDoor) = await Turn($"期末考试\n{Zh(d1)} 上午9:00–11:00 DK1\n请于 8:40 前入场", Frame("add", "期末考试"));
                var left = Cards(rtDoor) == $"期末考试 {d1:yyyy-MM-dd} 09:00 11:00" && door.Answer.EndsWith("\n\n原文里还提到 8:40，没有算进来。要加的话告诉我是什么事。");
                // another notice pasted while the listing waits is a new thing; one to move something else puts nothing down
                var (_, _, two) = await Turn(exams, Frame("add", "期中考试"));
                await two.ChatReplyAsync(webex);
                var next = Cards(two) == expected;
                // what is said to the listing: none of them closes it, one to leave out is not put down, the next turn picks; a change of the hour in Chinese
                // after an English notice keeps the card's half of the day
                var says = new List<string>();
                foreach (var (said, answer, left2) in new[] { ("都不要", "好，没有加。", 0), ("不用了，谢谢", "好，没有加。", 0), ("第一个不要", "认出 2 条安排，要加哪条？", 0), ("no. 2", "CAT201", 1) })
                {
                    var (_, _, r) = await Turn(exams, Frame("add", "期中考试"));
                    var reply = await r.ChatReplyAsync(said);
                    if (!reply.Answer.Contains(answer) || r.Gate.Pending().Count != left2) says.Add($"{said} -> {reply.Answer} [{Cards(r)}]");
                }

                var moved = CogniCustosRuntime.Create(Path.Combine(folder, "moved"));
                moved.AddModel(new GuideModel("""{"about_app": false}""", Frame("add", "Webex meeting"), where: "plan"));
                await moved.ChatReplyAsync(webex);
                moved.AddModel(new GuideModel("""{"about_app": false}""", Frame("change"), where: "plan"));
                var movedReply = await moved.ChatReplyAsync("改成四点");
                if (Cards(moved) != $"Webex meeting {d1:yyyy-MM-dd} 16:00 17:00") says.Add("改成四点 -> " + movedReply.Answer + " / " + Cards(moved));
                var gone = DateTime.Today.AddDays(-20);
                var (past, _, rtPast) = await Turn($"帮我加进日历\nDatabase seminar\n{En(gone)}, 10:00-11:00", Frame("add", "Database seminar"));
                var asks = rtPast.Gate.Pending().Count == 0 && past.Choices is { Count: 2 } && past.Choices[0].Contains("仍按");
                // the request says which one, and the words of the request are no title
                var (_, _, under) = await Turn($"Badminton trial\n{En(d1)}, 5 pm\nadd this please", Frame("add", "Badminton trial"), own: ["add this please"]);
                var request = Cards(under) == $"Badminton trial {d1:yyyy-MM-dd} 17:00 18:00";
                Console.WriteLine($"      one {one} [{Cards(small)}] [{Cards(seven)}] [{Cards(asked)}]; several {several} '{listed.Answer}' [{string.Join(" | ", listed.Choices ?? [])}] -> [{Cards(rt)}]; own list {own} [{Cards(list)}]; hours {hours} [{Cards(rtDay)}]; left {left} '{door.Answer}' [{Cards(rtDoor)}]; next {next} [{Cards(two)}]; said wrong: {string.Join(" | ", says)}; past {asks} '{past.Answer}'; request {request} [{Cards(under)}]");
                return one && several && own && hours && left && next && says.Count == 0 && asks && request;
            }
            finally { Drop(folder); }
        });

        await Check("pasted notice (22a S01): one clock time from 23:00 on, with no end and a word of a hand-in, is when a task is due, typed or pasted; any other hour is an entry", async () =>
        {
            var folder = Own("due-night");
            try
            {
                PromptLanguage.Set("zh");
                var day = DateTime.Today.AddDays(8);
                var zh = $"{day.Month}月{day.Day}日";
                var en = day.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
                var cases = new (string Message, string Title, string Kind, string Target, string Holds)[]
                {
                    ($"实验报告二 {zh} 23:59 交", "实验报告二", "event", BuiltinTools.TargetTasksAdd, $"{day:yyyy-MM-dd} 23:59"),
                    ($"submit the lab report by 11:59 pm on {en}", "submit the lab report", "task", BuiltinTools.TargetTasksAdd, $"{day:yyyy-MM-dd} 23:59"),
                    ($"Tugasan 3\nTarikh akhir: {en}, 11.59 malam\nSila hantar melalui eLearn.", "Tugasan 3", "event", BuiltinTools.TargetTasksAdd, $"{day:yyyy-MM-dd} 23:59"),
                    ($"{zh}晚上八点提醒我交作业", "交作业", "task", PlannerTools.TargetScheduleAdd, "20:00"),
                    ($"{zh}晚上11点看流星雨", "看流星雨", "event", PlannerTools.TargetScheduleAdd, "23:00"),
                };
                var wrong = new List<string>();
                foreach (var (message, title, kind, target, holds) in cases)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", Frame("add", title, kind), where: "plan"));
                    var reply = await runtime.ChatReplyAsync(message);
                    if (runtime.Gate.Pending() is not [var p] || p.Changes[0].Target != target || !p.Payload.Contains(holds)) wrong.Add($"{message} -> {reply.Answer}");
                }

                Console.WriteLine($"      {cases.Length} sentences, wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("pasted notice, 3B run 12-17: 请提前保存 moves nothing, a hand-in day is a task, items on one line are taken apart, a left-over hour keeps its day, 在DK1考试 is a place", async () =>
        {
            var folder = Own("notice3");
            try
            {
                var (d1, d2) = (DateTime.Today.AddDays(8), DateTime.Today.AddDays(10));
                static string Zh(DateTime d) => $"{d.Month}月{d.Day}日";
                static string Cards(CogniCustosRuntime r) => string.Join("; ", r.Gate.Pending().Select(p => System.Text.Json.JsonDocument.Parse(p.Payload).RootElement)
                    .Select(e => string.Join(" ", new[] { "title", "date", "start", "end", "due", "place" }.Select(k => e.TryGetProperty(k, out var v) ? v.ToString() : "").Where(v => v.Length > 0))));
                async Task<(ChatReply Reply, CogniCustosRuntime Runtime)> Turn(string message, string frame)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: "plan"));
                    runtime.FormFirst = false;
                    return (await runtime.ChatReplyAsync(message), runtime);
                }

                var wrong = new List<string>();
                foreach (var (message, frame, cards) in new[]
                {
                    // early is asked for, nothing is moved
                    ($"{Zh(d1)}下午两点机房停电，请提前保存文件", Frame("add", "机房停电"), $"机房停电 {d1:yyyy-MM-dd} 14:00 15:00"),
                    // a day and a word of a hand-in: a task
                    ($"初稿请在{Zh(d1)}前发到群里", Frame("add", "初稿"), $"初稿 {d1:yyyy-MM-dd}"),
                    ($"the lab report is due on {d1.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}", Frame("add", "lab report"), $"lab report {d1:yyyy-MM-dd}"),
                    // the place the model left in the title
                    ($"{Zh(d1)}早上九点在DK1考试", Frame("add", "在DK1考试"), $"考试 {d1:yyyy-MM-dd} 09:00 10:00 DK1"),
                })
                {
                    var (reply, runtime) = await Turn(message, frame);
                    if (Cards(runtime) != cards) wrong.Add($"{message} -> {Cards(runtime)} / {reply.Answer.Split('\n')[0]}");
                }

                // two exams strung together on one line, each with its place
                var (both, taken) = await Turn($"期末考试安排：{Zh(d1)}上午9点DK1，{Zh(d2)}下午2点DK2", Frame("add", "期末考试"));
                if (both.Choices is not { Count: 4 } || !both.Choices[^2].Contains("都加")) wrong.Add("one line -> " + both.Answer + " [" + string.Join(" | ", both.Choices ?? []) + "] " + Cards(taken));
                // the request in front of a list is no part of its first thing; a later part that is only a verb keeps the name before it
                foreach (var (message, titles) in new[]
                {
                    ($"帮我加进日历：{Zh(d1)}下午两点导师见面；{Zh(d2)}上午十点小组会", new[] { $"导师见面 {d1:yyyy-MM-dd} 14:00", $"小组会 {d2:yyyy-MM-dd} 10:00" }),
                    ($"选课系统 {Zh(d1)} 早上9点开放，{Zh(d2)} 晚上11点关闭", new[] { $"选课系统 开放 {d1:yyyy-MM-dd} 09:00", $"选课系统 关闭 {d2:yyyy-MM-dd} 23:00" }),
                    ($"我{Zh(d1)}下午两点开会，{Zh(d2)}上午十点聚餐", new[] { $"开会 {d1:yyyy-MM-dd} 14:00", $"聚餐 {d2:yyyy-MM-dd} 10:00" }),
                })
                {
                    var (reply, runtime) = await Turn(message, Frame("add"));
                    if (titles.Any(t => !Cards(runtime).Split("; ").Any(c => c.StartsWith(t)))) wrong.Add($"{message} -> {Cards(runtime)} / {reply.Answer.Split('\n')[0]}");
                }

                // the hour left over, named in the next message
                var (_, rest) = await Turn($"期末考试\n{Zh(d1)} 上午9:00-11:00\n8:40 开始入场", Frame("add", "入场"));
                var after = await rest.ChatReplyAsync("8:40 入场也加上");
                if (!Cards(rest).Contains($"入场 {d1:yyyy-MM-dd} 08:40")) wrong.Add("8:40 -> " + after.Answer + " / " + Cards(rest));
                // a first line that points at the notice under it is the student's
                var (_, mine) = await Turn($"这个我要去\nBadminton trial\n{d1.ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}, 5 pm", Frame("add", "Badminton trial"));
                if (!Cards(mine).StartsWith("Badminton trial ")) wrong.Add("这个我要去 -> " + Cards(mine));
                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("pasted notice, change of place 12-17: a waiting card takes the place said for it, alone or with a new hour; a new entry from a change keeps its place; a question about a pasted change is answered", async () =>
        {
            var folder = Own("notice-place");
            try
            {
                PromptLanguage.Set("zh");
                var d1 = DateTime.Today.AddDays(8);
                var day = $"{d1.Month}月{d1.Day}日";
                static string At(string title, string place) => Frame("add", title).Replace("\"place_text\": \"\"", $"\"place_text\": \"{place}\"");
                static string Cards(CogniCustosRuntime r) => string.Join("; ", r.Gate.Pending().Select(p => System.Text.Json.JsonDocument.Parse(p.Payload).RootElement)
                    .Select(e => string.Join(" ", new[] { "title", "date", "start", "end", "due", "place" }.Select(k => e.TryGetProperty(k, out var v) ? v.ToString() : "").Where(v => v.Length > 0))));
                CogniCustosRuntime Own2(string frame, string then, string where = "plan", params string[] own)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: where) { ThenFrame = then, OwnLines = own });
                    return runtime;
                }

                var wrong = new List<string>();
                foreach (var (second, now, place) in new[]
                {
                    ("地点改到DK2", "15:00 16:00", "DK2"), ("改成在三号机房", "15:00 16:00", "三号机房"), ("it's in Dewan Kuliah 3", "15:00 16:00", "Dewan Kuliah 3"),
                    ("换个地方，改到图书馆二楼，时间不变", "15:00 16:00", "图书馆二楼"), ("改成四点，地点也换到 DK3", "16:00 17:00", "DK3"), ("改成线上", "15:00 16:00", "线上"),
                    ("改成四点", "16:00 17:00", "DK1"),
                })
                {
                    var runtime = Own2(At("讲座", "DK1"), Frame("supply"));
                    await runtime.ChatReplyAsync($"加一个{day}下午三点的讲座，在DK1");
                    var reply = await runtime.ChatReplyAsync(second);
                    if (Cards(runtime) != $"讲座 {d1:yyyy-MM-dd} {now} {place}" || place != "DK1" && !reply.Answer.Contains(place)) wrong.Add($"{second} -> {Cards(runtime)} / {reply.Answer}");
                }

                // nothing of that name is there: the new entry stands where the class was moved to
                var moved = Own2(Frame("change", "实验课"), Frame("change", "实验课"));
                var none = await moved.ChatReplyAsync($"实验课改到{day}上午八点，地点在三号机房");
                if (none.Actions?.FirstOrDefault(a => a.Id.EndsWith("c1:new")) is not { } add) wrong.Add("实验课改到 -> " + none.Answer);
                else
                {
                    await moved.ChatChoiceAsync(add.Id, add.Label);
                    if (!Cards(moved).StartsWith($"实验课 {d1:yyyy-MM-dd} 08:00") || !Cards(moved).EndsWith("三号机房")) wrong.Add("新加一条 -> " + Cards(moved));
                }

                // under a pasted change: a question is answered whatever the model says of the whole, a request to put it down is no question about it
                var notice = $"同学们好，\n实验课改到{day}上午八点，地点在三号机房。\n收到请回复。\n";
                foreach (var (last, asks) in new[] { ("这个要带什么吗", true), ("是在三号机房对吧？", true), ("能帮我加进日历吗", false) })
                {
                    var runtime = Own2(Frame("add", "实验课"), Frame("add", "实验课"), "plan", last);
                    var reply = await runtime.ChatReplyAsync(notice + last);
                    if ((reply.Route?.Basis == "frame-notice") != asks) wrong.Add($"{last} -> {reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                }

                // R12: a reader's question is one, whoever the model says wrote the line and whatever it says is to be done with the text; what speaks to
                // those who read the notice stays in it
                var trip = $"Field trip\n{d1.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}, bus leaves at 7.30 am from the main gate\nWear covered shoes. Lunch is not provided.";
                foreach (var (said, own, asks) in new[]
                {
                    ("要自己带午饭吗", true, true), ("is lunch included", true, true), ("要交钱吗", true, true), ("几点出发", false, true), ("我的鞋可以穿吗", false, true),
                    ("do we have to write a report", true, true), ("还有几天", false, true), ("有问题可以问谁？", false, false), ("你准备好了吗？", true, false), ("Are you ready?", true, false), ("想去看看吗？", true, false),
                    ("去多久", false, true), ("想问一下要报名吗", true, true),
                })
                foreach (var above in new[] { true, false })
                {
                    var runtime = Own2(Frame("add", "Field trip"), Frame("add", "Field trip"), "plan", own ? [said] : []);
                    var reply = await runtime.ChatReplyAsync(above ? said + "\n" + trip : trip + "\n" + said);
                    if ((reply.Route?.Basis == "frame-notice") != asks) wrong.Add($"{(above ? "above" : "under")} {said} -> {reply.Route?.Basis}: {reply.Answer.Split('\n')[0]}");
                }

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("pasted notice, second run 12-17: what is a room and what is not, a hall in the name, old and new time on lines of their own, a notice with one day and no hour, no class that day", async () =>
        {
            var folder = Own("notice-more");
            try
            {
                PromptLanguage.Set("zh");
                var today = new DateTime(2026, 12, 17);
                var read = new (string Notice, string Title, string Place)[]
                {
                    ("实验室安全培训\n12月22日 下午2点\n未参加者不得进实验室", "实验室安全培训", ""), ("打扫安排\n12月22日 上午9点\n请各组打扫实验室", "打扫安排", ""),
                    ("数据库讲座\n12月22日 下午2点\n教学楼 B201", "数据库讲座", "教学楼 B201"), ("小组讨论\n12月22日 下午2点到4点\nB201", "小组讨论", "B201"), ("12月22日下午2点 数据库讲座，B201", "数据库讲座", "B201"),
                    ("12月22日下午两点数据库讲座，一楼报告厅", "数据库讲座", "一楼报告厅"), ("12月22日下午两点在一楼报告厅，数据库讲座", "数据库讲座", "一楼报告厅"),
                    ("CMT221 lecture on 22 December, 2 pm at Dewan Kuliah A", "CMT221 lecture", "Dewan Kuliah A"), ("Guest talk, 22 December 10 am, Lecture Hall B", "Guest talk", "Lecture Hall B"),
                    ("Seminar moved from DK1 to DK2\n22 December, 10 am - 12 pm", "Seminar", "DK2"), ("讲座地点改到 DKG31\n12月22日 上午10点", "讲座", "DKG31"),
                    ("智能实验室开放日\n12月22日 上午10点\n应用化学实验室", "智能实验室开放日", "应用化学实验室"), ("DK1 考试\n12月22日 上午9点", "考试", "DK1"), ("CMT221 Lab 3\nTuesday 22 December, 2 pm - 4 pm\nVenue: DK1", "CMT221 Lab 3", "DK1"),
                };
                var wrong = read.Select(r => (r, Got: ImageEvents.Find(r.Notice, today, "text").First)).Where(x => x.Got?.Title != x.r.Title || (x.Got?.Place ?? "") != x.r.Place)
                    .Select(x => $"{x.r.Title} @{x.r.Place} -> {x.Got?.Title} @{x.Got?.Place}").ToList();
                foreach (var (title, kept, hall) in new[] { ("答辩 DK2", "答辩", "DK2"), ("DK1考试", "考试", "DK1"), ("期末考 DK1", "期末考", "DK1"), ("book Room 3", "book Room 3", null), ("CMT221 考试", "CMT221 考试", null), ("CAT201 Lab 3", "CAT201 Lab 3", null) })
                    if (ImageEvents.SplitRoom(title) != (kept, hall)) wrong.Add($"{title} -> {ImageEvents.SplitRoom(title)}");
                foreach (var (line, where) in new[] { ("DK1", true), ("Venue: DK1", true), ("地点：DKG31", true), ("这个要带什么吗", false), ("帮我加进日历", false), ("Thank you.", false) })
                    if (ImageEvents.OnlySaysWhere(line) != where) wrong.Add("only where: " + line);

                var (d1, d2) = (DateTime.Today.AddDays(8), DateTime.Today.AddDays(9));
                string Zh(DateTime d) => $"{d.Month}月{d.Day}日";
                string En(DateTime d) => d.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
                static string Cards(CogniCustosRuntime r) => string.Join("; ", r.Gate.Pending().Select(p => System.Text.Json.JsonDocument.Parse(p.Payload).RootElement)
                    .Select(e => string.Join(" ", new[] { "title", "date", "start", "end", "due", "place" }.Select(k => e.TryGetProperty(k, out var v) ? v.ToString() : "").Where(v => v.Length > 0))));
                CogniCustosRuntime Own2(string frame, string? then = null, params string[] own)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: "plan") { ThenFrame = then, OwnLines = own });
                    return runtime;
                }

                // the 7B took the room on the last line for the student's words, and the card had no place
                var room = Own2(Frame("add", "CAT201 makeup class"), null, "DK1");
                await room.ChatReplyAsync($"CAT201 makeup class\n{En(d1)}, 2 pm - 4 pm\nDK1");
                if (Cards(room) != $"CAT201 makeup class {d1:yyyy-MM-dd} 14:00 16:00 DK1") wrong.Add("room under -> " + Cards(room));

                // old and new time: looked for by the name above them; not there: 新加一条 takes the new time; there: the card moves
                foreach (var (notice, name) in new[] { ($"实验课时间调整通知\n原时间：{Zh(d1)} 下午2点-4点\n新时间：{Zh(d2)} 上午9点-11点", "实验课"), ($"CAT201 tutorial\nOld time: {En(d1)}, 2 pm - 4 pm\nNew time: {En(d2)}, 9 am - 11 am", "CAT201 tutorial") })
                {
                    var runtime = Own2(Frame("add", name));
                    var none = await runtime.ChatReplyAsync(notice);
                    if (none.Actions?.FirstOrDefault(a => a.Id.EndsWith("c1:new")) is not { } add || !none.Answer.Contains(name)) { wrong.Add($"{name}, not there -> {none.Answer} {Cards(runtime)}"); continue; }
                    await runtime.ChatChoiceAsync(add.Id, add.Label);
                    if (Cards(runtime) != $"{name} {d2:yyyy-MM-dd} 09:00 11:00") wrong.Add($"{name}, 新加一条 -> {Cards(runtime)}");
                    var there = Own2(Frame("add", name));
                    await there.ChatReplyAsync($"加一个{Zh(d1)}下午2点到4点的{name}");
                    there.ResetConversation();
                    await there.ChatReplyAsync(notice);
                    if (Cards(there) != $"{name} {d2:yyyy-MM-dd} 09:00 11:00") wrong.Add($"{name}, there -> {Cards(there)}");
                }

                // one that only shares a word, or stands at another hour than the notice says: the closest one, asked about; nothing changes before a press
                foreach (var (title, hour, notice) in new[]
                {
                    ("实验室安全培训", "下午2点", $"实验课时间调整通知\n原时间：{Zh(d1)} 下午2点-4点\n新时间：{Zh(d2)} 上午9点-11点"), ("讲座", "下午2点", $"CAT304 lecture\nOld time: {En(d1)}, 10 am\nNew time: {En(d2)}, 3 pm"),
                })
                {
                    var runtime = Own2(Frame("add", title));
                    await runtime.ChatReplyAsync($"加一个{Zh(d1)}{hour}的{title}");
                    runtime.ResetConversation();
                    var close = await runtime.ChatReplyAsync(notice);
                    if (!Cards(runtime).StartsWith($"{title} {d1:yyyy-MM-dd} 14:00") || !(close.Actions is { Count: 3 } && (close.Answer.Contains("最接近") || close.Answer.Contains("closest"))
                              || close.Actions is { Count: 2 } && (close.Actions[^1].Label is "都不是，加成新的" or "None of these, add as new") && close.Actions[0].Label.Contains(title))) wrong.Add($"{title}, only close -> {close.Answer} {Cards(runtime)}"); // 4-4 R5 asks in its own words
                }

                foreach (var (thing, title, exact) in new[]
                {
                    ("小组会", "小组会议", true), ("数据库讲座", "讲座", true), ("lecture", "讲座", true), ("实验课", "实验室安全培训", false), ("CAT304 lecture", "CMT221 lecture", false), ("database lecture", "Database systems lecture", true),
                    ("CAT201 tutorial", "tutorial CAT201", true), ("小组会", "小组讨论", false),
                })
                    if (CogniCustosRuntime.ExactlyForTests(thing, title) != exact) wrong.Add($"exactly {thing} / {title}");
                if (CogniCustosRuntime.ExactlyForTests("例会", "例会", "14:00", "10:00") || !CogniCustosRuntime.ExactlyForTests("例会", "例会", "14:00", "14:00")) wrong.Add("the hour it had");

                // the model's name is the room, the name has a hall in it, a notice on one line read as talk
                var hallName = Own2(Frame("add", "Dewan Kuliah 2"));
                await hallName.ChatReplyAsync($"Kelas ganti CMT221\n{En(d1)}, 10 pagi\nDewan Kuliah 2");
                if (!Cards(hallName).StartsWith("CMT221 Kelas ganti ")) wrong.Add("a room as the name -> " + Cards(hallName));
                var inName = Own2(Frame("add", "期末考 DK1").Replace("\"place_text\": \"\"", "\"place_text\": \"DK1\""));
                await inName.ChatReplyAsync($"期末考 DK1\n{Zh(d1)} 上午9点");
                if (!Cards(inName).StartsWith($"期末考 {d1:yyyy-MM-dd}") || !Cards(inName).EndsWith("DK1")) wrong.Add("a hall in the name -> " + Cards(inName));
                var oneLine = Own2(Frame("chat"));
                var readIt = await oneLine.ChatReplyAsync($"教务处通知：{Zh(d1)}下午2点数据库讲座，一楼报告厅");
                if (Cards(oneLine) != $"数据库讲座 {d1:yyyy-MM-dd} 14:00 15:00 一楼报告厅") wrong.Add($"one line -> {Cards(oneLine)} {readIt.Route?.Basis} {readIt.Answer}");
                var due = Own2(Frame("add", "", "task"));
                await due.ChatReplyAsync($"Dear all,\nPlease submit your draft by {En(d1)}.\nThanks!");
                if (Cards(due) != $"submit your draft {d1:yyyy-MM-dd}") wrong.Add("submit your draft -> " + Cards(due));
                var whole = Own2(Frame("add", $"初稿请在{Zh(d1)}前发到群里", "task"));
                await whole.ChatReplyAsync($"各位组员：\n初稿请在{Zh(d1)}前发到群里。\n谢谢大家！");
                if (Cards(whole) != $"初稿发到群里 {d1:yyyy-MM-dd}") wrong.Add("初稿发到群里 -> " + Cards(whole));

                // one day and no hour, taken for talk: the line with the day is read alone
                var draft = Own2(Frame("chat"), Frame("add", "初稿"));
                var put = await draft.ChatReplyAsync($"各位组员：\n初稿请在{Zh(d1)}前发到群里。\n谢谢大家！");
                if (Cards(draft) != $"初稿 {d1:yyyy-MM-dd}") wrong.Add($"初稿 -> {Cards(draft)} / {put.Answer}");
                var talk = Own2(Frame("chat"));
                var answered = await talk.ChatReplyAsync($"大家好，\n{Zh(d1)}是冬至，记得吃汤圆。\n祝好");
                // the scripted answer is English twice running, so the program's own sentence may stand there (T306, design 64)
                if (Cards(talk).Length > 0 || answered.ByProgram && answered.Answer != FrameMessages.T306()) wrong.Add("a greeting -> " + answered.Answer);
                // no class that day is no plan
                var off = Own2(Frame("add", "class"));
                var none2 = await off.ChatReplyAsync($"Dear students,\nThere will be no class on {En(d1)}.\nThank you.");
                if (Cards(off).Length > 0 || off.CurrentFrame is { Waiting: "time" } || !none2.Answer.Contains("has nothing in the calendar")) wrong.Add("no class -> " + none2.Answer);

                // a clock time is no place (1.5B)
                if (IntentFrame.Check(IntentFrame.Parse(Frame("add", "讲座").Replace("\"place_text\": \"\"", "\"place_text\": \"1点半开始签到\""))!, "讲座：明天下午2点到4点，1点半开始签到", 0).PlaceText.Length > 0) wrong.Add("a clock time as the place");

                Console.WriteLine($"      wrong: {string.Join(" | ", wrong)}");
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });

        await Check("pasted notice, third run 12-17: a floor and a hall by name, who sent it is no part of the name, a notice on one line whatever the model read, a heading the model took for the student's words, the name a change stands under", async () =>
        {
            var folder = Own("notice-third");
            try
            {
                PromptLanguage.Set("zh");
                var today = new DateTime(2026, 12, 17);
                var wrong = new List<string>();
                foreach (var (notice, title, place) in new[]
                {
                    ("Library workshop: referencing with Zotero\n24 December, 11 am - 12.30 pm\nOnline (Webex)", "Library workshop: referencing with Zotero", "线上（Webex）"),
                    ("体检通知\n12月23日 上午9点\n校医院二楼", "体检", "校医院二楼"), ("Career talk\n22 December, 3 pm\nAuditorium A", "Career talk", "Auditorium A"),
                    ("Talk by alumni\n23 December, 5 pm\nMain Library", "Talk by alumni", "Main Library"), ("社团招新\n12月20日 下午2点到5点\n学生活动中心一楼", "社团招新", "学生活动中心一楼"),
                    ("教务处通知：12月24日下午2点数据库讲座，一楼报告厅", "数据库讲座", "一楼报告厅"), ("CMT221 考试\n12月28日 9:00 由 DK1 改为 DK3", "CMT221 考试", "DK3"),
                    ("Guest talk\n22 December, 3 pm\nThe library opens late that day", "Guest talk", ""), ("组会\n12月23日 上午9点\n先把第二层的数据整理好", "组会", ""),
                })
                    if (ImageEvents.Find(notice, today, "text").First is var got && (got?.Title != title || (got?.Place ?? "") != place)) wrong.Add($"{title} @{place} -> {got?.Title} @{got?.Place}");
                foreach (var (notice, name) in new[]
                {
                    ("数据结构课调课通知\n原定12月22日下午2点的课改到12月24日下午4点", "数据结构课"), ("期末考试地点变更\nCMT221 12月28日 9:00 由 DK1 改为 DK3", "期末考试"), ("实验室开放时间调整\n12月21日起改为上午10点到下午6点", "实验室开放时间"),
                    ("讲座时间调整\n12月21日改到上午10点", "讲座"),
                    ("Dear students,\nthe class on 22 December, 2 pm is moved to 4 pm", null), ("12月22日的课改到12月24日", null),
                })
                    if (ImageEvents.NameAbove(notice, today) != name) wrong.Add($"above: {name} -> {ImageEvents.NameAbove(notice, today)}");
                foreach (var (said, asks) in new[]
                {
                    ("Assignment 2 is due on 22 December, 11.59 pm. Submit on the portal.", false), ("The lab report is due Friday", false), ("Is the quiz on Friday", true), ("what is due on Friday", true),
                    ("Our tutorials are cancelled this week", false), ("does the library open on Sunday", true), ("which one is closer", true), ("the quiz is on Friday?", true),
                })
                    if (CogniCustosRuntime.AsksByForm(said) != asks) wrong.Add("asks: " + said);

                var (d1, d2) = (DateTime.Today.AddDays(8), DateTime.Today.AddDays(9));
                string Zh(DateTime d) => $"{d.Month}月{d.Day}日";
                string En(DateTime d) => d.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
                static string Cards(CogniCustosRuntime r) => string.Join("; ", r.Gate.Pending().Select(p => System.Text.Json.JsonDocument.Parse(p.Payload).RootElement)
                    .Select(e => string.Join(" ", new[] { "title", "date", "start", "end", "due", "place" }.Select(k => e.TryGetProperty(k, out var v) ? v.ToString() : "").Where(v => v.Length > 0))));
                // what is called off stands before the word, whatever name the model gave (1.5B, 12-17)
                foreach (var (said, title, thing) in new[]
                {
                    ("老师通知：明天的小测取消，下周再说", "下周再说", "小测"), ("老师通知：明天的小测取消，下周再说", "", "小测"), ("周五的讲座已经取消了，大家不用来", "", "讲座"), ("周五的讲座已经取消了", "", "讲座"), ("把周五的讲座取消了", "", "讲座"),
                    ("Our lab session on 22 December is cancelled. We will meet next week.", "", "lab session"), ("取消了周五的讲座", "讲座", "讲座"), ("把明天的小组会删掉", "小组会", "小组会"), ("小组会不去了", "小组会", "小组会"),
                })
                    if (CogniCustosRuntime.DeleteThingForTests(said, title) is var got && got != thing) wrong.Add($"called off: {thing} -> {got}");

                // the built-in model is asked no small questions: the first and the last line show that nothing in it is the student's
                foreach (var (notice, frame, card) in new[]
                {
                    ($"同学们好，\n{Zh(d1)}停课一天。\n请互相转告。", Frame("ask"), ""), ($"Dear students,\nThere will be no class on {En(d1)}.\nThank you.", Frame("supply", "There will be no class"), ""),
                    ($"Kelas ganti CMT221\n{En(d1)}, 10 am\nDewan Kuliah 2", Frame("add", "Dewan Kuliah"), $"CMT221 Kelas ganti {d1:yyyy-MM-dd} 10:00 11:00 Dewan Kuliah 2"),
                    ($"各位组员：\n初稿请在{Zh(d1)}前发到群里。\n谢谢大家！", Frame("add", "初稿"), $"初稿 {d1:yyyy-MM-dd}"),
                })
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("throw", frame, "builtin:pick-test"));
                    var reply = await runtime.ChatReplyAsync(notice);
                    if (Cards(runtime) != card || !reply.ByProgram || reply.Answer.Contains("几点") || reply.Answer.Contains("What time")) wrong.Add($"built-in, {notice.Split('\n')[0]} -> {Cards(runtime)} | {reply.Route?.Basis} {reply.Answer}");
                }

                CogniCustosRuntime Own2(string frame, string where = "plan", params string[] own)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.AddModel(new GuideModel("""{"about_app": false}""", frame, where: where) { OwnLines = own });
                    return runtime;
                }

                var sat = DateTime.Today.AddDays(12 - ((int)DateTime.Today.DayOfWeek + 6) % 7);   // the Saturday of next week
                // who sent it is no name; a line the program has no name for is shown to the model; "the midterm review session is on" is a review session; a
                // question that draws the readers in is the notice's, whoever the model says asks it
                foreach (var (notice, named, card) in new[]
                {
                    ($"宿舍通知\n{Zh(d1)}上午九点到十一点停水，请提前储水。\n有事找楼层长。", "宿舍通知", $"停水 {d1:yyyy-MM-dd} 09:00"),
                    ($"帮我加进日历\n各位同学，\n{Zh(d1)}下午三点在学生活动中心有编程比赛说明会，中途有茶歇。", "编程比赛说明会", $"编程比赛说明会 {d1:yyyy-MM-dd} 15:00"),
                    ($"put it in my calendar please\nDear all,\nThe midterm review session is on {En(d1)}, 10am to 12pm, DK3.", "midterm", $"midterm review session {d1:yyyy-MM-dd} 10:00"),
                    ($"想提高口语吗？\n{Zh(d1)}晚上七点，英语角，学生活动中心二楼，欢迎参加。", "英语角", $"英语角 {d1:yyyy-MM-dd} 19:00"),
                    ($"{Zh(d1)}下午四点摄影社招新，图书馆门口。\n你会来吗？", "摄影社招新", $"摄影社招新 {d1:yyyy-MM-dd} 16:00"),
                    ($"后勤处公告\n{Zh(d1)}晚上十点到次日早上六点停电，请关好电器。", "停电", $"停电 {d1:yyyy-MM-dd} 22:00 23:59"),
                    ($"Library notice\nThe 24-hour study area will be closed on {En(d1)}, 8 am to 12 pm, for cleaning.", "Library notice The 24-hour study area", $"24-hour study area will be closed {d1:yyyy-MM-dd} 08:00 12:00"),
                    ($"Notice:\nThe final year project briefing for new supervisors is on {En(d1)}, 3 pm, DK2.", "final year project briefing for new", $"final year project briefing for new supervisors {d1:yyyy-MM-dd} 15:00"),
                    // the program's own name ends at its last word that names something (3B 12-19: "library closes at")
                    ($"Library notice\nThe library closes at 6 pm on {En(d1)}.\nPlan your visit", "Library notice", $"library closes {d1:yyyy-MM-dd} 18:00"),
                    // the program's own name for it: 本周六 and 下周六 go whole, and what is held somewhere is named after 有 (3B 12-19: "本 在操场有迎新晚会彩排")
                    ($"学生会通知\n下周六（{Zh(sat)}）下午两点在操场有迎新晚会彩排，请演员提前半小时到。", "学生会通知", $"迎新晚会彩排 {sat:yyyy-MM-dd} 14:00"),
                })
                {
                    var asked = Own2(Frame("add", named), "plan", notice.Split('\n')[0], notice.Split('\n')[^1]);
                    var said = await asked.ChatReplyAsync(notice);
                    if (!Cards(asked).StartsWith(card, StringComparison.Ordinal)) wrong.Add($"{notice.Split('\n')[0]} -> {Cards(asked)} {said.Route?.Basis} {said.Answer.Split('\n')[0]}");
                    // an end on the next day is said, and is no guess
                    if (card.EndsWith("23:59", StringComparison.Ordinal) && (!said.Answer.Contains("第二天 06:00") || said.Answer.Contains("估的") || said.Answer.Contains("没有算进来"))) wrong.Add("next day -> " + said.Answer);
                }

                // a stretch of days takes no hour from another sentence (the reading room's 22:00 became the start of the closing, 3B 12-17): the hour is asked for
                var closing = Own2(Frame("add", "闭馆"), "plan");
                var when = await closing.ChatReplyAsync($"图书馆通知\n{Zh(d1)}到{Zh(d2)}闭馆，还书请放到大门口的还书箱。\n自习室照常开放，晚上十点关门。");
                if (Cards(closing).Length > 0 || !when.Answer.Contains("闭馆") || when.Answer.Contains("到 闭馆") || when.Actions is not { Count: > 0 }) wrong.Add($"closing -> {Cards(closing)} {when.Answer} [{string.Join(" | ", when.Choices ?? [])}]");
                // the 7B read a notice on one line as something to do now, and one that calls something off as talk
                var now = Own2(Frame("add", "数据库讲座"), "reply");
                await now.ChatReplyAsync($"教务处通知：{Zh(d1)}下午2点数据库讲座，一楼报告厅");
                if (!Cards(now).StartsWith($"数据库讲座 {d1:yyyy-MM-dd} 14:00")) wrong.Add("one line, reply -> " + Cards(now));
                var off = Own2(Frame("chat"), "reply");
                var gone = await off.ChatReplyAsync("老师通知：明天的小测取消，下周再说");
                if (Cards(off).Length > 0 || !gone.ByProgram) wrong.Add($"called off -> {Cards(off)} {gone.Route?.Basis} {gone.Answer}");
                // the 3B read a hand-in on one line as an answer to something, and the answer told the student to look at the portal
                var hand = Own2(Frame("supply", "Assignment 2"));
                var handed = await hand.ChatReplyAsync($"Reminder: Assignment 2 is due on {En(d1)}, 11.59 pm. Submit on the portal.");
                if (!Cards(hand).StartsWith("Assignment 2 ") || !Cards(hand).Contains($"{d1:yyyy-MM-dd}")) wrong.Add($"due on one line -> {Cards(hand)} {handed.Route?.Basis} {handed.Answer}");

                // the 7B said the student wrote the heading
                var heading = Own2(Frame("add", "Kelas ganti CMT221"), "plan", "Kelas ganti CMT221");
                await heading.ChatReplyAsync($"Kelas ganti CMT221\n{En(d1)}, 10 am\nDewan Kuliah 2");
                if (!Cards(heading).Contains("Kelas ganti") || !Cards(heading).Contains("CMT221") || !Cards(heading).EndsWith($" {d1:yyyy-MM-dd} 10:00 11:00 Dewan Kuliah 2")) wrong.Add("a heading -> " + Cards(heading));

                // "Tutorial moved to 22 December" has no "is": a move all the same, whatever the model read. Read as a change it went to the tool loop,
                // which put down an entry under a name of its own (3B, 12-19)
                foreach (var act in new[] { "change", "supply", "add" })
                {
                    var moved = Own2(Frame(act, "Tutorial"), "plan", "Any questions, ask the tutor.");
                    var none = await moved.ChatReplyAsync($"Tutorial moved to {En(d1)}, 9am, CS lab 2.\nAny questions, ask the tutor.");
                    if (none.Actions?.FirstOrDefault(a => a.Id.EndsWith("c1:new")) is not { } fresh || !none.ByProgram || !none.Answer.Contains("Tutorial") || Cards(moved).Length > 0)
                    { wrong.Add($"moved, {act} -> {none.Answer} {none.Route?.Basis} {Cards(moved)}"); continue; }
                    await moved.ChatChoiceAsync(fresh.Id, fresh.Label);
                    if (!Cards(moved).StartsWith($"Tutorial {d1:yyyy-MM-dd} 09:00")) wrong.Add($"moved, {act}, 新加一条 -> {Cards(moved)}");
                }

                // a change of one half of it: 新加一条 keeps the other half as it was
                foreach (var (notice, name, card) in new[]
                {
                    ($"数据结构课调课通知\n原定{Zh(d1)}下午2点的课改到{Zh(d2)}下午4点", "数据结构课", $"数据结构课 {d2:yyyy-MM-dd} 16:00"), ($"期末考试地点变更\nCMT221 {Zh(d1)} 9:00 由 DK1 改为 DK3", "期末考试", $"期末考试 {d1:yyyy-MM-dd} 09:00 10:00 DK3"),
                    ($"{Zh(d1)}的组会从下午2点改到4点", "组会", $"组会 {d1:yyyy-MM-dd} 16:00"),
                })
                {
                    var runtime = Own2(Frame("change", name));
                    var none = await runtime.ChatReplyAsync(notice);
                    if (none.Actions?.FirstOrDefault(a => a.Id.EndsWith("c1:new")) is not { } add || !none.Answer.Contains(name)) { wrong.Add($"{name}, not there -> {none.Answer} {none.Route?.Basis} {Cards(runtime)}"); continue; }
                    await runtime.ChatChoiceAsync(add.Id, add.Label);
                    if (!Cards(runtime).StartsWith(card)) wrong.Add($"{name}, 新加一条 -> {Cards(runtime)}");
                }

                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });
    }
}
