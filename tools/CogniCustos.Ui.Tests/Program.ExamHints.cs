using Avalonia.Controls;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

internal sealed partial class QuickReader
{
    /// <summary>Design 47, 3-2: a page's hints and the whole file's, when set; the model may be waited for.</summary>
    public Func<int, bool, CancellationToken, Task<ReaderExamHints?>>? PageHints { get; set; }
    public Func<IProgress<int>?, CancellationToken, Task<ReaderExamHints?>>? FileHints { get; set; }

    public Task<ReaderExamHints?> PageHintsAsync(int page, bool askModel, CancellationToken ct = default) =>
        PageHints?.Invoke(page, askModel, ct) ?? Task.FromResult<ReaderExamHints?>(null);

    public Task<ReaderExamHints?> FileHintsAsync(IProgress<int>? progress, CancellationToken ct = default) =>
        FileHints?.Invoke(progress, ct) ?? Task.FromResult<ReaderExamHints?>(null);
}

/// <summary>Design 47, 3-2: what the material says about being examined, under an explanation and for the whole file.</summary>
internal static partial class Program
{
    private static ReaderExchange RunReaderAction(ReaderViewModel vm, string id)
    {
        var before = vm.Exchanges.Count;
        vm.SelectRectangle(0.1, 0.1, 0.5, 0.5);
        vm.QuickButtons.First(b => b.Id == id).RunCommand.Execute(null);
        PumpUntil(() => vm.Exchanges.Count == before + 1, "the result");
        return vm.Exchanges[^1];
    }

