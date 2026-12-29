using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>12-24, the look of the settings and the reader, page by page in both languages: what a student sees as crude.</summary>
internal static partial class Program
{
    private static void InterfaceTests()
    {
        foreach (var width in new[] { 1280, 1920 })
        {
            Test($"settings_card_is_equally_wide_on_every_section_{width}", (vm, w) =>
            {
                var seen = new List<(string Where, double Width, double Left)>();
                foreach (var code in new[] { Localizer.English, Localizer.Chinese })
                {
                    vm.SetLanguageCommand.Execute(code);
                    vm.OpenSettingsSection("Section.General");
                    foreach (var section in vm.Settings.Sections.ToList())
                    {
                        vm.Settings.Selected = section;
                        Pump();
                        var at = Rect(Find<Border>(w, "SettingsContent"), w);
                        seen.Add(($"{code}/{section.Title}", Math.Round(at.Width), Math.Round(at.Left)));
                    }
                }

                Check(seen.Count >= 14, $"only {seen.Count} sections looked at");
                Check(seen.Select(s => (s.Width, s.Left)).Distinct().Count() == 1,
                    "the card changes its width: " + string.Join(", ", seen.Select(s => $"{s.Where} {s.Width}")));
                var own = Find<Border>(w, "SettingsContent").Bounds.Width; // before the canvas scale
                Check(own <= 1102, $"the card is {own} wide, more than 1100 and the rounding of its edges");
            }, width, 900);
        }

        Test("settings_sections_do_not_repeat_their_name", (vm, w) =>
        {
            foreach (var code in new[] { Localizer.English, Localizer.Chinese })
            {
                vm.SetLanguageCommand.Execute(code);
                vm.OpenSettingsSection("Section.General");
                foreach (var section in vm.Settings.Sections.ToList())
                {
                    vm.Settings.Selected = section;
                    Pump();
                    var times = VisibleTexts(Find<Border>(w, "SettingsContent")).Count(t => t == vm.Settings.SelectedTitle);
                    Check(times == 1, $"{code}: '{vm.Settings.SelectedTitle}' shows {times} times in its own card");
                }
            }
        });

        Test("a_box_to_type_in_is_seen_on_a_grey_card", (vm, w) =>
        {
            var looked = 0;
            foreach (var state in new[] { "settings-email", "settings-reader-edit-zh" })
            {
                ShellScenarios.Apply(vm, state);
                Pump();
                foreach (var box in Find<Border>(w, "SettingsContent").GetVisualDescendants().OfType<TextBox>()
                             .Where(t => t.IsEffectivelyVisible && t.Classes.Contains("field")).ToList())
                {
                    var card = box.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("greyCard"));
                    if (card is null) continue;
                    looked++;
                    Console.WriteLine($"      {state}: {box.Name ?? box.PlaceholderText}");
                    foreach (var typing in new[] { false, true })
                    {
                        if (typing) box.Focus();
                        Pump();
                        var edge = box.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
                        Check(ColourOf(edge.Background) != ColourOf(card.Background) && ColourOf(edge.BorderBrush) != ColourOf(card.Background),
                            $"{state}/{box.Name}: the box has the colour of its card (typing: {typing})");
                    }
                }
            }

            Check(looked >= 4, $"only {looked} boxes on grey cards: the folder, the sender, the action's name and its instruction");
        });

        Test("filled_red_is_only_the_second_press", (_, _) =>
        {
            var page = new CogniCustos.Ui.Views.SettingsPage();
            foreach (var name in new[] { "PortalClear", "PortalSignOut", "LocalModelDelete" })
                Check(page.FindControl<Button>(name)!.Classes is var c && c.Contains("dangerOutline") && !c.Contains("danger"), $"{name} is filled red at the first press");
        });

