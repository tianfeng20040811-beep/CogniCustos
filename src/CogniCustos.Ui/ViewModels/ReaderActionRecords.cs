using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>The two result forms; the same words the settings file stores (design 14, 6.1).</summary>
public static class ReaderActionForms
{
    public const string Text = "text";
    public const string Map = "map";

    /// <summary>Design 33, R50: the built-in answer approach only (3 to 6 steps drawn top to bottom).</summary>
    public const string Flow = "flow";

    /// <summary>A built-in action's form: the mind map is a map, the answer approach a flow, the rest text.</summary>
    public static string Of(string id) => id switch
    {
        ReaderActionIds.MindMap => Map,
        ReaderActionIds.Approach => Flow,
        _ => Text,
    };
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
    public const string Approach = "approach"; // design 33, R50
    public const string CustomPrefix = "c-";

    public static readonly IReadOnlyList<string> BuiltIn = [Explain, Deep, Example, Translate, Quiz, MindMap, Approach];

    public static bool IsBuiltIn(string id) => BuiltIn.Contains(id);

    /// <summary>"c-" and eight hex digits.</summary>
    public static string NewCustom() => CustomPrefix + Guid.NewGuid().ToString("N")[..8];
}

public static class ReaderActionLimits
{
    public const int MaxActions = 13; // design 33, R51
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

public sealed record ReadingPreferences(string Language, string Depth, bool KeepTerms, bool AutoEvidence = true, string? MapLanguage = null,
    bool ShowHighlights = true, string HighlightColour = "yellow")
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
/// <param name="Cloud">Design 27, R29: the result came from a model that is not on this computer.</param>
/// <param name="ModelId">Which model answered (R29 looks the supporting sentences up with it first).</param>
public sealed record ReaderActionResult(
    string Status, string Text, string Message, string Note, int SelectionChars, int UsedChars, bool Cloud = false, string ModelId = "",
    string TranslateTo = "", int HiddenNumbers = 0)
{
    public bool IsOk => Status == ReaderActionStatus.Ok;
}

/// <summary>Design 27, R26: a rectangle on a page, in parts of its width and height (0..1).</summary>
public readonly record struct PageArea(double X0, double Y0, double X1, double Y1);

/// <summary>Design 23, S10: the answer to a typed question, with what stands under it, as <see cref="ReaderActionResult"/> has them.</summary>
public sealed record ReaderAnswer(string Text, string Note = "", string TranslateTo = "", string ModelId = "", bool Cloud = false);

/// <summary>Design 27, R25: how one point stands against the page.</summary>
public static class ReaderEvidenceStates
{
    public const string NotAsked = "not-asked";
    public const string Found = "found";
    public const string NotFound = "not-found";
    public const string Repeated = "repeated";

    /// <summary>Design 43, R10: another language than the page; the sentence may be the one, the words cannot be matched.</summary>
    public const string Possible = "possible";
}

/// <summary>Design 27, R27: E3, E3 with E4, or E5.</summary>
public static class ReaderEvidenceOutcomes
{
    public const string Checked = "checked";
    public const string Partial = "partial";
    public const string NotChecked = "not-checked";
}

/// <summary>One point of a result and its supporting sentence (empty when none).</summary>
public sealed record ReaderEvidencePoint(int Index, string Text, string State, string Quote);

/// <summary>What one look-up gave (R26–R28). <see cref="PictureText"/>: the page's words were read from a picture (E11).</summary>
public sealed record ReaderEvidenceResult(IReadOnlyList<ReaderEvidencePoint> Points, string Outcome, int Extra, bool TimedOut,
    bool PictureText = false, bool NoModel = false)
{
    public int Found => Points.Count(p => p.State == ReaderEvidenceStates.Found);
    public int Asked => Points.Count;
    public int Possible => Points.Count(p => p.State == ReaderEvidenceStates.Possible);
    public int NotLookedUp => Points.Count(p => p.State == ReaderEvidenceStates.NotAsked);
}

/// <summary>The seven built-in actions and the default preferences, for a data source with nowhere to keep them.</summary>
public static class ReaderActionDefaults
{
    public static ReaderActionSet Set() => new(
        ReaderActionIds.BuiltIn.Select(id => new ReaderQuickAction(id, string.Empty, string.Empty,
            ReaderActionForms.Of(id), false, true, false)).ToList(),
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

/// <summary>Design 33, 5.2: what one node card asks for. <see cref="Path"/> is "root › branch › node" (the added root left out).</summary>
/// <see cref="Box"/> is where the map was drawn from: on a scanned page the words read there are the only ones there are.
public sealed record ReaderNodeRequest(int Page, string Excerpt, string Path, bool Cloud, string ModelId = "",
    (double X0, double Y0, double X1, double Y1) Box = default, string Language = "");

/// <summary>Design 33, R14–R15: one point of the card and its source sentence; <see cref="Found"/>: the sentence is on the page. Design 43:
/// <see cref="Possible"/>, it is on the page in another language than the point, and the program cannot tell that it says the same.</summary>
/// <param name="FromPage">12-24, F25: the page's own sentence, listed because the model wrote names only.</param>
public sealed record ReaderNodePoint(string Text, string Quote, bool Found, bool Possible = false, bool FromPage = false);

/// <summary>Design 33: how a node card's run ended (K4–K6).</summary>
public static class ReaderNodeStatuses
{
    public const string Ok = "ok";
    public const string Empty = "empty";
    public const string TimedOut = "timed-out";

    /// <summary>12-24, F25: names only came, or nothing in the form asked for; not kept, so the next click asks again.</summary>
    public const string NoSentence = "no-sentence";
    public const string Failed = "failed";
}

/// <summary>Design 33, 5.2: the card's points; <see cref="LanguageOff"/> adds K7; <see cref="Message"/> is K6's reason.</summary>
public sealed record ReaderNodeResult(string Status, IReadOnlyList<ReaderNodePoint> Points, string Message, bool LanguageOff)
{
    public int Found => Points.Count(p => p.Found);

    /// <summary>12-24, F25: nothing here was written by the model; the lines are the page's.</summary>
    public bool IsFromPage => Points.Count > 0 && Points.All(p => p.FromPage);
}
