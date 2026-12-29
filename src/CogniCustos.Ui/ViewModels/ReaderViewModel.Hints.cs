using System.Collections.ObjectModel;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 47, 3-2: one sentence of the material about what is examined; <paramref name="Sure"/> false: for the student to judge.</summary>
public sealed record ReaderExamHint(int Page, string Quote, bool Sure);

/// <param name="Hints">In the order of the pages.</param>
/// <param name="PagesLooked">Pages with text that were read.</param>
/// <param name="PagesWithoutText">Pages among those with no text (a picture not read yet, or blank).</param>
/// <param name="PagesLeft">Pages with text past the limit of one search.</param>
public sealed record ReaderExamHints(IReadOnlyList<ReaderExamHint> Hints, int PagesLooked = 1, int PagesWithoutText = 0, int PagesLeft = 0);

/// <summary>R3: the sentence and its page; a press goes there and marks it.</summary>
public sealed class ReaderHintRow
{
    internal ReaderHintRow(ReaderExamHint hint, Action<int, string> jump, bool listed = false)
    {
        IsSure = hint.Sure;
        Page = hint.Page;
        Quote = hint.Quote;
        var shown = Collapse(hint.Quote);
        Line = string.Format(Localizer.Get(hint.Sure && !listed ? "Reader.Hints.Line" : "Reader.Hints.Sentence"), shown.Length > 160 ? shown[..160] + "…" : shown, hint.Page);
        JumpCommand = new RelayCommand(() => jump(hint.Page, hint.Quote));
    }

    public int Page { get; }
    public string Quote { get; }
    public bool IsSure { get; }
    public string Line { get; }
    public string Tip => string.Format(Localizer.Get("Reader.Hints.Go"), Page);
    public RelayCommand JumpCommand { get; }

