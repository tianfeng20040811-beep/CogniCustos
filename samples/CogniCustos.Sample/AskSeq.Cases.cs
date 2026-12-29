using System.Diagnostics;
using System.Net;
using System.Text;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Testing;

namespace CogniCustos.Sample;

/// <summary>
/// Design 22a, section 5: --ask-seq tests/calendar-cases.txt --cases [--only R01,S02]. The real model and the real vision model, one
/// model load for the whole run, a new data folder for each case; "frame" and "reply" lines are ignored. "vision off" points the
/// vision model at a closed port, "none" at a model that is not installed, "empty" at qwen3-vl:2b (it read 0 characters of p5 on 12-10).
/// FB-08 (12-16): --fixture-text sends each picture as its fixture's text, with no vision model (how eval\frame-46-cases.txt runs).
/// </summary>
public static partial class AskSeq
{
    private static int RunCases(string file, string[] args)
    {
        var (fixtures, cases) = CalendarCases.Parse(file);
        var only = Array.IndexOf(args, "--only") is var o and >= 0 && o + 1 < args.Length ? args[o + 1].Split(',') : null;
        // FB-08 (12-16): a picture is its fixture's text, as in the self-test, and no vision model reads anything
        var fixtureText = args.Contains("--fixture-text");
        var pictures = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "calendar-pics");
        bool OnePng(string p) => Directory.Exists(pictures) && Directory.GetFiles(pictures, p + "_*.png").Length == 1;
        // a picture is a fixture under --fixture-text, unless the turn has a "vision" line (off, none, empty): that turn meets the
        // vision model it names, as in the run without the switch, so its picture file is read
        // V14 (12-17): "frame fail" and "frame timeout" script a model that breaks or is too slow. A real model cannot be made to,
        // so those cases are named and left out of a real-model run; the self-test runs them.
        var scripted = cases.Where(c => (only is null || only.Contains(c.Id)) && c.Turns.Any(t => t.Frame?.Trim() is "fail" or "timeout"))
            .Select(c => c.Id).ToList();
        var unread = cases.Where(c => (only is null || only.Contains(c.Id)) && !scripted.Contains(c.Id)).SelectMany(c => c.Turns).Where(t => t.Picture is not null)
            .Select(t => fixtureText && t.Vision is null
                ? fixtures.ContainsKey(t.Picture!) ? null : $"{t.Picture} (no fixture of that name in the file)"
                : OnePng(t.Picture!) ? null : $"{t.Picture} (no single calendar-pics\\{t.Picture}_*.png{(fixtureText ? "; its turn has a vision line" : "; --fixture-text sends the file's fixtures instead")})")
            .OfType<string>().Distinct().ToList();
        if (unread.Count > 0)
        {
            // said before any model loads, rather than an exception half-way through the run
            Console.WriteLine("failed   : picture " + string.Join(", ", unread));
            return 2;
        }

        var home = AppRuntime.Home();
        var (runtime, vision) = AppRuntime.Build(home);
        var models = runtime.Models.All.Where(m => m.Role == ModelRole.Reasoning && OnDevice.Is(m)).ToList();
        var gold = Environment.GetEnvironmentVariable("CC_CASE_GOLD") is { Length: > 0 } readings ? new GoldModel(readings) : null;
        if (gold is not null) models = [gold];
        else if (Environment.GetEnvironmentVariable("CC_CASE_CACHE") is { Length: > 0 } kept) models = [.. models.Select(m => (IModelProvider)new CachedModel(m, kept))];
        // design 34, 5.5 and FB-21: the same first lines as the other evaluation commands
        Console.WriteLine($"build : {Measure.BuildId()}");
        Console.WriteLine($"model : {string.Join(", ", models.Select(m => m.Id))}; {(fixtureText ? "pictures from the fixtures, no vision model" : "vision " + vision.ActiveModel)}");
        Console.WriteLine($"time  : {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Console.WriteLine(Measure.OllamaLine(runtime.LocalModels.OllamaBaseUrl));
        if (scripted.Count > 0) Console.WriteLine($"skip  : {string.Join(", ", scripted)} (a scripted model that fails or is too slow; the self-test runs them)");
        var ollama = runtime.LocalModels.OllamaBaseUrl;
        // like --eval-screen (design 34, 5.2): one fixed sentence to each model, not timed and not scored, so the first case
        // does not meet a model that is still loading (12-16: F17 run first on a cold Ollama 7B timed out in the intent frame
        // at 20 s and fell back; warm it passed in 1.7 s)
        foreach (var m in models)
        {
            var warmClock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                using var warmCts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
                m.CompleteAsync("Answer in one word.", SensitiveContentChecker.WarmUpText, warmCts.Token).GetAwaiter().GetResult();
                Console.WriteLine($"warm  : {m.Id} answered in {warmClock.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"warm  : {m.Id} gave no answer in {warmClock.ElapsedMilliseconds} ms ({ex.GetType().Name})");
            }
        }

        using var stand = new StandInOllama();
        var warmed = false;
        var passed = 0;
        var run = 0;
        foreach (var c in cases.Where(c => (only is null || only.Contains(c.Id)) && !scripted.Contains(c.Id)))
        {
            run++;
            var own = Path.Combine(home, "cases-run", c.Id);
            try { if (Directory.Exists(own)) Directory.Delete(own, true); } catch { /* reused */ }
            var rt = CogniCustosRuntime.Create(own);
            foreach (var m in models) rt.AddModel(m);
            if (Environment.GetEnvironmentVariable("CC_CASE_BESIDE") is { Length: > 0 } beside) rt.ReadsBeside = beside == "1";
            if (int.TryParse(Environment.GetEnvironmentVariable("CC_CASE_EXAMPLES"), out var examples)) rt.Examples = examples;
            if (double.TryParse(Environment.GetEnvironmentVariable("CC_CASE_UNDERSTANDS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var from)) rt.UnderstandsFrom = from;   // trying a smaller model with the first step
            if (double.TryParse(Environment.GetEnvironmentVariable("CC_CASE_LIMIT"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds)) rt.MeaningLimit = rt.GuidePickLimit = rt.GuidePickFirstLimit = TimeSpan.FromSeconds(seconds);   // how good it is, however slow the computer
            if (!warmed && models.Any(m => m.Id.StartsWith("builtin:", StringComparison.Ordinal)))
            {
                // the window does this when the cursor first enters the box
                warmed = true;
                var ready = System.Diagnostics.Stopwatch.StartNew();
                rt.WarmUpAllowed = true;
                rt.WarmUpFrameAsync().GetAwaiter().GetResult();
                rt.WarmUpAllowed = false;
                Console.WriteLine($"ready : the instruction in {ready.ElapsedMilliseconds} ms ({LlamaModelProvider.LastFramePath})");
            }

            rt.Ocr = runtime.Ocr;   // design 22a, G7.1: one built-in reader for the run (a case's "ocr off" turns it off)
            var clock = CalendarCases.DefaultToday;
            rt.FrameClock = () => clock;
            rt.Log += line =>
            {
                if (Environment.GetEnvironmentVariable("CC_CASE_LOG") == "all" || line.StartsWith("intent frame", StringComparison.Ordinal) || line.StartsWith("meaning", StringComparison.Ordinal) || line.StartsWith("several things", StringComparison.Ordinal) || line.StartsWith("tool ", StringComparison.Ordinal)
                    || line.StartsWith("agent:", StringComparison.Ordinal) || line.StartsWith("own answer", StringComparison.Ordinal) || line.StartsWith("a text:", StringComparison.Ordinal) || line.StartsWith("guide page", StringComparison.Ordinal))
                    Console.WriteLine("    log    : " + line.Replace('\n', ' '));
            };
            Console.WriteLine($"=== {c.Id} {c.Title}");
            var watch = Stopwatch.StartNew();
            var problems = CalendarCases.RunAsync(c, rt, fixtures,
                turn =>
                {
                    Cool();
                    clock = turn.Today ?? clock;
                    if (gold is not null) gold.Now = $"{c.Id}.{c.Turns.IndexOf(turn) + 1}";
                    rt.Ocr = turn.Ocr == "off" ? null : runtime.Ocr;
                    rt.Vision = turn.Vision switch
                    {
                        "off" => new OllamaVisionModel("http://127.0.0.1:9") { Installed = () => true }, // the same words on a PC with no Ollama
                        "none" => new OllamaVisionModel(stand.Url("none")),
                        "empty" => new OllamaVisionModel(stand.Url("empty")),
                        _ => vision,
                    };
                },
                async turn =>
                {
                    if (fixtureText && turn.Vision is null)
                    {
                        // FB-08: the fixture's text as a picture already read, the way --ask-seq sends "| imagetext=" (no vision model)
                        var text = fixtures[turn.Picture!];
                        Console.WriteLine($"  picture: fixture {turn.Picture}, {text.Length} chars");
                        return new ImageReading(ImageReadOutcome.Read, text, false, "fixture", 0);
                    }

                    var png = Directory.GetFiles(pictures, turn.Picture + "_*.png").Single();
                    var reading = await rt.ReadImageAsync(await File.ReadAllBytesAsync(png)).ConfigureAwait(false);
                    Console.WriteLine($"  vision : {reading.Outcome} {reading.Text.Length} chars {reading.ElapsedMs} ms ({reading.Model})");
                    return reading;
                },
                Console.WriteLine, scripted: false).GetAwaiter().GetResult();
            foreach (var p in problems) Console.WriteLine("  problem: " + p);
            Console.WriteLine($"  {(problems.Count == 0 ? "PASS" : "FAIL")} {c.Id} {watch.ElapsedMilliseconds} ms");
            if (problems.Count == 0) passed++;
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }

        foreach (var m in models.OfType<CachedModel>()) Console.WriteLine($"kept     : {m.Id} asked {m.Asked}, known before {m.Known}");
        Console.WriteLine($"cases    : {passed}/{run} passed");
        return passed == run ? 0 : 1;
    }

    /// <summary>
    /// Stands in for Ollama on a loopback port so that the real adapter meets the two states a real Ollama gives only now and then:
    /// "none" lists text models only (no vision model installed); "empty" lists the vision model and answers every picture with
    /// no text (qwen3-vl:2b read 0 characters of p5 on 12-10, and 207 on another run).
    /// </summary>
    private sealed class StandInOllama : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly int _port;

        public StandInOllama()
        {
            using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                _port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
            }

            _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public string Url(string state) => $"http://127.0.0.1:{_port}/{state}/";

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync().ConfigureAwait(false); }
                catch { return; }
                var path = context.Request.Url!.AbsolutePath;
                var none = path.StartsWith("/none/", StringComparison.Ordinal);
                var body = path.EndsWith("/api/tags", StringComparison.Ordinal)
                    ? none ? """{"models":[{"name":"qwen2.5:3b"}]}""" : """{"models":[{"name":"qwen3-vl:2b-instruct"}]}"""
                    : """{"response":"","done":true,"done_reason":"stop"}""";
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();
            }
        }

        public void Dispose() => _listener.Close();
    }
}
