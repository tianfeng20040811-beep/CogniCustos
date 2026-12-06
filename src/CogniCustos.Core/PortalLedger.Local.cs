namespace CogniCustos.Core;

/// <summary>Deviation list A24 (F1 step 2): what the read-only portal tool shows, read from this computer only.</summary>
internal sealed partial class PortalLedger
{
    /// <summary>
    /// Events still on the portal with a date from <paramref name="fromDay"/> (yyyy-MM-dd) on, every site, soonest first.
    /// Review C2: what the portal says was submitted (or a quiz finished) is left out, and a task the student deleted no
    /// longer counts as "in tasks".
    /// </summary>
    public IReadOnlyList<LedgerEvent> Upcoming(string fromDay, int max)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, key, course, kind, title, due, due_time, url, course_ref, active,
                       CASE WHEN task_id IS NOT NULL AND EXISTS (SELECT 1 FROM tasks t WHERE t.id = portal_events.task_id AND t.archived_at IS NULL)
                            THEN task_id END,
                       block_id, decision, decided_due, decided_time, missing_since
                FROM portal_events
                WHERE active = 1 AND due IS NOT NULL AND due >= $d AND COALESCE(status, '') <> 'submitted'
                ORDER BY due, COALESCE(due_time, '') LIMIT $n;
                """;
            cmd.Parameters.AddWithValue("$d", fromDay);
            cmd.Parameters.AddWithValue("$n", max);
            using var r = cmd.ExecuteReader();
            var list = new List<LedgerEvent>();
            while (r.Read())
            {
                string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                list.Add(new LedgerEvent(r.GetInt64(0), r.GetString(1), r.GetString(2),
                    Enum.TryParse<PortalEventKind>(r.GetString(3), true, out var kind) ? kind : PortalEventKind.Notice,
                    r.GetString(4), S(5), S(6), S(7), S(8), r.GetInt64(9) == 1,
                    r.IsDBNull(10) ? null : r.GetInt32(10), r.IsDBNull(11) ? null : r.GetInt32(11),
                    S(12), S(13), S(14), S(15)));
            }

            return list;
        }
    }

    /// <summary>The portal cards waiting in To confirm, newest first.</summary>
    public IReadOnlyList<(long? EventId, PortalStagedKind Kind, string Title)> Waiting()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT event_id, kind, title FROM portal_cards WHERE state = 'waiting' ORDER BY updated_at DESC;";
            using var r = cmd.ExecuteReader();
            var list = new List<(long?, PortalStagedKind, string)>();
            while (r.Read())
                list.Add((r.IsDBNull(0) ? null : r.GetInt64(0), KindOf(r.GetString(1)), r.IsDBNull(2) ? string.Empty : r.GetString(2)));
            return list;
        }
    }
}
