using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Design 32, 5: 保存对话, on unless the student turned it off; an older settings file without the key reads as on.</summary>
public sealed partial record AppSettings
{
    public bool SaveConversations { get; init; } = true;
}

/// <summary>One saved conversation as the history lists it.</summary>
public sealed record ConversationInfo(long Id, string Title, bool TitledByStudent, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int Messages, int Starred, int Noted);

/// <summary>One saved message. <paramref name="IsUser"/>: the student's own words; otherwise the assistant's answer.</summary>
public sealed record ConversationMessage(long Id, long ConversationId, int Seq, bool IsUser, string Text, ConversationExtra? Extra,
    DateTimeOffset At, bool Starred, string? Note);

/// <summary>A run of messages, oldest first, and how many of the conversation come before them.</summary>
public sealed record ConversationPage(IReadOnlyList<ConversationMessage> Messages, int Earlier);

/// <summary>A starred answer with the conversation it is in.</summary>
public sealed record StarredReply(long ConversationId, long MessageId, string Text, string Title, DateTimeOffset At);

public sealed record ConversationTotals(int Conversations, int Messages, int Starred, int Noted);

/// <summary>What one turn is saved as: the student's message or the assistant's answer.</summary>
public sealed record ConversationEntry(string Text, ConversationExtra Extra, DateTimeOffset At);

/// <summary>Where a turn was saved.</summary>
public sealed record ConversationSaved(long ConversationId, long QuestionId, long AnswerId);

