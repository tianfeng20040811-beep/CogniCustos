using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 48, 4-1: what a model may change about a row, the list the student ticks, and what is written.</summary>
internal static partial class Program
{
    /// <summary>A local model that answers a batch of rows from a rule over the row's words, or in a way the rule breaks.</summary>
    private sealed class PlanModel(Func<string, (string Kind, string What)?> answer, string id = "ollama:qwen2.5:3b", TimeSpan? delay = null) : IConstrainedModelProvider
    {
        public List<string> Users { get; } = [];
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            Users.Add(user);
            if (delay is { } wait) await Task.Delay(wait, ct);
            var rows = user.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
            return JsonSerializer.Serialize(rows.Select(r => (Key: "r" + r[..r.IndexOf('.')], Said: answer(r[(r.IndexOf('.') + 1)..].Trim()))).Where(r => r.Said is not null)
                .ToDictionary(r => r.Key, r => new { kind = r.Said!.Value.Kind, what = r.Said.Value.What }));
        }

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult(string.Empty);
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static string EntrySaid(PlanEntry e) => $"{e.Group} {e.Date:MM-dd} {(e.Ticked ? "[x]" : "[ ]")}{(e.Already ? " have" : "")}{(e.Was is { } w ? " was " + w.Day.ToString("MM-dd") : "")} {e.Title}";

