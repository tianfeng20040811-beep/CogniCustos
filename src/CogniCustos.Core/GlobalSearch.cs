using System.Globalization;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Which group a search result is in, in the fixed order the panel shows them.</summary>
/// <summary>The groups in the order shown; MailFile: design 55, R24 (the files taken out of mail).</summary>
public enum SearchKind { Task, Calendar, Pending, Material, MailFile, Review, Notes, Chat }

/// <summary>
/// One result. <paramref name="Ref"/> is what opening it needs: a task id, a block id, a proposal id, a
/// file path (or a knowledge document id when there is no file), a review item id, a notes section, "conversation:message".
/// </summary>
public sealed record SearchHit(SearchKind Kind, string Title, string Detail, string Ref,
    DateOnly? Date = null, TimeSpan? Start = null, TimeSpan? End = null, int? Page = null, bool Done = false, bool Recording = false, string? PassageId = null);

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
            hits.AddRange(MailFiles(conn, words, perGroup));
            hits.AddRange(Reviews(conn, words, perGroup));
            hits.AddRange(Notes(conn, words, perGroup));
            hits.AddRange(Chats(conn, words, perGroup));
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
                hits.Add(new SearchHit(SearchKind.Material, hit.Source, Clip(hit.Snippet), key, Page: hit.Page, Recording: hit.Kind == PageWords.Recording,
                    PassageId: hit.PassageId?.ToString(CultureInfo.InvariantCulture)));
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
            var any = columns.Select(c => $"{c} LIKE $w{i} ESCAPE '\\'").ToList();
            // the window shows the program's own words around a title in the interface language, so they are found in it too (review 12-24)
            if (columns[0] == "title")
                foreach (var stored in StoredTitles.StoredFor(words[i]))
                {
                    var name = $"$s{cmd.Parameters.Count}";
                    cmd.Parameters.AddWithValue(name, LikePattern(stored));
                    any.Add($"title LIKE {name} ESCAPE '\\'");
                }
            parts.Add("(" + string.Join(" OR ", any) + ")");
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
        // design 48, 4-10 R3: an entry is found by its place too, and shown with it
        cmd.CommandText = $"SELECT id, date, start, end, title, place FROM schedule_blocks WHERE archived_at IS NULL AND {Where(cmd, words, "title", "place")} ORDER BY date DESC, start LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            DateOnly? date = DateOnly.TryParse(r.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            TimeSpan? Clock(int i) => TimeSpan.TryParse(r.GetString(i), CultureInfo.InvariantCulture, out var t) ? t : null;
            list.Add(new SearchHit(SearchKind.Calendar, PlannerTools.TitleWithPlace(r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5)), string.Empty, r.GetInt64(0).ToString(CultureInfo.InvariantCulture), date, Clock(2), Clock(3)));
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
        cmd.CommandText = $"SELECT id, name, path, pages, kind FROM kb_documents WHERE {Where(cmd, words, "name")} ORDER BY imported_at DESC LIMIT {limit};";
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            var path = r.IsDBNull(2) ? null : r.GetString(2);
            list.Add(new SearchHit(SearchKind.Material, r.GetString(1), string.Empty, MaterialRef(r.GetInt64(0), path),
                Page: r.GetString(4) == PageWords.Recording ? null : 1, Recording: r.GetString(4) == PageWords.Recording));
        }

        return list;
    }

    /// <summary>
    /// Design 55, R24: the files taken out of mail, by name, each content once (R10), in the list's order: the newest mail first and a
    /// mail's files in their order in it (a mail no longer kept last). The detail is the mail's subject and the date the mail's, as
    /// the list shows them (the day it was taken out when the mail is no longer kept).
    /// A file the student deleted outside is dropped by the caller, which knows the folder.
    /// </summary>
    private static IEnumerable<SearchHit> MailFiles(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT f.id, f.name, COALESCE(m.subject, ''), COALESCE(m.sent_at, f.taken_at) FROM mail_files f LEFT JOIN mail_messages m ON m.key = f.mail_key
            WHERE f.state = 'taken' AND {Where(cmd, words, "f.name")}
            AND f.id = (SELECT g.id FROM mail_files g WHERE g.state = 'taken' AND g.path = f.path ORDER BY g.taken_at DESC, g.id DESC LIMIT 1)
            ORDER BY m.sent_at IS NULL, m.sent_at DESC, (SELECT MAX(h.id) FROM mail_files h WHERE h.state = 'taken' AND h.mail_key = f.mail_key) DESC, f.id
            LIMIT {limit};
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            DateOnly? day = !r.IsDBNull(3) && DateTimeOffset.TryParse(r.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
                ? DateOnly.FromDateTime(at.LocalDateTime) : null;
            list.Add(new SearchHit(SearchKind.MailFile, r.GetString(1), Clip(r.GetString(2)), r.GetInt64(0).ToString(CultureInfo.InvariantCulture), day));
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

    /// <summary>
    /// AI notes: what the page shows, which is each section's newest entry (the guidance too), and the questions and
    /// answers of the request records. Design 46, 2-2: a result opens at its row, so an older version of a section,
    /// which no page shows, is not offered. A section's reference is its name; a request's is "requests:" + its group.
    /// </summary>
    private static IEnumerable<SearchHit> Notes(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT id, section, kind, text, created_at, source_ref FROM sandbox_entries
            WHERE section NOT IN ('thoughts', 'ai-lines')
              AND ((section = 'requests' AND kind IN ('request', 'answer'))
                   OR (section <> 'requests' AND id IN (SELECT MAX(id) FROM sandbox_entries GROUP BY section)))
              AND {Where(cmd, words, "text")}
            ORDER BY id DESC LIMIT {limit};
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            var section = r.GetString(1);
            DateOnly? at = DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? DateOnly.FromDateTime(t.LocalDateTime) : null;
            var start = DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t2) ? t2.LocalDateTime.TimeOfDay : (TimeSpan?)null;
            var reference = section == "requests" && !r.IsDBNull(5) ? "requests:" + r.GetString(5) : section;
            list.Add(new SearchHit(SearchKind.Notes, Clip(r.GetString(3), 60), section, reference, at, start));
        }

        return list;
    }

    /// <summary>
    /// Design 32, R34: what was said to the assistant, its answers and the student's notes on them, the newest first. The title is the text
    /// that matched (the note when the words are only there), the detail the conversation's title, the reference "conversation:message".
    /// </summary>
    private static IEnumerable<SearchHit> Chats(SqliteConnection conn, IReadOnlyList<string> words, int limit)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT m.id, m.conversation_id, m.text, COALESCE(m.note, ''), m.created_at, c.title
            FROM conversation_messages m JOIN conversations c ON c.id = m.conversation_id
            WHERE {Where(cmd, words, "m.text", "m.note")} ORDER BY m.id DESC LIMIT {limit};
            """;
        using var r = cmd.ExecuteReader();
        var list = new List<SearchHit>();
        while (r.Read())
        {
            var (text, note) = (r.GetString(2), r.GetString(3));
            var inText = words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
            var at = DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.LocalDateTime : (DateTime?)null;
            list.Add(new SearchHit(SearchKind.Chat, Clip(inText ? text : note, 60), r.GetString(5),
                string.Create(CultureInfo.InvariantCulture, $"{r.GetInt64(1)}:{r.GetInt64(0)}"), at is { } day ? DateOnly.FromDateTime(day) : null, at?.TimeOfDay));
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
