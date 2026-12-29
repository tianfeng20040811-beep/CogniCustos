using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// [C12] Design 22, 4.1 and design 40, section 3, through the data source the window uses: the cards of an answer travel as proposal
/// ids, each card asks the approval gate where its proposal stands, and a typed entry gives its card the student's words.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    /// <summary>The action id of each button under the answer (same order as its labels); null for a button that has none.</summary>
    internal static IReadOnlyList<string?>? ChoiceIdsOf(ChatReply reply) =>
        reply.Choices is not { } labels ? null
            : labels.Select(label => reply.Actions?.FirstOrDefault(a => a.Label == label)?.Id).ToList();

    /// <summary>Design 40, 3-3: waiting, written, ignored, or gone, read from the gate each time it is asked.</summary>
    public ChatCardState ChatCardStateOf(string reference) => _rt.Gate.Get(reference) switch
    {
        { Status: ProposalStatus.Pending } => ChatCardState.Waiting,
        { Status: ProposalStatus.Approved } => ChatCardState.Written,
        { Status: ProposalStatus.Rejected, UndoneAt: not null } => ChatCardState.Undone, // design 48, 4-3
        { Status: ProposalStatus.Rejected } => ChatCardState.Ignored,
        _ => ChatCardState.Gone,
    };

    /// <summary>The user's rule of 12-24: the card of a change written at once, from the change itself.</summary>
    public ChatCardFacts? WrittenCardOf(string reference)
    {
        if (_rt.Gate.Get(reference) is not { Changes: [{ } change] } proposal) return null;
        if (!change.Target.Equals(BuiltinTools.TargetTasksUpdate, StringComparison.OrdinalIgnoreCase))
        {
            var facts = ScheduleFacts(proposal);
            return ChangeFacts(proposal) is ({ } was, var to) ? new ChatCardFacts(StoredTitles.Show(facts.Title ?? proposal.Title), facts.Time ?? string.Empty, facts.Place, was, to, false) : null;
        }

        using var doc = JsonDocument.Parse(change.Payload);
        var root = doc.RootElement;
        string? Text(JsonElement from, string name) => from.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        (DateTime? Day, string Said) Due(string? due) => TaskDue.TryParse(due, out var day, out var at)
            ? (day.ToDateTime(TimeOnly.MinValue), WhenText.DateAndTime(day.ToDateTime(TimeOnly.MinValue), at?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)))
            : (null, CogniCustos.Ui.Localization.Localizer.Get("Tasks.Group.NoDate"));
        var now = Due(Text(root, "due"));
        var before = Due(root.TryGetProperty("was", out var w) && w.ValueKind == JsonValueKind.Object ? Text(w, "due") : null);
        return new ChatCardFacts(StoredTitles.Show(Text(root, "title") ?? proposal.Title),
            now.Day is null ? now.Said : string.Format(CogniCustos.Ui.Localization.Localizer.Get("Reminder.When.Task"), now.Said), null, before.Said, now.Day, true);
    }

    /// <summary>
    /// A calendar entry typed in the conversation (its payload's "from" says kind "typed"): the words the student gave for its date and
    /// time, written as they were said when the sentence has them without the space the program put between the two, and whether
    /// the end was set by rule. Null for anything else, and for an entry whose date or time was changed in the edit form ("edited"):
    /// what it holds then is the student's own form, not their words.
    /// </summary>
    internal static CardSaid? SaidOf(Proposal proposal)
    {
        if (proposal.Changes is not [{ Target: PlannerTools.TargetScheduleAdd } change]) return null;
        try
        {
            using var doc = JsonDocument.Parse(change.Payload);
            if (!doc.RootElement.TryGetProperty("from", out var from) || from.ValueKind != JsonValueKind.Object
                || !from.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != "typed"
                || !from.TryGetProperty("words", out var w) || w.ValueKind != JsonValueKind.String || w.GetString() is not { Length: > 0 } words
                || from.TryGetProperty("edited", out var edited) && edited.ValueKind == JsonValueKind.True)
                return null;
            words = words.Trim();   // a card stored before 12-19 may end in a space
            var joined = words.Replace(" ", string.Empty, StringComparison.Ordinal);
            if (joined != words && proposal.Summary.Contains(joined, StringComparison.Ordinal)) words = joined;
            return new CardSaid(words, from.TryGetProperty("endAssumed", out var end) && end.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