        Test("the_web_page_and_the_cloud_model_are_removed_from_an_outlined_button", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "settings-web");
            Pump();
            var rows = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "WebSourceRemove" && b.IsEffectivelyVisible).ToList();
            Check(rows.Count > 0 && rows.All(b => b.Classes.Contains("dangerOutline") && !b.Classes.Contains("danger")), $"{rows.Count} web page rows, not all outlined");

            ShellScenarios.Apply(vm, "advanced");
            Pump();
            var cloud = Find<Button>(w, "RemoveCloudButton");
            Check(cloud.Classes.Contains("dangerOutline") && !cloud.Classes.Contains("danger"), $"cloud before: '{string.Join(' ', cloud.Classes)}'");
            vm.Settings.Model.RemoveCloudCommand.Execute(null);
            Pump();
            Check(vm.Settings.Model.RemoveArmed && cloud.Classes.Contains("danger") && !cloud.Classes.Contains("dangerOutline"),
                $"cloud after the first press: '{string.Join(' ', cloud.Classes)}'");
        });

        Test("the_label_under_an_explanation_is_not_squeezed_beside_its_button", (_, _) =>
        {
            foreach (var (code, state) in new[] { (Localizer.English, "reader-quick"), (Localizer.Chinese, "reader-quick-zh") })
            {
                Localizer.SetLanguage(code);
                var vm = new ShellViewModel(new DemoShellDataSource());
                var w = new ShellWindow { DataContext = vm, Width = 1280, Height = 720 };
                w.Show();
                try
                {
                    ShellScenarios.Apply(vm, state);
                    PumpUntil(() => w.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ReaderEvidenceCompare" && b.IsEffectivelyVisible));
                    Pump();
                    var label = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ReaderEvidenceLabel" && t.IsEffectivelyVisible);
                    var button = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderEvidenceCompare" && b.IsEffectivelyVisible);
                    Check(label.TextLayout.TextLines.Count <= 2, $"{code}: '{label.Text}' runs to {label.TextLayout.TextLines.Count} lines");
                    var (l, b2) = (Rect(label, w), Rect(button, w));
                    Check(b2.Top >= l.Bottom - 0.5, $"{code}: label {l}, button {b2}");
                }
                finally { w.Close(); }
            }

            Localizer.SetLanguage(Localizer.English);
        });
    }

    private static void ReaderInterfaceTests()
    {
        static void At(string state, Action<ShellViewModel, ShellWindow> look)
        {
            var vm = new ShellViewModel(new DemoShellDataSource());
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            try { ShellScenarios.Apply(vm, state); Pump(); Pump(); look(vm, w); }
            finally { w.Close(); Localizer.SetLanguage(Localizer.English); }
        }

        static List<string> Buttons(ShellWindow w) => Find<ItemsControl>(w, "ReaderLogList").GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Name is not (null or "ReaderOutlineToggle" or "ReaderEvidenceJump")).Select(b => b.Name!).ToList();

        // design 53, section 4: two buttons and 「更多」 under a result; the rest behind it
        Test("under_a_result_stay_two_buttons_and_more", (_, _) =>
        {
            foreach (var state in new[] { "reader-quick", "reader-quick-zh", "reader-map", "reader-map-zh" })
                At(state, (vm, w) =>
                {
                    var map = state.Contains("map", StringComparison.Ordinal);
                    string[] few = [.. map ? new[] { "ReaderMapOpen", "ReaderMapToggleAll" } : [], "ReaderAddToReview", "ReaderEvidenceCompare", "ReaderResultMore"];
                    Check(Buttons(w).SequenceEqual(few), $"{state}: {string.Join(", ", Buttons(w))}");
                    var more = Find<Button>(w, "ReaderResultMore");
                    more.Command!.Execute(null);
                    Pump();
                    Check(Buttons(w).SequenceEqual([.. few, "ReaderResultCopy", "ReaderMapExport", "ReaderSaveToKnowledge"]), $"{state}, opened: {string.Join(", ", Buttons(w))}");
                    Check(vm.Reader.Exchanges.Last().MoreText == Localizer.Get("Reader.Result.Less"), "the open button does not say it closes");
                    var right = Rect(Find<ItemsControl>(w, "ReaderLogList"), w).Right;
                    foreach (var b in Find<ItemsControl>(w, "ReaderLogList").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name is not null))
                        Check(Rect(b, w).Right <= right + 0.5, $"{state}: {b.Name} runs past the column");
                    more.Command!.Execute(null);
                    Pump();
                    Check(Buttons(w).SequenceEqual(few), "a second press does not close it");
                });
        });

        Test("a_saved_result_says_so_with_more_closed", (_, _) => At("reader-quick", (vm, w) =>
        {
            var result = vm.Reader.Exchanges.Last();
            vm.Reader.SaveNote = note => new ReaderNoteSaved(note.Name, null);
            result.ToggleMoreCommand.Execute(null);
            result.SaveToKnowledgeCommand!.Execute(null);
            Pump();
            result.ToggleMoreCommand.Execute(null);
            Pump();
            Check(result.SavedToKnowledge && Find<TextBlock>(w, "ReaderSavedToKnowledge").IsEffectivelyVisible, "what was saved is hidden with the buttons");
        }));

        // line M, 12-24: the English page had a Chinese colon after "Selected part", and so had a kept English map on the review sheet
        Test("the_colon_is_that_of_the_language", (_, _) => At("reader-quick", (vm, _) =>
        {
            foreach (var (language, colon) in new[] { (Localizer.Chinese, "："), (Localizer.English, ": ") })
            {
                vm.SetLanguageCommand.Execute(language);
                Pump();
                var tip = vm.Reader.SelectionTip ?? string.Empty;
                var name = Localizer.Get("Reader.Selection");
                Check(tip.StartsWith(name + colon, StringComparison.Ordinal), $"{language}: '{tip}'");
            }

            foreach (var (text, expected) in new[] { ("- Marks\n  - Quiz\n  - Exam", "Marks: Quiz · Exam"), ("- 成绩\n  - 测验\n  - 考试", "成绩：测验 · 考试") })
            {
                var line = MindMapOutline.KeyPoint(MindMapOutline.Parse(text, "-")!);
                Check(line == expected, $"the review sheet says '{line}'");
            }
        }));

        // design 53, section 4: the zoom row beside the page, not on it, at any zoom; and a box drawn by hand lands where it was drawn
        Test("the_zoom_row_does_not_cover_the_page", (_, _) => At("reader-quick", (vm, w) =>
        {
            foreach (var zoom in new[] { false, true })
            {
                if (zoom) for (var i = 0; i < 4; i++) vm.Reader.PageZoomInCommand.Execute(null);
                Pump();
                var row = Rect(Find<StackPanel>(w, "ReaderZoomRow"), w);
                var page = Rect(Find<ScrollViewer>(w, "PageScroll"), w);
                Check(row.Height > 20 && row.Bottom <= page.Top + 0.5, $"zoomed {zoom}: the row ends at {row.Bottom:0}, the page starts at {page.Top:0}");
                Check(page.Bottom <= Rect(Find<Border>(w, "PageHost"), w).Bottom + 0.5 && page.Height > 250, $"zoomed {zoom}: the page is {page}");
                var band = Rect(w.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Rectangle>().First(r => r.Name == "SelectionBand"), w);
                var image = Rect(Find<Image>(w, "PageImage"), w);
                Check(!zoom && band.Top >= image.Top && band.Bottom <= image.Bottom || zoom, $"the box {band} is off the page {image}");
            }
        }));

        // design 53, section 4: a role with nothing to choose is one grey line
        Test("the_unused_model_role_is_one_line", (_, _) => At("settings-model", (_, w) =>
        {
            var lines = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ModelRoleLine" && t.IsEffectivelyVisible).ToList();
            Check(lines.Count == 1 && lines[0].Text == Localizer.Get("Settings.Roles.Embedding.Note") && lines[0].TextLayout.TextLines.Count == 1,
                $"{lines.Count} line(s): '{lines.FirstOrDefault()?.Text}'");
            Check(VisibleTexts(w).All(t => t != Localizer.Get("Settings.Roles.Role.embedding")), "the role still has its own block");
        }));
    }

    private static Color? ColourOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color;
}
