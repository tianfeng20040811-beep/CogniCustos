using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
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
            FileTypeFilter = [new FilePickerFileType(Localizer.Get("Avatar.Pick.Filter")) { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.gif"] }],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <summary>
    /// The prepared picture, or the key of the sentence that says why not. A phone photo is turned upright by its
    /// JPEG orientation first, the same way as the avatar (design 08, A2 and A7): Avalonia does not read it, so a
    /// photo taken upright reached the text reader and the model on its side (line D, 12-17, open questions 694–695).
    /// </summary>
    public static (ImageAttachment? Image, string? ProblemKey) Load(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return (null, "Composer.Image.NotImage");
            if (info.Length > ImageAttachment.MaxFileBytes) return (null, "Composer.Image.TooBig");
            var file = File.ReadAllBytes(path);
            using var stream = new MemoryStream(file, writable: false);
            using var bitmap = new Bitmap(stream);
            return (FromBitmap(bitmap, Path.GetFileName(path), AvatarImage.JpegOrientation(file)), null);
        }
        catch (Exception)
        {
            return (null, "Composer.Image.NotImage");
        }
    }

    /// <summary>
    /// 12-24, realistic pictures: a long screenshot scaled to 1600 on its long side is a strip some 400 pixels wide that nobody can read. From
    /// 2.5 times as long as wide it keeps as many pixels as a square of 1600 has, the most any other picture gives the reader.
    /// </summary>
    internal static double ScaleFor(int width, int height)
    {
        var (narrow, longer) = ((double)Math.Min(width, height), (double)Math.Max(width, height));
        return Math.Min(1.0, longer < 2.5 * narrow ? ImageAttachment.MaxSide / longer : ImageAttachment.MaxSide / Math.Sqrt(narrow * longer));
    }

    /// <summary>
    /// Scales the long side to 1600 first and turns afterwards, so the turn works on the smaller picture; the turned
    /// picture is only drawn and saved, never scaled again. Orientation 3, 6 or 8 turns; anything else keeps it as it is.
    /// </summary>
    public static ImageAttachment FromBitmap(Bitmap bitmap, string name, int orientation = 1, bool pasted = false)
    {
        var size = bitmap.PixelSize;
        var scale = ScaleFor(size.Width, size.Height);
        var target = new PixelSize(Math.Max(1, (int)(size.Width * scale)), Math.Max(1, (int)(size.Height * scale)));
        using var scaled = scale < 1.0 ? bitmap.CreateScaledBitmap(target) : null;
        var use = scaled ?? bitmap;
        var turn = orientation is 3 or 6 or 8;
        using var upright = turn ? AvatarImage.Upright(use, orientation) : null;
        using var png = new MemoryStream();
        (upright ?? use).Save(png);
        var thumbScale = Math.Min(1.0, 96.0 / Math.Max(target.Width, target.Height));
        var small = bitmap.CreateScaledBitmap(new PixelSize(Math.Max(1, (int)(target.Width * thumbScale)), Math.Max(1, (int)(target.Height * thumbScale))));
        Avalonia.Media.IImage thumb = small;
        if (turn)
        {
            using (small) thumb = AvatarImage.Upright(small, orientation);
        }

        var sideways = orientation is 6 or 8;
        return new ImageAttachment(name, sideways ? target.Height : target.Width, sideways ? target.Width : target.Height, png.ToArray(), thumb) { Pasted = pasted };
    }
}
