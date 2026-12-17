using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// 12-17 ruling (待定 item 4, package check): <c>--ask ... --today 2026-12-14 [HH:mm]</c> fixes the day the turns count from, so a
/// package check reads the same dates on any day. It sets the runtime's <see cref="CogniCustosRuntime.FrameClock"/>, as the case
/// runner's "today" lines do; only the command line uses it, never the window. No time given: 09:00, the case runner's default.
/// </summary>
public static class AskToday
{
    private static readonly Regex Clock = new(@"^([01]?\d|2[0-3]):([0-5]\d)$", RegexOptions.CultureInvariant);

    /// <summary>The arguments without "--today" and its value(s); the fixed now (null when not given); a problem when the date does not read.</summary>
    public static (string[] Others, DateTime? Today, string? Problem) Take(string[] args)
    {
        var at = Array.IndexOf(args, "--today");
        if (at < 0) return (args, null, null);
        if (at + 1 >= args.Length
            || !DateTime.TryParseExact(args[at + 1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return (args, null, "--today needs a date written yyyy-MM-dd, with an optional HH:mm after it: --today 2026-12-14 [09:00]");

        var time = new TimeSpan(9, 0, 0);
        var taken = 2;
        if (at + 2 < args.Length && Clock.Match(args[at + 2]) is { Success: true } m)
        {
            time = new TimeSpan(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), 0);
            taken = 3;
        }

        return ([.. args.Take(at), .. args.Skip(at + taken)], day.Date + time, null);
    }

    /// <summary>Every turn of this run counts from <paramref name="now"/>, said on <paramref name="say"/>; nothing when it is null.</summary>
    public static void Use(CogniCustosRuntime runtime, DateTime? now, TextWriter? say = null)
    {
        if (now is not { } fixedNow) return;
        runtime.FrameClock = () => fixedNow;
        say?.WriteLine($"today    : {fixedNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} (--today)");
    }
}
