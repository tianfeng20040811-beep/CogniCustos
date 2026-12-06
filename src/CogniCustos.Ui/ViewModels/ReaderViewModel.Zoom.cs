using System;
using System.Globalization;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// User test 12-06 (#4, #11): the page can be made bigger and smaller (50%–400% of "fit", the same look as the map's
/// zoom), and the wheel turns pages. A zoomed page is rendered again at its new size, never a small picture stretched.
/// The zoom stays while paging through one file and goes back to "fit" with another file.
/// </summary>
public sealed partial class ReaderViewModel
{
    public const double MinPageZoom = 0.5;
    public const double MaxPageZoom = 4.0;
    public const double PageZoomStep = 0.25;

    /// <summary>The widest page rendered, in pixels (memory: 4000 × ~5700 × 4 bytes ≈ 90 MB at most).</summary>
    public const int MaxRenderWidth = 4000;

    /// <summary>The width the page is rendered at while it fits (as before).</summary>
    public const int FitRenderWidth = 1400;

    private double _pageZoom = 1;
    private bool _pageFit = true;
    private int _renderWidth = FitRenderWidth;

    /// <summary>1 = the page fits the box; 2 = twice that.</summary>
    public double PageZoom
    {
        get => _pageZoom;
        private set
        {
            var clamped = Math.Round(Math.Clamp(value, MinPageZoom, MaxPageZoom), 2);
            if (!Set(ref _pageZoom, clamped)) return;
            OnPropertyChanged(nameof(PageZoomText));
            OnPropertyChanged(nameof(IsZoomed));
        }
    }

    /// <summary>The page is exactly as big as "fit" (no scroll bars); the wheel turns pages.</summary>
    public bool PageFit
    {
        get => _pageFit;
        private set
        {
            if (!Set(ref _pageFit, value)) return;
            OnPropertyChanged(nameof(IsZoomed));
            OnPropertyChanged(nameof(PageZoomText));
        }
    }

    public bool IsZoomed => !_pageFit;

    /// <summary>"适应" while fitting, else "150%".</summary>
    public string PageZoomText => _pageFit
        ? Localizer.Get("Reader.Page.Zoom.Fit")
        : (_pageZoom * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>The view asks for a sharper page when it shows it bigger.</summary>
    public event Action? ZoomChanged;

    public RelayCommand PageZoomInCommand => _zoomIn ??= new RelayCommand(() => SetPageZoom((_pageFit ? 1 : _pageZoom) + PageZoomStep));
    public RelayCommand PageZoomOutCommand => _zoomOut ??= new RelayCommand(() => SetPageZoom((_pageFit ? 1 : _pageZoom) - PageZoomStep));
    public RelayCommand PageFitCommand => _fit ??= new RelayCommand(FitPage);

    private RelayCommand? _zoomIn, _zoomOut, _fit;

    /// <summary>A zoom from the buttons, Ctrl+wheel or "fit width"; 1 exactly is "fit".</summary>
    public void SetPageZoom(double zoom)
    {
        var clamped = Math.Round(Math.Clamp(zoom, MinPageZoom, MaxPageZoom), 2);
        PageZoom = clamped;
        PageFit = Math.Abs(clamped - 1) < 0.001;
        if (PageFit) ShrinkRender();
        ZoomChanged?.Invoke();
    }

    public void FitPage()
    {
        PageZoom = 1;
        PageFit = true;
        ShrinkRender();
        ZoomChanged?.Invoke();
    }

    /// <summary>Review U6: back at "fit", later pages are rendered at the fit size again, not at the zoomed one.</summary>
    private void ShrinkRender()
    {
        if (_renderWidth <= FitRenderWidth) return;
        _renderWidth = FitRenderWidth;
        if (_currentPage > 0) ShowPage(_currentPage);
    }

    /// <summary>
    /// The view tells how wide the page is drawn (device pixels); the page is rendered again when that is much wider than
    /// what it was rendered at. Capped at <see cref="MaxRenderWidth"/>.
    /// </summary>
    public void EnsureRenderWidth(double shownPixels)
    {
        var want = (int)Math.Min(MaxRenderWidth, Math.Max(FitRenderWidth, Math.Ceiling(shownPixels / 200) * 200));
        if (want <= _renderWidth && want >= _renderWidth / 2) return;
        _renderWidth = want;
        if (_currentPage > 0) ShowPage(_currentPage);
    }

    /// <summary>A new file starts from "fit".</summary>
    private void ResetZoom()
    {
        _renderWidth = FitRenderWidth;
        _pageZoom = 1;
        _pageFit = true;
        OnPropertyChanged(nameof(PageZoom));
        OnPropertyChanged(nameof(PageFit));
        OnPropertyChanged(nameof(IsZoomed));
        OnPropertyChanged(nameof(PageZoomText));
    }

    // ---------- #11: the wheel turns pages ----------

    /// <summary>One notch of a mouse wheel (Avalonia reports 1.0 for 120).</summary>
    public const double WheelNotch = 1.0;

    /// <summary>After a turn, the wheel waits this long before it can turn again.</summary>
    public static readonly TimeSpan WheelPause = TimeSpan.FromMilliseconds(250);

    private double _wheel;
    private DateTime _lastTurn = DateTime.MinValue;

    /// <summary>
    /// The wheel over the page while nothing is left to scroll in that direction: small touchpad steps add up to one notch,
    /// then one page turns and the wheel rests for <see cref="WheelPause"/>. Returns the page turned to, or 0.
    /// </summary>
    public int WheelTurn(double deltaY, DateTime now)
    {
        if (now - _lastTurn < WheelPause) { _wheel = 0; return 0; }
        if (Math.Sign(deltaY) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += deltaY;
        if (Math.Abs(_wheel) < WheelNotch) return 0;
        var step = _wheel < 0 ? 1 : -1;   // the wheel down is a negative delta: the next page
        _wheel = 0;
        var target = _currentPage + step;
        if (target < 1 || target > _pageCount) return 0;
        _lastTurn = now;
        GoToPage(target);
        return target;
    }

    // ---------- user test 12-06 (#13): the microphone in the reader's question row ----------

    private string _voiceHint = string.Empty;

    /// <summary>"正在听… 0:12 / 1:00 · 再点一下停止", or why it stopped; empty when there is nothing to say.</summary>
    public string VoiceHint
    {
        get => _voiceHint;
        set
        {
            if (!Set(ref _voiceHint, value ?? string.Empty)) return;
            OnPropertyChanged(nameof(HasVoiceHint));
        }
    }

    public bool HasVoiceHint => _voiceHint.Length > 0;
}
