using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Models (design 04, 8.2): the roles table's four rows, a choice and a refusal, the locked embedding row, the cloud tick;
/// who answered under each answer; the waiting bubble and 「改用本机模型回答」; the badge when nothing can answer.
/// </summary>
internal static partial class Program
{
    private static void PumpUntil(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(10);
        }
        Pump();
    }

    private static ModelRoleRow Reasoning(string state, string? instead = null, bool cloudOn = true) =>
        new("reasoning", "ollama:qwen2.5:3b", "ollama", "qwen2.5:3b", state, state == "ready" ? "tags" : "none", DateTime.Now, string.Empty,
            [new ModelChoice("ollama:qwen2.5:3b", "ollama", "qwen2.5:3b", true, null), new ModelChoice("builtin:qwen2.5-1.5b", "builtin", "Qwen2.5 1.5B", true, null)],
            instead is null ? [] : [instead], instead, false, true, null,
            new ModelCloudLine(true, cloudOn, "demo-model", "api.example.com", "untested", "none", null, string.Empty, 0));

    private static void ModelTests()
    {
        Test("roles_table_shows_four_rows_with_state_and_next_step", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Model");
            var roles = vm.Settings.Model.Roles;
            PumpUntil(() => roles.HasRows && !roles.IsChecking);
            var rows = roles.Rows;
            Check(rows.Select(r => r.Role).SequenceEqual(new[] { "reasoning", "embedding", "speech", "vision" }), "the four rows are not in their order");
            Check(rows[0] is { StateOk: true, HasCloud: true } && rows[0].Detail == Localizer.Get("Settings.Roles.Ev.Tags")
                  && rows[0].Chain.Contains("Qwen3.5 2B", StringComparison.Ordinal), $"the reasoning row reads wrong: {rows[0].Detail} / {rows[0].Chain}");
            Check(rows[1] is { StateOff: true, CanChoose: false, CanTest: false } && rows[1].Detail == Localizer.Get("Settings.Roles.Embedding.Note"),
                "the embedding row must be locked with its reason");
            // design 29: the local Whisper model first, Windows second, both choosable
            Check(rows[2].Choices.Count == 2 && rows[2].Choices.All(c => c.IsEnabled) && rows[2].Choices[1].Text == Localizer.Get("Settings.Roles.Engine.windows"),
                "the speech row must offer the local model and Windows");
            Check(rows[3].State == "not-installed" && rows[3].Detail.Contains("ollama pull qwen3-vl:2b", StringComparison.Ordinal), $"the vision row reads: {rows[3].Detail}");
            Check(w.GetVisualDescendants().OfType<ItemsControl>().Any(i => i.Name == "ModelRoleRows" && i.IsEffectivelyVisible), "the table is not on screen");
        });

        Test("roles_choice_reaches_the_store_and_a_refusal_goes_back", (_, _) =>
        {
            var source = new RecordingSource();
            source.RolesAnswer.Add(Reasoning("ready"));
            var shell = new ShellViewModel(source);
            PumpUntil(() => shell.Settings.Model.Roles.HasRows);
            var row = shell.Settings.Model.Roles.Rows[0];
            source.ChoiceRefusal = "the file is gone";
            row.SelectedChoice = row.Choices.Single(c => c.Key == "builtin:qwen2.5-1.5b");
            PumpUntil(() => source.ChoicesMade.Count == 1 && row.SelectedChoice?.Key == "ollama:qwen2.5:3b");
            Check(source.ChoicesMade.SequenceEqual(new[] { ("reasoning", "builtin:qwen2.5-1.5b") }), "the choice did not reach the store");
            Check(row.SelectedChoice?.Key == "ollama:qwen2.5:3b", "a refused choice did not go back");
        });

        // 12-28, a student who tried 1.0.22: installed the recommended model, pressed Test and never saw whether it had passed: "Installed, …" stood in that place
        Test("roles_test_result_is_seen_right_after_an_installation", (_, _) =>
        {
            var source = new RecordingSource();
            source.RolesAnswer.Add(Reasoning("ready"));
            var shell = new ShellViewModel(source);
            PumpUntil(() => shell.Settings.Model.Roles.HasRows);
            var roles = shell.Settings.Model.Roles;
            var row = roles.Rows[0];
            roles.ShowInstall("reasoning", null, Localizer.Get("Settings.Roles.Install.Done"), false);
            Check(row.Detail == Localizer.Get("Settings.Roles.Install.Done"), $"after the installation the row says '{row.Detail}'");
            row.TestCommand.Execute(null);
            PumpUntil(() => row.CanTest);
            roles.ShowTest("reasoning", false, new ModelTestResult(true, 1200, "ok"));
            Check(row.Detail == string.Format(Localizer.Get("Settings.Roles.Test.Ok"), "1.2"), $"after the test the row says '{row.Detail}'");
            roles.ShowInstall("reasoning", null, Localizer.Get("Settings.Roles.Install.Done"), false);
            row.TestCommand.Execute(null);
            PumpUntil(() => row.CanTest);
            roles.ShowTest("reasoning", false, new ModelTestResult(false, 900, "no answer"));
            Check(row.Detail == string.Format(Localizer.Get("Settings.Roles.Test.Fail"), "no answer"), $"after a test that failed the row says '{row.Detail}'");
        });

        Test("roles_cloud_toggle_reaches_the_store", (vm, _) =>
        {
            vm.OpenSettingsSection("Section.Model");
            var roles = vm.Settings.Model.Roles;
            PumpUntil(() => roles.HasRows && !roles.IsChecking);
            var row = roles.Rows[0];
            row.CloudEnabled = false;
            PumpUntil(() => !roles.IsChecking);
            Check(!row.CloudEnabled && row.CloudDetail.Contains("deepseek-flash", StringComparison.Ordinal), $"switching the cloud off did not show: {row.CloudDetail}");
        });

        // design 25, R13: when nothing came back, the program's sentence in the bubble follows the question, not the interface
        Test("no_answer_sentence_follows_the_question", (_, _) =>
        {
            var was = Localizer.Current;
            try
            {
                foreach (var (ui, said, expected) in new[]
                {
                    (Localizer.English, "帮我把 SDLC 复习排进下周", "没有收到回答。"),
                    (Localizer.Chinese, "Plan my SDLC revision for next week", "No answer came back."),
                    (Localizer.English, "Plan my SDLC revision for next week", "No answer came back."),
                    (Localizer.Chinese, "好", "没有收到回答。"),
                })
                {
                    Localizer.SetLanguage(ui);
                    var shell = new ShellViewModel(new RecordingSource());
                    shell.ApplyLanguage(ui);
                    shell.AskSuggestionCommand.Execute(said);
                    PumpUntil(() => shell.Chat.Any(m => m.IsAssistant && !m.IsPending));
                    var answer = shell.Chat.Last(m => m.IsAssistant).Text;
                    Check(answer == expected, $"{ui} interface, '{said}': the bubble reads '{answer}'");
                }
            }
            finally { Localizer.SetLanguage(was); }
        });

        Test("answer_shows_who_answered_under_it", (_, _) =>
        {
            var source = new RecordingSource { NextReply = new AssistantReply("hi", []) { Stamp = new AnswerStamp("ollama", "qwen2.5:3b", false) } };
            var shell = new ShellViewModel(source);
            shell.AskSuggestionCommand.Execute("hello");
            PumpUntil(() => shell.Chat.Any(m => m.IsAssistant && !m.IsPending));
            var answer = shell.Chat.Last(m => m.IsAssistant);
            Check(answer.Stamp == string.Format(Localizer.Get("Settings.Roles.Engine.ollama"), "qwen2.5:3b"), $"the stamp reads '{answer.Stamp}'");
            source.NextReply = new AssistantReply("done", []) { Stamp = new AnswerStamp("program", "", false) };
            shell.AskSuggestionCommand.Execute("plan");
            PumpUntil(() => shell.Chat.Count(m => m.IsAssistant && !m.IsPending) == 2);
            Check(shell.Chat.Last(m => m.IsAssistant).Stamp == Localizer.Get("Assistant.Stamp.Program"), "a program answer must say no model was used");
        });

        Test("waiting_bubble_offers_the_local_model_after_ten_seconds_and_switching_hides_it", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var shell = new ShellViewModel(source);
            shell.AskSuggestionCommand.Execute("slow question");
            PumpUntil(() => source.LastProgress is not null);
            var pending = shell.Chat.Last(m => m.IsPending);
            var sent = DateTime.Now;
            source.LastProgress!.OnCloudWait!(new CloudWait("demo-model", sent, "Qwen2.5 1.5B", 45));
            Pump();
            shell.TickWaiting(sent.AddSeconds(5));
            Check(!pending.CanUseLocal && !pending.HasWaitText, "the button showed before 10 s");
            shell.TickWaiting(sent.AddSeconds(12));
            Check(pending.CanUseLocal && pending.WaitText == string.Format(Localizer.Get("Assistant.Wait.Cloud"), 12, 45), $"after 12 s: '{pending.WaitText}'");
            pending.UseLocalCommand!.Execute(null);
            Check(source.SwitchedToLocal && !pending.CanUseLocal && pending.Text == Localizer.Get("Assistant.Wait.Switching"), "switching did not hide the button");

            // without a local model there is no button, only the time
            source.LastProgress.OnCloudWait!(new CloudWait("demo-model", sent, null, 45));
            Pump();
            shell.TickWaiting(sent.AddSeconds(20));
            Check(!pending.CanUseLocal && pending.HasWaitText, "a wait without a local model offered a button");
            source.AskGate.SetResult(new AssistantReply("answer", []));
            PumpUntil(() => !pending.IsPending);
            Check(!pending.HasWaitText && !pending.CanUseLocal, "the wait line stayed after the answer");
        });

        Test("first_gpu_wait_says_the_card_is_getting_ready_only_while_it_is", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>(), Preparing = true };
            var shell = new ShellViewModel(source);
            shell.AskSuggestionCommand.Execute("first question on the GPU");
            PumpUntil(() => source.LastProgress is not null);
            var pending = shell.Chat.Last(m => m.IsPending);
            var asked = pending.AskedAt;
            shell.TickWaiting(asked.AddSeconds(5));
            Check(!pending.HasWaitText, "the hint showed before 10 s");
            shell.TickWaiting(asked.AddSeconds(15));
            Check(pending.WaitText == Localizer.Get("Assistant.Wait.GpuFirst"), $"while preparing: '{pending.WaitText}'");
            source.Preparing = false; // the first token came: an ordinary wait from here on
            shell.TickWaiting(asked.AddSeconds(20));
            Check(pending.WaitText == string.Format(Localizer.Get("Assistant.Wait.Elapsed"), 20), $"after preparing: '{pending.WaitText}'");
            source.AskGate.SetResult(new AssistantReply("answer", []));
            PumpUntil(() => !pending.IsPending);
            Check(!pending.HasWaitText, "the wait line stayed after the answer");
        });

        Test("model_badge_says_no_model_when_nothing_can_answer", (_, _) =>
        {
            var source = new RecordingSource();
            source.RolesAnswer.Add(Reasoning("not-running"));
            var shell = new ShellViewModel(source);
            PumpUntil(() => shell.Settings.Model.Roles.HasRows);
            Check(shell.NoModel && shell.ModelBadge == Localizer.Get("Assistant.Badge.None"), $"the badge reads '{shell.ModelBadge}'");
            shell.OpenModelSettingsCommand.Execute(null);
            Check(shell.SettingsOpen && shell.Settings.ShowModelConfiguration, "the badge did not open the model settings");
        });
    }
}
