using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The database was written by a newer build than this one: it is left untouched, and the app says so in
/// one sentence instead of failing at start-up (01 section 6).
/// </summary>
public sealed class DatabaseTooNewException(int found, int supported, string? file = null)
    : InvalidOperationException($"database schema v{found} is newer than this build (v{supported})")
{
    public int Found { get; } = found;

    public int Supported { get; } = supported;

    /// <summary>The database file, so the app can say whether a copy from before the upgrade is kept beside it.</summary>
    public string? DatabaseFile { get; } = file;
}

/// <summary>
/// The one place that owns the database shape. Every store calls
/// <see cref="EnsureUpgraded"/> before using the file, and a step only ever runs
/// once: <c>PRAGMA user_version</c> remembers how far the file has got.
///
/// Rules borrowed from docs/PARTITION-MODEL.md §6:
/// - every row answers four questions (partition / author / source_ref / representation);
/// - nothing is silently defaulted: a schema step either runs or the file is newer than us.
/// </summary>
public static class SqliteSchema
{
    /// <summary>Bump this and add a step below; never edit a released step.</summary>
    public const int Version = 31;

    public static void EnsureUpgraded(SqliteConnection conn)
    {
        var version = UserVersion(conn);
        if (version > Version) throw new DatabaseTooNewException(version, Version, conn.DataSource);

        if (version == Version) return;

        var kept = DatabaseBackups.BeforeUpgrade(conn, version) ? DatabaseBackups.List(conn.DataSource).FirstOrDefault(b => b.Version == version)?.Path : null;
        try
        {
            RunSteps(conn, version);
        }
        catch (Exception) when (kept is not null)
        {
            // the transaction has taken every step back and the number is the old one; this makes sure, and the caller still hears
            // of the failure, so the app does not open on half an upgrade (it says that the data was not changed)
            PutBackIfChanged(conn, version, kept);
            throw;
        }
    }

    /// <summary>The ruling of 12-19 (pending line 1565): after an upgrade that failed the database is as it was, at its old number.</summary>
    private static void PutBackIfChanged(SqliteConnection conn, int version, string kept)
    {
        try
        {
            if (UserVersion(conn) != version || version < 27 && Columns(conn, "schedule_blocks").Contains("place")) UpgradeBackup.PutBack(conn, kept);
        }
        catch (Exception)
        {
            // the file cannot be read or written at all: the copy stays beside it
        }
    }

    private static void RunSteps(SqliteConnection conn, int version)
    {
        using var tx = conn.BeginTransaction();

        if (version < 1) Step1Baseline(conn);
        if (version < 2) Step2Provenance(conn);
        if (version < 3) Step3RawAndSandbox(conn);
        if (version < 4) Step4Proposals(conn);
        if (version < 5) Step5Visibility(conn);
        if (version < 6) Step6IngestLedger(conn);
        if (version < 7) Step7Label(conn);
        if (version < 8) Step8ProposalTag(conn);
        if (version < 9) Step9StudyAndReview(conn);
        if (version < 10) Step10KnowledgeBase(conn);
        if (version < 11) Step11SearchTerms(conn);
        if (version < 12) Step12Portal(conn);
        if (version < 13) Step13PortalLog(conn);
        if (version < 14) Step14PortalFlow(conn);
        if (version < 15) Step15ReminderLog(conn);
        if (version < 16) Step16MailLog(conn);
        if (version < 17) Step17KnowledgeIndex(conn);
        if (version < 18) Step18SearchHistory(conn);
        if (version < 19) Step19ImportantSenders(conn);
        if (version < 20) Step20ScheduleLink(conn);
        // design 52, section 4: each post-course item has its number; a number whose line is not merged yet is an empty step
        if (version < 21) Step21Conversations(conn);
        if (version < 22) Step22ReminderNotified(conn);
        if (version < 23) Step23Spare(conn);
        if (version < 24) Step24FindBetter(conn);
        if (version < 25) Step25Practice(conn);
        if (version < 26) Step26Cards(conn);
        if (version < 27) Step27SchedulePlace(conn);
        if (version < 28) Step28ProposalWrites(conn);
        if (version < 29) Step29KeptFor49(conn);
        if (version < 30) Step30MailTagAndLinks(conn);
        if (version < 31) Step31ScheduleCategory(conn);

        Exec(conn, $"PRAGMA user_version = {Version};");
        tx.Commit();
    }

    /// <summary>
    /// One row per message ever read, keyed by its Message-ID: the daily fetch can run
    /// twice and the same mail will not be ingested twice (docs §6.5: raw keeps what
    /// arrived, but arriving again is not new).
    /// </summary>
    private static void Step6IngestLedger(SqliteConnection conn) => Exec(conn, """
        CREATE TABLE IF NOT EXISTS ingested_messages (
            key          TEXT PRIMARY KEY,
            source       TEXT NOT NULL,
            ingested_at  TEXT NOT NULL
        );
        """);

    /// <summary>
    /// A first-pass label on raw material ("important" / "routine" / "promo"). It is what
    /// decides whether an item gets a finer summary and a proposal at all.
    /// </summary>
    private static void Step7Label(SqliteConnection conn)
    {
        if (!Columns(conn, "raw_artifacts").Contains("label"))
            Exec(conn, "ALTER TABLE raw_artifacts ADD COLUMN label TEXT;");
    }

