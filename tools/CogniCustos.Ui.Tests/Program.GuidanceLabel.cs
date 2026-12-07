using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 02, F3-2: the guidance label says what is in force; a one-day sentence gets its own tip.</summary>
internal static partial class Program
{
    private static void GuidanceLabelTests()
    {
        Test("plan_guidance_label_shows_the_values_in_force_and_one_day_sentences", (_, _) =>
        {
            var blocks = new List<PlanBlock> { new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)) };
            var source = new RecordingSource
            {
                PlanDraft = PlanSnapshot(blocks) with { Guidance = [], Unread = [] },
            };
            source.PlanDraft = source.PlanDraft with { OneDay = ["明天下午不排"] };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var plan = shell.StudyPlan;
                var expected = string.Format(Localizer.Get("Plan.Guidance.Default"),
                    StudyPlanText.Clock(source.PlanDraft.Earliest), StudyPlanText.Clock(source.PlanDraft.Latest), StudyPlanText.Hours(180));
                Check(plan.GuidanceText == expected, $"no guidance does not show the defaults: {plan.GuidanceText}");
                Check(plan.UnreadText.Contains("明天下午不排") && plan.UnreadText.Contains(string.Format(Localizer.Get("Plan.OneDay"), "").Trim()[..4])
                    && plan.HasUnread, $"a one-day sentence has no tip: {plan.UnreadText}");
            }
            finally
            {
                window.Close();
                Pump();
            }

            source.PlanDraft = source.PlanDraft with { Guidance = ["每天最多 2 小时"], OneDay = [], DailyMinutes = 120 };
            (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var tip = shell.StudyPlan.GuidanceTip.Split(Environment.NewLine);
                Check(tip[0] == string.Format(Localizer.Get("Plan.Guidance.InForce"),
                        StudyPlanText.Clock(source.PlanDraft.Earliest), StudyPlanText.Clock(source.PlanDraft.Latest), StudyPlanText.Hours(120))
                    && tip[1] == "每天最多 2 小时", $"the tip does not start with what is in force: {shell.StudyPlan.GuidanceTip}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });
    }
}
