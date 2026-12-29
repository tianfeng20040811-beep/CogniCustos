namespace CogniCustos.Core;

/// <summary>Design 39, Z3: how many read texts are stored: mail (N) and web pages (M).</summary>
/// <param name="Files">Design 55, R29: the files from mail that go with the text (each content once), and their size.</param>
/// <param name="FilesKept">R29: the files from mail that stay because they were added to the knowledge base (M19).</param>
/// <param name="Copies">The ruling of 12-19 (pending line 1565): copies of the database an upgrade kept (<see cref="UpgradeBackup"/>); they
/// hold what was read by then, so they go with the text.</param>
/// <param name="CopiesLeft">The copies a clear could not delete (a file in use); the student is told.</param>
public sealed record ReadTextCounts(int Mails, int Pages, int Files = 0, long FileBytes = 0, int FilesKept = 0, int Copies = 0, int CopiesLeft = 0)
{
    /// <summary>The texts and files themselves; an upgrade's copy is not one of them.</summary>
    public int Total => Mails + Pages + Files;
}

/// <summary>
/// Design 39, Z3: what one clear did. Busy: a mail or web read (or a mail summary) was running, nothing was done. Left: texts whose
/// file another program held; they are still counted and go with the next clear.
/// </summary>
public sealed record ReadTextClearOutcome(bool Ok, bool Busy, ReadTextCounts Cleared, int Left = 0);

/// <summary>
/// Design 39, Z3 「清除读到的邮件和网页原文」: the text of mail and web pages that were read, kept in the raw store (not the pieces
/// taken into the knowledge base), is deleted for good; the cards and mail rows it fed keep only what they say about it (title,
/// date, time, place, sender, sent time). Tasks, calendar entries, the read ledgers and portal things are not touched (R3).
/// </summary>
public static class ReadTextCleanup
{
    /// <summary>「认日程」 on the files of a mail: the program's answer lists what they say (design 61, R7).</summary>
    public const string MailFileDates = "mail.file";

    /// <summary>
    /// Design 32, R35: an answer made with one of these may repeat the text of a mail, a web page or the portal. raw.list, portal.read and
    /// the mail files are added to the four the design names: their answers repeat it as well.
    /// </summary>
    public static readonly IReadOnlyList<string> AnswerTools =
        ["raw.search", "raw.list", "proposal.list", PortalTools.StatusName, PortalTools.ReadName, "mail.ledger", "mail.files", MailFileDates];

    /// <summary>R35, R36: an answer made with these tools may repeat what was read.</summary>
    public static bool RepeatsReadText(IEnumerable<string>? tools) => tools?.Any(t => AnswerTools.Contains(t)) == true;

    /// <summary>R1: the texts that one clear would delete.</summary>
    public static ReadTextCounts Count(SqliteRawStore raw)
    {
        var rows = raw.ReadTextRows();
        return new ReadTextCounts(rows.Count(r => r.Kind == "email"), rows.Count(r => r.Kind == "web"));
    }

    /// <summary>
    /// R2, in one go: ① the cards these texts became keep their summary up to the first empty line, then <paramref name="marker"/>,
    /// and the export is written again; ② their mail rows lose the quoted text; ③ every text row and file is deleted (a run stopped
    /// half way can be run again); ④ one line in the reading record. The caller holds the reads off (R5).
    /// </summary>
    public static ReadTextCounts Run(SqliteRawStore raw, ApprovalGate? gate, MailLog? mail, PortalReadLog? log, string marker, DateTimeOffset now)
    {
        var rows = raw.ReadTextRows();
        if (rows.Count == 0) return new ReadTextCounts(0, 0);

        gate?.ClearSummaryBodies(rows.Where(r => !string.IsNullOrEmpty(r.ProposalId)).Select(r => r.ProposalId!).ToList(), marker);
        mail?.ClearText(rows.Select(r => r.Id).ToList());
        var gone = rows.Where(row => raw.Delete(row.Id)).ToList(); // review item 10 (12-23): only what is really gone is counted
        var cleared = new ReadTextCounts(gone.Count(r => r.Kind == "email"), gone.Count(r => r.Kind == "web"));
        log?.Write(null, new PortalRequestRecord(now, "clear-read", "", "",
            cleared.Total.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, "ok", 0));
        return cleared;
    }
}
