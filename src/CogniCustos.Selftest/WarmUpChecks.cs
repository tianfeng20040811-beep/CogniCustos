using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 05 (K13, F16): the warm-up sentence and the check tool saying whether the model looked.</summary>
internal static partial class Program
{
    private sealed class SeenModel(string reply) : IModelProvider
    {
        public List<string> Users { get; } = [];
        public string Id => "builtin:seen";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            lock (Users) Users.Add(user);
            return Task.FromResult(reply);
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>[10.2] A constrained model that records its warm-ups (system text and whether the output keeps the prefix).</summary>
    private sealed class WarmFrameModel(string id) : IConstrainedModelProvider
    {
        public List<string> Warmed { get; } = [];
        public int FrameCalls { get; private set; }
        public string Id => id;
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) => Task.FromResult("好的。");
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            FrameCalls++;
            return Task.FromResult(string.Empty);
        }

        public Task WarmUpAsync(string system, ConstrainedOutput output, CancellationToken ct = default)
        {
            lock (Warmed) Warmed.Add(system + (output.KeepPrefix ? "|keep" : "|plain"));
            return Task.CompletedTask;
        }
    }

    private static async Task WarmUpChecksAsync()
    {
        // design 40, 10.2-1 and -4: only the intent frame keeps the built-in model's prefix; it is warmed once, with a window only
        await Check("[10.2] only the intent frame's output keeps the prefix; any other constrained output does not", () =>
        {
            var other = new ConstrainedOutput("root ::= \"NO\"", "{\"type\":\"string\"}", 4);
            Console.WriteLine($"      frame keeps {IntentFrame.Output.KeepPrefix}, other keeps {other.KeepPrefix}");
            return Task.FromResult(IntentFrame.Output.KeepPrefix && !other.KeepPrefix);
        });

        await Check("[10.2] frame warm-up: none without a window; with one, once (asked twice), the frame's own prefix, no frame call", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "warmf-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var model = new WarmFrameModel("builtin:warm-test");
                rt.AddModel(model);
                await rt.WarmUpFrameAsync();                     // the selftest and the command line never warm
                var withoutWindow = model.Warmed.Count;
                rt.WarmUpAllowed = true;
                await rt.WarmUpFrameAsync();
                await rt.WarmUpFrameAsync();                     // once per run
                var expected = PromptCatalog.Segment(PromptKeys.IntentFrame, "prefix") + "|keep";
                Console.WriteLine($"      no window {withoutWindow}, window {model.Warmed.Count} warm-up(s), frame prefix {model.Warmed.FirstOrDefault() == expected}, frame calls {model.FrameCalls}, light {rt.FrameLight}");
                return withoutWindow == 0 && model.Warmed.Count == 1 && model.Warmed[0] == expected && model.FrameCalls == 0 && rt.FrameWarmUpStarted && !rt.FrameLight;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("[10.2] frame warm-up: not for a model that is not the built-in one, not with the frame off", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "warmo-" + Guid.NewGuid().ToString("N")[..6]);
            var folder2 = folder + "b";
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var ollama = new WarmFrameModel("ollama:qwen2.5:3b");
                rt.AddModel(ollama);
                rt.WarmUpAllowed = true;
                await rt.WarmUpFrameAsync();
                var off = CogniCustosRuntime.Create(folder2);
                var builtin = new WarmFrameModel("builtin:warm-test");
                off.AddModel(builtin);
                off.WarmUpAllowed = true;
                off.ClassifyByModel = false;
                await off.WarmUpFrameAsync();
                Console.WriteLine($"      other model {ollama.Warmed.Count}, frame off {builtin.Warmed.Count}");
                return ollama.Warmed.Count == 0 && builtin.Warmed.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
                try { Directory.Delete(folder2, true); } catch { }
            }
        });

        await Check("warm-up: a fixed sentence with nothing of the student's; false without a local model", async () =>
        {
            var model = new SeenModel("NO");
            var router = new ModelRouter();
            var none = await new SensitiveContentChecker(router, () => true).WarmUpAsync();
            router.Add(model);
            var ok = await new SensitiveContentChecker(router, () => true).WarmUpAsync();
            Console.WriteLine($"      without a model: {none}; with one: {ok}; the model saw the fixed sentence: {model.Users.Single().EndsWith(SensitiveContentChecker.WarmUpText)}");
            return !none && ok && model.Users.Count == 1 && model.Users[0].EndsWith(SensitiveContentChecker.WarmUpText);
        });

        await Check("warm-up: the runtime warms only with a window, a cloud model and the switch on", async () =>
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "warm-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var rt = CogniCustosRuntime.Create(folder);
                var model = new SeenModel("NO");
                rt.AddModel(model);
                rt.AddCloud(new StubCloud());
                await rt.WarmUpScreeningAsync();                 // no window: the selftest and the CLI never warm
                var withoutWindow = model.Users.Count;
                rt.WarmUpAllowed = true;
                rt.SetModelCheck(false);
                await rt.WarmUpScreeningAsync();                 // switch off
                var switchedOff = model.Users.Count;
                rt.SetModelCheck(true);                          // turning it on warms in the background
                for (var i = 0; i < 50 && rt.LastWarmUp is null; i++) await Task.Delay(20);
                Console.WriteLine($"      no window {withoutWindow}, switch off {switchedOff}, switch on {model.Users.Count} call(s), last {rt.LastWarmUp?.Ok}");
                return withoutWindow == 0 && switchedOff == 0 && model.Users.Count == 1 && rt.LastWarmUp is { Ok: true };
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(folder, true); } catch { }
            }
        });

        await Check("check tool: the reply says whether the local model looked", async () =>
        {
            var router = new ModelRouter();
            router.Add(new SeenModel("NO"));
            var looked = await new SensitiveContentChecker(router, () => true).CheckAsync("周五交作业");
            var notAsked = await new SensitiveContentChecker(router, () => false).CheckAsync("周五交作业");
            var down = await new SensitiveContentChecker(new ModelRouter(), () => true).CheckAsync("周五交作业");
            Console.WriteLine($"      looked {looked.ModelLooked}, switch off {notAsked.ModelLooked}, no model {down.ModelLooked}");
            return looked.ModelLooked && !notAsked.ModelLooked && !down.ModelLooked;
        });
    }
}
