using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 45, 1-4, step 3: what the account list and the drop-down in the assistant panel rely on: one value for who is asked first,
/// nothing carried over from the account before (R5), a removal that says who answers now (待定 631), and the old copies with a key in
/// plain text (R7). Made-up keys and addresses; the only servers are local fakes; every folder is a temporary one of this program.
/// </summary>
internal static partial class Program
{
    private sealed class CountingConsent : IOutboundConsent
    {
        public int Asked { get; private set; }

        public Task<OutboundChoice> AskAsync(OutboundQuestion question, CancellationToken ct = default)
        {
            Asked++;
            return Task.FromResult(OutboundChoice.SendOriginal);
        }
    }

    private static async Task CloudAccountUseChecksAsync()
    {
        await Check("cloud accounts 1-4 (R4, 待定 631): one value: the first account is used once added, a later one is not; choosing the local model turns the cloud off and keeps the accounts, choosing an account turns it on with it; an unreadable key is refused by both ways and reads as off; a removal says who answers now", () =>
            InAccountsHome("one-value", path =>
            {
                var router = new ModelRouter();
                router.Add(new StubReasoningProvider());
                var cloud = new CloudModelService(router, path);
                string? First() => router.All.FirstOrDefault()?.Id;

                var one = cloud.AddAccount("First", "made-up-model-1", "https://one.example.edu/v1", "made-up-key-70");
                var firstUsed = one.Ok && cloud.On && cloud.InUseId == one.Id && First() == "cloud:made-up-model-1";
                var two = cloud.AddAccount("Second", "made-up-model-2", "https://two.example.edu/v1", "made-up-key-71");
                var laterNot = two.Ok && cloud.InUseId == one.Id && First() == "cloud:made-up-model-1";

                var local = cloud.Choose(null);
                var off = local.Ok && !cloud.Enabled && !cloud.On && cloud.InUseId is null && cloud.Accounts.Count == 2
                          && First() == "stub:local" && !SettingsStore.Load(path).CloudEnabled;
                var chosen = cloud.Choose(two.Id);
                var on = chosen.Ok && cloud.Enabled && cloud.InUseId == two.Id && First() == "cloud:made-up-model-2" && SettingsStore.Load(path).CloudEnabled;
                var tickOff = cloud.SetEnabled(false).Ok && cloud.InUseId is null;
                var tickOn = cloud.SetEnabled(true).Ok && cloud.InUseId == two.Id;

                // the key of the one in use cannot be opened here: off for both, and neither way turns it on
                File.WriteAllText(path, File.ReadAllText(path).Replace(SettingsStore.Load(path).CloudAccounts![1].ApiKeyStored!, "dpapi1:AAAA"));
                var again = new CloudModelService(router, path);
                var roles = new ModelRoleService(router, new LocalModelService(router, path, Path.GetDirectoryName(path)!), again, path);
                var rowOff = roles.SnapshotAsync(false).GetAwaiter().GetResult().First(r => r.Role == ModelRole.Reasoning).Cloud is { Configured: true, Enabled: false };
                var refusedBoth = again.InUseId is null && !again.SetEnabled(true).Ok && !again.Choose(two.Id).Ok && again.InUseId is null && rowOff;
                var retyped = again.ChangeAccount(two.Id!, "Second", "made-up-model-2", "https://two.example.edu/v1", "made-up-key-72").Ok && again.InUseId == two.Id;

                // removing: not in use; in use with a local model; in use with none
                var plain = again.RemoveAccount(one.Id!);
                var inUse = again.RemoveAccount(two.Id!);
                var saidLocal = plain is { Ok: true, NothingAnswers: false } && inUse is { Ok: true, NothingAnswers: false }
                                && inUse.Message != plain.Message && again.InUseId is null && again.Accounts.Count == 0;
                var alone = new CloudModelService(new ModelRouter(), path);
                var only = alone.AddAccount(null, "made-up-model-3", "https://three.example.edu/v1", "");
                var nothing = alone.RemoveAccount(only.Id!);
                var saidNothing = nothing is { Ok: true, NothingAnswers: true } && nothing.Message != inUse.Message;

                Console.WriteLine($"      first used {firstUsed}, later not {laterNot}; local model chosen {off}; account chosen {on}; tick {tickOff}/{tickOn}; unreadable refused both ways {refusedBoth}, typed again in use {retyped}; removed: '{plain.Message}' / '{inUse.Message}' / '{nothing.Message}'");
                return firstUsed && laterNot && off && on && tickOff && tickOn && refusedBoth && retyped && saidLocal && saidNothing;
            }));

        await Check("cloud accounts 1-4 (R5): two accounts with the same model name: after one failed, the other is asked at once and shows no result of the first; the check before sending asks again after a switch, and not again while the account stays", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "acct-same-" + Guid.NewGuid().ToString("N")[..6]);
            var was = SecretBox.Protector;
            using var failing = new KeyRecordingEndpoint("", status: 401);
            using var working = new KeyRecordingEndpoint("answer from the working server");
            try
            {
                SecretBox.Protector = new FlipProtector();
                var runtime = CogniCustosRuntime.Create(own);
                runtime.CloudModels.SetFactory((url, model, key) => new CogniCustos.Adapters.OpenAiCompatibleProvider(url, model, key));
                runtime.AddModel(new StubReasoningProvider());
                runtime.Outbound.Screen = null;
                var consent = new CountingConsent();
                runtime.Outbound.Consent = consent;
                var cloud = runtime.CloudModels;
                var one = cloud.AddAccount("One", "made-up-model", failing.BaseUrl + "/v1", "made-up-key-73");
                var two = cloud.AddAccount("Two", "made-up-model", working.BaseUrl + "/v1", "made-up-key-74");

                async Task<string> Ask()
                {
                    var resolved = runtime.Models.Resolve(ModelRole.Reasoning);
                    if (resolved is not FallbackModelProvider fallback) return resolved.Id;
                    return (await fallback.CompleteWithSourceAsync("You are a made-up test.", "Write to made.up@example.edu today.")).ServedBy.Id;
                }

                CloudLine Row() => runtime.ModelRoles.SnapshotAsync(false).GetAwaiter().GetResult().First(r => r.Role == ModelRole.Reasoning).Cloud!;
                var a1 = await Ask();
                var askedOnce = consent.Asked;
                await runtime.ModelRoles.TestAsync(ModelRole.Reasoning, cloudLine: true);
                var failed = Row();
                var switched = cloud.Choose(two.Id);
                var fresh = Row();
                var a2 = await Ask();
                var askedAgain = consent.Asked;
                var a3 = await Ask();
                var notAThird = consent.Asked;
                var clean = failed.State == ModelState.Failed && fresh.State == ModelState.Untested && fresh.Evidence is null;

                Console.WriteLine($"      first {a1}, then {a2}, {a3}; row {failed.State} -> {fresh.State}; working server asked {working.Keys.Count}; asked before sending {askedOnce}/{askedAgain}/{notAThird}");
                return one.Ok && two.Ok && switched.Ok && a1 == "stub:local" && a2 == "cloud:made-up-model" && a3 == a2 && clean
                       && working.Keys.Count == 2 && askedOnce == 1 && askedAgain == 2 && notAThird == 2;
            }
            finally
            {
                SecretBox.Protector = was;
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("cloud accounts 1-4 (定下的事 2): an unreadable key text never moves to a new address, whoever changed the address; a test uses the edited account's own key, only for its address; a settings file another program holds changes nothing and is said in words", () =>
            InAccountsHome("own-key", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                var one = cloud.AddAccount(null, "made-up-model-1", "https://one.example.edu/v1", "made-up-key-75");
                var two = cloud.AddAccount(null, "made-up-model-2", "https://two.example.edu/v1", "made-up-key-76");
                var forTwo = cloud.ResolveKeyFor(two.Id, "https://two.example.edu/v1", Dots);
                var forTwoElsewhere = cloud.ResolveKeyFor(two.Id, "https://one.example.edu/v1", Dots);
                var forNew = cloud.ResolveKeyFor(null, "https://one.example.edu/v1", "");
                var ownKeys = forTwo is { Ok: true, Key: "made-up-key-76" } && !forTwoElsewhere.Ok && forNew is { Ok: true, Key: "" };

                (bool Ok, string Message) held;
                int accountsHeld;
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    held = cloud.Choose(two.Id);
                    accountsHeld = cloud.Accounts.Count;
                }

                var unchanged = !held.Ok && held.Message.Length > 0 && accountsHeld == 2 && cloud.InUseId == one.Id
                                && SettingsStore.Load(path).CloudAccounts?.Count == 2 && SettingsStore.Load(path).CloudAccountId == one.Id;

                File.WriteAllText(path, File.ReadAllText(path).Replace(SettingsStore.Load(path).CloudAccounts![0].ApiKeyStored!, "dpapi1:AAAA"));
                SettingsStore.Save(path, SettingsStore.Load(path) with { CloudBaseUrl = "https://elsewhere.example.org/v1" });
                var after = SettingsStore.Load(path);
                var gone = after.CloudAccounts![0].BaseUrl == "https://elsewhere.example.org/v1" && !File.ReadAllText(path).Contains("dpapi1:AAAA", StringComparison.Ordinal)
                           && after.CloudAccounts![1].ApiKey == "made-up-key-76";

                Console.WriteLine($"      own key only for its address {ownKeys}; held file '{held.Message}', unchanged {unchanged}; old key text gone with the address {gone}");
                return ownKeys && unchanged && gone;
            }));

