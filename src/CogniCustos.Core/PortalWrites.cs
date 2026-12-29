using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The writes a portal card makes, all on the gate's own connection and transaction (design 03, 6.3): the gate previews
/// every change in a rolled-back transaction, so nothing here opens another connection, keeps state or touches a file.
/// A time change edits the same task and the same all-day entry in place (TM-4, TM-5): the id, the done mark, the level and
/// the parent stay; the old values are kept as an archived copy that points at the row it came from.
/// </summary>
internal static class PortalWrites
{
    /// <summary>
    /// <c>portal.add</c> (LK-1): the task (deadline with its time when the portal gave one), an all-day entry linked to it, and
    /// both ids on the event's row. An event already linked to a live task is a success that writes nothing.
    /// </summary>
    public static ToolResult Add(SqliteConnection conn, SqliteTransaction tx, SqliteTaskStore tasks, SqliteScheduleStore schedule, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        if (Long(root, "event") is not { } eventId) return ToolResult.Fail("the card names no portal event");
        var title = Text(root, "title") ?? string.Empty;
        var (due, time) = TaskDue.BeforeMidnight(Text(root, "due"), Text(root, "time"));
        if (string.IsNullOrWhiteSpace(due)) return ToolResult.Fail("the card has no date");

        var row = EventRow(conn, tx, eventId);
        if (row is null) return ToolResult.Fail($"no portal event #{eventId}");
        if (row.Value.TaskId is { } linked && TaskLive(conn, tx, linked)) return ToolResult.Wrote($"event #{eventId} is already task #{linked}");

        var taskId = tasks.AddPlanned(conn, tx, title, TaskDue.Format(due, time), PortalProposals.LevelFor(due), null);
        var blockId = schedule.Add(conn, tx, due, string.Empty, string.Empty, title, taskId);
        Exec(conn, tx, "UPDATE portal_events SET task_id = $t, block_id = $b, decision = NULL, decided_due = NULL, decided_time = NULL, decided_at = NULL WHERE id = $e;",
            ("$t", taskId), ("$b", blockId), ("$e", eventId));
        return ToolResult.Wrote($"task #{taskId} and all-day entry #{blockId} added for portal event #{eventId}",
            new WrittenRow(WrittenRow.Tasks, taskId, WrittenRow.Insert), new WrittenRow(WrittenRow.Blocks, blockId, WrittenRow.Insert));
    }

    /// <summary>
    /// <c>portal.retime</c> (TM-4): the same task's due and the same all-day entry's date. A card from a title match carries
    /// <c>task</c>: the link is written first (the task, and its entry on the old day with the same title).
    /// </summary>
    public static ToolResult Retime(SqliteConnection conn, SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        if (Long(root, "event") is not { } eventId) return ToolResult.Fail("the card names no portal event");
        var (due, time) = TaskDue.BeforeMidnight(Text(root, "due"), Text(root, "time"));
        if (string.IsNullOrWhiteSpace(due)) return ToolResult.Fail("the card has no date");
        if (EventRow(conn, tx, eventId) is not { } row) return ToolResult.Fail($"no portal event #{eventId}");

        var taskId = row.TaskId;
        var blockId = row.BlockId;
        if (Long(root, "task") is { } named)
        {
            taskId = (int)named;
            blockId = Scalar(conn, tx, """
                SELECT b.id FROM schedule_blocks b JOIN tasks t ON t.id = $t
                WHERE b.archived_at IS NULL AND (b.task_id = $t OR (b.title = t.title AND b.date = substr(COALESCE(t.due, ''), 1, 10)))
                ORDER BY b.id LIMIT 1;
                """, ("$t", taskId)) is { } found ? (int)found : null;
            Exec(conn, tx, "UPDATE portal_events SET task_id = $t, block_id = $b WHERE id = $e;",
                ("$t", taskId), ("$b", (object?)blockId ?? DBNull.Value), ("$e", eventId));
        }

        if (taskId is not { } task || !TaskLive(conn, tx, task)) return ToolResult.Fail("the task this card would change is no longer there");
        if (RetimeTask(conn, tx, task, TaskDue.Format(due, time)!, "time changed on the portal") is not { } wrote)
            return ToolResult.Fail($"no active task #{task}");
        var moved = blockId is { } block ? RedateBlock(conn, tx, block, due, "time changed on the portal") : null;
        return ToolResult.Wrote($"task #{task} now due {TaskDue.Format(due, time)}", moved is null ? [wrote] : [wrote, moved]);
    }

