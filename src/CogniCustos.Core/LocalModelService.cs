using CogniCustos.Contracts;

namespace CogniCustos.Core;

public enum LocalModelSource
{
    /// <summary>The model shipped with the app (free, no setup).</summary>
    BuiltIn,

    /// <summary>The user's own Ollama install; choosing it removes the bundled model.</summary>
    Ollama,

    /// <summary>Nothing local: the runtime falls back to standby or a cloud model.</summary>
    None,
}

/// <summary>
/// Owns the switch between the bundled local model and the user's Ollama
/// (docs/PARTITION-MODEL.md §8.7, and the settings sketch):
///
/// - the Ollama option is the **advanced, pre-filled** path: address is fixed at
///   127.0.0.1:11434, the user only types a model name;
/// - choosing it **removes the bundled model** on purpose — the point of that button is
///   to free the disk, not to run both;
/// - adding a model *in addition* is the "add custom models" path, not this one.
/// </summary>
public sealed class LocalModelService
{
    private readonly string _settingsPath;
    private readonly ModelRouter _router;
    private Func<string, string, IModelProvider> _ollamaFactory;
    private readonly string _modelsRoot;

    public LocalModelService(ModelRouter router, string settingsPath, string modelsRoot,
        Func<string, string, IModelProvider>? ollamaFactory = null)
    {
        _router = router;
        _settingsPath = settingsPath;
        _modelsRoot = modelsRoot;
        _ollamaFactory = ollamaFactory ?? ((url, model) => new StandbyOllamaProvider(url, model));

        Settings = SettingsStore.Load(_settingsPath);
        Source = Parse(Settings.LocalModelSource);
        Installer = new BuiltInModelInstaller(_modelsRoot);
    }

    /// <summary>
    /// Manages the installed model's file (download / verify / path). Which model that is comes
    /// from the settings: the picker records the file name it downloaded.
    /// </summary>
    public BuiltInModelInstaller Installer
    {
        get => new(_modelsRoot,
            LocalModelCatalog.ByFileName(Settings.LocalModelFile) ?? LocalModelCatalog.Default);
        private init { }
    }

    /// <summary>The model the settings currently point at (the default when nothing was picked yet).</summary>
    public LocalModelChoice ActiveChoice =>
        LocalModelCatalog.ByFileName(Settings.LocalModelFile) ?? LocalModelCatalog.Default;

    /// <summary>
    /// Downloads the chosen model and remembers it. The previous file is left on disk (it may be
    /// the one a running provider opened); the next start simply uses the new one.
    /// </summary>
    public async Task<(bool Ok, string Message)> InstallModelAsync(LocalModelChoice choice,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var installer = new BuiltInModelInstaller(_modelsRoot, choice);
        var (ok, message) = await installer.InstallAsync(progress, ct).ConfigureAwait(false);
        if (ok)
        {
            // read the file again first: the language, the data folder and the chosen model are written
            // elsewhere, and saving the copy loaded at start-up would erase them (TW 3bfceb3/15fc2e5/e36d82e)
            Settings = SettingsStore.Load(_settingsPath) with { LocalModelFile = choice.FileName, BuiltInInstalled = true };
            SettingsStore.Save(_settingsPath, Settings);
        }

        return (ok, message);
    }

    /// <summary>
    /// Creates the provider for a built-in model file. The desktop app sets this to the
    /// LLamaSharp provider; Core cannot reference the adapter that owns it.
    /// </summary>
    public Func<string, bool, IModelProvider>? BuiltInFactory { get; set; }

    /// <summary>
    /// Creates the provider for an Ollama model. Core only has a stand-in that reports itself
    /// unavailable; the app sets the real HTTP adapter here. Without it the settings page's
    /// "use Ollama" registered the stand-in, so no model answered after choosing Ollama.
    /// </summary>
    public Func<string, string, IModelProvider> OllamaFactory
    {
        get => _ollamaFactory;
        set => _ollamaFactory = value ?? ((url, model) => new StandbyOllamaProvider(url, model));
    }

