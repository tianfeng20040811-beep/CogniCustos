using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 02, F2-1: blocks against the guidance or after their deadline stop a confirm and say why.</summary>
internal static partial class Program
{
    private static void PlanIssueTests()
    {
        Test("plan_blocks_against_guidance_or_after_due_stop_confirm_with_reasons", (_, _) =>
        {
            var monday = DateTime.Today.AddDays(((int)DayOfWeek.Monday - (int)DateTime.Today.DayOfWeek + 7) % 7);
            var plan = new
            {
                Blocks = new[]
                {
                    new PlanBlock("a", "t1", monday.AddDays(1), TimeSpan.FromHours(10), TimeSpan.FromHours(11)),
                    new PlanBlock("b", "t1", monday.AddDays(1), TimeSpan.FromHours(14), TimeSpan.FromHours(15), Issue: PlanIssues.Guidance),
                    new PlanBlock("c", "t1", monday.AddDays(2), TimeSpan.FromHours(10), TimeSpan.FromHours(11), Issue: PlanIssues.AfterDue),
                },
            };
            var block = new PlanBlockItem(plan.Blocks[1], "Essay 1", "PlanHue1", "PlanTint1", "today", 1, 1, false, _ => { });
            Check(block.IsIssue && block.IsProblem && block.Fill == "PlanClash" && block.SecondLine == Localizer.Get("Plan.State.Guidance") && !block.ShowCheck,
                "a block against the guidance does not look like a problem");
            var after = new PlanBlockItem(plan.Blocks[2], "Quiz", "PlanHue1", "PlanTint1", "today", 1, 1, false, _ => { });
            Check(after.SecondLine == Localizer.Get("Plan.State.AfterDue"), "an after-deadline block has the wrong reason");

            // design 02, F2-4: the shortfall says why, and a waiting draft says how many more would fit
            var held = new PlanShortfall("t1", "Final", monday, 180) { Reason = "guidance", Line = "max 1 h a day" };
            Check(StudyPlanText.UnplacedItem(held) == string.Format(Localizer.Get("Plan.UnplacedItem.Guidance"), "Final", StudyPlanText.Hours(180), "max 1 h a day"),
                StudyPlanText.UnplacedItem(held));
            Check(PlanMoreFits.Text(2).Contains('2') && PlanMoreFits.Text(0).Length == 0, "the 'more would fit' line is wrong");
        });
    }
}
