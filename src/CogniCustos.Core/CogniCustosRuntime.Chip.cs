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
    /// <param name="Asked">Put under a question about a day (22a Q1): the title is the thing it asked about or none, never the question's own words.</param>
    private sealed record PendingChip(int N, string Message, string DateText, string TimeText, string Title, bool Asked = false);

    private PendingChip? _chip;
    private int _chipSeq;

    /// <summary>The title the last frame of this turn read (checked against the sentence), for the chip; empty when none.</summary>
    private string _frameTitle = string.Empty;

    /// <summary>Pressed while a question's chip is being turned into a card: 22a L2 takes no title from the sentence (Fable 12-19 11:17).</summary>
    private bool _chipAsked;

    private ChatReply WithChip(string message, ChatReply reply, bool asked = false)
    {
        var now = FrameClock();
        var dates = ImageEvents.DatesIn(message, now.Date).GroupBy(d => d.Date.Date).ToList();
        if (dates.Count != 1) return reply;
        var said = dates[0].First();
        if (ImageEvents.TimeOf(message) is not { } t || t.Text.Length == 0 || t.AmPmUnclear) return reply;
        if (ImageEvents.TimeOf(message.Replace(t.Text, " ")) is not null) return reply; // two clock times: none is taken
        if (!TimeSpan.TryParseExact(t.Start, "hh\\:mm", CultureInfo.InvariantCulture, out var start)) return reply;
        if (said.Date.Date + start <= now) return reply; // only a future date and time
        var chip = new PendingChip(++_chipSeq, message, said.Text, t.Text, _frameTitle, asked);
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
        // a question's thing comes from the program's own short list, and "那后天下午三点呢" carries the one asked before, which it does not say
        if (chip.Asked && chip.Title.Length > 0) frame = frame with { TitleText = chip.Title };
        _chipAsked = chip.Asked;
        ChatReply reply;
        try { reply = LeadNote(chip.Message, await TypedFlowAsync(frame, chip.Message, ct).ConfigureAwait(false)); }
        finally { _chipAsked = false; }
        return Program(chip.Message, reply, "chip");
    }
}
