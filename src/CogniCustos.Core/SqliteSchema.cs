using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>
/// The database was written by a newer build than this one: it is left untouched, and the app says so in
/// one sentence instead of failing at start-up (01 section 6).
/// </summary>
public sealed class DatabaseTooNewException(int found, int supported)
    : InvalidOperationException($"database schema v{found} is newer than this build (v{supported})")
{
    public int Found { get; } = found;

    public int Supported { get; } = supported;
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
    public const int Version = 20;

    public static void EnsureUpgraded(SqliteConnection conn)
    {
        var version = UserVersion(conn);
        if (version > Version) throw new DatabaseTooNewException(version, Version);

        if (version == Version) return;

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
