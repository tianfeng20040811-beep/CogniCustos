using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Batch A2 (design 21 section 3, design 39 Z1).</summary>
internal static partial class Program
{
    private static void A2Tests()
    {
        UnusedKeyTests(); // before the language group, whose last test writes the pending list
        LanguageFileTests();
        Test("x4_a_cloud_vision_model_chosen_earlier_is_named_and_replaced", (_, _) =>
        {
            var row = new ModelRoleRow("vision", "ollama:qwen3-vl:2b-instruct", "ollama", "qwen3-vl:2b-instruct", "ready", "tags", DateTime.Now,
                "qwen3-vl:2b-instruct", [], [], null, false, true, null, null, "vision-cloud-replaced");
            var detail = ModelRoleRowViewModel.DetailFor(row);
            Check(detail.StartsWith(string.Format(Localizer.Get("Settings.Roles.Vision.CloudReplaced"), "qwen3-vl:2b-instruct"), StringComparison.Ordinal),
                $"the vision row reads: {detail}");
            Check(!detail.Contains("Ollama", StringComparison.Ordinal) || !detail.Contains("127.0.0.1", StringComparison.Ordinal), "the other-computer sentence is shown");
            var plain = ModelRoleRowViewModel.DetailFor(row with { Notice = null });
            Check(!plain.Contains(Localizer.Get("Settings.Roles.Vision.CloudReplaced")[..6], StringComparison.Ordinal), "the sentence shows without a cloud choice");
        });

        Test("z1_a_refused_read_shows_as_one_row_in_the_read_record", (vm, _) =>
        {
            vm.OpenSettingsSection("Section.Privacy");
            Pump();
            var refused = vm.Settings.Privacy.PortalRecords.Where(r => r.Row.Result == "refused-signed-out").ToList();
            Check(refused.Count == 1, $"expected one refused row, got {refused.Count}");
            Check(refused.Count == 1 && refused[0].ResultText == Localizer.Get("Privacy.Portal.Result.refused-signed-out")
                  && refused[0].ResultText.StartsWith("Not read", StringComparison.Ordinal) | refused[0].ResultText.StartsWith("没有读", StringComparison.Ordinal),
                $"the refused row reads '{(refused.Count == 1 ? refused[0].ResultText : "-")}'");
        });

        Test("x12_an_unchecked_record_can_be_marked_not_right_and_undone", (vm, _) =>
        {
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var first = vm.Sandbox.Requests[0];
            Check(first.Unchecked && !first.Wrong, "the first record should start unchecked");
            // 12-29: an answer from the guide names buttons in bold; the record shows the words, not the stars
            var guide = new SandboxRequestRow(first.Request with { Answer = "- Click **Confirm** on **To confirm**." }, vm.Sandbox).Answer;
            Check(guide == "• Click Confirm on To confirm.", $"the record reads '{guide}'");
            first.WrongCommand.Execute(null);
            Pump();
            Check(vm.Sandbox.Requests[0] is { Wrong: true, Unchecked: false, Checked: false }, "marking it not right did not show");
            vm.Sandbox.Requests[0].UndoWrongCommand.Execute(null);
            Pump();
            Check(vm.Sandbox.Requests[0] is { Wrong: false, Unchecked: true }, "undo did not bring it back to unchecked");
        });
    }
}
