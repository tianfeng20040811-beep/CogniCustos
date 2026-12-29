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

public sealed partial class MailFilesView : UserControl
{
    private MailFilesViewModel? _files;

    public MailFilesView()
    {
        AvaloniaXamlLoader.Load(this);
        AddHandler(GotFocusEvent, OnFocusArrived);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Hook(DataContext as MailFilesViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Hook(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (this.IsAttachedToVisualTree()) Hook(DataContext as MailFilesViewModel);
    }

    private void Hook(MailFilesViewModel? files)
    {
        if (ReferenceEquals(_files, files)) return;
        if (_files is not null)
        {
            _files.Reveal -= OnReveal;
            _files.RevealedLink -= OnRevealLink;
        }

        _files = files;
        if (_files is not null)
        {
            _files.Reveal += OnReveal;
            _files.RevealedLink += OnRevealLink;
        }
    }

    /// <summary>
    /// A save's line (M4), a row's question (M17, 删掉) or the row a search led to (R24) can lie below what a scrolled list shows:
    /// bring it into sight. A question gives the focus to its safe answer, so Enter never opens a file from mail in another program
    /// or deletes one (Fable 12-17 on step 4).
    /// </summary>
    private void OnReveal(MailFileRowViewModel? row) => Dispatcher.UIThread.Post(() =>
    {
        Control? target;
        if (row is null)
            target = this.FindControl<WrapPanel>("MailFilesNotice");
        else
        {
            var container = this.FindControl<ItemsControl>("MailFileRows")?.ContainerFromItem(row) as Control;
            var name = row.Asking ? "MailFileAsk" : row.AskingRemove ? "MailFileRemoveAsk" : "MailFileRowMark";
            target = container?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == name) ?? container;
        }

        target?.BringIntoView();
        if (row is { } asked && (asked.Asking || asked.AskingRemove))
            target?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name is "MailFileAskCancel" or "MailFileRemoveNo")?.Focus();
    }, DispatcherPriority.Background);

    /// <summary>
    /// R26: a link's question, as a file's (M17): in sight, the focus on 「先不开」, so Enter never opens a link from mail in the
    /// browser.
    /// </summary>
    private void OnRevealLink(MailCloudLinkRowViewModel row) => Dispatcher.UIThread.Post(() =>
    {
        var container = this.FindControl<ItemsControl>("MailCloudLinkRows")?.ContainerFromItem(row) as Control;
        var ask = container?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "MailCloudLinkAsk");
        (ask ?? container)?.BringIntoView();
        if (row.Asking) ask?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "MailCloudLinkAskCancel")?.Focus();
    }, DispatcherPriority.Background);

    /// <summary>
    /// 删掉 is chosen in the … menu, and the menu gives the focus back to its button as it closes; in a real window that came after
    /// the row's question had given it to the safe answer, so Enter opened the menu again (12-17 window pass). Given back like that,
    /// the focus goes on to the safe answer; a press or a Tab on the button is the student's own and stays there.
    /// </summary>
    private void OnFocusArrived(object? sender, FocusChangedEventArgs e)
    {
        if (e.NavigationMethod == NavigationMethod.Unspecified
            && e.Source is Button { Name: "MailFileMore", DataContext: MailFileRowViewModel row } && (row.Asking || row.AskingRemove))
            OnReveal(row);
    }

    /// <summary>
    /// R21: 「另存为…」 opens Windows' own save dialog in the Downloads folder with the name filled in; the copy is made by the
    /// row. Picking needs a TopLevel, which is why this one step lives in the view.
    /// </summary>
    private async void OnSaveAsClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not MailFileRowViewModel row) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;
        try
        {
            var downloads = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads);
            var extension = Path.GetExtension(row.Name).TrimStart('.');
            var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = row.Name,
                SuggestedStartLocation = downloads,
                DefaultExtension = extension.Length > 0 ? extension : null,
                ShowOverwritePrompt = true,
                FileTypeChoices = extension.Length > 0
                    ? [new FilePickerFileType(MailFileWords.Kind(row.File.Kind)) { Patterns = ["*." + extension] }]
                    : null,
            });
            if (file is null) return;
            if (file.TryGetLocalPath() is { } path) row.SaveTo(path);
            else row.SaveFailed();
        }
        catch (Exception)
        {
            row.SaveFailed();
        }
    }
}
