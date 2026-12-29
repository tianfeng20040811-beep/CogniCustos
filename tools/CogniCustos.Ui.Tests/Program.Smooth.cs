using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Headless;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>12-23: what a first-time student ran into: two questions in a row, stopping in the reader, a long text in a dialog, the keyboard in a dialog.</summary>
internal static partial class Program
{
    private static void SmoothTests()
    {
        Test("smooth_a_second_question_waits_for_the_first_and_says_so", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var shell = new ShellViewModel(source);
            void Send(string text)
            {
                shell.InputText = text;
                shell.SubmitInputCommand.Execute(null);
                Pump();
            }

            var one = source.AskGate;
            Send("first");
            var two = source.AskGate = new TaskCompletionSource<AssistantReply?>();
            Send("second");
            Send("third");
            var lines = shell.Chat.Where(m => m.IsAssistant).ToList();
            var (thinking, queued) = (Localizer.Get("Assistant.Thinking"), Localizer.Get("Assistant.Queued"));
            Check(lines.Select(l => l.Text).SequenceEqual([thinking, queued, queued]), "the lines say: " + string.Join(" | ", lines.Select(l => l.Text)));
            shell.TickWaiting(DateTime.Now.AddMinutes(1));
            Check(lines[0].WaitText.Length > 0 && lines[1].WaitText.Length == 0, $"a minute later: '{lines[0].WaitText}' and '{lines[1].WaitText}'");
            lines[1].AskedAt = DateTime.Now.AddMinutes(-2);
            one.SetResult(new AssistantReply("one", []));
            PumpUntil(() => !lines[0].IsPending, "the first answer");
            Check(lines[0].Text == "one" && lines[1].Text == thinking && lines[2].Text == queued && lines[1].AskedAt > DateTime.Now.AddMinutes(-1),
                "after the first answer: " + string.Join(" | ", lines.Select(l => l.Text)));
            two.SetResult(new AssistantReply("two", []));
            PumpUntil(() => lines.All(l => !l.IsPending), "the other answers");
            Send("fourth");
            Check(shell.Chat.Last(m => m.IsAssistant).Text != queued, "a question sent when nothing is waiting says it waits");
        });

        Test("smooth_reader_question_and_quick_action_can_be_stopped", (_, _) =>
        {
            foreach (var typed in new[] { false, true })
            {
                var stub = new QuickReader { Hold = new TaskCompletionSource() };
                var shell = new ShellViewModel(new RecordingSource { ReaderOverride = stub });
                var window = new ShellWindow(shell) { Width = 1280, Height = 800 };
                window.Show();
                try
                {
                    shell.Reader.OpenPreview("stub.pdf");
                    shell.Reader.SelectRectangle(0.1, 0.1, 0.5, 0.5);
                    Pump();
                    var stop = Find<Button>(window, "ReaderStop");
                    Check(!stop.IsEffectivelyVisible, "a stop button with nothing running");
                    shell.Reader.Question = "why?";
                    if (typed) shell.Reader.AskCommand.Execute(null);
                    else shell.Reader.QuickButtons[0].RunCommand.Execute(null);
                    Pump();
                    Check(shell.Reader.IsAsking && stop.IsEffectivelyVisible && stop.Bounds.Height >= 24, $"typed {typed}: no stop button while it runs");
                    stop.Command!.Execute(null);
                    PumpUntil(() => !shell.Reader.IsAsking, "the stop");
                    Check(shell.Reader.FooterText == Localizer.Get("Reader.Stopped") && shell.Reader.Status.Length == 0 && shell.Reader.Exchanges.Count == 0
                          && !stop.IsEffectivelyVisible, $"typed {typed}: after the stop '{shell.Reader.FooterText}' '{shell.Reader.Status}' {shell.Reader.Exchanges.Count}");
                    Check(shell.Reader.Question == "why?", $"typed {typed}: the question typed is gone");
                    stub.Hold.SetResult(); // what the model still says goes nowhere
                    Pump();
                    Pump();
                    Check(shell.Reader.Exchanges.Count == 0, $"typed {typed}: a result came after the stop");
                    shell.Reader.QuickButtons[1].RunCommand.Execute(null);
                    PumpUntil(() => shell.Reader.Exchanges.Count == 1, "the next action");
                    Check(shell.Reader.FooterText.Length == 0 && stub.Ran[^1] == shell.Reader.QuickButtons[1].Id, "the next action did not run as usual");
                }
                finally
                {
                    window.Close();
                }
            }
        });

