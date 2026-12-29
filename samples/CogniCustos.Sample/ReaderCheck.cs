using System.Diagnostics;
using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Headless proof that the point-read pipeline works on a real file: open, rasterise,
/// read the text layer, run the whole-file outline, then ask one question about one box.
///
/// Run it with a course PDF and, once, with a docx to exercise the Office conversion:
///   CogniCustos.Sample.exe --reader-check "…/0. Briefing CAT 304_Sem I_26.pdf"
///   CogniCustos.Sample.exe --reader-check "…/CogniCustos_Extended_Proposal_clean.docx"
/// It uses Ollama when it is running and degrades honestly when it is not.
/// </summary>
public static class ReaderCheck
{
    public static int Run(string path)
    {
        // The report is Chinese; write UTF-8 even when the shell redirects it to a file.
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }

        if (!File.Exists(path))
        {
            Console.WriteLine($"no such file: {path}");
            return 1;
        }

        var root = AppRuntime.Home();

        // 12-06 (user test round 2): the same model the app would use (the settings' built-in or Ollama model), so a
        // built-in 1.5B run shows why the outline or the answer fell back; the reader's own failures are printed
        var (runtime, vision) = AppRuntime.Build(root, borrowLocalModel: false);
        var resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        if (resolved is null or StandbyModelProvider)
        {
            if (CogniCustos.Adapters.NamedModel.NotLocal(runtime) is { } notLocal) { Console.WriteLine(notLocal); return 2; }
            CogniCustos.Adapters.NamedModel.BorrowWhenNone(runtime); // the settings' Ollama address (12-11 ruling)
            resolved = runtime.Models.Resolve(CogniCustos.Contracts.ModelRole.Reasoning);
        }

        Console.WriteLine($"model: {resolved?.Id ?? "none"}{(resolved is null or StandbyModelProvider ? " — the outline will fall back" : "")}");
        Console.WriteLine($"vision: {vision.Id} available={vision.IsAvailable}");

        var reader = new RuntimeReaderService(runtime, vision, message => Console.WriteLine("  log: " + message));

        var sw = Stopwatch.StartNew();
        if (reader.Open(path) is { } failure)
        {
            Console.WriteLine($"OPEN FAILED: {failure}");
            return 1;
        }

        Console.WriteLine($"open:   {reader.Title} · {reader.PageCount} pages in {sw.ElapsedMilliseconds} ms");

        sw.Restart();
        var page = reader.Render(1, 1400);
        Console.WriteLine(page is null
            ? "render: FAILED"
            : $"render: {page.Width}x{page.Height} in {sw.ElapsedMilliseconds} ms ({page.Bgra.Length / 1024} KB)");

        var text = reader.PageText(1);
        Console.WriteLine($"text:   p1 has {text.Length} chars: {Clip(text.Replace("\n", " "), 140)}");

        sw.Restart();
        var outline = reader.OutlineAsync().GetAwaiter().GetResult();
        Console.WriteLine($"outline ({sw.ElapsedMilliseconds} ms):");
        Console.WriteLine("  summary: " + Clip(outline.Summary.Replace("\n", " "), 400));
        // design 27, R1 and R9: the contents are the pages; print how the first ones start (the tips)
        for (var p = 1; p <= Math.Min(10, reader.PageCount); p++)
            Console.WriteLine($"  p{p}: {reader.PageHead(p)}");
        if (reader.PageCount > 10) Console.WriteLine($"  … {reader.PageCount - 10} more pages");

        // A box across the upper third of page 1: on a title slide that is the title block.
        var region = reader.TextIn(1, 0.04, 0.12, 0.96, 0.42);
        Console.WriteLine($"region: {region.Length} chars under the box: {Clip(region, 120)}");

        sw.Restart();
        var answer = reader.AskTextAsync(1, 0.04, 0.12, 0.96, 0.42, "这块内容在讲什么？我该怎么用它？")
            .GetAwaiter().GetResult();
        Console.WriteLine($"answer ({sw.ElapsedMilliseconds} ms):");
        Console.WriteLine("  " + Clip(answer.Replace("\n", "\n  "), 900));

        // Keep one page as a PNG so the result can be looked at without the window.
        var dump = Path.Combine(root, "reader-check");
        Directory.CreateDirectory(dump);
        var firstPage = reader.Render(1, 1200);
        if (firstPage is not null)
        {
            var file = Path.Combine(dump, "page1.png");
            File.WriteAllBytes(file, CogniCustos.Documents.PngEncoder.FromBgra(firstPage.Width, firstPage.Height, firstPage.Bgra));
            Console.WriteLine("page image: " + file);
        }

        reader.Close();
        Console.WriteLine("OK");
        return 0;
    }

    private static string Clip(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}
