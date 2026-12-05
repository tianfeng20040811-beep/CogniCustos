namespace CogniCustos.Core;

/// <summary>What <see cref="DataHome.Prepare"/> decided: where the data is, and whether it moved.</summary>
public sealed record DataHomeResult(string Root, bool Migrated, string? MovedFrom, string? Warning);

/// <summary>
/// Where the app keeps its data.
///
/// The folder is fixed per Windows user (<c>%LOCALAPPDATA%\CogniCustos</c>), so replacing the
/// program — unzipping a new version into a new folder — never touches the settings, the database
/// or the saved portal session. Before this, the data sat next to the exe, which is why every
/// update started from scratch.
///
/// A data folder left next to the program (the old layout) is copied over once, on first start.
/// It is copied rather than moved: if anything goes wrong the old folder is still there, and a
/// marker file in the new folder records where it came from.
/// </summary>
public static class DataHome
{
    public const string FolderName = "CogniCustos";
    public const string MarkerFileName = "migrated-from.txt";

    /// <summary>Set to a folder to run on a different home (tests, portable use).</summary>
    public const string RootVariable = "COGNICUSTOS_HOME";

    public static string Default() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

    /// <summary>Argument first, then the environment variable, then the per-user default.</summary>
    public static string Resolve(string? overrideRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideRoot)) return Path.GetFullPath(overrideRoot);

        var fromEnvironment = Environment.GetEnvironmentVariable(RootVariable);
        return string.IsNullOrWhiteSpace(fromEnvironment)
            ? Default()
            : Path.GetFullPath(fromEnvironment);
    }

    /// <summary>
    /// Makes sure <paramref name="root"/> exists, and copies <paramref name="legacyRoot"/> into it
    /// when the new folder has no data yet and the old one does.
    /// </summary>
    public static DataHomeResult Prepare(string root, string? legacyRoot = null, Action<string>? log = null)
    {
        root = Path.GetFullPath(root);
        Directory.CreateDirectory(root);

        if (string.IsNullOrWhiteSpace(legacyRoot)) return new DataHomeResult(root, false, null, null);

        legacyRoot = Path.GetFullPath(legacyRoot);
        if (SameFolder(root, legacyRoot) || !LooksLikeData(legacyRoot) || !IsEmptyData(root))
            return new DataHomeResult(root, false, null, null);

        try
        {
            CopyFolder(legacyRoot, root);
            File.WriteAllText(Path.Combine(root, MarkerFileName),
                $"{DateTimeOffset.Now:O}{Environment.NewLine}from: {legacyRoot}{Environment.NewLine}");
            log?.Invoke($"data moved from {legacyRoot} to {root}");
            return new DataHomeResult(root, true, legacyRoot, null);
        }
        catch (Exception ex)
        {
            log?.Invoke("data move failed: " + ex.Message);
            return new DataHomeResult(root, false, null, PromptLanguage.L(
                $"旧数据目录里的内容没能复制过来（{ex.Message}）；原目录仍保留在 {legacyRoot}。",
                $"The old data folder could not be copied ({ex.Message}); it is still at {legacyRoot}."));
        }
    }

    /// <summary>
    /// Finds a data folder left by an earlier run: next to the program, or beside it in a sibling
    /// folder of an earlier version (<c>…\CogniCustos-ver1.0.4-win-x64\data</c>). The newest one
    /// wins, so unzipping a new release into a new folder still finds the old data.
    /// </summary>
    public static string? FindLegacyData(string programFolder)
    {
        programFolder = Path.GetFullPath(programFolder);
        var candidates = new List<string>();

        var beside = Path.Combine(programFolder, "data");
        if (LooksLikeData(beside)) candidates.Add(beside);

        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(programFolder))?.FullName;
        if (parent is not null)
        {
            try
            {
                foreach (var sibling in Directory.EnumerateDirectories(parent))
                {
                    if (!Path.GetFileName(sibling).Contains(FolderName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var data = Path.Combine(sibling, "data");
                    if (LooksLikeData(data)) candidates.Add(data);
                }
            }
            catch (Exception)
            {
                // an unreadable neighbour must not stop the app from starting
            }
        }

        return candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(folder => Directory.GetLastWriteTimeUtc(folder))
            .FirstOrDefault();
    }

    /// <summary>
    /// Where the data goes: the folder the person configured, or <c>&lt;config&gt;\data</c>.
    /// The settings and the login session always stay in the config folder; only the big things
    /// (database, knowledge base, models, downloaded material) follow this.
    /// </summary>
    public static string ResolveDataRoot(string configRoot, string? configured) =>
        string.IsNullOrWhiteSpace(configured)
            ? Path.GetFullPath(configRoot)
            : Path.GetFullPath(configured);

    /// <summary>
    /// Copies the data to another folder (a different drive, typically). The old folder is left
    /// untouched, so switching back is only a setting change.
    /// </summary>
    public static DataHomeResult MoveData(string from, string to, Action<string>? log = null)
    {
        from = Path.GetFullPath(from);
        to = Path.GetFullPath(to);

        if (SameFolder(from, to) || !Directory.Exists(from)) return new DataHomeResult(to, false, null, null);

        Directory.CreateDirectory(to);
        try
        {
            CopyFolder(from, to);
            log?.Invoke($"data copied from {from} to {to}");
            return new DataHomeResult(to, true, from, null);
        }
        catch (Exception ex)
        {
            log?.Invoke("data copy failed: " + ex.Message);
            return new DataHomeResult(to, false, null, PromptLanguage.L(
                $"数据没能复制过去（{ex.Message}）；原目录仍在 {from}。",
                $"The data could not be copied ({ex.Message}); it is still at {from}."));
        }
    }

    /// <summary>A folder that holds an app's data: settings or the database in <c>state/</c>.</summary>
    public static bool LooksLikeData(string folder)
    {
        if (!Directory.Exists(folder)) return false;
        return File.Exists(Path.Combine(folder, "state", "settings.json"))
               || File.Exists(Path.Combine(folder, "state", "cognicustos.db"))
               || File.Exists(Path.Combine(folder, "settings.json"))
               || File.Exists(Path.Combine(folder, "cognicustos.db"));
    }

    /// <summary>Nothing has been written yet (no settings, no database, no state folder).</summary>
    public static bool IsEmptyData(string folder) =>
        !LooksLikeData(folder) && !Directory.Exists(Path.Combine(folder, "state"));

    private static bool SameFolder(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Folders in the data folder that are not data and are never copied. portal-profile is the school
    /// portal's sign-in window (WebView2PortalLogin.ProfileFolderName): it stays at its fixed place, holds the
    /// live sign-in and may be in use, and 退出并清除 deletes only that one folder, so a copy would outlive it.
    /// </summary>
    public static IReadOnlyList<string> NotDataFolders { get; } = ["portal-profile", "portal-cookies.bin"];

    private static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            var top = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (NotDataFolders.Contains(top, StringComparer.OrdinalIgnoreCase)) continue;

            var target = Path.Combine(to, relative);

            // a database file must not be copied while it is open elsewhere; the copy below is a
            // plain byte copy, and the app has not opened anything yet at this point
            var folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            File.Copy(file, target, overwrite: false);
        }
    }
}