    /// <summary>
    /// A short tag on a proposal ("重要邮件"), so the pending card can show where an item
    /// came from without parsing its text.
    /// </summary>
    private static void Step8ProposalTag(SqliteConnection conn)
    {
        if (!Columns(conn, "proposals").Contains("tag"))
            Exec(conn, "ALTER TABLE proposals ADD COLUMN tag TEXT;");
    }

    /// <summary>
    /// The study page and the review sheet. Every table carries the four provenance columns.
    /// The reading record (documents, questions) is the user's own activity: main zone. A
    /// review item keeps an explanation the model wrote and the user chose to keep: knowledge
    /// zone, author 'model', citable (K). <c>key_point_kind</c> says who wrote the key point
    /// (model / fallback / user), so a cut-out fallback can be told from a real summary.
    /// </summary>
    private static void Step9StudyAndReview(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS study_documents (
                path           TEXT PRIMARY KEY,
                title          TEXT NOT NULL,
                pages          INTEGER NOT NULL DEFAULT 0,
                last_page      INTEGER NOT NULL DEFAULT 1,
                opened_at      TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'main',
                author         TEXT NOT NULL DEFAULT 'user',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value'
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS study_questions (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                path           TEXT NOT NULL,
                page           INTEGER NOT NULL,
                question       TEXT NOT NULL,
                asked_at       TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'main',
                author         TEXT NOT NULL DEFAULT 'user',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'original'
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_study_questions_path ON study_questions(path, page);");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS review_items (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                path           TEXT NOT NULL,
                doc_title      TEXT NOT NULL,
                page           INTEGER NOT NULL,
                question       TEXT NOT NULL,
                key_point      TEXT NOT NULL,
                key_point_kind TEXT NOT NULL,
                excerpt        TEXT NOT NULL DEFAULT '',
                answer         TEXT NOT NULL DEFAULT '',
                created_at     TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'kb',
                author         TEXT NOT NULL DEFAULT 'model',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'summary',
                visibility     TEXT NOT NULL DEFAULT 'K'
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_review_items_path ON review_items(path, page);");
    }

    /// <summary>
    /// The knowledge base: materials the student imported or confirmed, cut into passages that keep
    /// their page, plus a full-text index over the passages' search terms (rowid = passage id).
    /// </summary>
    private static void Step10KnowledgeBase(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS kb_documents (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                name           TEXT NOT NULL UNIQUE,
                kind           TEXT NOT NULL DEFAULT 'material',
                path           TEXT NULL,
                pages          INTEGER NOT NULL DEFAULT 0,
                empty_pages    TEXT NOT NULL DEFAULT '',
                imported_at    TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'kb',
                author         TEXT NOT NULL DEFAULT 'user',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'original',
                visibility     TEXT NOT NULL DEFAULT 'K'
            );
            """);
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS kb_passages (
                id     INTEGER PRIMARY KEY AUTOINCREMENT,
                doc_id INTEGER NOT NULL REFERENCES kb_documents(id),
                page   INTEGER NOT NULL,
                ord    INTEGER NOT NULL,
                text   TEXT NOT NULL
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_kb_passages_doc ON kb_passages(doc_id);");
        Exec(conn, "CREATE VIRTUAL TABLE IF NOT EXISTS kb_search USING fts5(terms, tokenize = 'unicode61 remove_diacritics 2');");
    }

    /// <summary>The search terms changed (11-29 review): index every passage again.</summary>
    private static void Step11SearchTerms(SqliteConnection conn)
    {
        var passages = new List<(long Id, string Text, string Name)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT p.id, p.text, d.name FROM kb_passages p JOIN kb_documents d ON d.id = p.doc_id;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read()) passages.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2)));
        }

        Exec(conn, "DELETE FROM kb_search;");
        foreach (var (id, text, name) in passages)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO kb_search(rowid, terms) VALUES ($id, $terms);";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$terms", SqliteKnowledgeBase.IndexTerms(text, name));
            cmd.ExecuteNonQuery();
        }
    }

    public static int UserVersion(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    // ---------- v1: the tables the skeleton already had ----------

    private static void Step1Baseline(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS tasks (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                title   TEXT NOT NULL,
                due     TEXT NULL,
                done    INTEGER NOT NULL DEFAULT 0,
                created TEXT NOT NULL
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS schedule_blocks (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                date    TEXT NOT NULL,
                start   TEXT NOT NULL,
                end     TEXT NOT NULL,
                title   TEXT NOT NULL,
                task_id INTEGER NULL
            );
            """);

        var columns = Columns(conn, "tasks");
        if (!columns.Contains("level"))
            Exec(conn, "ALTER TABLE tasks ADD COLUMN level TEXT NOT NULL DEFAULT 'short';");
        if (!columns.Contains("parent_id"))
            Exec(conn, "ALTER TABLE tasks ADD COLUMN parent_id INTEGER NULL;");
    }

    // ---------- v2: every row answers the four questions ----------

    private static void Step2Provenance(SqliteConnection conn)
    {
        foreach (var table in new[] { "tasks", "schedule_blocks" })
        {
            var columns = Columns(conn, table);
            if (!columns.Contains("partition"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN partition TEXT NOT NULL DEFAULT 'main';");
            if (!columns.Contains("author"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN author TEXT NOT NULL DEFAULT 'user';");
            if (!columns.Contains("source_ref"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN source_ref TEXT NULL;");
            if (!columns.Contains("representation"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN representation TEXT NOT NULL DEFAULT 'value';");
        }
    }

    // ---------- v3: the raw store and itemised sandbox ----------

    private static void Step3RawAndSandbox(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS raw_artifacts (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                hash         TEXT NOT NULL UNIQUE,
                kind         TEXT NOT NULL,
                source       TEXT NOT NULL,
                title        TEXT NOT NULL,
                summary      TEXT NOT NULL,
                summary_kind TEXT NOT NULL DEFAULT 'fallback',
                bytes_path   TEXT NULL,
                chars        INTEGER NOT NULL DEFAULT 0,
                fetched_at   TEXT NOT NULL,
                status       TEXT NOT NULL DEFAULT 'kept'
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_raw_fetched ON raw_artifacts(fetched_at);");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS sandbox_entries (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                section     TEXT NOT NULL,
                kind        TEXT NOT NULL DEFAULT 'note',
                text        TEXT NOT NULL,
                created_at  TEXT NOT NULL,
                source_ref  TEXT NULL,
                status      TEXT NOT NULL DEFAULT 'open'
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_sandbox_section ON sandbox_entries(section, id);");
    }

    // ---------- v4: proposals are change sets ----------

    private static void Step4Proposals(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS proposals (
                id         TEXT PRIMARY KEY,
                title      TEXT NOT NULL,
                summary    TEXT NOT NULL,
                status     TEXT NOT NULL DEFAULT 'Pending',
                created_at TEXT NOT NULL,
                decided_at TEXT NULL
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_proposals_status ON proposals(status, created_at);");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS proposal_changes (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                proposal_id TEXT NOT NULL,
                ord         INTEGER NOT NULL,
                target      TEXT NOT NULL,
                payload     TEXT NOT NULL
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_changes_proposal ON proposal_changes(proposal_id, ord);");
    }

    // ---------- v5: the visibility ladder becomes a stored column ----------

    private static void Step5Visibility(SqliteConnection conn)
    {
        var raw = Columns(conn, "raw_artifacts");
        if (!raw.Contains("visibility"))
            Exec(conn, "ALTER TABLE raw_artifacts ADD COLUMN visibility TEXT NOT NULL DEFAULT 'R1';");

        var sandbox = Columns(conn, "sandbox_entries");
        if (!sandbox.Contains("visibility"))
            Exec(conn, "ALTER TABLE sandbox_entries ADD COLUMN visibility TEXT NOT NULL DEFAULT 'S';");
    }

    // ---------- v12: the portal, and archiving instead of deleting ----------

    /// <summary>
    /// Two things the portal needs and the rest of the app now shares:
    /// - a task or a calendar block is never removed because the portal changed its mind: it is
    ///   archived, with the reason and the row that replaced it ("old data is kept");
    /// - what the portal said, and which main-database row it became, is remembered, so the next
    ///   scan can tell "new" from "the time changed" from "nothing changed".
    /// </summary>
    private static void Step12Portal(SqliteConnection conn)
    {
        foreach (var table in new[] { "tasks", "schedule_blocks" })
        {
            var columns = Columns(conn, table);
            if (!columns.Contains("archived_at"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN archived_at TEXT NULL;");
            if (!columns.Contains("archived_reason"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN archived_reason TEXT NULL;");
            if (!columns.Contains("superseded_by"))
                Exec(conn, $"ALTER TABLE {table} ADD COLUMN superseded_by INTEGER NULL;");
        }

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_sites (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                seed_url     TEXT NOT NULL UNIQUE,
                label        TEXT NOT NULL,
                enabled      INTEGER NOT NULL DEFAULT 1,
                last_scan_at TEXT NULL,
                partition    TEXT NOT NULL DEFAULT 'main',
                author       TEXT NOT NULL DEFAULT 'user',
                source_ref   TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value'
            );
            """);

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_events (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                site_id      INTEGER NOT NULL,
                course       TEXT NOT NULL DEFAULT '',
                kind         TEXT NOT NULL,
                key          TEXT NOT NULL,
                title        TEXT NOT NULL,
                due          TEXT NULL,
                start_time   TEXT NULL,
                end_time     TEXT NULL,
                place        TEXT NULL,
                status       TEXT NULL,
                url          TEXT NULL,
                first_seen   TEXT NOT NULL,
                last_seen    TEXT NOT NULL,
                active       INTEGER NOT NULL DEFAULT 1,
                task_id      INTEGER NULL,
                block_id     INTEGER NULL,
                partition    TEXT NOT NULL DEFAULT 'main',
                author       TEXT NOT NULL DEFAULT 'portal',
                source_ref   TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value',
                UNIQUE(site_id, key)
            );
            """);

        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_portal_events_site ON portal_events(site_id, active, kind);");
    }

    // ---------- v13: the portal's own record ----------

    /// <summary>
    /// What the portal reader did, kept apart from what it found (plan section 十.3, F5/F8):
    /// - portal_reads: one row per read, its numbers and its problem (an exception type name at most);
    /// - portal_requests: one row per request or refusal: time, host, path with the query values masked,
    ///   result and size. Never page content. Rows older than 180 days are deleted at start-up;
    /// - portal_cards: what an Inbox card from the portal draws, keyed by proposal id. A side table and
    ///   not payload fields: duplicate detection compares exact payloads, so a volatile field there (the
    ///   submission status) would stage a second card for the same deadline.
    /// Times are ISO 8601 ("O"), as in the other tables.
    /// </summary>
    private static void Step13PortalLog(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_reads (
                id              INTEGER PRIMARY KEY AUTOINCREMENT,
                site_id         INTEGER NULL,
                seed_host       TEXT NOT NULL,
                started_at      TEXT NOT NULL,
                finished_at     TEXT NULL,
                pages_read      INTEGER NOT NULL DEFAULT 0,
                requests        INTEGER NOT NULL DEFAULT 0,
                events_found    INTEGER NOT NULL DEFAULT 0,
                new_deadlines   INTEGER NOT NULL DEFAULT 0,
                new_events      INTEGER NOT NULL DEFAULT 0,
                time_changed    INTEGER NOT NULL DEFAULT 0,
                files           INTEGER NOT NULL DEFAULT 0,
                gone            INTEGER NOT NULL DEFAULT 0,
                unchanged       INTEGER NOT NULL DEFAULT 0,
                already_pending INTEGER NOT NULL DEFAULT 0,
                undated         INTEGER NOT NULL DEFAULT 0,
                problem         TEXT NOT NULL DEFAULT 'none',
                failure         TEXT NULL,
                partition       TEXT NOT NULL DEFAULT 'main',
                author          TEXT NOT NULL DEFAULT 'portal',
                source_ref      TEXT NULL,
                representation  TEXT NOT NULL DEFAULT 'value'
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_portal_reads_started ON portal_reads(started_at);");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_requests (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                read_id        INTEGER NULL,
                at             TEXT NOT NULL,
                action         TEXT NOT NULL,
                host           TEXT NOT NULL,
                path           TEXT NOT NULL,
                file_name      TEXT NULL,
                status         INTEGER NOT NULL DEFAULT 0,
                result         TEXT NOT NULL,
                bytes          INTEGER NOT NULL DEFAULT 0,
                partition      TEXT NOT NULL DEFAULT 'main',
                author         TEXT NOT NULL DEFAULT 'portal',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value'
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_portal_requests_at ON portal_requests(at);");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_cards (
                proposal_id    TEXT PRIMARY KEY,
                read_id        INTEGER NOT NULL,
                kind           TEXT NOT NULL,
                course         TEXT NOT NULL DEFAULT '',
                title          TEXT NOT NULL,
                activity       TEXT NULL,
                due            TEXT NULL,
                due_time       TEXT NULL,
                end_time       TEXT NULL,
                old_due        TEXT NULL,
                old_time       TEXT NULL,
                status         TEXT NULL,
                updated_at     TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'main',
                author         TEXT NOT NULL DEFAULT 'portal',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value'
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_portal_cards_read ON portal_cards(read_id);");
    }

    /// <summary>Design 11 (F3): one row per mail read and one per mail read in it; the body stays in the raw zone.</summary>
    /// <summary>
    /// Design 06, 6.4: a review point has exactly one passage (review_item_id), the vector table for search by
    /// meaning (empty until an embedding model exists), and the link from raw material to its proposal. Old rows stay.
    /// </summary>
    /// <summary>Design 28, 5: important senders. Eight columns on the mail ledger and one index; old rows are not filled in.</summary>
    // a v10 index rebuilt on a v19 file (selftest "knowledge: ... a v10 index is rebuilt") meets the columns already there
    private static void Step19ImportantSenders(SqliteConnection conn)
    {
        var have = Columns(conn, "mail_messages");
        foreach (var (name, type) in new[]
        {
            ("imp_sender", "TEXT NULL"), ("imp_topic", "TEXT NULL"), ("imp_topic_by", "TEXT NULL"),
            ("link_hosts", "TEXT NOT NULL DEFAULT '[]'"), ("summary", "TEXT NULL"), ("summary_lang", "TEXT NULL"),
            ("digest_model", "TEXT NULL"), ("digest_tries", "INTEGER NOT NULL DEFAULT 0"),
        })
            if (!have.Contains(name)) Exec(conn, $"ALTER TABLE mail_messages ADD COLUMN {name} {type};");
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_mail_messages_imp ON mail_messages(imp_sender);");
    }

    /// <summary>Design 26, 5: the class link of a calendar block (an http or https address). Old rows stay NULL.</summary>
    private static void Step20ScheduleLink(SqliteConnection conn)
    {
        if (!Columns(conn, "schedule_blocks").Contains("link")) Exec(conn, "ALTER TABLE schedule_blocks ADD COLUMN link TEXT NULL;");
    }

    /// <summary>
    /// Design 32 (1-5): the saved conversations with the assistant, one row per conversation and one per message. A log of this
    /// computer like search_history, so no provenance columns: the role says who wrote a row. Nothing here is cited or indexed.
    /// </summary>
    private static void Step21Conversations(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS conversations (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                title       TEXT NOT NULL,
                title_by    TEXT NOT NULL,
                created_at  TEXT NOT NULL,
                updated_at  TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_conversations_updated ON conversations(updated_at);
            CREATE TABLE IF NOT EXISTS conversation_messages (
                id               INTEGER PRIMARY KEY AUTOINCREMENT,
                conversation_id  INTEGER NOT NULL,
                seq              INTEGER NOT NULL,
                role             TEXT NOT NULL,
                text             TEXT NOT NULL,
                extra            TEXT NULL,
                created_at       TEXT NOT NULL,
                starred          INTEGER NOT NULL DEFAULT 0,
                note             TEXT NULL,
                note_at          TEXT NULL,
                UNIQUE (conversation_id, seq)
            );
            CREATE INDEX IF NOT EXISTS idx_conversation_messages_starred ON conversation_messages(id) WHERE starred = 1;
            """);
    }

    /// <summary>
    /// A test data folder made while step 21 was still empty (design 52, section 4) is past 21 without the two tables; they are made
    /// once here. A file with the tables is only read, so this also works on a file that cannot be written.
    /// </summary>
    internal static void EnsureConversations(SqliteConnection conn)
    {
        if (Columns(conn, "conversation_messages").Count > 0) return;
        Step21Conversations(conn);
    }

    /// <summary>
    /// Design 45, 1-3 R6: a reminder sent as a Windows notification is kept by key, so a restart does not send it again. A key
    /// can now be sent and not dismissed, so the table is built again with both times optional; the dismissals are copied over.
    /// </summary>
    private static void Step22ReminderNotified(SqliteConnection conn)
    {
        var columns = Columns(conn, "reminder_log");
        if (columns.Contains("notified_at")) return;
        if (columns.Count == 0)
        {
            Exec(conn, """
                CREATE TABLE IF NOT EXISTS reminder_log (
                    key           TEXT PRIMARY KEY,
                    dismissed_at  TEXT NULL,
                    notified_at   TEXT NULL
                );
                """);
            return;
        }

        Exec(conn, """
            CREATE TABLE reminder_log_v22 (
                key           TEXT PRIMARY KEY,
                dismissed_at  TEXT NULL,
                notified_at   TEXT NULL
            );
            INSERT INTO reminder_log_v22 (key, dismissed_at) SELECT key, dismissed_at FROM reminder_log;
            DROP TABLE reminder_log;
            ALTER TABLE reminder_log_v22 RENAME TO reminder_log;
            """);
    }

    /// <summary>Design 52, section 4: spare. Stays empty if nobody needs it; numbers are never taken back.</summary>
    private static void Step23Spare(SqliteConnection conn)
    {
    }

    /// <summary>
    /// Post-course stage 2 (design 46; 2-1, 2-3, 2-4 and design 55 share this number, design 52 section 4). Until the stage is
    /// merged its tables may still grow here, so a test data folder made before a merge is made again after it.
    /// 2-3 R1: a material's file size and SHA-256 when it was read; older rows stay NULL until the file is first seen.
    /// 2-3 R4: a review point the new version has on another page keeps the page it was on (was_page); one the new version
    /// does not have is marked (not_found), never removed.
    /// </summary>
    private static void Step24FindBetter(SqliteConnection conn)
    {
        var have = Columns(conn, "kb_documents");
        if (!have.Contains("bytes")) Exec(conn, "ALTER TABLE kb_documents ADD COLUMN bytes INTEGER NULL;");
        if (!have.Contains("sha256")) Exec(conn, "ALTER TABLE kb_documents ADD COLUMN sha256 TEXT NULL;");
        // design 55, R22: 0 keeps a material for the models on this computer; everything stored before may be read by a cloud model
        if (!have.Contains("cloud")) Exec(conn, "ALTER TABLE kb_documents ADD COLUMN cloud INTEGER NOT NULL DEFAULT 1;");

        var review = Columns(conn, "review_items");
        if (!review.Contains("was_page")) Exec(conn, "ALTER TABLE review_items ADD COLUMN was_page INTEGER NULL;");
        if (!review.Contains("not_found")) Exec(conn, "ALTER TABLE review_items ADD COLUMN not_found INTEGER NOT NULL DEFAULT 0;");

        // design 55, section 4: the files of the mails, one row per file of a mail; the content, once taken, is under mail-files
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS mail_files (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                mail_key       TEXT NOT NULL,
                ord            INTEGER NOT NULL,
                name           TEXT NOT NULL,
                kind           TEXT NOT NULL,
                bytes          INTEGER NOT NULL DEFAULT 0,
                in_text        INTEGER NOT NULL DEFAULT 0,
                state          TEXT NOT NULL DEFAULT 'listed',
                reason         TEXT NULL,
                sha256         TEXT NULL,
                path           TEXT NULL,
                taken_at       TEXT NULL,
                dates_found    INTEGER NULL,
                partition      TEXT NOT NULL DEFAULT 'raw',
                author         TEXT NOT NULL DEFAULT 'mail',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'original',
                UNIQUE (mail_key, ord)
            );
            CREATE INDEX IF NOT EXISTS idx_mail_files_sha ON mail_files(sha256);
            CREATE INDEX IF NOT EXISTS idx_mail_files_path ON mail_files(path);
            """);
        // design 46, 2-4 R6: the terms of the textbooks. source: 0 glossary, 1 sentence, 2 index; said_*: the translation of one, asked for once
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS terms (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                doc_id         INTEGER NOT NULL,
                word           TEXT NOT NULL,
                form           TEXT NOT NULL,
                brief          TEXT NOT NULL DEFAULT '',
                meaning        TEXT NOT NULL,
                page           INTEGER NOT NULL,
                source         INTEGER NOT NULL,
                said_word      TEXT NULL,
                said_form      TEXT NULL,
                said_meaning   TEXT NULL,
                said_lang      TEXT NULL,
                said_model     TEXT NULL,
                partition      TEXT NOT NULL DEFAULT 'kb',
                author         TEXT NOT NULL DEFAULT 'book',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'original'
            );
            CREATE INDEX IF NOT EXISTS idx_terms_form ON terms(form);
            CREATE INDEX IF NOT EXISTS idx_terms_brief ON terms(brief);
            CREATE INDEX IF NOT EXISTS idx_terms_doc ON terms(doc_id);
            """);
        if (Columns(conn, "mail_messages") is { Count: > 0 } mail)
        {
            if (!mail.Contains("sender_flag")) Exec(conn, "ALTER TABLE mail_messages ADD COLUMN sender_flag TEXT NULL;");
            if (!mail.Contains("marked")) Exec(conn, "ALTER TABLE mail_messages ADD COLUMN marked TEXT NULL;");
            // design 55, R15, R16: where the card's date came from when a file of the mail gave it (JSON, MailFileDate)
            if (!mail.Contains("date_from")) Exec(conn, "ALTER TABLE mail_messages ADD COLUMN date_from TEXT NULL;");
            // design 55, R26: the mail's cloud-drive links (JSON, MailCloudLink); cleared with the mail's text (ruling ㉞)
            if (!mail.Contains("cloud_links")) Exec(conn, "ALTER TABLE mail_messages ADD COLUMN cloud_links TEXT NULL;");
        }
    }

    /// <summary>
    /// Design 47, 3-1: practice rounds and the questions answered in them; <c>kind</c> 'reading' (3-2, R5) for the few asked right after an
    /// explanation, which are not a round. Also run by <see cref="PracticeStore"/> when it opens: a data
    /// folder used with a build from before this step was filled in has passed number 25 already.
    /// </summary>
    internal static void Step25Practice(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS practice_rounds (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                path        TEXT NOT NULL,
                sha256      TEXT NOT NULL DEFAULT '',
                title       TEXT NOT NULL,
                kind        TEXT NOT NULL DEFAULT 'round',
                started_at  TEXT NOT NULL,
                finished_at TEXT NULL
            );
            """);
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS practice_items (
                id       INTEGER PRIMARY KEY AUTOINCREMENT,
                round_id INTEGER NOT NULL,
                page     INTEGER NOT NULL,
                kind     TEXT NOT NULL,
                question TEXT NOT NULL,
                options  TEXT NOT NULL DEFAULT '[]',
                answer   TEXT NOT NULL,
                quote    TEXT NOT NULL,
                given    TEXT NOT NULL DEFAULT '',
                result   TEXT NOT NULL,
                own_call INTEGER NOT NULL DEFAULT 0,
                bad      INTEGER NOT NULL DEFAULT 0,
                seconds  INTEGER NOT NULL DEFAULT 0,
                made_by  TEXT NOT NULL DEFAULT 'program'
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_practice_rounds_path ON practice_rounds(path);");
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_practice_items_round ON practice_items(round_id);");
    }

    /// <summary>
    /// Design 47, 3-3 R8: quick cards. <c>pair_*</c> hold the second word of a comparison with its own page and sentence. Also run by
    /// <see cref="CardStore"/> when it opens: a data folder used with a build from before this step was filled in has passed number 26 already.
    /// </summary>
    internal static void Step26Cards(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS cards (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                path       TEXT NOT NULL,
                sha256     TEXT NOT NULL DEFAULT '',
                title      TEXT NOT NULL,
                page       INTEGER NOT NULL,
                term       TEXT NOT NULL,
                line       TEXT NOT NULL,
                quote      TEXT NOT NULL,
                hint       TEXT NOT NULL DEFAULT '',
                pair_of    TEXT NULL,
                pair_page  INTEGER NOT NULL DEFAULT 0,
                pair_quote TEXT NOT NULL DEFAULT '',
                state      TEXT NOT NULL DEFAULT 'new',
                edited     INTEGER NOT NULL DEFAULT 0,
                made_by    TEXT NOT NULL DEFAULT 'program',
                created_at TEXT NOT NULL
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_cards_path ON cards(path);");
    }

    /// <summary>
    /// Post-course stage 4 (design 48; 4-10, 4-4 and 4-5 share this number, design 52 section 4). Until the stage is merged its
    /// columns may still grow here, so a test data folder made before a merge is made again after it.
    /// 4-10 R1: a calendar entry's place in its own column. The place an older entry carries at the end of its title
    /// ("…（地点：X）", "… (place: X)", <see cref="PlannerTools.SplitPlace"/>) is taken off into it, archived rows too; a title it
    /// cannot split stays as it is. The step runs once (user_version), so nothing is split twice.
    /// </summary>
    private static void Step27SchedulePlace(SqliteConnection conn)
    {
        if (Columns(conn, "schedule_blocks").Contains("place")) return;
        Exec(conn, "ALTER TABLE schedule_blocks ADD COLUMN place TEXT NULL;");

        var split = new List<(long Id, string Title, string Place)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT id, title FROM schedule_blocks;";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(1)) continue;
                var (title, place) = PlannerTools.SplitPlace(reader.GetString(1));
                if (place is not null && title.Length > 0) split.Add((reader.GetInt64(0), title, place));
            }
        }

        foreach (var (id, title, place) in split)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE schedule_blocks SET title = $t, place = $p WHERE id = $id;";
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$p", place);
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Post-course 4-3 (design 48, R1): the rows a confirmed proposal wrote and how each looked right after, so the group can be taken
    /// back; and when it was. A proposal confirmed before this step has no rows here and no undo (R8).
    /// </summary>
    private static void Step28ProposalWrites(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS proposal_writes (
                proposal_id TEXT NOT NULL,
                ord         INTEGER NOT NULL,
                table_name  TEXT NOT NULL,
                row_id      INTEGER NOT NULL,
                op          TEXT NOT NULL,
                copy_id     INTEGER NULL,
                after       TEXT NOT NULL,
                PRIMARY KEY (proposal_id, ord)
            );
            """);
        if (!Columns(conn, "proposals").Contains("undone_at")) Exec(conn, "ALTER TABLE proposals ADD COLUMN undone_at TEXT NULL;");
    }

    /// <summary>Design 52, section 4: kept for 4-9 (post-course stage 4, tf/post-s4b). Empty here; the real step takes its place when that line is merged.</summary>
    private static void Step29KeptFor49(SqliteConnection conn)
    {
    }

    /// <summary>
    /// Design 48. 4-6 d: what the model or the rule took a mail from an unknown sender for (<see cref="MailGuess"/>); NULL: not looked at.
    /// 4-5 R1: the class link a portal item and a task carry.
    /// </summary>
    private static void Step30MailTagAndLinks(SqliteConnection conn)
    {
        foreach (var (table, column) in new[] { ("mail_messages", "guess"), ("portal_events", "link"), ("tasks", "link") })
            if (Columns(conn, table) is { Count: > 0 } have && !have.Contains(column)) Exec(conn, $"ALTER TABLE {table} ADD COLUMN {column} TEXT NULL;");
    }

    /// <summary>
    /// Post-course 4-4 (design 48, R9): what a calendar entry is (<see cref="ScheduleCategory"/>). Old entries stay without one: nothing is
    /// guessed from a title. Design 52 had it share step 27, but test folders are at 27 already, so it takes the first number no other line has.
    /// </summary>
    private static void Step31ScheduleCategory(SqliteConnection conn)
    {
        if (!Columns(conn, "schedule_blocks").Contains("category")) Exec(conn, "ALTER TABLE schedule_blocks ADD COLUMN category TEXT NULL;");
    }

    /// <summary>Global search (三层规划 十.2): the terms searched recently, on this computer only.</summary>
    private static void Step18SearchHistory(SqliteConnection conn)
    {
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS search_history (
                term TEXT PRIMARY KEY,
                at   TEXT NOT NULL
            );
            """);
    }

    private static void Step17KnowledgeIndex(SqliteConnection conn)
    {
        if (!Columns(conn, "kb_passages").Contains("review_item_id"))
            Exec(conn, "ALTER TABLE kb_passages ADD COLUMN review_item_id INTEGER NULL;");
        Exec(conn, "CREATE UNIQUE INDEX IF NOT EXISTS idx_kb_passages_review ON kb_passages(review_item_id) WHERE review_item_id IS NOT NULL;");
        Exec(conn, """
            CREATE TABLE IF NOT EXISTS kb_vectors (
                passage_id INTEGER PRIMARY KEY REFERENCES kb_passages(id),
                model      TEXT NOT NULL,
                dim        INTEGER NOT NULL,
                vector     BLOB NOT NULL,
                created_at TEXT NOT NULL
            );
            """);
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_kb_vectors_model ON kb_vectors(model);");
        if (!Columns(conn, "raw_artifacts").Contains("proposal_id"))
            Exec(conn, "ALTER TABLE raw_artifacts ADD COLUMN proposal_id TEXT NULL;");
        Exec(conn, "CREATE INDEX IF NOT EXISTS idx_raw_proposal ON raw_artifacts(proposal_id);");
        Exec(conn, "UPDATE kb_documents SET source_ref = name WHERE source_ref IS NULL AND name LIKE 'raw:%';");
    }

    private static void Step16MailLog(SqliteConnection conn) => Exec(conn, """
        CREATE TABLE IF NOT EXISTS mail_reads (
            id            INTEGER PRIMARY KEY AUTOINCREMENT,
            trigger       TEXT NOT NULL,
            started_at    TEXT NOT NULL,
            finished_at   TEXT NULL,
            new_mails     INTEGER NOT NULL DEFAULT 0,
            already_read  INTEGER NOT NULL DEFAULT 0,
            cards         INTEGER NOT NULL DEFAULT 0,
            routine       INTEGER NOT NULL DEFAULT 0,
            promo         INTEGER NOT NULL DEFAULT 0,
            unreadable    INTEGER NOT NULL DEFAULT 0,
            left_out      INTEGER NOT NULL DEFAULT 0,
            trouble       TEXT NOT NULL DEFAULT 'none',
            sources       TEXT NOT NULL DEFAULT '[]',
            failure       TEXT NULL,
            partition TEXT NOT NULL DEFAULT 'main', author TEXT NOT NULL DEFAULT 'mail',
            source_ref TEXT NULL, representation TEXT NOT NULL DEFAULT 'value'
        );
        CREATE INDEX IF NOT EXISTS idx_mail_reads_started ON mail_reads(started_at);
        CREATE TABLE IF NOT EXISTS mail_messages (
            key            TEXT PRIMARY KEY,
            read_id        INTEGER NOT NULL,
            artifact_id    TEXT NULL,
            source_kind    TEXT NOT NULL,
            mailbox        TEXT NOT NULL DEFAULT '',
            folder         TEXT NOT NULL DEFAULT '',
            subject        TEXT NOT NULL DEFAULT '',
            sender_name    TEXT NOT NULL DEFAULT '',
            sender_address TEXT NOT NULL DEFAULT '',
            sent_at        TEXT NULL,
            preview        TEXT NOT NULL DEFAULT '',
            attachments    TEXT NOT NULL DEFAULT '[]',
            was_html       INTEGER NOT NULL DEFAULT 0,
            truncated      INTEGER NOT NULL DEFAULT 0,
            label          TEXT NOT NULL,
            category       TEXT NOT NULL DEFAULT 'notice',
            found_date     TEXT NULL,
            found_clock    TEXT NULL,
            found_end      TEXT NULL,
            found_place    TEXT NULL,
            evidence       TEXT NULL,
            time_kind      TEXT NOT NULL DEFAULT 'none',
            proposed_date  TEXT NULL,
            proposed_start TEXT NULL,
            proposed_end   TEXT NULL,
            proposal_id    TEXT NULL,
            skip_reason    TEXT NULL,
            partition TEXT NOT NULL DEFAULT 'main', author TEXT NOT NULL DEFAULT 'mail',
            source_ref TEXT NULL, representation TEXT NOT NULL DEFAULT 'value'
        );
        CREATE INDEX IF NOT EXISTS idx_mail_messages_read ON mail_messages(read_id);
        CREATE INDEX IF NOT EXISTS idx_mail_messages_proposal ON mail_messages(proposal_id);
        """);

    /// <summary>Design 12 (R6): the reminders the student closed, by key only; a ledger like ingested_messages.</summary>
    private static void Step15ReminderLog(SqliteConnection conn) => Exec(conn, """
        CREATE TABLE IF NOT EXISTS reminder_log (
            key           TEXT PRIMARY KEY,
            dismissed_at  TEXT NOT NULL
        );
        """);

    /// <summary>
    /// Design 03 (F3, F4): each portal event keeps its own identity, the portal's last date and time, the
    /// student's decision and when it went missing; each portal card keeps its state and its event. Two small
    /// tables for later steps (pages kept, a few remembered values). Old keys get the "t:" prefix of a
    /// title key, the event type leaves the status column, and old cards take their state from the gate.
    /// </summary>
    private static void Step14PortalFlow(SqliteConnection conn)
    {
        var events = Columns(conn, "portal_events");
        foreach (var (name, type) in new[]
                 {
                     ("due_time", "TEXT NULL"), ("event_type", "TEXT NULL"), ("course_ref", "TEXT NULL"), ("decision", "TEXT NULL"),
                     ("decided_due", "TEXT NULL"), ("decided_time", "TEXT NULL"), ("decided_at", "TEXT NULL"),
                     ("missing_since", "TEXT NULL"), ("submitted_offered", "INTEGER NOT NULL DEFAULT 0"),
                 })
            if (!events.Contains(name)) Exec(conn, $"ALTER TABLE portal_events ADD COLUMN {name} {type};");

        var cards = Columns(conn, "portal_cards");
        foreach (var (name, type) in new[]
                 {
                     ("event_id", "INTEGER NULL"), ("state", "TEXT NOT NULL DEFAULT 'waiting'"), ("reason", "TEXT NULL"),
                     ("decided_at", "TEXT NULL"), ("binned_at", "TEXT NULL"), ("note", "TEXT NULL"),
                     ("mine_due", "TEXT NULL"), ("mine_time", "TEXT NULL"),
                 })
            if (!cards.Contains(name)) Exec(conn, $"ALTER TABLE portal_cards ADD COLUMN {name} {type};");

        var reads = Columns(conn, "portal_reads");
        foreach (var (name, type) in new[]
                 {
                     ("trigger", "TEXT NOT NULL DEFAULT 'manual'"), ("declined", "INTEGER NOT NULL DEFAULT 0"),
                     ("skipped_overdue", "INTEGER NOT NULL DEFAULT 0"), ("skipped_submitted", "INTEGER NOT NULL DEFAULT 0"),
                     ("withdrawn", "INTEGER NOT NULL DEFAULT 0"), ("gone_held", "INTEGER NOT NULL DEFAULT 0"),
                     ("covered_from", "TEXT NULL"), ("covered_to", "TEXT NULL"),
                 })
            if (!reads.Contains(name)) Exec(conn, $"ALTER TABLE portal_reads ADD COLUMN {name} {type};");

        Exec(conn, """
            CREATE TABLE IF NOT EXISTS portal_pages (
                raw_id         INTEGER PRIMARY KEY,
                site_id        INTEGER NULL,
                path           TEXT NOT NULL,
                first_read_id  INTEGER NOT NULL,
                last_read_id   INTEGER NOT NULL,
                last_read_at   TEXT NOT NULL,
                binned_at      TEXT NULL,
                partition      TEXT NOT NULL DEFAULT 'raw',
                author         TEXT NOT NULL DEFAULT 'portal',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'text'
            );
            CREATE TABLE IF NOT EXISTS portal_state (
                key            TEXT PRIMARY KEY,
                value          TEXT NOT NULL,
                updated_at     TEXT NOT NULL,
                partition      TEXT NOT NULL DEFAULT 'main',
                author         TEXT NOT NULL DEFAULT 'portal',
                source_ref     TEXT NULL,
                representation TEXT NOT NULL DEFAULT 'value'
            );
            CREATE INDEX IF NOT EXISTS idx_portal_cards_event ON portal_cards(event_id, state);
            """);

        // the old keys were course|kind|title: they become title keys, and the event type stops living in status
        Exec(conn, "UPDATE portal_events SET key = 't:' || key WHERE substr(key, 2, 1) <> ':';");
        Exec(conn, "UPDATE portal_events SET status = NULL;");
        Exec(conn, """
            UPDATE portal_cards SET state = CASE
                (SELECT status FROM proposals WHERE proposals.id = portal_cards.proposal_id)
                WHEN 'Pending' THEN 'waiting' WHEN 'Approved' THEN 'confirmed' ELSE 'dropped' END;
            """);
        Exec(conn, """
            INSERT OR IGNORE INTO portal_pages(raw_id, path, first_read_id, last_read_id, last_read_at)
            SELECT id, '', 0, 0, fetched_at FROM raw_artifacts WHERE kind = 'portal' AND status <> 'accepted';
            """);
    }

    // ---------- helpers ----------

    private static HashSet<string> Columns(SqliteConnection conn, string table)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) set.Add(reader.GetString(1));
        return set;
    }

    private static void Exec(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
