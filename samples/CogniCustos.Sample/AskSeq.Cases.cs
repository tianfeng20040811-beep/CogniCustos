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
/// </summary>
public static partial class AskSeq
{
    private static int RunCases(string file, string[] args)
    {
        var (fixtures, cases) = CalendarCases.Parse(file);
        var only = Array.IndexOf(args, "--only") is var o and >= 0 && o + 1 < args.Length ? args[o + 1].Split(',') : null;
        var home = AppRuntime.Home();
        var (runtime, vision) = AppRuntime.Build(home);
        var models = runtime.Models.All.Where(m => m.Role == ModelRole.Reasoning && OnDevice.Is(m)).ToList();
        Console.WriteLine($"model    : {string.Join(", ", models.Select(m => m.Id))}; vision {vision.ActiveModel}");
        var ollama = runtime.LocalModels.OllamaBaseUrl;
        using var stand = new StandInOllama();
        var pictures = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(file))!, "calendar-pics");
        var passed = 0;
        var run = 0;
        foreach (var c in cases.Where(c => only is null || only.Contains(c.Id)))
        {
            run++;
            var own = Path.Combine(home, "cases-run", c.Id);
            try { if (Directory.Exists(own)) Directory.Delete(own, true); } catch { /* reused */ }
            var rt = CogniCustosRuntime.Create(own);
            foreach (var m in models) rt.AddModel(m);
            rt.Ocr = runtime.Ocr;   // design 22a, G7.1: one built-in reader for the run (a case's "ocr off" turns it off)
            var clock = CalendarCases.DefaultToday;
            rt.FrameClock = () => clock;
            rt.Log += line =>
            {
                if (line.StartsWith("intent frame", StringComparison.Ordinal) || line.StartsWith("tool ", StringComparison.Ordinal)
                    || line.StartsWith("agent:", StringComparison.Ordinal))
                    Console.WriteLine("    log    : " + line.Replace('\n', ' '));
            };
            Console.WriteLine($"=== {c.Id} {c.Title}");
            var watch = Stopwatch.StartNew();
            var problems = CalendarCases.RunAsync(c, rt, fixtures,
                turn =>
                {
                    clock = turn.Today ?? clock;
                    rt.Ocr = turn.Ocr == "off" ? null : runtime.Ocr;
                    rt.Vision = turn.Vision switch
                    {
                        "off" => new OllamaVisionModel("http://127.0.0.1:9"),
                        "none" => new OllamaVisionModel(stand.Url("none")),
                        "empty" => new OllamaVisionModel(stand.Url("empty")),
                        _ => vision,
                    };
                },
                async turn =>
                {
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
