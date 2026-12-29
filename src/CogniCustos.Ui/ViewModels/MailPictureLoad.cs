using Avalonia.Media.Imaging;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55, R17: a picture from mail made ready for reading as one sent in the chat is (the picker's size, PNG and preview),
/// turned upright first by its JPEG orientation: a phone photo is stored on its side (line D, 12-17). The picker is not changed.
/// </summary>
public static class MailPictureLoad
{
    /// <summary>From this many pixels a picture is shown smaller; past <see cref="MostPixels"/> it is not decoded here at all (400 MB of memory).</summary>
    internal const long ShrunkFrom = 25_000_000, MostPixels = 100_000_000;

    /// <summary>Whether the picture's own header says it is larger than <see cref="MostPixels"/>.</summary>
    internal static bool TooLarge(string path, out long pixels)
    {
        using var header = SkiaSharp.SKCodec.Create(path);   // reads the header only; null for a picture it does not know
        pixels = header is null ? 0 : (long)header.Info.Width * header.Info.Height;
        return pixels > MostPixels;
    }

    /// <summary>Null when the file is not a picture this app can read, or is over 20 MB.</summary>
    public static ImageAttachment? Load(string path, string name)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > ImageAttachment.MaxFileBytes) return null;
            if (TooLarge(path, out var pixels)) return null;
            var bytes = File.ReadAllBytes(path);
            using var stream = new MemoryStream(bytes);
            using var decoded = pixels > ShrunkFrom ? Bitmap.DecodeToWidth(stream, 3000) : new Bitmap(stream);
            var orientation = AvatarImage.JpegOrientation(bytes);
            using var upright = orientation is 3 or 6 or 8 ? AvatarImage.Upright(decoded, orientation) : null;
            return ImagePicker.FromBitmap(upright ?? decoded, name);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
