using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 47, 3-2 R5: up to three questions under an explanation, made of the sentences that support it. The same questions, answers and
/// verdicts as the practice page (3-1), in place; what is answered is kept with the page as 「讲完后」 and is not a round.
/// </summary>
public sealed class ReaderQuizViewModel : ObservableObject
{
    private readonly Func<CancellationToken, Task<(IPracticeRound? Round, string? Failure)>> _open;
    private readonly Action<int, string> _jump;
    private readonly List<(PracticeCard Card, PracticeOutcome Outcome, bool Own, bool Bad)> _answered = [];
    private CancellationTokenSource? _stop;
    private IPracticeRound? _round;
    private PracticeCard? _card;
    private int _index;
    private string _given = string.Empty, _message = string.Empty;
    private long _askedAt;

    private enum Step { Closed, Preparing, Asking, Answered, Done }

    private Step _step = Step.Closed;

    internal ReaderQuizViewModel(Func<CancellationToken, Task<(IPracticeRound? Round, string? Failure)>> open, Action<int, string> jump)
    {
        (_open, _jump) = (open, jump);
        StartCommand = new RelayCommand(() => _ = StartAsync(), () => _step is Step.Closed or Step.Done);
        AnswerCommand = new RelayCommand(() => _ = AnswerAsync(), () => _step == Step.Asking);
        NextCommand = new RelayCommand(() => _ = NextAsync(), () => _step == Step.Answered);
        StopCommand = new RelayCommand(Stop, () => _step is Step.Preparing or Step.Asking or Step.Answered);
        OwnCallCommand = new RelayCommand(OwnCall, () => CanCallRight);
        BadCommand = new RelayCommand(Bad, () => _step == Step.Answered);
        OpenSentenceCommand = new RelayCommand(() => { if (Last is { } last) _jump(last.Card.Page, last.Outcome.Quote); }, () => _step == Step.Answered);
    }

