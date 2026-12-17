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
    public ChatCardState ChatCardStateOf(string reference) => _rt.Gate.Get(reference)?.Status switch
    {
        ProposalStatus.Pending => ChatCardState.Waiting,
        ProposalStatus.Approved => ChatCardState.Written,
        ProposalStatus.Rejected => ChatCardState.Ignored,
        _ => ChatCardState.Gone,
    };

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
