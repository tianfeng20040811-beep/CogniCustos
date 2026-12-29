using System;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 27, R51–R53: a file without a text layer is read page by page from pictures. The left column says how far it
/// has got and offers 取消; after a cancel the pages read so far stay and "regenerate" goes on from there. A box without
/// words can run a quick action when the local vision model can read it.
/// </summary>
public sealed partial class ReaderViewModel
{
    /// <summary>R53: a box smaller than this share of the page is not read from its picture.</summary>
    public const double MinPictureBoxArea = 0.0025;

    private (int Done, int Total)? _pictureProgress;
    private bool _stopAsked;
    private bool _picturesStopped;
    private RelayCommand? _cancelReading;
    private RelayCommand? _readAll;
    private bool _readingAll;
    private System.Threading.CancellationTokenSource? _readAllCts;

    /// <summary>R51: pages are being read from pictures (the left column shows P1 and 取消).</summary>
    public bool IsReadingPictures => (_isReading || _readingAll) && _pictureProgress is { Total: > 0 };

    /// <summary>10.2 (12-10 ruling): the summary only looked at the first pages; "read every page" reads the rest.</summary>
    public bool ShowPicturesPartial => _outlineRead && !_isReading && !_readingAll && !_picturesStopped
                                       && _service is { PicturePagesRead: > 0, PicturePagesLeft: > 0 };

    public string PicturesPartialText => string.Format(Localizer.Get("Reader.Pictures.Partial"), _service?.PicturePagesRead ?? 0);

    public RelayCommand ReadAllPicturesCommand => _readAll ??= new RelayCommand(() => _ = ReadAllPicturesAsync());

    /// <summary>10.2: the rest of the picture pages (30 in all at most), with progress and 取消; the summary stays.</summary>
    public async System.Threading.Tasks.Task ReadAllPicturesAsync()
    {
        if (_service is not { } service || _readingAll || _isReading) return;
        var session = _session;
        _readAllCts?.Dispose();
        _readAllCts = new System.Threading.CancellationTokenSource();
        var ct = _readAllCts.Token;
        _readingAll = true;
        var progress = new Progress<(int Done, int Total)>(value =>
        {
            if (session != _session || !_readingAll) return;
            _pictureProgress = value;
            PicturesChanged();
        });
        PicturesChanged();
        try
        {
            await System.Threading.Tasks.Task.Run(() => service.ReadAllPicturesAsync(progress, ct), ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // 取消: the pages read so far stay
        }
        catch (Exception ex)
        {
            if (session == _session) Status = Localizer.Reason(ex);
        }
        finally
        {
            if (session == _session)
            {
                _readingAll = false;
                _pictureProgress = null;
                PicturesChanged();
            }
        }
    }

    /// <summary>P1: "正在从图片认字：第 3 / 12 页" (the page being read).</summary>
    public string PicturesReadingText => _pictureProgress is { } p
        ? string.Format(Localizer.Get("Reader.Pictures.Reading"), Math.Min(p.Done + 1, p.Total), p.Total)
        : string.Empty;

    public RelayCommand CancelReadingCommand => _cancelReading ??= new RelayCommand(CancelReading);

    /// <summary>R52: stops reading pictures; the pages read so far are kept by the service.</summary>
    public void CancelReading()
    {
        if (!IsReadingPictures) return;
        if (_readingAll)
        {
            _readAllCts?.Cancel();
            return;
        }

        _stopAsked = true;
        _outlineCts?.Cancel();
    }

    /// <summary>R52: P2 in the summary's place, with "regenerate".</summary>
    private string PicturesStoppedText =>
        string.Format(Localizer.Get("Reader.Pictures.Stopped"), _service?.PicturePagesRead ?? 0);

    private IProgress<(int Done, int Total)> PicturesProgress()
    {
        var session = _session;
        // Progress<T> posts to the UI thread; a report that comes after the pass ended (or for another file) is dropped
        return new Progress<(int Done, int Total)>(value =>
        {
            if (session != _session || !_isReading) return;
            _pictureProgress = value;
            PicturesChanged();
        });
    }

    /// <summary>The pass ended (or was cancelled): the progress line goes; a 取消 the student asked for shows P2.</summary>
    private void EndReadingPictures(bool cancelled)
    {
        _pictureProgress = null;
        if (cancelled && _stopAsked)
        {
            _stopAsked = false;
            _picturesStopped = true;
            _outlineRead = true;
            Summary = string.Empty;
            IsReading = false;
        }

        PicturesChanged();
        // R53: the vision probe may have answered meanwhile
        OnPropertyChanged(nameof(SelectionLabel));
        QuickStateChanged();
    }

    private void ResetPictures()
    {
        _pictureProgress = null;
        _stopAsked = false;
        _picturesStopped = false;
        _readAllCts?.Cancel();
        _readingAll = false;
        PicturesChanged();
    }

    private void PicturesChanged()
    {
        OnPropertyChanged(nameof(IsReadingPictures));
        OnPropertyChanged(nameof(PicturesReadingText));
        OnPropertyChanged(nameof(OutlineHint));
        OnPropertyChanged(nameof(SummaryMissing));
        OnPropertyChanged(nameof(SummaryMissingText));
        OnPropertyChanged(nameof(ShowPicturesPartial));
        OnPropertyChanged(nameof(PicturesPartialText));
    }

    /// <summary>R53: a box with no words that the vision model can read (big enough, model there).</summary>
    public bool CanReadBoxPicture
    {
        get
        {
            if (!_hasSelection || SelectionHasText || _service?.CanReadPictures != true) return false;
            var (x0, y0, x1, y1) = _selection;
            return Math.Abs(x1 - x0) * Math.Abs(y1 - y0) >= MinPictureBoxArea;
        }
    }

    /// <summary>R53: what the row above the button says for a box without words.</summary>
    private string PictureSelectionLabel
    {
        get
        {
            if (CanReadBoxPicture) return Localizer.Get("Reader.SelectionPictureRead");
            var said = Localizer.Get("Reader.SelectionPicture");
            return _service?.CanReadPictures == true ? said : said + " " + Localizer.Get("Import.Problem.NoVision");
        }
    }
}
