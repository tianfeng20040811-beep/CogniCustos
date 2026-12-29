namespace CogniCustos.Core;

/// <summary>
/// 12-23 (a first-time student's walk): a question sent while the one before was still being answered ran at the same time. Both turns
/// read and wrote the same "what was said just before" (the question asked back, the frame, the last answer), and each counted the
/// other's card under To confirm as its own, so one entry was shown under two answers. Now a turn begins when the one before has
/// ended, in the order they were sent.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private readonly SemaphoreSlim _oneTurn = new(1, 1);
    private readonly AsyncLocal<bool> _insideTurn = new();

    private async Task<ChatReply> OneTurnAsync(Func<Task<ChatReply>> turn, CancellationToken ct)
    {
        if (_insideTurn.Value) return await turn().ConfigureAwait(false);
        await _oneTurn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            _insideTurn.Value = true;
            return await turn().ConfigureAwait(false);
        }
        finally
        {
            _insideTurn.Value = false;
            // design 32, R9: another conversation came on screen while this one waited or ran: what it left open (a picture, a question
            // it asked back) is not that conversation's, and the first question asked there still waits
            if (!InCurrentConversation()) ForgetThread();
            _oneTurn.Release();
        }
    }
}
