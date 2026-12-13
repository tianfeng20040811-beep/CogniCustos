using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 21, Y5: the pin by the search box keeps the main window in front; the choice is kept for the next start.</summary>
public sealed partial class ShellViewModel
{
    private bool? _keepOnTop;
    private RelayCommand? _toggleKeepOnTop;

    public bool KeepOnTop
    {
        get => _keepOnTop ??= _source.KeepOnTop();
        set
        {
            if (KeepOnTop == value) return;
            _keepOnTop = value;
            _source.SetKeepOnTop(value);
            OnPropertyChanged(nameof(KeepOnTop));
            OnPropertyChanged(nameof(KeepOnTopTip));
        }
    }

    public RelayCommand ToggleKeepOnTopCommand => _toggleKeepOnTop ??= new RelayCommand(() => KeepOnTop = !KeepOnTop);

    /// <summary>What the next press does: 「保持在最前」 or 「取消保持在最前」.</summary>
    public string KeepOnTopTip => Localizer.Get(KeepOnTop ? "Window.Pin.Off" : "Window.Pin.On");
}