    private static void ExamHintTests()
    {
        Test("exam_hints_under_an_explanation_jump_to_their_page_and_a_page_without_one_shows_nothing", (_, _) =>
        {
            var areas = new List<string>();
            var stub = new QuickReader { Places = (page, quote) => { areas.Add($"{page}:{quote}"); return [new PageArea(0.1, 0.1, 0.4, 0.2)]; } };
            var vm = QuickReaderVm(stub);
            var plain = RunReaderAction(vm, ReaderActionIds.Explain);
            stub.PageHints = (_, _, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([]));
            var none = RunReaderAction(vm, ReaderActionIds.Explain);
            Check(!plain.HasHints && !none.HasHints && none.HintHeading.Length == 0 && none.HintMore.Length == 0, "a page that says nothing got a line");

            stub.PageHints = (page, _, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([new ReaderExamHint(page, "This is likely\nto be tested.", true)]));
            var said = RunReaderAction(vm, ReaderActionIds.Explain);
            PumpUntil(() => said.HasHints, "the hint");
            var row = said.HintRows.Single();
            Check(row.Line == string.Format(Localizer.Get("Reader.Hints.Line"), "This is likely to be tested.", 1) && !said.HasHintHeading, "the line: " + row.Line);
            row.JumpCommand.Execute(null);
            Check(areas.SequenceEqual(["1:This is likely\nto be tested."]) && vm.SourceAreas.Count == 1, "the press did not go to the sentence: " + string.Join("|", areas));
            Check(!RunReaderAction(vm, ReaderActionIds.Translate).HasHints, "a translation got a hint");
        });

        Test("exam_hints_nobody_judged_carry_the_heading_three_at_most_and_follow_the_language", (_, _) =>
        {
            Localizer.SetLanguage(Localizer.Chinese);
            var stub = new QuickReader();
            stub.PageHints = (page, _, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints(Enumerable.Range(1, 5).Select(i => new ReaderExamHint(page, $"必考 {i}", false)).ToList()));
            var vm = QuickReaderVm(stub);
            var said = RunReaderAction(vm, ReaderActionIds.Deep);
            PumpUntil(() => said.HasHints, "the hints");
            Check(said.HintRows.Count == 3 && said.HintHeading == Localizer.Get("Reader.Hints.Unsure"), "heading or rows: " + said.HintHeading);
            Check(said.HintMore == string.Format(Localizer.Get("Reader.Hints.More"), 2, Localizer.Get("Reader.Hints.Find")), "the rest is not said: " + said.HintMore);
            Check(said.HintRows[0].Line == "『必考 1』（第 1 页）", "not in Chinese: " + said.HintRows[0].Line);
            Localizer.SetLanguage(Localizer.English);
            vm.RefreshText();
            Check(said.HintRows[0].Line == "\"必考 1\" (page 1)" && said.HintHeading.StartsWith("These sentences", StringComparison.Ordinal), "not in English: " + said.HintRows[0].Line);
        });

        Test("exam_hints_a_new_question_stops_the_model_and_the_plain_ones_still_show", (_, _) =>
        {
            var stub = new QuickReader();
            var asked = new List<bool>();
            stub.PageHints = async (page, model, ct) =>
            {
                lock (asked) asked.Add(model);
                if (model) await Task.Delay(Timeout.Infinite, ct);
                return new ReaderExamHints([new ReaderExamHint(page, "必考的一句", false)]);
            };
            var vm = QuickReaderVm(stub);
            var first = RunReaderAction(vm, ReaderActionIds.Explain);
            PumpUntil(() => { lock (asked) return asked.Count == 1; }, "the first look");
            Check(!first.HasHints, "a hint before the model answered");
            RunReaderAction(vm, ReaderActionIds.Translate);
            PumpUntil(() => first.HasHints, "the plain hint");
            Check(asked.SequenceEqual([true, false]) && first.HintRows.Single().Quote == "必考的一句", "asked: " + string.Join(",", asked));
        });

        Test("exam_hints_whole_file_lists_says_none_and_what_was_left_out", (_, _) =>
        {
            var stub = new QuickReader();
            var vm = QuickReaderVm(stub);
            Check(!vm.ShowHints && vm.ShowLogEmpty, "the list is there before it is asked for");
            void Find() { vm.FindHintsCommand.Execute(null); PumpUntil(() => !vm.IsFinding, "the whole file"); }

            stub.FileHints = (_, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([], 4));
            Find();
            Check(vm.ShowHints && !vm.ShowLogEmpty && vm.HintsNoneText == Localizer.Get("Reader.Hints.None") && !vm.HasHintsLeftOut && !vm.HasSureHints && !vm.HasUnsureHints, "none: " + vm.HintsNoneText);

            stub.FileHints = (_, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([], 0, 5));
            Find();
            Check(vm.HintsNoneText == Localizer.Get("Reader.Hints.NoText") && !vm.HasHintsLeftOut, "a file with no words says it has no hint: " + vm.HintsNoneText);

            stub.FileHints = (_, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([new(2, "必考", true), new(4, "期末里有人丢分", false)], 60, 2, 7));
            Find();
            Check(vm.SureHints.Single() is { Page: 2 } first && first.Line == string.Format(Localizer.Get("Reader.Hints.Sentence"), "必考", 2) && vm.UnsureHints.Single().Page == 4 && !vm.HasHintsNone, "the two kinds are mixed");
            Check(vm.HintsLeftOut.Contains("60") && vm.HintsLeftOut.Contains('7') && vm.HintsLeftOut.Contains(string.Format(Localizer.Get("Reader.Hints.Pictures"), 2)), "left out: " + vm.HintsLeftOut);
            vm.SureHints.Single().JumpCommand.Execute(null);
            Check(vm.CurrentPage == 2, "the press did not go to page 2");
            vm.CloseHintsCommand.Execute(null);
            Check(!vm.ShowHints && vm.ShowLogEmpty, "closed, but still there");
        });

        Test("exam_hints_whole_file_can_be_cancelled_and_goes_with_the_file", (_, _) =>
        {
            var stub = new QuickReader();
            stub.FileHints = async (progress, ct) => { progress?.Report(3); await Task.Delay(Timeout.Infinite, ct); return null; };
            var vm = QuickReaderVm(stub);
            vm.FindHintsCommand.Execute(null);
            Check(vm.IsFinding && vm.ShowHints && !vm.FindHintsCommand.CanExecute(null), "not looking");
            PumpUntil(() => vm.FindingText == string.Format(Localizer.Get("Reader.Hints.Finding"), 3), "how far it is");
            vm.CancelFindCommand.Execute(null);
            PumpUntil(() => !vm.IsFinding, "the cancel");
            Check(!vm.ShowHints && vm.FindHintsCommand.CanExecute(null), "a cancelled search left something");

            stub.FileHints = (_, _) => Task.FromResult<ReaderExamHints?>(new ReaderExamHints([new(2, "必考", true)], 4));
            vm.FindHintsCommand.Execute(null);
            PumpUntil(() => vm.HasSureHints, "the list");
            vm.OpenPreview("other.pdf");
            Check(!vm.ShowHints && !vm.HasSureHints, "another file shows the hints of the last one");
        });

        Test("exam_hints_button_and_list_fit_their_columns_in_both_languages", (vm, w) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(language);
                var demo = new DemoReaderService { Hints = [new(2, "Students lose marks on the wrap-around in every final, so practise it until you can draw it from memory.", true), new(5, "小测里每次都有一道类似的。", false)] };
                var reader = new ReaderViewModel(() => demo);
                reader.OpenPreview("demo.pdf");
                reader.FindHintsCommand.Execute(null);
                PumpUntil(() => reader.HasSureHints && reader.HasUnsureHints, "the list");
                Check(reader.SureHints.Single().Line.Contains("wrap-around", StringComparison.Ordinal), "the sentence is not shown");
            }

            var page = new ReaderPage();
            foreach (var name in new[] { "ReaderFindHints", "ReaderHintClose", "ReaderHintCancel" })
                Check(page.FindControl<Button>(name) is not null, name + " is not on the page");
        });
    }
}
