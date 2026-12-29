using CogniCustos.Core;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Sample;

/// <summary>Design 49, 5-1: the colour set and the brightness, kept in the settings file.</summary>
public sealed partial class RuntimeShellDataSource
{
    public string Theme() => AppThemes.Known(SettingsStore.Load(_rt.SettingsPath).Theme);

    public string? SetTheme(string theme)
    {
        var value = AppThemes.Known(theme);
        return Keep(s => s.Theme == value ? null : s with { Theme = value });
    }

    public int Brightness() => AppThemes.Percent(SettingsStore.Load(_rt.SettingsPath).Brightness);

    public string? SetBrightness(int percent)
    {
        var value = AppThemes.Percent(percent);
        return Keep(s => s.Brightness == value ? null : s with { Brightness = value });
    }

    private string? Keep(Func<AppSettings, AppSettings?> change)
    {
        try
        {
            SettingsStore.Update(_rt.SettingsPath, change);
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }
}
