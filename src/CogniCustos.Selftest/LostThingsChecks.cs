using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-23, course version review, items 9 and 10: settings that cannot be read, and texts that cannot be deleted (line Q).</summary>
internal static partial class Program
{
    private static async Task LostThingsChecksAsync()
    {
        async Task<bool> With(Func<string, Task<bool>> body)
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "lost-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(dir);
            try { return await body(dir); }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        await Check("settings: a damaged file means the settings of the last start, not the defaults; it is kept once and said", () => With(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            SettingsStore.Save(path, new AppSettings { UiLanguage = "zh", LocalModelSource = "ollama", DataRoot = @"D:\made-up-data" });
            var first = SettingsStore.Load(path); // the start: the copy is made here
            SettingsStore.Save(path, first with { PortalSeedUrl = "https://portal.example.invalid/my/" });
            var fine = SettingsStore.Trouble(path) is null;
            File.WriteAllText(path, File.ReadAllText(path)[..^3]); // the last brace is gone
            var after = SettingsStore.Load(path);
            _ = SettingsStore.Load(path);
            var kept = Directory.GetFiles(dir, "settings.broken-*.json");
            var said = SettingsStore.Trouble(path) is { FromCopy: true, Kept: { } name } && kept.Length == 1 && Path.GetFileName(kept[0]) == name;
            SettingsStore.Update(path, s => s with { UiLanguage = "en" }); // the next choice is written over the damaged file, with everything else
            var saved = SettingsStore.Load(path);
            Console.WriteLine($"      fine {fine}; after {after.UiLanguage}/{after.LocalModelSource}/{after.DataRoot}; kept {kept.Length}, said {said}; saved {saved.UiLanguage}/{saved.DataRoot}");
            return Task.FromResult(fine && after is { UiLanguage: "zh", LocalModelSource: "ollama", DataRoot: @"D:\made-up-data", PortalSeedUrl: null } && said
                                   && saved is { UiLanguage: "en", DataRoot: @"D:\made-up-data" });
        }));

        await Check("settings: damaged with no earlier start means the defaults, and that is said too; an empty file counts as damaged", () => With(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            File.WriteAllText(path, string.Empty);
            var got = SettingsStore.Load(path);
            var trouble = SettingsStore.Trouble(path);
            Console.WriteLine($"      {trouble}");
            return Task.FromResult(got.UiLanguage is null && trouble is { FromCopy: false, Kept: not null });
        }));

        await Check("settings: a file another program holds is not damaged: the last start's settings, no copy kept, and the file is left as it is", () => With(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            SettingsStore.Save(path, new AppSettings { UiLanguage = "zh", DataRoot = @"D:\made-up-data" });
            _ = SettingsStore.Load(path);
            var text = File.ReadAllText(path);
            AppSettings got;
            var refused = false;
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                got = SettingsStore.Load(path);
                try { SettingsStore.Update(path, s => s with { UiLanguage = "en" }); }
                catch (IOException) { refused = true; }
            }

            var trouble = SettingsStore.Trouble(path);
            Console.WriteLine($"      {got.UiLanguage}, {trouble}");
            return Task.FromResult(refused && got is { UiLanguage: "zh", DataRoot: @"D:\made-up-data" } && trouble is { FromCopy: true, Kept: null }
                                   && Directory.GetFiles(dir, "*.broken-*").Length == 0 && File.ReadAllText(path) == text && SettingsStore.Load(path).UiLanguage == "zh");
        }));

        await Check("settings: a cloud key taken out does not stay in the copy of the last start", () => With(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            File.WriteAllText(path, """{ "CloudApiKey": "dpapi1:AAAA", "CloudModel": "made-up-model" }""");
            var loaded = SettingsStore.Load(path);
            var copy = Path.Combine(dir, SettingsStore.LastGoodName);
            var had = File.ReadAllText(copy).Contains("dpapi1", StringComparison.Ordinal);
            SettingsStore.Save(path, loaded with { CloudApiKey = null, CloudApiKeyStored = null });
            var left = Directory.GetFiles(dir).Any(f => File.ReadAllText(f).Contains("dpapi1", StringComparison.Ordinal));
            Console.WriteLine($"      in the copy {had}, left anywhere {left}");
            return Task.FromResult(had && !left);
        }));

        await Check("reader marks: saving while another program holds the file changes nothing, so the marks of the other files stay", () => With(dir =>
        {
            var store = new ReaderMarksStore(dir);
            store.Save("aaaa", new ReaderFileMarks(new Dictionary<int, string> { [2] = "Made-up name" }, [2]));
            var refused = false;
            using (new FileStream(store.FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                try { store.Save("bbbb", new ReaderFileMarks(new Dictionary<int, string>(), [1])); }
                catch (IOException) { refused = true; }
            }

            var kept = store.Get("aaaa", 5);
            Console.WriteLine($"      refused {refused}, still {kept.Names.Count} name and {kept.Flags.Count} flag");
            return Task.FromResult(refused && kept.Names.Count == 1 && kept.Flags.Count == 1);
        }));

        await Check("read text: a text file another program holds is not counted as cleared, stays listed, and goes with the next clear", () => With(dir =>
        {
            var rt = CogniCustosRuntime.Create(dir);
            var raw = (SqliteRawStore)rt.Raw;
            var one = raw.Put("email", "made-up", "Copper owls sing softly at dusk.");
            var two = raw.Put("email", "made-up", "Silver kettles wander east before noon.");
            var held = Path.Combine(dir, "state", raw.Get(two.Id)!.BytesPath!);
            ReadTextClearOutcome first;
            using (new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.Read)) first = rt.ClearReadText("(cleared)");
            var counted = rt.ReadTextStored().Total == 1 && raw.Get(one.Id) is null && raw.Get(two.Id) is not null && File.Exists(held);
            var second = rt.ClearReadText("(cleared)");
            Console.WriteLine($"      first {first.Cleared.Mails} cleared, {first.Left} left, listed {counted}; second {second.Cleared.Mails} cleared, {second.Left} left");
            return Task.FromResult(first is { Ok: true, Left: 1, Cleared.Mails: 1 } && counted && second is { Ok: true, Left: 0, Cleared.Mails: 1 } && !File.Exists(held)
                                   && rt.ReadTextStored().Total == 0);
        }));

        await Check("read text: a text file whose row is gone is removed at the next start; one just written and one with a row stay", () => With(dir =>
        {
            var rt = CogniCustosRuntime.Create(dir);
            var raw = (SqliteRawStore)rt.Raw;
            var row = Path.Combine(dir, "state", raw.Get(raw.Put("email", "made-up", "Copper owls sing softly at dusk.").Id)!.BytesPath!);
            var folder = Path.Combine(raw.Root, "zz");
            Directory.CreateDirectory(folder);
            var old = Path.Combine(folder, "old.txt");
            var fresh = Path.Combine(folder, "fresh.txt");
            File.WriteAllText(old, "left behind");
            File.WriteAllText(fresh, "its row is on its way");
            File.SetAttributes(old, FileAttributes.ReadOnly);
            File.SetAttributes(old, FileAttributes.Normal);
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddHours(-1));
            File.SetLastWriteTimeUtc(row, DateTime.UtcNow.AddHours(-1));
            _ = CogniCustosRuntime.Create(dir);
            Console.WriteLine($"      old there {File.Exists(old)}, fresh there {File.Exists(fresh)}, the one with a row there {File.Exists(row)}");
            return Task.FromResult(!File.Exists(old) && File.Exists(fresh) && File.Exists(row));
        }));
    }
}
