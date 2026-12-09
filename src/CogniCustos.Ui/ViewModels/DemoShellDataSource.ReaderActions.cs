using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 14 in the demo: the quick actions and reading preferences kept in memory.</summary>
public sealed partial class DemoShellDataSource
{
    private List<ReaderQuickAction>? _readerActions;
    private ReadingPreferences _readingPreferences = ReadingPreferences.Default;

    private List<ReaderQuickAction> StoredActions() => _readerActions ??= ReaderActionDefaults.Set().Actions.ToList();

    /// <summary>A built-in action that keeps its instruction shows the demo instruction (T-D1).</summary>
    public ReaderActionSet ReaderActions() => new(
        StoredActions().Select(a => a.BuiltIn && !a.InstructionEdited ? a with { Instruction = Localizer.Get("Demo.Reader.Quick.Instruction") } : a).ToList(),
        _readingPreferences);

    public string? SaveReaderActions(IReadOnlyList<ReaderQuickAction> actions)
    {
        if (ReaderActionValidation.Check(actions, a => a.ShownName) is { } refused) return refused;
        if (ReaderActionIds.BuiltIn.Any(id => actions.All(a => a.Id != id))) return Localizer.Get("Settings.Reader.Error.Unsupported");
        _readerActions = actions.Select(a => a.BuiltIn
            ? a with { Form = a.Id == ReaderActionIds.MindMap ? ReaderActionForms.Map : ReaderActionForms.Text, Instruction = a.InstructionEdited ? a.Instruction : string.Empty }
            : a).ToList();
        return null;
    }

    public string? ResetReaderActions()
    {
        _readerActions = null;
        return null;
    }

    public string? SaveReadingPreferences(ReadingPreferences preferences)
    {
        _readingPreferences = preferences;
        return null;
    }

    /// <summary>The demo reader asks this which form an id has; null for an id that is not in the list.</summary>
    internal string? ReaderFormOf(string id) => StoredActions().FirstOrDefault(a => a.Id == id)?.Form;
}
