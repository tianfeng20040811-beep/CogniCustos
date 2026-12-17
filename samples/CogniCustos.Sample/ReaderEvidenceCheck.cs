using System.Diagnostics;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 27, step 7 and 7.3: <c>--reader-evidence &lt;file&gt; &lt;page&gt; &lt;action&gt;</c> runs one quick action on the whole page,
/// cuts the result into points (R21) and looks each up on the page (R22–R29), the way the reader does after a result.
/// </summary>
public static class ReaderEvidenceCheck
{
    /// <summary>Design 34, 5.5 and 10.1: the build, model and time lines first, and no path anywhere in the output.</summary>
    public static int Run(string[] args)
    {
        using (EvalOutput.Begin())
        {
            try
            {
                return RunPathless(args);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 12-14 review, after the push: a file that is busy or not allowed stopped the run with the exception and its
                // path on stderr; now one line without the path (the message is left out because it holds the path)
                if (!EvalOutput.HeaderDone) EvalOutput.Header("none (stopped before a model was chosen)");
                Console.WriteLine($"cannot read a file: {ex.GetType().Name}");
                return 2;
            }
        }
    }

    /// <summary>
    /// 12-14 review of the post-push fixes: an early exit (the usage line, no local model) also starts with build, model, time,
    /// as <c>--voice-file</c>'s Stop does.
    /// </summary>
    private static int Stop(string model, string line, int code)
    {
        if (!EvalOutput.HeaderDone) EvalOutput.Header(model);
        Console.WriteLine(line);
        return code;
    }

