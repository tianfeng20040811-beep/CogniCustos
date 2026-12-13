using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-11 pre-push review, data safety: old plain app passwords were never sealed in the app (only SecretFor did it, and nothing
/// but the self-test calls it), and a cloud key this computer cannot open was replaced by an empty one when the form was saved
/// with the dots. Both checks go through the paths the app uses: the runtime loading a data folder and the calls AppRuntime makes
/// at start, and UseCloud as the settings page calls it.
/// </summary>
internal static partial class Program
{
    private static async Task SecretSealChecks()
    {
        await Check("secrets 12-11 review: an older data folder's plain app passwords are sealed when the runtime loads it, and read back the same", () =>
        {
            var was = SecretBox.Protector;
            var own = Path.Combine(AppContext.BaseDirectory, "seal-" + Guid.NewGuid().ToString("N")[..6]);
            var state = Path.Combine(own, "state");
            try
            {
                // an older version's files: one account, its password and a leftover one in plain text (all made up)
                SecretBox.Protector = null;
                SettingsStore.Save(Path.Combine(state, "settings.json"), new AppSettings
                {
                    EmailAccounts = [new EmailAccount("a@example.edu", "imap.example.edu", 993)],
                });
                File.WriteAllText(Path.Combine(state, "secrets.json"),
                    "{ \"a@example.edu\": \"made-up-pass\", \"old@example.edu\": \"made-up-pass-2\" }");

                // as the app starts: the protector first (Program.Main), then the runtime, then AppRuntime's start-up notice check
                SecretBox.Protector = new FlipProtector();
                var rt = CogniCustosRuntime.Create(own);
                var unreadable = rt.EmailAccounts.Accounts.Count(a => rt.EmailAccounts.SecretUnreadable(a.Address));
                var text = File.ReadAllText(Path.Combine(state, "secrets.json"));
                var leftovers = Directory.GetFiles(state, "secrets.json*").Select(Path.GetFileName).ToList();
                var back = rt.EmailAccounts.SecretFor("a@example.edu");
                var back2 = rt.EmailAccounts.SecretFor("old@example.edu");
                Console.WriteLine($"      plain left {text.Contains("made-up-pass")}, sealed values {text.Split("dpapi1:").Length - 1}, unreadable {unreadable}, files {string.Join(",", leftovers)}, read back {back == "made-up-pass"}/{back2 == "made-up-pass-2"}");
                return Task.FromResult(!text.Contains("made-up-pass") && text.Split("dpapi1:").Length - 1 == 2 && unreadable == 0
                                       && leftovers.Count == 1 && back == "made-up-pass" && back2 == "made-up-pass-2");
            }
            finally
            {
                SecretBox.Protector = was;
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("secrets 12-11 review: with no way to seal, the plain file is left as it was (nothing half-written), and sealed on the next start", () =>
        {
            var was = SecretBox.Protector;
            var own = Path.Combine(AppContext.BaseDirectory, "seal-" + Guid.NewGuid().ToString("N")[..6]);
            var state = Path.Combine(own, "state");
            try
            {
                SecretBox.Protector = null;
                Directory.CreateDirectory(state);
                const string plain = "{ \"a@example.edu\": \"made-up-pass\" }";
                File.WriteAllText(Path.Combine(state, "secrets.json"), plain);
                var mail = new EmailAccountsService(Path.Combine(state, "settings.json"));
                var none = mail.SealPlainSecrets();
                var unchanged = File.ReadAllText(Path.Combine(state, "secrets.json")) == plain;
                SecretBox.Protector = new FlipProtector();
                var later = mail.SealPlainSecrets();
                var text = File.ReadAllText(Path.Combine(state, "secrets.json"));
                Console.WriteLine($"      no protector {none}/{unchanged}; later {later}, plain left {text.Contains("made-up-pass")}");
                return Task.FromResult(none == 0 && unchanged && later == 1 && !text.Contains("made-up-pass") && mail.SecretFor("a@example.edu") == "made-up-pass");
            }
            finally
            {
                SecretBox.Protector = was;
                try { Directory.Delete(own, true); } catch { }
            }
        });

        await Check("cloud key 12-11 review: a key this computer cannot open and only the dots saved again: refused, nothing registered, the key is asked for", () =>
        {
            var was = SecretBox.Protector;
            var own = Path.Combine(AppContext.BaseDirectory, "seal-" + Guid.NewGuid().ToString("N")[..6]);
            var path = Path.Combine(own, "state", "settings.json");
            try
            {
                SecretBox.Protector = new FlipProtector();
                SettingsStore.Save(path, new AppSettings { CloudModel = "m", CloudBaseUrl = "https://api.example.edu/v1", CloudApiKey = "made-up-key-42" });
                var text = File.ReadAllText(path);
                File.WriteAllText(path, text.Replace(SettingsStore.Load(path).CloudApiKeyStored!, "dpapi1:AAAA"));

                var router = new ModelRouter();
                var cloud = new CloudModelService(router, path);
                var unreadableAtStart = cloud.KeyUnreadable;
                var before = router.All.Any(p => p.Id.StartsWith("cloud:", StringComparison.Ordinal));
                // the page shows dots for the saved key; the student changes only the model name and saves
                var dots = cloud.UseCloud("m2", "https://api.example.edu/v1", "••••••");
                var afterDots = router.All.Any(p => p.Id.StartsWith("cloud:", StringComparison.Ordinal));
                var empty = cloud.UseCloud("m2", "https://api.example.edu/v1", "");
                var keptModel = SettingsStore.Load(path).CloudModel;
                // a new key still works, and so does an empty box for a different (keyless) address
                var typed = cloud.UseCloud("m2", "https://api.example.edu/v1", "made-up-key-43");
                var afterTyped = SettingsStore.Load(path).CloudApiKey;
                Console.WriteLine($"      unreadable at start {unreadableAtStart}; dots {dots.Ok} '{dots.Message}', cloud registered {before} -> {afterDots}; empty {empty.Ok}; model kept {keptModel}; typed {typed.Ok}/{afterTyped == "made-up-key-43"}");
                return Task.FromResult(unreadableAtStart && !dots.Ok && dots.Message.Length > 0 && !before && !afterDots
                                       && !empty.Ok && keptModel == "m" && typed.Ok && afterTyped == "made-up-key-43");
            }
            finally
            {
                SecretBox.Protector = was;
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
