using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One portal event as the ledger keeps it: identity, the portal's last value, the link, the decision (design 03, 6.1).</summary>
internal sealed record LedgerEvent(long Id, string Key, string Course, PortalEventKind Kind, string Title, string? Due, string? DueTime,
    string? Url, string? CourseRef, bool Active, int? TaskId, int? BlockId, string? Decision, string? DecidedDue, string? DecidedTime,
    string? MissingSince)
{
    /// <summary>The student was asked whether the task is done, after the portal said it was handed in (design 48, 4-7, R2).</summary>
    public bool SubmittedOffered { get; init; }
}

/// <summary>A portal card that is not finished yet (waiting or declined), by its event.</summary>
internal sealed record LedgerCard(string ProposalId, long? EventId, PortalStagedKind Kind, string State, string? Reason);

/// <summary>
/// The portal's own tables (portal_events, portal_cards): each method one short transaction, never open across a call to the
/// approval gate (two connections writing at once is what made SQLite say "database is locked").
/// </summary>
internal sealed partial class PortalLedger
{
    private readonly string _connectionString;
    private readonly object _sync = new();

    public PortalLedger(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(dbPath) }.ToString();
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    public IReadOnlyList<LedgerEvent> Events(long siteId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, key, course, kind, title, due, due_time, url, course_ref, active, task_id, block_id,
                       decision, decided_due, decided_time, missing_since, submitted_offered
                FROM portal_events WHERE site_id = $s;
                """;
            cmd.Parameters.AddWithValue("$s", siteId);
            using var r = cmd.ExecuteReader();
            var list = new List<LedgerEvent>();
            while (r.Read())
            {
                string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                list.Add(new LedgerEvent(r.GetInt64(0), r.GetString(1), r.GetString(2),
                    Enum.TryParse<PortalEventKind>(r.GetString(3), true, out var kind) ? kind : PortalEventKind.Notice,
                    r.GetString(4), S(5), S(6), S(7), S(8), r.GetInt64(9) == 1,
                    r.IsDBNull(10) ? null : r.GetInt32(10), r.IsDBNull(11) ? null : r.GetInt32(11),
                    S(12), S(13), S(14), S(15)) { SubmittedOffered = r.GetInt64(16) == 1 });
            }

            return list;
        }
    }

    /// <summary>A new event row, with no value yet (the value is written after the comparison).</summary>
    public long Insert(long siteId, PortalEvent e, string key, DateTimeOffset at)
    {
        var now = Iso(at);
        return Convert.ToInt64(Scalar("""
            INSERT INTO portal_events(site_id, course, kind, key, title, url, event_type, course_ref, first_seen, last_seen, active,
                                      partition, author, source_ref, representation, status)
            VALUES ($s, $c, $k, $key, $t, $u, $type, $ref, $now, $now, 1, 'main', 'portal', $u, 'value', $st);
            SELECT last_insert_rowid();
            """, ("$st", (object?)PortalDisplay.StatusCode(e.Status) ?? DBNull.Value), ("$s", siteId), ("$c", e.Course ?? string.Empty), ("$k", e.Kind.ToString()), ("$key", key), ("$t", e.Title),
            ("$u", (object?)e.Url ?? DBNull.Value), ("$type", (object?)e.EventType ?? DBNull.Value),
            ("$ref", (object?)e.CourseRef ?? DBNull.Value), ("$now", now)), CultureInfo.InvariantCulture);
    }

    /// <summary>A document row ("f:{activity}"), found or created.</summary>
    public LedgerEvent FileRow(long siteId, string key, string course, string title, string url, DateTimeOffset at)
    {
        Exec("""
            INSERT INTO portal_events(site_id, course, kind, key, title, url, first_seen, last_seen, active, partition, author, source_ref, representation)
            VALUES ($s, $c, 'Resource', $key, $t, $u, $now, $now, 1, 'main', 'portal', $u, 'value')
            ON CONFLICT(site_id, key) DO UPDATE SET title = excluded.title, url = excluded.url, last_seen = excluded.last_seen, active = 1;
            """, ("$s", siteId), ("$c", course), ("$key", key), ("$t", title), ("$u", url), ("$now", Iso(at)));
        return Events(siteId).Single(e => e.Key == key);
    }

    /// <summary>Seen this read: title, course, link and type follow the portal; active again; a "kept" mark goes (DM-6).</summary>
    public void Seen(long id, PortalEvent e, DateTimeOffset at) => Exec("""
        UPDATE portal_events SET title = $t, course = CASE WHEN $c <> '' THEN $c ELSE course END, kind = $k,
            url = COALESCE($u, url), event_type = COALESCE($type, event_type), course_ref = COALESCE($ref, course_ref),
            last_seen = $now, active = 1, missing_since = NULL, status = COALESCE($st, status),
            decision = CASE WHEN decision = 'kept' THEN NULL ELSE decision END
        WHERE id = $id;
        """, ("$st", (object?)PortalDisplay.StatusCode(e.Status) ?? DBNull.Value), ("$t", e.Title), ("$c", e.Course ?? string.Empty), ("$k", e.Kind.ToString()), ("$u", (object?)e.Url ?? DBNull.Value),
        ("$type", (object?)e.EventType ?? DBNull.Value), ("$ref", (object?)e.CourseRef ?? DBNull.Value), ("$now", Iso(at)), ("$id", id));

    public void Rekey(long id, string key) => Exec("UPDATE portal_events SET key = $k WHERE id = $id;", ("$k", key), ("$id", id));

    public void SetValue(long id, string? due, string? time) =>
        Exec("UPDATE portal_events SET due = $d, due_time = $t WHERE id = $id;", ("$d", (object?)due ?? DBNull.Value),
            ("$t", (object?)time ?? DBNull.Value), ("$id", id));

    public void SetLink(long id, int? taskId, int? blockId) =>
        Exec("UPDATE portal_events SET task_id = $t, block_id = $b WHERE id = $id;", ("$t", (object?)taskId ?? DBNull.Value),
            ("$b", (object?)blockId ?? DBNull.Value), ("$id", id));

    public void Decide(long id, string? decision, string? due, string? time, DateTimeOffset at) => Exec("""
        UPDATE portal_events SET decision = $d, decided_due = $due, decided_time = $time, decided_at = $at WHERE id = $id;
        """, ("$d", (object?)decision ?? DBNull.Value), ("$due", (object?)due ?? DBNull.Value), ("$time", (object?)time ?? DBNull.Value),
        ("$at", decision is null ? DBNull.Value : Iso(at)), ("$id", id));

    /// <summary>Asked about once for each time the work is handed in (design 48, 4-7, R2).</summary>
    public void SetSubmittedOffered(long id, bool offered) =>
        Exec("UPDATE portal_events SET submitted_offered = $o WHERE id = $id;", ("$o", offered ? 1 : 0), ("$id", id));

    public void Missing(long id, DateTimeOffset at) =>
        Exec("UPDATE portal_events SET active = 0, missing_since = COALESCE(missing_since, $at) WHERE id = $id;", ("$at", Iso(at)), ("$id", id));

    // ---------- cards ----------

    /// <summary>The cards not finished yet: waiting or declined, with their event when they have one.</summary>
    public IReadOnlyList<LedgerCard> OpenCards()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT proposal_id, event_id, kind, state, reason FROM portal_cards WHERE state IN ('waiting', 'declined');";
            using var r = cmd.ExecuteReader();
            var list = new List<LedgerCard>();
            while (r.Read())
                list.Add(new LedgerCard(r.GetString(0), r.IsDBNull(1) ? null : r.GetInt64(1), KindOf(r.GetString(2)), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4)));
            return list;
        }
    }

    public LedgerCard? Card(string proposalId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT proposal_id, event_id, kind, state, reason FROM portal_cards WHERE proposal_id = $p;";
            cmd.Parameters.AddWithValue("$p", proposalId);
            using var r = cmd.ExecuteReader();
            return r.Read()
                ? new LedgerCard(r.GetString(0), r.IsDBNull(1) ? null : r.GetInt64(1), KindOf(r.GetString(2)), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4))
                : null;
        }
    }

    public void SetState(string proposalId, string state, string? reason, DateTimeOffset at) => Exec("""
        UPDATE portal_cards SET state = $s, reason = $r, decided_at = $at WHERE proposal_id = $p;
        """, ("$s", state), ("$r", (object?)reason ?? DBNull.Value), ("$at", Iso(at)), ("$p", proposalId));

    /// <summary>A card's row when the read log has none (a card staged with no read row): created as waiting.</summary>
    public void EnsureCard(string proposalId, long? eventId, PortalStagedKind kind, string title, DateTimeOffset at) => Exec("""
        INSERT INTO portal_cards(proposal_id, read_id, kind, title, updated_at, event_id, state)
        VALUES ($p, 0, $k, $t, $at, $e, 'waiting')
        ON CONFLICT(proposal_id) DO UPDATE SET event_id = COALESCE(excluded.event_id, portal_cards.event_id);
        """, ("$p", proposalId), ("$k", PortalReadLog.KindText(kind)), ("$t", title), ("$at", Iso(at)), ("$e", (object?)eventId ?? DBNull.Value));

    /// <summary>The value a card shows struck through (old_due, old_time); null when it has none.</summary>
    public (string? Day, string? Time)? OldValue(string proposalId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT old_due, old_time FROM portal_cards WHERE proposal_id = $p;";
            cmd.Parameters.AddWithValue("$p", proposalId);
            using var r = cmd.ExecuteReader();
            if (!r.Read() || r.IsDBNull(0)) return null;
            return (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1));
        }
    }

    // ---------- pieces ----------

    private static PortalStagedKind KindOf(string text) =>
        Enum.GetValues<PortalStagedKind>().FirstOrDefault(k => PortalReadLog.KindText(k) == text);

    private static string Iso(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);

    private object? Scalar(string sql, params (string Name, object Value)[] args)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
            return cmd.ExecuteScalar();
        }
    }

    private void Exec(string sql, params (string Name, object Value)[] args)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
            cmd.ExecuteNonQuery();
        }
    }
}
