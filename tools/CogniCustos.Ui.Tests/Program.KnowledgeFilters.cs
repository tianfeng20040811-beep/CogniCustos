using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 46, 2-3 R6: filters above the knowledge list (Program.KnowledgeFilters.cs).</summary>
internal static partial class Program
{
    private static KnowledgeDocumentInfo FilterRow(int id, string name, KnowledgeOrigin origin, string? course, bool textbook = false) =>
        new(id.ToString(), name, origin, origin is KnowledgeOrigin.Local or KnowledgeOrigin.Portal ? $@"C:\made-up\{name}" : null, null,
            origin is KnowledgeOrigin.Local or KnowledgeOrigin.Portal, false, false, 3, [], 9, -1, DateTime.Today.AddHours(-id),
            origin != KnowledgeOrigin.ReviewSheet, origin == KnowledgeOrigin.Portal, course, textbook);

    /// <summary>Ten materials: CAT304 four (two from the portal), CPT113 three (one a textbook), three without a course.</summary>
    private static List<KnowledgeDocumentInfo> TenMaterials() =>
    [
        FilterRow(1, "CAT304 Week 1.pdf", KnowledgeOrigin.Portal, "CAT304"),
        FilterRow(2, "Week 2 slides.pdf", KnowledgeOrigin.Portal, "CAT304"),
        FilterRow(3, "CAT304 my notes.pdf", KnowledgeOrigin.Local, "CAT304"),
        FilterRow(4, "CAT304 group plan.docx", KnowledgeOrigin.Local, "CAT304"),
        FilterRow(5, "CPT113 Lab 1.pdf", KnowledgeOrigin.Local, "CPT113"),
        FilterRow(6, "CPT113 Lab 2.pdf", KnowledgeOrigin.Local, "CPT113"),
        FilterRow(7, "CPT113 Data Structures.pdf", KnowledgeOrigin.Local, "CPT113", textbook: true),
        FilterRow(8, "Lecture 4 (review sheet)", KnowledgeOrigin.ReviewSheet, null),
        FilterRow(9, "Summary of week 3", KnowledgeOrigin.AiSummary, null),
        FilterRow(10, "Room change for Friday", KnowledgeOrigin.Mail, null),
    ];

