using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 31, part B (C20) on the screen: the plan page's 「资料建议」 chip and its panel, the suggestions in a block's tip, and
/// the links under a study-plan block in the calendar's day list.
/// </summary>
internal static partial class Program
{
    private static void PlanMaterialTests()
    {
        Test("plan_materials_chip_counts_opens_its_panel_and_a_link_asks_for_that_page", (vm, w) =>
        {
            foreach (var (language, chipText) in new[] { (Localizer.Chinese, "资料建议 2"), (Localizer.English, "Materials 2") })
            {
                Localizer.SetLanguage(language);
                vm.PlanStudyCommand.Execute(null);
                Pump();
                var chip = Find<Button>(w, "PlanMaterialsChip");
                var shown = chip.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Check(chip.IsEffectivelyVisible && shown.Contains(chipText), $"{language}: the chip is missing or says otherwise: {string.Join(" | ", shown)}");

                chip.Command!.Execute(null);
                Pump();
                var panel = Find<PlanMaterialsPanel>(w, "PlanMaterialsPanel");
                var lines = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                var links = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "PlanMaterialLink" && b.IsEffectivelyVisible).ToList();
                Check(vm.StudyPlan.MaterialsOpen && panel.IsEffectivelyVisible, $"{language}: the chip did not open the panel");
                Check(lines.FirstOrDefault() == Localizer.Get("Plan.Material.Source"), $"{language}: the panel does not start with where the suggestions come from: {lines.FirstOrDefault()}");
                Check(links.Count == 2, $"{language}: the panel has {links.Count} links, not 2");
                var asked = string.Format(Localizer.Get("Plan.Material.Asked"), vm.StudyPlan.MaterialGroups[0].Links[0].Material.Name, 3, 2);
                Check(lines.Contains(asked), $"{language}: the asked-about page is not written out: {string.Join(" | ", lines)}");

                (string Id, int? Page)? requested = null;
                void Record(string id, int? page) => requested = (id, page);
                vm.StudyPlan.MaterialRequested += Record;
                links[0].Command!.Execute(null);
                Pump();
                vm.StudyPlan.MaterialRequested -= Record;
                Check(requested == ("1", 3), $"{language}: the link asked for {requested}");
                Check(!vm.StudyPlan.MaterialsOpen, $"{language}: the panel stayed open after a link");

                // a second click on the chip closes the panel; the colour panel and the materials panel never show together
                vm.PlanStudyCommand.Execute(null);
                Pump();
                vm.StudyPlan.OpenMaterialsCommand.Execute(null);
                vm.StudyPlan.OpenMaterialsCommand.Execute(null);
                Check(!vm.StudyPlan.MaterialsOpen, $"{language}: a second click did not close the panel");
                vm.StudyPlan.OpenMaterialsCommand.Execute(null);
                vm.StudyPlan.Legend[0].PickColorCommand.Execute(null);
                Check(vm.StudyPlan.Colors.IsOpen && !vm.StudyPlan.MaterialsOpen, $"{language}: the colour panel opened over the materials panel");
                vm.StudyPlan.BackCommand.Execute(null);
                Pump();
            }
        });

