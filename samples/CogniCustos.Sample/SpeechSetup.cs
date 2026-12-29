using System.Runtime.CompilerServices;
using CogniCustos.Adapters;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 29, R19: the one <see cref="VoiceInput"/> of a runtime, shared by the settings row and the microphones, with
/// the local Whisper model first (unless the settings say Windows) and the Windows engine as the fallback.
/// </summary>
internal static class SpeechSetup
{
    private static readonly ConditionalWeakTable<CogniCustosRuntime, VoiceInput> Voices = new();

    /// <summary>The program's folder: a model in its models\speech counts as here (R2). The self-check puts its own folder in its place.</summary>
    private static string _appDir = AppContext.BaseDirectory;

    public static VoiceInput For(CogniCustosRuntime runtime) => Voices.GetValue(runtime, Build);

    private static VoiceInput Build(CogniCustosRuntime runtime)
    {
        var settings = SettingsStore.Load(runtime.SettingsPath);
        var modelsRoot = Path.GetDirectoryName(runtime.LocalModels.Installer.Folder);
        var whisper = new WhisperSpeechRecognizer(modelsRoot, _appDir, () => new MicrophoneCapture(), gpu: () => DiscreteGpu(runtime),
            gpuLater: () => GpuMayCome(SettingsStore.Load(runtime.SettingsPath).UseGpu, Measure.Gpus()));
        var voice = new VoiceInput(new SystemSpeechRecognizer(), whisper, SpeechEngines.Of(settings.SpeechEngine) == SpeechEngines.Whisper);
        voice.Configure(Options(runtime, []));
        return voice;
    }

    /// <summary>
    /// Design 29, R20: a discrete GPU is "in use" when hardware acceleration is on, the built-in model loaded through
    /// Vulkan in this run, and the device it chose is a discrete one. The Vulkan number is the device for Whisper.
    /// </summary>
    public static SpeechGpu? DiscreteGpu(CogniCustosRuntime runtime)
    {
        if (!SettingsStore.Load(runtime.SettingsPath).UseGpu) return null;
        return GpuOf(LlamaModelProvider.LastVulkanDevice);
    }

    /// <summary>
    /// Design 50, C5: hardware acceleration is on and Windows lists a discrete graphics card. The speech library is loaded once
    /// per run, so on such a computer small starts with the one that can also use the card; turbo can then follow without
    /// restarting. On every other computer nothing changes.
    /// </summary>
    internal static bool GpuMayCome(bool acceleration, string gpus) => acceleration && LlamaModelProvider.IsDiscrete(gpus);

    /// <summary>"Vulkan1" with a discrete description → device 1; anything else → null.</summary>
    public static SpeechGpu? GpuOf((string Name, string Description)? device)
    {
        if (device is not { } d || !LlamaModelProvider.IsDiscrete(d.Description)) return null;
        var digits = new string(d.Name.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var index) ? new SpeechGpu(index, d.Description) : null;
    }

    /// <summary>
    /// Review 12-17 ④: the models folder Settings downloads the speech models into (their speech\ folder is in it), found
    /// without building the runtime: the data folder from the settings when it holds the database, else the home folder,
    /// as <see cref="AppRuntime.Build"/> picks it.
    /// </summary>
    public static string ModelsRoot(string home)
    {
        var dataRoot = SettingsStore.Load(Path.Combine(home, "state", "settings.json")).DataRoot;
        return Path.Combine(DataHome.ResolveDataRoot(home, DataHome.HoldsData(dataRoot) ? dataRoot : null), "models");
    }

