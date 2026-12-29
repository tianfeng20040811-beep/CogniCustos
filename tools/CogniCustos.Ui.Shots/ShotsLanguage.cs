using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.Shots;

/// <summary>
/// Design 25, 11 (ruling 4) and design 36, 5.3: <c>CC_SHOTS_LANG=zh|en</c> draws every state in that language.
/// The language is set before the view model is built and the file name gets <c>.zh</c> or <c>.en</c>; states
/// whose names already end in <c>-zh</c> or <c>-en</c> keep their own language and name.
/// </summary>
internal static class ShotsLanguage
{
    /// <summary>"zh", "en", "ms", or null when the variable is unset or holds anything else.</summary>
    public static readonly string? Code = Read();

    private static string? Read()
    {
        var value = (Environment.GetEnvironmentVariable("CC_SHOTS_LANG") ?? string.Empty).Trim().ToLowerInvariant();
        return value is "zh" or "en" or "ms" ? value : null;
    }

    private static bool Applies(string state) =>
        Code is not null && !state.EndsWith("-zh", StringComparison.Ordinal) && !state.EndsWith("-en", StringComparison.Ordinal);

    /// <summary>The language a state starts in: English as before, unless the variable says otherwise.</summary>
    public static string For(string state) => !Applies(state) ? Localizer.English : Code == "zh" ? Localizer.Chinese : Code == "ms" ? Localizer.Malay : Localizer.English;

    /// <summary>".zh" / ".en" for the file name of a state the variable switched, otherwise empty.</summary>
    public static string Suffix(string state) => Applies(state) ? "." + Code : string.Empty;
}