    public RelayCommand StartCommand { get; }
    public RelayCommand AnswerCommand { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand OwnCallCommand { get; }
    public RelayCommand BadCommand { get; }
    public RelayCommand OpenSentenceCommand { get; }

    public bool CanStart => _step is Step.Closed or Step.Done;
    public string StartText => Localizer.Get(_step == Step.Done ? "Reader.QuizMe.Again" : "Reader.QuizMe");
    public bool IsPreparing => _step == Step.Preparing;
    public bool IsAsking => _step == Step.Asking;
    public bool IsAnswered => _step == Step.Answered;
    public bool ShowQuestion => _card is not null && _step is Step.Asking or Step.Answered;
    public bool IsDone => _step == Step.Done;
    public string Message { get => _message; private set { if (Set(ref _message, value)) OnPropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => _message.Length > 0;
    public string CountText => _round is { } round ? string.Format(Localizer.Get("Reader.QuizMe.Count"), _index + 1, round.Count) : string.Empty;
    public string Question => _card?.Question ?? string.Empty;
    public string Given { get => _given; set => Set(ref _given, value ?? string.Empty); }

    private (PracticeCard Card, PracticeOutcome Outcome, bool Own, bool Bad)? Last => _step == Step.Answered && _answered.Count > 0 ? _answered[^1] : null;

    public bool IsRight => Last is { Bad: false } last && (last.Outcome.Right || last.Own);
    public bool IsWrong => Last is { Bad: false } && !IsRight;
    public string Verdict => Last is not { } last ? string.Empty
        : Localizer.Get(last.Bad ? "Practice.Verdict.Bad" : last.Outcome.Right ? "Practice.Verdict.Right" : last.Own ? "Practice.Verdict.Own"
            : _given.Trim().Length == 0 ? "Practice.Verdict.Blank" : "Practice.Verdict.Wrong");
    public string AnswerText => Last is { } last ? string.Format(Localizer.Get("Practice.Answer"), last.Outcome.Answer) : string.Empty;
    public string Quote => Last?.Outcome.Quote ?? string.Empty;
    public bool CanCallRight => Last is { Bad: false, Outcome.Right: false } && _given.Trim().Length > 0;
    public string OwnCallText => Localizer.Get(Last is { Own: true } ? "Practice.OwnCall.Undo" : "Practice.OwnCall");
    public string BadText => Localizer.Get(Last is { Bad: true } ? "Practice.Bad.Undo" : "Practice.Bad");
    public string NextText => Localizer.Get(_round is { } round && _index + 1 >= round.Count ? "Reader.QuizMe.Finish" : "Practice.Next");

    /// <summary>「讲完后 2/3」: only the questions that count.</summary>
    public string DoneText
    {
        get
        {
            if (_step != Step.Done) return string.Empty;
            var counted = _answered.Where(a => !a.Bad).ToList();
            return counted.Count == 0 ? Localizer.Get("Practice.Done.None")
                : string.Format(Localizer.Get("Reader.QuizMe.Done"), counted.Count(a => a.Outcome.Right || a.Own), counted.Count);
        }
    }

    private async Task StartAsync()
    {
        if (!CanStart) return;
        EndRound();
        _answered.Clear();
        _card = null;
        Message = string.Empty;
        var stop = _stop = new CancellationTokenSource();
        Go(Step.Preparing);
        try
        {
            var (round, failure) = await _open(stop.Token).ConfigureAwait(true);
            if (stop.IsCancellationRequested)
            {
                round?.End();
                return;
            }

            if (round is null || round.Count == 0)
            {
                Message = failure is { Length: > 0 } ? failure : Localizer.Get("Reader.QuizMe.None");
                Go(Step.Closed);
                return;
            }

            _round = round;
            await ShowAsync(0, stop.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            EndRound();
            Message = ex.Message;
            Go(Step.Closed);
        }
    }

    private async Task ShowAsync(int index, CancellationToken ct)
    {
        if (_round is not { } round) return;
        var card = await round.CardAsync(index, ct).ConfigureAwait(true);
        if (!ReferenceEquals(round, _round)) return;
        (_index, _card, _given, _askedAt) = (index, card, string.Empty, Environment.TickCount64);
        Go(Step.Asking);
    }

    private async Task AnswerAsync()
    {
        if (_step != Step.Asking || _round is not { } round || _card is not { } card) return;
        Message = string.Empty;
        PracticeOutcome? outcome;
        string? failure;
        try { (outcome, failure) = await round.AnswerAsync(_index, _given, (int)Math.Min(PracticeViewModel.MaxSeconds, (Environment.TickCount64 - _askedAt) / 1000)).ConfigureAwait(true); }
        catch (Exception ex) { (outcome, failure) = (null, ex.Message); }
        if (!ReferenceEquals(round, _round) || _step != Step.Asking) return;
        if (outcome is null)
        {
            Message = string.Format(Localizer.Get("Practice.NotStored"), failure);
            return;
        }

        _answered.Add((card, outcome, false, false));
        Go(Step.Answered);
    }

    private async Task NextAsync()
    {
        if (_step != Step.Answered || _round is not { } round || _stop is not { } stop) return;
        Message = string.Empty;
        if (_index + 1 >= round.Count)
        {
            Finish();
            return;
        }

        try { await ShowAsync(_index + 1, stop.Token).ConfigureAwait(true); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Message = ex.Message;
            Finish();
        }
    }

    private void Finish()
    {
        EndRound();
        Go(Step.Done);
    }

    /// <summary>Stopped: what was answered counts and stays; with no answer nothing was kept.</summary>
    internal void Stop()
    {
        if (_step is not (Step.Preparing or Step.Asking or Step.Answered)) return;
        if (_answered.Count > 0) Finish();
        else
        {
            EndRound();
            Go(Step.Closed);
        }
    }

    private void EndRound()
    {
        _stop?.Cancel();
        _stop = null;
        var round = _round;
        _round = null;
        try { round?.End(); }
        catch (Exception ex) { Message = ex.Message; } // the answers are stored; only the end is not
    }

    private void OwnCall()
    {
        if (Last is not { } last || _round is not { } round) return;
        if (round.SetOwnCall(_index, !last.Own) is { } failure) Message = failure;
        else _answered[^1] = last with { Own = !last.Own };
        Changed();
    }

    private void Bad()
    {
        if (Last is not { } last || _round is not { } round) return;
        if (round.SetBad(_index, !last.Bad) is { } failure) Message = failure;
        else _answered[^1] = last with { Bad = !last.Bad };
        Changed();
    }

    private void Go(Step step)
    {
        _step = step;
        Changed();
    }

    /// <summary>The state or the language changed: everything is read again.</summary>
    internal void Changed()
    {
        OnPropertyChanged(string.Empty);
        foreach (var command in new[] { StartCommand, AnswerCommand, NextCommand, StopCommand, OwnCallCommand, BadCommand, OpenSentenceCommand }) command.RaiseCanExecuteChanged();
    }
}

public sealed partial class ReaderExchange
{
    private ReaderQuizViewModel? _quiz;
    private Func<int, IReadOnlyList<string>, int>? _quizCount;
    private Func<ReaderQuizViewModel>? _newQuiz;

    /// <summary>R5: at least this many points must have their sentence before it is offered.</summary>
    public const int QuizFrom = 2;

    /// <summary>「用这几句考考我」, or null while there is nothing to make a question of.</summary>
    public ReaderQuizViewModel? Quiz => _quiz;
    public bool HasQuiz => _quiz is not null;

    /// <summary>The sentences the look-up found on the page, each once; one that only may be the source is not used.</summary>
    internal IReadOnlyList<string> FoundQuotes => EvidenceRows.Where(r => r.IsFound).Select(r => r.Quote).Distinct(StringComparer.Ordinal).ToList();

    internal void WireQuiz(Func<int, IReadOnlyList<string>, int> count, Func<ReaderQuizViewModel> make)
    {
        (_quizCount, _newQuiz) = (count, make);
        RefreshQuiz();
    }

    private void RefreshQuiz()
    {
        if (_quiz is not null || _quizCount is not { } count || _newQuiz is not { } make) return;
        if (ActionId is not (ReaderActionIds.Explain or ReaderActionIds.Deep) || FoundQuotes.Count < QuizFrom || count(Page, FoundQuotes) == 0) return;
        _quiz = make();
        OnPropertyChanged(nameof(Quiz));
        OnPropertyChanged(nameof(HasQuiz));
    }
}

public sealed partial class ReaderViewModel
{
    private void WireQuizzes() =>
        Exchanges.CollectionChanged += (_, e) =>
        {
            foreach (ReaderExchange gone in e.OldItems ?? Array.Empty<object>()) gone.Quiz?.Stop();
            if (e.NewItems is null || _service is not { } service) return;
            foreach (ReaderExchange exchange in e.NewItems)
                exchange.WireQuiz(service.QuizCount, () => new ReaderQuizViewModel(ct => (_service ?? service).QuizAsync(exchange.Page, exchange.FoundQuotes, ct), JumpToSource));
        };
}
