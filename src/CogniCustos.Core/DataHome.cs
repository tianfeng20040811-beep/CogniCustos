using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Design 50, C9: what a start does about data found from an earlier copy of the app.</summary>
public enum OldDataStep
{
    /// <summary>There is none, or this data folder is in use already.</summary>
    None,

    /// <summary>The student has not been asked yet.</summary>
    Ask,

    BringOver,

    StartFresh,
}

/// <summary>What <see cref="DataHome.Prepare"/> decided: where the data is, and whether it moved.</summary>
public sealed record DataHomeResult(string Root, bool Migrated, string? MovedFrom, string? Warning)
{
    /// <summary>Design 39, Z13b: said at start when the data of an earlier version was copied in.</summary>
    public string? Notice { get; init; }
}

/// <summary>
/// Where the app keeps its data.
///
/// The folder is fixed per Windows user (<c>%LOCALAPPDATA%\CogniCustos</c>), so replacing the
/// program — unzipping a new version into a new folder — never touches the settings, the database
/// or the saved portal session. Before this, the data sat next to the exe, which is why every
/// update started from scratch.
///
/// A data folder left next to the program (the old layout) is copied over once, on first start, when the
/// student says so (design 50, C9). It is copied rather than moved: if anything goes wrong the old folder is still there, and a
/// marker file in the new folder records where it came from.
///
/// Every copy goes into a staging folder first and only then into place, so a copy that stops half way
/// leaves nothing behind: the first-start copy is tried again at the next start, and "apply and copy"
/// can simply be pressed again (01 section 6 of the 12-05 designs).
/// </summary>
public static class DataHome
{
    public const string FolderName = "CogniCustos";
    public const string MarkerFileName = "migrated-from.txt";

    /// <summary>Design 39, Z13b: left in the old folder after a copy (time and where to), so the same copy is not made twice.</summary>
    public const string MovedFileName = "moved.txt";

    /// <summary>Where a copy is put together before it moves into place; removed whether it worked or not.</summary>
    public const string StagingFolderName = ".copying";

    /// <summary>
    /// Design 50, C9: a command run before the window has asked about old data works in this folder, so the data folder
    /// still counts as new and the window asks at its first start. Removed at that start, whatever the answer.
    /// </summary>
    public const string NotAskedFolderName = ".not-asked";

    /// <summary>Set to a folder to run on a different home (tests, portable use).</summary>
    public const string RootVariable = "COGNICUSTOS_HOME";

    /// <summary>For tests of the first start: the per-user folder is this one instead (unlike <see cref="RootVariable"/>, old data is looked for).</summary>
    public const string DefaultVariable = "COGNICUSTOS_DEFAULT_HOME";

