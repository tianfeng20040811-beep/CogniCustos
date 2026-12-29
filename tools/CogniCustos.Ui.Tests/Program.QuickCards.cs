using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 47, 3-3: quick cards. The demo's document gives four words and one pair.</summary>
internal static partial class Program
{
    /// <summary>A document whose words come only when the test lets them, one card at a time.</summary>
    private sealed class SlowCards(int count, string? failAt = null) : IQuickCardPlan
    {
        public readonly SemaphoreSlim Gate = new(0);

        public IReadOnlyList<QuickCardWord> Words { get; } = Enumerable.Range(0, count).Select(i => new QuickCardWord(i, "word " + i, i + 1, 0, $"Word {i} is a word.", false, true)).ToList();
        public int UnreadPages => 2;
        public QuickCardWord? Find(string term) => null;
        public QuickCardWord? Compare(string term, string other) => null;

        public async Task<(QuickCardInfo? Card, string? Failure)> MakeAsync(int key, CancellationToken ct)
        {
            await Gate.WaitAsync(ct);
            return failAt == Words[key].Front ? (null, "the disk is full")
                : (new QuickCardInfo(key + 1, "L", Words[key].Front, key + 1, false, "a line", Words[key].Quote, "", null, 0, "", "new", false, true), null);
        }
    }

    private static void QuickCardTests()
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

        static T In<T>(Control row, string name) where T : Control => row.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

        static List<Control> Rows(ShellWindow w) => Find<ItemsControl>(w, "CardsRows").GetRealizedContainers().ToList();

