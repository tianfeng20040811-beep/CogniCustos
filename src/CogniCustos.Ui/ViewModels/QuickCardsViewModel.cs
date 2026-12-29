using System.Collections.ObjectModel;
using System.Text;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>A word in the list the student picks from (R1).</summary>
public sealed class QuickCardWordRow(QuickCardWord word, bool picked, Action changed) : ObservableObject
{
    private bool _picked = picked && !word.Have;

    public QuickCardWord Word => word;
    public string Front => word.Front;
    public string Quote => word.Quote;
    public string PageText => QuickCardsViewModel.Pages(word.Page, word.OtherPage, false) + (word.Have ? " · " + Localizer.Get("Cards.Have") : string.Empty);
    public bool CanPick => !word.Have;

    public bool IsPicked
    {
        get => _picked;
        set
        {
            if (Set(ref _picked, value && CanPick)) changed();
        }
    }
}

/// <summary>One card in the list: a word and one line; the rest behind it.</summary>
public sealed class QuickCardRow : ObservableObject
{
    private readonly QuickCardsViewModel _owner;
    private QuickCardInfo _card;
    private bool _open, _editing, _armed, _reviewed, _copied;
    private string _line = string.Empty, _hint = string.Empty;

    internal QuickCardRow(QuickCardInfo card, QuickCardsViewModel owner)
    {
        (_card, _owner) = (card, owner);
        ToggleCommand = new RelayCommand(() => IsOpen = !IsOpen);
        OpenPageCommand = new RelayCommand(() => _owner.GoTo(Card.Page));
        OpenOtherPageCommand = new RelayCommand(() => _owner.GoTo(Card.OtherPage));
        EditCommand = new RelayCommand(() =>
        {
            (Line, Hint) = (Card.Line, Card.Hint);
            IsEditing = true;
        });
        CancelCommand = new RelayCommand(() => IsEditing = false);
        SaveCommand = new RelayCommand(() =>
        {
            if (_owner.Edit(this, Line.Trim(), Hint.Trim())) IsEditing = false;
        }, () => Line.Trim().Length > 0);
        ReviewCommand = new RelayCommand(() =>
        {
            if (_owner.ToReview(Card)) IsReviewed = true;
        }, () => !_reviewed);
        DeleteCommand = new RelayCommand(() =>
        {
            if (!_armed) { Armed = true; return; }
            _owner.Delete(this);
        });
    }

    public QuickCardInfo Card
    {
        get => _card;
        internal set
        {
            _card = value;
            OnPropertyChanged(string.Empty);
        }
    }

    public string Front => QuickCardsViewModel.FrontOf(Card);

    /// <summary>Never empty: a comparison without a line says where the two sentences are.</summary>
    public string LineText => Card.Line.Length > 0 ? Card.Line : Localizer.Get("Cards.OpenBoth");

    public string PageText => QuickCardsViewModel.Pages(Card.Page, Card.OtherPage, Card.OldVersion);

    /// <summary>Under the line: the student's last answer (R6), and who wrote it (R7) when it is not the material's own words.</summary>
    public string StateText => string.Join(" · ", new[]
    {
        Card.State == "again" ? Localizer.Get("Cards.Again") : Card.State == "known" ? Localizer.Get("Cards.Known") : string.Empty,
        Card.Edited ? Localizer.Get("Cards.By.You") : Card.ByModel ? Localizer.Get("Cards.By.Model") : string.Empty,
    }.Where(t => t.Length > 0));

    public bool HasStateText => StateText.Length > 0;

    public string Quote => Card.Quote;
    public string OtherQuote => Card.OtherQuote;
    public bool IsPair => Card.Other is not null;
    public string QuoteHeading => IsPair ? $"{Card.Term} · {QuickCardsViewModel.Pages(Card.Page, 0, Card.OldVersion)}" : Localizer.Get("Cards.Quote");
    public string OtherHeading => $"{Card.Other} · {QuickCardsViewModel.Pages(Card.OtherPage, 0, Card.OldVersion)}";
    public string GoText => string.Format(Localizer.Get("Cards.Go"), Card.Page);
    public string GoOtherText => string.Format(Localizer.Get("Cards.Go"), Card.OtherPage);
    public bool GoesToOther => IsPair && Card.OtherPage != Card.Page;
    public bool ShowsHint => Card.Hint.Length > 0 && !_editing;
    public string HintText => Card.Hint;
    public string HintHeading => Localizer.Get(Card.Edited ? "Cards.Hint" : "Cards.Hint.Model");