/// <summary>A picture sent with a message: its file name and the text read from it, never the picture (R6).</summary>
public sealed record ConversationPicture(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("text")] string? Text = null,
    [property: JsonPropertyName("cut"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Cut = false);

/// <summary>
/// R10: the turn as the model's background keeps it. <paramref name="Question"/> and <paramref name="Answer"/> only where they differ
/// from the two saved texts; a missing flag is read as true, so such a turn never goes to a cloud model.
/// </summary>
public sealed record ConversationTurn(
    [property: JsonPropertyName("q")] string? Question,
    [property: JsonPropertyName("a")] string? Answer,
    [property: JsonPropertyName("private")] bool? Private,
    [property: JsonPropertyName("unsent")] bool? Unsent);

/// <summary>What is saved beside a message's text (the <c>extra</c> column, JSON).</summary>
public sealed record ConversationExtra
{
    [JsonPropertyName("v")] public int Version { get; init; } = 1;

    /// <summary>"none": the turn ended without an answer (R4); "cleared": the answer went with the mail text it was made from (R36).</summary>
    [JsonPropertyName("state")] public string? State { get; init; }

    [JsonPropertyName("cut"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Cut { get; init; }
    [JsonPropertyName("picture")] public ConversationPicture? Picture { get; init; }

    /// <summary>The model that answered, or "program".</summary>
    [JsonPropertyName("served")] public string? Served { get; init; }

    [JsonPropertyName("fellBack"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool FellBack { get; init; }
    [JsonPropertyName("route")] public string? Route { get; init; }
    [JsonPropertyName("notes")] public IReadOnlyList<string>? Notes { get; init; }

    /// <summary>The notes name material that is not confirmed (mail titles among it): they go when the read text is cleared.</summary>
    [JsonPropertyName("names"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool NamesMaterial { get; init; }

    /// <summary>Design 31, R12: what the cards of this answer overlap, said under it.</summary>
    [JsonPropertyName("clash")] public string? Clash { get; init; }

    [JsonPropertyName("sources")] public IReadOnlyList<AnswerSource>? Sources { get; init; }

    /// <summary>The ids of the proposals this turn made; never what is in them.</summary>
    [JsonPropertyName("cards")] public IReadOnlyList<string>? Cards { get; init; }

    [JsonPropertyName("buttons")] public IReadOnlyList<string>? Buttons { get; init; }

    /// <summary>R35: the tools whose text of mail or the portal this answer was made from (<see cref="ReadTextCleanup.AnswerTools"/>).</summary>
    [JsonPropertyName("tools")] public IReadOnlyList<string>? Tools { get; init; }

    [JsonPropertyName("turn")] public ConversationTurn? Turn { get; init; }

    /// <summary>R7: at most this many characters; the sources go first, then the route, then the rest that only decorates.</summary>
    public const int MaxChars = 8000;

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // a file on this computer, never put into a page
    };

    public string ToJson()
    {
        var kept = this;
        var text = JsonSerializer.Serialize(kept, Json);
        foreach (var drop in new Func<ConversationExtra, ConversationExtra>[]
                 { e => e with { Sources = null }, e => e with { Route = null }, e => e with { Notes = null }, e => e with { Buttons = null } })
        {
            if (text.Length <= MaxChars) break;
            kept = drop(kept);
            text = JsonSerializer.Serialize(kept, Json);
        }

        return text;
    }

    /// <summary>Null for nothing or a damaged row; never throws.</summary>
    public static ConversationExtra? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<ConversationExtra>(json, Json); }
        catch (JsonException) { return null; }
    }
}

/// <summary>
/// Design 32, R1: the saved conversations with the assistant, the only class that reads or writes <c>conversations</c> and
/// <c>conversation_messages</c> (global search reads them too, R34). A log on this computer: no prompt, no tool and no knowledge base
/// reads it (R13).
/// </summary>
public sealed class ConversationStore
{
    /// <summary>R15: how many messages are loaded at a time.</summary>
    public const int PageSize = 200;
    public const int MaxText = 20_000;
    public const int MaxNote = 500;
    public const int MaxTitle = 60;
    public const int AutoTitle = 24;

    private readonly string _connectionString;

    public ConversationStore(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full, DefaultTimeout = 5 }.ToString();

        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
        SqliteSchema.EnsureConversations(conn);
    }

    // ---------- saving ----------

    /// <summary>
    /// R4: the question and the answer, two rows in one transaction. <paramref name="conversationId"/> null makes the conversation
    /// (R8). Null when that conversation is no longer there: a deleted one is not brought back.
    /// </summary>
    public ConversationSaved? Append(long? conversationId, ConversationEntry question, ConversationEntry answer)
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();
        long id;
        if (conversationId is { } known)
        {
            if (Run(conn, "UPDATE conversations SET updated_at = $at WHERE id = $id;", ("$at", Stamp(answer.At)), ("$id", known)) == 0) return null;
            id = known;
        }
        else
        {
            Run(conn, "INSERT INTO conversations(title, title_by, created_at, updated_at) VALUES ($t, 'program', $c, $u);",
                ("$t", TitleOf(question)), ("$c", Stamp(question.At)), ("$u", Stamp(answer.At)));
            id = LastId(conn);
        }

        var seq = Convert.ToInt32(Value(conn, "SELECT COALESCE(MAX(seq), 0) FROM conversation_messages WHERE conversation_id = $id;", ("$id", id)), CultureInfo.InvariantCulture);
        long Add(string role, ConversationEntry entry)
        {
            var text = Cut(entry.Text, MaxText);
            var extra = text.Length < entry.Text.Length ? entry.Extra with { Cut = true } : entry.Extra;
            Run(conn, "INSERT INTO conversation_messages(conversation_id, seq, role, text, extra, created_at) VALUES ($c, $s, $r, $t, $e, $at);",
                ("$c", id), ("$s", ++seq), ("$r", role), ("$t", text), ("$e", extra.ToJson()), ("$at", Stamp(entry.At)));
            return LastId(conn);
        }

        var saved = new ConversationSaved(id, Add("user", question), Add("assistant", answer));
        tx.Commit();
        return saved;
    }

    /// <summary>R8: the first words the student said, or the picture's name.</summary>
    public static string TitleOf(ConversationEntry question)
    {
        var said = OneLine(question.Text);
        if (said.Length == 0 && question.Extra.Picture is { } picture)
            said = PromptLanguage.L($"图片：{picture.Name}", $"Picture: {picture.Name}", $"Gambar: {picture.Name}");
        return Clip(said, AutoTitle);
    }

    // ---------- reading ----------

    /// <summary>The newest first (R18).</summary>
    public IReadOnlyList<ConversationInfo> List()
    {
        using var conn = Open();
        using var cmd = Command(conn, """
            SELECT c.id, c.title, c.title_by, c.created_at, c.updated_at, COUNT(m.id), COALESCE(SUM(m.starred), 0), COUNT(m.note)
            FROM conversations c LEFT JOIN conversation_messages m ON m.conversation_id = c.id
            GROUP BY c.id ORDER BY c.updated_at DESC, c.id DESC;
            """);
        using var r = cmd.ExecuteReader();
        var list = new List<ConversationInfo>();
        while (r.Read())
            list.Add(new ConversationInfo(r.GetInt64(0), r.GetString(1), r.GetString(2) == "student", Time(r.GetString(3)), Time(r.GetString(4)),
                r.GetInt32(5), r.GetInt32(6), r.GetInt32(7)));
        return list;
    }

    public bool Exists(long id)
    {
        using var conn = Open();
        return Value(conn, "SELECT 1 FROM conversations WHERE id = $id;", ("$id", id)) is not null;
    }

    public ConversationInfo? Get(long id) => List().FirstOrDefault(c => c.Id == id);

    /// <summary>R14: the conversation talked in last; null when none is saved.</summary>
    public long? Latest()
    {
        using var conn = Open();
        return Value(conn, "SELECT id FROM conversations ORDER BY updated_at DESC, id DESC LIMIT 1;") is long id ? id : null;
    }

    /// <summary>
    /// R15: the last <see cref="PageSize"/> messages, or those just before <paramref name="beforeId"/>. With <paramref name="reachId"/>
    /// as many more as it takes to have that message (a starred answer or a search result further back).
    /// </summary>
    public ConversationPage Messages(long conversationId, long? beforeId = null, long? reachId = null)
    {
        using var conn = Open();
        long SeqOf(long messageId, long otherwise) =>
            Value(conn, "SELECT seq FROM conversation_messages WHERE id = $m AND conversation_id = $c;", ("$m", messageId), ("$c", conversationId)) is long s ? s : otherwise;
        var before = beforeId is { } b ? SeqOf(b, 0) : long.MaxValue;
        var from = long.MaxValue;
        if (reachId is { } reach) from = SeqOf(reach, long.MaxValue);

        var list = new List<ConversationMessage>();
        using (var cmd = Command(conn, $"""
            SELECT id, conversation_id, seq, role, text, extra, created_at, starred, note FROM conversation_messages
            WHERE conversation_id = $c AND seq < $before ORDER BY seq DESC;
            """, ("$c", conversationId), ("$before", before)))
        using (var r = cmd.ExecuteReader())
            while ((list.Count < PageSize || list[^1].Seq > from || !list[^1].IsUser) && r.Read())
                list.Add(Row(r));
        list.Reverse();
        var earlier = list.Count == 0 ? 0
            : Convert.ToInt32(Value(conn, "SELECT COUNT(*) FROM conversation_messages WHERE conversation_id = $c AND seq < $s;", ("$c", conversationId), ("$s", list[0].Seq)), CultureInfo.InvariantCulture);
        return new ConversationPage(list, earlier);
    }

    /// <summary>
    /// R11: the last <paramref name="count"/> turns the model's background had, oldest first. A turn whose marks are missing is taken as
    /// private and not sent.
    /// </summary>
    public IReadOnlyList<(string Question, string Answer, bool Private, bool Unsent, bool FromRead)> Turns(long conversationId, int count)
    {
        using var conn = Open();
        using var cmd = Command(conn, """
            SELECT a.text, a.extra, q.text FROM conversation_messages a
            JOIN conversation_messages q ON q.conversation_id = a.conversation_id AND q.seq = a.seq - 1 AND q.role = 'user'
            WHERE a.conversation_id = $c AND a.role = 'assistant' ORDER BY a.seq DESC;
            """, ("$c", conversationId));
        using var r = cmd.ExecuteReader();
        var turns = new List<(string, string, bool, bool, bool)>();
        while (turns.Count < count && r.Read())
        {
            if (ConversationExtra.FromJson(r.IsDBNull(1) ? null : r.GetString(1)) is not { State: null, Turn: { } turn } extra) continue;
            var (question, answer) = ((turn.Question ?? r.GetString(2)).Trim(), (turn.Answer ?? r.GetString(0)).Trim());
            if (question.Length > 0 && answer.Length > 0) turns.Add((question, answer, turn.Private ?? true, turn.Unsent ?? true, ReadTextCleanup.RepeatsReadText(extra.Tools)));
        }

        turns.Reverse();
        return turns;
    }

    /// <summary>F15: this answer of the conversation was a model's, about the materials or in the chat; not the program's, nor the user guide's.</summary>
    public bool SaidByModel(long conversationId, string answer)
    {
        using var conn = Open();
        using var cmd = Command(conn, "SELECT extra FROM conversation_messages WHERE conversation_id = $c AND role = 'assistant' AND trim(text, char(9, 10, 13, 32)) = $t ORDER BY seq DESC LIMIT 1;",
            ("$c", conversationId), ("$t", answer.Trim()));
        return ConversationExtra.FromJson(cmd.ExecuteScalar() as string) is { Served: not (null or "program") } extra && RouteTrace.FromJson(extra.Route)?.Kind is "chat" or "materials" or "other";
    }

    /// <summary>R27: every starred answer, the newest first.</summary>
    public IReadOnlyList<StarredReply> Starred()
    {
        using var conn = Open();
        using var cmd = Command(conn, """
            SELECT m.conversation_id, m.id, m.text, c.title, m.created_at FROM conversation_messages m
            JOIN conversations c ON c.id = m.conversation_id WHERE m.starred = 1 ORDER BY m.created_at DESC, m.id DESC;
            """);
        using var r = cmd.ExecuteReader();
        var list = new List<StarredReply>();
        while (r.Read()) list.Add(new StarredReply(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), Time(r.GetString(4))));
        return list;
    }

    public ConversationTotals Totals()
    {
        using var conn = Open();
        using var cmd = Command(conn, """
            SELECT (SELECT COUNT(*) FROM conversations), COUNT(*), COALESCE(SUM(starred), 0), COUNT(note) FROM conversation_messages;
            """);
        using var r = cmd.ExecuteReader();
        return r.Read() ? new ConversationTotals(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)) : new ConversationTotals(0, 0, 0, 0);
    }

    // ---------- what the student changes ----------

    /// <summary>R20: the student's own title, on one line; an empty one is not saved. The order in the history does not change.</summary>
    public bool Rename(long id, string title)
    {
        var text = Cut(OneLine(title), MaxTitle).Trim();
        if (text.Length == 0) return false;
        using var conn = Open();
        return Run(conn, "UPDATE conversations SET title = $t, title_by = 'student' WHERE id = $id;", ("$t", text), ("$id", id)) == 1;
    }

    /// <summary>R26: only an answer has a star.</summary>
    public bool SetStar(long messageId, bool on)
    {
        using var conn = Open();
        return Run(conn, "UPDATE conversation_messages SET starred = $s WHERE id = $id AND role = 'assistant';", ("$s", on ? 1 : 0), ("$id", messageId)) == 1;
    }

    /// <summary>R28: the student's note on an answer; empty takes it away; longer than <see cref="MaxNote"/> is refused.</summary>
    public bool SetNote(long messageId, string? note, DateTimeOffset now)
    {
        var text = note?.Replace("\r\n", "\n").Trim();
        if (text is { Length: > MaxNote }) return false;
        using var conn = Open(secure: true);
        return string.IsNullOrEmpty(text)
            ? Run(conn, "UPDATE conversation_messages SET note = NULL, note_at = NULL WHERE id = $id AND role = 'assistant';", ("$id", messageId)) == 1
            : Run(conn, "UPDATE conversation_messages SET note = $n, note_at = $at WHERE id = $id AND role = 'assistant';",
                ("$n", text), ("$at", Stamp(now)), ("$id", messageId)) == 1;
    }

    /// <summary>R21: one conversation with all its messages, in one transaction; the text is overwritten in the file.</summary>
    public bool Delete(long id)
    {
        using var conn = Open(secure: true);
        using var tx = conn.BeginTransaction();
        Run(conn, "DELETE FROM conversation_messages WHERE conversation_id = $id;", ("$id", id));
        var gone = Run(conn, "DELETE FROM conversations WHERE id = $id;", ("$id", id)) == 1;
        tx.Commit();
        return gone;
    }

    /// <summary>R32: every conversation, with its stars and notes; what was there is returned.</summary>
    public ConversationTotals Clear()
    {
        var before = Totals();
        using var conn = Open(secure: true);
        using var tx = conn.BeginTransaction();
        Run(conn, "DELETE FROM conversation_messages;");
        Run(conn, "DELETE FROM conversations;");
        tx.Commit();
        return before;
    }

    /// <summary>
    /// R36: the read text was cleared: an answer made from it says only that; its sources, notes, buttons and what the background kept of
    /// it go as well. So does an answer that repeats one of <paramref name="said"/>, what the cleared mail said (design 50, C1). Notes that name unconfirmed material go from any answer. The student's words, stars and notes stay. Returns the
    /// conversations it changed.
    /// </summary>
    public IReadOnlyList<long> ClearReadAnswers(string marker, IReadOnlyList<string> said)
    {
        using var conn = Open(secure: true);
        using var tx = conn.BeginTransaction();
        var changes = new List<(long Id, long Conversation, string Text, ConversationExtra Extra)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, conversation_id, text, extra FROM conversation_messages WHERE role = 'assistant';";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var extra = ConversationExtra.FromJson(r.IsDBNull(3) ? null : r.GetString(3)) ?? new ConversationExtra();
                if (extra.State == "cleared") continue;
                if (ReadTextCleanup.RepeatsReadText(extra.Tools) || SandboxStore.Repeats(r.GetString(2), said)
                    || extra.Notes?.Any(n => SandboxStore.Repeats(n, said)) == true)
                    changes.Add((r.GetInt64(0), r.GetInt64(1), marker,
                        new ConversationExtra { State = "cleared", Served = extra.Served, FellBack = extra.FellBack, Cards = extra.Cards }));
                else if (extra.NamesMaterial)
                    changes.Add((r.GetInt64(0), r.GetInt64(1), r.GetString(2), extra with { Notes = null, NamesMaterial = false }));
            }
        }

        foreach (var c in changes)
            Run(conn, "UPDATE conversation_messages SET text = $t, extra = $x WHERE id = $id;", ("$t", c.Text), ("$x", c.Extra.ToJson()), ("$id", c.Id));
        tx.Commit();
        return changes.Select(c => c.Conversation).Distinct().ToList();
    }

    /// <summary>One message; null when it is not there any more.</summary>
    public ConversationMessage? Message(long id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT conversation_id FROM conversation_messages WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteScalar() is long conversation ? Messages(conversation, reachId: id).Messages.FirstOrDefault(m => m.Id == id) : null;
    }

    // ---------- helpers ----------

    /// <summary>Blanks and line breaks become one space.</summary>
    public static string OneLine(string? text) => string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The first <paramref name="max"/> characters on one line, with 「…」 when cut.</summary>
    public static string Clip(string? text, int max)
    {
        var one = OneLine(text);
        return one.Length <= max ? one : Cut(one, max).TrimEnd() + "…";
    }

    /// <summary>At most <paramref name="max"/> characters, never half of a surrogate pair (R7).</summary>
    public static string Cut(string text, int max) =>
        text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    private static ConversationMessage Row(SqliteDataReader r) => new(r.GetInt64(0), r.GetInt64(1), r.GetInt32(2), r.GetString(3) == "user", r.GetString(4),
        ConversationExtra.FromJson(r.IsDBNull(5) ? null : r.GetString(5)), Time(r.GetString(6)), r.GetInt32(7) == 1, r.IsDBNull(8) ? null : r.GetString(8));

    /// <summary>ISO with its offset, always UTC, so the text sorts by time wherever the computer has been.</summary>
    private static string Stamp(DateTimeOffset at) => at.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    private static DateTimeOffset Time(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : DateTimeOffset.MinValue;

    private static SqliteCommand Command(SqliteConnection conn, string sql, params (string Name, object Value)[] values)
    {
        var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in values) cmd.Parameters.AddWithValue(name, value);
        return cmd;
    }

    private static int Run(SqliteConnection conn, string sql, params (string Name, object Value)[] values)
    {
        using var cmd = Command(conn, sql, values);
        return cmd.ExecuteNonQuery();
    }

    private static object? Value(SqliteConnection conn, string sql, params (string Name, object Value)[] values)
    {
        using var cmd = Command(conn, sql, values);
        return cmd.ExecuteScalar();
    }

    private static long LastId(SqliteConnection conn) => (long)Value(conn, "SELECT last_insert_rowid();")!;

    private SqliteConnection Open(bool secure = false)
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        // what is deleted or replaced is overwritten in the file, as in the other clears of this program (RB-5)
        if (secure) Run(conn, "PRAGMA secure_delete = ON;");
        return conn;
    }
}