        Test("smooth_reader_keeps_the_next_question_typed_while_one_is_answered", (_, _) =>
        {
            var stub = new QuickReader { Hold = new TaskCompletionSource() };
            var vm = QuickReaderVm(stub);
            vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
            vm.Question = "why?";
            vm.AskCommand.Execute(null);
            Pump();
            vm.Question = "and when?";
            stub.Hold.SetResult();
            PumpUntil(() => vm.Exchanges.Count == 1, "the answer");
            Check(vm.Exchanges[0].Question == "why?" && vm.Question == "and when?", $"the box holds '{vm.Question}'");
            vm.AskCommand.Execute(null);
            PumpUntil(() => vm.Exchanges.Count == 2, "the second answer");
            Check(vm.Question.Length == 0, "a question that was answered stays in the box");
        });

        Test("smooth_an_answer_approach_has_no_language_buttons_and_stays_a_flow_when_translated", (vm, w) =>
        {
            var (flow, _) = RunDemoFlow(vm);
            Pump();
            Check(flow.IsFlow && !vm.Reader.CanSwitchMapLanguage && !Find<StackPanel>(w, "ReaderMapLanguage").IsEffectivelyVisible, "the language buttons are there for an answer approach");
            foreach (var language in new[] { "zh", "en", "both" }) vm.Reader.ChooseMapLanguageCommand.Execute(language);
            PumpUntil(() => !vm.Reader.IsAsking, "nothing to run");
            Check(vm.Reader.MapView.Exchange == flow && vm.Reader.MapView.IsFlow, "it was drawn again as a mind map");
            vm.Reader.Close();

            // one the model wrote in English, translated with the button under it
            var (english, _) = RunDemoFlow(vm, id => id == ReaderActionIds.Approach
                ? new ReaderActionResult(ReaderActionStatus.Ok, "1. Read the question\n2. Find the actors\n3. Draw the diagram", "", "", 40, 40, TranslateTo: "zh")
                : null);
            vm.Reader.TranslateAnswer = (_, _, _) => Task.FromResult<AnswerTranslation?>(new AnswerTranslation("1. 读题\n2. 找参与者\n3. 画图", string.Empty));
            vm.Reader.TranslateAsync(english).GetAwaiter().GetResult();
            Pump();
            var after = vm.Reader.Exchanges[^1];
            Check(after != english && after.IsFlow && after.Map!.Root.Children.Count == 3 && after.Answer.Contains("读题"), $"translated: flow {after.IsFlow}, '{after.Answer}'");
            vm.Reader.Close();

            ShellScenarios.Apply(vm, "reader-map-zh");
            Pump();
            Check(vm.Reader.CanSwitchMapLanguage && Find<StackPanel>(w, "ReaderMapLanguage").IsEffectivelyVisible, "a mind map lost its language buttons");
        });