    /// <summary>What a copy button puts on the clipboard: the sentences, which can be written down as they are (R4).</summary>
    public string CopyText => IsPair ? Quote + Environment.NewLine + OtherQuote : Quote;

    public string CopyLabel => Localizer.Get(_copied ? "Cards.Copied" : IsPair ? "Cards.Copy.Both" : "Cards.Copy");

    /// <summary>The view put it on the clipboard.</summary>
    internal void SayCopied()
    {
        _copied = true;
        OnPropertyChanged(nameof(CopyLabel));
    }

    public bool IsOpen
    {
        get => _open;
        set
        {
            if (!Set(ref _open, value)) return;
            if (value) return;
            (IsEditing, Armed, _copied) = (false, false, false);
            OnPropertyChanged(nameof(CopyLabel));
        }
    }

    public bool IsEditing
    {
        get => _editing;
        private set
        {
            if (!Set(ref _editing, value)) return;
            OnPropertyChanged(nameof(IsShowing));
            OnPropertyChanged(nameof(ShowsHint));
        }
    }

    public bool IsShowing => !_editing;

    public string Line
    {
        get => _line;
        set
        {
            if (Set(ref _line, value ?? string.Empty)) SaveCommand.RaiseCanExecuteChanged();
        }
    }

    public string Hint { get => _hint; set => Set(ref _hint, value ?? string.Empty); }

    public bool Armed
    {
        get => _armed;
        private set
        {
            if (Set(ref _armed, value)) OnPropertyChanged(nameof(DeleteText));
        }
    }

    public string DeleteText => Localizer.Get(_armed ? "Cards.Delete.Confirm" : "Cards.Delete");

    public bool IsReviewed
    {
        get => _reviewed;
        private set
        {
            if (!Set(ref _reviewed, value)) return;
            OnPropertyChanged(nameof(ReviewText));
            ReviewCommand.RaiseCanExecuteChanged();
        }
    }

    public string ReviewText => Localizer.Get(_reviewed ? "Practice.Review.Added" : "Cards.ToReview");

    public RelayCommand ToggleCommand { get; }
    public RelayCommand OpenPageCommand { get; }
    public RelayCommand OpenOtherPageCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand ReviewCommand { get; }
    public RelayCommand DeleteCommand { get; }

    internal void RefreshText() => OnPropertyChanged(string.Empty);
}

/// <summary>
/// Design 47, 3-3: quick cards of one document. The words to pick from, the cards while they are written, the list, and the covered test.
/// Opened from the study page's documents, with a way back, as the practice is.
/// </summary>
public sealed class QuickCardsViewModel : ObservableObject
{
    private enum Step { List, Reading, Choosing, Testing, Tested }

    /// <summary>R1.</summary>
    public const int MaxCards = 30;

    private readonly IShellDataSource _source;
    private readonly Action<string, int> _openPage;
    private readonly Action _reviewChanged;
    private readonly List<QuickCardInfo> _deck = [];

    private Step _step;
    private bool _isOpen, _shown, _making;
    private StudyDocument? _document;
    private IQuickCardPlan? _plan;
    private CancellationTokenSource? _stop;
    private string _message = string.Empty, _own = string.Empty, _other = string.Empty;
    private int _at, _known, _made, _wanted;

    /// <param name="openPage">Opens the reader on a page of the document.</param>
    public QuickCardsViewModel(IShellDataSource source, Action<string, int> openPage, Action reviewChanged)
    {
        (_source, _openPage, _reviewChanged) = (source, openPage, reviewChanged);
        CloseCommand = new RelayCommand(Close);
        MoreCommand = new RelayCommand(() => _ = ReadAsync(), () => !_making);
        ListCommand = new RelayCommand(() => { Stop(); To(Step.List); });
        AddWordCommand = new RelayCommand(AddWord, () => Own.Trim().Length > 0);
        MakeCommand = new RelayCommand(() => _ = MakeAsync(), () => PickedCount is > 0 and <= MaxCards);
        StopMakingCommand = new RelayCommand(() => { Stop(); Changed(); });
        TestCommand = new RelayCommand(StartTest, () => Rows.Count > 0 && !_making);
        ShowLineCommand = new RelayCommand(() => { _shown = true; Changed(); }, () => IsTesting && !_shown);
        KnownCommand = new RelayCommand(() => Answer("known"), () => IsTesting && _shown);
        AgainCommand = new RelayCommand(() => Answer("again"), () => IsTesting && _shown);
        TestPageCommand = new RelayCommand(() => { if (Current is { } card) GoTo(card.Page); });
    }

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

    public string Title => _document is null ? string.Empty : string.Format(Localizer.Get("Cards.Title"), _document.Title);

