using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 22a, G7 and G8: the built-in text reader first, the vision model second, and what is said when both read nothing.</summary>
internal static partial class Program
{
    private sealed class FakeReader(string? text, VisionAvailability state = VisionAvailability.Ready, string model = ImageText.BuiltInReader) : IVisionModel
    {
        public int Calls { get; private set; }
        public string Id => "fake-reader:" + model;
        public bool IsAvailable => state == VisionAvailability.Ready;
        public VisionAvailability Probe() => state;
        public string ActiveModel => model;

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(text ?? throw new InvalidOperationException("made-up failure"));
        }
    }

    private static async Task ReaderOrderChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        const string dated = "关于期中小测的通知\n课程：ABC123 软件工程\n时间：2026年12月16日（周三）下午2:00-3:30\n地点：DK1";
        const string undated = "Chapter 3: Requirements\n- Use cases describe what the user does";

        await Check("reader order (22a G7): the built-in reader's dated text is used, the vision model is not asked, the note names the reader, one more button reads it another way", async () =>
        {
            var folder = Own("g7a");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                var ocr = new FakeReader(dated);
                var vision = new FakeReader(undated, model: "qwen3-vl:2b-instruct");
                (rt.Ocr, rt.Vision) = (ocr, vision);
                var reading = await rt.ReadImageAsync(png);
                var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", reading);
                var labels = reply.Actions?.Select(a => a.Label).ToList() ?? [];
                var pressed = reply.Actions?.FirstOrDefault(a => a.Id == "img:reread") is { } again ? await rt.ChatChoiceAsync(again.Id, again.Label) : null;
                Console.WriteLine($"      model {reading.Model} calls ocr {ocr.Calls} vision {vision.Calls}; notes [{string.Join(" / ", reply.Notes).Replace("\n", "⏎")}] buttons [{string.Join(" | ", labels)}]; reread '{pressed?.Answer}' vision {vision.Calls}");
                return reading.Ok && reading.Model == ImageText.BuiltInReader && ocr.Calls == 1 && vision.Calls == 1
                       && reply.Notes.Any(n => n.Contains("内置识字")) && labels.Contains("换一种方式重读") && pressed is not null
                       && rt.Gate.Pending().Count >= 1;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("reader order (22a G7.2, G8): no dated item or a failure in the built-in read hands over to the vision model; no vision model keeps the built-in text", async () =>
        {
            var folder = Own("g7b");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                var vision = new FakeReader(dated, model: "qwen3-vl:2b-instruct");
                (rt.Ocr, rt.Vision) = (new FakeReader(undated), vision);
                var handed = await rt.ReadImageAsync(png);
                (rt.Ocr, rt.Vision) = (new FakeReader(null), new FakeReader(dated, model: "qwen3-vl:2b-instruct"));
                var failed = await rt.ReadImageAsync(png);
                (rt.Ocr, rt.Vision) = (new FakeReader(undated), new FakeReader(null, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct"));
                var kept = await rt.ReadImageAsync(png);
                (rt.Ocr, rt.Vision) = (new FakeReader(undated), new FakeReader("Week 9 notes", model: "qwen3-vl:2b-instruct"));
                var neither = await rt.ReadImageAsync(png);
                Console.WriteLine($"      handed {handed.Model}; failed {failed.Model}; kept {kept.Model} {kept.Outcome}; neither {neither.Model}");
                return handed.Model == "qwen3-vl:2b-instruct" && vision.Calls == 1 && failed.Ok && failed.Model == "qwen3-vl:2b-instruct"
                       && kept.Ok && kept.Model == ImageText.BuiltInReader && neither.Model == ImageText.BuiltInReader;
            }
            finally { Drop(folder); }
        });

        await Check("reader order (22a G7.3, T34): both read nothing: the answer gives the reason of each and the two ways on; nothing is staged", async () =>
        {
            var folder = Own("g7c");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                (rt.Ocr, rt.Vision) = (new FakeReader(null), new FakeReader(null, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct"));
                var reading = await rt.ReadImageAsync(png);
                var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", reading);
                var labels = string.Join(" | ", reply.Actions?.Select(a => a.Label) ?? []);
                Console.WriteLine($"      '{reply.Answer}' [{labels}] pending {rt.Gate.Pending().Count}");
                return reply.Answer.StartsWith("这张图没读出来：内置识字：") && reply.Answer.Contains("识图模型：Ollama 没有运行")
                       && labels == "把图里的字贴给我 | 到日历页手动加" && rt.Gate.Pending().Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        // the real reader, when its two model files are on this computer (they ship in the package, not in the repository)
        await Check("reader order (22a 8.4): the built-in reader reads a drawn notice word for word, when its model files are here", () =>
        {
            var reader = CogniCustos.Adapters.OnnxOcrReader.Find(@"D:\cc-work\models\ocr", Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
            if (reader is null)
            {
                Console.WriteLine("      skipped: no model files on this computer");
                return Task.FromResult(true);
            }

            using (reader)
            {
                using var bitmap = new SkiaSharp.SKBitmap(700, 120);
                using (var draw = new SkiaSharp.SKCanvas(bitmap))
                {
                    draw.Clear(SkiaSharp.SKColors.White);
                    using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.FromFamilyName("Segoe UI"), 22);
                    using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, IsAntialias = true };
                    draw.DrawText("ABC123 Quiz 2: Tuesday, 15 December 2026, 10:00am-11:00am", 20, 50, font, ink);
                    draw.DrawText("Venue: Room 108", 20, 90, font, ink);
                }

                using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                var text = reader.Read(data.ToArray());
                Console.WriteLine($"      '{text.Replace("\n", "⏎")}'");
                return Task.FromResult(text.Contains("ABC123") && text.Contains("15 December 2026") && text.Contains("10:00am-11:00am") && text.Contains("Room 108"));
            }
        });
    }
}
