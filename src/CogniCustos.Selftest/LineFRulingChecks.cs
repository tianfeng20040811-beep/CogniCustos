using CogniCustos.Contracts;
using CogniCustos.Core;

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

        await Check("line F ruling (22a P3, 12-10): words that name nothing (嗯好, 好的加吧, ok) do not take the model's pick; words that name something do", () =>
        {
            string[] nothing = ["嗯好", "好的，加吧", "ok", "嗯", "行", "好"];
            string[] something = ["小组展示那个", "不都要", "Quiz 那个", "要实验课"];
            var wrong = nothing.Where(w => !CogniCustosRuntime.NamesNothingForTests(w)).Concat(something.Where(CogniCustosRuntime.NamesNothingForTests)).ToList();
            Console.WriteLine($"      wrong [{string.Join(" | ", wrong)}]");
            return Task.FromResult(wrong.Count == 0);
        });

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
