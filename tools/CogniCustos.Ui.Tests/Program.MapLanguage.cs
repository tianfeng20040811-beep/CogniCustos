using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;
using Avalonia.Controls;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 27, R80–R81 (P2-b): the map's language on its canvas.</summary>
internal static partial class Program
{
    private static string Outline(params string[] words) =>
        "- " + words[0] + "\n" + string.Join("\n", words.Skip(1).Select(w => "  - " + w + "\n    - " + w + " 1\n    - " + w + " 2"));

    private static ReaderActionResult MapResult(string text) =>
        new(ReaderActionStatus.Ok, text, string.Empty, string.Empty, 60, 60);

    private static void MapLanguageTests()
    {
        Test("map_language_switch_draws_the_same_box_again_and_keeps_the_choice", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            string? saved = null;
            var prefs = new ReadingPreferences("auto", "standard", true);
            vm.LoadReadingPreferences = () => prefs;
            vm.SaveMapLanguage = l =>
            {
                saved = l;
                prefs = prefs with { MapLanguage = l };
                return null;
            };
            vm.SelectRectangle(0.1, 0.2, 0.6, 0.5);
            stub.Results.Enqueue(MapResult(Outline("用例图", "参与者", "用例", "关系")));
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var first = vm.Exchanges.Single();
            Check(first.IsMap && vm.MapView.IsOpen && vm.MapLanguageZh && vm.CanSwitchMapLanguage,
                $"the map did not open as Chinese (zh {vm.MapLanguageZh}, open {vm.MapView.IsOpen}, can {vm.CanSwitchMapLanguage})");

            stub.Results.Enqueue(MapResult(Outline("Use case diagram", "Actors", "Use cases", "Relations")));
            vm.SwitchMapLanguageAsync("en").GetAwaiter().GetResult();
            Check(stub.MapLanguages.LastOrDefault() == "en", $"the service was asked for '{stub.MapLanguages.LastOrDefault()}'");
            var second = vm.Exchanges.Single();
            Check(!ReferenceEquals(first, second) && second.Map!.Root.Text == "Use case diagram" && second.Box == first.Box && second.Page == first.Page,
                "the map was not replaced in place with the same box");
            Check(ReferenceEquals(vm.MapView.Exchange, second) && vm.MapLanguageEn && saved == "en", $"the choice was not kept (saved {saved})");

            stub.Results.Enqueue(new ReaderActionResult(ReaderActionStatus.Failed, string.Empty, "model gone", string.Empty, 0, 0));
            vm.SwitchMapLanguageAsync("both").GetAwaiter().GetResult();
            Check(ReferenceEquals(vm.Exchanges.Single(), second) && vm.Status == Localizer.Get("Reader.Map.Lang.Failed") && vm.MapLanguageEn && saved == "en",
                $"a failure changed the map or the choice (status '{vm.Status}')");

            // a new reader starts from the kept choice
            var again = QuickReaderVm(new QuickReader());
            again.LoadReadingPreferences = () => prefs;
            Check(again.MapLanguageEn, "the kept choice was not read back");
        });

