using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Design 08, A2 and A7: a chosen picture turned upright (by the JPEG orientation), cropped to its centred square,
/// scaled down to at most 1024x1024 (never up) and encoded again as PNG, which drops whatever came with the original
/// (place, camera, name). User test 12-06: was a fixed 256 (design 08, A3); the student wants to see the picture large.
/// </summary>
public static class AvatarImage
{
    /// <summary>The longest side kept; a smaller square stays at its own size.</summary>
    public const int MaxSide = 1024;
    public const long MaxFileBytes = 20L * 1024 * 1024;
    public const int MinSide = 64;

    /// <summary>Never throws: a problem comes back as a language key.</summary>
    public static (byte[]? Png, string? ProblemKey) FromFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return (null, "Avatar.Error.Unreadable");
            if (info.Length > MaxFileBytes) return (null, "Avatar.Error.TooLarge");
            return FromBytes(File.ReadAllBytes(path));
        }
        catch (Exception)
        {
            return (null, "Avatar.Error.Unreadable");
        }
    }

    /// <summary>The same as <see cref="FromFile"/>, for bytes already read (tests).</summary>
    public static (byte[]? Png, string? ProblemKey) FromBytes(byte[] file)
    {
        if (file.LongLength > MaxFileBytes) return (null, "Avatar.Error.TooLarge");
        Bitmap decoded;
        try
        {
            using var stream = new MemoryStream(file);
            decoded = new Bitmap(stream);
        }
        catch (Exception)
        {
            return (null, "Avatar.Error.Unreadable");
        }

        using (decoded)
        {
            var orientation = JpegOrientation(file);
            using var upright = orientation is 3 or 6 or 8 ? Upright(decoded, orientation) : null;
            var source = (Bitmap?)upright ?? decoded;
            var w = source.PixelSize.Width;
            var h = source.PixelSize.Height;
            if (Math.Min(w, h) < MinSide) return (null, "Avatar.Error.TooSmall");

            var side = Math.Min(w, h);
            var crop = new Rect((w - side) / 2.0, (h - side) / 2.0, side, side);
            var kept = Math.Min(side, MaxSide);
            using var target = new RenderTargetBitmap(new PixelSize(kept, kept), new Vector(96, 96));
            using (var ctx = target.CreateDrawingContext())
            {
                using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
                    ctx.DrawImage(source, crop, new Rect(0, 0, kept, kept));
            }

            using var output = new MemoryStream();
            target.Save(output);
            return (output.ToArray(), null);
        }
    }

    /// <summary>A BGRA picture as PNG (the demo picture, tests).</summary>
    public static byte[] EncodeBgra(int width, int height, byte[] bgra)
    {
        using var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using (var frame = bitmap.Lock())
            System.Runtime.InteropServices.Marshal.Copy(bgra, 0, frame.Address, Math.Min(bgra.Length, frame.RowBytes * height));
        using var output = new MemoryStream();
        bitmap.Save(output);
        return output.ToArray();
    }

    /// <summary>1 to 8 from the first EXIF block of a JPEG; 1 when absent or unreadable. Reads the first 128 KB only (the block with the note and a phone's small preview can fill 64 KB).</summary>
    public static int JpegOrientation(ReadOnlySpan<byte> file)
    {
        try
        {
            var data = file.Length > 131072 ? file[..131072] : file;
            if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8) return 1;
            var at = 2;
            while (at + 4 <= data.Length && data[at] == 0xFF)
            {
                var marker = data[at + 1];
                var length = (data[at + 2] << 8) | data[at + 3];
                if (length < 2 || at + 2 + length > data.Length) return 1;
                if (marker == 0xE1 && length >= 8 && data.Slice(at + 4, 6).SequenceEqual("Exif\0\0"u8))
                {
                    var tiff = data.Slice(at + 10, length - 8).ToArray();
                    var little = tiff[0] == 'I' && tiff[1] == 'I';
                    if (!little && !(tiff[0] == 'M' && tiff[1] == 'M')) return 1;
                    int U16(int o) => little ? tiff[o] | (tiff[o + 1] << 8) : (tiff[o] << 8) | tiff[o + 1];
                    int U32(int o) => little ? tiff[o] | (tiff[o + 1] << 8) | (tiff[o + 2] << 16) | (tiff[o + 3] << 24)
                        : (tiff[o] << 24) | (tiff[o + 1] << 16) | (tiff[o + 2] << 8) | tiff[o + 3];
                    if (U16(2) != 42) return 1;
                    var dir = U32(4);
                    var count = U16(dir);
                    for (var i = 0; i < count; i++)
                    {
                        var entry = dir + 2 + i * 12;
                        if (U16(entry) == 0x0112)
                        {
                            var value = U16(entry + 8);
                            return value is >= 1 and <= 8 ? value : 1;
                        }
                    }

                    return 1;
                }

                if (marker == 0xDA) return 1; // the picture data starts: no EXIF before it
                at += 2 + length;
            }
        }
        catch (Exception)
        {
            // any step that does not fit: as it is
        }

        return 1;
    }

    /// <summary>3: turn 180; 6: turn 90 clockwise; 8: turn 90 counter-clockwise; anything else: a copy as it is.</summary>
    public static Bitmap Upright(Bitmap source, int orientation)
    {
        var w = source.PixelSize.Width;
        var h = source.PixelSize.Height;
        var turned = orientation is 6 or 8;
        var size = turned ? new PixelSize(h, w) : new PixelSize(w, h);
        var target = new RenderTargetBitmap(size, new Vector(96, 96));
        var transform = orientation switch
        {
            3 => Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(w, h),
            6 => Matrix.CreateRotation(Math.PI / 2) * Matrix.CreateTranslation(h, 0),
            8 => Matrix.CreateRotation(-Math.PI / 2) * Matrix.CreateTranslation(0, w),
            _ => Matrix.Identity,
        };
        using (var ctx = target.CreateDrawingContext())
        using (ctx.PushTransform(transform))
        {
            ctx.DrawImage(source, new Rect(0, 0, w, h));
        }

        return target;
    }
}
