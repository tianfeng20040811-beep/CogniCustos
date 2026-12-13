namespace CogniCustos.Core;

/// <summary>Design 39, Z3: counting and clearing the stored text of mail and web pages that were read.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>R1: how many texts a clear would delete; zero when the raw store is not the SQLite one.</summary>
    public ReadTextCounts ReadTextStored() => Raw is SqliteRawStore raw ? ReadTextCleanup.Count(raw) : new ReadTextCounts(0, 0);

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
                var cleared = ReadTextCleanup.Run(raw, Gate as ApprovalGate, Mail, Portal?.Log, marker, DateTimeOffset.Now);
                return new(true, false, cleared);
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
}
