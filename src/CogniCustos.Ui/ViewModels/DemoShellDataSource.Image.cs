using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Pictures in the demo (design 07, 6.4): a settable state, a made-up notice read at once, no file written.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>What the status check answers (tests set it).</summary>
    public ImageInputState DemoImageState { get; set; } = ImageInputState.Ready;

    /// <summary>The answering model is a cloud one (tests set it).</summary>
    public bool DemoImageCloud { get; set; }

    /// <summary>Whether the last picture sent came from the clipboard (tests read it).</summary>
    public bool DemoImagePasted { get; private set; }

    /// <summary>Holds the reading until the test lets it go (to try 「取消识别」).</summary>
    public TaskCompletionSource? DemoImageGate { get; set; }

    public Task<ImageInputInfo> ImageInputStatusAsync() =>
        Task.FromResult(new ImageInputInfo(DemoImageState, "qwen3-vl:2b-instruct", "http://127.0.0.1:11434", DemoImageCloud));

    public Task<AssistantReply?> AskWithImageAsync(string instruction, byte[] png, IProgress<ImageAskProgress>? progress = null,
        CancellationToken ct = default, string? pictureName = null, bool pasted = false)
    {
        DemoImagePasted = pasted;
        return KeptAsync(instruction, pictureName ?? "picture.png", () => AnswerImageAsync(instruction, progress, ct));
    }

    private async Task<AssistantReply?> AnswerImageAsync(string instruction, IProgress<ImageAskProgress>? progress, CancellationToken ct)
    {
        progress?.Report(new ImageAskProgress(ImageAskStage.Reading));
        if (DemoImageGate is { } gate)
        {
            try { await gate.Task.WaitAsync(ct).ConfigureAwait(true); }
            catch (OperationCanceledException) { return new AssistantReply(Localizer.Get("Demo.Image.Cancelled"), []); }
        }

        var text = Localizer.Get("Demo.Image.Text");
        progress?.Report(new ImageAskProgress(ImageAskStage.Read, text));
        if (instruction.Length == 0)
        {
            // [C12] the entry of the last picture was decided: this picture puts a new one there, under its own id, so the card
            // under the earlier answer keeps saying what became of its own
            if (_demoDecided.Contains(_imageRef))
            {
                _imageRef = $"demo-image-{++_imageCount}";
                DemoImageEdited = false;
            }

            DemoImageStaged = true;
        }

        // [C12] design 22, 4.1: the sample answer that carries a card (the entry the picture put under To confirm)
        return new AssistantReply(Localizer.Get("Demo.Image.Answer"), [])
        {
            PendingReference = instruction.Length == 0 ? _imageRef : null,
            Cards = instruction.Length == 0 ? [_imageRef] : null,
        };
    }

    /// <summary>A picture sent with no words staged the demo's entry from a picture (design 07, F12).</summary>
    public bool DemoImageStaged { get; set; }

    /// <summary>[C12] The id of the picture's entry now under To confirm ("demo-image", then "demo-image-2", …).</summary>
    private string _imageRef = "demo-image";

    private int _imageCount = 1;

    private bool IsImageRef(string? reference) => reference is not null && reference == _imageRef;

    /// <summary>Set by the demo's edit form: the date or time of the picture's entry changed (R21).</summary>
    public bool DemoImageEdited { get; set; }

    /// <summary>The demo's pending entry from a picture: "下周四 14:00-16:00", counted from today, with no end written.</summary>
    private CardItem? ImageRow()
    {
        if (!DemoImageStaged || _demoDecided.Contains(_imageRef)) return null; // [C12] a decided entry leaves To confirm
        var draft = ImageDraft();
        var day = (draft.Date ?? ImageDay()).Date;
        var span = WhenText.Range(CalendarItemView.ReadClock(draft.Start), CalendarItemView.ReadClock(draft.End), draft.Start.Length == 0 && draft.End.Length == 0);
        return new CardItem(draft.Title, string.Empty, tag: Localizer.Get("Inbox.Tag.Image"))
        {
            Ref = _imageRef,
            Heading = draft.Title,
            EventTime = span.Length > 0 ? $"{WhenText.Date(day)} {span}" : WhenText.Date(day),
            Place = draft.Place.Length == 0 ? null : draft.Place,
            Origin = new CardOrigin(Localizer.Get("Demo.Image.Words"), "today", DateTime.Today, day, draft.Start, false, false, true, false, DemoImageEdited),
        };
    }

    /// <summary>The picture's day: next week's Thursday ("下周四"), counted from today.</summary>
    private static DateTime ImageDay() => DateTime.Today.AddDays(((int)DayOfWeek.Thursday - (int)DateTime.Today.DayOfWeek + 7) % 7 + 7);

    /// <summary>[C12] What the picture's entry would write: as read (14:00–15:00, DK A), or as the edit form left it.</summary>
    private PendingDraft ImageDraft() => _demoEdits.TryGetValue(_imageRef, out var edit) ? edit
        : new PendingDraft(Localizer.Get("Demo.Image.CardTitle"), ImageDay(), "14:00", "15:00", "DK A", null, HasEvent: true, HasTask: false);

    /// <summary>[C12] Design 40, 3-3: a sample card asked by its id: still under To confirm, confirmed, ignored, or not there.</summary>
    public ChatCardState ChatCardStateOf(string reference) =>
        PendingCard().Items.Any(i => i.Ref == reference) ? ChatCardState.Waiting
        : _demoConfirmed.Contains(reference) ? ChatCardState.Written
        : _demoGroups.Any(g => g.Reference == reference && g.UndoneAt is not null) ? ChatCardState.Undone // design 48, 4-3
        : _demoDecided.Contains(reference) ? ChatCardState.Ignored
        : ChatCardState.Gone;
}