    public static string Default() =>
        Environment.GetEnvironmentVariable(DefaultVariable) is { Length: > 0 } test
            ? Path.GetFullPath(test)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), FolderName);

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
    /// Design 50, C9: whether to ask, to copy or to leave the old data where it is. <paramref name="explicitHome"/> is a data
    /// folder named by an argument or COGNICUSTOS_HOME (never copied into); <paramref name="newIsEmpty"/> is
    /// <see cref="IsEmptyData"/> of the folder this start uses; <paramref name="bringOver"/> is the student's answer, null before it.
    /// </summary>
    public static OldDataStep NextStep(bool explicitHome, bool newIsEmpty, string? oldData, bool? bringOver) =>
        explicitHome || !newIsEmpty || string.IsNullOrWhiteSpace(oldData) ? OldDataStep.None
        : bringOver switch { null => OldDataStep.Ask, true => OldDataStep.BringOver, false => OldDataStep.StartFresh };

    /// <summary>
    /// Makes sure <paramref name="root"/> exists, and copies <paramref name="legacyRoot"/> into it
    /// when the new folder has no data yet and the old one does. <paramref name="progress"/> gets 0..1 by bytes.
    /// </summary>
    public static DataHomeResult Prepare(string root, string? legacyRoot = null, Action<string>? log = null, IProgress<double>? progress = null)
    {
        root = Path.GetFullPath(root);
        Directory.CreateDirectory(root);
        var staging = Path.Combine(root, StagingFolderName);
        TryDeleteFolder(staging); // what a copy that did not finish left last time
        TryDeleteFolder(Path.Combine(root, NotAskedFolderName));

        if (string.IsNullOrWhiteSpace(legacyRoot)) return new DataHomeResult(root, false, null, null);

        legacyRoot = Path.GetFullPath(legacyRoot);
        if (SameFolder(root, legacyRoot) || !LooksLikeData(legacyRoot) || !IsEmptyData(root))
            return new DataHomeResult(root, false, null, null);

        try
        {
            // all or nothing: the copy is put together aside and moved in only once it is complete, so a
            // copy that fails leaves the new home empty and the next start tries again
            CopyFolder(legacyRoot, staging, progress);
            MoveContents(staging, root);
            TryDeleteFolder(staging);
            File.WriteAllText(Path.Combine(root, MarkerFileName),
                $"{DateTimeOffset.Now:O}{Environment.NewLine}from: {legacyRoot}{Environment.NewLine}");
            log?.Invoke($"data moved from {legacyRoot} to {root}");
            try
            {
                File.WriteAllText(Path.Combine(legacyRoot, MovedFileName),
                    $"{DateTimeOffset.Now:O}{Environment.NewLine}to: {root}{Environment.NewLine}");
            }
            catch (Exception)
            {
                // a read-only old folder is not a failed copy (Z13b, R2)
            }

            return new DataHomeResult(root, true, legacyRoot, null)
            {
                Notice = PromptLanguage.L($"已把旧版本的数据复制过来：{legacyRoot}。旧文件夹没有删。",
                    $"The data of an earlier version was copied from {legacyRoot}. The old folder was not removed.",
                    $"Data versi terdahulu telah disalin daripada {legacyRoot}. Folder lama tidak dibuang."),
            };
        }
        catch (Exception ex)
        {
            TryDeleteFolder(staging);
            log?.Invoke("data move failed: " + ex.GetType().Name);
            return new DataHomeResult(root, false, null, PromptLanguage.L(
                $"旧版本的数据这次没能复制过来，下次启动会再试一次；原来的数据还在 {legacyRoot}。",
                $"The data of the earlier version could not be copied this time; the next start tries again. It is still at {legacyRoot}.",
                $"Data versi terdahulu tidak dapat disalin kali ini; aplikasi akan mencuba lagi apabila dimulakan pada kali berikutnya. Data itu masih di {legacyRoot}."));
        }
    }

    /// <summary>
    /// Finds a data folder left by an earlier run: next to the program, or beside it in a sibling
    /// folder of an earlier version (<c>…\CogniCustos-ver1.0.4-win-x64\data</c>). The newest one
    /// wins, so unzipping a new release into a new folder still finds the old data.
    /// </summary>
    public static string? FindLegacyData(string programFolder, string? destination = null)
    {
        programFolder = Path.GetFullPath(programFolder);
        var candidates = new List<string>();
        // design 39, Z13b: a folder already copied to this very data folder is not copied again (a copy to another
        // place, such as another computer or account, still is)
        bool Fresh(string folder) => destination is null || MovedTo(folder) is not { } to || !SameFolder(to, Path.GetFullPath(destination));

        var beside = Path.Combine(programFolder, "data");
        if (LooksLikeData(beside) && Fresh(beside)) candidates.Add(beside);

        var parent = Directory.GetParent(Path.TrimEndingDirectorySeparator(programFolder))?.FullName;
        if (parent is not null)
        {
            try
            {
                foreach (var sibling in Directory.EnumerateDirectories(parent))
                {
                    // Z13b, R3: the neighbour's name starts with CogniCustos ("someone-CogniCustos-old" is not ours)
                    if (!Path.GetFileName(sibling).StartsWith(FolderName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var data = Path.Combine(sibling, "data");
                    if (LooksLikeData(data) && Fresh(data)) candidates.Add(data);
                }
            }
            catch (Exception)
            {
                // an unreadable neighbour must not stop the app from starting
            }
        }

        // the program's own data folder first; among the neighbours, the one whose database was written
        // last (a folder's own time does not change when the database inside it is written)
        return candidates
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(folder => SameFolder(folder, beside))
            .ThenByDescending(LastUsed)
            .FirstOrDefault();
    }

    /// <summary>Where moved.txt in <paramref name="folder"/> says its data went; null when there is none or it cannot be read.</summary>
    private static string? MovedTo(string folder)
    {
        try
        {
            var path = Path.Combine(folder, MovedFileName);
            if (!File.Exists(path)) return null;
            var line = File.ReadLines(path).FirstOrDefault(l => l.StartsWith("to: ", StringComparison.Ordinal));
            return line is null ? null : line[4..].Trim();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>When the data in <paramref name="folder"/> was last written (UTC).</summary>
    public static DateTime LastUsed(string folder)
    {
        string[] files =
        [
            Path.Combine(folder, "state", "cognicustos.db"), Path.Combine(folder, "cognicustos.db"),
            Path.Combine(folder, "state", "settings.json"), Path.Combine(folder, "settings.json"),
        ];
        var times = files.Where(File.Exists).Select(File.GetLastWriteTimeUtc).ToList();
        return times.Count == 0 ? Directory.GetLastWriteTimeUtc(folder) : times.Max();
    }

    /// <summary>
    /// The configured data folder can be used: it is there and holds the database. When it is not (a drive
    /// not plugged in, a folder deleted, another disk on that letter), the app starts on the default
    /// folder instead of creating an empty one there.
    /// </summary>
    public static bool HoldsData(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            var full = Path.GetFullPath(folder);
            return Directory.Exists(full) && File.Exists(Path.Combine(full, "state", "cognicustos.db"));
        }
        catch (Exception)
        {
            return false;
        }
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
    /// untouched. The target must be empty (or not there yet); the copy is put together in a staging
    /// folder and moved in only when complete, so a failure leaves the target as it was and pressing
    /// again works. A database is copied through SQLite's backup, so a copy taken while the app runs is
    /// consistent. <paramref name="progress"/> gets 0..1 by bytes.
    /// </summary>
    public static DataHomeResult MoveData(string from, string to, Action<string>? log = null,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        from = Path.GetFullPath(from);
        to = Path.GetFullPath(to);

        if (SameFolder(from, to) || !Directory.Exists(from)) return new DataHomeResult(to, false, null, null);

        if (Inside(to, from))
            return new DataHomeResult(to, false, null, PromptLanguage.L(
                "新的数据文件夹不能放在现在的数据文件夹里面，没有复制。",
                "The new data folder cannot be inside the current one; nothing was copied."));

        var staging = Path.Combine(to, StagingFolderName);
        if (Directory.Exists(to) && Directory.EnumerateFileSystemEntries(to)
                .Any(e => !string.Equals(Path.GetFileName(e), StagingFolderName, StringComparison.OrdinalIgnoreCase)))
            return new DataHomeResult(to, false, null, PromptLanguage.L(
                "这个文件夹里已经有东西，没有复制。请选一个空文件夹。",
                "That folder is not empty, so nothing was copied. Choose an empty folder."));

        try
        {
            Directory.CreateDirectory(to);
            TryDeleteFolder(staging);
            CopyFolder(from, staging, progress, ct);
            MoveContents(staging, to);
            TryDeleteFolder(staging);
            log?.Invoke($"data copied from {from} to {to}");
            return new DataHomeResult(to, true, from, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            TryDeleteFolder(staging);
            return new DataHomeResult(to, false, null, PromptLanguage.L(
                "已取消，没有复制，也没有换数据文件夹。", "Cancelled. Nothing was copied and the data folder is unchanged."));
        }
        catch (Exception ex)
        {
            TryDeleteFolder(staging);
            log?.Invoke("data copy failed: " + ex.GetType().Name);
            return new DataHomeResult(to, false, null, PromptLanguage.L(
                $"数据没能复制过去，新文件夹里没有留下复制了一半的文件；数据文件夹没有换，原来的数据还在 {from}。",
                $"The data could not be copied; no half copy was left in the new folder. The data folder is unchanged and the data is still at {from}.",
                $"Data tidak dapat disalin; tiada salinan separuh siap yang tertinggal dalam folder baharu. Folder data tidak berubah dan data masih di {from}."));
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

    /// <summary>The same folder, whatever the case or a closing backslash; false when one of them is not a path.</summary>
    public static bool Same(string a, string b)
    {
        try { return SameFolder(a, b); }
        catch (Exception) { return false; }
    }

    internal static bool SameFolder(string a, string b) =>
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Folders in the data folder that are not data and are never copied. portal-profile is the school
    /// portal's sign-in window (WebView2PortalLogin.ProfileFolderName): it stays at its fixed place, holds the
    /// live sign-in and may be in use, and 退出并清除 deletes only that one folder, so a copy would outlive it.
    /// in-use holds the marks of the computers that have this very folder open (<see cref="DataFolderUse"/>).
    /// updates holds downloaded versions of the program, up to a gigabyte or more each; they are always looked for at the fixed place.
    /// </summary>
    public static IReadOnlyList<string> NotDataFolders { get; } = ["portal-profile", "portal-cookies.bin", DataFolderUse.FolderName, UpdateService.FolderName];

    /// <param name="skip">Design 49, 5-4: files that stay behind, by their path below <paramref name="from"/>.</param>
    internal static void CopyFolder(string from, string to, IProgress<double>? progress, CancellationToken ct = default,
        Func<string, bool>? skip = null)
    {
        var files = new List<(string File, string Relative, long Size)>();
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            var top = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (NotDataFolders.Contains(top, StringComparer.OrdinalIgnoreCase)) continue;
            if (top.Equals(StagingFolderName, StringComparison.OrdinalIgnoreCase) || top.Equals(NotAskedFolderName, StringComparison.OrdinalIgnoreCase)) continue;
            // the journal belongs to the open database; the backup below takes a consistent copy instead
            if (file.EndsWith(".db-journal", StringComparison.OrdinalIgnoreCase)) continue;
            if (skip?.Invoke(relative) == true) continue;
            files.Add((file, relative, new FileInfo(file).Length));
        }

        var total = Math.Max(1L, files.Sum(f => f.Size));
        long done = 0;
        progress?.Report(0);
        Directory.CreateDirectory(to);
        foreach (var (file, relative, size) in files)
        {
            ct.ThrowIfCancellationRequested();
            var target = Path.Combine(to, relative);
            var folder = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            CopyOne(file, target);
            done += size;
            progress?.Report(Math.Min(1.0, (double)done / total));
        }
    }

    /// <summary>
    /// One file. A database goes through SQLite's online backup, which is consistent even while the app has it
    /// open; anything that is not a readable database is copied byte for byte.
    /// </summary>
    private static void CopyOne(string file, string target)
    {
        if (file.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using (var source = new SqliteConnection(new SqliteConnectionStringBuilder
                       { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
                using (var copy = new SqliteConnection(new SqliteConnectionStringBuilder
                       { DataSource = target, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString()))
                {
                    source.Open();
                    copy.Open();
                    source.BackupDatabase(copy);
                }

                return;
            }
            catch (SqliteException)
            {
                // not a database after all (or an unreadable one): fall back to the plain copy below
                try { if (File.Exists(target)) File.Delete(target); } catch (IOException) { }
            }
        }

        File.Copy(file, target, overwrite: false);
    }

    /// <summary>
    /// Moves what the staging folder holds into <paramref name="to"/>: a folder that is not there yet moves
    /// whole, one that is there is merged file by file; a file already there is kept (never overwritten).
    /// </summary>
    internal static void MoveContents(string staging, string to)
    {
        foreach (var directory in Directory.EnumerateDirectories(staging))
        {
            var target = Path.Combine(to, Path.GetFileName(directory));
            if (!Directory.Exists(target)) Directory.Move(directory, target);
            else MoveContents(directory, target);
        }

        foreach (var file in Directory.EnumerateFiles(staging))
        {
            var target = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(target)) File.Move(file, target);
        }
    }

    /// <summary><paramref name="inner"/> is <paramref name="outer"/> or a folder below it.</summary>
    internal static bool Inside(string inner, string outer)
    {
        var a = Path.TrimEndingDirectorySeparator(Path.GetFullPath(inner)) + Path.DirectorySeparatorChar;
        var b = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outer)) + Path.DirectorySeparatorChar;
        return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
    }

    internal static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception)
        {
            // a folder still in use is removed at the next start
        }
    }
}
