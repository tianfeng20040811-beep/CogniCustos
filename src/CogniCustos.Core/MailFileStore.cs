using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace CogniCustos.Core;

/// <summary>Design 55, section 4: where one file of a mail stands.</summary>
public enum MailFileState
{
    /// <summary>Still in the mail: only its name and size are known here.</summary>
    Listed,
    /// <summary>Taken out: the file is under mail-files.</summary>
    Taken,
    /// <summary>Not taken, by R6 or R7; <see cref="MailFile.Reason"/> says why.</summary>
    Refused,
    /// <summary>Only the name is left in the mail (R6: deleted or detached by the mail program, or packed by Outlook).</summary>
    Gone,
}

/// <summary>Design 55, section 4: one file of one mail as the program keeps it.</summary>
/// <param name="Ord">Its place among the mail's files (<see cref="MailPart.Index"/>).</param>
/// <param name="Reason">For a refused or gone file: program, macros, unknown, too_large, mismatch, packed.</param>
/// <param name="Path">Relative to the mail-files folder; null until taken. Several rows share one path when the content is the same (R10).</param>
/// <param name="SourceRef">How to open the mail again (R27): "eml:&lt;path&gt;", "mbox:&lt;mailbox file&gt;" (found by the Message-ID in the
/// key), or "mbox:&lt;mailbox file&gt;|from|to" for a mail without one.</param>
public sealed record MailFile(long Id, string MailKey, int Ord, string Name, MailFileKind Kind, long Bytes, bool InText,
    MailFileState State, string? Reason, string? Sha256, string? Path, DateTimeOffset? TakenAt, int? DatesFound, string? SourceRef);

/// <summary>
/// One row of the "Files from mail" list (design 55, section 2): a taken file, the newest mail it came in (subject, sender, when it
/// was sent, the course code in its subject) and how many mails carry the same content (R10).
/// </summary>
public sealed record MailFileListed(MailFile File, string Subject, string Sender, DateTimeOffset? Sent, string? Course, int Mails);

/// <summary>R29: the files a clear takes (each content once) and their size; <paramref name="Kept"/>: those that stay, being in the knowledge base.</summary>
public sealed record MailFilesClear(int Files, long Bytes, int Kept);

/// <summary>What one "take it out" did.</summary>
public enum MailTakeOutcome
{
    Taken,
    /// <summary>It was already here; nothing was read.</summary>
    AlreadyTaken,
    /// <summary>R6, R7: not taken (too large, or the content is not what the name says).</summary>
    Refused,
    /// <summary>The mail holds only the name now (M12, first sentence).</summary>
    Gone,
    /// <summary>The mail is no longer where it was read (M12, second sentence); the row stays listed.</summary>
    MailMissing,
    /// <summary>The disk would not take the file (full, read-only, in use); the row stays listed.</summary>
    Failed,
    /// <summary>The mail ends inside this file (only partly downloaded): half a file is not kept; the row stays listed (review 12-23).</summary>
    Cut,
    /// <summary>Another program has the mail file to itself for now; the row stays listed (review 12-23).</summary>
    Busy,
    /// <summary>Design 44: the mail account it came from is no longer in Settings; the row stays listed, as with the four below.</summary>
    AccountGone,
    /// <summary>The account has no app password this computer can use.</summary>
    NoPassword,
    SignInFailed,
    /// <summary>The mail server did not answer, or stopped answering.</summary>
    Unreachable,
    CertificateBad,
    /// <summary>No such row.</summary>
    NotFound,
}

/// <summary>
/// Design 55, R3, R4: what one read may take out by itself: 10 files a mail, 100 MB and 60 seconds a read, and nothing more once
/// the files kept reach 500 MB. A file past it stays listed (R2); that is not an error. A new one for each read.
/// </summary>
public sealed class MailFileAllowance
{
    public const int FilesPerMailLimit = 10;
    public const long BytesPerReadLimit = 100L * 1024 * 1024;
    public const long BytesKeptLimit = 500L * 1024 * 1024;

    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long? _keptAtStart;

    public int FilesPerMail { get; init; } = FilesPerMailLimit;
    public long BytesPerRead { get; init; } = BytesPerReadLimit;
    public long BytesKept { get; init; } = BytesKeptLimit;
    public TimeSpan TimePerRead { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Bytes taken out by this read.</summary>
    public long Taken { get; private set; }

    /// <summary>R4: the files kept had reached <see cref="BytesKept"/> when this read wanted another.</summary>
    public bool Full { get; private set; }

    /// <summary>Whether a file of this size may be taken now; the clock starts at the first file of the read.</summary>
    internal bool Allows(long bytes, Func<long> kept)
    {
        _keptAtStart ??= kept();
        if (!_clock.IsRunning) _clock.Start();
        if (_keptAtStart.Value + Taken >= BytesKept)
        {
            Full = true;
            return false;
        }

        return _clock.Elapsed < TimePerRead && Taken + bytes <= BytesPerRead;
    }

    internal void Took(long bytes) => Taken += bytes;

    /// <summary>What is left of the read's time for files; a file coming over the network is cut off when it is over (design 55, section 7).</summary>
    internal TimeSpan Left => TimePerRead - _clock.Elapsed;
}

/// <summary>
/// Design 55, R9–R13, R27, R28: takes files out of mails into &lt;data&gt;/mail-files/&lt;course code or sender&gt;/, one copy per
/// content, marked as coming from the internet, and keeps the mail_files rows. Never opens, runs or fetches a file.
/// </summary>
public sealed class MailFileStore
{
    public const string FolderName = "mail-files";

