using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 33, 7.2 items 2 to 4: the answer approach drawn as a flow (N2).</summary>
internal static partial class Program
{
    private static (ReaderExchange Flow, DemoReaderService Service) RunDemoFlow(ShellViewModel vm, Func<string, ReaderActionResult?>? reply = null)
    {
        vm.Reader.OpenPreview("demo.pdf");
        var service = (DemoReaderService)typeof(ReaderViewModel)
            .GetField("_service", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm.Reader)!;
        service.ActionOverride = reply;
        vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
        vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.Approach)).GetAwaiter().GetResult();
        Pump();
        return (vm.Reader.Exchanges.Last(), service);
    }

    private static void FlowTests()
    {
        Test("answer_flow_reads_numbers_dashes_and_step_lines_keeps_three_to_six_and_drops_the_example", (_, _) =>
        {
            var mixed = AnswerFlow.Parse("开场白不算\n1. 审题\n- 写起始状态\n步骤 3：一步一行\nStep 4: check\n**5.** 写结论");
            Check(mixed is { Count: 5 } && mixed[0] == "审题" && mixed[1] == "写起始状态" && mixed[2] == "一步一行" && mixed[3] == "check" && mixed[4] == "写结论",
                $"mixed list read as {string.Join(" | ", mixed ?? [])}");
            Check(AnswerFlow.Parse("1. 只有一步\n2. 两步") is null, "two steps must not make a flow");
            // 7.3 on 1.5B (12-10): details indented under step 4 are not steps, so step 5 is kept
            var nested = AnswerFlow.Parse("1. 审题\n2. 确定要点\n3. 作答顺序\n4. 写作步骤：\n   - 状态：三个\n   - 操作：出栈\n   - 操作：入栈\n5. 易丢分点");
            Check(nested is { Count: 5 } && nested[3] == "写作步骤：" && nested[4] == "易丢分点", $"nested list read as {string.Join(" | ", nested ?? [])}");
            var eight = AnswerFlow.Parse(string.Join("\n", Enumerable.Range(1, 8).Select(i => $"{i}. step number {i}")));
            Check(eight is { Count: 6 } && eight[5] == "step number 6", "eight steps must keep the first six");
            var example = AnswerFlow.Parse("1. 烧一壶水\n2. 往杯里放茶叶\n3. 倒水，等三分钟\n4. 审题\n5. 作答");
            Check(example is null, "the format example must be dropped (only two real steps are left)");
            var withExample = AnswerFlow.Parse("1. Boil a kettle of water\n2. Read the question\n3. Answer it\n4. Check it\n5. 审题");
            Check(withExample is { Count: 4 } && withExample[0] == "Read the question", "an example line was kept");
            var longStep = AnswerFlow.Parse("1. " + new string('长', 60) + "\n2. b\n3. c");
            Check(longStep is { } l && ReaderActionLimits.NameUnits(l[0]) <= AnswerFlow.MaxUnits && l[0].EndsWith('…'), "a long step was not cut at 80 units");
            Check(AnswerFlow.Parse("1. 审题\n2. 审题\n3. 作答\n4. 检查") is { Count: 3 }, "a repeated step was kept");
        });

        Test("flow_layout_goes_down_one_arrow_per_step_and_its_boxes_cannot_be_clicked", (_, _) =>
        {
            var map = AnswerFlow.ToMap(["审题", "写起始状态", "一步一行", "写结论"], "答题思路");
            var picture = MindMapLayout.ComputeFlow(map.Root, (text, level) => new Size(40 + text.Length * 7, level == 1 ? 32 : 46));
            var boxes = picture.Boxes;
            var overlap = boxes.SelectMany((a, i) => boxes.Skip(i + 1).Select(b => a.Bounds.Intersects(b.Bounds))).Any(x => x);
            Check(boxes.Count == 5 && !overlap && boxes.Zip(boxes.Skip(1)).All(p => p.Second.Bounds.Top >= p.First.Bounds.Bottom + MindMapLayout.FlowGap - 0.01),
                "the boxes overlap or do not go down one by one");
            Check(picture.Links.Count == 4 && picture.Links.All(k => k.Straight && k.To.Y > k.From.Y), "one straight downward link per step expected");
            Check(boxes[1].Shown == "1. 审题" && boxes[4].Shown == "4. 写结论" && boxes[0].Shown == "答题思路", "the program must number the steps");
            Check(Math.Abs(boxes[0].Bounds.Center.X - boxes[3].Bounds.Center.X) < 0.01, "the boxes are not on one axis");
            var canvas = new MindMapCanvas { Root = map.Root, Flow = true, Selectable = (_, _) => true };
            canvas.Measure(Size.Infinity);
            Check(canvas.Picture is { } p && p.Boxes.Count == 5 && canvas.NodeAt(p.Boxes[2].Bounds.Center) is null, "a flow box answered a click");
            Check(ReaderPage.RenderMap(map.Root, "AI", flow: true).Length > 1000, "the flow did not save as a picture");

            // design 33, R58: a found sentence beside step 2, 48 to the right of the steps, joined by a dashed line
            var quoted = MindMapLayout.ComputeFlow(map.Root, (text, level) => new Size(40 + text.Length * 7, level == 1 ? 32 : 46),
                new Dictionary<int, string> { [2] = "write the start state" });
            var stepsRight = quoted.Boxes.Where(b => b.Level == 2).Max(b => b.Bounds.Right);
            var quote = quoted.Boxes.Single(b => b.Level == 3);
            Check(quoted.Boxes.Count == 6 && quote.Node.Text == "write the start state" && Math.Abs(quote.Bounds.X - stepsRight - MindMapLayout.QuoteGap) < 0.01
                  && Math.Abs(quote.Bounds.Top - quoted.Boxes[2].Bounds.Top) < 0.01, "the sentence box is not beside step 2");
            Check(quoted.Links.Count(k => k.Dashed) == 1 && quoted.Links.Count(k => k.Straight) == 4 && quoted.Size.Width > picture.Size.Width,
                "the sentence is not joined by one dashed line or the picture did not grow");
        });

        Test("approach_opens_as_a_flow_chart_with_its_label_title_and_numbered_copy", (vm, w) =>
        {
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                vm.SetLanguageCommand.Execute(language);
                var (flow, _) = RunDemoFlow(vm);
                Check(flow.IsFlow && flow.IsMap && vm.Reader.MapView.IsOpen && vm.Reader.MapView.IsFlow, $"{language}: the result did not open as a flow");
                Check(vm.Reader.MapView.Title == string.Format(Localizer.Get("Reader.Flow.Title"), flow.DocumentTitle, flow.Page)
                      && flow.OpenText == Localizer.Get("Reader.Flow.Open"), $"{language}: Q9 missing ('{vm.Reader.MapView.Title}')");
                Check(flow.EvidenceLabel == Localizer.Get("Reader.Flow.NotChecked") && vm.Reader.MapView.Label == flow.EvidenceLabel, $"{language}: Q5 is not the label");
                var steps = flow.Map!.Root.Children;
                Check(steps.Count == 4 && flow.Map.Root.Text == Localizer.Get("Reader.Quick.Name.approach") && flow.Map.RootAdded, $"{language}: the steps are not under Q1");
                Check(flow.Points.SequenceEqual(steps.Select(s => s.Text)), $"{language}: the steps are not what is looked up (R58)");
                Check(flow.CopyText.StartsWith("1. " + steps[0].Text + "\n2. ") && flow.CopyText.TrimEnd().EndsWith(flow.EvidenceLabel), $"{language}: the copy is not a numbered list");
                Check(ReaderExport.Txt(flow, new DateTime(2026, 12, 10)).Contains("4. " + steps[3].Text), $"{language}: the export is not a numbered list");
                var docx = ReaderDocx.Blocks(flow, false, new DateTime(2026, 12, 10));
                Check(docx.Count(b => b.Kind == DocxKind.Step) == 4 && docx.First(b => b.Kind == DocxKind.Step).Text == steps[0].Text,
                    $"{language}: the Word file does not list the four steps");
                var canvas = w.GetVisualDescendants().OfType<MindMapCanvas>().First(c => c.Name == "ReaderMapCanvas");
                Check(canvas.Flow && canvas.Picture is { } pic && pic.Links.All(k => k.Straight) && pic.Boxes.Count == 5, $"{language}: the canvas did not draw a flow");
                Check(!vm.Reader.MapView.CanSelect(steps[0], 2), $"{language}: a flow step could be selected");
                vm.Reader.Close();
                Pump();
            }
        });

        Test("approach_with_two_steps_shows_the_text_and_hidden_numbers_are_said", (vm, _) =>
        {
            var (two, _) = RunDemoFlow(vm, id => id == ReaderActionIds.Approach
                ? new ReaderActionResult(ReaderActionStatus.Ok, "先审题。然后作答。", "", "", 40, 40)
                : null);
            Check(!two.IsFlow && two.IsText && two.Notes.Contains(Localizer.Get("Reader.Flow.Unparsed")), "Q6 missing or a flow was drawn from two steps");
            vm.Reader.Close();
            var (hidden, _) = RunDemoFlow(vm, id => id == ReaderActionIds.Approach
                ? new ReaderActionResult(ReaderActionStatus.Ok, "1. 审题\n2. 写过程\n3. 结果是 ＿＿", "", "", 40, 40, HiddenNumbers: 1)
                : null);
            var said = string.Format(Localizer.Get("Reader.Flow.Hidden"), 1);
            Check(hidden.IsFlow && hidden.Notes.Contains(said), "Q7 missing");
            // ＿＿ says what it is wherever the text goes: copied, the three files, the note; and only when a number was hidden
            var day = new DateTime(2026, 12, 24);
            string[] Out(ReaderExchange e) => [e.CopyText, ReaderExport.Txt(e, day), ReaderExport.Md(e, day),
                string.Join("\n", ReaderDocx.Blocks(e, true, day).Select(b => b.Text)), e.NoteBody()];
            var ways = Out(hidden);
            Check(ways.All(t => t.Contains("＿＿") && t.Contains(said)), $"without Q7: {string.Join(",", ways.Select((t, i) => (t, i)).Where(p => !p.t.Contains(said)).Select(p => p.i))}");
            vm.Reader.Close();
            var (plain, _) = RunDemoFlow(vm);
            Check(Out(plain).All(t => !t.Contains(string.Format(Localizer.Get("Reader.Flow.Hidden"), 0)) && !t.Contains("＿＿")), "Q7 with no number hidden");
            vm.Reader.Close();
        });

        Test("approach_is_the_seventh_built_in_can_be_hidden_and_settings_name_its_form", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var defaults = ReaderActionDefaults.Set().Actions;
            Check(defaults.Count == 7 && defaults[^1] is { Id: ReaderActionIds.Approach, Form: ReaderActionForms.Flow } && ReaderActionLimits.MaxActions == 13,
                "approach is not the seventh built-in or the cap is not 13");
            var r = shell.Settings.Reader;
            var row = r.Rows.First(x => x.Id == ReaderActionIds.Approach);
            Check(row.FormLabel == Localizer.Get("Settings.Reader.Form.Flow") && row.BuiltIn, "the settings row does not say Q10");
            row.IsShown = false;
            shell.Reader.OpenPreview("demo.pdf");
            Check(shell.Reader.QuickButtons.All(b => b.Id != ReaderActionIds.Approach), "a hidden approach is still on the bar");
            shell.Reader.Close();
            foreach (var key in new[] { "Reader.Quick.Name.approach", "Reader.Flow.Checked", "Reader.Flow.NotChecked", "Reader.Flow.Unparsed",
                         "Reader.Flow.Hidden", "Reader.Flow.Title", "Reader.Flow.Open", "Settings.Reader.Form.Flow" })
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    shell.SetLanguageCommand.Execute(language);
                    Check(Localizer.Get(key) != key && Localizer.Get(key).Length > 0, $"{language}: {key} missing");
                }
        });
    }
}
