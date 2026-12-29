using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 45, 1-3: a new reminder also goes out as a Windows notification when the window is not in front (R2–R5); the
/// settings of 提醒设置 (R7); staying in the tray (R8). When a reminder comes is the cards' own rule (ReminderRules, same
/// key); this part only decides whether a new card also goes out, and what a click on it opens.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>R4: more than this many new reminders at the same moment go out as one notification.</summary>
    public const int NotifyAtOnce = 3;

    private bool _windowInFront = true;

    /// <summary>The keys due at the last check; null before the first one (the window opens with those cards on it).</summary>
    private HashSet<string>? _dueBefore;

    /// <summary>R5: the reminders that went out one by one this run.</summary>
    private readonly List<ReminderNotice> _sentAlone = [];

    /// <summary>R4: the keys that went out together as "N reminders".</summary>
    private readonly HashSet<string> _sentTogether = new(StringComparer.Ordinal);

    private NotificationPrefs? _notifyPrefs;

    /// <summary>
    /// R2: the window is shown, not minimized, and the foreground window; set by the window (WindowFront). Until a window
    /// says otherwise it counts as in front, so nothing goes out before the window is up.
    /// </summary>
    public bool WindowInFront
    {
        get => _windowInFront;
        set
        {
            if (Set(ref _windowInFront, value) && value) _mailNoticeSent = false; // design 48, 4-6 a: the student is here and sees the cards
        }
    }

    /// <summary>The window should come back to the front: shown, restored and activated (R5, R8, R9).</summary>
    public event Action? FrontRequested;

    /// <summary>R8: 退出 in the tray menu; the window closes for real and asks first when something would be lost.</summary>
    public event Action? ExitRequested;

    /// <summary>R8: the tray's 打开, or a second start of the program (R9).</summary>
    public void ShowWindow() => FrontRequested?.Invoke();

    /// <summary>R8: the tray's 退出.</summary>
    public void RequestExit()
    {
        FrontRequested?.Invoke();
        ExitRequested?.Invoke();
    }

    /// <summary>R7: the settings as last kept.</summary>
    public NotificationPrefs NotifyPrefs => _notifyPrefs ??= ReadNotifyPrefs();

    /// <summary>R8: the cross only hides the window: the student chose to stay in the tray, and there is a tray to stay in.</summary>
    public bool HideOnClose => NotifyPrefs.KeepInTray && TrayAvailable();

    /// <summary>R7: 窗口不在前面时发 Windows 通知.</summary>
    public bool SendWindowsNotifications
    {
        get => NotifyPrefs.SendWindows;
        set
        {
            if (value == NotifyPrefs.SendWindows) return;
            KeepNotifyPrefs(NotifyPrefs with { SendWindows = value });
            OnPropertyChanged();
        }
    }

    /// <summary>R7, R8: 关掉窗口后留在托盘，继续提醒.</summary>
    public bool KeepInTray
    {
        get => NotifyPrefs.KeepInTray;
        set
        {
            if (value == NotifyPrefs.KeepInTray) return;
            KeepNotifyPrefs(NotifyPrefs with { KeepInTray = value });
            OnPropertyChanged();
            OnPropertyChanged(nameof(HideOnClose));
        }
    }

    /// <summary>R1, R7: 提前多久提醒日程, one radio button each.</summary>
    public bool LeadIs5
    {
        get => NotifyPrefs.LeadMinutes == 5;
        set { if (value) SetLead(5); }
    }

    public bool LeadIs15
    {
        get => NotifyPrefs.LeadMinutes == 15;
        set { if (value) SetLead(15); }
    }

    public bool LeadIs30
    {
        get => NotifyPrefs.LeadMinutes == 30;
        set { if (value) SetLead(30); }
    }

    public bool LeadIs60
    {
        get => NotifyPrefs.LeadMinutes == 60;
        set { if (value) SetLead(60); }
    }

    /// <summary>R1: the cards follow at once (a longer lead brings in what now falls inside it).</summary>
    private void SetLead(int minutes)
    {
        minutes = NotificationPrefs.Lead(minutes);
        if (NotifyPrefs.LeadMinutes == minutes) return;
        KeepNotifyPrefs(NotifyPrefs with { LeadMinutes = minutes });
        OnPropertyChanged(nameof(LeadIs5));
        OnPropertyChanged(nameof(LeadIs15));
        OnPropertyChanged(nameof(LeadIs30));
        OnPropertyChanged(nameof(LeadIs60));
        CheckReminders(_clock());
    }

    /// <summary>User, 12-24: 提醒卡片多久自己收起, one radio button each; the last is never.</summary>
    public bool CardsFoldIn10
    {
        get => NotifyPrefs.CardSeconds == 10;
        set { if (value) SetCardSeconds(false, 10); }
    }

    public bool CardsFoldIn20
    {
        get => NotifyPrefs.CardSeconds == 20;
        set { if (value) SetCardSeconds(false, 20); }
    }

    public bool CardsFoldIn30
    {
        get => NotifyPrefs.CardSeconds == 30;
        set { if (value) SetCardSeconds(false, 30); }
    }

    public bool CardsFoldIn60
    {
        get => NotifyPrefs.CardSeconds == 60;
        set { if (value) SetCardSeconds(false, 60); }
    }

    public bool CardsNeverFold
    {
        get => NotifyPrefs.CardSeconds == 0;
        set { if (value) SetCardSeconds(false, 0); }
    }

    /// <summary>User, 12-24: under it, 重要的提醒 with the same choices, kept on its own; at first the last one.</summary>
    public bool ImportantFoldIn10
    {
        get => NotifyPrefs.ImportantSeconds == 10;
        set { if (value) SetCardSeconds(true, 10); }
    }

    public bool ImportantFoldIn20
    {
        get => NotifyPrefs.ImportantSeconds == 20;
        set { if (value) SetCardSeconds(true, 20); }
    }

    public bool ImportantFoldIn30
    {
        get => NotifyPrefs.ImportantSeconds == 30;
        set { if (value) SetCardSeconds(true, 30); }
    }

    public bool ImportantFoldIn60
    {
        get => NotifyPrefs.ImportantSeconds == 60;
        set { if (value) SetCardSeconds(true, 60); }
    }

    public bool ImportantNeverFold
    {
        get => NotifyPrefs.ImportantSeconds == 0;
        set { if (value) SetCardSeconds(true, 0); }
    }

    /// <summary>The cards of that kind that are out follow at once: the new time starts now, or none runs any more.</summary>
    private void SetCardSeconds(bool important, int seconds)
    {
        if (SecondsOf(important) == seconds) return;
        KeepNotifyPrefs(important ? NotifyPrefs with { ImportantSeconds = seconds } : NotifyPrefs with { CardSeconds = seconds });
        foreach (var name in important
                     ? new[] { nameof(ImportantFoldIn10), nameof(ImportantFoldIn20), nameof(ImportantFoldIn30), nameof(ImportantFoldIn60), nameof(ImportantNeverFold) }
                     : [ nameof(CardsFoldIn10), nameof(CardsFoldIn20), nameof(CardsFoldIn30), nameof(CardsFoldIn60), nameof(CardsNeverFold) ])
            OnPropertyChanged(name);
        TimeFold(important);
        RaiseFold();
    }

    private NotificationPrefs ReadNotifyPrefs()
    {
        try
        {
            var kept = _source.NotificationPrefs();
            return kept with { LeadMinutes = NotificationPrefs.Lead(kept.LeadMinutes), CardSeconds = NotificationPrefs.Card(kept.CardSeconds),
                ImportantSeconds = NotificationPrefs.Card(kept.ImportantSeconds, important: true) };
        }
        catch
        {
            return new NotificationPrefs();
        }
    }

    /// <summary>Kept for the next start; a setting that cannot be kept still holds for this run (like the pin).</summary>
    private void KeepNotifyPrefs(NotificationPrefs prefs)
    {
        _notifyPrefs = prefs;
        try
        {
            _source.SetNotificationPrefs(prefs);
        }
        catch
        {
            // the run keeps it
        }
    }

    private bool TrayAvailable()
    {
        try
        {
            return _source.TrayAvailable();
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// R2–R4, R6: called by <see cref="CheckReminders"/> with what is due now. A reminder that was not due at the last
    /// check is new; it goes out when the window is not in front, it has not gone out before (R6, also before a restart),
    /// and the student did not turn notifications off. More than <see cref="NotifyAtOnce"/> new ones go out as one.
    /// </summary>
    private void NotifyNewReminders(IReadOnlyList<ReminderNotice> due, DateTime now)
    {
        var before = _dueBefore;
        _dueBefore = due.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        if (before is null) return;

        var fresh = due.Where(n => !before.Contains(n.Key) && !n.Notified).ToList();
        if (fresh.Count == 0 || _windowInFront || !NotifyPrefs.SendWindows || !TrayAvailable()) return;

        var sent = new List<string>();
        if (fresh.Count > NotifyAtOnce)
        {
            var title = string.Format(Localizer.Get("Notify.Many"), fresh.Count);
            var text = string.Join(Environment.NewLine, fresh.Select(n => n.Title));
            if (Send(title, text))
            {
                sent.AddRange(fresh.Select(n => n.Key));
                _sentTogether.UnionWith(sent);
            }
        }
        else
        {
            foreach (var notice in fresh)
            {
                var text = notice.Title + Environment.NewLine + WhenText.Standalone(notice, now.Date);
                if (!Send(Localizer.Get(ReminderCard.HeadingKey(notice)), text)) continue;
                sent.Add(notice.Key);
                _sentAlone.Add(notice);
            }
        }

        if (sent.Count == 0) return;
        try
        {
            _source.MarkNotified(sent, now);
        }
        catch
        {
            // this run still knows; a restart may send it once more
        }
    }

    private bool Send(string title, string text)
    {
        try
        {
            return _source.SendSystemNotice(title, text);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// R5: a notification was clicked. The window comes back. Windows does not say which notification it was: when one
    /// reminder that went out is still due, it opens (as 去日历 on its card does); when more are, or ones that went out
    /// together, the reminder list on the Today page opens; when none is, the window only comes back.
    /// </summary>
    public void SystemNoticeClicked()
    {
        var mail = _mailNoticeSent; // design 48, 4-6 a
        _mailNoticeSent = false;
        FrontRequested?.Invoke();
        var due = _dueBefore ?? [];
        _sentAlone.RemoveAll(n => !due.Contains(n.Key));
        _sentTogether.RemoveWhere(k => !due.Contains(k));

        if (_sentTogether.Count == 0 && _sentAlone.Count == 1)
        {
            var notice = _sentAlone[0];
            _sentAlone.Clear();
            if (DueReminders.FirstOrDefault(c => c.Key == notice.Key) is { } card) OpenReminder(card);
            else OpenItem(notice);
            return;
        }

        if (_sentTogether.Count > 0 || _sentAlone.Count > 1) OpenReminderListCommand.Execute(null);
        else if (mail) Navigate(NavPage.Inbox); // it was about new mail
    }

    /// <summary>R8: the cross hid the window. The first time ever, one note says where the program went.</summary>
    public void HiddenToTray()
    {
        WindowInFront = false;
        if (NotifyPrefs.TrayNoteShown) return;
        if (Send("CogniCustos", Localizer.Get("Tray.Note"))) KeepNotifyPrefs(NotifyPrefs with { TrayNoteShown = true });
    }
}
