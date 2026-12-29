using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>Design 50, C13: the old desktop host's "save and reconnect" never pairs the file's old key text with a new address.</summary>
    private static async Task OldHostChecksAsync()
    {
        await Check("old host (design 50, C13): a new cloud address drops the file's key text; the same address keeps it", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cc-c13-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                Directory.CreateDirectory(folder);
                const string Unreadable = "dpapi1:made-up-key-text-50c13-this-computer-cannot-open";
                // what the old window holds after loading a key sealed on another Windows account: no plain key, the file's text kept
                var before = new AppSettings
                {
                    CloudBaseUrl = "https://a.example/v1", CloudModel = "made-up-model", CloudApiKey = null, CloudApiKeyStored = Unreadable,
                };

                var moved = OldHostSettings.Apply(before, "http://127.0.0.1:11434", "qwen2.5:3b", "", "https://b.example/v1", "made-up-model", "");
                var movedPath = Path.Combine(folder, "moved.json");
                SettingsStore.Save(movedPath, moved);
                var movedText = File.ReadAllText(movedPath);

                var kept = OldHostSettings.Apply(before, "http://127.0.0.1:11434", "qwen2.5:3b", "", " https://a.example/v1 ", "made-up-model", "");
                var keptPath = Path.Combine(folder, "kept.json");
                SettingsStore.Save(keptPath, kept);
                var keptText = File.ReadAllText(keptPath);

                var ok = moved.CloudApiKeyStored is null && !movedText.Contains("made-up-key-text-50c13", StringComparison.Ordinal)
                         && movedText.Contains("b.example", StringComparison.Ordinal)
                         && kept.CloudApiKeyStored == Unreadable && keptText.Contains("made-up-key-text-50c13", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      moved stored={moved.CloudApiKeyStored ?? "null"} in file={movedText.Contains("made-up-key-text-50c13")}; kept stored={kept.CloudApiKeyStored ?? "null"} in file={keptText.Contains("made-up-key-text-50c13")}");
                return Task.FromResult(ok);
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }
}
