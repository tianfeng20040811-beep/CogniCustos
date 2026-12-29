using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-4 through the real data source and the page's view model, on a made-up data folder: 14 days chosen over a waiting
/// draft, still 14 after the program is started again, both weeks in the calendar after one confirmation, and the choice kept for the
/// next plan; a task ticked off meanwhile leaves its blocks on the page as left out.
/// </summary>
internal static partial class SelfCheck
{
    private static bool PlanDaysChecks(string root)
    {
        var problems = new List<string>();
        var said = "";
        try
        {
            var home = Path.Combine(root, "plan-days");
            var today = DateTime.Today;
            var runtime = CogniCustosRuntime.Create(home);
            foreach (var task in runtime.Tasks.ListAsync().GetAwaiter().GetResult()) runtime.Tasks.CompleteAsync(task.Id).GetAwaiter().GetResult();
            var source = new RuntimeShellDataSource(runtime);
            source.AddTask("SDLC quiz", today.AddDays(5));
            source.AddTask("Database final exam", today.AddDays(17));
            source.AddTask("Lab report", today.AddDays(19));
            var page = new StudyPlanViewModel(source);
            if (page.Start() is { } refused) problems.Add("not planned: " + refused);
            if (page.Plan?.Days != 7 || page.HasWeeks) problems.Add("the first plan is not 7 days");
            page.Days14.PickCommand.Execute(null);
            if (page.Plan?.Days != 7) problems.Add("one press replaced the draft");
            page.Days14.PickCommand.Execute(null);
            if (page.Plan is not { Days: 14, IsStaged: true } || !page.HasWeeks || page.HasMessage) problems.Add($"14 days not planned: {page.Plan?.Days}, {page.Message}");

            // started again: a new runtime and page over the same folder
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            runtime = CogniCustosRuntime.Create(home);
            source = new RuntimeShellDataSource(runtime);
            page = new StudyPlanViewModel(source);
            if (!page.Open() || page.Plan?.Days != 14 || !page.Days14.IsActive) problems.Add($"started again the draft is {page.Plan?.Days} days");

            // the quiz is ticked off: its blocks stay on the page, left out
            var quiz = runtime.Tasks.ListAsync().GetAwaiter().GetResult().Single(t => t.Title == "SDLC quiz");
            runtime.Tasks.CompleteAsync(quiz.Id).GetAwaiter().GetResult();
            page.Open();
            var off = page.Plan!.Blocks.Where(b => b.Off).ToList();
            if (off.Count == 0 || off.Any(b => b.Chosen || b.Title != "SDLC quiz")) problems.Add($"{off.Count} blocks of the finished task are drawn: {string.Join(", ", off.Select(b => b.Title))}");

            var live = page.Plan.LiveBlocks;
            said = page.ConfirmText;
            if (!said.Contains(live.Count.ToString(), StringComparison.Ordinal)) problems.Add("the button says " + said);
            page.ConfirmCommand.Execute(null);
            int Wrote(int week) => source.CalendarEntries(today.AddDays(7 * week), today.AddDays(7 * week + 6)).Count(e => StudyPlanner.IsStudyTitle(e.Title));
            if (Wrote(0) == 0 || Wrote(1) == 0 || Wrote(0) + Wrote(1) != live.Count) problems.Add($"in the calendar {Wrote(0)} + {Wrote(1)}, confirmed {live.Count}");
            said += $", in the calendar {Wrote(0)} + {Wrote(1)}";

            // the choice is kept, with the other settings
            source.AddTask("Essay", today.AddDays(6));
            page = new StudyPlanViewModel(source);
            page.Start();
            if (page.Plan?.Days != 14 || runtime.StudyPlanDays != 14) problems.Add($"the next plan is {page.Plan?.Days} days");
        }
        catch (Exception ex)
        {
            problems.Add($"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }

        Console.WriteLine($"plan days: 14 chosen, kept over a restart; {said}; {(problems.Count == 0 ? "no problem" : string.Join("; ", problems))}, ok {problems.Count == 0}");
        return problems.Count == 0;
    }
}
