using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Design 04, M14 / G15: an Ollama address that is not this computer goes through the outbound check.</summary>
internal static partial class Program
{
    private static async Task ElsewhereChecksAsync()
    {
        await Check("models (G15): an Ollama on another computer passes the outbound check and is not an on-device model", () =>
        {
            var root = Path.Combine(AppContext.BaseDirectory, "elsewhere-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(root);
            try
            {
                var settings = Path.Combine(root, "settings.json");
                SettingsStore.Save(settings, new AppSettings() with { LocalModelSource = "ollama", OllamaModel = "qwen2.5:3b", OllamaBaseUrl = "http://10.0.0.8:11434" });
                var router = new ModelRouter();
                var local = new LocalModelService(router, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                var audit = new OutboundAudit(Path.Combine(root, "audit.jsonl"));
                var guard = new OutboundGuard(audit);
                local.SetElsewhereGuard(p => new GuardedModelProvider(p, guard));
                var chain = local.Reorder();
                SettingsStore.Save(settings, SettingsStore.Load(settings) with { OllamaBaseUrl = "http://127.0.0.1:11434" });
                var router2 = new ModelRouter();
                var here = new LocalModelService(router2, settings, Path.Combine(root, "models"), (u, m) => new LocalStub("x", "ollama:" + m), Path.Combine(root, "app"));
                here.SetElsewhereGuard(p => new GuardedModelProvider(p, guard));
                var chainHere = here.Reorder();
                Console.WriteLine($"      elsewhere: {chain.FirstOrDefault()?.GetType().Name}; on device {OnDevice.Reasoning(router) is not null}; here: {chainHere.FirstOrDefault()?.GetType().Name}");
                return Task.FromResult(chain.FirstOrDefault() is GuardedModelProvider && OnDevice.Reasoning(router) is null
                                       && chainHere.FirstOrDefault() is LocalStub);
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        });
    }
}
