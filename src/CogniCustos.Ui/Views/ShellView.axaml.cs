using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

public sealed partial class ShellView : UserControl
{
    private ShellViewModel? _vm;

    public ShellView()
    {
        AvaloniaXamlLoader.Load(this);
        // 53 #11: the second press of a double click presses nothing but what the first press pressed (Fable 12-17 06:20)
        SecondPress.Watch(this);

        // Enter sends and Shift+Enter starts a new line (A3). The boxes accept returns, so on Enter the
        // text box itself would insert a line break; this handler runs first (tunnel) and sends instead.
        foreach (var name in new[] { "InputBox", "PanelInputBox" })
            this.FindControl<TextBox>(name)?.AddHandler(KeyDownEvent, OnAskKeyDown, RoutingStrategies.Tunnel);
        // design 07, F10: a picture pasted into either ask box, or dropped on the assistant panel or the ask pill, is attached
        // the same way as one chosen with the picture button; pasted text is pasted as before
        foreach (var name in new[] { "InputBox", "PanelInputBox" })
            this.FindControl<TextBox>(name)?.AddHandler(TextBox.PastingFromClipboardEvent, OnAskPasting, RoutingStrategies.Bubble);
        // design 40, 10.2-4: the first time the cursor enters either ask box, the local model gets ready for the first sentence
        foreach (var name in new[] { "InputBox", "PanelInputBox" })
            this.FindControl<TextBox>(name)?.AddHandler(GotFocusEvent, (_, _) => _vm?.AskBoxFocused(), RoutingStrategies.Bubble);
        foreach (var name in new[] { "AssistantPanel", "AskPill" })
            if (this.FindControl<Control>(name) is { } target)
            {
                DragDrop.SetAllowDrop(target, true);
                target.AddHandler(DragDrop.DragOverEvent, OnPictureDragOver);
                target.AddHandler(DragDrop.DropEvent, OnPictureDrop);
            }

        // design 08, U14: the dialog's message box works the same way; Enter presses the dialog's main button
        this.FindControl<TextBox>("DialogComposerBox")?.AddHandler(KeyDownEvent, OnDialogComposerKeyDown, RoutingStrategies.Tunnel);
        WireSearchBox();
        WireCanvas();
        WireTodayRoom(); // 12-10 window-size rulings
        WireReminderFold(); // 12-10 walk-through ruling
        WireDialogFolds(); // design 54

        // The VS Code XAML previewer instantiates the view without a host window,
        // so give the designer a view-model to bind against.
        if (Design.IsDesignMode) DataContext = new ShellViewModel();
    }

    private void OnAskKeyDown(object? sender, KeyEventArgs e)
    {
        // an input method still composing reports ImeProcessed, not Enter, so its Enter is left alone
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        e.Handled = true;
        if (_vm?.SubmitInputCommand is { } submit && submit.CanExecute(null)) submit.Execute(null);
    }

    private void OnDialogComposerKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        e.Handled = true;
        if (_vm?.Dialog.Buttons.FirstOrDefault(b => b.Primary)?.Command is { } send && send.CanExecute(null)) send.Execute(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_vm is not null)
        {
            _vm.Chat.CollectionChanged -= OnChatChanged;
            foreach (var message in _vm.Chat) message.PropertyChanged -= OnChatMessageChanged;
            _vm.ChatScrollRequested -= OnChatScrollRequested;
            _vm.InputFocusRequested -= OnInputFocusRequested;
        }

        var old = _vm;
        _vm = DataContext as ShellViewModel;
        if (_vm is not null)
        {
            _vm.Chat.CollectionChanged += OnChatChanged;
            foreach (var message in _vm.Chat) message.PropertyChanged += OnChatMessageChanged; // design 32, R14: there before the view
            _vm.ChatScrollRequested += OnChatScrollRequested;
            _vm.InputFocusRequested += OnInputFocusRequested;
        }

