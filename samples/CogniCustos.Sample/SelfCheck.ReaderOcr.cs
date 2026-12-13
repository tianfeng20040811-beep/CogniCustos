using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>Design 27, 10.8: a picture-only file read once is not read again when it opens again, even without the vision model.</summary>
internal static partial class SelfCheck
{
    private sealed class OcrCountingVision(string text) : IVisionModel
    {
        public int Calls;
        public string Id => "check-vision";
        public bool IsAvailable => true;
        public VisionAvailability Probe() => VisionAvailability.Ready;
        public string ActiveModel => "qwen3-vl:2b";

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(text);
        }
    }

    private static bool ReaderOcrChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "reader-ocr");
            Directory.CreateDirectory(folder);
            var pdf = Path.Combine(folder, "ABC123_scan.pdf");
            BuildPicturePdf(pdf, 3);
            var runtime = CogniCustosRuntime.Create(Path.Combine(folder, "home"));
            var vision = new OcrCountingVision("Use case diagrams show actors and the use cases they take part in.");
            runtime.Vision = vision;

            var first = new RuntimeReaderService(runtime, vision);
            first.Open(pdf);
            first.OutlineAsync().GetAwaiter().GetResult();
            var readFirst = vision.Calls;
            var pageText = first.PageText(2);
            first.Close();

            var second = new RuntimeReaderService(runtime, vision);
            second.Open(pdf);
            second.OutlineAsync().GetAwaiter().GetResult();
            var notAgain = vision.Calls == readFirst && second.PageText(2) == pageText;
            var reread = second.RereadPictureAsync(2).GetAwaiter().GetResult() && vision.Calls == readFirst + 1;
            second.Close();

            runtime.Vision = null;
            var third = new RuntimeReaderService(runtime);
            third.Open(pdf);
            third.OutlineAsync().GetAwaiter().GetResult();
            var withoutVision = third.PageText(2) == pageText;
            third.Close();

            var key = ReaderOcrStore.KeyOf(pdf);
            var kept = File.Exists(ReaderOcrStore.PathOf(runtime.Root, key));
            new RuntimeShellDataSource(runtime).StudyForget(pdf);
            var ok = readFirst == 3 && ImagePageText.IsMarked(pageText) && notAgain && reread && withoutVision && kept;
            Console.WriteLine($"ocr      : read {readFirst} pages, not read again {notAgain}, read one again {reread}, kept without vision {withoutVision}, file kept {kept}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("ocr      : FAILED " + ex.Message);
            return false;
        }
    }
}
