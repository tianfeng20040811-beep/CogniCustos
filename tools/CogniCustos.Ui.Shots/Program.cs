using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CogniCustos.Ui;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Shots;

/// <summary>
/// Renders every UI state to a PNG. Assertions live in tools/CogniCustos.Ui.Tests;
/// this tool only draws.
///
/// Usage: CogniCustos.Ui.Shots &lt;outDir&gt; [width] [height] [sketchPath] [crop]
///   crop = "x,y,w,h" of the sketch panel to compare against (optional).
/// When a sketch is given, a side-by-side compare.png is written next to the states.
/// </summary>
internal static class Program
{
    private static readonly string[] States =
    [
        "home", "settings", "help",
        "toast", "settings-zh", "settings-deep", "appearance", "calendar", "dialog-incoming", "dialog-note", "dialog-note-new", "dialog-note-new-zh", "dialog-compose", "dialog-revise-zh", "sandbox", "sandbox-zh", "sandbox-edit-zh", "settings-privacy-zh", "help-zh", "cards-full", "settings-model", "settings-model-zh", "settings-ollama", "settings-email", "settings-web", "today-list", "today-list-long", "language-menu", "reader", "reader-ask", "advanced",
        "plan", "plan-zh", "plan-assistant-zh", "plan-deselected-zh", "plan-unplaced-zh", "plan-conflict-zh", "plan-empty-zh", "plan-stale-zh", "plan-covered-zh", "plan-late-zh", "plan-weeks", "plan-weeks-zh", "plan-weeks-armed-zh", "plan-weeks-clash-zh", "plan-off-zh", "inbox-plan-weeks-zh", "inbox-plan-zh", "home-plan-zh", "calendar-plan-zh", "plan-color-zh", "plan-look-zh", "plan-navy-zh",
        "inbox", "study", "chat", "home-zh", "assistant", "assistant-zh", "calendar-zh", "calendar-assistant", "inbox-zh", "study-zh", "knowledge-zh", "knowledge-search-zh", "study-assistant", "study-empty", "review-zh", "review-cover-zh", "review-open", "reader-review-zh", "privacy-zh", "inbox-mail-zh", "inbox-mail-en", "inbox-mail-reading-zh", "inbox-mail-nothing-zh", "inbox-mail-failed-zh", "dialog-mail-zh", "dialog-mail-en", "mail-original-zh", "mail-original-html-zh", "settings-mail-zh", "settings-mail-en", "settings-mail-notset-zh", "reminder-zh", "reminder-fixed-zh", "reader-reminder-zh", "reader-reminder-folded-zh", "reminder-more-zh", "calendar-deadline-zh", "today-list-en", "ask-multiline-zh", "chat-note-zh", "chat-markdown-zh", "tasks", "tasks-zh", "tasks-edit-zh", "tasks-delete-zh", "tasks-assistant-zh",
        // the school portal (plan section 十.3): the settings card in each state, the cards in To confirm, the record
        "portal-noseed-zh", "portal-signedout-zh", "portal-signedin-zh", "portal-reading-zh", "portal-done-zh", "portal-nochange-zh",
        "portal-partial-zh", "portal-expired-zh", "portal-offline-zh", "portal-unrecognised-zh", "portal-signout-zh", "portal-done-en",
        "portal-nowebview2-zh", "portal-nowebview2-en", "portal-nowebview2-again-zh", "portal-nowebview2-again-en",   // 45's 1-2
        "settings-notify-zh", "settings-notify-en",   // 45's 1-3
        "settings-shortcuts-zh", "settings-shortcuts-en",   // 45's 1-7 D
        "settings-software-zh", "settings-software-en",     // 45's 1-7 B
        "settings-offline-zh", "settings-offline-en",       // 45's 1-7 C
        "settings-storage-zh", "settings-storage-en", "settings-storage-armed-zh", "settings-storage-armed-en",   // 45's 1-7 A
        "settings-storage-none-zh", "settings-storage-none-en", "settings-storage-many-zh", "settings-storage-many-en",
        // 45's 1-4
        "accounts-list-zh", "accounts-list-en", "accounts-armed-zh", "accounts-armed-en", "accounts-form-zh", "accounts-form-en",
        "accounts-none-zh", "accounts-none-en", "accounts-panel-zh", "accounts-panel-en", "accounts-oldkeys-zh", "accounts-oldkeys-en",
        "settings-move-zh", "settings-move-en", "settings-move-done-zh", "settings-move-done-en",   // 49's 5-4
        "inbox-portal-zh", "inbox-portal-en", "inbox-portal-download-zh", "dialog-portal-file-zh", "dialog-portal-keep-zh",
        "home-portal-zh", "privacy-portal-log-zh",
        // design 08, U20: the assistant open on each page (G1), the mail settings in Chinese, notices
        "tasks-assistant", "inbox-assistant-zh", "sandbox-assistant-zh", "study-assistant-zh", "calendar-assistant-zh",
        "home-plan-assistant-zh", "home-portal-assistant", "settings-email-zh", "settings-email-off-zh", "settings-privacy",
        "notice-zh", "notice-settings-zh",
        // design 14, 5.7
        "reader-quick", "reader-quick-zh", "reader-hints-zh", "reader-hints-en", "reader-map-zh", "settings-reader-zh", "settings-reader-edit-zh",
        "avatar-menu-zh", "avatar-set-zh", "avatar-set-menu", "reader-mapview-zh",
        // global search (三层规划 十.2)
        "search-zh", "search-recent-zh", "search-none-zh", "search-assistant-zh",
        // design 24, 4.1
        "settings-general", "settings-general-zh",
        // design 36, 5.3: the other language of a pair in scripts\report\screens.csv
        "knowledge-en", "knowledge-reading-zh", "knowledge-reading-en", "knowledge-aside-zh", "knowledge-aside-en", "settings-reader", "settings-web-zh", "reader-zh", "reader-map",
        "reader-contents", "reader-contents-zh", "chat-confirm", "chat-confirm-zh",
        // design 47, 3-1
        "practice", "practice-zh", "practice-gap", "practice-gap-zh", "practice-wrong", "practice-wrong-zh", "practice-choice", "practice-choice-zh",
        "practice-done", "practice-done-zh",
        // 3-3
        "cards-pick", "cards-pick-zh", "cards", "cards-zh", "cards-open", "cards-open-zh", "cards-cover", "cards-cover-zh", "cards-shown", "cards-shown-zh",
        "cards-done", "cards-done-zh",
        // design 47: 3-6 and 3-7
        "voice-fixed", "voice-fixed-zh", "lecture-rows", "lecture-rows-zh", "lecture-start", "lecture-start-zh",
        "lecture-read", "lecture-read-zh", "lecture-kept", "lecture-kept-zh",
        // design 58: overlaps and a full day
        "calendar-marks", "calendar-marks-zh", "calendar-marks-assistant-zh", "home-marks", "home-marks-zh", "home-marks-assistant-zh", "plan-marks-zh",
    ];

