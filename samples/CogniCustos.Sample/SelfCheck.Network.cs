using CogniCustos.Adapters;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-7 C: Settings › 离线与网络 read from the real data source, in made-up data folders built the way the app builds
/// them. What it says is on is what the program would use; starting and reading it connect nowhere; the times come back after a
/// restart.
/// </summary>
internal static partial class SelfCheck
{
    private static bool NetworkChecks(string root)
    {
        var problems = new List<string>();
        void Expect(bool ok, string what)
        {
            if (!ok) problems.Add(what);
        }

        var clock = NetworkContacts.Clock;
        try
        {
            // 1. a new data folder: nothing set, nothing on
            var home = Path.Combine(root, "network");
            var (runtime, vision) = AppRuntime.Build(home, borrowLocalModel: false);
            var source = new RuntimeShellDataSource(runtime, vision);
            Dictionary<NetworkPlace, NetworkPlaceFacts> Read() => source.NetworkPlaces().ToDictionary(f => f.Place);
            var fresh = Read();
            Expect(fresh.Count == 8, $"a new folder lists {fresh.Count} places");
            Expect(fresh[NetworkPlace.Cloud] is { State: NetworkState.Off, Address: null }, $"new folder: {fresh[NetworkPlace.Cloud]}");
            Expect(fresh[NetworkPlace.Portal] is { State: NetworkState.Off, Address: null }, $"new folder: {fresh[NetworkPlace.Portal]}");
            Expect(fresh[NetworkPlace.Web] is { State: NetworkState.Off, Count: 0 }, $"new folder: {fresh[NetworkPlace.Web]}");
            Expect(fresh[NetworkPlace.Update] is { State: NetworkState.OnlyWhenClicked }, $"new folder: {fresh[NetworkPlace.Update]}");
            Expect(fresh[NetworkPlace.Download] is { State: NetworkState.OnlyWhenClicked, Address: { } sites } && sites.Contains("huggingface.co"),
                $"new folder: {fresh[NetworkPlace.Download]}");
            Expect(fresh[NetworkPlace.Mail] is { State: NetworkState.Off, Address: null, Count: 0 }, $"new folder: {fresh[NetworkPlace.Mail]}"); // design 44, R14: no account, no connection
            Expect(fresh[NetworkPlace.SignIn] is { State: NetworkState.OnlyWhenClicked, Address: null }, $"new folder: {fresh[NetworkPlace.SignIn]}");
            Expect(fresh[NetworkPlace.Ollama] is { State: NetworkState.Off, Address: "127.0.0.1:11434", OnThisComputer: true },
                $"new folder: {fresh[NetworkPlace.Ollama]}");

            // 2. set as a student would: the portal with the daily read, three web pages (one blank), mail servers (one written twice,
            //    in another case), a cloud account in use
            SettingsStore.Update(runtime.SettingsPath, s => s with
            {
                PortalSeedUrl = "https://portal.example.edu/my/",
                PortalDailyRead = true,
                WebSources = ["https://a.example.edu/news", " ", "https://b.example.edu/"],
                EmailAccounts =
                [
                    new EmailAccount("student@example.edu", "imap.example.edu", 993),
                    new EmailAccount("other@example.edu", "IMAP.example.edu", 993),
                    new EmailAccount("third@example.org", "mail.example.org", 993),
                    new EmailAccount("fourth@outlook.com", "outlook.office365.com", 993), // design 44, R10: not connected to, so not listed
                ],
            });
            var (cloudSaved, cloudSays) = runtime.CloudModels.UseCloud("made-up-model", "https://api.example.edu/v1", "made-up-key");
            Expect(cloudSaved, "the cloud account was not saved: " + cloudSays);
            var set = Read();
            Expect(set[NetworkPlace.Cloud] is { State: NetworkState.On, Address: "api.example.edu" }, $"set: {set[NetworkPlace.Cloud]}");
            Expect(set[NetworkPlace.Portal] is { State: NetworkState.On, Address: "portal.example.edu" }, $"set: {set[NetworkPlace.Portal]}");
            Expect(set[NetworkPlace.SignIn] is { Address: "portal.example.edu" }, $"set: {set[NetworkPlace.SignIn]}");
            Expect(set[NetworkPlace.Web] is { State: NetworkState.On, Count: 2 }, $"set: {set[NetworkPlace.Web]}");
            Expect(set[NetworkPlace.Mail] is { State: NetworkState.On, Count: 2, Address: "imap.example.edu, mail.example.org" }, $"set: {set[NetworkPlace.Mail]}");

            // 3. turned off: 先问云端 off, the daily portal read off, the pages taken out; the addresses stay
            runtime.CloudModels.SetEnabled(false);
            SettingsStore.Update(runtime.SettingsPath, s => s with { PortalDailyRead = false, WebSources = [] });
            var off = Read();
            Expect(off[NetworkPlace.Cloud] is { State: NetworkState.Off, Address: "api.example.edu" }, $"off: {off[NetworkPlace.Cloud]}");
            Expect(off[NetworkPlace.Portal] is { State: NetworkState.Off, Address: "portal.example.edu" }, $"off: {off[NetworkPlace.Portal]}");
            Expect(off[NetworkPlace.Web] is { State: NetworkState.Off, Count: 0 }, $"off: {off[NetworkPlace.Web]}");

            // 4. design 45, 1-4: accounts kept but none in use reads as no account in use, not as an address
            runtime.CloudModels.SetEnabled(true);
            var (added, addSays, _) = runtime.CloudModels.Add("second", "made-up-model-2", "https://api2.example.edu/v1", "made-up-key-2");
            Expect(added, "the second cloud account was not added: " + addSays);
            if (runtime.CloudModels.Settings.CloudAccountId is { } inUse) runtime.CloudModels.Remove(inUse);
            var none = Read();
            Expect(runtime.CloudModels.Settings is { CloudAccountId: null, CloudAccounts.Count: 1 }
                   && none[NetworkPlace.Cloud] is { State: NetworkState.Off, Address: null }, $"none in use: {none[NetworkPlace.Cloud]}");

            // 5. a model borrowed at start (no built-in one) answers through Ollama: on, although 启用 Ollama is off
            runtime.AddModel(new OllamaModelProvider(runtime.LocalModels.OllamaBaseUrl, "made-up-model"));
            Expect(Read()[NetworkPlace.Ollama] is { State: NetworkState.On, OnThisComputer: true }, $"borrowed: {Read()[NetworkPlace.Ollama]}");

            // 6. none of that connected anywhere
            var stampedSoFar = NetworkContacts.Places.Where(p => NetworkContacts.Last(p) is not null).ToList();
            Expect(stampedSoFar.Count == 0, "starting, setting and reading stamped " + string.Join(", ", stampedSoFar));

            // 7. a contact's minute is what the page reads, and a new start on the same folder reads it again
            NetworkContacts.Clock = () => new DateTime(2026, 12, 18, 9, 41, 30);
            NetworkContacts.Touch(NetworkContacts.Web);
            var stamped = Read()[NetworkPlace.Web].Last;
            var (again, againVision) = AppRuntime.Build(home, borrowLocalModel: false);
            var restarted = new RuntimeShellDataSource(again, againVision).NetworkPlaces().Single(f => f.Place == NetworkPlace.Web).Last;
            Expect(stamped == new DateTime(2026, 12, 18, 9, 41, 0) && restarted == stamped, $"the web time read {stamped}, after a restart {restarted}");
            // data from a version that kept no last contacts: the request list has the page read then, and a refused one is none
            runtime.Portal.Log!.Write(null, new PortalRequestRecord(new DateTimeOffset(new DateTime(2026, 12, 18, 11, 5, 0)), "web-read", "example.com", "/", null, 200, "ok", 10));
            runtime.Portal.Log!.Write(null, new PortalRequestRecord(new DateTimeOffset(new DateTime(2026, 12, 18, 12, 0, 0)), "web-read", "example.com", "/", null, 0, "refused", 0));
            Expect(Read()[NetworkPlace.Web].Last == new DateTime(2026, 12, 18, 11, 5, 0), $"with a page in the request list the web time read {Read()[NetworkPlace.Web].Last}");

            // 8. design 04, G15: an Ollama address on another computer is said so; off while 启用 Ollama is off
            var farHome = Path.Combine(root, "network-elsewhere");
            Directory.CreateDirectory(Path.Combine(farHome, "state"));
            File.WriteAllText(Path.Combine(farHome, "state", "settings.json"), "{ \"OllamaBaseUrl\": \"http://192.0.2.20:11434\" }");
            var (far, farVision) = AppRuntime.Build(farHome, borrowLocalModel: false);
            var farOllama = new RuntimeShellDataSource(far, farVision).NetworkPlaces().Single(f => f.Place == NetworkPlace.Ollama);
            Expect(farOllama is { State: NetworkState.Off, Address: "192.0.2.20:11434", OnThisComputer: false }, $"elsewhere: {farOllama}");

            // 9. the 12-14 ruling at the app's start: with no local model to answer, an Ollama on another computer is not asked and
            //    nothing is borrowed from it (it would answer without the check before sending). A package with the built-in model beside
            //    the program has a local model in any folder: it leaves the list first, so the start is the one without a model there too
            foreach (var local in far.Models.All.Where(p => p.Role == CogniCustos.Contracts.ModelRole.Reasoning
                                                           && p is not CogniCustos.Contracts.ICloudModelProvider).ToList()) ((ModelRouter)far.Models).Remove(local);
            var noLocal = !far.Models.All.Any(p => p.Role == CogniCustos.Contracts.ModelRole.Reasoning && p.IsAvailable
                                                   && p is not CogniCustos.Contracts.ICloudModelProvider);
            var started = Environment.TickCount64;
            AppRuntime.BorrowLocalModel(far);
            var took = Environment.TickCount64 - started;
            var borrowed = far.Models.All.Where(p => p.Id.StartsWith("ollama:", StringComparison.Ordinal)).Select(p => p.Id).ToList();
            Expect(noLocal && borrowed.Count == 0 && NetworkContacts.Last(NetworkContacts.Ollama) is null,
                $"start with Ollama elsewhere: no local model {noLocal}, borrowed {string.Join(", ", borrowed)}, asked at " +
                $"{NetworkContacts.Last(NetworkContacts.Ollama)?.ToString() ?? "never"}, {took} ms");
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            NetworkContacts.Clock = clock;
        }

        foreach (var p in problems) Console.WriteLine("  network problem: " + p);
        Console.WriteLine($"network  : Offline and network from the real data source: new folder, set, off, no account in use, borrowed Ollama, " +
                          $"nothing contacted, time kept after a restart, Ollama elsewhere neither asked nor borrowed from at start, ok {problems.Count == 0}");
        return problems.Count == 0;
    }
}
