using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>A declined portal card with its own values and its event's latest ones (design 03, 3.7-3.9).</summary>
internal sealed record LedgerSetAside(string ProposalId, PortalStagedKind Kind, string Course, string Title, string? Due, string? DueTime,
    string? Reason, DateTimeOffset DecidedAt, DateTimeOffset? BinnedAt, long? EventId, string? EventDue, string? EventTime, bool EventActive,
    int? TaskId);

/// <summary>A waiting portal card, for the 7-days-past-the-deadline check (CS-2).</summary>
internal sealed record LedgerWaiting(string ProposalId, PortalStagedKind Kind, long? EventId, string? Due);

/// <summary>Pages in the recycle bin, one group per read (RB-1); a read whose record is gone has a null time.</summary>
internal sealed record LedgerPageGroup(long ReadId, DateTimeOffset? ReadAt, IReadOnlyList<long> RawIds, DateTimeOffset BinnedAt);

/// <summary>
/// Design 03, F13 and F14: what is set aside, what is in the recycle bin, the pages a read kept, the 30-day question, and the
/// deletions the student agreed to. Every deletion runs on a connection with <c>PRAGMA secure_delete = ON</c> (RB-5).
/// </summary>
internal sealed partial class PortalLedger
{
    private static DateTimeOffset ParseIso(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : DateTimeOffset.MinValue;

    // ---------- cards ----------

    public IReadOnlyList<LedgerSetAside> Declined()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT c.proposal_id, c.kind, c.course, c.title, c.due, c.due_time, c.reason, c.decided_at, c.binned_at,
                       c.event_id, e.due, e.due_time, e.active, e.task_id
                FROM portal_cards c LEFT JOIN portal_events e ON e.id = c.event_id
                WHERE c.state = 'declined';
                """;
            using var r = cmd.ExecuteReader();
            var list = new List<LedgerSetAside>();
            while (r.Read())
            {
                string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                list.Add(new LedgerSetAside(r.GetString(0), KindOf(r.GetString(1)), S(2) ?? "", S(3) ?? "", S(4), S(5), S(6),
                    S(7) is { } d ? ParseIso(d) : DateTimeOffset.MinValue, S(8) is { } b ? ParseIso(b) : null,
                    r.IsDBNull(9) ? null : r.GetInt64(9), S(10), S(11), !r.IsDBNull(12) && r.GetInt64(12) == 1,
                    r.IsDBNull(13) ? null : r.GetInt32(13)));
            }

            return list;
        }
    }

    public IReadOnlyList<LedgerWaiting> WaitingCards()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT proposal_id, kind, event_id, due FROM portal_cards WHERE state = 'waiting';";
            using var r = cmd.ExecuteReader();
            var list = new List<LedgerWaiting>();
            while (r.Read())
                list.Add(new LedgerWaiting(r.GetString(0), KindOf(r.GetString(1)), r.IsDBNull(2) ? null : r.GetInt64(2), r.IsDBNull(3) ? null : r.GetString(3)));
            return list;
        }
    }

    /// <summary>Waiting "handed in, is it done?" cards whose task was ticked or removed in the meantime (design 48, 4-7): nothing is left to ask.</summary>
    public IReadOnlyList<string> AnsweredSubmitted()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT c.proposal_id FROM portal_cards c
                LEFT JOIN portal_events e ON e.id = c.event_id
                LEFT JOIN tasks t ON t.id = e.task_id
                WHERE c.kind = 'submitted' AND c.state = 'waiting' AND (t.id IS NULL OR t.done = 1 OR t.archived_at IS NOT NULL);
                """;
            using var r = cmd.ExecuteReader();
            var list = new List<string>();
            while (r.Read()) list.Add(r.GetString(0));
            return list;
        }
    }

    /// <summary>RT-1: only the time it went into the bin is written.</summary>
    public void BinCard(string proposalId, DateTimeOffset at) =>
        Exec("UPDATE portal_cards SET binned_at = $at WHERE proposal_id = $p AND binned_at IS NULL;", ("$at", Iso(at)), ("$p", proposalId));

    /// <summary>CS-3: the card waits again; the event's remembered decision is cleared, and a note says when it is no longer on the portal.</summary>
    public void PutBack(string proposalId, long? eventId, string? note, (string Due, string? Time)? now = null)
    {
        if (now is { } value)
            Exec("UPDATE portal_cards SET due = $d, due_time = $t WHERE proposal_id = $p;", ("$d", value.Due), ("$t", (object?)value.Time ?? DBNull.Value), ("$p", proposalId));
        Exec("""
            UPDATE portal_cards SET state = 'waiting', reason = NULL, decided_at = NULL, binned_at = NULL, note = $n WHERE proposal_id = $p;
            """, ("$n", (object?)note ?? DBNull.Value), ("$p", proposalId));
        if (eventId is { } id)
            Exec("UPDATE portal_events SET decision = NULL, decided_due = NULL, decided_time = NULL, decided_at = NULL WHERE id = $id;", ("$id", id));
    }

    public int CountState(string state) => Convert.ToInt32(Scalar("SELECT COUNT(*) FROM portal_cards WHERE state = $s;", ("$s", state)));

    public int CountSetAside() => Convert.ToInt32(Scalar("SELECT COUNT(*) FROM portal_cards WHERE state = 'declined' AND binned_at IS NULL;"));

    /// <summary>Every card row that has not been confirmed (RB-6): waiting, set aside, in the bin, kept and dropped.</summary>
    public IReadOnlyList<string> UnconfirmedCards()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT proposal_id FROM portal_cards WHERE state <> 'confirmed';";
            using var r = cmd.ExecuteReader();
            var list = new List<string>();
            while (r.Read()) list.Add(r.GetString(0));
            return list;
        }
    }

    public IReadOnlyList<long> EventsOfCards(IReadOnlyCollection<string> proposalIds)
    {
        if (proposalIds.Count == 0) return [];
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT DISTINCT event_id FROM portal_cards WHERE event_id IS NOT NULL AND proposal_id IN ({Params(cmd, proposalIds)});";
            using var r = cmd.ExecuteReader();
            var list = new List<long>();
            while (r.Read()) list.Add(r.GetInt64(0));
            return list;
        }
    }

    // ---------- pages ----------

    /// <summary>
    /// RT-2: a page a read kept, by its raw row; read again, it counts from now and leaves the bin (RT-3: it is what the portal
    /// shows now). Returns true when it was in the bin.
    /// </summary>
    public bool Page(long rawId, long? siteId, string path, long readId, DateTimeOffset at)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            bool wasBinned;
            using (var find = conn.CreateCommand())
            {
                find.Transaction = tx;
                find.CommandText = "SELECT binned_at FROM portal_pages WHERE raw_id = $r;";
                find.Parameters.AddWithValue("$r", rawId);
                wasBinned = find.ExecuteScalar() is string;
            }

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO portal_pages(raw_id, site_id, path, first_read_id, last_read_id, last_read_at)
                    VALUES ($r, $s, $path, $read, $read, $at)
                    ON CONFLICT(raw_id) DO UPDATE SET last_read_id = excluded.last_read_id, last_read_at = excluded.last_read_at,
                        path = excluded.path, site_id = COALESCE(excluded.site_id, portal_pages.site_id), binned_at = NULL;
                    UPDATE raw_artifacts SET status = 'kept' WHERE id = $r AND status = 'binned';
                    """;
                cmd.Parameters.AddWithValue("$r", rawId);
                cmd.Parameters.AddWithValue("$s", (object?)siteId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$path", path);
                cmd.Parameters.AddWithValue("$read", readId);
                cmd.Parameters.AddWithValue("$at", Iso(at));
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
            return wasBinned;
        }
    }

    /// <summary>Pages last read before the given day, not in the bin yet, and not taken into the knowledge base.</summary>
    public IReadOnlyList<long> PagesReadBefore(DateOnly day)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT p.raw_id, p.last_read_at FROM portal_pages p JOIN raw_artifacts a ON a.id = p.raw_id
                WHERE p.binned_at IS NULL AND a.status <> 'accepted';
                """;
            using var r = cmd.ExecuteReader();
            var list = new List<long>();
            while (r.Read())
                if (DateOnly.FromDateTime(ParseIso(r.GetString(1)).LocalDateTime) < day) list.Add(r.GetInt64(0));
            return list;
        }
    }

    /// <summary>RT-3: binned pages are hidden from raw.list and raw.search.</summary>
    public void BinPages(IReadOnlyCollection<long> rawIds, DateTimeOffset at)
    {
        if (rawIds.Count == 0) return;
        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            foreach (var id in rawIds)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    UPDATE portal_pages SET binned_at = $at WHERE raw_id = $r AND binned_at IS NULL;
                    UPDATE raw_artifacts SET status = 'binned' WHERE id = $r AND status <> 'accepted';
                    """;
                cmd.Parameters.AddWithValue("$at", Iso(at));
                cmd.Parameters.AddWithValue("$r", id);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    /// <summary>RB-1: the binned pages, one group per read (a read without its record goes under "earlier").</summary>
    public IReadOnlyList<LedgerPageGroup> BinnedPages()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT p.raw_id, p.last_read_id, p.binned_at, r.started_at
                FROM portal_pages p LEFT JOIN portal_reads r ON r.id = p.last_read_id
                WHERE p.binned_at IS NOT NULL;
                """;
            using var r = cmd.ExecuteReader();
            var rows = new List<(long Raw, long Read, DateTimeOffset Binned, DateTimeOffset? At)>();
            while (r.Read())
                rows.Add((r.GetInt64(0), r.IsDBNull(3) ? 0 : r.GetInt64(1), ParseIso(r.GetString(2)), r.IsDBNull(3) ? null : ParseIso(r.GetString(3))));
            return rows.GroupBy(x => x.Read)
                .Select(g => new LedgerPageGroup(g.Key, g.First().At, g.Select(x => x.Raw).ToList(), g.Min(x => x.Binned)))
                .ToList();
        }
    }

    /// <summary>Pages kept now, out of the bin.</summary>
    public int PageCount() => Convert.ToInt32(Scalar("SELECT COUNT(*) FROM portal_pages WHERE binned_at IS NULL;"));

    /// <summary>All page rows (for clearing everything, RB-6), except those taken into the knowledge base.</summary>
    public IReadOnlyList<long> AllPages()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT p.raw_id FROM portal_pages p LEFT JOIN raw_artifacts a ON a.id = p.raw_id WHERE COALESCE(a.status, '') <> 'accepted';";
            using var r = cmd.ExecuteReader();
            var list = new List<long>();
            while (r.Read()) list.Add(r.GetInt64(0));
            return list;
        }
    }

    // ---------- small values ----------

    public string? Value(string key) => Scalar("SELECT value FROM portal_state WHERE key = $k;", ("$k", key)) as string;

    public void PutValue(string key, string value, DateTimeOffset at) => Exec("""
        INSERT INTO portal_state(key, value, updated_at) VALUES ($k, $v, $at)
        ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at;
        """, ("$k", key), ("$v", value), ("$at", Iso(at)));

    // ---------- deletion (RB-5, RB-6, RT-5) ----------

    /// <summary>
    /// Deletes card rows, page rows (and their raw rows), and clears the names of events nothing else needs, all in one
    /// transaction with secure_delete on. Returns the raw text files whose rows went, for the caller to delete.
    /// </summary>
    public IReadOnlyList<string> Delete(IReadOnlyCollection<string> cards, IReadOnlyCollection<long> pages, IReadOnlyCollection<long> events,
        bool clearLinkedDates = false)
    {
        lock (_sync)
        {
            using var conn = Open();
            Run(conn, null, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            var files = new List<string>();
            foreach (var id in pages)
            {
                using (var find = conn.CreateCommand())
                {
                    find.Transaction = tx;
                    find.CommandText = "SELECT bytes_path FROM raw_artifacts WHERE id = $r;";
                    find.Parameters.AddWithValue("$r", id);
                    if (find.ExecuteScalar() is string path) files.Add(path);
                }

                Run(conn, tx, "DELETE FROM portal_pages WHERE raw_id = $r; DELETE FROM raw_artifacts WHERE id = $r;", ("$r", id));
            }

            foreach (var id in cards) Run(conn, tx, "DELETE FROM portal_cards WHERE proposal_id = $p;", ("$p", id));

            foreach (var id in events)
            {
                // an event a task still uses keeps its name; one with no task and no card left keeps only its key, dates and decision
                Run(conn, tx, """
                    UPDATE portal_events SET title = '', course = '', url = NULL, place = NULL
                    WHERE id = $e AND task_id IS NULL
                      AND NOT EXISTS (SELECT 1 FROM portal_cards c WHERE c.event_id = $e);
                    """, ("$e", id));
                if (clearLinkedDates)
                    Run(conn, tx, """
                        UPDATE portal_events SET due = NULL, due_time = NULL, start_time = NULL, end_time = NULL, decision = NULL,
                            decided_due = NULL, decided_time = NULL, decided_at = NULL, missing_since = NULL
                        WHERE id = $e AND task_id IS NOT NULL;
                        """, ("$e", id));
            }

            tx.Commit();
            return files;
        }
    }

    /// <summary>RB-6: events with no task are deleted outright (with their decision); events a task uses keep only their identity.</summary>
    public void ForgetAllEvents()
    {
        lock (_sync)
        {
            using var conn = Open();
            Run(conn, null, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            Run(conn, tx, "DELETE FROM portal_events WHERE task_id IS NULL;");
            Run(conn, tx, """
                UPDATE portal_events SET due = NULL, due_time = NULL, start_time = NULL, end_time = NULL, place = NULL,
                    decision = NULL, decided_due = NULL, decided_time = NULL, decided_at = NULL, missing_since = NULL;
                """);
            tx.Commit();
        }
    }

    /// <summary>
    /// RT-5: event rows last seen or due before the cutoff, with no task and no card still open, are deleted with their decision.
    /// </summary>
    public int Forget(DateOnly cutoff)
    {
        lock (_sync)
        {
            using var conn = Open();
            var ids = new List<long>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    SELECT e.id, e.last_seen, e.due FROM portal_events e
                    WHERE e.task_id IS NULL
                      AND NOT EXISTS (SELECT 1 FROM portal_cards c WHERE c.event_id = e.id AND c.state IN ('waiting', 'declined'));
                    """;
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    var seen = r.IsDBNull(1) ? (DateOnly?)null : DateOnly.FromDateTime(ParseIso(r.GetString(1)).LocalDateTime);
                    var due = !r.IsDBNull(2) && DateOnly.TryParse(r.GetString(2), CultureInfo.InvariantCulture, out var d) ? d : (DateOnly?)null;
                    if (seen < cutoff || due < cutoff) ids.Add(r.GetInt64(0));
                }
            }

            if (ids.Count == 0) return 0;
            Run(conn, null, "PRAGMA secure_delete = ON;");
            using var tx = conn.BeginTransaction();
            foreach (var id in ids) Run(conn, tx, "DELETE FROM portal_events WHERE id = $e;", ("$e", id));
            tx.Commit();
            return ids.Count;
        }
    }

    private static void Run(SqliteConnection conn, SqliteTransaction? tx, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }

    private static string Params(SqliteCommand cmd, IReadOnlyCollection<string> values)
    {
        var names = new List<string>();
        var i = 0;
        foreach (var v in values)
        {
            var name = "$v" + i++;
            cmd.Parameters.AddWithValue(name, v);
            names.Add(name);
        }

        return string.Join(", ", names);
    }
}
