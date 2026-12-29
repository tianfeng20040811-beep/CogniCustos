using System.Text.RegularExpressions;
using CogniCustos.Contracts;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>One stored term of a textbook (design 46, 2-4 R6). <paramref name="Meaning"/> is the book's own words, or for an index the page numbers it
/// prints; <paramref name="Said"/> is what a model made of it in the student's language, once, on a click.</summary>
public sealed record StoredTerm(long Id, long DocumentId, string Book, string? Path, string Word, string Meaning, int Page, BookTermSource Source, TermSaid? Said = null)
{
    /// <summary>The course the book belongs to, by its name or folder; null when neither says.</summary>
    public string? Course => KnowledgeFiles.CourseOf(Book, Path);
}

/// <summary>A term's translation. <paramref name="Model"/>: who wrote it.</summary>
public sealed record TermSaid(string Word, string Meaning, string Language, string Model);

/// <summary>Design 46, 2-4: the terms of the student's textbooks. Taken by fixed rules when a book is stored, gone with the book.</summary>
public sealed partial class SqliteKnowledgeBase
{
    /// <summary>R7: at most this many terms go along with a paragraph.</summary>
    public const int MaxTermsForParagraph = 5;

    private const string TermColumns = "t.id, t.doc_id, d.name, d.path, t.word, t.meaning, t.page, t.source, t.said_word, t.said_meaning, t.said_lang, t.said_model";

    private static void StoreTerms(SqliteConnection conn, SqliteTransaction tx, long documentId, IReadOnlyList<BookTerm> terms)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO terms(doc_id, word, form, brief, meaning, page, source) VALUES ($d, $w, $f, $b, $m, $p, $s);";
        foreach (var name in new[] { "$d", "$w", "$f", "$b", "$m", "$p", "$s" }) cmd.Parameters.Add(new SqliteParameter(name, null));
        foreach (var t in terms)
        {
            object[] row = [documentId, t.Word, t.Keys[0], t.Keys.Count > 1 ? t.Keys[1] : string.Empty, t.Meaning, t.Page, (int)t.Source];
            for (var i = 0; i < row.Length; i++) cmd.Parameters[i].Value = row[i];
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>How many words a book gave, index aside: what the student is told after the import.</summary>
    public int TermCount(long documentId)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT count(DISTINCT form) FROM terms WHERE doc_id = $d AND source <> 2;";
            cmd.Parameters.AddWithValue("$d", documentId);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    /// <summary>
    /// R7 and R8: what the student's textbooks say about a selected word or phrase, every book's; the book of the open file's course first, then a
    /// glossary before a sentence; a book's index only when the book says nothing else about it. Empty when no book has it.
    /// </summary>
    public IReadOnlyList<StoredTerm> TermsFor(string? selection, string? course = null)
    {
        // a term that runs over the end of a line is boxed with the break in it
        var text = Breaks().Replace((selection ?? string.Empty).Trim(), m => m.Groups["zh"].Success ? string.Empty : " ");
        if (text.Length is 0 or > 80 || TextbookTerms.KeysOf(text) is not { Count: > 0 } keys) return [];
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            var names = keys.Select((_, i) => "$k" + i).ToList();
            var list = string.Join(", ", names);
            cmd.CommandText = $"SELECT {TermColumns} FROM terms t JOIN kb_documents d ON d.id = t.doc_id WHERE t.form IN ({list}) OR t.brief IN ({list}) OR t.said_form IN ({list}) ORDER BY t.source, t.page, t.id;";
            for (var i = 0; i < keys.Count; i++) cmd.Parameters.AddWithValue(names[i], keys[i]);
            // "it" is no "IT": a short form of two or three letters that is also a plain word is asked for in capitals
            var found = Terms(cmd).Where(t => !PlainWord(text) || t.Word.Contains(text, StringComparison.Ordinal)).ToList();
            var explained = found.Where(t => t.Source != BookTermSource.Index).Select(t => t.DocumentId).ToHashSet();
            return ByCourse(found.Where(t => t.Source != BookTermSource.Index || !explained.Contains(t.DocumentId)), course);
        }
    }

