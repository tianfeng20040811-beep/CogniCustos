using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

public sealed partial class SettingsPage : UserControl
{
    private SettingsViewModel? _settings;

    public SettingsPage()
    {
        AvaloniaXamlLoader.Load(this);
        DataContextChanged += (_, _) => Attach((DataContext as ShellViewModel)?.Settings);
    }

    private void Attach(SettingsViewModel? settings)
    {
        if (ReferenceEquals(settings, _settings)) return;
        if (_settings is not null)
        {
            _settings.PortalLogRequested -= OnPortalLogRequested;
            _settings.Model.ScrollRequested -= OnModelScrollRequested;
        }
        _settings = settings;
        if (_settings is not null)
        {
            _settings.PortalLogRequested += OnPortalLogRequested;
            _settings.Model.ScrollRequested += OnModelScrollRequested;
        }
    }

    /// <summary>"添加自定义模型与服务" brings the roles table into view; "配置云端…" the cloud form (design 04, 5.2).</summary>
    private void OnModelScrollRequested(string target) => Dispatcher.UIThread.Post(() =>
    {
        var control = this.FindControl<Control>(target == "cloud" ? "ModelCloudHeader" : "ModelRolesTable");
        control?.BringIntoView();
    });

    /// <summary>
    /// "查看读取记录 ›" on the portal card: the privacy section is selected by then; once it is laid out,
    /// its portal record (below the outbound record) is scrolled to the top of the section.
    /// </summary>
    private void OnPortalLogRequested() => Dispatcher.UIThread.Post(ScrollToPortalLog);

    private void ScrollToPortalLog()
    {
        var scroll = this.FindControl<ScrollViewer>("PrivacySection");
        var block = this.FindControl<Control>("PortalAccessBlock");
        if (scroll is not { IsEffectivelyVisible: true } || block is null || scroll.Content is not Visual content) return;

        scroll.UpdateLayout();
        if (block.TranslatePoint(new Point(0, 0), content) is not { } at) return;
        var last = Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
        scroll.Offset = new Vector(scroll.Offset.X, Math.Clamp(at.Y, 0, last));
    }

    private static ModelField? FieldOf(object? sender) => (sender as Control)?.DataContext as ModelField;

    /// <summary>Double-clicking a value row starts editing it and focuses the box.</summary>
    private void OnFieldDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (FieldOf(sender) is not { } field) return;

        field.BeginEdit();
        Dispatcher.UIThread.Post(() =>
        {
            if (sender is Control control)
            {
                foreach (var box in control.GetVisualDescendants().OfType<TextBox>())
                {
                    box.Focus();
                    box.CaretIndex = box.Text?.Length ?? 0;
                }
            }
        });
        e.Handled = true;
    }

    private void OnFieldKeyDown(object? sender, KeyEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ModelField field) return;

        if (e.Key == Key.Enter)
        {
            field.Commit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            field.Cancel();
            e.Handled = true;
        }
    }

    private void OnFieldLostFocus(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ModelField field) field.Commit();
    }
}
