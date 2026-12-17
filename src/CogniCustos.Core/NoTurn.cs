namespace CogniCustos.Core;

/// <summary>
/// 12-17: work that lives on after the turn that started it (an MCP service's loop, the background summary queue) starts without
/// any turn's context. Started inside a turn, it kept that turn's words, clock, answer language, chosen model and outbound focus
/// (all carried with the async call) for everything it did later, for later turns too.
/// </summary>
internal static class NoTurn
{
    /// <summary>Starts <paramref name="work"/> on the thread pool with no turn's context (flow already suppressed: as it is).</summary>
    public static Task Run(Func<Task> work)
    {
        if (ExecutionContext.IsFlowSuppressed()) return Task.Run(work);
        using (ExecutionContext.SuppressFlow()) return Task.Run(work);
    }
}
