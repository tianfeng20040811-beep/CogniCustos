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
        if (instruction.Length == 0) DemoImageStaged = true;
        return new AssistantReply(Localizer.Get("Demo.Image.Answer"), []) { PendingReference = instruction.Length == 0 ? "demo-image" : null };
    }

    /// <summary>A picture sent with no words staged the demo's entry from a picture (design 07, F12).</summary>
    public bool DemoImageStaged { get; set; }

    /// <summary>Set by the demo's edit form: the date or time of the picture's entry changed (R21).</summary>
    public bool DemoImageEdited { get; set; }

    /// <summary>The demo's pending entry from a picture: "下周四 14:00-16:00", counted from today, with no end written.</summary>
    private CardItem? ImageRow()
    {
        if (!DemoImageStaged) return null;
        var day = DateTime.Today.AddDays(((int)DayOfWeek.Thursday - (int)DateTime.Today.DayOfWeek + 7) % 7 + 7);
        return new CardItem(Localizer.Get("Demo.Image.CardTitle"), string.Empty, tag: Localizer.Get("Inbox.Tag.Image"))
        {
            Ref = "demo-image",
            Heading = Localizer.Get("Demo.Image.CardTitle"),
            EventTime = day.ToString("MM/dd", System.Globalization.CultureInfo.InvariantCulture) + " 14:00–15:00",
            Place = "DK A",
            Origin = new CardOrigin(Localizer.Get("Demo.Image.Words"), "today", DateTime.Today, day, "14:00", false, false, true, false, DemoImageEdited),
        };
    }
}