    private static int RunPathless(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        // 7.3 material: a made-up three-page handout (page 2 holds the stack sentences and a hyphen across a line)
        if (args.Length >= 3 && args[1] == "--make-sample")
        {
            SelfCheck.BuildTextPdf(args[2],
            [
                "ABC123 Lecture 3: Data structures. This week: stacks and queues.",
                "A stack is a last-in, first-out (LIFO) data structure. Push adds an item to the top; pop removes the top item. " +
                "An undo list is a com-\nmon example of a stack.",
                "A queue is first-in, first-out (FIFO). Enqueue adds at the back; dequeue removes from the front.",
            ]);
            Console.WriteLine("made " + args[2]);
            return 0;
        }

        // 7.3: a made-up 45-page handout for "让 AI 起名"
        if (args.Length >= 3 && args[1] == "--make-sample45")
        {
            var topics = new[] { "requirements", "use cases", "actors", "class diagrams", "sequence diagrams", "testing", "stacks", "queues", "trees" };
            SelfCheck.BuildTextPdf(args[2], Enumerable.Range(1, 45)
                .Select(p => $"Week {(p + 4) / 5}: {topics[p % topics.Length]}. Page {p} explains {topics[p % topics.Length]} with one small example.").ToList());
            Console.WriteLine("made " + args[2]);
            return 0;
        }

        // 7.3: the names the model suggests for the first 40 pages, ten per call, with the time taken
        if (args.Length >= 3 && args[2] == "--names" && File.Exists(args[1]))
            return Names(args);

        if (args.Length < 4 || !File.Exists(args[1]) || !int.TryParse(args[2], out var page))
            return Stop("none (not started)",
                "usage: --reader-evidence <file> <page> <explain|deep|example|quiz|mindmap|translate> [--model name] [--map-lang zh|en|both]", 1);

        var actionId = args[3];
        // 12-11 ruling (10:14): --points <file> looks up fixed points ("point || known sentence" or "point || -") instead of a result
        if (actionId == "--points" && args.Length >= 5 && File.Exists(args[4])) return Points(args, page);
        var root = AppRuntime.Home();
        var (runtime, vision) = AppRuntime.Build(root, borrowLocalModel: false);
        var resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        // 12-11 ruling: --model builtin or an Ollama tag is the model used, or the run stops with the reason
        var named = CogniCustos.Adapters.NamedModel.Of(args);
        if (named is not null)
        {
            if (UseNamed(runtime, named) is not { } model)
            {
                EvalOutput.Header($"none (--model {named} cannot be used)");
                return 1;
            }

            resolved = model;
        }
        else if (resolved is null or StandbyModelProvider)
        {
            // as --reader-check: no model set up in this home borrows a local Ollama one
            if (CogniCustos.Adapters.NamedModel.NotLocal(runtime) is { } notLocal) return Stop("none (no local model)", notLocal, 2);
            CogniCustos.Adapters.NamedModel.BorrowWhenNone(runtime); // the settings' Ollama address (12-11 ruling)
            resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        }

        EvalOutput.Header(resolved?.Id ?? "none");

        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));
        if (reader.Open(args[1]) is { } failure)
        {
            Console.WriteLine($"OPEN FAILED: {failure}");
            return 1;
        }

        try
        {
            var sw = Stopwatch.StartNew();
            // design 27, R80–R82: --map-lang zh|en|both asks a map in that language (the service retries once when it is wrong)
            var mapLanguage = Array.IndexOf(args, "--map-lang") is var ml and >= 0 && ml + 1 < args.Length ? args[ml + 1] : null;
            var result = reader.RunActionAsync(page, 0, 0, 1, 1, actionId, mapLanguage).GetAwaiter().GetResult();
            Console.WriteLine($"action: {actionId} {result.Status} in {sw.ElapsedMilliseconds} ms, model {result.ModelId}, cloud {result.Cloud}"
                              + (mapLanguage is null ? "" : $", map language {mapLanguage}, mostly Chinese {ReaderPromptRules.MostlyChinese(result.Text)}"));
            if (result.Note.Length > 0) Console.WriteLine("note: " + result.Note);
            Console.WriteLine("  " + result.Text.Replace("\n", "\n  "));
            if (!result.IsOk) return 1;

            // 12-10 ruling on P2-b: --map-translate presses 「翻成中文」 when the map still came back in the wrong language
            if (Array.IndexOf(args, "--map-translate") >= 0)
            {
                if (result.TranslateTo.Length == 0)
                {
                    Console.WriteLine("map translate: not offered (the language check passed)");
                    return 0;
                }

                var parsed = MindMapOutline.Parse(result.Text, "map");
                var outline = parsed is null ? result.Text : MindMapOutline.ToMarkdown(parsed.Root);
                sw.Restart();
                var reply = runtime.TranslateAnswerAsync(MindMapTranslation.Numbered(MindMapTranslation.Nodes(outline)), "zh", result.ModelId)
                    .GetAwaiter().GetResult();
                var rebuilt = reply is null ? null : MindMapTranslation.Rebuild(outline, result.TranslateTo, reply);
                Console.WriteLine($"map translate ({result.TranslateTo}) in {sw.ElapsedMilliseconds} ms: "
                                  + (rebuilt is null ? "nothing came back in Chinese" : $"in Chinese {MindMapTranslation.InChinese(rebuilt)}"));
                Console.WriteLine("  " + (rebuilt ?? reply ?? string.Empty).Replace("\n", "\n  "));
                return 0;
            }

            var form = ReaderActionForms.Of(actionId);
            IReadOnlyList<string> points;
            if (form == ReaderActionForms.Flow)
            {
                // design 33, 7.3 (N2): the steps as the interface reads them are what is looked up (R58)
                var steps = AnswerFlow.Parse(result.Text);
                Console.WriteLine($"flow: {(steps is null ? "NOT READ (fewer than 3 steps)" : steps.Count + " steps")}, hidden numbers {result.HiddenNumbers}");
                points = steps ?? [];
            }
            else points = ReaderItems.Split(result.Text, actionId, form);
            Console.WriteLine($"points: {points.Count}");
            if (actionId == ReaderActionIds.Translate)
            {
                Console.WriteLine("evidence: not run for a translation (E6)");
                return 0;
            }

            sw.Restart();
            var run = reader.EvidenceAsync(page, 0, 0, 1, 1, points, result.ModelId, result.Cloud, TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            if (run is null)
            {
                Console.WriteLine("evidence: nothing to look up with");
                return 0;
            }

            Console.WriteLine($"evidence: {run.Outcome} in {sw.ElapsedMilliseconds} ms, found {run.Found} of {run.Asked}, extra {run.Extra}, timed out {run.TimedOut}, picture text {run.PictureText}");
            foreach (var p in run.Points)
                Console.WriteLine($"  {p.Index}. [{p.State}] {Clip(p.Text, 90)}" + (p.Quote.Length > 0 ? $"\n     source: {Clip(p.Quote, 160)}" : ""));
            return 0;
        }
        finally
        {
            reader.Close();
        }
    }

    /// <summary>
    /// 12-11 ruling (10:14), acceptance: each line of the points file is "point || a piece of the sentence it must find" or
    /// "point || -" (not on the page). Prints the page's numbered sentences, each point's state and quote, and a tally.
    /// <c>--model builtin</c> or an Ollama tag picks the model.
    /// </summary>
    private static int Points(string[] args, int page)
    {
        var lines = File.ReadAllLines(args[4]).Where(l => l.Contains("||")).Select(l => l.Split("||", 2)).ToList();
        var root = AppRuntime.Home();
        var (runtime, vision) = AppRuntime.Build(root, borrowLocalModel: false);
        // no --model means the built-in model, as before
        var pointsModel = CogniCustos.Adapters.NamedModel.Of(args) ?? "builtin";
        if (UseNamed(runtime, pointsModel) is not { } provider)
        {
            EvalOutput.Header($"none (--model {pointsModel} cannot be used)");
            return 1;
        }

        EvalOutput.Header(provider.Id);
        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));
        if (reader.Open(args[1]) is { } failure)
        {
            Console.WriteLine($"OPEN FAILED: {failure}");
            return 1;
        }

        try
        {
            var sentences = EvidencePick.Sentences(ReaderEvidence.SourceText(reader.PageText(page), reader.PageText(page)));
            Console.WriteLine($"page {page}: {sentences.Count} sentences");
            for (var k = 0; k < sentences.Count; k++) Console.WriteLine($"  [{k + 1}] {Clip(sentences[k].Replace('\n', ' '), 140)}");
            var points = lines.Select(l => l[0].Trim()).ToList();
            var sw = Stopwatch.StartNew();
            var run = reader.EvidenceAsync(page, 0, 0, 1, 1, points, provider.Id, false, TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
            if (run is null) return 1;
            Console.WriteLine($"evidence: {run.Outcome} in {sw.ElapsedMilliseconds} ms, found {run.Found} of {run.Asked}, timed out {run.TimedOut}");
            int right = 0, wrong = 0, emptyOk = 0, emptyBad = 0;
            foreach (var p in run.Points)
            {
                var want = lines[p.Index - 1][1].Trim();
                var found = p.State == ReaderEvidenceStates.Found;
                string verdict;
                if (want == "-") { verdict = found ? "NEGATIVE FILLED" : "negative empty"; if (found) emptyBad++; else emptyOk++; }
                else if (!found) verdict = "missed";
                else if (ReaderEvidence.Normalize(p.Quote).Contains(ReaderEvidence.Normalize(want), StringComparison.Ordinal)) { verdict = "right sentence"; right++; }
                else { verdict = "WRONG SENTENCE"; wrong++; }
                Console.WriteLine($"  {p.Index}. [{p.State}] {verdict}: {Clip(p.Text, 90)}" + (p.Quote.Length > 0 ? $"\n     source: {Clip(p.Quote.Replace('\n', ' '), 160)}" : ""));
            }

            Console.WriteLine($"tally: right {right}, wrong {wrong}, negatives empty {emptyOk}, negatives filled {emptyBad}");
            return 0;
        }
        finally
        {
            reader.Close();
        }
    }

    private static int Names(string[] args)
    {
        var (runtime, vision) = AppRuntime.Build(AppRuntime.Home(), borrowLocalModel: false);
        if (CogniCustos.Adapters.NamedModel.Of(args) is { } named)
        {
            if (UseNamed(runtime, named) is null)
            {
                EvalOutput.Header($"none (--model {named} cannot be used)");
                return 1;
            }
        }
        else
        {
            // no --model: borrow qwen2.5:7b when Ollama has it, as before
            if (CogniCustos.Adapters.NamedModel.NotLocal(runtime) is { } notLocal) return Stop("none (no local model)", notLocal, 2);
            CogniCustos.Adapters.NamedModel.BorrowWhenNone(runtime); // the settings' Ollama address (12-11 ruling)
        }

        EvalOutput.Header(runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning)?.Id ?? "none");
        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));
        if (args.Contains("--show-prompt"))
        {
            var shown = false;
            reader.TracePrompts((system, user) =>
            {
                if (shown) return;
                shown = true;
                Console.WriteLine("system: " + system);
                Console.WriteLine("user: " + user);
            });
        }

        if (reader.Open(args[1]) is { } failure)
        {
            Console.WriteLine($"OPEN FAILED: {failure}");
            return 1;
        }

        try
        {
            var sw = Stopwatch.StartNew();
            var usable = 0;
            for (var first = 1; first <= Math.Min(40, reader.PageCount); first += 10)
            {
                var batch = Enumerable.Range(first, Math.Min(10, reader.PageCount - first + 1)).ToList();
                var names = reader.SuggestPageNamesAsync(batch).GetAwaiter().GetResult();
                usable += names?.Count ?? 0;
                Console.WriteLine($"pages {batch[0]}-{batch[^1]}: {names?.Count.ToString() ?? "no model"} names: "
                                  + string.Join("; ", (names ?? []).Select(n => n.Page + "=" + n.Name)));
            }

            Console.WriteLine($"names: {usable} usable of 40 in {sw.ElapsedMilliseconds} ms");
            return 0;
        }
        finally
        {
            reader.Close();
        }
    }

    /// <summary>The named model as the only reasoning model, or null after printing why it cannot be used (Ollama's address from the settings); --reader-node too.</summary>
    internal static CogniCustos.Contracts.IModelProvider? UseNamed(CogniCustosRuntime runtime, string named)
    {
        var (model, reason) = CogniCustos.Adapters.NamedModel.Use(runtime, named);
        if (model is null) Console.WriteLine($"MODEL FAILED: --model {named}: {reason}");
        return model;
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max] + "…";
}
