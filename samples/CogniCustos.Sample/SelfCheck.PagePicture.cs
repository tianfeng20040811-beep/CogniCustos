using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// 12-16 Fable ruling (待定_第二轮 lines 437, 438 and 447): close reading reads a picture-only PDF with the built-in text reader
/// when Ollama is not running: the file counts as readable, the pages and a box are read, and the kept text names that reader.
/// </summary>
internal static partial class SelfCheck
{
    /// <summary>The vision model in Ollama when Ollama is not running: never asked to read.</summary>
    private sealed class OllamaOff : IVisionModel
    {
        public int Calls;
        public string Id => "check-vision-off";
        public bool IsAvailable => false;
        public VisionAvailability Probe() => VisionAvailability.NotRunning;
        public string ActiveModel => "qwen3-vl:2b";

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            throw new InvalidOperationException("Ollama is not running");
        }
    }

    /// <summary>The text reader that ships with the program, by script.</summary>
    private sealed class BuiltInPageReader(string text) : IVisionModel
    {
        public int Calls;
        public string Id => "check-ocr";
        public bool IsAvailable => true;
        public VisionAvailability Probe() => VisionAvailability.Ready;
        public string ActiveModel => ImageText.BuiltInReader;

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(text);
        }
    }

    private static bool PagePictureChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "page-pictures");
            Directory.CreateDirectory(folder);
            var pdf = Path.Combine(folder, "ABC123_scanned_handout.pdf");
            BuildPicturePdf(pdf, 3);
            var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
            runtime.ClassifyByModel = false;
            var off = new OllamaOff();
            var ocr = new BuiltInPageReader(PictureWords);
            (runtime.Vision, runtime.Ocr) = (off, ocr);

            // the reader: the file counts as readable, its pages and a box are read by the built-in reader
            var reader = new RuntimeReaderService(runtime, off);
            var opened = reader.Open(pdf) is null;
            var canRead = SpinWait.SpinUntil(() => reader.CanReadPictures, 3000);
            _ = reader.OutlineAsync().GetAwaiter().GetResult();
            var pages = reader.PicturePagesRead;
            var pageRead = ImagePageText.IsMarked(reader.PageText(2));
            _ = reader.AskTextAsync(1, 0.1, 0.1, 0.8, 0.5, "这一题问什么？").GetAwaiter().GetResult();
            var boxRead = reader.LastAskTrace is { RegionChars: > 0, RegionPngBytes: 0 };
            var reread = reader.RereadPictureAsync(2).GetAwaiter().GetResult();
            reader.Close();
            var key = ReaderOcrStore.KeyOf(pdf);
            var keptBy = ReaderOcrStore.Load(runtime.Root, key).Values.Select(p => p.Model).Distinct().ToList();

            // the knowledge base: imported from the pictures, not "install a vision model"
            var item = new RuntimeShellDataSource(runtime).KnowledgeReadAsync([pdf]).GetAwaiter().GetResult().Items.Single();

            var ok = opened && canRead && pages == 3 && pageRead && boxRead && reread && off.Calls == 0 && ocr.Calls >= 5
                     && keptBy.SequenceEqual([ImageText.BuiltInReader])
                     && item is { Problem: KnowledgeImportProblem.None, NoVision: false, ImagePages: "1–3" };
            Console.WriteLine($"pages    : Ollama off, built-in reader: can read {canRead}, pages read {pages}, marked {pageRead}, box {boxRead}, read again {reread}, "
                              + $"Ollama asked {off.Calls}, built-in reads {ocr.Calls}, kept by '{string.Join(",", keptBy)}', import {item.Problem} pages '{item.ImagePages}', ok {ok}");
            return BoxOnPictureLookedUp(folder) && ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"pages    : failed: {ex.Message}");
            return false;
        }
    }
}
