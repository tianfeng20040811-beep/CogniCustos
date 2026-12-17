using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// [C09] Design 22, R20, with design 40 (10.1-2): the fallback chip. A turn the frame sent through ask, chat, a failed frame or the light
/// mode of R26, that asked for no adding tool and staged nothing, while the whole sentence says exactly one future date and one clock
/// time with a clear morning or afternoon, gets a small chip under the answer: 「加进日历：12月18日 周五 19:00」 / "Add to calendar: Fri
/// 18 Dec, 19:00". It is an action button, so it is in the interface language (design 40, Q5). Pressing it (chip:N, R19) is R10: the
/// frame's checked title, or T3 when there is none. No keyword gate. The chip lasts until the next typed turn; pressed later it answers
/// the expired sentence.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private sealed record PendingChip(int N, string Message, string DateText, string TimeText, string Title);

    private PendingChip? _chip;
    private int _chipSeq;

    /// <summary>The title the last frame of this turn read (checked against the sentence), for the chip; empty when none.</summary>
    private string _frameTitle = string.Empty;

    private ChatReply WithChip(string message, ChatReply reply)
    {
        var now = FrameClock();
        var dates = ImageEvents.DatesIn(message, now.Date).GroupBy(d => d.Date.Date).ToList();
        if (dates.Count != 1) return reply;
        var said = dates[0].First();
        if (ImageEvents.TimeOf(message) is not { } t || t.Text.Length == 0 || t.AmPmUnclear) return reply;
        if (ImageEvents.TimeOf(message.Replace(t.Text, " ")) is not null) return reply; // two clock times: none is taken
        if (!TimeSpan.TryParseExact(t.Start, "hh\\:mm", CultureInfo.InvariantCulture, out var start)) return reply;
        if (said.Date.Date + start <= now) return reply; // only a future date and time
        var chip = new PendingChip(++_chipSeq, message, said.Text, t.Text, _frameTitle);
        _chip = chip;
        var label = PromptLanguage.L("加进日历：", "Add to calendar: ")
                    + AnswerDates.When(said.Date.Date, t.Start, null, false, now.Date, PromptLanguage.Code);
        return reply with { Chip = new ChatAction(label, $"chip:{chip.N}") };
    }

    /// <summary>R20 pressed: R10 with the sentence's date and time and the frame's checked title (T3 asks for one when there is none).</summary>
    private async Task<ChatReply> PressChipAsync(string actionId, CancellationToken ct)
    {
        if (_chip is not { } chip || actionId != $"chip:{chip.N}") return FrameReply(FrameMessages.Expired());
        _chip = null;
        _frame = null; // a new thing, as when the student types it
        var frame = IntentFrame.Check(new IntentFrameValue("add", "event", [], false, chip.DateText, chip.TimeText, chip.Title, string.Empty),
            chip.Message, 0);
        var reply = LeadNote(chip.Message, await TypedFlowAsync(frame, chip.Message, ct).ConfigureAwait(false));
        return Program(chip.Message, reply, "chip");
    }
}
