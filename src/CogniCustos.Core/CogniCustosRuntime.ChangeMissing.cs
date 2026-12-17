using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// 22a, rule C1 (line F's ruling 12-10 18:20): a sentence that changes a thing it names, and the thing is not a card of the open frame.
/// The program looks for it in the calendar (only the day the sentence gives for it, when it gives one) and under To confirm, by the
/// words of its title. None: no tool loop and no card, T40 with 新加一条 / 不用. Several: which one, a button each. One card: that card
/// changes. One calendar entry: the usual way on, but no schedule.add of the tool loop is taken this turn, and the answer is read back.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What a C1 sentence wants, kept on the frame while a button is waiting.</summary>
    private sealed record ChangeAsk(string Thing, PendingRevision Change, List<ChangeTarget> Targets, bool OwnFrame);

    private sealed record ChangeTarget(string? ProposalId, string Title, DateTime Date, string Start, string End);

    private ChangeAsk? _changeAsk;

    /// <summary>C1: null when the sentence is not a change of a named thing, or the thing is a card of the open frame.</summary>
    private async Task<ChatReply?> ChangeMissingAsync(string message, OpenFrame? open, CancellationToken ct)
    {
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        if (ChangeAsked.Match(said) is not { Success: true } cut || !NamesThing(said) || !OfCalendar(said)) return null;
        if (open is not null && PendingStaged(open).Count > 0 && !ChangeForOther(message!, StagedTitles(open))) return null;
        var thing = ThingSaid(said);
        if (thing.Length == 0) return null;

        var today = FrameClock().Date;
        var beforeDates = ImageEvents.DatesIn(said[..cut.Index], today);
        var afterDates = ImageEvents.DatesIn(said[cut.Index..], today);
        var (old, now) = afterDates.Count >= 2 ? (afterDates[0], afterDates[^1])
            : (beforeDates.Count > 0 ? beforeDates[0] : default, afterDates.Count > 0 ? afterDates[0] : default);
        var time = ImageEvents.TimeOf(said[cut.Index..]);
        var change = new PendingRevision(message!, now.Text is null ? null : now.Date, now.Text, time?.Start, time?.End,
            time?.EndAssumed ?? false, time?.Text);

        var targets = new List<ChangeTarget>();
        var (from, to) = old.Text is null ? (today.AddDays(-7), today.AddDays(120)) : (old.Date, old.Date);
        foreach (var b in await Schedule.ListRangeAsync(from.ToString("yyyy-MM-dd"), to.ToString("yyyy-MM-dd"), ct).ConfigureAwait(false))
            if (NamesTitle(thing, b.Title ?? string.Empty) && DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                targets.Add(new ChangeTarget(null, b.Title ?? string.Empty, d, b.Start ?? string.Empty, b.End ?? string.Empty));
        foreach (var p in Gate.Pending())
        {
            if (p.Changes.FirstOrDefault(c => c.Target == PlannerTools.TargetScheduleAdd) is not { } c) continue;
            var title = Field(c.Payload, "title");
            if (!DateTime.TryParse(Field(c.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) continue;
            if (old.Text is not null && d.Date != old.Date.Date) continue;
            if (NamesTitle(thing, title)) targets.Add(new ChangeTarget(p.Id, title, d, Field(c.Payload, "start"), Field(c.Payload, "end")));
        }

        if (targets.Count == 1)
        {
            if (targets[0].ProposalId is { } id) return ReviseCard(id, change);
            // one calendar entry: the usual way on, with no new card this turn, read back at the end (Noted)
            TurnWords.RefuseAdds(targets[0].Title);
            return null;
        }

        // the buttons ride on the open frame, which stays as it is (S08: its card is changed in the next turn); with none, a new one
        var f = open ?? NewFrame("typed", message!);
        if (open is null) f.Waiting = "which";
        _changeAsk = new ChangeAsk(thing, change, targets, open is null);
        if (targets.Count == 0)
            return FrameReply(FrameMessages.T40(thing), [new ChatAction(FrameMessages.AddAsNew(), Act(f, "c1:new")), new ChatAction(FrameMessages.NoNeed(), Act(f, "no"))]);
        return FrameReply(FrameMessages.T41(targets.Count, thing),
            targets.Select((t, i) => new ChatAction(FrameMessages.CardLabel(t.Title, FrameMessages.When(t.Date, t.Start.Length == 0 ? null : t.Start, t.End.Length == 0 ? null : t.End, t.Start.Length == 0)),
                Act(f, "c1:pick:" + i))).ToList());
    }

    /// <summary>C1: the answer to a button of a C1 answer; null for a press that is not one.</summary>
    private async Task<ChatReply?> ChangeChoiceAsync(string what, CancellationToken ct)
    {
        if (!what.StartsWith("c1:", StringComparison.Ordinal)) return null;
        if (_changeAsk is not { } ask) return FrameReply(FrameMessages.Expired());
        _changeAsk = null;
        if (what == "c1:new")
        {
            // a new frame: the thing as its title, the new date of the sentence; a time not said is asked as usual
            var said = string.Join(" ", new[] { ask.Change.DateWords, ask.Change.TimeWords, ask.Thing }.Where(w => !string.IsNullOrEmpty(w)));
            var f = NewFrame("typed", said);
            f.Title = ask.Thing;
            (f.Date, f.DateWords) = (ask.Change.Date, ask.Change.DateWords);
            if (ask.Change.Start is not null) (f.Start, f.End, f.EndAssumed, f.TimeWords) = (ask.Change.Start, ask.Change.End, ask.Change.EndAssumed, ask.Change.TimeWords);
            return await NextStepAsync(f, said, ct).ConfigureAwait(false);
        }

        if (what.StartsWith("c1:pick:", StringComparison.Ordinal) && int.TryParse(what[8..], out var i) && i >= 0 && i < ask.Targets.Count)
        {
            var t = ask.Targets[i];
            if (ask.OwnFrame) _frame = null;   // the frame made only for these buttons; an open frame of the student's stays
            // a card changes; a calendar entry cannot be changed from the chat (no tool for it): the program says so
            return t.ProposalId is { } id ? ReviseCard(id, ask.Change) : FrameReply(FrameMessages.T42(t.Title));
        }

        return FrameReply(FrameMessages.Expired());
    }

    /// <summary>C1: the words of the thing the sentence changes ("把明天的讲座改到周五" → 讲座), or "" when none.</summary>
    private static string ThingSaid(string said)
    {
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " ");
        if (BaObject.Match(plain) is { Success: true } ba && ObjectContent(ba.Groups[1].Value) is { Length: >= 2 } zh) return zh;
        if (EnObject.Match(plain) is { Success: true } en && ObjectGlue.Replace(en.Groups[1].Value, " ").Trim() is { Length: >= 2 } words)
            return Regex.Replace(words, @"\s+", " ");
        return KindWord.Match(plain) is { Success: true } k ? k.Value : string.Empty;
    }

    public static string ThingSaidForTests(string said) => ThingSaid(said);

    /// <summary>C1, S6: the change is of the calendar: the sentence gives a date, a clock time or a kind of event ("把这句话改成英文" is not).</summary>
    private static bool OfCalendar(string said) =>
        ImageEvents.DatesIn(said, DateTime.Today).Count > 0 || ImageEvents.TimeOf(said) is not null || KindWord.IsMatch(said);

    /// <summary>C1, one calendar entry: the model says it is where the student wants it, or needs no change.</summary>
    internal static readonly Regex SaysArranged = new(
        @"已经?(?:安排|放|排|定)在|(?:无需|不需要|不用|没必要)(?:再)?(?:更改|修改|改动|改)|(?:is|are) already (?:on|scheduled|set)|no (?:change|need to change)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool ChangedClaimForTests(string sentence) => ChangedClaim.IsMatch(sentence);

    /// <summary>
    /// 22a S6-2, change words (line F 12-10 18:40): the assistant says it changed or cancelled something ("已经改到周五", "已取消",
    /// "I've moved it"). The school's own arrangement ("老师把考试改到 20 日了") is not the assistant's. 12-17 (coordinator 08:55, S6-2
    /// on a turn that staged a card): "I've also moved", "it has already been cancelled": also, already, just or now may stand
    /// before the verb.
    /// </summary>
    internal static readonly Regex ChangedClaim = new(
        @"(?<!(?:学校|学院|院系|系里|教务|老师|教授|讲师|助教|辅导员|校方|官方|主办方)[^。！!？?\n]{0,8})(?:已经?|帮你|为你|给你)[^。！!？?\n]{0,24}?(?:改到|改成(?!英文|中文|英语|汉语|马来文|马来语|繁体|简体)|改为|改至|挪到|调到|换到|推迟到|提前到|延到|更新了|取消了|删除了|删掉了|去掉了)|已取消"
        + @"|\b(?:I(?:'ve| have)?|it(?:'s| has| is)|this(?:'s| has| is)|they(?:'ve| have| are)|the (?:\w+ )?(?:event|lecture|class|meeting|entry|item)(?:'s| has| is| has been)?)\s+(?:(?:also|already|just|now|been)\s+){0,3}(?:moved|rescheduled|changed|updated|cancelled|canceled|removed|deleted)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
