using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The portal's own record (schema v13, plan F8):
/// - portal_reads: one row per read, with its numbers and its problem (an exception type name at most,
///   never a message);
/// - portal_requests: one row per request or refusal: time, host, path with the query values masked,
///   result and size. Never page content;
/// - portal_cards: what an Inbox card from the portal draws, keyed by proposal id, so no payload, key
///   or matching rule changes.
/// Request and read rows are kept for <see cref="KeepDays"/> days (decided 11-30); the student can clear the requests at any time.
/// </summary>
public sealed partial class PortalReadLog
{
    /// <summary>How long request and read rows are kept; older ones are deleted at start-up, without asking.</summary>
    public const int KeepDays = 90;

    private readonly string _connectionString;
    private readonly object _sync = new();

    public PortalReadLog(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();

        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    // ---------- reads ----------

    /// <summary>Opens a read row and returns its id. <paramref name="seedUrl"/> goes to source_ref.</summary>
    /// <param name="trigger">One of <see cref="PortalTrigger"/>: "manual", "auto" (design 03, DR-8: the daily read) or
    /// "chat" (design 48, 4-8: the student asked in the chat). Any other word is stored as manual.</param>
    public long BeginRead(string seedHost, DateTimeOffset at, string? seedUrl = null, string trigger = PortalTrigger.Manual)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO portal_reads(site_id, seed_host, started_at, source_ref, trigger)
                VALUES ((SELECT id FROM portal_sites WHERE seed_url = $u LIMIT 1), $h, $at, $u, $trigger);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$h", seedHost ?? string.Empty);
            cmd.Parameters.AddWithValue("$at", at.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$u", (object?)seedUrl ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$trigger", PortalTrigger.Known(trigger));
            return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Closes a read row with its numbers. <paramref name="failure"/> is an exception type name, never a message.</summary>
    public void FinishRead(long readId, DateTimeOffset at, int pagesRead, int requests, int eventsFound,
        PortalReadCounts counts, PortalReadProblem problem, string? failure = null)
    {
        counts ??= PortalReadCounts.Zero;
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE portal_reads SET
                    site_id = COALESCE(site_id, (SELECT id FROM portal_sites WHERE seed_url = portal_reads.source_ref LIMIT 1)),
                    finished_at = $at, pages_read = $pages, requests = $requests, events_found = $events,
                    new_deadlines = $nd, new_events = $ne, time_changed = $tc, files = $f, gone = $g,
                    unchanged = $u, already_pending = $ap, undated = $ud, problem = $p, failure = $fail
                WHERE id = $id;
                """;
            cmd.Parameters.AddWithValue("$at", at.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$pages", pagesRead);
            cmd.Parameters.AddWithValue("$requests", requests);
            cmd.Parameters.AddWithValue("$events", eventsFound);
            cmd.Parameters.AddWithValue("$nd", counts.NewDeadlines);
            cmd.Parameters.AddWithValue("$ne", counts.NewEvents);
            cmd.Parameters.AddWithValue("$tc", counts.TimeChanged);
            cmd.Parameters.AddWithValue("$f", counts.Files);
            cmd.Parameters.AddWithValue("$g", counts.Gone);
            cmd.Parameters.AddWithValue("$u", counts.Unchanged);
            cmd.Parameters.AddWithValue("$ap", counts.AlreadyPending);
            cmd.Parameters.AddWithValue("$ud", counts.Undated);
            cmd.Parameters.AddWithValue("$p", ProblemText(problem));
            cmd.Parameters.AddWithValue("$fail", (object?)failure ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", readId);
            cmd.ExecuteNonQuery();
        }
    }

    public PortalReadRow? Read(long readId) => QueryReads("WHERE id = $id", ("$id", readId)).FirstOrDefault();

    /// <summary>The newest read that read at least one page (the settings card's "last read").</summary>
    /// <summary>The last read that read pages and was not cancelled: a cancelled read leaves "上次读取" as it was.</summary>
    public PortalReadRow? LastWithPages() =>
        QueryReads("WHERE pages_read > 0 AND problem <> 'cancelled' ORDER BY id DESC LIMIT 1").FirstOrDefault();

    /// <summary>
    /// 清空记录 in the privacy settings: deletes every request row and returns how many went. The read rows (the
    /// card's "上次读取") and the facts of cards still waiting stay; they are not the record of requests.
    /// </summary>
    public int ClearRequests()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM portal_requests;";
            return cmd.ExecuteNonQuery();
        }
    }

    // ---------- requests ----------

    /// <summary>
    /// Design 39, Z1: a read that was refused before any request leaves one row (no content, empty path, status 0). A failure to
    /// write, or no log at all, never changes what the caller returns.
    /// </summary>
    public static void Refusal(PortalReadLog? log, string action, string? url, string result, DateTimeOffset at)
    {
        try
        {
            log?.Write(null, new PortalRequestRecord(at, action, WebReader.HostOf(url ?? string.Empty) ?? string.Empty, string.Empty, null, 0, result, 0));
        }
        catch (Exception)
        {
            // R4: the record is not worth failing the read over
        }
    }

    /// <summary>One request or refusal; <paramref name="readId"/> is null for downloads, sign-in and sign-out.</summary>
    public void Write(long? readId, PortalRequestRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO portal_requests(read_id, at, action, host, path, file_name, status, result, bytes)
                VALUES ($r, $at, $action, $host, $path, $file, $status, $result, $bytes);
                """;
            cmd.Parameters.AddWithValue("$r", readId is > 0 ? (object)readId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$at", record.At.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$action", record.Action ?? string.Empty);
            cmd.Parameters.AddWithValue("$host", record.Host ?? string.Empty);
            cmd.Parameters.AddWithValue("$path", record.Path ?? string.Empty);
            cmd.Parameters.AddWithValue("$file", (object?)record.FileName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$status", record.Status);
            cmd.Parameters.AddWithValue("$result", record.Result ?? string.Empty);
            cmd.Parameters.AddWithValue("$bytes", Math.Max(0, record.Bytes));
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>The newest request rows, newest first.</summary>
    public IReadOnlyList<PortalRequestRow> Recent(int count)
    {
        var list = new List<PortalRequestRow>();
        if (count <= 0) return list;

        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT q.id, q.read_id, q.at, q.action, q.host, q.path, q.file_name, q.status, q.result,
                       COALESCE(r.trigger, 'manual')
                FROM portal_requests q LEFT JOIN portal_reads r ON r.id = q.read_id
                ORDER BY q.id DESC LIMIT $n;
                """;
            cmd.Parameters.AddWithValue("$n", count);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new PortalRequestRow(
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? null : reader.GetInt64(1),
                    ParseTime(reader.GetString(2)) ?? DateTimeOffset.MinValue,
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.GetInt32(7),
                    reader.GetString(8)) { Trigger = PortalTrigger.Known(reader.GetString(9)) });
            }
        }

        return list;
    }

    // ---------- retention ----------

    /// <summary>
    /// Deletes request and read rows older than <see cref="KeepDays"/> days before <paramref name="now"/> and
    /// returns how many went. Times are compared as instants, not as text (a row keeps its own offset).
    /// Card facts stay while their proposal is pending. Called once at start-up by <see cref="PortalService"/>.
    /// </summary>
    public int Prune(DateTimeOffset now)
    {
        var cutoff = now - TimeSpan.FromDays(KeepDays);
        lock (_sync)
        {
            using var conn = Open();

            var oldRequests = Older(conn, "SELECT id, at FROM portal_requests;", cutoff);
            var oldReads = Older(conn, "SELECT id, started_at FROM portal_reads;", cutoff);
            var oldCards = OlderCards(conn, cutoff);
            if (oldRequests.Count + oldReads.Count + oldCards.Count == 0) return 0;

            using var tx = conn.BeginTransaction();
            Delete(conn, tx, "DELETE FROM portal_requests WHERE id = $k;", oldRequests.Cast<object>());
            Delete(conn, tx, "DELETE FROM portal_reads WHERE id = $k;", oldReads.Cast<object>());
            Delete(conn, tx, "DELETE FROM portal_cards WHERE proposal_id = $k;", oldCards);
            tx.Commit();
            return oldRequests.Count + oldReads.Count + oldCards.Count;
        }
    }

    // ---------- card facts ----------

    /// <summary>Inserts or replaces the facts of each card (by proposal id).</summary>
    public void SaveCards(IEnumerable<PortalCardFacts> cards)
    {
        var list = (cards ?? []).Where(c => !string.IsNullOrWhiteSpace(c.ProposalId)).ToList();
        if (list.Count == 0) return;

        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            foreach (var card in list)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO portal_cards(proposal_id, read_id, kind, course, title, activity, due, due_time, end_time,
                                             old_due, old_time, status, updated_at, source_ref, event_id, note, mine_due, mine_time)
                    VALUES ($id, $read, $kind, $course, $title, $activity, $due, $dueTime, $endTime,
                            $oldDue, $oldTime, $status, $at, $src, $event, $note, $mineDue, $mineTime)
                    ON CONFLICT(proposal_id) DO UPDATE SET
                        read_id = excluded.read_id, kind = excluded.kind, course = excluded.course,
                        title = excluded.title, activity = excluded.activity, due = excluded.due,
                        due_time = excluded.due_time, end_time = excluded.end_time, old_due = excluded.old_due,
                        old_time = excluded.old_time, status = excluded.status, updated_at = excluded.updated_at,
                        source_ref = excluded.source_ref, event_id = COALESCE(excluded.event_id, portal_cards.event_id),
                        note = excluded.note, mine_due = excluded.mine_due, mine_time = excluded.mine_time;
                    """;
                cmd.Parameters.AddWithValue("$id", card.ProposalId);
                cmd.Parameters.AddWithValue("$read", card.ReadId);
                cmd.Parameters.AddWithValue("$kind", KindText(card.Kind));
                cmd.Parameters.AddWithValue("$course", card.Course ?? string.Empty);
                cmd.Parameters.AddWithValue("$title", card.Title ?? string.Empty);
                cmd.Parameters.AddWithValue("$activity", card.Activity is { } activity ? (object)activity.ToString().ToLowerInvariant() : DBNull.Value);
                cmd.Parameters.AddWithValue("$due", (object?)card.Due ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$dueTime", (object?)card.DueTime ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$endTime", (object?)card.EndTime ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$oldDue", (object?)card.OldDue ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$oldTime", (object?)card.OldTime ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$status", (object?)card.Status ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$at", card.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
                cmd.Parameters.AddWithValue("$src", (object?)card.SourceUrl ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$event", (object?)card.EventId ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$note", card.Note == PortalFlowNote.None ? DBNull.Value : Kebab(card.Note.ToString()));
                cmd.Parameters.AddWithValue("$mineDue", (object?)card.MineDue ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$mineTime", (object?)card.MineTime ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    /// <summary>The facts for these proposals; an id with no row (staged before v13, or by the command line) is left out.</summary>
    public IReadOnlyDictionary<string, PortalCardFacts> Cards(IEnumerable<string> proposalIds)
    {
        var result = new Dictionary<string, PortalCardFacts>(StringComparer.Ordinal);
        var ids = (proposalIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count == 0) return result;

        lock (_sync)
        {
            using var conn = Open();
            foreach (var chunk in ids.Chunk(200))
            {
                using var cmd = conn.CreateCommand();
                var names = new List<string>(chunk.Length);
                for (var i = 0; i < chunk.Length; i++)
                {
                    names.Add("$p" + i);
                    cmd.Parameters.AddWithValue("$p" + i, chunk[i]);
                }

                cmd.CommandText = $"""
                    SELECT proposal_id, read_id, kind, course, title, activity, due, due_time, end_time,
                           old_due, old_time, status, source_ref, updated_at, event_id, note, mine_due, mine_time
                    FROM portal_cards WHERE proposal_id IN ({string.Join(", ", names)});
                    """;
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (!TryKind(reader.GetString(2), out var kind)) continue;
                    var id = reader.GetString(0);
                    result[id] = new PortalCardFacts(
                        id,
                        reader.GetInt64(1),
                        kind,
                        reader.GetString(3),
                        reader.GetString(4),
                        reader.IsDBNull(5) ? null : ActivityOf(reader.GetString(5)),
                        Text(reader, 6), Text(reader, 7), Text(reader, 8), Text(reader, 9), Text(reader, 10),
                        Text(reader, 11), Text(reader, 12),
                        ParseTime(reader.GetString(13)) ?? DateTimeOffset.MinValue)
                    {
                        EventId = reader.IsDBNull(14) ? null : reader.GetInt64(14),
                        Note = reader.IsDBNull(15) ? PortalFlowNote.None
                            : Enum.GetValues<PortalFlowNote>().FirstOrDefault(n => Kebab(n.ToString()) == reader.GetString(15)),
                        MineDue = Text(reader, 16),
                        MineTime = Text(reader, 17),
                    };
                }
            }
        }

        return result;
    }

    // ---------- text forms (shared with the bridge through the request rows) ----------

    /// <summary>"none", "no-seed", "not-signed-in", "nothing-recognised", …: the read row's problem column.</summary>
    public static string ProblemText(PortalReadProblem problem) => Kebab(problem.ToString());

    /// <summary>"new-deadline", "new-event", "time-changed", "file", "gone": the card row's kind column.</summary>
    public static string KindText(PortalStagedKind kind) => Kebab(kind.ToString());

    private static bool TryKind(string text, out PortalStagedKind kind)
    {
        foreach (var value in Enum.GetValues<PortalStagedKind>())
        {
            if (KindText(value) != text) continue;
            kind = value;
            return true;
        }

        kind = default;
        return false;
    }

    private static PortalReadProblem ProblemOf(string text)
    {
        foreach (var value in Enum.GetValues<PortalReadProblem>())
            if (ProblemText(value) == text) return value;
        return PortalReadProblem.Failed;
    }

    private static PortalEventKind? ActivityOf(string text) =>
        Enum.TryParse<PortalEventKind>(text, ignoreCase: true, out var kind) ? kind : null;

    private static string Kebab(string name)
    {
        var sb = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0) sb.Append('-');
            sb.Append(char.ToLowerInvariant(name[i]));
        }

        return sb.ToString();
    }

    // ---------- storage helpers ----------

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private List<PortalReadRow> QueryReads(string where, params (string Name, object Value)[] parameters)
    {
        var list = new List<PortalReadRow>();
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT id, seed_host, started_at, finished_at, pages_read, requests, events_found,
                       new_deadlines, new_events, time_changed, files, gone, unchanged, already_pending, undated, problem
                FROM portal_reads {where};
                """;
            foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new PortalReadRow(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    ParseTime(reader.GetString(2)) ?? DateTimeOffset.MinValue,
                    reader.IsDBNull(3) ? null : ParseTime(reader.GetString(3)),
                    reader.GetInt32(4),
                    reader.GetInt32(5),
                    reader.GetInt32(6),
                    new PortalReadCounts(reader.GetInt32(7), reader.GetInt32(8), reader.GetInt32(9), reader.GetInt32(10),
                        reader.GetInt32(11), reader.GetInt32(12), reader.GetInt32(13), reader.GetInt32(14)),
                    ProblemOf(reader.GetString(15))));
            }
        }

        return list;
    }

    /// <summary>Ids of the rows whose time (column 1) is before <paramref name="cutoff"/>; an unreadable time counts as old.</summary>
    private static List<long> Older(SqliteConnection conn, string sql, DateTimeOffset cutoff)
    {
        var ids = new List<long>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var at = reader.IsDBNull(1) ? null : ParseTime(reader.GetString(1));
            if (at is null || at.Value < cutoff) ids.Add(reader.GetInt64(0));
        }

        return ids;
    }

    /// <summary>Card facts past the keep period whose proposal is decided or gone; a pending card keeps its facts.</summary>
    private static List<object> OlderCards(SqliteConnection conn, DateTimeOffset cutoff)
    {
        var ids = new List<object>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.proposal_id, c.updated_at FROM portal_cards c
            LEFT JOIN proposals p ON p.id = c.proposal_id
            WHERE (p.id IS NULL OR p.status <> 'Pending') AND COALESCE(c.state, '') <> 'declined';
            """;   // design 03, RT-6: a card set aside or in the bin keeps its facts however long it waits there
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var at = ParseTime(reader.GetString(1));
            if (at is null || at.Value < cutoff) ids.Add(reader.GetString(0));
        }

        return ids;
    }

    private static void Delete(SqliteConnection conn, SqliteTransaction tx, string sql, IEnumerable<object> keys)
    {
        foreach (var key in keys)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$k", key);
            cmd.ExecuteNonQuery();
        }
    }

    private static string? Text(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static DateTimeOffset? ParseTime(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
}