        Test("plan_materials_none_no_chip_long_names_cut_with_the_whole_name_on_hover", (_, _) =>
        {
            var blocks = new List<PlanBlock> { new("a", "t1", DateTime.Today.AddDays(1), TimeSpan.FromHours(9), TimeSpan.FromHours(10.5)) };
            var source = new RecordingSource { PlanDraft = PlanSnapshot(blocks) };
            var (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                Check(!Find<Button>(window, "PlanMaterialsChip").IsEffectivelyVisible && !shell.StudyPlan.HasMaterials,
                    "a plan with no suggestions shows the chip");
                shell.StudyPlan.OpenMaterialsCommand.Execute(null);
                Check(!shell.StudyPlan.MaterialsOpen, "the panel opened with nothing in it");
            }
            finally
            {
                window.Close();
                Pump();
            }

            var longName = "ABC123 Lecture 5 – requirements, use cases and actors (revised).pdf";
            var plan = PlanSnapshot(blocks);
            source.PlanDraft = plan with
            {
                Tasks = plan.Tasks.Select(t => t.Key == "t1" ? t with { Materials = [new PlanMaterial("42", longName, null, 0)] } : t).ToList(),
            };
            (shell, window) = PlanShell(source);
            try
            {
                shell.OpenStudyPlanCommand.Execute(null);
                Pump();
                shell.StudyPlan.OpenMaterialsCommand.Execute(null);
                Pump();
                var link = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PlanMaterialLink");
                var text = link.GetVisualDescendants().OfType<TextBlock>().First().Text ?? "";
                var tip = ToolTip.GetTip(link) as string ?? "";
                Check(Find<Button>(window, "PlanMaterialsChip").IsEffectivelyVisible && shell.StudyPlan.MaterialsChipText == "Materials 1",
                    $"one suggestion: {shell.StudyPlan.MaterialsChipText}");
                Check(text == string.Format(Localizer.Get("Plan.Material.Plain"), longName[..PlanMaterial.NameChars] + "…"), $"the long name is not cut at 40: {text}");
                Check(tip.Contains(longName, StringComparison.Ordinal), $"the whole name is not on hover: {tip}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_block_tip_lists_its_task_suggestions_after_the_due_line", (vm, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var task = vm.StudyPlan.Plan!.Tasks.Single(t => t.Key == "p1");
            var block = vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Title == task.Title);
            var lines = block.TipBody.Split(Environment.NewLine);
            var first = string.Format(Localizer.Get("Plan.Material.Asked"), task.Materials[0].Name, 3, 2);
            var second = string.Format(Localizer.Get("Plan.Material.Plain"), task.Materials[1].Name);
            Check(lines.Length >= 3 && lines[1] == first && lines[2] == second, $"the tip does not list the suggestions after the due line: {block.TipBody}");
            var other = vm.StudyPlan.Days.SelectMany(d => d.Blocks).First(b => b.Title != task.Title);
            Check(!other.TipBody.Contains(Localizer.Get("Plan.Material.Plain")[..4], StringComparison.Ordinal)
                  && !other.TipBody.Contains(Localizer.Get("Plan.Material.Asked")[..3], StringComparison.Ordinal),
                $"a task with no suggestions lists some: {other.TipBody}");
        });

        Test("calendar_study_block_row_has_material_links_and_other_rows_none", (_, _) =>
        {
            var demo = new DemoShellDataSource();
            var shell = new ShellViewModel(demo);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.PlanStudyCommand.Execute(null);
                Pump();
                var plan = shell.StudyPlan.Plan!;
                var day = plan.Blocks.First(b => b.TaskKey == "p1").Date.Date;
                shell.StudyPlan.ConfirmCommand.Execute(null);
                Pump();
                demo.AddCalendarEntry(day, "07:00", "07:30", "ABC123 Lecture");
                shell.Navigate(NavPage.Calendar);
                shell.Calendar.ShowDay(day, string.Empty);
                Pump();
                var study = shell.Calendar.DayRows.Where(r => r.Materials.Count > 0).ToList();
                var lecture = shell.Calendar.DayRows.Single(r => r.Title == "ABC123 Lecture");
                Check(study.Count >= 1 && study.All(r => r.Materials.Count <= 2) && lecture.Materials.Count == 0,
                    $"study rows with links {study.Count}, the lecture row has {lecture.Materials.Count}");
                var lists = window.GetVisualDescendants().OfType<ItemsControl>().Where(i => i.Name == "DayRowMaterials" && i.IsEffectivelyVisible).ToList();
                Check(lists.Count == study.Count, $"{lists.Count} link rows on screen for {study.Count} study rows");
                var button = lists[0].GetVisualDescendants().OfType<Button>().First();
                (string Id, int? Page)? requested = null;
                shell.Calendar.MaterialRequested += (id, page) => requested = (id, page);
                button.Command!.Execute(null);
                Pump();
                Check(requested == ("1", 3), $"the link asked for {requested}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("plan_material_lines_say_time_once_and_times_otherwise", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.English);
            var one = new PlanMaterial("9", "ABC123 Lecture 5.pdf", 3, 1).Text;
            var two = new PlanMaterial("9", "ABC123 Lecture 5.pdf", 3, 2).Text;
            var none = new PlanMaterial("9", "ABC123 Lecture 5.pdf", null, 0).Text;
            Check(one == "Suggested: ABC123 Lecture 5.pdf, page 3 (you asked about this page 1 time)", $"one: {one}");
            Check(two == "Suggested: ABC123 Lecture 5.pdf, page 3 (you asked about this page 2 times)", $"two: {two}");
            Check(none == "Related material: ABC123 Lecture 5.pdf", $"none: {none}");
            Localizer.SetLanguage(Localizer.Chinese);
            var chinese = new PlanMaterial("9", "ABC123 Lecture 5.pdf", 3, 1).Text;
            Check(chinese == "建议看：ABC123 Lecture 5.pdf 第 3 页（这一页你问过 1 次）", $"zh: {chinese}");
        });
    }
}
