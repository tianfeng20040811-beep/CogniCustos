using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// [C12] Design 22, 4.1 and design 40, section 3: the proposals a turn put under To confirm, one card each under the answer in the
/// window. Worked out where every turn ends, from the same reads of To confirm before and after it as the overlap line (22a S6-1), so
/// typing, a picture and a button give cards the same way. A card is a proposal new in To confirm that writes one calendar entry
/// or, since the 12-17 ruling, one task, or (design 50, B5) changes one entry the student named in the chat;
/// one that writes several things gets none;
/// one changed by typing (T6, T39) keeps its id, so it is not new and gets no second card (40, 3-4). The study-plan draft has its
/// own banner. Only the ids travel: the window asks for each card's state by its id whenever it draws (40, 3-3).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private ChatReply WithCards(ChatReply reply, IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        var plan = PendingStudyPlan()?.Id;
        // Pending() is newest first; the cards go in the order they were put there
        var cards = Gate.Pending()
            .Where(p => p.Id != plan && after.ContainsKey(p.Id) && !before.ContainsKey(p.Id)
                        && p.Changes is [{ Target: var target } change]
                        && (target.Equals(PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase)
                            || target.Equals(BuiltinTools.TargetTasksAdd, StringComparison.OrdinalIgnoreCase)
                            || target.Equals(PlannerTools.TargetPlanAdd, StringComparison.OrdinalIgnoreCase)
                            || ChatChange.Was(change) is not null))
            .Select(p => p.Id)
            .Reverse()
            .ToList();
        // a task or a note put there in the same turn has no card: the window cannot tell when all of them are decided
        var others = Gate.Pending().Count(p => after.ContainsKey(p.Id) && !before.ContainsKey(p.Id)) - cards.Count;
        cards.InsertRange(0, _atOnce.Where(id => !cards.Contains(id) && Gate.Get(id) is { Status: ProposalStatus.Approved })); // the user's rule of 12-24: what was written at once has a card too, with 「撤销」
        return cards.Count == 0 ? reply with { WaitingNote = null } : reply with { Cards = cards, WaitingNote = others > 0 ? null : reply.WaitingNote };
    }
}

/// <summary>Design 50, B5: a calendar entry changed in the chat carries what it was ("was"); a change the portal found does not.</summary>
public static class ChatChange
{
    /// <summary>The entry's day and hours before the change; null for any other write. Both hours are empty for a whole day.</summary>
    public static (string Date, string Start, string End)? Was(Change change)
    {
        if (!change.Target.Equals(PlannerTools.TargetScheduleUpdate, StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var doc = JsonDocument.Parse(change.Payload);
            if (!doc.RootElement.TryGetProperty("was", out var was) || was.ValueKind != JsonValueKind.Object) return null;
            string Text(string name) => was.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
            return (Text("date"), Text("start"), Text("end"));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
