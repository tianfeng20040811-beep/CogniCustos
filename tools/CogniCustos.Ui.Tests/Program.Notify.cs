using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// Design 45, 1-3: a new reminder also goes out as a Windows notification when the window is not in front (R2–R4, R6), a
/// click opens what it was about (R5), the settings of 提醒设置 (R7), and staying in the tray (R8). The recording source
/// stands in for the tray. Made-up course ABC123 only.
/// </summary>
internal static partial class Program
{
    private static ReminderNotice Soon(int id, int hour, string title = "ABC123 Lecture", bool notified = false, LinkView? link = null)
    {
        var at = DateTime.Today.AddHours(hour);
        return new ReminderNotice($"entry:{id}:{at:yyyy-MM-dd}T{at:HH:mm}", ReminderCard.BlockKind, title, at, at.AddHours(1),
            ReminderNotice.Soon, $"entry:{id}", Reminding: true, Timed: true, Priority: 10, Link: link, Notified: notified);
    }

    /// <summary>A shell with no window: the first check has run (nothing due), and the window is "minimized".</summary>
    private static (ShellViewModel Shell, RecordingSource Source) NotifyShell(bool inFront = false)
    {
        var source = new RecordingSource { HasTray = true };
        var shell = new ShellViewModel(source);
        Pump();
        shell.WindowInFront = inFront;
        return (shell, source);
    }

    private static void NotifyTests()
    {
        Test("notify_a_new_reminder_goes_out_once_when_the_window_is_not_in_front", (_, _) =>
        {
            var (shell, source) = NotifyShell();
            var lecture = Soon(1, 10, link: new LinkView("https://abc-uni.webex.com/meet/xyz123", "abc-uni.webex.com", LinkView.No));
            source.Due.Add(lecture);
            shell.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(source.SystemNotices.Count == 1, $"{source.SystemNotices.Count} notifications for one new reminder");
            var (title, text) = source.SystemNotices[0];
            Check(title == Localizer.Get("Reminder.Block"), $"title '{title}'");
            Check(text == "ABC123 Lecture" + Environment.NewLine + WhenText.Standalone(lecture, DateTime.Today), $"text '{text}'");
            Check(!text.Contains("http", StringComparison.OrdinalIgnoreCase) && !text.Contains("webex", StringComparison.OrdinalIgnoreCase),
                "R3: the class link went into the notification");
            Check(source.NotifiedKeys.SequenceEqual([lecture.Key]), "R6: not marked as sent: " + string.Join(", ", source.NotifiedKeys));
            Check(shell.DueReminders.Any(c => c.Key == lecture.Key), "the card is not there as well");

            shell.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(51));
            Check(source.SystemNotices.Count == 1, "the same reminder went out again on the next check");

            // the language of the window is the language of the notification
            Localizer.SetLanguage(Localizer.Chinese);
            source.Due.Add(Soon(2, 11, "ABC123 Tutorial"));
            shell.CheckReminders(DateTime.Today.AddHours(10).AddMinutes(50));
            Check(source.SystemNotices.Count == 2 && source.SystemNotices[1].Title == "日程马上开始", $"zh title '{source.SystemNotices.LastOrDefault().Title}'");
        });

