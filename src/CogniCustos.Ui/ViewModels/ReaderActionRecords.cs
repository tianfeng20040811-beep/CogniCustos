using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The two result forms; the same words the settings file stores (design 14, 6.1).</summary>
public static class ReaderActionForms
{
    public const string Text = "text";
    public const string Map = "map";
}

/// <summary>Ids of the built-in quick actions, in default order (the core uses the same ids).</summary>
public static class ReaderActionIds
{
    public const string Explain = "explain";
    public const string Deep = "deep";
    public const string Example = "example";
    public const string Translate = "translate";
    public const string Quiz = "quiz";
    public const string MindMap = "mindmap";
    public const string CustomPrefix = "c-";

    public static readonly IReadOnlyList<string> BuiltIn = [Explain, Deep, Example, Translate, Quiz, MindMap];

    public static bool IsBuiltIn(string id) => BuiltIn.Contains(id);

    /// <summary>"c-" and eight hex digits.</summary>
    public static string NewCustom() => CustomPrefix + Guid.NewGuid().ToString("N")[..8];
}

public static class ReaderActionLimits
{
    public const int MaxActions = 12;
    public const int MaxNameUnits = 16;
    public const int MaxInstructionChars = 400;

    /// <summary>Width of a name: a character at or above U+2E80 counts 2, any other counts 1.</summary>
    public static int NameUnits(string? name) => (name ?? string.Empty).Trim().Sum(c => c >= '⺀' ? 2 : 1);
}

/// <summary>One quick action as the bar and the settings page see it.</summary>
/// <param name="Name">The student's name for it; empty for a built-in action that keeps its own name
/// (the interface then shows the text of "Reader.Quick.Name." + Id).</param>
/// <param name="Instruction">The instruction in force (the default or the student's), for showing and editing.</param>
/// <param name="InstructionEdited">A built-in action whose instruction the student rewrote.</param>
public sealed record ReaderQuickAction(
    string Id,
    string Name,
    string Instruction,
    string Form,
    bool Hidden,
    bool BuiltIn,
    bool InstructionEdited)
{
    /// <summary>The name on the button: the student's, else the built-in one in the interface language.</summary>
    public string ShownName => Name.Length > 0 ? Name : Localizer.Get("Reader.Quick.Name." + Id);
}

public sealed record ReadingPreferences(string Language, string Depth, bool KeepTerms)
{
    public const string Auto = "auto";
    public const string Chinese = "zh";
    public const string English = "en";
    public const string Brief = "brief";
    public const string Standard = "standard";
    public const string Detailed = "detailed";

    public static ReadingPreferences Default => new(Auto, Standard, true);
}

public sealed record ReaderActionSet(IReadOnlyList<ReaderQuickAction> Actions, ReadingPreferences Preferences);

public static class ReaderActionStatus
{
    public const string Ok = "ok";
    public const string Empty = "empty";
    public const string NoModel = "no-model";
    public const string Refused = "refused";
    public const string Failed = "failed";
    public const string Missing = "missing";
    public const string TooShort = "too-short";
    public const string NoText = "no-text";
    public const string Unsupported = "unsupported";
}

/// <summary>What one quick action came back with.</summary>
/// <param name="Text">The model's text when Status is "ok", else empty.</param>
/// <param name="Message">Why not, in the interface language (may be empty: the interface has a line per status).</param>
/// <param name="Note">Goes with an answer but is not part of it (the local model answered instead of the cloud one).</param>
/// <param name="SelectionChars">Characters under the box.</param>
/// <param name="UsedChars">How many of them were handed to the model.</param>
public sealed record ReaderActionResult(
    string Status, string Text, string Message, string Note, int SelectionChars, int UsedChars)
{
    public bool IsOk => Status == ReaderActionStatus.Ok;
}

/// <summary>The six built-in actions and the default preferences, for a data source with nowhere to keep them.</summary>
public static class ReaderActionDefaults
{
    public static ReaderActionSet Set() => new(
        ReaderActionIds.BuiltIn.Select(id => new ReaderQuickAction(id, string.Empty, string.Empty,
            id == ReaderActionIds.MindMap ? ReaderActionForms.Map : ReaderActionForms.Text, false, true, false)).ToList(),
        ReadingPreferences.Default);
}

/// <summary>R11 to R13 as the interface checks them before a save; the reason comes back in the interface language.</summary>
public static class ReaderActionValidation
{
    public static string? Check(IReadOnlyList<ReaderQuickAction> actions, Func<ReaderQuickAction, string> shownName)
    {
        if (actions.Count > ReaderActionLimits.MaxActions) return Localizer.Get("Settings.Reader.Error.Full");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var action in actions)
        {
            var name = shownName(action).Trim();
            if (name.Length == 0) return Localizer.Get("Settings.Reader.Error.NameEmpty");
            if (name.Contains('\n') || name.Contains('\r') || ReaderActionLimits.NameUnits(name) > ReaderActionLimits.MaxNameUnits)
                return Localizer.Get("Settings.Reader.Error.NameLong");
            if (!names.Add(name)) return Localizer.Get("Settings.Reader.Error.NameTaken");
        }

        foreach (var action in actions.Where(a => !a.BuiltIn || a.InstructionEdited))
        {
            var instruction = action.Instruction.Trim();
            if (instruction.Length == 0) return Localizer.Get("Settings.Reader.Error.InstructionEmpty");
            if (instruction.Length > ReaderActionLimits.MaxInstructionChars) return Localizer.Get("Settings.Reader.Error.InstructionLong");
        }

        return null;
    }
}
