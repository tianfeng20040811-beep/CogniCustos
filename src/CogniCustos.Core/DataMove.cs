using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

public enum DataFolderState
{
    /// <summary>No CogniCustos database there.</summary>
    None,

    /// <summary>It can be used; an older one is upgraded when the program opens it.</summary>
    Ready,

    /// <summary>R6: a newer version of the program wrote it.</summary>
    TooNew,

    /// <summary>There is a database file, and it cannot be read.</summary>
    Unreadable,
}

/// <summary>Design 49, 5-4 R5: what a folder with data holds, read without changing it.</summary>
public sealed record DataFolderFacts(DataFolderState State, int Version = 0, int Events = 0, int Tasks = 0, int Materials = 0, DateTimeOffset? LastUsed = null);

/// <summary>R3: a file the records name outside the data folder. <paramref name="From"/>: the path in the records; <paramref name="File"/>: where it is now.</summary>
public sealed record MoveMaterial(string From, string File, long Bytes);

/// <summary>What goes along when the data moves to another computer, before anything is copied.</summary>
/// <param name="Listed">Files of an earlier move, already in <c>materials\</c>, with the path the new list keeps for them.</param>
/// <param name="Missing">Paths in the records whose file is nowhere; named to the student, not a failure.</param>
public sealed record DataMovePlan(string From, long DataBytes, IReadOnlyList<MoveMaterial> Materials, IReadOnlyList<MovedMaterial> Listed,
    IReadOnlyList<string> Missing)
{
    public long MaterialBytes => Materials.Sum(m => m.Bytes);
}

public enum DataMoveProblem
{
    None,
    Cancelled,

    /// <summary>The chosen place is the data folder in use, or inside it.</summary>
    Inside,

    /// <summary>Not enough room there.</summary>
    NoRoom,

    /// <summary>The folder cannot be made or written.</summary>
    CannotWrite,

    /// <summary>R4: the copy did not hold what the original holds.</summary>
    Mismatch,

    Failed,
}

/// <param name="Folder">Where the copy is; null when nothing was copied.</param>
/// <param name="Copied">What the copy holds, read from the copy itself (R4).</param>
/// <param name="NotCopied">Material files that could not be read or written; the rest is there.</param>
public sealed record DataMoveOutcome(DataMoveProblem Problem, string? Folder, DataFolderFacts? Copied, IReadOnlyList<string> NotCopied);

/// <summary>
/// Design 49, 5-4: taking the data to another computer. The data folder in use is copied and stays in use; what belongs to this
/// computer stays behind (R2), the material files outside the data folder come along (R3), and the copy is checked before it moves
/// into place (R4), so a folder that is there is whole. On the other computer the student chooses that folder (R5, R6).
/// </summary>
public static class DataMove
{
    public const string ReadMeName = "README.txt";

    /// <summary>Folders at the top of the data folder that stay: models are downloaded again, updates and the sign-in belong to this computer.</summary>
    private static readonly string[] StayingFolders = ["models", "updates", "logs", "portal-profile", "portal-cookies.bin", DataHome.StagingFolderName];

    /// <summary>
    /// Files that stay (R2 and what the first step found besides): the settings with this computer's paths and keys, the mail
    /// passwords sealed for this Windows account, notes on where this folder came from, when places on the network were last
    /// reached from here, what was sent from here, whether Office could convert here, and this computer's own number.
    /// </summary>
    private static readonly string[] StayingFiles =
    [
        "settings.json", @"state\settings.json", @"state\secrets.json", @"state\prompts.json", @"state\network-last.json", @"state\connections.jsonl",
        @"state\outbound-audit.jsonl", DataHome.MarkerFileName, DataHome.MovedFileName, @"reader\office-bridge.txt",
        ReadMeName, MovedMaterials.FileName,
    ];

