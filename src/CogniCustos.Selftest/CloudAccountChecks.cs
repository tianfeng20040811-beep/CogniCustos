using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// Design 45, 1-4, steps 1 and 2: cloud accounts. The move from the three old fields; one "two accounts" check beside each cloud-key
/// check of design 39, Z2 (step 1); the service's Use, Add, Change and Remove, and code that knows only the three fields (step 2).
/// Made-up keys and addresses; the only servers are local fakes.
/// </summary>
internal static partial class Program
{
    private const string Dots = "••••••";

    private static async Task CloudAccountChecksAsync()
    {
        await Check("cloud accounts 1-4 (R1): an older file's three fields become account 1 in use; the file then has the list, version 2, the three empty, no plain key; the three still read as the account in use; no address and no key, no account", () =>
            InAccountsHome("move", path =>
            {
                File.WriteAllText(path, """{ "SchemaVersion": 1, "UiLanguage": "zh", "CloudBaseUrl": "https://api.example.edu/v1", "CloudModel": "made-up-model-1", "CloudApiKey": "made-up-key-44", "CloudEnabled": true }""");
                var loaded = SettingsStore.Load(path);
                var text = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                var version2 = root.GetProperty("SchemaVersion").GetInt32() == 2;
                var threeEmpty = FieldOf(root, "CloudBaseUrl") is null && FieldOf(root, "CloudModel") is null && FieldOf(root, "CloudApiKey") is null;
                var listed = root.GetProperty("CloudAccounts").GetArrayLength() == 1 && root.GetProperty("CloudAccountId").GetString() == "1"
                             && root.GetProperty("CloudAccounts")[0].GetProperty("ApiKey").GetString()?.StartsWith(SecretBox.Prefix, StringComparison.Ordinal) == true;
                var noPlain = !text.Contains("made-up-key-44", StringComparison.Ordinal);
                var reads = loaded.CloudBaseUrl == "https://api.example.edu/v1" && loaded.CloudModel == "made-up-model-1"
                            && loaded.CloudApiKey == "made-up-key-44" && loaded.CloudAccountId == "1"
                            && loaded.CloudAccounts?.Single().DisplayName == "api.example.edu" && loaded.UiLanguage == "zh";

                // read again: still one account with the same key; the service registers it as before
                var again = SettingsStore.Load(path);
                var once = again.CloudAccounts?.Count == 1 && again.CloudApiKey == "made-up-key-44";
                var router = new ModelRouter();
                var cloud = new CloudModelService(router, path);
                var registered = router.All.Any(p => p.Id == "cloud:made-up-model-1") && cloud.IsConfigured && cloud.CurrentAccountId == "1";

                // no cloud model in the old file: no account, and the model name the form starts with stays
                File.WriteAllText(path, """{ "SchemaVersion": 1, "CloudModel": "qwen2.5:7b" }""");
                var none = SettingsStore.Load(path);
                var noAccount = (none.CloudAccounts?.Count ?? 0) == 0 && none.CloudAccountId is null && none.CloudModel == "qwen2.5:7b" && none.CloudBaseUrl is null;

                // a key this computer cannot open and no address (as the start notice check writes it): kept as an account, unreadable
                File.WriteAllText(path, """{ "CloudApiKey": "dpapi1:AAAA", "CloudModel": "made-up-model" }""");
                var keyOnly = SettingsStore.Load(path);
                var unreadable = SettingsStore.KeyUnreadable(keyOnly) && keyOnly.CloudAccounts?.Count == 1
                                 && File.ReadAllText(path).Contains("dpapi1:AAAA", StringComparison.Ordinal);

                Console.WriteLine($"      version 2 {version2}, three empty {threeEmpty}, listed and sealed {listed}, no plain {noPlain}, reads {reads}; again {once}; registered {registered}; no cloud {noAccount}; key only {unreadable}");
                return version2 && threeEmpty && listed && noPlain && reads && once && registered && noAccount && unreadable;
            }));

        await Check("cloud accounts 1-4, two accounts (Z2 g): neither key is in settings.json; a plain old key in account 2 is sealed on first read; a damaged key in account 2 is unreadable for it only, stays through a save and goes when its address changes; with no protector a new key is not written", () =>
            InAccountsHome("z2g", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                var one = cloud.UseCloud("made-up-model-1", "https://one.example.edu/v1", "made-up-key-45");
                var two = cloud.Add("Second", "made-up-model-2", "https://two.example.edu/v1", "made-up-key-46");
                var text1 = File.ReadAllText(path);
                var sealedBoth = !text1.Contains("made-up-key-45", StringComparison.Ordinal) && !text1.Contains("made-up-key-46", StringComparison.Ordinal)
                                 && CountOf(text1, SecretBox.Prefix) == 2;
                var opened = SettingsStore.Load(path).CloudAccounts!.Select(a => a.ApiKey).ToArray();
                var openBoth = opened.SequenceEqual(["made-up-key-45", "made-up-key-46"]);

                // an older file with account 2's key in plain text: read once, then sealed, the same value
                File.WriteAllText(path, text1.Replace(SettingsStore.Load(path).CloudAccounts![1].ApiKeyStored!, "made-up-key-46"));
                var plainBack = SettingsStore.Load(path).CloudAccounts![1].ApiKey;
                var text2 = File.ReadAllText(path);
                var resealed = plainBack == "made-up-key-46" && !text2.Contains("made-up-key-46", StringComparison.Ordinal) && CountOf(text2, SecretBox.Prefix) == 2;

                // a damaged key in account 2: only that account is unreadable; account 1 opens and stays in use
                File.WriteAllText(path, text2.Replace(SettingsStore.Load(path).CloudAccounts![1].ApiKeyStored!, "dpapi1:AAAA"));
                var cloud2 = new CloudModelService(new ModelRouter(), path);
                var onlyTwo = cloud2.Accounts.Select(a => a.Key).SequenceEqual([CloudKeyState.Saved, CloudKeyState.Unreadable])
                              && !cloud2.KeyUnreadable && cloud2.Settings.CloudApiKey == "made-up-key-45";
                SettingsStore.Save(path, SettingsStore.Load(path) with { AiName = "Made-up helper" });
                var keptDamaged = File.ReadAllText(path).Contains("dpapi1:AAAA", StringComparison.Ordinal);
                var moved = cloud2.Change(two.Id!, "Second", "made-up-model-2", "https://three.example.edu/v1", "made-up-key-47");
                var text3 = File.ReadAllText(path);
                var goneDamaged = moved.Ok && !text3.Contains("dpapi1:AAAA", StringComparison.Ordinal) && !text3.Contains("made-up-key-47", StringComparison.Ordinal)
                                  && SettingsStore.Load(path).CloudAccounts![1].ApiKey == "made-up-key-47";

                // no protector: a new key for account 1 is not written; the file keeps what it had
                var before = SettingsStore.Load(path).CloudAccounts![0].ApiKeyStored;
                var was = SecretBox.Protector;
                SecretBox.Protector = null;
                var noSeal = cloud2.Change("1", null, "made-up-model-1", "https://one.example.edu/v1", "made-up-key-48");
                var text4 = File.ReadAllText(path);
                SecretBox.Protector = was;
                var notWritten = noSeal.Ok && !text4.Contains("made-up-key-48", StringComparison.Ordinal) && before is not null && text4.Contains(before, StringComparison.Ordinal);

                Console.WriteLine($"      saved {one.Ok}/{two.Ok}; sealed both {sealedBoth}, open both {openBoth}; plain read {resealed}; only account 2 unreadable {onlyTwo}, kept {keptDamaged}, gone with the new address {goneDamaged}; no protector {notWritten}");
                return one.Ok && two.Ok && sealedBoth && openBoth && resealed && onlyTwo && keptDamaged && goneDamaged && notWritten;
            }));

