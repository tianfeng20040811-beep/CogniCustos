using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 07, 8: a picture-only message through the bridge with a made-up vision model; no Ollama needed.</summary>
internal static partial class SelfCheck
{
    private sealed class MadeUpVision(string text) : IVisionModel
    {
        public string Id => "check-vision";
        public bool IsAvailable => true;
        public VisionAvailability Probe() => VisionAvailability.Ready;
        public string ActiveModel => "qwen3-vl:2b";
        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default) => Task.FromResult(text);
    }

    private static bool ImageChecks(string root)
    {
        try
        {
            var folder = Path.Combine(root, "image");
            var runtime = CogniCustosRuntime.Create(folder);
            var day = DateTime.Today.AddDays(9);
            runtime.Vision = new MadeUpVision($"各位同学：SDLC 期中测验定于 {day.Month} 月 {day.Day} 日 14:00-16:00，地点：DK A。");
            runtime.AddModel(new ScriptModel((_, _) => """{"action":"answer","text":"这是一条期中测验的通知。"}"""));
            var source = new RuntimeShellDataSource(runtime);
            var read = string.Empty;
            var progress = new Progress<ImageAskProgress>(p => { if (p.Stage == ImageAskStage.Read) read = p.Text; });
            byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];
            var before = runtime.Gate.Pending().Count;   // a new data folder may hold sample cards already
            var reply = source.AskWithImageAsync("", png, progress).GetAwaiter().GetResult();
            Thread.Sleep(100); // the progress report is posted
            var pending = runtime.Gate.Pending().Count - before;
            var images = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Count(f => !f.Contains("cognicustos.db") && File.ReadAllBytes(f).Take(4).SequenceEqual(png.Take(4)));
            // design 07, F12: the card carries where its date came from; changing its time says so (R21)
            var card = source.PendingCard().Items.FirstOrDefault(i => i.Origin is not null);
            var basis = card?.Origin is { Basis: "written", Edited: false };
            var edited = false;
            if (card is not null && source.PendingDraftOf(card) is { } draft)
            {
                source.RevisePending(card, draft with { Start = "15:00", End = "16:30" });
                edited = source.PendingCard().Items.FirstOrDefault(i => i.Ref == card.Ref)?.Origin is { Edited: true };
            }

            var ok = reply?.PendingReference is not null && pending == 1 && images == 0 && basis && edited;
            Console.WriteLine($"image    : read {read.Length} chars, pending {pending}, picture files {images}, basis {basis}, edited {edited}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"image    : failed: {ex.Message}");
            return false;
        }
    }
}