        Test("smooth_a_long_text_in_a_dialog_scrolls_and_the_buttons_stay_in_the_window", (vm, w) =>
        {
            var card = Find<Border>(w, "DialogCard");
            var scroll = Find<ScrollViewer>(w, "DialogBodyScroll");
            var words = string.Join("\n", Enumerable.Range(1, 200).Select(i => $"line {i} of a long page that was read"));
            var done = new DialogButton("Done", vm.Dialog.CancelCommand, true);
            foreach (var height in new[] { 560d, 720d, 1000d })
            {
                w.Height = height;
                Pump();
                vm.Dialog.Open(DialogKind.RawMaterial, "A long text", words, [done]);
                Pump();
                Pump();
                // measured in the shell's own units: the window scales the whole shell
                var (at, room) = (card.Bounds, ((Control)card.Parent!).Bounds.Height);
                Check(at.Top >= 0 && at.Bottom <= room, $"{height}: the dialog runs from {at.Top:0} to {at.Bottom:0} in a shell {room:0} high");
                Check(scroll.Extent.Height > scroll.Viewport.Height && scroll.Offset.Y == 0, $"{height}: the text does not scroll, or does not start at its top");
                scroll.Offset = new Vector(0, 300);
                Pump();
                vm.Dialog.Close();
                Pump();
            }

            vm.Dialog.Open(DialogKind.RawMaterial, "Short", "one line", [done]);
            Pump();
            Check(scroll.Bounds.Height < 60 && scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"a short text takes {scroll.Bounds.Height:0} and scrolls");
        });

        Test("smooth_a_review_line_half_typed_stays_when_another_is_saved_or_removed_or_the_language_changes", (vm, _) =>
        {
            var sheet = vm.Study.Review;
            sheet.Refresh();
            var ids = sheet.AllRows().Select(r => r.Id).ToList();
            Check(ids.Count >= 3, $"the demo has {ids.Count} lines");
            ReviewRow Row(string id) => sheet.AllRows().Single(r => r.Id == id);
            Row(ids[0]).EditCommand.Execute(null);
            Row(ids[0]).EditText = "half typed";
            Row(ids[1]).EditCommand.Execute(null);
            Row(ids[1]).EditText = "my own words";
            Row(ids[1]).ToggleExpandCommand.Execute(null);
            Row(ids[1]).SaveEditCommand.Execute(null);
            Check(Row(ids[0]) is { IsEditing: true, EditText: "half typed" }, "saving another line threw away what was typed");
            Check(Row(ids[1]) is { IsEditing: false, IsExpanded: true, KeyPoint: "my own words" }, "the saved line is still being edited, or folded itself");
            Row(ids[2]).DeleteCommand.Execute(null);
            Row(ids[2]).DeleteCommand.Execute(null);
            Check(sheet.AllRows().All(r => r.Id != ids[2]) && Row(ids[0]) is { IsEditing: true, EditText: "half typed" }, "removing another line threw away what was typed");
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(Row(ids[0]) is { IsEditing: true, EditText: "half typed" }, "changing the language threw away what was typed");
            Row(ids[0]).CancelEditCommand.Execute(null);
            Check(Row(ids[0]).IsIdle, "cancelling does not end it");
        });

        Test("smooth_a_waiting_question_can_be_stopped_and_never_claims_the_one_before", (_, _) =>
        {
            var source = new RecordingSource { AskGate = new TaskCompletionSource<AssistantReply?>() };
            var shell = new ShellViewModel(source);
            (ChatMessage Line, TaskCompletionSource<AssistantReply?> Gate) Send(string text)
            {
                var gate = source.AskGate = new TaskCompletionSource<AssistantReply?>();
                shell.InputText = text;
                shell.SubmitInputCommand.Execute(null);
                Pump();
                return (shell.Chat.Last(), gate);
            }

            var (stopped, thinking) = (Localizer.Get("Assistant.Stopped"), Localizer.Get("Assistant.Thinking"));
            var one = Send("first");
            var two = Send("second");
            var three = Send("third");
            source.ExtraRows.Add(new CardItem("Seminar", "Fri 25 Dec 14:00–16:00") { Ref = "p1" }); // put there by the first
            two.Line.StopCommand!.Execute(null);
            two.Gate.SetCanceled();
            PumpUntil(() => !two.Line.IsPending);
            Check(two.Line.Text == stopped && !two.Line.InboxLink, $"stopped before its turn: '{two.Line.Text}'");
            Check(one.Line.Text == thinking && three.Line.Text == Localizer.Get("Assistant.Queued"), $"the others: '{one.Line.Text}', '{three.Line.Text}'");
            one.Gate.SetResult(new AssistantReply("one", []));
            PumpUntil(() => !one.Line.IsPending);
            Check(three.Line.Text == thinking, $"its turn came: '{three.Line.Text}'");
            three.Line.StopCommand!.Execute(null);
            three.Gate.SetCanceled();
            PumpUntil(() => !three.Line.IsPending);
            Check(three.Line.Text == stopped && !three.Line.InboxLink, $"the first one's card is said to be the third's: '{three.Line.Text}'");
        });

