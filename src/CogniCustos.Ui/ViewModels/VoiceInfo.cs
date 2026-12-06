namespace CogniCustos.Ui.ViewModels;

/// <summary>Which speech recogniser the composer's microphone would use, and why not when not.</summary>
public sealed record VoiceInfo(bool Available, string Engine, string Detail)
{
    public static readonly VoiceInfo None = new(false, "none", "");
}

/// <summary>One utterance turned into text (or the reason it was not).</summary>
public sealed record VoiceResult(bool Ok, string Text, string Error, long ElapsedMs, string Engine);

/// <summary>User test 12-06 (#17): why a dictation stopped (the same ends as Core's).</summary>
public enum VoiceEnd { UserStopped, MaxTime, Silence, NoSound, HeardNoText, Failed }

/// <summary>The end of a dictation.</summary>
public sealed record VoiceDictation(VoiceEnd End, string Error = "");
