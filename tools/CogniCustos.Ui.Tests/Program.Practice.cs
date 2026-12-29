using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 47, 3-1: practising weak pages. The demo's round has a gap (cohesion), a multiple-choice question and a gap with a number (5).</summary>
internal static partial class Program
{
    private static void PracticeTests()
    {
        static void Click(ShellWindow w, Control control)
        {
            control.BringIntoView();
            Settle(w);
            var at = CenterIn(control, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Settle(w);
        }

        static void Press(ShellWindow w, PhysicalKey key)
        {
            w.KeyPressQwerty(key, RawInputModifiers.None);
            w.KeyReleaseQwerty(key, RawInputModifiers.None);
            Settle(w);
        }

        // one round of the demo with these three answers; the second is the option with this text
        static void Round(PracticeViewModel practice, string first, string second, string third)
        {
            foreach (var given in new[] { first, second, third })
            {
                if (practice.IsChoice)
                {
                    if (practice.Options.FirstOrDefault(o => o.Text == given) is { } option) option.IsPicked = true;
                }
                else practice.Given = given;
                practice.ShowAnswerCommand.Execute(null);
                practice.NextCommand.Execute(null);
            }
        }

        // a shell over a data source the test can read
        static void Over(Action<ShellViewModel, ShellWindow, DemoShellDataSource> body)
        {
            var source = new DemoShellDataSource();
            PracticeViewModel.Offered = true; // the buttons read it when the window is made
            var vm = new ShellViewModel(source);
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            Pump();
            try { body(vm, w, source); }
            finally { w.Close(); PracticeViewModel.Offered = false; }
        }

        Test("practice_is_not_offered_to_a_student", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Settle(w);
            Check(vm.Study.HotPages.Count > 0 && Find<Border>(w, "StudyMapCard").IsEffectivelyVisible, "the study page is not the one with the buttons");
            var seen = w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible
                && (b.Name?.Contains("Practise", StringComparison.Ordinal) == true || (b.Content as string)?.Contains("ractise", StringComparison.Ordinal) == true)).Select(b => b.Name).ToList();
            Check(seen.Count == 0, "still offered: " + string.Join(", ", seen));
        });

