using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Views;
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
        // user test 12-06: at most 1024 a side (was a fixed 256), never blown up
        Test("avatar_picture_is_cropped_square_at_most_1024_never_upscaled", (_, _) =>
        {
            var (png, problem) = AvatarImage.FromBytes(Picture(400, 200));
            Check(png is not null && problem is null, $"a fine picture was refused: {problem}");
            using var bitmap = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(png!));
            Check(bitmap.PixelSize.Width == 200 && bitmap.PixelSize.Height == 200, $"a 400x200 picture became {bitmap.PixelSize}, not 200x200");
            var (big, _) = AvatarImage.FromBytes(Picture(1500, 1200));
            using var large = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(big!));
            Check(large.PixelSize.Width == 1024 && large.PixelSize.Height == 1024, $"a 1500x1200 picture became {large.PixelSize}, not 1024x1024");            Check(AvatarImage.FromBytes(Picture(60, 300)).ProblemKey == "Avatar.Error.TooSmall", "a 60-pixel side passed");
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

        // ---- user test 12-06 follow-up: the large picture over a dark layer, 75 % of the shorter side ----

        Test("avatar_lightbox_side_is_75_percent_of_the_shorter_side", (_, w) =>
        {
            Check(AvatarLightbox.SideFor(new Avalonia.Size(1000, 700)) == 525, $"1000x700 gives {AvatarLightbox.SideFor(new Avalonia.Size(1000, 700))}");
            Check(AvatarLightbox.SideFor(new Avalonia.Size(1280, 1600)) == 960, "a tall window does not use its width");
            var (shell, layer) = OpenLightbox(w, oldSize: true);
            var frame = Find<Border>(w, "AvatarLightboxFrame");
            // 12-07: the demo picture is 256 pixels, so it is shown at most twice that (not 75 % of the window)
            var expected = Math.Min(AvatarLightbox.SideFor(w.ClientSize), 2 * 256 / (TopLevel.GetTopLevel(w)?.RenderScaling ?? 1));
            Check(Math.Abs(layer.Bounds.Width - w.ClientSize.Width) < 0.5 && Math.Abs(layer.Bounds.Height - w.ClientSize.Height) < 0.5,
                $"the dark layer is {layer.Bounds.Size}, the window {w.ClientSize}");
            Check(Math.Abs(frame.Bounds.Width - expected) < 0.5 && Math.Abs(frame.Bounds.Height - expected) < 0.5 && expected == 512,
                $"the picture is {frame.Bounds.Size} in a {w.ClientSize} window, expected 512 (twice its 256 pixels)");
            Check(Find<TextBlock>(w, "AvatarLightboxSize").Text == shell.Avatar.ViewSizeText && shell.Avatar.ViewSizeText.Contains("256"),
                $"the size line says {shell.Avatar.ViewSizeText}");
            w.Width = 1280;
            w.Height = 900;
            Pump();
            Check(Math.Abs(frame.Bounds.Width - 512) < 0.5, $"after a resize to {w.ClientSize} the picture is {frame.Bounds.Width}, expected 512");
            // the 256-pixel picture says a sharper one would look better
            Check(shell.Avatar.IsSmallPicture && Find<TextBlock>(w, "AvatarLightboxSmall").IsEffectivelyVisible
                  && shell.Avatar.SmallPictureText.Contains("256×256"), $"the small-picture line says '{shell.Avatar.SmallPictureText}'");
            w.DataContext = null;
        }, width: 1000, height: 700);

        // 12-07 (user test round 3): a small picture is not blown up; a large one still takes 75 % of the shorter side
        Test("avatar_lightbox_does_not_blow_up_a_small_picture", (_, _) =>
        {
            var area = new Avalonia.Size(1600, 1000);
            Check(AvatarLightbox.SideFor(area, 338, 1) == 676, $"338 px at 100 %: {AvatarLightbox.SideFor(area, 338, 1)}");
            Check(AvatarLightbox.SideFor(area, 338, 1.5) == 450, $"338 px at 150 %: {AvatarLightbox.SideFor(area, 338, 1.5)}");
            Check(AvatarLightbox.SideFor(area, 1024, 1) == 750, $"1024 px: {AvatarLightbox.SideFor(area, 1024, 1)}");
            Check(AvatarLightbox.SideFor(area, 0, 1) == 750, "no picture size limits nothing");
        });

        Test("avatar_lightbox_closes_on_the_empty_layer_not_on_the_picture", (_, w) =>
        {
            var (shell, layer) = OpenLightbox(w, oldSize: false);
            var frame = Rect(Find<Border>(w, "AvatarLightboxFrame"), w);
            w.MouseDown(frame.Center, MouseButton.Left);
            w.MouseUp(frame.Center, MouseButton.Left);
            Pump();
            Check(shell.Avatar.IsViewOpen, "a press on the picture closed it");
            w.MouseDown(new Avalonia.Point(10, 10), MouseButton.Left);
            w.MouseUp(new Avalonia.Point(10, 10), MouseButton.Left);
            Pump();
            Check(!shell.Avatar.IsViewOpen && !layer.IsVisible, "a press on the empty dark layer did not close it");
            w.DataContext = null;
        });

        Test("avatar_lightbox_closes_on_escape", (_, w) =>
        {
            var (shell, _) = OpenLightbox(w, oldSize: false);
            w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Pump();
            Check(!shell.Avatar.IsViewOpen, "Escape did not close the large picture");
            w.DataContext = null;
        });
    }

    /// <summary>
    /// A shell with a stored picture (an old 256 one, or a new 1024 one), the large view opened. Also checks the small
    /// round picture: still drawn, still smoothed when scaled down.
    /// </summary>
    private static (ShellViewModel Shell, AvatarLightbox Layer) OpenLightbox(ShellWindow w, bool oldSize)
    {
        var source = new DemoShellDataSource();
        if (oldSize) source.UseDemoAvatar();
        else source.StoreAvatarBytes(AvatarImage.FromBytes(Picture(1200, 1200)).Png);
        var shell = new ShellViewModel(source);
        w.DataContext = shell;
        Pump();
        var small = w.GetVisualDescendants().OfType<Ellipse>().First(e => e.Name == "AvatarPicture");
        Check(small.IsEffectivelyVisible && Avalonia.Media.RenderOptions.GetBitmapInterpolationMode(small) == Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality,
            "the small round picture is not drawn smoothly");
        var layer = w.GetVisualDescendants().OfType<AvatarLightbox>().Single();
        Check(!layer.IsVisible, "the large picture shows before it was asked for");
        shell.Avatar.ToggleMenuCommand.Execute(null);
        shell.Avatar.ViewCommand.Execute(null);
        Pump();
        Check(shell.Avatar.IsViewOpen && layer.IsVisible && !shell.Avatar.IsMenuOpen, "the large picture did not open");
        Check(shell.Avatar.ViewSizeText.Contains(oldSize ? "256" : "1024"), $"the size line says {shell.Avatar.ViewSizeText}");
        return (shell, layer);
    }
}