    private static async Task CoursePlanFlowChecksAsync()
    {
        await Check("course plan, model: words that are not in the row are not taken, an exam is never made less, a kind the list missed is", () =>
        {
            PlanRow Of(string source, string what, string kind) => new(1, source, new DateTime(2026, 11, 2), null, null, null, "", "", what, kind);
            var rows = new List<PlanRow> { Of("Normal forms; Quiz 1 (5%)", "Quiz 1", "exam"), Of("In-class assessment of SQL", "In-class assessment of SQL", "class"), Of("Indexes and hashing", "Indexes and hashing", "class"), Of("Report 2 due", "Report 2 due", "deadline"), Of("Views", "Views", "class") };
            var made = CoursePlanAsk.Take("""{"r1": {"kind": "class", "what": "Normal forms"}, "r2": {"kind": "exam", "what": "assessment of SQL"}, "r3": {"kind": "class", "what": "B-trees"}, "r4": {"kind": "deadline", "what": "report  2"}, "r5": {"kind": "party", "what": "Views"}}""", rows, out var answered);
            var got = string.Join("; ", made.Select(r => r.Kind + ":" + r.What));
            var broken = CoursePlanAsk.Take("sorry, I cannot", rows, out var none);
            // 01-01: the whole line copied: what is left is the name, not "Test 1 in, covers 20%"
            var whole = CoursePlanAsk.Take("""{"r1": {"kind": "exam", "what": "Test 1 in Week 9, covers Weeks 1-7 20%"}}""", [Of("Test 1 in Week 9, covers Weeks 1-7 20%", "Test 1", "exam")], out _)[0].What;
            Console.WriteLine("      " + got + " || " + whole);
            return Task.FromResult(whole == "Test 1" && got == "exam:Quiz 1; exam:assessment of SQL; class:Indexes and hashing; deadline:Report 2 due; class:Views" && answered == 4 && none == 0 && broken.SequenceEqual(rows)
                && CoursePlanAsk.Output(2).Gbnf.Contains("r2") && JsonDocument.Parse(CoursePlanAsk.Output(12).JsonSchema).RootElement.GetProperty("required").GetArrayLength() == 12);
        });

        var was = PromptLanguage.Code;
        var folder = Path.Combine(AppContext.BaseDirectory, "plan-" + Guid.NewGuid().ToString("N")[..6]);
        var rt = CogniCustosRuntime.Create(folder);
        try
        {
            PromptLanguage.Set("en");
            var text = new CoursePlanText("plan.pdf", PlanOf(PlanTable), 1, 1, 0, 0);

            await Check("course plan, list: what is due and examined first and ticked, days off ticked, the weeks not; the titles say what the plan leaves open", async () =>
            {
                var list = await rt.ListCoursePlanAsync(text, PlanToday);
                foreach (var e in list.Entries) Console.WriteLine("      " + EntrySaid(e));
                return list.Entries.Select(e => e.Group).SequenceEqual(list.Entries.Select(e => e.Group).Order()) && list.Entries.All(e => e.Ticked == (e.Group != PlanGroup.Weekly)) && list.Entries.Count(e => e.Ticked) == 9
                    && list.Entries.Any(e => e.Title == "ABC123 Assignment 1 due" && e.IsTask && e.Date == new DateTime(2026, 11, 6))
                    && list.Entries.Any(e => e.Title.StartsWith("ABC123 Midterm test", StringComparison.Ordinal) && e.Title.EndsWith("(between 9 November and 13 November, no day given)", StringComparison.Ordinal))
                    && list.Entries.Any(e => e.Title == "ABC123 Mid-semester break (until 27 November)");
            });
            await Check("course plan, write: the calendar and the tasks hold what was ticked and no more, nothing is left waiting, a second reading says it has them", async () =>
            {
                var list = await rt.ListCoursePlanAsync(text, PlanToday);
                var chosen = list.Entries.Where(e => e.Ticked).Select(e => (e, e.Title, e.Date!.Value)).ToList();
                var written = rt.WriteCoursePlan("plan.pdf", chosen);
                var blocks = await rt.Schedule.ListRangeAsync("2026-09-01", "2027-02-01");
                var tasks = await rt.Tasks.ListAsync();
                var again = await rt.ListCoursePlanAsync(text, PlanToday);
                return written.Ok && blocks.Count == chosen.Count(c => !c.e.IsTask) && tasks.Count == chosen.Count(c => c.e.IsTask) && tasks.Count > 0 && rt.Gate.Pending().Count == 0
                    && blocks.All(b => b.Start == "" && b.End == "" && b.Category == ScheduleCategory.OrNull(chosen.First(c => !c.e.IsTask && c.Title == b.Title).e.Row.Kind)) && blocks.Any(b => b.Category == ScheduleCategory.Exam) && tasks.Any(t => t.Title == "ABC123 Assignment 1 due" && t.Due == "2026-11-06")
                    && again.Entries.Where(e => e.Group != PlanGroup.Weekly).All(e => e.Already && !e.Ticked);
            });
            await Check("course plan, a newer version: a hand-in on another day moves the one that is there, and adds none", async () =>
            {
                var newer = text with { Lines = PlanOf(PlanTable.Replace("Assignment 1 due 6 Nov", "Assignment 1 due 5 Nov")) };
                var list = await rt.ListCoursePlanAsync(newer, PlanToday);
                var moved = list.Entries.Where(e => e.Was is not null).ToList();
                foreach (var e in moved) Console.WriteLine("      " + EntrySaid(e));
                var before = (await rt.Tasks.ListAsync()).Count;
                var written = rt.WriteCoursePlan("plan.pdf", moved.Where(e => e.Ticked).Select(e => (e, e.Title, e.Date!.Value)).ToList());
                var tasks = await rt.Tasks.ListAsync();
                return moved.Count == 1 && moved[0].Was!.Day == new DateTime(2026, 11, 6) && written.Ok && tasks.Count == before && tasks.Single(t => t.Title == "ABC123 Assignment 1 due").Due == "2026-11-05";
            });
            await Check("course plan: taken back as a whole, a moved hand-in stands on its old day again, and after the first group nothing of the plan is left (design 48, 4-1 R7 with 4-3)", async () =>
            {
                var groups = rt.Gate.Confirmed(5);   // the last one first: the move, then the plan
                var moved = rt.Gate.Undo(groups[0].Id);
                var due = (await rt.Tasks.ListAsync()).Single(t => t.Title == "ABC123 Assignment 1 due").Due;
                var plan = rt.Gate.Undo(groups[1].Id);
                var (blocks, tasks) = (await rt.Schedule.ListRangeAsync("2026-09-01", "2027-02-01"), await rt.Tasks.ListAsync());
                var again = await rt.ListCoursePlanAsync(text, PlanToday);
                Console.WriteLine($"      {groups.Count} groups; the move {moved}, due {due}; the plan {plan}; left {blocks.Count} entries, {tasks.Count} tasks");
                return groups.Count == 2 && moved is { Ok: true, Undone: 1, Left: 0 } && due == "2026-11-06" && plan is { Ok: true, Undone: 9, Left: 0 } && blocks.Count == 0 && tasks.Count == 0
                    && again.Entries.All(e => !e.Already) && again.Entries.Count(e => e.Ticked) == 9;
            });
            await Check("course plan, model in the program: a 3B model is asked and names the exam the words do not show; a small one is not asked; one that calls most topics exams is not believed; a slow one is left out", async () =>
            {
                var home = folder + "-model";
                var other = CogniCustosRuntime.Create(home);
                var limit = CogniCustosRuntime.CoursePlanLimit;
                try
                {
                    var plan = new CoursePlanText("plan.pdf", PlanOf("""
                        Date | Topic
                        2/11/2026 | Normal forms
                        9/11/2026 | Oral defence of the first part
                        16/11/2026 | Transactions
                        23/11/2026 | Query plans
                        30/11/2026 | Quiz 2
                        """), 1, 1, 0, 0);
                    async Task<(string Said, int Asked)> With(PlanModel model)
                    {
                        ((ModelRouter)other.Models).AddFirst(model);
                        var list = await other.ListCoursePlanAsync(plan, PlanToday);
                        return ($"{list.Entries.Count(e => e.Group == PlanGroup.Due)} due, {list.Model ?? "none"}, left {list.ModelLeftOut}", model.Users.Count);
                    }

                    var good = await With(new PlanModel(r => (r.Contains("defence") || r.Contains("Quiz") ? "exam" : "class", "x")));
                    var wild = await With(new PlanModel(_ => ("exam", "x")));
                    var small = await With(new PlanModel(_ => ("exam", "x"), "builtin:qwen2.5-1.5b-instruct-q4_k_m"));
                    CogniCustosRuntime.CoursePlanLimit = TimeSpan.FromMilliseconds(200);
                    var slow = await With(new PlanModel(_ => ("exam", "x"), delay: TimeSpan.FromSeconds(20)));
                    Console.WriteLine($"      {good}; {wild}; {small}; {slow}");
                    return good == ("2 due, ollama:qwen2.5:3b, left False", 1) && wild.Said.StartsWith("1 due", StringComparison.Ordinal) && small == ("1 due, none, left False", 0) && slow.Said == "1 due, none, left True";
                }
                finally
                {
                    CogniCustosRuntime.CoursePlanLimit = limit;
                    try { Directory.Delete(home, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            });
            await Check("course plan, write: nothing ticked writes nothing", () => Task.FromResult(!rt.WriteCoursePlan("plan.pdf", []).Ok && rt.Gate.Pending().Count == 0));
            await Check("course plan, week numbers only: the first week is asked before any model, and an exam says it has no day", async () =>
            {
                var weeks = new CoursePlanText("weeks.pdf", PlanOf(PlanWeeks), 1, 1, 0, 0);
                var asked = await rt.ListCoursePlanAsync(weeks, PlanToday);
                var list = await rt.ListCoursePlanAsync(weeks, PlanToday, weekOne: new DateTime(2026, 10, 5));
                return asked.Plan.NeedsWeekOne && asked.Entries.Count == 0 && list.Entries.Any(e => e.Title == "CMT305 Test 1 in class (week 4, no day given)" && e.Date == new DateTime(2026, 10, 26))
                    && list.Entries.Any(e => e.Title == "CMT305 Mid-semester break (week 8)");
            });
        }
        finally
        {
            PromptLanguage.Set(was);
            try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
