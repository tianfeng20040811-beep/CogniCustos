using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace CogniCustos.Ui.Mvvm;

/// <summary>
/// Turns a resource name ("PlanHue3", "PlanTint3", "Card") into that brush. The study plan colours
/// each task differently, so the colour is data; the view still only names resources, and a theme
/// that swaps the token block swaps these too.
/// </summary>
public sealed class ResourceBrush : IValueConverter
{
    public static readonly ResourceBrush Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string key || key.Length == 0) return null;
        var app = Application.Current;
        if (app is null) return null;
        return app.TryGetResource(key, app.ActualThemeVariant, out var found) && found is IBrush brush
            ? brush
            : null;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
