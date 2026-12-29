using System.Diagnostics;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 33, step 1 and 7.3: <c>--reader-node &lt;file&gt; &lt;page&gt; &lt;path, parts split by &gt;&gt; [--model name] [--times n] [--limit seconds]</c>
/// asks the key points of one mind-map node with the whole page as the box, and prints the prompt, the points, the
/// check against the page and the time, the way the map's node card does.
/// </summary>
public static class ReaderNodeCheck
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        if (args.Length < 4 || !File.Exists(args[1]) || !int.TryParse(args[2], out var page))
        {
            Console.WriteLine("usage: --reader-node <file> <page> <\"root > branch > node\"> [--model name] [--times n] [--limit seconds]");
            return 1;
        }

        var path = string.Join(" › ", args[3].Split('>', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var times = Array.IndexOf(args, "--times") is var t and >= 0 && t + 1 < args.Length && int.TryParse(args[t + 1], out var n) ? Math.Max(1, n) : 1;
        // a short limit shows what the card has when the time runs out (R17)
        var limit = Array.IndexOf(args, "--limit") is var at and >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out var seconds) ? Math.Max(1, seconds) : 15;
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        var resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        // 12-11 ruling, as --reader-evidence: --model builtin or an Ollama tag is the model used, or the run stops with the reason
        var named = CogniCustos.Adapters.NamedModel.Of(args);
        if (named is not null)
        {
            if (ReaderEvidenceCheck.UseNamed(runtime, named) is not { } model) return 1;
            resolved = model;
        }
        else if (resolved is null or StandbyModelProvider)
        {
            // no model set up in this home borrows a local Ollama one
            if (CogniCustos.Adapters.NamedModel.NotLocal(runtime) is { } notLocal) { Console.WriteLine(notLocal); return 2; }
            CogniCustos.Adapters.NamedModel.BorrowWhenNone(runtime); // the settings' Ollama address (12-11 ruling)
            resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        }

        Console.WriteLine($"model: {resolved?.Id ?? "none"}");
        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));
        if (reader.Open(args[1]) is { } failure)
        {
            Console.WriteLine($"OPEN FAILED: {failure}");
            return 1;
        }

        var shown = false;
        reader.TracePrompts((system, user) =>
        {
            if (shown) return;
            shown = true;
            Console.WriteLine("system: " + system);
            Console.WriteLine("user:\n  " + user.Replace("\n", "\n  "));
        });
        try
        {
            for (var k = 1; k <= times; k++)
            {
                var sw = Stopwatch.StartNew();
                var result = reader.NodePointsAsync(new ReaderNodeRequest(page, string.Empty, path, false, resolved?.Id ?? string.Empty),
                    TimeSpan.FromSeconds(limit)).GetAwaiter().GetResult();
                if (result is null)
                {
                    Console.WriteLine("node: no file");
                    return 1;
                }

                Console.WriteLine($"run {k}: {result.Status} in {sw.ElapsedMilliseconds} ms, calls {reader.LastNodeCalls}, points {result.Points.Count}, "
                                  + $"with a source {result.Found}, language off {result.LanguageOff}" + (result.Message.Length > 0 ? ", message " + result.Message : ""));
                foreach (var p in result.Points)
                    Console.WriteLine($"  [{(p.FromPage ? "page" : p.Found ? "E7" : p.Possible ? "possible" : "E8")}] {p.Text}" + (p.Quote.Length > 0 ? $"\n       quote: {p.Quote}" : ""));
            }

            return 0;
        }
        finally
        {
            reader.Close();
        }
    }
}
