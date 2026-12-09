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

        // the first start writes the system's language through Update: only an empty UiLanguage is filled in, other
        // settings stay, a saved choice is left as it is, and saves from other threads meanwhile are not lost
        await Check("settings: Update fills only an empty language, keeps the rest and loses no save made meanwhile", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "settings-update-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "settings.json");
            try
            {
                SettingsStore.Save(path, new AppSettings { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", UseGpu = true });
                var filled = SettingsStore.Update(path, s => string.IsNullOrWhiteSpace(s.UiLanguage) ? s with { UiLanguage = "zh" } : null);
                var before = File.ReadAllBytes(path);
                var left = SettingsStore.Update(path, s => string.IsNullOrWhiteSpace(s.UiLanguage) ? s with { UiLanguage = "en" } : null);
                var untouched = before.AsSpan().SequenceEqual(File.ReadAllBytes(path));
                var read = SettingsStore.Load(path);

                // a counter kept in one setting, raised 200 times on four threads while another thread sets the
                // language again and again: no raise is lost, the other settings stay
                SettingsStore.Update(path, s => s with { OllamaModel = "0" });
                var flips = 0;
                var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
                {
                    for (var i = 0; i < 50; i++)
                    {
                        SettingsStore.Update(path, s => s with { OllamaModel = (int.Parse(s.OllamaModel) + 1).ToString() });
                        Interlocked.Increment(ref flips);
                    }
                }));
                var language = Task.Run(() => { for (var i = 0; i < 50; i++) SettingsStore.Update(path, s => s with { UiLanguage = i % 2 == 0 ? "en" : "zh" }); });
                await Task.WhenAll(workers.Append(language));
                var final = SettingsStore.Load(path);
                Console.WriteLine($"      filled {filled.UiLanguage}; second call left it {left.UiLanguage} (file untouched {untouched}); kept {read.LocalModelSource}/{read.UseGpu}; counter {final.OllamaModel} after {flips} updates, lang {final.UiLanguage}");
                return filled.UiLanguage == "zh" && left.UiLanguage == "zh" && untouched && read.UiLanguage == "zh"
                       && read.LocalModelSource == "ollama" && read.UseGpu && final.OllamaModel == "200" && final.UiLanguage == "zh" && final.UseGpu;
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { /* temp */ }
            }
        });
    }
}
