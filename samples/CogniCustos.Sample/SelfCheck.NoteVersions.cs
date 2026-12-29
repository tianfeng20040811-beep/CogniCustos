using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 47, 3-5 and 53 #18 through the real data source, on a made-up data folder: with the data file read-only, using an
/// earlier version, deleting one, saving a note and saving the guidance each say so in the program's own words and change
/// nothing; written again, the same calls work. With only SANDBOX.md held by another program the save is in, so nothing is said.
/// </summary>
internal static partial class SelfCheck
{
    private static bool NoteVersionChecks(string root)
    {
        var problems = new List<string>();
        var database = string.Empty;
        try
        {
            var home = Path.Combine(root, "note-versions");
            var runtime = CogniCustosRuntime.Create(home);
            var source = new RuntimeShellDataSource(runtime);
            var store = (SandboxStore)runtime.Sandbox;
            store.WriteSectionAsync("brief", "first brief").GetAwaiter().GetResult();
            store.WriteSectionAsync("brief", "second brief").GetAwaiter().GetResult();
            source.SandboxSetGuidance("short answers");
            var failed = Localizer.Get("Sandbox.History.Failed");
            var notSaved = Localizer.Get("Sandbox.Error.Write");
            string Now() => string.Join(" | ", source.SandboxVersions("brief").Concat(source.SandboxVersions(SandboxStore.GuidanceSection)).Select(v => $"{v.Id} {v.Text}"));
            var old = source.SandboxVersions("brief").Single(v => v.Text == "first brief").Id;
            var before = Now();

            database = Directory.GetFiles(home, "cognicustos.db", SearchOption.AllDirectories).Single();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.SetAttributes(database, FileAttributes.ReadOnly);
            if (source.SandboxRestoreVersion("brief", old) != failed) problems.Add("using an old version did not say it failed");
            if (source.SandboxDeleteVersion("brief", old) != failed) problems.Add("deleting a version did not say it failed");
            if (source.SandboxEdit("brief", "my brief") != notSaved) problems.Add("saving a note did not say it was not saved");
            if (source.SandboxSetGuidance("long answers") != notSaved) problems.Add("saving the guidance did not say it was not saved");
            if (Now() != before) problems.Add("the versions changed");

            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.SetAttributes(database, FileAttributes.Normal);
            using (new FileStream(store.DocumentPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var said = source.SandboxRestoreVersion("brief", old);
                if (said is not null || store.Latest("brief")?.Text != "first brief") problems.Add($"with SANDBOX.md held: said \"{said}\", in use \"{store.Latest("brief")?.Text}\"");
            }

            if (source.SandboxEdit("brief", "my brief") is not null || !File.ReadAllText(store.DocumentPath).Contains("my brief"))
                problems.Add("the next save did not write SANDBOX.md again");
            if (source.SandboxDeleteVersion("brief", old) is not null) problems.Add("the delete still fails once the file can be written");
        }
        catch (Exception ex)
        {
            problems.Add($"{ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (database.Length > 0) File.SetAttributes(database, FileAttributes.Normal);
        }

        Console.WriteLine($"versions : data file read-only: said so four times, nothing changed; SANDBOX.md held: saved; {(problems.Count == 0 ? "no problem" : string.Join("; ", problems))}, ok {problems.Count == 0}");
        return problems.Count == 0;
    }
}
