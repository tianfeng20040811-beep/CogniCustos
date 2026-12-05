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
        var due = Text(root, "due");
        var time = Text(root, "time");
        if (string.IsNullOrWhiteSpace(due)) return ToolResult.Fail("the card has no date");

        var row = EventRow(conn, tx, eventId);
        if (row is null) return ToolResult.Fail($"no portal event #{eventId}");
        if (row.Value.TaskId is { } linked && TaskLive(conn, tx, linked)) return ToolResult.Ok0($"event #{eventId} is already task #{linked}");

        var taskId = tasks.AddPlanned(conn, tx, title, TaskDue.Format(due, time), PortalProposals.LevelFor(due), null);
        var blockId = schedule.Add(conn, tx, due, string.Empty, string.Empty, title, taskId);
        Exec(conn, tx, "UPDATE portal_events SET task_id = $t, block_id = $b, decision = NULL, decided_due = NULL, decided_time = NULL, decided_at = NULL WHERE id = $e;",
            ("$t", taskId), ("$b", blockId), ("$e", eventId));
        return ToolResult.Ok0($"task #{taskId} and all-day entry #{blockId} added for portal event #{eventId}");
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
        var due = Text(root, "due");
        var time = Text(root, "time");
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
        if (!RetimeTask(conn, tx, task, TaskDue.Format(due, time)!, "time changed on the portal"))
            return ToolResult.Fail($"no active task #{task}");
        if (blockId is { } block) RedateBlock(conn, tx, block, due, "time changed on the portal");
        return ToolResult.Ok0($"task #{task} now due {TaskDue.Format(due, time)}");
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
        if (row.BlockId is { } block) SqliteScheduleStore.Archive(conn, tx, block, "gone from the portal", null);
        return archived ? ToolResult.Ok0($"task #{task} archived") : ToolResult.Fail($"no active task #{task}");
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

        CopyArchived(conn, tx, "tasks", id, "superseded by a portal scan");
        Exec(conn, tx, "UPDATE tasks SET title = COALESCE($title, title), due = $due, level = $level WHERE id = $id;",
            ("$title", (object?)title ?? DBNull.Value), ("$due", string.IsNullOrWhiteSpace(due) ? DBNull.Value : due),
            ("$level", normalized), ("$id", id));
        return ToolResult.Ok0($"task #{id} changed in place");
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
        var title = PlannerTools.TitleWithPlace(Text(root, "title") ?? string.Empty, Text(root, "place"));
        if (Scalar(conn, tx, "SELECT id FROM schedule_blocks WHERE id = $id AND archived_at IS NULL;", ("$id", id)) is null)
            return ToolResult.Fail($"no active block #{id}");

        CopyArchived(conn, tx, "schedule_blocks", id, "superseded by a portal scan");
        Exec(conn, tx, "UPDATE schedule_blocks SET date = $d, start = $s, [end] = $e, title = $t WHERE id = $id;",
            ("$d", date), ("$s", start), ("$e", end), ("$t", title), ("$id", id));
        return ToolResult.Ok0($"block #{id} changed in place");
    }

    // ---------- pieces ----------

    private static bool RetimeTask(SqliteConnection conn, SqliteTransaction tx, int id, string due, string reason)
    {
        if (!TaskLive(conn, tx, id)) return false;
        CopyArchived(conn, tx, "tasks", id, reason);
        Exec(conn, tx, "UPDATE tasks SET due = $due WHERE id = $id;", ("$due", due), ("$id", id));
        return true;
    }

    private static void RedateBlock(SqliteConnection conn, SqliteTransaction tx, int id, string date, string reason)
    {
        if (Scalar(conn, tx, "SELECT id FROM schedule_blocks WHERE id = $id AND archived_at IS NULL;", ("$id", id)) is null) return;
        CopyArchived(conn, tx, "schedule_blocks", id, reason);
        Exec(conn, tx, "UPDATE schedule_blocks SET date = $d WHERE id = $id;", ("$d", date), ("$id", id));
    }

    /// <summary>An archived copy of a row (every column but the id), pointing at the row it came from.</summary>
    private static void CopyArchived(SqliteConnection conn, SqliteTransaction tx, string table, int id, string reason)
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