    private static string Collapse(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Design 47, 3-2 R3: the hints of a result's page, under the result; nothing at all when the page has none.</summary>
public sealed partial class ReaderExchange
{
    public const int MaxHintRows = 3;

    private IReadOnlyList<ReaderExamHint> _hints = [];
    private Action<int, string>? _hintJump;

    public ObservableCollection<ReaderHintRow> HintRows { get; } = [];
    public bool HasHints => HintRows.Count > 0;

    /// <summary>Over the sentences nobody judged: they may be about the exam, the student looks.</summary>
    public string HintHeading => HintRows.Any(r => !r.IsSure) ? Localizer.Get("Reader.Hints.Unsure") : string.Empty;
    public bool HasHintHeading => HintHeading.Length > 0;
    public string HintMore => _hints.Count > MaxHintRows
        ? string.Format(Localizer.Get("Reader.Hints.More"), _hints.Count - MaxHintRows, Localizer.Get("Reader.Hints.Find")) : string.Empty;
    public bool HasHintMore => HintMore.Length > 0;

    internal void SetHints(IReadOnlyList<ReaderExamHint> hints, Action<int, string> jump)
    {
        (_hints, _hintJump) = (hints, jump);
        ShowHints();
    }

    private void ShowHints()
    {
        HintRows.Clear();
        if (_hintJump is { } jump)
            foreach (var hint in _hints.Take(MaxHintRows)) HintRows.Add(new ReaderHintRow(hint, jump));
        OnPropertyChanged(nameof(HasHints));
        OnPropertyChanged(nameof(HintHeading));
        OnPropertyChanged(nameof(HasHintHeading));
        OnPropertyChanged(nameof(HintMore));
        OnPropertyChanged(nameof(HasHintMore));
    }
}

/// <summary>Design 47, 3-2 R3 and R4: hints under an explanation, and 「找考点标记」 over the whole file.</summary>
public sealed partial class ReaderViewModel
{
    private CancellationTokenSource? _hintCts;
    private CancellationTokenSource? _findCts;
    private ReaderExamHints? _fileHints;
    private bool _isFinding;
    private int _findPage;
    private RelayCommand? _findHints;
    private RelayCommand? _cancelFind;
    private RelayCommand? _closeHints;

    /// <summary>R3: which results are explanations of the page.</summary>
    private static bool IsExplanation(ReaderExchange exchange) => exchange.ActionId is ReaderActionIds.Explain or ReaderActionIds.Deep;

    /// <summary>
    /// R3: after the result's own look-up (one local model answers one question at a time). A new question or closing stops the
    /// model; what the page says in as many words is shown all the same.
    /// </summary>
    private async Task HintAsync(ReaderExchange exchange, Task lookUp)
    {
        if (_service is not { } service || !IsExplanation(exchange)) return;
        _hintCts?.Cancel();
        _hintCts = new CancellationTokenSource();
        var ct = _hintCts.Token;
        var session = _session;
        try
        {
            await lookUp.ConfigureAwait(true);
            ReaderExamHints? found;
            try
            {
                if (session != _session) return;
                found = await Task.Run(() => service.PageHintsAsync(exchange.Page, askModel: true, ct), ct).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                if (session != _session) return;
                found = await Task.Run(() => service.PageHintsAsync(exchange.Page, askModel: false)).ConfigureAwait(true);
            }

            if (found is not null && session == _session && Exchanges.Contains(exchange)) exchange.SetHints(found.Hints, JumpToSource);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("exam hints: " + ex.GetType().Name); // no hint is not worth a message
        }
    }

    // ---------- R4: the whole file ----------

    public string FindHintsText => Localizer.Get("Reader.Hints.Find");
    public string FindHintsTip => Localizer.Get("Reader.Hints.Find.Tip");
    public RelayCommand FindHintsCommand => _findHints ??= new RelayCommand(() => _ = FindHintsAsync(), () => !_isFinding);
    public RelayCommand CancelFindCommand => _cancelFind ??= new RelayCommand(() => _findCts?.Cancel());
    public RelayCommand CloseHintsCommand => _closeHints ??= new RelayCommand(CloseHints);

    public ObservableCollection<ReaderHintRow> SureHints { get; } = [];
    public ObservableCollection<ReaderHintRow> UnsureHints { get; } = [];

    public bool IsFinding
    {
        get => _isFinding;
        private set
        {
            if (!Set(ref _isFinding, value)) return;
            HintsChanged();
        }
    }

    public string FindingText => _findPage > 0 ? string.Format(Localizer.Get("Reader.Hints.Finding"), _findPage) : Localizer.Get("Reader.Hints.Finding.Start");
    public bool ShowHints => _isFinding || _fileHints is not null;
    public bool ShowLogEmpty => !HasExchanges && !ShowHints;
    public string HintsTitle => Localizer.Get("Reader.Hints.Title");
    public string SureText => Localizer.Get("Reader.Hints.Sure");
    public string UnsureText => Localizer.Get("Reader.Hints.Unsure");
    public bool HasSureHints => SureHints.Count > 0;
    public bool HasUnsureHints => UnsureHints.Count > 0;

    /// <summary>R4: nothing found, said as it is, and never while pages were left out without saying so.</summary>
    public string HintsNoneText => _fileHints is { Hints.Count: 0 } f ? Localizer.Get(f.PagesLooked == 0 ? "Reader.Hints.NoText" : "Reader.Hints.None") : string.Empty;
    public bool HasHintsNone => HintsNoneText.Length > 0;

    /// <summary>What was not looked at.</summary>
    public string HintsLeftOut
    {
        get
        {
            if (_fileHints is not { } f || f.PagesLooked == 0) return string.Empty;
            var parts = new List<string>();
            if (f.PagesLeft > 0) parts.Add(string.Format(Localizer.Get("Reader.Hints.Limit"), f.PagesLooked, f.PagesLeft));
            if (f.PagesWithoutText > 0) parts.Add(string.Format(Localizer.Get("Reader.Hints.Pictures"), f.PagesWithoutText));
            return string.Join("\n", parts);
        }
    }

    public bool HasHintsLeftOut => HintsLeftOut.Length > 0;

    public async Task FindHintsAsync()
    {
        if (_service is not { } service || !_isOpen || _isFinding) return;
        var session = _session;
        if (RightCollapsed) ToggleColumnCommand.Execute("right"); // the answer is written there
        _findCts?.Dispose();
        _findCts = new CancellationTokenSource();
        var ct = _findCts.Token;
        _findPage = 0;
        _fileHints = null;
        FillHints();
        IsFinding = true;
        try
        {
            var progress = new Progress<int>(page =>
            {
                if (session != _session || !_isFinding) return;
                _findPage = page;
                OnPropertyChanged(nameof(FindingText));
            });
            var found = await Task.Run(() => service.FileHintsAsync(progress, ct), ct).ConfigureAwait(true);
            if (session != _session) return;
            _fileHints = found;
        }
        catch (OperationCanceledException)
        {
            // 取消: the panel goes away
        }
        catch (Exception ex)
        {
            if (session == _session) Status = ex.Message;
        }
        finally
        {
            if (session == _session)
            {
                IsFinding = false;
                FillHints();
            }
        }
    }

    private void FillHints()
    {
        SureHints.Clear();
        UnsureHints.Clear();
        foreach (var hint in _fileHints?.Hints ?? []) (hint.Sure ? SureHints : UnsureHints).Add(new ReaderHintRow(hint, JumpToSource, listed: true)); // the heading says what they are
        HintsChanged();
    }

    private void HintsChanged()
    {
        foreach (var name in new[]
                 {
                     nameof(IsFinding), nameof(FindingText), nameof(ShowHints), nameof(ShowLogEmpty), nameof(HasSureHints), nameof(HasUnsureHints), nameof(HintsNoneText),
                     nameof(HasHintsNone), nameof(HintsLeftOut), nameof(HasHintsLeftOut), nameof(HintsTitle), nameof(SureText), nameof(UnsureText), nameof(FindHintsText), nameof(FindHintsTip),
                 })
            OnPropertyChanged(name);
        _findHints?.RaiseCanExecuteChanged();
    }

    private void CloseHints()
    {
        _findCts?.Cancel();
        _fileHints = null;
        FillHints();
    }

    /// <summary>Closing, or another file.</summary>
    private void StopHints()
    {
        _hintCts?.Cancel();
        foreach (var exchange in Exchanges) exchange.Quiz?.Stop();
        _isFinding = false;
        CloseHints();
    }
}