        Test("practice_a_round_from_the_weak_pages_with_the_keyboard", (_, _) => Over((vm, w, source) =>
        {
            vm.Navigate(NavPage.Study);
            Settle(w);
            var practice = vm.Study.Practice;
            var weak = vm.Study.HotPages.Where(p => p.Count >= StudyViewModel.HotFrom).Select(p => p.Page).ToList();
            Check(weak.Count > 0, "the demo has no page asked about twice");
            Click(w, Find<Button>(w, "StudyMapPractise"));
            Check(practice.IsOpen && practice.IsChoosing && Find<PracticeView>(w, "Practice").IsEffectivelyVisible && !Find<Border>(w, "StudyDocsCard").IsEffectivelyVisible,
                "「Practise weak pages」 did not open the practice in place of the documents");
            Check(practice.PickWeak && weak.All(p => practice.WeakText.Contains(p.ToString(), StringComparison.Ordinal)), $"the weak pages are not the choice made: {practice.WeakText}");

            Click(w, Find<Button>(w, "PracticeStart"));
            var gap = Find<TextBox>(w, "PracticeGiven");
            Check(practice.IsAsking && practice.IsFillIn && practice.Question.Contains("____", StringComparison.Ordinal) && !practice.Question.Contains("ohesion", StringComparison.Ordinal),
                $"the first question: {practice.Question}");
            Check(gap.IsFocused, "the cursor is not in the gap");
            Check(!Find<StackPanel>(w, "PracticeResult").IsEffectivelyVisible && practice.Quote.Length == 0 && practice.AnswerText.Length == 0, "the answer is on the page before it is asked for");
            w.KeyTextInput("cohesion");
            Settle(w);
            Press(w, PhysicalKey.Enter);
            Check(practice.IsAnswered && practice.IsRight && practice.Verdict == "Right", $"Enter did not show the result: {practice.Verdict}");
            Check(practice.AnswerText.EndsWith("Cohesion", StringComparison.Ordinal) && practice.Quote.StartsWith("Cohesion refers", StringComparison.Ordinal), "the answer and its sentence are not shown");
            Check(practice.OpenPageText == $"Go to page {weak[0]}" && Find<Button>(w, "PracticeOpenPage").IsEffectivelyVisible, $"no way to the page: {practice.OpenPageText}");
            Check(gap.IsReadOnly && !practice.CanCallRight, "a right answer can still be changed, or be called right");
            Check(Find<Button>(w, "PracticeNext").IsFocused, "the keyboard is not on 「Next question」");
            Press(w, PhysicalKey.Enter);

            // multiple choice: four options, no answer marked until it is shown
            Check(practice.IsAsking && practice.IsChoice && practice.Options.Count == 4 && practice.ByModel && practice.Options.All(o => !o.IsAnswer && !o.IsPicked), "the second question");
            var options = Find<ItemsControl>(w, "PracticeOptions").GetVisualDescendants().OfType<RadioButton>().ToList();
            Check(options.Count == 4 && options[0].IsFocused, "the keyboard is not on the first option");
            Click(w, options[0]);
            Click(w, options[3]);
            Check(practice.Options.Count(o => o.IsPicked) == 1 && practice.Options[3].IsPicked, "two options are picked at once");
            Click(w, Find<Button>(w, "PracticeShowAnswer"));
            Check(practice.IsRight && practice.Options.Single(o => o.IsAnswer) == practice.Options[3], "the right option is not marked");
            Click(w, options[1]);
            Check(practice.Options[3].IsPicked && !practice.Options[1].IsPicked, "the choice can be changed after the answer is shown");
            practice.Options[1].IsPicked = true; // a screen reader selects without the mouse or the keyboard
            Check(practice.Options[3].IsPicked && !practice.Options[1].IsPicked, "the choice can be changed after the answer is shown, past the page");
            Click(w, Find<Button>(w, "PracticeNext"));

            // wrong, and the student says it was right
            w.KeyTextInput("7");
            Settle(w);
            Click(w, Find<Button>(w, "PracticeShowAnswer"));
            Check(practice.IsWrong && practice.Verdict == "Wrong" && practice.CanCallRight, $"a wrong answer: {practice.Verdict}");
            Click(w, Find<Button>(w, "PracticeOwnCall"));
            Check(practice.IsRight && practice.Verdict == Localizer.Get("Practice.Verdict.Own") && practice.OwnCallText == "Count it as wrong", "「Count it as right」 did nothing");
            Click(w, Find<Button>(w, "PracticeOwnCall"));
            Check(practice.IsWrong, "it cannot be taken back");
            Check(practice.NextText == Localizer.Get("Practice.Finish"), "the last question does not say so");
            Click(w, Find<Button>(w, "PracticeNext"));
            PumpUntil(() => practice.Results.Count > 0, "the numbers of the round");
            Check(practice.IsDone && practice.DoneText == "This round: 2 of 3 right" && !practice.ShowNotSame, practice.DoneText);
            Check(practice.Results.All(r => r.Rounds.StartsWith("Round 1: ", StringComparison.Ordinal) && !r.HasOwn), "the first round's lines: " + string.Join(" / ", practice.Results.Select(r => r.Rounds)));

            // the wrong one goes to the review sheet, once, with the page's sentence
            var before = vm.Study.Review.Count;
            var add = Find<Button>(w, "PracticeToReview");
            Check(add.IsEffectivelyVisible && practice.ReviewText == "Add the 1 wrong answer to the review sheet", practice.ReviewText);
            Click(w, add);
            Click(w, add);
            Check(vm.Study.Review.Count == before + 1 && !add.IsEffectivelyEnabled && practice.ReviewText == Localizer.Get("Practice.Review.Added"), "it was added twice, or not at all");
            Check(source.ReviewItems().Any(i => i.Question.Contains("____", StringComparison.Ordinal) && i.KeyPoint.Contains("5 stages", StringComparison.Ordinal)), "the point does not hold the question and the page's sentence");

            // a second round on the same pages: both rounds side by side
            Click(w, Find<Button>(w, "PracticeAgain"));
            Round(practice, "cohesion", "Coupling", "5");
            PumpUntil(() => practice.Results.Any(r => r.Rounds.Contains("Round 2: ", StringComparison.Ordinal)), "the second round's numbers");
            Settle(w);
            Check(practice.DoneText == "This round: 3 of 3 right" && practice.ShowNotSame && !practice.HasWrong, practice.DoneText);
            Check(practice.Results.All(r => r.Rounds.StartsWith("Round 1: ", StringComparison.Ordinal)), "the first round is gone from the lines");

            Click(w, Find<Button>(w, "PracticeBack"));
            Check(!practice.IsOpen && Find<Border>(w, "StudyDocsCard").IsEffectivelyVisible, "no way back to the documents");
            Click(w, Find<Button>(w, "StudyMapPractise"));
            PumpUntil(() => practice.HasEarlier, "what was practised before");
            Check(practice.Earlier.All(r => r.Rounds.Contains("Round 2: ", StringComparison.Ordinal)), "the earlier rounds are not listed when it is opened again");
        }));

