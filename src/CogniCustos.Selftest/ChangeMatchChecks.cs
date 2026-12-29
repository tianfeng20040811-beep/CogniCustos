using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Selftest;

/// <summary>Design 50 B (B8) and design 48 4-4 (R2, R3): ChangeMatch, which entry a change is about. Made-up data only.</summary>
internal static partial class Program
{
    private static async Task ChangeMatchChecksAsync()
    {
        // design 50 B's calendar: today is Thursday 12-10
        var thursday = new DateTime(2026, 12, 10);
        var friday = thursday.AddDays(1);
        var review = new ChangeMatch.Candidate("entry:1", "复习", thursday, "19:00");
        var lecture123 = new ChangeMatch.Candidate("entry:2", "ABC123 讲座", friday, "10:00");
        var lecture221 = new ChangeMatch.Candidate("entry:3", "ABC221 讲座", friday, "14:00");
        var report = new ChangeMatch.Candidate("task:4", "交报告", new DateTime(2026, 12, 14));
        ChangeMatch.Candidate[] calendar = [review, lecture123, lecture221, report];
        static string Show(ChangeMatch.Result r) =>
            $"{r.Match?.Candidate.Key ?? "none"} [{string.Join(", ", r.Ranked.Select(s => $"{s.Candidate.Key}:{s.Points}"))}]";

        await Check("change match 4-4 (R2, R3): code 3, kind of event 2, old day 3 and its time 1, another title word 1; another code is out; 5 and 2 ahead", () =>
        {
            var problems = new List<string>();
            void Points(string words, DateTime? day, string? start, ChangeMatch.Candidate c, int? expected, string why)
            {
                var got = ChangeMatch.Score(new ChangeMatch.Clue(words, day, start), c)?.Points;
                if (got != expected) problems.Add($"{why}: 「{words}」{day:MM-dd} {start} on {c.Title}: {got?.ToString() ?? "out"}, not {expected?.ToString() ?? "out"}");
            }

            Points("ABC123", null, null, lecture123, 3, "the same course code");
            Points("abc 123", null, null, lecture123, 0, "lower case must run on into its digits: no code, so no points and not out");
            Points("讲座", null, null, lecture123, 2, "the same kind of event");
            Points("lecture", null, null, lecture123, 2, "the kind in English names a Chinese title (R25)");
            Points("实验", null, null, new ChangeMatch.Candidate("entry:9", "ABC123 Lab 2", friday), 2, "实验 is a lab (R25)");
            Points("", friday, null, lecture123, 3, "the old day");
            Points("", friday, "10:00", lecture123, 4, "the old day and its time");
            Points("", friday, "9:00", lecture123, 3, "another time of the same day");
            Points("", null, "10:00", lecture123, 0, "a time without its day");
            Points("报告", null, null, report, 1, "another word of the title");
            Points("ABC221", null, null, lecture123, null, "another course code");
            Points("ABC221 讲座", friday, "10:00", lecture123, null, "another course code, whatever else is the same");
            Points("ABC123 讲座", friday, "10:00", lecture123, 9, "all four");
            Points("ABC123 复习", null, null, review, 1, "a title without a code stays in");
            Points("讲座", null, null, review, 0, "nothing in common");

            void Pick(string words, DateTime? day, string? start, ChangeMatch.Candidate[] pool, string? match, int ranked, string why)
            {
                var r = ChangeMatch.Pick(new ChangeMatch.Clue(words, day, start), pool);
                if (r.Match?.Candidate.Key != match || r.Ranked.Count != ranked) problems.Add($"{why}: {Show(r)}");
            }

            Pick("ABC123 lecture", friday, "10:00", calendar, "entry:2", 1, "9 points, the other lecture out");
            Pick("讲座", friday, null, calendar, null, 2, "two lectures at 5: neither 2 ahead");
            Pick("讲座", friday, "10:00", calendar, null, 2, "6 and 5: only 1 ahead");
            Pick("复习", thursday, null, calendar, null, 1, "4 points: under 5");
            Pick("ABC123 讲座", null, null, [lecture123, new ChangeMatch.Candidate("entry:5", "讲座", friday, "16:00")], "entry:2", 2, "5 over 2");
            Pick("物理", null, null, calendar, null, 0, "nothing named");
            // 12-24: an event's word inside another word is no event, so the student is asked at most, and nothing is changed at once
            foreach (var (words, title) in new[] { ("实验课", "实验室安全培训"), ("lecture", "Meet my lecturer"), ("会议", "订会议室"), ("讲座", "Read the lecture notes"), ("class", "Clean the classroom"), ("实验课", "课题讨论") })
            {
                var r = ChangeMatch.Pick(new ChangeMatch.Clue(words, friday, "14:00"), [new ChangeMatch.Candidate("entry:7", title, friday, "14:00")]);
                if (r.Match is { Firm: true }) problems.Add($"「{words}」 settles on 「{title}」: {Show(r)}");
            }

            foreach (var (words, title) in new[] { ("实验课", "ABC123 Lab"), ("lab", "实验课"), ("实验室安全培训", "实验室安全培训"), ("lecture in Lecture Hall B", "讲座"), ("Lab 3", "CMT221 Lab 3") })
                if (ChangeMatch.Pick(new ChangeMatch.Clue(words, friday, "14:00"), [new ChangeMatch.Candidate("entry:7", title, friday, "14:00")]).Match is not { Firm: true })
                    problems.Add($"「{words}」 does not settle on 「{title}」");

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

        await Check("change match 50 B (B8): the words of a typed change name one entry, or the student picks among the ones named, never a guess", () =>
        {
            var problems = new List<string>();
            void Said(string words, DateTime? day, ChangeMatch.Candidate[] pool, string? match, params string[] ranked)
            {
                var r = ChangeMatch.PickSaid(new ChangeMatch.Clue(words, day), pool);
                if (r.Match?.Candidate.Key != match || !r.Ranked.Select(s => s.Candidate.Key).SequenceEqual(ranked)) problems.Add($"「{words}」{day:MM-dd}: {Show(r)}");
            }

            // design 50 B's cases, by the words that name the entry
            Said("复习", thursday, calendar, "entry:1", "entry:1");              // 把周四的复习挪到周五
            Said("复习", null, calendar, "entry:1", "entry:1");                  // 复习改到晚上八点, 把复习改一下时间, 把复习改到周四晚上七点
            Said("讲座", null, calendar, null, "entry:2", "entry:3");            // 把讲座改到下午四点: two buttons
            Said("ABC123 的讲座", null, calendar, "entry:2", "entry:2");         // ABC123 的讲座推迟一小时: ABC221's is out
            Said("报告", null, calendar, "task:4", "task:4");                    // 把报告改到周三交

            // the old day it gives is a filter (as C1 looks): Wednesday's review is not Thursday's
            Said("复习", thursday.AddDays(-1), calendar, null);
            // the old day among several named: both lectures on it, still asked
            Said("讲座", friday, calendar, null, "entry:2", "entry:3");
            // 「讲座」 alone and three lectures: three buttons, no guess
            ChangeMatch.Candidate[] three = [lecture123, lecture221, new ChangeMatch.Candidate("entry:6", "XYZ100 讲座", friday, "16:00")];
            Said("讲座", null, three, null, "entry:2", "entry:3", "entry:6");
            // R3 settles it among the named: a code and a kind (5) over a kind alone (2)
            Said("ABC123 讲座", null, [lecture123, new ChangeMatch.Candidate("entry:5", "讲座", friday, "16:00")], "entry:2", "entry:2", "entry:5");
            // a day alone names nothing
            Said("物理", thursday, calendar, null);

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });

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

        await Check("change 50 B4: a new conversation is asked nothing by the old one: an hour alone changes no entry (12-24)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "change-new-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                var model = new CaseModel { NextFrame = CalendarCases.FrameJson("change title=复习") };
                rt.AddModel(model);
                rt.FrameClock = () => CalendarCases.DefaultToday;
                await rt.Schedule.AddAsync("2026-12-10", "19:00", "20:30", "复习", null);
                var asked = await rt.ChatReplyAsync("把复习改一下时间");
                if (rt.Gate.Pending().Count != 0) { Console.WriteLine("      " + asked.Answer); return false; }
                rt.ResetConversation();
                model.NextFrame = CalendarCases.FrameJson("chat");
                var after = await rt.ChatReplyAsync("改到下午四点");
                Console.WriteLine("      " + asked.Answer + " | " + after.Answer);
                return rt.Gate.Pending().Count == 0 && !after.Answer.Contains("复习", StringComparison.Ordinal);
            }
            finally { try { Directory.Delete(own, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        });

        await Check("change 50 B4: the entry was deleted while the question stood, and the button says it was not changed (review 12-23)", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "change-gone-" + Guid.NewGuid().ToString("N")[..6]);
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

        await Check("change card 50 B5: a change typed in the chat says what it was and what it becomes; a portal card keeps its words", () =>
        {
            var problems = new List<string>();
            void Expect(string got, string want, string why) { if (got != want) problems.Add($"{why}: 「{got}」, not 「{want}」"); }
            var moved = new Change(PlannerTools.TargetScheduleUpdate,
                """{"id":1,"date":"2026-12-11","start":"19:00","end":"20:30","title":"复习","reason":"changed in the chat","was":{"date":"2026-12-10","start":"19:00","end":"20:30","title":"复习"}}""");
            var allDay = new Change(PlannerTools.TargetScheduleUpdate,
                """{"id":2,"date":"2026-12-12","start":"09:00","end":"10:30","title":"复习","place":"DK1","was":{"date":"2026-12-11","start":null,"end":null,"title":"复习"}}""");
            var task = new Change(BuiltinTools.TargetTasksUpdate,
                """{"id":4,"title":"交报告","due":"2026-12-16","level":"short","was":{"due":"2026-12-14"}}""");
            var portal = new Change(PlannerTools.TargetScheduleUpdate, """{"id":1,"date":"2026-12-11","start":"19:00","end":"20:30","title":"复习"}""");
            var language = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                Expect(ChangeRenderer.Describe(moved).Line, "日程「复习」原来 12月10日 周四 19:00–20:30，改到 12月11日 周五 19:00–20:30；旧的时间留一份归档", "zh entry");
                Expect(ChangeRenderer.Describe(allDay).Line, "日程「复习」原来 12月11日 周五 全天，改到 12月12日 周六 09:00–10:30，地点：DK1；旧的时间留一份归档", "zh all day, a place");
                Expect(ChangeRenderer.Describe(task).Line, "任务「交报告」原来 12月14日 周一 截止，改到 12月16日 周三 截止；旧的那条归档，不删除", "zh task");
                Expect(ChangeRenderer.Describe(portal).Line, "把日程「复习」改到 12月11日 周五 19:00–20:30；原来那条归档，不删除", "zh portal");
                PromptLanguage.Set("en");
                Expect(ChangeRenderer.Describe(moved).Line, "Calendar entry \"复习\": from Thu 10 Dec 19:00–20:30 to Fri 11 Dec 19:00–20:30; the old time is kept in the archive", "en entry");
                Expect(ChangeRenderer.Describe(task).Line, "Task \"交报告\": deadline from Mon 14 Dec to Wed 16 Dec; the old one is archived, not deleted", "en task");
            }
            finally
            {
                PromptLanguage.Set(language);
            }

            foreach (var p in problems) Console.WriteLine("      " + p);
            return Task.FromResult(problems.Count == 0);
        });
    }
}