        await Check("cloud accounts 1-4, two accounts (Z2 R8, acceptance): each key goes only to its own server; after a switch, without a restart, the answer comes from the chosen model and the outbound check still wraps it; a 401 that echoes the key never shows it", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "acct-switch-" + Guid.NewGuid().ToString("N")[..6]);
            var was = SecretBox.Protector;
            using var first = new KeyRecordingEndpoint("answer from the first server");
            using var second = new KeyRecordingEndpoint("answer from the second server");
            using var echo = new KeyRecordingEndpoint("", status: 401);
            try
            {
                SecretBox.Protector = new FlipProtector();
                var runtime = CogniCustosRuntime.Create(own);
                runtime.CloudModels.SetFactory((url, model, key) => new CogniCustos.Adapters.OpenAiCompatibleProvider(url, model, key));
                runtime.AddModel(new StubReasoningProvider()); // the local model behind it, as in the app
                runtime.Outbound.Screen = null;                // design 05: the local-model check is tested on its own
                var cloud = runtime.CloudModels;

                async Task<(string Served, string Text, string? Reason, bool Wrapped)> Ask()
                {
                    var resolved = runtime.Models.Resolve(ModelRole.Reasoning);
                    if (resolved is not FallbackModelProvider fallback) return (resolved.Id, "", "no local model behind it", false);
                    var reply = await fallback.CompleteWithSourceAsync("You are a made-up test.", "Say one short sentence.");
                    return (reply.ServedBy.Id, reply.Text, reply.FallbackReason, fallback.Primary is GuardedModelProvider);
                }

                var saved = cloud.UseCloud("made-up-model-1", first.BaseUrl + "/v1", "made-up-key-49");
                var added = cloud.Add("Second", "made-up-model-2", second.BaseUrl + "/v1", "made-up-key-50");
                var a1 = await Ask();
                var toTwo = cloud.Use(added.Id!);
                var a2 = await Ask();
                var toOne = cloud.Use("1");
                var a3 = await Ask();

                var keysApart = first.Keys.Distinct().SequenceEqual(["Bearer made-up-key-49"]) && second.Keys.Distinct().SequenceEqual(["Bearer made-up-key-50"]);
                var answers = a1.Served == "cloud:made-up-model-1" && a1.Text.Contains("first server", StringComparison.Ordinal)
                              && a2.Served == "cloud:made-up-model-2" && a2.Text.Contains("second server", StringComparison.Ordinal)
                              && a3.Served == "cloud:made-up-model-1" && a3.Text.Contains("first server", StringComparison.Ordinal);
                var wrapped = a1.Wrapped && a2.Wrapped && a3.Wrapped;
                var oneCloud = runtime.Models.All.Count(p => p.Id.StartsWith("cloud:", StringComparison.Ordinal)) == 1;
                var text = File.ReadAllText(runtime.SettingsPath);
                var noPlain = !text.Contains("made-up-key-49", StringComparison.Ordinal) && !text.Contains("made-up-key-50", StringComparison.Ordinal);

                // R8: a third account at a server that echoes the key in its 401; the local model answers and the reason never shows the key
                var third = cloud.Add(null, "made-up-model-3", echo.BaseUrl + "/v1", "made-up-key-51");
                var toThree = cloud.Use(third.Id!);
                var a4 = await Ask();
                var hidden = a4.Served == "stub:local" && !(a4.Reason ?? "").Contains("made-up-key-51", StringComparison.Ordinal)
                             && echo.Keys.Distinct().SequenceEqual(["Bearer made-up-key-51"]);

                Console.WriteLine($"      saved {saved.Ok}/{added.Ok}, switched {toTwo.Ok}/{toOne.Ok}/{toThree.Ok}; answered by {a1.Served}, {a2.Served}, {a3.Served}; keys apart {keysApart}; wrapped {wrapped}; one cloud model {oneCloud}; no plain key {noPlain}; 401 answered by {a4.Served}, key hidden {hidden}");
                return saved.Ok && added.Ok && toTwo.Ok && toOne.Ok && toThree.Ok && keysApart && answers && wrapped && oneCloud && noPlain && hidden;
            }
            finally
            {
                SecretBox.Protector = was;
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("cloud accounts 1-4, two accounts (12-11 review): an account whose key this computer cannot open is not used, and its dots or an empty box are refused; the other account works meanwhile; a newly typed key makes it usable", () =>
            InAccountsHome("unreadable", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                cloud.UseCloud("made-up-model-1", "https://one.example.edu/v1", "made-up-key-52");
                var two = cloud.Add("Second", "made-up-model-2", "https://two.example.edu/v1", "made-up-key-53");
                var text = File.ReadAllText(path);
                File.WriteAllText(path, text.Replace(SettingsStore.Load(path).CloudAccounts![0].ApiKeyStored!, "dpapi1:AAAA"));

                var router = new ModelRouter();
                var again = new CloudModelService(router, path);
                bool Registered(string model) => router.All.Any(p => p.Id == "cloud:" + model);
                var notAtStart = again.KeyUnreadable && !router.All.Any(p => p.Id.StartsWith("cloud:", StringComparison.Ordinal));
                var useOne = again.Use("1");
                var useTwo = again.Use(two.Id!);
                var twoInUse = Registered("made-up-model-2") && again.CurrentAccountId == two.Id;
                var useOneAgain = again.Use("1");
                var stillTwo = again.CurrentAccountId == two.Id && Registered("made-up-model-2") && !Registered("made-up-model-1");
                var dots = again.Change("1", null, "made-up-model-1", "https://one.example.edu/v1", Dots);
                var empty = again.Change("1", null, "made-up-model-1", "https://one.example.edu/v1", "");
                var typed = again.Change("1", null, "made-up-model-1", "https://one.example.edu/v1", "made-up-key-54");
                var useOneNow = again.Use("1");
                var oneInUse = Registered("made-up-model-1") && !Registered("made-up-model-2") && SettingsStore.Load(path).CloudApiKey == "made-up-key-54";

                Console.WriteLine($"      not registered at start {notAtStart}; use 1 {useOne.Ok} '{useOne.Message}'; use 2 {useTwo.Ok}/{twoInUse}; use 1 again {useOneAgain.Ok}, 2 stays {stillTwo}; dots {dots.Ok}, empty {empty.Ok}, typed {typed.Ok}; use 1 now {useOneNow.Ok}/{oneInUse}");
                return notAtStart && !useOne.Ok && useOne.Message.Length > 0 && useTwo.Ok && twoInUse && !useOneAgain.Ok && stillTwo
                       && !dots.Ok && !empty.Ok && typed.Ok && useOneNow.Ok && oneInUse;
            }));

