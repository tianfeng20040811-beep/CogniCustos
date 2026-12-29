namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 29: the demo's speech row, its chosen engine and language.</summary>
public sealed partial class DemoShellDataSource
{
    private string _demoSpeechKey = "speech-model";
    private string _demoSpeechLanguage = "auto";

    /// <summary>For the tests: the demo's local model is here but does not load, so Windows answers (T9).</summary>
    public bool DemoSpeechFallback { get; set; }

    /// <summary>For the tests: Whisper small is not downloaded (design 60).</summary>
    public bool DemoSpeechModelMissing { get; set; }

    public bool SpeechModelHere() => !DemoSpeechModelMissing;

    public string SpeechLanguage() => _demoSpeechLanguage;

    public void SetSpeechLanguage(string language) => _demoSpeechLanguage = language;

    private ModelRoleRow DemoSpeechRow()
    {
        var zh = Localization.Localizer.Current.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        // design 60, R2: without Whisper small Windows is the choice, the local model is greyed and small is offered (V1, V2)
        var here = !DemoSpeechModelMissing;
        var model = here && _demoSpeechKey == "speech-model";
        var detail = !here
            ? (zh ? "现在用的是 Windows 语音识别。想认得更准，下载本机语音模型，中文英文都认。"
                : "Windows speech recognition is in use. For better accuracy, download the local speech model; it handles Chinese and English.")
            : !model
                ? (zh ? "按你的选择，用的是 Windows 语音识别。" : "Windows speech recognition is used, as you chose.")
                : DemoSpeechFallback
                    ? (zh ? "语音模型加载不了（演示），现在用的是 Windows 语音识别。"
                        : "The speech model could not be loaded (demo), so Windows speech recognition is used.")
                    : (zh ? "Whisper small，在处理器上运行，不联网。" : "Whisper small, running on the processor, offline.");
        var engine = model && !DemoSpeechFallback ? "whisper" : "windows";
        // R1: small while it is missing; the demo computer has a discrete GPU in use, so turbo while the local model is chosen
        var offer = !here ? new ModelInstallOffer("speech:whisper-small", "Whisper small", 0.19, "huggingface.co", "file")
            : model ? new ModelInstallOffer("speech:whisper-turbo", "Whisper large-v3-turbo", 0.57, "huggingface.co", "file")
            : null;
        return new ModelRoleRow("speech", model ? "speech-model" : "windows", engine, string.Empty, "ready", "speech", DateTime.Now, detail,
            [new ModelChoice("speech-model", "whisper", string.Empty, here, here ? null : "not-installed"), new ModelChoice("windows", "windows", string.Empty, true, null)],
            [], model && DemoSpeechFallback ? "windows" : null, false, true, offer, null);
    }
}
