using System.Globalization;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The knowledge base (proposal UC04/UC05): the student's confirmed materials, split into passages
/// that remember their file and page, searchable through SQLite's full-text index. Vector search
/// (the proposal's LanceDB) is not built yet; <see cref="IKnowledgeBase"/> is the seam it would use.
///
/// Only what the student imported or confirmed is written here, so every document is citable (K).
/// </summary>
public sealed class SqliteKnowledgeBase : IKnowledgeBase
{
    private readonly string _connectionString;
    private readonly object _sync = new();

    public SqliteKnowledgeBase(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    // ---------- writing ----------

    public ImportPreview Preview(MaterialImport material)
    {
        var (passages, empty) = Cut(material.Pages);
        lock (_sync)
        {
            using var conn = Open();
            return new ImportPreview(material.Name, material.Pages.Count, passages.Count, empty, FindByName(conn, null, material.Name) is not null);
        }
    }

    /// <summary>Store a material; one with the same name is replaced.</summary>
    public KnowledgeDocument Import(MaterialImport material)
    {
        var name = material.Name.Trim();
        if (name.Length == 0) throw new ArgumentException("a material needs a name", nameof(material));
        var (passages, empty) = Cut(material.Pages);
        if (passages.Count == 0) throw new InvalidOperationException("no readable text");

        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            if (FindByName(conn, tx, name) is { } old) Remove(conn, tx, old);

            var imported = DateTimeOffset.Now;
            long id;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO kb_documents(name, kind, path, pages, empty_pages, imported_at, author, source_ref, representation, visibility)
                    VALUES ($name, $kind, $path, $pages, $empty, $at, $author, $ref, $form, $vis);
                    SELECT last_insert_rowid();
                    """;
                cmd.Parameters.AddWithValue("$name", name);
                cmd.Parameters.AddWithValue("$kind", material.Kind);
                cmd.Parameters.AddWithValue("$path", (object?)material.Path ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$pages", material.Pages.Count);
                cmd.Parameters.AddWithValue("$empty", string.Join(",", empty));
                cmd.Parameters.AddWithValue("$at", imported.ToString("O"));
                cmd.Parameters.AddWithValue("$author", material.Author);
                cmd.Parameters.AddWithValue("$ref", (object?)material.SourceRef ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$form", material.Representation);
                cmd.Parameters.AddWithValue("$vis", material.Visibility);
                id = Convert.ToInt64(cmd.ExecuteScalar());
            }

            var ord = 0;
            foreach (var (page, text) in passages)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO kb_passages(doc_id, page, ord, text) VALUES ($d, $p, $o, $t);
                    INSERT INTO kb_search(rowid, terms) VALUES (last_insert_rowid(), $terms);
                    """;
                cmd.Parameters.AddWithValue("$d", id);
                cmd.Parameters.AddWithValue("$p", page);
                cmd.Parameters.AddWithValue("$o", ord++);
                cmd.Parameters.AddWithValue("$t", text);
                // the document's name is searchable too: "the SAD slides" finds them
                cmd.Parameters.AddWithValue("$terms", string.Join(" ", SearchTerms.ForIndex(text + "\n" + Path.GetFileNameWithoutExtension(name))));
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
            return new KnowledgeDocument(id, name, material.Kind, material.Path, material.Pages.Count, empty, passages.Count, imported);
        }
    }

    public Task IndexAsync(string source, string text, CancellationToken ct = default)
    {
        Import(new MaterialImport(source, "material", null, [text]));
        return Task.CompletedTask;
    }

