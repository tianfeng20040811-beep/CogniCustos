using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Design 50, C1: clearing the text of mail and web pages takes the assistant's answers that came from that text too.</summary>
public sealed partial class SandboxStore
{
    /// <summary>
    /// What a record's 「查到的内容」 names when its answer was made from text that was read: the design's four, and the list of the same
    /// texts. The line is the name alone or "name: numbers" (<c>RawIds</c>).
    /// </summary>
    private static readonly string[] ReadSources = ["raw.search", "raw.list", "proposal.list", PortalTools.StatusName, "mail.ledger", "mail.files"];

    private const string AnswerClearedZh = "（已随原文一起清除）";
    private const string AnswerClearedEn = "(Cleared together with the text it came from)";

    /// <summary>Titles and quoted lines shorter than this are not looked for: "Quiz" is in too many answers.</summary>
    private const int ReadWordsLeast = 6;

    /// <summary>A record looked at text that was read (its answer may repeat it).</summary>
    public static bool FromReadText(IEnumerable<string> retrieved) =>
        retrieved.Any(line => ReadSources.Any(name => line.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                      || line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)));

    /// <summary>What stands in the place of a cleared answer, in the interface's language of now.</summary>
    public static string AnswerCleared => PromptLanguage.L(AnswerClearedZh, AnswerClearedEn);

    /// <summary>A cleared answer in the interface's language, whichever language it was cleared in; any other answer as it is.</summary>
    public static string AnswerShown(string answer) =>
        answer is AnswerClearedZh or AnswerClearedEn ? PromptLanguage.L(AnswerClearedZh, AnswerClearedEn) : answer;

    /// <summary>
    /// The titles and quoted lines of the cleared texts as they are looked for: spaces made one, the reply marks before a title gone,
    /// those under <see cref="ReadWordsLeast"/> characters left out.
    /// </summary>
    public static IReadOnlyList<string> ReadWords(IEnumerable<string?> titlesAndLines) =>
        titlesAndLines.Select(t => ReplyMarks.Replace(OneLine(t), string.Empty)).Where(t => t.Length >= ReadWordsLeast)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>One of <paramref name="words"/> stands in the text, not inside a longer Latin word or number.</summary>
    public static bool Repeats(string? text, IReadOnlyList<string> words)
    {
        if (words.Count == 0 || string.IsNullOrWhiteSpace(text)) return false;
        var line = OneLine(text);
        foreach (var word in words)
        {
            for (var at = line.IndexOf(word, StringComparison.OrdinalIgnoreCase); at >= 0;
                 at = line.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
            {
                var end = at + word.Length;
                if ((at == 0 || !Joined(line[at - 1], word[0])) && (end == line.Length || !Joined(word[^1], line[end]))) return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The answers of requests that looked at text that was read become 「（已随原文一起清除）」; so do the answers and proposal titles of any
    /// request that repeat one of <paramref name="words"/> (records from before the names were kept). The questions stay: they are the
    /// student's own words. Work-log lines that repeat one go the same way, except "user: …", and THOUGHTS.md is written again. On a
    /// secure_delete connection. Returns how many answers were cleared.
    /// </summary>
    public int ClearReadAnswers(IReadOnlyList<string> words)
    {
        if (_connectionString is null) return 0;
        _gate.Wait();
        try
        {
            using var conn = Open();
            Exec(conn, "PRAGMA secure_delete = ON;");
            var rows = new List<(int Id, string Kind, string Text, string Group)>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, kind, text, source_ref FROM sandbox_entries WHERE section = $s AND kind IN ('retrieved', 'plan', 'answer');";
                cmd.Parameters.AddWithValue("$s", RequestSection);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    rows.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? string.Empty : reader.GetString(3)));
            }

            var named = rows.Where(r => r.Kind == "retrieved" && FromReadText([r.Text])).Select(r => r.Group).ToHashSet(StringComparer.Ordinal);
            var gone = rows.Where(r => r.Kind != "retrieved" && r.Text is not (AnswerClearedZh or AnswerClearedEn)
                                       && ((r.Kind == "answer" && named.Contains(r.Group)) || Repeats(r.Text, words))).ToList();

            var thoughts = new List<int>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT id, text FROM sandbox_entries WHERE section = 'thoughts';";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    if (!reader.GetString(1).StartsWith("user: ", StringComparison.Ordinal) && Repeats(reader.GetString(1), words)) thoughts.Add(reader.GetInt32(0));
            }

            using (var tx = conn.BeginTransaction())
            {
                foreach (var id in gone.Select(r => r.Id).Concat(thoughts))
                {
                    using var cmd = conn.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = "UPDATE sandbox_entries SET text = $t WHERE id = $id;";
                    cmd.Parameters.AddWithValue("$t", PromptLanguage.L(AnswerClearedZh, AnswerClearedEn));
                    cmd.Parameters.AddWithValue("$id", id);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
            }

            RewriteThoughts(conn);
            return gone.Count(r => r.Kind == "answer");
        }
        finally { _gate.Release(); }
    }

    private static readonly System.Text.RegularExpressions.Regex ReplyMarks = new(@"^(?:(?:re|fw|fwd|回复|答复|转发)\s*[:：]\s*)+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static string OneLine(string? text) => System.Text.RegularExpressions.Regex.Replace(text ?? string.Empty, @"\s+", " ").Trim();

    /// <summary>Two Latin letters or digits side by side are one word: "Quiz 2" is not in "Quiz 20".</summary>
    private static bool Joined(char a, char b) => char.IsAsciiLetterOrDigit(a) && char.IsAsciiLetterOrDigit(b);
}
