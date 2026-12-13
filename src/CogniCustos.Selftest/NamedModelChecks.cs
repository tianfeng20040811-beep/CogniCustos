using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-11 ruling: <c>--model</c> on a command-line run is the model used, or the run stops with the reason.</summary>
internal static partial class Program
{
    /// <summary>A made-up Ollama that answers every /api/tags with these models until the token is cancelled.</summary>
    /// <remarks>12-11: also answers POST /api/chat with "ok", and writes each request line ("POST /api/chat") into <paramref name="seen"/>.</remarks>
    private static Task FakeOllamaTags(TcpListener listener, string[] models, CancellationToken stop, List<string>? seen = null) => Task.Run(async () =>
    {
        static string Reply(string body) => "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "
                                            + Encoding.UTF8.GetByteCount(body) + "\r\n\r\n" + body;
        var tags = Reply("{\"models\":[" + string.Join(",", models.Select(m => $"{{\"name\":\"{m}\"}}")) + "]}");
        var chat = Reply("{\"model\":\"x\",\"message\":{\"role\":\"assistant\",\"content\":\"ok\"},\"done\":true}");
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop); }
            catch { return; }
            using (client)
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var got = new StringBuilder();
                while (!got.ToString().Contains("\r\n\r\n"))
                {
                    var n = await stream.ReadAsync(buffer, stop);
                    if (n == 0) break;
                    got.Append(Encoding.UTF8.GetString(buffer, 0, n));
                }

