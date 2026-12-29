using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One answered question of a round.</summary>
/// <param name="Right">What the program found (R13). <see cref="Counts"/> and <see cref="CountsRight"/> are what the numbers use.</param>
/// <param name="OwnCall">Found wrong, and the student called it right (「算我对」).</param>
/// <param name="Bad">The student said the question itself is wrong (R14): it counts nowhere and its sentence is not asked again.</param>
public sealed record PracticeItem(long Id, long Round, int Page, string Kind, string Question, IReadOnlyList<string> Options, string Answer,
    string Quote, string Given, bool Right, bool OwnCall, bool Bad, int Seconds, string MadeBy)
{
    public bool Counts => !Bad;

    public bool CountsRight => !Bad && (Right || OwnCall);

    public bool StillWrong => !Bad && !Right && !OwnCall;
}

/// <param name="AfterReading">Design 47, 3-2 R5: a few questions right after an explanation (「考考我」). Kept with the page, not counted as a round.</param>
public sealed record PracticeRoundRecord(long Id, string Path, string Sha256, string Title, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    IReadOnlyList<PracticeItem> Items, bool AfterReading = false);

/// <summary>One round's numbers on one page (R15). <paramref name="Own"/>: how many of the right ones the student called right.</summary>
public sealed record PracticeScore(int Right, int Asked, int Own, int Seconds);

/// <summary>R15: one page and its rounds, oldest first. <paramref name="OldVersion"/>: practised when the file was another version.</summary>
/// <param name="AfterReading">Every answer given right after an explanation of this page (3-2, R5), or null.</param>
public sealed record PracticePageLine(int Page, bool OldVersion, IReadOnlyList<PracticeScore> Rounds, PracticeScore? AfterReading = null);

/// <summary>
/// Design 47, 3-1: the practice rounds in the main database. The student's own activity, like the reading record: written as they answer,
/// so a round stopped half-way, or a program closed in the middle, keeps what was answered. Removed with the document
/// (<see cref="SqliteStudyLog.Forget"/>).
/// </summary>
public sealed class PracticeStore
{
    /// <summary>R12: a question left open counts at most this long.</summary>
    public const int MaxSeconds = 300;

    private readonly string _connectionString;

    public PracticeStore(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = System.IO.Path.GetFullPath(dbPath) }.ToString();
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
        SqliteSchema.Step25Practice(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    /// <summary>
    /// Keeps one answered question; the first one of a round makes the round (<paramref name="round"/> null), so a round without an answer
    /// leaves nothing. Both in one transaction.
    /// </summary>
    public PracticeItem Add(long? round, string path, string sha256, string title, PracticeQuestion question, string given, bool right, int seconds,
        DateTimeOffset? at = null, bool afterReading = false)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("a practice round needs a file", nameof(path));
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        var id = round ?? Insert(conn, tx, """
            INSERT INTO practice_rounds(path, sha256, title, kind, started_at) VALUES ($path, $sha, $title, $kind, $at);
            SELECT last_insert_rowid();
            """, ("$path", path), ("$sha", sha256), ("$title", title), ("$kind", afterReading ? "reading" : "round"),
            ("$at", (at ?? DateTimeOffset.Now).ToString("O", CultureInfo.InvariantCulture)));
        var kept = Math.Clamp(seconds, 0, MaxSeconds);
        var item = Insert(conn, tx, """
            INSERT INTO practice_items(round_id, page, kind, question, options, answer, quote, given, result, seconds, made_by)
            VALUES ($round, $page, $kind, $question, $options, $answer, $quote, $given, $result, $seconds, $by);
            SELECT last_insert_rowid();
            """, ("$round", id), ("$page", question.Page), ("$kind", question.Kind), ("$question", question.Question),
            ("$options", JsonSerializer.Serialize(question.Options)), ("$answer", question.Answer), ("$quote", question.Quote),
            ("$given", given), ("$result", right ? "right" : "wrong"), ("$seconds", kept), ("$by", question.MadeBy));
        tx.Commit();
        return new PracticeItem(item, id, question.Page, question.Kind, question.Question, question.Options, question.Answer, question.Quote,
            given, right, false, false, kept, question.MadeBy);
    }