        HookReveal(old, _vm);
        base.OnDataContextChanged(e);
    }

    /// <summary>The assistant's input takes the keyboard, caret after what was started for the user.</summary>
    private void OnInputFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (this.FindControl<TextBox>("PanelInputBox") is not { } box) return;
            box.Focus();
            box.CaretIndex = box.Text?.Length ?? 0;
        }, DispatcherPriority.Background);

    // ---------- assistant panel: keep the newest message in view, a long answer from its start ----------

    private void OnChatChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        // the pending line grows when its answer arrives: follow it too
        foreach (var message in e.OldItems?.OfType<ChatMessage>() ?? []) message.PropertyChanged -= OnChatMessageChanged;
        foreach (var message in e.NewItems?.OfType<ChatMessage>() ?? [])
        {
            message.PropertyChanged -= OnChatMessageChanged; // put back by opening its conversation again
            message.PropertyChanged += OnChatMessageChanged;
        }

        // design 32, R15: earlier messages go in above; what is being looked at stays where it is
        if (e is { Action: System.Collections.Specialized.NotifyCollectionChangedAction.Add, NewItems.Count: > 0 }
            && _vm is not null && e.NewStartingIndex + e.NewItems.Count < _vm.Chat.Count)
        {
            KeepChatPlace();
            return;
        }

        ScrollChatToEnd();
    }

    private bool _keepingChatPlace;

    /// <summary>The distance to the end stays the same while lines are put in above.</summary>
    private void KeepChatPlace()
    {
        if (_keepingChatPlace || this.FindControl<ScrollViewer>("ChatScroll") is not { } scroll) return;
        _keepingChatPlace = true;
        var below = scroll.Extent.Height - scroll.Offset.Y;
        Dispatcher.UIThread.Post(() =>
        {
            _keepingChatPlace = false;
            scroll.Offset = scroll.Offset.WithY(Math.Max(0, scroll.Extent.Height - below));
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Design 32, R30: only an answer that arrives or grows is followed. A star, a note, a card's state or a translation button
    /// under an older answer does not move the conversation.
    /// </summary>
    private void OnChatMessageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ChatMessage.Text) or nameof(ChatMessage.IsPending)) || sender is not ChatMessage message) return;
        // an answer that arrives in a conversation the student has left moves nothing here
        if (_vm?.Chat.Contains(message) == true) FollowChat(message);
    }

    /// <summary>Design 32, R19, R25, R27: to the end, or this message's top to the top (or as far as the end allows).</summary>
    private void OnChatScrollRequested(ChatMessage? message)
    {
        if (message is null)
        {
            ScrollChatToEnd();
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (this.FindControl<ScrollViewer>("ChatScroll") is not { } scroll || ChatTop(message) is not { } top) return;
            scroll.Offset = scroll.Offset.WithY(Math.Clamp(top, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        }, DispatcherPriority.Background);
    }

    /// <summary>Where a message begins in what the panel scrolls.</summary>
    private double? ChatTop(ChatMessage message) =>
        this.FindControl<ScrollViewer>("ChatScroll")?.Content is Control content
        && this.FindControl<ItemsControl>("ChatList")?.ContainerFromItem(message) is { } item
            ? item.TranslatePoint(default, content)?.Y
            : null;

    private void ScrollChatToEnd() =>
        Dispatcher.UIThread.Post(() => this.FindControl<ScrollViewer>("ChatScroll")?.ScrollToEnd(),
            DispatcherPriority.Background);

    /// <summary>
    /// Follow a message that changes, such as the pending line turning into its answer. A short
    /// answer is followed to the end; one taller than the panel is shown from its first line, so
    /// the note above it and its beginning are what the student sees first. Only the newest message is followed (real window 12-23,
    /// item 28): a press on one of an older answer's buttons takes those buttons away, and the panel went back to that older answer.
    /// </summary>
    private void FollowChat(ChatMessage message) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_vm?.Chat.LastOrDefault(), message)) return;
            if (this.FindControl<ScrollViewer>("ChatScroll") is not { } scroll) return;
            var end = Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height);
            var top = message is { IsAssistant: true, IsPending: false } ? ChatTop(message) : null;
            scroll.Offset = scroll.Offset.WithY(top is { } y ? Math.Min(y, end) : end);
        }, DispatcherPriority.Background);

    /// <summary>A press on the backdrop closes the mail text; the details dialog under it stays.</summary>
    private void OnMailViewerBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.MailViewer.Close();
        e.Handled = true;
    }

    /// <summary>Design 08, 5.1: 选择图片… → the file window → the picture made ready and kept.</summary>
    private async void OnAvatarChooseClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm) return;
        vm.Avatar.IsMenuOpen = false;
        var (path, noPicker) = await AvatarPicker.PickAsync(TopLevel.GetTopLevel(this));
        if (noPicker) vm.Avatar.SayNoPicker();
        else if (path is not null) vm.Avatar.SetFromFile(path);
    }

    /// <summary>
    /// User test 12-07: a press on the dark layer around a dialog closes it, deciding nothing, as Esc does; before, a pending
    /// item's dialog had to be answered with one of its three buttons. A dialog the student is typing in stays open.
    /// </summary>
    private void OnDialogBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        // pre-push review 12-07: the second press of a double-click that opened the dialog, or a right or middle press,
        // does not close it
        e.Handled = true;
        if (e.ClickCount > 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (DataContext is ShellViewModel { Dialog: { ClosesOnBackdrop: true } dialog }) dialog.CancelCommand.Execute(null);
    }

    /// <summary>A date typed in the edit form of a pending item: "12月25日" is read; what cannot be read is said (the box puts the old date back).</summary>
    private void OnReviseDateError(object? sender, CalendarDatePickerDateValidationErrorEventArgs e)
    {
        // "12月25日", "25 Dec": read here, the box itself only knows its own format (12-23)
        if (sender is CalendarDatePicker { } box && DateWords.Read(e.Text, DateTime.Today) is { } day)
        {
            box.SelectedDate = day;
            return;
        }

        if ((sender as Control)?.DataContext is PendingEditViewModel form) form.ReportBadDate(e.Text);
    }

    /// <summary>User test 12-07: the window that says where a saved file went closes on a press outside it too.</summary>
    private void OnSavedBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.CloseSavedCommand.Execute(null);
        e.Handled = true;
    }

    private void OnMailReportBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.MailReport.Close();
        e.Handled = true;
    }

    private void OnMailFilesBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.MailFilesList.Close();
        e.Handled = true;
    }

    /// <summary>
    /// Design 55, R21: 「全部另存为…」 — Windows' own folder picker, starting in Downloads; the files shown are copied there, a name
    /// already taken getting "(2)".
    /// </summary>
    private async void OnMailFilesSaveAllClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage) return;
        try
        {
            var downloads = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads);
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = vm.MailFilesList.SaveAllTitle,
                SuggestedStartLocation = downloads,
                AllowMultiple = false,
            });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } folder) vm.MailFilesList.SaveAllTo(folder);
        }
        catch (Exception)
        {
            // the picker could not open: nothing was copied, and the list stays as it was
        }
    }

    /// <summary>Click outside the help panel or the reminder list closes it.</summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.CloseFloating();
        e.Handled = true;
    }

    /// <summary>
    /// The study page's button: pick a document and open it in the reader. Picking needs a
    /// TopLevel, which is why this one small step lives in the view and not in the view-model.
    /// </summary>
    /// <summary>Save the review sheet as a short Markdown file the user picks.</summary>
    private async void OnExportReviewClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm) return;
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanSave: true } storage) return;

        var review = vm.Study.Review;
        try
        {
            var file = await storage.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = CogniCustos.Ui.Localization.Localizer.Get("Review.Export.PickTitle"),
                SuggestedFileName = CogniCustos.Ui.Localization.Localizer.Get("Review.Export.FileName")
                                    + "_" + DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + ".md",
                DefaultExtension = "md",
                FileTypeChoices =
                [
                    new Avalonia.Platform.Storage.FilePickerFileType("Markdown") { Patterns = ["*.md"] },
                    new Avalonia.Platform.Storage.FilePickerFileType(CogniCustos.Ui.Localization.Localizer.Get("Reader.Export.Txt")) { Patterns = ["*.txt"] },
                ],
            });
            if (file is null) return;

            await using (var stream = await file.OpenWriteAsync())
            await using (var writer = new System.IO.StreamWriter(stream, new System.Text.UTF8Encoding(true)))
            {
                await writer.WriteAsync(review.BuildExport(DateTime.Today));
            }

            review.SayExported(file.Name);
        }
        catch (Exception ex)
        {
            review.SayExportFailed(CogniCustos.Ui.Localization.Localizer.Reason(ex));
        }
    }

    /// <summary>Review 12-23, item 20: the passage an answer cites, or a search found, comes into view.</summary>
    private void OnPassageLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: KnowledgePassageInfo { Highlight: true } } passage)
            Avalonia.Threading.Dispatcher.UIThread.Post(passage.BringIntoView, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void OnReadFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel vm)
            _ = DocumentPicker.OpenIntoReaderAsync(vm, TopLevel.GetTopLevel(this));
    }

    /// <summary>User test 12-07: a press on a sent picture shows it large (PictureLightbox), like the profile picture.</summary>
    private void OnQuestionPictureTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: ChatMessage message } && DataContext is ShellViewModel vm)
        {
            vm.OpenPicture(message);
            e.Handled = true;
        }
    }

    /// <summary>Design 07, R7, R24: ask whether a picture can be read now; only then open the file picker.</summary>
    private async void OnAttachImageClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm) return;
        if (!await vm.PrepareImageAsync()) return;
        var path = await ImagePicker.PickAsync(TopLevel.GetTopLevel(this));
        if (path is null) return;
        var (image, problem) = ImagePicker.Load(path);
        if (image is not null) vm.AttachImage(image);
        else vm.RefuseImage(problem!);
    }

    private static readonly string[] PictureExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif"];

    private static bool IsPictureFile(string? path) =>
        path is not null && PictureExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    private bool _pastingText;

    /// <summary>
    /// Design 07, F10: Ctrl+V with a picture (or a picture file) on the clipboard attaches it; with text, the text is pasted.
    /// The event is taken first, and the text is pasted again only when there is no picture.
    /// </summary>
    private async void OnAskPasting(object? sender, RoutedEventArgs e)
    {
        if (_pastingText || sender is not TextBox box || DataContext is not ShellViewModel vm) return;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        e.Handled = true;
        Bitmap? bitmap = null;
        string? file = null;
        try
        {
            if (await clipboard.TryGetTextAsync() is not { Length: > 0 })
            {
                bitmap = await clipboard.TryGetBitmapAsync();
                if (bitmap is null)
                    file = (await clipboard.TryGetFilesAsync())?.Select(f => f.TryGetLocalPath()).FirstOrDefault(IsPictureFile);
            }
        }
        catch (Exception)
        {
            bitmap = null;
            file = null;
        }

        if (bitmap is null && file is null)
        {
            _pastingText = true;
            try { box.Paste(); }
            finally { _pastingText = false; }
            return;
        }

        if (!await vm.PrepareImageAsync())
        {
            bitmap?.Dispose();
            return;
        }

        if (bitmap is not null)
        {
            using (bitmap) vm.AttachImage(ImagePicker.FromBitmap(bitmap, CogniCustos.Ui.Localization.Localizer.Get("Composer.Image.Pasted"), pasted: true));
            return;
        }

        var (image, problem) = ImagePicker.Load(file!);
        if (image is not null) vm.AttachImage(image);
        else vm.RefuseImage(problem!);
    }

    private static string? DroppedPicture(DragEventArgs e) =>
        e.DataTransfer.Contains(DataFormat.File)
            ? e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).FirstOrDefault(IsPictureFile)
            : null;

    private void OnPictureDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DroppedPicture(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    /// <summary>Design 07, F10: a picture file dropped on the assistant panel or the ask pill; the panel opens to show it.</summary>
    private async void OnPictureDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ShellViewModel vm || DroppedPicture(e) is not { } path) return;
        if (!await vm.PrepareImageAsync()) return;
        var (image, problem) = ImagePicker.Load(path);
        if (image is not null) vm.AttachImage(image);
        else vm.RefuseImage(problem!);
    }

    /// <summary>Design 06, F1: choose a material, then the dialog reads it and shows the preview.</summary>
    private async void OnImportClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not ShellViewModel vm) return;
        var paths = await DocumentPicker.PickMaterialsAsync(TopLevel.GetTopLevel(this));
        if (paths.Count > 0) await vm.ImportMaterialsAsync(paths);
    }
}
