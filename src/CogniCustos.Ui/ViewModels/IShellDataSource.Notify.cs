namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-3: the settings of 提醒设置 (R7), and the one note the tray gives (R8).</summary>
/// <param name="SendWindows">R7: send a Windows notification when a new reminder comes and the window is not in front.</param>
/// <param name="LeadMinutes">R1: how many minutes before a calendar entry its reminder starts: 5, 15, 30 or 60.</param>
/// <param name="KeepInTray">R8: closing the window leaves the program in the tray, still reminding.</param>
/// <param name="TrayNoteShown">R8: the note "still running in the tray" was sent once and is not sent again.</param>
/// <param name="CardSeconds">User, 12-24: a reminder card folds by itself after this many seconds: 10, 20, 30, 60, or 0 for never.</param>
/// <param name="ImportantSeconds">User, 12-24: the same for an important reminder (<see cref="ReminderNotice.IsImportant"/>); at first it waits for the student.</param>
public sealed record NotificationPrefs(bool SendWindows = true, int LeadMinutes = 15, bool KeepInTray = false, bool TrayNoteShown = false,
    int CardSeconds = 10, int ImportantSeconds = 0)
{
    /// <summary>The times offered, in seconds; 0 is never.</summary>
    public static readonly IReadOnlyList<int> CardChoices = [10, 20, 30, 60, 0];

    /// <summary>A time that is not one of <see cref="CardChoices"/> reads as 10, for an important reminder as never.</summary>
    public static int Card(int seconds, bool important = false) => CardChoices.Contains(seconds) ? seconds : important ? 0 : 10;

    /// <summary>R1: the leads offered, in minutes.</summary>
    public static readonly IReadOnlyList<int> LeadChoices = [5, 15, 30, 60];

    /// <summary>R1: a lead that is not one of <see cref="LeadChoices"/> reads as 15.</summary>
    public static int Lead(int minutes) => LeadChoices.Contains(minutes) ? minutes : 15;
}

/// <summary>
/// Design 45, 1-3: Windows notifications and the tray, reached through the data source like everything else outside the
/// window (the window project references neither Core nor Contracts). Every member has a default, so sources without a tray
/// (the sample's made-up data, the tests) keep working: they send nothing and say so.
/// </summary>
public partial interface IShellDataSource
{
    /// <summary>R7: the settings as kept; defaults when nothing is kept yet.</summary>
    NotificationPrefs NotificationPrefs() => new();

    /// <summary>Keep the settings for the next start. Null on success; failing to keep them never breaks the window.</summary>
    string? SetNotificationPrefs(NotificationPrefs prefs) => null;

    /// <summary>The program has a tray icon to notify from and to stay in (R8). False: no notifications, and the cross closes.</summary>
    bool TrayAvailable() => false;

    /// <summary>
    /// R3: one Windows notification with words the program wrote. True when it was handed to Windows; whether Windows shows it
    /// is Windows' choice (R10).
    /// </summary>
    bool SendSystemNotice(string title, string text) => false;

    /// <summary>R6: these reminders went out as a notification; a restart does not send them again. Null on success.</summary>
    string? MarkNotified(IReadOnlyCollection<string> keys, DateTime now) => null;
}