    /// <summary>
    /// <c>portal.archive</c> (GN-6): the task and its all-day entry linked to the event, by id. A card without <c>event</c>
    /// (from before) fails: archiving by title could hit someone else's task of the same name.
    /// </summary>
    public static ToolResult Archive(SqliteConnection conn, SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        if (Long(doc.RootElement, "event") is not { } eventId) return ToolResult.Fail("an old card without its event; read the portal again");
        if (EventRow(conn, tx, eventId) is not { } row) return ToolResult.Fail($"no portal event #{eventId}");
        if (row.TaskId is not { } task) return ToolResult.Fail("no task is linked to this event");
        var archived = SqliteTaskStore.Archive(conn, tx, task, "gone from the portal", null);
        var rows = new List<WrittenRow> { new(WrittenRow.Tasks, task, WrittenRow.Archive) };
        if (row.BlockId is { } block && SqliteScheduleStore.Archive(conn, tx, block, "gone from the portal", null))
            rows.Add(new WrittenRow(WrittenRow.Blocks, block, WrittenRow.Archive));
        return archived ? ToolResult.Wrote($"task #{task} archived", [.. rows]) : ToolResult.Fail($"no active task #{task}");
    }

    /// <summary>
    /// <c>tasks.update</c> in place (TM-5): title, due and level of the same task; done stays as it is. The old values are an
    /// archived copy pointing at this row.
    /// </summary>
    public static ToolResult UpdateTask(SqliteConnection conn, SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var id = root.GetProperty("id").GetInt32();
        var title = Text(root, "title");
        var due = Text(root, "due");
        var level = Text(root, "level") ?? "short";
        if (!SqliteTaskStore.TryNormalizeLevel(level, out var normalized))
            return ToolResult.Fail($"unknown level '{level}' (expected long | mid | short)");
        if (!TaskLive(conn, tx, id)) return ToolResult.Fail($"no active task #{id}");

        var copy = CopyArchived(conn, tx, "tasks", id, Text(root, "reason") ?? "superseded by a portal scan");   // a change typed in the chat says so (design 50 B)
        Exec(conn, tx, "UPDATE tasks SET title = COALESCE($title, title), due = $due, level = $level WHERE id = $id;",
            ("$title", (object?)title ?? DBNull.Value), ("$due", string.IsNullOrWhiteSpace(due) ? DBNull.Value : due),
            ("$level", normalized), ("$id", id));
        return ToolResult.Wrote($"task #{id} changed in place", new WrittenRow(WrittenRow.Tasks, id, WrittenRow.Update, copy));
    }

    /// <summary>
    /// <c>tasks.complete</c>: the task as it was is kept as an archived copy first, so the group can be taken back (design 48, 4-3 R3).
    /// One marked done already is left as it is and nothing is noted.
    /// </summary>
    public static ToolResult Complete(SqliteConnection conn, SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var id = doc.RootElement.GetProperty("id").GetInt32();
        if (!TaskLive(conn, tx, id)) return ToolResult.Fail($"no task #{id}");
        if (Scalar(conn, tx, "SELECT done FROM tasks WHERE id = $id;", ("$id", id)) == 1) return ToolResult.Wrote($"task #{id} was done already");
        var copy = CopyArchived(conn, tx, "tasks", id, "before it was marked done");
        Exec(conn, tx, "UPDATE tasks SET done = 1 WHERE id = $id;", ("$id", id));
        return ToolResult.Wrote($"task #{id} marked done", new WrittenRow(WrittenRow.Tasks, id, WrittenRow.Update, copy));
    }

