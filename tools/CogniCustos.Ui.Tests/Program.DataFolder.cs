using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>设置 › 数据文件夹 and what a clear could not delete (line Q, 12-23).</summary>
internal static partial class Program
{
    private static void DataFolderTests()
    {
        Test("data_folder_picker_is_asked_for_and_copies_nothing", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();
            var storage = shell.Settings.Storage;
            storage.DataRootText = @"C:\typed";
            var pickers = 0;
            storage.PickDataRootRequested += () => pickers++; // the view answers with the folder, or leaves the box alone
            storage.PickDataRootCommand.Execute(null);
            Pump();
            Check(pickers == 1 && storage.DataRootText == @"C:\typed" && source.DataRootsAsked.Count == 0, $"asked {pickers}, box {storage.DataRootText}");
        });

        Test("window_fits_the_screen_with_its_title_bar_at_the_usual_sizes_and_scalings", (_, _) =>
        {
            var frame = new Avalonia.Size(16, 39);
            foreach (var (w, h, scale) in new[] { (1920, 1080, 1.0), (1920, 1080, 1.25), (1920, 1080, 1.5), (1366, 768, 1.0), (1366, 768, 1.25), (2560, 1600, 2.0), (1920, 1080, 1.75), (1366, 768, 1.5) })
            {
                var working = new Avalonia.PixelRect(0, 0, w, h - (int)(48 * scale));
                var (size, corner) = CogniCustos.Ui.WindowSizing.Fit(working, scale, frame, new Avalonia.Size(1280, 720), new Avalonia.Size(884, 510));
                var bottom = corner.Y + (size.Height + frame.Height) * scale;
                var right = corner.X + (size.Width + frame.Width) * scale;
                var floored = size.Height <= 510 || size.Width <= 884;
                Check(corner.X >= 0 && corner.Y >= 0 && (floored || bottom <= working.Height && right <= working.Width), $"{w}x{h} at {scale}: {size} at {corner}, bottom {bottom} of {working.Height}");
                if (scale == 1.0 && w == 1920) Check(size == new Avalonia.Size(1280, 720), $"made smaller for nothing: {size}");
            }
        });

        Test("web_page_added_says_that_the_domain_is_not_allowed_yet", (_, _) =>
        {
            foreach (var note in new[] { null, "made-up note about the domain" })
            {
                var shell = new ShellViewModel(new RecordingSource { WebSourceNote = note });
                Pump();
                shell.Settings.WebBrowsing.NewUrl = "https://made-up.example/a";
                shell.Settings.WebBrowsing.AddCommand.Execute(null);
                Pump();
                Check(shell.Settings.WebBrowsing.Status == (note ?? Localizer.Get("Settings.Web.Added")), shell.Settings.WebBrowsing.Status);
            }
        });

        Test("privacy_read_text_and_portal_clears_say_what_could_not_be_deleted", (_, _) =>
        {
            foreach (var left in new[] { 0, 2 })
            {
                var shell = new ShellViewModel(new RecordingSource { ReadText = new ReadTextInfo(3, 1), FilesLeft = left });
                Pump();
                shell.Settings.Privacy.ReadTextClearCommand.Execute(null);
                Pump();
                shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                Pump();
                Check(shell.Toast == string.Format(Localizer.Get(left > 0 ? "Privacy.ClearRead.Left" : "Privacy.ClearRead.Done"), 3, 1, left), $"left {left}: {shell.Toast}");
                shell.PortalBin.ClearCommand.Execute(null);
                Pump();
                shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                Pump();
                Check(shell.Toast == Localizer.Get("Portal.Clear.Done") + (left > 0 ? string.Format(Localizer.Get("Portal.Clear.Left"), left) : ""), $"left {left}: {shell.Toast}");
            }
        });
    }
}

internal sealed partial class RecordingSource
{
    public int FilesLeft { get; set; }
    public string? WebSourceNote { get; set; }

    public ReadTextClearResult ClearReadText(string marker) => new(true, false, ReadText.Mails, ReadText.Pages, Left: FilesLeft);

    public PortalActionResult PortalClearContent() => new(true, PortalProblem.None, 4, FilesLeft);
}
