using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Threading;

namespace CogniCustos.Sample;

/// <summary>What a second start found.</summary>
internal enum SecondStart
{
    /// <summary>No window is open on this data: start as usual.</summary>
    Free,

    /// <summary>The window that is open came to the front; this start has nothing more to do.</summary>
    Shown,

    /// <summary>A window is open but did not answer in time.</summary>
    Silent,
}

/// <summary>
/// Review item 14 (12-23): one window for one data folder. Two windows worked against each other: each kept its own copy of the
/// notes and wrote the whole list back, and both read the day's mail. A second start brings the first window to the front.
/// The name in Windows is made from the settings folder, so a copy on other data (COGNICUSTOS_HOME) opens beside it, and only
/// the window is held to this, never the command line switches.
/// </summary>
internal sealed class OneWindow : IDisposable
{
    private readonly EventWaitHandle _show;
    private readonly string _name;
    private RegisteredWaitHandle? _wait;

    private OneWindow(EventWaitHandle show, string name)
    {
        _show = show;
        _name = name;
    }

    /// <summary>The one this process holds; null for the command line switches.</summary>
    public static OneWindow? Mine { get; private set; }

    /// <summary>Brings the window to the front, on whatever thread; it calls the action back once that is done.</summary>
    public Action<Action>? Front { get; set; }

    public static string NameFor(string root) => @"Local\CogniCustos-"
        + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant())))[..16];

    /// <summary>
    /// The first caller of a name gets <see cref="Free"/> and <paramref name="mine"/>, which it keeps until it ends. A later one
    /// asks the first to show itself and waits for the answer; when the first ends meanwhile (it was closing), this one goes on.
    /// </summary>
    public static SecondStart Take(string name, TimeSpan patience, out OneWindow? mine)
    {
        mine = null;
        var until = DateTime.UtcNow + patience;
        while (true)
        {
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, name, out var first);
            if (first)
            {
                mine = new OneWindow(show, name);
                mine._wait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => Asked(name), null, Timeout.Infinite, executeOnlyOnce: false);
                lock (Open) Open[name] = mine;
                return SecondStart.Free;
            }

            using (show)
            using (var shown = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-shown"))
            {
                AllowSetForegroundWindow(-1); // this start has the foreground (the student just opened it) and may hand it on
                show.Set();
                if (shown.WaitOne(TimeSpan.FromMilliseconds(500))) return SecondStart.Shown;
            }

            if (DateTime.UtcNow >= until) return SecondStart.Silent;
        }
    }

    private static readonly Dictionary<string, OneWindow> Open = new(StringComparer.Ordinal);

    private static void Asked(string name)
    {
        OneWindow? asked;
        lock (Open) Open.TryGetValue(name, out asked);
        void Answer()
        {
            if (!EventWaitHandle.TryOpenExisting(name + "-shown", out var shown)) return;
            using (shown) shown.Set();
        }

        // no window yet: this start is still opening it, which is the answer
        if (asked?.Front is { } front) front(Answer);
        else Answer();
    }

    /// <summary>For the window mode, before Avalonia starts.</summary>
    public static SecondStart TakeForWindow(string root)
    {
        var got = Take(NameFor(root), TimeSpan.FromSeconds(6), out var mine);
        Mine = mine;
        return got;
    }

    /// <summary>Once the window is up: how it comes to the front, and the sentence that says why.</summary>
    public void Attach(Window window, Action say) => Front = done => Dispatcher.UIThread.Post(() =>
    {
        try
        {
            if (window.TryGetPlatformHandle() is { } handle)
            {
                if (IsIconic(handle.Handle)) ShowWindow(handle.Handle, 9); // SW_RESTORE: maximised again when it was
                SetForegroundWindow(handle.Handle);
            }

            window.Activate();
            say();
        }
        finally
        {
            done();
        }
    });

    public void Dispose()
    {
        _wait?.Unregister(null);
        lock (Open) Open.Remove(_name);
        _show.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int how);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);
}