    /// <summary>R12: a file is written here first and moved only when it is whole and its first bytes agree with its name.</summary>
    public const string IncomingFolder = ".incoming";

    /// <summary>R8: a picture inside the mail's text is listed from this size on; smaller ones are logos in a signature.</summary>
    public const int MinTextPictureWidth = 400;

    public const int MinTextPictureHeight = 200;

    private readonly string _connectionString;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _taking = new();

    public MailFileStore(string dbPath, string root, Func<DateTimeOffset>? clock = null)
    {
        var full = System.IO.Path.GetFullPath(dbPath);
        var dir = System.IO.Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = full }.ToString();
        Root = System.IO.Path.GetFullPath(root);
        _clock = clock ?? (() => DateTimeOffset.Now);
        using var conn = Open();
        SqliteSchema.EnsureUpgraded(conn);
    }

    /// <summary>The mail-files folder.</summary>
    public string Root { get; }

    /// <summary>
    /// The mailbox files a Thunderbird mail may have been moved to after it was read (the folders switched on); a mail no longer in
    /// its own mailbox is looked for there by its Message-ID.
    /// </summary>
    public Func<IReadOnlyList<string>> OtherMailboxes { get; set; } = () => [];

    /// <summary>Design 44: how a file is taken out of a mail in an account on the network, over a connection of its own; null: not wired.</summary>
    public IRemoteMails? Remote { get; set; }

    /// <summary>The file on this computer, or null when the row has none.</summary>
    public string? FullPath(MailFile file) => file.Path is { Length: > 0 } p ? System.IO.Path.Combine(Root, p) : null;