    /// <summary>One term by its number; null when its book is gone.</summary>
    public StoredTerm? Term(long id)
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {TermColumns} FROM terms t JOIN kb_documents d ON d.id = t.doc_id WHERE t.id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            return Terms(cmd).FirstOrDefault();
        }
    }

    /// <summary>
    /// R7: the terms a paragraph uses, for the model that translates it: at most five, longer ones first (a longer term is the more particular one, and
    /// what stands inside it is not listed again). A word that is only in an index has no meaning to give. <paramref name="cloud"/>: a cloud model is
    /// asked, so books kept for this computer are left out.
    /// </summary>
    public IReadOnlyList<StoredTerm> TermsIn(string? paragraph, string? course = null, bool cloud = false)
    {
        var text = paragraph ?? string.Empty;
        if (text.Trim().Length == 0) return [];
        List<StoredTerm> all;
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {TermColumns} FROM terms t JOIN kb_documents d ON d.id = t.doc_id WHERE t.source <> 2" + (cloud ? " AND d.cloud <> 0" : string.Empty) + " ORDER BY t.source, t.page, t.id;";
            all = Terms(cmd);
        }

        if (all.Count == 0) return [];
        var words = " " + TextbookTerms.FormOf(text) + " ";
        var found = new List<(StoredTerm Term, string Key)>();
        foreach (var t in ByCourse(all, course))
        {
            var key = TextbookTerms.KeysOf(t.Word).FirstOrDefault(k => Uses(text, words, t.Word, k));
            if (key is not null && found.All(f => f.Key != key)) found.Add((t, key));
        }

        var kept = new List<(StoredTerm Term, string Key)>();
        foreach (var f in found.OrderByDescending(f => f.Key.Length))
            if (kept.Count < MaxTermsForParagraph && kept.All(k => !(" " + k.Key + " ").Contains(f.Key.Any(SearchTerms.IsCjk) ? f.Key : " " + f.Key + " ", StringComparison.Ordinal))) kept.Add(f);
        return kept.Select(k => k.Term).ToList();
    }

    private static bool Uses(string text, string words, string word, string key)
    {
        if (key.Any(SearchTerms.IsCjk)) return key.Length > 1 && words.Contains(key, StringComparison.Ordinal);
        if (key.Length < 2 || SearchTerms.IsStop(key) && !Capitals(text, key)) return false;
        // a short form ("API", "IT") is meant only where it stands in capitals
        if (!key.Contains(' ') && Regex.IsMatch(word, $@"(?<![A-Za-z]){Regex.Escape(key)}s?(?![A-Za-z])", RegexOptions.IgnoreCase) && Capitals(word, key)) return Capitals(text, key);
        return words.Contains(" " + key + " ", StringComparison.Ordinal);
    }

    private static bool Capitals(string text, string key) => Regex.IsMatch(text, $"(?<![A-Za-z]){Regex.Escape(key.ToUpperInvariant())}s?(?![A-Za-z])");

    [GeneratedRegex(@"(?<=(?<zh>[\u4E00-\u9FFF]))\s+(?=[\u4E00-\u9FFF])|\s+")]
    private static partial Regex Breaks();

    private static bool PlainWord(string text) => text.Length <= 4 && text.All(char.IsAsciiLetterLower) && SearchTerms.IsStop(text);

    private static IReadOnlyList<StoredTerm> ByCourse(IEnumerable<StoredTerm> terms, string? course) =>
        course is null ? terms.ToList() : terms.OrderBy(t => string.Equals(t.Course, course, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();

    /// <summary>Rule 2: a definition put into the student's language on a click, kept so that the next look needs no model.</summary>
    public bool SetTermSaid(long termId, TermSaid said)
    {
        if (said.Word.Trim().Length == 0 || said.Meaning.Trim().Length == 0) return false;
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE terms SET said_word = $w, said_form = $f, said_meaning = $m, said_lang = $l, said_model = $o WHERE id = $id; SELECT changes();";
            cmd.Parameters.AddWithValue("$w", said.Word.Trim());
            cmd.Parameters.AddWithValue("$f", TextbookTerms.FormOf(said.Word));
            cmd.Parameters.AddWithValue("$m", said.Meaning.Trim());
            cmd.Parameters.AddWithValue("$l", said.Language);
            cmd.Parameters.AddWithValue("$o", said.Model);
            cmd.Parameters.AddWithValue("$id", termId);
            return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
        }
    }

    /// <summary>R7: terms with a translation, as pairs for the study glossary: the book's word and the word said for it.</summary>
    public IReadOnlyList<(string Word, string Said)> SaidTerms()
    {
        lock (_sync)
        {
            using var conn = Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT DISTINCT word, said_word FROM terms WHERE said_word IS NOT NULL ORDER BY word;";
            var pairs = new List<(string, string)>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) pairs.Add((reader.GetString(0), reader.GetString(1)));
            return pairs;
        }
    }

    private static List<StoredTerm> Terms(SqliteCommand cmd)
    {
        var list = new List<StoredTerm>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(new StoredTerm(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetInt32(6), (BookTermSource)reader.GetInt32(7),
                reader.IsDBNull(8) ? null : new TermSaid(reader.GetString(8), reader.GetString(9), reader.GetString(10), reader.GetString(11))));
        return list;
    }
}
