using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 02 (8, P2 kept: F2-2 and F2-3): study time in minutes by link or by title, limits, block length, what is reported.</summary>
internal static partial class Program
{
    private static async Task PlanP2ChecksAsync()
    {
        // a Monday morning, so the week and the clock are fixed
        var monday = DateTime.Today.AddDays(((int)DayOfWeek.Monday - (int)DateTime.Today.DayOfWeek + 7) % 7).AddHours(8);
        string D(int days) => monday.AddDays(days).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        await Check("plan F3-3: a cloud model gets the time rules, not the student's sentences about time", () =>
        {
            var before = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var cloud = StudyPlanner.GuidanceForCloud("周五下午不排，因为要去清真寺。回答先给结论，再给要点。每天最多 2 小时");
                var none = StudyPlanner.GuidanceForCloud("回答先给结论。");
                Console.WriteLine($"      '{cloud}' / '{none}'");
                return Task.FromResult(!cloud.Contains("清真寺") && cloud.Contains("回答先给结论，再给要点。") && cloud.Contains("每天最多 2 小时")
                                       && cloud.Contains("不排：") && none == "回答先给结论。");
            }
            finally { PromptLanguage.Set(before); }
        });

        await Check("plan F3-5: named subjects limit the plan to the tasks they name; ordinary words name nothing", () =>
        {
            var tasks = new List<TaskItem>
            {
                new(1, "CAT304 Report", D(4), false), new(2, "CAT304 Demo", D(5), false), new(3, "SDLC 测验", D(3), false), new(4, "组织行为学期中考试", D(6), false),
            };
            var cat = StudyPlanner.Classify("帮我排一下 CAT304 的学习计划");
            var org = StudyPlanner.Classify("给组织行为学排个复习计划");
            var none = StudyPlanner.Classify("帮我做一份学习计划");
            var plain = StudyPlanner.ScopeOf("please make a study plan for the exams");
            var catDraft = StudyPlanner.Draft(monday, tasks, [], null, scope: cat.Scope);
            var orgDraft = StudyPlanner.Draft(monday, tasks, [], null, scope: org.Scope);
            var all = StudyPlanner.Draft(monday, tasks, [], null, scope: StudyPlanner.ScopeOf("排 CAT304 SDLC 组织行为学 的计划"));
            Console.WriteLine($"      scopes [{string.Join(",", cat.Scope ?? [])}] [{string.Join(",", org.Scope ?? [])}] none {none.Scope is null} plain {plain.Count}; "
                              + $"cat work {catDraft.Work.Count} ({catDraft.Scope?.Count}), org work {orgDraft.Work.Count}, all named -> {all.Work.Count} {all.Scope is null}");
            return Task.FromResult(cat.Scope!.SequenceEqual(new[] { "CAT304" }) && catDraft.Work.Select(w => w.Task.Id).OrderBy(i => i).SequenceEqual(new[] { 1, 2 })
                                   && orgDraft.Work.Single().Task.Id == 4 && none.Scope is null && plain.Count == 0
                                   && all.Work.Count == 4 && all.Scope is null);
        });

        await Check("plan F3-4: an entry still waiting in To confirm counts as booked but is never a conflict", () =>
        {
            var tasks = new List<TaskItem> { new(1, "SDLC 测验", D(3), false) };
            var drafted = DateOnly.FromDateTime(monday);
            var block = new PlannedBlock(drafted.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(15), 1, "复习：SDLC 测验", drafted);
            var proposal = new CogniCustos.Contracts.Proposal("d", "plan", "s", [StudyPlanner.ChangeOf(block, drafted, false, false)],
                CogniCustos.Contracts.ProposalStatus.Pending, DateTimeOffset.Now);
            var waiting = new ScheduleBlock(0, D(1), "14:00", "16:00", "Group meeting", null);   // id 0: another proposal, still waiting
            var real = new ScheduleBlock(7, D(1), "14:00", "16:00", "Group meeting", null);
            var withWaiting = StudyPlanner.Review(monday, proposal, tasks, [waiting], null);
            var withReal = StudyPlanner.Review(monday, proposal, tasks, [real], null);
            var draft = StudyPlanner.Draft(monday, tasks, [waiting], null);
            var overlaps = draft.Blocks.Any(b => b.Date == drafted.AddDays(1) && b.Start < TimeSpan.FromHours(16) && TimeSpan.FromHours(14) < b.End);
            Console.WriteLine($"      waiting: {withWaiting.Blocks.Single().Issue}, drawn {withWaiting.Busy.Count}; confirmed: {withReal.Blocks.Single().Issue}; new draft avoids it {!overlaps}");
            return Task.FromResult(withWaiting.Blocks.Single().Issue == BlockIssue.None && withWaiting.Busy.Count == 1
                                   && withReal.Blocks.Single().Issue == BlockIssue.Calendar && !overlaps);
        });

