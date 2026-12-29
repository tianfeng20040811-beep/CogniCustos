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

        await Check("reader order (12-29): the question on two days keeps its two buttons beside the one that reads the picture again; an answer that is typed is taken, one that says more is not", async () =>
        {
            const string lecture = "ABC123 Lecture\nThursday, 7 January 2027\n2:00pm - 4:00pm\nDK2";
            var was = PromptLanguage.Code;
            var said = new List<string>();
            async Task<string> Ask(string words, string answer, bool press = false)
            {
                var folder = Own("g7days");
                try
                {
                    var rt = CogniCustosRuntime.Create(folder);
                    rt.ClassifyByModel = false;
                    rt.FrameClock = () => new DateTime(2026, 12, 29, 10, 0, 0);
                    rt.AddModel(new ScriptedChatProvider("""{"action":"answer","text":"好的。"}"""));
                    (rt.Ocr, rt.Vision) = (new FakeReader(lecture), new FakeReader(undated, model: "qwen3-vl:2b-instruct"));
                    var reply = await rt.ChatReplyWithImageAsync(words, await rt.ReadImageAsync(png));
                    var buttons = reply.Choices?.Count ?? 0;
                    var button = reply.Actions?.FirstOrDefault(a => a.Label.StartsWith(answer, StringComparison.Ordinal));
                    if (press && button is null) return $"{buttons} no such button";
                    var then = press ? await rt.ChatChoiceAsync(button!.Id, button.Label) : await rt.ChatReplyAsync(answer);
                    var card = rt.Gate.Pending().Select(p => p.Changes[0].Payload).FirstOrDefault(p => p.Contains("ABC123", StringComparison.Ordinal));
                    return $"{buttons} {(card is null ? "none" : System.Text.RegularExpressions.Regex.Match(card, @"\d{4}-\d\d-\d\d").Value[8..])}{(then.ByProgram || card is null ? "" : " by the model")}";
                }
                finally
                {
                    Drop(folder);
                }
            }

            try
            {
                PromptLanguage.Set("zh");
                const string zh = "帮我在1月8号加这节课", en = "add this lecture on 8 January";
                foreach (var (words, answer, press, want) in new[]
                         {
                             (zh, "按我说的", true, "3 08"), (zh, "按图里的", true, "3 07"), (zh, "按图里的 1月7日", false, "3 07"), (zh, "按我说的", false, "3 08"), (zh, "图里的", false, "3 07"),
                             (zh, "8号", false, "3 08"), (zh, "1月7号那个", false, "3 07"), (zh, "用7号", false, "3 07"), (en, "the one in the picture", false, "3 07"), (en, "as I said", false, "3 08"),
                             (en, "use 7 January", false, "3 07"), (en, "the 8th", false, "3 08"), (en, "mine", false, "3 08"),
                             (zh, "这节课是谁上的", false, "3 none"), (zh, "9号", false, "3 none"),
                         })
                    if (await Ask(words, answer, press) is var got && got != want) said.Add($"{answer}: {got}, not {want}");
            }
            finally
            {
                PromptLanguage.Set(was);
            }

            Console.WriteLine($"      {(said.Count == 0 ? "15 answers as wanted" : string.Join(" / ", said))}");
            return said.Count == 0;
        });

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
                // a picture each: the same one sent again is not read twice (design 48, 4-9, R6)
                var handed = await rt.ReadImageAsync([.. png, 1]);
                (rt.Ocr, rt.Vision) = (new FakeReader(null), new FakeReader(dated, model: "qwen3-vl:2b-instruct"));
                var failed = await rt.ReadImageAsync([.. png, 2]);
                (rt.Ocr, rt.Vision) = (new FakeReader(undated), new FakeReader(null, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct"));
                var kept = await rt.ReadImageAsync([.. png, 3]);
                (rt.Ocr, rt.Vision) = (new FakeReader(undated), new FakeReader("Week 9 notes", model: "qwen3-vl:2b-instruct"));
                var neither = await rt.ReadImageAsync([.. png, 4]);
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

        await Check("reader order (pre-push review ⑤, 12-17): a picture not read with no built-in reader there says where to download it; with the reader there it does not", async () =>
        {
            var folder = Own("rv5");
            var was = PromptLanguage.Code;
            try
            {
                var said = new List<string>();
                foreach (var (language, ask, hint) in new[] { ("zh", "帮我加进日历", "「图片识字模型（PP-OCRv3）」"), ("en", "add this to my calendar", "picture text reader (PP-OCRv3)") })
                foreach (var withReader in new[] { false, true })
                {
                    PromptLanguage.Set(language);
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, language + withReader));
                    (rt.Ocr, rt.Vision) = (withReader ? new FakeReader(null) : null, new FakeReader(null, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct"));
                    var reply = await rt.ChatReplyWithImageAsync(ask, await rt.ReadImageAsync(png));
                    Console.WriteLine($"      {language}, reader {withReader}: '{reply.Answer}'");
                    said.Add(reply.Answer.Contains(hint, StringComparison.Ordinal) == !withReader ? "ok" : "wrong");
                }

                return said.All(s => s == "ok");
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("reader order (pre-push review ①, 12-17): a source that read nothing is named as itself, not always as the vision model", async () =>
        {
            var folder = Own("rv1");
            var was = PromptLanguage.Code;
            try
            {
                async Task<string> Said(string language, IVisionModel? ocr, IVisionModel vision)
                {
                    PromptLanguage.Set(language);
                    var rt = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    (rt.Ocr, rt.Vision) = (ocr, vision);
                    var reply = await rt.ChatReplyWithImageAsync(language == "zh" ? "帮我加进日历" : "add this to my calendar", await rt.ReadImageAsync(png));
                    Console.WriteLine($"      '{reply.Answer}'");
                    return reply.Answer;
                }

                IVisionModel Down() => new FakeReader(null, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct");
                IVisionModel Empty(string model) => new FakeReader("", VisionAvailability.Ready, model);
                var zh = await Said("zh", Empty(ImageText.BuiltInReader), Down());
                var en = await Said("en", Empty(ImageText.BuiltInReader), Down());
                var both = await Said("zh", Empty(ImageText.BuiltInReader), Empty("qwen3-vl:2b-instruct"));
                var visionOnly = await Said("zh", null, Empty("qwen3-vl:2b-instruct"));
                return zh.Contains("内置识字：没有读出字；识图模型：Ollama 没有运行") && !zh.Contains("识图模型没有读出字")
                       && en.Contains("the built-in text reader: no text was read; the vision model: Ollama is not running") && !en.Contains("the vision model read no text")
                       && both.Contains("内置识字：没有读出字；识图模型：没有读出字")
                       && visionOnly.StartsWith("这张图没读出来：识图模型没有读出字。", StringComparison.Ordinal);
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

        // 12-24, realistic pictures: a photo of a notice is seldom straight; lines a few degrees off were cut in upright boxes and read as noise
        foreach (var turn in new[] { -5f, 4f })
            await Check($"reader order: a notice photographed {Math.Abs(turn)} degrees off {(turn < 0 ? "to the left" : "to the right")} is read whole and in order, when the model files are here", () =>
            {
                var reader = CogniCustos.Adapters.OnnxOcrReader.Find(@"D:\cc-work\models\ocr", Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
                if (reader is null)
                {
                    Console.WriteLine("      skipped: no model files on this computer");
                    return Task.FromResult(true);
                }

                using (reader)
                {
                    string[] lines = ["FACULTY NOTICE", "Industrial training briefing for all third-year students", "Date: 6 January 2027, Wednesday", "Time: 9:00am to 12:00pm", "Venue: Lecture Hall 3, Level 1", "Bring your student card and one printed form"];
                    using var bitmap = new SkiaSharp.SKBitmap(1100, 760);
                    using (var draw = new SkiaSharp.SKCanvas(bitmap))
                    {
                        draw.Clear(new SkiaSharp.SKColor(235, 232, 225));
                        draw.RotateDegrees(turn, 550, 380);
                        using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.FromFamilyName("Segoe UI"), 28);
                        using var ink = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(40, 40, 45), IsAntialias = true };
                        for (var i = 0; i < lines.Length; i++) draw.DrawText(lines[i], 150, 200 + i * 62, font, ink);
                    }

                    using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                    static string Letters(string s) => new([.. s.Where(char.IsLetterOrDigit)]);
                    var text = reader.Read(data.ToArray());
                    Console.WriteLine($"      '{text.Replace("\n", "⏎")}'");
                    return Task.FromResult(Letters(text) == Letters(string.Concat(lines)));
                }
            });

        // 12-24, realistic pictures: a long screenshot was scaled to fit one canvas, its text some 5 pixels high; now it is read in pieces. Every line
        // once and in order, also those in the stretch two pieces share
        await Check("reader order: a long screenshot is read in pieces, every line once and in order, when the model files are here", () =>
        {
            var reader = CogniCustos.Adapters.OnnxOcrReader.Find(@"D:\cc-work\models\ocr", Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
            if (reader is null)
            {
                Console.WriteLine("      skipped: no model files on this computer");
                return Task.FromResult(true);
            }

            using (reader)
            {
                const int lines = 60;
                using var bitmap = new SkiaSharp.SKBitmap(760, 40 + lines * 52);
                using (var draw = new SkiaSharp.SKCanvas(bitmap))
                {
                    draw.Clear(SkiaSharp.SKColors.White);
                    using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.FromFamilyName("Segoe UI"), 24);
                    using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.Black, IsAntialias = true };
                    for (var i = 0; i < lines; i++) draw.DrawText($"Notice {100 + i}: Room {200 + i}, 9:00am", 40, 60 + i * 52, font, ink);
                }

                using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                var got = System.Text.RegularExpressions.Regex.Matches(reader.Read(data.ToArray()), @"Notice\s*(\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToList();
                Console.WriteLine($"      {got.Count} of {lines} lines, {got.FirstOrDefault()} to {got.LastOrDefault()}");
                return Task.FromResult(got.SequenceEqual(Enumerable.Range(100, lines)));
            }
        });

        // 12-24: a phone's timetable wraps "@信息楼301" and leaves the 1 alone on the next line; boxes of an odd size stood half a point off, the
        // smallest fell under the limit, and the room was read as 信息楼30. The timetable reader, which knows each block's cell, also takes the faint ones
        await Check("reader order: a last digit alone on the next line of a phone's timetable is read, nearly always as text and always with its place, when the model files are here", async () =>
        {
            var reader = CogniCustos.Adapters.OnnxOcrReader.Find(@"D:\cc-work\models\ocr", Path.Combine(AppContext.BaseDirectory, "models", "ocr"));
            if (reader is null)
            {
                Console.WriteLine("      skipped: no model files on this computer");
                return true;
            }

            using (reader)
            {
                const int cells = 20;
                using var bitmap = new SkiaSharp.SKBitmap(1080, 2340);
                using (var draw = new SkiaSharp.SKCanvas(bitmap))
                {
                    draw.Clear(new SkiaSharp.SKColor(24, 26, 32));
                    using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.FromFamilyName("Microsoft YaHei"), 27);
                    using var ink = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true };
                    using var fill = new SkiaSharp.SKPaint { Color = new SkiaSharp.SKColor(70, 96, 150) };
                    for (var i = 0; i < cells; i++)
                    {
                        var (x, y) = (40 + i % 4 * 257, 150 + i / 4 * 419);
                        draw.DrawRect(x, y, 180, 260, fill);
                        draw.DrawText("操作系统", x + 12, y + 46, font, ink);
                        draw.DrawText("@信息楼30", x + 12, y + 86, font, ink);
                        draw.DrawText((i % 10).ToString(), x + 12, y + 126, font, ink);
                    }
                }

                using var data = SkiaSharp.SKImage.FromBitmap(bitmap).Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
                var alone = System.Text.RegularExpressions.Regex.Matches(reader.Read(data.ToArray()), @"(?m)(?<!\S)\d(?!\S)").Count;
                var placed = string.Concat((await reader.ReadPlacedAsync(data.ToArray())).Select(w => w.Text.Trim()).Where(t => t.Length == 1 && char.IsDigit(t[0])).Order());
                Console.WriteLine($"      {alone} of {cells} digits alone on a line; with their places {placed}");
                return alone >= 17 && placed == string.Concat(Enumerable.Range(0, cells).Select(i => i % 10).Order());
            }
        });
    }
}
