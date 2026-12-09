using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Global search (三层规划 十.2): the box on every main page, the panel, keys, recent searches, where a result goes.</summary>
internal static partial class Program
{
    private static void SearchTests()
    {
        Test("search_box_sits_top_right_on_every_main_page_without_touching_its_buttons", (vm, w) =>
        {
            foreach (var narrow in new[] { false, true })
            {
                vm.AssistantOpen = narrow;
                Pump();
                foreach (var page in new[] { NavPage.Today, NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Inbox, NavPage.Sandbox })
                {
                    vm.Navigate(page);
                    Pump();
                    var layer = Find<Panel>(w, "SearchLayer");
                    Check(layer.IsEffectivelyVisible, $"no search box on {page}");
                    var shown = narrow ? (Control)Find<Button>(w, "SearchGlassOnly") : Find<TextBox>(w, "SearchBox");
                    Check(shown.IsEffectivelyVisible, $"{(narrow ? "the magnifier" : "the box")} is not shown on {page}");
                    var box = Bounds(shown, w);
                    var area = Find<Grid>(w, "PageArea");
                    var hit = area.GetVisualDescendants().OfType<Control>()
                        .Where(c => c is Button or TextBlock or TextBox && c.IsEffectivelyVisible && c.Bounds.Width > 0
                                    && !layer.IsVisualAncestorOf(c) && c != layer)
                        .FirstOrDefault(c => Bounds(c, w).Intersects(box));
                    Check(hit is null, $"on {page} ({(narrow ? "narrow" : "wide")}) the box covers {hit?.GetType().Name} '{(hit as TextBlock)?.Text ?? hit?.Name}'");
                }
            }
        });

        Test("search_typing_groups_results_keys_move_and_enter_opens_the_task", (vm, w) =>
        {
            var s = vm.Search;
            s.Focused = true;
            s.Query = "SDLC";
            Await(s.RunAsync());
            Pump();
            Check(s.ShowResults && s.Groups.Count == 6, $"SDLC did not give six groups: {s.Groups.Count}");
            Check(s.Groups[0].Header == string.Format(Localizer.Get("Search.Group"), Localizer.Get("Search.Kind.Task"), 2), s.Groups[0].Header);
            Check(s.VisibleRows[0].IsSelected, "the first row is not chosen");
            Check(s.VisibleRows[1].IsLate && s.VisibleRows[1].SecondLine.Contains(string.Format(Localizer.Get("Search.Task.Late"), 1)), "an overdue task is not said");
            s.MoveSelection(1);
            Check(s.SelectedRow == s.VisibleRows[1], "Down did not move");
            s.MoveSelection(-1);
            s.Enter();
            Pump();
            Check(vm.CurrentPage == NavPage.Tasks && !s.PanelOpen, "Enter did not open the task page");
            s.Focused = false;
            s.Focused = true;
            Pump();
            Check(s.Query == "SDLC", "the words went after opening");
            s.Query = string.Empty;
            Check(s.ShowRecent && s.Recent[0].Term == "SDLC", "the opened search is not first in recent searches");
            s.Recent[0].RemoveCommand.Execute(null);
            Check(s.Recent.All(r => r.Term != "SDLC"), "one recent search was not removed");
            s.ClearRecentCommand.Execute(null);
            Check(s.Recent.Count == 0 && !s.ShowRecent, "clear did not remove them all");
        });

        Test("search_none_found_asks_the_assistant_and_esc_closes_then_clears", (vm, w) =>
        {
            var s = vm.Search;
            s.Focused = true;
            s.Query = "zebra";
            Await(s.RunAsync());
            Pump();
            Check(s.ShowNone && Find<StackPanel>(w, "SearchNone").IsEffectivelyVisible, "nothing found is not said");
            Check(Find<Button>(w, "SearchAsk").Content as string == string.Format(Localizer.Get("Search.Ask"), "zebra"), "no ask-the-assistant line");
            s.Escape();
            Check(!s.PanelOpen && s.Query == "zebra", "the first Esc did not only close the panel");
            s.Escape();
            Check(s.Query.Length == 0, "the second Esc did not clear the words");
            s.Query = "zebra";
            s.AskCommand.Execute(null);
            Pump();
            Check(vm.AssistantOpen && vm.Chat.Any(m => m.Text == "zebra"), "ask the assistant did not send the words");
        });

        Test("search_ctrl_f_focuses_and_the_narrow_magnifier_opens_in_place", (vm, w) =>
        {
            vm.FocusSearchCommand.Execute(null);
            Pump();
            Check(Find<TextBox>(w, "SearchBox").IsFocused, "Ctrl+F did not put the keyboard in the box");
            vm.AssistantOpen = true;
            Pump();
            Check(vm.Search.ShowGlassOnly && !vm.Search.ShowBox, "the narrow page does not show the magnifier only");
            vm.Search.GlassCommand.Execute(null);
            Pump();
            Check(vm.Search.ShowBox, "the magnifier did not open the box");
            vm.Search.Escape();
            vm.Search.Escape();
            Check(vm.Search.ShowGlassOnly, "Esc did not fold the box back");
            vm.OpenSettingsSection("Section.Privacy");
            vm.Search.Query = string.Empty;
            vm.FocusSearch();
            Check(!vm.Search.ShowBox || vm.SettingsOpen, "Ctrl+F works over the settings page");
        });

        Test("search_in_chinese_and_english_has_its_own_words", (vm, w) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var s = vm.Search;
                s.Query = "SDLC";
                Await(s.RunAsync());
                Pump();
                var ours = s.VisibleRows.Where(r => r.Result.Kind is SearchGroupKind.Task or SearchGroupKind.Calendar or SearchGroupKind.Notes);
                var words = string.Join(" ", s.Groups.Select(g => g.Header).Concat(ours.Select(r => r.SecondLine)))
                    + Localizer.Get("Search.Keys") + Localizer.Get("Search.Hint");
                var hasChinese = words.Any(c => c >= 0x4E00 && c <= 0x9FFF);
                Check(lang == Localizer.English ? !hasChinese : hasChinese, $"{lang}: {words}");
                Check(!words.Contains('!'), $"a key is missing: {words}");
            }
        });
    }

    /// <summary>Waits for a task that continues on the UI thread, pumping meanwhile.</summary>
    private static void Await(Task task)
    {
        var until = DateTime.Now.AddSeconds(20);
        while (!task.IsCompleted && DateTime.Now < until) Pump();
        Check(task.IsCompleted, "the search did not finish");
    }

    private static Rect Bounds(Control c, Visual root) =>
        c.TranslatePoint(new Point(0, 0), root) is { } at ? new Rect(at, c.Bounds.Size) : default;
}
