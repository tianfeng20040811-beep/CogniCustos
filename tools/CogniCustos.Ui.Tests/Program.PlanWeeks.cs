using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 47, 3-4: the study plan for 7 or 14 days.</summary>
internal static partial class Program
{
    private static void PlanWeekTests()
    {
        Test("plan_days_choice_replaces_a_waiting_draft_only_on_the_second_press", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            Pump();
            var plan = vm.StudyPlan;
            var seven = Find<Button>(w, "PlanDays7");
            var fourteen = Find<Button>(w, "PlanDays14");
            Check(plan.Days7.IsActive && !plan.Days14.IsActive && seven.Classes.Contains("active") && plan.Days7.SpokenText != plan.Days7.Text,
                "7 days is not the marked choice (in words too)");
            Check(!plan.HasWeeks && !Find<Border>(w, "PlanWeeks").IsEffectivelyVisible, "a 7-day plan shows week tabs");
            Check(seven.Bounds.Height >= 36 && fourteen.Bounds.Height >= 36, "the choices are under 36 high");
            var before = plan.Plan!.Blocks.Select(b => b.Key).ToList();
            var waiting = vm.PendingCount;

            // a double click is one press: it asks, it does not replace
            var at = CenterIn(fourteen, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Settle(w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(plan.Days14.IsArmed && fourteen.Classes.Contains("danger") && plan.Days14.Text == string.Format(Localizer.Get("Plan.Days.Armed"), 14),
                "the first press (or a double click) did not ask for a second");
            Check(plan.Message == string.Format(Localizer.Get("Plan.Days.Replace"), 14) && plan.MessageIsNotice, $"nothing says the draft will be replaced: {plan.Message}");
            Check(plan.Plan!.Days == 7 && plan.Plan.Blocks.Select(b => b.Key).SequenceEqual(before), "one press replaced the draft");

            // anything else takes the question back, and its sentence
            plan.Days7.PickCommand.Execute(null);
            Pump();
            Check(!plan.Days14.IsArmed && !plan.HasMessage, "the question is still there after another press");
            plan.Days14.PickCommand.Execute(null);
            plan.DiscardCommand.Execute(null);
            Check(plan.DiscardArmed && !plan.Days14.IsArmed && !plan.HasMessage, "two questions wait at once");
            plan.Days14.PickCommand.Execute(null);
            Check(!plan.DiscardArmed && plan.Days14.IsArmed, "asking about the days left the discard armed");

            plan.Days14.PickCommand.Execute(null);
            Pump();
            Check(plan.Plan!.Days == 14 && plan.Days14.IsActive && !plan.Days7.IsActive && !plan.Days14.IsArmed && !plan.HasMessage, "the second press did not plan 14 days");
            Check(vm.PendingCount == waiting, "planning again made a second draft");
            Check(plan.ReachText == Localizer.Get("Plan.FourteenDays"), $"the page still says {plan.ReachText}");

            // the choice is kept: after discarding, the next plan is for 14 days too
            plan.DiscardCommand.Execute(null);
            plan.DiscardCommand.Execute(null);
            vm.PlanStudyCommand.Execute(null);
            Pump();
            Check(vm.StudyPlan.Plan!.Days == 14, "the next plan forgot the choice");
        });

        Test("plan_two_weeks_one_tab_each_and_one_confirmation_for_both", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var vm = new ShellViewModel(source);
            var w = new ShellWindow(vm) { Width = 1280, Height = 720 };
            w.Show();
            ShellScenarios.Apply(vm, "plan-weeks");
            Settle(w);
            var page = vm.StudyPlan;
            var plan = page.Plan!;
            var next = DateTime.Today.AddDays(7);
            Check(Find<Border>(w, "PlanWeeks").IsEffectivelyVisible, "no week tabs");
            Check(page.Days.Count == 7 && page.Days[0].Date == next && page.Days.All(d => !d.IsToday), "the second tab does not show the second week");
            Check(page.Week2.IsActive && !page.Week1.IsActive && page.Week2.SpokenText != page.Week2.Text, "the second tab is not marked");
            int InWeek(int week) => plan.LiveBlocks.Count(b => (b.Date.Date - DateTime.Today).Days / 7 == week);
            Check(InWeek(0) > 0 && InWeek(1) > 0, $"the demo has no blocks in one of the weeks ({InWeek(0)} and {InWeek(1)})");
            foreach (var (tab, week) in new[] { (page.Week1, 0), (page.Week2, 1) })
            {
                var from = DateTime.Today.AddDays(7 * week);
                var want = $"Week {week + 1} · {StudyPlanText.ShortDate(from)}–{StudyPlanText.ShortDate(from.AddDays(6))} · {StudyPlanText.Counted("Plan.Week.Blocks", InWeek(week), InWeek(week))}";
                Check(tab.Text == want, $"tab {week + 1} says \"{tab.Text}\", not \"{want}\"");
            }

            var drawn = PlanBlocks(w).Select(b => ((PlanBlockItem)b.DataContext!).Date).ToList();
            Check(drawn.Count == InWeek(1) && drawn.All(d => d >= next), "the grid draws blocks of the other week");
            Check(page.TotalText.StartsWith($"{plan.LiveBlocks.Count} blocks", StringComparison.Ordinal), $"the total counts one week: {page.TotalText}");
            Check(page.ConfirmText == $"Confirm {plan.LiveBlocks.Count} blocks over two weeks" && Equals(Find<Button>(w, "PlanConfirm").Content, page.ConfirmText),
                $"the button says {page.ConfirmText}");

            // a block left out in the second week: that tab and the button count one less, and the first week is a press away
            PlanBlocks(w)[0].Command!.Execute(null);
            Pump();
            Check(page.Week2.Text.Contains($"· {InWeek(1) - 1} block", StringComparison.Ordinal) && page.ConfirmText.Contains($"{plan.LiveBlocks.Count - 1} blocks", StringComparison.Ordinal),
                $"leaving one out: {page.Week2.Text} / {page.ConfirmText}");
            var scroll = Find<ScrollViewer>(w, "PlanScroll").Offset;
            var tabAt = CenterIn(Find<Button>(w, "PlanWeek1"), w);
            w.MouseDown(tabAt, MouseButton.Left);
            w.MouseUp(tabAt, MouseButton.Left);
            Settle(w);
            Check(page.Days[0].IsToday && page.Week1.IsActive && PlanBlocks(w).Count == InWeek(0), "the first tab does not show this week");
            Check(Find<ScrollViewer>(w, "PlanScroll").Offset == scroll, "changing the week moved the hours");

            // "move the ones I removed" keeps the week on screen
            page.Week2.PickCommand.Execute(null);
            page.ReplanCommand.Execute(null);
            Pump();
            Check(page.Plan!.Days == 14 && page.Week2.IsActive, "planning again went back to 7 days or to the first week");

            var chosen = page.Plan!.LiveBlocks;
            page.ConfirmCommand.Execute(null);
            Pump();
            foreach (var week in new[] { 0, 1 })
            {
                var from = DateTime.Today.AddDays(7 * week);
                var wrote = source.CalendarEntries(from, from.AddDays(6)).Count(e => chosen.Any(b => b.Date.Date == e.Date.Date && StudyPlanText.Clock(b.Start) == e.Start
                    && e.Title.Contains(plan.TaskOf(b.TaskKey)!.Title, StringComparison.Ordinal)));
                var meant = chosen.Count(b => b.Date.Date >= from && b.Date.Date < from.AddDays(7));
                Check(meant > 0 && wrote == meant, $"week {week + 1}: {wrote} of {meant} blocks are in the calendar");
            }

            w.Close();
        });

        Test("plan_opens_on_the_week_with_something_to_put_right", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "plan-weeks-clash-zh");
            Pump();
            var page = vm.StudyPlan;
            Check(page.Week2.IsActive && page.Days[0].Date == DateTime.Today.AddDays(7), "the page opened on the week without the overlap");
            Check(page.Week2.Text.EndsWith("1 段要处理", StringComparison.Ordinal) && !page.Week1.Text.Contains("要处理", StringComparison.Ordinal),
                $"the tabs do not say where it is: {page.Week1.Text} / {page.Week2.Text}");
            Check(!page.CanConfirm && page.HasCannot, "two weeks can be confirmed over an overlap in the second");
            Check(PlanBlocks(w).Any(b => ((PlanBlockItem)b.DataContext!).IsProblem), "the overlap is not on screen");
        });

        Test("plan_block_of_a_finished_task_is_drawn_left_out_and_cannot_be_taken_back", (vm, w) =>
        {
            vm.PlanStudyCommand.Execute(null);
            var before = vm.StudyPlan.Plan!;
            var quiz = before.Blocks.Where(b => b.TaskKey == "p3").ToList();
            var title = before.TaskOf("p3")!.Title;
            vm.StudyPlan.Close();
            ShellScenarios.Apply(vm, "plan-off-zh");
            Pump();
            var page = vm.StudyPlan;
            var name = page.Plan!.Blocks.First(b => b.Off).Title;
            var off = PlanBlocks(w).Where(b => ((PlanBlockItem)b.DataContext!).IsOff).ToList();
            Check(quiz.Count == 3 && off.Count == 3 && name is { Length: > 0 } && title.Length > 0, $"{off.Count} of {quiz.Count} blocks of the finished task are drawn");
            foreach (var button in off)
            {
                var item = (PlanBlockItem)button.DataContext!;
                Check(item.IsRemoved && item.Title == name && !button.IsEffectivelyEnabled && button.Classes.Contains("removed"), "it is not drawn as left out");
                Check(item.TipBody == Localizer.Get("Plan.Tip.Off") && ToolTip.GetShowOnDisabled(button) && item.AccessibleName.EndsWith(Localizer.Get("Plan.State.Off"), StringComparison.Ordinal),
                    "nothing says why");
            }

            var live = page.Plan.LiveBlocks.Count;
            Check(live == before.Blocks.Count - 3 && page.TotalText.StartsWith($"{live} 段", StringComparison.Ordinal) && !page.HasRemoved,
                $"the page counts them: {page.TotalText}, offers to move them: {page.HasRemoved}");
            Check(page.Legend.All(c => c.TaskKey != "p3"), "the legend still has the finished task");
        });

        foreach (var (width, height, assistant) in new[] { (884, 510, false), (1280, 720, false), (1280, 720, true) })
            Test($"plan_header_fits_with_the_days_choice_{width}x{height}{(assistant ? "_assistant" : string.Empty)}", (vm, w) =>
            {
                foreach (var language in new[] { Localizer.English, Localizer.Chinese })
                {
                    vm.SetLanguageCommand.Execute(language);
                    foreach (var days in new[] { 7, 14 })
                    {
                        // as drafted; with a block left out (a longer "plan again"); and with a button waiting for its second press, each from a new
                        // draft: after another state the decisions may stand in the second row already (12-24: the picture showed what this test did not)
                        foreach (var state in new[] { "drafted", "left out", "discard armed", "days armed" })
                        {
                            vm.PlanStudyCommand.Execute(null);
                            if (vm.StudyPlan.Plan!.Days != days)
                                for (var i = 0; i < 2; i++) (days == 7 ? vm.StudyPlan.Days7 : vm.StudyPlan.Days14).PickCommand.Execute(null);
                            if (vm.AssistantOpen != assistant) vm.ToggleAssistantCommand.Execute(null);
                            for (var i = 0; i < 5; i++) Pump();
                            Check(vm.StudyPlan is { DiscardArmed: false, Days7.IsArmed: false, Days14.IsArmed: false }, $"{language} {days} days: a button still waits in a new draft");
                            var row = Grid.GetRow(Find<StackPanel>(w, "PlanDecisions"));
                            var pressed = Rect(Find<Button>(w, state == "discard armed" ? "PlanDiscard" : days == 7 ? "PlanDays14" : "PlanDays7"), w);
                            if (state == "left out") vm.StudyPlan.Plan!.LiveBlocks.Take(1).ToList().ForEach(_ => PlanBlocks(w)[0].Command!.Execute(null));
                            if (state == "discard armed") vm.StudyPlan.DiscardCommand.Execute(null);
                            if (state == "days armed") (days == 7 ? vm.StudyPlan.Days14 : vm.StudyPlan.Days7).PickCommand.Execute(null);
                            for (var i = 0; i < 5; i++) Pump();
                            var where = $"{language} {days} days, {state}";
                            var header = Find<Grid>(w, "PlanHead");
                            var decisions = Find<StackPanel>(w, "PlanDecisions");
                            var search = Rect(Find<StackPanel>(w, "SearchLayer"), w);
                            var shown = header.Children.Where(c => c.IsVisible && c.Bounds.Width > 0).Select(c => (c.Name ?? c.GetType().Name, Box: Rect(c, w))).ToList();
                            for (var a = 0; a < shown.Count; a++)
                                for (var b = a + 1; b < shown.Count; b++)
                                    Check(shown[a].Box.Deflate(0.5).Intersect(shown[b].Box.Deflate(0.5)) is { Width: <= 0 } or { Height: <= 0 },
                                        $"{where}: {shown[a].Item1} and {shown[b].Item1} overlap");
                            foreach (var button in header.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
                                Check(Rect(button, w) is var at && at.Right <= search.Right + 0.5 && at.Deflate(0.5).Intersect(search) is { Width: <= 0 } or { Height: <= 0 },
                                    $"{where}: {button.Name} ends at {Rect(button, w).Right:F0}, the search box is {search}");
                            if (state == "discard armed") Check(Grid.GetRow(decisions) == row, $"{where}: the buttons moved before the second press");
                            if (state.EndsWith("armed", StringComparison.Ordinal))
                                Check(Rect(Find<Button>(w, state == "discard armed" ? "PlanDiscard" : days == 7 ? "PlanDays14" : "PlanDays7"), w).Intersect(pressed) is { Width: > 20, Height: > 16 },
                                    $"{where}: the second press would miss the button");
                            row = Grid.GetRow(decisions);
                            Console.WriteLine($"      {width}x{height}{(assistant ? " assistant" : "")} {where}: row {header.Bounds.Width:F0}, decisions in row {row}, range {Find<TextBlock>(w, "PlanRange").Bounds.Width:F0}");
                        }

                        if (days != 14) continue;
                        var tabs = Rect(Find<Border>(w, "PlanWeeks"), w);
                        var card = Rect(Find<Border>(w, "PlanGridCard"), w);
                        Check(tabs.Right <= card.Right + 0.5 && tabs.Bottom <= card.Y + 0.5, $"{language}: the week tabs do not fit over the grid");
                    }
                }
            }, width, height);

        Test("plan_small_picture_has_two_rows_for_two_weeks", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "inbox-plan-weeks-zh");
            Pump();
            var thumb = vm.Inbox.Select(e => e.PlanThumb).First(t => t is not null)!;
            Check(thumb.Weeks.Count == 2 && thumb.Weeks.All(x => x.Days.Count == 7) && thumb.Weeks[0].Days.All(d => d.ShowWeekday) && thumb.Weeks[1].Days.All(d => !d.ShowWeekday),
                "two weeks are not two rows of seven under one line of weekdays");
            Check(thumb.AccessibleName == StudyPlanText.Counted("Plan.Thumb.Weeks", 0, 14, vm.StudyPlan.Plan!.LiveBlocks.Count), $"a screen reader hears {thumb.AccessibleName}");
            var cells = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("thumbCell") && b.IsEffectivelyVisible).Select(b => Rect(b, w)).ToList();
            Check(cells.Count == 14 && cells.Select(c => Math.Round(c.X)).Distinct().Count() == 7 && cells.Select(c => Math.Round(c.Y)).Distinct().Count() == 2,
                $"{cells.Count} cells in {cells.Select(c => Math.Round(c.X)).Distinct().Count()} columns and {cells.Select(c => Math.Round(c.Y)).Distinct().Count()} rows");

            var week = PlanThumb.From(vm.StudyPlan.Plan! with { Days = 7 }, onGrey: false);
            Check(week.Weeks.Count == 1 && week.AccessibleName.StartsWith("一周", StringComparison.Ordinal), "a 7-day picture changed");
        });
    }
}
