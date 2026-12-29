using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 33, 7.2 item 1: the mind-map node card (N1).</summary>
internal static partial class Program
{
    private static (ReaderExchange Map, MindMapCanvas Canvas, DemoReaderService Service) OpenDemoMap(ShellViewModel vm, ShellWindow w)
    {
        vm.Reader.OpenPreview("demo.pdf");
        vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
        vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
        var map = vm.Reader.Exchanges.Last();
        vm.Reader.OpenMapCommand.Execute(map);
        Pump();
        var canvas = w.GetVisualDescendants().OfType<MindMapCanvas>().First(c => c.Name == "ReaderMapCanvas");
        var service = (DemoReaderService)typeof(ReaderViewModel)
            .GetField("_service", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(vm.Reader)!;
        return (map, canvas, service);
    }

    /// <summary>A real click (headless mouse) on the middle of a box of the canvas.</summary>
    private static void ClickBox(ShellWindow w, MindMapCanvas canvas, MindMapBox box)
    {
        var at = canvas.TranslatePoint(box.Bounds.Center, w) ?? default;
        w.MouseMove(at);
        w.MouseDown(at, MouseButton.Left);
        w.MouseUp(at, MouseButton.Left);
        Pump();
    }

    private static void NodeCardTests()
    {
        Test("node_card_asks_once_per_node_cancels_the_previous_and_closes_before_the_map", (vm, w) =>
        {
            var (_, canvas, service) = OpenDemoMap(vm, w);
            var calls = 0;
            var held = new TaskCompletionSource<ReaderNodeResult?>();
            var cancelled = 0;
            service.NodeOverride = (request, ct) =>
            {
                calls++;
                if (calls == 1)
                {
                    ct.Register(() => { cancelled++; held.TrySetCanceled(ct); });
                    return held.Task;
                }

                var node = request.Path.Split(" › ")[^1];
                return Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.Ok,
                    [new ReaderNodePoint("P " + node, node, true), new ReaderNodePoint("Q " + node, "", false)], "", false));
            };
            Check(calls == 0 && !vm.Reader.MapView.CardOpen, "a call or a card before any click");
            var picture = canvas.Picture!;
            var second = picture.Boxes.Where(b => b.Level == 2).ToList();
            var third = picture.Boxes.First(b => b.Level == 3);
            var card = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReaderMapNodeCard");

            ClickBox(w, canvas, second[0]);
            PumpUntil(() => calls == 1, "the first click's call"); // it starts on another thread, late on a busy computer
            Check(calls == 1 && vm.Reader.MapView.CardBusy && card.IsEffectivelyVisible, $"the first click: {calls} calls, busy {vm.Reader.MapView.CardBusy}");
            Check(ReferenceEquals(canvas.Selected, second[0].Node), "the clicked node is not the selected one");
            ClickBox(w, canvas, second[1]);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the second node's card");
            Check(calls == 2 && cancelled == 1, $"another node: {calls} calls, {cancelled} cancelled");
            Check(vm.Reader.MapView.CardRows.Count == 2 && vm.Reader.MapView.CardRows[0].IsFound && vm.Reader.MapView.CardRows[1].IsMissing,
                "the card does not show one found and one missing point");
            Check(vm.Reader.MapView.CardLabel == string.Format(Localizer.Get("Reader.Evidence.Checked"), 1, 2, vm.Reader.MapView.Exchange!.Page),
                $"label '{vm.Reader.MapView.CardLabel}'");
            var path = vm.Reader.MapView.CardPath;
            Check(path.Contains(second[1].Node.Text) && path.Contains(picture.Boxes.First(b => b.Level == 1).Node.Text),
                $"path '{path}' misses the node or the model's root");
            ClickBox(w, canvas, second[1]);
            Check(calls == 2, "the same node again called the model");
            ClickBox(w, canvas, third);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the third-level card");
            Check(calls == 3 && vm.Reader.MapView.CardTitle == third.Node.Text, "a third-level node is not clickable");
            ClickBox(w, canvas, second[1]);
            Check(calls == 3 && vm.Reader.MapView.CardRows.Count == 2, "the cached card was asked for again");
            Check(vm.Reader.MapView.CardCopyText.Contains("P " + second[1].Node.Text) && vm.Reader.MapView.CardCopyText.Contains(vm.Reader.MapView.CardLabel),
                "the copy text misses a point or the label");

            vm.CloseTopmost();
            Check(!vm.Reader.MapView.CardOpen && vm.Reader.MapView.IsOpen, "Esc did not close the card before the map");
            Check(canvas.Selected is null, "the selected border stays after the card closed");
            vm.CloseTopmost();
            Check(!vm.Reader.MapView.IsOpen && vm.Reader.IsOpen, "the second Esc did not close the map");
            vm.Reader.Close();
        });