    /// <summary>Only the states whose names start with one of these (CC_SHOTS_ONLY, comma-separated), for a quick look at one area.</summary>
    private static readonly string[] Only =
        (Environment.GetEnvironmentVariable("CC_SHOTS_ONLY") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>CC_SHOTS_PART=i/n: every nth state, starting at the ith, so a full set can be drawn by several runs at once.</summary>
    private static bool InPart(int index) =>
        (Environment.GetEnvironmentVariable("CC_SHOTS_PART") ?? string.Empty).Split('/') is not [var i, var n] || index % int.Parse(n) == int.Parse(i) - 1;

    /// <summary>CC_SHOTS_SCALE=2 draws the same layout with twice the pixels each way, for print (12-24).</summary>
    private static readonly double Scale =
        double.TryParse(Environment.GetEnvironmentVariable("CC_SHOTS_SCALE"), System.Globalization.CultureInfo.InvariantCulture, out var scale) && scale is >= 1 and <= 4 ? scale : 1;

    [STAThread]
    public static int Main(string[] args)
    {
        var outDir = args.Length > 0 ? args[0] : "artifacts/ui";
        var sized = Array.IndexOf(args, "--sizes") >= 0;
        var width = !sized && args.Length > 1 ? int.Parse(args[1]) : 1280;
        var height = !sized && args.Length > 2 ? int.Parse(args[2]) : 720;
        var sketchPath = !sized && args.Length > 3 ? args[3] : string.Empty;
        var crop = !sized && args.Length > 4 ? args[4] : string.Empty;

        // design 24, 7.2: --sizes 1280x720,1366x768,... renders every size in one run (the other arguments are then not read)
        var sizes = new List<(int W, int H)>();
        var sizesAt = Array.IndexOf(args, "--sizes");
        if (sizesAt >= 0 && sizesAt + 1 < args.Length)
        {
            foreach (var part in args[sizesAt + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var wh = part.Split('x');
                sizes.Add((int.Parse(wh[0]), int.Parse(wh[1])));
            }
        }
        else
        {
            sizes.Add((width, height));
        }

        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .WithInterFont()
            .SetupWithoutStarting();
        // design 49, 5-1: CC_SHOTS_THEME=dark|warm|windows draws every state in that colour set
        CogniCustos.Ui.Mvvm.AppThemes.Apply(Environment.GetEnvironmentVariable("CC_SHOTS_THEME"));

        Directory.CreateDirectory(outDir);
        var failures = 0;



        foreach (var (w, h) in sizes)
        foreach (var state in States)
        {
            if (Only.Length > 0 && !Only.Any(prefix => state.StartsWith(prefix, StringComparison.Ordinal))) continue;
            if (!InPart(Array.IndexOf(States, state))) continue;
            failures += Snap(outDir, state, w, h) ? 0 : 1;
        }

        if (sketchPath.Length > 0)
        {
            failures += Compare(outDir, sketchPath, crop, width, height) ? 0 : 1;
        }

        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILURE(S)");
        return failures == 0 ? 0 : 1;
    }

    private static bool Snap(string outDir, string state, int width, int height)
    {
        var frame = RenderState(state, width, height);
        if (frame is null)
        {
            Console.WriteLine($"FAIL {state}: renderer returned no frame");
            return false;
        }

        var path = Path.Combine(outDir, $"{state}{ShotsLanguage.Suffix(state)}-{width}x{height}.png");
        frame.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine($"OK   {state} -> {path}");
        frame.Dispose();
        return true;
    }

    private static WriteableBitmap? RenderState(string state, int width, int height)
    {
        var vm = new ShellViewModel();
        // Every state starts from English; the zh states switch inside ShellScenarios.
        vm.ApplyLanguage(ShotsLanguage.For(state)); // English unless CC_SHOTS_LANG says otherwise

        var window = new ShellWindow(vm) { Width = width, Height = height };
        window.Show();
        if (Scale != 1) window.SetRenderScaling(Scale);
        Dispatcher.UIThread.RunJobs();
        for (var i = 0; i < 24; i++)
        {
            Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(16);
        }

        Dispatcher.UIThread.RunJobs();

        // State goes on after the window opened: opening calls RefreshText, which
        // would otherwise reset the fixture (that is what the app wants, not the shots).
        ShellScenarios.Apply(vm, state);

        // Overlays animate (slide + fade); pump real time so the capture shows the
        // settled state instead of a half-finished transition.
        for (var i = 0; i < 24; i++)
        {
            Dispatcher.UIThread.RunJobs();
            System.Threading.Thread.Sleep(16);
        }

        Dispatcher.UIThread.RunJobs();

        var frame = window.CaptureRenderedFrame();
        window.Close();
        Dispatcher.UIThread.RunJobs();
        return frame;
    }

    /// <summary>Stack the sketch (top) and the render (bottom) into one PNG.</summary>
    private static bool Compare(string outDir, string sketchPath, string crop, int width, int height)
    {
        if (!File.Exists(sketchPath))
        {
            Console.WriteLine($"FAIL compare: sketch not found at {sketchPath}");
            return false;
        }

        using var sketch = new Bitmap(sketchPath);
        using var frame = RenderState("home", width, height);
        if (frame is null)
        {
            Console.WriteLine("FAIL compare: no frame");
            return false;
        }

        var source = ParseCrop(crop, sketch.PixelSize);
        using var target = new RenderTargetBitmap(new PixelSize(width, height * 2 + 24), new Vector(96, 96));

        using (var context = target.CreateDrawingContext())
        {
            context.DrawImage(sketch, source, new Rect(0, 0, width, height));
            context.DrawImage(frame, new Rect(0, height + 24, width, height));
        }

        var path = Path.Combine(outDir, "compare.png");
        target.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine($"OK   compare -> {path}");
        return true;
    }

    private static Rect ParseCrop(string crop, PixelSize size)
    {
        if (crop.Length == 0) return new Rect(0, 0, size.Width, size.Height);

        var parts = crop.Split(',');
        if (parts.Length != 4) return new Rect(0, 0, size.Width, size.Height);

        return new Rect(
            double.Parse(parts[0]), double.Parse(parts[1]),
            double.Parse(parts[2]), double.Parse(parts[3]));
    }
}
