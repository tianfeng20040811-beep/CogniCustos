using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06 (#17): when a dictation stops.</summary>
internal static partial class Program
{
    private static Task DictationChecksAsync() =>
        Check("dictation (#17): 15 s of nothing at the start, 8 s quiet after words, sound with no words, one minute at most", () =>
        {
            var t0 = new DateTime(2026, 12, 6, 20, 0, 0);
            var quietStart = new DictationClock(DictationLimits.Default, t0);
            var a = quietStart.Check(t0.AddSeconds(14)) is null && quietStart.Check(t0.AddSeconds(15)) == DictationEnd.NoSound;
            var spoke = new DictationClock(DictationLimits.Default, t0);
            spoke.Text(t0.AddSeconds(3));
            var b = spoke.Check(t0.AddSeconds(10)) is null && spoke.Check(t0.AddSeconds(11)) == DictationEnd.Silence;
            var noise = new DictationClock(DictationLimits.Default, t0);
            noise.Sound(t0.AddSeconds(2));
            var c = noise.Check(t0.AddSeconds(10)) == DictationEnd.HeardNoText;
            var talker = new DictationClock(DictationLimits.Default, t0);
            for (var s = 1; s < 60; s += 5) talker.Text(t0.AddSeconds(s));
            var d = talker.Check(t0.AddSeconds(59)) is null && talker.Check(t0.AddSeconds(60)) == DictationEnd.MaxTime;
            Console.WriteLine($"      no sound {a}; quiet after words {b}; sound without words {c}; a minute {d}");
            return Task.FromResult(a && b && c && d);
        });
}
