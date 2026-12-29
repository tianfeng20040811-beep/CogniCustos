using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Why a mail source (or a whole read) gave nothing (design 11, R29).</summary>
/// <remarks>The last four are a mail account's (design 44, 4.3); PasswordMissing: none is saved, or this computer cannot open the saved one.</remarks>
public enum MailTrouble
{
    None, NotSetUp, FolderMissing, FolderEmpty, NoMailboxSelected, ThunderbirdMissing, Busy, Failed, BadFolder, OwnFolder,
    SignInFailed, ServerUnreachable, CertificateBad, PasswordMissing,
}

/// <summary>One source's part of a read: how many mails it saw, how many it could not read or did not look at.</summary>
/// <param name="Kind">"folder", "thunderbird" or "imap".</param>
/// <param name="Label">What it is called: the folder's name, or an account's part after the @ (design 44), never a whole address.</param>
public sealed record MailSourceReport(string Kind, string Label, int Found, int Unreadable, int LeftOut, MailTrouble Trouble)
{
    /// <summary>Design 48, 4-6 b: mails of this source passed over because their sender is on the "do not read" list. Kept here, in the read's own row.</summary>
    public int NotRead { get; init; }

    /// <summary>Mails of this source judged again. Kept here, in the read's own row, so the status line still has the number afterwards.</summary>
    public int Rechecked { get; init; }
}

/// <summary>A mail source that says how its last fetch went.</summary>
public interface IMailSourceReport
{
    MailSourceReport LastReport { get; }
}

