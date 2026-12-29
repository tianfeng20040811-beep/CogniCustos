using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One copy of the database from before an upgrade: which version it is and the day it was made.</summary>
public sealed record DatabaseBackup(string Path, int Version, DateOnly Day);

/// <summary>
/// The copies of the database kept from before an upgrade (12-23). An upgraded database cannot be opened by an older
/// version of the app, so the file as it was is kept in <c>state\backup</c> as <c>cognicustos-v19-2026-12-23.db</c>; the
/// newest two stay. The copies hold everything the database held, so the two clears that promise the text of mail, web
/// pages and portal pages cannot be got back remove them as well (<see cref="Drop"/>).
/// </summary>
public static partial class DatabaseBackups
{
    public const string DatabaseName = "cognicustos.db";
    public const string FolderName = "backup";
    public const int Keep = 2;

    [GeneratedRegex(@"^cognicustos-v(\d+)-(\d{4}-\d{2}-\d{2})\.db$", RegexOptions.IgnoreCase)]
    private static partial Regex NameOf();

    public static string Folder(string databaseFile) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databaseFile)) ?? string.Empty, FolderName);

    /// <summary>The copies beside this database, the newest first. The day is read from the name: moving the data folder changes file times.</summary>
    public static IReadOnlyList<DatabaseBackup> List(string databaseFile)
    {
        try
        {
            var folder = Folder(databaseFile);
            if (!Directory.Exists(folder)) return [];
            return
            [
                .. Directory.EnumerateFiles(folder, "*.db")
                    .Select(file => (File: file, Name: NameOf().Match(Path.GetFileName(file))))
                    .Where(x => x.Name.Success && DateOnly.TryParseExact(x.Name.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    .Select(x => new DatabaseBackup(x.File, int.Parse(x.Name.Groups[1].Value, CultureInfo.InvariantCulture),
                        DateOnly.ParseExact(x.Name.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture)))
                    .OrderByDescending(b => b.Day).ThenByDescending(b => b.Version),
            ];
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>The newest copy a program that reads up to <paramref name="supported"/> can open; null when there is none.</summary>
    public static DatabaseBackup? For(string? databaseFile, int supported) =>
        string.IsNullOrWhiteSpace(databaseFile) ? null : List(databaseFile).FirstOrDefault(b => b.Version <= supported);

    /// <summary>
    /// Copies the open database before its first upgrade step, when it holds anything. SQLite's own backup is used, so what
    /// another window of the app is writing is never half in it. A copy that cannot be made (a full disk) does not stop the
    /// upgrade: the steps run in one transaction, so a failed upgrade leaves the file as it was. False when a copy was called for
    /// and could not be made.
    /// </summary>
    internal static bool BeforeUpgrade(SqliteConnection conn, int version, DateOnly? today = null)
    {
        var file = conn.DataSource;
        if (!string.Equals(Path.GetFileName(file), DatabaseName, StringComparison.OrdinalIgnoreCase)) return true;

        string? part = null;
        try
        {
            if (!HoldsRows(conn)) return true;
            var folder = Folder(file);
            Directory.CreateDirectory(folder);
            foreach (var left in Directory.EnumerateFiles(folder, "*.part").Where(f => DateTime.UtcNow - File.GetLastWriteTimeUtc(f) > TimeSpan.FromHours(1)).ToList())
                File.Delete(left);

            var day = today ?? DateOnly.FromDateTime(DateTime.Now);
            var target = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"cognicustos-v{version}-{day:yyyy-MM-dd}.db"));
            part = $"{target}.{Environment.ProcessId}.part";
            using (var copy = new SqliteConnection(new SqliteConnectionStringBuilder
                   { DataSource = part, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString()))
            {
                copy.Open();
                conn.BackupDatabase(copy);
            }

            File.Move(part, target, overwrite: true); // one copy a day for one version
            foreach (var old in List(file).Skip(Keep)) File.Delete(old.Path);
            return true;
        }
        catch (Exception)
        {
            try { if (part is not null) File.Delete(part); } catch (Exception) { }
            return false;
        }
    }

    /// <summary>Removes every copy. False when one is still there, so a clear does not say the text is gone while a copy holds it.</summary>
    public static bool Drop(string databaseFile)
    {
        foreach (var backup in List(databaseFile))
        {
            try
            {
                File.Delete(backup.Path);
            }
            catch (Exception)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Any table of the app has a row. The search index (kb_search) has rows of its own from the start, so it does not count.</summary>
    private static bool HoldsRows(SqliteConnection conn)
    {
        var tables = new List<string>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite%' AND name NOT LIKE 'kb_search%';";
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) tables.Add(reader.GetString(0));
        }

        foreach (var table in tables)
        {
            using var any = conn.CreateCommand();
            any.CommandText = $"SELECT EXISTS(SELECT 1 FROM \"{table.Replace("\"", "\"\"")}\");";
            if (Convert.ToInt32(any.ExecuteScalar(), CultureInfo.InvariantCulture) == 1) return true;
        }

        return false;
    }
}
