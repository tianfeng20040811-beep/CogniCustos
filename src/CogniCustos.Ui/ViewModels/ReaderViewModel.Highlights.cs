using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, R72 and R74: a result shows its highlights or not; copy and export follow.</summary>
public sealed partial class ReaderExchange
{
    private bool _showHighlights = true;

    /// <summary>Set by the reader from its 「标重点」 switch.</summary>
    public bool ShowHighlights
    {
        get => _showHighlights;
        set
        {
            if (!Set(ref _showHighlights, value)) return;
            OnPropertyChanged(nameof(ShowsHighlightNote));
            OnPropertyChanged(nameof(CopyText));
        }
    }

    public bool HasHighlights => IsText && ReaderHighlights.HasMarks(Answer);

    /// <summary>R72: 「有颜色的是 AI 认为的重点」 beside the label while the switch is on and the result has marks.</summary>
    public bool ShowsHighlightNote => _showHighlights && HasHighlights;

    public string HighlightNoteText => Localizer.Get("Reader.Highlights.Note");

    /// <summary>Design 50, C12: the same words with the model's sentences marked, a moment after the answer was shown.</summary>
    internal void Marked(string text)
    {
        Answer = text;
        OnPropertyChanged(nameof(Answer));
        OnPropertyChanged(nameof(HasHighlights));
        OnPropertyChanged(nameof(ShowsHighlightNote));
        OnPropertyChanged(nameof(CopyText));
    }

    /// <summary>R74: the answer as copy and .txt give it (【words】 when shown, the words alone when not).</summary>
    public string AnswerForCopy => _showHighlights ? ReaderHighlights.Brackets(Answer) : ReaderHighlights.Strip(Answer);
}

/// <summary>Design 27, R72–R73: the 「标重点」 switch over all results, and the colour from the settings.</summary>
public sealed partial class ReaderViewModel
{
    private bool _showHighlights = true;
    private string _highlightColour = ReaderHighlights.Yellow;
    private RelayCommand? _toggleHighlights;
    private CancellationTokenSource? _markCts;

    /// <summary>The switch; changing it asks no model.</summary>
    public bool ShowHighlights
    {
        get => _showHighlights;
        set
        {
            if (!Set(ref _showHighlights, value)) return;
            foreach (var exchange in Exchanges) exchange.ShowHighlights = value;
        }
    }

    public string HighlightColour
    {
        get => _highlightColour;
        private set => Set(ref _highlightColour, ReaderHighlights.ColourOf(value));
    }

    public string HighlightsLabel => Localizer.Get("Reader.Highlights");

    public RelayCommand ToggleHighlightsCommand => _toggleHighlights ??= new RelayCommand(() => ShowHighlights = !ShowHighlights);

    /// <summary>A file opens: the switch starts as the settings say, in their colour.</summary>
    private void LoadHighlightPreferences()
    {
        ReadingPreferences? prefs = null;
        try
        {
            prefs = LoadReadingPreferences?.Invoke();
        }
        catch
        {
            // the defaults
        }

        ShowHighlights = prefs?.ShowHighlights ?? true;
        HighlightColour = prefs?.HighlightColour ?? ReaderHighlights.Yellow;
        RefreshHighlightSwitch();
    }

    /// <summary>
    /// Design 50, C12: the switch is there while the model that answers now marks highlights, or a result on the page has some
    /// (a larger model wrote it, then the student changed the model).
    /// </summary>
    public bool ShowsHighlightSwitch => (_service?.MarksHighlights ?? true) || Exchanges.Any(e => e.HasHighlights);

    /// <summary>The model may have changed: the shell calls this when the page is shown.</summary>
    public void RefreshHighlightSwitch() => OnPropertyChanged(nameof(ShowsHighlightSwitch));

    /// <summary>
    /// Design 50, C12: a text result whose prompt asked for marks and that has none is asked about once more, after its look-up
    /// in the page (one local model answers one question at a time, and the sources matter more). The answer is on the page
    /// already; the colour comes when it comes. A new quick action, closing or another file gives it up.
    /// </summary>
    private async Task MarkAsync(ReaderExchange exchange, Task lookUp)
    {
        if (_service is not { } service || !exchange.IsText || exchange.IsFlow || exchange.HasHighlights || exchange.TranslateTo is not null
            || exchange.Cloud || exchange.ActionId is ReaderActionIds.Translate or ReaderActionIds.Quiz) return;
        StopMarking();
        _markCts = new CancellationTokenSource();
        var ct = _markCts.Token;
        var session = _session;
        try
        {
            await lookUp.ConfigureAwait(true);
            var answer = exchange.Answer;
            if (ct.IsCancellationRequested || session != _session || !Exchanges.Contains(exchange)) return;
            var marked = await Task.Run(() => service.MarkHighlightsAsync(answer, exchange.ModelId, ct), ct).ConfigureAwait(true);
            if (marked is null || ct.IsCancellationRequested || session != _session || exchange.Answer != answer) return;
            exchange.Marked(marked);
            RefreshHighlightSwitch();
        }
        catch (OperationCanceledException)
        {
            // given up: the result stays as it is
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("highlights: " + ex.GetType().Name); // no colour is not worth a message
        }
    }

    private void StopMarking() => _markCts?.Cancel();

    private void WireHighlights() =>
        Exchanges.CollectionChanged += (_, e) =>
        {
            RefreshHighlightSwitch();
            if (e.NewItems is null) return;
            foreach (ReaderExchange exchange in e.NewItems) exchange.ShowHighlights = _showHighlights;
        };
}
