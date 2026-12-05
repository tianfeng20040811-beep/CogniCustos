using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Pictures in the demo (design 07, 6.4): a settable state, a made-up notice read at once, no file written.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>What the status check answers (tests set it).</summary>
    public ImageInputState DemoImageState { get; set; } = ImageInputState.Ready;

    /// <summary>The answering model is a cloud one (tests set it).</summary>
    public bool DemoImageCloud { get; set; }

    /// <summary>Holds the reading until the test lets it go (to try 「取消识别」).</summary>
    public TaskCompletionSource? DemoImageGate { get; set; }

    public Task<ImageInputInfo> ImageInputStatusAsync() =>
        Task.FromResult(new ImageInputInfo(DemoImageState, "qwen3-vl:2b", "http://127.0.0.1:11434", DemoImageCloud));

    public async Task<AssistantReply?> AskWithImageAsync(string instruction, byte[] png, IProgress<ImageAskProgress>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(new ImageAskProgress(ImageAskStage.Reading));
        if (DemoImageGate is { } gate)
        {
            try { await gate.Task.WaitAsync(ct).ConfigureAwait(true); }
            catch (OperationCanceledException) { return new AssistantReply(Localizer.Get("Demo.Image.Cancelled"), []); }
        }

        var text = Localizer.Get("Demo.Image.Text");
        progress?.Report(new ImageAskProgress(ImageAskStage.Read, text));
        return new AssistantReply(Localizer.Get("Demo.Image.Answer"), []) { PendingReference = instruction.Length == 0 ? "demo-image" : null };
    }
}
