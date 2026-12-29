using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-3 through the real data source, on a made-up data folder: the settings of 提醒设置 kept in the settings file
/// (R7) and an odd lead read as 15 (R1); the student's lead moves the Today row's reminding, with the same key (R1); what
/// went out is marked on the rows after a restart (R6); notifications go to the tray, and its icon is there only while
/// notifications or staying in the tray need it. A recording tray stands in for the Windows one.
/// </summary>
internal static partial class SelfCheck
{
    private static bool NotifyChecks(string root)
    {
        var problems = new List<string>();
        try
        {
            var home = Path.Combine(root, "notify");
            var runtime = CogniCustosRuntime.Create(home);
            var tray = new RecordingTray();
            var source = new RuntimeShellDataSource(runtime);

            // R7: the defaults, then each choice kept in the settings file
            if (source.NotificationPrefs() != new NotificationPrefs(true, 15, false, false, 10, 0)) problems.Add("defaults: " + source.NotificationPrefs());
            if (source.TrayAvailable() || source.SendSystemNotice("t", "x")) problems.Add("a tray before there is one");
            source.Tray = tray;
            if (!source.TrayAvailable() || !tray.IconVisible) problems.Add("the icon is not there with notifications on");
            if (source.SetNotificationPrefs(new NotificationPrefs(false, 5, false, false)) is { } refused) problems.Add("not kept: " + refused);
            if (tray.IconVisible) problems.Add("the icon stayed with notifications off and no tray");
            source.SetNotificationPrefs(new NotificationPrefs(false, 5, true, false));
            if (!tray.IconVisible) problems.Add("no icon while staying in the tray");
            source.SetNotificationPrefs(new NotificationPrefs(true, 5, false, true));
            var kept = SettingsStore.Load(runtime.SettingsPath);
            if (kept is not { WindowsNotifications: true, ReminderLeadMinutes: 5, KeepInTray: false, TrayNoteShown: true })
                problems.Add($"settings file: {kept.WindowsNotifications} {kept.ReminderLeadMinutes} {kept.KeepInTray} {kept.TrayNoteShown}");
            if (source.NotificationPrefs() != new NotificationPrefs(true, 5, false, true)) problems.Add("read back: " + source.NotificationPrefs());

            // user, 12-24: how long a card stays, and an important one on its own, kept beside the others; read by a new run
            foreach (var (seconds, wait) in new[] { (20, 0), (0, 20), (60, 10) })
            {
                source.SetNotificationPrefs(new NotificationPrefs(true, 5, false, true, seconds, wait));
                if (new RuntimeShellDataSource(CogniCustosRuntime.Create(home)).NotificationPrefs() != new NotificationPrefs(true, 5, false, true, seconds, wait))
                    problems.Add($"card {seconds} {wait} read back: " + source.NotificationPrefs());
            }

            SettingsStore.Update(runtime.SettingsPath, s => s with { ReminderCardSeconds = 45, ImportantCardSeconds = 45 });
            if (source.NotificationPrefs() is not { CardSeconds: 10, ImportantSeconds: 0 }) problems.Add("45 seconds read as " + source.NotificationPrefs());

            // R1: lead 5 through the real Today list; the key does not change with it
            var day = DateTime.Today.AddDays(3);
            if (source.AddCalendarEntry(day, "10:00", "11:00", "ABC123 Lecture", "https://abc-uni.webex.com/meet/xyz123") is { } notAdded)
                problems.Add("not added: " + notAdded);
            ReminderNotice? Row(DateTime now) => source.Attention(now).FirstOrDefault(r => r.Title == "ABC123 Lecture");
            if (source.AddCalendarEntry(day, "14:00", "15:00", "ABC123 Quiz 2") is { } noQuiz) problems.Add("quiz not added: " + noQuiz);
            if (source.Attention(day.AddHours(8)).FirstOrDefault(r => r.Title == "ABC123 Quiz 2") is not { Exam: true }) problems.Add("the quiz of the day is not known as one");
            if (Row(day.AddHours(8)) is not { Exam: false }) problems.Add("a lecture counts as an exam");
            if (Row(day.AddHours(9).AddMinutes(54))?.Reminding != false) problems.Add("lead 5: reminding at 09:54");
            if (Row(day.AddHours(9).AddMinutes(55)) is not { Reminding: true, Notified: false } soon) problems.Add("lead 5: not reminding at 09:55");
            else
            {
                SettingsStore.Update(runtime.SettingsPath, s => s with { ReminderLeadMinutes = 45 });
                if (Row(day.AddHours(9).AddMinutes(44))?.Reminding != false || Row(day.AddHours(9).AddMinutes(45))?.Reminding != true)
                    problems.Add("45 minutes in the file did not read as 15");
                SettingsStore.Update(runtime.SettingsPath, s => s with { ReminderLeadMinutes = 60 });
                if (Row(day.AddHours(9))?.Key != soon.Key) problems.Add("the key changed with the lead");

                // R6: marked, and still marked for a new run of the program on the same folder
                if (source.MarkNotified([soon.Key], day.AddHours(9).AddMinutes(55)) is { } markRefused) problems.Add("not marked: " + markRefused);
                var restarted = new RuntimeShellDataSource(CogniCustosRuntime.Create(home));
                if (restarted.Attention(day.AddHours(9).AddMinutes(56)).FirstOrDefault(r => r.Key == soon.Key) is not { Notified: true })
                    problems.Add("after a restart the row does not say it went out");
                if (restarted.Attention(day.AddHours(9).AddMinutes(56)).Any(r => r.Key != soon.Key && r.Notified)) problems.Add("another row says it went out");
            }

            // the tray gets the words as they are; whether to send at all is the window's decision (R2)
            if (!source.SendSystemNotice("日程马上开始", "ABC123 Lecture") || tray.Shown.LastOrDefault() != ("日程马上开始", "ABC123 Lecture"))
                problems.Add("the tray did not get the notification");
            source.Tray = null;
            if (source.TrayAvailable() || source.SendSystemNotice("t", "x")) problems.Add("a tray after it was taken away");
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }

        foreach (var p in problems) Console.WriteLine("  notify problem: " + p);
        Console.WriteLine($"notify   : settings kept, lead 5/15/30/60 on the Today rows, sent kept after a restart, tray icon follows, ok {problems.Count == 0}");
        return problems.Count == 0;
    }

    /// <summary>Stands in for the Windows tray: records what would be shown.</summary>
    private sealed class RecordingTray : ISystemNotifier
    {
        public List<(string Title, string Text)> Shown { get; } = [];

        public bool IconVisible { get; set; }

        public bool Show(string title, string text)
        {
            if (!IconVisible) return false;
            Shown.Add((title, text));
            return true;
        }

        public void SetTexts(string tooltip, string open, string exit)
        {
        }

        public event Action? NotificationClicked
        {
            add { }
            remove { }
        }

        public event Action? OpenRequested
        {
            add { }
            remove { }
        }

        public event Action? ExitRequested
        {
            add { }
            remove { }
        }

        public void Dispose()
        {
        }
    }
}
