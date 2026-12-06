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
        return new ReaderActionSet(actions, new ReadingPreferences(prefs.Language, prefs.Depth, prefs.KeepTerms));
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
            return ex.Message;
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
            return ex.Message;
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
                Reader = (settings.Reader ?? new ReaderSettings()) with { AnswerLanguage = prefs.Language, Depth = prefs.Depth, KeepTerms = prefs.KeepTerms },
            });
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }
}
