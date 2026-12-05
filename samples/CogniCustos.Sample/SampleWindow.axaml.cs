using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using CogniCustos.Core;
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
        _source = new RuntimeShellDataSource(runtime, vision)
        {
            StartupNotice = AppRuntime.StartupNotices.Count == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, AppRuntime.StartupNotices),
        };

        var shell = new ShellViewModel(_source);
        DataContext = shell;
        Title = $"CogniCustos — Sample · {_source.DataRoot}";

        // today's fetch runs after the window is up (a slow page must not delay opening);
        // what it proposed shows on To confirm when it ends
        if (runtime.Poller.IsDue(DateTime.Today))
            Opened += async (_, _) => await FetchTodayAsync(runtime, shell);

        // a fixed 1280x720 window does not fit a small laptop screen; clamp it to the working area
        CogniCustos.Ui.WindowSizing.FitToScreen(this);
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
    }
}