        await Check("plan F2-4: why an item could not be placed, and how many more would fit a waiting draft", () =>
        {
            // an exam two days away needs 270 minutes; "每天最多 1 小时" leaves room for only two hours
            var tasks = new List<TaskItem> { new(1, "SDLC 期末考试", D(2), false) };
            var held = StudyPlanner.Draft(monday, tasks, [], "每天最多 1 小时");
            var heldReason = held.Unplaced.SingleOrDefault();
            // a calendar full from 9:00 to 22:00 on both days: no free time with or without guidance
            var full = Enumerable.Range(0, 2).Select(i => new ScheduleBlock(100 + i, D(i), "09:00", "22:00", "busy", null)).ToList();
            var noTime = StudyPlanner.Draft(monday, tasks, full, null).Unplaced.SingleOrDefault();
            // a waiting draft with one block only, while the guidance now allows more: two more would fit
            var drafted = DateOnly.FromDateTime(monday);
            var one = new PlannedBlock(drafted, TimeSpan.FromHours(10), TimeSpan.FromHours(11).Add(TimeSpan.FromMinutes(30)), 1, "复习：SDLC 期末考试", drafted.AddDays(2));
            var proposal = new CogniCustos.Contracts.Proposal("d", "plan", "s", [StudyPlanner.ChangeOf(one, drafted, false, false)],
                CogniCustos.Contracts.ProposalStatus.Pending, DateTimeOffset.Now);
            var review = StudyPlanner.Review(monday, proposal, tasks, [], null);
            Console.WriteLine($"      held: {heldReason?.Reason} '{heldReason?.Line}'; full calendar: {noTime?.Reason}; more fit {review.MoreFits}");
            return Task.FromResult(heldReason is { Reason: "guidance" } && heldReason.Line!.Contains("1 小时") && noTime is { Reason: "no-time" } && review.MoreFits == 2);
        });

        await Check("plan F2-1: a waiting draft is read against today's guidance and deadlines, block by block", () =>
        {
            // the guidance now says "每天最多 1 小时"; one block starts before 9:00, one comes after the task's deadline
            var tasks = new List<TaskItem> { new(1, "SDLC 测验", D(3) + " 10:00", false), new(2, "ABC101 · Essay 1", D(6), false) };
            var drafted = DateOnly.FromDateTime(monday);
            var blocks = new[]
            {
                new PlannedBlock(drafted.AddDays(1), TimeSpan.FromHours(10), TimeSpan.FromHours(11), 1, "复习：SDLC 测验", drafted),     // fine
                new PlannedBlock(drafted.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(15), 2, "做：Essay 1", drafted),          // day total over 1 h
                new PlannedBlock(drafted.AddDays(2), TimeSpan.FromHours(7), TimeSpan.FromHours(8), 2, "做：Essay 1", drafted),            // before 9:00
                new PlannedBlock(drafted.AddDays(3), TimeSpan.FromHours(10), TimeSpan.FromHours(11), 1, "复习：SDLC 测验", drafted),     // at the deadline
            };
            var proposal = new CogniCustos.Contracts.Proposal("draft", "plan", "s", blocks.Select(b => StudyPlanner.ChangeOf(b, drafted, false, false)).ToList(),
                CogniCustos.Contracts.ProposalStatus.Pending, DateTimeOffset.Now);
            var review = StudyPlanner.Review(monday, proposal, tasks, [], "每天最多 1 小时");
            var issues = review.Blocks.Select(b => $"{b.Issue}:{b.IssueText}").ToList();
            Console.WriteLine("      " + string.Join(" | ", issues));
            return Task.FromResult(issues.SequenceEqual(new[] { "None:", "Guidance:day", "Guidance:hours", "AfterDue:after-due" }));
        });

