namespace CogniCustos.Contracts;

/// <summary>
/// Design 45, 1-3: the program's icon in the Windows tray, and the notifications it shows (the tray icon's own
/// balloons, which Windows 10 and 11 show as notifications in the corner; no installer, no registry). The window
/// talks to it through its data source; the Windows project implements it.
/// </summary>
public interface ISystemNotifier : IDisposable
{
    /// <summary>The icon is in the tray. Notifications need it; so does staying in the tray (R8).</summary>
    bool IconVisible { get; set; }

    /// <summary>
    /// R3: one notification; title and text are words the program wrote. False when it could not be handed to Windows
    /// (no icon, the tray thread gone). Whether Windows shows it is Windows' choice (R10: Do not disturb).
    /// </summary>
    bool Show(string title, string text);

    /// <summary>The tooltip and the two menu items (R8: open, exit), in the window's language.</summary>
    void SetTexts(string tooltip, string open, string exit);

    /// <summary>
    /// R5: the student clicked a notification. Windows does not say which one. Raised on the tray's own thread.
    /// </summary>
    event Action? NotificationClicked;

    /// <summary>The icon was clicked, or 打开 in its menu. Raised on the tray's own thread.</summary>
    event Action? OpenRequested;

    /// <summary>退出 in the icon's menu. Raised on the tray's own thread.</summary>
    event Action? ExitRequested;
}
