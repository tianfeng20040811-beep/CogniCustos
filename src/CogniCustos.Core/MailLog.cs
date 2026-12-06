using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Why a mail source (or a whole read) gave nothing (design 11, R29).</summary>
public enum MailTrouble { None, NotSetUp, FolderMissing, FolderEmpty, NoMailboxSelected, ThunderbirdMissing, Busy, Failed, BadFolder, OwnFolder }

/// <summary>One source's part of a read: how many mails it saw, how many it could not read or did not look at.</summary>
/// <param name="Kind">"folder" or "thunderbird".</param>
public sealed record MailSourceReport(string Kind, string Label, int Found, int Unreadable, int LeftOut, MailTrouble Trouble);

/// <summary>A mail source that says how its last fetch went.</summary>
public interface IMailSourceReport
{
    MailSourceReport LastReport { get; }
}

/// <summary>What one mail read did (design 11, F3, F4).</summary>
/// <param name="Trigger">"manual" or "daily".</param>
public sealed record MailReadOutcome(long ReadId, DateTimeOffset At, string Trigger,
    int NewMails, int AlreadyRead, int Cards, int Routine, int Promo, int Unreadable, int LeftOut,
    MailTrouble Trouble, IReadOnlyList<MailSourceReport> Sources)
{
    /// <summary>Review T4 (12-07): mails read before and judged again by "check the last two weeks again"; not counted as new.</summary>
    public int Rechecked { get; init; }
}

/// <summary>What the program read in one mail and what it proposed (R20, R22, R23). No body: that stays in the raw zone.</summary>
public sealed record MailFacts(
    string Key, long ReadId, string? ArtifactId,
    string SourceKind, string Mailbox, string Folder,
    string Subject, string SenderName, string SenderAddress, DateTimeOffset? SentAt,
    string Preview, IReadOnlyList<string> Attachments, bool WasHtml, bool Truncated,
    string Label, string Category,
    string? FoundDate, string? FoundClock, string? FoundEnd, string? FoundPlace, string? Evidence,
    string TimeKind,
    string? ProposedDate, string? ProposedStart, string? ProposedEnd,
    string? ProposalId,
    string? SkipReason = null);

/// <summary>The mail ledger: one row per read, one row per mail (design 11, 6.3). Not searched, not given to a model.</summary>
public sealed class MailLog
{
    private readonly string _connectionString;

    public MailLog(string dbPath)
    {
        var full = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    public long Begin(string trigger, DateTimeOffset at)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO mail_reads (trigger, started_at) VALUES ($t, $at); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$t", trigger);
        cmd.Parameters.AddWithValue("$at", at.ToString("O", CultureInfo.InvariantCulture));
        return (long)cmd.ExecuteScalar()!;
    }

