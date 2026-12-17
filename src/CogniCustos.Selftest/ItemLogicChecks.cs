using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#19): the date and time of an item in a picture or pasted text, asking first, the program's sentence.</summary>
internal static partial class Program
{
    private static async Task ItemLogicChecksAsync()
    {
        const string past = "CAT304W Group Innovation Project\nWeek 9 online class via Webex\nThursday, 26 November 2026, 5:30-7pm\nPlease join on time.";
        var nextYear = DateTime.Today.Year + 1;
        // C06: the weekday comes from the date (a fixed "Thursday" is wrong for 17 December 2027), since a picture whose
        // weekday disagrees with its date now asks first
        var future = $"CAT304W Group Innovation Project\nWeek 9 online class via Webex\n{new DateTime(nextYear, 12, 17).ToString("dddd", System.Globalization.CultureInfo.InvariantCulture)}, 17 December {nextYear}, 5.30pm to 7pm";
        static string Own() => Path.Combine(AppContext.BaseDirectory, "items-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { }
        }

        await Check("items (#19): a written date with its year wins over the weekday; both ends of '5:30-7pm' and '5.30pm to 7pm'; the title is code and thing", () =>
        {
            var a = ImageEvents.Find(past, new DateTime(2026, 12, 6));
            var b = ImageEvents.Find(future, DateTime.Today);
            var p = a.Past;
            var f = b.First;
            Console.WriteLine($"      past {p?.Date:yyyy-MM-dd} {p?.Start}-{p?.End} '{p?.Title}' first {a.First is null}; future {f?.Date:yyyy-MM-dd} {f?.Start}-{f?.End} '{f?.Title}' end assumed {f?.EndAssumed}");
            return Task.FromResult(p is { Start: "17:30", End: "19:00", EndAssumed: false } && p.Date == new DateTime(2026, 11, 26) && a.First is null
                                   && p.Title == "CAT304W Week 9 online class"
                                   && f is { Start: "17:30", End: "19:00" } && f.Date == new DateTime(nextYear, 12, 17) && f.Title == "CAT304W Week 9 online class");
        });

        await Check("items (#19): pasted text whose date differs from the student's asks first; a press stages the chosen date; the sentence is the program's", async () =>
        {
            var folder = Own();
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var said = $"{nextYear}-12-11";
                var ask = await rt.ChatReplyAsync($"帮我在 {said} 加一个日程：\n{past}");
                var waitingAfterAsk = rt.Gate.Pending().Count;
                var mine = ask.Choices?.FirstOrDefault() ?? "";
                var done = await rt.ChatReplyAsync(mine);
                var pending = rt.Gate.Pending();
                var payload = pending.FirstOrDefault()?.Changes[0].Payload ?? "";
                Console.WriteLine($"      ask '{ask.Answer}' [{string.Join(" | ", ask.Choices ?? [])}] staged then {waitingAfterAsk}; done '{done.Answer}'; {payload}");
                return ask.ByProgram && ask.Answer.Contains("11月26日") &&   // C01: AnswerDates (was "11/26")
                       ask.Answer.Contains("已经过去了") && ask.Choices is { Count: 2 } && waitingAfterAsk == 0
                       && pending.Count == 1 && payload.Contains($"\"date\":\"{said}\"") && payload.Contains("\"start\":\"17:30\"") && payload.Contains("\"end\":\"19:00\"")
                       && payload.Contains("CAT304W Week 9 online class") && payload.Contains("\"basis\":\"said\"")
                       && done.Answer.StartsWith("已放进待确认") && done.Answer.Contains("确认后才会写进日历");
            }
            finally { Drop(folder); }
        });

        // design 22a, P8/P9: the past item of a picture alone is a button marked 已过去 (before: a note)
        await Check("items (#19): a picture with the same words asks the same way; a picture alone with a past date stages nothing and marks it passed; words and picture agreeing stage at once", async () =>
        {
            var folder = Own();
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.Vision = new ReadingVision(new VisionReading(past, false), "qwen3-vl:2b-instruct");
                var reading = await rt.ReadImageAsync(TinyPng, TimeSpan.FromSeconds(10));
                var ask = await rt.ChatReplyWithImageAsync($"帮我在 {nextYear}-12-11 加一个日程", reading);
                var askStaged = rt.Gate.Pending().Count;
                var alone = await rt.ChatReplyWithImageAsync("", reading);
                var aloneStaged = rt.Gate.Pending().Count;

                rt.Vision = new ReadingVision(new VisionReading(future, false), "qwen3-vl:2b-instruct");
                var agree = await rt.ChatReplyWithImageAsync($"帮我在 {nextYear}-12-17 加一个日程", await rt.ReadImageAsync(TinyPng, TimeSpan.FromSeconds(10)));
                var pending = rt.Gate.Pending();
                var aloneSaid = alone.Answer + " " + string.Join(" / ", alone.Notes) + " " + string.Join(" | ", alone.Actions?.Select(a => a.Label) ?? []);
                Console.WriteLine($"      ask '{ask.Answer}' staged {askStaged}; alone staged {aloneStaged} '{aloneSaid.Replace("\n", "⏎")}'; agree '{agree.Answer}' pending {pending.Count}");
                return ask.Choices is { Count: 2 } && askStaged == 0 && aloneStaged == 0 && (aloneSaid.Contains("已过去") || aloneSaid.Contains("已经过去"))
                       && pending.Count == 1 && pending[0].Changes[0].Payload.Contains($"\"date\":\"{nextYear}-12-17\"")
                       && agree.Answer.Contains("已放进待确认") && !StagedTruth.Claims(agree.Answer.Replace("已放进待确认", ""));
            }
            finally { Drop(folder); }
        });

        await Check("items (#19): a model's 'added' and 'already confirmed' sentences are replaced by the program's", () =>
        {
            PromptLanguage.Set("zh");
            var p = new Proposal("p1", "x", "y", [new Change(PlannerTools.TargetScheduleAdd, "{\"date\":\"2026-12-11\",\"start\":\"17:30\",\"end\":\"19:00\",\"title\":\"CAT304W 在线课\"}")],
                ProposalStatus.Pending, DateTimeOffset.Now);
            var zh = StagedTruth.Rewrite("好的。已经帮你在2026-12-11添加了一个日程。日历上已经可以看到这个安排了。", [p]);
            var en = StagedTruth.Strip("Sure. The item is already confirmed. See you there.");
            Console.WriteLine($"      zh '{zh}'; en '{en}'");
            return Task.FromResult(zh.StartsWith("好的。") && zh.Contains("已放进待确认：") && !zh.Contains("已经帮你") && !zh.Contains("日历上已经")
                                   && en == "Sure. See you there.");
        });
    }
}
