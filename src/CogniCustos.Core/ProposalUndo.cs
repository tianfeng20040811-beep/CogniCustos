using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-3: a confirmed proposal can be taken back as one group. While it is applied, the gate notes in proposal_writes each
/// row it wrote and how that row looked right after (R1, R2). Taking it back compares every row with that note (R4): what is still as
/// written goes back, what the student changed since stays unless they tick it. Nothing is deleted (R5): an added row is archived
/// ("undone"), an updated one gets its old values back from its archived copy, an archived one is live again.
/// Everything here runs on the gate's own connection and transaction.
/// </summary>
internal static class ProposalUndo
{
    /// <summary>The reason an undone row, or the copy of what it held, is archived with.</summary>
    public const string Reason = "undone";

    private static readonly HashSet<string> Bookkeeping = new(StringComparer.OrdinalIgnoreCase) { "id", "archived_at", "archived_reason", "superseded_by" };

    /// <summary>A link to another row that is cleared when that row is deleted: not something the student changed here.</summary>
    private static readonly HashSet<string> Links = new(StringComparer.OrdinalIgnoreCase) { "task_id", "parent_id" };

    private sealed record Write(int Ord, string Table, int RowId, string Op, int? CopyId, JsonObject After);

    /// <summary>One row of the group, all its writes in order, and how it is now (null: deleted).</summary>
    private sealed record Row(string Table, int RowId, IReadOnlyList<Write> Writes, JsonObject? Now, UndoItemState State)
    {
        public JsonObject After => Writes[^1].After;

        public bool IsTask => Table == WrittenRow.Tasks;
    }

    /// <summary>What goes together (R6): a task and its own calendar entry, or a single row.</summary>
    private sealed record Unit(int Key, IReadOnlyList<Row> Rows, UndoItemState State);

    // ---------- while the proposal is applied ----------

