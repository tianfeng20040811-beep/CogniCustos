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
