using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CogniCustos.Core;
using CogniCustos.Portal.Windows;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

public sealed partial class SampleWindow : Window
{
    private readonly RuntimeShellDataSource _source;

    public SampleWindow()
    {
        AvaloniaXamlLoader.Load(this);

        var root = AppRuntime.Home();

        // one assembly point, shared with the CLI checks and --model-status
        var (runtime, vision) = AppRuntime.Build(root);
        // design 49, 5-4 R8: this computer's mark in the data folder, until the window closes
        var use = DataFolderUse.Open(runtime.Root, runtime.ConfigRoot);
        if (use is { OpenElsewhere: true }) AppRuntime.StartupNotices.Add(DataFolderUse.Warning());
        Closed += (_, _) => use?.Dispose();
        _source = new RuntimeShellDataSource(runtime, vision)
        {
            StartupNotice = AppRuntime.StartupNotices.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, AppRuntime.StartupNotices),
        };

        _source.UseConversations(); // design 32, R3: only the window saves conversations
        var shell = new ShellViewModel(_source);
        DataContext = shell;
        // design 08, U8: no "Sample" and no folder path in the title bar (the data folder is shown in Settings, Privacy)
        Title = "CogniCustos";
        StartTray(shell);

        // a second start on the same data shows this window instead of opening another
        Opened += (_, _) => OneWindow.Mine?.Attach(this, () =>
        {
            shell.ShowWindow(); // out of the tray too (design 45, 1-3 R9)
            shell.ShowNotice(CogniCustos.Ui.Localization.Localizer.Get("Startup.AlreadyOpen"));
        });

        // today's fetch runs after the window is up (a slow page must not delay opening);
        // what it proposed shows on To confirm when it ends
        if (runtime.Poller.IsDue(DateTime.Today))
            Opened += async (_, _) => await FetchTodayAsync(runtime, shell);

        // design 05, K13/F16: 2 seconds after the window is up, load the local model in the background (not awaited)
        runtime.WarmUpAllowed = true;
        Opened += (_, _) => _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            await runtime.WarmUpScreeningAsync().ConfigureAwait(false);
        });

        // a fixed 1280x720 window does not fit a small laptop screen; clamp it to the working area
        CogniCustos.Ui.WindowSizing.FitToScreen(this);
    }

    /// <summary>
    /// Escape closes the top-most layer (design 08, U7), the same order as the sandbox window. Handled at the window on
    /// purpose: right after launch nothing has focus, so a key handler on the view would never see the key.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is ShellViewModel vm)
        {
            vm.CloseTopmost();
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    /// <summary>
    /// Design 45, 1-3: the tray icon and its notifications run on their own thread; what happens there reaches the shell on
    /// the window's thread. A second start of the program (R9) brings this window forward the same way.
    /// </summary>
    private void StartTray(ShellViewModel shell)
    {
        var tray = TrayNotifier.TryStart("CogniCustos", Localizer.Get("Tray.Open"), Localizer.Get("Tray.Exit"));
        if (tray is not null)
        {
            tray.NotificationClicked += () => Dispatcher.UIThread.Post(shell.SystemNoticeClicked);
            tray.OpenRequested += () => Dispatcher.UIThread.Post(shell.ShowWindow);
            tray.ExitRequested += () => Dispatcher.UIThread.Post(shell.RequestExit);
            EventHandler retext = (_, _) => tray.SetTexts("CogniCustos", Localizer.Get("Tray.Open"), Localizer.Get("Tray.Exit"));
            Localizer.LanguageChanged += retext;
            Closed += (_, _) =>
            {
                Localizer.LanguageChanged -= retext;
                _source.Tray = null;
                tray.Dispose();
            };
        }

        _source.Tray = tray;
    }

    private static async Task FetchTodayAsync(CogniCustosRuntime runtime, ShellViewModel shell)
    {
        try
        {
            // the same one place as 检查邮件: a press while it runs says "reading" (design 11, R5)
            await Task.Run(() => runtime.RunDailyFetchAsync(DateTime.Today));
        }
        catch
        {
            return; // a failing source must not stop the app
        }

        shell.ReloadBoards();
        shell.RefreshMailStatus();
        shell.StartMailDigest(); // design 28, step 7
    }
}
