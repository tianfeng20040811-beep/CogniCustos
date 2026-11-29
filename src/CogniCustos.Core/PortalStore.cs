using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One event as the previous scan left it: enough to recognise "it is gone now".</summary>
public sealed record StoredPortalEvent(string Key, string Course, PortalEventKind Kind, string Title, string? Due, string? Status);

/// <summary>
/// What the portal said last time. The confirmation cards compare against the main database
/// (tasks/blocks); this table is what lets the app also notice that the portal *dropped* something
/// ("gone from the portal"), which a comparison with the main database alone cannot see.
/// </summary>
public sealed class PortalEventStore
{
    private readonly string _connectionString;

    public PortalEventStore(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    /// <summary>The site row for a seed address, created on first scan.</summary>
    public long EnsureSite(string seedUrl)
    {
        var seed = (seedUrl ?? string.Empty).Trim();
        using var conn = Open();

        using (var find = conn.CreateCommand())
        {
            find.CommandText = "SELECT id FROM portal_sites WHERE seed_url = $u;";
            find.Parameters.AddWithValue("$u", seed);
            if (find.ExecuteScalar() is { } found) return Convert.ToInt64(found);
        }

        using var insert = conn.CreateCommand();
        insert.CommandText = """
            INSERT INTO portal_sites(seed_url, label, enabled, partition, author, representation)
            VALUES ($u, $l, 1, 'main', 'user', 'value');
            SELECT last_insert_rowid();
            """;
        insert.Parameters.AddWithValue("$u", seed);
        insert.Parameters.AddWithValue("$l", HostOf(seed));
        return Convert.ToInt64(insert.ExecuteScalar());
    }

    /// <summary>Events currently active for the site.</summary>
    public IReadOnlyList<StoredPortalEvent> Active(long siteId)
    {
        var list = new List<StoredPortalEvent>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT key, course, kind, title, due, status FROM portal_events
            WHERE site_id = $s AND active = 1;
            """;
        cmd.Parameters.AddWithValue("$s", siteId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new StoredPortalEvent(
                reader.GetString(0),
                reader.GetString(1),
                Enum.TryParse<PortalEventKind>(reader.GetString(2), true, out var kind) ? kind : PortalEventKind.Notice,
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5)));
        }

        return list;
    }

    /// <summary>
    /// Records this scan. Rows that were active and are not in <paramref name="events"/> any more
    /// are marked inactive and returned, so the caller can offer "it is gone" cards.
    /// </summary>
    public IReadOnlyList<StoredPortalEvent> Record(long siteId, IReadOnlyList<PortalEvent> events, DateTimeOffset at)
    {
        var before = Active(siteId);
        var seen = new HashSet<string>(events.Select(e => e.Key), StringComparer.Ordinal);
        var now = at.ToString("O");

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        foreach (var e in events)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO portal_events(site_id, course, kind, key, title, due, start_time, end_time, place, status,
                                          url, first_seen, last_seen, active, partition, author, source_ref, representation)
                VALUES ($s, $c, $k, $key, $t, $d, $start, $end, $place, $status, $url, $now, $now, 1,
                        'main', 'portal', $url, 'value')
                ON CONFLICT(site_id, key) DO UPDATE SET
                    course = excluded.course,
                    kind = excluded.kind,
                    title = excluded.title,
                    due = excluded.due,
                    start_time = excluded.start_time,
                    end_time = excluded.end_time,
                    place = excluded.place,
                    status = excluded.status,
                    url = excluded.url,
                    last_seen = excluded.last_seen,
                    active = 1;
                """;
            cmd.Parameters.AddWithValue("$s", siteId);
            cmd.Parameters.AddWithValue("$c", e.Course ?? string.Empty);
            cmd.Parameters.AddWithValue("$k", e.Kind.ToString());
            cmd.Parameters.AddWithValue("$key", e.Key);
            cmd.Parameters.AddWithValue("$t", e.Title);
            cmd.Parameters.AddWithValue("$d", (object?)e.Due ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$start", (object?)e.Start ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$end", (object?)e.End ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$place", (object?)e.Place ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$status", (object?)e.Status ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$url", (object?)e.Url ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$now", now);
            cmd.ExecuteNonQuery();
        }

        var missing = before.Where(row => !seen.Contains(row.Key)).ToList();
        foreach (var row in missing)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE portal_events SET active = 0, last_seen = $now WHERE site_id = $s AND key = $key;";
            cmd.Parameters.AddWithValue("$now", now);
            cmd.Parameters.AddWithValue("$s", siteId);
            cmd.Parameters.AddWithValue("$key", row.Key);
            cmd.ExecuteNonQuery();
        }

        using (var touch = conn.CreateCommand())
        {
            touch.Transaction = tx;
            touch.CommandText = "UPDATE portal_sites SET last_scan_at = $now WHERE id = $s;";
            touch.Parameters.AddWithValue("$now", now);
            touch.Parameters.AddWithValue("$s", siteId);
            touch.ExecuteNonQuery();
        }

        tx.Commit();
        return missing;
    }

    private static string HostOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
}
