namespace CogniCustos.Core;

/// <summary>Design 39, Z3: how many read texts are stored: mail (N) and web pages (M).</summary>
public sealed record ReadTextCounts(int Mails, int Pages)
{
    public int Total => Mails + Pages;
}

/// <summary>Design 39, Z3: what one clear did. Busy: a mail or web read (or a mail summary) was running, nothing was done.</summary>
public sealed record ReadTextClearOutcome(bool Ok, bool Busy, ReadTextCounts Cleared);

/// <summary>
/// Design 39, Z3 「清除读到的邮件和网页原文」: the text of mail and web pages that were read, kept in the raw store (not the pieces
/// taken into the knowledge base), is deleted for good; the cards and mail rows it fed keep only what they say about it (title,
/// date, time, place, sender, sent time). Tasks, calendar entries, the read ledgers and portal things are not touched (R3).
/// </summary>
public static class ReadTextCleanup
{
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
        var cleared = new ReadTextCounts(rows.Count(r => r.Kind == "email"), rows.Count(r => r.Kind == "web"));
        if (rows.Count == 0) return cleared;

        gate?.ClearSummaryBodies(rows.Where(r => !string.IsNullOrEmpty(r.ProposalId)).Select(r => r.ProposalId!).ToList(), marker);
        mail?.ClearText(rows.Select(r => r.Id).ToList());
        foreach (var row in rows) raw.Delete(row.Id);
        log?.Write(null, new PortalRequestRecord(now, "clear-read", "", "",
            cleared.Total.ToString(System.Globalization.CultureInfo.InvariantCulture), 0, "ok", 0));
        return cleared;
    }
}
