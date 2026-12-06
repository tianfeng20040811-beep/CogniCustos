using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 08, 5.1: the profile picture and its menu.</summary>
internal static partial class Program
{
    private static byte[] Picture(int w, int h)
    {
        var bgra = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 4;
                bgra[i + 2] = (byte)(x < w / 2 ? 0xFF : 0x00); // left red, right blue
                bgra[i] = (byte)(x < w / 2 ? 0x00 : 0xFF);
                bgra[i + 3] = 0xFF;
            }

        return AvatarImage.EncodeBgra(w, h, bgra);
    }

    private static void AvatarTests()
    {
        Test("avatar_picture_is_cropped_square_and_256", (_, _) =>
        {
            var (png, problem) = AvatarImage.FromBytes(Picture(400, 200));
            Check(png is not null && problem is null, $"a fine picture was refused: {problem}");
            using var bitmap = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(png!));
            Check(bitmap.PixelSize.Width == 256 && bitmap.PixelSize.Height == 256, $"size {bitmap.PixelSize}");
            Check(AvatarImage.FromBytes(Picture(60, 300)).ProblemKey == "Avatar.Error.TooSmall", "a 60-pixel side passed");
            Check(AvatarImage.FromBytes("not a picture"u8.ToArray()).ProblemKey == "Avatar.Error.Unreadable", "text passed as a picture");
            Check(AvatarImage.FromBytes(new byte[AvatarImage.MaxFileBytes + 1]).ProblemKey == "Avatar.Error.TooLarge", "over 20 MB passed");
        });

        Test("avatar_jpeg_orientation_is_read_from_exif", (_, _) =>
        {
            // FF D8, an APP1 "Exif" block with a little-endian TIFF header and one entry 0x0112 = 6
            var tiff = new byte[] { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0 };
            var app1 = new List<byte> { 0xFF, 0xE1 };
            var length = 2 + 6 + tiff.Length;
            app1.Add((byte)(length >> 8));
            app1.Add((byte)(length & 0xFF));
            app1.AddRange("Exif\0\0"u8.ToArray());
            app1.AddRange(tiff);
            var jpeg = new byte[] { 0xFF, 0xD8 }.Concat(app1).Concat(new byte[] { 0xFF, 0xDA, 0, 2 }).ToArray();
            Check(AvatarImage.JpegOrientation(jpeg) == 6, $"read {AvatarImage.JpegOrientation(jpeg)}");
            Check(AvatarImage.JpegOrientation("plain"u8) == 1, "a file without EXIF is not 1");
            using var wide = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(Picture(80, 40)));
            using var turned = AvatarImage.Upright(wide, 6);
            Check(turned.PixelSize.Width == 40 && turned.PixelSize.Height == 80, "turning 90 degrees did not swap the sides");
        });

        Test("avatar_menu_choose_remove_and_failures", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            var a = shell.Avatar;
            Check(a.NoImage && !a.HasStoredFile && a.ChooseLabel == Localizer.Get("Avatar.Menu.Choose"), "the default state is wrong");
            a.ToggleMenuCommand.Execute(null);
            Pump();
            Check(a.IsMenuOpen, "the menu did not open");
            a.SetFromBytes(Picture(300, 300));
            Check(a.HasImage && !a.IsMenuOpen && shell.Toast == Localizer.Get("Avatar.Saved") && a.ChooseLabel == Localizer.Get("Avatar.Menu.Change"),
                "choosing a picture did not show it");
            Pump();
            var picture = w.GetVisualDescendants().OfType<Ellipse>().FirstOrDefault(e => e.Name == "AvatarPicture");
            Check(picture is { IsEffectivelyVisible: true }, "the round picture is not drawn");

            source.AvatarSaveFailure = "disk full.";
            a.SetFromBytes(Picture(300, 300));
            Check(shell.Toast == string.Format(Localizer.Get("Avatar.Error.Save"), "disk full.") && a.HasImage, "a failed save changed the picture or said nothing");
            source.AvatarSaveFailure = null;
            a.SetFromBytes(Picture(30, 30));
            Check(shell.Toast == Localizer.Get("Avatar.Error.TooSmall") && a.HasImage, "a small picture replaced the old one");

            source.AvatarRemoveFailure = "in use.";
            a.RemoveCommand.Execute(null);
            Check(shell.Toast == string.Format(Localizer.Get("Avatar.Error.Remove"), "in use.") && a.HasImage, "a failed removal changed the picture");
            source.AvatarRemoveFailure = null;
            a.RemoveCommand.Execute(null);
            Check(a.NoImage && shell.Toast == Localizer.Get("Avatar.Removed"), "removing did not go back to the icon");

            // a stored file that cannot be opened: the icon, a line saying so, and a way to remove it
            source.StoreAvatarBytes([1, 2, 3]);
            a.Reload();
            Check(a.IsBroken && a.NoImage && a.HasStoredFile, "a broken file is not reported");
            w.DataContext = null;
        });
    }
}
