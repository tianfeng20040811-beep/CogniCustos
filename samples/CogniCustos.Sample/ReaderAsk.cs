using System.Diagnostics;
using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// The reader's question path, run headlessly with the exact prompt printed.
///
///   CogniCustos.Sample.exe --reader-ask "file.pdf" 1 0.1 0.2 0.5 0.4 "这块是什么意思？"
///   … --action explain|mindmap|c-xxxxxxxx  run a quick action (design 14) instead of the question
///   … --consent redact|original|cancel    answer the "before sending to the cloud" question
///                                         the way the dialog would (testing only; without it
///                                         nobody is asked, so flagged text is never sent)
///
/// It exists because "the reader does not answer well" can mean four different things — no
/// text under the box, the box is tiny, the model got no usable context, or the model answered
/// badly — and only the prompt tells them apart.
/// </summary>
public static class ReaderAsk
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        // a scripted answer to the outbound question: the command has no window to show it in
        string? consentArg = null;
        var consentAt = Array.IndexOf(args, "--consent");
        if (consentAt >= 0)
        {
            consentArg = consentAt + 1 < args.Length ? args[consentAt + 1] : string.Empty;
            args = args.Where((_, i) => i != consentAt && i != consentAt + 1).ToArray();
        }

        // design 14, F12: a quick action by id instead of a typed question
        string? actionId = null;
        var actionAt = Array.IndexOf(args, "--action");
        if (actionAt >= 0)
        {
            actionId = actionAt + 1 < args.Length ? args[actionAt + 1] : string.Empty;
            args = args.Where((_, i) => i != actionAt && i != actionAt + 1).ToArray();
        }

        if (args.Length < 2)
        {
            Console.WriteLine("usage: --reader-ask <file> [page=1] [x0=0 y0=0 x1=0 y1=0] [question]");
            return 1;
        }

        var path = args[1];
        var page = args.Length > 2 && int.TryParse(args[2], out var p) ? p : 1;

        var rect = new[] { 0d, 0d, 0d, 0d };
        if (args.Length > 6)
        {
            for (var i = 0; i < 4; i++)
            {
                if (double.TryParse(args[3 + i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var value))
                    rect[i] = value;
            }
        }

        var question = args.Length > 7 ? string.Join(' ', args.Skip(7)) : string.Empty;

        var root = AppRuntime.Home();
        var (runtime, vision) = AppRuntime.Build(root);
        if (consentArg is not null)
        {
            OutboundChoice choice;
            switch (consentArg)
            {
                case "redact": choice = OutboundChoice.SendRedacted; break;
                case "original": choice = OutboundChoice.SendOriginal; break;
                case "cancel": choice = OutboundChoice.Cancel; break;
                default:
                    Console.WriteLine("usage: --consent redact|original|cancel");
                    return 1;
            }

            runtime.Outbound.Consent = new ScriptedConsent(choice);
            Console.WriteLine($"consent: scripted '{consentArg}' (a test stand-in for the dialog)");
        }
        var reader = new RuntimeReaderService(runtime, vision);
        reader.TracePrompts((system, user) =>
        {
            Console.WriteLine("---- system ----");
            Console.WriteLine(system);
            Console.WriteLine("---- user ----");
            Console.WriteLine(user);
            Console.WriteLine("---- end prompt ----");
        });

        if (reader.Open(path) is { } failure)
        {
            Console.WriteLine("OPEN FAILED: " + failure);
            return 1;
        }

        Console.WriteLine($"open: {reader.Title} · {reader.PageCount} pages · page {page}");
        Console.WriteLine($"rect: {rect[0]},{rect[1]} → {rect[2]},{rect[3]}   question: {(question.Length == 0 ? "(default)" : question)}");

        if (actionId is not null) return RunAction(reader, runtime, page, rect, actionId);

        var sw = Stopwatch.StartNew();
        var answered = reader.AskCheckedAsync(page, rect[0], rect[1], rect[2], rect[3], question)
            .ContinueWith(t => t.Exception?.InnerException is CogniCustos.Ui.ViewModels.ReaderAskFailedException none
                ? new CogniCustos.Ui.ViewModels.ReaderAnswer($"({none.Status}) {none.Message}") : t.GetAwaiter().GetResult(), TaskScheduler.Default)
            .GetAwaiter().GetResult();
        var answer = answered.Text;

        var trace = reader.LastAskTrace;
        Console.WriteLine($"trace: regionChars={trace.RegionChars} hadBox={trace.HadBox} regionPngBytes={trace.RegionPngBytes}");
        Console.WriteLine($"answer ({sw.ElapsedMilliseconds} ms, {answer.Length} chars):");
        Console.WriteLine(answer);
        // design 23, R19 (S10): T4 under the answer and the language its button translates into
        Console.WriteLine($"note   : {answered.Note}");
        Console.WriteLine($"translate to: {(answered.TranslateTo.Length > 0 ? answered.TranslateTo : "-")}");

        // what "add to review sheet" would keep: the model's one-line key point, or the cut-out
        // fallback when no model writes one
        sw.Restart();
        var point = reader.KeyPointAsync(question, answer).GetAwaiter().GetResult();
        Console.WriteLine(point is null
            ? $"key point ({sw.ElapsedMilliseconds} ms): none from the model -> fallback: {CogniCustos.Ui.ViewModels.ReviewText.Fallback(answer)}"
            : $"key point ({sw.ElapsedMilliseconds} ms, {point.Length} chars): {point}");

        // what the outbound gate decided, newest last (the audit never holds the values)
        foreach (var record in runtime.Audit.Recent(5))
            Console.WriteLine($"outbound: {record.Decision,-20} flagged={record.Flagged} {record.Length,5} chars  {record.Provider}  [{string.Join("; ", record.Reasons)}]");

        reader.Close();
        return answer.Length == 0 ? 2 : 0;
    }

    /// <summary>Design 14: one quick action, its status, trace and text; a map is also read into an outline.</summary>
    private static int RunAction(RuntimeReaderService reader, CogniCustosRuntime runtime, int page, double[] rect, string actionId)
    {
        var sw = Stopwatch.StartNew();
        var result = reader.RunActionAsync(page, rect[0], rect[1], rect[2], rect[3], actionId).GetAwaiter().GetResult();
        Console.WriteLine($"action : {actionId}");
        Console.WriteLine($"status : {result.Status}");
        if (result.Message.Length > 0) Console.WriteLine($"message: {result.Message}");
        if (result.Note.Length > 0) Console.WriteLine($"note   : {result.Note}");
        if (reader.LastActionTrace is { } t)
            Console.WriteLine($"trace  : page {t.Page}, selection {t.SelectionChars} chars, used {t.UsedChars}, page text {t.PageChars}, form {t.Form}, model {t.ModelId}, {t.Milliseconds} ms");
        Console.WriteLine($"text ({sw.ElapsedMilliseconds} ms, {result.Text.Length} chars):");
        Console.WriteLine(result.Text);

        var form = ReaderActionRules.Find(SettingsStore.Load(runtime.SettingsPath).Reader, actionId)?.Form;
        // design 50, C12: what the reader does next with a text result that has no usable highlight marks
        if (result.IsOk && form == ReaderActionCatalog.FormText && result.TranslateTo is null && actionId is not (ReaderActionCatalog.Quiz or ReaderActionCatalog.Translate))
        {
            var kept = CogniCustos.Ui.ViewModels.ReaderHighlights.Clean(result.Text);
            var own = CogniCustos.Ui.ViewModels.ReaderHighlights.HasMarks(kept);
            sw.Restart();
            var marked = own || result.Cloud ? null : reader.MarkHighlightsAsync(kept, result.ModelId).GetAwaiter().GetResult();
            var words = CogniCustos.Ui.ViewModels.ReaderHighlights.Find(marked ?? kept).Select(m => m.Words).ToList();
            Console.WriteLine($"marks  : {(own ? "the model's own" : marked is not null ? "asked once more" : "none")}, {sw.ElapsedMilliseconds} ms, switch shown {reader.MarksHighlights || words.Count > 0}: {string.Join(" | ", words)}");
        }
        // design 33, 7.3 (N2): how many steps the interface reads and how many numbers were hidden
        if (result.IsOk && form == ReaderActionCatalog.FormFlow)
        {
            var steps = CogniCustos.Ui.ViewModels.AnswerFlow.Parse(result.Text);
            Console.WriteLine($"flow   : {(steps is null ? "NOT READ (fewer than 3 steps)" : steps.Count + " steps")}, hidden numbers {result.HiddenNumbers}");
        }
        if (result.IsOk && form == ReaderActionCatalog.FormMap)
        {
            var map = CogniCustos.Ui.ViewModels.MindMapOutline.Parse(result.Text, reader.Title + " · p" + page);
            if (map is null) Console.WriteLine("PARSE FAILED");
            else
            {
                Console.WriteLine($"outline: {map.NodeCount} nodes, root added {map.RootAdded}, trimmed {map.Trimmed}");
                Console.WriteLine(CogniCustos.Ui.ViewModels.MindMapOutline.ToMarkdown(map.Root));
            }
        }

        foreach (var record in runtime.Audit.Recent(5))
            Console.WriteLine($"outbound: {record.Decision,-20} flagged={record.Flagged} {record.Length,5} chars  {record.Provider}  [{string.Join("; ", record.Reasons)}]");
        reader.Close();
        return result.IsOk ? 0 : 2;
    }

    /// <summary>Answers every outbound question the same way.</summary>
    private sealed class ScriptedConsent(OutboundChoice choice) : IOutboundConsent
    {
        public Task<OutboundChoice> AskAsync(OutboundQuestion question, CancellationToken ct = default)
        {
            Console.WriteLine($"asked: {question.Findings.Count} place(s) -> {choice}");
            foreach (var finding in question.Findings)
                Console.WriteLine($"  {finding.Kind}: {finding.After}");
            return Task.FromResult(choice);
        }
    }
}
