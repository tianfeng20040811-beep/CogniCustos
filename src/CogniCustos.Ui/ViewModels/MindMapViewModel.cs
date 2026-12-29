using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 14, 5.5 (P2): the map panel over the reader's middle and right columns, zoom 50% to 200%.</summary>
public sealed partial class MindMapViewModel : ObservableObject
{
    public const double MinZoom = 0.5;
    public const double MaxZoom = 2.0;
    public const double ZoomStep = 0.1;

    private bool _open;
    private double _zoom = 1;
    private ReaderExchange? _exchange;

    public MindMapViewModel()
    {
        ZoomInCommand = new RelayCommand(() => Zoom = _zoom + ZoomStep);
        ZoomOutCommand = new RelayCommand(() => Zoom = _zoom - ZoomStep);
        ResetCommand = new RelayCommand(() => Zoom = 1);
        CloseCommand = new RelayCommand(Close);
    }

    public bool IsOpen
    {
        get => _open;
        private set => Set(ref _open, value);
    }

    public ReaderExchange? Exchange => _exchange;

    public MindMapNode? Root => _exchange?.Map?.Root;

    /// <summary>Design 33, R57: the open result is an answer approach, drawn top to bottom.</summary>
    public bool IsFlow => _exchange?.IsFlow == true;

    /// <summary>Design 33, R58: the found sentences of a flow's steps, by step number from 1; null when none.</summary>
    public IReadOnlyDictionary<int, string>? FlowQuotes =>
        _exchange is { IsFlow: true, Evidence: { } e }
            ? e.Points.Where(p => p.State == ReaderEvidenceStates.Found && p.Quote.Length > 0).ToDictionary(p => p.Index, p => p.Quote)
            : null;

    // R58 and R59: a look-up that ends while the panel is open redraws the sentences and the label
    private void OnExchangeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(ReaderExchange.Evidence) or nameof(ReaderExchange.EvidenceLabel))) return;
        OnPropertyChanged(nameof(FlowQuotes));
        OnPropertyChanged(nameof(Label));
    }

    public string Title => _exchange is null ? string.Empty
        : string.Format(Localizer.Get(_exchange.IsFlow ? "Reader.Flow.Title" : "Reader.Map.View.Title"), _exchange.DocumentTitle, _exchange.Page);

    // design 27, R27 and R47: the picture's label is the look-up label
    public string Label => _exchange is null ? string.Empty : _exchange.EvidenceLabel;

    public double Zoom
    {
        get => _zoom;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, MinZoom, MaxZoom), 2);
            if (!Set(ref _zoom, clamped)) return;
            OnPropertyChanged(nameof(ZoomText));
        }
    }

    public string ZoomText => ((int)Math.Round(_zoom * 100)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";

    public string ZoomInTip => Localizer.Get("Reader.Map.Zoom.In");
    public string ZoomOutTip => Localizer.Get("Reader.Map.Zoom.Out");
    public string ResetTip => Localizer.Get("Reader.Map.Zoom.Reset");
    public string FitTip => Localizer.Get("Reader.Map.Zoom.Fit");
    public string SaveText => Localizer.Get("Reader.Map.SaveImage");
    public string CloseTip => Localizer.Get("Tip.Close");

    public RelayCommand ZoomInCommand { get; }
    public RelayCommand ZoomOutCommand { get; }
    public RelayCommand ResetCommand { get; }
    public RelayCommand CloseCommand { get; }

    public void Open(ReaderExchange exchange)
    {
        if (exchange.Map is null) return;
        CloseCard(); // design 33, R11: a new picture starts with nothing selected
        if (_exchange is not null) _exchange.PropertyChanged -= OnExchangeChanged;
        _exchange = exchange;
        exchange.PropertyChanged += OnExchangeChanged;
        Zoom = 1;
        IsOpen = true;
        foreach (var name in new[] { nameof(Exchange), nameof(IsFlow), nameof(FlowQuotes), nameof(Root), nameof(Title), nameof(Label) }) OnPropertyChanged(name);
    }

    /// <summary>"Fit width": the whole picture's width into the panel.</summary>
    public void Fit(double pictureWidth, double panelWidth)
    {
        if (pictureWidth <= 0 || panelWidth <= 0) return;
        Zoom = Math.Floor(panelWidth / pictureWidth * 100) / 100;
    }

    public void Close()
    {
        CloseCard(); // design 33, R17: closing the panel cancels a card in progress
        IsOpen = false;
    }

    /// <summary>A sentence about the last press is in the language before (12-24): it goes when the language changes.</summary>
    internal void ForgetSaid() => CardMessage = string.Empty;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(Label), nameof(ZoomInTip), nameof(ZoomOutTip), nameof(ResetTip), nameof(FitTip), nameof(SaveText), nameof(CloseTip) })
            OnPropertyChanged(name);
        RefreshNodeText();
    }
}
