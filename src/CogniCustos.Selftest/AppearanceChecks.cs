using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 49, 5-1: the colours and the brightness in the settings file, and their page of the guide.</summary>
internal static partial class Program
{
    private static async Task AppearanceChecksAsync()
    {
        await Check("appearance (49 5-1): the choice is kept, an old settings file has none, and how-to questions find its page in both languages", () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "appearance-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                Directory.CreateDirectory(own);
                var problems = new List<string>();
                var file = Path.Combine(own, "settings.json");
                File.WriteAllText(file, "{ \"UiLanguage\": \"en\" }");
                var old = SettingsStore.Load(file);
                if (old.Theme is not null || old.Brightness != 0) problems.Add($"an old file reads as {old.Theme}, {old.Brightness}");
                SettingsStore.Update(file, s => s with { Theme = "dark", Brightness = 75 });
                var kept = SettingsStore.Load(file);
                if (kept is not { Theme: "dark", Brightness: 75, UiLanguage: "en" }) problems.Add($"kept as {kept.Theme}, {kept.Brightness}, {kept.UiLanguage}");

                var rt = CogniCustosRuntime.Create(Path.Combine(own, "data"));
                string Top(string q) => rt.Manual.SearchGuide(q).FirstOrDefault()?.Id ?? "none";
                foreach (var q in new[]
                         {
                             "怎么换成深色", "有没有夜间模式", "界面太亮了怎么调暗", "怎么把颜色换回浅色",
                             "How do I turn on dark mode?", "The window is too bright, how do I dim it?", "How do I change the colours back to light?",
                         })
                    if (Top(q) != "appearance") problems.Add($"{q} -> {Top(q)}");
                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        });
    }
}
