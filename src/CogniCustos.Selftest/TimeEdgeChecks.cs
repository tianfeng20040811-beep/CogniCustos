using System.Text.RegularExpressions;
using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24, a look at everything with a date, a time or a reminder in it: what the edges of a day and of a computer's settings do.</summary>
internal static partial class Program
{
    private static async Task TimeEdgeChecksAsync()
    {
        await Check("time edges: a portal deadline at 12:00 AM is a task for the day before at 23:59, and later reads ask nothing about it", async () =>
        {
            var now = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(8));
            using var server = new RoutedStubServer(new());
            void Portal(string day, string? due)
            {
                server.Routes["/calendar/view.php?view=month"] = (200, Html, MonthPage((day, "mod_assign", "due", "/mod/assign/view.php?id=91", "Essay is due")), null);
                server.Routes["/mod/assign/view.php"] = (200, Html, "<html><body><table>" + (due is null ? "" : $"<tr><th>Due date</th><td>{due}</td></tr>")
                    + "<tr><td>Submission status</td><td>No submissions have been made yet</td></tr></table></body></html>", null);
            }

            server.Routes["/my/"] = (200, Html, """<html><body><a href="/calendar/view.php?view=month">Calendar</a><a href="/course/view.php?id=5">ABC101</a></body></html>""", null);
            server.Routes["/calendar/view.php?view=upcoming"] = (200, Html, "<html><body><p>Nothing upcoming here.</p></body></html>", null);
            server.Routes["/course/view.php"] = (200, Html, CoursePage("ABC101", ("assign", 91, "Essay", "Assignment")), null);
            Portal("2026-12-12", "Saturday, 12 December 2026, 12:00 AM");
            var seed = server.BaseIp + "/my/";
            var problems = new List<string>();
            void Expect(string what, object? got, object? want) { if (!Equals(got, want)) problems.Add($"{what}: {got ?? "none"} (want {want ?? "none"})"); }

            PortalService Service(PortalRig rig) => new(rig.Session, () => ["127.0.0.1"], rig.Runtime.Tasks, rig.Runtime.Schedule, rig.Gate,
                rig.Runtime.Knowledge, rig.FilesDir, rig.DbPath, rig.Runtime.Raw, throttle: PortalThrottle.None, clock: () => now);
            Proposal? Waiting(PortalRig rig) => rig.Gate.Pending().SingleOrDefault(p => p.Tag == PortalProposals.Tag);

            using (var rig = new PortalRig("portal-midnight"))
            {
                var portal = Service(rig);
                async Task<string> Stored()
                {
                    var tasks = await rig.Runtime.Tasks.ListAsync();
                    var blocks = await rig.Runtime.Schedule.ListRangeAsync("2026-12-01", "2026-12-31");
                    return string.Join(",", tasks.Select(t => t.Due)) + " / " + string.Join(",", blocks.Select(b => b.Date));
                }

                await portal.ScanAsync(seed);
                var card = Waiting(rig);
                var was = PromptLanguage.Code;
                try
                {
                    // the card says what is written, and the portal's own words behind it
                    foreach (var (code, first, second) in new[] { ("zh", "12月11日", "门户写的是"), ("en", "11 Dec", "the portal says") })
                    {
                        PromptLanguage.Set(code);
                        var line = card is null ? string.Empty : ChangeRenderer.Describe(card.Changes[0]).Line ?? string.Empty;
                        if (!line.Contains(first, StringComparison.Ordinal) || !line.Contains("23:59", StringComparison.Ordinal)
                            || line.IndexOf(second, StringComparison.Ordinal) is var at && (at < 0 || !line[at..].Contains("12", StringComparison.Ordinal) || !line[at..].Contains("00:00", StringComparison.Ordinal)))
                            problems.Add($"{code} card: '{line}'");
                    }
                }
                finally { PromptLanguage.Set(was); }

                Expect("confirmed", card is not null && portal.Confirm(card.Id).Ok, true);
                Expect("stored", await Stored(), "2026-12-11 23:59 / 2026-12-11");
                // on the 11th it is due today, and just after midnight it is no longer "due today"
                var tasks = await rig.Runtime.Tasks.ListAsync();
                Expect("on the 11th", ReminderRules.Attention(tasks, [], new DateTime(2026, 12, 11, 10, 0, 0)).SingleOrDefault()?.Phase, ReminderRules.DueToday);
                Expect("on the 12th", ReminderRules.Attention(tasks, [], new DateTime(2026, 12, 12, 0, 30, 0)).Count, 0);

                Expect("the same page again", (await portal.ScanAsync(seed)).Counts.Cards, 0);
                Portal("2026-12-12", null);   // the assignment page gives no time this once
                Expect("a page without the time", (await portal.ScanAsync(seed)).Counts.Cards, 0);

                Portal("2026-12-15", "Tuesday, 15 December 2026, 12:00 AM");
                Expect("moved", (await portal.ScanAsync(seed)).Counts.TimeChanged, 1);
                Expect("mine is not shown as another time", portal.CardFacts([Waiting(rig)?.Id ?? ""]).Values.SingleOrDefault()?.MineDue, null);
                Expect("moved, confirmed", Waiting(rig) is { } moved && portal.Confirm(moved.Id).Ok, true);
                Expect("stored after the move", await Stored(), "2026-12-14 23:59 / 2026-12-14");

                // a task written before 12-24 has the portal's 00:00 itself, read as that whole day: asked once, and a "no" stands
                ExecSql(rig.DbPath, "UPDATE tasks SET due = '2026-12-15 00:00' WHERE archived_at IS NULL;");
                Expect("an old task", (await portal.ScanAsync(seed)).Counts.TimeChanged, 1);
                Expect("still one card", (await portal.ScanAsync(seed)).Counts.TimeChanged, 0);
                Expect("no", Waiting(rig) is { } asked && portal.Decline(asked.Id).Ok, true);
                Expect("after the no", (await portal.ScanAsync(seed)).Counts.Cards, 0);
            }

            // a task of the student's own with that name: the 12th is another day than the portal's midnight, the 11th is the same
            foreach (var (own, cards) in new[] { ("2026-12-12", 1), ("2026-12-11", 0) })
            {
                Portal("2026-12-12", "Saturday, 12 December 2026, 12:00 AM");
                using var rig = new PortalRig("portal-midnight-own");
                await rig.Runtime.Tasks.AddPlannedAsync("ABC101 · Essay", own, "short", null);
                await Service(rig).ScanAsync(seed);
                Expect($"own task on {own}", rig.Gate.Pending().Count(p => p.Tag == PortalProposals.Tag), cards);
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("time edges: 12点 with no half of the day is noon (22a K1), 凌晨12点 is 0:00, and a night's 12 o'clock is not taken for noon", () =>
        {
            var today = new DateTime(2026, 12, 10);
            var problems = new List<string>();
            foreach (var (text, want) in new[]
            {
                ("明天12点开会", "2026-12-11 12:00-13:00"), ("明天十二点半吃饭", "2026-12-11 12:30-13:30"), ("周五12点一刻见老师", "2026-12-11 12:15-13:15"),
                ("周五12点开会", "2026-12-11 12:00-13:00"), ("周五十二点开会", "2026-12-11 12:00-13:00"), ("明天二十二点开会", "2026-12-11 22:00-23:00"),
                ("明天中午12点开会", "2026-12-11 12:00-13:00"), ("明天下午12点半开会", "2026-12-11 12:30-13:30"),
                ("12月15日凌晨12点的航班", "2026-12-15 00:00-01:00"), ("12月15日凌晨两点的航班", "2026-12-15 02:00-03:00"),
                // still asked, or read by the rules for spans and deadlines
                ("今晚12点看直播", "2026-12-10 00:00-01:00"), ("明天3点开会", "2026-12-11 ask"), ("明天12点前到学校", "2026-12-11 ask"), ("明天12点半前到学校", "2026-12-11 ask"), ("明天11点到12点开会", "2026-12-11 ask"),
                ("周五晚上9点到12点复习", "2026-12-11 21:00-23:59"), ("周五晚上10点到凌晨12点半复习", "2026-12-11 22:00-23:59"), ("明天上午10点到12点上课", "2026-12-11 10:00-12:00"),
            })
            {
                var read = IntentFrame.Read(new IntentFrameValue("add", "event", [], false, "", "", "", ""), text, today, fresh: true);
                var got = $"{read.Date:yyyy-MM-dd} " + (read.Start is not null && !read.AmPmUnclear ? $"{read.Start}-{read.End}" : read.TimeUnread || read.AmPmUnclear ? "ask" : "no time");
                if (got != want) problems.Add($"'{text}': {got} (want {want})");
            }

            // the buttons of "is it morning or afternoon?" both read a 12
            foreach (var (afternoon, want) in new[] { (false, "12:00"), (true, "12:00") })
                if (IntentFrame.WithPeriod("12点", afternoon, false)?.Start is var got && got != want) problems.Add($"12点, afternoon {afternoon}: {got ?? "none"}");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("time edges: the 12 o'clock of a night (ruling of 12-24): a deadline is that day at 23:59, anything else 00:00 of the next day, said in the answer and on the card", async () =>
        {
            var problems = new List<string>();
            foreach (var (text, want) in new[]
            {
                ("今晚12点看直播", "今晚12点 00:00"), ("今晚十二点半看直播", "今晚十二点半 00:30"), ("今晚12:00看直播", "今晚12:00 00:00"), ("明晚12点看球", "明晚12点 00:00"),
                ("明天晚上12点看球", "晚上12点 00:00"), ("周五晚12点看球", "晚12点 00:00"), ("今晚和小明12点看球", "今晚12点 00:00"), ("今晚凌晨12点的航班", "今晚12点 00:00"),
                ("改到今晚12点", "今晚12点 00:00"), ("今晚12点整熄灯", "今晚12点整 00:00"), ("今晚12点前交作业", "今晚12点 00:00 before"), ("今晚 12:30 之前交", "今晚12:30 00:30 before"),
                ("watch the stream tonight at 12", "tonight at 12 00:00"), ("call at 12:30am tonight", "12:30am tonight 00:30"), ("stream at midnight tonight", "midnight tonight 00:00"),
                ("submit it by midnight tonight", "midnight tonight 00:00 before"), ("submit it tonight before 12", "tonight before 12 00:00 before"),
                // another time of the day, a span, or two times: the other rules
                ("明天12点开会", ""), ("明天凌晨12点的航班", ""), ("今晚10点到12点复习", ""), ("复习到今晚12点", ""), ("今晚12点到1点看球", ""), ("把今晚的聚餐改到中午12点", ""),
                ("今晚8点吃饭，12点睡觉", ""), ("今晚12点看直播，明天3点开会", ""), ("晚饭12点吃", ""), ("今晚12号楼见", ""), ("今晚12个人吃饭", ""), ("lunch at 12", ""), ("tonight at 12 pm", ""),
                ("tonight 12 people come", ""), ("tonight 9 to 12", ""), ("revise until midnight tonight", ""), ("open 9 to 12 tonight", ""), ("", ""),
                ("tonight 12:30 stream", "tonight 12:30 00:30"), ("stream at 12 tonight", "12 tonight 00:00"),
            })
            {
                var got = SpokenTimes.NightTwelve(text) is { } n ? $"{n.Text} {n.Time}{(n.Before ? " before" : "")}" : "";
                if (got != want) problems.Add($"NightTwelve('{text}') = '{got}', want '{want}'");
            }

            var ten = new DateTime(2026, 12, 10);
            var twelve = new SpokenTimes.NightHour("今晚12点", "00:00", false);
            if (SpokenTimes.OnNight(twelve, ten) != (ten.AddDays(1), "00:00")) problems.Add("an entry is not on the next day");
            if (SpokenTimes.OnNight(twelve, ten, deadline: true) != (ten, "23:59")) problems.Add("a deadline is not on the day said");
            if (SpokenTimes.OnNight(twelve with { Time = "00:30" }, ten, deadline: true) != (ten.AddDays(1), "00:30")) problems.Add("a deadline at half past");

            // whole turns, at 21:00 on Thursday the 10th: no question whether it is morning, and none that it has passed
            async Task Talk(string code, string[] frames, params (string Sentence, string Card, string? Told)[] turns)
            {
                var folder = Path.Combine(AppContext.BaseDirectory, "night-" + Guid.NewGuid().ToString("N")[..6]);
                var language = PromptLanguage.Code;
                try
                {
                    PromptLanguage.Set(code);
                    var runtime = CogniCustosRuntime.Create(folder);
                    runtime.FrameClock = () => new DateTime(2026, 12, 10, 21, 0, 0);
                    runtime.AddModel(new FrameModel(frames));
                    foreach (var (sentence, want, told) in turns)
                    {
                        var reply = await runtime.ChatReplyAsync(sentence);
                        var last = runtime.Gate.Pending().OrderByDescending(p => p.CreatedAt).FirstOrDefault();
                        var card = last is null ? "none" : string.Join(" ", new[] { "title", "date", "start", "end" }.Select(k => JsonDocument.Parse(last.Changes[0].Payload).RootElement.GetProperty(k).GetString()));
                        if (card != want) problems.Add($"{sentence}: card '{card}', want '{want}' ({reply.Answer})");
                        if (told is not null && !reply.Answer.Contains(told, StringComparison.Ordinal)) problems.Add($"{sentence}: answered '{reply.Answer}', without '{told}'");
                        if (told is null && (reply.Answer.Contains("算到", StringComparison.Ordinal) || reply.Answer.Contains("上午", StringComparison.Ordinal))) problems.Add($"{sentence}: answered '{reply.Answer}'");
                        if (told is not null && last?.Summary.Contains(told, StringComparison.Ordinal) == false && turns[0].Sentence == sentence) problems.Add($"{sentence}: the card does not say which day it is: {last.Summary}");
                    }
                }
                finally
                {
                    PromptLanguage.Set(language);
                    try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
                }
            }

            await Talk("zh", [J("add", title: "看直播"), J("supply"), J("supply"), J("supply")],
                ("今晚12点看直播", "看直播 2026-12-11 00:00 01:00", "「今晚12点」算到 12月11日"),
                ("改到明晚12点", "看直播 2026-12-12 00:00 01:00", "「明晚12点」算到 12月12日"),
                ("改成下午3点", "看直播 2026-12-12 15:00 16:00", null));
            // no day said: the day is asked, not the half of the day
            await Talk("zh", [J("add", title: "看球"), J("supply"), J("supply")], ("帮我加一个日程：晚上12点看球", "none", null), ("明天", "看球 2026-12-12 00:00 01:00", "「晚上12点」算到 12月12日"));
            // the name taken from the sentence has no clock time in it
            foreach (var (text, title) in new[] { ("今晚12点看直播", "看直播"), ("今晚12点半看直播", "看直播"), ("今晚12:00看直播", "看直播"), ("明天12点开会", "开会"), ("周五十二点开会", "开会") })
                if (CogniCustosRuntime.TitleFromSentenceForTests(text) != title) problems.Add($"the name of '{text}' is '{CogniCustosRuntime.TitleFromSentenceForTests(text)}'");
            await Talk("en", [J("add", title: "stream")], ("add stream tonight at 12", "stream 2026-12-11 00:00 01:00", "\"tonight at 12\" is 00:00 on"));

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("time edges: a hand-in by the 12 o'clock of a night (real window, 12-24): the card at once, due that day at 23:59, and no piece of the time left in the name", async () =>
        {
            var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "by12-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            try
            {
                // at 21:00 on Thursday the 10th; the name is what the model copied, with and without the pieces of the time, under each act a small model gives
                var cases = new[]
                {
                    ("zh", "今晚12点前交心理学论文，帮我记上", new[] { "交心理学论文", "今晚12点前交心理学论文", "12点前交心理学论文", "心理学论文", "" }, "心理学论文", "2026-12-10 23:59"),
                    ("zh", "今晚十二点之前交心理学论文", ["交心理学论文", "十二点之前交心理学论文", ""], "心理学论文", "2026-12-10 23:59"),
                    ("zh", "明晚12点前要交实验报告", ["交实验报告", "明晚12点前要交实验报告", ""], "实验报告", "2026-12-11 23:59"),
                    ("zh", "今天半夜12点前把作业交上去", ["把作业交上去", "作业", "半夜12点前把作业交上去"], "作业", "2026-12-10 23:59"),
                    ("zh", "心理学论文今晚12点截止", ["心理学论文", "心理学论文今晚12点截止", "心理学论文12点截止"], "心理学论文", "2026-12-10 23:59"),
                    ("en", "Submit my reflection essay by 12 tonight.", ["Submit my reflection essay", "Submit my reflection essay by 12", "Submit my reflection essay by 12 tonight", "reflection essay"], "reflection essay", "2026-12-10 23:59"),
                    ("en", "Submit my reflection essay before midnight tonight", ["Submit my reflection essay before midnight", "Submit my reflection essay"], "reflection essay", "2026-12-10 23:59"),
                    ("en", "Submit my reflection essay before midnight", ["Submit my reflection essay before midnight", "Submit my reflection essay"], "reflection essay", "2026-12-10 23:59"),
                    ("en", "Hand in the lab report tonight by 12", ["Hand in the lab report by 12", "Hand in the lab report tonight by 12", "lab report"], "lab report", "2026-12-10 23:59"),
                    ("en", "The lab report is due at midnight tonight", ["The lab report", "The lab report is due at midnight"], "lab report", "2026-12-10 23:59"),
                    ("en", "Submit my reflection essay by 5 pm tomorrow", ["Submit my reflection essay by 5 pm", "Submit my reflection essay by", "Submit my reflection essay"], "reflection essay", "2026-12-11 17:00"),
                    ("zh", "明天下午5点前交心理学论文", ["下午5点前交心理学论文", "交心理学论文", ""], "心理学论文", "2026-12-11 17:00"),
                };
                foreach (var code in new[] { "zh", "en" })
                {
                    PromptLanguage.Set(code);
                    var turns = cases.Where(c => c.Item1 == code).SelectMany(c => c.Item3.Select(name => (Case: c, Act: "add", Name: name)).Concat(new[] { "supply", "ask", "chat" }.Select(act => (Case: c, Act: act, Name: c.Item3[0]))));
                    await Parallel.ForEachAsync(turns, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (turn, _) =>
                    {
                        var ((_, sentence, _, title, due), act, name) = turn;
                        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        runtime.FrameClock = () => new DateTime(2026, 12, 10, 21, 0, 0);
                        runtime.AddModel(new FrameModel([J(act, title: name), J(act, title: name), J(act, title: name)]));
                        var reply = await runtime.ChatReplyAsync(sentence);
                        var card = runtime.Gate.Pending().FirstOrDefault() is { Changes: [{ Target: "tasks.add" } c] } ? Card(c.Payload) : (Title: "none", Due: reply.Answer.ReplaceLineEndings(" "));
                        if (card.Due != due || !card.Title.Contains(title, StringComparison.Ordinal) || Regex.IsMatch(card.Title, @"\d|[点晚夜前]|tonight|midnight|\bby\b|before|due"))
                            problems.Add($"{act}, '{name}' of '{sentence}': '{card.Title}', {card.Due}");
                    });

                    // asked about, moved, dropped, a text to write, talk with something else in it: no task out of these, whatever act is given
                    var others = code == "zh"
                        ? new[] { "今晚12点前要交什么？", "作业今晚12点前交来得及吗", "心理学论文改到今晚12点前交", "今晚12点前交的论文不用交了", "今晚12点前要交论文，帮我写个大纲", "论文今晚12点前交，我好慌" }
                        : ["What do I have to submit before midnight?", "I don't have to submit the essay by midnight tonight any more", "Move the essay, it is now due by midnight tonight", "I have to submit my essay by midnight tonight, write me an outline", "My essay is due by midnight tonight, I'm so stressed"];
                    await Parallel.ForEachAsync(others.SelectMany(o => new[] { "ask", "chat" }.Concat(o.Contains('慌') || o.Contains("stressed", StringComparison.Ordinal) ? [] : new[] { "supply" }).Select(act => (o, act))), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (turn, _) =>
                    {
                        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        runtime.FrameClock = () => new DateTime(2026, 12, 10, 21, 0, 0);
                        runtime.AddModel(new FrameModel([J(turn.act), J(turn.act), J(turn.act)]));
                        await runtime.ChatReplyAsync(turn.o);
                        if (runtime.Gate.Pending() is [{ } made, ..]) problems.Add($"{turn.act} of '{turn.o}' put down: {made.Changes[0].Payload}");
                    });
                }

                // the names the program takes from a sentence, or cleans: an event's as well, and a 前 or a by that belongs to the name stays
                PromptLanguage.Set("zh");
                foreach (var (text, want) in new[]
                {
                    ("周五前到图书馆还书", "到图书馆还书"), ("明天下午3点前寄快递", "寄快递"), ("今晚和小明12点看球", "和小明看球"), ("明天前台值班", "前台值班"), ("周五前端作业评审", "前端作业评审"), ("Return the book by Friday", "Return the book"),
                })
                    if (CogniCustosRuntime.TitleFromSentenceForTests(text) is var name && name.Replace("  ", " ") != want) problems.Add($"the name of '{text}': '{name}', want '{want}'");
            }
            finally
            {
                PromptLanguage.Set(language);
                try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
            }

            foreach (var p in problems.Order(StringComparer.Ordinal)) Console.WriteLine("      " + p);
            return problems.IsEmpty;

            static (string Title, string Due) Card(string payload)
            {
                var root = JsonDocument.Parse(payload).RootElement;
                return (root.GetProperty("title").GetString()!, root.GetProperty("due").GetString()!);
            }
        });

        await Check("everyday sentences (real window, W20, 12-24): an hour in the next clause, a due day put later, what is done with the thing, the place, and every day", async () =>
        {
            var problems = new System.Collections.Concurrent.ConcurrentBag<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "w20-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            try
            {
                // Thursday 24 December, 21:00; the name is what a small model copied; "?" at the front of what is wanted: the question it asks
                var cases = new (string Sentence, string[] Names, string Place, string Want)[]
                {
                    ("1月3号回家，早上七点四十的火车，记一下", ["回家", "火车", "早上七点四十的火车", ""], "", "回家|2027-01-03 07:40|"),
                    ("早上七点四十的火车，1月3号回家", ["回家", "火车"], "", "回家|2027-01-03 07:40|"),
                    ("1月3号坐早上七点四十的火车回家", ["回家"], "", "回家|2027-01-03 07:40|"),
                    ("1月3号坐早上七点四十的火车回家", [""], "", "坐火车回家|2027-01-03 07:40|"),
                    ("周六和小李吃饭，中午12点见面", ["和小李吃饭", ""], "", "和小李吃饭|2026-12-26 12:00|"),
                    ("1月3号早上回家，七点四十的火车", ["回家", "火车"], "", "回家|2027-01-03 07:40|"),
                    ("周六晚上看电影，八点开始", ["看电影", ""], "", "看电影|2026-12-26 20:00|"),
                    ("我周五下午三点有个面试，帮我放进去", ["有个面试", "面试"], "", "面试|2026-12-25 15:00|"),
                    ("下下周二上午九点体检，要空腹", ["体检"], "要空腹", "体检|2027-01-05 09:00|"),
                    ("周六早上有课，八点看电影", ["看电影", "有课"], "", "看电影|2026-12-26 20:00|"),   // 12-25: a film at eight is in the evening, and the hour is its own
                    ("明天开组会，下午三点体检", ["组会"], "", "?组会"),
                    ("老师说作业延到周日晚上十一点五十九", ["作业", "作业延到周日晚上十一点五十九", "老师说作业延到周日", ""], "", "作业|due 2026-12-27 23:59|"),
                    ("数据库作业延到周日", ["数据库作业", ""], "", "数据库作业|due 2026-12-27|"),
                    ("明天中午12点前要把表交给辅导员", ["表", "把表交给辅导员", ""], "", "把表交给辅导员|due 2026-12-25 12:00|"),
                    ("星期六早上九点半到十一点，图书馆讨论室2，和小组对PPT", ["图书馆讨论室2，和小组对PPT", "和小组对PPT", ""], "图书馆讨论室2", "和小组对PPT|2026-12-26 09:30|图书馆讨论室2"),
                    ("提醒我每天晚上十点吃药", ["每天 吃药", "吃药", "每天晚上十点吃药", ""], "", "吃药|2026-12-24 22:00|每天重复"),
                    ("提醒我每天早上八点吃药", ["吃药", "每天早上八点吃药"], "", "吃药|2026-12-25 08:00|每天重复"),
                    ("提醒我每天十点吃药", ["吃药"], "", "?上午还是下午"),
                    ("I'm going home on 3 January, the train leaves at 7:40 am", ["going home", "train", ""], "", "going home|2027-01-03 07:40|"),
                    ("My train home is on 3 January at 7:40 am, please put it in.", ["train home"], "", "train home|2027-01-03 07:40|"), ("My train home is on 3 January at 7:40 am, please put it in.", ["My train home"], "", "train home|2027-01-03 07:40|"),
                    ("The essay is extended to Sunday 11:59 pm", ["The essay", "essay is extended to Sunday 11:59 pm", ""], "", "essay|due 2026-12-27 23:59|"),
                    ("The lab report is now due on Sunday 11:59 pm instead of Friday", ["The lab report", "lab report"], "", "?\"lab report\" is not in your calendar"),
                    ("Quiz next Tue 2pm, room B302, covers weeks 1 to 5", ["Quiz"], "room B302", "Quiz|2026-12-29 14:00|room B302"),
                    ("lunch with Amy this Sat 12:30 pm", ["lunch with Amy", "lunch with Amy this Saturday", ""], "", "lunch with Amy|2026-12-26 12:30|"),
                    ("Essay outline by Wed", ["Essay outline", ""], "", "Essay outline|due 2026-12-30|"),
                    ("Remind me to call my mum at 8 tonight", ["call my mum at 8", "call my mum at 8 tonight", "call my mum"], "call my mum", "?20:00 has passed"),
                    ("Remind me to call my mum at 11 tonight", ["call my mum at 11", "call my mum at 11 tonight", "call my mum", "Remind me to call my mum at 11", ""], "call my mum", "call my mum|2026-12-24 23:00|"),
                    ("Remind me to take my pills every night at 10", ["take my pills every night at 10", "take my pills", "take my pills every night", ""], "every night", "take my pills|2026-12-24 22:00|Daily repeats"),
                    ("Call the bank at 9 tomorrow morning", ["Call the bank at 9 tomorrow morning", "Call the bank at 9", "Call the bank", ""], "", "Call the bank|2026-12-25 09:00|"),
                    ("Penang Hill hike this Saturday 8 am", ["Penang Hill hike"], "Penang Hill", "Penang Hill hike|2026-12-26 08:00|Penang Hill"),
                    ("Dentist this Saturday 10 to 11 in the morning", ["Dentist", "Dentist this Saturday"], "Saturday", "Dentist|2026-12-26 10:00|"),
                    ("周日之前把图书馆的书还了", ["图书馆的书", "把图书馆的书还了", ""], "", "把图书馆的书还了|due 2026-12-27|"),
                    ("课程论文延期到下周五下午五点", ["课程论文", ""], "", "课程论文|due 2027-01-01 17:00|"),
                    ("31号晚上跨年，七点半集合，体育馆门口", ["跨年", ""], "体育馆门口", "跨年|2026-12-31 19:30|体育馆门口"),
                    ("The history essay has been pushed to Sun 5pm", ["history essay", "The history essay", ""], "", "history essay|due 2026-12-27 17:00|"),
                    ("30号之前把奖学金材料交到学院办公室", ["奖学金材料", "把奖学金材料交到学院办公室", ""], "学院办公室", "把奖学金材料交到学院办公室|due 2026-12-30|"),
                    ("下个月3号下午三点体检，早上空腹去", ["体检"], "", "体检|2027-01-03 15:00|"),
                    ("Medical check-up on the 3rd of next month at 3 pm", ["Medical check-up", ""], "", "Medical check-up|2027-01-03 15:00|"),
                    ("Haircut the day after tomorrow, around 3 pm", ["Haircut the", "Haircut", "Haircut the day after tomorrow", ""], "", "Haircut|2026-12-26 15:00|"),
                    ("后天理发，大概下午三点", ["理发", ""], "", "理发|2026-12-26 15:00|"),
                    ("Hotpot with Ken at noon tomorrow", ["Hotpot with Ken", "Hotpot with Ken at noon", ""], "", "Hotpot with Ken|2026-12-25 12:00|"),
                    ("Final exam for Statistics: 12 January, 9 am, Hall 3", ["Final exam for Statistics", ""], "Hall 3", "Final exam for Statistics|2027-01-12 09:00|Hall 3"),
                    ("26号前交选课表", ["选课表", "交选课表", ""], "", "选课表|due 2026-12-26|"),
                    ("周六之前得把宿舍的电费交了", ["宿舍的电费", "把宿舍的电费交了", ""], "", "把宿舍的电费交了|due 2026-12-26|"),
                    ("The project report is due on Wed instead of Mon", ["project report", ""], "", "?is not in your calendar"),
                    ("Return the library books by Monday", ["Return the library books", "library books", ""], "", "Return the library books|due 2026-12-28|"),
                    ("明天下午五点前把校园卡还给室友", ["校园卡还给室友", "校园卡", "把校园卡还给室友", ""], "", "把校园卡还给室友|due 2026-12-25 17:00|"),
                    ("周六下午两点半，咖啡厅，和小李讨论PPT", ["讨论PPT", "和小李讨论PPT", ""], "咖啡厅", "和小李讨论PPT|2026-12-26 14:30|咖啡厅"),
                    ("Give the form to my advisor by 5pm tomorrow", ["Give the form to my advisor", "form", ""], "", "Give the form to my advisor|due 2026-12-25 17:00|"),
                    ("Hand the form to my advisor before 12 noon tomorrow", ["form", "Hand the form to my advisor", ""], "", "Hand the form to my advisor|due 2026-12-25 12:00|"),
                    ("Saturday 9:30 to 11 am, library discussion room 2, go through the slides with my group", ["library discussion room 2, go through the slides with my group", "go through the slides with my group"], "library discussion room 2", "go through the slides with my group|2026-12-26 09:30|library discussion room 2"),
                    ("Remind me to take my medicine every night at 10 pm", ["take my medicine", "take my medicine every night", ""], "", "take my medicine|2026-12-24 22:00|Daily repeats"),
                    // 34 sentences nobody had written before, built-in 1.5B, 12-24 04:07 (and others of the same kinds)
                    ("两周后的周四交毕设开题", ["交毕设开题", "毕设开题", ""], "", "毕设开题|due 2027-01-07|"),
                    ("两周后的周四下午三点毕设开题", ["毕设开题", ""], "", "毕设开题|2027-01-07 15:00|"),
                    ("三天后下午两点面试", ["面试", ""], "", "面试|2026-12-27 14:00|"),
                    ("10天后上午九点体检", ["体检", ""], "", "体检|2027-01-03 09:00|"),
                    ("一个星期以后晚上八点看话剧", ["看话剧", ""], "", "看话剧|2026-12-31 20:00|"),
                    ("essay due in two weeks", ["essay", "essay due", ""], "", "essay|due 2027-01-07|"),
                    ("Hand in the lab report in 5 days", ["Hand in the lab report", ""], "", "Hand in the lab report|due 2026-12-29|"),
                    ("Checkup in three weeks on Monday at 9 am", ["Checkup", ""], "", "Checkup|2027-01-11 09:00|"),
                    ("后天下午 3pm 开会 online", ["下午 开会 online", "开会", ""], "online", "开会|2026-12-26 15:00|线上"),
                    ("I've got a shift from 6 to 10 tonight", ["I've got a shift from 6 to 10", "I've got a shift from 6 to 10 tonight", "shift", "a shift", ""], "", "?18:00 has passed"),
                    ("I've got a shift from 6 to 10 tomorrow evening", ["I've got a shift from 6 to 10", "I've got a shift", "shift", ""], "", "shift|2026-12-25 18:00|"),
                    ("put gym down for Saturday at half past six in the evening", ["gym"], "", "gym|2026-12-26 18:30|"),
                    ("Tutorial on Monday at quarter past two in the afternoon", ["Tutorial", ""], "", "Tutorial|2026-12-28 14:15|"),
                    ("Bus to KL on Sunday at a quarter to eight in the morning", ["Bus to KL"], "", "Bus to KL|2026-12-27 07:45|"),
                    ("Dinner with Mei on Friday at seven in the evening", ["Dinner with Mei", ""], "", "Dinner with Mei|2026-12-25 19:00|"),
                    ("remember to pay the hostel fee before the 30th", ["pay the hostel fee", "remember to pay the hostel fee", ""], "", "pay the hostel fee|due 2026-12-30|"),
                    ("记得周六晚上八点给妈妈打电话", ["记得 给妈妈打电话", "给妈妈打电话", "记得给妈妈打电话", ""], "", "给妈妈打电话|2026-12-26 20:00|"),
                    ("Don't forget to water the plants on Saturday at 9 am", ["Don't forget to water the plants", "water the plants", ""], "", "water the plants|2026-12-26 09:00|"),
                    ("大约周六下午三点见导师", ["见导师", ""], "", "见导师|2026-12-26 15:00|"),
                    ("My shift is from 6 to 10 on Saturday evening", ["My shift"], "", "shift|2026-12-26 18:00|"),
                    ("My shift is from 6 to 10 on Saturday evening", [""], "", "shift|2026-12-26 18:00|"),   // read out of the sentence, a name comes without its "My"
                    ("Submit the form by the 5th", ["Submit the form", ""], "", "Submit the form|due 2027-01-05|"),
                    ("dentist on the 5th at 10", ["dentist", ""], "", "dentist|2027-01-05 10:00|You did not say morning or afternoon"),
                    ("choir on the 5th at 8", ["choir", ""], "", "?in the morning or the afternoon"),
                    ("dentist on the 5th at 10 am", ["dentist", ""], "", "dentist|2027-01-05 10:00|"),
                    ("lunch with Amy tomorrow noon", ["lunch with Amy", "lunch with Amy tomorrow noon", ""], "", "lunch with Amy|2026-12-25 12:00|"),
                    ("帮我约周四下午两点的导师见面", ["导师见面", "周四下午两点的导师见面"], "", "导师见面|2026-12-31 14:00|不能替你去约"),   // said on a Thursday evening: the next one (12-26)
                    ("帮我约周六下午三点和导师见面", ["和导师见面", ""], "", "和导师见面|2026-12-26 15:00|不能替你去约"),
                    ("帮我约下周四下午两点的导师见面", ["导师见面", "下周四下午两点的导师见面", ""], "", "导师见面|2026-12-31 14:00|不能替你去约"),
                };
                foreach (var code in new[] { "zh", "en" })
                {
                    PromptLanguage.Set(code);
                    var turns = cases.Where(c => c.Sentence.Any(SearchTerms.IsCjk) == (code == "zh")).SelectMany(c =>
                        c.Names.Select(n => (Case: c, Act: "add", Kind: "event", Name: n)).Append((Case: c, Act: "add", Kind: "task", Name: c.Names[0]))
                            .Concat(c.Sentence.Contains("延到", StringComparison.Ordinal) || c.Sentence.Contains("延期到", StringComparison.Ordinal) || c.Sentence.Contains("extended", StringComparison.Ordinal) || c.Sentence.Contains("pushed", StringComparison.Ordinal) ? new[] { "supply", "change", "ask", "chat" }.Select(a => (Case: c, Act: a, Kind: "task", Name: c.Names[0])) : [])
                            .Concat(c.Sentence.StartsWith("周日之前", StringComparison.Ordinal) ? [(Case: c, Act: "change", Kind: "event", Name: c.Names[0])] : [])
                            .Concat(c.Sentence.StartsWith("The project report", StringComparison.Ordinal) ? new[] { "ask", "chat" }.Select(a => (Case: c, Act: a, Kind: "event", Name: c.Names[0])) : [])
                            // read as a question by the small model: the words say a day to come and an hour and ask nothing
                            .Concat(c.Sentence.StartsWith("dentist", StringComparison.Ordinal) || c.Sentence.StartsWith("两周后的周四下午", StringComparison.Ordinal) || c.Sentence.StartsWith("三天后", StringComparison.Ordinal) ? [(Case: c, Act: "ask", Kind: "event", Name: c.Names[0]), (Case: c, Act: "ask", Kind: "event", Name: "")] : [])
                            .Concat(c.Sentence.StartsWith("帮我约下周四", StringComparison.Ordinal) ? new[] { "ask", "chat" }.Select(a => (Case: c, Act: a, Kind: "event", Name: c.Names[0])) : []));
                    await Parallel.ForEachAsync(turns, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (turn, _) =>
                    {
                        var ((sentence, _, place, want), act, kind, name) = turn;
                        var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                        runtime.FrameClock = () => new DateTime(2026, 12, 24, 21, 0, 0);
                        var frame = J(act, kind, title: name, place: place);
                        runtime.AddModel(new FrameModel([frame, frame, frame]));
                        runtime.FormFirst = false;   // the names a small model copied are under test
                        var reply = await runtime.ChatReplyAsync(sentence);
                        var answer = string.Join(" ", [reply.Answer, .. reply.Notes]).ReplaceLineEndings(" ");
                        var made = runtime.Gate.Pending().SelectMany(p => p.Changes).Select(c => Made(c.Target, c.Payload)).ToList();
                        var ok = want[0] == '?' ? made.Count == 0 && answer.Contains(want[1..], StringComparison.Ordinal)
                            : want.Split('|') is [var title, var when, var also] && made is [var (t, w, p)] && (t.Equals(title, StringComparison.OrdinalIgnoreCase) || t == "The " + title || t == "交" + title || "把" + t == title) && w == when
                              && (also.Length == 0 ? p.Length == 0 : p == also || answer.Contains(also, StringComparison.Ordinal));
                        if (!ok) problems.Add($"{act}/{kind} '{name}' of '{sentence}': {(made.Count == 0 ? "none" : string.Join("; ", made))} — {answer}");
                    });
                }

                // no class that day, typed alone: nothing is put down, whatever it was read as
                PromptLanguage.Set("en");
                foreach (var act in new[] { "ask", "chat", "cancel" })
                {
                    var none = CogniCustosRuntime.Create(Path.Combine(folder, "none-" + act));
                    none.FrameClock = () => new DateTime(2026, 12, 24, 21, 0, 0);
                    none.AddModel(new FrameModel([J(act, title: "maths class")]));
                    var told = await none.ChatReplyAsync("No maths class this Friday");
                    if (none.Gate.Pending().Count > 0 || !told.Answer.Contains("deleted", StringComparison.Ordinal) && !told.Answer.Contains("calendar", StringComparison.OrdinalIgnoreCase)) problems.Add($"no class as {act}: {told.Answer}");
                }

                // a task that is there gets the new day: no second one beside it
                PromptLanguage.Set("zh");
                var there = CogniCustosRuntime.Create(Path.Combine(folder, "there"));
                there.FrameClock = () => new DateTime(2026, 12, 24, 21, 0, 0);
                await ((SqliteTaskStore)there.Tasks).AddAsync("数据库作业", "2026-12-25");
                there.AddModel(new FrameModel([J("add", "task", title: "数据库作业")]));
                var moved = await there.ChatReplyAsync("老师说数据库作业延到周日晚上十一点五十九");
                if (there.Gate.Pending().Count > 0 || await there.Tasks.ListAsync() is not [{ Due: { } nowDue }] || !nowDue.StartsWith("2026-12-27", StringComparison.Ordinal))
                    problems.Add("a task that is there: " + moved.Answer + " / " + string.Join("; ", there.Gate.Pending().SelectMany(p => p.Changes).Select(c => c.Target + " " + c.Payload)));

                // moved, not there, added as new: a task due on the new day, not on the one it was
                PromptLanguage.Set("en");
                var late = CogniCustosRuntime.Create(Path.Combine(folder, "late"));
                late.FrameClock = () => new DateTime(2026, 12, 24, 21, 0, 0);
                late.AddModel(new FrameModel([J("change", "task", title: "lab report")]));
                var asked = await late.ChatReplyAsync("The lab report is now due on Sunday 11:59 pm instead of Friday");
                await late.ChatReplyAsync(asked.Choices![0]);
                if (late.Gate.Pending() is not [{ Changes: [{ } l] }] || Made(l.Target, l.Payload) is not ("lab report", "due 2026-12-27 23:59", ""))
                    problems.Add("added as new: " + string.Join("; ", late.Gate.Pending().SelectMany(p => p.Changes).Select(c => c.Target + " " + c.Payload)));

                foreach (var (said, want) in new[]
                {
                    ("quiz next tue 2pm", "quiz next Tuesday 2pm"), ("Tue 2pm lab", "Tuesday 2pm lab"), ("Fri 29 Dec talk", "Friday 29 Dec talk"), ("hand it in by Thurs.", "hand it in by Thursday."), ("gym on sat", "gym on Saturday"),
                    ("Sat 10 am dentist", "Saturday 10 am dentist"), ("lunch Sun, my place", "lunch Sunday, my place"), ("every Mon at 9", "every Monday at 9"), ("quiz Wed in B302", "quiz Wednesday in B302"),
                    ("I sat the test yesterday", ""), ("I sat at the back", ""), ("we sat on the floor", ""), ("take the SAT on 3 May", ""), ("Meet Dr Sun at 3 pm", ""), ("the sun is out", ""), ("Sat 2 exams today", ""), ("they wed in May", ""), ("Monday and Friday", ""), ("sun cream on the list", ""),
                })
                    if (RelativeDates.SpelledOut(said) is var got && got != (want.Length == 0 ? said : want)) problems.Add($"'{said}' written out: '{got}'");

                foreach (var no in new[] { "论文答辩延到周五下午三点", "作业讨论课延到周五", "讲座延到周五", "The project meeting is extended to 5 pm", "会议延长到五点" })
                    if (CogniCustosRuntime.WorkMovedForTests(no)) problems.Add("read as work put later: " + no);
                foreach (var (name, place, said, want) in new[]
                {
                    ("每日一题", "", "每天早上九点每日一题", "每日一题"), ("daily stand-up", "", "daily stand-up every morning at 9", "daily stand-up"), ("图书馆还书", "图书馆", "明天三点图书馆还书", "图书馆还书"),
                    ("图书馆讨论室2", "图书馆讨论室2", "明天三点图书馆讨论室2", "图书馆讨论室2"), ("小组会", "", "把小组会加进日历", "小组会"), ("数学，物理", "", "周五考数学，物理", "数学，物理"), ("form", "", "the form is in the office", "form"), ("Good Friday", "", "Good Friday service at 9", "Good Friday"), ("dinner on Friday", "", "dinner on Friday at 7 pm", "dinner"),
                })
                    if (CogniCustosRuntime.NameApartForTests(name, place, said) is var got && got != want) problems.Add($"the name '{name}' of '{said}': '{got}', want '{want}'");
            }
            finally
            {
                PromptLanguage.Set(language);
                try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
            }

            foreach (var p in problems.Order(StringComparer.Ordinal)) Console.WriteLine("      " + p);
            return problems.IsEmpty;

            static (string Title, string When, string Place) Made(string target, string payload)
            {
                var root = JsonDocument.Parse(payload).RootElement;
                string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
                return (F("title"), target == "tasks.add" ? "due " + F("due") : F("date") + " " + F("start"), F("place"));
            }
        });

        await Check("answers to the program (F6, F7, F8, F16, F17, F03, F11, 12-24): a day, an hour, yes, no and which one are read with no model, the wrong one changed goes back, and two of one name are asked about", async () =>
        {
            var problems = new List<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "answers-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            const string Two = "2026-12-28|15:00|17:00|小组会;2026-12-25|10:00|11:00|小组会", TwoEn = "2026-12-28|15:00|17:00|group meeting;2026-12-25|10:00|11:00|group meeting", Both = "2026-12-28|15:00|17:00|测验;2026-12-25|15:00|16:00|小组会";
            static string Add(string title, string date = "", string time = "", string place = "") => J("add", date: date, time: time, title: title, place: place);
            var change = J("change");
            try
            {
                // language, what is in the calendar, what is said ("+" confirms the cards), the frames of the turns a model reads, what waits at the end, words of the last answer
                foreach (var (code, there, turns, frames, want, words) in new (string, string, string[], string[], string, string)[]
                {
                    // F11: which day, what time, morning or afternoon, yes or no
                    ("zh", "", ["晚上7点和阿明吃饭", "明天"], [Add("和阿明吃饭", time: "晚上7点")], "2026-12-25 19:00-20:00 和阿明吃饭", ""),
                    ("en", "", ["dinner with Ming at 7pm", "tomorrow"], [Add("dinner with Ming", time: "7pm")], "2026-12-25 19:00-20:00 dinner with Ming", ""),
                    ("en", "", ["dinner with Ming at 7pm", "the 31st"], [Add("dinner with Ming", time: "7pm")], "2026-12-31 19:00-20:00 dinner with Ming", ""),
                    ("zh", "", ["晚上7点和阿明吃饭", "31"], [Add("和阿明吃饭", time: "晚上7点")], "2026-12-31 19:00-20:00 和阿明吃饭", ""),
                    ("zh", "", ["晚上7点和阿明吃饭", "5号", "对"], [Add("和阿明吃饭", time: "晚上7点")], "2027-01-05 19:00-20:00 和阿明吃饭", ""),
                    ("zh", "", ["明天和阿明碰头", "7点", "晚上"], [Add("和阿明碰头", "明天")], "2026-12-25 19:00-20:00 和阿明碰头", ""),
                    // 12-25: a dinner at seven is in the evening, nothing is asked
                    ("zh", "", ["明天和阿明吃饭", "7点"], [Add("和阿明吃饭", "明天")], "2026-12-25 19:00-20:00 和阿明吃饭", ""),
                    ("zh", "", ["明天和阿明吃饭", "晚上吧", "七点半"], [Add("和阿明吃饭", "明天")], "2026-12-25 19:30-20:30 和阿明吃饭", ""),
                    ("en", "", ["meeting with Ming tomorrow", "at 7", "evening"], [Add("meeting with Ming", "tomorrow")], "2026-12-25 19:00-20:00 meeting with Ming", ""),
                    ("en", "", ["dinner with Ming tomorrow", "at 7"], [Add("dinner with Ming", "tomorrow")], "2026-12-25 19:00-20:00 dinner with Ming", ""),
                    ("zh", "", ["明天和阿明吃饭", "全天吧"], [Add("和阿明吃饭", "明天")], "2026-12-25 - 和阿明吃饭", ""),
                    ("zh", "", ["昨天下午三点开会", "是"], [Add("开会", "昨天", "下午三点")], "2026-12-23 15:00-16:00 开会", ""),
                    ("zh", "", ["昨天下午三点开会", "不用"], [Add("开会", "昨天", "下午三点")], "", "没有加"),
                    ("zh", "", ["晚上7点和阿明吃饭", "算了"], [Add("和阿明吃饭", time: "晚上7点")], "", "没有加"),
                    ("en", "", ["dinner with Ming at 7pm", "never mind"], [Add("dinner with Ming", time: "7pm")], "", "nothing was added"),
                    ("zh", "", ["明天下午三点开会", "31号吧"], [Add("开会", "明天", "下午三点")], "2026-12-31 15:00-16:00 开会", ""),
                    // F03: nothing new, only to be reminded
                    ("zh", "", ["明天下午三点开会", "记得提醒我"], [Add("开会", "明天", "下午三点")], "2026-12-25 15:00-16:00 开会", "开始前 15 分钟会提醒你"),
                    ("en", "", ["meeting tomorrow at 3pm", "remind me"], [Add("meeting", "tomorrow", "3pm")], "2026-12-25 15:00-16:00 meeting", "15 minutes before"),
                    ("zh", "", ["明天下午三点开会", "+", "提醒我一下"], [Add("开会", "明天", "下午三点")], "", "已经写进日历了"),
                    // F7: several days for something else, whatever is waiting or was confirmed
                    ("zh", "", ["明天下午三点开会", "+", "28号到30号回老家"], [Add("开会", "明天", "下午三点"), J("supply", date: "28号到30号")], "", "「回老家」从 28号 到 30号，一共 3 天"),
                    ("en", "", ["meeting tomorrow at 3pm", "+", "home from the 28th to the 30th"], [Add("meeting", "tomorrow", "3pm"), J("supply", date: "28 to 30 December")], "", "3 days in all"),
                    ("zh", Both, ["把测验改到周三", "28号到30号回老家"], [J("supply", date: "28号到30号", title: "回老家")], "2026-12-30 15:00-17:00 测验", "一共 3 天"),
                    // F6: two of one name, the one just put down first; "周五那个" says which
                    ("zh", "2026-12-24|14:00|15:00|小组会", ["周五下午三点在图书馆讨论室2开小组会", "+", "把小组会改到周六"], [Add("小组会", "周五", "下午三点", "图书馆讨论室2"), change], "", "找到 2 条「小组会」"),
                    ("zh", "2026-12-24|14:00|15:00|小组会", ["周五下午三点在图书馆讨论室2开小组会", "+", "把小组会改到周六", "刚加的那个"], [Add("小组会", "周五", "下午三点", "图书馆讨论室2"), change], "2026-12-26 15:00-16:00 开小组会", ""),   // 12-26: the form names it as it was said (cases HL529, HL554)
                    ("zh", "2026-12-24|14:00|15:00|小组会", ["周五下午三点开小组会", "把小组会改到周六", "周五那个"], [Add("小组会", "周五", "下午三点"), change], "2026-12-26 15:00-16:00 开小组会", ""),
                    ("zh", Two, ["把小组会改到周六", "周五那个"], [change], "2026-12-26 10:00-11:00 小组会", ""), ("zh", Two, ["把小组会改到周六", "第二个"], [change], "2026-12-26 15:00-17:00 小组会", ""),
                    ("zh", Two, ["把小组会改到周六", "上午那个"], [change], "2026-12-26 10:00-11:00 小组会", ""), ("zh", Two, ["把小组会改到周六", "不用了"], [change], "", "什么都没有改"),
                    ("en", TwoEn, ["move the group meeting to Saturday", "the one on Friday"], [change], "2026-12-26 10:00-11:00 group meeting", ""), ("en", TwoEn, ["move the group meeting to Saturday", "the second one"], [change], "2026-12-26 15:00-17:00 group meeting", ""),
                    ("zh", Two, ["把周五的小组会改到周六", "不对，是28号那个"], [change], "2026-12-26 15:00-17:00 小组会", "「小组会」已改回 12月25日 周五 10:00–11:00。 已改好：「小组会」"), ("zh", Two, ["把周五的小组会改到周六", "周五那个"], [change], "2026-12-26 10:00-11:00 小组会", "改的就是"),
                    ("en", TwoEn, ["move Friday's group meeting to Saturday", "no, the one on Monday"], [change], "2026-12-26 15:00-17:00 group meeting", "is back to Fri 25 Dec"),
                    ("zh", Two, ["把周五的小组会改到周六", "不对，我说的是周日"], [change], "2026-12-27 10:00-11:00 小组会", ""), ("en", TwoEn, ["move Friday's group meeting to Saturday", "sorry, I meant Sunday"], [change], "2026-12-27 10:00-11:00 group meeting", ""),
                    // F8: the other thing, with the day said before
                    ("zh", Both, ["把测验改一下", "不是这个，我说的是小组会", "周六"], [change], "2026-12-26 15:00-16:00 小组会", ""), ("zh", Both, ["把测验改到周六", "不是这个，我说的是小组会"], [change], "2026-12-26 15:00-16:00 小组会", "「测验」已改回 12月28日"),
                    ("zh", Both, ["把测验改一下", "31号", "不对，我说的是小组会"], [change], "2026-12-31 15:00-16:00 小组会", ""), ("zh", Both, ["把测验改到周六", "不是这个，我说的是读书会"], [change], "", "没有找到「读书会」"),
                    ("en", "2026-12-28|15:00|17:00|quiz;2026-12-25|15:00|16:00|group meeting", ["change the quiz", "no, I meant the group meeting", "Saturday"], [change], "2026-12-26 15:00-16:00 group meeting", ""),
                    // F17: another day or hour for the card just put down, the way it is said
                    ("en", "", ["dentist tomorrow at 10:30am", "make it 11 instead"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 11:00-12:00 dentist", "11:00"), ("en", "", ["dentist tomorrow at 10:30am", "actually 2pm"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 14:00-15:00 dentist", ""),
                    ("en", "", ["dentist tomorrow at 10:30am", "half an hour earlier"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 10:00-11:00 dentist", ""), ("en", "", ["dentist tomorrow at 10:30am", "can you make it 11?"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 11:00-12:00 dentist", ""),
                    ("en", "", ["dentist tomorrow at 10:30am", "sorry, 11:30"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 11:30-12:30 dentist", ""), ("en", "", ["dentist tomorrow at 10:30am", "no, make it the 31st"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-31 10:30-11:30 dentist", ""),
                    ("zh", "", ["明天上午十点半看牙医", "改成11点"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""), ("zh", "", ["明天上午十点半看牙医", "11点吧"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""),
                    ("zh", "", ["明天上午十点半看牙医", "还是下午两点好了"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 14:00-15:00 看牙医", ""), ("zh", "", ["明天上午十点半看牙医", "提前半小时"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 10:00-11:00 看牙医", ""),
                    ("zh", "", ["明天上午十点半看牙医", "晚一个小时吧"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:30-12:30 看牙医", ""), ("zh", "", ["明天上午十点半看牙医", "不对，是11点"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""),
                    ("zh", "", ["明天上午十点半看牙医", "改成11点可以吗"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""), ("zh", "", ["明天上午十点半看牙医", "时间改一下", "11点"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""),
                    ("en", "", ["dentist tomorrow at 10:30am", "+", "make it 11 instead"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 11:00-12:00 dentist", ""), ("zh", "", ["明天上午十点半看牙医", "+", "改成11点"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:00-12:00 看牙医", ""),
                    ("en", "", ["dentist tomorrow at 10:30am", "+", "half an hour earlier"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 10:00-11:00 dentist", ""), ("zh", "", ["明天上午十点半看牙医", "+", "晚一个小时吧"], [Add("看牙医", "明天", "上午十点半")], "2026-12-25 11:30-12:30 看牙医", ""),
                    ("en", "", ["dentist tomorrow at 10:30am", "+", "change the time", "2pm"], [Add("dentist", "tomorrow", "10:30am")], "2026-12-25 14:00-15:00 dentist", ""),
                    ("en", "2026-12-28|15:00|17:00|quiz", ["move the quiz to Saturday", "actually 2pm", "make it 4"], [change], "2026-12-26 16:00-18:00 quiz", ""),
                    // F16: both days of the weekend, days written close together or joined by "and"
                    ("zh", "", ["周末两天都帮我加上去图书馆自习，上午九点到十二点"], [Add("自习", "周末", "上午九点到十二点", "图书馆")], "2026-12-26 09:00-12:00 去图书馆自习; 2026-12-27 09:00-12:00 去图书馆自习", ""),
                    ("zh", "", ["周六周日都去图书馆自习，上午九点到十二点"], [Add("去图书馆自习", "周六周日", "上午九点到十二点", "图书馆")], "2026-12-26 09:00-12:00 去图书馆自习; 2026-12-27 09:00-12:00 去图书馆自习", ""),
                    ("zh", "", ["这周末去图书馆自习，上午九点到十二点"], [Add("去图书馆自习", "这周末", "上午九点到十二点", "图书馆")], "", "按哪个加"), ("zh", "", ["下周末两天都去爬山，早上七点"], [Add("爬山", "下周末", "早上七点")], "2027-01-02 07:00-08:00 去爬山; 2027-01-03 07:00-08:00 去爬山", ""),
                    ("en", "", ["study at the library both days this weekend, 9am to 12pm"], [Add("study", "this weekend", "9am to 12pm", "library")], "2026-12-26 09:00-12:00 study; 2026-12-27 09:00-12:00 study", ""),
                    ("en", "", ["study at the library on Sat and Sun, 9am to 12pm"], [Add("study", "Sat", "9am to 12pm", "library")], "2026-12-26 09:00-12:00 study; 2026-12-27 09:00-12:00 study", ""), ("en", "", ["gym on both Sat and Sun at 7am"], [Add("gym", "Sat", "7am")], "2026-12-26 07:00-08:00 gym; 2026-12-27 07:00-08:00 gym", ""),
                    ("zh", "", ["周一周三周五早上八点晨跑，都加"], [Add("晨跑", "周一", "早上八点")], "2026-12-25 08:00-09:00 晨跑; 2026-12-28 08:00-09:00 晨跑; 2026-12-30 08:00-09:00 晨跑", ""),
                    ("zh", "", ["周末两天都去爬山"], [Add("爬山", "周末")], "", "几点"), ("zh", "2026-12-28|15:00|17:00|测验", ["把测验改到周六", "时间改一下", "四点"], [change], "2026-12-26 16:00-18:00 测验", ""),
                    ("zh", "", ["周末音乐会在周六晚上七点"], [Add("周末音乐会", "周六", "晚上七点")], "2026-12-26 19:00-20:00 周末音乐会", ""),
                    // evaluation of 1.0.23 with unseen sentences (12-24). C14: a holiday that is the same date every year is a day; one that is not the same everywhere is asked about
                    ("zh", "", ["元旦那天上午十点去爬山"], [Add("爬山", "元旦那天", "上午十点")], "2027-01-01 10:00-11:00 去爬山", ""), ("zh", "", ["圣诞节和室友吃饭，晚上七点"], [Add("和室友吃饭", "圣诞节", "晚上七点")], "2026-12-25 19:00-20:00 和室友吃饭", ""),
                    ("zh", "", ["跨年夜十点半在操场集合"], [Add("集合", "跨年夜", "十点半", "操场")], "2026-12-31 22:30-23:30 集合", ""), ("zh", "", ["元旦晚会彩排明天晚上七点"], [Add("元旦晚会彩排", "明天", "晚上七点")], "2026-12-25 19:00-20:00 元旦晚会彩排", ""),
                    ("en", "", ["hiking on New Year's Day at 8am"], [Add("hiking", "New Year's Day", "8am")], "2027-01-01 08:00-09:00 hiking", ""), ("en", "", ["dinner on Christmas Eve at 7pm"], [Add("dinner", "Christmas Eve", "7pm")], "2026-12-24 19:00-20:00 dinner", ""),
                    ("en", "", ["Christmas party on Saturday at 7pm"], [Add("Christmas party", "Saturday", "7pm")], "2026-12-26 19:00-20:00 Christmas party", ""), ("en", "", ["Christmas dinner at 7pm"], [Add("Christmas dinner", "", "7pm")], "", "Which day"),
                    ("zh", "", ["国庆节晚上八点看烟花"], [Add("看烟花", "国庆节", "晚上八点")], "", "「国庆节」可能是下面两天里的一天"), ("en", "", ["fireworks on National Day at 8pm"], [Add("fireworks", "National Day", "8pm")], "", "can mean either of these days"),
                    // E21, C22: it will not be, and the calendar has it
                    ("en", "2026-12-25|19:00|21:00|badminton", ["Scrap badminton on Friday"], [Add("badminton", "Friday")], "", "Deleting is done on the Calendar page"), ("en", "2026-12-25|19:00|21:00|badminton", ["badminton on Friday is off"], [J("chat")], "", "Deleting is done on the Calendar page"),
                    // the 68 sentences on 1.1.1, 12-24: read as a change by the 3B and the 7B, and the 7B said the quiz had been marked as done
                    ("zh", "2026-12-29|15:00|17:00|ABC123 第一次测验", ["周二的测验不考了"], [J("change")], "", "删除要在日历页做"), ("zh", "2026-12-26|18:00|20:00|社团聚餐", ["周六的聚餐黄了"], [J("chat")], "", "删除要在日历页做"),
                    ("en", "2026-12-29|15:00|17:00|ABC123 quiz", ["the quiz on Tuesday isn't happening"], [J("ask")], "", "Deleting is done on the Calendar page"),
                    ("zh", "2026-12-24|15:00|17:00|网络实验课", ["网络实验课今天不上了"], [J("chat")], "", "删除要在日历页做"), ("zh", "2026-12-25|19:00|21:00|羽毛球训练", ["周五羽毛球不打了"], [Add("羽毛球", "周五")], "", "删除要在日历页做"),
                    ("en", "2026-12-25|19:00|21:00|badminton", ["skip badminton on Friday, I'm tired"], [J("change")], "", "matches \"badminton\""), ("zh", "2026-12-25|19:00|21:00|羽毛球训练", ["周五的羽毛球训练，我不去了"], [J("chat")], "", "1 条「羽毛球训练」"),
                    ("en", "", ["trip on Malaysia Day at 9am"], [Add("trip", "Malaysia Day", "9am")], "2027-09-16 09:00-10:00 trip", ""), ("zh", "", ["周五晚上线上答辩，八点开始"], [J("chat")], "2026-12-25 20:00-21:00 线上答辩", ""),
                    ("zh", "2026-12-25|14:00|16:00|实验课", ["周五的实验课不去了，帮我记一下周六下午两点补做"], [Add("补做", "周六", "下午两点")], "2026-12-26 14:00-15:00 补做", ""),
                    // the half of the day before or behind two bare hours, and an end at midnight or noon
                    ("zh", "", ["周六晚上9点到12点复习"], [J("change", date: "周六", time: "9点到12点", title: "复习")], "2026-12-26 21:00-23:59 复习", "第二天 00:00"), ("zh", "", ["周六夜里11点到凌晨1点赶稿"], [Add("赶稿", "周六", "11点到凌晨1点")], "2026-12-26 23:00-23:59 赶稿", "第二天 01:00"),
                    ("en", "", ["revision Saturday night 9 to 12"], [Add("revision", "Saturday", "9 to 12")], "2026-12-26 21:00-23:59 revision", "00:00 the next day"), ("en", "", ["study tomorrow 9 to 12 at night"], [Add("study", "tomorrow", "9 to 12")], "2026-12-25 21:00-23:59 study", ""),
                    ("en", "", ["study tomorrow morning 8 to 11"], [Add("study", "tomorrow", "8 to 11")], "2026-12-25 08:00-11:00 study", ""), ("en", "", ["study tomorrow afternoon from 2 to 4"], [Add("study", "tomorrow", "2 to 4")], "2026-12-25 14:00-16:00 study", ""),
                    ("en", "", ["revision Saturday 9pm to midnight"], [Add("revision", "Saturday", "9pm to midnight")], "2026-12-26 21:00-23:59 revision", ""), ("en", "", ["library 9am to noon on Saturday"], [Add("library", "Saturday", "9am to noon")], "2026-12-26 09:00-12:00 library", ""),
                    ("en", "", ["read chapters 8 to 11 tomorrow morning"], [Add("read chapters 8 to 11", "tomorrow morning")], "", "What time?"), ("en", "", ["gym 8 to 11 tomorrow morning"], [Add("gym", "tomorrow morning")], "2026-12-25 08:00-11:00 gym", ""),
                    // C13, M02f, M01: a day, an hour and a kind of event; hours that run past midnight; the request behind the name
                    ("zh", "", ["今晚八点线上开小组会"], [J("chat")], "2026-12-24 20:00-21:00 线上开小组会", ""), ("zh", "", ["周六晚上10点到2点复习"], [J("change", date: "周六", time: "晚上10点到2点", title: "复习")], "2026-12-26 22:00-23:59 复习", ""),
                    ("zh", "", ["明天的航班帮我记一下", "晚上7点"], [Add("", "明天")], "2026-12-25 19:00-20:00 航班", ""), ("zh", "", ["后天的面试帮我加一下，下午三点"], [Add("", "后天", "下午三点")], "2026-12-26 15:00-16:00 面试", ""),
                    // the calendar cases real models got wrong (line C, 12-24): a change read as a question, both in one sentence, a card confirmed by a word, a name cut from the middle of a day or an hour
                    ("zh", "2026-12-25|07:00|08:00|晨跑", ["把晨跑改到六点"], [J("ask", time: "六点", title: "晨跑")], "2026-12-25 06:00-07:00 晨跑", ""), ("zh", "2026-12-25|10:00|12:00|ABC123 讲座", ["ABC123 讲座提前半小时"], [J("ask", title: "ABC123 讲座")], "2026-12-25 09:30-11:30 ABC123 讲座", ""),
                    ("en", "2026-12-25|10:00|12:00|ABC123 lecture", ["ABC123 lecture half an hour earlier"], [J("ask", title: "ABC123 lecture")], "2026-12-25 09:30-11:30 ABC123 lecture", ""),
                    ("zh", "2026-12-25|10:00|12:00|ABC123 讲座", ["把周五的讲座删掉，再加一个周六下午三点的小组会"], [Add("小组会", "周六", "下午三点")], "2026-12-26 15:00-16:00 小组会", "删除要在日历页做"),
                    // H60 as the 3B and the 7B read it: the lecture, on Friday at three
                    ("zh", "2026-12-25|10:00|12:00|ABC123 讲座", ["把周五的讲座删掉，再加一个周六下午三点的小组会"], [Add("讲座", "周五", "下午三点")], "2026-12-26 15:00-16:00 小组会", "12月25日 周五 10:00–12:00"),
                    ("en", "2026-12-25|10:00|12:00|ABC123 Lecture", ["delete Friday's lecture and add a group meeting on Saturday at 3pm"], [Add("lecture", "Friday", "3pm")], "2026-12-26 15:00-16:00 group meeting", "Deleting is done on the Calendar page"),
                    ("zh", "", ["明天下午三点开会", "确认"], [Add("开会", "明天", "下午三点")], "2026-12-25 15:00-16:00 开会", "确认"), ("en", "", ["meeting tomorrow at 3pm", "yes, confirm it"], [Add("meeting", "tomorrow", "3pm")], "2026-12-25 15:00-16:00 meeting", "Confirm"),
                    ("zh", "", ["明天下午三点开会", "明天下午三点开会"], [Add("开会", "明天", "下午三点"), J("cancel", date: "明天", time: "下午三点", title: "开会")], "2026-12-25 15:00-16:00 开会", "已经有这一条"), ("zh", "", ["今天开会"], [J("chat")], "", "几点"),
                    ("zh", "", ["明天开会到五点", "下午三点"], [Add("开会到", "明天", "五点")], "2026-12-25 15:00-17:00 开会", ""), ("en", "", ["29 Dis 2pm tutorial"], [Add("Dis 2pm tutorial", "29 Dis", "2pm")], "2026-12-29 14:00-15:00 tutorial", ""),
                    ("en", "", ["Saturday 9pm to 12 revision"], [Add("to 12 revision", "Saturday", "9pm")], "2026-12-26 21:00-23:59 revision", ""), ("zh", "", ["还有周三下午三点的小组会也加上"], [Add("", "周三", "下午三点")], "2026-12-30 15:00-16:00 小组会", ""),
                    ("en", "", ["lunch tomorrow 12:30-1:30pm at Cafe 5"], [Add("lunch at Cafe 5", "tomorrow", "12:30-1:30pm")], "2026-12-25 12:30-13:30 lunch", ""),
                    ("zh", "", ["周五交流会，周六下午两点小组会", "这个不加，后面的都加"], [Add("交流会", "周五")], "2026-12-26 14:00-15:00 小组会", "没有加"),
                    ("en", "", ["shift tonight 10 to midnight"], [Add("shift", "tonight", "10 to midnight")], "2026-12-24 22:00-23:59 shift", "00:00 the next day"), ("zh", "2026-12-25|19:00|21:00|羽毛球", ["羽毛球地点换成体育馆二楼"], [J("ask", title: "羽毛球")], "2026-12-25 19:00-21:00 羽毛球", "体育馆二楼"),
                    ("zh", "2026-12-28|15:00|16:00|对进度", ["对进度那个能往后拖半小时不"], [J("ask")], "2026-12-28 15:30-16:30 对进度", ""), ("zh", "2026-12-25|19:00|21:00|羽毛球", ["羽毛球删了吧，顺便加个周日下午两点的电影"], [Add("电影", "周日", "下午两点")], "2026-12-27 14:00-15:00 电影", "12月25日 周五 19:00–21:00"),
                    // the course said with it: not the card that only says "quiz"
                    ("en", "2026-12-29|15:00|17:00|ABC123 Test 1", ["quiz on Friday at 2pm", "my ABC123 quiz got moved to Wednesday same time"], [Add("quiz", "Friday", "2pm"), J("change", date: "Wednesday", title: "ABC123 quiz")], "2026-12-25 14:00-15:00 quiz; 2026-12-30 15:00-17:00 ABC123 Test 1", ""),
                    ("zh", "2026-12-25|19:00|21:00|羽毛球", ["羽毛球什么时候改到周六的"], [J("ask")], "", "~"),
                    // "~": what is about a text, is over, or asks how is left to the model
                    ("zh", "2026-12-25|10:00|12:00|数据结构讲座", ["把讲座笔记改成英文"], [J("chat")], "", "~这一轮没有改动"), ("zh", "2026-12-25|07:00|08:00|晨跑", ["怎么把晨跑改到六点？"], [J("ask", time: "六点", title: "晨跑")], "", "~"),
                    ("zh", "", ["今天考试结束了"], [J("chat", date: "今天", title: "考试")], "", "辛苦了"), ("en", "", ["read chapters 1 to 3 on Monday at 3pm"], [Add("read chapters 1 to 3", "Monday", "3pm")], "2026-12-28 15:00-16:00 read chapters 1 to 3", ""),
                    // what is no answer goes on as before
                    ("zh", "", ["明天和阿明吃饭", "不是明天，是后天"], [Add("和阿明吃饭", "明天"), J("supply", date: "后天")], "", "12月26日"),
                    ("zh", Two, ["把小组会改到周六", "明天几点有课？"], [change], "", "12月25日 周五，日历里有 1 条"),
                })
                {
                    PromptLanguage.Set(code);
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    foreach (var entry in there.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(e => e.Split('|'))) await runtime.Schedule.AddAsync(entry[0], entry[1], entry[2], entry[3], null);
                    var model = new FrameModel(frames);
                    runtime.AddModel(model);
                    var answer = string.Empty;
                    foreach (var turn in turns)
                    {
                        if (turn != "+") answer = (await runtime.ChatReplyAsync(turn)).Answer;
                        else foreach (var card in runtime.Gate.Pending().ToList()) runtime.Gate.Approve(card.Id);
                    }

                    // what waits, and what of the calendar the student's own words moved (written at once since 12-24; moved twice, or taken back, only where it is now)
                    var here = (await runtime.Schedule.ListRangeAsync("2026-12-01", "2027-12-31")).Select(b => $"{b.Date} {b.Start}-{b.End} {b.Title}").ToHashSet(StringComparer.Ordinal);
                    var waiting = string.Join("; ", runtime.Gate.All().Where(p => p.Status is ProposalStatus.Pending || p is { Status: ProposalStatus.Approved, Target: PlannerTools.TargetScheduleUpdate })
                        .SelectMany(p => p.Changes.Select(c => (p.Status, c))).Select(x =>
                    {
                        var root = JsonDocument.Parse(x.c.Payload).RootElement;
                        string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
                        return (x.Status, Row: $"{F("date")} {F("start")}-{F("end")} {F("title")}");
                    }).Where(x => x.Status == ProposalStatus.Pending || here.Contains(x.Row)).Select(x => x.Row).Distinct().Order(StringComparer.Ordinal));
                    // 12-26: the program reads a sentence by its form first, so a frame may stay unasked; it is never asked for more than once a sentence
                    if (waiting != want || !answer.ReplaceLineEndings(" ").Contains(words.TrimStart('~'), StringComparison.Ordinal) || model.FrameCalls > frames.Length || model.PlainCalls > 0 != words.StartsWith('~'))
                        problems.Add($"{string.Join(" / ", turns)}: {waiting} — {answer.ReplaceLineEndings(" ")} ({model.FrameCalls} frames, {model.PlainCalls} plain)");
                }
            }
            finally
            {
                PromptLanguage.Set(language);
                try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("change to a day of the month said alone (F5, 12-24): the 31st is the new day in a change, in the answer to when, for a task and for a card that waits", async () =>
        {
            var problems = new List<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "f5-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            try
            {
                const string Quiz = "2026-12-29|15:00|17:00|ABC123 第一次测验", QuizEn = "2026-12-29|15:00|17:00|ABC123 Quiz 1", Group = "2026-12-25|15:00|16:00|小组会", Report = "实验报告|2026-12-29", ReportEn = "lab report|2026-12-29";
                foreach (var (code, there, thing, turns, want) in new (string, string?, string, string[], string)[]
                {
                    ("zh", Quiz, "测验", ["把测验改到31号"], "2026-12-31 15:00-17:00"), ("zh", Quiz, "测验", ["把测验改到31号上午11点"], "2026-12-31 11:00-13:00"),
                    ("zh", Quiz, "测验", ["把测验改到31日下午四点"], "2026-12-31 16:00-18:00"), ("zh", Quiz, "测验", ["测验推迟到31号"], "2026-12-31 15:00-17:00"),
                    ("zh", Quiz, "测验", ["把测验提前到26号"], "2026-12-26 15:00-17:00"), ("zh", Quiz, "测验", ["把29号的测验改到31号"], "2026-12-31 15:00-17:00"),
                    ("zh", Quiz, "测验", ["把测验从29号改到31号"], "2026-12-31 15:00-17:00"), ("zh", Quiz, "测验", ["把测验改到5号"], "2027-01-05 15:00-17:00"),
                    ("zh", Group, "小组会", ["把周五的小组会改到28号"], "2026-12-28 15:00-16:00"), ("zh", Group, "小组会", ["周五的小组会改到28号下午4点"], "2026-12-28 16:00-17:00"),
                    ("zh", Quiz, "测验", ["把测验改一下", "31号"], "2026-12-31 15:00-17:00"), ("zh", Quiz, "测验", ["把测验改个时间", "31号吧"], "2026-12-31 15:00-17:00"),
                    ("zh", Quiz, "测验", ["把测验改一下", "31号上午11点"], "2026-12-31 11:00-13:00"), ("zh", Quiz, "测验", ["把测验改到周三", "还是31号吧"], "2026-12-31 15:00-17:00"),
                    ("zh", Report, "实验报告", ["把实验报告的截止改到31号"], "2026-12-31 "), ("zh", Report, "实验报告", ["实验报告延到31号交"], "2026-12-31 "),
                    ("en", QuizEn, "quiz", ["move the quiz to the 31st"], "2026-12-31 15:00-17:00"), ("en", QuizEn, "quiz", ["push the quiz to the 28th at 4pm"], "2026-12-28 16:00-18:00"),
                    ("en", QuizEn, "quiz", ["Can you move the quiz to the 31st at 11am?"], "2026-12-31 11:00-13:00"), ("en", QuizEn, "quiz", ["move the quiz on the 29th to the 31st"], "2026-12-31 15:00-17:00"),
                    ("en", QuizEn, "quiz", ["move the quiz from the 29th to the 31st"], "2026-12-31 15:00-17:00"), ("en", QuizEn, "quiz", ["reschedule the quiz to the 5th"], "2027-01-05 15:00-17:00"),
                    ("en", QuizEn, "quiz", ["change the quiz", "the 31st"], "2026-12-31 15:00-17:00"), ("en", QuizEn, "quiz", ["change the quiz", "31st at 11am"], "2026-12-31 11:00-13:00"),
                    ("en", QuizEn, "quiz", ["move the quiz to Wednesday", "push it to the 28th at 4pm"], "2026-12-28 16:00-18:00"), ("en", ReportEn, "lab report", ["move the lab report deadline to the 31st"], "2026-12-31 "),
                    ("zh", null, "开会", ["周六下午三点开会", "改到31号"], "2026-12-31 15:00-16:00"), ("en", null, "dentist", ["dentist on Saturday at 3 pm", "move it to the 31st"], "2026-12-31 15:00-16:00"),
                })
                {
                    PromptLanguage.Set(code);
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    if (there?.Split('|') is [var date, var start, var end, var title]) await runtime.Schedule.AddAsync(date, start, end, title, null);
                    else if (there?.Split('|') is [var work, var due]) await runtime.Tasks.AddAsync(work, due);
                    runtime.AddModel(new FrameModel(there is null ? [J("add", date: code == "zh" ? "周六" : "Saturday", time: code == "zh" ? "下午三点" : "3 pm", title: thing), J("change")] : [J("change", title: thing)]));
                    var answers = new List<string>();
                    foreach (var turn in turns) answers.Add((await runtime.ChatReplyAsync(turn)).Answer);
                    // a new entry waits as a card; what is there already is moved at once (the user's rule of 12-24), so the calendar and the tasks themselves are read
                    var got = string.Join("; ", runtime.Gate.Pending().SelectMany(p => p.Changes).Select(c =>
                    {
                        var root = JsonDocument.Parse(c.Payload).RootElement;
                        string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
                        return F("due").Length > 0 ? F("due") + " " : $"{F("date")} {F("start")}-{F("end")}";
                    }).Concat((await runtime.Schedule.ListRangeAsync("2026-12-01", "2027-01-31")).Select(b => $"{b.Date} {b.Start}-{b.End}"))
                      .Concat((await runtime.Tasks.ListAsync()).Select(t => t.Due + " ")));
                    if (got != want) problems.Add($"{string.Join(" / ", turns)}: {got} — {string.Join(" / ", answers).ReplaceLineEndings(" ")}");
                }

                // the number of a room or a building is no day, and a day with its month stays as it is
                foreach (var text in new[] { "把会改到3号楼", "把会改到3号会议室", "考试改到5号考场", "把测验改到1月5号", "下个月5号", "the 5th floor", "the 31st of January", "the 2nd quiz" })
                    if (IntentFrame.WithMonth(text, new DateTime(2026, 12, 24)) is var read && read != text) problems.Add($"no day: {text} -> {read}");
            }
            finally
            {
                PromptLanguage.Set(language);
                try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("everyday sentences (12-24, third set): early in the morning, with whom, an exam, another place, next Friday, and what there is no setting for", async () =>
        {
            var problems = new List<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "w20c-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            try
            {
                async Task<(CogniCustosRuntime R, ChatReply Reply)> Say(string code, string said, string? entry, params string[] frames)
                {
                    PromptLanguage.Set(code);
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 24, 9, 0, 0);
                    if (entry?.Split('|') is [var date, var start, var end, var title]) await runtime.Schedule.AddAsync(date, start, end, title, null);
                    else if (entry?.Split('|') is [var work, var due]) await runtime.Tasks.AddAsync(work, due);
                    runtime.AddModel(new FrameModel(frames));
                    runtime.FormFirst = false;
                    return (runtime, await runtime.ChatReplyAsync(said));
                }

                // a new entry waits as a card; one that is there and that the student's own words move is written at once (the user's rule of 12-24)
                static string Card(CogniCustosRuntime r) => string.Join("; ", r.Gate.All().Where(p => p.Status is ProposalStatus.Pending || p is { Status: ProposalStatus.Approved, Target: PlannerTools.TargetScheduleUpdate }).SelectMany(p => p.Changes).Select(c =>
                {
                    var root = JsonDocument.Parse(c.Payload).RootElement;
                    string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
                    return $"{F("title")}|{F("date")} {F("start")}|{F("place")}";
                }));

                foreach (var (code, said, entry, frame, want) in new[]
                {
                    ("zh", "周日一早七点跟社团去爬山", null, J("add", date: "周日", time: "七点"), "跟社团去爬山|2026-12-27 07:00|"),
                    ("zh", "周日一早七点跟社团去爬山", null, J("add", date: "周日", time: "一早七点", title: "跟社团去爬山", place: "社团"), "跟社团去爬山|2026-12-27 07:00|"),
                    ("zh", "周一早七点开会", null, J("add", date: "周一", time: "早七点", title: "开会"), "开会|2026-12-28 07:00|"),
                    ("zh", "周五下午三点在食堂和图书馆做调查", null, J("add", date: "周五", time: "下午三点", title: "做调查", place: "图书馆"), "做调查|2026-12-25 15:00|图书馆"),
                    ("en", "hiking with the club on Sunday at 7 am", null, J("add", date: "Sunday", time: "7 am", title: "hiking", place: "the club"), "hiking with the club|2026-12-27 07:00|"),
                    ("zh", "后天上午九点考线性代数", null, J("add", date: "后天", time: "上午九点", title: "线性代数"), "考线性代数|2026-12-26 09:00|"),
                    ("zh", "后天上午九点上线性代数", null, J("add", date: "后天", time: "上午九点", title: "线性代数"), "线性代数|2026-12-26 09:00|"),
                    ("en", "switch my Wednesday meeting to the library", "2026-12-30|15:00|16:00|Group meeting", J("change", date: "Wednesday", title: "meeting", place: "library"), "Group meeting|2026-12-30 15:00|library"),
                    ("en", "Switch the lab to room 204", "2026-12-30|15:00|16:00|Physics lab", J("change", title: "lab"), "Physics lab|2026-12-30 15:00|room 204"),
                    ("en", "swap my Wednesday meeting to Thursday", "2026-12-30|15:00|16:00|Group meeting", J("change", title: "meeting"), "Group meeting|2026-12-31 15:00|"),
                    ("zh", "把周三的小组会换到图书馆，时间改成下午四点", "2026-12-30|15:00|16:00|小组会", J("change", title: "小组会"), "小组会|2026-12-30 16:00|图书馆"),
                    ("zh", "周六晚上八点复习高数", null, J("add", date: "周六", time: "晚上八点", title: "高数"), "复习高数|2026-12-26 20:00|"),
                    ("en", "Can you switch the meeting to the cafe?", "2026-12-30|15:00|16:00|Group meeting", J("change", title: "meeting"), "Group meeting|2026-12-30 15:00|cafe"),
                    ("en", "could you swap my Wednesday meeting to Thursday", "2026-12-30|15:00|16:00|Group meeting", J("change", title: "meeting"), "Group meeting|2026-12-31 15:00|"),
                    ("en", "change the venue of my Wednesday meeting to Hall B", "2026-12-30|15:00|16:00|Group meeting", J("change", title: "meeting", place: "Hall B"), "Group meeting|2026-12-30 15:00|Hall B"),
                    ("en", "The quiz is on next Friday, not this Friday, at 2pm", null, J("add", date: "next Friday", time: "2pm", title: "quiz"), "quiz|2027-01-01 14:00|"),
                })
                {
                    var (r, reply) = await Say(code, said, entry, frame);
                    if (Card(r) != want) problems.Add($"'{said}': {Card(r)} — {reply.Answer}");
                    if (said.StartsWith("switch my", StringComparison.Ordinal) && (!reply.Answer.Contains("now at library", StringComparison.Ordinal) || !reply.Answer.Contains("stays the same", StringComparison.Ordinal)))
                        problems.Add($"'{said}' said as: {reply.Answer}");
                }

                // it is this month's 5th that is over, not this year's
                var (_, fifth) = await Say("zh", "5号10点看牙医", null, J("add", date: "5号", time: "10点", title: "看牙医"));
                if (!fifth.Answer.Contains("1月5日 周二 10:00–11:00 看牙医", StringComparison.Ordinal)) problems.Add($"5号: {fifth.Answer}");   // 12-26: the 5th that passed 19 days ago is next month's

                // one day read two ways is asked about by its words, not as two days given
                var (_, two) = await Say("en", "dentist next Friday at 3 pm", null, J("add", date: "next Friday", time: "3 pm", title: "dentist"));
                if (!two.Answer.Contains("\"next Friday\" can mean either", StringComparison.Ordinal) || two.Actions is not { Count: 2 }) problems.Add($"next Friday: {two.Answer} [{string.Join(" | ", two.Actions?.Select(a => a.Label) ?? [])}]");

                // said by the program, whatever the model would have said, and nothing is written; the last ones are not about its own settings
                foreach (var (code, said, words) in new[]
                {
                    ("zh", "把通知都关掉", "没有关掉全部提醒的开关"), ("zh", "帮我关闭所有提醒", "没有关掉全部提醒的开关"), ("zh", "把所有提醒取消", "没有关掉全部提醒的开关"), ("en", "turn off all notifications", "no switch that turns all reminders off"),
                    ("en", "Please turn the reminders off.", "no switch that turns all reminders off"), ("zh", "把字体换成楷体", "字体不能换"), ("zh", "能不能换个字体", "字体不能换"), ("en", "change the font to Comic Sans", "can't be changed"),
                    ("zh", "把简历的字体改成宋体", ""), ("zh", "怎么关掉通知", "提醒设置"), ("zh", "提醒怎么关", "提醒设置"), ("en", "how do I turn off notifications?", "Reminder settings"), ("zh", "怎么关掉微信通知", ""), ("en", "how do I turn off the lights", ""), ("en", "how do I change the font in Excel", ""), ("en", "turn off the reminder for my quiz", ""), ("zh", "把字体调大一点", ""),
                })
                {
                    var (r, reply) = await Say(code, said, null, J("chat"));
                    var plain = reply.Answer.Contains("没有关掉全部提醒的开关", StringComparison.Ordinal) || reply.Answer.Contains("no switch that turns", StringComparison.Ordinal) || reply.Answer.Contains("字体不能换", StringComparison.Ordinal) || reply.Answer.Contains("font of this program", StringComparison.Ordinal);
                    if (words.Length > 0 ? !reply.Answer.Contains(words, StringComparison.Ordinal) || r.Gate.Pending().Count > 0 : plain) problems.Add($"'{said}': {reply.Answer}");
                }

                // handed in already is nothing to do: the task is ticked off when there is one, and no new one is made (12-24)
                foreach (var (code, said, task) in new[]
                {
                    ("zh", "我今天早上已经把报告交了", ""), ("zh", "今天一早就把报告交了", ""), ("zh", "今天一早就把报告交了", "报告"), ("en", "I handed in the lab report this morning", ""), ("en", "I handed in the lab report this morning", "Lab report"),
                })
                {
                    PromptLanguage.Set(code);
                    var r = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    r.FrameClock = () => new DateTime(2026, 12, 24, 14, 0, 0);
                    if (task.Length > 0) await ((SqliteTaskStore)r.Tasks).AddAsync(task, "2026-12-25");
                    r.AddModel(new FrameModel(J("add", kind: "task", title: code == "zh" ? "报告" : "lab report")));
                    var reply = await r.ChatReplyAsync(said);
                    var cards = r.Gate.Pending().SelectMany(p => p.Changes).Select(c => c.Target).ToList();
                    if (task.Length == 0 ? cards.Count > 0 : cards is not ["tasks.complete"]) problems.Add($"'{said}' ({task}): {string.Join(",", cards)} — {reply.Answer}");
                }

                // a quiz is a test of the same course, and not its final exam, another course's test or a lecture
                foreach (var (thing, title, same) in new[] { ("ABC123 quiz", "ABC123 Test 1", true), ("ABC123 小测", "ABC123 第一次测验", true), ("ABC123 quiz", "ABC123 Final Exam", false), ("ABC123 quiz", "XYZ456 Test 1", false), ("ABC123 lab quiz", "ABC123 Test 1", false), ("quiz", "ABC123 Test 1", false) })
                    if (CogniCustosRuntime.ExactlyForTests(thing, title) != same) problems.Add($"{thing} / {title}: {!same}");

                // the quiz of another course is not the one meant, whatever word it is called by
                foreach (var (code, said, want) in new[] { ("en", "my ABC123 quiz got moved to Wednesday same time", "\"ABC123 quiz\" is not in your calendar"), ("zh", "把 ABC123 的测验改到周三下午四点", "没有找到「ABC123测验」") })
                {
                    var (mine, not) = await Say(code, said, "2026-12-29|15:00|17:00|XYZ456 Quiz 2 测验", J("change", title: code == "en" ? "quiz" : "测验"));
                    if (!not.Answer.Contains(want, StringComparison.Ordinal) || mine.Gate.Pending().Count > 0) problems.Add($"another course: {not.Answer}");
                }

                // the wrong day of the week: the one there is on another day is offered, and changed only once it is chosen
                var (other, wrong) = await Say("zh", "帮我把周四的测验改到上午", "2026-12-29|15:00|17:00|ABC123 第一次测验", J("change", title: "测验"));
                if (!wrong.Answer.Contains("周四没有「测验」，找到的是「ABC123 第一次测验」，12月29日", StringComparison.Ordinal) || other.Gate.Pending().Count > 0 || wrong.Actions is not [{ } it, _, _]) problems.Add($"a wrong day: {wrong.Answer} [{string.Join(" | ", wrong.Actions?.Select(a => a.Label) ?? [])}]");
                else
                {
                    var then = await other.ChatChoiceAsync(it.Id, it.Label);
                    if (then?.Answer.Contains("改到上午几点", StringComparison.Ordinal) != true) problems.Add($"a wrong day, chosen: {then?.Answer}");
                    await other.ChatReplyAsync("九点半");
                    if (Card(other) != "ABC123 第一次测验|2026-12-29 09:30|") problems.Add($"a wrong day, 九点半: {Card(other)}");
                }

                // the same for a task, and nothing of that name anywhere is still said to be nowhere
                var (due, dueDay) = await Say("en", "move Thursday's lab report to Friday", "lab report|2026-12-29", J("change", title: "lab report"));
                if (!dueDay.Answer.Contains("There is no \"lab report\" on Thursday. What there is: \"lab report\"", StringComparison.Ordinal) || due.Gate.Pending().Count > 0) problems.Add($"a wrong day of a task: {dueDay.Answer}");
                var (_, nowhere) = await Say("zh", "把周四的测验改到上午", "2026-12-29|15:00|17:00|组会", J("change", title: "测验"));
                if (!nowhere.Answer.Contains("都没有找到「测验」", StringComparison.Ordinal)) problems.Add($"nowhere: {nowhere.Answer}");

                // what the student moves is in the calendar at once (12-24), so Tuesday's quiz stands on Wednesday now: said, and changed only once it is chosen
                var (w, _) = await Say("zh", "把周二的测验改到周三同一时间", "2026-12-29|15:00|17:00|ABC123 第一次测验", J("change", title: "测验"), J("change", title: "测验"), J("supply"));
                var hour = await w.ChatReplyAsync("把周二的测验改到上午");
                if (!hour.Answer.Contains("周二没有「测验」，找到的是「ABC123 第一次测验」，12月30日", StringComparison.Ordinal) || hour.Actions is not [{ } here, ..]) problems.Add($"moved already: {hour.Answer}");
                else
                {
                    await w.ChatChoiceAsync(here.Id, here.Label);
                    await w.ChatReplyAsync("九点半");
                    if (!Card(w).StartsWith("ABC123 第一次测验|2026-12-30 09:30|", StringComparison.Ordinal)) problems.Add($"moved already, 九点半: {Card(w)}");
                }

                // a change read from a mail still waits: the hour asked for says where the thing is and where that card would put it
                var (letter, _) = await Say("zh", "你好", "2026-12-29|15:00|17:00|ABC123 第一次测验", J("chat"), J("change", title: "测验"), J("supply"));
                var row = (await letter.Schedule.ListRangeAsync("2026-12-29", "2026-12-29"))[0];
                letter.Gate.Propose("ABC123 第一次测验", "a mail", PlannerTools.TargetScheduleUpdate, $$"""{"id":{{row.Id}},"date":"2026-12-30","start":"15:00","end":"17:00","title":"ABC123 第一次测验"}""");
                var both = await letter.ChatReplyAsync("把周二的测验改到上午");
                if (!both.Answer.Contains("待确认里要改到 12月30日", StringComparison.Ordinal)) problems.Add($"a mail's change waits: {both.Answer}");
            }
            finally
            {
                PromptLanguage.Set(language);
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); } catch (IOException) { }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("everyday sentences (12-24, second set): the same hour on another day, a half of the day with no hour, and days in a row", async () =>
        {
            var problems = new List<string>();
            var folder = Path.Combine(AppContext.BaseDirectory, "w20b-" + Guid.NewGuid().ToString("N")[..6]);
            var language = PromptLanguage.Code;
            try
            {
                async Task<CogniCustosRuntime> With(string title, string date, string start, string end, params string[] frames)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    runtime.FrameClock = () => new DateTime(2026, 12, 24, 21, 0, 0);
                    if (title.Length > 0) await runtime.Schedule.AddAsync(date, start, end, title, null);
                    runtime.AddModel(new FrameModel(frames));
                    return runtime;
                }

                // a new entry waits as a card; one that is there and that the student's own words move is written at once (the user's rule of 12-24)
                static string Cards(CogniCustosRuntime r) => string.Join("; ", r.Gate.All().Where(p => p.Status is ProposalStatus.Pending || p is { Status: ProposalStatus.Approved, Target: PlannerTools.TargetScheduleUpdate }).SelectMany(p => p.Changes).Select(c =>
                {
                    var root = JsonDocument.Parse(c.Payload).RootElement;
                    string F(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : string.Empty;
                    return $"{F("title")} {F("date")} {F("start")}-{F("end")}".Trim();
                }));

                // "同一时间" has a 一时 in it, and was read as one o'clock
                foreach (var (code, title, said, want) in new[]
                {
                    ("zh", "ABC123 第一次测验", "把周二的测验改到周三同一时间", "2026-12-30 15:00-17:00"), ("zh", "ABC123 第一次测验", "把周二的测验改到周三，时间不变", "2026-12-30 15:00-17:00"),
                    ("zh", "ABC123 第一次测验", "周二的测验挪到周三同样的时间", "2026-12-30 15:00-17:00"), ("en", "ABC123 Test 1", "Move Tuesday's test to Wednesday, same time", "2026-12-30 15:00-17:00"),
                    ("en", "ABC123 Test 1", "my ABC123 test got moved to Wednesday same time", "2026-12-30 15:00-17:00"),
                    ("en", "ABC123 Test 1", "my ABC123 quiz got moved to Wednesday same time", "2026-12-30 15:00-17:00"), ("zh", "ABC123 第一次测验", "ABC123 的小测挪到周三同样的时间", "2026-12-30 15:00-17:00"), ("zh", "ABC123 第一次测验", "把周二的测验改到周三下午", "2026-12-30 15:00-17:00"),
                })
                {
                    PromptLanguage.Set(code);
                    var r = await With(title, "2026-12-29", "15:00", "17:00", J("change", title: "测验"));
                    var told = await r.ChatReplyAsync(said);
                    if (!Cards(r).Contains(want, StringComparison.Ordinal)) problems.Add($"'{said}': {Cards(r)} — {told.Answer}");
                }

                // moved to a half of the day it is not in: which hour, and the answer is one of that half, on the day that was said
                foreach (var (code, title, said, ask, answer, want) in new[]
                {
                    ("en", "ABC123 Test 1", "swap Tuesday's test to the morning", "What time in the morning", "9", "2026-12-29 09:00-11:00"),
                    ("en", "ABC123 Test 1", "Move Tuesday's test to Wednesday morning", "What time in the morning", "at 10", "2026-12-30 10:00-12:00"),
                    ("zh", "ABC123 第一次测验", "把周二的测验改到上午", "改到上午几点", "九点", "2026-12-29 09:00-11:00"),
                    ("zh", "ABC123 第一次测验", "把周二的测验换到周三晚上", "改到晚上几点", "八点", "2026-12-30 20:00-22:00"),
                    ("zh", "ABC123 第一次测验", "把周二的测验改到周三上午", "改到上午几点", "上午十点半", "2026-12-30 10:30-12:30"),
                })
                {
                    PromptLanguage.Set(code);
                    var r = await With(title, "2026-12-29", "15:00", "17:00", J("change", title: "测验"), J("supply"), J("supply"));
                    var asked = await r.ChatReplyAsync(said);
                    if (r.Gate.Pending().Count > 0 || !asked.Answer.Contains(ask, StringComparison.Ordinal)) problems.Add($"'{said}' not asked: {Cards(r)} — {asked.Answer}");
                    var told = await r.ChatReplyAsync(answer);
                    if (!Cards(r).Contains(want, StringComparison.Ordinal)) problems.Add($"'{said}' then '{answer}': {Cards(r)} — {told.Answer}");
                }

                // days in a row are all of them
                foreach (var (code, said, name, title, days) in new[]
                {
                    ("zh", "1月5号到7号去槟城玩", "去槟城玩", "去槟城玩", 3), ("zh", "1月5号到7号去槟城玩", "", "去槟城玩", 3), ("en", "Trip to Penang from Jan 5 to 7", "Trip to Penang", "Trip to Penang", 3), ("zh", "1月5号到10号回家", "回家", "回家", 6), ("en", "Trip to Ipoh from the 5th to the 8th", "Trip to Ipoh", "Trip to Ipoh", 4),
                })
                {
                    PromptLanguage.Set(code);
                    var r = await With("", "", "", "", J("add", title: name));
                    var asked = await r.ChatReplyAsync(said);
                    if (!asked.Answer.Contains(code == "zh" ? $"一共 {days} 天" : $"{days} days in all", StringComparison.Ordinal) || asked.Actions is not [{ } all, ..] || all.Label != (code == "zh" ? $"都加（{days}）" : $"Add all ({days})") || asked.Actions.Count > 5)
                    { problems.Add($"'{said}': {asked.Answer} [{string.Join(" | ", asked.Actions?.Select(a => a.Label) ?? [])}]"); continue; }
                    var next = await r.ChatChoiceAsync(all.Id, all.Label);
                    if (next?.Actions?.FirstOrDefault(a => a.Id.EndsWith(":allday", StringComparison.Ordinal)) is { } allDay) next = await r.ChatChoiceAsync(allDay.Id, allDay.Label);
                    var made = r.Gate.Pending().SelectMany(p => p.Changes).ToList();
                    if (made.Count != days || !Cards(r).Contains($"{title} 2027-01-05", StringComparison.Ordinal) || !Cards(r).Contains("2027-01-06", StringComparison.Ordinal)) problems.Add($"'{said}' all: {Cards(r)} — {next?.Answer}");
                }

                // the real 1.5B, 12-24: read as a question it was only said back ("好的，你将在28号到30号期间回老家。"); the day between is written as its ends are; "tomorrow noon" is no place
                foreach (var (code, said, name, label) in new[] { ("zh", "28号到30号回老家", "回老家", "29号"), ("en", "Trip to Penang from Jan 5 to 7", "Trip to Penang", "Jan 6") })
                {
                    PromptLanguage.Set(code);
                    var r = await With("", "", "", "", J("ask", title: name));
                    var asked = await r.ChatReplyAsync(said);
                    if (asked.Actions?.Any(a => a.Label == label) != true) problems.Add($"'{said}' as a question: {asked.Answer} [{string.Join(" | ", asked.Actions?.Select(a => a.Label) ?? [])}]");
                }

                PromptLanguage.Set("en");
                var lunch = await With("", "", "", "", J("add", title: "lunch with Amy", place: "tomorrow noon"));
                await lunch.ChatReplyAsync("lunch with Amy tomorrow noon");
                if (lunch.Gate.Pending().SelectMany(p => p.Changes).ToList() is not [var meal] || JsonDocument.Parse(meal.Payload).RootElement.TryGetProperty("place", out var where) && where.ValueKind == JsonValueKind.String) problems.Add("a day as the place: " + string.Join("; ", lunch.Gate.Pending().SelectMany(p => p.Changes).Select(c => c.Payload)));

                // nothing of this in a sentence that wants a text, asks, or counts how long; what is written out
                var today = new DateTime(2026, 12, 24);
                foreach (var (said, want) in new[]
                {
                    ("两周后交", "1月7号交"), ("再过三天考试", "12月27号考试"), ("两个月后毕业", "2027年2月24号毕业"), ("复习了两天", ""), ("学了三个星期后还是不会", ""), ("开学两周后交", ""), ("每三天后面", ""), ("再过两天就考试", ""), ("第三周后的课", ""), ("提交三天后出成绩", ""), ("第一周周四的课", ""), ("一周五天", ""),
                    ("due in two weeks", "due on 7 January"), ("in 3 days' time", "on 27 December"), ("two weeks from Friday", "on 8 January"), ("a week from now", "on 31 December"), ("read two chapters in a day", ""), ("in the next two weeks", ""), ("for two weeks", ""), ("within two weeks", ""),
                    ("by the 30th", "by 30 December"), ("on the 5th floor", ""), ("on the 5th of January", "on 5 January"), ("the 5th time", ""), ("Friday the 1st", "Friday 1 January"), ("January the 5th", "5 January"), ("on the 31st at 9 am", "on 31 December at 9 am"),
                    ("at half past six", "at 6:30"), ("quarter to one", "12:45"), ("quarter past 3 pm", "3:15 pm"), ("ten past nine", "9:10"), ("the second half past us", ""), ("a quarter to go", ""), ("from six to ten tonight", "from 6 to 10 tonight"), ("at one of the labs", ""), ("eight pm", "8 pm"), ("by two people", ""), ("chapter one", ""), ("half of the class", ""),
                })
                    if (RelativeDates.SpelledOut(said, today) is var got && got != (want.Length == 0 ? said : want)) problems.Add($"'{said}' written out: '{got}'");

                PromptLanguage.Set("zh");
                foreach (var said in new[] { "帮我写一段话说明周六下午三点的讲座讲什么", "把“周六下午三点开会”翻译成英文", "周六下午三点的讲座是关于什么的", "讲讲线性代数第三章", "大约周六下午三点的讲座讲什么" })
                {
                    var r = await With("", "", "", "", J("ask", title: "讲座"));
                    await r.ChatReplyAsync(said);
                    if (r.Gate.Pending().Count > 0) problems.Add($"'{said}' put down: {Cards(r)}");
                }
            }
            finally
            {
                PromptLanguage.Set(language);
                try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ }
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });

        await Check("time edges: a day said by its place in a week or a month, or beside another day, is that day (12-24): 'the Monday after next' was the next Monday, 'the first Monday in January' 28 December, 下周的今天 today", () =>
        {
            var (problems, today) = (new List<string>(), new DateTime(2026, 12, 24));   // a Thursday
            foreach (var (said, want) in new[]
            {
                ("my internship starts the Monday after next", "2027-01-04"), ("the week after next on Tuesday", "2027-01-05"), ("lunch on Friday after next", "2027-01-08"), ("next next Monday at 9 am", "2027-01-04"),
                ("next week on Friday", "2027-01-01"), ("Friday next week", "2027-01-01"), ("Wednesday next week", "2026-12-30"), ("a week on Monday", "2027-01-04"), ("Monday week", "2027-01-04"), ("Monday week 3 lecture", "2026-12-28"),
                ("Friday in two weeks", "2027-01-08"), ("two weeks on Friday", "2027-01-08"), ("a fortnight on Friday", "2027-01-08"), ("the first Monday in January", "2027-01-04"), ("the last Friday of the month", "2026-12-25"),
                ("the first Monday of the month", "2027-01-04"), ("the second Tuesday of next month", "2027-01-12"), ("the third Thursday in December", "2026-12-17"), ("the first Monday in October", "2027-10-04"),
                ("the day after Christmas", "2026-12-26"), ("two days before New Year's Day", "2026-12-30"), ("the day before New Year's Eve at 5 pm", "2026-12-30"), ("the day after tomorrow", "2026-12-26"), ("two days before Friday", "2026-12-23"),
                ("再下周三", "2027-01-06"), ("大下周三", "2027-01-06"), ("下下周三", "2027-01-06"), ("下周的今天", "2026-12-31"), ("下个月的今天", "2027-01-24"), ("元旦前一天", "2026-12-31"), ("元旦前一晚八点", "2026-12-31"), ("元旦后第二天", "2027-01-02"),
                ("圣诞节后两天", "2026-12-27"), ("1月5日前一天", "2027-01-04"), ("下个月五号", "2027-01-05"), ("下月5号下午三点", "2027-01-05"), ("这个月三十号", "2026-12-30"), ("一月的第一个周一", "2027-01-04"), ("下个月第二个周三", "2027-01-13"),
                ("这个月最后一个周五", "2026-12-25"), ("三十号小组会", ""), ("十二月二十九号晚上", "2026-12-29"), ("在三号楼开会", ""), ("第三号作业", ""),
            })
                if (string.Join(" ", ImageEvents.DatesIn(RelativeDates.SpelledOut(said, today), today).Select(d => d.Date.ToString("yyyy-MM-dd"))) is var got && got != want) problems.Add($"'{said}' = '{RelativeDates.SpelledOut(said, today)}' = '{got}', want '{want}'");
            // the weekend beside a holiday: on that weekend itself it is this one; later it is next year's, and no day of this year (01-02)
            foreach (var (now, said, want) in new[]
            {
                ("2026-12-24", "the weekend after new year", "2027-01-02 2027-01-03"), ("2027-01-01", "the weekend after new year", "2027-01-02 2027-01-03"), ("2027-01-02", "the weekend after new year", "2027-01-02 2027-01-03"),
                ("2027-01-03", "元旦后的那个周末", "2027-01-02 2027-01-03"), ("2027-01-02", "元旦后的那个周末", "2027-01-02 2027-01-03"), ("2027-01-04", "元旦后的那个周末", "2028-01-08 2028-01-09"), ("2027-01-07", "the weekend after new year", "2028-01-08 2028-01-09"),
                ("2026-12-26", "the weekend after christmas", "2026-12-26 2026-12-27"), ("2026-12-28", "圣诞节后的那个周末", "2028-01-01 2028-01-02"), ("2027-01-02", "the weekend before christmas", "2027-12-18 2027-12-19"), ("2027-01-04", "the weekend after 10 January", "2027-01-16 2027-01-17"),
            })
                if (DateTime.Parse(now, CultureInfo.InvariantCulture) is var on && string.Join(" ", ImageEvents.DatesIn(RelativeDates.SpelledOut(said, on), on).Select(d => d.Date.ToString("yyyy-MM-dd"))) is var got && got != want)
                    problems.Add($"on {now}, '{said}' = '{RelativeDates.SpelledOut(said, on)}' = '{got}', want '{want}'");
            // in a mail, a notice or a picture the line stays as it is, and the whole saying is the day
            foreach (var (line, want) in new[]
            {
                ("The class on Friday next week is cancelled", "2027-01-01"), ("next week Friday", "2027-01-01"), ("The quiz will be held on the first Monday in January at 10 am", "2027-01-04"), ("Submission is due the Monday after next", "2027-01-04"),
                ("replacement class next week on Wednesday, 2 pm", "2026-12-30"), ("Please submit by Friday of next week", "2027-01-01"), ("Test on Tuesday the week after next", "2027-01-05"), ("Every first Monday of the month", "2027-01-04"),
                ("The class on Wednesday is moved to Friday next week", "2026-12-30 2027-01-01"), ("The class on 30 December is moved to Friday next week", "2026-12-30 2027-01-01"), ("Labs on Monday and Friday next week", "2026-12-28 2027-01-01"),
                ("next week Monday and Friday", "2026-12-28 2027-01-01"), ("Quiz on Friday next week (1 January)", "2027-01-01"), ("There is no class next week. Friday's lab is on", "2026-12-25"), ("Meeting on 5 January at 3 pm", "2027-01-05"),
                ("Kelas pada hari Jumaat minggu depan dibatalkan", "2027-01-01"), ("minggu depan hari Rabu", "2026-12-30"), ("测验在下个月第二个周三", "2027-01-13"), ("元旦前一天放假", "2026-12-31"), ("补课安排在下周的今天", "2026-12-31"),
                ("下个月五号交", "2027-01-05"), ("下周三和周五", "2026-12-30 2027-01-01"), ("下周一、周三和周五下午两点", "2026-12-28 2026-12-30 2027-01-01"), ("下下周一和周三", "2027-01-04 2027-01-06"), ("1月5日前一天交", "2027-01-04"),
                ("The day after the exam we go home", ""), ("这周五下午三点", "2026-12-25"),
            })
                if (string.Join(" ", ImageEvents.DatesIn(line, today).Select(d => d.Date.ToString("yyyy-MM-dd"))) is var got && got != want) problems.Add($"in a line, '{line}' = '{got}', want '{want}'");
            // hours that say no half of the day but go from the morning to the afternoon, and "half twelve"
            foreach (var (said, want) in new[]
            {
                ("早九晚五", "上午九点到下午五点"), ("周六九点到五点实习", "周六上午九点到下午五点实习"), ("晚上九点到一点值班", ""), ("九点到十一点", ""), ("I'm working both days, 9 to 5", "I'm working both days, 9am to 5pm"), ("Read chapters 9 to 5", ""),
                ("I scored 9 to 5 in the game", ""), ("lunch at half 12", "lunch at 12:30"), ("about half the class", ""), ("10am to 12 study", "10am to 12pm study"), ("10pm to 2 party", "10pm to 2am party"), ("2pm to 4 gym", "2pm to 4pm gym"), ("2pm to 4 people", ""),
            })
                if (RelativeDates.SpelledOut(said, today) is var got && got != (want.Length == 0 ? said : want)) problems.Add($"'{said}' written out: '{got}'");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("time edges: minutes in Chinese numerals need no 分 (W20, 12-24): 早上七点四十 is 07:40, 晚上十一点五十九 is 23:59, and 三点十个人 is 3 o'clock", () =>
        {
            var problems = new List<string>();
            foreach (var (text, want) in new[]
            {
                ("早上七点四十的火车", "07:40"), ("周日晚上十一点五十九", "23:59"), ("上午九点零五", "09:05"), ("下午三点十五张老师的课", "15:15"), ("晚上八点二十五分", "20:25"), ("下午两点四十到四点二十", "14:40-16:20"),
                ("上午八点三十", "08:30"), ("下午三点二十日语课", "15:20"), ("晚上七点半", "19:30"), ("下午三点一刻", "15:15"), ("上午9点四十", "09:40"), ("下午两点五十人文讲座", "14:50"),
                ("下午三点十个人开会", "15:00"), ("下午三点五十人开会", "15:00"), ("下午三点二十号楼集合", "15:00"), ("下午三点十楼开会", "15:00"), ("早上六点十公里跑步", "06:00"), ("下午三点二十组会", "15:20"), ("上午九点十点都行", "09:00"), ("下午三点一起去", "15:00"), ("晚上八点二十二月的报告", "20:00"),
            })
                if (string.Join(" ", SpokenTimes.FindAll(text).Select(f => f.Start + (f.End is null ? "" : "-" + f.End))) is var got && got != want) problems.Add($"FindAll('{text}') = '{got}', want '{want}'");
            foreach (var (text, want) in new[] { ("今晚十二点四十的球赛", "00:40"), ("今晚十二点十五", "00:15"), ("今晚十二点", "00:00") })
                if (SpokenTimes.NightTwelve(text)?.Time is var got && got != want) problems.Add($"NightTwelve('{text}') = '{got}', want '{want}'");
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("time edges: an English time with a dot is read whole (line Q, 12-24): 9.10 am is 09:10, 3.05 pm is 15:05, and version 2.30 is no time", () =>
        {
            var problems = new List<string>();
            foreach (var (text, want) in new[]
            {
                ("meet me at 9.10 am", "09:10"), ("3.05 pm", "15:05"), ("9.10am", "09:10"), ("8.00 p.m.", "20:00"), ("9.30 to 11.15 am", "09:30-11:15"), ("2.30-4 pm", "14:30-16:00"),
                ("9:10 am", "09:10"), ("9 am", "09:00"), ("See the notice.9 am class", "09:00"),
                ("version 2.30", ""), ("GPA 3.75, chapter 9.10", ""), ("chapter 1.9 am I right", ""), ("9.75 am", ""),
            })
            {
                var got = string.Join(" ", SpokenTimes.FindAll(text).Select(f => f.Start + (f.End is null ? "" : "-" + f.End)));
                if (got != want) problems.Add($"FindAll('{text}') = '{got}', want '{want}'");
            }

            foreach (var (text, want) in new[] { ("9.10pm to 12", "21:10 00:00 next"), ("10.30pm to 1.30am", "22:30 01:30 next"), ("10.30 pm - 2.15", "22:30 02:15 next"), ("10pm to 2.", "22:00 02:00 next") })
                if (SpokenTimes.Backwards(text) is var b && (b is { } x ? $"{x.Start} {x.End} {(x.NextDay ? "next" : "ask")}" : "none") is var got && got != want) problems.Add($"Backwards('{text}') = '{got}', want '{want}'");

            var today = new DateTime(2026, 12, 10);
            foreach (var (text, want) in new[]
            {
                ("add a meeting tomorrow at 9.10 am", "2026-12-11 09:10-10:10"), ("add a meeting tomorrow 3.05 pm", "2026-12-11 15:05-16:05"), ("add a meeting tomorrow 9.30 to 11.15 am", "2026-12-11 09:30-11:15"),
                ("study tomorrow until 5.30 pm", "2026-12-11 end 5.30 pm"), ("add a talk on version 2.30 tomorrow", "2026-12-11 no time"), ("add a meeting tomorrow at 9.10", "2026-12-11 ask 9.10"),
                // 12-29: an hour in Malay without its half of the day, and so many hours, which is none
                ("mesyuarat kumpulan esok jam 7", "2026-12-11 ask jam 7"), ("mesyuarat kumpulan esok pukul 7.30", "2026-12-11 ask pukul 7.30"), ("mesyuarat kumpulan esok jam 7 malam", "2026-12-11 19:00-20:00"), ("belajar esok selama 2 jam 30 minit", "2026-12-11 no time"),
            })
            {
                var read = IntentFrame.Read(new IntentFrameValue("add", "event", [], false, "", "", "", ""), text, today, fresh: true);
                var got = $"{read.Date:yyyy-MM-dd} " + (read.EndOnly is { } only ? "end " + only : read.TimeUnread || read.AmPmUnclear ? "ask " + read.TimeWords : read.Start is null ? "no time" : $"{read.Start}-{read.End}");
                if (got.Replace("ask at ", "ask ", StringComparison.Ordinal) != want) problems.Add($"'{text}': {got} (want {want})");
            }

            // the buttons of "is it morning or afternoon?", and an end said alone
            foreach (var (afternoon, want) in new[] { (false, "09:10"), (true, "21:10") })
                if (IntentFrame.WithPeriod("at 9.10", afternoon, true)?.Start is var start && start != want) problems.Add($"at 9.10, afternoon {afternoon}: {start ?? "none"}");
            if (IntentFrame.EndAfter("5.30 pm", "15:00", true) is var end && end != "17:30") problems.Add($"until 5.30 pm: {end ?? "none"}");

            if (SpokenTimes.Hint("meet at 9.10 am") is var hint && (!hint.Contains("9.10 am → 09:10", StringComparison.Ordinal))) problems.Add("the line for the model: " + hint);
            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("time edges: a computer with a Thai, Arabic, Persian or Indonesian format stores the same dates and times as any other", async () =>
        {
            var (was, wasDefault) = (CultureInfo.CurrentCulture, CultureInfo.DefaultThreadCurrentCulture);
            var problems = new List<string>();
            var at = new DateTime(2026, 12, 24, 14, 5, 0);
            try
            {
                foreach (var name in new[] { "th-TH", "ar-SA", "fa-IR", "id-ID", "fi-FI", "ms-MY", "zh-CN", "en-US" })
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
                    SteadyCulture.Use();
                    var here = at.ToString("yyyy-MM-dd HH:mm") + " " + $"{at:yyyy-MM-dd}" + " " + $"{at:MM/dd}";
                    var elsewhere = string.Empty;
                    var thread = new Thread(() => elsewhere = at.ToString("yyyy-MM-dd HH:mm"));
                    thread.Start();
                    thread.Join();
                    if (here != "2026-12-24 14:05 2026-12-24 12/24") problems.Add($"{name}: '{here}'");
                    if (elsewhere != "2026-12-24 14:05") problems.Add($"{name}, another thread: '{elsewhere}'");
                    if (CultureInfo.CurrentCulture.Name != name) problems.Add($"{name} became '{CultureInfo.CurrentCulture.Name}'");
                }

                // from the format to the calendar: an entry the assistant proposes there, confirmed, is on that day
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
                SteadyCulture.Use();
                using var rig = new PortalRig("time-edges-th");
                await rig.Runtime.Schedule.AddAsync(at.ToString("yyyy-MM-dd"), at.ToString("HH:mm"), at.AddHours(1).ToString("HH:mm"), "made-up", null);
                var found = await rig.Runtime.Schedule.ListRangeAsync("2026-12-24", "2026-12-24");
                if (found is not [{ Date: "2026-12-24", Start: "14:05", End: "15:05" }]) problems.Add($"stored: {string.Join(",", found.Select(b => b.Date + " " + b.Start))}");
            }
            finally
            {
                CultureInfo.CurrentCulture = was;
                CultureInfo.DefaultThreadCurrentCulture = wasDefault;
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return problems.Count == 0;
        });
    }
}
