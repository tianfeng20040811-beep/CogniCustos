using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Sample;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Localizer.Attach(this);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                desktop.MainWindow = new SampleWindow();
            }
            catch (Exception ex)
            {
                // the data could not be opened: one sentence and a close button, never a silent crash (01 section 6)
                desktop.MainWindow = StartupFailureWindow(ex);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>A plain window that says why the app could not start; nothing in the data was changed.</summary>
    private static Window StartupFailureWindow(Exception ex)
    {
        var tooNew = ex as DatabaseTooNewException ?? ex.InnerException as DatabaseTooNewException;
        string folder;
        try
        {
            folder = DataHome.Resolve();
        }
        catch (Exception)
        {
            folder = string.Empty;
        }

        var sentence = tooNew is not null
            ? string.Format(Localizer.Get("Startup.TooNew"), tooNew.Found, tooNew.Supported)
            : string.Format(Localizer.Get("Startup.Failed"), folder);
        Console.Error.WriteLine("[startup] " + ex.GetType().Name);

        var window = new Window
        {
            Title = "CogniCustos",
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var close = new Button { Content = Localizer.Get("Startup.Close"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => window.Close();
        window.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = Localizer.Get("Startup.FailedTitle"), FontSize = 16, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = sentence, TextWrapping = TextWrapping.Wrap },
                close,
            },
        };
        return window;
    }
}
