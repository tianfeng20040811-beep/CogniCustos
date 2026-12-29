using System.Text.Json.Nodes;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 47, 3-4: the study plan for 7 or 14 days.</summary>
internal static partial class Program
{
    private static async Task PlanDaysChecks()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        // the first step of the design: made-up tasks, each planned both ways
        await Check("plan days: twelve tasks due in 3 to 20 days: 14 days finish as many before their deadlines as 7 or more, and no day goes over its limit", () =>
        {
            var now = new DateTime(2027, 3, 1, 10, 0, 0); // a Monday
            var today = DateOnly.FromDateTime(now);
            string[] names = ["SDLC 测验", "读第 3 章", "数据库大作业", "CAT304 Final Report", "期末考试", "读论文", "Quiz 2", "实验报告", "组织行为学测验", "整理笔记", "小组项目展示", "算法作业"];
            string[] guidances = ["", "每天最多 2 小时。周五下午不排复习。", "周末不排复习。晚上8点以后不排。"];
            var problems = new List<string>();
            var better = 0;
            for (var seed = 0; seed < 40; seed++)
            {
                var random = new Random(seed);
                // the first set is the design's own: spread evenly over 3 to 20 days
                var tasks = names.Select((name, i) => new TaskItem(i + 1, name, today.AddDays(seed == 0 ? 3 + i * 17 / 11 : random.Next(3, 21)).ToString("yyyy-MM-dd"), false)).ToList();
                var calendar = Enumerable.Range(0, seed == 0 ? 0 : 20).Select(i =>
                {
                    var from = random.Next(9, 20);
                    return new ScheduleBlock(100 + i, today.AddDays(random.Next(0, 14)).ToString("yyyy-MM-dd"), $"{from:00}:00", $"{from + 2:00}:00", "课 " + i, null);
                }).ToList();
                var guidance = guidances[seed % 3];
                var seven = StudyPlanner.Draft(now, tasks, calendar, guidance);
                var fourteen = StudyPlanner.Draft(now, tasks, calendar, guidance, StudyPlanner.LongPlanDays);
                int Placed(StudyPlanDraft d, int id) => d.Blocks.Where(b => b.TaskId == id).Sum(b => (int)(b.End - b.Start).TotalMinutes);
                bool Whole(StudyPlanDraft d, TaskItem t) => StudyPlanner.Needed(t) is var (blocks, minutes) && Placed(d, t.Id) >= blocks * minutes;
                var whole7 = tasks.Count(t => Whole(seven, t));
                var whole14 = tasks.Count(t => Whole(fourteen, t));
                if (whole14 > whole7) better++;
                if (whole14 < whole7) problems.Add($"set {seed}: {whole7} tasks whole with 7 days, {whole14} with 14");
                foreach (var (d, days) in new[] { (seven, 7), (fourteen, 14) })
                {
                    if (d.Days != days || d.Blocks.Any(b => b.Date < today || b.Date > today.AddDays(days - 1))) problems.Add($"set {seed}, {days} days: a block outside the plan");
                    foreach (var day in d.Blocks.GroupBy(b => b.Date))
                        if (day.Sum(b => (b.End - b.Start).TotalMinutes) > d.Preferences.CapOn(day.Key.DayOfWeek)) problems.Add($"set {seed}, {days} days: {day.Key:MM-dd} is over the daily limit");
                    foreach (var b in d.Blocks)
                    {
                        if (b.Date >= b.Due) problems.Add($"set {seed}, {days} days: {b.Title} on {b.Date:MM-dd} is not before its deadline");
                        if (calendar.Any(c => c.Date == b.Date.ToString("yyyy-MM-dd") && TimeSpan.Parse(c.Start) < b.End && b.Start < TimeSpan.Parse(c.End))) problems.Add($"set {seed}, {days} days: a block over the calendar");
                    }
                }

                if (seed == 0)
                    foreach (var t in tasks)
                        Console.WriteLine($"      {t.Due![5..]} {t.Title}: needs {StudyPlanner.Needed(t).Blocks * StudyPlanner.Needed(t).Minutes} min; 7 days {Placed(seven, t.Id)}, 14 days {Placed(fourteen, t.Id)}");
                if (seed == 0) Console.WriteLine($"      whole: {whole7} of 12 with 7 days, {whole14} with 14; blocks {seven.Blocks.Count} and {fourteen.Blocks.Count} ({fourteen.Blocks.Count(b => b.Date > today.AddDays(6))} in the second week)");
            }

            foreach (var p in problems.Take(8)) Console.WriteLine("      " + p);
            Console.WriteLine($"      40 sets, {better} better with 14 days, {problems.Count} problems");
            return Task.FromResult(problems.Count == 0 && better > 0);
        });

