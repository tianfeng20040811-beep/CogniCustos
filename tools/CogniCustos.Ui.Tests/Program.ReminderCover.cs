using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Line C, 12-19 (real window, assistant panel open): the reminder list opened under the reminder cards, and on To confirm
/// the folded reminders button lay over the page title, cut to "8 re". Both are checked with the assistant panel open and
/// closed, in the wide layout (1280x720) and the compact one (1024x768), in both languages. Fable, 12-19: where the header
/// row has no room for the button (English To confirm: 115 and 45 pixels for 121), it gets a row of its own under the header,
/// its right edge on the page's own buttons, and the page moves down; it covers no word and no button of any page.
/// </summary>
internal static partial class Program
{
    private static void ReminderCoverTests()
    {
        static string Describe(Visual? v)
        {
            if (v is null) return "nothing";
            static bool Named(Control c) => !string.IsNullOrEmpty(c.Name) && !c.Name.StartsWith("PART_", StringComparison.Ordinal);
            var named = v is Control c0 && Named(c0) ? c0 : v.GetVisualAncestors().OfType<Control>().FirstOrDefault(Named);
            return v.GetType().Name + (named is null ? string.Empty : " in " + named.Name);
        }

        // the folded button is placed after layout, on the dispatcher; hit tests read the last rendered frame, so render one
        static void Settle()
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed.TotalSeconds < 0.3)
            {
                Pump();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Thread.Sleep(20);
            }

