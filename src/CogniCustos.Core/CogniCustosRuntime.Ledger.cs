using System.Text.Json;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a S6 (line F 12-10 18:40, 19:10): what really happened in a turn is read from the store, not from the words. The turn starts and
/// ends with a read of To confirm (each waiting proposal's id and content) and of the calendar around today and the dates the sentence
/// gives. A calendar request after which neither changed, and whose answer has no sentence of the program's saying why, gets T43 and a
/// reason; the model's sentences saying it added, changed or cancelled something go (S6-2).
/// </summary>
public sealed partial class CogniCustosRuntime
{
    private sealed record Ledger(Dictionary<string, string> Waiting, string Calendar, string From, string To);

    private async Task<Ledger> ReadLedgerAsync(string message, CancellationToken ct, Ledger? same = null)
    {
        var waiting = Gate.Pending().ToDictionary(p => p.Id, p => p.Title + "\n" + string.Join("\n", p.Changes.Select(c => c.Target + " " + c.Payload)), StringComparer.Ordinal);
        string from, to;
        if (same is not null) (from, to) = (same.From, same.To);
        else
        {
            var today = FrameClock().Date;
            var days = ImageEvents.DatesIn(message ?? string.Empty, today).Select(d => d.Date.Date).Append(today.AddDays(-31)).Append(today.AddDays(366)).ToList();
            (from, to) = (days.Min().ToString("yyyy-MM-dd"), days.Max().ToString("yyyy-MM-dd"));
        }

        var blocks = await Schedule.ListRangeAsync(from, to, ct).ConfigureAwait(false);
        return new Ledger(waiting, JsonSerializer.Serialize(blocks.OrderBy(b => b.Id)), from, to);
    }

    private static bool Same(Ledger a, Ledger b) =>
        a.Calendar == b.Calendar && a.Waiting.Count == b.Waiting.Count
        && a.Waiting.All(w => b.Waiting.TryGetValue(w.Key, out var v) && v == w.Value);

    /// <summary>S6-3: the turn asked the calendar to change: a request to add, move or cancel something the planner holds.</summary>
    private static bool AsksCalendar(string message) =>
        IsChangeRequest(message) && PlannerObject.IsMatch(message)
        || ChangeAsked.IsMatch(LeadRequest.Replace(message, " ")) && NamesThing(LeadRequest.Replace(message, " ")) && OfCalendar(message);

    /// <summary>S6-3: a sentence of the program's that already says what came of the request (T14, T22, T40–T42, not staged, …).</summary>
    private static readonly Regex ProgramSaid = new(
        @"都没有找到|要改哪一[条张]|没有改成|没改成|没有放成|这句话我没看懂|什么都没有做|已经有这一条|已经在待确认里|只当作提问|没有改动日历|没读出|没有读出"
        + @"|is not in your calendar|which (?:one|of them) should change|was not changed|could not be changed|not staged|could not follow|nothing was done"
        + @"|already waiting|taken as a question|nothing in your calendar or to confirm changed|could not be read",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The planner's general "no new proposal" note, which T43 says better for a calendar request.</summary>
    private static readonly Regex NoNewProposal = new(@"这次没有生成新的提议|No new proposal was made this time", RegexOptions.CultureInvariant);

    /// <summary>A tool's name in the answer ("已调用 schedule.add 工具"): the student does not need it.</summary>
    private static readonly Regex ToolName = new(@"\b(?:schedule|task|plan|kb|sandbox|proposal|doc|time|model)\.[a-z]+\b", RegexOptions.CultureInvariant);

    private static readonly string HowToKind = RequestClassifier.Code(RequestRoute.HowTo);

    /// <summary>S6-1, S6-2, S6-3 on the answer of a turn.</summary>
    private ChatReply Settle(string message, ChatReply reply, Ledger before, Ledger after)
    {
        // K1 (12-14): a question the guide answered is not a calendar request (22a §9.2, S6-3), even when it says "remind me"
        if (reply.ByProgram || reply.Route?.Kind == HowToKind || !AsksCalendar(message) || !Same(before, after)) return reply;
        // S6-2: nothing happened; the model's word that it added, changed, cancelled or will do so goes, and so do tool names
        var answer = StagedTruth.Strip(reply.Answer, piece => StagedTruth.IsClaimForLedger(piece) || ChangedClaim.IsMatch(piece) || ToolName.IsMatch(piece));
        if (FillerOnly.IsMatch(answer)) answer = string.Empty;
        var notes = reply.Notes.ToList();
        if (ProgramSaid.IsMatch(answer) || notes.Any(n => ProgramSaid.IsMatch(n)))
            return answer == reply.Answer ? reply : reply with { Answer = answer.Length > 0 ? answer : notes.FirstOrDefault(n => ProgramSaid.IsMatch(n)) ?? reply.Answer };
        // S6-3: the program says it, with the reason
        notes.RemoveAll(n => NoNewProposal.IsMatch(n));
        answer = StagedTruth.Strip(answer, piece => NoNewProposal.IsMatch(piece));
        var said = FrameMessages.T43() + FrameMessages.T43Reason(ImageEvents.DatesIn(message, FrameClock().Date).Count == 0 && !ChangeAsked.IsMatch(message));
        answer = answer.Trim().Length == 0 ? said : answer.TrimEnd() + "\n" + said;
        return reply with { Answer = answer, Notes = notes };
    }

    public static bool AsksCalendarForTests(string message) => AsksCalendar(message);
}
