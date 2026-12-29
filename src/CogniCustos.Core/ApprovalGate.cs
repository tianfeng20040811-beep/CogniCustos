using System.Text.Json;
using System.Text.Json.Serialization;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The confirmation handler (docs/PARTITION-MODEL.md §1.3 and §6.2).
///
/// - a proposal is a **change set**: one card, one decision, one transaction;
/// - database targets are applied inside one SQLite transaction, so a set lands
///   completely or not at all;
/// - a failed set stays Pending, ready for the user to look at it again;
/// - proposals live in the database; <c>proposals.json</c> is an export for humans,
///   never read back.
/// </summary>
public sealed class ApprovalGate : IApprovalGate
{
    private readonly string _connectionString;
    private readonly string _exportPath;
    private readonly object _sync = new();

    /// <summary>Applied inside the set's transaction (main database targets).</summary>
    private readonly Dictionary<string, Func<SqliteConnection, SqliteTransaction, string, ToolResult>> _dbAppliers =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Applied outside a transaction (file-backed targets, e.g. the knowledge base): such a change is
    /// always alone in its set, and it runs before the set's short "approved" transaction opens.
    /// </summary>
    private readonly Dictionary<string, Func<string, ToolResult>> _appliers =
        new(StringComparer.OrdinalIgnoreCase);

