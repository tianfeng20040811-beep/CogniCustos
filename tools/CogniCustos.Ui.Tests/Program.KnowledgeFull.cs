using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 06 (8.2, F7): the chosen material's passages, show more, the keyword search, marked words, the picked page.</summary>
internal static partial class Program
{
    private static void KnowledgeFullTests()
    {
        Test("knowledge_preview_shows_the_passages_page_by_page_and_more", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var portal = vm.Study.Knowledge.Rows.First(r => r.Info.Passages == 36);   // the 18-page slides, 36 passages
            portal.SelectCommand.Execute(null);
            Pump();
            var k = vm.Study.Knowledge;
            var shown = k.Preview.Sum(p => p.Passages.Count);
            Check(shown == 36 && !k.HasMore, $"the first load shows {shown} of 36");
            Check(k.PreviewFrom == string.Format(Localizer.Get("Knowledge.Preview.MissingFile"), portal.Info.Path), $"from: {k.PreviewFrom}");
            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgePreviewCard");
            Check(card.IsEffectivelyVisible && k.Preview.All(p => p.HasPage) && k.Preview.First().PageText == string.Format(Localizer.Get("Knowledge.Preview.Page"), 1),
                "the preview is not grouped by page");

            // a material with fewer than 40 passages has nothing more
            vm.Study.Knowledge.Rows.First(r => r.Info.Passages == 9).SelectCommand.Execute(null);
            Pump();
            Check(k.Preview.Sum(p => p.Passages.Count) == 9 && !k.HasMore, "a short material still offers more");
        });

        Test("knowledge_search_marks_the_words_and_opens_the_page", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            vm.Study.ShowKnowledgeCommand.Execute(null);
            Pump();
            var k = vm.Study.Knowledge;
            k.Query = "用例";
            PumpUntil(() => k.Results.Count > 0, "the search to answer");
            Check(w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgeResultsCard").IsEffectivelyVisible
                  && !w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgeListCard").IsEffectivelyVisible,
                "the results do not take the list's place");
            // 12-24: another interface language: the results on screen are read again, not left in the old one
            var (was, before) = (Localizer.Current, k.Results[0]);
            try
            {
                vm.ApplyLanguage(was.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US");
                PumpUntil(() => k.Results.Count > 0 && !ReferenceEquals(k.Results[0], before), "the results in the new language");
            }
            finally
            {
                vm.ApplyLanguage(was);
                PumpUntil(() => k.Results.Count > 0, "the results again");
            }

            Check(k.ResultsTitle == string.Format(Localizer.Get("Knowledge.Search.Count"), k.Results.Count), $"title: {k.ResultsTitle}");
            var first = k.Results.First(r => r.Row.Page is not null);
            Check(first.Heading.Contains(string.Format(Localizer.Get("Knowledge.Preview.Page"), first.Row.Page)), $"heading: {first.Heading}");
            first.PickCommand.Execute(null);
            Pump();
            Check(k.OnlyOnePage && k.Preview.All(p => p.Page == first.Row.Page) && k.Preview.SelectMany(p => p.Passages).Count(p => p.Highlight) == 1,
                "the picked result did not show its page with its passage marked");
            k.ShowAllCommand.Execute(null);
            Check(!k.OnlyOnePage, "show all did not show all");

            // nothing found: one sentence and "ask the assistant"
            k.Query = "量子力学";
            PumpUntil(() => k.NoResults, "the empty search");
            Check(k.NoResultsText == string.Format(Localizer.Get("Knowledge.Search.None"), "量子力学"), "the empty search is not worded");
            k.ClearSearchCommand.Execute(null);
            Check(!k.IsSearching && k.Query.Length == 0, "clear did not clear");
        });

        Test("highlight_marks_every_match_and_merges_neighbours", (_, _) =>
        {
            var pieces = HighlightText.Split("Usecase diagrams show a use case", ["use", "case"]);
            var marked = pieces.Where(p => p.Marked).Select(p => p.Text).ToList();
            Check(marked.SequenceEqual(["Usecase", "use", "case"]) && string.Concat(pieces.Select(p => p.Text)) == "Usecase diagrams show a use case",
                $"marked: {string.Join("|", marked)}");
        });
    }
}