        Test("quick_cards_from_the_document_row_to_the_list", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Settle(w);
            Click(w, w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StudyCards"));
            var cards = vm.Study.Cards;
            Check(cards.IsOpen && cards.IsChoosing && Find<QuickCardsView>(w, "QuickCards").IsEffectivelyVisible && !Find<Border>(w, "StudyDocsCard").IsEffectivelyVisible,
                "a document without cards does not show its words");
            // the words of the textbook are ticked, the program's guesses are not; each has its sentence under it
            Check(cards.Words.Count == 5 && cards.Words.Select(x => x.IsPicked).SequenceEqual([true, true, false, false, false]) && cards.MakeText == "Make 2 cards", $"{cards.Words.Count} words, {cards.MakeText}");
            var boxes = Find<ItemsControl>(w, "CardsWords").GetVisualDescendants().OfType<CheckBox>().ToList();
            Check(boxes.Select((b, i) => In<TextBlock>(b, "CardsWordQuote") is { IsEffectivelyVisible: true, Bounds.Height: > 10 } t && t.Text == cards.Words[i].Quote).All(x => x), "a word without its sentence");
            Click(w, boxes[0]);
            Click(w, boxes[1]);
            Check(cards.MakeText == "Tick the words you want first" && !Find<Button>(w, "CardsMake").IsEffectivelyEnabled, $"nothing ticked: {cards.MakeText}");
            foreach (var box in boxes) Click(w, box);
            Check(cards.MakeText == "Make 5 cards", $"all ticked: {cards.MakeText}");
            Click(w, boxes[3]);
            Check(!cards.Words[3].IsPicked && cards.MakeText == "Make 4 cards", $"a word cannot be left out: {cards.MakeText}");

            // a word without a sentence is refused, and says so; two words make a pair
            Find<TextBox>(w, "CardsOwn").Text = "polymorphism";
            Click(w, Find<Button>(w, "CardsAdd"));
            Check(cards.Words.Count == 5 && cards.Message.Contains("polymorphism", StringComparison.Ordinal) && Find<TextBox>(w, "CardsOwn").Text == "polymorphism", $"a word that is not there: {cards.Message}");
            Find<TextBox>(w, "CardsOwn").Text = "use case";
            Find<TextBox>(w, "CardsOther").Text = "coupling";
            Find<TextBox>(w, "CardsOther").Focus();
            w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Settle(w);
            Check(cards.Words[0].Front == "Use case vs Coupling" && cards.Words[0].IsPicked && !cards.HasMessage && Find<TextBox>(w, "CardsOwn").Text is null or "", $"the pair: {cards.Words[0].Front}, {cards.Message}");

            Click(w, Find<Button>(w, "CardsMake"));
            Check(cards.IsList && !cards.IsMaking && cards.Rows.Count == 5 && cards.Summary == "5 cards", $"{cards.Rows.Count} cards, {cards.Summary}");
            Check(cards.Rows.Select(r => r.Card.Page).SequenceEqual(cards.Rows.Select(r => r.Card.Page).Order()), "not in the order of the pages");
            Check(cards.Rows.All(r => r.PageText.StartsWith("page", StringComparison.Ordinal)), "a card without its page");
            Check(cards.Rows.First(r => r.Front == "Use case vs Coupling").LineText == Localizer.Get("Cards.OpenBoth"), "a comparison without a line says nothing");

            Click(w, Find<Button>(w, "CardsMore"));
            Check(cards.IsChoosing && cards.Words.Count(x => !x.CanPick) == 4 && cards.PickedCount == 0 && cards.MakeText == "Tick the words you want first", $"words with a card can be picked again: {cards.MakeText}");
            Click(w, Find<Button>(w, "CardsToList"));
            Click(w, Find<Button>(w, "CardsBack"));
            Check(!cards.IsOpen && Find<Border>(w, "StudyDocsCard").IsEffectivelyVisible, "no way back");
            Click(w, w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StudyCards"));
            Check(cards.IsList && cards.Rows.Count == 5, "a document with cards does not open on them");
        });

        Test("quick_cards_what_is_behind_a_card", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "cards");
            Settle(w);
            var cards = vm.Study.Cards;
            var row = Rows(w)[0];
            Check(!In<StackPanel>(row, "CardBack").IsEffectivelyVisible, "the card is open before it is clicked");
            Click(w, In<Button>(row, "CardRow"));
            Check(In<SelectableTextBlock>(row, "CardQuote") is { IsEffectivelyVisible: true, Text: { Length: > 0 } quote } && quote == cards.Rows[0].Card.Quote, "the sentence is not there");
            Check(cards.Rows[0].StateText == "written by AI" && cards.Rows[0].HintHeading.Contains("AI", StringComparison.Ordinal), $"it does not say who wrote it: {cards.Rows[0].StateText}");

            Click(w, In<Button>(row, "CardEdit"));
            In<TextBox>(row, "CardLineBox").Text = "";
            Settle(w);
            Check(!In<Button>(row, "CardSave").IsEffectivelyEnabled, "an empty line can be saved");
            In<TextBox>(row, "CardLineBox").Text = "my own words";
            Settle(w);
            Click(w, In<Button>(row, "CardSave"));
            Check(cards.Rows[0] is { LineText: "my own words", StateText: "changed by you", IsEditing: false } && !cards.Rows[0].HintHeading.Contains("AI", StringComparison.Ordinal),
                $"after a change: {cards.Rows[0].LineText}, {cards.Rows[0].StateText}");

            var before = vm.Study.Review.Count;
            Click(w, In<Button>(row, "CardToReview"));
            Check(vm.Study.Review.Count == before + 1 && cards.Rows[0].IsReviewed && !In<Button>(row, "CardToReview").IsEffectivelyEnabled, "not on the review sheet, or twice");
            Check(vm.Study.Review.BuildExport(new DateTime(2026, 12, 24)).Contains("Quick cards: ", StringComparison.Ordinal)
                  && cards.BuildExport().Split("From the document: ").Length == cards.Rows.Count + 1, "the export has no cards, or a card without its sentence");

            var (count, front) = (cards.Rows.Count, cards.Rows[0].Front);
            Click(w, In<Button>(row, "CardDelete"));
            Check(cards.Rows.Count == count && cards.Rows[0].DeleteText == "Click again to delete", "one click deletes it");
            Click(w, In<Button>(row, "CardDelete"));
            Check(cards.Rows.Count == count - 1 && cards.Rows.All(r => r.Front != front), "it is still there");

            var page = cards.Rows[0].Card.Page;
            Click(w, In<Button>(Rows(w)[0], "CardRow"));
            Click(w, In<Button>(Rows(w)[0], "CardGo"));
            PumpUntil(() => vm.Reader.IsOpen, "the reader");
            Check(vm.Reader.CurrentPage == page, $"the reader opened on page {vm.Reader.CurrentPage}, not {page}");
        });

        Test("quick_cards_covered_one_by_one_and_the_ones_to_look_at_again_come_first", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "cards");
            Settle(w);
            var cards = vm.Study.Cards;
            Click(w, Find<Button>(w, "CardsTest"));
            Check(cards.IsCovered && Find<TextBlock>(w, "CardsTestFront").Text == cards.Rows[0].Front && !Find<StackPanel>(w, "CardsUncovered").IsEffectivelyVisible && cards.TestLine.Length == 0,
                "the line is on screen before it is asked for");
            Check(Find<Button>(w, "CardsShowLine").IsFocused, "the keyboard is not on 「Show the key point」");
            for (var i = 0; i < 5; i++)
            {
                Check(cards.TestCount == $"Card {i + 1} of 5", cards.TestCount);
                Click(w, Find<Button>(w, "CardsShowLine"));
                Check(cards.TestLine.Length > 0 && Find<SelectableTextBlock>(w, "CardsTestQuote").IsEffectivelyVisible, "no line, or no sentence");
                if (i == 0) Check(Find<Button>(w, "CardsAgain").IsFocused, "the keyboard is not on 「Look again」");
                Click(w, Find<Button>(w, i == 3 ? "CardsAgain" : "CardsKnown"));
            }

            Check(cards.IsTested && cards.TestedText == "4 known, 1 to look at again", cards.TestedText);
            var again = cards.Rows.Single(r => r.Card.State == "again").Front;
            Click(w, Find<Button>(w, "CardsTestAgain"));
            Check(cards.IsCovered && cards.TestFront == again, $"「{again}」 does not come first but 「{cards.TestFront}」");
            Click(w, Find<Button>(w, "CardsTestStop"));
            Check(cards.IsList && cards.Summary == "5 cards · 1 to look at again", cards.Summary);
        });

        Test("quick_cards_every_line_stays_on_one_line_884x510", (_, _) =>
        {
            foreach (var state in new[] { "cards", "cards-zh" })
            {
                var vm = new ShellViewModel(new DemoShellDataSource());
                var w = new ShellWindow(vm) { Width = 884, Height = 510 };
                w.Show();
                try
                {
                    ShellScenarios.Apply(vm, state);
                    Settle(w);
                    // the longest a line can be: 60 letters, 24 characters
                    var row = vm.Study.Cards.Rows[0];
                    row.EditCommand.Execute(null);
                    row.Line = state == "cards" ? "a sequence of actions that gives one actor a result of value" : "一个模块内部各部分联系的紧密程度和不同模块之间的";
                    row.SaveCommand.Execute(null);
                    Settle(w);
                    foreach (var line in Rows(w).Select(r => In<TextBlock>(r, "CardLine")))
                        Check(line.TextLayout.TextLines.Count == 1 && !line.TextLayout.TextLines[0].HasCollapsed && line.TextLayout.Width <= line.Bounds.Width + 0.5,
                            $"{state}: \"{line.Text}\" needs {line.TextLayout.Width:F0}, has {line.Bounds.Width:F0}");
                }
                finally { w.Close(); }
            }
        });

        Test("quick_cards_making_can_be_stopped_and_a_failure_keeps_what_is_done", (_, _) =>
        {
            var source = new RecordingSource();
            source.StudyDocs.Add(new StudyDocument(@"C:\made-up\L4.pdf", "L4", 40, 1, DateTime.Now, 0));
            var vm = new ShellViewModel(source);
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            try { Body(); }
            finally { w.Close(); }

            void Body()
            {
            vm.Navigate(NavPage.Study);
            Settle(w);
            var plan = new SlowCards(4);
            source.CardPlan = plan;
            var cards = vm.Study.Cards;
            vm.Study.CardsSelectedCommand.Execute(null);
            Settle(w);
            Check(cards.HasWordsNote && cards.WordsNote.StartsWith("2 pages are pictures", StringComparison.Ordinal), $"pictures nobody read: {cards.WordsNote}");
            Click(w, Find<Button>(w, "CardsMake"));
            Check(cards is { IsMaking: true, MakingText: "Making card 1 of 4" } && Find<Button>(w, "CardsStop").IsEffectivelyVisible, cards.MakingText);
            plan.Gate.Release(2);
            PumpUntil(() => cards.Rows.Count == 2, "two cards");
            Check(cards.MakingText == "Making card 3 of 4" && !Find<Button>(w, "CardsTest").IsEffectivelyEnabled, cards.MakingText);
            Click(w, Find<Button>(w, "CardsStop"));
            Check(!cards.IsMaking && cards.Rows.Count == 2 && !cards.HasMessage && Find<Button>(w, "CardsTest").IsEffectivelyEnabled, "stopping lost the cards, or goes on");

            plan = new SlowCards(3, "word 1");
            source.CardPlan = plan;
            Click(w, Find<Button>(w, "CardsMore"));
            Click(w, Find<Button>(w, "CardsMake"));
            plan.Gate.Release(3);
            PumpUntil(() => !cards.IsMaking, "the end");
            Check(cards.Message == "Not all cards were made: the disk is full", $"the failure: {cards.Message}");

            // too many ticked: the button says how many are allowed instead of making them
            source.CardPlan = new SlowCards(34);
            Click(w, Find<Button>(w, "CardsMore"));
            Check(cards.PickedCount == QuickCardsViewModel.MaxCards && Find<Button>(w, "CardsMake").IsEffectivelyEnabled, $"{cards.PickedCount} of 34 ticked");
            cards.Words[33].IsPicked = true;
            Settle(w);
            Check(cards.MakeText == "30 at a time at most" && !Find<Button>(w, "CardsMake").IsEffectivelyEnabled, cards.MakeText);
            }
        });

        Test("quick_cards_keep_their_place_when_the_language_changes_and_go_with_the_document", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "cards-shown");
            var cards = vm.Study.Cards;
            var front = cards.TestFront;
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Settle(w);
            Check(cards.IsUncovered && cards.TestFront == front && cards.TestCount == "第 1 张，共 5 张", $"changing the language: {cards.TestCount}");
            vm.Study.ShowReviewCommand.Execute(null);
            Settle(w);
            Check(!Find<QuickCardsView>(w, "QuickCards").IsEffectivelyVisible, "the cards lie over the review sheet");
            vm.Study.ShowDocumentsCommand.Execute(null);
            Settle(w);
            Check(cards.IsUncovered && Find<QuickCardsView>(w, "QuickCards").IsEffectivelyVisible, "the test is not where it was");
            var row = vm.Study.Documents.First(d => d.Path == cards.Path);
            row.PractiseCommand.Execute(null);
            Settle(w);
            Check(!cards.IsOpen && vm.Study.Practice.IsOpen, "practice and cards are open at the same time");
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>The words the next document gives (design 47, 3-3).</summary>
    public IQuickCardPlan? CardPlan { get; set; }

    public Task<(IQuickCardPlan? Plan, string? Failure)> QuickCardWordsAsync(string path, string title, CancellationToken ct) => Task.FromResult((CardPlan, (string?)null));
}
