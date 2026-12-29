using System.Diagnostics;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>One call of the intent frame (design 22, R2, R5, R24): the raw answer, the parsed frame (null: failed), how long, which model.</summary>
public sealed record FrameCall(string Raw, IntentFrameValue? Frame, long Ms, string? Model, string? Failure);

public sealed partial class CogniCustosRuntime
{
    private const string NoLocalModel = "no local model";

    /// <summary>Design 22, R5/R24: one frame call may take at most this long; longer is a failure.</summary>
    public static TimeSpan FrameLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Design 22, R26: how long the last frame calls took (newest last, at most 3).</summary>
    private readonly List<long> _frameMs = [];

    /// <summary>
    /// Design 22, R26: the median of the last three frame calls passed 8 seconds. Off again once it is back within 5 (W17, 12-24): a computer that
    /// was only busy for a while is not read as a slow one all evening.
    /// </summary>
    public bool FrameLight { get; private set; }

    /// <summary>Design 22, R26: for tests, records a call's time as if it had been made.</summary>
    public void NoteFrameTime(long ms)
    {
        lock (_frameMs)
        {
            _frameMs.Add(ms);
            if (_frameMs.Count > 3) _frameMs.RemoveAt(0);
            if (_frameMs.Count < 3) return;
            var median = _frameMs.Order().ElementAt(1);
            if (median > 8000) FrameLight = true;
            else if (median <= 5000) FrameLight = false;
        }
    }

    private int _frameWarm;

    /// <summary>Design 40, 10.2-4: the frame prefix warm-up has been started in this run (for checks).</summary>
    public bool FrameWarmUpStarted => Volatile.Read(ref _frameWarm) == 1;

    /// <summary>
    /// Design 40, 10.2-4: the first time the cursor enters an ask box, the built-in model computes the intent frame's prefix in the
    /// background, so the first sentence does not wait for it. Only with a window (<see cref="WarmUpAllowed"/>; the selftest and the
    /// command line never set it), only when the frame is on and the model on this computer is the built-in one, once per run. It goes
    /// past <see cref="FrameAsync"/>, so it is not counted in the light mode's times (R26). A warm-up that fails changes nothing.
    /// </summary>
    public async Task WarmUpFrameAsync(CancellationToken ct = default)
    {
        if (!WarmUpAllowed || !ClassifyByModel) return;
        if (OnDevice.Reasoning(Models) is not IConstrainedModelProvider model || !model.Id.StartsWith("builtin:", StringComparison.Ordinal)) return;
        if (Interlocked.Exchange(ref _frameWarm, 1) == 1) return;
        var clock = Stopwatch.StartNew();
        try
        {
            // 12-26: a model that writes down what is meant is asked that first; the language of the interface comes last and stays in use, the other one waits in its file
            if (CanUnderstand)
            {
                if (!TrainedReader) await model.WarmUpAsync(MeaningReader.System(PromptLanguage.L("zh", "en") != "zh"), MeaningReader.Output, ct).ConfigureAwait(false);
                await model.WarmUpAsync(MeaningSystem(PromptLanguage.L("zh", "en") == "zh"), MeaningForm, ct).ConfigureAwait(false);
            }
            else await model.WarmUpAsync(PromptCatalog.Segment(PromptKeys.IntentFrame, "prefix"), IntentFrame.Output, ct).ConfigureAwait(false);
            Log?.Invoke($"intent frame: prefix warmed in {clock.ElapsedMilliseconds} ms by {model.Id}");
        }
        catch (Exception ex)
        {
            Log?.Invoke($"intent frame: prefix warm-up not done ({ex.GetType().Name})");
        }
    }

    /// <summary>
    /// Design 22, R2: asks the local reasoning model (never a cloud one, R22) to fill the frame. A model that can be held to the shape
    /// is; any other is asked plainly and read strictly, once more if that fails. Timeout, exception or a broken answer: Frame is null.
    /// </summary>
    public async Task<FrameCall> FrameAsync(string message, string? waiting, IReadOnlyList<string> candidates, bool justImage, string? staged,
        DateTime today, CancellationToken ct = default)
    {
        var model = OnDevice.Reasoning(Models);
        if (model is null) return new FrameCall(string.Empty, null, 0, null, NoLocalModel);
        var system = PromptCatalog.Segment(PromptKeys.IntentFrame, "prefix");
        var user = IntentFrame.Suffix(today, waiting, candidates, justImage, staged, message);
        var clock = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(FrameLimit);
        var raw = string.Empty;
        try
        {
            if (model is IConstrainedModelProvider constrained)
            {
                raw = await constrained.CompleteConstrainedAsync(system, user, IntentFrame.Output, limit.Token).ConfigureAwait(false);
                var frame = IntentFrame.Parse(raw);
                return Done(frame, frame is null ? "parse" : null);
            }

            raw = await model.CompleteAsync(system, user, limit.Token).ConfigureAwait(false);
            if (IntentFrame.Parse(raw) is { } first) return Done(first, null);
            raw = await model.CompleteAsync(system, user + "\n只输出一个 JSON 对象。", limit.Token).ConfigureAwait(false);
            var again = IntentFrame.Parse(raw);
            return Done(again, again is null ? "parse" : null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Done(null, "timeout");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Done(null, ex.GetType().Name);
        }

        FrameCall Done(IntentFrameValue? frame, string? failure)
        {
            var ms = clock.ElapsedMilliseconds;
            if (raw.Length > 0 || failure == "timeout") NoteFrameTime(ms);   // a model that failed at once says nothing about the computer
            if (raw.Length > 0) _smallAnswered = DateTime.UtcNow; // design 56: it is loaded, so the small questions after this one are quick
            Log?.Invoke($"intent frame: {(frame is null ? "failed (" + failure + ")" : frame.Act + "/" + frame.Kind)} in {ms} ms by {model.Id}");
            return new FrameCall(raw, frame, ms, model.Id, failure);
        }
    }
}
