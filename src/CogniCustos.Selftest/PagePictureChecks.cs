using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-16 Fable ruling (待定_第二轮 lines 437, 438 and 447): a picture page in close reading is read by the built-in text reader
/// without Ollama; Ollama is asked only when that reads too little; the chat's last picture is not touched.
/// </summary>
internal static partial class Program
{
    /// <summary>A reader that answers by script and keeps the picture it was given last.</summary>
    private sealed class PageReader(string? text, VisionAvailability state = VisionAvailability.Ready, string model = ImageText.BuiltInReader) : IVisionModel
    {
        public int Calls { get; private set; }
        public byte[]? Last { get; private set; }
        public string Id => "page-reader:" + model;
        public bool IsAvailable => state == VisionAvailability.Ready;
        public VisionAvailability Probe() => state;
        public string ActiveModel => model;

        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default)
        {
            Calls++;
            Last = png;
            return Task.FromResult(text ?? throw new InvalidOperationException("made-up failure"));
        }
    }

    private static async Task PagePictureChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        byte[] chatPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 1, 1];
        byte[] pagePng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 2, 2, 2];
        const string dated = "关于期中小测的通知\n课程：ABC123 软件工程\n时间：2026年12月16日（周三）下午2:00-3:30\n地点：DK1";
        const string page = "Chapter 3: Requirements\n- Use cases describe what the user does";
        const string vision = "Lecture 3, slide 12: an activity diagram with four steps and one decision.";

        await Check("page pictures (12-16 ruling): a page the built-in reader reads in full is not sent to Ollama, and the chat's last picture stays the one the student sent", async () =>
        {
            var folder = Own("pp-a");
            var was = PromptLanguage.Code;
            try
            {
                PromptLanguage.Set("zh");
                var rt = CogniCustosRuntime.Create(folder);
                rt.ClassifyByModel = false;
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                var ocr = new PageReader(dated);
                var ollama = new PageReader(dated, model: "qwen3-vl:2b-instruct");
                (rt.Ocr, rt.Vision) = (ocr, ollama);
                var picture = await rt.ReadImageAsync(chatPng);
                var reply = await rt.ChatReplyWithImageAsync("帮我加进日历", picture);
                var again = reply.Actions?.FirstOrDefault(a => a.Id == "img:reread");

                // a page with no date: the chat path would ask Ollama again (G7.2); the page path keeps the built-in text
                ocr = new PageReader(page);
                rt.Ocr = ocr;
                var asked = ollama.Calls;
                var read = await rt.ReadPagePictureAsync(pagePng);
                var notAsked = ollama.Calls == asked;

                // 「换一种方式重读」 in the chat still reads the student's picture, not the page
                var pressed = again is null ? null : await rt.ChatChoiceAsync(again.Id, again.Label);
                var same = ollama.Last is { } last && last.SequenceEqual(chatPng);
                Console.WriteLine($"      page {read.Outcome} by {read.Model} '{read.Text[..Math.Min(20, read.Text.Length)]}…', ollama asked for the page {!notAsked}; reread pressed {pressed is not null}, ollama last read the chat picture {same}");
                return read is { Ok: true, Model: ImageText.BuiltInReader } && read.Text == page && notAsked && pressed is not null && same;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(folder);
            }
        });

        await Check("page pictures (12-16 ruling): under 20 characters Ollama is asked when it can read and the longer text is used; Ollama not running keeps the built-in text; neither reader says so", async () =>
        {
            var folder = Own("pp-b");
            try
            {
                var rt = CogniCustosRuntime.Create(folder);

                // the built-in reader reads a few characters, Ollama more: Ollama's text, by its model
                var ollama = new PageReader(vision, model: "qwen3-vl:2b-instruct");
                (rt.Ocr, rt.Vision) = (new PageReader("Fig. 3"), ollama);
                var longer = await rt.ReadPagePictureAsync(pagePng);
                var askedOnce = ollama.Calls == 1;

                // Ollama reads even less: the built-in text stays
                (rt.Ocr, rt.Vision) = (new PageReader("Fig. 3 chart"), new PageReader("3", model: "qwen3-vl:2b-instruct"));
                var kept = await rt.ReadPagePictureAsync(pagePng);

                // Ollama is not running: the built-in text, and Ollama is never asked to read
                var off = new PageReader(vision, VisionAvailability.NotRunning, "qwen3-vl:2b-instruct");
                (rt.Ocr, rt.Vision) = (new PageReader("Fig. 3"), off);
                var offline = await rt.ReadPagePictureAsync(pagePng);
                var probe = rt.ProbePagePictures();

                // the built-in reader finds no words and Ollama is not running: nothing read, but not "no reader" (the next page is still tried)
                (rt.Ocr, rt.Vision) = (new PageReader("[无文字]"), off);
                var blank = await rt.ReadPagePictureAsync(pagePng);

                // no built-in reader and Ollama not running: no reader at all
                (rt.Ocr, rt.Vision) = (null, off);
                var none = await rt.ReadPagePictureAsync(pagePng);
                var probeOff = rt.ProbePagePictures();
                (rt.Ocr, rt.Vision) = (null, null);
                var probeNone = rt.ProbePagePictures();

                Console.WriteLine($"      longer {longer.Model} asked once {askedOnce}; kept {kept.Model} '{kept.Text}'; offline {offline.Model} '{offline.Text}' ollama calls {off.Calls}, probe {probe}; blank {blank.Outcome}; none {none.Outcome}, probe {probeOff}, nothing attached {probeNone?.ToString() ?? "null"}");
                return longer is { Ok: true, Model: "qwen3-vl:2b-instruct", Text: vision } && askedOnce
                       && kept is { Ok: true, Model: ImageText.BuiltInReader, Text: "Fig. 3 chart" }
                       && offline is { Ok: true, Model: ImageText.BuiltInReader, Text: "Fig. 3" } && off.Calls == 0 && probe == VisionAvailability.Ready
                       && blank.Outcome == ImageReadOutcome.NothingRead
                       && none.Outcome == ImageReadOutcome.Unavailable && probeOff == VisionAvailability.NotRunning && probeNone is null;
            }
            finally
            {
                Drop(folder);
            }
        });
    }
}
