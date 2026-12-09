using System.Net;
using System.Text;
using CogniCustos.Adapters;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 08 (8.1): the measuring arithmetic and the streaming Ollama call.</summary>
internal static partial class Program
{
    /// <summary>Answers every request with a fixed body and keeps the last request's body.</summary>
    private sealed class CannedHandler(string body) : HttpMessageHandler
    {
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/x-ndjson") };
        }
    }

    /// <summary>Refuses a long request the way the built-in model does, then answers a short one.</summary>
    private sealed class TooLongOnce : CogniCustos.Contracts.IModelProvider
    {
        public int Calls { get; private set; }
        public string LastUser { get; private set; } = "";
        public string Id => "stub:too-long";
        public CogniCustos.Contracts.ModelRole Role => CogniCustos.Contracts.ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            Calls++;
            LastUser = user;
            if (user.Length > 3000) throw new CogniCustos.Contracts.PromptTooLongException(user.Length, 3000);
            return Task.FromResult("ok");
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    private static async Task MeasureChecksAsync()
    {
        await Check("measure: median and nearest-rank P90, withheld under ten samples", () =>
        {
            var ten = Enumerable.Range(1, 10).Select(i => (double)i).Reverse().ToList();
            var nine = ten.Take(9).ToList();
            var ok = MeasureStats.Median(ten) == 5.5 && MeasureStats.P90(ten) == 9
                     && MeasureStats.P90(nine) is null && MeasureStats.Median([3, 1, 2]) == 2
                     && MeasureStats.Median([]) == 0 && MeasureStats.P90([]) is null
                     && MeasureStats.P90(Enumerable.Range(1, 20).Select(i => (double)i).ToList()) == 18;
            Console.WriteLine($"      median {MeasureStats.Median(ten)} p90 {MeasureStats.P90(ten)} nine {MeasureStats.P90(nine)?.ToString() ?? "null"}");
            return Task.FromResult(ok);
        });

        await Check("measure: CSV lines quote commas, quotes and line breaks", () =>
        {
            var cells = new[] { "plain", "a,b", "say \"hi\"", "two\nlines", "" };
            var line = MeasureStats.CsvLine(cells);
            var path = Path.Combine(AppContext.BaseDirectory, "csv-" + Guid.NewGuid().ToString("N")[..6] + ".csv");
            File.WriteAllText(path, MeasureStats.CsvLine(["a", "b", "c", "d", "e"]) + "\r\n" + line + "\r\n", new UTF8Encoding(true));
            var back = MeasureStats.ReadCsv(path);
            File.Delete(path);
            var ok = line == "plain,\"a,b\",\"say \"\"hi\"\"\",\"two\nlines\","
                     && back.Count == 1 && back[0]["b"] == "a,b" && back[0]["c"] == "say \"hi\"" && back[0]["d"] == "two\nlines" && back[0]["e"] == "";
            return Task.FromResult(ok);
        });

        await Check("ollama streaming: pieces in order, first non-empty piece, final statistics", async () =>
        {
            var lines = string.Join("\n",
                """{"message":{"role":"assistant","content":""},"done":false}""",
                """{"message":{"role":"assistant","content":"你好"},"done":false}""",
                """{"message":{"role":"assistant","content":"，同学"},"done":false}""",
                """{"message":{"role":"assistant","content":""},"done":true,"load_duration":5000000,"prompt_eval_count":40,"prompt_eval_duration":20000000,"eval_count":7,"eval_duration":350000000}""");
            var handler = new CannedHandler(lines);
            var provider = new OllamaModelProvider("http://127.0.0.1:11434", "made-up:1b", handler: handler);
            var pieces = new List<string>();
            var text = await provider.CompleteAsync("system", "hi", pieces.Add);
            var stats = provider.LastRun;
            var ok = text == "你好，同学" && pieces.SequenceEqual(["你好", "，同学"]) && stats is { EvalTokens: 7, PromptTokens: 40 }
                     && Math.Abs(stats.LoadMs - 5) < 0.01 && Math.Abs(stats.TokensPerSecond!.Value - 20) < 0.01
                     && handler.LastBody!.Contains("\"stream\":true");
            Console.WriteLine($"      pieces {pieces.Count}, eval {stats?.EvalTokens}, tok/s {stats?.TokensPerSecond:0.0}");
            return ok;
        });

        await Check("model: a prompt too long for the built-in window is cut once and asked again, keeping the question", async () =>
        {
            var model = new TooLongOnce();
            var user = new string('x', 6000) + " 最后的问题：期中考几点？";
            var reply = await ModelCalls.CompleteAsync(model, "system", user);
            var tail = model.LastUser.EndsWith("期中考几点？", StringComparison.Ordinal);
            Console.WriteLine($"      calls {model.Calls}, sent {model.LastUser.Length} chars, kept the question {tail}");
            return reply.Text == "ok" && model.Calls == 2 && model.LastUser.Length < user.Length && tail;
        });

        await Check("ollama: the plain call still posts stream=false", async () =>
        {
            var handler = new CannedHandler("""{"message":{"role":"assistant","content":"done"},"done":true}""");
            var provider = new OllamaModelProvider("http://127.0.0.1:11434", "made-up:1b", handler: handler);
            var text = await provider.CompleteAsync("system", "hi");
            return text == "done" && handler.LastBody!.Contains("\"stream\":false") && provider.LastRun is null;
        });
    }
}
