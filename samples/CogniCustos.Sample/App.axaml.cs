using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using CogniCustos.Core;
using CogniCustos.Ui;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Views;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Localizer.Attach(this);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (NotAnswering)
            {
                UseStartLanguage();
                desktop.MainWindow = MessageWindow(Localizer.Get("Startup.NotAnswering"), null);
            }
            else
            {
                desktop.MainWindow = AppRuntime.OldData() is (OldDataStep.Ask, { } oldFolder) ? AskAboutOldData(desktop, oldFolder) : OpenMain();
                LastResort.Attach(() => desktop.MainWindow?.DataContext as ShellViewModel);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static Window OpenMain()
    {
        try
        {
            return new SampleWindow();
        }
        catch (Exception ex)
        {
            // the data could not be opened: one sentence and a close button, never a silent crash (01 section 6)
            return StartupFailureWindow(ex);
        }
    }

    /// <summary>
    /// Design 50, C9: asks before the data of an earlier copy is brought over. Closing this window closes the app with
    /// nothing written, and the next start asks again.
    /// </summary>
    private static Window AskAboutOldData(IClassicDesktopStyleApplicationLifetime desktop, string oldFolder)
    {
        var language = AppRuntime.OldDataLanguage(oldFolder);
        Localizer.SetLanguage(language);
        PromptCatalog.ConfigureLanguage(language);
        var window = new OldDataWindow(oldFolder, DataHome.LastUsed(oldFolder).ToLocalTime(),
            (bringOver, progress) => Task.Run(() => { AppRuntime.Home(bringOver: bringOver, progress: progress); }));
        window.Decided += (_, _) =>
        {
            var main = OpenMain();
            desktop.MainWindow = main;
            main.Show();
            window.Close();
        };
        return window;
    }

    /// <summary>A window is open on this data but does not answer; set before the app starts (OneWindow).</summary>
    internal static bool NotAnswering { get; set; }

    /// <summary>
    /// The language of the windows below: when the data cannot be opened, the start has not come as far as setting it, and a
    /// student with an English interface read Chinese there.
    /// </summary>
    private static void UseStartLanguage()
    {
        try
        {
            Localizer.SetLanguage(AppRuntime.StartLanguage(System.IO.Path.Combine(DataHome.Resolve(), "state", "settings.json")));
        }
        catch (Exception)
        {
            // the language the app starts with
        }
    }

    /// <summary>A plain window that says why the app could not start; nothing in the data was changed.</summary>
    private static Window StartupFailureWindow(Exception ex)
    {
        var tooNew = ex as DatabaseTooNewException ?? ex.InnerException as DatabaseTooNewException;
        UseStartLanguage();
        var (sentence, backupFolder) = StartupFailure.Say(tooNew, StartupFailure.DataFolder());
        Console.Error.WriteLine("[startup] " + ex.GetType().Name);
        return MessageWindow(sentence, backupFolder);
    }

    private static Window MessageWindow(string sentence, string? backupFolder)
    {
        var window = new Window
        {
            Title = "CogniCustos",
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        window.Opened += (_, _) => OneWindow.Mine?.Attach(window, () => { });
        var close = new Button { Content = Localizer.Get("Startup.Close"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => window.Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        if (backupFolder is not null)
        {
            var open = new Button { Content = Localizer.Get("Startup.OpenBackup") };
            open.Click += (_, _) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(backupFolder) { UseShellExecute = true })?.Dispose();
                }
                catch (Exception)
                {
                    // the folder is written in the sentence above, which can be selected and copied
                }
            };
            buttons.Children.Add(open);
        }

        buttons.Children.Add(close);
        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = Localizer.Get("Startup.FailedTitle"), FontSize = 16, FontWeight = FontWeight.SemiBold },
                new SelectableTextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap },
                buttons,
            },
        };
        return window;
    }
}
