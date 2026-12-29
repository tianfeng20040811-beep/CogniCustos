using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One document the user opened in the point-read window.</summary>
public sealed record StudyDocumentRecord(
    string Path,
    string Title,
    int Pages,
    int LastPage,
    DateTimeOffset OpenedAt,
    int QuestionCount);

/// <summary>One question the user asked in the point-read window (the question only, never the answer).</summary>
public sealed record StudyQuestionRecord(long Id, string Path, int Page, string Question, DateTimeOffset AskedAt);

/// <summary>Design 31, R19: how many questions were asked on one page of one file (a quick action counts as one).</summary>
public sealed record AskedPage(string Path, int Page, int Count);

/// <summary>
/// One entry of the review sheet: an explanation the user chose to keep, reduced to a key
/// point they can take in at a glance. The full explanation and the boxed text stay with it
/// for when the key point is not enough.
/// </summary>
public sealed record ReviewItemRecord(
    long Id,
    string Path,
    string DocumentTitle,
    int Page,
    string Question,
    string KeyPoint,
    string KeyPointKind,
    string Excerpt,
    string Answer,
    DateTimeOffset CreatedAt,
    int? WasPage = null,
    bool NotFound = false);

/// <summary>Who wrote a review key point. Stored as text; anything else is refused, not guessed.</summary>
public static class KeyPointKinds
{
    /// <summary>A model condensed the explanation.</summary>
    public const string Model = "model";

    /// <summary>No model was available: the point was cut from the explanation (docs §6.9).</summary>
    public const string Fallback = "fallback";

    /// <summary>The user rewrote it.</summary>
    public const string User = "user";

    /// <summary>A sentence of the material itself, kept from a practice question answered wrong (design 47, 3-1).</summary>
    public const string Source = "source";

    public static bool IsKnown(string? kind) => kind is Model or Fallback or User or Source;
}

/// <summary>
/// The study record behind the study page and the review sheet, in the main database file.
///
/// Zones (docs/PARTITION-MODEL.md):
/// - the reading record (documents, questions) is the user's own activity: main zone, written
///   directly by the application, like a calendar entry the user adds by hand;
/// - a review item holds AI output (the explanation and usually the key point). It is written
///   only when the user presses "add to review sheet", which is the confirmation the sandbox →
///   knowledge channel requires; the row is marked partition 'kb', author 'model', visibility 'K'.
/// </summary>
public sealed class SqliteStudyLog
{
    public const int MaxTitleChars = 300;
    public const int MaxQuestionChars = 2000;
    public const int MaxKeyPointChars = 200;
    public const int MaxExcerptChars = 1500;
    public const int MaxAnswerChars = 8000;

    private readonly string _connectionString;

    private readonly SqliteKnowledgeBase? _knowledge;

    /// <param name="knowledge">When given, each review point is mirrored into the knowledge base in the same transaction (design 06, R10).</param>
    /// <summary>The database file, for the stores that keep theirs beside the reading record.</summary>
    public string DbPath { get; }

