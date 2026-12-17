using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>A picture in the chat through the bridge (design 07, 6.4): the status asked fresh, reading, then the turn.</summary>
public sealed partial class RuntimeShellDataSource
{
    public Task<ImageInputInfo> ImageInputStatusAsync() => Task.Run(() =>
    {
        var reasoning = _rt.Models.Resolve(ModelRole.Reasoning);
        var cloud = reasoning is ICloudModelProvider || reasoning is FallbackModelProvider { CloudFirst: true };
        // design 22a, G7.1: the text reader that ships with the program reads pictures without Ollama; before, the window
        // refused the picture ("Ollama 没在运行") on a computer without Ollama, so the built-in reader was never reached
        if (_rt.Ocr?.Probe() == VisionAvailability.Ready)
            return new ImageInputInfo(ImageInputState.Ready, _rt.Ocr.ActiveModel, _rt.LocalModels.OllamaBaseUrl, cloud);
        var state = _rt.ProbeVision();
        if (state is null) return ImageInputInfo.Unsupported;
        return new ImageInputInfo(state switch
        {
            VisionAvailability.Ready => ImageInputState.Ready,
            VisionAvailability.NotRunning => ImageInputState.NotRunning,
            VisionAvailability.NotLocal => ImageInputState.NotLocal,
            _ => ImageInputState.NotInstalled,
        }, _rt.Vision?.ActiveModel ?? string.Empty, _rt.LocalModels.OllamaBaseUrl, cloud);
    });

    public async Task<AssistantReply?> AskWithImageAsync(string instruction, byte[] png, IProgress<ImageAskProgress>? progress = null,
        CancellationToken ct = default)
    {
        progress?.Report(new ImageAskProgress(ImageAskStage.Reading));
        var reading = await _rt.ReadImageAsync(png, ct).ConfigureAwait(false);
        if (reading.Ok) progress?.Report(new ImageAskProgress(ImageAskStage.Read, reading.Text, reading.Truncated));
        var reply = await _rt.ChatReplyWithImageAsync(instruction, reading, CancellationToken.None).ConfigureAwait(false);
        return new AssistantReply(reply.Answer.Trim(), reply.Notes) { ClashLine = reply.ClashLine, Cards = reply.Cards, ChoiceIds = ChoiceIdsOf(reply), PendingReference = reply.ImageProposalId, Choices = reply.Choices, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy };
    }
}