        Test("smooth_escape_closes_the_import_and_the_saved_window_not_the_page_behind", (vm, w) =>
        {
            vm.OpenSettingsSection("Section.Portal");
            Pump();
            typeof(ShellViewModel).GetProperty(nameof(ShellViewModel.SavedOpen))!.SetValue(vm, true);
            Pump();
            Check(Find<Grid>(w, "SavedOverlay").IsVisible && vm.SettingsOpen, "the saved window is not over the settings");
            vm.CloseTopmost();
            Pump();
            Check(!vm.SavedOpen && vm.SettingsOpen, $"Esc: saved window open {vm.SavedOpen}, settings open {vm.SettingsOpen}");

            typeof(ShellViewModel).GetProperty(nameof(ShellViewModel.Import))!.SetValue(vm, new KnowledgeImportViewModel(new DemoShellDataSource(), (_, _) =>
                typeof(ShellViewModel).GetProperty(nameof(ShellViewModel.Import))!.SetValue(vm, null)));
            Pump();
            Pump();
            Check(vm.ImportOpen && w.FocusManager?.GetFocusedElement() == Find<Border>(w, "ImportCard"), "the keyboard did not go into the import window");
            vm.CloseTopmost();
            Pump();
            Check(!vm.ImportOpen && vm.SettingsOpen, $"Esc: import open {vm.ImportOpen}, settings open {vm.SettingsOpen}");
            vm.CloseTopmost();
            Pump();
            Check(!vm.SettingsOpen, "the next Esc does not close the settings");
        });

        Test("smooth_the_keyboard_goes_into_a_dialog_and_comes_back", (vm, w) =>
        {
            var card = Find<Border>(w, "DialogCard");
            var behind = w.GetVisualDescendants().OfType<Button>().First(b => b is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true } && !card.IsVisualAncestorOf(b));
            behind.Focus();
            Pump();
            Visual? Now() => w.FocusManager?.GetFocusedElement() as Visual;
            Check(Now() == behind, "the button behind could not take the keyboard");
            var pressed = 0;
            vm.Dialog.Open(DialogKind.RawMaterial, "Title", "words",
                [new DialogButton("Yes", new CogniCustos.Ui.Mvvm.RelayCommand(() => pressed++), true), new DialogButton("No", vm.Dialog.CancelCommand)]);
            Pump();
            Pump();
            Check(Now() == card, $"the keyboard is on {Now()?.GetType().Name ?? "nothing"}, not in the dialog");
            w.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            w.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            w.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Pump();
            Check(pressed == 0 && vm.Dialog.IsOpen, "a key meant for the page behind answered the dialog");
            for (var i = 0; i < 6; i++)
            {
                w.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                w.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Pump();
                Check(Now() is { } at && (at == card || card.IsVisualAncestorOf(at)), $"Tab {i + 1} left the dialog for {Now()?.GetType().Name}");
                if (i == 0) Check(Now() is Button { Content: "Yes" } or Button { DataContext: DialogButton { Primary: true } }, $"the first Tab went to {Now()}");
            }

            // its next step: the button that had the keyboard is gone
            ((Control)card.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible)).Focus();
            Pump();
            vm.Dialog.Open(DialogKind.PendingEdit, "Next step", "other words", [new DialogButton("Back", vm.Dialog.CancelCommand)]);
            Pump();
            Pump();
            Check(Now() is { } still && (still == card || card.IsVisualAncestorOf(still)), $"the dialog's next step left the keyboard on {Now()?.GetType().Name ?? "nothing"}");

            vm.Dialog.Close();
            Pump();
            Pump();
            Check(Now() == behind, $"after closing the keyboard is on {Now()?.GetType().Name ?? "nothing"}");
        });
    }
}
