using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// The one place that assembles a runtime for this demo.
///
/// It exists because "the settings test passes but the reader still says there is no model"
/// can only be answered if the GUI, the CLI checks and the diagnostics build the runtime the
/// same way. Before this, each entry point wired its own copy and they could drift.
/// </summary>
internal static class AppRuntime
{
    public const string OllamaUrl = "http://127.0.0.1:11434";
    public const string VisionModel = "qwen3-vl:4b";

    /// <summary>
    /// What happened at start-up that the student should know (a copy of old data that failed, a data
    /// folder that could not be found): shown once in the window, never only on a console it does not have.
    /// </summary>
    public static List<string> StartupNotices { get; } = [];

    public static string Home(string? overrideRoot = null)
    {
        // an explicit folder (argument or COGNICUSTOS_HOME) is never migrated into: it is the home
        var explicitHome = !string.IsNullOrWhiteSpace(overrideRoot)
                           || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(DataHome.RootVariable));

        var root = DataHome.Resolve(overrideRoot);

        // the pre-1.0.5 layout kept the data next to the exe; copy it over on first start, and also
        // look in a sibling folder of an earlier version (a new release is unzipped elsewhere)
        var legacy = explicitHome ? null : DataHome.FindLegacyData(AppContext.BaseDirectory);
        var prepared = DataHome.Prepare(root, legacy, message => Console.WriteLine("[data] " + message));

        if (prepared.Warning is not null)
        {
            Console.Error.WriteLine(prepared.Warning);
            StartupNotices.Add(prepared.Warning);
        }

        if (prepared.Migrated) Console.WriteLine($"[data] moved from {prepared.MovedFrom} to {prepared.Root}");

        return prepared.Root;
    }

    /// <summary>Runtime + the vision adapter the reader uses for boxes without a text layer.</summary>
    public static (CogniCustosRuntime Runtime, OllamaVisionModel Vision) Build(string root,
        bool borrowLocalModel = true, Action<string>? log = null)
    {
        // the data folder is a setting: the database, models and downloaded files may live on
        // another drive while the settings stay in the per-user folder
        var settingsPath = Path.Combine(root, "state", "settings.json");
        var dataRoot = SettingsStore.Load(settingsPath).DataRoot;

        // a data folder that cannot be found (a drive not plugged in, a folder deleted): start on the default
        // folder this time and say so, instead of failing or creating an empty one there. The setting stays,
        // so plugging the drive back in and starting again uses it again (01 section 6)
        string? missingDataRoot = null;
        if (!string.IsNullOrWhiteSpace(dataRoot) && !DataHome.HoldsData(dataRoot))
        {
            missingDataRoot = dataRoot;
            dataRoot = null;
        }

        var runtime = log is null
            ? CogniCustosRuntime.Create(root, dataRoot)
            : CogniCustosRuntime.Create(root, dataRoot, log);

        // the desktop app injects the real HTTP and llama.cpp adapters after construction
        runtime.CloudModels.SetFactory((url, model, key) => new OpenAiCompatibleProvider(url, model, key));
        runtime.LocalModels.BuiltInFactory = (path, gpu) =>
            new LlamaModelProvider(path, gpuLayers: gpu ? 99 : 0, preferVulkan: gpu);
        runtime.LocalModels.OllamaFactory = (url, model) => new OllamaModelProvider(url, model);

        // the local model named in the settings is registered behind any cloud model, so it can
        // answer when the cloud cannot be reached (plan F4)
        var saved = runtime.LocalModels.RegisterSaved();
        if (saved is not null) log?.Invoke($"local model registered: {saved.Id}");

        // the language is part of the settings: opening the app again keeps the one chosen last time.
        // COGNI_LANG still wins, so the CLI checks can exercise the other language without a window
        var savedLanguage = SettingsStore.Load(runtime.SettingsPath).UiLanguage;
        var language = Environment.GetEnvironmentVariable("COGNI_LANG")
                       ?? savedLanguage
                       ?? CogniCustos.Ui.Localization.Localizer.Current;
        // without a window (--ask, --model-status ...) there is no Avalonia application to load the
        // interface dictionary from; only the prompt language applies then
        if (Avalonia.Application.Current is not null) CogniCustos.Ui.Localization.Localizer.SetLanguage(language);
        PromptCatalog.ConfigureLanguage(language);

        if (missingDataRoot is not null)
            StartupNotices.Add(PromptLanguage.L(
                $"设置里的数据文件夹现在找不到（{missingDataRoot}），这次先用默认的数据文件夹（{runtime.Root}）。接上那个盘后重新打开程序，就会用回它。",
                $"The data folder in the settings cannot be found right now ({missingDataRoot}), so this time the app uses the default one ({runtime.Root}). Plug that drive in and open the app again to use it again."));

        var vision = new OllamaVisionModel(OllamaUrl, VisionModel);

        if (borrowLocalModel) BorrowLocalModel(runtime);

        return (runtime, vision);
    }

    /// <summary>
    /// Register a local Ollama model as the session's fallback, but only when nothing else is
    /// available and only if one is already installed. This is what makes a fresh demo folder
    /// able to answer questions without a configuration step; it changes no settings on disk.
    /// </summary>
    public static void BorrowLocalModel(CogniCustosRuntime runtime)
    {
        try
        {
            // borrow when no LOCAL model is available: a configured cloud model needs a local one
            // behind it to fall back to (it used to count the cloud model and borrow nothing)
            var already = runtime.Models.All.Any(p =>
                p.Role == ModelRole.Reasoning && p.IsAvailable && p is not ICloudModelProvider);
            if (already) return;

            var probe = new OllamaModelProvider(OllamaUrl, "probe");
            if (!probe.IsAvailable) return;

            // models Ollama runs on its own servers are not local: never borrowed
            var installed = probe.ListModelsAsync().GetAwaiter().GetResult()
                .Where(m => !LocalModelService.IsHostedModel(m)).ToList();
            var pick = installed.FirstOrDefault(m => m.StartsWith("qwen2.5:7b", StringComparison.OrdinalIgnoreCase))
                       ?? installed.FirstOrDefault(m => !m.Contains("vl", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("coder", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("r1", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(pick)) return;

            runtime.AddModel(new OllamaModelProvider(OllamaUrl, pick));
            Console.WriteLine($"borrowed local model: {pick}");
        }
        catch
        {
            // borrowing is a convenience; failing to borrow must not stop the app
        }
    }
}
