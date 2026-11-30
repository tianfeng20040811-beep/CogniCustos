using System.Text;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>What one request did, for the record: looked up, proposed, answered.</summary>
public sealed record RequestTrace(string Question, string Model, IReadOnlyList<string> Retrieved,
    IReadOnlyList<string> Proposals, string Answer);

/// <summary>A stored request record. The answer is the model's own words until the student marks it checked.</summary>
public sealed record StoredRequest(DateTimeOffset At, string Question, string Model, IReadOnlyList<string> Retrieved,
    IReadOnlyList<string> Proposals, string Answer, int AnswerId, bool Verified);

/// <summary>
/// The sandbox partition (docs/PARTITION-MODEL.md §1.2): a text-only workspace the AI
/// may write freely, never executable.
///
/// Storage is itemised: every write is a row in <c>sandbox_entries</c> with a timestamp
/// and an optional source, so an earlier judgement is never silently overwritten
/// (§6.7). <c>SANDBOX.md</c> is still written, but only as a **rendered view** of the
/// latest entry per section — it is an export, not the source of truth.
/// </summary>
public sealed class SandboxStore : ISandbox
{
    private static readonly string[] Sections = { "brief", "notes", "proposals", "output" };

    /// <summary>The student's standing guidance to the assistant. Not a document section: only the student writes it.</summary>
    public const string GuidanceSection = "guidance";

    /// <summary>The per-request record (proposal: plans, summaries and retrieved information, labelled).</summary>
    private const string RequestSection = "requests";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string? _connectionString;

    public SandboxStore(string root, string? dbPath = null)
    {
        Root = Path.GetFullPath(root);
        Directory.CreateDirectory(Root);
        DocumentPath = Path.Combine(Root, "SANDBOX.md");
        ThoughtsPath = Path.Combine(Root, "THOUGHTS.md");

        if (!string.IsNullOrWhiteSpace(dbPath))
        {
            var full = Path.GetFullPath(dbPath);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();

            using var conn = Open();
            SqliteSchema.EnsureUpgraded(conn);
        }

        if (!File.Exists(DocumentPath)) File.WriteAllText(DocumentPath, Render(new Dictionary<string, string>()), Encoding.UTF8);
        if (!File.Exists(ThoughtsPath)) File.WriteAllText(ThoughtsPath, "# THOUGHTS\n\n", Encoding.UTF8);
    }

    public string Root { get; }
    public string DocumentPath { get; }
    public string ThoughtsPath { get; }

    /// <summary>True when entries are recorded in the database as well as rendered to disk.</summary>
    public bool IsItemised => _connectionString is not null;

