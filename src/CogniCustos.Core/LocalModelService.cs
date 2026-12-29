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
    private readonly string _bundledRoot;

    /// <param name="bundledModelsRoot">The models folder that ships beside the program (default: its "models" folder).</param>
    public LocalModelService(ModelRouter router, string settingsPath, string modelsRoot,
        Func<string, string, IModelProvider>? ollamaFactory = null, string? bundledModelsRoot = null)
    {
        _router = router;
        _settingsPath = settingsPath;
        _modelsRoot = modelsRoot;
        _bundledRoot = bundledModelsRoot ?? Path.Combine(AppContext.BaseDirectory, "models");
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
        get => new(_modelsRoot, ActiveChoice);
        private init { }
    }

    /// <summary>The built-in model that would run: the file found first (design 04, B3), else the one the settings name.</summary>
    public LocalModelChoice ActiveChoice =>
        FindBuiltIn()?.Choice ?? LocalModelCatalog.ByFileName(Settings.LocalModelFile) ?? LocalModelCatalog.Default;

    /// <summary>One built-in model file on this computer; <see cref="Bundled"/>: it ships beside the program.</summary>
    public sealed record BuiltInFile(LocalModelChoice Choice, string Path, bool Bundled, long Bytes);

    /// <summary>
    /// B3: by name in this order (the settings' file, the Qwen3.5 ones from large to small (the default 2B is one of them), the 1.5B that was the
    /// default until 12-27, the rest from small to large), each first in the data folder's models\builtin, then beside the program. Nothing is copied.
    /// </summary>
    public BuiltInFile? FindBuiltIn()
    {
        var order = new List<LocalModelChoice>();
        if (LocalModelCatalog.ByFileName(Settings.LocalModelFile) is { } saved) order.Add(saved);
        order.AddRange(LocalModelCatalog.All.Where(c => c.Id.StartsWith("qwen3.5-", StringComparison.Ordinal)).OrderByDescending(c => c.SizeGb));
        order.Add(LocalModelCatalog.Default);
        if (LocalModelCatalog.ById("qwen2.5-1.5b") is { } older) order.Add(older);
        order.AddRange(LocalModelCatalog.All.OrderBy(c => c.SizeGb));
        foreach (var choice in order.Distinct())
            if (Locate(choice) is { } found) return found;
        return null;
    }

    /// <summary>Every catalog model found on this computer (the roles table's choices).</summary>
    public IReadOnlyList<BuiltInFile> InstalledBuiltIns() =>
        LocalModelCatalog.All.Select(Locate).OfType<BuiltInFile>().ToList();

    private BuiltInFile? Locate(LocalModelChoice choice)
    {
        foreach (var (root, bundled) in new[] { (_modelsRoot, false), (_bundledRoot, true) })
        {
            var path = System.IO.Path.Combine(root, "builtin", choice.FileName);
            try
            {
                if (File.Exists(path)) return new BuiltInFile(choice, path, bundled, new FileInfo(path).Length);
            }
            catch (Exception)
            {
                // an unreadable place is not a model
            }
        }

        return null;
    }

    /// <summary>Ollama on this computer (127.0.0.1, localhost, ::1); another address is another computer (M14).</summary>
    public bool OllamaIsLocal => ModelPlacement.IsLoopback(OllamaBaseUrl);

    /// <summary>
    /// Downloads the chosen model and remembers it. The previous file is left on disk (it may be
    /// the one a running provider opened); the next start simply uses the new one.
    /// </summary>
    public async Task<(bool Ok, string Message)> InstallModelAsync(LocalModelChoice choice,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        // design 39, Z13c R2: a file already here (a finished one; an unfinished download ends in .downloading) is not
        // fetched again; choosing it only switches
        var (ok, message) = Locate(choice) is not null
            ? (true, PromptLanguage.L($"{choice.Name} 已经在这台电脑上，换成了它", $"{choice.Name} is already on this computer; switched to it", $"{choice.Name} sudah ada dalam komputer ini; model ini kini digunakan"))
            : await new BuiltInModelInstaller(_modelsRoot, choice).InstallAsync(progress, ct).ConfigureAwait(false);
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
        var before = _router.All.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var chain = Reorder();
        return chain.FirstOrDefault(p => !before.Contains(p.Id));
    }

    /// <summary>
    /// The local models in order (design 04, B2, M13): the chosen one first, then the built-in model whenever its file
    /// is found, as the last fallback. The cloud model stays in front; providers already registered are kept, so a
    /// loaded built-in model is not loaded twice.
    /// </summary>
    private Func<IModelProvider, IModelProvider>? _elsewhereGuard;

    /// <summary>
    /// Design 04, M14 / G15: an Ollama address that is not this computer is wrapped so every call passes the outbound
    /// check, like the cloud; wrapped, it is no longer an on-device model (not the pre-send check model).
    /// </summary>
    public void SetElsewhereGuard(Func<IModelProvider, IModelProvider> guard) => _elsewhereGuard = guard;

    public IReadOnlyList<IModelProvider> Reorder()
    {
        var existing = _router.All;
        IModelProvider Reuse(IModelProvider p) => existing.FirstOrDefault(e => e.Id == p.Id && e is not ICloudModelProvider) ?? p;

        var chain = new List<IModelProvider>();
        IModelProvider? chosen = null;
        if (Source == LocalModelSource.Ollama && !string.IsNullOrWhiteSpace(OllamaModel) && !IsHostedModel(OllamaModel))
            chosen = !OllamaIsLocal && _elsewhereGuard is { } guard
                ? guard(_ollamaFactory(OllamaBaseUrl, OllamaModel))   // G15: content to another computer is checked first
                : Reuse(_ollamaFactory(OllamaBaseUrl, OllamaModel));
        var builtIn = FindBuiltIn() is { } file && BuiltInFactory is not null ? Reuse(BuiltInFactory(file.Path, UseGpu)) : null;
        if (Source == LocalModelSource.BuiltIn && builtIn is not null) chosen = builtIn;

        if (chosen is not null) chain.Add(chosen);
        if (builtIn is not null && !ReferenceEquals(builtIn, chosen)) chain.Add(builtIn);
        _router.ReplaceLocal(ModelRole.Reasoning, chain);
        return chain;
    }

    /// <summary>The roles table chose a built-in model: saved, used from the next call; no file is deleted (M4, M5).</summary>
    public (bool Ok, string Message) ChooseBuiltIn(string catalogId)
    {
        if (LocalModelCatalog.ById(catalogId) is not { } choice || Locate(choice) is null)
            return (false, PromptLanguage.L("这个内置模型在这台电脑上找不到。", "This built-in model is not on this computer."));
        Settings = SettingsStore.Load(_settingsPath) with { LocalModelSource = "builtin", LocalModelFile = choice.FileName, BuiltInInstalled = true };
        SettingsStore.Save(_settingsPath, Settings);
        Source = LocalModelSource.BuiltIn;
        Reorder();
        return (true, PromptLanguage.L($"推理改用内置 · {choice.Name}", $"Reasoning now uses built-in · {choice.Name}", $"Penaakulan kini menggunakan model terbina dalam · {choice.Name}"));
    }

    /// <summary>The roles table chose an Ollama model: saved, used from the next call; the built-in file stays (M5).</summary>
    public (bool Ok, string Message) ChooseOllama(string model)
    {
        model = (model ?? string.Empty).Trim();
        if (model.Length == 0 || IsHostedModel(model))
            return (false, PromptLanguage.L("这个名字不能当本机模型用。", "This name cannot be used as a local model."));
        Settings = SettingsStore.Load(_settingsPath) with { LocalModelSource = "ollama", OllamaModel = model };
        SettingsStore.Save(_settingsPath, Settings);
        Source = LocalModelSource.Ollama;
        Reorder();
        return (true, PromptLanguage.L($"推理改用 Ollama · {model}", $"Reasoning now uses Ollama · {model}", $"Penaakulan kini menggunakan Ollama · {model}"));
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

    /// <summary>A built-in model file is found (the file decides, not the setting, design 04, T1).</summary>
    public bool BuiltInInstalled => FindBuiltIn() is not null;

    public string BuiltInPath => Installer.Folder;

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
                $"{model} runs on Ollama's servers, so what it gets leaves this computer; set it up as a cloud model instead.",
                $"{model} berjalan pada pelayan Ollama, jadi kandungan yang diterimanya keluar daripada komputer ini; sediakan model ini sebagai model awan."));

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

        // the cloud stays where it is; a copy beside the program, if any, stays the last fallback (design 04, M13, B2)
        Reorder();

        var note = deletedMessage.Length > 0 ? PromptLanguage.L($"；{deletedMessage}", $"; {deletedMessage}") : "";
        return (true, PromptLanguage.L($"已切换到 Ollama 模型 {model}{note}", $"Switched to the Ollama model {model}{note}", $"Bertukar kepada model Ollama {model}{note}"));
    }

    /// <summary>Go back to the bundled model. Refused when it is not installed (it was removed).</summary>
    public (bool Ok, string Message) UseBuiltIn()
    {
        if (FindBuiltIn() is null)
            return (false, PromptLanguage.L("内置模型还没装；先在设置页下载，或继续用 Ollama。",
                "The built-in model is not installed; download it in Settings first, or keep using Ollama."));

        Settings = SettingsStore.Load(_settingsPath) with { LocalModelSource = "builtin", BuiltInInstalled = true };
        SettingsStore.Save(_settingsPath, Settings);
        Source = LocalModelSource.BuiltIn;

        Reorder();

        return (true, PromptLanguage.L("已换回内置模型", "Switched back to the built-in model"));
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
            message = PromptLanguage.L("没有可删除的内置模型", "There is no built-in model to delete");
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
            $"Deleted the bundled model (freed {Math.Round(bytes / 1024d / 1024d, 1)} MB)",
            $"Model terbina dalam telah dipadam ({Math.Round(bytes / 1024d / 1024d, 1)} MB dikosongkan)");
        // only the downloaded copy goes; the one that ships beside the program stays and still answers (B6)
        if (FindBuiltIn() is { Bundled: true })
            message += PromptLanguage.L("；程序旁边随包带的那份没有删，仍然可用", "; the copy that ships beside the program was not deleted and still works");

        if (Source == LocalModelSource.BuiltIn)
        {
            Source = LocalModelSource.None;
        }

        return true;
    }

    /// <summary>What the settings page shows on the "Small local model" row.</summary>
    /// <param name="answering">The local model that answers now. With no built-in file the row said "Built-in model not installed" under a table that said that a model is ready (12-28, a student's remark).</param>
    public string StatusText(string? answering = null) => Source switch
    {
        LocalModelSource.Ollama => $"Ollama · {OllamaModel}",
        _ when answering is { Length: > 0 } && BuiltInText() is null => PromptLanguage.L($"{answering}（现在用的是它，不用再装内置模型）", $"{answering} (in use now; the built-in model is not needed)", $"{answering} (sedang digunakan; model terbina dalam tidak diperlukan)"),
        LocalModelSource.BuiltIn => BuiltInText() ?? PromptLanguage.L("内置模型还没装", "Built-in model not installed"),
        _ => BuiltInText() ?? PromptLanguage.L("还没装本机模型", "No local model installed"),
    };

    /// <summary>The built-in model as the rest of the app writes it ("内置 · Qwen2.5 1.5B"); it was its folder's name ("builtin"). Null when there is none.</summary>
    private string? BuiltInText() => FindBuiltIn() is { } file
        ? PromptLanguage.L("内置 · ", "Built-in · ") + file.Choice.Name
        : null;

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
internal sealed class StandbyOllamaProvider : IModelProvider, INetworkModel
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

/// <summary>Where a model runs (design 04, M14).</summary>
public static class ModelPlacement
{
    /// <summary>localhost, or an address that is the loopback (127.0.0.1, ::1).</summary>
    public static bool IsLoopback(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && System.Net.IPAddress.IsLoopback(ip);
    }
}
