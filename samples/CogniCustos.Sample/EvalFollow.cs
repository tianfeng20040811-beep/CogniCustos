using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 50, A, the pass line: the yes/no question on a fixed set of made-up sentences, with the model this data folder uses.
///
///   CogniCustos.Sample.exe --eval-follow eval\follow-32.txt
///
/// A line is "guide | &lt;topic title&gt; | &lt;sentence&gt; | yes" or "picture | &lt;text in the picture&gt; | &lt;sentence&gt; | no". Of each kind at most one
/// "no" may be read as yes, and more than half of the "yes" have to be found; the exit code is 0 when every kind does.
/// </summary>
internal static class EvalFollow
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var file = args.Length > 1 ? args[1] : null;
        if (file is null || !File.Exists(file))
        {
            Console.Error.WriteLine("usage: --eval-follow <set.txt>");
            return 2;
        }

        var rows = File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#')
            .Select(l => l.Split('|', StringSplitOptions.TrimEntries)).ToList();
        if (rows.FirstOrDefault(r => r.Length != 4 || r[0] is not ("guide" or "picture") || r[3] is not ("yes" or "no")) is { } bad)
        {
            Console.Error.WriteLine("set file: " + string.Join(" | ", bad));
            return 2;
        }

        var (runtime, _) = AppRuntime.Build(AppRuntime.Home());
        var model = OnDevice.Reasoning(runtime.Models);
        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {model?.Id ?? "(none on this computer)"}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Console.WriteLine(Measure.OllamaLine(runtime.LocalModels.OllamaBaseUrl));
        if (model is null) return 1;
        var failed = 0;
        runtime.Log += line => { if (line.StartsWith("about the ", StringComparison.Ordinal) && !line.Contains("answer\"", StringComparison.Ordinal)) failed++; };
        // the model is loaded first, with no time limit of the program's: a call that is late twice stops the small questions (12-23, the 7B)
        if (model is IConstrainedModelProvider asked)
            asked.CompleteConstrainedAsync(FollowUp.System(FollowKind.Guide), FollowUp.User(FollowKind.Guide, "到点提醒", "好的"), FollowUp.Output).GetAwaiter().GetResult();
        var pass = true;
        foreach (var kind in rows.GroupBy(r => r[0]))
        {
            int right = 0, takenYes = 0, foundYes = 0, yes = 0;
            var times = new List<long>();
            foreach (var row in kind)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var follows = runtime.FollowsAsync(row[0] == "guide" ? FollowKind.Guide : FollowKind.Picture, row[1], string.Empty, row[2]).GetAwaiter().GetResult();
                times.Add(clock.ElapsedMilliseconds);
                var expected = row[3] == "yes";
                if (expected) { yes++; if (follows) foundYes++; }
                else if (follows) takenYes++;
                if (follows == expected) right++;
                else Console.WriteLine($"  wrong : {row[0]} | {row[2]} -> {(follows ? "yes" : "no")}");
            }

            var ok = takenYes <= 1 && foundYes * 2 > yes;
            pass &= ok;
            Console.WriteLine($"{kind.Key,-7}: {right}/{kind.Count()} right; yes found {foundYes}/{yes}, no taken for yes {takenYes}/{kind.Count() - yes}; median {times.OrderBy(t => t).ElementAt(times.Count / 2)} ms; {(ok ? "passes" : "does not pass")}");
        }

        if (failed > 0) Console.WriteLine($"no answer: {failed} (each counted as no)");
        return pass ? 0 : 1;
    }
}