    public async Task AppendThoughtAsync(string text, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var line = $"- [{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] {text.Replace("\r", " ").Replace("\n", " ")}\n";
            await File.AppendAllTextAsync(ThoughtsPath, line, Encoding.UTF8, ct).ConfigureAwait(false);
            Record("thoughts", "thought", text, null);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// A section write is one entry (kind = section) that becomes the section's current
    /// text. Earlier entries stay in the table.
    /// </summary>
    public async Task WriteSectionAsync(string section, string content, CancellationToken ct = default)
    {
        section = Normalise(section);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Record(section, "section", content ?? string.Empty, null, "unverified");
            await ExportAsync(ct).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// The user changed a section on the "AI notes" page (or a note on the today page). It is
    /// recorded like the AI's own writes, but with kind "user-edit", so the page can say the user
    /// changed it. Saving without a change records nothing; unchecked AI paragraphs that are kept
    /// stay unchecked (correcting one note does not vouch for the others).
    /// </summary>
    public async Task EditSectionAsync(string section, string content, CancellationToken ct = default)
    {
        section = Normalise(section);
        content ??= string.Empty;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var previous = Latest(section);
            if (previous is not null && previous.Text == content) return;
            var wasUnchecked = previous is not null
                               && (previous.Status == "unverified" || (previous.Kind != "user-edit" && previous.Status != "verified"));
            var keptAi = wasUnchecked && Lines(content).Intersect(AiLines(section)).Any();
            Record(section, "user-edit", content, "user", keptAi ? "unverified" : "verified");
            await ExportAsync(ct).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// What the student wrote in a section: the lines of their latest rewrite that the AI never wrote
    /// there (line by line, so a line added inside an AI list does not adopt the list). Saving the AI's
    /// text again does not make it the student's, and a later AI write does not take theirs away.
    /// </summary>
    public IReadOnlyList<string> StudentLines(string section)
    {
        if (_connectionString is null) return [];

        string? text = null;
        var id = 0;
        using (var conn = Open())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, text FROM sandbox_entries WHERE section = $s AND kind = 'user-edit' ORDER BY id DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("$s", section);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                id = reader.GetInt32(0);
                text = reader.GetString(1);
            }
        }

        if (text is null) return [];
        var ai = AiLines(section, before: id);
        return Lines(text).Where(line => !ai.Contains(line)).ToList();
    }

    private HashSet<string> AiLines(string section, int before = int.MaxValue)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (_connectionString is null) return found;

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT text FROM sandbox_entries WHERE section = $s AND kind = 'section' AND id < $before;";
        cmd.Parameters.AddWithValue("$s", section);
        cmd.Parameters.AddWithValue("$before", before);
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) found.UnionWith(Lines(reader.GetString(0)));
        return found;
    }

    private static IEnumerable<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The student's guidance. There is no tool for it, so the AI cannot write it.</summary>
    public async Task SetGuidanceAsync(string text, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Record(GuidanceSection, "user-edit", (text ?? string.Empty).Trim(), "user", "verified");
        }
        finally { _gate.Release(); }
    }

    /// <summary>The student marks something the AI wrote as checked. False when there is nothing to mark.</summary>
    public bool MarkVerified(int entryId)
    {
        if (_connectionString is null) return false;

        _gate.Wait();
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            // entries written before the marks existed are 'open'
            cmd.CommandText = "UPDATE sandbox_entries SET status = 'verified' WHERE id = $id AND status <> 'verified';";
            cmd.Parameters.AddWithValue("$id", entryId);
            return cmd.ExecuteNonQuery() > 0;
        }
        finally { _gate.Release(); }
    }

    public void RecordRequest(RequestTrace trace)
    {
        if (_connectionString is null) return;

        var group = Guid.NewGuid().ToString("N")[..12];
        _gate.Wait();
        try
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            void Add(string kind, string text, string status) => Insert(conn, tx, RequestSection, kind, text, group, status);
            Add("request", trace.Question, "open");
            Add("model", trace.Model, "open");
            foreach (var line in trace.Retrieved) Add("retrieved", line, "source");
            foreach (var line in trace.Proposals) Add("plan", line, "staged");
            Add("answer", trace.Answer, "unverified");
            tx.Commit();
        }
        finally { _gate.Release(); }
    }

    /// <summary>The latest request records, newest first.</summary>
    public IReadOnlyList<StoredRequest> Requests(int limit = 30)
    {
        if (_connectionString is null) return [];

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, kind, text, created_at, source_ref, status FROM sandbox_entries
            WHERE section = $s AND source_ref IN
                (SELECT source_ref FROM sandbox_entries WHERE section = $s AND kind = 'request' ORDER BY id DESC LIMIT $n)
            ORDER BY id;
            """;
        cmd.Parameters.AddWithValue("$s", RequestSection);
        cmd.Parameters.AddWithValue("$n", Math.Max(1, limit));

        var rows = new List<(int Id, string Kind, string Text, string At, string Group, string Status)>();
        using (var reader = cmd.ExecuteReader())
        {
            while (reader.Read())
                rows.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                    reader.GetString(4), reader.GetString(5)));
        }

        return rows.GroupBy(r => r.Group)
            .OrderByDescending(g => g.First().Id)
            .Select(g =>
            {
                string One(string kind) => g.FirstOrDefault(r => r.Kind == kind).Text ?? string.Empty;
                List<string> All(string kind) => g.Where(r => r.Kind == kind).Select(r => r.Text).ToList();
                var answer = g.FirstOrDefault(r => r.Kind == "answer");
                DateTimeOffset.TryParse(g.First().At, out var at);
                return new StoredRequest(at, One("request"), One("model"), All("retrieved"), All("plan"),
                    One("answer"), answer.Id, answer.Status == "verified");
            })
            .ToList();
    }

    /// <summary>The latest entry of one section, or null when it was never written.</summary>
    public SandboxEntry? Latest(string section) => Entries(section, 1).FirstOrDefault();

    /// <summary>Append one entry without replacing the section; the itemised form for findings.</summary>
    public async Task AppendEntryAsync(string section, string kind, string text, string? sourceRef = null,
        CancellationToken ct = default)
    {
        section = Normalise(section);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Record(section, kind, text, sourceRef);
        }
        finally { _gate.Release(); }
    }

    public async Task<string> ReadAsync(string? section = null, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var text = await File.ReadAllTextAsync(DocumentPath, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(section)) return text;
            var parsed = Parse(text);
            return parsed.TryGetValue(section.Trim().ToLowerInvariant(), out var v) ? v : $"<no section '{section}'>";
        }
        finally { _gate.Release(); }
    }

    /// <summary>The rows behind one section, newest first (application use; not a tool).</summary>
    public IReadOnlyList<SandboxEntry> Entries(string section, int limit = 50)
    {
        if (_connectionString is null) return [];

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, section, kind, text, created_at, source_ref, status, visibility FROM sandbox_entries
            WHERE section = $s ORDER BY id DESC LIMIT $n;
            """;
        cmd.Parameters.AddWithValue("$s", section.Trim().ToLowerInvariant());
        cmd.Parameters.AddWithValue("$n", Math.Max(1, limit));

        var rows = new List<SandboxEntry>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new SandboxEntry(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                DateTimeOffset.TryParse(reader.GetString(4), out var at) ? at : DateTimeOffset.MinValue,
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? Visibility.Sandbox : reader.GetString(7)));
        }

        return rows;
    }

    // ---------- storage ----------

    private string Normalise(string section)
    {
        section = (section ?? string.Empty).Trim().ToLowerInvariant();
        if (!Sections.Contains(section))
            throw new ArgumentException($"section must be one of: {string.Join(", ", Sections)}");
        return section;
    }

    private void Record(string section, string kind, string text, string? sourceRef, string status = "open")
    {
        if (_connectionString is null) return;

        using var conn = Open();
        Insert(conn, null, section, kind, text, sourceRef, status);
    }

    private static void Insert(SqliteConnection conn, SqliteTransaction? tx, string section, string kind, string text,
        string? sourceRef, string status)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO sandbox_entries(section, kind, text, created_at, source_ref, status, visibility)
            VALUES ($s, $k, $t, $c, $r, $status, 'S');
            """;
        cmd.Parameters.AddWithValue("$status", status);
        cmd.Parameters.AddWithValue("$s", section);
        cmd.Parameters.AddWithValue("$k", kind);
        cmd.Parameters.AddWithValue("$t", text ?? string.Empty);
        cmd.Parameters.AddWithValue("$c", DateTimeOffset.Now.ToString("O"));
        cmd.Parameters.AddWithValue("$r", (object?)sourceRef ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Render the latest entry per section into SANDBOX.md (a view, not the store).</summary>
    private async Task ExportAsync(CancellationToken ct)
    {
        var sections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in Sections) sections[section] = "";

        if (_connectionString is not null)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT section, text FROM sandbox_entries
                WHERE id IN (SELECT MAX(id) FROM sandbox_entries GROUP BY section);
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var section = reader.GetString(0);
                if (sections.ContainsKey(section)) sections[section] = reader.GetString(1);
            }
        }

        await File.WriteAllTextAsync(DocumentPath, Render(sections), Encoding.UTF8, ct).ConfigureAwait(false);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    // ---------- document view ----------

    private static Dictionary<string, string> Parse(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in Sections) result[s] = "";
        var lines = text.Split('\n');
        string? current = null;
        var buffer = new StringBuilder();
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (current is not null) result[current] = buffer.ToString().Trim();
                buffer.Clear();
                current = line[3..].Trim().ToLowerInvariant();
            }
            else if (current is not null)
            {
                buffer.AppendLine(line);
            }
        }
        if (current is not null && result.ContainsKey(current)) result[current] = buffer.ToString().Trim();
        return result;
    }

    private static string Render(Dictionary<string, string> sections)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# SANDBOX");
        sb.AppendLine();
        sb.AppendLine("> Text-only workspace owned by the AI. Not executable. This file is an export of the latest entry per section.");
        sb.AppendLine();
        foreach (var s in Sections)
        {
            sb.AppendLine($"## {s}");
            sb.AppendLine();
            sb.AppendLine(sections.TryGetValue(s, out var v) ? v : "");
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
