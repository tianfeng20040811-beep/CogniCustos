using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 49, 5-1: the colour set and the brightness, in Settings, General. Both take effect at once and are kept for the next start.</summary>
public sealed partial class ShellViewModel
{
    private string? _theme;
    private int? _brightness;

    /// <summary>"light" (the default), "dark", "warm" or "windows".</summary>
    public string Theme
    {
        get => _theme ??= AppThemes.Known(_source.Theme());
        set
        {
            var known = AppThemes.Known(value);
            if (Theme == known) return;
            _theme = known;
            AppThemes.Apply(known);
            _source.SetTheme(known);
            OnPropertyChanged(nameof(Theme));
            OnPropertyChanged(nameof(IsThemeLight));
            OnPropertyChanged(nameof(IsThemeDark));
            OnPropertyChanged(nameof(IsThemeWarm));
            OnPropertyChanged(nameof(IsThemeWindows));
        }
    }

    // one per radio button: only the one that is pressed says anything
    public bool IsThemeLight { get => Theme == AppThemes.Light; set { if (value) Theme = AppThemes.Light; } }
    public bool IsThemeDark { get => Theme == AppThemes.Dark; set { if (value) Theme = AppThemes.Dark; } }
    public bool IsThemeWarm { get => Theme == AppThemes.Warm; set { if (value) Theme = AppThemes.Warm; } }
    public bool IsThemeWindows { get => Theme == AppThemes.Windows; set { if (value) Theme = AppThemes.Windows; } }

    /// <summary>60 to 100; a black layer over the window, so pages and pictures dim with it. The screen itself is not touched.</summary>
    public int Brightness
    {
        get => _brightness ??= AppThemes.Percent(_source.Brightness());
        set
        {
            var percent = AppThemes.Percent(value);
            if (Brightness == percent) return;
            _brightness = percent;
            _source.SetBrightness(percent);
            OnPropertyChanged(nameof(Brightness));
            OnPropertyChanged(nameof(BrightnessText));
            OnPropertyChanged(nameof(DimOpacity));
            OnPropertyChanged(nameof(IsDimmed));
        }
    }

    public string BrightnessText => Brightness + "%";
    public double DimOpacity => (AppThemes.Full - Brightness) / 100.0;
    public bool IsDimmed => Brightness < AppThemes.Full;
}
