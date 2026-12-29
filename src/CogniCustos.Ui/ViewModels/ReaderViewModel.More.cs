using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 53, section 4: under a result stay the two buttons used most; copying, exporting and the knowledge base are behind 「更多」.</summary>
public sealed partial class ReaderExchange
{
    private bool _moreOpen;
    private RelayCommand? _toggleMore;

    public bool IsMoreOpen
    {
        get => _moreOpen;
        private set
        {
            if (!Set(ref _moreOpen, value)) return;
            OnPropertyChanged(nameof(MoreText));
            OnPropertyChanged(nameof(MoreGlyph));
        }
    }

    public string MoreText => Localizer.Get(_moreOpen ? "Reader.Result.Less" : "Reader.Result.More");

    /// <summary>An arrow up while open, down while closed.</summary>
    public string MoreGlyph => _moreOpen ? "\uE70E" : "\uE70D";

    public RelayCommand ToggleMoreCommand => _toggleMore ??= new RelayCommand(() => IsMoreOpen = !IsMoreOpen);
}
