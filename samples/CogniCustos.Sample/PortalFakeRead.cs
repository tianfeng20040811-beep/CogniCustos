using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 03, C4: <c>--portal-fake-read</c> prepares portal data for a real run: it starts the made-up portal in this
/// process (127.0.0.1 only), signs in to it, saves its address, reads it once through the bridge the window uses, confirms
/// the "Essay 1" card, prints the counts and ends. Only with COGNICUSTOS_HOME set, so it never writes into the student's
/// own data folder.
/// </summary>
internal static class PortalFakeRead
{
    public static int Run()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataHome.RootVariable)))
        {
            Console.WriteLine("--portal-fake-read needs COGNICUSTOS_HOME set to a test folder (it writes made-up portal data there).");
            return 2;
        }

        using var site = new PortalFakeSite();
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        IShellDataSource source = new RuntimeShellDataSource(runtime, vision);

        var cookie = site.SignInAsync().GetAwaiter().GetResult();
        if (cookie is null)
        {
            Console.WriteLine("portal   : the made-up portal gave no session");
            return 1;
        }

        runtime.WebSources.Allow("127.0.0.1");
        if (source.SetPortalSeedUrl(site.Seed) is { } refused)
        {
            Console.WriteLine("portal   : address refused: " + refused);
            return 1;
        }

        runtime.Portal.SignedIn([cookie]);
        var read = source.PortalReadAsync().GetAwaiter().GetResult();
        Console.WriteLine($"portal   : read {read.PagesRead} pages, new {read.NewDeadlines}, changed {read.TimeChanged}, files {read.Files}, gone {read.Gone}, problem {read.Problem}");

        var essay = source.PendingCard().Items.FirstOrDefault(i => i.Title.Contains("Essay 1", StringComparison.Ordinal)
                                                                   || (i.Heading ?? "").Contains("Essay 1", StringComparison.Ordinal));
        var confirmed = essay is null ? "no Essay 1 card" : source.IncomingConfirmed(essay) ?? "confirmed";
        Console.WriteLine($"essay    : {confirmed}");
        var waiting = source.PendingCard().Items.Count(i => i.Portal is not null);
        Console.WriteLine($"waiting  : {waiting} portal card(s) left in To confirm");
        return read.Problem == PortalProblem.None && confirmed == "confirmed" ? 0 : 1;
    }
}
