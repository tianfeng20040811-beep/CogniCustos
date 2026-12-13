namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 29: the demo's speech row, its chosen engine and language.</summary>
public sealed partial class DemoShellDataSource
{
    private string _demoSpeechKey = "speech-model";
    private string _demoSpeechLanguage = "auto";

    /// <summary>For the tests: the demo's local model fell back to Windows (T8).</summary>
    public bool DemoSpeechFallback { get; set; }

    public string SpeechLanguage() => _demoSpeechLanguage;

    public void SetSpeechLanguage(string language) => _demoSpeechLanguage = language;

    private ModelRoleRow DemoSpeechRow()
    {
        var zh = Localization.Localizer.Current.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var model = _demoSpeechKey == "speech-model";
        var detail = !model
            ? (zh ? "按你的选择，用的是 Windows 语音识别。" : "Windows speech recognition is used, as you chose.")
            : DemoSpeechFallback
                ? (zh ? "没有找到语音模型文件 models/speech/ggml-small-q5_1.bin，现在用的是 Windows 语音识别。"
                    : "The speech model file models/speech/ggml-small-q5_1.bin was not found, so Windows speech recognition is used.")
                : (zh ? "Whisper small，内置，在处理器上运行，不联网。" : "Whisper small, built-in, running on the processor, offline.");
        var engine = model && !DemoSpeechFallback ? "whisper" : "windows";
        return new ModelRoleRow("speech", _demoSpeechKey, engine, string.Empty, "ready", "speech", DateTime.Now, detail,
            [new ModelChoice("speech-model", "whisper", string.Empty, true, null), new ModelChoice("windows", "windows", string.Empty, true, null)],
            [], model && DemoSpeechFallback ? "windows" : null, false, true,
            model ? new ModelInstallOffer("speech:whisper-turbo", "Whisper large-v3-turbo", 0.57, "huggingface.co", "file") : null, null);
    }
}
