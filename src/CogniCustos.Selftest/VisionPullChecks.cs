using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 04 (G14): the vision model pulled through the Ollama on this computer, with progress and cancel.</summary>
internal static partial class Program
{
    private static async Task VisionPullChecksAsync()
    {
        await Check("vision pull: progress from completed/total, done only on success, an error line fails", async () =>
        {
            var good = new CannedHandler("{\"status\":\"pulling manifest\"}\n{\"status\":\"pulling a\",\"total\":200,\"completed\":50}\n"
                                         + "{\"status\":\"pulling a\",\"total\":200,\"completed\":200}\n{\"status\":\"success\"}\n");
            var seen = new List<double>();
            var progress = new SyncProgress(seen.Add);
            var ok = await OllamaPull.PullAsync("http://127.0.0.1:9", "qwen3-vl:2b-instruct", progress, CancellationToken.None, good);
            var cut = await OllamaPull.PullAsync("http://127.0.0.1:9", "qwen3-vl:2b-instruct", null, CancellationToken.None,
                new CannedHandler("{\"status\":\"pulling a\",\"total\":200,\"completed\":50}\n"));
            var bad = await OllamaPull.PullAsync("http://127.0.0.1:9", "qwen3-vl:2b-instruct", null, CancellationToken.None,
                new CannedHandler("{\"error\":\"pull model manifest: file does not exist\"}\n"));
            Console.WriteLine($"      ok {ok.Ok} progress [{string.Join(",", seen)}]; ended early {cut.Ok}; error {bad.Ok} ({bad.Message})");
            return ok.Ok && seen.SequenceEqual(new[] { 0.25, 1, 1 }) && good.LastBody!.Contains("\"stream\":true") && good.LastBody.Contains("qwen3-vl:2b-instruct")
                   && !cut.Ok && !bad.Ok && bad.Message.Contains("does not exist");
        });

        await Check("vision pull: offered only with Ollama running and the model missing; done makes it the vision model; cancel keeps nothing", async () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "vpull-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(root);
            try
            {
                var settings = Path.Combine(root, "settings.json");
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var roles = new ModelRoleService(router, local, new CloudModelService(router, settings), settings);
                var installed = new List<string> { "qwen2.5:3b" };
                var running = false;
                roles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(running, running ? installed.ToList() : []));
                roles.SpeechStatus = () => new SpeechInfo(true, "windows", "ok");
                string? changed = null;
                roles.VisionChanged = m => changed = m;
                var cancelNext = true;
                roles.OllamaPull = (model, progress, ct) =>
                {
                    if (cancelNext) throw new OperationCanceledException();
                    progress?.Report(0.5);
                    installed.Add(model);
                    return Task.FromResult((true, ""));
                };
                var stopped = (await roles.SnapshotAsync(probe: true))[3];
                running = true;
                var missing = (await roles.SnapshotAsync(probe: true))[3];
                var cancelled = await roles.InstallAsync(ModelRole.Vision, missing.Install!.Key, null);
                var afterCancel = SettingsStore.Load(settings).VisionModel;
                cancelNext = false;
                var done = await roles.InstallAsync(ModelRole.Vision, missing.Install.Key, null);
                var after = roles.Last![3];
                Console.WriteLine($"      stopped offer {stopped.Install is not null}; missing offer {missing.Install?.Key} {missing.Install?.SizeGb} GB; "
                                  + $"cancel {cancelled.Ok} ({cancelled.Message}); done {done.Ok}, now {after.State} {after.Name}, offer {after.Install is not null}");
                return stopped.Install is null && missing.Install is { Key: "ollama:qwen3-vl:2b-instruct", SizeGb: 1.9 }
                       && !cancelled.Ok && afterCancel is null && done.Ok && changed == "qwen3-vl:2b-instruct"
                       && SettingsStore.Load(settings).VisionModel == "qwen3-vl:2b-instruct" && after is { State: ModelState.Ready, Install: null };
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        });
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