    /// <summary>R2: whether a file of the data folder, by its path below it, stays on this computer.</summary>
    public static bool Stays(string relative)
    {
        var path = relative.Replace('/', '\\');
        var top = path.Split('\\')[0];
        if (StayingFolders.Contains(top, StringComparer.OrdinalIgnoreCase) || StayingFiles.Contains(path, StringComparer.OrdinalIgnoreCase)) return true;
        if (path.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWith(DataFolderUse.FolderName + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        if (path.StartsWith($@"state\{DatabaseBackups.FolderName}\", StringComparison.OrdinalIgnoreCase)) return true; // from before an upgrade here
        if (!path.StartsWith(@"state\", StringComparison.OrdinalIgnoreCase)) return false;
        var name = path[@"state\".Length..];
        return name.StartsWith("settings.", StringComparison.OrdinalIgnoreCase)      // copies of a settings file that could not be read
               || name.StartsWith("secrets.", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("computer-id", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What would go along. It reads the records and looks at the files, so call it off the UI thread.</summary>
    public static DataMovePlan Plan(string dataRoot, CancellationToken ct = default)
    {
        var from = Path.GetFullPath(dataRoot);
        long bytes = 0;
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            if (Stays(Path.GetRelativePath(from, file))) continue;
            try { bytes += new FileInfo(file).Length; }
            catch (IOException) { /* gone in between */ }
        }

        var hashes = MovedMaterials.Load(from).GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Sha256, StringComparer.OrdinalIgnoreCase);
        var own = Path.Combine(from, MovedMaterials.FolderName);
        var materials = new List<MoveMaterial>();
        var listed = new List<MovedMaterial>();
        var missing = new List<string>();
        foreach (var path in RecordedPaths(DatabaseOf(from)))
        {
            ct.ThrowIfCancellationRequested();
            if (MovedMaterials.Resolve(path, from) is not { } file)
            {
                missing.Add(path);
                continue;
            }

            if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), own, StringComparison.OrdinalIgnoreCase))
            {
                // it came with an earlier move and lies in materials\: it travels with the folder, and keeps its line in the list
                var name = Path.GetFileName(file);
                listed.Add(new MovedMaterial(path, name, hashes.GetValueOrDefault(name) ?? ReaderMarksStore.Hash(file)));
                continue;
            }

            // a portal download or a file from mail travels in its own folder and is found there again
            if (MovedMaterials.InOwnFolders(path, from) is { } inside && SameFile(inside, file)) continue;
            materials.Add(new MoveMaterial(path, file, new FileInfo(file).Length));
        }

        return new DataMovePlan(from, bytes, materials, listed, missing);
    }

    /// <summary>Two paths to one file, or to two files with the same bytes.</summary>
    private static bool SameFile(string a, string b)
    {
        if (string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            return new FileInfo(a).Length == new FileInfo(b).Length && ReaderMarksStore.Hash(a) == ReaderMarksStore.Hash(b);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Where the copy goes for a chosen place: an empty folder itself; a drive, or a folder with something in it (a USB stick in
    /// use), gets a new folder of its own there, so nothing on it is touched.
    /// </summary>
    public static string TargetFor(string chosen, DateOnly today)
    {
        var place = Path.GetFullPath(chosen);
        var isDrive = string.Equals(Path.GetPathRoot(place), place, StringComparison.OrdinalIgnoreCase);
        if (!isDrive && Vacant(place)) return place;
        var name = $"{DataHome.FolderName}-{today:yyyy-MM-dd}";
        for (var n = 1; ; n++)
        {
            var target = Path.Combine(place, n == 1 ? name : $"{name}-{n}");
            if (Vacant(target)) return target;
        }
    }

    /// <summary>Not there yet, or empty but for what a copy that was cut off left behind.</summary>
    private static bool Vacant(string folder) =>
        !File.Exists(folder) && (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder)
            .All(e => string.Equals(Path.GetFileName(e), DataHome.StagingFolderName, StringComparison.OrdinalIgnoreCase)));

    /// <summary>The room left where a folder is; null when that cannot be told (a network folder).</summary>
    public static long? FreeBytes(string folder)
    {
        try
        {
            return Path.GetPathRoot(Path.GetFullPath(folder)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The copy. It is put together in a staging folder at the target and checked there; only a whole one moves into place, and a
    /// failure or a cancel leaves nothing behind. <paramref name="progress"/> gets 0..1 by bytes. The data folder in use is only read.
    /// </summary>
    public static DataMoveOutcome Export(DataMovePlan plan, string target, bool withMaterials, DateOnly today,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        static DataMoveOutcome Not(DataMoveProblem problem) => new(problem, null, null, []);

        target = Path.GetFullPath(target);
        if (DataHome.Inside(target, plan.From)) return Not(DataMoveProblem.Inside);
        var materialBytes = withMaterials ? plan.MaterialBytes : 0;
        if (FreeBytes(target) is { } free && free < plan.DataBytes + materialBytes) return Not(DataMoveProblem.NoRoom);
        if (!Vacant(target)) return Not(DataMoveProblem.CannotWrite);

        var made = !Directory.Exists(target);
        var staging = Path.Combine(target, DataHome.StagingFolderName);
        void Undo()
        {
            DataHome.TryDeleteFolder(staging);
            if (!made) return;
            try { Directory.Delete(target); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        try
        {
            Directory.CreateDirectory(target);
            DataHome.TryDeleteFolder(staging);
            Directory.CreateDirectory(staging);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Undo();
            return Not(DataMoveProblem.CannotWrite);
        }

        try
        {
            var total = Math.Max(1d, plan.DataBytes + materialBytes);
            var share = plan.DataBytes / total;
            var before = RowCounts(DatabaseOf(plan.From));
            DataHome.CopyFolder(plan.From, staging, progress is null ? null : new Part(progress, share), ct, Stays);
            var after = RowCounts(DatabaseOf(plan.From));

            var notCopied = new List<string>();
            var list = plan.Listed.ToList();
            if (withMaterials) CopyMaterials(plan.Materials, staging, list, notCopied, bytes => progress?.Report(Math.Min(1, (plan.DataBytes + bytes) / total)), ct);
            if (list.Count > 0) MovedMaterials.Save(staging, list);

            // R4: the copy is opened and counted; the program may go on writing while it runs, so a table may match either count
            var copy = DatabaseOf(staging);
            var facts = Look(staging);
            if (facts.State != DataFolderState.Ready || !Sound(copy) || !Same(before, after, RowCounts(copy)))
            {
                Undo();
                return Not(DataMoveProblem.Mismatch);
            }

            // the copy's own time is now; "last used" on the other computer should say when the data was used
            var used = File.GetLastWriteTimeUtc(DatabaseOf(plan.From));
            File.SetLastWriteTimeUtc(copy, used);
            File.WriteAllText(Path.Combine(staging, ReadMeName), ReadMe(today), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            ct.ThrowIfCancellationRequested();
            DataHome.MoveContents(staging, target);
            DataHome.TryDeleteFolder(staging);
            progress?.Report(1);
            return new DataMoveOutcome(DataMoveProblem.None, target, facts with { LastUsed = new DateTimeOffset(used) }, notCopied);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Undo();
            return Not(DataMoveProblem.Cancelled);
        }
        catch (Exception ex)
        {
            Undo();
            // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL: another program filled the drive meanwhile
            return Not((ex.HResult & 0xFFFF) is 112 or 39 ? DataMoveProblem.NoRoom : DataMoveProblem.Failed);
        }
    }

    private static void CopyMaterials(IReadOnlyList<MoveMaterial> materials, string staging, List<MovedMaterial> list, List<string> notCopied,
        Action<long> done, CancellationToken ct)
    {
        if (materials.Count == 0) return;
        var folder = Path.Combine(staging, MovedMaterials.FolderName);
        Directory.CreateDirectory(folder);
        var taken = Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var buffer = new byte[1 << 20];
        long before = 0;
        foreach (var material in materials)
        {
            ct.ThrowIfCancellationRequested();
            var name = FreeName(Path.GetFileName(material.File), taken);
            var target = Path.Combine(folder, name);
            FileStream source;
            try
            {
                source = new FileStream(material.File, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // this one stays behind and is named; the others go
                notCopied.Add(material.File);
                before += material.Bytes;
                continue;
            }

            string hash;
            using (source)
            using (var sum = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                using (var write = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                {
                    long here = 0;
                    for (int read; (read = source.Read(buffer)) > 0;)
                    {
                        ct.ThrowIfCancellationRequested();
                        write.Write(buffer, 0, read);
                        sum.AppendData(buffer, 0, read);
                        here += read;
                        done(before + Math.Min(here, material.Bytes));
                    }
                }

                hash = Convert.ToHexString(sum.GetHashAndReset()).ToLowerInvariant();
            }

            before += material.Bytes;
            // the time too: a Word file's converted PDF is kept under its size and time
            File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(material.File));
            if (ReaderMarksStore.Hash(target) != hash)
            {
                File.Delete(target);
                notCopied.Add(material.File);
                continue;
            }

            taken.Add(name);
            list.Add(new MovedMaterial(material.From, name, hash));
        }
    }

    /// <summary>"notes.pdf", then "notes (2).pdf".</summary>
    private static string FreeName(string name, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(name)) return name;
        for (var n = 2; ; n++)
        {
            var next = $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}";
            if (!taken.Contains(next)) return next;
        }
    }

    private static string DatabaseOf(string root) => Path.Combine(root, "state", "cognicustos.db");

    private static SqliteConnection OpenToRead(string db)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        conn.Open();
        return conn;
    }

    /// <summary>R5, R6: what a folder holds. The database is opened to read only, so looking at an older one does not upgrade it.</summary>
    public static DataFolderFacts Look(string folder)
    {
        if (!DataHome.HoldsData(folder)) return new DataFolderFacts(DataFolderState.None);
        var db = DatabaseOf(Path.GetFullPath(folder));
        try
        {
            using var conn = OpenToRead(db);
            var version = (int)Number(conn, "PRAGMA user_version;");
            if (version > SqliteSchema.Version) return new DataFolderFacts(DataFolderState.TooNew, version);
            var tables = Tables(conn);
            // a file of another program, or one nothing was ever written to
            if (version == 0 || !tables.Contains("tasks") || !tables.Contains("schedule_blocks")) return new DataFolderFacts(DataFolderState.Unreadable, version);
            int Count(string table)
            {
                if (!tables.Contains(table)) return 0;
                var kept = Number(conn, $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = 'archived_at';") > 0;
                return (int)Number(conn, $"SELECT COUNT(*) FROM {table}{(kept ? " WHERE archived_at IS NULL" : string.Empty)};");
            }

            return new DataFolderFacts(DataFolderState.Ready, version, Count("schedule_blocks"), Count("tasks"), Count("kb_documents"),
                new DateTimeOffset(File.GetLastWriteTimeUtc(db)));
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return new DataFolderFacts(DataFolderState.Unreadable);
        }
    }

    /// <summary>
    /// R6: before an older database is upgraded, it is copied into its state\backup, the way the schema does it at the next start
    /// (<see cref="DatabaseBackups"/>), so a clear removes this copy too. False when it could not be made.
    /// </summary>
    public static bool KeepBeforeUpgrade(string folder)
    {
        var db = DatabaseOf(Path.GetFullPath(folder));
        try
        {
            using var source = OpenToRead(db);
            var version = (int)Number(source, "PRAGMA user_version;");
            return version >= SqliteSchema.Version || DatabaseBackups.BeforeUpgrade(source, version);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Every path the knowledge base, the study page and the review sheet keep, each once.</summary>
    private static List<string> RecordedPaths(string db)
    {
        var paths = new List<string>();
        if (!File.Exists(db)) return paths;
        using var conn = OpenToRead(db);
        var tables = Tables(conn);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in new[] { "kb_documents", "study_documents", "study_questions", "review_items" })
        {
            if (!tables.Contains(table)) continue;
            using var cmd = conn.CreateCommand();
            // a recording is never copied: its text is what the knowledge base needs (design 47, 3-7 R8)
            var but = table == "kb_documents" ? $" AND kind <> '{PageWords.Recording}'" : string.Empty;
            cmd.CommandText = $"SELECT DISTINCT path FROM {table} WHERE path IS NOT NULL{but};";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                if (reader.GetString(0) is var path && Path.IsPathFullyQualified(path) && seen.Add(path.Replace('/', '\\')))
                    paths.Add(path);
        }

        return paths;
    }

    private static HashSet<string> Tables(SqliteConnection conn)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    private static long Number(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool Sound(string db)
    {
        using var conn = OpenToRead(db);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA quick_check(1);";
        return cmd.ExecuteScalar() as string == "ok";
    }

    private static Dictionary<string, long> RowCounts(string db)
    {
        using var conn = OpenToRead(db);
        return Tables(conn).ToDictionary(t => t, t => Number(conn, $"SELECT COUNT(*) FROM \"{t}\";"));
    }

    private static bool Same(Dictionary<string, long> before, Dictionary<string, long> after, Dictionary<string, long> copy) =>
        before.All(t => copy.TryGetValue(t.Key, out var count)
                        && count >= Math.Min(t.Value, after.GetValueOrDefault(t.Key, t.Value))
                        && count <= Math.Max(t.Value, after.GetValueOrDefault(t.Key, t.Value)));

    /// <summary>T110: README.txt, in the language of the window: how to use the folder there, what to do again, and whose it is (R4).</summary>
    public static string ReadMe(DateOnly today) => PromptLanguage.L(
        $"""
        这个文件夹是 CogniCustos 的数据，{today:yyyy-MM-dd} 从另一台电脑复制出来的。
        里面是你自己的日程、任务、资料和 AI 笔记，不要发给别人。

        在另一台电脑上怎么用：
        1. 把整个文件夹复制到那台电脑的硬盘上，例如 D:\CogniCustos-data。
        2. 打开 CogniCustos，去「设置」›「存储与数据」›「数据文件夹与更新」。
        3. 按「选文件夹…」选中它，再按「应用并复制」。
        4. 程序会说里面有多少日程、任务和资料，按「用它」。
        5. 关掉程序再打开，就能接着用了。

        这几样没有带过来，要在那边重新做：登录门户、填云端模型的密钥、选邮件文件夹、下载用过的模型。

        资料的原文件在 {MovedMaterials.FolderName} 文件夹里，materials.json 记着它们原来的位置。这两样不要改名，也不要移开。
        """,
        $"""
        This folder is your CogniCustos data, copied from another computer on {today:yyyy-MM-dd}.
        It holds your own calendar, tasks, materials and AI notes. Do not pass it on to anyone.

        How to use it on the other computer:
        1. Copy the whole folder to that computer's disk, for example D:\CogniCustos-data.
        2. Open CogniCustos and go to Settings > Storage and data > Data folder and updates.
        3. Press Choose folder…, pick it, then press Apply and copy.
        4. The program says how many events, tasks and materials it holds. Press Use it.
        5. Close the program and open it again, and carry on.

        These did not come along and are done again there: sign in to the portal, enter the cloud model's key, choose the mail folders, download the models you used.

        The original files of your materials are in the {MovedMaterials.FolderName} folder, and materials.json keeps where they were. Do not rename or move either.
        """,
        $"""
        Folder ini mengandungi data CogniCustos anda, disalin dari komputer lain pada {today:yyyy-MM-dd}.
        Di dalamnya ada kalendar, tugas, bahan dan nota AI anda sendiri. Jangan berikan folder ini kepada sesiapa.

        Cara menggunakannya dalam komputer yang satu lagi:
        1. Salin seluruh folder ke dalam cakera komputer itu, contohnya D:\CogniCustos-data.
        2. Buka CogniCustos dan pergi ke Tetapan > Storan dan data > Folder data dan kemas kini.
        3. Tekan Pilih folder…, pilih folder ini, kemudian tekan Gunakan dan salin.
        4. Program akan menyatakan bilangan entri, tugas dan bahan di dalamnya. Tekan Gunakan folder ini.
        5. Tutup program dan buka semula, kemudian teruskan seperti biasa.

        Yang berikut tidak disertakan dan perlu dibuat semula di sana: log masuk ke portal, masukkan kunci model awan, pilih folder e-mel, muat turun model yang anda gunakan.

        Fail asal bahan anda ada dalam folder {MovedMaterials.FolderName}, dan materials.json menyimpan lokasi asalnya. Jangan tukar nama atau alihkan kedua-duanya.
        """).ReplaceLineEndings("\r\n") + "\r\n";

    /// <summary>The first part of one progress bar.</summary>
    private sealed class Part(IProgress<double> whole, double share) : IProgress<double>
    {
        public void Report(double value) => whole.Report(value * share);
    }
}