/// <summary>What one mail read did (design 11, F3, F4).</summary>
/// <param name="Trigger">"manual", "recheck", "daily" or "watch" (design 48, 4-6 a: read when mail arrived).</param>
public sealed record MailReadOutcome(long ReadId, DateTimeOffset At, string Trigger,
    int NewMails, int AlreadyRead, int Cards, int Routine, int Promo, int Unreadable, int LeftOut,
    MailTrouble Trouble, IReadOnlyList<MailSourceReport> Sources)
{
    /// <summary>Review T4 (12-07): mails read before and judged again by "check the last two weeks again"; not counted as new.</summary>
    public int Rechecked { get; init; }

    /// <summary>Design 28: mails from important senders handled in this read (new or rechecked).</summary>
    public int Listed { get; init; }

    /// <summary>Design 55: of the files of the mails handled in this read, those now in the program and those only in the mail.</summary>
    public int FilesTaken { get; init; }

    public int FilesLeft { get; init; }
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
    string? SkipReason = null)
{
    /// <summary>Design 28, R11: the list entry the sender matched; null when the mail is not from an important sender.</summary>
    public string? ImpSender { get; init; }

    /// <summary>Design 28, R12, R16: assignment / exam / change / notice / reply.</summary>
    public string? Topic { get; init; }

    /// <summary>"rule" or "model".</summary>
    public string? TopicBy { get; init; }

    /// <summary>Design 28, R13: the host names of the mail's links (at most five).</summary>
    public IReadOnlyList<string> LinkHosts { get; init; } = [];

    /// <summary>Design 28, R17: one sentence by the model on this computer; null until written.</summary>
    public string? Summary { get; init; }

    public string? SummaryLang { get; init; }
    public string? DigestModel { get; init; }
    public int DigestTries { get; init; }

    /// <summary>Design 55, R19: "high" when the sender marked the mail important.</summary>
    public string? SenderFlag { get; init; }

    /// <summary>Design 48, 4-6 d: one of <see cref="MailGuess"/>'s words; null while not looked at.</summary>
    public string? Guess { get; init; }

    /// <summary>Design 55, R18: the passages the sender marked (<see cref="MailMarks"/>); stored as JSON, NULL when none.</summary>
    public IReadOnlyList<string> Marked { get; init; } = [];

    /// <summary>Design 55, R15, R16: where the card's date came from when it was a file of the mail (<see cref="MailFileDate.ToJson"/>).</summary>
    public string? DateFrom { get; init; }

    /// <summary>Design 55, R26: the mail's cloud-drive links (<see cref="MailCloudLinks"/>); stored as JSON, NULL when none.</summary>
    public IReadOnlyList<MailCloudLink> CloudLinks { get; init; } = [];
}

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
        // design 28, R20: a row written again keeps its summary, the model's category and the tries
        string? keptSummary = null, keptLang = null, keptModel = null, keptTopic = null, keptBy = null, keptGuess = null;
        var keptTries = 0;
        using (var old = conn.CreateCommand())
        {
            old.CommandText = "SELECT summary, summary_lang, digest_model, digest_tries, imp_topic, imp_topic_by, guess FROM mail_messages WHERE key = $k;";
            old.Parameters.AddWithValue("$k", f.Key);
            using var r = old.ExecuteReader();
            if (r.Read())
            {
                string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
                (keptSummary, keptLang, keptModel, keptTries) = (S(0), S(1), S(2), r.GetInt32(3));
                if (S(5) == "model") (keptTopic, keptBy) = (S(4), "model");
                keptGuess = S(6);
            }
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO mail_messages (key, read_id, artifact_id, source_kind, mailbox, folder, subject, sender_name,
                sender_address, sent_at, preview, attachments, was_html, truncated, label, category, found_date, found_clock,
                found_end, found_place, evidence, time_kind, proposed_date, proposed_start, proposed_end, proposal_id, skip_reason, source_ref,
                imp_sender, imp_topic, imp_topic_by, link_hosts, summary, summary_lang, digest_model, digest_tries, sender_flag, date_from, marked,
                cloud_links, guess)
            VALUES ($key, $read, $art, $kind, $mailbox, $folder, $subject, $name, $addr, $sent, $preview, $att, $html, $trunc, $label,
                $cat, $fd, $fc, $fe, $fp, $ev, $tk, $pd, $ps, $pe, $pid, $skip, $ref,
                $imp, $topic, $by, $hosts, $sum, $lang, $dm, $tries, $flag, $from, $marked, $cloud, $guess);
            """;
        object Db(object? v) => v ?? DBNull.Value;
        cmd.Parameters.AddWithValue("$flag", Db(f.SenderFlag));
        cmd.Parameters.AddWithValue("$marked", f.Marked.Count > 0 ? JsonSerializer.Serialize(f.Marked) : DBNull.Value);
        cmd.Parameters.AddWithValue("$cloud", f.CloudLinks.Count > 0 ? JsonSerializer.Serialize(f.CloudLinks) : DBNull.Value);
        cmd.Parameters.AddWithValue("$from", Db(f.DateFrom));
        cmd.Parameters.AddWithValue("$guess", Db(keptGuess ?? f.Guess));
        cmd.Parameters.AddWithValue("$imp", Db(f.ImpSender));
        cmd.Parameters.AddWithValue("$topic", Db(keptTopic ?? f.Topic));
        cmd.Parameters.AddWithValue("$by", Db(keptBy ?? f.TopicBy));
        cmd.Parameters.AddWithValue("$hosts", JsonSerializer.Serialize(f.LinkHosts));
        cmd.Parameters.AddWithValue("$sum", Db(keptSummary ?? f.Summary));
        cmd.Parameters.AddWithValue("$lang", Db(keptLang ?? f.SummaryLang));
        cmd.Parameters.AddWithValue("$dm", Db(keptModel ?? f.DigestModel));
        cmd.Parameters.AddWithValue("$tries", Math.Max(keptTries, f.DigestTries));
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

    /// <summary>Design 48, 4-6 a: a read that found nothing leaves no row; only one no mail belongs to is taken away.</summary>
    public void Drop(long readId)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM mail_reads WHERE id = $id AND NOT EXISTS (SELECT 1 FROM mail_messages WHERE read_id = $id);";
        cmd.Parameters.AddWithValue("$id", readId);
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
            Enum.TryParse<MailTrouble>(r.GetString(10), out var t) ? t : MailTrouble.Failed, sources)
            // review 12-24: without it a recheck was told as "no new mail", and its mails could not be opened
            { Rechecked = sources.Sum(s => s.Rechecked) };
    }

    /// <summary>Design 41, R7: when the newest read that finished without trouble started; null when none did.</summary>
    public DateTimeOffset? LastGoodAt()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT started_at FROM mail_reads WHERE finished_at IS NOT NULL AND trouble = 'None' ORDER BY id DESC LIMIT 1;";
        return cmd.ExecuteScalar() is string at ? DateTimeOffset.Parse(at, CultureInfo.InvariantCulture) : null;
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
            // design 48, 4-4: a later mail that moved what the card holds is the one the card shows
            cmd.CommandText = $"SELECT {Columns} FROM mail_messages WHERE proposal_id = $p AND (skip_reason IS NULL OR skip_reason = 'changed') ORDER BY skip_reason IS NULL, rowid DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("$p", id);
            using var r = cmd.ExecuteReader();
            if (r.Read()) result[id] = Facts(r);
        }
        return result;
    }

    /// <summary>Design 50, C1: the titles and the quoted lines (evidence and highlights) of the mails behind these texts.</summary>
    public IReadOnlyList<string> WordsOf(IReadOnlyCollection<string> artifactIds)
    {
        var words = new List<string>();
        if (artifactIds.Count == 0) return words;
        using var conn = Open();
        foreach (var id in artifactIds)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {Columns} FROM mail_messages WHERE artifact_id = $a;";
            cmd.Parameters.AddWithValue("$a", id);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var facts = Facts(r);
                words.Add(facts.Subject);
                if (facts.Evidence is { } line) words.Add(line);
                words.AddRange(facts.Marked);
            }
        }

        return words;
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
        proposed_start, proposed_end, proposal_id, skip_reason,
        imp_sender, imp_topic, imp_topic_by, link_hosts, summary, summary_lang, digest_model, digest_tries, sender_flag, date_from, marked,
        cloud_links, guess
        """;

    /// <summary>Design 28, R14: rows from important senders still without a summary, newest first.</summary>
    public IReadOnlyList<MailFacts> PendingDigest(DateTime since, int limit) => Query($"""
        SELECT {Columns} FROM mail_messages
        WHERE imp_sender IS NOT NULL AND summary IS NULL AND digest_tries < 2 AND (sent_at IS NULL OR substr(sent_at, 1, 10) >= $since)
        ORDER BY sent_at DESC LIMIT $n;
        """, ("$since", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$n", limit));

    /// <summary>Design 28, R16–R18: one digest attempt; a null summary or topic leaves that column as it was.</summary>
    /// <summary>
    /// Design 39, Z3 (R2 ②): the mail rows of these texts lose what they quoted (preview, evidence line, summary, and design 55's
    /// highlights, R18, and cloud-drive links, R26: they are the text's own words, line E's rulings ㉜ and ㉞) and their link to
    /// the text; with no text left they are not summarised again (digest_tries 2). On a secure_delete connection.
    /// </summary>
    public int ClearText(IReadOnlyCollection<string> artifactIds)
    {
        if (artifactIds.Count == 0) return 0;
        using var conn = Open();
        using (var pragma = conn.CreateCommand())
        {
            pragma.CommandText = "PRAGMA secure_delete = ON;";
            pragma.ExecuteNonQuery();
        }

        using var tx = conn.BeginTransaction();
        var changed = 0;
        foreach (var id in artifactIds)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE mail_messages SET preview = '', evidence = NULL, artifact_id = NULL, summary = NULL, summary_lang = NULL,
                    marked = NULL, cloud_links = NULL, digest_tries = 2
                WHERE artifact_id = $a;
                """;
            cmd.Parameters.AddWithValue("$a", id);
            changed += cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return changed;
    }

    public void SetDigest(string key, string? topic, string? summary, string? summaryLang, string model, bool final = false)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE mail_messages SET digest_tries = CASE WHEN $final THEN MAX(digest_tries + 1, 2) ELSE digest_tries + 1 END, digest_model = $m,
                imp_topic = COALESCE($topic, imp_topic), imp_topic_by = CASE WHEN $topic IS NULL THEN imp_topic_by ELSE 'model' END,
                summary = COALESCE($sum, summary), summary_lang = CASE WHEN $sum IS NULL THEN summary_lang ELSE $lang END
            WHERE key = $k;
            """;
        cmd.Parameters.AddWithValue("$k", key);
        cmd.Parameters.AddWithValue("$m", model);
        cmd.Parameters.AddWithValue("$final", final ? 1 : 0);   // real mail 12-11, ruling 2: not tried again
        cmd.Parameters.AddWithValue("$topic", (object?)topic ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$sum", (object?)summary ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lang", (object?)summaryLang ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Design 28, R26: rows from important senders sent on or after the start date (or with no date), newest first.</summary>
    public IReadOnlyList<MailFacts> ListedSince(DateTime since, int limit = 600) => Query($"""
        SELECT {Columns} FROM mail_messages
        WHERE imp_sender IS NOT NULL AND (sent_at IS NULL OR substr(sent_at, 1, 10) >= $since)
        ORDER BY sent_at DESC LIMIT $n;
        """, ("$since", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$n", limit));

    /// <summary>
    /// Design 41, R5: mails sent from <paramref name="since"/> to <paramref name="until"/> (whole days, as the ledger keeps them),
    /// newest first; those that looked like ads are left out, and so are mails with no date.
    /// </summary>
    public IReadOnlyList<MailFacts> Recent(DateTime since, DateTime until, int limit) => Query($"""
        SELECT {Columns} FROM mail_messages
        WHERE label <> 'promo' AND sent_at IS NOT NULL AND substr(sent_at, 1, 10) >= $since AND substr(sent_at, 1, 10) <= $until
        ORDER BY sent_at DESC LIMIT $n;
        """, ("$since", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("$until", until.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$n", limit));

    /// <summary>Design 41, R5, R7: how many mails of those days looked like ads (they are counted, never listed).</summary>
    public int PromoCount(DateTime since, DateTime until)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT count(*) FROM mail_messages
            WHERE label = 'promo' AND sent_at IS NOT NULL AND substr(sent_at, 1, 10) >= $since AND substr(sent_at, 1, 10) <= $until;
            """;
        cmd.Parameters.AddWithValue("$since", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$until", until.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Design 48, 4-6 d: mails the rules did not call advertising, from no important sender, not looked at yet; newest first.</summary>
    public IReadOnlyList<MailFacts> NotGuessed(DateTime since, int limit) => Query($"""
        SELECT {Columns} FROM mail_messages
        WHERE guess IS NULL AND label <> 'promo' AND imp_sender IS NULL AND sent_at IS NOT NULL AND substr(sent_at, 1, 10) >= $since
        ORDER BY sent_at DESC LIMIT $n;
        """, ("$since", since.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$n", limit));

    public void SetGuess(string key, string word)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE mail_messages SET guess = $g WHERE key = $k;";
        cmd.Parameters.AddWithValue("$g", word);
        cmd.Parameters.AddWithValue("$k", key);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Design 48, 4-6 d: the addresses of senders a card of whose mail the student confirmed.</summary>
    public IReadOnlySet<string> ConfirmedSenders()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT lower(m.sender_address) FROM mail_messages m JOIN proposals p ON p.id = m.proposal_id
            WHERE p.status = 'Approved' AND m.sender_address <> '';
            """;
        using var r = cmd.ExecuteReader();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (r.Read()) found.Add(r.GetString(0));
        return found;
    }

    /// <summary>Design 28, 4: recent senders with their mail count, newest first; senders whose every mail looked like an ad are left out.</summary>
    public IReadOnlyList<(string Name, string Address, int Count)> RecentSenders(int limit)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT lower(sender_address), max(sender_name), count(*), max(coalesce(sent_at, '')) AS newest
            FROM mail_messages WHERE sender_address <> ''
            GROUP BY lower(sender_address) HAVING sum(CASE WHEN label = 'promo' THEN 0 ELSE 1 END) > 0
            ORDER BY newest DESC LIMIT $n;
            """;
        cmd.Parameters.AddWithValue("$n", limit);
        using var r = cmd.ExecuteReader();
        var list = new List<(string, string, int)>();
        while (r.Read()) list.Add((r.GetString(1), r.GetString(0), r.GetInt32(2)));
        return list;
    }

    private IReadOnlyList<MailFacts> Query(string sql, params (string Name, object Value)[] args)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        using var r = cmd.ExecuteReader();
        var list = new List<MailFacts>();
        while (r.Read()) list.Add(Facts(r));
        return list;
    }

    private static MailFacts Facts(SqliteDataReader r)
    {
        string? S(int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);
        return new MailFacts(r.GetString(0), r.GetInt64(1), S(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6),
            r.GetString(7), r.GetString(8), S(9) is { } sent ? DateTimeOffset.Parse(sent, CultureInfo.InvariantCulture) : null,
            r.GetString(10), TryJson<List<string>>(r.GetString(11)) ?? [], r.GetInt32(12) == 1, r.GetInt32(13) == 1,
            r.GetString(14), r.GetString(15), S(16), S(17), S(18), S(19), S(20), r.GetString(21), S(22), S(23), S(24), S(25), S(26))
        {
            ImpSender = S(27), Topic = S(28), TopicBy = S(29), LinkHosts = TryJson<List<string>>(r.GetString(30)) ?? [],
            Summary = S(31), SummaryLang = S(32), DigestModel = S(33), DigestTries = r.GetInt32(34), SenderFlag = S(35),
            DateFrom = S(36),
            Marked = S(37) is { } marked ? TryJson<List<string>>(marked) ?? [] : [],
            CloudLinks = S(38) is { } cloud ? TryJson<List<MailCloudLink>>(cloud) ?? [] : [],
            Guess = S(39),
        };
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
