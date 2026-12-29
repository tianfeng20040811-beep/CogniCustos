using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 53 #11 for the whole window (Fable, 12-17 06:20): the second press of a double click is passed on only when it lands on what the
/// first press pressed. Fable's five: a link that opens another page, two cards in a row, a card that opens its dialog, the same
/// button twice (it still counts twice) and a text box (a double click still selects a word). Line D's (待定 889–895): a delete
/// swapped for its red confirmation in the same place, a button the first press turned red, a link whose report covers the window
/// with a backdrop that closes on a press, a press that closes the help with a button under it, and a sent picture shown large
/// (its dark layer is on the window, outside the shell). A real double click each time: two presses at one point inside the
/// system's double-click time.
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// 12-23: with other programs filling the processor, laying the new page out took longer than the system's double-click time, and the
    /// second press arrived as a first one: two tests failed on the clock, not on the program. Set when a press at the same point as the
    /// one before counts as a first press; a test that fails with it set is run again.
    /// </summary>
    private static bool SlowDoubleClick;

    private static void SecondPressTests()
    {
        Point? last = null;
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((top, e) =>
        {
            var at = e.GetPosition(top);
            if (e.ClickCount == 1 && last == at) SlowDoubleClick = true;
            last = at;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);

        Test("second_press_after_the_today_link_presses_nothing_on_the_new_page", (_, _) =>
        {
            var landed = 0;
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (884, 510, "en"), (1280, 720, "zh"), (1280, 720, "en") })
            {
                var shell = WithPortalCards(lang);
                var window = new ShellWindow(shell) { Width = w, Height = h };
                window.Show();
                Pump();
                var clicked = Clicks(window);
                try
                {
                    var where = $"{w}x{h} {lang}";
                    Check(shell.HasMorePending, $"{where}: Today has no link to 待确认 ({shell.PendingCount} waiting)");
                    var link = Find<Control>(window, "PendingCard").GetVisualDescendants().OfType<Button>()
                        .First(b => Equals(b.CommandParameter, "Inbox") && b.IsEffectivelyVisible);
                    var at = CenterIn(link, window);
                    var pending = shell.Inbox.Count;

                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    SettleBetween(window); // a real double click leaves the new page time to be laid out
                    if (PressableAt(window, at) is { } under && !ReferenceEquals(under, link)) landed++;
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    Pump();

                    Check(shell.CurrentPage == NavPage.Inbox, $"{where}: the link opened {shell.CurrentPage}");
                    Check(clicked.Count == 1, $"{where}: clicked {string.Join(" + ", clicked)}");
                    Check(!shell.Dialog.IsOpen && shell.Inbox.Count == pending, $"{where}: the second press did something on 待确认");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }

            // a check that cannot fail is no check: at some size a button of 待确认 must sit where the link was
            Check(landed > 0, "at no size did a button of 待确认 come under the link, so this tests nothing");
        });

        Test("second_press_after_a_card_set_aside_does_not_set_aside_the_next", (_, _) =>
        {
            // a portal card's 「忽略」 sets it aside at once and the cards below move up. Cards differ in height, so the test tries
            // each portal card in a fresh window for one whose next card brings its own 「忽略」 under the mouse, then double-clicks it.
            var tested = 0;
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (1280, 720, "en"), (884, 1040, "zh") })
            {
                var where = $"{w}x{h} {lang}";
                Point? at = null;
                var index = -1;
                for (var i = 0; i < 8 && at is null; i++)
                {
                    var (shell, window) = InboxShown(lang, w, h);
                    try
                    {
                        if (IgnoreOf(window, shell, i) is not { CommandParameter: InboxEntry { Head.Portal: not null } } ignore) continue;
                        // the points that press this 「忽略」 now (none when it is out of view) and the next card's once it is gone
                        var rect = RectIn(ignore, window);
                        var onFirst = new List<Point>();
                        for (var x = rect.X + 2; x < rect.Right - 1; x += 4)
                        for (var y = rect.Y + 2; y < rect.Bottom - 1; y += 4)
                            if (ReferenceEquals(PressableAt(window, new Point(x, y)), ignore)) onFirst.Add(new Point(x, y));
                        if (onFirst.Count == 0) continue;
                        ignore.Command!.Execute(ignore.CommandParameter);
                        Settle(window);
                        if (shell.Dialog.IsOpen || IgnoreOf(window, shell, i) is not { } next) continue;
                        // a point with 8 px of the shared place on every side, so a fresh window a pixel off still presses both
                        var onBoth = onFirst.Where(p => ReferenceEquals(PressableAt(window, p), next)).Select(p => (p.X, p.Y)).ToHashSet();
                        var deep = onBoth.Where(p => new[] { (8, 0), (-8, 0), (0, 8), (0, -8), (8, 8), (-8, -8), (8, -8), (-8, 8) }
                            .All(d => onBoth.Contains((p.X + d.Item1, p.Y + d.Item2)))).ToList();
                        if (deep.Count == 0) continue;
                        var mid = (X: deep.Average(p => p.X), Y: deep.Average(p => p.Y));
                        var best = deep.MinBy(p => Math.Abs(p.X - mid.X) + Math.Abs(p.Y - mid.Y));
                        at = new Point(best.X, best.Y);
                        index = i;
                    }
                    finally
                    {
                        window.Close();
                        Pump();
                    }
                }

                if (at is not { } point) continue;
                tested++;
                var (shell2, window2) = InboxShown(lang, w, h);
                var clicked = Clicks(window2);
                try
                {
                    var ignore = IgnoreOf(window2, shell2, index)!;
                    var first = ((InboxEntry)ignore.CommandParameter!).Head;
                    var cards = shell2.Inbox.Count;
                    var landing = PressableAt(window2, point);
                    Check(ReferenceEquals(landing, ignore),
                        $"{where}: the first press at {point} would land on {(landing is null ? "nothing" : Describe(landing))}, not on 「忽略」 at {RectIn(ignore, window2)}");

                    window2.MouseDown(point, MouseButton.Left);
                    window2.MouseUp(point, MouseButton.Left);
                    SettleBetween(window2);
                    var under = PressableAt(window2, point) as Button;
                    Check(under is { CommandParameter: InboxEntry next } && ReferenceEquals(under.Command, shell2.IgnoreIncomingCommand) && !ReferenceEquals(next.Head, first),
                        $"{where}: the next card's 「忽略」 did not come under the mouse ({(under is null ? "nothing" : Describe(under))}), so this tests nothing");
                    window2.MouseDown(point, MouseButton.Left);
                    window2.MouseUp(point, MouseButton.Left);
                    Pump();

                    Check(shell2.Inbox.All(e => !ReferenceEquals(e.Head, first)), $"{where}: the first card was not set aside");
                    Check(shell2.Inbox.Count == cards - 1, $"{where}: {cards - shell2.Inbox.Count} cards went, not one");
                    Check(!shell2.Dialog.IsOpen && clicked.Count == 1, $"{where}: clicked {string.Join(" + ", clicked)}");
                }
                finally
                {
                    window2.Close();
                    Pump();
                }
            }

            Check(tested > 0, "at no size did the next card's 「忽略」 come under the first one's, so this tests nothing");
        });

        Test("second_press_after_a_card_opens_its_dialog_presses_nothing_in_it", (_, _) =>
        {
            // a card's 确认 writes at once; what opens a dialog is a click on the card (its details, with 确认, 忽略 and 修改).
            // The test finds a point where the dialog puts one of its buttons under the card that opened it, and double-clicks there.
            var tested = 0;
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (884, 510, "en"), (1280, 720, "zh"), (1280, 720, "en"), (884, 1040, "zh") })
            {
                var shell = new ShellViewModel(new DemoShellDataSource());
                shell.ApplyLanguage(lang);
                shell.Navigate(NavPage.Inbox);
                var window = new ShellWindow(shell) { Width = w, Height = h };
                window.Show();
                Pump();
                var clicked = Clicks(window);
                try
                {
                    var where = $"{w}x{h} {lang}";
                    Point? at = null;
                    foreach (var card in window.GetVisualDescendants().OfType<Button>()
                                 .Where(b => b.Classes.Contains("plainRow") && b.IsEffectivelyVisible && b.CommandParameter is CardItem).ToList())
                    {
                        var cardRect = RectIn(card, window);
                        card.Command!.Execute(card.CommandParameter);
                        Settle(window);
                        var buttons = shell.Dialog.IsOpen
                            ? Find<Control>(window, "DialogCard").GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled)
                                .Select(b => RectIn(b, window)).ToList()
                            : [];
                        shell.Dialog.CancelCommand.Execute(null);
                        Pump();
                        var overlap = buttons.Select(r => r.Intersect(cardRect)).FirstOrDefault(r => r.Width >= 8 && r.Height >= 8);
                        if (overlap.Width < 8) continue;
                        at = overlap.Center;
                        break;
                    }

                    if (at is not { } point) continue;
                    tested++;
                    clicked.Clear();
                    var pending = shell.Inbox.Count;
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                    SettleBetween(window);
                    Check(shell.Dialog.IsOpen, $"{where}: a click on the card did not open its dialog");
                    var under = PressableAt(window, point);
                    Check(under is not null && under.GetVisualAncestors().Contains(Find<Control>(window, "DialogCard")),
                        $"{where}: no button of the dialog under the mouse ({(under is null ? "nothing" : Describe(under))}), so this tests nothing");
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                    Pump();

                    Check(shell.Dialog.IsOpen, $"{where}: the second press closed the dialog ({Describe(under!)})");
                    Check(shell.Inbox.Count == pending, $"{where}: the second press decided the card");
                    Check(clicked.Count == 1, $"{where}: clicked {string.Join(" + ", clicked)}");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }

            Check(tested > 0, "at no size did the dialog put a button over the card that opened it, so this tests nothing");
        });

        Test("second_press_on_the_same_month_button_moves_two_months", (vm, w) =>
        {
            vm.Navigate(NavPage.Calendar);
            Pump();
            var next = Find<Button>(w, "CalendarNext");
            var before = vm.Calendar.Year * 12 + vm.Calendar.Month;
            var at = CenterIn(next, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleBetween(w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            var moved = vm.Calendar.Year * 12 + vm.Calendar.Month - before;
            Check(moved == 2, $"a double click on the next-month button moved {moved} months, not 2");
        });

        Test("second_press_in_a_text_box_selects_a_word", (_, w) =>
        {
            var box = Find<TextBox>(w, "SearchBox");
            box.Text = "lab moves";
            Pump();
            var at = box.TranslatePoint(new Point(box.Padding.Left + 6, box.Bounds.Height / 2), w)!.Value;
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check((box.SelectedText ?? "").Trim() == "lab", $"a double click in the box selected '{box.SelectedText}', not the word");
        });

        Test("second_press_on_a_delete_swapped_for_its_confirmation_only_arms", (vm, w) =>
        {
            // the bin hides and a red 「删除」 takes its place, bound to the same command: the second press would delete
            vm.Navigate(NavPage.Knowledge);
            Pump();
            var bin = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KnowledgeRemove" && b.IsEffectivelyVisible);
            var row = bin.DataContext;
            var rows = vm.Study.Knowledge.Rows.Count;
            var at = CenterIn(bin, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleBetween(w);
            var under = PressableAt(w, at) as Button;
            Check(under is { Name: "KnowledgeRemoveConfirm" } && ReferenceEquals(under.DataContext, row) && ReferenceEquals(under.Command, bin.Command),
                $"the red confirmation did not come under the mouse ({(under is null ? "nothing" : Describe(under))}), so this tests nothing");
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.Study.Knowledge.Rows.Count == rows && under!.IsEffectivelyVisible, "a double click on the bin deleted the material");

            // a click of its own on the confirmation deletes (away from the last press, so it is not a double click)
            var again = new Point(at.X + 12, at.Y);
            w.MouseDown(again, MouseButton.Left);
            w.MouseUp(again, MouseButton.Left);
            Pump();
            Check(vm.Study.Knowledge.Rows.Count == rows - 1, "a click of its own on the red 「删除」 did not delete");
        });

        Test("second_press_on_a_button_turned_red_only_arms", (vm, w) =>
        {
            // 「清空记录」 turns red in place on the first press; the second press of the same double click would clear
            vm.Navigate(NavPage.Sandbox);
            Pump();
            var clear = Find<Button>(w, "SandboxClear");
            var at = CenterIn(clear, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.Sandbox.ClearArmed && clear.Classes.Contains("danger"), "the first press did not turn 「清空记录」 red");
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.Sandbox.ClearArmed && vm.Sandbox.Requests.Count == 2, "a double click on 「清空记录」 cleared instead of arming");

            // a click of its own clears
            var again = new Point(at.X + 12, at.Y);
            w.MouseDown(again, MouseButton.Left);
            w.MouseUp(again, MouseButton.Left);
            Pump();
            Check(vm.Sandbox.Requests.Count == 0, "a click of its own on the red 「清空记录」 did not clear");
        });
        Test("second_press_after_a_link_opens_the_mail_report_does_not_close_it", (vm, w) =>
        {
            // the report covers the window with a backdrop that closes it on a press: the second press of a double click on the
            // link lands on that backdrop, nothing pressable where the first press pressed a link
            vm.Navigate(NavPage.Inbox);
            _ = vm.ReadMailCoreAsync();
            PumpUntil(() => !vm.MailReading, "the read");
            Pump();
            var link = Find<Button>(w, "MailReportLink");
            Check(link.IsEffectivelyVisible, "no link to the mail report after a read");
            var at = CenterIn(link, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleBetween(w);
            Check(vm.MailReport.IsOpen, "the link did not open the report");
            var hit = w.InputHitTest(at) as Visual;
            Check(PressableAt(w, at) is null && hit is not null && hit.GetSelfAndVisualAncestors().Any(v => v is Control { Name: "MailReportBackdrop" }),
                $"the report's backdrop is not under the mouse ({(hit is null ? "nothing" : Describe(hit))}), so this tests nothing");
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.MailReport.IsOpen, "the second press closed the report through its backdrop");

            // a press of its own on the backdrop closes it, as before
            var again = new Point(at.X + 12, at.Y);
            w.MouseDown(again, MouseButton.Left);
            w.MouseUp(again, MouseButton.Left);
            Pump();
            Check(!vm.MailReport.IsOpen, "a press of its own on the backdrop did not close the report");
        });

        Test("second_press_after_a_press_closes_the_help_presses_nothing_under_it", (vm, w) =>
        {
            // a press outside the help closes it through its backdrop; the second press of a double click there lands on a button
            // the backdrop covered, where the first press pressed nothing
            vm.ToggleHelpCommand.Execute(null);
            Settle(w);
            Check(vm.HelpOpen, "the help did not open");
            Button? under = null;
            var at = default(Point);
            foreach (var button in w.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled).ToList())
            {
                var p = CenterIn(button, w);
                if (p.X <= 0 || p.Y <= 0 || p.X >= w.Bounds.Width || p.Y >= w.Bounds.Height || PressableAt(w, p) is not null) continue;
                if (w.InputHitTest(p) is not Visual hit || !hit.GetSelfAndVisualAncestors().Any(v => v is Control { Name: "HelpBackdrop" })) continue;
                under = button;
                at = p;
                break;
            }

            Check(under is not null, "no button lies under the help's backdrop, so this tests nothing");
            var clicked = Clicks(w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleBetween(w);
            Check(!vm.HelpOpen, "a press outside the help did not close it");
            Check(ReferenceEquals(PressableAt(w, at), under), $"{Describe(under!)} is not under the mouse once the help is closed, so this tests nothing");
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(clicked.Count == 0, $"the second press pressed {string.Join(" + ", clicked)}");
        });

        Test("second_press_after_a_picture_opens_large_does_not_close_it", (vm, w) =>
        {
            // a press on a sent picture shows it large over the whole window, on the window itself and so outside the shell's
            // watch; the second press of a double click there lands on the dark layer, which closes it on a press
            var png = Picture(200, 100);
            var message = new ChatMessage(ChatRole.User, "看这张图") { Picture = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(png)), PictureBytes = png };
            vm.ToggleAssistantCommand.Execute(null);
            vm.Chat.Add(message);
            Settle(w);
            var small = w.GetVisualDescendants().OfType<Image>().First(i => i.Name == "QuestionPicture");
            var at = CenterIn(small, w);
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            SettleBetween(w);
            Check(vm.IsPictureViewOpen, "a press on the sent picture did not open it large");
            var hit = w.InputHitTest(at) as Visual;
            Check(hit is not null && hit.GetSelfAndVisualAncestors().Any(v => v is Control { Name: "PictureLightboxBackdrop" }),
                $"the dark layer is not under the mouse ({(hit is null ? "nothing" : Describe(hit))}), so this tests nothing");
            w.MouseDown(at, MouseButton.Left);
            w.MouseUp(at, MouseButton.Left);
            Pump();
            Check(vm.IsPictureViewOpen, "the second press closed the large picture through its dark layer");

            // a press of its own on the dark layer closes it, as before
            var again = new Point(at.X + 12, at.Y);
            w.MouseDown(again, MouseButton.Left);
            w.MouseUp(again, MouseButton.Left);
            Pump();
            Check(!vm.IsPictureViewOpen, "a press of its own on the dark layer did not close the large picture");
        });
    }

    /// <summary>Every button click in the window, whoever handles it.</summary>
    private static List<string> Clicks(Window window)
    {
        var clicked = new List<string>();
        window.AddHandler(Button.ClickEvent, (_, e) => clicked.Add(Describe(e.Source as Visual ?? window)),
            Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        return clicked;
    }

    /// <summary>The demo with its portal signed in and read, so 待确认 holds the portal's cards too.</summary>
    private static ShellViewModel WithPortalCards(string lang)
    {
        var source = new DemoShellDataSource { PortalPageDelay = TimeSpan.Zero };
        source.PortalSignInAsync(CancellationToken.None).GetAwaiter().GetResult();
        var shell = new ShellViewModel(source);
        shell.ApplyLanguage(lang);
        _ = shell.ReadPortalAsync();
        PumpUntil(() => !shell.PortalReading && shell.Inbox.Any(e => e.Head.Portal is not null), "the portal read");
        return shell;
    }

    /// <summary>待确认 with the portal's cards, in a window of this size.</summary>
    private static (ShellViewModel Shell, ShellWindow Window) InboxShown(string lang, int width, int height)
    {
        var shell = WithPortalCards(lang);
        shell.Navigate(NavPage.Inbox);
        var window = new ShellWindow(shell) { Width = width, Height = height };
        window.Show();
        Settle(window);
        return (shell, window);
    }

    /// <summary>The 「忽略」 of the card at this place in 待确认.</summary>
    private static Button? IgnoreOf(ShellWindow window, ShellViewModel shell, int index) =>
        (Find<ItemsControl>(window, "InboxList").ContainerFromIndex(index) as Control)?.GetVisualDescendants().OfType<Button>()
        .FirstOrDefault(b => ReferenceEquals(b.Command, shell.IgnoreIncomingCommand) && b.IsEffectivelyVisible);

    /// <summary>Runs what is queued and draws a frame: hit testing reads the last frame drawn, as the next real press does.</summary>
    private static void Settle(Window window)
    {
        for (var i = 0; i < 6; i++) Pump();
        using (window.CaptureRenderedFrame()) { }
    }

    /// <summary>
    /// The same between the two presses of a double click, and the second one is in time however long this computer took to lay the page out
    /// (12-29: with little memory left, six tries in a row were too late, and the test failed on the clock once more). The time of the last press
    /// is kept inside the mouse of the window; when it cannot be reached, nothing changes and a late press is made again as before.
    /// </summary>
    private static void SettleBetween(Window window)
    {
        Settle(window);
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var platform = typeof(TopLevel).GetProperty("PlatformImpl", any)?.GetValue(window);
        var now = platform?.GetType().GetProperty("Timestamp", any)?.GetValue(platform);
        var mouse = platform?.GetType().GetProperty("MouseDevice", any)?.GetValue(platform);
        if (now is ulong && mouse?.GetType().GetField("_lastClickTime", any) is { } last && last.FieldType == typeof(ulong)) last.SetValue(mouse, now);
    }

    private static Rect RectIn(Control control, Visual window) =>
        new(control.TranslatePoint(new Point(0, 0), window)!.Value, control.Bounds.Size);

    private static Point CenterIn(Control control, Visual window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    /// <summary>The nearest control a press at this point would press, as SecondPress looks for it.</summary>
    private static Control? PressableAt(Window window, Point at) =>
        (window.InputHitTest(at) as Visual)?.GetSelfAndVisualAncestors()
        .FirstOrDefault(v => v is Button or MenuItem or ListBoxItem or ComboBox or TabItem or TreeViewItem or Slider) as Control;
}
