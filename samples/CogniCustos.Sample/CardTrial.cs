using System.Diagnostics;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Documents;

namespace CogniCustos.Sample;

/// <summary>
/// The trial of design 47, 3-3: <c>--cards &lt;file&gt; [--model name] [--lines n]</c> prints the words the program finds in a file, the line without a
/// model, and what a model writes, for a person to read. The file is a document the reader opens, or a .txt with a form feed between its
/// pages. Nothing is stored.
/// </summary>
public static class CardTrial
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
            Console.WriteLine("usage: --cards <file> [--model name] [--lines n]");
            return 1;
        }

        string? Option(string name) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        var wanted = int.TryParse(Option("--lines"), out var n) ? n : 0;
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

        EvalOutput.Header(model?.Id ?? "none (the sentence's own words only)");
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

        var words = CardMaker.Words(pages);
        Console.WriteLine($"{pages.Count} pages, {words.Count(w => w.Other is null)} words, {words.Count(w => w.Other is not null)} pairs");
        foreach (var w in words) Console.WriteLine($"word | p{w.Page} | {w.Front} | {CardMaker.Excerpt(w)} | {w.Quote}");
        var (own, seconds) = (0, new List<double>());
        foreach (var w in words.Take(wanted))
        {
            var problems = new List<string>();
            var clock = Stopwatch.StartNew();
            var line = CardMaker.WriteAsync(w, model, model is not null && !OnDevice.IsUnder(model, CogniCustosRuntime.CardHintFrom), TimeSpan.FromMinutes(2), log: problems.Add).GetAwaiter().GetResult();
            seconds.Add(clock.Elapsed.TotalSeconds);
            if (line.MadeBy == CardMaker.Program) own++;
            Console.WriteLine($"line {seconds.Count,2} | {(line.MadeBy == CardMaker.Program ? "own words" : "model")} | {seconds[^1]:F1} s | {w.Front}\n        [{line.Line}] {line.Line.Length}\n        hint: {line.Hint}\n        from: {w.Quote}"
                + (w.Other is null ? string.Empty : "\n              " + w.OtherQuote));
            foreach (var p in problems) Console.WriteLine("        " + p);
        }

        if (wanted > 0 && seconds.Count > 0) Console.WriteLine($"{seconds.Count - own} of {seconds.Count} by the model; {seconds.Order().ElementAt(seconds.Count / 2):F1} s in the middle, {seconds.Max():F1} s at most");
        return 0;
    }
}
