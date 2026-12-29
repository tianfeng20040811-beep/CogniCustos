using Avalonia.Media.Imaging;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;
using SkiaSharp;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// A phone photo is turned upright by its JPEG orientation before it goes to the text reader and the model
/// (line D found it 12-17, open questions 694–695; the avatar already did this, design 08 A2 and A7).
/// </summary>
internal static partial class Program
{
    /// <summary>
    /// A real JPEG, left half red and right half blue, with an EXIF block saying how it was held (1 = none).
    /// With <paramref name="fullNote"/> the EXIF block fills its whole 64 KB, as a phone's note with its small preview can,
    /// and sits behind the usual JFIF block, so it ends past the first 64 KB of the file.
    /// </summary>
    private static byte[] PhoneJpeg(int w, int h, int orientation, bool fullNote = false)
    {
        using var sk = new SKBitmap(w, h);
        using (var canvas = new SKCanvas(sk))
        using (var red = new SKPaint { Color = SKColors.Red })
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, w / 2f, h, red);
        }

        using var image = SKImage.FromBitmap(sk);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        var jpeg = data.ToArray();
        if (orientation == 1 && !fullNote) return jpeg;
        // an APP1 "Exif" block right after FF D8: a little-endian TIFF header and one entry 0x0112 = orientation
        var tiff = new byte[] { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)orientation, 0, 0, 0, 0, 0, 0, 0 };
        if (fullNote) Array.Resize(ref tiff, 65535 - 2 - 6); // the rest stands for the maker's note and the small preview
        var app1 = new List<byte> { 0xFF, 0xE1 };
        var length = 2 + 6 + tiff.Length;
        app1.Add((byte)(length >> 8));
        app1.Add((byte)(length & 0xFF));
        app1.AddRange("Exif\0\0"u8.ToArray());
        app1.AddRange(tiff);
        byte[] jfif = fullNote ? [0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0] : [];
        return jpeg.Take(2).Concat(jfif).Concat(app1).Concat(jpeg.Skip(2)).ToArray();
    }

    private static void ImageUprightTests()
    {
        // 12-24, realistic pictures: an article of 1080 x 3999 went to the reader 432 pixels wide, and nothing in it could be read
        Test("image_a_long_screenshot_keeps_its_width_and_any_other_picture_its_1600", (_, _) =>
        {
            foreach (var (w, h, width, height) in new[] { (1080, 3999, 832, 3080), (3999, 1080, 3080, 832), (1080, 2400, 720, 1600), (3000, 4000, 1200, 1600), (700, 2100, 700, 2100) })
            {
                using var sk = new SKBitmap(w, h);
                sk.Erase(SKColors.White);
                using var image = SKImage.FromBitmap(sk);
                using var data = image.Encode(SKEncodedImageFormat.Png, 90);
                using var stream = data.AsStream();
                using var bitmap = new Bitmap(stream);
                var made = ImagePicker.FromBitmap(bitmap, "a.png");
                Check(Math.Abs(made.Width - width) <= 2 && Math.Abs(made.Height - height) <= 2, $"{w}x{h} became {made.Width}x{made.Height}, not {width}x{height}");
                Check(made.Width * (long)made.Height <= 1600L * 1600, $"{w}x{h} gives the reader more pixels than any other picture");
            }
        });

        Test("image_phone_photo_is_turned_upright_by_its_jpeg_orientation", (_, _) =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "cc-ui-upright-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                (ImageAttachment Image, byte[] Png) Read(string name, byte[] file)
                {
                    var path = Path.Combine(folder, name);
                    File.WriteAllBytes(path, file);
                    var (image, problem) = ImagePicker.Load(path);
                    Check(image is not null && problem is null, $"{name}: the picture was refused ({problem})");
                    return (image!, image!.Png!);
                }

                // held upright when taken: stored 80 wide and 40 high, shown turned right, so the left (red) half is on top
                var (six, sixPng) = Read("six.jpg", PhoneJpeg(80, 40, 6));
                Check(six.Width == 40 && six.Height == 80, $"orientation 6 gave {six.Width}x{six.Height}, not 40x80");
                Check(RedAt(sixPng, 20, 10) > 200 && RedAt(sixPng, 20, 70) < 60, "orientation 6: the red half is not on top");
                Check(six.Thumbnail is Bitmap { PixelSize.Width: < 60 } thumb6 && thumb6.PixelSize.Height > thumb6.PixelSize.Width,
                    "orientation 6: the small preview was not turned");

                // turned left: the red half ends at the bottom
                var (eight, eightPng) = Read("eight.jpg", PhoneJpeg(80, 40, 8));
                Check(eight.Width == 40 && eight.Height == 80, $"orientation 8 gave {eight.Width}x{eight.Height}, not 40x80");
                Check(RedAt(eightPng, 20, 70) > 200 && RedAt(eightPng, 20, 10) < 60, "orientation 8: the red half is not at the bottom");

                // upside down: same size, the red half moves to the right
                var (three, threePng) = Read("three.jpg", PhoneJpeg(80, 40, 3));
                Check(three.Width == 80 && three.Height == 40, $"orientation 3 gave {three.Width}x{three.Height}, not 80x40");
                Check(RedAt(threePng, 70, 20) > 200 && RedAt(threePng, 10, 20) < 60, "orientation 3: the red half did not move to the right");

                // no EXIF block: kept as it is
                var (plain, plainPng) = Read("plain.jpg", PhoneJpeg(80, 40, 1));
                Check(plain.Width == 80 && plain.Height == 40, $"a photo without orientation became {plain.Width}x{plain.Height}");
                Check(RedAt(plainPng, 10, 20) > 200 && RedAt(plainPng, 70, 20) < 60, "a photo without orientation was turned");

                // the EXIF block fills its 64 KB and ends past the first 64 KB of the file (Fable's patch, 12-17): still read
                var full = PhoneJpeg(80, 40, 6, fullNote: true);
                Check(full.Length > 65536 + 20, $"the full-note photo is only {full.Length} bytes");
                Check(AvatarImage.JpegOrientation(full) == 6, "a full 64 KB EXIF block behind the JFIF block was not read");
                var (fullNote, fullNotePng) = Read("full-note.jpg", full);
                Check(fullNote.Width == 40 && fullNote.Height == 80, $"a photo with a full EXIF block gave {fullNote.Width}x{fullNote.Height}, not 40x80");
                Check(RedAt(fullNotePng, 20, 10) > 200 && RedAt(fullNotePng, 20, 70) < 60, "a photo with a full EXIF block: the red half is not on top");

                // a large photo is scaled to 1600 on the long side and still turned
                var (big, bigPng) = Read("big.jpg", PhoneJpeg(3200, 1600, 6));
                Check(big.Width == 800 && big.Height == 1600, $"a 3200x1600 photo with orientation 6 gave {big.Width}x{big.Height}, not 800x1600");
                Check(RedAt(bigPng, 400, 200) > 200 && RedAt(bigPng, 400, 1400) < 60, "the large photo: the red half is not on top");
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
            }
        });
    }
}
