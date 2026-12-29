using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>Design 49, 5-4: 搬到另一台电脑, and the folder picker for it and for 数据目录与更新 above it.</summary>
public partial class SettingsMove : UserControl
{
    private StorageViewModel? _storage;

    public SettingsMove() => AvaloniaXamlLoader.Load(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Listen(VisualRoot is null ? null : DataContext as ShellViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Listen(DataContext as ShellViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Listen(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Listen(ShellViewModel? shell)
    {
        var storage = shell?.Settings.Storage;
        if (ReferenceEquals(storage, _storage)) return;
        if (_storage is not null)
        {
            _storage.PickDataRootRequested -= OnPickDataRoot;
            _storage.Move.PickRequested -= OnPickPlace;
            _storage.Move.Shown -= OnShown;
        }

        _storage = storage;
        if (_storage is null) return;
        _storage.PickDataRootRequested += OnPickDataRoot;
        _storage.Move.PickRequested += OnPickPlace;
        _storage.Move.Shown += OnShown;
    }

    /// <summary>After the new lines have their size.</summary>
    private void OnShown() => Dispatcher.UIThread.Post(() => this.FindControl<Control>("MovePanel")?.BringIntoView(), DispatcherPriority.Background);

    private async void OnPickDataRoot()
    {
        if (_storage is { } storage && await PickAsync(storage.PickDataRootTitle) is { } folder) storage.DataRootText = folder;
    }

    private async void OnPickPlace()
    {
        if (_storage?.Move is { } move && await PickAsync(move.PickTitle) is { } folder) await move.ChosenAsync(folder);
    }

    /// <summary>Windows' own folder picker; null when it was closed without a choice or cannot open.</summary>
    private async Task<string?> PickAsync(string title)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } provider) return null;
        try
        {
            var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
            return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
        }
        catch (Exception)
        {
            return null; // nothing was chosen, and the page stays as it was
        }
    }
}