    /// <summary>
    /// Design 29, R22: the next speech model to offer while one is missing — Whisper small first (the
    /// model that runs on the processor), then large-v3-turbo. Null when both are here or the local
    /// model is not wanted. Nothing is bundled: both are downloaded in Settings on demand.
    /// </summary>
    public static RoleInstallOffer? Offer(CogniCustosRuntime runtime, VoiceInput voice)
    {
        if (voice.Model is not WhisperSpeechRecognizer whisper) return null;
        var modelsRoot = Path.GetDirectoryName(runtime.LocalModels.Installer.Folder);
        var small = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, modelsRoot, _appDir, out _);
        var choice = OfferFor(small is not null, whisper.TurboPath is not null, voice.WantsModel, DiscreteGpu(runtime) is not null);
        return choice is null ? null : OfferOf(choice);
    }

    /// <summary>
    /// Design 60, R1: one download at a time, the first that holds: Whisper small while it is missing, whatever engine is chosen
    /// and whatever the graphics card; large-v3-turbo only when small is here, the local model is chosen and a discrete GPU is
    /// in use (29 R20), so a computer without one is never led to 574 MB it cannot use; else none.
    /// </summary>
    internal static LocalModelChoice? OfferFor(bool smallHere, bool turboHere, bool modelChosen, bool discreteGpu) =>
        !smallHere ? SpeechModelCatalog.Small
        : !turboHere && modelChosen && discreteGpu ? SpeechModelCatalog.Turbo
        : null;

    private static RoleInstallOffer OfferOf(LocalModelChoice choice) =>
        new("speech:" + choice.Id, choice.Name, choice.SizeGb, new Uri(choice.Url).Host, "file");

    /// <summary>Design 29, R22: the chosen speech model into &lt;models&gt;\speech\ (size and SHA-256 checked by the installer).</summary>
    /// <remarks>
    /// Design 60, R4: pressing the download is choosing the local model. When it is in, <c>SpeechEngine</c> is saved as whisper
    /// (also after Windows was chosen), the shared <see cref="VoiceInput"/> uses it at once and the recogniser loads it at the
    /// next press, without restarting. <paramref name="install"/> stands in for the download in the self-check.
    /// </remarks>
    public static async Task<(bool Ok, string Message)> InstallAsync(CogniCustosRuntime runtime, string choiceId, IProgress<double>? progress, CancellationToken ct,
        Func<LocalModelChoice, IProgress<double>?, CancellationToken, Task<(bool Ok, string Message)>>? install = null)
    {
        var choice = choiceId == SpeechModelCatalog.Small.Id ? SpeechModelCatalog.Small
            : choiceId == SpeechModelCatalog.Turbo.Id ? SpeechModelCatalog.Turbo
            : null;
        if (choice is null)
            return (false, PromptLanguage.L("这一项这一版不能安装。", "This cannot be installed in this version."));
        var modelsRoot = Path.GetDirectoryName(runtime.LocalModels.Installer.Folder) ?? runtime.Root;
        var result = install is not null
            ? await install(choice, progress, ct).ConfigureAwait(false)
            : await new BuiltInModelInstaller(modelsRoot, choice, folderName: SpeechModelCatalog.FolderName).InstallAsync(progress, ct).ConfigureAwait(false);
        if (!result.Ok) return result;

        SettingsStore.Save(runtime.SettingsPath, SettingsStore.Load(runtime.SettingsPath) with { SpeechEngine = SpeechEngines.Whisper });
        var voice = For(runtime);
        voice.UseModel(true);
        if (voice.Model is WhisperSpeechRecognizer whisper) whisper.Reload(choice);
        return result;
    }

    /// <summary>Design 60, test: R1 (which download is offered) and R4 (after a download the local model is chosen and used).</summary>
    internal static async Task<(bool Ok, string Summary)> SelfTest()
    {
        var offers = new[]
        {
            OfferFor(false, false, true, false) == SpeechModelCatalog.Small,  // small missing, no discrete GPU
            OfferFor(false, false, false, true) == SpeechModelCatalog.Small,  // small missing, Windows chosen
            OfferFor(true, false, true, false) is null,                       // small here, no discrete GPU: no turbo
            OfferFor(true, false, true, true) == SpeechModelCatalog.Turbo,    // small here, discrete GPU in use
            OfferFor(true, true, true, true) is null,                         // both here
            OfferFor(true, false, false, true) is null,                       // small here, Windows chosen
        };

        var root = Path.Combine(Scratch.Root, "cognicustos-speech-install-" + Guid.NewGuid().ToString("N")[..8]);
        var variable = Environment.GetEnvironmentVariable(SpeechModelCatalog.PathVariable);
        var appDir = _appDir;
        try
        {
            // a model named in COGNI_ASR_MODEL would be found first, and one beside this program too (line C, 12-19): neither is
            // what this checks, so there is none of either
            Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, null);
            _appDir = Path.Combine(root, "program");
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "home"));
            SettingsStore.Save(runtime.SettingsPath, SettingsStore.Load(runtime.SettingsPath) with { SpeechEngine = SpeechEngines.Windows });
            var voice = For(runtime);
            var windowsFirst = !voice.WantsModel && !voice.PreferModel;
            // design 60, V1: not downloaded is said whatever was chosen
            var notDownloaded = Status(voice).Detail == SpeechMessages.NotDownloaded && !SmallHere(voice);
            var downloads = 0;
            var refused = await InstallAsync(runtime, "speech:unknown", null, CancellationToken.None, (_, _, _) =>
            {
                downloads++;
                return Task.FromResult((true, "downloaded"));
            }).ConfigureAwait(false);
            var installed = await InstallAsync(runtime, SpeechModelCatalog.Small.Id, null, CancellationToken.None, (choice, _, _) =>
            {
                downloads++;
                var file = Path.Combine(Path.GetDirectoryName(runtime.LocalModels.Installer.Folder)!, SpeechModelCatalog.FolderName, choice.FileName);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "x");
                return Task.FromResult((true, "downloaded"));
            }).ConfigureAwait(false);
            var saved = SpeechEngines.Of(SettingsStore.Load(runtime.SettingsPath).SpeechEngine) == SpeechEngines.Whisper;
            var inUse = voice.WantsModel && voice.PreferModel && voice.Active.Id == "model:whisper-small";
            var readyWords = Status(voice).Detail == SpeechMessages.Ready && SmallHere(voice); // V4
            // design 50, C5: only a computer with a discrete card and acceleration on starts with the library that can also use the card
            var mayCome = GpuMayCome(true, "NVIDIA GeForce RTX 4060 Laptop GPU; Intel(R) UHD Graphics") && !GpuMayCome(false, "NVIDIA GeForce RTX 4060 Laptop GPU")
                          && !GpuMayCome(true, "Intel(R) UHD Graphics") && !GpuMayCome(true, "unknown");
            // R2, R5: a model beside the program is here without a download, and nothing is offered but what comes after it
            var beside = Path.Combine(_appDir, "models", SpeechModelCatalog.FolderName, SpeechModelCatalog.Small.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(beside)!);
            File.WriteAllText(beside, "x");
            var second = CogniCustosRuntime.Create(Path.Combine(root, "home2"));
            var secondVoice = For(second);
            var besideCounts = SmallHere(secondVoice) && Status(secondVoice).Detail != SpeechMessages.NotDownloaded
                               && Offer(second, secondVoice)?.Key != "speech:" + SpeechModelCatalog.Small.Id;
            var ok = mayCome && besideCounts && offers.All(o => o) && windowsFirst && !refused.Ok && installed.Ok && downloads == 1 && saved && inUse && notDownloaded && readyWords;
            return (ok, $"offers {string.Join("", offers.Select(o => o ? "y" : "n"))}; Windows first {windowsFirst}, says not downloaded (V1) {notDownloaded}; "
                        + $"unknown id refused {!refused.Ok}, downloads {downloads}; after the download whisper saved {saved}, used at once {inUse}, says ready (V4) {readyWords}; card later {mayCome}; one beside the program counts {besideCounts}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(SpeechModelCatalog.PathVariable, variable);
            _appDir = appDir;
            try { Directory.Delete(root, true); } catch (Exception) { }
        }
    }

    /// <summary>The language from the settings, the interface language, and the words for the prompt.</summary>
    public static SpeechOptions Options(CogniCustosRuntime runtime, IReadOnlyList<string> terms) =>
        new(SpeechLanguages.Of(SettingsStore.Load(runtime.SettingsPath).SpeechLanguage), CogniCustos.Ui.Localization.Localizer.Current, terms);

    /// <summary>Design 60, R2 and R5: Whisper small is in the data folder's models\speech, beside the program, or in COGNI_ASR_MODEL.</summary>
    public static bool SmallHere(VoiceInput voice) => voice.Model is WhisperSpeechRecognizer { ModelPath: not null };

    /// <summary>
    /// R19: what the settings row says: V4 while Whisper answers, T9 when it fell back, T10 when Windows was chosen; design 60:
    /// V1 while Whisper small is not downloaded, whatever was chosen.
    /// </summary>
    public static SpeechInfo Status(VoiceInput voice)
    {
        var active = voice.Active;
        if (voice.PreferModel) return new SpeechInfo(active.IsAvailable, active.Id, active.Detail);
        var detail = voice.Model is WhisperSpeechRecognizer { ModelPath: null } whisper ? whisper.Detail
            : voice.WantsModel ? voice.FallbackReason ?? active.Detail : SpeechMessages.WindowsChosen;
        // the Windows engine's own problem (no recogniser for the language) still comes after the reason
        if (!active.IsAvailable) detail += " " + active.Detail;
        return new SpeechInfo(active.IsAvailable, active.Id, detail);
    }

    /// <summary>R19: the engine chosen in Settings, saved and used at once.</summary>
    public static string? Choose(CogniCustosRuntime runtime, bool model)
    {
        var settings = SettingsStore.Load(runtime.SettingsPath);
        SettingsStore.Save(runtime.SettingsPath, settings with { SpeechEngine = model ? SpeechEngines.Whisper : SpeechEngines.Windows });
        var voice = For(runtime);
        // design 50, C5: chosen again after it could not load: the next press tries again instead of staying with Windows
        if (model && voice.Model is WhisperSpeechRecognizer whisper) whisper.Reload();
        voice.UseModel(model);
        return null;
    }

    /// <summary>The speech language dropdown: saved, and the next dictation uses it.</summary>
    public static void SetLanguage(CogniCustosRuntime runtime, string language)
    {
        var settings = SettingsStore.Load(runtime.SettingsPath);
        SettingsStore.Save(runtime.SettingsPath, settings with { SpeechLanguage = SpeechLanguages.Of(language) });
        For(runtime).Configure(Options(runtime, []));
    }
}