        await Check("cloud accounts 1-4 (R7): old copies with a plain key or password are found in the data folders and the noted old ones, broken files too; sealed ones, the one in use, other names and other folders are not; only the listed files go, and nothing goes on its own", () =>
            InAccountsHome("old-files", path =>
            {
                var home = Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
                var data = Path.Combine(home, "elsewhere-data");
                var noted = Path.Combine(home, "old-noted");
                var copiedFrom = Path.Combine(home, "old-copied");
                var stranger = Path.Combine(home, "not-ours");
                foreach (var folder in new[] { data, noted, copiedFrom, stranger }) Directory.CreateDirectory(Path.Combine(folder, "state"));
                string Put(string folder, string name, string text)
                {
                    var file = Path.Combine(folder, name);
                    File.WriteAllText(file, text);
                    return file;
                }

                var state = Path.Combine(home, "state");
                var sealedKey = SecretBox.Seal("made-up-key-77")!;
                var expected = new List<string>
                {
                    Put(state, "settings.broken-20261201-101010.json", "{ \"CloudAccounts\": [ { \"Id\": \"1\", \"ApiKey\": \"made-up-key-78\" } ] }"),
                    Put(state, "secrets.broken-20261201-101011.json", "{ \"made.up@example.edu\": \"made-up-pass"),        // broken off in the middle
                    Put(Path.Combine(data, "state"), "secrets.json", "{ \"made.up@example.edu\": \"made-up-pass-2\" }"), // a copy, not the one in use
                    Put(Path.Combine(noted, "state"), "secrets.json", "{ \"made.up@example.edu\": \"made-up-pass-3\" }"),
                    Put(noted, "settings.broken-20250101-000000.json", "{ \"CloudApiKey\": \"made-up-key-79\", \"UiLang"), // the oldest layout
                    Put(Path.Combine(copiedFrom, "state"), "secrets.json", "{ \"made.up@example.edu\": \"made-up-pass-4\" }"),
                };
                var kept = new List<string>
                {
                    Put(state, "secrets.json", "{ \"made.up@example.edu\": \"made-up-pass-live\" }"),
                    Put(state, "settings.broken-20261201-101012.json", "{ \"CloudApiKey\": \"" + sealedKey + "\", \"CloudBaseUrl\": \"https://one.example.edu/v1\" }"),
                    Put(state, "secrets.broken-20261201-101013.json", "{ \"made.up@example.edu\": \"" + sealedKey + "\" "),
                    Put(state, "settings.broken-20261201-101014.json", "{ \"CloudBaseUrl\": \"https://one.example.edu/v1\", \"CloudModel\": \"m"),
                    Put(Path.Combine(noted, "state"), "other.json", "{ \"ApiKey\": \"made-up-key-80\" }"),
                    Put(Path.Combine(stranger, "state"), "secrets.json", "{ \"made.up@example.edu\": \"made-up-pass-5\" }"),
                };
                File.WriteAllText(Path.Combine(home, DataHome.MarkerFileName), "2026-12-01T00:00:00+08:00" + Environment.NewLine + "from: " + copiedFrom + Environment.NewLine);
                var settings = OldKeyFiles.Noted(OldKeyFiles.Noted(new AppSettings(), noted), Path.Combine(home, "gone-by-now"));

                var found = OldKeyFiles.Find(home, data, settings);
                var listedRight = found.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).SequenceEqual(expected.OrderBy(f => f, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
                var untouched = expected.Concat(kept).All(File.Exists);

                // the second press with one file left out of the list, and two paths that were never listed
                var asked = expected.Take(5).Append(kept[0]).Append(kept[5]).ToList();
                var (deleted, left) = OldKeyFiles.Delete(home, data, settings, asked);
                var onlyListed = deleted == 5 && left.Count == 0 && expected.Take(5).All(f => !File.Exists(f)) && File.Exists(expected[5]) && kept.All(File.Exists);

                // the note survives the settings file, the newest twenty are kept, a folder is noted once
                var many = Enumerable.Range(1, 25).Aggregate(new AppSettings(), (s, n) => OldKeyFiles.Noted(s, Path.Combine(home, "f" + n)));
                SettingsStore.Save(path, OldKeyFiles.Noted(many, Path.Combine(home, "F25") + Path.DirectorySeparatorChar));
                var saved = SettingsStore.Load(path).OldDataFolders;
                var notedOnce = saved is { Count: 20 } && saved[^1].EndsWith("F25", StringComparison.Ordinal) && saved[0].EndsWith("f6", StringComparison.Ordinal);

                Console.WriteLine($"      found {found.Count} of {expected.Count}, exactly those {listedRight}; nothing gone by itself {untouched}; deleted {deleted}, only the listed {onlyListed}; folders noted {notedOnce}");
                if (!listedRight) Console.WriteLine("      found: " + string.Join(" | ", found.Select(f => Path.GetRelativePath(home, f))));
                return listedRight && untouched && onlyListed && notedOnce;
            }));
    }
}
