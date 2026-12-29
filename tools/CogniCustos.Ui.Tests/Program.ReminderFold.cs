using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 12-10 walk-through ruling: off the today page the reminder cards fold into a button after 10 seconds (or a click
/// elsewhere); new ones still pop up; on the today page they stay. Tested on the close-reading page at 1366x768 and 1280x720.
/// </summary>
internal static partial class Program
{
    private static void ReminderFoldTests()
    {
        // the buttons a student can see: not under the reader or settings when they are open
        static List<Button> PageButtons(ShellWindow w)
        {
            var vm = (ShellViewModel)w.DataContext!;
            return w.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 1 && b.Name != "ReminderFolded"
                            && !b.GetVisualAncestors().Any(a => a is Control { Name: "ReminderLayer" })
                            && (!vm.Reader.IsOpen || b.GetVisualAncestors().Any(a => a is Views.ReaderPage)))
                .ToList();
        }

        static List<Control> OutCards(ShellWindow w) => Find<ItemsControl>(w, "ReminderStack").GetVisualDescendants().OfType<Border>()
            .Where(b => b.DataContext is ReminderCard && b.GetVisualParent() is Avalonia.Controls.Presenters.ContentPresenter
                        && b.IsEffectivelyVisible && b.Bounds.Height > 1).Cast<Control>().ToList();

        static void Wait(double seconds)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                Pump();
                Thread.Sleep(20);
            }

            Pump();
        }

        foreach (var (width, height) in new[] { (1366, 768), (1280, 720) })
        {
            Test($"reminders_fold_on_the_reader_after_ten_seconds_and_cover_no_button_{width}x{height}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reader-reminder-zh");
                vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
                Pump();
                Check(vm.Reader.IsOpen && !vm.RemindersAtHome && vm.DueReminders.Count == 2, "the reader is not open with two reminders");
                // seen on the today page before the reader opened, they start folded; the button brings them out
                if (OutCards(w).Count == 0) vm.UnfoldRemindersCommand.Execute(null);
                Pump();
                Check(OutCards(w).Count == 2 && !vm.HasFoldedReminders, "the cards are not out on the reader");

                // the headless dispatcher runs no timers: check the 10 s timer is armed, then do what its tick does
                Check(vm.ImportantFoldPending == TimeSpan.FromSeconds(10), $"no 10 s fold waiting ({vm.ImportantFoldPending})");
                vm.FoldReminders();
                Pump();
                Check(OutCards(w).Count == 0 && vm.HasFoldedReminders && vm.ImportantFoldPending is null, $"the cards did not fold ({OutCards(w).Count} out)");
                var pill = Find<Button>(w, "ReminderFolded");
                Wait(0.2);
                var pillRect = Rect(pill, w);
                Check(pill.IsEffectivelyVisible && pillRect.Right <= w.Bounds.Width && pillRect.Top >= 0, $"the folded button is not on screen: {pillRect}");
                var texts = pill.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Check(texts.Contains(vm.FoldedRemindersText) && vm.FoldedReminderCount == 2, "the folded button does not say how many");
                foreach (var b in PageButtons(w))
                    Check(!Rect(b, w).Intersects(pillRect), $"the folded button {pillRect} covers a button {b.Name ?? b.GetType().Name} {Rect(b, w)}");

                // the button brings them back; a click elsewhere folds them again
                vm.UnfoldRemindersCommand.Execute(null);
                Pump();
                Check(OutCards(w).Count == 2 && !vm.HasFoldedReminders, "the folded button did not bring the cards back");
                var page = w.GetVisualDescendants().OfType<Control>().First(c => c.Name == "ReaderFileName");
                var at = Rect(page, w).Center;
                w.MouseDown(at, MouseButton.Left);
                w.MouseUp(at, MouseButton.Left);
                Pump();
                Check(OutCards(w).Count == 0 && vm.HasFoldedReminders, "a click elsewhere did not fold the cards");

                // on the today page they stay, and the button goes
                vm.Reader.CloseCommand.Execute(null);
                vm.NavigateCommand.Execute(NavPage.Today);
                Pump();
                Check(vm.RemindersAtHome && OutCards(w).Count == 2 && !vm.HasFoldedReminders && !pill.IsEffectivelyVisible,
                    "on the today page every card must be out and the folded button gone");
                Check(vm.ImportantFoldPending is null, "a fold is waiting on the today page");
                vm.FoldReminders();
                Pump();
                Check(OutCards(w).Count == 2, "cards folded on the today page");
            }, width, height);
        }

        foreach (var (width, height) in new[] { (1434, 900), (1280, 720) })
            Test($"reminders_beside_the_open_assistant_fold_on_the_today_page_and_the_week_is_whole_{width}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
                vm.AssistantOpen = false;
                vm.NavigateCommand.Execute(NavPage.Today);
                Pump();
                Check(OutCards(w).Count == 2 && vm.TodayMakesRoom, "with the assistant closed the cards stay beside the week");
                vm.AssistantOpen = true;
                Pump();
                Wait(0.1);
                SaveShot(w, $"walk_today_folded_{width}");
                var strip = Find<ScrollViewer>(w, "WeekStripScroll");
                Check(OutCards(w).Count == 0 && !vm.TodayMakesRoom, $"{OutCards(w).Count} cards are still out");
                Check(strip.Extent.Width <= strip.Viewport.Width + 0.5, $"the week is {strip.Extent.Width:0} wide in {strip.Viewport.Width:0}");
                var pill = Find<Button>(w, "ReminderPill");
                Check(pill.IsEffectivelyVisible && !Find<Button>(w, "ReminderFolded").IsEffectivelyVisible, "one button stands for the reminders, the page's own");

                void Press() { var at = Rect(pill, w).Center; Wait(0.6); /* longer than a double press, whose second half the window ignores */ w.MouseDown(at, MouseButton.Left); w.MouseUp(at, MouseButton.Left); Pump(); Wait(0.1); }
                Press();
                SaveShot(w, $"walk_today_out_{width}");
                Check(OutCards(w).Count == 2 && !vm.Today.IsListOpen && vm.ImportantFoldPending is null, $"the button did not bring the same cards out to stay ({OutCards(w).Count})");
                Check(OutCards(w).All(c => !Rect(c, w).Intersects(Rect(pill, w))), "a card lies over the button");
                // user, 12-24: "it shows three different things, and I cannot fold them": two looks and no third
                Press();
                Check(OutCards(w).Count == 0 && vm.HasFoldedReminders && !vm.Today.IsListOpen && vm.ReminderPillGlyph == "\uE70D", "a second press does not fold them");
                Press();
                Check(OutCards(w).Count == 2 && !vm.Today.IsListOpen && vm.ReminderPillGlyph == "\uE70E", "a third press does not bring them out again");
                vm.FoldReminders();
                Pump();
                Check(OutCards(w).Count == 2, "a click elsewhere on the page folded cards that lie over nothing");
                vm.AssistantOpen = false;
                Pump();
                Check(OutCards(w).Count == 2 && vm.TodayMakesRoom && vm.ImportantFoldPending is null, "with the assistant closed again the cards do not come back");
                // the same button and the same two looks with the assistant closed; the week takes the cards' column while they are folded
                Press();
                Check(OutCards(w).Count == 0 && !vm.TodayMakesRoom && !vm.Today.IsListOpen, "with the assistant closed the button does not fold the cards");
                vm.NavigateCommand.Execute(NavPage.Tasks);
                Pump();
                vm.NavigateCommand.Execute(NavPage.Today);
                Pump();
                Check(OutCards(w).Count == 0, "folded by hand, they came out by themselves after another page");
                Press();
                Check(OutCards(w).Count == 2 && vm.TodayMakesRoom, "nor bring them out again");
                // with every card answered it shows the list of today
                foreach (var card in vm.DueReminders.ToList()) card.DismissCommand.Execute(null);
                Pump();
                Press();
                Check(vm.Today.IsListOpen, "with no card left the button does not open the list");
                Press();
                Check(!vm.Today.IsListOpen, "nor close it");
            }, width, height);

        Test("reminders_a_new_one_pops_up_on_another_page_and_the_seen_ones_stay_folded", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder-zh");
            vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
            vm.NavigateCommand.Execute(NavPage.Knowledge);
            Pump();
            Check(OutCards(w).Count == 0 && vm.FoldedReminderCount == 2, "leaving the today page must fold the cards already seen");
            var pill = Rect(Find<Button>(w, "ReminderFolded"), w);
            Wait(0.2);
            pill = Rect(Find<Button>(w, "ReminderFolded"), w);
            foreach (var b in PageButtons(w))
                Check(!Rect(b, w).Intersects(pill), $"the folded button {pill} covers {b.Name ?? b.GetType().Name} {Rect(b, w)}");

            // three more come due: the third card is new and pops up, the two seen ones stay folded
            ShellScenarios.Apply(vm, "reminder-more-zh");
            Pump();
            var outNow = OutCards(w);
            Check(vm.DueReminders.Count == 3 && outNow.Count == 1 && ((ReminderCard)outNow[0].DataContext!).Key == "deadline:t1:demo",
                $"only the new reminder must pop up ({outNow.Count} out: {string.Join(", ", outNow.Select(c => ((ReminderCard)c.DataContext!).Key))})");
            Check(vm.HasFoldedReminders && vm.FoldedReminderCount == 4, $"the button must still count the folded ones and the two that did not fit ({vm.FoldedReminderCount})");
        }, 1366, 768);
    }
}
