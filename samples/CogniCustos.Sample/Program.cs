using Avalonia;

namespace CogniCustos.Sample;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--mail-peek"))
        {
            return MailPeek.Run();
        }

        if (args.Contains("--mail-demo"))
        {
            return MailCommands.Demo(args);
        }

        if (args.Contains("--mail-read"))
        {
            return MailCommands.ReadAsync().GetAwaiter().GetResult();
        }

        if (args.Contains("--fetch-now"))
        {
            return FetchNow.RunAsync().GetAwaiter().GetResult();
        }

        if (args.Contains("--model-check"))
        {
            return ModelCheck.RunAsync(args.Contains("--gpu")).GetAwaiter().GetResult();
        }

        // design 08, 6.2: timings for the report; --measure-one is the built-in model's cold sample in its own process
        if (args.Contains("--measure-one")) return Measure.RunOne(args);
        if (args.Contains("--measure")) return Measure.Run(args);

        if (args.Contains("--check"))
        {
            return SelfCheck.Run();
        }

        if (args.Contains("--portal-capture"))
        {
            return PortalCapture.Run(args);
        }

        if (args.Contains("--portal-events"))
        {
            return PortalEvents.Run(args);
        }

        if (args.Contains("--portal-cookies-check"))
        {
            return PortalCookiesCheck.Run();
        }

        if (args.Contains("--portal-login"))
        {
            // design 03, C3: the sign-in check writes nothing into the program folder (which may sit in a repository)
            return PortalCapture.Run(["--portal-capture", Path.Combine(Path.GetTempPath(), "cc-portal-login-" + Guid.NewGuid().ToString("N")[..8])]);
        }

        // development only: a made-up Moodle on 127.0.0.1, to try the portal in the app without the school's site
        // design 04, G16: a server that takes connections and never answers, for trying the cloud wait in the real window
        if (args.Contains("--cloud-silent")) return CloudSilent.Run(args);

        // design 03, C4: read the made-up portal once into a test folder, so a real run has portal data
        if (args.Contains("--portal-fake-read")) return PortalFakeRead.Run();

        if (args.Contains("--portal-fake"))
        {
            return PortalFakeSite.Run(args);
        }

        var readerIndex = Array.IndexOf(args, "--reader-check");
        if (readerIndex >= 0)
        {
            var target = readerIndex + 1 < args.Length ? args[readerIndex + 1] : string.Empty;
            return ReaderCheck.Run(target);
        }

        if (Array.IndexOf(args, "--model-status") >= 0) return ModelStatus.Run(args);

        if (Array.IndexOf(args, "--outbound-list") >= 0) return OutboundList.Run(args);

        if (Array.IndexOf(args, "--web-check") >= 0) return WebCheck.Run(args.Skip(Array.IndexOf(args, "--web-check")).ToArray());

        if (Array.IndexOf(args, "--voice-check") >= 0) return VoiceCheck.Run(args.Skip(Array.IndexOf(args, "--voice-check")).ToArray());

        if (Array.IndexOf(args, "--ask") >= 0) return ChatAsk.Run(args.Skip(Array.IndexOf(args, "--ask")).ToArray());

        // global search (三层规划 十.2): the same local search as the box, for the real run
        if (Array.IndexOf(args, "--search") >= 0) return ChatAsk.Search(string.Join(' ', args.Skip(Array.IndexOf(args, "--search") + 1)));

        // design 02, 8: the guidance box from the command line, for the real run before --ask
        if (Array.IndexOf(args, "--guidance") >= 0) return ChatAsk.SetGuidance(string.Join(' ', args.Skip(Array.IndexOf(args, "--guidance") + 1)));

        if (args.Contains("--screen-table")) return ScreenTable.Run();
        if (Array.IndexOf(args, "--eval-screen") >= 0) return EvalScreen.Run(args.Skip(Array.IndexOf(args, "--eval-screen")).ToArray());
        if (Array.IndexOf(args, "--demo-data") >= 0) return DemoData.Run(args); // design 35, E1

        if (Array.IndexOf(args, "--kb-import") >= 0) return KbImport.Run(args.Skip(Array.IndexOf(args, "--kb-import")).ToArray());

        var askIndex = Array.IndexOf(args, "--reader-ask");
        if (askIndex >= 0)
        {
            return ReaderAsk.Run(args.Skip(askIndex).ToArray());
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
