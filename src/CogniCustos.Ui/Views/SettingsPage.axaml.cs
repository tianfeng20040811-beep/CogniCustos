using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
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
        // a folder dropped on the save-location box, or on one course's row (real portal check, 12-06)
        AddHandler(DragDrop.DragOverEvent, OnFolderDragOver);
        AddHandler(DragDrop.DropEvent, OnFolderDrop);
    }

    private static (bool Root, string? Course) DropTarget(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Control { DataContext: PortalCourseRow row } && visual is Grid) return (false, row.Course.Code);
            if (visual is Control { Name: "PortalFilesDrop" }) return (true, null);
        }

        return (false, null);
    }

    private void OnFolderDragOver(object? sender, DragEventArgs e)
    {
        var (root, course) = DropTarget(e.Source);
        if (!root && course is null) return;
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFolderDrop(object? sender, DragEventArgs e)
    {
        var (root, course) = DropTarget(e.Source);
        if ((!root && course is null) || _settings is null) return;
        var item = e.DataTransfer.TryGetFiles()?.FirstOrDefault();
        var path = item?.TryGetLocalPath();
        if (path is null) return;
        _settings.Portal.Files.Dropped(path, item is Avalonia.Platform.Storage.IStorageFolder, course);
        e.Handled = true;
    }

    /// <summary>The system's folder picker for the save location.</summary>
    private async Task<string?> PickFolderAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage) return null;
        var folders = await storage.OpenFolderPickerAsync(new Avalonia.Platform.Storage.FolderPickerOpenOptions
        {
            Title = CogniCustos.Ui.Localization.Localizer.Get("Portal.Files.Pick"),
            AllowMultiple = false,
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    private void Attach(SettingsViewModel? settings)
    {
        if (ReferenceEquals(settings, _settings)) return;
        if (_settings is not null)
        {
            _settings.PortalLogRequested -= OnPortalLogRequested;
            _settings.Model.ScrollRequested -= OnModelScrollRequested;
            _settings.EmailRetrieval.AccountsScrollRequested -= OnMailAccountsScrollRequested;
            _settings.EnvCheck.CopyRequested -= OnEnvCheckCopy;
        }
        _settings = settings;
        if (_settings is not null)
        {
            _settings.Portal.Files.PickFolder = PickFolderAsync;
            _settings.EmailRetrieval.PickFolder = PickFolderAsync; // design 28, R28
            _settings.PortalLogRequested += OnPortalLogRequested;
            _settings.Model.ScrollRequested += OnModelScrollRequested;
            _settings.EmailRetrieval.AccountsScrollRequested += OnMailAccountsScrollRequested;
            _settings.EnvCheck.CopyRequested += OnEnvCheckCopy;
        }
    }

    /// <summary>Design 24, 4.1: 复制结果 puts the lines on the clipboard and one line says so.</summary>
    private async void OnEnvCheckCopy(string text)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, text);
            (DataContext as ShellViewModel)?.SayEnvCheckCopied();
        }
        catch (Exception)
        {
            // a busy clipboard: nothing is said, the button can be pressed again
        }
    }

    /// <summary>
    /// "添加自定义模型与服务" brings the roles table into view; "配置云端…" the cloud form (design 04, 5.2); the links of 离线与网络 both
    /// (design 45, 1-7 C). The top of the target goes to the top of the section, as the portal record below does: BringIntoView left
    /// the roles table where it was once any part of it showed (it is taller than a small window), and put the cloud header at the
    /// bottom edge. Laid out first, because a link opens this section in the same step.
    /// </summary>
    private void OnModelScrollRequested(string target) => Dispatcher.UIThread.Post(() =>
    {
        var control = this.FindControl<Control>(target == "cloud" ? "ModelCloudHeader" : "ModelRolesTable");
        var scroll = this.FindControl<ScrollViewer>("ModelSectionScroll");
        if (control is null || scroll is not { IsEffectivelyVisible: true } || scroll.Content is not Visual content) return;

        scroll.UpdateLayout();
        if (control.TranslatePoint(new Point(0, 0), content) is not { } at) return;
        var last = Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
        scroll.Offset = new Vector(scroll.Offset.X, Math.Clamp(at.Y, 0, last));
    });

    /// <summary>Design 44, R14: 离线与网络's link to the mail accounts, the same way.</summary>
    private void OnMailAccountsScrollRequested() => Dispatcher.UIThread.Post(() =>
    {
        var control = this.FindControl<Control>("MailAccountsFold");
        var scroll = control?.FindAncestorOfType<ScrollViewer>();
        if (control is null || scroll is not { IsEffectivelyVisible: true } || scroll.Content is not Visual content) return;

        scroll.UpdateLayout();
        if (control.TranslatePoint(new Point(0, 0), content) is not { } at) return;
        scroll.Offset = new Vector(scroll.Offset.X, Math.Clamp(at.Y, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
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

    /// <summary>
    /// Design 14, 5.6: in the quick-action form, Esc cancels the form and stops there (it must not close the whole
    /// settings page); Enter in the name box saves.
    /// </summary>
    private void OnReaderFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel vm) return;
        if (e.Key == Key.Escape)
        {
            vm.Settings.Reader.CancelEditCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && sender is TextBox { Name: "ReaderActionName" })
        {
            vm.Settings.Reader.SaveEditCommand.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// User test 12-07: one press anywhere on a model row starts typing in it, the caret at the end; before, only a
    /// double-click did, and the pencil opened the box without putting the caret in it. A press inside the box while
    /// typing only moves the caret. On the press itself, so a quick press on the next row (counted as a second click) works too.
    /// </summary>
    private void OnFieldPressed(object? sender, PointerPressedEventArgs e)
    {
        if (FieldOf(sender) is not { } field || field.IsEditing) return;
        if (!e.GetCurrentPoint(sender as Visual).Properties.IsLeftButtonPressed) return;
        StartTyping(sender as Control, field);
        e.Handled = true;
    }

    private void OnFieldPencilClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: ModelField field } pencil) return;
        StartTyping(pencil.FindAncestorOfType<Border>(), field);
        e.Handled = true;
    }

    private static void StartTyping(Control? row, ModelField field)
    {
        field.BeginEdit();
        Dispatcher.UIThread.Post(() =>
        {
            if (row?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is not { } box) return;
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        });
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
