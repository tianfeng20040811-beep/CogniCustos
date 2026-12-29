using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// Design 48, 4-9, R3: a picture's 「明天」 whose message has no day of its own is asked about once, before anything goes under To confirm:
/// which day was the message sent. The program reads the answer, a button or typed; no model does.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What is known about the days of the last picture's messages: pasted or not, and the days the student gave. In memory, as <see cref="_lastImage"/> is.</summary>
    private PictureDays _lastDays = new();

    /// <summary>
    /// The question for the first of the chosen items whose message day is not known (null when every day is): T150, or T152 where the
    /// row's own date and weekday disagree. The chosen items wait in the frame, and the answer takes them on.
    /// </summary>
    private ChatReply? AskSentDay(OpenFrame f, IReadOnlyList<ImageEventCandidate> chosen, bool pastLeftOut, string? lead = null)
    {
        if (chosen.FirstOrDefault(c => c.Sent is not null)?.Sent is not { } ask) return null;
        f.Waiting = "sent";
        (f.SentPicks, f.SentPastLeftOut, f.LastUsed) = (chosen.Select(c => f.Candidates.IndexOf(c)).Where(i => i >= 0).Distinct().ToList(), pastLeftOut, FrameClock());
        var words = chosen.Where(c => c.Sent?.Key == ask.Key).Select(c => c.Words).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var question = ask.RowClashes ? FrameMessages.T152(ask.Row) : FrameMessages.T150(words);
        return FrameReply(lead is null ? question : lead + "\n" + question,
            [.. ask.Days.Distinct().Select(d => SentAction(f, d)), new ChatAction(FrameMessages.OtherDay(), Act(f, "sent:other")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
    }

    private ChatAction SentAction(OpenFrame f, DateTime day) =>
        new(FrameMessages.SentOn(day, FrameClock().Date), Act(f, "sent:" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

    /// <summary>「选日期」: the days before the two offered, a button each; an earlier one is typed (T153).</summary>
    private ChatReply OtherSentDays(OpenFrame f)
    {
        var today = FrameClock().Date;
        var offered = Asked(f)?.Sent?.Days ?? [];
        var days = Enumerable.Range(0, 9).Select(n => today.AddDays(-n)).Where(d => !offered.Contains(d)).Take(5);
        return FrameReply(FrameMessages.T153(today.AddDays(-13)), [.. days.Select(d => SentAction(f, d)), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
    }

    /// <summary>The item the open question is about.</summary>
    private static ImageEventCandidate? Asked(OpenFrame f) =>
        f.SentPicks.Where(i => i < f.Candidates.Count).Select(i => f.Candidates[i]).FirstOrDefault(c => c.Sent is not null);

    /// <summary>The pressed button of T150 to T153, or null for another one.</summary>
    private async Task<ChatReply?> SentChoiceAsync(OpenFrame f, string what, CancellationToken ct)
    {
        if (!what.StartsWith("sent:", StringComparison.Ordinal)) return null;
        if (f.Waiting != "sent" || Asked(f) is null) return FrameReply(FrameMessages.Expired());
        if (what == "sent:other") return OtherSentDays(f);
        return DateTime.TryParseExact(what[5..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? await SentDayAsync(f, day, ct).ConfigureAwait(false) : FrameReply(FrameMessages.Expired());
    }

    /// <summary>
    /// The typed answer ("昨天", "周二发的", "12月18日", "three days ago"). A day still to come cannot be when it was sent: with one item it is that
    /// item's own day, as the student says it. Null: the words are about something else, and the question stays open.
    /// </summary>
    private async Task<ChatReply?> AnswerSentDayAsync(string message, CancellationToken ct)
    {
        if (CurrentFrame is not { Waiting: "sent" } f || Asked(f) is not { } item) return null;
        var today = FrameClock().Date;
        var words = message.Trim();
        if (Declines(words)) return CallOff(f);
        (f.LastUsed, f.Idle) = (FrameClock(), 0);
        if (MessageDays.DayAnswer(words, today) is not { } said)
        {
            // "不记得了", "不知道": the same question, with what to press; anything longer, a question or a request, is not its answer
            var about = AQuestion.IsMatch(words) || words.Length > 16 || IsChangeRequest(words) || ImageEvents.TimeOf(words) is not null;
            return about ? null : AskSentDay(f, Picked(f), f.SentPastLeftOut, FrameMessages.T154());
        }

        if (said.Day <= today) return await SentDayAsync(f, said.Day, ct).ConfigureAwait(false);
        if (f.SentPicks.Count > 1) return AskSentDay(f, Picked(f), f.SentPastLeftOut, FrameMessages.T155(said.Day));
        var at = f.Candidates.IndexOf(item);
        f.Candidates[at] = OnSaidDay(item, said.Day, said.Words);
        return await StageCandidatesAsync(f, [f.Candidates[at]], false, ct).ConfigureAwait(false);
    }

    private static List<ImageEventCandidate> Picked(OpenFrame f) => f.SentPicks.Where(i => i < f.Candidates.Count).Select(i => f.Candidates[i]).ToList();

    /// <summary>The item on the day the student gave for it: the picture's own word no longer decides.</summary>
    private static ImageEventCandidate OnSaidDay(ImageEventCandidate c, DateTime day, string words) =>
        c with { Date = day.Date, Words = words, Basis = "said", Sent = null, YearAssumed = false, SlashAmbiguous = false };

    /// <summary>
    /// The day is given: every item of that message is counted from it, and those of other messages it settles too (「昨天 14:30」 says when the
    /// screenshot was taken). What was chosen then goes on as any item does; of several, those that have passed stay out.
    /// </summary>
    private async Task<ChatReply> SentDayAsync(OpenFrame f, DateTime day, CancellationToken ct)
    {
        if (Asked(f)?.Sent is not { } ask) return FrameReply(FrameMessages.Expired());
        var today = FrameClock().Date;
        var ofFile = Picked(f).Any(c => FileSourceOf(c) is not null);
        IReadOnlyList<ImageEventCandidate> again = [];
        if (!ofFile && _lastImage is { } image)
        {
            _lastDays = _lastDays with { Told = new Dictionary<int, SentDay>(_lastDays.Told ?? new Dictionary<int, SentDay>()) { [ask.Key] = new(day.Date, ask.Row) } };
            var scan = ImageEvents.Find(image.Text, today, "image", _lastDays);
            again = [.. scan.All, .. scan.Undated, .. scan.Past is { } gone ? [gone] : Array.Empty<ImageEventCandidate>()];
        }

        for (var i = 0; i < f.Candidates.Count; i++)
        {
            var c = f.Candidates[i];
            if (c.Sent is null) continue;
            if (c.Sent.Key == ask.Key) f.Candidates[i] = MessageDays.From(c, day);
            else if (again.FirstOrDefault(x => x.Sent is null && x.SourceLine == c.SourceLine && x.Words == c.Words && x.Start == c.Start) is { } known)
                f.Candidates[i] = c with { Date = known.Date, Basis = known.Basis, Anchor = known.Anchor, Sent = null };
        }

        var chosen = Picked(f);
        var leftOut = f.SentPastLeftOut;
        if (chosen.Count > 1 && chosen.All(c => c.Sent is null))
        {
            var ahead = chosen.Where(c => c.Date >= today).ToList();
            // none is left: said, with the items still there to press
            if (ahead.Count == 0) return Listing(f, FrameMessages.T156(chosen.Count));
            (leftOut, chosen) = (leftOut || ahead.Count < chosen.Count, ahead);
        }

        return await StageCandidatesAsync(f, chosen, leftOut, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The items about to go under To confirm outside the picture turn's own frame (a follow-up, the listing of the turn before): when a message's day
    /// is still to be asked, a frame asks it first. Null when none is.
    /// </summary>
    private async Task<ChatReply?> AskSentFirstAsync(IReadOnlyList<ImageEventCandidate> items, IReadOnlyList<ImageEventCandidate> all, string typed, CancellationToken ct)
    {
        if (items.All(c => c.Sent is null)) return null;
        var open = NewFrame("image", typed, PromptLanguage.AnswerCode == "en" ? "en" : "zh");
        open.Candidates.AddRange(all.Take(9));
        foreach (var item in items) if (!open.Candidates.Contains(item)) open.Candidates.Add(item);
        return LeadNote(typed, await StageCandidatesAsync(open, items, false, ct).ConfigureAwait(false));
    }
}