    public SqliteStudyLog(string dbPath, SqliteKnowledgeBase? knowledge = null)
    {
        _knowledge = knowledge;
        var path = DbPath = System.IO.Path.GetFullPath(dbPath);
        var dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    // ---------- the reading record ----------

    /// <summary>Every document, most recently opened first, with how many questions it has.</summary>
    public IReadOnlyList<StudyDocumentRecord> Documents()
    {
        var list = new List<StudyDocumentRecord>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT d.path, d.title, d.pages, d.last_page, d.opened_at,
                   (SELECT COUNT(*) FROM study_questions q WHERE q.path = d.path)
            FROM study_documents d
            ORDER BY d.opened_at DESC;
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new StudyDocumentRecord(
                reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3),
                ParseTime(reader.GetString(4)), reader.GetInt32(5)));
        }

        return list;
    }

    /// <summary>The questions asked in one document, oldest first.</summary>
    public IReadOnlyList<StudyQuestionRecord> Questions(string path)
    {
        var list = new List<StudyQuestionRecord>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, path, page, question, asked_at FROM study_questions
            WHERE path = $path ORDER BY asked_at ASC, id ASC;
            """;
        cmd.Parameters.AddWithValue("$path", path);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new StudyQuestionRecord(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2),
                reader.GetString(3), ParseTime(reader.GetString(4))));
        }

        return list;
    }

    /// <summary>
    /// The reader opened this file. A file seen before keeps its last page; its title and page
    /// count follow the latest open (a page count of 0 means "unknown" and keeps the old one).
    /// </summary>
    public void Opened(string path, string title, int pages, DateTimeOffset? at = null)
    {
        RequirePath(path);
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO study_documents(path, title, pages, last_page, opened_at, source_ref)
            VALUES ($path, $title, $pages, 1, $at, $ref)
            ON CONFLICT(path) DO UPDATE SET
                title     = excluded.title,
                pages     = CASE WHEN excluded.pages > 0 THEN excluded.pages ELSE study_documents.pages END,
                opened_at = excluded.opened_at;
            """;
        cmd.Parameters.AddWithValue("$path", path);
        cmd.Parameters.AddWithValue("$title", Clip(string.IsNullOrWhiteSpace(title) ? System.IO.Path.GetFileName(path) : title, MaxTitleChars));
        cmd.Parameters.AddWithValue("$pages", Math.Max(0, pages));
        cmd.Parameters.AddWithValue("$at", Stamp(at));
        cmd.Parameters.AddWithValue("$ref", "file:" + path);
        cmd.ExecuteNonQuery();
    }

    /// <summary>The user is on this page of an opened file. Unknown files and pages below 1 are ignored.</summary>
    public void PageSeen(string path, int page)
    {
        if (page < 1) return;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE study_documents SET last_page = $page WHERE path = $path;";
        cmd.Parameters.AddWithValue("$path", path);
        cmd.Parameters.AddWithValue("$page", page);
        cmd.ExecuteNonQuery();
    }

    /// <summary>A question was asked on this page. Returns the new row's id.</summary>
    public long Asked(string path, int page, string question, DateTimeOffset? at = null)
    {
        RequirePath(path);
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, "page must be 1 or more");

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO study_questions(path, page, question, asked_at, source_ref)
            VALUES ($path, $page, $q, $at, $ref);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$path", path);
        cmd.Parameters.AddWithValue("$page", page);
        cmd.Parameters.AddWithValue("$q", Clip(question ?? string.Empty, MaxQuestionChars));
        cmd.Parameters.AddWithValue("$at", Stamp(at));
        cmd.Parameters.AddWithValue("$ref", $"file:{path}#p{page}");
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Design 31, R19: the questions counted by file and page, in one read (the plan's material suggestions).</summary>
    public IReadOnlyList<AskedPage> AskedPages()
    {
        var list = new List<AskedPage>();
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT path, page, COUNT(*) FROM study_questions GROUP BY path, page;";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(new AskedPage(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2)));
        return list;
    }

    /// <summary>
    /// Remove a document and its questions in one transaction. Review items stay: they are
    /// material the user chose to keep, and removing a reading record must not take them along.
    /// </summary>
    public bool Forget(string path)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var questions = conn.CreateCommand())
        {
            questions.Transaction = tx;
            questions.CommandText = "DELETE FROM study_questions WHERE path = $path;";
            questions.Parameters.AddWithValue("$path", path);
            questions.ExecuteNonQuery();
        }

        int removed;
        using (var document = conn.CreateCommand())
        {
            document.Transaction = tx;
            document.CommandText = "DELETE FROM study_documents WHERE path = $path;";
            document.Parameters.AddWithValue("$path", path);
            removed = document.ExecuteNonQuery();
        }

        PracticeStore.Forget(conn, tx, path); // design 47, 3-1: its practice goes with it
        CardStore.Forget(conn, tx, path); // 3-3: and its quick cards
        tx.Commit();
        return removed > 0;
    }

    // ---------- the review sheet ----------

    /// <summary>Every review item, newest first.</summary>
    public IReadOnlyList<ReviewItemRecord> ReviewItems()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{SelectReview} ORDER BY created_at DESC, id DESC;";
        return ReadReview(cmd);
    }

    public ReviewItemRecord? ReviewItem(long id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"{SelectReview} WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return ReadReview(cmd).FirstOrDefault();
    }

    /// <summary>
    /// Keep an explanation on the review sheet. The same explanation added twice is one item
    /// (docs §6.5): the existing row comes back and nothing new is written.
    /// An empty key point or an unknown kind is refused rather than defaulted (docs §6.3).
    /// </summary>
    public ReviewItemRecord ReviewAdd(string path, string documentTitle, int page, string question,
        string keyPoint, string keyPointKind, string excerpt, string answer, DateTimeOffset? at = null)
    {
        RequirePath(path);
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page), page, "page must be 1 or more");
        if (string.IsNullOrWhiteSpace(keyPoint)) throw new ArgumentException("a review item needs a key point", nameof(keyPoint));
        if (!KeyPointKinds.IsKnown(keyPointKind))
            throw new ArgumentException($"unknown key point kind '{keyPointKind}' (expected model | fallback | user | source)", nameof(keyPointKind));

        var cleanQuestion = Clip(question ?? string.Empty, MaxQuestionChars);
        var cleanAnswer = Clip(answer ?? string.Empty, MaxAnswerChars);

        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = $"{SelectReview} WHERE path = $path AND page = $page AND question = $q AND answer = $a LIMIT 1;";
            find.Parameters.AddWithValue("$path", path);
            find.Parameters.AddWithValue("$page", page);
            find.Parameters.AddWithValue("$q", cleanQuestion);
            find.Parameters.AddWithValue("$a", cleanAnswer);
            if (ReadReview(find).FirstOrDefault() is { } existing)
            {
                // the same explanation again: nothing new, but a point missing from the knowledge base is filled in
                _knowledge?.MirrorReviewItem(conn, tx, existing);
                tx.Commit();
                return existing;
            }
        }

        long id;
        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO review_items(path, doc_title, page, question, key_point, key_point_kind,
                                         excerpt, answer, created_at, source_ref)
                VALUES ($path, $title, $page, $q, $kp, $kind, $ex, $a, $at, $ref);
                SELECT last_insert_rowid();
                """;
            insert.Parameters.AddWithValue("$path", path);
            insert.Parameters.AddWithValue("$title", Clip(string.IsNullOrWhiteSpace(documentTitle) ? System.IO.Path.GetFileName(path) : documentTitle, MaxTitleChars));
            insert.Parameters.AddWithValue("$page", page);
            insert.Parameters.AddWithValue("$q", cleanQuestion);
            insert.Parameters.AddWithValue("$kp", Clip(keyPoint.Trim(), MaxKeyPointChars));
            insert.Parameters.AddWithValue("$kind", keyPointKind);
            insert.Parameters.AddWithValue("$ex", Clip(excerpt ?? string.Empty, MaxExcerptChars));
            insert.Parameters.AddWithValue("$a", cleanAnswer);
            insert.Parameters.AddWithValue("$at", Stamp(at));
            insert.Parameters.AddWithValue("$ref", $"reader:{path}#p{page}");
            id = Convert.ToInt64(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        // the sheet and the knowledge base change together or not at all (R10)
        ReviewItemRecord added;
        using (var read = conn.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = $"{SelectReview} WHERE id = $id;";
            read.Parameters.AddWithValue("$id", id);
            added = ReadReview(read).First();
        }

        _knowledge?.MirrorReviewItem(conn, tx, added);
        tx.Commit();
        return added;
    }

    /// <summary>The user rewrote the key point: it is theirs from now on.</summary>
    public bool ReviewUpdateKeyPoint(long id, string keyPoint)
    {
        if (string.IsNullOrWhiteSpace(keyPoint)) throw new ArgumentException("a review item needs a key point", nameof(keyPoint));

        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE review_items SET key_point = $kp, key_point_kind = $kind WHERE id = $id;";
        cmd.Parameters.AddWithValue("$kp", Clip(keyPoint.Trim(), MaxKeyPointChars));
        cmd.Parameters.AddWithValue("$kind", KeyPointKinds.User);
        cmd.Parameters.AddWithValue("$id", id);
        if (cmd.ExecuteNonQuery() == 0) return false;
        if (_knowledge is not null)
        {
            using var read = conn.CreateCommand();
            read.Transaction = tx;
            read.CommandText = $"{SelectReview} WHERE id = $id;";
            read.Parameters.AddWithValue("$id", id);
            _knowledge.MirrorReviewItem(conn, tx, ReadReview(read).First());
        }

        tx.Commit();
        return true;
    }

    /// <summary>
    /// Design 46, 2-3 R4: the material at <paramref name="path"/> was imported again with these pages. A point whose excerpt
    /// the new version still has on its page keeps its page (a "not found" mark from an earlier version goes); one found on
    /// another page moves to the nearest such page and keeps the page it was on; one not found is marked, never removed. A
    /// point without an excerpt is left as it is. One transaction; the knowledge base's copy of a moved point follows (R10).
    /// Returns how many points moved and how many the new version does not have.
    /// </summary>
    public (int Moved, int NotFound) ReviewFollowNewVersion(string path, IReadOnlyList<string> pages)
    {
        RequirePath(path);
        var texts = pages.Select(ReaderEvidence.Normalize).ToList();
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        List<ReviewItemRecord> items;
        using (var find = conn.CreateCommand())
        {
            find.Transaction = tx;
            find.CommandText = $"{SelectReview} WHERE path = $p COLLATE NOCASE;";
            find.Parameters.AddWithValue("$p", System.IO.Path.GetFullPath(path));
            items = ReadReview(find).ToList();
        }

        var moved = 0;
        var missing = 0;
        foreach (var item in items)
        {
            var excerpt = ReaderEvidence.Normalize(item.Excerpt);
            if (excerpt.Length == 0) continue;
            bool On(int page) => page >= 1 && page <= texts.Count && texts[page - 1].Contains(excerpt, StringComparison.Ordinal);

            using var update = conn.CreateCommand();
            update.Transaction = tx;
            update.Parameters.AddWithValue("$id", item.Id);
            if (On(item.Page))
            {
                if (!item.NotFound) continue;
                update.CommandText = "UPDATE review_items SET not_found = 0 WHERE id = $id;";
                update.ExecuteNonQuery();
                continue;
            }

            var found = Enumerable.Range(1, texts.Count).Where(On).OrderBy(p => Math.Abs(p - item.Page)).ThenBy(p => p).ToList();
            if (found.Count == 0)
            {
                missing++;
                if (item.NotFound) continue;
                update.CommandText = "UPDATE review_items SET not_found = 1 WHERE id = $id;";
                update.ExecuteNonQuery();
                continue;
            }

            moved++;
            var page = found[0];
            update.CommandText = "UPDATE review_items SET page = $page, was_page = $was, not_found = 0, source_ref = $ref WHERE id = $id;";
            update.Parameters.AddWithValue("$page", page);
            update.Parameters.AddWithValue("$was", item.Page);
            update.Parameters.AddWithValue("$ref", $"reader:{item.Path}#p{page}");
            update.ExecuteNonQuery();
            _knowledge?.MirrorReviewItem(conn, tx, item with { Page = page, WasPage = item.Page, NotFound = false });
        }

        tx.Commit();
        return (moved, missing);
    }

    public bool ReviewRemove(long id)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM review_items WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        var removed = cmd.ExecuteNonQuery() > 0;
        _knowledge?.RemoveReviewItem(conn, tx, id);
        tx.Commit();
        return removed;
    }

    // ---------- helpers ----------

    private const string SelectReview = """
        SELECT id, path, doc_title, page, question, key_point, key_point_kind, excerpt, answer, created_at, was_page, not_found
        FROM review_items
        """;

    private static IReadOnlyList<ReviewItemRecord> ReadReview(SqliteCommand cmd)
    {
        var list = new List<ReviewItemRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ReviewItemRecord(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetInt32(3), reader.GetString(4), reader.GetString(5), reader.GetString(6),
                reader.GetString(7), reader.GetString(8), ParseTime(reader.GetString(9)),
                reader.IsDBNull(10) ? null : reader.GetInt32(10), reader.GetInt64(11) != 0));
        }

        return list;
    }

    private static void RequirePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("a document path is required", nameof(path));
    }

    /// <summary>UTC in round-trip form, so text order is time order.</summary>
    private static string Stamp(DateTimeOffset? at) =>
        (at ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseTime(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
