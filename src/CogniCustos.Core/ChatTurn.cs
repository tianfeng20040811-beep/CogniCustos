namespace CogniCustos.Core;

/// <summary>How long a cloud model is waited for (design 04, W1-W4).</summary>
public static class CloudTiming
{
    public static readonly TimeSpan Connect = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Reply = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan OfferLocalAfter = TimeSpan.FromSeconds(10);
}

/// <summary>A cloud request of this turn is on its way; null when it has ended.</summary>
/// <param name="FirstSentAt">When this turn first sent anything to the cloud (W4: the button counts from here).</param>
/// <param name="LocalId">The local model that would answer instead; null: none, so no button.</param>
public sealed record CloudCall(string ModelId, DateTimeOffset FirstSentAt, string? LocalId, int CapSeconds);

/// <summary>
/// One question of the student's: lets the assistant panel offer 「改用本机模型回答」 while a cloud request waits,
/// and carries that choice to the rest of the turn (design 04, W4, W5). Flows with the async call (AsyncLocal).
/// </summary>
public sealed class ChatTurn
{
    private static readonly AsyncLocal<ChatTurn?> CurrentTurn = new();
    private readonly object _sync = new();
    private CancellationTokenSource? _inFlight;
    private string? _modelId;
    private string? _localId;
    private DateTimeOffset? _firstSent;

    public static ChatTurn? Current => CurrentTurn.Value;

    /// <summary>Sets <see cref="Current"/> for the calls below; disposing restores the one before.</summary>
    public static IDisposable Enter(ChatTurn? turn)
    {
        var before = CurrentTurn.Value;
        CurrentTurn.Value = turn;
        return new Restore(() => CurrentTurn.Value = before);
    }

    /// <summary>Raised when a cloud request starts or ends; may come on any thread.</summary>
    public event Action<CloudCall?>? CloudCallChanged;

    /// <summary>The student chose to have the local model answer: the cloud is not asked again this turn.</summary>
    public bool LocalRequested { get; private set; }

    /// <summary>Seconds since this turn first sent something to the cloud; 0 before that.</summary>
    public int WaitedSeconds => _firstSent is { } at ? Math.Max(0, (int)(DateTimeOffset.Now - at).TotalSeconds) : 0;

    /// <summary>Cancels the cloud request on its way and keeps the rest of the turn local. False when nothing is on its way.</summary>
    public bool AnswerLocally()
    {
        CancellationTokenSource? cts;
        lock (_sync)
        {
            cts = _inFlight;
            if (cts is null) return false;
            LocalRequested = true;
        }

        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
        return true;
    }

    internal void BeginCloud(CancellationTokenSource link, string modelId, string? localId)
    {
        lock (_sync)
        {
            _inFlight = link;
            _modelId = modelId;
            _localId = localId;
        }
    }

    /// <summary>The request really leaves now (after the local check and any consent question, W3).</summary>
    internal void MarkSent()
    {
        CloudCall call;
        lock (_sync)
        {
            if (_inFlight is null || _modelId is null) return;
            _firstSent ??= DateTimeOffset.Now;
            call = new CloudCall(_modelId, _firstSent.Value, _localId, (int)CloudTiming.Reply.TotalSeconds);
        }

        CloudCallChanged?.Invoke(call);
    }

    internal void MarkDone() => CloudCallChanged?.Invoke(null);

    internal void EndCloud()
    {
        lock (_sync)
        {
            _inFlight = null;
            _modelId = null;
        }

        CloudCallChanged?.Invoke(null);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
