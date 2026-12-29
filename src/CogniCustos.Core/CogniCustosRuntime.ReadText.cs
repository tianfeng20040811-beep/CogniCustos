namespace CogniCustos.Core;

/// <summary>Design 39, Z3: counting and clearing the stored text of mail and web pages that were read.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>R1: how many texts a clear would delete; zero when the raw store is not the SQLite one.</summary>
    public ReadTextCounts ReadTextStored()
    {
        var counts = Raw is SqliteRawStore raw ? ReadTextCleanup.Count(raw) : new ReadTextCounts(0, 0);
        counts = counts with { Copies = UpgradeCopies().Count };
        // design 55, R29: the files from mail go with the text; those added to the knowledge base stay
        if (MailFiles is null) return counts;
        var files = MailFiles.ClearCount(MailFilesInKnowledge());
        return counts with { Files = files.Files, FileBytes = files.Bytes, FilesKept = files.Kept };
    }

    /// <summary>A copy of the database from before an upgrade is kept: the clears that remove it say so before they ask.</summary>
    public bool HasUpgradeBackup => UpgradeCopies().Count > 0;

    /// <summary>The copies of the database kept by an upgrade (<see cref="UpgradeBackup"/>), newest first; Settings › 存储与数据 shows them.</summary>
    public IReadOnlyList<UpgradeBackup.Kept> UpgradeCopies() => Tasks is SqliteTaskStore store ? UpgradeBackup.All(store.DbPath, DateTime.Today) : [];

    /// <summary>「现在删除」 on that row. <c>Left</c>: a file in use, still there.</summary>
    public (int Deleted, int Left) DeleteUpgradeCopies() => Tasks is SqliteTaskStore store ? UpgradeBackup.DeleteAll(store.DbPath) : (0, 0);

    /// <summary>
    /// R2, R5: not while mail or web pages are read or mail is summarised; the mail and summary gates are held for the whole clear,
    /// so no read starts half way. <paramref name="marker"/> is the interface's 「（原文已清除）」.
    /// </summary>
    public ReadTextClearOutcome ClearReadText(string marker)
    {
        if (Raw is not SqliteRawStore raw) return new(false, false, new ReadTextCounts(0, 0));
        if (Poller.Busy || !_mailGate.Wait(0)) return new(false, true, new ReadTextCounts(0, 0));
        try
        {
            if (!_digestGate.Wait(0)) return new(false, true, new ReadTextCounts(0, 0));
            try
            {
                if (Poller.Busy) return new(false, true, new ReadTextCounts(0, 0));
                // first the copies an upgrade kept (12-19, pending line 1565): they hold the same text, and what follows only clears this database
                var copies = DeleteUpgradeCopies();
                // design 50, C1: what the mail said is read before its rows lose it, to find the answers that repeat it
                var said = Mail is null ? [] : SandboxStore.ReadWords(Mail.WordsOf(raw.ReadTextRows().Select(r => r.Id).ToList()));
                var cleared = ReadTextCleanup.Run(raw, Gate as ApprovalGate, Mail, Portal?.Log, marker, DateTimeOffset.Now)
                    with { Copies = copies.Deleted, CopiesLeft = copies.Left };
                if (Sandbox is SandboxStore records) records.ClearReadAnswers(said);
                ForgetRead(said);
                // design 55, R29: the files from mail go too, their names stay on the mail; those in the knowledge base stay
                if (MailFiles is not null)
                {
                    var files = MailFiles.Clear(MailFilesInKnowledge());
                    cleared = cleared with { Files = files.Files, FileBytes = files.Bytes, FilesKept = files.Kept };
                }

                ClearSavedAnswers(said); // design 32, R36
                return new(true, false, cleared, ReadTextCleanup.Count(raw).Total);
            }
            finally
            {
                _digestGate.Release();
            }
        }
        catch (Exception)
        {
            return new(false, false, new ReadTextCounts(0, 0));
        }
        finally
        {
            _mailGate.Release();
        }
    }

    /// <summary>
    /// Design 50, C1: the last few turns that go with the next question lose the answers made from the cleared text too, so no model is
    /// told them again after the clear.
    /// </summary>
    private void ForgetRead(IReadOnlyList<string> said)
    {
        lock (_turns) _turns.RemoveAll(t => t.FromRead || SandboxStore.Repeats(t.Answer, said));
        _wrote = null;   // design 57, R12: the text 「再短一点」 would send again may be made from it
    }
}
