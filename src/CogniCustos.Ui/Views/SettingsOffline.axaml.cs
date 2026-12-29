using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 45, 1-7 C: Settings › 离线与网络. The shell opens the section a link points at; the page brings the portal's 每天读一次
/// into view, with the keyboard on it (the model links scroll through 模型配置's own request).
/// </summary>
public partial class SettingsOffline : UserControl
{
    private OfflineViewModel? _offline;
    private bool _attached;

    public SettingsOffline() => AvaloniaXamlLoader.Load(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook((DataContext as ShellViewModel)?.Settings.Offline);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // the view model outlives a closed window: let go of it (50 C15)
        _attached = false;
        Hook(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_attached) Hook((DataContext as ShellViewModel)?.Settings.Offline);
    }

    private void Hook(OfflineViewModel? next)
    {
        if (ReferenceEquals(_offline, next)) return;
        if (_offline is not null) _offline.GoRequested -= OnGo;
        _offline = next;
        if (_offline is not null) _offline.GoRequested += OnGo;
    }

    /// <summary>The shell has selected 学校门户 by now; once it is laid out, 每天读一次 is scrolled to and takes the keyboard.</summary>
    private void OnGo(NetworkPlace place)
    {
        if (place != NetworkPlace.Portal) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (this.FindAncestorOfType<SettingsPage>()?.FindControl<CheckBox>("PortalDaily") is not { } daily) return;
            daily.UpdateLayout();
            daily.BringIntoView();
            daily.Focus();
        });
    }
}