            Pump();
        }

        foreach (var (width, height) in new[] { (1280, 720), (1024, 768) })
        foreach (var open in new[] { false, true })
        {
            var size = $"{width}x{height}_assistant_{(open ? "open" : "closed")}";
            Test($"reminder_list_opens_with_nothing_over_it_{size}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
                vm.NavigateCommand.Execute(NavPage.Today);
                vm.AssistantOpen = open;
                Settle();
                Check(vm.IsCompact == (width < 1280), $"compact is {vm.IsCompact} at {width}x{height}");
                var layer = Find<StackPanel>(w, "ReminderLayer");
                if (open) // W23 (12-24): beside the open panel they are folded; the button brings them out
                {
                    Check(!vm.AnyReminderOut && vm.HasFoldedReminders, "beside the open panel the cards are not folded");
                    vm.UnfoldRemindersCommand.Execute(null);
                    Settle();
                }

                Check(layer.IsEffectivelyVisible && vm.AnyReminderOut, "no reminder card is out on the today page");

                // R2d: in the compact layout the open panel lies over the page header, the reminders button too; there the
                // list is opened first and the panel after it (the list must then move clear of the panel, as the cards do)
                var panelAfter = open && vm.IsCompact;
                if (panelAfter)
                {
                    vm.AssistantOpen = false;
                    Settle();
                }

                var reminderButton = Find<Button>(w, "ReminderPill");
                var center = Rect(reminderButton, w).Center;
                var onButton = w.InputHitTest(center) as Visual;
                Check(onButton is not null && (onButton == reminderButton || onButton.GetVisualAncestors().Contains(reminderButton)),
                    $"the reminder button at {center} is under {Describe(onButton)}");
                vm.OpenReminderListCommand.Execute(null); // "还有 N 条提醒" under the cards; the button itself folds them (12-24)
                Settle();
                if (panelAfter)
                {
                    vm.AssistantOpen = true;
                    Settle();
                }

                var drawer = Find<Border>(w, "ReminderDrawer");
                Check(vm.Today.IsListOpen && drawer.IsEffectivelyVisible, "the reminder button did not open the list");
                var box = Rect(drawer, w);
                Check(box.Width > 100 && box.Height > 20 && box.X >= 0 && box.Right <= w.Bounds.Width + 0.5, $"the list is not on screen: {box}");
                // nothing lies over the list (cards, the assistant panel): every point of it reaches the list itself
                foreach (var fx in new[] { 0.1, 0.5, 0.9 })
                foreach (var fy in new[] { 0.25, 0.5, 0.75 })
                {
                    var at = new Point(box.X + box.Width * fx, box.Y + box.Height * fy);
                    var hit = w.InputHitTest(at) as Visual;
                    Check(hit is not null && (hit == drawer || hit.GetVisualAncestors().Contains(drawer)), $"at {at} the list is under {Describe(hit)}");
                }

                // closed again, the cards come back as they were (opening the panel after the list folded them: the button stands for them)
                vm.Today.CloseList();
                Settle();
                Check(!vm.Today.IsListOpen && layer.IsEffectivelyVisible && (panelAfter ? Find<Button>(w, "ReminderFolded").IsEffectivelyVisible : vm.AnyReminderOut), "the cards did not come back after the list closed");
            }, width, height);

            foreach (var chinese in new[] { true, false })
            Test($"reminders_folded_button_leaves_the_to_confirm_title_whole_{size}{(chinese ? "" : "_en")}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, chinese ? "reminder-zh" : "reminder");
                vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
                vm.NavigateCommand.Execute(NavPage.Inbox);
                vm.AssistantOpen = open;
                Settle();
                Check(vm.IsCompact == (width < 1280), $"compact is {vm.IsCompact} at {width}x{height}");
                var pillBox = FoldedButtonCoversNothing(vm, w, "To confirm");
                var title = w.GetVisualDescendants().OfType<TextBlock>()
                    .First(t => t.IsEffectivelyVisible && t.Classes.Contains("pageTitle") && t.Text == Localizer.Get("Inbox.Title"));
                var own = title.GetVisualAncestors().OfType<Grid>().First(g => g.Classes.Contains("pageHead")).GetVisualDescendants().OfType<Button>()
                    .Where(b => b.IsEffectivelyVisible).Select(b => Rect(b, w)).ToList();
                var room = own.Min(b => b.X) - Ink(title, w).Right;
                var fits = room >= pillBox.Width + 20;
                if (chinese) Check(fits, $"the Chinese header has {room} for {pillBox.Width}: it always had room");
                if (fits)
                {
                    // 12-10 ruling: just left of the page's own buttons, in their row (line C: with the panel open it sat 360 left of them)
                    var gap = own.Min(b => b.X) - pillBox.Right;
                    Check(vm.FoldRow == 0 && pillBox.Center.Y > own[0].Top && pillBox.Center.Y < own[0].Bottom && gap is >= 0 and <= 24,
                        $"there is room ({room} for {pillBox.Width}), but the button is at {pillBox}, the page's buttons at {string.Join(" | ", own)}");
                }
                else
                {
                    // Fable, 12-19: a row of its own under the header, its right edge on the page's own buttons (or clear of the panel over them)
                    var end = own.Max(b => b.Right);
                    if (Find<Border>(w, "AssistantPanel") is { IsEffectivelyVisible: true } panel) end = Math.Min(end, Rect(panel, w).X - 10);
                    Check(vm.FoldRow > 0 && pillBox.Top >= own.Max(b => b.Bottom) && pillBox.Top - own.Max(b => b.Bottom) <= 12 && Math.Abs(pillBox.Right - end) <= 1,
                        $"no room ({room} for {pillBox.Width}): the button must end at {end} right under the header, and is at {pillBox}");
                }
            }, width, height);
        }

        // every page the folded button shows on, at the smallest window too: it covers no word, no button, no card, and is never cut
        foreach (var (width, height) in new[] { (1280, 720), (1024, 768), (884, 510) })
        foreach (var chinese in new[] { true, false })
            Test($"reminders_folded_button_covers_nothing_on_any_page_{width}x{height}_{(chinese ? "zh" : "en")}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, chinese ? "reminder-zh" : "reminder");
                vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
                var wrong = new List<string>();
                void Look(string where)
                {
                    foreach (var open in new[] { false, true })
                    {
                        vm.AssistantOpen = open;
                        Settle();
                        var at = $"{where}, panel {(open ? "open" : "closed")}";
                        try
                        {
                            FoldedButtonCoversNothing(vm, w, at);
                            HeaderButtonsKeepClear(vm, w, at);
                        }
                        catch (Exception e) { wrong.Add(e.Message); }
                    }
                }

                foreach (var page in new[] { NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Knowledge, NavPage.Sandbox, NavPage.Inbox })
                {
                    vm.NavigateCommand.Execute(page);
                    Look(page.ToString());
                }

                vm.PlanStudyCommand.Execute(null);
                vm.OpenStudyPlanCommand.Execute(null);
                PumpUntil(() => vm.ShowStudyPlan);
                Look("study plan");
                Check(vm.ShowStudyPlan, "the study plan page is not open");
                foreach (var open in new[] { false, true })
                {
                    // the first press only changes the words: the button stays under the pointer
                    vm.AssistantOpen = open;
                    Settle();
                    var before = Rect(Find<Button>(w, "PlanDiscard"), w).Center;
                    vm.StudyPlan.DiscardCommand.Execute(null);
                    Settle();
                    var after = Rect(Find<Button>(w, "PlanDiscard"), w);
                    if (!vm.StudyPlan.DiscardArmed || !after.Contains(before)) wrong.Add($"study plan, panel {(open ? "open" : "closed")}: after the first press the discard button is at {after}, the pointer at {before}");
                    Look("study plan, discard pressed once");
                    vm.StudyPlan.Days.SelectMany(d => d.Blocks).First().ToggleCommand.Execute(null); // anything else disarms it
                    vm.StudyPlan.Days.SelectMany(d => d.Blocks).First().ToggleCommand.Execute(null);
                    Settle();
                    Check(!vm.StudyPlan.DiscardArmed, "leaving a block out and taking it back did not take the first press back");
                }

                // on the today page beside the open panel they stay folded (W23, 12-24): its own button, or where the panel lies over that, this one
                vm.NavigateCommand.Execute(NavPage.Today);
                vm.AssistantOpen = true;
                Settle();
                if (vm.IsCompact) FoldedButtonCoversNothing(vm, w, "today, panel open");
                else Check(vm.HasFoldedReminders && !Find<Button>(w, "ReminderFolded").IsEffectivelyVisible && Find<Button>(w, "ReminderPill").IsEffectivelyVisible, "one button, the page's own, stands for the folded reminders");
                SaveShot(w, $"fold_today_open_{width}_{(chinese ? "zh" : "en")}");

                // with the panel closed the cards are out: no row is kept for the button
                vm.AssistantOpen = false;
                Settle();
                Check(!vm.HasFoldedReminders && vm.FoldRow == 0, $"the today page keeps {vm.FoldRow} for a button that is gone");

                ShellScenarios.Apply(vm, "reader-reminder-folded-zh");
                if (!chinese) vm.SetLanguageCommand.Execute(Localizer.English);
                Check(vm.Reader.IsOpen, "the reader is not open");
                Look("reader");
                Check(wrong.Count == 0, $"{wrong.Count} place(s): " + string.Join(" ;; ", wrong));
            }, width, height);

        // the window is dragged narrower: the button measures itself again and is not left cut
        Test("reminder_cards_step_aside_while_the_search_list_is_open", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder");
            Pump();
            Settle();
            var layer = Find<StackPanel>(w, "ReminderLayer");
            var place = Rect(layer, w);
            var strip = Rect(Find<Border>(w, "StripCard"), w);
            Check(layer.IsEffectivelyVisible && layer.Bounds.Height > 10, "the scenario showed no reminder card");
            vm.Search.Focused = true;
            foreach (var words in new[] { "SDLC", "zebra zebra zebra" }) // something is found; nothing is found
            {
                vm.Search.Query = words;
                _ = vm.Search.RunAsync();
                PumpUntil(() => vm.Search.ShowResults || vm.Search.ShowNone, "the search list");
                Settle(); // the box searches once more by itself a moment later, and the list gets its last height
                var list = Find<Border>(w, "SearchPanel");
                Check(Rect(list, w).Intersects(place), "the list and the cards are in different places now: this test is not needed any more");
                Check(!layer.IsEffectivelyVisible, $"'{words}': the cards lie over the list");
                var shared = Rect(list, w).Intersect(place);
                var hit = w.InputHitTest(shared.Center) as Visual;
                Check(hit is not null && (hit == list || hit.GetVisualAncestors().Contains(list)), $"'{words}': at {shared.Center} the list {Rect(list, w)} is under {hit?.GetType().Name} {string.Join(" < ", hit?.GetVisualAncestors().OfType<Control>().Where(c => c.Name is not null).Take(4).Select(c => c.Name) ?? [])}");
                Check(Rect(Find<Border>(w, "StripCard"), w) == strip, "the 7 days card moved when the list opened");
            }

            vm.Search.Escape(); // Esc closes the list; the words stay in the box
            Pump();
            Check(!vm.Search.ShowPanel && layer.IsEffectivelyVisible && vm.AnyReminderOut, "the cards did not come back");
        });

        Test("reminders_folded_button_never_lies_over_the_search_list", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder");
            vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
            var pill = Find<Button>(w, "ReminderFolded");
            // beside the header's buttons; in a row of its own under them, where the list comes down on it
            foreach (var (page, width, height, own) in new[] { (NavPage.Knowledge, 1366.0, 768.0, false), (NavPage.Inbox, 884.0, 510.0, true) })
            {
                vm.NavigateCommand.Execute(page);
                (w.Width, w.Height) = (width, height);
                Settle();
                Check(vm.FoldRow > 0 == own, $"at {width} the row of its own is {vm.FoldRow}");
                var before = Rect(pill, w);
                vm.Search.Focused = true;
                vm.Search.Query = "SDLC";
                _ = vm.Search.RunAsync();
                PumpUntil(() => vm.Search.ShowResults || vm.Search.ShowNone, "the search list");
                Settle();
                Check(Rect(pill, w) == before, $"at {width} the button went from {before} to {Rect(pill, w)} when the list opened");
                var list = Rect(Find<Border>(w, "SearchPanel"), w);
                Check(!list.Intersects(before) || pill.Opacity == 0 && !pill.IsHitTestVisible, $"at {width} the button at {before} lies over the list {list}");
                vm.Search.Focused = false; // a press beside the list, as CloseSearchIfOutside does it
                vm.Search.PanelOpen = false;
                Settle();
                Check(pill.Opacity == 1 && pill.IsHitTestVisible && pill.IsEffectivelyVisible, $"at {width} the button did not come back: opacity {pill.Opacity}, pressed {pill.IsHitTestVisible}, on screen {pill.IsEffectivelyVisible}, list {vm.Search.ShowPanel}, row {vm.FoldRow}");
            }
        }, 1366, 768);

        Test("reminders_folded_button_is_whole_after_the_window_gets_narrower", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder");
            vm.ImportantFoldIn10 = true; // these are about cards that fold by themselves; the ones that wait are in Program.ReminderStay.cs
            vm.NavigateCommand.Execute(NavPage.Inbox);
            Settle();
            Check(vm.FoldRow == 0, "at 1366 the header has room");
            FoldedButtonCoversNothing(vm, w, "wide");
            (w.Width, w.Height) = (884, 510);
            Settle();
            FoldedButtonCoversNothing(vm, w, "narrow");
            Check(vm.FoldRow > 0, "at 884 the English header has no room");
            (w.Width, w.Height) = (1366, 768);
            Settle();
            FoldedButtonCoversNothing(vm, w, "wide again");
            Check(vm.FoldRow == 0, "wide again, the row of its own must go");
        }, 1366, 768);
    }

    /// <summary>A text stretches over its column: what can be covered is as wide as its words.</summary>
    private static Rect Ink(TextBlock t, Visual root)
    {
        var box = Rect(t, root);
        // a narrow window draws the page smaller: the words' width is in the page's own measure
        var drawn = t.Bounds.Width > 0 ? box.Width / t.Bounds.Width : 1;
        return new Rect(box.X, box.Y, Math.Min(box.Width, (t.DesiredSize.Width - t.Margin.Left - t.Margin.Right) * drawn), box.Height);
    }

    /// <summary>The page's own header buttons lie over neither each other nor the pin and search box (12-23: the study plan's did, in English).</summary>
    private static void HeaderButtonsKeepClear(ShellViewModel vm, ShellWindow w, string where)
    {
        if (vm.Reader.IsOpen || (vm.IsCompact && vm.AssistantOpen)) return; // the panel lies over them there (R2d)
        var head = w.GetVisualDescendants().OfType<Control>().First(c => c.Classes.Contains("pageHead") && c.IsEffectivelyVisible
            && !c.GetVisualAncestors().Any(a => a is Views.ReaderPage));
        var own = head.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 1).Select(b => (b.Name, box: Rect(b, w))).ToList();
        var search = Find<StackPanel>(w, "SearchLayer").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 1).Select(b => Rect(b, w)).ToList();
        search.Add(Rect(Find<StackPanel>(w, "SearchLayer"), w));
        foreach (var (name, box) in own)
        {
            Check(!search.Any(s => s.Intersects(box)), $"{where}: {name} {box} lies over the pin or the search box {search[^1]}");
            Check(own.Count(o => o.box.Intersects(box)) == 1, $"{where}: {name} {box} lies over another button of the header");
        }

        var title = head.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains("pageTitle"));
        Check(!own.Any(o => o.box.Intersects(Ink(title, w))), $"{where}: a button lies over the page title {Ink(title, w)}");
    }

    /// <summary>The folded reminders button is on screen, whole, and over no word, button or card of the page (nor the assistant panel).</summary>
    private static Rect FoldedButtonCoversNothing(ShellViewModel vm, ShellWindow w, string where)
    {
        var pill = Find<Button>(w, "ReminderFolded");
        Check(vm.HasFoldedReminders && pill.IsEffectivelyVisible, $"{where}: the cards are not folded into the button");
        var box = Rect(pill, w);
        var words = pill.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == vm.FoldedRemindersText);
        words.Measure(Size.Infinity);
        Check(words.Bounds.Width >= words.DesiredSize.Width - 0.5 && box.X >= 0 && box.Right <= w.Bounds.Width && box.Y >= 0,
            $"{where}: the folded button is cut or off the window: {box}, its words {words.Bounds.Width} of {words.DesiredSize.Width}");
        bool OnPage(Control c) => c.IsEffectivelyVisible && c.Bounds.Width > 1 && c.Bounds.Height > 1
                                  && !c.GetVisualAncestors().Any(a => a == pill || a is Control { Name: "ReminderLayer" })
                                  && (!vm.Reader.IsOpen || c.GetVisualAncestors().Any(a => a is Views.ReaderPage))
                                  && (vm.Reader.IsOpen || !vm.IsCompact || !vm.AssistantOpen || c.Name == "AssistantPanel"
                                      || c.GetVisualAncestors().Any(a => a is Control { Name: "AssistantPanel" }) || Rect(c, w).X < Rect(Find<Border>(w, "AssistantPanel"), w).X);
        foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c != pill && OnPage(c)))
        {
            Rect? thing = c switch
            {
                // a line's box starts above its letters: the line under the title may touch the button's edge by this much
                TextBlock t when !string.IsNullOrWhiteSpace(t.Text) => Ink(t, w).Deflate(new Thickness(0, 3)),
                Button b => Rect(b, w),
                Border b when b.Classes.Contains("surface") || b.Classes.Contains("tabStrip") || b.Name == "AssistantPanel" => Rect(b, w),
                _ => null,
            };
            if (thing is { } r) Check(!r.Intersects(box), $"{where}: the folded button {box} covers {c.Name ?? c.GetType().Name} {(c as TextBlock)?.Text} {r}");
        }

        return box;
    }
}