    public ApprovalGate(string dbPath, string? exportPath = null)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();
        _exportPath = exportPath ?? Path.Combine(dir ?? ".", "proposals.json");

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
        Export();
    }

    // ---------- registration ----------

    public void RegisterApplier(string target, Func<string, ToolResult> apply)
    {
        lock (_sync) _appliers[target] = apply;
    }

    /// <summary>Register a target that can be applied inside the change set's transaction.</summary>
    public void RegisterTransactionalApplier(string target,
        Func<SqliteConnection, SqliteTransaction, string, ToolResult> apply)
    {
        lock (_sync) _dbAppliers[target] = apply;
    }

    // ---------- proposing ----------

    public Proposal Propose(string title, string summary, string target, string payload) =>
        ProposeSet(title, summary, [new Change(target, payload)]);

    public Proposal ProposeSet(string title, string summary, IReadOnlyList<Change> changes,
        string? tag = null)
    {
        if (changes.Count == 0) throw new ArgumentException("a proposal needs at least one change", nameof(changes));

        var proposal = new Proposal(
            Id: NewId(),
            Title: title,
            Summary: summary,
            Changes: changes.ToList(),
            Status: ProposalStatus.Pending,
            CreatedAt: DateTimeOffset.Now,
            Tag: tag);

        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();

            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO proposals(id, title, summary, status, created_at, decided_at, tag)
                    VALUES ($id, $t, $s, 'Pending', $c, NULL, $tag);
                    """;
                cmd.Parameters.AddWithValue("$id", proposal.Id);
                cmd.Parameters.AddWithValue("$t", title);
                cmd.Parameters.AddWithValue("$s", summary);
                cmd.Parameters.AddWithValue("$c", proposal.CreatedAt.ToString("O"));
                cmd.Parameters.AddWithValue("$tag", (object?)tag ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            InsertChanges(conn, tx, proposal.Id, changes);

            tx.Commit();
            Export();
        }

        return proposal;
    }

    // ---------- queries ----------

    public IReadOnlyList<Proposal> All()
    {
        lock (_sync)
        {
            using var conn = Open();
            return Query(conn, null, null);
        }
    }

    public IReadOnlyList<Proposal> Pending()
    {
        lock (_sync)
        {
            using var conn = Open();
            return Query(conn, ProposalStatus.Pending, null);
        }
    }

    public Proposal? Get(string id)
    {
        lock (_sync)
        {
            using var conn = Open();
            var list = Query(conn, null, id);
            return list.Count > 0 ? list[0] : null;
        }
    }

    // ---------- deciding ----------

    /// <summary>12-23: a card that changes an entry or a task which was deleted since: said in the student's words, not "no active block #3".</summary>
    public static string? Gone(string? problem) => GoneThing.Match(problem ?? string.Empty) is not { Success: true } m ? null
        : m.Groups["what"].Value == "block" ? PromptLanguage.L("这条安排已经不在日历里了，日历没有变。这张卡可以忽略。", "This entry is no longer in your calendar, so nothing was changed. You can ignore this card.")
        : PromptLanguage.L("这个任务已经不在了，什么都没有变。这张卡可以忽略。", "This task is no longer there, so nothing was changed. You can ignore this card.");

    private static readonly System.Text.RegularExpressions.Regex GoneThing = new(@"\bno (?:active )?(?<what>task|block) #\d+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public ToolResult Approve(string id)
    {
        lock (_sync)
        {
            var proposal = Get(id);
            if (proposal is null) return ToolResult.Fail($"no proposal '{id}'");
            if (proposal.Status != ProposalStatus.Pending)
                return ToolResult.Fail($"proposal '{id}' is already {proposal.Status}");

            var unknown = proposal.Changes.FirstOrDefault(c =>
                !_dbAppliers.ContainsKey(c.Target) && !_appliers.ContainsKey(c.Target));
            if (unknown is not null)
                return ToolResult.Fail($"no applier registered for target '{unknown.Target}'");

            // A file-backed target cannot be rolled back, so it may not share a set.
            if (proposal.Changes.Count > 1 && proposal.Changes.Any(c => !_dbAppliers.ContainsKey(c.Target)))
                return ToolResult.Fail(
                    "a change set with a file-backed target cannot be applied atomically; propose it alone");

            // A lone file-backed change runs before any transaction is open: it writes through its own
            // connection (the knowledge base, for a course file), which would otherwise wait on this
            // set's write lock. Only the decision itself is then recorded, in one short transaction.
            if (proposal.Changes.Count == 1 && !_dbAppliers.ContainsKey(proposal.Changes[0].Target))
                return ApproveFileBacked(proposal);

            using var conn = Open();
            using var tx = conn.BeginTransaction();
            var results = new List<ToolResult>();
            try
            {
                foreach (var change in proposal.Changes)
                {
                    var result = _dbAppliers.TryGetValue(change.Target, out var dbApply)
                        ? dbApply(conn, tx, change.Payload)
                        : _appliers[change.Target](change.Payload);

                    if (!result.Ok)
                    {
                        tx.Rollback();
                        return ToolResult.Fail($"change '{change.Target}' failed: {result.Content}; nothing was written");
                    }

                    results.Add(result);
                }

                ProposalUndo.Record(conn, tx, id, results); // design 48, 4-3 R2: what was written, in the same transaction

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "UPDATE proposals SET status = 'Approved', decided_at = $d, undone_at = NULL WHERE id = $id;";
                    cmd.Parameters.AddWithValue("$d", DateTimeOffset.Now.ToString("O"));
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { /* already rolled back */ }
                return ToolResult.Fail($"change set failed: {ex.Message}; nothing was written");
            }

            Export();
            return ToolResult.Ok0($"approved {id} ({proposal.Changes.Count} change(s))");
        }
    }

    /// <summary>
    /// The one file-backed change of a set, outside any transaction; on success the set is marked
    /// Approved, on failure it stays Pending with the same failure text as before. Called under the lock.
    /// </summary>
    private ToolResult ApproveFileBacked(Proposal proposal)
    {
        var change = proposal.Changes[0];
        ToolResult result;
        try
        {
            result = _appliers[change.Target](change.Payload);
        }
        catch (Exception ex)
        {
            return ToolResult.Fail($"change set failed: {ex.Message}; nothing was written");
        }

        if (!result.Ok)
            return ToolResult.Fail($"change '{change.Target}' failed: {result.Content}; nothing was written");

        try
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "UPDATE proposals SET status = 'Approved', decided_at = $d WHERE id = $id;";
                cmd.Parameters.AddWithValue("$d", DateTimeOffset.Now.ToString("O"));
                cmd.Parameters.AddWithValue("$id", proposal.Id);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }
        catch (Exception ex)
        {
            return ToolResult.Fail($"change '{change.Target}' was carried out, but the decision could not be recorded: {ex.Message}");
        }

        Export();
        return ToolResult.Ok0($"approved {proposal.Id} ({proposal.Changes.Count} change(s))");
    }

    public ToolResult Reject(string id)
    {
        lock (_sync)
        {
            var proposal = Get(id);
            if (proposal is null) return ToolResult.Fail($"no proposal '{id}'");
            if (proposal.Status != ProposalStatus.Pending)
                return ToolResult.Fail($"proposal '{id}' is already {proposal.Status}");

            using var conn = Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE proposals SET status = 'Rejected', decided_at = $d WHERE id = $id;";
                cmd.Parameters.AddWithValue("$d", DateTimeOffset.Now.ToString("O"));
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }

            Export();
            return ToolResult.Ok0($"rejected {id}");
        }
    }

    // ---------- taking a confirmed group back (design 48, 4-3) ----------

    private readonly List<Action<SqliteConnection, SqliteTransaction, Proposal, DateTimeOffset>> _undone = [];

    /// <summary>
    /// R6: what else has to be noted when a group was taken back as a whole, inside the undo's transaction (the portal's events and cards).
    /// </summary>
    public void OnUndone(Action<SqliteConnection, SqliteTransaction, Proposal, DateTimeOffset> note)
    {
        lock (_sync) _undone.Add(note);
    }

    public UndoPreview PreviewUndo(string id)
    {
        lock (_sync)
        {
            using var conn = Open();
            return Query(conn, null, id) is [var proposal] ? ProposalUndo.Preview(conn, null, proposal) : UndoPreview.None;
        }
    }

    public UndoOutcome Undo(string id, IReadOnlyCollection<int>? alsoThese = null)
    {
        lock (_sync)
        {
            using var conn = Open();
            if (Query(conn, null, id) is not [var proposal]) return new UndoOutcome(false, 0, 0, $"no proposal '{id}'");
            if (proposal.UndoneAt is not null) return new UndoOutcome(false, 0, 0, $"proposal '{id}' was undone already");
            if (proposal.Status != ProposalStatus.Approved) return new UndoOutcome(false, 0, 0, $"proposal '{id}' is {proposal.Status}, not approved");

            var now = DateTimeOffset.Now;
            int undone, left;
            using var tx = conn.BeginTransaction();
            try
            {
                (undone, left) = ProposalUndo.Run(conn, tx, id, alsoThese ?? [], now);
                if (undone == 0)
                {
                    tx.Rollback();
                    return new UndoOutcome(false, 0, left, "nothing to take back");
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    // all of it taken back: it stands like a card that was ignored; something was left: it is still confirmed
                    cmd.CommandText = "UPDATE proposals SET undone_at = $at, status = $s WHERE id = $id;";
                    cmd.Parameters.AddWithValue("$at", now.ToString("O"));
                    cmd.Parameters.AddWithValue("$s", (left == 0 ? ProposalStatus.Rejected : ProposalStatus.Approved).ToString());
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                if (left == 0)
                    foreach (var note in _undone) note(conn, tx, proposal, now);
                tx.Commit();
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch { /* already rolled back */ }
                return new UndoOutcome(false, 0, 0, $"undo failed: {ex.Message}; nothing was changed");
            }

            Export();
            return new UndoOutcome(true, undone, left, $"undone {id} ({undone} taken back, {left} left)");
        }
    }

    public IReadOnlyList<Proposal> Confirmed(int most)
    {
        lock (_sync)
        {
            using var conn = Open();
            var ids = new List<string>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id FROM proposals WHERE status = 'Approved' OR undone_at IS NOT NULL ORDER BY decided_at DESC LIMIT $n;";
                cmd.Parameters.AddWithValue("$n", most);
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) ids.Add(reader.GetString(0));
            }

            return ids.SelectMany(id => Query(conn, null, id)).ToList();
        }
    }

    /// <summary>
    /// A rejected proposal waits again, under the same id (design 03: a set-aside portal card comes back when the portal
    /// changes). Not part of <see cref="IApprovalGate"/>: only the portal flow uses it.
    /// </summary>
    public ToolResult Reopen(string id)
    {
        lock (_sync)
        {
            var proposal = Get(id);
            if (proposal is null) return ToolResult.Fail($"no proposal '{id}'");
            if (proposal.Status != ProposalStatus.Rejected)
                return ToolResult.Fail($"proposal '{id}' is {proposal.Status}, not rejected");

            using var conn = Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE proposals SET status = 'Pending', decided_at = NULL, undone_at = NULL WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                cmd.ExecuteNonQuery();
            }

            Export();
            return ToolResult.Ok0($"reopened {id}");
        }
    }

    /// <summary>
    /// Deletes proposals and their changes for good, on a connection with secure_delete on, and rewrites the export at once
    /// (design 03, RB-5). Only for portal cards the student agreed to delete; not part of <see cref="IApprovalGate"/>.
    /// </summary>
    public int Purge(IReadOnlyCollection<string> ids)
    {
        if (ids.Count == 0) return 0;
        lock (_sync)
        {
            var deleted = 0;
            using var conn = Open();
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA secure_delete = ON;";
                pragma.ExecuteNonQuery();
            }

            using var tx = conn.BeginTransaction();
            foreach (var id in ids)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = "DELETE FROM proposal_changes WHERE proposal_id = $id; DELETE FROM proposal_writes WHERE proposal_id = $id; DELETE FROM proposals WHERE id = $id;";
                cmd.Parameters.AddWithValue("$id", id);
                deleted += cmd.ExecuteNonQuery() > 0 ? 1 : 0;
            }

            tx.Commit();
            Export();
            return deleted;
        }
    }

    /// <summary>
    /// Design 39, Z3 (R2 ①): these cards keep their summary up to the first empty line (source, sender, time, place) and the rest
    /// becomes <paramref name="marker"/>, whatever their state; on a secure_delete connection, then the export is written again.
    /// </summary>
    public int ClearSummaryBodies(IReadOnlyCollection<string> ids, string marker)
    {
        if (ids.Count == 0) return 0;
        lock (_sync)
        {
            var changed = 0;
            using var conn = Open();
            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA secure_delete = ON;";
                pragma.ExecuteNonQuery();
            }

            using var tx = conn.BeginTransaction();
            foreach (var id in ids.Distinct(StringComparer.Ordinal))
            {
                using var read = conn.CreateCommand();
                read.Transaction = tx;
                read.CommandText = "SELECT summary FROM proposals WHERE id = $id;";
                read.Parameters.AddWithValue("$id", id);
                if (read.ExecuteScalar() is not string summary) continue;
                var text = summary.Replace("\r\n", "\n");
                var cut = text.IndexOf("\n\n", StringComparison.Ordinal);
                var head = cut >= 0 ? text[..cut] : text.Split('\n')[0];
                var next = head.TrimEnd() + "\n\n" + marker;
                if (next == summary) continue;
                using var write = conn.CreateCommand();
                write.Transaction = tx;
                write.CommandText = "UPDATE proposals SET summary = $s WHERE id = $id;";
                write.Parameters.AddWithValue("$s", next);
                write.Parameters.AddWithValue("$id", id);
                changed += write.ExecuteNonQuery();
            }

            tx.Commit();
            Export();
            return changed;
        }
    }

    // ---------- correcting ----------

    /// <summary>
    /// Only the student calls this, from the edit form: it is their correction, not a model write.
    /// Only database targets can be revised (they can be dry-run and rolled back).
    /// </summary>
    public ToolResult Revise(string id, IReadOnlyList<Change> changes, string? title = null, string? note = null) =>
        Rewrite(id, changes, title, note, replaceSummary: false);

    /// <summary>
    /// Fable 12-19 (pending list line 1294): the sample card the program made follows the interface language. As
    /// <see cref="Revise"/>, but the summary is replaced, not added to: it is not the student's edit, so no note is kept.
    /// </summary>
    public ToolResult Relabel(string id, IReadOnlyList<Change> changes, string title, string summary) =>
        Rewrite(id, changes, title, summary, replaceSummary: true);

    private ToolResult Rewrite(string id, IReadOnlyList<Change> changes, string? title, string? note, bool replaceSummary)
    {
        if (changes.Count == 0) return ToolResult.Fail("a proposal needs at least one change");

        lock (_sync)
        {
            var proposal = Get(id);
            if (proposal is null) return ToolResult.Fail($"no proposal '{id}'");
            if (proposal.Status != ProposalStatus.Pending)
                return ToolResult.Fail($"proposal '{id}' is already {proposal.Status}");

            var fixedTarget = changes.FirstOrDefault(c => !_dbAppliers.ContainsKey(c.Target)
                || c.Target.Equals(BuiltinTools.TargetKbIndex, StringComparison.OrdinalIgnoreCase));
            if (fixedTarget is not null)
                return ToolResult.Fail($"change '{fixedTarget.Target}' cannot be edited");

            var unreadable = changes.Select(ChangeRenderer.Describe).FirstOrDefault(n => !n.Ok);
            if (unreadable is not null) return ToolResult.Fail(unreadable.Problem!);

            using var conn = Open();
            try
            {
                using (var dry = conn.BeginTransaction())
                {
                    var problem = Apply(conn, dry, changes);
                    dry.Rollback();
                    if (problem is not null) return ToolResult.Fail(problem);
                }

                using var tx = conn.BeginTransaction();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM proposal_changes WHERE proposal_id = $id;";
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                InsertChanges(conn, tx, id, changes);

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "UPDATE proposals SET title = $t, summary = $s WHERE id = $id;";
                    cmd.Parameters.AddWithValue("$t", string.IsNullOrWhiteSpace(title) ? proposal.Title : title.Trim());
                    cmd.Parameters.AddWithValue("$s", replaceSummary ? note ?? string.Empty
                        : string.IsNullOrWhiteSpace(note) ? proposal.Summary : proposal.Summary + "\n" + note);
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
            catch (Exception ex)
            {
                return ToolResult.Fail($"edit failed: {ex.Message}; nothing was changed");
            }

            Export();
            return ToolResult.Ok0($"revised {id}");
        }
    }

    /// <summary>Run every change inside <paramref name="tx"/>; the first refusal is returned.</summary>
    private string? Apply(SqliteConnection conn, SqliteTransaction tx, IReadOnlyList<Change> changes)
    {
        foreach (var change in changes)
        {
            var result = _dbAppliers[change.Target](conn, tx, change.Payload);
            if (!result.Ok) return result.Content;
        }

        return null;
    }

    private static void InsertChanges(SqliteConnection conn, SqliteTransaction tx, string id, IReadOnlyList<Change> changes)
    {
        for (var i = 0; i < changes.Count; i++)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO proposal_changes(proposal_id, ord, target, payload)
                VALUES ($p, $o, $t, $l);
                """;
            cmd.Parameters.AddWithValue("$p", id);
            cmd.Parameters.AddWithValue("$o", i);
            cmd.Parameters.AddWithValue("$t", changes[i].Target);
            cmd.Parameters.AddWithValue("$l", changes[i].Payload);
            cmd.ExecuteNonQuery();
        }
    }

    // ---------- preview ----------

    /// <summary>
    /// The rough dry run: render every change, then apply the database ones inside a
    /// transaction that is always rolled back. A change that would fail is reported
    /// before the user decides (docs/PARTITION-MODEL.md §6.3).
    /// </summary>
    public ProposalPreview Preview(string id)
    {
        lock (_sync)
        {
            var proposal = Get(id);
            if (proposal is null)
                return new ProposalPreview(false, [], $"no proposal '{id}'");

            var narratives = proposal.Changes.Select(ChangeRenderer.Describe).ToList();
            var renderedProblem = narratives.FirstOrDefault(n => !n.Ok)?.Problem;
            if (renderedProblem is not null)
                return new ProposalPreview(false, narratives, renderedProblem);

            if (proposal.Changes.Any(c => !_dbAppliers.ContainsKey(c.Target)))
                return new ProposalPreview(true, narratives, PromptLanguage.L(
                    "文件型目标：无法预演（确认时会直接执行）",
                    "File target: no dry run possible (it is carried out directly when you confirm)",
                    "Sasaran fail: tidak boleh dicuba dahulu (dilaksanakan terus apabila anda mengesahkannya)"));

            using var conn = Open();
            using var tx = conn.BeginTransaction();
            try
            {
                foreach (var change in proposal.Changes)
                {
                    var result = _dbAppliers[change.Target](conn, tx, change.Payload);
                    if (!result.Ok && Gone(result.Content) is { } gone) return new ProposalPreview(false, narratives, gone);
                    if (!result.Ok)
                        return new ProposalPreview(false, narratives,
                            PromptLanguage.L($"预演失败：{result.Content}", $"Dry run failed: {result.Content}", $"Cubaan gagal: {result.Content}"));
                }

                return new ProposalPreview(true, narratives, null);
            }
            catch (Exception ex)
            {
                return new ProposalPreview(false, narratives,
                    PromptLanguage.L($"预演异常：{ex.Message}", $"Dry run error: {ex.Message}", $"Ralat semasa cubaan: {ex.Message}"));
            }
            finally
            {
                try { tx.Rollback(); } catch { /* already gone */ }
            }
        }
    }

    // ---------- storage ----------

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static List<Proposal> Query(SqliteConnection conn, ProposalStatus? status, string? id)
    {
        var proposals = new List<Proposal>();
        var changesByProposal = new Dictionary<string, List<Change>>(StringComparer.Ordinal);

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT id, title, summary, status, created_at, tag, decided_at, undone_at FROM proposals
                WHERE ($s IS NULL OR status = $s) AND ($id IS NULL OR id = $id)
                ORDER BY created_at DESC;
                """;
            cmd.Parameters.AddWithValue("$s", status is null ? DBNull.Value : status.ToString());
            cmd.Parameters.AddWithValue("$id", (object?)id ?? DBNull.Value);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var pid = reader.GetString(0);
                proposals.Add(new Proposal(
                    pid,
                    reader.GetString(1),
                    reader.GetString(2),
                    [],
                    Enum.TryParse<ProposalStatus>(reader.GetString(3), out var parsed) ? parsed : ProposalStatus.Pending,
                    DateTimeOffset.TryParse(reader.GetString(4), out var at) ? at : DateTimeOffset.MinValue,
                    reader.IsDBNull(5) ? null : reader.GetString(5))
                {
                    DecidedAt = When(reader, 6), UndoneAt = When(reader, 7),
                });
                changesByProposal[pid] = [];
            }
        }

        if (proposals.Count == 0) return proposals;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT proposal_id, target, payload FROM proposal_changes
                WHERE proposal_id IN (SELECT id FROM proposals
                    WHERE ($s IS NULL OR status = $s) AND ($id IS NULL OR id = $id))
                ORDER BY proposal_id, ord;
                """;
            cmd.Parameters.AddWithValue("$s", status is null ? DBNull.Value : status.ToString());
            cmd.Parameters.AddWithValue("$id", (object?)id ?? DBNull.Value);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var pid = reader.GetString(0);
                if (changesByProposal.TryGetValue(pid, out var list))
                    list.Add(new Change(reader.GetString(1), reader.GetString(2)));
            }
        }

        return proposals
            .Select(p => p with { Changes = changesByProposal.TryGetValue(p.Id, out var list) ? list : [] })
            .ToList();
    }

    private static DateTimeOffset? When(SqliteDataReader reader, int column) =>
        !reader.IsDBNull(column) && DateTimeOffset.TryParse(reader.GetString(column), out var at) ? at : null;

    /// <summary>Human-readable export; never read back.</summary>
    private void Export()
    {
        try
        {
            var json = JsonSerializer.Serialize(All(), new JsonSerializerOptions
            {
                WriteIndented = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            });
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.WriteAllText(_exportPath, json);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 4)
                {
                    Thread.Sleep(50); // another program reads it for a moment; the old text must not stay in it after a clear
                }
            }
        }
        catch
        {
            // the export is a convenience; failing to write it must not hide a decision
        }
    }

    private static string NewId() =>
        "p" + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString("0") + "-" + Guid.NewGuid().ToString("N")[..4];
}
