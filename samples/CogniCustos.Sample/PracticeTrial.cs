using System.Diagnostics;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Documents;

namespace CogniCustos.Sample;

/// <summary>
/// The trial of design 47, 3-1: <c>--practice &lt;file&gt; [--choice n] [--model name]</c> prints every question the program makes from a file, and
/// n multiple-choice questions of a model with what the checks of R7 said, for a person to read. The file is a document the reader opens, or a
/// .txt with a form feed between its pages. Nothing is stored.
/// </summary>
public static class PracticeTrial
{
    public static int Run(string[] args)
    {
        using (EvalOutput.Begin()) return RunPathless(args);
    }

    private static int RunPathless(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        if (args.Length < 2 || !File.Exists(args[1]))
        {
            EvalOutput.Header("none (not started)");
            Console.WriteLine("usage: --practice <file> [--choice n] [--model name]");
            return 1;
        }

        string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        var wanted = int.TryParse(Option("--choice"), out var n) ? n : 0;
        var root = AppRuntime.Home();
        var (runtime, _) = AppRuntime.Build(root, borrowLocalModel: false);
        IConstrainedModelProvider? model = null;
        if (wanted > 0)
        {
            if (Adapters.NamedModel.Of(args) is { } named)
            {
                if (ReaderEvidenceCheck.UseNamed(runtime, named) is null)
                {
                    EvalOutput.Header($"none (--model {named} cannot be used)");
                    return 1;
                }
            }
            else if (runtime.Models.Resolve(ModelRole.Reasoning) is null or StandbyModelProvider) Adapters.NamedModel.BorrowWhenNone(runtime);

            model = OnDevice.Reasoning(runtime.Models) as IConstrainedModelProvider;
            if (model is null)
            {
                EvalOutput.Header("none (no model on this computer)");
                return 2;
            }
        }

        EvalOutput.Header(model?.Id ?? "none (fill-in only)");
        var pages = new List<(int Page, string Text)>();
        if (Path.GetExtension(args[1]).Equals(".txt", StringComparison.OrdinalIgnoreCase))
            pages.AddRange(File.ReadAllText(args[1]).Split('\f').Select((text, i) => (i + 1, text)));
        else if (DocumentOpener.TryOpen(args[1], root, out var why, null) is { } opened)
            using (opened.Book)
                for (var p = 1; p <= opened.Book.PageCount; p++) pages.Add((p, opened.Book.Text(p)));
        else
        {
            Console.WriteLine("cannot open it: " + why);
            return 1;
        }

        var sources = pages.SelectMany(p => PracticeMaker.Sources(p.Text).Select(s => (p.Page, Source: s))).ToList();
        foreach (var (page, text) in pages) Console.WriteLine($"page {page}: {PracticeMaker.Usable(text).Count} sentences of the right kind, {PracticeMaker.Sources(text).Count} with an answer");
        for (var i = 0; i < sources.Count; i++)
        {
            var (page, s) = sources[i];
            Console.WriteLine($"fill {i + 1,2} | p{page} | {s.From} | {s.Answer} | {PracticeMaker.Gap(s.Quote, s.Answer)}");
        }

        // the sentences nothing was asked about: what the rules of R3 miss
        foreach (var (page, text) in pages)
            foreach (var left in PracticeMaker.Usable(text).Except(PracticeMaker.Sources(text).Select(s => s.Quote)))
                Console.WriteLine($"none    | p{page} | {left}");

        var random = new Random(47);
        var (made, first, seconds) = (0, 0, new List<double>());
        foreach (var (page, source) in sources.Take(wanted))
        {
            var problems = new List<string>();
            var clock = Stopwatch.StartNew();
            var q = PracticeMaker.MakeAsync(page, source, model, random, TimeSpan.FromMinutes(3), log: problems.Add).GetAwaiter().GetResult();
            seconds.Add(clock.Elapsed.TotalSeconds);
            if (q.Kind == PracticeKinds.Choice) made++;
            if (problems.Count == 0) first++;
            Console.WriteLine($"choice {seconds.Count,2} | {(q.Kind == PracticeKinds.Choice ? "asked" : "fell back on a gap")} | {seconds[^1]:F1} s | {source.Quote}");
            foreach (var p in problems) Console.WriteLine("           " + p);
            if (q.Kind != PracticeKinds.Choice) continue;
            Console.WriteLine("       Q   " + q.Question);
            foreach (var option in q.Options) Console.WriteLine($"       {(option == q.Answer ? "[x]" : "[ ]")} {option}");
        }

        if (wanted > 0)
            Console.WriteLine($"{made} of {seconds.Count} are multiple choice, {first} on the first try; {seconds.Order().ElementAt(seconds.Count / 2):F1} s in the middle, {seconds.Max():F1} s at most");
        return 0;
    }
}
