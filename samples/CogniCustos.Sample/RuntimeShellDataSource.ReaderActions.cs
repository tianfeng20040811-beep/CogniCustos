using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 14, 6.9: the reader's quick actions and reading preferences, in the one settings file.</summary>
public sealed partial class RuntimeShellDataSource
{
    public ReaderActionSet ReaderActions()
    {
        var settings = SettingsStore.Load(_rt.SettingsPath).Reader;
        var chinese = PromptLanguage.Code == "zh";
        var actions = ReaderActionRules.List(settings)
            .Select(v => new ReaderQuickAction(v.Id, v.Name ?? string.Empty, ReaderActionRules.InstructionShown(v, chinese), v.Form, v.Hidden,
                v.BuiltIn, v.BuiltIn && v.CustomInstruction is not null))
            .ToList();
        var prefs = ReadingPrefs.From(settings);
        return new ReaderActionSet(actions, new ReadingPreferences(prefs.Language, prefs.Depth, prefs.KeepTerms, settings?.AutoEvidence ?? true,
            ReadingPrefs.MapLanguageOf(settings?.MapLanguage), settings?.ShowHighlights ?? true,
            ReaderHighlights.ColourOf(settings?.HighlightColour)));
    }

    /// <summary>Saved as 6.2 says: a built-in keeps an empty name and instruction unless the student changed them.</summary>
    public string? SaveReaderActions(IReadOnlyList<ReaderQuickAction> actions)
    {
        var entries = actions.Select(a => a.BuiltIn
            ? new ReaderActionEntry
            {
                Id = a.Id,
                Name = string.IsNullOrWhiteSpace(a.Name) ? null : a.Name.Trim(),
                Instruction = a.InstructionEdited ? a.Instruction.Trim() : null,
                Hidden = a.Hidden,
            }
            : new ReaderActionEntry { Id = a.Id, Name = a.Name.Trim(), Instruction = a.Instruction.Trim(), Form = a.Form, Hidden = a.Hidden })
            .ToList();
        if (ReaderActionRules.Validate(entries) is { } refused) return refused;
        try
        {
            var settings = SettingsStore.Load(_rt.SettingsPath);
            SettingsStore.Save(_rt.SettingsPath, settings with { Reader = (settings.Reader ?? new ReaderSettings()) with { Actions = entries } });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }

    public string? ResetReaderActions()
    {
        try
        {
            var settings = SettingsStore.Load(_rt.SettingsPath);
            SettingsStore.Save(_rt.SettingsPath, settings with { Reader = (settings.Reader ?? new ReaderSettings()) with { Actions = null } });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }

    /// <summary>User test round 2 (12-06): the reader's columns, from the settings file (kept across a restart).</summary>
    public ReaderLayout ReaderLayout()
    {
        try
        {
            var r = SettingsStore.Load(_rt.SettingsPath).Reader;
            if (r is null) return CogniCustos.Ui.ViewModels.ReaderLayout.Default;
            var d = CogniCustos.Ui.ViewModels.ReaderLayout.Default;
            return new ReaderLayout(r.Collapsed ?? string.Empty, r.LeftWidth ?? d.LeftWidth, r.RightWidth ?? d.RightWidth, r.SplitShare ?? d.SplitShare);
        }
        catch (Exception)
        {
            return CogniCustos.Ui.ViewModels.ReaderLayout.Default;
        }
    }

    public void SaveReaderLayout(ReaderLayout layout)
    {
        try
        {
            SettingsStore.Update(_rt.SettingsPath, s => s with
            {
                Reader = (s.Reader ?? new ReaderSettings()) with
                {
                    Collapsed = layout.Collapsed.Length == 0 ? null : layout.Collapsed,
                    LeftWidth = layout.LeftWidth,
                    RightWidth = layout.RightWidth,
                    SplitShare = layout.SplitShare,
                },
            });
        }
        catch (Exception)
        {
            // the columns stay as they are on screen; the next start uses the last kept ones
        }
    }

    public string? SaveReadingPreferences(ReadingPreferences preferences)
    {
        try
        {
            var prefs = ReadingPrefs.From(new ReaderSettings { AnswerLanguage = preferences.Language, Depth = preferences.Depth, KeepTerms = preferences.KeepTerms });
            var settings = SettingsStore.Load(_rt.SettingsPath);
            SettingsStore.Save(_rt.SettingsPath, settings with
            {
                Reader = (settings.Reader ?? new ReaderSettings()) with
                {
                    AnswerLanguage = prefs.Language, Depth = prefs.Depth, KeepTerms = prefs.KeepTerms,
                    AutoEvidence = preferences.AutoEvidence ? null : false, // design 27, R31: null is on
                    // design 27, R80: the settings page does not carry the map's language; it keeps the stored one
                    MapLanguage = ReadingPrefs.MapLanguageOf(preferences.MapLanguage) ?? settings.Reader?.MapLanguage,
                    // design 27, R73: null is on and yellow
                    ShowHighlights = preferences.ShowHighlights ? null : false,
                    HighlightColour = ReaderHighlights.ColourOf(preferences.HighlightColour) is var colour && colour == ReaderHighlights.Yellow ? null : colour,
                },
            });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }
}
