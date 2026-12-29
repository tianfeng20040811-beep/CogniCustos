using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>12-10 ruling on design 27 P2-b: a map still in English after the retry can be translated node by node.</summary>
internal static partial class Program
{
    private static void MapTranslateTests()
    {
        Test("map_translation_keeps_the_tree_and_puts_the_english_in_brackets", (_, _) =>
        {
            var outline = "- Use case diagram\n  - Actors\n    - Primary actor\n  - Relations\n- 已经是中文\n```\n- not a node\n```";
            var nodes = MindMapTranslation.Nodes(outline);
            Check(nodes.Count == 5 && MindMapTranslation.Numbered(nodes) == "1. Use case diagram\n2. Actors\n3. Primary actor\n4. Relations\n5. 已经是中文",
                $"numbered: '{MindMapTranslation.Numbered(nodes)}'");
            var reply = "Here you go:\n1. 用例图\n2、参与者\n3. Primary actor\n4：关系\n5. 已经是中文";
            var zh = MindMapTranslation.Rebuild(outline, "zh", reply);
            Check(zh == "- 用例图（Use case diagram）\n  - 参与者（Actors）\n    - Primary actor\n  - 关系（Relations）\n- 已经是中文\n```\n- not a node\n```",
                $"zh: '{zh}'");
            var both = MindMapTranslation.Rebuild(outline, "both", reply);
            Check(both!.StartsWith("- Use case diagram（用例图）\n  - Actors（参与者）", StringComparison.Ordinal), $"both: '{both}'");
            Check(MindMapTranslation.Rebuild(outline, "zh", "1. Use case diagram") is null, "nothing Chinese came back but a map was rebuilt");
            Check(MindMapTranslation.InChinese(zh) && !MindMapTranslation.InChinese("- 甲\n  - B\n  - C") && MindMapTranslation.InChinese("- 甲\n  - 乙\n  - 丙\n  - 丁\n  - E"),
                "the four-in-five check went wrong");
        });

        Test("map_translate_button_redraws_the_map_or_says_m3", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            var asked = new List<string>();
            var answer = "1. 用例图\n2. 参与者\n3. 参与者 1\n4. 参与者 2\n5. 用例\n6. 用例 1\n7. 用例 2";
            vm.TranslateAnswer = (text, to, _) =>
            {
                asked.Add(to + "|" + text);
                return Task.FromResult<AnswerTranslation?>(new AnswerTranslation(answer, "已译成中文。"));
            };
            vm.SelectRectangle(0.1, 0.2, 0.6, 0.5);
            stub.Results.Enqueue(MapResult(Outline("Use case diagram", "Actors", "Use cases")) with { TranslateTo = "zh", Note = "模型没有按选的语言写。" });
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var first = vm.Exchanges.Single();
            Check(first.IsMap && first.ShowTranslate && first.TranslateText == Localizer.Get("Assistant.Translate.ToChinese"), "no translate button on the map");
            first.TranslateCommand!.Execute(null);
            PumpUntil(() => !ReferenceEquals(vm.Exchanges.Single(), first) || vm.Status.Length > 0, "the translation");
            var fresh = vm.Exchanges.Single();
            Check(asked.Single().StartsWith("zh|1. Use case diagram\n2. Actors", StringComparison.Ordinal), $"asked '{asked.FirstOrDefault()}'");
            Check(fresh.IsMap && fresh.Map!.Root.Text == "用例图（Use case diagram）" && fresh.Map.NodeCount == first.Map!.NodeCount
                  && fresh.ShowTranslate && fresh.TranslateText == Localizer.Get("Assistant.Translate.Original") && fresh.Notes.SequenceEqual(["已译成中文。"]) && fresh.Box == first.Box,
                $"the map was not redrawn: root '{fresh.Map?.Root.Text}', notes '{string.Join("|", fresh.Notes)}'");

            // S11: the map as it came, then the translated one again; the model is not asked twice; what is on the review sheet stays so
            fresh.InReview = true;
            fresh.TranslateCommand!.Execute(null);
            Pump();
            Check(ReferenceEquals(vm.Exchanges.Single(), first) && first.InReview && first.TranslateText == Localizer.Get("Assistant.Translate.ToChinese"),
                $"看原文 on the map: '{vm.Exchanges.Single().Map!.Root.Text}'");
            first.TranslateCommand!.Execute(null);
            Pump();
            Check(ReferenceEquals(vm.Exchanges.Single(), fresh) && asked.Count == 1, $"the translated map again: {asked.Count} call(s)");

            // the translator gives back English: M3
            answer = "1. Use case diagram\n2. 参与者";
            stub.Results.Enqueue(MapResult(Outline("Use case diagram", "Actors", "Use cases")) with { TranslateTo = "both" });
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var second = vm.Exchanges.Last();
            second.TranslateCommand!.Execute(null);
            PumpUntil(() => !ReferenceEquals(vm.Exchanges.Last(), second) || vm.Status.Length > 0, "the second translation");
            var third = vm.Exchanges.Last();
            Check(third.Map!.Root.Text == "Use case diagram" && third.Notes.Contains(Localizer.Get("Reader.Map.Lang.Wrong")),
                $"M3 not said: notes '{string.Join("|", third.Notes)}', root '{third.Map.Root.Text}'");
        });
    }
}
