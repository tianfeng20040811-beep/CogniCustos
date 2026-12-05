using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Choosing and preparing a picture for the assistant (design 07, R2): at most 20 MB, the long side scaled to 1600,
/// always encoded again as PNG (which also drops a photo's place data), a 96-pixel preview. Nothing is written to disk.
/// </summary>
public static class ImagePicker
{
    public static async Task<string?> PickAsync(TopLevel? top)
    {
        if (top?.StorageProvider is not { CanOpen: true } storage) return null;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Localizer.Get("Composer.Image.PickTitle"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <summary>The prepared picture, or the key of the sentence that says why not.</summary>
    public static (ImageAttachment? Image, string? ProblemKey) Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return (null, "Composer.Image.NotImage");
            if (info.Length > ImageAttachment.MaxFileBytes) return (null, "Composer.Image.TooBig");
            using var stream = File.OpenRead(path);
            using var bitmap = new Bitmap(stream);
            return (FromBitmap(bitmap, Path.GetFileName(path)), null);
        }
        catch (Exception)
        {
            return (null, "Composer.Image.NotImage");
        }
    }

    public static ImageAttachment FromBitmap(Bitmap bitmap, string name)
    {
        var size = bitmap.PixelSize;
        var scale = Math.Min(1.0, (double)ImageAttachment.MaxSide / Math.Max(size.Width, size.Height));
        var target = new PixelSize(Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
        using var scaled = scale < 1.0 ? bitmap.CreateScaledBitmap(target) : null;
        var use = scaled ?? bitmap;
        using var png = new MemoryStream();
        use.Save(png);
        var thumbScale = Math.Min(1.0, 96.0 / Math.Max(target.Width, target.Height));
        var thumb = bitmap.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(target.Width * thumbScale)), Math.Max(1, (int)(target.Height * thumbScale))));
        return new ImageAttachment(name, target.Width, target.Height, png.ToArray(), thumb);
    }
}
