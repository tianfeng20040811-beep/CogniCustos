using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>12-10 walk-through ruling on close reading: the map language buttons, other-language points, the box-first hint.</summary>
internal static partial class Program
{
    private static void ReaderSmallTests()
    {
        Test("reader_map_language_buttons_follow_what_the_map_is_written_in", (vm, w) =>
        {
            const string english = "- Group decisions\n  - Groupthink\n  - Task force\n  - Planning steps\n";
            const string chinese = "- 小组决策\n  - 群体思维（Groupthink）\n  - 专案小组\n  - 计划步骤\n";
            const string both = "- Group decisions（小组决策）\n  - Groupthink（群体思维）\n  - Task force（专案小组）\n  - Planning steps（计划步骤）\n";
            Check(ReaderViewModel.ContentMapLanguage(english) == ReaderViewModel.MapEnglish, "an English map is not seen as English");
            Check(ReaderViewModel.ContentMapLanguage(chinese) == ReaderViewModel.MapChinese, "a Chinese map with a kept term is not seen as Chinese");
            Check(ReaderViewModel.ContentMapLanguage(both) == ReaderViewModel.MapBoth, "an English-first bilingual map is not seen as both");
            Check(ReaderViewModel.ContentMapLanguage(string.Empty) is null, "no nodes must leave the choice alone");

            ShellScenarios.Apply(vm, "reader-map-zh");
            Pump();
            var lit = new[] { "ReaderMapLangZh", "ReaderMapLangEn", "ReaderMapLangBoth" }
                .Where(n => Find<Button>(w, n).Classes.Contains("soft")).ToList();
            var content = ReaderViewModel.ContentMapLanguage(vm.Reader.MapView.Exchange?.Answer);
            var expected = content switch { "en" => "ReaderMapLangEn", "both" => "ReaderMapLangBoth", "zh" => "ReaderMapLangZh", _ => null };
            Check(lit.Count == 1 && (expected is null || lit[0] == expected), $"lit {string.Join(",", lit)} but the map is {content}");
        });

        Test("reader_points_in_the_other_language_are_not_called_not_found", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            const string source = "Groupthink happens when a cohesive group values agreement over a realistic appraisal of alternatives.";
            Check(EvidenceLanguage.Crosses("群体思维是小组为了一致而不再认真比较其他方案", source), "a Chinese restatement of English must cross");
            Check(!EvidenceLanguage.Crosses("Groupthink values agreement over appraisal", source), "an English point over English must not cross");
            Check(!EvidenceLanguage.Crosses("群体思维（Groupthink）让小组只求一致", "群体思维指小组成员为了保持一致而压下不同意见"), "Chinese over Chinese must not cross");
            // design 43, 4.4: one line for both ways round, and it names no language (the page may be Malay)
            Check(EvidenceLanguage.Counted(0, 0, 3, 3, 2) == "AI 归纳 · 讲解和第 2 页不是同一种语言，没有逐句对照", $"the Chinese line: {EvidenceLanguage.Counted(0, 0, 3, 3, 2)}");
            Check(EvidenceLanguage.CountNote(2).Contains('2') && EvidenceLanguage.CountNote(0).Length == 0, "the count note is wrong");
            vm.SetLanguageCommand.Execute(Localizer.English);
            Check(EvidenceLanguage.Counted(0, 0, 3, 3, 2).Contains("the points and page 2 are in different languages; not compared", StringComparison.Ordinal), "the English line is missing");
        });

        Test("reader_quick_button_with_nothing_boxed_says_to_box_first", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            if (vm.Reader.HasSelection) vm.Reader.ClearSelectionCommand.Execute(null);
            Pump();
            Check(vm.Reader.IsOpen && !vm.Reader.HasSelection, "the reader is not open without a box");
            var button = vm.Reader.QuickButtons.First();
            Check(button.RunCommand.CanExecute(null), "with nothing boxed the press must still be taken");
            button.RunCommand.Execute(null);
            Pump();
            var hint = Find<TextBlock>(w, "ReaderQuickHint");
            Check(!vm.Reader.IsAsking && hint.IsEffectivelyVisible && hint.Text == Localizer.Get("Reader.Quick.SelectFirst"),
                $"no box-first hint (asking {vm.Reader.IsAsking}, hint '{hint.Text}')");
            var quickRow = Rect(Find<Control>(w, "ReaderQuickRow"), w);
            Check(Rect(hint, w).Bottom <= quickRow.Top + 0.5, "the hint must sit above the quick bar");
            vm.Reader.SelectRectangle(0.10, 0.18, 0.78, 0.36);
            Pump();
            Check(!hint.IsEffectivelyVisible, "the hint stayed after a box was drawn");
        }, 1366, 768);
    }
}