        Test("notify_nothing_goes_out_in_front_turned_off_already_sent_at_start_or_without_a_tray", (_, _) =>
        {
            // in front: only the card
            var (front, frontSource) = NotifyShell(inFront: true);
            frontSource.Due.Add(Soon(1, 10));
            front.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(frontSource.SystemNotices.Count == 0 && front.DueReminders.Count == 1, "in front: a notification, or no card");
            // ... and a card seen in front does not go out later
            front.WindowInFront = false;
            front.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(51));
            Check(frontSource.SystemNotices.Count == 0, "a card shown in front went out after the window left the front");

            // turned off
            var (off, offSource) = NotifyShell();
            off.SendWindowsNotifications = false;
            offSource.Due.Add(Soon(1, 10));
            off.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(offSource.SystemNotices.Count == 0 && !offSource.Prefs.SendWindows, "turned off, and still sent (or the choice was not kept)");

            // R6: already went out (before a restart)
            var (sent, sentSource) = NotifyShell();
            sentSource.Due.Add(Soon(1, 10, notified: true));
            sent.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(sentSource.SystemNotices.Count == 0, "R6: a reminder that went out before a restart went out again");

            // due when the program starts: the window opens with the card on it
            var startSource = new RecordingSource { HasTray = true };
            startSource.Due.Add(Soon(1, 10));
            var start = new ShellViewModel(startSource);
            Pump();
            start.WindowInFront = false;
            start.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(startSource.SystemNotices.Count == 0, "a reminder due at start went out");

            // no tray: nothing, and nothing marked
            var (bare, bareSource) = NotifyShell();
            bareSource.HasTray = false;
            bareSource.Due.Add(Soon(1, 10));
            bare.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            Check(bareSource.SystemNotices.Count == 0 && bareSource.NotifiedKeys.Count == 0, "without a tray something was sent or marked");
        });

        Test("notify_more_than_three_at_once_go_out_as_one", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                Localizer.SetLanguage(lang);
                var (shell, source) = NotifyShell();
                for (var i = 1; i <= 4; i++) source.Due.Add(Soon(i, 10, $"ABC123 Talk {i}"));
                shell.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
                Check(source.SystemNotices.Count == 1, $"{lang}: {source.SystemNotices.Count} notifications for four at once");
                var (title, text) = source.SystemNotices[0];
                Check(title == (lang == Localizer.Chinese ? "有 4 条提醒" : "4 reminders"), $"{lang}: title '{title}'");
                Check(text == string.Join(Environment.NewLine, Enumerable.Range(1, 4).Select(i => $"ABC123 Talk {i}")), $"{lang}: text '{text}'");
                Check(source.NotifiedKeys.Count == 4, $"{lang}: {source.NotifiedKeys.Count} marked as sent");

                var (three, threeSource) = NotifyShell();
                for (var i = 1; i <= 3; i++) threeSource.Due.Add(Soon(i, 10, $"ABC123 Talk {i}"));
                three.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
                Check(threeSource.SystemNotices.Count == 3, $"{lang}: three at once gave {threeSource.SystemNotices.Count}");
            }
        });

        Test("notify_a_click_opens_the_one_still_waiting_or_the_list", (_, _) =>
        {
            // one: the window comes back and the reminder opens like 去日历 on its card
            var (one, oneSource) = NotifyShell();
            var fronts = 0;
            one.FrontRequested += () => fronts++;
            var lecture = Soon(1, 10);
            oneSource.Due.Add(lecture);
            one.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            one.SystemNoticeClicked();
            Check(fronts == 1, "the window was not asked to come back");
            Check(one.IsCalendarPage && oneSource.Dismissed.Contains(lecture.Key) && one.DueReminders.All(c => c.Key != lecture.Key),
                $"the reminder did not open (calendar {one.IsCalendarPage}, dismissed {oneSource.Dismissed.Contains(lecture.Key)})");

            // two that went out one by one: Windows does not say which was clicked, so the list
            var (two, twoSource) = NotifyShell();
            twoSource.Due.Add(Soon(1, 10));
            twoSource.Due.Add(Soon(2, 10, "ABC123 Tutorial"));
            two.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            two.SystemNoticeClicked();
            Check(two.IsTodayPage && two.Today.IsListOpen && twoSource.Dismissed.Count == 0, "two waiting: the list did not open, or one was taken as seen");

            // four that went out together: the list
            var (many, manySource) = NotifyShell();
            for (var i = 1; i <= 4; i++) manySource.Due.Add(Soon(i, 10, $"ABC123 Talk {i}"));
            many.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            many.Navigate(NavPage.Tasks);
            many.SystemNoticeClicked();
            Check(many.IsTodayPage && many.Today.IsListOpen, "four together: the list did not open");

            // closed in the window meanwhile: the window only comes back
            var (gone, goneSource) = NotifyShell();
            var goneFronts = 0;
            gone.FrontRequested += () => goneFronts++;
            goneSource.Due.Add(Soon(1, 10));
            gone.CheckReminders(DateTime.Today.AddHours(9).AddMinutes(50));
            gone.Navigate(NavPage.Tasks);
            gone.DueReminders.Single().DismissCommand.Execute(null);
            gone.SystemNoticeClicked();
            Check(goneFronts == 1 && gone.IsTasksPage && !gone.Today.IsListOpen, "a reminder closed in the window opened something on a click");
        });

        Test("notify_the_today_list_opened_by_a_click_is_not_under_the_cards", (vm, w) =>
        {
            // five reminders on the today page: three cards and "还有 2 条"; the list a merged notification opens (R4)
            ShellScenarios.Apply(vm, "reminder-more-zh");
            Pump();
            var layer = w.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "ReminderLayer");
            var stack = w.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "ReminderStack");
            var more = w.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ReminderMore");
            Check(vm.IsTodayPage && stack.IsEffectivelyVisible && more.IsEffectivelyVisible, "the cards and 还有 N 条 are not out at first");

            // one rule with the search list (line E): the whole layer makes way, as it does for the search list
            vm.OpenReminderListCommand.Execute(null);
            Pump();
            var list = w.GetVisualDescendants().OfType<ListBox>().First(l => l.Name == "ReminderList");
            Check(list.IsEffectivelyVisible && !layer.IsVisible && !vm.ReminderLayerShown && !stack.IsEffectivelyVisible && !more.IsEffectivelyVisible,
                $"with the list open: list {list.IsEffectivelyVisible}, layer {layer.IsVisible}, cards {stack.IsEffectivelyVisible}, more {more.IsEffectivelyVisible}");
            Check(vm.DueReminders.Count == 3 && vm.DueReminders.All(c => c.IsOut), "opening the list closed or folded cards");

            vm.Today.CloseList();
            Pump();
            Check(layer.IsVisible && stack.IsEffectivelyVisible && more.IsEffectivelyVisible, "the cards did not come back when the list closed");

            // off the today page the list is not on screen, so nothing else changes there
            vm.Navigate(NavPage.Tasks);
            vm.UnfoldRemindersCommand.Execute(null);
            Pump();
            Check(stack.IsEffectivelyVisible, "off the today page the cards did not come out");
        });

        Test("notify_settings_section_has_three_choices_kept_on_click_in_both_languages", (_, _) =>
        {
            var source = new RecordingSource { HasTray = true };
            var (shell, window) = PortalShell(source);
            try
            {
                Check(shell.Settings.Sections.Any(s => s.Key == "Section.Notifications"), "提醒设置 is not listed");
                shell.OpenSettingsSection("Section.Notifications");
                Pump();
                var windows = Find<CheckBox>(window, "NotifyWindows");
                var tray = Find<CheckBox>(window, "NotifyKeepInTray");
                var leads = new[] { 5, 15, 30, 60 }.Select(m => Find<RadioButton>(window, $"NotifyLead{m}")).ToList();
                var note = Find<TextBlock>(window, "NotifyClosedNote");
                Check(windows.IsEffectivelyVisible && tray.IsEffectivelyVisible && note.IsEffectivelyVisible && leads.All(r => r.IsEffectivelyVisible),
                    "a choice or the note is not shown");
                Check(windows.IsChecked == true && tray.IsChecked == false && leads[1].IsChecked == true && leads.Count(r => r.IsChecked == true) == 1,
                    "not on, 15, off at first");
                Check(note.Text == "No reminders after the app is closed completely.", $"note '{note.Text}'");

                leads[0].IsChecked = true;
                Pump();
                Check(source.Prefs.LeadMinutes == 5 && shell.LeadIs5 && !shell.LeadIs15, $"lead kept as {source.Prefs.LeadMinutes}");
                windows.IsChecked = false;
                tray.IsChecked = true;
                Pump();
                Check(source.Prefs is { SendWindows: false, KeepInTray: true, LeadMinutes: 5 }, $"kept: {source.Prefs}");

                // a new start reads them back
                var again = new ShellViewModel(source);
                Check(!again.SendWindowsNotifications && again.KeepInTray && again.LeadIs5, "not read back at the next start");

                // 53, row 25: Tab follows the reading order (each lead is a stop, like the window layout choice in 常规)
                var focus = TopLevel.GetTopLevel(window)!.FocusManager!;
                windows.Focus(NavigationMethod.Tab);
                var order = new List<string?>();
                for (var i = 0; i < 15; i++)
                {
                    window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    Pump();
                    order.Add((focus.GetFocusedElement() as Control)?.Name);
                }

                Check(order.SequenceEqual(["NotifyLead5", "NotifyLead15", "NotifyLead30", "NotifyLead60", "NotifyCards10", "NotifyCards20", "NotifyCards30", "NotifyCards60", "NotifyCardsNever", "NotifyImportant10", "NotifyImportant20", "NotifyImportant30", "NotifyImportant60", "NotifyImportantNever", "NotifyKeepInTray"]),
                    "Tab goes " + string.Join(" → ", order));

                // 53, row 27: the language changes with the section open
                shell.SetLanguageCommand.Execute(Localizer.Chinese);
                Pump();
                Check(shell.Settings.SelectedTitle == "提醒设置" && Find<TextBlock>(window, "NotifyLeadLabel").Text == "提前多久提醒日程"
                      && (leads[3].Content as string) == "1 小时" && note.Text == "程序完全退出后不会提醒。",
                    "the section did not follow the language");
                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("notify_staying_in_the_tray_hides_on_the_cross_and_exit_closes", (_, _) =>
        {
            var source = new RecordingSource { HasTray = true, Prefs = new NotificationPrefs(KeepInTray: true) };
            var (shell, window) = PortalShell(source);
            var closed = false;
            window.Closed += (_, _) => closed = true;
            try
            {
                window.Close();
                Pump();
                Check(!closed && !window.IsVisible, "the cross did not only hide the window");
                Check(source.SystemNotices.SequenceEqual([("CogniCustos", Localizer.Get("Tray.Note"))]) && source.Prefs.TrayNoteShown,
                    "the one note about the tray did not go out, or was not kept");
                Check(!shell.WindowInFront, "a hidden window counts as in front");

                // 打开 brings it back; the cross again hides without a second note
                shell.ShowWindow();
                Pump();
                Check(window.IsVisible, "打开 did not bring the window back");
                window.Close();
                Pump();
                Check(!closed && source.SystemNotices.Count == 1, "the second cross closed the window or sent the note again");

                // 退出 with something to lose: the window comes back and asks
                shell.Sandbox.EditGuidanceCommand.Execute(null);
                shell.RequestExit();
                Pump();
                Check(!closed && window.IsVisible && shell.Dialog.IsOpen, "退出 did not ask with something to lose");
                shell.Dialog.CancelCommand.Execute(null);
                Pump();
                window.Close();
                Pump();
                Check(!closed && !window.IsVisible, "after 留下, the cross no longer hides");
                shell.Sandbox.CancelGuidanceCommand.Execute(null);
                shell.RequestExit();
                Pump();
                Check(closed, "退出 did not close the window");
            }
            finally
            {
                if (!closed) window.Close();
                Pump();
            }

            // not staying in the tray, or no tray to stay in: the cross closes as before
            foreach (var (prefs, tray) in new[] { (new NotificationPrefs(), true), (new NotificationPrefs(KeepInTray: true), false) })
            {
                var plain = new RecordingSource { HasTray = tray, Prefs = prefs };
                var (_, w) = PortalShell(plain);
                var gone = false;
                w.Closed += (_, _) => gone = true;
                w.Close();
                Pump();
                Check(gone && plain.SystemNotices.Count == 0, $"tray {prefs.KeepInTray}/{tray}: the cross did not close");
            }
        });

        Test("notify_window_says_when_it_is_not_in_front_and_comes_back", (_, _) =>
        {
            var source = new RecordingSource { HasTray = true };
            var (shell, window) = PortalShell(source);
            try
            {
                window.WindowState = WindowState.Maximized;
                Pump();
                window.WindowState = WindowState.Minimized;
                Pump();
                Check(!shell.WindowInFront, "a minimized window counts as in front");
                shell.ShowWindow();
                Pump();
                Check(window.WindowState == WindowState.Maximized && window.IsVisible, $"came back as {window.WindowState}");
                window.Hide();
                Pump();
                Check(!shell.WindowInFront, "a hidden window counts as in front");
                shell.ShowWindow();
                Pump();
                Check(window.IsVisible, "a hidden window did not come back");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("notify_a_window_that_has_closed_is_not_shown_again", (_, _) =>
        {
            // a request that comes after the window closed (a second start while the program shuts down, a late click on a
            // notification) goes nowhere: a closed window cannot be shown again, and it used to be tried
            var source = new RecordingSource { HasTray = false };
            var (shell, window) = PortalShell(source);
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            Pump();
            Check(closed, "the window did not close");

            Exception? thrown = null;
            try
            {
                shell.ShowWindow();
                Pump();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }

            Check(thrown is null, $"a request after closing threw {thrown?.GetType().Name}: {thrown?.Message}");
            Check(!window.IsVisible, "a closed window came back");
        });
    }
}

/// <summary>Design 45, 1-3: the tray the tests stand in for.</summary>
internal sealed partial class RecordingSource
{
    public bool HasTray { get; set; }

    public NotificationPrefs Prefs { get; set; } = new();

    public List<(string Title, string Text)> SystemNotices { get; } = [];

    public List<string> NotifiedKeys { get; } = [];

    public NotificationPrefs NotificationPrefs() => Prefs;

    public string? SetNotificationPrefs(NotificationPrefs prefs)
    {
        Prefs = prefs;
        return null;
    }

    public bool TrayAvailable() => HasTray;

    public bool SendSystemNotice(string title, string text)
    {
        if (!HasTray) return false;
        SystemNotices.Add((title, text));
        return true;
    }

    public string? MarkNotified(IReadOnlyCollection<string> keys, DateTime now)
    {
        NotifiedKeys.AddRange(keys);
        return null;
    }
}
