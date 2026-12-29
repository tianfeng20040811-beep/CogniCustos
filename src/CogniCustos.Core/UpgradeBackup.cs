using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The copies of the database an upgrade keeps (<see cref="DatabaseBackups"/>: state\backup, the newest two), as the student meets
/// them (the design line's ruling of 12-19, pending lines 1565-1572). A copy is what the student had, so it follows the student's
/// data: it is deleted from the thirtieth day on, when the app starts; 「清除读到的原文」 deletes it at once (it holds what was read by
/// then); it moves with the data folder. Its day is in its name.
/// </summary>
public static class UpgradeBackup
{
    /// <summary>From this many days after the upgrade on, the app deletes the copy when it starts.</summary>
    public const int KeepDays = 30;

    /// <summary>One kept copy: how big it is, the day it was kept, and in how many days the app deletes it (0: at the next start).</summary>
    public sealed record Kept(string Path, long Bytes, DateTime Day, int DaysLeft);

    /// <summary>Writes a kept copy back over the open database (SQLite's own backup: all of it, or nothing).</summary>
    public static void PutBack(SqliteConnection open, string copy)
    {
        // not pooled: a pooled connection would hold the file, and it could not be deleted
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        source.Open();
        source.BackupDatabase(open);
    }

    /// <summary>The copies of this database, newest first.</summary>
    public static IReadOnlyList<Kept> All(string database, DateTime today) =>
        DatabaseBackups.List(database)
            .Select(b => (Copy: b, File: new FileInfo(b.Path)))
            .Where(x => x.File.Exists)
            .Select(x => new Kept(x.Copy.Path, x.File.Length, DayOf(x.Copy), Math.Clamp(KeepDays - Age(x.Copy, today), 0, KeepDays)))
            .ToList();

    /// <summary>Deletes every copy. <c>Left</c> counts the ones still there: a file in use.</summary>
    public static (int Deleted, int Left) DeleteAll(string database)
    {
        int deleted = 0, left = 0;
        foreach (var copy in DatabaseBackups.List(database))
            if (TryDelete(copy.Path)) deleted++;
            else left++;
        return (deleted, left);
    }

    /// <summary>
    /// At the app's start: a copy kept thirty days or more ago is deleted without asking, one line in the log each. The app has no
    /// way into Windows' recycle bin, so it goes for good, as the ruling says for that case.
    /// </summary>
    public static int Expire(string database, DateTime today, Action<string>? log = null)
    {
        var gone = 0;
        foreach (var copy in DatabaseBackups.List(database).Where(b => Age(b, today) >= KeepDays))
        {
            var deleted = TryDelete(copy.Path);
            if (deleted) gone++;
            log?.Invoke($"copy from before an upgrade {System.IO.Path.GetFileName(copy.Path)}, {Age(copy, today)} days old: " + (deleted ? "deleted" : "in use, tried again at the next start"));
        }

        return gone;
    }

    private static DateTime DayOf(DatabaseBackup copy) => copy.Day.ToDateTime(TimeOnly.MinValue);

    private static int Age(DatabaseBackup copy, DateTime today) => (today.Date - DayOf(copy)).Days;

    private static bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
