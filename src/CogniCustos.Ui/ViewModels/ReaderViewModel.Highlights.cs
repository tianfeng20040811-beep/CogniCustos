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

    /// <summary>R74: the answer as copy and .txt give it (【words】 when shown, the words alone when not).</summary>
    public string AnswerForCopy => _showHighlights ? ReaderHighlights.Brackets(Answer) : ReaderHighlights.Strip(Answer);
}

/// <summary>Design 27, R72–R73: the 「标重点」 switch over all results, and the colour from the settings.</summary>
public sealed partial class ReaderViewModel
{
    private bool _showHighlights = true;
    private string _highlightColour = ReaderHighlights.Yellow;
    private RelayCommand? _toggleHighlights;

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
    }

    private void WireHighlights() =>
        Exchanges.CollectionChanged += (_, e) =>
        {
            if (e.NewItems is null) return;
            foreach (ReaderExchange exchange in e.NewItems) exchange.ShowHighlights = _showHighlights;
        };
}
