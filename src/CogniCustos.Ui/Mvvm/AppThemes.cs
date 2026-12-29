using System;
using Avalonia;
using Avalonia.Styling;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Design 49, 5-1: the three colour sets (Styles/Themes, one file each with the same keys) and "as Windows". A set is chosen
/// before the window is made, so it does not open in the wrong one first; changing it later takes effect at once.
/// </summary>
public static class AppThemes
{
    public const string Light = "light";
    public const string Dark = "dark";
    public const string Warm = "warm";
    public const string Windows = "windows";

    /// <summary>The weakest and the full brightness, in percent.</summary>
    public const int DimMost = 60, Full = 100;

    /// <summary>The third set; what it does not define (Fluent's own colours) comes from the light one.</summary>
    public static ThemeVariant WarmVariant { get; } = new("Warm", ThemeVariant.Light);

    /// <summary>A known choice, else light (R7: lost settings are light at 100%).</summary>
    public static string Known(string? choice) => choice is Dark or Warm or Windows ? choice : Light;

    public static ThemeVariant Of(string? choice) => Known(choice) switch
    {
        Dark => ThemeVariant.Dark,
        Warm => WarmVariant,
        Windows => ThemeVariant.Default,
        _ => ThemeVariant.Light,
    };

    /// <summary>0 (a file from before this setting) and anything out of range read as the nearest allowed value; 0 is full.</summary>
    public static int Percent(int value) => value == 0 ? Full : Math.Clamp(value, DimMost, Full);

    public static void Apply(string? choice)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = Of(choice);
    }
}
