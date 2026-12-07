namespace CogniCustos.Core;

/// <summary>User test 12-06 (#17): why a dictation stopped.</summary>
public enum DictationEnd { UserStopped, MaxTime, Silence, NoSound, HeardNoText, Failed }

/// <summary>
/// #17: how long a dictation may run. The numbers are first choices (written in the dev log, for Fable to review):
/// one minute at most, 8 seconds of quiet after speech, 15 seconds without any sound at the start.
/// </summary>
public sealed record DictationLimits(TimeSpan Max, TimeSpan QuietAfterSpeech, TimeSpan NoSoundAtStart)
{
    public static DictationLimits Default { get; } = new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(15));
}

/// <summary>The end of a dictation: why, and a reason when it failed.</summary>
public sealed record DictationResult(DictationEnd End, string Error = "")
{
    public bool HeardText { get; init; }
}

/// <summary>
/// Decides when a dictation ends, from the clock and what the recogniser reported. Kept apart from the engine so the
/// rules can be tested without a microphone.
/// </summary>
public sealed class DictationClock
{
    private readonly DictationLimits _limits;
    private readonly DateTime _start;
    private DateTime? _lastSound;
    private bool _heardText;

    public DictationClock(DictationLimits limits, DateTime start)
    {
        _limits = limits;
        _start = start;
    }

    public bool HeardText => _heardText;

    /// <summary>The recogniser heard sound (speech detected or a phrase being formed).</summary>
    public void Sound(DateTime at) => _lastSound = at;

    /// <summary>A phrase came out as text.</summary>
    public void Text(DateTime at)
    {
        _lastSound = at;
        _heardText = true;
    }

    /// <summary>Null while it should go on; else why it ends now.</summary>
    public DictationEnd? Check(DateTime now)
    {
        if (now - _start >= _limits.Max) return DictationEnd.MaxTime;
        if (_lastSound is null) return now - _start >= _limits.NoSoundAtStart ? DictationEnd.NoSound : null;
        if (now - _lastSound.Value >= _limits.QuietAfterSpeech) return _heardText ? DictationEnd.Silence : DictationEnd.HeardNoText;
        return null;
    }
}