        await Check("plan days: a weekly limit holds for each of the two weeks, in the draft and when it is read back", () =>
        {
            var now = new DateTime(2027, 3, 1, 10, 0, 0);
            var today = DateOnly.FromDateTime(now);
            var tasks = Enumerable.Range(1, 8).Select(i => new TaskItem(i, "期末考试 " + i, today.AddDays(12 + i % 6).ToString("yyyy-MM-dd"), false)).ToList();
            const string guidance = "每周最多 6 小时";
            var draft = StudyPlanner.Draft(now, tasks, [], guidance, StudyPlanner.LongPlanDays);
            int Week(int week) => draft.Blocks.Where(b => (b.Date.DayNumber - today.DayNumber) / 7 == week).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            var own = Own("plandays-week");
            var review = StudyPlanner.Review(now, StudyPlanner.Stage(CogniCustosRuntime.Create(own).Gate, draft, today)!, tasks, [], guidance);
            Drop(own);
            Console.WriteLine($"      week 1: {Week(0)} min, week 2: {Week(1)} min, against the guidance when read back: {review.Blocks.Count(b => b.Issue == BlockIssue.Guidance)}");
            return Task.FromResult(draft.Preferences.MaxMinutesPerWeek == 360 && Week(0) is > 270 and <= 360 && Week(1) is > 270 and <= 360
                && review.Days == 14 && review.Blocks.All(b => b.Issue == BlockIssue.None));
        });