    /// <summary>
    /// R2: after all the changes of a set were applied, inside its transaction. A write that did not say which rows it touched leaves
    /// the whole set without a record; so does a set that wrote nothing.
    /// </summary>
    public static void Record(SqliteConnection conn, SqliteTransaction tx, string proposalId, IReadOnlyList<ToolResult> results)
    {
        Exec(conn, tx, "DELETE FROM proposal_writes WHERE proposal_id = $p;", ("$p", proposalId));
        if (results.Any(r => r.Rows is null)) return;
        var rows = results.SelectMany(r => r.Rows!).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (Read(conn, tx, row.Table, row.RowId) is not { } after)
                throw new InvalidOperationException($"{row.Table} #{row.RowId} was reported as written but is not there");
            Exec(conn, tx, """
                INSERT INTO proposal_writes(proposal_id, ord, table_name, row_id, op, copy_id, after)
                VALUES ($p, $o, $t, $r, $op, $c, $a);
                """, ("$p", proposalId), ("$o", i), ("$t", row.Table), ("$r", row.RowId), ("$op", row.Op),
                ("$c", (object?)row.CopyId ?? DBNull.Value), ("$a", after.ToJsonString()));
        }
    }

    // ---------- what it would do ----------

    public static UndoPreview Preview(SqliteConnection conn, SqliteTransaction? tx, Proposal proposal)
    {
        if (proposal.UndoneAt is null && proposal.Status != ProposalStatus.Approved) return UndoPreview.None;
        var items = Units(conn, tx, proposal.Id).Select(Item).ToList();
        // taken back once is enough (R5); what it had written is still named
        return new UndoPreview(proposal.UndoneAt is null && items.Any(i => i.State != UndoItemState.Gone), items, proposal.UndoneAt);
    }

    /// <summary>The thing as it is now (as it was written, when it is gone): a calendar entry's own time, a task's deadline.</summary>
    private static UndoItem Item(Unit unit)
    {
        var task = unit.Rows.FirstOrDefault(r => r.IsTask);
        var block = unit.Rows.FirstOrDefault(r => !r.IsTask);
        var values = (task ?? block!) is var head && head.Now is { } now ? now : head.After;
        string? date = null, start = null, end = null;
        if (task is null)
        {
            date = Text(values, "date");
            start = Text(values, "start");
            end = Text(values, "end");
        }
        else if (TaskDue.TryParse(Text(values, "due"), out var day, out var time))
        {
            date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            start = time?.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        return new UndoItem(unit.Key, Text(values, "title") ?? string.Empty, date,
            string.IsNullOrWhiteSpace(start) ? null : start, string.IsNullOrWhiteSpace(end) ? null : end, task is not null, block is not null, unit.State)
            { Restores = !unit.Rows.Any(r => r.Writes.Any(w => w.Op == WrittenRow.Insert)) };
    }

    // ---------- doing it ----------

    /// <summary>
    /// R5: takes back every unit still as written, and the changed ones named in <paramref name="also"/>. Returns how many were taken
    /// back and how many were left. Throws when a row cannot be put back: the caller rolls everything back.
    /// </summary>
    public static (int Undone, int Left) Run(SqliteConnection conn, SqliteTransaction tx, string proposalId, IReadOnlyCollection<int> also, DateTimeOffset now)
    {
        var undone = 0;
        var left = 0;
        foreach (var unit in Units(conn, tx, proposalId))
        {
            if (unit.State == UndoItemState.Gone) continue;
            if (unit.State != UndoItemState.AsWritten && !also.Contains(unit.Key))
            {
                left++;
                continue;
            }

            foreach (var row in unit.Rows.Where(r => r.State != UndoItemState.Gone)) TakeBack(conn, tx, row, now);
            undone++;
        }

        return (undone, left);
    }

    private static void TakeBack(SqliteConnection conn, SqliteTransaction tx, Row row, DateTimeOffset now)
    {
        // the group added this row: whatever it did to it afterwards goes with it
        if (row.Writes.Any(w => w.Op == WrittenRow.Insert))
        {
            Expect(Exec(conn, tx, $"UPDATE {row.Table} SET archived_at = $at, archived_reason = $why WHERE id = $id AND archived_at IS NULL;",
                ("$at", now.ToString("O", CultureInfo.InvariantCulture)), ("$why", Reason), ("$id", row.RowId)), row);
            return;
        }

        if (row.Writes.Any(w => w.Op == WrittenRow.Archive))
            Expect(Exec(conn, tx, $"UPDATE {row.Table} SET archived_at = NULL, archived_reason = NULL, superseded_by = NULL WHERE id = $id;", ("$id", row.RowId)), row);

        if (row.Writes.FirstOrDefault(w => w.Op == WrittenRow.Update) is not { } first) return;
        if (first.CopyId is not { } copyId || Read(conn, tx, row.Table, copyId) is not { } old)
            throw new InvalidOperationException($"the old values of {row.Table} #{row.RowId} are not there");

        // only what the group changed goes back: something else the student set on the same row since is theirs and stays
        var back = old.Where(p => !Bookkeeping.Contains(p.Key) && row.After.ContainsKey(p.Key) && !Same(p.Value, row.After[p.Key])).ToList();
        if (back.Count == 0) return;
        PortalWrites.CopyArchived(conn, tx, row.Table, row.RowId, Reason); // what it held until now is kept too
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"UPDATE {row.Table} SET {string.Join(", ", back.Select((p, i) => $"[{p.Key}] = $v{i}"))} WHERE id = $id;";
        for (var i = 0; i < back.Count; i++) cmd.Parameters.AddWithValue("$v" + i.ToString(CultureInfo.InvariantCulture), Value(back[i].Value));
        cmd.Parameters.AddWithValue("$id", row.RowId);
        Expect(cmd.ExecuteNonQuery(), row);
    }

    private static void Expect(int changed, Row row)
    {
        if (changed != 1) throw new InvalidOperationException($"{row.Table} #{row.RowId} could not be put back");
    }

    // ---------- the group as it is now ----------

    private static List<Unit> Units(SqliteConnection conn, SqliteTransaction? tx, string proposalId)
    {
        var writes = new List<Write>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT ord, table_name, row_id, op, copy_id, after FROM proposal_writes WHERE proposal_id = $p ORDER BY ord;";
            cmd.Parameters.AddWithValue("$p", proposalId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                writes.Add(new Write(r.GetInt32(0), r.GetString(1), r.GetInt32(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetInt32(4),
                    (JsonObject)JsonNode.Parse(r.GetString(5))!));
        }

        // a term's dates are eighty rows, and the list of confirmed groups reads twenty groups: one query a table, not one a row
        var current = writes.Select(w => w.Table).Distinct().ToDictionary(t => t,
            t => ReadMany(conn, tx, t, "id IN (SELECT row_id FROM proposal_writes WHERE proposal_id = $key AND table_name = $table)", proposalId));
        var rows = writes.GroupBy(w => (w.Table, w.RowId))
            .Select(g =>
            {
                var now = current[g.Key.Table].GetValueOrDefault(g.Key.RowId);
                var list = g.OrderBy(w => w.Ord).ToList();
                return new Row(g.Key.Table, g.Key.RowId, list, now, StateOf(list[^1].After, now));
            })
            .ToList();

        // R6: a task and the calendar entry that is its own (linked to it, or the same title on the same day in the same group)
        var units = new List<Unit>();
        var paired = new HashSet<(string, int)>();
        foreach (var task in rows.Where(r => r.IsTask))
        {
            var blocks = rows.Where(r => !r.IsTask && !paired.Contains((r.Table, r.RowId)) && Belongs(r, task)).ToList();
            foreach (var b in blocks) paired.Add((b.Table, b.RowId));
            units.Add(Together([task, .. blocks]));
        }

        units.AddRange(rows.Where(r => !r.IsTask && !paired.Contains((r.Table, r.RowId))).Select(r => Together([r])));
        return units.OrderBy(u => u.Key).ToList();
    }

    private static bool Belongs(Row block, Row task)
    {
        if (Text(block.After, "task_id") is { } link) return link == task.RowId.ToString(CultureInfo.InvariantCulture);
        return Text(task.After, "due") is { Length: >= 10 } due && due[..10] == Text(block.After, "date")
               && string.Equals(Text(task.After, "title"), Text(block.After, "title"), StringComparison.Ordinal);
    }

    private static Unit Together(IReadOnlyList<Row> rows)
    {
        var state = rows.All(r => r.State == UndoItemState.Gone) ? UndoItemState.Gone
            : rows.Any(r => r.State == UndoItemState.Done) ? UndoItemState.Done
            : rows.Any(r => r.State != UndoItemState.AsWritten) ? UndoItemState.Changed   // one of the two deleted is a change too
            : UndoItemState.AsWritten;
        return new Unit(rows.Min(r => r.Writes[0].Ord), rows, state);
    }

    private static UndoItemState StateOf(JsonObject after, JsonObject? now)
    {
        // deleted, archived by something else, or (a row the group archived) live again: nothing is left to take back
        if (now is null || Archived(after) != Archived(now)) return UndoItemState.Gone;
        var differs = after.Where(p => !Bookkeeping.Contains(p.Key) && now.ContainsKey(p.Key) && !Same(p.Value, now[p.Key])
                                       && !(Links.Contains(p.Key) && now[p.Key] is null)).Select(p => p.Key).ToList();
        if (differs.Count == 0) return UndoItemState.AsWritten;
        return differs.Contains("done") && Text(now, "done") == "1" ? UndoItemState.Done : UndoItemState.Changed;
    }

    private static bool Archived(JsonObject row) => row["archived_at"] is not null;

    // ---------- rows as JSON ----------

    /// <summary>A row with every column it has now; null when there is none with that id.</summary>
    private static JsonObject? Read(SqliteConnection conn, SqliteTransaction? tx, string table, int id) =>
        ReadMany(conn, tx, table, "id = $key", id).GetValueOrDefault(id);

    private static Dictionary<int, JsonObject> ReadMany(SqliteConnection conn, SqliteTransaction? tx, string table, string where, object key)
    {
        // the name goes into the statements here: only the two tables the record is for
        if (table is not (WrittenRow.Tasks or WrittenRow.Blocks)) throw new ArgumentException($"no undo for table '{table}'", nameof(table));
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"SELECT * FROM {table} WHERE {where};";
        cmd.Parameters.AddWithValue("$key", key);
        if (where.Contains("$table", StringComparison.Ordinal)) cmd.Parameters.AddWithValue("$table", table);
        using var r = cmd.ExecuteReader();
        var rows = new Dictionary<int, JsonObject>();
        while (r.Read())
        {
            var row = new JsonObject();
            for (var i = 0; i < r.FieldCount; i++)
                row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i) switch
                {
                    long n => JsonValue.Create(n),
                    double d => JsonValue.Create(d),
                    var other => JsonValue.Create(Convert.ToString(other, CultureInfo.InvariantCulture)),
                };
            rows[r.GetInt32(r.GetOrdinal("id"))] = row;
        }

        return rows;
    }

    private static bool Same(JsonNode? a, JsonNode? b) => (a?.ToJsonString() ?? "null") == (b?.ToJsonString() ?? "null");

    private static string? Text(JsonObject row, string name) => row[name]?.ToString();

    private static object Value(JsonNode? node)
    {
        if (node is null) return DBNull.Value;
        if (node.GetValueKind() == JsonValueKind.String) return node.GetValue<string>();
        return node.AsValue().TryGetValue<long>(out var n) ? n : node.GetValue<double>();
    }

    private static int Exec(SqliteConnection conn, SqliteTransaction tx, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteNonQuery();
    }
}
