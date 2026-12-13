using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 27, 10.8 (P2): 「重新认这一页」 on a page whose words come from its picture.</summary>
public sealed partial class ReaderViewModel
{
    private bool _rereading;
    private RelayCommand? _rereadPage;

    public bool CanRereadPage => _isOpen && !_rereading && _service is { CanReadPictures: true } service && service.IsPicturePage(_currentPage);

    public string RereadPageText => Localizer.Get("Reader.Ocr.Again");

    public RelayCommand RereadPageCommand => _rereadPage ??= new RelayCommand(() => _ = RereadPageAsync());

    public async Task RereadPageAsync()
    {
        if (_service is not { } service || !CanRereadPage) return;
        var session = _session;
        var page = _currentPage;
        _rereading = true;
        OnPropertyChanged(nameof(CanRereadPage));
        BusyText = Localizer.Get("Reader.Ocr.Reading");
        try
        {
            var ok = await service.RereadPictureAsync(page).ConfigureAwait(true);
            if (session != _session) return;
            if (ok) Notice = Localizer.Get("Reader.Ocr.Done");
            else Status = Localizer.Get("Reader.Ocr.Failed");
        }
        catch (Exception)
        {
            if (session == _session) Status = Localizer.Get("Reader.Ocr.Failed");
        }
        finally
        {
            _rereading = false;
            if (session == _session) BusyText = string.Empty;
            OnPropertyChanged(nameof(CanRereadPage));
        }
    }
}
