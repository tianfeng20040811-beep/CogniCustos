using System.Diagnostics;
using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// The reader's question path, run headlessly with the exact prompt printed.
///
///   CogniCustos.Sample.exe --reader-ask "file.pdf" 1 0.1 0.2 0.5 0.4 "这块是什么意思？"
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

        var sw = Stopwatch.StartNew();
        var answer = reader.AskAsync(page, rect[0], rect[1], rect[2], rect[3], question)
            .GetAwaiter().GetResult();

        var trace = reader.LastAskTrace;
        Console.WriteLine($"trace: regionChars={trace.RegionChars} hadBox={trace.HadBox} regionPngBytes={trace.RegionPngBytes}");
        Console.WriteLine($"answer ({sw.ElapsedMilliseconds} ms, {answer.Length} chars):");
        Console.WriteLine(answer);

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
