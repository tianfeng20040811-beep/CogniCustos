using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

internal static partial class Program
{
    /// <summary>12-17 real-window check: the reminder cards covered the search list on Today; they make way while it is open.</summary>
    private static void SearchListOverRemindersTests()
    {
        Test("search_list_is_not_covered_by_the_reminder_cards_and_they_come_back", (_, w) =>
        {
            var source = new RecordingSource();
            var now = DateTime.Today.AddHours(14).AddMinutes(50);
            source.Due.Add(new ReminderNotice("entry:1:t15", ReminderCard.BlockKind, "Lecture", DateTime.Today.AddHours(15),
                DateTime.Today.AddHours(16), ReminderNotice.Soon, "entry:1", Priority: 10));
            for (var i = 1; i <= 8; i++)
                source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Pending, $"Waiting item {i:00}", string.Empty, $"q{i}"));
            var shell = new ShellViewModel(source, () => now);
            shell.CheckReminders(now);
            w.DataContext = shell;
            Pump();

            var layer = Find<StackPanel>(w, "ReminderLayer");
            var stack = Find<ItemsControl>(w, "ReminderStack");
            Check(stack.IsEffectivelyVisible && shell.DueReminders.Count == 1, "the reminder card is not shown to start with");
            var card = Rect(stack, w);

            shell.Search.Focused = true;
            shell.Search.Query = "Waiting item";
            Await(shell.Search.RunAsync());
            Pump();
            var panel = Find<Border>(w, "SearchPanel");
            Check(panel.IsEffectivelyVisible, "the search list did not open");
            var list = Rect(panel, w);
            var both = list.Intersect(card);
            Check(both.Width > 0 && both.Height > 0, "the test does not put the list where the card stands");
            using (w.CaptureRenderedFrame()) { } // hit testing reads the last rendered frame; none was drawn since the list opened
            var hit = w.InputHitTest(both.Center) as Visual;
            Check(hit is not null && (hit == panel || hit.GetVisualAncestors().Contains(panel)),
                $"a click where the card stood reaches {hit?.GetType().Name ?? "nothing"} in {string.Join(" < ", hit?.GetVisualAncestors().OfType<Control>().Where(c => c.Name is { Length: > 0 }).Select(c => c.Name).Take(4) ?? [])}, not the search list");
            Check(!layer.IsEffectivelyVisible, "the reminder cards stay over the search list");

            shell.Search.Escape();
            Pump();
            Check(!panel.IsEffectivelyVisible && stack.IsEffectivelyVisible, "the reminder card did not come back when the list closed");
        });
    }
}
