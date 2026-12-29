using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 04, 8.3: the roles table and the answer stamp through the bridge, with no network and no real model.</summary>
internal static partial class SelfCheck
{
    private static bool ModelRoleChecks(string root)
    {
        try
        {
            var data = Path.Combine(root, "models-check");
            var runtime = CogniCustosRuntime.Create(data);
            var source = new RuntimeShellDataSource(runtime);
            var rows = source.ModelRolesAsync(probe: true).GetAwaiter().GetResult();
            string[] states = ["ready", "not-running", "not-installed", "not-configured", "untested", "failed", "not-local", "not-found"];
            var statesOk = rows.Select(r => r.Role).SequenceEqual(new[] { "reasoning", "embedding", "speech", "vision" })
                           && rows.All(r => states.Contains(r.State)) && rows[1].State == "not-installed";

            // a built-in file in the data folder: choosing it is saved and kept by a new runtime on the same folder
            var models = Path.Combine(runtime.Root, "models", "builtin");
            Directory.CreateDirectory(models);
            File.WriteAllText(Path.Combine(models, "qwen2.5-0.5b-instruct-q4_k_m.gguf"), "made-up");
            var refused = source.SetModelChoiceAsync("reasoning", "builtin:qwen2.5-0.5b").GetAwaiter().GetResult();
            var kept = SettingsStore.Load(runtime.SettingsPath) is { LocalModelSource: "builtin", LocalModelFile: "qwen2.5-0.5b-instruct-q4_k_m.gguf" }
                       && File.Exists(Path.Combine(models, "qwen2.5-0.5b-instruct-q4_k_m.gguf"));

            var stamp = source.AskReplyAsync("/tasks", new AskProgress()).GetAwaiter().GetResult()?.Stamp;
            var stampOk = stamp is { Engine: "program" };
            // review 3 #16a: a vision model chosen in Settings is the one pictures use at once, not after a restart
            var (built, startVision) = AppRuntime.Build(Path.Combine(root, "models-vision"), borrowLocalModel: false);
            built.ModelRoles.OllamaList = (_, _) => Task.FromResult(new OllamaTags(true, ["qwen2.5:3b", "llava:7b"]));
            var visionSource = new RuntimeShellDataSource(built, startVision);
            _ = visionSource.CreateReader();
            var before = visionSource.ModelRolesAsync(probe: true).GetAwaiter().GetResult()[3];
            var chose = visionSource.SetModelChoiceAsync("vision", "ollama:llava:7b").GetAwaiter().GetResult();
            var afterRow = visionSource.ModelRolesAsync(probe: false).GetAwaiter().GetResult()[3];
            var switched = chose is null && built.Vision is CogniCustos.Adapters.OllamaVisionModel { ConfiguredModel: "llava:7b" } && !ReferenceEquals(built.Vision, startVision)
                           && before.State == "not-installed" && afterRow is { State: "ready", Name: "llava:7b" };

            // 12-14 ruling at the app's start (line D's 5d74b0f on tf/post-s1): with no local model to answer, Ollama is asked and
            // borrowed from only on this computer; an address on another computer is not asked at all (the handler sees every ask)
            var (near, nearAsked) = BorrowAt(Path.Combine(root, "borrow-here"), "http://127.0.0.1:9");
            var (far, farAsked) = BorrowAt(Path.Combine(root, "borrow-elsewhere"), "http://192.0.2.20:11434");
            var borrowOk = near.SequenceEqual(["ollama:qwen2.5:7b"]) && nearAsked == 1 && far.Count == 0 && farAsked == 0;

            var ok = statesOk && refused is null && kept && stampOk && switched && borrowOk;
            Console.WriteLine($"models   : rows {rows.Count}, states {statesOk}, choice kept after restart {kept}, stamp {stampOk}, "
                              + $"vision before {before.State} {before.Name}, after {afterRow.State} {afterRow.Name}, adapter switched {switched}, "
                              + $"start borrows on this computer [{string.Join(", ", near)}] asked {nearAsked}, elsewhere [{string.Join(", ", far)}] "
                              + $"asked {farAsked}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"models   : failed with {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>A start with no model to answer on a new folder whose settings name this Ollama address: what is borrowed, and
    /// how many times Ollama was asked.</summary>
    private static (List<string> Borrowed, int Asked) BorrowAt(string home, string ollama)
    {
        Directory.CreateDirectory(Path.Combine(home, "state"));
        File.WriteAllText(Path.Combine(home, "state", "settings.json"),
            $"{{ \"UseThunderbird\": false, \"LocalModelSource\": \"builtin\", \"OllamaBaseUrl\": \"{ollama}\" }}");
        var (runtime, _) = AppRuntime.Build(home, borrowLocalModel: false);
        // "no local model to answer" is made true here: a built-in model file beside the program is registered as the last
        // fallback whatever the settings say, and then nothing is borrowed. The package ships one, and a build folder can have one
        // copied in, so the check failed there (12-17, line C: --check exit 1 on a build folder holding the 1.5B file)
        runtime.LocalModels.BuiltInFactory = null;
        runtime.LocalModels.Reorder();
        var tags = new OllamaTagsHandler();
        AppRuntime.BorrowLocalModel(runtime, tags);
        return (runtime.Models.All.Where(p => p.Id.StartsWith("ollama:", StringComparison.Ordinal)).Select(p => p.Id).ToList(), tags.Asked);
    }

    /// <summary>Ollama's list as one 7B model; counts the asks.</summary>
    private sealed class OllamaTagsHandler : HttpMessageHandler
    {
        private int _asked;
        public int Asked => _asked;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _asked);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("{\"models\":[{\"name\":\"qwen2.5:7b\"}]}"),
            });
        }
    }
}
