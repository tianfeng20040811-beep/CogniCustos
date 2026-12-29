using System.Drawing;
using System.Windows.Forms;
using CogniCustos.Contracts;

namespace CogniCustos.Portal.Windows;

/// <summary>
/// Design 45, 1-3: the program's tray icon, its menu (打开, 退出) and its balloons, which Windows 10 and 11 show as
/// notifications in the corner. It runs on its own thread with its own message loop, as the sign-in window does, so the
/// main window and the tray never wait for each other. Every event is raised on that thread; the caller moves it to its
/// own. Nothing is installed and nothing is written to the registry.
/// </summary>
public sealed class TrayNotifier : ISystemNotifier
{
    /// <summary>How long a balloon asks to stay; Windows decides in the end.</summary>
    private const int BalloonMilliseconds = 10_000;

    /// <summary>What the shell keeps of a balloon's title and text (64 and 256 characters with the end mark).</summary>
    private const int TitleLimit = 63, TextLimit = 255;

    private readonly ManualResetEventSlim _ready = new();
    private Thread? _thread;
    private Control? _invoker;
    private NotifyIcon? _icon;
    private ToolStripMenuItem? _open, _exit;
    private volatile bool _visible;
    private volatile bool _closed;

    private TrayNotifier()
    {
    }

    public event Action? NotificationClicked;

    public event Action? OpenRequested;

    public event Action? ExitRequested;

    /// <summary>
    /// Starts the tray thread with the program's own icon; null when it could not start (no Windows shell, say), in which
    /// case the program simply has no tray and no notifications. The icon is not shown until <see cref="IconVisible"/>.
    /// </summary>
    public static TrayNotifier? TryStart(string tooltip, string open, string exit)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var tray = new TrayNotifier();
        var thread = new Thread(() => tray.Run(tooltip, open, exit))
        {
            IsBackground = true,
            Name = "tray",
        };
        tray._thread = thread;
        try
        {
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (tray._ready.Wait(TimeSpan.FromSeconds(5)) && tray._invoker is not null && !tray._closed) return tray;
        }
        catch (Exception)
        {
            // no thread, no tray
        }

        tray.Dispose();
        return null;
    }

    public bool IconVisible
    {
        get => _visible;
        set
        {
            _visible = value;
            OnTray(() =>
            {
                if (_icon is not null) _icon.Visible = value;
            });
        }
    }

    public bool Show(string title, string text)
    {
        if (_closed || !_visible || string.IsNullOrWhiteSpace(text)) return false;
        var shown = false;
        try
        {
            _invoker?.Invoke(() =>
            {
                if (_icon is null || !_icon.Visible) return;
                _icon.ShowBalloonTip(BalloonMilliseconds, Cut(title, TitleLimit), Cut(text, TextLimit), ToolTipIcon.None);
                shown = true;
            });
        }
        catch (Exception)
        {
            // the tray thread is gone (the program is closing): nothing was handed to Windows
            return false;
        }

        return shown;
    }

    public void SetTexts(string tooltip, string open, string exit) => OnTray(() =>
    {
        if (_icon is not null) _icon.Text = Cut(tooltip, 127);
        if (_open is not null) _open.Text = open;
        if (_exit is not null) _exit.Text = exit;
    });

    public void Dispose()
    {
        if (_closed) return;
        _closed = true;
        var invoker = _invoker;
        if (invoker is null || !invoker.IsHandleCreated) return;
        try
        {
            invoker.BeginInvoke(() =>
            {
                if (_icon is not null) _icon.Visible = false;
                Application.ExitThread();
            });
        }
        catch (Exception)
        {
            // the thread already ended
            return;
        }

        // wait a moment for the icon to go, or it stays in the corner until the mouse passes over it
        if (_thread is { } thread && thread != Thread.CurrentThread) thread.Join(TimeSpan.FromSeconds(1));
    }

    private void Run(string tooltip, string open, string exit)
    {
        ContextMenuStrip? menu = null;
        try
        {
            _invoker = new Control();
            _invoker.CreateControl();
            _ = _invoker.Handle;

            _open = new ToolStripMenuItem(open);
            _exit = new ToolStripMenuItem(exit);
            _open.Click += (_, _) => OpenRequested?.Invoke();
            _exit.Click += (_, _) => ExitRequested?.Invoke();
            menu = new ContextMenuStrip();
            menu.Items.Add(_open);
            menu.Items.Add(_exit);

            _icon = new NotifyIcon
            {
                Icon = ProgramIcon(),
                Text = Cut(tooltip, 127),
                ContextMenuStrip = menu,
                Visible = _visible,
            };
            _icon.BalloonTipClicked += (_, _) => NotificationClicked?.Invoke();
            _icon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
            };

            _ready.Set();
            Application.Run();
        }
        catch (Exception)
        {
            _closed = true;
        }
        finally
        {
            _ready.Set();
            if (_icon is not null)
            {
                _icon.Visible = false;
                _icon.Dispose();
            }

            menu?.Dispose();
            _invoker?.Dispose();
        }
    }

    private void OnTray(Action action)
    {
        var invoker = _invoker;
        if (_closed || invoker is null || !invoker.IsHandleCreated) return;
        try
        {
            invoker.BeginInvoke(action);
        }
        catch (Exception)
        {
            // the thread is ending
        }
    }

    /// <summary>The icon the program file carries; Windows' plain application icon when it has none.</summary>
    private static Icon ProgramIcon()
    {
        try
        {
            if (Environment.ProcessPath is { } path && Icon.ExtractAssociatedIcon(path) is { } icon) return icon;
        }
        catch (Exception)
        {
            // fall back below
        }

        return SystemIcons.Application;
    }

    private static string Cut(string text, int limit)
    {
        text = (text ?? string.Empty).Trim();
        return text.Length <= limit ? text : text[..(limit - 1)].TrimEnd() + "…";
    }
}