        await Check("plan days: how far a named time reaches from a Wednesday", () =>
        {
            var today = new DateOnly(2026, 12, 23); // a Wednesday: this week ends on the 27th
            (string Said, int? Days)[] table =
            [
                ("下周", 12), ("下周末", 12), ("下下周", 19), ("周末", 5), ("明天", 2), ("今天", 1), ("周五", 3), ("下周三", 8), ("1月3日", 12),
                ("两周", 14), ("接下来两周", 14), ("两个星期", 14), ("未来 14 天", 14), ("十天内", 10), ("三周", 21), ("十四天", 14), ("二十天", 20),
                ("这个月", 9), ("月底", 9), ("下个月", 40), ("1月", 40), ("12月", 9), ("假期", null), ("考试周", null), ("", null),
                ("next week", 12), ("next weekend", 12), ("the next two weeks", 14), ("10 days", 10), ("fortnight", 14), ("this month", 9), ("next month", 40), ("tomorrow", 2),
                ("minggu depan", 12), ("dua minggu", 14),
            ];
            var wrong = table.Where(t => StudyPlanner.DaysTo(t.Said, today) != t.Days).Select(t => $"{t.Said}: {StudyPlanner.DaysTo(t.Said, today)?.ToString() ?? "null"}, not {t.Days?.ToString() ?? "null"}").ToList();
            // 14 days are planned exactly when 7 cannot hold it and 14 can
            wrong.AddRange(table.Where(t => StudyPlanner.DaysAsked(t.Said, today) != (t.Days is > 7 and <= 14 ? 14 : null)).Select(t => $"{t.Said}: asked for {StudyPlanner.DaysAsked(t.Said, today)}"));
            foreach (var w in wrong) Console.WriteLine("      " + w);
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("plan days: 14 days asked for in the chat are planned and said; a month is not; a waiting draft keeps its days", async () =>
        {
            var own = Own("plandays-chat");
            var language = PromptLanguage.Code;
            try
            {
                PromptCatalog.ConfigureLanguage("zh-CN");
                var runtime = CogniCustosRuntime.Create(own);
                var today = DateOnly.FromDateTime(DateTime.Now);
                await runtime.Tasks.AddPlannedAsync("CAT304 Final Report", today.AddDays(6).ToString("yyyy-MM-dd"), "short", null);
                // enough for more than a week: the planner takes the earliest free days first
                foreach (var exam in new[] { "数据库期末考试", "组织行为学期末考试", "SDLC 期末考试" })
                    await runtime.Tasks.AddPlannedAsync(exam, today.AddDays(18).ToString("yyyy-MM-dd"), "short", null);
                async Task<StudyPlanAnswer?> Ask(string text)
                {
                    var reply = await runtime.ChatReplyAsync(text);
                    Console.WriteLine($"      {text} → {reply.Answer}");
                    return reply.StudyPlan;
                }

                var two = await Ask("帮我安排接下来两周的复习");
                var problems = new List<string>();
                if (two?.Review is not { Days: 14 } first || !first.Live.Any(b => b.Block.Date > today.AddDays(6)) || first.Live.All(b => b.Block.Date > today.AddDays(6))) problems.Add("not 14 days with blocks in both weeks");
                if (two?.Sentence.EndsWith("排了 14 天，包括你说的「接下来两周」。", StringComparison.Ordinal) != true) problems.Add("the 14 days are not said");
                if (runtime.StudyPlanDays != 7) problems.Add("asking once changed the student's own choice");

                // the draft of 14 days waits: asked for this week it comes back as it is
                var again = await Ask("帮我安排这周的复习");
                if (again is not { Outcome: PlanOutcome.Reopened, Review.Days: 14 }) problems.Add("the waiting draft lost its 14 days");
                runtime.DiscardStudyPlan(runtime.PendingStudyPlan()!.Id);

                var month = await Ask("帮我安排下个月的复习");
                if (month?.Review?.Days != 7 || !month.Sentence.Contains("从今天排 7 天，没有单独按“下个月”排", StringComparison.Ordinal)) problems.Add("a month: planned as if it were followed");
                // 12-29: a waiting draft of 7 days that is asked for two weeks grows to them, and says so
                var grown = await Ask("帮我排两周的学习计划");
                if (grown is not { Outcome: PlanOutcome.ToppedUp, Review.Days: 14 } || !grown.Sentence.StartsWith("今天的草稿已经排到 14 天：", StringComparison.Ordinal) || grown.Sentence.Contains("之前那份草稿", StringComparison.Ordinal))
                    problems.Add("a waiting 7-day draft asked for two weeks did not grow: " + grown?.Sentence);
                foreach (var p in problems) Console.WriteLine("      PROBLEM " + p);
                return problems.Count == 0;
            }
            finally
            {
                PromptCatalog.ConfigureLanguage(language);
                Drop(own);
            }
        });

        await Check("plan days: the draft keeps its days through a restart, a left-out block and planning again; an older draft without them is 7", async () =>
        {
            var own = Own("plandays-keep");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var now = new DateTime(2027, 3, 1, 10, 0, 0);
                foreach (var (title, due) in new[] { ("SDLC 测验", "2027-03-05"), ("数据库期末考试", "2027-03-16"), ("实验报告", "2027-03-18") })
                    await runtime.Tasks.AddPlannedAsync(title, due, "short", null);
                var made = await runtime.PlanStudyAsync(now, days: 14);
                var id = made.ProposalId!;
                var problems = new List<string>();
                void Want(bool ok, string what) { if (!ok) problems.Add(what); }
                Want(made.Review?.Days == 14 && runtime.Gate.Get(id)!.Changes.All(c => JsonNode.Parse(c.Payload)!["days"]!.GetValue<int>() == 14), "the days are not written on every block");
                Want(runtime.SetStudyPlanBlock(id, 0, leftOut: true).Ok && StudyPlanner.DaysOf(runtime.Gate.Get(id)!) == 14
                     && JsonNode.Parse(runtime.Gate.Get(id)!.Changes[0].Payload)!["days"]!.GetValue<int>() == 14, "a left-out block lost the days");
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                var restarted = CogniCustosRuntime.Create(own);
                var review = await restarted.ReviewStudyPlanAsync(now);
                Want(review is { Days: 14 } && review.Blocks.Any(b => b.Block.Date > DateOnly.FromDateTime(now).AddDays(6)), "after a restart the draft is not 14 days");
                var moved = await restarted.ReplanStudyAsync(id, now, moveRemoved: true);
                Want(moved.Review?.Days == 14, "moving a block made it " + moved.Review?.Days);
                var full = await restarted.ReplanStudyAsync(id, now, moveRemoved: false, days: 7);
                Want(full is { Outcome: PlanOutcome.Drafted, Review.Days: 7 } && full.ProposalId == id && StudyPlanner.DaysOf(restarted.Gate.Get(id)!) == 7, $"planning again for 7 days: {full.Outcome} {full.Review?.Days}");

                // the day after: a 7-day draft is topped up as 7 days, or as 14 when those were asked for
                var topped = await restarted.PlanStudyAsync(now.AddDays(1), days: 14);
                Want(topped.Review?.Days == 14, $"topping up for 14 days: {topped.Outcome} {topped.Review?.Days}");

                // a draft from before 3-4 says nothing about its days
                var changes = restarted.Gate.Get(id)!.Changes.Select(c =>
                {
                    var payload = JsonNode.Parse(c.Payload)!.AsObject();
                    payload.Remove("days");
                    return c with { Payload = payload.ToJsonString() };
                }).ToList();
                restarted.Gate.Reject(id);
                var old = restarted.Gate.ProposeSet("学习计划", "old", changes, StudyPlanner.Tag);
                var read = await restarted.ReviewStudyPlanAsync(now.AddDays(1));
                Want(StudyPlanner.DaysOf(old) == 7 && read is { Days: 7 } && read.ProposalId == old.Id, "an older draft is not read as 7 days");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally
            {
                Drop(own);
            }
        });

        await Check("plan days: two confirmed weeks are in the calendar once; the next plan does not give the second week's tasks their time again", async () =>
        {
            var own = Own("plandays-wrote");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                foreach (var t in await runtime.Tasks.ListAsync()) await runtime.Tasks.CompleteAsync(t.Id);
                var now = new DateTime(2027, 3, 1, 10, 0, 0);
                foreach (var (title, due) in new[] { ("SDLC 测验", "2027-03-05"), ("读第 9 章", "2027-03-12"), ("数据库大作业", "2027-03-14"), ("组织行为学测验", "2027-03-13"), ("算法作业", "2027-03-14") })
                    await runtime.Tasks.AddPlannedAsync(title, due, "short", null);
                var made = await runtime.PlanStudyAsync(now, days: 14);
                var (result, written) = await runtime.ConfirmStudyPlanAsync(made.ProposalId!, now);
                var entries = (await runtime.Schedule.ListRangeAsync("2027-03-01", "2027-03-14")).Where(b => StudyPlanner.IsStudyTitle(b.Title)).ToList();
                var second = entries.Count(b => string.CompareOrdinal(b.Date, "2027-03-08") >= 0);
                var next = await runtime.PlanStudyAsync(now.AddDays(1), days: 7);
                Console.WriteLine($"      wrote {written.Count}, in the calendar {entries.Count} ({second} in the second week); asked again: {next.Outcome}, {next.Draft?.Blocks.Count ?? 0} blocks");
                return result.Ok && written.Count == entries.Count && second > 0 && entries.Count > second && next.Outcome == PlanOutcome.Covered;
            }
            finally
            {
                Drop(own);
            }
        });

        await Check("plan days: blocks of a task that is done or deleted since are off: read back, not counted, not written", async () =>
        {
            var own = Own("plandays-off");
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var now = new DateTime(2027, 3, 1, 10, 0, 0);
                var quiz = await runtime.Tasks.AddPlannedAsync("SDLC 测验", "2027-03-05", "short", null);
                await runtime.Tasks.AddPlannedAsync("读第 3 章", "2027-03-04", "short", null);
                var made = await runtime.PlanStudyAsync(now);
                var all = made.Review!.Blocks.Count;
                var mine = made.Review.Blocks.Count(b => b.Block.TaskId == quiz);
                await runtime.Tasks.CompleteAsync(quiz);
                var review = (await runtime.ReviewStudyPlanAsync(now))!;
                var off = review.Blocks.Where(b => b.Issue == BlockIssue.Off).ToList();
                var (result, written) = await runtime.ConfirmStudyPlanAsync(made.ProposalId!, now);
                var entries = (await runtime.Schedule.ListRangeAsync("2027-03-01", "2027-03-14")).Where(b => StudyPlanner.IsStudyTitle(b.Title)).ToList();
                Console.WriteLine($"      {all} blocks, {off.Count} off, {review.Live.Count} live; written {written.Count}: {string.Join(", ", entries.Select(e => e.Title))}");
                return mine > 0 && off.Count == mine && off.All(b => StudyPlanner.TaskNameIn(b.Block.Title) == "SDLC 测验") && review.Live.Count == all - mine && review.Passed == 0
                       && result.Ok && written.Count == all - mine && entries.Count == all - mine && entries.All(e => !e.Title.Contains("测验", StringComparison.Ordinal));
            }
            finally
            {
                Drop(own);
            }
        });
    }
}