        Test("node_card_is_asked_for_in_the_language_chosen_for_the_map", (vm, w) =>
        {
            string? asked = null;
            foreach (var (map, language, wanted) in new[] { ("zh", "auto", "zh"), (null, "zh", "zh"), ("en", "zh", "en"), ("both", "zh", "") })
            {
                vm.Reader.LoadReadingPreferences = () => new ReadingPreferences(language, "standard", true, true, map);
                var (_, canvas, service) = OpenDemoMap(vm, w);
                asked = null;
                service.NodeOverride = (request, _) =>
                {
                    asked = request.Language;
                    return Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.Ok, [new ReaderNodePoint("P", "P", true)], "", false));
                };
                ClickBox(w, canvas, canvas.Picture!.Boxes.First(b => b.Level == 2));
                PumpUntil(() => asked is not null && !vm.Reader.MapView.CardBusy, "the card");
                Check(asked == wanted, $"map {map}, answers {language}: the card was asked for in '{asked}'");
                vm.Reader.Close();
                Pump();
            }
        });

        Test("node_card_a_point_in_another_language_is_a_possible_sentence_that_can_be_shown_and_is_counted_apart", (vm, w) =>
        {
            var (_, canvas, service) = OpenDemoMap(vm, w);
            const string quote = "Push adds an item to the top.";
            service.NodeOverride = (_, _) => Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.Ok,
                [new ReaderNodePoint("压栈 push", quote, true), new ReaderNodePoint("新元素放在顶上", quote, false, true), new ReaderNodePoint("先看清楚再动手", "", false)], "", false));
            ClickBox(w, canvas, canvas.Picture!.Boxes.First(b => b.Level == 2));
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the card");
            var map = vm.Reader.MapView;
            Check(map.CardRows[1] is { IsPossible: true, IsFound: false, IsCrossLanguage: false, HasSentence: true } row
                  && row.Line == string.Format(Localizer.Get("Reader.Evidence.Possible"), quote), $"the possible row says '{map.CardRows[1].Line}'");
            Check(map.CardLabel == EvidenceLanguage.Counted(1, 1, 1, 3, map.Exchange!.Page) && map.CardLabel.Contains(string.Format(Localizer.Get("Reader.Evidence.PossibleCount"), 1)), $"label '{map.CardLabel}'");
            Pump();
            var buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ReaderMapNodeShow" && b.IsEffectivelyVisible).ToList();
            Check(buttons.Count == 2 && buttons.All(b => b.IsEffectivelyEnabled), $"{buttons.Count(b => b.IsEffectivelyEnabled)} rows can be shown on the page, not both");
            Check(map.CardCopyText.Contains(map.CardRows[1].Line), "the copy leaves the possible sentence out");
            // 12-24: nothing is written under a point in another language with no sentence, on the card or in the copy
            Check(map.CardRows[2] is { IsCrossLanguage: true, HasGreyLine: false } && map.CardCopyText.Split('\n').All(l => l.Trim().Length > 0), $"'{map.CardRows[2].Line}' in '{map.CardCopyText}'");
            vm.CloseTopmost(); vm.CloseTopmost();
            vm.Reader.Close();
        });

        Test("node_card_with_names_only_shows_the_pages_own_sentences_and_says_so", (vm, w) =>
        {
            var (_, canvas, service) = OpenDemoMap(vm, w);
            var page = new ReaderNodeResult(ReaderNodeStatuses.Ok, [new ReaderNodePoint("Pop removes the top item.", "Pop removes the top item.", true, FromPage: true)], "", false);
            var written = new ReaderNodeResult(ReaderNodeStatuses.Ok, [new ReaderNodePoint("出栈时取走最上面的一个", "Pop removes the top item.", true)], "", false);
            var next = page;
            service.NodeOverride = (_, _) => Task.FromResult<ReaderNodeResult?>(next);
            var card = vm.Reader.MapView;
            ClickBox(w, canvas, canvas.Picture!.Boxes.First(b => b.Level == 2));
            PumpUntil(() => card.HasCardRows);
            var row = card.CardRows.Single();
            Check(row is { IsFromPage: true, IsFound: false, HasSentence: true, HasGreyLine: true } && row.Line == string.Format(Localizer.Get("Reader.Node.FromPage"), card.Exchange!.Page),
                $"the line reads '{row.Line}'");
            Check(card.CardMessage == string.Format(Localizer.Get("Reader.Node.FromPageNote"), card.Exchange!.Page) && card.CardLabel.Length == 0,
                $"message '{card.CardMessage}', label '{card.CardLabel}'"); // nothing the model wrote, nothing counted as an AI summary
            Check(card.CardCopyText.Contains(card.CardMessage, StringComparison.Ordinal) && w.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ReaderMapNodeShow" && b.IsEffectivelyVisible),
                "the copy does not say whose words these are, or there is no way to the page");

            next = written;
            card.RegenerateNode();
            PumpUntil(() => card.CardIdle);
            Check(card.CardRows.Single().Text == "出栈时取走最上面的一个" && card.CardMessage.Length == 0, "points that were written did not take their place");
            next = page;
            card.RegenerateNode();
            PumpUntil(() => card.CardIdle);
            Check(card.CardRows.Single().Text == "出栈时取走最上面的一个" && card.CardMessage == string.Format(Localizer.Get("Reader.Node.Earlier"), Localizer.Get("Reader.Node.NoSentence")),
                $"the points written before were lost: '{card.CardRows.Single().Text}', '{card.CardMessage}'");

            // nothing to show at all: said, and asked again at the next click
            next = new ReaderNodeResult(ReaderNodeStatuses.NoSentence, [], "", false);
            var node = canvas.Picture!.Boxes.Last(b => b.Level == 2);
            ClickBox(w, canvas, node);
            PumpUntil(() => card.CardIdle);
            Check(card is { HasCardRows: false, HasCardMessage: true } && card.CardMessage == Localizer.Get("Reader.Node.NoSentence"), $"'{card.CardMessage}'");
            next = written;
            card.CloseCard();
            Pump();
            ClickBox(w, canvas, canvas.Picture!.Boxes.Last(b => b.Level == 2));
            PumpUntil(() => card.HasCardRows);
            Check(card.CardRows.Count == 1, "a card with nothing in it was kept");
        });

        Test("node_card_time_out_and_cancel_are_not_cached_regenerate_replaces", (vm, w) =>
        {
            var (_, canvas, service) = OpenDemoMap(vm, w);
            var calls = 0;
            var answer = ReaderNodeStatuses.TimedOut;
            service.NodeOverride = (_, _) =>
            {
                calls++;
                return Task.FromResult<ReaderNodeResult?>(answer == ReaderNodeStatuses.TimedOut
                    ? new ReaderNodeResult(ReaderNodeStatuses.TimedOut, [], "", false)
                    : new ReaderNodeResult(ReaderNodeStatuses.Ok, [new ReaderNodePoint("try " + calls, "", false)], "", false));
            };
            var box = canvas.Picture!.Boxes.First(b => b.Level == 2);
            ClickBox(w, canvas, box);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the timed-out card");
            Check(vm.Reader.MapView.CardMessage == Localizer.Get("Reader.Node.TimedOut") && !vm.Reader.MapView.HasCardRows, $"K5 missing: '{vm.Reader.MapView.CardMessage}'");
            vm.Reader.MapView.CloseCard();

            // R17: what was finished in time is shown with K5 under it, and the next click asks again
            var inTime = service.NodeOverride;
            service.NodeOverride = (_, _) => Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.TimedOut,
                [new ReaderNodePoint("in time", "a sentence of the page", true)], "", false));
            ClickBox(w, canvas, box);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the card with one point in time");
            Check(vm.Reader.MapView.CardRows.Single().Text == "in time" && vm.Reader.MapView.CardMessage == Localizer.Get("Reader.Node.TimedOut")
                  && vm.Reader.MapView.CanCopyNode, $"a point finished in time is not shown with K5: '{vm.Reader.MapView.CardMessage}'");
            vm.Reader.MapView.CloseCard();
            service.NodeOverride = inTime;
            answer = ReaderNodeStatuses.Ok;
            ClickBox(w, canvas, box);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the second try");
            Check(calls == 2 && vm.Reader.MapView.CardRows.Single().Text == "try 2", "a timed-out card was kept in the cache");
            vm.Reader.MapView.RegenerateNodeCommand.Execute(null);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "regenerate");
            vm.Reader.MapView.CloseCard();
            ClickBox(w, canvas, box);
            Check(calls == 3 && vm.Reader.MapView.CardRows.Single().Text == "try 3", "regenerate did not replace the cached card");

            // asked again and nothing came (out of time, stopped): the points already there stay, with the reason under them
            answer = ReaderNodeStatuses.TimedOut;
            vm.Reader.MapView.RegenerateNodeCommand.Execute(null);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "regenerate out of time");
            Check(calls == 4 && vm.Reader.MapView.CardRows.Single().Text == "try 3" && vm.Reader.MapView.CanCopyNode
                  && vm.Reader.MapView.CardMessage == string.Format(Localizer.Get("Reader.Node.Earlier"), Localizer.Get("Reader.Node.TimedOut")),
                $"a redo out of time took the points away: '{vm.Reader.MapView.CardMessage}'");
            service.NodeOverride = (_, ct) => { var wait = new TaskCompletionSource<ReaderNodeResult?>(); ct.Register(() => wait.TrySetCanceled(ct)); return wait.Task; };
            vm.Reader.MapView.RegenerateNodeCommand.Execute(null);
            Check(vm.Reader.MapView.CardBusy && !vm.Reader.MapView.HasCardRows, "the redo did not start");
            vm.Reader.MapView.CancelNodeCommand.Execute(null);
            Pump();
            Check(!vm.Reader.MapView.CardBusy && vm.Reader.MapView.CardRows.Single().Text == "try 3"
                  && vm.Reader.MapView.CardMessage == string.Format(Localizer.Get("Reader.Node.Earlier"), Localizer.Get("Reader.Node.Cancelled")),
                $"a stopped redo took the points away: '{vm.Reader.MapView.CardMessage}'");

            var held = new TaskCompletionSource<ReaderNodeResult?>();
            service.NodeOverride = (_, ct) => { ct.Register(() => held.TrySetCanceled(ct)); return held.Task; };
            ClickBox(w, canvas, canvas.Picture!.Boxes.Where(b => b.Level == 2).ElementAt(1));
            vm.Reader.MapView.CancelNodeCommand.Execute(null);
            Pump();
            Check(!vm.Reader.MapView.CardBusy && vm.Reader.MapView.CardMessage == Localizer.Get("Reader.Node.Cancelled"), "取消 did not stop the card");

            // a run that stops by itself: the card stops turning and says so
            vm.Reader.MapView.CloseCard();
            service.NodeOverride = (_, _) => Task.FromException<ReaderNodeResult?>(new TaskCanceledException());
            ClickBox(w, canvas, canvas.Picture!.Boxes.Where(b => b.Level == 2).ElementAt(1));
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the card of a run that stopped by itself");
            Check(vm.Reader.MapView.CardMessage == Localizer.Get("Reader.Node.Cancelled"), $"a run that stopped by itself says '{vm.Reader.MapView.CardMessage}'");
            vm.Reader.Close();
        });

        Test("node_card_added_root_is_not_clickable_and_the_saved_picture_has_no_border", (vm, w) =>
        {
            var (map, canvas, service) = OpenDemoMap(vm, w);
            var calls = 0;
            service.NodeOverride = (_, _) => { calls++; return Task.FromResult<ReaderNodeResult?>(new ReaderNodeResult(ReaderNodeStatuses.Empty, [], "", false)); };
            var root = canvas.Picture!.Boxes.First(b => b.Level == 1);
            Check(map.Map!.RootAdded == false && canvas.NodeAt(root.Bounds.Center) is not null, "the demo's own root should be clickable");
            ClickBox(w, canvas, root);
            PumpUntil(() => !vm.Reader.MapView.CardBusy, "the root's card");
            Check(calls == 1 && vm.Reader.MapView.CardMessage == string.Format(Localizer.Get("Reader.Node.Empty"), map.Page, root.Node.Text),
                $"K4 missing: '{vm.Reader.MapView.CardMessage}'");
            var before = ReaderPage.RenderMap(map.Map.Root, vm.Reader.MapView.Label);
            vm.Reader.MapView.CloseCard();
            Pump();
            var after = ReaderPage.RenderMap(map.Map.Root, vm.Reader.MapView.Label);
            Check(before.SequenceEqual(after), "the saved picture differs with a node selected");
            Check(canvas.NodeAt(new Point(1, 1)) is null, "an empty place gave a node");

            // a map whose root the program added: its root is not clickable, the path leaves it out
            var added = MindMapOutline.Parse("- One\n  - One a\n- Two\n  - Two a", "Added root")!;
            Check(added.RootAdded, "the parse did not add a root");
            var exchange = new ReaderExchange(3, "q", "a") { ActionId = ReaderActionIds.MindMap, Map = added, DocumentTitle = "f" };
            vm.Reader.MapView.Open(exchange);
            Pump();
            Check(!vm.Reader.MapView.CanSelect(added.Root, 1), "the added root is clickable");
            var leaf = added.Root.Children[0].Children[0];
            Check(vm.Reader.MapView.PathOf(leaf) == "One › One a", $"path '{vm.Reader.MapView.PathOf(leaf)}'");
            vm.Reader.MapView.Close();
            vm.Reader.Close();
        });
    }
}
