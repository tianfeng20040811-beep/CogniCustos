using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>How the student last answered a card in the covered test (design 47, 3-3 R6).</summary>
public static class CardStates
{
    public const string New = "new", Known = "known", Again = "again";

    public static bool IsKnown(string? state) => state is New or Known or Again;
}

/// <summary>A stored quick card. <paramref name="PairOf"/>: the second word of a comparison, with its own page and sentence.</summary>
/// <param name="MadeBy">"program" or the model's id; <paramref name="Edited"/> replaces it on the card (R7).</param>
public sealed record StudyCard(long Id, string Path, string Sha256, string Title, int Page, string Term, string Line, string Quote, string Hint,
    string? PairOf, int PairPage, string PairQuote, string State, bool Edited, string MadeBy, DateTimeOffset CreatedAt)
{
    public CardWord Word => new(Term, Page, Quote, PairOf, PairPage, PairQuote);
}

/// <summary>Design 47, 3-3 R8: the quick cards in the main database. Removed with the document (<see cref="SqliteStudyLog.Forget"/>).</summary>
public sealed class CardStore
{
    private readonly string _connectionString;

    public CardStore(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = System.IO.Path.GetFullPath(dbPath) }.ToString();
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
        SqliteSchema.Step26Cards(conn);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    /// <summary>Keeps a card. The document has one of that word already (or that pair, either way round): the old one stays, and null comes back.</summary>
    public StudyCard? Add(string path, string sha256, string title, CardWord word, CardLine line, DateTimeOffset? at = null)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("a card needs a file", nameof(path));
        if (string.IsNullOrWhiteSpace(word.Quote)) throw new ArgumentException("a card needs a sentence of the material", nameof(word));
        if (List(path, sha256).Any(c => Same(c.Word, word))) return null;
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO cards(path, sha256, title, page, term, line, quote, hint, pair_of, pair_page, pair_quote, made_by, created_at)
            VALUES ($path, $sha, $title, $page, $term, $line, $quote, $hint, $pair, $pairPage, $pairQuote, $by, $at);
            SELECT last_insert_rowid();
            """;
        var time = at ?? DateTimeOffset.Now;
        foreach (var (name, value) in new (string, object?)[]
                 {
                     ("$path", path), ("$sha", sha256), ("$title", title), ("$page", word.Page), ("$term", word.Term), ("$line", line.Line), ("$quote", word.Quote),
                     ("$hint", line.Hint), ("$pair", word.Other), ("$pairPage", word.OtherPage), ("$pairQuote", word.OtherQuote), ("$by", line.MadeBy),
                     ("$at", time.ToString("O", CultureInfo.InvariantCulture)),
                 })
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var id = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        return new StudyCard(id, path, sha256, title, word.Page, word.Term, line.Line, word.Quote, line.Hint, word.Other, word.OtherPage, word.OtherQuote,
            CardStates.New, false, line.MadeBy, time);
    }

    public static bool Same(CardWord a, CardWord b) => a.Other is null && b.Other is null
        ? DefinitionSentences.Form(a.Term) == DefinitionSentences.Form(b.Term) : CardMaker.SamePair(a, b);

    /// <summary>A file's cards in page order: by its path, and by its content when it was moved or renamed.</summary>
    public IReadOnlyList<StudyCard> List(string path, string? sha256 = null) =>
        Read("WHERE path = $path OR ($sha <> '' AND sha256 = $sha) ORDER BY page, id", ("$path", path), ("$sha", sha256 ?? string.Empty));

    /// <summary>Every card, one document after the other, for the export.</summary>
    public IReadOnlyList<StudyCard> All() => Read("ORDER BY path, page, id");

    private List<StudyCard> Read(string rest, params (string Name, object Value)[] values)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, path, sha256, title, page, term, line, quote, hint, pair_of, pair_page, pair_quote, state, edited, made_by, created_at FROM cards " + rest + ";";
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
        var list = new List<StudyCard>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new StudyCard(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetString(5), r.GetString(6), r.GetString(7),
                r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9), r.GetInt32(10), r.GetString(11), r.GetString(12), r.GetInt32(13) != 0, r.GetString(14),
                DateTimeOffset.Parse(r.GetString(15), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)));
        return list;
    }

    /// <summary>R6: 「会了」 or 「再看」.</summary>
    public bool SetState(long id, string state)
    {
        if (!CardStates.IsKnown(state)) throw new ArgumentOutOfRangeException(nameof(state));
        return Change("UPDATE cards SET state = $a WHERE id = $id;", id, ("$a", state));
    }

    /// <summary>R7: the student's own words; the sentence and its page stay the material's.</summary>
    public bool Edit(long id, string line, string hint) =>
        Change("UPDATE cards SET line = $a, hint = $b, edited = 1 WHERE id = $id;", id, ("$a", line.Trim()), ("$b", hint.Trim()));

    public bool Delete(long id) => Change("DELETE FROM cards WHERE id = $id;", id);

    private bool Change(string sql, long id, params (string Name, object Value)[] values)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", id);
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>The document is removed from the study page: its cards go in the same transaction.</summary>
    internal static void Forget(SqliteConnection conn, SqliteTransaction tx, string path)
    {
        using var there = conn.CreateCommand();
        there.Transaction = tx;
        there.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'cards';";
        if (Convert.ToInt64(there.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return;
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM cards WHERE path = $path;";
        cmd.Parameters.AddWithValue("$path", path);
        cmd.ExecuteNonQuery();
    }
}