    /// <summary>
    /// At startup: register the local model the settings name (the bundled one when installed,
    /// or the chosen Ollama model). It goes behind a configured cloud model and is the one that
    /// answers when the cloud cannot be reached. The bundled model loads lazily, so this costs
    /// nothing until it is used. Returns what was registered, or null.
    /// </summary>
    public IModelProvider? RegisterSaved()
    {
        IModelProvider? provider = null;
        if (Source == LocalModelSource.Ollama && !string.IsNullOrWhiteSpace(OllamaModel) && !IsHostedModel(OllamaModel))
            provider = _ollamaFactory(OllamaBaseUrl, OllamaModel);
        else if (Source == LocalModelSource.BuiltIn && Installer.IsInstalled && BuiltInFactory is not null)
            provider = BuiltInFactory(Installer.ModelPath, UseGpu);

        if (provider is null) return null;
        if (_router.All.Any(p => p.Id == provider.Id)) return null;

        _router.Add(provider);
        return provider;
    }

    /// <summary>Hardware acceleration for the bundled model (Vulkan on AMD/Intel, CUDA on NVIDIA).</summary>
    public bool UseGpu
    {
        get => Settings.UseGpu;
        set
        {
            if (Settings.UseGpu == value) return;
            Settings = SettingsStore.Load(_settingsPath) with { UseGpu = value };
            SettingsStore.Save(_settingsPath, Settings);
        }
    }

    /// <summary>What the hardware-acceleration row shows.</summary>
    public string GpuStatusText() => UseGpu
        ? PromptLanguage.L("已开启（Vulkan）", "On (Vulkan)")
        : PromptLanguage.L("已关闭（CPU）", "Off (CPU)");

    public AppSettings Settings { get; private set; }

    public LocalModelSource Source { get; private set; }

    /// <summary>The address the settings name; the local default when they are empty.</summary>
    public string OllamaBaseUrl => string.IsNullOrWhiteSpace(Settings.OllamaBaseUrl)
        ? "http://127.0.0.1:11434"
        : Settings.OllamaBaseUrl;

    public string OllamaModel => Settings.OllamaModel;

    public bool BuiltInInstalled => Settings.BuiltInInstalled && Installer.IsInstalled;

    public string BuiltInPath => Installer.Folder;

    /// <summary>The bundled model's name, as the settings page shows it.</summary>
    public string BuiltInModelName => BuiltInInstalled && File.Exists(Path.Combine(BuiltInPath, "model.json"))
        ? ReadModelName()
        : string.Empty;

    // ---------- switching ----------

