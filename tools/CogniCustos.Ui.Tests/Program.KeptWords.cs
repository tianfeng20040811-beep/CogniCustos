using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 12-23, the review of the course version (复查_课程版_四个角度.md, 2 and 11): a button under an older answer acted on the newest one, and a write
/// that failed closed the program. The notes of the today page (1, 7, 12, 13) are in Program.Notes.cs.
/// </summary>
internal static partial class Program
{
    private static void KeptWordsTests()
    {
        Test("new_chat_stops_the_question_still_being_answered", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var (shell, _) = OpenChat(source);
            shell.InputText = "what should I do first";
            shell.SubmitInputCommand.Execute(null);
            Pump();
            Check(!source.LastProgress!.Stop.IsCancellationRequested, "stopped before anything was pressed");
            shell.NewConversationCommand.Execute(null);
            Pump();
            Check(source.LastProgress!.Stop.IsCancellationRequested, "the model goes on with an answer nobody can see");
            source.AskGate.SetCanceled();
            Pump();
            Check(shell.Chat.Count == 0, $"the old answer came into the new conversation: {shell.Chat.Count}");
        });

        Test("calendar_form_enter_saves_from_every_box", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            var day = DateTime.Today.AddDays(40);
            vm.Calendar.ShowDay(day, string.Empty);
            SettleWindow();
            var boxes = w.GetVisualDescendants().OfType<TextBox>().Where(b => b.IsEffectivelyVisible && b.KeyBindings.Count > 0 && b.DataContext == vm).ToList();
            Check(boxes.Count == 5, $"{boxes.Count} boxes save with Enter, the title, both times, the place and the link should");
            for (var i = 0; i < boxes.Count; i++)
            {
                vm.Calendar.FormTitle = $"Library {i}";
                Pump();
                boxes[i].Focus();
                w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Check(vm.Calendar.DayEntries.Any(e => e.Title == $"Library {i}"), $"Enter in box {i} saves nothing: '{vm.Calendar.Message}'");
            }
        });

        Test("answer_button_goes_by_its_id_not_by_its_words", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("放进待确认了。", []) { Choices = ["确认写进日历", "忽略这一条"], ChoiceIds = ["f1:ok", "f1:drop"] },
            };
            var (shell, _) = OpenChat(source);
            var older = AskAndWait(shell, "周五三点小组会议");
                        source.NextReply = new AssistantReply("放进待确认了。", []) { Choices = ["确认写进日历", "忽略这一条"], ChoiceIds = ["f2:ok", "f2:drop"] };
            AskAndWait(shell, "周六四点小组会议");
            Check(source.LastProgress?.Action is null, "typed words went as a button");

            older.Choices[1].Command.Execute(null);
            PumpUntil(() => source.LastProgress?.Action is not null);
            Check(source.LastProgress?.Action == "f1:drop", $"the button under the older answer went as {source.LastProgress?.Action ?? "its words"}");
            Check(shell.Chat.Any(m => m.Text == "忽略这一条"), "the press is not in the conversation");
        });

        Test("failed_write_is_told_and_the_program_stays", (vm, _) =>
        {
            ShellViewModel? open = vm;
            LastResort.Attach(() => open);
            try
            {
                Dispatcher.UIThread.Post(() => throw new IOException("disk full"));
                Pump();
                Check(vm.Toast.Contains("disk full") && vm.Toast.Contains("still running"), "nothing was said: " + vm.Toast);
                Dispatcher.UIThread.Post(() => throw new InvalidOperationException("Sequence contains no elements"));
                Pump();
                Check(vm.Toast.Length > 0 && !vm.Toast.Contains("Sequence"), "the program's inner words are shown: " + vm.Toast);
            }
            finally
            {
                open = null;
            }

            var times = new Queue<DateTime>();
            var at = new DateTime(2026, 12, 24, 9, 0, 0);
            Check(Enumerable.Range(0, 8).All(i => LastResort.Take(vm, new IOException("x"), times, at.AddSeconds(i * 4))), "a failure now and then ends the program");
            times.Clear();
            var took = Enumerable.Range(0, 5).Select(i => LastResort.Take(vm, new IOException("x"), times, at.AddSeconds(i))).ToList();
            Check(took.Take(4).All(t => t) && !took[4], "a program that only fails goes on for ever");
        });

        Test("failed_ignore_says_so_and_keeps_the_card", (_, _) =>
        {
            var source = new RecordingSource { IgnoreThrows = new IOException("disk full") };
            source.ExtraRows.Add(new CardItem("Create event: ABC123 Lab", "", "From the chat") { Ref = "p1", Heading = "ABC123 Lab" });
            var shell = new ShellViewModel(source);
            shell.Navigate(NavPage.Inbox);
            Pump();
            var entry = shell.Inbox.First(e => e.Rows.Any(r => r.Ref == "p1"));
            shell.IgnoreIncomingCommand.Execute(entry);
            Pump();
            shell.Dialog.Buttons.First(b => b.Danger).Command.Execute(null);
            Pump();
            Check(shell.Toast.Contains("disk full"), "nothing was said: " + shell.Toast);
            Check(shell.Inbox.Any(e => e.Rows.Any(r => r.Ref == "p1")), "the card is gone although it is still waiting");
        });

        Test("language_switch_that_cannot_be_kept_still_switches_the_whole_screen", (_, w) =>
        {
            var source = new RecordingSource { LanguageThrows = new IOException("disk full") };
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            shell.ApplyLanguage(Localizer.Chinese);
            Pump();
            Check(shell.Calendar.FormDateLabel == Localizer.Get("Revise.Date"), "half of the screen is in the other language");
            Check(shell.Toast.Contains("disk full"), "nothing was said: " + shell.Toast);
        });
    }
}
