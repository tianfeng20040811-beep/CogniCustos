using System.Globalization;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>12-24: Main sets the way dates, times and numbers are written (<see cref="SteadyCulture"/>) before anything else, for every thread.</summary>
internal static partial class SelfCheck
{
    private static bool RegionChecks()
    {
        var was = Environment.GetEnvironmentVariable(SteadyCulture.Variable);
        var atStart = CultureInfo.DefaultThreadCurrentCulture is not null; // only Main sets it
        var said = new List<string>();
        try
        {
            foreach (var name in new[] { "th-TH", "id-ID", "ar-SA", "fa-IR", "de-DE", "tr-TR" })
            {
                Environment.SetEnvironmentVariable(SteadyCulture.Variable, name);
                SteadyCulture.Use();
                var text = string.Empty;
                // a new thread, as the timers and downloads have
                var other = new Thread(() => text = new DateTime(2026, 12, 24, 9, 5, 0).ToString("yyyy-MM-dd HH:mm") + $" {1.5}");
                other.Start();
                other.Join();
                if (text != "2026-12-24 09:05 1.5") said.Add(name + " " + text);
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(SteadyCulture.Variable, was);
            SteadyCulture.Use();
        }

        var ok = atStart && said.Count == 0;
        Console.WriteLine($"region   : set at start {atStart}, six other regions write the same text {said.Count == 0}{(said.Count == 0 ? "" : " (" + string.Join("; ", said) + ")")}, ok {ok}");
        return ok;
    }
}