    /// <summary>R12: what an interrupted take left behind goes at start-up. Never fails.</summary>
    public void ClearIncoming()
    {
        try
        {
            var incoming = System.IO.Path.Combine(Root, IncomingFolder);
            if (Directory.Exists(incoming)) Directory.Delete(incoming, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a file still open elsewhere stays until the next start; starting must not fail on it
        }
    }

    // ---------- listing ----------

    /// <summary>R8: whether a picture inside the mail's text is listed. A size that cannot be read counts as shown: nothing is lost.</summary>
    public static bool Shown(MailPart part) =>
        !part.InText || part.Width <= 0 || part.Height <= 0 || (part.Width >= MinTextPictureWidth && part.Height >= MinTextPictureHeight);

    /// <summary>
    /// Writes the files of one mail as found by <see cref="MailParts.List"/>: each is listed, refused (R6) or gone; a logo in a
    /// signature is left out (R8). A mail read again keeps what was decided before: a taken file stays taken, and one refused for
    /// its content stays refused. <paramref name="sourceRef"/> is how to open the mail again.
    /// </summary>
    public IReadOnlyList<MailFile> Record(string mailKey, string? sourceRef, IReadOnlyList<MailPart> parts)
    {
        using (var conn = Open())
        using (var tx = conn.BeginTransaction())
        {
            var before = Query(conn, tx, "WHERE mail_key = $k", ("$k", mailKey)).ToDictionary(f => f.Ord);
            foreach (var part in parts.Where(Shown))
            {
                var (state, reason) = Verdict(part);
                if (before.TryGetValue(part.Index, out var old)
                    && (old.State == MailFileState.Taken || (old.State == MailFileState.Refused && old.Reason == "mismatch")))
                    (state, reason) = (old.State, old.Reason);

                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO mail_files (mail_key, ord, name, kind, bytes, in_text, state, reason, source_ref)
                    VALUES ($k, $o, $n, $kind, $b, $t, $s, $r, $ref)
                    ON CONFLICT (mail_key, ord) DO UPDATE SET
                        name = excluded.name, kind = excluded.kind, in_text = excluded.in_text, state = excluded.state,
                        reason = excluded.reason, source_ref = COALESCE(excluded.source_ref, mail_files.source_ref),
                        bytes = CASE WHEN mail_files.state = 'taken' THEN mail_files.bytes ELSE excluded.bytes END;
                    """;
                var name = MailFileRules.SafeName(part.Name);
                cmd.Parameters.AddWithValue("$k", mailKey);
                cmd.Parameters.AddWithValue("$o", part.Index);
                cmd.Parameters.AddWithValue("$n", name);
                cmd.Parameters.AddWithValue("$kind", MailFileRules.KindOf(name).ToString().ToLowerInvariant());
                cmd.Parameters.AddWithValue("$b", part.Bytes);
                cmd.Parameters.AddWithValue("$t", part.InText ? 1 : 0);
                cmd.Parameters.AddWithValue("$s", Word(state));
                if (state == MailFileState.Listed && part.Cut) reason = CutShort;
                cmd.Parameters.AddWithValue("$r", (object?)reason ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ref", (object?)sourceRef ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }

            tx.Commit();
        }

        return OfMail(mailKey);
    }

    /// <summary>
    /// A listed file whose mail ended before it did (only partly downloaded): its size is not the whole one, so when the mail is there
    /// in full later, the file is known by its name and place (review 12-23).
    /// </summary>
    private const string CutShort = "cut";

    private static (MailFileState State, string? Reason) Verdict(MailPart part) => MailFileRules.Judge(part) switch
    {
        MailFileVerdict.Take => (MailFileState.Listed, null),
        MailFileVerdict.Program => (MailFileState.Refused, "program"),
        MailFileVerdict.Macros => (MailFileState.Refused, "macros"),
        MailFileVerdict.Unknown => (MailFileState.Refused, "unknown"),
        MailFileVerdict.TooLarge => (MailFileState.Refused, "too_large"),
        _ => (MailFileState.Gone, part.Type == "application/ms-tnef" ? "packed" : null),
    };

    /// <summary>The files of one mail in their order. A taken file the student deleted is listed again (R28).</summary>
    public IReadOnlyList<MailFile> OfMail(string mailKey) => Checked(Read("WHERE mail_key = $k ORDER BY ord", ("$k", mailKey)));

    /// <summary>Design 61, R1: every file of every mail, to find the one a sentence names.</summary>
    public IReadOnlyList<MailFile> All() => Checked(Read("ORDER BY mail_key, ord"));

    /// <summary>Every file taken out, newest first (the "Files from mail" list). A file the student deleted drops out (R28).</summary>
    public IReadOnlyList<MailFile> Taken() =>
        Checked(Read("WHERE state = 'taken' ORDER BY taken_at DESC, id DESC")).Where(f => f.State == MailFileState.Taken).ToList();

    public MailFile? Get(long id) => Checked(Read("WHERE id = $id", ("$id", id))).FirstOrDefault();

    /// <summary>
    /// R22: the attachment's own name for a file kept at <paramref name="below"/> (its path below mail-files), from the newest mail
    /// that carried it; null when no taken file is kept there. The file itself may be "name (2).pdf" when two shared a folder.
    /// </summary>
    public string? NameAt(string below)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM mail_files WHERE state = 'taken' AND (path = $a OR path = $b) ORDER BY taken_at DESC, id DESC LIMIT 1;";
        cmd.Parameters.AddWithValue("$a", below.Replace('/', '\\'));
        cmd.Parameters.AddWithValue("$b", below.Replace('\\', '/'));
        return cmd.ExecuteScalar() as string;
    }

    /// <summary>R4: how much the taken files hold, each content once.</summary>
    public long TakenBytes()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(b), 0) FROM (SELECT MAX(bytes) AS b FROM mail_files WHERE state = 'taken' GROUP BY path);";
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // ---------- the list, removing one, clearing all ----------

    /// <summary>
    /// The "Files from mail" list, newest first: each content once (R10) with the newest mail it came in. A file the student
    /// deleted drops out (R28).
    /// </summary>
    public IReadOnlyList<MailFileListed> Listed()
    {
        var taken = Taken();
        if (taken.Count == 0) return [];
        var mails = new Dictionary<string, (string Subject, string Sender, DateTimeOffset? Sent)>(StringComparer.Ordinal);
        using (var conn = Open())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT m.key, m.subject, m.sender_name, m.sender_address, m.sent_at FROM mail_messages m
                WHERE m.key IN (SELECT mail_key FROM mail_files WHERE state = 'taken');
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var sender = r.GetString(2).Trim() is { Length: > 0 } name ? name : r.GetString(3);
                DateTimeOffset? sent = !r.IsDBNull(4) && DateTimeOffset.TryParse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
                    ? at : null;
                mails[r.GetString(0)] = (r.GetString(1), sender, sent);
            }
        }

        return taken.GroupBy(f => f.Path ?? "#" + f.Id.ToString(CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var newest = g.First();
                var (subject, sender, sent) = mails.TryGetValue(newest.MailKey, out var mail) ? mail : (string.Empty, string.Empty, null);
                return new MailFileListed(newest, subject, sender, sent, CourseCodes.First(subject),
                    g.Select(f => f.MailKey).Distinct(StringComparer.Ordinal).Count());
            })
            .ToList();
    }

    /// <summary>
    /// 「删掉」 in the list (R4: the student cleans up; the program never deletes by itself): the content of a taken file goes, and
    /// every row that shared it is listed again, so it can be taken out once more (R28). False when there was nothing to delete,
    /// or the file would not go (open elsewhere); then nothing changes.
    /// </summary>
    public bool Remove(long id)
    {
        lock (_taking)
        {
            if (Get(id) is not { State: MailFileState.Taken, Path: { Length: > 0 } path }) return false;
            var full = System.IO.Path.Combine(Root, path);
            try
            {
                if (File.Exists(full)) File.Delete(full);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            Untake(path);
            DropEmptyFolders(System.IO.Path.GetDirectoryName(full));
            return true;
        }
    }

    /// <summary>R29: what <see cref="Clear"/> would take; <paramref name="keep"/> holds paths below the root (in the knowledge base).</summary>
    public MailFilesClear ClearCount(IReadOnlySet<string> keep)
    {
        var contents = Contents();
        var going = contents.Where(c => !Kept(keep, c.Path)).ToList();
        return new MailFilesClear(going.Count, going.Sum(c => c.Bytes), contents.Count - going.Count);
    }

    /// <summary>
    /// R29, with 「清除读到的邮件和网页原文」: the taken files go except those in <paramref name="keep"/>; their rows keep the names
    /// and are listed again. A file that will not go (open elsewhere) stays taken and is not counted. Returns what went.
    /// </summary>
    public MailFilesClear Clear(IReadOnlySet<string> keep)
    {
        lock (_taking)
        {
            var files = 0;
            long bytes = 0;
            var kept = 0;
            foreach (var (path, size) in Contents())
            {
                if (Kept(keep, path))
                {
                    kept++;
                    continue;
                }

                var full = System.IO.Path.Combine(Root, path);
                try
                {
                    if (File.Exists(full)) File.Delete(full);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                Untake(path);
                DropEmptyFolders(System.IO.Path.GetDirectoryName(full));
                files++;
                bytes += size;
            }

            return new MailFilesClear(files, bytes, kept);
        }
    }

    /// <summary>The taken contents now on the disk (R28 applied), each path once with its size.</summary>
    private List<(string Path, long Bytes)> Contents() =>
        Taken().Where(f => f.Path is { Length: > 0 }).GroupBy(f => f.Path!, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, g.Max(f => f.Bytes))).ToList();

    /// <summary>Whether a path below the root is in <paramref name="keep"/>, whichever slash either side uses.</summary>
    private static bool Kept(IReadOnlySet<string> keep, string path) =>
        keep.Contains(path) || keep.Contains(path.Replace('/', '\\')) || keep.Contains(path.Replace('\\', '/'));

    /// <summary>Every row that pointed at this content is listed again, its name kept.</summary>
    private void Untake(string path)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE mail_files SET state = 'listed', sha256 = NULL, path = NULL, taken_at = NULL WHERE state = 'taken' AND path = $p;";
        cmd.Parameters.AddWithValue("$p", path);
        cmd.ExecuteNonQuery();
    }

    /// <summary>A course or sender folder left empty goes; the root and .incoming stay.</summary>
    private void DropEmptyFolders(string? folder)
    {
        try
        {
            while (folder is { Length: > 0 }
                   && System.IO.Path.GetFullPath(folder).StartsWith(Root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                   && !string.Equals(System.IO.Path.GetFileName(folder), IncomingFolder, StringComparison.Ordinal)
                   && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
                folder = System.IO.Path.GetDirectoryName(folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // an empty folder left behind costs nothing
        }
    }

    /// <summary>R16: how many coming dated items were found in the file; null when it was not looked at.</summary>
    public void SetDatesFound(long id, int? count)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE mail_files SET dates_found = $n WHERE id = $id;";
        cmd.Parameters.AddWithValue("$n", (object?)count ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- taking out ----------

    /// <summary>
    /// R1, R3, R4: takes a mail's listed files in their order while <paramref name="allowance"/> lasts: at most its files a mail
    /// (files taken before count), each within the read's bytes and time, none once the files kept reach the limit. The rest stay
    /// listed. A mail that cannot be opened, or a disk that will not take a file, stops this mail; the next mail tries again.
    /// </summary>
    /// <param name="remote">Design 44: the source being read, so a mail's files come over the connection it already has.</param>
    public IReadOnlyList<MailFile> TakeAuto(string mailKey, MailFileAllowance allowance, CancellationToken ct = default, IRemoteMails? remote = null)
    {
        var files = OfMail(mailKey);
        var count = files.Count(f => f.State == MailFileState.Taken);
        foreach (var file in files.Where(f => f.State == MailFileState.Listed))
        {
            if (count >= allowance.FilesPerMail) break;
            if (!allowance.Allows(file.Bytes, TakenBytes)) continue;
            MailTakeOutcome outcome;
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                if (remote is not null && ImapRules.IsRef(file.SourceRef)) limit.CancelAfter(allowance.Left > TimeSpan.Zero ? allowance.Left : TimeSpan.FromMilliseconds(1));
                try
                {
                    (outcome, _) = Take(file.Id, limit.Token, remote);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    break;   // the read's time for files is over; the file stays listed (R2)
                }
            }

            if (outcome == MailTakeOutcome.Taken)
            {
                count++;
                allowance.Took(file.Bytes);
            }
            else if (outcome is not (MailTakeOutcome.AlreadyTaken or MailTakeOutcome.Refused or MailTakeOutcome.Gone or MailTakeOutcome.Cut or MailTakeOutcome.NotFound)) break;
        }

        return OfMail(mailKey);
    }

    /// <summary>R27: how the mail is opened again: by its .eml file, by its Message-ID in the mailbox, else by where it was.</summary>
    public static string SourceRefOf(MailOrigin origin, string mailKey) =>
        ImapRules.IsRef(origin.Path) ? origin.Path
        : !origin.Mailbox ? "eml:" + origin.Path
        : MessageIdOf(mailKey) is not null || origin.From < 0 ? "mbox:" + origin.Path
        : FormattableString.Invariant($"mbox:{origin.Path}|{origin.From}|{origin.To}");

    /// <summary>
    /// The files of a mail where it was read: an .eml file, or the mail's bytes in a mailbox file (checked by its Message-ID, and
    /// looked for by it when the mailbox moved the mail). Null when the mail is not there.
    /// </summary>
    public static IReadOnlyList<MailPart>? ListParts(MailOrigin origin, string mailKey, CancellationToken ct = default)
    {
        if (ImapRules.IsRef(origin.Path)) return origin.Files; // design 44: listed while the mail was read
        if (OpenMail(SourceRefOf(origin, mailKey), mailKey, origin.From, origin.To) is not { } mail) return null;
        using (mail.Stream) return MailParts.List(mail.Stream, Math.Min(mail.Length, MailParts.MaxMessageBytes), ct);
    }

    /// <summary>
    /// Takes one listed file out of its mail (R2, R27): the mail is opened again where it was read (a Thunderbird mail is looked
    /// for by its Message-ID, since the mailbox file moves mail around), the file is decoded into .incoming, checked against its
    /// name (R7), and then either pointed at the same content already here (R10) or moved under its folder (R9) and marked as
    /// coming from the internet (R13). A file that cannot be written leaves the row listed. One take at a time.
    /// </summary>
    /// <param name="remote">Whose connection to use for a mail in an account on the network; null: <see cref="Remote"/> makes one.</param>
    public (MailTakeOutcome Outcome, MailFile? File) Take(long id, CancellationToken ct = default, IRemoteMails? remote = null)
    {
        lock (_taking)
        {
            var file = Get(id);
            if (file is null) return (MailTakeOutcome.NotFound, null);
            switch (file.State)
            {
                case MailFileState.Taken: return (MailTakeOutcome.AlreadyTaken, file);
                case MailFileState.Refused: return (MailTakeOutcome.Refused, file);
                case MailFileState.Gone: return (MailTakeOutcome.Gone, file);
            }

            var incoming = System.IO.Path.Combine(Root, IncomingFolder);
            var temp = System.IO.Path.Combine(incoming, Guid.NewGuid().ToString("N") + ".part");
            try
            {
                (string Sha256, long Bytes, bool Cut)? copied;
                if (ImapRules.IsRef(file.SourceRef))
                {
                    if ((remote ?? Remote) is not { } mails) return (MailTakeOutcome.AccountGone, file);
                    Directory.CreateDirectory(incoming);
                    RemoteCopy got;
                    using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        got = mails.Copy(file.SourceRef!, file.MailKey, file.Ord, target, MailFileRules.MaxFileBytes, ct);
                    if (got.Outcome is { } trouble)
                    {
                        Delete(temp);
                        return (trouble, file);
                    }

                    copied = got.File;
                }
                else
                {
                    (Stream Stream, long Length)? opened;
                    var taken = false;
                    try
                    {
                        // the mail must hold this file at its place, by name and size: a Message-ID alone does not say it is this mail (a copy
                        // sent again with other files, or one made to carry the lecturer's), and without one only the place is known
                        opened = OpenMail(file.SourceRef, file.MailKey, elsewhere: OtherMailboxes, holds: (s, length) =>
                        {
                            var (here, gone) = Holds(s, length, file, ct);
                            taken |= gone;
                            return here;
                        });
                    }
                    catch (IOException)
                    {
                        return (MailTakeOutcome.Busy, file);   // the mail program has the file to itself (it tidies it): later it works
                    }

                    if (opened is not { } mail)
                    {
                        if (!taken) return (MailTakeOutcome.MailMissing, file);
                        SetState(id, MailFileState.Gone, null);   // the mail is there, its file was taken out by the mail program
                        return (MailTakeOutcome.Gone, Get(id));
                    }

                    using var held = mail.Stream;
                    Directory.CreateDirectory(incoming);
                    using var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    copied = MailParts.Copy(mail.Stream, file.Ord, target, MailFileRules.MaxFileBytes, mail.Length, ct);
                }

                if (copied is not { } done)
                {
                    var tooLarge = new FileInfo(temp).Length > MailFileRules.MaxFileBytes;
                    Delete(temp);
                    SetState(id, tooLarge ? MailFileState.Refused : MailFileState.Gone, tooLarge ? "too_large" : null);
                    return (tooLarge ? MailTakeOutcome.Refused : MailTakeOutcome.Gone, Get(id));
                }

                if (done.Cut)
                {
                    Delete(temp);
                    return (MailTakeOutcome.Cut, Get(id));
                }

                if (!StartMatches(file.Name, temp))
                {
                    Delete(temp);
                    SetState(id, MailFileState.Refused, "mismatch");
                    return (MailTakeOutcome.Refused, Get(id));
                }

                var path = SameContent(done.Sha256);
                if (path is not null) Delete(temp);
                else
                {
                    path = MoveIn(temp, FolderOf(file.MailKey), file.Name);
                    MarkFromInternet(System.IO.Path.Combine(Root, path));
                }

                SetTaken(id, done.Sha256, done.Bytes, path);
                return (MailTakeOutcome.Taken, Get(id));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Delete(temp);
                return (MailTakeOutcome.Failed, Get(id));
            }
            catch (OperationCanceledException)
            {
                Delete(temp);
                throw;
            }
        }
    }

    /// <summary>
    /// The mail again, from where it was read, positioned at its start; for a mailbox file, only that mail's bytes. A mail with a
    /// Message-ID must carry it where it is looked for (an .eml replaced by another mail is not this one); in a mailbox it is
    /// looked for again by it (<see cref="ThunderbirdMail.SpansOf"/>) when <paramref name="hintFrom"/> (where the reader just saw
    /// it) no longer holds it, then in the mailboxes <paramref name="elsewhere"/> gives. <paramref name="holds"/>, when given, is asked
    /// of each mail found, at its start: one that says no is not the mail. Null when it is not there; a mailbox that cannot be opened
    /// now throws.
    /// </summary>
    private static (Stream Stream, long Length)? OpenMail(string? sourceRef, string mailKey, long hintFrom = -1, long hintTo = -1,
        Func<IReadOnlyList<string>>? elsewhere = null, Func<Stream, long, bool>? holds = null)
    {
        bool Right(Stream stream, long at, long length)
        {
            stream.Seek(at, SeekOrigin.Begin);
            var right = holds?.Invoke(stream, length) != false;
            stream.Seek(at, SeekOrigin.Begin);
            return right;
        }


        var where = sourceRef ?? string.Empty;
        var messageId = MessageIdOf(mailKey);
        if (where.StartsWith("eml:", StringComparison.Ordinal))
        {
            var path = where[4..];
            if (!File.Exists(path)) return null;
            var eml = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if ((messageId is null || IdAt(eml, 0, messageId)) && Right(eml, 0, eml.Length)) return (eml, eml.Length);

            eml.Dispose();
            return null;
        }

        if (!where.StartsWith("mbox:", StringComparison.Ordinal)) return null;
        var (mailbox, from, to) = Spot(where[5..]);
        if (hintFrom >= 0) (from, to) = (hintFrom, hintTo);
        if (from >= 0 && File.Exists(mailbox))
        {
            var stream = new FileStream(mailbox, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                if (to > from && to <= stream.Length && (messageId is null || IdAt(stream, from, messageId)) && Right(stream, from, to - from))
                    return (stream, to - from);
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            stream.Dispose();
        }

        // R27: by its Message-ID, in its own mailbox first, then where it may have been moved
        if (messageId is null) return null;
        var boxes = new[] { mailbox }.Concat((elsewhere?.Invoke() ?? []).Where(b => !string.Equals(b, mailbox, StringComparison.OrdinalIgnoreCase)));
        foreach (var box in boxes)
        {
            if (!File.Exists(box)) continue;
            // opened first: a mailbox held by the mail program is "not now", not "not there" (review 12-23)
            var found = new FileStream(box, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                if (ThunderbirdMail.SpansOf(box, [messageId], default, (_, span) => span.To <= found.Length && Right(found, span.From, span.To - span.From))
                        .TryGetValue(messageId, out var at) && at.To <= found.Length)
                {
                    found.Seek(at.From, SeekOrigin.Begin);
                    return (found, at.To - at.From);
                }
            }
            catch
            {
                found.Dispose();
                throw;
            }

            found.Dispose();
        }

        return null;
    }

    /// <summary>"path|from|to" → its parts; a plain path has no place (-1).</summary>
    private static (string Path, long From, long To) Spot(string text)
    {
        var last = text.LastIndexOf('|');
        var middle = last > 0 ? text.LastIndexOf('|', last - 1) : -1;
        if (middle > 0
            && long.TryParse(text.AsSpan(middle + 1, last - middle - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var from)
            && long.TryParse(text.AsSpan(last + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var to))
            return (text[..middle], from, to);
        return (text, -1, -1);
    }

    /// <summary>Whether the mail starting at <paramref name="from"/> (an mbox "From " line first is skipped) has this Message-ID.</summary>
    private static bool IdAt(Stream stream, long from, string messageId)
    {
        var buffer = new byte[64 * 1024];
        stream.Seek(from, SeekOrigin.Begin);
        var n = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        var text = TextBytes.Decode(buffer.AsSpan(0, n)).Replace("\r\n", "\n");
        if (text.StartsWith("From ", StringComparison.Ordinal)) text = text.IndexOf('\n') is var line and >= 0 ? text[(line + 1)..] : string.Empty;
        var end = text.IndexOf("\n\n", StringComparison.Ordinal);
        var id = MailMessageParser.Header(end < 0 ? text : text[..end], "Message-ID") ?? string.Empty;
        return string.Equals(id.Trim().Trim('<', '>'), messageId, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the mail at the stream's position still holds this file at its place, by name and size (by name alone when the mail was
    /// not all there at the listing), and whether the mail program has taken it out of the mail.
    /// </summary>
    private static (bool Here, bool Gone) Holds(Stream stream, long length, MailFile file, CancellationToken ct)
    {
        var part = MailParts.List(stream, Math.Min(length, MailParts.MaxMessageBytes), ct).FirstOrDefault(p => p.Index == file.Ord);
        if (part is null) return (false, false);
        if (part.Gone) return (false, true);
        return (MailFileRules.SafeName(part.Name) == file.Name && (part.Bytes == file.Bytes || file.Reason == CutShort), false);
    }

    /// <summary>The Message-ID in a mail key ("mail:&lt;id&gt;"); null for a key made from the folder, date and subject.</summary>
    public static string? MessageIdOf(string mailKey) =>
        mailKey.StartsWith("mail:", StringComparison.Ordinal) && mailKey.Length > 5 && !mailKey.Contains('|') ? mailKey[5..] : null;

    private static bool StartMatches(string name, string path)
    {
        var start = new byte[4096];
        using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var n = read.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        return MailFileRules.ContentMatches(name, start.AsSpan(0, n));
    }

    /// <summary>R10: a taken file with this content that is still on the disk.</summary>
    private string? SameContent(string sha256)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT path FROM mail_files WHERE sha256 = $s AND state = 'taken' AND path IS NOT NULL;";
        cmd.Parameters.AddWithValue("$s", sha256);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            if (File.Exists(System.IO.Path.Combine(Root, r.GetString(0)))) return r.GetString(0);
        return null;
    }

    /// <summary>R9: the course code in the mail's subject, else the sender's name, else "mail".</summary>
    private string FolderOf(string mailKey)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT subject, sender_name, sender_address FROM mail_messages WHERE key = $k;";
        cmd.Parameters.AddWithValue("$k", mailKey);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return "mail";
        if (CourseCodes.First(r.GetString(0)) is { } code) return code;
        foreach (var who in new[] { r.GetString(1), r.GetString(2).Split('@')[0] })
            if (Folder(who) is { Length: > 0 } folder) return folder;
        return "mail";
    }

    private static string Folder(string text)
    {
        var name = MailFileRules.SafeName(text.Trim());
        if (name == "attachment" && !text.Contains("attachment", StringComparison.OrdinalIgnoreCase)) return string.Empty;
        return name.Length > 60 ? MailFileRules.Cut(name, 60).TrimEnd('.', ' ') : name;
    }

    /// <summary>R9: into the folder as "name", else "name (2)"…; an existing file is never replaced. Returns the path below the root.</summary>
    private string MoveIn(string temp, string folder, string name)
    {
        var directory = System.IO.Path.Combine(Root, folder);
        Directory.CreateDirectory(directory);
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        var extension = System.IO.Path.GetExtension(name);
        for (var i = 1; i < 1000; i++)
        {
            var file = i == 1 ? name : $"{stem} ({i}){extension}";
            var candidate = System.IO.Path.Combine(directory, file);
            if (File.Exists(candidate)) continue;
            try
            {
                File.Move(temp, candidate, overwrite: false);
                return System.IO.Path.Combine(folder, file);
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // taken a moment ago
            }
        }

        throw new IOException("no free name in " + directory);
    }

    /// <summary>
    /// R20: the words of a taken text, calendar or mail file, at most <paramref name="maxChars"/> of them; null when it is not
    /// here or is another kind. A text file is read as UTF-8 or UTF-16 by its mark, else UTF-8 when valid, else GB18030 (a
    /// Chinese notepad); a mail file as the inbox folder reads one: its subject, sender and date, then its text.
    /// </summary>
    public (string Text, bool Cut)? TextOf(long id, int maxChars)
    {
        if (Get(id) is not { State: MailFileState.Taken } file || FullPath(file) is not { } path) return null;
        if (file.Kind is not (MailFileKind.Text or MailFileKind.Calendar or MailFileKind.Mail)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var limit = file.Kind == MailFileKind.Mail ? MailParts.MaxMessageBytes : (long)maxChars * 4 + 4;
            var bytes = new byte[(int)Math.Min(stream.Length, limit)];
            stream.ReadExactly(bytes);
            var whole = bytes.Length == stream.Length;
            string text;
            if (file.Kind == MailFileKind.Mail)
            {
                var mail = MailMessageParser.Parse(TextBytes.Decode(bytes));
                var who = mail.From.Name.Length > 0 && mail.From.Address.Length > 0 ? $"{mail.From.Name} <{mail.From.Address}>" : mail.From.Name + mail.From.Address;
                var when = mail.SentAt?.LocalDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                text = string.Join("\n", new[] { mail.Subject, string.Join(" · ", new[] { who, when }.Where(s => !string.IsNullOrEmpty(s))) }
                    .Where(s => s.Length > 0)) + "\n\n" + mail.Body;
                whole &= !mail.BodyTruncated;
            }
            else
            {
                text = TextBytes.Decode(bytes).Replace("\r\n", "\n");
            }

            return text.Length > maxChars ? (text[..maxChars], true) : (text, !whole);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>R13: the "from the internet" mark, so Office opens the file in Protected View. A disk without it is fine.</summary>
    public static void MarkFromInternet(string path)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // FAT32, a network drive: the file is still saved
        }
    }

    private void SetTaken(long id, string sha256, long bytes, string path)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE mail_files SET state = 'taken', reason = NULL, sha256 = $s, bytes = $b, path = $p, taken_at = $at WHERE id = $id;
            """;
        cmd.Parameters.AddWithValue("$s", sha256);
        cmd.Parameters.AddWithValue("$b", bytes);
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$at", _clock().ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    private void SetState(long id, MailFileState state, string? reason)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE mail_files SET state = $s, reason = $r WHERE id = $id;";
        cmd.Parameters.AddWithValue("$s", Word(state));
        cmd.Parameters.AddWithValue("$r", (object?)reason ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    private static void Delete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // .incoming is emptied at the next start (R12)
        }
    }

    // ---------- rows ----------

    /// <summary>R28: a taken file whose content is no longer on the disk goes back to listed, with every row that shared it.</summary>
    private IReadOnlyList<MailFile> Checked(IReadOnlyList<MailFile> files)
    {
        var lost = files.Where(f => f.State == MailFileState.Taken && (FullPath(f) is not { } p || !File.Exists(p)))
            .Select(f => f.Path).Distinct().ToList();
        if (lost.Count == 0) return files;
        using (var conn = Open())
            foreach (var path in lost)
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = path is null
                    ? "UPDATE mail_files SET state = 'listed', sha256 = NULL, taken_at = NULL WHERE state = 'taken' AND path IS NULL;"
                    : "UPDATE mail_files SET state = 'listed', sha256 = NULL, path = NULL, taken_at = NULL WHERE state = 'taken' AND path = $p;";
                if (path is not null) cmd.Parameters.AddWithValue("$p", path);
                cmd.ExecuteNonQuery();
            }

        return files.Select(f => f.State == MailFileState.Taken && lost.Contains(f.Path)
            ? f with { State = MailFileState.Listed, Sha256 = null, Path = null, TakenAt = null }
            : f).ToList();
    }

    private IReadOnlyList<MailFile> Read(string where, params (string Name, object Value)[] args)
    {
        using var conn = Open();
        return Query(conn, null, where, args);
    }

    private static List<MailFile> Query(SqliteConnection conn, SqliteTransaction? tx, string where, params (string Name, object Value)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT id, mail_key, ord, name, kind, bytes, in_text, state, reason, sha256, path, taken_at, dates_found, source_ref FROM mail_files " + where + ";";
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
        var files = new List<MailFile>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            string? S(int i) => r.IsDBNull(i) ? null : r.GetString(i);
            files.Add(new MailFile(r.GetInt64(0), r.GetString(1), r.GetInt32(2), r.GetString(3),
                Enum.TryParse<MailFileKind>(r.GetString(4), ignoreCase: true, out var kind) ? kind : MailFileKind.Other,
                r.GetInt64(5), r.GetInt32(6) != 0, State(r.GetString(7)), S(8), S(9), S(10),
                S(11) is { } at ? DateTimeOffset.Parse(at, CultureInfo.InvariantCulture) : null,
                r.IsDBNull(12) ? null : r.GetInt32(12), S(13)));
        }

        return files;
    }

    private static MailFileState State(string word) => word switch
    {
        "taken" => MailFileState.Taken,
        "refused" => MailFileState.Refused,
        "gone" => MailFileState.Gone,
        _ => MailFileState.Listed,
    };

    private static string Word(MailFileState state) => state.ToString().ToLowerInvariant();

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
