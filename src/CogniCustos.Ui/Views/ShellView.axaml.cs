using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

public sealed partial class ShellView : UserControl
{
    private ShellViewModel? _vm;

    public ShellView()
    {
        AvaloniaXamlLoader.Load(this);

        // The VS Code XAML previewer instantiates the view without a host window,
        // so give the designer a view-model to bind against.
        if (Design.IsDesignMode) DataContext = new ShellViewModel();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (_vm is not null)
        {
            _vm.Chat.CollectionChanged -= OnChatChanged;
            _vm.InputFocusRequested -= OnInputFocusRequested;
        }

        _vm = DataContext as ShellViewModel;
        if (_vm is not null)
        {
            _vm.Chat.CollectionChanged += OnChatChanged;
            _vm.InputFocusRequested += OnInputFocusRequested;
        }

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

    // ---------- assistant panel: keep the newest message in view ----------

    private void OnChatChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null)
        {
            // the pending line grows when its answer arrives: follow it too
            foreach (var message in e.NewItems.OfType<ChatMessage>())
                message.PropertyChanged += (_, _) => ScrollChatToEnd();
        }

        ScrollChatToEnd();
    }

    private void ScrollChatToEnd() =>
        Dispatcher.UIThread.Post(() => this.FindControl<ScrollViewer>("ChatScroll")?.ScrollToEnd(),
            DispatcherPriority.Background);

    /// <summary>Click outside the help panel or the reminder list closes it.</summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.CloseOverlays();
        e.Handled = true;
    }

    /// <summary>A click outside the record list or the trace closes them.</summary>
    private void OnReasoningScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel vm) vm.Reasoning.Close();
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
                    new Avalonia.Platform.Storage.FilePickerFileType("Text") { Patterns = ["*.txt"] },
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
            review.SayExportFailed(ex.Message);
        }
    }

    private void OnReadFileClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel vm)
            _ = DocumentPicker.OpenIntoReaderAsync(vm, TopLevel.GetTopLevel(this));
    }
}
