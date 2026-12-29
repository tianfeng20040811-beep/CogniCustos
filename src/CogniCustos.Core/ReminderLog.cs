using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// Which reminders the student closed (design 12, R6), and which were sent as a Windows notification (design 45,
/// 1-3 R6). Only keys and times are kept: a key names the kind, the record's number and the date, never its title (R17).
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
        cmd.CommandText = "SELECT key FROM reminder_log WHERE dismissed_at IS NOT NULL;";
        var keys = new HashSet<string>(StringComparer.Ordinal);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) keys.Add(reader.GetString(0));
        return keys;
    }

    public void Dismiss(string key, DateTime now)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        // the row may already say it was sent as a notification (1-3 R6): that stays
        cmd.CommandText = """
            INSERT INTO reminder_log (key, dismissed_at) VALUES ($k, $at)
            ON CONFLICT(key) DO UPDATE SET dismissed_at = excluded.dismissed_at;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$at", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Design 45, 1-3 R6: the keys already sent as a Windows notification; a restart does not send them again.</summary>
    public IReadOnlySet<string> Notified()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key FROM reminder_log WHERE notified_at IS NOT NULL;";
        var keys = new HashSet<string>(StringComparer.Ordinal);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) keys.Add(reader.GetString(0));
        return keys;
    }

    /// <summary>R6: these keys were sent as a Windows notification at <paramref name="now"/>; a dismissal already kept stays.</summary>
    public void MarkNotified(IEnumerable<string> keys, DateTime now)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        foreach (var key in keys.Distinct(StringComparer.Ordinal))
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO reminder_log (key, notified_at) VALUES ($k, $at)
                ON CONFLICT(key) DO UPDATE SET notified_at = excluded.notified_at;
                """;
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$at", now.ToString("O", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    /// <summary>
    /// Deletes the rows whose last mark (dismissed or sent as a notification) is from before <paramref name="olderThan"/>;
    /// returns how many. A key names its date, so an old key does not come back.
    /// </summary>
    public int Forget(DateTime olderThan)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT key, dismissed_at, notified_at FROM reminder_log;";
        var old = new List<string>();
        using (var reader = cmd.ExecuteReader())
            while (reader.Read())
            {
                DateTime? last = null;
                for (var column = 1; column <= 2; column++)
                    if (!reader.IsDBNull(column)
                        && DateTime.TryParse(reader.GetString(column), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
                        && (last is null || at > last))
                        last = at;
                if (last is { } l && l < olderThan) old.Add(reader.GetString(0));
            }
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
