using System.Text;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>What one request did, for the record: looked up, proposed, answered.</summary>
public sealed record RequestTrace(string Question, string Model, IReadOnlyList<string> Retrieved,
    IReadOnlyList<string> Proposals, string Answer, string? Route = null);

/// <summary>A stored request record. The answer is the model's own words until the student marks it checked.</summary>
public sealed record StoredRequest(DateTimeOffset At, string Question, string Model, IReadOnlyList<string> Retrieved,
    IReadOnlyList<string> Proposals, string Answer, int AnswerId, bool Verified, string? Route = null)
{
    /// <summary>Design 21, X12: the student marked the answer as not right (kept, shown as such, never given to a model).</summary>
    public bool Wrong { get; init; }

    /// <summary>Design 46, 2-2: the record's group (its rows' source), which a search result names to open it.</summary>
    public string Group { get; init; } = string.Empty;
}

/// <summary>
/// The sandbox partition (docs/PARTITION-MODEL.md §1.2): a text-only workspace the AI
/// may write freely, never executable.
///
/// <summary>sandbox.write left lines of the student's in the section: how many, and in which section.</summary>
public sealed record StudentLinesKept(int Lines, string Section);

/// Storage is itemised: every write is a row in <c>sandbox_entries</c> with a timestamp
/// and an optional source, so an earlier judgement is never silently overwritten
/// (§6.7). <c>SANDBOX.md</c> is still written, but only as a **rendered view** of the
/// latest entry per section — it is an export, not the source of truth.
/// </summary>
public sealed partial class SandboxStore : ISandbox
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
            Record("thoughts", "thought", text, null);
            await CopyToFileAsync(() => File.AppendAllTextAsync(ThoughtsPath, line, Encoding.UTF8, ct)).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// A section write is one entry (kind = section) that becomes the section's current
    /// text. Earlier entries stay in the table. What the student wrote in the section stays in it.
    /// </summary>
    public Task WriteSectionAsync(string section, string content, CancellationToken ct = default) => WriteKeepingAsync(section, content, ct);

    /// <summary>
    /// The same; returns how many lines of the student's the new text left out and that were kept above it. Every page shows
    /// only the latest entry, so without this a note of theirs was on no page any more (review 12-23, 4 and 8).
    /// </summary>
    public async Task<int> WriteKeepingAsync(string section, string content, CancellationToken ct = default)
    {
        section = Normalise(section);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var (text, kept) = WithStudentLines(Latest(section)?.Text, StudentLines(section), content ?? string.Empty);
            Record(section, "section", text, null, "unverified");
            PruneAfterWrite(section); // design 47, 3-5 R5
            await ExportAsync(ct).ConfigureAwait(false);
            return kept;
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
            var ai = wasUnchecked ? Authors(section).Ai : [];
            var keptAi = wasUnchecked && Lines(content).Any(line => ai.Contains(Digest(line)));
            Record(section, "user-edit", content, "user", keptAi ? "unverified" : "verified");
            PruneAfterWrite(section); // design 47, 3-5 R5
            await ExportAsync(ct).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// W15 (12-24): a note the student asks to have written down, at the end of the notes and as a line of their own: a later AI
    /// write keeps it. An empty line inside it would make two notes of it (as in NoteText.AsOne). False when it is there already.
    /// </summary>
    public async Task<bool> AddStudentNoteAsync(string note, CancellationToken ct = default)
    {
        const string section = "notes";
        note = string.Join('\n', (note ?? string.Empty).Replace("\r\n", "\n").Trim().Split('\n').Select(line => line.Trim().Length == 0 ? " " : line.TrimEnd()));
        if (note.Trim().Length == 0) return false;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var previous = Latest(section);
            var now = (previous?.Text ?? string.Empty).Replace("\r\n", "\n").Trim();
            var there = now.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (there.Contains(note, StringComparer.Ordinal)) return false;
            // what the AI wrote there and nobody checked stays unchecked
            var keptAi = previous is not null && now.Length > 0
                         && (previous.Status == "unverified" || (previous.Kind != "user-edit" && previous.Status != "verified"));
            Record(section, "user-edit", now.Length == 0 ? note : now + "\n\n" + note, "user", keptAi ? "unverified" : "verified");
            PruneAfterWrite(section); // design 47, 3-5 R5
            await ExportAsync(ct).ConfigureAwait(false);
            return true;
        }
        finally { _gate.Release(); }
    }

    /// <summary>
    /// What the student wrote in a section: the lines of their latest rewrite that the AI never wrote
    /// there (line by line, so a line added inside an AI list does not adopt the list). Saving the AI's
    /// text again does not make it the student's, and a later AI write does not take theirs away.
    /// </summary>
    public IReadOnlyList<string> StudentLines(string section) => Authors(section).Student;

    /// <summary>
    /// Whose each line is, from the section's entries in their order: the one who wrote it first. An AI text that repeats a line
    /// of the student's (it holds their notes, or copied one) does not make that line the AI's.
    /// </summary>
    private (IReadOnlyList<string> Student, HashSet<string> Ai) Authors(string section)
    {
        if (_connectionString is null) return ([], new HashSet<string>(StringComparer.Ordinal));
        using var conn = Open();
        return Authors(conn, null, section);
    }

    /// <summary>
    /// The same, inside a transaction. The AI's lines are given as digests (<see cref="Digest"/>): of its rows still there, and
    /// (design 47, 3-5 R6) those kept of its rows deleted since, each at its row's place in the order.
    /// </summary>
    private static (IReadOnlyList<string> Student, HashSet<string> Ai) Authors(SqliteConnection conn, SqliteTransaction? tx, string section)
    {
        var steps = new List<(int Id, string Kind, string Text)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT id, kind, text FROM sandbox_entries WHERE section = $s AND kind IN ('section', 'user-edit');";
            cmd.Parameters.AddWithValue("$s", section);
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) steps.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT text FROM sandbox_entries WHERE section = $kept AND source_ref = $s;";
            cmd.Parameters.AddWithValue("$kept", AiLinesSection);
            cmd.Parameters.AddWithValue("$s", section);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                foreach (var row in Lines(reader.GetString(0)))
                {
                    // "<row number> <digest>"
                    var space = row.IndexOf(' ');
                    if (space > 0 && int.TryParse(row[..space], out var number)) steps.Add((number, "digest", row[(space + 1)..]));
                }
            }
        }

        IReadOnlyList<string> student = [];
        var ai = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, kind, text) in steps.OrderBy(s => s.Id))
        {
            if (kind == "user-edit") student = Lines(text).Where(line => !ai.Contains(Digest(line))).ToList();
            else if (kind == "digest") ai.Add(text);
            else ai.UnionWith(Lines(text).Except(student).Select(Digest));
        }

        return (student, ai);
    }

    /// <summary>
    /// The AI's new text of a section with the student's lines it left out put above it, in the paragraphs they stand in now (a
    /// note of two lines stays one note). A line it copied with a bullet in front, or without the student's, is still that line.
    /// </summary>
    internal static (string Text, int Kept) WithStudentLines(string? now, IReadOnlyList<string> student, string content)
    {
        if (student.Count == 0) return (content, 0);
        var own = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in student) own.TryAdd(Bare(line), line);
        content = string.Join('\n', content.Replace("\r\n", "\n").Split('\n').Select(line => own.GetValueOrDefault(Bare(line), line)));
        var missing = student.Except(Lines(content)).ToHashSet(StringComparer.Ordinal);
        if (missing.Count == 0) return (content, 0);

        var above = new List<string>();
        foreach (var paragraph in (now ?? string.Empty).Replace("\r\n", "\n").Split("\n\n"))
        {
            var kept = paragraph.Split('\n').Where(line => line.Trim().Length == 0 || missing.Contains(line.Trim())).ToList();
            if (kept.Any(line => line.Trim().Length > 0)) above.Add(string.Join('\n', kept).Trim());
        }

        // lines an earlier version of the program let an AI text replace: the student never took them out
        var gone = missing.Except(Lines(now)).ToList();
        if (gone.Count > 0) above.Insert(0, string.Join('\n', student.Where(gone.Contains)));
        if (content.Trim().Length > 0) above.Add(content.Trim());
        return (string.Join("\n\n", above), missing.Count);
    }

    // a list mark in front; "12.25 考试" and "-5 度" have none
    private static string Bare(string line) =>
        System.Text.RegularExpressions.Regex.Replace(line.Trim(), @"^(?:[-*]\s+|[•·]\s*|\d{1,2}[.)、](?!\d)\s*)", string.Empty) is { Length: > 0 } bare ? bare : line.Trim();

    private static IEnumerable<string> Lines(string? text) =>
        (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The student's guidance. There is no tool for it, so the AI cannot write it.</summary>
    public async Task SetGuidanceAsync(string text, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Record(GuidanceSection, "user-edit", (text ?? string.Empty).Trim(), "user", "verified");
            PruneAfterWrite(GuidanceSection); // design 47, 3-5 R5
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

    /// <summary>Design 21, X12: an unchecked record marked "not right" (true), or such a mark undone back to unchecked (false).</summary>
    public bool MarkWrong(int entryId, bool wrong)
    {
        if (_connectionString is null) return false;

        _gate.Wait();
        try
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = wrong
                ? "UPDATE sandbox_entries SET status = 'wrong' WHERE id = $id AND status NOT IN ('verified', 'wrong');"
                : "UPDATE sandbox_entries SET status = 'unverified' WHERE id = $id AND status = 'wrong';";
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
            if (!string.IsNullOrWhiteSpace(trace.Route)) Add("route", trace.Route!, "open");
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
                var route = g.FirstOrDefault(r => r.Kind == "route").Text;
                return new StoredRequest(at, One("request"), One("model"), All("retrieved"), All("plan"),
                    One("answer"), answer.Id, answer.Status == "verified", string.IsNullOrEmpty(route) ? null : route)
                    { Wrong = answer.Status == "wrong", Group = g.Key };
            })
            .ToList();
    }

    /// <summary>Request records kept: the newest 500 that are also no older than 90 days (design 05, L7).</summary>
    public const int RequestsKept = 500;
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    /// <summary>How many request records there are.</summary>
    public int RequestCount()
    {
        if (_connectionString is null) return 0;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sandbox_entries WHERE section = $s AND kind = 'request';";
        cmd.Parameters.AddWithValue("$s", RequestSection);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>
    /// Deletes request records beyond the newest 500 or older than 90 days, and work-log rows older than 90
    /// days (THOUGHTS.md is rewritten from what is left). Returns how many requests were deleted.
    /// </summary>
    public int PruneRequests(DateTimeOffset now)
    {
        if (_connectionString is null) return 0;
        _gate.Wait();
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            var requests = new List<(string Group, DateTimeOffset At)>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT source_ref, created_at FROM sandbox_entries WHERE section = $s AND kind = 'request' ORDER BY id DESC;";
                cmd.Parameters.AddWithValue("$s", RequestSection);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    requests.Add((reader.IsDBNull(0) ? "" : reader.GetString(0),
                        DateTimeOffset.TryParse(reader.GetString(1), out var at) ? at : DateTimeOffset.MinValue));
            }

            // compared as times in C#, not as strings in SQL (L7)
            var drop = requests.Select((r, i) => (r, i)).Where(x => x.i >= RequestsKept || now - x.r.At > KeptFor)
                .Select(x => x.r.Group).Where(g => g.Length > 0).ToList();
            using var tx = conn.BeginTransaction();
            foreach (var group in drop)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM sandbox_entries WHERE section = $s AND source_ref = $g;";
                del.Parameters.AddWithValue("$s", RequestSection);
                del.Parameters.AddWithValue("$g", group);
                del.ExecuteNonQuery();
            }

            var thoughts = new List<(int Id, DateTimeOffset At)>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT id, created_at FROM sandbox_entries WHERE section = 'thoughts';";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    thoughts.Add((reader.GetInt32(0), DateTimeOffset.TryParse(reader.GetString(1), out var at) ? at : DateTimeOffset.MinValue));
            }
            var oldThoughts = thoughts.Where(t => now - t.At > KeptFor).Select(t => t.Id).ToList();
            foreach (var id in oldThoughts)
            {
                using var del = conn.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM sandbox_entries WHERE id = $id;";
                del.Parameters.AddWithValue("$id", id);
                del.ExecuteNonQuery();
            }
            tx.Commit();
            if (oldThoughts.Count > 0 || !ThoughtsMatch(conn)) RewriteThoughts(conn);
            return drop.Count;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Deletes every request record and the whole work log (L8). Returns how many requests were deleted.</summary>
    public int ClearRequests()
    {
        if (_connectionString is null) return 0;
        _gate.Wait();
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            int count;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(*) FROM sandbox_entries WHERE section = $s AND kind = 'request';";
                cmd.Parameters.AddWithValue("$s", RequestSection);
                count = Convert.ToInt32(cmd.ExecuteScalar());
            }
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM sandbox_entries WHERE section IN ($s, 'thoughts');";
                cmd.Parameters.AddWithValue("$s", RequestSection);
                cmd.ExecuteNonQuery();
            }
            RewriteThoughts(conn);
            return count;
        }
        finally { _gate.Release(); }
    }

    private static void Exec(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>THOUGHTS.md holds exactly the work-log lines that are still in the database.</summary>
    private bool ThoughtsMatch(SqliteConnection conn)
    {
        try
        {
            var lines = File.Exists(ThoughtsPath) ? File.ReadAllLines(ThoughtsPath).Count(l => l.StartsWith("- [")) : 0;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM sandbox_entries WHERE section = 'thoughts';";
            return Convert.ToInt32(cmd.ExecuteScalar()) == lines;
        }
        catch (IOException) { return true; }
    }

    private void RewriteThoughts(SqliteConnection conn)
    {
        var text = new StringBuilder("# THOUGHTS\n\n");
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT created_at, text FROM sandbox_entries WHERE section = 'thoughts' ORDER BY id;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var at = DateTimeOffset.TryParse(reader.GetString(0), out var when) ? when : DateTimeOffset.Now;
                text.Append($"- [{at:yyyy-MM-dd HH:mm:ss}] {reader.GetString(1).Replace("\r", " ").Replace("\n", " ")}\n");
            }
        }
        try { File.WriteAllText(ThoughtsPath, text.ToString(), Encoding.UTF8); }
        catch (IOException) { /* the database is the record; the file is rewritten next time */ }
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

        await CopyToFileAsync(() => File.WriteAllTextAsync(DocumentPath, Render(sections), Encoding.UTF8, ct)).ConfigureAwait(false);
    }

    /// <summary>
    /// SANDBOX.md and THOUGHTS.md are copies to read; what counts is in the database, already saved when they are written. One that
    /// cannot be written (read-only, held by another program, a full disk) fails nothing (12-23: it closed the program, with the
    /// change in fact saved); SANDBOX.md is written whole at the next change. Without a database the files are the store: the failure is told.
    /// </summary>
    private async Task CopyToFileAsync(Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (Exception ex) when (IsItemised && ex is IOException or UnauthorizedAccessException)
        {
        }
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