        await Check("plan F2-5: a deadline after this week gets one share now, the rest is for next week, not 'could not be placed'", () =>
        {
            // an exam needs 270 minutes; its last workable day is day 12 (no clock time: the day before day 13), 13 days away:
            // 270 x 7 / 13 = 145.4 -> 150 -> whole 90-minute blocks 180 -> 2 blocks now, 1 next week (design 02, R25)
            var tasks = new List<TaskItem> { new(1, "ABC101 期末考试", D(13), false), new(2, "SDLC 测验", D(5), false) };
            var draft = StudyPlanner.Draft(monday, tasks, [], null);
            var far = draft.Blocks.Where(b => b.TaskId == 1).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            var near = draft.Blocks.Where(b => b.TaskId == 2).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            Console.WriteLine($"      far exam planned {far} min, later {draft.Later.GetValueOrDefault(1)}; near exam {near} min; unplaced {draft.Unplaced.Count}");
            return Task.FromResult(far == 180 && draft.Later.GetValueOrDefault(1) == 1 && near == 270 && !draft.Later.ContainsKey(2) && draft.Unplaced.Count == 0);
        });

        await Check("plan: study time already in the calendar counts in minutes, by link or by title", () =>
        {
            // an exam needs 3 x 90 = 270 minutes; the calendar already holds 60 (by title) + 90 (linked, plan title) = 150
            var tasks = new List<TaskItem> { new(1, "SDLC 测验", D(6), false), new(2, "ABC101 · Essay 1", D(6), false) };
            var calendar = new List<ScheduleBlock>
            {
                new(10, D(-2), "10:00", "11:00", "复习 SDLC 测验", null),            // by its full name and a study word
                new(11, D(1), "14:00", "15:30", "复习：SDLC 测验", 1),                // linked, a plan block
                new(12, D(2), "09:00", "10:00", "Essay 1 写引言", null),            // by the name without the course code
                new(13, D(3), "09:00", "11:00", "SDLC 测验", 1),                     // the exam itself: linked but no study word, not counted
            };
            var draft = StudyPlanner.Draft(monday, tasks, calendar, null);
            var exam = draft.Work.First(w => w.Task.Id == 1);
            var essay = draft.Work.First(w => w.Task.Id == 2);
            var examPlanned = draft.Blocks.Where(b => b.TaskId == 1).Sum(b => (int)(b.End - b.Start).TotalMinutes);
            Console.WriteLine($"      exam have {exam.HaveMinutes} planned {examPlanned}; essay have {essay.HaveMinutes}; unplaced {draft.Unplaced.Count}");
            // 270 - 150 = 120 missing: one 90 block and one 30 block (the last one shorter, rounded up to half an hour)
            return Task.FromResult(exam.HaveMinutes == 150 && examPlanned == 120 && essay.HaveMinutes == 60
                                   && draft.Blocks.Where(b => b.TaskId == 1).Select(b => (int)(b.End - b.Start).TotalMinutes).OrderBy(m => m).SequenceEqual([30, 90]));
        });

        await Check("plan: the daily limit and the break count all study time of the day", () =>
        {
            // every day but Tuesday is out; Tuesday already holds 2 hours of study; the daily limit is 3 hours
            var tasks = new List<TaskItem> { new(1, "Final Project report", D(6), false) };
            var calendar = new List<ScheduleBlock> { new(20, D(1), "09:00", "11:00", "复习：Final Project report", 1) };
            var draft = StudyPlanner.Draft(monday, tasks, calendar, "只排周二。每天最多 3 小时");
            var tuesday = draft.Blocks.Where(b => b.Date == DateOnly.FromDateTime(monday.AddDays(1))).ToList();
            var clashesBreak = tuesday.Any(b => b.Start < new TimeSpan(11, 30, 0));
            Console.WriteLine($"      tuesday blocks {string.Join(", ", tuesday.Select(b => $"{b.Start:hh\\:mm}-{b.End:hh\\:mm}"))}; within the break {clashesBreak}");
            // 180 needed - 120 held = 60; the day has 60 minutes left under the limit, after the 30-minute break
            return Task.FromResult(tuesday.Sum(b => (int)(b.End - b.Start).TotalMinutes) == 60 && !clashesBreak);
        });