    public string Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    public RelayCommand CloseCommand { get; }
    public RelayCommand MoreCommand { get; }
    public RelayCommand ListCommand { get; }
    public RelayCommand AddWordCommand { get; }
    public RelayCommand MakeCommand { get; }
    public RelayCommand StopMakingCommand { get; }
    public RelayCommand TestCommand { get; }
    public RelayCommand ShowLineCommand { get; }
    public RelayCommand KnownCommand { get; }
    public RelayCommand AgainCommand { get; }
    public RelayCommand TestPageCommand { get; }

    /// <summary>A document with cards shows them; one without goes straight to its words.</summary>
    public void Open(StudyDocument document) => _ = OpenAsync(document);

    internal async Task OpenAsync(StudyDocument document)
    {
        Stop();
        _document = document;
        Message = string.Empty;
        Rows.Clear();
        To(Step.Reading);
        IsOpen = true;
        IReadOnlyList<QuickCardInfo> cards;
        try { cards = await _source.QuickCardsAsync(document.Path).ConfigureAwait(true); }
        catch (Exception ex)
        {
            Message = Localizer.Reason(ex);
            cards = [];
        }

        if (_document != document || !IsOpen) return; // closed or another one opened meanwhile
        foreach (var card in cards) Rows.Add(new QuickCardRow(card, this));
        if (Rows.Count > 0) To(Step.List);
        else await ReadAsync().ConfigureAwait(true);
    }

    private void Close()
    {
        Stop();
        IsOpen = false;
        _plan = null;
        Words.Clear();
    }

    private void Stop()
    {
        _stop?.Cancel();
        _stop = null;
        _making = false;
    }

    private void To(Step step)
    {
        _step = step;
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(string.Empty);
        foreach (var command in new[] { MoreCommand, AddWordCommand, MakeCommand, TestCommand, ShowLineCommand, KnownCommand, AgainCommand }) command.RaiseCanExecuteChanged();
    }

    // ---------- the words ----------

    public bool IsReading => _step == Step.Reading;
    public bool IsChoosing => _step == Step.Choosing;

    public ObservableCollection<QuickCardWordRow> Words { get; } = [];

    public bool HasWords => Words.Count > 0;

    /// <summary>Why the list is short or empty, before the student wonders.</summary>
    public string WordsNote => _plan is null ? string.Empty
        : (Words.Count == 0 ? Localizer.Get("Cards.NoWords") + (Localizer.Current == Localizer.Chinese ? string.Empty : " ") : string.Empty)
          + (_plan.UnreadPages > 0 ? string.Format(Localizer.Get("Cards.Unread"), _plan.UnreadPages) : string.Empty);

    public bool HasWordsNote => WordsNote.Trim().Length > 0;

