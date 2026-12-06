using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 02, F2-4: the legend says what is already held for a task, and "not planned yet" when none is in the draft.</summary>
internal static partial class Program
{
    private static void LegendHeldTests()
    {
        Test("plan_legend_says_what_is_held_and_not_planned_yet", (_, _) =>
        {
            var blocks = new List<PlanBlock> { new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)) };
            var snapshot = PlanSnapshot(blocks);
            var source = new RecordingSource
            {
                PlanDraft = snapshot with
                {
                    Tasks = [snapshot.Tasks[0] with { PastMinutes = 90, ComingMinutes = 0 }, snapshot.Tasks[1]],
                },
            };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                var quiz = shell.StudyPlan.Legend.Single(c => c.TaskKey == "t1");
                var essay = shell.StudyPlan.Legend.Single(c => c.TaskKey == "t2");
                Check(!quiz.NotYet && essay.NotYet && essay.NotYetText == Localizer.Get("Plan.Legend.NotYet"), "the essay with no block is not said as not planned yet");
                Check(quiz.Tip.Contains(string.Format(Localizer.Get("Plan.Legend.HeldPast"), "1.5"))
                      && quiz.Tip.Contains(string.Format(Localizer.Get("Plan.Legend.HeldDraft"), "1.5")), $"the tip does not say what is held: {quiz.Tip}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        // user test 12-06 (#19): the answer's two buttons send their label once and go away
        Test("answer_choices_send_their_label_and_go_away", (_, _) =>
        {
            var message = new ChatMessage(ChatRole.Assistant, "你说的是 12/11（周五），原文写的是 11/26（周四，已经过去了）。按哪个加？");
            var sent = new List<string>();
            message.SetChoices(["按我说的 12/11", "按原文 11/26"], sent.Add);
            Check(message.HasChoices && message.Choices.Count == 2, "the two buttons are not there");
            message.Choices[0].Command.Execute(null);
            Check(sent.SequenceEqual(["按我说的 12/11"]) && !message.HasChoices, "pressing did not send the label once and clear the buttons");
        });

        // design 03, 5.8: a row of the daily automatic read carries the grey tag
        Test("privacy_portal_rows_of_the_automatic_read_carry_a_tag", (_, _) =>
        {
            var auto = new PortalAccessItem(new PortalAccessRow(DateTime.Now, "read", "elearning.example.edu", "/my/", null, "ok", Auto: true));
            var manual = new PortalAccessItem(new PortalAccessRow(DateTime.Now, "read", "elearning.example.edu", "/my/", null, "ok"));
            Check(auto.IsAuto && !manual.IsAuto && auto.AutoText == Localizer.Get("Privacy.Portal.Auto"), "the automatic read is not tagged");
        });
    }
}
