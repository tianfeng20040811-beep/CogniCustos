using System.Globalization;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Which group a search result is in, in the fixed order the panel shows them.</summary>
public enum SearchKind { Task, Calendar, Pending, Material, Review, Notes }

/// <summary>
/// One result. <paramref name="Ref"/> is what opening it needs: a task id, a block id, a proposal id, a
/// file path (or a knowledge document id when there is no file), a review item id, a notes section.
/// </summary>
public sealed record SearchHit(SearchKind Kind, string Title, string Detail, string Ref,
    DateOnly? Date = null, TimeSpan? Start = null, TimeSpan? End = null, int? Page = null, bool Done = false);

/// <summary>
/// Global search (三层规划 section 十, part 2): the student's own things, from this computer's database only.
/// No model is called and nothing goes on the network. Names match by "contains", case-insensitive, and every
/// word separated by spaces must appear; material text uses the existing full-text index. Unconfirmed mail and
/// page text, settings and keys are never searched. Recent searches live in a small table; a term the local
/// rule check flags (a student number, a password) is not kept.
/// </summary>
public sealed class GlobalSearch
{
    public const int RecentShown = 5;
    public const int RecentKept = 8;

    private readonly string _connectionString;
    private readonly IKnowledgeBase _knowledge;

    public GlobalSearch(string dbPath, IKnowledgeBase knowledge)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = Path.GetFullPath(dbPath) }.ToString();
        _knowledge = knowledge;
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    /// <summary>1 Chinese character or 2 letters start a search.</summary>
    public static bool LongEnough(string? query)
    {
        var q = (query ?? string.Empty).Trim();
        if (q.Length == 0) return false;
        return q.Any(c => c > 0x2E7F) || q.Length >= 2;
    }

    /// <summary>The words of a query (spaces between them); empty when the query is too short.</summary>
    public static IReadOnlyList<string> Words(string? query) =>
        LongEnough(query) ? query!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) : [];

    /// <summary>LIKE with %, _ and the escape character itself taken literally.</summary>
    public static string LikePattern(string word) =>
        "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";

    /// <summary>All groups, each with up to <paramref name="perGroup"/> results.</summary>
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, int perGroup = 20, DateTime? now = null, CancellationToken ct = default)
    {
        var words = Words(query);
        if (words.Count == 0) return [];
        var hits = new List<SearchHit>();
        using (var conn = Open())
        {
            hits.AddRange(Tasks(conn, words, perGroup));
            hits.AddRange(Blocks(conn, words, perGroup));
            hits.AddRange(Pending(conn, words, perGroup));
            hits.AddRange(Materials(conn, words, perGroup));
            hits.AddRange(Reviews(conn, words, perGroup));
            hits.AddRange(Notes(conn, words, perGroup));
        }

        // the material text: the full-text index, one row per document (its best page)
        var named = hits.Where(h => h.Kind == SearchKind.Material).Select(h => h.Ref).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var found = await _knowledge.SearchAsync(query.Trim(), perGroup * 2, ct).ConfigureAwait(false);
            foreach (var hit in found.Where(f => f.Via != "review").GroupBy(f => f.DocumentId?.ToString(CultureInfo.InvariantCulture) ?? f.Source).Select(g => g.First()))
            {
                if (hits.Count(h => h.Kind == SearchKind.Material) >= perGroup) break;
                var key = MaterialRef(hit.DocumentId, null);
                if (named.Contains(key)) continue;
                named.Add(key);
                hits.Add(new SearchHit(SearchKind.Material, hit.Source, Clip(hit.Snippet), key, Page: hit.Page));
            }
        }
        catch (Exception)
        {
            // names still found; the text index can be missing on an old data folder
        }

        return hits.OrderBy(h => h.Kind).ToList();
    }

    /// <summary>A material is opened by its knowledge-base id (the reader when it has a file, else the knowledge tab).</summary>
    private static string MaterialRef(long? docId, string? path) =>
        docId?.ToString(CultureInfo.InvariantCulture) ?? path ?? string.Empty;

    /// <summary>"col1 LIKE $w0 OR col2 LIKE $w0" for every word, joined with AND.</summary>
    private static string Where(SqliteCommand cmd, IReadOnlyList<string> words, params string[] columns)
    {
        var parts = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            cmd.Parameters.AddWithValue("$w" + i, LikePattern(words[i]));
            parts.Add("(" + string.Join(" OR ", columns.Select(c => $"{c} LIKE $w{i} ESCAPE '\\'")) + ")");
        }

        return string.Join(" AND ", parts);
    }

    private static IEnumerable<SearchHit> Tasks(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, title, due, done FROM tasks WHERE archived_at IS NULL AND {Where(cmd, words, "title")} ORDER BY done, due IS NULL, due, id DESC LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            DateOnly? due = !r.IsDBNull(2) && DateTime.TryParse(r.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? DateOnly.FromDateTime(d) : null;
            list.Add(new SearchHit(SearchKind.Task, r.GetString(1), string.Empty, r.GetInt64(0).ToString(CultureInfo.InvariantCulture), due, Done: r.GetInt64(3) != 0));
        }

        return list;
    }

    private static IEnumerable<SearchHit> Blocks(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, date, start, end, title FROM schedule_blocks WHERE archived_at IS NULL AND {Where(cmd, words, "title")} ORDER BY date DESC, start LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            DateOnly? date = DateOnly.TryParse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            TimeSpan? Clock(int i) => TimeSpan.TryParse(r.GetString(i), CultureInfo.InvariantCulture, out var t) ? t : null;
            list.Add(new SearchHit(SearchKind.Calendar, r.GetString(4), string.Empty, r.GetInt64(0).ToString(CultureInfo.InvariantCulture), date, Clock(2), Clock(3)));
        }

        return list;
    }

    private static IEnumerable<SearchHit> Pending(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, title, summary FROM proposals WHERE status = 'Pending' AND {Where(cmd, words, "title", "summary")} ORDER BY created_at DESC LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read()) list.Add(new SearchHit(SearchKind.Pending, r.GetString(1), Clip(r.GetString(2)), r.GetString(0)));
        return list;
    }

    private static IEnumerable<SearchHit> Materials(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, name, path, pages FROM kb_documents WHERE {Where(cmd, words, "name")} ORDER BY imported_at DESC LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            var path = r.IsDBNull(2) ? null : r.GetString(2);
            list.Add(new SearchHit(SearchKind.Material, r.GetString(1), string.Empty, MaterialRef(r.GetInt64(0), path), Page: 1));
        }

        return list;
    }

    private static IEnumerable<SearchHit> Reviews(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id, doc_title, page, question, key_point FROM review_items WHERE {Where(cmd, words, "question", "key_point")} ORDER BY id DESC LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
            list.Add(new SearchHit(SearchKind.Review, r.GetString(3), $"{r.GetString(1)}|{Clip(r.GetString(4))}", r.GetInt64(0).ToString(CultureInfo.InvariantCulture), Page: r.GetInt32(2)));
        return list;
    }

    /// <summary>AI notes: every section's entries, the guidance, and the questions and answers of the request records.</summary>
    private static IEnumerable<SearchHit> Notes(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, section, kind, text, created_at FROM sandbox_entries
            WHERE section <> 'thoughts' AND (section <> 'requests' OR kind IN ('request', 'answer')) AND {Where(cmd, words, "text")}
            ORDER BY id DESC LIMIT {limit};
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            var section = r.GetString(1);
            DateOnly? at = DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? DateOnly.FromDateTime(t.LocalDateTime) : null;
            var start = DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t2) ? t2.LocalDateTime.TimeOfDay : (TimeSpan?)null;
            list.Add(new SearchHit(SearchKind.Notes, Clip(r.GetString(3), 60), section, section, at, start));
        }

        return list;
    }

    private static string Clip(string text, int max = 80)
    {
        var one = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return one.Length <= max ? one : one[..max] + "…";
    }

    // ---------- recent searches ----------

    /// <summary>The newest first, at most <see cref="RecentKept"/>.</summary>
    public IReadOnlyList<string> Recent()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT term FROM search_history ORDER BY at DESC, rowid DESC LIMIT {RecentKept};";
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    /// <summary>Kept when a result was opened or Enter pressed. A repeat moves to the front; a flagged term is not kept. False when not kept.</summary>
    public bool Remember(string term, DateTime? now = null)
    {
        var t = (term ?? string.Empty).Trim();
        if (!LongEnough(t) || t.Length > 100) return false;
        if (SensitiveContentChecker.CheckRules(t).Flagged) return false;
        using var conn = Open();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO search_history(term, at) VALUES ($t, $a) ON CONFLICT(term) DO UPDATE SET at = excluded.at;";
            cmd.Parameters.AddWithValue("$t", t);
            cmd.Parameters.AddWithValue("$a", (now ?? DateTime.Now).ToString("o", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"DELETE FROM search_history WHERE term NOT IN (SELECT term FROM search_history ORDER BY at DESC, rowid DESC LIMIT {RecentKept});";
            cmd.ExecuteNonQuery();
        }

        return true;
    }

    /// <summary>One term, or all when <paramref name="term"/> is null.</summary>
    public void Forget(string? term)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = term is null ? "DELETE FROM search_history;" : "DELETE FROM search_history WHERE term = $t;";
        if (term is not null) cmd.Parameters.AddWithValue("$t", term);
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
