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

    private static async Task WarmUpChecksAsync()
    {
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
