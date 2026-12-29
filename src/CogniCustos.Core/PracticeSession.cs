using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// Design 47, 3-1 R11: one round being answered. Questions are made one ahead, so a model that needs its time works while the student
/// answers the one before. Every answer is kept at once.
/// </summary>
public sealed class PracticeSession : IDisposable
{
    private readonly PracticeStore _store;
    private readonly string _path, _sha256, _title;
    private readonly PracticePlan _plan;
    private readonly IConstrainedModelProvider? _model;
    private readonly Random _random;
    private readonly TimeSpan _limit;
    private readonly Action<string>? _log;
    private readonly bool _afterReading;
    private readonly CancellationTokenSource _ended = new();
    private readonly Task<PracticeQuestion>?[] _made;
    private readonly PracticeItem?[] _answered;
    private long? _round;

    /// <param name="model">Writes the multiple-choice questions; null: every question is fill-in.</param>
    /// <param name="limit">How long the model may take over one question; after that it is fill-in.</param>
    /// <param name="afterReading">Right after an explanation (3-2, R5): kept with the page, not counted as a round.</param>
    public PracticeSession(PracticeStore store, string path, string sha256, string title, PracticePlan plan, IConstrainedModelProvider? model, Random random,
        TimeSpan limit, Action<string>? log = null, bool afterReading = false)
    {
        (_store, _path, _sha256, _title, _plan, _model, _random, _limit, _log) = (store, path, sha256, title, plan, model, random, limit, log);
        _afterReading = afterReading;
        _made = new Task<PracticeQuestion>?[plan.Slots.Count];
        _answered = new PracticeItem?[plan.Slots.Count];
    }

    public int Count => _plan.Slots.Count;

    /// <summary>R4: chosen pages this round has nothing from.</summary>
    public IReadOnlyList<int> ThinPages => _plan.ThinPages;

    public async Task<PracticeQuestion> QuestionAsync(int index, CancellationToken ct = default)
    {
        var question = await Make(index).WaitAsync(ct).ConfigureAwait(false);
        if (index + 1 < Count) _ = Make(index + 1);
        return question;
    }

    private Task<PracticeQuestion> Make(int index)
    {
        lock (_made)
        {
            if (_made[index] is { } made) return made;
            var slot = _plan.Slots[index];
            var made2 = slot.Kind == PracticeKinds.Choice
                ? Task.Run(() => PracticeMaker.MakeAsync(slot.Page, slot.Source, _model, _random, _limit, _ended.Token, _log))
                : Task.FromResult(PracticeMaker.FillIn(slot.Page, slot.Source));
            return _made[index] = made2;
        }
    }

    /// <summary>
    /// R13: right or wrong, by the program. Null given: nothing was put in, which is wrong. Kept in the database before it is said; what
    /// goes wrong there comes out as the exception, and the same call may be made again.
    /// </summary>
    public async Task<PracticeItem> AnswerAsync(int index, string? given, int seconds)
    {
        if (_answered[index] is { } before) return before;
        var question = await Make(index).ConfigureAwait(false);
        var said = (given ?? string.Empty).Trim();
        var right = question.Kind == PracticeKinds.Choice ? said == question.Answer : PracticeMaker.IsRight(said, question.Answer, question.Quote);
        var item = _store.Add(_round, _path, _sha256, _title, question, said, right, seconds, afterReading: _afterReading);
        _round = item.Round;
        return _answered[index] = item;
    }

    /// <summary>「算我对」 on a fill-in answer found wrong, or taken back.</summary>
    public PracticeItem? SetOwnCall(int index, bool own) =>
        _answered[index] is { Right: false, Kind: PracticeKinds.FillIn } item && _store.SetOwnCall(item.Id, own) ? _answered[index] = item with { OwnCall = own } : _answered[index];

    /// <summary>「题目有错」, or taken back (R14).</summary>
    public PracticeItem? SetBad(int index, bool bad) =>
        _answered[index] is { } item && _store.SetBad(item.Id, bad) ? _answered[index] = item with { Bad = bad } : _answered[index];

    /// <summary>What was answered in this round, in its order.</summary>
    public IReadOnlyList<PracticeItem> Answered => _answered.OfType<PracticeItem>().ToList();

    /// <summary>The round is over: every question answered, or stopped. Questions still being written are dropped.</summary>
    public void End()
    {
        if (_ended.IsCancellationRequested) return;
        _ended.Cancel();
        if (_round is { } round) _store.Finish(round);
    }

    public void Dispose()
    {
        End();
        _ended.Dispose();
    }
}