    /// <summary><c>schedule.update</c> in place (TM-5): the same entry's date, times and title; the old values archived as a copy.</summary>
    public static ToolResult UpdateBlock(SqliteConnection conn, SqliteTransaction tx, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var id = root.GetProperty("id").GetInt32();
        var date = Text(root, "date") ?? string.Empty;
        var start = Text(root, "start") ?? string.Empty;
        var end = Text(root, "end") ?? string.Empty;
        // design 48, 4-10 R2: the place has its own column. A card that names no place leaves the entry's place as it is (a portal
        // retime knows none); one staged before the column carries it at the end of its title, and it is taken off there
        var namesPlace = root.TryGetProperty("place", out var given) && given.ValueKind is JsonValueKind.String or JsonValueKind.Null;
        var (title, place) = PlannerTools.TitleAndPlace(Text(root, "title") ?? string.Empty, Text(root, "place"));
        if (Scalar(conn, tx, "SELECT id FROM schedule_blocks WHERE id = $id AND archived_at IS NULL;", ("$id", id)) is null)
            return ToolResult.Fail($"no active block #{id}");

        var copy = CopyArchived(conn, tx, "schedule_blocks", id, Text(root, "reason") ?? "superseded by a portal scan");   // a change typed in the chat says so (design 50 B)
        // design 50, B6: a chat card changes the title never and the place only when asked. What the student wrote into the entry on the
        // Calendar page while the card waited stays
        string? newTitle = title;
        if (root.TryGetProperty("was", out var was) && was.ValueKind == JsonValueKind.Object)
        {
            if (title == Text(was, "title")) newTitle = null;
            if (place == Text(was, "place")) (namesPlace, place) = (false, null);
        }

        if (namesPlace || place is not null)
            Exec(conn, tx, "UPDATE schedule_blocks SET date = $d, start = $s, [end] = $e, title = COALESCE($t, title), place = $p WHERE id = $id;",
                ("$d", date), ("$s", start), ("$e", end), ("$t", (object?)newTitle ?? DBNull.Value), ("$p", (object?)place ?? DBNull.Value), ("$id", id));
        else
            Exec(conn, tx, "UPDATE schedule_blocks SET date = $d, start = $s, [end] = $e, title = COALESCE($t, title) WHERE id = $id;",
                ("$d", date), ("$s", start), ("$e", end), ("$t", (object?)newTitle ?? DBNull.Value), ("$id", id));
        // design 48, 4-4 R7: another class link; a card that names none leaves the entry's
        if (Text(root, "link") is { Length: > 0 } link && MeetingLinks.HostOf(link).Length > 0)
            Exec(conn, tx, "UPDATE schedule_blocks SET link = $l WHERE id = $id;", ("$l", link.Trim()), ("$id", id));
        return ToolResult.Wrote($"block #{id} changed in place", new WrittenRow(WrittenRow.Blocks, id, WrittenRow.Update, copy));
    }

    /// <summary><c>schedule.archive</c> and <c>tasks.archive</c> (design 48, 4-4 R6): a notice says it is called off. One archived already is a card that has nothing left to do.</summary>
    public static ToolResult ArchiveRow(SqliteConnection conn, SqliteTransaction tx, string table, string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var id = root.GetProperty("id").GetInt32();
        var why = Text(root, "reason") ?? NoticeChanges.Reason;
        var gone = table == WrittenRow.Tasks ? SqliteTaskStore.Archive(conn, tx, id, why, null) : SqliteScheduleStore.Archive(conn, tx, id, why, null);
        return gone ? ToolResult.Wrote($"{(table == WrittenRow.Tasks ? "task" : "block")} #{id} archived", new WrittenRow(table, id, WrittenRow.Archive))
            : ToolResult.Fail($"no active {(table == WrittenRow.Tasks ? "task" : "block")} #{id}");
    }

    // ---------- taken back (design 48, 4-3 R6) ----------

    /// <summary>
    /// A confirmed portal card was undone: it is noted the way the card's second button would have been (<see cref="PortalService.Decline"/>),
    /// in the undo's own transaction. The same thing is not asked about again until the portal changes it. A card that waits about
    /// the task that is gone again goes too.
    /// </summary>
    public static void Undone(SqliteConnection conn, SqliteTransaction tx, Proposal proposal, DateTimeOffset now)
    {
        var target = proposal.Target;
        if (target is not (PortalProposals.TargetAdd or PortalProposals.TargetRetime or PortalProposals.TargetArchive)) return;
        using var doc = JsonDocument.Parse(proposal.Payload);
        var root = doc.RootElement;
        if (Long(root, "event") is not { } eventId || EventRow(conn, tx, eventId) is null) return;
        var at = now.ToString("O", CultureInfo.InvariantCulture);

        // the "no" is about what the student last saw: the portal's value now, or the card's own when a card about a newer one still waits
        void Decided(string decision, bool withValue) => Exec(conn, tx, """
            UPDATE portal_events SET decision = $d, decided_at = $at,
                decided_due = CASE WHEN $v = 0 THEN NULL WHEN due IS NULL OR EXISTS (SELECT 1 FROM portal_cards c WHERE c.event_id = $e AND c.state = 'waiting') THEN $due ELSE due END,
                decided_time = CASE WHEN $v = 0 THEN NULL WHEN due IS NULL OR EXISTS (SELECT 1 FROM portal_cards c WHERE c.event_id = $e AND c.state = 'waiting') THEN $time ELSE due_time END
            WHERE id = $e;
            """, ("$d", decision), ("$v", withValue ? 1 : 0), ("$due", (object?)Text(root, "due") ?? DBNull.Value),
            ("$time", (object?)Text(root, "time") ?? DBNull.Value), ("$at", at), ("$e", eventId));
        void Card(string state, string? reason) => Exec(conn, tx, "UPDATE portal_cards SET state = $s, reason = $r, decided_at = $at WHERE proposal_id = $p;",
            ("$s", state), ("$r", (object?)reason ?? DBNull.Value), ("$at", at), ("$p", proposal.Id));

        switch (target)
        {
            case PortalProposals.TargetAdd:
                Exec(conn, tx, "UPDATE portal_events SET task_id = NULL, block_id = NULL WHERE id = $e;", ("$e", eventId));
                Decided("declined", true);
                Card("declined", "student");
                Exec(conn, tx, """
                    UPDATE proposals SET status = 'Rejected', decided_at = $at
                    WHERE status = 'Pending' AND id IN (SELECT proposal_id FROM portal_cards WHERE event_id = $e AND state = 'waiting');
                    UPDATE portal_cards SET state = 'dropped', decided_at = $at WHERE event_id = $e AND state = 'waiting';
                    """, ("$at", at), ("$e", eventId));
                break;
            case PortalProposals.TargetRetime:
                Decided("kept-time", true);
                // a card about the student's own task of the same name has nothing more to offer; a moved time can be put back
                if (Long(root, "task") is null) Card("declined", "student");
                else Card("dropped", null);
                break;
            default:
                // archived because the portal no longer showed it: the task and its entry are live again and the event is theirs again
                var task = Scalar(conn, tx, "SELECT row_id FROM proposal_writes WHERE proposal_id = $p AND table_name = 'tasks' LIMIT 1;", ("$p", proposal.Id));
                var block = Scalar(conn, tx, "SELECT row_id FROM proposal_writes WHERE proposal_id = $p AND table_name = 'schedule_blocks' LIMIT 1;", ("$p", proposal.Id));
                Exec(conn, tx, "UPDATE portal_events SET task_id = $t, block_id = $b WHERE id = $e;",
                    ("$t", (object?)task ?? DBNull.Value), ("$b", (object?)block ?? DBNull.Value), ("$e", eventId));
                Decided("kept", false);
                Card("kept", null);
                break;
        }
    }

