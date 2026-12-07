using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Review of 56f9952..e18d550 (12-07): B1, B2, B3, B4, B7, B8.</summary>
internal static partial class Program
{
    private static void ReviewFix1207Tests()
    {
        // B1: a side column opened again fits beside the other one, which grew while it was collapsed
        Test("review_b1_reopened_column_fits_beside_a_grown_one", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var grid = w.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "ReaderColumns");
            var total = grid.Bounds.Width;
            vm.Reader.ToggleColumnCommand.Execute("right");
            Pump();
            vm.Reader.DragLeftBar(5000, total);
            Pump();
            var grown = vm.Reader.Layout.LeftWidth;
            Check(grown > total - ReaderLayout.MinMiddle - ReaderLayout.DefaultRight, $"the left column did not grow past the room for both: {grown} of {total}");
            vm.Reader.ToggleColumnCommand.Execute("right");
            Pump();
            var l = grid.ColumnDefinitions[0].Width.Value;
            var m = grid.ColumnDefinitions[2].Width.Value;
            var r = grid.ColumnDefinitions[4].Width.Value;
            Check(vm.Reader.Layout.Collapsed == string.Empty, "the right column did not open");
            Check(m >= ReaderLayout.MinMiddle - 0.5, $"the page column was squeezed to {m}");
            Check(l + m + r + 2 * ReaderLayout.Gap <= total + 1, $"the columns overflow: {l} + {m} + {r} in {total}");
            Check(r >= ReaderLayout.DefaultRight - 0.5 && l < grown, $"the reopened column did not keep its width: left {l}, right {r}");
            vm.Reader.ResetBar("left");
            Check(vm.Reader.Layout.LeftWidth == ReaderLayout.DefaultLeft, $"a double-click did not go back to the default: {vm.Reader.Layout.LeftWidth}");
            vm.Reader.Close();
        });

        // B2: the map's Ctrl+wheel adds small deltas up to a notch like the page; a sideways swipe is no zoom
        Test("review_b2_map_wheel_adds_up_to_a_notch", (_, _) =>
        {
            double sum = 0;
            var steps = new[] { 0.3, 0.3, 0.3 }.Select(d => ReaderPage.WheelStep(ref sum, d)).ToList();
            Check(steps.All(s => s == 0), "a small touchpad delta zoomed");
            Check(ReaderPage.WheelStep(ref sum, 0) == 0, "Delta.Y 0 zoomed");
            Check(ReaderPage.WheelStep(ref sum, 0.3) == 1 && sum == 0, "four small deltas did not make one step");
            Check(ReaderPage.WheelStep(ref sum, 0.6) == 0 && ReaderPage.WheelStep(ref sum, -0.6) == 0 && ReaderPage.WheelStep(ref sum, -0.6) == -1,
                "a change of direction did not start again");
            Check(ReaderPage.WheelStep(ref sum, -1) == -1, "a full notch did not zoom at once");
        });

        // B3: an answer to a question asked in the old file does not land in the file opened meanwhile
        Test("review_b3_old_files_answer_is_dropped_after_another_opens", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var answer = new TaskCompletionSource<string>();
            source.ReaderAskOverride = () => answer.Task;
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            shell.Reader.OpenPreview("demo.pdf");
            Pump();
            shell.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            shell.Reader.Question = "what is this";
            shell.Reader.AskCommand.Execute(null);
            Pump();
            Check(shell.Reader.IsAsking, "the question did not start");
            source.ReaderAskOverride = null;
            shell.Reader.OpenPreview("other.pdf");
            Pump();
            answer.SetResult("OLD FILE ANSWER");
            Pump();
            Check(shell.Reader.Exchanges.All(e => !e.Answer.Contains("OLD FILE ANSWER")), "the old file's answer landed in the new file");
            Check(!shell.Reader.IsAsking, "the new file still looks busy");
            shell.Reader.Close();
        });

        // B4: number keys do nothing while the avatar's large picture covers the window
        Test("review_b4_number_keys_wait_while_the_avatar_picture_is_open", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderAsk").Focus();
            Pump();
            vm.Avatar.IsViewOpen = true;
            w.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
            Pump();
            Check(vm.Reader.Exchanges.Count == 0, "a key ran an action under the avatar picture");
            vm.Avatar.IsViewOpen = false;
            Pump();
            w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReaderAsk").Focus();
            w.KeyPress(Key.D2, RawInputModifiers.None, PhysicalKey.Digit2, "2");
            PumpUntil(() => vm.Reader.Exchanges.Count == 1, "the action of key 2 once the picture closed");
            vm.Reader.Close();
        });

        // B7: regenerate never leaves the excerpt without its label; a failed pass brings back the label and the button
        Test("review_b7_regenerate_keeps_the_excerpt_labelled_and_restores_it_on_failure", (_, w) =>
        {
            var source = new DemoShellDataSource();
            source.ReaderOutlineOverride = _ => Task.FromResult(new ReaderOutline("EXCERPT FROM THE FILE", [new ReaderSection(1, "One")], Excerpt: true));
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            var reader = shell.Reader;
            reader.OpenPreview("demo.pdf");
            PumpUntil(() => reader.SummaryMissing, "the excerpt and its label");
            Check(reader.Summary == "EXCERPT FROM THE FILE" && reader.SummaryMissingText == Localizer.Get("Reader.SummaryExcerpt"), "the excerpt is not labelled");
            // the reader keeps the service it was opened with, so the next pass is held through the same delegate
            var held = new TaskCompletionSource<ReaderOutline>();
            var service = (DemoReaderService)typeof(ReaderViewModel)
                .GetField("_service", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(reader)!;
            service.OutlineOverride = _ => held.Task;
            reader.RegenerateOutlineCommand.Execute(null);
            Pump();
            Check(reader.IsReading && !reader.SummaryMissing && !reader.HasSummary, $"the excerpt shows without its label while reading: '{reader.Summary}'");
            held.SetException(new InvalidOperationException("model failed"));
            PumpUntil(() => !reader.IsReading, "the failed pass");
            Pump();
            Check(reader.SummaryMissing && reader.Summary == "EXCERPT FROM THE FILE" && reader.SummaryMissingText == Localizer.Get("Reader.SummaryExcerpt"),
                $"after a failure the excerpt came back without its label: missing {reader.SummaryMissing}, '{reader.Summary}'");
            reader.Close();
        });

        // B8: the portal's promise names the daily read in both languages
        Test("review_b8_portal_promise_names_the_daily_read", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(lang);
                var promise = Localizer.Get("Portal.Can.4");
                Check(promise.Contains(Localizer.Get("Portal.Daily.Check")) && promise.Contains("8:00"), $"{lang}: {promise}");
            }
            Localizer.SetLanguage(Localizer.English);
        });
    }
}
