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
    /// <summary>The default vision tag (design 07, R6); the settings' VisionModel overrides it.</summary>
    public const string VisionModel = ModelRoleService.RecommendedVision; // user test 12-06 (#18): the thinking 2b wrote no answer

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
        var legacy = explicitHome ? null : DataHome.FindLegacyData(AppContext.BaseDirectory, root);
        var prepared = DataHome.Prepare(root, legacy, message => Console.WriteLine("[data] " + message));

        if (prepared.Warning is not null)
        {
            Console.Error.WriteLine(prepared.Warning);
            StartupNotices.Add(prepared.Warning);
        }

        if (prepared.Migrated) Console.WriteLine($"[data] moved from {prepared.MovedFrom} to {prepared.Root}");
        if (prepared.Notice is not null) StartupNotices.Add(prepared.Notice); // design 39, Z13b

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
        // with nothing saved, the first window start follows Windows' language and remembers it (user test 12-06, round 2)
        var language = StartLanguage(runtime.SettingsPath, remember: Avalonia.Application.Current is not null);
        // without a window (--ask, --model-status ...) there is no Avalonia application to load the
        // interface dictionary from; only the prompt language applies then
        if (Avalonia.Application.Current is not null) CogniCustos.Ui.Localization.Localizer.SetLanguage(language);
        PromptCatalog.ConfigureLanguage(language);

        if (missingDataRoot is not null)
            StartupNotices.Add(PromptLanguage.L(
                $"设置里的数据文件夹现在找不到（{missingDataRoot}），这次先用默认的数据文件夹（{runtime.Root}）。接上那个盘后重新打开程序，就会用回它。",
                $"The data folder in the settings cannot be found right now ({missingDataRoot}), so this time the app uses the default one ({runtime.Root}). Plug that drive in and open the app again to use it again."));

        // design 39, Z2 (R5): a saved cloud key this computer cannot open is said once at start.
        // 12-14 ruling: the mail app passwords are not mentioned. R35 hides the block where they are entered, and the app
        // does not read mail with these accounts, so a password it cannot open changes nothing and the student would have
        // nowhere to enter it again. Put the mail half back when that block is shown again.
        if (runtime.CloudModels.KeyUnreadable)
            StartupNotices.Add(PromptLanguage.L(
                "这台电脑读不出保存的云端模型密钥，请在设置里重新填写。",
                "The saved cloud model key cannot be read on this computer. Enter it again in Settings."));

        // review S8 (12-07): the built-in model will be copied to a plain-English folder before its first answer: said now, before the copy
        if (runtime.LocalModels.Settings.LocalModelSource == "builtin"
            && runtime.LocalModels.FindBuiltIn() is { } builtInFile
            && CogniCustos.Adapters.LlamaModelProvider.MirrorPlan(builtInFile.Path) is { } mirrorPlan)
            StartupNotices.Add(mirrorPlan);

        // the vision model: the saved choice, else the default (the roles table picks an installed one, design 04, M11)
        // pictures are read only by an Ollama on this computer: the address from the settings is checked in Probe (design 07, R4)
        var vision = new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, ModelRoleService.EffectiveVision(SettingsStore.Load(runtime.SettingsPath).VisionModel, VisionModel));
        runtime.Vision = vision;
        // design 22a, G7.1: the text reader that ships with the program reads first (its two model files: the data folder's
        // models\ocr, then models\ocr beside the program); without them pictures go to the vision model as before
        runtime.Ocr = CogniCustos.Adapters.OnnxOcrReader.Find(
            [.. new[] { dataRoot, root }.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => Path.Combine(r!, "models", "ocr")),
                Path.Combine(AppContext.BaseDirectory, "models", "ocr")]);
        WireModelRoles(runtime);

        if (borrowLocalModel) BorrowLocalModel(runtime);

        return (runtime, vision);
    }

    /// <summary>
    /// The language this start uses: COGNI_LANG (the CLI checks), else the one saved last time ("zh-CN" counts as
    /// "zh"), else the system's interface language (zh-* Chinese, anything else English). A code the app has no
    /// dictionary for is passed over, never handed to the window.
    /// With <paramref name="remember"/> (a window start) and nothing saved at all, the system's choice is written
    /// into the settings, so a later change of the Windows language does not flip the app. That write goes through
    /// <see cref="SettingsStore.Update"/> (the same lock and one-step replace as every save) and sets UiLanguage only
    /// if it is still empty; a saved choice is never written again. <paramref name="system"/> is for the checks.
    /// </summary>
    public static string StartLanguage(string settingsPath, System.Globalization.CultureInfo? system = null, bool remember = false)
    {
        if (CogniCustos.Ui.Localization.Localizer.Match(Environment.GetEnvironmentVariable("COGNI_LANG")) is { } forced)
            return forced;

        var saved = SettingsStore.Load(settingsPath).UiLanguage;
        var chosen = CogniCustos.Ui.Localization.Localizer.StartChoice(saved, system ?? System.Globalization.CultureInfo.CurrentUICulture);
        if (!remember || !string.IsNullOrWhiteSpace(saved)) return chosen;

        try
        {
            var after = SettingsStore.Update(settingsPath, s => string.IsNullOrWhiteSpace(s.UiLanguage) ? s with { UiLanguage = chosen } : null);
            // someone saved a choice in between: that one wins
            return CogniCustos.Ui.Localization.Localizer.Match(after.UiLanguage) ?? chosen;
        }
        catch (Exception)
        {
            return chosen; // the folder cannot be written: this start still opens in the system's language
        }
    }

    /// <summary>The roles table's probes and tests, which need the adapters Core cannot see (design 04, 6.2).</summary>
    private static void WireModelRoles(CogniCustosRuntime runtime)
    {
        var roles = runtime.ModelRoles;
        roles.OllamaList = async (url, ct) =>
        {
            try
            {
                using var quick = CancellationTokenSource.CreateLinkedTokenSource(ct);
                quick.CancelAfter(OllamaModelProvider.ProbeTimeout);
                // review 12-07: no answer is "not running", never "running with nothing installed" (that offered a pull)
                var models = await new OllamaModelProvider(url, "probe").TryListModelsAsync(quick.Token).ConfigureAwait(false);
                return models is null ? new OllamaTags(false, []) : new OllamaTags(true, models);
            }
            catch (Exception)
            {
                return new OllamaTags(false, []);
            }
        };
        // design 29, R19: the one VoiceInput, shared with the microphones
        var voice = SpeechSetup.For(runtime);
        roles.SpeechStatus = () => SpeechSetup.Status(voice);
        roles.SpeechWantsModel = () => voice.WantsModel;
        roles.SpeechChoose = model => SpeechSetup.Choose(runtime, model);
        roles.SpeechInstallOffer = () => SpeechSetup.Offer(runtime, voice);
        roles.SpeechInstall = (choice, progress, ct) => SpeechSetup.InstallAsync(runtime, choice, progress, ct);
        // design 04, G14: the vision model is pulled only through the Ollama on this computer; review 3 #16b: the same address
        // the picture path uses (the settings' one), and nothing when that address is another machine
        roles.OllamaPull = (model, progress, ct) => runtime.LocalModels.OllamaIsLocal
            ? OllamaPull.PullAsync(runtime.LocalModels.OllamaBaseUrl, model, progress, ct)
            : Task.FromResult((false, PromptLanguage.L("识图只在这台电脑上做，设置里的 Ollama 地址不是本机。", "Pictures are only read on this computer, and the Ollama address in Settings is another machine.")));
        // review 3 #16a: a vision model chosen (or pulled) in Settings is used at once by the picture path and the reader
        roles.VisionChanged = model => runtime.Vision = new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, model);
        roles.CloudTest = async (url, model, key, ct) => await new OpenAiCompatibleProvider(url, model, key).TestAsync(ct).ConfigureAwait(false);
        roles.VisionTest = async (model, ct) =>
        {
            // a 96 x 96 white picture with a black square, drawn here: nothing of the student's is sent
            var bgra = new byte[96 * 96 * 4];
            for (var y = 0; y < 96; y++)
                for (var x = 0; x < 96; x++)
                {
                    var dark = x is >= 28 and < 68 && y is >= 28 and < 68;
                    var i = (y * 96 + x) * 4;
                    bgra[i] = bgra[i + 1] = bgra[i + 2] = dark ? (byte)0 : (byte)255;
                    bgra[i + 3] = 255;
                }
            var started = DateTimeOffset.Now;
            var answer = await new OllamaVisionModel(runtime.LocalModels.OllamaBaseUrl, model)
                .DescribeAsync("图里是什么形状？用一个词回答。", CogniCustos.Documents.PngEncoder.FromBgra(96, 96, bgra), ct).ConfigureAwait(false);
            var ms = (long)(DateTimeOffset.Now - started).TotalMilliseconds;
            return string.IsNullOrWhiteSpace(answer) ? new RoleTestResult(false, ms, "the answer was empty") : new RoleTestResult(true, ms, answer.Trim());
        };
    }

    /// <summary>
    /// Register a local Ollama model as the session's fallback, but only when nothing else is
    /// available and only if one is already installed. This is what makes a fresh demo folder
    /// able to answer questions without a configuration step; it changes no settings on disk.
    /// </summary>
    /// <param name="handler">Only for the sample check: answers Ollama's calls instead of a real Ollama, and sees whether
    /// Ollama was asked at all (5d74b0f's check on tf/post-s1 reads the contacts record, which this branch does not have).</param>
    public static void BorrowLocalModel(CogniCustosRuntime runtime, HttpMessageHandler? handler = null)
    {
        try
        {
            // borrow when no LOCAL model is available: a configured cloud model needs a local one
            // behind it to fall back to (it used to count the cloud model and borrow nothing)
            var already = runtime.Models.All.Any(p =>
                p.Role == ModelRole.Reasoning && p.IsAvailable && p is not ICloudModelProvider);
            if (already) return;

            // 12-14 ruling, as the commands' NamedModel.BorrowWhenNone: only from Ollama on this computer. An address on another
            // computer is not even asked (design 45, 1-7 C: nothing goes there until Ollama is turned on), and a model borrowed from
            // it would answer without the check before sending (design 04, G15 wraps only the one chosen in Settings)
            if (!runtime.LocalModels.OllamaIsLocal) return;

            // a list answered within 2 s is Ollama running (its availability now also asks for one named model); at the address the
            // settings name (design 36, 5.4: a closed port there means no Ollama, it used to borrow from the default address anyway)
            var url = runtime.LocalModels.OllamaBaseUrl;
            var probe = new OllamaModelProvider(url, "probe", handler: handler);
            IReadOnlyList<string> listed;
            using (var quick = new CancellationTokenSource(OllamaModelProvider.ProbeTimeout))
                listed = probe.ListModelsAsync(quick.Token).GetAwaiter().GetResult();

            // models Ollama runs on its own servers are not local: never borrowed
            var installed = listed.Where(m => !LocalModelService.IsHostedModel(m)).ToList();
            var pick = installed.FirstOrDefault(m => m.StartsWith("qwen2.5:7b", StringComparison.OrdinalIgnoreCase))
                       ?? installed.FirstOrDefault(m => !m.Contains("vl", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("coder", StringComparison.OrdinalIgnoreCase)
                                                       && !m.Contains("r1", StringComparison.OrdinalIgnoreCase));

            if (string.IsNullOrWhiteSpace(pick)) return;

            runtime.AddModel(new OllamaModelProvider(url, pick, handler: handler));
            Console.WriteLine($"borrowed local model: {pick}");
        }
        catch
        {
            // borrowing is a convenience; failing to borrow must not stop the app
        }
    }
}
