namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 29, R15 ①: the page in view, for the speech prompt's words.</summary>
public sealed partial class ReaderViewModel
{
    public string CurrentPageText => _isOpen && _service is { } service ? service.PageText(_currentPage) : string.Empty;
}
