using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>检查更新: the window has a sentence for every way the core can end (the UI project does not reference the core).</summary>
internal static partial class SelfCheck
{
    private static bool UpdateStateChecks()
    {
        var core = Enum.GetNames<UpdateState>().Order(StringComparer.Ordinal).ToList();
        var page = Enum.GetNames<UpdateStep>().Order(StringComparer.Ordinal).ToList();
        var ok = core.SequenceEqual(page) && UpdateService.CurrentVersion() is not ("0.0.0" or "1.0.0");
        Console.WriteLine($"updates : {(ok ? "PASS" : "FAIL")} (this is {UpdateService.CurrentVersion()}; {core.Count} endings, {page.Count} on the page)");
        return StartupSentenceChecks() & SettingsLostChecks() & OneWindowChecks() & ok;
    }

    /// <summary>Review item 14 (12-23): a second start on the same data finds the first one, on other data it opens, and a first one that is closing or silent does not leave the student with nothing.</summary>
    private static bool OneWindowChecks()
    {
        var name = OneWindow.NameFor(Path.Combine(Scratch.Root, "cc-one-" + Guid.NewGuid().ToString("N")[..6]));
        var shown = 0;
        var first = OneWindow.Take(name, TimeSpan.Zero, out var mine);
        var starting = OneWindow.Take(name, TimeSpan.FromSeconds(2), out _);   // no window yet: the first is still opening it
        mine!.Front = done => { shown++; done(); };
        var second = OneWindow.Take(name, TimeSpan.FromSeconds(2), out var none);
        mine.Front = _ => { };                                                 // a window that hangs
        var silent = OneWindow.Take(name, TimeSpan.FromMilliseconds(600), out _);
        var elsewhere = OneWindow.Take(name + "x", TimeSpan.Zero, out var other);
        _ = Task.Run(async () => { await Task.Delay(700).ConfigureAwait(false); mine.Dispose(); });
        var closing = OneWindow.Take(name, TimeSpan.FromSeconds(5), out var next);
        other?.Dispose();
        next?.Dispose();
        var same = OneWindow.NameFor(@"C:\Made-Up\") == OneWindow.NameFor(@"c:\made-up") && OneWindow.NameFor(@"C:\a") != OneWindow.NameFor(@"C:\b");
        var ok = first == SecondStart.Free && starting == SecondStart.Shown && second == SecondStart.Shown && shown == 1 && none is null && silent == SecondStart.Silent
                 && elsewhere == SecondStart.Free && closing == SecondStart.Free && next is not null && same;
        Console.WriteLine($"one window: {(ok ? "PASS" : "FAIL")} (first {first}, while it opens {starting}, second {second} shown {shown}, hung {silent}, other data {elsewhere}, the first closing {closing}, names {same})");
        return ok;
    }

    /// <summary>Review item 9 (12-23): a damaged settings file is said at the start, and the folder with the student's data can be chosen again.</summary>
    private static bool SettingsLostChecks()
    {
        var home = Path.Combine(Scratch.Root, "cc-lost-" + Guid.NewGuid().ToString("N")[..6]);
        var before = AppRuntime.StartupNotices.ToList();
        try
        {
            var old = Path.Combine(home, "old");
            _ = CogniCustosRuntime.Create(Path.Combine(home, "other"), old); // where the data really is
            var now = Path.Combine(home, "now");
            Directory.CreateDirectory(Path.Combine(now, "state"));
            File.WriteAllText(Path.Combine(now, "state", "settings.json"), "{ \"DataRoot\": ");
            AppRuntime.StartupNotices.Clear();
            var (runtime, _) = AppRuntime.Build(now, borrowLocalModel: false);
            var said = string.Join(" | ", AppRuntime.StartupNotices);
            var kept = Directory.GetFiles(Path.Combine(now, "state"), "settings.broken-*.json").Select(Path.GetFileName).ToList();
            var source = new RuntimeShellDataSource(runtime);
            bool HasData(string path) => source.LookAtDataFolder(path).Kind == CogniCustos.Ui.ViewModels.DataFolderKind.HasData;
            var found = HasData(old) && !HasData(now) && !HasData(home) && !HasData("old");
            var same = source.ChangeDataRoot(now) is { Length: > 0 };
            var used = source.UseDataFolder(home) is not null && source.UseDataFolder(old) is null && SettingsStore.Load(runtime.SettingsPath).DataRoot == old;
            var ok = kept.Count == 1 && said.Contains(kept[0]!) && found && same && used;
            Console.WriteLine($"lost     : {(ok ? "PASS" : "FAIL")} (kept {kept.Count}, said {said.Contains(kept.FirstOrDefault() ?? "?")}, found {found}, the folder in use {same}, used {used})");
            return ok;
        }
        finally
        {
            AppRuntime.StartupNotices.Clear();
            AppRuntime.StartupNotices.AddRange(before);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(home, true); } catch { }
        }
    }

    /// <summary>12-23: a database from a newer version. The copy from before the upgrade is spoken of only when it is there and this version can open it.</summary>
    private static bool StartupSentenceChecks()
    {
        var before = Localizer.Current;
        var state = Path.Combine(Path.GetTempPath(), "cc-toonew-" + Guid.NewGuid().ToString("N")[..6], "state");
        try
        {
            if (Avalonia.Application.Current is null)
            {
                Program.BuildAvaloniaApp().SetupWithoutStarting(); // the interface texts, as in SelfCheck.Portal.cs
                SynchronizationContext.SetSynchronizationContext(null);
            }

            var refused = new DatabaseTooNewException(SqliteSchema.Version + 1, SqliteSchema.Version, Path.Combine(state, DatabaseBackups.DatabaseName));
            var folder = DatabaseBackups.Folder(refused.DatabaseFile!);
            var all = true;
            foreach (var language in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(language);
                var without = StartupFailure.Say(refused, @"D:\made-up");
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, $"cognicustos-v{SqliteSchema.Version}-2026-12-20.db"), "x");
                var with = StartupFailure.Say(refused, @"D:\made-up");
                var other = StartupFailure.Say(null, @"D:\made-up");
                Directory.Delete(folder, true);
                var ok = Localizer.HasKey("Startup.TooNew.Backup") && without.BackupFolder is null && !without.Sentence.Contains("backup")
                         && !(without.Sentence + with.Sentence + other.Sentence).Contains('{') && with.BackupFolder == folder
                         && with.Sentence.StartsWith(without.Sentence, StringComparison.Ordinal) && with.Sentence.Contains(folder) && with.Sentence.Contains("2026-12-20")
                         && other.BackupFolder is null && other.Sentence.Contains(@"D:\made-up");
                Console.WriteLine($"too new : {(ok ? "PASS" : "FAIL")} ({with.Sentence.Replace(Environment.NewLine, " ").Replace(folder, "<folder>").Replace(refused.DatabaseFile!, "<file>")})");
                all &= ok;
            }

            return all;
        }
        finally
        {
            Localizer.SetLanguage(before);
            try { Directory.Delete(Path.GetDirectoryName(state)!, true); } catch { }
        }
    }
}
