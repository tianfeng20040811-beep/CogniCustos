using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 45, 1-7 B: Settings › 程序详情. The page does what a view model cannot: the clipboard, and bringing 检查这台电脑 into
/// view, with the keyboard on it, once the link has opened 通用.
/// </summary>
public partial class SettingsSoftware : UserControl
{
    private SoftwareViewModel? _software;
    private bool _attached;

    public SettingsSoftware() => AvaloniaXamlLoader.Load(this);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook((DataContext as ShellViewModel)?.Settings.Software);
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
        if (_attached) Hook((DataContext as ShellViewModel)?.Settings.Software);
    }

    private void Hook(SoftwareViewModel? next)
    {
        if (ReferenceEquals(_software, next)) return;
        if (_software is not null)
        {
            _software.CopyRequested -= OnCopy;
            _software.ComputerCheckRequested -= OnComputerCheck;
        }

        _software = next;
        if (_software is not null)
        {
            _software.CopyRequested += OnCopy;
            _software.ComputerCheckRequested += OnComputerCheck;
        }
    }

    /// <summary>The facts go on the clipboard and one line says so.</summary>
    private async void OnCopy(string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
            (DataContext as ShellViewModel)?.SaySoftwareCopied();
        }
        catch (Exception)
        {
            // a busy clipboard: nothing is said, the button can be pressed again
        }
    }

    /// <summary>The shell has selected 通用 by now; once it is laid out, its 检查这台电脑 is scrolled to and takes the keyboard.</summary>
    private void OnComputerCheck() => Dispatcher.UIThread.Post(() =>
    {
        if (this.FindAncestorOfType<SettingsPage>()?.FindControl<Button>("EnvCheckRun") is not { } run) return;
        run.UpdateLayout();
        run.BringIntoView();
        run.Focus();
    });
}
