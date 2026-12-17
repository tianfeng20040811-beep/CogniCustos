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

    public static VoiceInput For(CogniCustosRuntime runtime) => Voices.GetValue(runtime, Build);

    private static VoiceInput Build(CogniCustosRuntime runtime)
    {
        var settings = SettingsStore.Load(runtime.SettingsPath);
        var modelsRoot = Path.GetDirectoryName(runtime.LocalModels.Installer.Folder);
        var whisper = new WhisperSpeechRecognizer(modelsRoot, AppContext.BaseDirectory, () => new MicrophoneCapture(), gpu: () => DiscreteGpu(runtime));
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

    /// <summary>"Vulkan1" with a discrete description → device 1; anything else → null.</summary>
    public static SpeechGpu? GpuOf((string Name, string Description)? device)
    {
        if (device is not { } d || !LlamaModelProvider.IsDiscrete(d.Description)) return null;
        var digits = new string(d.Name.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var index) ? new SpeechGpu(index, d.Description) : null;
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
        var small = SpeechModelCatalog.Locate(SpeechModelCatalog.Small, modelsRoot, AppContext.BaseDirectory, out _);
        if (small is null) return OfferOf(SpeechModelCatalog.Small);
        if (whisper.TurboPath is null) return OfferOf(SpeechModelCatalog.Turbo);
        return null;
    }

    private static RoleInstallOffer OfferOf(LocalModelChoice choice) =>
        new("speech:" + choice.Id, choice.Name, choice.SizeGb, new Uri(choice.Url).Host, "file");

    /// <summary>Design 29, R22: the chosen speech model into &lt;models&gt;\speech\ (size and SHA-256 checked by the installer).</summary>
    public static Task<(bool Ok, string Message)> InstallAsync(CogniCustosRuntime runtime, string choiceId, IProgress<double>? progress, CancellationToken ct)
    {
        var choice = choiceId == SpeechModelCatalog.Small.Id ? SpeechModelCatalog.Small
            : choiceId == SpeechModelCatalog.Turbo.Id ? SpeechModelCatalog.Turbo
            : null;
        if (choice is null)
            return Task.FromResult((false, PromptLanguage.L("这一项这一版不能安装。", "This cannot be installed in this version.")));
        var modelsRoot = Path.GetDirectoryName(runtime.LocalModels.Installer.Folder) ?? runtime.Root;
        return new BuiltInModelInstaller(modelsRoot, choice, folderName: SpeechModelCatalog.FolderName).InstallAsync(progress, ct);
    }

    /// <summary>The language from the settings, the interface language, and the words for the prompt.</summary>
    public static SpeechOptions Options(CogniCustosRuntime runtime, IReadOnlyList<string> terms) =>
        new(SpeechLanguages.Of(SettingsStore.Load(runtime.SettingsPath).SpeechLanguage), CogniCustos.Ui.Localization.Localizer.Current, terms);

    /// <summary>R19: what the settings row says: T5 while Whisper answers, T8 or T9 when it fell back, T10 when Windows was chosen.</summary>
    public static SpeechInfo Status(VoiceInput voice)
    {
        var active = voice.Active;
        if (voice.PreferModel) return new SpeechInfo(active.IsAvailable, active.Id, active.Detail);
        var detail = voice.WantsModel ? voice.FallbackReason ?? active.Detail : SpeechMessages.WindowsChosen;
        // the Windows engine's own problem (no recogniser for the language) still comes after the reason
        if (!active.IsAvailable) detail += " " + active.Detail;
        return new SpeechInfo(active.IsAvailable, active.Id, detail);
    }

    /// <summary>R19: the engine chosen in Settings, saved and used at once.</summary>
    public static string? Choose(CogniCustosRuntime runtime, bool model)
    {
        var settings = SettingsStore.Load(runtime.SettingsPath);
        SettingsStore.Save(runtime.SettingsPath, settings with { SpeechEngine = model ? SpeechEngines.Whisper : SpeechEngines.Windows });
        For(runtime).UseModel(model);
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
