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
            string[] states = ["ready", "not-running", "not-installed", "not-configured", "untested", "failed"];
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
            var ok = statesOk && refused is null && kept && stampOk;
            Console.WriteLine($"models   : rows {rows.Count}, states {statesOk}, choice kept after restart {kept}, stamp {stampOk}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"models   : failed with {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
