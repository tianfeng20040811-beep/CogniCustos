using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>User test 12-06, #18: the thinking vision model, the instruct one's trailing marker, the offer to switch.</summary>
internal static partial class Program
{
    /// <summary>A vision model that answers with a given reading (text, truncated, how long it thought).</summary>
    private sealed class ReadingVision(VisionReading reading, string model) : IVisionModel
    {
        public string Id => "fake-vision";
        public bool IsAvailable => true;
        public VisionAvailability Probe() => VisionAvailability.Ready;
        public string ActiveModel => model;
        public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default) => Task.FromResult(reading.Text);
        public Task<VisionReading> ReadAsync(string prompt, byte[] png, int maxTokens, CancellationToken ct = default) => Task.FromResult(reading);
    }

    private static async Task VisionThinkingChecksAsync()
    {
        await Check("image (#18): a trailing [无文字] after copied text is dropped; alone it is nothing; a long think with no answer is its own end", async () =>
        {
            var copied = ImageText.Clean("CAT304W Week 9 class\nThursday, 26 November 2026, 5:30-7pm\n[无文字]");
            var alone = ImageText.Clean("[无文字]");
            var own = Path.Combine(AppContext.BaseDirectory, "vthink-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.Vision = new ReadingVision(new VisionReading(string.Empty, true) { ThinkingChars = 5000 }, "qwen3-vl:2b");
                var thinking = await rt.ReadImageAsync(TinyPng, TimeSpan.FromSeconds(10));
                rt.Vision = new ReadingVision(new VisionReading("[无文字]", false), "qwen3-vl:2b-instruct");
                var nothing = await rt.ReadImageAsync(TinyPng, TimeSpan.FromSeconds(10));
                PromptLanguage.Set("zh");
                var said = ImageMessages.KeptThinking("qwen3-vl:2b");
                Console.WriteLine($"      copied '{copied.Replace('\n', '|')}'; alone nothing {ImageText.IsNothing(alone)}; ends {thinking.Outcome}, {nothing.Outcome}; '{said}'");
                return !copied.Contains("[无文字]") && copied.EndsWith("5:30-7pm") && ImageText.IsNothing(alone)
                       && thinking.Outcome == ImageReadOutcome.KeptThinking && nothing.Outcome == ImageReadOutcome.NothingRead
                       && said.Contains("一直在思考") && said.Contains("qwen3-vl:2b-instruct")
                       && ModelRoleService.RecommendedVision == "qwen3-vl:2b-instruct"
                       && ModelRoleService.IsThinkingVision("qwen3-vl:2b") && !ModelRoleService.IsThinkingVision("qwen3-vl:2b-instruct");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { }
            }
        });
    }
}