    public bool Delete(long documentId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            var removed = Remove(conn, tx, documentId);
            tx.Commit();
            return removed;
        }
    }

    // ---------- reading ----------

    public IReadOnlyList<KnowledgeDocument> Documents()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT d.id, d.name, d.kind, d.path, d.pages, d.empty_pages, d.imported_at,
                       (SELECT COUNT(*) FROM kb_passages p WHERE p.doc_id = d.id)
                FROM kb_documents d ORDER BY d.imported_at DESC, d.id DESC;
                """;
            var list = new List<KnowledgeDocument>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new KnowledgeDocument(
                    reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt32(4),
                    reader.GetString(5).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
                    reader.GetInt32(7),
                    DateTimeOffset.TryParse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : DateTimeOffset.MinValue));
            }

            return list;
        }
    }

    /// <summary>
    /// The passages closest to the question, best first: enough of the question's words must be in
    /// a passage, so an unrelated question finds nothing rather than something.
    /// </summary>
    public Task<IReadOnlyList<KnowledgeHit>> SearchAsync(string query, int topK = 5, CancellationToken ct = default)
    {
        var terms = SearchTerms.ForQuery(query);
        if (terms.Count == 0 || topK <= 0) return Task.FromResult<IReadOnlyList<KnowledgeHit>>([]);

        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT p.doc_id, d.name, p.page, p.text, d.visibility, bm25(kb_search) AS rank
                FROM kb_search
                JOIN kb_passages p ON p.id = kb_search.rowid
                JOIN kb_documents d ON d.id = p.doc_id
                WHERE kb_search MATCH $q
                ORDER BY rank
                LIMIT 60;
                """;
            cmd.Parameters.AddWithValue("$q", string.Join(" OR ", terms.Select(t => "\"" + t + "\"")));

            var found = new List<(KnowledgeHit Hit, double Rank)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (!Visibility.CanBeCited(reader.GetString(4))) continue;
                var text = reader.GetString(3);
                var name = reader.GetString(1);
                var present = SearchTerms.ForIndex(text + "\n" + Path.GetFileNameWithoutExtension(name)).ToHashSet(StringComparer.Ordinal);
                var matched = terms.Where(present.Contains).ToList();
                var coverage = (double)matched.Count / terms.Count;
                if (matched.Count == 0 || coverage < SearchTerms.Enough) continue;
                found.Add((new KnowledgeHit(name, Snippet(text, matched), coverage, reader.GetInt32(2), reader.GetInt64(0), text), reader.GetDouble(5)));
            }

            IReadOnlyList<KnowledgeHit> hits = found
                .OrderByDescending(f => f.Hit.Score)
                .ThenBy(f => f.Rank)
                .Take(topK)
                .Select(f => f.Hit)
                .ToList();
            return Task.FromResult(hits);
        }
    }

    // ---------- the old file-backed store ----------

    /// <summary>
    /// Move <c>knowledge.json</c> (the earlier placeholder store) into the database once; the file
    /// is kept as <c>knowledge.json.migrated</c>. Returns how many documents moved.
    /// </summary>
    public int MigrateFrom(string jsonPath)
    {
        if (!File.Exists(jsonPath)) return 0;
        var moved = 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            foreach (var row in doc.RootElement.EnumerateArray())
            {
                var source = row.TryGetProperty("Source", out var s) ? s.GetString() : null;
                var text = row.TryGetProperty("Text", out var t) ? t.GetString() : null;
                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(text)) continue;
                var visibility = row.TryGetProperty("Visibility", out var v) && v.ValueKind == JsonValueKind.String
                    ? Visibility.Normalize(v.GetString())
                    : Visibility.Knowledge;
                if (Documents().Any(d => d.Name == source)) continue;
                Import(new MaterialImport(source, "material", null, [text], SourceRef: "knowledge.json") { Visibility = visibility });
                moved++;
            }
        }
        catch (JsonException)
        {
            return moved; // a broken file stays where it is for a person to look at
        }

        File.Move(jsonPath, jsonPath + ".migrated", overwrite: true);
        return moved;
    }

    // ---------- helpers ----------

    private static (List<(int Page, string Text)> Passages, List<int> Empty) Cut(IReadOnlyList<string> pages)
    {
        var passages = new List<(int, string)>();
        var empty = new List<int>();
        for (var i = 0; i < pages.Count; i++)
        {
            var cut = Passages.Split(pages[i]);
            if (cut.Count == 0) empty.Add(i + 1);
            passages.AddRange(cut.Select(text => (i + 1, text)));
        }

        return (passages, empty);
    }

    private static string Snippet(string text, IReadOnlyList<string> matched)
    {
        var first = matched
            .Select(t => text.IndexOf(t, StringComparison.OrdinalIgnoreCase))
            .Where(i => i >= 0)
            .DefaultIfEmpty(0)
            .Min();
        var start = Math.Max(0, first - 40);
        var length = Math.Min(text.Length - start, 160);
        var cut = text.Substring(start, length).Replace('\n', ' ').Trim();
        return (start > 0 ? "…" : "") + cut + (start + length < text.Length ? "…" : "");
    }

    private static long? FindByName(SqliteConnection conn, SqliteTransaction? tx, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id FROM kb_documents WHERE name = $n;";
        cmd.Parameters.AddWithValue("$n", name.Trim());
        return cmd.ExecuteScalar() is { } id ? Convert.ToInt64(id) : null;
    }

    private static bool Remove(SqliteConnection conn, SqliteTransaction tx, long documentId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DELETE FROM kb_search WHERE rowid IN (SELECT id FROM kb_passages WHERE doc_id = $id);
            DELETE FROM kb_passages WHERE doc_id = $id;
            DELETE FROM kb_documents WHERE id = $id;
            SELECT changes();
            """;
        cmd.Parameters.AddWithValue("$id", documentId);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}

/// <summary>Page text cut into passages a model can read, ending at sentence or line breaks.</summary>
public static class Passages
{
    public const int Target = 500;
    public const int Max = 900;

    public static IReadOnlyList<string> Split(string pageText)
    {
        var text = (pageText ?? string.Empty).Replace("\r\n", "\n").Trim();
        var passages = new List<string>();
        var current = new StringBuilder();
        var unit = new StringBuilder();

        void Flush()
        {
            var passage = current.ToString().Trim();
            if (passage.Length > 0) passages.Add(passage);
            current.Clear();
        }

        void Take()
        {
            var piece = unit.ToString();
            unit.Clear();
            if (current.Length + piece.Length > Max) Flush();
            // a run with no sentence end at all is cut where it must be
            while (piece.Length > Max)
            {
                current.Append(piece.AsSpan(0, Max));
                Flush();
                piece = piece[Max..];
            }

            current.Append(piece);
            if (current.Length >= Target) Flush();
        }

        foreach (var ch in text)
        {
            unit.Append(ch);
            if (ch is '\n' or '。' or '！' or '？' or '.' or '!' or '?' or '；') Take();
        }

        if (unit.Length > 0) Take();
        Flush();
        return passages;
    }
}

/// <summary>
/// The words a passage and a question are matched on. Latin words are lower-cased with a plain
/// plural "s" removed; Chinese is matched on two-character pieces (a trigram index would miss the
/// two-character words most terms are). Only pure particles split a Chinese run: characters that
/// also sit inside terms (参与者, 请求, 行为, 并发) must not break them.
/// </summary>
public static class SearchTerms
{
    /// <summary>The share of a question's terms a passage must contain to count as relevant.</summary>
    public const double Enough = 0.34;

    private const string Particles = "的了是什么怎吗呢啊吧呀啥哪";

    /// <summary>A connector splits only when two words of two characters or more stand around it (用例和类图, not 参与者).</summary>
    private const string Connectors = "和与及或";

    /// <summary>Trailing characters that are not part of the word before them (系统中, 用例图有).</summary>
    private const string Tails = "有里中上下个些";

    private static readonly HashSet<string> EnglishStop = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "is", "are", "was", "were", "be", "of", "to", "in", "on", "at", "and", "or", "for", "with",
        "my", "me", "i", "you", "it", "its", "this", "that", "these", "those", "what", "which", "who", "how", "why",
        "when", "where", "do", "does", "did", "can", "could", "please", "explain", "about", "tell", "there", "any",
        "between", "from", "as", "by", "if", "so", "than", "then", "into", "we", "our", "your",
    };

    public static IReadOnlyList<string> ForIndex(string text) => Terms(text, query: false);

    /// <summary>Asking words say nothing about what is asked; the longer phrases go first.</summary>
    private static readonly string[] Asking =
    [
        "什么时候", "为什么", "怎么样", "是不是", "有没有", "能不能", "可不可以", "怎么", "什么", "如何", "多少",
        "哪里", "哪个", "哪些", "哪天", "几点", "几号", "请问", "帮我", "一下",
        // pointing words say nothing about the subject either
        "我们", "你们", "他们", "这个", "那个", "这些", "那些", "它们", "可以", "它", "这", "那",
    ];

    public static IReadOnlyList<string> ForQuery(string text)
    {
        var asked = text ?? string.Empty;
        foreach (var phrase in Asking) asked = asked.Replace(phrase, " ", StringComparison.Ordinal);
        return Terms(asked, query: true).Distinct(StringComparer.Ordinal).ToList();
    }

    private static List<string> Terms(string text, bool query)
    {
        var terms = new List<string>();
        var word = new StringBuilder();
        var cjk = new StringBuilder();

        void FlushWord()
        {
            if (word.Length == 0) return;
            var w = word.ToString().ToLowerInvariant();
            word.Clear();
            if (EnglishStop.Contains(w)) return;
            if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal)) w = w[..^1];
            if (w.Length > 1 || char.IsDigit(w[0])) terms.Add(w);
        }

        void Add(string run)
        {
            while (query && run.Length > 2 && Tails.Contains(run[^1])) run = run[..^1];
            if (run.Length == 1)
            {
                terms.Add(run);
                return;
            }

            for (var i = 0; i + 1 < run.Length; i++) terms.Add(run.Substring(i, 2));
            // the index also keeps single characters, for questions about one
            if (!query) terms.AddRange(run.Select(c => c.ToString()));
        }

        void FlushCjk()
        {
            if (cjk.Length == 0) return;
            var run = cjk.ToString();
            cjk.Clear();
            var start = 0;
            for (var i = 2; i + 2 < run.Length; i++)
            {
                if (i - start < 2 || !Connectors.Contains(run[i])) continue;
                Add(run[start..i]);
                start = i + 1;
            }

            Add(run[start..]);
        }

        foreach (var ch in text ?? string.Empty)
        {
            if (ch is >= '一' and <= '鿿')
            {
                FlushWord();
                if (Particles.Contains(ch)) FlushCjk();
                else cjk.Append(ch);
            }
            else if (char.IsLetterOrDigit(ch))
            {
                FlushCjk();
                word.Append(ch);
            }
            else
            {
                FlushWord();
                FlushCjk();
            }
        }

        FlushWord();
        FlushCjk();
        return terms;
    }
}