        await Check("cloud accounts 1-4, two accounts (11-29 masked key): the dots keep an account's own key, only at its own address; moved to the other account's address it gets neither key; an empty box at a new address means no key", () =>
            InAccountsHome("masked", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                cloud.UseCloud("model-one", "https://one.example.edu/v1", "made-up-key-55");
                var two = cloud.Add(null, "model-two", "https://two.example.org/v1", "made-up-key-56");
                CloudAccount Two() => SettingsStore.Load(path).CloudAccounts!.First(a => a.Id == two.Id);

                var keep = cloud.Change(two.Id!, null, "model-two-b", "https://two.example.org/v1", Dots);
                var kept = keep.Ok && Two().ApiKey == "made-up-key-56" && Two().Model == "model-two-b";
                var toOne = cloud.Change(two.Id!, null, "model-two-b", "https://one.example.edu/v1", Dots);
                var refused = !toOne.Ok && Two().BaseUrl == "https://two.example.org/v1" && Two().ApiKey == "made-up-key-56";
                var keyless = cloud.Change(two.Id!, null, "model-two-b", "https://three.example.net/v1", "");
                var noKey = keyless.Ok && Two().ApiKey is null && cloud.Accounts.First(a => a.Id == two.Id).Key == CloudKeyState.None;
                var oneKept = SettingsStore.Load(path).CloudApiKey == "made-up-key-55" && cloud.CurrentAccountId == "1";
                // the three-field form still works on the account in use, as before
                var form = cloud.ResolveKey("https://one.example.edu/v1", Dots);
                var formOther = cloud.ResolveKey("https://two.example.org/v1", Dots);

                Console.WriteLine($"      dots at its own address {kept}; at account 1's address refused {refused}; empty box at a new address {noKey}; account 1 untouched {oneKept}; form {form.Ok}/{form.Key == "made-up-key-55"}, other address {formOther.Ok}");
                return kept && refused && noKey && oneKept && form.Ok && form.Key == "made-up-key-55" && !formOther.Ok;
            }));

        await Check("cloud accounts 1-4 (R2, step 2): at most 10; an empty name shows the host; the three-field form edits the account in use, or adds one when none is; removing one not in use keeps the one in use; removing the one in use leaves none and the local model answers; Use turns 先问云端 on", () =>
            InAccountsHome("list", path =>
            {
                var router = new ModelRouter();
                router.Add(new StubReasoningProvider());
                var cloud = new CloudModelService(router, path);
                bool AnyCloud() => router.All.Any(p => p.Id.StartsWith("cloud:", StringComparison.Ordinal));

                var form = cloud.UseCloud("made-up-model-1", "https://one.example.edu/v1", "made-up-key-57");
                var firstIn = form.Ok && cloud.CurrentAccountId == "1" && cloud.Accounts.Count == 1;
                var ids = new List<string>();
                for (var i = 2; i <= 10; i++)
                {
                    var added = cloud.Add(i == 2 ? "  Lab account  " : null, $"made-up-model-{i}", $"https://h{i}.example.edu/v1", i % 2 == 0 ? $"made-up-key-{60 + i}" : "");
                    if (added.Ok && added.Id is not null) ids.Add(added.Id);
                }

                var eleventh = cloud.Add(null, "made-up-model-11", "https://h11.example.edu/v1", "");
                var tenOnly = ids.Count == 9 && !eleventh.Ok && eleventh.Id is null && cloud.Accounts.Count == 10;
                var named = cloud.Accounts[1].Name == "Lab account" && cloud.Accounts[2].Name == "h3.example.edu"
                            && cloud.Accounts[1].Key == CloudKeyState.Saved && cloud.Accounts[2].Key == CloudKeyState.None;
                var dotsRefused = !cloud.Add(null, "made-up-model-12", "https://h12.example.edu/v1", Dots).Ok;
                var formEdit = cloud.UseCloud("made-up-model-1b", "https://one.example.edu/v1", Dots);
                var edited = formEdit.Ok && cloud.Accounts.Count == 10 && cloud.Accounts[0].Model == "made-up-model-1b"
                             && SettingsStore.Load(path).CloudApiKey == "made-up-key-57";

                var removeOther = cloud.Remove(ids[0]);
                var stays = removeOther.Ok && cloud.CurrentAccountId == "1" && router.All.Any(p => p.Id == "cloud:made-up-model-1b") && cloud.Accounts.Count == 9;
                var removeMissing = cloud.Remove("99");
                var removeInUse = cloud.Remove("1");
                var noneInUse = removeInUse.Ok && cloud.CurrentAccountId is null && !cloud.IsConfigured && !AnyCloud()
                                && router.Resolve(ModelRole.Reasoning).Id == "stub:local" && cloud.Accounts.Count == 8;

                var formAgain = cloud.UseCloud("made-up-model-x", "https://x.example.edu/v1", "made-up-key-58");
                var addedBack = formAgain.Ok && cloud.Accounts.Count == 9 && cloud.CurrentAccountId is not null;
                var cleared = cloud.ClearCloud();
                var clearedOne = cleared.Ok && cloud.Accounts.Count == 8 && cloud.CurrentAccountId is null && !AnyCloud()
                                 && !File.ReadAllText(path).Contains("x.example.edu", StringComparison.Ordinal);

                cloud.SetEnabled(false);
                var use = cloud.Use(ids[1]);
                var usedOn = use.Ok && cloud.Enabled && SettingsStore.Load(path).CloudEnabled && cloud.CurrentAccountId == ids[1]
                             && router.All.First().Id == "cloud:made-up-model-3";

                Console.WriteLine($"      first by the form {firstIn}; ten only {tenOnly}; names and key states {named}; dots refused {dotsRefused}; form edits the one in use {edited}; remove another {stays}, missing {removeMissing.Ok}; remove the one in use {noneInUse}; form adds one {addedBack}, clear removes it only {clearedOne}; use turns it on {usedOn}");
                return firstIn && tenOnly && named && dotsRefused && edited && stays && !removeMissing.Ok && noneInUse && addedBack && clearedOne && usedOn;
            }));

        await Check("cloud accounts 1-4: code that knows only the three fields (the old host, an older build) changes the account in use; a switch made in the list is never undone by the three a value still shows", () =>
            InAccountsHome("oldcode", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                cloud.UseCloud("made-up-model-1", "https://one.example.edu/v1", "made-up-key-59");
                var two = cloud.Add("Second", "made-up-model-2", "https://two.example.edu/v1", "made-up-key-60");
                CloudAccount Account(string id) => SettingsStore.Load(path).CloudAccounts!.First(a => a.Id == id);

                // the list switched in a value whose three fields still show account 1: account 2 is in use, with its own values
                var loaded = SettingsStore.Load(path);
                SettingsStore.Save(path, loaded with { CloudAccountId = two.Id });
                var afterSwitch = SettingsStore.Load(path);
                var switched = afterSwitch.CloudAccountId == two.Id && afterSwitch.CloudBaseUrl == "https://two.example.edu/v1"
                               && afterSwitch.CloudApiKey == "made-up-key-60" && Account("1").BaseUrl == "https://one.example.edu/v1"
                               && Account("1").ApiKey == "made-up-key-59";

                // the old host changes only the model name: the account in use, nothing else
                SettingsStore.Save(path, SettingsStore.Load(path) with { CloudModel = "made-up-model-2b" });
                var modelOnly = Account(two.Id!).Model == "made-up-model-2b" && Account(two.Id!).ApiKey == "made-up-key-60" && Account("1").Model == "made-up-model-1";

                // the old host empties the three boxes: the account in use goes, the other stays, none in use
                SettingsStore.Save(path, SettingsStore.Load(path) with { CloudBaseUrl = null, CloudModel = null, CloudApiKey = null });
                var afterClear = SettingsStore.Load(path);
                var cleared = afterClear.CloudAccounts!.Select(a => a.Id).SequenceEqual(["1"]) && afterClear.CloudAccountId is null && afterClear.CloudBaseUrl is null;

                // the old host fills the three boxes with none in use: a new account in use, its key sealed
                SettingsStore.Save(path, SettingsStore.Load(path) with { CloudBaseUrl = "https://four.example.edu/v1", CloudModel = "made-up-model-4", CloudApiKey = "made-up-key-61" });
                var afterFill = SettingsStore.Load(path);
                var filled = afterFill.CloudAccounts!.Count == 2 && afterFill.CloudBaseUrl == "https://four.example.edu/v1" && afterFill.CloudApiKey == "made-up-key-61"
                             && !File.ReadAllText(path).Contains("made-up-key-61", StringComparison.Ordinal);

                // an older build writes the file again (version 1, the list kept as a key it does not know) after the student set a
                // cloud model there: the account in use takes it
                var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                node["SchemaVersion"] = 1;
                node["CloudBaseUrl"] = "https://five.example.edu/v1";
                node["CloudModel"] = "made-up-model-5";
                node["CloudApiKey"] = SecretBox.Seal("made-up-key-62");
                File.WriteAllText(path, node.ToJsonString());
                var afterOld = SettingsStore.Load(path);
                using var fileAfterOld = JsonDocument.Parse(File.ReadAllText(path));
                var oldRoot = fileAfterOld.RootElement;
                var tookOld = afterOld.CloudAccounts!.Count == 2 && afterOld.CloudBaseUrl == "https://five.example.edu/v1" && afterOld.CloudApiKey == "made-up-key-62"
                              && afterOld.CloudAccounts![0].BaseUrl == "https://one.example.edu/v1" && oldRoot.GetProperty("SchemaVersion").GetInt32() == 2
                              && FieldOf(oldRoot, "CloudBaseUrl") is null && FieldOf(oldRoot, "CloudApiKey") is null
                              && oldRoot.GetProperty("CloudAccounts")[1].GetProperty("BaseUrl").GetString() == "https://five.example.edu/v1";

                // an older build that left the cloud alone changes nothing
                var untouched = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                untouched["SchemaVersion"] = 1;
                File.WriteAllText(path, untouched.ToJsonString());
                var afterUntouched = SettingsStore.Load(path);
                var same = afterUntouched.CloudAccounts!.Count == 2 && afterUntouched.CloudAccountId == afterOld.CloudAccountId
                           && afterUntouched.CloudApiKey == "made-up-key-62";

                Console.WriteLine($"      switch kept {switched}; model only {modelOnly}; boxes emptied {cleared}; boxes filled {filled}; older build's cloud model taken {tookOld}; older build without one {same}");
                return switched && modelOnly && cleared && filled && tookOld && same;
            }));

        await Check("cloud accounts 1-4 (待定 631 (3)): a number that named an account is never given again: removing the newest and adding gives a new number, after a restart too, and the three-field form takes the next one as well; with every account removed the count goes on; an older file starts it from its list", () =>
            InAccountsHome("ids", path =>
            {
                var cloud = new CloudModelService(new ModelRouter(), path);
                string? Added(CloudModelService service, int n) => service.Add(null, $"made-up-model-{n}", $"https://n{n}.example.edu/v1", "").Id;
                int? CounterInFile()
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    return doc.RootElement.TryGetProperty("CloudAccountNextId", out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
                }

                var one = Added(cloud, 1);
                var two = Added(cloud, 2);
                var three = Added(cloud, 3);
                var removedNewest = cloud.Remove(three!).Ok;
                var four = Added(cloud, 4);
                var notAgain = one == "1" && two == "2" && three == "3" && removedNewest && four == "4" && CounterInFile() == 5;

                // a restart: a new service reads the counter from the file
                var again = new CloudModelService(new ModelRouter(), path);
                var removedTwo = again.Remove(four!).Ok && again.Remove(two!).Ok;
                var five = Added(again, 5);
                var form = again.UseCloud("made-up-model-6", "https://n6.example.edu/v1", "made-up-key-63");
                var afterRestart = removedTwo && five == "5" && form.Ok && again.CurrentAccountId == "6" && CounterInFile() == 7;

                // every account removed: the next one is 7, not 1
                var removedAll = again.Remove(one!).Ok && again.Remove(five!).Ok && again.ClearCloud().Ok && again.Accounts.Count == 0;
                var seven = Added(again, 7);
                var emptyGoesOn = removedAll && seven == "7" && CounterInFile() == 8;

                // an older file: its three fields become account 1 and the count starts at 2
                File.WriteAllText(path, "{\"SchemaVersion\": 1, \"CloudBaseUrl\": \"https://old.example.edu/v1\", \"CloudModel\": \"made-up-model-old\", \"CloudApiKey\": \"made-up-key-64\"}");
                var movedStarts = SettingsStore.Load(path).CloudAccountId == "1" && CounterInFile() == 2;

                // a version 2 file written before the counter: the next number comes after its largest
                File.WriteAllText(path, "{\"SchemaVersion\": 2, \"CloudAccounts\": [{\"Id\": \"2\", \"BaseUrl\": \"https://n2.example.edu/v1\", \"Model\": \"made-up-model-2\"}, {\"Id\": \"5\", \"BaseUrl\": \"https://n5.example.edu/v1\", \"Model\": \"made-up-model-5\"}]}");
                var six = Added(new CloudModelService(new ModelRouter(), path), 6);
                var olderGoesOn = six == "6" && CounterInFile() == 7;

                Console.WriteLine($"      newest removed, the next is new {notAgain}; after a restart and by the form {afterRestart}; all removed, the count goes on {emptyGoesOn}; a moved file starts at 2 {movedStarts}; a file without the counter goes on after its largest {olderGoesOn}");
                return notAgain && afterRestart && emptyGoesOn && movedStarts && olderGoesOn;
            }));
    }

    /// <summary>A made-up data folder with its settings path and the test protector; removed afterwards.</summary>
    private static Task<bool> InAccountsHome(string tag, Func<string, bool> body)
    {
        var own = Path.Combine(AppContext.BaseDirectory, "acct-" + tag + "-" + Guid.NewGuid().ToString("N")[..6]);
        var path = Path.Combine(own, "state", "settings.json");
        var was = SecretBox.Protector;
        try
        {
            SecretBox.Protector = new FlipProtector();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return Task.FromResult(body(path));
        }
        finally
        {
            SecretBox.Protector = was;
            try { Directory.Delete(own, true); } catch { }
        }
    }

    /// <summary>A text field of the file; null when it is missing or null.</summary>
    private static string? FieldOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>A local fake OpenAI-compatible server that records the key each request carried (made-up keys only).</summary>
    private sealed class KeyRecordingEndpoint : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly string _answer;
        private readonly int _status;

        public KeyRecordingEndpoint(string answer, int status = 200)
        {
            _answer = answer;
            _status = status;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            BaseUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
            _ = Task.Run(ServeAsync);
        }

        public string BaseUrl { get; }

        /// <summary>The Authorization header of every chat request ("" when it had none).</summary>
        public System.Collections.Concurrent.ConcurrentQueue<string> Keys { get; } = new();

        private async Task ServeAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
                catch { return; }

                using (client)
                {
                    try
                    {
                        await AnswerAsync(client.GetStream());
                    }
                    catch
                    {
                        // a client that went away is not what these checks look at
                    }
                }
            }
        }

        private async Task AnswerAsync(NetworkStream stream)
        {
            var buffer = new byte[65536];
            var raw = new MemoryStream();
            var headEnd = -1;
            while (headEnd < 0)
            {
                var n = await stream.ReadAsync(buffer, _cts.Token);
                if (n == 0) return;
                raw.Write(buffer, 0, n);
                headEnd = HeadEnd(raw.GetBuffer(), (int)raw.Length);
            }

            var lines = Encoding.ASCII.GetString(raw.GetBuffer(), 0, headEnd).Split("\r\n");
            var path = lines[0].Split(' ').ElementAtOrDefault(1) ?? "/";
            string Header(string name) =>
                lines.FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)) is { } line ? line[(name.Length + 1)..].Trim() : "";
            // the rest of the body, so the socket is not closed while the client still sends (a declared length, or chunks: the
            // client sends JSON without a length)
            var body0 = headEnd + 4;
            var chunked = Header("Transfer-Encoding").Contains("chunked", StringComparison.OrdinalIgnoreCase);
            var length = int.TryParse(Header("Content-Length"), out var declared) ? declared : 0;
            bool Complete()
            {
                var got = (int)raw.Length - body0;
                if (!chunked) return got >= length;
                return got >= 5 && Encoding.ASCII.GetString(raw.GetBuffer(), (int)raw.Length - 5, 5) == "0\r\n\r\n";
            }

            while (!Complete())
            {
                var n = await stream.ReadAsync(buffer, _cts.Token);
                if (n == 0) break;
                raw.Write(buffer, 0, n);
            }

            int status;
            string body;
            if (path.EndsWith("/models", StringComparison.Ordinal))
            {
                status = 404;
                body = "{\"error\":\"not found\"}";
            }
            else
            {
                var key = Header("Authorization");
                Keys.Enqueue(key);
                status = _status;
                // a 401 that echoes the key, as some providers do (Z2 R8)
                body = status == 200
                    ? "{\"choices\":[{\"message\":{\"content\":\"" + _answer + "\"}}]}"
                    : "{\"error\":{\"message\":\"Incorrect API key provided: " + key.Replace("Bearer ", "", StringComparison.Ordinal) + "\"}}";
            }

            var payload = Encoding.UTF8.GetBytes(body);
            var reason = status switch { 200 => "OK", 401 => "Unauthorized", _ => "Not Found" };
            var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {reason}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(head, _cts.Token);
            await stream.WriteAsync(payload, _cts.Token);
            await stream.FlushAsync(_cts.Token);
        }

        private static int HeadEnd(byte[] bytes, int count)
        {
            for (var i = 0; i + 3 < count; i++)
            {
                if (bytes[i] == '\r' && bytes[i + 1] == '\n' && bytes[i + 2] == '\r' && bytes[i + 3] == '\n') return i;
            }

            return -1;
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); } catch { }
            _cts.Dispose();
        }
    }
}