        Test("map_language_chosen_back_shows_the_map_that_was_there_and_asks_nothing", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            foreach (var translates in new[] { true, false })
            {
                var stub = new QuickReader();
                var vm = QuickReaderVm(stub);
                var prefs = new ReadingPreferences("auto", "standard", true);
                vm.LoadReadingPreferences = () => prefs;
                vm.SaveMapLanguage = l => { prefs = prefs with { MapLanguage = l }; return null; };
                var held = new TaskCompletionSource<AnswerTranslation?>();
                var asked = 0;
                if (translates) vm.TranslateAnswer = (_, _, _) => { asked++; return held.Task; };
                void Choose(string language)
                {
                    vm.ChooseMapLanguageCommand.Execute(language);
                    Pump();
                }

                // the first map is drawn by itself, in English although the interface is Chinese
                vm.SelectRectangle(0.1, 0.2, 0.6, 0.5);
                stub.Results.Enqueue(MapResult(Outline("Queue", "Enqueue", "Dequeue", "Order")));
                vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
                var first = vm.Exchanges.Single();
                Check(vm.MapLanguageEn, "the English map does not light English");

                stub.Results.Enqueue(MapResult(Outline("队列", "入队", "出队", "顺序")));
                Choose("zh");
                if (translates)
                {
                    Choose("both"); // while the Chinese one is being made: not two at once
                    Check(asked == 1, $"{asked} translations at once");
                    var nodes = MindMapTranslation.Nodes(first.Answer).Count;
                    held.SetResult(new AnswerTranslation(string.Join("\n", Enumerable.Range(1, nodes).Select(i => $"{i}. 节{i}")), string.Empty));
                    Pump();
                }

                var chinese = vm.Exchanges.Single();
                Check(!ReferenceEquals(first, chinese) && vm.MapLanguageZh, $"no Chinese map (translates {translates})");
                var before = (stub.MapLanguages.Count, asked);

                Choose("en");
                Check(ReferenceEquals(vm.Exchanges.Single(), first) && ReferenceEquals(vm.MapView.Exchange, first) && vm.MapLanguageEn && prefs.MapLanguage == "en",
                    $"not the first map again (translates {translates}, {vm.MapLanguage}, kept {prefs.MapLanguage})");
                chinese.InReview = true;
                Choose("zh");
                Check(ReferenceEquals(vm.Exchanges.Single(), chinese) && vm.MapLanguageZh && prefs.MapLanguage == "zh", "not the Chinese map again");
                Choose("en");
                Check(first.InReview, "one result, on the review sheet once");
                Check((stub.MapLanguages.Count, asked) == before, "a map that was there was asked for again");
            }
        });

        Test("map_language_goes_back_to_the_first_map_after_the_translate_button_too", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            var asked = 0;
            vm.TranslateAnswer = (numbered, _, _) =>
            {
                asked++;
                return Task.FromResult<AnswerTranslation?>(new AnswerTranslation(string.Join("\n", numbered.Split('\n').Select((_, i) => $"{i + 1}. 节{i + 1}")), string.Empty));
            };
            vm.SelectRectangle(0.1, 0.2, 0.6, 0.5);
            stub.Results.Enqueue(MapResult(Outline("Queue", "Enqueue", "Dequeue", "Order")) with { TranslateTo = "zh" }); // asked for in Chinese, came in English
            vm.RunQuickAsync(vm.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var first = vm.Exchanges.Single();
            vm.TranslateAsync(first).GetAwaiter().GetResult();
            Pump();
            var chinese = vm.Exchanges.Single();
            Check(!ReferenceEquals(first, chinese) && vm.MapLanguageZh && asked == 1, $"the button did not translate the map ({vm.MapLanguage}, asked {asked})");
            var drawn = stub.MapLanguages.Count;
            vm.ChooseMapLanguageCommand.Execute("en");
            Pump();
            Check(ReferenceEquals(vm.Exchanges.Single(), first) && ReferenceEquals(vm.MapView.Exchange, first) && vm.MapLanguageEn, "English is not the first map again");
            vm.ChooseMapLanguageCommand.Execute("zh");
            Pump();
            Check(ReferenceEquals(vm.Exchanges.Single(), chinese) && asked == 1 && stub.MapLanguages.Count == drawn, "a map that was there was asked for again");
        });

        Test("map_language_default_follows_the_answer_language_then_the_interface", (_, _) =>
        {
            var vm = QuickReaderVm(new QuickReader());
            vm.LoadReadingPreferences = () => new ReadingPreferences("en", "standard", true);
            Check(vm.MapLanguageEn, "answer language English did not give an English map");
            vm = QuickReaderVm(new QuickReader());
            vm.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true, true, "both");
            Check(vm.MapLanguageBoth, "a stored 'both' was not shown");
            Localizer.SetLanguage(Localizer.English);
            vm = QuickReaderVm(new QuickReader());
            vm.LoadReadingPreferences = () => new ReadingPreferences("auto", "standard", true);
            Check(vm.MapLanguageEn, "auto in the English interface did not give English");
            Localizer.SetLanguage(Localizer.Chinese);

            var page = new ReaderPage();
            foreach (var (name, key) in new[] { ("ReaderMapLangZh", "Reader.Map.Lang.Zh"), ("ReaderMapLangEn", "Reader.Map.Lang.En"), ("ReaderMapLangBoth", "Reader.Map.Lang.Both") })
                Check(page.FindControl<Button>(name) is { } b && b.Classes.Contains("mini"), $"{name} ({Localizer.Get(key)}) is not on the map's title row");
        });
    }
}