    private static long Insert(SqliteConnection conn, SqliteTransaction tx, string sql, params (string Name, object Value)[] values)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>「算我对」, or taken back. Only an answer the program found wrong has it.</summary>
    public bool SetOwnCall(long item, bool own) =>
        Change("UPDATE practice_items SET own_call = $v WHERE id = $id AND result = 'wrong';", item, own ? 1 : 0);

    /// <summary>「题目有错」, or taken back (R14).</summary>
    public bool SetBad(long item, bool bad) => Change("UPDATE practice_items SET bad = $v WHERE id = $id;", item, bad ? 1 : 0);

    /// <summary>The round ended: all its questions answered, or the student stopped.</summary>
    public bool Finish(long round, DateTimeOffset? at = null) =>
        Change("UPDATE practice_rounds SET finished_at = $v WHERE id = $id;", round, (at ?? DateTimeOffset.Now).ToString("O", CultureInfo.InvariantCulture));

    private bool Change(string sql, long id, object value)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$v", value);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>A file's rounds with their questions, oldest first: by its path, and by its content when it was moved or renamed.</summary>
    public IReadOnlyList<PracticeRoundRecord> Rounds(string path, string? sha256 = null)
    {
        using var conn = Open();
        var items = new Dictionary<long, List<PracticeItem>>();
        const string which = "SELECT id FROM practice_rounds WHERE path = $path OR ($sha <> '' AND sha256 = $sha)";
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"""
                SELECT id, round_id, page, kind, question, options, answer, quote, given, result, own_call, bad, seconds, made_by
                FROM practice_items WHERE round_id IN ({which}) ORDER BY id;
                """;
            cmd.Parameters.AddWithValue("$path", path);
            cmd.Parameters.AddWithValue("$sha", sha256 ?? string.Empty);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var item = new PracticeItem(r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), r.GetString(3), r.GetString(4),
                    JsonSerializer.Deserialize<List<string>>(r.GetString(5)) ?? [], r.GetString(6), r.GetString(7), r.GetString(8),
                    r.GetString(9) == "right", r.GetInt32(10) != 0, r.GetInt32(11) != 0, r.GetInt32(12), r.GetString(13));
                if (!items.TryGetValue(item.Round, out var list)) items[item.Round] = list = [];
                list.Add(item);
            }
        }

        var rounds = new List<PracticeRoundRecord>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"SELECT id, path, sha256, title, started_at, finished_at, kind FROM practice_rounds WHERE id IN ({which}) ORDER BY id;";
            cmd.Parameters.AddWithValue("$path", path);
            cmd.Parameters.AddWithValue("$sha", sha256 ?? string.Empty);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                rounds.Add(new PracticeRoundRecord(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), Time(r.GetString(4)),
                    r.IsDBNull(5) ? null : Time(r.GetString(5)), items.GetValueOrDefault(r.GetInt64(0)) ?? [], r.GetString(6) == "reading"));
        }

        return rounds;

        static DateTimeOffset Time(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    /// <summary>The document is removed from the study page: its rounds go in the same transaction.</summary>
    internal static void Forget(SqliteConnection conn, SqliteTransaction tx, string path)
    {
        using (var there = conn.CreateCommand())
        {
            there.Transaction = tx;
            there.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'practice_rounds';";
            if (Convert.ToInt64(there.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return;
        }

        foreach (var sql in new[]
                 {
                     "DELETE FROM practice_items WHERE round_id IN (SELECT id FROM practice_rounds WHERE path = $path);",
                     "DELETE FROM practice_rounds WHERE path = $path;",
                 })
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$path", path);
            cmd.ExecuteNonQuery();
        }
    }
}
