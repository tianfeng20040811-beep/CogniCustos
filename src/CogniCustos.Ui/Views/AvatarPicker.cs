using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.Views;

/// <summary>Design 08, A7: the file window for a profile picture. Null: cancelled, or no window could be shown.</summary>
public static class AvatarPicker
{
    public static async Task<(string? Path, bool NoPicker)> PickAsync(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage) return (null, true);
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.Get("Avatar.Pick.Title"),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Localizer.Get("Avatar.Pick.Filter"))
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif"],
                },
            ],
        });
        return (files.FirstOrDefault()?.TryGetLocalPath(), false);
    }
}