    private static void KnowledgeFilterTests()
    {
        Test("knowledge_filters_show_only_from_nine_materials", (_, _) =>
        {
            foreach (var (count, shown) in new[] { (8, false), (9, true) })
            {
                var source = new RecordingSource();
                source.KnowledgeRows.AddRange(TenMaterials().Take(count));
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
                window.Show();
                Pump();
                try
                {
                    shell.Navigate(NavPage.Knowledge);
                    Pump();
                    var bar = window.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "KnowledgeFilters");
                    Check(shell.Study.Knowledge.ShowFilters == shown && bar.IsEffectivelyVisible == shown,
                        $"{count} materials: filters {(bar.IsEffectivelyVisible ? "shown" : "hidden")}");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var lang in new[] { "zh", "en" })
            Test($"knowledge_filters_narrow_the_list_and_offer_only_what_it_has_{lang}_{width}x{height}", (_, _) =>
            {
                Localizer.SetLanguage(lang == "zh" ? Localizer.Chinese : Localizer.English);
                var source = new RecordingSource();
                source.KnowledgeRows.AddRange(TenMaterials());
                var shell = new ShellViewModel(source);
                var window = new ShellWindow(shell) { Width = width, Height = height };
                window.Show();
                Pump();
                try
                {
                    shell.Navigate(NavPage.Knowledge);
                    Pump();
                    var kb = shell.Study.Knowledge;
                    string Labels(IEnumerable<KnowledgeFilterOption> options) => string.Join(" | ", options.Select(o => o.Label));
                    string L(string key) => Localizer.Get(key);
                    Check(Labels(kb.CourseOptions) == $"{L("Knowledge.Filter.Course.All")} | CAT304 | CPT113 | {L("Knowledge.Filter.Course.None")}",
                        "courses: " + Labels(kb.CourseOptions));
                    Check(Labels(kb.TypeOptions) == string.Join(" | ", new[] { "All", "material", "textbook", "review", "ai", "originals" }
                            .Select(t => L(t == "All" ? "Knowledge.Filter.Type.All" : "Knowledge.Filter.Type." + t))),
                        "types: " + Labels(kb.TypeOptions));
                    // design 55 split 「邮件和网页」: the demo has a mail and no web page
                    Check(Labels(kb.SourceOptions) == string.Join(" | ", new[] { "All", "own", "portal", "mail" }
                            .Select(s => L(s == "All" ? "Knowledge.Filter.Source.All" : "Knowledge.Filter.Source." + s))),
                        "sources: " + Labels(kb.SourceOptions));
                    Check(kb.CourseFilter?.Key == "" && !kb.IsFiltered && kb.ShownCount == 10, "the filters do not start at all");

                    int OnScreen() => window.GetVisualDescendants().OfType<Border>().Count(b => b.Classes.Contains("kbRow") && b.IsEffectivelyVisible);
                    kb.CourseFilter = kb.CourseOptions.Single(o => o.Label == "CAT304");
                    Pump();
                    Check(kb.ShownCount == 4 && OnScreen() == 4, $"CAT304: {kb.ShownCount} in the list, {OnScreen()} on screen");
                    Check(kb.Selected is { IsShown: true }, "the chosen material is out of sight");
                    kb.SourceFilter = kb.SourceOptions.Single(o => o.Key == "portal");
                    Pump();
                    Check(kb.ShownCount == 2 && kb.Rows.Where(r => r.IsShown).All(r => r.Info.Origin == KnowledgeOrigin.Portal), "CAT304 from the portal is not 2");
                    var count = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "KnowledgeFilterCount");
                    Check(count.IsEffectivelyVisible && count.Text == string.Format(L("Knowledge.Filter.Count"), 2, 10), $"the count says '{count.Text}'");
                    kb.TypeFilter = kb.TypeOptions.Single(o => o.Key == "textbook");
                    Pump();
                    var none = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "KnowledgeFilterNone");
                    Check(kb.ShownCount == 0 && kb.NoneMatch && none.IsEffectivelyVisible, "no match does not say so");
                    var clear = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeFilterClear");
                    Check(clear.IsEffectivelyVisible && clear.Content as string == L("Knowledge.Filter.Clear"), "no 「清除筛选」");

                    // the bar stays inside the card at this size
                    var card = Rect(window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "KnowledgeListCard"), window);
                    foreach (var box in window.GetVisualDescendants().OfType<Control>().Where(c => c.Name is "KnowledgeFilterCourse" or "KnowledgeFilterType"
                                 or "KnowledgeFilterSource" or "KnowledgeFilterClear" or "KnowledgeFilterCount"))
                    {
                        var r = Rect(box, window);
                        Check(r.Left >= card.Left - 0.5 && r.Right <= card.Right + 0.5, $"{box.Name} runs past the card ({r.Left:0}-{r.Right:0} in {card.Left:0}-{card.Right:0})");
                    }

                    clear.Command!.Execute(null);
                    Pump();
                    Check(kb.ShownCount == 10 && !kb.IsFiltered && OnScreen() == 10, "「清除筛选」 did not bring everything back");

                    // the language changes: the choices follow, the choice stays
                    kb.CourseFilter = kb.CourseOptions.Single(o => o.Key == "CPT113");
                    shell.ApplyLanguage(lang == "zh" ? Localizer.English : Localizer.Chinese);
                    Pump();
                    Check(kb.CourseFilter?.Key == "CPT113" && kb.ShownCount == 3, "switching the language lost the choice");
                    Check(kb.TypeOptions[0].Label == Localizer.Get("Knowledge.Filter.Type.All"), "the choices kept the old language");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }, width, height);
    }
}
