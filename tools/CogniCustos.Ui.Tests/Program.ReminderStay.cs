using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// User, 12-24: an important reminder waits until the student answers it; the others fold after the time chosen in 提醒设置. The arrow on
/// a card folds the cards at once and answers none of them. Three cards fit in the smallest window and lie over no button of a page's header.
/// </summary>
internal static partial class Program
{
    private static readonly NavPage[] ReminderPages = [NavPage.Calendar, NavPage.Tasks, NavPage.Study, NavPage.Knowledge, NavPage.Sandbox, NavPage.Inbox];

    private static List<Border> CardsOnScreen(ShellWindow w) => Find<ItemsControl>(w, "ReminderStack").GetVisualDescendants().OfType<Border>()
        .Where(b => b.DataContext is ReminderCard && b.GetVisualParent() is Avalonia.Controls.Presenters.ContentPresenter
                    && b.IsEffectivelyVisible && b.Bounds.Height > 1).ToList();

    private static Button CardArrow(ShellWindow w) => CardsOnScreen(w)[0].GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReminderFold");

    /// <summary>So many small cards in one row, equal, over the whole width of the 7 days, each with its buttons in one line; "" when it is so.</summary>
    private static string BesideEachOther(ShellWindow w, int count, Control strip)
    {
        var (cards, days) = (CardsOnScreen(w).OrderBy(c => Rect(c, w).X).ToList(), Rect(strip, w));
        var at = cards.Select(c => Rect(c, w)).ToList();
        if (at.Count != count) return $"{at.Count} cards, not {count} (layer {(w.DataContext as ShellViewModel)?.ReminderLayerWidth}, in a row {(w.DataContext as ShellViewModel)?.CardsInRow})";
        if (Math.Abs(at[0].X - days.X) > 1.5 || Math.Abs(at[^1].Right - days.Right) > 1.5) return $"the cards {at[0].X:0}–{at[^1].Right:0} are not as wide as the 7 days {days.X:0}–{days.Right:0}";
        if (at.Any(r => Math.Abs(r.Y - at[0].Y) > 0.5 || Math.Abs(r.Height - at[0].Height) > 0.5 || Math.Abs(r.Width - at[0].Width) > 0.5)) return "not in one row, or not equal: " + string.Join(" ", at);
        if (at[0].Bottom > days.Y - 4) return $"the cards end at {at[0].Bottom:0}, the 7 days begins at {days.Y:0}";
        foreach (var card in cards)
        {
            var arrow = Rect(card.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReminderFold"), w);
            var buttons = card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name != "ReminderFold").Select(b => Rect(b, w)).OrderBy(r => r.X).ToList();
            if (!buttons.All(Rect(card, w).Contains) || buttons.Any(r => Math.Abs(r.Y - buttons[0].Y) > 0.5) || buttons.Zip(buttons.Skip(1)).Any(p => p.First.Right > p.Second.X)) return $"buttons {string.Join(" ", buttons)} in {Rect(card, w)}";
            if (card.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !t.GetVisualAncestors().OfType<Button>().Any()).Select(t => Rect(t, w)).FirstOrDefault(t => t.Intersects(arrow.Deflate(8))) is { Width: > 0 } word) return $"words {word} under the arrow {arrow}";
        }

