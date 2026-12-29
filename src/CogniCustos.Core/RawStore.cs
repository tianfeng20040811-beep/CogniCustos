using System.Security.Cryptography;
using System.Text;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The raw store: what was fetched, kept as bytes on disk and indexed by content hash
/// (docs/PARTITION-MODEL.md §1.2 and §6.6).
///
/// - content addressed: the same text put twice is one artifact;
/// - append only: there is no update or delete here on purpose;
/// - the R1 summary always exists, even with no model available, so the rest of the
///   pipeline can run offline (summary_kind = 'fallback' in that case).
/// </summary>
public sealed class SqliteRawStore : IRawStore
{
    public const int SummaryChars = 200;

    private readonly string _stateDir;
    private readonly string _connectionString;

    public SqliteRawStore(string stateDir)
    {
        _stateDir = Path.GetFullPath(stateDir);
        Directory.CreateDirectory(_stateDir);
        Directory.CreateDirectory(Path.Combine(_stateDir, "raw"));

        var dbPath = Path.Combine(_stateDir, "cognicustos.db");
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    public string Root => Path.Combine(_stateDir, "raw");

    /// <summary>The database these rows are in; the copies kept from before an upgrade lie beside it.</summary>
    public string DatabaseFile => Path.Combine(_stateDir, DatabaseBackups.DatabaseName);

    /// <summary>
    /// Optional model summary. When set (and it answers), the R1 row is written with
    /// <c>summary_kind = model</c>; when absent or failing, the deterministic fallback is
    /// used instead — the ingest path must never depend on a model being present.
    /// </summary>
    public Func<string, string?>? Summarizer { get; set; }

    public bool BackgroundSummaries { get; set; }

    public event Action<RawArtifact>? SummaryUpdated;

    private readonly object _queueLock = new();
    private readonly Queue<(string Id, string Text)> _pending = new();
    private Task? _worker;

    public RawArtifact Put(string kind, string source, string text, string? title = null)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("nothing to store", nameof(text));

        var hash = Hash(text);
        using var conn = Open();

        var existing = FindByHash(conn, hash);
        if (existing is not null) return existing;

        var relative = Path.Combine("raw", hash[..2], hash + ".txt");
        var absolute = Path.Combine(_stateDir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllText(absolute, text, Encoding.UTF8);

        var fallbackTitle = string.IsNullOrWhiteSpace(title) ? FirstLine(text, source) : title.Trim();

        var summary = FallbackSummary(text);
        var summaryKind = "fallback";
        if (Summarizer is not null && !BackgroundSummaries)
        {
            try
            {
                var model = Summarizer(text)?.Trim();
                if (!string.IsNullOrWhiteSpace(model))
                {
                    summary = SensitiveContentChecker.ClipSafely(model, SummaryChars);
                    summaryKind = "model";
                }
            }
            catch
            {
                // a broken model must not stop an ingest
            }
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO raw_artifacts(hash, kind, source, title, summary, summary_kind, bytes_path, chars, fetched_at, status, visibility)
            VALUES ($h, $k, $s, $t, $m, $mkind, $p, $c, $f, 'kept', 'R1');
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$h", hash);
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$s", source);
        cmd.Parameters.AddWithValue("$t", fallbackTitle);
        cmd.Parameters.AddWithValue("$m", summary);
        cmd.Parameters.AddWithValue("$mkind", summaryKind);
        cmd.Parameters.AddWithValue("$p", relative);
        cmd.Parameters.AddWithValue("$c", text.Length);
        cmd.Parameters.AddWithValue("$f", DateTimeOffset.Now.ToString("O"));

        var id = Convert.ToInt32(cmd.ExecuteScalar());

        if (BackgroundSummaries)
        {
            EnqueueSummary(id.ToString(), text);
        }

        return new RawArtifact(
            id.ToString(), hash, kind, source, fallbackTitle, summary, summaryKind,
            relative, text.Length, DateTimeOffset.Now, "kept", Visibility.RawSummary);
    }

    /// <summary>Queue the model summary so the caller never waits for the model.</summary>
    private void EnqueueSummary(string id, string text)
    {
        if (Summarizer is null) return;

        lock (_queueLock)
        {
            _pending.Enqueue((id, text));
            // 12-17: the queue belongs to no turn. Started by the turn that saved the first text, it kept that turn's context while
            // it summarised what later turns saved
            _worker ??= NoTurn.Run(DrainSummaries);
        }
    }

    private async Task DrainSummaries()
    {
        try
        {
            while (true)
            {
                (string Id, string Text) item;
                lock (_queueLock)
                {
                    if (_pending.Count == 0)
                    {
                        _worker = null;
                        return;
                    }

                    item = _pending.Dequeue();
                }

                try
                {
                    var summarizer = Summarizer;
                    if (summarizer is null) return;

                    var text = await Task.Run(() => summarizer(item.Text)).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(text)) continue;

                    var trimmed = text.Trim();
                    trimmed = SensitiveContentChecker.ClipSafely(trimmed, SummaryChars);

                    if (UpdateSummary(item.Id, trimmed) is { } updated) SummaryUpdated?.Invoke(updated);
                }
                catch
                {
                    // a broken model leaves the deterministic summary in place
                }
            }
        }
        finally
        {
            lock (_queueLock)
            {
                if (_pending.Count == 0) _worker = null;
            }
        }
    }

    /// <summary>Replace the deterministic summary with the model's (background path).</summary>
    private RawArtifact? UpdateSummary(string id, string summary)
    {
        if (!int.TryParse(id, out var key)) return null;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE raw_artifacts SET summary = $s, summary_kind = 'model' WHERE id = $id;";
        cmd.Parameters.AddWithValue("$s", summary);
        cmd.Parameters.AddWithValue("$id", key);
        if (cmd.ExecuteNonQuery() == 0) return null;

        return Get(id);
    }

    public bool WasIngested(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM ingested_messages WHERE key = $k LIMIT 1;";
        cmd.Parameters.AddWithValue("$k", key);
        return cmd.ExecuteScalar() is not null;
    }

    /// <summary>Takes a mark back (<see cref="MarkIngested"/>): the message is handled again next time.</summary>
    public void ForgetIngested(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM ingested_messages WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        cmd.ExecuteNonQuery();
    }

    public void MarkIngested(string key, string source)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ingested_messages (key, source, ingested_at)
            VALUES ($k, $s, $t)
            ON CONFLICT(key) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$s", source);
        cmd.Parameters.AddWithValue("$t", DateTimeOffset.Now.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public void SetLabel(string id, string label)
    {
        if (!int.TryParse(id, out var key)) return;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE raw_artifacts SET label = $l WHERE id = $id;";
        cmd.Parameters.AddWithValue("$l", label);
        cmd.Parameters.AddWithValue("$id", key);
        cmd.ExecuteNonQuery();
    }

    public string? GetLabel(string id)
    {
        if (!int.TryParse(id, out var key)) return null;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT label FROM raw_artifacts WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", key);
        return cmd.ExecuteScalar() as string;
    }

    public RawArtifact? Get(string id) => int.TryParse(id, out var key) ? Read(Open(), key) : null;

    public IReadOnlyList<RawArtifact> List(int limit = 20)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        // design 03, RT-3: what is in the recycle bin is not found by the assistant
        cmd.CommandText = $"{SelectColumns} WHERE status <> 'binned' ORDER BY id DESC LIMIT {Math.Max(1, limit)};";
        return ReadAll(cmd);
    }

    /// <summary>Only summaries are searchable: R1 is discoverable, the bytes are not.</summary>
    public IReadOnlyList<RawArtifact> SearchSummaries(string query, int limit = 10)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            {SelectColumns}
            WHERE (title LIKE $q OR summary LIKE $q OR source LIKE $q) AND status <> 'binned'
            ORDER BY id DESC LIMIT {Math.Max(1, limit)};
            """;
        cmd.Parameters.AddWithValue("$q", "%" + query.Trim() + "%");
        return ReadAll(cmd);
    }

    public bool SetStatus(string id, string status)
    {
        if (!int.TryParse(id, out var key)) return false;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE raw_artifacts SET status = $s WHERE id = $id;";
        cmd.Parameters.AddWithValue("$s", status);
        cmd.Parameters.AddWithValue("$id", key);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Design 06, F10: remember which proposal this piece became.</summary>
    public void LinkProposal(string id, string proposalId)
    {
        if (!int.TryParse(id, out var key)) return;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE raw_artifacts SET proposal_id = $p WHERE id = $id;";
        cmd.Parameters.AddWithValue("$p", proposalId);
        cmd.Parameters.AddWithValue("$id", key);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Design 06, F10: the piece a proposal was made from (not a binned one).</summary>
    public RawArtifact? ForProposal(string proposalId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id FROM raw_artifacts WHERE proposal_id = $p AND status <> 'binned' ORDER BY id DESC LIMIT 1;";
        cmd.Parameters.AddWithValue("$p", proposalId);
        var id = cmd.ExecuteScalar();
        return id is null || id is DBNull ? null : Get(Convert.ToString(id, System.Globalization.CultureInfo.InvariantCulture)!);
    }

    /// <summary>
    /// Design 39, Z3 (R1): the mail and web pages read whose text is still stored, not taken into the knowledge base (accepted),
    /// with the card each one became.
    /// </summary>
    public IReadOnlyList<(string Id, string Kind, string? ProposalId)> ReadTextRows()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, kind, proposal_id FROM raw_artifacts WHERE {ReadTextWhere} ORDER BY id;";
        using var reader = cmd.ExecuteReader();
        var rows = new List<(string, string, string?)>();
        while (reader.Read())
            rows.Add((Convert.ToString(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!, reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2)));
        return rows;
    }

    /// <summary>The rows <see cref="ReadTextRows"/> returns, so the count and the size are of the same texts.</summary>
    private const string ReadTextWhere = "kind IN ('email', 'web') AND status <> 'accepted'";

    /// <summary>
    /// Design 45, 1-7 A: the space the texts of <see cref="ReadTextRows"/> take, their files under state\raw. One clear deletes
    /// exactly these, so the row in Settings › 存储与数据 goes to zero after it. A file that is gone or cannot be read counts as nothing.
    /// </summary>
    public long ReadTextBytes()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT bytes_path FROM raw_artifacts WHERE {ReadTextWhere} AND bytes_path IS NOT NULL;";
        using var reader = cmd.ExecuteReader();
        long total = 0;
        while (reader.Read())
        {
            try
            {
                var file = new FileInfo(Path.Combine(_stateDir, reader.GetString(0)));
                if (file.Exists) total += file.Length;
            }
            catch (Exception)
            {
                // an odd path or a file that cannot be read is not counted
            }
        }

        return total;
    }

    /// <summary>
    /// Deletes the text file and its row, with secure_delete on (design 03, RB-5). The file goes first: the row is the only thing
    /// that says where it is, so a file another program holds keeps its row, is still counted, and goes with the next clear.
    /// False when nothing was deleted.
    /// </summary>
    public bool Delete(string id)
    {
        if (!int.TryParse(id, out var key)) return false;
        var artifact = Get(id);
        if (artifact is null) return false;
        if (artifact.BytesPath is { } relative && !DeleteFile(Path.Combine(_stateDir, relative))) return false;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA secure_delete = ON; DELETE FROM raw_artifacts WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", key);
        cmd.ExecuteNonQuery();
        return true;
    }

    /// <summary>A virus scanner or the search index holds a file for a moment only: a few tries. True when the file is not there afterwards.</summary>
    internal static bool DeleteFile(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return true;
                if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 4) return false;
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>
    /// Text files no row speaks of any more: their rows went, but another program held the file at that moment. A file younger than
    /// ten minutes is left alone (its row may be on its way). Returns how many went.
    /// </summary>
    public int RemoveOrphans()
    {
        if (!Directory.Exists(Root)) return 0;
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var conn = Open())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT bytes_path FROM raw_artifacts WHERE bytes_path IS NOT NULL;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) known.Add(Path.GetFullPath(Path.Combine(_stateDir, reader.GetString(0))));
        }

        var gone = 0;
        foreach (var file in Directory.EnumerateFiles(Root, "*.txt", SearchOption.AllDirectories).ToList())
            if (!known.Contains(Path.GetFullPath(file)) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromMinutes(10) && DeleteFile(file)) gone++;
        return gone;
    }

    /// <summary>The bytes are readable by the application only, never by a retrieval tool.</summary>
    public string? ReadText(string id)
    {
        var artifact = Get(id);
        if (artifact?.BytesPath is null) return null;

        var path = Path.Combine(_stateDir, artifact.BytesPath);
        return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
    }

    // ---------- helpers ----------

    private const string SelectColumns = """
        SELECT id, hash, kind, source, title, summary, summary_kind, bytes_path, chars, fetched_at, status, visibility
        FROM raw_artifacts
        """;

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static RawArtifact? FindByHash(SqliteConnection conn, string hash)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{SelectColumns} WHERE hash = $h;";
        cmd.Parameters.AddWithValue("$h", hash);
        var rows = ReadAll(cmd);
        return rows.Count > 0 ? rows[0] : null;
    }

    private static RawArtifact? Read(SqliteConnection conn, int id)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{SelectColumns} WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        var rows = ReadAll(cmd);
        return rows.Count > 0 ? rows[0] : null;
    }

    private static List<RawArtifact> ReadAll(SqliteCommand cmd)
    {
        var rows = new List<RawArtifact>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new RawArtifact(
                reader.GetInt32(0).ToString(),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetInt32(8),
                DateTimeOffset.TryParse(reader.GetString(9), out var at) ? at : DateTimeOffset.MinValue,
                reader.GetString(10),
                reader.IsDBNull(11) ? Visibility.RawSummary : reader.GetString(11)));
        }

        return rows;
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    /// <summary>Deterministic R1 summary: no model, no hallucination, runs offline.</summary>
    private static string FallbackSummary(string text)
    {
        var flat = string.Join(' ', text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return SensitiveContentChecker.ClipSafely(flat, SummaryChars);
    }

    private static string FirstLine(string text, string source)
    {
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0) return SensitiveContentChecker.ClipSafely(trimmed, 80);
        }

        return source;
    }
}
