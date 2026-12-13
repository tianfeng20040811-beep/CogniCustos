using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 25, S7 (line B): the knowledge list row. In English at the smallest window the origin tag and the file-moved
/// warning ran past the row. T6 only measures text that neither wraps nor trims, and the warning now wraps, so this test
/// checks both pieces directly: inside the row, and every line of the warning no wider than the warning itself.
/// </summary>
internal static partial class Program
{
    private static void KnowledgeRowFitTests()
    {
        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var (code, state) in new[] { (Localizer.English, "knowledge-en"), (Localizer.Chinese, "knowledge-zh") })
        {
            var lang = code == Localizer.Chinese ? "zh" : "en";
            Test($"knowledge_row_tag_and_warning_stay_inside_the_row_{lang}_{width}x{height}", (_, _) =>
            {
                Localizer.SetLanguage(Localizer.English);
                var vm = new ShellViewModel();
                vm.ApplyLanguage(code);
                var window = new ShellWindow(vm) { Width = width, Height = height };
                window.Show();
                ShellScenarios.Apply(vm, state);
                for (var i = 0; i < 20; i++)
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(10);
                }

                try
                {
                    var origins = 0;
                    var warnings = 0;
                    var problems = new List<string>();
                    foreach (var tb in window.GetVisualDescendants().OfType<TextBlock>())
                    {
                        if (!tb.IsEffectivelyVisible || tb.Name is not ("KnowledgeRowOrigin" or "KnowledgeRowWarning")) continue;
                        if (tb.Name == "KnowledgeRowOrigin") origins++;
                        else warnings++;
                        var row = tb.GetVisualAncestors().OfType<Button>().First();
                        var r = Rect(tb, window);
                        var box = Rect(row, window);
                        if (r.Right > box.Right + 1 || r.Left < box.Left - 1)
                            problems.Add($"{tb.Name} runs past the row ({r.Left:0}-{r.Right:0} in {box.Left:0}-{box.Right:0})");
                        foreach (var line in tb.TextLayout.TextLines)
                            if (line.WidthIncludingTrailingWhitespace > tb.Bounds.Width + 1)
                                problems.Add($"{tb.Name} has a line of {line.WidthIncludingTrailingWhitespace:0} in {tb.Bounds.Width:0}");
                    }

                    foreach (var p in problems) Console.WriteLine("      " + p);
                    Check(origins > 0 && warnings > 0, $"the scenario shows origin tags ({origins}) and a warning ({warnings})");
                    Check(problems.Count == 0, $"{problems.Count} problem(s) (listed above)");
                }
                finally
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            });
        }
    }
}
