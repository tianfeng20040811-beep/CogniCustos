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
public sealed partial class SqliteKnowledgeBase : IKnowledgeBase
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
            var (replaces, name) = Resolve(conn, null, material);
            return new ImportPreview(name, material.Pages.Count, passages.Count, empty, replaces is not null);
        }
    }

    /// <summary>Store a material: the same file again replaces it; another file of the same name is kept apart.</summary>
    public KnowledgeDocument Import(MaterialImport material)
    {
        // a book of 500 pages takes about a second: read before the lock, so a search in the meantime does not wait
        var terms = material.Textbook == true || material.Kind == "textbook" ? TermsOf(material) : null;
        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            var stored = Import(conn, tx, material, terms);
            tx.Commit();
            return stored;
        }
    }

    private static IReadOnlyList<BookTerm> TermsOf(MaterialImport material) => TextbookTerms.Extract(TextbookTerms.Lines(material.Pages, material.Bold));

    /// <summary>
    /// The same inside the caller's transaction (a confirmed kb.index proposal). No lock and no
    /// commit here: a second connection to the same database would wait on the caller's write lock.
    /// </summary>
    internal KnowledgeDocument Import(SqliteConnection conn, SqliteTransaction tx, MaterialImport material, IReadOnlyList<BookTerm>? terms = null)
    {
        _scripts = null;
        if (material.Name.Trim().Length == 0) throw new ArgumentException("a material needs a name", nameof(material));
        var (passages, empty) = Cut(material.Pages);
        if (passages.Count == 0) throw new InvalidOperationException("no readable text");

        var (replaces, name) = Resolve(conn, tx, material);
        var kind = material.Kind;
        var sourceRef = material.SourceRef;
        var cloud = material.Cloud;
        if (replaces is { } old)
        {
            // design 46, 2-3 R3: the same file imported again keeps where it came from (a portal file stays one) and a textbook
            // stays a textbook; the old passages, search rows and vectors go in this same transaction
            var (oldKind, oldRef, oldCloud) = Provenance(conn, tx, old);
            sourceRef ??= oldRef;
            cloud ??= oldCloud; // design 55, R22: a file kept from the cloud stays kept when it is read again
            if (kind == "material" && oldKind == "textbook") kind = oldKind;
            Remove(conn, tx, old);
        }

        // design 46, 2-4 R1: the tick of the import decides; without one it stays what it was
        if (material.Textbook is { } ticked && kind is "material" or "textbook") kind = ticked ? "textbook" : "material";

        var imported = DateTimeOffset.Now;
        var path = material.Path is null ? null : Path.GetFullPath(material.Path);
        long id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO kb_documents(name, kind, path, pages, empty_pages, imported_at, author, source_ref, representation, visibility,
                                         bytes, sha256, cloud)
                VALUES ($name, $kind, $path, $pages, $empty, $at, $author, $ref, $form, $vis, $bytes, $sha, $cloud);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$kind", kind);
            cmd.Parameters.AddWithValue("$path", (object?)path ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$pages", material.Pages.Count);
            cmd.Parameters.AddWithValue("$empty", string.Join(",", empty));
            cmd.Parameters.AddWithValue("$at", imported.ToString("O"));
            cmd.Parameters.AddWithValue("$author", material.Author);
            cmd.Parameters.AddWithValue("$ref", (object?)sourceRef ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$form", material.Representation);
            cmd.Parameters.AddWithValue("$vis", material.Visibility);
            cmd.Parameters.AddWithValue("$bytes", (object?)material.Bytes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$sha", (object?)material.Sha256 ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$cloud", cloud == false ? 0 : 1);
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
            cmd.Parameters.AddWithValue("$terms", IndexTerms(text, name));
            cmd.ExecuteNonQuery();
        }

        if (kind == "textbook") StoreTerms(conn, tx, id, terms ?? TermsOf(material));
        return new KnowledgeDocument(id, name, kind, path, material.Pages.Count, empty, passages.Count, imported,
            material.Author, sourceRef, material.Representation, Bytes: material.Bytes, Sha256: material.Sha256, Cloud: cloud != false);
    }

    private static (string Kind, string? SourceRef, bool Cloud) Provenance(SqliteConnection conn, SqliteTransaction tx, long id)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT kind, source_ref, cloud FROM kb_documents WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? (reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1), reader.GetInt64(2) != 0) : ("material", null, true);
    }

    /// <summary>
    /// Design 55, R22, R23: the materials kept for the models on this computer. Every path that hands passages to a cloud model
    /// leaves these out.
    /// </summary>
    public IReadOnlySet<long> KeptFromCloud()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id FROM kb_documents WHERE cloud = 0;";
            var ids = new HashSet<long>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) ids.Add(reader.GetInt64(0));
            return ids;
        }
    }

    /// <summary>
    /// Design 46, 2-3 R1: an older row learns its file's size and SHA-256 the first time the file is seen unchanged. Only a row
    /// that has none is written, so a stamp taken at import is never replaced. False when the row is gone or already has one.
    /// </summary>
    public bool SetFileStamp(long documentId, long bytes, string sha256)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE kb_documents SET bytes = $b, sha256 = $s WHERE id = $id AND sha256 IS NULL; SELECT changes();";
            cmd.Parameters.AddWithValue("$b", bytes);
            cmd.Parameters.AddWithValue("$s", sha256);
            cmd.Parameters.AddWithValue("$id", documentId);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }
    }

    /// <summary>A name not used yet: "X", else "X 2", "X 3"... (an AI summary never replaces anything).</summary>
    internal string FreeName(SqliteConnection conn, SqliteTransaction tx, string name)
    {
        var names = Stored(conn, tx).Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidate = name;
        for (var i = 2; names.Contains(candidate); i++) candidate = $"{name} {i}";
        return candidate;
    }

    /// <summary>The passage's words; the document's name is searchable too ("the SAD slides").</summary>
    internal static string IndexTerms(string text, string name) =>
        string.Join(" ", SearchTerms.ForIndex(text + "\n" + Path.GetFileNameWithoutExtension(name)));

    /// <summary>
    /// What the import replaces and the name it gets. The same file (same path) is replaced; a
    /// different file with the same name keeps both, told apart by its folder.
    /// </summary>
    private static (long? Replaces, string Name) Resolve(SqliteConnection conn, SqliteTransaction? tx, MaterialImport material)
    {
        var name = material.Name.Trim();
        var path = material.Path is null ? null : Path.GetFullPath(material.Path);
        // the review sheet's material carries the lecture's path but is never what an import replaces
        var stored = Stored(conn, tx).Where(d => !ReviewIds(conn, tx).Contains(d.Id)).ToList();

        if (path is not null && stored.FirstOrDefault(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)) is { Id: > 0 } same)
        {
            // a recording's title was typed just now (design 47, 3-7 R7); it holds unless another material has it
            var given = material.Kind == PageWords.Recording && !stored.Any(d => d.Id != same.Id && d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            return (same.Id, given ? name : same.Name);
        }

        var named = stored.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (named.Id == 0) return (null, name);
        if (named.Path is null && path is null) return (named.Id, named.Name);

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var folder = path is null ? null : Path.GetFileName(Path.GetDirectoryName(path));
        var candidate = string.IsNullOrEmpty(folder) ? $"{stem} (2){extension}" : $"{stem} ({folder}){extension}";
        for (var i = 2; stored.Any(d => d.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)); i++)
            candidate = $"{stem} ({i}){extension}";
        return (null, candidate);
    }

    private static List<(long Id, string Name, string? Path)> Stored(SqliteConnection conn, SqliteTransaction? tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id, name, path FROM kb_documents;";
        var list = new List<(long, string, string?)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add((reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
        return list;
    }

    private static HashSet<long> ReviewIds(SqliteConnection conn, SqliteTransaction? tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id FROM kb_documents WHERE kind = 'review';";
        var ids = new HashSet<long>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        return ids;
    }

    // ---------- the review sheet in the knowledge base (design 06, R9-R12) ----------

    /// <summary>"问题\n要点", or the key point alone when no question was asked (R9).</summary>
    private static string ReviewText(ReviewItemRecord item) =>
        string.IsNullOrWhiteSpace(item.Question) ? item.KeyPoint.Trim() : item.Question.Trim() + "\n" + item.KeyPoint.Trim();

    /// <summary>The one material per lecture that holds its review points; made when the first point arrives.</summary>
    private long ReviewDocument(SqliteConnection conn, SqliteTransaction tx, string path, string title)
    {
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = "SELECT id FROM kb_documents WHERE kind = 'review' AND path = $p COLLATE NOCASE LIMIT 1;";
            find.Parameters.AddWithValue("$p", path);
            if (find.ExecuteScalar() is long id) return id;
        }

        var name = FreeName(conn, tx, PromptLanguage.L($"{title}（复习表）", $"{title} (review sheet)", $"{title} (helaian ulang kaji)"));
        using var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = """
            INSERT INTO kb_documents(name, kind, path, pages, empty_pages, imported_at, author, source_ref, representation, visibility)
            VALUES ($name, 'review', $path, 0, '', $at, 'model', $ref, 'summary', 'K');
            SELECT last_insert_rowid();
            """;
        insert.Parameters.AddWithValue("$name", name);
        insert.Parameters.AddWithValue("$path", path);
        insert.Parameters.AddWithValue("$at", DateTimeOffset.Now.ToString("O"));
        insert.Parameters.AddWithValue("$ref", "review:" + path);
        return Convert.ToInt64(insert.ExecuteScalar());
    }

    /// <summary>
    /// Inside the review sheet's own transaction (R10): the point's one passage is written or rewritten, with its
    /// search row. No lock, no commit, no second connection. Returns whether anything changed.
    /// </summary>
    internal bool MirrorReviewItem(SqliteConnection conn, SqliteTransaction tx, ReviewItemRecord item)
    {
        _scripts = null;
        var text = ReviewText(item);
        var docId = ReviewDocument(conn, tx, item.Path, item.DocumentTitle);
        string docName;
        using (var name = conn.CreateCommand())
        {
            name.Transaction = tx;
            name.CommandText = "SELECT name FROM kb_documents WHERE id = $d;";
            name.Parameters.AddWithValue("$d", docId);
            docName = (string)name.ExecuteScalar()!;
        }

        long? passage = null;
        string? oldText = null;
        long oldDoc = 0;
        int oldPage = 0;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = "SELECT id, text, doc_id, page FROM kb_passages WHERE review_item_id = $r;";
            find.Parameters.AddWithValue("$r", item.Id);
            using var reader = find.ExecuteReader();
            if (reader.Read())
            {
                passage = reader.GetInt64(0);
                oldText = reader.GetString(1);
                oldDoc = reader.GetInt64(2);
                oldPage = reader.GetInt32(3);
            }
        }

        if (passage is { } same && oldText == text && oldDoc == docId && oldPage == item.Page) return false;

        using var write = conn.CreateCommand();
        write.Transaction = tx;
        if (passage is { } existing)
        {
            write.CommandText = """
                DELETE FROM kb_search WHERE rowid = $id;
                DELETE FROM kb_vectors WHERE passage_id = $id;
                UPDATE kb_passages SET text = $t, doc_id = $d, page = $p WHERE id = $id;
                INSERT INTO kb_search(rowid, terms) VALUES ($id, $terms);
                """;
            write.Parameters.AddWithValue("$id", existing);
        }
        else
        {
            write.CommandText = """
                INSERT INTO kb_passages(doc_id, page, ord, text, review_item_id) VALUES ($d, $p, $r, $t, $r);
                INSERT INTO kb_search(rowid, terms) VALUES (last_insert_rowid(), $terms);
                """;
            write.Parameters.AddWithValue("$r", item.Id);
        }

        write.Parameters.AddWithValue("$t", text);
        write.Parameters.AddWithValue("$d", docId);
        write.Parameters.AddWithValue("$p", item.Page);
        write.Parameters.AddWithValue("$terms", IndexTerms(text, docName));
        write.ExecuteNonQuery();
        if (passage is not null && oldDoc != docId) DropEmptyReviewDocument(conn, tx, oldDoc);
        return true;
    }

    /// <summary>The point was deleted from the sheet: its passage goes, and the lecture's material when it was the last.</summary>
    internal bool RemoveReviewItem(SqliteConnection conn, SqliteTransaction tx, long reviewItemId)
    {
        _scripts = null;
        long docId;
        long id;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = "SELECT id, doc_id FROM kb_passages WHERE review_item_id = $r;";
            find.Parameters.AddWithValue("$r", reviewItemId);
            using var reader = find.ExecuteReader();
            if (!reader.Read()) return false;
            id = reader.GetInt64(0);
            docId = reader.GetInt64(1);
        }

        using (var delete = conn.CreateCommand())
        {
            delete.Transaction = tx;
            delete.CommandText = """
                DELETE FROM kb_vectors WHERE passage_id = $id;
                DELETE FROM kb_search WHERE rowid = $id;
                DELETE FROM kb_passages WHERE id = $id;
                """;
            delete.Parameters.AddWithValue("$id", id);
            delete.ExecuteNonQuery();
        }

        DropEmptyReviewDocument(conn, tx, docId);
        return true;
    }

    private static void DropEmptyReviewDocument(SqliteConnection conn, SqliteTransaction tx, long docId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            DELETE FROM kb_documents WHERE id = $d AND kind = 'review'
                AND NOT EXISTS (SELECT 1 FROM kb_passages WHERE doc_id = $d);
            """;
        cmd.Parameters.AddWithValue("$d", docId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// R11, once at start-up: points missing from the knowledge base are added, changed text follows the sheet, and
    /// passages of points no longer on the sheet are removed. Returns how many places changed.
    /// </summary>
    public int ReconcileReview(IReadOnlyList<ReviewItemRecord> items)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var tx = conn.BeginTransaction();
            var changed = items.Count(item => MirrorReviewItem(conn, tx, item));
            var kept = items.Select(i => i.Id).ToHashSet();
            var strays = new List<long>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT review_item_id FROM kb_passages WHERE review_item_id IS NOT NULL;";
                using var reader = cmd.ExecuteReader();
                while (reader.Read()) if (!kept.Contains(reader.GetInt64(0))) strays.Add(reader.GetInt64(0));
            }

            changed += strays.Count(id => RemoveReviewItem(conn, tx, id));
            tx.Commit();
            return changed;
        }
    }

    /// <summary>
    /// 12-17: what a passage's material is called where a person or a model reads it: the passages in a prompt, the knowledge
    /// tools, the global search, the request record. A mail or page put in with 收录 is stored as "raw:&lt;id&gt;", not under its
    /// title, because two materials with one name and no file replace each other (<see cref="Resolve"/>); the runtime gives the
    /// title. Null, or a null answer, keeps the stored name. An answer's source is named by it too, and its "raw:&lt;id&gt;" goes in
    /// the source reference, where the interface reads it.
    /// </summary>
    public Func<string, string?>? Label { get; set; }

    private string LabelOf(string name) => Label?.Invoke(name) ?? name;

    /// <summary>
    /// 12-19 (pending line 922, ruled at line 1119 item 9): the text a passage's material is matched by in <see cref="Match"/> and
    /// <see cref="MatchWidened"/>. A mail or page put in with 收录 is matched by its title, the name it is shown by; a file by its
    /// name less the extension, as before. A title is taken whole, for it is no file name: a full stop in it ("Week 5. Lab moved
    /// to Thursday") does not cut it short.
    /// </summary>
    private string MatchTitle(string name) => Label?.Invoke(name) is { } title ? title : Path.GetFileNameWithoutExtension(name);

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
            _scripts = null;
            return removed;
        }
    }

    // ---------- reading ----------

    /// <summary>The same rule as the search's: what is not for the main context is never read out of a named material either.</summary>
    public bool CanBeCited(long documentId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT visibility FROM kb_documents WHERE id = $d;";
            cmd.Parameters.AddWithValue("$d", documentId);
            return cmd.ExecuteScalar() is string visibility && Visibility.CanBeCited(visibility);
        }
    }

    public IReadOnlyList<KnowledgeDocument> Documents()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = DocumentSelect + " ORDER BY d.imported_at DESC, d.id DESC;";
            return ReadDocuments(cmd);
        }
    }

    private const string DocumentSelect = """
        SELECT d.id, d.name, d.kind, d.path, d.pages, d.empty_pages, d.imported_at,
               (SELECT COUNT(*) FROM kb_passages p WHERE p.doc_id = d.id), d.author, d.source_ref, d.representation,
               d.bytes, d.sha256, d.cloud
        FROM kb_documents d
        """;

    private static List<KnowledgeDocument> ReadDocuments(SqliteCommand cmd)
    {
        var list = new List<KnowledgeDocument>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new KnowledgeDocument(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt32(4),
                reader.GetString(5).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList(),
                reader.GetInt32(7),
                DateTimeOffset.TryParse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : DateTimeOffset.MinValue,
                reader.IsDBNull(8) ? "user" : reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? "original" : reader.GetString(10),
                Bytes: reader.IsDBNull(11) ? null : reader.GetInt64(11),
                Sha256: reader.IsDBNull(12) ? null : reader.GetString(12),
                Cloud: reader.IsDBNull(13) || reader.GetInt64(13) != 0));
        }

        return list;
    }

    /// <summary>One material as it is now; null when it is no longer stored (a source tag clicked later, design 06 R29).</summary>
    /// <summary>
    /// Design 46, 2-3 R5: one material's text page by page, its passages joined in reading order. Two versions of a page
    /// with the same text give the same string here, because the passages are cut the same way.
    /// </summary>
    public IReadOnlyDictionary<int, string> PageTexts(long documentId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT page, text FROM kb_passages WHERE doc_id = $d ORDER BY page, ord, id;";
            cmd.Parameters.AddWithValue("$d", documentId);
            var pages = new Dictionary<int, StringBuilder>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var page = reader.GetInt32(0);
                if (!pages.TryGetValue(page, out var text)) pages[page] = text = new StringBuilder();
                else text.Append('\n');
                text.Append(reader.GetString(1));
            }

            return pages.ToDictionary(p => p.Key, p => p.Value.ToString());
        }
    }

    public KnowledgeDocument? Document(long id)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = DocumentSelect + " WHERE d.id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            return ReadDocuments(cmd).FirstOrDefault();
        }
    }

    /// <summary>
    /// Design 06, F7: one material's passages in reading order, a page at a time (<paramref name="take"/> of them after
    /// <paramref name="skip"/>), optionally only one page of the material; with the total, so the page can offer more.
    /// </summary>
    public (IReadOnlyList<(long Id, int Page, string Text)> Passages, int Total) PassagesOf(long documentId, int? page = null, int skip = 0, int take = 40)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var count = conn.CreateCommand();
            count.CommandText = "SELECT COUNT(*) FROM kb_passages WHERE doc_id = $d AND ($p IS NULL OR page = $p);";
            count.Parameters.AddWithValue("$d", documentId);
            count.Parameters.AddWithValue("$p", (object?)page ?? DBNull.Value);
            var total = Convert.ToInt32(count.ExecuteScalar());
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT id, page, text FROM kb_passages WHERE doc_id = $d AND ($p IS NULL OR page = $p)
                ORDER BY page, ord, id LIMIT $take OFFSET $skip;
                """;
            cmd.Parameters.AddWithValue("$d", documentId);
            cmd.Parameters.AddWithValue("$p", (object?)page ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$take", Math.Max(1, take));
            cmd.Parameters.AddWithValue("$skip", Math.Max(0, skip));
            using var r = cmd.ExecuteReader();
            var list = new List<(long, int, string)>();
            while (r.Read()) list.Add((r.GetInt64(0), r.IsDBNull(1) ? 0 : r.GetInt32(1), r.GetString(2)));
            return (list, total);
        }
    }

    /// <summary>Which search is in steady use: keyword only until a local embedding model exists (design 06, F9).</summary>
    public string RetrievalMode => "keyword";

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
                SELECT p.doc_id, d.name, p.page, p.text, d.visibility, bm25(kb_search) AS rank, p.id, d.kind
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
                var (matched, coverage) = Match(terms, text, MatchTitle(name));
                if (matched.Count == 0 || coverage < SearchTerms.Enough) continue;
                found.Add((new KnowledgeHit(LabelOf(name), Snippet(text, matched), coverage, reader.GetInt32(2), reader.GetInt64(0), text,
                    reader.GetInt64(6), "keyword", reader.GetString(7)), reader.GetDouble(5)));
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

    /// <summary>
    /// The passage itself must hold enough of the question's words, or a page would be cited for a
    /// topic it never mentions: asking words ("总结", "slides") do not count, and a word of the file's
    /// name counts only where the passage has it ("进程" on the 进程 page of 进程管理.pdf). A question
    /// about the file itself ("SAD lecture 3 讲了什么") matches its pages.
    /// </summary>
    private static (List<string> Matched, double Coverage) Match(IReadOnlyList<string> terms, string text, string titleText)
    {
        var body = SearchTerms.ForIndex(text).ToHashSet(StringComparer.Ordinal);
        var title = SearchTerms.ForIndex(titleText).ToHashSet(StringComparer.Ordinal);
        var namesFile = terms.Any(title.Contains);
        var asked = terms.Where(t => !SearchTerms.IsRequestWord(t) && !(namesFile && SearchTerms.IsOverviewWord(t))).ToList();
        var rest = asked.Where(t => body.Contains(t) || !title.Contains(t)).ToList();

        // A term in a script the passage does not use can never be found in it: a Chinese question about an English
        // handout ("ABC123 的 Test 1 在第几周？") lost on its Chinese words alone (real-window walk-through, 12-07).
        // Those terms are left out only while two or more terms the passage could hold remain, so one shared acronym
        // in a mostly Chinese question ("SDLC 的瀑布模型有什么缺点") is still not a match.
        var hasCjk = text.Any(SearchTerms.IsCjk);
        var hasLetters = text.Any(c => char.IsLetter(c) && !SearchTerms.IsCjk(c));
        var fitting = rest.Where(t => SearchTerms.Fits(t, hasCjk, hasLetters)).ToList();
        // Design 23, R2: numbers alone ("2026 年 3 月 15 日" against an English page) say nothing about a topic.
        if (fitting.Count >= 2 && fitting.Count < rest.Count && fitting.Any(t => !t.All(char.IsDigit))) rest = fitting;

        if (rest.Count > 0)
        {
            var found = rest.Where(body.Contains).ToList();
            return (found, (double)found.Count / rest.Count);
        }

        // nothing but the file's name and asking words: the named file is what was asked for
        if (asked.Count == 0) asked = terms.ToList();
        var named = asked.Where(t => body.Contains(t) || title.Contains(t)).ToList();
        return (named, (double)named.Count / asked.Count);
    }

    /// <summary>Design 23, R4: whether the citable materials hold a mostly Chinese one, a mostly English one; null until asked again after a change.</summary>
    private volatile Tuple<bool, bool>? _scripts;

    /// <summary>
    /// Design 23, R4: each citable material's first 2000 characters: mostly Chinese (the 30% line the reader uses), or
    /// else mostly English when it has 20 letters or more. Kept in memory until a material is added, changed or removed.
    /// </summary>
    public (bool Chinese, bool English) Scripts()
    {
        if (_scripts is { } known) return (known.Item1, known.Item2);
        var heads = new Dictionary<long, System.Text.StringBuilder>();
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT d.id, d.visibility, p.text FROM kb_passages p JOIN kb_documents d ON d.id = p.doc_id
                ORDER BY d.id, p.page, p.id;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                if (!Visibility.CanBeCited(r.GetString(1))) continue;
                var id = r.GetInt64(0);
                if (!heads.TryGetValue(id, out var head)) heads[id] = head = new System.Text.StringBuilder();
                if (head.Length < 2000) head.Append(r.GetString(2)).Append('\n');
            }
        }

        var chinese = false;
        var english = false;
        foreach (var head in heads.Values)
        {
            var text = head.Length > 2000 ? head.ToString(0, 2000) : head.ToString();
            if (ReaderPromptRules.MostlyChinese(text)) chinese = true;
            else if (text.Count(c => char.IsLetter(c) && !SearchTerms.IsCjk(c)) >= 20) english = true;
        }

        _scripts = Tuple.Create(chinese, english);
        return (chinese, english);
    }

    /// <summary>
    /// Design 23, R6: the search again, widened by the glossary rows and the model's search words, for when the first
    /// one found nothing. Units: the question's own words (less those a found row stands for), each topic row, each
    /// word the model gave. A passage counts when its coverage reaches <see cref="SearchTerms.Enough"/> and it holds at
    /// least one row or model word; question rows only order the passages (coverage, then question rows, then bm25).
    /// </summary>
    public Task<IReadOnlyList<KnowledgeHit>> SearchWidenedAsync(string query, GlossaryMatch glossary, IReadOnlyList<string> keywords,
        int topK = 3, CancellationToken ct = default)
    {
        var terms = SearchTerms.ForQuery(query).Where(t => !glossary.Covered.Contains(t)).ToList();
        var topics = glossary.Groups.Where(g => g.Topic).ToList();
        var questions = glossary.Groups.Where(g => !g.Topic).ToList();
        // 12-11 ruling: the glossary's and the model's English words also in their other British/American spelling, as an "or".
        // C18 ① (ruling of 12-17 03:13): the model's Chinese words go in two-character pieces, as the glossary's sayings do, for the
        // index holds two-character pieces and single characters; whether a passage holds one is still read on the whole word
        var english = glossary.Groups.SelectMany(g => g.QueryWords()).Concat(keywords.SelectMany(QueryPieces)).ToList();
        var words = terms.Concat(SpellingVariants.WithOthers(english))
            .Where(w => w.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (words.Count == 0 || topK <= 0 || topics.Count + keywords.Count == 0) return Task.FromResult<IReadOnlyList<KnowledgeHit>>([]);

        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT p.doc_id, d.name, p.page, p.text, d.visibility, bm25(kb_search) AS rank, p.id, d.kind
                FROM kb_search
                JOIN kb_passages p ON p.id = kb_search.rowid
                JOIN kb_documents d ON d.id = p.doc_id
                WHERE kb_search MATCH $q
                ORDER BY rank
                LIMIT 100;
                """;
            // the model's Latin words as a prefix of their stem (12-10 ruling), the rest as before
            var stems = SpellingVariants.WithOthers(keywords.SelectMany(k => k.Split(' '))).Where(w => w.Length > 0 && SearchTerms.Stem(w) != w.ToLowerInvariant())
                .ToHashSet(StringComparer.Ordinal);
            cmd.Parameters.AddWithValue("$q", string.Join(" OR ", words.Select(t => stems.Contains(t)
                ? "\"" + SearchTerms.Stem(t).Replace("\"", "") + "\"*"
                : "\"" + t.Replace("\"", "") + "\"")));

            var found = new List<(KnowledgeHit Hit, int Questions, double Rank)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (!Visibility.CanBeCited(reader.GetString(4))) continue;
                var text = reader.GetString(3);
                var name = reader.GetString(1);
                var (matched, coverage) = MatchWidened(terms, topics, keywords, text, MatchTitle(name));
                if (matched.Count == 0 || coverage < SearchTerms.Enough) continue;
                var index = SearchTerms.ForIndex(text).ToHashSet(StringComparer.Ordinal);
                var asking = questions.Count(q => q.FoundIn(text, index) is not null);
                found.Add((new KnowledgeHit(LabelOf(name), Snippet(text, matched), coverage, reader.GetInt32(2), reader.GetInt64(0), text,
                    reader.GetInt64(6), "keyword", reader.GetString(7)), asking, reader.GetDouble(5)));
            }

            IReadOnlyList<KnowledgeHit> hits = found
                .OrderByDescending(f => f.Hit.Score)
                .ThenByDescending(f => f.Questions)
                .ThenBy(f => f.Rank)
                .Take(topK)
                .Select(f => f.Hit)
                .ToList();
            return Task.FromResult(hits);
        }
    }

    /// <summary>C18 ①: a model word as the full-text query looks for it: a Chinese one in its two-character pieces, else its words.</summary>
    private static IEnumerable<string> QueryPieces(string word) => word.Length > 2 && word.All(SearchTerms.IsCjk)
        ? Enumerable.Range(0, word.Length - 1).Select(i => word.Substring(i, 2))
        : word.Split(' ');

    /// <summary>R6 for one passage: the words found (for the snippet) and the coverage; empty when no row or model word is in it.</summary>
    private static (List<string> Matched, double Coverage) MatchWidened(IReadOnlyList<string> terms, IReadOnlyList<GlossaryGroup> topics,
        IReadOnlyList<string> keywords, string text, string titleText)
    {
        var body = SearchTerms.ForIndex(text).ToHashSet(StringComparer.Ordinal);
        var title = SearchTerms.ForIndex(titleText).ToHashSet(StringComparer.Ordinal);
        var hasCjk = text.Any(SearchTerms.IsCjk);
        // C18 ② (Fable 12-17): a Chinese page with a course code or two ("XYZ110", "SQL") is not one an English question's own words
        // can be found on. Only for a question with no Chinese in it, as the ruling says (line C): a Chinese question's course code
        // on a Chinese page counts as before
        var englishAsked = terms.Any(t => t.Any(char.IsAsciiLetter)) && !terms.Any(t => t.Any(SearchTerms.IsCjk));
        var hasLetters = hasCjk && englishAsked
            ? body.Count(w => w.Length >= 4 && w.All(char.IsAsciiLetter)) >= 5
            : text.Any(c => char.IsLetter(c) && !SearchTerms.IsCjk(c));

        // (what it is, whether the passage could hold it, what of it the passage holds, a plain number)
        var units = new List<(bool Widened, bool Fits, string? Found, bool Number)>();
        foreach (var t in terms.Where(t => !SearchTerms.IsRequestWord(t) && (body.Contains(t) || !title.Contains(t))))
            units.Add((false, SearchTerms.Fits(t, hasCjk, hasLetters), body.Contains(t) ? t : null, t.All(char.IsDigit)));
        foreach (var g in topics)
            units.Add((true, g.ToEnglish ? hasLetters : hasCjk, g.FoundIn(text, body), false));
        var stemmed = body.Select(SearchTerms.Stem).ToHashSet(StringComparer.Ordinal);
        var heads = 0;   // how many of the two words the model gave first stand on the page
        foreach (var (k, at) in keywords.Select((k, at) => (k, at)))
        {
            var hit = k.All(SearchTerms.IsCjk)
                ? text.Contains(k, StringComparison.Ordinal)
                // "print" for the page on the printer queue (12-29): the beginning of a word on the page, up to three letters longer
                : k.Split(' ').All(w => body.Contains(w) || stemmed.Contains(SearchTerms.Stem(w)) || w.Length >= 5 && w.All(char.IsAsciiLetter) && body.Any(b => b.Length - w.Length is > 0 and <= 3 && b.StartsWith(w, StringComparison.Ordinal))
                    || SpellingVariants.Other(w) is { } o && (body.Contains(o) || stemmed.Contains(SearchTerms.Stem(o))));
            units.Add((true, SearchTerms.Fits(k, hasCjk, hasLetters), hit ? k : null, false));
            if (hit && at < 2 && k.Length >= 4 && k.All(char.IsAsciiLetter) && !SubjectAsked.IsEveryday(k)) heads++;
        }

        // R1 and R2 as in the first search: words this passage's script cannot hold leave, while two or more remain and not only numbers
        var fitting = units.Where(u => u.Fits).ToList();
        // an English question on a Chinese page: only the glossary's and the model's words are left, and a general one among them
        // ("地点", "课程") is on every course page, so more than half of them have to be there
        if (hasCjk && !hasLetters && englishAsked)
        {
            units = fitting.Where(u => u.Widened).ToList();
            if (units.Count(u => u.Found is not null) * 2 <= units.Count) return ([], 0);
        }
        else if (fitting.Count >= 2 && fitting.Count < units.Count && fitting.Any(u => !u.Number)) units = fitting;
        if (units.Count == 0 || !units.Any(u => u.Widened && u.Found is not null)) return ([], 0);
        var matched = units.Where(u => u.Found is not null).Select(u => u.Found!.Split(' ')[0]).ToList();
        // the thing itself is named first: "circular, buffer, sliding, window, …" for the page that says "a circular buffer" was 2 of 6 words, just too few (12-29)
        return (matched, heads == 2 ? Math.Max(SearchTerms.Enough, (double)matched.Count / units.Count) : (double)matched.Count / units.Count);
    }

    // ---------- the old file-backed store ----------

    /// <summary>
    /// Move <c>knowledge.json</c> (the earlier placeholder store) into the database once; the file
    /// is kept as <c>knowledge.json.migrated</c>. Returns how many documents moved.
    /// </summary>
    public int MigrateFrom(string jsonPath, Action<string>? log = null)
    {
        if (!File.Exists(jsonPath)) return 0;
        var moved = 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("not a list");
            foreach (var row in doc.RootElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object) continue;
                string? Field(string field) =>
                    row.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                var source = Field("Source");
                var text = Field("Text");
                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(text)) continue;
                var visibility = Field("Visibility") is { } v ? Visibility.Normalize(v) : Visibility.Knowledge;
                if (Documents().Any(d => d.Name.Equals(source, StringComparison.OrdinalIgnoreCase))) continue;
                Import(new MaterialImport(source, "material", null, [text], SourceRef: "knowledge.json") { Visibility = visibility });
                moved++;
            }

            File.Move(jsonPath, jsonPath + ".migrated", overwrite: true);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or SqliteException or InvalidOperationException)
        {
            // the app must still start; the file stays where it is for a person to look at
            log?.Invoke($"knowledge.json was not moved: {ex.Message}");
        }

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
        if (start <= ImagePageText.Mark.Length && ImagePageText.IsMarked(text)) start = 0; // 12-24: the mark is shown whole, not "…图]"
        var length = Math.Min(text.Length - start, 160);
        var end = start + length;
        // a value cut in half (or from its label) would slip past the checks before the cloud
        var ranges = SensitiveContentChecker.Ranges(text);
        for (var moved = true; moved;)
        {
            moved = false;
            foreach (var (from, to) in ranges)
            {
                if (from < start && to > start) (start, moved) = (from, true);
                if (from < end && to > end) (end, moved) = (to, true);
            }
        }

        length = end - start;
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
            DELETE FROM kb_vectors WHERE passage_id IN (SELECT id FROM kb_passages WHERE doc_id = $id);
            DELETE FROM kb_search WHERE rowid IN (SELECT id FROM kb_passages WHERE doc_id = $id);
            DELETE FROM kb_passages WHERE doc_id = $id;
            DELETE FROM terms WHERE doc_id = $id;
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
        // no break inside a labelled value: "john@gmail." | "com" would hide the address from the checks
        var ranges = SensitiveContentChecker.Ranges(text);
        bool Inside(int at) => ranges.Any(r => r.Start < at && r.End > at);
        var offset = 0; // characters of the page taken into units so far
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
            // a run with no sentence end at all is cut where it must be, still outside any value
            while (piece.Length > Max)
            {
                var cut = Max;
                var start = offset - piece.Length;
                foreach (var (from, to) in ranges)
                    if (from < start + cut && to > start + cut && from > start) cut = from - start;
                current.Append(piece.AsSpan(0, cut));
                Flush();
                piece = piece[cut..];
            }

            current.Append(piece);
            if (current.Length >= Target) Flush();
        }

        foreach (var ch in text)
        {
            unit.Append(ch);
            offset++;
            if (ch is '\n' or '。' or '！' or '？' or '.' or '!' or '?' or '；' && !Inside(offset)) Take();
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

    /// <summary>
    /// 12-10 ruling on the plural gap of A1 row 4 (third layer only): the same plain ending rule for the model's words and the
    /// material's words, on Latin words of 4 letters or more. ies (not eies/aies) → y; es (not aes/ees/oes) → e; s (not us/ss) →
    /// dropped. So requirements → requirement, notes → note, studies → study; status, analysis and class stay.
    /// Design 50, C4: sses, shes, xes and ches lose es (classes → class, hashes → hash, indexes → index, searches → search),
    /// except caches, niches, aches and avalanches, which lose s; quizzes → quiz; other zes keep the plain rule (sizes → size).
    /// Worked out at search time on both sides, so the index needs no rebuild.
    /// </summary>
    public static string Stem(string word)
    {
        if (word.Length < 4 || !word.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')) return word;
        var w = word.ToLowerInvariant();
        if (w.EndsWith("ies", StringComparison.Ordinal) && !w.EndsWith("eies", StringComparison.Ordinal) && !w.EndsWith("aies", StringComparison.Ordinal))
            return w[..^3] + "y";
        if (w == "quizzes") return "quiz";
        if (w is "caches" or "niches" or "aches" or "avalanches") return w[..^1];
        if (w.EndsWith("sses", StringComparison.Ordinal) || w.EndsWith("shes", StringComparison.Ordinal)
            || w.EndsWith("xes", StringComparison.Ordinal) || w.EndsWith("ches", StringComparison.Ordinal))
            return w[..^2];
        if (w.EndsWith("es", StringComparison.Ordinal) && !w.EndsWith("aes", StringComparison.Ordinal) && !w.EndsWith("ees", StringComparison.Ordinal)
            && !w.EndsWith("oes", StringComparison.Ordinal))
            return w[..^1];
        if (w.EndsWith('s') && !w.EndsWith("us", StringComparison.Ordinal) && !w.EndsWith("ss", StringComparison.Ordinal)
            && !w.EndsWith("is", StringComparison.Ordinal)) // analysis, basis (the ruling's own test keeps analysis)
            return w[..^1];
        return w;
    }

    /// <summary>The Chinese characters the terms are cut from (the same range <see cref="Terms"/> reads).</summary>
    public static bool IsCjk(char ch) => ch is >= '一' and <= '鿿';

    /// <summary>
    /// Whether a passage could hold the term at all: a Chinese term needs Chinese characters in the passage, a term
    /// with letters needs letters other than Chinese ones; a number fits anywhere.
    /// </summary>
    public static bool Fits(string term, bool passageHasCjk, bool passageHasLetters) =>
        term.Any(IsCjk) ? passageHasCjk : !term.Any(char.IsLetter) || passageHasLetters;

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

    /// <summary>An English word that says nothing about the subject ("the", "with"), in any case (design 43, R2).</summary>
    public static bool IsStop(string word) => EnglishStop.Contains(word.ToLowerInvariant());

    public static IReadOnlyList<string> ForIndex(string text) => Terms(text, query: false);

    /// <summary>Asking words say nothing about what is asked; the longer phrases go first.</summary>
    private static readonly string[] Asking =
    [
        // before "什么", which would break them up
        "有什么区别", "的区别", "区别是",
        "什么时候", "为什么", "怎么样", "是不是", "有没有", "能不能", "可不可以", "怎么", "什么", "如何", "多少",
        "哪里", "哪个", "哪些", "哪天", "几点", "几号", "请问", "帮我", "给我", "一下",
        // pointing words say nothing about the subject either
        "我们", "你们", "他们", "这个", "那个", "这些", "那些", "它们", "可以", "它", "这", "那",
    ];

    /// <summary>"请解释一下…", "总结…" at the start of a question ask for something; inside it they may be a term (解释器).</summary>
    private static readonly System.Text.RegularExpressions.Regex Request = new(
        "^\\s*(请|帮我|请帮我|给我|麻烦你?)?\\s*(解释|讲讲|讲解|讲一下|总结|概括|介绍|说明|简述)(?![器型性执文书信])(一下|下)?",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Asking words in English and Malay; question side only, and not for capitals (ITU, ADA, INI).</summary>
    private static readonly HashSet<string> QuestionStop = new(StringComparer.Ordinal)
    {
        "give", "example", "describe", "define", "definition", "summarize", "summarise", "summary", "difference", "compare",
        "comparison", "apa", "apakah", "itu", "ini", "yang", "dan", "atau", "untuk", "dengan", "dalam", "ialah",
        "adalah", "pada", "dari", "di", "ke", "bagaimana", "mengapa", "kenapa", "maksud", "cara", "boleh", "saya", "kita",
        "tentang", "jelaskan", "terangkan",
    };

    private static readonly HashSet<string> RequestWords = new(StringComparer.Ordinal)
    {
        "总结", "概括", "介绍", "解释", "说明", "内容", "课件", "讲义",
        "summarise", "summarize", "describe", "slide", "lecture", "note", "chapter",
    };

    public static bool IsRequestWord(string term) => RequestWords.Contains(term);

    /// <summary>Asked about a named file, these ask for what it covers ("SAD lecture 3 的重点").</summary>
    private static readonly HashSet<string> OverviewWords = new(StringComparer.Ordinal)
        { "讲", "考", "重点", "要点", "主要", "要讲", "要内", "我总", "main", "point", "key", "cover", "covered", "isi" };

    public static bool IsOverviewWord(string term) => OverviewWords.Contains(term);

    /// <summary>Connectors left standing between two words say nothing: "include和extend".</summary>
    private const string LoneConnectors = "和与及或有";

    public static IReadOnlyList<string> ForQuery(string text)
    {
        var asked = Request.Replace(text ?? string.Empty, " ");
        foreach (var phrase in Asking) asked = asked.Replace(phrase, " ", StringComparison.Ordinal);
        return Terms(asked, query: true)
            .Where(t => t.Length > 1 || !LoneConnectors.Contains(t[0]))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Singular and plural end up alike on both sides (not as dictionary words): query/queries,
    /// cache/caches, cookie/cookies, process/processes, box/boxes, status/statuses.
    /// </summary>
    private static string Singular(string w)
    {
        if (w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss", StringComparison.Ordinal)) w = w[..^1];
        if (w.Length > 3 && w.EndsWith("ie", StringComparison.Ordinal)) return w[..^2] + "y";
        if (w.Length > 3 && (w.EndsWith("sse", StringComparison.Ordinal) || w.EndsWith("xe", StringComparison.Ordinal)
                             || w.EndsWith("che", StringComparison.Ordinal) || w.EndsWith("she", StringComparison.Ordinal)
                             || w.EndsWith("use", StringComparison.Ordinal))) return w[..^1];
        return w;
    }

    /// <summary>A PDF writes "buffer" with one sign for its two f: the student's "buffer" was not found on that page.</summary>
    public static string Unjoined(string text) => text.IndexOfAny(['\uFB00', '\uFB01', '\uFB02', '\uFB03', '\uFB04']) < 0 ? text
        : text.Replace("\uFB00", "ff").Replace("\uFB01", "fi").Replace("\uFB02", "fl").Replace("\uFB03", "ffi").Replace("\uFB04", "ffl");

    private static List<string> Terms(string text, bool query)
    {
        text = Unjoined(text);
        var terms = new List<string>();
        var word = new StringBuilder();
        var cjk = new StringBuilder();

        void FlushWord()
        {
            if (word.Length == 0) return;
            var original = word.ToString();
            var w = original.ToLowerInvariant();
            word.Clear();
            if (EnglishStop.Contains(w)) return;
            if (query && !(original.Length > 1 && original.All(char.IsUpper)) && QuestionStop.Contains(w)) return;
            w = Singular(w);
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
            // connectors split the question only: the passage keeps every piece, or 参与者 would vanish from it
            var start = 0;
            for (var i = 2; query && i + 2 < run.Length; i++)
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
