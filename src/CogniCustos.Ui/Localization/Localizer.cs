using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;

namespace CogniCustos.Ui.Localization;

/// <summary>
/// Runtime language switching.
///
/// The text itself lives in <c>Resources/Lang.&lt;culture&gt;.axaml</c> as a
/// ResourceDictionary, so adding a language is "copy one file, translate the values".
/// Two consumers are served from that single file:
///   * XAML uses <c>{DynamicResource Some.Key}</c>;
///   * view-models use <see cref="Get(string)"/> (a plain dictionary snapshot).
/// Switching replaces the language dictionary inside Application.Resources, which
/// makes DynamicResource re-resolve without recreating any window. Windows with
/// view-model text subscribe to <see cref="LanguageChanged"/> (see LocalizedWindow).
///
/// A key missing from the current language falls back to English, so a half-finished
/// translation never leaves a blank control; the test suite still fails on gaps.
/// </summary>
public static class Localizer
{
    public const string English = "en";
    public const string Chinese = "zh";
    public const string DefaultLanguage = English;

    private const string WindowTitleKey = "Window.Main.Title";

    private static readonly string[] KnownLanguages = [English, Chinese];
    private static readonly Dictionary<string, string> Values = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> Fallbacks = new(StringComparer.Ordinal);

    private static Application? _app;
    private static int _languageIndex = -1;
    private static string _current = DefaultLanguage;

    public static string Current => _current;

    public static IReadOnlyList<string> Languages => KnownLanguages;

    public static event EventHandler? LanguageChanged;

    /// <summary>Called once from App.Initialize; records where the language dictionary sits.</summary>
    public static void Attach(Application app)
    {
        _app = app;

        var merged = app.Resources.MergedDictionaries;
        for (var i = 0; i < merged.Count; i++)
        {
            if (merged[i] is ResourceInclude include &&
                include.Source is { } source &&
                source.OriginalString.Contains("/Resources/Lang.", StringComparison.OrdinalIgnoreCase))
            {
                _languageIndex = i;
                break;
            }
        }

        // English is the fallback for every other language.
        LoadInto(DefaultLanguage, Fallbacks);
        Load(_current);
    }

    /// <summary>
    /// The language a saved or typed code means: "zh", "zh-CN" and "ZH_hans" are Chinese, "en-US" is English.
    /// Null for nothing or a language the app does not have, so the caller keeps its default.
    /// </summary>
    public static string? Match(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture)) return null;
        var code = culture.Trim();
        foreach (var known in KnownLanguages)
        {
            if (code.Equals(known, StringComparison.OrdinalIgnoreCase)
                || code.StartsWith(known + "-", StringComparison.OrdinalIgnoreCase)
                || code.StartsWith(known + "_", StringComparison.OrdinalIgnoreCase))
                return known;
        }

        return null;
    }

    /// <summary>
    /// The language a first start uses when nothing is saved: Windows shown in Chinese (zh-CN, zh-TW, zh-Hans ...)
    /// opens in Chinese, anything else in English. The culture is passed in, so tests need not change the process's.
    /// </summary>
    public static string FromSystem(System.Globalization.CultureInfo culture) =>
        Match(culture.Name) == Chinese ? Chinese : English;

    /// <summary>The saved choice when it names a language the app has; otherwise the system's (<see cref="FromSystem"/>).</summary>
    public static string StartChoice(string? saved, System.Globalization.CultureInfo system) =>
        Match(saved) ?? FromSystem(system);

    public static void SetLanguage(string culture)
    {
        // a code the app has no dictionary for ("zh-CN" saved by hand, "fr") must not stop the window from opening
        culture = Match(culture) ?? DefaultLanguage;
        if (culture == _current) return;
        Load(culture);
        _current = culture;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string NextLanguage() => _current == Chinese ? English : Chinese;

    /// <summary>
    /// Localised text by key. Missing in this language → English; missing everywhere →
    /// "!key!" so it is visible and the tests can catch it.
    /// </summary>
    public static string Get(string key)
    {
        if (Values.TryGetValue(key, out var value)) return value;
        if (Fallbacks.TryGetValue(key, out var fallback))
        {
            Debug.WriteLine($"[i18n] '{key}' is missing in '{_current}', falling back to '{DefaultLanguage}'");
            return fallback;
        }

        Debug.WriteLine($"[i18n] '{key}' is missing everywhere");
        return $"!{key}!";
    }

    public static bool HasKey(string key) => Values.ContainsKey(key);

    private static readonly Dictionary<string, Dictionary<string, string>> Others = new(StringComparer.Ordinal);

    /// <summary>
    /// Design 25, R13: text by key in a given language, for a sentence that goes into the answer bubble and follows the
    /// question rather than the interface. The current language reads as <see cref="Get"/>; another is loaded once.
    /// </summary>
    public static string GetIn(string culture, string key)
    {
        culture = Match(culture) ?? DefaultLanguage;
        if (culture == _current || _app is null) return Get(key);
        if (!Others.TryGetValue(culture, out var values))
        {
            values = new Dictionary<string, string>(StringComparer.Ordinal);
            LoadInto(culture, values);
            Others[culture] = values;
        }

        return values.TryGetValue(key, out var value) ? value : Get(key);
    }

    /// <summary>
    /// The question's language, the same rule as Core's <c>AnswerLanguage.Of</c> (the UI does not reference Core): its first
    /// line, two or more CJK characters and at least as many as Latin words is Chinese, any Latin word is English, else the
    /// interface language.
    /// </summary>
    public static string LanguageOf(string? question)
    {
        var text = question ?? string.Empty;
        var line = text.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
        if (line.Length > 200) line = line[..200];
        if (!line.Any(char.IsLetter)) line = text;
        var cjk = line.Count(c => c is >= '\u4E00' and <= '\u9FFF');
        var words = System.Text.RegularExpressions.Regex.Matches(line, "[A-Za-z]+").Count;
        if (cjk >= 2 && cjk >= words) return Chinese;
        return words > 0 ? English : _current;
    }

    /// <summary>Short code shown on the language picker, e.g. "EN" / "中".</summary>
    public static string Code(string culture) => Get(culture == Chinese ? "Lang.Code.Zh" : "Lang.Code.En");

    /// <summary>Full name shown in the language menu, e.g. "English" / "中文".</summary>
    public static string DisplayName(string culture) => Get(culture == Chinese ? "Lang.Chinese" : "Lang.English");

    public static string WindowTitle => Get(WindowTitleKey);

    private static void Load(string culture)
    {
        LoadInto(culture, Values);
        SwapApplicationDictionary(culture);
    }

    private static void LoadInto(string culture, Dictionary<string, string> target)
    {
        var dictionary = LoadDictionary(culture);

        target.Clear();
        foreach (var key in dictionary.Keys)
        {
            if (key is string name && dictionary[key] is string text) target[name] = text;
        }
    }

    private static ResourceDictionary LoadDictionary(string culture)
    {
        var uri = new Uri($"avares://CogniCustos.Ui/Resources/Lang.{culture}.axaml");
        return (ResourceDictionary)AvaloniaXamlLoader.Load(uri);
    }

    private static void SwapApplicationDictionary(string culture)
    {
        if (_app is null) return;

        var dictionary = LoadDictionary(culture);
        var merged = _app.Resources.MergedDictionaries;

        if (_languageIndex >= 0 && _languageIndex < merged.Count)
        {
            merged[_languageIndex] = dictionary;
            return;
        }

        merged.Add(dictionary);
        _languageIndex = merged.Count - 1;
    }
}