/// <summary>Design 07 (8.2, F12 interface part): a pending entry from a picture shows the 图片 tag and where its date came from.</summary>
internal static partial class Program
{
    private static void ImageCardTests()
    {
        Test("picture_card_shows_its_tag_and_the_date_basis_and_says_when_edited", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            try
            {
                source.DemoImageStaged = true;
                shell.ReloadBoards();
                shell.Navigate(NavPage.Inbox);
                Pump();
                var entry = shell.Inbox.First(e => e.IsImage);
                Check(entry.TagIsCalm && entry.Tag == Localizer.Get("Inbox.Tag.Image"), "the picture card has no calm 图片 tag");
                Check(entry.Cautions.Count == 2 && entry.Cautions[0].StartsWith(string.Format(Localizer.Get("Inbox.Caution.Today"), Localizer.Get("Demo.Image.Words"), "", "")[..8], StringComparison.Ordinal)
                      && entry.Cautions[1] == Localizer.Get("Inbox.Caution.EndAssumed"), $"cautions: {string.Join(" | ", entry.Cautions)}");
                var shown = window.GetVisualDescendants().OfType<ItemsControl>().Where(c => c.Name == "CardCautions" && c.IsEffectivelyVisible).ToList();
                Check(shown.Count >= 1, "the caution lines are not on the card");
                source.DemoImageEdited = true;
                shell.ReloadBoards();
                Pump();
                Check(shell.Inbox.First(e => e.IsImage).Cautions.SequenceEqual([Localizer.Get("Inbox.Caution.Edited")]), "an edited entry still shows its old basis");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        // design 40, R11 (C03): a card whose end was said on the next day says so among its caution lines, in both languages;
        // a card without one, or one the student changed, does not
        Test("picture_card_says_the_end_said_on_the_next_day", (vm, _) =>
        {
            var day = new DateTime(2026, 12, 12);
            var origin = new CardOrigin("10pm-2", "said", day, day, "22:00", false, false, false, false, false) { EndNextDay = "02:00" };
            foreach (var (language, want) in new[]
                     {
                         (Localizer.English, "You said until 02:00 the next day; one entry covers one day, so it ends at 23:59."),
                         (Localizer.Chinese, "原话到第二天 02:00；日历一天一条，先记到 23:59。"),
                     })
            {
                vm.SetLanguageCommand.Execute(language);
                Pump();
                var lines = ImageCautions.Of(origin);
                Check(lines.Count == 2 && lines[1] == want, $"{language} cautions: {string.Join(" | ", lines)}");
                Check(!ImageCautions.Of(origin with { EndNextDay = null }).Any(l => l.Contains("23:59", StringComparison.Ordinal)), $"{language}: a card without a next day says 23:59");
                Check(ImageCautions.Of(origin with { Edited = true }).SequenceEqual([Localizer.Get("Inbox.Caution.Edited")]), $"{language}: a changed card still says the next day");
            }
        });

        // C06 ruling 4 (Fable 12-17): 都加 takes a 1:00 to 6:59 with no am or pm as afternoon; the card says so in both languages,
        // and a clock taken as it was written still says "literally"
        Test("picture_card_says_a_clock_taken_as_afternoon", (vm, _) =>
        {
            var day = new DateTime(2026, 12, 15);
            var origin = new CardOrigin("Tue 15 Dec 2026", "written", day, day, "15:00", false, false, false, true, false);
            foreach (var (language, want, literal) in new[]
                     {
                         (Localizer.English, "The picture says \"Tue 15 Dec 2026\" without am or pm; it is taken as afternoon, 15:00. Check it.", "taken literally as 03:00"),
                         (Localizer.Chinese, "图里写的是「Tue 15 Dec 2026」，没写上午还是下午，按下午记成 15:00，请核对。", "照字面记成 03:00"),
                     })
            {
                vm.SetLanguageCommand.Execute(language);
                Pump();
                var lines = ImageCautions.Of(origin);
                Check(lines.Contains(want), $"{language} cautions: {string.Join(" | ", lines)}");
                Check(ImageCautions.Of(origin with { Start = "03:00" }).Any(l => l.Contains(literal, StringComparison.Ordinal)), $"{language}: a clock taken as written says so");
            }
        });
    }
}

/// <summary>Design 06 (8.2, F11): lectures already in the knowledge base say so; the others offer to add it.</summary>
internal static partial class Program
{
    private static void StudyKnowledgeTests()
    {
        Test("study_rows_say_in_the_knowledge_base_or_offer_to_add", (vm, w) =>
        {
            vm.Navigate(NavPage.Study);
            Pump();
            var rows = vm.Study.Documents.ToList();
            var stored = rows.FirstOrDefault(r => r.InKnowledge);
            var other = rows.FirstOrDefault(r => !r.InKnowledge);
            Check(stored is not null && stored.KnowledgeNote == Localizer.Get("Study.Doc.InKnowledge") && !stored.CanAddToKnowledge,
                "a lecture in the knowledge base does not say so");
            Check(other is not null && other.CanAddToKnowledge, "a lecture not in the knowledge base has no add button");
            var buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StudyAddToKnowledge" && b.IsEffectivelyVisible).ToList();
            Check(buttons.Count == rows.Count(r => r.CanAddToKnowledge), "the add buttons do not match the rows");
            other!.AddToKnowledgeCommand.Execute(null);
            PumpUntil(() => vm.ImportOpen, "the import dialog");
            Check(vm.ImportOpen, "the import dialog did not open with this lecture");
        });
    }
}

/// <summary>Design 06 (8.2, F6): "查看：标题" under an answer opens the piece; adding it or turning it down removes the chip.</summary>
internal static partial class Program
{
    private static void RawMaterialTests()
    {
        Test("unconfirmed_chip_opens_the_piece_and_leaves_after_a_choice", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.InputText = "组会在哪里？";
            shell.SubmitInputCommand.Execute(null);
            PumpUntil(() => shell.Chat.LastOrDefault(m => m.IsAssistant) is { IsPending: false }, "the answer");
            var answer = shell.Chat.Last(m => m.IsAssistant);
            Check(answer.HasUnconfirmed && answer.Unconfirmed[0].Label == string.Format(Localizer.Get("Raw.Look"), Localizer.Get("Demo.Raw.Title")),
                "the answer has no 查看 chip");
            answer.Unconfirmed[0].OpenCommand.Execute(null);
            Check(shell.Dialog.IsOpen && shell.Dialog.Kind == DialogKind.RawMaterial && shell.Dialog.Buttons.Count == 3
                  && shell.Dialog.Body.Contains(Localizer.Get("Demo.Raw.Text")), "the dialog does not show the piece with three buttons");
            shell.Dialog.Buttons[0].Command.Execute(null);
            PumpUntil(() => !answer.HasUnconfirmed, "the chip to leave");
            Check(!shell.Dialog.IsOpen && shell.Toast == Localizer.Get("Raw.Accepted"), "adding did not say so");
        });
    }
}
