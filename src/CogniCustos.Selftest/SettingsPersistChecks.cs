using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// User test 12-06 (round 2): the interface language was Chinese, the app was closed and opened again, and it
/// was English. A settings file read while another part of the app writes it must never come back as "nothing
/// saved": that start-up falls back to the defaults (English, the built-in model, ...), and the next save then
/// writes those defaults over every choice.
/// </summary>
internal static partial class Program
{
    private static async Task SettingsPersistChecksAsync()
    {
        await Check("settings: reading while another thread saves never sees an empty or default file", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "settings-race-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "settings.json");
            try
            {
                SettingsStore.Save(path, new AppSettings { UiLanguage = "zh", LocalModelSource = "ollama" });
                var lost = 0;
                var failed = 0;
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));

                // the window saves (language, a switch) while background work (daily read, warm-up) reads
                var writer = Task.Run(() =>
                {
                    var i = 0;
                    while (!stop.IsCancellationRequested)
                    {
                        try { SettingsStore.Save(path, SettingsStore.Load(path) with { LastFetchDate = $"2026-12-{i++ % 28 + 1:00}" }); }
                        catch (Exception) { Interlocked.Increment(ref failed); }
                    }
                });
                var readers = Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
                {
                    while (!stop.IsCancellationRequested)
                    {
                        try
                        {
                            var s = SettingsStore.Load(path);
                            if (s.UiLanguage != "zh" || s.LocalModelSource != "ollama") Interlocked.Increment(ref lost);
                        }
                        catch (Exception) { Interlocked.Increment(ref failed); }
                    }
                })).ToArray();
                await Task.WhenAll(readers.Append(writer));

                var after = SettingsStore.Load(path);
                var broken = Directory.GetFiles(dir, "*.broken-*").Length;
                Console.WriteLine($"      lost={lost} failed={failed} broken-copies={broken} lang={after.UiLanguage}");
                return lost == 0 && failed == 0 && broken == 0 && after.UiLanguage == "zh";
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* temp */ }
            }
        });
    }
}
