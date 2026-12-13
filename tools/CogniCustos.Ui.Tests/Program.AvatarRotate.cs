using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 21, Y6: the large view turns the picture 90 degrees a press and saves it again.</summary>
internal static partial class Program
{
    /// <summary>The red channel at a point of a stored PNG (0-255).</summary>
    private static int RedAt(byte[] png, int x, int y)
    {
        using var bitmap = new Bitmap(new MemoryStream(png));
        var buffer = new byte[4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(buffer, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(x, y, 1, 1), handle.AddrOfPinnedObject(), 4, 4);
        }
        finally
        {
            handle.Free();
        }

        return buffer[2];
    }

    private static void AvatarRotateTests()
    {
        Test("avatar_menu_says_which_picture_formats_work", (_, w) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            w.DataContext = shell;
            Pump();
            shell.Avatar.ToggleMenuCommand.Execute(null);
            Pump();
            foreach (var (lang, text) in new[]
                     {
                         (Localizer.Chinese, "可以用 PNG、JPG、BMP、WebP、GIF 图片。手机拍的 HEIC 照片要先转成 JPG。"),
                         (Localizer.English, "PNG, JPG, BMP, WebP and GIF pictures work. Convert HEIC photos from a phone to JPG first."),
                     })
            {
                Localizer.SetLanguage(lang);
                Pump();
                var line = w.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "AvatarFormats");
                Check(line is { IsEffectivelyVisible: true } && line.Text == text, $"{lang}: the formats line says '{line?.Text}'");
            }

            Localizer.SetLanguage(Localizer.Chinese);
            Check(Localizer.Get("Avatar.Pick.Filter") == "图片（PNG、JPG、BMP、WebP、GIF）", "the picker's filter name was not changed");
            shell.Avatar.ToggleMenuCommand.Execute(null);
            w.DataContext = null;
            Pump();
        });

        Test("avatar_large_view_turns_the_picture_and_saves_it", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            w.DataContext = shell;
            Pump();
            var a = shell.Avatar;
            a.SetFromBytes(Picture(300, 300)); // left red, right blue
            var before = source.AvatarPng()!;
            Check(RedAt(before, 20, 150) > 200 && RedAt(before, 280, 150) < 50, "the made-up picture is not red on the left");

            a.ViewCommand.Execute(null);
            Pump();
            var left = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AvatarRotateLeft");
            var right = w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AvatarRotateRight");
            Check(left is { IsEffectivelyVisible: true } && right is { IsEffectivelyVisible: true }, "no turn buttons in the large view");
            Check((right!.Content as string) == Localizer.Get("Avatar.View.RotateRight"), $"right button says '{right.Content}'");

            a.RotateRightCommand.Execute(null);
            Pump();
            var turned = source.AvatarPng()!;
            Check(RedAt(turned, 150, 20) > 200 && RedAt(turned, 150, 280) < 50, "turning right did not put the left side on top");
            Check(a.HasImage && a.Image!.PixelSize == new PixelSize(300, 300), "the picture changed size or went away");

            a.RotateLeftCommand.Execute(null);
            a.RotateLeftCommand.Execute(null);
            Pump();
            var back = source.AvatarPng()!;
            Check(RedAt(back, 150, 280) > 200 && RedAt(back, 150, 20) < 50, "two turns left from there did not put the red side at the bottom");

            source.AvatarSaveFailure = "disk full.";
            a.RotateRightCommand.Execute(null);
            Check(shell.Toast == string.Format(Localizer.Get("Avatar.Error.Save"), "disk full.") && source.AvatarPng() == back,
                "a failed save said nothing or changed the stored picture");
            source.AvatarSaveFailure = null;
            a.CloseViewCommand.Execute(null);
            a.RemoveCommand.Execute(null);
            w.DataContext = null;
            Pump();
        });
    }
}
