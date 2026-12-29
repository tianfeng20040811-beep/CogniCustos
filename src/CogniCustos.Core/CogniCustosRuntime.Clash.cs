using System.Globalization;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 31 part A, R12 (ruling 2 in section 11): the one line a reply carries about what its cards overlap. It is worked out once,
/// where every turn ends, from the reads of To confirm before and after the turn (22a S6-1), so each way of staging or changing a card
/// (the frame's T4–T6, a picture's items, the planner's tool) gets it the same way. The model never sees the overlap in its turn.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>How many turns <see cref="Remember"/> has kept: a turn kept for the model gets the line after its answer.</summary>
    private int _remembered;

    /// <summary>
    /// Design 22, R19: a button pressed under an answer. No model is asked. A button of a frame that is gone answers the expired sentence.
    /// A press that stages or changes a card carries the line too (design 31, R12).
    /// </summary>
    public Task<ChatReply> ChatChoiceAsync(string actionId, string label, CancellationToken ct = default, ChatTurn? turn = null) =>
        KeptAsync(label, null, () => WithClashesAsync(async () =>
        {
            using var entered = ChatTurn.Enter(turn);
            return await ChatChoiceTurnAsync(actionId, label, ct).ConfigureAwait(false);
        }, _frame?.Language ?? AnswerLanguage.Of(label), ct), ct);

    /// <summary>A turn that does not pass <see cref="ChatReplyAsync(string, ChatTurn?, CancellationToken)"/> (a picture, a button), read the same way.</summary>
    private async Task<ChatReply> WithClashesAsync(Func<Task<ChatReply>> turn, string? language, CancellationToken ct)
    {
        _turnNo++;
        _atOnce.Clear();
        var before = WaitingNow();
        var remembered = _remembered;
        var reply = await turn().ConfigureAwait(false);
        var after = WaitingNow();
        NoteMade(before, after);   // W19
        reply = WithCards(reply, before, after); // [C12] design 22, 4.1: the cards this turn put under To confirm
        using var answerIn = PromptLanguage.AnswerIn(language);
        return await ClashLineAsync(before, after, ct).ConfigureAwait(false) is { } line ? WithClashLine(reply, line, remembered) : reply;
    }

    /// <summary>To confirm as 22a S6-1 reads it: each waiting proposal's id and its contents.</summary>
    private Dictionary<string, string> WaitingNow() =>
        Gate.Pending().ToDictionary(p => p.Id, p => p.Title + "\n" + string.Join("\n", p.Changes.Select(c => c.Target + " " + c.Payload)), StringComparer.Ordinal);

    /// <summary>The cards this turn staged or changed (new in To confirm, or there with other contents), each checked against the rest.</summary>
    private async Task<string?> ClashLineAsync(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after, CancellationToken ct)
    {
        // the study-plan draft has its own banner and its own ConflictWith (design 31, R1)
        var plan = PendingStudyPlan()?.Id;
        var touched = after.Where(w => w.Key != plan && (!before.TryGetValue(w.Key, out var was) || was != w.Value))
            .Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
        if (touched.Count == 0) return null;
        var all = CalendarWaiting.Items(Gate.Pending().Where(p => p.Id != plan), DateOnly.MinValue, DateOnly.MaxValue);
        var mine = all.Where(w => touched.Contains(w.ProposalId)).ToList();
        if (ScheduleClash.Days(mine) is not { } days) return null;
        // R9: the tasks once, the calendar once for those days
        var tasks = await Tasks.ListAsync(ct).ConfigureAwait(false);
        var blocks = await Schedule.ListRangeAsync(days.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            days.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
        var hits = ScheduleClash.ForWaiting(mine, all, tasks, blocks);
        return ScheduleClash.ReplyLine(mine.Select(w => hits.TryGetValue(w.ProposalId, out var h) ? h : (IReadOnlyList<ClashHit>)[]).ToList());
    }

    /// <summary>The answer of the latest turn kept for the model, as the next turn reads it (the self-test of R12's memory part).</summary>
    public string LastRememberedAnswerForTests()
    {
        lock (_turns) return _turns.Count == 0 ? string.Empty : _turns[^1].Answer;
    }

    /// <summary>
    /// The line goes with the reply, and after the answer in the conversation memory when this turn was kept there, so the next turn
    /// knows it was said ("那改到四点"); it is not worked out again later.
    /// </summary>
    private ChatReply WithClashLine(ChatReply reply, string line, int rememberedBefore)
    {
        NoteClash(line);   // design 32, R12
        lock (_turns)
            if (_remembered > rememberedBefore && _turns.Count > 0)
                _turns[^1] = _turns[^1] with { Answer = _turns[^1].Answer + "\n" + line };
        return reply with { ClashLine = line };
    }
}