    /// <summary>
    /// Ollama runs some names on its own servers through the local daemon ("…:120b-cloud", "…:cloud"):
    /// they are not on this computer, and what they get must not be treated as staying here.
    /// </summary>
    public static bool IsHostedModel(string? name) =>
        name is not null && (name.Trim().EndsWith("-cloud", StringComparison.OrdinalIgnoreCase)
                             || name.Trim().EndsWith(":cloud", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Switch to Ollama. Per the design this also deletes the bundled model, because the
    /// user is choosing this option to free the disk.
    /// </summary>
    public (bool Ok, string Message) UseOllama(string model)
    {
        model = (model ?? string.Empty).Trim();
        if (model.Length == 0)
            return (false, PromptLanguage.L("请填写 Ollama 里的模型名称（例如 qwen2.5:7b）。",
                "Enter the model name as it is in Ollama (for example qwen2.5:7b)."));
        if (IsHostedModel(model))
            return (false, PromptLanguage.L($"{model} 在 Ollama 的服务器上运行，内容会离开本机；请在云端模型里配置。",
                $"{model} runs on Ollama's servers, so what it gets leaves this computer; set it up as a cloud model instead."));

        var deleted = DeleteBuiltIn(out var deletedMessage);
        if (!deleted) return (false, deletedMessage);

        Settings = SettingsStore.Load(_settingsPath) with
        {
            LocalModelSource = "ollama",
            OllamaModel = model,
            BuiltInInstalled = false,
            OllamaBaseUrl = OllamaBaseUrl,
        };
        SettingsStore.Save(_settingsPath, Settings);
        Source = LocalModelSource.Ollama;

        _router.ReplaceRole(ModelRole.Reasoning, _ollamaFactory(OllamaBaseUrl, model));

        var note = deletedMessage.Length > 0 ? PromptLanguage.L($"；{deletedMessage}", $"; {deletedMessage}") : "";
        return (true, PromptLanguage.L($"已切换到 Ollama 模型 {model}{note}", $"Switched to the Ollama model {model}{note}"));
    }

    /// <summary>Go back to the bundled model. Refused when it is not installed (it was removed).</summary>
    public (bool Ok, string Message) UseBuiltIn()
    {
        if (!Installer.IsInstalled)
            return (false, PromptLanguage.L("内置模型尚未安装；请先在设置页下载，或继续使用 Ollama。",
                "The bundled model is not installed; download it in Settings first, or keep using Ollama."));

        Settings = SettingsStore.Load(_settingsPath) with { LocalModelSource = "builtin", BuiltInInstalled = true };
        SettingsStore.Save(_settingsPath, Settings);
        Source = LocalModelSource.BuiltIn;

        _router.ReplaceRole(ModelRole.Reasoning,
            BuiltInFactory is null ? null : BuiltInFactory(Installer.ModelPath, UseGpu));

        return (true, PromptLanguage.L("已切换回内置本地模型", "Switched back to the bundled local model"));
    }

    /// <summary>Download the bundled model; then switch to it.</summary>
    public async Task<(bool Ok, string Message)> InstallBuiltInAsync(IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var (ok, message) = await Installer.InstallAsync(progress, ct).ConfigureAwait(false);
        if (!ok) return (false, message);

        Settings = SettingsStore.Load(_settingsPath) with { BuiltInInstalled = true };
        SettingsStore.Save(_settingsPath, Settings);
        return (true, message);
    }

    /// <summary>Remove the bundled model's files. Used by both the switch and the Delete button.</summary>
    public bool DeleteBuiltIn(out string message)
    {
        message = string.Empty;

        if (!Directory.Exists(BuiltInPath))
        {
            Settings = SettingsStore.Load(_settingsPath) with { BuiltInInstalled = false };
            SettingsStore.Save(_settingsPath, Settings);
            message = PromptLanguage.L("没有可删除的内置模型", "There is no bundled model to delete");
            return true;
        }

        long bytes = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(BuiltInPath, "*", SearchOption.AllDirectories))
            {
                bytes += new FileInfo(file).Length;
            }

            Directory.Delete(BuiltInPath, recursive: true);
        }
        catch (Exception)
        {
            return false;
        }

        Settings = SettingsStore.Load(_settingsPath) with { BuiltInInstalled = false };
        SettingsStore.Save(_settingsPath, Settings);
        message = PromptLanguage.L($"已删除内置模型（释放 {Math.Round(bytes / 1024d / 1024d, 1)} MB）",
            $"Deleted the bundled model (freed {Math.Round(bytes / 1024d / 1024d, 1)} MB)");

        if (Source == LocalModelSource.BuiltIn)
        {
            Source = LocalModelSource.None;
        }

        return true;
    }

    /// <summary>What the settings page shows on the "Small local model" row.</summary>
    public string StatusText() => Source switch
    {
        LocalModelSource.Ollama => $"Ollama · {OllamaModel}",
        LocalModelSource.BuiltIn => BuiltInInstalled
            ? Path.GetFileName(BuiltInPath)
            : PromptLanguage.L("内置模型未安装", "Bundled model not installed"),
        _ => BuiltInInstalled ? BuiltInModelName : PromptLanguage.L("未安装本地模型", "No local model installed"),
    };

    private string ReadModelName()
    {
        try
        {
            var json = File.ReadAllText(Path.Combine(BuiltInPath, "model.json"));
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("name", out var name) ? name.GetString() ?? "builtin" : "builtin";
        }
        catch
        {
            return "builtin";
        }
    }

    private static LocalModelSource Parse(string? value) => value switch
    {
        "ollama" => LocalModelSource.Ollama,
        "none" => LocalModelSource.None,
        _ => LocalModelSource.BuiltIn,
    };
}

/// <summary>
/// Placeholder provider for the Ollama path when no real HTTP client is injected: it
/// reports unavailable instead of pretending to answer. The desktop app injects the real
/// Ollama adapter; tests inject their own.
/// </summary>
internal sealed class StandbyOllamaProvider : IModelProvider
{
    public StandbyOllamaProvider(string baseUrl, string model)
    {
        BaseUrl = baseUrl;
        Model = model;
    }

    public string BaseUrl { get; }
    public string Model { get; }

    public string Id => $"ollama:{Model}";
    public ModelRole Role => ModelRole.Reasoning;
    public bool IsAvailable => false;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        => Task.FromResult("(Ollama provider not wired in this process)");
}
