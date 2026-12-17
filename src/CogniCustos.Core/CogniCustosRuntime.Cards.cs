using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// [C12] Design 22, 4.1 and design 40, section 3: the proposals a turn put under To confirm, one card each under the answer in the
/// window. Worked out where every turn ends, from the same reads of To confirm before and after it as the overlap line (22a S6-1), so
/// typing, a picture and a button give cards the same way. A card is a proposal new in To confirm that writes one calendar entry;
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
                        && p.Changes is [{ Target: var target }]
                        && target.Equals(PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase))
            .Select(p => p.Id)
            .Reverse()
            .ToList();
        return cards.Count == 0 ? reply : reply with { Cards = cards };
    }
}
