using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>A picture in the chat through the bridge (design 07, 6.4): the status asked fresh, reading, then the turn.</summary>
public sealed partial class RuntimeShellDataSource
{
    public Task<ImageInputInfo> ImageInputStatusAsync() => Task.Run(() =>
    {
        var state = _rt.ProbeVision();
        if (state is null) return ImageInputInfo.Unsupported;
        var reasoning = _rt.Models.Resolve(ModelRole.Reasoning);
        var cloud = reasoning is ICloudModelProvider || reasoning is FallbackModelProvider { CloudFirst: true };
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
        return new AssistantReply(reply.Answer.Trim(), reply.Notes) { PendingReference = reply.ImageProposalId, Choices = reply.Choices, TranslateTo = reply.TranslateTo, AnsweredBy = reply.ServedBy };
    }
}
