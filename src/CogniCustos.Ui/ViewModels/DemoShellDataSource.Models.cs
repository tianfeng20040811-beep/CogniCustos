namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// The roles table in the sample (design 04, 6.4): made-up rows. Reasoning: Ollama qwen2.5:3b ready, the built-in Qwen2.5 1.5B
/// behind it, a cloud line saved but not tried; embedding locked; speech ready; vision not installed. Choices, the cloud tick,
/// tests and installs only change this memory.
/// </summary>
public sealed partial class DemoShellDataSource
{
    internal bool DemoOllamaStopped { get; set; }
    private string _demoReasoning = "ollama:qwen2.5:3b";
    private bool _demoCloudOn = true;
    private readonly Dictionary<string, (bool Ok, DateTime At, long Ms, string Detail)> _demoEvidence = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<ModelRoleRow>> ModelRolesAsync(bool probe = true)
    {
        var ollama = _demoReasoning.StartsWith("ollama:", StringComparison.Ordinal);
        var name = ollama ? "qwen2.5:3b" : "Qwen2.5 1.5B";
        var state = ollama && DemoOllamaStopped ? "not-running" : "ready";
        var basis = ollama ? "tags" : "file";
        DateTime? at = DateTime.Now;
        var detail = ollama ? string.Empty : "qwen2.5-1.5b-instruct-q4_k_m.gguf";
        if (_demoEvidence.TryGetValue(_demoReasoning, out var e) && state == "ready")
            (state, basis, at, detail) = e.Ok ? ("ready", "tested", e.At, (e.Ms / 1000.0).ToString("0.#")) : ("failed", "tested", e.At, e.Detail);
        var choices = new List<ModelChoice>
        {
            new("ollama:qwen2.5:3b", "ollama", "qwen2.5:3b", true, null),
            new("builtin:qwen2.5-1.5b", "builtin", "Qwen2.5 1.5B", true, null),
        };
        var cloudState = _demoEvidence.TryGetValue("cloud", out var c) ? (c.Ok ? "ready" : "failed") : "untested";
        var reasoning = new ModelRoleRow("reasoning", _demoReasoning, ollama ? "ollama" : "builtin", name, state, basis, at, detail, choices,
            ollama ? [Builtin15] : [], state == "not-running" ? Builtin15 : null, false, true, null,
            new ModelCloudLine(true, _demoCloudOn, "demo-model", "api.example.com", cloudState, c.Ok ? "tested" : "none", c.Ok ? c.At : null,
                c.Ok ? (c.Ms / 1000.0).ToString("0.#") : string.Empty, 0));
        IReadOnlyList<ModelRoleRow> rows =
        [
            reasoning,
            new("embedding", "none", "none", string.Empty, "not-installed", "none", null, string.Empty,
                [new ModelChoice("none", "none", string.Empty, false, "embedding-unused")], [], null, false, false, null, null),
            new("speech", "windows", "windows", string.Empty, "ready", "speech", DateTime.Now, "Windows · microphone found",
                [new ModelChoice("windows", "windows", string.Empty, true, null), new ModelChoice("speech-model", "none", string.Empty, false, "speech-model")],
                [], null, false, true, null, null),
            new("vision", "ollama:qwen3-vl:2b-instruct", "ollama", "qwen3-vl:2b-instruct", DemoOllamaStopped ? "not-running" : "not-installed", "none", DateTime.Now, "qwen3-vl:2b-instruct",
                [new ModelChoice("ollama:qwen3-vl:2b-instruct", "ollama", "qwen3-vl:2b-instruct", true, "not-installed")], [], null, false, true, null, null),
        ];
        return Task.FromResult(rows);
    }

    public Task<string?> SetModelChoiceAsync(string role, string key)
    {
        if (role != "reasoning") return Task.FromResult<string?>(null);
        _demoReasoning = key;
        return Task.FromResult<string?>(null);
    }

    public string? SetCloudEnabled(bool enabled)
    {
        _demoCloudOn = enabled;
        return null;
    }

    public Task<ModelTestResult> TestModelRoleAsync(string role, bool cloudLine, CancellationToken ct = default)
    {
        var key = cloudLine ? "cloud" : role == "reasoning" ? _demoReasoning : role;
        var ok = !(role == "reasoning" && !cloudLine && DemoOllamaStopped && _demoReasoning.StartsWith("ollama:", StringComparison.Ordinal));
        _demoEvidence[key] = (ok, DateTime.Now, 1200, ok ? string.Empty : "connection refused");
        return Task.FromResult(new ModelTestResult(ok, 1200, ok ? "可以" : "connection refused"));
    }

    public string OllamaAddress() => "http://127.0.0.1:11434";

    private static string Builtin15 => string.Format(CogniCustos.Ui.Localization.Localizer.Get("Settings.Roles.Engine.builtin"), "Qwen2.5 1.5B");
}
