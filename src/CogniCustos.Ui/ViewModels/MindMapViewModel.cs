using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 14, 5.5 (P2): the map panel over the reader's middle and right columns, zoom 50% to 200%.</summary>
public sealed class MindMapViewModel : ObservableObject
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

    public string Title => _exchange is null ? string.Empty
        : string.Format(Localizer.Get("Reader.Map.View.Title"), _exchange.DocumentTitle, _exchange.Page);

    public string Label => _exchange is null ? string.Empty
        : string.Format(Localizer.Get("Reader.Map.Export.Label"), _exchange.DocumentTitle, _exchange.Page, DateTime.Today.ToString("yyyy-MM-dd"));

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
        _exchange = exchange;
        Zoom = 1;
        IsOpen = true;
        foreach (var name in new[] { nameof(Exchange), nameof(Root), nameof(Title), nameof(Label) }) OnPropertyChanged(name);
    }

    /// <summary>"Fit width": the whole picture's width into the panel.</summary>
    public void Fit(double pictureWidth, double panelWidth)
    {
        if (pictureWidth <= 0 || panelWidth <= 0) return;
        Zoom = Math.Floor(panelWidth / pictureWidth * 100) / 100;
    }

    public void Close() => IsOpen = false;

    public void RefreshText()
    {
        foreach (var name in new[] { nameof(Title), nameof(Label), nameof(ZoomInTip), nameof(ZoomOutTip), nameof(ResetTip), nameof(FitTip), nameof(SaveText), nameof(CloseTip) })
            OnPropertyChanged(name);
    }
}
