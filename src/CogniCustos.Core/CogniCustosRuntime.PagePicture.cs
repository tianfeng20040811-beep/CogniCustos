using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Picture pages of a file in close reading (12-16 Fable ruling, 待定_第二轮 lines 437, 438 and 447): the text reader that ships
/// with the program reads them, so a scanned handout no longer needs Ollama. The calendar's picture path
/// (<see cref="ReadImageAsync(byte[], CancellationToken)"/>) is not used for pages: it asks the vision model again whenever a
/// page has no date, and it would put the page in place of the student's last picture in the chat.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The built-in reader's text counts as the page's when it holds this many characters, white space not counted.</summary>
    public const int PageTextEnough = 20;

    /// <summary>
    /// Ready when the built-in text reader or the vision model in Ollama can read a page now; otherwise the vision model's state
    /// (null when neither is attached). The built-in reader is asked first: Ollama's probe may wait up to 2 seconds.
    /// </summary>
    public VisionAvailability? ProbePagePictures()
    {
        var ocr = Ocr?.Probe();
        if (ocr == VisionAvailability.Ready) return ocr;
        return Vision?.Probe() ?? ocr;
    }

    /// <summary>
    /// One picture page (or a box of one): the built-in reader first, and its text stands when it has
    /// <see cref="PageTextEnough"/> characters. Less than that, the vision model in Ollama is asked if it can read now; when
    /// both read something, the longer text is used. Pictures go one at a time with the chat's (the same queue); the chat's
    /// last picture is left as it is.
    /// </summary>
    public async Task<ImageReading> ReadPagePictureAsync(byte[] png, CancellationToken ct = default)
    {
        await _oneImage.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ImageReading? first = null;
            if (Ocr is { } ocr && ocr.Probe() == VisionAvailability.Ready)
            {
                first = await ReadWithAsync(ocr, png, ImageText.OcrTimeout, ct).ConfigureAwait(false);
                if (first.Outcome == ImageReadOutcome.Cancelled || first.Ok && Letters(first.Text) >= PageTextEnough) return first;
            }

            // ReadWithAsync probes once: the vision model is asked only when it can read now
            var second = await ReadWithAsync(Vision, png, ImageText.ReadTimeout, ct).ConfigureAwait(false);
            if (second.Outcome == ImageReadOutcome.Unavailable) return first ?? second;
            if (second.Outcome == ImageReadOutcome.Cancelled || first is not { Ok: true }) return second;
            if (!second.Ok) return first;
            return Letters(second.Text) > Letters(first.Text) ? second : first;
        }
        finally
        {
            _oneImage.Release();
        }
    }

    private static int Letters(string text) => text.Count(c => !char.IsWhiteSpace(c));
}
