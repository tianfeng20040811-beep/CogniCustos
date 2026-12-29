using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>One of the answers of a multiple-choice question.</summary>
public sealed class PracticeOption(string text, Action<PracticeOption> picked) : ObservableObject
{
    private bool _isPicked, _isAnswer, _isLocked;

    public string Text => text;

    public bool IsPicked
    {
        get => _isPicked;
        set
        {
            if (_isLocked || !Set(ref _isPicked, value)) return;
            if (value) picked(this);
        }
    }

    /// <summary>Shown with the result: this one is the answer.</summary>
    public bool IsAnswer => _isAnswer;

    public bool CanPick => !_isLocked;

    internal void Lock(bool answer)
    {
        (_isLocked, _isAnswer) = (true, answer);
        OnPropertyChanged(nameof(CanPick));
        OnPropertyChanged(nameof(IsAnswer));
    }
}

/// <summary>One line of results: a page and its rounds (R15).</summary>
public sealed record PracticeLine(string Page, string Rounds, string Own)
{
    public bool HasOwn => Own.Length > 0;
}

/// <summary>
/// Design 47, 3-1: practising the pages asked about most, the flagged ones or pages of the student's choice. Opened from the study page's
/// documents, with a way back; not an item of the navigation. One question at a time, no countdown; it can be stopped after any question.
/// </summary>
public sealed partial class PracticeViewModel : ObservableObject
{
    private enum Step { Choosing, Preparing, Asking, Answered, Done }

    /// <summary>
    /// Ruling of 12-24: a student is not offered this page. On 49 real lectures 31 of the first 40 questions were poor, and with definitions only
    /// 1765 unseen pages gave 9 questions. What stands here waits for questions a model writes and the program checks; until then the three
    /// buttons on the study page are not shown. The page tests turn it on.
    /// </summary>
    public static bool Offered { get; set; }

    /// <summary>R12: a question left open counts at most this long.</summary>
    public const int MaxSeconds = 300;

    /// <summary>How many rounds a line of results names; the older ones are counted.</summary>
    public const int RoundsShown = 4;

    private readonly IShellDataSource _source;
    private readonly Action<string, int> _openPage;
    private readonly Action _reviewChanged;
    private readonly DispatcherTimer _clock;
    private readonly List<(PracticeCard Card, PracticeOutcome Outcome, bool Own, bool Bad)> _answered = [];

    private Step _step;
    private bool _isOpen;
    private StudyDocument? _document;
    private IReadOnlyList<int> _weak = [], _flagged = [], _pages = [];
    private int _pick, _index, _seconds;
    private bool _flagsRead, _reviewAdded;
    private string _ownPages = string.Empty, _given = string.Empty, _message = string.Empty;
    private IPracticeRound? _round;
    private PracticeCard? _card;
    private CancellationTokenSource? _stop;

    /// <param name="openPage">Opens the reader on a page of the document.</param>
    public PracticeViewModel(IShellDataSource source, Action<string, int> openPage, Action reviewChanged)
    {
        (_source, _openPage, _reviewChanged) = (source, openPage, reviewChanged);
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) =>
        {
            if (InFront?.Invoke() ?? true) Pass(1);
        };

