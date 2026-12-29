using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 49, 5-1: the colour set and the brightness. Every member has a default, so sources without them stay light at 100%.</summary>
public partial interface IShellDataSource
{
    string Theme() => AppThemes.Light;

    /// <summary>Keep the choice for the next start. Null on success; failing to keep it never breaks the window.</summary>
    string? SetTheme(string theme) => null;

    int Brightness() => AppThemes.Full;

    /// <summary>Keep the brightness for the next start. Null on success; failing to keep it never breaks the window.</summary>
    string? SetBrightness(int percent) => null;
}