                var head = got.ToString();
                var line = head.Split("\r\n")[0];
                if (seen is not null) lock (seen) seen.Add(string.Join(' ', line.Split(' ').Take(2)));
                var isChat = line.Contains("/api/chat", StringComparison.Ordinal);
                if (isChat && Regex.Match(head, @"Content-Length:\s*(\d+)", RegexOptions.IgnoreCase) is { Success: true } cl)
                {
                    // read the body so the client is not cut off while it is still sending
                    var bodyStart = head.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4;
                    var have = Encoding.UTF8.GetByteCount(head[bodyStart..]);
                    var want = int.Parse(cl.Groups[1].Value);
                    while (have < want)
                    {
                        var n = await stream.ReadAsync(buffer, stop);
                        if (n == 0) break;
                        have += n;
                    }
                }
                else if (isChat && head.Contains("chunked", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = new StringBuilder(head[(head.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..]);
                    while (!rest.ToString().Contains("\r\n0\r\n\r\n"))
                    {
                        var n = await stream.ReadAsync(buffer, stop);
                        if (n == 0) break;
                        rest.Append(Encoding.UTF8.GetString(buffer, 0, n));
                    }
                }

                await stream.WriteAsync(Encoding.UTF8.GetBytes(isChat ? chat : tags), stop);
            }
        }
    }, stop);

    private static async Task NamedModelChecks()
    {
        static ModelRouter WithBuiltIn()
        {
            var router = new ModelRouter();
            router.Add(new PickModel(["x"]) { Id = "builtin:qwen2.5-1.5b-instruct-q4_k_m" });
            return router;
        }

        await Check("--model (12-11 ruling): an Ollama tag when Ollama does not answer stops with the reason; the built-in model is not used instead", () =>
        {
            var router = WithBuiltIn();
            var (model, reason) = NamedModel.Use(router, "qwen2.5:3b", "http://127.0.0.1:9");
            return Task.FromResult(model is null && reason.Contains("did not answer", StringComparison.Ordinal)
                                   && router.All.Count == 1 && NamedModel.Of(["--reader-evidence", "a.pdf", "2", "explain", "--model", "qwen2.5:3b"]) == "qwen2.5:3b"
                                   && NamedModel.Of(["--reader-evidence", "a.pdf", "2", "explain"]) is null);
        });

        await Check("--model (12-11 ruling): a tag Ollama does not have stops and lists what it has; a tag it has is the only reasoning model", async () =>
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var stop = new CancellationTokenSource();
            var serve = FakeOllamaTags(listener, ["qwen2.5:7b", "qwen2.5:3b"], stop.Token);
            try
            {
                var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
                var router = WithBuiltIn();
                var (missing, why) = NamedModel.Use(router, "qwen2.5:14b", url);
                var missingOk = missing is null && why.Contains("not in Ollama", StringComparison.Ordinal) && why.Contains("qwen2.5:3b", StringComparison.Ordinal)
                                && router.All.Count == 1;
                var (model, reason) = NamedModel.Use(router, "qwen2.5:3b", url);
                var resolved = router.Resolve(ModelRole.Reasoning);
                return missingOk && model is not null && reason.Length == 0 && model.Id == "ollama:qwen2.5:3b"
                       && resolved.Id == "ollama:qwen2.5:3b" && router.All.Count(m => m.Role == ModelRole.Reasoning) == 1;
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                try { await serve; } catch { }
            }
        });

        await Check("--model (12-11 ruling): on a runtime (--reader-evidence, --reader-node) the Ollama address comes from the settings; a failure leaves the models as they were", () =>
        {
            var home = Path.Combine(Path.GetTempPath(), "cc-named-model-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                Directory.CreateDirectory(Path.Combine(home, "state"));
                File.WriteAllText(Path.Combine(home, "state", "settings.json"), "{\"OllamaBaseUrl\":\"http://127.0.0.1:9\"}");
                var runtime = CogniCustosRuntime.Create(home);
                runtime.AddModel(new PickModel(["x"]) { Id = "builtin:qwen2.5-1.5b-instruct-q4_k_m" });
                var before = runtime.Models.All.Count;
                var (model, reason) = NamedModel.Use(runtime, "qwen2.5:3b");
                return Task.FromResult(model is null && reason.Contains("127.0.0.1:9", StringComparison.Ordinal)
                                       && runtime.Models.All.Count == before
                                       && runtime.Models.Resolve(ModelRole.Reasoning).Id == "builtin:qwen2.5-1.5b-instruct-q4_k_m");
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(home, true); } catch { }
            }
        });

        // 12-11 ruling: every Ollama request, /api/tags and the chat alike, goes to the address in the settings
        async Task<bool> ChatGoesToSettings(Func<CogniCustosRuntime, string, IModelProvider?> pick, bool realProgram = false)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var stop = new CancellationTokenSource();
            var seen = new List<string>();
            var serve = FakeOllamaTags(listener, ["qwen2.5:7b", "qwen2.5:3b"], stop.Token, seen);
            var home = Path.Combine(Path.GetTempPath(), "cc-ollama-address-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
                Directory.CreateDirectory(Path.Combine(home, "state"));
                SettingsStore.Save(Path.Combine(home, "state", "settings.json"), realProgram
                    ? new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", OllamaBaseUrl = url }
                    : new AppSettings() with { OllamaBaseUrl = url });
                var runtime = CogniCustosRuntime.Create(home);
                var model = pick(runtime, url);
                if (model is null || model is StandbyModelProvider) return false;
                var answer = await model.CompleteAsync("system", "user");
                lock (seen) return answer.Contains("ok", StringComparison.Ordinal) && seen.Contains("POST /api/chat");
            }
            catch
            {
                return false;
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                try { await serve; } catch { }
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(home, true); } catch { }
            }
        }

        await Check("Ollama address (12-11 ruling): --model's chat request goes to the settings' address, not 11434", () =>
            ChatGoesToSettings((runtime, _) => NamedModel.Use(runtime, "qwen2.5:3b").Model));

        await Check("Ollama address (12-11 ruling): with no --model, the borrowed model (--reader-evidence, --reader-check, --reader-node) chats with the settings' address", () =>
            ChatGoesToSettings((runtime, _) => NamedModel.BorrowWhenNone(runtime)));

        await Check("Ollama address (12-14 ruling): with no --model, nothing is borrowed from an address that is not this computer", async () =>
        {
            // 127.0.0.2 is not one of localhost, 127.0.0.1 and ::1, so it stands for another computer; the fake Ollama
            // there sees every request, so a borrow would show up
            var listener = new TcpListener(IPAddress.Parse("127.0.0.2"), 0);
            listener.Start();
            using var stop = new CancellationTokenSource();
            var seen = new List<string>();
            var serve = FakeOllamaTags(listener, ["qwen2.5:7b"], stop.Token, seen);
            var home = Path.Combine(Path.GetTempPath(), "cc-ollama-far-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var url = $"http://127.0.0.2:{((IPEndPoint)listener.LocalEndpoint).Port}";
                Directory.CreateDirectory(Path.Combine(home, "state"));
                SettingsStore.Save(Path.Combine(home, "state", "settings.json"), new AppSettings() with { OllamaBaseUrl = url });
                var runtime = CogniCustosRuntime.Create(home);
                var model = NamedModel.BorrowWhenNone(runtime);
                await Task.Delay(300);
                var borrowed = model is not (null or StandbyModelProvider);
                var why = NamedModel.NotLocal(runtime);
                bool none;
                lock (seen) none = seen.Count == 0;
                var localOk = NamedModel.NotLocal(CogniCustosRuntime.Create(Path.Combine(home, "x"))) is null; // the default 127.0.0.1:11434
                var ok = !borrowed && none && why is not null && why.Contains("--model", StringComparison.Ordinal) && localOk;
                if (!ok) Console.WriteLine($"      borrowed={borrowed} requests={seen.Count} why={why} default-local={localOk}");
                return ok;
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                try { await serve; } catch { }
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(home, true); } catch { }
            }
        });

        await Check("Ollama address (12-11 ruling): the program's own Ollama model (the settings' choice) chats with the settings' address", () =>
            ChatGoesToSettings((runtime, _) =>
            {
                runtime.LocalModels.OllamaFactory = (address, name) => new OllamaModelProvider(address, name);
                runtime.LocalModels.RegisterSaved();
                return runtime.Models.Resolve(ModelRole.Reasoning);
            }, realProgram: true));

        await Check("--model (12-11 ruling): builtin picks the built-in model alone, and says so when there is none", () =>
        {
            var router = WithBuiltIn();
            router.Add(new PickModel(["y"]) { Id = "ollama:qwen2.5:7b" });
            var (model, _) = NamedModel.Use(router, "builtin", "http://127.0.0.1:9");
            var (none, reason) = NamedModel.Use(new ModelRouter(), "builtin", "http://127.0.0.1:9");
            return Task.FromResult(model?.Id == "builtin:qwen2.5-1.5b-instruct-q4_k_m" && router.Resolve(ModelRole.Reasoning).Id == model.Id
                                   && router.All.Count == 1 && none is null && reason.Contains("built-in", StringComparison.Ordinal));
        });
    }
}