        CloseCommand = new RelayCommand(Close);
        StartCommand = new RelayCommand(() => _ = StartAsync());
        ShowAnswerCommand = new RelayCommand(() => _ = AnswerAsync());
        NextCommand = new RelayCommand(() => _ = NextAsync());
        StopCommand = new RelayCommand(StopRound);
        AgainCommand = new RelayCommand(() => _ = StartAsync(_pages));
        ChooseCommand = new RelayCommand(Choose);
        OwnCallCommand = new RelayCommand(OwnCall);
        BadCommand = new RelayCommand(Bad);
        OpenPageCommand = new RelayCommand(() =>
        {
            if (_document is { } document && _card is { } card) _openPage(document.Path, card.Page);
        });
        AddToReviewCommand = new RelayCommand(AddToReview);
    }

    /// <summary>Set by the view: this page is on screen and its window in front. Time passes only then (R12).</summary>
    public Func<bool>? InFront { get; set; }

    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (Set(ref _isOpen, value)) OpenChanged?.Invoke();
        }
    }

    public event Action? OpenChanged;

    public string Path => _document?.Path ?? string.Empty;

    public string Title => _document is null ? string.Empty : string.Format(Localizer.Get("Practice.Title"), _document.Title);

    public RelayCommand CloseCommand { get; }
    public RelayCommand StartCommand { get; }
    public RelayCommand ShowAnswerCommand { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand AgainCommand { get; }
    public RelayCommand ChooseCommand { get; }
    public RelayCommand OwnCallCommand { get; }
    public RelayCommand BadCommand { get; }
    public RelayCommand OpenPageCommand { get; }
    public RelayCommand AddToReviewCommand { get; }

    /// <summary>Why something did not work; empty when nothing went wrong.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    // ---------- choosing the pages ----------

    /// <summary>Opens on the choice of pages, or, with <paramref name="only"/>, straight into a round on that page.</summary>
    /// <param name="weak">The pages asked about most, most first.</param>
    public void Open(StudyDocument document, IReadOnlyList<int> weak, int? only = null)
    {
        EndRound();
        (_document, _weak, _flagged, _flagsRead) = (document, weak, [], false);
        _pick = weak.Count > 0 ? 0 : 2;
        _ownPages = only is { } page ? page.ToString(CultureInfo.InvariantCulture) : string.Empty;
        Message = string.Empty;
        IsOpen = true;
        Go(Step.Choosing);
        _ = ReadAsync(document);
        if (only is { } one) _ = StartAsync([one]);
    }

    // flags and earlier rounds need the file's own key: the whole file is read once, off the UI thread
    private async Task ReadAsync(StudyDocument document)
    {
        var (flags, results) = await Task.Run(() =>
        {
            IReadOnlyList<int> flagged = [];
            IReadOnlyList<PracticePageResult> before = [];
            try
            {
                flagged = _source.ReaderMarks(document.Path, document.PageCount)?.Flags ?? [];
                before = _source.PracticeResults(document.Path);
            }
            catch (Exception)
            {
                // without them the pages can still be chosen by hand
            }

            return (flagged, before);
        }).ConfigureAwait(true);
        if (!ReferenceEquals(document, _document)) return;
        (_flagged, _flagsRead) = (flags, true);
        if (_step == Step.Choosing && _weak.Count == 0 && flags.Count > 0 && _ownPages.Length == 0) _pick = 1;
        Fill(Earlier, results);
        Changed();
    }

    public bool PickWeak { get => _pick == 0; set => Pick(0, value); }

    public bool PickFlagged { get => _pick == 1; set => Pick(1, value); }

    public bool PickOwn { get => _pick == 2; set => Pick(2, value); }

    private void Pick(int which, bool on)
    {
        if (!on || _pick == which) return;
        _pick = which;
        Message = string.Empty;
        Changed();
    }

    public bool CanPickWeak => _weak.Count > 0;

    public bool CanPickFlagged => _flagged.Count > 0;

    public string WeakText => _weak.Count == 0 ? Localizer.Get("Practice.Pick.Weak.None") : string.Format(Localizer.Get("Practice.Pick.Weak"), PagesText(_weak));

    public string FlaggedText => _flagged.Count > 0 ? string.Format(Localizer.Get("Practice.Pick.Flagged"), PagesText(_flagged))
        : Localizer.Get(_flagsRead ? "Practice.Pick.Flagged.None" : "Practice.Pick.Flagged.Reading");

    public string OwnPages
    {
        get => _ownPages;
        set
        {
            if (Set(ref _ownPages, value ?? string.Empty)) Message = string.Empty;
        }
    }

    private static string PagesText(IReadOnlyList<int> pages) => string.Join(Localizer.Get("Practice.Pages.Join"), pages.Order());

    /// <summary>"3, 5-7": pages of the document, in the order written; null when it is not that.</summary>
    public static IReadOnlyList<int>? ReadPages(string? text, int pageCount)
    {
        var parts = Regex.Split((text ?? string.Empty).Normalize(System.Text.NormalizationForm.FormKC).Trim(), @"\s*[,、;]\s*|\s+(?![-–—~])(?<![-–—~]\s*)").Where(p => p.Length > 0).ToList();
        var pages = new List<int>();
        foreach (var part in parts)
        {
            var m = Regex.Match(part, @"^(\d{1,4})(?:\s*[-–—~]\s*(\d{1,4}))?$");
            if (!m.Success) return null;
            var from = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var to = m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : from;
            if (from < 1 || to < from || to > pageCount) return null;
            pages.AddRange(Enumerable.Range(from, to - from + 1));
        }

        return pages.Count == 0 ? null : pages.Distinct().ToList();
    }

    // ---------- the round ----------

    private async Task StartAsync(IReadOnlyList<int>? pages = null)
    {
        if (_document is not { } document) return;
        pages ??= _pick switch { 0 => _weak, 1 => _flagged, _ => ReadPages(_ownPages, document.PageCount) };
        if (pages is null || pages.Count == 0)
        {
            Message = string.Format(Localizer.Get("Practice.Pick.Own.Error"), document.PageCount);
            return;
        }

        EndRound();
        _pages = pages;
        _answered.Clear();
        _reviewAdded = false;
        Message = string.Empty;
        var stop = _stop = new CancellationTokenSource();
        Go(Step.Preparing);
        try
        {
            var (round, failure) = await _source.PracticeAsync(document.Path, document.Title, pages, stop.Token).ConfigureAwait(true);
            if (stop.IsCancellationRequested)
            {
                round?.End();
                return;
            }

            if (round is null || round.Count == 0)
            {
                round?.End();
                Go(Step.Choosing);
                Message = failure is null ? Localizer.Get("Practice.Thin") : Localizer.Get("Study.OpenFailed") + " " + failure;
                return;
            }

            _round = round;
            await ShowAsync(0, stop.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // stopped or closed: the page has moved on already
        }
        catch (Exception ex)
        {
            if (stop.IsCancellationRequested) return;
            EndRound();
            Go(Step.Choosing);
            Message = Localizer.Get("Study.OpenFailed") + " " + Localizer.Reason(ex);
        }
    }

    private async Task ShowAsync(int index, CancellationToken ct)
    {
        _index = index;
        _card = null;
        Go(Step.Preparing);
        var card = await _round!.CardAsync(index, ct).ConfigureAwait(true);
        ct.ThrowIfCancellationRequested();
        _card = card;
        _given = string.Empty;
        _seconds = 0;
        Options.Clear();
        foreach (var option in card.Options)
            Options.Add(new PracticeOption(option, picked =>
            {
                foreach (var other in Options)
                    if (!ReferenceEquals(other, picked)) other.IsPicked = false;
            }));
        Go(Step.Asking);
    }

    /// <summary>R12: time passed with the question in front of the student.</summary>
    public void Pass(int seconds)
    {
        if (_step == Step.Asking) _seconds = Math.Min(MaxSeconds, _seconds + seconds);
    }

    private async Task AnswerAsync()
    {
        if (_step != Step.Asking || _round is not { } round || _card is not { } card) return;
        var given = IsChoice ? Options.FirstOrDefault(o => o.IsPicked)?.Text ?? string.Empty : _given;
        Message = string.Empty;
        PracticeOutcome? outcome;
        string? failure;
        try
        {
            (outcome, failure) = await round.AnswerAsync(_index, given, _seconds).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            (outcome, failure) = (null, Localizer.Reason(ex));
        }

        if (!ReferenceEquals(round, _round) || _step != Step.Asking) return;
        if (outcome is null)
        {
            Message = string.Format(Localizer.Get("Practice.NotStored"), failure);
            return;
        }

        _answered.Add((card, outcome, false, false));
        foreach (var option in Options) option.Lock(option.Text == outcome.Answer);
        Go(Step.Answered);
    }

    private async Task NextAsync()
    {
        if (_step != Step.Answered || _round is null || _stop is not { } stop) return;
        Message = string.Empty;
        if (_index + 1 >= _round.Count)
        {
            Finish();
            return;
        }

        try
        {
            await ShowAsync(_index + 1, stop.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Message = Localizer.Reason(ex);
            Finish();
        }
    }

    /// <summary>R11: stopping counts as a round of what was answered; before the first answer there is no round.</summary>
    private void StopRound()
    {
        if (_step is not (Step.Asking or Step.Answered or Step.Preparing)) return;
        if (_answered.Count > 0) Finish();
        else
        {
            EndRound();
            Go(Step.Choosing);
        }
    }

    private void Finish()
    {
        EndRound();
        Go(Step.Done);
        if (_document is { } document) _ = ShowResultsAsync(document);
    }

    private async Task ShowResultsAsync(StudyDocument document)
    {
        var (results, failure) = await Task.Run(() =>
        {
            try { return (_source.PracticeResults(document.Path), string.Empty); }
            catch (Exception ex) { return ((IReadOnlyList<PracticePageResult>)[], Localizer.Reason(ex)); }
        }).ConfigureAwait(true);
        if (!ReferenceEquals(document, _document)) return;
        if (failure.Length > 0) Message = failure;
        Fill(Earlier, results);
        Fill(Results, results.Where(r => !r.OldVersion && _pages.Contains(r.Page)));
        _twoRounds = results.Any(r => !r.OldVersion && _pages.Contains(r.Page) && r.Rounds.Count > 1);
        Changed();
    }

    private void EndRound()
    {
        _stop?.Cancel();
        _stop = null;
        var round = _round;
        _round = null;
        try
        {
            round?.End();
        }
        catch (Exception ex)
        {
            Message = Localizer.Reason(ex); // the answers are stored; only the round's end is not
        }
    }

    /// <summary>To the choice of pages again, after a round.</summary>
    private void Choose()
    {
        Message = string.Empty;
        Go(Step.Choosing);
    }

    private void Close()
    {
        EndRound();
        _document = null;
        _card = null;
        _answered.Clear();
        Go(Step.Choosing);
        IsOpen = false;
    }

    // ---------- what the page shows ----------

    private void Go(Step step)
    {
        _step = step;
        if (step == Step.Asking) _clock.Start();
        else _clock.Stop();
        Changed();
    }

    // one page with five states: everything on it is read again when the state changes
    private void Changed() => OnPropertyChanged(string.Empty);

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Message = string.Empty;

    /// <summary>The language changed.</summary>
    public void RefreshText()
    {
        if (_document is not { } document) return;
        _ = _step == Step.Done ? ShowResultsAsync(document) : ReadAsync(document);
        Changed();
    }

    public bool IsChoosing => _step == Step.Choosing;
    public bool IsPreparing => _step == Step.Preparing;
    public bool IsAsking => _step == Step.Asking;
    public bool IsAnswered => _step == Step.Answered;
    public bool IsDone => _step == Step.Done;
    public bool ShowQuestion => _step is Step.Asking or Step.Answered && _card is not null;

    /// <summary>「停在这里」 while a round is on.</summary>
    public bool CanStop => _step is Step.Preparing or Step.Asking or Step.Answered;

    public string PreparingText => Localizer.Get(_round is null ? "Practice.Preparing" : "Practice.Making");

    public string CountText => _round is { } round ? string.Format(Localizer.Get("Practice.Count"), _index + 1, round.Count, _card?.Page ?? 0) : string.Empty;

    /// <summary>R4: some of the chosen pages have nothing in this round.</summary>
    public string ThinText => _round is { ThinPages: { Count: > 0 } thin } ? string.Format(Localizer.Get("Practice.Thin.Some"), PagesText(thin)) : string.Empty;

    public bool HasThinText => ThinText.Length > 0;

    public string Question => _card?.Question ?? string.Empty;

    public bool IsChoice => _card is { Options.Count: > 0 };

    public bool IsFillIn => _card is { Options.Count: 0 };

    public bool ByModel => _card is { ByModel: true };

    public ObservableCollection<PracticeOption> Options { get; } = [];

    /// <summary>What is typed in the gap.</summary>
    public string Given
    {
        get => _given;
        set => Set(ref _given, value ?? string.Empty);
    }

    private (PracticeCard Card, PracticeOutcome Outcome, bool Own, bool Bad)? Last => _step == Step.Answered && _answered.Count > 0 ? _answered[^1] : null;

    public bool IsRight => Last is { Bad: false } last && (last.Outcome.Right || last.Own);

    public bool IsWrong => Last is { Bad: false } && !IsRight;

    public string Verdict => Last is not { } last ? string.Empty
        : Localizer.Get(last.Bad ? "Practice.Verdict.Bad" : last.Outcome.Right ? "Practice.Verdict.Right" : last.Own ? "Practice.Verdict.Own"
            : (IsChoice ? Options.All(o => !o.IsPicked) : _given.Trim().Length == 0) ? "Practice.Verdict.Blank" : "Practice.Verdict.Wrong");

    public string AnswerText => Last is { } last ? string.Format(Localizer.Get("Practice.Answer"), last.Outcome.Answer) : string.Empty;

    /// <summary>The sentence of the page with the answer in it.</summary>
    public string Quote => Last?.Outcome.Quote ?? string.Empty;

    public string OpenPageText => string.Format(Localizer.Get("Practice.GoPage"), _card?.Page ?? 0);

    /// <summary>「算我对」: a typed answer the program found wrong (R13).</summary>
    public bool CanCallRight => IsFillIn && Last is { Bad: false, Outcome.Right: false } && _given.Trim().Length > 0;

    public string OwnCallText => Localizer.Get(Last is { Own: true } ? "Practice.OwnCall.Undo" : "Practice.OwnCall");

    public string BadText => Localizer.Get(Last is { Bad: true } ? "Practice.Bad.Undo" : "Practice.Bad");

    public bool IsLast => _round is { } round && _index + 1 >= round.Count;

    public string NextText => Localizer.Get(IsLast ? "Practice.Finish" : "Practice.Next");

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

    // ---------- after the round ----------

    public string DoneText
    {
        get
        {
            var counted = _answered.Where(a => !a.Bad).ToList();
            return counted.Count == 0 ? Localizer.Get("Practice.Done.None")
                : string.Format(Localizer.Get(counted.Count == 1 ? "Practice.Done.One" : "Practice.Done"), counted.Count, counted.Count(a => a.Outcome.Right || a.Own));
        }
    }

    /// <summary>The pages of this round with all their rounds.</summary>
    public ObservableCollection<PracticeLine> Results { get; } = [];

    /// <summary>Everything practised in this document before.</summary>
    public ObservableCollection<PracticeLine> Earlier { get; } = [];

    public bool HasEarlier => Earlier.Count > 0;

    private bool _twoRounds;

    /// <summary>「两轮的题不完全一样。」</summary>
    public bool ShowNotSame => _twoRounds;

    private static void Fill(ObservableCollection<PracticeLine> lines, IEnumerable<PracticePageResult> results)
    {
        lines.Clear();
        foreach (var result in results) lines.Add(LineOf(result));
    }

    public static PracticeLine LineOf(PracticePageResult result)
    {
        var skipped = Math.Max(0, result.Rounds.Count - RoundsShown);
        var rounds = result.Rounds.Skip(skipped).Select((n, i) =>
            string.Format(Localizer.Get("Practice.Round"), skipped + i + 1, n.Right, n.Asked, Took(n.Seconds)));
        if (result.AfterReading is { } after) rounds = rounds.Append(string.Format(Localizer.Get("Reader.QuizMe.Done"), after.Right, after.Asked)); // 3-2, R5
        var own = result.Rounds.Skip(skipped).Sum(n => n.Own) + (result.AfterReading?.Own ?? 0);
        return new PracticeLine(string.Format(Localizer.Get(result.OldVersion ? "Practice.Line.Old" : "Practice.Line"), result.Page),
            string.Join(Localizer.Get("Practice.Rounds.Join"), rounds),
            own == 0 ? string.Empty : string.Format(Localizer.Get(own == 1 ? "Practice.Own.One" : "Practice.Own"), own));
    }

    private static string Took(int seconds) => seconds < 60
        ? string.Format(Localizer.Get("Practice.Seconds"), seconds)
        : string.Format(Localizer.Get("Practice.Minutes"), (int)Math.Round(seconds / 60.0));

    private List<(PracticeCard Card, PracticeOutcome Outcome, bool Own, bool Bad)> Wrong => _answered.Where(a => !a.Bad && !a.Own && !a.Outcome.Right).ToList();

    public bool HasWrong => _step == Step.Done && Wrong.Count > 0;

    public bool CanAddToReview => HasWrong && !_reviewAdded;

    public string ReviewText => _reviewAdded ? Localizer.Get("Practice.Review.Added")
        : string.Format(Localizer.Get(Wrong.Count == 1 ? "Practice.Review.Add.One" : "Practice.Review.Add"), Wrong.Count);

    private void AddToReview()
    {
        if (!CanAddToReview || _document is not { } document) return;
        Message = string.Empty;
        foreach (var (card, outcome, _, _) in Wrong)
            if (_source.ReviewAdd(new ReviewDraft(document.Path, document.Title, card.Page, card.Question, outcome.Quote, ReviewKinds.Source, string.Empty, outcome.Answer)).Failure is { } failure)
            {
                Message = Localizer.Get("Reader.ReviewFailed") + failure; // pressing again skips the ones already there
                _reviewChanged();
                return;
            }

        _reviewAdded = true;
        _reviewChanged();
        Changed();
    }
}
