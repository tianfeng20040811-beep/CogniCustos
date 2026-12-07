using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 14, 5.5 (P2): the mind-map canvas.</summary>
internal static partial class Program
{
    private static void MapViewTests()
    {
        Test("mind_map_layout_goes_left_to_right_without_overlap", (_, _) =>
        {
            var map = MindMapOutline.Parse(DemoReaderService.DemoOutline(), "f")!;
            var picture = MindMapLayout.Compute(map.Root, (text, level) => new Size(Math.Min(MindMapLayout.MaxWidth(level), 20 + text.Length * 7), 32));
            var boxes = picture.Boxes;
            Check(boxes.Count == map.NodeCount && picture.Links.Count == map.NodeCount - 1, $"{boxes.Count} boxes, {picture.Links.Count} links");
            for (var i = 0; i < boxes.Count; i++)
                for (var j = i + 1; j < boxes.Count; j++)
                    Check(!boxes[i].Bounds.Intersects(boxes[j].Bounds), $"'{boxes[i].Node.Text}' overlaps '{boxes[j].Node.Text}'");
            foreach (var box in boxes)
            {
                Check(box.Bounds.Right <= picture.Size.Width && box.Bounds.Bottom <= picture.Size.Height && box.Bounds.X >= 0 && box.Bounds.Y >= 0,
                    $"'{box.Node.Text}' is outside the picture");
                foreach (var child in box.Node.Children)
                    Check(boxes.First(b => ReferenceEquals(b.Node, child)).Bounds.X > box.Bounds.Right, $"'{child.Text}' is not right of its parent");
            }
        });

        Test("mind_map_view_zooms_between_half_and_double_and_closes", (vm, w) =>
        {
            vm.Reader.OpenPreview("demo.pdf");
            vm.Reader.SelectRectangle(0.1, 0.2, 0.7, 0.4);
            vm.Reader.RunQuickAsync(vm.Reader.QuickButtons.First(b => b.Id == ReaderActionIds.MindMap)).GetAwaiter().GetResult();
            var map = vm.Reader.Exchanges.Single();
            vm.Reader.OpenMapCommand.Execute(map);
            Pump();
            var panel = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ReaderMapPanel");
            var canvas = w.GetVisualDescendants().OfType<MindMapCanvas>().First();
            Check(panel.IsEffectivelyVisible && canvas.Picture is { Boxes.Count: 10 }, "the map panel did not open with the map");
            for (var i = 0; i < 20; i++) vm.Reader.MapView.ZoomInCommand.Execute(null);
            Check(vm.Reader.MapView.Zoom == 2.0 && vm.Reader.MapView.ZoomText == "200%", $"zoom in stopped at {vm.Reader.MapView.Zoom}");
            for (var i = 0; i < 30; i++) vm.Reader.MapView.ZoomOutCommand.Execute(null);
            Check(vm.Reader.MapView.Zoom == 0.5, $"zoom out stopped at {vm.Reader.MapView.Zoom}");
            vm.Reader.MapView.ResetCommand.Execute(null);
            Check(vm.Reader.MapView.Zoom == 1, "reset is not 100%");
            var png = ReaderPage.RenderMap(map.Map!.Root, vm.Reader.MapView.Label);
            Check(png.Length > 1000 && png[1] == (byte)'P', "the saved picture is not a PNG");
            vm.CloseTopmost();
            Check(!vm.Reader.MapView.IsOpen && vm.Reader.IsOpen, "Esc should close the map before the reader");
            vm.Reader.Close();
        });
    }
}
