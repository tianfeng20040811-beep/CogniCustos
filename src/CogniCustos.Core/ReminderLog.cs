using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// Which reminders the student closed (design 12, R6). Only keys and times are kept: a key names the
/// kind, the record's number and the date, never its title (R17).
/// </summary>
public sealed class ReminderLog
{
    private readonly string _connectionString;

    public ReminderLog(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    public IReadOnlySet<string> Dismissed()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key FROM reminder_log;";
        var keys = new HashSet<string>(StringComparer.Ordinal);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) keys.Add(reader.GetString(0));
        return keys;
    }

    public void Dismiss(string key, DateTime now)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO reminder_log (key, dismissed_at) VALUES ($k, $at);";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$at", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Deletes the dismissals from before <paramref name="olderThan"/>; returns how many.</summary>
    public int Forget(DateTime olderThan)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, dismissed_at FROM reminder_log;";
        var old = new List<string>();
        using (var reader = cmd.ExecuteReader())
            while (reader.Read())
                if (DateTime.TryParse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                    && at < olderThan)
                    old.Add(reader.GetString(0));
        foreach (var key in old)
        {
            using var del = conn.CreateCommand();
            del.CommandText = "DELETE FROM reminder_log WHERE key = $k;";
            del.Parameters.AddWithValue("$k", key);
            del.ExecuteNonQuery();
        }
        return old.Count;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