        Test("practice_a_bad_question_does_not_count_and_a_blank_one_is_wrong", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "practice-wrong");
            Settle(w);
            var practice = vm.Study.Practice;
            Check(practice.IsWrong && practice.Verdict == "Wrong", practice.Verdict);
            Click(w, Find<Button>(w, "PracticeBad"));
            Check(practice.Verdict == Localizer.Get("Practice.Verdict.Bad") && !practice.IsRight && !practice.IsWrong && !practice.CanCallRight, $"marked as a bad question: {practice.Verdict}");
            practice.NextCommand.Execute(null);
            practice.ShowAnswerCommand.Execute(null); // nothing picked
            Check(practice.IsWrong && practice.Verdict == Localizer.Get("Practice.Verdict.Blank") && !practice.CanCallRight, $"nothing picked: {practice.Verdict}");
            practice.NextCommand.Execute(null);
            practice.ShowAnswerCommand.Execute(null); // nothing typed
            Check(practice.Verdict == Localizer.Get("Practice.Verdict.Blank") && !practice.CanCallRight, "nothing typed can be called right");
            practice.NextCommand.Execute(null);
            PumpUntil(() => practice.Results.Count > 0, "the numbers of the round");
            Check(practice.DoneText == "This round: 0 of 2 right" && practice.ReviewText.Contains(" 2 ", StringComparison.Ordinal), $"{practice.DoneText}; {practice.ReviewText}");
        });

        Test("practice_can_be_stopped_after_any_question", (_, _) => Over((vm, w, source) =>
        {
            ShellScenarios.Apply(vm, "practice-gap");
            Settle(w);
            var practice = vm.Study.Practice;
            Click(w, Find<Button>(w, "PracticeStop"));
            Check(practice.IsChoosing && source.PracticeResults(practice.Path).Count == 0, "stopping before the first answer made a round");
            practice.StartCommand.Execute(null);
            practice.Given = "cohesion";
            practice.ShowAnswerCommand.Execute(null);
            Settle(w);
            Click(w, Find<Button>(w, "PracticeStop"));
            PumpUntil(() => practice.Results.Count > 0, "the numbers of a stopped round");
            Check(practice.IsDone && practice.DoneText == "This round: 1 of 1 right", $"a stopped round: {practice.DoneText}");
            Click(w, Find<Button>(w, "PracticeOtherPages"));
            Check(practice.IsChoosing, "「Other pages」 does not go back to the choice");
        }));

        Test("practice_time_stops_at_five_minutes_and_with_the_answer", (_, _) => Over((vm, _, source) =>
        {
            ShellScenarios.Apply(vm, "practice-gap");
            var practice = vm.Study.Practice;
            practice.Pass(1000);
            practice.ShowAnswerCommand.Execute(null);
            practice.Pass(1000);
            practice.StopCommand.Execute(null);
            Check(source.PracticeResults(practice.Path) is [{ Rounds: [{ Seconds: PracticeViewModel.MaxSeconds }] }], "one question counted other than five minutes");
        }));

        Test("practice_pages_can_be_typed", (vm, w) =>
        {
            foreach (var (text, want) in new (string, string?)[]
                     {
                         ("3", "3"), ("3, 5-7", "3,5,6,7"), ("3，5－7", "3,5,6,7"), ("3、5～6", "3,5,6"), ("7 3", "7,3"), ("5 - 7", "5,6,7"), ("3,3", "3"), ("24", "24"),
                         ("", null), ("0", null), ("25", null), ("7-5", null), ("3-", null), ("page 3", null), ("3,,5", "3,5"), ("20-30", null),
                     })
            {
                var got = PracticeViewModel.ReadPages(text, 24) is { } pages ? string.Join(",", pages) : null;
                Check(got == want, $"\"{text}\" was read as {got ?? "nothing"}, not {want ?? "nothing"}");
            }

            ShellScenarios.Apply(vm, "practice");
            Settle(w);
            var practice = vm.Study.Practice;
            var own = Find<RadioButton>(w, "PracticePickOwn");
            Check(!Find<TextBox>(w, "PracticeOwnPages").IsEffectivelyVisible, "the box is there before it is wanted");
            Click(w, own);
            Check(practice.PickOwn && !practice.PickWeak && Find<TextBox>(w, "PracticeOwnPages").IsEffectivelyVisible, "「Pages I choose」 has no box");
            practice.OwnPages = "99";
            Click(w, Find<Button>(w, "PracticeStart"));
            Check(practice.IsChoosing && practice.Message.Contains(" 24", StringComparison.Ordinal), $"a page the document does not have: {practice.Message}");
            practice.OwnPages = "9";
            Check(!practice.HasMessage, "the sentence stays while the student puts it right");
            Click(w, Find<Button>(w, "PracticeStart"));
            Check(practice.IsAsking && practice.CountText.EndsWith("page 9", StringComparison.Ordinal), practice.CountText);
        });

        Test("practice_one_page_starts_at_once_and_its_page_opens_in_the_reader", (_, _) => Over((vm, w, _) =>
        {
            vm.Navigate(NavPage.Study);
            Settle(w);
            var hot = vm.Study.HotPages[0];
            var button = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StudyPractisePage");
            Check(Avalonia.Automation.AutomationProperties.GetName(button) == $"Practise page {hot.Page}", "a screen reader does not hear which page");
            Click(w, button);
            var practice = vm.Study.Practice;
            Check(practice.IsAsking && practice.CountText == $"Question 1 of 3 · from page {hot.Page}", $"the page's own button: {practice.CountText}");
            practice.Given = "x";
            practice.ShowAnswerCommand.Execute(null);
            Settle(w);
            Click(w, Find<Button>(w, "PracticeOpenPage"));
            PumpUntil(() => vm.Reader.IsOpen, "the reader");
            Check(vm.Reader.CurrentPage == hot.Page, $"the reader opened on page {vm.Reader.CurrentPage}");
            vm.Navigate(NavPage.Study);
            Settle(w);
            Check(practice.IsAnswered && Find<Button>(w, "PracticeNext").IsEffectivelyVisible, "the round is not where it was after the reader");
        }));

        Test("practice_keeps_question_and_answer_when_the_language_changes", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "practice-gap");
            var practice = vm.Study.Practice;
            practice.Given = "cohes";
            var question = practice.Question;
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Settle(w);
            Check(practice.IsAsking && practice.Question == question && practice.Given == "cohes" && Find<TextBox>(w, "PracticeGiven").Text == "cohes", "changing the language lost what was typed");
            Check(practice.CountText.StartsWith("第 1 题", StringComparison.Ordinal) && practice.Title.StartsWith("练习", StringComparison.Ordinal), $"{practice.CountText} / {practice.Title}");
        });

        foreach (var (width, height) in new[] { (884, 510), (1280, 720) })
            Test($"practice_fits_the_window_{width}x{height}", (vm, w) =>
            {
                foreach (var state in new[] { "practice", "practice-wrong", "practice-choice", "practice-done" })
                foreach (var name in new[] { state, state + "-zh" })
                {
                    if (name == state) vm.SetLanguageCommand.Execute(Localizer.English);
                    ShellScenarios.Apply(vm, name);
                    Settle(w);
                    var card = Rect(Find<Border>(w, "PracticeCard"), w);
                    Check(card.Right <= width && card.Bottom <= height, $"{name}: the card goes past the window ({card})");
                    var view = Find<PracticeView>(w, "Practice");
                    foreach (var button in view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name?.StartsWith("Practice", StringComparison.Ordinal) == true && b is not RadioButton))
                    {
                        button.BringIntoView();
                        Settle(w);
                        var at = Rect(button, w);
                        Check(at.X >= card.X - 1 && at.Right <= card.Right + 1 && at.Bottom <= height && at.Height >= 28, $"{name}: {button.Name} cannot be reached ({at})");
                    }

                    vm.Study.Practice.CloseCommand.Execute(null);
                }
            }, width, height);

        Test("practice_goes_with_its_document", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "practice");
            var row = vm.Study.Selected!;
            row.ForgetCommand.Execute(null);
            row.ForgetCommand.Execute(null);
            Settle(w);
            Check(vm.Study.Documents.All(d => d.Path != row.Path) && !vm.Study.Practice.IsOpen, "the practice of a removed document is still open");
        });
    }
}
