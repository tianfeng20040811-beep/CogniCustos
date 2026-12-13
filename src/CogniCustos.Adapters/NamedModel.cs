using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Adapters;

/// <summary>
/// 12-11 ruling (line C's note on <c>--reader-evidence ... --model qwen2.5:3b</c> running the built-in 1.5B): a command-line
/// run that names a model with <c>--model builtin</c> or an Ollama tag uses that model alone, or stops and says why. The named
/// model replaces every other reasoning model, so nothing falls back to the built-in one without a word.
/// </summary>
public static class NamedModel
{
    /// <summary>The name after <c>--model</c>, or null when there is none.</summary>
    public static string? Of(string[] args) =>
        Array.IndexOf(args, "--model") is var at and >= 0 && at + 1 < args.Length ? args[at + 1] : null;

    /// <summary>
    /// Makes the named model the only reasoning model in <paramref name="router"/>. When it cannot be used the router is left
    /// as it was and the reason comes back: Ollama did not answer, the model is not in Ollama, or there is no built-in model.
    /// </summary>
    public static (IModelProvider? Model, string Reason) Use(ModelRouter router, string name, string ollamaUrl)
    {
        if (name == "builtin")
        {
            var builtin = router.All.FirstOrDefault(m => m.Role == ModelRole.Reasoning && m.Id.StartsWith("builtin:", StringComparison.Ordinal) && m.IsAvailable);
            if (builtin is null) return (null, "the built-in model is not set up here, or its file is missing");
            router.ReplaceRole(ModelRole.Reasoning, builtin);
            return (builtin, string.Empty);
        }

        var ollama = new OllamaModelProvider(ollamaUrl, name);
        var listed = ollama.TryListModelsAsync().GetAwaiter().GetResult();
        if (listed is null) return (null, $"Ollama at {ollamaUrl} did not answer");
        if (!ollama.IsAvailable)
            return (null, $"{name} is not in Ollama at {ollamaUrl} (installed: {(listed.Count == 0 ? "none" : string.Join(", ", listed))})");
        router.ReplaceRole(ModelRole.Reasoning, ollama);
        return (ollama, string.Empty);
    }

    /// <summary>
    /// With no <c>--model</c> and no usable reasoning model in the home: borrow <paramref name="model"/> from Ollama at the
    /// address in the settings (12-11 ruling: every Ollama request, /api/tags and the chat alike, goes to the settings'
    /// address, as BorrowLocalModel does since 92f74bf; it used to be 127.0.0.1:11434 written in). The resolved model.
    /// </summary>
    /// <remarks>
    /// 12-14 ruling: only from this computer (localhost, 127.0.0.1, ::1). A settings address on another computer would
    /// send page text there without the check before sending, so nothing is borrowed; <see cref="NotLocal"/> says why.
    /// </remarks>
    public static IModelProvider? BorrowWhenNone(CogniCustosRuntime runtime, string model = "qwen2.5:7b")
    {
        var resolved = runtime.Models.Resolve(ModelRole.Reasoning);
        if (resolved is not (null or StandbyModelProvider)) return resolved;
        if (NotLocal(runtime) is not null) return resolved;
        var ollama = new OllamaModelProvider(SettingsStore.Load(runtime.SettingsPath).OllamaBaseUrl, model);
        if (ollama.IsAvailable) runtime.AddModel(ollama);
        return runtime.Models.Resolve(ModelRole.Reasoning);
    }

    /// <summary>
    /// 12-14 ruling: null when the settings' Ollama address is this computer (localhost, 127.0.0.1, ::1); else the line
    /// the commands print before they stop with 2 (naming a model with --model is the way on).
    /// </summary>
    public static string? NotLocal(CogniCustosRuntime runtime)
    {
        var url = SettingsStore.Load(runtime.SettingsPath).OllamaBaseUrl;
        var host = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Trim('[', ']') : string.Empty;
        return host is "localhost" or "127.0.0.1" or "::1" || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            ? null
            : $"Ollama in the settings is not on this computer ({url}); nothing is borrowed. Name a model with --model.";
    }

    /// <summary><see cref="Use(ModelRouter, string, string)"/> on a runtime, with Ollama's address from its settings (the commands' path).</summary>
    public static (IModelProvider? Model, string Reason) Use(CogniCustosRuntime runtime, string name) =>
        Use((ModelRouter)runtime.Models, name, SettingsStore.Load(runtime.SettingsPath).OllamaBaseUrl);
}
