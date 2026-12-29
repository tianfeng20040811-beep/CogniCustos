using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-3: the settings of 提醒设置 in the settings file, the notifications through the tray icon, and the record of
/// what went out (the reminder log). The window owns the tray and hands it over in <see cref="Tray"/>.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    private ISystemNotifier? _tray;

    /// <summary>The tray icon, when the window could start one; its icon shows while it is needed (notifications, or R8).</summary>
    public ISystemNotifier? Tray
    {
        get => _tray;
        set
        {
            _tray = value;
            ShowTrayIcon(NotificationPrefs());
        }
    }

    public NotificationPrefs NotificationPrefs()
    {
        var s = SettingsStore.Load(_rt.SettingsPath);
        return new NotificationPrefs(s.WindowsNotifications ?? true, (int)ReminderRules.Lead(s.ReminderLeadMinutes).TotalMinutes,
            s.KeepInTray, s.TrayNoteShown, ReminderRules.CardSeconds(s.ReminderCardSeconds), ReminderRules.CardSeconds(s.ImportantCardSeconds, important: true));
    }

    public string? SetNotificationPrefs(NotificationPrefs prefs)
    {
        try
        {
            var lead = (int)ReminderRules.Lead(prefs.LeadMinutes).TotalMinutes;
            var card = ReminderRules.CardSeconds(prefs.CardSeconds);
            var important = ReminderRules.CardSeconds(prefs.ImportantSeconds, important: true);
            SettingsStore.Update(_rt.SettingsPath, s =>
                (s.WindowsNotifications ?? true) == prefs.SendWindows && s.ReminderLeadMinutes == lead && s.KeepInTray == prefs.KeepInTray
                && s.TrayNoteShown == prefs.TrayNoteShown && s.ReminderCardSeconds == card && s.ImportantCardSeconds == important
                    ? null
                    : s with
                    {
                        WindowsNotifications = prefs.SendWindows, ReminderLeadMinutes = lead, KeepInTray = prefs.KeepInTray,
                        TrayNoteShown = prefs.TrayNoteShown, ReminderCardSeconds = card, ImportantCardSeconds = important,
                    });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
        finally
        {
            ShowTrayIcon(prefs);
        }
    }

    public bool TrayAvailable() => _tray is not null;

    public bool SendSystemNotice(string title, string text) => _tray?.Show(title, text) ?? false;

    public string? MarkNotified(IReadOnlyCollection<string> keys, DateTime now)
    {
        try
        {
            _rt.Reminders.MarkNotified(keys, now);
            return null;
        }
        catch (Exception ex)
        {
            return ex.GetType().Name;
        }
    }

    /// <summary>The icon is there while something needs it: notifications (R2) or staying in the tray (R8).</summary>
    private void ShowTrayIcon(NotificationPrefs prefs)
    {
        if (_tray is { } tray) tray.IconVisible = prefs.SendWindows || prefs.KeepInTray;
    }
}