        await Check("plan: limits are read per day, per session or per week", () =>
        {
            var session = StudyPlanner.ReadPreferences("每次最多 1 小时");
            var weekend = StudyPlanner.ReadPreferences("周末最多 5 小时。每天最多 2 小时");
            var week = StudyPlanner.ReadPreferences("At most 10 hours a week");
            var halves = StudyPlanner.ReadPreferences("最多一个半小时");
            var minutes = StudyPlanner.ReadPreferences("no more than 45 minutes per session");
            var plain = StudyPlanner.ReadPreferences("每天最多 2 小时");
            var ok = session.MaxMinutesPerSession == 60 && session.MaxMinutesPerDay == StudyPlanner.DefaultMaxMinutesPerDay
                     && weekend.CapOn(DayOfWeek.Saturday) == 300 && weekend.CapOn(DayOfWeek.Sunday) == 300 && weekend.CapOn(DayOfWeek.Monday) == 120
                     && week.MaxMinutesPerWeek == 600 && halves.MaxMinutesPerDay == 90 && halves.AppliedLines.Single().Length > "最多一个半小时".Length
                     && minutes.MaxMinutesPerSession == 45 && plain.AppliedLines.Single() == "每天最多 2 小时";
            // R27: a session limit shortens the blocks; the total stays
            var tasks = new List<TaskItem> { new(1, "SDLC 测验", D(6), false) };
            var draft = StudyPlanner.Draft(monday, tasks, [], "每次最多 1 小时");
            var lengths = draft.Blocks.Select(b => (int)(b.End - b.Start).TotalMinutes).ToList();
            Console.WriteLine($"      session {session.MaxMinutesPerSession}, weekend Sat {weekend.CapOn(DayOfWeek.Saturday)} Mon {weekend.CapOn(DayOfWeek.Monday)}, week {week.MaxMinutesPerWeek}, 一个半 {halves.MaxMinutesPerDay} ('{halves.AppliedLines.FirstOrDefault()}'), 45 min {minutes.MaxMinutesPerSession}; blocks {string.Join(",", lengths)}");
            return Task.FromResult(ok && lengths.All(m => m <= 60) && lengths.Sum() == 270);
        });

        await Check("knowledge: a material's passages come a page at a time, in reading order, one page alone when asked", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "kbpages-" + Guid.NewGuid().ToString("N")[..6]);
            var rt = CogniCustosRuntime.Create(root);
            try
            {
                var pages = Enumerable.Range(1, 50).Select(i => $"Made-up page {i}. Normal forms and functional dependency, part {i}.").ToList();
                var doc = rt.Knowledge.Import(new MaterialImport("Made-up lecture.txt", "material", null, pages));
                var store = rt.KnowledgeStore!;
                var (first, total) = store.PassagesOf(doc.Id, null, 0, 40);
                var (rest, _) = store.PassagesOf(doc.Id, null, 40, 40);
                var (page7, count7) = store.PassagesOf(doc.Id, 7, 0, 40);
                Console.WriteLine($"      total {total}, first {first.Count} (pages {first.First().Page}-{first.Last().Page}), rest {rest.Count}, page 7: {count7}");
                return Task.FromResult(total == doc.Passages && first.Count == 40 && rest.Count == total - 40 && first[0].Page == 1
                                       && first.Select(p => p.Page).SequenceEqual(first.Select(p => p.Page).OrderBy(x => x)) && page7.All(p => p.Page == 7) && count7 >= 1);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(root, true); } catch { }
            }
        });

        await Check("plan: only lines about study time are reported as unused", () =>
        {
            var quiet = StudyPlanner.ReadPreferences("用中文回答学习问题。复习题多出选择题。回答先给结论");
            var said = StudyPlanner.ReadPreferences("复习只排在图书馆开门的时候。周三有空再说");
            Console.WriteLine($"      quiet {quiet.Unread.Count}, said {string.Join(" | ", said.Unread)}");
            return Task.FromResult(quiet.Unread.Count == 0 && said.Unread.SequenceEqual(["复习只排在图书馆开门的时候", "周三有空再说"]));
        });
    }
}