    // ---------- pieces ----------

    private static WrittenRow? RetimeTask(SqliteConnection conn, SqliteTransaction tx, int id, string due, string reason)
    {
        if (!TaskLive(conn, tx, id)) return null;
        var copy = CopyArchived(conn, tx, "tasks", id, reason);
        Exec(conn, tx, "UPDATE tasks SET due = $due WHERE id = $id;", ("$due", due), ("$id", id));
        return new WrittenRow(WrittenRow.Tasks, id, WrittenRow.Update, copy);
    }

    private static WrittenRow? RedateBlock(SqliteConnection conn, SqliteTransaction tx, int id, string date, string reason)
    {
        if (Scalar(conn, tx, "SELECT id FROM schedule_blocks WHERE id = $id AND archived_at IS NULL;", ("$id", id)) is null) return null;
        var copy = CopyArchived(conn, tx, "schedule_blocks", id, reason);
        Exec(conn, tx, "UPDATE schedule_blocks SET date = $d WHERE id = $id;", ("$d", date), ("$id", id));
        return new WrittenRow(WrittenRow.Blocks, id, WrittenRow.Update, copy);
    }

    /// <summary>An archived copy of a row (every column but the id), pointing at the row it came from. Returns the copy's id.</summary>
    internal static int CopyArchived(SqliteConnection conn, SqliteTransaction tx, string table, int id, string reason)
    {
        var columns = new List<string>();
        using (var info = conn.CreateCommand())
        {
            info.Transaction = tx;
            info.CommandText = $"PRAGMA table_info({table});";
            using var reader = info.ExecuteReader();
            while (reader.Read())
            {
                var name = reader.GetString(1);
                if (name is not ("id" or "archived_at" or "archived_reason" or "superseded_by")) columns.Add(name);
            }
        }

        var list = string.Join(", ", columns);
        Exec(conn, tx, $"""
            INSERT INTO {table}({list}, archived_at, archived_reason, superseded_by)
            SELECT {list}, $at, $why, id FROM {table} WHERE id = $id;
            """, ("$at", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture)), ("$why", reason), ("$id", id));
        return (int)Scalar(conn, tx, "SELECT last_insert_rowid();")!.Value;
    }

    private static (int? TaskId, int? BlockId)? EventRow(SqliteConnection conn, SqliteTransaction tx, long id)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT task_id, block_id FROM portal_events WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return (reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1));
    }

    private static bool TaskLive(SqliteConnection conn, SqliteTransaction tx, int id) =>
        Scalar(conn, tx, "SELECT id FROM tasks WHERE id = $id AND archived_at IS NULL;", ("$id", id)) is not null;

    private static long? Scalar(SqliteConnection conn, SqliteTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteScalar() is { } v and not DBNull ? Convert.ToInt64(v, CultureInfo.InvariantCulture) : null;
    }

    private static void Exec(SqliteConnection conn, SqliteTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        cmd.ExecuteNonQuery();
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static long? Long(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : null;
}