    public void Add(MailFacts f)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO mail_messages (key, read_id, artifact_id, source_kind, mailbox, folder, subject, sender_name,
                sender_address, sent_at, preview, attachments, was_html, truncated, label, category, found_date, found_clock,
                found_end, found_place, evidence, time_kind, proposed_date, proposed_start, proposed_end, proposal_id, skip_reason, source_ref)
            VALUES ($key, $read, $art, $kind, $mailbox, $folder, $subject, $name, $addr, $sent, $preview, $att, $html, $trunc, $label,
                $cat, $fd, $fc, $fe, $fp, $ev, $tk, $pd, $ps, $pe, $pid, $skip, $ref);
            """;
        object Db(object? v) => v ?? DBNull.Value;
        cmd.Parameters.AddWithValue("$key", f.Key);
        cmd.Parameters.AddWithValue("$read", f.ReadId);
        cmd.Parameters.AddWithValue("$art", Db(f.ArtifactId));
        cmd.Parameters.AddWithValue("$kind", f.SourceKind);
        cmd.Parameters.AddWithValue("$mailbox", f.Mailbox);
        cmd.Parameters.AddWithValue("$folder", f.Folder);
        cmd.Parameters.AddWithValue("$subject", f.Subject);
        cmd.Parameters.AddWithValue("$name", f.SenderName);
        cmd.Parameters.AddWithValue("$addr", f.SenderAddress);
        cmd.Parameters.AddWithValue("$sent", Db(f.SentAt?.ToString("O", CultureInfo.InvariantCulture)));
        cmd.Parameters.AddWithValue("$preview", f.Preview);
        cmd.Parameters.AddWithValue("$att", JsonSerializer.Serialize(f.Attachments));
        cmd.Parameters.AddWithValue("$html", f.WasHtml ? 1 : 0);
        cmd.Parameters.AddWithValue("$trunc", f.Truncated ? 1 : 0);
        cmd.Parameters.AddWithValue("$label", f.Label);
        cmd.Parameters.AddWithValue("$cat", f.Category);
        cmd.Parameters.AddWithValue("$fd", Db(f.FoundDate));
        cmd.Parameters.AddWithValue("$fc", Db(f.FoundClock));
        cmd.Parameters.AddWithValue("$fe", Db(f.FoundEnd));
        cmd.Parameters.AddWithValue("$fp", Db(f.FoundPlace));
        cmd.Parameters.AddWithValue("$ev", Db(f.Evidence));
        cmd.Parameters.AddWithValue("$tk", f.TimeKind);
        cmd.Parameters.AddWithValue("$pd", Db(f.ProposedDate));
        cmd.Parameters.AddWithValue("$ps", Db(f.ProposedStart));
        cmd.Parameters.AddWithValue("$pe", Db(f.ProposedEnd));
        cmd.Parameters.AddWithValue("$pid", Db(f.ProposalId));
        cmd.Parameters.AddWithValue("$skip", Db(f.SkipReason));
        cmd.Parameters.AddWithValue("$ref", f.Key);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Closes a read with its counts; <paramref name="failureType"/> is an exception's type name at most (R29).</summary>
    public void End(MailReadOutcome o, string? failureType = null)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE mail_reads SET finished_at = $fin, new_mails = $n, already_read = $a, cards = $c, routine = $r, promo = $p,
                unreadable = $u, left_out = $l, trouble = $t, sources = $s, failure = $f WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$fin", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$n", o.NewMails);
        cmd.Parameters.AddWithValue("$a", o.AlreadyRead);
        cmd.Parameters.AddWithValue("$c", o.Cards);
        cmd.Parameters.AddWithValue("$r", o.Routine);
        cmd.Parameters.AddWithValue("$p", o.Promo);
        cmd.Parameters.AddWithValue("$u", o.Unreadable);
        cmd.Parameters.AddWithValue("$l", o.LeftOut);
        cmd.Parameters.AddWithValue("$t", o.Trouble.ToString());
        cmd.Parameters.AddWithValue("$s", JsonSerializer.Serialize(o.Sources));
        cmd.Parameters.AddWithValue("$f", (object?)failureType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", o.ReadId);
        cmd.ExecuteNonQuery();
    }

    /// <summary>The newest read that finished.</summary>
    public MailReadOutcome? LastFinished()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, started_at, trigger, new_mails, already_read, cards, routine, promo, unreadable, left_out, trouble, sources
            FROM mail_reads WHERE finished_at IS NOT NULL ORDER BY id DESC LIMIT 1;
            """;
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        var sources = TryJson<List<MailSourceReport>>(r.GetString(11)) ?? [];
        return new MailReadOutcome(r.GetInt64(0), DateTimeOffset.Parse(r.GetString(1), CultureInfo.InvariantCulture), r.GetString(2),
            r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9),
            Enum.TryParse<MailTrouble>(r.GetString(10), out var t) ? t : MailTrouble.Failed, sources);
    }

    public DateTimeOffset? ReadAt(long readId) =>
        Scalar("SELECT started_at FROM mail_reads WHERE id = $id;", readId) is string s
            ? DateTimeOffset.Parse(s, CultureInfo.InvariantCulture) : null;

    public string? TriggerOf(long readId) => Scalar("SELECT trigger FROM mail_reads WHERE id = $id;", readId) as string;

    /// <summary>The facts behind these proposals; mails skipped as duplicates (P2) are not the card's facts.</summary>
    public IReadOnlyDictionary<string, MailFacts> ByProposal(IEnumerable<string> proposalIds)
    {
        var ids = proposalIds.Distinct().ToList();
        var result = new Dictionary<string, MailFacts>(StringComparer.Ordinal);
        if (ids.Count == 0) return result;
        using var conn = Open();
        foreach (var id in ids)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM mail_messages WHERE proposal_id = $p AND skip_reason IS NULL LIMIT 1;";
            cmd.Parameters.AddWithValue("$p", id);
            using var r = cmd.ExecuteReader();
            if (r.Read()) result[id] = Facts(r);
        }
        return result;
    }

    public MailFacts? ByKey(string key)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM mail_messages WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", key);
        using var r = cmd.ExecuteReader();
        return r.Read() ? Facts(r) : null;
    }

    public IReadOnlyList<MailFacts> OfRead(long readId, int limit = 200)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT {Columns} FROM mail_messages WHERE read_id = $id LIMIT $n;";
        cmd.Parameters.AddWithValue("$id", readId);
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<MailFacts>();
        while (r.Read()) list.Add(Facts(r));
        return list;
    }

    private const string Columns = """
        key, read_id, artifact_id, source_kind, mailbox, folder, subject, sender_name, sender_address, sent_at, preview, attachments,
        was_html, truncated, label, category, found_date, found_clock, found_end, found_place, evidence, time_kind, proposed_date,
        proposed_start, proposed_end, proposal_id, skip_reason
        """;

    private static MailFacts Facts(SqliteDataReader r)
    {
        string? S(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        return new MailFacts(r.GetString(0), r.GetInt64(1), S(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6),
            r.GetString(7), r.GetString(8), S(9) is { } sent ? DateTimeOffset.Parse(sent, CultureInfo.InvariantCulture) : null,
            r.GetString(10), TryJson<List<string>>(r.GetString(11)) ?? [], r.GetInt32(12) == 1, r.GetInt32(13) == 1,
            r.GetString(14), r.GetString(15), S(16), S(17), S(18), S(19), S(20), r.GetString(21), S(22), S(23), S(24), S(25), S(26));
    }

    private static T? TryJson<T>(string text)
    {
        try { return JsonSerializer.Deserialize<T>(text); }
        catch { return default; }
    }

    private object? Scalar(string sql, long id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteScalar();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