    public string Own
    {
        get => _own;
        set
        {
            if (Set(ref _own, value ?? string.Empty)) AddWordCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>A second word makes it a comparison (R5).</summary>
    public string Other { get => _other; set => Set(ref _other, value ?? string.Empty); }

    public int PickedCount => Words.Count(w => w.IsPicked);

    public string MakeText => PickedCount > MaxCards ? string.Format(Localizer.Get("Cards.TooMany"), MaxCards)
        : PickedCount == 0 ? Localizer.Get("Cards.Make.None")
        : string.Format(Localizer.Get(PickedCount == 1 ? "Cards.Make.One" : "Cards.Make"), PickedCount);

    public bool CanGoToList => IsChoosing && Rows.Count > 0;

    private async Task ReadAsync()
    {
        if (_document is not { } document) return;
        Stop();
        var stop = _stop = new CancellationTokenSource();
        Message = string.Empty;
        To(Step.Reading);
        IQuickCardPlan? plan;
        string? failure;
        try { (plan, failure) = await _source.QuickCardWordsAsync(document.Path, document.Title, stop.Token).ConfigureAwait(true); }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { (plan, failure) = (null, Localizer.Reason(ex)); }

        if (stop.IsCancellationRequested) return;
        _plan = plan;
        Words.Clear();
        if (plan is null)
        {
            Message = failure ?? string.Empty;
            To(Step.List);
            return;
        }

        var free = MaxCards;
        foreach (var word in plan.Words)
        {
            var picked = word.Sure && !word.Have && free > 0;
            if (picked) free--;
            Words.Add(new QuickCardWordRow(word, picked, PicksChanged));
        }

        To(Step.Choosing);
    }

    private void PicksChanged()
    {
        OnPropertyChanged(nameof(PickedCount));
        OnPropertyChanged(nameof(MakeText));
        MakeCommand.RaiseCanExecuteChanged();
    }

    private void AddWord()
    {
        if (_plan is null || Own.Trim().Length == 0) return;
        var (own, other) = (Own.Trim(), Other.Trim());
        var word = other.Length == 0 ? _plan.Find(own) : _plan.Compare(own, other);
        if (word is null)
        {
            Message = other.Length == 0 ? string.Format(Localizer.Get("Cards.NotFound"), own) : string.Format(Localizer.Get("Cards.NotFound.Pair"), own, other);
            return;
        }

        Message = word.Have ? string.Format(Localizer.Get("Cards.HaveAlready"), word.Front) : string.Empty;
        if (Words.FirstOrDefault(w => w.Word.Key == word.Key) is { } there) there.IsPicked = true;
        else Words.Insert(0, new QuickCardWordRow(word, true, PicksChanged));
        (Own, Other) = (string.Empty, string.Empty);
        OnPropertyChanged(nameof(HasWords));
        OnPropertyChanged(nameof(WordsNote));
        OnPropertyChanged(nameof(HasWordsNote));
        PicksChanged();
    }

    // ---------- making them ----------

    public bool IsMaking => _making;

    public string MakingText => string.Format(Localizer.Get("Cards.Making"), Math.Min(_made + 1, _wanted), _wanted);

    public double MakingPercent => _wanted == 0 ? 0 : 100.0 * _made / _wanted;

    private async Task MakeAsync()
    {
        if (_plan is not { } plan || PickedCount is 0 or > MaxCards) return;
        var keys = Words.Where(w => w.IsPicked).Select(w => w.Word.Key).ToList();
        Stop();
        var stop = _stop = new CancellationTokenSource();
        (_making, _made, _wanted) = (true, 0, keys.Count);
        Message = string.Empty;
        To(Step.List);
        string? failure = null;
        var document = _document;
        foreach (var key in keys)
        {
            try
            {
                (var card, failure) = await plan.MakeAsync(key, stop.Token).ConfigureAwait(true);
                // stopped just as it was finished: the card is kept, so it is shown, unless another document is on screen by now
                if (card is not null && _document == document && Rows.All(r => r.Card.Id != card.Id)) Place(new QuickCardRow(card, this));
                if (failure is not null || stop.IsCancellationRequested) break;
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                failure = Localizer.Reason(ex);
                break;
            }

            _made++;
            OnPropertyChanged(nameof(MakingText));
            OnPropertyChanged(nameof(MakingPercent));
            OnPropertyChanged(nameof(Summary));
        }

        if (_stop != stop)
        {
            Changed(); // stopped, or something else has begun
            return;
        }

        Stop();
        if (failure is not null) Message = string.Format(Localizer.Get("Cards.Failed"), failure);
        Changed();
    }

    /// <summary>In page order, as the list is read again next time.</summary>
    private void Place(QuickCardRow row)
    {
        var at = Rows.Count;
        while (at > 0 && Rows[at - 1].Card.Page > row.Card.Page) at--;
        Rows.Insert(at, row);
        OnPropertyChanged(nameof(HasRows));
    }

    // ---------- the list ----------

    public ObservableCollection<QuickCardRow> Rows { get; } = [];

    public bool IsList => _step == Step.List;
    public bool HasRows => Rows.Count > 0;
    public bool ShowsEmpty => IsList && !HasRows && !_making;

    public string Summary
    {
        get
        {
            var again = Rows.Count(r => r.Card.State == "again");
            var text = string.Format(Localizer.Get(Rows.Count == 1 ? "Cards.Count.One" : "Cards.Count"), Rows.Count);
            return again > 0 ? text + " · " + string.Format(Localizer.Get("Cards.Count.Again"), again) : text;
        }
    }

    internal void GoTo(int page)
    {
        if (_document is { } document) _openPage(document.Path, page);
    }

    internal bool Edit(QuickCardRow row, string line, string hint)
    {
        if (_source.QuickCardEdit(row.Card.Id, line, hint) is { } failure)
        {
            Message = string.Format(Localizer.Get("Cards.NotKept"), failure);
            return false;
        }

        Message = string.Empty;
        row.Card = row.Card with { Line = line, Hint = hint, Edited = true };
        return true;
    }

    internal void Delete(QuickCardRow row)
    {
        if (_source.QuickCardDelete(row.Card.Id) is { } failure)
        {
            Message = string.Format(Localizer.Get("Cards.NotKept"), failure);
            return;
        }

        Message = string.Empty;
        Rows.Remove(row);
        Changed();
    }

    internal bool ToReview(QuickCardInfo card)
    {
        if (_document is not { } document) return false;
        var kind = card.Edited ? ReviewKinds.User : card.ByModel && card.Line.Length > 0 ? ReviewKinds.Model : ReviewKinds.Source;
        var point = card.Line.Length > 0 ? card.Line : card.Quote;
        var answer = card.Other is null ? card.Quote : card.Quote + "\n" + card.OtherQuote;
        if (_source.ReviewAdd(new ReviewDraft(document.Path, document.Title, card.Page, FrontOf(card), point, kind, card.Quote, answer)).Failure is { } failure)
        {
            Message = Localizer.Get("Reader.ReviewFailed") + failure;
            return false;
        }

        Message = string.Empty;
        _reviewChanged();
        return true;
    }

    /// <summary>The document's cards as Markdown (R7), the words as they stand on the cards.</summary>
    public string BuildExport() => "# " + Title + Environment.NewLine + Environment.NewLine + ExportRows(Rows.Select(r => r.Card));

    internal static string ExportRows(IEnumerable<QuickCardInfo> cards)
    {
        var text = new StringBuilder();
        foreach (var card in cards)
        {
            var pages = Pages(card.Page, card.OtherPage, card.OldVersion);
            text.AppendLine(string.Format(Localizer.Get("Cards.Export.Row"), FrontOf(card), card.Line.Length > 0 ? card.Line : card.Quote, pages));
            text.AppendLine(string.Format(Localizer.Get("Cards.Export.Quote"), card.Other is null ? card.Quote : card.Quote + " / " + card.OtherQuote));
        }

        return text.ToString();
    }

    public void SayExported(string file) => Message = string.Format(Localizer.Get("Review.Export.Done"), file);

    public void SayExportFailed(string reason) => Message = Localizer.Get("Review.Export.Failed") + " " + reason;

    // ---------- the covered test (R6) ----------

    public bool IsTesting => _step == Step.Testing;
    public bool IsTested => _step == Step.Tested;
    public bool IsCovered => IsTesting && !_shown;
    public bool IsUncovered => IsTesting && _shown;

    private QuickCardInfo? Current => IsTesting && _at < _deck.Count ? _deck[_at] : null;

    public string TestCount => IsTesting ? string.Format(Localizer.Get("Cards.Test.Count"), _at + 1, _deck.Count) : string.Empty;
    public string TestFront => Current is { } card ? FrontOf(card) : string.Empty;
    public string TestLine => Current is { } card && _shown ? card.Line.Length > 0 ? card.Line : card.Quote : string.Empty;
    public string TestQuote => Current is { } card && _shown ? card.Other is null ? card.Quote : card.Quote + "\n" + card.OtherQuote : string.Empty;
    public string TestPageText => Current is { } card ? string.Format(Localizer.Get("Cards.Go"), card.Page) : string.Empty;
    public string TestedText => string.Format(Localizer.Get("Cards.Tested"), _known, _deck.Count - _known);

    private void StartTest()
    {
        // the ones to look at again first, then the ones never answered; the others keep the order of the pages
        _deck.Clear();
        _deck.AddRange(Rows.Select(r => r.Card).OrderBy(c => c.State switch { "again" => 0, "new" => 1, _ => 2 }));
        (_at, _known, _shown) = (0, 0, false);
        Message = string.Empty;
        To(_deck.Count > 0 ? Step.Testing : Step.List);
    }

    private void Answer(string state)
    {
        if (Current is not { } card || !_shown) return;
        if (_source.QuickCardState(card.Id, state) is { } failure)
        {
            Message = string.Format(Localizer.Get("Cards.NotKept"), failure);
            return;
        }

        Message = string.Empty;
        if (Rows.FirstOrDefault(r => r.Card.Id == card.Id) is { } row) row.Card = row.Card with { State = state };
        if (state == "known") _known++;
        _at++;
        _shown = false;
        To(_at < _deck.Count ? Step.Testing : Step.Tested);
    }

    // ---------- texts ----------

    internal static string FrontOf(QuickCardInfo card) => card.Other is null ? card.Term : $"{card.Term} vs {card.Other}";

    internal static string Pages(int page, int other, bool old) => other > 0 && other != page
        ? string.Format(Localizer.Get(old ? "Cards.Pages.Old" : "Cards.Pages"), page, other)
        : string.Format(Localizer.Get(old ? "Cards.Page.Old" : "Cards.Page"), page);

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => Message = string.Empty;

    internal void RefreshText()
    {
        Changed();
        foreach (var row in Rows) row.RefreshText();
        foreach (var word in Words.ToList()) Words[Words.IndexOf(word)] = new QuickCardWordRow(word.Word, word.IsPicked, PicksChanged);
    }
}
