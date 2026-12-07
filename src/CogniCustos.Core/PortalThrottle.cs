using System.Diagnostics;

namespace CogniCustos.Core;

/// <summary>
/// One portal request at a time, across reads and downloads, with a random gap of 300-500 ms after the
/// previous request ended (plan F11). The portal service shares one instance with every reader it builds.
/// </summary>
public sealed class PortalThrottle
{
    public static readonly TimeSpan DefaultMin = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan DefaultMax = TimeSpan.FromMilliseconds(500);

    /// <summary>A delay may wake a little early or late; the gap is re-checked against the clock this many times at most.</summary>
    private const int MaxWaits = 4;

    // The default clock is monotonic: a clock change on the computer can neither shorten a gap nor stall a read.
    private static readonly Stopwatch Monotonic = Stopwatch.StartNew();
    private static readonly DateTimeOffset Origin = DateTimeOffset.Now;

    private readonly SemaphoreSlim _one = new(1, 1);
    private DateTimeOffset? _lastEnded;

    /// <param name="clock">Defaults to a monotonic clock (no jumps when the computer's clock is changed).</param>
    /// <param name="delay">Defaults to <see cref="Task.Delay(TimeSpan, CancellationToken)"/>; it must honour the token.</param>
    /// <param name="random">Defaults to <see cref="Random.Shared"/>.</param>
    public PortalThrottle(TimeSpan? min = null, TimeSpan? max = null, Func<DateTimeOffset>? clock = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null, Random? random = null)
    {
        Min = min ?? DefaultMin;
        Max = max ?? DefaultMax;
        if (Min < TimeSpan.Zero || Max < Min)
            throw new ArgumentOutOfRangeException(nameof(max), "expected 0 <= min <= max");

        Clock = clock ?? (() => Origin + Monotonic.Elapsed);
        Delay = delay ?? Task.Delay;
        Rng = random ?? Random.Shared;
    }

    /// <summary>No gap, still one request at a time: for tests where spacing is not the subject.</summary>
    public static PortalThrottle None { get; } = new(TimeSpan.Zero, TimeSpan.Zero);

    public TimeSpan Min { get; }

    public TimeSpan Max { get; }

    private Func<DateTimeOffset> Clock { get; }

    private Func<TimeSpan, CancellationToken, Task> Delay { get; }

    private Random Rng { get; }

    /// <summary>
    /// Waits for this caller's turn: one request at a time, and a random <see cref="Min"/>-<see cref="Max"/>
    /// gap since the previous request ended. Dispose the lease when the request ends. A cancelled token
    /// ends the wait with <see cref="OperationCanceledException"/>, so nothing more is sent.
    /// </summary>
    public async Task<IAsyncDisposable> TurnAsync(CancellationToken ct = default)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_lastEnded is { } ended && Max > TimeSpan.Zero)
            {
                var due = ended + NextGap();
                var left = due - Clock();
                for (var i = 0; i < MaxWaits && left > TimeSpan.Zero; i++)
                {
                    await Delay(left, ct).ConfigureAwait(false);
                    left = due - Clock();
                }
            }

            ct.ThrowIfCancellationRequested();
            return new Lease(this);
        }
        catch
        {
            // the turn was never used: the next caller may go (the gap still counts from the last request)
            _one.Release();
            throw;
        }
    }

    private TimeSpan NextGap()
    {
        if (Max <= Min) return Min;
        return Min + TimeSpan.FromTicks((long)(Rng.NextDouble() * (Max - Min).Ticks));
    }

    private void End()
    {
        _lastEnded = Clock();
        _one.Release();
    }

    /// <summary>Ends the turn once, however often it is disposed.</summary>
    private sealed class Lease(PortalThrottle owner) : IAsyncDisposable
    {
        private int _done;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0) owner.End();
            return ValueTask.CompletedTask;
        }
    }
}
