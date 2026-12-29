using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// The one file dialog the reader uses, shared by the drawer tile and the reader's own
/// "open another file" button. It lives in the view layer because picking a file needs a
/// TopLevel; the view-model only ever receives a path.
/// </summary>
public static class DocumentPicker
{
    /// <summary>Ask for a document, open it in the reader, and report failures on the line.</summary>
    public static async Task OpenIntoReaderAsync(ShellViewModel shell, TopLevel? top)
    {
        var path = await PickAsync(top);
        if (path is null) return;

        // the reader is a full page: the drawer and the settings page get out of its way as it appears, and only then: what the
        // student opens while the summary is still being written stays open (review 12-23, item 21)
        if (await shell.Reader.OpenAsync(path, 1, shell.ClosePanels) is { } failure) shell.Notify(failure);
    }

    /// <summary>
    /// Materials for the knowledge base (design 06, 5.3 and F8): PDF, text, Markdown, Word, PowerPoint, several at once; the
    /// preview reads the first ten and says so when there were more.
    /// </summary>
    public static async Task<IReadOnlyList<string>> PickMaterialsAsync(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage) return [];

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.Get("Import.PickTitle"),
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType(Localizer.Get("Import.FileTypes"))
                {
                    Patterns = ["*.pdf", "*.txt", "*.md", "*.doc", "*.docx", "*.ppt", "*.pptx", "*.wav", "*.mp3", "*.m4a"],
                },
            ],
        });

        return files.Select(f => f.TryGetLocalPath()).Where(p => p is not null).Select(p => p!).ToList();
    }

    public static async Task<string?> PickAsync(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage) return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.Get("Reader.PickTitle"),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Localizer.Get("Reader.FileTypes"))
                {
                    Patterns = ["*.pdf", "*.doc", "*.docx", "*.ppt", "*.pptx"],
                    MimeTypes = ["application/pdf"],
                },
            ],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