        return string.Empty;
    }

    private static readonly double ScreenScale = double.TryParse(Environment.GetEnvironmentVariable("CC_UI_TESTS_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out var scale) ? scale : 1;

    /// <summary>
    /// With CC_UI_TESTS_SCALE (as in 1.5) every window test runs at that screen setting, and a layout that goes on for good ends its test with these words. What a test says about
    /// single pixels holds at 100 % only; such a run is made to look for windows that do not come to rest.
    /// </summary>
    private static void WatchLayout(Window window)
    {
        if (ScreenScale == 1) return;
        window.SetRenderScaling(ScreenScale);
        var (count, since) = (0, System.Diagnostics.Stopwatch.StartNew());
        window.LayoutUpdated += (_, _) =>
        {
            if (since.Elapsed.TotalSeconds > 1) { count = 0; since.Restart(); }
            if (++count > 1500) throw new InvalidOperationException("the layout goes on for good");
        };
    }

    /// <summary>
    /// Demo walk, 12-29, on a screen at 150 %: an important reminder came while the today page stood beside the open assistant, and the program stood still for good. The view
    /// measures the cards and moves the 7 days down by that much; at 150 % the measure of an odd and of an even number differ by a third of a unit, so it went to and fro
    /// between the two. Every size of card is laid out at the usual screen settings, and the layout must come to rest. "" when it does.
    /// </summary>
    private static string DoesNotRest(int percent)
    {
        var demo = new DemoShellDataSource();
        var shell = new ShellViewModel(demo);
        var window = new ShellWindow(shell) { Width = 1280, Height = 760 };
        window.SetRenderScaling(percent / 100.0);
        window.Show();
        var passes = 0;
        window.LayoutUpdated += (_, _) => { if (++passes > 300) throw new InvalidOperationException("the layout goes on for good"); };
        void Settle()
        {
            for (var i = 0; i < 8; i++)
            {
                Pump();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            }

            Pump();
        }

        try
        {
            Pump();
            ShellScenarios.Apply(shell, "home");
            shell.Navigate(NavPage.Today);
            shell.AssistantOpen = true;
            SettleWindow();
            foreach (var language in new[] { Localizer.English, Localizer.Chinese, Localizer.Malay })
            {
                shell.SetLanguageCommand.Execute(language);
                foreach (var link in new[] { false, true })
                    foreach (var words in new[] { 1, 6, 14 })
                        foreach (var count in new[] { 1, 2 })
                            foreach (var more in new[] { 0, 1 })
                            {
                                window.Height = 760 + more;
                                demo.Pinned.Clear();
                                for (var i = 0; i < count; i++)
                                    demo.Pinned.Add(Soon(900 + i, 10 + i, string.Join(' ', Enumerable.Repeat("tutorial", words)), link: link ? new LinkView("https://meet.abc-uni.example/x", "meet.abc-uni.example", LinkView.No) : null));
                                shell.CheckReminders(DateTime.Now);
                                passes = 0;
                                try { Settle(); }
                                catch (InvalidOperationException e) { return $"{percent} %, {language}, {(link ? "with" : "no")} link, {words} words, {count} card(s), window {window.Height}: {e.Message} ({shell.CardRow})"; }
                                var before = passes;
                                Settle();
                                if (passes > before) return $"{percent} %, {language}, {words} words, {count} card(s): {passes - before} more layouts though nothing changed";
                            }
            }

            return string.Empty;
        }
        finally
        {
            passes = int.MinValue / 2;
            window.Close();
        }
    }

    private static void ReminderStayTests()
    {
        static ReminderNotice Tomorrow(string name, bool exam = false) => new("deadline:" + name, ReminderCard.TaskKind, name, DateTime.Today.AddDays(1), null,
            ReminderNotice.DueTomorrow, "deadline:" + name.Length, Timed: false, Priority: 60, Exam: exam);

        // a shell on the knowledge page with nothing due but what the test pins
        static void Quiet(Action<ShellViewModel, ShellWindow, Action<ReminderNotice[]>> body)
        {
            var demo = new DemoShellDataSource();
            var shell = new ShellViewModel(demo);
            var window = new ShellWindow(shell) { Width = 1366, Height = 768 };
            window.Show();
            Pump();
            try
            {
                ShellScenarios.Apply(shell, "home");
                shell.AssistantOpen = false;
                shell.Navigate(NavPage.Knowledge);
                body(shell, window, rows => Pin(shell, demo, rows));
            }
            finally
            {
                window.Close();
            }
        }

        static void Pin(ShellViewModel vm, DemoShellDataSource demo, ReminderNotice[] rows)
        {
            demo.Pinned.Clear();
            demo.Pinned.AddRange(rows);
            vm.CheckReminders(DateTime.Now);
            SettleWindow();
        }

        static void PressBesideTheCards(ShellWindow w)
        {
            var at = new Point(Rect(Find<Grid>(w, "PageArea"), w).X + 6, w.Bounds.Height - 6);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleWindow();
        }

        Test("reminders_a_card_folds_after_the_chosen_time_and_with_never_it_does_not", (_, _) => Quiet((vm, w, pin) =>
        {
            pin([Tomorrow("Read chapter 4")]);
            Check(CardsOnScreen(w).Count == 1 && vm.ReminderFoldPending == TimeSpan.FromSeconds(10), $"at first 10 seconds, not {vm.ReminderFoldPending}");

            // the card that is out follows a new choice at once
            foreach (var (choose, seconds) in new (Action, int)[] { (() => vm.CardsFoldIn20 = true, 20), (() => vm.CardsFoldIn30 = true, 30), (() => vm.CardsFoldIn60 = true, 60) })
            {
                choose();
                Check(vm.ReminderFoldPending == TimeSpan.FromSeconds(seconds), $"{seconds} chosen, waiting {vm.ReminderFoldPending}");
            }

            vm.CardsNeverFold = true;
            Check(vm.ReminderFoldPending is null, $"never chosen, waiting {vm.ReminderFoldPending}");
            PressBesideTheCards(w);
            vm.Navigate(NavPage.Tasks);
            vm.FoldReminders();
            SettleWindow();
            Check(CardsOnScreen(w).Count == 1, "with never, the card went by itself");
            vm.Navigate(NavPage.Today);
            vm.Navigate(NavPage.Calendar);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 1, "with never, the card went when the today page was left");

            vm.CardsFoldIn10 = true;
            Check(vm.ReminderFoldPending == TimeSpan.FromSeconds(10), "back to 10 seconds, the card that is out does not wait for it");
            vm.FoldTimeUp(important: false); // what the timer does
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0 && vm.FoldedReminderCount == 1, "the time is up and the card is still there");
        }));

        Test("reminders_an_important_card_waits_until_it_is_answered", (vm, w) =>
        {
            ShellScenarios.Apply(vm, "reminder-more-zh"); // starts soon, due today, overdue; two more do not fit
            vm.AssistantOpen = false;
            foreach (var page in ReminderPages)
            {
                vm.Navigate(page);
                SettleWindow();
                Check(CardsOnScreen(w).Count == 3 && vm.ImportantFoldPending is null, $"{page}: {CardsOnScreen(w).Count} of 3 cards, waiting {vm.ImportantFoldPending}");
                vm.FoldTimeUp(important: false); // the time of another card is up
                PressBesideTheCards(w);
                Check(CardsOnScreen(w).Count == 3, $"{page}: a press beside the cards folded them");
            }

            // the arrow folds them, and answers none
            ClickAt(w, CardArrow(w));
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0 && vm.DueReminders.Count == 3 && Find<Button>(w, "ReminderFolded").IsEffectivelyVisible, "the arrow did not fold the cards into the button");
            vm.Navigate(NavPage.Tasks);
            vm.CheckReminders(DateTime.Now);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0, "folded by hand, they came back on the next page");
            vm.Navigate(NavPage.Today);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0, "folded by hand, they came out by themselves on the today page");
            vm.ReminderPillCommand.Execute(null);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 3 && CardArrow(w).IsVisible, "the today page's button does not bring them out, or their arrow is missing");
            ClickAt(w, CardArrow(w));
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0, "the arrow does not fold them on the today page");
            vm.Navigate(NavPage.Calendar);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 0, "folded by hand, they came back after the today page");

            ClickAt(w, Find<Button>(w, "ReminderFolded"));
            SettleWindow();
            Check(CardsOnScreen(w).Count == 3 && vm.ImportantFoldPending is null, "the button did not bring them out to wait again");
            var first = vm.DueReminders[0];
            first.DismissCommand.Execute(null);
            SettleWindow();
            Check(!vm.DueReminders.Contains(first), "知道了 did not put the card away");

            // with a time of their own they fold like the others; both ways it holds at once
            vm.ImportantFoldIn60 = true;
            Check(vm.ImportantFoldPending == TimeSpan.FromSeconds(60), $"1 minute chosen, waiting {vm.ImportantFoldPending}");
            vm.ImportantNeverFold = true;
            Check(vm.ImportantFoldPending is null, "never chosen again, the time still runs");
            vm.ImportantFoldIn20 = true;
            PressBesideTheCards(w);
            Check(CardsOnScreen(w).All(c => !((ReminderCard)c.DataContext!).Notice.IsImportant), "with a time chosen, a press beside the cards left an important one");
        }, 1366, 768);

        Test("reminders_an_important_card_has_its_own_time", (_, _) => Quiet((vm, w, pin) =>
        {
            vm.ImportantFoldIn20 = true;
            Check(vm.CardsFoldIn10, "the choice for the important ones changed the other");
            var exam = Tomorrow("ABC123 Quiz 2", exam: true);
            pin([exam]);
            Check(vm.ImportantFoldPending == TimeSpan.FromSeconds(20) && vm.ReminderFoldPending is null, $"an important card alone waits {vm.ImportantFoldPending}, the others {vm.ReminderFoldPending}");
            pin([exam, Tomorrow("Read chapter 4")]);
            Check(vm.ImportantFoldPending == TimeSpan.FromSeconds(20) && vm.ReminderFoldPending == TimeSpan.FromSeconds(10), $"together: {vm.ImportantFoldPending}, {vm.ReminderFoldPending}");
            string Out() => string.Join(", ", CardsOnScreen(w).Select(c => ((ReminderCard)c.DataContext!).Title));
            vm.FoldTimeUp(important: false);
            SettleWindow();
            Check(Out() == "ABC123 Quiz 2" && vm.ImportantFoldPending == TimeSpan.FromSeconds(20), $"after 10 seconds: {Out()}, waiting {vm.ImportantFoldPending}");
            vm.FoldTimeUp(important: true);
            SettleWindow();
            Check(Out() == "" && vm.FoldedReminderCount == 2, $"after 20 seconds: {Out()}");

            // the other way round: the plain ones wait, the important one goes
            vm.CardsNeverFold = true;
            vm.UnfoldRemindersCommand.Execute(null);
            Check(vm.ReminderFoldPending is null && vm.ImportantFoldPending == TimeSpan.FromSeconds(20), $"plain never: {vm.ReminderFoldPending}, {vm.ImportantFoldPending}");
            vm.FoldTimeUp(important: true);
            vm.FoldTimeUp(important: false);
            SettleWindow();
            Check(Out() == "Read chapter 4", $"plain never, important up: {Out()}");
        }));

        Test("reminders_what_is_important", (_, _) => Quiet((vm, w, pin) =>
        {
            static ReminderNotice Of(string phase, string kind = ReminderCard.TaskKind, bool exam = false) => new("k", kind, "t", DateTime.Today, null, phase, Exam: exam);
            foreach (var phase in new[] { ReminderNotice.Overdue, ReminderNotice.DueToday, ReminderNotice.Soon, ReminderNotice.Started })
                Check(Of(phase).IsImportant, phase + " must wait");
            foreach (var phase in new[] { ReminderNotice.DueTomorrow, ReminderNotice.AllDayToday, ReminderNotice.Before })
                Check(!Of(phase).IsImportant && Of(phase, exam: true).IsImportant, phase + ": only an exam waits");
            Check(!Of("", ReminderCard.WaitingKind).IsImportant, "what waits in To confirm must not wait here too");

            // the two together: the plain one folds, the exam stays, the button counts the one it stands for
            pin([Tomorrow("Read chapter 4"), Tomorrow("ABC123 Quiz 2", exam: true)]);
            Check(CardsOnScreen(w).Count == 2 && vm.ReminderFoldPending == TimeSpan.FromSeconds(10), "the plain card waits for its time");
            vm.FoldTimeUp(important: false);
            SettleWindow();
            Check(CardsOnScreen(w).Count == 1 && ((ReminderCard)CardsOnScreen(w)[0].DataContext!).Title == "ABC123 Quiz 2" && vm.FoldedReminderCount == 1, "the exam's card must be the one that is left");
        }));

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
        foreach (var language in new[] { Localizer.Chinese, Localizer.English, Localizer.Malay })
            Test($"reminders_three_waiting_cards_fit_and_cover_no_header_button_{width}x{height}_{language}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-more-zh");
                vm.SetLanguageCommand.Execute(language);
                var wrong = new List<string>();
                void Look(string where, int count = 3)
                {
                    foreach (var open in new[] { false, true })
                    {
                        vm.AssistantOpen = open;
                        SettleWindow();
                        var at = $"{where}, panel {(open ? "open" : "closed")}";
                        var cards = CardsOnScreen(w);
                        if (cards.Count != count) { wrong.Add($"{at}: {cards.Count} cards"); continue; }
                        var layer = Rect(Find<StackPanel>(w, "ReminderLayer"), w);
                        if (layer.X < 0 || layer.Right > w.Bounds.Width || layer.Bottom > w.Bounds.Height) wrong.Add($"{at}: the cards {layer} are not all in the window");
                        foreach (var b in cards.SelectMany(c => c.GetVisualDescendants().OfType<Button>()).Where(b => b.IsEffectivelyVisible))
                        {
                            var card = cards.First(c => c.IsVisualAncestorOf(b));
                            if (!Rect(card, w).Inflate(1).Contains(Rect(b, w))) wrong.Add($"{at}: the card's button {b.Name ?? b.Content} {Rect(b, w)} is cut by its card {Rect(card, w)}");
                        }

                        var arrow = Rect(cards[0].GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReminderFold"), w);
                        var hit = w.InputHitTest(arrow.Center) as Visual;
                        if (hit?.GetVisualAncestors().Prepend(hit).OfType<Button>().FirstOrDefault()?.Name != "ReminderFold") wrong.Add($"{at}: the arrow at {arrow} cannot be pressed");
                        foreach (var b in w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Bounds.Width > 1
                                     && (b.Name is "PinButton" or "ReminderFolded" || b.GetVisualAncestors().OfType<Control>().Any(a => a.Classes.Contains("pageHead") || a.Name is "ReaderHeaderTools" or "SearchLayer"))
                                     && (!vm.Reader.IsOpen || b.GetVisualAncestors().Any(a => a is Views.ReaderPage) || b.Name == "ReminderFolded")))
                            foreach (var c in cards)
                                if (Rect(c, w).Intersects(Rect(b, w).Deflate(1))) wrong.Add($"{at}: a card {Rect(c, w)} lies over {b.Name ?? b.Content} {Rect(b, w)}");
                    }
                }

                foreach (var page in ReminderPages)
                {
                    vm.Navigate(page);
                    Look(page.ToString());
                    if (page == NavPage.Inbox) SaveShot(w, $"stay_inbox_{width}_{language}");
                }

                ShellScenarios.Apply(vm, "reader-reminder-zh");
                vm.SetLanguageCommand.Execute(language);
                Check(vm.Reader.IsOpen, "the reader is not open");
                Look("reader", 2);
                SaveShot(w, $"stay_reader_{width}_{language}");
                Check(wrong.Count == 0, $"{wrong.Count} place(s): " + string.Join(" ;; ", wrong.Take(8)));
            }, width, height);

        foreach (var (width, height) in new[] { (1280, 720), (884, 510) })
            Test($"reminders_beside_the_open_assistant_a_waiting_card_lies_above_the_week_{width}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-zh");
                vm.Navigate(NavPage.Today);
                vm.AssistantOpen = false;
                SettleWindow();
                var strip = Find<Border>(w, "StripCard");
                vm.AssistantOpen = true;
                SettleWindow();
                SaveShot(w, $"stay_today_{width}");
                Check(CardsOnScreen(w).Count == 2, $"{CardsOnScreen(w).Count} cards beside the open panel");
                foreach (var c in CardsOnScreen(w)) Check(!Rect(c, w).Intersects(Rect(strip, w)), $"a card {Rect(c, w)} lies over the 7 days {Rect(strip, w)}");
                // user, 12-24: small cards, side by side and as wide together as the week, not a stack at the right with nothing at its left
                if (width >= 1280) Check(BesideEachOther(w, 2, strip) is var problem && problem.Length == 0, problem);

                var week = Find<ScrollViewer>(w, "WeekStripScroll");
                Check(width < 1280 || week.Extent.Width <= week.Viewport.Width + 0.5, $"the week is {week.Extent.Width:0} wide in {week.Viewport.Width:0}");
                var scroll = Find<ScrollViewer>(w, "TodayScroll");
                scroll.Offset = new Vector(0, 80);
                SettleWindow();
                foreach (var c in CardsOnScreen(w)) Check(!Rect(c, w).Intersects(Rect(strip, w)), $"scrolled, a card {Rect(c, w)} lies over the 7 days {Rect(strip, w)}");
                scroll.Offset = default;
                SettleWindow();

                var low = Rect(strip, w).Y;
                ClickAt(w, CardArrow(w));
                SettleWindow();
                Check(CardsOnScreen(w).Count == 0 && Rect(strip, w).Y < low - 100, $"folded, the 7 days did not move up again: {low} to {Rect(strip, w).Y}");
                vm.AssistantOpen = false;
                SettleWindow();
                Check(CardsOnScreen(w).Count == 0 && !vm.TodayMakesRoom, "folded by hand, the cards came out by themselves when the panel closed");
                vm.ReminderPillCommand.Execute(null);
                SettleWindow();
                Check(CardsOnScreen(w).Count == 2 && vm.TodayMakesRoom, "with the panel closed the button does not bring the cards back into their column");
                ClickAt(w, CardArrow(w));
                SettleWindow();
                Check(CardsOnScreen(w).Count == 0 && !vm.TodayMakesRoom, "with the panel closed the arrow on a card does not fold them");
                foreach (var percent in width >= 1280 ? new[] { 100, 125, 150 } : [175, 200, 225]) Check(DoesNotRest(percent) is var going && going.Length == 0, going);
            }, width, height);

        // user, 12-24: the small cards are the ones to keep. Three of them beside the open panel, in the user's own window and a smaller one
        foreach (var (width, height) in new[] { (1434, 900), (1280, 720) })
        foreach (var language in new[] { Localizer.Chinese, Localizer.English, Localizer.Malay })
            Test($"reminders_three_small_cards_lie_side_by_side_above_the_week_{width}_{language}", (vm, w) =>
            {
                ShellScenarios.Apply(vm, "reminder-more-zh");
                vm.SetLanguageCommand.Execute(language);
                vm.NavigateCommand.Execute(NavPage.Today);
                vm.AssistantOpen = true;
                SettleWindow();
                vm.UnfoldRemindersCommand.Execute(null);
                SettleWindow();
                SaveShot(w, $"small_{width}_{language}");
                var fit = language == Localizer.Chinese ? 3 : 2; // "Open calendar" is twice as long as 去日历: the third is behind "3 more reminders"
                Check(BesideEachOther(w, fit, Find<Border>(w, "StripCard")) is var problem && problem.Length == 0, problem);
                // what the button counts is what is there: the cards, and the rest in the link under them
                var rest = vm.Today.Items.Count - fit;
                Check(vm.ReminderRest == rest && Find<Button>(w, "ReminderMore").IsEffectivelyVisible == rest > 0, $"{vm.RemindersText}: {fit} cards and {vm.ReminderOverflowText}");
            }, width, height);

        Test("notify_cards_setting_is_kept_and_holds_at_once_in_three_languages", (_, _) =>
        {
            var source = new RecordingSource { HasTray = true };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Notifications");
                Pump();
                var times = new[] { "10", "20", "30", "60", "Never" }.Select(t => Find<RadioButton>(window, "NotifyCards" + t)).ToList();
                var important = new[] { "10", "20", "30", "60", "Never" }.Select(t => Find<RadioButton>(window, "NotifyImportant" + t)).ToList();
                var leads = new[] { 5, 15, 30, 60 }.Select(m => Find<RadioButton>(window, $"NotifyLead{m}")).ToList();
                Check(times.All(t => t.IsEffectivelyVisible) && times.Count(t => t.IsChecked == true) == 1 && times[0].IsChecked == true
                      && important.All(t => t.IsEffectivelyVisible) && important.Count(t => t.IsChecked == true) == 1 && important[4].IsChecked == true,
                    "at first 10 seconds, and the important ones wait");
                foreach (var (at, seconds) in new[] { (1, 20), (2, 30), (3, 60), (4, 0) })
                {
                    times[at].IsChecked = true;
                    Pump();
                    Check(source.Prefs.CardSeconds == seconds && times.Count(t => t.IsChecked == true) == 1, $"choice {at}: kept as {source.Prefs.CardSeconds}");
                }

                foreach (var (at, seconds) in new[] { (0, 10), (1, 20), (2, 30), (3, 60) })
                {
                    important[at].IsChecked = true;
                    Pump();
                    Check(source.Prefs.ImportantSeconds == seconds && source.Prefs.CardSeconds == 0 && important.Count(t => t.IsChecked == true) == 1 && times[4].IsChecked == true,
                        $"important choice {at}: kept as {source.Prefs}");
                }

                times[2].IsChecked = true;
                important[1].IsChecked = true;
                Pump();
                Check(source.Prefs is { CardSeconds: 30, ImportantSeconds: 20, LeadMinutes: 15, SendWindows: true } && leads[1].IsChecked == true, $"kept: {source.Prefs}");
                var again = new ShellViewModel(source);
                Check(again is { CardsFoldIn30: true, ImportantFoldIn20: true }, "not read back at the next start");
                source.Prefs = source.Prefs with { CardSeconds = 45, ImportantSeconds = 45 };
                again = new ShellViewModel(source);
                Check(again is { CardsFoldIn10: true, ImportantNeverFold: true }, "45 seconds does not read as 10, and as never for the important ones");
                Check(Rect(important[0], window).X >= Rect(times[0], window).X + 16, "the important ones are not a step in under the others");

                foreach (var (language, label) in new[] { (Localizer.Chinese, "提醒卡片多久自己收起"), (Localizer.Malay, "Lipat kad peringatan selepas"), (Localizer.English, "Fold reminder cards after") })
                {
                    shell.SetLanguageCommand.Execute(language);
                    Pump();
                    Check(Find<TextBlock>(window, "NotifyCardsLabel").Text == label && (times[4].Content as string) == Localizer.Get("Settings.Notify.CardsNever"), $"{language}: the section did not follow");
                    SaveShot(window, "stay_settings_" + language);
                }
            }
            finally
            {
                window.Close();
            }
        });
    }
}
